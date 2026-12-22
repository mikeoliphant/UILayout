using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UILayout.Test;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// --check-children: two child windows in a top-level one, each drawn into by a MonoGameHost of its own, as an
    /// application that hosts plugin editors has them (a content area, and a strip below it). Checks their size, place,
    /// focus, fullscreen and closing, and on macOS what's on the screen (by its colors), the mouse and the keyboard, with
    /// screenshots to look at.
    /// </summary>
    class ChildCheck
    {
        const double Timeout = 90, Pause = 0.4;
        const int Width = 600, ContentHeight = 360, StripHeight = 40;

        static readonly Color ContentColor = new Color(200, 40, 40), StripColor = new Color(40, 40, 200);

        class Child
        {
            public NativeWindow Window;
            public MonoGameHost Host;
            public readonly List<WindowInputEvent> Events = new List<WindowInputEvent>();
            public int Resizes, Closes;

            public Child(NativeWindow parent, int y, int height, Color color)
            {
                Window = parent.CreateChild(0, y, Width, height);
                Host = new MonoGameHost(Window.Handle, Window.ClientWidth, Window.ClientHeight) { ClearColor = color };

                Window.KeepControl();

                Window.Input += (in WindowInputEvent e) =>
                {
                    Events.Add(e);

                    return true;
                };

                Window.Resized += (width, newHeight) =>
                {
                    Resizes++;

                    Host?.Resize(width, newHeight);
                };

                Window.Closed += () => Closes++;
            }

            public int Count(WindowInputEventType type) => Events.FindAll(e => e.Type == type).Count;

            public void CloseHost()
            {
                Host?.Dispose();
                Host = null;
            }
        }

        readonly string folder;

        readonly Stopwatch clock = Stopwatch.StartNew();

        NativeWindow window;
        Child content, strip;
        int failures;

        ChildCheck(string folder)
        {
            this.folder = folder;
        }

        /// <summary>Runs the checks if the arguments ask for them. Returns the process's exit code, or null if they don't.</summary>
        public static int? Run(string[] args)
        {
            int index = Array.IndexOf(args, "--check-children");

            if ((index < 0) || (index + 1 >= args.Length)) return null;

            string folder = Path.GetFullPath(args[index + 1]);

            Directory.CreateDirectory(folder);

            return new ChildCheck(folder).Run();
        }

        int Run()
        {
            // Something that hangs ends here, with what was checked until then
            new Thread(() =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(Timeout));

                Console.WriteLine("FAILED: not done after " + Timeout + " seconds");

                Environment.Exit(3);
            })
            { IsBackground = true }.Start();

            window = NativeWindow.CreateTopLevel("Child windows", Width, ContentHeight + StripHeight, true);

            // The content last: it gets the focus
            strip = new Child(window, ContentHeight, StripHeight, StripColor);
            content = new Child(window, 0, ContentHeight, ContentColor);

            window.Closed += WindowLoop.Quit;

            LogFocus(content, "content");
            LogFocus(strip, "strip");

            IEnumerator<double> step = Steps().GetEnumerator();
            double next = clock.Elapsed.TotalSeconds + 1.5;

            using (WindowLoop.StartTimer(TimeSpan.FromSeconds(1 / 60.0), elapsed =>
            {
                content.Host?.Tick((float)elapsed);
                strip.Host?.Tick((float)elapsed);

                if (clock.Elapsed.TotalSeconds < next) return;

                next = double.PositiveInfinity; // a step can take a while

                next = step.MoveNext() ? (clock.Elapsed.TotalSeconds + step.Current) : double.PositiveInfinity;
            }))
            {
                window.Show();

                WindowLoop.Run();
            }

            CheckEqual(1, content.Closes, "the content closed with its parent");

            Console.WriteLine((failures == 0) ? "All passed" : (failures + " FAILED"));

            return (failures == 0) ? 0 : 1;
        }

        void LogFocus(Child child, string name)
        {
            child.Window.Input += (in WindowInputEvent e) =>
            {
                if ((e.Type == WindowInputEventType.FocusGained) || (e.Type == WindowInputEventType.FocusLost))
                    Console.WriteLine("        " + clock.Elapsed.TotalSeconds.ToString("0.00") + " s: " + name + " " + e.Type);

                return false;
            };
        }

        void LogState(string when)
        {
            if (OperatingSystem.IsMacOS())
                Console.WriteLine("        " + clock.Elapsed.TotalSeconds.ToString("0.00") + " s, " + when + ": " + MacEvents.FocusState(content.Window.Handle));
        }

        void Check(bool ok, string what)
        {
            if (!ok) failures++;

            Console.WriteLine((ok ? "ok      " : "FAILED  ") + what);
        }

        void CheckEqual<T>(T expected, T actual, string what)
        {
            Check(EqualityComparer<T>.Default.Equals(expected, actual), what + ": " + actual + (expected.Equals(actual) ? "" : ", not " + expected));
        }

        IEnumerable<double> Steps()
        {
            Console.WriteLine("Window type " + content.Window.WindowType + ", scale " + window.Scale);

            CheckEqual(window.WindowType, content.Window.WindowType, "a child's type");
            Check((content.Window.Handle != IntPtr.Zero) && (content.Window.Handle != window.Handle), "a child has a handle of its own");
            CheckEqual(window.Scale, content.Window.Scale, "a child's scale");
            CheckEqual((Width, ContentHeight), Size(content), "the content's size");
            CheckEqual((Width, StripHeight), Size(strip), "the strip's size");
            CheckEqual((0, 0), Place(content), "the content's place");
            CheckEqual((0, ContentHeight), Place(strip), "the strip's place");

            // A Mac that has just started can take seconds to activate the application
            LogState("opened");

            for (int i = 0; OperatingSystem.IsMacOS() && (i < 40) && !MacEvents.IsKeyWindow(window.Handle); i++)
                yield return 0.25;

            LogState("ready");

            // As the window opened: the focus is the last child's. The system can take it back while it activates the
            // application.
            CheckEqual(1, content.Count(WindowInputEventType.FocusGained) - content.Count(WindowInputEventType.FocusLost), "the content has the focus");
            CheckEqual(0, strip.Count(WindowInputEventType.FocusGained), "times the strip got the focus");

            CheckColors("start");

            // Focus
            Clear();
            strip.Window.Focus();

            yield return Pause;

            Check((content.Count(WindowInputEventType.FocusLost) == 1) && (strip.Count(WindowInputEventType.FocusGained) == 1), "the focus moved to the strip");

            content.Window.Focus();

            yield return Pause;

            Check((content.Count(WindowInputEventType.FocusGained) == 1) && (strip.Count(WindowInputEventType.FocusLost) == 1), "and back");

            if (OperatingSystem.IsMacOS())
            {
                foreach (double wait in InputSteps()) yield return wait;
            }

            // Size and place: the strip moved up and made higher, over room the content leaves
            Clear();
            content.Window.SetClientSize(Width, ContentHeight - 100);
            strip.Window.SetPosition(0, ContentHeight - 100);
            strip.Window.SetClientSize(Width, StripHeight + 100);

            CheckEqual((Width, ContentHeight - 100), Size(content), "the content's size, resized");
            CheckEqual((Width, StripHeight + 100), Size(strip), "the strip's size, resized");
            CheckEqual((0, ContentHeight - 100), Place(strip), "the strip's place, moved");
            CheckEqual((1, 1), (content.Resizes, strip.Resizes), "times they said so");

            yield return Pause;

            CheckColors("resized");

            // The parent's size doesn't change its children's, or their place
            window.SetClientSize(Width + 80, ContentHeight + StripHeight + 60);

            yield return Pause;

            CheckEqual((Width, ContentHeight - 100), Size(content), "the content's size in a larger window");
            CheckEqual((0, ContentHeight - 100), Place(strip), "the strip's place in it");
            CheckColors("larger-window");

            window.SetClientSize(Width, ContentHeight + StripHeight);
            strip.Window.SetClientSize(Width, StripHeight);
            strip.Window.SetPosition(0, ContentHeight);
            content.Window.SetClientSize(Width, ContentHeight);

            yield return Pause;

            CheckColors("back");

            // Hidden and shown
            strip.Window.Hide();

            yield return Pause;

            Screenshot("strip-hidden");

            strip.Window.Show();

            yield return Pause;

            CheckColors("strip-shown");

            // Fullscreen
            Clear();

            Check(content.Window.SetFullscreen(true) && content.Window.IsFullscreen, "the content is fullscreen");

            yield return 1;

            var work = window.WorkArea;
            var full = Size(content);

            Check((full.Width >= work.Width) && (full.Height >= work.Height), "it covers the screen: " + full);
            Check(content.Resizes > 0, "it said so");
            CheckEqual((Width, ContentHeight + StripHeight), (window.ClientWidth, window.ClientHeight), "its parent's size meanwhile");
            CheckColor(content, full.Width / 2, full.Height / 2, "fullscreen");

            if (OperatingSystem.IsMacOS())
            {
                CheckColor(content, 20, full.Height - 20, null);

                content.Events.Clear();

                Click(content, 700, 500);
                Key(content);

                yield return Pause;

                WindowInputEvent press = content.Events.Find(e => e.Type == WindowInputEventType.MouseDown);

                CheckEqual((700, 500), (press.X, press.Y), "a click there");
                CheckEqual(1, content.Count(WindowInputEventType.Text), "letters typed there");
                CheckEqual(0, content.Count(WindowInputEventType.FocusGained) + content.Count(WindowInputEventType.FocusLost), "focus changes meanwhile");
            }

            Check(!content.Window.SetFullscreen(false) && !content.Window.IsFullscreen, "back from fullscreen");

            yield return 1;

            CheckEqual((Width, ContentHeight), Size(content), "the content's size after fullscreen");
            CheckEqual((0, 0), Place(content), "its place after fullscreen");
            CheckColors("after-fullscreen");

            if (OperatingSystem.IsMacOS())
            {
                LogState("after fullscreen");
                content.Events.Clear();

                Key(content);

                yield return Pause;

                CheckEqual(1, content.Count(WindowInputEventType.Text), "letters typed after fullscreen");
            }

            // Closing
            strip.CloseHost();
            strip.Window.Dispose();

            CheckEqual(1, strip.Closes, "the strip closed");

            yield return Pause;

            CheckColor(content, Width / 2, ContentHeight / 2, "strip-closed");

            content.CloseHost();
            window.Dispose();
        }

        // ---- input (macOS) ------------------------------------------------------------------------------------------

        IEnumerable<double> InputSteps()
        {
            Check(MacEvents.IsKeyWindow(window.Handle), "the window has the keyboard");

            // Moves reach only the child they're over
            Clear();
            Mouse(content, 5, 100, 50); // NSEventTypeMouseMoved

            yield return Pause;

            CheckEqual((1, 0), (content.Count(WindowInputEventType.MouseMove), strip.Count(WindowInputEventType.MouseMove)), "moves over the content");

            Clear();
            Mouse(strip, 5, 100, 20);

            yield return Pause;

            CheckEqual(0, content.Count(WindowInputEventType.MouseMove), "the content's moves over the strip");
            CheckEqual(1, content.Count(WindowInputEventType.MouseLeave), "times the mouse left the content");

            // A click gives the focus
            Clear();
            Click(strip, 120, 15);

            yield return Pause;

            WindowInputEvent press = strip.Events.Find(e => e.Type == WindowInputEventType.MouseDown);

            CheckEqual((120, 15), (press.X, press.Y), "a click in the strip");
            CheckEqual(1, strip.Count(WindowInputEventType.MouseUp), "its release");
            CheckEqual(0, content.Count(WindowInputEventType.MouseDown), "the content's clicks");
            CheckEqual(1, strip.Count(WindowInputEventType.FocusGained), "times it gave the strip the focus");

            Clear();
            Key(strip);

            yield return Pause;

            CheckEqual((0, 1), (content.Count(WindowInputEventType.Text), strip.Count(WindowInputEventType.Text)), "letters typed in the strip");

            // A drag goes on outside of the child it began in
            Clear();
            Mouse(content, 1, 100, 300);
            Mouse(content, 6, 100, 380); // NSEventTypeLeftMouseDragged
            Mouse(content, 2, 100, 380);

            yield return Pause;

            CheckEqual((1, 1), (content.Count(WindowInputEventType.MouseMove), content.Count(WindowInputEventType.MouseUp)), "a drag's move and release over the strip");
            CheckEqual(0, strip.Count(WindowInputEventType.MouseMove) + strip.Count(WindowInputEventType.MouseUp), "of them, the strip's");

            Clear();
            Key(content);

            yield return Pause;

            CheckEqual((1, 0), (content.Count(WindowInputEventType.Text), strip.Count(WindowInputEventType.Text)), "letters typed in the content");
        }

        void Clear()
        {
            foreach (Child child in new[] { content, strip })
            {
                child.Events.Clear();
                child.Resizes = 0;
            }
        }

        static void Mouse(Child child, nuint type, int x, int y) =>
            MacEvents.Mouse(child.Window.Handle, type, x / child.Window.Scale, y / child.Window.Scale);

        static void Click(Child child, int x, int y)
        {
            Mouse(child, 1, x, y);
            Mouse(child, 2, x, y);
        }

        static void Key(Child child)
        {
            MacEvents.Key(child.Window.Handle, 10, 0, "a", 0);
            MacEvents.Key(child.Window.Handle, 11, 0, "a", 0);
        }

        // ---- size, place, colors ------------------------------------------------------------------------------------

        static (int Width, int Height) Size(Child child) => (child.Window.ClientWidth, child.Window.ClientHeight);

        (int X, int Y) Place(Child child)
        {
            var (x, y) = child.Window.ClientPosition;
            var (parentX, parentY) = window.ClientPosition;

            return (x - parentX, y - parentY);
        }

        void CheckColors(string name)
        {
            CheckColor(content, Size(content).Width / 2, Size(content).Height / 2, name);
            CheckColor(content, 5, Size(content).Height - 5, null);
            CheckColor(strip, Size(strip).Width / 2, 5, null);
            CheckColor(strip, Size(strip).Width - 5, Size(strip).Height - 5, null);
        }

        Color[] pixels;
        int pixelsWidth, pixelsHeight;

        // A new screenshot with a name, the last one without. The display's color profile changes the colors a little.
        void CheckColor(Child child, int x, int y, string name)
        {
            if (!OperatingSystem.IsMacOS()) return;

            if (name != null) Screenshot(name);

            string what = ((child == content) ? "the content's" : "the strip's") + " color at " + x + ", " + y;
            var (left, top) = child.Window.ClientPosition;

            x += left;
            y += top;

            if ((pixels == null) || (x < 0) || (y < 0) || (x >= pixelsWidth) || (y >= pixelsHeight))
            {
                Check(false, what + ": not on the screenshot");

                return;
            }

            Color color = pixels[(y * pixelsWidth) + x];

            bool right = (child == content) ? ((color.R > 120) && (color.B < 100)) : ((color.B > 120) && (color.R < 100));

            Check(right, what + ": " + color);
        }

        void Screenshot(string name)
        {
            if (!OperatingSystem.IsMacOS()) return;

            string path = Path.Combine(folder, name + ".png");

            using (Process process = Process.Start("/usr/sbin/screencapture", ["-x", path]))
                process.WaitForExit(10000);

            pixels = null;

            if (File.Exists(path))
            {
                using FileStream file = File.OpenRead(path);
                using Texture2D texture = Texture2D.FromStream(content.Host.GraphicsDevice, file);

                pixelsWidth = texture.Width;
                pixelsHeight = texture.Height;
                pixels = new Color[pixelsWidth * pixelsHeight];

                texture.GetData(pixels);
            }

            Console.WriteLine("        " + name + ".png" + ((pixels != null) ? "" : ": no screenshot"));
        }
    }
}
