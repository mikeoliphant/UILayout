using System;
using System.Drawing;
using System.IO;
using StbImageSharp;

namespace UILayout
{
    public partial class UIImage
    {
        public Texture Texture { get; private set; }
        public virtual int ActualWidth { get { return Texture.Width; } }
        public virtual int ActualHeight { get { return Texture.Height; } }

        public UIImage(int width, int height)
            : this(new Texture(GpuLayout.Current.Host.Device, width, height))
        {
        }

        public UIImage(Texture texture)
        {
            this.Texture = texture;

            Width = Texture.Width;
            Height = Texture.Height;
        }

        /// <summary>
        /// Loads an image (PNG, JPEG, ...) with premultiplied alpha, as everything is drawn, and with mipmaps, so it
        /// draws smoothly when smaller than its size.
        /// </summary>
        public UIImage(Stream stream)
            : this(stream, mipmaps: true)
        {
        }

        public UIImage(Stream stream, bool mipmaps)
            : this(LoadTexture(stream, mipmaps))
        {
        }

        public UIImage(UIImage baseImage)
        {
            Texture = baseImage.Texture;
            Density = baseImage.Density;
        }

        static Texture LoadTexture(Stream stream, bool mipmaps)
        {
            ImageResult image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            UIColor[] pixels = new UIColor[image.Width * image.Height];

            for (int i = 0; i < pixels.Length; i++)
            {
                byte alpha = image.Data[(i * 4) + 3];

                pixels[i] = new UIColor(Premultiply(image.Data[i * 4], alpha), Premultiply(image.Data[(i * 4) + 1], alpha),
                    Premultiply(image.Data[(i * 4) + 2], alpha), alpha);
            }

            Texture texture = new Texture(GpuLayout.Current.Host.Device, image.Width, image.Height, mipmaps);

            texture.SetData(pixels);

            if (mipmaps) SetMipmaps(texture, pixels);

            return texture;
        }

        static byte Premultiply(byte value, byte alpha) => (byte)((value * alpha) / 255);

        // Each level a box filter of the one above (of premultiplied colors, so transparent pixels don't darken their
        // neighbors)
        static void SetMipmaps(Texture texture, UIColor[] data)
        {
            int width = texture.Width;
            int height = texture.Height;

            for (int level = 1; level < texture.LevelCount; level++)
            {
                int levelWidth = Math.Max(1, width / 2);
                int levelHeight = Math.Max(1, height / 2);

                UIColor[] levelData = new UIColor[levelWidth * levelHeight];

                for (int y = 0; y < levelHeight; y++)
                {
                    int y0 = Math.Min(y * 2, height - 1);
                    int y1 = Math.Min((y * 2) + 1, height - 1);

                    for (int x = 0; x < levelWidth; x++)
                    {
                        int x0 = Math.Min(x * 2, width - 1);
                        int x1 = Math.Min((x * 2) + 1, width - 1);

                        UIColor c00 = data[(y0 * width) + x0];
                        UIColor c10 = data[(y0 * width) + x1];
                        UIColor c01 = data[(y1 * width) + x0];
                        UIColor c11 = data[(y1 * width) + x1];

                        levelData[(y * levelWidth) + x] = new UIColor(
                            (byte)((c00.R + c10.R + c01.R + c11.R + 2) / 4),
                            (byte)((c00.G + c10.G + c01.G + c11.G + 2) / 4),
                            (byte)((c00.B + c10.B + c01.B + c11.B + 2) / 4),
                            (byte)((c00.A + c10.A + c01.A + c11.A + 2) / 4));
                    }
                }

                texture.SetData(levelData, level);

                data = levelData;
                width = levelWidth;
                height = levelHeight;
            }
        }

        /// <summary>Draws from another image's texture (a sheet); the caller sets the offsets, size and density.</summary>
        internal void UseSheet(UIImage sheet)
        {
            Texture = sheet.Texture;
        }

        UIColor[] premultipliedData;

        /// <summary>The image's pixels, with straight (not premultiplied) alpha.</summary>
        public UIColor[] GetData()
        {
            UIColor[] data = new UIColor[Width * Height];

            Texture.GetData(data, new Rectangle(XOffset, YOffset, Width, Height));

            for (int i = 0; i < data.Length; i++)
            {
                UIColor color = data[i];

                if ((color.A != 0) && (color.A != 255))
                {
                    data[i] = new UIColor((byte)Math.Min(255, (color.R * 255) / color.A),
                        (byte)Math.Min(255, (color.G * 255) / color.A), (byte)Math.Min(255, (color.B * 255) / color.A),
                        color.A);
                }
            }

            return data;
        }

        /// <summary>Sets the image's pixels, given with straight (not premultiplied) alpha.</summary>
        public void SetData(UIColor[] setData)
        {
            if ((premultipliedData == null) || (premultipliedData.Length != setData.Length))
                premultipliedData = new UIColor[setData.Length];

            for (int i = 0; i < setData.Length; i++)
                premultipliedData[i] = setData[i].NativeColor;

            Texture.SetData(premultipliedData, new Rectangle(XOffset, YOffset, Width, Height));
        }
    }
}
