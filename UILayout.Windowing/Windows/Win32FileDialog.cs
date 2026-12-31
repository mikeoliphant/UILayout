using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UILayout.Windowing;

/// <summary>The file dialogs on Windows (IFileDialog, which WinForms' dialogs use too).</summary>
[SupportedOSPlatform("windows")]
internal static class Win32FileDialog
{
    public static string? SelectFile(string? folder, string? patternName, string? patternWildcard, nint owner)
    {
        IFileDialog dialog = Create(OpenDialogClass, folder);

        SetFilter(dialog, patternName, patternWildcard);

        return Show(dialog, owner);
    }

    public static string? SaveFile(string? folder, string? defaultName, string? patternName, string? patternWildcard, nint owner)
    {
        IFileDialog dialog = Create(SaveDialogClass, folder);

        SetFilter(dialog, patternName, patternWildcard);

        if (!string.IsNullOrEmpty(defaultName))
            dialog.SetFileName(defaultName);

        return Show(dialog, owner);
    }

    public static string? SelectFolder(string? folder, nint owner)
    {
        IFileDialog dialog = Create(OpenDialogClass, folder, FOS_PICKFOLDERS);

        return Show(dialog, owner);
    }

    internal static IFileDialog Create(Guid dialogClass, string? folder, uint extraOptions = 0)
    {
        var dialog = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(dialogClass, throwOnError: true)!)!;

        dialog.GetOptions(out uint options);
        dialog.SetOptions(options | FOS_NOCHANGEDIR | FOS_FORCEFILESYSTEM | extraOptions);

        if (Directory.Exists(folder))
        {
            Guid itemId = typeof(IShellItem).GUID;

            // Not SetDefaultFolder: Windows prefers the last folder used in the program to that one
            if (SHCreateItemFromParsingName(Path.GetFullPath(folder), 0, in itemId, out IShellItem? item) >= 0)
                dialog.SetFolder(item!);
        }

        return dialog;
    }

    internal static void SetFilter(IFileDialog dialog, string? patternName, string? patternWildcard)
    {
        string[] globs = FileDialog.ToGlobs(patternWildcard);

        if (string.IsNullOrEmpty(patternName) || (globs.Length == 0)) return;

        COMDLG_FILTERSPEC[] filters =
        [
            new() { Name = patternName, Pattern = string.Join(';', globs) },
            new() { Name = "All files", Pattern = "*.*" },
        ];

        dialog.SetFileTypes((uint)filters.Length, filters);

        // For a name typed without one
        string? extension = FileDialog.FirstExtension(patternWildcard);

        if (extension != null)
            dialog.SetDefaultExtension(extension);
    }

    static string? Show(IFileDialog dialog, nint owner)
    {
        // Cancelling is an error code too
        if (dialog.Show(owner) < 0) return null;

        dialog.GetResult(out IShellItem item);
        item.GetDisplayName(SIGDN_FILESYSPATH, out string path);

        return path;
    }

    internal static readonly Guid OpenDialogClass = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    internal static readonly Guid SaveDialogClass = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");

    const uint FOS_NOCHANGEDIR = 0x8, FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40;
    const uint SIGDN_FILESYSPATH = 0x80058000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, nint bindContext, in Guid interfaceId, out IShellItem? item);

    [StructLayout(LayoutKind.Sequential)]
    internal struct COMDLG_FILTERSPEC
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string Pattern;
    }

    // The methods are found by their position: they have to be in the order of shobjidl_core.h, unused ones included. Those after
    // the last one used are left out.
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IFileDialog
    {
        [PreserveSig] int Show(nint owner);
        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] COMDLG_FILTERSPEC[] filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(nint events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int place);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem
    {
        void BindToHandler(nint bindContext, in Guid handler, in Guid interfaceId, out nint result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
}
