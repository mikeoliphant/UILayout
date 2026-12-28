using System;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An app's window: a top-level native window (UILayout.Windowing) with a GpuLayout drawn into it by a
    /// GpuHost, and the loop that runs it. Plugin editors get their windows from the plugin host instead; this is the same
    /// backend in a window of the app's own.
    ///
    /// - Sizes are layout units: the window's pixels follow its monitor's display scale, and a window moved to a monitor
    ///   with another scale keeps its size in units.
    /// - Input is passed to the layout as plugin editors get it: mouse, wheel, keys (virtual-key codes), typed text.
    /// - The layout is updated and drawn about 60 times a second, on the thread that runs <see cref="Run"/> (the thread
    ///   that created the window). Set the <see cref="Host"/>'s <see cref="GpuHost.RedrawOnlyWhenDirty"/> to draw only when
    ///   something changed.
    ///
    /// One per process: a UILayout layout is the process's (Layout.Current).
    /// </summary>
    public class LayoutWindow : IDisposable
    {
        static readonly TimeSpan FrameInterval = TimeSpan.FromSeconds(1 / 60.0);

        readonly NativeWindow window;
        GpuHost host;
        double scale;

        // The layout's TotalScale at the last tick: when it changes, the window keeps its size in units
        float lastTotalScale;
        bool mouseVisible = true;

        /// <summary>
        /// Creates the window, hidden until <see cref="Run"/>, with <paramref name="layout"/> attached: once this
        /// returns, the layout can load images and build its elements (for example its RootUIElement), and not
        /// before: elements take the theme's images and fonts, which load here.
        /// </summary>
        /// <param name="title">The window's title.</param>
        /// <param name="width">The client area's width, in layout units.</param>
        /// <param name="height">The client area's height, in layout units.</param>
        /// <param name="layout">The layout drawn in the window.</param>
        /// <param name="resizable">Whether the user can resize the window.</param>
        public LayoutWindow(string title, int width, int height, GpuLayout layout, bool resizable = true)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            window = NativeWindow.CreateTopLevel(title, Math.Max(width, 1), Math.Max(height, 1), resizable);

            try
            {
                scale = window.Scale;

                // First, so the window is sized at the layout's scale and its images load at that density
                layout.DisplayScale = (float)scale;

                SetClientSize(Pixels(width), Pixels(height));

                host = new GpuHost(window.Handle, window.ClientWidth, window.ClientHeight);

                host.SetLayout(layout);

                lastTotalScale = layout.TotalScale;

                // An app's own process: the native file dialogs (GTK on Linux), as the Skia window has. The
                // host turns them off on Linux for plugin editors, which run in the DAW's process.
                layout.UseExternalFileDialogs = false;
            }
            catch
            {
                host?.Dispose();
                window.Dispose();

                throw;
            }

            // The layout covers it: no flicker of black while it's resized
            window.RemoveBackground();

            window.Resized += host.Resize;
            window.ScaleChanged += ScaleChanged;
            window.Exposed += host.Redraw;
            window.StateChanged += OnStateChanged;
            window.Input += OnInput;
            window.CloseRequested += OnCloseRequested;
            window.Closed += WindowLoop.Quit;
        }

        /// <summary>The layout drawn in the window.</summary>
        public GpuLayout Layout { get; }

        /// <summary>The host drawing the layout (its Device, ClearColor).</summary>
        public GpuHost Host => host;

        /// <summary>The native window, for what this class doesn't offer.</summary>
        public NativeWindow Window => window;

        /// <summary>The user asked to close the window. Return false to keep it open. Without a handler it closes,
        /// and <see cref="Run"/> returns.</summary>
        public event Func<bool> CloseRequested;

        /// <summary>Sets the window's title.</summary>
        public string Title
        {
            set => window.SetTitle(value);
        }

        /// <summary>Whether the mouse cursor shows over the window (true by default).</summary>
        public bool IsMouseVisible
        {
            get => mouseVisible;
            set
            {
                mouseVisible = value;

                window.SetCursorVisible(value);
            }
        }

        public bool IsFullscreen => window.IsFullscreen;

        /// <summary>Covers the window's monitor with the window, or puts it back. Returns whether it's fullscreen now.</summary>
        public bool SetFullscreen(bool fullscreen) => window.SetFullscreen(fullscreen);

        /// <summary>Resizes the client area (layout units), at most to what fits on the work area.</summary>
        public void SetSize(int width, int height)
        {
            SetClientSize(Pixels(width), Pixels(height));
        }

        /// <summary>Sizes the client area to the room the layout's root element needs, at most what fits on the work
        /// area. Call once the root element is set.</summary>
        public void ResizeToLayout()
        {
            if (Layout.RootUIElement == null) return;

            Layout.RootUIElement.GetSize(out float width, out float height);

            SetClientSize(Pixels(width), Pixels(height));
        }

        /// <summary>
        /// The largest client area (layout units) that fits on the work area of the window's monitor (the screen less
        /// the taskbar, docks and panels; see <see cref="NativeWindow.WorkArea"/>) with the window's frame.
        /// </summary>
        public void GetMaxSize(out float width, out float height)
        {
            GetMaxClientSize(out int pixelsWidth, out int pixelsHeight);

            width = pixelsWidth / Layout.TotalScale;
            height = pixelsHeight / Layout.TotalScale;
        }

        /// <summary>
        /// Shows the window and runs it until it's closed. An exception thrown while the layout updates, draws or
        /// handles input ends the loop and is rethrown here.
        /// </summary>
        public void Run()
        {
            if (host == null) throw new InvalidOperationException("The window is closed");

            using (WindowLoop.StartTimer(FrameInterval, Tick))
            {
                try
                {
                    WindowLoop.Run(Start);
                }
                finally
                {
                    CloseHost();
                }
            }
        }

        // The app may close the window in any of these updates
        void Start()
        {
            // A frame drawn before the window shows, and one as it shows: otherwise it shows its blank background
            // until the first tick
            Tick(0);

            if (host == null) return;

            window.Show();

            host?.Redraw();

            Tick(0);

            if (host == null) return;

            window.Focus();
        }

        /// <summary>Closes the window, as its close button does without asking: <see cref="Run"/> returns.</summary>
        public void Close()
        {
            CloseHost();

            window.Dispose();

            WindowLoop.Quit();
        }

        public void Dispose()
        {
            Close();
        }

        // Restored from minimized, the window may have lost what it showed
        void OnStateChanged(WindowState state) => host?.Redraw();

        void Tick(double secondsElapsed)
        {
            // The app changed its zoom (Layout.Scale): the window grows or shrinks with it
            if (Layout.TotalScale != lastTotalScale)
            {
                ResizeForScale(lastTotalScale);

                lastTotalScale = Layout.TotalScale;
            }

            host?.Tick((float)secondsElapsed);
        }

        // The scale changed (from oldScale to the layout's TotalScale): the window keeps its size in layout units, at
        // least the room the root element needs, at most what fits on the work area
        void ResizeForScale(double oldScale)
        {
            if (window.IsFullscreen) return;

            int pixelsWidth = Pixels(window.ClientWidth / oldScale);
            int pixelsHeight = Pixels(window.ClientHeight / oldScale);

            if (Layout.RootUIElement != null)
            {
                Layout.RootUIElement.GetSize(out float width, out float height);

                pixelsWidth = Math.Max(pixelsWidth, Pixels(width));
                pixelsHeight = Math.Max(pixelsHeight, Pixels(height));
            }

            SetClientSize(pixelsWidth, pixelsHeight);
        }

        // At most what fits on the work area
        void SetClientSize(int pixelsWidth, int pixelsHeight)
        {
            GetMaxClientSize(out int maxWidth, out int maxHeight);

            pixelsWidth = Math.Min(pixelsWidth, maxWidth);
            pixelsHeight = Math.Min(pixelsHeight, maxHeight);

            if ((pixelsWidth != window.ClientWidth) || (pixelsHeight != window.ClientHeight))
                window.SetClientSize(pixelsWidth, pixelsHeight);
        }

        // The work area less the window's frame (pixels)
        void GetMaxClientSize(out int width, out int height)
        {
            var area = window.WorkArea;
            var frame = window.FrameInsets;

            width = Math.Max(1, area.Width - frame.Left - frame.Right);
            height = Math.Max(1, area.Height - frame.Top - frame.Bottom);
        }

        bool OnCloseRequested()
        {
            if ((CloseRequested != null) && !CloseRequested())
                return false;

            CloseHost(); // while its window still exists

            return true;
        }

        void CloseHost()
        {
            if (host == null) return;

            // Layout.Exiting, then the graphics device
            host.Dispose();
            host = null;
        }

        // The window moved to a monitor with another scale: the layout draws at it, and the window keeps its size in
        // layout units (a top-level window keeps its pixels, except on macOS).
        void ScaleChanged(double newScale)
        {
            if (newScale == scale) return;

            float oldScale = Layout.TotalScale;

            scale = newScale;

            Layout.DisplayScale = (float)scale;

            if (!window.ResizesWithScale) ResizeForScale(oldScale);

            lastTotalScale = Layout.TotalScale;

            Layout.UpdateLayout();
        }

        // At the scale the layout draws at (the display's and the app's zoom, snapped), so the window fits what's drawn
        int Pixels(double units) => Math.Max(1, (int)Math.Round(units * Layout.TotalScale));

        // As plugin editors' input (AudioPlugSharpUILayout's ApplyInput): the layout polls the host's input state.
        bool OnInput(in WindowInputEvent e)
        {
            if (host == null) return false;

            switch (e.Type)
            {
                case WindowInputEventType.MouseMove:
                    host.MouseMove(e.X, e.Y);

                    return true;

                case WindowInputEventType.MouseDown:
                case WindowInputEventType.MouseUp:
                    host.MouseButton((EMouseButton)e.Button, e.Type == WindowInputEventType.MouseDown, e.X, e.Y);

                    return true;

                case WindowInputEventType.MouseWheel:
                    host.MouseMove(e.X, e.Y);
                    host.MouseWheel(e.WheelDelta);

                    return true;

                case WindowInputEventType.MouseLeave:
                    host.MouseLeave();

                    return false;

                case WindowInputEventType.KeyDown:
                case WindowInputEventType.KeyUp:
                    // Virtual-key codes are InputKey's values
                    host.Key((InputKey)e.Key, e.Type == WindowInputEventType.KeyDown);

                    return false;

                case WindowInputEventType.Text:
                    return TextInput(e.Character);

                case WindowInputEventType.FocusLost:
                    // Keys only: a drag goes on until its button is released
                    host.ReleaseAllKeys();

                    return true;
            }

            return false;
        }

        bool TextInput(int codePoint)
        {
            // No control characters: Backspace and Enter are keys
            if ((codePoint < 0x20) || (codePoint == 0x7F))
                return false;

            if (codePoint <= 0xFFFF)
                return host.TextInput((char)codePoint);

            if (codePoint > 0x10FFFF)
                return false;

            // Outside the BMP: UILayout takes UTF-16 code units
            int v = codePoint - 0x10000;

            bool used = host.TextInput((char)(0xD800 + (v >> 10)));

            return host.TextInput((char)(0xDC00 + (v & 0x3FF))) || used;
        }
    }
}
