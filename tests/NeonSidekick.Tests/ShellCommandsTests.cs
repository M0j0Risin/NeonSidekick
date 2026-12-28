using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using System.Diagnostics;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/shell</c>'s pure parts (2026-12-01, the user's ask and picks): the parser (<see cref="ShellCommand"/>), the check's order and outcome
/// (<see cref="ShellCheck"/>), the doctor's verdicts and status block (<see cref="ShellDoctor"/>), the environment's groups
/// (<see cref="ShellEnvironmentView"/>), the <i>Shell › Isolation</i> page's footer (<see cref="ShellIsolationView"/>) and headless's lines
/// (<see cref="SidekickApp.HeadlessShellLinesAsync"/>). Paths are built under a temp base, so the Mac leg reads them as it does Windows'.
/// </summary>
public sealed class ShellCommandsTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-shellcmd-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => WorkingDirectory.DeleteDirectoryQuietly(_base);

    private static string Plain(ShellReport report) => string.Join("\n", report.Lines.Select(line => line.Plain));

    // ── the parser ──

    /// <summary>
    /// The police's part of the doctor's first row (2026-12-04, the user's pick): the mode's glyph (its word until 2026-12-24), then each jurisdiction in force's glyph in the
    /// checklist's order, one off left out; 🥷 alone with nothing checked; detective only where the watch runs.
    /// </summary>
    [Fact]
    public void DoctorPolice_IsTheModesGlyph_ThenTheGlyphsInForce()
    {
        PoliceJurisdiction[] all = Enum.GetValues<PoliceJurisdiction>();
        Assert.Equal("👮 · 🚧 🤐 📜 🛢️ 🏛️", ShellText.DoctorPolice(true, false, true, all));   // the checklist's order: strings second (2026-12-09)
        Assert.Equal("👮 · 🚧 🤐 📜 🏛️", ShellText.DoctorPolice(true, false, true, [.. all.Where(j => j != PoliceJurisdiction.Databases)]));
        Assert.Equal("🕵️ · 🚧 🤐 📜 🛢️ 🏛️", ShellText.DoctorPolice(true, true, true, all));
        Assert.Equal("👮 · 🚧 🤐 📜 🛢️ 🏛️", ShellText.DoctorPolice(true, true, false, all));   // a Mac: no watch
        Assert.Equal("🥷", ShellText.DoctorPolice(false, false, true, []));
    }

    /// <summary>
    /// The 2026-12-04 forms: <c>doctor --try</c> is the doctor with <see cref="ShellCommandArgs.Try"/>, which doesn't only read (it runs /cmd),
    /// and <c>police &lt;name&gt; on|off</c> names its jurisdiction and maps to the jurisdiction's row, asking nothing.
    /// </summary>
    [Fact]
    public void Parse_TheTry_AndTheJurisdiction()
    {
        var tried = ShellCommand.Parse("doctor --TRY");
        Assert.True(tried.Try);
        Assert.False(tried.Reads);
        Assert.True(ShellCommand.Parse("doctor").Reads);

        var set = ShellCommand.Parse("police Databases off");
        Assert.Equal((ShellVerb.PoliceJurisdictionSet, "off", (PoliceJurisdiction?)PoliceJurisdiction.Databases), (set.Verb, set.Value, set.Jurisdiction));
        Assert.Equal(NeonSidekick.App.SettingsField.ShellPoliceJurisdiction, set.Field);
        Assert.False(set.Asks);
        Assert.Equal(PoliceJurisdiction.Admin, ShellCommand.Parse("police admin on").Jurisdiction);
        Assert.Equal(PoliceJurisdiction.Strings, ShellCommand.Parse("police strings on").Jurisdiction);
        Assert.Equal(["strings", "project", "databases", "admin"], ShellText.JurisdictionWords);   // contract words, in the checklist's order since 2026-12-09
        Assert.Equal("Outside and trusted paths can't be turned off: the police always checks them. To stop it, set Shell › Police to off.", ShellText.PoliceAlwaysOn);
        Assert.True(NeonSidekick.UI.TextCells.Width("✗ " + ShellText.PoliceAlwaysOn) <= NeonSidekick.UI.InfoPane.HintCells);
    }

    [Theory]
    [InlineData("", ShellVerb.Tab, "")]
    [InlineData("  ", ShellVerb.Tab, "")]
    [InlineData("doctor", ShellVerb.Doctor, "")]
    [InlineData("DOCTOR", ShellVerb.Doctor, "")]
    [InlineData("doctor --try", ShellVerb.Doctor, "")]   // 2026-12-04: the try hint's click (its Try below)
    [InlineData("police databases OFF", ShellVerb.PoliceJurisdictionSet, "off")]   // 2026-12-04: the jurisdiction (its name below)
    [InlineData("police strings on", ShellVerb.PoliceJurisdictionSet, "on")]
    [InlineData("env", ShellVerb.Env, "")]
    [InlineData("check git status", ShellVerb.Check, "git status")]
    [InlineData("check --shell cmd dir", ShellVerb.Check, "--shell cmd dir")]
    [InlineData("isolation", ShellVerb.IsolationLand, "")]
    [InlineData("isolation ON", ShellVerb.IsolationSet, "on")]
    [InlineData("isolation off", ShellVerb.IsolationSet, "off")]
    [InlineData("isolation purge", ShellVerb.Purge, "")]
    [InlineData("isolation network", ShellVerb.IsolationNetworkLand, "")]   // 2026-12-09 (Item #1)
    [InlineData("isolation network LAN", ShellVerb.IsolationNetworkSet, "lan")]
    [InlineData("Isolation Network both", ShellVerb.IsolationNetworkSet, "both")]
    [InlineData("isolation network  internet ", ShellVerb.IsolationNetworkSet, "internet")]
    [InlineData("policy", ShellVerb.PolicyLand, "")]
    [InlineData("policy yolo", ShellVerb.PolicySet, "yolo")]
    [InlineData("policy Ask", ShellVerb.PolicySet, "ask")]
    [InlineData("police", ShellVerb.PoliceLand, "")]
    [InlineData("police off", ShellVerb.PoliceSet, "off")]
    [InlineData("isolation hosts", ShellVerb.IsolationHostsLand, "")]   // 2026-12-24, with the network of its name
    [InlineData("isolation network hosts", ShellVerb.IsolationNetworkSet, "hosts")]   // read on every system; NeedsHosts tells a Mac's
    [InlineData("isolation folders", ShellVerb.ReadFoldersLand, "")]   // under isolation since 2026-12-20 (the user's ask)
    [InlineData(@"isolation folders C:\X", ShellVerb.ReadFolderAdd, @"C:\X")]   // the folder's case kept (2026-12-03, item #2)
    [InlineData(@"ISOLATION FOLDERS c:\x", ShellVerb.ReadFolderAdd, @"c:\x")]
    [InlineData(@"isolation Folders   C:\Mixed\Case ", ShellVerb.ReadFolderAdd, @"C:\Mixed\Case")]
    [InlineData(@"isolation folders ""C:\Program Files\X""", ShellVerb.ReadFolderAdd, @"""C:\Program Files\X""")]   // unquoted by the add step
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
    [InlineData("readfolders", ShellText.Usage)]   // its old place, unknown since 2026-12-20 as earlier renames went
    [InlineData(@"readfolders C:\X", ShellText.Usage)]
    [InlineData("isolation folder", ShellText.IsolationUsage)]
    [InlineData("isolation readfolders", ShellText.IsolationUsage)]   // its name until 2026-12-24, unknown as earlier renames went
    [InlineData("isolation network wifi", ShellText.IsolationNetworkUsage)]   // 2026-12-09 (Item #1)
    [InlineData("isolation networks", ShellText.IsolationUsage)]
    [InlineData("isolation hosts 192.168.1.1", ShellText.IsolationUsage)]
    [InlineData("policy loose", ShellText.PolicyUsage)]
    [InlineData("police sometimes", ShellText.PoliceUsage)]
    [InlineData("police databases", ShellText.PoliceUsage)]   // the jurisdiction needs on or off (2026-12-04)
    [InlineData("police databases maybe", ShellText.PoliceUsage)]
    [InlineData("police paths off", ShellText.PoliceAlwaysOn)]   // always checked while the police is on
    [InlineData("police trusted off", ShellText.PoliceAlwaysOn)]
    [InlineData("police outside off", ShellText.PoliceAlwaysOn)]
    [InlineData("doctor --other", ShellText.Usage)]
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
        Assert.True(ShellCommand.Parse(@"isolation folders C:\X").Asks);   // its yes/no (2026-12-03, item #2)
        Assert.False(ShellCommand.Parse("isolation folders").Asks);
        Assert.False(ShellCommand.Parse(@"isolation folders C:\X").Reads);
        Assert.Equal(SettingsField.ShellIsolationReadFolders, ShellCommand.Parse("isolation folders").Field);
        Assert.Equal(SettingsField.ShellIsolationReadFolders, ShellCommand.Parse(@"isolation folders C:\X").Field);

        Assert.Equal(SettingsField.ShellIsolationHosts, ShellCommand.Parse("isolation hosts").Field);
        Assert.True(ShellCommand.Parse("isolation hosts").NeedsHosts);
        Assert.True(ShellCommand.Parse("isolation network hosts").NeedsHosts);
        Assert.False(ShellCommand.Parse("isolation network lan").NeedsHosts);
        Assert.False(ShellCommand.Parse("isolation network").NeedsHosts);

        Assert.True(ShellCommand.Parse("doctor").Reads);
        Assert.True(ShellCommand.Parse("check x").Reads);
        Assert.True(ShellCommand.Parse("env").Reads);
        Assert.False(ShellCommand.Parse("").Reads);

        Assert.Equal(SettingsField.ShellCommandPolicy, ShellCommand.Parse("").Field);
        Assert.Equal(SettingsField.ShellCommandPolicy, ShellCommand.Parse("policy off").Field);
        Assert.Equal(SettingsField.ShellPolice, ShellCommand.Parse("police").Field);
        Assert.Equal(SettingsField.ShellIsolation, ShellCommand.Parse("isolation purge").Field);
        Assert.Null(ShellCommand.Parse("doctor").Field);

        // isolation network (2026-12-09, Item #1): both forms are its row's, neither asks nor only reads.
        Assert.Equal(SettingsField.ShellIsolationNetwork, ShellCommand.Parse("isolation network").Field);
        Assert.Equal(SettingsField.ShellIsolationNetwork, ShellCommand.Parse("isolation network none").Field);
        Assert.False(ShellCommand.Parse("isolation network none").Asks);
        Assert.False(ShellCommand.Parse("isolation network none").Reads);
        Assert.False(ShellCommand.Parse("isolation network").Reads);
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

    /// <summary>
    /// A pass with part of the jurisdiction off says so (2026-12-04), so it isn't read as covering them: no forbidden-string claim with
    /// Strings off, and the switched-off names after the separator.
    /// </summary>
    [Fact]
    public void Check_APass_NamesTheJurisdictionsOff()
    {
        var off = ShellCheck.Build(Check(new CommandPreview(CommandPreviewKind.Allowed, null)) with { PoliceOff = [PoliceJurisdiction.Strings, PoliceJurisdiction.Databases] });

        Assert.Contains(ShellText.CheckPoliceOkFor(strings: false, [PoliceJurisdiction.Strings, PoliceJurisdiction.Databases]), Plain(off));
        Assert.DoesNotContain(ShellText.CheckPoliceOk, Plain(off));
        Assert.Equal("no path outside · strings, databases off", ShellText.CheckPoliceOkFor(false, [PoliceJurisdiction.Strings, PoliceJurisdiction.Databases]));
        Assert.Equal("no forbidden string, no path outside · admin off", ShellText.CheckPoliceOkFor(true, [PoliceJurisdiction.Admin]));
        Assert.Equal(ShellText.CheckPoliceOk, ShellText.CheckPoliceOkFor(true, []));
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

    /// <summary>
    /// A line its shell can't take whole is refused ahead of the police, and nothing after it is reached (2026-12-24, the review's #7: the check said
    /// it would run); PowerShell alone has a longest line, a NUL is refused under every shell.
    /// </summary>
    [WindowsTheory]
    [InlineData("powershell", true)]
    [InlineData("cmd", false)]
    public async Task Check_ALineItsShellCantTake_IsRefusedFirst(string shell, bool tooLong)
    {
        var inputs = Inputs(of: new AppSettingsData { ShellCommandPolicy = "yolo" }) with { Interpreters = new Interpreters(name => name) };
        async Task<ShellReport> Of(string line)
        {
            var (report, error) = await ShellReports.CheckAsync(inputs, "--shell " + shell + " " + line, NoShellSpinner.Instance, CancellationToken.None);
            Assert.Null(error);
            return report!;
        }

        var longest = await Of(new string('x', ShellCommandLine.MaxCommandChars + 1));
        Assert.Contains(tooLong ? ShellText.OutcomeRefused : ShellText.OutcomeRuns, longest.HeadingPlain);
        Assert.Equal(tooLong, Plain(longest).Contains(ShellCheck.StripError(ShellText.CommandTooLong(ShellCommandLine.MaxCommandChars)), StringComparison.Ordinal));
        Assert.Equal(!tooLong, Plain(longest).Contains(ShellText.CheckPoliceLabel, StringComparison.Ordinal));
        Assert.Contains(ShellText.OutcomeRuns, (await Of(new string('x', ShellCommandLine.MaxCommandChars))).HeadingPlain);

        var nul = await Of("echo a\0b");
        Assert.Contains(ShellText.OutcomeRefused, nul.HeadingPlain);
        Assert.Single(nul.Lines);
        Assert.Contains(ShellText.CheckLineLabel, Plain(nul), StringComparison.Ordinal);
    }

    /// <summary>
    /// 2026-12-25 (the review's #4: "would run" of a line every start refused): under <c>hosts</c> the check reads the list and the firewall as a start
    /// does, only once the policy lets the line through, and never with no hosts listed.
    /// </summary>
    [WindowsFact]
    public async Task Check_UnderHosts_AsksTheFirewall_AsAStartDoes()
    {
        var firewall = new FakeFirewallSystem();
        var system = new FakeShellContainerSystem(Path.Combine(_base, "packages"));
        var elevated = new FakeElevatedPowerShell();
        using var container = new ShellContainer(system, new ShellContainerOptions { Self = () => (1, 1), IsAlive = (_, _) => true, LiveJobs = _ => 0, TerminateJobs = _ => 0, Firewall = firewall, Elevated = elevated });
        string work = Path.Combine(_base, "work");
        string profile = Path.Combine(_base, "profile");
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(Path.Combine(profile, "configs"));
        var host = WindowsHost with { Volume = _ => ShellVolume.Local, Access = _ => new ShellFolderAccess(AppPackagesRead: true, CanChangePermissions: true), UserFolder = Path.Combine(_base, "user"), AppHome = () => Path.Combine(_base, "user", ".neonsidekick"), InstallFolder = () => Path.Combine(_base, "install") };
        bool internet = false;
        async Task<ShellReport> Of(string policy, params string[] hosts)
        {
            var settings = new AppSettingsData { ShellCommandPolicy = policy, ShellIsolation = true, ShellIsolationNetwork = IsolationNetworks.HostsWord, ShellIsolationHosts = [.. hosts], ShellIsolationHostsInternet = internet };
            var files = new WorkingDirectory(() => work, TimeProvider.System) { ProfileDirectory = () => profile };
            var inputs = Inputs(host, settings) with { Files = files, Container = container, ProfileDirectory = profile, Interpreters = new Interpreters(_ => Path.Combine(Environment.SystemDirectory, "cmd.exe")) };
            var (report, error) = await ShellReports.CheckAsync(inputs, "--shell cmd dir", NoShellSpinner.Instance, CancellationToken.None);
            Assert.Null(error);
            return report!;
        }

        var refused = await Of("yolo", "192.168.1.1");
        Assert.Contains(ShellText.OutcomeRefused, refused.HeadingPlain);
        Assert.Contains(ShellText.CheckFirewallRefused(FirewallState.RulesDiffer), Plain(refused), StringComparison.Ordinal);
        Assert.Contains(ShellText.CheckHostsUnreadable(ShellText.HostUnreadable("nas", ShellText.HostNotAddress("nas"))), Plain(await Of("yolo", "nas")), StringComparison.Ordinal);

        int reads = firewall.Reads;
        Assert.DoesNotContain(ShellText.CheckIsolationLabel, Plain(await Of("off", "192.168.1.1")), StringComparison.Ordinal);
        Assert.Contains(ShellText.OutcomeRuns, (await Of("yolo")).HeadingPlain);
        Assert.Equal(reads, firewall.Reads);

        var list = IsolationHosts.Read(["192.168.1.1"]).Hosts;
        Assert.Null(container.RulesCommand(profile, list, false, CancellationToken.None).Error);
        string id = ShellContainer.Read(profile, forHosts: true).ContainerId!;
        firewall.Apply(id, system.SidOf(ShellContainer.NamePrefix + id), list);
        Assert.Contains(ShellText.OutcomeRuns, (await Of("yolo", "192.168.1.1")).HeadingPlain);
        // Beyond this list (2026-12-25): the switch wants other rules, and an open prompt to remove them refuses as a start would.
        internet = true;
        Assert.Contains(ShellText.CheckFirewallRefused(FirewallState.RulesDiffer), Plain(await Of("yolo", "192.168.1.1")), StringComparison.Ordinal);
        firewall.Apply(id, system.SidOf(ShellContainer.NamePrefix + id), list, internet: true);
        Assert.Contains(ShellText.OutcomeRuns, (await Of("yolo", "192.168.1.1")).HeadingPlain);
        var open = new TaskCompletionSource<ElevatedRun>();
        elevated.Answer = _ => open.Task;
        var removing = container.RunRulesAsync(profile, "x", removes: true);
        Assert.Contains(ShellText.CheckRulesGoing, Plain(await Of("yolo", "192.168.1.1")), StringComparison.Ordinal);
        open.SetResult(new ElevatedRun(ElevatedOutcome.Declined));
        await removing;
        Assert.Empty(system.Grants);   // a dry run grants nothing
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
        string network = Plain(ShellCheck.Build(Check(yolo, isolation: true, verdict: verdict) with { NetworkRefusal = "no rules" }));   // ahead of the program (2026-12-25)
        Assert.Contains("no rules", network);
        Assert.DoesNotContain("icacls x", network);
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
        Assert.Equal(ShellText.DoctorInSystemFolder, verdict.Note);   // every allowed tool says how (2026-12-03, the user's ask; "" until then)
        Assert.Equal("cmd.exe", verdict.RunsAs);
    }

    /// <summary>
    /// A program in Program Files that containers may read says so (2026-12-03, the user's ask), ahead of the system folders that hold Program
    /// Files too; a read folder inside Program Files still names the read folder.
    /// </summary>
    [Fact]
    public void Judge_AnOpenProgramFilesProgram_SaysInProgramFiles_UnlessAReadFolderHoldsIt()
    {
        string git = Path.Combine(ProgramFiles, "Git", "cmd");
        static ShellFolderAccess Open(string _) => new(AppPackagesRead: true, CanChangePermissions: false);

        var verdict = Judge(Path.Combine(git, "git.exe"), Want(), Open);
        Assert.Equal(ShellMark.Good, verdict.Mark);
        Assert.Equal(ShellText.DoctorInProgramFiles, verdict.Note);

        Assert.Equal(ShellText.DoctorViaReadFolder, Judge(Path.Combine(git, "git.exe"), Want(git), Open).Note);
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

    /// <summary>
    /// No container (2026-12-04, the user's picks): isolation on reads <see cref="ShellText.NoContainerYet"/> with the try hint under it while
    /// commands run, and no hint with the policy off; isolation off reads <see cref="ShellText.NoContainer"/> alone. A Mac is Seatbelt's one line.
    /// </summary>
    [Fact]
    public void StatusLines_NoContainer_ReadsNone_TheTryHintOnlyWhileIsolatedCommandsRun_AndAMacIsSeatbelt()
    {
        var none = ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: true);
        Assert.Equal(2, none.Count);
        Assert.EndsWith(ShellText.NoContainerYet, none[0].Plain, StringComparison.Ordinal);
        Assert.EndsWith(Bench.BenchText.TreeLast + ShellText.ContainerTryHint, none[1].Plain, StringComparison.Ordinal);
        Assert.Equal(ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells) + Bench.BenchText.TreeLast + ShellText.ContainerTryHint, none[1].Plain);   // at the value column
        Assert.Null(none[1].Action);   // no click without the pane

        var policyOff = ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: true, commandsRun: false);
        Assert.Single(policyOff);
        Assert.EndsWith(ShellText.NoContainerYet, policyOff[0].Plain, StringComparison.Ordinal);

        var off = ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: false);
        Assert.Single(off);
        Assert.EndsWith(ShellText.NoContainer, off[0].Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(ShellText.NoContainerYet, off[0].Plain, StringComparison.Ordinal);

        var mac = ShellDoctor.StatusLines(null, null, isolationOn: true);
        Assert.Single(mac);
        Assert.Contains(ShellText.SeatbeltStatus, mac[0].Plain);
    }

    /// <summary>
    /// The try hint with the glyphs (2026-12-04): dim at the ⧉ column, and a click runs <see cref="ShellText.ContainerTryCommand"/>; the doctor
    /// shows it when its probes couldn't make the container.
    /// </summary>
    [Fact]
    public void StatusLines_TheTryHint_RunsTheTryWithThePane()
    {
        var glyphs = ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: true, copyGlyphs: true);

        Assert.Equal(ShellText.ContainerTryCommand, glyphs[1].Action);
        Assert.Equal(glyphs[1].Plain, Drawn(glyphs[1], 120));   // the ⧉ column is the value column: no pad before it
        Assert.Equal("/shell doctor --try", ShellText.ContainerTryCommand);
        Assert.Equal("--try", ShellText.TryFlag);

        var doctor = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, [new ShellDoctorTool("powershell", null)], null, null), copyGlyphs: true);
        Assert.Contains(doctor.Lines, line => line.Action == ShellText.ContainerTryCommand);
        var policyOff = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, [new ShellDoctorTool("powershell", null)], null, ShellText.DoctorProbesPolicyOff, CommandsRun: false), copyGlyphs: true);
        Assert.DoesNotContain(policyOff.Lines, line => line.Plain.Contains(ShellText.ContainerTryHint, StringComparison.Ordinal));
    }

    /// <param name="others">Whether another copy holds it too (pid 7): no purge line or button then (2026-12-04, the user's pick).</param>
    private ShellIsolationStatus Status(bool pending = false, bool others = true) => new(
        ShellContainer.NamePrefix + "abc", Path.Combine(_base, "AC"),
        [new ShellStatusGrant(Path.Combine(_base, "work"), Modify: true, Pending: pending), new ShellStatusGrant(Path.Combine(_base, "Python313"), Modify: false, Pending: false)],
        others ? [new ShellStatusHolder(42, Self: true), new ShellStatusHolder(7, Self: false)] : [new ShellStatusHolder(42, Self: true)]);

    /// <summary>
    /// The other copies right under the folder (2026-12-04, the user's ask), no blank between, the blank then the grants after them; and with
    /// isolation off no purge line, since the purge would refuse (the user's pick). The pid alone, the label saying what it is.
    /// </summary>
    [Fact]
    public void StatusLines_TheHolders_SitUnderTheFolder_AndBlockThePurge()
    {
        var two = Status() with { Holders = [new ShellStatusHolder(42, Self: true), new ShellStatusHolder(7, Self: false), new ShellStatusHolder(9, Self: false)] };
        var lines = ShellDoctor.StatusLines(two, "1 MB", isolationOn: false, copyGlyphs: true);

        Assert.StartsWith(ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells) + NeonSidekick.Bench.BenchText.TreeLast, lines[1].Plain, StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ReportMargin + ShellText.HoldersLabel, lines[2].Plain, StringComparison.Ordinal);
        Assert.EndsWith(ShellText.HolderPid(7), lines[2].Plain, StringComparison.Ordinal);
        Assert.Equal(ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells) + ShellText.HolderPid(9), lines[3].Plain);
        Assert.True(lines[4].IsBlank);
        Assert.StartsWith(ShellText.ReportMargin + ShellText.GrantedLabel, lines[5].Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(lines, line => line.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Action == ShellText.PurgeCommand);
        Assert.False(new ShellIsolationView(two, isolationOn: false, IsolationNetwork.None).CanPurge);
        Assert.Equal("pid 18244", ShellText.HolderPid(18244));

        var alone = ShellDoctor.StatusLines(Status(others: false), "1 MB", isolationOn: false, copyGlyphs: true);
        Assert.Contains(alone, line => line.Action == ShellText.PurgeCommand);
        Assert.True(new ShellIsolationView(Status(others: false), isolationOn: false, IsolationNetwork.None).CanPurge);
    }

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
        Assert.Contains(ShellText.HolderPid(7), text);
        Assert.DoesNotContain(ShellText.HoldersLabel,   // this copy alone: no Holders line
            string.Join("\n", ShellDoctor.StatusLines(Status() with { Holders = [new ShellStatusHolder(42, Self: true)] }, "238 KB", isolationOn: true).Select(line => line.Plain)));
        Assert.DoesNotContain(ShellText.PurgeLineText, text);   // isolation on: no purge line
        Assert.DoesNotContain(lines, line => line.Warning);
    }

    /// <summary>Isolation off with a container left: the purge line; a pending grant reads in the warning color; no size yet reads measuring.</summary>
    [Fact]
    public void StatusLines_IsolationOff_HintsThePurge_AndAPendingGrantWarns()
    {
        var lines = ShellDoctor.StatusLines(Status(pending: true, others: false), null, isolationOn: false);
        string text = string.Join("\n", lines.Select(line => line.Plain));

        Assert.Contains(ShellText.PurgeLineText, text);
        Assert.Contains(ShellText.Measuring, text);
        Assert.Contains(lines, line => line.Warning && line.Plain.Contains(ShellText.GrantPending, StringComparison.Ordinal));
    }

    /// <summary>
    /// The purge line (2026-12-03, the user's asks): right under the container's rows, before the blank (index 2, or 1 with no container folder);
    /// the command dim (2026-12-04, the user's ask; <c>/help</c>'s color until then); drawn as its plain text with or without the pane, in the
    /// ⧉ column with it (2026-12-04, "all flush"); a click runs the purge only with the pane.
    /// </summary>
    [Fact]
    public void StatusLines_ThePurgeLine_SitsUnderTheContainer_TheCommandDim_ClickableWithThePane()
    {
        var bare = ShellDoctor.StatusLines(Status(others: false), "1 MB", isolationOn: false);
        var glyphs = ShellDoctor.StatusLines(Status(others: false), "1 MB", isolationOn: false, copyGlyphs: true);
        string indent = ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells);

        string tree = NeonSidekick.Bench.BenchText.TreeLast;   // the container's child, as its folder (2026-12-04, the user's ask)
        Assert.Equal(indent + tree + ShellText.PurgeLineText, bare[2].Plain);
        Assert.True(bare[3].IsBlank);
        Assert.Equal(bare[2].Plain, Drawn(bare[2], 120));
        Assert.Equal(indent + ShellText.CopyLeadPad(true) + tree + ShellText.PurgeLineText, Drawn(glyphs[2], 120));
        Assert.Equal(NeonSidekick.UI.TextCells.Width(Drawn(glyphs[1], 120)[..Drawn(glyphs[1], 120).IndexOf(tree, StringComparison.Ordinal)]),
            NeonSidekick.UI.TextCells.Width(Drawn(glyphs[2], 120)[..Drawn(glyphs[2], 120).IndexOf(tree, StringComparison.Ordinal)]));   // its └ under the folder's
        Assert.Contains(NeonSidekick.UI.Theme.StyleMarkup(NeonSidekick.UI.Theme.DimText, " (" + ShellText.PurgeCommand + ")"), glyphs[2].MarkupAt(120), StringComparison.Ordinal);
        Assert.DoesNotContain(NeonSidekick.UI.Theme.StyleMarkup(NeonSidekick.UI.Theme.HelpForm, ShellText.PurgeCommand), glyphs[2].MarkupAt(120), StringComparison.Ordinal);
        Assert.Null(bare[2].Action);
        Assert.Equal(ShellText.PurgeCommand, glyphs[2].Action);
        Assert.False(glyphs[2].Warning);
        Assert.Equal("🗑️ purge the container (/shell isolation purge)", ShellText.PurgeLineText);

        var noFolder = ShellDoctor.StatusLines(Status(others: false) with { ContainerFolder = null }, null, isolationOn: false);
        Assert.Equal(indent + tree + ShellText.PurgeLineText, noFolder[1].Plain);
        Assert.DoesNotContain(ShellDoctor.StatusLines(ShellIsolationStatus.None, null, isolationOn: false), line => line.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
    }

    /// <summary>The click's glyphs live in the UI as literals (it doesn't reference the shell's text): they must stay the doctor's.</summary>
    [Fact]
    public void RowActionGlyphs_AreTheDoctorsGlyphs()
    {
        Assert.Contains(ShellText.AddGlyph.Trim(), NeonSidekick.UI.ScreenPane.RowActionGlyphs);
        Assert.Contains(ShellText.PurgeGlyph, NeonSidekick.UI.ScreenPane.RowActionGlyphs);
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
        Assert.Equal("🐚 Shell doctor · powershell · " + Path.Combine(_base, "work"), report.HeadingPlain);   // nothing at its right since 2026-12-04
    }

    /// <summary>
    /// One row opens the body (2026-12-04, the user's ask: a long working folder pushed it out of the heading; the police in it since 2026-12-24, the
    /// user's ask): <c>🫧 Isolated</c> with the network's glyph, or <c>🦋 Unisolated</c> without, then the police's glyphs, at the status block's label
    /// column, the container right under it.
    /// </summary>
    [Fact]
    public void Doctor_Build_OneRowOfIsolationAndThePolice_OpensTheBody()
    {
        string indent = ShellText.ReportMargin;
        int cells = ShellDoctor.StatusCells;
        Assert.Equal(15, cells);   // no column moved with the new labels
        IReadOnlyList<ShellReportLine> Build(bool isolated, string? police) =>
            ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, isolated, IsolationNetwork.Lan,
                Status(), "1 MB", null, null, [new ShellDoctorTool("powershell", null)], null, null, Police: police)).Lines;

        string checks = ShellText.DoctorPolice(true, true, true, Enum.GetValues<PoliceJurisdiction>());
        Assert.Equal(indent + "🫧 Isolated    🏡 · 🕵️ · 🚧 🤐 📜 🛢️ 🏛️", Build(true, checks)[0].Plain);
        Assert.Equal(indent + "🦋 Unisolated  🕵️ · 🚧 🤐 📜 🛢️ 🏛️", Build(false, checks)[0].Plain);   // the network is the container's
        Assert.Equal(indent + "🫧 Isolated    🏡 · 🥷", Build(true, ShellText.DoctorPolice(false, false, true, []))[0].Plain);
        Assert.Equal(indent + "🦋 Unisolated  🥷", Build(false, ShellText.DoctorPolice(false, false, true, []))[0].Plain);
        Assert.Equal(indent + "🫧 Isolated    🏡", Build(true, null)[0].Plain);
        Assert.Equal(indent + "🦋 Unisolated", Build(false, null)[0].Plain);   // nothing to say: the label alone

        // The container right under it, and no row of the network's or the police's own.
        foreach (var lines in new[] { Build(true, checks), Build(false, checks), Build(false, null) })
        {
            Assert.StartsWith(indent + ShellText.ContainerLabel, lines[1].Plain, StringComparison.Ordinal);
            Assert.DoesNotContain(lines, line => line.Plain.TrimStart().StartsWith(ShellText.NetworkLabel, StringComparison.Ordinal));
        }

        Assert.Equal(("🧱", "🌍", "🏡", "🌉"), (ShellText.DoctorIsolation(true, IsolationNetwork.None), ShellText.DoctorIsolation(true, IsolationNetwork.Internet),
            ShellText.DoctorIsolation(true, IsolationNetwork.Lan), ShellText.DoctorIsolation(true, IsolationNetwork.Both)));
        // both wears one glyph, 🌉 (2026-12-09, Item #12), two cells as the others, so the picker's column is two cells.
        Assert.Equal("🌉 both", IsolationNetworks.Shown(IsolationNetwork.Both));
        Assert.Equal(2, NeonSidekick.UI.TextCells.Width("🌉"));
        Assert.Equal(2, IsolationNetworks.GlyphCells);
        Assert.All(IsolationNetworks.Names, name => Assert.Equal(2, NeonSidekick.UI.TextCells.Width(IsolationNetworks.Glyph(name)!)));

        Assert.Equal(2, NeonSidekick.UI.TextCells.Width(ShellText.IsolationOffGlyph));
        Assert.Equal(2, NeonSidekick.UI.TextCells.Width(NeonSidekick.UI.ScreenPane.IsolationGlyph));
    }

    /// <summary><c>hosts</c>'s hosts have a row right under the first (2026-12-24), where the user looks to see whether the firewall holds.</summary>
    [Fact]
    public void Doctor_Build_TheHosts_AreTheSecondRow()
    {
        string state = ShellText.HostsValue(3, false, ShellText.FirewallShort(FirewallState.RulesDiffer));
        var lines = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.Hosts,
            Status(), "1 MB", null, null, [new ShellDoctorTool("powershell", null)], null, null, Hosts: state)).Lines;

        Assert.Equal("3 hosts · firewall rules out of date", state);
        Assert.Equal(ShellText.ReportMargin + "🫧 Isolated    🛡️", lines[0].Plain);
        Assert.Equal(ShellText.ReportMargin + "🛡️ Hosts       " + state, lines[1].Plain);
        Assert.StartsWith(ShellText.ReportMargin + ShellText.ContainerLabel, lines[2].Plain, StringComparison.Ordinal);
        Assert.Equal(("(none)", "1 host"), (ShellText.HostsValue(0, false, "x"), ShellText.HostsValue(1, false, null)));
        Assert.Equal(("internet only", "2 hosts + internet · x"), (ShellText.HostsValue(0, true, "x"), ShellText.HostsValue(2, true, "x")));   // 2026-12-25
    }

    /// <summary>The container of the modes not in use is a line of its own (2026-12-24), and either one can be purged while no other copy holds one.</summary>
    [Fact]
    public void StatusLines_TheOtherContainer_HasALine_AndCanBePurged()
    {
        var other = new ShellIsolationStatus(ShellContainer.NamePrefix + "other", null, [], []);
        foreach (var status in new[] { Status(others: false) with { Other = other }, ShellIsolationStatus.None with { Other = other } })
        {
            var on = ShellDoctor.StatusLines(status, "1 MB", isolationOn: true, copyGlyphs: true);
            var line = Assert.Single(on, l => l.Plain.Contains(ShellText.OtherContainerLabel, StringComparison.Ordinal));
            Assert.Equal(other.ContainerName, line.Copy);
            Assert.DoesNotContain(on, l => l.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
            Assert.Single(ShellDoctor.StatusLines(status, "1 MB", isolationOn: false, copyGlyphs: true), l => l.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
            Assert.True(new ShellIsolationView(status, isolationOn: false, IsolationNetwork.Hosts).CanPurge);
        }

        // Folders a purge couldn't reach, no container left (2026-12-25, the review's #3): offered for another try.
        var kept = ShellIsolationStatus.None with { Grants = [new ShellStatusGrant(@"E:\x", true, true)] };
        Assert.True(kept.KeptGrants);
        foreach (var status in new[] { kept, ShellIsolationStatus.None with { Other = kept } })
        {
            Assert.Single(ShellDoctor.StatusLines(status, null, isolationOn: false, copyGlyphs: true), l => l.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
            Assert.True(new ShellIsolationView(status, isolationOn: false, IsolationNetwork.Hosts).CanPurge);
        }

        var held = ShellIsolationStatus.None with { Other = other with { Holders = [new ShellStatusHolder(7, Self: false)] } };
        Assert.False(new ShellIsolationView(held, isolationOn: false, IsolationNetwork.Hosts).CanPurge);
        Assert.DoesNotContain(ShellDoctor.StatusLines(held, null, isolationOn: false, copyGlyphs: true), l => l.Plain.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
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
        // From the root, not the temp folder (2026-12-15, the Mac pass): a Mac's /var/folders/… made it too long to be drawn whole at 200.
        string longPath = Path.Combine(Path.GetPathRoot(_base)!, "Users", new string('u', 30), "AppData", "Local", "Programs", "Python", "Python313", "python.exe");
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
        Assert.Contains(report.Lines, line => line.Copy is null && line.Plain.Contains(ShellText.HolderPid(7), StringComparison.Ordinal));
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
        int pathColumn = ShellText.ReportMargin.Length + ShellDoctor.StatusCells;   // the status block's value column since 2026-12-04
        string indent = new(' ', pathColumn);

        Assert.Equal(indent + "└ " + ShellText.DoctorViaReadFolder, lines[python + 1].Plain);
        Assert.False(lines[python].Warning);
        Assert.False(lines[python + 1].Warning);
        Assert.Equal(indent + "└ " + ShellText.DoctorNeedsAdmin, lines[nodeRow + 1].Plain);
        Assert.Equal(indent + "  " + command, lines[nodeRow + 2].Plain);
        Assert.True(lines[nodeRow].Warning && lines[nodeRow + 1].Warning && lines[nodeRow + 2].Warning);
        int powershell = lines.FindIndex(line => line.Copy == SystemFolder);
        Assert.Equal(python, powershell + 1);   // no note: the next tool's row right under it (2026-12-04; a blank between until then)
        int folder = lines.FindLastIndex(line => line.Copy == Path.Combine(_base, "work"));   // the folder row, after the status block's grant
        Assert.False(lines[folder + 1].IsBlank);   // a ✓ folder has no note (2026-12-03, plan reactive-taco item #6), and the next entry follows
    }

    /// <summary>
    /// The checklist's entries run together (2026-12-04, the user's ask; a blank before each from 2026-12-02 until then): the status block's
    /// blank stands before the first entry, and no blank comes after it, between entries or inside one (a row, its note, its fix).
    /// </summary>
    [Fact]
    public void Doctor_Build_NoBlankBetweenChecklistEntries()
    {
        var (report, _, _, command) = GlyphDoctor(copyGlyphs: true);
        var lines = report.Lines.ToList();
        int statusEnd = StatusEnd(lines);
        bool IsEntry(ShellReportLine line) => !line.IsBlank && line.Copy != command && !line.Plain.TrimStart().StartsWith("└", StringComparison.Ordinal);
        var entries = Enumerable.Range(statusEnd + 1, lines.Count - statusEnd - 1).Where(i => IsEntry(lines[i])).ToList();

        Assert.Equal(6, entries.Count);   // the folder, powershell, python, node, npm, the probe
        Assert.Equal(statusEnd + 1, entries[0]);   // the status block's blank right before the first
        Assert.DoesNotContain(Enumerable.Range(statusEnd + 1, lines.Count - statusEnd - 1), i => lines[i].IsBlank);
        int nodeRow = lines.FindIndex(line => line.Copy is not null && line.Plain.Contains("node.exe", StringComparison.Ordinal));
        Assert.False(lines[nodeRow + 1].IsBlank);   // its note
        Assert.False(lines[nodeRow + 2].IsBlank);   // its fix
    }

    /// <summary>The skipped-probes line is an entry of its own, right under the one before it (2026-12-04; after a blank until then).</summary>
    [Fact]
    public void Doctor_Build_TheSkippedProbes_FollowThePreviousEntry()
    {
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", _base, true, false, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, [], null, ShellText.DoctorProbesSkipped));
        var lines = report.Lines.ToList();
        int skipped = lines.FindIndex(line => line.Plain.Contains(ShellText.DoctorProbesSkipped, StringComparison.Ordinal));

        Assert.False(lines[skipped - 1].IsBlank);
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
        // The container's folder its child (2026-12-04, the user's ask): its ⧉ past a note's └, four cells right of the others'.
        var folderRow = statusRows[1];
        Assert.Single(statusRows.Where(line => line != folderRow).Concat(pathRows).Select(line => GlyphColumn(Drawn(line, width))).Distinct());   // one column for both blocks
        Assert.Equal(GlyphColumn(Drawn(statusRows[0], width)) + ShellText.CopyLeadCells(true) + NeonSidekick.UI.TextCells.Width(NeonSidekick.Bench.BenchText.TreeLast),
            GlyphColumn(Drawn(folderRow, width)));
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

        // A row that copies nothing starts in the ⧉ column (2026-12-04, the user's pick: "all flush"; under the paths' text until then): npm's
        // "not found", the probe's detail, the first row's glyphs and a holder's pid.
        int glyphColumn = GlyphColumn(Drawn(pathRows[0], width));
        int pathColumn = glyphColumn + 2;
        int StartOf(string drawn, string text) => NeonSidekick.UI.TextCells.Width(drawn[..drawn.IndexOf(text, StringComparison.Ordinal)]);
        string npm = Drawn(report.Lines.Single(line => line.Copy is null && line.Plain.Contains(ShellText.DoctorNotFound, StringComparison.Ordinal)), width);
        Assert.Equal(glyphColumn, StartOf(npm, ShellText.DoctorNotFound));
        string probe = Drawn(report.Lines.Single(line => line.Plain.Contains("refused", StringComparison.Ordinal)), width);
        Assert.Equal(glyphColumn, StartOf(probe, "refused"));
        Assert.Equal(glyphColumn, StartOf(Drawn(report.Lines[0], width), IsolationNetworks.Glyph(IsolationNetworks.Name(IsolationNetwork.None))!));
        string holder = Drawn(report.Lines.Single(line => line.Plain.Contains(ShellText.HolderPid(7), StringComparison.Ordinal)), width);
        Assert.Equal(glyphColumn, StartOf(holder, ShellText.HolderPid(7)));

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
        var bare = ShellDoctor.StatusLines(Status(pending: true, others: false), "1 MB", isolationOn: false);
        var glyphs = ShellDoctor.StatusLines(Status(pending: true, others: false), "1 MB", isolationOn: false, copyGlyphs: true);

        Assert.Equal(bare.Select(line => line.Plain), glyphs.Select(line => line.Plain));
        Assert.Equal(bare.Select(line => line.Warning), glyphs.Select(line => line.Warning));
        Assert.Contains("1 MB", Drawn(glyphs[0], 120), StringComparison.Ordinal);
        Assert.True(bare[3].IsBlank);   // the blank before Granted (2026-12-02), after the purge line since 2026-12-03
        Assert.Contains(ShellText.GrantPending, Drawn(glyphs[4], 120), StringComparison.Ordinal);
        Assert.Equal(ShellText.PurgeCommand, glyphs[2].Action);
        Assert.Null(bare[2].Action);
    }

    /// <summary>The status block's end in a doctor's report with a container: the blank after it, the second (the first stands before Granted, 2026-12-02).</summary>
    private static int StatusEnd(IReadOnlyList<ShellReportLine> lines)
    {
        var list = lines.ToList();
        return list.FindIndex(list.FindIndex(line => line.IsBlank) + 1, line => line.IsBlank);
    }

    // ── the doctor's columns, tool starts, probe rows and the + note (2026-12-03, plan we-re-going-to-start-reactive-taco) ──

    /// <summary>
    /// <see cref="ShellDoctor.ToolAccess"/> (item #1; <c>exec</c> since 2026-12-03, the user's ask): one started <c>exec ran</c> (✓) or
    /// <c>exec failed</c> (✗), a refused one started as you (isolation off) by its run too; one only judged <c>read ok</c>, or <c>read no</c> (✗)
    /// refused, wherever it is (a program under the working folder too); a Mac's unjudged, unstarted tool and a missing one no column.
    /// </summary>
    [Fact]
    public void ToolAccess_ReadsEachCase()
    {
        string work = Path.Combine(_base, "work");
        string outside = Path.Combine(ProgramFiles, "git", "git.exe");
        var good = new ShellProgramVerdict(ShellMark.Good, "");
        var refused = new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder);

        Assert.Equal((ShellMark.Good, ShellText.GrantRead, ShellText.GrantOk), ShellDoctor.ToolAccess(new("git", outside, good)));
        Assert.Equal((ShellMark.Good, ShellText.GrantRead, ShellText.GrantOk), ShellDoctor.ToolAccess(new("python", Path.Combine(work, ".venv", "python.exe"), good)));
        Assert.Equal((ShellMark.Good, ShellText.ExecAccess, ShellText.StateRan), ShellDoctor.ToolAccess(new("git", outside, good, Ran: true)));
        Assert.Equal((ShellMark.Bad, ShellText.ExecAccess, ShellText.StateFailed), ShellDoctor.ToolAccess(new("git", outside, good, Ran: false, RunNote: "boom")));
        Assert.Equal((ShellMark.Bad, ShellText.GrantRead, ShellText.StateNo), ShellDoctor.ToolAccess(new("node", outside, refused)));
        Assert.Equal((ShellMark.Good, ShellText.ExecAccess, ShellText.StateRan), ShellDoctor.ToolAccess(new("node", outside, refused, Ran: true)));   // isolation off, as you
        Assert.Equal((ShellMark.Good, (string?)null, (string?)null), ShellDoctor.ToolAccess(new("git", outside)));   // a Mac, probes skipped
        Assert.Equal((ShellMark.Good, ShellText.ExecAccess, ShellText.StateRan), ShellDoctor.ToolAccess(new("git", outside, Ran: true)));   // a Mac, started
        Assert.Equal((ShellMark.Skip, (string?)null, (string?)null), ShellDoctor.ToolAccess(new("npm", null)));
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

    /// <summary>The probe file the doctor fixtures name.</summary>
    private const string ProbeFile = ".neon-doctor-3f9c0a1e2b7d4c55a1e08f6b9d2c4e71";

    /// <summary>
    /// A doctor whose tools were started (item #1): one ran, one failed with a note, one refused with the + note, the outside write (refused) in
    /// its own slot and a loopback probe row (items #3/#4; the outside slot since 2026-12-03).
    /// </summary>
    private (ShellReport Report, string Python) StartedDoctor(bool copyGlyphs, bool? insideWrote = true, string? insideNotRun = null, bool? insideDeleted = null,
        ShellProbeLine? outsideLine = null)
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
            new(ShellMark.Good, ShellText.LoopbackLabel, ShellText.ProbeLoopbackRefused, "127.0.0.1:52814", ShellText.ConnectAccess, ShellText.StateNo),
        };
        var outside = outsideLine ?? ShellDoctor.OutsideWriteLine(ProbeFile, Path.Combine(_base, "user"), failed: null, landed: false);
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            Status(), "238 KB", null, null, tools, probes, null, insideWrote, insideNotRun, ProbeFile, outside, InsideDeleted: insideDeleted), copyGlyphs);
        return (report, python);
    }

    /// <summary>
    /// The write and the delete each a line (2026-12-04, the user's ask): <c>└ wrote &lt;file&gt;</c>, then <c>└ deleted it</c>, or
    /// <c>└ couldn't delete it</c> in the warning color; no delete line when nothing was written. The outside row's landed write the same.
    /// </summary>
    [Fact]
    public void Doctor_Build_TheWriteAndTheDelete_AreEachALine()
    {
        string work = Path.Combine(_base, "work");
        string user = Path.Combine(_base, "user");
        int Row(ShellReport report, string folder) => report.Lines.ToList().FindLastIndex(line => line.Copy == folder);

        var (deleted, _) = StartedDoctor(copyGlyphs: false, insideDeleted: true);
        int row = Row(deleted, work);
        Assert.EndsWith("└ wrote " + ProbeFile, deleted.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorDeleted(true), deleted.Lines[row + 2].Plain, StringComparison.Ordinal);
        Assert.False(deleted.Lines[row + 2].Warning);

        var (kept, _) = StartedDoctor(copyGlyphs: false, insideDeleted: false);
        row = Row(kept, work);
        Assert.EndsWith("└ " + ShellText.DoctorDeleted(false), kept.Lines[row + 2].Plain, StringComparison.Ordinal);
        Assert.True(kept.Lines[row + 2].Warning);

        var (failed, _) = StartedDoctor(copyGlyphs: false, insideWrote: false, insideDeleted: true);
        Assert.DoesNotContain(failed.Lines, line => line.Plain.Contains(ShellText.DoctorDeleted(true), StringComparison.Ordinal));

        var (landed, _) = StartedDoctor(copyGlyphs: false, outsideLine: ShellDoctor.OutsideWriteLine(ProbeFile, user, failed: null, landed: true, deleted: false));
        row = Row(landed, user);
        Assert.EndsWith("└ wrote " + ProbeFile, landed.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorDeleted(false), landed.Lines[row + 2].Plain, StringComparison.Ordinal);
        Assert.True(landed.Lines[row + 2].Warning);
        Assert.EndsWith("└ " + ShellText.ProbeWriteOutsideLanded, landed.Lines[row + 3].Plain, StringComparison.Ordinal);

        Assert.Equal("deleted it", ShellText.DoctorDeleted(true));
        Assert.Equal("couldn't delete it", ShellText.DoctorDeleted(false));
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
        string[] words = [ShellText.GrantWrite, ShellText.GrantRead, ShellText.ExecAccess, ShellText.ConnectAccess];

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
    /// The tool rows (item #1; <c>exec</c> since 2026-12-03): ran ✓ <c>exec ran</c> with <c>└ ran …</c> under it, failed ✗ <c>exec failed</c> with
    /// <c>└ tried …</c> and its note under it in the warning color, refused (never started) ✗ <c>read no</c> with no ran line; a state's color
    /// follows the mark (item #3: green on ✓, the warning on ✗).
    /// </summary>
    [Fact]
    public void Doctor_Build_TheToolRows_ExecRanFailed_ReadNo_TheStateColoredByTheMark()
    {
        var (report, python) = StartedDoctor(copyGlyphs: true);
        var lines = report.Lines.ToList();
        int powershell = lines.FindIndex(line => line.Copy == SystemFolder);
        int git = lines.FindIndex(line => line.Copy == Path.Combine(ProgramFiles, "Git", "cmd"));
        int py = lines.FindLastIndex(line => line.Copy == Path.GetDirectoryName(python));   // the tool row, after the status block's grant of the same folder

        Assert.EndsWith(ShellText.ExecAccess + "     " + ShellText.StateRan, lines[powershell].Plain, StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ReportMargin + "✓", lines[powershell].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ ran -NoProfile -NonInteractive -Command exit", lines[powershell + 1].Plain, StringComparison.Ordinal);
        Assert.False(lines[powershell + 1].Warning);
        Assert.EndsWith(ShellText.ExecAccess + "     " + ShellText.StateFailed, lines[git].Plain, StringComparison.Ordinal);
        Assert.StartsWith(ShellText.ReportMargin + "✗", lines[git].Plain, StringComparison.Ordinal);
        Assert.True(lines[git].Warning);
        Assert.EndsWith("└ tried --version", lines[git + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ boom", lines[git + 2].Plain, StringComparison.Ordinal);
        Assert.True(lines[git + 2].Warning);
        Assert.EndsWith(ShellText.GrantRead + "     " + ShellText.StateNo, lines[py].Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(lines.Skip(py), line => line.Plain.Contains("└ ran ", StringComparison.Ordinal) || line.Plain.Contains("└ tried ", StringComparison.Ordinal));
        Assert.Contains(NeonSidekick.UI.Theme.StyleMarkup(ShellText.MarkStyle(ShellMark.Good), ShellText.StateRan), lines[powershell].MarkupAt(200), StringComparison.Ordinal);
        Assert.Contains(NeonSidekick.UI.Theme.StyleMarkup(ShellText.MarkStyle(ShellMark.Bad), ShellText.StateFailed), lines[git].MarkupAt(200), StringComparison.Ordinal);
    }

    /// <summary>
    /// The read-folder note (item #2): with the pane it leads with <c>+</c> and carries <c>/shell isolation folders "&lt;folder&gt;"</c> as its action;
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
        Assert.Equal(@"/shell isolation folders C:\Python313", ShellText.ReadFoldersLine(@"C:\Python313"));   // under isolation since 2026-12-20
        Assert.Equal(@"/shell isolation folders ""C:\Program Files\X""", ShellText.ReadFoldersLine(@"C:\Program Files\X"));
        Assert.Equal(ShellVerb.ReadFolderAdd, ShellCommand.Parse(ShellText.ReadFoldersLine(@"C:\Program Files\X")["/shell ".Length..]).Verb);   // the click parses
    }

    /// <summary>
    /// The inside write folds into the inside row (items #6/#7; "folder" until 2026-12-03): ✓ <c>write ok</c> with <c>└ wrote &lt;file&gt;</c>
    /// when it landed; ✗ <c>write no</c> with <c>└ tried &lt;file&gt;</c> and <c>the write failed</c> when it didn't; ✓ with a dim note and no
    /// file line when that one launch couldn't run; and the outside write's row is the only other write row.
    /// </summary>
    [Fact]
    public void Doctor_Build_TheInsideWrite_FoldsIntoTheInsideRow()
    {
        string work = Path.Combine(_base, "work");
        int FolderRow(ShellReport report) => report.Lines.ToList().FindLastIndex(line => line.Copy == work);

        var (landed, _) = StartedDoctor(copyGlyphs: false);
        int row = FolderRow(landed);
        Assert.Contains(ShellText.InsideLabel + " ", landed.Lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith(ShellText.GrantOk, landed.Lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ wrote " + ProbeFile, landed.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.False(landed.Lines[row + 1].Warning);
        Assert.True(row + 2 >= landed.Lines.Count || !landed.Lines[row + 2].IsBlank);   // the next entry right under it (2026-12-04)

        var (failed, _) = StartedDoctor(copyGlyphs: false, insideWrote: false);
        row = FolderRow(failed);
        Assert.EndsWith(ShellText.StateNo, failed.Lines[row].Plain, StringComparison.Ordinal);
        Assert.True(failed.Lines[row].Warning);
        Assert.EndsWith("└ tried " + ProbeFile, failed.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.ProbeWriteInsideFailed, failed.Lines[row + 2].Plain, StringComparison.Ordinal);

        var (notRun, _) = StartedDoctor(copyGlyphs: false, insideWrote: null, insideNotRun: "Access is denied");
        row = FolderRow(notRun);
        Assert.EndsWith(ShellText.GrantOk, notRun.Lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.ProbeNotRun("Access is denied"), notRun.Lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.False(notRun.Lines[row + 1].Warning);

        Assert.Single(landed.Lines, line => line.Plain.Contains(ShellText.OutsideLabel + " ", StringComparison.Ordinal) && line.Copy is not null && line.Copy != work);   // the outside one alone
    }

    /// <summary>
    /// The outside write's row (2026-12-03, the user's asks): labeled outside, on the user folder (which it copies), the file tried under it
    /// before the verdict: refused ✓ <c>write no</c>, landed ✗ <c>write ok</c>; one that couldn't run a dim row with no file and no column.
    /// </summary>
    [Fact]
    public void OutsideWriteLine_NamesTheFileTried_UnderItsFolder()
    {
        string user = Path.Combine(_base, "user");

        var refused = ShellDoctor.OutsideWriteLine(ProbeFile, user, failed: null, landed: false);
        Assert.Equal(new ShellProbeLine(ShellMark.Good, ShellText.OutsideLabel, ShellText.ProbeWriteOutside, user, ShellText.GrantWrite, ShellText.StateNo,
            Tried: "tried " + ProbeFile), refused);

        var landed = ShellDoctor.OutsideWriteLine(ProbeFile, user, failed: null, landed: true);
        Assert.Equal(new ShellProbeLine(ShellMark.Bad, ShellText.OutsideLabel, ShellText.ProbeWriteOutsideLanded, user, ShellText.GrantWrite, ShellText.GrantOk,
            Tried: "wrote " + ProbeFile, Deleted: true), landed);

        var notRun = ShellDoctor.OutsideWriteLine(ProbeFile, user, failed: "why", landed: false);
        Assert.Equal(new ShellProbeLine(ShellMark.Skip, ShellText.OutsideLabel, ShellText.ProbeNotRun("why"), user), notRun);

        var (report, _) = StartedDoctor(copyGlyphs: false);
        var lines = report.Lines.ToList();
        int row = lines.FindIndex(line => line.Copy == user);
        Assert.Contains(ShellText.OutsideLabel + " ", lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith(NeonSidekick.UI.TextCells.Cell(ShellText.GrantWrite, ShellText.ConnectAccess.Length) + "  " + ShellText.StateNo, lines[row].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ tried " + ProbeFile, lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.ProbeWriteOutside, lines[row + 2].Plain, StringComparison.Ordinal);
        Assert.False(lines[row + 1].Warning);
    }

    /// <summary>
    /// The checklist's order (2026-12-03, the user's ask): inside, then outside right under it, then the tools, then the network probes.
    /// </summary>
    [Fact]
    public void Doctor_Build_InsideThenOutside_ThenTheTools_ThenTheNetworkProbes()
    {
        var (report, python) = StartedDoctor(copyGlyphs: false);
        var lines = report.Lines.ToList();
        int inside = lines.FindLastIndex(line => line.Copy == Path.Combine(_base, "work"));
        int outside = lines.FindIndex(line => line.Copy == Path.Combine(_base, "user"));
        int firstTool = lines.FindIndex(line => line.Copy == SystemFolder);
        int lastTool = lines.FindLastIndex(line => line.Copy == Path.GetDirectoryName(python));
        int loopback = lines.FindIndex(line => line.Copy == "127.0.0.1:52814");

        Assert.True(inside < outside && outside < firstTool && lastTool < loopback, string.Join("\n", lines.Select(line => line.Plain)));
    }

    /// <summary>The started tool's line (2026-12-03, the user's ask): ran or tried, the program only when given.</summary>
    [Fact]
    public void DoctorRan_ReadsRanOrTried_TheProgramOnlyWhenGiven()
    {
        Assert.Equal("ran --version", ShellText.DoctorRan(null, "--version", ran: true));
        Assert.Equal("tried --version", ShellText.DoctorRan("", "--version", ran: false));
        Assert.Equal("ran powershell.exe -NoProfile", ShellText.DoctorRan("powershell.exe", "-NoProfile", ran: true));
        Assert.Equal("tried powershell.exe -NoProfile", ShellText.DoctorRan("powershell.exe", "-NoProfile", ran: false));
        Assert.Equal("isolated: would run", ShellText.DoctorIsolatedWouldRun(""));
        Assert.Equal("isolated: would run, via an isolation folder", ShellText.DoctorIsolatedWouldRun(ShellText.DoctorViaReadFolder));
        Assert.Equal(ShellText.DoctorIsolatedAsPowerShell51, ShellText.DoctorIsolatedWouldRun(ShellText.DoctorStoreFallback));
    }

    /// <summary>
    /// The ran line fits every width (cut in the middle, the raw text first, so a bracket stays escaped), keeps its <c>└ ran</c> head and its
    /// tail; its plain text holds the whole line, the same with or without the pane.
    /// </summary>
    [Theory]
    [InlineData(120, false)]
    [InlineData(120, true)]
    [InlineData(80, true)]
    [InlineData(40, false)]
    [InlineData(40, true)]
    public void DoctorRanLine_FitsTheWidth_KeepsItsHeadAndTail_PlainWhole(int width, bool copyGlyphs)
    {
        const int PathColumn = 16;
        string text = ShellText.DoctorRan("[x]" + new string('p', 30) + ".exe", "-NoProfile -NonInteractive -Command exit", ran: true);
        var line = ShellText.DoctorRanLine(PathColumn, text, copyGlyphs);
        string drawn = Drawn(line, width);
        string lead = new string(' ', PathColumn) + ShellText.CopyLeadPad(copyGlyphs);

        Assert.True(NeonSidekick.UI.TextCells.Width(drawn) <= width - 1, drawn);
        Assert.StartsWith(lead + "└ ran ", drawn, StringComparison.Ordinal);
        Assert.EndsWith("exit", drawn, StringComparison.Ordinal);
        Assert.Contains("[x]", drawn, StringComparison.Ordinal);   // escaped, drawn as written: the head survives every cut
        Assert.Equal(new string(' ', PathColumn) + "└ " + text, line.Plain);
        Assert.Null(line.Copy);
        Assert.False(line.Warning);
    }

    /// <summary>
    /// The Store's pwsh started isolated (2026-12-03, the user's pick "keep note, add command"): its 5.1 note, then the line naming the program
    /// that ran, its file name alone.
    /// </summary>
    [Fact]
    public void Doctor_Build_TheStoreFallback_NamesThePowerShellThatRan_UnderItsNote()
    {
        string store = Path.Combine(_base, "WindowsApps", "pwsh.exe");
        var tools = new List<ShellDoctorTool>
        {
            new("powershell", store, new ShellProgramVerdict(ShellMark.Good, ShellText.DoctorStoreFallback, RunsAs: "powershell.exe",
                Judged: Path.Combine(SystemFolder, "powershell.exe")), Ran: true),
        };
        var report = ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, true, IsolationNetwork.None,
            ShellIsolationStatus.None, null, null, null, tools, [], null, true, null, ProbeFile));
        var lines = report.Lines.ToList();
        int row = lines.FindIndex(line => line.Copy == Path.GetDirectoryName(store));

        Assert.EndsWith("└ " + ShellText.DoctorStoreFallback, lines[row + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ ran powershell.exe -NoProfile -NonInteractive -Command exit", lines[row + 2].Plain, StringComparison.Ordinal);
    }

    // ── the doctor with isolation off (2026-12-03, the user's picks: started as you, an "isolated:" note says what isolation would do) ──

    private string ToolFolder => Path.Combine(_base, "Tools");

    /// <summary>
    /// A Windows doctor with isolation off: the Store's pwsh, cmd in the system folder, git that failed, a tool isolation would refuse; started as
    /// you (<paramref name="started"/>) or only judged (the policy off), the inside write made or not.
    /// </summary>
    private ShellReport UnisolatedDoctor(bool copyGlyphs, bool started = true, bool? insideWrote = true, string? folderReason = null)
    {
        bool? Ran(bool ran) => started ? ran : null;
        var tools = new List<ShellDoctorTool>
        {
            new("powershell", Path.Combine(_base, "WindowsApps", "pwsh.exe"), new ShellProgramVerdict(ShellMark.Good, ShellText.DoctorStoreFallback, RunsAs: "powershell.exe",
                Judged: Path.Combine(SystemFolder, "powershell.exe")), Ran(true)),
            new("cmd", Path.Combine(SystemFolder, "cmd.exe"), new ShellProgramVerdict(ShellMark.Good, ShellText.DoctorInSystemFolder), Ran(true)),
            new("git", Path.Combine(ProgramFiles, "Git", "cmd", "git.exe"), new ShellProgramVerdict(ShellMark.Good, ""), Ran(false), started ? "boom" : null),
            new("npm", Path.Combine(ToolFolder, "npm.exe"), new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder, AddFolder: ToolFolder), Ran(true)),
        };
        return ShellDoctor.Build(new ShellDoctorFacts("powershell", Path.Combine(_base, "work"), true, false, IsolationNetwork.None,
            Status(others: false), "238 KB", folderReason, null, tools, null, ShellText.DoctorProbesSkipped, insideWrote, null, insideWrote is null ? null : ProbeFile), copyGlyphs);
    }

    private static int RowOf(IReadOnlyList<ShellReportLine> lines, string label) =>
        lines.ToList().FindIndex(line => line.Plain.StartsWith(ShellText.ReportMargin, StringComparison.Ordinal) && line.Plain.Length > 4
            && line.Plain[(ShellText.ReportMargin.Length + 2)..].StartsWith(label + " ", StringComparison.Ordinal));

    /// <summary>A row's access and state with no network probes: the column as wide as <c>write</c>.</summary>
    private static string Col(string access, string state) => NeonSidekick.UI.TextCells.Cell(access, ShellText.GrantWrite.Length) + "  " + state;

    /// <summary>
    /// Isolation off, the tools started as you: <c>exec ran</c>, the arguments alone under it (the found program ran), then what isolation would
    /// do: 5.1 for the Store's pwsh, how a ✓ tool is allowed, <c>wouldn't run</c> (a warning) with the <c>+</c> note for one it would refuse; a
    /// failed one <c>exec failed</c>, tried, its error, then its note.
    /// </summary>
    [Fact]
    public void Doctor_Build_IsolationOff_TheToolsRanAsYou_AndSayWhatIsolationWouldDo()
    {
        var lines = UnisolatedDoctor(copyGlyphs: true).Lines.ToList();
        int powershell = RowOf(lines, "powershell");
        int cmd = RowOf(lines, "cmd");
        int git = RowOf(lines, "git");
        int node = RowOf(lines, "npm");

        Assert.EndsWith(Col(ShellText.ExecAccess, ShellText.StateRan), lines[powershell].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ ran -NoProfile -NonInteractive -Command exit", lines[powershell + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedAsPowerShell51, lines[powershell + 2].Plain, StringComparison.Ordinal);
        Assert.False(lines[powershell + 2].Warning);
        Assert.Equal(cmd, powershell + 3);   // the next tool right under its notes (2026-12-04; a blank between until then)

        Assert.EndsWith("└ ran /d /c exit 0", lines[cmd + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ isolated: would run, in a system folder", lines[cmd + 2].Plain, StringComparison.Ordinal);

        Assert.StartsWith(ShellText.ReportMargin + "✗", lines[git].Plain, StringComparison.Ordinal);
        Assert.EndsWith(Col(ShellText.ExecAccess, ShellText.StateFailed), lines[git].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ tried --version", lines[git + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ boom", lines[git + 2].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ isolated: would run", lines[git + 3].Plain, StringComparison.Ordinal);

        Assert.StartsWith(ShellText.ReportMargin + "✓", lines[node].Plain, StringComparison.Ordinal);
        Assert.EndsWith(Col(ShellText.ExecAccess, ShellText.StateRan), lines[node].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ ran --version", lines[node + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedWouldNotRun, lines[node + 2].Plain, StringComparison.Ordinal);
        Assert.True(lines[node + 2].Warning);
        Assert.EndsWith("└ " + ShellText.DoctorNeedsFolder, lines[node + 3].Plain, StringComparison.Ordinal);
        Assert.Equal(ShellText.ReadFoldersLine(ToolFolder), lines[node + 3].Action);   // found by its action: the purge line has one too
        Assert.Contains(lines, line => line.Action == ShellText.PurgeCommand);
        Assert.Null(UnisolatedDoctor(copyGlyphs: false).Lines.FirstOrDefault(line => line.Action is not null));
    }

    /// <summary>Isolation off, nothing started (the policy off): judged <c>read ok</c>/<c>read no</c>, no ran line, the isolated note alone.</summary>
    [Fact]
    public void Doctor_Build_IsolationOff_NotStarted_ReadsJudged_WithTheIsolatedNote()
    {
        var lines = UnisolatedDoctor(copyGlyphs: false, started: false, insideWrote: null).Lines.ToList();
        int powershell = RowOf(lines, "powershell");
        int node = RowOf(lines, "npm");

        Assert.EndsWith(Col(ShellText.GrantRead, ShellText.GrantOk), lines[powershell].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedAsPowerShell51, lines[powershell + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith(Col(ShellText.GrantRead, ShellText.StateNo), lines[node].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedWouldNotRun, lines[node + 1].Plain, StringComparison.Ordinal);
        Assert.DoesNotContain(lines, line => line.Plain.Contains("└ ran ", StringComparison.Ordinal) || line.Plain.Contains("└ tried ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Isolation off, the inside write made as you: <c>write ok</c>, the file under it, then <c>isolated: would write</c>; a folder isolation
    /// would refuse still ✓ now, with <c>wouldn't write</c> and the reason in the warning color; not written, the reason judges it.
    /// </summary>
    [Fact]
    public void Doctor_Build_IsolationOff_TheInsideWriteRanAsYou_AndSaysWhetherItWouldIsolated()
    {
        var lines = UnisolatedDoctor(copyGlyphs: false).Lines.ToList();
        int inside = RowOf(lines, ShellText.InsideLabel);
        Assert.EndsWith(ShellText.GrantWrite + "  " + ShellText.GrantOk, lines[inside].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ wrote " + ProbeFile, lines[inside + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedWouldWrite, lines[inside + 2].Plain, StringComparison.Ordinal);
        Assert.False(lines[inside + 2].Warning);

        lines = UnisolatedDoctor(copyGlyphs: false, folderReason: "a drive's root").Lines.ToList();
        inside = RowOf(lines, ShellText.InsideLabel);
        Assert.StartsWith(ShellText.ReportMargin + "✓", lines[inside].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ wrote " + ProbeFile, lines[inside + 1].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedWouldNotWrite, lines[inside + 2].Plain, StringComparison.Ordinal);
        Assert.True(lines[inside + 2].Warning);
        Assert.EndsWith("└ a drive's root", lines[inside + 3].Plain, StringComparison.Ordinal);
        Assert.True(lines[inside + 3].Warning);

        lines = UnisolatedDoctor(copyGlyphs: false, insideWrote: null, folderReason: "a drive's root").Lines.ToList();
        inside = RowOf(lines, ShellText.InsideLabel);
        Assert.EndsWith(ShellText.GrantWrite + "  " + ShellText.StateNo, lines[inside].Plain, StringComparison.Ordinal);
        Assert.EndsWith("└ " + ShellText.DoctorIsolatedWouldNotWrite, lines[inside + 1].Plain, StringComparison.Ordinal);
    }

    /// <summary>
    /// Isolation off: no outside row (the write proves nothing as you), the inside row the checklist's first, the probes line last with what it
    /// skips; with isolation on no "isolated:" note anywhere.
    /// </summary>
    [Fact]
    public void Doctor_Build_IsolationOff_NoOutsideRow_TheProbesLineLast()
    {
        var lines = UnisolatedDoctor(copyGlyphs: false).Lines.ToList();

        Assert.Equal(-1, RowOf(lines, ShellText.OutsideLabel));
        Assert.True(RowOf(lines, ShellText.InsideLabel) < RowOf(lines, "powershell"));
        Assert.True(lines[StatusEnd(lines) + 1].Plain.Contains(ShellText.InsideLabel + " ", StringComparison.Ordinal));
        Assert.EndsWith(ShellText.DoctorProbesSkipped, lines[^1].Plain, StringComparison.Ordinal);
        Assert.Equal("skipped: outside and the network probes run in the container, and isolation is off", ShellText.DoctorProbesSkipped);
        Assert.DoesNotContain(StartedDoctor(copyGlyphs: false).Report.Lines, line => line.Plain.Contains("└ isolated:", StringComparison.Ordinal));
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

    /// <summary>Isolated on Windows (2026-12-09): PYTHONPATH among the container's variables, Python's startup folder first and yours after it.</summary>
    [Fact]
    public void Env_Isolated_ShowsPythonPath()
    {
        string sep = Path.DirectorySeparatorChar.ToString();
        string mine = Path.Combine(_base, "mylib");
        var report = ShellEnvironmentView.Build("powershell", [], isolated: true, Path.Combine(_base, "AC"), Path.Combine(_base, "work"),
            new Dictionary<string, string> { [ChildEnvironment.PythonPathVariable] = mine });

        var row = Assert.Single(report.Lines, line => line.Plain.Contains(ChildEnvironment.PythonPathVariable, StringComparison.Ordinal));
        Assert.Contains("…" + sep + "AC" + sep + IsolatedToolFolders.PerFolder + sep, row.Plain);
        Assert.EndsWith(sep + IsolatedPythonStartup.Subfolder + Path.PathSeparator + mine, row.Plain, StringComparison.Ordinal);
    }

    /// <summary>A Mac's sandbox doesn't hit Python's temp folders: no PYTHONPATH there.</summary>
    [Fact]
    public void Env_IsolatedOnAMac_HasNoPythonPath() =>
        Assert.DoesNotContain(ChildEnvironment.PythonPathVariable, Plain(ShellEnvironmentView.Build("zsh", [], isolated: true, null, Path.Combine(_base, "work"),
            new Dictionary<string, string>(), seatbeltTemp: Path.Combine(_base, "tmp"))));

    /// <summary>The containment's snapshot takes your PYTHONPATH too (2026-12-09), for <c>/shell env</c>'s row.</summary>
    [Fact]
    public void ToolVariables_SnapshotYourPythonPath()
    {
        var host = WindowsHost with { Variable = name => name == ChildEnvironment.PythonPathVariable ? "lib" : null };

        var set = ShellContainment.ToolVariablesOf(host);

        Assert.Equal("lib", Assert.Single(set).Value);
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

        Assert.False(view.CanPurge);   // isolation on: the page's purge only while it is off (2026-12-03, the user's pick)
        Assert.True(new ShellIsolationView(Status(others: false), isolationOn: false, IsolationNetwork.Internet).CanPurge);
        Assert.False(new ShellIsolationView(Status(), isolationOn: false, IsolationNetwork.Internet).CanPurge);   // another copy holds it (2026-12-04)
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
        Assert.Contains(view.Lines(), line => line.Contains(ShellText.ContainerTryHint, StringComparison.Ordinal));   // plain text on the page (2026-12-04)
        Assert.DoesNotContain(new ShellIsolationView(ShellIsolationStatus.None, isolationOn: true, IsolationNetwork.None, commandsRun: false).Lines(),
            line => line.Contains(ShellText.ContainerTryHint, StringComparison.Ordinal));
        var off = new ShellIsolationView(ShellIsolationStatus.None, isolationOn: false, IsolationNetwork.None).Lines();
        Assert.Contains(off, line => line.EndsWith(ShellText.NoContainer, StringComparison.Ordinal) && line.StartsWith(ShellText.ContainerLabel, StringComparison.Ordinal));
        Assert.DoesNotContain(off, line => line.Contains(ShellText.ContainerTryHint, StringComparison.Ordinal));
    }

    /// <summary>The page's footer leaves out the doctor's 🗑️ line (2026-12-03): the page has its own purge button.</summary>
    [Fact]
    public void IsolationView_IsolationOff_LeavesOutThePurgeLine()
    {
        var view = new ShellIsolationView(Status(), isolationOn: false, IsolationNetwork.None);

        Assert.DoesNotContain(view.Lines(), line => line.Contains(ShellText.PurgeLabel, StringComparison.Ordinal));
        Assert.Contains(view.Lines(), line => line.TrimStart().StartsWith(NeonSidekick.Bench.BenchText.TreeLast, StringComparison.Ordinal));
    }

    /// <summary>
    /// The container's folder is its child (2026-12-04, the user's ask: no 📁 Folder row): a dim └ under the container's value past its ⧉ column,
    /// then its own ⧉ and the path, which copies; the plain form <c>└ path</c> at the value column.
    /// </summary>
    [Fact]
    public void StatusLines_TheContainersFolder_IsItsChild()
    {
        var status = Status(others: false);
        var lines = ShellDoctor.StatusLines(status, "1 MB", isolationOn: true, copyGlyphs: true);
        string folder = status.ContainerFolder!;

        Assert.StartsWith(ShellText.ReportMargin + ShellText.ContainerLabel, lines[0].Plain, StringComparison.Ordinal);
        Assert.Equal(folder, lines[1].Copy);
        Assert.StartsWith(ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells) + NeonSidekick.Bench.BenchText.TreeLast, lines[1].Plain, StringComparison.Ordinal);
        string drawn = Spectre.Console.Markup.Remove(lines[1].MarkupAt!(200));
        Assert.Equal(ShellText.ReportMargin + new string(' ', ShellDoctor.StatusCells) + ShellText.CopyLeadPad(true) + NeonSidekick.Bench.BenchText.TreeLast + ShellText.CopyLead + folder, drawn);
        Assert.DoesNotContain(lines, line => line.Plain.Contains("Folder", StringComparison.Ordinal));
    }

    // ── headless ──

    /// <summary>A Windows host by default (2026-12-03, the review's #81: the forms depend on the system's backends), on either leg.</summary>
    private ShellReportInputs Inputs(ShellHost? host = null, AppSettingsData? of = null)
    {
        var settings = of ?? new AppSettingsData();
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
    [InlineData("isolation folders", ShellText.HeadlessPaneError)]
    [InlineData(@"isolation folders C:\X", ShellText.HeadlessReadFolderError)]   // never adds headless (2026-12-03, item #2)
    [InlineData("isolation purge", ShellText.HeadlessPurgeError)]
    [InlineData("police databases off", ShellText.HeadlessJurisdictionError)]   // no variable sets it (2026-12-04)
    [InlineData("isolation network lan", ShellText.HeadlessNetworkError)]   // nor this (2026-12-09, Item #1)
    [InlineData("isolation network", ShellText.HeadlessPaneError)]
    [InlineData("doctor --try", ShellText.HeadlessTryError)]   // headless has no /cmd (2026-12-04)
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
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation network both", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation network", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.PurgeNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync("isolation purge", Inputs(NoBackendHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.PurgeMacNotice], await SidekickApp.HeadlessShellLinesAsync("isolation purge", Inputs(MacHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.IsolationNoBackendNotice], await SidekickApp.HeadlessShellLinesAsync(@"isolation folders C:\X", Inputs(NoBackendHost with { Windows = true }), CancellationToken.None));   // Windows named (2026-12-15, the Mac pass): off Windows the Mac's notice comes first, backend or not
        Assert.Equal(["[notice] " + ShellText.ReadFoldersMacNotice], await SidekickApp.HeadlessShellLinesAsync("isolation folders", Inputs(MacHost), CancellationToken.None));
        Assert.Equal(["[notice] " + ShellText.ReadFoldersMacNotice], await SidekickApp.HeadlessShellLinesAsync("isolation folders /x", Inputs(MacHost), CancellationToken.None));
    }

    /// <summary><c>hosts</c> and its hosts (2026-12-24): a Mac says they aren't there; Windows points at the interactive screen, as the siblings do.</summary>
    [Fact]
    public async Task Headless_Hosts_IsNotThereOnAMac()
    {
        foreach (string args in new[] { "isolation network hosts", "isolation hosts" })
        {
            Assert.Equal(["[error] " + ShellText.IsolationHostsNotHere], await SidekickApp.HeadlessShellLinesAsync(args, Inputs(MacHost), CancellationToken.None));
        }

        Assert.Equal(["[error] " + ShellText.HeadlessNetworkError], await SidekickApp.HeadlessShellLinesAsync("isolation network hosts", Inputs(WindowsHost), CancellationToken.None));
        Assert.Equal(["[error] " + ShellText.HeadlessPaneError], await SidekickApp.HeadlessShellLinesAsync("isolation hosts", Inputs(WindowsHost), CancellationToken.None));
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
