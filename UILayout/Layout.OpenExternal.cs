using System;
using System.Diagnostics;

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
#if ANDROID
                Android.Content.Intent intent = new Android.Content.Intent(Android.Content.Intent.ActionView, Android.Net.Uri.Parse(target));

                // Needed when it isn't started from an activity
                intent.AddFlags(Android.Content.ActivityFlags.NewTask);

                Android.App.Application.Context.StartActivity(intent);
#else
                // xdg-open on Linux
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
#endif
            }
            catch (Exception ex)
            {
                ShowContinuePopup("Couldn't open " + target + ":\n" + ex.Message);
            }
        }
    }
}
