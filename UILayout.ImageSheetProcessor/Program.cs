using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ImageSheetProcessor
{
    /// <summary>
    /// The image processor as a tool: renders image sets into one set of sheets. The sets are image DLLs and lists of
    /// image files (--sources, written by ImageSheets.targets; see ImageSheetBuild.AddSourceList), in the order given: a
    /// later set's image replaces an earlier one's of the same name.
    ///
    ///   dotnet UILayout.ImageSheetProcessor.dll --out DIR --name SHEETNAME [--densities 1,1.5,2] [--max-size 1024]
    ///     (IMAGES.dll | --sources LIST)...
    ///
    /// --max-size is a sheet's largest width and height in pixels.
    ///
    /// And text as SVG outlines (TextOutlines), for a logo or label in a font an app can't ship: run once, keep the SVG.
    ///
    ///   dotnet UILayout.ImageSheetProcessor.dll text-svg --font FONT.ttf --text TEXT --size UNITS [--rotate] --out FILE.svg
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            if ((args.Length > 0) && (args[0] == "text-svg"))
                return TextSvg(args);

            string destPath = null;
            string sheetName = null;
            List<float> densities = new List<float> { 1 };
            int maxSheetSize = 1024;
            // In order: (true, a list of image files) or (false, an image DLL)
            List<(bool IsList, string Path)> inputs = new List<(bool, string)>();

            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--out":
                            destPath = args[++i];
                            break;

                        case "--name":
                            sheetName = args[++i];
                            break;

                        case "--densities":
                            densities = args[++i].Split(',').Select(density => float.Parse(density, CultureInfo.InvariantCulture)).ToList();
                            break;

                        case "--max-size":
                            maxSheetSize = int.Parse(args[++i], CultureInfo.InvariantCulture);
                            break;

                        case "--sources":
                            inputs.Add((true, args[++i]));
                            break;

                        default:
                            inputs.Add((false, args[i]));
                            break;
                    }
                }

                if ((destPath == null) || (sheetName == null) || (inputs.Count == 0))
                {
                    Console.Error.WriteLine("Usage: UILayout.ImageSheetProcessor --out DIR --name SHEETNAME [--densities 1,1.5,2] " +
                        "[--max-size 1024] (IMAGES.dll | --sources LIST)...");

                    return 2;
                }

                ImageSheetBuild build = new ImageSheetBuild { MaxSheetSize = maxSheetSize };

                foreach ((bool isList, string path) in inputs)
                {
                    if (isList)
                        build.AddSourceList(path);
                    else
                        build.AddSetAssembly(path);
                }

                build.Write(destPath, sheetName, densities);

                Console.WriteLine("Wrote " + sheetName + " (" + string.Join(", ", densities.Select(density => density.ToString(CultureInfo.InvariantCulture) + "x")) + ") to " + destPath);

                return 0;
            }
            catch (Exception ex)
            {
                // One line MSBuild shows as an error, then the detail
                Console.Error.WriteLine("ImageSheetProcessor: error: " + ex.Message);
                Console.Error.WriteLine(ex);

                return 1;
            }
        }

        // text-svg --font FONT.ttf --text TEXT --size UNITS [--rotate] --out FILE.svg
        static int TextSvg(string[] args)
        {
            string fontPath = null;
            string text = null;
            float size = 0;
            bool rotated = false;
            string outPath = null;

            try
            {
                for (int i = 1; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--font":
                            fontPath = args[++i];
                            break;

                        case "--text":
                            text = args[++i];
                            break;

                        case "--size":
                            size = float.Parse(args[++i], CultureInfo.InvariantCulture);
                            break;

                        case "--rotate":
                            rotated = true;
                            break;

                        case "--out":
                            outPath = args[++i];
                            break;

                        default:
                            throw new ArgumentException("Unknown argument \"" + args[i] + "\"");
                    }
                }

                if ((fontPath == null) || string.IsNullOrEmpty(text) || (size <= 0) || (outPath == null))
                {
                    Console.Error.WriteLine("Usage: UILayout.ImageSheetProcessor text-svg --font FONT.ttf --text TEXT --size UNITS " +
                        "[--rotate] --out FILE.svg");

                    return 2;
                }

                string svg = TextOutlines.ToSvg(File.ReadAllBytes(fontPath), text, size, rotated, Path.GetFileName(fontPath));

                File.WriteAllText(outPath, svg);

                Console.WriteLine("Wrote " + outPath);

                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ImageSheetProcessor: error: " + ex.Message);

                return 1;
            }
        }
    }
}
