using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Xml.Serialization;

namespace UILayout
{
    public class ImageManifestSheet
    {
        public string SheetName { get; set; }
        public int SheetWidth { get; set; }
        public int SheetHeight { get; set; }

        /// <summary>Pixels per layout unit of the sheet's images (1 in manifests from before densities).</summary>
        public float Density { get; set; } = 1;
        public List<ImageManifestSheetImage> Images { get; set; } = new List<ImageManifestSheetImage>();
        public List<SpriteFontDefinition> Fonts { get; set; } = new List<SpriteFontDefinition>();
    }

    public class ImageManifestSheetImage
    {
        public string ImageName { get; set; }
        public int XOffset { get; set; }
        public int YOffset { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public partial class ImageManifest
    {
        /// <summary>
        /// The name of the white pixel ImageSheetProcessor puts on every sheet (with white around it, so it can be
        /// stretched). Plain rectangles draw with it.
        /// </summary>
        public const string WhitePixelName = "SingleWhitePixel";

        public List<ImageManifestSheet> SpriteSheets { get; set; } = new List<ImageManifestSheet>();
    }
}
