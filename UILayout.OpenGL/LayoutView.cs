using System;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Shows a GpuLayout in a window the app was given or made itself, with touches and keys for input: on Android, UILayout.Windowing's
    /// AndroidWindow, whose view the activity shows. (On the desktop, LayoutWindow makes a window, and has the mouse.)
    ///
    /// - Sizes are layout units: the window's pixels follow its display's scale.
    /// - The layout is updated and drawn with the window's frames, on its thread. What it holds (elements, images) stays while there are
    ///   none. Set the <see cref="Host"/>'s <see cref="GpuHost.RedrawOnlyWhenDirty"/> to draw only when something changed.
    /// - The layout keeps clear of the system's bars, the camera's cutout and the screen's rounded corners
    ///   (<see cref="GpuLayout.SafeInsets"/>).
    ///
    /// One per process: a UILayout layout is the process's (Layout.Current).
    /// </summary>
    public class LayoutView
    {
        // Frames drawn after a new size, changed or not. The first can still get a buffer of the old size (Android's driver may have
        // taken it before), which would stay on the screen with GpuHost.RedrawOnlyWhenDirty.
        const int FramesAfterResize = 3;

        GpuHost host;
        int framesToRedraw;

        /// <summary>
        /// Attaches <paramref name="layout"/> to the window: once this returns, the layout can load images and build its elements (for
        /// example its RootUIElement), and not before: elements take the theme's images and fonts, which load here.
        /// </summary>
        /// <param name="window">The window. The view closes it with itself.</param>
        /// <param name="layout">The layout drawn in it.</param>
        public LayoutView(WindowSurface window, GpuLayout layout)
        {
            Window = window ?? throw new ArgumentNullException(nameof(window));
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            // First, so its images load at that density
            layout.DisplayScale = (float)window.Scale;

            GpuDevice device = new GpuDevice(window.CreateGLContext());

            try
            {
                host = new GpuHost(device, window.ClientWidth, window.ClientHeight, vsync: true);

                host.SetLayout(layout);
            }
            catch
            {
                device.Dispose();

                throw;
            }

            UpdateSafeInsets();

            window.Resized += OnResized;
            window.ScaleChanged += OnScaleChanged;
            window.SafeInsetsChanged += UpdateSafeInsets;
            window.Exposed += OnExposed;
            window.InputTarget = layout.InputManager;
            window.Frame += HandleFrame;

            window.StartFrames();
        }

        /// <summary>The layout drawn in the window.</summary>
        public GpuLayout Layout { get; }

        public WindowSurface Window { get; }

        /// <summary>The host drawing the layout (its Device, ClearColor). Null once closed.</summary>
        public GpuHost Host => host;

        /// <summary>Ends the layout (Layout.Exiting), frees the graphics and closes the window. On Android, call it from the activity's
        /// OnDestroy.</summary>
        public void Close()
        {
            if (host == null) return;

            Window.Resized -= OnResized;
            Window.ScaleChanged -= OnScaleChanged;
            Window.SafeInsetsChanged -= UpdateSafeInsets;
            Window.Exposed -= OnExposed;
            Window.InputTarget = null;
            Window.Frame -= HandleFrame;

            Window.StopFrames();

            // Then the device, and its context
            host.Dispose();
            host = null;

            Window.Dispose();
        }

        void HandleFrame(double secondsElapsed)
        {
            if (framesToRedraw > 0)
            {
                framesToRedraw--;

                host.Redraw();
            }

            host.Tick((float)secondsElapsed);
        }

        // At once: the window has something new to draw into
        void OnExposed()
        {
            host.Redraw();

            host.Tick(0);
        }

        void OnResized(int width, int height)
        {
            host.Resize(width, height);

            framesToRedraw = FramesAfterResize;
        }

        void OnScaleChanged(double newScale)
        {
            Layout.DisplayScale = (float)newScale;

            Layout.UpdateLayout();
        }

        void UpdateSafeInsets()
        {
            var insets = Window.SafeInsets;

            Layout.SafeInsets = new LayoutPadding(insets.Left, insets.Top, insets.Right, insets.Bottom);

            Layout.UpdateLayout();
        }
    }
}
