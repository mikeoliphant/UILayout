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
