using System;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;

namespace UILayout
{
    /// <summary>
    /// An Android view showing a GpuLayout: LayoutWindow's counterpart on Android, usually an activity's whole
    /// content (Activity.SetContentView).
    ///
    /// - Everything runs on Android's UI thread, as everything runs on the window's thread on the desktop: input, updates,
    ///   drawing, and the app's code they call. So the app must not block there (on a network connection, for example).
    /// - Sizes are layout units: the view's pixels follow the display's density (1 = 160 dpi).
    /// - The layout is updated and drawn once per display frame while the view has a surface: not while the app is in the
    ///   background. What it holds (elements, images) stays meanwhile. Set the <see cref="Host"/>'s
    ///   <see cref="GpuHost.RedrawOnlyWhenDirty"/> to draw only when something changed.
    /// - The layout keeps clear of the system's bars, the camera's cutout and the screen's rounded corners
    ///   (<see cref="GpuLayout.SafeInsets"/>).
    ///
    /// One per process: a UILayout layout is the process's (Layout.Current).
    /// </summary>
    public class LayoutView : SurfaceView, ISurfaceHolderCallback2, Choreographer.IFrameCallback
    {
        // Frames drawn after a new size, changed or not. The first can still get a buffer of the old size (the driver may have
        // taken it before), which would stay on the screen with GpuHost.RedrawOnlyWhenDirty.
        const int FramesAfterResize = 3;

        readonly EglContext context;
        GpuHost host;
        bool running, fullscreen, contextLostReported;
        long lastFrameNanos;
        int framesToRedraw;
        WindowInsets lastInsets;

        /// <summary>
        /// Creates the view with <paramref name="layout"/> attached: once this returns, the layout can load images and build
        /// its elements (for example its RootUIElement), and not before: elements take the theme's images and fonts, which
        /// load here.
        /// </summary>
        /// <param name="context">The activity.</param>
        /// <param name="layout">The layout drawn in the view.</param>
        public LayoutView(Context context, GpuLayout layout)
            : base(context)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            var metrics = context.Resources.DisplayMetrics;

            // First, so its images load at that density
            layout.DisplayScale = metrics.Density;

            this.context = new EglContext();

            GpuDevice device = new GpuDevice(this.context);

            try
            {
                // The screen's size until the view has its own
                host = new GpuHost(device, metrics.WidthPixels, metrics.HeightPixels, vsync: true) { TextDialogContext = context };

                // No mouse, so nothing is under it
                host.MouseLeave();

                host.SetLayout(layout);
            }
            catch
            {
                device.Dispose();

                throw;
            }

            Focusable = true;
            FocusableInTouchMode = true;

            Holder.AddCallback(this);
        }

        /// <summary>The layout drawn in the view.</summary>
        public new GpuLayout Layout { get; }

        /// <summary>The host drawing the layout (its Device, ClearColor).</summary>
        public GpuHost Host => host;

        /// <summary>
        /// The system took the graphics context, and with it every image: the view can't draw any more, and has to be replaced
        /// by a new one with a new layout. Rare. Without a handler the activity is recreated.
        /// </summary>
        public event Action ContextLost;

        /// <summary>
        /// Hides the system's bars, or shows them again. While they're hidden, a swipe from the screen's edge shows them for a
        /// moment.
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
                IWindowInsetsController controller = WindowInsetsController;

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

                SystemUiFlags = flags;
#pragma warning restore CA1422
            }
        }

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();

            if (fullscreen) ApplyFullscreen();

            RequestFocus();
            RequestApplyInsets();
        }

        public override void OnWindowFocusChanged(bool hasWindowFocus)
        {
            base.OnWindowFocusChanged(hasWindowFocus);

            // A dialog over the app brings the bars back
            if (hasWindowFocus && fullscreen) ApplyFullscreen();

            // Releases go elsewhere now
            if (!hasWindowFocus) host?.ReleaseAllKeys();
        }

        // ---- the surface ----------------------------------------------------------------

        public void SurfaceCreated(ISurfaceHolder holder)
        {
            if (host == null) return;

            context.SetSurface(holder.Surface);

            host.Device.SetVsync(true);
        }

        public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height)
        {
            if (host == null) return;

            host.Resize(width, height);

            framesToRedraw = FramesAfterResize;

            UpdateScreen();

            StartFrames();
        }

        // Shown when this returns: with a frame rather than black
        public void SurfaceRedrawNeeded(ISurfaceHolder holder)
        {
            if ((host == null) || !context.HasSurface) return;

            host.Redraw();

            Tick(0);
        }

        // Nothing may draw into it once this returns
        public void SurfaceDestroyed(ISurfaceHolder holder)
        {
            StopFrames();

            if (host == null) return;

            host.ReleaseAllInput();

            context.ClearSurface();
        }

        // ---- frames ---------------------------------------------------------------------

        void StartFrames()
        {
            if (running) return;

            running = true;
            lastFrameNanos = 0;

            Choreographer.Instance.PostFrameCallback(this);
        }

        void StopFrames()
        {
            running = false;

            Choreographer.Instance.RemoveFrameCallback(this);
        }

        public void DoFrame(long frameTimeNanos)
        {
            if (!running) return;

            float secondsElapsed = (lastFrameNanos == 0) ? 0 : (float)((frameTimeNanos - lastFrameNanos) / 1e9);

            lastFrameNanos = frameTimeNanos;

            // Before the tick: it can end this (the app closes the view)
            Choreographer.Instance.PostFrameCallback(this);

            if (framesToRedraw > 0)
            {
                framesToRedraw--;

                host.Redraw();
            }

            Tick(secondsElapsed);
        }

        void Tick(float secondsElapsed)
        {
            if (!context.IsLost) host.Tick(secondsElapsed);

            if (!context.IsLost || contextLostReported) return;

            contextLostReported = true;

            StopFrames();

            if (ContextLost != null)
                ContextLost();
            else
                (Context as Activity)?.Recreate();
        }

        // ---- the screen -----------------------------------------------------------------

        // The display's density, and the edges to keep clear of
        void UpdateScreen()
        {
            float density = Context.Resources.DisplayMetrics.Density;

            if (density != Layout.DisplayScale)
            {
                Layout.DisplayScale = density;

                Layout.UpdateLayout();
            }

            if (lastInsets == null) return;

            LayoutPadding current = Layout.SafeInsets;
            LayoutPadding safe = SafeInsetsFrom(lastInsets, Width, Height);

            if ((safe.Left == current.Left) && (safe.Top == current.Top) && (safe.Right == current.Right) && (safe.Bottom == current.Bottom))
                return;

            Layout.SafeInsets = safe;

            Layout.UpdateLayout();
        }

        public override WindowInsets OnApplyWindowInsets(WindowInsets insets)
        {
            lastInsets = insets;

            if (host != null) UpdateScreen();

            return base.OnApplyWindowInsets(insets);
        }

        // The cutout and any system bars showing, and the rounded corners: cleared along the screen's long side (top
        // and bottom in portrait), each by its corner's radius, so the short side keeps its whole width (a layout
        // inset by a radius along one edge lies inside the corner's arc)
        static LayoutPadding SafeInsetsFrom(WindowInsets insets, int width, int height)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return new LayoutPadding(0);

            Insets cutout = insets.GetInsets(WindowInsets.Type.DisplayCutout() | WindowInsets.Type.SystemBars());

            float left = cutout.Left;
            float top = cutout.Top;
            float right = cutout.Right;
            float bottom = cutout.Bottom;

            float topLeft = CornerRadius(insets, RoundedCornerPosition.TopLeft);
            float topRight = CornerRadius(insets, RoundedCornerPosition.TopRight);
            float bottomLeft = CornerRadius(insets, RoundedCornerPosition.BottomLeft);
            float bottomRight = CornerRadius(insets, RoundedCornerPosition.BottomRight);

            if (height >= width)
            {
                top = Math.Max(top, Math.Max(topLeft, topRight));
                bottom = Math.Max(bottom, Math.Max(bottomLeft, bottomRight));
            }
            else
            {
                left = Math.Max(left, Math.Max(topLeft, bottomLeft));
                right = Math.Max(right, Math.Max(topRight, bottomRight));
            }

            return new LayoutPadding(left, top, right, bottom);
        }

        static float CornerRadius(WindowInsets insets, RoundedCornerPosition position)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return 0;

            return insets.GetRoundedCorner((int)position)?.Radius ?? 0;
        }

        // ---- input ----------------------------------------------------------------------

        public override bool OnTouchEvent(MotionEvent e)
        {
            if (host == null) return false;

            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                case MotionEventActions.PointerDown:
                    PassTouch(e, e.ActionIndex, ETouchState.Pressed);
                    break;

                case MotionEventActions.Move:
                    for (int i = 0; i < e.PointerCount; i++)
                        PassTouch(e, i, ETouchState.Moved);

                    break;

                case MotionEventActions.Up:
                case MotionEventActions.PointerUp:
                    PassTouch(e, e.ActionIndex, ETouchState.Released);
                    break;

                // The system took it over (its own gesture)
                case MotionEventActions.Cancel:
                    for (int i = 0; i < e.PointerCount; i++)
                        PassTouch(e, i, ETouchState.Invalid);

                    break;
            }

            return true;
        }

        // Android counts pointers from 0, which is the mouse's touch
        void PassTouch(MotionEvent e, int index, ETouchState state) =>
            host.TouchInput(e.GetPointerId(index) + 1, state, e.GetX(index), e.GetY(index));

        // A keyboard's keys, or a pedal's that acts as one. The rest (Back, the volume) stays the system's.
        public override bool OnKeyDown([GeneratedEnum] Keycode keyCode, KeyEvent e) => PassKey(keyCode, true) || base.OnKeyDown(keyCode, e);

        public override bool OnKeyUp([GeneratedEnum] Keycode keyCode, KeyEvent e) => PassKey(keyCode, false) || base.OnKeyUp(keyCode, e);

        bool PassKey(Keycode keyCode, bool down)
        {
            InputKey key = ToInputKey(keyCode);

            if ((host == null) || (key == InputKey.None)) return false;

            host.Key(key, down);

            return true;
        }

        static InputKey ToInputKey(Keycode keyCode)
        {
            if ((keyCode >= Keycode.Num0) && (keyCode <= Keycode.Num9)) return InputKey.D0 + (keyCode - Keycode.Num0);
            if ((keyCode >= Keycode.A) && (keyCode <= Keycode.Z)) return InputKey.A + (keyCode - Keycode.A);
            if ((keyCode >= Keycode.F1) && (keyCode <= Keycode.F12)) return InputKey.F1 + (keyCode - Keycode.F1);

            switch (keyCode)
            {
                case Keycode.DpadLeft: return InputKey.Left;
                case Keycode.DpadUp: return InputKey.Up;
                case Keycode.DpadRight: return InputKey.Right;
                case Keycode.DpadDown: return InputKey.Down;
                case Keycode.PageUp: return InputKey.PageUp;
                case Keycode.PageDown: return InputKey.PageDown;
                case Keycode.MoveHome: return InputKey.Home;
                case Keycode.MoveEnd: return InputKey.End;
                case Keycode.Enter: return InputKey.Enter;
                case Keycode.Escape: return InputKey.Escape;
                case Keycode.Space: return InputKey.Space;
                case Keycode.Tab: return InputKey.Tab;
                case Keycode.Del: return InputKey.Back;
                case Keycode.ForwardDel: return InputKey.Delete;
                case Keycode.ShiftLeft: return InputKey.LeftShift;
                case Keycode.ShiftRight: return InputKey.RightShift;
                case Keycode.CtrlLeft: return InputKey.LeftControl;
                case Keycode.CtrlRight: return InputKey.RightControl;
                case Keycode.AltLeft: return InputKey.LeftAlt;
                case Keycode.AltRight: return InputKey.RightAlt;
            }

            return InputKey.None;
        }

        // ---- lifetime -------------------------------------------------------------------

        /// <summary>Ends the layout (Layout.Exiting) and frees the graphics. Call from the activity's OnDestroy.</summary>
        public void Close()
        {
            if (host == null) return;

            StopFrames();

            Holder.RemoveCallback(this);

            // Then the device, and its context
            host.Dispose();
            host = null;
        }
    }
}
