using System.Text;
using static UILayout.Windowing.X11Api;

namespace UILayout.Windowing;

/// <summary>
/// Linux (X11) implementation. Input is translated as AudioPlugSharp's native plugin editor window does it
/// (AudioPlugSharpBridge/Native/Core/EditorWindowX11.cpp in that repository), so a plugin editor gets the same events
/// in a DAW and in AudioPlugSharp's standalone host; keep the two in step:
/// - One X connection for all of this process's windows, read on the loop's thread. A graphics library that wraps a
///   window (SDL, for OpenGL) uses a connection of its own, and must not select button events on it: X allows only
///   one client to do that.
/// - A button press makes X grab the pointer for the window until release (an implicit grab), so drags that leave
///   the window keep reporting.
/// - A click takes keyboard focus. Keys are translated to Windows virtual-key codes; text comes from the keysym
///   (Latin-1 and Unicode keysyms; no input method yet).
/// - The cursor is hidden with a blank cursor. A child window goes fullscreen as an override-redirect window on the
///   root covering the monitor it's mostly on (no window manager round trips), and back into its parent. Monitors come
///   from XRandR (libXrandr, loaded if it's there); without it, the whole screen, which spans every monitor. A top-level
///   window asks the window manager.
/// - Detaching moves a child window to the root as a window of its own, transient for its former top-level window,
///   with its client area where it's asked to be (StaticGravity); it's withdrawn (ICCCM) before it goes back. A
///   top-level window placed with SetClientPosition gets the same hints. An owned top-level window is transient for its
///   owner, and destroyed with it (as on Windows).
/// - The display scale is the desktop's: X11 has no standard one, so it's the toolkits' convention, Xft.dpi in the
///   X resources (RESOURCE_MANAGER on the root window; KDE and GNOME set it, 96 x the scale) divided by 96, else
///   GDK_SCALE, else 1. One scale for every window and monitor; when the resources change (the user changes the
///   desktop's scale), every window raises ScaleChanged.
/// - A window of its own (top-level, or detached) gets the application's icon, as on Windows (_NET_WM_ICON, from
///   <see cref="ApplicationIcon"/>).
/// </summary>
internal unsafe class X11Window : NativeWindow
{
    const long ChildEvents = ExposureMask | StructureNotifyMask | PointerMotionMask | ButtonPressMask | ButtonReleaseMask |
                             KeyPressMask | KeyReleaseMask | EnterWindowMask | LeaveWindowMask | FocusChangeMask;
    const long TopLevelEvents = ChildEvents | PropertyChangeMask; // its state (_NET_WM_STATE, WM_STATE)

    // ---- the connection ------------------------------------------------------------------------------------------

    static nint display;
    static int screen;
    static nuint root;
    static nuint wmProtocols, wmDeleteWindow, netWmName, utf8String, netWmState, netWmStateFullscreen;
    static nuint netWmStateMaximizedVert, netWmStateMaximizedHorz, netFrameExtents, netWorkarea, netWmIcon;
    static nuint resourceManager, wmState, wmChangeState, netActiveWindow, netWmStateHidden;
    static double desktopScale = 1;
    const nuint XA_WM_TRANSIENT_FOR = 68;
    static readonly Dictionary<nuint, X11Window> windows = new();
    static int wakeRead = -1, wakeWrite = -1;

    static nint Display
    {
        get
        {
            if (display == 0) Open();
            return display;
        }
    }

    static void Open()
    {
        // Before any other Xlib call in the process: editors draw with Xlib (SDL's own connection) on other threads.
        XInitThreads();
        display = XOpenDisplay(null);
        if (display == 0) throw new InvalidOperationException("Could not open the X display (is DISPLAY set?)");
        // Xlib's default error handler ends the process.
        XSetErrorHandler(&OnXError);
        screen = XDefaultScreen(display);
        root = XDefaultRootWindow(display);
        wmProtocols = Atom("WM_PROTOCOLS");
        wmDeleteWindow = Atom("WM_DELETE_WINDOW");
        netWmName = Atom("_NET_WM_NAME");
        utf8String = Atom("UTF8_STRING");
        netWmState = Atom("_NET_WM_STATE");
        netWmStateFullscreen = Atom("_NET_WM_STATE_FULLSCREEN");
        netWmStateMaximizedVert = Atom("_NET_WM_STATE_MAXIMIZED_VERT");
        netWmStateMaximizedHorz = Atom("_NET_WM_STATE_MAXIMIZED_HORZ");
        netFrameExtents = Atom("_NET_FRAME_EXTENTS");
        netWorkarea = Atom("_NET_WORKAREA");
        netWmIcon = Atom("_NET_WM_ICON");
        resourceManager = Atom("RESOURCE_MANAGER");
        wmState = Atom("WM_STATE");
        wmChangeState = Atom("WM_CHANGE_STATE");
        netActiveWindow = Atom("_NET_ACTIVE_WINDOW");
        netWmStateHidden = Atom("_NET_WM_STATE_HIDDEN");

        // The desktop's scale, and its changes (the root's RESOURCE_MANAGER property)
        desktopScale = ReadDesktopScale();

        XSelectInput(display, root, PropertyChangeMask);
    }

    // Xft.dpi from the X resources (as the window manager has them now, not as they were when the connection opened)
    // divided by 96; else GDK_SCALE (a whole number); else 1
    static double ReadDesktopScale()
    {
        double dpi = ReadXftDpi();

        if (dpi > 0)
            return dpi / 96.0;

        if (int.TryParse(Environment.GetEnvironmentVariable("GDK_SCALE"), out int gdkScale) && (gdkScale > 0))
            return gdkScale;

        return 1;
    }

    // The "Xft.dpi:" line of the resources (RESOURCE_MANAGER on the root, a string of "name: value" lines), or 0
    static double ReadXftDpi()
    {
        nuint type, count, after;
        int format;
        byte* data = null;

        // AnyPropertyType (0); up to 1 MB (the length is in 32-bit units)
        if ((XGetWindowProperty(display, root, resourceManager, 0, 1 << 18, 0, 0, &type, &format, &count, &after, &data) != 0) ||
            (data == null))
            return 0;

        string resources = (format == 8) ? Encoding.UTF8.GetString(data, (int)count) : "";

        XFree(data);

        foreach (string line in resources.Split('\n'))
        {
            if (!line.StartsWith("Xft.dpi:", StringComparison.Ordinal))
                continue;

            if (double.TryParse(line.Substring("Xft.dpi:".Length).Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double dpi) && (dpi > 0))
                return dpi;
        }

        return 0;
    }

    // The resources changed: if the desktop's scale did, every window follows it
    static void DesktopResourcesChanged()
    {
        double scale = ReadDesktopScale();

        if (scale == desktopScale)
            return;

        desktopScale = scale;

        foreach (X11Window w in windows.Values.ToArray())
            w.RaiseScaleChanged(scale);
    }

    // The application's icon as _NET_WM_ICON's data (each image: width, height, then its pixels as 0xAARRGGBB), or
    // empty without one. In C longs, as Xlib takes format-32 properties (64 bits on 64-bit Linux): nint.
    static nint[]? iconData;

    static nint[] IconData
    {
        get
        {
            if (iconData == null)
            {
                var images = ApplicationIcon.Images;
                int length = 0;

                foreach (var image in images)
                    length += 2 + image.Argb.Length;

                iconData = new nint[length];

                int pos = 0;

                foreach (var image in images)
                {
                    iconData[pos++] = image.Width;
                    iconData[pos++] = image.Height;

                    foreach (uint pixel in image.Argb)
                        iconData[pos++] = (nint)pixel;
                }
            }

            return iconData;
        }
    }

    // The application's icon (its ApplicationIcon, as Windows shows it) on a window of its own: the window manager
    // shows it in the title bar and the task switcher. Nothing without one.
    void SetIcon()
    {
        nint[] data = IconData;

        if (data.Length == 0)
            return;

        fixed (nint* p = data)
            XChangeProperty(display, window, netWmIcon, XA_CARDINAL, 32, PropModeReplace, (byte*)p, data.Length);
    }

    static nuint Atom(string name)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* p = bytes) return XInternAtom(display, p, 0);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static int OnXError(nint display, nint errorEvent)
    {
        // XErrorEvent: error_code at 32, request_code at 33.
        byte* e = (byte*)errorEvent;
        Console.Error.WriteLine($"[UILayout.Windowing] X error {e[32]} (request {e[33]})");
        return 0;
    }

    // ---- creation --------------------------------------------------------------------------------------------------

    readonly bool isChild;
    nuint window;
    X11Window? focusChild;
    bool resizable = true;
    int lastWidth, lastHeight;

    int buttons; // held mouse buttons (bit per MouseButton)
    nuint blankCursor;
    bool noBackground;
    bool fullscreen;
    nuint windowedParent;
    int windowedWidth, windowedHeight;

    // Detached: the parent to go back to and where it was (for the close button), and where it was placed on the root
    // (a move by the user changes that).
    bool detached;
    nuint attachedParent, detachedOwner;
    int attachedX, attachedY;
    int placedX, placedY;
    int detachedMinWidth, detachedMinHeight;

    // A top-level window: the window that owns it (transient for), and whether it was placed (SetClientPosition, at
    // placedX, placedY) or is left to the window manager. Where it was before going fullscreen.
    nuint owner;
    bool destroyedWithOwner;
    bool positioned;
    int windowedX, windowedY;

    // A top-level window: whether it's shown (Show, not Hide), its state as last reported (StateChanged), the state it
    // shows in when it's hidden, whether WM_HINTS asks to start minimized, and its least client size
    bool shown;
    WindowState reportedState;
    WindowState? pendingState;
    bool iconicHint;
    int minClientWidth, minClientHeight;

    X11Window(bool isChild) => this.isChild = isChild;

    public static X11Window Create(string title, int width, int height, bool resizable, NativeWindow? owner)
    {
        nint d = Display;
        var w = new X11Window(isChild: false) { resizable = resizable, lastWidth = width, lastHeight = height };
        XSetWindowAttributes attributes = new() { BackgroundPixel = XBlackPixel(d, screen), EventMask = TopLevelEvents };
        w.window = XCreateWindow(d, root, 0, 0, (uint)Math.Max(width, 1), (uint)Math.Max(height, 1), 0, 0, InputOutput, 0,
            CWBackPixel | CWEventMask, &attributes);
        if (w.window == 0) throw new InvalidOperationException("XCreateWindow failed");
        windows[w.window] = w;

        nuint delete = wmDeleteWindow;
        XSetWMProtocols(d, w.window, &delete, 1); // the close button sends a message instead of killing the connection
        w.SetSizeHints(width, height);
        w.SetTitle(title);
        w.SetIcon();

        w.owner = (owner as X11Window)?.TopLevel() ?? 0;

        if (w.owner != 0)
            XSetTransientForHint(d, w.window, w.owner);

        return w;
    }

    // The window of its own this window is in: itself for a top-level or detached window, else the nearest such
    // ancestor of ours (0 if none, as for an editor in another application's window).
    nuint TopLevel()
    {
        if (!isChild || detached)
            return window;

        for (nuint w = window; w != 0;)
        {
            w = Parent(w);

            if ((w == 0) || (w == root))
                break;

            if (windows.TryGetValue(w, out X11Window? ancestor) && (!ancestor.isChild || ancestor.detached))
                return w;
        }

        return 0;
    }

    // Windows owned by a window that is going are destroyed with it, as Windows does (their DestroyNotify raises Closed).
    static void DestroyOwned(nuint ownerWindow)
    {
        foreach (X11Window w in windows.Values.ToArray())
        {
            if ((w.owner != ownerWindow) || (w.window == 0))
                continue;

            w.owner = 0;
            w.destroyedWithOwner = true;

            XDestroyWindow(display, w.window);
        }

        XFlush(display);
    }

    public override NativeWindow CreateChild(int x, int y, int width, int height)
    {
        nint d = Display;
        var child = new X11Window(isChild: true) { lastWidth = width, lastHeight = height };
        // No background: the content paints everything (no flash of a background colour).
        XSetWindowAttributes attributes = new() { BackgroundPixmap = 0, EventMask = ChildEvents };
        child.window = XCreateWindow(d, window, x, y, (uint)Math.Max(width, 1), (uint)Math.Max(height, 1), 0, 0, InputOutput, 0,
            CWBackPixmap | CWEventMask, &attributes);
        if (child.window == 0) throw new InvalidOperationException("XCreateWindow failed");
        windows[child.window] = child;
        XMapWindow(d, child.window);
        XSync(d, 0); // the window must exist on the server before another connection (SDL) wraps it
        focusChild = child;
        return child;
    }

    // A window that isn't resizable gets the same minimum and maximum size. A detached one gets its minimum. A detached
    // or placed one has its client area where it was placed (StaticGravity: the window manager puts the frame around it).
    void SetSizeHints(int width, int height)
    {
        if (isChild && !detached)
            return;

        XSizeHints hints = new();

        if (detached)
        {
            hints.Flags = PMinSize;
            hints.MinWidth = detachedMinWidth;
            hints.MinHeight = detachedMinHeight;
        }
        else if (!resizable)
        {
            hints.Flags = PMinSize | PMaxSize;
            hints.MinWidth = hints.MaxWidth = width;
            hints.MinHeight = hints.MaxHeight = height;
        }
        else if ((minClientWidth > 0) || (minClientHeight > 0))
        {
            hints.Flags = PMinSize;
            hints.MinWidth = minClientWidth;
            hints.MinHeight = minClientHeight;
        }

        if (detached || positioned)
        {
            hints.Flags |= USPosition | PPosition | PWinGravity;
            hints.X = placedX;
            hints.Y = placedY;
            hints.WinGravity = StaticGravity;
        }

        XSetWMNormalHints(display, window, &hints);
    }

    // A resizable window loses its minimum and maximum; one that stops being resizable is unmaximized and fixed at its
    // size.
    public override void SetResizable(bool value)
    {
        if (isChild || (value == resizable))
            return;

        resizable = value;

        if (!resizable)
            Unmaximize();

        SetSizeHints(ClientWidth, ClientHeight);
        XFlush(display);
    }

    void Unmaximize() => SendMaximized(false);

    // _NET_WM_STATE, which the window manager applies
    void SendMaximized(bool maximized)
    {
        XEvent e = default;
        e.Type = ClientMessage;
        e.Window = window;
        e.MessageType = netWmState;
        e.Format = 32;
        e.Data0 = maximized ? 1 : 0; // add, remove
        e.Data1 = (nint)netWmStateMaximizedVert;
        e.Data2 = (nint)netWmStateMaximizedHorz;
        e.Data3 = 1; // from an application
        XSendEvent(display, root, 0, SubstructureRedirectMask | SubstructureNotifyMask, &e);
    }

    // ---- NativeWindow ------------------------------------------------------------------------------------------

    public override nint Handle => (nint)window;

    public override NativeWindowType WindowType => NativeWindowType.X11;

    public override double Scale => desktopScale;

    public override int ClientWidth
    {
        get { XWindowAttributes a; return XGetWindowAttributes(display, window, &a) != 0 ? a.Width : lastWidth; }
    }

    public override int ClientHeight
    {
        get { XWindowAttributes a; return XGetWindowAttributes(display, window, &a) != 0 ? a.Height : lastHeight; }
    }

    public override void SetClientSize(int width, int height)
    {
        if (fullscreen)
        {
            windowedWidth = width;
            windowedHeight = height;
            return;
        }
        SetSizeHints(width, height);
        XResizeWindow(display, window, (uint)Math.Max(width, 1), (uint)Math.Max(height, 1));
        XFlush(display);
    }

    public override void SetPosition(int x, int y)
    {
        XMoveWindow(display, window, x, y);
        XFlush(display);
    }

    public override (int X, int Y) ClientPosition
    {
        get
        {
            if (!isChild && fullscreen)
                return (windowedX, windowedY);

            RootPosition(window, out int x, out int y);

            return (x, y);
        }
    }

    public override void SetClientPosition(int x, int y)
    {
        if ((isChild && !detached) || fullscreen)
            return;

        int width = ClientWidth, height = ClientHeight;

        // A window that isn't framed yet (hidden) is assumed to get a frame like its owner's
        var frame = FrameInsetsOf(window);

        if ((frame == (0, 0, 0, 0)) && (owner != 0))
            frame = FrameInsetsOf(owner);

        // Onto the work area there, with the frame: the right and bottom edges first, so the left and top edges stay on it
        var area = WorkAreaAt(x - frame.Left, y - frame.Top, frame.Left + width + frame.Right, frame.Top + height + frame.Bottom);

        int left = Math.Min(x, area.X + area.Width - frame.Right - width);
        int top = Math.Min(y, area.Y + area.Height - frame.Bottom - height);

        placedX = Math.Max(left, area.X + frame.Left);
        placedY = Math.Max(top, area.Y + frame.Top);

        if (!detached)
        {
            positioned = true;

            Unmaximize();
        }

        // The client area there, the frame around it (StaticGravity), now and when it's shown
        SetSizeHints(width, height);

        XMoveWindow(display, window, placedX, placedY);
        XFlush(display);
    }

    public override void SetTitle(string title)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(title + "\0");
        fixed (byte* p = utf8)
        {
            XStoreName(display, window, p);
            XChangeProperty(display, window, netWmName, utf8String, 8, PropModeReplace, p, utf8.Length - 1);
        }
        XFlush(display);
    }

    public override void Show()
    {
        if (!isChild && !shown)
        {
            // In the state it was given while hidden: _NET_WM_STATE and WM_HINTS are the window's own to set while it's
            // withdrawn, and the window manager reads them when it's mapped
            WindowState? state = pendingState;
            pendingState = null;

            if (state == WindowState.Maximized)
            {
                nint* atoms = stackalloc nint[2] { (nint)netWmStateMaximizedVert, (nint)netWmStateMaximizedHorz };

                XChangeProperty(display, window, netWmState, XA_ATOM, 32, PropModeReplace, (byte*)atoms, 2);
            }

            bool iconic = state == WindowState.Minimized;

            if (iconic || iconicHint)
            {
                XWMHints hints = new() { Flags = StateHint, InitialState = iconic ? IconicState : NormalState };
                XSetWMHints(display, window, &hints);

                iconicHint = iconic;
            }

            shown = true;
        }

        XMapWindow(display, window);
        XFlush(display);
    }

    public override void Hide()
    {
        if (!isChild)
            shown = false;

        XUnmapWindow(display, window);
        XFlush(display);
    }

    public override WindowState State
    {
        get
        {
            if (isChild)
                return WindowState.Normal;

            if (!shown && (pendingState is WindowState pending))
                return pending;

            return CurrentState();
        }
    }

    // Minimized: iconic (WM_STATE), or hidden (_NET_WM_STATE); maximized: both ways (_NET_WM_STATE)
    WindowState CurrentState()
    {
        Span<long> values = stackalloc long[16];

        if ((ReadLongs(window, wmState, wmState, values.Slice(0, 1)) == 1) && (values[0] == IconicState))
            return WindowState.Minimized;

        int count = ReadLongs(window, netWmState, XA_ATOM, values);
        bool vertical = false, horizontal = false;

        for (int i = 0; i < count; i++)
        {
            nuint atom = (nuint)values[i];

            if (atom == netWmStateHidden)
                return WindowState.Minimized;

            vertical |= atom == netWmStateMaximizedVert;
            horizontal |= atom == netWmStateMaximizedHorz;
        }

        return (vertical && horizontal) ? WindowState.Maximized : WindowState.Normal;
    }

    public override void SetState(WindowState state)
    {
        if (isChild || fullscreen)
            return;

        // Hidden: shown in that state (Show)
        if (!shown)
        {
            pendingState = (state != WindowState.Normal) ? state : null;

            return;
        }

        if (state == WindowState.Minimized)
        {
            // ICCCM 4.1.4: asked of the window manager
            XEvent e = default;
            e.Type = ClientMessage;
            e.Window = window;
            e.MessageType = wmChangeState;
            e.Format = 32;
            e.Data0 = IconicState;
            XSendEvent(display, root, 0, SubstructureRedirectMask | SubstructureNotifyMask, &e);
        }
        else
        {
            // Mapping a minimized window restores it
            if (CurrentState() == WindowState.Minimized)
                XMapWindow(display, window);

            SendMaximized(state == WindowState.Maximized);
        }

        XFlush(display);
    }

    public override void SetMinClientSize(int width, int height)
    {
        if (isChild)
            return;

        minClientWidth = Math.Max(width, 0);
        minClientHeight = Math.Max(height, 0);

        int clientWidth = ClientWidth, clientHeight = ClientHeight;

        if ((clientWidth < minClientWidth) || (clientHeight < minClientHeight))
            SetClientSize(Math.Max(clientWidth, minClientWidth), Math.Max(clientHeight, minClientHeight));
        else
            SetSizeHints(clientWidth, clientHeight);

        XFlush(display);
    }

    public override void Activate()
    {
        nuint top = TopLevel();

        if (top == 0)
        {
            Focus();

            return;
        }

        if (windows.TryGetValue(top, out X11Window? topWindow) && (topWindow.CurrentState() == WindowState.Minimized))
            XMapWindow(display, top);

        // _NET_ACTIVE_WINDOW from an application (source 1), at no particular time: the window manager raises and
        // focuses it, and a top-level window passes the focus on to its content (FocusIn)
        XEvent e = default;
        e.Type = ClientMessage;
        e.Window = top;
        e.MessageType = netActiveWindow;
        e.Format = 32;
        e.Data0 = 1;
        XSendEvent(display, root, 0, SubstructureRedirectMask | SubstructureNotifyMask, &e);

        if ((top != window) && Viewable)
            XSetInputFocus(display, window, RevertToParent, 0);

        XFlush(display);
    }

    public override void Focus()
    {
        // XSetInputFocus on a window that is not viewable is a BadMatch error.
        if (Viewable) XSetInputFocus(display, window, RevertToParent, 0);
        XFlush(display);
    }

    bool Viewable
    {
        get { XWindowAttributes a; return XGetWindowAttributes(display, window, &a) != 0 && a.MapState == IsViewable; }
    }

    public override bool SetCursorVisible(bool visible)
    {
        if (visible)
        {
            XUndefineCursor(display, window);
        }
        else
        {
            if (blankCursor == 0)
            {
                byte empty = 0;
                nuint pixmap = XCreateBitmapFromData(display, window, &empty, 1, 1);
                XColor black = default;
                blankCursor = XCreatePixmapCursor(display, pixmap, pixmap, &black, &black, 0, 0);
                XFreePixmap(display, pixmap);
            }
            XDefineCursor(display, window, blankCursor);
        }
        XFlush(display);
        return true;
    }

    // The X server no longer clears exposed areas to the background first (no black flash before the content draws)
    public override void RemoveBackground()
    {
        if (noBackground) return;

        noBackground = true;

        XSetWindowAttributes attributes = new() { BackgroundPixmap = 0 };

        XChangeWindowAttributes(display, window, CWBackPixmap, &attributes);
    }

    public override bool PresentPixels(ReadOnlySpan<byte> pixels, int width, int height, int stride, int x, int y, int areaWidth,
        int areaHeight)
    {
        if (!ClipArea(pixels.Length, width, height, stride, ref x, ref y, ref areaWidth, ref areaHeight)) return true;

        // The window has the screen's visual and depth (CopyFromParent): 32-bit pixels for depth 24 or 32 (TrueColor)
        int depth = XDefaultDepth(display, screen);
        if ((depth != 24) && (depth != 32)) return false;

        RemoveBackground();

        fixed (byte* bits = pixels)
        {
            nint image = XCreateImage(display, XDefaultVisual(display, screen), (uint)depth, ZPixmap, 0, bits, (uint)width,
                (uint)height, 32, stride);
            if (image == 0) return false;

            XPutImage(display, window, XDefaultGC(display, screen), image, x, y, x, y, (uint)areaWidth, (uint)areaHeight);

            XFree((void*)image); // the structure only: the pixels are the caller's
        }

        XFlush(display);

        return true;
    }

    public override bool IsFullscreen => fullscreen;

    public override bool IsDetached => detached;

    public override bool Detach(string title, int x, int y, int minWidth, int minHeight)
    {
        if (!isChild || detached || fullscreen)
            return detached;

        nuint parent = Parent(window);
        XWindowAttributes a;

        if ((parent == 0) || (XGetWindowAttributes(display, window, &a) == 0))
            return false;

        attachedParent = parent;
        detachedOwner = parent;
        attachedX = a.X;
        attachedY = a.Y;
        detachedMinWidth = minWidth;
        detachedMinHeight = minHeight;

        // Its client area at (x, y) from the owner's, moved onto the work area with room for a frame like the parent's
        // (the right and bottom edges first, so the left and top edges stay on it)
        RootPosition(detachedOwner, out int ownerX, out int ownerY);
        ManagerWorkArea(out int areaX, out int areaY, out int areaWidth, out int areaHeight);

        var frame = FrameInsetsOf(parent);

        int left = Math.Min(ownerX + x, areaX + areaWidth - frame.Right - a.Width);
        int top = Math.Min(ownerY + y, areaY + areaHeight - frame.Bottom - a.Height);

        placedX = Math.Max(left, areaX + frame.Left);
        placedY = Math.Max(top, areaY + frame.Top);

        XUnmapWindow(display, window);
        XReparentWindow(display, window, root, placedX, placedY);

        detached = true;

        SetSizeHints(a.Width, a.Height);
        XSetTransientForHint(display, window, detachedOwner);

        nuint delete = wmDeleteWindow;
        XSetWMProtocols(display, window, &delete, 1); // the close button sends a message (CloseDetached)

        SetTitle(title);
        SetIcon();

        XMapRaised(display, window);
        XSync(display, 0);

        return true;
    }

    public override void Attach(int x, int y)
    {
        if (!detached)
            return;

        // Withdrawn (ICCCM 4.1.4): unmapped, and a synthetic UnmapNotify for the window manager, which then takes its
        // frame away and puts the window back on the root. Waited for (briefly): it could otherwise do that after the
        // window is back in its parent.
        XUnmapWindow(display, window);

        XEvent e = default;
        e.Type = UnmapNotify;
        e.Window = root;
        e.EventWindow = window;
        e.UnmapFromConfigure = 0;
        XSendEvent(display, root, 0, SubstructureRedirectMask | SubstructureNotifyMask, &e);
        XSync(display, 0);

        for (int i = 0; (i < 50) && (Parent(window) != root); i++)
        {
            Thread.Sleep(10);
            XSync(display, 0);
        }

        XDeleteProperty(display, window, XA_WM_TRANSIENT_FOR);
        XReparentWindow(display, window, attachedParent, x, y);
        XMapWindow(display, window);
        XSync(display, 0);

        detached = false;

        // The focus back to the owner (a top-level window passes it on to its content)
        XWindowAttributes ownerAttributes;
        if ((XGetWindowAttributes(display, detachedOwner, &ownerAttributes) != 0) && (ownerAttributes.MapState == IsViewable))
            XSetInputFocus(display, detachedOwner, RevertToParent, 0);

        XFlush(display);
    }

    // The close button on a detached window.
    void CloseDetached()
    {
        if (AskToClose())
            Attach(attachedX, attachedY);
    }

    public override (int X, int Y, int Width, int Height) WorkArea
    {
        get
        {
            RootPosition(window, out int x, out int y);

            return WorkAreaAt(x, y, ClientWidth, ClientHeight);
        }
    }

    // The work area of the monitor a rectangle on the root is mostly on (as WorkArea)
    static (int X, int Y, int Width, int Height) WorkAreaAt(int x, int y, int width, int height)
    {
        MonitorAt(x, y, width, height, out int monitorX, out int monitorY, out int monitorWidth, out int monitorHeight);

        ManagerWorkArea(out int areaX, out int areaY, out int areaWidth, out int areaHeight);

        // The monitor, less what the window manager keeps for panels (if they overlap at all)
        int left = Math.Max(monitorX, areaX);
        int top = Math.Max(monitorY, areaY);
        int right = Math.Min(monitorX + monitorWidth, areaX + areaWidth);
        int bottom = Math.Min(monitorY + monitorHeight, areaY + areaHeight);

        if ((right <= left) || (bottom <= top))
            return (monitorX, monitorY, monitorWidth, monitorHeight);

        return (left, top, right - left, bottom - top);
    }

    public override (int Left, int Top, int Right, int Bottom) FrameInsets =>
        (isChild && !detached) ? (0, 0, 0, 0) : FrameInsetsOf(window);

    public override bool TryGetDetachedPosition(out int x, out int y)
    {
        x = y = 0;

        if (!detached)
            return false;

        RootPosition(window, out int clientX, out int clientY);

        if ((clientX == placedX) && (clientY == placedY))
            return false;

        RootPosition(detachedOwner, out int ownerX, out int ownerY);

        x = clientX - ownerX;
        y = clientY - ownerY;

        return true;
    }

    static nuint Parent(nuint w)
    {
        nuint rootWindow, parent;
        nuint* children = null;
        uint count;

        if (XQueryTree(display, w, &rootWindow, &parent, &children, &count) == 0)
            return 0;

        if (children != null) XFree(children);

        return parent;
    }

    // Where the window's client area's top left is on the root.
    static void RootPosition(nuint w, out int x, out int y)
    {
        int rootX, rootY;
        nuint child;

        if (XTranslateCoordinates(display, w, root, 0, 0, &rootX, &rootY, &child) == 0)
            rootX = rootY = 0;

        x = rootX;
        y = rootY;
    }

    // The window manager's frame around a window (_NET_FRAME_EXTENTS: left, right, top, bottom), or none.
    static (int Left, int Top, int Right, int Bottom) FrameInsetsOf(nuint w)
    {
        Span<long> extents = stackalloc long[4];

        if (!ReadCardinals(w, netFrameExtents, extents))
            return (0, 0, 0, 0);

        return ((int)extents[0], (int)extents[2], (int)extents[1], (int)extents[3]);
    }

    // The monitor a window is mostly on (XRandR), or the whole screen: the nearest monitor when it's on none.
    static void MonitorOf(nuint w, int width, int height, out int x, out int y, out int monitorWidth, out int monitorHeight)
    {
        RootPosition(w, out int left, out int top);

        MonitorAt(left, top, width, height, out x, out y, out monitorWidth, out monitorHeight);
    }

    // The monitor a rectangle on the root is mostly on, as MonitorOf.
    static void MonitorAt(int left, int top, int width, int height, out int x, out int y, out int monitorWidth,
        out int monitorHeight)
    {
        (x, y, monitorWidth, monitorHeight) = (0, 0, XDisplayWidth(display, screen), XDisplayHeight(display, screen));

        var monitors = GetMonitors(display, root);
        if (monitors.Length == 0) return;

        long best = long.MinValue;
        foreach (var m in monitors)
        {
            long overlapWidth = Math.Min(left + width, m.X + m.Width) - Math.Max(left, m.X);
            long overlapHeight = Math.Min(top + height, m.Y + m.Height) - Math.Max(top, m.Y);
            long overlap = (overlapWidth > 0) && (overlapHeight > 0) ? overlapWidth * overlapHeight : 0;

            // No overlap: closer is better (a negative score, so any overlap wins)
            if (overlap == 0)
            {
                long dx = Math.Max(Math.Max(m.X - (left + width), left - (m.X + m.Width)), 0);
                long dy = Math.Max(Math.Max(m.Y - (top + height), top - (m.Y + m.Height)), 0);
                overlap = -(dx * dx + dy * dy) - 1;
            }

            if (overlap > best)
            {
                best = overlap;
                (x, y, monitorWidth, monitorHeight) = m;
            }
        }
    }

    // The window manager's work area (_NET_WORKAREA, the first desktop's), or the screen.
    static void ManagerWorkArea(out int x, out int y, out int width, out int height)
    {
        Span<long> area = stackalloc long[4];

        if (ReadCardinals(root, netWorkarea, area) && (area[2] > 0) && (area[3] > 0))
        {
            (x, y, width, height) = ((int)area[0], (int)area[1], (int)area[2], (int)area[3]);

            return;
        }

        (x, y, width, height) = (0, 0, XDisplayWidth(display, screen), XDisplayHeight(display, screen));
    }

    // A format-32 property's values of the type (longs, on 64-bit), as many as there are room for: how many were read
    static int ReadLongs(nuint w, nuint property, nuint type, Span<long> values)
    {
        nuint actualType, count, after;
        int format;
        byte* data = null;

        if ((XGetWindowProperty(display, w, property, 0, values.Length, 0, type, &actualType, &format, &count, &after, &data) != 0) ||
            (data == null))
            return 0;

        int read = ((format == 32) && (actualType == type)) ? Math.Min((int)count, values.Length) : 0;

        new ReadOnlySpan<long>(data, read).CopyTo(values);

        XFree(data);

        return read;
    }

    // A CARDINAL[] property's first values (format 32: longs, on 64-bit)
    static bool ReadCardinals(nuint w, nuint property, Span<long> values)
    {
        nuint type, count, after;
        int format;
        byte* data = null;

        if ((XGetWindowProperty(display, w, property, 0, values.Length, 0, XA_CARDINAL, &type, &format, &count, &after, &data) != 0) ||
            (data == null))
            return false;

        bool read = (format == 32) && ((int)count >= values.Length);

        if (read)
            new ReadOnlySpan<long>(data, values.Length).CopyTo(values);

        XFree(data);

        return read;
    }

    public override bool SetFullscreen(bool fullscreen)
    {
        if (fullscreen == this.fullscreen) return fullscreen;
        if (!isChild) return SetTopLevelFullscreen(fullscreen);

        XWindowAttributes a;
        if (XGetWindowAttributes(display, window, &a) == 0) return this.fullscreen;
        XSetWindowAttributes change = default;
        if (fullscreen)
        {
            nuint rootWindow, parent;
            nuint* children = null;
            uint count;
            if (XQueryTree(display, window, &rootWindow, &parent, &children, &count) == 0) return false;
            if (children != null) XFree(children);
            windowedParent = parent;
            windowedWidth = a.Width;
            windowedHeight = a.Height;

            // While it's still where it was
            MonitorOf(window, a.Width, a.Height, out int x, out int y, out int width, out int height);

            // override_redirect can only change while unmapped.
            XUnmapWindow(display, window);
            change.OverrideRedirect = 1;
            XChangeWindowAttributes(display, window, CWOverrideRedirect, &change);
            XReparentWindow(display, window, root, x, y);
            XMoveResizeWindow(display, window, x, y, (uint)width, (uint)height);
            XMapRaised(display, window);
            XSync(display, 0);
            this.fullscreen = true;
            if (Viewable) XSetInputFocus(display, window, RevertToPointerRoot, 0);
        }
        else
        {
            XUnmapWindow(display, window);
            change.OverrideRedirect = 0;
            XChangeWindowAttributes(display, window, CWOverrideRedirect, &change);
            XReparentWindow(display, window, windowedParent, 0, 0);
            XResizeWindow(display, window, (uint)Math.Max(windowedWidth, 1), (uint)Math.Max(windowedHeight, 1));
            XMapWindow(display, window);
            XSync(display, 0);
            this.fullscreen = false;
            if (Viewable) XSetInputFocus(display, window, RevertToParent, 0);
        }
        XFlush(display);
        return this.fullscreen;
    }

    // _NET_WM_STATE_FULLSCREEN, which the window manager applies.
    bool SetTopLevelFullscreen(bool fullscreen)
    {
        // Where it goes back to (ClientPosition)
        if (fullscreen)
            RootPosition(window, out windowedX, out windowedY);

        XEvent e = default;
        e.Type = ClientMessage;
        e.Window = window;
        e.MessageType = netWmState;
        e.Format = 32;
        e.Data0 = fullscreen ? 1 : 0; // add, remove
        e.Data1 = (nint)netWmStateFullscreen;
        e.Data3 = 1; // from an application
        XSendEvent(display, root, 0, SubstructureRedirectMask | SubstructureNotifyMask, &e);
        XFlush(display);
        this.fullscreen = fullscreen;
        return fullscreen;
    }

    public override void KeepControl()
    {
        // Nothing to do: a library that wraps the window uses its own connection and doesn't take its events.
    }

    public override void Dispose()
    {
        if (window == 0) return;
        if (fullscreen) SetFullscreen(false);
        if (blankCursor != 0) XFreeCursor(display, blankCursor);
        windows.Remove(window);
        DestroyOwned(window);

        // Its owner's going may have destroyed it already (its DestroyNotify not read yet)
        if (!destroyedWithOwner)
            XDestroyWindow(display, window);

        XFlush(display);
        window = 0;
    }

    // ---- loop ----------------------------------------------------------------------------------------------------

    /// <summary>WindowLoop.Run on Linux: X events, and the timers in between.</summary>
    internal static void RunLoop()
    {
        nint d = Display;
        if (wakeRead < 0)
        {
            int* fds = stackalloc int[2];
            if (pipe(fds) != 0) throw new InvalidOperationException("pipe failed");
            wakeRead = fds[0];
            wakeWrite = fds[1];
        }
        int writeFd = wakeWrite;
        WindowLoop.Wake = () =>
        {
            byte b = 1;
            write(writeFd, &b, 1);
        };

        try
        {
            PollFd* fds = stackalloc PollFd[2];
            byte* drain = stackalloc byte[64];
            XEvent e;
            while (!WindowLoop.Quitting)
            {
                while (!WindowLoop.Quitting && XPending(d) > 0)
                {
                    XNextEvent(d, &e);
                    Dispatch(&e);
                }
                if (WindowLoop.Quitting) break;

                WindowLoop.RunDueTimers();
                if (XPending(d) > 0) continue; // events read (and output flushed) while the timers ran

                double wait = WindowLoop.SecondsUntilNextTimer;
                int milliseconds = double.IsPositiveInfinity(wait) ? -1 : (int)Math.Clamp(Math.Ceiling(wait * 1000), 0, int.MaxValue);
                fds[0] = new PollFd { Fd = XConnectionNumber(d), Events = POLLIN };
                fds[1] = new PollFd { Fd = wakeRead, Events = POLLIN };
                poll(fds, 2, milliseconds);
                if ((fds[1].Revents & POLLIN) != 0) read(wakeRead, drain, 64);
            }
        }
        finally
        {
            WindowLoop.Wake = null;
        }
    }

    static void Dispatch(XEvent* e)
    {
        if ((e->Window == root) && (e->Type == PropertyNotify))
        {
            try
            {
                if (e->PropertyAtom == resourceManager)
                    DesktopResourcesChanged();
            }
            catch (Exception exception)
            {
                WindowLoop.Fail(exception);
            }

            return;
        }

        if (!windows.TryGetValue(e->Window, out X11Window? w)) return;
        try
        {
            w.HandleEvent(e);
        }
        catch (Exception exception)
        {
            WindowLoop.Fail(exception);
        }
    }

    void HandleEvent(XEvent* e)
    {
        switch (e->Type)
        {
            case MotionNotify:
                Send(WindowInputEventType.MouseMove, e->State, e->X, e->Y);
                break;

            case ButtonPress:
            case ButtonRelease:
            {
                bool down = e->Type == ButtonPress;
                uint button = e->KeycodeOrButton;
                if (button == Button4 || button == Button5) // the wheel: one press per notch
                {
                    if (down) Send(WindowInputEventType.MouseWheel, e->State, e->X, e->Y, wheel: button == Button4 ? 120 : -120);
                    break;
                }
                int b = button switch
                {
                    Button1 => (int)MouseButton.Left,
                    Button2 => (int)MouseButton.Middle,
                    Button3 => (int)MouseButton.Right,
                    8 => (int)MouseButton.Back, // by convention, with no names in X11
                    9 => (int)MouseButton.Forward,
                    _ => -1,
                };

                if (b < 0) break; // the horizontal wheel (6, 7), more buttons
                if (down && Viewable) XSetInputFocus(display, window, RevertToParent, e->Time);
                if (down) buttons |= 1 << b;
                else if ((buttons & (1 << b)) == 0) break; // the press went elsewhere
                else buttons &= ~(1 << b);
                Send(down ? WindowInputEventType.MouseDown : WindowInputEventType.MouseUp, e->State, e->X, e->Y, (MouseButton)b);
                break;
            }

            case LeaveNotify:
                if (e->CrossingMode == NotifyNormal) Send(WindowInputEventType.MouseLeave, e->CrossingState);
                // Another client grabbed the pointer, ending our implicit grab: the button releases won't come here,
                // so release the held buttons now.
                if (e->CrossingMode == NotifyGrab && buttons != 0)
                {
                    for (int b = 0; (buttons >> b) != 0; b++)
                        if ((buttons & (1 << b)) != 0) Send(WindowInputEventType.MouseUp, e->CrossingState, e->X, e->Y, (MouseButton)b);
                    buttons = 0;
                }
                break;

            case KeyPress:
            case KeyRelease:
            {
                // Auto-repeat arrives as release + press with the same time: report only the presses.
                if (e->Type == KeyRelease && XPending(display) > 0)
                {
                    XEvent next;
                    XPeekEvent(display, &next);
                    if (next.Type == KeyPress && next.Time == e->Time && next.KeycodeOrButton == e->KeycodeOrButton) break;
                }
                bool down = e->Type == KeyPress;
                int vk = VirtualKey(XLookupKeysym(e, 0));
                if (vk != 0) Send(down ? WindowInputEventType.KeyDown : WindowInputEventType.KeyUp, e->State, key: vk);
                if (down && (e->State & (ControlMask | Mod1Mask | Mod4Mask)) == 0)
                {
                    byte* text = stackalloc byte[8];
                    nuint typed = 0;
                    XLookupString(e, text, 8, &typed, null);
                    int codePoint = CodePoint(typed);
                    if (codePoint != 0) Send(WindowInputEventType.Text, e->State, character: codePoint);
                }
                break;
            }

            case FocusIn:
                if (!isChild && focusChild != null && focusChild.window != 0 && focusChild.Viewable)
                    XSetInputFocus(display, focusChild.window, RevertToParent, 0); // a top-level window passes focus on
                else
                    Send(WindowInputEventType.FocusGained, 0);
                break;
            case FocusOut:
                Send(WindowInputEventType.FocusLost, 0);
                break;

            case Expose:
                // Once for a run of them (the last has count 0)
                if (e->ExposeCount == 0) RaiseExposed();
                break;

            case ConfigureNotify:
                if (e->ConfigureWidth != lastWidth || e->ConfigureHeight != lastHeight)
                {
                    lastWidth = e->ConfigureWidth;
                    lastHeight = e->ConfigureHeight;
                    RaiseResized(lastWidth, lastHeight);
                }
                break;

            case ClientMessage:
                if (detached && e->MessageType == wmProtocols && (nuint)e->Data0 == wmDeleteWindow)
                    CloseDetached();
                else if (e->MessageType == wmProtocols && (nuint)e->Data0 == wmDeleteWindow && AskToClose())
                {
                    XDestroyWindow(display, window);
                    XFlush(display);
                }
                break;

            case PropertyNotify:
                if (!isChild && ((e->PropertyAtom == netWmState) || (e->PropertyAtom == wmState)))
                {
                    WindowState state = CurrentState();

                    if (state != reportedState)
                    {
                        reportedState = state;

                        RaiseStateChanged(state);
                    }
                }
                break;

            case DestroyNotify:
                windows.Remove(window);
                DestroyOwned(window);
                window = 0;
                RaiseClosed();
                break;
        }
    }

    // ---- input -------------------------------------------------------------------------------------------------

    void Send(WindowInputEventType type, uint state, int x = 0, int y = 0, MouseButton button = MouseButton.Left,
        int wheel = 0, int key = 0, int character = 0)
    {
        WindowInputEvent e = new()
        {
            Type = type,
            Modifiers = Modifiers(state),
            X = x,
            Y = y,
            Button = button,
            WheelDelta = wheel,
            Key = key,
            Character = character,
        };
        SendInput(in e);
    }

    static KeyModifiers Modifiers(uint state)
    {
        KeyModifiers m = KeyModifiers.None;
        if ((state & ShiftMask) != 0) m |= KeyModifiers.Shift;
        if ((state & ControlMask) != 0) m |= KeyModifiers.Control;
        if ((state & Mod1Mask) != 0) m |= KeyModifiers.Alt;
        if ((state & Mod4Mask) != 0) m |= KeyModifiers.Meta;
        return m;
    }

    // Keysym -> Windows virtual-key code (as UILayout's InputKey), 0 for keys without one.
    static int VirtualKey(nuint keysym)
    {
        ulong ks = keysym;
        if (ks >= 'a' && ks <= 'z') return (int)('A' + (ks - 'a'));
        if (ks >= 'A' && ks <= 'Z') return (int)ks;
        if (ks >= '0' && ks <= '9') return (int)ks;
        if (ks >= 0xFFBE && ks <= 0xFFD5) return (int)(0x70 + (ks - 0xFFBE)); // F1..F24
        if (ks >= 0xFFB0 && ks <= 0xFFB9) return (int)(0x60 + (ks - 0xFFB0)); // keypad 0..9
        return ks switch
        {
            0xFF08 => 0x08,                         // BackSpace
            0xFF09 or 0xFE20 => 0x09,               // Tab, ISO_Left_Tab
            0xFF0D or 0xFF8D => 0x0D,               // Return, KP_Enter
            0xFF13 => 0x13,                         // Pause
            0xFFE5 => 0x14,                         // Caps_Lock
            0xFF1B => 0x1B,                         // Escape
            0x20 => 0x20,                           // space
            0xFF55 => 0x21,                         // Prior (Page Up)
            0xFF56 => 0x22,                         // Next (Page Down)
            0xFF57 => 0x23,                         // End
            0xFF50 => 0x24,                         // Home
            0xFF51 => 0x25,                         // Left
            0xFF52 => 0x26,                         // Up
            0xFF53 => 0x27,                         // Right
            0xFF54 => 0x28,                         // Down
            0xFF63 => 0x2D,                         // Insert
            0xFFFF => 0x2E,                         // Delete
            0xFFEB => 0x5B,                         // Super_L
            0xFFEC => 0x5C,                         // Super_R
            0xFF67 => 0x5D,                         // Menu
            0xFFAA => 0x6A,                         // KP_Multiply
            0xFFAB => 0x6B,                         // KP_Add
            0xFFAD => 0x6D,                         // KP_Subtract
            0xFFAE => 0x6E,                         // KP_Decimal
            0xFFAF => 0x6F,                         // KP_Divide
            0xFF7F => 0x90,                         // Num_Lock
            0xFF14 => 0x91,                         // Scroll_Lock
            0xFFE1 => 0xA0,                         // Shift_L
            0xFFE2 => 0xA1,                         // Shift_R
            0xFFE3 => 0xA2,                         // Control_L
            0xFFE4 => 0xA3,                         // Control_R
            0xFFE9 or 0xFFE7 => 0xA4,               // Alt_L, Meta_L
            0xFFEA or 0xFFE8 or 0xFE03 => 0xA5,     // Alt_R, Meta_R, ISO_Level3_Shift (AltGr)
            0x3B => 0xBA,
            0x3D => 0xBB,
            0x2C => 0xBC,
            0x2D => 0xBD,
            0x2E => 0xBE,
            0x2F => 0xBF,
            0x60 => 0xC0,
            0x5B => 0xDB,
            0x5C => 0xDC,
            0x5D => 0xDD,
            0x27 => 0xDE,
            _ => 0,
        };
    }

    // The Unicode code point a keysym types, or 0.
    static int CodePoint(nuint keysym)
    {
        ulong ks = keysym;
        if ((ks >= 0x20 && ks <= 0x7E) || (ks >= 0xA0 && ks <= 0xFF)) return (int)ks; // Latin-1
        if ((ks & 0xFF000000) == 0x01000000) return (int)(ks & 0x00FFFFFF);           // Unicode keysyms
        if (ks >= 0xFFB0 && ks <= 0xFFB9) return (int)('0' + (ks - 0xFFB0));          // keypad digits
        return 0;
    }
}
