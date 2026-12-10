using System;
using System.Numerics;

namespace UILayout
{
    /// <summary>
    /// A knob for a value from 0 to 1 (<see cref="IValueControl"/>). Drag up to raise it and down to lower it
    /// (<see cref="DragRange"/> units for the whole range), or turn the mouse wheel or press the arrow keys over it; hold
    /// Shift or Ctrl for fine adjustment (<see cref="ControlInput"/>); double-click for the default.
    /// Its images (the theme's knob images) are a soft shadow, a body with a soft light on top, a ring and a pointer turned
    /// over <see cref="SweepDegrees"/> (270 by default), tinted from the layout's theme; the ring takes the accent color
    /// on hover and while editing. A theme without one of the images (an app's own knob with no highlight, say) draws the
    /// knob without it.
    /// </summary>
    public class Knob : Dock, IValueControl
    {
        float sweepDegrees = 270;

        ImageElement shadow;
        ImageElement body;
        ImageElement highlight;
        ImageElement ring;
        RotatingImageElement pointer;
        double value = -1;

        // The drag's anchor: the touch position and value it moves from, re-taken when fine adjustment starts or stops
        float anchorPosition;
        double anchorValue;
        bool anchorFine;

        public Knob()
        {
            // The images' size, rather than stretched (a Dock's default)
            HorizontalAlignment = EHorizontalAlignment.Center;
            VerticalAlignment = EVerticalAlignment.Center;

            UITheme theme = Layout.Current.Theme;

            RingColor = theme.Border;
            ActiveRingColor = theme.Accent;

            shadow = new ImageElement(theme.KnobShadow)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Color = new UIColor(0, 0, 0, 160)
            };

            body = new ImageElement(theme.KnobBody)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                // Between the surface and border colors: lighter than input fields, so it stands off the background
                Color = UIColor.Lerp(theme.Surface, theme.Border, 0.6f)
            };

            highlight = new ImageElement(theme.KnobHighlight)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center
            };

            ring = new ImageElement(theme.KnobRing)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Color = RingColor
            };

            pointer = new RotatingImageElement(theme.KnobPointer)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Color = theme.Text
            };

            // Only the images the theme has (their colors can still be set)
            if (shadow.Image != null)
                Children.Add(shadow);

            if (body.Image != null)
                Children.Add(body);

            if (highlight.Image != null)
                Children.Add(highlight);

            if (ring.Image != null)
                Children.Add(ring);

            if (pointer.Image != null)
                Children.Add(pointer);

            Value = 0.5;
        }

        public double Value
        {
            get { return value; }

            set
            {
                value = Math.Clamp(value, 0, 1);

                if (value == this.value)
                    return;

                this.value = value;

                UpdatePointer();
            }
        }

        /// <summary>
        /// How far the pointer turns from the lowest value to the highest, in degrees, centered on straight up (270 by
        /// default: from 135 degrees left of up to 135 right).
        /// </summary>
        public float SweepDegrees
        {
            get { return sweepDegrees; }

            set
            {
                if (value == sweepDegrees)
                    return;

                sweepDegrees = value;

                UpdatePointer();
            }
        }

        void UpdatePointer()
        {
            pointer.Rotation = MathUtil.ToRadians((float)((value - 0.5) * sweepDegrees));

            Layout.Current.AddDirtyRect(ContentBounds);
        }

        public double DefaultValue { get; set; } = 0.5;

        public int StepCount { get; set; }

        public bool IsEditing { get; private set; }

        public Action EditStarted { get; set; }
        public Action ValueChanged { get; set; }
        public Action EditEnded { get; set; }

        /// <summary>How far (layout units) a drag goes for the whole range.</summary>
        public float DragRange { get; set; } = 200;

        public UIColor ShadowColor
        {
            get { return shadow.Color; }
            set { shadow.Color = value; }
        }

        public UIColor BodyColor
        {
            get { return body.Color; }
            set { body.Color = value; }
        }

        public UIColor PointerColor
        {
            get { return pointer.Color; }
            set { pointer.Color = value; }
        }

        /// <summary>The ring's color, and its color on hover and while editing.</summary>
        public UIColor RingColor
        {
            get { return ringColor; }

            set
            {
                ringColor = value;

                UpdateColors();
            }
        }

        public UIColor ActiveRingColor
        {
            get { return activeRingColor; }

            set
            {
                activeRingColor = value;

                UpdateColors();
            }
        }

        UIColor ringColor;
        UIColor activeRingColor;

        // The ring for the mouse over it or not
        public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
            UpdateColors();
        }

        // Shows hover and editing (the ring's color): called as they change, and as the colors are set. A changed color
        // makes the ring dirty.
        void UpdateColors()
        {
            // The colors are set as it's built, before the ring exists
            if (ring == null)
                return;

            ring.Color = (IsEditing || IsMouseOver) ? activeRingColor : ringColor;
        }

        // A value from the user, reported if it changed
        void Change(double newValue)
        {
            double before = value;

            Value = ControlInput.Snap(newValue, StepCount);

            if ((value != before) && (ValueChanged != null))
                ValueChanged();
        }

        public override bool HandleTouch(in Touch touch)
        {
            // Seen for every touch state, so it can count the taps
            bool doubleTap = IsDoubleTap(touch, this);

            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    CaptureTouch(touch);

                    IsEditing = true;

                    UpdateColors();

                    anchorPosition = touch.Position.Y;
                    anchorValue = value;
                    anchorFine = ControlInput.IsFine;

                    if (EditStarted != null)
                        EditStarted();
                    break;

                case ETouchState.Moved:
                case ETouchState.Held:
                    if (IsEditing)
                    {
                        bool fine = ControlInput.IsFine;

                        // Fine pressed or released mid-drag: go on from here at the new speed
                        if (fine != anchorFine)
                        {
                            anchorPosition = touch.Position.Y;
                            anchorValue = value;
                            anchorFine = fine;
                        }

                        float delta = (anchorPosition - touch.Position.Y) / DragRange;

                        if (fine)
                            delta *= ControlInput.FineScale;

                        Change(anchorValue + delta);
                    }
                    break;

                case ETouchState.Released:
                case ETouchState.Invalid:
                    if (IsEditing)
                    {
                        if (doubleTap)
                            Change(DefaultValue);

                        IsEditing = false;

                        UpdateColors();

                        ReleaseTouch();

                        if (EditEnded != null)
                            EditEnded();
                    }
                    break;
            }

            return true;
        }

        public override bool HandleMouseWheel(int delta)
        {
            if (!IsEditing)
                Step(delta);

            return true;
        }

        // The arrow keys while hovered, as wheel notches
        public override bool HandleMouseOverInput(InputManager inputManager)
        {
            int notches = ControlInput.KeyNotches(inputManager);

            if (notches == 0)
                return false;

            if (!IsEditing)
                Step(notches * 120);

            return true;
        }

        // A wheel or key change, as one edit
        void Step(int delta)
        {
            if (EditStarted != null)
                EditStarted();

            Change(ControlInput.WheelValue(value, delta, StepCount));

            if (EditEnded != null)
                EditEnded();
        }
    }
}
