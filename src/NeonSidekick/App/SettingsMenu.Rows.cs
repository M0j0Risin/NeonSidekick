using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── The settings tabs' rows: sections, short names and the footer (2026-10-04, the UI review) ──

internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The section headings of the long tabs (2026-10-04, the UI review: General, LLM and Botchat were long flat lists whose runs the
    /// <see cref="TabFields"/> comment named but the pane never showed): each heading over the field it names, drawn as a
    /// <see cref="SectionRule"/> the cursor never rests on. The Model tab's split (2026-10-10) kept its runs on Common, Connection
    /// over the URL now, and gave Http (Self-hosted since 2026-12-04) three of its own. Every other tab got its own later that day (the user's ask: the Anthropic
    /// tab ran the Claude Code server, <c>/claude</c> and the Anthropic API together with nothing saying whose row was whose, and
    /// the rest wanted the same look): Anthropic's Claude Code (the executable both read), Claude Code server, <c>/claude</c>
    /// command and Anthropic API; Embedded, Docker, OpenAI, TTS, STT, Sessions and Advisors in runs of their own, a few rows moved
    /// to sit under theirs (<see cref="TabFields"/>). Chat's Tool bars (2026-10-12, the user's ask) held the bar rows under
    /// Screen until 2026-11-21, when they became the Toolbars tab (the user's ask and headings): Bars over the five bars, Order over
    /// Toolbar order. That tab is Layout since 2026-12-05 (the user's pick), with Chat's Layout rows under Header and Menus ahead of them. Web UI's three runs (2026-10-16, the user's ask): Server, then Guardrails and Tabs, "The page" split into what the
    /// page may do and which tabs it shows. Common's Plan mode (2026-10-17, the user's ask): the gap review's two rows,
    /// <c>LLM plan gap passes</c> and <c>LLM plan gap clean passes</c>, between Tools and limits and Context (four since 2026-10-21, the
    /// first renamed <c>LLM plan gap max passes</c> and <c>LLM plan gap stop tone</c> last). Plan mode, Ralph loop and Code audit left
    /// Common for the Automation tab on 2026-10-21 (the user's ask), as they were, and their rows lost "LLM " the same day (<c>Plan gap max passes</c>…). TTS's first run is Text-to-speech and STT's
    /// Speech-to-text since the same day (the user's ask; Read aloud and Listening until then). Pinned.
    /// </summary>
    public static readonly IReadOnlyDictionary<SettingsTab, IReadOnlyList<(SettingsField First, string Title)>> TabSections =
        new Dictionary<SettingsTab, IReadOnlyList<(SettingsField First, string Title)>>
        {
            // Chat's ten (2026-12-04, the user's picks): Who and where, Input line, Transcript and Screen split, Outside apps gone to /tools.
            // Eight since 2026-12-05 (the user's calls): Thumbnails folded into Replies (Chat › Show thumbnails), Layout gone to the Layout tab.
            // Six later that day (the user's calls): a message's way, Input, Queue, Transcript, every heading a noun; Workspace was Profile;
            // the avatars end Theme; Prompts and Replies one Transcript.
            [SettingsTab.Interface] =
            [
                (SettingsField.Profile, "Workspace"),
                (SettingsField.Theme, "Theme"),
                (SettingsField.KeepMessageHistory, "Input"),
                (SettingsField.QueueMode, "Queue"),
                (SettingsField.UserLineStyle, "Transcript"),
                (SettingsField.ToolCollapseCount, "Folding"),   // with Diffs off /tools › Core › Options (2026-12-28, the user's pick)
                (SettingsField.ShowFileDiffs, "Diffs"),
                (SettingsField.CheckForUpdatesAtStart, "Updates"),
            ],
            [SettingsTab.Llm] =
            [
                (SettingsField.LlmOneLocalModel, "Connection"),   // the reasoning under the model since 2026-12-04; "How it answers" went; One local model first since 2026-12-12 (the user's ask)
                (SettingsField.LlmOfferTools, "Tools and limits"),
                (SettingsField.LlmContextLength, "Context"),
                (SettingsField.LlmPictureKeep, "Pictures and verbs"),
            ],
            [SettingsTab.Embedded] =
            [
                (SettingsField.EmbeddedLlmServer, "Server and models"),
                (SettingsField.EmbeddedWarmup, "Loading"),          // 2026-12-04, the user's headings
                (SettingsField.EmbeddedContextSize, "Context"),
                (SettingsField.EmbeddedBackend, "GPU"),             // "GPU and memory" until then
                (SettingsField.EmbeddedVision, "Vision and drafting"),
            ],
            [SettingsTab.SelfHosted] =
            [
                (SettingsField.LlmServers, "OpenAI-compatible servers"),   // 2026-12-18, the user's pick; "Connection" until then, the scan setting first until 2026-12-11
            ],
            [SettingsTab.Docker] =
            [
                (SettingsField.DockerServers, "Containers"),
                (SettingsField.DockerServerStopTimeoutSeconds, "Starting and stopping"),
            ],
            [SettingsTab.LocalSampling] =
            [
                (SettingsField.LlmSampling, "All local servers"),   // 2026-12-18: one heading (the user's ask) for Self-hosted's Thinking and Sampling
            ],
            [SettingsTab.Anthropic] =
            [
                (SettingsField.AnthropicApi, "Anthropic API"),   // first since 2026-12-12 (the user's ask)
                (SettingsField.ClaudeCodeExecutable, "Claude Code"),   // the executable and the server one section since 2026-12-12 (the user's ask; "Claude Code server" its own until then)
                (SettingsField.ClaudeCodePermissions, "/claude command"),
            ],
            [SettingsTab.OpenAI] =
            [
                (SettingsField.OpenAIApi, "Connection"),   // one section since 2026-12-12 (the user's ask; Requests over the max tokens until then)
            ],
            [SettingsTab.Gemini] = [(SettingsField.GeminiApi, "Connection")],   // 2026-12-11, the hosted-providers plan
            [SettingsTab.OpenRouter] = [(SettingsField.OpenRouterApi, "Connection")],
            [SettingsTab.Plans] =   // Gap review, Code audit, Gap reviews and audits, Ralph loop since 2026-12-05 (the user's order: the shared row right after the two runs it serves)
            [
                (SettingsField.PlanSizeLimit, "Plan"),   // 2026-12-08, the user's ask and screenshot: the plan's own limit first, under a heading of its own
                (SettingsField.PlanGapPasses, "Gap review"),   // "Plan mode" until 2026-11-23 (the user's ask: its rows are all Plan gap …, Confirm focus by change gone to its own heading); 2026-10-17, the user's ask: the gap review's two rows under a heading of their own (three since 2026-10-18, Plan gap ask user; four since 2026-10-21, Plan gap stop tone; "LLM plan gap …" until 2026-10-21); on Common until 2026-10-21
                (SettingsField.CodeAuditPasses, "Code audit"),   // 2026-10-18, /code audit's six rows after Plan mode (seven since 2026-10-21, Plans › Code audit › Stop tone; "LLM code audit …" until 2026-10-21); after Gap review since 2026-12-05, the user's order (after the Ralph loop until then)
                (SettingsField.ConfirmFocusByChange, "Gap reviews and code audits"),   // "Gap reviews and audits" until 2026-12-12 (the user's ask)   // 2026-11-23, the user's ask: the one row both read, out of Plan mode, under a heading that says so
                (SettingsField.RalphLoopReviewer, "Ralph loop"),   // later on 2026-10-18: the loop's seven rows, a section of their own (they would swamp Plan mode's three, four since 2026-10-21); last since 2026-12-05, the user's order (second until then)
            ],
            [SettingsTab.Voice] =   // two tabs, TTS and STT, until 2026-12-29 (the user's ask)
            [
                (SettingsField.TtsOutput, "Text-to-speech"),   // 2026-10-21, the user's ask; "Read aloud" until then
                (SettingsField.TtsVoicePreview, "Voices"),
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
                (SettingsField.BotChatLlmMode, "Threads and servers"),   // "Models" until 2026-12-05 (the user's ask: Advisors' heading for its rows of the same kind)
                (SettingsField.BotChatNonTtsDelaySeconds, "Pace"),   // above Pictures since 2026-12-29 (the user's ask)
                (SettingsField.BotChatLimitedComfyWorkflows, "Pictures"),   // Botchat ComfyUI enabled until 2026-10-27
                (SettingsField.BotChatLimitedTools, "Tools and skills"),
                (SettingsField.BotChatMemory, "Memory"),
                (SettingsField.BotChatVision, "Seeing"),
                (SettingsField.BotChatRecentContext, "Context"),
            ],
            [SettingsTab.WebUi] =
            [
                (SettingsField.WebUi, "Server"),
                (SettingsField.WebUiCommands, "Guardrails"),
                (SettingsField.WebUiProfileTheme, "Page"),   // "Tabs" until 2026-12-12 (the user's pick: the page's look and which of its tabs show)
            ],
            [SettingsTab.Layout] =
            [
                (SettingsField.ShowHeader, "Header"),   // Chat's Layout until 2026-12-05 (the user's picks: the tab and its headings, in screen order)
                (SettingsField.MenuMaxHeight, "Menus"),
                (SettingsField.HintsBar, "Bars"),   // Chat's Tool bars until 2026-11-21
                (SettingsField.BarOrder, "Order"),
            ],
            [SettingsTab.Mentions] =   // 2026-12-28, the user's ask
            [
                (SettingsField.FileAtMention, "Autocomplete"),   // 2026-12-29 (the user's point: "Lists" said nothing alone); "Lists", then "% databases", until then
            ],
            [SettingsTab.Advisors] =
            [
                (SettingsField.Advisors, "Advisors"),   // "The panel" until 2026-12-12 (the user's pick)
                (SettingsField.AdvisorContext, "Asking"),   // "Each call" until 2026-12-12 (the user's pick)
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
        [(SettingsField.FileTools, "Files"), (SettingsField.FileCheckpoints, "Checkpoints"), (SettingsField.FileBrowserMode, "Browsing"), (SettingsField.FileViewImageMaxPerCall, "Limits"), (SettingsField.DraftEditor, "Outside apps")],
        [(SettingsField.ImageTools, "Editing"), (SettingsField.ImageEditor, "Outside apps")],   // Folders went 2026-12-13 (fixed picture folders)   // Outside apps off Chat since 2026-12-04 (the user's ask)
        [(SettingsField.UncTools, "Access"), (SettingsField.UncSharesOffered, "Shares")],
        [(SettingsField.PrintTools, "Printing"), (SettingsField.PrintDefaultPrinter, "Output")],
        [(SettingsField.CameraTools, "Shutter"), (SettingsField.CameraDevice, "Device"), (SettingsField.CameraWatchSeconds, "Watch")],   // Photos folded into Shutter 2026-12-13
        [(SettingsField.ScreenTools, "Capture")],   // Pictures folded in 2026-12-13
        [(SettingsField.ObsidianTools, "Vault")],
        [(SettingsField.SqlTools, "Access"), (SettingsField.SqlConnectionsOffered, "Connections"), (SettingsField.SqlQueryMaxRows, "Queries")],
        [(SettingsField.MySqlTools, "Access"), (SettingsField.MySqlConnectionsOffered, "Connections"), (SettingsField.MySqlQueryMaxRows, "Queries")],
        [(SettingsField.SqliteTools, "Access"), (SettingsField.SqliteDatabasesOffered, "Databases"), (SettingsField.SqliteQueryMaxRows, "Queries")],
        [(SettingsField.PostgresTools, "Access"), (SettingsField.PostgresConnectionsOffered, "Connections"), (SettingsField.PostgresQueryMaxRows, "Queries")],
        [(SettingsField.OracleTools, "Access"), (SettingsField.OracleConnectionsOffered, "Connections"), (SettingsField.OracleQueryMaxRows, "Queries")],
        [(SettingsField.DockerTools, "Access"), (SettingsField.DockerEnginePipe, "Engine")],
        [(SettingsField.HomeAssistantTools, "Connection"), (SettingsField.HomeAssistantActionPolicy, "Requests")],
        [(SettingsField.ComfyTools, "Server"), (SettingsField.ComfyWorkflowsOffered, "Workflows"), (SettingsField.ComfyTimeoutSeconds, "Runs")],   // Pictures folded into Runs 2026-12-13
        [(SettingsField.YouTubeTools, "Connection"), (SettingsField.YouTubeSearchMaxResults, "Search"), (SettingsField.YouTubeOpenLinksIn, "Playing")],
        [(SettingsField.GitLibTools, "Tools"), (SettingsField.GitLibEmail, "Git identity · /gituser, isolated git")],
        [(SettingsField.ShoppingTools, "Shopping")],   // "The list" until 2026-12-12 (the user's ask)
        [(SettingsField.EventLogTools, "Access"), (SettingsField.EventLogMaxEvents, "Searches")],   // Access and Computers one section since 2026-12-12 (the user's ask)
        [(SettingsField.TimerTools, "Timers"), (SettingsField.TimerCommandPriority, "Timed prompts")],
        [(SettingsField.NetworkTools, "Access"), (SettingsField.NetworkMaxHostsPerTurn, "Budget"), (SettingsField.NetworkAllowedHosts, "Hosts")],
        [(SettingsField.ServiceTools, "Access")],   // with its computers since 2026-12-12 (the user's ask)
        [(SettingsField.TaskTools, "Access")],
        [(SettingsField.DirectoryTools, "Access")],
        [(SettingsField.ClockTools, "Clock")],
        [(SettingsField.HelpTools, "Help")],
        [(SettingsField.MonitorTools, "Model"), (SettingsField.MonitorProfileSetup, "Setups")],
        [(SettingsField.DuckDbTools, "Access"), (SettingsField.DuckDbDatabasesOffered, "Databases"), (SettingsField.DuckDbQueryMaxRows, "Queries")],
        [(SettingsField.VideoTools, "Playing")],
        [(SettingsField.SessionTool, "Sessions")],   // 2026-11-21, one heading, as Clock's and Timers'
        [(SettingsField.AgentSkills, "Skills"), (SettingsField.CommandEditor, "Commands")],   // 2026-11-30, the user's pick; one heading since 2026-12-02 (the user's ask: Skill editor under it); Commands over Command editor since 2026-12-20 (the user's ask: a section, not a tab)
        [(SettingsField.HuggingFaceTools, "Connection")],   // 2026-12-05, as YouTube's switch and key
    ];

    /// <summary>
    /// The section headings of <c>/skills</c>' settings tabs, indexed like <see cref="SkillsTabFields"/> (2026-10-10, the user's ask):
    /// Options, then Reflection, whose sessions switch moved up under What it reads (the user's call). Since 2026-11-28 (Item #13 of the
    /// /usage cleanup, the user's pick) Reflection reads When it runs, What it reads, Effort, What it may change; Learning, What it reads,
    /// Pace and What it may change until then. Since 2026-11-30 Sources starts at Global skills (Agent skills went to <c>/tools</c> › Core › Skills),
    /// and Project file has its own Project notes heading (it reads the notes whatever Agent skills says). When it runs started at the tool-call
    /// threshold from 2026-11-30, while Reflection › Auto-run sat on <c>/tools</c>, and at Reflection › Auto-run again since 2026-12-02 (the user's ask). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<(SettingsField First, string Title)>> SkillsMenuSections =
    [
        [(SettingsField.GlobalSkills, "Sources"), (SettingsField.ProjectFile, "Project notes"), (SettingsField.SkillCompactMode, "Prompt")],
        [(SettingsField.ReflectionAutoLearn, "When it runs"), (SettingsField.ReflectionWindow, "What it reads"), (SettingsField.ReflectionProfile, "Where it runs"), (SettingsField.ReflectionReasoning, "Effort"), (SettingsField.ReflectionMode, "What it may change")],   // What it may change: Reflection › Writes, then the confirm mode (2026-10-12, the user's place; Reflection › Writes above it since 2026-10-16)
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

    /// <summary>
    /// A row with no setting behind it, shown only (2026-12-04, <see cref="SettingsField.EmbeddedCpuLayers"/>): Enter and Space do nothing, it is never
    /// changed, the settings search and the no-pane list leave it out, and its footer has no default line. Pure.
    /// </summary>
    public static bool ShownOnly(SettingsField field) => field == SettingsField.EmbeddedCpuLayers;

    /// <summary>
    /// The fields settings tab <paramref name="tab"/> shows with <paramref name="shown"/> in force (2026-12-04, as <c>/tools</c>' <see cref="ToolsText.ShownFields"/>):
    /// <see cref="TabFields"/>, less <see cref="SettingsField.EmbeddedCpuLayers"/> while <see cref="AppSettingsData.EmbeddedVramOnly"/> is on (every layer
    /// is on the GPU then). Everything that draws, numbers or maps a tab's rows reads it, so they agree. Pure.
    /// </summary>
    public static IReadOnlyList<SettingsField> ShownTabFields(int tab, AppSettingsData shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return tab == (int)SettingsTab.Embedded && shown.EmbeddedVramOnly
            ? TabFields[tab].Where(f => f != SettingsField.EmbeddedCpuLayers).ToList()
            : TabFields[tab];
    }

    /// <summary>The rows of settings tab <paramref name="tab"/> with every field of <see cref="TabFields"/> shown: a field, or null for a heading (<see cref="TabSections"/>). Pure.</summary>
    public static IReadOnlyList<SettingsField?> TabRows(int tab) => s_tabRows[tab];

    /// <summary>The row of <paramref name="field"/> in <see cref="TabRows(int)"/>, headings counted; −1 when the tab does not hold it. Pure.</summary>
    public static int RowOf(int tab, SettingsField field) => IndexOfRow(s_tabRows[tab], field);

    private static int IndexOfRow(IReadOnlyList<SettingsField?> rows, SettingsField field)
    {
        for (int row = 0; row < rows.Count; row++)
        {
            if (rows[row] == field)
            {
                return row;
            }
        }

        return -1;
    }

    /// <summary>The rows of settings tab <paramref name="tab"/> on the pane with <paramref name="shown"/> in force: a field, or null for a heading (<see cref="TabSections"/>, <see cref="ShownTabFields"/>). Pure.</summary>
    public static IReadOnlyList<SettingsField?> TabRows(int tab, AppSettingsData shown)
    {
        var fields = ShownTabFields(tab, shown);
        return ReferenceEquals(fields, TabFields[tab]) ? s_tabRows[tab] : SectionedRows(fields, TabSections.GetValueOrDefault((SettingsTab)tab));
    }

    /// <summary>The pane row of <paramref name="field"/> on settings tab <paramref name="tab"/> with <paramref name="shown"/> in force, headings counted; −1 when the tab does not show it. Pure.</summary>
    public static int RowOf(int tab, SettingsField field, AppSettingsData shown) => IndexOfRow(TabRows(tab, shown), field);

    /// <summary>
    /// A row's name on a tab titled <paramref name="tabTitle"/> (2026-10-04, the UI review: the Botchat tab said "Botchat" seventeen
    /// times): <see cref="FieldName"/> without a leading <c>&lt;tab title&gt; </c>, its first letter raised (<c>Botchat servers</c> is
    /// <c>Servers</c> there, <c>TTS output</c> is <c>Output</c>); the full name everywhere else — notices, help, the README. A
    /// <c>/settings</c> tab uses it only when every row carries the title (<see cref="FieldsTab"/>). The Voice tab's rows carry "TTS" or
    /// "STT", its two old titles, and drop that (2026-12-29); no two of them come out the same. Pure.
    /// </summary>
    public static string RowName(SettingsField field, string tabTitle)
    {
        ArgumentNullException.ThrowIfNull(tabTitle);
        string name = FieldName(field);
        if (string.Equals(tabTitle, VoiceTabTitle, StringComparison.Ordinal))
        {
            tabTitle = name.StartsWith("STT ", StringComparison.Ordinal) ? "STT" : "TTS";
        }

        if (tabTitle.Length == 0 || name.Length <= tabTitle.Length + 1
            || !name.StartsWith(tabTitle + " ", StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        string rest = name[(tabTitle.Length + 1)..];
        return char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    /// <summary>
    /// The rows whose labels lost their tab's word on 2026-12-12 (the user's asks, one tab at a time: <c>Web browser mode</c> is <c>Browser mode</c>,
    /// <c>Shell police</c> <c>Police</c>, <c>LLM URL</c> <c>Server</c>, <c>Event log computers</c> <c>Computers</c>…). On their tab the short label
    /// says enough; anywhere else <see cref="QualifiedName"/> puts the tab in front, so a bare <c>Computers</c> never stands alone. Pure data.
    /// </summary>
    internal static readonly HashSet<SettingsField> Shortened =
    [
        // /tools › Core › Web, Shell, Timers, Ask
        SettingsField.WebBrowserMode, SettingsField.WebBrowserPath, SettingsField.WebBrowserBotcheckWindow, SettingsField.WebBrowserHomePage, SettingsField.BrowserPrivacy,
        SettingsField.WebOpenLinksIn, SettingsField.WebBrowserNetworkMode, SettingsField.WebSearchMethod, SettingsField.WebSearchMaxResults, SettingsField.WebMetasearchEngines,
        SettingsField.WebMetasearchSafeSearch, SettingsField.WebMetasearchBraveApiKey, SettingsField.WebSearxngUrl, SettingsField.WebDownloadMaxMegabytes,
        SettingsField.ShellCommandAllowed, SettingsField.ShellPolice, SettingsField.ShellPoliceJurisdiction, SettingsField.ShellPoliceForbiddenStrings, SettingsField.ShellIsolation,
        SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationHosts, SettingsField.ShellIsolationReadFolders, SettingsField.ShellPreferNative, SettingsField.ShellDefault, SettingsField.ShellTimeoutSeconds,
        SettingsField.ShellForegroundCapSeconds, SettingsField.ShellOutputMaxChars, SettingsField.ShellCodeLanguages, SettingsField.ShellCodeTimeoutSeconds,
        SettingsField.TimerCommandPriority, SettingsField.TimerLoopPriority, SettingsField.AskMaxQuestions, SettingsField.AskMaxChoices,
        // /tools › Files › File, Image, Video, Git
        SettingsField.FileBrowserMode, SettingsField.FileTreeMaxLength, SettingsField.FileTreeShowSizes, SettingsField.FileCheckpoints,
        SettingsField.FileCheckpointKeepDays, SettingsField.FileCheckpointMaxMegabytes, SettingsField.FileCheckpointLargestFileMegabytes, SettingsField.FileDeletesToRecycleBin,
        SettingsField.FileViewImageMaxPerCall, SettingsField.FileSearchMaxResults,
        SettingsField.ImageEditQuality, SettingsField.ImageEditMetadata, SettingsField.ImageEditMode, SettingsField.ImageEditOutputFolder, SettingsField.VideoFilesPlayIn,
        SettingsField.GitLibDiffMaxLines, SettingsField.GitLibLogMaxCommits, SettingsField.GitLibEmail, SettingsField.GitLibName,
        // /tools › Apps
        SettingsField.ComfyUrl, SettingsField.ComfyTest, SettingsField.ComfyWorkflowsOffered, SettingsField.ComfyTimeoutSeconds,
        SettingsField.ComfyMaxPicturesPerCall, SettingsField.ComfyReinforceNegatives, SettingsField.ComfyShowPrompts, SettingsField.ComfyPictureStrip,
        SettingsField.YouTubeApiKey, SettingsField.YouTubeSearchMaxResults, SettingsField.YouTubeSearchOrder, SettingsField.YouTubeSafeSearch, SettingsField.YouTubeRegion,
        SettingsField.YouTubeLanguage, SettingsField.YouTubeOpenLinksIn, SettingsField.YouTubeAutoplay, SettingsField.YouTubeVoice,
        SettingsField.ObsidianVault, SettingsField.ObsidianAllowDelete, SettingsField.HuggingFaceApiKey,
        // /tools › Admin
        SettingsField.NetworkMaxHostsPerTurn, SettingsField.NetworkMaxPortsPerTurn, SettingsField.NetworkAllowedHosts, SettingsField.NetworkDeniedHosts,
        SettingsField.EventLogComputersOffered, SettingsField.EventLogMaxEvents, SettingsField.EventLogScanLimit,
        SettingsField.ServiceComputersOffered, SettingsField.TaskComputersOffered, SettingsField.DirectoryDomainsOffered,
        // /tools › Devices, Home
        SettingsField.CameraShutter, SettingsField.CameraPreview, SettingsField.CameraDevice, SettingsField.CameraResolution,
        SettingsField.CameraKeepInSessions, SettingsField.CameraWatchSeconds, SettingsField.CameraWatchThreshold, SettingsField.CameraWatchUnprompted, SettingsField.CameraWatchMinGapSeconds,
        SettingsField.ScreenAsk, SettingsField.ScreenPreview, SettingsField.ScreenKeepInSessions,
        SettingsField.PrintActionPolicy, SettingsField.PrintDefaultPrinter, SettingsField.PrintFontSize,
        SettingsField.HomeAssistantUrl, SettingsField.HomeAssistantToken, SettingsField.HomeAssistantTest, SettingsField.HomeAssistantActionPolicy, SettingsField.HomeAssistantAssistAgent,
        SettingsField.HomeAssistantTimeoutSeconds,
        // /settings › Client › Interface, Model, Sessions, WebUI
        SettingsField.KeepMessageHistory, SettingsField.TranscriptMarkdown, SettingsField.LlmShowThinking, SettingsField.TranscriptCommandOutput, SettingsField.TranscriptThumbnails, SettingsField.DiffMaxLines,
        SettingsField.LlmUrl, SettingsField.LlmModel, SettingsField.LlmReasoning, SettingsField.LlmOneLocalModel, SettingsField.LlmOfferTools, SettingsField.LlmMaxToolIterations,
        SettingsField.LlmRequestTimeoutSeconds, SettingsField.LlmTurnTimeoutSeconds, SettingsField.LlmContextLength, SettingsField.LlmMidTurnUsage, SettingsField.LlmMaxTurns,
        SettingsField.LlmAutoCompactPercent, SettingsField.LlmCompactType, SettingsField.LlmCompactKeepRecent, SettingsField.LlmCompactShowSummary, SettingsField.LlmToolCompactType,
        SettingsField.LlmPictureKeep, SettingsField.LlmPictureMegabytes, SettingsField.LlmUseFunVerbs,
        SettingsField.SessionSaveThinking, SettingsField.SessionRetentionDays, SettingsField.SessionNamingMode, SettingsField.SessionShowName, SettingsField.SessionTabTitle,
        SettingsField.WebUiPort, SettingsField.WebUiReach, SettingsField.WebUiHttpsAddress, SettingsField.WebUiSignInMode, SettingsField.WebUiCommands, SettingsField.WebUiConnectionDetails,
        SettingsField.WebUiBotCheckControl, SettingsField.WebUiProfileTheme, SettingsField.WebUiChatControls, SettingsField.WebUiVoice, SettingsField.WebUiHomeControls,
        SettingsField.WebUiShoppingControls, SettingsField.WebUiYouTubeControls,
        // /settings › Client › Mentions (2026-12-28): "# skills" alone reads as the skills themselves
        SettingsField.FileAtMention, SettingsField.FileMentionFolderMode, SettingsField.SkillHashMention, SettingsField.ToolsDollarMention, SettingsField.DatabasePercentMention,
        SettingsField.UncCaretMention, SettingsField.ComfyStarMention,
        // /settings › Local › Sampling (2026-12-18; Common until 2026-12-30, Preserve thinking on Client › Model since)
        SettingsField.LlmPreserveThinking, SettingsField.LlmSampling, SettingsField.LlmSamplingCards,
        // /settings › Frontier › Anthropic, Agents › Advisors, Plans
        SettingsField.ClaudeCodePermissions, SettingsField.ClaudeCodeModel, SettingsField.ClaudeCodeEffort,
        SettingsField.AdvisorContext, SettingsField.AdvisorCallsPerTurn, SettingsField.AdvisorMaxToolIterations, SettingsField.AdvisorConfirm, SettingsField.AdvisorThreadPairs,
        SettingsField.AdvisorEmbedded,
        SettingsField.PlanGapPasses, SettingsField.PlanGapCleanPasses, SettingsField.PlanGapAskUser, SettingsField.PlanGapStopTone,
        SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditLowKeepsStreak, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus,
        SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls, SettingsField.CodeAuditStopTone,
        SettingsField.RalphLoopReviewer, SettingsField.RalphLoopCheckpoint, SettingsField.RalphLoopPasses, SettingsField.RalphLoopPassesPerStep, SettingsField.RalphLoopCheckTimeoutSeconds,
        SettingsField.RalphLoopTokenBudget, SettingsField.RalphLoopStopTone,
        // /skills › Reflection
        SettingsField.ReflectionAutoLearn, SettingsField.ReflectionMinToolCalls, SettingsField.ReflectionCooldownMinutes, SettingsField.ReflectionCooldownMode,
        SettingsField.ReflectionYieldsToTurns, SettingsField.ReflectionWindow, SettingsField.ReflectionIncludesSessions, SettingsField.ReflectionProfile,
        SettingsField.ReflectionReasoning, SettingsField.ReflectionMaxRequests, SettingsField.ReflectionMode, SettingsField.ReflectionConfirmMode,
        SettingsField.ReflectionEditsSupportingFiles,
    ];

    /// <summary>
    /// The shortened rows that name their section off the tab even when the label is unique there (2026-12-12, the user's ask): <c>/claude</c>
    /// command's three, as <c>Anthropic › Model</c> would read as the Anthropic API's model. A label another row of the tab repeats names its
    /// section by itself (<see cref="QualifiedName"/>). Pure data.
    /// </summary>
    internal static readonly HashSet<SettingsField> SectionNamed = [SettingsField.ClaudeCodePermissions, SettingsField.ClaudeCodeModel, SettingsField.ClaudeCodeEffort];

    private static readonly Lazy<IReadOnlyDictionary<SettingsField, (string Tab, IReadOnlyList<SettingsField> Fields, IReadOnlyList<(SettingsField First, string Title)>? Sections)>> s_homes = new(() =>
    {
        var homes = new Dictionary<SettingsField, (string, IReadOnlyList<SettingsField>, IReadOnlyList<(SettingsField First, string Title)>?)>();
        for (int tab = 0; tab < TabFields.Count; tab++)
        {
            foreach (var field in TabFields[tab])
            {
                homes[field] = (TabTitles[tab], TabFields[tab], TabSections.GetValueOrDefault((SettingsTab)tab));
            }
        }

        for (int menu = 0; menu < ToolsTabFields.Count; menu++)
        {
            foreach (var field in ToolsTabFields[menu])
            {
                homes[field] = (ToolsText.MenuTitles[menu], ToolsTabFields[menu], menu < ToolsMenuSections.Count ? ToolsMenuSections[menu] : null);
            }
        }

        // /skills' Options and Reflection (2026-12-12, the Reflection rows shortened): titled as their tabs, SkillsMenu.SettingsTabTitles.
        for (int tab = 0; tab < SkillsTabFields.Count; tab++)
        {
            foreach (var field in SkillsTabFields[tab])
            {
                homes[field] = (SkillsMenu.SettingsTabTitles[tab], SkillsTabFields[tab], tab < SkillsMenuSections.Count ? SkillsMenuSections[tab] : null);
            }
        }

        return homes;
    });

    /// <summary>
    /// <paramref name="field"/>'s name anywhere but its own tab (2026-12-12, the user's ask, with <see cref="Shortened"/>): <c>Web › Search method</c>,
    /// <c>EventLog › Computers</c>, <c>Model › Server</c>; a label another row of the tab repeats, or one of <see cref="SectionNamed"/>, with its
    /// section too (<c>Plans › Code audit › Max passes</c>, <c>Anthropic › /claude command › Model</c>). Every other field is
    /// <see cref="FieldName"/> as it was. The crumbs over a row's pages and the text built from a name outside the menu read it. Pure.
    /// </summary>
    public static string QualifiedName(SettingsField field)
    {
        string name = FieldName(field);
        if (!Shortened.Contains(field) || !s_homes.Value.TryGetValue(field, out var home))
        {
            return name;
        }

        bool repeated = home.Fields.Any(f => f != field && string.Equals(FieldName(f), name, StringComparison.Ordinal));
        if ((repeated || SectionNamed.Contains(field)) && SectionOf(field, home.Fields, home.Sections) is { } section)
        {
            return home.Tab + " › " + section + " › " + name;
        }

        return home.Tab + " › " + name;
    }

    /// <summary>The heading <paramref name="field"/> sits under in <paramref name="fields"/>; null with no sections. Pure.</summary>
    private static string? SectionOf(SettingsField field, IReadOnlyList<SettingsField> fields, IReadOnlyList<(SettingsField First, string Title)>? sections)
    {
        if (sections is null)
        {
            return null;
        }

        string? title = null;
        foreach (var f in fields)
        {
            if (sections.FirstOrDefault(s => s.First == f).Title is { } heading)
            {
                title = heading;
            }

            if (f == field)
            {
                return title;
            }
        }

        return null;
    }

    /// <summary>
    /// The <c>/settings</c> tabs whose rows keep their whole names though every one carries the tab's title (2026-10-10, the user's
    /// call: the OpenAI tab read "API", "API key", "API max tokens"…, a bare "API" saying nothing of whose). The hosted providers' tabs trimmed
    /// since 2026-12-12 (the user's call: the tab's title says whose key it is), so only the Model tab is left, whose <c>Model ID</c> must never
    /// read "ID". Pure.
    /// </summary>
    public static bool KeepsWholeNames(string tabTitle) => string.Equals(tabTitle, LlmTabTitle, StringComparison.Ordinal);

    /// <summary>
    /// The <c>/settings</c> tabs that trim their title off each row that carries it, though not every row does (2026-12-12, the user's ask):
    /// Anthropic's API rows read <c>API enabled</c>, <c>API key</c>… as the OpenAI tab's do, its Claude Code rows whole. Never a <c>/tools</c>
    /// tab, where <c>Ask user</c> would read <c>User</c>. Pure.
    /// </summary>
    public static bool TrimsEachRow(string tabTitle) => string.Equals(tabTitle, AnthropicTabTitle, StringComparison.Ordinal);

    /// <summary>
    /// What the pane says under the list about <paramref name="field"/> (2026-10-04, the UI review: no row said what it does, while
    /// <c>neon_help</c> had every one's description): <see cref="HelpSettings.Brief"/> as plain text (the manual's long
    /// <see cref="HelpSettings.Describe"/> until 2026-11-08, the user's call: it read like the manual and ran past the band), then its
    /// compiled default on a last line of its own (<see cref="HelpLocation.Default"/>). Pinned.
    /// </summary>
    public static MenuFooter FieldFooter(SettingsField field) =>
        new(PlainHelp(HelpSettings.Brief(field)), ShownOnly(field) ? null : DefaultLabel + HelpLocation.Default(field));   // a shown-only row has no default (2026-12-04)

    /// <summary>The start of the footer's last line. Pinned.</summary>
    public const string DefaultLabel = "Default: ";

    /// <summary><paramref name="markdown"/> without the inline Markdown <c>neon_help</c>'s text carries: backticks and asterisks. Pure.</summary>
    public static string PlainHelp(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return markdown.Replace("`", "", StringComparison.Ordinal).Replace("*", "", StringComparison.Ordinal);
    }
}
