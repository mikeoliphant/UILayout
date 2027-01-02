using System;
using SkiaSharp;
using System.Text;

namespace UILayout
{
    /// <summary>
    /// A Skia font, measured as the OpenGL backend's bitmap fonts are: text is as wide as its glyphs' advances, and a
    /// line of it as high as the font's ascent plus descent, whatever the text (so text in one font is always the same
    /// height, and lines up when placed alike). The baseline is the ascent below the top.
    /// </summary>
    /// <remarks>
    /// The font's <see cref="SKFont"/> (typeface, size, edging) is what text is both measured and drawn with, so the
    /// two always agree; a paint gives drawn text only its color.
    /// </remarks>
    public partial class UIFont
    {
        SKFont font = new SKFont
        {
            Edging = SKFontEdging.Antialias,
        };

        // The metrics for the typeface and size
        float ascent;
        float descent;
        float lineSpacing;

        /// <summary>The Skia font text is measured and drawn with.</summary>
        public SKFont NativeFont
        {
            get { return font; }
        }

        public SKTypeface Typeface
        {
            get { return font.Typeface; }

            set
            {
                font.Typeface = value;

                UpdateMetrics();
            }
        }

        /// <summary>The font's size in pixels (an em).</summary>
        public float TextSize
        {
            get { return font.Size; }

            set
            {
                font.Size = value;

                UpdateMetrics();
            }
        }

        /// <summary>From one line's top to the next's (as the bitmap fonts' line height).</summary>
        public float LineHeight
        {
            get { return lineSpacing; }
        }

        [Obsolete("Use LineHeight to space lines, or GlyphHeight to center text")]
        public float TextHeight
        {
            get { return LineHeight; }
        }

        /// <summary>How high one line of text is, whatever the text (what MeasureString gives for it): what to center text by.
        /// Not the same as <see cref="LineHeight"/>, the spacing of lines.</summary>
        public float GlyphHeight
        {
            get { return ascent + descent; }
        }

        /// <summary>From a line's top (where text is drawn from) to its baseline.</summary>
        public float Ascent
        {
            get { return ascent; }
        }

        static UIFont()
        {
        }

        public static UIFont FromSpriteFont(SpriteFontDefinition spriteFont)
        {
            return null;
        }

        // No bitmap fonts here (FromSpriteFont), so nothing to switch
        internal void UseSpriteFont(SpriteFontDefinition spriteFont)
        {
        }

        void UpdateMetrics()
        {
            font.GetFontMetrics(out SKFontMetrics metrics);

            // Skia's ascent is above the baseline, so negative
            ascent = -metrics.Ascent;
            descent = metrics.Descent;
            lineSpacing = font.Spacing;
        }

        /// <summary>Whether the typeface has the character (typed text it doesn't have is left out).</summary>
        public bool HasGlyph(char c)
        {
            return font.ContainsGlyph(c);
        }

        public void MeasureString(string text, out float width, out float height)
        {
            MeasureString(text.AsSpan(), out width, out height);
        }

        public void MeasureString(ReadOnlySpan<char> text, out float width, out float height)
        {
            width = 0;
            height = 0;

            if (text.IsEmpty)
                return;

            // A line's height, and the line spacing for each line after the first (the widest line is the width)
            height = GlyphHeight;

            while (true)
            {
                int newLine = text.IndexOf('\n');
                ReadOnlySpan<char> line = (newLine >= 0) ? text.Slice(0, newLine) : text;

                width = Math.Max(width, font.MeasureText(line));

                if (newLine < 0)
                    break;

                height += lineSpacing;
                text = text.Slice(newLine + 1);
            }
        }

        // One line: the chunks' widths added up (kerning between chunks is left out), without copying the text.
        public void MeasureString(StringBuilder sb, out float width, out float height)
        {
            width = 0;
            height = (sb.Length > 0) ? GlyphHeight : 0;

            foreach (ReadOnlyMemory<char> chunk in sb.GetChunks())
                width += font.MeasureText(chunk.Span);
        }
    }
}
