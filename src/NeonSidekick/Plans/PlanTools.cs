using Microsoft.Extensions.AI;

namespace NeonSidekick.Plans;

/// <summary>
/// What plan mode lets the model call (2026-09-26): an allow-list, not a block-list. <see cref="ReadOnly"/>
/// names every tool that only reads — the files, the repository, the web, the databases, the vault,
/// the clock, memory's recall, the skills' load, the sessions' search and the question pane; anything
/// else is dropped while planning, <see cref="Mutating"/> and whatever is not named at all — every MCP
/// tool (nothing tells a server's reads from its writes) but <c>mcp_read</c> (2026-11-21, feature idea #33: it reads a server's resources
/// and changes nothing; it still asks under a server's <c>"ask": "always"</c>), and any tool added later, until someone
/// decides it may stay. A test holds every tool the app builds to exactly one of the lists, so a
/// new tool is a decision, not an accident. Since 2026-11-15 (the tool-arguments review's #7, #106, the user's call) a third list,
/// <see cref="ReadForms"/>: tools that list as well as change, offered while planning as their list-only twins
/// (<see cref="Llm.Tools.IListOnlyTwin"/>) and classed by the call (<see cref="Allowed(FunctionCallContent)"/>). Pure.
/// </summary>
public static class PlanTools
{
    /// <summary>The tools plan mode keeps.</summary>
    public static readonly IReadOnlySet<string> ReadOnly = new HashSet<string>(StringComparer.Ordinal)
    {
        // clock and timers
        "get_current_time", "date_difference", "shift_date", "list_timers",
        // the app's own manual (2026-10-02): documentation only
        "neon_help",
        // the driven Browser window's reads (2026-12-09, the twinkling-stream plan's Item #1): the page read, pictured or scrolled, nothing changed
        "browser_read", "browser_screenshot", "browser_scroll",
        "browser_log", "browser_response",   // 2026-12-23: its errors, requests and what they got back
        // files
        "get_working_directory", "search_files", "file_info", "read_file", "view_image",
        // the picture favorites (2026-11-29, G10): list and view the user's favorites
        "favorite_pictures",
        // PDFs (2026-10-14, the PDF plan): read_pdf reads a PDF's text and draws its pages; nothing changes
        "read_pdf",
        // Office files (2026-10-28, the Office plan): read_office reads a document, a workbook or slides; nothing changes
        "read_office",
        // two versions of a document compared (2026-12-05, Item #21): compare_documents reads both; nothing changes
        "compare_documents",
        // pictures' headers (2026-10-04): image_info reads, image_edit writes a new file so it is not here
        "image_info",
        // git
        "gitlib_status", "gitlib_log", "gitlib_show", "gitlib_diff", "gitlib_blame",
        // web
        "web_search", "web_fetch",
        // an MCP server's resources (2026-11-21, feature idea #33): reads only; the advisors never get it (NeonAdvisorTool.Excluded)
        "mcp_read",
        // the saved links (later still on 2026-10-13): the list reads the profile's browser-links.json
        "web_links",
        // SQL: read-only by three layers already
        "sql_connections", "sql_tables", "sql_columns", "sql_describe", "sql_indexes", "sql_relationships", "sql_query",
        // ...and each family's explain and profile (2026-11-14): a plan, never a run; app-built aggregates in the same read-only session
        "sql_explain", "sql_profile",
        // Oracle: read-only by four layers already (2026-09-30)
        "oracle_connections", "oracle_tables", "oracle_columns", "oracle_describe", "oracle_indexes", "oracle_relationships", "oracle_query", "oracle_profile",
        // MySQL and MariaDB: read-only by the same layers (2026-09-30)
        "mysql_connections", "mysql_tables", "mysql_columns", "mysql_describe", "mysql_indexes", "mysql_relationships", "mysql_query", "mysql_explain", "mysql_profile",
        // UNC shares: the reads (2026-09-30); unc_fetch writes the working directory, so it is not here
        "unc_shares", "unc_search", "unc_info", "unc_read",
        // Docker: the reads (2026-10-02)
        "docker_containers", "docker_logs", "docker_inspect", "docker_stats", "docker_resources", "docker_compose",
        // Home Assistant: the reads (2026-09-28)
        "ha_overview", "ha_states", "ha_history",
        // ...and a camera's still (2026-10-27): Home Assistant only read, the still kept in the profile's images folder as camera_capture's is
        "ha_camera",
        // printing: the list only (2026-09-28)
        "list_printers",
        // Obsidian
        "vault_search", "vault_list", "vault_read", "vault_links",
        // memory, skills, sessions, questions
        "recall_memory", "load_skill", "session_manager", "ask_user",
        // the camera: a photo asked of the user, as a question is (2026-10-02); the shot it saves is the user's own taking
        "camera_capture",
        // the screen (2026-10-04): a look at what is on it, asked like the camera's photo; screen_list names windows, no pixels
        "screen_capture", "screen_list",
        // SQLite (2026-10-04): every call reads, on a file opened read-only
        "sqlite_databases", "sqlite_tables", "sqlite_describe", "sqlite_query", "sqlite_explain", "sqlite_profile",
        // DuckDB (2026-10-25): every call reads, on a file opened read-only (or data files in memory), rolled back
        "duckdb_databases", "duckdb_tables", "duckdb_describe", "duckdb_query", "duckdb_explain", "duckdb_profile",
        // PostgreSQL (2026-10-04): every call reads, in a read-only transaction rolled back
        "postgres_connections", "postgres_schemas", "postgres_tables", "postgres_columns", "postgres_describe",
        "postgres_relationships", "postgres_indexes", "postgres_query", "postgres_explain", "postgres_profile",
        // the profile advisors (2026-10-10): another profile reads and answers over this chat's read-only tools alone
        "neon_advisor",
        // YouTube (2026-10-05): a search and a playlist's listing (2026-10-08) read the Data API; the status reads the window's last report; the saved list (2026-10-07) reads the profile's file
        "youtube_search", "youtube_playlist", "youtube_status", "youtube_saved",
        // Hugging Face (2026-12-05): a search, a repo's files with a 64 KB header read, and a model card; nothing downloaded, nothing changed
        "hf_search", "hf_repo", "hf_card",
        // the shopping list (2026-10-11): the list, a product's place and the stores' layouts read the profile's shopping.db
        "shopping_list", "shopping_locate", "shopping_stores",
        // the stores' reference documents (2026-10-11, phase 3): read, and read again when a file changed (the index is derived, the files untouched)
        "shopping_reference",
        // what was bought before (2026-10-11): read from the profile's shopping.db
        "shopping_recent",
        // the event logs (2026-10-15): every call reads Windows' logs or an .evtx file; nothing changes
        "eventlog_logs", "eventlog_search", "eventlog_summary", "eventlog_event",
        // the admin families' reads (2026-10-15, the admin-tools plan): the network checks, services, tasks, the directory
        "net_dns", "net_ping", "net_trace", "net_port", "net_tls", "net_http",
        "service_list", "service_info", "task_list", "task_info",
        "ad_user", "ad_group", "ad_memberof", "ad_computer", "ad_find", "ad_ou", "ad_domain",
        // the monitors (2026-10-23): the topology and each monitor's input read, nothing changed
        "monitor_list",
    };

    /// <summary>The tools plan mode drops because they change something or start something: named, so the classification test can hold every tool to one list.</summary>
    public static readonly IReadOnlySet<string> Mutating = new HashSet<string>(StringComparer.Ordinal)
    {
        "start_timer", "stop_timer",
        "write_file", "patch_file", "create_directory", "move", "copy", "delete", "zip", "unzip", "open", "convert_to_pdf", "convert_to_docx", "convert_to_xlsx", "pdf_edit", "image_edit", "set_splash_image", "render_picture", "render_chart", "render_collage",
        "gitlib_stage", "gitlib_commit", "gitlib_revert", "gitlib_discard", "gitlib_delete",
        "run_command", "process", "execute_code",
        "download_file", "open_url",
        "browser_click", "browser_type", "browser_key", "browser_back",   // 2026-12-09 (Item #1): the driven page acted on
        "browser_fetch",   // 2026-12-23: a read of the page's site, signed in, which a badly built site can change something on
        "favorite_edit", "favorite_copy",   // 2026-11-29 (G25): the favorites list changed; favorites copied into the working folder
        // the saved links (later still on 2026-10-13): a link saved, removed or renamed
        "web_save_link",
        "vault_write", "vault_properties", "vault_move", "vault_delete", "vault_daily",
        "save_memory", "skill_editor",
        "command_editor",   // 2026-12-13: writes the user's custom commands
        "generate_image",
        "ha_lights", "ha_scene", "ha_media", "ha_todo", "ha_call_service", "ha_assist",
        "print_file",
        "unc_fetch", "unc_write", "unc_patch", "unc_create_directory", "unc_move", "unc_copy", "unc_delete", "unc_put",
        "docker_lifecycle", "docker_pull", "docker_remove", "docker_prune",
        // the admin families' changes (2026-10-15): a service started, stopped or retyped; a task run, ended, enabled or disabled
        "service_control", "service_start_type", "task_control",
        // SQLite's changes (2026-10-05, SQLite mode read-write): a database changed or made
        "sqlite_execute",
        // DuckDB's changes (2026-10-25, DuckDB mode read-write)
        "duckdb_execute",
        // The server families' changes (2026-10-05, each family's mode read-write).
        "postgres_execute",
        "oracle_execute",
        "sql_execute",
        "mysql_execute",
        // YouTube (2026-10-05): a video opened and played on the user's screen, or its playback changed; a video saved or taken off the list (2026-10-07)
        "youtube_play", "youtube_control", "youtube_save",
        // video files (2026-11-12): a file played on the user's screen or phone, or its playback changed; so video_control's status isn't
        // offered while planning either, the cost of one tool holding a read among its changes
        "play_video", "video_control",
        // the shopping list (2026-10-11): a line or a store's layout changed
        "shopping_add", "shopping_check", "shopping_remove", "shopping_clear", "shopping_place", "shopping_layout",
        // the monitors (2026-10-23): an input switched, the layout changed
        "monitor_input", "monitor_layout",
    };

    /// <summary>
    /// The read-only tools that stop a turn on a pane until the user answers: a question, a photo, a look at the screen
    /// (2026-10-18, the user's ask). A gap pass under <see cref="Settings.AppSettingsData.PlanGapAskUser"/> off is offered none
    /// of them, so a review can run unattended; <c>screen_list</c> opens no pane and stays.
    /// </summary>
    public static readonly IReadOnlySet<string> AskingTools = new HashSet<string>(StringComparer.Ordinal)
    {
        Llm.Tools.AskUserTool.ToolName, Llm.Tools.CameraCaptureTool.ToolName, Llm.Tools.ScreenCaptureTool.ToolName,
        // The driven Browser window's reads ask for the user's own page (2026-12-09, Item #3).
        Llm.Tools.BrowserReadTool.ToolName, Llm.Tools.BrowserScreenshotTool.ToolName, Llm.Tools.BrowserScrollTool.ToolName,
        Llm.Tools.BrowserLogTool.ToolName, Llm.Tools.BrowserResponseTool.ToolName,
    };

    /// <summary>
    /// The changing tools that stop a call on a confirm pane until the user answers (2026-10-23, the admin review's L3): a Ralph pass at
    /// checkpoint 0 runs unattended, and one of these waited on its pane with no timeout — the loop hung, or a person coming back approved a
    /// change nobody had reviewed. Withheld from such a pass beside <see cref="AskingTools"/>, never from a gap pass (whose wording follows
    /// <see cref="AskingTools"/> alone). The same wait in other confirm-gated tools (Docker's changes; the <c>*_execute</c> tools joined on 2026-10-24,
    /// <c>monitor_input</c>/<c>monitor_layout</c>) is noted for a later review; each joins with one line here.
    /// </summary>
    public static readonly IReadOnlySet<string> ConfirmingTools = new HashSet<string>(StringComparer.Ordinal)
    {
        Llm.Tools.ServiceControlTool.ToolName, Llm.Tools.ServiceStartTypeTool.ToolName, Llm.Tools.TaskControlTool.ToolName,
        Llm.Tools.MonitorInputTool.ToolName, Llm.Tools.MonitorLayoutTool.ToolName,   // the monitors' changes ask too (2026-10-23)
        Llm.Tools.MonitorSetupTool.ToolName,   // a saved setup's use asks too (2026-11-30)
        Llm.Tools.FavoriteCopyTool.ToolName,   // the favorites' copy asks every call (2026-11-29, G11)
        // The driven Browser window's acts ask per site (2026-12-09, Item #1).
        Llm.Tools.BrowserClickTool.ToolName, Llm.Tools.BrowserTypeTool.ToolName, Llm.Tools.BrowserKeyTool.ToolName, Llm.Tools.BrowserFetchTool.ToolName,
        // The database changes ask on their pane too (2026-10-24, the database review's H2: an unattended pass kept them, so a session allow
        // committed with nobody watching, or the pane stalled the loop).
        Llm.Tools.SqlExecuteTool.ToolName, Llm.Tools.OracleExecuteTool.ToolName, Llm.Tools.MySqlExecuteTool.ToolName,
        Llm.Tools.PostgresExecuteTool.ToolName, Llm.Tools.SqliteExecuteTool.ToolName, Llm.Tools.DuckDbExecuteTool.ToolName,
        // command_editor's Keep · View · Discard asks every write (2026-12-14, review #6 of 5a6f1b2d^..2b13ccb0: it was offered to an
        // unattended pass, whose pane then waited with no timeout).
        Llm.Tools.CommandEditorTool.ToolName,
    };

    /// <summary>
    /// <paramref name="disabled"/> with <see cref="AskingTools"/> and <see cref="ConfirmingTools"/> added: what an unattended Ralph pass leaves
    /// out. <paramref name="extraAsking"/> (2026-11-20, the mcp-ask review's #29) adds the names only the session knows: the MCP tools that
    /// would ask under their server's <c>ask</c>. Pure.
    /// </summary>
    public static IReadOnlySet<string> WithoutAskingOrConfirming(IReadOnlySet<string> disabled, IReadOnlySet<string>? extraAsking = null)
    {
        ArgumentNullException.ThrowIfNull(disabled);
        var union = new HashSet<string>(disabled, StringComparer.Ordinal);
        union.UnionWith(AskingTools);
        union.UnionWith(ConfirmingTools);
        if (extraAsking is not null)
        {
            union.UnionWith(extraAsking);
        }

        return union;
    }

    /// <summary>
    /// <paramref name="disabled"/> with every one of <see cref="AskingTools"/> added (2026-10-18): what a gap pass that may not wait on the
    /// user leaves out, and (2026-11-20, #55) what a screen with no pane leaves out. <paramref name="extraAsking"/> as in
    /// <see cref="WithoutAskingOrConfirming"/>. Pure.
    /// </summary>
    public static IReadOnlySet<string> WithoutAsking(IReadOnlySet<string> disabled, IReadOnlySet<string>? extraAsking = null)
    {
        ArgumentNullException.ThrowIfNull(disabled);
        var union = new HashSet<string>(disabled, StringComparer.Ordinal);
        union.UnionWith(AskingTools);
        if (extraAsking is not null)
        {
            union.UnionWith(extraAsking);
        }

        return union;
    }

    /// <summary>
    /// The tools whose list form reads and whose other forms change something (2026-11-15, #7, #106): <c>gitlib_tag</c> without a name,
    /// <c>gitlib_branch</c> and <c>gitlib_stash</c> with <c>action: list</c>; since 2026-11-30 <c>monitor_setup</c> with <c>action: list</c> too (the same
    /// argument and word). Plan mode offers their list-only twins.
    /// </summary>
    public static readonly IReadOnlySet<string> ReadForms = new HashSet<string>(StringComparer.Ordinal)
    {
        Llm.Tools.GitTagTool.ToolName, Llm.Tools.GitBranchTool.ToolName, Llm.Tools.GitStashTool.ToolName, Llm.Tools.MonitorSetupTool.ToolName,
    };

    /// <summary>Whether plan mode keeps <paramref name="tool"/> whole: <see cref="ReadOnly"/>. The advisors' list reads this, never the twins.</summary>
    public static bool Allowed(string tool) => ReadOnly.Contains(tool);

    /// <summary>Whether plan mode offers <paramref name="tool"/> at all: whole, or as its list-only twin (<see cref="ReadForms"/>).</summary>
    public static bool Offered(string tool) => ReadOnly.Contains(tool) || ReadForms.Contains(tool);

    /// <summary>
    /// Whether <paramref name="call"/> only reads (2026-11-15, #7, #106): a <see cref="ReadOnly"/> tool, or a <see cref="ReadForms"/> tool's list
    /// form. The undo journal, <c>/rewind</c>'s list and the cut-marker check read this, so a list never counts as a change.
    /// </summary>
    public static bool Allowed(FunctionCallContent call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return ReadOnly.Contains(call.Name) || IsListForm(call.Name, call.Arguments);
    }

    /// <summary>Whether a call of <paramref name="tool"/> with <paramref name="arguments"/> is a <see cref="ReadForms"/> tool's list form.</summary>
    public static bool IsListForm(string tool, IDictionary<string, object?>? arguments)
    {
        if (!ReadForms.Contains(tool))
        {
            return false;
        }

        var read = arguments as AIFunctionArguments ?? new AIFunctionArguments(arguments ?? new Dictionary<string, object?>());
        return tool == Llm.Tools.GitTagTool.ToolName
            ? string.IsNullOrWhiteSpace(Llm.Tools.ToolArguments.ReadString(read, Llm.Tools.GitTagTool.NameArgument))
            : Llm.Tools.ToolArguments.ReadString(read, Llm.Tools.GitBranchTool.ActionArgument).Trim()
                .Equals(Llm.Tools.GitBranchTool.ListAction, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="disabled"/> (the <c>/tools</c> list) widened by every tool of <paramref name="groups"/>
    /// plan mode drops, so each group loses them exactly as it loses a tool switched off — an emptied group
    /// is the group's switch off, its rule gone with it. A <see cref="ReadForms"/> tool stays, as its twin (<see cref="Offered"/>).
    /// </summary>
    public static IReadOnlySet<string> Widen(IReadOnlySet<string>? disabled, params IReadOnlyList<AIFunction>?[] groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var widened = disabled is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(disabled, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group is null)
            {
                continue;
            }

            foreach (var tool in group)
            {
                if (!Offered(tool.Name))
                {
                    widened.Add(tool.Name);
                }
            }
        }

        return widened;
    }
}
