using System;
using SkiaSharp;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Draws a SkiaLayout into an image of the window's size, on the CPU, and shows it in the window: only what changed (the layout's
    /// dirty area). For LayoutWindow and LayoutView.
    /// </summary>
    internal unsafe class LayoutPainter : IDisposable
    {
        readonly WindowSurface window;
        readonly SkiaLayout layout;
        SKSurface surface;
        byte* pixels;
        int width, height, rowBytes;
        double scale;

        public LayoutPainter(WindowSurface window, SkiaLayout layout)
        {
            this.window = window;
            this.layout = layout;
        }

        public bool HasSize(int width, int height) => (width == this.width) && (height == this.height);

        /// <summary>
        /// Makes the image the layout draws into, the window's size in pixels, and sets the layout's bounds in units.
        /// </summary>
        public void SetSize(int width, int height, double scale)
        {
            width = Math.Max(width, 1);
            height = Math.Max(height, 1);

            surface?.Dispose();

            surface = SKSurface.Create(new SKImageInfo(width, height, window.PixelsAreRgba ? SKColorType.Rgba8888 : SKColorType.Bgra8888,
                SKAlphaType.Premul));

            // A raster surface's pixels stay where they are for its lifetime
            using (SKPixmap pixmap = surface.PeekPixels())
            {
                pixels = (byte*)pixmap.GetPixels();
                rowBytes = pixmap.RowBytes;
            }

            this.width = width;
            this.height = height;
            this.scale = scale;

            layout.GraphicsContext.Canvas = surface.Canvas;

            layout.SetBounds(new RectF(0, 0, (float)(width / scale), (float)(height / scale)));
            layout.UpdateLayout();
            layout.AddDirtyRect(layout.Bounds);
        }

        /// <summary>
        /// Draws the dirty area and shows it. The canvas is clipped to the dirty area's pixels, so what is drawn and what is shown are
        /// the same pixels.
        /// </summary>
        public void Render(UIColor clearColor)
        {
            if (!layout.HaveDirty) return;

            RectF dirty = layout.DirtyRect;
            dirty.IntersectWith(layout.Bounds);

            int left = Math.Clamp((int)Math.Floor(dirty.X * scale), 0, width);
            int top = Math.Clamp((int)Math.Floor(dirty.Y * scale), 0, height);
            int right = Math.Clamp((int)Math.Ceiling(dirty.Right * scale), 0, width);
            int bottom = Math.Clamp((int)Math.Ceiling(dirty.Bottom * scale), 0, height);

            // The elements drawn are the ones in those whole pixels, which are all cleared: an element only in the part
            // of a pixel outside the dirty area (a frame's edge just below it) is drawn again too
            layout.DirtyRect = new RectF((float)(left / scale), (float)(top / scale), (float)((right - left) / scale),
                (float)((bottom - top) / scale));

            SKCanvas canvas = surface.Canvas;

            canvas.Save();
            canvas.ResetMatrix();
            canvas.ClipRect(new SKRect(left, top, right, bottom));
            canvas.Clear(clearColor.NativeColor);
            canvas.SetMatrix(SKMatrix.CreateScale((float)scale, (float)scale));

            layout.GraphicsContext.BeginDraw();
            layout.Draw();
            layout.GraphicsContext.EndDraw();

            canvas.Restore();
            canvas.Flush();

            if ((right > left) && (bottom > top))
            {
                window.PresentPixels(new ReadOnlySpan<byte>(pixels, rowBytes * height), width, height, rowBytes, left, top, right - left,
                    bottom - top);
            }
        }

        public void Dispose()
        {
            surface?.Dispose();
            surface = null;
            pixels = null;
        }
    }
}
