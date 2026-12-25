using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Shell › Isolation hosts</c> (2026-12-24, the user's ask and mockup): the list <c>custom</c> opens, added to, edited, removed from, with the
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
        menu.CopyIsolationRules = (command, _) => copied.Add(command!);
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
        Assert.Contains(SettingsMenu.HostsCopyButton, Output);
        Assert.Contains(SettingsMenu.HostsCopyKeys, Output);
        Assert.Contains("▸ 192.168.1.20:5432           Postgres on the NAS", Output);
        Assert.Contains("isolated commands may connect to this address and port", Output);
        // The empty list it opened on: no state and no button.
        string first = Output[..Output.IndexOf("Postgres on", StringComparison.Ordinal)];
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, first);
        Assert.Contains(SettingsMenu.HostsKeys, first);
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
        menu.CopyIsolationRules = (_, _) => { };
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
        Assert.Contains("▸ ⚠ nas:80", Output);
        Assert.DoesNotContain(SettingsMenu.HostsCopyButton, Output);
    }

    /// <summary>The row says the rules' state only while <c>custom</c> is saved and something is listed: in the other modes the list means nothing.</summary>
    [Fact]
    public void IsolationHosts_TheRow_SaysTheRulesOnlyUnderCustom()
    {
        var (menu, _) = HostsMenu(() => FirewallState.RulesDiffer);
        string Row(string network, params string[] hosts) =>
            menu.PlainRow(SettingsField.ShellIsolationHosts, new AppSettingsData { ShellIsolationNetwork = network, ShellIsolationHosts = [.. hosts] });

        Assert.Equal("Isolation hosts: 2 hosts", Row("lan", "10.0.0.1", "10.0.0.2"));
        Assert.Equal("Isolation hosts: (none)", Row("custom"));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("Isolation hosts: 2 hosts · firewall rules out of date", Row("custom", "10.0.0.1", "10.0.0.2"));
            Assert.Equal("Isolation hosts: 1 host · " + SettingsMenu.HostsUnreadableShort, Row("custom", "nas"));
        }
    }
}
