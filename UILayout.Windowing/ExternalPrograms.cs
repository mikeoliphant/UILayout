using System.Diagnostics;

namespace UILayout.Windowing;

/// <summary>Opening things in other programs.</summary>
public static partial class ExternalPrograms
{
#if !ANDROID
    /// <summary>
    /// Opens a web page, folder or file in the program the system has for it (on Android, web pages only). It throws if that fails.
    /// </summary>
    /// <param name="target">The page's address, or the path.</param>
    public static void Open(string target)
    {
        // xdg-open on Linux
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }
#endif
}
