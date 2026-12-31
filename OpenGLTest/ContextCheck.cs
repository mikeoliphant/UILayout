using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Threading;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Two child windows in a top-level one, each drawn into by an OpenGL context of its own, as an application that hosts
    /// plugin editors has them. The lower one is drawn by a second copy of these assemblies in a load context of its own, as
    /// a plugin is. Checks what was drawn (read back before it's shown) after each change to the windows, and what's on the
    /// screen where a program can look (macOS, X11).
    /// </summary>
    class ContextCheck
    {
        const double Timeout = 90, Pause = 0.3;
        const int Width = 600, ContentHeight = 360, StripHeight = 60;

        const uint ContentTint = 0xFFFFFFFF, StripTint = 0xFF808080; // the strip's colors are half as bright

        static readonly uint[] Quarters = [0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF];

        class PluginContext : AssemblyLoadContext
        {
            [UnconditionalSuppressMessage("Trimming", "IL2026")] // as for OpenStrip
            protected override Assembly Load(AssemblyName name)
            {
                string path = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");

                return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
            }
        }

        readonly string folder;
        readonly Stopwatch clock = Stopwatch.StartNew();

        NativeWindow window, content, strip;
        QuadRenderer contentRenderer;
        Func<int, int, uint[]> drawStrip;
        Action closeStrip;
        uint[] contentColors, stripColors;
        bool contentOnThread;
        int failures;

        public ContextCheck(string folder)
        {
            this.folder = (folder != null) ? Path.GetFullPath(folder) : null;
        }

        public int Run()
        {
            if (folder != null)
            {
                Directory.CreateDirectory(folder);

                // Something that hangs ends here, with what was checked until then
                new Thread(() =>
                {
                    Thread.Sleep(TimeSpan.FromSeconds(Timeout));

                    Console.WriteLine("FAILED: not done after " + Timeout + " seconds");

                    Environment.Exit(3);
                })
                { IsBackground = true }.Start();
            }

            window = NativeWindow.CreateTopLevel("OpenGL child windows", Width, ContentHeight + StripHeight, true);
            strip = window.CreateChild(0, ContentHeight, Width, StripHeight);
            content = window.CreateChild(0, 0, Width, ContentHeight);

            window.Closed += WindowLoop.Quit;

            contentRenderer = OpenContent();

            Console.WriteLine(contentRenderer.Description + ", scale " + window.Scale);

            OpenStrip();

            Check(contentRenderer.Context.IsCurrent == false, "the strip's context took the thread");

            IEnumerator<double> step = Steps().GetEnumerator();
            double next = clock.Elapsed.TotalSeconds + 1;

            using (WindowLoop.StartTimer(TimeSpan.FromSeconds(1 / 60.0), _ =>
            {
                Draw();

                if ((folder == null) || (clock.Elapsed.TotalSeconds < next)) return;

                next = double.PositiveInfinity; // a step can take a while

                next = step.MoveNext() ? (clock.Elapsed.TotalSeconds + step.Current) : double.PositiveInfinity;
            }))
            {
                window.Show();

                WindowLoop.Run();
            }

            Console.WriteLine((failures == 0) ? "All passed" : (failures + " FAILED"));

            return (failures == 0) ? 0 : 1;
        }

        QuadRenderer OpenContent() => new QuadRenderer(content.WindowType, content.Handle, ContentTint);

        // A second copy of the library, as another plugin has: not something a trimmed app can do, and this check isn't run in one
        [UnconditionalSuppressMessage("Trimming", "IL2026")]
        [UnconditionalSuppressMessage("Trimming", "IL2075")]
        void OpenStrip()
        {
            Assembly copy = new PluginContext().LoadFromAssemblyPath(typeof(QuadRenderer).Assembly.Location);
            Type renderer = copy.GetType(typeof(QuadRenderer).FullName);

            if (renderer == typeof(QuadRenderer)) throw new InvalidOperationException("Not a second copy");

            var opened = ((Func<int, int, uint[]>, Action))renderer.GetMethod(nameof(QuadRenderer.Open)).Invoke(null,
                [(int)strip.WindowType, strip.Handle, StripTint]);

            (drawStrip, closeStrip) = opened;
        }

        void Draw()
        {
            if ((contentRenderer != null) && !contentOnThread) contentColors = contentRenderer.Draw(content.ClientWidth, content.ClientHeight);

            if (drawStrip != null) stripColors = drawStrip(strip.ClientWidth, strip.ClientHeight);
        }

        IEnumerable<double> Steps()
        {
            CheckBoth("start");

            // Creating a context leaves the current one alone. A second one for the same window, too.
            contentRenderer.Context.MakeCurrent();

            using (GLContext second = GLContext.Create(content))
                Check(contentRenderer.Context.IsCurrent && !second.IsCurrent, "another context leaves the current one alone");

            Check(contentRenderer.Context.IsCurrent, "and when it's disposed");

            contentRenderer.Context.Release();

            Check(!contentRenderer.Context.IsCurrent, "released");

            yield return Pause;

            CheckBoth("again");

            // Size and place
            content.SetClientSize(Width, ContentHeight - 100);
            strip.SetPosition(0, ContentHeight - 100);
            strip.SetClientSize(Width, StripHeight + 100);

            yield return Pause;

            CheckBoth("resized");

            window.SetClientSize(Width + 80, ContentHeight + StripHeight + 60);
            content.SetClientSize(Width + 80, ContentHeight);
            strip.SetPosition(0, ContentHeight);
            strip.SetClientSize(Width + 80, StripHeight + 60);

            yield return Pause;

            CheckBoth("larger");

            strip.Hide();

            yield return Pause;

            strip.Show();

            yield return Pause;

            CheckBoth("hidden-and-shown");

            Check(content.SetFullscreen(true), "the content is fullscreen");

            yield return 1;

            CheckColors(contentColors, 0xFF, "the content, fullscreen (" + content.ClientWidth + " x " + content.ClientHeight + ")");
            CheckScreen(content, 0xFF, "fullscreen");

            content.SetFullscreen(false);

            yield return 1;

            CheckBoth("after-fullscreen");

            // A context goes to another thread and back, both drawing meanwhile
            if (!OperatingSystem.IsMacOS())
            {
                contentRenderer.Context.Release();
                contentOnThread = true;

                Exception failure = null;
                int frames = 0;
                int width = content.ClientWidth, height = content.ClientHeight;

                var thread = new Thread(() =>
                {
                    try
                    {
                        contentRenderer.Context.MakeCurrent();

                        // Not everywhere: software OpenGL on X11 doesn't have it
                        if (!contentRenderer.Context.SetSwapInterval(1)) Console.WriteLine("        no vsync here");

                        var time = Stopwatch.StartNew();

                        for (; frames < 60; frames++) contentColors = contentRenderer.Draw(width, height);

                        Console.WriteLine("        60 frames: " + time.ElapsedMilliseconds + " ms");

                        contentRenderer.Context.SetSwapInterval(0);
                        contentRenderer.Context.Release();
                    }
                    catch (Exception e)
                    {
                        failure = e;
                    }
                });

                thread.Start();

                while (thread.IsAlive) yield return 0.05;

                contentOnThread = false;

                Check((failure == null) && (frames == 60), "drawn on a render thread" + ((failure != null) ? (": " + failure.Message) : ""));

                yield return Pause;

                CheckBoth("after-thread");
            }

            // Closed and opened again on the same windows
            for (int i = 0; i < 5; i++)
            {
                contentRenderer.Dispose();
                contentRenderer = OpenContent();

                closeStrip();
                OpenStrip();

                Draw();
            }

            yield return Pause;

            CheckBoth("reopened");

            closeStrip();
            drawStrip = null;
            strip.Dispose();

            yield return Pause;

            CheckColors(contentColors, 0xFF, "the content, with the strip closed");

            contentRenderer.Dispose();
            contentRenderer = null;
            window.Dispose();

            WindowLoop.Quit(); // on X11 a window closed by its program doesn't say so
        }

        // ---- what was drawn ------------------------------------------------------------------------------------------

        void Check(bool ok, string what)
        {
            if (!ok) Interlocked.Increment(ref failures);

            Console.WriteLine((ok ? "ok      " : "FAILED  ") + what);
        }

        void CheckBoth(string name)
        {
            CheckColors(contentColors, 0xFF, "the content, " + name);
            CheckColors(stripColors, 0x80, "the strip, " + name);

            Screenshot(name);
            CheckScreen(content, 0xFF, null);
            CheckScreen(strip, 0x80, null);
        }

        void CheckColors(uint[] colors, uint brightness, string what)
        {
            uint[] expected = Expected(brightness);

            Check(colors.SequenceEqual(expected), what + ": " + string.Join(" ", colors.Select(c => c.ToString("X6"))));
        }

        static uint[] Expected(uint brightness) => Quarters.Select(c => c & ((brightness << 16) | (brightness << 8) | brightness)).ToArray();

        // ---- what's on the screen ------------------------------------------------------------------------------------

        // The display's color profile (macOS) changes the colors a little
        const int Tolerance = 90;

        uint[] screen;
        int screenWidth, screenHeight;

        // name: takes a new screenshot first
        void CheckScreen(NativeWindow child, uint brightness, string name)
        {
            if (name != null) Screenshot(name);

            if (screen == null) return;

            var (left, top) = child.ClientPosition;
            int width = child.ClientWidth, height = child.ClientHeight;
            uint[] expected = Expected(brightness);
            string found = "";
            bool ok = true;

            for (int i = 0; i < 4; i++)
            {
                int x = left + ((i % 2 == 0) ? (width / 4) : (width * 3 / 4)), y = top + ((i < 2) ? (height / 4) : (height * 3 / 4));

                if ((x < 0) || (y < 0) || (x >= screenWidth) || (y >= screenHeight))
                {
                    ok = false;
                    found += " outside";

                    continue;
                }

                uint color = screen[(y * screenWidth) + x];

                found += " " + color.ToString("X6");

                for (int shift = 0; shift < 24; shift += 8)
                    ok &= Math.Abs((int)((color >> shift) & 0xFF) - (int)((expected[i] >> shift) & 0xFF)) <= Tolerance;
            }

            Check(ok, "  on the screen:" + found);
        }

        void Screenshot(string name)
        {
            screen = null;

            if (OperatingSystem.IsMacOS()) ScreenshotMac(name);
            else if (OperatingSystem.IsLinux()) ScreenshotX11();
        }

        void ScreenshotMac(string name)
        {
            Run("/usr/sbin/screencapture", "-x", Path.Combine(folder, name + ".png")); // to look at

            string path = Path.Combine(folder, name + ".bmp");

            Run("/usr/bin/sips", "-s", "format", "bmp", Path.Combine(folder, name + ".png"), "--out", path);

            if (!File.Exists(path))
            {
                Check(false, "  no screenshot");

                return;
            }

            byte[] file = File.ReadAllBytes(path);

            File.Delete(path);

            int start = BitConverter.ToInt32(file, 10), height = BitConverter.ToInt32(file, 22), bytes = BitConverter.ToInt16(file, 28) / 8;

            screenWidth = BitConverter.ToInt32(file, 18);
            screenHeight = Math.Abs(height);
            screen = new uint[screenWidth * screenHeight];

            int stride = ((screenWidth * bytes) + 3) & ~3;

            for (int y = 0; y < screenHeight; y++)
            {
                int row = start + (stride * ((height > 0) ? (screenHeight - 1 - y) : y));

                for (int x = 0; x < screenWidth; x++)
                {
                    int i = row + (x * bytes);

                    screen[(y * screenWidth) + x] = ((uint)file[i + 2] << 16) | ((uint)file[i + 1] << 8) | file[i];
                }
            }
        }

        static void Run(string program, params string[] arguments)
        {
            using Process process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true });

            process.StandardOutput.ReadToEnd();
            process.WaitForExit(10000);
        }

        const string X11 = "libX11.so.6";

        [DllImport(X11)] static extern nint XOpenDisplay(nint name);
        [DllImport(X11)] static extern int XCloseDisplay(nint display);
        [DllImport(X11)] static extern nuint XDefaultRootWindow(nint display);
        [DllImport(X11)] static extern int XDisplayWidth(nint display, int screen);
        [DllImport(X11)] static extern int XDisplayHeight(nint display, int screen);
        [DllImport(X11)]
        static extern nint XGetImage(nint display, nuint drawable, int x, int y, uint width, uint height, nuint planes, int format);
        [DllImport(X11)] static extern nuint XGetPixel(nint image, int x, int y);

        // The root's image has the windows on it as long as nothing composites them (Xvfb)
        void ScreenshotX11()
        {
            nint display = XOpenDisplay(0);

            screenWidth = XDisplayWidth(display, 0);
            screenHeight = XDisplayHeight(display, 0);

            nint image = XGetImage(display, XDefaultRootWindow(display), 0, 0, (uint)screenWidth, (uint)screenHeight, nuint.MaxValue, 2);

            if (image != 0)
            {
                screen = new uint[screenWidth * screenHeight];

                for (int i = 0; i < screen.Length; i++)
                    screen[i] = (uint)XGetPixel(image, i % screenWidth, i / screenWidth) & 0xFFFFFF;
            }

            XCloseDisplay(display);
        }
    }
}
