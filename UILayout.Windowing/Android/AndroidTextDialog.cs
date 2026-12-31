using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;

namespace UILayout.Windowing;

/// <summary>Text input on Android: a dialog of the system's, with its keyboard.</summary>
public static class AndroidTextDialog
{
    /// <summary>Asks for a line of text. The result is null if it was cancelled. Call on the UI thread.</summary>
    /// <param name="context">The activity the dialog shows over.</param>
    /// <param name="title">The dialog's title.</param>
    /// <param name="defaultText">The text to start with, or null.</param>
    public static Task<string?> Show(Context context, string? title, string? defaultText)
    {
        ArgumentNullException.ThrowIfNull(context);

        TaskCompletionSource<string?> result = new TaskCompletionSource<string?>();

        EditText edit = new EditText(context)
        {
            Text = defaultText ?? "",
            InputType = InputTypes.ClassText,
            ImeOptions = ImeAction.Done
        };

        edit.SetSingleLine(true);
        edit.SelectAll();

        // In line with the dialog's title
        FrameLayout frame = new FrameLayout(context);
        int padding = (int)(20 * (context.Resources?.DisplayMetrics?.Density ?? 1));

        frame.SetPadding(padding, 0, padding, 0);
        frame.AddView(edit);

        AlertDialog.Builder builder = new AlertDialog.Builder(context);

        builder.SetTitle(title);
        builder.SetView(frame);
        builder.SetPositiveButton(Android.Resource.String.Ok, (sender, e) => result.TrySetResult(edit.Text));
        builder.SetNegativeButton(Android.Resource.String.Cancel, (sender, e) => result.TrySetResult(null));

        AlertDialog dialog = builder.Create()!;

        // The keyboard's Done, as Ok
        edit.EditorAction += (sender, e) =>
        {
            e.Handled = true;

            result.TrySetResult(edit.Text);

            dialog.Dismiss();
        };

        // Closed in any other way (Back, a touch outside it): cancelled, unless it has a result
        dialog.DismissEvent += (sender, e) => result.TrySetResult(null);

        dialog.Window?.SetSoftInputMode(SoftInput.StateVisible);

        dialog.Show();

        edit.RequestFocus();

        return result.Task;
    }
}
