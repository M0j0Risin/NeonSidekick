using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// What <c>/tools</c>' Offered tab shows, read when it opens and again after every flip: the groups
/// as <c>/usage</c> lists them (<see cref="SystemPromptSummary.ToolGroups"/>, over the whole web
/// list and with <c>load_skill</c> noted when no skill is installed), the setting <c>LLM offer tools</c>,
/// and the names switched off on the tab (<c>ToolsDisabled</c>, as a set).
/// </summary>
/// <param name="Withheld">The tools a private conversation withholds (2026-11-26): noted on their rows, and a flip of one refused in words.</param>
public sealed record ToolsFacts(IReadOnlyList<ToolGroup> Groups, bool ToolsEnabled, IReadOnlySet<string> Disabled, IReadOnlySet<string>? Withheld = null);

/// <summary>
/// The words for <c>/tools</c> (2026-09-19, the user's ask): the pane's first tab — every tool the app
/// has, under its group's heading, with <c>on</c> or <c>off</c> beside it — as menu rows and as plain
/// lines for a console without the pane; the four settings tabs after it (Options, Ask, Files, Web) are
/// <see cref="SettingsMenu"/>'s own rows (<see cref="SettingsMenu.ToolsTabFields"/>). The
/// <see cref="SkillsText"/> shape: pure statics, every string pinned; <see cref="OfferedRows"/> carries
/// the tool a row stands for, so Enter or Space on it flips the tool. The saved list is edited by
/// <see cref="Flip"/> alone and read through <see cref="DisabledSet"/>.
/// </summary>
public static class ToolsText
{
    /// <summary>The pane's strip label: the toolbar's glyph, then the name (the glyph since later on 2026-09-21).</summary>
    public const string Label = ChatScreen.ToolsToolGlyph + " Tools";

    /// <summary>The first tab: <c>Offered</c> (the same word heads the Skills pane's catalog since 2026-09-19, the user's call).</summary>
    public const string OfferedTabTitle = "Offered";

    /// <summary>
    /// <c>/tools &lt;group&gt;</c>'s words (2026-10-03, the user's ask: the toolbar's tool switches): each opens its group's
    /// switch straight — <c>shell</c> the <c>Shell command policy</c> picker (its allowed-commands and police buttons since
    /// 2026-10-09, and <see cref="ShellSubWords"/> after it), the others their on/off page. In the toolbar's order; each is also
    /// its toolbar item's id but <see cref="ShoppingSwitchWord"/>, <see cref="TimersSwitchWord"/>, <see cref="ClockSwitchWord"/>, <see cref="HelpSwitchWord"/>,
    /// <see cref="MonitorsSwitchWord"/>, <see cref="SessionsSwitchWord"/> and <see cref="SkillsSwitchWord"/>, last (<c>sessions</c> is 💾's id too and <c>skills</c> 🎓's,
    /// but they open <c>/sessions</c> and <c>/skills</c> and are no switches: <see cref="ToolbarSwitchField"/>). <c>ask</c> first since 2026-10-09 (the user's ask: 🙋,
    /// <c>Ask user</c>, before the lock). Pinned.
    /// </summary>
    public static readonly string[] SwitchWords =
    [
        ToolbarItems.Ask, ToolbarItems.Shell, ToolbarItems.Files, ToolbarItems.Image, ToolbarItems.Web, ToolbarItems.Advisors, ToolbarItems.Docker, ToolbarItems.EventLog,
        ToolbarItems.Network, ToolbarItems.Services, ToolbarItems.Tasks, ToolbarItems.Directory, ToolbarItems.Obsidian,
        ToolbarItems.Sql, ToolbarItems.Oracle, ToolbarItems.MySql, ToolbarItems.Sqlite, ToolbarItems.DuckDb, ToolbarItems.Postgres, ToolbarItems.Unc, ToolbarItems.Ha, ToolbarItems.Comfy,
        ToolbarItems.Camera, ToolbarItems.Print, ShoppingSwitchWord, TimersSwitchWord, ClockSwitchWord, HelpSwitchWord, MonitorsSwitchWord, SessionsSwitchWord, SkillsSwitchWord,
    ];

    /// <summary>
    /// <c>/tools shopping</c>'s word (2026-10-11): the Shopping tools switch. The one switch word that is no toolbar item's id: the toolbar's 🛒
    /// opens the list itself (<see cref="ToolbarItems.ShoppingList"/>, the user's call later that day). Pinned.
    /// </summary>
    public const string ShoppingSwitchWord = "shopping";

    /// <summary><c>/tools timers</c>' word (later on 2026-10-15): the Timer tools switch; no toolbar item, as <see cref="ShoppingSwitchWord"/>. Pinned.</summary>
    public const string TimersSwitchWord = "timers";

    /// <summary><c>/tools clock</c>'s word (2026-10-18): the Clock tools switch; no toolbar item, as <see cref="TimersSwitchWord"/>. Pinned.</summary>
    public const string ClockSwitchWord = "clock";

    /// <summary><c>/tools help</c>'s word (2026-10-18): the Help tools switch; no toolbar item, as <see cref="TimersSwitchWord"/>. Pinned.</summary>
    public const string HelpSwitchWord = "help";

    /// <summary>
    /// <c>/tools sessions</c>' word (2026-11-21, the user's ask: the Sessions menu on Core, switched as Clock is): the Session tools switch. The
    /// same word as 💾's id (<see cref="ToolbarItems.Sessions"/>), which opens <c>/sessions</c> and is no switch (<see cref="ToolbarSwitchField"/>). Pinned.
    /// </summary>
    public const string SessionsSwitchWord = "sessions";

    /// <summary>
    /// <c>/tools skills</c>' word (2026-11-30, the user's pick: the Skills menu on Core): the Agent skills switch. The same word as 🎓's id
    /// (<see cref="ToolbarItems.Skills"/>), which opens <c>/skills</c> and is no switch (<see cref="ToolbarSwitchField"/>). Pinned.
    /// </summary>
    public const string SkillsSwitchWord = "skills";

    /// <summary>
    /// <see cref="SwitchWords"/> as <c>/tools</c> takes them on a system (2026-10-22, the user's ask): off Windows less the words of the
    /// <see cref="WindowsOnlyMenus"/>' switches (<c>services</c>, <c>tasks</c>), whose pages a Mac never shows. Pure.
    /// </summary>
    public static string[] SwitchWordsFor(bool windows) =>
        windows ? [.. SwitchWords] : [.. SwitchWords.Where(word => word is not (ToolbarItems.Services or ToolbarItems.Tasks or MonitorsSwitchWord))];

    /// <summary>The words <c>/tools</c> takes here (<see cref="SwitchWordsFor"/>): its completion and <see cref="SwitchUsageError"/>'s list.</summary>
    public static readonly string[] SwitchWordsHere = SwitchWordsFor(OperatingSystem.IsWindows());

    /// <summary>
    /// The setting a word of <see cref="SwitchWordsHere"/> opens (2026-10-22): <see cref="SwitchField"/>, null for a word this system leaves
    /// out, so <c>/tools services</c> on a Mac is the usage error. Both of <c>/tools</c>' dispatch sites read it.
    /// </summary>
    public static SettingsField? SwitchFieldHere(string word) =>
        SwitchWordsHere.Contains(word.Trim().ToLowerInvariant(), StringComparer.Ordinal) ? SwitchField(word) : null;

    /// <summary>The setting a <see cref="SwitchWords"/> word opens (any case, trimmed); null for any other word. Pinned.</summary>
    public static SettingsField? SwitchField(string word) => word.Trim().ToLowerInvariant() switch
    {
        ToolbarItems.Ask => SettingsField.AskUser,
        ToolbarItems.Shell => SettingsField.ShellCommandPolicy,
        ToolbarItems.Files => SettingsField.FileTools,
        ToolbarItems.Image => SettingsField.ImageTools,   // 2026-10-10, the picture tools' own switch
        ToolbarItems.Web => SettingsField.WebTools,
        ToolbarItems.Advisors => SettingsField.Advisors,   // 2026-10-10, the profile advisors' switch (/settings › Advisors)
        ToolbarItems.Docker => SettingsField.DockerTools,
        ToolbarItems.EventLog => SettingsField.EventLogTools,   // 2026-10-15, the event logs' switch
        ToolbarItems.Network => SettingsField.NetworkTools,   // 2026-10-15, the admin-tools plan
        ToolbarItems.Services => SettingsField.ServiceTools,
        ToolbarItems.Tasks => SettingsField.TaskTools,
        ToolbarItems.Directory => SettingsField.DirectoryTools,
        ToolbarItems.Obsidian => SettingsField.ObsidianTools,
        ToolbarItems.Sql => SettingsField.SqlTools,
        ToolbarItems.Oracle => SettingsField.OracleTools,
        ToolbarItems.MySql => SettingsField.MySqlTools,
        ToolbarItems.Sqlite => SettingsField.SqliteTools,
        ToolbarItems.DuckDb => SettingsField.DuckDbTools,   // 2026-10-25, the DuckDB tools
        ToolbarItems.Postgres => SettingsField.PostgresTools,
        ToolbarItems.Unc => SettingsField.UncTools,
        ToolbarItems.Ha => SettingsField.HomeAssistantTools,
        ToolbarItems.Comfy => SettingsField.ComfyTools,
        ToolbarItems.Camera => SettingsField.CameraTools,
        ToolbarItems.Print => SettingsField.PrintTools,
        ShoppingSwitchWord => SettingsField.ShoppingTools,   // 2026-10-11, the shopping list's switch
        TimersSwitchWord => SettingsField.TimerTools,   // later on 2026-10-15, the timer tools' switch
        ClockSwitchWord => SettingsField.ClockTools,   // 2026-10-18, the clock tools' switch
        HelpSwitchWord => SettingsField.HelpTools,   // 2026-10-18, neon_help's switch
        MonitorsSwitchWord => SettingsField.MonitorTools,   // 2026-10-23, the monitors plan
        SessionsSwitchWord => SettingsField.SessionTool,   // 2026-11-21, the Sessions menu on Core
        SkillsSwitchWord => SettingsField.AgentSkills,   // 2026-11-30, the Skills menu on Core
        _ => null,
    };

    /// <summary>
    /// The switch a toolbar item stands for (2026-11-21): <see cref="SwitchField"/> of its id, but none for 💾 (<see cref="ToolbarItems.Sessions"/>),
    /// whose id is also <see cref="SessionsSwitchWord"/> while the item opens <c>/sessions</c>, so it never dims with Session tools, nor reads on or
    /// off, nor names the switch in <c>neon_help</c>; none for 🎓 (<see cref="ToolbarItems.Skills"/>) either since 2026-11-30, which opens <c>/skills</c>
    /// (its dimming its own, with Agent skills). The toolbar's and the help's toolbar answers read this; <c>/tools</c>' words read <see cref="SwitchField"/>. Pure.
    /// </summary>
    public static SettingsField? ToolbarSwitchField(string id) => id is ToolbarItems.Sessions or ToolbarItems.Skills ? null : SwitchField(id);

    /// <summary>The typed line that opens <paramref name="word"/>'s switch: <c>/tools web</c>. The toolbar item's double-click and its checklist note. Pinned.</summary>
    public static string SwitchLine(string word) => SlashCommands.ToolsWord + " " + word;

    /// <summary><c>/tools</c>' completion hint beside a group word: the setting it opens. Pinned.</summary>
    public static string DescribeSwitch(string word) => SwitchField(word) is { } field ? SettingsMenu.FieldName(field) : "";

    /// <summary>What <c>/tools &lt;group&gt;</c> prints without the pane: the setting and its value, <c>Web tools: on</c>. Pinned.</summary>
    public static string SwitchStateLine(SettingsField field, AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string value = field == SettingsField.ShellCommandPolicy ? saved.ShellCommandPolicy : State(SettingsMenu.IsOn(field, saved));
        return SettingsMenu.FieldName(field) + ": " + value;
    }

    /// <summary><c>/tools</c> given a word that is no group. Pinned.</summary>
    public static readonly string SwitchUsageError = "/tools takes one of " + string.Join(", ", SwitchWordsHere) + ", or nothing for the pane.";   // this system's words since 2026-10-22

    /// <summary>
    /// <c>/tools shell allowed</c>'s word (2026-10-09, the user's call: <c>/cmdlist</c> folded in): the <c>Shell allowed commands</c>
    /// list straight, the toolbar lock's and Ctrl+Alt+T's (Ctrl+Alt+L's until 2026-10-18). Pinned.
    /// </summary>
    public const string ShellAllowedWord = "allowed";

    /// <summary><c>/tools shell police</c>'s word (2026-10-09, <c>/police</c> folded in): the <c>Shell police</c> page straight, the officer's and Ctrl+Alt+O's. Pinned.</summary>
    public const string ShellPoliceWord = "police";

    /// <summary>The words after <c>/tools shell</c>, in the order completion offers them. Pinned.</summary>
    public static readonly string[] ShellSubWords = [ShellAllowedWord, ShellPoliceWord];

    /// <summary>
    /// The word after <c>shell</c> in <c>/tools</c>' argument (<c>shell police</c> → <c>police</c>, any case and spacing); null for
    /// anything else, a bare <c>shell</c> among them. Pinned.
    /// </summary>
    public static string? ShellSub(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var words = args.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2 || !string.Equals(words[0], ToolbarItems.Shell, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return ShellSubWords.FirstOrDefault(word => string.Equals(word, words[1], StringComparison.OrdinalIgnoreCase));
    }

    /// <summary><c>/tools shell</c>'s completion hint beside a sub-word: the setting it opens. Pinned.</summary>
    public static string DescribeShellSub(string word) => SettingsMenu.FieldName(string.Equals(word, ShellPoliceWord, StringComparison.OrdinalIgnoreCase) ? SettingsField.ShellPolice : SettingsField.ShellCommandAllowed);

    /// <summary>The typed line that opens a <see cref="ShellSubWords"/> page: <c>/tools shell police</c>. The lock's and the officer's word. Pinned.</summary>
    public static string ShellSubLine(string word) => SwitchLine(ToolbarItems.Shell) + " " + word;

    /// <summary><c>/tools shell</c> given a word that is neither sub-word. Pinned.</summary>
    public static readonly string ShellSubUsageError = "/tools shell takes " + string.Join(" or ", ShellSubWords) + ", or nothing for the policy.";

    /// <summary>The error for a <c>/tools</c> argument no form takes: <see cref="ShellSubUsageError"/> after <c>shell</c>, else <see cref="SwitchUsageError"/>.</summary>
    public static string UsageErrorFor(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var words = args.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && string.Equals(words[0], ToolbarItems.Shell, StringComparison.OrdinalIgnoreCase) ? ShellSubUsageError : SwitchUsageError;
    }

    /// <summary>The last tab (second from later on 2026-09-19, the user's ask, until 2026-09-22, the user's ask again): the pane's own settings — the <c>$</c>-mention switch and the two folds — in the <c>/skills</c> Options tab's shape (<see cref="SettingsMenu.ToolsTabFields"/>' last list).</summary>
    public const string OptionsTabTitle = "Options";
    public const string AskTabTitle = "Ask";
    /// <summary>The file tools' Offered heading and, since 2026-10-10 (the user's pick), the tab holding the File, UNC and GitLib menus (Image after File since later that day; Obsidian too until 2026-10-17, Apps' since); their tab until then.</summary>
    public const string FilesTabTitle = "Files";

    /// <summary>The file tools' menu on the Files tab (2026-10-10, the user's pick: the tab "Files" over the menu "File", so <c>/tools file</c> and <c>/tools files</c> each name one). Pinned.</summary>
    public const string FileMenuTitle = "File";

    /// <summary>
    /// The picture rows' menu on the Files tab, after File, before UNC (2026-10-10, the user's ask): <c>image_edit</c>'s quality, metadata
    /// and output folder, <c>Image edit mode</c> (the picture menu's too) and the pasted pictures' folder, the File menu's last five until then. Pinned.
    /// </summary>
    public const string ImageMenuTitle = "Image";

    /// <summary>
    /// The video files' menu on the Files tab, after Image, before UNC (2026-11-12, the video-files plan): the video tools' switch and where a
    /// file plays. Not Windows-only: on a Mac a file plays in its default app. Appended last to <see cref="MenuTitles"/>, as DuckDB was. Pinned.
    /// </summary>
    public const string VideoMenuTitle = "Video";

    /// <summary>The shopping list's menu and group (2026-10-11, the user's ask): on Home after HomeAssistant since later that day (the user's ask; on Core, after Shell, before Options, until then). Pinned.</summary>
    public const string ShoppingMenuTitle = "Shopping";

    /// <summary>The timer tools' menu and group (later on 2026-10-15, the user's ask): on Core after Shell (before Options until 2026-10-16, when Ask came after it: the user's order); the Offered group's heading too. Pinned.</summary>
    public const string TimersMenuTitle = "Timers";

    /// <summary>The clock tools' menu and group (2026-10-18, the user's ask): on Core after Shell, before Timers; the Offered group's heading too, "Clock" as it was. Pinned.</summary>
    public const string ClockMenuTitle = "Clock";

    /// <summary>
    /// The session tools' menu and group (2026-11-21, the user's ask): on Core between Timers and Ask, the switch and the search cap off
    /// <c>/settings</c> › Client › Sessions; the Offered group's heading too, "Sessions" as it was. Pinned.
    /// </summary>
    public const string SessionsMenuTitle = "Sessions";

    /// <summary>The monitors' menu and group (2026-10-23, the monitors plan): on Home after Shopping; Windows only (<see cref="WindowsOnlyMenus"/>), so a Mac's Home keeps HomeAssistant and Shopping. Pinned.</summary>
    public const string MonitorsMenuTitle = "Monitors";

    /// <summary><c>/tools monitors</c>' word (2026-10-23): the Monitor tools switch; no toolbar item, as <see cref="ShoppingSwitchWord"/>; Windows only. Pinned.</summary>
    public const string MonitorsSwitchWord = "monitors";

    /// <summary>The app's manual's menu (2026-10-18, the user's ask): on Core after Ask, before Options; the Offered group's heading is <see cref="Help.HelpText.GroupTitle"/>, the same word. Pinned.</summary>
    public const string HelpMenuTitle = "Help";
    /// <summary><c>Git</c> until 2026-09-21, when the user asked for <c>Git (native)</c> (the in-process LibGit2Sharp tools as against git through the shell), and <c>Git</c> again since 2026-09-29, the user's call: the tab and the Offered heading, the rows keep their <c>Git native …</c> labels. <c>GitLib</c> since 2026-09-30 (the user's ask), the tab, the heading, the rows and the tools' names (<c>gitlib_status</c> …) alike.</summary>
    public const string GitTabTitle = "Git";   // GitLib 2026-09-30 to 2026-12-01 (the user's call: the tab holds the identity shell git uses too; the rows and the gitlib_* tools keep GitLib)
    public const string ShellTabTitle = "Shell";
    public const string WebTabTitle = "Web";

    /// <summary>The vault tools' tab and group (2026-09-22), after Camera, before SQL, since 2026-10-03 (the user's order; after Claude, before ComfyUI, from 2026-09-27).</summary>
    public const string ObsidianTabTitle = "Obsidian";

    /// <summary>The SQL tools' tab and group (2026-09-23), after Obsidian, before MySQL, since 2026-10-03 (the user's order; after ComfyUI, before Git (native), from 2026-09-27).</summary>
    public const string SqlTabTitle = "SQL";

    /// <summary>The Oracle tools' tab and group (2026-09-30), after MySQL, before Claude, since 2026-10-03 (the user's order; right after SQL before): the database tabs together. After PostgreSQL, before SQLite, since 2026-10-29 (the user's order).</summary>
    public const string OracleTabTitle = "Oracle";

    /// <summary>The MySQL tools' tab and group (2026-09-30), after SQL, before Oracle, since 2026-10-03 (the user's order; after Oracle before): the database tabs together.</summary>
    public const string MySqlTabTitle = "MySQL";

    /// <summary>The SQLite tools' tab and group (2026-10-04), after MySQL, before Oracle; after Oracle, before DuckDB, since 2026-10-29 (the user's order).</summary>
    public const string SqliteTabTitle = "SQLite";

    /// <summary>The DuckDB tools' menu and group (2026-10-25), after SQLite on Databases (the strip's last since 2026-10-29, the user's order). Pinned.</summary>
    public const string DuckDbTabTitle = "DuckDB";

    /// <summary>The PostgreSQL tools' tab and group (2026-10-04), after SQLite, before Oracle; "Postgres" on the strip from then until 2026-10-10, "PostgreSQL" since (the user's ask: the product's name, as its rows say it). After MySQL, before Oracle, since 2026-10-29 (the user's order).</summary>
    public const string PostgresTabTitle = "PostgreSQL";

    /// <summary>The UNC tools' tab and group (2026-09-30), after Files, before Print, since 2026-10-03 (the user's order; after MySQL, before Docker, until then).</summary>
    public const string UncTabTitle = "UNC";

    /// <summary>The camera's tab and group (2026-10-02, <c>camera_capture</c> and the camera's rows), after Print, before Obsidian, since 2026-10-03 (the user's order; right after Ask until then); Devices' first since 2026-10-16 (the user's order).</summary>
    public const string CameraTabTitle = "Camera";

    /// <summary>The screen capture's tab and group (2026-10-04): <c>screen_capture</c> and <c>screen_list</c>, after Camera, before Obsidian; before Print since 2026-10-16 (the user's order).</summary>
    public const string ScreenTabTitle = "Screen";

    /// <summary>The YouTube tab (2026-10-05, the YouTube plan): the search key and the video window's tools; after ComfyUI, before GitLib (the user's place, later that day; after Screen until then).</summary>
    public const string YouTubeTabTitle = "YouTube";

    /// <summary>The Docker tools' tab and group (2026-10-02), Apps' (Integrations' until 2026-10-11) first menu since 2026-10-10 (the ClaudeCode tab before it went); after Claude, before HA, since 2026-10-03 (the user's order; after UNC, before GitLib, until then).</summary>
    public const string DockerTabTitle = "Docker";

    /// <summary>The event-log tools' menu and group (2026-10-15, the event-log plan): on Apps after Docker, then on Admin first; after Network since 2026-10-16 (the user's order). Pinned.</summary>
    public const string EventLogTabTitle = "EventLog";

    /// <summary>The network tools' menu and group (2026-10-15, the admin-tools plan): on Core after Web; Admin's first since 2026-10-16 (the user's order). Pinned.</summary>
    public const string NetworkMenuTitle = "Network";

    /// <summary>The services tools' menu and group (2026-10-15): on Admin after EventLog. Pinned.</summary>
    public const string ServicesMenuTitle = "Services";

    /// <summary>The task tools' menu and group (2026-10-15): on Admin after Services. Pinned.</summary>
    public const string TasksMenuTitle = "Tasks";

    /// <summary>The directory tools' menu and group (2026-10-15): on Admin after Tasks. Pinned.</summary>
    public const string DirectoryMenuTitle = "Directory";

    /// <summary>The tab of the administrative menus (2026-10-15, the admin-tools plan): EventLog (off Apps), Services, Tasks, Directory; after Apps. Network (off Core) first since 2026-10-16 (the user's order). Pinned.</summary>
    public const string AdminTabTitle = "Admin";

    /// <summary>The image tools' tab and group (2026-09-24), after HA, before GitLib, since 2026-10-03 (the user's order; after Obsidian, before SQL, from 2026-09-27); "Images" until later on 2026-09-24 (the user's call: it is ComfyUI's tab).</summary>
    public const string ComfyTabTitle = "ComfyUI";

    /// <summary>The Home Assistant tools' tab (2026-09-28), after Docker, before ComfyUI, since 2026-10-03 (the user's order; second to last, after GitLib, before Options, from later on 2026-10-01; after Claude, before Print, until then). "HA" since 2026-10-01 (the user's call: strip width); "Home Assistant" until then, which the group keeps (<see cref="HomeAssistantGroupTitle"/>). "Home" since 2026-10-09 (the user's ask; the toolbar's item keeps "HA"); "HomeAssistant" since 2026-10-10 (the user's ask; the toolbar's item keeps "Home", the user's pick). On the Home tab, before Shopping, since 2026-10-11 (the user's ask).</summary>
    public const string HomeAssistantTabTitle = "HomeAssistant";

    /// <summary>The profile advisors' group heading on <c>/tools</c>' Offered tab and <c>/usage</c> (2026-10-10). Pinned.</summary>
    public const string AdvisorsGroupTitle = "Advisors";

    /// <summary>The Home Assistant tools' group on <c>/usage</c> and the Offered tab (2026-09-28): the full name, the tab's short one being for the strip alone (2026-10-01).</summary>
    public const string HomeAssistantGroupTitle = "Home Assistant";

    /// <summary>The print tools' tab and group (2026-09-28), after UNC, before Camera, since 2026-10-03 (the user's order; after Claude, before Obsidian, from later on 2026-10-01; after Home Assistant until then); Devices' last, after Screen, since 2026-10-16 (the user's order).</summary>
    public const string PrintTabTitle = "Print";

    /// <summary>The tab that holds the Ask, Web, Shell and Options menus (2026-10-10, the user's ask): after Offered, before Files, each a tab of its own until then (Options the strip's last). "Standard" until later that day (the user's call). Web, Shell, Timers, Ask, Options since 2026-10-16 (the user's order; Network to Admin); Web, Shell, Clock, Timers, Ask, Help, Options since 2026-10-18 (the user's asks: the standing groups' switches); Sessions between Timers and Ask since 2026-11-21 (the user's ask); Skills between Timers and Sessions since 2026-11-30 (the user's pick). Pinned.</summary>
    public const string CoreTabTitle = "Core";

    /// <summary>The tab that holds the database menus (2026-10-09, the user's call): SQL, MySQL, SQLite, Postgres and Oracle, each a tab of its own until then; DuckDB after SQLite since 2026-10-25. SQL, MySQL, PostgreSQL, Oracle, SQLite, DuckDB since 2026-10-29 (the user's order).</summary>
    public const string DatabaseTabTitle = "Databases";   // "Database" until later on 2026-10-10 (the user's ask)

    /// <summary>The tab that holds the device menus (2026-10-09, the user's call): Print, Camera and Screen since 2026-10-10 (ComfyUI and YouTube on Integrations since, the user's ask), each a tab of its own until 2026-10-09. "Media" until later on 2026-10-10 (the user's call). Camera, Screen, Print since 2026-10-16 (the user's order); Monitors between Screen and Print since later on 2026-10-23 (the user's ask, off Home; Windows only). Pinned.</summary>
    public const string DevicesTabTitle = "Devices";

    /// <summary>The tab that holds the menus of the apps and services the tools reach (2026-10-10, the user's pick): Docker, ComfyUI and YouTube, and Obsidian after them since 2026-10-17 (the user's order) — ClaudeCode first too until later that day, when the Claude Code
    /// advisor tool was retired and <c>/claude</c>'s rows went to <c>/settings</c>' Anthropic tab (the user's call); HomeAssistant too until 2026-10-11, when it went to
    /// <see cref="HomeTabTitle"/>. "Integrations" until then (the user's pick: it no longer held every integration). Pinned.</summary>
    public const string AppsTabTitle = "Apps";

    /// <summary>The tab that holds the household's menus, the strip's last after Devices (2026-10-11, the user's ask): HomeAssistant (off Integrations) and Shopping (off Core); Monitors after Shopping on 2026-10-23 (the monitors plan, Windows only) until later that day, when it went to Devices (the user's ask). Pinned.</summary>
    public const string HomeTabTitle = "Home";

    /// <summary>
    /// The settings menus in <see cref="SettingsMenu.ToolsTabFields"/>' order, each list's title (2026-10-09): every one was a tab of its own
    /// until then, and the constants above stay its name — the Offered tab's group heading and <c>/usage</c>' group too. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> MenuTitles = [AskTabTitle, WebTabTitle, ShellTabTitle, FileMenuTitle, ImageMenuTitle, UncTabTitle, PrintTabTitle, CameraTabTitle, ScreenTabTitle, ObsidianTabTitle, SqlTabTitle, MySqlTabTitle, SqliteTabTitle, PostgresTabTitle, OracleTabTitle, DockerTabTitle, HomeAssistantTabTitle, ComfyTabTitle, YouTubeTabTitle, GitTabTitle, OptionsTabTitle, ShoppingMenuTitle, EventLogTabTitle, TimersMenuTitle, NetworkMenuTitle, ServicesMenuTitle, TasksMenuTitle, DirectoryMenuTitle, ClockMenuTitle, HelpMenuTitle, MonitorsMenuTitle, DuckDbTabTitle, VideoMenuTitle, SessionsMenuTitle, SkillsMenuTitle];

    /// <summary>The Skills menu on <c>/tools</c> › Core (2026-11-30, the user's pick: who writes skills, all here): Agent skills, Skill editor, Reflection auto-run. Pinned.</summary>
    public const string SkillsMenuTitle = "Skills";

    /// <summary>The Skills menu's caption (2026-11-30): where the rest of the skills' settings are.</summary>
    public const string SkillsMenuCaption = "The rest of reflection, installing and trust: /skills";

    /// <summary>The tabs in strip order — Offered, Ask, Web, Shell, Files, UNC, Print, Camera, Screen (2026-10-04), Obsidian, SQL, MySQL, Oracle, ClaudeCLI, Docker, HA, ComfyUI, GitLib, Options, the user's order since 2026-10-03 (ClaudeCLI "Claude" until 2026-10-04); before it (Camera after Ask since 2026-10-02; Docker after UNC since 2026-10-02; Home Assistant second to last, before Options, since later on 2026-10-01, the user's ask, and Print after Claude with it; Home Assistant after Claude from 2026-09-28 and Print after it later that day; Oracle after SQL, MySQL after Oracle and UNC after MySQL since 2026-09-30): Offered, Web, Files, Shell, Ask, Claude, Obsidian, ComfyUI, SQL, Oracle, Git (native), Options — the user's order since 2026-09-27 (Ask, Git (native), Obsidian, SQL, ComfyUI, Claude before); Options last since later on 2026-09-22 (the user's ask; second, after Offered, before); alphabetical before 2026-09-21; the last ten index <see cref="SettingsMenu.ToolsTabFields"/> one down until 2026-10-09.
    /// Since then (the user's call) the five database tabs are menus on one Database tab, where SQL stood, and Print, Camera, Screen,
    /// ComfyUI and YouTube menus on one Media tab, where Print stood: Offered, Ask, Web, Shell, Files, UNC, Media, Obsidian, Database, ClaudeCLI, Docker, HA,
    /// GitLib, Options. Later on 2026-10-09 (the user's order): Offered, Ask, Web, Shell, Files, UNC, GitLib, Obsidian, ClaudeCode, Docker, HA, Database,
    /// Media, Options (<see cref="TabMenus"/>; <see cref="MenuTitles"/> keeps its order). Since 2026-10-10 (the user's pick: the strip still ran
    /// to fourteen) Files holds File, UNC, GitLib and Obsidian and Integrations ClaudeCode, Docker, Home, ComfyUI and YouTube (the last two off
    /// Media, the user's ask): Offered, Ask, Web, Shell, Files, Integrations, Database, Media, Options — the arrows walking the menus as before
    /// up to Home, then ComfyUI and YouTube, the five databases, Print, Camera, Screen. Later on 2026-10-10 (the user's ask) the Image menu
    /// after File on Files (<see cref="ImageMenuTitle"/>), and later still the ClaudeCode menu went (the Claude Code advisor tool retired, <c>/claude</c>'s
    /// rows to <c>/settings</c>' Anthropic tab), Integrations opening on Docker. Later still on 2026-10-10 (the user's ask) Ask, Web and Shell went
    /// under one Standard tab after Offered (<see cref="CoreTabTitle"/>), Options its last menu (the user's ask): Offered, Standard, Files, Integrations, Database, Media; Standard renamed Core and Media Devices later still (the user's call). Since 2026-10-11 (the user's ask) Home is
    /// the last, HomeAssistant and Shopping on it, and Integrations is Apps: Offered, Core, Files, Apps, Databases, Devices, Home. Since 2026-10-15 (the admin-tools
    /// plan) Admin after Apps holds EventLog (off Apps), Services, Tasks and Directory, and Core holds Network after Web. Since 2026-10-16 (the user's order) Core is Web, Shell, Timers, Ask, Options (Web, Shell, Clock, Timers, Ask, Help, Options since 2026-10-18),
    /// Admin Network, EventLog, Services, Tasks, Directory, and Devices Camera, Screen, Print. Since 2026-10-17 (the user's order) Obsidian is
    /// Apps' last menu, after YouTube (Files' last until then): Files File, Image, UNC, GitLib; Apps Docker, ComfyUI, YouTube, Obsidian. Since
    /// 2026-10-23 (the monitors plan) Home is HomeAssistant, Shopping, Monitors (Monitors Windows only); later that day (the user's ask)
    /// Monitors is on Devices between Screen and Print (Camera, Screen, Monitors, Print), Home back to HomeAssistant, Shopping. Since
    /// 2026-11-21 (the user's ask) Core is Web, Shell, Clock, Timers, Sessions, Ask, Help, Options; since 2026-11-30 (the user's pick) Web, Shell, Clock,
    /// Timers, Skills, Sessions, Ask, Help, Options.</summary>
    public static readonly IReadOnlyList<string> TabTitles = [OfferedTabTitle, CoreTabTitle, FilesTabTitle, AppsTabTitle, AdminTabTitle, DatabaseTabTitle, DevicesTabTitle, HomeTabTitle];

    /// <summary>
    /// The menus each tab after Offered holds, as indexes into <see cref="SettingsMenu.ToolsTabFields"/> and <see cref="MenuTitles"/> (2026-10-09):
    /// one for a plain tab, its rows the tab's; more for a group tab — <see cref="CoreTabTitle"/> (later on 2026-10-10), <see cref="FilesTabTitle"/>, <see cref="AppsTabTitle"/> (2026-10-10),
    /// <see cref="DatabaseTabTitle"/>, <see cref="DevicesTabTitle"/> and <see cref="HomeTabTitle"/> (2026-10-11) — whose menus are sub-tabs on a second strip (<see cref="ToolsMenu"/>). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<int>> TabMenus = [[1, 2, 28, 23, 34, 33, 0, 29, 20], [3, 4, 32, 5, 19], [15, 17, 18, 9], [24, 22, 25, 26, 27], [10, 11, 13, 14, 12, 31], [7, 8, 30, 6], [16, 21]];

    /// <summary>
    /// The menus whose family only Windows has (2026-10-22, the user's ask): Services and Tasks — a Mac has no Service Control Manager or
    /// Task Scheduler — and Monitors since 2026-10-23 (the CCD API and dxva2), so <c>/tools</c>, the toolbar and the help leave their menus, groups and switches out there (<see cref="MenuHere(int, bool)"/>,
    /// <see cref="ToolbarItems.IsHere(string, bool)"/>). <see cref="TabMenus"/> keeps the whole layout. Pinned.
    /// </summary>
    public static readonly IReadOnlySet<string> WindowsOnlyMenus = new HashSet<string>(StringComparer.Ordinal) { ServicesMenuTitle, TasksMenuTitle, MonitorsMenuTitle };

    /// <summary>Whether the menu titled <paramref name="title"/> shows on a system (<paramref name="windows"/>): every one on Windows, all but <see cref="WindowsOnlyMenus"/> elsewhere. Pure.</summary>
    public static bool MenuHere(string title, bool windows) => windows || !WindowsOnlyMenus.Contains(title);

    /// <summary>Whether the menu titled <paramref name="title"/> shows on this system.</summary>
    public static bool MenuHere(string title) => MenuHere(title, OperatingSystem.IsWindows());

    /// <summary>Whether menu <paramref name="menu"/> (a <see cref="MenuTitles"/> index) shows on a system. Pure.</summary>
    public static bool MenuHere(int menu, bool windows) => MenuHere(MenuTitles[menu], windows);

    /// <summary>Whether menu <paramref name="menu"/> shows on this system.</summary>
    public static bool MenuHere(int menu) => MenuHere(menu, OperatingSystem.IsWindows());

    /// <summary>
    /// The menus tab <paramref name="tab"/> (after Offered) shows on a system (2026-10-22): <see cref="TabMenus"/>' less those not
    /// <see cref="MenuHere(int, bool)"/> — Admin's Network, EventLog and Directory on a Mac. Every group keeps two or more. Pure.
    /// </summary>
    public static IReadOnlyList<int> ShownMenus(int tab, bool windows) => windows ? TabMenus[tab - 1] : TabMenus[tab - 1].Where(m => MenuHere(m, windows)).ToList();

    /// <summary>The menus tab <paramref name="tab"/> shows on this system: what <see cref="ToolsMenu"/> draws and the help lists.</summary>
    public static IReadOnlyList<int> ShownMenus(int tab) => ShownMenus(tab, OperatingSystem.IsWindows());

    /// <summary>
    /// The rows menu <paramref name="menu"/> shows on a system (2026-11-30, the shell sandboxing plan: <see cref="ShownMenus(int, bool)"/>' twin one
    /// level down): <see cref="SettingsMenu.ToolsTabFields"/>' less the shell rows with no backend there — <c>Shell police watch</c> without the
    /// watch (off Windows), the isolation rows without an isolation backend, and <c>Shell isolation read folders</c> off Windows (Seatbelt leaves
    /// reads open). The tab lists stay complete; every reader that shows, counts or numbers a menu's rows reads this. Pure.
    /// </summary>
    public static IReadOnlyList<SettingsField> ShownFields(int menu, bool windows, Shell.ShellBackends backends)
    {
        var fields = SettingsMenu.ToolsTabFields[menu];
        return fields.All(f => FieldHere(f, windows, backends)) ? fields : fields.Where(f => FieldHere(f, windows, backends)).ToList();
    }

    /// <summary>The rows menu <paramref name="menu"/> shows in the help's view of a system (<see cref="Shell.ShellBackendsExtensions"/>' <c>For</c>).</summary>
    public static IReadOnlyList<SettingsField> ShownFields(int menu, bool windows) => ShownFields(menu, windows, Shell.ShellBackends.For(windows));

    /// <summary>The rows menu <paramref name="menu"/> shows on this machine: what <see cref="ToolsMenu"/> draws.</summary>
    public static IReadOnlyList<SettingsField> ShownFields(int menu) => ShownFields(menu, OperatingSystem.IsWindows(), Shell.ShellBackends.Here);

    /// <summary>Whether <paramref name="field"/> has a row on a system with <paramref name="backends"/> (<see cref="ShownFields(int, bool, Shell.ShellBackends)"/>). Pure.</summary>
    public static bool FieldHere(SettingsField field, bool windows, Shell.ShellBackends backends) => field switch
    {
        SettingsField.ShellPoliceWatch => backends.HasFlag(Shell.ShellBackends.Watch),
        SettingsField.ShellIsolation or SettingsField.ShellIsolationNetwork => backends.HasFlag(Shell.ShellBackends.Isolation),
        SettingsField.ShellIsolationReadFolders => windows && backends.HasFlag(Shell.ShellBackends.Isolation),
        _ => true,
    };

    /// <summary>
    /// Whether menu <paramref name="menu"/>'s switch (a <see cref="MenuTitles"/> index) is on in <paramref name="saved"/> (2026-10-16, the user's
    /// ask: the strip draws a menu whose switch is off dim and italic, <see cref="MenuTab.Off"/>, so one sees what is off without opening
    /// each): its first row (<see cref="SettingsMenu.ToolsTabFields"/>) when that is a switch, read as the row draws it; Shell's
    /// <c>Shell command policy</c> on unless <c>off</c> (<see cref="Shell.CommandPolicy.TryParse"/>, not <c>Resolve</c>, so drawing logs no
    /// warning; an unknown word reads off, as <c>Resolve</c> falls back to it); null for Options (<see cref="SettingsField.ToolsDollarMention"/>
    /// is a mention's switch, not a group's) and any menu without one. Only the menu's own switch counts: not <c>LLM offer tools</c>, not a
    /// tool turned off on Offered, not "needs Windows". Pure.
    /// </summary>
    public static bool? MenuSwitchOn(int menu, AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (MenuTitles[menu] == OptionsTabTitle)
        {
            return null;
        }

        return SwitchOn(SettingsMenu.ToolsTabFields[menu][0], saved);
    }

    /// <summary>
    /// Whether switch <paramref name="field"/> is on in <paramref name="saved"/>, read as its row draws it (2026-10-25, lifted out of
    /// <see cref="MenuSwitchOn"/> for <c>neon_help</c>'s tool answers): <c>Shell command policy</c> on unless <c>off</c>, a toggle by
    /// <see cref="SettingsMenu.IsOn"/>; null for a field that is no switch. Pure.
    /// </summary>
    public static bool? SwitchOn(SettingsField field, AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (field == SettingsField.ShellCommandPolicy)
        {
            NeonSidekick.Shell.CommandPolicy.TryParse(saved.ShellCommandPolicy, out var mode);
            return mode != NeonSidekick.Shell.CommandPolicyMode.Off;
        }

        return SettingsMenu.IsToggle(field) ? SettingsMenu.IsOn(field, saved) : null;
    }

    /// <summary>Whether tab <paramref name="tab"/> (a <see cref="TabTitles"/> index) holds menus rather than rows: Core, Files, Apps, Admin, Databases, Devices and Home.</summary>
    public static bool IsGroupTab(int tab) => tab > 0 && tab < TabTitles.Count && TabMenus[tab - 1].Count > 1;

    /// <summary>The menu titled <paramref name="title"/>'s index into <see cref="MenuTitles"/>; −1 for none.</summary>
    public static int MenuIndex(string title) => MenuTitles.ToList().IndexOf(title);

    /// <summary>The tab (a <see cref="TabTitles"/> index) that holds menu <paramref name="menu"/>.</summary>
    public static int TabOfMenu(int menu)
    {
        for (int t = 0; t < TabMenus.Count; t++)
        {
            if (TabMenus[t].Contains(menu))
            {
                return t + 1;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(menu));
    }

    /// <summary>The group tab's title for a menu on a group tab (2026-10-09); null for a menu that is a tab of its own.</summary>
    public static string? GroupOf(int menu) => TabOfMenu(menu) is var tab && IsGroupTab(tab) ? TabTitles[tab] : null;

    /// <summary>The Offered tab's hint row (<c>/mcp</c>'s Tools tab too); "type = filter" since 2026-10-03 (<see cref="MenuFilter"/>). Pinned.</summary>
    public const string OfferedKeys = "Enter / Space = on or off · ←/→ tabs · " + MenuFilter.TypeAndCloseKeys;

    /// <summary>
    /// <c>/tools</c>' Offered hint since 2026-11-29 (the user's ask: a group's heading is a stop, Space switches the group, Enter opens its
    /// settings); <see cref="OfferedKeys"/> stays <c>/mcp</c>'s Tools tab's, whose headings aren't stops. One hint for the tab: a
    /// <see cref="MenuTab"/> has no per-row one. Pinned.
    /// </summary>
    public const string OfferedToolsKeys = "Space = on or off · Enter = on or off, on a heading its settings · ←/→ tabs · " + MenuFilter.TypeAndCloseKeys;

    /// <summary>Space on a heading whose switch has more than on and off (2026-11-29: Memory's <c>Memory mode</c>, Shell's policy). Pinned.</summary>
    public static string HeadingNotASwitchNotice(string label) => label + " has more than on and off; Enter opens it";

    /// <summary>Space on a heading whose group has no switch of its own (2026-11-29: Clock). Pinned.</summary>
    public static string HeadingNoSwitchNotice(string label) => label + " has no switch of its own; switch its tools one by one";

    /// <summary>
    /// Each heading row of <see cref="OfferedRows"/> under <paramref name="filter"/> with its group (2026-11-29, the headings' Space and
    /// Enter): the same walk, the off line, the gaps and the filter's skip by the same rules, so the indices agree (a test holds them in
    /// step). Pure.
    /// </summary>
    public static IReadOnlyDictionary<int, ToolGroup> HeadingGroups(ToolsFacts facts, string filter = "")
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(filter);
        var map = new Dictionary<int, ToolGroup>();
        int row = facts.ToolsEnabled ? 0 : 1;
        int shownGroups = 0;
        foreach (var group in facts.Groups)
        {
            int tools = group.Tools.Count(t => MenuFilter.Matches(filter, t.Name, t.Description));
            if (tools == 0 && filter.Length > 0)
            {
                continue;
            }

            if (shownGroups++ > 0)
            {
                row++;   // the gap
            }

            map[row] = group;
            row += 1 + tools;
        }

        return map;
    }

    /// <summary>
    /// Where switch <paramref name="field"/> lives on <c>/tools</c> (2026-11-29, Enter on an Offered heading): the tab (a <see cref="TabTitles"/>
    /// index), the menu's sub-tab on a group tab (0 on a plain one) and the field's row there, headings counted
    /// (<see cref="SettingsMenu.SectionedRows"/>); null for a field no shown menu holds (Advisors, Memory mode; Agent skills until 2026-11-30; Services and
    /// Tasks on a Mac). Pure.
    /// </summary>
    public static (int Tab, int Sub, int Row)? TabAndSubOf(SettingsField field, bool windows)
    {
        for (int m = 0; m < SettingsMenu.ToolsTabFields.Count; m++)
        {
            if (!SettingsMenu.ToolsTabFields[m].Contains(field))
            {
                continue;
            }

            int tab = TabOfMenu(m);
            var shown = ShownMenus(tab, windows);
            int sub = shown.ToList().IndexOf(m);
            if (sub < 0)
            {
                return null;
            }

            int row = SettingsMenu.SectionedRows(ShownFields(m, windows), SettingsMenu.ToolsMenuSections[m]).ToList().IndexOf(field);
            return row < 0 ? null : (tab, shown.Count > 1 ? sub : 0, row);
        }

        return null;
    }

    /// <summary>Where switch <paramref name="field"/> lives on this system's <c>/tools</c>.</summary>
    public static (int Tab, int Sub, int Row)? TabAndSubOf(SettingsField field) => TabAndSubOf(field, OperatingSystem.IsWindows());

    /// <summary>The first row of the Offered tab while the setting <c>LLM offer tools</c> is off; every row under it dim. Pinned.</summary>
    public const string OffLine = "LLM offer tools is off (/settings › Servers › Common): nothing is offered; switches here are saved and apply once it is on again.";

    /// <summary>After the Questions heading while the bottom pane is off (<c>ask_user</c> has nowhere to draw). Pinned.</summary>
    public const string NoPaneSuffix = "(off: no pane)";

    /// <summary>After the Obsidian heading while the group is not offered: the switch is off or no vault is set (2026-09-22). Pinned.</summary>
    public const string ObsidianOffSuffix = "(off: Obsidian tools is off or no Obsidian vault is set)";

    /// <summary>After the SQL heading while the group is not offered: the switch is off or no connection of <c>sql.json</c> is offered (2026-09-23; "offered" since 2026-10-01, when nothing is until ticked). Pinned.</summary>
    public const string SqlOffSuffix = "(off: SQL tools is off or no connection in sql.json is offered)";

    /// <summary>After the Oracle heading while the group is not offered: the switch is off or no connection of <c>oracle.json</c> is offered (2026-09-30). Pinned.</summary>
    public const string OracleOffSuffix = "(off: Oracle tools is off or no connection in oracle.json is offered)";

    /// <summary>After the MySQL heading while the group is not offered: the switch is off or no connection of <c>mysql.json</c> is offered (2026-09-30). Pinned.</summary>
    public const string MySqlOffSuffix = "(off: MySQL tools is off or no connection in mysql.json is offered)";

    /// <summary>After the SQLite heading while the group is not offered: the switch is off, or no database of <c>sqlite.json</c> is offered and the sandbox's files are not allowed (2026-10-04). Pinned.</summary>
    public const string SqliteOffSuffix = "(off: SQLite tools is off, or no database in sqlite.json is offered and SQLite sandbox files is off)";

    /// <summary>After the DuckDB heading while the group is not offered: SQLite's shape over <c>duckdb.json</c> (2026-10-25). Pinned.</summary>
    public const string DuckDbOffSuffix = "(off: DuckDB tools is off, or no database in duckdb.json is offered and DuckDB sandbox files is off)";

    /// <summary>After the Postgres heading while the group is not offered: the switch is off or no connection of <c>postgres.json</c> is offered (2026-10-04). Pinned.</summary>
    public const string PostgresOffSuffix = "(off: PostgreSQL tools is off or no connection in postgres.json is offered)";

    /// <summary>After the UNC heading while the group is not offered: the switch is off or no share of <c>unc.json</c> is offered (2026-09-30). Pinned.</summary>
    public const string UncOffSuffix = "(off: UNC tools is off or no share in unc.json is offered)";

    /// <summary>After the Camera heading while <c>camera_capture</c> is not offered: the switch is off, there is no camera support, or the model reads no pictures (2026-10-02). Pinned.</summary>
    public const string CameraOffSuffix = "(off: Camera tool is off, there is no camera support, or the model reads no pictures)";

    /// <summary>After the Screen heading while the screen tools are not offered: the switch is off, there is no screen capture support, or the model reads no pictures (2026-10-04). Pinned.</summary>
    public const string ScreenOffSuffix = "(off: Screen tools is off, there is no screen capture support, or the model reads no pictures)";

    /// <summary>After the ComfyUI heading while the group is not offered: the switch is off, no ComfyUI URL is set or no workflow is offered (2026-09-24). Pinned.</summary>
    public const string ComfyOffSuffix = "(off: ComfyUI tools is off, no ComfyUI URL is set or no workflow is offered)";

    /// <summary>After the Home Assistant heading while the group is not offered: the switch is off, or no URL or API key is set (2026-09-28). Pinned.</summary>
    public const string HomeAssistantOffSuffix = "(off: Home Assistant tools is off, or no Home Assistant URL or API key is set)";

    /// <summary>The name column of a tool row: <see cref="SystemPromptSummary.ToolNameWidth"/>, the plain lines' column.</summary>
    public const int NameWidth = SystemPromptSummary.ToolNameWidth;

    /// <summary>The on/off column of a tool row: <c>on</c> or <c>off</c> padded to it.</summary>
    public const int StateWidth = 5;

    /// <summary>After a group's heading while its switch is off: <c>(off: File tools is off)</c>, the shape of the Skills pane's old <c>(off: external skills disabled)</c> note. Pinned.</summary>
    public static string GroupOffSuffix(string switchLabel) => $"(off: {switchLabel} is off)";

    /// <summary>After the Memory group's heading while <c>Memory mode</c> is disabled (2026-10-04; <c>(off: Memory is off)</c> until then). Pinned.</summary>
    public const string MemoryOffSuffix = "(off: Memory mode is disabled)";

    /// <summary>The status line after a flip: <c>read_file: off</c>, the <see cref="SettingsMenu.SavedNotice"/> shape. Pinned.</summary>
    public static string FlippedNotice(string tool, bool on) => $"{tool}: {State(on)}";

    /// <summary>
    /// A group's tools switched together (2026-11-29, the review of 48472034's #58: /usage's Off row): <c>Files: 6 tools on</c>, shaped like
    /// <see cref="FlippedNotice"/>.
    /// </summary>
    public static string GroupFlippedNotice(string group, int count, bool on) =>
        $"{group}: {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(count == 1 ? "tool" : "tools")} {State(on)}";

    /// <summary>A flip of a tool a private conversation withholds (2026-11-26): <c>save_memory: not offered in a private conversation (…)</c>, nothing changed.</summary>
    public static string WithheldNotice(string tool) => $"{tool}: {PrivateText.ToolsNote}";

    /// <summary>The saved word for a tool's state.</summary>
    public static string State(bool on) => on ? "on" : "off";

    /// <summary>
    /// The state column of a tool under an off group (2026-10-04, the UI review: such a row read <c>on</c> while nothing of the group was
    /// offered): <c>(on)</c> for a tool that is on here but waits on its group, <c>off</c> as ever. Pinned.
    /// </summary>
    public static string GroupOffState(bool on) => on ? "(on)" : "off";

    /// <summary>A group's switch off: <c>Camera tool is off</c> (2026-10-04, <see cref="ToolGroup.OffReason"/>). Pinned.</summary>
    public static string SwitchOffReason(SettingsField field) => SettingsMenu.FieldName(field) + " is off";

    /// <summary>The other single reasons an off group gives on its heading (2026-10-04, <see cref="ToolGroup.OffReason"/>). Pinned.</summary>
    public const string NoCameraReason = "there is no camera support";
    public const string NoScreenReason = "there is no screen capture support";
    public const string NoPaneReason = "no pane";

    /// <summary>The Monitors group's reason while there is no monitor system (2026-10-23): a Mac, another OS, a test without one. Pinned.</summary>
    public const string NoMonitorReason = "monitor control needs Windows";
    public const string BlindReason = "the model reads no pictures";
    public const string NoVaultReason = "no Obsidian vault is set";

    /// <summary>Why the shell group is off with its policy on (2026-11-30, the shell sandboxing plan): <c>Shell isolation</c> on with no backend here. Pinned.</summary>
    public const string ShellIsolationUnavailableReason = "Shell isolation is on and isn't available on this system";
    public const string NoComfyUrlReason = "no ComfyUI URL is set";
    public const string NoWorkflowReason = "no workflow is offered";
    public const string NoHomeAssistantReason = "no Home Assistant URL or API key is set";

    /// <summary>
    /// A group whose tools this system cannot run (2026-10-06, the macOS build: UNC, Docker, printing on a Mac). Since 2026-10-11 a
    /// Mac runs all three, so only a system that is neither shows it, and it says so (the user's ask). Pinned.
    /// </summary>
    public const string NeedsWindowsReason = "it needs Windows or a Mac";

    /// <summary>
    /// Why the event-log group is not offered off Windows (2026-10-15). "it needs Windows" until later that day: no message tells a Mac
    /// user that something needs Windows (2026-10-11, the user's ask), so it says what is missing here instead. Pinned.
    /// </summary>
    public const string NoEventLogsReason = "there are no event logs to read here";

    /// <summary>No readwrite computer names a <c>control</c> pattern (2026-10-23, L8). Pinned.</summary>
    public const string NoControlReason = "no readwrite computer names a service or task it may change (its control list is empty)";

    /// <summary>Why a family's changes are not offered (2026-10-15, the admin-tools plan's item 30). Pinned.</summary>
    public const string NoReadWriteComputerReason = "no offered computer has \"access\": \"readwrite\"";

    public const string NoActionAllowedReason = "every readwrite computer's \"controlActions\" is empty";

    public const string NoStartTypeAllowedReason = "no readwrite computer allows start_type";

    /// <summary>Why <c>net_ping</c> and <c>net_trace</c> are not offered (2026-10-15). Pinned.</summary>
    public const string NoPingReason = "there is no way to send a ping here";

    public const string NoTraceReason = "route tracing is not available here";

    /// <summary>The YouTube group off with its switch on (2026-10-05): no key to search with and no video window to play in.</summary>
    public const string NoYouTubeReason = "no YouTube API key is set and there is no video window";
    public const string NoSqliteDatabaseReason = "no database in sqlite.json is offered and SQLite sandbox files is off";

    /// <summary>The DuckDB group off with its switch on (2026-10-25): nothing to open. Pinned.</summary>
    public const string NoDuckDbDatabaseReason = "no database in duckdb.json is offered and DuckDB sandbox files is off";

    /// <summary>A connections file that offers nothing: <c>no connection in sql.json is offered</c>. Pinned.</summary>
    public static string NoneOfferedReason(string what, string file) => $"no {what} in {file} is offered";

    /// <summary>The saved list as a set, ordinal: what <c>PrepareTurn</c> and the summaries test against.</summary>
    public static IReadOnlySet<string> DisabledSet(IReadOnlyList<string> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return saved.Count == 0 ? Empty : new HashSet<string>(saved, StringComparer.Ordinal);
    }

    private static readonly IReadOnlySet<string> Empty = new HashSet<string>(0, StringComparer.Ordinal);

    /// <summary>
    /// The saved list with every one of <paramref name="tools"/> added (<paramref name="off"/>) or removed (2026-11-28, the /usage Context
    /// tab's Off row: a group whose tools are all switched off by name comes back whole, and goes again). Sorted ordinal, no duplicates.
    /// </summary>
    public static List<string> SetAll(IReadOnlyList<string> saved, IEnumerable<string> tools, bool off)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(tools);
        var set = new HashSet<string>(saved, StringComparer.Ordinal);
        foreach (string tool in tools)
        {
            if (off)
            {
                set.Add(tool);
            }
            else
            {
                set.Remove(tool);
            }
        }

        var list = set.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>
    /// The saved list with <paramref name="tool"/> flipped: added when absent (off now), removed when
    /// present (on again). Sorted ordinal, no duplicates — a hand-edited file's doubles go at the first flip.
    /// </summary>
    public static List<string> Flip(IReadOnlyList<string> saved, string tool)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(tool);
        var set = new HashSet<string>(saved, StringComparer.Ordinal);
        if (!set.Remove(tool))
        {
            set.Add(tool);
        }

        var list = set.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>
    /// The saved list with <paramref name="tool"/> set off or on (2026-11-30, the Skill editor row): added when <paramref name="off"/>, removed when not,
    /// whatever it was; sorted ordinal, no duplicates, as <see cref="Flip"/> keeps it. A setter, so writing the state a row already has changes nothing.
    /// </summary>
    public static List<string> SetOff(IReadOnlyList<string> saved, string tool, bool off)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(tool);
        var set = new HashSet<string>(saved, StringComparer.Ordinal);
        if (off)
        {
            set.Add(tool);
        }
        else
        {
            set.Remove(tool);
        }

        var list = set.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>Whether <paramref name="tool"/> is on in <paramref name="facts"/> (not in the saved list; its group's switch is another matter).</summary>
    public static bool IsOn(ToolsFacts facts, string tool)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return !facts.Disabled.Contains(tool);
    }

    /// <summary>
    /// Whether the Offered tab offers no tool at all (2026-10-16, the user's ask: the toolbar's 🛠️ on the off slab): <c>LLM offer tools</c>
    /// off, or no tool in any group both offered by it (<see cref="ToolGroup.Offers"/>) and on (<see cref="IsOn"/>) — <see cref="OfferedRows"/>'
    /// own test of a lit, ticked row, so the slab and the tab never disagree. The MCP servers' tools live on <c>/mcp</c> and don't count. Pure.
    /// </summary>
    public static bool NoneOffered(ToolsFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return !facts.ToolsEnabled || !facts.Groups.Any(g => g.Tools.Any(t => g.Offers(t.Name) && IsOn(facts, t.Name)));
    }

    /// <summary>
    /// What follows a group's heading: nothing while the group is offered or the whole list is off
    /// (<see cref="OffLine"/> says it once); <see cref="NoPaneSuffix"/> for the Questions group with no
    /// pane; else <see cref="GroupOffSuffix"/> with the group's switch label (<c>File tools</c>).
    /// </summary>
    public static string HeadingSuffix(ToolGroup group, bool toolsEnabled)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (group.Offered || !toolsEnabled)
        {
            return "";
        }

        if (group.Note == SystemPromptSummary.NotOffered(SystemPromptSummary.NoPaneSuffix))
        {
            return NoPaneSuffix;
        }

        if (group.OffReason is { } reason)
        {
            // The one reason that holds (2026-10-04), when the screen could tell which.
            return "(off: " + reason + ")";
        }

        if (group.Switch == SettingsField.ObsidianTools)
        {
            // Two things keep the vault group off (2026-09-22): the switch, or no vault set — the switch alone would mislead.
            return ObsidianOffSuffix;
        }

        if (group.Switch == SettingsField.ComfyTools)
        {
            // The SQL shape (2026-09-24): the switch, the server or the workflows.
            return ComfyOffSuffix;
        }

        if (group.Switch == SettingsField.HomeAssistantTools)
        {
            // The SQL shape (2026-09-28): the switch, the URL or the token.
            return HomeAssistantOffSuffix;
        }

        if (group.Switch == SettingsField.SqlTools)
        {
            // The vault's two-reason shape (2026-09-23): the switch, or no connection defined.
            return SqlOffSuffix;
        }

        if (group.Switch == SettingsField.OracleTools)
        {
            // The SQL shape (2026-09-30): the switch, or no connection defined.
            return OracleOffSuffix;
        }

        if (group.Switch == SettingsField.MySqlTools)
        {
            // The SQL shape (2026-09-30): the switch, or no connection defined.
            return MySqlOffSuffix;
        }

        if (group.Switch == SettingsField.PostgresTools)
        {
            // The SQL shape (2026-10-04).
            return PostgresOffSuffix;
        }

        if (group.Switch == SettingsField.SqliteTools)
        {
            // The SQL shape (2026-10-04): the switch, or nothing to open.
            return SqliteOffSuffix;
        }

        if (group.Switch == SettingsField.DuckDbTools)
        {
            // SQLite's shape (2026-10-25).
            return DuckDbOffSuffix;
        }

        if (group.Switch == SettingsField.UncTools)
        {
            // The SQL shape (2026-09-30): the switch, or no share defined.
            return UncOffSuffix;
        }

        if (group.Switch == SettingsField.CameraTools)
        {
            // The SQL shape (2026-10-02): the switch, no camera layer here, or a model that cannot see.
            return CameraOffSuffix;
        }

        if (group.Switch == SettingsField.ScreenTools)
        {
            // The camera's shape (2026-10-04).
            return ScreenOffSuffix;
        }

        if (group.Switch == SettingsField.MemoryMode)
        {
            // A picker, not a switch (2026-10-04): the group is off only when the mode is disabled.
            return MemoryOffSuffix;
        }

        return group.Switch is { } field ? GroupOffSuffix(SettingsMenu.FieldName(field)) : "";
    }

    /// <summary>
    /// The Offered tab as menu rows: <see cref="OffLine"/> dim first while <c>LLM offer tools</c> is off;
    /// then per group an empty row (a gap, the first group none — 2026-10-03, the user's call) and its heading — a
    /// <see cref="SectionRule"/> of its label, its count (<c>15</c>, <c>13 of 15</c>) and <see cref="HeadingSuffix"/>
    /// without its brackets (<see cref="Bare"/>), the label never dimmed whether the group is offered or not (later on
    /// 2026-09-20, the user's call) — and a row per tool — the name in the label colour
    /// padded to <see cref="NameWidth"/>, <c>on</c> / <c>off</c> padded to <see cref="StateWidth"/>, the
    /// description dim with the tool's note after it when it has one — the whole row dim while the
    /// turn would not offer it (the group off, the list off, or a note). The tool's name beside every
    /// tool row, null beside a heading, a gap and the off line; <c>Heading</c> true beside a heading alone
    /// (<see cref="HeadingRows"/>, the pane's <see cref="MenuTab.Headings"/>). Under a <paramref name="filter"/> (2026-10-03, the
    /// user's ask, <see cref="MenuFilter"/>) only the tools whose name or description holds it, a group with none left out with its
    /// heading and gap, the heading's count still the whole group's; <see cref="MenuFilter.NoMatchRow"/> alone when none is left.
    /// </summary>
    public static IReadOnlyList<(string Markup, string? Tool, bool Heading)> OfferedRows(ToolsFacts facts, string filter = "")
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(filter);
        var rows = new List<(string, string?, bool)>(64);
        if (!facts.ToolsEnabled)
        {
            rows.Add((Theme.DimMarkup(OffLine), null, false));
        }

        int shownGroups = 0;
        foreach (var group in facts.Groups)
        {
            var tools = group.Tools.Where(t => MenuFilter.Matches(filter, t.Name, t.Description)).ToList();
            if (tools.Count == 0 && filter.Length > 0)
            {
                continue;
            }

            if (shownGroups++ > 0)
            {
                rows.Add(("", null, false));
            }

            rows.Add((SectionRule.Markup(group.Label, group.Count, Bare(HeadingSuffix(group, facts.ToolsEnabled))), null, true));
            foreach (var tool in tools)
            {
                bool on = IsOn(facts, tool.Name);
                string note = group.ToolNotes.TryGetValue(tool.Name, out var why) ? "  " + why : "";
                bool offered = facts.ToolsEnabled && group.Offers(tool.Name);
                string row = offered
                    ? Styled(Theme.AccentSecondary, tool.Name.PadRight(NameWidth)) + Theme.ColorMarkup(Theme.Ink, State(on).PadRight(StateWidth)) + Theme.DimMarkup(tool.Description)
                    : Theme.DimMarkup(tool.Name.PadRight(NameWidth) + (group.Offered || !facts.ToolsEnabled ? State(on) : GroupOffState(on)).PadRight(StateWidth) + tool.Description + note);
                rows.Add((row, tool.Name, false));
            }
        }

        if (shownGroups == 0 && filter.Length > 0)
        {
            rows.Add((MenuFilter.NoMatchRow(filter), null, false));
        }

        return rows;
    }

    /// <summary>
    /// What the Offered tab says under the list for the cursor's tool (2026-10-05, the user's ask: the footer band stood blank
    /// there, while every row cuts its description at the pane's edge): the whole description, word-wrapped, and on a last line
    /// of its own why the turn does not offer it — the tool's own note, else its group's while the group is off. Null for a name
    /// no group holds. Plain text, as <see cref="SettingsMenu.FieldFooter(SettingsField)"/>'s. Pure.
    /// </summary>
    public static MenuFooter? ToolFooter(ToolsFacts facts, string tool)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(tool);
        foreach (var group in facts.Groups)
        {
            if (group.Tools.FirstOrDefault(t => string.Equals(t.Name, tool, StringComparison.Ordinal)) is not { } found)
            {
                continue;
            }

            string? why = group.ToolNotes.TryGetValue(tool, out var note) ? note
                : !group.Offered && group.Note.Length > 0 ? group.Note
                : null;
            return new MenuFooter(found.Description, why);
        }

        return null;
    }

    /// <summary>The tool rows of <paramref name="rows"/> (those that name a tool), for the filter's count.</summary>
    public static int ToolCount(IReadOnlyList<(string Markup, string? Tool, bool Heading)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Count(r => r.Tool is not null);
    }

    /// <summary>The indices of the heading rows of <paramref name="rows"/>: the pane's <see cref="MenuTab.Headings"/>.</summary>
    public static IReadOnlySet<int> HeadingRows(IReadOnlyList<(string Markup, string? Tool, bool Heading)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var headings = new HashSet<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Heading)
            {
                headings.Add(i);
            }
        }

        return headings;
    }

    /// <summary>A heading suffix without the one pair of brackets around it, for the rule (<c>(off: File tools is off)</c> → <c>off: File tools is off</c>); anything else as it is. Pure.</summary>
    public static string Bare(string suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        return suffix.Length >= 2 && suffix[0] == '(' && suffix[^1] == ')' ? suffix[1..^1] : suffix;
    }

    /// <summary>The first tool row of <paramref name="rows"/> (the cursor's opening place, past the first heading); 0 when there is none.</summary>
    public static int FirstToolRow(IReadOnlyList<(string Markup, string? Tool, bool Heading)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Tool is not null)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>The Offered tab as plain lines: <see cref="OffLine"/> first while the list is off, each group's title (the name, its suffix or note) then <c>name  on/off  description — note</c>.</summary>
    public static IEnumerable<string> OfferedLines(ToolsFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!facts.ToolsEnabled)
        {
            yield return OffLine;
        }

        foreach (var group in facts.Groups)
        {
            string suffix = HeadingSuffix(group, facts.ToolsEnabled);
            yield return suffix.Length > 0 ? group.Name + " " + suffix : group.Name;
            foreach (var tool in group.Tools)
            {
                string note = group.ToolNotes.TryGetValue(tool.Name, out var why) ? " — " + why : "";
                yield return "  " + tool.Name.PadRight(NameWidth) + (group.Offered || !facts.ToolsEnabled ? State(IsOn(facts, tool.Name)) : GroupOffState(IsOn(facts, tool.Name))).PadRight(StateWidth) + tool.Description + note;
            }
        }
    }

    private static string Styled(Style style, string text) => $"[{style.ToMarkup()}]{Markup.Escape(text)}[/]";
}
