namespace UILayout.Windowing;

/// <summary>
/// The system's dialogs for choosing files and folders. The calls block until the dialog closes, and return null if it was
/// cancelled. On macOS they can only be called on the main thread.
/// </summary>
/// <remarks>
/// A dialog given a folder always starts there. Without one, or if it doesn't exist, the system chooses (usually the last
/// one used in the program).
/// </remarks>
public static class FileDialog
{
    /// <summary>
    /// Whether there are dialogs to show. On Linux they come from a program that may not be installed, zenity or kdialog: the calls
    /// return null without it.
    /// </summary>
    public static bool IsAvailable => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ||
        (OperatingSystem.IsLinux() && X11FileDialog.IsAvailable);

    /// <summary>Asks for an existing file.</summary>
    /// <param name="folder">The folder to start in, or null.</param>
    /// <param name="patternName">The filter's name ("Images"), or null for none.</param>
    /// <param name="patternWildcard">The filter's extensions ("png", "png,jpg" or "*.png;*.jpg").</param>
    /// <param name="owner">The native handle of the window that the dialog belongs to and blocks, or 0. Only used on Windows.</param>
    public static string? SelectFile(string? folder, string? patternName = null, string? patternWildcard = null, nint owner = 0)
    {
        if (OperatingSystem.IsWindows()) return Win32FileDialog.SelectFile(folder, patternName, patternWildcard, owner);
        if (OperatingSystem.IsLinux()) return X11FileDialog.SelectFile(folder, patternName, patternWildcard);
        if (OperatingSystem.IsMacOS()) return CocoaFileDialog.SelectFile(folder, patternName, patternWildcard);

        throw new PlatformNotSupportedException();
    }

    /// <summary>Asks for a file to save to. The dialog asks before replacing an existing one.</summary>
    /// <param name="folder">The folder to start in, or null.</param>
    /// <param name="defaultName">The file name filled in, or null.</param>
    /// <param name="patternName">The filter's name ("Images"), or null for none.</param>
    /// <param name="patternWildcard">The filter's extensions ("png", "png,jpg" or "*.png;*.jpg"). A name typed without an
    /// extension gets the first one.</param>
    /// <param name="owner">The native handle of the window that the dialog belongs to and blocks, or 0. Only used on Windows.</param>
    public static string? SaveFile(string? folder, string? defaultName = null, string? patternName = null, string? patternWildcard = null,
                                   nint owner = 0)
    {
        if (OperatingSystem.IsWindows()) return Win32FileDialog.SaveFile(folder, defaultName, patternName, patternWildcard, owner);
        if (OperatingSystem.IsLinux()) return X11FileDialog.SaveFile(folder, defaultName, patternName, patternWildcard);
        if (OperatingSystem.IsMacOS()) return CocoaFileDialog.SaveFile(folder, defaultName, patternName, patternWildcard);

        throw new PlatformNotSupportedException();
    }

    /// <summary>Asks for a folder.</summary>
    /// <param name="folder">The folder to start in, or null.</param>
    /// <param name="owner">The native handle of the window that the dialog belongs to and blocks, or 0. Only used on Windows.</param>
    public static string? SelectFolder(string? folder, nint owner = 0)
    {
        if (OperatingSystem.IsWindows()) return Win32FileDialog.SelectFolder(folder, owner);
        if (OperatingSystem.IsLinux()) return X11FileDialog.SelectFolder(folder);
        if (OperatingSystem.IsMacOS()) return CocoaFileDialog.SelectFolder(folder);

        throw new PlatformNotSupportedException();
    }

    /// <summary>A filter's extensions as patterns: "*.png" and "*.jpg" from "png,jpg". Empty if there are none.</summary>
    internal static string[] ToGlobs(string? patternWildcard)
    {
        string[] patterns = (patternWildcard ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);

        return Array.ConvertAll(patterns, pattern => pattern.StartsWith('*') ? pattern : "*." + pattern.TrimStart('.'));
    }

    /// <summary>A filter's first extension, without the dot, for a name typed without one. Null for none, or for any ("*").</summary>
    internal static string? FirstExtension(string? patternWildcard)
    {
        string? extension = ToGlobs(patternWildcard).FirstOrDefault()?.TrimStart('*').TrimStart('.');

        return (string.IsNullOrEmpty(extension) || extension.Contains('*')) ? null : extension;
    }
}
