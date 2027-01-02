using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using SkiaSharp;
using Svg.Skia;
using UILayout;

namespace ImageSheetProcessor
{
    /// <summary>
    /// Renders sources into images: SVGs at a size, fonts into a glyph image and its definition, PNGs scaled. Shared by
    /// the image sets (<see cref="ImageSetBuilder"/>) and the older <see cref="ImageSheetProcessor"/> API.
    /// </summary>
    public static class ImageRendering
    {
        /// <summary>
        /// Renders an SVG at a size in units (null: its own size) times the density, rounded to whole pixels, or to even
        /// ones for a nine-patch (its 2-pixel middle needs an even size; see UILayout's NinePatchWrapper).
        /// </summary>
        public static ProcImage RenderSvg(Stream svgStream, SizeF? unitSize, float density, string sourceName,
            bool evenPixels = false)
        {
            using SKSvg svg = new SKSvg();

            SKPicture picture = svg.Load(svgStream);

            if (picture == null)
                throw new InvalidDataException("Could not load " + sourceName);

            SKRect bounds = picture.CullRect;

            SizeF size = unitSize ?? new SizeF(bounds.Width, bounds.Height);

            int width = evenPixels ? EvenPixels(size.Width * density) : (int)MathF.Round(size.Width * density);
            int height = evenPixels ? EvenPixels(size.Height * density) : (int)MathF.Round(size.Height * density);

            return RenderPicture(picture, bounds, width, height);
        }

        // The nearest even number of pixels (the larger on a tie), at least 2
        static int EvenPixels(float pixels)
        {
            return Math.Max(2, 2 * (int)MathF.Round(pixels / 2, MidpointRounding.AwayFromZero));
        }

        // Draws an SVG's picture stretched to width x height (as Svg's SvgDocument.Draw did), in straight alpha.
        static ProcImage RenderPicture(SKPicture picture, SKRect bounds, int width, int height)
        {
            using SKBitmap bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));

            using (SKCanvas canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Scale(width / bounds.Width, height / bounds.Height);
                canvas.Translate(-bounds.Left, -bounds.Top);

                canvas.DrawPicture(picture);
            }

            return FromSkia(bitmap);
        }

        /// <summary>Scales an image by a factor (linear filtering), for PNG sources drawn at another density.</summary>
        public static ProcImage Scale(ProcImage image, float scale)
        {
            int width = Math.Max(1, (int)MathF.Round(image.ImageWidth * scale));
            int height = Math.Max(1, (int)MathF.Round(image.ImageHeight * scale));

            if ((width == image.ImageWidth) && (height == image.ImageHeight))
                return image;

            using SKBitmap source = new SKBitmap(new SKImageInfo(image.ImageWidth, image.ImageHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul));

            for (int y = 0; y < image.ImageHeight; y++)
            {
                for (int x = 0; x < image.ImageWidth; x++)
                {
                    UIColor color = image.GetPixel(x, y);

                    source.SetPixel(x, y, new SKColor(color.R, color.G, color.B, color.A));
                }
            }

            using SKBitmap scaled = source.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            return FromSkia(scaled);
        }

        // GetPixel gives straight (unpremultiplied) color
        static ProcImage FromSkia(SKBitmap bitmap)
        {
            ProcImage image = new ProcImage(bitmap.Width, bitmap.Height);

            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    SKColor color = bitmap.GetPixel(x, y);

                    image.SetPixel(x, y, new UIColor(color.Red, color.Green, color.Blue, color.Alpha));
                }
            }

            return image;
        }

        /// <summary>Makes an image white, keeping its alpha, so it can be tinted.</summary>
        public static void ToWhite(ProcImage image)
        {
            for (int x = 0; x < image.ImageWidth; x++)
            {
                for (int y = 0; y < image.ImageHeight; y++)
                {
                    UIColor color = image.GetPixel(x, y);

                    image.SetPixel(x, y, new UIColor((byte)255, (byte)255, (byte)255, color.A));
                }
            }
        }

        /// <summary>Makes an image's opaque pixels black.</summary>
        public static void ToBlack(ProcImage image)
        {
            for (int x = 0; x < image.ImageWidth; x++)
            {
                for (int y = 0; y < image.ImageHeight; y++)
                {
                    UIColor color = image.GetPixel(x, y);

                    if (color.A == 255)
                    {
                        image.SetPixel(x, y, UIColor.Black);
                    }
                }
            }
        }

        /// <summary>
        /// An image with a drop shadow (its opaque pixels in black, blurred) behind it, and verticalPadding more pixels
        /// at the top and the bottom.
        /// </summary>
        public static ProcImage WithShadow(ProcImage image, int verticalPadding = 0)
        {
            ProcImage shadowed = new ProcImage(image.ImageWidth, image.ImageHeight + (verticalPadding * 2));

            AddShadow(image, shadowed, new Rectangle(0, 0, image.ImageWidth, image.ImageHeight), new Point(0, verticalPadding));

            return shadowed;
        }

        /// <summary>Draws srcRect of an image, with a drop shadow behind it, into destImage at destOffset.</summary>
        public static void AddShadow(ProcImage srcImage, ProcImage destImage, Rectangle srcRect, Point destOffset)
        {
            ProcImage blurredImage = new ProcImage(srcRect.Width, srcRect.Height);
            GaussianBlur blur = new GaussianBlur(3, 1.0f / 1.5f);

            destImage.Draw(srcImage, srcRect, srcRect);

            ToBlack(destImage);

            blur.Apply(destImage, blurredImage);

            destImage.Draw(blurredImage, new Rectangle(destOffset.X, destOffset.Y, srcRect.Width, srcRect.Height), new Rectangle(0, 0, srcRect.Width, srcRect.Height));
            destImage.DrawBlend(srcImage, new Rectangle(destOffset.X, destOffset.Y, srcRect.Width, srcRect.Height), new Rectangle(0, 0, srcRect.Width, srcRect.Height));
        }

        /// <summary>
        /// Renders a font's characters minChar to maxChar - 1 into one image (white, coverage in alpha), in rows of
        /// glyphsPerLine, and its definition (glyph positions in that image).
        /// </summary>
        public static (ProcImage Image, SpriteFontDefinition Definition) RenderFont(string name, byte[] fontData,
            int pixelSize, UInt16 minChar, UInt16 maxChar, int glyphsPerLine)
        {
            return RenderFont(name, fontData, pixelSize, CharacterRange(minChar, maxChar - 1), glyphsPerLine);
        }

        /// <summary>
        /// Renders a font's characters into one image (white, coverage in alpha), in rows of glyphsPerLine, and its definition (glyph
        /// positions in that image). Characters the font doesn't have are left out.
        /// </summary>
        public static (ProcImage Image, SpriteFontDefinition Definition) RenderFont(string name, byte[] fontData,
            int pixelSize, IReadOnlyList<char> characters, int glyphsPerLine)
        {
            using FreeTypeFace face = new FreeTypeFace(fontData);

            face.SetPixelSize((uint)pixelSize);

            SpriteFontDefinition fontEntry = new SpriteFontDefinition();

            fontEntry.Name = name;
            fontEntry.LineHeight = face.LineHeight;

            var ascentDescent = GetMaxAscentDescent(face, characters);

            fontEntry.GlyphHeight = ascentDescent.MaxAscent + ascentDescent.MaxDescent;

            if (face.HasKerning)
            {
                fontEntry.KernPairs = new List<SpriteFontKernPair>();

                foreach (char kern1 in characters)
                {
                    uint glyph1 = face.GetGlyphIndex(kern1);

                    if (glyph1 == 0)
                        continue;

                    foreach (char kern2 in characters)
                    {
                        uint glyph2 = face.GetGlyphIndex(kern2);

                        if (glyph2 == 0)
                            continue;

                        int kern = face.GetKerning(glyph1, glyph2);

                        if (kern != 0)
                        {
                            fontEntry.KernPairs.Add(new SpriteFontKernPair { Ch1 = kern1, Ch2 = kern2, Kern = kern });
                        }
                    }
                }
            }

            List<int> charVals = new();
            List<ProcImage> bitmaps = new();
            List<Rectangle> cropRects = new();
            List<int> xPositions = new();
            List<int> yPositions = new();

            const int padding = 1;

            int width = padding;
            int height = padding;
            int lineWidth = padding;
            int lineHeight = padding;
            int count = 0;

            foreach (char ch in characters)
            {
                ProcImage charBitmap = RasterizeCharacter(ch, face, fontEntry.GlyphHeight, ascentDescent.MaxDescent);

                if (charBitmap == null)
                    continue;

                Rectangle cropRect = new Rectangle(0, 0, charBitmap.ImageWidth, charBitmap.ImageHeight);

                charVals.Add(ch);
                bitmaps.Add(charBitmap);
                xPositions.Add(lineWidth);
                yPositions.Add(height);
                cropRects.Add(cropRect);

                lineWidth += cropRect.Width + padding;
                lineHeight = Math.Max(lineHeight, cropRect.Height + padding);

                count++;

                width = Math.Max(width, lineWidth);

                if (count == glyphsPerLine)
                {
                    height += lineHeight;
                    lineWidth = padding;
                    lineHeight = padding;
                    count = 0;
                }
            }

            // The last row, if it isn't full
            if (count > 0)
                height += lineHeight;

            fontEntry.Glyphs = new SpriteFontGlyph[cropRects.Count];

            for (int i = 0; i < cropRects.Count; i++)
            {
                fontEntry.Glyphs[i].Character = (ushort)(charVals[i]);
                fontEntry.Glyphs[i].X = xPositions[i];
                fontEntry.Glyphs[i].Y = yPositions[i];
                fontEntry.Glyphs[i].Width = cropRects[i].Width;
                fontEntry.Glyphs[i].Height = cropRects[i].Height;
            }

            ProcImage bitmap = new (width, height);

            for (int i = 0; i < bitmaps.Count; i++)
            {
                bitmap.Draw(bitmaps[i], new Rectangle(xPositions[i], yPositions[i], cropRects[i].Width, cropRects[i].Height), cropRects[i]);
            }

            return (bitmap, fontEntry);
        }

        /// <summary>
        /// The characters of a list of ranges, as CSS's unicode-range: "U+20-FE, U+391-3CA, U+2126" (hexadecimal, the last ones
        /// included; the "U+" can be left out).
        /// </summary>
        public static IReadOnlyList<char> ParseCharacters(string ranges)
        {
            SortedSet<char> characters = new SortedSet<char>();

            foreach (string range in ranges.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] ends = (range.StartsWith("U+", StringComparison.OrdinalIgnoreCase) ? range.Substring(2) : range).Split('-');

                if ((ends.Length > 2) || !TryParseCharacter(ends[0], out UInt16 first) || !TryParseCharacter(ends[ends.Length - 1], out UInt16 last) || (last < first))
                    throw new FormatException("\"" + range + "\" isn't a range of characters, as in \"U+20-FE, U+391-3CA\"");

                characters.UnionWith(CharacterRange(first, last));
            }

            if (characters.Count == 0)
                throw new FormatException("\"" + ranges + "\" has no characters");

            return characters.ToList();
        }

        static bool TryParseCharacter(string text, out UInt16 character)
        {
            return UInt16.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out character);
        }

        static IReadOnlyList<char> CharacterRange(int first, int last)
        {
            return Enumerable.Range(first, last - first + 1).Select(character => (char)character).ToList();
        }

        static (int MaxAscent, int MaxDescent) GetMaxAscentDescent(FreeTypeFace face, IReadOnlyList<char> characters)
        {
            int maxDescent = 0;
            int maxAscent = 0;

            foreach (char ch in characters)
            {
                uint glyphIndex = face.GetGlyphIndex(ch);

                if (glyphIndex == 0)
                    continue;    // no glyph

                FreeTypeGlyphMetrics metrics = face.LoadGlyph(glyphIndex);

                int descent = metrics.Height - metrics.BearingY;

                if (descent > maxDescent)
                    maxDescent = descent;

                int ascent = metrics.BearingY;

                if (ascent > maxAscent)
                    maxAscent = ascent;
            }

            return (maxAscent, maxDescent);
        }

        static ProcImage RasterizeCharacter(char ch, FreeTypeFace face, int maxHeight, int maxDescent)
        {
            uint glyphIndex = face.GetGlyphIndex(ch);

            if (glyphIndex == 0)
                return null;    // no glyph

            FreeTypeGlyphMetrics metrics = face.LoadGlyph(glyphIndex);

            FreeTypeGlyphBitmap glyph = face.RenderGlyph();

            int yOffset = maxHeight - maxDescent - glyph.Top;

            ProcImage bitmap = new(metrics.Advance, maxHeight);

            for (int y = 0; y < glyph.Height; y++)
            {
                for (int x = 0; x < glyph.Width; x++)
                {
                    bitmap.SetPixel(x + glyph.Left, y + yOffset, new UIColor((byte)255, (byte)255, (byte)255, glyph.Coverage[(y * glyph.Pitch) + x]));
                }
            }

            return bitmap;
        }
    }
}
