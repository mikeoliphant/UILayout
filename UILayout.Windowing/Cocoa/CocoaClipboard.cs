using static UILayout.Windowing.CocoaApi;

namespace UILayout.Windowing;

/// <summary>The clipboard's text on macOS (the general NSPasteboard), which the system keeps.</summary>
internal static class CocoaClipboard
{
    // NSPasteboardTypeString
    const string TextType = "public.utf8-plain-text";

    public static string? GetText()
    {
        using var pool = new AutoreleasePool();

        nint pasteboard = Send(Class("NSPasteboard"), "generalPasteboard");
        string? text = Text(Send(pasteboard, "stringForType:", String(TextType)));

        return text?.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    public static bool SetText(string text)
    {
        using var pool = new AutoreleasePool();

        nint pasteboard = Send(Class("NSPasteboard"), "generalPasteboard");

        if (pasteboard == 0) return false;

        Send(pasteboard, "clearContents");

        return SendBool(pasteboard, "setString:forType:", String(text), String(TextType));
    }
}
