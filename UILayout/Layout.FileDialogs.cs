// The desktop's file dialogs (UILayout.Windowing's FileDialog). Android has none: a popup says so, and they return null.
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace UILayout
{
    public partial class Layout
    {
        /// <summary>Asks for a folder.</summary>
        /// <param name="initialPath">The folder the dialog always starts in, or null to leave it to the system.</param>
        /// <returns>The path, or null if the dialog was cancelled.</returns>
        public string GetFolder(string initialPath)
        {
            return CanShowFileDialog() ? Windowing.FileDialog.SelectFolder(initialPath) : null;
        }

        /// <summary>Asks for a folder, starting in the last one chosen with the same memory, and remembers the choice.</summary>
        [OverloadResolutionPriority(-1)] // a null is a path
        public string GetFolder(FolderMemory memory)
        {
            string folder = GetFolder(memory.StartFolder);

            if (!string.IsNullOrEmpty(folder))
                memory.Last = folder;

            return folder;
        }

        public string GetFile(string initialPath)
        {
            return GetFile(initialPath, null, null);
        }

        /// <summary>Asks for an existing file.</summary>
        /// <param name="initialPath">The folder the dialog always starts in, or null to leave it to the system.</param>
        /// <param name="patternName">The filter's name ("PNG Images"), or null for none.</param>
        /// <param name="patternWildcard">The filter's extensions ("png", or "png,jpg").</param>
        /// <returns>The path, or null if the dialog was cancelled.</returns>
        public string GetFile(string initialPath, string patternName, string patternWildcard)
        {
            return CanShowFileDialog() ? Windowing.FileDialog.SelectFile(initialPath, patternName, patternWildcard) : null;
        }

        /// <summary>
        /// Asks for an existing file, starting in the last folder used with the same memory, and remembers the file's folder.
        /// </summary>
        [OverloadResolutionPriority(-1)] // a null is a path
        public string GetFile(FolderMemory memory, string patternName = null, string patternWildcard = null)
        {
            return Remember(memory, GetFile(memory.StartFolder, patternName, patternWildcard));
        }

        public string GetSaveFile(string initialPath, string defaultName)
        {
            return GetSaveFile(initialPath, defaultName, null, null);
        }

        /// <summary>
        /// Asks for a file to save to. The dialog asks before replacing an existing file.
        /// </summary>
        /// <param name="initialPath">The folder the dialog always starts in, or null to leave it to the system.</param>
        /// <param name="defaultName">The file name filled in, or null.</param>
        /// <param name="patternName">The filter's name ("PNG Images"), or null for none.</param>
        /// <param name="patternWildcard">The filter's extensions ("png", or "png,jpg"). A name typed without an
        /// extension gets the first one.</param>
        /// <returns>The path, or null if the dialog was cancelled.</returns>
        public string GetSaveFile(string initialPath, string defaultName, string patternName, string patternWildcard)
        {
            return CanShowFileDialog() ? Windowing.FileDialog.SaveFile(initialPath, defaultName, patternName, patternWildcard) : null;
        }

        /// <summary>
        /// Asks for a file to save to, starting in the last folder used with the same memory, and remembers the file's folder.
        /// </summary>
        [OverloadResolutionPriority(-1)] // a null is a path
        public string GetSaveFile(FolderMemory memory, string defaultName, string patternName = null, string patternWildcard = null)
        {
            return Remember(memory, GetSaveFile(memory.StartFolder, defaultName, patternName, patternWildcard));
        }

        static string Remember(FolderMemory memory, string file)
        {
            if (!string.IsNullOrEmpty(file))
                memory.Last = Path.GetDirectoryName(file);

            return file;
        }

        // Tells the user if there are no dialogs (on Android, and on Linux without zenity or kdialog)
        bool CanShowFileDialog()
        {
            if (Windowing.FileDialog.IsAvailable)
                return true;

            ShowContinuePopup(OperatingSystem.IsLinux() ? "Choosing files needs zenity or kdialog.\n\nPlease install one of them." :
                "This system has no dialogs for choosing files.");

            return false;
        }
    }

    /// <summary>
    /// The folder last used for one purpose (opening songs, exporting images), for file dialogs to start in. The app makes one for
    /// each purpose; dialogs given the same one share it. To remember it the next time the app runs, save <see cref="Last"/> in the
    /// app's settings.
    /// </summary>
    public class FolderMemory
    {
        /// <summary>Where to start until the user has chosen something, or null to leave it to the system.</summary>
        public string Default { get; set; }

        /// <summary>The folder of the last choice, or null if there hasn't been one. Cancelling a dialog doesn't change it.</summary>
        public string Last { get; set; }

        /// <summary>Where a dialog starts: the last folder, or the default if there's none or it's gone.</summary>
        public string StartFolder
        {
            get { return Directory.Exists(Last) ? Last : Default; }
        }
    }
}
