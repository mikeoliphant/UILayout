using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using UILayout;

namespace ImageSheetProcessor
{
    /// <summary>
    /// Builds one set of sheets from image sets: every set registers its images (<see cref="AddSet"/>, in order, so a
    /// later set's image replaces an earlier one of the same name), then <see cref="Write"/> renders them at each
    /// density, packs them and writes the sheets and one ImageManifest.xml.
    /// </summary>
    public class ImageSheetBuild
    {
        public int MaxSheetSize { get; set; } = 1024;
        public int GutterSize { get; set; } = 1;

        ImageSetBuilder builder = new ImageSetBuilder();

        public void AddSet(ImageSet set)
        {
            builder.BeginSet(set);

            set.AddImages(builder);
        }

        /// <summary>Adds the image set of an image DLL: its one public, non-abstract <see cref="ImageSet"/>.</summary>
        public void AddSetAssembly(string assemblyPath)
        {
            Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(assemblyPath));

            List<Type> setTypes = assembly.GetExportedTypes()
                .Where(type => typeof(ImageSet).IsAssignableFrom(type) && !type.IsAbstract).ToList();

            if (setTypes.Count != 1)
            {
                throw new InvalidOperationException(assemblyPath + " has " + setTypes.Count + " public ImageSet classes " +
                    "(it needs one)");
            }

            AddSet((ImageSet)Activator.CreateInstance(setTypes[0]));
        }

        /// <summary>
        /// Adds image files from a list (ImageSheets.targets writes it from ImageSource and ImageFont items), in its
        /// order. A line is tab separated:
        ///
        ///   kind (image or font), set (the declaring project: images of different sets may replace each other), path,
        ///   name (images: optional, default the file name; fonts: required), name prefix, ForceWhite (true or empty),
        ///   NinePatch (true or empty), size (images: units, "N" or "WxH", default the SVG's own; fonts: points),
        ///   density (PNGs: pixels per unit they're drawn for, default 1), characters (fonts: ranges, default U+20-FE)
        /// </summary>
        public void AddSourceList(string listPath)
        {
            string currentSet = null;

            foreach (string line in File.ReadAllLines(listPath))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                string[] fields = line.Split('\t');

                if (fields.Length != 10)
                    throw new InvalidDataException(listPath + ": expected 10 tab-separated fields: " + line);

                string kind = fields[0];
                string set = fields[1];
                string path = fields[2];
                string name = fields[3];

                if (set != currentSet)
                {
                    builder.BeginSet(set);

                    currentSet = set;
                }

                builder.NamePrefix = (fields[4].Length > 0) ? fields[4] : null;
                builder.ForceWhite = IsTrue(fields[5]);

                bool ninePatch = IsTrue(fields[6]);
                string size = fields[7];
                string source = set + ": " + path;

                byte[] data = File.ReadAllBytes(path);

                if (kind == "font")
                {
                    if ((name.Length == 0) || (size.Length == 0))
                        throw new InvalidDataException(source + ": an ImageFont needs a Name and a Size (points)");

                    string characters = fields[9];

                    if (characters.Length == 0)
                    {
                        builder.AddFont(name, data, ParseFloat(size, source));

                        continue;
                    }

                    try
                    {
                        builder.AddFont(name, data, ParseFloat(size, source), characters);
                    }
                    catch (FormatException ex)
                    {
                        throw new InvalidDataException(source + ": Characters: " + ex.Message);
                    }

                    continue;
                }

                if (kind != "image")
                    throw new InvalidDataException(listPath + ": unknown kind \"" + kind + "\"");

                if (name.Length == 0)
                    name = Path.GetFileNameWithoutExtension(path);

                string extension = Path.GetExtension(path).ToLowerInvariant();

                if (extension == ".svg")
                {
                    builder.AddSvg(name, data, source, ParseSize(size, source), ninePatch);
                }
                else if (extension == ".png")
                {
                    if (ninePatch || (size.Length > 0))
                        throw new InvalidDataException(source + ": NinePatch and Size are for SVGs");

                    builder.AddPng(name, data, (fields[8].Length > 0) ? ParseFloat(fields[8], source) : 1);
                }
                else
                {
                    throw new InvalidDataException(source + ": an ImageSource is an SVG or a PNG");
                }
            }
        }

        static bool IsTrue(string value)
        {
            return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }

        static float ParseFloat(string value, string source)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result) || (result <= 0))
                throw new InvalidDataException(source + ": \"" + value + "\" isn't a positive number");

            return result;
        }

        // "N" (square) or "WxH", in units; empty: the SVG's own size
        static SizeF? ParseSize(string value, string source)
        {
            if (value.Length == 0)
                return null;

            string[] parts = value.Split('x', 'X');

            if (parts.Length == 1)
            {
                float size = ParseFloat(parts[0], source);

                return new SizeF(size, size);
            }

            if (parts.Length != 2)
                throw new InvalidDataException(source + ": Size is \"N\" or \"WxH\", not \"" + value + "\"");

            return new SizeF(ParseFloat(parts[0], source), ParseFloat(parts[1], source));
        }

        /// <summary>
        /// Renders every image at each density and writes sheets named sheetName0, ... (density 1) and
        /// sheetName_1.5x_0, ... (others), and ImageManifest.xml, to destPath.
        /// </summary>
        public void Write(string destPath, string sheetName, IEnumerable<float> densities)
        {
            Directory.CreateDirectory(destPath);

            ImageManifest manifest = new ImageManifest();

            SheetPacker packer = new SheetPacker { MaxSheetSize = MaxSheetSize, GutterSize = GutterSize };

            foreach (float density in densities)
            {
                List<SheetImage> images = new List<SheetImage>();
                List<SpriteFontDefinition> fonts = new List<SpriteFontDefinition>();

                foreach (ImageSetEntry entry in builder.Entries)
                {
                    if (entry.RenderFont != null)
                    {
                        var font = entry.RenderFont(entry.Name, density);

                        fonts.Add(font.Definition);
                        images.Add(new SheetImage { Name = entry.Name, Image = font.Image });
                    }
                    else
                    {
                        images.Add(new SheetImage { Name = entry.Name, Image = entry.Render(density) });
                    }
                }

                string densitySheetName = (density == 1) ? sheetName :
                    sheetName + "_" + density.ToString(CultureInfo.InvariantCulture) + "x_";

                manifest.SpriteSheets.AddRange(packer.Pack(densitySheetName, images, fonts, density, destPath));
            }

            XmlSerializer serializer = new XmlSerializer(typeof(ImageManifest));

            using (Stream writer = File.Create(Path.Combine(destPath, "ImageManifest.xml")))
            {
                serializer.Serialize(writer, manifest);
            }
        }
    }
}
