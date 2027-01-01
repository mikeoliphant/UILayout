using System.Runtime.InteropServices;
using static UILayout.Windowing.CocoaApi;

namespace UILayout.Windowing;

/// <summary>
/// macOS (Cocoa) implementation: an NSWindow with a content view of our own, which is the window's handle and takes its
/// input. A child window is another such view, inside its parent's. Everything here happens on the process's main thread, which is Cocoa's rule.
/// - Cocoa works in points, with the origin at the bottom left. Here everything is pixels from the top left, as on the
///   other platforms: points times the window's display scale (2 on a Retina display). A place on the screen is taken
///   the same way, so its pixels are the ones of the screen it's on.
/// - The size on screen is what the system keeps when a window moves to a display with another scale: its size in pixels
///   changes along (<see cref="ResizesWithScale"/>).
/// - SDL, when it wraps the view for OpenGL, watches the window through notifications and leaves its delegate alone
///   (there is one already), so there's nothing to take back in KeepControl.
/// - Fullscreen is a borderless window covering its screen, as on the other platforms, not a space of its own: it
///   happens at once, and the green button zooms (<see cref="WindowState.Maximized"/>).
/// - A child window goes fullscreen by moving its view to a borderless window of its own, and back.
/// - The keyboard focus is the view that is its NSWindow's first responder, while that window is the key window.
/// - Detaching a child window isn't supported yet.
/// </summary>
internal unsafe class CocoaWindow : NativeWindow
{
    // Windows by their view and by their delegate
    static readonly Dictionary<nint, CocoaWindow> windows = new();

    static nint app;
    static nint windowClass, viewClass, delegateClass, appDelegateClass;

    // The loop's timer, which runs WindowLoop's (null outside of RunLoop), and whether they're running now
    static nint loopTimer;
    static bool runningTimers;

    // Focus changes while this is above 0 are looked at when it's back to 0: a window changing its style, or a view its
    // window, loses the focus and gets it back
    static int focusHolds;

    readonly CocoaWindow? owner;
    readonly List<CocoaWindow> owned = new();

    // A child window's parent (null for a top-level window), and a window's children
    readonly CocoaWindow? parent;
    readonly List<CocoaWindow> children = new();

    // The child created last, which a top-level window passes the focus on to
    CocoaWindow? focusChild;

    // The NSWindow of a top-level window, or of a child window while it's fullscreen, and its delegate
    nint ownWindow, windowDelegate;

    nint view;

    // Whether the NSWindow of our own is the key window; the view is its window's first responder; and what was last
    // reported of the two (HasFocus)
    bool key, responder, focused;

    bool closing;

    double scale;
    int lastWidth, lastHeight;
    bool placed;
    bool shown;

    int buttons;
    double wheelRemainder;
    bool cursorVisible = true;
    bool cursorInside;
    bool cursorHidden;
    nuint markedLength;
    bool layered;

    WindowState reportedState;
    WindowState? pendingState;
    int minClientWidth, minClientHeight;

    bool fullscreen;
    nuint windowedStyle;
    CGRect windowedFrame;
    bool windowedZoomed;

    CocoaWindow(CocoaWindow? owner, CocoaWindow? parent)
    {
        this.owner = owner;
        this.parent = parent;
    }

    /// <summary>The NSWindow the view is in; 0 once this window is closed.</summary>
    nint window => (ownWindow != 0) ? ownWindow : ((parent != null) && (view != 0)) ? parent.window : 0;

    CocoaWindow Root => parent?.Root ?? this;

    /// <summary>The one whose own NSWindow the view is in.</summary>
    CocoaWindow Host => ((parent == null) || (ownWindow != 0)) ? this : parent.Host;

    public static CocoaWindow Create(string title, int width, int height, bool resizable, NativeWindow? owner)
    {
        using var pool = new AutoreleasePool();

        if (!SendBool(Class("NSThread"), "isMainThread"))
            throw new InvalidOperationException("On macOS, windows can only be created on the process's main thread");

        StartApplication();
        RegisterClasses();

        var window = new CocoaWindow((owner as CocoaWindow)?.Root, null);
        window.CreateWindow(title, width, height, resizable);

        return window;
    }

    void CreateWindow(string title, int width, int height, bool resizable)
    {
        nuint style = StyleTitled | StyleClosable | StyleMiniaturizable | (resizable ? StyleResizable : 0);

        scale = SendDouble(Send(Class("NSScreen"), "mainScreen"), "backingScaleFactor");

        if (scale <= 0) scale = 1;

        CGRect content = new() { Width = Points(width), Height = Points(height) };

        MakeWindow(content, style);
        MakeView(content);

        Send(window, "setContentView:", view);
        Send(window, "makeFirstResponder:", view);

        SetTitle(title);

        scale = CurrentScale();

        SetClientSize(width, height); // for the scale of the screen it opened on

        lastWidth = ClientWidth;
        lastHeight = ClientHeight;

        owner?.owned.Add(this);
    }

    // The NSWindow of our own, and its delegate
    void MakeWindow(CGRect content, nuint style)
    {
        ownWindow = InitWindow(Alloc(windowClass), content, style);

        if (ownWindow == 0) throw new InvalidOperationException("NSWindow could not be created");

        // Ours to release (ReleaseWindow), not the close button's
        SendVoid(ownWindow, "setReleasedWhenClosed:", false);

        windowDelegate = New(delegateClass);
        windows[windowDelegate] = this;

        Send(ownWindow, "setDelegate:", windowDelegate);
        Send(ownWindow, "setCollectionBehavior:", (nint)BehaviorFullScreenNone);
        Send(ownWindow, "setBackgroundColor:", Send(Class("NSColor"), "blackColor")); // as on Windows
        SendVoid(ownWindow, "setAcceptsMouseMovedEvents:", true);
    }

    void ReleaseWindow()
    {
        nint released = ownWindow, releasedDelegate = windowDelegate;

        ownWindow = 0;
        windowDelegate = 0;
        key = false;

        windows.Remove(releasedDelegate);

        Send(released, "setDelegate:", 0);

        // Later: this can be inside of a message to either of them
        Send(released, "autorelease");
        Send(releasedDelegate, "autorelease");
    }

    void MakeView(CGRect frame)
    {
        view = InitWithFrame(Alloc(viewClass), frame);

        if (view == 0) throw new InvalidOperationException("NSView could not be created");

        windows[view] = this;

        // Moves, and the pointer coming and going, wherever the view is in the window
        nint area = InitTrackingArea(Alloc("NSTrackingArea"),
            TrackEnterExit | TrackMove | TrackActiveInActiveApp | TrackInVisibleRect, view);

        Send(view, "addTrackingArea:", area);
        Send(area, "release");
    }

    // ---- the application -----------------------------------------------------------------------------------------

    // The process's NSApplication. In an app of our own it's set up here: in the Dock, with a menu, and an icon. In
    // someone else's process (it's running already, or has a delegate) it's left as it is.
    static void StartApplication()
    {
        if (app != 0) return;

        app = Send(Class("NSApplication"), "sharedApplication");

        if (SendBool(app, "isRunning") || (Send(app, "delegate") != 0)) return;

        // Holding a key repeats it, instead of offering accents
        nint defaults = Send(Class("NSDictionary"), "dictionaryWithObject:forKey:",
            Send(Class("NSNumber"), "numberWithInteger:", 0), String("ApplePressAndHoldEnabled"));

        Send(Send(Class("NSUserDefaults"), "standardUserDefaults"), "registerDefaults:", defaults);

        // Without an app bundle, a process gets no Dock icon or menu bar otherwise
        Send(app, "setActivationPolicy:", ActivationPolicyRegular);

        appDelegateClass = MakeClass("NSObject", "UILayoutWindowingAppDelegate", "NSApplicationDelegate",
            ("applicationShouldTerminate:", (nint)(delegate* unmanaged<nint, nint, nint, nuint>)&ApplicationShouldTerminate, "Q@:@"));

        Send(app, "setDelegate:", New(appDelegateClass));

        CreateMenu();

        // A bundle has its own icon
        if (Send(Send(Class("NSBundle"), "mainBundle"), "bundleIdentifier") == 0)
            SetApplicationIcon();

        Send(app, "finishLaunching");
    }

    // The menu every app has: hiding and quitting, and the window's own commands. Editing keys (Cmd+C) aren't in it, so
    // they reach the window as keys.
    static void CreateMenu()
    {
        string name = Text(Send(Send(Class("NSProcessInfo"), "processInfo"), "processName")) ?? "";

        nint bar = NewMenu("");

        nint appMenu = AddMenu(bar, name);
        AddItem(appMenu, "Hide " + name, "hide:", "h");
        AddItem(appMenu, "Show All", "unhideAllApplications:", "");
        AddSeparator(appMenu);
        AddItem(appMenu, "Quit " + name, "terminate:", "q");

        nint windowMenu = AddMenu(bar, "Window");
        AddItem(windowMenu, "Minimize", "performMiniaturize:", "m");
        AddItem(windowMenu, "Zoom", "performZoom:", "");
        AddItem(windowMenu, "Close", "performClose:", "w");

        Send(app, "setMainMenu:", bar);
        Send(app, "setWindowsMenu:", windowMenu);

        static nint NewMenu(string title) => Send(Send(Alloc("NSMenu"), "initWithTitle:", String(title)), "autorelease");

        static nint AddMenu(nint bar, string title)
        {
            nint item = AddItem(bar, title, null, "");
            nint menu = NewMenu(title);

            Send(item, "setSubmenu:", menu);

            return menu;
        }

        static nint AddItem(nint menu, string title, string? action, string key) =>
            Send(menu, "addItemWithTitle:action:keyEquivalent:", String(title), (action != null) ? Sel(action) : 0, String(key));

        static void AddSeparator(nint menu) => Send(menu, "addItem:", Send(Class("NSMenuItem"), "separatorItem"));
    }

    static void SetApplicationIcon()
    {
        var images = ApplicationIcon.Images;

        if (images.Count == 0) return;

        var (width, height, argb) = images[0];

        nint cgImage = CreateImage(MemoryMarshal.AsBytes(argb.AsSpan()), width, height, width * 4, ImageAlphaFirst);

        if (cgImage == 0) return;

        nint image = InitImage(Alloc("NSImage"), cgImage, new CGSize { Width = width, Height = height });

        Send(app, "setApplicationIconImage:", image);

        Send(image, "release");
        CFRelease(cgImage);
    }

    // Quit (the menu, the Dock, logging out): every window is asked as its close button does. The process isn't ended
    // here: closing its window ends the app's loop, and the app goes on from there.
    [UnmanagedCallersOnly]
    static nuint ApplicationShouldTerminate(nint self, nint sel, nint sender)
    {
        try
        {
            foreach (CocoaWindow window in windows.Values.Distinct().ToArray())
            {
                if ((window.owner == null) && (window.parent == null)) window.RequestClose();
            }
        }
        catch (Exception e)
        {
            WindowLoop.Fail(e);
        }

        return TerminateCancel;
    }

    // ---- NativeWindow ----------------------------------------------------------------------------------------

    public override nint Handle => view;

    public override NativeWindowType WindowType => NativeWindowType.Cocoa;

    public override double Scale => scale;

    public override bool ResizesWithScale => true;

    double CurrentScale()
    {
        double current = SendDouble(window, "backingScaleFactor");

        return (current > 0) ? current : 1;
    }

    int Pixels(double points) => (int)Math.Round(points * scale);

    // Whole points, as the system places windows: enough for the pixels
    double Points(int pixels) => Math.Ceiling(pixels / scale);

    public override int ClientWidth => Pixels(SendRect(view, "bounds").Width);

    public override int ClientHeight => Pixels(SendRect(view, "bounds").Height);

    public override NativeWindow CreateChild(int x, int y, int width, int height)
    {
        if (window == 0) throw new InvalidOperationException("The window is closed");

        using var pool = new AutoreleasePool();

        var child = new CocoaWindow(null, this) { scale = scale, shown = true };

        child.MakeView(new CGRect { X = x / scale, Y = y / scale, Width = Math.Max(width, 0) / scale, Height = Math.Max(height, 0) / scale });

        Send(view, "addSubview:", child.view);

        child.lastWidth = child.ClientWidth;
        child.lastHeight = child.ClientHeight;

        children.Add(child);
        focusChild = child;

        return child;
    }

    // A child's place in its parent: points, y down (our views are flipped), and parts of points, which are whole pixels
    CGRect ChildFrame
    {
        get => fullscreen ? windowedFrame : SendRect(view, "frame");

        set
        {
            // Fullscreen: for when it's back
            if (fullscreen)
            {
                windowedFrame = value;

                return;
            }

            SendVoid(view, "setFrame:", value);
            SendVoid(view, "setNeedsDisplay:", true);

            CheckSize();
        }
    }

    public override void SetClientSize(int width, int height)
    {
        if (window == 0) return;

        using var pool = new AutoreleasePool();

        if (parent != null)
        {
            CGRect frame = ChildFrame;

            frame.Width = Math.Max(width, 0) / parent.scale;
            frame.Height = Math.Max(height, 0) / parent.scale;

            ChildFrame = frame;

            return;
        }

        if (fullscreen)
        {
            windowedFrame = FrameWithSize(windowedFrame, windowedStyle, width, height);

            return;
        }

        SetFrame(FrameWithSize(SendRect(window, "frame"), Style, width, height));

        // Not placed yet: in the middle of the screen, a little up
        if (!placed && !shown) Send(window, "center");
    }

    nuint Style => (nuint)Send(window, "styleMask");

    // The frame around a client area of the given size, with its top left where the given frame's is
    CGRect FrameWithSize(CGRect frame, nuint style, int width, int height)
    {
        CGRect borders = Borders(style);

        double newWidth = Points(width) + borders.Width;
        double newHeight = Points(height) + borders.Height;

        return new CGRect { X = frame.X, Y = frame.Top - newHeight, Width = newWidth, Height = newHeight };
    }

    // What a window's frame adds to its content: where the content's origin puts the frame's, and by how much it's larger
    CGRect Borders(nuint style)
    {
        // The title bar's height, for a style the window may not have now (fullscreen)
        nint cls = Class("NSWindow");
        CGRect content = new() { Width = 1000, Height = 1000 };
        CGRect frame = SendRect(cls, "frameRectForContentRect:styleMask:", content, style);

        return new CGRect { X = frame.X, Y = frame.Y, Width = frame.Width - content.Width, Height = frame.Height - content.Height };
    }

    void SetFrame(CGRect frame) => SendVoid(window, "setFrame:display:", frame, true);

    // Another style is another frame view, which takes the focus from the view that has it: given back
    void SetStyle(nuint style)
    {
        nint focus = Send(window, "firstResponder");

        focusHolds++;

        Send(window, "setStyleMask:", (nint)style);
        Send(window, "makeFirstResponder:", windows.ContainsKey(focus) ? focus : view);

        focusHolds--;

        UpdateFocus();
    }

    public override void SetResizable(bool resizable)
    {
        if ((window == 0) || (parent != null)) return;

        using var pool = new AutoreleasePool();

        if (fullscreen)
        {
            windowedStyle = resizable ? (windowedStyle | StyleResizable) : (windowedStyle & ~StyleResizable);

            return;
        }

        nuint style = Style;
        nuint wanted = resizable ? (style | StyleResizable) : (style & ~StyleResizable);

        if (wanted == style) return;

        if (!resizable && (CurrentState() == WindowState.Maximized))
            Send(window, "zoom:", 0);

        SetStyle(wanted);
    }

    public override void SetPosition(int x, int y)
    {
        if (window == 0) return;

        using var pool = new AutoreleasePool();

        if (parent != null)
        {
            CGRect frame = ChildFrame;

            frame.X = x / parent.scale;
            frame.Y = y / parent.scale;

            ChildFrame = frame;

            return;
        }

        if (fullscreen) return;

        placed = true;

        CGPoint point = ScreenPoints(x, y);

        SendVoid(window, "setFrameTopLeftPoint:", new CGPoint { X = point.X, Y = PrimaryHeight() - point.Y });
    }

    // ---- the screen ------------------------------------------------------------------------------------------

    // Cocoa's screen coordinates go up from the bottom left of the first screen (the one with the menu bar)
    static double PrimaryHeight()
    {
        nint screens = Send(Class("NSScreen"), "screens");

        return (Send(screens, "count") > 0) ? SendRect(Send(screens, "objectAtIndex:", 0), "frame").Height : 0;
    }

    // Pixels on the screen (from the top left of the first one) to points. A place's pixels are the ones of the screen it's
    // on, so the screen it falls on at that screen's scale is the one meant.
    CGPoint ScreenPoints(int x, int y)
    {
        double height = PrimaryHeight();
        nint screens = Send(Class("NSScreen"), "screens");
        nint count = Send(screens, "count");

        for (nint i = 0; i < count; i++)
        {
            nint screen = Send(screens, "objectAtIndex:", i);
            double screenScale = SendDouble(screen, "backingScaleFactor");

            if (screenScale <= 0) continue;

            CGRect frame = SendRect(screen, "frame");
            CGPoint point = new() { X = x / screenScale, Y = y / screenScale };

            double top = height - frame.Top;

            if ((point.X >= frame.X) && (point.X < frame.Right) && (point.Y >= top) && (point.Y < top + frame.Height))
                return point;
        }

        return new CGPoint { X = x / scale, Y = y / scale };
    }

    nint Screen()
    {
        nint screen = Send(window, "screen");

        // None while it's off all of them
        return (screen != 0) ? screen : Send(Class("NSScreen"), "mainScreen");
    }

    // The client area within the window's frame, on the screen (points, y up)
    static CGRect ContentRect(CGRect frame, CGRect borders) => new()
    {
        X = frame.X - borders.X,
        Y = frame.Y - borders.Y,
        Width = frame.Width - borders.Width,
        Height = frame.Height - borders.Height,
    };

    public override (int X, int Y) ClientPosition
    {
        get
        {
            if (window == 0) return (0, 0);

            using var pool = new AutoreleasePool();

            if (parent != null)
            {
                CGRect host = SendRect(window, "frame");
                CGPoint corner = SendPoint(view, "convertPoint:toView:", default, 0);

                return (Pixels(host.X + corner.X), Pixels(PrimaryHeight() - host.Y - corner.Y));
            }

            // A minimized window's frame is the one it goes back to; a zoomed one's is where it is now
            CGRect frame = fullscreen ? windowedFrame : SendRect(window, "frame");
            CGRect content = ContentRect(frame, Borders(fullscreen ? windowedStyle : Style));

            return (Pixels(content.X), Pixels(PrimaryHeight() - content.Top));
        }
    }

    public override void SetClientPosition(int x, int y)
    {
        if ((window == 0) || (parent != null) || fullscreen) return;

        using var pool = new AutoreleasePool();

        if (shown) SetState(WindowState.Normal);

        placed = true;

        CGRect borders = Borders(Style);
        CGRect frame = SendRect(window, "frame");
        CGPoint point = ScreenPoints(x, y);

        // The content's top is the frame's less the title bar
        frame.X = point.X + borders.X;
        frame.Y = PrimaryHeight() - point.Y - (frame.Height - borders.Height) + borders.Y;

        SetFrame(frame);

        // Then the frame onto that screen's work area: the right and bottom edges first, so the left and top edges stay
        // on it
        CGRect work = SendRect(Screen(), "visibleFrame");

        frame = SendRect(window, "frame");

        double left = Math.Max(Math.Min(frame.X, work.Right - frame.Width), work.X);
        double bottom = Math.Min(Math.Max(frame.Y, work.Y), work.Top - frame.Height);

        if ((left != frame.X) || (bottom != frame.Y))
        {
            frame.X = left;
            frame.Y = bottom;

            SetFrame(frame);
        }
    }

    public override (int X, int Y, int Width, int Height) WorkArea
    {
        get
        {
            using var pool = new AutoreleasePool();

            CGRect work = SendRect(Screen(), "visibleFrame");

            // Whole points inside it, so that a window of this size fits
            return (Pixels(work.X), Pixels(PrimaryHeight() - work.Top), Pixels(Math.Floor(work.Width)), Pixels(Math.Floor(work.Height)));
        }
    }

    public override (int Left, int Top, int Right, int Bottom) FrameInsets
    {
        get
        {
            if ((window == 0) || (parent != null) || fullscreen) return (0, 0, 0, 0);

            CGRect borders = Borders(Style);

            int left = Pixels(-borders.X);
            int bottom = Pixels(-borders.Y);

            return (left, Pixels(borders.Height) - bottom, Pixels(borders.Width) - left, bottom);
        }
    }

    // ---- state -----------------------------------------------------------------------------------------------

    public override WindowState State
    {
        get
        {
            if ((window == 0) || (parent != null)) return WindowState.Normal;

            if (fullscreen) return windowedZoomed ? WindowState.Maximized : WindowState.Normal;

            if (!shown && (pendingState is WindowState pending)) return pending;

            return CurrentState();
        }
    }

    WindowState CurrentState()
    {
        if (SendBool(window, "isMiniaturized")) return WindowState.Minimized;

        // A window that isn't resizable always says it's zoomed
        return (((Style & StyleResizable) != 0) && SendBool(window, "isZoomed")) ? WindowState.Maximized : WindowState.Normal;
    }

    public override void SetState(WindowState state)
    {
        if ((window == 0) || (parent != null) || fullscreen) return;

        // Hidden: shown in that state (Show)
        if (!shown)
        {
            pendingState = (state != WindowState.Normal) ? state : null;

            return;
        }

        using var pool = new AutoreleasePool();

        ApplyState(state);
    }

    void ApplyState(WindowState state)
    {
        if (state == WindowState.Minimized)
        {
            Send(window, "miniaturize:", 0);

            return;
        }

        if (SendBool(window, "isMiniaturized")) Send(window, "deminiaturize:", 0);

        // zoom: goes there and back
        bool zoomed = SendBool(window, "isZoomed");

        if (((Style & StyleResizable) != 0) && (zoomed != (state == WindowState.Maximized)))
            Send(window, "zoom:", 0);
    }

    void ReportState()
    {
        if (fullscreen || (window == 0) || (parent != null)) return;

        WindowState state = CurrentState();

        if (state == reportedState) return;

        reportedState = state;

        RaiseStateChanged(state);
    }

    public override void SetMinClientSize(int width, int height)
    {
        if ((window == 0) || (parent != null)) return;

        using var pool = new AutoreleasePool();

        minClientWidth = Math.Max(width, 0);
        minClientHeight = Math.Max(height, 0);

        ApplyMinClientSize();

        int clientWidth = ClientWidth, clientHeight = ClientHeight;

        if (!fullscreen && (CurrentState() == WindowState.Normal) && ((clientWidth < minClientWidth) || (clientHeight < minClientHeight)))
            SetClientSize(Math.Max(clientWidth, minClientWidth), Math.Max(clientHeight, minClientHeight));
    }

    void ApplyMinClientSize()
    {
        if (parent != null) return;

        SendVoid(window, "setContentMinSize:", new CGSize { Width = Points(minClientWidth), Height = Points(minClientHeight) });
    }

    public override void Activate()
    {
        if (window == 0) return;

        using var pool = new AutoreleasePool();

        if (SendBool(window, "isMiniaturized")) Send(window, "deminiaturize:", 0);

        SendVoid(app, "activateIgnoringOtherApps:", true);

        Send(window, "makeKeyAndOrderFront:", 0);

        Focus();
    }

    public override void SetTitle(string title)
    {
        if (parent != null) return;

        using var pool = new AutoreleasePool();

        Send(window, "setTitle:", String(title));
    }

    public override void Show()
    {
        if ((window == 0) || shown) return;

        using var pool = new AutoreleasePool();

        shown = true;

        if (parent != null)
        {
            SendVoid(view, "setHidden:", false);
            SendVoid(view, "setNeedsDisplay:", true);

            return;
        }

        WindowState? state = pendingState;
        pendingState = null;

        // Stays above its owner, and minimizes with it (it also moves with it, which is how macOS does it)
        if ((owner != null) && (owner.window != 0))
            Send(owner.window, "addChildWindow:ordered:", window, WindowAbove);

        if (state is WindowState wanted) ApplyState(wanted);

        if (state != WindowState.Minimized)
        {
            Send(window, "makeKeyAndOrderFront:", 0);

            SendVoid(app, "activateIgnoringOtherApps:", true);
        }

        SendVoid(view, "setNeedsDisplay:", true);
    }

    public override void Hide()
    {
        if ((window == 0) || !shown) return;

        using var pool = new AutoreleasePool();

        if (parent != null)
        {
            SetFullscreen(false);
            LeaveFocus();
            SetPointerInside(false, CurrentFlags());

            shown = false;

            SendVoid(view, "setHidden:", true);

            return;
        }

        shown = false;
        placed = true; // it shows again where it was

        if ((owner != null) && (owner.window != 0))
            Send(owner.window, "removeChildWindow:", window);

        Send(window, "orderOut:", 0);
    }

    // ---- focus -----------------------------------------------------------------------------------------------

    public override void Focus()
    {
        if (window == 0) return;

        if (PassFocus()) return;

        Send(window, "makeFirstResponder:", view);
    }

    // A top-level window with child windows passes the focus on to the last of them
    bool PassFocus()
    {
        if ((parent != null) || (focusChild == null) || (focusChild.view == 0) || !focusChild.shown) return false;

        focusChild.Focus();

        return true;
    }

    // A child that goes away (closed, hidden, to another window) leaves the focus in its window to its parent
    void LeaveFocus()
    {
        if (responder) Send(window, "makeFirstResponder:", (parent!.window == window) ? parent.view : 0);
    }

    bool HasFocus => responder && (view != 0) && Host.key;

    // Reports the focus where it changed: first who lost it
    static void UpdateFocus()
    {
        if (focusHolds > 0) return;

        CocoaWindow[] all = windows.Values.Distinct().ToArray();

        foreach (CocoaWindow window in all)
        {
            if (!window.focused || window.HasFocus) continue;

            window.focused = false;
            window.markedLength = 0;

            window.SendInput(WindowInputEventType.FocusLost, CurrentFlags());
        }

        foreach (CocoaWindow window in all)
        {
            if (window.focused || !window.HasFocus) continue;

            window.focused = true;

            window.SendInput(WindowInputEventType.FocusGained, CurrentFlags());
        }
    }

    // The NSWindow of our own became the key window, or isn't any more
    void SetKey(bool key)
    {
        this.key = key;

        foreach (CocoaWindow window in windows.Values.Distinct().ToArray())
        {
            if ((window.view != 0) && (window.Host == this)) window.ReleaseLostButtons();
        }

        if (key && responder) PassFocus();

        UpdateFocus();
    }

    // Asked while the first responder is changing: the window doesn't know the new one yet
    [UnmanagedCallersOnly]
    static byte BecomeFirstResponder(nint self, nint sel)
    {
        With(self, 0, static (window, _) =>
        {
            window.responder = true;

            UpdateFocus();
        });

        return 1;
    }

    [UnmanagedCallersOnly]
    static byte ResignFirstResponder(nint self, nint sel)
    {
        With(self, 0, static (window, _) =>
        {
            window.responder = false;

            UpdateFocus();
        });

        return 1;
    }

    // ---- cursor ----------------------------------------------------------------------------------------------

    public override bool SetCursorVisible(bool visible)
    {
        cursorVisible = visible;

        ApplyCursor();

        return true;
    }

    // Hiding is the whole app's, and counted: once, while the pointer is over the window
    void ApplyCursor()
    {
        bool hide = !cursorVisible && cursorInside && (window != 0);

        if (hide == cursorHidden) return;

        cursorHidden = hide;

        Send(Class("NSCursor"), hide ? "hide" : "unhide");
    }

    // ---- pixels ----------------------------------------------------------------------------------------------

    // The view's layer shows an image of all of it: the system keeps the image, so it needs its own copy
    public override bool PresentPixels(ReadOnlySpan<byte> pixels, int width, int height, int stride, int x, int y, int areaWidth,
        int areaHeight)
    {
        if (!ClipArea(pixels.Length, width, height, stride, ref x, ref y, ref areaWidth, ref areaHeight)) return true;

        if (window == 0) return false;

        using var pool = new AutoreleasePool();

        // Only for content that shows pixels: an OpenGL context brings what its view needs
        if (!layered)
        {
            SendVoid(view, "setWantsLayer:", true);

            layered = true;
        }

        nint layer = Send(view, "layer");
        nint image = CreateImage(pixels, width, height, stride, ImageAlphaNoneSkipFirst);

        if ((layer == 0) || (image == 0))
        {
            if (image != 0) CFRelease(image);

            return false;
        }

        Send(layer, "setContents:", image);

        CFRelease(image);

        return true;
    }

    // ---- fullscreen, detaching -------------------------------------------------------------------------------

    public override bool IsFullscreen => fullscreen;

    public override bool SetFullscreen(bool fullscreen)
    {
        if ((window == 0) || (fullscreen == this.fullscreen)) return this.fullscreen;

        using var pool = new AutoreleasePool();

        focusHolds++;

        try
        {
            if (parent != null)
                SetChildFullscreen(fullscreen);
            else
                SetTopLevelFullscreen(fullscreen);
        }
        finally
        {
            focusHolds--;
        }

        UpdateFocus();

        CheckSize();
        ReportState();

        return this.fullscreen;
    }

    // Shows or hides the menu bar and the Dock. macOS then arranges the windows for the room there is, and can give one a
    // frame it had before (its size too): each gets the one it has now back.
    static void SetPresentation(nuint options)
    {
        var frames = new List<(CocoaWindow Window, CGRect Frame)>();

        foreach (CocoaWindow window in windows.Values.Distinct())
        {
            if (window.ownWindow != 0) frames.Add((window, SendRect(window.ownWindow, "frame")));
        }

        Send(app, "setPresentationOptions:", (nint)options);

        foreach ((CocoaWindow window, CGRect frame) in frames)
        {
            if (window.ownWindow == 0) continue;

            CGRect now = SendRect(window.ownWindow, "frame");

            if ((now.X != frame.X) || (now.Y != frame.Y) || (now.Width != frame.Width) || (now.Height != frame.Height))
                window.SetFrame(frame);
        }
    }

    void SetTopLevelFullscreen(bool fullscreen)
    {
        if (fullscreen)
        {
            if (SendBool(window, "isMiniaturized")) Send(window, "deminiaturize:", 0);

            windowedStyle = Style;
            windowedFrame = SendRect(window, "frame");
            windowedZoomed = CurrentState() == WindowState.Maximized;

            CGRect screen = SendRect(Screen(), "frame");

            this.fullscreen = true;

            // The menu bar and the Dock come back at the screen's edges
            SetPresentation(PresentationAutoHideDock | PresentationAutoHideMenuBar);

            SetStyle(StyleBorderless);
            SetFrame(screen);
        }
        else
        {
            SetPresentation(PresentationDefault);

            SetStyle(windowedStyle);
            SetFrame(windowedFrame);

            this.fullscreen = false;
        }

        if (shown) Send(window, "makeKeyAndOrderFront:", 0);
    }

    // The view moves to a borderless window over the screen, above the parent's, or back to its place in the parent
    void SetChildFullscreen(bool fullscreen)
    {
        nint parentWindow = parent!.window;

        if (fullscreen)
        {
            CGRect screen = SendRect(Screen(), "frame");

            windowedFrame = SendRect(view, "frame");

            LeaveFocus();
            Send(view, "removeFromSuperview");

            MakeWindow(screen, StyleBorderless);

            this.fullscreen = true;

            SetPresentation(PresentationAutoHideDock | PresentationAutoHideMenuBar);
            Send(ownWindow, "setContentView:", view);

            SetFrame(screen);

            if (SendBool(parentWindow, "isVisible"))
                Send(parentWindow, "addChildWindow:ordered:", ownWindow, WindowAbove);

            Send(ownWindow, "makeFirstResponder:", view);
            Send(ownWindow, "makeKeyAndOrderFront:", 0);
        }
        else
        {
            nint left = ownWindow;

            SetPresentation(PresentationDefault);

            LeaveFocus();

            // Another content view for the window that goes: it would still have ours as its own
            Send(left, "setContentView:", Send(New(Class("NSView")), "autorelease"));
            Send(parentWindow, "removeChildWindow:", left);

            ReleaseWindow();
            Send(left, "orderOut:", 0);

            this.fullscreen = false;

            // As a content view it may have been set to follow its window's size
            Send(view, "setAutoresizingMask:", 0);
            SendVoid(view, "setFrame:", windowedFrame);
            Send(parent.view, "addSubview:", view);

            if (Root.closing) return;

            Send(parentWindow, "makeFirstResponder:", view);
            Send(parentWindow, "makeKeyAndOrderFront:", 0);
        }
    }

    public override bool Detach(string title, int x, int y, int minWidth, int minHeight) => false;

    public override bool TryGetDetachedPosition(out int x, out int y)
    {
        x = y = 0;

        return false;
    }

    public override void Attach(int x, int y) { }

    public override bool IsDetached => false;

    public override void KeepControl() { }

    // ---- closing ---------------------------------------------------------------------------------------------

    // As the close button does
    void RequestClose()
    {
        if (window == 0) return;

        if (fullscreen) SetFullscreen(false);

        if (AskToClose()) Dispose();
    }

    public override void Dispose()
    {
        if (window == 0) return;

        using var pool = new AutoreleasePool();

        if (fullscreen) SetFullscreen(false);

        if (parent != null)
        {
            Destroyed();

            return;
        }

        Send(window, "close"); // windowWillClose: releases the rest
    }

    // The window is closing, whoever asked for it
    void Destroyed()
    {
        if ((window == 0) || closing) return;

        closing = true;

        foreach (CocoaWindow window in owned.ToArray())
            window.Dispose();

        foreach (CocoaWindow child in children.ToArray())
            child.Dispose();

        owner?.owned.Remove(this);

        if ((owner != null) && (owner.window != 0))
            Send(owner.window, "removeChildWindow:", window);

        if (parent != null)
        {
            LeaveFocus();

            parent.children.Remove(this);

            if (parent.focusChild == this) parent.focusChild = null;

            Send(view, "removeFromSuperview");
        }

        nint closingView = view;

        view = 0;

        if (ownWindow != 0) ReleaseWindow();

        ApplyCursor(); // shown again

        windows.Remove(closingView);

        // Later: this can be inside of a message to it
        Send(closingView, "autorelease");

        RaiseClosed();
    }

    // ---- the loop --------------------------------------------------------------------------------------------

    /// <summary>
    /// WindowLoop.Run on macOS: the application's events, waiting for them until WindowLoop's next timer is due. A run
    /// loop timer in the common modes, set to the same time, keeps those timers going while the system runs a loop of its
    /// own (resizing a window, an open menu). It isn't enough by itself: it was seen to come later than the wait ends.
    /// </summary>
    internal static void RunLoop()
    {
        using var outer = new AutoreleasePool();

        if (!SendBool(Class("NSThread"), "isMainThread"))
            throw new InvalidOperationException("On macOS, WindowLoop.Run must be called on the process's main thread");

        StartApplication();

        nint mode = Send(String("kCFRunLoopDefaultMode"), "copy"); // NSDefaultRunLoopMode
        nint distantPast = Send(Send(Class("NSDate"), "distantPast"), "retain");

        loopTimer = CFRunLoopTimerCreate(0, CFAbsoluteTimeGetCurrent() + Never, Never, 0, 0, &TimerFired, 0);
        CFRunLoopAddTimer(CFRunLoopGetCurrent(), loopTimer, CommonModes);

        // An event of our own ends the wait below (any thread)
        WindowLoop.Wake = () =>
        {
            using var pool = new AutoreleasePool();

            Send(app, "postEvent:atStart:", ApplicationEvent(), 0);
        };

        try
        {
            while (!WindowLoop.Quitting)
            {
                using var pool = new AutoreleasePool();

                double wait = SetLoopTimer();

                nint next = SendNextEvent(app, EventMaskAny, DateIn(wait), mode, dequeue: true);

                while (next != 0)
                {
                    Dispatch(next);

                    if (WindowLoop.Quitting) break;

                    next = SendNextEvent(app, EventMaskAny, distantPast, mode, dequeue: true);
                }

                if (!WindowLoop.Quitting) RunTimers();
            }
        }
        finally
        {
            WindowLoop.Wake = null;

            CFRunLoopTimerInvalidate(loopTimer);
            CFRelease(loopTimer);
            loopTimer = 0;

            Send(mode, "release");
            Send(distantPast, "release");
        }
    }

    // Seconds: as good as never
    const double Never = 1e9;

    // Sets it to the next timer's time, and returns the seconds until then
    static double SetLoopTimer()
    {
        // Timers that can't run now (RunTimers) are looked at again a little later, not at once
        double wait = Math.Clamp(WindowLoop.SecondsUntilNextTimer, runningTimers ? 0.05 : 0, Never);

        if (loopTimer != 0) CFRunLoopTimerSetNextFireDate(loopTimer, CFAbsoluteTimeGetCurrent() + wait);

        return wait;
    }

    // Not inside of a timer that is still running: a file dialog opened from one runs a loop of its own
    static void RunTimers()
    {
        if (runningTimers) return;

        runningTimers = true;

        try
        {
            WindowLoop.RunDueTimers();
        }
        finally
        {
            runningTimers = false;
        }
    }

    [UnmanagedCallersOnly]
    static void TimerFired(nint timer, nint info)
    {
        // The loop's own pool is only emptied when an event arrives
        using var pool = new AutoreleasePool();

        try
        {
            if (WindowLoop.Quitting) return;

            RunTimers();
            SetLoopTimer();
        }
        catch (Exception e)
        {
            WindowLoop.Fail(e);
        }
    }

    static void Dispatch(nint e)
    {
        // The application keeps the release of a key held with Cmd to itself: the window gets it from here
        if (((nuint)Send(e, "type") == EventKeyUp) && (((nuint)Send(e, "modifierFlags") & ModifierCommand) != 0))
            Send(Send(app, "keyWindow"), "sendEvent:", e);
        else
            Send(app, "sendEvent:", e);
    }

    // ---- our classes -----------------------------------------------------------------------------------------

    static void RegisterClasses()
    {
        if (windowClass != 0) return;

        // How the methods' parameters are described to the runtime
        const string rect = "{CGRect={CGPoint=dd}{CGSize=dd}}", range = "{_NSRange=QQ}";
        string boolean = (RuntimeInformation.ProcessArchitecture == Architecture.X64) ? "c" : "B";

        nint yes = (nint)(delegate* unmanaged<nint, nint, byte>)&Yes;

        // A borderless window (fullscreen) can't take the keyboard otherwise
        windowClass = MakeClass("NSWindow", "UILayoutWindowingWindow", null,
            ("canBecomeKeyWindow", yes, boolean + "@:"),
            ("canBecomeMainWindow", yes, boolean + "@:"));

        delegateClass = MakeClass("NSObject", "UILayoutWindowingDelegate", "NSWindowDelegate",
            ("windowShouldClose:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&WindowShouldClose, boolean + "@:@"),
            ("windowWillClose:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowWillClose, "v@:@"),
            ("windowDidResize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidResize, "v@:@"),
            ("windowDidMiniaturize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidResize, "v@:@"),
            ("windowDidDeminiaturize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidResize, "v@:@"),
            ("windowDidChangeBackingProperties:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidResize, "v@:@"),
            ("windowDidBecomeKey:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidBecomeKey, "v@:@"),
            ("windowDidResignKey:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WindowDidResignKey, "v@:@"));

        nint mouse = (nint)(delegate* unmanaged<nint, nint, nint, void>)&MouseMoved;
        nint press = (nint)(delegate* unmanaged<nint, nint, nint, void>)&MousePressed;
        nint release = (nint)(delegate* unmanaged<nint, nint, nint, void>)&MouseReleased;

        // Text goes through the system's text input (NSTextInputClient), which has the keyboard layout and dead keys
        viewClass = MakeClass("NSView", "UILayoutWindowingView", "NSTextInputClient",
            ("isFlipped", yes, boolean + "@:"), // y down
            ("isOpaque", yes, boolean + "@:"),
            ("acceptsFirstResponder", yes, boolean + "@:"),
            ("becomeFirstResponder", (nint)(delegate* unmanaged<nint, nint, byte>)&BecomeFirstResponder, boolean + "@:"),
            ("resignFirstResponder", (nint)(delegate* unmanaged<nint, nint, byte>)&ResignFirstResponder, boolean + "@:"),
            ("wantsUpdateLayer", yes, boolean + "@:"),
            ("updateLayer", (nint)(delegate* unmanaged<nint, nint, void>)&UpdateLayer, "v@:"),
            ("mouseMoved:", mouse, "v@:@"),
            ("mouseDragged:", mouse, "v@:@"),
            ("rightMouseDragged:", mouse, "v@:@"),
            ("otherMouseDragged:", mouse, "v@:@"),
            ("mouseDown:", press, "v@:@"),
            ("rightMouseDown:", press, "v@:@"),
            ("otherMouseDown:", press, "v@:@"),
            ("mouseUp:", release, "v@:@"),
            ("rightMouseUp:", release, "v@:@"),
            ("otherMouseUp:", release, "v@:@"),
            ("mouseEntered:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&MouseEntered, "v@:@"),
            ("mouseExited:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&MouseExited, "v@:@"),
            ("scrollWheel:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&ScrollWheel, "v@:@"),
            ("keyDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&KeyPressed, "v@:@"),
            ("keyUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&KeyReleased, "v@:@"),
            ("flagsChanged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&FlagsChanged, "v@:@"),
            ("insertText:replacementRange:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange, void>)&InsertText, "v@:@" + range),
            ("setMarkedText:selectedRange:replacementRange:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange, NSRange, void>)&SetMarkedText, "v@:@" + range + range),
            ("unmarkText", (nint)(delegate* unmanaged<nint, nint, void>)&UnmarkText, "v@:"),
            ("hasMarkedText", (nint)(delegate* unmanaged<nint, nint, byte>)&HasMarkedText, boolean + "@:"),
            ("markedRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&MarkedRange, range + "@:"),
            ("selectedRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&SelectedRange, range + "@:"),
            ("validAttributesForMarkedText", (nint)(delegate* unmanaged<nint, nint, nint>)&ValidAttributes, "@@:"),
            ("attributedSubstringForProposedRange:actualRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint, nint>)&AttributedSubstring, "@@:" + range + "^" + range),
            ("characterIndexForPoint:", (nint)(delegate* unmanaged<nint, nint, CGPoint, nuint>)&CharacterIndex, "Q@:{CGPoint=dd}"),
            ("firstRectForCharacterRange:actualRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint, CGRect>)&FirstRect, rect + "@:" + range + "^" + range),
            ("doCommandBySelector:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&DoCommand, "v@::"));
    }

    [UnmanagedCallersOnly]
    static byte Yes(nint self, nint sel) => 1;

    // Runs a window's handler: an exception must not go through Cocoa's frames, it ends the loop
    static void With(nint self, nint argument, Action<CocoaWindow, nint> handler)
    {
        if (!windows.TryGetValue(self, out CocoaWindow? window)) return;

        try
        {
            handler(window, argument);
        }
        catch (Exception e)
        {
            WindowLoop.Fail(e);
        }
    }

    // ---- window events ---------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    static byte WindowShouldClose(nint self, nint sel, nint sender)
    {
        bool close = false;

        if (windows.TryGetValue(self, out CocoaWindow? window))
        {
            try
            {
                // A fullscreen child window goes back instead
                if (window.parent != null)
                    window.SetFullscreen(false);
                else
                    close = window.AskToClose();
            }
            catch (Exception e)
            {
                WindowLoop.Fail(e);
            }
        }

        return close ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly]
    static void WindowWillClose(nint self, nint sel, nint notification) => With(self, 0, static (window, _) => window.Destroyed());

    // Also minimized, brought back, or on a display with another scale
    [UnmanagedCallersOnly]
    static void WindowDidResize(nint self, nint sel, nint notification) => With(self, 0, static (window, _) =>
    {
        // The state first: a handler of Resized can tell a maximized size from a normal one
        window.ReportState();
        window.CheckSize();
    });

    // Reports another scale, then another size in pixels (which comes with it)
    void CheckSize()
    {
        if (window == 0) return;

        double newScale = CurrentScale();

        if (newScale != scale)
        {
            // All of them first: a handler can resize the others
            SetScale(newScale);
            ReportScale();
        }

        ReportSize();
    }

    // The child windows in the same NSWindow
    IEnumerable<CocoaWindow> ChildrenInside => children.Where(child => child.ownWindow == 0).ToArray();

    void SetScale(double newScale)
    {
        scale = newScale;

        ApplyMinClientSize();

        foreach (CocoaWindow child in ChildrenInside) child.SetScale(newScale);
    }

    void ReportScale()
    {
        if (window == 0) return;

        RaiseScaleChanged(scale);

        foreach (CocoaWindow child in ChildrenInside) child.ReportScale();
    }

    // Child windows too: they keep their size in points, so theirs in pixels changes with the scale
    void ReportSize()
    {
        if (window == 0) return;

        int width = ClientWidth, height = ClientHeight;

        if ((width != lastWidth) || (height != lastHeight))
        {
            lastWidth = width;
            lastHeight = height;

            RaiseResized(width, height);
        }

        foreach (CocoaWindow child in ChildrenInside) child.ReportSize();
    }

    [UnmanagedCallersOnly]
    static void WindowDidBecomeKey(nint self, nint sel, nint notification) => With(self, 0, static (window, _) => window.SetKey(true));

    [UnmanagedCallersOnly]
    static void WindowDidResignKey(nint self, nint sel, nint notification) => With(self, 0, static (window, _) => window.SetKey(false));

    [UnmanagedCallersOnly]
    static void UpdateLayer(nint self, nint sel) => With(self, 0, static (window, _) => window.RaiseExposed());

    // ---- mouse -----------------------------------------------------------------------------------------------

    static nuint CurrentFlags() => (nuint)Send(Class("NSEvent"), "modifierFlags");

    void SendInput(WindowInputEventType type, nuint flags, int x = 0, int y = 0, MouseButton button = MouseButton.Left, int wheel = 0,
        int key = 0, int character = 0)
    {
        KeyModifiers modifiers = KeyModifiers.None;
        if ((flags & ModifierShift) != 0) modifiers |= KeyModifiers.Shift;
        if ((flags & ModifierControl) != 0) modifiers |= KeyModifiers.Control;
        if ((flags & ModifierOption) != 0) modifiers |= KeyModifiers.Alt;
        if ((flags & ModifierCommand) != 0) modifiers |= KeyModifiers.Meta;

        WindowInputEvent e = new()
        {
            Type = type,
            Modifiers = modifiers,
            X = x,
            Y = y,
            Button = button,
            WheelDelta = wheel,
            Key = key,
            Character = character,
        };

        SendInput(in e);
    }

    // A point in the window (points, y up) in the client area's pixels
    (int X, int Y) ClientPixels(CGPoint point)
    {
        point = SendPoint(view, "convertPoint:fromView:", point, 0);

        return ((int)Math.Floor(point.X * scale), (int)Math.Floor(point.Y * scale));
    }

    void SendMouse(WindowInputEventType type, nint e, MouseButton button = MouseButton.Left, int wheel = 0)
    {
        var (x, y) = ClientPixels(SendPoint(e, "locationInWindow"));

        SendInput(type, (nuint)Send(e, "modifierFlags"), x, y, button, wheel);
    }

    // Whether the event's place is in the view, and not in a child window
    bool PointerOver(nint e)
    {
        CGPoint point = SendPoint(view, "convertPoint:fromView:", SendPoint(e, "locationInWindow"), 0);
        CGRect bounds = SendRect(view, "bounds");

        if (!Contains(bounds, point)) return false;

        foreach (CocoaWindow child in children)
        {
            if ((child.ownWindow == 0) && child.shown && Contains(SendRect(child.view, "frame"), point)) return false;
        }

        return true;

        static bool Contains(CGRect rect, CGPoint point) =>
            (point.X >= rect.X) && (point.X < rect.Right) && (point.Y >= rect.Y) && (point.Y < rect.Top);
    }

    void SetPointerInside(bool inside, nuint flags)
    {
        if (inside == cursorInside) return;

        cursorInside = inside;

        ApplyCursor();

        if (!inside) SendInput(WindowInputEventType.MouseLeave, flags);
    }

    // The system keeps sending a drag's moves, and its release, to the view it began in. Other moves come to a view also
    // when the pointer is over a child window (its tracking area reaches there), or anywhere (to the first responder).
    [UnmanagedCallersOnly]
    static void MouseMoved(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        if (window.buttons == 0)
        {
            window.SetPointerInside(window.PointerOver(e), (nuint)Send(e, "modifierFlags"));

            if (!window.cursorInside) return;
        }

        window.SendMouse(WindowInputEventType.MouseMove, e);
    });

    static bool Button(nint e, out MouseButton button)
    {
        // Ours are in the same order: left, right, middle, back, forward
        nint number = Send(e, "buttonNumber");

        button = (MouseButton)number;

        return (number >= 0) && (number <= (int)MouseButton.Forward);
    }

    [UnmanagedCallersOnly]
    static void MousePressed(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        if (!Button(e, out MouseButton button)) return;

        window.buttons |= 1 << (int)button;

        // The system gave the focus to the view that was clicked
        window.PassFocus();

        window.SendMouse(WindowInputEventType.MouseDown, e, button);
    });

    [UnmanagedCallersOnly]
    static void MouseReleased(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        if (!Button(e, out MouseButton button) || ((window.buttons & (1 << (int)button)) == 0)) return; // the press went elsewhere

        window.buttons &= ~(1 << (int)button);

        window.SendMouse(WindowInputEventType.MouseUp, e, button);
    });

    // Buttons released where the window didn't hear of it (in a dialog that opened while one was down)
    void ReleaseLostButtons()
    {
        if (buttons == 0) return;

        int held = (int)Send(Class("NSEvent"), "pressedMouseButtons");
        var (x, y) = ClientPixels(SendPoint(window, "mouseLocationOutsideOfEventStream"));

        for (int button = 0; (buttons >> button) != 0; button++)
        {
            int bit = 1 << button;

            if (((buttons & bit) == 0) || ((held & bit) != 0)) continue;

            buttons &= ~bit;

            SendInput(WindowInputEventType.MouseUp, CurrentFlags(), x, y, (MouseButton)button);
        }
    }

    [UnmanagedCallersOnly]
    static void MouseEntered(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
        window.SetPointerInside(window.PointerOver(e), (nuint)Send(e, "modifierFlags")));

    [UnmanagedCallersOnly]
    static void MouseExited(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
        window.SetPointerInside(false, (nuint)Send(e, "modifierFlags")));

    // A trackpad (or Magic Mouse) scrolls by points: ten are a notch, as SDL has it. A wheel gives lines, sped up by the
    // system, a slow notch being a fraction of one: at least a notch each.
    [UnmanagedCallersOnly]
    static void ScrollWheel(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        double delta = SendDouble(e, "scrollingDeltaY");

        if (delta == 0) return;

        int wheel;

        if (SendBool(e, "hasPreciseScrollingDeltas"))
        {
            // Whole units now, the rest with the next one
            window.wheelRemainder += delta * 12;

            wheel = (int)window.wheelRemainder;

            window.wheelRemainder -= wheel;
        }
        else
        {
            wheel = 120 * Math.Sign(delta) * (int)Math.Ceiling(Math.Abs(delta));
        }

        if (wheel != 0) window.SendMouse(WindowInputEventType.MouseWheel, e, wheel: wheel);
    });

    // ---- keys and text ---------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    static void KeyPressed(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        nuint flags = (nuint)Send(e, "modifierFlags");
        int key = VirtualKey(SendUShort(e, "keyCode"));

        // Keys that go into text being composed (an input method's) aren't the app's
        if ((key != 0) && (window.markedLength == 0)) window.SendInput(WindowInputEventType.KeyDown, flags, key: key);

        // Shortcuts don't type. The handler may have closed the window.
        if (((flags & ModifierCommand) != 0) || (window.view == 0)) return;

        Send(window.view, "interpretKeyEvents:", Send(Class("NSArray"), "arrayWithObject:", e));
    });

    [UnmanagedCallersOnly]
    static void KeyReleased(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        int key = VirtualKey(SendUShort(e, "keyCode"));

        if (key != 0) window.SendInput(WindowInputEventType.KeyUp, (nuint)Send(e, "modifierFlags"), key: key);
    });

    // A modifier went down or up: which one, and the flags as they are now
    [UnmanagedCallersOnly]
    static void FlagsChanged(nint self, nint sel, nint e) => With(self, e, static (window, e) =>
    {
        nuint flags = (nuint)Send(e, "modifierFlags");
        ushort code = SendUShort(e, "keyCode");

        (nuint either, nuint bit, nuint other) = code switch
        {
            0x38 => (ModifierShift, LeftShift, RightShift),
            0x3C => (ModifierShift, RightShift, LeftShift),
            0x3B => (ModifierControl, LeftControl, RightControl),
            0x3E => (ModifierControl, RightControl, LeftControl),
            0x3A => (ModifierOption, LeftOption, RightOption),
            0x3D => (ModifierOption, RightOption, LeftOption),
            0x37 => (ModifierCommand, LeftCommand, RightCommand),
            0x36 => (ModifierCommand, RightCommand, LeftCommand),
            _ => default((nuint, nuint, nuint)),
        };

        int key = VirtualKey(code);

        if ((either == 0) || (key == 0)) return;

        // Events made by programs (remote control) may not say which side: then it's this key's
        bool down = ((flags & either) != 0) && (((flags & bit) != 0) || ((flags & other) == 0));

        window.SendInput(down ? WindowInputEventType.KeyDown : WindowInputEventType.KeyUp, flags, key: key);
    });

    // Typed text, after the keyboard layout, dead keys and input methods
    [UnmanagedCallersOnly]
    static void InsertText(nint self, nint sel, nint text, NSRange replacement) => With(self, text, static (window, text) =>
    {
        window.markedLength = 0;

        nuint flags = CurrentFlags();

        foreach (System.Text.Rune rune in (Text(text) ?? "").EnumerateRunes())
        {
            // Control characters are keys, and so are the function keys, which Cocoa has as characters
            if ((rune.Value < 0x20) || (rune.Value == 0x7F) || ((rune.Value >= 0xF700) && (rune.Value <= 0xF7FF))) continue;

            window.SendInput(WindowInputEventType.Text, flags, character: rune.Value);
        }
    });

    // Text being composed (a dead key, an input method) isn't shown, only taken once it's done
    [UnmanagedCallersOnly]
    static void SetMarkedText(nint self, nint sel, nint text, NSRange selected, NSRange replacement) =>
        With(self, text, static (window, text) => window.markedLength = (nuint)(Text(text) ?? "").Length);

    [UnmanagedCallersOnly]
    static void UnmarkText(nint self, nint sel) => With(self, 0, static (window, _) => window.markedLength = 0);

    static nuint MarkedLength(nint self) => windows.TryGetValue(self, out CocoaWindow? window) ? window.markedLength : 0;

    [UnmanagedCallersOnly]
    static byte HasMarkedText(nint self, nint sel) => (MarkedLength(self) > 0) ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly]
    static NSRange MarkedRange(nint self, nint sel)
    {
        nuint length = MarkedLength(self);

        return new NSRange { Location = (length > 0) ? 0 : NotFound, Length = length };
    }

    [UnmanagedCallersOnly]
    static NSRange SelectedRange(nint self, nint sel) => new() { Location = NotFound };

    [UnmanagedCallersOnly]
    static nint ValidAttributes(nint self, nint sel) => Send(Class("NSArray"), "array");

    [UnmanagedCallersOnly]
    static nint AttributedSubstring(nint self, nint sel, NSRange range, nint actual) => 0;

    [UnmanagedCallersOnly]
    static nuint CharacterIndex(nint self, nint sel, CGPoint point) => 0;

    // Where an input method puts its list of candidates: by the window's bottom left (the text's place isn't known here)
    [UnmanagedCallersOnly]
    static CGRect FirstRect(nint self, nint sel, NSRange range, nint actual)
    {
        if (!windows.TryGetValue(self, out CocoaWindow? window)) return default;

        CGRect frame = SendRect(window.window, "frame");

        return new CGRect { X = frame.X, Y = frame.Y };
    }

    // Keys that don't type (arrows, Return) come here as commands: they were sent as keys already
    [UnmanagedCallersOnly]
    static void DoCommand(nint self, nint sel, nint command) { }

    // A Mac key code (a place on the keyboard, named for the US layout) -> Windows virtual-key code, 0 for keys without one
    static int VirtualKey(ushort code) => (code < virtualKeys.Length) ? virtualKeys[code] : 0;

    static readonly byte[] virtualKeys = MakeVirtualKeys();

    static byte[] MakeVirtualKeys()
    {
        byte[] keys = new byte[0x80];

        // The letters and digits
        Set("ASDFHGZXCV", 0x00);
        Set("BQWERYT", 0x0B);
        Set("1234", 0x12);

        void Set(string characters, int first)
        {
            for (int i = 0; i < characters.Length; i++) keys[first + i] = (byte)characters[i];
        }

        (int Code, char Key)[] rest = [(0x16, '6'), (0x17, '5'), (0x19, '9'), (0x1A, '7'), (0x1C, '8'), (0x1D, '0'), (0x1F, 'O'),
            (0x20, 'U'), (0x22, 'I'), (0x23, 'P'), (0x25, 'L'), (0x26, 'J'), (0x28, 'K'), (0x2D, 'N'), (0x2E, 'M')];

        foreach (var (code, key) in rest) keys[code] = (byte)key;

        keys[0x18] = 0xBB;                  // =
        keys[0x1B] = 0xBD;                  // -
        keys[0x1E] = 0xDD;                  // ]
        keys[0x21] = 0xDB;                  // [
        keys[0x27] = 0xDE;                  // '
        keys[0x29] = 0xBA;                  // ;
        keys[0x2A] = 0xDC;                  // backslash
        keys[0x2B] = 0xBC;                  // ,
        keys[0x2C] = 0xBF;                  // /
        keys[0x2F] = 0xBE;                  // .
        keys[0x32] = 0xC0;                  // `
        keys[0x0A] = 0xE2;                  // the key ISO keyboards have next to the left Shift

        keys[0x24] = keys[0x4C] = 0x0D;     // Return, keypad Enter
        keys[0x30] = 0x09;                  // Tab
        keys[0x31] = 0x20;                  // Space
        keys[0x33] = 0x08;                  // Delete (backwards)
        keys[0x35] = 0x1B;                  // Escape
        keys[0x72] = 0x2D;                  // Help (Insert)
        keys[0x73] = 0x24;                  // Home
        keys[0x74] = 0x21;                  // Page Up
        keys[0x75] = 0x2E;                  // Forward Delete
        keys[0x77] = 0x23;                  // End
        keys[0x79] = 0x22;                  // Page Down
        keys[0x7B] = 0x25;                  // Left
        keys[0x7C] = 0x27;                  // Right
        keys[0x7D] = 0x28;                  // Down
        keys[0x7E] = 0x26;                  // Up

        keys[0x37] = 0x5B;                  // Command, left and right (the Windows keys)
        keys[0x36] = 0x5C;
        keys[0x38] = 0xA0;                  // Shift
        keys[0x3C] = 0xA1;
        keys[0x3B] = 0xA2;                  // Control
        keys[0x3E] = 0xA3;
        keys[0x3A] = 0xA4;                  // Option
        keys[0x3D] = 0xA5;

        keys[0x41] = 0x6E;                  // the keypad
        keys[0x43] = 0x6A;
        keys[0x45] = 0x6B;
        keys[0x47] = 0x90;                  // Clear (Num Lock)
        keys[0x4B] = 0x6F;
        keys[0x4E] = 0x6D;

        for (int i = 0; i <= 7; i++) keys[0x52 + i] = (byte)(0x60 + i);

        keys[0x5B] = 0x68;
        keys[0x5C] = 0x69;

        // F1 to F15 are all over the place
        byte[] functionKeys = [0x7A, 0x78, 0x63, 0x76, 0x60, 0x61, 0x62, 0x64, 0x65, 0x6D, 0x67, 0x6F, 0x69, 0x6B, 0x71];

        for (int i = 0; i < functionKeys.Length; i++) keys[functionKeys[i]] = (byte)(0x70 + i);

        return keys;
    }
}
