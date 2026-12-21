using System.Runtime.InteropServices;

namespace UILayout.Windowing;

/// <summary>
/// The xcb (libxcb.so.1, which libX11 itself is built on) functions and structures the X11 clipboard uses. Unlike
/// Xlib's, a failed request comes back as an event on its own connection, not through an error handler the whole
/// process shares. Requests return a cookie (a structure of one uint), here as the uint.
/// </summary>
internal static unsafe class XcbApi
{
    const string Xcb = "libxcb.so.1";

    // Event types (the top bit of the type marks an event another client sent)
    public const int PropertyNotify = 28, SelectionClear = 29, SelectionRequest = 30, SelectionNotify = 31;
    public const int EventTypeMask = 0x7F;

    public const uint None = 0, CurrentTime = 0;
    public const uint AtomAtom = 4, AtomInteger = 19, AtomString = 31;
    public const byte PropModeReplace = 0;
    public const byte PropertyNewValue = 0;
    public const ushort WindowClassInputOnly = 2;
    public const uint CwEventMask = 1 << 11, EventMaskPropertyChange = 1 << 22;

    /// <summary>An event: the fields used, of each type, at their offsets.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 36)]
    public struct Event
    {
        [FieldOffset(0)] public byte ResponseType;

        // PropertyNotify
        [FieldOffset(4)] public uint PropertyWindow;
        [FieldOffset(8)] public uint PropertyAtom;
        [FieldOffset(12)] public uint PropertyTime;
        [FieldOffset(16)] public byte PropertyState;

        // SelectionRequest
        [FieldOffset(4)] public uint RequestTime;
        [FieldOffset(12)] public uint RequestRequestor;
        [FieldOffset(16)] public uint RequestSelection;
        [FieldOffset(20)] public uint RequestTarget;
        [FieldOffset(24)] public uint RequestProperty;

        // SelectionNotify
        [FieldOffset(4)] public uint NotifyTime;
        [FieldOffset(8)] public uint NotifyRequestor;
        [FieldOffset(12)] public uint NotifySelection;
        [FieldOffset(16)] public uint NotifyTarget;
        [FieldOffset(20)] public uint NotifyProperty;
    }

    /// <summary>The reply of xcb_get_property; its value is read with xcb_get_property_value.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyReply
    {
        public byte ResponseType, Format;
        public ushort Sequence;
        public uint Length, Type, BytesAfter, ValueLength;
    }

    /// <summary>The replies of xcb_intern_atom (the atom) and xcb_get_selection_owner (the window).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct IdReply
    {
        public byte ResponseType, Pad;
        public ushort Sequence;
        public uint Length, Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ScreenIterator
    {
        public uint* Data; // the screen; its first field is the root window
        public int Remaining, Index;
    }

    [DllImport(Xcb)] public static extern nint xcb_connect(byte* displayName, int* screen);
    [DllImport(Xcb)] public static extern void xcb_disconnect(nint connection);
    [DllImport(Xcb)] public static extern int xcb_connection_has_error(nint connection);
    [DllImport(Xcb)] public static extern int xcb_get_file_descriptor(nint connection);
    [DllImport(Xcb)] public static extern int xcb_flush(nint connection);
    [DllImport(Xcb)] public static extern uint xcb_get_maximum_request_length(nint connection);
    [DllImport(Xcb)] public static extern nint xcb_get_setup(nint connection);
    [DllImport(Xcb)] public static extern ScreenIterator xcb_setup_roots_iterator(nint setup);
    [DllImport(Xcb)] public static extern uint xcb_generate_id(nint connection);

    [DllImport(Xcb)] public static extern Event* xcb_wait_for_event(nint connection);
    [DllImport(Xcb)] public static extern Event* xcb_poll_for_event(nint connection);

    [DllImport(Xcb)]
    public static extern uint xcb_create_window(nint connection, byte depth, uint window, uint parent, short x, short y,
        ushort width, ushort height, ushort borderWidth, ushort windowClass, uint visual, uint valueMask, uint* values);

    [DllImport(Xcb)] public static extern uint xcb_intern_atom(nint connection, byte onlyIfExists, ushort length, byte* name);
    [DllImport(Xcb)] public static extern IdReply* xcb_intern_atom_reply(nint connection, uint cookie, void** error);

    [DllImport(Xcb)] public static extern uint xcb_set_selection_owner(nint connection, uint owner, uint selection, uint time);
    [DllImport(Xcb)] public static extern uint xcb_get_selection_owner(nint connection, uint selection);
    [DllImport(Xcb)] public static extern IdReply* xcb_get_selection_owner_reply(nint connection, uint cookie, void** error);
    [DllImport(Xcb)]
    public static extern uint xcb_convert_selection(nint connection, uint requestor, uint selection, uint target,
        uint property, uint time);

    [DllImport(Xcb)]
    public static extern uint xcb_change_property(nint connection, byte mode, uint window, uint property, uint type,
        byte format, uint length, void* data);
    [DllImport(Xcb)]
    public static extern uint xcb_get_property(nint connection, byte delete, uint window, uint property, uint type,
        uint offset, uint length);
    [DllImport(Xcb)] public static extern PropertyReply* xcb_get_property_reply(nint connection, uint cookie, void** error);
    [DllImport(Xcb)] public static extern void* xcb_get_property_value(PropertyReply* reply);

    [DllImport(Xcb)]
    public static extern uint xcb_send_event(nint connection, byte propagate, uint destination, uint eventMask, Event* e);

    /// <summary>Frees what xcb returned: events and replies.</summary>
    [DllImport("libc.so.6")] public static extern void free(void* memory);
}
