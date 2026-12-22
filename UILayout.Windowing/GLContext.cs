namespace UILayout.Windowing;

/// <summary>
/// An OpenGL context (3.3 core, or a later version compatible with it) that draws into a native window: a
/// <see cref="NativeWindow"/>, or a window someone else owns (a plugin editor's, in a DAW). It uses the operating system's own
/// OpenGL (WGL, GLX, NSOpenGLContext), and leaves everything else about the window to its owner.
///
/// A context is current on one thread at a time, and a thread has one current context. Creating one doesn't change what's
/// current. Dispose it before its window is destroyed. On macOS, use it on the main thread only.
/// </summary>
public abstract class GLContext : IDisposable
{
    protected const int MajorVersion = 3, MinorVersion = 3;

    /// <summary>Creates a context for a window, not yet current.</summary>
    public static GLContext Create(NativeWindow window) => Create(window.WindowType, window.Handle);

    /// <summary>Creates a context for a native window (an HWND, X11 Window or NSView), not yet current.</summary>
    /// <exception cref="InvalidOperationException">The system has no OpenGL 3.3 for this window.</exception>
    public static GLContext Create(NativeWindowType type, nint window)
    {
        if ((type == NativeWindowType.Win32) && OperatingSystem.IsWindows()) return new WglContext(window);
        if ((type == NativeWindowType.X11) && OperatingSystem.IsLinux()) return new GlxContext((nuint)window);
        if ((type == NativeWindowType.Cocoa) && OperatingSystem.IsMacOS()) return new CocoaGLContext(window);

        throw new PlatformNotSupportedException($"No OpenGL context for a {type} window on this system");
    }

    /// <summary>
    /// Whether this context is the calling thread's current one. It asks the system: other users of OpenGL on the thread
    /// (a DAW, another plugin) change the current context without telling.
    /// </summary>
    public abstract bool IsCurrent { get; }

    /// <summary>
    /// Makes this the calling thread's current context. Call it before each frame, also when it was current before: on macOS
    /// this is also what fits the context to a view that was resized, shown or moved to another window.
    /// </summary>
    public abstract void MakeCurrent();

    /// <summary>Leaves the calling thread without a current context, if this one is current, so another thread can take
    /// it.</summary>
    public abstract void Release();

    /// <summary>Shows what was drawn. The context must be current.</summary>
    public abstract void SwapBuffers();

    /// <summary>
    /// How many vertical retraces <see cref="SwapBuffers"/> waits for: 0 for none, 1 for vsync. The context must be current.
    /// Returns false if the system doesn't let it be set.
    /// </summary>
    public abstract bool SetSwapInterval(int interval);

    /// <summary>
    /// The address of an OpenGL function, or 0. The context must be current: on Windows the addresses can differ between
    /// contexts. An address doesn't mean the function is supported (on Linux, any name can have one).
    /// </summary>
    public abstract nint GetProcAddress(string name);

    public abstract void Dispose();
}
