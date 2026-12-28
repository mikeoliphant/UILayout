using System;
using System.Numerics;
using SkiaSharp;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An app's window: a top-level native window (UILayout.Windowing) showing a SkiaLayout, and the loop that runs it.
    /// Skia draws on the CPU into an image of the window's size, and only what changed (the layout's dirty area) is drawn
    /// again and shown.
    ///
    /// - Sizes are layout units: the window's pixels follow its monitor's display scale, and a window moved to a monitor
    ///   with another scale keeps its size in units.
    /// - The mouse (the left button as touches, movement for hover, the wheel), keys and typed text go to the layout.
    /// - The layout is updated about 60 times a second, on the thread that runs <see cref="Run"/> (the thread that
    ///   created the window), and drawn when something is dirty.
    ///
    /// The same as the OpenGL backend's LayoutWindow, for a SkiaLayout. One per process: a UILayout layout is the
    /// process's (Layout.Current).
    /// </summary>
    public unsafe class LayoutWindow : IDisposable
    {
        static readonly TimeSpan FrameInterval = TimeSpan.FromSeconds(1 / 60.0);

        readonly NativeWindow window;
        SKSurface surface;
        byte* pixels;
        int pixelsWidth, pixelsHeight, rowBytes;
        // The scale drawn at (the layout's TotalScale, when last applied)
        double scale;
        bool mouseVisible = true;
        bool isTouching;
        readonly bool[] keysDown = new bool[256];
        bool closed;

        /// <summary>
        /// Creates the window, hidden until <see cref="Run"/>, with <paramref name="layout"/> attached: once this
        /// returns, the layout can build its elements (for example its RootUIElement), and not before: elements take
        /// the theme's images and fonts, which load here.
        /// </summary>
        /// <param name="title">The window's title.</param>
        /// <param name="width">The client area's width, in layout units.</param>
        /// <param name="height">The client area's height, in layout units.</param>
        /// <param name="layout">The layout drawn in the window.</param>
        /// <param name="resizable">Whether the user can resize the window.</param>
        public LayoutWindow(string title, int width, int height, SkiaLayout layout, bool resizable = true)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));

            window = NativeWindow.CreateTopLevel(title, Math.Max(width, 1), Math.Max(height, 1), resizable);

            try
            {
                // The layout snaps it (with its own zoom) to an image density, so images are drawn at their own size;
                // then its images load at that density
                layout.DisplayScale = (float)window.Scale;

                layout.LoadImages();

                scale = layout.TotalScale;

                SetClientSize(Pixels(width), Pixels(height));

                CreateSurface(window.ClientWidth, window.ClientHeight);
            }
            catch
            {
                window.Dispose();

                throw;
            }

            window.Resized += OnResized;
            window.ScaleChanged += ScaleChanged;
            window.Exposed += Redraw;
            window.Input += OnInput;
            window.CloseRequested += OnCloseRequested;
            window.Closed += WindowLoop.Quit;
        }

        /// <summary>The layout drawn in the window.</summary>
        public SkiaLayout Layout { get; }

        /// <summary>The native window, for what this class doesn't offer.</summary>
        public NativeWindow Window => window;

        /// <summary>What shows where the layout draws nothing (black by default).</summary>
        public UIColor ClearColor { get; set; } = UIColor.Black;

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

            width = (float)(pixelsWidth / scale);
            height = (float)(pixelsHeight / scale);
        }

        /// <summary>
        /// Shows the window and runs it until it's closed. An exception thrown while the layout updates, draws or
        /// handles input ends the loop and is rethrown here.
        /// </summary>
        public void Run()
        {
            if (closed) throw new InvalidOperationException("The window is closed");

            using (WindowLoop.StartTimer(FrameInterval, Tick))
            {
                try
                {
                    WindowLoop.Run(Start);
                }
                finally
                {
                    CloseLayout();
                }
            }
        }

        void Start()
        {
            // Drawn before the window shows, and shown as it shows: otherwise it shows a blank window first
            Layout.Update(0);

            // The app closed the window in its first update
            if (closed) return;

            Layout.UpdateLayout();
            Layout.AddDirtyRect(Layout.Bounds);

            Render();

            window.Show();

            Redraw();

            window.Focus();
        }

        /// <summary>Closes the window, as its close button does without asking: <see cref="Run"/> returns.</summary>
        public void Close()
        {
            CloseLayout();

            window.Dispose();

            WindowLoop.Quit();
        }

        public void Dispose()
        {
            Close();
        }

        void Tick(double secondsElapsed)
        {
            if (closed) return;

            // The app changed its zoom (Layout.Scale): the window grows or shrinks with it
            if (Layout.TotalScale != scale)
            {
                double oldScale = scale;

                scale = Layout.TotalScale;

                ResizeForScale(oldScale);

                CreateSurface(window.ClientWidth, window.ClientHeight);
            }

            Layout.Update((float)secondsElapsed);

            // The update closed the window (an exit button, for example)
            if (closed) return;

            Render();
        }

        // All of it again: the window was shown, uncovered or resized
        void Redraw()
        {
            if (closed) return;

            Layout.AddDirtyRect(Layout.Bounds);

            Render();
        }

        // Draws the dirty area and shows it. The canvas is clipped to the dirty area's pixels, so what is drawn and what
        // is shown are the same pixels.
        void Render()
        {
            if (!Layout.HaveDirty) return;

            RectF dirty = Layout.DirtyRect;
            dirty.IntersectWith(Layout.Bounds);

            int left = Math.Clamp((int)Math.Floor(dirty.X * scale), 0, pixelsWidth);
            int top = Math.Clamp((int)Math.Floor(dirty.Y * scale), 0, pixelsHeight);
            int right = Math.Clamp((int)Math.Ceiling(dirty.Right * scale), 0, pixelsWidth);
            int bottom = Math.Clamp((int)Math.Ceiling(dirty.Bottom * scale), 0, pixelsHeight);

            // The elements drawn are the ones in those whole pixels, which are all cleared: an element only in the part
            // of a pixel outside the dirty area (a frame's edge just below it) is drawn again too
            Layout.DirtyRect = new RectF((float)(left / scale), (float)(top / scale), (float)((right - left) / scale),
                (float)((bottom - top) / scale));

            SKCanvas canvas = surface.Canvas;

            canvas.Save();
            canvas.ResetMatrix();
            canvas.ClipRect(new SKRect(left, top, right, bottom));
            canvas.Clear(ClearColor.NativeColor);
            canvas.SetMatrix(SKMatrix.CreateScale((float)scale, (float)scale));

            Layout.GraphicsContext.BeginDraw();
            Layout.Draw();
            Layout.GraphicsContext.EndDraw();

            canvas.Restore();
            canvas.Flush();

            if ((right > left) && (bottom > top))
            {
                window.PresentPixels(new ReadOnlySpan<byte>(pixels, rowBytes * pixelsHeight), pixelsWidth, pixelsHeight,
                    rowBytes, left, top, right - left, bottom - top);
            }
        }

        // The image the layout draws into, the window's size in pixels; the layout's bounds in units
        void CreateSurface(int width, int height)
        {
            width = Math.Max(width, 1);
            height = Math.Max(height, 1);

            surface?.Dispose();

            surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

            // A raster surface's pixels stay where they are for its lifetime
            using (SKPixmap pixmap = surface.PeekPixels())
            {
                pixels = (byte*)pixmap.GetPixels();
                rowBytes = pixmap.RowBytes;
            }

            pixelsWidth = width;
            pixelsHeight = height;

            Layout.GraphicsContext.Canvas = surface.Canvas;

            Layout.SetBounds(new RectF(0, 0, (float)(width / scale), (float)(height / scale)));
            Layout.UpdateLayout();
            Layout.AddDirtyRect(Layout.Bounds);
        }

        void OnResized(int width, int height)
        {
            if (closed || (width <= 0) || (height <= 0)) return; // minimized

            if ((width == pixelsWidth) && (height == pixelsHeight)) return;

            CreateSurface(width, height);

            Render();
        }

        // The window moved to a monitor with another scale: the layout draws at it, and the window keeps its size in
        // layout units (a top-level window keeps its pixels, except on macOS).
        void ScaleChanged(double newScale)
        {
            if (closed) return;

            Layout.DisplayScale = (float)newScale;

            if (Layout.TotalScale == scale) return;

            double oldScale = scale;

            scale = Layout.TotalScale;

            if (!window.ResizesWithScale) ResizeForScale(oldScale);

            CreateSurface(window.ClientWidth, window.ClientHeight);

            Render();
        }

        bool OnCloseRequested()
        {
            if ((CloseRequested != null) && !CloseRequested())
                return false;

            CloseLayout();

            return true;
        }

        void CloseLayout()
        {
            if (closed) return;

            closed = true;

            Layout.Exiting();

            Layout.GraphicsContext.Canvas = null;

            surface?.Dispose();
            surface = null;
            pixels = null;
        }

        // The scale changed (from oldScale to the one drawn at now): the window keeps its size in layout units, at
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

        int Pixels(double units) => Math.Max(1, (int)Math.Round(units * scale));

        Vector2 Position(in WindowInputEvent e) => new Vector2((float)(e.X / scale), (float)(e.Y / scale));

        // The left button is a touch (pressed, moved while held, released); the mouse's position is tracked for hover.
        bool OnInput(in WindowInputEvent e)
        {
            if (closed) return false;

            InputManager input = Layout.InputManager;

            switch (e.Type)
            {
                case WindowInputEventType.MouseMove:
                {
                    Vector2 position = Position(e);

                    input.SetMousePosition(position);

                    if (isTouching)
                        Layout.HandleTouch(new Touch { Position = position, TouchState = ETouchState.Moved });

                    return true;
                }

                case WindowInputEventType.MouseDown:
                case WindowInputEventType.MouseUp:
                {
                    Vector2 position = Position(e);
                    bool isDown = e.Type == WindowInputEventType.MouseDown;

                    input.SetMousePosition(position);
                    input.SetMouseButton((EMouseButton)e.Button, isDown);

                    if (e.Button != MouseButton.Left) return true;

                    isTouching = isDown;

                    Layout.HandleTouch(new Touch
                    {
                        Position = position,
                        TouchState = isDown ? ETouchState.Pressed : ETouchState.Released
                    });

                    return true;
                }

                case WindowInputEventType.MouseWheel:
                    input.SetMousePosition(Position(e));
                    input.AddMouseWheel(e.WheelDelta);

                    return true;

                case WindowInputEventType.MouseLeave:
                    // Off the window: the mouse is over nothing (a drag goes on outside it)
                    if (!input.IsAnyMouseButtonHeld)
                        input.SetMousePosition(new Vector2(float.MinValue, float.MinValue));

                    return false;

                case WindowInputEventType.KeyDown:
                case WindowInputEventType.KeyUp:
                {
                    // Virtual-key codes are InputKey's values. Repeats while a key is held are left out (key mappings
                    // repeat on their own).
                    if ((e.Key <= 0) || (e.Key >= keysDown.Length)) return false;

                    bool down = e.Type == WindowInputEventType.KeyDown;

                    if (keysDown[e.Key] == down) return false;

                    keysDown[e.Key] = down;

                    if (down) input.KeyDown((InputKey)e.Key);
                    else input.KeyUp((InputKey)e.Key);

                    return false;
                }

                case WindowInputEventType.Text:
                    return TextInput(e.Character);

                case WindowInputEventType.FocusLost:
                    // Key releases go elsewhere now: nothing stays held (a drag goes on until its button is released)
                    Array.Clear(keysDown);

                    input.ReleaseAllKeys();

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
                return Layout.HandleTextInput((char)codePoint);

            if (codePoint > 0x10FFFF)
                return false;

            // Outside the BMP: UILayout takes UTF-16 code units
            int v = codePoint - 0x10000;

            bool used = Layout.HandleTextInput((char)(0xD800 + (v >> 10)));

            return Layout.HandleTextInput((char)(0xDC00 + (v & 0x3FF))) || used;
        }
    }
}
