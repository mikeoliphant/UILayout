using System;
using System.IO;
using System.Reflection;
using SkiaSharp;

namespace UILayout
{
    public partial class UIImage
    {
        public virtual int ActualWidth { get { return Bitmap.Width; } }
        public virtual int ActualHeight { get { return Bitmap.Height; } }

        SKBitmap bitmap;

        public SKBitmap Bitmap
        {
            get => bitmap;

            set
            {
                bitmap = value;

                this.Width = bitmap.Width;
                this.Height = bitmap.Height;
            }
        }

        // Loaded images are never changed: immutable, Skia draws them without copying, and a GPU canvas (as the SDL
        // window's) keeps their texture instead of uploading it again for every draw
        public UIImage(Stream stream)
        {
            SKBitmap bitmap = SKBitmap.Decode(stream);

            bitmap.SetImmutable();

            Bitmap = bitmap;
        }

        public UIImage(int width, int height)
            : this(new SKBitmap(width, height))
        {
            Bitmap.Erase(SKColors.Transparent);
        }

        public UIImage(SKBitmap bitmap)
        {
            this.Bitmap = bitmap;
        }

        public UIImage(UIImage baseImage)
        {
            Bitmap = baseImage.Bitmap;
        }

        /// <summary>Draws from another image's bitmap (a sheet); the caller sets the offsets, size and density.</summary>
        internal void UseSheet(UIImage sheet)
        {
            bitmap = sheet.Bitmap;
        }

        public void SetPixel(int x, int y, SKColor color)
        {
            Bitmap.SetPixel(x, y, color);
        }
        
        // An array of UIColors, as Skia sees it
        SKImageInfo DataInfo => new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        /// <summary>The image's pixels, with straight (not premultiplied) alpha.</summary>
        public unsafe UIColor[] GetData()
        {
            UIColor[] data = new UIColor[Width * Height];

            using SKPixmap pixels = bitmap.PeekPixels();

            bool read;

            fixed (UIColor* dataPointer = data)
            {
                read = pixels.ReadPixels(DataInfo, (IntPtr)dataPointer, DataInfo.RowBytes, XOffset, YOffset);
            }

            if (!read)
                throw new InvalidOperationException("The image's pixels can't be read");

            return data;
        }

        /// <summary>
        /// Sets the image's pixels, given with straight (not premultiplied) alpha. A loaded image, or part of a sheet, gets a
        /// bitmap of its own: other images drawn from the same one don't change.
        /// </summary>
        public unsafe void SetData(UIColor[] setData)
        {
            if (setData.Length != (Width * Height))
                throw new ArgumentException($"{setData.Length} pixels for an image of {Width}x{Height}", nameof(setData));

            if (bitmap.IsImmutable || (bitmap.Width != Width) || (bitmap.Height != Height))
            {
                bitmap = new SKBitmap(Width, Height);

                XOffset = 0;
                YOffset = 0;
            }

            using SKPixmap pixels = bitmap.PeekPixels();

            bool written;

            fixed (UIColor* dataPointer = setData)
            {
                using SKPixmap data = new SKPixmap(DataInfo, (IntPtr)dataPointer);

                written = data.ReadPixels(pixels);
            }

            if (!written)
                throw new InvalidOperationException("The image's pixels can't be set");

            // Skia may have a copy of the old ones
            bitmap.NotifyPixelsChanged();
        }
    }
}