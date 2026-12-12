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
    /// <see cref="SectionRule"/> the cursor never rests on. The LLM tab's split (2026-10-10) kept its runs on Common, Connection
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
            // Eight since 2026-12-05 (the user's calls): Thumbnails folded into Replies (Transcript thumbnails), Layout gone to the Layout tab.
            // Six later that day (the user's calls): a message's way, Input, Queue, Transcript, every heading a noun; Workspace was Profile;
            // the avatars end Theme; Prompts and Replies one Transcript.
            [SettingsTab.Chat] =
            [
                (SettingsField.Profile, "Workspace"),
                (SettingsField.Theme, "Theme"),
                (SettingsField.KeepMessageHistory, "Input"),
                (SettingsField.QueueMode, "Queue"),
                (SettingsField.UserLineStyle, "Transcript"),
                (SettingsField.CheckForUpdatesAtStart, "Updates"),
            ],
            [SettingsTab.Llm] =
            [
                (SettingsField.LlmUrl, "Connection"),   // the reasoning under the model since 2026-12-04; "How it answers" went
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
                (SettingsField.LlmServers, "Connection"),   // the scan setting first until 2026-12-11, when it was retired
                (SettingsField.LlmPreserveThinking, "Thinking"),
                (SettingsField.LlmSampling, "Sampling"),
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
            [SettingsTab.Gemini] = [(SettingsField.GeminiApi, "Connection")],   // 2026-12-11, the hosted-providers plan
            [SettingsTab.OpenRouter] = [(SettingsField.OpenRouterApi, "Connection")],
            [SettingsTab.Plans] =   // Gap review, Code audit, Gap reviews and audits, Ralph loop since 2026-12-05 (the user's order: the shared row right after the two runs it serves)
            [
                (SettingsField.PlanSizeLimit, "Plan"),   // 2026-12-08, the user's ask and screenshot: the plan's own limit first, under a heading of its own
                (SettingsField.PlanGapPasses, "Gap review"),   // "Plan mode" until 2026-11-23 (the user's ask: its rows are all Plan gap …, Confirm focus by change gone to its own heading); 2026-10-17, the user's ask: the gap review's two rows under a heading of their own (three since 2026-10-18, Plan gap ask user; four since 2026-10-21, Plan gap stop tone; "LLM plan gap …" until 2026-10-21); on Common until 2026-10-21
                (SettingsField.CodeAuditPasses, "Code audit"),   // 2026-10-18, /code-audit's six rows after Plan mode (seven since 2026-10-21, Code audit stop tone; "LLM code audit …" until 2026-10-21); after Gap review since 2026-12-05, the user's order (after the Ralph loop until then)
                (SettingsField.ConfirmFocusByChange, "Gap reviews and audits"),   // 2026-11-23, the user's ask: the one row both read, out of Plan mode, under a heading that says so
                (SettingsField.RalphLoopReviewer, "Ralph loop"),   // later on 2026-10-18: the loop's seven rows, a section of their own (they would swamp Plan mode's three, four since 2026-10-21); last since 2026-12-05, the user's order (second until then)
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
                (SettingsField.BotChatLlmMode, "Threads and servers"),   // "Models" until 2026-12-05 (the user's ask: Advisors' heading for its rows of the same kind)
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
            [SettingsTab.Layout] =
            [
                (SettingsField.ShowHeader, "Header"),   // Chat's Layout until 2026-12-05 (the user's picks: the tab and its headings, in screen order)
                (SettingsField.MenuMaxHeight, "Menus"),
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
        [(SettingsField.FileTools, "Files"), (SettingsField.FileCheckpoints, "Checkpoints"), (SettingsField.FileTreeMaxLength, "/tree"), (SettingsField.FileMentionFolderMode, "Browsing"), (SettingsField.FileViewImageMaxPerCall, "Limits"), (SettingsField.DraftEditor, "Outside apps")],
        [(SettingsField.ImageTools, "Editing"), (SettingsField.ImageEditOutputFolder, "Folders"), (SettingsField.ImageEditor, "Outside apps")],   // Outside apps off Chat since 2026-12-04 (the user's ask)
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
        [(SettingsField.HuggingFaceTools, "Connection")],   // 2026-12-05, as YouTube's switch and key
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
        [(SettingsField.ReflectionAutoLearn, "When it runs"), (SettingsField.ReflectionWindow, "What it reads"), (SettingsField.ReflectionProfile, "Where it runs"), (SettingsField.ReflectionReasoning, "Effort"), (SettingsField.ReflectionMode, "What it may change")],   // What it may change: Reflection writes, then the confirm mode (2026-10-12, the user's place; Reflection writes above it since 2026-10-16)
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
    public static bool KeepsWholeNames(string tabTitle) =>
        string.Equals(tabTitle, OpenAITabTitle, StringComparison.Ordinal) || string.Equals(tabTitle, LlmTabTitle, StringComparison.Ordinal)
        || string.Equals(tabTitle, GeminiTabTitle, StringComparison.Ordinal) || string.Equals(tabTitle, OpenRouterTabTitle, StringComparison.Ordinal);   // 2026-12-11: "API key" alone said nothing of whose, as on OpenAI   // LLM's rows all start "LLM " (2026-12-05, the user's call: keep the prefix)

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
