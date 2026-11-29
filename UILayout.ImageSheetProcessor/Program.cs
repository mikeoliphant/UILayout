using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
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
    }
}
