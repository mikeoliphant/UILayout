using System.Diagnostics;

namespace UILayout.Windowing;

/// <summary>
/// The file dialogs on Linux, shown by a separate program: zenity (GNOME and most desktops), or kdialog (KDE). Not GTK in this
/// process: in a DAW's, it crashes when opened from an editor's render thread, and leaves the DAW's UI unresponsive even when
/// opened on the DAW's own (Reaper).
/// </summary>
internal static class X11FileDialog
{
    /// <summary>Whether one of the programs is installed. Looked up each time: it can be installed while the app runs.</summary>
    public static bool IsAvailable => FindProgram() != null;

    public static string? SelectFile(string? folder, string? patternName, string? patternWildcard)
    {
        string start = StartPath(folder);

        List<string> zenity = ["--file-selection"];
        List<string> kdialog = ["--getopenfilename", (start.Length > 0) ? start : "."];

        if (start.Length > 0)
            zenity.Add("--filename=" + start);

        AddFilter(zenity, kdialog, patternName, patternWildcard);

        return Run(zenity, kdialog);
    }

    public static string? SaveFile(string? folder, string? defaultName, string? patternName, string? patternWildcard)
    {
        // Both take the folder and the name as one path
        string start = StartPath(folder) + defaultName;

        // --confirm-overwrite: zenity 3 asks only with it; zenity 4 always asks and ignores it
        List<string> zenity = ["--file-selection", "--save", "--confirm-overwrite"];
        List<string> kdialog = ["--getsavefilename", (start.Length > 0) ? start : "."];

        if (start.Length > 0)
            zenity.Add("--filename=" + start);

        AddFilter(zenity, kdialog, patternName, patternWildcard);

        string? file = Run(zenity, kdialog);

        if (file == null) return null;

        string? extension = string.IsNullOrEmpty(patternName) ? null : FileDialog.FirstExtension(patternWildcard);

        if ((extension == null) || !string.IsNullOrEmpty(Path.GetExtension(file))) return file;

        // Neither adds the filter's extension, so they haven't asked about replacing the file with it
        file += "." + extension;

        if (!File.Exists(file) || ConfirmReplace(file)) return file;

        // Another name, then
        return SaveFile(Path.GetDirectoryName(file), Path.GetFileName(file), patternName, patternWildcard);
    }

    public static string? SelectFolder(string? folder)
    {
        string start = StartPath(folder);

        List<string> zenity = ["--file-selection", "--directory"];
        List<string> kdialog = ["--getexistingdirectory", (start.Length > 0) ? start : "."];

        if (start.Length > 0)
            zenity.Add("--filename=" + start);

        return Run(zenity, kdialog);
    }

    static bool ConfirmReplace(string file)
    {
        string question = $"\"{Path.GetFileName(file)}\" already exists. Do you want to replace it?";

        // --no-markup: a name can have a "&" or "<" in it
        return TryRun(["--question", "--no-markup", "--text=" + question], ["--warningyesno", question], out _);
    }

    // Ends in a slash: without one, zenity takes the folder's name as a file's and starts in the folder above. Empty if there's no
    // such folder.
    static string StartPath(string? folder) => Directory.Exists(folder) ? Path.GetFullPath(folder).TrimEnd('/') + "/" : "";

    static void AddFilter(List<string> zenity, List<string> kdialog, string? patternName, string? patternWildcard)
    {
        string globs = string.Join(' ', FileDialog.ToGlobs(patternWildcard));

        if (string.IsNullOrEmpty(patternName) || (globs.Length == 0)) return;

        zenity.Add("--file-filter=" + patternName + " | " + globs);
        kdialog.Add(globs + "|" + patternName);
    }

    // The full path of zenity, or of kdialog without it. Null if neither is installed.
    static string? FindProgram()
    {
        string[] folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);

        foreach (string program in new[] { "zenity", "kdialog" })
        {
            foreach (string folder in folders)
            {
                string path = Path.Combine(folder, program);

                if (File.Exists(path)) return path;
            }
        }

        return null;
    }

    // Returns the selected path, or null if cancelled
    static string? Run(List<string> zenityArguments, List<string> kdialogArguments)
    {
        return (TryRun(zenityArguments, kdialogArguments, out string output) && (output.Length > 0)) ? output : null;
    }

    // False if cancelled, or answered with No
    static bool TryRun(List<string> zenityArguments, List<string> kdialogArguments, out string output)
    {
        output = "";

        string? program = FindProgram();

        if (program == null) return false;

        List<string> arguments = (Path.GetFileName(program) == "zenity") ? zenityArguments : kdialogArguments;

        using Process process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;

        process.ErrorDataReceived += (sender, e) => { }; // drain GTK/Qt warnings so the pipe can't fill up
        process.BeginErrorReadLine();

        output = process.StandardOutput.ReadToEnd().TrimEnd('\n');

        process.WaitForExit();

        return process.ExitCode == 0;
    }
}
