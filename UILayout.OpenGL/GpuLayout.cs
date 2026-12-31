using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace UILayout
{
    /// <summary>A layout drawn on the GPU, by a <see cref="GpuHost"/>.</summary>
    public partial class GpuLayout : Layout
    {
        public static new GpuLayout Current { get { return Layout.Current as GpuLayout; } }
        public static string DefaultTextureNamespace { get; set; } = "UILayout";

        public GpuHost Host { get; private set; }

        /// <summary>The window, in its pixels.</summary>
        public RectF UnscaledBounds { get; private set; } = RectF.Empty;

        /// <summary>
        /// The window's edges the layout keeps clear of, in window pixels: none, or (from Android's window, by LayoutView) the system's
        /// bars and a phone's camera cutout and rounded corners, which Android draws apps under. The layout's bounds are the
        /// window less these; nothing is drawn or touched outside them.
        /// </summary>
        public LayoutPadding SafeInsets
        {
            get => safeInsets;

            set
            {
                safeInsets = value;

                if (!UnscaledBounds.IsEmpty)
                    base.SetBounds(ScaledBounds());

                Host?.Redraw();
            }
        }

        LayoutPadding safeInsets;

        // The window less the safe insets, in layout units
        RectF ScaledBounds()
        {
            float total = TotalScale;
            RectF window = UnscaledBounds;

            float left = window.X + safeInsets.Left;
            float top = window.Y + safeInsets.Top;
            float width = Math.Max(0, window.Width - safeInsets.Left - safeInsets.Right);
            float height = Math.Max(0, window.Height - safeInsets.Top - safeInsets.Bottom);

            return new RectF(left / total, top / total, width / total, height / total);
        }

        // Drawing and the layout's size in units follow the scale; then the images (Layout.OnScaleChanged)
        protected override void OnScaleChanged()
        {
            if (GraphicsContext != null)
                GraphicsContext.Scale = TotalScale;

            if (!UnscaledBounds.IsEmpty)
                base.SetBounds(ScaledBounds());

            base.OnScaleChanged();

            // Drawn at the new scale, also if the images stay the same (which marks nothing dirty)
            Host?.Redraw();
        }

        public override bool InputIsActive
        {
            get
            {
                return Host.IsActive;
            }
        }

        /// <summary>Called by the host as it takes the layout, with its device current.</summary>
        public virtual void SetHost(GpuHost host)
        {
            this.Host = host;

            GraphicsContext = new GraphicsContext2D(host.Device) { Scale = TotalScale };

            // The app's combined sheets (ImageAssembly), or UILayout's prebuilt ones
            var loader = (ImageAssembly != null) ? new AssemblyResourceContentLoader(ImageAssembly) :
                new AssemblyResourceContentLoader(typeof(UILayout.DefaultTextures.TextureLoader).Assembly, DefaultTextureNamespace);

            UILayout.DefaultTextures.TextureLoader.LoadDefaultTextures(loader);

            // The default sheet's white pixel is the fallback, by its handle: a scale change points that at the sheet
            // of the new density, so the fallback stays on the sheet the other images now draw from (code drawing them
            // all with its texture, as a 3D scene can, relies on it). A texture of its own only if the sheet was made
            // before sheets had one.
            if (GraphicsContext.SingleWhitePixelImage != null)
            {
                GraphicsContext.SingleWhitePixelImage = GetImage(ImageManifest.WhitePixelName);
            }
            else
            {
                UIImage singleWhitePixelImage = new UIImage(1, 1);

                singleWhitePixelImage.SetData(new UIColor[] { UIColor.White });

                GraphicsContext.SingleWhitePixelImage = singleWhitePixelImage;
            }
        }

        // A large sheet takes a few hundred ms to get to the GPU: a few of them each frame, so it still draws smoothly
        protected override bool PrepareSheet(UIImage sheet)
        {
            const double MillisecondsPerFrame = 6;

            return sheet.Texture.UploadSome(MillisecondsPerFrame);
        }

        protected internal override void AddSheetWhitePixel(UIImage image)
        {
            GraphicsContext?.AddWhitePixel(image);
        }

        public void LoadImageManifest(ContentLoader loader, string manifestName)
        {
            using (Stream manifestStream = loader.OpenContentStream(Path.Combine("Textures", manifestName)))
            {
                ImageManifest.Load(loader, manifestStream, this);
            }
        }

        public override Task<string> GetKeyboardInputAsync(string title, string defaultText)
        {
            if (Windowing.TextDialog.IsNeeded)
                return base.GetKeyboardInputAsync(title, defaultText);

            try
            {
                Process process = new Process();
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.FileName = "zenity";
                process.StartInfo.ArgumentList.Add("--entry");
                process.StartInfo.ArgumentList.Add("--title=" + title);
                process.StartInfo.ArgumentList.Add("--entry-text=" + defaultText);

                process.Start();

                return process.StandardOutput.ReadToEndAsync();
            }
            catch { }

            return null;
        }

        public override void SetBounds(in RectF bounds)
        {
            this.UnscaledBounds = bounds;

            base.SetBounds(ScaledBounds());
        }

        public override void Draw(UIElement startElement)
        {
            GraphicsContext.BeginDraw();

            base.Draw(startElement);

            GraphicsContext.EndDraw();
        }
    }
}
