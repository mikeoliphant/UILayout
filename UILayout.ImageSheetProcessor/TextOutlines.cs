using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace ImageSheetProcessor
{
    /// <summary>
    /// Text as SVG outlines: a logo or a label in a font, white (so it tints), as paths that need no font to draw. An
    /// app that can't ship a font (a system font, say) generates the SVG once, from the command line ("text-svg"; see
    /// Program), and keeps the SVG as its source; with a font it ships, an image set adds the text directly
    /// (<see cref="ImageSetBuilder.AddText"/>).
    /// </summary>
    public static class TextOutlines
    {
        /// <summary>
        /// An SVG of text in a font at a size in units (the font's em size), white, with a 1-unit margin around the
        /// glyphs' bounds and a whole-unit size. Rotated, it reads bottom to top. The comment records how it was made.
        /// </summary>
        public static string ToSvg(byte[] fontData, string text, float size, bool rotated = false, string fontName = null)
        {
            using SKData data = SKData.CreateCopy(fontData);
            using SKTypeface face = SKTypeface.FromData(data);

            if (face == null)
                throw new InvalidDataException("Could not load the font" + ((fontName != null) ? (" " + fontName) : ""));

            using SKFont font = new SKFont(face, size);
            using SKPath path = font.GetTextPath(text, new SKPoint(0, 0));

            SKRect bounds = path.Bounds;
            float margin = 1;

            path.Transform(SKMatrix.CreateTranslation(-bounds.Left + margin, -bounds.Top + margin));

            float width = MathF.Ceiling(bounds.Width + (2 * margin));
            float height = MathF.Ceiling(bounds.Height + (2 * margin));

            if (rotated)
            {
                // -90 degrees: (x, y) -> (y, width - x)
                path.Transform(new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1));

                (width, height) = (height, width);
            }

            string comment = "\"" + text + "\" in " + (fontName ?? (face.FamilyName + " " + face.FontStyle.Weight)) + " at " +
                Number(size) + (rotated ? ", rotated to read bottom to top" : "") + ", as outlines (UILayout TextOutlines)";

            StringBuilder svg = new StringBuilder();

            svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + Number(width) + "\" height=\"" + Number(height) +
                "\" viewBox=\"0 0 " + Number(width) + " " + Number(height) + "\">\n");
            svg.Append("  <!-- " + comment.Replace("--", "- -") + " -->\n");
            svg.Append("  <path fill=\"#ffffff\" d=\"" + path.ToSvgPathData() + "\"/>\n");
            svg.Append("</svg>\n");

            return svg.ToString();
        }

        /// <summary>The size an SVG declares (the width and height on its svg element), in units.</summary>
        public static SKSize SvgSize(string svg, string sourceName)
        {
            int start = svg.IndexOf("<svg", StringComparison.Ordinal);
            int end = (start < 0) ? -1 : svg.IndexOf('>', start);

            if (end < 0)
                throw new InvalidDataException(sourceName + " has no svg element");

            string element = svg.Substring(start, end - start);

            return new SKSize(Attribute(element, "width", sourceName), Attribute(element, "height", sourceName));
        }

        static float Attribute(string element, string name, string sourceName)
        {
            string key = " " + name + "=\"";
            int start = element.IndexOf(key, StringComparison.Ordinal);

            if (start < 0)
                throw new InvalidDataException(sourceName + " has no " + name + " on its svg element");

            start += key.Length;

            string value = element.Substring(start, element.IndexOf('"', start) - start);

            // A plain number of units ("228", "46.5", "46px")
            if (value.EndsWith("px", StringComparison.Ordinal))
                value = value.Substring(0, value.Length - 2);

            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result))
                throw new InvalidDataException(sourceName + ": " + name + " \"" + value + "\" isn't a number of units");

            return result;
        }

        internal static string Number(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// A shadow made from an SVG's shapes (<see cref="ImageSetBuilder.AddSvgShadow"/>): every shape filled and stroked
    /// in black, so grown, then blurred, in a margin around the image wide enough for the blur. Lengths are in the
    /// SVG's own units.
    /// </summary>
    public class SvgShadow
    {
        /// <summary>How far the shapes grow (half the stroke's width).</summary>
        public float Grow { get; set; } = 1.5f;

        /// <summary>The blur's standard deviation.</summary>
        public float Blur { get; set; } = 2;

        /// <summary>The room around the image on each side, for the grown, blurred shapes.</summary>
        public float Margin { get; set; } = 8;

        /// <summary>
        /// The shadow's SVG: the source's content, black, grown and blurred, the margin larger each way than the
        /// source, its margin centered on it.
        /// </summary>
        public string ToSvg(string sourceSvg, string sourceName)
        {
            SKSize size = TextOutlines.SvgSize(sourceSvg, sourceName);

            int bodyStart = sourceSvg.IndexOf('>', sourceSvg.IndexOf("<svg", StringComparison.Ordinal)) + 1;
            int bodyEnd = sourceSvg.LastIndexOf("</svg>", StringComparison.Ordinal);

            if ((bodyStart <= 0) || (bodyEnd < bodyStart))
                throw new InvalidDataException(sourceName + " isn't an svg element with content");

            string body = sourceSvg.Substring(bodyStart, bodyEnd - bodyStart);

            float width = size.Width + (2 * Margin);
            float height = size.Height + (2 * Margin);

            string area = Number(-Margin) + " " + Number(-Margin) + " " + Number(width) + " " + Number(height);
            string region = "x=\"" + Number(-Margin) + "\" y=\"" + Number(-Margin) + "\" width=\"" + Number(width) +
                "\" height=\"" + Number(height) + "\"";

            // Inherited by the shapes that don't set their own (the content's own colors are made black when rendered)
            string paint = "fill=\"#000000\" stroke=\"#000000\" stroke-width=\"" + Number(2 * Grow) + "\" stroke-linejoin=\"round\"";

            return "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"" + Number(width) + "\" height=\"" + Number(height) +
                "\" viewBox=\"" + area + "\"><defs><filter id=\"shadow\" filterUnits=\"userSpaceOnUse\" " + region +
                "><feGaussianBlur stdDeviation=\"" + Number(Blur) + "\"/></filter></defs><g filter=\"url(#shadow)\" " +
                paint + ">" + StripPaint(body) + "</g></svg>";
        }

        // The content's own paint attributes removed (but "none", so hollow shapes stay hollow), so the group's black,
        // grown paint applies to every shape. Paint set in style attributes or CSS isn't handled.
        static string StripPaint(string body)
        {
            body = Regex.Replace(body, @"\s(fill|stroke)=""(?!none"")[^""]*""", "");

            return Regex.Replace(body, @"\s(stroke-width|stroke-linejoin)=""[^""]*""", "");
        }

        static string Number(float value)
        {
            return TextOutlines.Number(value);
        }
    }
}
