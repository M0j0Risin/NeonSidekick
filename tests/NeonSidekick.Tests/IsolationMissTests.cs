using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="IsolationMiss"/> (2026-12-01, the user's ask after an isolated <c>python</c> read as "not recognized" three times): the shells'
/// "not recognized" lines parsed into program names, and the hint over fake lookups: a program found outside the container that isolation can't
/// run gets the sentence, one isolation can run or that isn't installed gets nothing.
/// </summary>
public sealed class IsolationMissTests
{
    private const string PowerShell51 =
        "python : The term 'python' is not recognized as the name of a cmdlet, function, script file, or operable program. Check the spelling of the name, or if a path was included, verify that the path is correct and try again.";

    private const string PowerShell7 =
        "python3: The term 'python3' is not recognized as a name of a cmdlet, function, script file, or executable program.";

    private const string Cmd = "'node' is not recognized as an internal or external command,";

    [Fact]
    public void NotFound_ReadsPowerShellAndCmd()
    {
        Assert.Equal(["python", "python3", "node"], IsolationMiss.NotFound([PowerShell51, "At line:1 char:1", PowerShell7, Cmd, "operable program or batch file."]));
    }

    [Fact]
    public void NotFound_EachNameOnce_IgnoringCase_AtMostThree()
    {
        string Term(string name) => $"The term '{name}' is not recognized as the name of a cmdlet";

        Assert.Equal(["python"], IsolationMiss.NotFound([Term("python"), Term("Python")]));
        Assert.Equal(["a", "b", "c"], IsolationMiss.NotFound([Term("a"), Term("b"), Term("c"), Term("d")]));
    }

    [Fact]
    public void NotFound_LeavesOutPaths_AndOtherText()
    {
        Assert.Empty(IsolationMiss.NotFound([
            @"The term 'C:\tools\x.exe' is not recognized as the name of a cmdlet",
            "The term './run.ps1' is not recognized as the name of a cmdlet",
            "The term 'my tool' is not recognized as the name of a cmdlet",
            "error: pathspec 'x' did not match",
            "something 'node' is not recognized as an internal or external command",   // cmd's line starts with the name
        ]));
        Assert.Equal(["node"], IsolationMiss.NotFound(["  'node' is not recognized as an internal or external command"]));
    }

    [Fact]
    public void Hint_AProgramIsolationCantRun_GetsTheSentence()
    {
        var bad = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder);

        string? hint = IsolationMiss.Hint([PowerShell51], name => name == "python" ? "C:\\Py\\python.exe" : null, _ => bad);

        Assert.Equal(ShellText.IsolationMissHint("python", "C:\\Py\\python.exe", ShellText.DoctorNeedsFolder, null), hint);
        Assert.Contains("isolated commands can't reach it", hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Hint_TheAdministratorsCommand_IsOnItsOwnLine()
    {
        var bad = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, ShellText.OpenToContainersCommand("C:\\Program Files\\nodejs"));

        string? hint = IsolationMiss.Hint([Cmd], _ => "C:\\Program Files\\nodejs\\node.exe", _ => bad);

        Assert.NotNull(hint);
        Assert.EndsWith("\n" + ShellText.OpenToContainersCommand("C:\\Program Files\\nodejs"), hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Hint_NothingForAProgramNotInstalled_OrOneIsolationCanRun()
    {
        var good = new ShellProgramVerdict(ShellMark.Good, "");
        int judged = 0;

        Assert.Null(IsolationMiss.Hint([PowerShell51], _ => null, _ => { judged++; return good; }));
        Assert.Equal(0, judged);
        Assert.Null(IsolationMiss.Hint([PowerShell51], _ => "C:\\Windows\\python.exe", _ => good));
        Assert.Null(IsolationMiss.Hint(["all fine"], _ => throw new InvalidOperationException("never asked"), _ => good));
    }

    [Fact]
    public void Hint_TwoPrograms_TwoLines()
    {
        var bad = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder);

        string? hint = IsolationMiss.Hint([PowerShell51, Cmd], name => "C:\\x\\" + name + ".exe", _ => bad);

        Assert.Equal(2, hint!.Split('\n').Length);
    }

    // ── the Work: drive's three cmdlets (2026-12-09, measured isolated) ──

    [Theory]
    [InlineData("Remove-Item : Access is denied")]
    [InlineData("Move-Item : Access is denied")]
    [InlineData("  Rename-Item : Access is denied  ")]
    public void Hint_TheWorkDrivesBareRefusal_SaysToGiveTheRealPath(string line)
    {
        var good = new ShellProgramVerdict(ShellMark.Good, "");

        Assert.Equal(ShellText.IsolationWorkDriveHint, IsolationMiss.Hint(["At line:1 char:1", line], _ => null, _ => good));
        Assert.Contains("Convert-Path", ShellText.IsolationWorkDriveHint, StringComparison.Ordinal);
    }

    /// <summary>pwsh 7's ConciseView block, as an isolated run printed it (2026-12-09, pwsh 7.7.1 from its zip).</summary>
    private static string[] Pwsh7Block(string cmdlet, string message) =>
        [cmdlet + ": ", "Line |", "   7 |  " + cmdlet + " -Force p1.txt", "     |  ~~~~~~~~~~~~~~~~~~~~~~~~~", "     | " + message];

    [Theory]
    [InlineData("Remove-Item")]
    [InlineData("Move-Item")]
    [InlineData("Rename-Item")]
    public void Hint_Pwsh7sDriveRootRefusal_SaysToGiveTheRealPath(string cmdlet)
    {
        var good = new ShellProgramVerdict(ShellMark.Good, "");

        Assert.Equal(ShellText.IsolationWorkDriveHint, IsolationMiss.Hint(Pwsh7Block(cmdlet, "Access to the path 'D:\\' is denied."), _ => null, _ => good));
    }

    [Fact]
    public void Hint_Pwsh7sOtherFailures_AreNoWorkDriveRefusal()
    {
        var good = new ShellProgramVerdict(ShellMark.Good, "");

        Assert.Null(IsolationMiss.Hint(Pwsh7Block("Remove-Item", "Cannot find path 'Work:\\nothere.txt' because it does not exist."), _ => null, _ => good));
        Assert.Null(IsolationMiss.Hint(Pwsh7Block("Remove-Item", "Access to the path 'D:\\w\\x.txt' is denied."), _ => null, _ => good));   // a file's own refusal
        Assert.Null(IsolationMiss.Hint(Pwsh7Block("Set-Location", "Access to the path 'D:\\' is denied."), _ => null, _ => good));
        Assert.Null(IsolationMiss.Hint([.. Pwsh7Block("Remove-Item", "Cannot find path 'x'."), .. Pwsh7Block("Get-Item", "Access to the path 'D:\\' is denied.")], _ => null, _ => good));   // the head is the block's own
    }

    [Fact]
    public void Hint_APathNamedFailure_IsNoWorkDriveRefusal()
    {
        var good = new ShellProgramVerdict(ShellMark.Good, "");

        Assert.Null(IsolationMiss.Hint(["Remove-Item : Cannot find path 'Work:\\x' because it does not exist."], _ => null, _ => good));
        Assert.Null(IsolationMiss.Hint(["Remove-Item : Access to the path 'D:\\w\\x' is denied."], _ => null, _ => good));
        Assert.Null(IsolationMiss.Hint(["Get-Item : Access is denied"], _ => null, _ => good));
    }

    [Fact]
    public void Hint_AProgramAndTheWorkDrive_BothSentences_TheProgramFirst_TheRefusalOnce()
    {
        var bad = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder);

        string? hint = IsolationMiss.Hint(["Remove-Item : Access is denied", PowerShell51, "Move-Item : Access is denied"],
            name => name == "python" ? "C:\\Py\\python.exe" : null, _ => bad);

        Assert.Equal(ShellText.IsolationMissHint("python", "C:\\Py\\python.exe", ShellText.DoctorNeedsFolder, null) + "\n" + ShellText.IsolationWorkDriveHint, hint);
    }
}
