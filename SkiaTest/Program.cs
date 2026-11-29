using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            SkiaLayout layout = new SkiaLayout();

            using var window = new LayoutWindow("UILayout Skia Test", 800, 600, layout);

            layout.RootUIElement = new UILayout.Test.LayoutTest();

            // The window fits the test layout
            window.ResizeToLayout();

            window.Run();
        }
    }
}
