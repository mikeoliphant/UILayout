using Android.Content;

namespace UILayout.Windowing;

public static partial class ExternalPrograms
{
    /// <summary>
    /// Opens a web page, folder or file in the program the system has for it (on Android, web pages only). It throws if that fails.
    /// </summary>
    /// <param name="target">The page's address, or the path.</param>
    public static void Open(string target)
    {
        Intent intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(target));

        // Needed when it isn't started from an activity
        intent.AddFlags(ActivityFlags.NewTask);

        Android.App.Application.Context.StartActivity(intent);
    }
}
