using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── /usage › Context: what Space does on each row and the hint's keys for it (2026-11-28, Item #3 of the /usage cleanup) ─────────────

public static partial class UsageText
{
    /// <summary>
    /// What Space does on a Context row (2026-11-28, Item #3 of the /usage cleanup), one classifier for the handler and the hint
    /// (<see cref="SpaceFor"/>): only the first five switch something, and only they put <c>Space = on/off</c> in the hint.
    /// </summary>
    public enum ContextSpace
    {
        /// <summary>A group's own on/off switch flips.</summary>
        Flip,

        /// <summary>An MCP server's row: that server alone.</summary>
        McpFlip,

        /// <summary>One tool under an open group.</summary>
        ToolFlip,

        /// <summary>A group under Off whose tools were all switched off by name: they all come back, and go again.</summary>
        AllTools,

        /// <summary>A skill under the open Skills section (2026-11-29): it turns off or on, as <c>/skills</c>' disable row does.</summary>
        SkillFlip,

        /// <summary>Thinking: <c>Common › Preserve thinking</c> flips.</summary>
        Thinking,

        /// <summary>A row Space has nothing to do on (the System prompt, a section, Tools, the Off row).</summary>
        None,

        /// <summary>A group with no switch of its own (<see cref="NoSwitchNotice"/>, /tools).</summary>
        NoSwitch,

        /// <summary>The MCP resources group, which /mcp switches (<see cref="NoSwitchNotice"/>, /mcp).</summary>
        McpNoSwitch,

        /// <summary>A group whose switch has more than on and off (<see cref="NotASwitchNotice"/>).</summary>
        NotASwitch,

        /// <summary>A switch a running reply refuses (<see cref="SettingsMenu.NotWhileReplyRunsNotice"/>).</summary>
        NotNow,

        /// <summary>A tool a private conversation withholds (<see cref="ToolsText.WithheldNotice"/>).</summary>
        Withheld,

        /// <summary>A tool with no switch of its own (the Ralph, plan and audit tools, which /tools doesn't list).</summary>
        ToolNoSwitch,

        /// <summary>A group a mode alone offers (2026-11-29, the review's #13; <see cref="NoSwitchHereNotice"/>). After Thinking: it switches nothing.</summary>
        ModeOnly,

        /// <summary>A skill read from <c>.claude</c> (2026-11-29; <see cref="SkillNoSwitchNotice"/>): it has no off switch.</summary>
        SkillNoSwitch,

        /// <summary>
        /// History's Tool calls, Tool results or a tool's row (2026-11-29, Item #31, the user's pick): the prune's question; since 2026-12-01
        /// Pictures (the older turns' pictures) and a picture's row (that one). After Thinking, so the hint names it as <see cref="KeyPrune"/>,
        /// not as a switch.
        /// </summary>
        Prune,

        /// <summary>History (2026-12-01, the user's ask: the compact row gone): <c>/compact</c>'s yes/no, a yes under a reply deferred.</summary>
        Compact,

        /// <summary>The pinned favorites' row (2026-12-01, the user's ask): <c>/favorites unpin</c>, under a reply at its end.</summary>
        Unpin,
    }

    /// <summary>
    /// What Space does on <paramref name="row"/> (2026-11-28, Item #3 of the /usage cleanup, review 4's pass 8): in the order the handler used to
    /// decide it, an MCP server's row first (refused under a reply), then a group under Off with every tool off by name, the MCP resources
    /// group, no switch, more than on and off, a switch a reply refuses, else the flip. Pure.
    /// </summary>
    public static ContextSpace SpaceFor(ContextRow row, bool replyRunning)
    {
        ArgumentNullException.ThrowIfNull(row);
        switch (row.Kind)
        {
            case ContextRowKind.Thinking:
                return replyRunning && SettingsMenu.RefusedMidTurn(SettingsField.LlmPreserveThinking) ? ContextSpace.NotNow : ContextSpace.Thinking;
            case ContextRowKind.History:
                return ContextSpace.Compact;
            case ContextRowKind.Pinned:
                return ContextSpace.Unpin;
            case ContextRowKind.Tool when row.Tool is { } tool:
                return tool.Withheld ? ContextSpace.Withheld : !tool.Switchable ? ContextSpace.ToolNoSwitch : ContextSpace.ToolFlip;
            case ContextRowKind.HistoryTool:
            case ContextRowKind.HistorySkill:
            case ContextRowKind.HistoryPart when row.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults:
            case ContextRowKind.Pictures:
            case ContextRowKind.Picture:
                // A prune isn't deferred under a reply (the list may change by then): refused (2026-11-29, Item #31).
                return replyRunning ? ContextSpace.NotNow : ContextSpace.Prune;
            case ContextRowKind.Skill when row.Skill is { } skill:
                // A skill switches as /skills' disable row (2026-11-29, the user's pick), refused under a reply as the Skills pane refuses.
                return skill.Skill.Scope == Skills.SkillScope.External ? ContextSpace.SkillNoSwitch : replyRunning ? ContextSpace.NotNow : ContextSpace.SkillFlip;
            case ContextRowKind.Group when row.Group is { } group:
                // A group listed at the visit's start whose every tool went off since (2026-11-29, the review's #31): its tools come back,
                // an MCP server's too, never the server's own switch.
                if (group.Emptied)
                {
                    return ContextSpace.AllTools;
                }

                if (group.McpServer is not null)
                {
                    return replyRunning ? ContextSpace.NotNow : ContextSpace.McpFlip;
                }

                if (row.UnderOff && group.AllToolsOff)
                {
                    return ContextSpace.AllTools;
                }

                if (group.Switch == SettingsField.McpServers)
                {
                    return ContextSpace.McpNoSwitch;
                }

                if (group.ModeOnly)
                {
                    return ContextSpace.ModeOnly;
                }

                if (group.Switch is not { } field)
                {
                    return ContextSpace.NoSwitch;
                }

                if (!SettingsMenu.IsToggle(field))
                {
                    return ContextSpace.NotASwitch;
                }

                return replyRunning && SettingsMenu.RefusedMidTurn(field) ? ContextSpace.NotNow : ContextSpace.Flip;
            default:
                return ContextSpace.None;
        }
    }

    /// <summary>Whether Space switches something there, so the hint names it.</summary>
    public static bool SpaceSwitches(ContextSpace space) => space <= ContextSpace.Thinking;

    // The hint's words for a row's keys (2026-11-28, Item #3 of the /usage cleanup). Pinned.
    public const string KeySwitch = "Space = on/off";
    public const string KeyExpand = "Enter = expand";
    public const string KeyCollapse = "Enter = collapse";
    public const string KeyRead = "Enter = read";
    public const string KeyToolsTab = "Enter = Tools tab";
    public const string KeyCompact = "Space = compact";   // History's Space since 2026-12-01 (Enter on the compact row until then)
    public const string KeyChoose = "Enter = choose";

    /// <summary>The collapse-all key's hint part (2026-11-28), shown while something is open and the whole hint still fits.</summary>
    public static readonly string KeyCollapseAll = "Alt + " + FolderText.CollapseAllKey + " collapse all";   // Alt since 2026-12-09 (Item #11)

    /// <summary>The widest a hint may be (2026-10-16, the user's ask: every hint fits a 120-column window, less the Hints bar's cell).</summary>
    public const int HintCells = 119;

    /// <summary>
    /// The keys the hint names for <paramref name="row"/> (2026-11-28, Item #3 of the /usage cleanup, the user's call: the fixed
    /// <c>Space = on/off · Enter = open</c> was wrong on half the rows): Space only where it switches (<see cref="SpaceFor"/>), Enter by
    /// what it does there (a group switched off from the tab doesn't open, so it has none), and <see cref="KeyCollapseAll"/> while
    /// <paramref name="anyOpen"/>, left out wherever the whole hint would pass <see cref="HintCells"/> (the strip's button still offers it).
    /// Pure.
    /// </summary>
    public static string StopKeysFor(ContextRow row, bool replyRunning, bool anyOpen)
    {
        ArgumentNullException.ThrowIfNull(row);
        var parts = new List<string>(3);
        var space = SpaceFor(row, replyRunning);
        if (SpaceSwitches(space))
        {
            parts.Add(KeySwitch);
        }
        else if (space == ContextSpace.Prune)
        {
            // Space alone prunes since 2026-11-30 (the user's ask), Enter opening by tool; its words go where a reply refuses it.
            parts.Add(KeyPrune);
        }
        else if (space is ContextSpace.Compact or ContextSpace.Unpin)
        {
            // Under a reply too: both wait for its end (2026-12-01).
            parts.Add(space == ContextSpace.Compact ? KeyCompact : KeyUnpin);
        }

        // A group, the System prompt and the Off row by whether they open (2026-11-29, the review's #5): what Enter checks.
        string? enter = row.Kind switch
        {
            ContextRowKind.Group or ContextRowKind.Prompt or ContextRowKind.OffGroups => !row.Expandable ? null : row.Expanded ? KeyCollapse : KeyExpand,
            ContextRowKind.Tool => KeyCollapse,
            ContextRowKind.Section => row.Expandable ? row.Expanded ? KeyCollapse : KeyExpand : KeyRead,
            ContextRowKind.Skill => row.Expandable ? row.Expanded ? KeyCollapse : KeyExpand : KeyRead,
            ContextRowKind.SkillFile => row.File is { Path: null } ? KeyRead : KeyCollapse,
            ContextRowKind.Tools => KeyToolsTab,
            ContextRowKind.History => !row.Expandable ? null : row.Expanded ? KeyCollapse : KeyExpand,
            ContextRowKind.HistoryPart when row.Part is HistoryPartKind.Turns => row.Expanded ? KeyCollapse : KeyExpand,
            ContextRowKind.HistoryPart when row.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults => !row.Expandable ? null : row.Expanded ? KeyCollapse : KeyExpand,
            ContextRowKind.HistoryTool => !row.Expandable ? KeyCollapse : row.Expanded ? KeyCollapse : KeyExpand,   // load_skill opens by skill (2026-12-02)
            ContextRowKind.HistorySkill => KeyCollapse,
            ContextRowKind.Pictures => !row.Expandable ? null : row.Expanded ? KeyCollapse : KeyExpand,
            ContextRowKind.Picture => KeyCollapse,
            ContextRowKind.HistoryTurn => row.RewindBack is null ? null : KeyRewind,
            ContextRowKind.Thinking => KeyChoose,
            _ => null,
        };
        if (enter is not null)
        {
            parts.Add(enter);
        }

        string keys = string.Join(Sep, parts);
        if (anyOpen)
        {
            string with = keys.Length == 0 ? KeyCollapseAll : keys + Sep + KeyCollapseAll;
            if (TextCells.Width(InfoPane.StopsHint(with)) <= HintCells)
            {
                return with;
            }
        }

        return keys;
    }
}
