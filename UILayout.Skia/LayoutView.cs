using System;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Shows a SkiaLayout in a window the app was given or made itself, with touches and keys for input: on Android, UILayout.Windowing's
    /// AndroidWindow, whose view the activity shows. (On the desktop, LayoutWindow makes a window, and has the mouse.) Skia draws on the
    /// CPU, and only what changed.
    ///
    /// - Sizes are layout units: the window's pixels follow its display's scale, snapped by the layout to an image density.
    /// - The layout is updated with the window's frames, on its thread, and drawn when something is dirty.
    ///
    /// One per process: a UILayout layout is the process's (Layout.Current).
    /// </summary>
    public class LayoutView
    {
        readonly LayoutPainter painter;
        // The scale drawn at (the layout's TotalScale, when last applied)
        double scale;
        bool closed;

        /// <summary>
        /// Attaches <paramref name="layout"/> to the window: once this returns, the layout can build its elements (for example its
        /// RootUIElement), and not before: elements take the theme's images and fonts, which load here.
        /// </summary>
        /// <param name="window">The window. The view closes it with itself.</param>
        /// <param name="layout">The layout drawn in it.</param>
        public LayoutView(WindowSurface window, SkiaLayout layout)
        {
            Window = window ?? throw new ArgumentNullException(nameof(window));
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            // The layout snaps it (with its own zoom) to an image density; then its images load at that density
            layout.DisplayScale = (float)window.Scale;

            layout.LoadImages();

            scale = layout.TotalScale;

            painter = new LayoutPainter(window, layout);

            painter.SetSize(window.ClientWidth, window.ClientHeight, scale);

            window.Resized += OnResized;
            window.ScaleChanged += OnScaleChanged;
            window.Exposed += Redraw;
            window.InputTarget = layout.InputManager;
            window.Frame += HandleFrame;

            window.StartFrames();
        }

        /// <summary>The layout drawn in the window.</summary>
        public SkiaLayout Layout { get; }

        public WindowSurface Window { get; }

        /// <summary>What shows where the layout draws nothing (black by default).</summary>
        public UIColor ClearColor { get; set; } = UIColor.Black;

        /// <summary>Ends the layout (Layout.Exiting), and closes the window. On Android, call it from the activity's OnDestroy.</summary>
        public void Close()
        {
            if (closed) return;

            closed = true;

            Window.Resized -= OnResized;
            Window.ScaleChanged -= OnScaleChanged;
            Window.Exposed -= Redraw;
            Window.InputTarget = null;
            Window.Frame -= HandleFrame;

            Window.StopFrames();

            Layout.Exiting();

            Layout.GraphicsContext.Canvas = null;

            Window.Dispose();

            painter.Dispose();
        }

        void HandleFrame(double secondsElapsed)
        {
            // The app changed its zoom (Layout.Scale): the layout gets new bounds in units
            if (Layout.TotalScale != scale) ApplyScale();

            Layout.Update((float)secondsElapsed);

            // The update closed the view (an exit button, for example)
            if (closed) return;

            painter.Render(ClearColor);
        }

        void ApplyScale()
        {
            scale = Layout.TotalScale;

            painter.SetSize(Window.ClientWidth, Window.ClientHeight, scale);
        }

        void OnScaleChanged(double newScale)
        {
            Layout.DisplayScale = (float)newScale;

            if (Layout.TotalScale != scale) ApplyScale();
        }

        void OnResized(int width, int height)
        {
            if ((width <= 0) || (height <= 0) || painter.HasSize(width, height)) return;

            painter.SetSize(width, height, scale);
        }

        // All of it again, at once: the window has something new to draw into
        void Redraw()
        {
            Layout.AddDirtyRect(Layout.Bounds);

            painter.Render(ClearColor);
        }
    }
}
