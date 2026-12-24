using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/shell</c> on the screen (2026-12-01, the user's ask and picks: the shell's guards in one command): the landings, the setting forms saved
/// through <see cref="SettingsMenu.SetFromCommandAsync"/> (yolo and police off asked first, a value already in force said and never saved, an
/// override warned), the reports (<c>check</c>, <c>env</c>, <c>doctor</c>) and the mid-turn classes, and the completion (<see cref="ChatScreen.ShellChoices"/>).
/// The parser's own cases are <see cref="ShellCommandsTests"/>'; the landings with the allowed list and the police page are in the main file.
/// Isolation stays off but where a test turns it on with the command: the screen here has no container, so nothing is granted.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The pane on the screen (the asking forms' yes/no and the landings need it), speech off.</summary>
    private void ShellPaneFixture()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
    }

    /// <summary>A report's heading row as the transcript printed it (the title, the left part, the right part at the edge), or null.</summary>
    private static string? ShellHeadingRow(string output, string title) =>
        output.Split('\n').Select(row => row.TrimEnd()).FirstOrDefault(row => row.StartsWith(title, StringComparison.Ordinal));

    // ── the landings ──

    /// <summary>
    /// Bare <c>/shell</c> lands on <i>Shell policy</i>'s row in Tools › Core › Shell (2026-12-01, the user's pick), no edit started; ESC
    /// closes the pane and nothing is saved.
    /// </summary>
    [Fact]
    public async Task Shell_Bare_LandsOnThePolicyRow_SavingNothing()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/shell"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(PolicyRowLanded("ask"), output);
        Assert.DoesNotContain(ShellText.Usage, output);
        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Bare <c>/shell</c> with no pane to land in (2026-12-01): the usage line as a notice, never an error, and nothing changed.</summary>
    [Fact]
    public async Task Shell_Bare_WithoutThePane_PrintsTheUsage()
    {
        _console.Profile.Width = 400;   // the usage on one row (isolation network's forms joined it, 2026-12-09)
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/shell");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + ShellText.Usage, output);
        Assert.DoesNotContain("  ✗ " + ShellText.Usage, output);
        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Bare <c>/shell isolation</c> lands on <i>Shell › Isolation</i>'s row (2026-12-01) where this system has isolation; without a backend it says
    /// there is none (<see cref="ShellText.PurgeNoBackendNotice"/>) and opens nothing.
    /// </summary>
    [Fact]
    public async Task ShellIsolation_Bare_LandsOnItsRow_OrSaysThereIsNoIsolation()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/shell isolation"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        if (ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            Assert.Contains("\n▸ Isolation                   🦋 unisolated\n", output);
        }
        else
        {
            Assert.Contains("  ✗ " + ShellText.PurgeNoBackendNotice, output);
        }

        Assert.False(_settings.Current.ShellIsolation);
        Assert.Empty(_chat.Requests);
    }

    // ── the setting forms ──

    /// <summary><c>/shell policy ask</c> from yolo (2026-12-01): saved at once with the row's notice, nothing asked (only yolo asks).</summary>
    [Fact]
    public async Task ShellPolicyAsk_FromYolo_SavesWithNoQuestion()
    {
        ShellPaneFixture();
        _settings.Update(d => d.ShellCommandPolicy = "yolo");
        StepsWhenIdle(Line("/shell policy ask"), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);
        Assert.Contains("  · " + SettingsMenu.SavedNotice(SettingsField.ShellCommandPolicy, new AppSettingsData { ShellCommandPolicy = "ask" }, _settings.ProfileDirectory) + "\n", output);   // as a notice: the completion's note says "Shell policy: off, ask or yolo"
        Assert.DoesNotContain(SettingsMenu.YoloConfirmQuestion, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// <c>/shell policy yolo</c> asks <see cref="SettingsMenu.YoloConfirmQuestion"/> first (2026-12-01, the row's question): No keeps ask and says
    /// unchanged; yes saves yolo.
    /// </summary>
    [Fact]
    public async Task ShellPolicyYolo_AsksFirst_NoKeepsIt_YesSaves()
    {
        ShellPaneFixture();
        bool keptAfterNo = false;
        StepsWhenIdle(
            Line("/shell policy yolo"),
            Key(Keys.Escape),                                      // No: nothing saved
            input => { keptAfterNo = _settings.Current.ShellCommandPolicy == "ask"; PushLine(input, "/shell policy yolo"); },
            input => input.Push(Keys.Char('y'), Keys.Enter),       // yes: saved
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(keptAfterNo, "the No kept ask");
        Assert.Equal("yolo", _settings.Current.ShellCommandPolicy);
        Assert.True(output.Split(Titled(SettingsMenu.YoloConfirmQuestion)).Length - 1 >= 2, output);   // asked both times
        Assert.DoesNotContain("  · " + SettingsMenu.UnchangedNotice, output);
        string saved = "  · " + SettingsMenu.SavedNotice(SettingsField.ShellCommandPolicy, new AppSettingsData { ShellCommandPolicy = "yolo" }, _settings.ProfileDirectory) + "\n";
        Assert.Equal(output.IndexOf(saved, StringComparison.Ordinal), output.LastIndexOf(saved, StringComparison.Ordinal));   // saved once
        Assert.Empty(_chat.Requests);
    }

    /// <summary><c>/shell police off</c> asks <see cref="SettingsMenu.PoliceOffConfirmQuestion"/> first (2026-12-01): No keeps the police on.</summary>
    [Fact]
    public async Task ShellPoliceOff_AsksFirst_NoKeepsThePoliceOn()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/shell police off"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(Titled(SettingsMenu.PoliceOffConfirmQuestion), output);
        Assert.True(_settings.Current.ShellPolice);
        Assert.DoesNotContain("  · " + SettingsMenu.UnchangedNotice, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary><c>/shell police off</c> with a yes (2026-12-01): saved, the row's notice said.</summary>
    [Fact]
    public async Task ShellPoliceOff_AYesSaves()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/shell police off"), input => input.Push(Keys.Char('y'), Keys.Enter), Line("/exit"));

        string output = await RunAsync();

        Assert.False(_settings.Current.ShellPolice);
        Assert.Contains("  · " + SettingsMenu.SavedNotice(SettingsField.ShellPolice, new AppSettingsData { ShellPolice = false }, _settings.ProfileDirectory) + "\n", output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// A value the setting already has (2026-12-01): <c>/shell police on</c> with the police on says <see cref="ShellText.AlreadyNotice"/> and saves
    /// nothing, as does <c>/shell policy ask</c> under ask; neither asks.
    /// </summary>
    [Fact]
    public async Task ShellPoliceOn_WhenAlreadyOn_SaysSo_AndSavesNothing()
    {
        ShellPaneFixture();
        int saves = 0;
        void Count(AppSettingsData _) => saves++;
        StepsWhenIdle(
            input => { _settings.Changed += Count; PushLine(input, "/shell police on"); },   // counted from the idle line on: the start's own saves aside
            Line("/shell policy ask"),
            input => { _settings.Changed -= Count; PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains("  · " + ShellText.AlreadyNotice(SettingsMenu.FieldName(SettingsField.ShellPolice), ShellText.PolicePatrol), output);   // "on" taken as patrol (2026-12-02)
        Assert.Contains("  · " + ShellText.AlreadyNotice(SettingsMenu.FieldName(SettingsField.ShellCommandPolicy), "ask"), output);
        Assert.Equal("Shell › Police: already patrol", ShellText.AlreadyNotice("Shell › Police", "patrol"));   // "is already on." until 2026-12-02
        Assert.DoesNotContain("  · " + SettingsMenu.SavedNotice(SettingsField.ShellPolice, new AppSettingsData { ShellPolice = true }, _settings.ProfileDirectory) + "\n", output);   // as a notice: the completion's note says the same words
        Assert.DoesNotContain(SettingsMenu.PoliceOffConfirmQuestion, output);
        Assert.Equal(0, saves);
        Assert.True(_settings.Current.ShellPolice);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Isolation already set says it in its own words (2026-12-05, a review finding): "already unisolated", never "already off".</summary>
    [Fact]
    public async Task ShellIsolation_WhenAlreadySet_SaysItInItsOwnWords()
    {
        ShellPaneFixture();
        StepsWhenIdle(
            Line("/shell isolation off"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("  · " + ShellText.AlreadyNotice(SettingsMenu.FieldName(SettingsField.ShellIsolation), ShellText.IsolationState(false)), output);
        Assert.DoesNotContain("already off", output, StringComparison.Ordinal);
        Assert.Equal("Shell › Isolation: already unisolated", ShellText.AlreadyNotice("Shell › Isolation", ShellText.IsolationState(false)));
    }

    /// <summary>
    /// <c>/shell isolation network &lt;word&gt;</c> (2026-12-09, Item #1, the user's ask): saved through the row's step with its notice, nothing asked;
    /// the same word again says so in the glyph's words and saves nothing; a hand-edited word is replaced; bare lands on the row. A system with
    /// no isolation says so and saves nothing.
    /// </summary>
    [Fact]
    public async Task ShellIsolationNetwork_Saves_SaysAlready_ReplacesAHandEditedWord_AndLands()
    {
        ShellPaneFixture();
        _settings.Update(d => d.ShellIsolationNetwork = "Wifi");   // a hand-edited word, read as none
        StepsWhenIdle(
            Line("/shell isolation network none"),
            Line("/shell isolation network internet"),
            Line("/shell isolation network INTERNET"),
            Line("/shell isolation network"),
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        if (!ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            Assert.Equal("Wifi", _settings.Current.ShellIsolationNetwork);
            Assert.Contains(ShellText.IsolationNoBackendNotice, output);
            return;
        }

        Assert.Equal("internet", _settings.Current.ShellIsolationNetwork);
        Assert.Contains("  · " + SettingsMenu.SavedNotice(SettingsField.ShellIsolationNetwork, new AppSettingsData { ShellIsolationNetwork = "none" }, _settings.ProfileDirectory) + "\n", output);
        Assert.Contains("  · " + SettingsMenu.SavedNotice(SettingsField.ShellIsolationNetwork, new AppSettingsData { ShellIsolationNetwork = "internet" }, _settings.ProfileDirectory) + "\n", output);
        Assert.Contains("  · " + ShellText.AlreadyNotice(SettingsMenu.FieldName(SettingsField.ShellIsolationNetwork), "🌍 internet"), output);
        Assert.Contains("▸ Isolation network", output);   // the bare form's landing
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// <c>/shell police &lt;name&gt; on|off</c> (2026-12-04, the user's pick): sets one jurisdiction without a question, the notice naming
    /// what's off; again says it's already so; with the police off it still saves and says nothing is checked; <c>paths</c> refuses.
    /// </summary>
    [Fact]
    public async Task ShellPoliceJurisdiction_SetsOne_SaysAlready_AndNotesThePoliceOff()
    {
        ShellPaneFixture();
        StepsWhenIdle(
            Line("/shell police databases off"),
            Line("/shell police databases off"),
            Line("/shell police paths off"),
            input => { _settings.Update(d => d.ShellPolice = false); PushLine(input, "/shell police admin off"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.False(_settings.Current.ShellPoliceDatabases);
        Assert.False(_settings.Current.ShellPoliceAdmin);
        Assert.True(_settings.Current.ShellPoliceStrings);
        Assert.Contains("  · Police jurisdiction: 4 of 5 (databases off)\n", output);
        Assert.Contains("  · " + ShellText.AlreadyNotice(ShellText.JurisdictionSetting("databases"), "off"), output);
        Assert.Equal("Shell police databases: already off", ShellText.AlreadyNotice(ShellText.JurisdictionSetting("databases"), "off"));
        Assert.Contains(ShellText.PoliceAlwaysOn, output);
        Assert.Contains("  · Police jurisdiction: 3 of 5 (databases, admin off)\n", output);
        Assert.Contains("  · " + ShellText.JurisdictionPoliceOffNotice, output);
        Assert.Equal(1, Occurrences(output, ShellText.JurisdictionPoliceOffNotice));   // only the save with the police off
        Assert.DoesNotContain(SettingsMenu.PoliceOffConfirmQuestion, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// A setting a flag or variable overrides this launch (2026-12-01): <c>/shell policy off</c> still saves, then warns with the override's
    /// notice, as the row does.
    /// </summary>
    [Fact]
    public async Task ShellPolicy_Overridden_SavesAndWarns()
    {
        ShellPaneFixture();
        const string by = "NEONSIDEKICK_SHELL_COMMAND_POLICY";
        _overriddenBy = field => field == SettingsField.ShellCommandPolicy ? by : null;
        StepsWhenIdle(Line("/shell policy off"), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("off", _settings.Current.ShellCommandPolicy);
        int saved = output.IndexOf("  · " + SettingsMenu.SavedNotice(SettingsField.ShellCommandPolicy, new AppSettingsData { ShellCommandPolicy = "off" }, _settings.ProfileDirectory) + "\n", StringComparison.Ordinal);
        int warned = output.IndexOf(SettingsMenu.OverrideNotice(by), StringComparison.Ordinal);
        Assert.True(saved > 0 && warned > saved, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// <c>/shell isolation on</c> (2026-12-01): saved, with <see cref="ShellText.IsolationGrantsNotice"/> said once; a system with no isolation
    /// says there is none and saves nothing, and a Mac saves it with no notice (Seatbelt grants nothing). The screen here has no container, so turning it on grants nothing.
    /// </summary>
    [Fact]
    public async Task ShellIsolationOn_SavesAndShowsTheGrantsNoticeOnce_OrSaysThereIsNoIsolation()
    {
        ShellPaneFixture();
        StepsWhenIdle(Line("/shell isolation on"), Line("/exit"));

        string output = await RunAsync();

        if (ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            Assert.True(_settings.Current.ShellIsolation);
            Assert.Contains("  · " + SettingsMenu.SavedNotice(SettingsField.ShellIsolation, new AppSettingsData { ShellIsolation = true }, _settings.ProfileDirectory) + "\n", output);   // the completion's note says "Shell isolation: on, off or purge"
            if (ShellHost.Here.Windows)
            {
                int notice = output.IndexOf(ShellText.IsolationGrantsNotice, StringComparison.Ordinal);
                Assert.True(notice > 0, output);
                Assert.Equal(notice, output.LastIndexOf(ShellText.IsolationGrantsNotice, StringComparison.Ordinal));
                Assert.Contains("  · " + NoticeGlyphs.Isolation + "Isolation adds", output, StringComparison.Ordinal);   // under its 🫧
            }
            else
            {
                Assert.DoesNotContain(ShellText.IsolationGrantsNotice, output);   // a Mac's Seatbelt grants nothing, so there is no notice (2026-12-15, the Mac pass)
            }
        }
        else
        {
            Assert.False(_settings.Current.ShellIsolation);
            Assert.Contains("  ✗ " + ShellText.PurgeNoBackendNotice, output);
            Assert.DoesNotContain(ShellText.IsolationGrantsNotice, output);
        }

        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Isolation's notices wear its 🫧 (2026-12-11, the user's ask; a shield until 2026-12-23): a container's notice, queued from another thread, prints as
    /// <c>· 🫧 …</c>; the admin drop, through the same queue, stays bare.
    /// </summary>
    [Fact]
    public async Task IsolationsNotices_WearItsGlyph_TheAdminDropStaysBare()
    {
        _console.Profile.Width = 400;
        _settings.Update(d => d.TtsOutput = false);
        StepsWhenIdle(
            _ =>
            {
                _running!.QueueIsolationNotice(ShellText.IsolationReadFolderMissing(@"D:\Tools\bin"));
                _running.QueueShellNotice(ShellText.AdminDroppedNote);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("  · " + NoticeGlyphs.Isolation + ShellText.IsolationReadFolderMissing(@"D:\Tools\bin"), output, StringComparison.Ordinal);
        Assert.Contains("  · " + ShellText.AdminDroppedNote, output, StringComparison.Ordinal);
    }

    /// <summary>A word a setting form doesn't take (2026-12-01) is that form's usage error, nothing saved; a bare <c>check</c> is its own.</summary>
    [Fact]
    public async Task Shell_AWrongWord_PrintsItsFormsUsage()
    {
        _console.Profile.Width = 400;   // the usage on one row (isolation network's forms joined it, 2026-12-09)
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/shell policy maybe");
        PushLine("/shell police sometimes");
        PushLine("/shell isolation half");
        PushLine("/shell check");
        PushLine("/shell doctor now");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ShellText.PolicyUsage, output);
        Assert.Contains("  ✗ " + ShellText.PoliceUsage, output);
        Assert.Contains("  ✗ " + ShellText.IsolationUsage, output);
        Assert.Contains("  ✗ " + ShellText.CheckUsage, output);
        Assert.Contains("  ✗ " + ShellText.Usage, output);
        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);
        Assert.True(_settings.Current.ShellPolice);
        Assert.False(_settings.Current.ShellIsolation);
        Assert.Empty(_chat.Requests);
    }

    // ── the reports ──

    /// <summary>
    /// <c>/shell check git status</c> (2026-12-01): the heading carries the line and the outcome for the policy in force, the police line passes,
    /// and nothing is recorded: run twice under ask, it asks both times, and the allowed list stays empty.
    /// </summary>
    [Theory]
    [InlineData("ask", ShellText.OutcomeAsks)]
    [InlineData("yolo", ShellText.OutcomeRuns)]
    [InlineData("off", ShellText.OutcomeRefused)]
    public async Task ShellCheck_PrintsAReport_WhoseHeadingCarriesTheOutcome_AndRecordsNothing(string policy, string outcome)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = policy; d.ShellCommandAllowed = []; });
        PushLine("/shell check git status");
        PushLine("/shell check git status");
        PushLine("/exit");

        string output = await RunAsync();

        string? heading = ShellHeadingRow(output, ShellText.CheckTitle);
        Assert.NotNull(heading);
        Assert.Contains("git status", heading, StringComparison.Ordinal);
        Assert.EndsWith(outcome, heading, StringComparison.Ordinal);
        Assert.Equal(2, output.Split('\n').Count(row => row.StartsWith(ShellText.CheckTitle, StringComparison.Ordinal) && row.TrimEnd().EndsWith(outcome, StringComparison.Ordinal)));
        Assert.Contains(ShellText.CheckPoliceOk, output);
        Assert.Contains(policy switch { "yolo" => ShellText.CheckPolicyYolo, "off" => ShellText.CheckPolicyOff, _ => "ask: \"git" }, output);
        Assert.Empty(_settings.Current.ShellCommandAllowed);
        Assert.Equal(policy, _settings.Current.ShellCommandPolicy);
        Assert.Empty(_chat.Requests);
    }

    /// <summary><c>/shell check --bg x</c> (2026-12-01): a dry run sends nothing to the background, so <see cref="ShellText.CheckNoBackground"/> and no report.</summary>
    [Fact]
    public async Task ShellCheck_WithBg_IsAnError_AndNoReport()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/shell check --bg x");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ShellText.CheckNoBackground, output);
        Assert.Null(ShellHeadingRow(output, ShellText.CheckTitle));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Core › Shell's keys (2026-12-02, the user's ask): on the Shell tab <c>d</c> closes the pane and runs <c>/shell doctor</c> as typed, and <c>e</c>
    /// <c>/shell env</c>; the tab's hint names both.
    /// </summary>
    [Fact]
    public async Task TheShellTab_DRunsTheDoctor_ERunsEnv()
    {
        // The policy off keeps it hermetic (2026-12-03): with isolation off the doctor now starts this machine's tools as you.
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "off"; });
        _console.Profile.Height = 60;
        _console.Profile.Width = 200;
        _geometry = new ScreenGeometry(() => null, () => 100);
        StepsWhenIdle(Line("/shell"), Key(Keys.Char(ToolsText.ShellDoctorKey)), Line("/shell"), Key(Keys.Char(ToolsText.ShellEnvKey)), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ToolsText.ShellTabKeys, output, StringComparison.Ordinal);
        Assert.NotNull(ShellHeadingRow(output, ShellText.DoctorTitle));
        Assert.Contains("NoDefaultCurrentDirectoryInExePath", output, StringComparison.Ordinal);   // the env report's rows (its heading row is redrawn away here)
        Assert.Contains(ShellText.SetLabel, output, StringComparison.Ordinal);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>The keys are the Shell menu's alone: on another Core menu <c>d</c> runs nothing.</summary>
    [Fact]
    public void TheShellKeys_AreTiedToTheShellMenu()
    {
        var buttons = ToolsMenu.ShellButtons();
        int menu = ToolsText.MenuIndex(ToolsText.ShellTabTitle);
        int tab = ToolsText.TabOfMenu(menu);
        int shellSub = ToolsText.ShownMenus(tab).ToList().IndexOf(menu);
        int otherSub = shellSub == 0 ? 1 : 0;

        Assert.Equal(0, MenuPane.ButtonFor(buttons, ToolsText.ShellDoctorKey, tab, shellSub));
        Assert.Equal(1, MenuPane.ButtonFor(buttons, ToolsText.ShellEnvKey, tab, shellSub));
        Assert.Null(MenuPane.ButtonFor(buttons, ToolsText.ShellDoctorKey, tab, otherSub));
        Assert.Null(MenuPane.ButtonFor(buttons, ToolsText.ShellDoctorKey, tab + 1, 0));
        Assert.Equal(["/shell doctor", "/shell env", "/comfy doctor"], ToolsMenu.ButtonLines);

        // Apps › ComfyUI's d (2026-12-13): its own tab and sub-tab, the third line.
        var comfy = (IReadOnlyList<MenuButton>)[.. buttons, .. ToolsMenu.ComfyButtons()];
        int comfyMenu = ToolsText.MenuIndex(ToolsText.ComfyTabTitle);
        int comfyTab = ToolsText.TabOfMenu(comfyMenu);
        int comfySub = ToolsText.ShownMenus(comfyTab).ToList().IndexOf(comfyMenu);
        Assert.Equal(2, MenuPane.ButtonFor(comfy, ToolsText.ComfyDoctorKey, comfyTab, comfySub));
        Assert.Equal(0, MenuPane.ButtonFor(comfy, ToolsText.ShellDoctorKey, tab, shellSub));
    }

    /// <summary><c>/shell env</c> (2026-12-01): its heading, then the variables every shell child gets, <c>NoDefaultCurrentDirectoryInExePath</c> among them.</summary>
    [Fact]
    public async Task ShellEnv_PrintsTheOverrides()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/shell env");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.NotNull(ShellHeadingRow(output, ShellText.EnvTitle));
        Assert.Contains("NoDefaultCurrentDirectoryInExePath", output);
        Assert.Contains(ShellText.SetLabel, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// <c>/shell doctor</c> with the policy off (2026-12-01): its heading says isolation is off, and the probes are skipped as no shell command runs
    /// (<see cref="ShellText.DoctorProbesPolicyOff"/>), or for want of a backend. Isolation stays off, so nothing is spawned.
    /// </summary>
    [Fact]
    public async Task ShellDoctor_PolicyOff_SkipsTheProbes()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "off"; });
        PushLine("/shell doctor");
        PushLine("/exit");

        string output = await RunAsync();

        var now = _settings.Current;
        string police = ShellText.DoctorPolice(now.ShellPolice, now.ShellPoliceWatch, ShellHost.Here.Backends.HasFlag(ShellBackends.Watch),
            [.. Enum.GetValues<PoliceJurisdiction>().Where(which => ShellPoliceChecks.Covers(now, which))]);
        string? heading = ShellHeadingRow(output, ShellText.DoctorTitle);
        Assert.NotNull(heading);
        Assert.DoesNotContain(ShellText.IsolationOffGlyph, heading, StringComparison.Ordinal);   // out of the heading since 2026-12-04
        Assert.Contains(ShellText.IsolationLabel(false), output, StringComparison.Ordinal);
        Assert.Contains("🦋 Unisolated  " + police, output, StringComparison.Ordinal);   // the body's first row
        Assert.Contains(ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation) ? ShellText.DoctorProbesPolicyOff : ShellText.DoctorProbesNoBackend, output);
        Assert.False(_settings.Current.ShellIsolation);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// The doctor's blank lines are the screen's alone (2026-12-02): the page's feed gets no empty entry, the status block's blank and the
    /// checklist's gaps included, while the screen shows them.
    /// </summary>
    [Fact]
    public async Task ShellDoctor_TheBlanks_NeverReachThePagesFeed()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "off"; });
        PushLine("/shell doctor");
        PushLine("/exit");

        await RunAsync();

        var entries = Web.Feed.Snapshot(m => m);
        var report = entries.SkipWhile(e => !e.Text.Contains("Shell doctor", StringComparison.Ordinal)).ToList();   // the report's own, from its heading
        Assert.Contains(report, e => e.Text.Contains(ShellText.InsideLabel, StringComparison.Ordinal));
        Assert.DoesNotContain(report, e => e.Text.Length == 0);
    }

    // ── /shell isolation readfolders <folder> (2026-12-03, plan we-re-going-to-start-reactive-taco item #2: what the doctor's + note runs; under isolation since 2026-12-20) ──

    /// <summary>
    /// <c>/shell readfolders "&lt;folder&gt;"</c> with a yes: the folder unquoted and saved with the list's notice, then the doctor runs again; with a
    /// no, kept and no report; a folder already listed says so with no report. Where this system has isolation (a Windows backend).
    /// </summary>
    [WindowsFact]
    public async Task ShellReadFolders_AYesAdds_AndRunsTheDoctor_ANoKeeps_ADuplicateSaysSo()
    {
        if (!ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            return;
        }

        var added = Directory.CreateTempSubdirectory("neon-read add-");
        var refused = Directory.CreateTempSubdirectory("neon-read-no-");
        try
        {
            ShellPaneFixture();
            _console.Profile.Width = 240;
            _settings.Update(d => d.ShellCommandPolicy = "off");   // the doctor's probes skipped: nothing spawned
            string kept = Path.Combine(_dir, "kept");
            _settings.Update(d => d.ShellIsolationReadFolders = [kept]);
            StepsWhenIdle(
                Line(ShellText.ReadFoldersLine(added.FullName)),
                input => input.Push(Keys.Char('y'), Keys.Enter),
                Line("/shell isolation readfolders " + refused.FullName),
                Key(Keys.Escape),
                Line("/shell isolation readfolders " + kept),
                input => input.Push(Keys.Char('y'), Keys.Enter),
                Line("/exit"));

            string output = await RunAsync();

            Assert.Equal([kept, added.FullName], _settings.Current.ShellIsolationReadFolders);
            Assert.Contains(SettingsMenu.AddReadFolderQuestion(added.FullName), output);
            int notice = output.IndexOf(SettingsMenu.ReadFolderAddedNotice(added.FullName), StringComparison.Ordinal);
            Assert.True(notice > 0, output);
            Assert.True(output.IndexOf(ShellText.DoctorTitle, StringComparison.Ordinal) > notice);   // the rerun after the add (the pane's close redraws it later)
            Assert.Contains("  · " + ChatScreen.KeptNotice, output);
            Assert.Contains(SettingsMenu.ReadFolderDuplicateNotice(kept), output);
            Assert.Empty(_chat.Requests);
        }
        finally
        {
            added.Delete();
            refused.Delete();
        }
    }

    /// <summary>
    /// A click on a line's row action at the idle line (the doctor's <c>+</c> note) runs its line as a typed command: here the add's yes/no, an
    /// Esc keeping the list; where the list isn't used, the notice that says so. Nothing is sent.
    /// </summary>
    [Fact]
    public async Task AClickOnARowAction_RunsItsLine_AsATypedCommand()
    {
        ShellPaneFixture();
        PaneOf40Rows();
        _console.Profile.Width = 200;
        string folder = Path.Combine(_dir, "tools");
        int row = -1;
        StepsWhenIdle(
            input =>
            {
                var pane = _running!.PaneForTests;
                pane.Write(new WidthMarkup(_ => "    └ + " + ShellText.DoctorNeedsFolder));
                pane.MarkLastLineRowAction(ShellText.ReadFoldersLine(folder));
                row = Enumerable.Range(50, 50).First(y => pane.TryHitRowAction(6, y, out _));
                input.PushClick(10, row);
            },
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(row > 0);
        bool listUsed = OperatingSystem.IsWindows() && ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation);
        Assert.Contains(listUsed ? SettingsMenu.AddReadFolderQuestion(folder)
            : ShellHost.Here.Windows ? ShellText.IsolationNoBackendNotice : ShellText.ReadFoldersMacNotice, output);
        Assert.Empty(_settings.Current.ShellIsolationReadFolders);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Bare <c>/shell isolation readfolders</c> (under isolation since 2026-12-20) lands on <i>Shell › Isolation read folders</i>' row where the list is used (Windows, with a backend).</summary>
    [WindowsFact]
    public async Task ShellReadFolders_Bare_LandsOnItsRow()
    {
        if (!ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            return;
        }

        ShellPaneFixture();
        _console.Profile.Width = 200;
        StepsWhenIdle(Line("/shell isolation readfolders"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("\n▸ " + SettingsMenu.FieldName(SettingsField.ShellIsolationReadFolders), output);
        Assert.Empty(_settings.Current.ShellIsolationReadFolders);
    }

    // ── under a reply ──

    /// <summary>
    /// <c>/shell policy off</c> typed under a reply (2026-12-01) is a quick act: saved while the reply streams, the reply running on to its end, and
    /// no "runs when the reply ends" notice.
    /// </summary>
    [Fact]
    public async Task MidTurn_ShellPolicyOff_AppliesAtOnce_AndTheReplyRunsOn()
    {
        bool savedUnderTheReply = false;
        MidTurnHeldFixture(async _ =>
        {
            PushLine("/shell policy off");
            await UntilAsync(() => _settings.Current.ShellCommandPolicy == "off", CancellationToken.None);
            savedUnderTheReply = _settings.Current.ShellCommandPolicy == "off";
        });

        string output = await RunAsync();

        Assert.True(savedUnderTheReply, "saved while the reply streamed");
        Assert.Single(_chat.Requests);
        Assert.Contains("three.", output);
        Assert.Equal("off", _settings.Current.ShellCommandPolicy);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/shell"), output);
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Shell, "policy off"));
    }

    /// <summary>
    /// <c>/shell doctor</c> typed under a reply (2026-12-01) waits for its end: the deferred notice under the reply, the report after its last
    /// words, nothing sent for it.
    /// </summary>
    [Fact]
    public async Task MidTurn_ShellDoctor_WaitsForTheReplysEnd()
    {
        _settings.Update(d => d.ShellCommandPolicy = "off");   // hermetic (2026-12-03): with isolation off the doctor starts this machine's tools as you
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/shell doctor");
            }
        });

        string output = await RunAsync();

        int deferred = output.IndexOf(ChatScreen.MidTurnDeferredNotice("/shell"), StringComparison.Ordinal);
        int end = output.IndexOf("three.", StringComparison.Ordinal);
        int report = output.IndexOf(ShellText.DoctorTitle, StringComparison.Ordinal);
        Assert.True(deferred > 0, output);
        Assert.True(end > 0 && report > end, output);
        Assert.Single(_chat.Requests);
    }

    /// <summary>
    /// The mid-turn classes (2026-12-01, the user's picks): the landings and the forms that ask on the watcher; policy and police set and a usage
    /// error at once; the reports, the purge and isolation on|off after the reply. Pure.
    /// </summary>
    [Theory]
    [InlineData("", MidTurnClass.Pane)]
    [InlineData("policy", MidTurnClass.Pane)]
    [InlineData("isolation", MidTurnClass.Pane)]
    [InlineData("policy yolo", MidTurnClass.Pane)]
    [InlineData("police off", MidTurnClass.Pane)]
    [InlineData("policy ask", MidTurnClass.Quick)]
    [InlineData("police on", MidTurnClass.Quick)]
    [InlineData("police databases off", MidTurnClass.Quick)]     // 2026-12-04: saved at once, as police <mode>
    [InlineData("doctor --try", MidTurnClass.Deferred)]          // 2026-12-04: its /cmd at the idle line
    [InlineData("bogus", MidTurnClass.Quick)]
    [InlineData("doctor", MidTurnClass.Deferred)]
    [InlineData("check git status", MidTurnClass.Deferred)]
    [InlineData("env", MidTurnClass.Deferred)]
    [InlineData("isolation on", MidTurnClass.Deferred)]
    [InlineData("isolation network both", MidTurnClass.Deferred)]   // 2026-12-09 (Item #1): running isolated commands keep their grants
    [InlineData("isolation network", MidTurnClass.Pane)]
    [InlineData("isolation network custom", MidTurnClass.Deferred)]   // 2026-12-24
    [InlineData("isolation hosts", MidTurnClass.Pane)]
    [InlineData("isolation off", MidTurnClass.Deferred)]
    [InlineData("isolation purge", MidTurnClass.Deferred)]
    [InlineData("isolation readfolders", MidTurnClass.Pane)]      // 2026-12-03, item #2: the landing as isolation's (under it since 2026-12-20)
    [InlineData(@"isolation readfolders C:\X", MidTurnClass.Deferred)]   // its yes/no at the idle line
    public void MidTurnPolicy_ClassesEachShellForm(string args, MidTurnClass expected) =>
        Assert.Equal(expected, ChatScreen.MidTurnPolicy(SlashCommand.Shell, args));

    // ── completion ──

    /// <summary>
    /// <see cref="ChatScreen.ShellChoices"/> (2026-12-01): the subwords with their notes, a setting form's values, <c>isolation purge</c> only where a
    /// container can exist, <c>check</c> with <c>/cmd</c>'s <c>--shell</c> and never <c>--bg</c>, nothing past a value or after a report's word.
    /// </summary>
    [Fact]
    public void ShellChoices_OffersTheWords_TheValues_AndChecksShellOption()
    {
        var words = ChatScreen.ShellChoices("", purge: false, readFolders: true);
        Assert.Equal(ShellText.SubWords, words.Select(i => i.Text));
        Assert.DoesNotContain(ShellText.ReadFoldersWord, words.Select(i => i.Text));   // after isolation since 2026-12-20, never at the top
        Assert.Empty(ChatScreen.ShellChoices("rea", purge: false, readFolders: true));
        // isolation readfolders where read folders exist (2026-12-03; under isolation since 2026-12-20), noted as the word was; no values after it.
        Assert.Equal(["isolation on", "isolation off", "isolation readfolders", "isolation network", "isolation hosts"],   // hosts 2026-12-24, Windows' too
            ChatScreen.ShellChoices("isolation ", purge: false, readFolders: true).Select(i => i.Text));
        Assert.Equal(["isolation readfolders"], ChatScreen.ShellChoices("isolation rea", purge: false, readFolders: true).Select(i => i.Text));
        Assert.Equal(ShellText.DescribeValue(ShellText.IsolationWord, ShellText.ReadFoldersWord),
            ChatScreen.ShellChoices("isolation rea", purge: false, readFolders: true).Single().Note);
        Assert.Empty(ChatScreen.ShellChoices("isolation rea", purge: true, readFolders: false));   // a Mac, no backend
        Assert.Empty(ChatScreen.ShellChoices("isolation readfolders ", purge: false, readFolders: true));
        Assert.Equal(ShellText.DescribeWord(ShellText.PolicyWord), words.Single(i => i.Text == ShellText.PolicyWord).Note);
        Assert.Equal(["policy", "police"], ChatScreen.ShellChoices("po", purge: false).Select(i => i.Text));
        Assert.Empty(ChatScreen.ShellChoices("doctor", purge: false));   // the word whole: nothing left to offer

        Assert.Equal(["isolation on", "isolation off", "isolation network"], ChatScreen.ShellChoices("isolation ", purge: false, readFolders: false).Select(i => i.Text));
        Assert.Equal(["isolation on", "isolation off", "isolation network", "isolation purge"], ChatScreen.ShellChoices("isolation ", purge: true, readFolders: false).Select(i => i.Text));
        // isolation network's four words with their glyph notes (2026-12-09, Item #1).
        Assert.Equal(IsolationNetworks.NamesFor(OperatingSystem.IsWindows()).Select(name => "isolation network " + name),   // custom on Windows (2026-12-24)
            ChatScreen.ShellChoices("isolation network ", purge: false).Select(i => i.Text));
        Assert.Equal(["isolation network both"], ChatScreen.ShellChoices("isolation network b", purge: false).Select(i => i.Text));
        Assert.StartsWith("🌉 ", ChatScreen.ShellChoices("isolation network b", purge: false).Single().Note, StringComparison.Ordinal);
        Assert.Empty(ChatScreen.ShellChoices("isolation network both ", purge: false));
        Assert.Equal(["isolation purge"], ChatScreen.ShellChoices("isolation p", purge: true).Select(i => i.Text));
        Assert.Equal(ShellText.DescribeValue(ShellText.IsolationWord, ShellText.PurgeWord), ChatScreen.ShellChoices("isolation p", purge: true).Single().Note);
        Assert.Equal(["policy off", "policy ask", "policy yolo"], ChatScreen.ShellChoices("policy ", purge: false).Select(i => i.Text));
        Assert.Equal(["policy yolo"], ChatScreen.ShellChoices("POLICY y", purge: false).Select(i => i.Text.ToLowerInvariant()));
        // off, patrol, detective where it runs (2026-12-02), then the jurisdiction's three (2026-12-04)
        Assert.Equal(ShellText.PoliceModes(ShellBackends.Here.HasFlag(ShellBackends.Watch)).Concat(["strings", "project", "databases", "admin"]).Select(m => "police " + m),
            ChatScreen.ShellChoices("police ", purge: false).Select(i => i.Text));
        Assert.Equal(ShellText.DescribeValue(ShellText.PoliceWord, "databases"), ChatScreen.ShellChoices("police da", purge: false).Single().Note);
        Assert.Empty(ChatScreen.ShellChoices("policy ask x", purge: false));
        Assert.Equal(["doctor --try"], ChatScreen.ShellChoices("doctor ", purge: false).Select(i => i.Text));   // 2026-12-04
        Assert.Empty(ChatScreen.ShellPageChoices("doctor "));   // the page refuses --try
        Assert.Equal(["doctor"], ChatScreen.ShellPageChoices("doc").Select(i => i.Text));
        Assert.Empty(ChatScreen.ShellChoices("env ", purge: false));

        // police <name> offers on and off, noted as one check's, never "shell police disabled" (2026-12-04); paths and trusted aren't offered.
        var states = ChatScreen.ShellChoices("police databases ", purge: false);
        Assert.Equal(["police databases on", "police databases off"], states.Select(i => i.Text));
        Assert.Equal(ShellText.DescribeValue("databases", "off"), states[1].Note);
        Assert.NotEqual(ShellText.DescribePolice(ShellText.PoliceOff), states[1].Note);
        Assert.Equal(["police admin off"], ChatScreen.ShellChoices("police admin of", purge: false).Select(i => i.Text));
        Assert.Empty(ChatScreen.ShellChoices("police paths ", purge: false));
        Assert.Empty(ChatScreen.ShellChoices("police databases off x", purge: false));

        Assert.Equal(["check " + ShellText.CmdShellOption], ChatScreen.ShellChoices("check ", purge: false).Select(i => i.Text));
        Assert.Equal(ShellKinds.Names.Select(n => "check --shell " + n), ChatScreen.ShellChoices("check --shell ", purge: false).Select(i => i.Text));
        Assert.Empty(ChatScreen.ShellChoices("check --b", purge: false));
        Assert.DoesNotContain(ChatScreen.ShellChoices("check --bg ", purge: false), i => i.Text.Contains(ShellText.CmdBgOption, StringComparison.Ordinal));
    }

    // ── the doctor's copies (2026-12-01, plan purrfect-sleeping-plum item #5) ──

    /// <summary>The first row of the transcript (over the input row at 100) whose ⧉ copies a row's text: its glyph's cell and the text, or null.</summary>
    private (int X, int Y, string Text)? FindRowCopyGlyph()
    {
        var pane = _running!.PaneForTests;
        for (int y = 50; y <= 99; y++)
        {
            for (int x = 0; x < _console.Profile.Width; x++)
            {
                if (pane.TryHitCopyGlyph(x, y, out string text, out bool isRow) && isRow)
                {
                    return (x, y, text);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// <c>/shell doctor</c> on the screen: a row's ⧉ copies its full path and the hint row flashes it (cut to the row's room), and a right-click
    /// on the row's label copies it too; a right-click on the heading copies nothing.
    /// </summary>
    [Fact]
    public async Task ShellDoctor_ARowsGlyph_AndARightClick_CopyItsPath_AndFlashIt()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "off"; });
        PaneOf40Rows();
        (int X, int Y, string Text)? at = null;
        int room = 0;
        StepsWhenIdle(
            Line("/shell doctor"),
            input =>
            {
                at = FindRowCopyGlyph();
                room = _running!.PaneForTests.HintRoom;
                input.PushClick(at!.Value.X, at.Value.Y);
                input.PushClick(4, at.Value.Y, MouseButton.Right);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.NotNull(at);
        Assert.True(Path.IsPathRooted(at!.Value.Text) || at.Value.Text.StartsWith(ShellContainer.NamePrefix, StringComparison.Ordinal), at.Value.Text);
        Assert.Equal([ClipboardLines(at.Value.Text), ClipboardLines(at.Value.Text)], _copied);
        Assert.Contains(InputLine.CopiedTextFlash(at.Value.Text, room), output);
    }

    /// <summary>The last row whose click copies a folder other than the working one, a tool's: its value's last cell and what it copies, or null.</summary>
    private (int X, int Y, string Text)? FindToolRowsLastCell()
    {
        var pane = _running!.PaneForTests;
        string root = Path.TrimEndingDirectorySeparator(Path.Combine(_settings.ProfileDirectory, NeonSidekick.Files.WorkingDirectory.DefaultFolderName));
        for (int y = 99; y >= 50; y--)
        {
            for (int x = _console.Profile.Width - 1; x >= 0; x--)
            {
                if (pane.TryHitCopyGlyph(x, y, out string text, out bool isRow) && isRow && Directory.Exists(text)
                    && !string.Equals(Path.TrimEndingDirectorySeparator(text), root, StringComparison.OrdinalIgnoreCase))
                {
                    return (x, y, text);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// A click on a row's path does what its ⧉ does (2026-12-24, the user's ask), at the idle line and under a reply: a tool's row copies its folder,
    /// ready for <i>Isolation read folders</i>, not the program it shows.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShellDoctor_AClickOnAToolsPath_CopiesItsFolder_AsTheGlyphDoes(bool underAReply)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "off"; });
        PaneOf40Rows();
        (int X, int Y, string Text)? at = null;
        if (underAReply)
        {
            _chat.EnqueueText("Some ", "answer.");
            _chat.BeforeUpdate = async (i, _) =>
            {
                if (i == 1 && at is null && (at = FindToolRowsLastCell()) is { } cell)
                {
                    _scripted!.PushClick(cell.X, cell.Y);
                    for (int tries = 0; tries < 500 && _scripted.IsAvailable; tries++)
                    {
                        await Task.Delay(10, CancellationToken.None);
                    }
                }
            };
            StepsWhenIdle(Line("/shell doctor"), Line("hi"), Line("/exit"));
        }
        else
        {
            StepsWhenIdle(
                Line("/shell doctor"),
                input =>
                {
                    at = FindToolRowsLastCell();
                    input.PushClick(at!.Value.X, at.Value.Y);
                },
                Line("/exit"));
        }

        await RunAsync();

        Assert.NotNull(at);
        Assert.Equal([ClipboardLines(at!.Value.Text)], _copied);
    }

    // ── custom (2026-12-24) ──

    /// <summary>
    /// <c>/shell isolation network custom</c> and <c>/shell isolation hosts</c>: on Windows the first saves and the second lands on its row, which says
    /// the hosts; a Mac says there's no such mode and saves nothing.
    /// </summary>
    [Fact]
    public async Task ShellIsolationCustom_SetsAndLands_WhereThereIsOne()
    {
        if (!ShellHost.Here.Backends.HasFlag(ShellBackends.Isolation))
        {
            return;
        }

        ShellPaneFixture();
        _console.Profile.Width = 200;
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.1:443 router"]);
        if (OperatingSystem.IsWindows())
        {
            StepsWhenIdle(Line("/shell isolation network custom"), Line("/shell isolation hosts"), Key(Keys.Escape), Line("/exit"));
        }
        else
        {
            StepsWhenIdle(Line("/shell isolation network custom"), Line("/shell isolation hosts"), Line("/exit"));
        }

        string output = await RunAsync();

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("custom", _settings.Current.ShellIsolationNetwork);
            Assert.Contains("\n▸ Isolation hosts             1 host · firewall state unreadable", output);   // no container in the fixture, so no reader
            Assert.Equal(ToolbarItems.IsolationNetwork, ChatScreen.ToolbarItemOf("🚦"));
        }
        else
        {
            Assert.Equal(IsolationNetworks.Default, _settings.Current.ShellIsolationNetwork);
            Assert.Equal(2, output.Split(ShellText.IsolationCustomNotHere).Length - 1);
        }
    }
}
