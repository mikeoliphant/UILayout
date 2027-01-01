namespace UILayout.Windowing;

/// <summary>
/// What a layout needs of the window it's in, whoever made that: its size and scale, input, frames, and a way to draw into it, with
/// OpenGL (<see cref="CreateGLContext"/>) or as pixels (<see cref="PresentPixels"/>). A <see cref="NativeWindow"/> on the desktop,
/// which adds all that a window there can do, or the view an app has on Android (AndroidWindow).
///
/// Sizes and positions are window pixels. Its members and events are called on the window's thread.
/// </summary>
public abstract class WindowSurface : IDisposable
{
    /// <summary>The display scale of the window's monitor (1 = 96 DPI).</summary>
    public abstract double Scale { get; }

    public abstract int ClientWidth { get; }

    public abstract int ClientHeight { get; }

    /// <summary>
    /// The edges to keep clear of, in pixels: a phone's camera cutout, rounded corners and system bars, which Android draws apps under.
    /// None on the desktop.
    /// </summary>
    public virtual (float Left, float Top, float Right, float Bottom) SafeInsets => default;

    /// <summary>An OpenGL context that draws into this window, not yet current. Whoever asks for it disposes it.</summary>
    /// <exception cref="InvalidOperationException">The system has no OpenGL for this window.</exception>
    public abstract GLContext CreateGLContext();

    /// <summary>Whether <see cref="PresentPixels"/> takes RGBA here, and not BGRA.</summary>
    public virtual bool PixelsAreRgba => false;

    /// <summary>
    /// Shows part of an image in the client area, for content drawn in memory (for example by a CPU renderer): the area
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="areaWidth"/> x <paramref name="areaHeight"/>, pixels)
    /// of a <paramref name="width"/> x <paramref name="height"/> image with its top left at the client area's. The image is
    /// 32-bit BGRA (or RGBA: <see cref="PixelsAreRgba"/>), top row first, <paramref name="stride"/> bytes per row (alpha ignored: the window is opaque). The area
    /// is clipped to the image. The window keeps what was presented until it's covered, resized or shown again: then
    /// <see cref="Exposed"/> asks for all of it again. Call on the window's thread. Returns false if not supported.
    /// </summary>
    public abstract bool PresentPixels(ReadOnlySpan<byte> pixels, int width, int height, int stride, int x, int y,
        int areaWidth, int areaHeight);

    /// <summary>
    /// Covers the window's monitor with the window (true), or puts it back (false). A child window leaves its parent
    /// while fullscreen and returns to it, at its previous size. Returns whether the window is fullscreen now.
    /// </summary>
    public abstract bool SetFullscreen(bool fullscreen);

    public abstract bool IsFullscreen { get; }

    /// <summary>
    /// Raises <see cref="Frame"/> from now on, about 60 times a second or as often as the display shows a frame, until
    /// <see cref="StopFrames"/>. Not while there's nothing to draw into: on Android, while the app is in the background.
    /// </summary>
    public abstract void StartFrames();

    public abstract void StopFrames();

    /// <summary>Time for a frame, with the seconds since the last one (0 for the first). See <see cref="StartFrames"/>.</summary>
    public event Action<double>? Frame;

    /// <summary>What gets the mouse, touch, keyboard and focus input. Only one, as it answers whether it used it. Null: nothing does.</summary>
    public IInputTarget? InputTarget { get; set; }

    /// <summary>The client area was resized (pixels).</summary>
    public event Action<int, int>? Resized;

    /// <summary>The window moved to a monitor with another display scale. A top-level window keeps its size in
    /// pixels; resize it if its content should keep its size (unless <see cref="NativeWindow.ResizesWithScale"/>).</summary>
    public event Action<double>? ScaleChanged;

    /// <summary><see cref="SafeInsets"/> changed.</summary>
    public event Action? SafeInsetsChanged;

    /// <summary>The window needs its content drawn again (it was shown, uncovered or resized): content that presents
    /// pixels (<see cref="PresentPixels"/>) presents all of them.</summary>
    public event Action? Exposed;

    protected bool SendInput(in WindowInputEvent inputEvent) => InputTarget?.HandleInput(in inputEvent) ?? false;

    protected void RaiseResized(int width, int height) => Resized?.Invoke(width, height);

    protected void RaiseScaleChanged(double scale) => ScaleChanged?.Invoke(scale);

    protected void RaiseExposed() => Exposed?.Invoke();

    protected void RaiseFrame(double secondsElapsed) => Frame?.Invoke(secondsElapsed);

    protected void RaiseSafeInsetsChanged() => SafeInsetsChanged?.Invoke();

    public abstract void Dispose();

    /// <summary>Checks <see cref="PresentPixels"/>'s image and clips its area to it. Returns false if nothing is left to
    /// show.</summary>
    protected static bool ClipArea(int length, int width, int height, int stride, ref int x, ref int y, ref int areaWidth,
        ref int areaHeight)
    {
        if ((width <= 0) || (height <= 0) || (stride < width * 4) || (stride % 4 != 0) || ((long)stride * height > length))
            throw new ArgumentException("The image's size, stride or length don't match");

        int right = Math.Min(x + areaWidth, width);
        int bottom = Math.Min(y + areaHeight, height);

        x = Math.Max(x, 0);
        y = Math.Max(y, 0);
        areaWidth = right - x;
        areaHeight = bottom - y;

        return (areaWidth > 0) && (areaHeight > 0);
    }
}
