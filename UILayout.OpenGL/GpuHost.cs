using System;
using System.Collections.Generic;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>The mouse as the layout's input reads it, once per update.</summary>
    struct MouseInput
    {
        public int X, Y, Wheel;
    }

    /// <summary>
    /// Draws a layout into a native window that someone else owns: a plugin editor's, or LayoutWindow's. The owner
    /// says when to draw (<see cref="Tick"/>), and passes on the window's size and input.
    ///
    /// It belongs to the thread that makes it, and can move to another (<see cref="ReleaseFromCurrentThread"/>,
    /// <see cref="BindToCurrentThread"/>), except on macOS. Several hosts can share a thread.
    /// </summary>
    public partial class GpuHost : IDisposable
    {
        /// <summary>Key codes are below this.</summary>
        internal const int KeyCount = 256;

        bool sizeChanged;

        // The next tick draws, changed or not (RedrawOnlyWhenDirty)
        bool redrawNeeded = true;

        UIColor clearColor = UIColor.Black;

        // Input since the last update, read by InputManager
        int mouseX, mouseY, wheel;

        // By EMouseButton; seen and release pending as for the keys below
        readonly bool[] buttonsDown = new bool[InputManager.MouseButtonCount];
        readonly bool[] buttonsSeen = new bool[InputManager.MouseButtonCount];
        readonly bool[] buttonsReleasePending = new bool[InputManager.MouseButtonCount];

        readonly bool[] keysDown = new bool[KeyCount];

        // Keys down when last read; and keys pressed and released again before they were read, kept down for that read so the
        // press isn't lost
        readonly bool[] keysSeen = new bool[KeyCount];
        readonly bool[] keysReleasePending = new bool[KeyCount];

        // Fingers on a touch screen: what happened since it was read, in order, and the ones down (as last read)
        readonly List<Touch> touchEvents = new List<Touch>();
        readonly List<Touch> touchesDown = new List<Touch>();

        /// <param name="nativeWindow">The window to draw into (HWND, X11 Window, NSView).</param>
        /// <param name="width">Its width in window pixels.</param>
        /// <param name="height">Its height in window pixels.</param>
        /// <param name="vsync">
        /// Whether showing a frame waits for the vertical retrace. Only for a host that has its thread to itself: hosts that
        /// share a thread would wait for each other.
        /// </param>
        public GpuHost(IntPtr nativeWindow, int width, int height, bool vsync = false)
            : this(new GpuDevice(nativeWindow), width, height, vsync)
        {
        }

        /// <summary>A host that draws with a device made for it, which it disposes.</summary>
        public GpuHost(GpuDevice device, int width, int height, bool vsync = false)
        {
            ScreenWidth = Math.Max(width, 1);
            ScreenHeight = Math.Max(height, 1);

            Device = device;

            Device.SetVsync(vsync);
        }

        /// <summary>What draws, for drawing of one's own. Null once disposed.</summary>
        public GpuDevice Device { get; private set; }

        public bool IsActive => true;
        public GpuLayout Layout { get; private set; }

        /// <summary>What shows where the layout draws nothing (black by default).</summary>
        public UIColor ClearColor
        {
            get => clearColor;
            set
            {
                clearColor = value;

                Redraw();
            }
        }

        /// <summary>
        /// Whether <see cref="Tick"/> draws and presents only when something in the layout was marked dirty
        /// (<see cref="UIElement.InvalidateVisual"/>, <see cref="UILayout.Layout.AddDirtyRect"/>), or <see cref="Redraw"/> was called: an
        /// idle layout then takes no GPU time. It's still updated every tick, and a frame that is drawn is drawn whole.
        ///
        /// False by default: every tick draws. Before setting it, check that whatever changes marks itself dirty, from an
        /// update or input and not while drawing: an element that reads a value in DrawContents doesn't follow it otherwise.
        ///
        /// A tick that doesn't draw doesn't wait for vsync either: a loop paced by it needs a wait of its own.
        /// </summary>
        public bool RedrawOnlyWhenDirty { get; set; }

        /// <summary>How many frames were drawn and presented: ticks less those <see cref="RedrawOnlyWhenDirty"/> skipped.</summary>
        public long FramesDrawn { get; private set; }

        public int ScreenWidth { get; private set; }
        public int ScreenHeight { get; private set; }

        /// <summary>Attaches the layout: it draws with this host's device and takes input from this host.</summary>
        public void SetLayout(GpuLayout layout)
        {
            Device.MakeCurrent();

            Layout = layout;

#if !ANDROID
            layout.UseExternalFileDialogs = OperatingSystem.IsLinux(); // no GTK dialogs inside the DAW's process
#endif
            layout.SetHost(this);
            layout.SetBounds(new RectF(0, 0, ScreenWidth, ScreenHeight));
            layout.UpdateLayout();

            Redraw();
        }

        /// <summary>
        /// Makes the calling thread this host's. The previous one must have called <see cref="ReleaseFromCurrentThread"/>: an
        /// OpenGL context can be current on one thread only.
        /// </summary>
        public void BindToCurrentThread() => Device.MakeCurrent();

        /// <summary>Releases this host from the calling thread, so that another thread can bind it.</summary>
        public void ReleaseFromCurrentThread() => Device?.Release();

        /// <summary>
        /// Has the next <see cref="Tick"/> draw, whether or not anything is dirty: the window lost what it showed, for example.
        /// Only matters with <see cref="RedrawOnlyWhenDirty"/>. Call on the host's thread.
        /// </summary>
        public void Redraw() => redrawNeeded = true;

        /// <summary>
        /// Update, draw and present one frame (or only update: <see cref="RedrawOnlyWhenDirty"/>). Call on the host's thread.
        /// </summary>
        public void Tick(float secondsElapsed)
        {
            if (Device == null) return;

            Device.BeginFrame(ScreenWidth, ScreenHeight);

            if (sizeChanged)
            {
                sizeChanged = false;

                Redraw();

                if (Layout != null)
                {
                    Layout.SetBounds(new RectF(0, 0, ScreenWidth, ScreenHeight));
                    Layout.UpdateLayout();
                }
            }

            Layout?.Update(secondsElapsed);

            // The update closed the window (an exit button, for example)
            if (Device == null) return;

            if (RedrawOnlyWhenDirty && !redrawNeeded && ((Layout == null) || !Layout.HaveDirty)) return;

            redrawNeeded = false;

            Device.Clear(ClearColor);

            if (Layout != null)
            {
                // The window, whatever was marked: elements are culled to the dirty area, and one stretched past the window by
                // elements outside it would draw some that the next frame doesn't
                Layout.ClearDirtyRect();
                Layout.AddDirtyRect(Layout.Bounds);

                Layout.Draw();
            }

            Device.Present();

            FramesDrawn++;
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

        public void MouseButton(EMouseButton button, bool down, int x, int y)
        {
            MouseMove(x, y);

            int b = (int)button;

            if ((b < 0) || (b >= buttonsDown.Length))
                return;

            if (down)
            {
                buttonsDown[b] = true;
                buttonsSeen[b] = false;
                buttonsReleasePending[b] = false;
            }
            else if (buttonsDown[b])
            {
                // Pressed and released between two polls: keep the press visible for one poll.
                if (!buttonsSeen[b])
                    buttonsReleasePending[b] = true;
                else
                    buttonsDown[b] = false;
            }
        }

        /// <summary>delta in wheel units: 120 per notch, positive away from the user.</summary>
        public void MouseWheel(int delta) => wheel += delta;

        /// <summary>The mouse left the window: nothing in the layout is under it until it moves back in. Ignored
        /// while a button is down (a drag goes on outside the window).</summary>
        public void MouseLeave()
        {
            if (!buttonsDown.Contains(true))
                MouseMove(OutsideWindow, OutsideWindow);
        }

        const int OutsideWindow = -100000;

        /// <summary>
        /// A finger on a touch screen went down, moved or came up (Invalid: the system took the touch away).
        /// </summary>
        /// <param name="id">Which finger, the same from down to up. Not 0, the mouse's.</param>
        /// <param name="state">Pressed, Moved, Released or Invalid.</param>
        /// <param name="x">Where it is, in window pixels.</param>
        /// <param name="y">Where it is, in window pixels.</param>
        public void TouchInput(int id, ETouchState state, float x, float y)
        {
            Touch touch = new Touch { TouchID = id, TouchState = state, Position = new System.Numerics.Vector2(x, y) };

            // Several moves between two updates are one
            if (state == ETouchState.Moved)
            {
                int last = touchEvents.FindLastIndex(e => e.TouchID == id);

                if ((last >= 0) && (touchEvents[last].TouchState == ETouchState.Moved))
                {
                    touchEvents[last] = touch;

                    return;
                }
            }

            touchEvents.Add(touch);
        }

        /// <summary>
        /// Adds this update's touches (in window pixels): one for each finger. A finger's further events wait for the next
        /// updates, so a quick tap's press is seen before its release. One that is down and did nothing is Held.
        /// </summary>
        internal void GetTouches(List<Touch> touches)
        {
            int first = touches.Count;

            for (int i = 0; i < touchEvents.Count;)
            {
                Touch touch = touchEvents[i];

                if (IndexOfTouch(touches, first, touch.TouchID) >= 0)
                {
                    i++;

                    continue;
                }

                touches.Add(touch);
                touchEvents.RemoveAt(i);
            }

            foreach (Touch down in touchesDown)
            {
                if (IndexOfTouch(touches, first, down.TouchID) < 0)
                    touches.Add(down with { TouchState = ETouchState.Held });
            }

            touchesDown.Clear();

            for (int i = first; i < touches.Count; i++)
            {
                if ((touches[i].TouchState != ETouchState.Released) && (touches[i].TouchState != ETouchState.Invalid))
                    touchesDown.Add(touches[i]);
            }
        }

        static int IndexOfTouch(List<Touch> touches, int start, int id)
        {
            for (int i = start; i < touches.Count; i++)
            {
                if (touches[i].TouchID == id) return i;
            }

            return -1;
        }

        public void Key(InputKey key, bool down)
        {
            int code = (int)key;

            if ((code < 0) || (code >= KeyCount)) return;

            if (down)
            {
                keysDown[code] = true;
                keysReleasePending[code] = false;
            }
            else if (keysDown[code])
            {
                if (keysSeen[code])
                    keysDown[code] = false;
                else
                    keysReleasePending[code] = true;
            }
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
            Array.Clear(keysReleasePending);
        }

        /// <summary>Release all keys and mouse buttons, and end all touches, for example when the owner loses track of the input altogether.</summary>
        public void ReleaseAllInput()
        {
            ReleaseAllKeys();

            for (int b = 0; b < buttonsDown.Length; b++)
                MouseButton((EMouseButton)b, false, mouseX, mouseY);

            // Of the fingers' events only the end is left
            touchEvents.Clear();

            foreach (Touch down in touchesDown)
                touchEvents.Add(down with { TouchState = ETouchState.Invalid });
        }

        internal void GetKeys(bool[] keys)
        {
            keysDown.CopyTo(keys, 0);
            keysDown.CopyTo(keysSeen, 0);

            // Seen down now, up from the next read
            for (int i = 0; i < KeyCount; i++)
            {
                if (keysReleasePending[i])
                {
                    keysDown[i] = false;
                    keysReleasePending[i] = false;
                }
            }
        }

        /// <param name="buttons">Gets which buttons are down, by EMouseButton.</param>
        internal MouseInput GetMouse(bool[] buttons)
        {
            buttonsDown.CopyTo(buttons, 0);
            buttonsDown.CopyTo(buttonsSeen, 0);

            // Seen down now, up from the next read
            for (int b = 0; b < buttonsDown.Length; b++)
            {
                if (buttonsReleasePending[b])
                {
                    buttonsDown[b] = false;
                    buttonsReleasePending[b] = false;
                }
            }

            return new MouseInput { X = mouseX, Y = mouseY, Wheel = wheel };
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
