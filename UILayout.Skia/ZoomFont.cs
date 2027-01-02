using System;
using SkiaSharp;

namespace UILayout
{
    public partial class ZoomFont
    {
        // A Skia font has any size. Unhinted, and placed between pixels, so that text keeps its shape as it's zoomed
        SKFont zoomed;

        internal SKFont NativeFont(float size)
        {
            zoomed ??= new SKFont
            {
                Typeface = fonts[0].Font.Typeface,
                Edging = SKFontEdging.Antialias,
                Hinting = SKFontHinting.None,
                Subpixel = true,
                LinearMetrics = true
            };

            zoomed.Size = size;

            return zoomed;
        }

        /// <summary>Measures one line of text at a size (the em, in layout units).</summary>
        public void MeasureString(ReadOnlySpan<char> text, float size, out float width, out float height)
        {
            width = 0;
            height = 0;

            if (text.IsEmpty)
                return;

            SKFont font = NativeFont(size);

            font.GetFontMetrics(out SKFontMetrics metrics);

            width = font.MeasureText(text);
            height = metrics.Descent - metrics.Ascent;
        }
    }
}
