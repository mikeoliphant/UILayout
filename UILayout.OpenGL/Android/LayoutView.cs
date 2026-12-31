using System;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An Android view showing a GpuLayout: LayoutWindow's counterpart on Android, usually an activity's whole
    /// content (Activity.SetContentView). Input, frames and fullscreen come from UILayout.Windowing's AndroidWindow.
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
    public class LayoutView : SurfaceView, ISurfaceHolderCallback2
    {
        // Frames drawn after a new size, changed or not. The first can still get a buffer of the old size (the driver may have
        // taken it before), which would stay on the screen with GpuHost.RedrawOnlyWhenDirty.
        const int FramesAfterResize = 3;

        readonly EglContext context;
        readonly AndroidWindow window;
        GpuHost host;
        bool contextLostReported;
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

            window = new AndroidWindow(this) { Input = HandleInput, Frame = HandleFrame };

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
        public void SetFullscreen(bool fullscreen) => window.SetFullscreen(fullscreen);

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();

            window.OnAttachedToWindow();
        }

        public override void OnWindowFocusChanged(bool hasWindowFocus)
        {
            base.OnWindowFocusChanged(hasWindowFocus);

            window.OnWindowFocusChanged(hasWindowFocus);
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

            window.StartFrames();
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
            window.StopFrames();

            if (host == null) return;

            host.ReleaseAllInput();

            context.ClearSurface();
        }

        // ---- frames ---------------------------------------------------------------------

        void HandleFrame(float secondsElapsed)
        {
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

            window.StopFrames();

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
            var edges = window.GetSafeInsets(lastInsets);
            LayoutPadding safe = new LayoutPadding(edges.Left, edges.Top, edges.Right, edges.Bottom);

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

        // ---- input ----------------------------------------------------------------------

        public override bool OnTouchEvent(MotionEvent e) => window.OnTouchEvent(e);

        public override bool OnKeyDown([GeneratedEnum] Keycode keyCode, KeyEvent e) => window.OnKeyDown(keyCode, e) || base.OnKeyDown(keyCode, e);

        public override bool OnKeyUp([GeneratedEnum] Keycode keyCode, KeyEvent e) => window.OnKeyUp(keyCode, e) || base.OnKeyUp(keyCode, e);

        bool HandleInput(in WindowInputEvent e)
        {
            if (host == null) return false;

            switch (e.Type)
            {
                case WindowInputEventType.TouchDown:
                    host.TouchInput(e.TouchId, ETouchState.Pressed, e.X, e.Y);
                    return true;

                case WindowInputEventType.TouchMove:
                    host.TouchInput(e.TouchId, ETouchState.Moved, e.X, e.Y);
                    return true;

                case WindowInputEventType.TouchUp:
                    host.TouchInput(e.TouchId, ETouchState.Released, e.X, e.Y);
                    return true;

                case WindowInputEventType.TouchCancel:
                    host.TouchInput(e.TouchId, ETouchState.Invalid, e.X, e.Y);
                    return true;

                case WindowInputEventType.KeyDown:
                case WindowInputEventType.KeyUp:
                {
                    // Virtual-key codes are InputKey's values
                    InputKey key = (InputKey)e.Key;

                    // Back leaves the app, and an activity can have its own use for a remote's select key, unless the layout uses them
                    if (((key == InputKey.Select) || (key == InputKey.BrowserBack)) && !Layout.InputManager.IsKeyMapped(key)) return false;

                    host.Key(key, e.Type == WindowInputEventType.KeyDown);

                    return true;
                }

                case WindowInputEventType.FocusLost:
                    // Releases go elsewhere now
                    host.ReleaseAllKeys();
                    return true;
            }

            return false;
        }

        // ---- lifetime -------------------------------------------------------------------

        /// <summary>Ends the layout (Layout.Exiting) and frees the graphics. Call from the activity's OnDestroy.</summary>
        public void Close()
        {
            if (host == null) return;

            window.StopFrames();

            Holder.RemoveCallback(this);

            // Then the device, and its context
            host.Dispose();
            host = null;
        }
    }
}
