using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            SkiaLayout layout = new SkiaLayout();

            using var window = new LayoutWindow("UILayout Skia Test", 800, 600, layout);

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
