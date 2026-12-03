using NeonSidekick.Help;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── The settings tabs' rows: sections, short names and the footer (2026-10-04, the UI review) ──

internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The section headings of the long tabs (2026-10-04, the UI review: General, LLM and Botchat were long flat lists whose runs the
    /// <see cref="TabFields"/> comment named but the pane never showed): each heading over the field it names, drawn as a
    /// <see cref="SectionRule"/> the cursor never rests on. The LLM tab's split (2026-10-10) kept its runs on Common, Connection
    /// over the URL now, and gave Http three of its own. Every other tab got its own later that day (the user's ask: the Anthropic
    /// tab ran the Claude Code server, <c>/claude</c> and the Anthropic API together with nothing saying whose row was whose, and
    /// the rest wanted the same look): Anthropic's Claude Code (the executable both read), Claude Code server, <c>/claude</c>
    /// command and Anthropic API; Embedded, Docker, OpenAI, TTS, STT, Sessions and Advisors in runs of their own, a few rows moved
    /// to sit under theirs (<see cref="TabFields"/>). Chat's Tool bars (2026-10-12, the user's ask) held the bar rows under
    /// Screen until 2026-11-21, when they became the Toolbars tab (the user's ask and headings): Bars over the five bars, Order over
    /// Toolbar order. Web UI's three runs (2026-10-16, the user's ask): Server, then Guardrails and Tabs, "The page" split into what the
    /// page may do and which tabs it shows. Common's Plan mode (2026-10-17, the user's ask): the gap review's two rows,
    /// <c>LLM plan gap passes</c> and <c>LLM plan gap clean passes</c>, between Tools and limits and Context (four since 2026-10-21, the
    /// first renamed <c>LLM plan gap max passes</c> and <c>LLM plan gap stop tone</c> last). Plan mode, Ralph loop and Code audit left
    /// Common for the Automation tab on 2026-10-21 (the user's ask), as they were, and their rows lost "LLM " the same day (<c>Plan gap max passes</c>…). TTS's first run is Text-to-speech and STT's
    /// Speech-to-text since the same day (the user's ask; Read aloud and Listening until then). Pinned.
    /// </summary>
    public static readonly IReadOnlyDictionary<SettingsTab, IReadOnlyList<(SettingsField First, string Title)>> TabSections =
        new Dictionary<SettingsTab, IReadOnlyList<(SettingsField First, string Title)>>
        {
            [SettingsTab.Chat] =
            [
                (SettingsField.Profile, "Who and where"),
                (SettingsField.QueueMode, "Input line"),
                (SettingsField.TranscriptMarkdown, "Transcript"),
                (SettingsField.Theme, "Screen"),
                (SettingsField.DraftEditor, "Outside apps"),
            ],
            [SettingsTab.Common] =
            [
                (SettingsField.LlmUrl, "Connection"),
                (SettingsField.LlmReasoning, "How it answers"),
                (SettingsField.LlmOfferTools, "Tools and limits"),
                (SettingsField.LlmContextLength, "Context"),
                (SettingsField.LlmPictureKeep, "Pictures and verbs"),
            ],
            [SettingsTab.Http] =
            [
                (SettingsField.LlmScanMode, "Connection"),
                (SettingsField.LlmPreserveThinking, "Thinking"),
                (SettingsField.LlmSampling, "Sampling"),
            ],
            [SettingsTab.Embedded] =
            [
                (SettingsField.EmbeddedLlmServer, "Server and models"),
                (SettingsField.EmbeddedBackend, "GPU and memory"),
                (SettingsField.EmbeddedVision, "Vision and drafting"),
            ],
            [SettingsTab.Docker] =
            [
                (SettingsField.DockerServers, "Containers"),
                (SettingsField.DockerServerStopTimeoutSeconds, "Starting and stopping"),
            ],
            [SettingsTab.Anthropic] =
            [
                (SettingsField.ClaudeCodeExecutable, "Claude Code"),
                (SettingsField.ClaudeCodeServer, "Claude Code server"),
                (SettingsField.ClaudeCodePermissions, "/claude command"),
                (SettingsField.AnthropicApi, "Anthropic API"),
            ],
            [SettingsTab.OpenAI] =
            [
                (SettingsField.OpenAIApi, "Connection"),
                (SettingsField.OpenAIApiMaxTokens, "Requests"),
            ],
            [SettingsTab.Automation] =
            [
                (SettingsField.PlanGapPasses, "Gap review"),   // "Plan mode" until 2026-11-23 (the user's ask: its rows are all Plan gap …, Confirm focus by change gone to its own heading); 2026-10-17, the user's ask: the gap review's two rows under a heading of their own (three since 2026-10-18, Plan gap ask user; four since 2026-10-21, Plan gap stop tone; "LLM plan gap …" until 2026-10-21); on Common until 2026-10-21
                (SettingsField.RalphLoopReviewer, "Ralph loop"),   // later on 2026-10-18: the loop's seven rows, a section of their own (they would swamp Plan mode's three, four since 2026-10-21)
                (SettingsField.CodeAuditPasses, "Code audit"),   // 2026-10-18, /code-audit's six rows after Plan mode (seven since 2026-10-21, Code audit stop tone; "LLM code audit …" until 2026-10-21)
                (SettingsField.ConfirmFocusByChange, "Gap reviews and audits"),   // 2026-11-23, the user's ask: the one row both read, out of Plan mode, under a heading that says so
            ],
            [SettingsTab.Tts] =
            [
                (SettingsField.TtsOutput, "Text-to-speech"),   // 2026-10-21, the user's ask; "Read aloud" until then
                (SettingsField.TtsVoicePreview, "Voices"),
            ],
            [SettingsTab.Stt] =
            [
                (SettingsField.SttInput, "Speech-to-text"),   // 2026-10-21, the user's ask; "Listening" until then
                (SettingsField.SttWake, "Wake word"),
                (SettingsField.SttInterrupt, "Interruptions"),
            ],
            [SettingsTab.Sessions] =
            [
                (SettingsField.SessionLogging, "Saving"),
                (SettingsField.SessionNamingMode, "Titles"),   // Search tool after it until 2026-11-21, when its rows went to /tools › Core › Sessions
                (SettingsField.PrivateAtStart, "Private"),   // 2026-11-25, the private-conversations plan
            ],
            [SettingsTab.BotChat] =
            [
                (SettingsField.BotChatLlmMode, "Models"),
                (SettingsField.BotChatLimitedComfyWorkflows, "Pictures"),   // Botchat ComfyUI enabled until 2026-10-27
                (SettingsField.BotChatNonTtsDelaySeconds, "Pace"),
                (SettingsField.BotChatLimitedTools, "Tools and skills"),
                (SettingsField.BotChatMemory, "Memory"),
                (SettingsField.BotChatVision, "Seeing"),
                (SettingsField.BotChatRecentContext, "Context"),
            ],
            [SettingsTab.WebUi] =
            [
                (SettingsField.WebUi, "Server"),
                (SettingsField.WebUiCommands, "Guardrails"),
                (SettingsField.WebUiProfileTheme, "Tabs"),
            ],
            [SettingsTab.Toolbars] =
            [
                (SettingsField.HintsBar, "Bars"),   // Chat's Tool bars until 2026-11-21
                (SettingsField.BarOrder, "Order"),
            ],
            [SettingsTab.Advisors] =
            [
                (SettingsField.Advisors, "The panel"),
                (SettingsField.AdvisorContext, "Each call"),
                (SettingsField.AdvisorThreadPairs, "Threads and servers"),
            ],
        };

    /// <summary>
    /// The section headings of <c>/tools</c>' menus, indexed like <see cref="ToolsTabFields"/> (2026-10-10, the user's ask: the
    /// <c>/settings</c> look on the other panes' menus): each heading over the field it names, every menu headed, even the short
    /// ones. The YouTube menu moved its autoplay and voice rows under the search rows to sit under Playing (the user's call, as
    /// <see cref="TabSections"/>' four tabs did). The File menu's Checkpoints section came on 2026-10-28 (the checkpoints plan, the user's ask),
    /// after the Recycle bin row it works with. The Web menu's metasearch section came on 2026-11-06 (the user's ask), under Search; since 2026-11-07 (the user's ask) it reads Metasearch, the switch has a section of its own at the top, and the SearXNG URL has one under Metasearch. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<(SettingsField First, string Title)>> ToolsMenuSections =
    [
        [(SettingsField.AskUser, "Questions"), (SettingsField.AskMaxQuestions, "Limits")],
        [(SettingsField.WebTools, "Web"), (SettingsField.WebBrowserMode, "Browser"), (SettingsField.WebSearchMethod, "Search"), (SettingsField.WebMetasearchEngines, "Metasearch"), (SettingsField.WebSearxngUrl, "SearXNG (external)"), (SettingsField.WebDownloadMaxMegabytes, "Downloads")],
        [(SettingsField.ShellCommandPolicy, "Policy"), (SettingsField.ShellPolice, "Police"), (SettingsField.ShellIsolation, "Isolation"), (SettingsField.ShellPreferNative, "Commands"), (SettingsField.ShellCodeLanguages, "Scripts")],
        [(SettingsField.FileTools, "Files"), (SettingsField.FileCheckpoints, "Checkpoints"), (SettingsField.FileTreeMaxLength, "/tree"), (SettingsField.FileMentionFolderMode, "Browsing"), (SettingsField.FileViewImageMaxPerCall, "Limits")],
        [(SettingsField.ImageTools, "Editing"), (SettingsField.ImageEditOutputFolder, "Folders")],
        [(SettingsField.UncTools, "Access"), (SettingsField.UncSharesOffered, "Shares")],
        [(SettingsField.PrintTools, "Printing"), (SettingsField.PrintDefaultPrinter, "Output")],
        [(SettingsField.CameraTools, "Shutter"), (SettingsField.CameraDevice, "Device"), (SettingsField.CameraOutputFolder, "Photos"), (SettingsField.CameraWatchSeconds, "Watch")],
        [(SettingsField.ScreenTools, "Capture"), (SettingsField.ScreenOutputFolder, "Pictures")],
        [(SettingsField.ObsidianTools, "Vault")],
        [(SettingsField.SqlTools, "Access"), (SettingsField.SqlConnectionsOffered, "Connections"), (SettingsField.SqlQueryMaxRows, "Queries")],
        [(SettingsField.MySqlTools, "Access"), (SettingsField.MySqlConnectionsOffered, "Connections"), (SettingsField.MySqlQueryMaxRows, "Queries")],
        [(SettingsField.SqliteTools, "Access"), (SettingsField.SqliteDatabasesOffered, "Databases"), (SettingsField.SqliteQueryMaxRows, "Queries")],
        [(SettingsField.PostgresTools, "Access"), (SettingsField.PostgresConnectionsOffered, "Connections"), (SettingsField.PostgresQueryMaxRows, "Queries")],
        [(SettingsField.OracleTools, "Access"), (SettingsField.OracleConnectionsOffered, "Connections"), (SettingsField.OracleQueryMaxRows, "Queries")],
        [(SettingsField.DockerTools, "Access"), (SettingsField.DockerEnginePipe, "Engine")],
        [(SettingsField.HomeAssistantTools, "Connection"), (SettingsField.HomeAssistantActionPolicy, "Requests")],
        [(SettingsField.ComfyTools, "Server"), (SettingsField.ComfyWorkflowsOffered, "Workflows"), (SettingsField.ComfyTimeoutSeconds, "Runs"), (SettingsField.ComfyPictureStrip, "Pictures")],
        [(SettingsField.YouTubeTools, "Connection"), (SettingsField.YouTubeSearchMaxResults, "Search"), (SettingsField.YouTubeOpenLinksIn, "Playing")],
        [(SettingsField.GitLibTools, "Tools"), (SettingsField.GitLibEmail, "Git identity · /gituser, isolated git")],
        [(SettingsField.ToolsDollarMention, "Mentions"), (SettingsField.ToolCollapseCount, "Folding"), (SettingsField.ShowFileDiffs, "Diffs")],
        [(SettingsField.ShoppingTools, "The list")],
        [(SettingsField.EventLogTools, "Access"), (SettingsField.EventLogComputersOffered, "Computers"), (SettingsField.EventLogMaxEvents, "Searches")],
        [(SettingsField.TimerTools, "Timers"), (SettingsField.TimerCommandPriority, "Timed prompts")],
        [(SettingsField.NetworkTools, "Access"), (SettingsField.NetworkMaxHostsPerTurn, "Budget"), (SettingsField.NetworkAllowedHosts, "Hosts")],
        [(SettingsField.ServiceTools, "Access"), (SettingsField.ServiceComputersOffered, "Computers")],
        [(SettingsField.TaskTools, "Access"), (SettingsField.TaskComputersOffered, "Computers")],
        [(SettingsField.DirectoryTools, "Access"), (SettingsField.DirectoryDomainsOffered, "Domains")],
        [(SettingsField.ClockTools, "Clock")],
        [(SettingsField.HelpTools, "Help")],
        [(SettingsField.MonitorTools, "Model"), (SettingsField.MonitorProfileSetup, "Setups")],
        [(SettingsField.DuckDbTools, "Access"), (SettingsField.DuckDbDatabasesOffered, "Databases"), (SettingsField.DuckDbQueryMaxRows, "Queries")],
        [(SettingsField.VideoTools, "Playing")],
        [(SettingsField.SessionTool, "Sessions")],   // 2026-11-21, one heading, as Clock's and Timers'
        [(SettingsField.AgentSkills, "Skills")],   // 2026-11-30, the user's pick; one heading since 2026-12-02 (the user's ask: Skill editor under it)
    ];

    /// <summary>
    /// The section headings of <c>/skills</c>' settings tabs, indexed like <see cref="SkillsTabFields"/> (2026-10-10, the user's ask):
    /// Options, then Reflection, whose sessions switch moved up under What it reads (the user's call). Since 2026-11-28 (Item #13 of the
    /// /usage cleanup, the user's pick) Reflection reads When it runs, What it reads, Effort, What it may change; Learning, What it reads,
    /// Pace and What it may change until then. Since 2026-11-30 Sources starts at Global skills (Agent skills went to <c>/tools</c> › Core › Skills),
    /// and Project file has its own Project notes heading (it reads the notes whatever Agent skills says). When it runs started at the tool-call
    /// threshold from 2026-11-30, while Reflection auto-run sat on <c>/tools</c>, and at Reflection auto-run again since 2026-12-02 (the user's ask). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<(SettingsField First, string Title)>> SkillsMenuSections =
    [
        [(SettingsField.GlobalSkills, "Sources"), (SettingsField.ProjectFile, "Project notes"), (SettingsField.SkillCompactMode, "Prompt and mentions")],
        [(SettingsField.ReflectionAutoLearn, "When it runs"), (SettingsField.ReflectionWindow, "What it reads"), (SettingsField.ReflectionReasoning, "Effort"), (SettingsField.ReflectionMode, "What it may change")],   // What it may change: Reflection writes, then the confirm mode (2026-10-12, the user's place; Reflection writes above it since 2026-10-16)
    ];

    /// <summary>The section headings of <c>/mcp</c>' Options tab, indexed like <see cref="McpTabFields"/> (2026-10-10, the user's ask). Pinned.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<(SettingsField First, string Title)>> McpMenuSections =
    [
        [(SettingsField.McpServers, "Servers"), (SettingsField.McpKeepInSessions, "Pictures")],
    ];

    /// <summary>The section headings of <c>/commands</c>' Options tab, indexed like <see cref="CommandsTabFields"/> (2026-11-29). Pinned.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<(SettingsField First, string Title)>> CommandsMenuSections =
    [
        [(SettingsField.GlobalCommands, "Sources")],
    ];

    /// <summary>Each settings tab's rows as the pane shows them: its field, or null for a heading. Built once from <see cref="TabFields"/> and <see cref="TabSections"/>.</summary>
    private static readonly IReadOnlyList<SettingsField?>[] s_tabRows = BuildTabRows();

    private static IReadOnlyList<SettingsField?>[] BuildTabRows()
    {
        var rows = new IReadOnlyList<SettingsField?>[TabFields.Count];
        for (int tab = 0; tab < rows.Length; tab++)
        {
            rows[tab] = SectionedRows(TabFields[tab], TabSections.GetValueOrDefault((SettingsTab)tab));
        }

        return rows;
    }

    /// <summary>
    /// <paramref name="fields"/> as a pane shows them under <paramref name="sections"/> (<see cref="FieldsTab"/>'s rows): each field,
    /// a null before one a section starts at — the heading's row. The <c>/settings</c> tabs' map since 2026-10-10 the other panes'
    /// menus' too (<see cref="ToolsMenuSections"/>, <see cref="SkillsMenuSections"/>, <see cref="McpMenuSections"/>). A heading after
    /// the first row has a second null before it, the blank gap (2026-12-02, the user's ask: the tabs spaced as <c>/tools</c>' Offered
    /// tab's groups). Pure.
    /// </summary>
    public static IReadOnlyList<SettingsField?> SectionedRows(IReadOnlyList<SettingsField> fields, IReadOnlyList<(SettingsField First, string Title)>? sections)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var list = new List<SettingsField?>(fields.Count + (sections?.Count ?? 0));
        foreach (var field in fields)
        {
            if (sections is not null && sections.Any(s => s.First == field))
            {
                if (list.Count > 0)
                {
                    list.Add(null);   // the gap
                }

                list.Add(null);
            }

            list.Add(field);
        }

        return list;
    }

    /// <summary>The field on pane row <paramref name="row"/> of <paramref name="fields"/> under <paramref name="sections"/>; null for a heading or past the rows. Pure.</summary>
    public static SettingsField? SectionedField(IReadOnlyList<SettingsField> fields, IReadOnlyList<(SettingsField First, string Title)>? sections, int row)
    {
        var rows = SectionedRows(fields, sections);
        return row >= 0 && row < rows.Count ? rows[row] : null;
    }

    /// <summary>The rows of settings tab <paramref name="tab"/> on the pane: a field, or null for a heading (<see cref="TabSections"/>). Pure.</summary>
    public static IReadOnlyList<SettingsField?> TabRows(int tab) => s_tabRows[tab];

    /// <summary>The pane row of <paramref name="field"/> on settings tab <paramref name="tab"/>, headings counted; −1 when the tab does not show it. Pure.</summary>
    public static int RowOf(int tab, SettingsField field)
    {
        var rows = s_tabRows[tab];
        for (int row = 0; row < rows.Count; row++)
        {
            if (rows[row] == field)
            {
                return row;
            }
        }

        return -1;
    }

    /// <summary>
    /// A row's name on a tab titled <paramref name="tabTitle"/> (2026-10-04, the UI review: the Botchat tab said "Botchat" seventeen
    /// times): <see cref="FieldName"/> without a leading <c>&lt;tab title&gt; </c>, its first letter raised (<c>Botchat LLM mode</c> is
    /// <c>LLM mode</c> there, <c>TTS output</c> is <c>Output</c>); the full name everywhere else — notices, help, the README. A
    /// <c>/settings</c> tab uses it only when every row carries the title (<see cref="FieldsTab"/>). Pure.
    /// </summary>
    public static string RowName(SettingsField field, string tabTitle)
    {
        ArgumentNullException.ThrowIfNull(tabTitle);
        string name = FieldName(field);
        if (tabTitle.Length == 0 || name.Length <= tabTitle.Length + 1
            || !name.StartsWith(tabTitle + " ", StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        string rest = name[(tabTitle.Length + 1)..];
        return char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    /// <summary>
    /// The <c>/settings</c> tabs whose rows keep their whole names though every one carries the tab's title (2026-10-10, the user's
    /// call: the OpenAI tab read "API", "API key", "API max tokens"…, a bare "API" saying nothing of whose). Pure.
    /// </summary>
    public static bool KeepsWholeNames(string tabTitle) => string.Equals(tabTitle, OpenAITabTitle, StringComparison.Ordinal);

    /// <summary>
    /// What the pane says under the list about <paramref name="field"/> (2026-10-04, the UI review: no row said what it does, while
    /// <c>neon_help</c> had every one's description): <see cref="HelpSettings.Brief"/> as plain text (the manual's long
    /// <see cref="HelpSettings.Describe"/> until 2026-11-08, the user's call: it read like the manual and ran past the band), then its
    /// compiled default on a last line of its own (<see cref="HelpLocation.Default"/>). Pinned.
    /// </summary>
    public static MenuFooter FieldFooter(SettingsField field) =>
        new(PlainHelp(HelpSettings.Brief(field)), DefaultLabel + HelpLocation.Default(field));

    /// <summary>The start of the footer's last line. Pinned.</summary>
    public const string DefaultLabel = "Default: ";

    /// <summary><paramref name="markdown"/> without the inline Markdown <c>neon_help</c>'s text carries: backticks and asterisks. Pure.</summary>
    public static string PlainHelp(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return markdown.Replace("`", "", StringComparison.Ordinal).Replace("*", "", StringComparison.Ordinal);
    }
}
