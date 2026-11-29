using System;
using Microsoft.Xna.Framework.Input;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An app's window: a top-level native window (UILayout.Windowing) with a MonoGameLayout drawn into it by the
    /// embedded backend's MonoGameHost, and the loop that runs it. Plugin editors get their windows from the plugin
    /// host instead; this is the same backend in a window of the app's own.
    ///
    /// - Sizes are layout units: the window's pixels follow its monitor's display scale, and a window moved to a monitor
    ///   with another scale keeps its size in units.
    /// - Input is passed to the layout as plugin editors get it: mouse, wheel, keys (virtual-key codes), typed text.
    /// - The layout is updated and drawn about 60 times a second, on the thread that runs <see cref="Run"/> (the thread
    ///   that created the window).
    ///
    /// One per process: a UILayout layout is the process's (Layout.Current).
    /// </summary>
    public class LayoutWindow : IDisposable
    {
        static readonly TimeSpan FrameInterval = TimeSpan.FromSeconds(1 / 60.0);

        readonly NativeWindow window;
        MonoGameHost host;
        double scale;
        bool mouseVisible = true;

        /// <summary>
        /// Creates the window, hidden until <see cref="Run"/>, with <paramref name="layout"/> attached: once this
        /// returns, the layout can load images and build its elements (for example its RootUIElement).
        /// </summary>
        /// <param name="title">The window's title.</param>
        /// <param name="width">The client area's width, in layout units.</param>
        /// <param name="height">The client area's height, in layout units.</param>
        /// <param name="layout">The layout drawn in the window.</param>
        /// <param name="resizable">Whether the user can resize the window.</param>
        public LayoutWindow(string title, int width, int height, MonoGameLayout layout, bool resizable = true)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            window = NativeWindow.CreateTopLevel(title, Math.Max(width, 1), Math.Max(height, 1), resizable);

            try
            {
                scale = window.Scale;

                window.SetClientSize(Pixels(width), Pixels(height));

                host = new MonoGameHost(window.Handle, window.ClientWidth, window.ClientHeight);

                layout.DisplayScale = (float)scale;

                host.SetLayout(layout);

                // An app's own process: the native file dialogs (GTK on Linux), as the Skia window has. The embedded
                // host turns them off on Linux for plugin editors, which run in the DAW's process.
                layout.UseExternalFileDialogs = false;
            }
            catch
            {
                host?.Dispose();
                window.Dispose();

                throw;
            }

            window.KeepControl(); // after SDL wrapped the window

            window.Resized += host.Resize;
            window.ScaleChanged += ScaleChanged;
            window.Input += OnInput;
            window.CloseRequested += OnCloseRequested;
            window.Closed += WindowLoop.Quit;
        }

        /// <summary>The layout drawn in the window.</summary>
        public MonoGameLayout Layout { get; }

        /// <summary>The embedded backend's host drawing the layout (its GraphicsDevice, Content, ClearColor).</summary>
        public MonoGameHost Host => host;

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

        /// <summary>Resizes the client area (layout units).</summary>
        public void SetSize(int width, int height)
        {
            window.SetClientSize(Pixels(width), Pixels(height));
        }

        /// <summary>Sizes the client area to the room the layout's root element needs. Call once the root element is
        /// set.</summary>
        public void ResizeToLayout()
        {
            if (Layout.RootUIElement == null) return;

            Layout.RootUIElement.GetSize(out float width, out float height);

            // At the layout's own scale (its zoom), as it draws
            window.SetClientSize(Math.Max(1, (int)Math.Round(width * Layout.TotalScale)),
                Math.Max(1, (int)Math.Round(height * Layout.TotalScale)));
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
                // A frame drawn before the window shows, and one as it shows: otherwise it shows its blank background
                // until the first tick
                Tick(0);

                window.Show();

                Tick(0);

                window.Focus();

                try
                {
                    WindowLoop.Run();
                }
                finally
                {
                    CloseHost();
                }
            }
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

        void Tick(double secondsElapsed)
        {
            host?.Tick((float)secondsElapsed);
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
        // layout units (a top-level window keeps its pixels).
        void ScaleChanged(double newScale)
        {
            if (newScale == scale) return;

            double units = window.ClientWidth / PixelScale;
            double unitsHigh = window.ClientHeight / PixelScale;

            scale = newScale;

            Layout.DisplayScale = (float)scale;

            if (!window.IsFullscreen)
                window.SetClientSize(Pixels(units), Pixels(unitsHigh));

            Layout.UpdateLayout();
        }

        // Window pixels per layout unit: the display scale snapped as the layout snaps it, so the window fits what's
        // drawn
        double PixelScale => global::UILayout.Layout.SnapScale((float)scale);

        int Pixels(double units) => Math.Max(1, (int)Math.Round(units * PixelScale));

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
                    host.MouseButton((int)e.Button, e.Type == WindowInputEventType.MouseDown, e.X, e.Y);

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
                    // Virtual-key codes are MonoGame's Keys values
                    host.Key((Keys)e.Key, e.Type == WindowInputEventType.KeyDown);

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
