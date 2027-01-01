using System.Runtime.InteropServices;

namespace UILayout.Windowing;

/// <summary>
/// The file dialogs on Windows (IFileDialog, which WinForms' dialogs use too). Its methods are called through their place in the
/// object's table: .NET's own COM support isn't there in a trimmed app.
/// </summary>
internal static unsafe class Win32FileDialog
{
    public static string? SelectFile(string? folder, string? patternName, string? patternWildcard, nint owner)
    {
        using var dialog = new Dialog(CLSID_FileOpenDialog, folder);

        dialog.SetFilter(patternName, patternWildcard);

        return dialog.Show(owner);
    }

    public static string? SaveFile(string? folder, string? defaultName, string? patternName, string? patternWildcard, nint owner)
    {
        using var dialog = new Dialog(CLSID_FileSaveDialog, folder);

        dialog.SetFilter(patternName, patternWildcard);

        if (!string.IsNullOrEmpty(defaultName))
            dialog.SetText(Dialog.SetFileName, defaultName);

        return dialog.Show(owner);
    }

    public static string? SelectFolder(string? folder, nint owner)
    {
        using var dialog = new Dialog(CLSID_FileOpenDialog, folder, FOS_PICKFOLDERS);

        return dialog.Show(owner);
    }

    /// <summary>One IFileDialog, released on Dispose.</summary>
    internal class Dialog : IDisposable
    {
        // The methods' places, in the order of shobjidl_core.h, after IUnknown's three
        const int ShowModal = 3, SetFileTypes = 4, SetOptions = 9, GetOptions = 10, SetFolder = 12, GetResult = 20;
        public const int SetFileName = 15, SetDefaultExtension = 22;

        // IShellItem's
        const int GetDisplayName = 5;

        readonly bool initialized;
        readonly nint dialog;

        public Dialog(Guid dialogClass, string? folder, uint extraOptions = 0)
        {
            // Usually done already; it counts, so it's undone in Dispose. It fails on a thread that isn't single-threaded for COM,
            // where the dialog works too.
            initialized = CoInitializeEx(0, COINIT_APARTMENTTHREADED) >= 0;

            try
            {
                Guid id = IID_IFileDialog;
                nint created;

                Marshal.ThrowExceptionForHR(CoCreateInstance(&dialogClass, 0, CLSCTX_INPROC_SERVER, &id, &created));

                dialog = created;

                uint options;

                Marshal.ThrowExceptionForHR(Call(dialog, GetOptions, (nint)(&options)));

                options |= FOS_NOCHANGEDIR | FOS_FORCEFILESYSTEM | extraOptions;

                Marshal.ThrowExceptionForHR(Call(dialog, SetOptions, (nint)options));

                if (Directory.Exists(folder))
                    StartIn(Path.GetFullPath(folder));
            }
            catch
            {
                Dispose();

                throw;
            }
        }

        public nint Pointer => dialog;

        public void Dispose()
        {
            if (dialog != 0)
                Marshal.Release(dialog);

            if (initialized)
                CoUninitialize();
        }

        public void SetText(int method, string text)
        {
            fixed (char* characters = text)
                Marshal.ThrowExceptionForHR(Call(dialog, method, (nint)characters));
        }

        public void SetFilter(string? patternName, string? patternWildcard)
        {
            string[] globs = FileDialog.ToGlobs(patternWildcard);

            if (string.IsNullOrEmpty(patternName) || (globs.Length == 0)) return;

            fixed (char* name = patternName, pattern = string.Join(';', globs), allName = "All files", allPattern = "*.*")
            {
                // Two COMDLG_FILTERSPEC: a name and a pattern each
                char** filters = stackalloc char*[] { name, pattern, allName, allPattern };

                Marshal.ThrowExceptionForHR(Call(dialog, SetFileTypes, 2, (nint)filters));
            }

            // For a name typed without one
            string? extension = FileDialog.FirstExtension(patternWildcard);

            if (extension != null)
                SetText(SetDefaultExtension, extension);
        }

        /// <summary>Returns the selected path, or null if cancelled.</summary>
        public string? Show(nint owner)
        {
            // Cancelling is an error code too
            if (Call(dialog, ShowModal, owner) < 0) return null;

            nint item;

            Marshal.ThrowExceptionForHR(Call(dialog, GetResult, (nint)(&item)));

            try
            {
                return PathOf(item);
            }
            finally
            {
                Marshal.Release(item);
            }
        }

        // Not SetDefaultFolder: Windows prefers the last folder used in the program to that one
        void StartIn(string folder)
        {
            Guid id = IID_IShellItem;
            nint item;

            fixed (char* path = folder)
            {
                if (SHCreateItemFromParsingName(path, 0, &id, &item) < 0) return;
            }

            Call(dialog, SetFolder, item);

            Marshal.Release(item);
        }

        internal static string? PathOf(nint item)
        {
            nint path;

            Marshal.ThrowExceptionForHR(Call(item, GetDisplayName, unchecked((nint)SIGDN_FILESYSPATH), (nint)(&path)));

            try
            {
                return Marshal.PtrToStringUni(path);
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        internal static int Call(nint obj, int method, nint a) =>
            ((delegate* unmanaged[Stdcall]<nint, nint, int>)(*(nint**)obj)[method])(obj, a);

        internal static int Call(nint obj, int method, nint a, nint b) =>
            ((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)(*(nint**)obj)[method])(obj, a, b);
    }

    internal static readonly Guid CLSID_FileOpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    internal static readonly Guid CLSID_FileSaveDialog = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");
    static readonly Guid IID_IFileDialog = new("42F85136-DB7E-439C-85F1-E4075D135FC8");
    static readonly Guid IID_IShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    const uint COINIT_APARTMENTTHREADED = 0x2;
    const uint CLSCTX_INPROC_SERVER = 0x1;
    const uint FOS_NOCHANGEDIR = 0x8, FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40;
    const uint SIGDN_FILESYSPATH = 0x80058000;

    [DllImport("ole32.dll")] static extern int CoInitializeEx(nint reserved, uint options);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* classId, nint outer, uint context, Guid* interfaceId, nint* instance);
    [DllImport("shell32.dll")] static extern int SHCreateItemFromParsingName(char* path, nint bindContext, Guid* interfaceId, nint* item);
}
