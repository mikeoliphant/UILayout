using System.Runtime.InteropServices;
using static UILayout.Windowing.CocoaApi;

namespace UILayout.Windowing;

/// <summary>
/// OpenGL on macOS (NSOpenGLContext: deprecated by Apple, at most OpenGL 4.1). The context has to be told when its view
/// changed size, was shown, or moved to another window or display, on the main thread; it looks for that itself
/// (<see cref="MakeCurrent"/>).
/// </summary>
internal unsafe class CocoaGLContext : GLContext
{
    const string OpenGL = "/System/Library/Frameworks/OpenGL.framework/OpenGL";

    // NSOpenGLPixelFormatAttribute, NSOpenGLContextParameter
    const uint DoubleBuffer = 5, ColorSize = 8, AlphaSize = 11, Profile = 99, ProfileVersion3_2Core = 0x3200;
    const nint ParameterSwapInterval = 222;

    static readonly nint library = NativeLibrary.Load(OpenGL);

    readonly nint view;
    nint context;

    // How the view was when the context was last fitted to it
    (nint Window, double Width, double Height, double Scale) fitted;

    public CocoaGLContext(nint view)
    {
        this.view = view;

        using var pool = new AutoreleasePool();

        // The 3.2 core profile gives the newest version the system has. No request for a GPU: a virtual machine has none.
        uint* attributes = stackalloc uint[] { DoubleBuffer, ColorSize, 24, AlphaSize, 8, Profile, ProfileVersion3_2Core, 0 };

        nint format = Send(Alloc("NSOpenGLPixelFormat"), "initWithAttributes:", (nint)attributes);

        if (format == 0) throw new InvalidOperationException("OpenGL: no pixel format for the view");

        context = Send(Alloc("NSOpenGLContext"), "initWithFormat:shareContext:", format, 0);

        Send(format, "release");

        if (context == 0) throw new InvalidOperationException("OpenGL: no context for the view");

        // The display's own pixels on a Retina display, not half of them scaled up
        SendVoid(view, "setWantsBestResolutionOpenGLSurface:", true);

        Send(context, "setView:", view);
    }

    public override bool IsCurrent => (context != 0) && (Send(Class("NSOpenGLContext"), "currentContext") == context);

    public override void MakeCurrent()
    {
        ObjectDisposedException.ThrowIf(context == 0, this);

        using var pool = new AutoreleasePool();

        Fit();

        if (!IsCurrent) Send(context, "makeCurrentContext");
    }

    void Fit()
    {
        // Only the main thread may ask, or update
        if (!SendBool(Class("NSThread"), "isMainThread")) return;

        nint window = Send(view, "window");

        // A hidden view has nothing to draw on; shown again, the context needs its update
        bool showing = (window != 0) && SendBool(window, "isVisible") && !SendBool(view, "isHiddenOrHasHiddenAncestor");
        CGRect bounds = SendRect(view, "bounds");

        var now = (showing ? window : 0, bounds.Width, bounds.Height, (window != 0) ? SendDouble(window, "backingScaleFactor") : 0);

        if (now == fitted) return;

        fitted = now;

        Send(context, "update");
    }

    public override void Release()
    {
        if (IsCurrent) Send(Class("NSOpenGLContext"), "clearCurrentContext");
    }

    public override void SwapBuffers()
    {
        using var pool = new AutoreleasePool();

        Send(context, "flushBuffer");
    }

    public override bool SetSwapInterval(int interval)
    {
        Send(context, "setValues:forParameter:", (nint)(&interval), ParameterSwapInterval);

        return true;
    }

    public override nint GetProcAddress(string name) => NativeLibrary.TryGetExport(library, name, out nint address) ? address : 0;

    public override void Dispose()
    {
        if (context == 0) return;

        using var pool = new AutoreleasePool();

        Release();

        Send(context, "clearDrawable");
        Send(context, "release");

        context = 0;
    }
}
