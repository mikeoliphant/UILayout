using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;

namespace UILayout
{
    // Text input on Android: a dialog of the system's, with its keyboard
    public partial class GpuHost
    {
        /// <summary>The activity dialogs show over.</summary>
        public Context TextDialogContext { get; set; }

        /// <summary>Asks for a line of text. The result is null if it was cancelled. Call on the UI thread.</summary>
        public Task<string> ShowTextDialog(string title, string defaultText)
        {
            TaskCompletionSource<string> result = new TaskCompletionSource<string>();

            EditText edit = new EditText(TextDialogContext)
            {
                Text = defaultText ?? "",
                InputType = InputTypes.ClassText,
                ImeOptions = ImeAction.Done
            };

            edit.SetSingleLine(true);
            edit.SelectAll();

            // In line with the dialog's title
            FrameLayout frame = new FrameLayout(TextDialogContext);
            int padding = (int)(20 * TextDialogContext.Resources.DisplayMetrics.Density);

            frame.SetPadding(padding, 0, padding, 0);
            frame.AddView(edit);

            AlertDialog dialog = new AlertDialog.Builder(TextDialogContext)
                .SetTitle(title)
                .SetView(frame)
                .SetPositiveButton(Android.Resource.String.Ok, (sender, e) => result.TrySetResult(edit.Text))
                .SetNegativeButton(Android.Resource.String.Cancel, (sender, e) => result.TrySetResult(null))
                .Create();

            // The keyboard's Done, as Ok
            edit.EditorAction += (sender, e) =>
            {
                e.Handled = true;

                result.TrySetResult(edit.Text);

                dialog.Dismiss();
            };

            // Closed in any other way (Back, a touch outside it): cancelled, unless it has a result
            dialog.DismissEvent += (sender, e) => result.TrySetResult(null);

            dialog.Window.SetSoftInputMode(SoftInput.StateVisible);

            dialog.Show();

            edit.RequestFocus();

            return result.Task;
        }
    }
}
