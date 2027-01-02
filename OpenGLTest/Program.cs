using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // --check-contexts <folder>: OpenGL contexts in child windows, checked by themselves (for CI). --contexts: the same
            // windows, to look at.
            int contexts = Array.IndexOf(args, "--check-contexts");

            if ((contexts >= 0) && (contexts + 1 < args.Length))
                return new ContextCheck(args[contexts + 1]).Run();

            if (Array.IndexOf(args, "--contexts") >= 0)
                return new ContextCheck(null).Run();

            // --check-children <folder>: child windows, checked by themselves (for CI)
            int? children = ChildCheck.Run(args);

            if (children != null)
                return children.Value;

            GpuLayout layout = new GpuLayout { ImageAssembly = typeof(Program).Assembly };

            // --scale 1.3: the layout's own zoom, to try other image densities without changing the display's scale
            int scaleArg = Array.IndexOf(args, "--scale");

            if ((scaleArg >= 0) && (scaleArg + 1 < args.Length))
                layout.Scale = float.Parse(args[scaleArg + 1], System.Globalization.CultureInfo.InvariantCulture);

            using var window = new LayoutWindow("UILayout Test", 800, 600, layout);

            // Drawn only when something changes, which shows a control that doesn't mark itself dirty (it keeps its old look).
            // --redraw-always: every tick, as by default, to compare
            window.Host.RedrawOnlyWhenDirty = Array.IndexOf(args, "--redraw-always") < 0;

            var test = new UILayout.Test.LayoutTest();

            layout.RootUIElement = test;

            // The window fits the test layout
            window.ResizeToLayout();

            // --check <folder>: the window checked by itself (for CI)
            int? result = UILayout.Test.WindowCheck.Run(args, window, test);

            if (result != null)
                return result.Value;

            window.Run();

            return 0;
        }
    }
}
