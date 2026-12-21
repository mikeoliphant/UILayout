// The desktop's file dialogs: NativeFileDialogNET, or zenity / kdialog. Not on Android (no such dialogs, nor the
// package there).
#if !ANDROID
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using NativeFileDialogNET;

namespace UILayout
{
    public partial class Layout
    {
        public string GetFolder(string initialPath)
        {
            if (UseExternalFileDialogs)
                return ExternalFileDialog.SelectFolder(initialPath);

            using var selectFolderDialog = new NativeFileDialog()
                .SelectFolder();

            string folder;

            var result = selectFolderDialog.Open(out folder, initialPath);

            if (result == DialogResult.Okay)
            {
                return folder;
            }

            return null;
        }

        public string GetFile(string initialPath)
        {
            return GetFile(initialPath, null, null);
        }

        public string GetFile(string initialPath, string patternName, string patternWildcard)
        {
            if (UseExternalFileDialogs)
                return ExternalFileDialog.SelectFile(initialPath, patternName, patternWildcard);

            using var selectFileDialog = new NativeFileDialog()
                .SelectFile();

            if (!string.IsNullOrEmpty(patternName) && !MatchesNothing(patternWildcard))
                selectFileDialog.AddFilter(patternName, patternWildcard);

            string file;

            var result = selectFileDialog.Open(out file, initialPath);

            if (result == DialogResult.Okay)
            {
                return file;
            }

            return null;
        }

        // The macOS dialog takes a filter's patterns as extensions: with "*", for any file, no file could be chosen
        static bool MatchesNothing(string patternWildcard)
        {
            return OperatingSystem.IsMacOS() && ((patternWildcard == null) || patternWildcard.Contains('*'));
        }

        public string GetSaveFile(string initialPath, string defaultName)
        {
            return GetSaveFile(initialPath, defaultName, null, null);
        }

        /// <summary>
        /// Asks for a file to save to. The dialog asks before replacing an existing file.
        /// </summary>
        /// <param name="initialPath">The folder the dialog starts in, or null.</param>
        /// <param name="defaultName">The file name filled in, or null.</param>
        /// <param name="patternName">The filter's name ("PNG Images"), or null for none.</param>
        /// <param name="patternWildcard">The filter's extensions ("png", or "png,jpg"). A name typed without an
        /// extension gets the first one.</param>
        /// <returns>The path, or null if the dialog was cancelled.</returns>
        public string GetSaveFile(string initialPath, string defaultName, string patternName, string patternWildcard)
        {
            string file;

            if (UseExternalFileDialogs)
            {
                file = ExternalFileDialog.SaveFile(initialPath, defaultName, patternName, patternWildcard);
            }
            else
            {
                using var saveFileDialog = new NativeFileDialog()
                    .SaveFile();

                if (!string.IsNullOrEmpty(patternName) && !MatchesNothing(patternWildcard))
                    saveFileDialog.AddFilter(patternName, patternWildcard);

                var result = saveFileDialog.Open(out file, initialPath, defaultName);

                if (result != DialogResult.Okay)
                    file = null;
            }

            if (string.IsNullOrEmpty(file))
                return null;

            // Not every dialog adds the filter's extension (zenity and kdialog don't)
            if (!string.IsNullOrEmpty(patternName) && string.IsNullOrEmpty(System.IO.Path.GetExtension(file)))
            {
                string extension = ExternalFileDialog.FirstExtension(patternWildcard);

                if (extension != null)
                    file += "." + extension;
            }

            return file;
        }

        /// <summary>
        /// Show file dialogs (GetFolder, GetFile, GetSaveFile) in a separate program, zenity or kdialog (Linux), instead of the native
        /// dialog in this process. The embedded backend sets it on Linux: there the native dialog is GTK, loaded into the
        /// DAW's process, which crashes when opened from an editor's render thread and leaves the DAW's UI unresponsive
        /// even when opened on the DAW's own thread (Reaper). Apps' own windows (both LayoutWindows) leave it off.
        /// </summary>
        public bool UseExternalFileDialogs { get; set; }
    }

    /// <summary>
    /// File dialogs shown by a separate program: zenity (GNOME and most desktops), or kdialog (KDE). The call blocks
    /// until the dialog closes. Returns null if the dialog was cancelled or neither program is installed.
    /// </summary>
    static class ExternalFileDialog
    {
        public static string SelectFolder(string initialPath)
        {
            List<string> zenity = ["--file-selection", "--directory"];
            List<string> kdialog = ["--getexistingdirectory"];

            if (!string.IsNullOrEmpty(initialPath))
            {
                zenity.Add("--filename=" + initialPath.TrimEnd('/') + "/"); // the trailing slash starts inside the folder
                kdialog.Add(initialPath);
            }

            return Run(zenity, kdialog);
        }

        public static string SelectFile(string initialPath, string patternName, string patternWildcard)
        {
            // Without a trailing slash, zenity takes the folder's name as a file's and starts in the folder above
            if (System.IO.Directory.Exists(initialPath))
                initialPath = initialPath.TrimEnd('/') + "/";

            List<string> zenity = ["--file-selection"];
            List<string> kdialog = ["--getopenfilename", string.IsNullOrEmpty(initialPath) ? "." : initialPath];

            if (!string.IsNullOrEmpty(initialPath))
                zenity.Add("--filename=" + initialPath);

            AddFilter(zenity, kdialog, patternName, patternWildcard);

            return Run(zenity, kdialog);
        }

        public static string SaveFile(string initialPath, string defaultName, string patternName, string patternWildcard)
        {
            // Both take the folder and the name as one path; a folder alone ends in a slash
            string start = string.IsNullOrEmpty(initialPath) ? "" : initialPath.TrimEnd('/') + "/";

            if (!string.IsNullOrEmpty(defaultName))
                start += defaultName;

            // --confirm-overwrite: zenity 3 asks only with it; zenity 4 always asks and ignores it
            List<string> zenity = ["--file-selection", "--save", "--confirm-overwrite"];
            List<string> kdialog = ["--getsavefilename", (start.Length > 0) ? start : "."];

            if (start.Length > 0)
                zenity.Add("--filename=" + start);

            AddFilter(zenity, kdialog, patternName, patternWildcard);

            return Run(zenity, kdialog);
        }

        // The extension of the first pattern ("png" from "png,jpg" or "*.png"), or null for none or a "*"
        public static string FirstExtension(string patternWildcard)
        {
            if (string.IsNullOrEmpty(patternWildcard))
                return null;

            string[] patterns = SplitPatterns(patternWildcard);

            if (patterns.Length == 0)
                return null;

            string extension = patterns[0].TrimStart('*').TrimStart('.');

            return ((extension.Length > 0) && !extension.Contains('*')) ? extension : null;
        }

        static void AddFilter(List<string> zenity, List<string> kdialog, string patternName, string patternWildcard)
        {
            if (string.IsNullOrEmpty(patternName) || string.IsNullOrEmpty(patternWildcard))
                return;

            var patterns = new List<string>();

            foreach (string p in SplitPatterns(patternWildcard))
                patterns.Add(p.StartsWith('*') ? p : "*." + p.TrimStart('.'));

            string globs = string.Join(' ', patterns);

            zenity.Add("--file-filter=" + patternName + " | " + globs);
            kdialog.Add(globs + "|" + patternName);
        }

        // Accepts "png,jpg", "*.png;*.jpg" or "*.png *.jpg".
        static string[] SplitPatterns(string patternWildcard)
        {
            return patternWildcard.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
        }

        // Runs zenity, or kdialog if zenity isn't installed. Returns the selected path, or null if cancelled.
        static string Run(List<string> zenityArguments, List<string> kdialogArguments)
        {
            if (TryRun("zenity", zenityArguments, out string path) || TryRun("kdialog", kdialogArguments, out path))
                return path;

            Console.Error.WriteLine("UILayout: no file dialog available: install zenity or kdialog");

            return null;
        }

        // False if the program isn't installed.
        static bool TryRun(string program, List<string> arguments, out string path)
        {
            path = null;

            var startInfo = new ProcessStartInfo(program)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            Process process;

            try
            {
                process = Process.Start(startInfo);
            }
            catch (Win32Exception)
            {
                return false;
            }

            using (process)
            {
                process.ErrorDataReceived += (sender, e) => { }; // drain GTK/Qt warnings so the pipe can't fill up
                process.BeginErrorReadLine();

                string output = process.StandardOutput.ReadToEnd().Trim();

                process.WaitForExit();

                if (process.ExitCode == 0 && output.Length > 0)
                    path = output;
            }

            return true;
        }
    }
}
#endif
