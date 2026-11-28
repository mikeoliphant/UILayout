using System;

namespace UILayout
{
    class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            MonoGameLayout layout = new MonoGameLayout();

            using var window = new LayoutWindow("UILayout Test", 800, 600, layout);

            layout.RootUIElement = new UILayout.Test.LayoutTest();

            // The window fits the test layout
            window.ResizeToLayout();

            window.Run();
        }
    }
}
