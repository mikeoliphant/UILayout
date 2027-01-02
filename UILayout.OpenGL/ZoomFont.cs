using System;

namespace UILayout
{
    public partial class ZoomFont
    {
        /// <summary>Measures one line of text at a size (the em, in layout units).</summary>
        public void MeasureString(ReadOnlySpan<char> text, float size, out float width, out float height)
        {
            SpriteFont font = FontFor(size, out float scale).SpriteFont;

            font.MeasureString(text, scale, out width, out height);
        }
    }
}
