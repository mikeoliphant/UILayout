using System;
using System.Runtime.InteropServices;

namespace UILayout.Test
{
    /// <summary>
    /// Input for <see cref="WindowCheck"/> on macOS: Cocoa events put into this app's own queue, so they go the way real
    /// ones do from there, without touching the rest of the desktop (or needing its permission).
    /// </summary>
    static class MacEvents
    {
        const string ObjC = "/usr/lib/libobjc.A.dylib";
        const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

        [StructLayout(LayoutKind.Sequential)]
        struct Point
        {
            public double X, Y;
        }

        [DllImport(ObjC)] static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr sel, IntPtr a);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr sel, [MarshalAs(UnmanagedType.LPUTF8Str)] string a);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void Send(IntPtr self, IntPtr sel, IntPtr a, byte b);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void Send(IntPtr self, IntPtr sel, IntPtr a, IntPtr b, byte c);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern Point Convert(IntPtr self, IntPtr sel, Point a, IntPtr b);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")]
        static extern IntPtr MouseEvent(IntPtr self, IntPtr sel, nuint type, Point location, nuint flags, double timestamp,
            nint windowNumber, IntPtr context, nint eventNumber, nint clickCount, float pressure);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")]
        static extern IntPtr KeyEvent(IntPtr self, IntPtr sel, nuint type, Point location, nuint flags, double timestamp,
            nint windowNumber, IntPtr context, IntPtr characters, IntPtr charactersIgnoringModifiers, byte isRepeat, ushort keyCode);

        [DllImport(CG)] static extern IntPtr CGEventCreateScrollWheelEvent2(IntPtr source, uint units, uint wheelCount, int wheel1, int wheel2, int wheel3);
        [DllImport(CF)] static extern void CFRelease(IntPtr obj);

        static IntPtr Sel(string name) => sel_registerName(name);

        static IntPtr App => Send(objc_getClass("NSApplication"), Sel("sharedApplication"));

        static IntPtr Window(IntPtr view) => Send(view, Sel("window"));

        static IntPtr String(string text) => Send(objc_getClass("NSString"), Sel("stringWithUTF8String:"), text);

        static void Post(IntPtr e) => Send(App, Sel("postEvent:atStart:"), e, 0);

        public static bool IsKeyWindow(IntPtr view) => Send(App, Sel("keyWindow")) == Window(view);

        /// <summary>A mouse event (an NSEventType) at (x, y) points from the view's top left.</summary>
        public static void Mouse(IntPtr view, nuint type, double x, double y)
        {
            Point location = Convert(view, Sel("convertPoint:toView:"), new Point { X = x, Y = y }, IntPtr.Zero);

            Post(MouseEvent(objc_getClass("NSEvent"),
                Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, location, 0, 0, Send(Window(view), Sel("windowNumber")), IntPtr.Zero, 0, 1, 1));
        }

        /// <summary>A key event (an NSEventType) of a Mac key code, with the characters it types.</summary>
        public static void Key(IntPtr view, nuint type, int code, string characters, uint flags)
        {
            IntPtr text = String(characters);

            Post(KeyEvent(objc_getClass("NSEvent"),
                Sel("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                type, default, flags, 0, Send(Window(view), Sel("windowNumber")), IntPtr.Zero, text, text, 0, (ushort)code));
        }

        /// <summary>The wheel, by lines, or a trackpad, by pixels: given to the view itself, as the event has no window.</summary>
        public static void Scroll(IntPtr view, int amount, bool lines)
        {
            IntPtr cgEvent = CGEventCreateScrollWheelEvent2(IntPtr.Zero, lines ? 1u : 0u, 1, amount, 0, 0);

            Send(view, Sel("scrollWheel:"), Send(objc_getClass("NSEvent"), Sel("eventWithCGEvent:"), cgEvent));

            CFRelease(cgEvent);
        }

        /// <summary>The window's close button.</summary>
        public static void PerformClose(IntPtr view) => Send(Window(view), Sel("performClose:"), IntPtr.Zero);

        /// <summary>Ends an open dialog, from any thread.</summary>
        public static void AbortModal()
        {
            Send(App, Sel("performSelectorOnMainThread:withObject:waitUntilDone:"), Sel("abortModal"), IntPtr.Zero, 0);
        }
    }
}
