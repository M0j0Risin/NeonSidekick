using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The shell after the 2026-10-22 fixes (the fix plan's Phase 10): a cmd line with an unclosed quote and a PowerShell command defined
/// through its drive both ask; a script found after its interpreter, refused while it isn't there yet, read for the forbidden strings;
/// a drive-relative path judged; the output buffer counting bytes and cutting whole characters; ids never handed out twice; the trusted
/// files' tripwire.
/// </summary>
public sealed class ShellFixesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "shellfix-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly WorkingDirectory _files;

    public ShellFixesTests()
    {
        _root = Path.Combine(_dir, "work");
        Directory.CreateDirectory(_root);
        _files = new WorkingDirectory(() => _root, new ManualTimeProvider());
    }

    public void Dispose()
    {
        try { Junction.DeleteTree(_dir); } catch { /* best effort */ }
    }

    [Fact]
    public void ACmdLineWithAnUnclosedQuote_Asks()
    {
        Assert.Contains(CommandPrefix.Unreadable, CommandPrefix.All("echo \"a & del x", ShellKind.Cmd));
        Assert.DoesNotContain(CommandPrefix.Unreadable, CommandPrefix.All("echo \"a\" & dir", ShellKind.Cmd));
        Assert.DoesNotContain(CommandPrefix.Unreadable, CommandPrefix.All("echo ^\" & dir", ShellKind.Cmd));   // an escaped quote opens nothing
        Assert.True(CommandPrefix.CmdQuoteOpen("a \"b"));
        Assert.False(CommandPrefix.CmdQuoteOpen("a \"b\" ^\""));
    }

    [Fact]
    public void ACommandDefinedThroughItsDrive_Asks()
    {
        Assert.Contains(CommandPrefix.Unreadable, CommandPrefix.All("${function:git} = ${function:Remove-Item}; git status", ShellKind.PowerShell));
        Assert.Contains(CommandPrefix.Unreadable, CommandPrefix.All("$alias:ls = 'Remove-Item'; ls x", ShellKind.PowerShell));
        Assert.DoesNotContain(CommandPrefix.Unreadable, CommandPrefix.All("$x = 1; git status", ShellKind.PowerShell));
    }

    [Fact]
    public void AScript_IsFoundAfterItsInterpreter_AndOneNotThereYet_IsNamed()
    {
        File.WriteAllText(Path.Combine(_root, "job"), "print('x')");
        Assert.Equal(["job"], SqlitePolice.ScriptFiles("python job --fast", _root, _root).Select(s => s.Name));
        Assert.Equal(["a.sh"], SqlitePolice.MissingScripts("echo rm -rf x > a.sh && bash a.sh", _root, _root, ShellKind.PowerShell));
        Assert.Equal(["b.ps1"], SqlitePolice.MissingScripts((OperatingSystem.IsWindows() ? ".\\" : "./") + "b.ps1 -Force", _root, _root, ShellKind.PowerShell));   // off Windows "\" is no separator
        Assert.Empty(SqlitePolice.MissingScripts("python job && touch c.sh", _root, _root, ShellKind.PowerShell));
    }

    /// <summary>
    /// The not-there-yet check reads a statement's start (2026-12-09, an isolated hand run: the <c>.</c> of <c>Convert-Path .</c> read as
    /// dot-sourcing <c>w6.txt</c>): <c>.</c>, <c>source</c> and <c>call</c> run the next word only there, and a <c>./x</c> word only there or
    /// after a runner; every other runner still runs the word after it anywhere.
    /// </summary>
    [Fact]
    public void AMissingScript_IsOneALineRuns_NotOneItNamesOrMakes()
    {
        string dot = OperatingSystem.IsWindows() ? ".\\" : "./";   // off Windows "\" is no separator
        IReadOnlyList<string> Missing(string line) => SqlitePolice.MissingScripts(line, _root, _root, ShellKind.PowerShell);

        Assert.Empty(Missing("Move-Item -LiteralPath (Convert-Path w2.txt) -Destination (Join-Path (Convert-Path .) w6.txt)"));
        Assert.Empty(Missing("Set-Content ./notes.txt hi"));
        Assert.Empty(Missing("git diff source target"));
        Assert.Empty(Missing("echo call me.py"));

        Assert.Equal(["a.ps1"], Missing(". " + dot + "a.ps1"));
        Assert.Equal(["b.ps1"], Missing("x; . " + dot + "b.ps1"));
        Assert.Equal(["c.ps1"], Missing("(. " + dot + "c.ps1)"));
        Assert.Equal(["d.ps1"], Missing("$r = . " + dot + "d.ps1"));
        Assert.Equal(["e.bat"], Missing("cmd /c call e.bat"));
        Assert.Equal(["f.ps1"], Missing("& " + dot + "f.ps1"));
        Assert.Equal(["g.sh"], Missing("source ./g.sh"));
        Assert.Equal(["h.ps1"], Missing("Get-Item x | ForEach-Object { . " + dot + "h.ps1 }"));
        Assert.Equal(["i.py"], Missing("echo hi > log.txt; Write-Output x && python i.py"));
    }

    /// <summary>
    /// The scripts a line runs past an interpreter's flags, a prefix program, a new line or a shell keyword (2026-12-10, review #15, #39:
    /// <c>bash -x ./a.sh</c>, <c>nohup ./a.sh</c> and a <c>./a.sh</c> on the next line ran unread).
    /// </summary>
    [Fact]
    public void AMissingScript_IsFound_PastFlagsPrefixesNewLinesAndKeywords()
    {
        string dot = OperatingSystem.IsWindows() ? ".\\" : "./";
        IReadOnlyList<string> Missing(string line) => SqlitePolice.MissingScripts(line, _root, _root, ShellKind.Bash);

        Assert.Equal(["a.sh"], Missing("bash -x ./a.sh"));
        Assert.Equal(["a.sh"], Missing("bash -x a.sh"));
        Assert.Equal(["a.ps1"], Missing("powershell -NoProfile -File " + dot + "a.ps1"));
        Assert.Equal(["a.py"], Missing("python -X utf8 a.py"));
        Assert.Empty(Missing("bash -c ./a.sh"));   // inline code: the word is a command line, not a file
        Assert.Equal(["n.sh"], Missing("nohup ./n.sh"));
        Assert.Equal(["s.sh"], Missing("sudo ./s.sh"));
        Assert.Equal(["s.sh"], Missing("sudo -E ./s.sh"));
        Assert.Equal(["t.sh"], Missing("timeout 5 ./t.sh"));
        Assert.Equal(["e.sh"], Missing("env X=1 ./e.sh"));
        Assert.Equal(["e.sh"], Missing("nohup bash e.sh"));
        Assert.Equal(["l.sh"], Missing("echo hi > l.sh\n./l.sh"));
        Assert.Equal(["l.ps1"], Missing("Set-Content l.ps1 x\r\n. " + dot + "l.ps1"));
        Assert.Equal(["l.sh"], Missing("echo x > l.sh\nsource l.sh"));
        Assert.Equal(["k.sh"], Missing("if true; then ./k.sh; fi"));
        Assert.Equal(["k.sh"], Missing("for f in 1; do ./k.sh; done"));

        // The 2026-12-09 lines still pass, and a word after a non-runner stays a word.
        Assert.Empty(Missing("Move-Item -LiteralPath (Convert-Path w2.txt) -Destination (Join-Path (Convert-Path .) w6.txt)"));
        Assert.Empty(Missing("Set-Content ./notes.txt hi"));
        Assert.Empty(Missing("echo then ./x.sh"));
        Assert.Empty(Missing("git log --format=%H -- ./x.sh"));
    }

    /// <summary>
    /// A <c>./x</c> word runs wherever a launcher puts it (2026-12-11, review #2, #19): after assignments, in backticks, after sudo's or xargs'
    /// own words, exec, Start-Process, cmd's start and find's -exec; each runner's inline options by its own rules (review #26).
    /// </summary>
    [Fact]
    public void AMissingScript_IsFound_UnderLaunchers_AndEachRunnersOwnOptions()
    {
        string dot = OperatingSystem.IsWindows() ? ".\\" : "./";
        IReadOnlyList<string> Missing(string line) => SqlitePolice.MissingScripts(line, _root, _root, ShellKind.Bash);

        foreach (string line in (string[])["X=1 ./a.sh", "X=1 Y=2 ./a.sh", "echo `./a.sh`", "sudo -u root ./a.sh", "xargs -n 1 ./a.sh", "exec ./a.sh",
            "eval ./a.sh", "find . -name x -exec ./a.sh {} ;", "Start-Process " + dot + "a.sh", "cmd /c start " + dot + "a.sh"])
        {
            Assert.True(Missing(line) is ["a.sh"], line);
        }

        Assert.Empty(Missing("powershell -ex Bypass -c x"));
        Assert.Empty(Missing("powershell -ex Bypass -Comm x"));
        Assert.Empty(Missing("perl -E 'say 1'"));
        Assert.Equal(["a.py"], Missing("python -E a.py"));   // python's -E is a flag
        Assert.Equal(["a.ps1"], Missing("pwsh -ex Bypass -f " + dot + "a.ps1"));

        // An unknown PowerShell switch is a plain flag, never inline code (2026-12-13, review #2); the value switches only pwsh knows skip their value.
        foreach (string options in (string[])["-Login", "-l", "-ConfigurationName x", "-wd sub", "-SettingsFile s.json", "-NoProfileLoadTime", "-Login -File"])
        {
            Assert.True(Missing("pwsh " + options + " " + dot + "a.ps1") is ["a.ps1"], options);
        }

        Assert.Empty(Missing("pwsh -Version 5.1 -Command x"));
        Assert.Empty(Missing("pwsh -cwa x"));
        Assert.Empty(Missing("pwsh -CommandWithArgs x"));
        // pwsh reads no switch in a colon form (2026-12-14, review #3, probed on 7.7.1): the colon word is its script file, so what follows is
        // that script's argument, never run; on Windows no such file can be, on a Mac it is a path (PwshsColonWord_IsItsScript_AndIsRead).
        Assert.DoesNotContain("a.ps1", Missing("pwsh -ExecutionPolicy:Bypass " + dot + "a.ps1"));
        Assert.DoesNotContain("x", Missing("pwsh -Command:x"));

        // pwsh's switches as pwsh matches them (2026-12-13, review #1): any start at least the switch's shortest, a /, -- or Unicode dash before it,
        // the value stepped over; a word that names no switch is the script.
        string value = OperatingSystem.IsWindows() ? @"C:\tmp" : "/tmp";
        foreach (string options in (string[])["-workingdir " + value, "-settingsf x.json", "/wd " + value, "--workingdirectory " + value,
            "\u2013wd " + value, "-custom pipe", "-config x", "-ex Bypass", "-o text", "/NoProfile"])
        {
            Assert.True(Missing("pwsh " + options + " " + dot + "db.ps1") is ["db.ps1"], options);
        }

        Assert.Empty(Missing("pwsh -e ZQBjAGgAbwA="));   // -e is -EncodedCommand

        // An unspaced $( or @( opens a command (2026-12-13, review #28): its script is found, as a spaced one's is.
        foreach (string line in (string[])["echo $(./a.sh)", "echo @(./a.sh)", "echo $(bash a.sh)"])
        {
            Assert.True(Missing(line) is ["a.sh"], line);
        }

        // A substitution anywhere in a word is read as a statement of its own (2026-12-13, review #7), nested ones too.
        foreach (string line in (string[])["out=$(./a.sh)", "\"$(./a.sh)\"", "x=\"$(./a.sh)\"", "\"$(./a.sh arg)\"", "echo \"$(echo $(./a.sh))\"",
            "x=`./a.sh`"])
        {
            Assert.True(Missing(line) is ["a.sh"], line);
        }

        Assert.Equal(["dbtool"], Missing("echo $(./dbtool)"));
        Assert.Empty(Missing("echo \"$(date)\""));

        // The narrowing of 2026-12-09 holds: a ./x word after an ordinary command is a word.
        Assert.Empty(Missing("Set-Content ./notes.txt hi"));
        Assert.Empty(Missing("echo then ./x.sh"));
        Assert.Empty(Missing("git log --format=%H -- ./x.sh"));
        Assert.Empty(Missing("echo X=1 ./x.sh"));
        Assert.Empty(Missing("sudo ls; echo ./x.sh"));   // a break ends what sudo runs
    }

    /// <summary>
    /// The scripts found past pwsh's switches and in a substitution are read once they're there (2026-12-13, review #1, #7), as
    /// <see cref="AScript_IsFoundAfterItsInterpreter_AndOneNotThereYet_IsNamed"/>'s are.
    /// </summary>
    [Fact]
    public void AScript_PastPwshSwitchesOrInASubstitution_IsRead()
    {
        File.WriteAllText(Path.Combine(_root, "db.ps1"), "x");
        File.WriteAllText(Path.Combine(_root, "db.sh"), "x");
        File.WriteAllText(Path.Combine(_root, "dbtool"), "x");
        string dot = OperatingSystem.IsWindows() ? ".\\" : "./";
        string value = OperatingSystem.IsWindows() ? @"C:\tmp" : "/tmp";
        IEnumerable<string> Read(string line) => SqlitePolice.ScriptFiles(line, _root, _root).Select(s => s.Name);

        foreach (string options in (string[])["-workingdir " + value, "/wd " + value, "--workingdirectory " + value, "\u2013wd " + value, "-settingsf x.json"])
        {
            Assert.True(Read("pwsh " + options + " " + dot + "db.ps1").SequenceEqual(["db.ps1"]), options);
        }

        foreach (string line in (string[])["out=$(./db.sh)", "\"$(./db.sh)\"", "x=\"$(./db.sh)\"", "\"$(./db.sh arg)\""])
        {
            Assert.True(Read(line).SequenceEqual(["db.sh"]), line);
        }

        Assert.Equal(["dbtool"], Read("echo $(./dbtool)"));
    }

    /// <summary>
    /// The missing-script refusal reads only the substitutions the shell runs (2026-12-14, review #8): one in single quotes, escaped, or (PowerShell)
    /// a backtick span is text, so a commit message naming a script isn't refused; a live one still is.
    /// </summary>
    [Fact]
    public void AMissingScript_InAQuotedOrEscapedSubstitution_IsNoScriptTheLineRuns()
    {
        Assert.Empty(SqlitePolice.MissingScripts("git commit -m 'run $(./setup.sh) first'", _root, _root, ShellKind.Bash));
        Assert.Empty(SqlitePolice.MissingScripts("echo \\$(./setup.sh)", _root, _root, ShellKind.Bash));
        Assert.Empty(SqlitePolice.MissingScripts("git commit -m 'run $(./setup.sh) first'", _root, _root, ShellKind.PowerShell));
        Assert.Empty(SqlitePolice.MissingScripts("git commit -m \"see `./run.sh` notes\"", _root, _root, ShellKind.PowerShell));
        Assert.Empty(SqlitePolice.MissingScripts("echo \"`$(./setup.sh)\"", _root, _root, ShellKind.PowerShell));

        Assert.Equal(["setup.sh"], SqlitePolice.MissingScripts("git commit -m \"run $(./setup.sh) first\"", _root, _root, ShellKind.Bash));
        Assert.Equal(["setup.sh"], SqlitePolice.MissingScripts("git commit -m \"run $(./setup.sh) first\"", _root, _root, ShellKind.PowerShell));
        Assert.Equal(["run.sh"], SqlitePolice.MissingScripts("git commit -m \"see `./run.sh` notes\"", _root, _root, ShellKind.Bash));
    }

    /// <summary>pwsh's colon word is its script file (2026-12-14, review #3, probed on pwsh 7.7.1); a Mac can hold <c>-File:./w.ps1</c> as a path.</summary>
    [UnixFact]
    public void PwshsColonWord_IsItsScript_AndIsRead()
    {
        string folder = Path.Combine(_root, "-File:.");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "w.ps1"), "x");

        Assert.Equal(["w.ps1"], SqlitePolice.ScriptFiles("pwsh -NoProfile -File:./w.ps1", _root, _root).Select(s => s.Name));
        Assert.Empty(SqlitePolice.MissingScripts("pwsh -NoProfile -File:./w.ps1", _root, _root, ShellKind.Bash));
        Assert.Equal(["v.ps1"], SqlitePolice.MissingScripts("pwsh -File:./v.ps1", _root, _root, ShellKind.Bash));
    }

    /// <summary>A rooted script after pwsh is its script, not a <c>/</c> switch (2026-12-13, review #1): pwsh runs <c>/tmp/x.ps1</c>.</summary>
    [UnixFact]
    public void ARootedScript_AfterPwsh_IsTheScript()
    {
        Assert.Equal(["db.ps1"], SqlitePolice.MissingScripts("pwsh " + Path.Combine(_root, "db.ps1"), _root, _root, ShellKind.Bash));
    }

    /// <summary>pwsh's switches as its own parser matches them (2026-12-13, review #1): the first in its order a word starts, at least that switch's shortest.</summary>
    [Theory]
    [InlineData("-wo", "workingdirectory")]
    [InlineData("-workingdir", "workingdirectory")]
    [InlineData("/wd", "workingdirectory")]
    [InlineData("--workingdirectory", "workingdirectory")]
    [InlineData("\u2013wd", "workingdirectory")]
    [InlineData("-w", "windowstyle")]
    [InlineData("-e", "encodedcommand")]
    [InlineData("-ec", "encodedcommand")]
    [InlineData("-ex", "executionpolicy")]
    [InlineData("-ep", "executionpolicy")]
    [InlineData("-s", "servermode")]
    [InlineData("-c", "command")]
    [InlineData("-cwa", "commandwithargs")]
    [InlineData("-Command:x", "command")]
    [InlineData("-settings", "settingsfile")]
    [InlineData("-config", "configurationname")]
    [InlineData("-v", "version")]
    [InlineData("/tmp/x.ps1", null)]
    [InlineData("-conf", null)]
    [InlineData("-", null)]
    public void PowerShellSwitchName_MatchesAsPwshDoes(string word, string? name)
    {
        Assert.Equal(name, ShellLaunchers.PowerShellSwitchName(word));
    }

    [Fact]
    public void AMissingScript_PassesOnlyWhenAsked_AndEveryOtherCheckStillRuns()
    {
        var effective = new AppSettingsData { ShellPolice = true, ShellPoliceForbiddenStrings = ["neon-forbidden-marker"] };
        CommandRequest Request(string line) => new("powershell", line, []);
        Assert.Equal(ShellText.ScriptMissing("missing.py"), ShellPoliceChecks.Judge(Request("python missing.py"), "python missing.py", _root, _files, effective)!.ModelText);
        Assert.Null(ShellPoliceChecks.Judge(Request("python missing.py"), "python missing.py", _root, _files, effective, missingScriptsPass: true));

        // The line's own forbidden string, and a script that is there and too big, are refused all the same.
        Assert.Equal(ShellText.Forbidden, ShellPoliceChecks.Judge(Request("python missing.py neon-forbidden-marker"), "python missing.py neon-forbidden-marker", _root, _files, effective, missingScriptsPass: true)!.ModelText);
        File.WriteAllText(Path.Combine(_root, "big.py"), new string('#', (int)SqlitePolice.MaxScriptBytes + 1));
        Assert.Equal(ShellText.ScriptTooLarge(SqlitePolice.MaxScriptBytes), ShellPoliceChecks.Judge(Request("python big.py && python missing.py"), "python big.py && python missing.py", _root, _files, effective, missingScriptsPass: true)!.ModelText);
    }

    // ── the police's jurisdiction (2026-12-04, the user's ask) ──

    /// <summary>Police off covers nothing; on, the outside and trusted paths always, the other four by their switches.</summary>
    [Fact]
    public void ThePolicesJurisdiction_CoversPathsAndTrustedAlways_TheOthersByTheirSwitch()
    {
        var all = Enum.GetValues<PoliceJurisdiction>();
        Assert.All(all, which => Assert.True(ShellPoliceChecks.Covers(new AppSettingsData(), which)));
        Assert.All(all, which => Assert.False(ShellPoliceChecks.Covers(new AppSettingsData { ShellPolice = false }, which)));

        var none = new AppSettingsData { ShellPoliceProjectFile = false, ShellPoliceStrings = false, ShellPoliceDatabases = false, ShellPoliceAdmin = false };
        Assert.True(ShellPoliceChecks.Covers(none, PoliceJurisdiction.OutsideAndTrustedPaths));
        Assert.All(ShellPoliceChecks.Switchable, which => Assert.False(ShellPoliceChecks.Covers(none, which)));

        Assert.False(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceStrings = false }, PoliceJurisdiction.Strings));
        Assert.True(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceStrings = false }, PoliceJurisdiction.Databases));
        Assert.False(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceDatabases = false }, PoliceJurisdiction.Databases));
        Assert.True(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceDatabases = false }, PoliceJurisdiction.Admin));
        Assert.False(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceAdmin = false }, PoliceJurisdiction.Admin));
        Assert.False(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceProjectFile = false }, PoliceJurisdiction.ProjectFile));
        Assert.True(ShellPoliceChecks.Covers(new AppSettingsData { ShellPoliceProjectFile = false }, PoliceJurisdiction.OutsideAndTrustedPaths));
    }

    /// <summary>
    /// The project file is its own jurisdiction (2026-12-04, the user's ask): on, a line or a script naming it is refused as a trusted file; off,
    /// it passes while <c>.git</c> beside it is still refused.
    /// </summary>
    [Fact]
    public void Judge_TheProjectFile_FollowsItsOwnSwitch_TheTrustedFilesStay()
    {
        using var _ = WriteGuard.Configure(new WriteGuardFacts(() => null, () => null, () => [], () => null, () => false, () => null));
        ShellPoliceRefusal? Judge(string line, AppSettingsData effective) =>
            ShellPoliceChecks.Judge(new CommandRequest("powershell", line, []), line, _root, _files, effective);
        File.WriteAllText(Path.Combine(_root, "notes.ps1"), "Add-Content AGENTS.md 'more'");
        var off = new AppSettingsData { ShellPoliceProjectFile = false };

        Assert.Equal(ShellText.TrustedPoliced, Judge("Add-Content NEON.md 'x'", new AppSettingsData())!.ModelText);
        Assert.Equal(ShellText.TrustedPoliced, Judge("pwsh -File notes.ps1", new AppSettingsData())!.ModelText);
        Assert.Null(Judge("Add-Content NEON.md 'x'", off));
        Assert.Null(Judge("Set-Content CLAUDE.md 'x'", off));
        Assert.Null(Judge("pwsh -File notes.ps1", off));
        // With the project file let go, .git's sentence no longer sends the model to write_file "with the user's yes" (2026-12-05, a review finding).
        Assert.Equal(ShellText.TrustedPolicedFree, Judge("cat .git/config", off)!.ModelText);
        Assert.DoesNotContain("project file", ShellText.TrustedPolicedFree, StringComparison.Ordinal);
    }

    /// <summary>
    /// The file tools follow the same switch (2026-12-04, the user's pick "shell and file tools"): a write to the project file asks while it's
    /// held, and goes unasked while <see cref="WriteGuardFacts.ProjectFileFree"/> says the user let it go; other trusted writes stay refused.
    /// </summary>
    [Fact]
    public void TheWriteGuard_AsksForTheProjectFile_UnlessItsFree()
    {
        bool free = false;
        using var facts = WriteGuard.Configure(new WriteGuardFacts(() => null, () => _root, () => [], () => null, () => false, () => null, ProjectFileFree: () => free));

        Assert.Equal(FileOutcome.ProjectFileAsk, _files.Resolve("AGENTS.md", forWrite: true, out _));
        Assert.EndsWith(FileText.GuardedPathsSentence, new WriteFileTool(_files).Description, StringComparison.Ordinal);
        free = true;
        Assert.Equal(FileOutcome.Ok, _files.Resolve("AGENTS.md", forWrite: true, out _));
        // The writers' descriptions say so at the next tool list (2026-12-05, a review finding): no "only when the user allows it".
        Assert.EndsWith(FileText.GuardedPathsFreeSentence, new WriteFileTool(_files).Description, StringComparison.Ordinal);
        Assert.EndsWith(FileText.GuardedPathsFreeSentence, new PatchFileTool(_files).Description, StringComparison.Ordinal);
        Assert.EndsWith(FileText.GuardedPathsFreeSentence, new MoveTool(_files).Description, StringComparison.Ordinal);
        Assert.EndsWith(FileText.GuardedPathsFreeSentence, new CopyTool(_files).Description, StringComparison.Ordinal);
        Assert.Equal(FileOutcome.Ok, _files.Resolve("NEON.md", forWrite: true, out _));
        Assert.NotEqual(FileOutcome.Ok, _files.Resolve(".git/config", forWrite: true, out _));
    }

    /// <summary>
    /// Each switch off lets its own check through, in the line and in a script it runs, and nothing else: with every switch off a path outside,
    /// <c>.git</c>, a missing script and one over 1 MB are still refused (they serve every jurisdiction, the always-on trusted files' too). With
    /// each on, the same lines are refused as before.
    /// </summary>
    [Fact]
    public void Judge_WithEachSwitchOff_LetsThatCheckThrough_AndKeepsThePathsAndTheScriptRefusals()
    {
        using var _ = WriteGuard.Configure(new WriteGuardFacts(() => null, () => null, () => [], () => null, () => false, () => null));
        _files.Databases = () => DatabaseGuard.ByExtension;
        _files.ServerDatabases = () => new ServerDatabaseGuard([new("PostgreSQL", "postgres_query", "postgres_execute", ServerDatabasePolice.PostgresWords, ["pg01"])]);
        _files.AdminFamilies = () => new AdminGuard(true, true, true);
        AppSettingsData Data(bool strings = true, bool databases = true, bool admin = true) =>
            new() { ShellPoliceForbiddenStrings = ["neon-forbidden-marker"], ShellPoliceStrings = strings, ShellPoliceDatabases = databases, ShellPoliceAdmin = admin };
        ShellPoliceRefusal? Judge(string line, AppSettingsData effective) =>
            ShellPoliceChecks.Judge(new CommandRequest("powershell", line, []), line, _root, _files, effective);
        File.WriteAllText(Path.Combine(_root, "s.py"), "print('neon-forbidden-marker')");

        Assert.Equal(ShellText.Forbidden, Judge("echo neon-forbidden-marker", Data())!.ModelText);
        Assert.Equal(ShellText.Forbidden, Judge("python s.py", Data())!.ModelText);
        Assert.Equal(ShellText.SqlitePoliced, Judge("sqlite3 shop.db", Data())!.ModelText);
        Assert.StartsWith(ShellText.ServerDatabaseHead, Judge("psql -h pg01", Data())!.ModelText, StringComparison.Ordinal);
        Assert.Equal(ShellText.AdminPoliced(AdminPolice.ServicesFamily), Judge("sc stop Spooler", Data())!.ModelText);

        Assert.Null(Judge("echo neon-forbidden-marker", Data(strings: false)));
        Assert.Null(Judge("python s.py", Data(strings: false)));
        Assert.Null(Judge("sqlite3 shop.db", Data(databases: false)));
        Assert.Null(Judge("psql -h pg01", Data(databases: false)));
        Assert.Null(Judge("sc stop Spooler", Data(admin: false)));
        Assert.Equal(ShellText.SqlitePoliced, Judge("sqlite3 shop.db", Data(strings: false, admin: false))!.ModelText);   // only its own switch

        var off = Data(strings: false, databases: false, admin: false);
        Assert.True(ShellText.IsOutside(Judge("cat ~/notes.txt", off)!.ModelText));
        Assert.Equal(ShellText.TrustedPoliced, Judge("cat .git/config", off)!.ModelText);
        Assert.Equal(ShellText.ScriptMissing("missing.py"), Judge("python missing.py", off)!.ModelText);
        File.WriteAllText(Path.Combine(_root, "big.py"), new string('#', (int)SqlitePolice.MaxScriptBytes + 1));
        Assert.Equal(ShellText.ScriptTooLarge(SqlitePolice.MaxScriptBytes), Judge("python big.py", off)!.ModelText);

        // execute_code's script files (CodeScripts) follow the same switches.
        File.WriteAllText(Path.Combine(_root, "reach.py"), "import sqlite3\nsqlite3.connect('shop.db')");
        var request = new CommandRequest("python", "exec(open('reach.py').read())", [], IsScript: true);
        Assert.Equal(ShellText.SqlitePoliced, ShellPoliceChecks.CodeScripts(request, "python reach.py", _root, _files, Data())?.ModelText);
        Assert.Null(ShellPoliceChecks.CodeScripts(request, "python reach.py", _root, _files, Data(databases: false)));
    }

    /// <summary>The file tools' write guard isn't the police: with Databases off it still refuses a database file (the delegate stays set).</summary>
    [Fact]
    public void TheWriteGuard_StillRefusesADatabaseFile_WithDatabasesOff()
    {
        _files.Databases = () => DatabaseGuard.ByExtension;
        var effective = new AppSettingsData { ShellPoliceDatabases = false };

        Assert.False(ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases));
        Assert.Equal(FileOutcome.DatabaseProtected, _files.Resolve("shop.db", forWrite: true, out _));
    }

    [Fact]
    public void TheForbiddenStrings_AreReadInAScriptTheLineRuns()
    {
        File.WriteAllText(Path.Combine(_root, "run.ps1"), "Write-Host hi\nformat c:");
        var effective = new AppSettingsData { ShellPolice = true, ShellPoliceForbiddenStrings = ["format c:"] };
        var refused = ShellPoliceChecks.ScriptChecks(new CommandRequest("powershell", "pwsh -File run.ps1", []), "pwsh -File run.ps1", _root, _files, effective);
        Assert.Equal(ShellText.Forbidden, refused!.ModelText);
        Assert.Null(ShellPoliceChecks.ScriptChecks(new CommandRequest("powershell", "pwsh -File run.ps1", []), "pwsh -File run.ps1", _root, _files, new AppSettingsData { ShellPolice = false, ShellPoliceForbiddenStrings = ["format c:"] }));
    }

    [WindowsFact]
    public void ADriveRelativePath_IsJudged()
    {
        char other = char.ToUpperInvariant(_root[0]) == 'Q' ? 'R' : 'Q';
        Assert.NotNull(PathPolice.Judge("type " + other + ":secret.txt", _files, _root, isScript: false, "cmd"));
        Assert.Null(PathPolice.Judge("type " + _root[0] + ":notes.txt", _files, _root, isScript: false, "cmd"));
        Assert.NotNull(PathPolice.Judge("type " + _root[0] + ":..\\..\\x.txt", _files, _root, isScript: false, "cmd"));
        Assert.NotNull(PathPolice.Judge("Get-Content $PROFILE", _files, _root, isScript: false, "powershell"));
    }

    [Fact]
    public void TheOutputBuffer_CountsBytes_AndCutsWholeCharacters()
    {
        var buffer = new OutputBuffer(maxLines: 100, maxBytes: 20_000);
        buffer.Append(new string('a', 6_000), false);
        buffer.Append(new string('b', 6_000), false);
        var kept = new List<OutputLine>();
        buffer.CopyFrom(1, kept);
        Assert.Single(kept);   // 24,000 bytes held as UTF-16 is past 20,000

        string emoji = string.Concat(Enumerable.Repeat("😀", OutputBuffer.MaxLineChars));
        buffer.Append(emoji, false);
        kept.Clear();
        buffer.CopyFrom(1, kept);
        string cut = kept[^1].Text;
        Assert.False(char.IsHighSurrogate(cut[^(OutputBuffer.CutMark.Length + 1)]));
    }

    [Fact]
    public void AnId_IsNeverHandedOutTwice()
    {
        string first = ShellRunner.NewId(new Random(7), "run_");
        string second = ShellRunner.NewId(new Random(7), "run_");
        Assert.NotEqual(first, second);
        Assert.Matches("^run_[0-9a-f]{6}$", second);
    }

    [Fact]
    public void TheTrustedFiles_AreATripwire_ButABareGitIsNot()
    {
        var guard = new TrustedFilesPolice.Guard(Path.Combine(_dir, "home"), _root);
        Assert.Equal(".git\\config", TrustedFilesPolice.Find("type .git\\config", guard));
        Assert.Equal(".neon/plans/x.md", TrustedFilesPolice.Find("echo x > .neon/plans/x.md", guard));
        Assert.Equal("CLAUDE.md", TrustedFilesPolice.Find("Set-Content CLAUDE.md 'x'", guard));
        Assert.NotNull(TrustedFilesPolice.Find("copy x " + Path.Combine(_dir, "home", "profiles", "p.json"), guard));
        Assert.NotNull(TrustedFilesPolice.Find("cat ~/.neonsidekick/configs/sql.json", guard));
        Assert.Null(TrustedFilesPolice.Find("git add . && git commit -m x", guard));
        Assert.Null(TrustedFilesPolice.Find("cat .gitignore .github/workflows/x.yml", guard));
        Assert.Equal("--git-dir=.git", TrustedFilesPolice.Find("hub --git-dir=.git x", guard));
    }

    /// <summary>
    /// Claude Code's files are on the tripwire (2026-11-02, review P12-2) with a refusal of their own; <c>claude --help</c> and a
    /// <c>.claudeignore</c> pass.
    /// </summary>
    [Fact]
    public void ClaudeCodesFiles_AreATripwire_WithTheirOwnRefusal()
    {
        var guard = new TrustedFilesPolice.Guard(Path.Combine(_dir, "home"), _root);
        string? named = TrustedFilesPolice.Find("echo {} > .claude/settings.json", guard);
        Assert.Equal(".claude/settings.json", named);
        Assert.True(TrustedFilesPolice.IsClaudeFile(named!));
        Assert.Equal(ShellText.ClaudePoliced, ShellText.TrustedPolicedFor(named!));
        Assert.Equal(".mcp.json", TrustedFilesPolice.Find("Set-Content .mcp.json '{}'", guard));
        Assert.Equal("sub\\.CLAUDE\\x", TrustedFilesPolice.Find("copy a sub\\.CLAUDE\\x", guard));
        Assert.Null(TrustedFilesPolice.Find("claude --help", guard));
        Assert.Null(TrustedFilesPolice.Find("cat .claudeignore claude.json", guard));
        Assert.Equal(ShellText.TrustedPoliced, ShellText.TrustedPolicedFor(".git/config"));
    }

    /// <summary>A repo's own skills are on the tripwire (2026-11-23, review #25) with a refusal that sends the change to the user; another .agents path passes.</summary>
    [Fact]
    public void ARepoSkillsFolder_IsATripwire_WithItsOwnRefusal()
    {
        var guard = new TrustedFilesPolice.Guard(Path.Combine(_dir, "home"), _root);
        string? named = TrustedFilesPolice.Find("echo x > .agents/skills/x/SKILL.md", guard);
        Assert.Equal(".agents/skills/x/SKILL.md", named);
        Assert.Equal(ShellText.ProjectSkillsPoliced, ShellText.TrustedPolicedFor(named!));
        Assert.Equal(ShellText.ProjectSkillsPoliced, ShellText.TrustedPolicedFor(".agents/skills/x/SKILL.md"));
        Assert.Null(TrustedFilesPolice.Find("cat .agents/notes.md", guard));
    }
}
