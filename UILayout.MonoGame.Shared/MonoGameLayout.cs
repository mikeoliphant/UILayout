using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace UILayout
{
    public partial class MonoGameLayout : Layout
    {        
        public static new MonoGameLayout Current { get { return Layout.Current as MonoGameLayout; } }
        public static string DefaultTextureNamespace { get; set; } = "UILayout";

        public MonoGameHost Host { get; private set; }

        public RectF UnscaledBounds { get; private set; } = RectF.Empty;

        // Drawing and the layout's size in units follow the scale; then the images (Layout.OnScaleChanged). That can
        // load another density's sheets, so outside a frame (a scale set by the window or the plugin host) this host's
        // context must be current, not another host's on the same thread.
        protected override void OnScaleChanged()
        {
            Host?.MakeCurrent();

            float total = TotalScale;

            if (GraphicsContext != null)
                GraphicsContext.Scale = total;

            if (!UnscaledBounds.IsEmpty)
            {
                base.SetBounds(new RectF(UnscaledBounds.X, UnscaledBounds.Y, UnscaledBounds.Width / total, UnscaledBounds.Height / total));
            }

            base.OnScaleChanged();
        }

        public override bool InputIsActive
        {
            get
            {
                return Host.IsActive;
            }
        }

        public MonoGameLayout()
        {
        }

        public virtual void SetHost(MonoGameHost host)
        {
            this.Host = host;

            GraphicsContext = new GraphicsContext2D(new SpriteBatch(Host.GraphicsDevice)) { Scale = TotalScale };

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
#if ANDROID
            return KeyboardInput.Show(title, null, defaultText);
#else
            try
            {
                Process process = new Process();
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.FileName = "zenity";
                process.StartInfo.Arguments = "--entry --title=\"" + title + "\" --entry-text=\"" + defaultText + "\"";

                process.Start();
                return process.StandardOutput.ReadToEndAsync();
            }
            catch { }

            return null;
#endif
        }

        public override void SetBounds(in RectF bounds)
        {
            this.UnscaledBounds = bounds;

            base.SetBounds(new RectF(bounds.X, bounds.Y, bounds.Width / TotalScale, bounds.Height / TotalScale));
        }

        public override void Draw(UIElement startElement)
        {
            GraphicsContext.BeginDraw();

            base.Draw(startElement);

            GraphicsContext.EndDraw();
        }
    }
}
