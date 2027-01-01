using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UILayout.Windowing;

namespace UILayout.Test
{
    /// <summary>
    /// The test apps' --check: runs the test layout in its real window and checks what the window does (size, place,
    /// state, fullscreen, and on macOS typing, the mouse and the clipboard too), with screenshots to look at. For CI, where
    /// nobody is at the keyboard: it's how macOS is tested. Input is only made on macOS, as events in this app's own queue.
    /// It uses the clipboard.
    /// </summary>
    public class WindowCheck : IInputTarget
    {
        const double Timeout = 90;

        readonly LayoutWindow window;
        readonly LayoutTest test;
        readonly string folder;

        readonly List<WindowInputEvent> events = new List<WindowInputEvent>();
        int failures;
        int stateChanges;
        int ticks;
        bool closeAsked;

        WindowCheck(LayoutWindow window, LayoutTest test, string folder)
        {
            this.window = window;
            this.test = test;
            this.folder = folder;
        }

        NativeWindow Native => window.Window;

        IInputTarget inputTarget;

        /// <summary>Runs the window with the checks the arguments ask for: --check, --check-dialog or --check-retina (which
        /// switches the display's mode while it runs), and a folder for the screenshots. Returns the process's exit code, or null without either.</summary>
        public static int? Run(string[] args, LayoutWindow window, LayoutTest test)
        {
            int check = Array.IndexOf(args, "--check");
            int dialog = Array.IndexOf(args, "--check-dialog");
            int retina = Array.IndexOf(args, "--check-retina");
            int index = Math.Max(Math.Max(check, dialog), retina);

            if ((index < 0) || (index + 1 >= args.Length)) return null;

            string folder = Path.GetFullPath(args[index + 1]);

            Directory.CreateDirectory(folder);

            var run = new WindowCheck(window, test, folder);

            if (check >= 0) MeasureLoop();

            return run.Run((dialog >= 0) ? run.DialogSteps() : (retina >= 0) ? run.RetinaSteps() : run.Steps());
        }

        public bool HandleInput(in WindowInputEvent e)
        {
            events.Add(e);

            return inputTarget.HandleInput(e);
        }

        int Run(IEnumerable<double> steps)
        {
            // Something that hangs ends here, with what was checked until then
            var watchdog = new Thread(() =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(Timeout));

                Console.WriteLine("FAILED: not done after " + Timeout + " seconds");

                Environment.Exit(3);
            })
            { IsBackground = true };

            watchdog.Start();

            // Seen here, then the layout's as before
            inputTarget = Native.InputTarget;
            Native.InputTarget = this;

            Native.StateChanged += state => stateChanges++;

            window.CloseHandler = () =>
            {
                closeAsked = true;

                return true;
            };

            // One step after another, each saying how long to wait for the next
            IEnumerator<double> step = steps.GetEnumerator();
            Stopwatch clock = Stopwatch.StartNew();
            double next = 1.5;

            using (WindowLoop.StartTimer(TimeSpan.FromMilliseconds(10), elapsed =>
            {
                ticks++;

                if (clock.Elapsed.TotalSeconds < next) return;

                next = double.PositiveInfinity; // a step can take a while

                next = step.MoveNext() ? (clock.Elapsed.TotalSeconds + step.Current) : double.PositiveInfinity;
            }))
            {
                window.Run();
            }

            Check(closeAsked, "the window asked before closing");

            Console.WriteLine((failures == 0) ? "All passed" : (failures + " FAILED"));

            return (failures == 0) ? 0 : 1;
        }

        // The timers' pace without a window showing, and the system's own: what the ones below are compared with
        static void MeasureLoop()
        {
            Stopwatch clock = Stopwatch.StartNew();

            for (int i = 0; i < 50; i++) Thread.Sleep(1);

            Console.WriteLine("Sleep(1): " + (clock.Elapsed.TotalMilliseconds / 50).ToString("0.0") + " ms");

            CountLoop("Timer without a window");

            if (OperatingSystem.IsMacOS())
            {
                using (MacEvents.BeginActivity()) CountLoop("Timer without a window, latency critical");

                MacEvents.MeasureWaits(Console.WriteLine);

                CountLoop("Timer without a window, at user interactive priority");
            }
        }

        static void CountLoop(string what)
        {
            int count = 0;

            using (WindowLoop.StartTimer(TimeSpan.FromMilliseconds(10), elapsed => count++))
            using (WindowLoop.StartTimer(TimeSpan.FromSeconds(1), elapsed => WindowLoop.Quit()))
            {
                WindowLoop.Run();
            }

            Console.WriteLine(what + ": " + count + " ticks of 10 ms in a second");
        }

        static double ProcessorSeconds => Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;

        void Check(bool ok, string what)
        {
            if (!ok) failures++;

            Console.WriteLine((ok ? "ok      " : "FAILED  ") + what);
        }

        void CheckEqual<T>(T expected, T actual, string what)
        {
            Check(EqualityComparer<T>.Default.Equals(expected, actual), what + ": " + actual + (expected.Equals(actual) ? "" : ", not " + expected));
        }

        // Whole points on a Retina display: a pixel or two more than asked for
        void CheckNear(int expected, int actual, string what)
        {
            Check(Math.Abs(expected - actual) <= 2, what + ": " + actual + " for " + expected);
        }

        IEnumerable<double> Steps()
        {
            Console.WriteLine("Window type " + Native.WindowType + ", scale " + Native.Scale + ", client area " +
                Native.ClientWidth + " x " + Native.ClientHeight + ", at " + Native.ClientPosition + ", work area " +
                Native.WorkArea + ", frame " + Native.FrameInsets + ", layout scale " + Layout.Current.TotalScale);

            Check(Native.Handle != IntPtr.Zero, "it has a handle");
            Check(Native.Scale >= 1, "the scale is 1 or more");
            Check((Native.WorkArea.Width > 100) && (Native.WorkArea.Height > 100), "there is a work area");
            Check(Native.FrameInsets.Top > 0, "there is a title bar");
            CheckEqual(WindowState.Normal, Native.State, "state");

            int start = ticks;
            double busy = ProcessorSeconds;

            yield return 1;

            int count = ticks - start;

            Console.WriteLine("Timer: " + count + " ticks of 10 ms in a second, processor time " + (ProcessorSeconds - busy).ToString("0.00") + " s");

            if (OperatingSystem.IsMacOS())
            {
                IDisposable activity = MacEvents.BeginActivity();

                start = ticks;
                busy = ProcessorSeconds;

                yield return 1;

                Console.WriteLine("Timer, latency critical: " + (ticks - start) + " ticks, processor time " + (ProcessorSeconds - busy).ToString("0.00") + " s");

                activity.Dispose();
            }

            // Only that they run: GitHub's Macs take 30 ms for a plain wait of 10
            Check(count > 10, "timers run");

            Screenshot("start");

            if (OperatingSystem.IsMacOS())
            {
                foreach (double wait in InputSteps()) yield return wait;

                Screenshot("typed");
            }

            // Size
            int width = Native.ClientWidth, height = Native.ClientHeight;

            Native.SetClientSize(width - 100, height - 60);

            yield return 0.5;

            CheckNear(width - 100, Native.ClientWidth, "width after resizing");
            CheckNear(height - 60, Native.ClientHeight, "height after resizing");
            Screenshot("smaller");

            // The layout has the window's size
            CheckNear(Native.ClientWidth, (int)Math.Round(Layout.Current.Bounds.Width * Layout.Current.TotalScale), "the layout's width");

            Native.SetClientSize(width, height);

            yield return 0.5;

            // Place
            var work = Native.WorkArea;
            var frame = Native.FrameInsets;

            // A window too tall for there on a small screen is moved up, onto the work area
            int x = work.X + 60, y = Math.Min(work.Y + 80, work.Y + work.Height - height - frame.Bottom);

            Native.SetClientPosition(x, y);

            yield return 0.5;

            CheckNear(x, Native.ClientPosition.X, "left after moving");
            CheckNear(y, Native.ClientPosition.Y, "top after moving");

            Native.SetMinClientSize(300, 200);
            Native.SetMinClientSize(0, 0);

            // State
            foreach (WindowState state in new[] { WindowState.Maximized, WindowState.Normal, WindowState.Minimized, WindowState.Normal })
            {
                stateChanges = 0;

                Native.SetState(state);

                yield return 2;

                CheckEqual(state, Native.State, "state after SetState");
                Check(stateChanges > 0, "StateChanged was raised");

                if (state == WindowState.Maximized)
                    Screenshot("maximized");
            }

            CheckNear(width, Native.ClientWidth, "width when restored");
            CheckNear(height, Native.ClientHeight, "height when restored");

            // Fullscreen
            x = Native.ClientPosition.X;
            y = Native.ClientPosition.Y;

            Check(Native.SetFullscreen(true) && Native.IsFullscreen, "fullscreen");

            yield return 1;

            Check((Native.ClientWidth >= work.Width) && (Native.ClientHeight >= work.Height), "it covers the screen: " +
                Native.ClientWidth + " x " + Native.ClientHeight);
            Screenshot("fullscreen");

            Check(!Native.SetFullscreen(false) && !Native.IsFullscreen, "back from fullscreen");

            yield return 1;

            CheckNear(width, Native.ClientWidth, "width after fullscreen");
            CheckNear(height, Native.ClientHeight, "height after fullscreen");
            CheckNear(x, Native.ClientPosition.X, "left after fullscreen");
            CheckNear(y, Native.ClientPosition.Y, "top after fullscreen");

            Native.SetCursorVisible(false);
            Native.SetCursorVisible(true);

            window.Title = "Done \u00E9";

            yield return 0.5;

            Screenshot("end");

            // As the close button does it, where that can be done from here
            if (OperatingSystem.IsMacOS())
            {
                MacEvents.PerformClose(Native.Handle);
            }
            else
            {
                closeAsked = true;

                window.Close();
            }
        }

        // ---- input (macOS) ----------------------------------------------------------------------------------------

        const int KeyA = 0x00, KeyB = 0x0B, KeyC = 0x08, KeyV = 0x09, KeyZ = 0x06, KeyBackspace = 0x33, KeyLeft = 0x7B, KeyRight = 0x7C;

        const double Pause = 0.25;

        IEnumerable<double> InputSteps()
        {
            Check(Clipboard.SetText("one\ntwo \u00E9\u20AC"), "text put on the clipboard");
            CheckEqual("one\ntwo \u00E9\u20AC", Clipboard.GetText(), "text back from the clipboard");

            TextBox box = test.NameBox;
            RectF bounds = box.ContentBounds;
            float scale = Layout.Current.TotalScale;

            // In the first word
            int x = (int)((bounds.X + 12) * scale), y = (int)((bounds.Y + (bounds.Height / 2)) * scale);

            Check(MacEvents.IsKeyWindow(Native.Handle), "the window has the keyboard");
            CheckEqual(1, events.FindAll(e => e.Type == WindowInputEventType.FocusGained).Count -
                events.FindAll(e => e.Type == WindowInputEventType.FocusLost).Count, "and said so");

            events.Clear();

            Click(x, y);

            yield return 1; // not a double click with the ones below

            WindowInputEvent press = events.Find(e => e.Type == WindowInputEventType.MouseDown);

            CheckNear(x, press.X, "the click's x");
            CheckNear(y, press.Y, "the click's y");
            Check(events.Exists(e => e.Type == WindowInputEventType.MouseUp), "the button was released");
            Check(box.HasFocus, "the click gave the text box the focus");

            // To the end, two characters, one back
            string text = box.GetText();

            CommandKey(KeyRight, "\uF703");

            yield return Pause;

            Check(events.Exists(e => (e.Type == WindowInputEventType.KeyDown) && (e.Key == 0x5B)), "Cmd went down");
            Check(events.Exists(e => (e.Type == WindowInputEventType.KeyUp) && (e.Key == 0x27)), "a key's release with Cmd arrived");

            TypeKey(KeyA, "a");

            yield return Pause;

            Check(events.Exists(e => (e.Type == WindowInputEventType.KeyDown) && (e.Key == 'A')), "the A key");
            Check(events.Exists(e => (e.Type == WindowInputEventType.Text) && (e.Character == 'a')), "the letter a");

            TypeKey(KeyB, "b");

            yield return Pause;

            TypeKey(KeyBackspace, "\u007F");

            yield return Pause;

            CheckEqual(text + "a", box.GetText(), "typed at the end, and one deleted");

            // To the start
            CommandKey(KeyLeft, "\uF702");

            yield return Pause;

            TypeKey(KeyZ, "z");

            yield return Pause;

            CheckEqual("z" + text + "a", box.GetText(), "typed at the start");

            // A word copied, and pasted at the end
            Click(x, y);
            yield return 0.1;
            Click(x, y);
            yield return Pause;

            CommandKey(KeyC, "c");

            yield return Pause;

            string word = ("z" + text).Split(' ')[0];

            CheckEqual(word, Clipboard.GetText(), "Cmd+C of a word double-clicked");

            CommandKey(KeyRight, "\uF703");

            yield return Pause;

            CommandKey(KeyV, "v");

            yield return Pause;

            CheckEqual("z" + text + "a" + word, box.GetText(), "Cmd+V");

            // The wheel and a trackpad
            events.Clear();

            MacEvents.Scroll(Native.Handle, 1, lines: true);
            MacEvents.Scroll(Native.Handle, -20, lines: false);

            yield return Pause;

            List<WindowInputEvent> wheel = events.FindAll(e => e.Type == WindowInputEventType.MouseWheel);

            CheckEqual(2, wheel.Count, "wheel events");

            if (wheel.Count == 2)
            {
                Check(wheel[0].WheelDelta > 0, "a notch up: " + wheel[0].WheelDelta);
                Check(wheel[1].WheelDelta < 0, "a trackpad down: " + wheel[1].WheelDelta);
            }
        }

        void Click(int x, int y)
        {
            MacEvents.Mouse(Native.Handle, 1, x / Native.Scale, y / Native.Scale); // NSEventTypeLeftMouseDown
            MacEvents.Mouse(Native.Handle, 2, x / Native.Scale, y / Native.Scale); // NSEventTypeLeftMouseUp
        }

        void TypeKey(int code, string characters)
        {
            MacEvents.Key(Native.Handle, 10, code, characters, 0); // NSEventTypeKeyDown

            After(60, () => MacEvents.Key(Native.Handle, 11, code, characters, 0)); // NSEventTypeKeyUp
        }

        // Releases come a little later, as a finger's do: the layout looks at the keys once a frame
        static void After(int milliseconds, Action action)
        {
            WindowTimer timer = null;

            timer = WindowLoop.StartTimer(TimeSpan.FromMilliseconds(milliseconds), elapsed =>
            {
                timer.Dispose();

                action();
            });
        }

        void CommandKey(int code, string characters)
        {
            const int leftCommand = 0x37;
            const uint command = (1 << 20) | 0x8; // NSEventModifierFlagCommand, the left one

            MacEvents.Key(Native.Handle, 12, leftCommand, "", command); // NSEventTypeFlagsChanged
            MacEvents.Key(Native.Handle, 10, code, characters, command);

            After(60, () => MacEvents.Key(Native.Handle, 11, code, characters, command));
            After(100, () => MacEvents.Key(Native.Handle, 12, leftCommand, "", 0));
        }

        // ---- the file dialog (macOS) ------------------------------------------------------------------------------

        // Opened as an app does, from a frame; another thread cancels or accepts them
        IEnumerable<double> DialogSteps()
        {
            if (OperatingSystem.IsMacOS())
            {
                string folder = Directory.CreateTempSubdirectory("dialog-check").FullName;

                Check(Dialog("dialog", false, () => Layout.Current.GetFile(folder, "Wave Files", "wav")) == null, "the file dialog was cancelled");
                Check(Dialog("dialog-folder", false, () => Layout.Current.GetFolder(folder)) == null, "the folder dialog was cancelled");

                string file = Dialog("dialog-save", true, () => Layout.Current.GetSaveFile(folder, "check", "Wave Files", "wav"));

                Check(Path.GetFileName(file) == "check.wav", "the save dialog gave the name, with its extension: " + file);
                Check(Path.GetFileName(Path.GetDirectoryName(file)) == Path.GetFileName(folder), "the save dialog started in the folder");

                Directory.Delete(folder);

                int start = ticks;

                yield return 1;

                Check(ticks > start, "the window goes on after it");
                Screenshot("after-dialog");
            }

            closeAsked = true;

            window.Close();
        }

        // Shows a dialog, takes a screenshot of it, and closes it
        string Dialog(string name, bool accept, Func<string> show)
        {
            using var closed = new ManualResetEventSlim();

            var close = new Thread(() =>
            {
                Thread.Sleep(3000);

                Screenshot(name);

                if (accept)
                {
                    MacEvents.AcceptModal();

                    // Not left open if that did nothing
                    if (closed.Wait(5000))
                        return;
                }

                MacEvents.AbortModal();
            });

            close.Start();

            Stopwatch clock = Stopwatch.StartNew();
            string path = show();

            closed.Set();

            Check(clock.Elapsed.TotalSeconds > 2, name + " was open");

            close.Join();

            return path;
        }

        // ---- a Retina display (macOS) -----------------------------------------------------------------------------

        // The display switched to a mode with two pixels a point, and back, with the window open: its size in points stays
        IEnumerable<double> RetinaSteps()
        {
            if (OperatingSystem.IsMacOS())
            {
                int width = Native.ClientWidth, height = Native.ClientHeight;
                double scale = Native.Scale;

                if (MacEvents.SetRetinaMode(Console.WriteLine))
                {
                    yield return 3;

                    CheckEqual(2.0, Native.Scale, "scale");
                    CheckEqual(2 * Layout.Current.Scale, Layout.Current.TotalScale, "the layout's scale");
                    CheckNear((int)(width * 2 / scale), Native.ClientWidth, "width in pixels");
                    CheckNear((int)(height * 2 / scale), Native.ClientHeight, "height in pixels");
                    Screenshot("retina");

                    // Input is in pixels too
                    RectF bounds = test.NameBox.ContentBounds;
                    float layoutScale = Layout.Current.TotalScale;

                    Click((int)((bounds.X + 12) * layoutScale), (int)((bounds.Y + (bounds.Height / 2)) * layoutScale));

                    yield return Pause;

                    Check(test.NameBox.HasFocus, "a click finds the text box");

                    MacEvents.RestoreMode();

                    yield return 3;

                    CheckEqual(scale, Native.Scale, "scale back");
                    CheckNear(width, Native.ClientWidth, "width back");
                    CheckNear(height, Native.ClientHeight, "height back");
                    Screenshot("retina-back");
                }
                else
                {
                    Console.WriteLine("The display has no Retina mode: not checked");
                }
            }

            closeAsked = true;

            window.Close();
        }

        // ---- screenshots ------------------------------------------------------------------------------------------

        // The whole screen, by the system's own program (macOS only)
        void Screenshot(string name)
        {
            if (!OperatingSystem.IsMacOS()) return;

            string path = Path.Combine(folder, name + ".png");

            using Process process = Process.Start("/usr/sbin/screencapture", ["-x", path]);

            process.WaitForExit(10000);

            Console.WriteLine("        " + name + ".png" + (File.Exists(path) ? "" : ": no screenshot"));
        }
    }
}
