// Uses the desktop's file dialogs (Layout.FileDialogs.cs): not on Android
#if !ANDROID
using System;
using System.IO;

namespace UILayout
{
    /// <summary>
    /// A labeled row for the path of a file or folder, which can be typed or chosen with the button after it.
    /// </summary>
    public class FileRow : HorizontalStack
    {
        // The most characters the box takes
        const int MaxPathLength = 1024;

        readonly TextBlock labelText;
        readonly TextBox pathBox;
        readonly string typeName;
        readonly string extension;

        /// <param name="typeName">What the file dialog calls this type of file ("Wave Files"), or null to choose a folder.</param>
        /// <param name="extension">The type's file extension, without the dot ("wav"; "wav,flac" for several).</param>
        public FileRow(string label, string path, string typeName, string extension)
        {
            this.typeName = typeName;
            this.extension = extension;

            HorizontalAlignment = EHorizontalAlignment.Stretch;
            ChildSpacing = 10;
            MatchAutoSize = true;

            Children.Add(labelText = new TextBlock(label));

            // Stretched, so the button is at the right edge
            Children.Add(pathBox = new TextBox(MaxPathLength)
            {
                Prompt = label,
                EnterAction = delegate { ChangedAction?.Invoke(); }
            });

            pathBox.SetText(path ?? "");

            Children.Add(new ImageButton(IsFolder ? Icons.Folder : Icons.FileOpen)
            {
                ToolTip = IsFolder ? "Select Folder" : "Select File",
                ClickAction = Select
            });
        }

        /// <summary>The label's width, to line up the boxes of several rows: 0 (the default) for as wide as its text.</summary>
        public float LabelWidth
        {
            get { return labelText.DesiredWidth; }
            set { labelText.DesiredWidth = value; }
        }

        /// <summary>
        /// Called when a path is chosen, or Enter pressed. A path typed without Enter is only in <see cref="FilePath"/>.
        /// </summary>
        public Action ChangedAction { get; set; }

        /// <summary>Gives the folder the dialog starts in when the path has none (it may return null).</summary>
        public Func<string> DefaultFolder { get; set; }

        /// <summary>
        /// Where the dialog starts when the path has no folder, instead of <see cref="DefaultFolder"/>. It also remembers what is
        /// chosen, for other rows and dialogs with the same memory.
        /// </summary>
        public FolderMemory Memory { get; set; }

        /// <summary>The path in the box, without surrounding spaces or quotes (as in a path copied with Windows' "Copy as path").</summary>
        public string FilePath
        {
            get { return pathBox.GetText().Trim().Trim('"'); }
            set { pathBox.SetText(value ?? ""); }
        }

        bool IsFolder
        {
            get { return typeName == null; }
        }

        void Select()
        {
            string startFolder = IsFolder ? FilePath : Path.GetDirectoryName(FilePath);

            if (!Directory.Exists(startFolder))
                startFolder = (Memory != null) ? Memory.StartFolder : DefaultFolder?.Invoke();

            string path = IsFolder ? Layout.Current.GetFolder(startFolder) : Layout.Current.GetFile(startFolder, typeName, extension);

            if (string.IsNullOrEmpty(path))
                return;

            if (Memory != null)
                Memory.Last = IsFolder ? path : Path.GetDirectoryName(path);

            pathBox.SetText(path);

            ChangedAction?.Invoke();
        }
    }
}
#endif
