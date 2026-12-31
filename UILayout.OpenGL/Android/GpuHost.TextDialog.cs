using System.Threading.Tasks;
using Android.Content;
using UILayout.Windowing;

namespace UILayout
{
    // Text input on Android: a dialog of the system's, with its keyboard
    public partial class GpuHost
    {
        /// <summary>The activity dialogs show over.</summary>
        public Context TextDialogContext { get; set; }

        /// <summary>Asks for a line of text. The result is null if it was cancelled. Call on the UI thread.</summary>
        public Task<string> ShowTextDialog(string title, string defaultText) => AndroidTextDialog.Show(TextDialogContext, title, defaultText);
    }
}
