using System.Runtime.InteropServices;

namespace UILayout.Windowing;

/// <summary>Dragging files out on Windows (OLE), with the shell's own data object, drop source and drag image.</summary>
internal static unsafe class Win32FileDrag
{
    public static bool DragFiles(string[] paths)
    {
        // Already released: the drag would end at once, dropping the files where the mouse is
        if (GetKeyState(VK_LBUTTON) >= 0) return false;

        // Usually done already (a DAW's UI thread); it counts, so it's undone below. Fails on a thread that isn't
        // single-threaded for COM.
        if (OleInitialize(0) < 0) return false;

        try
        {
            nint dataObject = CreateDataObject(paths);
            if (dataObject == 0) return false;

            try
            {
                uint effect = 0;

                int result = SHDoDragDrop(0, dataObject, 0, DROPEFFECT_COPY, &effect);

                return (result == DRAGDROP_S_DROP) && (effect != DROPEFFECT_NONE);
            }
            finally
            {
                Marshal.Release(dataObject);
            }
        }
        finally
        {
            OleUninitialize();
        }
    }

    /// <summary>The shell's IDataObject for the files, or 0 if one doesn't exist. The caller releases it.</summary>
    internal static nint CreateDataObject(string[] paths)
    {
        nint* items = stackalloc nint[paths.Length];
        int count = 0;

        try
        {
            foreach (string path in paths)
            {
                nint item;

                // It needs a full path with backslashes
                fixed (char* fullPath = Path.GetFullPath(path))
                {
                    if (SHParseDisplayName(fullPath, 0, &item, 0, null) < 0) return 0;
                }

                items[count++] = item;
            }

            // By way of an item array: SHCreateDataObject's object, for items without a common folder, lacks the plain list of
            // paths (CF_HDROP) that most programs read
            nint itemArray;

            if (SHCreateShellItemArrayFromIDLists((uint)count, items, &itemArray) < 0) return 0;

            try
            {
                Guid handler = BHID_DataObject;
                Guid dataObjectId = IID_IDataObject;
                nint dataObject;

                // IShellItemArray::BindToHandler, the first method after IUnknown's three
                var bindToHandler = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, Guid*, nint*, int>)(*(nint**)itemArray)[3];

                if (bindToHandler(itemArray, 0, &handler, &dataObjectId, &dataObject) < 0) return 0;

                return dataObject;
            }
            finally
            {
                Marshal.Release(itemArray);
            }
        }
        finally
        {
            for (int i = 0; i < count; i++)
                ILFree(items[i]);
        }
    }

    const int VK_LBUTTON = 0x01;
    const uint DROPEFFECT_NONE = 0, DROPEFFECT_COPY = 1;
    const int DRAGDROP_S_DROP = 0x00040100;

    static readonly Guid BHID_DataObject = new("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4");
    static readonly Guid IID_IDataObject = new("0000010e-0000-0000-C000-000000000046");

    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    [DllImport("ole32.dll")] static extern int OleInitialize(nint reserved);
    [DllImport("ole32.dll")] static extern void OleUninitialize();
    [DllImport("shell32.dll")] static extern int SHParseDisplayName(char* name, nint bindContext, nint* item, uint attributesIn, uint* attributesOut);
    [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromIDLists(uint count, nint* items, nint* itemArray);
    [DllImport("shell32.dll")] static extern int SHDoDragDrop(nint window, nint dataObject, nint dropSource, uint allowedEffects, uint* effect);
    [DllImport("shell32.dll")] static extern void ILFree(nint item);
}
