namespace UILayout.Windowing;

/// <summary>
/// Dragging files out to other programs. It needs no window and no <see cref="WindowLoop"/>, so it also works inside
/// another program (a plugin editor in a DAW). Windows only so far.
/// </summary>
public static class FileDrag
{
    /// <summary>Whether files can be dragged out on this system.</summary>
    public static bool IsSupported => OperatingSystem.IsWindows();

    /// <summary>
    /// Drags files, from the left mouse button being held down until it's released. Returns whether they were dropped on
    /// something that took them: false if the drag was canceled, or couldn't start (the button isn't down, a file doesn't
    /// exist, or it isn't supported here). The files are offered to be copied, never moved.
    ///
    /// Call it on the thread of the window the mouse was pressed in. It returns once the drag is over; the thread's messages
    /// are handled meanwhile, so other code on it can run.
    /// </summary>
    public static bool DragFiles(params string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        if (paths.Length == 0) return false;

        if (OperatingSystem.IsWindows()) return Win32FileDrag.DragFiles(paths);

        return false;
    }
}
