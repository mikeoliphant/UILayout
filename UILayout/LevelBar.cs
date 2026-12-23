using System;

namespace UILayout
{
    /// <summary>
    /// A bar filled to a value from 0 to 1 (a level, progress), horizontal (from the left end) or vertical (from the
    /// bottom): the theme's level bar background nine-patch, in its <see cref="NinePatchWrapper.Color"/> (the theme's
    /// background, darkened, by default), with the fill nine-patch over it in <see cref="BarColor"/> (the theme's accent
    /// by default). What the value means, and colors by value, are up to the owner (set <see cref="BarColor"/> as the value
    /// changes). Too small a value for the fill image's size shows no fill. It asks for the images' size; stretch it along
    /// its length.
    /// </summary>
    public class LevelBar : NinePatchWrapper
    {
        NinePatchWrapper bar;
        bool vertical;
        float value;

        /// <param name="vertical">Filled from the bottom, rather than from the left end.</param>
        public LevelBar(bool vertical = false)
            : base(Layout.Current.Theme.LevelBarBackground)
        {
            this.vertical = vertical;

            UITheme theme = Layout.Current.Theme;

            HorizontalAlignment = EHorizontalAlignment.Left;
            VerticalAlignment = EVerticalAlignment.Center;

            // Recessed: the background darkened, on dark and light themes alike
            Color = theme.Background * 0.75f;

            // The fill covers the background, not inside its corners
            Padding = new LayoutPadding(0);

            bar = new NinePatchWrapper(theme.LevelBarFill)
            {
                HorizontalAlignment = vertical ? EHorizontalAlignment.Stretch : EHorizontalAlignment.Left,
                VerticalAlignment = vertical ? EVerticalAlignment.Bottom : EVerticalAlignment.Stretch,
                Color = theme.Accent,
                Visible = false
            };

            Child = bar;
        }

        public bool IsVertical
        {
            get { return vertical; }
        }

        /// <summary>How far the bar is filled, from 0 to 1.</summary>
        public float Value
        {
            get { return value; }

            set
            {
                value = Math.Clamp(value, 0, 1);

                if (value == this.value)
                    return;

                this.value = value;

                UpdateContentLayout();
            }
        }

        /// <summary>The fill's color. A changed color is redrawn.</summary>
        public UIColor BarColor
        {
            get { return bar.Color; }
            set { bar.Color = value; }
        }

        // Not the fill's length: the size asked for doesn't follow the value
        protected override void GetContentSize(out float width, out float height)
        {
            base.GetContentSize(out width, out height);

            if (vertical)
                height = bar.Image.LogicalHeight;
            else
                width = bar.Image.LogicalWidth;
        }

        // Also called when the bar's bounds change (a resize), so the fill follows the length
        public override void UpdateContentLayout()
        {
            float length = (vertical ? ContentBounds.Height : ContentBounds.Width) * value;

            // Smaller than the fill image, the nine-patch can't draw: no fill
            bar.Visible = length >= (vertical ? bar.Image.LogicalHeight : bar.Image.LogicalWidth);

            // The size asked for is without the fill's padding (its image's corners), which is added to it
            LayoutPadding padding = bar.Padding;

            if (vertical)
                bar.DesiredHeight = length - padding.Top - padding.Bottom;
            else
                bar.DesiredWidth = length - padding.Left - padding.Right;

            base.UpdateContentLayout();
        }
    }
}
