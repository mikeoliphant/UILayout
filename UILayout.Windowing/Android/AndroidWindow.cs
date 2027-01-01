using System.Runtime.InteropServices;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;

namespace UILayout.Windowing;

/// <summary>
/// An app's window on Android: a view for its activity to show, usually as its whole content (Activity.SetContentView with
/// <see cref="View"/>). A layout draws into it and gets its input as from a window on the desktop.
///
/// - Everything runs on Android's UI thread, so the app must not block there (on a network connection, for example).
/// - Frames come once per display frame while there's something to draw into, which Android takes away while the app is in the
///   background and gives back later. An OpenGL context stays meanwhile, with what was made with it.
/// - A key that <see cref="WindowSurface.InputTarget"/> returns false for goes on to the activity and the system, which is how Android's
///   Back leaves an app that has no use for it.
/// </summary>
public unsafe class AndroidWindow : WindowSurface
{
    // What ANativeWindow_lock gives: 32-bit RGBA, with the alpha ignored
    const int WINDOW_FORMAT_RGBX_8888 = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct ANativeWindow_Buffer
    {
        public int Width, Height, Stride, Format;
        public byte* Bits;
        public fixed uint Reserved[6];
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ARect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("libandroid.so")] static extern nint ANativeWindow_fromSurface(nint env, nint surface);
    [DllImport("libandroid.so")] static extern void ANativeWindow_release(nint window);
    [DllImport("libandroid.so")] static extern int ANativeWindow_setBuffersGeometry(nint window, int width, int height, int format);
    [DllImport("libandroid.so")] static extern int ANativeWindow_lock(nint window, ANativeWindow_Buffer* buffer, ARect* dirty);
    [DllImport("libandroid.so")] static extern int ANativeWindow_unlockAndPost(nint window);

    readonly WindowView view;
    readonly FrameCallback frameCallback;
    readonly List<WindowInputEvent> touchesDown = new List<WindowInputEvent>();

    // What Android gives to draw into, while there is something
    Surface? surface;

    // Of the two ways to draw, the one used: a context, or the surface's buffers
    EglContext? context;
    nint pixelWindow;

    int width, height;
    double scale;
    WindowInsets? lastInsets;
    (float Left, float Top, float Right, float Bottom) safeInsets;
    bool framesWanted, framesRunning, contextLostReported, fullscreen, disposed;
    long lastFrameNanos;

    /// <param name="activity">The activity that shows the view.</param>
    public AndroidWindow(Context activity)
    {
        ArgumentNullException.ThrowIfNull(activity);

        frameCallback = new FrameCallback(this);

        view = new WindowView(activity, this);

        // The screen's size until the view has its own
        var metrics = view.Resources!.DisplayMetrics!;

        width = metrics.WidthPixels;
        height = metrics.HeightPixels;
        scale = metrics.Density;

        // Without it there are no keys
        view.Focusable = true;
        view.FocusableInTouchMode = true;

        // Otherwise a TV tints the whole view, as the focused one
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) view.DefaultFocusHighlightEnabled = false;

        view.Holder!.AddCallback(view);

        Current = this;
    }

    /// <summary>The app's window: the last one made, until it's disposed.</summary>
    internal static AndroidWindow? Current { get; private set; }

    /// <summary>What the activity shows. For example its KeepScreenOn keeps the screen on.</summary>
    public View View => view;

    /// <summary>The display's density (1 = 160 dpi).</summary>
    public override double Scale => scale;

    public override int ClientWidth => width;

    public override int ClientHeight => height;

    /// <summary>
    /// The system took the OpenGL context, and with it every image: the window can't draw any more, and has to be replaced by a new
    /// one with a new layout. Rare. Without a handler the activity is recreated.
    /// </summary>
    public event Action? ContextLost;

    /// <summary>Call from the activity's OnDestroy (the layout's LayoutView does it when closed).</summary>
    public override void Dispose()
    {
        if (disposed) return;

        disposed = true;

        StopFrames();

        view.Holder?.RemoveCallback(view);

        ReleasePixelWindow();

        surface = null;

        if (Current == this) Current = null;
    }

    // ---- drawing ------------------------------------------------------------------------

    /// <summary>An OpenGL ES context. It gets the view's surface whenever there is one.</summary>
    public override GLContext CreateGLContext()
    {
        if (pixelWindow != 0) throw new InvalidOperationException("The window shows pixels (PresentPixels)");

        context = new EglContext();

        if (surface != null) context.SetSurface(surface);

        return context;
    }

    bool HasContext => (context != null) && !context.IsDisposed;

    public override bool PixelsAreRgba => true;

    public override bool PresentPixels(ReadOnlySpan<byte> pixels, int width, int height, int stride, int x, int y, int areaWidth, int areaHeight)
    {
        if ((surface == null) || HasContext) return false;

        if (!ClipArea(pixels.Length, width, height, stride, ref x, ref y, ref areaWidth, ref areaHeight)) return true;

        if (pixelWindow == 0)
        {
            pixelWindow = ANativeWindow_fromSurface(JNIEnv.Handle, surface.Handle);

            if (pixelWindow == 0) return false;

            ANativeWindow_setBuffersGeometry(pixelWindow, 0, 0, WINDOW_FORMAT_RGBX_8888);
        }

        // Android makes the area larger if the buffer doesn't have the rest from before: all of what it returns has to be drawn
        ARect area = new ARect { Left = x, Top = y, Right = x + areaWidth, Bottom = y + areaHeight };
        ANativeWindow_Buffer buffer;

        if (ANativeWindow_lock(pixelWindow, &buffer, &area) != 0) return false;

        int left = Math.Max(area.Left, 0);
        int top = Math.Max(area.Top, 0);
        int right = Math.Min(area.Right, Math.Min(width, buffer.Width));
        int bottom = Math.Min(area.Bottom, Math.Min(height, buffer.Height));

        if (right > left)
        {
            int rowBytes = (right - left) * 4;

            for (int row = top; row < bottom; row++)
            {
                byte* target = buffer.Bits + ((long)row * buffer.Stride * 4) + (left * 4);

                pixels.Slice((row * stride) + (left * 4), rowBytes).CopyTo(new Span<byte>(target, rowBytes));
            }
        }

        return ANativeWindow_unlockAndPost(pixelWindow) == 0;
    }

    void ReleasePixelWindow()
    {
        if (pixelWindow == 0) return;

        ANativeWindow_release(pixelWindow);

        pixelWindow = 0;
    }

    void SurfaceCreated(Surface created)
    {
        surface = created;

        if (HasContext) context!.SetSurface(created);
    }

    void SurfaceChanged(int newWidth, int newHeight)
    {
        width = newWidth;
        height = newHeight;

        RaiseResized(newWidth, newHeight);

        UpdateScreen();

        RunFrames();
    }

    // Nothing may draw into it once this returns
    void SurfaceDestroyed()
    {
        PauseFrames();

        surface = null;

        // Whatever is down is lost track of
        foreach (WindowInputEvent down in touchesDown.ToArray())
            SendTouch(down with { Type = WindowInputEventType.TouchCancel });

        Send(new WindowInputEvent { Type = WindowInputEventType.FocusLost });

        if (HasContext) context!.ClearSurface();

        ReleasePixelWindow();
    }

    // ---- frames -------------------------------------------------------------------------

    public override void StartFrames()
    {
        framesWanted = true;

        if (surface != null) RunFrames();
    }

    public override void StopFrames()
    {
        framesWanted = false;

        PauseFrames();
    }

    void RunFrames()
    {
        if (!framesWanted || framesRunning || contextLostReported) return;

        framesRunning = true;
        lastFrameNanos = 0;

        Choreographer.Instance?.PostFrameCallback(frameCallback);
    }

    void PauseFrames()
    {
        framesRunning = false;

        Choreographer.Instance?.RemoveFrameCallback(frameCallback);
    }

    void DoFrame(long frameTimeNanos)
    {
        if (!framesRunning) return;

        double secondsElapsed = (lastFrameNanos == 0) ? 0 : (frameTimeNanos - lastFrameNanos) / 1e9;

        lastFrameNanos = frameTimeNanos;

        // First, as the handler can stop the frames (the app closes the window)
        Choreographer.Instance?.PostFrameCallback(frameCallback);

        if (CanDraw()) RaiseFrame(secondsElapsed);

        CheckContext();
    }

    // Shown when this returns: with a frame rather than black
    void SurfaceRedrawNeeded()
    {
        if ((surface == null) || !CanDraw()) return;

        RaiseExposed();

        CheckContext();
    }

    bool CanDraw() => !HasContext || !context!.IsLost;

    void CheckContext()
    {
        if (CanDraw() || contextLostReported) return;

        contextLostReported = true;

        PauseFrames();

        if (ContextLost != null)
            ContextLost();
        else
            (view.Context as Activity)?.Recreate();
    }

    class FrameCallback(AndroidWindow window) : Java.Lang.Object, Choreographer.IFrameCallback
    {
        public void DoFrame(long frameTimeNanos) => window.DoFrame(frameTimeNanos);
    }

    // ---- the screen ---------------------------------------------------------------------

    public override bool IsFullscreen => fullscreen;

    /// <summary>
    /// Hides the system's bars, or shows them again. While they're hidden, a swipe from the screen's edge shows them for a moment.
    /// </summary>
    public override bool SetFullscreen(bool fullscreen)
    {
        this.fullscreen = fullscreen;

        ApplyFullscreen();

        return fullscreen;
    }

    void ApplyFullscreen()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Null until the view is in a window (AttachedToWindow)
            IWindowInsetsController? controller = view.WindowInsetsController;

            if (controller == null) return;

            if (fullscreen)
            {
                controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                controller.Hide(WindowInsets.Type.SystemBars());
            }
            else
            {
                controller.Show(WindowInsets.Type.SystemBars());
            }
        }
        else
        {
#pragma warning disable CA1422 // What there is before Android 11
            SystemUiFlags flags = SystemUiFlags.Visible;

            if (fullscreen)
            {
                flags = SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation |
                    SystemUiFlags.LayoutStable | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation;
            }

            view.SystemUiFlags = flags;
#pragma warning restore CA1422
        }
    }

    public override (float Left, float Top, float Right, float Bottom) SafeInsets => safeInsets;

    // The display's density, and the edges to keep clear of
    void UpdateScreen()
    {
        double density = view.Resources!.DisplayMetrics!.Density;

        if (density != scale)
        {
            scale = density;

            RaiseScaleChanged(density);
        }

        if (lastInsets == null) return;

        var insets = GetSafeInsets(lastInsets);

        if (insets == safeInsets) return;

        safeInsets = insets;

        RaiseSafeInsetsChanged();
    }

    // The camera's cutout, any system bars showing, and the rounded corners. The corners are cleared along the screen's long side (top
    // and bottom in portrait), each by its radius, so the short side keeps its whole width (what is inset by a radius along one edge
    // lies inside the corner's arc). None before Android 12.
    (float Left, float Top, float Right, float Bottom) GetSafeInsets(WindowInsets insets)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return default;

        Insets cutout = insets.GetInsets(WindowInsets.Type.DisplayCutout() | WindowInsets.Type.SystemBars());

        float left = cutout.Left;
        float top = cutout.Top;
        float right = cutout.Right;
        float bottom = cutout.Bottom;

        float topLeft = CornerRadius(insets, RoundedCornerPosition.TopLeft);
        float topRight = CornerRadius(insets, RoundedCornerPosition.TopRight);
        float bottomLeft = CornerRadius(insets, RoundedCornerPosition.BottomLeft);
        float bottomRight = CornerRadius(insets, RoundedCornerPosition.BottomRight);

        if (view.Height >= view.Width)
        {
            top = Math.Max(top, Math.Max(topLeft, topRight));
            bottom = Math.Max(bottom, Math.Max(bottomLeft, bottomRight));
        }
        else
        {
            left = Math.Max(left, Math.Max(topLeft, bottomLeft));
            right = Math.Max(right, Math.Max(topRight, bottomRight));
        }

        return (left, top, right, bottom);
    }

    static float CornerRadius(WindowInsets insets, RoundedCornerPosition position)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return 0;

        return insets.GetRoundedCorner((int)position)?.Radius ?? 0;
    }

    // ---- input --------------------------------------------------------------------------

    bool Send(in WindowInputEvent inputEvent) => SendInput(inputEvent);

    bool SendKey(WindowInputEventType type, Keycode keyCode, KeyEvent? e)
    {
        int key = AndroidKeys.ToVirtualKey(keyCode);

        if (key == 0) return false;

        return Send(new WindowInputEvent { Type = type, Key = key, Modifiers = GetModifiers(e) });
    }

    static KeyModifiers GetModifiers(KeyEvent? e)
    {
        KeyModifiers modifiers = KeyModifiers.None;

        if (e == null) return modifiers;

        if (e.IsShiftPressed) modifiers |= KeyModifiers.Shift;
        if (e.IsCtrlPressed) modifiers |= KeyModifiers.Control;
        if (e.IsAltPressed) modifiers |= KeyModifiers.Alt;
        if (e.IsMetaPressed) modifiers |= KeyModifiers.Meta;

        return modifiers;
    }

    // An event for each finger the motion is about
    void SendMotion(MotionEvent e)
    {
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
            case MotionEventActions.PointerDown:
                SendTouch(e, e.ActionIndex, WindowInputEventType.TouchDown);
                break;

            case MotionEventActions.Move:
                for (int i = 0; i < e.PointerCount; i++)
                    SendTouch(e, i, WindowInputEventType.TouchMove);

                break;

            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
                SendTouch(e, e.ActionIndex, WindowInputEventType.TouchUp);
                break;

            case MotionEventActions.Cancel:
                for (int i = 0; i < e.PointerCount; i++)
                    SendTouch(e, i, WindowInputEventType.TouchCancel);

                break;
        }
    }

    // Android counts fingers from 0
    void SendTouch(MotionEvent e, int index, WindowInputEventType type) =>
        SendTouch(new WindowInputEvent { Type = type, TouchId = e.GetPointerId(index) + 1, X = (int)e.GetX(index), Y = (int)e.GetY(index) });

    void SendTouch(in WindowInputEvent touch)
    {
        int id = touch.TouchId;

        touchesDown.RemoveAll(down => down.TouchId == id);

        if ((touch.Type == WindowInputEventType.TouchDown) || (touch.Type == WindowInputEventType.TouchMove)) touchesDown.Add(touch);

        Send(touch);
    }

    // ---- what Android calls -------------------------------------------------------------

    class WindowView(Context context, AndroidWindow window) : SurfaceView(context), ISurfaceHolderCallback2
    {
        public void SurfaceCreated(ISurfaceHolder holder) => window.SurfaceCreated(holder.Surface!);

        public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height) => window.SurfaceChanged(width, height);

        public void SurfaceRedrawNeeded(ISurfaceHolder holder) => window.SurfaceRedrawNeeded();

        public void SurfaceDestroyed(ISurfaceHolder holder) => window.SurfaceDestroyed();

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();

            if (window.fullscreen) window.ApplyFullscreen();

            RequestFocus();
            RequestApplyInsets();
        }

        public override void OnWindowFocusChanged(bool hasWindowFocus)
        {
            base.OnWindowFocusChanged(hasWindowFocus);

            // A dialog over the app brings the bars back
            if (hasWindowFocus && window.fullscreen) window.ApplyFullscreen();

            window.Send(new WindowInputEvent { Type = hasWindowFocus ? WindowInputEventType.FocusGained : WindowInputEventType.FocusLost });
        }

        public override WindowInsets? OnApplyWindowInsets(WindowInsets? insets)
        {
            window.lastInsets = insets;

            if (!window.disposed) window.UpdateScreen();

            return base.OnApplyWindowInsets(insets);
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e != null) window.SendMotion(e);

            return true;
        }

        public override bool OnKeyDown([GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
            window.SendKey(WindowInputEventType.KeyDown, keyCode, e) || base.OnKeyDown(keyCode, e);

        public override bool OnKeyUp([GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
            window.SendKey(WindowInputEventType.KeyUp, keyCode, e) || base.OnKeyUp(keyCode, e);
    }
}
