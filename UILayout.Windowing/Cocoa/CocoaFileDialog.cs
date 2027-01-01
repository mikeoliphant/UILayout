using System.Runtime.InteropServices;
using static UILayout.Windowing.CocoaApi;

namespace UILayout.Windowing;

/// <summary>The file dialogs on macOS (NSOpenPanel, NSSavePanel). As all of AppKit's windows, on the main thread only.</summary>
internal static class CocoaFileDialog
{
    const string UniformTypes = "/System/Library/Frameworks/UniformTypeIdentifiers.framework/UniformTypeIdentifiers";

    // NSModalResponse
    const nint ModalResponseOK = 1;

    public static string? SelectFile(string? folder, string? patternName, string? patternWildcard)
    {
        using var pool = new AutoreleasePool();

        nint panel = CreatePanel("NSOpenPanel", "openPanel", folder);

        SetFilter(panel, patternName, patternWildcard);

        return Show(panel);
    }

    public static string? SaveFile(string? folder, string? defaultName, string? patternName, string? patternWildcard)
    {
        using var pool = new AutoreleasePool();

        nint panel = CreatePanel("NSSavePanel", "savePanel", folder);

        // It adds the extension to a name typed without one, before it asks about replacing a file
        SetFilter(panel, patternName, patternWildcard);

        if (!string.IsNullOrEmpty(defaultName))
            Send(panel, "setNameFieldStringValue:", String(defaultName));

        return Show(panel);
    }

    public static string? SelectFolder(string? folder)
    {
        using var pool = new AutoreleasePool();

        nint panel = CreatePanel("NSOpenPanel", "openPanel", folder);

        SendVoid(panel, "setCanChooseFiles:", false);
        SendVoid(panel, "setCanChooseDirectories:", true);

        return Show(panel);
    }

    static nint CreatePanel(string cls, string create, string? folder)
    {
        // AppKit would end the process
        if (!SendBool(Class("NSThread"), "isMainThread"))
            throw new InvalidOperationException("File dialogs can only be shown on the main thread");

        // Made here if the program has none yet
        Send(Class("NSApplication"), "sharedApplication");

        nint panel = Send(Class(cls), create);

        SendVoid(panel, "setCanCreateDirectories:", true);

        // Without a folder, it starts in the last one used
        if (Directory.Exists(folder))
            Send(panel, "setDirectoryURL:", Send(Class("NSURL"), "fileURLWithPath:", String(Path.GetFullPath(folder))));

        return panel;
    }

    // Files of other types can't be chosen. The panel doesn't show the filter's name.
    static void SetFilter(nint panel, string? patternName, string? patternWildcard)
    {
        string[] globs = FileDialog.ToGlobs(patternWildcard);

        if (string.IsNullOrEmpty(patternName) || (globs.Length == 0)) return;

        NativeLibrary.Load(UniformTypes);

        nint types = Send(Class("NSMutableArray"), "array");

        foreach (string glob in globs)
        {
            string extension = glob.TrimStart('*').TrimStart('.');

            // Any file
            if ((extension.Length == 0) || extension.Contains('*')) return;

            nint type = Send(Class("UTType"), "typeWithFilenameExtension:", String(extension));

            if (type != 0)
                Send(types, "addObject:", type);
        }

        Send(panel, "setAllowedContentTypes:", types);
    }

    // Returns the selected path, or null if cancelled
    static string? Show(nint panel)
    {
        nint keyWindow = Send(Send(Class("NSApplication"), "sharedApplication"), "keyWindow");

        nint response = Send(panel, "runModal");

        // Typing goes to the program's window again
        if (keyWindow != 0)
            Send(keyWindow, "makeKeyAndOrderFront:", 0);

        return (response == ModalResponseOK) ? Text(Send(Send(panel, "URL"), "path")) : null;
    }
}
