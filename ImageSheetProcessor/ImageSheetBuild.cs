using System;
using System.Collections.Generic;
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
