using System;
using System.Numerics;
using UILayout.Windowing;

namespace UILayout
{
    public enum EHorizontalAlignment
    {
        /// <summary>
        /// What suits the element where it is: its container decides (<see cref="UIElement.GetAutoHorizontalAlignment"/>). At the
        /// left, unless the container does something else.
        /// </summary>
        Auto,
        Left,
        Right,
        Center,
        Stretch,
        Absolute
    }

    public enum EVerticalAlignment
    {
        /// <summary>
        /// What suits the element where it is: its container decides (<see cref="UIElement.GetAutoVerticalAlignment"/>). Centered in
        /// a <see cref="HorizontalStack"/>. Elsewhere at the top, or centered for a framed button, a drop-down or a text box.
        /// </summary>
        Auto,
        Top,
        Bottom,
        Center,
        Stretch,
        Absolute
    }

    public struct LayoutPadding
    {
        public float Left { get; set; }
        public float Top { get; set; }
        public float Right { get; set; }
        public float Bottom { get; set; }

        public static implicit operator LayoutPadding(float padding)
        {
            return new LayoutPadding(padding);
        }

        public static implicit operator LayoutPadding((float X, float Y) padding)
        {
            return new LayoutPadding(padding.X, padding.Y);
        }

        public static implicit operator LayoutPadding((float Left, float Top, float Right, float Bottom) padding)
        {
            return new LayoutPadding(padding.Left, padding.Top, padding.Right, padding.Bottom);
        }

        public LayoutPadding(float padding)
        {
            Left = Top = Right = Bottom = padding;
        }

        public LayoutPadding(float leftRight, float topBottom)
        {
            Left = Right = leftRight;
            Top = Bottom = topBottom;
        }

        public LayoutPadding(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public RectF ShrinkRectangle(RectF toShrink)
        {
            return new RectF(toShrink.Left + Left, toShrink.Top + Top, toShrink.Width - (Left + Right), toShrink.Height - (Top + Bottom));
        }

        public RectF PadRectangle(RectF toShrink)
        {
            return new RectF(toShrink.Left - Left, toShrink.Top - Top, toShrink.Width + (Left + Right), toShrink.Height + (Top + Bottom));
        }
    }

    public partial class UIElement
    {
        internal RectF layoutBounds;
        internal RectF contentBounds;

        bool visible = true;

        /// <summary>
        /// Whether the element is laid out and drawn. A change redraws where the element is; one that changes the
        /// space it takes (shown in a stack, say) still needs a layout.
        /// </summary>
        public bool Visible
        {
            get { return visible; }

            set
            {
                if (visible == value)
                    return;

                visible = value;

                InvalidateVisual();
            }
        }

        /// <summary>
        /// Whether the element (and what's in it) can be under the mouse or a touch: when false, it's drawn but hover,
        /// touches and drops pass to what's beneath it, as WPF's IsHitTestVisible (an overlay showing a cue).
        /// </summary>
        public bool HitTestVisible { get; set; } = true;

        /// <summary>
        /// Text shown in a small popup near the mouse after it rests over the element a moment (<see
        /// cref="Layout.ToolTipDelay"/>), or null for none. The deepest element under the mouse with a tooltip shows
        /// its own. A press hides it until the mouse leaves the element.
        /// </summary>
        public string ToolTip { get; set; }

        /// <summary>
        /// The tooltip to show now (by default <see cref="ToolTip"/>), or null for none: asked each update while the
        /// mouse is over the element, so an element can offer one only some of the time (text cut short). Return a
        /// string the element keeps: building one here allocates every frame.
        /// </summary>
        public virtual string GetToolTip()
        {
            return ToolTip;
        }

        /// <summary>Whether what the element draws inside it is cut to its content bounds: for elements that draw
        /// more than fits, such as a scrolling list's partly visible items. Its background isn't affected.</summary>
        public bool ClipToBounds { get; set; }

        /// <summary>Whether the mouse is over this element (or an element inside it), for hover highlights. Updated
        /// once per layout update; false while a popup this element isn't part of is open.</summary>
        public bool IsMouseOver => Layout.Current.IsMouseOver(this);

        UIColor backgroundColor;

        /// <summary>A color filling the element's bounds behind what it draws. A changed color is redrawn.</summary>
        public UIColor BackgroundColor
        {
            get { return backgroundColor; }

            set
            {
                if (backgroundColor == value)
                    return;

                backgroundColor = value;

                InvalidateVisual();
            }
        }

        public LayoutPadding Margin { get; set; }
        public virtual LayoutPadding Padding { get; set; }
        public EHorizontalAlignment HorizontalAlignment { get; set; }
        public EVerticalAlignment VerticalAlignment { get; set; }
        public bool MatchParentHorizontalAlignment { get; set; }
        public bool MatchParentVerticalAlignment { get; set; }

        /// <summary>What <see cref="EHorizontalAlignment.Auto"/> is for this type of element, where its container has no preference.</summary>
        public virtual EHorizontalAlignment DefaultHorizontalAlignment
        {
            get { return EHorizontalAlignment.Left; }
        }

        /// <summary>What <see cref="EVerticalAlignment.Auto"/> is for this type of element, where its container has no preference.</summary>
        public virtual EVerticalAlignment DefaultVerticalAlignment
        {
            get { return EVerticalAlignment.Top; }
        }

        /// <summary>
        /// Whether a stack's <see cref="ListUIElement.MatchAutoSize"/> applies to this type of element: to boxes that look right at
        /// any size (framed buttons, drop-downs, text boxes), not to text, images or knobs.
        /// </summary>
        public virtual bool CanMatchAutoSize
        {
            get { return false; }
        }

        public RectF ContentBounds { get => contentBounds; }
        public RectF LayoutBounds { get => layoutBounds; }
        public float DesiredWidth { get; set; }
        public float DesiredHeight { get; set; }
        public bool AbsorbAllInput { get; set; } = false;
        public bool HaveTouchCapture { get; private set; }
        public Vector2 TouchCaptureStartPosition { get; private set; }
        public int CapturedTouchID { get; private set; }
        public DragDropHandler DragDropHandler { get; set; }

        Vector2 lastDragPosition;
        float totDrag = 0;
        UIElement tapElement;
        long? lastTapTime; // Environment.TickCount64
        Vector2 lastTapPosition;

        public UIElement()
        {
            // Elements take the theme's images and fonts as they're made: made earlier, they'd have none
            if ((Layout.Current == null) || !Layout.Current.IsThemeLoaded)
                throw new InvalidOperationException("UILayout elements are made after the layout is attached to its " +
                    "window or editor (after new LayoutWindow(...), or in SetHost): the theme's images and fonts load then");

            BackgroundColor = new UIColor(0, 0, 0, 0);
        }

        public void GetSize(out float width, out float height)
        {
            if ((HorizontalAlignment == EHorizontalAlignment.Absolute) || (VerticalAlignment == EVerticalAlignment.Absolute))
            {
                width = 0;
                height = 0;
            }
            else
            {
                GetContentSize(out width, out height);

                if (DesiredWidth != 0)
                {
                    width = DesiredWidth;
                }

                if (DesiredHeight != 0)
                {
                    height = DesiredHeight;
                }

                width += Margin.Left + Margin.Right + Padding.Left + Padding.Right;
                height += Margin.Top + Margin.Bottom + Padding.Top + Padding.Bottom;
            }
        }

        protected virtual void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;
        }

        /// <summary>
        /// How a child whose HorizontalAlignment is Auto is aligned in this element. By default as its type has it
        /// (<see cref="DefaultHorizontalAlignment"/>); a container with a preference overrides it.
        /// </summary>
        public virtual EHorizontalAlignment GetAutoHorizontalAlignment(UIElement child)
        {
            return child.DefaultHorizontalAlignment;
        }

        /// <summary>
        /// How a child whose VerticalAlignment is Auto is aligned in this element. By default as its type has it
        /// (<see cref="DefaultVerticalAlignment"/>); a container with a preference overrides it.
        /// </summary>
        public virtual EVerticalAlignment GetAutoVerticalAlignment(UIElement child)
        {
            return child.DefaultVerticalAlignment;
        }

        public virtual void SetBounds(in RectF bounds, UIElement parent)
        {
            if (parent != null)
            {
                if (MatchParentHorizontalAlignment)
                {
                    HorizontalAlignment = parent.HorizontalAlignment;
                }

                if (MatchParentVerticalAlignment)
                {
                    VerticalAlignment = parent.VerticalAlignment;
                }
            }

            if (!Visible)
                return;

            float layoutWidth;
            float layoutHeight;

            if ((HorizontalAlignment == EHorizontalAlignment.Absolute) || (VerticalAlignment == EVerticalAlignment.Absolute))
            {
                GetContentSize(out layoutWidth, out layoutHeight);

                if (DesiredWidth != 0)
                {
                    layoutWidth = DesiredWidth;
                }

                if (DesiredHeight != 0)
                {
                    layoutHeight = DesiredHeight;
                }

                layoutWidth += Padding.Left + Padding.Right;
                layoutHeight += Padding.Top + Padding.Bottom;
            }
            else
            {
                GetSize(out layoutWidth, out layoutHeight);
            }

            float layoutLeft = 0;
            float layoutTop = 0;

            EHorizontalAlignment horizontalAlignment = HorizontalAlignment;
            EVerticalAlignment verticalAlignment = VerticalAlignment;

            if (horizontalAlignment == EHorizontalAlignment.Auto)
                horizontalAlignment = (parent != null) ? parent.GetAutoHorizontalAlignment(this) : DefaultHorizontalAlignment;

            if (verticalAlignment == EVerticalAlignment.Auto)
                verticalAlignment = (parent != null) ? parent.GetAutoVerticalAlignment(this) : DefaultVerticalAlignment;

            switch (horizontalAlignment)
            {
                case EHorizontalAlignment.Left:
                    layoutLeft = bounds.Left;
                    break;

                case EHorizontalAlignment.Right:
                    layoutLeft = bounds.Right - layoutWidth;
                    break;

                case EHorizontalAlignment.Center:
                    layoutLeft = bounds.Left + (bounds.Width - layoutWidth) / 2;
                    break;

                case EHorizontalAlignment.Stretch:
                    layoutLeft = bounds.Left;
                    layoutWidth = bounds.Width;
                    break;

                case EHorizontalAlignment.Absolute:
                    layoutLeft = bounds.Left;
                    break;
            }

            switch (verticalAlignment)
            {
                case EVerticalAlignment.Top:
                    layoutTop = bounds.Top;
                    break;

                case EVerticalAlignment.Bottom:
                    layoutTop = bounds.Bottom - layoutHeight;
                    break;

                case EVerticalAlignment.Center:
                    layoutTop = bounds.Top + (bounds.Height - layoutHeight) / 2;
                    break;

                case EVerticalAlignment.Stretch:
                    layoutTop = bounds.Top;
                    layoutHeight = bounds.Height;
                    break;

                case EVerticalAlignment.Absolute:
                    layoutTop = bounds.Top;
                    break;
            }

            RectF newLayoutBounds = new RectF(layoutLeft, layoutTop, layoutWidth, layoutHeight);

            if ((HorizontalAlignment == EHorizontalAlignment.Absolute) || (VerticalAlignment == EVerticalAlignment.Absolute))
            {
                newLayoutBounds.X += Margin.Left;
                newLayoutBounds.Y += Margin.Top;
            }
            else
            {
                newLayoutBounds = Margin.ShrinkRectangle(newLayoutBounds);
            }

            RectF newContentBounds = Padding.ShrinkRectangle(newLayoutBounds);

            // Only call UpdateContentLayout if the layout changed
            if (true) //!newLayoutBounds.Equals(LayoutBounds) || !newContentBounds.Equals(ContentBounds))
            {
                layoutBounds = newLayoutBounds;
                contentBounds = newContentBounds;

                UpdateContentLayout();
            }
        }

        public virtual void UpdateContentLayout()
        {
            InvalidateVisual();
        }

        /// <summary>
        /// Redraws the element at the next draw. It isn't laid out again: for a change that keeps its size (a color, a
        /// state, an image of the same size).
        /// </summary>
        public void InvalidateVisual()
        {
            Layout.Current.AddDirtyRect(layoutBounds);
        }

        public virtual bool HandleTextInput(char c)
        {
            return AbsorbAllInput;
        }

        public virtual bool HandleTouch(in Touch touch)
        {
            if (DragDropHandler != null)
            {
                return DragDropHandler.HandleTouch(touch);
            }

            return AbsorbAllInput;
        }

        public void CaptureTouch(in Touch touch)
        {
            if (Layout.Current.CaptureTouch(touch.TouchID, this))
            {
                HaveTouchCapture = true;
                CapturedTouchID = touch.TouchID;

                TouchCaptureStartPosition = touch.Position;
            }
        }

        public void ReleaseTouch()
        {
            ReleaseTouch(CapturedTouchID);
        }

        public void ReleaseTouch(int touchID)
        {
            HaveTouchCapture = false;
            Layout.Current.ReleaseTouch(touchID, this);
        }

        /// <summary>Whether the touch ends a tap: released on the element it was pressed on, without having been dragged.</summary>
        protected bool IsTap(in Touch touch, UIElement element)
        {
            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    lastDragPosition = touch.Position;
                    totDrag = 0;
                    tapElement = element;
                    break;
                case ETouchState.Moved:
                    if (element == tapElement)
                    {
                        totDrag += Vector2.Distance(touch.Position, lastDragPosition);

                        lastDragPosition = touch.Position;
                    }
                    break;
                case ETouchState.Released:
                    if (element == tapElement)
                    {
                        tapElement = null;

                        // A quick drag may have been released with no move seen
                        totDrag += Vector2.Distance(touch.Position, lastDragPosition);

                        if (totDrag < 5)
                        {
                            return true;
                        }
                    }
                    break;
                case ETouchState.Invalid:
                    tapElement = null;
                    break;
            }

            return false;
        }

        /// <summary>Whether the touch ends the second of two quick taps in one place (a third starts over).</summary>
        public bool IsDoubleTap(in Touch touch, UIElement element)
        {
            if (IsTap(touch, element))
            {
                long now = Environment.TickCount64;

                if ((lastTapTime != null) && ((now - lastTapTime) < 500) && (Vector2.Distance(touch.Position, lastTapPosition) < 5))
                {
                    lastTapTime = null;

                    return true;
                }

                lastTapTime = now;
                lastTapPosition = touch.Position;
            }

            return false;
        }

        public virtual void HandleInput(InputManager inputManager)
        {

        }

        /// <summary>
        /// A mouse button other than the left one (which makes touches: <see cref="HandleTouch"/>) was pressed while the mouse is over the
        /// element (or an element inside it that didn't use it). Returns whether the element takes it; if not, the element containing it
        /// is asked next.
        ///
        /// The element that takes the press then gets that button's moves and its release, also outside its bounds (Moved, Released, or
        /// Invalid if the button got lost: that isn't a click). What it returns for those doesn't matter.
        /// </summary>
        /// <param name="button">Right, Middle, Back or Forward.</param>
        /// <param name="state">Pressed, Moved, Released or Invalid.</param>
        /// <param name="position">Where the mouse is, in layout units.</param>
        public virtual bool HandleSecondaryButton(MouseButton button, ETouchState state, in Vector2 position)
        {
            return false;
        }

        /// <summary>
        /// The mouse wheel turned while the mouse is over the element (or an element inside it that didn't use the
        /// wheel). Delta: 120 per notch, positive away from the user. Returns whether the element used it; if not, the
        /// element containing it is asked next.
        /// </summary>
        public virtual bool HandleMouseWheel(int delta)
        {
            return false;
        }

        /// <summary>
        /// Keys while the mouse is over the element (or an element inside it that didn't use them) and no element has
        /// keyboard focus: a control adjusted from the keyboard while hovered (<see cref="ControlInput.KeyNotches"/>).
        /// Called each update. Returns whether the element used the keys; if not, the element containing it is asked
        /// next.
        /// </summary>
        public virtual bool HandleMouseOverInput(InputManager inputManager)
        {
            return false;
        }

        /// <summary>
        /// The mouse moved and is still over the element (in a <see cref="Layout.Update"/>). An element that looks
        /// different depending on where in it the mouse is (as a list highlighting the item under the mouse) changes
        /// its look here, and adds the area that changed unless its setters do.
        /// </summary>
        public virtual void HandleMouseMoveOver(in Vector2 lastPosition, in Vector2 position)
        {
        }

        /// <summary>
        /// The mouse came over the element (isOver), or left it (also when a popup opens over it, or the element is
        /// hidden or moved away from under it), in a <see cref="Layout.Update"/>. <see cref="IsMouseOver"/> already has
        /// the new state. An element that looks different with the mouse over it changes its look here (only here and
        /// as its other states change, never as it draws), and adds the area that changes unless its setters do (a
        /// changed image or frame color is redrawn). Most elements look the same, and do nothing.
        /// </summary>
        public virtual void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
        {
        }

        /// <summary>
        /// The element got keyboard focus (hasFocus) or lost it (<see cref="Layout.SetFocus"/>): keys and typed text now
        /// go to it, or no longer do. An element that looks different with focus updates its look (and so its dirty
        /// area) here.
        /// </summary>
        public virtual void HandleFocusChanged(bool hasFocus)
        {
        }

        /// <summary>
        /// Starts dragging the object, shown by a ghost of what's dragged: the theme's frame with the accent border, the
        /// size of the object when it's an element (as a list's dragged child), otherwise of this element. It keeps
        /// where it was grabbed (where the touch was pressed on it), so begin the drag while handling the touch.
        /// </summary>
        public void BeginDrag(int touchID, object obj)
        {
            Layout layout = Layout.Current;
            RectF bounds = (obj is UIElement element) ? element.LayoutBounds : LayoutBounds;

            layout.BeginDrag(this, touchID, obj, layout.DragGhost(bounds), bounds.X - layout.TouchPressPosition.X,
                bounds.Y - layout.TouchPressPosition.Y);
        }

        public void BeginDrag(int touchID, object obj, UIImage image)
        {
            BeginDrag(touchID, obj, image, -image.LogicalWidth / 2, -image.LogicalHeight / 2);
        }

        public void BeginDrag(int touchID, object obj, UIImage image, float imageXOffset, float imageYOffset)
        {
            Layout.Current.BeginDrag(this, touchID, obj, image, imageXOffset, imageYOffset);
        }

        public virtual UIElement AcceptsDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            if (DragDropHandler != null)
                return DragDropHandler.AcceptsDrop(dragElement, dropObject, touch);

            return null;
        }

        public virtual bool HandleDrop(UIElement dragElement, object dropObject, in Touch touch)
        {
            if (DragDropHandler != null)
                return DragDropHandler.HandleDrop(dragElement, dropObject, touch);

            return false;
        }

        public virtual void HandleDragCompleted(object dropObject)
        {
            if (DragDropHandler != null)
                DragDropHandler.HandleDragCompleted(dropObject);
        }

        public virtual void HandleDragCancelled(object dropObject)
        {
            if (DragDropHandler != null)
                DragDropHandler.HandleDragCancelled(dropObject);
        }

        /// <summary>
        /// This element became the drop target of a drag (isTarget), or stopped being it (<see cref="Layout.DropTarget"/>).
        /// It's also hovered while it's the target, so its hover look shows by default; a handler can show more (where
        /// the drop would go).
        /// </summary>
        public virtual void HandleDropTargetChanged(bool isTarget, object dropObject)
        {
            if (DragDropHandler != null)
                DragDropHandler.HandleDropTargetChanged(this, isTarget, dropObject);
        }

        /// <summary>A drag moved (or held) over this element while it's the drop target: a handler can follow it.</summary>
        public virtual void HandleDragOver(object dropObject, in Touch touch)
        {
            if (DragDropHandler != null)
                DragDropHandler.HandleDragOver(this, dropObject, touch);
        }

        public void Draw()
        {
            if (!Visible)
                return;

            // Don't draw if we aren't in the diry rectangle
            if (!Layout.Current.HaveDirty || !Layout.Current.DirtyRect.Intersects(layoutBounds))
                return;

            if (BackgroundColor.A > 0)
            {
                Layout.Current.GraphicsContext.DrawRectangle(LayoutBounds, BackgroundColor);
            }

            if (!ClipToBounds)
            {
                DrawContents();

                return;
            }

            GraphicsContext2D graphicsContext = Layout.Current.GraphicsContext;

            graphicsContext.PushClip(ContentBounds);

            DrawContents();

            graphicsContext.PopClip();
        }

        protected virtual void DrawContents()
        {

        }
    }
}
