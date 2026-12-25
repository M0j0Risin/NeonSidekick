using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Shell › Isolation hosts</c> (2026-12-24, the user's ask and mockup): the list <c>hosts</c> opens, added to, edited, removed from, with the
/// firewall's state over it and the button that copies the administrator's command.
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
        menu.IsolationRules = _ => state();
        menu.IsolationRulesCommand = (hosts, _) => Task.FromResult<(string?, string?)>((string.Join(" ", hosts.Select(host => host.Target)), null));
        menu.CopyIsolationRules = (command, _, _) => copied.Add(command!);
        return (menu, copied);
    }

    [Fact]
    public async Task IsolationHosts_AddsAHost_ThenSaysTheRulesAreOut_AndCCopies()
    {
        var state = FirewallState.RulesDiffer;
        var (menu, copied) = HostsMenu(() => state);
        Push(Keys.Enter);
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
        Assert.Contains(SettingsMenu.HostsCopyKeys, Output);
        Assert.Contains("▸ 192.168.1.20:5432           Postgres on the NAS", Output);
        Assert.Contains("isolated commands may connect to this address and port", Output);
        // The empty list it opened on: no state and no button.
        string first = Output[..Output.IndexOf("Postgres on", StringComparison.Ordinal)];
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, first);
        Assert.Contains(SettingsMenu.HostsKeys, first);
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

        Assert.Equal(Theme.StyleMarkup(Theme.GoodText, "✓") + " The firewall rules match this list.", Drawn(ShellText.HostsRulesMatch));
        Assert.Equal(ShellText.HostsRulesLeft, Drawn(ShellText.HostsRulesLeft));
        Assert.Equal(ShellText.HostsRulesMatch, MenuPane.CaptionRowMarkup(new MenuPane.CaptionRow(ShellText.HostsRulesMatch, false), null));
    }

    /// <summary>What to type shows a range written out, and "Press a" goes while a host is typed, where it is a letter (2026-12-24, the user's screenshot).</summary>
    [Fact]
    public async Task IsolationHosts_TheSlot_ShowsARange_AndNoPressA()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, copied) = HostsMenu(() => FirewallState.RulesDiffer);
        Push(Keys.Enter, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape, Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Empty(copied);
        Assert.All(SettingsMenu.AddIsolationHostNote.Split('\n'), row => Assert.Contains(row, Output));
        Assert.All(SettingsMenu.AddIsolationHostNote.Split('\n').Skip(1), row => Assert.Null(IsolationHosts.Parse(row).Error));
        int slot = Output.IndexOf(SettingsMenu.EditKeys, StringComparison.Ordinal);
        int back = Output.LastIndexOf(SettingsMenu.HostsCopyKeys, StringComparison.Ordinal);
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
        Push(Keys.Down, Keys.Enter);
        PushText(" old");
        Push(Keys.Enter, Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["192.168.1.10 NAS old"], _settings.Current.ShellIsolationHosts);
        Assert.DoesNotContain(ShellText.HostOwn, Output);

        Push(Keys.Enter);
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

    /// <summary>The way back (2026-12-24, the user's ask): the remove command is offered beside the add one, and only while there are rules to remove.</summary>
    [Fact]
    public async Task IsolationHosts_RCopiesTheRemoveCommand_OnlyWhileThereAreRules()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, _) = HostsMenu(() => FirewallState.Match);
        string? removal = "remove them";
        var copied = new List<(string?, bool)>();
        menu.IsolationRulesRemoval = () => removal;
        menu.CopyIsolationRules = (command, _, removes) =>
        {
            copied.Add((command, removes));
            removal = removes ? null : removal;   // run by an administrator
        };
        Push(Keys.Char(SettingsMenu.HostsCopyKey), Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Escape);

        Assert.False(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal([("192.168.1.20", false), ("remove them", true)], copied);
        Assert.Contains(SettingsMenu.HostsCopyButton + " │ " + SettingsMenu.HostsRemoveButton, Output);
        Assert.Contains(SettingsMenu.HostsBothKeys, Output);
        Assert.True(Output.LastIndexOf(SettingsMenu.HostsCopyKeys, StringComparison.Ordinal) > Output.LastIndexOf(SettingsMenu.HostsBothKeys, StringComparison.Ordinal));
    }

    /// <summary>An emptied list says its old rules are still there and offers the remove command alone; with none left it says nothing.</summary>
    [Fact]
    public async Task IsolationHosts_AnEmptyList_SaysItsRulesAreLeft()
    {
        _settings.Update(d => d.ShellIsolationHosts = ["192.168.1.20"]);
        var (menu, copied) = HostsMenu(() => FirewallState.Match);
        string? removal = "remove them";
        menu.IsolationRulesRemoval = () => removal;
        menu.CopyIsolationRules = (command, _, _) =>
        {
            copied.Add(command!);
            removal = null;
        };
        Push(Keys.Down, Keys.Delete, Keys.Down, Keys.Enter, Keys.Char(SettingsMenu.HostsRemoveKey), Keys.Escape);

        Assert.True(await menu.EditIsolationHostsAsync(CancellationToken.None));

        Assert.Equal(["remove them"], copied);
        Assert.Contains(ShellText.HostsRulesLeft, Output);
        Assert.Contains(ShellText.HostsRemoveHint, Output);
        Assert.Contains(SettingsMenu.HostsRemoveKeys, Output);
        string last = Output[Output.LastIndexOf(SettingsMenu.HostsKeys, StringComparison.Ordinal)..];
        Assert.DoesNotContain(ShellText.HostsRulesLeft, last);
        Assert.True(Output.LastIndexOf(SettingsMenu.HostsKeys, StringComparison.Ordinal) > Output.LastIndexOf(SettingsMenu.HostsRemoveKeys, StringComparison.Ordinal));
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
        menu.IsolationRulesCommand = (_, _) => Task.FromResult<(string?, string?)>(("x", null));
        menu.CopyIsolationRules = (_, _, _) => { };
        menu.IsolationRules = _ =>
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
        menu.IsolationRulesCommand = async (_, token) =>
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
        Push(Keys.Down, Keys.Enter);
        PushText(" NAS");
        Push(Keys.Enter);
        Push(Keys.Home, Keys.Enter);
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
        Push(Keys.Down, Keys.Delete, Keys.Enter);          // No is first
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
        Push(Keys.Down, Keys.Down, Keys.Char(SettingsMenu.HostsCopyKey), Keys.Escape);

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
