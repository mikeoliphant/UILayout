using System;
using System.Collections.Concurrent;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// The GPU, drawing into one window (OpenGL, through UILayout.Windowing's <see cref="GLContext"/>). What draws with it, a
    /// <see cref="QuadBatch"/> for example, needs it current on the thread.
    /// </summary>
    public unsafe class GpuDevice : IDisposable
    {
        readonly GLContext context;

        // Textures no longer used, from any thread (the garbage collector's too): deleted on the device's
        readonly ConcurrentQueue<uint> deletedTextures = new ConcurrentQueue<uint>();

        /// <summary>Makes a device for a native window (an HWND, X11 Window or NSView), current on the calling thread.</summary>
        public GpuDevice(IntPtr nativeWindow)
            : this(GLContext.Create(WindowType, nativeWindow))
        {
        }

        /// <summary>Makes a device for a context, current on the calling thread. The context is the device's from now on: it's
        /// disposed with it.</summary>
        public GpuDevice(GLContext context)
        {
            this.context = context;

            try
            {
                context.MakeCurrent();

                GL = new GL(context);
                MaxAnisotropy = GL.GetMaxAnisotropy();
                HasMipmapsOfAnySize = !GL.IsES2 || GL.HasExtension("GL_OES_texture_npot");
            }
            catch
            {
                context.Dispose();

                throw;
            }
        }

        static NativeWindowType WindowType => OperatingSystem.IsWindows() ? NativeWindowType.Win32 :
            OperatingSystem.IsMacOS() ? NativeWindowType.Cocoa : NativeWindowType.X11;

        /// <summary>
        /// The context's OpenGL functions, for drawing of your own: call them with the device current. Between a layout's own
        /// drawing, call <see cref="GraphicsContext2D.Flush"/> first: quads are otherwise only drawn later, over yours.
        /// <see cref="QuadBatch"/> sets what it needs whenever it draws: the program, vertex array, texture and blend function, blending
        /// on, depth test and culling off. Put back anything else you change (viewport, scissor, stencil, framebuffer, color
        /// mask, blend equation).
        /// </summary>
        public GL GL { get; }

        /// <summary>The OpenGL context. The device disposes it.</summary>
        public GLContext Context => context;

        /// <summary>The most <see cref="QuadBatch.MaxAnisotropy"/> can do here (1: nothing).</summary>
        public int MaxAnisotropy { get; }

        /// <summary>Whether textures can have mipmaps if their sizes aren't powers of two. Not always in OpenGL ES 2.</summary>
        internal bool HasMipmapsOfAnySize { get; }

        /// <summary>What draws: OpenGL's version and the GPU's name.</summary>
        public string Description => GL.GetString(GL.VERSION) + ", " + GL.GetString(GL.RENDERER);

        /// <summary>The size of the window's drawing area, in pixels.</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }

        public bool IsCurrent => context.IsCurrent;

        public void MakeCurrent() => context.MakeCurrent();

        /// <summary>Leaves the thread, so another one can make the device current.</summary>
        public void Release() => context.Release();

        /// <summary>Whether <see cref="Present"/> waits for the display.</summary>
        public void SetVsync(bool vsync) => context.SetSwapInterval(vsync ? 1 : 0);

        /// <summary>Makes the device current, to draw a frame of the window's size.</summary>
        public void BeginFrame(int width, int height)
        {
            MakeCurrent();

            while (deletedTextures.TryDequeue(out uint name))
                GL.DeleteTextures(1, &name);

            Width = width;
            Height = height;
        }

        /// <summary>Fills the window, and has what follows drawn into all of it.</summary>
        public void Clear(UIColor color)
        {
            GL.Disable(GL.SCISSOR_TEST);
            GL.Viewport(0, 0, Width, Height);
            GL.ClearColor(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
            GL.Clear(GL.COLOR_BUFFER_BIT);
        }

        /// <summary>Shows the frame.</summary>
        public void Present() => context.SwapBuffers();

        internal void DeleteTexture(uint name) => deletedTextures.Enqueue(name);

        /// <summary>Call on the device's thread. Everything made with it goes too.</summary>
        public void Dispose() => context.Dispose();
    }
}
