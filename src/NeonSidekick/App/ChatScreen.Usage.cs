using Microsoft.Extensions.AI;
using NeonSidekick.Claude;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.App;

// ── /usage's Context tab (2026-11-01, feature idea #1) ───────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// What the <c>/usage</c> Context tab shows (2026-11-01), read as the next turn would build it and with none of a turn's side effects:
    /// the system prompt's sections (<see cref="SystemPromptSummary.PromptSections"/>, what the Prompt and Skills tabs show), the offered tool groups
    /// (<see cref="ToolGroups"/>, the Tools tab), and the history's breakdown with the thinking the next request sends back
    /// (none of an earlier turn's unless <c>LLM preserve thinking</c> is on, since the next request starts a turn). While a reply runs the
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
        bool inFlightOnly = Assistant.InFlightOnlyWire(url);
        if (ClaudeCliEndpoint.IsClaudeCli(url))
        {
            return new ContextFacts(_session.ContextLength, 0, [], [], null, null, 0, effective.LlmPreserveThinking, ClaudeCode: true);
        }

        var disabled = TurnDisabled(effective);
        var promptFacts = SystemPromptFacts(effective, disabled);
        var prompt = PromptParts(promptFacts);
        var tools = UsageToolLists(effective);
        var groups = ToolGroups(effective, disabled).Select(g => UsageGroup(g, tools)).ToList();
        string? noTools = groups.Count == 0 ? SystemPromptSummary.NoToolsLine(effective.LlmOfferTools) : null;
        ConversationCompactor.TokenEstimate? history = null;
        bool asSent = false;
        // By the reply, not the turn (2026-11-02, review P11-1): a turn waiting on a watch alone has no request in flight, so the whole history
        // is what the next one sends, not "as last sent".
        if (!_replyRunning)
        {
            var list = _session.History.Messages;
            history = ConversationCompactor.Estimate(list, effective.LlmPreserveThinking && !inFlightOnly ? 0 : list.Count);
        }
        else if (_session.Assistant?.LastSentEstimate is { } sent)
        {
            history = sent;
            asSent = true;
        }

        var usage = _session.Usage;
        long counted = usage.LastRequest.Total;
        var facts = new ContextFacts(_session.ContextLength, counted, prompt, groups, noTools, history, _session.History.TurnCount, effective.LlmPreserveThinking)
        {
            InFlightOnly = inFlightOnly,
            AsLastSent = asSent,
            ReplyRunning = _replyRunning,
            Sent = !usage.Conversation.IsEmpty,
            PreviousModel = counted > 0 && usage.HintHidden,
        };

        // Scaled to the server's count of the last request (2026-11-28, Item #2 of the /usage cleanup): what the app estimated that request
        // at, its frame and its history, as the main assistant published them.
        var assistant = _session.Assistant;
        long? basis = assistant?.LastSentFrame is { } frame && assistant.LastSentEstimate is { } last ? frame + last.Total : null;
        return UsageText.Calibrated(facts, usage.LastRequest.Input, basis);
    }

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
        // The server an MCP row is (2026-11-27): Space switches that server alone, never the shared McpServers.
        string? server = group.Label.StartsWith(SystemPromptSummary.McpGroupPrefix, StringComparison.Ordinal) ? group.Label[SystemPromptSummary.McpGroupPrefix.Length..] : null;
        var offered = group.Tools.Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), false, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name))).ToList();
        var names = new HashSet<string>(offered.Select(t => t.Name), StringComparer.Ordinal);
        IEnumerable<AIFunction> listed = server is not null
            ? tools.Mcp.FirstOrDefault(s => s.Name == server)?.Tools ?? []
            : tools.All.TryGetValue(group.Label, out var whole) ? whole.Tools : [];
        var off = listed.Where(t => tools.Off.Contains(t.Name) && names.Add(t.Name))
            .Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name)));
        return new ContextToolGroup(group.Label, group.Tools.Count, group.Tools.Sum(ConversationCompactor.ToolTokens), group.Switch, server) { ToolList = [.. offered, .. off] };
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

            if (group.Switch is { } field && SettingsMenu.IsToggle(field) && !SettingsMenu.IsOn(field, effective))
            {
                var copy = Settings.AppSettings.Copy(effective);
                SettingsMenu.SetToggle(field, copy, true);
                if (ToolGroups(copy, TurnDisabled(copy)).FirstOrDefault(g => g.Label == group.Label) is { } on)
                {
                    groups.Add(UsageGroup(on, tools));
                }
            }
            else if (group.Tools.All(t => tools.Off.Contains(t.Name)))
            {
                // Every tool switched off by name: offered with them back on?
                var without = new HashSet<string>(disabled, StringComparer.Ordinal);
                without.ExceptWith(group.Tools.Select(t => t.Name));
                if (ToolGroups(effective, without).Any(g => g.Label == group.Label))
                {
                    var list = group.Tools.Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, true, tools.Withheld.Contains(t.Name))).ToList();
                    groups.Add(new ContextToolGroup(group.Label, group.Tools.Count, list.Sum(t => t.Tokens), group.Switch) { ToolList = list, AllToolsOff = true });
                }
            }
        }

        return groups;
    }

    /// <summary>
    /// The groups listed when the visit began whose every tool was switched off since (2026-11-28): each kept in place at 0, dimmed, its tools
    /// open for Space to turn back on. Built from <c>/tools</c>' list, as <see cref="UsageGroup"/> lists an offered group's off tools.
    /// </summary>
    private List<ContextToolGroup> UsageEmptied(IReadOnlyList<string> listed, IReadOnlyList<ContextToolGroup> now, IReadOnlyList<ContextToolGroup> already)
    {
        var tools = UsageToolLists(_effective());
        var emptied = new List<ContextToolGroup>();
        foreach (string label in listed)
        {
            if (now.Any(g => g.Label == label) || already.Any(g => g.Label == label) || !tools.All.TryGetValue(label, out var group))
            {
                continue;
            }

            var list = group.Tools.Where(t => tools.Off.Contains(t.Name)).Select(t => new ContextTool(t.Name, ConversationCompactor.ToolTokens(t), true, tools.Switchable.Contains(t.Name), tools.Withheld.Contains(t.Name))).ToList();
            if (list.Count > 0)
            {
                emptied.Add(new ContextToolGroup(label, 0, 0, group.Switch) { ToolList = list, Emptied = true });
            }
        }

        return emptied;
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
    /// null for anything else.
    /// </summary>
    internal static int? UsageTab(string args)
    {
        string word = args.Trim();
        return word.Length == 0 ? 0
            : string.Equals(word, UsageText.ContextWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ContextTabIndex
            : string.Equals(word, UsageText.AutomataWord, StringComparison.OrdinalIgnoreCase) ? UsageText.PromptTabIndex   // its first sub-tab (2026-11-28)
            : string.Equals(word, UsageText.PromptWord, StringComparison.OrdinalIgnoreCase) ? UsageText.PromptTabIndex
            : string.Equals(word, UsageText.ToolsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ToolsTabIndex
            : string.Equals(word, UsageText.SkillsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.SkillsTabIndex
            : string.Equals(word, UsageText.MemoryWord, StringComparison.OrdinalIgnoreCase) ? UsageText.MemoryTabIndex   // 2026-11-28, Item #9
            : string.Equals(word, UsageText.ProjectWord, StringComparison.OrdinalIgnoreCase) ? UsageText.ProjectTabIndex   // 2026-11-28, Item #18
            : string.Equals(word, UsageText.BenchWord, StringComparison.OrdinalIgnoreCase) ? UsageText.BenchTabIndex   // 2026-11-27
            : string.Equals(word, UsageText.ModelsWord, StringComparison.OrdinalIgnoreCase) ? UsageText.BenchTabIndex   // 2026-11-21, the Bench tab since 2026-11-27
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
        return UsageText.Footer(new FooterFacts(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed, usage.Output, usage.TokensPerSecond, trace.ToolCalls, _session.Endpoint?.ModelId));
    }
}
