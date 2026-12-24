namespace NeonSidekick.Files;

/// <summary>
/// Which changing tools file checkpoints cover (2026-10-28, the checkpoints plan): <see cref="Tracked"/> write through the turn's working
/// directory or the images folder and are journaled; <see cref="Untracked"/> change files some other way (the shell, git, a share, the vault,
/// a database, a skill, the splash picture) and are named when they ran, since <c>/undo</c> and <c>/rewind … files</c> can't put their changes
/// back; <see cref="NoFiles"/> change something that isn't a file. A test holds every <see cref="Plans.PlanTools.Mutating"/> tool to exactly
/// one of the three, so the "not undone" text can't drift. An MCP tool (<c>server__tool</c>) is always untracked. Pure.
/// </summary>
public static class CheckpointTools
{
    /// <summary>The tools whose file changes a checkpoint keeps (some read-only by plan mode's rule, but saving a still or an export).</summary>
    public static readonly IReadOnlySet<string> Tracked = new HashSet<string>(StringComparer.Ordinal)
    {
        "write_file", "patch_file", "create_directory", "move", "copy", "delete", "zip", "unzip",
        "convert_to_pdf", "convert_to_docx", "convert_to_xlsx", "pdf_edit", "image_edit", "download_file", "generate_image", "unc_fetch",
        "render_picture", "render_chart", "render_collage",
        "favorite_copy",   // 2026-11-29 (G25): favorites copied into the working folder
        // stills and exports saved into the images folder or the working folder
        "camera_capture", "screen_capture", "ha_camera", "ad_user", "ad_group", "ad_memberof", "ad_computer", "ad_find", "ad_ou",
        "sql_query", "oracle_query", "mysql_query", "postgres_query", "sqlite_query", "duckdb_query",
    };

    /// <summary>The changing tools whose file changes aren't kept, each with the kind the questions name.</summary>
    public static readonly IReadOnlyDictionary<string, UntrackedKind> Untracked = new Dictionary<string, UntrackedKind>(StringComparer.Ordinal)
    {
        ["run_command"] = UntrackedKind.Shell,
        ["process"] = UntrackedKind.Shell,
        ["execute_code"] = UntrackedKind.Shell,
        ["gitlib_stage"] = UntrackedKind.Git,
        ["gitlib_commit"] = UntrackedKind.Git,
        ["gitlib_stash"] = UntrackedKind.Git,
        ["gitlib_revert"] = UntrackedKind.Git,
        ["gitlib_tag"] = UntrackedKind.Git,
        ["gitlib_discard"] = UntrackedKind.Git,
        ["gitlib_delete"] = UntrackedKind.Git,
        ["gitlib_branch"] = UntrackedKind.Git,
        ["unc_write"] = UntrackedKind.Share,
        ["unc_patch"] = UntrackedKind.Share,
        ["unc_create_directory"] = UntrackedKind.Share,
        ["unc_move"] = UntrackedKind.Share,
        ["unc_copy"] = UntrackedKind.Share,
        ["unc_delete"] = UntrackedKind.Share,
        ["unc_put"] = UntrackedKind.Share,
        ["vault_write"] = UntrackedKind.Vault,
        ["vault_properties"] = UntrackedKind.Vault,
        ["vault_move"] = UntrackedKind.Vault,
        ["vault_delete"] = UntrackedKind.Vault,
        ["vault_daily"] = UntrackedKind.Vault,
        ["sqlite_execute"] = UntrackedKind.Database,
        ["duckdb_execute"] = UntrackedKind.Database,
        ["postgres_execute"] = UntrackedKind.Database,
        ["oracle_execute"] = UntrackedKind.Database,
        ["sql_execute"] = UntrackedKind.Database,
        ["mysql_execute"] = UntrackedKind.Database,
        ["skill_editor"] = UntrackedKind.Skill,
        ["command_editor"] = UntrackedKind.Command,   // 2026-12-13: a command file in the home, as a skill's
        ["set_splash_image"] = UntrackedKind.Splash,
    };

    /// <summary>The changing tools that change no file of yours (a timer, a light, a container, the app's own lists).</summary>
    public static readonly IReadOnlySet<string> NoFiles = new HashSet<string>(StringComparer.Ordinal)
    {
        "start_timer", "stop_timer", "open", "open_url", "web_save_link", "save_memory", "print_file",
        "favorite_edit",   // 2026-11-29 (G25): the favorites list, not a file
        "ha_lights", "ha_scene", "ha_media", "ha_todo", "ha_call_service", "ha_assist",
        "docker_lifecycle", "docker_pull", "docker_remove", "docker_prune",
        "service_control", "service_start_type", "task_control",
        "youtube_play", "youtube_control", "youtube_save", "play_video", "video_control",
        "shopping_add", "shopping_check", "shopping_remove", "shopping_clear", "shopping_place", "shopping_layout",
        "monitor_input", "monitor_layout", "monitor_setup",
        "browser_click", "browser_type", "browser_key", "browser_back", "browser_fetch",   // 2026-12-09: a page in the Browser window, not a file
    };

    /// <summary>The untracked kinds among <paramref name="tools"/> (an MCP tool's <c>__</c> name counts as <see cref="UntrackedKind.Mcp"/>), each once, in enum order.</summary>
    public static IReadOnlyList<UntrackedKind> KindsAmong(IEnumerable<string> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        var kinds = new SortedSet<UntrackedKind>();
        foreach (string tool in tools)
        {
            if (Untracked.TryGetValue(tool, out var kind))
            {
                kinds.Add(kind);
            }
            else if (tool.Contains("__", StringComparison.Ordinal))
            {
                kinds.Add(UntrackedKind.Mcp);
            }
        }

        return kinds.ToList();
    }
}

/// <summary>A kind of change file checkpoints can't put back, named in the <c>/undo</c> and <c>/rewind</c> questions.</summary>
public enum UntrackedKind
{
    Shell,
    Git,
    Share,
    Vault,
    Database,
    Skill,
    Splash,

    /// <summary><c>command_editor</c> (2026-12-13): the user's custom command files.</summary>
    Command,
    Mcp,
}
