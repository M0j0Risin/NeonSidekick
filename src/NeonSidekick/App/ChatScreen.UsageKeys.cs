using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Mcp;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── /usage › Context's rows: Space and Enter (2026-11-27, plan G3) ───────────────────────────────────────────────────────────────────────
// The Context tab's breakdown carries a row cursor (InfoTab.Stops). Space switches a tool group, a tool or an MCP server and the pane stays,
// its facts read again. Since 2026-11-28 (Item #1 of the /usage cleanup, the user's call) Enter opens a group, the System prompt or the Off
// row in place and closes it again, a tool row's Enter closing its group, a section row's showing its tab; Tools, History and Thinking still
// close the pane on their place (the Tools tab, /compact after a yes, /settings' search), then /usage opens again on the same row. A visit
// is one ShowUsagePaneAsync: the groups switched off during it stay listed, dimmed, until it ends, the open rows and the first order hold,
// and what the flips owe (a reconnect) is carried out once at its end.

internal sealed partial class ChatScreen
{
    // The visit's state: the facts the tab reads (reset after a flip), the groups switched off from it, the rows the stops are, the last
    // layout's start, the row to come back to after a jump, the changes the flips owe; since 2026-11-28 the open rows, the first order and
    // the groups under the Off row, worked out once at the visit's start.
    private Lazy<ContextFacts>? _usageFacts;
    private readonly List<ContextToolGroup> _usageSwitchedOff = [];
    private IReadOnlyList<ContextRow> _usageStopRows = [];
    private UsageText.StatisticsLayoutResult? _usageLayout;
    private string? _usageReturnLabel;
    private SettingsChanges _usageChanges;
    private readonly HashSet<string> _usageExpanded = new(StringComparer.Ordinal);
    private ContextOrder? _usageOrder;
    private List<ContextToolGroup>? _usageOffGroups;

    /// <summary>
    /// The facts the Context tab reads this visit (2026-11-27): the groups switched off from it in their places, and since 2026-11-28 the
    /// groups listed at the start whose every tool went off since (kept at 0), the Off row's groups, the open rows and the first order.
    /// </summary>
    private ContextFacts UsageFactsNow()
    {
        _usageFacts ??= new Lazy<ContextFacts>(() =>
        {
            var facts = ContextFacts();
            if (facts.ClaudeCode)
            {
                return facts;
            }

            _usageOffGroups ??= UsageOffGroups();
            var emptied = _usageOrder is { } first ? UsageEmptied(first.Groups, facts.Groups, _usageSwitchedOff) : [];
            var off = ToolsText.DisabledSet(_effective().ToolsDisabled);
            // Each Off group's tools read again: a tool switched there shows its state while the group stays off.
            var offGroups = _usageOffGroups.Select(g => g with { ToolList = [.. g.ToolList.Select(t => t with { Off = off.Contains(t.Name) })] }).ToList();
            facts = facts with { SwitchedOff = [.. _usageSwitchedOff, .. emptied], OffGroups = offGroups, Expanded = new HashSet<string>(_usageExpanded, StringComparer.Ordinal) };
            _usageOrder ??= UsageText.OrderOf(facts);
            return facts with { Order = _usageOrder };
        });
        return _usageFacts.Value;
    }

    /// <summary>The rows the stops are for <paramref name="facts"/>: every Context row but Free and Over (<see cref="UsageText.StatisticsLayout"/>'s).</summary>
    private static List<ContextRow> UsageStopsOf(ContextFacts facts) =>
        [.. UsageText.ContextRows(facts).Where(r => r.Piece is not (ContextPiece.Free or ContextPiece.Over))];

    /// <summary>The Context tab's content, its stops kept for the keys (the pane reads <see cref="InfoTab.Stops"/> after this build).</summary>
    private Spectre.Console.Rendering.IRenderable UsageContextTab(Sessions.ModelBests bests, string? model)
    {
        var layout = UsageText.StatisticsLayout(_session.Usage, UsageFactsNow(), _session.Usage.Replies, bests, model, UsageLineWidth());
        _usageLayout = layout;
        _usageStopRows = layout.StopRows;
        return layout.Content;
    }

    /// <summary>
    /// The stop the cursor starts on: the row a jump left from, else the layout's (the first tool group). By label alone (2026-11-28): only
    /// the fixed rows (Tools, History, Thinking) close and reopen the pane, and their labels are unique; a group, tool or section row acts in
    /// place, so a repeated label (the Memory group, the prompt's Memory section) never reaches this match.
    /// </summary>
    private int UsageInitialStop()
    {
        if (_usageReturnLabel is { } label && _usageStopRows.ToList().FindIndex(r => r.Label == label && r.Depth == 0) is int back and >= 0)
        {
            return back;
        }

        return Math.Max(0, _usageLayout?.InitialStop ?? 0);
    }

    /// <summary>
    /// The Context tab's <see cref="FolderText.CollapseAllButton"/> (2026-11-28, Item #1 of the /usage cleanup; the folder browser's look and
    /// key): drawn while a row is open, it closes them all, the cursor on the open row it sat under (a tool's group, a section's System prompt,
    /// the Off row for anything under it), else on its own row.
    /// </summary>
    private InfoButton UsageCollapseButton() => new(
        FolderText.CollapseAllButton,
        new InfoKey(FolderText.CollapseAllKey),
        () => _usageExpanded.Count > 0,
        stop =>
        {
            ContextRow? at = stop >= 0 && stop < _usageStopRows.Count ? _usageStopRows[stop] : null;
            (ContextRowKind Kind, string Label)? target = at switch
            {
                null => null,
                { UnderOff: true } or { Kind: ContextRowKind.OffGroups } => (ContextRowKind.OffGroups, UsageText.OffLabel),
                { Kind: ContextRowKind.Tool, Parent: { } group } => (ContextRowKind.Group, group),
                { Kind: ContextRowKind.Section } => (ContextRowKind.Prompt, UsageText.PromptLabel),
                _ => (at.Kind, at.Label),
            };
            _usageExpanded.Clear();
            _usageFacts = null;
            var rows = UsageStopsOf(UsageFactsNow());
            int to = target is { } t ? rows.FindIndex(r => r.Kind == t.Kind && r.Label == t.Label && !r.UnderOff) : -1;
            return InfoStopResult.StayAt(to >= 0 ? to : Math.Clamp(stop, 0, Math.Max(0, rows.Count - 1)));
        });

    /// <summary>
    /// <c>/usage</c>'s pane, one visit (2026-11-27): opened on <paramref name="tab"/>, and after each Enter on a row the place it opens, then the
    /// Context tab again on that row; a profile switch there ends the visit. At its end the flips' changes are carried out: at once at the idle
    /// line, handed over under a reply (<see cref="HandOver"/>). Since the last-3 review's #16 (2026-11-27) they are carried out in the
    /// <c>finally</c>, so a jump that threw still applies the flips made before it; at the idle line a failure there is logged, never thrown
    /// over the first.
    /// </summary>
    private async Task ShowUsagePaneAsync(int tab, ReplyRun reply, CancellationToken cancellationToken)
    {
        _usageSwitchedOff.Clear();
        _usageChanges = SettingsChanges.None;
        _usageReturnLabel = null;
        _usageExpanded.Clear();
        _usageOrder = null;
        _usageOffGroups = null;
        _usageReturnKey = null;
        _usageReturnIndex = -1;
        try
        {
            while (true)
            {
                _usageFacts = null;
                _benchLayout = null;
                await _info.ShowAsync(UsageText.Label, UsageTabs(reply, cancellationToken), tab, cancellationToken).ConfigureAwait(false);
                // The Bench tab's delete (2026-11-28, Item #8): a stop's Del or the delete-all button closed it; asked, done, and back on Bench.
                if (_info.ChosenStop is { Tab: UsageText.BenchTabIndex } bench)
                {
                    await UsageBenchDeleteAsync(bench.Stop, reply, cancellationToken).ConfigureAwait(false);
                    tab = UsageText.BenchTabIndex;
                    continue;
                }

                // The chosen stop names its tab (2026-11-28): a Context row's jump from here on.
                if (_info.ChosenStop is not { } chosen || chosen.Tab != UsageText.ContextTabIndex || chosen.Stop < 0 || chosen.Stop >= _usageStopRows.Count)
                {
                    break;
                }

                var row = _usageStopRows[chosen.Stop];
                _usageReturnLabel = row.Label;
                if (await UsageJumpAsync(row, reply, cancellationToken).ConfigureAwait(false) is not { } next)
                {
                    break;
                }

                tab = next;
            }
        }
        finally
        {
            _usageFacts = null;
            _usageLayout = null;
            _usageStopRows = [];
            _usageReturnLabel = null;
            _benchLayout = null;
            _usageReturnKey = null;
            _usageReturnIndex = -1;
            _usageSwitchedOff.Clear();
            _usageExpanded.Clear();
            _usageOrder = null;
            _usageOffGroups = null;
            var owed = _usageChanges;
            _usageChanges = SettingsChanges.None;
            if (owed != SettingsChanges.None)
            {
                if (reply.Ended.CanBeCanceled)
                {
                    HandOver(reply, owed);
                }
                else if (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await ApplySettingsChangesAsync(owed, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        DiagnosticLog.Error(UsageCategory, UsageOwedFailedLogLine(ex.Message), ex);
                    }
                }
            }
        }
    }

    private const string UsageCategory = "Usage";

    /// <summary>Logged when a visit's owed changes failed at its end (2026-11-27, the last-3 review's #16).</summary>
    internal static string UsageOwedFailedLogLine(string reason) => "/usage: the changes the Context tab's switches owe could not be carried out: " + reason;

    /// <summary>Where the screen's lines go: the flow sink under a reply (the watcher's), the transcript at the idle line.</summary>
    private INoticeSink UsageSink(ReplyRun reply) => reply.Ended.CanBeCanceled ? _flow : _transcript;

    /// <summary>
    /// The visit's messages to both places (2026-11-28, Item #5 of the /usage cleanup, the user's OK on the mockup): the screen's lines, read
    /// after the pane closes, and the pane's status line under the tabs (<see cref="InfoPane.Status"/>), which the pane doesn't cover.
    /// </summary>
    private sealed class UsageStatusSink(INoticeSink lines, InfoPane pane) : INoticeSink
    {
        public void Notice(string text)
        {
            lines.Notice(text);
            pane.Status(MenuPane.NoticeKind.Notice, text);
        }

        public void Warning(string text)
        {
            lines.Warning(text);
            pane.Status(MenuPane.NoticeKind.Warning, text);
        }

        public void Error(string text)
        {
            lines.Error(text);
            pane.Status(MenuPane.NoticeKind.Error, text);
        }
    }

    /// <summary>
    /// Space or Enter on a Context row (<see cref="InfoTab.StopKey"/>). Space on a tool group flips its switch (an MCP server's row that server
    /// alone, refused under a reply as /mcp refuses it), on a tool row that tool (2026-11-28), the pane staying with fresh facts; a switch with
    /// more than on and off, or none, says so. Enter opens or closes a row in place (2026-11-28), else closes the pane for
    /// <see cref="UsageJumpAsync"/>, except on a row with nowhere to go. <paramref name="cancellationToken"/> is the pane's (2026-11-27, the
    /// last-3 review's #3, #41): a cancel during an MCP connect or a question stays quietly, and the pane's next read sees the token and
    /// closes, as it does for any cancel.
    /// </summary>
    private async Task<InfoStopResult> UsageStopKeyAsync(int stop, InfoStopKey key, ReplyRun reply, CancellationToken cancellationToken)
    {
        try
        {
            return await UsageStopKeyCoreAsync(stop, key, reply, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return InfoStopResult.Stay;
        }
    }

    private async Task<InfoStopResult> UsageStopKeyCoreAsync(int stop, InfoStopKey key, ReplyRun reply, CancellationToken cancellationToken)
    {
        if (stop < 0 || stop >= _usageStopRows.Count)
        {
            return InfoStopResult.Stay;
        }

        var row = _usageStopRows[stop];
        if (key == InfoStopKey.Enter)
        {
            return UsageEnter(row);
        }

        if (key != InfoStopKey.Space)
        {
            return InfoStopResult.Stay;
        }

        // One classifier for Space and its hint (2026-11-28, Item #3 of the /usage cleanup): UsageText.SpaceFor. The answers that are only a
        // message go to the pane's status line too (Item #5), so the pane over the transcript doesn't hide them; a flip's own line, whose
        // row shows the change, to the screen's lines alone.
        var lines = UsageSink(reply);
        var sink = new UsageStatusSink(lines, _info);
        switch (UsageText.SpaceFor(row, reply.Running))
        {
            case UsageText.ContextSpace.ToolFlip or UsageText.ContextSpace.Withheld or UsageText.ContextSpace.ToolNoSwitch when row.Tool is { } tool:
                UsageFlipTool(tool, sink, lines);
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.NotNow:
                sink.Notice(SettingsMenu.NotWhileReplyRunsNotice);
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.McpFlip when row.Group is { McpServer: { } server } mcp:
                bool live = await FlipMcpServerAsync(server, sink, lines, cancellationToken).ConfigureAwait(false);
                Switched(mcp, live);
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.AllTools when row.Group is { } allOff:
            {
                // A group under Off whose tools were all switched off by name (2026-11-28, the user's call): Space turns them all on, and off again.
                var names = allOff.ToolList.Select(t => t.Name).ToList();
                bool on = row.Off;
                _settings.Update(d => d.ToolsDisabled = ToolsText.SetAll(d.ToolsDisabled, names, off: !on));
                _usageFacts = null;
                return InfoStopResult.Stay;
            }

            case UsageText.ContextSpace.McpNoSwitch when row.Group is { } group:
                sink.Notice(UsageText.NoSwitchNotice(group.Label, UsageText.McpCommand));
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.NoSwitch when row.Group is { } group:
                sink.Notice(UsageText.NoSwitchNotice(group.Label, UsageText.ToolsCommand));
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.NotASwitch when row.Group is { } group:
                sink.Notice(UsageText.NotASwitchNotice(group.Label));
                return InfoStopResult.Stay;
            case UsageText.ContextSpace.Thinking:
                // Thinking's Space (2026-11-28, Item #3 of the /usage cleanup): LLM preserve thinking flips in place, read at the next turn.
                if (await _menu.FlipAsync(SettingsField.LlmPreserveThinking, cancellationToken).ConfigureAwait(false))
                {
                    if (SettingsMenu.IsLlmField(SettingsField.LlmPreserveThinking))
                    {
                        _usageChanges |= SettingsChanges.Llm;
                    }

                    _usageFacts = null;
                }

                return InfoStopResult.Stay;
            case UsageText.ContextSpace.Flip when row.Group is { Switch: { } field } flipped:
                if (await _menu.FlipAsync(field, cancellationToken).ConfigureAwait(false))
                {
                    if (SettingsMenu.IsLlmField(field))
                    {
                        _usageChanges |= SettingsChanges.Llm;
                    }

                    if (row.UnderOff)
                    {
                        _usageFacts = null;   // under Off it stays in place, on or off
                    }
                    else
                    {
                        // On or off by the switch as it now reads (2026-11-28: a group kept at 0 is on with every tool off).
                        Switched(flipped, live: SettingsMenu.IsOn(field, _effective()));
                    }
                }

                return InfoStopResult.Stay;
            default:
                return InfoStopResult.Stay;
        }
    }

    /// <summary>
    /// The hint's keys for the stop at <paramref name="stop"/> (2026-11-28, Item #3 of the /usage cleanup): <see cref="UsageText.StopKeysFor"/>
    /// over the row, with the collapse-all part while anything is open.
    /// </summary>
    private string UsageStopKeys(int stop, ReplyRun reply) =>
        stop >= 0 && stop < _usageStopRows.Count ? UsageText.StopKeysFor(_usageStopRows[stop], reply.Running, _usageExpanded.Count > 0) : "";

    /// <summary>
    /// Enter on a Context row (2026-11-28, Item #1 of the /usage cleanup): a group, the System prompt or the Off row opens or closes in place,
    /// the cursor kept; a tool row closes its group, the cursor on the group; a prompt section shows the Prompt tab at its heading (the
    /// skills catalog the Skills tab); Tools, History and Thinking close the pane for <see cref="UsageJumpAsync"/>.
    /// </summary>
    private InfoStopResult UsageEnter(ContextRow row)
    {
        switch (row.Kind)
        {
            case ContextRowKind.Group or ContextRowKind.Prompt or ContextRowKind.OffGroups:
                if (!row.Expandable)
                {
                    return InfoStopResult.Stay;
                }

                string key = row.Kind switch { ContextRowKind.Prompt => UsageText.PromptLabel, ContextRowKind.OffGroups => UsageText.OffLabel, _ => row.Label };
                if (!_usageExpanded.Remove(key))
                {
                    _usageExpanded.Add(key);
                }

                _usageFacts = null;
                return InfoStopResult.Stay;
            case ContextRowKind.Tool when row.Parent is { } parent:
                _usageExpanded.Remove(parent);
                _usageFacts = null;
                int at = UsageStopsOf(UsageFactsNow()).FindIndex(r => r.Kind == ContextRowKind.Group && r.Label == parent && r.UnderOff == row.UnderOff);
                return at >= 0 ? InfoStopResult.StayAt(at) : InfoStopResult.Stay;
            case ContextRowKind.Section:
                // Skills, Memory and the project notes have tabs of their own (2026-11-07, 2026-11-28 Items #9 and #18); every other section is
                // read on the Prompt tab.
                return row.Label switch
                {
                    SystemPromptSummary.SkillsLabel => InfoStopResult.ShowTab(UsageText.SkillsTabIndex),
                    SystemPromptSummary.MemoryLabel => InfoStopResult.ShowTab(UsageText.MemoryTabIndex),
                    SystemPromptSummary.ProjectNotesLabel => InfoStopResult.ShowTab(UsageText.ProjectTabIndex),
                    _ => InfoStopResult.ShowTab(UsageText.PromptTabIndex, SectionRule.Lead + " " + row.Label),
                };
            case ContextRowKind.Tools or ContextRowKind.History or ContextRowKind.Thinking:
                return InfoStopResult.Close;
            default:
                return InfoStopResult.Stay;
        }
    }

    /// <summary>
    /// Space on a tool row (2026-11-28, Item #1 of the /usage cleanup): the tool switched in /tools' list as its Offered tab switches it
    /// (<see cref="ToolsText.Flip"/>, its notice to the screen's lines), refused for a tool a private conversation withholds and one with no
    /// switch of its own (the Ralph, plan and audit tools, which /tools doesn't list). Read at the next turn, so nothing is owed.
    /// </summary>
    private void UsageFlipTool(ContextTool tool, INoticeSink sink, INoticeSink flipped)
    {
        if (tool.Withheld)
        {
            sink.Notice(ToolsText.WithheldNotice(tool.Name));
            return;
        }

        if (!tool.Switchable)
        {
            sink.Notice(UsageText.NoSwitchNotice(tool.Name, UsageText.ToolsCommand));
            return;
        }

        bool on = ToolsText.DisabledSet(_settings.Current.ToolsDisabled).Contains(tool.Name);   // off now → on
        _settings.Update(d => d.ToolsDisabled = ToolsText.Flip(d.ToolsDisabled, tool.Name));
        flipped.Notice(ToolsText.FlippedNotice(tool.Name, on));   // the screen's lines alone: the row shows it (2026-11-28, Item #5)
        _usageFacts = null;
    }

    /// <summary>
    /// A group switched from the tab: listed dimmed when it isn't <paramref name="live"/> (switched off, or an MCP server whose connect failed,
    /// 2026-11-27, the last-3 review's #41), and closed (2026-11-28); dropped from the list when it is; the facts read again.
    /// </summary>
    private void Switched(ContextToolGroup group, bool live)
    {
        _usageSwitchedOff.RemoveAll(g => g.Label == group.Label);
        if (!live)
        {
            _usageSwitchedOff.Add(group);
            _usageExpanded.Remove(group.Label);   // a group switched off closes (2026-11-28)
        }

        _usageFacts = null;
    }

    /// <summary>
    /// An MCP server on or off from the Context tab, as /mcp's Servers tab flips it: saved, then disconnected or connected. Whether the server
    /// is live after it (2026-11-27, the last-3 review's #41): false after a stop; after a start, whether it connected. A start that failed or
    /// was cancelled saves the server off again, so the dimmed row is true to the saved state and Space tries the connect again; a cancel
    /// is rethrown after that.
    /// </summary>
    /// <remarks>
    /// <paramref name="flipped"/> takes the flipped line alone (2026-11-28, Item #5 of the /usage cleanup: the screen's lines, the row showing
    /// the change); stopped, connecting, connected and failed go to <paramref name="sink"/>, the pane's status line too.
    /// </remarks>
    private async Task<bool> FlipMcpServerAsync(string name, INoticeSink sink, INoticeSink flipped, CancellationToken cancellationToken)
    {
        bool on = ToolsText.DisabledSet(_settings.Current.McpServersDisabled).Contains(name);
        _settings.Update(d => d.McpServersDisabled = ToolsText.Flip(d.McpServersDisabled, name));
        flipped.Notice(McpText.ServerFlippedNotice(name, on));
        if (!on)
        {
            await _mcp.DisconnectServerAsync(name).ConfigureAwait(false);
            sink.Notice(McpText.StoppedNotice(name));
            return false;
        }

        void Undo() => _settings.Update(d => d.McpServersDisabled = ToolsText.Flip(d.McpServersDisabled, name));
        sink.Notice(McpText.ConnectingNotice(name));
        bool connected;
        try
        {
            connected = await _mcp.ConnectServerAsync(name, _effective(), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Undo();
            throw;
        }

        var after = _mcp.Servers.FirstOrDefault(s => s.Name == name);
        if (connected && after is { State: McpState.Connected })
        {
            sink.Notice(McpText.ConnectedNotice(name, after.Tools.Count));
            return true;
        }

        Undo();
        sink.Error(McpText.FailedNotice(name, after?.Detail ?? ""));
        return false;
    }

    /// <summary>
    /// What a jump's pane owes, carried out (2026-11-27, the last-3 review's #9, #16, #28): handed over under a reply (null on a profile
    /// switch, which ends the visit); at the idle line through <see cref="ApplyMenuChangesAsync"/>, a profile switch ending the visit with the
    /// old profile's owed reconnect dropped. The tab to open again, or null.
    /// </summary>
    private async Task<int?> UsageAfterJumpAsync(SettingsChanges changes, ReplyRun reply, EmbeddedLlm.EmbeddedModel? embedded, CancellationToken cancellationToken)
    {
        if (reply.Ended.CanBeCanceled)
        {
            HandOver(reply, changes, embedded);
            return changes.HasFlag(SettingsChanges.Profile) ? null : UsageText.ContextTabIndex;
        }

        if (changes.HasFlag(SettingsChanges.Profile))
        {
            _usageChanges = SettingsChanges.None;   // the old profile's reconnect is moot: the switch reconnects everything
        }

        await ApplyMenuChangesAsync(changes, embedded, cancellationToken).ConfigureAwait(false);
        return changes.HasFlag(SettingsChanges.Profile) ? null : UsageText.ContextTabIndex;
    }

    /// <summary>
    /// Enter's place for a row (2026-11-27), the pane closed: the Tools tab, /compact after a yes (deferred to the idle line under a reply),
    /// /settings' search on <c>LLM preserve thinking</c> (never <c>open:</c>, which would flip it). The tab to open again, or null when a
    /// profile switch ended the visit. A group's Enter (its switch in /tools, /mcp) and the System prompt's (the Prompt tab) left on
    /// 2026-11-28 (Item #1 of the /usage cleanup, the user's call): both open in place now.
    /// </summary>
    private async Task<int?> UsageJumpAsync(ContextRow row, ReplyRun reply, CancellationToken cancellationToken)
    {
        switch (row.Label)
        {
            case UsageText.ToolsLabel:
                return UsageText.ToolsTabIndex;
            case UsageText.HistoryLabel:
                if (await ConfirmAsync(UsageText.CompactQuestion, cancellationToken).ConfigureAwait(false))
                {
                    if (_turnRunning)
                    {
                        // A yes under a reply waits for its end as a typed /compact does (MidTurnClass.Deferred): the same notice, queued or pending.
                        var submitted = new SubmittedLine(UsageText.CompactCommand, UsageText.CompactCommand, [], UsageText.CompactCommand);
                        Post(() => _transcript.Notice(MidTurnDeferredNotice(UsageText.CompactCommand)));
                        if (_botChatRunning || !QueueLine(submitted))
                        {
                            Pend(submitted);
                        }
                    }
                    else
                    {
                        await CompactAsync(null, null, cancellationToken).ConfigureAwait(false);
                    }
                }

                return UsageText.ContextTabIndex;
            case UsageText.ThinkingLabel:
                // The setting's own page since 2026-11-28 (Item #3 of the /usage cleanup, the user's ask), not /settings searched for it;
                // through UsageAfterJumpAsync still (2026-11-27, the last-3 review's #28).
                var settings = await _menu.ShowToggleAsync(SettingsField.LlmPreserveThinking, cancellationToken, reply).ConfigureAwait(false);
                return await UsageAfterJumpAsync(settings, reply, reply.Running ? null : _menu.TakePendingEmbeddedModel(), cancellationToken).ConfigureAwait(false);
            default:
                return UsageText.ContextTabIndex;
        }
    }
}
