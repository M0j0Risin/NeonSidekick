using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Shell › Isolation hosts</c> (2026-12-24, the user's ask and mockup): the list <c>hosts</c> opens, added to, edited, removed from, with the
/// firewall's state over it and the button that copies the administrator's command. Since 2026-12-25 the internet beyond it too, its first row, and
/// the keys that set and remove the rules through the administrator prompt.
/// </summary>
public partial class SettingsMenuTests
{
    /// <summary>The menu with a firewall that says <paramref name="state"/>, and the lists its copy was asked for.</summary>
    private (SettingsMenu Menu, List<string> Copied) HostsMenu(Func<FirewallState> state)
    {
        _console.Profile.Width = 200;
        var (menu, _) = PaneMenu();
        var copied = new List<string>();
        menu.OwnAddresses = () => [IsolationHosts.Number(System.Net.IPAddress.Parse("192.168.1.10"))];
        menu.IsolationRules = (_, _) => state();
        menu.IsolationRulesCommand = (hosts, internet, _) => Task.FromResult<(string?, string?)>((string.Join(" ", hosts.Select(host => host.Target)) + (internet ? " + internet" : ""), null));
        menu.CopyIsolationRules = (command, _, _) => copied.Add(command!);
        return (menu, copied);
    }

    private static readonly string NoHostsKeys = SettingsMenu.HostsKeys(sets: false, removes: false, copies: false);

    [Fact]
    public async Task IsolationHosts_AddsAHost_ThenSaysTheRulesAreOut_AndCCopies()
    {
        var state = FirewallState.RulesDiffer;
        var (menu, copied) = HostsMenu(() => state);
        Push(Keys.Down, Keys.Enter);
        PushText("192.168.1.20:5432  Postgres on the NAS");
        Push(Keys.Enter, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["192.168.1.20:5432 Postgres on the NAS"], _settings.Current.ShellIsolationHosts);
        Assert.Equal(["192.168.1.20:5432"], copied);
        Assert.Contains(SettingsMenu.HostAddedNotice("192.168.1.20:5432"), Output);
        Assert.Contains(ShellText.HostsRulesTrouble(state), Output);
        Assert.Contains(ShellText.HostsCopyHint, Output);
        // An empty row between the title and the state (the user's screenshot, later that day).
        string[] drawn = Output.Split('\n');
        int at = Array.FindIndex(drawn, row => row.StartsWith(ShellText.HostsRulesTrouble(state), StringComparison.Ordinal));
        Assert.True(at >= 2);
        Assert.Equal("", drawn[at - 1].Trim());
        Assert.Contains(SettingsMenu.HostsCopyButton, drawn[at - 2]);
        Assert.Contains(SettingsMenu.HostsCopyButton, Output);
        Assert.Contains(SettingsMenu.HostsKeys(false, false, true), Output);
        Assert.Contains("▸ 192.168.1.20:5432           Postgres on the NAS", Output);
        Assert.Contains("isolated commands may connect to this address and port", Output);
        // The empty list it opened on: no state and no button.
        string first = Output[..Output.IndexOf("Postgres on", StringComparison.Ordinal)];
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, first);
        Assert.Contains(NoHostsKeys, first);
    }

    /// <summary>The folders' row says they are read only, once there are any (2026-12-24, the user's pick: "read" left its name).</summary>
    [Fact]
    public void IsolationFolders_TheRow_SaysReadOnly()
    {
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        string Row(params string[] folders) => menu.PlainRow(SettingsField.ShellIsolationReadFolders, new AppSettingsData { ShellIsolationReadFolders = [.. folders] });

        Assert.Equal("Isolation folders: 2 folders · read only", Row(@"C:\A", @"C:\B"));
        Assert.Equal("Isolation folders: (none)", Row());
    }

    /// <summary>The ✓ in the doctor's green, the words plain; every other line of the page as it was (2026-12-24, the user's ask).</summary>
    [Fact]
    public void IsolationHosts_TheMatchMark_IsGreen()
    {
        string Drawn(string row) => MenuPane.CaptionRowMarkup(new MenuPane.CaptionRow(row, false), null, ShellText.HostsMatchMark);

        Assert.Equal(Theme.StyleMarkup(Theme.GoodText, "✓") + " The firewall rules match this page.", Drawn(ShellText.HostsRulesMatch));
        Assert.Equal(ShellText.HostsRulesLeft(false), Drawn(ShellText.HostsRulesLeft(false)));
        Assert.Equal(ShellText.HostsRulesMatch, MenuPane.CaptionRowMarkup(new MenuPane.CaptionRow(ShellText.HostsRulesMatch, false), null));
    }

    /// <summary>What to type shows a range written out, and "Press a" goes while a host is typed, where it is a letter (2026-12-24, the user's screenshot).</summary>
    [Fact]
    public async Task IsolationHosts_TheSlot_ShowsARange_AndNoPressA()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, copied) = HostsMenu(() => FirewallState.RulesDiffer);
        Push(Keys.Down, Keys.Enter, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape, Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(copied);
        Assert.All(SettingsMenu.AddIsolationHostNote.Split('\n'), row => Assert.Contains(row, Output));
        Assert.All(SettingsMenu.AddIsolationHostNote.Split('\n').Skip(1), row => Assert.Null(IsolationHosts.Parse(row).Error));
        int slot = Output.IndexOf(SettingsMenu.EditKeys, StringComparison.Ordinal);
        int back = Output.LastIndexOf(SettingsMenu.HostsKeys(false, false, true), StringComparison.Ordinal);
        int typing = Output.LastIndexOf(ShellText.HostsRulesTrouble(FirewallState.RulesDiffer), slot, StringComparison.Ordinal);
        Assert.True(typing >= 0 && back > slot);
        Assert.DoesNotContain(ShellText.HostsCopyHint, Output[typing..slot]);
        Assert.Contains(ShellText.HostsCopyHint, Output[..typing]);   // the list it opened from
        Assert.Contains(ShellText.HostsCopyHint, Output[slot..back]);   // and back on it
    }

    /// <summary>
    /// 2026-12-25 (the review's #19): an address the router has since given to this PC can still have its note changed; a new entry
    /// on an own address is refused as before.
    /// </summary>
    [Fact]
    public async Task IsolationHosts_ANoteCanChange_WhenTheAddressIsNowThisPcs()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.10 NAS"]);
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        Push(Keys.Down, Keys.Down, Keys.Enter);
        PushText(" old");
        Push(Keys.Enter, Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["192.168.1.10 NAS old"], _settings.Current.ShellIsolationHosts);
        Assert.DoesNotContain(ShellText.HostOwn, Output);

        Push(Keys.Down, Keys.Enter);
        PushText("192.168.1.10:443");
        Push(Keys.Enter, Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));
        Assert.Contains(ShellText.HostOwn, Output);
    }

    [Fact]
    public async Task IsolationHosts_ReadsTheStateAgain_EachTimeTheListIsDrawn()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        int reads = 0;
        var (menu, _) = HostsMenu(() => ++reads == 1 ? FirewallState.RulesDiffer : FirewallState.Match);
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(2, reads);
        Assert.True(Output.IndexOf(ShellText.HostsRulesMatch, StringComparison.Ordinal) > Output.IndexOf(ShellText.HostsRulesTrouble(FirewallState.RulesDiffer), StringComparison.Ordinal));
    }

    /// <summary>
    /// Where nothing can ask an administrator there is only the copy (2026-12-25): the add command while the listed hosts' rules are out, old ones there or
    /// not, and over an emptied list the one that takes its old rules out; with none left the page says and offers nothing.
    /// </summary>
    [Fact]
    public async Task IsolationHosts_CCopies_TheAddCommand_ThenOverAnEmptyListTheRemoveCommand()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        string? removal = "remove them";
        var copied = new List<(string?, bool)>();
        menu.IsolationRulesRemoval = () => removal;
        menu.CopyIsolationRules = (command, _, removes) =>
        {
            copied.Add((command, removes));
            removal = removes ? null : removal;   // run by an administrator
        };
        Push(Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Char(SettingsMenu.HostsCopyKey), Keys.Down, Keys.Down, Keys.Delete, Keys.Down, Keys.Enter, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal([("192.168.1.20", false), ("remove them", true)], copied);
        Assert.Contains(ShellText.HostsRulesLeft(false), Output);
        Assert.Contains(ShellText.HostsCopyHint, Output);
        Assert.DoesNotContain(SettingsMenu.HostsSetButton, Output);
        Assert.DoesNotContain(SettingsMenu.HostsRemoveButton, Output);
        string last = Output[Output.LastIndexOf(NoHostsKeys, StringComparison.Ordinal)..];
        Assert.DoesNotContain(ShellText.HostsRulesLeft(false), last);
        Assert.True(Output.LastIndexOf(NoHostsKeys, StringComparison.Ordinal) > Output.LastIndexOf(SettingsMenu.HostsKeys(false, false, true), StringComparison.Ordinal));
    }

    /// <summary>The remove command isn't copied while a command still needs the rules (2026-12-25): once pasted, the page can't stop it.</summary>
    [Fact]
    public async Task IsolationHosts_TheRemoveCommand_IsNotCopiedWhileTheRulesAreInUse()
    {
        var (menu, copied) = HostsMenu(() => FirewallState.Match);
        menu.IsolationRulesRemoval = () => "remove them";
        menu.IsolationRulesInUse = () => ShellText.HostsRulesJobRunning;
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(copied);
        Assert.Contains(ShellText.HostsRulesInUse(ShellText.HostsRulesJobRunning), Output);
    }

    /// <summary>
    /// The title row offers only what the state needs (2026-12-28, the user's ask, from three screenshots): over rules that match, remove and copy, the
    /// copy the remove command; over any other state set and copy, the copy the add command, with remove between them while there are old rules.
    /// </summary>
    [Theory]
    [InlineData(FirewallState.Match, true, false, true, true, "remove them", true)]
    [InlineData(FirewallState.Match, false, false, false, false, null, false)]   // the remove command couldn't be read: nothing to offer
    [InlineData(FirewallState.RulesDiffer, true, true, true, true, "192.168.1.20", false)]
    [InlineData(FirewallState.RulesDiffer, false, true, false, true, "192.168.1.20", false)]
    [InlineData(FirewallState.Off, true, true, true, true, "192.168.1.20", false)]
    [InlineData(FirewallState.Off, false, true, false, true, "192.168.1.20", false)]
    [InlineData(FirewallState.Unreadable, true, true, true, true, "192.168.1.20", false)]
    public async Task IsolationHosts_TheTitleRow_OffersWhatTheStateNeeds(FirewallState state, bool there, bool sets, bool removes, bool copies, string? copied, bool copyRemoves)
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => state);
        var taken = new List<(string?, bool)>();
        menu.IsolationRulesRemoval = () => there ? "remove them" : null;
        menu.CopyIsolationRules = (command, _, removing) => taken.Add((command, removing));
        var ran = Runs(menu);
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        string[] buttons = [.. new[] { sets ? SettingsMenu.HostsSetButton : null, removes ? SettingsMenu.HostsRemoveButton : null, copies ? SettingsMenu.HostsCopyButton : null }.OfType<string>()];
        if (buttons.Length > 0)
        {
            Assert.Contains(" │ " + string.Join(" │ ", buttons), Output);
        }

        Assert.Equal(sets, Output.Contains(SettingsMenu.HostsSetButton, StringComparison.Ordinal));
        Assert.Equal(removes, Output.Contains(SettingsMenu.HostsRemoveButton, StringComparison.Ordinal));
        Assert.Equal(copies, Output.Contains(SettingsMenu.HostsCopyButton, StringComparison.Ordinal));
        Assert.Contains(SettingsMenu.HostsKeys(sets, removes, copies), Output);
        Assert.Equal(copied is null ? [] : new List<(string?, bool)> { (copied, copyRemoves) }, taken);
        Assert.Empty(ran);

        if (state == FirewallState.Match)
        {
            Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Escape);   // no such key there
            Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));
            Assert.Empty(ran);
        }
    }

    /// <summary>Over rules that match the copy is the remove command, so it waits for the commands that still need them (2026-12-28), as <c>r</c> does.</summary>
    [Fact]
    public async Task IsolationHosts_OverMatchingRules_TheRemoveCommand_WaitsForWhatUsesThem()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, copied) = HostsMenu(() => FirewallState.Match);
        menu.IsolationRulesRemoval = () => "remove them";
        menu.IsolationRulesInUse = () => ShellText.HostsRulesJobRunning;
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(copied);
        Assert.Contains(ShellText.HostsRulesInUse(ShellText.HostsRulesJobRunning), Output);
    }

    // ── Beyond this list (2026-12-25) ────────────────────────────────────────

    /// <summary>The first row flips at once and says so, its band what each state opens; nothing asks an administrator until <c>s</c>.</summary>
    [Fact]
    public async Task IsolationHosts_TheFirstRow_FlipsTheInternet()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        var ran = Runs(menu);
        Push(Keys.Delete, Keys.Enter, Keys.Escape);   // Del does nothing there

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.True(_settings.Current.ShellIsolationHostsInternet);
        Assert.Contains("▸ Beyond this list            🧱 blocked", Output);
        Assert.Contains("▸ Beyond this list            🌍 internet", Output);
        Assert.Contains("isolated commands reach the listed hosts and nothing else", Output);
        Assert.All(SettingsMenu.HostsBeyondNote(internet: true, listed: true).Split('\n'), row => Assert.Contains(row, Output));
        Assert.Contains("what they read from a listed host can be sent out", Output);
        Assert.Contains("Isolation hosts: beyond this list, 🌍 internet", Output);
        Assert.Empty(ran);

        Push(Keys.Enter, Keys.Escape);
        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));
        Assert.False(_settings.Current.ShellIsolationHostsInternet);
        Assert.Contains("Isolation hosts: beyond this list, 🧱 blocked", Output);
        Assert.Empty(ran);
    }

    /// <summary>The menu given a way to ask an administrator, and what it was asked to run: the line, and whether it removes.</summary>
    private static List<(string Command, bool Removes)> Runs(SettingsMenu menu, Func<bool, Task<ElevatedRun>>? answer = null)
    {
        var ran = new List<(string, bool)>();
        menu.RunIsolationRules = (command, removes) =>
        {
            ran.Add((command, removes));
            return answer?.Invoke(removes) ?? Task.FromResult(new ElevatedRun(ElevatedOutcome.Ran));
        };
        return ran;
    }

    /// <summary><c>s</c> sets the rules for the list and the switch, <c>r</c> takes them out, each run once; the page shows the rules as they are after.</summary>
    [Fact]
    public async Task IsolationHosts_SSetsTheRules_AndRRemovesThem()
    {
        _settings.Update(d =>
        {
            d.ShellIsolationHosts = ["192.168.1.20"];
            d.ShellIsolationHostsInternet = true;
        });
        bool there = false;
        var (menu, copied) = HostsMenu(() => there ? FirewallState.Match : FirewallState.RulesDiffer);
        menu.IsolationRulesRemoval = () => there ? "remove them" : null;
        var ran = Runs(menu, removes =>
        {
            there = !removes;
            return Task.FromResult(new ElevatedRun(ElevatedOutcome.Ran));
        });
        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal([("192.168.1.20 + internet", false), ("remove them", true)], ran);
        Assert.Empty(copied);
        Assert.Contains(SettingsMenu.HostsSetButton + " │ " + SettingsMenu.HostsCopyButton, Output);
        Assert.Contains(" │ " + SettingsMenu.HostsRemoveButton + " │ " + SettingsMenu.HostsCopyButton, Output);
        Assert.Contains(SettingsMenu.HostsKeys(true, false, true), Output);
        Assert.Contains(SettingsMenu.HostsKeys(false, true, true), Output);   // nothing to set once they match (2026-12-28)
        Assert.DoesNotContain(SettingsMenu.HostsKeys(true, true, true), Output);
        Assert.Contains(ShellText.HostsSetHint, Output);
        Assert.True(Output.LastIndexOf(ShellText.HostsSetHint, StringComparison.Ordinal) > Output.LastIndexOf(ShellText.HostsRulesMatch, StringComparison.Ordinal));
    }

    /// <summary>Over an emptied list <c>r</c> is what the page offers; its old rules can only block more, which matters with the internet on.</summary>
    [Fact]
    public async Task IsolationHosts_AnEmptyList_OffersToRemoveItsOldRules()
    {
        _settings.Update(d => d.ShellIsolationHostsInternet = true);
        var (menu, _) = HostsMenu(() => throw new InvalidOperationException("never read"));
        string? removal = "remove them";
        menu.IsolationRulesRemoval = () => removal;
        var ran = Runs(menu, _ =>
        {
            removal = null;
            return Task.FromResult(new ElevatedRun(ElevatedOutcome.Ran));
        });
        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal([("remove them", true)], ran);
        Assert.Contains("⚠️ The list is empty, but its old firewall rules are still there and may block the internet.", Output);
        Assert.Contains(ShellText.HostsRemoveHint, Output);
        Assert.Contains(SettingsMenu.HostsKeys(false, true, true), Output);
        Assert.DoesNotContain(ShellText.HostsRemoveHint, Output[Output.LastIndexOf(NoHostsKeys, StringComparison.Ordinal)..]);
    }

    public static TheoryData<ElevatedRun, string> PromptEnds() => new()
    {
        { new ElevatedRun(ElevatedOutcome.Declined), ShellText.HostsPromptDeclined },
        { new ElevatedRun(ElevatedOutcome.NotStarted, Reason: "no such file"), ShellText.HostsPromptNotStarted("no such file") },
        { new ElevatedRun(ElevatedOutcome.Ran, 1), ShellText.HostsPromptFailed(1) },
        { new ElevatedRun(ElevatedOutcome.Refused, Reason: ShellText.HostsRulesJobRunning), ShellText.HostsRulesInUse(ShellText.HostsRulesJobRunning) },
    };

    [Theory]
    [MemberData(nameof(PromptEnds))]
    public async Task IsolationHosts_APromptThatChangedNothing_SaysWhy(ElevatedRun end, string said)
    {
        _console.Profile.Width = 250;
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        _console.Profile.Width = 250;
        var ran = Runs(menu, _ => Task.FromResult(end));
        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Single(ran);
        Assert.Contains(said, Output);
    }

    [Fact]
    public async Task IsolationHosts_ACommandThatCantBeMade_AsksNoAdministrator()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        var ran = Runs(menu);
        menu.IsolationRulesCommand = (_, _, _) => Task.FromResult<(string?, string?)>((null, "the record is locked"));
        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(ran);
        Assert.Contains(ShellText.HostsCommandFailed("the record is locked"), Output);
    }

    /// <summary>
    /// Esc stops waiting and can't take the prompt back: the page says so, <c>s</c> goes back to that prompt instead of raising another, <c>r</c> is told
    /// it is open for the other thing (2026-12-26, the review's #11), and when it ends the page draws the rules again by itself.
    /// </summary>
    [Fact]
    public async Task IsolationHosts_EscStopsWaiting_AndThePromptStillCounts()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _, input) = ClickablePaneMenu(0);
        _console.Profile.Width = 200;
        input.DryTimeout = TimeSpan.FromSeconds(10);
        bool there = false;
        menu.IsolationRules = (_, _) => there ? FirewallState.Match : FirewallState.RulesDiffer;
        menu.IsolationRulesCommand = (_, _, _) => Task.FromResult<(string?, string?)>(("set them", null));
        menu.IsolationRulesRemoval = () => "remove them";
        var open = new TaskCompletionSource<ElevatedRun>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ran = Runs(menu, _ =>
        {
            menu.BusyGrace = TimeSpan.Zero;
            return open.Task;
        });
        int Count(string text) => Output.Split(text).Length - 1;
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step = 1;
                    input.Push(Keys.Char(SettingsMenu.HostsSetKey));
                    break;
                case 1 when Count(ShellText.HostsPromptWaitingKeys) >= 1:
                    step = 2;
                    input.Push(Keys.Escape);
                    break;
                case 2 when Count(ShellText.HostsPromptStillOpen(removes: false)) >= 1 && Output.LastIndexOf(ShellText.HostsSetHint, StringComparison.Ordinal) > Output.IndexOf(ShellText.HostsPromptWaitingKeys, StringComparison.Ordinal):
                    step = 3;
                    input.Push(Keys.Char(SettingsMenu.HostsRemoveKey));
                    input.Push(Keys.Char(SettingsMenu.HostsSetKey));
                    break;
                case 3 when Output.LastIndexOf(ShellText.HostsPromptWaitingKeys, StringComparison.Ordinal) > Output.LastIndexOf(ShellText.HostsSetHint, StringComparison.Ordinal):
                    step = 4;
                    input.Push(Keys.Escape);
                    break;
                case 4 when Output.LastIndexOf(ShellText.HostsSetHint, StringComparison.Ordinal) > Output.LastIndexOf(ShellText.HostsPromptWaitingKeys, StringComparison.Ordinal):
                    step = 5;
                    there = true;
                    open.SetResult(new ElevatedRun(ElevatedOutcome.Ran));
                    break;
                case 5 when Output.Contains(ShellText.HostsRulesMatch, StringComparison.Ordinal):
                    step = 6;
                    input.Push(Keys.Escape);
                    break;
            }
        };

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(6, step);
        Assert.Equal([("set them", false)], ran);
        Assert.Contains(ShellText.HostsPromptBusy(removes: false, earlierList: false, otherProfile: false), Output);
        Assert.Contains(ShellText.HostsPromptWaiting(removes: false), Output);
        Assert.DoesNotContain(SettingsMenu.BusyKeys + " ", Output);
    }

    /// <summary>
    /// 2026-12-26 (the review's #11): a key pressed while a prompt for something else is open is refused with what that prompt does, never taken as
    /// answered by it: <c>s</c> after an unanswered <c>r</c> waited on the removal and read as setting the rules.
    /// </summary>
    [Theory]
    [InlineData("removes")]
    [InlineData("earlier list")]
    [InlineData("another profile")]
    public async Task IsolationHosts_APromptOpenForSomethingElse_RefusesTheKey(string open)
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        _console.Profile.Width = 250;
        menu.IsolationRulesRemoval = () => "remove them";
        var prompt = new TaskCompletionSource<ElevatedRun>(TaskCreationOptions.RunContinuationsAsynchronously);
        var grace = menu.BusyGrace;
        var ran = Runs(menu, _ =>
        {
            menu.BusyGrace = TimeSpan.Zero;
            return prompt.Task;
        });
        bool removes = open == "removes";
        Push(Keys.Char(removes ? SettingsMenu.HostsRemoveKey : SettingsMenu.HostsSetKey), Keys.Escape, Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));
        Assert.Contains(ShellText.HostsPromptStillOpen(removes), Output);

        menu.BusyGrace = grace;
        switch (open)
        {
            case "earlier list":
                _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.21"]);
                break;
            case "another profile":
                Profiles.Create(_dir, "other", new AppSettingsData());
                await _settings.SwitchProfileAsync("other");
                _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
                break;
        }

        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Single(ran);
        Assert.Contains(ShellText.HostsPromptBusy(removes, open == "earlier list", open == "another profile"), Output);
        prompt.SetResult(new ElevatedRun(ElevatedOutcome.Declined));
    }

    /// <summary>A prompt that ended after its page closed has nothing to say the next time: the rules do.</summary>
    [Fact]
    public async Task IsolationHosts_APromptThatEndedElsewhere_IsNotReported()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        var open = new TaskCompletionSource<ElevatedRun>();
        var ran = Runs(menu, _ =>
        {
            menu.BusyGrace = TimeSpan.Zero;
            return open.Task;
        });
        Push(Keys.Char(SettingsMenu.HostsSetKey), Keys.Escape, Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));
        Assert.Contains(ShellText.HostsPromptStillOpen(removes: false), Output);
        open.SetResult(new ElevatedRun(ElevatedOutcome.Declined));

        menu.BusyGrace = TimeSpan.FromSeconds(5);
        Push(Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.DoesNotContain(ShellText.HostsPromptDeclined, Output);
        Assert.Single(ran);
    }

    /// <summary>One row put back to its default takes the switch with the list; with an empty list the switch alone marks the row changed.</summary>
    [Fact]
    public void IsolationHosts_TheRowsDefault_ClearsTheListAndTheSwitch()
    {
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        Assert.Equal("Isolation hosts: internet only", menu.PlainRow(SettingsField.ShellIsolationHosts, new AppSettingsData { ShellIsolationHostsInternet = true }));
        Assert.Equal("Isolation hosts: 1 host + internet", menu.PlainRow(SettingsField.ShellIsolationHosts, new AppSettingsData { ShellIsolationHosts = ["10.0.0.1"], ShellIsolationHostsInternet = true }));
        string dir = _settings.ProfileDirectory;
        Assert.False(SettingsMenu.IsChanged(SettingsField.ShellIsolationHosts, _settings.Current, dir));
        _settings.Update(d => d.ShellIsolationHostsInternet = true);
        Assert.True(SettingsMenu.IsChanged(SettingsField.ShellIsolationHosts, _settings.Current, dir));
        Assert.Equal(["ShellIsolationHostsInternet"], SettingsMenu.DefaultingProperties(SettingsField.ShellIsolationHosts, _settings.Current, dir).Select(p => p.Name));

        _settings.Update(d => d.ShellIsolationHosts = ["10.0.0.1"]);
        Assert.True(menu.ResetToDefault(SettingsField.ShellIsolationHosts));
        Assert.Empty(_settings.Current.ShellIsolationHosts);
        Assert.False(_settings.Current.ShellIsolationHostsInternet);
    }

    /// <summary>
    /// A firewall slower than the grace never holds the page (2026-12-24, the review's #1): it opens saying it is checking, with nothing to copy yet,
    /// and draws its own read's answer when it lands, without another.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IsolationHosts_ASlowFirewall_NeverHoldsThePage(bool fails)
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _, input) = ClickablePaneMenu(0);
        _console.Profile.Width = 200;
        input.DryTimeout = TimeSpan.FromSeconds(10);
        using var gate = new ManualResetEventSlim();
        int reads = 0;
        menu.BusyGrace = TimeSpan.Zero;
        menu.IsolationRulesCommand = (_, _, _) => Task.FromResult<(string?, string?)>(("x", null));
        menu.CopyIsolationRules = (_, _, _) => { };
        menu.IsolationRules = (_, _) =>
        {
            Interlocked.Increment(ref reads);
            gate.Wait(TimeSpan.FromSeconds(10));
            return fails ? throw new InvalidOperationException("no COM today") : FirewallState.RulesDiffer;
        };
        string landed = ShellText.HostsRulesTrouble(fails ? FirewallState.Unreadable : FirewallState.RulesDiffer);
        string? early = null;
        input.OnWait = () =>
        {
            if (Output.Contains(landed, StringComparison.Ordinal))
            {
                input.Push(Keys.Escape);
            }
            else if (early is null && Output.Contains(ShellText.HostsRulesChecking, StringComparison.Ordinal))
            {
                early = Output;
                gate.Set();
            }
        };

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.NotNull(early);
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, early);
        Assert.Contains(SettingsMenu.HostsCopyButton, Output);
        Assert.Equal(1, reads);
    }

    /// <summary>A copy that waits (another copy of the app holds the record) shows a page Esc cancels, and copies nothing (2026-12-24, the review's #5).</summary>
    [Fact]
    public async Task IsolationHosts_EscEndsASlowCopy_AndNothingIsCopied()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, copied) = HostsMenu(() => FirewallState.RulesDiffer);
        menu.IsolationRulesCommand = async (_, _, token) =>
        {
            menu.BusyGrace = TimeSpan.Zero;   // from here: the list itself had the answer within the grace
            await Task.Delay(Timeout.Infinite, token);
            return ("never", null);
        };
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape, Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(copied);
        Assert.Contains(ShellText.HostsCommandMaking, Output);
        Assert.Contains(SettingsMenu.BusyKeys, Output);
        Assert.Contains(ShellText.HostsCommandCanceled, Output);
    }

    /// <summary>Enter on a host edits it in place; its note can change alone, but the address and port of another entry can't be taken.</summary>
    [Fact]
    public async Task IsolationHosts_EditsANoteAlone_AndRefusesADuplicate()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20:443", "192.168.1.21"]);
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        Push(Keys.Down, Keys.Down, Keys.Enter);
        PushText(" NAS");
        Push(Keys.Enter);
        Push(Keys.Home, Keys.Down, Keys.Enter);
        PushText("192.168.1.21/32 again");
        Push(Keys.Enter, Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["192.168.1.20:443 NAS", "192.168.1.21"], _settings.Current.ShellIsolationHosts);
        Assert.Contains(SettingsMenu.HostChangedNotice("192.168.1.20:443"), Output);
        Assert.Contains(SettingsMenu.HostDuplicateNotice("192.168.1.21"), Output);
    }

    [Fact]
    public async Task IsolationHosts_RefusesWhatItCantOpen_SayingWhy()
    {
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        Push(Keys.Down);
        foreach (string typed in new[] { "nas.local:80", "8.8.8.8", "192.168.1.10" })
        {
            Push(Keys.Enter);
            PushText(typed);
            Push(Keys.Enter);
        }

        Push(Keys.Escape);
        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(_settings.Current.ShellIsolationHosts);
        Assert.Contains(SettingsMenu.HostRefusedNotice("nas.local:80", ShellText.HostNotAddress("nas.local")), Output);
        Assert.Contains(SettingsMenu.HostRefusedNotice("8.8.8.8", ShellText.HostNotLocal), Output);
        Assert.Contains(SettingsMenu.HostRefusedNotice("192.168.1.10", ShellText.HostOwn), Output);
    }

    [Fact]
    public async Task IsolationHosts_DelAsks_NoKeeps_YesRemoves()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20:443 NAS web page", "192.168.1.21"]);
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        Push(Keys.Down, Keys.Down, Keys.Delete, Keys.Enter);          // No is first
        Push(Keys.Delete, Keys.Down, Keys.Enter, Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["192.168.1.21"], _settings.Current.ShellIsolationHosts);
        Assert.Contains("Remove 192.168.1.20:443 (NAS web page)? Isolated commands can no longer reach it.", Output);
        Assert.Contains(ChatScreen.KeptNotice, Output);
        Assert.Contains(SettingsMenu.HostRemovedNotice("192.168.1.20:443"), Output);
    }

    /// <summary>A hand-edited entry stays, its footer and the state line saying why; no rules are read and nothing can be copied until it is fixed.</summary>
    [Fact]
    public async Task IsolationHosts_AnEntryThatCantBeRead_IsNamed_AndCanBeRemoved()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.21", "nas:80"]);
        var (menu, copied) = HostsMenu(() => throw new InvalidOperationException("never read"));
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

        await menu.EditIsolationHostsAsync(CancellationToken.None);

        Assert.Empty(copied);
        Assert.Contains(ShellText.HostsUnreadableLine(ShellText.HostUnreadable("nas:80", ShellText.HostNotAddress("nas"))), Output);
        Assert.Contains("▸ ⚠️ nas:80", Output);
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, Output);
    }

    /// <summary>The row says the rules' state only while <c>hosts</c> is saved and something is listed: in the other modes the list means nothing.</summary>
    [Fact]
    public void IsolationHosts_TheRow_SaysTheRulesOnlyUnderHosts()
    {
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        string Row(string network, params string[] hosts) =>
            menu.PlainRow(SettingsField.ShellIsolationHosts, new AppSettingsData { ShellIsolationNetwork = network, ShellIsolationHosts = [.. hosts] });

        Assert.Equal("Isolation hosts: 2 hosts", Row("lan", "10.0.0.1", "10.0.0.2"));
        Assert.Equal("Isolation hosts: (none)", Row("hosts"));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("Isolation hosts: 2 hosts · firewall rules out of date", Row("hosts", "10.0.0.1", "10.0.0.2"));
            Assert.Equal("Isolation hosts: 1 host · " + SettingsMenu.HostsUnreadableShort, Row("hosts", "nas"));
        }
    }
}
