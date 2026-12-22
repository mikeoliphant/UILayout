using System.Runtime.InteropServices;

namespace UILayout.Windowing;

/// <summary>
/// OpenGL on Windows. A window's pixel format can be set only once, so a window that has one (from an earlier context, or
/// from its owner) keeps it.
/// </summary>
internal unsafe class WglContext : GLContext
{
    const string OpenGL32 = "opengl32.dll", Gdi32 = "gdi32.dll", User32 = "user32.dll";

    const uint PFD_DOUBLEBUFFER = 0x1, PFD_DRAW_TO_WINDOW = 0x4, PFD_SUPPORT_OPENGL = 0x20;

    const int WGL_CONTEXT_MAJOR_VERSION = 0x2091, WGL_CONTEXT_MINOR_VERSION = 0x2092, WGL_CONTEXT_PROFILE_MASK = 0x9126,
        WGL_CONTEXT_CORE_PROFILE_BIT = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct PIXELFORMATDESCRIPTOR
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift;
        public byte AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits;
        public byte DepthBits, StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [DllImport(User32)] static extern nint GetDC(nint hwnd);
    [DllImport(User32)] static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport(Gdi32)] static extern int GetPixelFormat(nint dc);
    [DllImport(Gdi32, SetLastError = true)] static extern int ChoosePixelFormat(nint dc, PIXELFORMATDESCRIPTOR* format);
    [DllImport(Gdi32, SetLastError = true)] static extern int SetPixelFormat(nint dc, int index, PIXELFORMATDESCRIPTOR* format);
    [DllImport(Gdi32, EntryPoint = "SwapBuffers", SetLastError = true)] static extern int GdiSwapBuffers(nint dc);
    [DllImport(OpenGL32, SetLastError = true)] static extern nint wglCreateContext(nint dc);
    [DllImport(OpenGL32)] static extern int wglDeleteContext(nint context);
    [DllImport(OpenGL32, SetLastError = true)] static extern int wglMakeCurrent(nint dc, nint context);
    [DllImport(OpenGL32)] static extern nint wglGetCurrentContext();
    [DllImport(OpenGL32)] static extern nint wglGetCurrentDC();
    [DllImport(OpenGL32)] static extern nint wglGetProcAddress([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(OpenGL32)] static extern byte* glGetString(uint name);

    static readonly nint library;

    readonly nint window;
    nint dc, context;

    // The system's OpenGL, or one next to the program (Mesa's software OpenGL, for a machine without a GPU). In a static
    // constructor, so before the first call to GDI: choosing a pixel format loads the system's otherwise, and a window with
    // one library's format gets no context from the other.
    static WglContext()
    {
        library = NativeLibrary.Load(OpenGL32, typeof(WglContext).Assembly,
            DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32);
    }

    public WglContext(nint window)
    {
        this.window = window;

        dc = GetDC(window);

        if (dc == 0) throw new InvalidOperationException("OpenGL: the window has no device context");

        try
        {
            SetFormat();

            context = CreateContext();
        }
        catch
        {
            Dispose();

            throw;
        }
    }

    void SetFormat()
    {
        if (GetPixelFormat(dc) != 0) return;

        PIXELFORMATDESCRIPTOR format = new()
        {
            Size = (ushort)sizeof(PIXELFORMATDESCRIPTOR),
            Version = 1,
            Flags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER,
            ColorBits = 32,
            AlphaBits = 8,
        };

        int index = ChoosePixelFormat(dc, &format);

        if ((index == 0) || (SetPixelFormat(dc, index, &format) == 0))
            throw new InvalidOperationException($"OpenGL: no pixel format for the window ({Marshal.GetLastPInvokeError()})");
    }

    // A versioned context can only be asked for with another one current: an old-style one, for the time being
    nint CreateContext()
    {
        nint previousDc = wglGetCurrentDC(), previous = wglGetCurrentContext();
        nint temporary = wglCreateContext(dc);

        if (temporary == 0) throw new InvalidOperationException($"OpenGL: no context for the window ({Marshal.GetLastPInvokeError()})");

        try
        {
            if (wglMakeCurrent(dc, temporary) == 0)
                throw new InvalidOperationException($"OpenGL: the context can't be used ({Marshal.GetLastPInvokeError()})");

            var create = (delegate* unmanaged<nint, nint, int*, nint>)GetProcAddress("wglCreateContextAttribsARB");

            int* attributes = stackalloc int[]
            {
                WGL_CONTEXT_MAJOR_VERSION, MajorVersion,
                WGL_CONTEXT_MINOR_VERSION, MinorVersion,
                WGL_CONTEXT_PROFILE_MASK, WGL_CONTEXT_CORE_PROFILE_BIT,
                0
            };

            nint created = (create != null) ? create(dc, 0, attributes) : 0;

            if (created == 0)
                throw new InvalidOperationException($"OpenGL {MajorVersion}.{MinorVersion} is needed. This system has " +
                    $"{Marshal.PtrToStringUTF8((nint)glGetString(0x1F02))} ({Marshal.PtrToStringUTF8((nint)glGetString(0x1F01))})");

            return created;
        }
        finally
        {
            wglMakeCurrent(previousDc, previous);
            wglDeleteContext(temporary);
        }
    }

    public override bool IsCurrent => (context != 0) && (wglGetCurrentContext() == context);

    public override void MakeCurrent()
    {
        if (IsCurrent) return;

        ObjectDisposedException.ThrowIf(context == 0, this);

        if (wglMakeCurrent(dc, context) == 0)
            throw new InvalidOperationException($"OpenGL: the context can't be made current ({Marshal.GetLastPInvokeError()})");
    }

    public override void Release()
    {
        if (IsCurrent) wglMakeCurrent(0, 0);
    }

    public override void SwapBuffers() => GdiSwapBuffers(dc);

    public override bool SetSwapInterval(int interval)
    {
        var set = (delegate* unmanaged<int, int>)GetProcAddress("wglSwapIntervalEXT");

        return (set != null) && (set(interval) != 0);
    }

    public override nint GetProcAddress(string name)
    {
        nint address = wglGetProcAddress(name);

        // Some drivers return these for a failure
        if (address is not (0 or 1 or 2 or 3 or -1)) return address;

        // OpenGL 1.1's functions are the library's own
        return NativeLibrary.TryGetExport(library, name, out address) ? address : 0;
    }

    public override void Dispose()
    {
        if (context != 0)
        {
            Release();

            wglDeleteContext(context);

            context = 0;
        }

        if (dc != 0)
        {
            ReleaseDC(window, dc);

            dc = 0;
        }
    }
}
