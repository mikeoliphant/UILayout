using System.Reflection;

namespace UILayout
{
    /// <summary>
    /// An About dialog: a program's name and version, its copyright, anything else worth saying, and its project's address, with a
    /// button that opens it. Show it with <see cref="Layout.ShowPopup(UIElement)"/>. Ctrl+C copies its text.
    /// </summary>
    public class AboutDialog : InputDialog
    {
        /// <param name="assembly">The program's, for its version.</param>
        /// <param name="copyright">The whole line: "Copyright (c) 2026 ...".</param>
        /// <param name="projectUrl">The GitHub project's address.</param>
        /// <param name="details">More lines, shown after the copyright.</param>
        public AboutDialog(string programName, Assembly assembly, string copyright, string projectUrl, params string[] details)
        {
            UITheme theme = Layout.Current.Theme;

            VerticalStack contents = new VerticalStack()
            {
                ChildSpacing = theme.SmallFont.TextHeight,
                Margin = new LayoutPadding(9)
            };

            contents.Children.Add(new TextBlock(programName + " v" + GetVersion(assembly)));

            VerticalStack detailStack = new VerticalStack()
            {
                ChildSpacing = 4
            };
            contents.Children.Add(detailStack);

            detailStack.Children.Add(SmallText(copyright));

            foreach (string line in details)
                detailStack.Children.Add(SmallText(line));

            contents.Children.Add(SmallText(projectUrl));

            SetContents(contents);

            AddInput(new DialogInput { Text = "Close", CloseOnInput = true, IsPrimary = true, IsCancel = true });
            AddInput(new DialogInput { Text = "View GitHub Project", Action = delegate { Layout.Current.OpenExternal(projectUrl); } });
        }

        /// <summary>The version an assembly was built as, with its suffix if it has one ("0.1.0-beta.1"): for window titles too.</summary>
        public static string GetVersion(Assembly assembly)
        {
            string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

            // The build adds the commit, after a +
            return version.Split('+')[0];
        }

        static TextBlock SmallText(string text)
        {
            return new TextBlock(text)
            {
                TextColor = Layout.Current.Theme.MutedText,
                TextFont = Layout.Current.Theme.SmallFont
            };
        }
    }
}
