using Android.Graphics;
using Android.Views;

namespace UILayout.Windowing;

/// <summary>
/// An app's window on Android, as far as there is one: a view, which the app makes and puts in its activity. This does for it what
/// <see cref="NativeWindow"/> does on the desktop: input events, frames, fullscreen, and the edges to keep clear of.
///
/// The view passes on the calls Android makes to it, each to the method here with the same name (OnTouchEvent, OnKeyDown, OnKeyUp,
/// OnWindowFocusChanged, OnAttachedToWindow). It isn't a base class, as views that draw differently have different ones
/// (SurfaceView for OpenGL, Skia's own). Everything runs on Android's UI thread.
/// </summary>
public class AndroidWindow
{
    readonly View view;
    readonly FrameCallback frameCallback;
    bool fullscreen, running;
    long lastFrameNanos;

    /// <summary>Also lets the view have the keyboard focus, without which it gets no keys.</summary>
    public AndroidWindow(View view)
    {
        ArgumentNullException.ThrowIfNull(view);

        this.view = view;

        frameCallback = new FrameCallback(this);

        view.Focusable = true;
        view.FocusableInTouchMode = true;

        // Otherwise a TV tints the whole view, as the focused one
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) view.DefaultFocusHighlightEnabled = false;
    }

    /// <summary>
    /// Gets the input events: touches, keys and the focus. A key it returns false for goes on to the activity and the system, which
    /// is how Android's Back leaves an app that has no use for it.
    /// </summary>
    public WindowInputHandler? Input { get; set; }

    /// <summary>
    /// Called once per display frame between <see cref="StartFrames"/> and <see cref="StopFrames"/>, with the seconds since the last
    /// one (0 for the first).
    /// </summary>
    public Action<float>? Frame { get; set; }

    // ---- frames -------------------------------------------------------------------------

    public void StartFrames()
    {
        if (running) return;

        running = true;
        lastFrameNanos = 0;

        Choreographer.Instance?.PostFrameCallback(frameCallback);
    }

    public void StopFrames()
    {
        running = false;

        Choreographer.Instance?.RemoveFrameCallback(frameCallback);
    }

    void DoFrame(long frameTimeNanos)
    {
        if (!running) return;

        float secondsElapsed = (lastFrameNanos == 0) ? 0 : (float)((frameTimeNanos - lastFrameNanos) / 1e9);

        lastFrameNanos = frameTimeNanos;

        // First, as the handler can stop the frames (the app closes the view)
        Choreographer.Instance?.PostFrameCallback(frameCallback);

        Frame?.Invoke(secondsElapsed);
    }

    class FrameCallback(AndroidWindow window) : Java.Lang.Object, Choreographer.IFrameCallback
    {
        public void DoFrame(long frameTimeNanos) => window.DoFrame(frameTimeNanos);
    }

    // ---- the screen ---------------------------------------------------------------------

    /// <summary>
    /// Hides the system's bars, or shows them again. While they're hidden, a swipe from the screen's edge shows them for a moment.
    /// </summary>
    public void SetFullscreen(bool fullscreen)
    {
        this.fullscreen = fullscreen;

        ApplyFullscreen();
    }

    void ApplyFullscreen()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Null until the view is in a window (OnAttachedToWindow)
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

    /// <summary>
    /// The edges to keep clear of, in pixels: the camera's cutout, any system bars showing, and the rounded corners. The corners are
    /// cleared along the screen's long side (top and bottom in portrait), each by its radius, so the short side keeps its whole width
    /// (what is inset by a radius along one edge lies inside the corner's arc). None before Android 12.
    /// </summary>
    /// <param name="insets">From the view's OnApplyWindowInsets.</param>
    public (float Left, float Top, float Right, float Bottom) GetSafeInsets(WindowInsets insets)
    {
        ArgumentNullException.ThrowIfNull(insets);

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

    // ---- what Android calls the view with -----------------------------------------------

    public void OnAttachedToWindow()
    {
        if (fullscreen) ApplyFullscreen();

        view.RequestFocus();
        view.RequestApplyInsets();
    }

    public void OnWindowFocusChanged(bool hasWindowFocus)
    {
        // A dialog over the app brings the bars back
        if (hasWindowFocus && fullscreen) ApplyFullscreen();

        Send(new WindowInputEvent { Type = hasWindowFocus ? WindowInputEventType.FocusGained : WindowInputEventType.FocusLost });
    }

    /// <summary>Returns whether the key was used. If not, the view has its base class handle it.</summary>
    public bool OnKeyDown(Keycode keyCode, KeyEvent? e) => SendKey(WindowInputEventType.KeyDown, keyCode, e);

    /// <summary>Returns whether the key was used. If not, the view has its base class handle it.</summary>
    public bool OnKeyUp(Keycode keyCode, KeyEvent? e) => SendKey(WindowInputEventType.KeyUp, keyCode, e);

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

    /// <summary>Sends an event for each finger the motion is about.</summary>
    public bool OnTouchEvent(MotionEvent? e)
    {
        if ((e == null) || (Input == null)) return false;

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

        return true;
    }

    // Android counts fingers from 0
    void SendTouch(MotionEvent e, int index, WindowInputEventType type) =>
        Send(new WindowInputEvent { Type = type, TouchId = e.GetPointerId(index) + 1, X = (int)e.GetX(index), Y = (int)e.GetY(index) });

    bool Send(in WindowInputEvent inputEvent) => Input?.Invoke(inputEvent) ?? false;
}
