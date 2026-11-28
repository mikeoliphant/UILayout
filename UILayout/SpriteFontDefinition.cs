using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace UILayout
{
    public struct SpriteFontGlyph
    {
        public UInt16 Character;
        public int X;
        public int Y;
        public int Width;
        public int Height;
    }

    public struct SpriteFontKernPair
    {
        public UInt16 Ch1;
        public UInt16 Ch2;
        public int Kern;
    }

    public class SpriteFontDefinition
    {
        public string Name { get; set; }
        public bool IsFixedWidth { get; set; }
        public int GlyphWidth { get; set; }
        public int GlyphHeight { get; set; }
        public int GlyphsPerRow { get; set; }
        public int LineHeight { get; set; }
        public string GlyphString { get; set; }
        public SpriteFontGlyph[] Glyphs { get; set; }
        public List<SpriteFontKernPair> KernPairs { get; set; }
    }
}
