using System.Runtime.InteropServices;
using static UILayout.Windowing.X11Api;

namespace UILayout.Windowing;

/// <summary>
/// OpenGL on Linux (GLX). Each context has an X connection of its own: it can be used on another thread than the window's
/// events, and works for a window of any connection. The window's visual was chosen by whoever made it, so the context
/// takes a configuration that has that visual.
/// </summary>
internal unsafe class GlxContext : GLContext
{
    const string GL = "libGL.so.1", X11 = "libX11.so.6";

    const int GLX_DOUBLEBUFFER = 5, GLX_DEPTH_SIZE = 12, GLX_STENCIL_SIZE = 13, GLX_VISUAL_ID = 0x800B, GLX_DRAWABLE_TYPE = 0x8010,
        GLX_RENDER_TYPE = 0x8011, GLX_SAMPLES = 100001;
    const int GLX_WINDOW_BIT = 1, GLX_RGBA_BIT = 1;
    const int GLX_CONTEXT_MAJOR_VERSION = 0x2091, GLX_CONTEXT_MINOR_VERSION = 0x2092, GLX_CONTEXT_PROFILE_MASK = 0x9126,
        GLX_CONTEXT_CORE_PROFILE_BIT = 1;

    [DllImport(X11)] static extern int XCloseDisplay(nint display);
    [DllImport(X11)] static extern nuint XVisualIDFromVisual(nint visual);
    [DllImport(GL)] static extern nint* glXGetFBConfigs(nint display, int screen, int* count);
    [DllImport(GL)] static extern int glXGetFBConfigAttrib(nint display, nint config, int attribute, int* value);
    [DllImport(GL)] static extern nint glXGetProcAddressARB([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(GL)] static extern byte* glXQueryExtensionsString(nint display, int screen);
    [DllImport(GL)] static extern int glXMakeCurrent(nint display, nuint drawable, nint context);
    [DllImport(GL)] static extern nint glXGetCurrentContext();
    [DllImport(GL)] static extern void glXSwapBuffers(nint display, nuint drawable);
    [DllImport(GL)] static extern void glXDestroyContext(nint display, nint context);

    readonly nuint window;
    readonly string[] extensions = [];
    nint display, context;

    public GlxContext(nuint window)
    {
        this.window = window;

        XInitThreads();

        display = XOpenDisplay(null);

        if (display == 0) throw new InvalidOperationException("Could not open the X display (is DISPLAY set?)");

        try
        {
            extensions = (Marshal.PtrToStringUTF8((nint)glXQueryExtensionsString(display, XDefaultScreen(display))) ?? "").Split(' ');

            context = CreateContext(FindConfig());
        }
        catch
        {
            Dispose();

            throw;
        }
    }

    // The configuration with the window's visual: double buffered, and without multisampling, depth and stencil if it can be
    nint FindConfig()
    {
        XWindowAttributes attributes;
        int found;

        using (var errors = new ErrorTrap(display))
            found = XGetWindowAttributes(display, window, &attributes);

        if (found == 0) throw new InvalidOperationException("OpenGL: the X window was not found");

        int visual = (int)XVisualIDFromVisual(attributes.Visual);
        int count = 0;
        nint* configs = glXGetFBConfigs(display, XDefaultScreen(display), &count);
        nint best = 0;
        int bestCost = int.MaxValue;

        for (int i = 0; i < count; i++)
        {
            nint config = configs[i];

            if ((Attribute(config, GLX_VISUAL_ID) != visual) || (Attribute(config, GLX_DOUBLEBUFFER) == 0)) continue;

            if (((Attribute(config, GLX_DRAWABLE_TYPE) & GLX_WINDOW_BIT) == 0) || ((Attribute(config, GLX_RENDER_TYPE) & GLX_RGBA_BIT) == 0)) continue;

            int cost = (Attribute(config, GLX_SAMPLES) * 1000) + Attribute(config, GLX_DEPTH_SIZE) + Attribute(config, GLX_STENCIL_SIZE);

            if (cost >= bestCost) continue;

            best = config;
            bestCost = cost;
        }

        if (configs != null) XFree(configs);

        if (best == 0) throw new InvalidOperationException($"OpenGL can't draw into a window with this visual (0x{visual:x}, {count} configurations)");

        return best;
    }

    int Attribute(nint config, int attribute)
    {
        int value = 0;

        glXGetFBConfigAttrib(display, config, attribute, &value);

        return value;
    }

    nint CreateContext(nint config)
    {
        var create = (delegate* unmanaged<nint, nint, nint, int, int*, nint>)Extension("GLX_ARB_create_context_profile", "glXCreateContextAttribsARB");
        nint created = 0;
        int error = 0;

        if (create != null)
        {
            int* attributes = stackalloc int[]
            {
                GLX_CONTEXT_MAJOR_VERSION, MajorVersion,
                GLX_CONTEXT_MINOR_VERSION, MinorVersion,
                GLX_CONTEXT_PROFILE_MASK, GLX_CONTEXT_CORE_PROFILE_BIT,
                0
            };

            // A version it doesn't have is an X error
            using var errors = new ErrorTrap(display);

            created = create(display, config, 0, 1, attributes);
            error = errors.Error;
        }

        if (created == 0)
            throw new InvalidOperationException($"OpenGL {MajorVersion}.{MinorVersion} is needed, and this system doesn't have it (X error {error})");

        return created;
    }

    nint Extension(string extension, string function) =>
        Array.IndexOf(extensions, extension) >= 0 ? glXGetProcAddressARB(function) : 0;

    public override bool IsCurrent => (context != 0) && (glXGetCurrentContext() == context);

    public override void MakeCurrent()
    {
        if (IsCurrent) return;

        ObjectDisposedException.ThrowIf(context == 0, this);

        if (glXMakeCurrent(display, window, context) == 0)
            throw new InvalidOperationException("OpenGL: the context can't be made current");
    }

    public override void Release()
    {
        if (IsCurrent) glXMakeCurrent(display, 0, 0);
    }

    public override void SwapBuffers() => glXSwapBuffers(display, window);

    public override bool SetSwapInterval(int interval)
    {
        var set = (delegate* unmanaged<nint, nuint, int, void>)Extension("GLX_EXT_swap_control", "glXSwapIntervalEXT");

        if (set != null)
        {
            set(display, window, interval);

            return true;
        }

        var setMesa = (delegate* unmanaged<uint, int>)Extension("GLX_MESA_swap_control", "glXSwapIntervalMESA");

        return (setMesa != null) && (setMesa((uint)interval) == 0);
    }

    public override nint GetProcAddress(string name) => glXGetProcAddressARB(name);

    public override void Dispose()
    {
        if (display == 0) return;

        if (context != 0)
        {
            // An error if the window is gone already
            using var errors = new ErrorTrap(display);

            Release();

            glXDestroyContext(display, context);

            context = 0;
        }

        XCloseDisplay(display);

        display = 0;
    }

    /// <summary>
    /// Keeps the X errors of one connection's requests from the process's error handler (Xlib's own ends the process). The
    /// handler is the process's: errors of other connections go on to the one that was set.
    /// </summary>
    readonly ref struct ErrorTrap
    {
        static readonly object gate = new();
        static nint trapped;
        static int error;
        static delegate* unmanaged<nint, nint, int> previous;

        readonly nint display;

        public ErrorTrap(nint display)
        {
            this.display = display;

            Monitor.Enter(gate);

            XSync(display, 0);

            trapped = display;
            error = 0;
            previous = (delegate* unmanaged<nint, nint, int>)XSetErrorHandler(&OnError);
        }

        /// <summary>The last error's code, or 0.</summary>
        public int Error
        {
            get
            {
                XSync(display, 0);

                return error;
            }
        }

        public void Dispose()
        {
            XSync(display, 0);
            XSetErrorHandler(previous);

            trapped = 0;

            Monitor.Exit(gate);
        }

        [UnmanagedCallersOnly]
        static int OnError(nint display, nint errorEvent)
        {
            if (display != trapped) return (previous != null) ? previous(display, errorEvent) : 0;

            error = ((byte*)errorEvent)[32]; // XErrorEvent.error_code

            return 0;
        }
    }
}
