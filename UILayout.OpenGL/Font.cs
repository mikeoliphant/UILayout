using System;
using System.Text;

namespace UILayout
{
    public partial class UIFont
    {
        public SpriteFont SpriteFont { get; set; }

        public static UIFont FromSpriteFont(SpriteFontDefinition spriteFont)
        {
            return new UIFont { SpriteFont = SpriteFont.CreateFromDefinition(spriteFont) };
        }

        /// <summary>
        /// Uses another definition's glyphs (the font at another density), drawing from the image of its name.
        /// </summary>
        internal void UseSpriteFont(SpriteFontDefinition spriteFont)
        {
            SpriteFont = SpriteFont.CreateFromDefinition(spriteFont);
        }

        /// <summary>From one line's top to the next's.</summary>
        public float LineHeight
        {
            get { return SpriteFont.LineHeight / SpriteFont.FontImage.Density; }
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
            get { return SpriteFont.GlyphHeight / SpriteFont.FontImage.Density; }
        }

        public bool HasGlyph(char c)
        {
            return SpriteFont.HasGlyph(c);
        }

        public void MeasureString(string text, out float width, out float height)
        {
            SpriteFont.MeasureString(text, out width, out height);
        }

        public void MeasureString(ReadOnlySpan<char> text, out float width, out float height)
        {
            SpriteFont.MeasureString(text, 1.0f, out width, out height);
        }

        public void MeasureString(StringBuilder sb, out float width, out float height)
        {
            SpriteFont.MeasureString(sb, out width, out height);
        }
    }
}
