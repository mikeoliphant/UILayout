using SkiaSharp;
using System;
using System.Threading.Tasks;

namespace UILayout
{
    public class SkiaLayout : Layout
    {
        public static new SkiaLayout Current { get { return Layout.Current as SkiaLayout; } }
        public static string DefaultTextureNamespace { get; set; } = "UILayout";

        bool imagesLoaded;

        public SkiaLayout()
        {
            GraphicsContext = new GraphicsContext2D();

            SKTypeface typeface = SKTypeface.FromFamilyName("Arial", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal,
                SKFontStyleSlant.Upright);

            // The sizes of the bitmap fonts (16 and 12 points at 96 DPI)
            Theme.Font = new UIFont { Typeface = typeface, TextSize = 21 };
            Theme.SmallFont = new UIFont { Typeface = typeface, TextSize = 16 };
        }

        /// <summary>
        /// Loads the images and puts them in the theme: the app's combined sheets (<see cref="Layout.ImageAssembly"/>)
        /// or UILayout's prebuilt ones, at the density of the scale. The window calls it once it has set the display
        /// scale (LayoutWindow does), before elements are made; later calls do nothing.
        /// </summary>
        public void LoadImages()
        {
            if (imagesLoaded)
                return;

            imagesLoaded = true;

            var loader = (ImageAssembly != null) ? new AssemblyResourceContentLoader(ImageAssembly) :
                new AssemblyResourceContentLoader(typeof(UILayout.DefaultTextures.TextureLoader).Assembly, DefaultTextureNamespace);

            UILayout.DefaultTextures.TextureLoader.LoadDefaultTextures(loader);
        }
    }
}
