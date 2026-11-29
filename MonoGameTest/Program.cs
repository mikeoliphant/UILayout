using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            MonoGameLayout layout = new MonoGameLayout();

            // --scale 1.3: the layout's own zoom, to try other image densities without changing the display's scale
            int scaleArg = Array.IndexOf(args, "--scale");

            if ((scaleArg >= 0) && (scaleArg + 1 < args.Length))
                layout.Scale = float.Parse(args[scaleArg + 1], System.Globalization.CultureInfo.InvariantCulture);

            using var window = new LayoutWindow("UILayout Test", 800, 600, layout);

            layout.RootUIElement = new UILayout.Test.LayoutTest();

            // The window fits the test layout
            window.ResizeToLayout();

            window.Run();
        }
    }
}
