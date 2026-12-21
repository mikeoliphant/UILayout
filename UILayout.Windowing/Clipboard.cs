namespace UILayout.Windowing;

/// <summary>
/// The system clipboard's text. It needs no window and no <see cref="WindowLoop"/>, and can be called on any thread, so
/// it also works inside another program (a plugin editor in a DAW, on its UI thread or its own render thread).
/// Lines end with "\n" on every platform (on Windows they are turned into the clipboard's "\r\n" and back).
/// </summary>
public static class Clipboard
{
    /// <summary>
    /// The clipboard's text, or null if it holds none or can't be read. On X11 the text comes from the program that
    /// copied it: this waits up to half a second for one that doesn't answer.
    /// </summary>
    public static string? GetText()
    {
        if (OperatingSystem.IsWindows()) return Win32Clipboard.GetText();
        if (OperatingSystem.IsLinux()) return X11Clipboard.GetText();
        if (OperatingSystem.IsMacOS()) return CocoaClipboard.GetText();

        return null;
    }

    /// <summary>
    /// Puts text on the clipboard, replacing what it holds. Returns false if it couldn't (another program keeps the
    /// clipboard open, or there is no display). On X11 the text is this process's to hand out: it is gone when the
    /// process ends, unless the desktop has a clipboard manager that keeps it.
    /// </summary>
    public static bool SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (OperatingSystem.IsWindows()) return Win32Clipboard.SetText(text);
        if (OperatingSystem.IsLinux()) return X11Clipboard.SetText(text);
        if (OperatingSystem.IsMacOS()) return CocoaClipboard.SetText(text);

        return false;
    }
}
