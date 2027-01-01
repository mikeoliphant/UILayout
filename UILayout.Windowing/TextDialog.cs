namespace UILayout.Windowing;

/// <summary>
/// The system's dialog for typing a line of text. Only on Android, where it brings the keyboard up: on the desktop, keys and typed
/// text come to the window (<see cref="WindowSurface.InputTarget"/>).
/// </summary>
public static partial class TextDialog
{
    /// <summary>Whether text has to be typed in this dialog here, as none comes to the window.</summary>
    public static bool IsNeeded => OperatingSystem.IsAndroid();

#if !ANDROID
    /// <summary>Asks for a line of text. The result is null if it was cancelled. Call on the UI thread.</summary>
    public static Task<string?> Show(string? title, string? defaultText) =>
        throw new PlatformNotSupportedException(OperatingSystem.IsAndroid() ? AndroidBuildNeeded : "Only on Android");

    // An app that got the desktop's build of this assembly
    const string AndroidBuildNeeded = "This is UILayout.Windowing's desktop build: an Android app needs its net10.0-android one (UILayoutAndroid)";
#endif
}
