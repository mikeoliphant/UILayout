using System;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Draws a layout into a native window that someone else owns: a plugin editor's, or LayoutWindow's. The owner
    /// says when to draw (<see cref="Tick"/>), and passes on the window's size (<see cref="Resize"/>) and its input, to the layout's
    /// InputManager (<see cref="InputManager.HandleInput"/>), on the thread it ticks on.
    ///
    /// It belongs to the thread that makes it, and can move to another (<see cref="ReleaseFromCurrentThread"/>,
    /// <see cref="BindToCurrentThread"/>), except on macOS. Several hosts can share a thread.
    /// </summary>
    public partial class GpuHost : IDisposable
    {
        bool sizeChanged;

        // The next tick draws, changed or not (RedrawOnlyWhenDirty)
        bool redrawNeeded = true;

        UIColor clearColor = UIColor.Black;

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

        /// <summary>Attaches the layout: it draws with this host's device.</summary>
        public void SetLayout(GpuLayout layout)
        {
            Device.MakeCurrent();

            Layout = layout;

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
