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
    public void StatusLines_AContainer_ShowsItsGrantsAndHolders()
    {
        var lines = ShellDoctor.StatusLines(Status(), "238 KB", isolationOn: true);
        string text = string.Join("\n", lines.Select(line => line.Plain));

        Assert.Contains(ShellContainer.NamePrefix + "abc", text);
        Assert.Contains("238 KB", text);
        Assert.Contains(ShellText.GrantWrite, text);
        Assert.Contains(ShellText.GrantRead, text);
        Assert.Contains(ShellText.ThisCopy(42), text);
        Assert.Contains(ShellText.AnotherCopy(7), text);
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

        Assert.Contains(ShellText.DoctorFolderOk, text);
        Assert.Contains("icacls y", text);
        Assert.Contains(ShellText.DoctorNotFound, text);
        Assert.Contains(ShellText.LoopbackLabel, text);
        Assert.Contains(report.Lines, line => line.IsBlank);   // the status block's end
        Assert.Contains(ShellText.DoctorRight(true, IsolationNetwork.None), report.HeadingPlain);
    }

    [Fact]
    public void Doctor_Build_SkippedProbes_AndARefusedFolder()
    {
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", _base, true, false, IsolationNetwork.None,
            ShellIsolationStatus.None, null, "too broad", null, [], null, ShellText.DoctorProbesSkipped));
        string text = Plain(report);

        Assert.Contains("too broad", text);
        Assert.DoesNotContain(ShellText.DoctorFolderOk, text);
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

    /// <summary>Each path row copies its full value, a fix's command line its whole command; notes, blanks, probes, holders and a tool not found nothing.</summary>
    [Fact]
    public void Doctor_Build_EachPathRow_CopiesItsFullValue_TheFixsLine_ItsCommand()
    {
        var (report, longPath, node, command) = GlyphDoctor(copyGlyphs: true);
        var status = Status();
        var copies = report.Lines.Where(line => line.Copy is not null).Select(line => line.Copy).ToList();

        Assert.Equal([status.ContainerName, status.ContainerFolder, status.Grants[0].Folder, status.Grants[1].Folder,
            Path.Combine(_base, "work"), Path.Combine(SystemFolder, "powershell.exe"), longPath, node, command], copies);
        Assert.All(report.Lines.Where(line => line.Copy is null && !line.IsBlank),
            line => Assert.DoesNotContain(NeonSidekick.UI.CodeFoldText.CopyGlyph, Drawn(line, 200)));   // no copy: no ⧉
        Assert.Contains(report.Lines, line => line.Copy is null && line.Plain.Contains(ShellText.DoctorNotFound, StringComparison.Ordinal));
        Assert.Contains(report.Lines, line => line.Copy is null && line.Plain.Contains(ShellText.ThisCopy(42), StringComparison.Ordinal));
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
        int python = lines.FindIndex(line => line.Copy == longPath);
        int nodeRow = lines.FindIndex(line => line.Copy == node);
        int pathColumn = ShellText.ReportMargin.Length + 2 + "powershell".Length + 2;
        string indent = new(' ', pathColumn);

        Assert.Equal(indent + "└ " + ShellText.DoctorViaReadFolder, lines[python + 1].Plain);
        Assert.False(lines[python].Warning);
        Assert.False(lines[python + 1].Warning);
        Assert.Equal(indent + "└ " + ShellText.DoctorNeedsAdmin, lines[nodeRow + 1].Plain);
        Assert.Equal(indent + "  " + command, lines[nodeRow + 2].Plain);
        Assert.True(lines[nodeRow].Warning && lines[nodeRow + 1].Warning && lines[nodeRow + 2].Warning);
        int powershell = lines.FindIndex(line => line.Copy == Path.Combine(SystemFolder, "powershell.exe"));
        Assert.Equal(python, powershell + 1);   // no note: the next tool's row follows
        int folder = lines.FindLastIndex(line => line.Copy == Path.Combine(_base, "work"));   // the folder row, after the status block's grant
        Assert.Equal(indent + "└ " + ShellText.DoctorFolderOk, lines[folder + 1].Plain);
        Assert.Equal(indent, Spectre.Console.Markup.Remove(lines[folder + 1].MarkupAt(200))[..pathColumn]);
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
    /// The path column follows the width: every tool row's ⧉ in one column and every status row's in another, no line wider than the width less
    /// one, no path cut at 200, the long one cut at 100 and 60 with its ⧉ still drawn; the fix's line ends with ⧉.
    /// </summary>
    [Theory]
    [InlineData(200)]
    [InlineData(100)]
    [InlineData(60)]
    public void Doctor_Build_TheGlyphsLineUp_AtEveryWidth(int width)
    {
        var (report, longPath, _, command) = GlyphDoctor(copyGlyphs: true);
        int blank = report.Lines.ToList().FindIndex(line => line.IsBlank);   // the status block's end
        var statusRows = report.Lines.Take(blank).Where(line => line.Copy is not null).ToList();
        var pathRows = report.Lines.Skip(blank).Where(line => line.Copy is not null && line.Copy != command).ToList();

        Assert.All(report.Lines, line => Assert.True(NeonSidekick.UI.TextCells.Width(Drawn(line, width)) <= width - 1, Drawn(line, width)));
        Assert.Equal(4, statusRows.Count);
        Assert.Single(statusRows.Select(line => GlyphColumn(Drawn(line, width))).Distinct());
        Assert.Single(pathRows.Select(line => GlyphColumn(Drawn(line, width))).Distinct());
        Assert.All(statusRows.Concat(pathRows), line => Assert.True(GlyphColumn(Drawn(line, width)) > 0));
        string python = Drawn(pathRows.Single(line => line.Copy == longPath), width);
        Assert.Equal(width >= 200, python.Contains(longPath, StringComparison.Ordinal));
        Assert.EndsWith(NeonSidekick.UI.CodeFoldText.CopyTail, Drawn(report.Lines.Single(line => line.Copy == command), width).TrimEnd(), StringComparison.Ordinal);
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
        var python = bare.Lines.Single(line => line.Copy == longPath);
        Assert.EndsWith(ShellText.ShortPath(longPath, ShellDoctor.PathCells), python.Plain, StringComparison.Ordinal);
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
        Assert.Contains(ShellText.GrantPending, Drawn(glyphs[2], 120), StringComparison.Ordinal);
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

    private ShellReportInputs Inputs()
    {
        var settings = new AppSettingsData();
        var files = new WorkingDirectory(() => _base, TimeProvider.System);
        var gate = new CommandGate(() => settings, new CommandAllowList(() => [], _ => { }), null);
        return new ShellReportInputs(settings, ShellHost.Here, files, new Interpreters(_ => null), new ShellRunner(TimeProvider.System), null, _base, gate);
    }

    /// <summary>The forms that open or ask need the screen; the setting forms name the variable to start with; a wrong word is its usage.</summary>
    [Theory]
    [InlineData("", ShellText.HeadlessPaneError)]
    [InlineData("policy", ShellText.HeadlessPaneError)]
    [InlineData("police", ShellText.HeadlessPaneError)]
    [InlineData("isolation", ShellText.HeadlessPaneError)]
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
}
