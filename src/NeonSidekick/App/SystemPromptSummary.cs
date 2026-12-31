using System.Globalization;
using Microsoft.Extensions.AI;
using NeonSidekick.Git;
using NeonSidekick.Help;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Mcp;
using NeonSidekick.Memory;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What <c>/usage</c>' Prompt and Skills tabs show: the live state a turn's system message is built from, read the way
/// <see cref="ChatScreen.PrepareTurn"/> and <see cref="Assistant.RunTurnAsync"/> read it.
/// </summary>
/// <param name="Persona">The <c>persona.md</c> text, null for the default persona.</param>
/// <param name="OperatingRules">The <c>operata.md</c> text, null for the default operating rules.</param>
/// <param name="VoiceDirective">The <c>vocalia.md</c> text, null for none (there is no default since 2026-10-03); only in the prompt while the turn speaks.</param>
/// <param name="Memory">Memory on at all (<c>Memory mode</c> not disabled, 2026-10-04); off means no memory section, no <c>save_memory</c> / <c>recall_memory</c> tool and no opening memory call.</param>
/// <param name="MemorySave"><c>Memory mode</c> read-write (2026-10-04): false (read-only) drops the save sentences and notes <c>save_memory</c> as not offered.</param>
/// <param name="Memories">What is remembered, oldest first (empty when memory is off).</param>
/// <param name="TtsOutput">The speech-output switch.</param>
/// <param name="SpeechReady">Whether the TTS server answered: the directive goes in only when both are true.</param>
/// <param name="ToolsEnabled">The setting <c>Model › Offer tools</c>: off means no tool offered, no opening call, and the tool-free defaults.</param>
/// <param name="FilesEnabled">The setting <c>File tools</c>: off means no file tool offered, no opening working-directory call, and the default rules without <see cref="Assistant.FileRule"/>.</param>
/// <param name="SkillsEnabled">The setting <c>Agent skills</c> (2026-09-16): off means no skills block and no skill tool; the project notes follow <c>Project file</c> alone since 2026-11-30.</param>
/// <param name="Skills">The catalog as of the last scan (empty when off or none installed).</param>
/// <param name="Project">The working directory's <c>NEON.md</c> / <c>AGENTS.md</c> / <c>CLAUDE.md</c> notes (the third since 2026-10-18), or null when none is there (or the project file is off; Agent skills has no say since 2026-11-30).</param>
/// <param name="DisabledTools">The tools switched off one by one on <c>/tools</c> (2026-09-19, <c>ToolsDisabled</c>): an opening call whose tool is here is not sent, and <c>recall_memory</c> here puts the list back into the prompt.</param>
/// <param name="ProjectFile">The setting <c>Project file</c> (later on 2026-09-19, the Project tab of <c>/skills</c>; its Options tab since 2026-10-01): off means the notes are not read, whatever the working directory holds.</param>
/// <param name="McpEnabled">The setting <c>MCP servers</c> (2026-09-20, the Options tab of <c>/mcp</c>): off means no server is started and no MCP tool offered.</param>
/// <param name="McpTools">How many of their tools the next turn offers (the ones switched off on <c>/mcp</c> left out).</param>
/// <param name="GitEnabled">The setting <c>GitLib tools</c> (2026-09-20, the GitLib tab of <c>/tools</c>; <c>Git tools</c> on the Git tab until 2026-09-21, <c>Git native tools</c> until 2026-09-30).</param>
/// <param name="GitTools">How many git tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.GitRule"/> while any is.</param>
/// <param name="ShellEnabled">Whether the setting <c>Shell policy</c> is not <c>off</c> (2026-09-21, the Shell tab of <c>/tools</c>): the group's switch.</param>
/// <param name="ShellTools">How many shell tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.ShellRule"/> while any is.</param>
/// <param name="ShellPolice">The setting <c>Shell › Police</c> (2026-09-22): off, the shell rule is <see cref="Assistant.ShellRuleUnpoliced"/>, which says a command starts in the working directory and no more.</param>
/// <param name="ObsidianEnabled">Whether the vault tools may be offered (2026-09-22): the setting <c>Obsidian tools</c> on and <c>Obsidian › Vault</c> naming a folder with <c>.obsidian</c> — the group's switch (<see cref="ChatScreen.ObsidianOffered"/>).</param>
/// <param name="ObsidianTools">How many vault tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.ObsidianRule"/> while any is.</param>
/// <param name="ObsidianAllowDelete">The setting <c>Obsidian allow delete</c> (later on 2026-09-22; on by default since 2026-09-23, the parameter's false the bare facts' default): on, and <c>vault_delete</c> not switched off, the vault rule gains <see cref="Assistant.ObsidianDeleteRule"/>.</param>
/// <param name="SqlEnabled">Whether the SQL tools may be offered (2026-09-23): the setting <c>SQL tools</c> on and a usable connection in <c>sql.json</c> — the group's switch (<see cref="ChatScreen.SqlOffered"/>).</param>
/// <param name="SqlTools">How many SQL tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.SqlRule"/> while any is.</param>
/// <param name="ShellNative">The setting <c>Shell › Prefer native tools</c> (2026-09-26): on, with a shell rule, the rules gain <see cref="Assistant.ShellNativeRule"/> after it.</param>
/// <param name="HomeAssistantEnabled">Whether the Home Assistant tools may be offered (2026-09-28): the setting <c>Home Assistant tools</c> on, a URL and a readable token — the group's switch (<see cref="ChatScreen.HomeAssistantOffered"/>).</param>
/// <param name="HomeAssistantTools">How many Home Assistant tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.HomeAssistantRule"/> while any is.</param>
/// <param name="OracleEnabled">Whether the Oracle tools may be offered (2026-09-30): the setting <c>Oracle tools</c> on and a usable connection in <c>oracle.json</c> — the group's switch (<see cref="ChatScreen.OracleOffered"/>).</param>
/// <param name="OracleTools">How many Oracle tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.OracleRule"/> while any is.</param>
/// <param name="MySqlEnabled">Whether the MySQL tools may be offered (2026-09-30): the setting <c>MySQL tools</c> on and a usable connection in <c>mysql.json</c> (<see cref="ChatScreen.MySqlOffered"/>).</param>
/// <param name="MySqlTools">How many MySQL tools the next turn offers; the rules carry <see cref="Assistant.MySqlRule"/> while any is.</param>
/// <param name="UncEnabled">Whether the UNC tools may be offered (2026-09-30): the setting <c>UNC tools</c> on and a usable share in <c>unc.json</c> (<see cref="ChatScreen.UncOffered"/>).</param>
/// <param name="UncTools">How many UNC tools the next turn offers (<see cref="ChatScreen.UncToolsFor"/>, the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.UncRule"/> while any is.</param>
/// <param name="UncFetch">Whether <c>unc_fetch</c> is among them: the rules add <see cref="Assistant.UncFetchRule"/>.</param>
/// <param name="UncWrite">Whether a change on a share is among them (<c>UNC writes</c> on, a <c>readwrite</c> share): the rules add <see cref="Assistant.UncWriteRule"/>.</param>
/// <param name="DockerEnabled">Whether the Docker tools may be offered (2026-10-02): the setting <c>Docker tools</c> on, on Windows (<see cref="ChatScreen.DockerOffered"/>).</param>
/// <param name="DockerTools">How many Docker tools the next turn offers (<see cref="ChatScreen.DockerToolsFor"/>, the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.DockerRule"/> while any is.</param>
/// <param name="DockerWrite">Whether a Docker change is among them (<c>Docker writes</c> on): the rules add <see cref="Assistant.DockerWriteRule"/>.</param>
/// <param name="HelpTools">How many of the app's manual tools the next turn offers (<c>neon_help</c>, 2026-10-02, the one switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.HelpRule"/> while it is.</param>
/// <param name="WebEnabled">The setting <c>Web tools</c> (2026-10-04: until then <c>/sys</c> left the web sentences out of its rules).</param>
/// <param name="WebTools">How many web tools the next turn offers (<see cref="ChatScreen.WebToolsFor"/>, the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.WebRule"/> while any is.</param>
/// <param name="Download">Whether <c>download_file</c> is among them: the rules add <see cref="Assistant.DownloadRule"/> (with the file tools).</param>
/// <param name="Ask">The caps of the <c>ask_user</c> the next turn offers (the setting <c>Ask user</c> on, the pane on, the tool not switched off), else null: the rules carry <see cref="Assistant.AskRule"/> under them.</param>
/// <param name="SessionsEnabled">The setting <c>Session tools</c>.</param>
/// <param name="SessionTools">How many session tools the next turn offers; the rules carry <see cref="Assistant.SessionRule"/> while any is.</param>
/// <param name="SqliteWrite">Whether <c>sqlite_execute</c> is among the SQLite tools offered (2026-10-05, <see cref="ChatScreen.SqliteToolsFor"/>): the rules add <see cref="Assistant.SqliteWriteRule"/>.</param>
/// <param name="ServerWrites">The server families whose <c>_execute</c> tool is offered (2026-10-05, <see cref="ChatScreen.ServerWritesOf"/>): each family's rule is followed by its write sentence.</param>
/// <param name="ImagesEnabled">The setting <c>Image tools</c> (2026-10-10, the picture tools' own group).</param>
/// <param name="ImageTools">How many picture tools the next turn offers (none without codecs, the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.ImageRule"/> while any is.</param>
/// <param name="ShoppingEnabled">The setting <c>Shopping tools</c> (2026-10-11).</param>
/// <param name="TimersEnabled">The setting <c>Timer tools</c> (later on 2026-10-15): off, the rules carry no <see cref="Assistant.TimerRule"/>.</param>
/// <param name="ClockEnabled">The setting <c>Clock tools</c> (2026-10-18): off, the rules carry no <see cref="Assistant.ClockRule"/>.</param>
/// <param name="ShoppingTools">How many shopping tools the next turn offers (the ones switched off on <c>/tools</c> left out); the rules carry <see cref="Assistant.ShoppingRule"/> while any is.</param>
/// <param name="ProjectNotOffered">The repo's skills listed but not offered (2026-11-23, <see cref="SkillCatalog.ProjectPending"/>): the skills status counts them; 0 while <c>Project skills</c> is off.</param>
/// <param name="GlobalSkills">The profile's <c>Global skills</c> switch as the catalog's last scan read it (2026-10-13, <see cref="SkillCatalog.GlobalEnabled"/>): off, the skills block names no global scope and its status says <see cref="SystemPromptSummary.GlobalOffSuffix"/>.</param>
/// <param name="Admin">The admin families' sentences the turn would carry (2026-10-15, the admin-tools plan): <see cref="AdminRules"/> as <c>ComposeTurnTools</c> works it out.</param>
/// <param name="DefaultPersona">The built-in persona under the profile's name (2026-12-18, <see cref="PromptFile.DefaultText"/>); null is <see cref="Assistant.DefaultPersona"/>.</param>
/// <param name="PlanDirective">Plan mode's directive while planning (2026-09-26, <see cref="Plans.PlanText.Directive"/>), else null: its own section, after the skills.</param>
public sealed record SystemPromptFacts(
    string? Persona,
    string? OperatingRules,
    string? VoiceDirective,
    bool Memory,
    IReadOnlyList<string> Memories,
    bool TtsOutput,
    bool SpeechReady,
    bool ToolsEnabled = true,
    bool FilesEnabled = true,
    bool SkillsEnabled = true,
    IReadOnlyList<Skill>? Skills = null,
    ProjectNotes? Project = null,
    bool TranscriptMarkdown = false,
    bool PaneOn = true,
    IReadOnlySet<string>? DisabledTools = null,
    bool ProjectFile = true,
    bool McpEnabled = true,
    int McpTools = 0,
    bool GitEnabled = true,
    int GitTools = 0,
    bool ShellEnabled = true,
    int ShellTools = 0,
    bool ShellPolice = true,
    bool ObsidianEnabled = false,
    int ObsidianTools = 0,
    bool ObsidianAllowDelete = false,
    bool SqlEnabled = false,
    int SqlTools = 0,
    bool ShellNative = false,
    string? PlanDirective = null,
    bool HomeAssistantEnabled = false,
    int HomeAssistantTools = 0,
    bool OracleEnabled = false,
    int OracleTools = 0,
    bool MySqlEnabled = false,
    int MySqlTools = 0,
    bool UncEnabled = false,
    int UncTools = 0,
    bool UncFetch = false,
    bool UncWrite = false,
    bool DockerEnabled = false,
    int DockerTools = 0,
    bool DockerWrite = false,
    int HelpTools = 0,
    bool SqliteEnabled = false,
    int SqliteTools = 0,
    bool PostgresEnabled = false,
    int PostgresTools = 0,
    bool WebEnabled = false,
    int WebTools = 0,
    bool Download = false,
    AskLimits? Ask = null,
    bool SessionsEnabled = false,
    int SessionTools = 0,
    bool MemorySave = true,
    bool SqliteWrite = false,
    ServerWrites ServerWrites = ServerWrites.None,
    bool ImagesEnabled = false,
    int ImageTools = 0,
    bool AdvisorsEnabled = false,
    int AdvisorTools = 0,
    bool ShoppingEnabled = false,
    int ShoppingTools = 0,
    bool GlobalSkills = true,
    bool EventLogEnabled = false,
    int EventLogTools = 0,
    bool TimersEnabled = true,
    AdminRules Admin = AdminRules.None,
    bool ClockEnabled = true,
    bool DuckDbEnabled = false,
    int DuckDbTools = 0,
    bool DuckDbWrite = false,
    IReadOnlyList<Mcp.McpServerNote>? McpNotes = null,
    bool MemoryHere = false,
    int ProjectNotOffered = 0,
    bool SkillEditor = true,
    bool ShellPoliceDatabases = true,
    bool ObsidianReadme = false,
    string? DefaultPersona = null,
    MentionSigns Mentions = MentionSigns.None)
{
    /// <summary>
    /// These facts with the group <paramref name="group"/> switches turned off (2026-11-02, the review: the <c>/usage</c> Context tab's
    /// share, <c>off saves</c> until 2026-11-27, counts the prompt's sentences too): the flag or the list that switch drives cleared, the rest as it was. A group
    /// with no sentence of its own (printing, the camera, the screen, YouTube) is these facts unchanged. Its mention sign goes with it
    /// (2026-12-29): <c>%</c> once the last database family is off, ComfyUI's <c>*</c> all it has.
    /// </summary>
    public SystemPromptFacts Without(SettingsField group)
    {
        var less = WithoutGroup(group);
        var mentions = less.Mentions
            & ~(less.FilesEnabled ? MentionSigns.None : MentionSigns.File)
            & ~(less.SkillsEnabled ? MentionSigns.None : MentionSigns.Skill)
            & ~(less.Sql || less.Oracle || less.MySql || less.Sqlite || less.DuckDb || less.Postgres ? MentionSigns.None : MentionSigns.Database)
            & ~(less.UncEnabled ? MentionSigns.None : MentionSigns.Share)
            & ~(group == SettingsField.ComfyTools ? MentionSigns.Workflow : MentionSigns.None);
        return mentions == less.Mentions ? less : less with { Mentions = mentions };
    }

    private SystemPromptFacts WithoutGroup(SettingsField group) => group switch
    {
        SettingsField.FileTools => this with { FilesEnabled = false, Download = false },
        SettingsField.WebTools => this with { WebEnabled = false, Download = false },
        SettingsField.AskUser => this with { Ask = null },
        SettingsField.SessionTool => this with { SessionsEnabled = false },
        SettingsField.MemoryMode => this with { Memory = false, Memories = [] },
        SettingsField.AgentSkills => this with { SkillsEnabled = false },
        SettingsField.McpServers => this with { McpEnabled = false },
        SettingsField.GitLibTools => this with { GitEnabled = false },
        SettingsField.ShellCommandPolicy => this with { ShellEnabled = false },
        SettingsField.ObsidianTools => this with { ObsidianEnabled = false },
        SettingsField.SqlTools => this with { SqlEnabled = false },
        SettingsField.OracleTools => this with { OracleEnabled = false },
        SettingsField.MySqlTools => this with { MySqlEnabled = false },
        SettingsField.SqliteTools => this with { SqliteEnabled = false },
        SettingsField.DuckDbTools => this with { DuckDbEnabled = false },
        SettingsField.PostgresTools => this with { PostgresEnabled = false },
        SettingsField.UncTools => this with { UncEnabled = false },
        SettingsField.DockerTools => this with { DockerEnabled = false },
        SettingsField.EventLogTools => this with { EventLogEnabled = false, Admin = Admin & ~AdminRules.DirectoryLockout },
        SettingsField.HomeAssistantTools => this with { HomeAssistantEnabled = false },
        SettingsField.ShoppingTools => this with { ShoppingEnabled = false },
        SettingsField.Advisors => this with { AdvisorsEnabled = false },
        SettingsField.ImageTools => this with { ImagesEnabled = false },
        SettingsField.TimerTools => this with { TimersEnabled = false },
        SettingsField.ClockTools => this with { ClockEnabled = false },
        SettingsField.HelpTools => this with { HelpTools = 0 },
        SettingsField.NetworkTools => this with { Admin = Admin & ~(AdminRules.Network | AdminRules.NetworkEcho) },
        SettingsField.ServiceTools => this with { Admin = Admin & ~(AdminRules.Services | AdminRules.ServiceWrites | AdminRules.ServiceStartTypes) },
        SettingsField.TaskTools => this with { Admin = Admin & ~(AdminRules.Tasks | AdminRules.TaskWrites) },
        SettingsField.DirectoryTools => this with { Admin = Admin & ~(AdminRules.Directory | AdminRules.DirectoryLockout) },
        SettingsField.MonitorTools => this with { Admin = Admin & ~AdminRules.Monitors },
        _ => this,
    };

    /// <summary>
    /// These facts without one MCP server's notes (2026-11-20, the mcp-ask review's #97): what a server's own <c>/usage</c> row saves. Its
    /// switch is the shared <c>MCP servers</c>, so <see cref="Without(SettingsField)"/> would count every server's notes and the MCP rule
    /// under each row. The notes' order is kept, so the rest measure as the turn sends them.
    /// </summary>
    public SystemPromptFacts WithoutMcpServer(string server) =>
        McpNotes is { Count: > 0 } notes ? this with { McpNotes = notes.Where(n => !string.Equals(n.Server, server, StringComparison.Ordinal)).ToList() } : this;

    /// <summary>Whether the rules carry <see cref="Assistant.EventLogRuleHere"/> (Windows' sentence, or the Mac's since 2026-10-18): tools on, the switch on with a reader (wevtapi, or the unified log on a Mac) and an event-log tool offered (2026-10-15).</summary>
    public bool EventLog => ToolsEnabled && EventLogEnabled && EventLogTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.ShoppingRule"/>: tools on, the switch on and a shopping tool offered (2026-10-11).</summary>
    public bool Shopping => ToolsEnabled && ShoppingEnabled && ShoppingTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.NeonAdvisorRule"/>: tools on, <c>Advisors enabled</c> with an advisor listed, and the tool offered (2026-10-10).</summary>
    public bool Advisors => ToolsEnabled && AdvisorsEnabled && AdvisorTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.ImageRule"/>: tools on, the switch on and a picture tool offered (2026-10-10).</summary>
    public bool Images => ToolsEnabled && ImagesEnabled && ImageTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.WebRule"/>: tools on, the switch on and at least one web tool offered (2026-10-04).</summary>
    public bool Web => ToolsEnabled && WebEnabled && WebTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.SessionRule"/>: tools on, the switch on and the session tool offered (2026-10-04).</summary>
    public bool Sessions => ToolsEnabled && SessionsEnabled && SessionTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.HomeAssistantRule"/>: tools on, the server set with the switch on, and at least one Home Assistant tool offered (2026-09-28).</summary>
    public bool HomeAssistant => ToolsEnabled && HomeAssistantEnabled && HomeAssistantTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.McpRule"/>: tools on, the MCP switch on and at least one MCP tool offered.</summary>
    public bool Mcp => ToolsEnabled && McpEnabled && McpTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.GitRule"/>: tools on, the Git switch on and at least one git tool offered (2026-09-20).</summary>
    public bool Git => ToolsEnabled && GitEnabled && GitTools > 0;

    /// <summary>Whether the rules carry a shell rule: tools on, the policy not off and at least one shell tool offered (2026-09-21).</summary>
    public bool Shell => ToolsEnabled && ShellEnabled && ShellTools > 0;

    /// <summary>Whether that rule's head says the shell stays under the working directory (the police on, 2026-09-22); true without a shell rule, so the default holds (<see cref="Assistant.ShellRuleFor(bool)"/>).</summary>
    public bool Police => !Shell || ShellPolice;

    /// <summary>
    /// Whether the database rules keep their shell clause (2026-12-04, the police's jurisdiction): the police and its Databases check on; true
    /// without a shell rule, as the real prompt keeps it.
    /// </summary>
    public bool DatabasesPoliced => !Shell || (ShellPolice && ShellPoliceDatabases);

    /// <summary>Whether the shell rule is followed by <see cref="Assistant.ShellNativeRule"/> (2026-09-26): a shell rule, and the setting on.</summary>
    public bool Native => Shell && ShellNative;

    /// <summary>Whether the rules carry <see cref="Assistant.ObsidianRule"/>: tools on, a vault set with its switch on, and at least one vault tool offered (2026-09-22).</summary>
    public bool Obsidian => ToolsEnabled && ObsidianEnabled && ObsidianTools > 0;

    /// <summary>Whether that rule is followed by <see cref="Assistant.ObsidianDeleteRule"/>: <c>vault_delete</c> offered — the setting <c>Obsidian allow delete</c> on and the tool not switched off (later on 2026-09-22).</summary>
    public bool ObsidianDelete => Obsidian && ObsidianAllowDelete && !Off(NeonSidekick.Llm.Tools.VaultDeleteTool.ToolName);

    /// <summary>Whether the vault sentences end with <see cref="Assistant.ObsidianReadmeRule"/> (2026-12-18): a README.md at the vault's root, and <c>vault_read</c> not switched off.</summary>
    public bool VaultReadme => Obsidian && ObsidianReadme && !Off(NeonSidekick.Llm.Tools.VaultReadTool.ToolName);

    /// <summary>Whether the rules carry <see cref="Assistant.SqlRule"/>: tools on, a connection defined with the switch on, and at least one SQL tool offered (2026-09-23).</summary>
    public bool Sql => ToolsEnabled && SqlEnabled && SqlTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.OracleRule"/>: tools on, a connection defined with the switch on, and at least one Oracle tool offered (2026-09-30).</summary>
    public bool Oracle => ToolsEnabled && OracleEnabled && OracleTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.MySqlRule"/>: tools on, a connection defined with the switch on, and at least one MySQL tool offered (2026-09-30).</summary>
    public bool MySql => ToolsEnabled && MySqlEnabled && MySqlTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.SqliteRule"/>: tools on, something to open with the switch on, and at least one SQLite tool offered (2026-10-04).</summary>
    public bool Sqlite => ToolsEnabled && SqliteEnabled && SqliteTools > 0;

    /// <summary>Whether that rule is followed by <see cref="Assistant.SqliteWriteRule"/>: <c>sqlite_execute</c> offered (2026-10-05, <c>SQLite mode</c> read-write, a pane, not switched off).</summary>
    public bool SqliteWriting => Sqlite && SqliteWrite;

    /// <summary>Whether the rules carry <see cref="Assistant.DuckDbRule"/>: tools on, something to open with the switch on, and at least one DuckDB tool offered (2026-10-25).</summary>
    public bool DuckDb => ToolsEnabled && DuckDbEnabled && DuckDbTools > 0;

    /// <summary>Whether that rule is followed by <see cref="Assistant.DuckDbWriteRule"/>: <c>duckdb_execute</c> offered (<c>DuckDB mode</c> read-write, a pane, not switched off).</summary>
    public bool DuckDbWriting => DuckDb && DuckDbWrite;

    /// <summary>Whether the rules carry <see cref="Assistant.PostgresRule"/>: tools on, a connection defined with the switch on, and at least one PostgreSQL tool offered (2026-10-04).</summary>
    public bool Postgres => ToolsEnabled && PostgresEnabled && PostgresTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.UncRule"/>: tools on, a share defined with the switch on, and at least one UNC tool offered (2026-09-30).</summary>
    public bool Unc => ToolsEnabled && UncEnabled && UncTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.DockerRule"/>: tools on, the switch on, and at least one Docker tool offered (2026-10-02).</summary>
    public bool Docker => ToolsEnabled && DockerEnabled && DockerTools > 0;

    /// <summary>Whether the rules carry <see cref="Assistant.HelpRule"/>: tools on and <c>neon_help</c> offered (2026-10-02).</summary>
    public bool Help => ToolsEnabled && HelpTools > 0;

    /// <summary>The next turn's reply is styled Markdown and asked for as such (<see cref="ChatScreen.MarkdownTurn"/>): the setting, the pane, and the turn not spoken.</summary>
    public bool Markdown => ChatScreen.MarkdownTurn(TranscriptMarkdown, PaneOn, TtsOutput && SpeechReady);

    /// <summary>Whether <paramref name="tool"/> is switched off on <c>/tools</c>.</summary>
    public bool Off(string tool) => DisabledTools is not null && DisabledTools.Contains(tool);

    /// <summary>Whether the opening <c>recall_memory</c> call rides: memory on and the tool not switched off — else the list is in the prompt (2026-09-19).</summary>
    public bool Recall => Memory && !Off(RecallMemoryTool.ToolName);

    /// <summary>The <c>Memory mode</c> word for the Prompt tab's memory status (2026-10-04): read-write, read-only or disabled.</summary>
    public string MemoryModeName => !Memory ? MemoryMode.Off : MemorySave ? MemoryMode.ReadWrite : MemoryMode.ReadOnly;

    /// <summary>Whether the rules carry <see cref="Assistant.TimerRule"/>: any of the three timer tools not switched off on <c>/tools</c> (2026-09-20; the emptied group drops its sentence).</summary>
    public bool Timers => TimersEnabled && !(Off(StartTimerTool.ToolName) && Off(StopTimerTool.ToolName) && Off(ListTimersTool.ToolName));

    /// <summary>Whether the rules carry <see cref="Assistant.ClockRule"/>: <c>Clock tools</c> on and any of the three clock tools not switched off on <c>/tools</c> (2026-10-18, the timers' rule).</summary>
    public bool Clock => ClockEnabled && !(Off(GetCurrentTimeTool.ToolName) && Off(ShiftDateTool.ToolName) && Off(DateDifferenceTool.ToolName));
}

/// <summary>
/// One section of the system message: a status heading and the text under it (empty when the section is
/// left out). Every section is a part of the system message since 2026-09-26 — the opening calls and the
/// request fields are no longer on the tab, so the Prompt / Request split went with them. The heading in two parts
/// since 2026-10-03 — <paramref name="Label"/> (<c>Memory</c>) and <paramref name="Status"/> (<c>on, 3 facts remembered</c>) —
/// so the pane's rule can set them apart; <see cref="Heading"/> joins them as the plain lines always had them.
/// </summary>
public sealed record SystemPromptSection(string Label, string Status, string Body)
{
    /// <summary>The plain heading: <c>Memory — read-write, 3 facts remembered</c>, the label alone with no status. Pinned.</summary>
    public string Heading => Status.Length > 0 ? $"{Label} — {Status}" : Label;

    /// <summary>True for a section whose text is in the system message.</summary>
    public bool InPrompt => Body.Length > 0;
}

/// <summary>A group of the Tools tab: its name, why it is not offered (if it is not), its tools, and whether the next turn offers them.</summary>
/// <param name="Name">The group's name and count: <c>Files (14)</c>.</param>
/// <param name="Note">Why the group is not offered (<c>not offered: file tools is off</c>), empty while it is — dim in the description column on the pane, so a long reason never widens the name column.</param>
/// <param name="Tools">The tools of the group, in the order the turn offers them.</param>
/// <param name="Offered">Whether the next turn offers the group.</param>
public sealed record ToolGroup(string Name, string Note, IReadOnlyList<AIFunction> Tools, bool Offered)
{
    /// <summary>The plain-line heading: the name, then <c> — </c> and the note when there is one (<c>Files (14) — not offered: file tools is off</c>). Pinned.</summary>
    public string Title => Note.Length > 0 ? $"{Name} — {Note}" : Name;

    /// <summary>
    /// Why a single tool of an offered group is not offered (2026-09-19), by name: <c>not offered: switched off in /tools</c>,
    /// <c>download_file</c> under <c>File tools</c> off, <c>load_skill</c> with no skill installed. Empty for every tool the turn offers.
    /// </summary>
    public IReadOnlyDictionary<string, string> ToolNotes { get; init; } = EmptyNotes;

    /// <summary>The settings row that switches the whole group (<c>File tools</c> for Files …; <c>Clock tools</c>, <c>Timer tools</c> and <c>Help tools</c> for the standing groups since 2026-10-15 and 2026-10-18); null for a group without one.</summary>
    public SettingsField? Switch { get; init; }

    /// <summary>
    /// The one reason an off group is off, as the screen reads it (2026-10-04, the UI review: <c>/tools</c>' heading listed every reason
    /// a group can be off — "the switch is off, there is no camera support, or the model reads no pictures"); null for an offered group
    /// or one with a single reason, whose heading says the switch.
    /// </summary>
    public string? OffReason { get; init; }

    /// <summary>The group's bare name, without the count (<c>Files</c>, <c>MCP chrome</c>): what <see cref="SystemPromptSummary.OfferedOnly"/> recounts from (2026-09-26).</summary>
    public string Label { get; init; } = Name;

    /// <summary>The count in <see cref="Name"/> alone (<c>14</c>, <c>12 of 14</c>, <see cref="SystemPromptSummary.GroupCount"/>): what the pane's heading rule shows after the label (2026-10-03). Every tool by default.</summary>
    public string Count { get; init; } = Tools.Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether the next turn offers <paramref name="tool"/>: the group offered and no note on the tool.</summary>
    public bool Offers(string tool) => Offered && !ToolNotes.ContainsKey(tool);

    private static readonly IReadOnlyDictionary<string, string> EmptyNotes = new Dictionary<string, string>(0, StringComparer.Ordinal);
}

/// <summary>
/// The system prompt's content on <c>/usage</c>' Prompt, Tools and Skills tabs (<c>/sys</c>' own pane until 2026-11-07): pure builders with pinned wording over <see cref="SystemPromptFacts"/>
/// and the tool lists. The Prompt tab is the system message the next turn sends, section by section
/// under a status heading, in the order <see cref="Assistant.SystemPrompt(bool, IReadOnlyList{string}, string, string, string)"/>
/// joins them — the bodies of the sections marked in the prompt, joined by a blank line, ARE that
/// string, and a test pins it — and nothing else: persona, operating rules, project notes, memory,
/// skills and, on a spoken turn, the voice directive (2026-09-26, the user's call: the reply-format and
/// per-tool-group headings, the opening calls and the request fields went; the rules carry the sentences
/// those headings described, and the Tools tab the tools). The Tools tab lists every tool the turn offers,
/// grouped, name and description, in one grid — and only those: a tool or a group the turn does not send is left out
/// (<see cref="OfferedOnly"/>, 2026-09-26). Every heading in <see cref="Theme.SectionHeading"/> over rows
/// labelled in <see cref="Theme.AccentSecondary"/>. <c>Text</c> cells everywhere, never <c>Markup</c>: a persona or a
/// remembered fact may hold brackets.
/// </summary>
public static partial class SystemPromptSummary
{
    /// <summary>The tab titles.</summary>
    public const string PromptTabTitle = "Prompt";
    public const string ToolsTabTitle = "Tools";

    /// <summary>The Skills tab's title (2026-11-07, the user's ask: the catalog's own tab on <c>/usage</c>).</summary>
    public const string SkillsTabTitle = "Skills";

    /// <summary>The tail of the Memory group while the setting <c>Memory mode</c> is disabled (2026-10-04; <c>memory is off</c> until then). Pinned.</summary>
    public const string MemoryOffSuffix = "memory mode is off";

    /// <summary>Why <c>save_memory</c> is not offered while <c>Memory mode</c> is read-only (2026-10-04). Pinned.</summary>
    public const string MemoryReadOnlySuffix = "memory mode is read-only";

    /// <summary>The tail of every heading that the setting <c>Model › Offer tools</c> turned off. Pinned.</summary>
    public const string ToolsOffSuffix = "Model › Offer tools is off";

    /// <summary>The tail of the Files group and the rules heading while the setting <c>File tools</c> is off (2026-09-15). Pinned.</summary>
    public const string FilesOffSuffix = "file tools is off";

    /// <summary>The tail of the Questions group while the setting <c>Ask user</c> is off (2026-09-15). Pinned.</summary>
    public const string AskOffSuffix = "ask user is off";

    /// <summary>The tail of the Questions group while the bottom pane is off (<c>ask_user</c> has nowhere to draw, 2026-09-15). Pinned.</summary>
    public const string NoPaneSuffix = "no pane";

    /// <summary>The tail of the Skills group and the skills section while the setting <c>Agent skills</c> is off (2026-09-16; the project notes too until 2026-11-30). Pinned.</summary>
    public const string SkillsOffSuffix = "agent skills is off";

    /// <summary>The Skills section's status note while the profile has <c>Global skills</c> off (2026-10-13), beside the external count. Pinned.</summary>
    public const string GlobalOffSuffix = "global off";

    /// <summary>The Project notes row's reason while the toggle on <c>/skills</c>' Options tab is off (later on 2026-09-19; its Project tab until 2026-10-01). Pinned.</summary>
    public const string ProjectFileOffSuffix = "Project file is off on the Options tab of /skills";

    /// <summary>The tail of the Sessions group while the setting <c>Session tools</c> is off (2026-09-18; "session tool is off" until 2026-11-21, as <see cref="ClockOffSuffix"/> reads since). Pinned.</summary>
    public const string SessionsOffSuffix = "Session tools is off";

    /// <summary>The tail of the Git group while the setting <c>GitLib tools</c> is off (2026-09-20; renamed 2026-09-21 and again 2026-09-30). Pinned.</summary>
    public const string GitOffSuffix = "gitlib tools is off";

    /// <summary>The tail of the Shell group while the setting <c>Shell policy</c> is <c>off</c> (2026-09-21). Pinned.</summary>
    public const string ShellOffSuffix = "Shell policy is off";

    /// <summary>The tail of the Obsidian group while the vault tools cannot be offered: the switch off, or no vault set (2026-09-22). Pinned.</summary>
    public const string ObsidianOffSuffix = "Obsidian tools is off or no vault is set";

    /// <summary>The tail of the SQL group while the SQL tools cannot be offered: the switch off, or no connection of <c>sql.json</c> offered (2026-09-23). Pinned.</summary>
    public const string SqlOffSuffix = "SQL tools is off or no connection in sql.json is offered";

    /// <summary>The tail of the Oracle group while the Oracle tools cannot be offered: the switch off, or no connection of <c>oracle.json</c> offered (2026-09-30). Pinned.</summary>
    public const string OracleOffSuffix = "Oracle tools is off or no connection in oracle.json is offered";

    /// <summary>The tail of the MySQL group while the MySQL tools cannot be offered (2026-09-30). Pinned.</summary>
    public const string MySqlOffSuffix = "MySQL tools is off or no connection in mysql.json is offered";

    /// <summary>After the SQLite heading while the group is not offered (2026-10-04). Pinned.</summary>
    public const string SqliteOffSuffix = "SQLite tools is off, or no database in sqlite.json is offered and SQLite sandbox files is off";

    /// <summary>After the DuckDB heading while the group is not offered (2026-10-25). Pinned.</summary>
    public const string DuckDbOffSuffix = "DuckDB tools is off, or no database in duckdb.json is offered and DuckDB sandbox files is off";

    /// <summary>After the Postgres heading while the group is not offered (2026-10-04). Pinned.</summary>
    public const string PostgresOffSuffix = "PostgreSQL tools is off or no connection in postgres.json is offered";

    /// <summary>The tail of the UNC group while the UNC tools cannot be offered: the switch off, or no share of <c>unc.json</c> offered (2026-09-30). Pinned.</summary>
    public const string UncOffSuffix = "UNC tools is off or no share in unc.json is offered";

    /// <summary>The tail of the Docker group while its tools cannot be offered: the switch off (2026-10-02). Pinned.</summary>
    public const string DockerOffSuffix = "Docker tools is off";

    /// <summary>The tail of the Image group while its tools cannot be offered: the switch off (2026-10-10, the picture tools' own group). Pinned.</summary>
    public const string ImagesOffSuffix = "Image tools is off";

    /// <summary>The tail of the Shopping group while its tools cannot be offered: the switch off (2026-10-11). Pinned.</summary>
    public const string ShoppingOffSuffix = "Shopping tools is off";

    /// <summary>The Timers group's note while <c>Timer tools</c> is off (later on 2026-10-15). Pinned.</summary>
    public const string TimersOffSuffix = "Timer tools is off";

    /// <summary>The Clock group's note while <c>Clock tools</c> is off (2026-10-18). Pinned.</summary>
    public const string ClockOffSuffix = "Clock tools is off";

    /// <summary>The Help group's note while <c>Help tools</c> is off (2026-10-18). Pinned.</summary>
    public const string HelpOffSuffix = "Help tools is off";

    /// <summary>The tail of the Event logs group while its tools cannot be offered: the switch off, or not Windows (2026-10-15). Pinned.</summary>
    public const string EventLogOffSuffix = "Event log tools is off, or this is not Windows";

    /// <summary>The Mac's tail of the Event logs group while its tools cannot be offered (2026-10-18, the Mac event-log plan): never "not Windows" there. Pinned.</summary>
    public const string MacEventLogOffSuffix = "Event log tools is off, or the unified log has no reader here";

    /// <summary>
    /// The Event logs group's note while it is offered with no computer ticked (2026-10-15, the plan: on with nothing ticked is not "off").
    /// Pinned.
    /// </summary>
    public const string EventLogFilesOnlyNote = "no computer ticked; .evtx files only";

    /// <summary>The Mac's note when <c>local</c> is unticked (2026-10-20, the code review): the archives are all the tools read then.</summary>
    public const string MacEventLogArchivesOnlyNote = "local not ticked; .logarchive folders only";

    /// <summary>Why the profile advisors' group is not offered (2026-10-10). Pinned.</summary>
    public const string AdvisorsOffSuffix = "Advisors enabled is off";

    /// <summary>The tail of the ComfyUI group while the image tools cannot be offered (2026-09-24). Pinned.</summary>
    public const string ComfyOffSuffix = "ComfyUI tools is off, no ComfyUI URL is set or no workflow is offered";

    /// <summary>The tail of the Home Assistant group while its tools cannot be offered (2026-09-28). Pinned.</summary>
    public const string HomeAssistantOffSuffix = "Home Assistant tools is off, or no Home Assistant URL or API key is set";

    /// <summary>Why the print group is not offered (2026-09-28).</summary>
    public const string PrintOffSuffix = "Print tools is off";

    /// <summary>After the Camera heading while <c>camera_capture</c> is not offered (2026-10-02). Pinned.</summary>
    public const string CameraOffSuffix = "Camera tools is off, there is no pane or camera support, or the model reads no pictures";

    /// <summary>After the Screen heading while the screen tools are not offered (2026-10-04). Pinned.</summary>
    public const string ScreenOffSuffix = "Screen tools is off, there is no pane or screen capture support, or the model reads no pictures";

    /// <summary>After the YouTube heading while its tools are not offered (2026-10-05). Pinned.</summary>
    public const string YouTubeOffSuffix = "YouTube tools is off, or there is neither a YouTube API key nor a video window";

    /// <summary>
    /// After the Video heading while the video file tools are not offered (2026-11-12): the switch alone, since every play has a place (the
    /// window, the phone or the default app). Pinned.
    /// </summary>
    public const string VideoOffSuffix = "Video tools is off";

    /// <summary>The note on <c>youtube_playlist</c> while no key is set (on <c>youtube_search</c> from 2026-10-05 until 2026-12-07): searching and playing still work. Pinned.</summary>
    public const string NoYouTubeKeySuffix = "no YouTube API key is set";

    /// <summary>The note on <c>execute_code</c> while none of the languages <c>Shell › Code languages</c> names is installed (2026-09-21). Pinned.</summary>
    public const string NoInterpreterSuffix = "no interpreter found for the languages in Shell › Code languages";

    /// <summary>A render tool's row with no browser found to draw with (2026-11-17, #84).</summary>
    public const string NoBrowserSuffix = "no browser to draw with";

    /// <summary>The note on a tool switched off by name on <c>/tools</c> (2026-09-19). Pinned.</summary>
    public const string DisabledSuffix = "switched off in /tools";

    /// <summary><c>skill_editor</c>'s note while it is switched off (2026-11-30): the row that switches it, not the generic suffix.</summary>
    public const string SkillEditorOffSuffix = "Skill editor is off on /tools › Core › Skills";

    /// <summary><c>command_editor</c> switched off (2026-12-13): its row on Core › Skills, under Skill editor's. Pinned.</summary>
    public const string CommandEditorOffSuffix = "Command editor is off on /tools › Core › Skills";

    /// <summary><c>command_editor</c>'s group (2026-12-13), sorted between Clock and Files.</summary>
    public const string CommandsGroup = "Commands";

    /// <summary>The note on an MCP tool switched off by name on <c>/mcp</c>' Tools tab (2026-09-20). Pinned.</summary>
    public const string McpDisabledSuffix = "switched off in /mcp";

    /// <summary>The MCP groups' reason while the setting <c>MCP servers</c> is off. Pinned.</summary>
    public const string McpOffSuffix = "MCP servers is off";

    /// <summary>The MCP groups' name prefix: <c>MCP docker (14)</c>.</summary>
    public const string McpGroupPrefix = "MCP ";

    /// <summary>
    /// <c>mcp_read</c>'s group (2026-11-21, feature idea #33). Never starting with <see cref="McpGroupPrefix"/>: <c>/usage</c> › Context reads
    /// a group with that prefix as a server's and would take this one for a server called "resources". Pinned.
    /// </summary>
    public const string McpResourcesGroup = "Resources (MCP)";

    /// <summary>The note on <c>load_skill</c> while no skill is installed (the tool is dropped then; the <c>/tools</c> list says so, 2026-09-19). Pinned.</summary>
    public const string NoSkillSuffix = "no skill installed";

    /// <summary>The tail of the memory heading while the list is in the prompt because <c>recall_memory</c> is switched off on <c>/tools</c> (2026-09-19): <c>recall_memory is off in /tools</c>. Pinned.</summary>
    public static string ToolOff(string tool) => $"{tool} is off in /tools";

    // ── The Prompt tab ──────────────────────────────────────────────────────

    /// <summary>The sections in prompt order, nothing else (2026-09-26): the voice directive only while it is included. Pinned.</summary>
    public static IReadOnlyList<SystemPromptSection> PromptSections(SystemPromptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var sections = new List<SystemPromptSection>(6);

        bool custom = !string.IsNullOrWhiteSpace(facts.Persona);
        string persona = custom ? facts.Persona!.Trim() : facts.DefaultPersona ?? Assistant.DefaultPersona;
        sections.Add(new(
            "Persona",
            custom ? $"{PersonaFile.FileName} ({persona.Length.ToString(CultureInfo.InvariantCulture)} chars)" : "default",
            persona));

        bool customRules = !string.IsNullOrWhiteSpace(facts.OperatingRules);
        string defaultLabel = !facts.ToolsEnabled ? $"default ({ToolsOffSuffix})" : !facts.FilesEnabled ? $"default ({FilesOffSuffix})" : "default";
        string rules = customRules ? facts.OperatingRules!.Trim() : Assistant.DefaultRules(facts.Markdown, facts.ToolsEnabled, facts.FilesEnabled, web: facts.Web, ask: facts.ToolsEnabled ? facts.Ask : null, sessions: facts.Sessions, download: facts.Download, delete: !facts.Off(DeleteTool.ToolName), mcp: facts.Mcp, timers: facts.Timers, git: facts.Git, shell: facts.Shell, police: facts.Police, obsidian: facts.Obsidian, obsidianDelete: facts.ObsidianDelete, sql: facts.Sql, native: facts.Native, homeAssistant: facts.HomeAssistant, oracle: facts.Oracle, mysql: facts.MySql, unc: facts.Unc, uncFetch: facts.Unc && facts.UncFetch, uncWrite: facts.Unc && facts.UncWrite, docker: facts.Docker, dockerWrite: facts.Docker && facts.DockerWrite, help: facts.Help, sqlite: facts.Sqlite, postgres: facts.Postgres, sqliteWrite: facts.SqliteWriting, serverWrites: facts.ServerWrites, images: facts.Images, advisors: facts.Advisors, shopping: facts.Shopping, eventLog: facts.EventLog, admin: facts.ToolsEnabled ? facts.Admin : AdminRules.None, clock: facts.Clock, duckDb: facts.DuckDb, duckDbWrite: facts.DuckDbWriting, databasesPoliced: facts.DatabasesPoliced, obsidianReadme: facts.VaultReadme, mentions: facts.Mentions);
        sections.Add(new(
            OperataLabel,
            customRules ? $"{OperataFile.FileName} ({rules.Length.ToString(CultureInfo.InvariantCulture)} chars)" : defaultLabel,
            rules));

        // The project notes (2026-09-16): after the rules, tools or not, while Project file is on (independent of Agent skills since 2026-11-30).
        if (!facts.ProjectFile)
        {
            sections.Add(new(ProjectNotesLabel, $"off ({ProjectFileOffSuffix})", ""));
        }
        else if (facts.Project is { } project)
        {
            sections.Add(new(ProjectNotesLabel, $"{project.FileName} ({project.Text.Length.ToString(CultureInfo.InvariantCulture)} chars)", Assistant.ProjectNotesSection(project)));
        }
        else
        {
            sections.Add(new(ProjectNotesLabel, $"none ({string.Join(" / ", ProjectFile.FileNames)} not in the working directory)", ""));
        }

        string remembered = facts.Memories.Count == 1 ? "1 fact remembered" : $"{facts.Memories.Count.ToString(CultureInfo.InvariantCulture)} facts remembered";
        if (facts.Memory && facts.ToolsEnabled && facts.Recall)
        {
            // The list rides the opening call (2026-09-17): the section is the directive alone, the facts are under Also sent.
            sections.Add(new(MemoryLabel, $"{facts.MemoryModeName}, directive (the list rides the opening {RecallMemoryTool.ToolName} call)", MemoryPrompt.Section(facts.Memories, tools: true, save: facts.MemorySave, here: facts.MemoryHere)));
        }
        else if (facts.Memory && facts.ToolsEnabled)
        {
            // recall_memory switched off on /tools (2026-09-19): nothing can carry the list, so it rides the prompt as under Model › Offer tools off.
            sections.Add(new(MemoryLabel, $"{facts.MemoryModeName}, {remembered} (in the prompt: {ToolOff(RecallMemoryTool.ToolName)})", MemoryPrompt.Section(facts.Memories, tools: false)));
        }
        else if (facts.Memory)
        {
            sections.Add(new(MemoryLabel, $"{facts.MemoryModeName}, {remembered}", MemoryPrompt.Section(facts.Memories, tools: false)));
        }
        else
        {
            sections.Add(new(MemoryLabel, MemoryMode.Off + ", not included", ""));
        }

        // The skills block (2026-09-16): after the memory section, only with tools to load one.
        sections.Add(new(SkillsLabel, SkillsStatus(facts), SkillsSent(facts) ? SkillsPrompt.Section(facts.Skills ?? [], facts.GlobalSkills, facts.SkillEditor) : ""));

        // The MCP servers' notes (2026-11-19, feature idea #59) under the prompt's own gate: MCP tools offered, and notes to send.
        if (facts.Mcp && facts.McpNotes is { Count: > 0 } notes)
        {
            sections.Add(new(McpNotesLabel, McpNotesStatus(notes.Count, notes.Sum(n => n.Text.Length)), Mcp.McpText.NotesSection(notes)));
        }

        // Plan mode's directive only while planning (2026-09-26), where the prompt carries it: after the skills, ahead of the voice.
        if (facts.ToolsEnabled && !string.IsNullOrWhiteSpace(facts.PlanDirective))
        {
            sections.Add(new(PlanModeLabel, PlanModeStatus, facts.PlanDirective.Trim()));
        }

        // The voice directive only while it is in the prompt (2026-09-26): a "not included" heading on every silent turn was noise.
        // Since 2026-10-03 there is no default one, so it is in the prompt only when vocalia.md has text.
        if (facts.TtsOutput && facts.SpeechReady && !string.IsNullOrWhiteSpace(facts.VoiceDirective))
        {
            string voice = facts.VoiceDirective.Trim();
            sections.Add(new("Voice directive", $"{VocaliaFile.FileName} ({voice.Length.ToString(CultureInfo.InvariantCulture)} chars), included (speech output on, TTS ready), always last", voice));
        }

        return sections;
    }

    /// <summary>
    /// The Skills section's status: <c>off (agent skills is off)</c>, <c>not included (Model › Offer tools is off)</c>, or <c>on, 2 skills (1 external,
    /// global off)</c>. Out of <see cref="PromptSections"/> on 2026-11-07 so the Skills tab's heading says the same (the user's ask: skills got a tab).
    /// </summary>
    public static string SkillsStatus(SystemPromptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!facts.SkillsEnabled)
        {
            return $"off ({SkillsOffSuffix})";
        }

        if (!facts.ToolsEnabled)
        {
            return $"not included ({ToolsOffSuffix})";
        }

        var skills = facts.Skills ?? [];
        int external = skills.Count(s => s.Scope == SkillScope.External);
        int project = skills.Count(s => s.Scope == SkillScope.Project);
        var notes = new List<string>(4);
        if (external > 0)
        {
            notes.Add($"{external.ToString(CultureInfo.InvariantCulture)} external");
        }

        // The repo's skills (2026-11-23, feature idea #16): the trusted ones offered, and those listed but not offered.
        if (project > 0)
        {
            notes.Add($"{project.ToString(CultureInfo.InvariantCulture)} project");
        }

        if (facts.ProjectNotOffered > 0)
        {
            notes.Add($"{facts.ProjectNotOffered.ToString(CultureInfo.InvariantCulture)} project not offered");
        }

        if (!facts.GlobalSkills)
        {
            notes.Add(GlobalOffSuffix);
        }

        string count = (skills.Count == 0 ? "none installed" : skills.Count == 1 ? "1 skill" : $"{skills.Count.ToString(CultureInfo.InvariantCulture)} skills")
            + (notes.Count > 0 ? $" ({string.Join(", ", notes)})" : "");
        return $"on, {count}";
    }

    /// <summary>
    /// The system message the next turn sends for <paramref name="facts"/>: <see cref="PromptSections"/> joined, the Prompt tab's sections plus
    /// the Skills tab's block (2026-11-08, the review: the skills left the Prompt tab on 2026-11-07).
    /// </summary>
    public static string SystemPrompt(SystemPromptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return Assistant.SystemPrompt(
            facts.TtsOutput && facts.SpeechReady,
            facts.Memory ? facts.Memories : null,
            facts.Persona,
            facts.OperatingRules,
            facts.VoiceDirective,
            facts.ToolsEnabled,
            files: facts.FilesEnabled,
            web: facts.Web,
            ask: facts.ToolsEnabled ? facts.Ask : null,
            sessions: facts.Sessions,
            download: facts.Download,
            project: facts.ProjectFile ? facts.Project : null,
            skills: facts.SkillsEnabled ? facts.Skills ?? [] : null,
            markdown: facts.Markdown,
            recall: facts.Recall,
            save: facts.MemorySave,
            delete: !facts.Off(DeleteTool.ToolName),
            mcp: facts.Mcp,
            timers: facts.Timers,
            git: facts.Git,
            shell: facts.Shell,
            police: facts.Police,
            databasesPoliced: facts.DatabasesPoliced,
            obsidian: facts.Obsidian,
            obsidianDelete: facts.ObsidianDelete,
            obsidianReadme: facts.VaultReadme,
            mentions: facts.Mentions,
            defaultPersona: facts.DefaultPersona,
            sql: facts.Sql,
            native: facts.Native,
            plan: facts.ToolsEnabled ? facts.PlanDirective : null,
            homeAssistant: facts.HomeAssistant,
            oracle: facts.Oracle,
            mysql: facts.MySql,
            unc: facts.Unc,
            uncFetch: facts.Unc && facts.UncFetch,
            uncWrite: facts.Unc && facts.UncWrite,
            docker: facts.Docker,
            dockerWrite: facts.Docker && facts.DockerWrite,
            help: facts.Help,
            sqlite: facts.Sqlite,
            postgres: facts.Postgres,
            sqliteWrite: facts.SqliteWriting,
            serverWrites: facts.ServerWrites,
            images: facts.Images,
            advisors: facts.Advisors,
            shopping: facts.Shopping,
            globalSkills: facts.GlobalSkills,
            eventLog: facts.EventLog,
            admin: facts.ToolsEnabled ? facts.Admin : AdminRules.None,
            clock: facts.Clock,
            duckDb: facts.DuckDb,
            duckDbWrite: facts.DuckDbWriting,
            mcpNotes: facts.McpNotes,
            skillEditor: facts.SkillEditor);
    }

    /// <summary>The label of the MCP servers' notes section (2026-11-19).</summary>
    public const string McpNotesLabel = "MCP server notes";

    /// <summary>The notes section's status: <c>2 servers (812 chars)</c>.</summary>
    public static string McpNotesStatus(int servers, int chars) =>
        servers.ToString(CultureInfo.InvariantCulture) + (servers == 1 ? " server (" : " servers (") + chars.ToString(CultureInfo.InvariantCulture) + " chars)";

    /// <summary>The Prompt tab's heading over plan mode's directive (2026-09-26): <see cref="PlanModeLabel"/> and <see cref="PlanModeStatus"/> as <see cref="SystemPromptSection.Heading"/> joins them. Pinned.</summary>
    public const string PlanModeHeading = PlanModeLabel + " — " + PlanModeStatus;

    /// <summary>The label of plan mode's section, the rule's (2026-10-03).</summary>
    public const string PlanModeLabel = "Plan mode";

    /// <summary>The status of plan mode's section, dim on the rule after <see cref="PlanModeLabel"/> (2026-10-03).</summary>
    public const string PlanModeStatus = "on, read-only tools until the plan is approved";

    internal const string ProjectNotesLabel = "Project notes";
    internal const string MemoryLabel = "Memory";
    internal const string SkillsLabel = "Skills";

    /// <summary>The operating rules' section, named after its file as Persona is (2026-11-27, the user's ask; "Operating rules" until then). Pinned.</summary>
    public const string OperataLabel = "Operata";

    /// <summary>
    /// The sections the Prompt tab shows: <see cref="PromptSections"/> without the skills catalog, which has had the Skills tab to itself since
    /// 2026-11-07 (the user's ask), and without the memory section, which has had the Memory tab since 2026-11-28 (Item #9 of the /usage
    /// cleanup, the user's pick: the tab shows the directive and the list), and without the project notes, which have had the Project tab
    /// since later that day (Item #18). <see cref="PromptSections"/> keeps all three: the Context tab's prompt count, its section rows and
    /// <see cref="SystemPrompt"/>'s test add them in.
    /// </summary>
    private static IEnumerable<SystemPromptSection> PromptTabSections(SystemPromptFacts facts) =>
        PromptSections(facts).Where(section => section.Label is not (SkillsLabel or MemoryLabel or ProjectNotesLabel));

    /// <summary>
    /// The Prompt tab: every section's heading as a rule (<see cref="SectionRule"/>, 2026-10-03, the user's ask: the
    /// Tools tab's look) — its label, then its status dim between two runs of the rule — and, when it has one, its text
    /// <see cref="BodyIndent"/> cells in under it. Since 2026-11-29 (the user's pick) the text is rendered as Markdown, safe for any file
    /// (<see cref="Body"/>); the tab's <c>s</c> toggle to the exact text went 2026-12-13 (the user's ask).
    /// </summary>
    public static IRenderable PromptTab(SystemPromptFacts facts)
    {
        var rows = new List<IRenderable>();
        foreach (var section in PromptTabSections(facts))
        {
            rows.Add(new SectionRule(SectionRule.Markup(section.Label, note: section.Status)));
            if (section.Body.Length > 0)
            {
                rows.Add(new Indented(Body(section.Body), BodyIndent));
            }

            // A space, not an empty Text: Rows adds a line break only after a child that rendered something.
            rows.Add(new Text(" "));
        }

        return new Rows(rows);
    }

    /// <summary>
    /// A section's text on the Prompt or Project tab (2026-11-29, the user's pick): as Markdown the way the trust View draws a <c>SKILL.md</c>
    /// (a link as <c>text (url)</c>, HTML off, no path links), under the hidden-lines warning, which ends at "hidden text." since the source
    /// toggle went (2026-12-13, the user's pick: the file itself is where to read it).
    /// </summary>
    internal static IRenderable Body(string text) =>
        Skills.SkillView.Warned(UI.Markdown.MarkdownView.Of(text), text, sourceTab: false);

    /// <summary>The Prompt tab as plain lines, for a console without the pane (the skills catalog under <see cref="SkillsLines"/> since 2026-11-07).</summary>
    public static IEnumerable<string> PromptLines(SystemPromptFacts facts)
    {
        foreach (var section in PromptTabSections(facts))
        {
            yield return section.Heading;
            if (section.Body.Length > 0)
            {
                foreach (var line in section.Body.Split('\n'))
                {
                    yield return "  " + line;
                }
            }
        }
    }

    // ── The Skills tab ──────────────────────────────────────────────────────

    /// <summary>The Skills tab's body when the catalog is on and empty (2026-11-07). Pinned.</summary>
    public const string NoSkillsLine = "No skill installed: /skills or /learn makes one.";   // "/skills adds one" until 2026-12-06 (/skills add retired)

    /// <summary>A locked skill's note on its rule (2026-11-07): the glyph of <c>/skills</c> and one word, never <see cref="SkillRecordText.LockedFooter"/>'s instructions. Pinned.</summary>
    public const string SkillLockedNote = SkillRecordText.LockGlyph + " locked";

    /// <summary>
    /// The note on one skill's rule (2026-11-07): its scope (<see cref="SkillScopes.Name"/>), then <see cref="SkillLockedNote"/> when locked.
    /// No disabled note (2026-11-08, the review): the turn's catalog never holds a disabled skill (<see cref="SkillCatalog.Skills"/>). Pinned.
    /// </summary>
    public static string SkillNote(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        string scope = SkillScopes.Name(skill.Scope);
        return skill.Locked ? scope + ", " + SkillLockedNote : scope;
    }

    /// <summary>The body under one skill's rule (2026-11-07): the description, the <c>SKILL.md</c> path, and the loader's warning when there is one.</summary>
    private static IEnumerable<string> SkillBody(Skill skill)
    {
        yield return skill.Description;
        yield return skill.FilePath;
        if (!string.IsNullOrWhiteSpace(skill.Warning))
        {
            yield return skill.Warning.Trim();
        }
    }

    /// <summary>Whether the next turn sends the skills block (2026-11-08, the review: one rule, not four copies): <c>Agent skills</c> on, with tools to load one.</summary>
    internal static bool SkillsSent(SystemPromptFacts facts) => facts.SkillsEnabled && facts.ToolsEnabled;

    /// <summary>The skills the tab lists: the turn's own catalog (<see cref="SystemPromptFacts.Skills"/>), and none while the block is not sent.</summary>
    internal static IReadOnlyList<Skill> SkillsShown(SystemPromptFacts facts) =>
        SkillsSent(facts) ? facts.Skills ?? [] : [];

    /// <summary>The block's directive as the next turn sends it (2026-11-08, the review), when it sends the block; without <c>skill_editor</c> the load-only one, or none with no skills (2026-11-26, the review's #38).</summary>
    private static string SkillsDirective(SystemPromptFacts facts) =>
        facts.SkillEditor ? SkillsPrompt.DirectiveFor(facts.Skills ?? [], facts.GlobalSkills)
        : (facts.Skills ?? []).Count == 0 ? "" : SkillsPrompt.LoadOnlyDirective;

    /// <summary>
    /// The Skills tab (2026-11-07, the user's ask: the catalog out of the Prompt tab, with more to say): the section's own heading and status
    /// (<see cref="SkillsStatus"/>), then, while the block is sent, its directive word for word (2026-11-08, the review: the Prompt tab no
    /// longer shows it), then one rule per catalog entry (its name, then <see cref="SkillNote"/>) over its description, its <c>SKILL.md</c>
    /// path and any warning. A shadowed skill is never sent, so it is not here; <c>/skills</c> lists it.
    /// </summary>
    public static IRenderable SkillsTab(SystemPromptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = new List<IRenderable> { new SectionRule(SectionRule.Markup(SkillsLabel, note: SkillsStatus(facts))) };
        var skills = SkillsShown(facts);
        if (SkillsSent(facts))
        {
            rows.Add(new Indented(new Text(SkillsDirective(facts), Theme.Body), BodyIndent));
            if (skills.Count == 0)
            {
                rows.Add(new Indented(new Text(NoSkillsLine, Theme.DimText), BodyIndent));
            }
        }

        foreach (var skill in skills)
        {
            // A space, not an empty Text: Rows adds a line break only after a child that rendered something.
            rows.Add(new Text(" "));
            rows.Add(new SectionRule(SectionRule.Markup(skill.Name, note: SkillNote(skill))));
            rows.Add(new Indented(new Text(string.Join('\n', SkillBody(skill)), Theme.Body), BodyIndent));
        }

        return new Rows(rows);
    }

    /// <summary>
    /// The Skills tab as plain lines, for a console without the pane (2026-11-07): headings as the Prompt lines write them, bodies two spaces in;
    /// the directive first while the block is sent (2026-11-08, the review), as on the tab.
    /// </summary>
    public static IEnumerable<string> SkillsLines(SystemPromptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        yield return new SystemPromptSection(SkillsLabel, SkillsStatus(facts), "").Heading;
        var skills = SkillsShown(facts);
        if (SkillsSent(facts))
        {
            yield return "  " + SkillsDirective(facts);
            if (skills.Count == 0)
            {
                yield return "  " + NoSkillsLine;
            }
        }

        foreach (var skill in skills)
        {
            yield return new SystemPromptSection(skill.Name, SkillNote(skill), "").Heading;
            foreach (var line in SkillBody(skill))
            {
                yield return "  " + line;
            }
        }
    }

    // ── The Tools tab ───────────────────────────────────────────────────────

    /// <summary>
    /// The groups in alphabetical order (<see cref="SortedGroups"/>, 2026-10-04; the comments below that place a group "after" another
    /// tell the order the turn offers them, the list's until then); the memory group is marked when memory is off,
    /// the web group when the web tools are, the files group when the file tools are, the questions
    /// group when the setting <c>Ask user</c> is (else when there is no pane), the sessions group when
    /// the setting <c>Session tools</c> is, every group when the setting <c>Model › Offer tools</c> is (the group's
    /// own reason first). Since 2026-09-19 a tool switched off by name (<paramref name="disabled"/>,
    /// <c>/tools</c>) is noted on its row (<see cref="ToolGroup.ToolNotes"/>) and the group's name counts
    /// what is left — <c>Files (12 of 14)</c>; <paramref name="skillInstalled"/> false notes <c>load_skill</c>
    /// as dropped (the <c>/tools</c> list passes it; <c>/usage</c> keeps the plain names). Pinned. <paramref name="browserNote"/> (2026-12-13):
    /// why the <c>browser_</c> tools in a whole web list aren't offered, null while they are.
    /// </summary>
    public static IReadOnlyList<ToolGroup> ToolGroups(
        IReadOnlyList<AIFunction> clock,
        IReadOnlyList<AIFunction> timers,
        IReadOnlyList<AIFunction> files,
        IReadOnlyList<AIFunction> memory,
        bool memoryEnabled,
        bool toolsEnabled = true,
        IReadOnlyList<AIFunction>? web = null,
        bool webEnabled = true,
        bool filesEnabled = true,
        IReadOnlyList<AIFunction>? questions = null,
        bool askEnabled = true,
        bool paneOn = true,
        IReadOnlyList<AIFunction>? skills = null,
        bool skillsEnabled = true,
        IReadOnlyList<AIFunction>? sessions = null,
        bool sessionsEnabled = true,
        IReadOnlySet<string>? disabled = null,
        bool skillInstalled = true,
        IReadOnlyList<McpServerTools>? mcp = null,
        bool mcpEnabled = true,
        IReadOnlyList<AIFunction>? mcpResources = null,
        IReadOnlyList<AIFunction>? git = null,
        bool gitEnabled = true,
        IReadOnlyList<AIFunction>? shell = null,
        bool shellEnabled = true,
        bool codeAvailable = true,
        bool drawable = true,
        IReadOnlyList<AIFunction>? obsidian = null,
        bool obsidianEnabled = true,
        IReadOnlyList<AIFunction>? sql = null,
        bool sqlEnabled = true,
        IReadOnlyList<AIFunction>? comfy = null,
        bool comfyEnabled = true,
        IReadOnlyList<AIFunction>? homeAssistant = null,
        bool homeAssistantEnabled = true,
        IReadOnlyList<AIFunction>? print = null,
        bool printEnabled = true,
        IReadOnlyList<AIFunction>? oracle = null,
        bool oracleEnabled = true,
        IReadOnlyList<AIFunction>? mysql = null,
        bool mysqlEnabled = true,
        IReadOnlyList<AIFunction>? unc = null,
        bool uncEnabled = true,
        IReadOnlyList<AIFunction>? docker = null,
        bool dockerEnabled = true,
        IReadOnlyList<AIFunction>? camera = null,
        bool cameraEnabled = true,
        IReadOnlyList<AIFunction>? help = null,
        IReadOnlyList<AIFunction>? screen = null,
        bool screenEnabled = true,
        IReadOnlyList<AIFunction>? sqlite = null,
        bool sqliteEnabled = true,
        IReadOnlyList<AIFunction>? postgres = null,
        bool postgresEnabled = true,
        bool memorySave = true,
        IReadOnlyList<AIFunction>? youTube = null,
        bool youTubeEnabled = true,
        bool youTubeKey = true,
        IReadOnlyList<AIFunction>? images = null,
        bool imagesEnabled = true,
        IReadOnlyList<AIFunction>? video = null,
        bool videoEnabled = true,
        IReadOnlyList<AIFunction>? advisors = null,
        bool advisorsEnabled = true,
        IReadOnlyList<AIFunction>? shopping = null,
        bool shoppingEnabled = true,
        IReadOnlyList<AIFunction>? eventLog = null,
        bool eventLogEnabled = true,
        bool eventLogTicked = true,
        bool timersEnabled = true,
        IReadOnlyList<AdminGroupSpec>? admin = null,
        bool clockEnabled = true,
        bool helpEnabled = true,
        AdminGroupSpec? monitors = null,
        IReadOnlyList<AIFunction>? duckDb = null,
        bool duckDbEnabled = true,
        IReadOnlyDictionary<string, string>? homeNotes = null,
        IReadOnlySet<string>? withheld = null,
        IReadOnlyList<AIFunction>? huggingFace = null,
        bool huggingFaceEnabled = false,
        IReadOnlyList<AIFunction>? commands = null,
        string? browserNote = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(timers);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(memory);
        string standing = toolsEnabled ? "" : NotOffered(ToolsOffSuffix);
        string memoryNote = !memoryEnabled ? NotOffered(MemoryOffSuffix) : standing;
        string webNote = !webEnabled ? NotOffered("web is off") : standing;
        string filesNote = !filesEnabled ? NotOffered(FilesOffSuffix) : standing;
        string questionsNote = !askEnabled ? NotOffered(AskOffSuffix) : !paneOn ? NotOffered(NoPaneSuffix) : standing;
        var groups = new List<ToolGroup>(8)
        {
            // The clock's own switch since 2026-10-18 (the user's ask): Clock tools.
            Group(ToolsText.ClockMenuTitle, clock, !clockEnabled ? NotOffered(ClockOffSuffix) : standing, clockEnabled && toolsEnabled, SettingsField.ClockTools, disabled),
            // The timers' own switch since later on 2026-10-15 (the user's ask): Timer tools.
            Group(ToolsText.TimersMenuTitle, timers, !timersEnabled ? NotOffered(TimersOffSuffix) : standing, timersEnabled && toolsEnabled, SettingsField.TimerTools, disabled),
        };
        if (help is not null)
        {
            // The app's own manual (2026-10-02): standing after the timers as the turn offers it; its own switch, Help tools, since 2026-10-18 (the user's ask).
            groups.Add(Group(HelpText.GroupTitle, help, !helpEnabled ? NotOffered(HelpOffSuffix) : standing, helpEnabled && toolsEnabled, SettingsField.HelpTools, disabled));
        }

        groups.Add(Group("Files", files, filesNote, filesEnabled && toolsEnabled, SettingsField.FileTools, disabled));
        if (git is not null)
        {
            // The git tools (2026-09-20): right after the file tools, the sandbox's two groups together; offered while the setting GitLib tools says so.
            string gitNote = !gitEnabled ? NotOffered(GitOffSuffix) : standing;
            groups.Add(Group(ToolsText.GitTabTitle, git, gitNote, gitEnabled && toolsEnabled, SettingsField.GitLibTools, disabled));   // "Git", the tab's word ("Git (native)" 2026-09-21 to 2026-09-29)
        }

        if (images is { Count: > 0 })
        {
            // The picture tools (2026-10-10, the user's ask: view_image, image_info and image_edit off the Files group): offered while Image tools is on; none without codecs.
            // The render tools (2026-11-16, #9) are in the group too, the turn's list leaving them out while no browser is found; their rows stay,
            // dim, with the reason (2026-11-17, the admin-themes-render review's #84: the execute_code shape).
            string imagesNote = !imagesEnabled ? NotOffered(ImagesOffSuffix) : standing;
            var renderNotes = imagesEnabled && !drawable && images.Any(t => t is RenderTool)
                ? images.OfType<RenderTool>().ToDictionary(t => t.Name, _ => NotOffered(NoBrowserSuffix), StringComparer.Ordinal)
                : null;
            groups.Add(Group(ToolsText.ImageMenuTitle, images, imagesNote, imagesEnabled && toolsEnabled, SettingsField.ImageTools, disabled, renderNotes));
        }

        if (video is { Count: > 0 })
        {
            // The video file tools (2026-11-12, the video-files plan): right after the picture tools, the Files tab's order; offered while Video tools is on.
            // Null for the bots (BotChatToolGroups) and headless: a bot reaching into the PC's files to play one is a step the user hasn't asked for.
            string videoNote = !videoEnabled ? NotOffered(VideoOffSuffix) : standing;
            groups.Add(Group(ToolsText.VideoMenuTitle, video, videoNote, videoEnabled && toolsEnabled, SettingsField.VideoTools, disabled));
        }

        if (shell is not null)
        {
            // The shell tools (2026-09-21): after the git tools; offered while the setting Shell policy is not off, which is the group's switch row.
            string shellNote = !shellEnabled ? NotOffered(ShellOffSuffix) : standing;
            // execute_code rides only with an interpreter to run (2026-09-21): the row stays, dim, with its reason — the download_file shape.
            var codeNotes = !codeAvailable && shell.Any(t => t is ExecuteCodeTool) ? new Dictionary<string, string>(StringComparer.Ordinal) { [ExecuteCodeTool.ToolName] = NotOffered(NoInterpreterSuffix) } : null;
            groups.Add(Group("Shell", shell, shellNote, shellEnabled && toolsEnabled, SettingsField.ShellCommandPolicy, disabled, codeNotes));
        }

        if (obsidian is not null)
        {
            // The vault tools (2026-09-22): after the shell tools, the last of the tools that act on the disk; offered while the setting Obsidian tools is on and a vault is set.
            string obsidianNote = !obsidianEnabled ? NotOffered(ObsidianOffSuffix) : standing;
            groups.Add(Group(ToolsText.ObsidianTabTitle, obsidian, obsidianNote, obsidianEnabled && toolsEnabled, SettingsField.ObsidianTools, disabled));
        }

        if (sql is not null)
        {
            // The SQL tools (2026-09-23): after the vault tools; offered while the setting SQL tools is on and sql.json holds a connection.
            string sqlNote = !sqlEnabled ? NotOffered(SqlOffSuffix) : standing;
            groups.Add(Group(ToolsText.SqlTabTitle, sql, sqlNote, sqlEnabled && toolsEnabled, SettingsField.SqlTools, disabled));
        }

        if (oracle is not null)
        {
            // The Oracle tools (2026-09-30): right after the SQL tools, the two database groups together; offered while the setting Oracle tools is on and oracle.json holds a connection.
            string oracleNote = !oracleEnabled ? NotOffered(OracleOffSuffix) : standing;
            groups.Add(Group(ToolsText.OracleTabTitle, oracle, oracleNote, oracleEnabled && toolsEnabled, SettingsField.OracleTools, disabled));
        }

        if (mysql is not null)
        {
            // The MySQL tools (2026-09-30): after the Oracle tools, the database groups together.
            string mysqlNote = !mysqlEnabled ? NotOffered(MySqlOffSuffix) : standing;
            groups.Add(Group(ToolsText.MySqlTabTitle, mysql, mysqlNote, mysqlEnabled && toolsEnabled, SettingsField.MySqlTools, disabled));
        }

        if (sqlite is not null)
        {
            // The SQLite tools (2026-10-04): after MySQL; offered while SQLite tools is on with a database to open.
            string sqliteNote = !sqliteEnabled ? NotOffered(SqliteOffSuffix) : standing;
            groups.Add(Group(ToolsText.SqliteTabTitle, sqlite, sqliteNote, sqliteEnabled && toolsEnabled, SettingsField.SqliteTools, disabled));
        }

        if (duckDb is not null)
        {
            // The DuckDB tools (2026-10-25): after SQLite; offered while DuckDB tools is on with a database or the sandbox's files to open.
            string duckDbNote = !duckDbEnabled ? NotOffered(DuckDbOffSuffix) : standing;
            groups.Add(Group(ToolsText.DuckDbTabTitle, duckDb, duckDbNote, duckDbEnabled && toolsEnabled, SettingsField.DuckDbTools, disabled));
        }

        if (postgres is not null)
        {
            // The PostgreSQL tools (2026-10-04): after SQLite; offered while PostgreSQL tools is on with a connection offered.
            string postgresNote = !postgresEnabled ? NotOffered(PostgresOffSuffix) : standing;
            groups.Add(Group(ToolsText.PostgresTabTitle, postgres, postgresNote, postgresEnabled && toolsEnabled, SettingsField.PostgresTools, disabled));
        }

        if (unc is not null)
        {
            // The UNC tools (2026-09-30): after the database groups; offered while the setting UNC tools is on and unc.json holds a share.
            string uncNote = !uncEnabled ? NotOffered(UncOffSuffix) : standing;
            groups.Add(Group(ToolsText.UncTabTitle, unc, uncNote, uncEnabled && toolsEnabled, SettingsField.UncTools, disabled));
        }

        if (docker is not null)
        {
            // The Docker tools (2026-10-02): after the UNC tools, the outside places together; offered while the setting Docker tools is on.
            string dockerNote = !dockerEnabled ? NotOffered(DockerOffSuffix) : standing;
            groups.Add(Group(ToolsText.DockerTabTitle, docker, dockerNote, dockerEnabled && toolsEnabled, SettingsField.DockerTools, disabled));
        }

        if (eventLog is not null)
        {
            // The event logs (2026-10-15): after the Docker tools; offered while Event log tools is on, on Windows — with nothing ticked, for .evtx files alone.
            string eventLogNote = !eventLogEnabled ? NotOffered(OperatingSystem.IsMacOS() ? MacEventLogOffSuffix : EventLogOffSuffix) : !eventLogTicked && toolsEnabled ? (OperatingSystem.IsMacOS() ? MacEventLogArchivesOnlyNote : EventLogFilesOnlyNote) : standing;
            groups.Add(Group(ToolsText.EventLogTabTitle, eventLog, eventLogNote, eventLogEnabled && toolsEnabled, SettingsField.EventLogTools, disabled));
        }

        foreach (var spec in admin ?? [])
        {
            // The admin families (2026-10-15, the admin-tools plan): network, services, tasks, the directory, after the event logs; each with its own
            // off reason and, when on, its note (no domain configured) and its tools' notes (a write not offered, no ping here).
            string note = !spec.Enabled ? NotOffered(spec.OffReason) : standing;
            groups.Add(Group(spec.Title, spec.Tools, note, spec.Enabled && toolsEnabled, spec.Switch, disabled, spec.ToolNotes is null ? null : new Dictionary<string, string>(spec.ToolNotes, StringComparer.Ordinal)));
        }

        if (comfy is not null)
        {
            // The image tools (2026-09-24): after the SQL tools; offered while ComfyUI tools is on, a URL is set and a workflow is installed.
            string comfyNote = !comfyEnabled ? NotOffered(ComfyOffSuffix) : standing;
            groups.Add(Group(ToolsText.ComfyTabTitle, comfy, comfyNote, comfyEnabled && toolsEnabled, SettingsField.ComfyTools, disabled));
        }

        if (homeAssistant is not null)
        {
            // The Home Assistant tools (2026-09-28): after the image tools; offered while Home Assistant tools is on and a URL and a token are set.
            string homeNote = !homeAssistantEnabled ? NotOffered(HomeAssistantOffSuffix) : standing;
            // ...and its tools' notes (2026-10-27): ha_camera left out where no picture can be read, the admin groups' way.
            groups.Add(Group(ToolsText.HomeAssistantGroupTitle, homeAssistant, homeNote, homeAssistantEnabled && toolsEnabled, SettingsField.HomeAssistantTools, disabled,
                homeNotes is { Count: > 0 } ? new Dictionary<string, string>(homeNotes, StringComparer.Ordinal) : null));
        }

        if (print is not null)
        {
            // The print tools (2026-09-28): after the Home Assistant tools; offered while Print tools is on.
            string printNote = !printEnabled ? NotOffered(PrintOffSuffix) : standing;
            groups.Add(Group(ToolsText.PrintTabTitle, print, printNote, printEnabled && toolsEnabled, SettingsField.PrintTools, disabled));
        }

        if (camera is not null)
        {
            // The camera (2026-10-02): after the print tools; offered while Camera tool is on, with the pane and a model that reads pictures.
            string cameraNote = !cameraEnabled ? NotOffered(CameraOffSuffix) : standing;
            groups.Add(Group(ToolsText.CameraTabTitle, camera, cameraNote, cameraEnabled && toolsEnabled, SettingsField.CameraTools, disabled));
        }

        if (screen is not null)
        {
            // The screen (2026-10-04): after the camera; offered while Screen capture tool is on, with the pane and a model that reads pictures.
            string screenNote = !screenEnabled ? NotOffered(ScreenOffSuffix) : standing;
            groups.Add(Group(ToolsText.ScreenTabTitle, screen, screenNote, screenEnabled && toolsEnabled, SettingsField.ScreenTools, disabled));
        }

        if (youTube is not null)
        {
            // YouTube (2026-10-05): after the screen; offered while YouTube tools is on, the playlist listing only with a key set (the
            // search too until 2026-12-07, when it began reading YouTube's page without one).
            string youTubeNote = !youTubeEnabled ? NotOffered(YouTubeOffSuffix) : standing;
            var youTubeNotes = !youTubeKey && youTube.Any(t => t is YouTubePlaylistTool) ? new Dictionary<string, string>(StringComparer.Ordinal) { [YouTubePlaylistTool.ToolName] = NotOffered(NoYouTubeKeySuffix) } : null;
            groups.Add(Group(ToolsText.YouTubeTabTitle, youTube, youTubeNote, youTubeEnabled && toolsEnabled, SettingsField.YouTubeTools, disabled, youTubeNotes));
        }

        if (huggingFace is not null)
        {
            // Hugging Face (2026-12-05): after YouTube; offered while Hugging Face tools is on. Every tool works without a key, so no per-tool note.
            string huggingFaceNote = !huggingFaceEnabled ? NotOffered(ToolsText.HuggingFaceOffSuffix) : standing;
            groups.Add(Group(ToolsText.HuggingFaceGroupTitle, huggingFace, huggingFaceNote, huggingFaceEnabled && toolsEnabled, SettingsField.HuggingFaceTools, disabled));
        }

        if (shopping is not null)
        {
            // The shopping list (2026-10-11): after YouTube; offered while Shopping tools is on.
            string shoppingNote = !shoppingEnabled ? NotOffered(ShoppingOffSuffix) : standing;
            groups.Add(Group(ToolsText.ShoppingMenuTitle, shopping, shoppingNote, shoppingEnabled && toolsEnabled, SettingsField.ShoppingTools, disabled));
        }

        if (monitors is { } screens)
        {
            // The monitors (2026-10-23, the monitors plan): built after the shopping list (the groups are shown A to Z, SortedGroups, so the place
            // here shows nowhere; /tools › Devices since later that day); offered while Monitor tools is on, on Windows, with a pane.
            string monitorsNote = !screens.Enabled ? NotOffered(screens.OffReason) : standing;
            groups.Add(Group(screens.Title, screens.Tools, monitorsNote, screens.Enabled && toolsEnabled, screens.Switch, disabled));
        }

        if (advisors is not null)
        {
            // The profile advisors (2026-10-10): after the YouTube tools (the Claude Code advisor tool's group stood between until it was retired the same day); listed by the callers only while an advisor is, offered while Advisors enabled is on.
            string advisorsNote = !advisorsEnabled ? NotOffered(AdvisorsOffSuffix) : standing;
            groups.Add(Group(ToolsText.AdvisorsGroupTitle, advisors, advisorsNote, advisorsEnabled && toolsEnabled, SettingsField.Advisors, disabled));
        }

        if (web is not null)
        {
            // download_file rides only with the file tools (2026-09-18): a whole web list under File tools off notes it (the /tools list; /usage passes the list already cut).
            var notes = !filesEnabled && web.Any(t => t is DownloadFileTool) ? new Dictionary<string, string>(StringComparer.Ordinal) { [DownloadFileTool.ToolName] = NotOffered(FilesOffSuffix) } : null;
            // The browser_ tools ride only while the window can be driven (2026-12-13, the user's question): a whole web list notes each with
            // the first reason (browserNote, null while offered), so the Offered tab stops drawing them bright; their own switch still shows.
            if (browserNote is not null && web.Any(t => t is BrowserTool))
            {
                notes ??= new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var tool in web.OfType<BrowserTool>())
                {
                    notes[tool.Name] = NotOffered(browserNote);
                }
            }

            groups.Add(Group("Web", web, webNote, webEnabled && toolsEnabled, SettingsField.WebTools, disabled, notes));
        }

        // Memory mode read-only (2026-10-04): save_memory stays in the group, noted as not offered, the reason the mode.
        var memoryNotes = memoryEnabled && !memorySave && memory.Any(t => t is SaveMemoryTool) ? new Dictionary<string, string>(StringComparer.Ordinal) { [SaveMemoryTool.ToolName] = NotOffered(MemoryReadOnlySuffix) } : null;
        groups.Add(Group("Memory", memory, memoryNote, memoryEnabled && toolsEnabled, SettingsField.MemoryMode, disabled, memoryNotes));
        if (skills is not null)
        {
            // The skill tools (2026-09-16): after the memory tool, offered while the setting Agent skills says so; load_skill only with a skill to load.
            string skillsNote = !skillsEnabled ? NotOffered(SkillsOffSuffix) : standing;
            var notes = !skillInstalled && skills.Any(t => t is LoadSkillTool) ? new Dictionary<string, string>(StringComparer.Ordinal) { [LoadSkillTool.ToolName] = NotOffered(NoSkillSuffix) } : null;
            // skill_editor switched off names its row (2026-11-30, the Skills menu on Core); a private chat's withholding still says so after (Withheld).
            if (disabled?.Contains(SkillEditorTool.ToolName) == true && skills.Any(t => t.Name == SkillEditorTool.ToolName))
            {
                (notes ??= new Dictionary<string, string>(StringComparer.Ordinal))[SkillEditorTool.ToolName] = NotOffered(SkillEditorOffSuffix);
            }

            groups.Add(Group("Skills", skills, skillsNote, skillsEnabled && toolsEnabled, SettingsField.AgentSkills, disabled, notes));
        }

        if (commands is not null)
        {
            // command_editor (2026-12-13, the user's idea): a group of its own, Commands, offered while the tools are and a pane can ask; it doesn't
            // need Agent skills. Switched off (Command editor, a ToolsDisabled row as Skill editor) it names its row.
            string commandsNote = !paneOn ? NotOffered(NoPaneSuffix) : standing;
            var notes = disabled?.Contains(CommandEditorTool.ToolName) == true && commands.Any(t => t.Name == CommandEditorTool.ToolName)
                ? new Dictionary<string, string>(StringComparer.Ordinal) { [CommandEditorTool.ToolName] = NotOffered(CommandEditorOffSuffix) }
                : null;
            groups.Add(Group(CommandsGroup, commands, commandsNote, paneOn && toolsEnabled, SettingsField.CommandEditor, disabled, notes));
        }

        if (sessions is not null)
        {
            // The session tool (2026-09-18): after the skills, offered while the setting Session tools says so.
            string sessionsNote = !sessionsEnabled ? NotOffered(SessionsOffSuffix) : standing;
            groups.Add(Group(ToolsText.SessionsMenuTitle, sessions, sessionsNote, sessionsEnabled && toolsEnabled, SettingsField.SessionTool, disabled));
        }

        if (mcp is not null)
        {
            // The MCP servers (2026-09-20): one group per connected server, after the sessions and before the questions, offered while the setting MCP servers says so; a row switched off names /mcp.
            string mcpNote = !mcpEnabled ? NotOffered(McpOffSuffix) : standing;
            foreach (var server in mcp)
            {
                groups.Add(Group(McpGroupPrefix + server.Name, server.Tools, mcpNote, mcpEnabled && toolsEnabled, SettingsField.McpServers, disabled, disabledSuffix: McpDisabledSuffix));
            }

            // mcp_read (2026-11-21, feature idea #33): a group of its own after the servers', while a connected server declares resources.
            if (mcpResources is { Count: > 0 })
            {
                groups.Add(Group(McpResourcesGroup, mcpResources, mcpNote, mcpEnabled && toolsEnabled, SettingsField.McpServers, disabled, disabledSuffix: McpDisabledSuffix));
            }
        }

        if (questions is not null)
        {
            // The question tool (2026-09-15): last, offered while the setting Ask user and the bottom pane say so.
            groups.Add(Group("Questions", questions, questionsNote, askEnabled && paneOn && toolsEnabled, SettingsField.AskUser, disabled));
        }

        return SortedGroups(withheld is { Count: > 0 } ? groups.Select(g => Withheld(g, withheld)) : groups);
    }

    /// <summary>
    /// A private conversation's withheld tools noted as such (2026-11-26, the review's #48/#49): <see cref="PrivateText.ToolsNote"/>, never "switched
    /// off in /tools" or the memory switch's reason, since the user's own list and setting are untouched.
    /// </summary>
    private static ToolGroup Withheld(ToolGroup group, IReadOnlySet<string> withheld)
    {
        if (!group.Tools.Any(t => withheld.Contains(t.Name)))
        {
            return group;
        }

        var notes = new Dictionary<string, string>(group.ToolNotes, StringComparer.Ordinal);
        foreach (var tool in group.Tools.Where(t => withheld.Contains(t.Name)))
        {
            notes[tool.Name] = PrivateText.WithheldNote(tool.Name);
        }

        return group with { ToolNotes = notes };
    }

    /// <summary>
    /// The groups in alphabetical order by their bare label (2026-10-04, the user's ask; the order the turn offers them until then), any case;
    /// the sort is stable, so several MCP servers keep their own order on a tie. One source for <c>/tools</c>' Offered tab, <c>/usage</c>' Tools
    /// tab, the <c>$</c> completion and the Botchat limited tools checklist. What a turn sends is built elsewhere and keeps its own order.
    /// </summary>
    public static IReadOnlyList<ToolGroup> SortedGroups(IEnumerable<ToolGroup> groups) =>
        groups.OrderBy(g => g.Label, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>One group: the disabled tools noted (<paramref name="notes"/> first — a tool dropped for another reason keeps that reason), the name counting what the /tools list left.</summary>
    private static ToolGroup Group(string name, IReadOnlyList<AIFunction> tools, string note, bool offered, SettingsField? @switch, IReadOnlySet<string>? disabled, Dictionary<string, string>? notes = null, string disabledSuffix = DisabledSuffix)
    {
        if (disabled is { Count: > 0 })
        {
            foreach (var tool in tools)
            {
                if (disabled.Contains(tool.Name) && (notes is null || !notes.ContainsKey(tool.Name)))
                {
                    (notes ??= new Dictionary<string, string>(StringComparer.Ordinal))[tool.Name] = NotOffered(disabledSuffix);
                }
            }
        }

        // The name counts the /tools list alone: a tool dropped for another reason (download_file, load_skill) keeps its group's plain count, as /usage has always shown it.
        int left = disabled is null ? tools.Count : tools.Count(t => !disabled.Contains(t.Name));
        return new ToolGroup(GroupName(name, left, tools.Count), note, tools, offered)
        {
            Count = GroupCount(left, tools.Count),
            ToolNotes = notes ?? new Dictionary<string, string>(0, StringComparer.Ordinal),
            Switch = @switch,
            Label = name,
        };
    }

    /// <summary>
    /// The groups cut to what the next turn sends, for <c>/usage</c>' Tools tab (2026-09-26, the user's call): a
    /// group not offered goes, header and all; in an offered one, a tool with a note (switched off on <c>/tools</c>,
    /// <c>load_skill</c> with no skill …) goes; a group left with no tool
    /// goes too. The names recount what is left — <c>Files (13)</c>, never <c>13 of 14</c> — since the tab now
    /// names only what is sent. <c>/tools</c>' Offered tab keeps the whole list: it is where a tool is switched back on.
    /// </summary>
    public static IReadOnlyList<ToolGroup> OfferedOnly(IReadOnlyList<ToolGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var kept = new List<ToolGroup>(groups.Count);
        foreach (var group in groups)
        {
            if (!group.Offered)
            {
                continue;
            }

            var tools = group.Tools.Where(t => group.Offers(t.Name)).ToList();
            if (tools.Count > 0)
            {
                kept.Add(new ToolGroup(GroupName(group.Label, tools.Count, tools.Count), "", tools, true) { Switch = group.Switch, Label = group.Label, Count = GroupCount(tools.Count, tools.Count) });
            }
        }

        return kept;
    }

    /// <summary>The Tools tab's one line when the next turn offers no tool at all (2026-09-26): every group cut by <see cref="OfferedOnly"/>. Pinned.</summary>
    public const string NoToolsOffered = "No tools offered";

    /// <summary>The empty tab's line: <see cref="NoToolsOffered"/>, with the reason while <c>Model › Offer tools</c> is off. Pinned.</summary>
    public static string NoToolsLine(bool toolsEnabled) => toolsEnabled ? NoToolsOffered : $"{NoToolsOffered} ({ToolsOffSuffix})";

    /// <summary>The group's name and count: <c>Files (14)</c> with every tool offered, <c>Files (12 of 14)</c> with some switched off by name (2026-09-19). Pinned.</summary>
    public static string GroupName(string name, int offered, int total) => $"{name} ({GroupCount(offered, total)})";

    /// <summary>The count alone: <c>14</c> with every tool offered, <c>12 of 14</c> with some switched off by name — <see cref="GroupName"/>'s brackets and the heading rule's tail (2026-10-03). Pinned.</summary>
    public static string GroupCount(int offered, int total) =>
        offered == total
            ? total.ToString(CultureInfo.InvariantCulture)
            : $"{offered.ToString(CultureInfo.InvariantCulture)} of {total.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A group's note while it is not offered: <c>not offered: memory is off</c>. Pinned.</summary>
    public static string NotOffered(string why) => $"not offered: {why}";

    /// <summary>
    /// The Tools tab: per group a heading rule (<see cref="SectionRule"/>, 2026-10-03, the user's call: the bare
    /// violet name looked poor) — its label in the section style whether the group is offered or not (a heading never
    /// dims, later on 2026-09-20, the user's call; the /tools rule), its count and its note (if any) dim — then its tools
    /// as name and description, <see cref="BodyIndent"/> cells in under the rule, all dim when the group is not offered; a
    /// one-space row parts the groups. A grid per group, every one's name column as wide as the longest tool name of them
    /// all, so the description column sits at the same place under every heading (a grid per group sized to its own
    /// longest name made the descriptions jump between groups, 2026-09-16; one grid for every group until 2026-10-03,
    /// its name column widened by the longest heading).
    /// </summary>
    public static IRenderable ToolsTab(IReadOnlyList<ToolGroup> groups, bool toolsEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(groups);
        if (groups.Count == 0)
        {
            // Nothing offered (2026-09-26): an empty grid renders no line at all, so the tab says so.
            return new Text(NoToolsLine(toolsEnabled), Theme.DimText);
        }

        int names = groups.SelectMany(g => g.Tools).Select(t => TextCells.Width(t.Name)).DefaultIfEmpty(0).Max();
        var rows = new List<IRenderable>(groups.Count * 3);
        for (int i = 0; i < groups.Count; i++)
        {
            if (i > 0)
            {
                // A one-space line, as the Commands tab: an empty Text renders no line and would collapse.
                rows.Add(new Text(" "));
            }

            var group = groups[i];
            rows.Add(new SectionRule(SectionRule.Markup(group.Label, group.Count, group.Note)));
            if (group.Tools.Count == 0)
            {
                continue;
            }

            var grid = new Grid()
                .AddColumn(new GridColumn().NoWrap().Width(names).PadRight(SlashCommands.HelpColumnGap))
                .AddColumn(new GridColumn().PadRight(0));
            foreach (var tool in group.Tools)
            {
                // A tool the group offers but the turn does not (2026-09-19): dim like an unoffered group, its reason after the description.
                bool offered = group.Offers(tool.Name);
                grid.AddRow(
                    new Text(tool.Name, offered ? Theme.AccentSecondary : Theme.DimText),
                    group.ToolNotes.TryGetValue(tool.Name, out var toolNote)
                        ? new Text(tool.Description + "  " + toolNote, Theme.DimText)
                        : new Text(tool.Description, offered ? Theme.Body : Theme.DimText));
            }

            rows.Add(new Indented(grid, BodyIndent));
        }

        return new Rows(rows);
    }

    /// <summary>The cells a section's lines sit in under its heading rule on the Prompt and Tools tabs (2026-10-03): the menu's pointer gutter, so the tabs line up with <c>/tools</c>' rows.</summary>
    public const int BodyIndent = 2;

    /// <summary>The name column of the plain tool lines (and of the <c>/tools</c> list).</summary>
    public const int ToolNameWidth = 22;

    /// <summary>The Tools tab as plain lines, for a console without the pane.</summary>
    public static IEnumerable<string> ToolLines(IReadOnlyList<ToolGroup> groups, bool toolsEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(groups);
        if (groups.Count == 0)
        {
            yield return NoToolsLine(toolsEnabled);
            yield break;
        }

        foreach (var group in groups)
        {
            yield return group.Title;
            foreach (var tool in group.Tools)
            {
                yield return "  " + tool.Name.PadRight(ToolNameWidth) + tool.Description + (group.ToolNotes.TryGetValue(tool.Name, out var toolNote) ? " — " + toolNote : "");
            }
        }
    }
}
