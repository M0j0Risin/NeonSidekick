using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="ShellContainment.ShellOpenRefusal"/> (2026-12-02, the user's hand run: cmd's <c>start "" https://example.com</c> raised Windows'
/// "cannot access" box and waited 17 s for its OK): a line that hands a URL or file to the Windows shell is refused before it starts; a program
/// started the same ways, and every other line, are not.
/// </summary>
public class ShellOpenRefusalTests
{
    [Theory]
    [InlineData("start \"\" https://example.com", ShellKind.Cmd)]
    [InlineData("start https://example.com", ShellKind.Cmd)]
    [InlineData("start /b \"title\" report.pdf", ShellKind.Cmd)]
    [InlineData("echo hi && start \"\" mailto:a@b.example", ShellKind.Cmd)]
    [InlineData("https://example.com", ShellKind.Cmd)]
    [InlineData("Start-Process https://example.com", ShellKind.PowerShell)]
    [InlineData("start https://example.com", ShellKind.PowerShell)]
    [InlineData("saps notes.txt", ShellKind.PowerShell)]
    [InlineData("Start-Process -FilePath \"C:\\docs\\plan.docx\"", ShellKind.PowerShell)]
    [InlineData("Start-Process -WindowStyle Hidden ms-settings:display", ShellKind.PowerShell)]
    [InlineData("Invoke-Item .\\report.pdf", ShellKind.PowerShell)]
    [InlineData("ii .", ShellKind.PowerShell)]
    [InlineData("explorer .", ShellKind.PowerShell)]
    [InlineData("explorer.exe C:\\work", ShellKind.Cmd)]
    [InlineData("rundll32 url.dll,FileProtocolHandler https://example.com", ShellKind.Cmd)]
    [InlineData("Get-Date; Start-Process https://example.com", ShellKind.PowerShell)]
    // 2026-12-03 (the review's #4/#58/#59): carets, a glued switch, a path or .exe spelling, a nested shell, start's /D value, a glued -FilePath:,
    // a value-less switch, a bare scheme cmd hands on.
    [InlineData("st^art https://example.com", ShellKind.Cmd)]
    [InlineData("start/b https://example.com", ShellKind.Cmd)]
    [InlineData("start /D C:\\work https://example.com", ShellKind.Cmd)]
    [InlineData("C:\\Windows\\explorer.exe .", ShellKind.Cmd)]
    [InlineData("ms-settings:display", ShellKind.Cmd)]
    [InlineData("cmd /c start \"\" https://example.com", ShellKind.PowerShell)]
    [InlineData("powershell -NoProfile -Command Start-Process https://example.com", ShellKind.Cmd)]
    [InlineData("Start-Process -FilePath:https://example.com", ShellKind.PowerShell)]
    [InlineData("Start-Process -UseNewEnvironment https://example.com", ShellKind.PowerShell)]
    public void AUrlOrFileHandedToTheWindowsShell_IsRefused(string line, ShellKind shell) =>
        Assert.Equal(ShellText.IsolationShellOpen, ShellContainment.ShellOpenRefusal(line, shell));

    [Theory]
    [InlineData("start notepad", ShellKind.Cmd)]
    [InlineData("start \"\" C:\\tools\\build.cmd", ShellKind.Cmd)]
    [InlineData("start /wait setup.exe", ShellKind.Cmd)]
    [InlineData("Start-Process notepad", ShellKind.PowerShell)]
    [InlineData("Start-Process -FilePath python.exe -ArgumentList script.py", ShellKind.PowerShell)]
    [InlineData("Start-Process -Wait code.cmd", ShellKind.PowerShell)]
    [InlineData("curl.exe https://example.com", ShellKind.PowerShell)]
    [InlineData("Invoke-WebRequest https://example.com", ShellKind.PowerShell)]
    [InlineData("echo:hi", ShellKind.Cmd)]   // cmd's own forms with a colon aren't URLs (2026-12-03, the review's #58)
    [InlineData("goto:eof", ShellKind.Cmd)]
    [InlineData("call:label", ShellKind.Cmd)]
    [InlineData("git clone https://example.com/repo.git", ShellKind.Cmd)]
    [InlineData("dir C:\\work", ShellKind.Cmd)]
    [InlineData("explorer", ShellKind.Cmd)]
    [InlineData("start", ShellKind.PowerShell)]
    [InlineData("start https://example.com", ShellKind.Bash)]
    public void ProgramsAndEverythingElse_AreNot(string line, ShellKind shell) =>
        Assert.Null(ShellContainment.ShellOpenRefusal(line, shell));

    /// <summary><c>/shell check</c>'s isolation line for such a line: ✗ with the short sentence, the outcome refused.</summary>
    [Fact]
    public void TheCheck_ShowsTheRefusal_OnTheIsolationLine()
    {
        var facts = new ShellCheckFacts("start \"\" https://example.com", "cmd", PoliceOn: true, Policed: null, new CommandPreview(CommandPreviewKind.Yolo, null),
            IsolationOn: true, Program: "cmd.exe", ProgramVerdict: new ShellProgramVerdict(ShellMark.Good, ""), LineRefusal: ShellText.IsolationShellOpen);

        var report = ShellCheck.Build(facts);

        Assert.Contains(ShellText.OutcomeRefused, report.HeadingPlain);
        Assert.Contains(report.Lines, line => line.Plain.Contains(ShellText.CheckShellOpen, StringComparison.Ordinal));
        Assert.DoesNotContain(report.Lines, line => line.Plain.Contains(ShellText.CheckIsolationOk("cmd.exe"), StringComparison.Ordinal));
    }
}
