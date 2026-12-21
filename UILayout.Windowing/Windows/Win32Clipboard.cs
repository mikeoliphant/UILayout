using System.Runtime.InteropServices;
using static UILayout.Windowing.Win32Api;

namespace UILayout.Windowing;

/// <summary>The clipboard's text on Windows (CF_UNICODETEXT).</summary>
internal static unsafe class Win32Clipboard
{
    // Another program can have the clipboard open for a moment (clipboard managers do, right after a change)
    const int OpenTries = 10;
    const int OpenRetryMilliseconds = 10;

    public static string? GetText()
    {
        if (IsClipboardFormatAvailable(CF_UNICODETEXT) == 0) return null;

        if (!Open(0)) return null;

        try
        {
            nint memory = GetClipboardData(CF_UNICODETEXT);
            if (memory == 0) return null;

            char* chars = (char*)GlobalLock(memory);
            if (chars == null) return null;

            try
            {
                // Up to the terminator, or all of it if a program left that out
                var text = new ReadOnlySpan<char>(chars, (int)Math.Min(GlobalSize(memory) / sizeof(char), int.MaxValue));
                int end = text.IndexOf('\0');

                if (end >= 0)
                    text = text[..end];

                return text.ToString().Replace("\r\n", "\n");
            }
            finally
            {
                GlobalUnlock(memory);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static bool SetText(string text)
    {
        text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");

        // Setting data needs an owner window: a message-only one, only while setting it (the data is the system's then)
        nint owner;

        fixed (char* className = "STATIC")
            owner = CreateWindowExW(0, className, null, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, 0, 0);

        if (owner == 0) return false;

        try
        {
            if (!Open(owner)) return false;

            try
            {
                return SetOpenClipboard(text);
            }
            finally
            {
                CloseClipboard();
            }
        }
        finally
        {
            DestroyWindow(owner);
        }
    }

    static bool SetOpenClipboard(string text)
    {
        nint memory = GlobalAlloc(GMEM_MOVEABLE, ((nuint)text.Length + 1) * sizeof(char));
        if (memory == 0) return false;

        char* chars = (char*)GlobalLock(memory);

        if (chars == null)
        {
            GlobalFree(memory);

            return false;
        }

        text.CopyTo(new Span<char>(chars, text.Length));
        chars[text.Length] = '\0';

        GlobalUnlock(memory);

        // Once set, the memory is the clipboard's
        if ((EmptyClipboard() == 0) || (SetClipboardData(CF_UNICODETEXT, memory) == 0))
        {
            GlobalFree(memory);

            return false;
        }

        return true;
    }

    static bool Open(nint owner)
    {
        for (int i = 0; i < OpenTries; i++)
        {
            if (i > 0)
                Thread.Sleep(OpenRetryMilliseconds);

            if (OpenClipboard(owner) != 0) return true;
        }

        return false;
    }

    const uint CF_UNICODETEXT = 13;
    const uint GMEM_MOVEABLE = 0x0002;
    const nint HWND_MESSAGE = -3;

    [DllImport("user32.dll")] static extern int OpenClipboard(nint owner);
    [DllImport("user32.dll")] static extern int CloseClipboard();
    [DllImport("user32.dll")] static extern int EmptyClipboard();
    [DllImport("user32.dll")] static extern int IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] static extern nint SetClipboardData(uint format, nint memory);
    [DllImport("kernel32.dll")] static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll")] static extern nint GlobalFree(nint memory);
    [DllImport("kernel32.dll")] static extern void* GlobalLock(nint memory);
    [DllImport("kernel32.dll")] static extern int GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")] static extern nuint GlobalSize(nint memory);
}
