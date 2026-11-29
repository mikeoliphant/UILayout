namespace UILayout
{
    /// <summary>
    /// The frame most controls are drawn in (buttons, drop-downs, text boxes, popups, sections): the theme's rounded
    /// fill nine-patch with its border nine-patch over it, both in the same bounds, around the content. The fill is in
    /// the theme's surface color and the border in its border color; controls built on it change
    /// <see cref="FillColor"/> and <see cref="BorderColor"/> for hover, pressed and open. Left and top aligned (sized to
    /// its content), unlike the <see cref="Dock"/> it's built on: set Stretch for a frame that fills its room.
    /// </summary>
    public class Frame : Dock
    {
        NinePatchWrapper fill;
        NinePatchWrapper border;

        // How far the images reach outside the frame (the popup style's shadow ring; none otherwise)
        float shadowWidth;

        // The content padding when it isn't set: this image's corners (the frame border's, or the tab border's)
        UIImage paddingImage;
        LayoutPadding? contentPadding;

        public Frame()
            : this(null)
        {
        }

        public Frame(UIElement content)
        {
            // A box around its content, not a layer that fills its parent as a Dock does
            HorizontalAlignment = EHorizontalAlignment.Left;
            VerticalAlignment = EVerticalAlignment.Top;

            UITheme theme = Layout.Current.Theme;

            fill = new NinePatchWrapper(theme.FrameFill)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                Color = theme.Surface
            };

            border = new NinePatchWrapper(theme.FrameBorder)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                DrawCenter = false,
                Color = theme.Border,
                Child = content
            };

            Children.Add(fill);
            Children.Add(border);

            paddingImage = theme.FrameBorder;
        }

        /// <summary>
        /// Draws the frame with other fill and border nine-patches (white), such as the theme's tab images. The
        /// content padding goes back to the default, the border image's corners: set it after this.
        /// </summary>
        public void SetImages(UIImage fillImage, UIImage borderImage)
        {
            fill.Image = fillImage;
            border.Image = borderImage;

            paddingImage = borderImage;
            contentPadding = null;
        }

        /// <summary>
        /// Draws the frame as a popup's: the theme's popup images (the frame inside a ring of soft shadow, setting it
        /// apart from what's behind), the border in the accent color. The shadow is outside the frame's place in the
        /// layout (a negative margin): the frame is placed and sized as it would be without it, while its bounds (what's
        /// drawn and made dirty) take the shadow in. The content padding stays as it was, inside the frame's edge. The
        /// frame's margin is the shadow's: give any margin to what holds it.
        /// </summary>
        public void SetPopupStyle()
        {
            UITheme theme = Layout.Current.Theme;

            shadowWidth = theme.PopupShadowWidth;

            // The content padding stays (by default the frame border's corners, not the popup images')
            fill.Image = theme.PopupFill;
            border.Image = theme.PopupBorder;

            Margin = new LayoutPadding(-shadowWidth);

            BorderColor = theme.Accent;
        }

        /// <summary>
        /// The room around the content, inside the frame's edge (by default <see cref="DefaultContentPadding"/>). Keep
        /// it at least that, or the content overlaps the corners. (A popup's shadow, outside the edge, isn't part of
        /// it.)
        /// </summary>
        public LayoutPadding ContentPadding
        {
            get { return contentPadding ?? DefaultContentPadding; }

            set
            {
                contentPadding = value;

                ApplyContentPadding();
            }
        }

        /// <summary>
        /// The border image's corners (the frame border's, or those of the images given to <see cref="SetImages"/>),
        /// at the density in use: read it when laying out, as it follows a change of scale.
        /// </summary>
        public LayoutPadding DefaultContentPadding
        {
            get { return NinePatchWrapper.CornerPadding(paddingImage); }
        }

        // The content padding, around the shadow, at the density in use: applied as the frame is laid out
        void ApplyContentPadding()
        {
            LayoutPadding padding = ContentPadding;

            border.Padding = new LayoutPadding(padding.Left + shadowWidth, padding.Top + shadowWidth,
                padding.Right + shadowWidth, padding.Bottom + shadowWidth);
        }

        protected override void GetContentSize(out float width, out float height)
        {
            ApplyContentPadding();

            base.GetContentSize(out width, out height);
        }

        public override void UpdateContentLayout()
        {
            ApplyContentPadding();

            base.UpdateContentLayout();
        }

        /// <summary>What's in the frame, inside the border.</summary>
        public UIElement Content
        {
            get { return border.Child; }
            set { border.Child = value; }
        }

        /// <summary>Whether the fill is drawn (an outline only when not, as a <see cref="Section"/>).</summary>
        public bool DrawFill
        {
            get { return fill.Visible; }
            set { fill.Visible = value; }
        }

        /// <summary>The fill's color. A changed color is redrawn (the nine-patch's own setter makes it dirty).</summary>
        public UIColor FillColor
        {
            get { return fill.Color; }
            set { fill.Color = value; }
        }

        /// <summary>The border's color. A changed color is redrawn (the nine-patch's own setter makes it dirty).</summary>
        public UIColor BorderColor
        {
            get { return border.Color; }
            set { border.Color = value; }
        }
    }
}
