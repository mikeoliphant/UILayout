using System;
using System.Collections.Generic;
using System.Linq;

namespace UILayout
{
    /// <summary>
    /// One typeface for text of any size, as in a map or a drawing that zooms (<see cref="ZoomElement"/>):
    /// GraphicsContext2D.DrawText takes it with the size to draw at.
    ///
    /// Bitmap fonts are pictures of one size. Text takes the nearest larger one and is drawn a little smaller, so give it several. At
    /// exactly one of the sizes it's as sharp as any other text.
    /// </summary>
    public partial class ZoomFont
    {
        readonly (float Size, UIFont Font)[] fonts;

        /// <param name="fonts">The typeface at each size: the em, in layout units (an ImageFont's points times 96 / 72).</param>
        public ZoomFont(IEnumerable<(float Size, UIFont Font)> fonts)
        {
            this.fonts = fonts.OrderBy(font => font.Size).ToArray();

            if (this.fonts.Length == 0)
                throw new ArgumentException("A ZoomFont needs at least one font", nameof(fonts));
        }

        // The font to draw a size with, and how much to scale it by
        internal UIFont FontFor(float size, out float scale)
        {
            // A rounding error mustn't choose the next one
            int index = Array.FindIndex(fonts, font => font.Size >= (size * 0.999f));

            (float fontSize, UIFont nearest) = fonts[(index >= 0) ? index : (fonts.Length - 1)];

            scale = size / fontSize;

            return nearest;
        }
    }
}
