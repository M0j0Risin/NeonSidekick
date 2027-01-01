using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>/shell</c> (2026-12-01, the user's ask and picks: the shell's guards in one command) and the landings it shares with the toolbar: the
/// dispatch, the transcript reports (<c>doctor</c>, <c>check</c>, <c>env</c>, written as <c>/bench</c> writes its block), the setting forms through
/// <see cref="SettingsMenu.SetFromCommandAsync"/>, and the purge, shared with the <i>Shell › Isolation</i> page's button. The container's status,
/// purge and size walk run off the screen's thread.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// A landing (2026-12-01, the user's ask: the toolbar's switches, <c>/tools &lt;group&gt;</c> and <c>/shell</c>'s bare forms): the Tools pane on
    /// <paramref name="field"/>'s row, no edit started; a field with no <c>/tools</c> row (Advisors) on its <c>/settings</c> row instead, or its
    /// line without the pane.
    /// </summary>
    private async Task<SettingsChanges> LandAsync(SettingsField field, CancellationToken cancellationToken, ReplyRun reply)
    {
        if (ToolsText.TabAndSubOf(field) is not null)
        {
            return await _toolsMenu.LandAsync(field, cancellationToken, reply).ConfigureAwait(false);
        }

        if (!_pane.Enabled)
        {
            // The row's line (2026-12-09, Item #22): a switch's on/off as before, any other row its value (Model › Auto compact (%): 90 %), where
            // SwitchStateLine read every field as on or off.
            foreach (string line in ToolsMenu.LandingLines(field, _settings.Current, _settings.ProfileDirectory))
            {
                _flow.Notice(line);
            }

            return SettingsChanges.None;
        }

        return await _menu.ShowAsync(cancellationToken, reply, at: field).ConfigureAwait(false);
    }

    /// <summary>
    /// The field a line lands on in the Tools pane (<c>/tools &lt;group&gt;</c>, the bare <c>/comfy</c>, <c>/shell</c>'s bare forms), or null: what a
    /// glyph double-clicked over an open Tools pane is compared by (<see cref="SamePaneLine"/>).
    /// </summary>
    private static SettingsField? ToolsLanding(SlashCommand command, string args)
    {
        SettingsField? field = command switch
        {
            SlashCommand.Tools when args.Trim().Length > 0 => ToolsText.SwitchFieldHere(args),
            SlashCommand.Comfy when args.Trim().Length == 0 => ToolsText.SwitchField(ToolbarItems.Comfy),
            SlashCommand.Comfy when IsComfyOffered(args) => SettingsField.ComfyWorkflowsOffered,   // 2026-12-12: the workflow manager's row
            SlashCommand.Shell when ShellCommand.Parse(args) is { Verb: ShellVerb.Tab or ShellVerb.PolicyLand or ShellVerb.PoliceLand or ShellVerb.IsolationLand or ShellVerb.IsolationNetworkLand or ShellVerb.IsolationHostsLand or ShellVerb.ReadFoldersLand } landing => landing.Field,
            _ => null,
        };
        return field is { } landed && ToolsText.TabAndSubOf(landed) is not null ? landed : null;
    }

    /// <summary>Whether <paramref name="command"/> with <paramref name="args"/> opens the Tools pane.</summary>
    private static bool OpensTools(SlashCommand command, string args) =>
        (command == SlashCommand.Tools && args.Trim().Length == 0) || ToolsLanding(command, args) is not null;

    /// <summary>
    /// Whether the line off a pane ends there (<see cref="SameCommandLine"/>), with the Tools pane's rule (2026-12-01, the user's pick): over an
    /// open Tools pane, a line that lands on a row closes the pane when the cursor was on that row, and otherwise reopens it there. The /usage
    /// pane's the same way (2026-12-04): over it, 💬's <c>/sessions</c> (or Ctrl+Alt+E) closes it when the Sessions tab was shown, and otherwise
    /// reopens it there, whether <c>/usage</c> or <c>/sessions</c> opened it.
    /// </summary>
    private bool SamePaneLine(SlashCommand nextCommand, string nextArgs, SlashCommand command, string args)
    {
        if (ToolsLanding(nextCommand, nextArgs) is { } field && OpensTools(command, args))
        {
            return _toolsMenu.ClosedOn == field;
        }

        if (OpensSessionsTab(nextCommand, nextArgs) && OpensUsagePane(command, args))
        {
            return _info.LastTab == UsageText.SessionsTabIndex;
        }

        return SameLine(nextCommand, nextArgs, command, args);
    }

    /// <summary>
    /// The same command with the same words. A bare <c>/settings</c> is the same over settings a bar's double-click opened on a tab of its own (2026-12-19):
    /// ⚙️ or Ctrl+Alt+, there closes them, where it opened them again on another tab; the same over settings 💤 opened on a row (2026-12-31). The <c>/sampling</c> pane is one line however it was opened
    /// (2026-12-30): 🌱 over it only closes it.
    /// </summary>
    internal static bool SameLine(SlashCommand nextCommand, string nextArgs, SlashCommand command, string args)
    {
        if (nextCommand != command)
        {
            return false;
        }

        string next = nextArgs.Trim();
        string current = args.Trim();
        return string.Equals(next, current, StringComparison.OrdinalIgnoreCase)
            || (command == SlashCommand.Settings && next.Length == 0 && (current.StartsWith(SettingsBarPrefix, StringComparison.Ordinal) || SettingsRowOf(current) is not null))
            || (command == SlashCommand.Sampling && OpensSampling(next) && OpensSampling(current));
    }

    /// <summary>
    /// <c>/shell</c>'s dispatch: the landings return their changes (the caller applies them at idle or hands them over under a reply); the
    /// setting forms save through the rows' steps; the reports and the purge run at the idle line (the mid-turn policy defers them).
    /// </summary>
    private async Task<SettingsChanges> HandleShellAsync(string args, INoticeSink sink, ReplyRun reply, CancellationToken cancellationToken)
    {
        var parsed = ShellCommand.Parse(args);
        switch (parsed.Verb)
        {
            case ShellVerb.Usage:
                sink.Error(parsed.Value);
                return SettingsChanges.None;
            case ShellVerb.Tab when !_pane.Enabled:
                sink.Notice(ShellText.Usage);
                return SettingsChanges.None;
            case ShellVerb.ReadFoldersLand or ShellVerb.ReadFolderAdd when !IsolationHost.Windows:
                sink.Notice(ShellText.ReadFoldersMacNotice);   // 2026-12-03 (plan reactive-taco item #2): Seatbelt reads any folder but the denied ones
                return SettingsChanges.None;
            case ShellVerb.IsolationLand or ShellVerb.IsolationSet or ShellVerb.IsolationNetworkLand or ShellVerb.IsolationNetworkSet or ShellVerb.IsolationHostsLand
                or ShellVerb.ReadFoldersLand or ShellVerb.ReadFolderAdd
                when !IsolationHost.Backends.HasFlag(ShellBackends.Isolation):
                sink.Notice(ShellText.IsolationNoBackendNotice);   // 2026-12-03 (the review's #13): a fact about the system, not an error
                return SettingsChanges.None;
            case ShellVerb.IsolationNetworkSet or ShellVerb.IsolationHostsLand when parsed.NeedsHosts && !IsolationHost.Windows:
                sink.Error(ShellText.IsolationHostsNotHere);   // 2026-12-24: no hosts mode on a Mac
                return SettingsChanges.None;
            case ShellVerb.Tab or ShellVerb.PolicyLand or ShellVerb.PoliceLand or ShellVerb.IsolationLand or ShellVerb.IsolationNetworkLand or ShellVerb.IsolationHostsLand or ShellVerb.ReadFoldersLand:
                return await LandAsync(parsed.Field!.Value, cancellationToken, reply).ConfigureAwait(false);
            case ShellVerb.ReadFolderAdd:
                await AddReadFolderAsync(parsed.Value, sink, cancellationToken).ConfigureAwait(false);
                return SettingsChanges.None;
            case ShellVerb.PoliceSet when parsed.Value == ShellText.PoliceDetective && !IsolationHost.Backends.HasFlag(ShellBackends.Watch):
                sink.Error(ShellText.PoliceDetectiveNotHere);   // 2026-12-02: no watch on a Mac
                return SettingsChanges.None;
            case ShellVerb.PolicySet or ShellVerb.PoliceSet or ShellVerb.IsolationSet or ShellVerb.IsolationNetworkSet:
                await _menu.SetFromCommandAsync(parsed.Field!.Value, parsed.Value, ConfirmAsync, cancellationToken).ConfigureAwait(false);
                return SettingsChanges.None;
            case ShellVerb.PoliceJurisdictionSet:
                _menu.SetJurisdictionFromCommand(parsed.Jurisdiction!.Value, parsed.Value == "on");   // 2026-12-04: no question, one check
                return SettingsChanges.None;
            case ShellVerb.Purge:
                await PurgeIsolationAsync(ConfirmAsync, sink, spinner: true, cancellationToken).ConfigureAwait(false);
                return SettingsChanges.None;
            case ShellVerb.Doctor:
                if (parsed.Try)
                {
                    // The try hint's click (2026-12-04, the user's pick): /cmd echo hi with its usual checks and output, then the doctor
                    // whatever became of it (refused, denied, Esc), so the report shows why the container is still missing.
                    await HandleCmdAsync(ShellText.ContainerTryLine, cancellationToken).ConfigureAwait(false);
                }

                WriteReport(await ShellDoctorAsync(cancellationToken).ConfigureAwait(false));
                return SettingsChanges.None;
            case ShellVerb.Check:
                if (await ShellCheckReportAsync(parsed.Value, sink, cancellationToken).ConfigureAwait(false) is { } check)
                {
                    WriteReport(check);
                }

                return SettingsChanges.None;
            default:
                WriteReport(await ShellEnvAsync(cancellationToken).ConfigureAwait(false));
                return SettingsChanges.None;
        }
    }

    /// <summary>
    /// <c>/shell isolation folders &lt;folder&gt;</c> (2026-12-03, plan reactive-taco item #2, the user's picks: what the doctor's <c>+</c> note runs):
    /// the yes/no, cursor on No; a yes adds the folder through the list's own step (<see cref="SettingsMenu.AddReadFolder"/>: the same checks and
    /// notices) and, when it added, runs <c>/shell doctor</c> again so the tool's row shows the result. A no says kept; a duplicate or a refusal
    /// says why and runs nothing more.
    /// </summary>
    private async Task AddReadFolderAsync(string typed, INoticeSink sink, CancellationToken cancellationToken)
    {
        string folder = SettingsMenu.UnquotePath(typed);
        if (!await ConfirmAsync(SettingsMenu.AddReadFolderQuestion(folder), cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(KeptNotice);
            return;
        }

        if (_menu.AddReadFolder(folder, sink))
        {
            WriteReport(await ShellDoctorAsync(cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>
    /// <c>/shell</c>'s completion (2026-12-01): the subcommands, then a setting form's values (purge only where a container can exist), and after
    /// <c>check</c> <c>/cmd</c>'s <c>--shell</c> and shell names without its <c>--bg</c>. Pure. <paramref name="readFolders"/> (2026-12-03, plan
    /// reactive-taco item #2) offers <c>folders</c> only where read folders exist: Windows with the isolation backend by default. After
    /// <c>isolation </c> since 2026-12-20, no longer at the top.
    /// </summary>
    internal static IReadOnlyList<CompletionItem> ShellChoices(string argText, bool purge, bool? watch = null, bool? readFolders = null)
    {
        ArgumentNullException.ThrowIfNull(argText);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return MentionCompleter.Matches(ShellText.SubWords.Select(word => new CompletionItem(word, ShellText.DescribeWord(word))).ToList(), argText);
        }

        string word = argText[..space].ToLowerInvariant();
        string head = argText[..(space + 1)];
        string rest = argText[(space + 1)..];
        if (word == ShellText.CheckWord)
        {
            return CmdChoices(rest).Where(item => !item.Text.Contains(ShellText.CmdBgOption, StringComparison.OrdinalIgnoreCase))
                .Select(item => item with { Text = head + item.Text }).ToList();
        }

        // police <name> offers on and off (2026-12-04, the jurisdiction), noted by the name's own word: (PoliceWord, off) would read "shell
        // police disabled", wrong for one check.
        if (word == ShellText.PoliceWord && rest.IndexOf(' ', StringComparison.Ordinal) is int blank and > 0
            && ShellText.JurisdictionOf(rest[..blank].ToLowerInvariant()) is not null)
        {
            string name = rest[..blank].ToLowerInvariant();
            string nameHead = head + rest[..(blank + 1)];
            string state = rest[(blank + 1)..];
            return state.Contains(' ', StringComparison.Ordinal) ? []
                : MentionCompleter.Matches(new[] { "on", "off" }.Select(value => new CompletionItem(nameHead + value, ShellText.DescribeValue(name, value))).ToList(), argText);
        }

        // isolation network <word> (2026-12-09, Item #1): the four words, each with its glyph and what it reaches here.
        if (word == ShellText.IsolationWord && rest.IndexOf(' ', StringComparison.Ordinal) is int gap and > 0
            && string.Equals(rest[..gap], ShellText.NetworkWord, StringComparison.OrdinalIgnoreCase))
        {
            string networkHead = head + rest[..(gap + 1)];
            string typed = rest[(gap + 1)..];
            bool windows = ShellHost.Here.Windows;
            return typed.Contains(' ', StringComparison.Ordinal) ? []
                : MentionCompleter.Matches(IsolationNetworks.Names.Select(name => new CompletionItem(networkHead + name, ShellText.DescribeNetwork(name, windows))).ToList(), argText);
        }

        string[] values = word switch
        {
            // network whether or not purge is (2026-12-09); folders under isolation since 2026-12-20, where read folders exist.
            ShellText.IsolationWord => [.. ShellText.IsolationWords.Where(value => value switch
            {
                ShellText.PurgeWord => purge,
                ShellText.ReadFoldersWord or ShellText.HostsWord => readFolders ?? (ShellHost.Here.Windows && ShellBackends.Here.HasFlag(ShellBackends.Isolation)),
                _ => true,
            })],
            ShellText.PolicyWord => ShellCommand.PolicyWords,
            ShellText.PoliceWord => [.. ShellText.PoliceModes(watch ?? ShellBackends.Here.HasFlag(ShellBackends.Watch)), .. ShellText.JurisdictionWords],
            ShellText.DoctorWord => [ShellText.TryFlag],
            _ => [],
        };
        return rest.Contains(' ', StringComparison.Ordinal) ? [] : MentionCompleter.Matches(values.Select(value => new CompletionItem(head + value, ShellText.DescribeValue(word, value))).ToList(), argText);
    }

    /// <summary>
    /// The page's <c>/shell</c> completion (2026-12-03, the review's #63): only the words it runs (<see cref="ShellText.WebWorks"/>: doctor, check
    /// and env), each by its first word, never the setting forms the page refuses. Pure.
    /// </summary>
    internal static IReadOnlyList<CompletionItem> ShellPageChoices(string argText)
    {
        ArgumentNullException.ThrowIfNull(argText);
        string[] page = [ShellText.DoctorWord, ShellText.CheckWord, ShellText.EnvWord];
        return ShellChoices(argText, purge: false)
            .Where(item => page.Contains(item.Text.Split(' ', 2)[0], StringComparer.OrdinalIgnoreCase))
            .Where(item => !item.Text.Contains(ShellText.TryFlag, StringComparison.OrdinalIgnoreCase))   // the page refuses doctor --try (2026-12-04)
            .ToList();
    }

    /// <summary>
    /// A report in the transcript: the heading and its rule, then a line each, one batch, as <c>/bench</c> writes its block. A blank line is
    /// the screen's only (2026-12-02, <see cref="TranscriptRenderer.Blank"/>): the page's feed has no empty entries.
    /// </summary>
    private void WriteReport(ShellReport report)
    {
        using (_pane.Batch())
        {
            _transcript.Heading(report.HeadingAt, report.HeadingPlain);
            foreach (var line in report.Lines)
            {
                if (line.IsBlank)
                {
                    _transcript.Blank();
                    continue;
                }

                _transcript.MarkupLine(line.MarkupAt, line.Warning ? WebUi.FeedKind.Warning : WebUi.FeedKind.Notice, line.Plain, line.Copy, line.Action);
            }
        }
    }

    /// <summary>What the reports read, now (<see cref="ShellReports"/>, shared with headless).</summary>
    private ShellReportInputs ShellInputs() =>
        new(_effective(), IsolationHost, _files, _interpreters, _runner, _shellContainer, _settings.ProfileDirectory, _gate) { Preparing = ShellNoticeOnlyFor };

    /// <summary>The screen's spinner for the reports' waits.</summary>
    private sealed class TranscriptSpinner(TranscriptRenderer transcript) : IShellSpinner
    {
        public Task<T> RunAsync<T>(string label, Func<Task<T>> work) => transcript.WithSpinnerAsync(label, work);
    }

    /// <summary>The isolation status off the screen's thread: null on a Mac (Seatbelt keeps none), none without a container object.</summary>
    private Task<ShellIsolationStatus?> IsolationStatusAsync(CancellationToken cancellationToken) => ShellReports.StatusAsync(ShellInputs(), cancellationToken);

    /// <summary>The <i>Shell › Isolation</i> page's status (<see cref="SettingsMenu.OpenIsolationView"/>): read off the thread, the size walked behind.</summary>
    private async Task<ShellIsolationView> OpenIsolationViewAsync()
    {
        var effective = _effective();
        var status = await IsolationStatusAsync(CancellationToken.None).ConfigureAwait(false);
        return new ShellIsolationView(status, effective.ShellIsolation, IsolationNetworks.Resolve(effective, IsolationHost.Windows), ShellContainer.FolderBytes,
            commandsRun: !ShellContainment.Holds(effective));   // the try hint only while Shell policy lets commands run (2026-12-04)
    }

    /// <summary>Whether the firewall holds <c>hosts</c> to its hosts (2026-12-24), for the hosts row and page (<see cref="SettingsMenu.IsolationRules"/>).</summary>
    private FirewallState IsolationRules(IReadOnlyList<IsolationHost> hosts, bool internet) =>
        _shellContainer?.RulesState(_settings.ProfileDirectory, hosts, internet) ?? FirewallState.Unreadable;

    /// <summary>The PowerShell an administrator runs for the hosts page (<see cref="SettingsMenu.IsolationRulesCommand"/>), or why not: off the screen's thread, since it can make the container and wait on another copy's lock.</summary>
    private Task<(string? Command, string? Error)> IsolationRulesCommandAsync(IReadOnlyList<IsolationHost> hosts, bool internet, CancellationToken cancellationToken)
    {
        string profile = _settings.ProfileDirectory;
        return _shellContainer is { } container
            ? Task.Run(() => container.RulesCommand(profile, hosts, internet, cancellationToken), cancellationToken)
            : Task.FromResult<(string?, string?)>((null, ShellText.FirewallReason(FirewallState.Unreadable)));
    }

    /// <summary>
    /// The hosts page's copy (2026-12-24, <see cref="SettingsMenu.CopyIsolationRules"/>): <see cref="IsolationRulesCommandAsync"/>'s line, or the one that
    /// takes the rules out (<see cref="ShellContainer.RulesRemoval"/>), to the
    /// clipboard, or printed on a row of its own without the pane or when the clipboard won't take it.
    /// </summary>
    private void CopyIsolationRules(string? command, string? error, bool removes)
    {
        if (command is null)
        {
            _flow.Warning(ShellText.HostsCommandFailed(error!));
        }
        else if (_pane.Enabled && _copy(command))
        {
            _flow.Notice(removes ? ShellText.HostsRemoveCopied : ShellText.HostsCommandCopied);
        }
        else
        {
            _flow.Notice(ShellText.HostsCommandPrinted);
            _flow.Notice(command);
        }
    }

    /// <summary>
    /// <c>/shell isolation purge</c> and the page's <b>p</b> (2026-12-01, the user's ask): nothing to remove said as such; the size walked (under a
    /// spinner from the command); the question naming what goes; then <see cref="ShellContainer.Purge"/> off the thread and its outcome. A Mac
    /// and a system without isolation say there is no container.
    /// </summary>
    private async Task PurgeIsolationAsync(Func<string, CancellationToken, Task<bool>> confirm, INoticeSink sink, bool spinner, CancellationToken cancellationToken)
    {
        if (!IsolationHost.Backends.HasFlag(ShellBackends.Isolation))
        {
            sink.Notice(ShellText.PurgeNoBackendNotice);
            return;
        }

        if (!IsolationHost.Windows || _shellContainer is not { } container)
        {
            sink.Notice(ShellText.PurgeMacNotice);
            return;
        }

        var status = await IsolationStatusAsync(cancellationToken).ConfigureAwait(false) ?? ShellIsolationStatus.None;
        if (!status.AnyContainer)
        {
            sink.Notice(ShellText.NothingToPurgeNotice);
            return;
        }

        // No container, only folders an earlier purge couldn't reach (2026-12-25, the review's #3): nothing to measure or make again.
        bool keptOnly = status.ContainerName is null && status.Other?.ContainerName is null;

        // Both containers go, so the question names both (2026-12-24: the hosts mode has its own).
        string? folder = status.ContainerFolder;
        string? otherFolder = status.Other?.ContainerFolder;
        Task<long> walk() => Task.Run(() => ShellContainer.FolderBytes(folder) + ShellContainer.FolderBytes(otherFolder), cancellationToken);
        long bytes = keptOnly ? 0 : spinner
            ? await _transcript.WithSpinnerAsync(ShellText.MeasuringLabel, walk).ConfigureAwait(false)
            : await walk().ConfigureAwait(false);
        string size = Files.FileText.Size(bytes);
        int folders = status.Grants.Concat(status.Other?.Grants ?? []).Select(grant => grant.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (!await confirm(keptOnly ? ShellText.PurgeKeptQuestion(folders) : ShellText.PurgeQuestion(size, folders), cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(keptOnly ? KeptNotice : ShellText.PurgeKeptNotice);
            return;
        }

        string profile = _settings.ProfileDirectory;
        var result = await Task.Run(() => container.Purge(profile), CancellationToken.None).ConfigureAwait(false);
        if (result.Refusal is { } refusal)
        {
            sink.Warning(ShellText.PurgeRefused(refusal));
        }
        else if (result.Leftover is { } leftover)
        {
            sink.Warning(ShellText.PurgeLeftoverNotice(leftover));
        }
        else if (keptOnly)
        {
            sink.Notice(result.Removed ? ShellText.PurgedKeptNotice : ShellText.PurgeKeptStillNotice);
        }
        else
        {
            sink.Notice(result.Removed ? ShellText.PurgedNotice(size) : ShellText.NothingToPurgeNotice);
        }

        if (result.Refusal is null && await Task.Run(() => container.RulesRemoval(profile), CancellationToken.None).ConfigureAwait(false) is not null)
        {
            sink.Notice(ShellText.PurgeRulesLeftNotice);
        }
    }

    /// <summary><c>/shell doctor</c>'s report (<see cref="ShellReports.DoctorAsync"/>), its waits under the spinner.</summary>
    private Task<ShellReport> ShellDoctorAsync(CancellationToken cancellationToken) =>
        ShellReports.DoctorAsync(ShellInputs() with { CopyGlyphs = _pane.Enabled }, new TranscriptSpinner(_transcript), cancellationToken);

    /// <summary><c>/shell check</c>'s report (<see cref="ShellReports.CheckAsync"/>); null, with the error said, when the line or the shell is wrong.</summary>
    private async Task<ShellReport?> ShellCheckReportAsync(string rest, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (report, error) = await ShellReports.CheckAsync(ShellInputs(), rest, new TranscriptSpinner(_transcript), cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            sink.Error(error);
        }

        return report;
    }

    /// <summary><c>/shell env</c>'s report (<see cref="ShellReports.EnvAsync"/>).</summary>
    private Task<ShellReport> ShellEnvAsync(CancellationToken cancellationToken) => ShellReports.EnvAsync(ShellInputs(), cancellationToken);
}
