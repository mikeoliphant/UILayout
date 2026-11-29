using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ImageSheetProcessor
{
    /// <summary>
    /// The image processor as a tool: renders the image sets of image DLLs (in order: a later one's images replace an
    /// earlier one's of the same name) into one set of sheets.
    ///
    ///   dotnet ImageSheetProcessor.dll --out DIR --name SHEETNAME [--densities 1,1.5,2] IMAGES.dll...
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            string destPath = null;
            string sheetName = null;
            List<float> densities = new List<float> { 1 };
            List<string> setAssemblies = new List<string>();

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

                        default:
                            setAssemblies.Add(args[i]);
                            break;
                    }
                }

                if ((destPath == null) || (sheetName == null) || (setAssemblies.Count == 0))
                {
                    Console.Error.WriteLine("Usage: ImageSheetProcessor --out DIR --name SHEETNAME [--densities 1,1.5,2] IMAGES.dll...");

                    return 2;
                }

                ImageSheetBuild build = new ImageSheetBuild();

                foreach (string setAssembly in setAssemblies)
                    build.AddSetAssembly(setAssembly);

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
