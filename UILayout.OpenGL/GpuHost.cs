using System;

namespace UILayout
{
    /// <summary>The mouse as the layout's input reads it, once per update.</summary>
    struct MouseInput
    {
        public int X, Y, Wheel;
        public bool LeftDown;
    }

    /// <summary>
    /// Draws a layout into a native window that someone else owns: a plugin editor's, or <see cref="LayoutWindow"/>'s. The owner
    /// says when to draw (<see cref="Tick"/>), and passes on the window's size and input.
    ///
    /// It belongs to the thread that makes it, and can move to another (<see cref="ReleaseFromCurrentThread"/>,
    /// <see cref="BindToCurrentThread"/>), except on macOS. Several hosts can share a thread.
    /// </summary>
    public class GpuHost : IDisposable
    {
        /// <summary>Key codes are below this.</summary>
        internal const int KeyCount = 256;

        bool sizeChanged;

        // Input since the last update, read by InputManager
        int mouseX, mouseY, wheel;
        bool leftDown, leftSeen, leftReleasePending, middleDown, rightDown;
        readonly bool[] keysDown = new bool[KeyCount];

        /// <param name="nativeWindow">The window to draw into (HWND, X11 Window, NSView).</param>
        /// <param name="width">Its width in window pixels.</param>
        /// <param name="height">Its height in window pixels.</param>
        /// <param name="vsync">
        /// Whether showing a frame waits for the vertical retrace. Only for a host that has its thread to itself: hosts that
        /// share a thread would wait for each other.
        /// </param>
        public GpuHost(IntPtr nativeWindow, int width, int height, bool vsync = false)
        {
            ScreenWidth = Math.Max(width, 1);
            ScreenHeight = Math.Max(height, 1);

            Device = new GpuDevice(nativeWindow);

            Device.SetVsync(vsync);
        }

        /// <summary>What draws, for drawing of one's own. Null once disposed.</summary>
        public GpuDevice Device { get; private set; }

        public bool IsActive => true;
        public GpuLayout Layout { get; private set; }
        public UIColor ClearColor { get; set; } = UIColor.Black;
        public int ScreenWidth { get; private set; }
        public int ScreenHeight { get; private set; }

        /// <summary>Attaches the layout: it draws with this host's device and takes input from this host.</summary>
        public void SetLayout(GpuLayout layout)
        {
            Device.MakeCurrent();

            Layout = layout;

            layout.UseExternalFileDialogs = OperatingSystem.IsLinux(); // no GTK dialogs inside the DAW's process
            layout.SetHost(this);
            layout.SetBounds(new RectF(0, 0, ScreenWidth, ScreenHeight));
            layout.UpdateLayout();
        }

        /// <summary>
        /// Makes the calling thread this host's. The previous one must have called <see cref="ReleaseFromCurrentThread"/>: an
        /// OpenGL context can be current on one thread only.
        /// </summary>
        public void BindToCurrentThread() => Device.MakeCurrent();

        /// <summary>Releases this host from the calling thread, so that another thread can bind it.</summary>
        public void ReleaseFromCurrentThread() => Device?.Release();

        /// <summary>Update, draw and present one frame. Call on the host's thread.</summary>
        public void Tick(float secondsElapsed)
        {
            if (Device == null) return;

            Device.BeginFrame(ScreenWidth, ScreenHeight);

            if (sizeChanged)
            {
                sizeChanged = false;

                if (Layout != null)
                {
                    Layout.SetBounds(new RectF(0, 0, ScreenWidth, ScreenHeight));
                    Layout.UpdateLayout();
                }
            }

            Layout?.Update(secondsElapsed);

            Device.Clear(ClearColor);

            if (Layout != null)
            {
                Layout.AddDirtyRect(Layout.Bounds);
                Layout.Draw();
            }

            Device.Present();
        }

        /// <summary>The native window was resized (window pixels).</summary>
        public void Resize(int newWidth, int newHeight)
        {
            ScreenWidth = Math.Max(newWidth, 1);
            ScreenHeight = Math.Max(newHeight, 1);
            sizeChanged = true;
        }

        // ---- input from the owner -------------------------------------------------------

        public void MouseMove(int x, int y)
        {
            mouseX = x;
            mouseY = y;
        }

        /// <summary>button: 0 = left, 1 = right, 2 = middle.</summary>
        public void MouseButton(int button, bool down, int x, int y)
        {
            MouseMove(x, y);

            switch (button)
            {
                case 0:
                    if (down)
                    {
                        leftDown = true;
                        leftSeen = false;
                        leftReleasePending = false;
                    }
                    else if (leftSeen)
                    {
                        leftDown = false;
                    }
                    else
                    {
                        // Pressed and released between two polls: keep the press visible for one poll.
                        leftReleasePending = true;
                    }
                    break;

                case 1:
                    rightDown = down;
                    break;

                case 2:
                    middleDown = down;
                    break;
            }
        }

        /// <summary>delta in wheel units: 120 per notch, positive away from the user.</summary>
        public void MouseWheel(int delta) => wheel += delta;

        /// <summary>The mouse left the window: nothing in the layout is under it until it moves back in. Ignored
        /// while a button is down (a drag goes on outside the window).</summary>
        public void MouseLeave()
        {
            if (!leftDown && !rightDown && !middleDown)
                MouseMove(OutsideWindow, OutsideWindow);
        }

        const int OutsideWindow = -100000;

        public void Key(InputKey key, bool down)
        {
            int code = (int)key;

            if ((code >= 0) && (code < KeyCount)) keysDown[code] = down;
        }

        /// <summary>Typed text. Returns true if an element (for example a focused text box) used it.</summary>
        public bool TextInput(char c) => Layout != null && Layout.HandleTextInput(c);

        /// <summary>
        /// Release all keys, for example when the window loses keyboard focus (key releases then go elsewhere).
        /// Mouse buttons are not tied to keyboard focus: a drag continues until its button is released.
        /// </summary>
        public void ReleaseAllKeys()
        {
            Array.Clear(keysDown);
        }

        /// <summary>Release all keys and mouse buttons, for example when the owner loses track of the input altogether.</summary>
        public void ReleaseAllInput()
        {
            ReleaseAllKeys();

            if (leftDown) MouseButton(0, false, mouseX, mouseY);

            rightDown = false;
            middleDown = false;
        }

        internal void GetKeys(bool[] keys) => keysDown.CopyTo(keys, 0);

        internal MouseInput GetMouse()
        {
            var mouse = new MouseInput { X = mouseX, Y = mouseY, Wheel = wheel, LeftDown = leftDown };

            if (leftDown)
            {
                leftSeen = true;

                if (leftReleasePending)
                {
                    leftDown = false;
                    leftReleasePending = false;
                }
            }

            return mouse;
        }

        // ---- lifetime -------------------------------------------------------------------

        /// <summary>Call on the host's thread, while the window still exists.</summary>
        public void Dispose()
        {
            if (Device == null) return;

            Device.MakeCurrent();

            Layout?.Exiting();

            Device.Dispose();
            Device = null;
        }
    }
}
