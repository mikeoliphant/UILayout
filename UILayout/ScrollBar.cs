using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace UILayout
{
    public interface IScrollable
    {
        void ScrollBackward();
        void ScrollForward();
        void ScrollPageBackward();
        void ScrollPageForward();

        /// <summary>
        /// Scrolls to the percent (a scroll bar's drag). When it scrolls, it sets its scroll bar's percent to where it
        /// got (<see cref="VerticalScrollBar.SetScrollPercent"/>): that moves the bar.
        /// </summary>
        void SetScrollPercent(float scrollPercent);
    }

    /// <summary>
    /// A <see cref="VerticalScrollBar"/> in a <see cref="Frame"/> (the track, in the theme's background color), with
    /// arrow buttons above and below it that scroll by an item.
    /// </summary>
    public class VerticalScrollBarWithArrows : VerticalStack
    {
        const float ArrowHeight = 20;

        public VerticalScrollBar ScrollBar { get; private set; }

        public VerticalScrollBarWithArrows()
        {
            UITheme theme = Layout.Current.Theme;

            VerticalAlignment = EVerticalAlignment.Stretch;
            ChildSpacing = 2;

            ScrollBar = new VerticalScrollBar()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch
            };

            Frame track = new Frame(ScrollBar)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                FillColor = theme.Background
            };

            Children.Add(new ImageButton(theme.ScrollUpArrow)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                DesiredHeight = ArrowHeight,
                ClickAction = ScrollBar.ScrollBackward
            });

            Children.Add(track);

            Children.Add(new ImageButton(theme.ScrollDownArrow)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                DesiredHeight = ArrowHeight,
                ClickAction = ScrollBar.ScrollForward
            });
        }
    }

    /// <summary>
    /// A vertical scroll bar: the theme's scroll thumb, as long as the part of the list that's in view, at where it is.
    /// It gets no shorter than <see cref="MinThumbLength"/>, however long the list. Drag the thumb, or press above or below it to scroll by a page. The thumb takes the accent color when the
    /// mouse is over it and while it's dragged.
    /// </summary>
    public class VerticalScrollBar : UIElementWrapper
    {
        /// <summary>The shortest the thumb gets, in layout units: long enough to grab.</summary>
        public const float MinThumbLength = 16;

        public IScrollable Scrollable { get; set; }

        float visiblePercent = 1.0f;
        bool inDrag;
        int touchID;
        Vector2 dragStart;
        float scrollPercent = 0.0f;
        float startY;

        NinePatchWrapper bar;

        public VerticalScrollBar()
        {
            UITheme theme = Layout.Current.Theme;

            Child = bar = new Thumb(this, theme.ScrollThumb)
            {
                Padding = new LayoutPadding(0),
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Absolute,
                Color = theme.Border
            };
        }

        // The bar's color for the mouse over it or not, and for a drag: called as they change
        void UpdateColors()
        {
            UITheme theme = Layout.Current.Theme;
            // A changed color makes the bar dirty
            bar.Color = (inDrag || bar.IsMouseOver) ? theme.Accent : theme.Border;
        }

        public void ScrollBackward()
        {
            if (Scrollable != null)
                Scrollable.ScrollBackward();
        }

        public void ScrollForward()
        {
            if (Scrollable != null)
                Scrollable.ScrollForward();
        }

        // The bar is sized and placed by layout (its height and margin): laid out again only for a change
        public void SetVisiblePercent(float visiblePercent)
        {
            if (visiblePercent == this.visiblePercent)
                return;

            this.visiblePercent = visiblePercent;

            UpdateContentLayout();
        }

        public void SetScrollPercent(float scrollPercent)
        {
            if (scrollPercent == this.scrollPercent)
                return;

            this.scrollPercent = scrollPercent;

            UpdateContentLayout();
        }

        public override void UpdateContentLayout()
        {
            // All of it in view (also when there's nothing, or no size yet)
            if (!(visiblePercent < 1.0f))
            {
                bar.DesiredHeight = ContentBounds.Height;

                bar.Margin = new LayoutPadding(0);
            }
            else
            {
                bar.DesiredHeight = Math.Min(Math.Max(visiblePercent * ContentBounds.Height, MinThumbLength), ContentBounds.Height);

                // scrollPercent goes from 0 to what's out of view (1 - visiblePercent), the thumb from end to end
                float room = ContentBounds.Height - bar.DesiredHeight;

                bar.Margin = new LayoutPadding(0, (int)(room * Math.Clamp(scrollPercent / (1.0f - visiblePercent), 0, 1)));
            }

            base.UpdateContentLayout();
        }

        public override bool HandleTouch(in Touch touch)
        {
            switch (touch.TouchState)
            {
                case ETouchState.Pressed:
                    if (touch.Position.Y < bar.ContentBounds.Top)
                    {
                        if (Scrollable != null)
                            Scrollable.ScrollPageBackward();
                    }
                    else if (touch.Position.Y > bar.ContentBounds.Bottom)
                    {
                        if (Scrollable != null)
                            Scrollable.ScrollPageForward();
                    }
                    else
                    {
                        inDrag = true;
                        touchID = touch.TouchID;

                        UpdateColors();

                        dragStart = touch.Position;
                        startY = bar.ContentBounds.Top;

                        CaptureTouch(touch);
                    }
                    break;
                case ETouchState.Moved:
                    if (inDrag)
                    {
                        float deltaY = touch.Position.Y - dragStart.Y;

                        float yOffset = startY + deltaY;

                        if (yOffset < ContentBounds.Top)
                        {
                            yOffset = ContentBounds.Top;
                        }
                        else if ((yOffset + bar.DesiredHeight) > ContentBounds.Bottom)
                        {
                            yOffset = ContentBounds.Bottom - bar.DesiredHeight;
                        }

                        float room = ContentBounds.Height - bar.DesiredHeight;
                        float percent = (room > 0) ? (((yOffset - ContentBounds.Top) / room) * (1.0f - visiblePercent)) : 0;

                        // The list scrolls there, and sets the bar to where it got (when it moved); with nothing to
                        // scroll, the bar just follows
                        if (Scrollable != null)
                            Scrollable.SetScrollPercent(percent);
                        else
                            SetScrollPercent(percent);
                    }
                    break;
                case ETouchState.Released:
                case ETouchState.Invalid:
                    if (touch.TouchID == touchID)
                    {
                        inDrag = false;
                        ReleaseTouch(touchID);

                        // Only the bar's color changes (no longer dragged)
                        UpdateColors();
                    }
                    break;
            }

            return true;
        }

        // The bar, telling the scroll bar when the mouse comes over it or leaves (also when it moves under a still
        // mouse, scrolled)
        class Thumb : NinePatchWrapper
        {
            VerticalScrollBar owner;

            public Thumb(VerticalScrollBar owner, UIImage image)
                : base(image)
            {
                this.owner = owner;
            }

            public override void HandleMouseOverChanged(bool isOver, in Vector2 lastPosition, in Vector2 position)
            {
                owner.UpdateColors();
            }
        }
    }
}
