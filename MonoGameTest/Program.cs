using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // --check-children <folder>: child windows, checked by themselves (for CI)
            int? children = ChildCheck.Run(args);

            if (children != null)
                return children.Value;

            MonoGameLayout layout = new MonoGameLayout();

            // --scale 1.3: the layout's own zoom, to try other image densities without changing the display's scale
            int scaleArg = Array.IndexOf(args, "--scale");

            if ((scaleArg >= 0) && (scaleArg + 1 < args.Length))
                layout.Scale = float.Parse(args[scaleArg + 1], System.Globalization.CultureInfo.InvariantCulture);

            using var window = new LayoutWindow("UILayout Test", 800, 600, layout);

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
