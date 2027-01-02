using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Text;

namespace UILayout
{
    public partial class GraphicsContext2D
    {
        // Quads drawn at once: more than most screens have, and a change of texture draws them anyway
        const int BatchQuads = 2048;

        readonly GpuDevice device;
        readonly QuadBatch quads;

        /// <summary>
        /// The white pixel rectangles draw with after drawing from a texture that has none of its own (one not from a
        /// sheet, or from a sheet made before every sheet had one): the first sheet's (UILayout's default sheet)
        /// unless set.
        /// </summary>
        public UIImage SingleWhitePixelImage { get; set; }

        // Each sheet's white pixel, by its texture, and the texture last drawn from: a rectangle uses that texture's
        // pixel, so it doesn't break the batch.
        Dictionary<Texture, UIImage> whitePixels = new Dictionary<Texture, UIImage>();
        Texture lastTexture;

        UIImage whitePixel;
        Texture whitePixelTexture;

        public float Scale { get; set; } = 1.0f;

        /// <summary>Whether images are point sampled (<see cref="QuadBatch.PointSampled"/>), for pixel art. False by default.</summary>
        public bool PointSampled
        {
            get => quads.PointSampled;
            set => quads.PointSampled = value;
        }

        /// <param name="device">The device to draw with, current on the calling thread.</param>
        public GraphicsContext2D(GpuDevice device)
        {
            this.device = device;

            quads = new QuadBatch(device, BatchQuads);
        }

        /// <summary>
        /// Adds a sheet's white pixel (done as its manifest loads).
        /// </summary>
        public void AddWhitePixel(UIImage image)
        {
            whitePixels[image.Texture] = image;

            if (SingleWhitePixelImage == null)
                SingleWhitePixelImage = image;
        }

        public void BeginDraw()
        {
            clips.Clear();

            lastTexture = null;
            whitePixel = null;

            // Quads are added in the window's pixels, from its top left
            quads.Begin(Matrix4x4.CreateOrthographicOffCenter(0, device.Width, device.Height, 0, -1, 1));
        }

        public void EndDraw()
        {
            quads.End();
        }

        /// <summary>
        /// Draws what was added so far, to then draw something with OpenGL over it (<see cref="GpuDevice.GL"/>). Between BeginDraw
        /// and EndDraw: the clip stays, for what is added after it. It doesn't apply to your own drawing.
        /// </summary>
        public void Flush()
        {
            quads.Flush();
        }

        // ---- clipping -----------------------------------------------------------------------------------------------

        // The clip rectangles pushed (layout units), each already cut to the one before. Draws are cut to the last one
        // here, rather than with a scissor rectangle, which would break the batch at every change. Rotated draws aren't cut.
        List<RectF> clips = new List<RectF>();

        /// <summary>
        /// Cuts what is drawn from now on to the rectangle (within the current clip), until <see cref="PopClip"/>.
        /// </summary>
        public void PushClip(in RectF rectangle)
        {
            RectF clip = rectangle;

            if (clips.Count > 0)
            {
                RectF outer = clips[clips.Count - 1];

                float left = Math.Max(clip.X, outer.X);
                float top = Math.Max(clip.Y, outer.Y);
                float right = Math.Min(clip.Right, outer.Right);
                float bottom = Math.Min(clip.Bottom, outer.Bottom);

                clip = new RectF(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
            }

            clips.Add(clip);
        }

        public void PopClip()
        {
            if (clips.Count > 0)
                clips.RemoveAt(clips.Count - 1);
        }

        // Cuts a draw to the clip: destination (layout units) shows source (texture pixels), and both shrink together,
        // by whole source pixels. Stretched sources at most 2 pixels across (a nine-patch's middle, a rectangle's single
        // pixel) look the same all over: they just draw smaller. False: nothing is left to draw.
        bool Clip(ref RectF destination, ref Rectangle source)
        {
            RectF clip = clips[clips.Count - 1];

            float x = destination.X;
            float width = destination.Width;
            int sourceX = source.X;
            int sourceWidth = source.Width;

            if (!ClipAxis(ref x, ref width, ref sourceX, ref sourceWidth, clip.X, clip.Right))
                return false;

            float y = destination.Y;
            float height = destination.Height;
            int sourceY = source.Y;
            int sourceHeight = source.Height;

            if (!ClipAxis(ref y, ref height, ref sourceY, ref sourceHeight, clip.Y, clip.Bottom))
                return false;

            destination = new RectF(x, y, width, height);
            source = new Rectangle(sourceX, sourceY, sourceWidth, sourceHeight);

            return true;
        }

        static bool ClipAxis(ref float start, ref float size, ref int sourceStart, ref int sourceSize, float min,
            float max)
        {
            float end = start + size;

            if ((start >= min) && (end <= max))
                return true;

            if ((end <= min) || (start >= max) || (sourceSize <= 0))
                return false;

            if ((sourceSize <= 2) && (size > sourceSize))
            {
                start = Math.Max(start, min);
                size = Math.Min(end, max) - start;

                return size > 0;
            }

            // Whole source pixels cut from each end: at least as much as lies outside.
            float pixel = size / sourceSize;
            int cutStart = (start < min) ? (int)MathF.Ceiling(((min - start) / pixel) - 0.001f) : 0;
            int cutEnd = (end > max) ? (int)MathF.Ceiling(((end - max) / pixel) - 0.001f) : 0;
            int remaining = sourceSize - cutStart - cutEnd;

            if (remaining <= 0)
                return false;

            sourceStart += cutStart;
            sourceSize = remaining;
            start += cutStart * pixel;
            size = remaining * pixel;

            return true;
        }

        // A position in layout units as the nearest whole device pixel (layout units times Scale). Halves always go up: to
        // even (MathF.Round), edges a whole number of pixels apart could round apart or together, such as the corners of a
        // nine-patch centered on half a pixel. A little more than half, as a half can be just under it in floating point.
        float Snap(float value)
        {
            return MathF.Floor((value * Scale) + 0.501f);
        }

        // A draw at a position and scale, its origin in source pixels. The top left goes on a whole device pixel, so an
        // image whose density matches the scale is drawn pixel for pixel.
        void DrawAt(Texture texture, float x, float y, Rectangle source, UIColor color, float scale, Vector2 origin)
        {
            // The drawn rectangle: the origin's source pixel is at (x, y).
            RectF destination = new RectF(x - (origin.X * scale), y - (origin.Y * scale), source.Width * scale,
                source.Height * scale);

            if ((clips.Count > 0) && !Clip(ref destination, ref source))
                return;

            float left = Snap(destination.X);
            float top = Snap(destination.Y);

            AddQuad(texture, left, top, left + (destination.Width * Scale), top + (destination.Height * Scale), source, color);
        }

        // A draw into a rectangle. Its edges are rounded to device pixels on their own, so pieces sharing an edge (a
        // nine-patch's) meet.
        void DrawInto(Texture texture, in RectF rectangle, Rectangle source, UIColor color)
        {
            RectF destination = rectangle;

            if ((clips.Count > 0) && !Clip(ref destination, ref source))
                return;

            float left = Snap(destination.X);
            float top = Snap(destination.Y);
            float right = Snap(destination.Right);
            float bottom = Snap(destination.Bottom);

            if ((right <= left) || (bottom <= top) || (source.Width <= 0) || (source.Height <= 0))
                return;

            AddQuad(texture, left, top, right, bottom, source, color);
        }

        // The edges in device pixels
        void AddQuad(Texture texture, float left, float top, float right, float bottom, Rectangle source, UIColor color)
        {
            SetQuad(texture, new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), new Vector2(left, bottom),
                source, color);
        }

        // The corners in device pixels, clockwise from the source's top left
        void SetQuad(Texture texture, Vector2 topLeft, Vector2 topRight, Vector2 bottomRight, Vector2 bottomLeft, Rectangle source,
            UIColor color)
        {
            lastTexture = texture;

            float sourceLeft = (float)source.Left / texture.Width;
            float sourceTop = (float)source.Top / texture.Height;
            float sourceRight = (float)source.Right / texture.Width;
            float sourceBottom = (float)source.Bottom / texture.Height;

            Span<QuadVertex> vertices = quads.AddQuad(texture);

            vertices[0] = new QuadVertex { Position = new Vector3(topLeft, 0), TexturePosition = new Vector2(sourceLeft, sourceTop), Color = color };
            vertices[1] = new QuadVertex { Position = new Vector3(topRight, 0), TexturePosition = new Vector2(sourceRight, sourceTop), Color = color };
            vertices[2] = new QuadVertex { Position = new Vector3(bottomRight, 0), TexturePosition = new Vector2(sourceRight, sourceBottom), Color = color };
            vertices[3] = new QuadVertex { Position = new Vector3(bottomLeft, 0), TexturePosition = new Vector2(sourceLeft, sourceBottom), Color = color };
        }

        // ---- drawing ------------------------------------------------------------------------------------------------

        static Rectangle Source(UIImage image)
        {
            return new Rectangle(image.XOffset, image.YOffset, image.Width, image.Height);
        }

        static Rectangle Source(UIImage image, in Rectangle srcRectangle)
        {
            return new Rectangle(srcRectangle.X + image.XOffset, srcRectangle.Y + image.YOffset, srcRectangle.Width,
                srcRectangle.Height);
        }

        // Drawn at a position: at the image's logical size (its pixels divided by its density), times any scale.

        public void DrawImage(UIImage image, float x, float y)
        {
            DrawAt(image.Texture, x, y, Source(image), UIColor.White, 1 / image.Density, Vector2.Zero);
        }

        public void DrawImage(UIImage image, float x, float y, in UIColor color)
        {
            DrawAt(image.Texture, x, y, Source(image), color.NativeColor, 1 / image.Density, Vector2.Zero);
        }

        public void DrawImage(UIImage image, float x, float y, in UIColor color, float scale)
        {
            DrawAt(image.Texture, x, y, Source(image), color.NativeColor, scale / image.Density,
                Vector2.One);
        }

        public void DrawImage(UIImage image, float x, float y, in Rectangle srcRectangle)
        {
            DrawAt(image.Texture, x, y, Source(image, srcRectangle), UIColor.White, 1 / image.Density,
                Vector2.Zero);
        }

        public void DrawImage(UIImage image, float x, float y, in Rectangle srcRectangle, in UIColor color)
        {
            DrawAt(image.Texture, x, y, Source(image, srcRectangle), color.NativeColor, 1 / image.Density,
                Vector2.Zero);
        }

        public void DrawImage(UIImage image, float x, float y, in Rectangle srcRectangle, in UIColor color,
            float scale)
        {
            DrawAt(image.Texture, x, y, Source(image, srcRectangle), color.NativeColor, scale / image.Density,
                Vector2.One);
        }

        public void DrawImage(UIImage image, in Rectangle srcRectangle, in RectF destRectangle)
        {
            DrawInto(image.Texture, destRectangle, Source(image, srcRectangle), UIColor.White);
        }

        public void DrawImage(UIImage image, in Rectangle srcRectangle, in RectF destRectangle, UIColor color)
        {
            DrawInto(image.Texture, destRectangle, Source(image, srcRectangle), color.NativeColor);
        }

        // Not clipped (rotated).
        public void DrawImage(UIImage image, float x, float y, in UIColor color, float rotation,
            in Vector2 origin, float scale)
        {
            Rectangle source = Source(image);
            float pixelScale = scale * Scale / image.Density;

            // Around the origin (source pixels), which goes to the position
            Matrix3x2 transform = Matrix3x2.CreateTranslation(-origin) * Matrix3x2.CreateScale(pixelScale) *
                Matrix3x2.CreateRotation(rotation) * Matrix3x2.CreateTranslation(new Vector2(x, y) * Scale);

            SetQuad(image.Texture, Vector2.Transform(Vector2.Zero, transform), Vector2.Transform(new Vector2(source.Width, 0), transform),
                Vector2.Transform(new Vector2(source.Width, source.Height), transform),
                Vector2.Transform(new Vector2(0, source.Height), transform), source, color.NativeColor);
        }

        // What to draw plain colors with: the last texture's own white pixel, if it has one. Kept, as it's asked for with every shape.
        UIImage WhitePixel
        {
            get
            {
                if ((whitePixel == null) || (whitePixelTexture != lastTexture))
                {
                    whitePixelTexture = lastTexture;

                    if ((lastTexture == null) || !whitePixels.TryGetValue(lastTexture, out whitePixel))
                        whitePixel = SingleWhitePixelImage;
                }

                return whitePixel;
            }
        }

        public void DrawRectangle(in RectF rectangle, in UIColor color)
        {
            UIImage whitePixel = WhitePixel;

            DrawInto(whitePixel.Texture, rectangle, Source(whitePixel), color.NativeColor);
        }

        /// <summary>
        /// Draws a rectangle blending from corner to corner. It's drawn as two triangles, so it's an even gradient if the
        /// colors change as much along the top as along the bottom; otherwise a diagonal can show.
        /// </summary>
        public void DrawGradient(in RectF rectangle, in UIColor topLeft, in UIColor topRight, in UIColor bottomLeft, in UIColor bottomRight)
        {
            UIImage whitePixel = WhitePixel;

            RectF destination = rectangle;
            Rectangle source = Source(whitePixel);

            if ((clips.Count > 0) && !Clip(ref destination, ref source))
                return;

            float left = Snap(destination.X);
            float top = Snap(destination.Y);
            float right = Snap(destination.Right);
            float bottom = Snap(destination.Bottom);

            if ((right <= left) || (bottom <= top))
                return;

            // The colors where the clip cut it
            RectF whole = rectangle;
            UIColor topLeftColor = topLeft.NativeColor;
            UIColor topRightColor = topRight.NativeColor;
            UIColor bottomLeftColor = bottomLeft.NativeColor;
            UIColor bottomRightColor = bottomRight.NativeColor;

            UIColor ColorAt(float x, float y)
            {
                float across = (x - whole.X) / whole.Width;

                return UIColor.Lerp(UIColor.Lerp(topLeftColor, topRightColor, across), UIColor.Lerp(bottomLeftColor, bottomRightColor, across),
                    (y - whole.Y) / whole.Height);
            }

            lastTexture = whitePixel.Texture;

            Vector2 texturePosition = new Vector2((source.X + (source.Width * 0.5f)) / whitePixel.Texture.Width,
                (source.Y + (source.Height * 0.5f)) / whitePixel.Texture.Height);

            Span<QuadVertex> vertices = quads.AddQuad(whitePixel.Texture);

            vertices[0] = new QuadVertex { Position = new Vector3(left, top, 0), TexturePosition = texturePosition, Color = ColorAt(destination.X, destination.Y) };
            vertices[1] = new QuadVertex { Position = new Vector3(right, top, 0), TexturePosition = texturePosition, Color = ColorAt(destination.Right, destination.Y) };
            vertices[2] = new QuadVertex { Position = new Vector3(right, bottom, 0), TexturePosition = texturePosition, Color = ColorAt(destination.Right, destination.Bottom) };
            vertices[3] = new QuadVertex { Position = new Vector3(left, bottom, 0), TexturePosition = texturePosition, Color = ColorAt(destination.X, destination.Bottom) };
        }

        public void DrawText(ReadOnlySpan<char> text, UIFont font, float x, float y, in UIColor color)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, 1.0f);
        }

        public void DrawText(ReadOnlySpan<char> text, UIFont font, float x, float y, in UIColor color, float scale)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, scale);
        }

        public void DrawText(String text, UIFont font, float x, float y, in UIColor color)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, 1.0f);
        }
        public void DrawText(String text, UIFont font, float x, float y, in UIColor color, float scale)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, scale);
        }

        public void DrawText(StringBuilder text, UIFont font, float x, float y, in UIColor color)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, 1.0f);
        }

        public void DrawText(StringBuilder text, UIFont font, float x, float y, in UIColor color, float scale)
        {
            font.SpriteFont.DrawString(text, this, x, y, color, scale);
        }
    }
}
