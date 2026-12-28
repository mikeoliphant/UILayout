using System;
using System.Numerics;

namespace UILayout
{
    /// <summary>Two elements, one above the other, with a divider between them to drag (see <see cref="SplitPanel"/>).</summary>
    public class VerticalSplitPanel : SplitPanel
    {
        public VerticalSplitPanel(UIElement upper, UIElement lower)
            : base(upper, lower, isVertical: true)
        {
        }
    }

    /// <summary>Two elements side by side, with a divider between them to drag (see <see cref="SplitPanel"/>).</summary>
    public class HorizontalSplitPanel : SplitPanel
    {
        public HorizontalSplitPanel(UIElement left, UIElement right)
            : base(left, right, isVertical: false)
        {
        }
    }

    /// <summary>
    /// Two elements that share the panel's room, with a divider between them to drag: a <see cref="VerticalSplitPanel"/> or a
    /// <see cref="HorizontalSplitPanel"/>. Put one in the other for more than two.
    ///
    /// Until the divider is dragged, both have their usual size, and the room beyond that evens them out. After that they keep
    /// the shares they were given as the panel is resized. A double click on the divider goes back.
    ///
    /// An element with <see cref="UIElement.Visible"/> false leaves all the room to the other, without a divider (lay the panel out
    /// after changing it). One made smaller than its content draws past its bounds, unless it clips (<see cref="UIElement.ClipToBounds"/>)
    /// or its least size prevents it.
    /// </summary>
    public abstract class SplitPanel : ListUIElement
    {
        readonly bool isVertical;
        readonly UIElement first;
        readonly UIElement second;
        readonly Divider divider;

        float? share;
        float? defaultShare;
        float dividerSize = 9;
        bool showGrip = true;
        bool showLine = true;
        float minFirstSize = 70;
        float minSecondSize = 70;

        internal SplitPanel(UIElement first, UIElement second, bool isVertical)
        {
            this.first = first;
            this.second = second;
            this.isVertical = isVertical;

            HorizontalAlignment = EHorizontalAlignment.Stretch;
            VerticalAlignment = EVerticalAlignment.Stretch;

            // They take the sizes they're given
            if (isVertical)
            {
                first.VerticalAlignment = EVerticalAlignment.Stretch;
                second.VerticalAlignment = EVerticalAlignment.Stretch;
            }
            else
            {
                first.HorizontalAlignment = EHorizontalAlignment.Stretch;
                second.HorizontalAlignment = EHorizontalAlignment.Stretch;
            }

            divider = new Divider(this);

            Children.Add(first);
            Children.Add(divider);
            Children.Add(second);
        }

        /// <summary>
        /// The first element's part of the room (the upper or left one), from 0 to 1, or null until the divider is dragged. An app
        /// can save it (<see cref="ShareChanged"/>) and set it the next time.
        /// </summary>
        public float? Share
        {
            get { return share; }

            set
            {
                share = ClampShare(value);

                UpdateContentLayout();
            }
        }

        /// <summary>
        /// The first element's part of the room until the divider is dragged, and after a double click on it. Null (the default):
        /// by the elements' usual sizes.
        /// </summary>
        public float? DefaultShare
        {
            get { return defaultShare; }

            set
            {
                defaultShare = ClampShare(value);

                UpdateContentLayout();
            }
        }

        /// <summary>The least the first element (the upper or left one) can be made (70 by default), while there is room for both.</summary>
        public float MinFirstSize
        {
            get { return minFirstSize; }

            set
            {
                minFirstSize = Math.Max(value, 0);

                UpdateContentLayout();
            }
        }

        /// <summary>The least the second element (the lower or right one) can be made (70 by default), while there is room for both.</summary>
        public float MinSecondSize
        {
            get { return minSecondSize; }

            set
            {
                minSecondSize = Math.Max(value, 0);

                UpdateContentLayout();
            }
        }

        /// <summary>The width of the strip that can be dragged (9 by default). The line drawn in it is thinner.</summary>
        public float DividerSize
        {
            get { return dividerSize; }

            set
            {
                dividerSize = Math.Max(value, 0);

                UpdateContentLayout();
            }
        }

        /// <summary>
        /// Whether the divider has a line along its whole length (true by default). Without it there's only the grip, which is enough
        /// between two elements with outlines of their own, such as a <see cref="Section"/>. It can be dragged all the same.
        /// </summary>
        public bool ShowLine
        {
            get { return showLine; }

            set
            {
                showLine = value;

                divider.InvalidateVisual();
            }
        }

        /// <summary>Whether the divider has a grip in its middle, to show that it can be dragged (on by default).</summary>
        public bool ShowGrip
        {
            get { return showGrip; }

            set
            {
                showGrip = value;

                divider.InvalidateVisual();
            }
        }

        /// <summary>The user moved the divider (called as it's dragged) or double clicked it: <see cref="Share"/> has changed.</summary>
        public Action ShareChanged { get; set; }

        static float? ClampShare(float? value)
        {
            return (value != null) ? Math.Clamp(value.Value, 0, 1) : null;
        }

        bool HaveBoth { get { return first.Visible && second.Visible; } }

        float ContentStart { get { return isVertical ? ContentBounds.Top : ContentBounds.Left; } }

        // What the two elements share
        float Room { get { return Math.Max((isVertical ? ContentBounds.Height : ContentBounds.Width) - DividerSize, 0); } }

        protected override void GetContentSize(out float width, out float height)
        {
            width = 0;
            height = 0;

            if (first.Visible)
                first.GetSize(out width, out height);

            if (!second.Visible)
                return;

            second.GetSize(out float secondWidth, out float secondHeight);

            float between = 0;

            if (first.Visible)
            {
                between = DividerSize;

                if (isVertical)
                {
                    height = Math.Max(height, minFirstSize);
                    secondHeight = Math.Max(secondHeight, minSecondSize);
                }
                else
                {
                    width = Math.Max(width, minFirstSize);
                    secondWidth = Math.Max(secondWidth, minSecondSize);
                }
            }

            if (isVertical)
            {
                width = Math.Max(width, secondWidth);
                height += between + secondHeight;
            }
            else
            {
                width += between + secondWidth;
                height = Math.Max(height, secondHeight);
            }
        }

        public override void UpdateContentLayout()
        {
            base.UpdateContentLayout();

            divider.Visible = HaveBoth;

            if (!HaveBoth)
            {
                // Hidden ones aren't laid out
                first.SetBounds(ContentBounds, this);
                second.SetBounds(ContentBounds, this);

                return;
            }

            float firstSize = GetFirstSize();

            first.SetBounds(Part(0, firstSize), this);
            divider.SetBounds(Part(firstSize, DividerSize), this);
            second.SetBounds(Part(firstSize + DividerSize, Room - firstSize), this);
        }

        // The panel's full width or height, from start on
        RectF Part(float start, float size)
        {
            if (isVertical)
                return new RectF(ContentBounds.Left, ContentBounds.Top + start, ContentBounds.Width, size);

            return new RectF(ContentBounds.Left + start, ContentBounds.Top, size, ContentBounds.Height);
        }

        float GetFirstSize()
        {
            float? wanted = share ?? defaultShare;

            float size = (wanted != null) ? (Room * wanted.Value) : GetUsualFirstSize();

            return ClampFirstSize(MathF.Round(size));
        }

        // Half of the room, unless one of them needs more: the first one before the second
        float GetUsualFirstSize()
        {
            float firstUsual = UsualSize(first);
            float secondUsual = UsualSize(second);

            return Math.Max(Math.Min(Room / 2, Room - secondUsual), firstUsual);
        }

        float UsualSize(UIElement element)
        {
            element.GetSize(out float width, out float height);

            return isVertical ? height : width;
        }

        float ClampFirstSize(float size)
        {
            float least = minFirstSize;
            float leastSecond = minSecondSize;

            // No room for both at their least: they share what there is, in proportion
            if ((least + leastSecond) > Room)
                return Room * (least / (least + leastSecond));

            return Math.Clamp(size, least, Room - leastSecond);
        }

        void MoveDivider(float position)
        {
            if (Room <= 0)
                return;

            share = ClampFirstSize(position - ContentStart) / Room;

            UpdateContentLayout();

            ShareChanged?.Invoke();
        }

        void ResetDivider()
        {
            share = null;

            UpdateContentLayout();

            ShareChanged?.Invoke();
        }

        class Divider : UIElement
        {
            const float LineSize = 1;
            const float ActiveLineSize = 3;
            const float GripSize = 5;
            const float GripLength = 40;

            readonly SplitPanel panel;

            // From its start to where it was taken
            float dragOffset;

            public Divider(SplitPanel panel)
            {
                this.panel = panel;

                HorizontalAlignment = EHorizontalAlignment.Stretch;
                VerticalAlignment = EVerticalAlignment.Stretch;
            }

            protected override void DrawContents()
            {
                base.DrawContents();

                UITheme theme = Layout.Current.Theme;

                bool isActive = HaveTouchCapture || IsMouseOver;
                float size = isActive ? ActiveLineSize : LineSize;

                RectF line = ContentBounds;

                if (panel.isVertical)
                {
                    line.Y += MathF.Floor((line.Height - size) / 2);
                    line.Height = size;
                }
                else
                {
                    line.X += MathF.Floor((line.Width - size) / 2);
                    line.Width = size;
                }

                if (panel.showLine)
                    Layout.Current.GraphicsContext.DrawRectangle(line, isActive ? theme.Accent : theme.Border);

                if (panel.showGrip)
                    DrawGrip(isActive ? theme.Accent : UIColor.Lerp(theme.Border, theme.MutedText, 0.5f));
            }

            void DrawGrip(UIColor color)
            {
                float width = panel.isVertical ? GripLength : GripSize;
                float height = panel.isVertical ? GripSize : GripLength;

                RectF grip = new RectF(ContentBounds.X + MathF.Floor((ContentBounds.Width - width) / 2),
                    ContentBounds.Y + MathF.Floor((ContentBounds.Height - height) / 2), width, height);

                Layout.Current.GraphicsContext.DrawRectangle(grip, color);
            }

            public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
            {
                InvalidateVisual();
            }

            public override bool HandleTouch(in Touch touch)
            {
                // Seen for every touch state, so it can count the taps
                bool doubleTap = IsDoubleTap(touch, this);

                float position = panel.isVertical ? touch.Position.Y : touch.Position.X;

                switch (touch.TouchState)
                {
                    case ETouchState.Pressed:
                        CaptureTouch(touch);

                        dragOffset = position - (panel.isVertical ? LayoutBounds.Top : LayoutBounds.Left);

                        InvalidateVisual();
                        break;

                    case ETouchState.Moved:
                        if (HaveTouchCapture)
                            panel.MoveDivider(position - dragOffset);
                        break;

                    case ETouchState.Released:
                    case ETouchState.Invalid:
                        if (HaveTouchCapture)
                            ReleaseTouch();

                        if (doubleTap)
                            panel.ResetDivider();

                        InvalidateVisual();
                        break;
                }

                return true;
            }
        }
    }
}
