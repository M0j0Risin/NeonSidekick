using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// Windows Firewall's state beside <c>Shell › Isolation hosts</c>, read off the screen's thread (2026-12-24, the review's #1: <c>/tools</c> builds every
/// tab on each redraw, and the service, COM and registry reads ran inline there, so a slow firewall froze the pane). <c>/tools</c> asks for a read
/// before it builds its rows (<see cref="ReadHostsRules"/>); the row says <see cref="Shell.ShellText.FirewallChecking"/> until the answer lands and the
/// pane's stale signal draws it again. One read a visit, and one more after the hosts page or a change to the list or the mode, never one a redraw.
/// </summary>
internal sealed partial class SettingsMenu
{
    private HostsRulesRead? _hostsRules;

    /// <summary>One background read for one list: the answer once it is in, and the token that fires right after.</summary>
    private sealed class HostsRulesRead(string key)
    {
        private readonly CancellationTokenSource _landed = new();
        private volatile object? _state;

        /// <summary>The list as saved, so a changed one is read again.</summary>
        public string Key { get; } = key;

        /// <summary>The answer; null while the read runs.</summary>
        public Shell.FirewallState? State => (Shell.FirewallState?)_state;

        /// <summary>Fires when the answer lands; none after that (a fired token would end every pick at once, as <see cref="ReplyRun.Stale"/>).</summary>
        public CancellationToken Landing => _landed.IsCancellationRequested ? default : _landed.Token;

        /// <summary>Takes the answer, then fires: whoever draws in between has it already.</summary>
        public void Land(Shell.FirewallState state)
        {
            _state = state;
            _landed.Cancel();
        }
    }

    /// <summary>
    /// The hosts row's state read behind the pane, for the host to call before it builds its rows: the token that says the answer has landed, none when
    /// it has or when the row shows no state. Taken before the rows, an answer landing while they are built still draws the page again.
    /// </summary>
    internal CancellationToken ReadHostsRules(AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (!HostsRowShowsRules(saved) || Shell.IsolationHosts.Read(saved.ShellIsolationHosts) is not { Problem: null, Hosts: var hosts })
        {
            _hostsRules = null;
            return default;
        }

        string key = HostsKey(saved);
        if (_hostsRules is not { } held || held.Key != key)
        {
            var read = held = _hostsRules = new HostsRulesRead(key);
            bool internet = saved.ShellIsolationHostsInternet;
            _ = Task.Run(() => read.Land(HostsRulesState(hosts, internet)));
        }

        return held.Landing;
    }

    /// <summary>Drops the held answer: the visit is over, or the hosts page may have changed what the rules are.</summary>
    internal void ForgetHostsRules() => _hostsRules = null;

    /// <summary>
    /// What an isolation list's row says after its count: the hosts' firewall state, and that the folders are read only (2026-12-24, the user's pick: the
    /// word left the row's name). Null for every other row and an empty list; never part of <see cref="FieldValue"/>.
    /// </summary>
    private string? IsolationRowState(SettingsField field, AppSettingsData saved) =>
        field == SettingsField.ShellIsolationReadFolders ? saved.ShellIsolationReadFolders.Count > 0 ? Shell.ShellText.FoldersReadOnly : null : HostsRowState(field, saved);

    /// <summary>
    /// The firewall's state after the <c>Isolation hosts</c> row's count (2026-12-24), only while <c>hosts</c> is the saved mode and hosts are listed:
    /// the list means nothing in the other modes. The held read's when <see cref="ReadHostsRules"/> began one; else read here (no pane to freeze, and
    /// nothing to draw it again). Never part of <see cref="FieldValue"/>, as <see cref="LiveNote"/>.
    /// </summary>
    private string? HostsRowState(SettingsField field, AppSettingsData saved)
    {
        if (field != SettingsField.ShellIsolationHosts || !HostsRowShowsRules(saved))
        {
            return null;
        }

        var (hosts, problem) = Shell.IsolationHosts.Read(saved.ShellIsolationHosts);
        if (problem is not null)
        {
            return HostsUnreadableShort;
        }

        var state = _hostsRules is { } held && held.Key == HostsKey(saved) ? held.State : HostsRulesState(hosts, saved.ShellIsolationHostsInternet);
        return state is { } known ? Shell.ShellText.FirewallShort(known) : Shell.ShellText.FirewallChecking;
    }

    private bool HostsRowShowsRules(AppSettingsData saved) =>
        saved.ShellIsolationHosts.Count > 0 && IsolationRules is not null
        && Shell.IsolationNetworks.TryParse(saved.ShellIsolationNetwork, out var mode) && mode == Shell.IsolationNetwork.Hosts;

    /// <summary>What the rules were read for: the list and, since 2026-12-25, whether the internet is open with it.</summary>
    private static string HostsKey(AppSettingsData saved) => (saved.ShellIsolationHostsInternet ? "+" : "") + string.Join('\n', saved.ShellIsolationHosts);

    /// <summary><see cref="IsolationRules"/> asked; a read that fails is unreadable, or the row and the page would say "checking" for good.</summary>
    private Shell.FirewallState HostsRulesState(IReadOnlyList<Shell.IsolationHost> hosts, bool internet)
    {
        try
        {
            return IsolationRules?.Invoke(hosts, internet) ?? Shell.FirewallState.Unreadable;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(Shell.ShellKinds.Category, "isolation: the hosts' firewall state couldn't be read: " + ex.Message);
            return Shell.FirewallState.Unreadable;
        }
    }

    /// <summary>What the hosts page reads behind itself: the state for the list (null for an empty one, or one with an entry that can't be read), and the
    /// command that takes the rules out (null when there are none).</summary>
    private readonly record struct HostsPageRead(Shell.FirewallState? State, string? Removal);

    /// <summary><see cref="IsolationRulesRemoval"/> asked beside <see cref="HostsRulesState"/>; one that fails offers no remove command.</summary>
    private HostsPageRead ReadHostsPage(IReadOnlyList<Shell.IsolationHost> hosts, bool internet)
    {
        Shell.FirewallState? state = hosts.Count > 0 && IsolationRules is not null ? HostsRulesState(hosts, internet) : null;
        try
        {
            return new HostsPageRead(state, IsolationRulesRemoval?.Invoke());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(Shell.ShellKinds.Category, "isolation: whether the hosts mode has firewall rules couldn't be read: " + ex.Message);
            return new HostsPageRead(state, null);
        }
    }

    /// <summary>
    /// The hosts page's copy (2026-12-24, the review's #5): the add command made behind a page Esc cancels, since it can wait minutes on another
    /// copy's lock, then handed over on the screen's thread.
    /// </summary>
    private async Task CopyHostsRulesAsync(IReadOnlyList<Shell.IsolationHost> hosts, bool internet, CancellationToken cancellationToken)
    {
        if (IsolationRulesCommand is not { } make || CopyIsolationRules is not { } copy)
        {
            return;
        }

        var (done, made) = await BusyAsync(HostsTitle, Shell.ShellText.HostsCommandMaking, token => make(hosts, internet, token), cancellationToken).ConfigureAwait(false);
        if (done)
        {
            copy(made.Command, made.Error, false);
        }
        else if (!cancellationToken.IsCancellationRequested)
        {
            Sink.Notice(Shell.ShellText.HostsCommandCanceled);
        }
    }

    /// <summary>
    /// The hosts page's copy of the remove command, refused while the rules are in use (2026-12-25, <see cref="IsolationRulesInUse"/>): the page can't see
    /// it pasted, so before is the only time to say so.
    /// </summary>
    private async Task CopyHostsRemovalAsync(string removal)
    {
        if (IsolationRulesInUse is { } inUse && await Task.Run(inUse).ConfigureAwait(false) is { } why)
        {
            Sink.Warning(Shell.ShellText.HostsRulesInUse(why));
            return;
        }

        CopyIsolationRules?.Invoke(removal, null, true);
    }

    // ── The administrator prompt (2026-12-25) ────────────────────────────────

    /// <summary>
    /// The prompt that is open, or the PowerShell it started: one at a time, whatever page is up. Esc only stops waiting for it, so it can outlive the
    /// page; null once its end was seen.
    /// </summary>
    private RulesPrompt? _rulesPrompt;

    /// <summary>
    /// A prompt and what it was opened for (2026-12-26, the review's #11): whether it removes the rules, the list and switch it sets them for
    /// (<see cref="HostsKey"/>) and the profile, since the menu outlives a switch. Without these a key waited on whatever prompt was open, so
    /// <c>r</c>, Esc, <c>s</c> took the rules out as if it had set them.
    /// </summary>
    private sealed record RulesPrompt(Task<Shell.ElevatedRun> Run, bool Removes, string List, string Profile);

    private string HostsTitle => Crumb(QualifiedName(SettingsField.ShellIsolationHosts));

    /// <summary>
    /// The page's <c>s</c> (2026-12-25, the user's ask): the add command made as the copy makes it, then run as administrator. With a prompt already open
    /// for the same it goes back to waiting for that one.
    /// </summary>
    private async Task SetHostsRulesAsync(IReadOnlyList<Shell.IsolationHost> hosts, bool internet, CancellationToken cancellationToken)
    {
        string list = HostsKey(_settings.Current);
        if (await RulesPromptTakesKeyAsync(removes: false, list).ConfigureAwait(false))
        {
            return;
        }

        if (_rulesPrompt is null)
        {
            var (done, made) = await BusyAsync(HostsTitle, Shell.ShellText.HostsCommandMaking, token => IsolationRulesCommand!(hosts, internet, token), cancellationToken).ConfigureAwait(false);
            if (!done)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    Sink.Notice(Shell.ShellText.HostsSetCanceled);
                }

                return;
            }

            if (made.Command is not { } command)
            {
                Sink.Warning(Shell.ShellText.HostsCommandFailed(made.Error!));
                return;
            }

            _rulesPrompt = new RulesPrompt(RunIsolationRules!(command, false), Removes: false, list, _settings.ProfileDirectory);
        }

        await WaitForRulesPromptAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The page's <c>r</c>: <paramref name="removal"/> run as administrator, or back to waiting for the prompt already open for the same.</summary>
    private async Task RemoveHostsRulesAsync(string removal, CancellationToken cancellationToken)
    {
        string list = HostsKey(_settings.Current);
        if (await RulesPromptTakesKeyAsync(removes: true, list).ConfigureAwait(false))
        {
            return;
        }

        _rulesPrompt ??= new RulesPrompt(RunIsolationRules!(removal, true), Removes: true, list, _settings.ProfileDirectory);
        await WaitForRulesPromptAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether an earlier prompt ends this key (2026-12-26, the review's #11). One that ended after the page was drawn is said and let go of, and the
    /// page draws the rules as they are now: the key was pressed on what it showed before. One open for the other key, for the list as it was or for
    /// another profile is said, never waited for. A removal is the same whatever the list says.
    /// </summary>
    private async Task<bool> RulesPromptTakesKeyAsync(bool removes, string list)
    {
        if (await SayRulesPromptEndedAsync().ConfigureAwait(false))
        {
            return true;
        }

        if (_rulesPrompt is not { } open)
        {
            return false;
        }

        bool otherProfile = !string.Equals(open.Profile, _settings.ProfileDirectory, StringComparison.OrdinalIgnoreCase);
        bool earlierList = !open.Removes && open.List != list;
        if (open.Removes == removes && !otherProfile && !earlierList)
        {
            return false;
        }

        Sink.Warning(Shell.ShellText.HostsPromptBusy(open.Removes, earlierList, otherProfile));
        return true;
    }

    private async Task WaitForRulesPromptAsync(CancellationToken cancellationToken)
    {
        var prompt = _rulesPrompt!;
        var (done, _) = await BusyAsync(HostsTitle, Shell.ShellText.HostsPromptWaiting(prompt.Removes), token => prompt.Run.WaitAsync(token), cancellationToken, Shell.ShellText.HostsPromptWaitingKeys).ConfigureAwait(false);
        if (done)
        {
            await SayRulesPromptEndedAsync().ConfigureAwait(false);
        }
        else if (!cancellationToken.IsCancellationRequested)
        {
            Sink.Notice(Shell.ShellText.HostsPromptStillOpen(prompt.Removes));
        }
    }

    /// <summary>
    /// Says how a prompt that has ended went, and lets go of it; true when one had. A run that says it worked says nothing here: the rules, read again,
    /// are what the page shows.
    /// </summary>
    private async Task<bool> SayRulesPromptEndedAsync()
    {
        if (_rulesPrompt is not { Run: { IsCompleted: true } ended })
        {
            return false;
        }

        _rulesPrompt = null;
        var run = await ended.ConfigureAwait(false);
        switch (run.Outcome)
        {
            case Shell.ElevatedOutcome.Declined:
                Sink.Notice(Shell.ShellText.HostsPromptDeclined);
                break;
            case Shell.ElevatedOutcome.NotStarted:
                Sink.Warning(Shell.ShellText.HostsPromptNotStarted(run.Reason!));
                break;
            case Shell.ElevatedOutcome.Refused:
                Sink.Warning(Shell.ShellText.HostsRulesInUse(run.Reason!));
                break;
            case Shell.ElevatedOutcome.Ran when run.ExitCode != 0:
                Sink.Warning(Shell.ShellText.HostsPromptFailed(run.ExitCode));
                break;
        }

        return true;
    }

    /// <summary>A token source that fires when <paramref name="task"/> ends, for a pick's <c>stale</c>; the caller disposes it with its page.</summary>
    private static CancellationTokenSource FiresWhenDone(Task task)
    {
        var stale = new CancellationTokenSource();
        _ = task.ContinueWith(_ =>
        {
            try
            {
                stale.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The page already closed.
            }
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return stale;
    }
}
