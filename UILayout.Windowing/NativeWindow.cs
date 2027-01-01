namespace UILayout.Windowing;

/// <summary>The kind of native handle a <see cref="NativeWindow"/> has.</summary>
public enum NativeWindowType
{
    /// <summary>Windows: an HWND.</summary>
    Win32 = 1,
    /// <summary>Linux: an X11 Window id.</summary>
    X11 = 2,
    /// <summary>macOS: an NSView (a top-level window's content view, or a child window's own view).</summary>
    Cocoa = 3,
}

/// <summary>Whether a top-level window is minimized or maximized (fullscreen is separate:
/// <see cref="WindowSurface.IsFullscreen"/>).</summary>
public enum WindowState
{
    Normal = 0,
    Minimized = 1,
    Maximized = 2,
}

/// <summary>
/// A native window: a top-level window (<see cref="CreateTopLevel(string, int, int, bool)"/>) or a child window inside another
/// (<see cref="CreateChild"/>), for example one that a graphics library draws into through its handle.
///
/// Sizes and positions are window pixels; <see cref="WindowSurface.Scale"/> is the window's display scale (1 = 96 DPI). Windows
/// belong to the thread that creates them, which runs <see cref="WindowLoop.Run()"/>; their members and events are
/// called on that thread. On macOS that must be the process's main thread.
/// </summary>
public abstract class NativeWindow : WindowSurface
{
    /// <summary>
    /// Creates a top-level window with a client area of the given size, hidden until <see cref="Show"/>. A window
    /// that isn't <paramref name="resizable"/> can't be resized by the user (its size can still be set).
    /// </summary>
    public static NativeWindow CreateTopLevel(string title, int width, int height, bool resizable) =>
        CreateTopLevel(title, width, height, resizable, null);

    /// <summary>
    /// Creates a top-level window as <see cref="CreateTopLevel(string, int, int, bool)"/> does, owned by
    /// <paramref name="owner"/>'s top-level window (none if null): it stays above its owner, minimizes with it, and is
    /// closed with it (raising <see cref="Closed"/>, without asking <see cref="CloseHandler"/>). It usually has no taskbar entry of
    /// its own. On X11 it's transient for the owner.
    /// </summary>
    public static NativeWindow CreateTopLevel(string title, int width, int height, bool resizable, NativeWindow? owner)
    {
        if (OperatingSystem.IsWindows()) return Win32Window.Create(title, width, height, resizable, owner);
        if (OperatingSystem.IsLinux()) return X11Window.Create(title, width, height, resizable, owner);
        if (OperatingSystem.IsMacOS()) return CocoaWindow.Create(title, width, height, resizable, owner);
        throw new PlatformNotSupportedException("UILayout.Windowing supports Windows, Linux (X11) and macOS");
    }

    /// <summary>The platform's kind of window, or null where windows aren't supported.</summary>
    public static NativeWindowType? PlatformWindowType =>
        OperatingSystem.IsWindows() ? NativeWindowType.Win32 : OperatingSystem.IsLinux() ? NativeWindowType.X11
        : OperatingSystem.IsMacOS() ? NativeWindowType.Cocoa : null;

    /// <summary>Creates a visible child window at the given position in this window's client area. A top-level window that
    /// gets the keyboard focus passes it on to the child created last.</summary>
    public abstract NativeWindow CreateChild(int x, int y, int width, int height);

    public abstract IntPtr Handle { get; }

    public abstract NativeWindowType WindowType { get; }

    /// <summary>
    /// Whether the system keeps a window's size on the screen when its <see cref="WindowSurface.Scale"/> changes, so its size in pixels
    /// changes along (macOS; a child window's size and place in its parent too). Otherwise it keeps its size in pixels, and an app that wants its content to keep
    /// its size resizes it (see <see cref="WindowSurface.ScaleChanged"/>).
    /// </summary>
    public virtual bool ResizesWithScale => false;

    /// <summary>Resizes the client area. A fullscreen window takes the size when it leaves fullscreen.</summary>
    public abstract void SetClientSize(int width, int height);

    /// <summary>Whether the user can resize a top-level window (see <see cref="CreateTopLevel(string, int, int, bool)"/>), keeping its client
    /// size. A maximized window that stops being resizable is restored first. Child windows ignore it.</summary>
    public abstract void SetResizable(bool resizable);

    /// <summary>Moves the window: within its parent's client area for a child window, on the screen otherwise.</summary>
    public abstract void SetPosition(int x, int y);

    /// <summary>
    /// Where the client area's top left is on the screen (pixels), to save a window's place and restore it with
    /// <see cref="SetClientPosition"/>. For a top-level window that is fullscreen, where it goes back to; on Windows
    /// also for a minimized or maximized one (on X11 and macOS a maximized window's is where it is now).
    /// </summary>
    public abstract (int X, int Y) ClientPosition { get; }

    /// <summary>
    /// Moves a top-level or detached window so that its client area's top left is at (x, y) on the screen, then onto the
    /// work area of the monitor it's on there (the nearest one if none, see <see cref="WorkArea"/>) if it doesn't fit.
    /// A maximized window is restored first, and on Windows a minimized one. Works before <see cref="Show"/>, to open a
    /// window where it was. Ignored by an attached child window and while fullscreen.
    /// </summary>
    public abstract void SetClientPosition(int x, int y);

    /// <summary>
    /// Whether a top-level window is minimized or maximized; <see cref="WindowState.Normal"/> for a child window. While
    /// fullscreen, the state it goes back to. Before <see cref="Show"/>, the state it will show in.
    /// </summary>
    public abstract WindowState State { get; }

    /// <summary>
    /// Minimizes, maximizes or restores a top-level window. On a hidden window (before <see cref="Show"/>, or after
    /// <see cref="Hide"/>), the state it shows in. Ignored by child windows and while fullscreen.
    /// </summary>
    public abstract void SetState(WindowState state);

    /// <summary>
    /// The smallest client area (pixels) the user can resize a resizable top-level window to: 0 for no minimum. A window
    /// smaller than that is made larger. Ignored by child windows (a detached one has its own, see <see cref="Detach"/>).
    /// </summary>
    public abstract void SetMinClientSize(int width, int height);

    /// <summary>
    /// Brings the window's top-level window to the front, restoring it if it's minimized, and gives this window the
    /// keyboard focus. The system can refuse while another application is in front (Windows then flashes the window's
    /// taskbar button).
    /// </summary>
    public abstract void Activate();

    public abstract void SetTitle(string title);

    public abstract void Show();

    public abstract void Hide();

    /// <summary>Gives the window keyboard focus.</summary>
    public abstract void Focus();

    /// <summary>Shows or hides the mouse cursor while it is over the window. Returns false if not supported.</summary>
    public abstract bool SetCursorVisible(bool visible);

    /// <summary>
    /// For a top-level window whose content draws all of its client area, with OpenGL for example: the system no longer fills
    /// the window with its black background first, which shows as a flicker while it's resized. A child window has no
    /// background, and <see cref="WindowSurface.PresentPixels"/> does this by itself.
    /// </summary>
    public virtual void RemoveBackground()
    {
    }

    /// <summary>
    /// Moves a child window out of its parent into a window of its own, with a title bar, owned by the parent's
    /// top-level window: it stays above its owner, minimizes with it, and gives the owner the focus back when it's
    /// attached again. Its client area keeps its size, with its top left (x, y) pixels from the owner's client area's,
    /// and the window is moved onto the monitor's work area if it doesn't fit there. The user can resize it, down to <paramref name="minWidth"/> x <paramref name="minHeight"/>
    /// (client pixels). It's the same window (an OpenGL context on it keeps working). The title bar's close button
    /// asks <see cref="CloseHandler"/>: without one, or if it returns true, the window goes back where it was
    /// (<see cref="Attach"/>). Returns whether it's detached now (false if not supported).
    /// </summary>
    public abstract bool Detach(string title, int x, int y, int minWidth, int minHeight);

    /// <summary>
    /// The usable area of the monitor the window is mostly on (the nearest one if it's on none), in screen pixels:
    /// without the taskbar, docks and panels. On Windows the monitor's own work area; on X11 the monitor (XRandR)
    /// within the window manager's work area (_NET_WORKAREA, which covers all monitors, so a panel between two
    /// monitors can be missed), or the whole screen without them.
    /// </summary>
    public abstract (int X, int Y, int Width, int Height) WorkArea { get; }

    /// <summary>How far the window's frame as drawn (borders and title bar, not invisible resize borders) reaches beyond
    /// its client area on each side, in pixels: 0 for a child window.</summary>
    public abstract (int Left, int Top, int Right, int Bottom) FrameInsets { get; }

    /// <summary>Where a detached window is, as for <see cref="Detach"/>, if the user moved it; otherwise false.</summary>
    public abstract bool TryGetDetachedPosition(out int x, out int y);

    /// <summary>Puts a detached window back into its parent at (x, y) in the parent's client area, at its size.</summary>
    public abstract void Attach(int x, int y);

    public abstract bool IsDetached { get; }

    /// <summary>
    /// Call after another library took over the window's messages (for example SDL, when it wraps the window for
    /// OpenGL), so that this window still controls its cursor and close requests.
    /// </summary>
    public abstract void KeepControl();

    /// <summary>A top-level window was minimized, maximized or restored (by the user or <see cref="SetState"/>).</summary>
    public event Action<WindowState>? StateChanged;

    /// <summary>Asked when the user wants to close the window: return false to keep it open. Only one, as it answers. Without it the
    /// window closes.</summary>
    public Func<bool>? CloseHandler { get; set; }

    /// <summary>The window was closed (destroyed).</summary>
    public event Action? Closed;

    protected void RaiseStateChanged(WindowState state) => StateChanged?.Invoke(state);

    protected bool AskToClose() => CloseHandler?.Invoke() ?? true;

    protected void RaiseClosed() => Closed?.Invoke();

    public override GLContext CreateGLContext() => GLContext.Create(this);

    WindowTimer? frameTimer;

    /// <summary>Frames come from the <see cref="WindowLoop"/>, about 60 times a second.</summary>
    public override void StartFrames() => frameTimer ??= WindowLoop.StartTimer(TimeSpan.FromSeconds(1 / 60.0), RaiseFrame);

    public override void StopFrames()
    {
        frameTimer?.Dispose();
        frameTimer = null;
    }
}
