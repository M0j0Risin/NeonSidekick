using System.Diagnostics;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/shell</c>'s pure parts (2026-12-01, the user's ask and picks): the parser (<see cref="ShellCommand"/>), the check's order and outcome
/// (<see cref="ShellCheck"/>), the doctor's verdicts and status block (<see cref="ShellDoctor"/>), the environment's groups
/// (<see cref="ShellEnvironmentView"/>), the <i>Shell isolation</i> page's footer (<see cref="ShellIsolationView"/>) and headless's lines
/// (<see cref="SidekickApp.HeadlessShellLinesAsync"/>). Paths are built under a temp base, so the Mac leg reads them as it does Windows'.
/// </summary>
public sealed class ShellCommandsTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-shellcmd-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => WorkingDirectory.DeleteDirectoryQuietly(_base);

    private static string Plain(ShellReport report) => string.Join("\n", report.Lines.Select(line => line.Plain));

    // ── the parser ──

    [Theory]
    [InlineData("", ShellVerb.Tab, "")]
    [InlineData("  ", ShellVerb.Tab, "")]
    [InlineData("doctor", ShellVerb.Doctor, "")]
    [InlineData("DOCTOR", ShellVerb.Doctor, "")]
    [InlineData("env", ShellVerb.Env, "")]
    [InlineData("check git status", ShellVerb.Check, "git status")]
    [InlineData("check --shell cmd dir", ShellVerb.Check, "--shell cmd dir")]
    [InlineData("isolation", ShellVerb.IsolationLand, "")]
    [InlineData("isolation ON", ShellVerb.IsolationSet, "on")]
    [InlineData("isolation off", ShellVerb.IsolationSet, "off")]
    [InlineData("isolation purge", ShellVerb.Purge, "")]
    [InlineData("policy", ShellVerb.PolicyLand, "")]
    [InlineData("policy yolo", ShellVerb.PolicySet, "yolo")]
    [InlineData("policy Ask", ShellVerb.PolicySet, "ask")]
    [InlineData("police", ShellVerb.PoliceLand, "")]
    [InlineData("police off", ShellVerb.PoliceSet, "off")]
    [InlineData("readfolders", ShellVerb.ReadFoldersLand, "")]
    [InlineData(@"readfolders C:\X", ShellVerb.ReadFolderAdd, @"C:\X")]   // the folder's case kept (2026-12-03, item #2)
    [InlineData(@"READFOLDERS c:\x", ShellVerb.ReadFolderAdd, @"c:\x")]
    [InlineData(@"readfolders ""C:\Program Files\X""", ShellVerb.ReadFolderAdd, @"""C:\Program Files\X""")]   // unquoted by the add step
    public void Parse_ReadsEachForm(string args, ShellVerb verb, string value)
    {
        var parsed = ShellCommand.Parse(args);

        Assert.Equal(verb, parsed.Verb);
        Assert.Equal(value, parsed.Value);
    }

    [Theory]
    [InlineData("nope", ShellText.Usage)]
    [InlineData("doctor now", ShellText.Usage)]
    [InlineData("env x", ShellText.Usage)]
    [InlineData("check", ShellText.CheckUsage)]
    [InlineData("isolation maybe", ShellText.IsolationUsage)]
    [InlineData("policy loose", ShellText.PolicyUsage)]
    [InlineData("police sometimes", ShellText.PoliceUsage)]
    public void Parse_AWrongForm_IsItsUsageLine(string args, string usage)
    {
        var parsed = ShellCommand.Parse(args);

        Assert.Equal(ShellVerb.Usage, parsed.Verb);
        Assert.Equal(usage, parsed.Value);
        Assert.Null(parsed.Field);
    }

    /// <summary>The forms that ask first are yolo, police off and the purge; the reports read; each setting form names its field.</summary>
    [Fact]
    public void Parse_AsksReadsAndFields()
    {
        Assert.True(ShellCommand.Parse("policy yolo").Asks);
        Assert.False(ShellCommand.Parse("policy ask").Asks);
        Assert.True(ShellCommand.Parse("police off").Asks);
        Assert.False(ShellCommand.Parse("police on").Asks);
        Assert.True(ShellCommand.Parse("isolation purge").Asks);
        Assert.False(ShellCommand.Parse("isolation on").Asks);
        Assert.True(ShellCommand.Parse(@"readfolders C:\X").Asks);   // its yes/no (2026-12-03, item #2)
        Assert.False(ShellCommand.Parse("readfolders").Asks);
        Assert.False(ShellCommand.Parse(@"readfolders C:\X").Reads);
        Assert.Equal(SettingsField.ShellIsolationReadFolders, ShellCommand.Parse("readfolders").Field);
        Assert.Equal(SettingsField.ShellIsolationReadFolders, ShellCommand.Parse(@"readfolders C:\X").Field);

        Assert.True(ShellCommand.Parse("doctor").Reads);
        Assert.True(ShellCommand.Parse("check x").Reads);
        Assert.True(ShellCommand.Parse("env").Reads);
        Assert.False(ShellCommand.Parse("").Reads);

        Assert.Equal(SettingsField.ShellCommandPolicy, ShellCommand.Parse("").Field);
        Assert.Equal(SettingsField.ShellCommandPolicy, ShellCommand.Parse("policy off").Field);
        Assert.Equal(SettingsField.ShellPolice, ShellCommand.Parse("police").Field);
        Assert.Equal(SettingsField.ShellIsolation, ShellCommand.Parse("isolation purge").Field);
        Assert.Null(ShellCommand.Parse("doctor").Field);
    }

    // ── the check ──

    private static ShellCheckFacts Check(CommandPreview policy, ShellPoliceRefusal? policed = null, bool police = true, bool isolation = false,
        string? unavailable = null, string? folderReason = null, ShellProgramVerdict? verdict = null) =>
        new("git push", null, police, policed, policy, isolation, folderReason, unavailable, "powershell.exe", verdict);

    [Fact]
    public void Check_AllowedLine_WouldRun()
    {
        var report = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Allowed, null), isolation: true));

        Assert.Contains(ShellText.OutcomeRuns, report.HeadingPlain);
        Assert.Contains(ShellText.CheckPoliceOk, Plain(report));
        Assert.Contains(ShellText.CheckPolicyAllowed, Plain(report));
        Assert.Contains(ShellText.CheckIsolationOk("powershell.exe"), Plain(report));
    }

    [Fact]
    public void Check_AnAsk_WouldAskYou_NamingTheFirstRefusedPrefix()
    {
        var report = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Asks, "git push")));

        Assert.Contains(ShellText.OutcomeAsks, report.HeadingPlain);
        Assert.Contains(ShellText.CheckPolicyAsks("git push"), Plain(report));
        Assert.DoesNotContain(ShellText.CheckIsolationLabel, Plain(report));   // isolation off: no line
    }

    /// <summary>Headless can't ask: the ask is a refusal there, said as such.</summary>
    [Fact]
    public void Check_CantAsk_IsRefused()
    {
        var report = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.CantAsk, "git push")));

        Assert.Contains(ShellText.OutcomeRefused, report.HeadingPlain);
        Assert.Contains(ShellText.CheckPolicyHeadless("git push"), Plain(report));
    }

    /// <summary>A police refusal ends the check: no policy or isolation line follows, and its leading "Error: " is dropped.</summary>
    [Fact]
    public void Check_APoliceRefusal_StopsThere()
    {
        var report = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Yolo, null), new ShellPoliceRefusal("Error: forbidden.", null), isolation: true));

        Assert.Contains(ShellText.OutcomeRefused, report.HeadingPlain);
        Assert.Contains("forbidden.", Plain(report));
        Assert.DoesNotContain("Error: ", Plain(report));
        Assert.DoesNotContain(ShellText.CheckPolicyLabel, Plain(report));
        Assert.DoesNotContain(ShellText.CheckIsolationLabel, Plain(report));
    }

    /// <summary>The police off is a skip, not a pass; a tripwire the setting doesn't switch still refuses.</summary>
    [Fact]
    public void Check_PoliceOff_IsASkip_ButATripwireStillRefuses()
    {
        var off = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Yolo, null), police: false));
        Assert.Contains(ShellText.CheckPoliceOff, Plain(off));
        Assert.Contains(ShellText.OutcomeRuns, off.HeadingPlain);

        var tripped = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Yolo, null), new ShellPoliceRefusal("x", "the database's file"), police: false));
        Assert.Contains("the database's file", Plain(tripped));
        Assert.Contains(ShellText.OutcomeRefused, tripped.HeadingPlain);
    }

    [Fact]
    public void Check_PolicyOff_IsRefused_BeforeIsolation()
    {
        var report = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Off, null), isolation: true));

        Assert.Contains(ShellText.CheckPolicyOff, Plain(report));
        Assert.DoesNotContain(ShellText.CheckIsolationLabel, Plain(report));
        Assert.Contains(ShellText.OutcomeRefused, report.HeadingPlain);
    }

    /// <summary>Isolation's refusals in their order: unavailable, then the folder, then the program (with the icacls line under it).</summary>
    [Fact]
    public void Check_IsolationRefusals()
    {
        var yolo = new CommandPreview(CommandPreviewKind.Yolo, null);
        Assert.Contains(ShellText.CheckIsolationUnavailable("no backend"), Plain(ShellCheck.Build(Check(yolo, isolation: true, unavailable: "no backend", folderReason: "too broad"))));
        Assert.Contains(ShellText.CheckFolderRefused("too broad"), Plain(ShellCheck.Build(Check(yolo, isolation: true, folderReason: "too broad"))));

        var verdict = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, "icacls x", "node.exe");
        string text = Plain(ShellCheck.Build(Check(yolo, isolation: true, verdict: verdict)));
        Assert.Contains(ShellText.CheckProgramRefused("powershell.exe", ShellText.DoctorNeedsAdmin), text);
        Assert.Contains("icacls x", text);
    }

    /// <summary>The <c>--shell</c> given shows after the line in the heading.</summary>
    [Fact]
    public void Check_TheShellGiven_ShowsInTheHeading()
    {
        var facts = Check(new CommandPreview(CommandPreviewKind.Yolo, null)) with { ShellGiven = "cmd" };

        Assert.Contains("--shell cmd", ShellCheck.Build(facts).HeadingPlain);
    }

    [Fact]
    public void Outcome_RefusedBeatsAskBeatsRun()
    {
        Assert.Equal(ShellText.OutcomeRefused, ShellCheck.Outcome([ShellMark.Good, ShellMark.Ask, ShellMark.Bad]));
        Assert.Equal(ShellText.OutcomeAsks, ShellCheck.Outcome([ShellMark.Good, ShellMark.Ask, ShellMark.Skip]));
        Assert.Equal(ShellText.OutcomeRuns, ShellCheck.Outcome([ShellMark.Good, ShellMark.Skip]));
    }

    // ── the doctor ──

    private ShellIsolationWant Want(params string[] readFolders) =>
        new(IsolationNetwork.None, Path.Combine(_base, "work"), readFolders, null, null, Path.Combine(_base, "user"), null);

    private string SystemFolder => Path.Combine(_base, "Windows");

    private string ProgramFiles => Path.Combine(_base, "Program Files");

    private ShellProgramVerdict Judge(string exe, ShellIsolationWant want, Func<string, ShellFolderAccess>? access = null) =>
        ShellDoctor.JudgeProgram(exe, want, [SystemFolder, ProgramFiles], [ProgramFiles], path => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), access, Path.Combine(SystemFolder, "powershell.exe"));

    [Fact]
    public void Judge_ASystemProgram_Runs()
    {
        var verdict = Judge(Path.Combine(SystemFolder, "cmd.exe"), Want());

        Assert.Equal(ShellMark.Good, verdict.Mark);
        Assert.Equal("", verdict.Note);
        Assert.Equal("cmd.exe", verdict.RunsAs);
    }

    [Fact]
    public void Judge_AProgramUnderAReadFolder_SaysSo()
    {
        string python = Path.Combine(_base, "Python313");
        var verdict = Judge(Path.Combine(python, "python.exe"), Want(python));

        Assert.Equal(ShellMark.Good, verdict.Mark);
        Assert.Equal(ShellText.DoctorViaReadFolder, verdict.Note);
    }

    [Fact]
    public void Judge_AProgramOutsideEveryFolder_NeedsAReadFolder()
    {
        var verdict = Judge(Path.Combine(_base, "tools", "x.exe"), Want());

        Assert.Equal(ShellMark.Bad, verdict.Mark);
        Assert.Equal(ShellText.DoctorNeedsFolder, verdict.Note);
        Assert.Null(verdict.Under);
    }

    /// <summary>A Program Files folder closed to containers (Node.js's): the administrator's note, with the icacls line under it.</summary>
    [Fact]
    public void Judge_AClosedProgramFilesFolder_NeedsAnAdministrator()
    {
        string node = Path.Combine(ProgramFiles, "nodejs");
        var verdict = Judge(Path.Combine(node, "node.exe"), Want(), _ => new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: false));

        Assert.Equal(ShellMark.Bad, verdict.Mark);
        Assert.Equal(ShellText.DoctorNeedsAdmin, verdict.Note);
        Assert.Equal(ShellText.OpenToContainersCommand(node), verdict.Under);
    }

    [Fact]
    public void StatusLines_NoContainer_IsOneLine_AndAMacIsSeatbelt()
    {
        var none = ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: true);
        Assert.Single(none);
        Assert.Contains(ShellText.NoContainerYet, none[0].Plain);

        var mac = ShellDoctor.StatusLines(null, null, isolationOn: true);
        Assert.Single(mac);
        Assert.Contains(ShellText.SeatbeltStatus, mac[0].Plain);
    }

    private ShellIsolationStatus Status(bool pending = false) => new(
        ShellContainer.NamePrefix + "abc", Path.Combine(_base, "AC"),
        [new ShellStatusGrant(Path.Combine(_base, "work"), Modify: true, Pending: pending), new ShellStatusGrant(Path.Combine(_base, "Python313"), Modify: false, Pending: false)],
        [new ShellStatusHolder(42, Self: true), new ShellStatusHolder(7, Self: false)]);

    [Fact]
    public void StatusLines_AContainer_ShowsItsGrants_AndTheOtherCopiesHoldingIt()
    {
        var lines = ShellDoctor.StatusLines(Status(), "238 KB", isolationOn: true);
        string text = string.Join("\n", lines.Select(line => line.Plain));

        Assert.Contains(ShellContainer.NamePrefix + "abc", text);
        Assert.Contains("238 KB", text);
        Assert.Contains(ShellText.GrantWrite, text);
        Assert.Contains(ShellText.GrantRead, text);
        Assert.DoesNotContain("pid 42", text);   // this copy isn't listed (2026-12-02)
        Assert.Contains(ShellText.HoldersLabel, text);
        Assert.Contains(ShellText.AnotherCopy(7), text);
        Assert.DoesNotContain(ShellText.HoldersLabel,   // this copy alone: no Holders line
            string.Join("\n", ShellDoctor.StatusLines(Status() with { Holders = [new ShellStatusHolder(42, Self: true)] }, "238 KB", isolationOn: true).Select(line => line.Plain)));
        Assert.DoesNotContain(ShellText.PurgeHint, text);   // isolation on: no hint
        Assert.DoesNotContain(lines, line => line.Warning);
    }

    /// <summary>Isolation off with a container left: the purge hint; a pending grant reads in the warning color; no size yet reads measuring.</summary>
    [Fact]
    public void StatusLines_IsolationOff_HintsThePurge_AndAPendingGrantWarns()
    {
        var lines = ShellDoctor.StatusLines(Status(pending: true), null, isolationOn: false);
        string text = string.Join("\n", lines.Select(line => line.Plain));

        Assert.Contains(ShellText.PurgeHint, text);
        Assert.Contains(ShellText.Measuring, text);
        Assert.Contains(lines, line => line.Warning && line.Plain.Contains(ShellText.GrantPending, StringComparison.Ordinal));
    }

    [Fact]
    public void Doctor_Build_ListsTheFolderToolsAndProbes()
    {
        var tools = new List<ShellDoctorTool>
        {
            new("powershell", Path.Combine(SystemFolder, "powershell.exe"), new ShellProgramVerdict(ShellMark.Good, "")),
            new("node", Path.Combine(ProgramFiles, "nodejs", "node.exe"), new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, "icacls y")),
            new("npm", null),
        };
        var probes = new List<ShellProbeLine> { new(ShellMark.Good, ShellText.LoopbackLabel, "refused") };
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, tools, probes, null));
        string text = Plain(report);

        Assert.Contains(ShellText.GrantWrite + "  " + ShellText.GrantOk, text);   // the folder row's column, no note (2026-12-03, items #1/#6)
        Assert.Contains("icacls y", text);
        Assert.Contains(ShellText.DoctorNotFound, text);
        Assert.Contains(ShellText.LoopbackLabel, text);
        Assert.Contains(report.Lines, line => line.IsBlank);   // the status block's end
        Assert.Contains(ShellText.DoctorRight(true, IsolationNetwork.None), report.HeadingPlain);
    }

    /// <summary>
    /// The doctor's heading names the network mode and wears the isolation glyph either way (2026-12-02, the user's asks): 🫧 on, 🦋 off; each two
    /// cells, so the heading's right edge holds.
    /// </summary>
    [Fact]
    public void Doctor_TheHeadingsRight_NamesTheNetwork_AndWearsItsGlyph()
    {
        Assert.Equal("🫧 isolation on · network: both", ShellText.DoctorRight(true, IsolationNetwork.Both));
        Assert.Equal("🫧 isolation on · network: none", ShellText.DoctorRight(true, IsolationNetwork.None));
        Assert.Equal("🦋 isolation off", ShellText.DoctorRight(false, IsolationNetwork.Both));
        Assert.Equal(2, NeonSidekick.UI.TextCells.Width(ShellText.IsolationOffGlyph));
        Assert.Equal(2, NeonSidekick.UI.TextCells.Width(NeonSidekick.UI.ScreenPane.IsolationGlyph));
    }

    [Fact]
    public void Doctor_Build_SkippedProbes_AndARefusedFolder()
    {
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", _base, true, false, IsolationNetwork.None,
            ShellIsolationStatus.None, null, "too broad", null, [], null, ShellText.DoctorProbesSkipped));
        string text = Plain(report);

        Assert.Contains("too broad", text);
        Assert.Contains(ShellText.GrantWrite + "  " + ShellText.StateNo, text);   // a refused folder: write no (2026-12-03)
        Assert.Contains(ShellText.DoctorProbesSkipped, text);
    }

    // ── the doctor's copy glyphs and notes (2026-12-01, plan purrfect-sleeping-plum item #5) ──

    /// <summary>A doctor with a long tool path, a read-folder note, a fix with its command, a tool not found and a probe, with a container.</summary>
    private (ShellReport Report, string Long, string Node, string Command) GlyphDoctor(bool copyGlyphs)
    {
        string longPath = Path.Combine(_base, "Users", new string('u', 30), "AppData", "Local", "Programs", "Python", "Python313", "python.exe");
        string node = Path.Combine(ProgramFiles, "nodejs", "node.exe");
        string command = ShellText.OpenToContainersCommand(Path.Combine(ProgramFiles, "nodejs"));
        var tools = new List<ShellDoctorTool>
        {
            new("powershell", Path.Combine(SystemFolder, "powershell.exe"), new ShellProgramVerdict(ShellMark.Good, "")),
            new("python", longPath, new ShellProgramVerdict(ShellMark.Good, ShellText.DoctorViaReadFolder)),
            new("node", node, new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsAdmin, command)),
            new("npm", null),
        };
        var probes = new List<ShellProbeLine> { new(ShellMark.Good, ShellText.LoopbackLabel, "refused") };
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            Status(), "238 KB", null, null, tools, probes, null), copyGlyphs);
        return (report, longPath, node, command);
    }

    private static string Drawn(ShellReportLine line, int width) => Spectre.Console.Markup.Remove(line.MarkupAt(width));

    /// <summary>The cell column of the ⧉ in a drawn line, or -1.</summary>
    private static int GlyphColumn(string drawn)
    {
        int at = drawn.IndexOf(NeonSidekick.UI.CodeFoldText.CopyGlyph, StringComparison.Ordinal);
        return at < 0 ? -1 : NeonSidekick.UI.TextCells.Width(drawn[..at]);
    }

    /// <summary>
    /// Each path row copies its full value (a tool's row its program's folder, later on 2026-12-02: what the read folders take), a fix's command
    /// line its whole command; notes, blanks, probes, holders and a tool not found nothing.
    /// </summary>
    [Fact]
    public void Doctor_Build_EachPathRow_CopiesItsFullValue_TheFixsLine_ItsCommand()
    {
        var (report, longPath, node, command) = GlyphDoctor(copyGlyphs: true);
        var status = Status();
        var copies = report.Lines.Where(line => line.Copy is not null).Select(line => line.Copy).ToList();

        Assert.Equal([status.ContainerName, status.ContainerFolder, status.Grants[0].Folder, status.Grants[1].Folder,
            Path.Combine(_base, "work"), SystemFolder, Path.GetDirectoryName(longPath), Path.GetDirectoryName(node), command], copies);
        Assert.All(report.Lines.Where(line => line.Copy is null && !line.IsBlank),
            line => Assert.DoesNotContain(NeonSidekick.UI.CodeFoldText.CopyGlyph, Drawn(line, 200)));   // no copy: no ⧉
        Assert.Contains(report.Lines, line => line.Copy is null && line.Plain.Contains(ShellText.DoctorNotFound, StringComparison.Ordinal));
        Assert.Contains(report.Lines, line => line.Copy is null && line.Plain.Contains(ShellText.AnotherCopy(7), StringComparison.Ordinal));
    }

    /// <summary>
    /// A row's note goes on its own line under it, at the path column and led by └ (dim, or a warning for a fix), the fix's command under the
    /// note's text; a row without a note has none. The warnings: the ✗ row, its note and its command, never a ✓ row's note.
    /// </summary>
    [Fact]
    public void Doctor_Build_NotesGoUnderTheirRow_WithTheTreeMark_TheCommandUnderTheNote()
    {
        var (report, longPath, node, command) = GlyphDoctor(copyGlyphs: false);
        var lines = report.Lines.ToList();
        int python = lines.FindIndex(line => line.Copy == Path.GetDirectoryName(longPath));   // a tool's row copies its folder (2026-12-02)
        int nodeRow = lines.FindIndex(line => line.Copy == Path.GetDirectoryName(node));
        int pathColumn = ShellText.ReportMargin.Length + 2 + "powershell".Length + 2;
        string indent = new(' ', pathColumn);

        Assert.Equal(indent + "└ " + ShellText.DoctorViaReadFolder, lines[python + 1].Plain);
        Assert.False(lines[python].Warning);
        Assert.False(lines[python + 1].Warning);
        Assert.Equal(indent + "└ " + ShellText.DoctorNeedsAdmin, lines[nodeRow + 1].Plain);
        Assert.Equal(indent + "  " + command, lines[nodeRow + 2].Plain);
        Assert.True(lines[nodeRow].Warning && lines[nodeRow + 1].Warning && lines[nodeRow + 2].Warning);
        int powershell = lines.FindIndex(line => line.Copy == SystemFolder);
        Assert.Equal(python, powershell + 2);   // no note: a blank, then the next tool's row (2026-12-02)
        Assert.True(lines[powershell + 1].IsBlank);
        int folder = lines.FindLastIndex(line => line.Copy == Path.Combine(_base, "work"));   // the folder row, after the status block's grant
        Assert.True(lines[folder + 1].IsBlank);   // a ✓ folder has no note (2026-12-03, plan reactive-taco item #6)
    }

    /// <summary>
    /// A blank line between each checklist entry (2026-12-02, the user's ask): before every row after the status block (the folder, each tool
    /// found or not, each probe), never inside an entry (a row, its note, its fix), and never two blanks together.
    /// </summary>
    [Fact]
    public void Doctor_Build_ABlankBetweenEachChecklistEntry_NoneInsideOne()
    {
        var (report, _, _, command) = GlyphDoctor(copyGlyphs: true);
        var lines = report.Lines.ToList();
        int statusEnd = StatusEnd(lines);
        bool IsEntry(ShellReportLine line) => !line.IsBlank && line.Copy != command && !line.Plain.TrimStart().StartsWith("└", StringComparison.Ordinal);
        var entries = Enumerable.Range(statusEnd + 1, lines.Count - statusEnd - 1).Where(i => IsEntry(lines[i])).ToList();

        Assert.Equal(6, entries.Count);   // the folder, powershell, python, node, npm, the probe
        Assert.All(entries, i => Assert.True(lines[i - 1].IsBlank, lines[i].Plain));
        Assert.DoesNotContain(Enumerable.Range(1, lines.Count - 1), i => lines[i].IsBlank && lines[i - 1].IsBlank);
        int nodeRow = lines.FindIndex(line => line.Copy is not null && line.Plain.Contains("node.exe", StringComparison.Ordinal));
        Assert.False(lines[nodeRow + 1].IsBlank);   // its note
        Assert.False(lines[nodeRow + 2].IsBlank);   // its fix
    }

    /// <summary>The skipped-probes line is an entry of its own, after a blank.</summary>
    [Fact]
    public void Doctor_Build_TheSkippedProbes_ComeAfterABlank()
    {
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", _base, true, false, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, [], null, ShellText.DoctorProbesSkipped));
        var lines = report.Lines.ToList();
        int skipped = lines.FindIndex(line => line.Plain.Contains(ShellText.DoctorProbesSkipped, StringComparison.Ordinal));

        Assert.True(lines[skipped - 1].IsBlank);
    }

    /// <summary>A refused working folder: its path still copies, its reason the warning note under it.</summary>
    [Fact]
    public void Doctor_Build_ARefusedFolder_CopiesItsPath_TheReasonAWarningNote()
    {
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", _base, true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, "too broad", null, [], null, null), copyGlyphs: true);
        var lines = report.Lines.ToList();
        int folder = lines.FindIndex(line => line.Copy == _base);

        Assert.True(lines[folder].Warning);
        Assert.EndsWith("└ too broad", lines[folder + 1].Plain, StringComparison.Ordinal);
        Assert.True(lines[folder + 1].Warning);
        Assert.Null(lines[folder + 1].Copy);
    }

    /// <summary>
    /// The path column follows the width: every tool row's ⧉ and every status row's in one column (2026-12-02, the user's ask: two columns until
    /// then, a cell or two apart), no line wider than the width less
    /// one, no path cut at 200, the long one cut at 100 and 60 with its ⧉ still drawn. Since 2026-12-02 (the user's ask) the ⧉ comes first,
    /// each value two cells after it, every value of a block in one column (a row that copies nothing too), and the fix's ⧉ under its note's └.
    /// </summary>
    [Theory]
    [InlineData(200)]
    [InlineData(100)]
    [InlineData(60)]
    public void Doctor_Build_TheGlyphsLineUp_AtEveryWidth(int width)
    {
        var (report, longPath, _, command) = GlyphDoctor(copyGlyphs: true);
        int blank = StatusEnd(report.Lines);
        var statusRows = report.Lines.Take(blank).Where(line => line.Copy is not null).ToList();
        var pathRows = report.Lines.Skip(blank).Where(line => line.Copy is not null && line.Copy != command).ToList();

        Assert.All(report.Lines, line => Assert.True(NeonSidekick.UI.TextCells.Width(Drawn(line, width)) <= width - 1, Drawn(line, width)));
        Assert.Equal(4, statusRows.Count);
        Assert.Single(statusRows.Concat(pathRows).Select(line => GlyphColumn(Drawn(line, width))).Distinct());   // one column for both blocks
        Assert.All(statusRows.Concat(pathRows), line => Assert.True(GlyphColumn(Drawn(line, width)) > 0));
        string python = Drawn(pathRows.Single(line => line.Copy == Path.GetDirectoryName(longPath)), width);
        Assert.Equal(width >= 200, python.Contains(longPath, StringComparison.Ordinal));

        // Each value starts two cells after its ⧉: the copy is what follows.
        foreach (var row in statusRows.Concat(pathRows))
        {
            string drawn = Drawn(row, width);
            string after = drawn[drawn.IndexOf(NeonSidekick.UI.CodeFoldText.CopyGlyph, StringComparison.Ordinal)..];
            Assert.Equal(NeonSidekick.UI.CodeFoldText.CopyGlyph + " ", after[..2]);
            Assert.NotEqual(' ', after[2]);
        }

        // A row that copies nothing lines up with the paths: npm's "not found", the probe's detail.
        int pathColumn = GlyphColumn(Drawn(pathRows[0], width)) + 2;
        string npm = Drawn(report.Lines.Single(line => line.Copy is null && line.Plain.Contains(ShellText.DoctorNotFound, StringComparison.Ordinal)), width);
        Assert.Equal(pathColumn, NeonSidekick.UI.TextCells.Width(npm[..npm.IndexOf(ShellText.DoctorNotFound, StringComparison.Ordinal)]));
        string probe = Drawn(report.Lines.Single(line => line.Plain.Contains("refused", StringComparison.Ordinal)), width);
        Assert.Equal(pathColumn, NeonSidekick.UI.TextCells.Width(probe[..probe.IndexOf("refused", StringComparison.Ordinal)]));

        // The fix's ⧉ sits under its note's └, the command after it.
        var lines = report.Lines.ToList();
        int fix = lines.FindIndex(line => line.Copy == command);
        string note = Drawn(lines[fix - 1], width);
        Assert.Equal(GlyphColumn(Drawn(lines[fix], width)), NeonSidekick.UI.TextCells.Width(note[..note.IndexOf('└', StringComparison.Ordinal)]));
        Assert.Equal(pathColumn, GlyphColumn(Drawn(lines[fix], width)));
    }

    /// <summary>
    /// Without the pane (headless, the page) no ⧉ anywhere; the plain forms never carry one, and keep their 48-cell cut (the isolation page's
    /// footer and headless read them), while the copy is the full path.
    /// </summary>
    [Fact]
    public void Doctor_Build_WithoutGlyphs_DrawsNone_AndThePlainFormsKeepTheirCut()
    {
        var (bare, longPath, _, _) = GlyphDoctor(copyGlyphs: false);
        var (glyphs, _, _, _) = GlyphDoctor(copyGlyphs: true);

        Assert.All(bare.Lines, line => Assert.DoesNotContain(NeonSidekick.UI.CodeFoldText.CopyGlyph, Drawn(line, 200)));
        Assert.All(glyphs.Lines, line => Assert.DoesNotContain(NeonSidekick.UI.CodeFoldText.CopyGlyph, line.Plain));
        Assert.Equal(bare.Lines.Select(line => line.Plain), glyphs.Lines.Select(line => line.Plain));
        var python = bare.Lines.Single(line => line.Copy == Path.GetDirectoryName(longPath));
        Assert.Contains(ShellText.ShortPath(longPath, ShellDoctor.PathCells), python.Plain, StringComparison.Ordinal);   // the access column after it since 2026-12-03
        Assert.Contains(longPath, Drawn(python, 300), StringComparison.Ordinal);   // drawn whole where it fits
    }

    /// <summary>The isolation page's footer reads the same plain status lines as before the copy glyphs: the container's 48-cell cut kept.</summary>
    [Fact]
    public void StatusLines_PlainForms_AreTheSame_WithOrWithoutGlyphs()
    {
        var bare = ShellDoctor.StatusLines(Status(pending: true), "1 MB", isolationOn: false);
        var glyphs = ShellDoctor.StatusLines(Status(pending: true), "1 MB", isolationOn: false, copyGlyphs: true);

        Assert.Equal(bare.Select(line => line.Plain), glyphs.Select(line => line.Plain));
        Assert.Equal(bare.Select(line => line.Warning), glyphs.Select(line => line.Warning));
        Assert.Contains("1 MB", Drawn(glyphs[0], 120), StringComparison.Ordinal);
        Assert.True(bare[2].IsBlank);   // the blank before Granted (2026-12-02)
        Assert.Contains(ShellText.GrantPending, Drawn(glyphs[3], 120), StringComparison.Ordinal);
    }

    /// <summary>The status block's end in a doctor's report with a container: the blank after it, the second (the first stands before Granted, 2026-12-02).</summary>
    private static int StatusEnd(IReadOnlyList<ShellReportLine> lines)
    {
        var list = lines.ToList();
        return list.FindIndex(list.FindIndex(line => line.IsBlank) + 1, line => line.IsBlank);
    }

    // ── the doctor's columns, tool starts, probe rows and the + note (2026-12-03, plan we-re-going-to-start-reactive-taco) ──

    /// <summary>
    /// <see cref="ShellDoctor.ToolAccess"/> (item #1): <c>write</c> under the working folder, else <c>read</c>; a refused tool <c>no</c> (✗), one
    /// started <c>ran</c> (✓) or <c>failed</c> (✗), one judged and not started <c>ok</c>; a Mac's unjudged, unstarted tool and a missing one no column.
    /// </summary>
    [Fact]
    public void ToolAccess_ReadsEachCase()
    {
        string work = Path.Combine(_base, "work");
        string outside = Path.Combine(ProgramFiles, "git", "git.exe");
        var good = new ShellProgramVerdict(ShellMark.Good, "");

        Assert.Equal((ShellMark.Good, ShellText.GrantRead, ShellText.GrantOk), ShellDoctor.ToolAccess(new("git", outside, good), work));
        Assert.Equal((ShellMark.Good, ShellText.GrantWrite, ShellText.GrantOk), ShellDoctor.ToolAccess(new("python", Path.Combine(work, ".venv", "python.exe"), good), work));
        Assert.Equal((ShellMark.Good, ShellText.GrantRead, ShellText.StateRan), ShellDoctor.ToolAccess(new("git", outside, good, Ran: true), work));
        Assert.Equal((ShellMark.Bad, ShellText.GrantRead, ShellText.StateFailed), ShellDoctor.ToolAccess(new("git", outside, good, Ran: false, RunNote: "boom"), work));
        Assert.Equal((ShellMark.Bad, ShellText.GrantRead, ShellText.StateNo),
            ShellDoctor.ToolAccess(new("node", outside, new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder)), work));
        Assert.Equal((ShellMark.Good, (string?)null, (string?)null), ShellDoctor.ToolAccess(new("git", outside), work));   // a Mac, probes skipped
        Assert.Equal((ShellMark.Good, ShellText.GrantRead, ShellText.StateRan), ShellDoctor.ToolAccess(new("git", outside, Ran: true), work));   // a Mac, started
        Assert.Equal((ShellMark.Skip, (string?)null, (string?)null), ShellDoctor.ToolAccess(new("npm", null), work));
    }

    /// <summary>A program outside every folder: its verdict carries the folder to add (item #2), the admin's and the others' never.</summary>
    [Fact]
    public void Judge_ANeedsFolderVerdict_CarriesTheFolderToAdd_AndTheJudgedPath()
    {
        string exe = Path.Combine(_base, "tools", "x.exe");
        var verdict = Judge(exe, Want());

        Assert.Equal(Path.Combine(_base, "tools"), verdict.AddFolder);
        Assert.Equal(exe, verdict.Judged);
        Assert.Null(Judge(Path.Combine(SystemFolder, "cmd.exe"), Want()).AddFolder);
    }

    /// <summary>A doctor whose tools were started (item #1): one ran, one failed with a note, one refused with the + note, and two probe rows (items #3/#4).</summary>
    private (ShellReport Report, string Python) StartedDoctor(bool copyGlyphs, bool? insideWrote = true, string? insideNotRun = null)
    {
        string python = Path.Combine(_base, "Python313", "python.exe");
        var tools = new List<ShellDoctorTool>
        {
            new("powershell", Path.Combine(SystemFolder, "powershell.exe"), new ShellProgramVerdict(ShellMark.Good, ""), Ran: true),
            new("git", Path.Combine(ProgramFiles, "Git", "cmd", "git.exe"), new ShellProgramVerdict(ShellMark.Good, ""), Ran: false, RunNote: "boom"),
            new("python", python, new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder, AddFolder: Path.GetDirectoryName(python))),
        };
        var probes = new List<ShellProbeLine>
        {
            new(ShellMark.Good, ShellText.WriteLabel, ShellText.ProbeWriteOutside, Path.Combine(_base, "user"), ShellText.GrantWrite, ShellText.StateNo),
            new(ShellMark.Good, ShellText.LoopbackLabel, ShellText.ProbeLoopbackRefused, "127.0.0.1:52814", ShellText.ConnectAccess, ShellText.StateNo),
        };
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            Status(), "238 KB", null, null, tools, probes, null, insideWrote, insideNotRun), copyGlyphs);
        return (report, python);
    }

    /// <summary>
    /// One column down the whole report (item #1, review 2's pass 2): every access word starts in one cell, the grants' and the checklist's alike,
    /// <c>connect</c> widening it; in the drawn rows at 200 and 120, and in the plain text.
    /// </summary>
    [Theory]
    [InlineData(200)]
    [InlineData(120)]
    public void Doctor_Build_TheAccessWords_StandInOneColumn_ConnectWideningIt(int width)
    {
        var (report, _) = StartedDoctor(copyGlyphs: true);
        string[] words = [ShellText.GrantWrite, ShellText.GrantRead, ShellText.ConnectAccess];

        static int? AccessAt(string row, string[] words)
        {
            foreach (string word in words)
            {
                int at = row.LastIndexOf("  " + word + " ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    return NeonSidekick.UI.TextCells.Width(row[..(at + 2)]);
                }
            }

            return null;
        }

        var drawn = report.Lines.Where(line => line.Copy is not null).Select(line => AccessAt(Drawn(line, width), words)).Where(at => at is not null).ToList();
        Assert.True(drawn.Count >= 7, drawn.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));   // two grants, the folder, three tools, two probes
        Assert.Single(drawn.Distinct());
        var plain = report.Lines.Where(line => line.Copy is not null).Select(line => AccessAt(line.Plain, words)).Where(at => at is not null).ToList();
        Assert.Single(plain.Distinct());
        Assert.Contains(report.Lines, line => line.Plain.EndsWith(ShellText.GrantWrite + new string(' ', ShellText.ConnectAccess.Length - ShellText.GrantWrite.Length) + "  " + ShellText.GrantOk, StringComparison.Ordinal));
    }

    /// <summary>
    /// The tool rows (item #1): ran ✓ <c>read ran</c>, failed ✗ <c>read failed</c> with its note under it in the warning color, refused ✗
    /// <c>read no</c>; a state's color follows the mark (item #3: green on ✓, the warning on ✗).
    /// </summary>
    [Fact]
    public void Doctor_Build_TheToolRows_ReadRanFailedAndNo_TheStateColoredByTheMark()
    {
        var (report, python) = StartedDoctor(copyGlyphs: true);
        var lines = report.Lines.ToList();
        int powershell = lines.FindIndex(line => line.Copy == SystemFolder);
        int git = lines.FindIndex(line => line.Copy == Path.Combine(ProgramFiles, "Git", "cmd"));
        int py = lines.FindLastIndex(line => line.Copy == Path.GetDirectoryName(python));   // the tool row, after the status block's grant of the same folder

        Assert.EndsWith(ShellText.GrantRead + "     " + ShellText.StateRan, lines[powershell].Plain, StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ReportMargin + "✓", lines[powershell].Plain, StringComparison.Ordinal);
        Assert.EndsWith(ShellText.StateFailed, lines[git].Plain, StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ReportMargin + "✗", lines[git].Plain, StringComparison.Ordinal);
        Assert.True(lines[git].Warning);
        Assert.EndsWith("└ boom", lines[git + 1].Plain, StringComparison.Ordinal);
        Assert.True(lines[git + 1].Warning);
        Assert.EndsWith(ShellText.StateNo, lines[py].Plain, StringComparison.Ordinal);
        Assert.Contains(NeonSidekick.UI.Theme.StyleMarkup(ShellText.MarkStyle(ShellMark.Good), ShellText.StateRan), lines[powershell].MarkupAt(200), StringComparison.Ordinal);
        Assert.Contains(NeonSidekick.UI.Theme.StyleMarkup(ShellText.MarkStyle(ShellMark.Bad), ShellText.StateFailed), lines[git].MarkupAt(200), StringComparison.Ordinal);
    }

    /// <summary>
    /// The read-folder note (item #2): with the pane it leads with <c>+</c> and carries <c>/shell readfolders "&lt;folder&gt;"</c> as its action;
    /// without (headless, the page) no <c>+</c> and no action, its plain text the same either way; the admin's note never has one.
    /// </summary>
    [Fact]
    public void Doctor_Build_TheReadFolderNote_LeadsWithAPlus_AndCarriesItsLine_OnlyWithThePane()
    {
        var (glyphs, python) = StartedDoctor(copyGlyphs: true);
        var (bare, _) = StartedDoctor(copyGlyphs: false);
        string folder = Path.GetDirectoryName(python)!;
        var note = glyphs.Lines.Single(line => line.Action is not null);

        Assert.Equal(ShellText.ReadFoldersLine(folder), note.Action);
        Assert.Contains("└ " + ShellText.AddGlyph + ShellText.DoctorNeedsFolder, Drawn(note, 200), StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorNeedsFolder, note.Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(bare.Lines, line => line.Action is not null);
        Assert.Equal(bare.Lines.Select(line => line.Plain), glyphs.Lines.Select(line => line.Plain));
        Assert.DoesNotContain(GlyphDoctor(copyGlyphs: true).Report.Lines, line => line.Action is not null);   // node's admin note: no +
    }

    /// <summary>The click's line: the folder bare, or quoted when it holds a space (item #2).</summary>
    [Fact]
    public void ReadFoldersLine_QuotesAFolderWithASpace()
    {
        Assert.Equal(@"/shell readfolders C:\Python313", ShellText.ReadFoldersLine(@"C:\Python313"));
        Assert.Equal(@"/shell readfolders ""C:\Program Files\X""", ShellText.ReadFoldersLine(@"C:\Program Files\X"));
    }

    /// <summary>
    /// The inside write folds into the folder row (items #6/#7): ✓ <c>write ok</c> with no note when it landed; ✗ <c>write no</c> with
    /// <c>writing inside failed</c> when it didn't; ✓ with a dim note when that one launch couldn't run; and no inside <c>write</c> row ever.
    /// </summary>
    [Fact]
    public void Doctor_Build_TheInsideWrite_FoldsIntoTheFolderRow()
    {
        string work = Path.Combine(_base, "work");
        int FolderRow(ShellReport report) => report.Lines.ToList().FindLastIndex(line => line.Copy == work);

        var (landed, _) = StartedDoctor(copyGlyphs: false);
        int row = FolderRow(landed);
        Assert.EndsWith(ShellText.GrantOk, landed.Lines[row].Plain, StringComparison.Ordinal);
        Assert.True(landed.Lines[row + 1].IsBlank);

        var (failed, _) = StartedDoctor(copyGlyphs: false, insideWrote: false);
        row = FolderRow(failed);
        Assert.EndsWith(ShellText.StateNo, failed.Lines[row].Plain, StringComparison.Ordinal);
        Assert.True(failed.Lines[row].Warning);
        Assert.EndsWith("└ " + ShellText.ProbeWriteInsideFailed, failed.Lines[row + 1].Plain, StringComparison.Ordinal);

        var (notRun, _) = StartedDoctor(copyGlyphs: false, insideWrote: null, insideNotRun: "Access is denied");
        row = FolderRow(notRun);
        Assert.EndsWith(ShellText.GrantOk, notRun.Lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.ProbeNotRun("Access is denied"), notRun.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.False(notRun.Lines[row + 1].Warning);

        Assert.Single(landed.Lines, line => line.Plain.Contains(ShellText.WriteLabel + " ", StringComparison.Ordinal) && line.Copy is not null && line.Copy != work);   // the outside one alone
    }

    /// <summary>
    /// A probe with a target is a path row (items #3/#4): the target with its ⧉, the access and state, the sentence a note under it; a skipped one
    /// dim with no ⧉ and no column, its reason the note.
    /// </summary>
    [Fact]
    public void Doctor_Build_AProbeWithATarget_IsAPathRow_ASkippedOneDimWithNoColumn()
    {
        var probes = new List<ShellProbeLine>
        {
            new(ShellMark.Good, ShellText.LoopbackLabel, ShellText.ProbeLoopbackRefused, "127.0.0.1:52814", ShellText.ConnectAccess, ShellText.StateNo),
            new(ShellMark.Skip, ShellText.LanLabel, ShellText.ProbeNetRouterSilent, ShellText.RouterAddress("192.168.1.1")),
        };
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, [], probes, null), copyGlyphs: true);
        var lines = report.Lines.ToList();
        int loopback = lines.FindIndex(line => line.Copy == "127.0.0.1:52814");
        int lan = lines.FindIndex(line => line.Plain.Contains("192.168.1.1 (router)", StringComparison.Ordinal));

        Assert.EndsWith(ShellText.ConnectAccess + "  " + ShellText.StateNo, lines[loopback].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.ProbeLoopbackRefused, lines[loopback + 1].Plain, StringComparison.Ordinal);
        Assert.Null(lines[lan].Copy);
        Assert.DoesNotContain(ShellText.ConnectAccess, lines[lan].Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(NeonSidekick.UI.CodeFoldText.CopyGlyph, Drawn(lines[lan], 200));
        Assert.EndsWith("└ " + ShellText.ProbeNetRouterSilent, lines[lan + 1].Plain, StringComparison.Ordinal);
    }

    // ── the environment ──

    [Fact]
    public void Env_WithheldNames_NeverTheirValues_AndEveryOverride()
    {
        var report = ShellEnvironmentView.Build("powershell", ["NEONSIDEKICK_LLM_API_KEY"], isolated: false, null, _base, new Dictionary<string, string>());
        string text = Plain(report);

        Assert.Contains("NEONSIDEKICK_LLM_API_KEY", text);
        Assert.Contains(ShellText.ValueNeverShown, text);
        foreach (var pair in ChildEnvironment.Overrides)
        {
            Assert.Contains(pair.Key, text);
        }

        Assert.DoesNotContain(ShellText.IsolatedLabel, text);
        Assert.DoesNotContain("isolated", report.HeadingPlain);
    }

    [Fact]
    public void Env_NothingWithheld_SaysNoneSet()
    {
        var report = ShellEnvironmentView.Build("zsh", [], isolated: false, null, _base, new Dictionary<string, string>());

        Assert.Contains(ShellText.NoneSet, Plain(report));
    }

    /// <summary>Isolated with a container: TEMP and the tool folders under its short form, the folder spelled once; a value of yours inside the working folder kept.</summary>
    [Fact]
    public void Env_Isolated_ShowsTheContainersVariables_AndKeepsYours()
    {
        string container = Path.Combine(_base, "AC");
        string work = Path.Combine(_base, "work");
        string own = Path.Combine(work, "pkgs");
        var report = ShellEnvironmentView.Build("powershell", [], isolated: true, container, work, new Dictionary<string, string> { ["NUGET_PACKAGES"] = own });
        string text = Plain(report);

        Assert.Contains("TEMP", text);
        Assert.Contains("…" + Path.DirectorySeparatorChar + "AC" + Path.DirectorySeparatorChar + "Temp", text);
        Assert.Contains(container, text);   // the note spelling it once
        Assert.Contains(ShellText.KeptNote, text);
        Assert.Contains(own, text);
        Assert.Contains("isolated", report.HeadingPlain);
    }

    /// <summary>Isolated on Windows (later on 2026-12-03): NODE_OPTIONS among the container's variables, your own value first and Node's flags after it.</summary>
    [Fact]
    public void Env_Isolated_ShowsNodeOptions_YoursThenTheFlags()
    {
        var report = ShellEnvironmentView.Build("powershell", [], isolated: true, Path.Combine(_base, "AC"), Path.Combine(_base, "work"),
            new Dictionary<string, string> { [IsolatedNodeOptions.Variable] = "--max-old-space-size=4096" });

        Assert.Contains(report.Lines, line => line.Plain.Contains(IsolatedNodeOptions.Variable, StringComparison.Ordinal)
            && line.Plain.EndsWith("--max-old-space-size=4096 --preserve-symlinks --preserve-symlinks-main", StringComparison.Ordinal));
    }

    /// <summary>A Mac's sandbox reads the drive's root: no NODE_OPTIONS there.</summary>
    [Fact]
    public void Env_IsolatedOnAMac_HasNoNodeOptions() =>
        Assert.DoesNotContain(IsolatedNodeOptions.Variable, Plain(ShellEnvironmentView.Build("zsh", [], isolated: true, null, Path.Combine(_base, "work"),
            new Dictionary<string, string>(), seatbeltTemp: Path.Combine(_base, "tmp"))));

    /// <summary>
    /// <see cref="IsolatedNodeOptions.For"/> (later on 2026-12-03, the user's hand run: no container may read <c>C:\</c>, where Node's loader starts a
    /// script's real path): the two flags after your value, never twice.
    /// </summary>
    [Fact]
    public void NodeOptions_AppendsTheFlags_AfterYours_NeverTwice()
    {
        Assert.Equal("--preserve-symlinks --preserve-symlinks-main", IsolatedNodeOptions.For(null));
        Assert.Equal("--preserve-symlinks --preserve-symlinks-main", IsolatedNodeOptions.For("  "));
        Assert.Equal("--inspect --preserve-symlinks --preserve-symlinks-main", IsolatedNodeOptions.For("--inspect"));
        Assert.Equal("--preserve-symlinks-main --preserve-symlinks", IsolatedNodeOptions.For("--preserve-symlinks-main"));
        Assert.Equal("--preserve-symlinks --preserve-symlinks-main", IsolatedNodeOptions.For("--preserve-symlinks --preserve-symlinks-main"));
    }

    /// <summary>The containment's snapshot of your values takes your NODE_OPTIONS too, so an isolated launch puts Node's flags after it.</summary>
    [Fact]
    public void ToolVariables_SnapshotYourNodeOptions()
    {
        var host = WindowsHost with { Variable = name => name == IsolatedNodeOptions.Variable ? "--inspect" : name == "NUGET_PACKAGES" ? "x" : null };

        var set = ShellContainment.ToolVariablesOf(host);

        Assert.Equal("--inspect", set[IsolatedNodeOptions.Variable]);
        Assert.Equal("x", set["NUGET_PACKAGES"]);
        Assert.Equal(2, set.Count);
    }

    /// <summary>
    /// A failed tool's note (later on 2026-12-03, the user's hand run: npm's read <c>node:fs:2745</c>): the line naming the error, else the first;
    /// null for nothing.
    /// </summary>
    [Fact]
    public void ErrorLine_PicksTheLineNamingTheError()
    {
        string[] node = ["node:fs:2745", "    const out = binding.lstat(base, false, undefined, true /* throwIfNoEntry */);", "                      ^", "",
            "Error: EPERM: operation not permitted, lstat 'C:\\'", "    at Object.realpathSync (node:fs:2745:25)", "Node.js v24.18.1"];
        Assert.Equal("Error: EPERM: operation not permitted, lstat 'C:\\'", ShellDoctor.ErrorLine(node));
        Assert.Equal("TypeError: x is not a function", ShellDoctor.ErrorLine(["at foo", "TypeError: x is not a function"]));
        Assert.Equal("fatal: not a git repository", ShellDoctor.ErrorLine(["", "fatal: not a git repository"]));
        Assert.Equal("error: unknown option", ShellDoctor.ErrorLine(["usage: x", "error: unknown option"]));
        Assert.Equal("boom", ShellDoctor.ErrorLine(["  boom  ", "second"]));
        Assert.Null(ShellDoctor.ErrorLine(["", "  "]));
    }

    [Fact]
    public void Env_IsolatedBeforeAContainer_SaysWhenItIsSet()
    {
        var report = ShellEnvironmentView.Build("powershell", [], isolated: true, null, _base, new Dictionary<string, string>());

        Assert.Contains(ShellText.SetAtFirstIsolated, Plain(report));
    }

    // ── the isolation page's footer ──

    [Fact]
    public async Task IsolationView_MeasuresInTheBackground_AndNamesTheNetwork()
    {
        var view = new ShellIsolationView(Status(), isolationOn: true, IsolationNetwork.Internet, _ => 2048);

        await view.Measured;

        Assert.True(view.CanPurge);
        Assert.Equal(FileText.Size(2048), view.Size);
        var lines = view.Lines();
        Assert.Contains(lines, line => line.Contains(FileText.Size(2048), StringComparison.Ordinal));
        Assert.StartsWith(ShellText.NetworkLabel, lines[^1], StringComparison.Ordinal);
        Assert.EndsWith(IsolationNetworks.Name(IsolationNetwork.Internet), lines[^1], StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ContainerLabel, lines[0], StringComparison.Ordinal);   // the report's margin dropped on the page
    }

    [Fact]
    public void IsolationView_NoContainer_CantPurge()
    {
        var view = new ShellIsolationView(ShellIsolationStatus.None, isolationOn: true, IsolationNetwork.None, _ => throw new InvalidOperationException("never walked"));

        Assert.False(view.CanPurge);
        Assert.Null(view.Size);
        Assert.Contains(view.Lines(), line => line.Contains(ShellText.NoContainerYet, StringComparison.Ordinal));
    }

    // ── headless ──

    /// <summary>A Windows host by default (2026-12-03, the review's #81: the forms depend on the system's backends), on either leg.</summary>
    private ShellReportInputs Inputs(ShellHost? host = null)
    {
        var settings = new AppSettingsData();
        var files = new WorkingDirectory(() => _base, TimeProvider.System);
        var gate = new CommandGate(() => settings, new CommandAllowList(() => [], _ => { }), null);
        return new ShellReportInputs(settings, host ?? WindowsHost, files, new Interpreters(_ => null), new ShellRunner(TimeProvider.System), null, _base, gate);
    }

    private static ShellHost WindowsHost => ShellHost.Here with { Backends = ShellBackends.For(windows: true), Windows = true };

    private static ShellHost MacHost => ShellHost.Here with { Backends = ShellBackends.For(windows: false), Windows = false };

    private static ShellHost NoBackendHost => ShellHost.Here with { Backends = ShellBackends.None };

    /// <summary>The forms that open or ask need the screen; the setting forms name the variable to start with; a wrong word is its usage.</summary>
    [Theory]
    [InlineData("", ShellText.HeadlessPaneError)]
    [InlineData("policy", ShellText.HeadlessPaneError)]
    [InlineData("police", ShellText.HeadlessPaneError)]
    [InlineData("isolation", ShellText.HeadlessPaneError)]
    [InlineData("readfolders", ShellText.HeadlessPaneError)]
    [InlineData(@"readfolders C:\X", ShellText.HeadlessReadFolderError)]   // never adds headless (2026-12-03, item #2)
    [InlineData("isolation purge", ShellText.HeadlessPurgeError)]
    [InlineData("nope", ShellText.Usage)]
    public async Task Headless_TheScreensForms_AreErrors(string args, string error)
    {
        var lines = await SidekickApp.HeadlessShellLinesAsync(args, Inputs(), CancellationToken.None);

        Assert.Equal(["[error] " + error], lines);
    }

    [Theory]
    [InlineData("isolation on", EnvironmentOverrides.ShellIsolationVariable)]
    [InlineData("policy yolo", EnvironmentOverrides.CommandPolicyVariable)]
    [InlineData("police off", EnvironmentOverrides.ShellPoliceVariable)]
    public async Task Headless_TheSettingForms_NameTheirVariable(string args, string variable)
    {
        var lines = await SidekickApp.HeadlessShellLinesAsync(args, Inputs(), CancellationToken.None);

        Assert.Equal(["[error] " + ShellText.HeadlessSetError(variable)], lines);
    }

    /// <summary><c>/shell env</c> prints its heading and lines as notices, the blank ones left out.</summary>
    [Fact]
    public async Task Headless_Env_PrintsNotices()
    {
        var lines = await SidekickApp.HeadlessShellLinesAsync("env", Inputs(), CancellationToken.None);

        Assert.Equal("[notice] " + ShellText.ReportGlyph + " Shell env", lines[0][..("[notice] " + ShellText.ReportGlyph + " Shell env").Length]);
        Assert.All(lines, line => Assert.True(line.StartsWith("[notice] ", StringComparison.Ordinal) || line.StartsWith("[warning] ", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.Trim() is "[notice]" or "[warning]");
        Assert.Contains(lines, line => line.Contains("NoDefaultCurrentDirectoryInExePath", StringComparison.Ordinal));
    }

    /// <summary><c>/shell check</c> with a shell it doesn't know is one error line, never a report.</summary>
    [Fact]
    public async Task Headless_Check_WithAWrongShell_IsAnError()
    {
        var lines = await SidekickApp.HeadlessShellLinesAsync("check --shell nosuch ls", Inputs(), CancellationToken.None);

        Assert.Single(lines);
        Assert.StartsWith("[error] ", lines[0], StringComparison.Ordinal);
    }

    /// <summary>Where there's no container (2026-12-03, the review's #13/#81): the purge and isolation forms are notices saying so, not errors.</summary>
    [Fact]
    public async Task Headless_NoContainerHere_IsANotice()
    {
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation on", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.PurgeNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation purge", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.PurgeMacNotice], await SidekickApp.HeadlessShellLinesAsync("isolation purge", Inputs(MacHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync(@"readfolders C:\X", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.ReadFoldersMacNotice], await SidekickApp.HeadlessShellLinesAsync("readfolders", Inputs(MacHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.ReadFoldersMacNotice], await SidekickApp.HeadlessShellLinesAsync("readfolders /x", Inputs(MacHost), CancellationToken.None));
    }

    /// <summary>Headless detective names the watch's variable (2026-12-03, the review's #14), and says it isn't there where the watch can't run.</summary>
    [Fact]
    public async Task Headless_Detective_NamesTheWatchsVariable()
    {
        Assert.Equal(["[error] " + ShellText.HeadlessDetectiveError(EnvironmentOverrides.ShellWatchVariable)],
            await SidekickApp.HeadlessShellLinesAsync("police detective", Inputs(), CancellationToken.None));
        Assert.Equal(["[error] " + ShellText.PoliceDetectiveNotHere], await SidekickApp.HeadlessShellLinesAsync("police detective", Inputs(MacHost), CancellationToken.None));
    }

    /// <summary>A Mac's isolated environment (2026-12-03, the review's #101/#34): the private temp's TMPDIR and TMP and the tool folders under it, no git rows.</summary>
    [Fact]
    public void Env_IsolatedOnAMac_ShowsThePrivateTemp()
    {
        string tmp = Path.Combine(_base, "NeonSidekick-isolated", "p");
        string work = Path.Combine(_base, "work");
        var report = ShellEnvironmentView.Build("zsh", [], isolated: true, null, work, new Dictionary<string, string>(), seatbeltTemp: tmp);
        string text = Plain(report);

        Assert.Contains("TMPDIR", text);
        Assert.Contains(tmp, text);
        Assert.Contains(IsolatedToolFolders.For(tmp, work, new Dictionary<string, string>())["NUGET_PACKAGES"], text);
        Assert.DoesNotContain(IsolatedGitConfig.GlobalVariable, text);
        Assert.DoesNotContain(ShellText.SetAtFirstIsolated, text);
    }

    /// <summary>
    /// An isolated launch goes without every secret-named variable and the agents' sockets (2026-12-03, the review's #105/#97); a plain one keeps
    /// them, and the launch's own variables go on top either way.
    /// </summary>
    [Fact]
    public void ChildEnvironment_Isolated_WithholdsSecretNames_AndTheAgents()
    {
        ProcessStartInfo Start()
        {
            var start = new ProcessStartInfo();
            start.Environment["GITHUB_TOKEN"] = "ghp_x";
            start.Environment["AWS_SECRET_ACCESS_KEY"] = "y";
            start.Environment["SSH_AUTH_SOCK"] = "/tmp/agent";
            start.Environment["PATH"] = "/bin";
            return start;
        }

        var launch = new ProcessLaunch("/bin/sh", ["-c", "true"], null, _base, "true", ShellKinds.Category, new Dictionary<string, string> { ["PYTHONPATH"] = "/app" });
        var isolated = Start();
        ChildEnvironment.Apply(isolated, launch, isolated: true);
        Assert.False(isolated.Environment.ContainsKey("GITHUB_TOKEN"));
        Assert.False(isolated.Environment.ContainsKey("AWS_SECRET_ACCESS_KEY"));
        Assert.False(isolated.Environment.ContainsKey("SSH_AUTH_SOCK"));
        Assert.Equal("/bin", isolated.Environment["PATH"]);
        Assert.StartsWith("/app", isolated.Environment["PYTHONPATH"], StringComparison.Ordinal);

        var plain = Start();
        ChildEnvironment.Apply(plain, launch);
        Assert.Equal("ghp_x", plain.Environment["GITHUB_TOKEN"]);
        Assert.Equal("/tmp/agent", plain.Environment["SSH_AUTH_SOCK"]);
    }
}
