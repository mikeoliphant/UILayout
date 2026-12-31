using System;

namespace UILayout
{
    public partial class Layout
    {
        /// <summary>
        /// Opens a web page, folder or file in the program the system has for it (on Android, web pages only). If that fails, a
        /// popup says so.
        /// </summary>
        /// <param name="target">The page's address, or the path.</param>
        public virtual void OpenExternal(string target)
        {
            try
            {
                Windowing.ExternalPrograms.Open(target);
            }
            catch (Exception ex)
            {
                ShowContinuePopup("Couldn't open " + target + ":\n" + ex.Message);
            }
        }
    }
}
