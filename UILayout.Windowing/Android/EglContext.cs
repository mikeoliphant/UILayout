using System;
using System.Runtime.InteropServices;
using Android.Runtime;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// An OpenGL ES 3 context on Android, or OpenGL ES 2 where there's no 3. Unlike the desktop's it outlives what it draws into: Android takes a view's surface
    /// away while the app is in the background, and gives it another one later. Without a surface it's current with a tiny one of
    /// its own, so textures and programs can be made (and stay) all along.
    /// </summary>
    public unsafe class EglContext : GLContext
    {
        const int EGL_FALSE = 0, EGL_SUCCESS = 0x3000, EGL_CONTEXT_LOST = 0x300E;
        const int EGL_ALPHA_SIZE = 0x3021, EGL_BLUE_SIZE = 0x3022, EGL_GREEN_SIZE = 0x3023, EGL_RED_SIZE = 0x3024;
        const int EGL_NATIVE_VISUAL_ID = 0x302E, EGL_SURFACE_TYPE = 0x3033, EGL_NONE = 0x3038, EGL_RENDERABLE_TYPE = 0x3040;
        const int EGL_HEIGHT = 0x3056, EGL_WIDTH = 0x3057, EGL_CONTEXT_CLIENT_VERSION = 0x3098;
        const int EGL_PBUFFER_BIT = 0x1, EGL_WINDOW_BIT = 0x4, EGL_OPENGL_ES2_BIT = 0x4, EGL_OPENGL_ES3_BIT = 0x40;

        [DllImport("libEGL.so")] static extern nint eglGetDisplay(nint display);
        [DllImport("libEGL.so")] static extern int eglInitialize(nint display, int* major, int* minor);
        [DllImport("libEGL.so")] static extern int eglChooseConfig(nint display, int* attributes, nint* configs, int size, int* count);
        [DllImport("libEGL.so")] static extern int eglGetConfigAttrib(nint display, nint config, int attribute, int* value);
        [DllImport("libEGL.so")] static extern nint eglCreateContext(nint display, nint config, nint share, int* attributes);
        [DllImport("libEGL.so")] static extern int eglDestroyContext(nint display, nint context);
        [DllImport("libEGL.so")] static extern nint eglCreatePbufferSurface(nint display, nint config, int* attributes);
        [DllImport("libEGL.so")] static extern nint eglCreateWindowSurface(nint display, nint config, nint window, int* attributes);
        [DllImport("libEGL.so")] static extern int eglDestroySurface(nint display, nint surface);
        [DllImport("libEGL.so")] static extern int eglMakeCurrent(nint display, nint draw, nint read, nint context);
        [DllImport("libEGL.so")] static extern nint eglGetCurrentContext();
        [DllImport("libEGL.so")] static extern int eglSwapBuffers(nint display, nint surface);
        [DllImport("libEGL.so")] static extern int eglSwapInterval(nint display, int interval);
        [DllImport("libEGL.so")] static extern int eglGetError();
        [DllImport("libEGL.so")] static extern nint eglGetProcAddress([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport("libandroid.so")] static extern nint ANativeWindow_fromSurface(nint env, nint surface);
        [DllImport("libandroid.so")] static extern void ANativeWindow_release(nint window);
        [DllImport("libandroid.so")] static extern int ANativeWindow_setBuffersGeometry(nint window, int width, int height, int format);

        readonly nint display, config, ownSurface, library;
        nint context;

        // The view's, while it has one
        nint window, windowSurface;

        /// <exception cref="InvalidOperationException">The device has no OpenGL ES 2 or 3.</exception>
        public EglContext()
        {
            // Android's one display. It stays initialized: other code in the process (Android's own) uses it too
            display = eglGetDisplay(0);

            if ((display == 0) || (eglInitialize(display, null, null) == EGL_FALSE)) throw Failed("no display");

            config = ChooseConfig(EGL_OPENGL_ES3_BIT);

            if (config != 0) context = CreateContext(3);

            bool isES3 = context != 0;

            if (!isES3)
            {
                config = ChooseConfig(EGL_OPENGL_ES2_BIT);

                if (config == 0) throw Failed("neither OpenGL ES 3 nor 2");

                context = CreateContext(2);

                if (context == 0) throw Failed("no context");
            }

            int* surfaceAttributes = stackalloc int[] { EGL_WIDTH, 1, EGL_HEIGHT, 1, EGL_NONE };

            ownSurface = eglCreatePbufferSurface(display, config, surfaceAttributes);

            if (ownSurface == 0)
            {
                Exception exception = Failed("no surface");

                Dispose();

                throw exception;
            }

            library = NativeLibrary.Load(isES3 ? "libGLESv3.so" : "libGLESv2.so");
        }

        /// <summary>Whether the system took the context, with everything made with it. A new one is needed: rare, but a driver's
        /// reset does it, and on some devices sleep.</summary>
        public bool IsLost { get; private set; }

        /// <summary>Whether there is a view's surface to draw into.</summary>
        public bool HasSurface => windowSurface != 0;

        // 0 if there's none
        nint CreateContext(int version)
        {
            int* attributes = stackalloc int[] { EGL_CONTEXT_CLIENT_VERSION, version, EGL_NONE };

            return eglCreateContext(display, config, 0, attributes);
        }

        // For a version of OpenGL ES. 0 if there's none.
        nint ChooseConfig(int versionBit)
        {
            int* attributes = stackalloc int[]
            {
                EGL_RENDERABLE_TYPE, versionBit, EGL_SURFACE_TYPE, EGL_WINDOW_BIT | EGL_PBUFFER_BIT,
                EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_NONE
            };

            const int MaxConfigs = 64;

            nint* configs = stackalloc nint[MaxConfigs];
            int count;

            if ((eglChooseConfig(display, attributes, configs, MaxConfigs, &count) == EGL_FALSE) || (count == 0))
                return 0;

            // The sizes asked for are the least, and more bits come first: 8 of each, if there is one, best without alpha
            nint withAlpha = 0;

            for (int i = 0; i < count; i++)
            {
                if ((Get(configs[i], EGL_RED_SIZE) != 8) || (Get(configs[i], EGL_GREEN_SIZE) != 8) || (Get(configs[i], EGL_BLUE_SIZE) != 8))
                    continue;

                if (Get(configs[i], EGL_ALPHA_SIZE) == 0) return configs[i];

                if (withAlpha == 0) withAlpha = configs[i];
            }

            return (withAlpha != 0) ? withAlpha : configs[0];
        }

        int Get(nint someConfig, int attribute)
        {
            int value = 0;

            eglGetConfigAttrib(display, someConfig, attribute, &value);

            return value;
        }

        /// <summary>Draws into a view's surface from now on. Leaves the context current.</summary>
        public void SetSurface(Android.Views.Surface surface)
        {
            ClearSurface();

            window = ANativeWindow_fromSurface(JNIEnv.Handle, surface.Handle);

            if (window == 0) throw new InvalidOperationException("The view's surface isn't valid");

            ANativeWindow_setBuffersGeometry(window, 0, 0, Get(config, EGL_NATIVE_VISUAL_ID));

            windowSurface = eglCreateWindowSurface(display, config, window, null);

            if (windowSurface == 0)
            {
                Exception exception = Failed("no surface for the view");

                ClearSurface();

                throw exception;
            }

            GC.KeepAlive(surface);

            MakeCurrent();
        }

        /// <summary>The view's surface is going away: nothing uses it once this returns. Leaves the context current.</summary>
        public void ClearSurface()
        {
            if (windowSurface != 0)
            {
                nint old = windowSurface;

                windowSurface = 0;

                // A surface that is current isn't really gone
                MakeCurrent();

                eglDestroySurface(display, old);
            }

            if (window != 0)
            {
                ANativeWindow_release(window);

                window = 0;
            }
        }

        public override bool IsCurrent => (context != 0) && (eglGetCurrentContext() == context);

        public override void MakeCurrent()
        {
            nint surface = (windowSurface != 0) ? windowSurface : ownSurface;

            if (eglMakeCurrent(display, surface, surface, context) != EGL_FALSE) return;

            int error = eglGetError();

            // Whoever draws finds out from IsLost: OpenGL's calls do nothing until then
            if (error == EGL_CONTEXT_LOST)
                IsLost = true;
            else
                throw Failed("can't be made current", error);
        }

        public override void Release()
        {
            if (IsCurrent) eglMakeCurrent(display, 0, 0, 0);
        }

        public override void SwapBuffers()
        {
            if (windowSurface == 0) return;

            if (eglSwapBuffers(display, windowSurface) != EGL_FALSE) return;

            // Other errors are the surface's, which is then about to be replaced
            if (eglGetError() == EGL_CONTEXT_LOST) IsLost = true;
        }

        public override bool SetSwapInterval(int interval) => eglSwapInterval(display, interval) != EGL_FALSE;

        public override nint GetProcAddress(string name)
        {
            // The library first: eglGetProcAddress needn't know OpenGL's own functions before EGL 1.5
            return NativeLibrary.TryGetExport(library, name, out nint address) ? address : eglGetProcAddress(name);
        }

        public override void Dispose()
        {
            if (context == 0) return;

            ClearSurface();
            Release();

            if (ownSurface != 0) eglDestroySurface(display, ownSurface);

            eglDestroyContext(display, context);

            context = 0;
        }

        static InvalidOperationException Failed(string what) => Failed(what, eglGetError());

        static InvalidOperationException Failed(string what, int error) =>
            new InvalidOperationException("OpenGL ES: " + what + ((error != EGL_SUCCESS) ? $" (EGL error 0x{error:x})" : ""));
    }
}
