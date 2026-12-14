namespace NeonSidekick.Files;

/// <summary>
/// Where VS Code is, for <c>/code</c> with an empty <i>Code editor</i> (2026-12-13, the user's ask): the places its installers put it, the
/// first that exists. Windows: the user install under <c>%LOCALAPPDATA%\Programs</c>, then the system install under Program Files. A Mac:
/// <c>/Applications</c>, then <c>~/Applications</c>. Reads no environment variable, only the system's known folders. Pure over its seams.
/// </summary>
public static class CodeEditorFinder
{
    /// <summary>The folder VS Code's installers name (<c>Microsoft VS Code</c>) and its program, on Windows.</summary>
    public const string WindowsFolder = "Microsoft VS Code";

    public const string WindowsExe = "Code.exe";

    /// <summary>The app bundle's name on a Mac.</summary>
    public const string MacApp = "Visual Studio Code.app";

    /// <summary>The places to look, in order: pure over the system and its folders.</summary>
    public static IReadOnlyList<string> Candidates(bool windows, string localAppData, string programFiles, string home) =>
        windows
            ? [Path.Combine(localAppData, "Programs", WindowsFolder, WindowsExe), Path.Combine(programFiles, WindowsFolder, WindowsExe)]
            : ["/Applications/" + MacApp, Path.Combine(home, "Applications", MacApp)];

    /// <summary>
    /// The first candidate <paramref name="exists"/> says is there, else null. Only a rooted one (2026-12-14, review #15): a known folder the system
    /// can't name comes back empty, and <c>Programs\Microsoft VS Code\Code.exe</c> would be looked up, and started, in the current folder.
    /// </summary>
    public static string? Find(bool windows, Func<string, bool> exists, string localAppData, string programFiles, string home)
    {
        ArgumentNullException.ThrowIfNull(exists);
        return Candidates(windows, localAppData, programFiles, home).Where(Path.IsPathRooted).FirstOrDefault(exists);
    }

    /// <summary>VS Code on this machine (a program on Windows, an app bundle, a folder, on a Mac), else null.</summary>
    public static string? Here()
    {
        bool windows = OperatingSystem.IsWindows();
        return Find(
            windows,
            path => windows ? File.Exists(path) : Directory.Exists(path),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }
}
