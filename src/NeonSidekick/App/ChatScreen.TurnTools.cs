using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;

namespace NeonSidekick.App;

/// <summary>
/// What a turn's tool list is made from (2026-10-04, the <c>/botchat</c> bots' tools): every group <c>ChatScreen.PrepareTurn</c> takes, with its switch, so the main chat's turn and a bot's are put together by one composition
/// (<see cref="ChatScreen.ComposeTurnTools"/>). A null group is not offered. <see cref="Skills"/> is the turn's skill tools after the
/// catalog's scan (<c>PrepareTurn</c> sets it). <see cref="PlanReadOnly"/> narrows to plan mode's read-only tools without
/// <c>present_plan</c> (a bot's turn while the main chat plans); <see cref="OnlyTools"/> keeps those names alone
/// (<c>Botchat limited tools</c>), each still offered only as the main chat would offer it.
/// </summary>
internal sealed record TurnToolInputs
{
    public required IReadOnlyList<AIFunction> Standing { get; init; }
    public bool ToolsEnabled { get; init; } = true;
    public IReadOnlyList<AIFunction> Memory { get; init; } = [];
    public bool MemoryEnabled { get; init; }

    /// <summary><c>Memory mode</c> read-write (2026-10-04): false (read-only) leaves <c>save_memory</c> out of the memory group.</summary>
    public bool MemorySave { get; init; } = true;
    public IReadOnlyList<AIFunction> Skills { get; init; } = [];

    /// <summary>The mention signs whose <c>Mentions</c> switch is on (2026-12-29); <see cref="ChatScreen.ComposeTurnTools"/> keeps those whose tools the turn offers. None for headless, a bot and an advisor.</summary>
    public MentionSigns Mentions { get; init; }

    /// <summary>
    /// <c>command_editor</c> (2026-12-13, the user's idea): after the skills, under the turn's switched-off and withheld tools as every group (Command
    /// editor off, a private conversation, plan mode); null where it is never built (headless, a bot: it needs a pane to ask on).
    /// </summary>
    public IReadOnlyList<AIFunction>? Commands { get; init; }
    public IReadOnlyList<AIFunction>? Web { get; init; }
    public bool WebEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Files { get; init; }
    public bool FilesEnabled { get; init; }

    /// <summary>The picture tools (2026-10-10, their own group): offered while <see cref="ImagesEnabled"/> (<c>Image tools</c>), whatever <see cref="FilesEnabled"/> says.</summary>
    public IReadOnlyList<AIFunction>? Images { get; init; }
    public bool ImagesEnabled { get; init; }

    /// <summary>
    /// Whether a browser is found to draw with (2026-11-17, the admin-themes-render review's #10, #132): asked once per turn, and only with
    /// <see cref="ImagesEnabled"/> (<see cref="ChatScreen.Drawable"/>); false leaves the render tools out. True by default, so inputs built
    /// by hand keep them.
    /// </summary>
    public bool Drawable { get; init; } = true;

    /// <summary>The video file tools (2026-11-12, their own group): offered while <see cref="VideoEnabled"/> (<c>Video tools</c>), whatever <see cref="FilesEnabled"/> says.</summary>
    public IReadOnlyList<AIFunction>? Video { get; init; }
    public bool VideoEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Ask { get; init; }
    public IReadOnlyList<AIFunction>? Sessions { get; init; }
    public bool SessionsEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Mcp { get; init; }
    public bool McpEnabled { get; init; }

    /// <summary>Every connected server's notes (2026-11-19, feature idea #59, <see cref="McpSession.ServerInstructions"/>); the set keeps those of the servers it offers a tool of.</summary>
    public IReadOnlyList<Mcp.McpServerNote>? McpNotes { get; init; }
    public IReadOnlyList<AIFunction>? Git { get; init; }
    public bool GitEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Shell { get; init; }
    public bool ShellEnabled { get; init; }
    public bool ShellPolice { get; init; } = true;

    /// <summary>Whether the police's Databases check is switched on (2026-12-04): with <see cref="ShellPolice"/>, the database rules keep their shell clause.</summary>
    public bool ShellPoliceDatabases { get; init; } = true;
    public bool ShellNative { get; init; }
    public IReadOnlyList<AIFunction>? Obsidian { get; init; }
    public bool ObsidianEnabled { get; init; }

    /// <summary>Whether the vault's root holds a README.md (2026-12-18): with <c>vault_read</c> offered, the rules send the model to it first.</summary>
    public bool ObsidianReadme { get; init; }
    public IReadOnlyList<AIFunction>? Sql { get; init; }
    public bool SqlEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Comfy { get; init; }
    public bool ComfyEnabled { get; init; }
    /// <summary>The profile advisors' tool (2026-10-10, <c>neon_advisor</c>): offered while <see cref="NeonAdvisorEnabled"/> (<c>Advisors enabled</c> and an advisor listed).</summary>
    public IReadOnlyList<AIFunction>? NeonAdvisor { get; init; }
    public bool NeonAdvisorEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Home { get; init; }
    public bool HomeEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Print { get; init; }
    public bool PrintEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Oracle { get; init; }
    public bool OracleEnabled { get; init; }
    public IReadOnlyList<AIFunction>? MySql { get; init; }
    public bool MySqlEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Sqlite { get; init; }
    public bool SqliteEnabled { get; init; }

    /// <summary>The DuckDB tools as <c>DuckDbToolsFor</c> cut them, and whether the group is offered (2026-10-25, SQLite's twin).</summary>
    public IReadOnlyList<AIFunction>? DuckDb { get; init; }
    public bool DuckDbEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Postgres { get; init; }
    public bool PostgresEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Unc { get; init; }
    public bool UncEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Docker { get; init; }
    public bool DockerEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Camera { get; init; }
    public bool CameraEnabled { get; init; }
    public IReadOnlyList<AIFunction>? Screen { get; init; }
    public bool ScreenEnabled { get; init; }
    public IReadOnlyList<AIFunction>? YouTube { get; init; }
    public bool YouTubeEnabled { get; init; }

    /// <summary>The Hugging Face tools (2026-12-05): offered while <see cref="HuggingFaceEnabled"/> (<c>Hugging Face tools</c>, off by default).</summary>
    public IReadOnlyList<AIFunction>? HuggingFace { get; init; }
    public bool HuggingFaceEnabled { get; init; }

    /// <summary>The shopping list's tools (2026-10-11): offered while <see cref="ShoppingEnabled"/> (<c>Shopping tools</c>).</summary>
    public IReadOnlyList<AIFunction>? Shopping { get; init; }
    public bool ShoppingEnabled { get; init; }

    /// <summary>The event-log tools (2026-10-15): offered while <see cref="EventLogEnabled"/> (<c>Event log tools</c>, Windows).</summary>
    public IReadOnlyList<AIFunction>? EventLog { get; init; }
    public bool EventLogEnabled { get; init; }

    /// <summary>Whether a ticked event-log computer lies beyond this one, on Windows (2026-10-23, N3: the 4740 pointer's gate).</summary>
    public bool EventLogRemote { get; init; }

    /// <summary>The network tools (2026-10-15, the admin-tools plan): offered while <see cref="NetworkEnabled"/> (<c>Network tools</c>); ping and trace cut by the caller where no pinger is.</summary>
    public IReadOnlyList<AIFunction>? Network { get; init; }
    public bool NetworkEnabled { get; init; }

    /// <summary>The services tools (2026-10-15): offered while <see cref="ServicesEnabled"/> (<c>Service tools</c>, Windows); the changes cut by the caller (<c>ChatScreen.ServiceToolsFor</c>).</summary>
    public IReadOnlyList<AIFunction>? Services { get; init; }
    public bool ServicesEnabled { get; init; }

    /// <summary>The task tools (2026-10-15): offered while <see cref="TasksEnabled"/> (<c>Task tools</c>, Windows); <c>task_control</c> cut by the caller.</summary>
    public IReadOnlyList<AIFunction>? Tasks { get; init; }
    public bool TasksEnabled { get; init; }

    /// <summary>The directory tools (2026-10-15): offered while <see cref="DirectoryEnabled"/> (<c>Directory tools</c>, Windows, a domain ticked).</summary>
    public IReadOnlyList<AIFunction>? Directory { get; init; }
    public bool DirectoryEnabled { get; init; }

    /// <summary>The monitor tools (2026-10-23, the monitors plan): offered while <see cref="MonitorsEnabled"/> (<c>Monitor tools</c>, Windows, a pane).</summary>
    public IReadOnlyList<AIFunction>? Monitors { get; init; }
    public bool MonitorsEnabled { get; init; }
    public IReadOnlySet<string>? Disabled { get; init; }
    public PlanTurn? Plan { get; init; }

    /// <summary>
    /// A Ralph loop pass under way (2026-10-18): its directive (the system prompt's, in plan mode's place: <c>Plan ?? Pass</c>) and <c>finish_step</c>,
    /// appended to the turn's tools. Unlike <see cref="Plan"/> it narrows nothing: a pass carries out its step with every tool.
    /// </summary>
    public PlanTurn? Pass { get; init; }
    public bool PlanReadOnly { get; init; }
    public IReadOnlySet<string>? OnlyTools { get; init; }

    /// <summary>
    /// A <c>/code init</c> pass (2026-11-23): the prompt goes without the project notes (the survey carries them, so a 16k file isn't sent twice)
    /// and without the skills section (<c>load_skill</c> isn't offered); the memories go through <see cref="MemoryEnabled"/>.
    /// </summary>
    public bool ProjectNotesPass { get; init; }
}

/// <summary>
/// A turn's tools as <see cref="ChatScreen.ComposeTurnTools"/> put them together (2026-10-04): the list in its order, the standing
/// and file tools the opening calls are found among (<see cref="Offered"/>), the rules they call for, and the three tools whose
/// per-turn state the caller starts over or seeds (<see cref="Recall"/> only while memory is on). <see cref="Empty"/> with tools off.
/// </summary>
internal sealed record TurnToolSet(IReadOnlyList<AIFunction> Tools, IReadOnlyList<AIFunction> Offered, TurnRules Rules, RecallMemoryTool? Recall, RunCommandTool? Shell, NeonAdvisorTool? Advisors = null)
{
    /// <summary>
    /// The servers' notes this turn carries (2026-11-19, feature idea #59): <see cref="Mcp.McpNotes.For"/> over the turn's final MCP list (after
    /// plan mode, botchat's limit and <c>/mcp</c> › Tools), so a server with no tool in the turn has none. Empty without MCP.
    /// </summary>
    public IReadOnlyList<Mcp.McpServerNote> McpNotes { get; init; } = [];

    public static readonly TurnToolSet Empty = new([], [], new TurnRules(), null, null);

    /// <summary>The names of the set's tools whose <c>path</c> is the working folder's (<see cref="WorkingFolderNamesOf"/>).</summary>
    public IReadOnlySet<string> WorkingFolderNames => WorkingFolderNamesOf(Tools);

    /// <summary>
    /// The names of <paramref name="tools"/>' file and git tools, the ones whose <c>path</c> argument names a file in the working folder
    /// (2026-11-02, review P2-6): a tool line links a path only for them, never for a UNC share's, an Obsidian vault's, a task's or a
    /// skill's path that happens to match a local file's name.
    /// </summary>
    public static IReadOnlySet<string> WorkingFolderNamesOf(IEnumerable<AIFunction> tools) =>
        tools.Where(t => t is FileTool or GitTool).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
}

internal sealed partial class ChatScreen
{
    /// <summary>
    /// Whether <c>mcp_read</c> is offered under <paramref name="effective"/> (2026-11-21, feature idea #33): tools on, <c>MCP servers enabled</c>
    /// on and the tool not switched off in <c>/mcp</c> › Tools. A server's resources decide the rest (<c>McpSession.TurnTools</c>).
    /// </summary>
    public static bool McpReadOffered(Settings.AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.LlmOfferTools && effective.McpServers && !ToolsText.DisabledSet(effective.ToolsDisabled).Contains(Mcp.McpReadTool.ToolName);
    }

    /// <summary>
    /// The turn's tools whose pictures the model is not shown (2026-11-21, feature idea #31): with a model that can't see pictures
    /// (<c>LlmSession.SeesPictures</c> false), every MCP tool and <c>mcp_read</c>, so their pictures still go to the user and the model is
    /// told it can't see them (<see cref="Assistant.PicturesUnseenNote"/>). Empty for a model that sees.
    /// </summary>
    public static IReadOnlySet<string> UnseenMcpPictures(bool sees, IEnumerable<AIFunction> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return sees
            ? new HashSet<string>(StringComparer.Ordinal)
            : tools.Where(t => t is Mcp.McpTool or Mcp.McpReadTool).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The tool list for a turn and the rules it calls for (2026-10-04, out of <c>PrepareTurn</c> so a <c>/botchat</c> bot's turn is
    /// put together the same way): plan mode's narrowing, then <see cref="TurnToolInputs.OnlyTools"/> (every other name joins the
    /// disabled set, so an emptied group drops its rule as <c>/tools</c> does), then <see cref="Without"/> on every group, then the
    /// per-group decisions and the concatenation, unchanged — see <c>PrepareTurn</c>'s comment for each. Pure: no
    /// <c>BeginTurn</c>, no opening call; the caller does those. <see cref="TurnToolSet.Empty"/> with tools off.
    /// </summary>
    public static TurnToolSet ComposeTurnTools(TurnToolInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!inputs.ToolsEnabled)
        {
            return TurnToolSet.Empty;
        }

        var standingTools = inputs.Standing;
        var fileTools = inputs.Files;
        var imageTools = inputs.Images;
        var videoTools = inputs.Video;
        var webTools = inputs.Web;
        var gitTools = inputs.Git;
        var shellTools = inputs.Shell;
        var obsidianTools = inputs.Obsidian;
        var sqlTools = inputs.Sql;
        var oracleTools = inputs.Oracle;
        var mysqlTools = inputs.MySql;
        var sqliteTools = inputs.Sqlite;
        var duckDbTools = inputs.DuckDb;
        var postgresTools = inputs.Postgres;
        var uncTools = inputs.Unc;
        var dockerTools = inputs.Docker;
        var eventLogTools = inputs.EventLog;
        var networkTools = inputs.Network;
        var serviceTools = inputs.Services;
        var taskTools = inputs.Tasks;
        var directoryTools = inputs.Directory;
        var monitorTools = inputs.Monitors;
        var comfyTools = inputs.Comfy;
        var homeTools = inputs.Home;
        var printTools = inputs.Print;
        // Memory mode read-only (2026-10-04, the user's ask): save_memory is never offered, whatever /tools says.
        var memoryTools = inputs.MemorySave ? inputs.Memory : inputs.Memory.Where(t => t is not SaveMemoryTool).ToList();
        var skillTools = inputs.Skills;
        var commandTools = inputs.Commands;
        var sessionTools = inputs.Sessions;
        var askTools = inputs.Ask;
        var cameraTools = inputs.Camera;
        var screenTools = inputs.Screen;
        var youTubeTools = inputs.YouTube;
        var huggingFaceTools = inputs.HuggingFace;
        var shoppingTools = inputs.Shopping;
        var mcpTools = inputs.Mcp;
        var neonAdvisorTools = inputs.NeonAdvisor;
        var plan = inputs.Plan;
        var disabledTools = inputs.Disabled;

        if (plan is not null || inputs.PlanReadOnly)
        {
            // Plan mode (2026-09-26): every tool it does not allow joins the /tools list for this turn, so a group
            // loses them as it loses a tool switched off, and a group left empty takes its rule with it. The git tools that list as well as
            // change stay as their list-only twins (2026-11-15, the tool-arguments review's #7, #106), and so does monitor_setup (2026-11-30).
            gitTools = ListOnlyTwins.Of(gitTools);
            monitorTools = ListOnlyTwins.Of(monitorTools);
            disabledTools = PlanTools.Widen(disabledTools, standingTools, fileTools, imageTools, videoTools, webTools, gitTools, shellTools, obsidianTools, sqlTools, oracleTools, mysqlTools, sqliteTools, duckDbTools, postgresTools, uncTools, dockerTools, eventLogTools, networkTools, serviceTools, taskTools, directoryTools, monitorTools, comfyTools, memoryTools, skillTools, commandTools, sessionTools, askTools, mcpTools, homeTools, printTools, youTubeTools, shoppingTools, neonAdvisorTools);
        }

        if (inputs.OnlyTools is { } only)
        {
            // Botchat limited tools (2026-10-04): every name not on the list joins the disabled set, the same way.
            disabledTools = DisableAllBut(disabledTools, only.Contains, standingTools, fileTools, imageTools, videoTools, webTools, gitTools, shellTools, obsidianTools, sqlTools, oracleTools, mysqlTools, sqliteTools, duckDbTools, postgresTools, uncTools, dockerTools, eventLogTools, networkTools, serviceTools, taskTools, directoryTools, monitorTools, comfyTools, memoryTools, skillTools, commandTools, sessionTools, askTools, cameraTools, screenTools, mcpTools, homeTools, printTools, youTubeTools, shoppingTools, neonAdvisorTools);
        }

        if (disabledTools is { Count: > 0 })
        {
            // The /tools list (2026-09-19): every group loses its switched-off names first, so what follows reads an emptied group as its switch off.
            standingTools = Without(standingTools, disabledTools);
            fileTools = fileTools is null ? null : Without(fileTools, disabledTools);
            imageTools = imageTools is null ? null : Without(imageTools, disabledTools);
            videoTools = videoTools is null ? null : Without(videoTools, disabledTools);
            webTools = webTools is null ? null : Without(webTools, disabledTools);
            gitTools = gitTools is null ? null : Without(gitTools, disabledTools);
            shellTools = shellTools is null ? null : Without(shellTools, disabledTools);
            obsidianTools = obsidianTools is null ? null : Without(obsidianTools, disabledTools);
            sqlTools = sqlTools is null ? null : Without(sqlTools, disabledTools);
            oracleTools = oracleTools is null ? null : Without(oracleTools, disabledTools);
            mysqlTools = mysqlTools is null ? null : Without(mysqlTools, disabledTools);
            sqliteTools = sqliteTools is null ? null : Without(sqliteTools, disabledTools);
            duckDbTools = duckDbTools is null ? null : Without(duckDbTools, disabledTools);
            postgresTools = postgresTools is null ? null : Without(postgresTools, disabledTools);
            uncTools = uncTools is null ? null : Without(uncTools, disabledTools);
            dockerTools = dockerTools is null ? null : Without(dockerTools, disabledTools);
            eventLogTools = eventLogTools is null ? null : Without(eventLogTools, disabledTools);
            networkTools = networkTools is null ? null : Without(networkTools, disabledTools);
            serviceTools = serviceTools is null ? null : Without(serviceTools, disabledTools);
            taskTools = taskTools is null ? null : Without(taskTools, disabledTools);
            directoryTools = directoryTools is null ? null : Without(directoryTools, disabledTools);
            monitorTools = monitorTools is null ? null : Without(monitorTools, disabledTools);
            comfyTools = comfyTools is null ? null : Without(comfyTools, disabledTools);
            homeTools = homeTools is null ? null : Without(homeTools, disabledTools);
            printTools = printTools is null ? null : Without(printTools, disabledTools);
            memoryTools = Without(memoryTools, disabledTools);
            skillTools = Without(skillTools, disabledTools);
            commandTools = commandTools is null ? null : Without(commandTools, disabledTools);
            sessionTools = sessionTools is null ? null : Without(sessionTools, disabledTools);
            askTools = askTools is null ? null : Without(askTools, disabledTools);
            cameraTools = cameraTools is null ? null : Without(cameraTools, disabledTools);
            screenTools = screenTools is null ? null : Without(screenTools, disabledTools);
            youTubeTools = youTubeTools is null ? null : Without(youTubeTools, disabledTools);
            shoppingTools = shoppingTools is null ? null : Without(shoppingTools, disabledTools);
            mcpTools = mcpTools is null ? null : Without(mcpTools, disabledTools);
            neonAdvisorTools = neonAdvisorTools is null ? null : Without(neonAdvisorTools, disabledTools);
        }

        bool memoryEnabled = inputs.MemoryEnabled;
        bool files = inputs.FilesEnabled && fileTools is { Count: > 0 };
        // The timer sentence rides only with a timer tool (2026-09-20): headless has none, the pane loses all three on /tools.
        bool timers = standingTools.Any(t => t is StartTimerTool or StopTimerTool or ListTimersTool);
        // The clock sentence rides only with a clock tool (2026-10-18, the timers' rule): Clock tools off, or all three switched off on /tools.
        bool clock = standingTools.Any(t => t is GetCurrentTimeTool or ShiftDateTool or DateDifferenceTool);
        // The manual's sentence rides with neon_help (2026-10-02): a standing tool, gone with it when /tools switches it off.
        bool help = standingTools.Any(t => t is NeonHelpTool);
        // The download tool rides the web list only while the file tools are offered (2026-09-18).
        webTools = webTools is null ? null : WebToolsFor(webTools, files);
        bool web = inputs.WebEnabled && webTools is { Count: > 0 };
        bool download = web && webTools!.Any(t => t is DownloadFileTool);
        // The delete clause of the file rule rides only while delete is offered (2026-09-20; off in a fresh profile until later on 2026-09-21).
        bool delete = files && fileTools!.Any(t => t is DeleteTool);
        // The rule quotes the caps the offered tool itself reads, so the two never disagree.
        AskLimits? ask = askTools is { Count: > 0 } ? askTools.OfType<AskUserTool>().FirstOrDefault()?.Limits ?? AskLimits.Default : null;
        IReadOnlyList<AIFunction> offered = files ? [.. standingTools, .. fileTools!] : standingTools;
        // The shopping tools right after the standing ones, ahead of the file tools (2026-10-17, the user's report: "add milk to my shopping list"
        // went to a file now and then; after YouTube's from 2026-10-11): Shopping tools on; their sentence follows the file sentence. The opening
        // calls are still found among the standing and file tools alone (offered).
        bool shopping = inputs.ShoppingEnabled && shoppingTools is { Count: > 0 };
        IReadOnlyList<AIFunction> tools = shopping ? [.. standingTools, .. shoppingTools!, .. (files ? fileTools! : [])] : offered;
        // The picture tools right after the file tools (2026-10-10, their own group): Image tools is the switch, File tools or not; the picture sentence rides with them.
        // The render tools (2026-11-16, plan sharded-hugging-puppy #9) only while a browser is found to draw with, judged each turn.
        imageTools = !inputs.Drawable && imageTools?.Any(t => t is RenderTool) == true ? [.. imageTools.Where(t => t is not RenderTool)] : imageTools;
        bool images = inputs.ImagesEnabled && imageTools is { Count: > 0 };
        tools = images ? [.. tools, .. imageTools!] : tools;
        // The video file tools right after the picture tools (2026-11-12, their own group): Video tools is the switch; no rule — the descriptions carry it, as YouTube's do.
        bool video = inputs.VideoEnabled && videoTools is { Count: > 0 };
        tools = video ? [.. tools, .. videoTools!] : tools;
        // The git tools right after the file tools (2026-09-20): the sandbox's tools together, the setting GitLib tools a per-group offer.
        bool git = inputs.GitEnabled && gitTools is { Count: > 0 };
        tools = git ? [.. tools, .. gitTools!] : tools;
        // The shell tools right after the git tools (2026-09-21): the setting Shell policy is the group's switch; execute_code rides only with an interpreter to run.
        shellTools = shellTools is null ? null : ShellToolsFor(shellTools);
        bool shell = inputs.ShellEnabled && shellTools is { Count: > 0 };
        tools = shell ? [.. tools, .. shellTools!] : tools;
        // The vault tools after the shell tools (2026-09-22): the setting Obsidian tools and a vault set are the group's switch.
        bool obsidian = inputs.ObsidianEnabled && obsidianTools is { Count: > 0 };
        tools = obsidian ? [.. tools, .. obsidianTools!] : tools;
        // The vault rule's delete sentence rides only while vault_delete is offered (later on 2026-09-22): Obsidian allow delete on, the tool not switched off.
        bool obsidianDelete = obsidian && obsidianTools!.Any(t => t is VaultDeleteTool);
        // And its README sentence (2026-12-18) only while vault_read is there to read it.
        bool obsidianReadme = obsidian && inputs.ObsidianReadme && obsidianTools!.Any(t => t is VaultReadTool);
        // The SQL tools after the vault tools (2026-09-23): the setting SQL tools and a connection in sql.json are the group's switch.
        bool sql = inputs.SqlEnabled && sqlTools is { Count: > 0 };
        tools = sql ? [.. tools, .. sqlTools!] : tools;
        // The Oracle tools right after the SQL tools (2026-09-30): the setting Oracle tools and a connection in oracle.json are the group's switch.
        bool oracle = inputs.OracleEnabled && oracleTools is { Count: > 0 };
        tools = oracle ? [.. tools, .. oracleTools!] : tools;
        // The MySQL tools after the Oracle tools (2026-09-30): the setting MySQL tools and a connection in mysql.json are the group's switch.
        bool mysql = inputs.MySqlEnabled && mysqlTools is { Count: > 0 };
        tools = mysql ? [.. tools, .. mysqlTools!] : tools;
        // The SQLite tools after the MySQL tools (2026-10-04): the setting SQLite tools and a database to open (named, or the sandbox's files) are the group's switch.
        bool sqlite = inputs.SqliteEnabled && sqliteTools is { Count: > 0 };
        tools = sqlite ? [.. tools, .. sqliteTools!] : tools;
        // The callers pass the list SqliteToolsFor cut (sqlite_execute only under read-write with a pane, 2026-10-05); the write sentence rides while it is left.
        bool sqliteWrite = sqlite && sqliteTools!.Any(t => SqliteWriteToolNames.Contains(t.Name));
        // The DuckDB tools after the SQLite tools (2026-10-25), the same switch shape; duckdb_execute's sentence rides while DuckDbToolsFor left it.
        bool duckDb = inputs.DuckDbEnabled && duckDbTools is { Count: > 0 };
        tools = duckDb ? [.. tools, .. duckDbTools!] : tools;
        bool duckDbWrite = duckDb && duckDbTools!.Any(t => DuckDbWriteToolNames.Contains(t.Name));
        // The PostgreSQL tools after the SQLite tools (2026-10-04): the setting PostgreSQL tools and a connection in postgres.json are the group's switch.
        bool postgres = inputs.PostgresEnabled && postgresTools is { Count: > 0 };
        tools = postgres ? [.. tools, .. postgresTools!] : tools;
        // The UNC tools after the MySQL tools (2026-09-30): the setting UNC tools and a share in unc.json are the group's switch;
        // unc_fetch and unc_put have the working directory at their other end, so they ride only with the file tools offered.
        uncTools = uncTools is null || files ? uncTools : uncTools.Where(t => t is not (UncFetchTool or UncPutTool)).ToList();
        bool unc = inputs.UncEnabled && uncTools is { Count: > 0 };
        tools = unc ? [.. tools, .. uncTools!] : tools;
        bool uncFetch = unc && uncTools!.Any(t => t is UncFetchTool);
        bool uncWrite = unc && uncTools!.Any(t => UncWriteToolNames.Contains(t.Name));
        // The Docker tools after the UNC tools (2026-10-02): the setting Docker tools is the group's switch; the callers pass the list
        // DockerToolsFor cut (the changes only under Docker writes), and the write sentence rides while a change is left.
        bool docker = inputs.DockerEnabled && dockerTools is { Count: > 0 };
        tools = docker ? [.. tools, .. dockerTools!] : tools;
        bool dockerWrite = docker && dockerTools!.Any(t => DockerWriteToolNames.Contains(t.Name));
        // The event-log tools after the Docker tools (2026-10-15): Event log tools on (Windows) is the group's switch; their sentence after the Docker ones.
        bool eventLog = inputs.EventLogEnabled && eventLogTools is { Count: > 0 };

        // The 4740 pointer only where it can be followed (N3): Windows' event logs, not a Mac's, with a ticked computer beyond this one.
        bool lockoutSearch = eventLog && eventLogTools!.Any(t => t is EventLogSearchTool) && inputs.EventLogRemote;
        tools = eventLog ? [.. tools, .. eventLogTools!] : tools;
        // The admin families after the event logs (2026-10-15, the admin-tools plan): network, services, tasks, the directory, each its switch;
        // their sentences ride as one AdminRules value (the write sentences while a change tool is left).
        var admin = AdminRules.None;
        if (inputs.NetworkEnabled && networkTools is { Count: > 0 })
        {
            tools = [.. tools, .. networkTools];
            admin |= AdminRules.Network
                | (networkTools.Any(t => t is NetPingTool) ? AdminRules.NetworkEcho : AdminRules.None);
        }

        if (inputs.ServicesEnabled && serviceTools is { Count: > 0 })
        {
            tools = [.. tools, .. serviceTools];
            admin |= AdminRules.Services | (serviceTools.Any(t => t is ServiceControlTool) ? AdminRules.ServiceWrites : AdminRules.None)
                | (serviceTools.Any(t => t is ServiceStartTypeTool) ? AdminRules.ServiceStartTypes : AdminRules.None);   // I4
        }

        if (inputs.TasksEnabled && taskTools is { Count: > 0 })
        {
            tools = [.. tools, .. taskTools];
            admin |= AdminRules.Tasks | (taskTools.Any(t => t is TaskControlTool) ? AdminRules.TaskWrites : AdminRules.None);
        }

        if (lockoutSearch)
        {
            admin |= AdminRules.DirectoryLockout;
        }

        if (inputs.DirectoryEnabled && directoryTools is { Count: > 0 })
        {
            tools = [.. tools, .. directoryTools];
            admin |= AdminRules.Directory;
        }

        // The monitor tools after the directory's (2026-10-23, the monitors plan): Monitor tools on (Windows, a pane); their sentence rides the admin flags.
        if (inputs.MonitorsEnabled && monitorTools is { Count: > 0 })
        {
            tools = [.. tools, .. monitorTools];
            admin |= AdminRules.Monitors;
        }

        // The image tools after the SQL tools (2026-09-24): ComfyUI tools, a URL and a workflow are the group's switch; no rule — the description carries the workflows and the prompt styles.
        bool comfy = inputs.ComfyEnabled && comfyTools is { Count: > 0 };
        tools = comfy ? [.. tools, .. comfyTools!] : tools;
        // The Home Assistant tools after the image tools (2026-09-28): Home Assistant tools, a URL and a token are the group's switch; its sentence after the SQL one.
        bool home = inputs.HomeEnabled && homeTools is { Count: > 0 };
        tools = home ? [.. tools, .. homeTools!] : tools;
        // The print tools after the Home Assistant tools (2026-09-28): Print tools is the group's switch; no rule — the descriptions say to print only when asked.
        bool print = inputs.PrintEnabled && printTools is { Count: > 0 };
        tools = print ? [.. tools, .. printTools!] : tools;
        // The profile advisors after the print tools (2026-10-10; the Claude Code advisor tool stood between until it was retired the same day): Advisors enabled with an
        // advisor listed is the group's switch; its sentence after the Docker ones.
        bool advisors = inputs.NeonAdvisorEnabled && neonAdvisorTools is { Count: > 0 };
        tools = advisors ? [.. tools, .. neonAdvisorTools!] : tools;
        // The shell rule's head says the shell stays under the working directory only while the setting Shell police is on (2026-09-22); off, it says a command starts there and no more.
        bool police = !shell || inputs.ShellPolice;
        // The database rules' shell clause only while the police's Databases check is in force (2026-12-04, the user's pick); kept with no shell.
        bool databasesPoliced = !shell || (inputs.ShellPolice && inputs.ShellPoliceDatabases);
        tools = (web, memoryEnabled) switch
        {
            (true, true) => [.. tools, .. webTools!, .. memoryTools],
            (true, false) => [.. tools, .. webTools!],
            (false, true) => [.. tools, .. memoryTools],
            _ => tools,
        };
        tools = skillTools.Count > 0 ? [.. tools, .. skillTools] : tools;
        tools = commandTools is { Count: > 0 } ? [.. tools, .. commandTools] : tools;   // command_editor after the skills (2026-12-13)
        // The session tool after the skills (2026-09-18): the setting Session tools, a per-group offer.
        bool sessions = inputs.SessionsEnabled && sessionTools is { Count: > 0 };
        tools = sessions ? [.. tools, .. sessionTools!] : tools;
        // The MCP servers' tools after the session tool (2026-09-20): the setting MCP servers, a per-group offer over what is connected.
        bool mcp = inputs.McpEnabled && mcpTools is { Count: > 0 };
        tools = mcp ? [.. tools, .. mcpTools!] : tools;
        // camera_capture (2026-10-02): Camera tool on, the pane and a model that reads pictures; ahead of present_plan and ask_user.
        bool camera = inputs.CameraEnabled && cameraTools is { Count: > 0 };
        tools = camera ? [.. tools, .. cameraTools!] : tools;
        // screen_capture and screen_list (2026-10-04): Screen capture tool on, the pane and a model that reads pictures; after the camera.
        bool screen = inputs.ScreenEnabled && screenTools is { Count: > 0 };
        tools = screen ? [.. tools, .. screenTools!] : tools;
        // The YouTube tools after the screen's (2026-10-05): YouTube tools on, the search with a key, the rest with a video window; no rule — the descriptions carry it.
        bool youTube = inputs.YouTubeEnabled && youTubeTools is { Count: > 0 };
        tools = youTube ? [.. tools, .. youTubeTools!] : tools;
        // The Hugging Face tools after YouTube's (2026-12-05): Hugging Face tools on; no rule — the group's descriptions carry it.
        bool huggingFace = inputs.HuggingFaceEnabled && huggingFaceTools is { Count: > 0 };
        tools = huggingFace ? [.. tools, .. huggingFaceTools!] : tools;
        // present_plan while planning (2026-09-26): after everything else, ahead of the question tool, which stays last.
        tools = plan is not null ? [.. tools, plan.Tool] : tools;
        // finish_step during a Ralph pass (2026-10-18), in the same place.
        tools = inputs.Pass is { } pass ? [.. tools, pass.Tool] : tools;
        tools = ask is not null ? [.. tools, .. askTools!] : tools;
        // … and the rules say so after the shell sentence, naming the groups offered.
        bool native = shell && inputs.ShellNative;
        // Last of all, what the mention signs mean (2026-12-29, the user's ask): each only with something of its kind to pass the name to.
        var mentions = inputs.Mentions
            & ~(files ? MentionSigns.None : MentionSigns.File)
            & ~(tools.Any(t => string.Equals(t.Name, LoadSkillTool.ToolName, StringComparison.Ordinal)) ? MentionSigns.None : MentionSigns.Skill)
            & ~(tools.Count > 0 ? MentionSigns.None : MentionSigns.Tool)
            & ~(sql || oracle || mysql || sqlite || duckDb || postgres ? MentionSigns.None : MentionSigns.Database)
            & ~(unc ? MentionSigns.None : MentionSigns.Share)
            & ~(comfy ? MentionSigns.None : MentionSigns.Workflow);
        var rules = new TurnRules(web, files, ask, sessions, download, delete, mcp, timers, git, shell, police, obsidian, obsidianDelete, sql, native, home, oracle, mysql, unc, uncFetch, uncWrite, docker, dockerWrite, help, sqlite, postgres, sqliteWrite, ServerWritesOf(tools), images, advisors, shopping, eventLog, admin, clock, duckDb, duckDbWrite, DatabasesPoliced: databasesPoliced, ObsidianReadme: obsidianReadme, Mentions: mentions);
        return new TurnToolSet(
            tools,
            offered,
            rules,
            memoryEnabled ? memoryTools.OfType<RecallMemoryTool>().FirstOrDefault() : null,
            shell ? shellTools!.OfType<RunCommandTool>().FirstOrDefault() : null,
            advisors ? neonAdvisorTools!.OfType<NeonAdvisorTool>().FirstOrDefault() : null)
        {
            McpNotes = mcp ? Mcp.McpNotes.For(inputs.McpNotes, mcpTools!) : [],
        };
    }

    /// <summary>
    /// <paramref name="disabled"/> widened by every tool name in <paramref name="groups"/> that <paramref name="keep"/> refuses
    /// (2026-10-04, <c>Botchat limited tools</c>; <see cref="PlanTools.Widen"/>'s shape). A new set; null groups are skipped. Pure.
    /// </summary>
    public static IReadOnlySet<string> DisableAllBut(IReadOnlySet<string>? disabled, Func<string, bool> keep, params IReadOnlyList<AIFunction>?[] groups)
    {
        ArgumentNullException.ThrowIfNull(keep);
        ArgumentNullException.ThrowIfNull(groups);
        var widened = disabled is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(disabled, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            foreach (var tool in group ?? [])
            {
                if (!keep(tool.Name))
                {
                    widened.Add(tool.Name);
                }
            }
        }

        return widened;
    }
}
