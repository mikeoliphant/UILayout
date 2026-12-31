using System;
using System.Runtime.InteropServices;

namespace UILayout.Test
{
    /// <summary>
    /// What <see cref="WindowCheck"/> does with macOS itself. Mostly input: Cocoa events put into this app's own queue, so they go the way real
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
        [DllImport(CG)] static extern uint CGMainDisplayID();
        [DllImport(CG)] static extern IntPtr CGDisplayCopyAllDisplayModes(uint display, IntPtr options);
        [DllImport(CG)] static extern IntPtr CGDisplayCopyDisplayMode(uint display);
        [DllImport(CG)] static extern nuint CGDisplayModeGetWidth(IntPtr mode);
        [DllImport(CG)] static extern nuint CGDisplayModeGetHeight(IntPtr mode);
        [DllImport(CG)] static extern nuint CGDisplayModeGetPixelWidth(IntPtr mode);
        [DllImport(CG)] static extern int CGDisplaySetDisplayMode(uint display, IntPtr mode, IntPtr options);

        [DllImport(CF)] static extern void CFRelease(IntPtr obj);
        [DllImport(CF)] static extern int CFRunLoopRunInMode(IntPtr mode, double seconds, byte returnAfterSourceHandled);
        [DllImport(CF)] static extern nint CFArrayGetCount(IntPtr array);
        [DllImport(CF)] static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);

        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr sel, ulong a, IntPtr b);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr sel, IntPtr a, IntPtr b);

        static IntPtr Sel(string name) => sel_registerName(name);

        static IntPtr App => Send(objc_getClass("NSApplication"), Sel("sharedApplication"));

        static IntPtr Window(IntPtr view) => Send(view, Sel("window"));

        static IntPtr String(string text) => Send(objc_getClass("NSString"), Sel("stringWithUTF8String:"), text);

        static void Post(IntPtr e) => Send(App, Sel("postEvent:atStart:"), e, 0);

        public static bool IsKeyWindow(IntPtr view) => Send(App, Sel("keyWindow")) == Window(view);

        /// <summary>Who has the keyboard, as the system has it.</summary>
        public static string FocusState(IntPtr view)
        {
            IntPtr window = Window(view);

            return "app active " + ((Send(App, Sel("isActive")) & 0xFF) != 0) + ", window 0x" + window.ToString("x") + ", key window 0x" +
                Send(App, Sel("keyWindow")).ToString("x") + ", first responder " +
                (((window != IntPtr.Zero) && (Send(window, Sel("firstResponder")) == view)) ? "the view" : "something else");
        }

        /// <summary>A mouse event (an NSEventType) at (x, y) points from the view's top left.</summary>
        public static void Mouse(IntPtr view, nuint type, double x, double y)
        {
            Point location = Convert(view, Sel("convertPoint:toView:"), new Point { X = x, Y = y }, IntPtr.Zero);

            Post(MouseEvent(objc_getClass("NSEvent"),
                Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, location, 0, 0, Send(Window(view), Sel("windowNumber")), IntPtr.Zero, 0, 1, 1));
        }

        /// <summary>A key event (an NSEventType) of a Mac key code, with the characters it types.</summary>
        public static void Key(IntPtr view, nuint type, int code, string characters, uint flags) =>
            WindowKey(Window(view), type, code, characters, flags);

        static void WindowKey(IntPtr window, nuint type, int code, string characters, uint flags)
        {
            IntPtr text = String(characters);

            Post(KeyEvent(objc_getClass("NSEvent"),
                Sel("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                type, default, flags, 0, Send(window, Sel("windowNumber")), IntPtr.Zero, text, text, 0, (ushort)code));
        }

        /// <summary>The wheel, by lines, or a trackpad, by pixels: given to the view itself, as the event has no window.</summary>
        public static void Scroll(IntPtr view, int amount, bool lines)
        {
            IntPtr cgEvent = CGEventCreateScrollWheelEvent2(IntPtr.Zero, lines ? 1u : 0u, 1, amount, 0, 0);

            Send(view, Sel("scrollWheel:"), Send(objc_getClass("NSEvent"), Sel("eventWithCGEvent:"), cgEvent));

            CFRelease(cgEvent);
        }

        /// <summary>Tells the system this process needs its timers on time, until disposed.</summary>
        public static IDisposable BeginActivity()
        {
            const ulong latencyCritical = 0xFF00000000, userInitiated = 0x00FFFFFF; // NSActivityOptions

            IntPtr info = Send(objc_getClass("NSProcessInfo"), Sel("processInfo"));
            IntPtr activity = Send(info, Sel("beginActivityWithOptions:reason:"), latencyCritical | userInitiated, String("Measuring timers"));

            Send(activity, Sel("retain"));

            return new Activity { Info = info, Token = activity };
        }

        [DllImport("libSystem.dylib")] static extern uint qos_class_self();
        [DllImport("libSystem.dylib")] static extern int pthread_set_qos_class_self_np(uint qosClass, int relativePriority);
        [DllImport("libSystem.dylib")] static extern int usleep(uint microseconds);

        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr DateIn(IntPtr self, IntPtr sel, double seconds);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr NextEvent(IntPtr self, IntPtr sel, nuint mask, IntPtr until, IntPtr mode, byte dequeue);

        /// <summary>
        /// How long waits of 10 ms really take, by the plain system call, the run loop, and Cocoa's event queue (which
        /// WindowLoop uses): whether a slow loop is the machine's doing or ours. Then again with this thread at the priority
        /// an app opened from the Finder has, which it's left at.
        /// </summary>
        public static void MeasureWaits(Action<string> log)
        {
            const uint userInteractive = 0x21;

            IntPtr mode = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(CF), "kCFRunLoopDefaultMode"));

            for (int pass = 0; pass < 2; pass++)
            {
                log("Waits of 10 ms at priority class 0x" + qos_class_self().ToString("x") +
                    ": system " + Average(() => usleep(10000)) +
                    ", run loop " + Average(() => CFRunLoopRunInMode(mode, 0.01, 0)) +
                    ", events " + Average(() => WaitForEvent(mode)));

                if (pass == 0)
                    log("Priority set to user interactive: error " + pthread_set_qos_class_self_np(userInteractive, 0));
            }
        }

        // 10 ms without an event: one that comes is handled, and the wait goes on
        static void WaitForEvent(IntPtr mode)
        {
            IntPtr until = DateIn(objc_getClass("NSDate"), Sel("dateWithTimeIntervalSinceNow:"), 0.01);
            IntPtr e;

            while ((e = NextEvent(App, Sel("nextEventMatchingMask:untilDate:inMode:dequeue:"), nuint.MaxValue, until, mode, 1)) != IntPtr.Zero)
                Send(App, Sel("sendEvent:"), e);
        }

        static string Average(Action wait)
        {
            const int count = 40;

            var clock = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < count; i++) wait();

            return (clock.Elapsed.TotalMilliseconds / count).ToString("0.0") + " ms";
        }

        class Activity : IDisposable
        {
            public IntPtr Info, Token;

            public void Dispose()
            {
                Send(Info, Sel("endActivity:"), Token);
                Send(Token, Sel("release"));
            }
        }

        static IntPtr previousMode;

        /// <summary>Switches the main display to a mode with two pixels a point, the largest it has, for as long as this
        /// process runs. False if it has none.</summary>
        public static bool SetRetinaMode(Action<string> log)
        {
            uint display = CGMainDisplayID();

            // Without the option, these modes aren't listed
            IntPtr key = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(CG), "kCGDisplayShowDuplicateLowResolutionModes"));
            IntPtr yes = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(CF), "kCFBooleanTrue"));
            IntPtr options = Send(objc_getClass("NSDictionary"), Sel("dictionaryWithObject:forKey:"), yes, key);

            IntPtr modes = CGDisplayCopyAllDisplayModes(display, options);

            if (modes == IntPtr.Zero) return false;

            IntPtr best = IntPtr.Zero;
            string all = "";

            for (nint i = 0; i < CFArrayGetCount(modes); i++)
            {
                IntPtr mode = CFArrayGetValueAtIndex(modes, i);
                nuint width = CGDisplayModeGetWidth(mode), pixels = CGDisplayModeGetPixelWidth(mode);

                all += " " + width + "x" + CGDisplayModeGetHeight(mode) + ((pixels != width) ? ("(" + pixels + ")") : "");

                if ((pixels == width * 2) && ((best == IntPtr.Zero) || (width > CGDisplayModeGetWidth(best))))
                    best = mode;
            }

            log("Display modes:" + all);

            bool set = false;

            if (best != IntPtr.Zero)
            {
                previousMode = CGDisplayCopyDisplayMode(display);

                int error = CGDisplaySetDisplayMode(display, best, IntPtr.Zero);

                log("Switched to " + CGDisplayModeGetWidth(best) + " points wide: error " + error);

                set = error == 0;
            }

            CFRelease(modes);

            return set;
        }

        public static void RestoreMode() => CGDisplaySetDisplayMode(CGMainDisplayID(), previousMode, IntPtr.Zero);

        /// <summary>The window's close button.</summary>
        public static void PerformClose(IntPtr view) => Send(Window(view), Sel("performClose:"), IntPtr.Zero);

        /// <summary>Presses Return in an open dialog, for its default button, from any thread. (A file dialog's "ok:" does nothing.)</summary>
        public static void AcceptModal()
        {
            const int returnKey = 36;

            IntPtr dialog = Send(App, Sel("modalWindow"));

            WindowKey(dialog, 10, returnKey, "\r", 0); // NSEventTypeKeyDown
            WindowKey(dialog, 11, returnKey, "\r", 0); // NSEventTypeKeyUp
        }

        /// <summary>Ends an open dialog, from any thread.</summary>
        public static void AbortModal()
        {
            Send(App, Sel("performSelectorOnMainThread:withObject:waitUntilDone:"), Sel("abortModal"), IntPtr.Zero, 0);
        }
    }
}
