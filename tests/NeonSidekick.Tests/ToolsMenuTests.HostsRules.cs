using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>Isolation hosts</c> row's firewall state on <c>/tools</c> (2026-12-24, the review's #1): read behind the pane, once a visit, the row filling in
/// when the answer lands. Each script pushes its keys only once the pane shows what it waits for, so a pane that never gets there fails the test.
/// </summary>
public partial class ToolsMenuTests
{
    /// <summary>The pane landed on the hosts row under <c>hosts</c>, its firewall answering <paramref name="rules"/>.</summary>
    private (ToolsMenu Menu, SettingsMenu Settings, ScriptedInput Input) HostsRowMenu(Func<FirewallState> rules, Func<SettingsField, string?>? overriddenBy = null)
    {
        _console.Profile.Height = 40;
        _console.Profile.Width = 200;
        _settings.Update(d => { d.ShellIsolationNetwork = IsolationNetworks.HostsWord; d.ShellIsolationHosts = ["192.168.1.20:443"]; });
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var input = new ScriptedInput { DryTimeout = TimeSpan.FromSeconds(10) };
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var menuPane = new MenuPane(pane, keys);
        var settings = new SettingsMenu(new ConsoleWithInput(pane, keys), _settings, overriddenBy ?? (_ => null), new InputLine(pane, keys), new TranscriptRenderer(pane), _speech, menuPane, _ => FakeBrowserPath)
        {
            IsolationRules = (_, _) => rules(),
        };
        pane.Show();
        return (new ToolsMenu(Facts, _settings, settings, new TranscriptRenderer(pane), menuPane), settings, input);
    }

    private static string HostsRow(string state) => ShellText.HostsValue(1, false, state);

    [WindowsFact]
    public async Task TheHostsRow_NeverHoldsThePane_AndFillsInWhenTheAnswerLands()
    {
        using var gate = new ManualResetEventSlim();
        int reads = 0;
        var (menu, _, input) = HostsRowMenu(() =>
        {
            Interlocked.Increment(ref reads);
            gate.Wait(TimeSpan.FromSeconds(10));
            return FirewallState.Match;
        });
        bool checking = false;
        input.OnWait = () =>
        {
            if (Output.Contains(HostsRow(ShellText.FirewallShort(FirewallState.Match)), StringComparison.Ordinal))
            {
                input.Push(Keys.Escape);
            }
            else if (Output.Contains(HostsRow(ShellText.FirewallChecking), StringComparison.Ordinal))
            {
                checking = true;   // the pane is up and reading keys with the firewall still held
                gate.Set();
            }
        };

        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, SettingsField.ShellIsolationHosts);

        Assert.True(checking);
        Assert.Equal(1, reads);
        Assert.DoesNotContain(SettingsMenu.ReplyEndedNotice, Output);
    }

    /// <summary>The answer lands after the hosts row was built and before the pane shows: the token taken before the rows still draws it.</summary>
    [WindowsFact]
    public async Task TheHostsRow_AnAnswerThatLandsWhileTheRowsAreBuilt_StillShows()
    {
        using var gate = new ManualResetEventSlim();
        SettingsMenu? settings = null;
        var (menu, held, input) = HostsRowMenu(
            () =>
            {
                gate.Wait(TimeSpan.FromSeconds(10));
                return FirewallState.RulesDiffer;
            },
            field =>
            {
                if (field == SettingsField.ShellIsolationReadFolders && !gate.IsSet)   // the row under the hosts row
                {
                    gate.Set();
                    Assert.True(SpinWait.SpinUntil(() => !settings!.ReadHostsRules(_settings.Current).CanBeCanceled, TimeSpan.FromSeconds(10)));
                }

                return null;
            });
        settings = held;
        input.OnWait = () =>
        {
            if (Output.Contains(HostsRow(ShellText.FirewallShort(FirewallState.RulesDiffer)), StringComparison.Ordinal))
            {
                input.Push(Keys.Escape);
            }
        };

        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, SettingsField.ShellIsolationHosts);

        Assert.Contains(HostsRow(ShellText.FirewallChecking), Output, StringComparison.Ordinal);
        Assert.Contains(HostsRow(ShellText.FirewallShort(FirewallState.RulesDiffer)), Output, StringComparison.Ordinal);
    }

    /// <summary>A reply ending under a read still under way says so, as ever; the read's own answer never does.</summary>
    [WindowsFact]
    public async Task TheHostsRow_AReplyEndingUnderTheRead_StillSaysSo()
    {
        using var gate = new ManualResetEventSlim();
        using var reply = new CancellationTokenSource();
        var (menu, _, input) = HostsRowMenu(() =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return FirewallState.Match;
        });
        input.OnWait = () =>
        {
            if (Output.Contains(SettingsMenu.ReplyEndedNotice, StringComparison.Ordinal))
            {
                input.Push(Keys.Escape);
            }
            else if (!reply.IsCancellationRequested)
            {
                reply.Cancel();
            }
        };

        await menu.ShowAsync(CancellationToken.None, new ReplyRun(reply.Token), SettingsField.ShellIsolationHosts);

        gate.Set();
        Assert.Contains(SettingsMenu.ReplyEndedNotice, Output, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task TheHostsRow_AReadThatFails_IsUnreadable()
    {
        var (menu, _, input) = HostsRowMenu(() => throw new InvalidOperationException("no COM today"));
        input.OnWait = () =>
        {
            if (Output.Contains(HostsRow(ShellText.FirewallShort(FirewallState.Unreadable)), StringComparison.Ordinal))
            {
                input.Push(Keys.Escape);
            }
        };

        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, SettingsField.ShellIsolationHosts);

        Assert.Contains(HostsRow(ShellText.FirewallShort(FirewallState.Unreadable)), Output, StringComparison.Ordinal);
    }

    /// <summary>The internet switch changes what the rules must be (2026-12-25): a flip is a change to the list as far as the row's held answer goes.</summary>
    [WindowsFact]
    public void TheHostsRow_AFlippedSwitch_IsReadAgain()
    {
        int reads = 0;
        var (_, settings, _) = HostsRowMenu(() =>
        {
            Interlocked.Increment(ref reads);
            return FirewallState.Match;
        });
        void Read() => Assert.True(SpinWait.SpinUntil(() => !settings.ReadHostsRules(_settings.Current).CanBeCanceled, TimeSpan.FromSeconds(10)));

        Read();
        Read();
        Assert.Equal(1, reads);
        _settings.Update(d => d.ShellIsolationHostsInternet = true);
        Read();
        Assert.Equal(2, reads);
        Assert.Equal("Isolation hosts: 1 host + internet · firewall rules match", settings.PlainRow(SettingsField.ShellIsolationHosts, _settings.Current));
    }

    /// <summary>The hosts page may have changed what the rules are: the row reads again when it is back, and a redraw alone never does.</summary>
    [WindowsFact]
    public async Task TheHostsRow_ReadsAgain_AfterTheHostsPage_AndNotOnARedraw()
    {
        int reads = 0;
        var (menu, _, input) = HostsRowMenu(() => Interlocked.Increment(ref reads) == 1 ? FirewallState.RulesDiffer : FirewallState.Match);
        int step = 0;
        input.OnWait = () =>
        {
            if (step == 0 && Output.Contains(HostsRow(ShellText.FirewallShort(FirewallState.RulesDiffer)), StringComparison.Ordinal))
            {
                step = 1;
                Assert.Equal(1, Volatile.Read(ref reads));
                input.Push(Keys.Enter, Keys.Escape);   // the hosts page, and back
            }
            else if (step == 1 && Output.Contains(HostsRow(ShellText.FirewallShort(FirewallState.Match)), StringComparison.Ordinal))
            {
                step = 2;
                input.Push(Keys.Escape);
            }
        };

        await menu.ShowAsync(CancellationToken.None, ReplyRun.Idle, SettingsField.ShellIsolationHosts);

        Assert.Equal(3, reads);   // the row, the page, the row
    }
}
