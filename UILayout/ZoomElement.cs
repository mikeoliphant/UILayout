using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An element that looks at part of a larger plane, such as a map or a schematic. The mouse wheel zooms around the pointer, in steps, and so do two
    /// fingers, freely until one is lifted. Dragging pans, with the middle button anywhere, and with the left one or a finger wherever the
    /// derived class doesn't take the press for itself.
    ///
    /// It fills the room it gets, but asks for none: where a container goes by its content (a stack, a tab), set its DesiredWidth and
    /// DesiredHeight.
    /// </summary>
    /// <remarks>
    /// From ZorkML's MapView, without what's about maps. Places on the plane are in units of its own; at a zoom of 1, one is a layout unit.
    /// </remarks>
    public class ZoomElement : UIElement
    {
        // a notch of the mouse wheel. A trackpad has smaller ones
        const int WheelNotch = 120;

        // closer together than this, two fingers don't zoom any further
        const float MinPinchDistance = 30;

        // what's pressing, by its touch ID, and where: the mouse, or up to two fingers
        readonly Dictionary<int, Vector2> fingers = [];

        readonly float[] zoomSteps;

        float zoom = 1;
        Vector2 center;
        int wheel;

        // from the second finger until all are lifted: no tap, and the derived class gets nothing
        bool isPinch;

        // the derived class took the press
        bool isTaken;

        Vector2 lastDragPosition;

        Vector2? middleDragPosition;

        /// <param name="zoomSteps">The zooms it has, from small to large.</param>
        public ZoomElement(params float[] zoomSteps)
        {
            this.zoomSteps = zoomSteps;

            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Stretch;
            ClipToBounds = true;
        }

        // ---- the view ----

        /// <summary>Layout units to a unit of the plane. Set to anything, it's the nearest step.</summary>
        public float Zoom
        {
            get => zoom;
            set => SetZoom(NearestStep(value));
        }

        /// <summary>The user zoomed: a wheel notch, a finger lifted, or <see cref="ZoomBy"/> and <see cref="ShowArea"/>.</summary>
        public Action<float> ZoomChanged { get; set; }

        /// <summary>What's in the middle of the view, on the plane.</summary>
        public Vector2 Center
        {
            get => center;
            set
            {
                center = value;

                InvalidateVisual();
            }
        }

        public Vector2 ToScreen(Vector2 place) => place * zoom + Offset;

        public Vector2 ToPlane(Vector2 position) => (position - Offset) / zoom;

        /// <summary>The part of the plane that's in view.</summary>
        public RectF VisibleArea
        {
            get
            {
                Vector2 first = ToPlane(new Vector2(ContentBounds.X, ContentBounds.Y));

                return new RectF(first.X, first.Y, ContentBounds.Width / zoom, ContentBounds.Height / zoom);
            }
        }

        /// <summary>From the plane's origin to where it's drawn: in whole units, so that what's drawn stays as sharp while panning.</summary>
        Vector2 Offset
        {
            get
            {
                Vector2 offset = ContentBounds.Center - center * zoom;

                return new Vector2(MathF.Round(offset.X), MathF.Round(offset.Y));
            }
        }

        /// <summary>Zooms by one step, or not if there's none left.</summary>
        /// <param name="direction">1 for larger, and -1 for smaller.</param>
        /// <param name="position">What stays where it is on the screen. Without one, the middle.</param>
        public void ZoomBy(int direction, Vector2? position = null)
        {
            int next = Array.IndexOf(zoomSteps, NearestStep(zoom)) + direction;

            if (next < 0 || next >= zoomSteps.Length)
                return;

            Vector2 at = position ?? ContentBounds.Center;

            ZoomAround(zoomSteps[next], at, at);

            ZoomChanged?.Invoke(zoom);
        }

        /// <summary>Shows an area in the middle, at the largest step it fits at, or else the smallest there is.</summary>
        /// <param name="margin">Around it, in layout units.</param>
        /// <param name="maxZoom">It isn't shown larger than this.</param>
        public void ShowArea(in RectF area, float margin, float maxZoom)
        {
            RectF shown = area;

            bool fits(float step) => shown.Width * step + margin * 2 <= ContentBounds.Width && shown.Height * step + margin * 2 <= ContentBounds.Height;

            center = area.Center;

            SetZoom(zoomSteps.LastOrDefault(step => step <= maxZoom && fits(step), zoomSteps[0]));

            ZoomChanged?.Invoke(zoom);
        }

        float NearestStep(float wanted) => zoomSteps.MinBy(step => Math.Abs(step - wanted));

        void SetZoom(float newZoom)
        {
            zoom = newZoom;

            HandleZoom();
            InvalidateVisual();
        }

        /// <summary>Zooms, and brings what's at one place on the screen to another.</summary>
        void ZoomAround(float newZoom, Vector2 from, Vector2 to)
        {
            Vector2 there = center + (from - ContentBounds.Center) / zoom;

            SetZoom(newZoom);

            center = there - (to - ContentBounds.Center) / zoom;
        }

        void PanTo(Vector2 position, ref Vector2 last)
        {
            center -= (position - last) / zoom;
            last = position;

            InvalidateVisual();
        }

        // ---- for the derived class ----

        /// <summary>The zoom has changed, also to one between the steps while two fingers move.</summary>
        protected virtual void HandleZoom()
        {
        }

        /// <summary>The left button or a finger presses. Return true to take it; otherwise dragging pans.</summary>
        protected virtual bool HandlePress(Vector2 position) => false;

        /// <summary>A press that was taken has moved. Return false to give it up: it pans from here on.</summary>
        protected virtual bool HandleDrag(Vector2 position) => true;

        /// <summary>A press has ended, whether it was taken or not.</summary>
        protected virtual void HandleRelease(Vector2 position, bool isDoubleTap)
        {
        }

        /// <summary>A press won't be released: it was lost, or a second finger came.</summary>
        protected virtual void HandleCancel()
        {
        }

        // ---- input ----

        public override bool HandleMouseWheel(int delta)
        {
            // what's being dragged stays under the mouse
            if (fingers.Count > 0 || middleDragPosition != null)
                return true;

            // the other way: what's left of a notch doesn't count any more
            if (Math.Sign(delta) != Math.Sign(wheel))
                wheel = 0;

            wheel += delta;

            while (Math.Abs(wheel) >= WheelNotch)
            {
                int direction = Math.Sign(wheel);

                wheel -= direction * WheelNotch;

                ZoomBy(direction, Layout.Current.InputManager.MousePosition);
            }

            return true;
        }

        public override bool HandleSecondaryButton(MouseButton button, ETouchState state, in Vector2 position)
        {
            if (button != MouseButton.Middle)
                return base.HandleSecondaryButton(button, state, position);

            switch (state)
            {
                case ETouchState.Pressed:
                    middleDragPosition = position;
                    break;

                case ETouchState.Moved:
                    if (middleDragPosition is Vector2 last)
                    {
                        PanTo(position, ref last);

                        middleDragPosition = last;
                    }
                    break;

                case ETouchState.Released:
                case ETouchState.Invalid:
                    middleDragPosition = null;
                    break;
            }

            return true;
        }

        public override bool HandleTouch(in Touch touch)
        {
            if (touch.TouchState == ETouchState.Pressed && fingers.Count > 0)
            {
                // a third finger does nothing
                if (fingers.Count == 1)
                {
                    CaptureTouch(touch);

                    fingers[touch.TouchID] = touch.Position;
                    isPinch = true;

                    HandleCancel();
                }

                return true;
            }

            if (isPinch)
            {
                HandlePinchTouch(touch);

                return true;
            }

            // seen for every touch state, so it can count the taps
            bool isDoubleTap = IsDoubleTap(touch, this);

            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    CaptureTouch(touch);

                    fingers[touch.TouchID] = touch.Position;
                    lastDragPosition = touch.Position;
                    isTaken = HandlePress(touch.Position);
                    break;

                case ETouchState.Moved:
                    if (fingers.ContainsKey(touch.TouchID))
                    {
                        fingers[touch.TouchID] = touch.Position;

                        isTaken = isTaken && HandleDrag(touch.Position);

                        if (!isTaken)
                            PanTo(touch.Position, ref lastDragPosition);
                    }
                    break;

                case ETouchState.Released:
                    if (fingers.Remove(touch.TouchID))
                    {
                        ReleaseTouch(touch.TouchID);

                        HandleRelease(touch.Position, isDoubleTap);
                    }
                    break;

                case ETouchState.Invalid:
                    if (fingers.Remove(touch.TouchID))
                    {
                        ReleaseTouch(touch.TouchID);

                        HandleCancel();
                    }
                    break;
            }

            return true;
        }

        /// <summary>Handles what the fingers do once there have been two, until all are lifted.</summary>
        void HandlePinchTouch(in Touch touch)
        {
            if (!fingers.ContainsKey(touch.TouchID))
                return;

            switch (touch.TouchState)
            {
                case ETouchState.Moved:
                    if (fingers.Count == 2)
                        Pinch(touch.TouchID, touch.Position);
                    else
                    {
                        fingers[touch.TouchID] = touch.Position;

                        PanTo(touch.Position, ref lastDragPosition);
                    }
                    break;

                case ETouchState.Released:
                case ETouchState.Invalid:
                    ReleaseTouch(touch.TouchID);

                    if (fingers.Count == 2)
                        EndPinch(touch.TouchID);
                    else
                    {
                        fingers.Remove(touch.TouchID);
                        isPinch = false;
                    }
                    break;
            }
        }

        /// <summary>One of two fingers moved: what's between them stays there.</summary>
        void Pinch(int finger, Vector2 position)
        {
            (Vector2 middleBefore, float distanceBefore) = MeasureFingers();

            fingers[finger] = position;

            (Vector2 middle, float distance) = MeasureFingers();

            ZoomAround(Math.Clamp(zoom * distance / distanceBefore, zoomSteps[0], zoomSteps[^1]), middleBefore, middle);
        }

        (Vector2 Middle, float Distance) MeasureFingers()
        {
            Vector2[] places = [.. fingers.Values];

            return ((places[0] + places[1]) / 2, Math.Max(MinPinchDistance, Vector2.Distance(places[0], places[1])));
        }

        /// <summary>One of two fingers is lifted: goes to the nearest step. The other can go on panning.</summary>
        void EndPinch(int finger)
        {
            (Vector2 middle, _) = MeasureFingers();

            ZoomAround(NearestStep(zoom), middle, middle);

            fingers.Remove(finger);
            lastDragPosition = fingers.Values.Single();

            ZoomChanged?.Invoke(zoom);
        }
    }
}
