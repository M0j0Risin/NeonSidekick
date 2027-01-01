using Microsoft.Extensions.AI;
using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.App;

// ── /usage's Context tab (2026-11-01, feature idea #1) ───────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The model line's server word (2026-12-05): the live URL's kind (an idle-unloaded embedded model's sentinel included), never the saved
    /// Model › Server, which a blank scan leaves blank; a remote server by its host, a Docker one with its engine (<see cref="UsageText.ServerWordFor"/>,
    /// 2026-12-06). The model beside it is the status bar's, <see cref="LlmSession.ShownModelId"/>.
    /// </summary>
    private string? UsageServerWord() => UsageText.ServerWordFor(_session.ShownBaseUrl, _session.ShownDockerEngine);

    /// <summary>
    /// The running embedded server's KV cache precision, <c>16-bit</c>, <c>8-bit</c> or <c>4-bit</c>, set or picked by <c>fit</c> (2026-12-04, the
    /// user's asks: before the count on <c>/usage › Context</c> and before the window in <c>/bench</c>'s heading); null while this conversation
    /// isn't on the embedded server. The last load's while the model sleeps (2027-01-01, <see cref="LlmSession.ShownKv"/>).
    /// </summary>
    private string? EmbeddedKvWord() =>
        _session.ShownKv is { } kv && EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(_session.ShownBaseUrl) ? EmbeddedLlm.EmbeddedKvCache.Word(kv.Precision) : null;

    /// <summary>
    /// What the <c>/usage</c> Context tab shows (2026-11-01), read as the next turn would build it and with none of a turn's side effects:
    /// the system prompt's sections (<see cref="SystemPromptSummary.PromptSections"/>, what the Prompt and Skills tabs show), the offered tool groups
    /// (<see cref="ToolGroups"/>, the Tools tab), and the history's breakdown with the thinking the next request sends back
    /// (none of an earlier turn's unless <c>Model › Preserve thinking</c> is on, since the next request starts a turn). While a reply runs the
    /// history is the turn's own list, appended to without a lock, so it is not read (2026-11-02, the review): the tab shows the main
    /// assistant's <see cref="Assistant.LastSentEstimate"/> (marked as last sent), else works the history out from the server's count. The
    /// settings and the <c>/tools</c> list are read once, for the prompt and the groups alike. Since 2026-11-28 (Item #1 of the /usage cleanup)
    /// each group carries its tools, the offered ones and those switched off in /tools, for an open row; the prompt sentences a switch takes
    /// out are no longer worked out (a group's share is its own tokens, Item #2).
    /// </summary>
    private ContextFacts ContextFacts()
    {
        var effective = _effective();
        var url = _session.Endpoint?.BaseUrl;
        var wire = Assistant.ThinkingWireFor(url, _session.Endpoint?.ModelId);
        bool inFlightOnly = wire == Assistant.ThinkingWire.InFlightOnly;
        bool preserve = wire == Assistant.ThinkingWire.EveryTurn || effective.LlmPreserveThinking;   // an every-turn wire sends it back whatever the setting says
        // The Claude Code server (2026-12-11, the user's ask): the app writes the prompt and offers the tools, so they're broken down as anywhere;
        // the conversation is the CLI's own, the last request's count less the two (no history estimate, no scaling).
        bool claudeCode = ClaudeCliEndpoint.IsClaudeCli(url);
        var disabled = TurnDisabled(effective);
        var promptFacts = SystemPromptFacts(effective, disabled);
        var prompt = PromptParts(promptFacts);
        // The pinned favorites set (2026-11-29, S3): its own row, so its tokens aren't spread over the others when they're scaled.
        string? pinnedRow = null;
        if (_pinned is { } pinnedSet && PinnedPartsQuiet().Parts is { } pinnedParts)   // review #12: no warning from a look
        {
            pinnedRow = Favorites.FavoritesText.UsagePinned(pinnedSet.Name, pinnedSet.Paths.Count);
            prompt.Add((pinnedRow, Assistant.PinnedTokens(pinnedParts)));
        }
        var tools = UsageToolLists(effective);
        var groups = ToolGroups(effective, disabled).Select(g => UsageGroup(g, tools)).ToList();
        string? noTools = groups.Count == 0 ? SystemPromptSummary.NoToolsLine(effective.LlmOfferTools) : null;
        ConversationCompactor.TokenEstimate? history = null;
        bool asSent = false;
        long thinkingGap = 0;
        UsageHistoryParts? parts = null;
        // By the reply, not the turn (2026-11-02, review P11-1): a turn waiting on a watch alone has no request in flight, so the whole history
        // is what the next one sends, not "as last sent".
        if (!claudeCode && !_replyRunning)
        {
            var list = _session.History.Messages;
            int thinkingFrom = preserve && !inFlightOnly ? 0 : list.Count;
            history = ConversationCompactor.Estimate(list, thinkingFrom);
            parts = UsageHistoryPartsOf(list, thinkingFrom, effective);

            // The last turn's thinking, which its counted request carried (within the turn, and its reply's reasoning as output) but the
            // next request drops (2026-11-29, the review's #3): allowed for when the estimate is held against the count.
            if (thinkingFrom > 0)
            {
                thinkingGap = ConversationCompactor.Estimate(list, ConversationHistory.InFlightStart(list)).ThinkingTokens;
            }
        }
        else if (!claudeCode && _session.Assistant?.LastSentEstimate is { } sent)
        {
            history = sent;
            asSent = true;
        }

        var usage = _session.Usage;
        long counted = usage.LastRequest.Total;
        var lastCounted = _session.ShownCounted;   // kept while the model sleeps (2027-01-01), as the window and the KV cache are
        bool ownCount = lastCounted?.Usage == usage.LastRequest;
        var facts = new ContextFacts(_session.ShownContextLength, counted, prompt, groups, noTools, history, _session.History.TurnCount, preserve,
            ClaudeCode: claudeCode, ModelId: EmbeddedAlias(_session.ShownBaseUrl, _session.ShownModelId) is { } alias ? ModelNames.AliasId(alias) : _session.ShownModelId,
            Server: UsageServerWord())
        {
            PlanLimits = PlanLimitRows(),
            SkillParts = UsageSkillParts(promptFacts),
            HistoryTools = parts?.Tools,
            HistoryCallTools = parts?.CallTools,
            HistorySkillLoads = parts?.SkillLoads,
            HistoryTurns = parts?.Turns,
            HistoryPictures = parts?.Pictures,
            PinnedRow = pinnedRow,
            HistoryOpening = parts?.Opening ?? false,
            HistoryCalls = parts?.Calls ?? 0,
            HistoryResults = parts?.Results ?? 0,
            PruneFrees = parts?.PruneFrees ?? 0,
            KeepRecent = effective.LlmCompactKeepRecent,
            CompactMode = CompactType.Resolve(effective),
            InFlightOnly = inFlightOnly,
            AsLastSent = asSent,
            ReplyRunning = _replyRunning,
            Sent = !usage.Conversation.IsEmpty,
            PreviousModel = counted > 0 && usage.HintHidden && !ownCount,   // a failed reload hides the tally too, the count still this model's (2027-01-01)
            Asleep = _session.ShownUnloaded,
            // The embedded server's cache precision before the count (2026-12-04, the user's ask), only while this conversation runs on it.
            KvCache = EmbeddedKvWord(),
            CountMatches = claudeCode && counted > 0,   // the count is the figure: nothing estimated to hold against it
        };

        if (claudeCode)
        {
            return facts;
        }

        // Scaled to the server's count of the last request (2026-11-28, Item #2 of the /usage cleanup): what the app estimated that request
        // at, its frame and its history, as the main assistant published them with its count (2026-11-29, the review's #1: the counted
        // request's own pair, and only while its count is still the tally's last; a compact, rewind, new conversation or other request
        // since drops the scale).
        if (counted <= 0 || lastCounted is not { } last || !ownCount)
        {
            // No count to scale by: the server's count of the next request, asked as /usage opened (2026-12-25), else the estimate.
            return _usageAhead is { } ahead ? UsageText.CountedAhead(facts, ahead.Count, ahead.Basis, ahead.Exact) : facts;
        }

        return UsageText.Calibrated(facts, last.Usage.Input, last.Frame + last.History.Total, thinkingGap);
    }

    /// <summary>The next request as the server counted it when <c>/usage</c> opened (2026-12-25), with the app's estimate of the same request; null: not asked or no answer.</summary>
    private (long Count, long Basis, bool Exact)? _usageAhead;

    /// <summary>The longest <c>/usage</c> waits for that count; the pane never redraws under the reader.</summary>
    internal static readonly TimeSpan UsageAheadWait = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Asks the server to count the next request (2026-12-25, the user's ask: put its tokenizer to use), once as <c>/usage</c> opens and only when no
    /// counted request is there to scale by: a new or resumed conversation, after <c>/model</c>, <c>/compact</c> or <c>/rewind</c>. Never under a reply,
    /// on the Claude Code server, or with the model unloaded. The count goes to <c>/usage</c> alone, never into the tally.
    /// </summary>
    private async Task CountUsageAheadAsync(CancellationToken cancellationToken)
    {
        _usageAhead = null;
        if (_session.Assistant is not { } assistant || _replyRunning || _turnRunning || _session.ShownUnloaded || ClaudeCliEndpoint.IsClaudeCli(_session.Endpoint?.BaseUrl)
            || !assistant.CanCountRequests || (_session.Usage.LastRequest is { Total: > 0 } counted && assistant.LastCounted is { } last && last.Usage == counted))
        {
            return;
        }

        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(UsageAheadWait);
            PrepareTurnAhead(assistant, _effective());
            _usageAhead = await assistant.CountNextRequestAsync(wait.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            DiagnosticLog.Debug(UsageCategory, "The next request couldn't be counted: " + ex.Message);
        }
    }

    /// <summary>The Claude Code plan's limits as <c>/usage</c>'s rows (2026-12-11, the user's ask), in this PC's time; none before any process reported them.</summary>
    private IReadOnlyList<(string Label, string Value)> PlanLimitRows() =>
        _session.PlanLimits.Latest is { } limit ? ClaudeCliText.PlanRows(limit, _time.GetUtcNow(), _time.LocalTimeZone) : [];

    /// <summary>
    /// The tool lists an open Context row reads (2026-11-28): every group as <c>/tools</c> lists it (by label), every MCP server's tools, the
    /// names with a switch of their own (listed by /tools or /mcp), the ones switched off in /tools and the ones a private conversation withholds.
    /// </summary>
    private sealed record UsageTools(IReadOnlyDictionary<string, ToolGroup> All, IReadOnlyList<McpServerTools> Mcp, IReadOnlySet<string> Switchable, IReadOnlySet<string> Off, IReadOnlySet<string> Withheld);

    private UsageTools UsageToolLists(Settings.AppSettingsData effective)
    {
        var off = ToolsText.DisabledSet(effective.ToolsDisabled);
        // skillInstalled: true (2026-11-28): only the tools' names and switches are read here, so no skill scan.
        var all = ToolsGroups(effective, off, skillInstalled: true);
        var mcp = _mcp.ServerTools;
        var switchable = new HashSet<string>(all.SelectMany(g => g.Tools).Select(t => t.Name), StringComparer.Ordinal);
        switchable.UnionWith(mcp.SelectMany(s => s.Tools).Select(t => t.Name));
        var byLabel = new Dictionary<string, ToolGroup>(StringComparer.Ordinal);
        foreach (var group in all)
        {
            byLabel.TryAdd(group.Label, group);
        }

        return new UsageTools(byLabel, mcp, switchable, off, WithheldNow(effective));
    }

    /// <summary>
    /// One offered group for the Context tab (2026-11-28): its offered tools, then its tools switched off in /tools (an MCP server's from the
    /// server's own list), each with its tokens as the wire would send it.
    /// </summary>
    private static ContextToolGroup UsageGroup(ToolGroup group, UsageTools tools)
    {
        var (listed, server, _) = UsageListed(group.Label, tools);
        var offered = group.Tools.Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), false, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name))).ToList();
        var names = new HashSet<string>(offered.Select(t => t.Name), StringComparer.Ordinal);
        var off = listed.Where(t => tools.Off.Contains(t.Name) && names.Add(t.Name))
            .Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name)));
        // A group only a mode offers (2026-11-29, the review's #13): no server, no switch, and /tools doesn't list it.
        bool modeOnly = server is null && group.Switch is null && !tools.All.ContainsKey(group.Label);
        return new ContextToolGroup(group.Label, group.Tools.Count, group.Tools.Sum(ConversationCompactor.ToolTokens), group.Switch, server) { ToolList = [.. offered, .. off], ModeOnly = modeOnly };
    }

    /// <summary>
    /// A group's whole list by its label (2026-11-29, the review of 48472034's #12, one lookup for an offered group and an emptied one): an
    /// MCP server's from the server's own list, with the server it is (Space switches that server alone, never the shared McpServers) and
    /// McpServers for its switch; any other from /tools' list, with its switch; nothing for a label neither holds.
    /// </summary>
    private static (IReadOnlyList<AIFunction> Listed, string? Server, SettingsField? Switch) UsageListed(string label, UsageTools tools)
    {
        if (label.StartsWith(SystemPromptSummary.McpGroupPrefix, StringComparison.Ordinal))
        {
            string server = label[SystemPromptSummary.McpGroupPrefix.Length..];
            return (tools.Mcp.FirstOrDefault(s => s.Name == server)?.Tools ?? [], server, SettingsField.McpServers);
        }

        return tools.All.TryGetValue(label, out var whole) ? (whole.Tools, null, whole.Switch) : ([], null, null);
    }

    /// <summary>
    /// The groups for the Context tab's Off row (2026-11-28, the user's call), worked out once at a visit's start: those off because their own
    /// on/off switch is off and which that switch alone would offer (the turn's groups rebuilt over a copy of the settings with it on, each at
    /// what it would cost), and those whose switch is on but every tool is switched off in /tools (the cost of all of them). Groups off for
    /// another reason (no connection, nothing on this system) are left to /tools, and an MCP server off before the visit to /mcp.
    /// </summary>
    private List<ContextToolGroup> UsageOffGroups()
    {
        var effective = _effective();
        var tools = UsageToolLists(effective);
        var disabled = TurnDisabled(effective);
        var offered = new HashSet<string>(ToolGroups(effective, disabled).Select(g => g.Label), StringComparer.Ordinal);
        var groups = new List<ContextToolGroup>();
        foreach (var group in tools.All.Values)
        {
            if (offered.Contains(group.Label) || group.Tools.Count == 0)
            {
                continue;
            }

            bool allOffByName = group.Tools.All(t => tools.Off.Contains(t.Name));
            var names = group.Tools.Select(t => t.Name).ToList();
            if (group.Switch is { } field && SettingsMenu.IsToggle(field) && !SettingsMenu.IsOn(field, effective))
            {
                var copy = Settings.AppSettings.Copy(effective);
                SettingsMenu.SetToggle(field, copy, true);
                if (ToolGroups(copy, TurnDisabled(copy)).FirstOrDefault(g => g.Label == group.Label) is { } on)
                {
                    groups.Add(UsageGroup(on, tools));
                }
                else if (allOffByName)
                {
                    // Its switch off and every tool off by name too (2026-11-29, the review's #61, the user's call D3): offered with both
                    // back on? Then one Space turns on both, and Space again switches both off. Only as this second try, so a group with
                    // some tools still on is listed by the switch alone, as above.
                    copy.ToolsDisabled = ToolsText.SetAll(copy.ToolsDisabled, names, off: false);
                    if (ToolGroups(copy, TurnDisabled(copy)).Any(g => g.Label == group.Label))
                    {
                        groups.Add(AllToolsOffEntry(group, tools, switchOff: true));
                    }
                }
            }
            else if (allOffByName)
            {
                // Every tool switched off by name: offered with them back on? Only the group's names come out of the saved list (2026-11-29,
                // the review's #37): the plan, audit and project-init bans stay, as TurnDisabled adds them.
                var copy = Settings.AppSettings.Copy(effective);
                copy.ToolsDisabled = ToolsText.SetAll(copy.ToolsDisabled, names, off: false);
                if (ToolGroups(copy, TurnDisabled(copy)).Any(g => g.Label == group.Label))
                {
                    groups.Add(AllToolsOffEntry(group, tools, switchOff: false));
                }
            }
        }

        return groups;
    }

    /// <summary>An Off group whose tools are all off by name: each tool off, the cost of all of them (<see cref="ContextToolGroup.AllToolsOff"/>).</summary>
    private static ContextToolGroup AllToolsOffEntry(ToolGroup group, UsageTools tools, bool switchOff)
    {
        var list = group.Tools.Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, true, tools.Withheld.Contains(t.Name))).ToList();
        return new ContextToolGroup(group.Label, group.Tools.Count, list.Sum(t => t.Tokens), group.Switch) { ToolList = list, AllToolsOff = true, SwitchOff = switchOff };
    }

    /// <summary>
    /// The groups listed when the visit began whose every tool was switched off since (2026-11-28): each kept in place at 0, dimmed, its tools
    /// open for Space to turn back on. Built from <c>/tools</c>' list, as <see cref="UsageGroup"/> lists an offered group's off tools, an MCP
    /// server's from its own list (2026-11-29, the review's #12), so its row and server stay.
    /// </summary>
    private List<ContextToolGroup> UsageEmptied(IReadOnlyList<string> listed, IReadOnlyList<ContextToolGroup> now, IReadOnlyList<ContextToolGroup> already)
    {
        var tools = UsageToolLists(_effective());
        var emptied = new List<ContextToolGroup>();
        foreach (string label in listed)
        {
            if (now.Any(g => g.Label == label) || already.Any(g => g.Label == label))
            {
                continue;
            }

            var (whole, server, field) = UsageListed(label, tools);
            var list = whole.Where(t => tools.Off.Contains(t.Name)).Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name))).ToList();
            if (list.Count > 0)
            {
                emptied.Add(new ContextToolGroup(label, 0, 0, field, server) { ToolList = list, Emptied = true });
            }
        }

        return emptied;
    }
    /// <summary>History's parts read at idle (2026-11-29, Item #31): by tool, by turn, the calls and results counted and a prune's dry run.</summary>
    private sealed record UsageHistoryParts(
        IReadOnlyList<ContextHistoryTool> Tools, IReadOnlyList<ContextTurn> Turns, bool Opening, int Calls, int Results, long PruneFrees)
    {
        /// <summary>The tool calls by tool (2026-11-30, the user's pick: Tool calls opens by tool too).</summary>
        public IReadOnlyList<ContextHistoryTool> CallTools { get; init; } = [];

        /// <summary>The pictures, oldest first (2026-12-01, the user's ask: Pictures opens into each one).</summary>
        public IReadOnlyList<ContextPicture> Pictures { get; init; } = [];

        /// <summary>What it holds of each skill (2026-12-02, the user's ask: only what's loaded).</summary>
        public IReadOnlyList<ContextSkillLoad> SkillLoads { get; init; } = [];
    }

    /// <summary>
    /// History's parts (2026-11-29, Item #31, the user's picks): the tool results by tool, each turn <c>/rewind</c> offers with its own estimate
    /// (a compact's summary turn with no <see cref="RewindTurn"/>), whether messages sit before the first turn, the calls and results, and what
    /// a prune would free now. Read at idle only, as the history is the turn's own list.
    /// </summary>
    private static UsageHistoryParts UsageHistoryPartsOf(IReadOnlyList<ChatMessage> list, int thinkingFrom, Settings.AppSettingsData effective)
    {
        var tools = ConversationCompactor.ResultsByTool(list)
            .Select(t => new ContextHistoryTool(t.Tool, t.Results, t.Chars / ConversationCompactor.CharsPerToken))
            .ToList();
        var spans = ConversationRewind.Spans(list);
        var turns = new List<ContextTurn>(spans.Count);
        foreach (var (start, end, turn) in spans)
        {
            var slice = list.Skip(start).Take(end - start).ToList();
            turns.Add(new ContextTurn(turn, ConversationCompactor.Estimate(slice, Math.Max(0, thinkingFrom - start)).HistoryTokens));
        }

        int calls = list.Sum(m => m.Contents.Count(c => c is FunctionCallContent));
        int results = list.Sum(m => m.Contents.Count(c => c is FunctionResultContent));
        long frees = ConversationCompactor.PruneFrees(list, effective.LlmCompactKeepRecent, Skills.SkillCompactMode.Resolve(effective));
        var callTools = ConversationCompactor.CallsByTool(list)
            .Select(t => new ContextHistoryTool(t.Tool, t.Calls, t.Chars / ConversationCompactor.CharsPerToken))
            .ToList();
        return new UsageHistoryParts(tools, turns, spans.Count > 0 && spans[0].Start > 0, calls, results, frees)
        {
            CallTools = callTools,
            Pictures = UsagePictures(list, spans, effective.LlmCompactKeepRecent),
            SkillLoads = UsageSkillLoads(list),
        };
    }

    /// <summary>
    /// What the history holds of each skill (2026-12-02, the user's ask: only what's loaded): every <c>load_skill</c> result by its skill and
    /// file (<see cref="Llm.Tools.LoadSkillTool.Loaded"/>; a pruned stub or an error is none), by skill, SKILL.md first, then the files by path;
    /// how many and their tokens together. Pure.
    /// </summary>
    internal static List<ContextSkillLoad> UsageSkillLoads(IReadOnlyList<ChatMessage> list)
    {
        var found = new Dictionary<(string Skill, string? Path), (int Count, long Chars)>();
        // Only load_skill's own results (2026-12-03, the review's #27): another tool's text that reads like one (a SKILL.md read with read_file) isn't a load.
        var names = ConversationCompactor.CallNames(list);
        foreach (var message in list.Where(m => m.Role == ChatRole.Tool))
        {
            foreach (var content in message.Contents)
            {
                if (content is FunctionResultContent { Result: string text } result
                    && result.CallId is { } callId && names.TryGetValue(callId, out string? tool) && tool == Llm.Tools.LoadSkillTool.ToolName
                    && Llm.Tools.LoadSkillTool.Loaded(text) is { } loaded)
                {
                    found.TryGetValue(loaded, out var was);
                    found[loaded] = (was.Count + 1, was.Chars + text.Length);
                }
            }
        }

        return [.. found
            .OrderBy(f => f.Key.Skill, StringComparer.Ordinal).ThenBy(f => f.Key.Path is not null).ThenBy(f => f.Key.Path, StringComparer.Ordinal)
            .Select(f => new ContextSkillLoad(f.Key.Skill, f.Key.Path, f.Value.Count, (long)(f.Value.Chars / ConversationCompactor.CharsPerToken)))];
    }

    /// <summary>
    /// Each picture in the history, oldest first (2026-12-01, the user's ask): its name, its turn by <paramref name="spans"/> (<c>/rewind</c>'s
    /// numbers), the tool a carrier credits (null for your own), a picture's tokens as the estimate counts them, and whether it sits in the
    /// last <paramref name="keepRecent"/> turns, which a prune keeps. An attached PDF isn't a picture here, as the estimate doesn't count it.
    /// </summary>
    internal static List<ContextPicture> UsagePictures(IReadOnlyList<ChatMessage> list, IReadOnlyList<(int Start, int End, RewindTurn? Turn)> spans, int keepRecent)
    {
        int recentFrom = ConversationCompactor.RecentFrom(list, keepRecent);
        var pictures = new List<ContextPicture>();
        for (int i = 0; i < list.Count; i++)
        {
            string? source = ConversationHistory.IsImageCarrier(list[i]) ? ConversationHistory.CarrierSource(list[i]) ?? Llm.Tools.ViewImageTool.ToolName : null;
            int turn = 0;
            foreach (var span in spans)
            {
                if (i >= span.Start && i < span.End)
                {
                    turn = span.Turn?.Number ?? 0;
                    break;
                }
            }

            foreach (var content in list[i].Contents)
            {
                if (ConversationCompactor.IsPicture(content))
                {
                    var part = (DataContent)content;
                    pictures.Add(new ContextPicture(UsageText.PictureName(part), turn, source ?? (ConversationHistory.McpLabel(part) is not null ? UsageText.McpPictureSource : null),
                        ConversationCompactor.PictureTokens, i >= recentFrom, part));
                }
            }
        }

        return pictures;
    }

    /// <summary>
    /// The Skills section's skills (2026-11-29, the user's ask): each skill in the catalog the turn sends, its tokens its own catalog entry's
    /// (the catalog with it less the empty one); none while the block isn't sent. What the history holds of each comes after (2026-12-02).
    /// </summary>
    private static List<ContextSkill> UsageSkillParts(SystemPromptFacts facts)
    {
        if (!SystemPromptSummary.SkillsSent(facts))
        {
            return [];
        }

        int empty = Skills.SkillsPrompt.Catalog([]).Length;
        return [.. SystemPromptSummary.SkillsShown(facts).Select(s => new ContextSkill(s, (long)((Skills.SkillsPrompt.Catalog([s]).Length - empty) / ConversationCompactor.CharsPerToken)))];
    }

    /// <summary>The system prompt's sections in it, as estimated tokens.</summary>
    private static List<(string Label, long Tokens)> PromptParts(SystemPromptFacts facts) =>
        SystemPromptSummary.PromptSections(facts)
            .Where(s => s.InPrompt)
            .Select(s => (s.Label, (long)(s.Body.Length / ConversationCompactor.CharsPerToken)))
            .ToList();

    /// <summary>
    /// The tab <c>/usage</c>'s argument names: 0 for none (Context since the merge, 2026-11-27), <see cref="UsageText.ContextTabIndex"/> (0 too) for <c>context</c>, and since
    /// 2026-11-07 (the user's ask: /sys' tabs folded in) the Prompt, Tools and Skills tabs for <c>prompt</c>, <c>tools</c> and <c>skills</c>;
    /// null for anything else. <c>sessions</c> (2026-12-04) the Sessions tab, though a typed <c>/usage sessions …</c> never reaches here:
    /// <see cref="SlashCommands.Parse"/> reads it as <c>/sessions …</c>. <c>database</c> (2026-12-06) the Database tab.
    /// </summary>
    internal static int? UsageTab(string args)
    {
        string word = args.Trim();
        return word.Length == 0 ? 0
            : string.Equals(word, UsageText.ContextWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ContextTabIndex
            : string.Equals(word, UsageText.SystemWord, StringComparison.OrdinalIgnoreCase) ? UsageText.PromptTabIndex   // its first sub-tab (2026-11-28)
            : string.Equals(word, UsageText.PromptWord, StringComparison.OrdinalIgnoreCase) ? UsageText.PromptTabIndex
            : string.Equals(word, UsageText.ToolsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ToolsTabIndex
            : string.Equals(word, UsageText.SkillsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.SkillsTabIndex
            : string.Equals(word, UsageText.MemoryWord, StringComparison.OrdinalIgnoreCase) ? UsageText.MemoryTabIndex   // 2026-11-28, Item #9
            : string.Equals(word, UsageText.ProjectWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ProjectTabIndex   // 2026-11-28, Item #18
            : string.Equals(word, UsageText.BenchWord, StringComparison.OrdinalIgnoreCase) ? UsageText.BenchTabIndex   // 2026-11-27
            : string.Equals(word, UsageText.SessionsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.SessionsTabIndex   // 2026-12-04; the parser reads a typed one as /sessions
            : string.Equals(word, UsageText.DatabaseWord, StringComparison.OrdinalIgnoreCase) ? UsageText.DatabaseTabIndex   // 2026-12-06
            : null;
    }
}

// ── The reply footer (2026-11-01, feature idea #4) ───────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// A tool's own time, for its result line (2026-11-01, the reply footer; from the Assistant's stamps since 2026-11-02, the review): its
    /// <see cref="TurnEvent.ToolResult.Took"/> less its <see cref="TurnEvent.ToolResult.Asked"/> (an approval, <c>ask_user</c>, answered
    /// here or on the page), which also goes to the turn's <see cref="_turnToolAsks"/>. With the footer on, outside a <c>/botchat</c> turn, a
    /// tool that took <see cref="UsageText.SlowTool"/> or more gets its suffix; never the shell family (its note has its time),
    /// <c>ask_user</c> (the time is the user's), the advisor (its own view) or a call never run. Null for none.
    /// </summary>
    private string? ToolTimeFor(TurnEvent.ToolResult result)
    {
        _turnToolAsks += result.Asked;
        if (result.Took is not { } took || !_effective().ReplyFooter || _botTurnRunning
            || ShellToolNames.Contains(result.Name)
            || string.Equals(result.Name, AskUserTool.ToolName, StringComparison.Ordinal)
            || string.Equals(result.Name, NeonAdvisorTool.ToolName, StringComparison.Ordinal))
        {
            return null;
        }

        var shown = took - result.Asked;
        return UsageText.ToolTime(shown < TimeSpan.Zero ? TimeSpan.Zero : shown);
    }

    /// <summary>
    /// The reply footer's line for a turn's end (2026-11-01), or null: only with <see cref="Settings.AppSettingsData.ReplyFooter"/> on, for a
    /// main-chat turn that stands (<see cref="TurnOutcome.Continue"/>, cancelled ones included, or <see cref="TurnOutcome.Interrupted"/>) and
    /// isn't an error alone. The time is the turn's wall time less the asks inside its tools.
    /// </summary>
    private string? ReplyFooter(bool mainChat, TurnOutcome outcome, bool errorOnly, long started, TurnTrace trace)
    {
        if (!mainChat || errorOnly || outcome is not (TurnOutcome.Continue or TurnOutcome.Interrupted) || !_effective().ReplyFooter)
        {
            return null;
        }

        var usage = _session.Usage.LastReply;
        var elapsed = _time.GetElapsedTime(started) - _turnToolAsks;
        return UsageText.Footer(new FooterFacts(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed, usage.Output, usage.TokensPerSecond, trace.ToolCalls,
            ModelNames.Shown(_session.Endpoint?.ModelId, EmbeddedAlias(_session.Endpoint?.BaseUrl, _session.Endpoint?.ModelId))));   // the status bar's name (2026-12-13)
    }
}
