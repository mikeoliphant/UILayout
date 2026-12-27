using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Numerics;

namespace UILayout
{
    /// <summary>
    /// An image on the GPU: 32-bit colors with premultiplied alpha, transparent until set. Smooth when drawn at another size
    /// than its own, unless drawn point sampled; for one drawn much smaller, give it mipmaps.
    ///
    /// Any thread can make one and set its pixels: they go to the GPU when it's drawn, or at once on the thread its device is
    /// current on.
    /// </summary>
    public unsafe class Texture : IDisposable
    {
        readonly GpuDevice device;

        // Set while the device wasn't current
        readonly List<(int Level, Rectangle Area, UIColor[] Pixels)> waiting = new List<(int, Rectangle, UIColor[])>();

        // Rows of the first of those that are on the GPU already
        int waitingRowsDone;

        uint name;
        int anisotropy = 1;
        bool pointSampled;
        bool disposed;

        public Texture(GpuDevice device, int width, int height, bool mipmaps = false)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

            this.device = device;

            Width = width;
            Height = height;
            LevelCount = 1;

            // Each level half as large, down to a single pixel
            if (mipmaps)
            {
                for (int size = Math.Max(width, height); size > 1; size /= 2)
                    LevelCount++;
            }
        }

        // Images are often just dropped
        ~Texture()
        {
            if (name != 0) device.DeleteTexture(name);
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>1, or with mipmaps the number of sizes. Setting the smaller ones is up to who sets the first.</summary>
        public int LevelCount { get; }

        // Those the GPU has: only the first if it can't have mipmaps of this size
        int UsedLevelCount => device.HasMipmapsOfAnySize || (BitOperations.IsPow2(Width) && BitOperations.IsPow2(Height)) ? LevelCount : 1;

        Rectangle LevelArea(int level) => new Rectangle(0, 0, Math.Max(1, Width >> level), Math.Max(1, Height >> level));

        /// <summary>Sets all of a level's pixels, top row first.</summary>
        public void SetData(ReadOnlySpan<UIColor> pixels, int level = 0) => SetData(pixels, LevelArea(level), level);

        /// <summary>Sets the pixels of a part of a level.</summary>
        public void SetData(ReadOnlySpan<UIColor> pixels, Rectangle area, int level = 0)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            Rectangle all = LevelArea(level);

            if ((level < 0) || (level >= LevelCount)) throw new ArgumentOutOfRangeException(nameof(level));
            if (!all.Contains(area)) throw new ArgumentOutOfRangeException(nameof(area));
            if (pixels.Length != area.Width * area.Height) throw new ArgumentException("Not as many pixels as in the area", nameof(pixels));

            lock (waiting)
            {
                if (device.IsCurrent)
                {
                    Prepare();
                    Upload(level, area, pixels);

                    return;
                }

                // What this covers needn't go to the GPU
                if (area == all)
                {
                    waiting.RemoveAll(set => set.Level == level);

                    // (The first may be another one now)
                    waitingRowsDone = 0;
                }

                waiting.Add((level, area, pixels.ToArray()));
            }
        }

        /// <summary>Reads the pixels of a part of the texture. Call on the device's thread: it makes the device current.</summary>
        public void GetData(Span<UIColor> pixels, Rectangle area)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            if (!LevelArea(0).Contains(area)) throw new ArgumentOutOfRangeException(nameof(area));
            if (pixels.Length != area.Width * area.Height) throw new ArgumentException("Not as many pixels as in the area", nameof(pixels));

            if (pixels.IsEmpty) return;

            device.MakeCurrent();

            lock (waiting) Prepare();

            GL gl = device.GL;
            uint framebuffer;

            gl.GenFramebuffers(1, &framebuffer);
            gl.BindFramebuffer(GL.FRAMEBUFFER, framebuffer);
            gl.FramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, name, 0);

            fixed (UIColor* data = pixels)
                gl.ReadPixels(area.X, area.Y, area.Width, area.Height, GL.RGBA, GL.UNSIGNED_BYTE, data);

            gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
            gl.DeleteFramebuffers(1, &framebuffer);

            gl.Check("reading a texture");
        }

        /// <summary>Has the next draw use the texture. The device must be current. Its colors have premultiplied alpha.</summary>
        /// <param name="maxAnisotropy">Up to how many samples are taken along the direction it's seen at an angle in.</param>
        /// <param name="unit">The texture unit: what a shader's sampler is set to (0 unless set).</param>
        /// <param name="pointSampled">Whether each pixel drawn is the nearest one of the texture, rather than a blend of those around it.</param>
        public void Bind(int maxAnisotropy = 1, int unit = 0, bool pointSampled = false)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(unit);

            // First: making the texture binds it too, which mustn't replace another unit's
            device.GL.ActiveTexture(GL.TEXTURE0 + (uint)unit);

            lock (waiting) Prepare();

            device.GL.BindTexture(GL.TEXTURE_2D, name);

            maxAnisotropy = Math.Clamp(maxAnisotropy, 1, device.MaxAnisotropy);

            if (maxAnisotropy != anisotropy)
            {
                device.GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAX_ANISOTROPY, maxAnisotropy);

                anisotropy = maxAnisotropy;
            }

            if (pointSampled != this.pointSampled)
            {
                this.pointSampled = pointSampled;

                SetFilter();
            }
        }

        /// <summary>
        /// Moves pixels set on another thread to the GPU for about this long, so that a large texture needn't hold up the frame
        /// it's first drawn in. Call it each frame, with the device current, until it returns true: they're all there.
        /// </summary>
        public bool UploadSome(double milliseconds)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            lock (waiting) return Prepare(milliseconds);
        }

        // Makes the texture, if it isn't yet, and gives it the pixels that waited for that
        void Prepare() => Prepare(double.PositiveInfinity);

        // As much as there's time for: whether that was all
        bool Prepare(double milliseconds)
        {
            // About 256 KB at a time
            const int PartPixels = 65536;

            if (name == 0) Create();

            if (waiting.Count == 0) return true;

            long start = Stopwatch.GetTimestamp();

            while (waiting.Count > 0)
            {
                var (level, area, pixels) = waiting[0];

                int rows = area.Height - waitingRowsDone;

                if (!double.IsPositiveInfinity(milliseconds)) rows = Math.Min(rows, Math.Max(1, PartPixels / Math.Max(1, area.Width)));

                Upload(level, new Rectangle(area.X, area.Y + waitingRowsDone, area.Width, rows), pixels.AsSpan(waitingRowsDone * area.Width, rows * area.Width));

                waitingRowsDone += rows;

                if (waitingRowsDone >= area.Height)
                {
                    waiting.RemoveAt(0);

                    waitingRowsDone = 0;
                }

                if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= milliseconds) break;
            }

            return waiting.Count == 0;
        }

        void Create()
        {
            GL gl = device.GL;
            uint created;

            gl.GenTextures(1, &created);
            name = created;

            gl.BindTexture(GL.TEXTURE_2D, name);
            SetFilter();
            gl.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, (int)GL.CLAMP_TO_EDGE);
            gl.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, (int)GL.CLAMP_TO_EDGE);

            // OpenGL ES 2 doesn't know the first, and has the second as what the pixels are in
            if (!gl.IsES2) gl.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAX_LEVEL, LevelCount - 1);

            uint format = gl.IsES2 ? GL.RGBA : GL.RGBA8;

            // A new texture's contents are undefined: transparent, except for levels whose pixels are waiting
            UIColor[] transparent = null;

            for (int level = 0; level < UsedLevelCount; level++)
            {
                Rectangle area = LevelArea(level);

                bool pixelsWait = waiting.Exists(set => (set.Level == level) && (set.Area == area));

                // (Levels get smaller, so the first one's do for the others)
                if (!pixelsWait) transparent ??= new UIColor[area.Width * area.Height];

                fixed (UIColor* data = pixelsWait ? null : transparent)
                    gl.TexImage2D(GL.TEXTURE_2D, level, (int)format, area.Width, area.Height, 0, GL.RGBA, GL.UNSIGNED_BYTE, data);
            }

            gl.Check("making a texture of " + Width + " x " + Height);
        }

        // Of the texture bound
        void SetFilter()
        {
            uint smaller = pointSampled ? GL.NEAREST : GL.LINEAR;

            if (UsedLevelCount > 1)
                smaller = pointSampled ? GL.NEAREST_MIPMAP_NEAREST : GL.LINEAR_MIPMAP_LINEAR;

            device.GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)smaller);
            device.GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)(pointSampled ? GL.NEAREST : GL.LINEAR));
        }

        void Upload(int level, Rectangle area, ReadOnlySpan<UIColor> pixels)
        {
            if (pixels.IsEmpty || (level >= UsedLevelCount)) return;

            device.GL.BindTexture(GL.TEXTURE_2D, name);

            fixed (UIColor* data = pixels)
                device.GL.TexSubImage2D(GL.TEXTURE_2D, level, area.X, area.Y, area.Width, area.Height, GL.RGBA, GL.UNSIGNED_BYTE, data);
        }

        /// <summary>Can be called on any thread.</summary>
        public void Dispose()
        {
            if (disposed) return;

            disposed = true;

            if (name != 0) device.DeleteTexture(name);

            name = 0;

            GC.SuppressFinalize(this);
        }
    }
}
