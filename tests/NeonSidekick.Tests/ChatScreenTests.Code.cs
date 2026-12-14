using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/code [path]</c> (2026-12-13, the user's ask): the working directory, or a folder or file under it, in the code editor; VS Code when
/// <i>Code editor</i> is empty, else its command line; a path outside the sandbox or missing refused, as <c>/terminal</c> refuses one.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task Code_OpensTheWorkingDirectory_AFolder_AndAFile_AndRefusesTheRest()
    {
        var found = SettingsMenu.CodeEditorFound;
        SettingsMenu.CodeEditorFound = () => true;
        try
        {
            string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
            Directory.CreateDirectory(Path.Combine(files, "src"));
            File.WriteAllText(Path.Combine(files, "README.md"), "1");
            PushLine("/code");
            PushLine("/code src");
            PushLine("/code README.md");
            PushLine("/code nope");
            PushLine("/code ..");
            PushLine("/exit");

            string output = await RunAsync();

            Assert.Equal([(files, ""), (Path.Combine(files, "src"), ""), (Path.Combine(files, "README.md"), "")], _openedCode);
            Assert.Contains("  · " + ChatScreen.CodeOpenedNotice(@"src\".Replace('\\', Path.DirectorySeparatorChar), custom: false), output);
            Assert.Contains("  · " + ChatScreen.CodeOpenedNotice("README.md", custom: false), output);
            // 👨‍💻 for a folder or a file (2026-12-14, the user's pick), the whole line for the working directory.
            Assert.Contains("  · (👨‍💻 opened the working directory in VS Code)", output);
            Assert.StartsWith("(👨‍💻 opened ", ChatScreen.CodeOpenedNotice("README.md", custom: true), StringComparison.Ordinal);
            Assert.Contains("  ✗ " + FileText.Missing("nope"), output);
            Assert.Equal(3, _openedCode.Count);   // the outside path opened nothing
        }
        finally
        {
            SettingsMenu.CodeEditorFound = found;
        }
    }

    [Fact]
    public async Task Code_WithNoVsCode_NamesTheSetting_AndACustomCommandNeedsNone()
    {
        var found = SettingsMenu.CodeEditorFound;
        SettingsMenu.CodeEditorFound = () => false;
        try
        {
            PushLine("/code");
            PushLine("/exit");
            string output = await RunAsync();

            Assert.Empty(_openedCode);
            Assert.Contains("  ✗ " + ChatScreen.CodeNotFoundError, output);
            Assert.Contains("Code editor on /tools › Files › File", ChatScreen.CodeNotFoundError, StringComparison.Ordinal);
        }
        finally
        {
            SettingsMenu.CodeEditorFound = found;
        }
    }

    [Fact]
    public async Task Code_WithACustomCommand_PassesIt_AndSaysYourCodeEditor()
    {
        var found = SettingsMenu.CodeEditorFound;
        SettingsMenu.CodeEditorFound = () => false;
        try
        {
            _settings.Update(d => d.CodeEditor = "cursor");
            PushLine("/code");
            PushLine("/exit");

            string output = await RunAsync();

            Assert.Equal("cursor", Assert.Single(_openedCode).Command);
            Assert.Contains("in your code editor)", output);
        }
        finally
        {
            SettingsMenu.CodeEditorFound = found;
        }
    }

    [Fact]
    public async Task Code_AnOpenerThatThrows_IsAnErrorLine()
    {
        var found = SettingsMenu.CodeEditorFound;
        SettingsMenu.CodeEditorFound = () => true;
        try
        {
            _openCode = (_, _) => throw new InvalidOperationException("no editor today");
            PushLine("/code");
            PushLine("/exit");

            string output = await RunAsync();

            Assert.Contains("no editor today", output);
            Assert.DoesNotContain("in VS Code)", output);
        }
        finally
        {
            SettingsMenu.CodeEditorFound = found;
        }
    }

    [Fact]
    public void CodeEditorFinder_TheUserInstallFirst_ThenTheSystems_AndTheMacPair()
    {
        string local = Path.Combine(Path.GetFullPath("L"), "AppData", "Local");   // rooted, as the system's known folders are
        string program = Path.Combine(Path.GetFullPath("P"), "Program Files");
        string home = Path.GetFullPath("H");
        string user = Path.Combine(local, "Programs", CodeEditorFinder.WindowsFolder, CodeEditorFinder.WindowsExe);
        string system = Path.Combine(program, CodeEditorFinder.WindowsFolder, CodeEditorFinder.WindowsExe);
        Assert.Equal(user, CodeEditorFinder.Find(true, _ => true, local, program, home));
        Assert.Equal(system, CodeEditorFinder.Find(true, p => p == system, local, program, home));
        Assert.Null(CodeEditorFinder.Find(true, _ => false, local, program, home));
        Assert.Equal("/Applications/Visual Studio Code.app", CodeEditorFinder.Find(false, _ => true, local, program, home));
        Assert.Equal(Path.Combine(home, "Applications", CodeEditorFinder.MacApp), CodeEditorFinder.Find(false, p => p.StartsWith(home, StringComparison.Ordinal), local, program, home));

        // A known folder the system can't name is empty: its candidate is relative, never looked up in the current folder (2026-12-14, review #15).
        Assert.Null(CodeEditorFinder.Find(true, _ => true, "", "", ""));
        Assert.Equal("/Applications/Visual Studio Code.app", CodeEditorFinder.Find(false, _ => true, "", "", ""));
        Assert.Null(CodeEditorFinder.Find(false, p => !p.StartsWith('/'), "", "", ""));
    }

    [Fact]
    public void OpenCode_TheStarts_AreThePathAsOneArgument()
    {
        var start = PersonaFile.CodeStart(@"C:\VS Code\Code.exe", @"D:\my repo");
        Assert.Equal(@"C:\VS Code\Code.exe", start.FileName);
        Assert.Equal([@"D:\my repo"], start.ArgumentList);
        Assert.False(start.UseShellExecute);
        Assert.Equal(["-a", "/Applications/Visual Studio Code.app", "/Users/me/my repo"], PersonaFile.CodeOpenArguments("/Applications/Visual Studio Code.app", "/Users/me/my repo"));
    }
}
