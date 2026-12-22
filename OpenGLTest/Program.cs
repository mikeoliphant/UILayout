using System;
using UILayout.Windowing;

namespace UILayout
{
    class Program
    {
        // --check <folder>: checks itself and closes (screenshots go to the folder, where there are any). Otherwise the
        // windows stay open to look at.
        [STAThread]
        static int Main(string[] args)
        {
            int index = Array.IndexOf(args, "--check");

            string folder = ((index >= 0) && (index + 1 < args.Length)) ? args[index + 1] : null;

            return new ContextCheck(folder).Run();
        }
    }
}
