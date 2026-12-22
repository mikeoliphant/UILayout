using System;
using System.Runtime.InteropServices;

namespace UILayout
{
    /// <summary>
    /// What MonoGameHost needs of Cocoa's OpenGL on macOS, next to SDL: SDL's context there is an NSOpenGLContext.
    /// </summary>
    static unsafe class CocoaGL
    {
        const string ObjC = "/usr/lib/libobjc.A.dylib";

        [DllImport(ObjC)] static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr self, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void Send(IntPtr self, IntPtr selector, byte value);

        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte SendBool(IntPtr self, IntPtr selector);

        static IntPtr contextClass, currentContext;

        /// <summary>Has OpenGL draw the view's own pixels on a Retina display, rather than half of them scaled up. Before
        /// a context is made for it.</summary>
        public static void UseFullResolution(IntPtr view)
        {
            Send(view, sel_registerName("setWantsBestResolutionOpenGLSurface:"), 1);
        }

        /// <summary>Fits the context's drawing surface to its view, after the view's size changed or it was shown.</summary>
        public static void Update(IntPtr context)
        {
            Send(context, sel_registerName("update"));
        }

        /// <summary>The NSWindow the view shows in, or 0 while it doesn't show (it or its window is hidden). When this
        /// changes, the context needs an <see cref="Update"/>: a view shown, or moved to another window (fullscreen).
        /// <paramref name="current"/> as it is on a thread other than the main one, the only one that may ask.</summary>
        public static IntPtr ShowingWindow(IntPtr view, IntPtr current)
        {
            if (SendBool(objc_getClass("NSThread"), sel_registerName("isMainThread")) == 0) return current;

            IntPtr window = Send(view, sel_registerName("window"));

            bool showing = (window != IntPtr.Zero) && (SendBool(window, sel_registerName("isVisible")) != 0) &&
                (SendBool(view, sel_registerName("isHiddenOrHasHiddenAncestor")) == 0);

            return showing ? window : IntPtr.Zero;
        }

        /// <summary>The calling thread's current NSOpenGLContext.</summary>
        [UnmanagedCallersOnly]
        public static IntPtr GetCurrentContext()
        {
            if (contextClass == IntPtr.Zero)
            {
                currentContext = sel_registerName("currentContext");
                contextClass = objc_getClass("NSOpenGLContext");
            }

            return Send(contextClass, currentContext);
        }
    }
}
