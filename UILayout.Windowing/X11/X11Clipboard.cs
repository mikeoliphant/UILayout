using System.Diagnostics;
using System.Text;
using static UILayout.Windowing.XcbApi;

namespace UILayout.Windowing;

/// <summary>
/// The clipboard's text on X11 (the CLIPBOARD selection). X keeps no clipboard data itself: the program that copied
/// owns the selection, and hands its text to each program that asks. So a copy keeps a connection and a background
/// thread of its own that answers, until another copy (by anyone, us included) takes the selection over.
///
/// Every call uses its own xcb connection, with nothing shared: no window or event loop is needed (a plugin editor in a
/// DAW has neither), any thread can call it, and errors stay on that connection (see <see cref="XcbApi"/>).
/// </summary>
internal static unsafe class X11Clipboard
{
    const int TimeoutMilliseconds = 500;

    public static string? GetText()
    {
        try
        {
            using var client = new Client();

            if (!client.Connected) return null;

            // UTF8_STRING is what programs offer now; STRING (Latin-1) what old ones do
            byte[]? text = client.ReadSelection(client.Utf8String, out bool answered);

            if (text != null) return Encoding.UTF8.GetString(text).Replace("\r\n", "\n");

            if (!answered) return null; // it won't the second time either

            text = client.ReadSelection(AtomString, out _);

            return (text != null) ? Encoding.Latin1.GetString(text).Replace("\r\n", "\n") : null;
        }
        catch (DllNotFoundException)
        {
            return null; // no libxcb: no X11
        }
    }

    public static bool SetText(string text)
    {
        try
        {
            var client = new Client();

            if (!client.TakeSelection(Encoding.UTF8.GetBytes(text)))
            {
                client.Dispose();

                return false;
            }

            var thread = new Thread(() =>
            {
                using (client)
                    client.AnswerRequests();
            })
            {
                IsBackground = true,
                Name = "UILayout clipboard"
            };

            thread.Start();

            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    /// <summary>A connection with an unseen window, which owns the selection or receives its text.</summary>
    class Client : IDisposable
    {
        readonly nint connection;
        readonly uint window;
        readonly uint clipboard, targets, timestamp, incr, textPlainUtf8, transfer;

        // The text handed out, and since when it's the clipboard's
        byte[] ownedText = [];
        uint ownedTime;

        public Client()
        {
            connection = xcb_connect(null, null);

            if (!Connected) return;

            uint root = *xcb_setup_roots_iterator(xcb_get_setup(connection)).Data;
            uint eventMask = EventMaskPropertyChange;

            window = xcb_generate_id(connection);

            xcb_create_window(connection, 0, window, root, 0, 0, 1, 1, 0, WindowClassInputOnly, 0, CwEventMask, &eventMask);

            clipboard = Atom("CLIPBOARD"u8);
            targets = Atom("TARGETS"u8);
            timestamp = Atom("TIMESTAMP"u8);
            incr = Atom("INCR"u8);
            Utf8String = Atom("UTF8_STRING"u8);
            textPlainUtf8 = Atom("text/plain;charset=utf-8"u8);
            transfer = Atom("UILAYOUT_CLIPBOARD"u8);
        }

        public uint Utf8String { get; }

        public bool Connected => xcb_connection_has_error(connection) == 0;

        public void Dispose()
        {
            // Also for a failed connection (xcb_connect never returns null)
            xcb_disconnect(connection);
        }

        // ---- reading -----------------------------------------------------------------------------------------------

        /// <summary>The selection as the given type, or null if there is none of it or its owner doesn't answer.</summary>
        public byte[]? ReadSelection(uint target, out bool answered)
        {
            // The owner writes it to a property of our window, then tells us
            xcb_convert_selection(connection, window, clipboard, target, transfer, CurrentTime);

            answered = WaitForEvent(SelectionNotify, target, out Event notify);

            if (!answered || (notify.NotifyProperty == None)) return null;

            byte[]? data = TakeProperty(out uint type);

            if (type != incr) return data;

            // A long text comes in parts: taking (deleting) the property asks for the next, and an empty one ends it
            var whole = new MemoryStream();

            while (true)
            {
                if (!WaitForEvent(PropertyNotify, transfer, out _)) return null;

                byte[]? part = TakeProperty(out _);

                if (part == null) return null;

                if (part.Length == 0) return whole.ToArray();

                whole.Write(part);
            }
        }

        // The transfer property's bytes, deleting it; null if it isn't there or isn't bytes
        byte[]? TakeProperty(out uint type)
        {
            type = None;

            // The length is in units of four bytes: all of it
            uint cookie = xcb_get_property(connection, 1, window, transfer, 0, 0, int.MaxValue / 4);
            PropertyReply* reply = xcb_get_property_reply(connection, cookie, null);

            if (reply == null) return null;

            type = reply->Type;

            byte[]? data = (reply->Format == 8)
                ? new ReadOnlySpan<byte>(xcb_get_property_value(reply), (int)reply->ValueLength).ToArray()
                : null;

            free(reply);

            return data;
        }

        // ---- owning ------------------------------------------------------------------------------------------------

        /// <summary>Makes the text the clipboard's. <see cref="AnswerRequests"/> then has to run.</summary>
        public bool TakeSelection(byte[] text)
        {
            if (!Connected) return false;

            // It's handed out in one request (16 MB on usual servers), less some room for the request itself
            if (text.Length > ((long)xcb_get_maximum_request_length(connection) * 4) - 64) return false;

            // The selection is taken as of a server time, which a change to a property of our own tells
            xcb_change_property(connection, PropModeReplace, window, transfer, AtomString, 8, 0, null);

            if (!WaitForEvent(PropertyNotify, transfer, out Event changed)) return false;

            ownedText = text;
            ownedTime = changed.PropertyTime;

            xcb_set_selection_owner(connection, window, clipboard, ownedTime);

            IdReply* reply = xcb_get_selection_owner_reply(connection, xcb_get_selection_owner(connection, clipboard), null);

            if (reply == null) return false;

            bool owned = reply->Id == window;

            free(reply);

            return owned;
        }

        /// <summary>Hands out the text until another copy takes the selection (or the display is gone).</summary>
        public void AnswerRequests()
        {
            while (true)
            {
                Event* next = xcb_wait_for_event(connection);

                if (next == null) return;

                Event e = *next;

                free(next);

                switch (e.ResponseType & EventTypeMask)
                {
                    case SelectionClear:
                        return;

                    case SelectionRequest:
                        Answer(e);
                        break;
                }
            }
        }

        void Answer(in Event request)
        {
            // Old programs leave the property out: the target's name is used then
            uint property = (request.RequestProperty != None) ? request.RequestProperty : request.RequestTarget;
            uint requestor = request.RequestRequestor;
            uint target = request.RequestTarget;

            if (target == targets)
            {
                uint* offered = stackalloc uint[] { targets, timestamp, Utf8String, textPlainUtf8 };

                xcb_change_property(connection, PropModeReplace, requestor, property, AtomAtom, 32, 4, offered);
            }
            else if (target == timestamp)
            {
                uint time = ownedTime;

                xcb_change_property(connection, PropModeReplace, requestor, property, AtomInteger, 32, 1, &time);
            }
            else if ((target == Utf8String) || (target == textPlainUtf8))
            {
                fixed (byte* text = ownedText)
                    xcb_change_property(connection, PropModeReplace, requestor, property, target, 8, (uint)ownedText.Length, text);
            }
            else
            {
                property = None; // refused
            }

            Event notify = default;
            notify.ResponseType = SelectionNotify;
            notify.NotifyTime = request.RequestTime;
            notify.NotifyRequestor = requestor;
            notify.NotifySelection = request.RequestSelection;
            notify.NotifyTarget = target;
            notify.NotifyProperty = property;

            xcb_send_event(connection, 0, requestor, 0, &notify);

            xcb_flush(connection);
        }

        // ---- the connection ----------------------------------------------------------------------------------------

        // Waits for our window's SelectionNotify for a target, or for a new value of a property of it (atom: which).
        // Other events are dropped. False if it doesn't come in time.
        bool WaitForEvent(int type, uint atom, out Event e)
        {
            long start = Stopwatch.GetTimestamp();

            xcb_flush(connection);

            while (true)
            {
                Event* next = xcb_poll_for_event(connection);

                if (next != null)
                {
                    e = *next;

                    free(next);

                    if ((e.ResponseType & EventTypeMask) != type) continue;

                    bool wanted = (type == SelectionNotify)
                        ? e.NotifyTarget == atom
                        : (e.PropertyAtom == atom) && (e.PropertyState == PropertyNewValue);

                    if (wanted) return true;

                    continue;
                }

                e = default;

                int remaining = TimeoutMilliseconds - (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

                if ((remaining <= 0) || !Connected) return false;

                var fd = new X11Api.PollFd { Fd = xcb_get_file_descriptor(connection), Events = X11Api.POLLIN };

                X11Api.poll(&fd, 1, remaining);
            }
        }

        uint Atom(ReadOnlySpan<byte> name)
        {
            uint cookie;

            fixed (byte* n = name)
                cookie = xcb_intern_atom(connection, 0, (ushort)name.Length, n);

            IdReply* reply = xcb_intern_atom_reply(connection, cookie, null);

            if (reply == null) return None;

            uint atom = reply->Id;

            free(reply);

            return atom;
        }
    }
}
