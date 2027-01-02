using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UILayout;

namespace ImageSheetProcessor
{
    /// <summary>
    /// A library's (or an app's) images: the processing code of an image DLL, which holds the sources (SVGs, fonts,
    /// PNGs) as embedded resources. An image DLL has one public ImageSet subclass. The processor calls
    /// <see cref="AddImages"/> on every set first, then renders them at each density and packs them into sheets, so
    /// a set registers images rather than drawing them, and never deals with pixel sizes or sheets.
    /// </summary>
    public abstract class ImageSet
    {
        public abstract void AddImages(ImageSetBuilder images);
    }

    /// <summary>
    /// What an <see cref="ImageSet"/> registers its images with. Sizes are in layout units (1 unit is 1 pixel at
    /// density 1); sources are the set assembly's embedded resources, found by file name ("FrameFill.svg"). An image
    /// with the name of one an earlier set registered replaces it.
    /// </summary>
    public class ImageSetBuilder
    {
        /// <summary>
        /// Make the images added from now on white, keeping their alpha, so they can be tinted (icons drawn in black,
        /// for example). Images shaded in gray, whose shading a tint should multiply, leave it off.
        /// </summary>
        public bool ForceWhite { get; set; }

        /// <summary>Put before the names of the images and fonts added from now on ("Audio.").</summary>
        public string NamePrefix { get; set; }

        internal string SetName { get; private set; }

        internal IEnumerable<ImageSetEntry> Entries
        {
            get { return entries.Values; }
        }

        // In the order added (an image that replaces another keeps its place)
        Dictionary<string, ImageSetEntry> entries = new Dictionary<string, ImageSetEntry>();
        Assembly sourceAssembly;
        Dictionary<string, string> sourceResources;

        // A set of image files (ImageSource and ImageFont items): its sources are read by path
        internal void BeginSet(string setName)
        {
            SetName = setName;
            ForceWhite = false;
            NamePrefix = null;

            sourceAssembly = null;
            sourceResources = null;
        }

        internal void BeginSet(ImageSet set)
        {
            SetName = set.GetType().FullName;
            ForceWhite = false;
            NamePrefix = null;

            sourceAssembly = set.GetType().Assembly;
            sourceResources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // By file name: a logical name with folders ("Icons/Play.svg") or a default one ("Namespace.Icons.Play.svg")
            // both end with it.
            foreach (string resource in sourceAssembly.GetManifestResourceNames())
            {
                sourceResources[resource.Replace('\\', '/')] = resource;
            }
        }

        /// <summary>Adds an SVG at its own size.</summary>
        public void AddSvg(string name)
        {
            AddSvg(name, null);
        }

        /// <summary>Adds an SVG drawn size x size units.</summary>
        public void AddSvg(string name, float size)
        {
            AddSvg(name, new SizeF(size, size));
        }

        /// <summary>Adds an SVG (the resource name + ".svg") drawn at a size in units, or its own size if null.</summary>
        public void AddSvg(string name, SizeF? size)
        {
            AddSvg(name, ReadSource(name + ".svg"), SetName + ": " + name + ".svg", size, ninePatch: false);
        }

        /// <summary>
        /// Adds a nine-patch SVG (the resource name + ".svg") at its own size in units, or a size: as AddSvg, but always
        /// an even number of pixels wide and high, as nine-patches need. At a density where its size isn't a whole,
        /// even number of pixels, it's a little larger or smaller than its size in units.
        /// </summary>
        public void AddNinePatch(string name, SizeF? size = null)
        {
            AddSvg(name, ReadSource(name + ".svg"), SetName + ": " + name + ".svg", size, ninePatch: true);
        }

        // An SVG's data, from a resource or a file (source: where it's from, for errors)
        internal void AddSvg(string name, byte[] data, string source, SizeF? size, bool ninePatch)
        {
            Add(name, density => ImageRendering.RenderSvg(new MemoryStream(data), size, density, source,
                evenPixels: ninePatch));
        }

        /// <summary>
        /// Adds an SVG's shadow, "name" + "Shadow" (see <see cref="SvgShadow"/>; the defaults if shadow is null), for
        /// the SVG drawn at a size (null: its own size). The shadow is larger than the image by the margin each way
        /// (scaled as the image is), black whatever <see cref="ForceWhite"/> says; UILayout's ShadowedImage draws an
        /// image over it.
        /// </summary>
        public void AddSvgShadow(string name, SizeF? size = null, SvgShadow shadow = null)
        {
            AddSvgShadow(name, Encoding.UTF8.GetString(ReadSource(name + ".svg")), SetName + ": " + name + ".svg", size,
                shadow ?? new SvgShadow());
        }

        void AddSvgShadow(string name, string svg, string source, SizeF? size, SvgShadow shadow)
        {
            SkiaSharp.SKSize sourceSize = TextOutlines.SvgSize(svg, source);
            SizeF drawnSize = size ?? new SizeF(sourceSize.Width, sourceSize.Height);

            float scaleX = drawnSize.Width / sourceSize.Width;
            float scaleY = drawnSize.Height / sourceSize.Height;

            SizeF shadowSize = new SizeF(drawnSize.Width + (2 * shadow.Margin * scaleX),
                drawnSize.Height + (2 * shadow.Margin * scaleY));

            byte[] data = Encoding.UTF8.GetBytes(shadow.ToSvg(svg, source));
            string shadowSource = source + " (its shadow)";

            Add(name + "Shadow", density => ImageRendering.RenderSvg(new MemoryStream(data), shadowSize, density, shadowSource),
                forceWhite: false);
        }

        /// <summary>
        /// Adds text in a font resource (its full file name, "Inter_18pt-Bold.ttf") as an image, at a size in units (the
        /// font's em size; the image is the glyphs' bounds plus 1 unit each way), white; rotated, it reads bottom to top.
        /// With a shadow, its shadow too ("name" + "Shadow", as <see cref="AddSvgShadow"/>). For a font an app can't
        /// ship, make the SVG once from the command line instead (Program, "text-svg") and add that.
        /// </summary>
        public void AddText(string name, string fontResource, string text, float size, bool rotated = false,
            SvgShadow shadow = null)
        {
            string svg = TextOutlines.ToSvg(ReadSource(fontResource), text, size, rotated, fontResource);
            string source = SetName + ": \"" + text + "\" in " + fontResource;

            if (shadow != null)
                AddSvgShadow(name, svg, source, null, shadow);

            AddSvg(name, Encoding.UTF8.GetBytes(svg), source, null, ninePatch: false);
        }

        /// <summary>
        /// Adds a PNG (the resource name + ".png") drawn for a density (pixels per unit), scaled for other densities.
        /// Prefer SVGs: a scaled PNG is blurred.
        /// </summary>
        public void AddPng(string name, float sourceDensity = 1)
        {
            AddPng(name, ReadSource(name + ".png"), sourceDensity);
        }

        internal void AddPng(string name, byte[] data, float sourceDensity)
        {
            Add(name, density => ImageRendering.Scale(new ProcImage(new MemoryStream(data)), density / sourceDensity));
        }

        /// <summary>Adds an image the set draws itself at a density (pixels per unit).</summary>
        public void AddGenerated(string name, Func<float, ProcImage> render)
        {
            Add(name, render);
        }

        /// <summary>
        /// Adds a bitmap font from a font resource (its full file name, "Inter_18pt-Bold.ttf") at a size in points (at
        /// 96 DPI and density 1), with the characters minChar to maxChar - 1.
        /// </summary>
        public void AddFont(string name, string fontResource, float pointSize, UInt16 minChar = 0x20,
            UInt16 maxChar = 0xff, int glyphsPerLine = 16)
        {
            AddFont(name, ReadSource(fontResource), pointSize, minChar, maxChar, glyphsPerLine);
        }

        /// <summary>
        /// Adds a bitmap font from a font resource at a size in points, with the characters of a list of ranges: "U+20-FE, U+391-3CA"
        /// (<see cref="ImageRendering.ParseCharacters"/>).
        /// </summary>
        public void AddFont(string name, string fontResource, float pointSize, string characters, int glyphsPerLine = 16)
        {
            AddFont(name, ReadSource(fontResource), pointSize, characters, glyphsPerLine);
        }

        internal void AddFont(string name, byte[] data, float pointSize, string characters, int glyphsPerLine = 16)
        {
            IReadOnlyList<char> parsed = ImageRendering.ParseCharacters(characters);

            Register(new ImageSetEntry
            {
                Name = (NamePrefix ?? "") + name,
                SetName = SetName,
                RenderFont = (fontName, density) => ImageRendering.RenderFont(fontName, data,
                    (int)Math.Round((pointSize * 96.0f * density) / 72.0f), parsed, glyphsPerLine)
            });
        }

        internal void AddFont(string name, byte[] data, float pointSize, UInt16 minChar = 0x20, UInt16 maxChar = 0xff,
            int glyphsPerLine = 16)
        {
            Register(new ImageSetEntry
            {
                Name = (NamePrefix ?? "") + name,
                SetName = SetName,
                RenderFont = (fontName, density) => ImageRendering.RenderFont(fontName, data,
                    (int)Math.Round((pointSize * 96.0f * density) / 72.0f), minChar, maxChar, glyphsPerLine)
            });
        }

        void Add(string name, Func<float, ProcImage> render)
        {
            Add(name, render, ForceWhite);
        }

        void Add(string name, Func<float, ProcImage> render, bool forceWhite)
        {

            Register(new ImageSetEntry
            {
                Name = (NamePrefix ?? "") + name,
                SetName = SetName,
                Render = density =>
                {
                    ProcImage image = render(density);

                    if (forceWhite)
                        ImageRendering.ToWhite(image);

                    return image;
                }
            });
        }

        void Register(ImageSetEntry entry)
        {
            if (entries.TryGetValue(entry.Name, out ImageSetEntry existing))
            {
                if (existing.SetName == entry.SetName)
                    throw new InvalidOperationException(entry.SetName + " adds \"" + entry.Name + "\" twice");

                Console.WriteLine("Note: \"" + entry.Name + "\" from " + entry.SetName + " replaces " + existing.SetName + "'s");
            }

            entries[entry.Name] = entry;
        }

        /// <summary>
        /// A source's data: the set assembly's embedded resource of that file name ("GuitarRed.png"), for an image the
        /// set draws from a source (<see cref="AddGenerated"/>).
        /// </summary>
        public byte[] ReadSource(string fileName)
        {
            List<string> matches = sourceResources.Keys.Where(name =>
                name.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("/" + fileName, StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase)).ToList();

            if (matches.Count == 0)
            {
                throw new FileNotFoundException(SetName + ": no embedded resource \"" + fileName + "\" in " +
                    sourceAssembly.GetName().Name + " (it has: " + string.Join(", ", sourceResources.Keys) + ")");
            }

            if (matches.Count > 1)
            {
                throw new InvalidOperationException(SetName + ": \"" + fileName + "\" matches several embedded resources (" +
                    string.Join(", ", matches) + ")");
            }

            string resource = matches[0];

            using (Stream stream = sourceAssembly.GetManifestResourceStream(sourceResources[resource]))
            using (MemoryStream memory = new MemoryStream())
            {
                stream.CopyTo(memory);

                return memory.ToArray();
            }
        }
    }

    /// <summary>A registered image or font: rendered at each density once every set has registered.</summary>
    internal class ImageSetEntry
    {
        public string Name;
        public string SetName;
        public Func<float, ProcImage> Render;
        public Func<string, float, (ProcImage Image, SpriteFontDefinition Definition)> RenderFont;
    }
}
