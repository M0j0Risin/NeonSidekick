using NeonSidekick.App;
using NeonSidekick.Mcp;
using NeonSidekick.Settings;

namespace NeonSidekick.Help;

/// <summary>A pane <c>neon_help</c> knows: the command that opens it, what it is for, and its tab strip in order.</summary>
public sealed record HelpPane(string Command, string Summary, IReadOnlyList<string> Tabs);

/// <summary>
/// Where a settings row lives: the pane's command, the tab's title and the row's label (<see cref="SettingsMenu.FieldName"/>);
/// on a group tab — <c>/tools</c>' Media and Database (2026-10-09), Files and Integrations, <c>/settings</c>' Client, Local, Frontier and Agents (2026-12-06; Client, Servers and Voice from 2026-10-10; Botchat a plain tab since 2026-12-07) — the menu on the tab that holds it too, null elsewhere.
/// </summary>
public sealed record HelpRow(SettingsField Field, string Pane, string Tab, string Label, string? Menu = null)
{
    /// <summary><c>/tools › Devices › Camera › Watch interval (s)</c> (<c>/tools › Camera › …</c> until 2026-10-09; Media for Devices until later on 2026-10-10). Pinned.</summary>
    public string Path => Pane + HelpText.PathSeparator + Place + HelpText.PathSeparator + Label;

    /// <summary>The tab, and the menu on it when there is one: <c>Devices › Camera</c>.</summary>
    public string Place => Menu is null ? Tab : Tab + HelpText.PathSeparator + Menu;
}

/// <summary>
/// Where every setting lives and what it starts as, for <c>neon_help</c> (2026-10-02): worked out from the menus' own lists —
/// <see cref="SettingsMenu.TabFields"/> under <see cref="SettingsMenu.TabTitles"/>, <see cref="SettingsMenu.ToolsTabFields"/>
/// under <see cref="ToolsText.TabTitles"/> one down, <see cref="SettingsMenu.SkillsTabFields"/> under
/// <see cref="SkillsMenu.SettingsTabTitles"/>, <see cref="SettingsMenu.McpTabFields"/> as <c>/mcp</c>' Options — so a row
/// moved to another tab is found there with nothing written here. The four lists are every <see cref="SettingsField"/> once
/// (pinned by the settings tests), so every field has one row. <c>/tools</c>' lists are menus since 2026-10-09, placed on the strip by
/// <see cref="ToolsText.TabMenus"/>: a menu on a group tab (Devices, Databases…) names the tab and itself (<see cref="HelpRow.Menu"/>).
/// </summary>
internal static class HelpLocation
{
    /// <summary>
    /// What an empty working directory stands for in a default (<see cref="Default"/>): the profile's own folder is not
    /// known to the manual, and a made-up path would read as a real one.
    /// </summary>
    private const string ProfilePlaceholder = @"C:\neon-help\profiles\neon";

    private static readonly Lazy<IReadOnlyList<HelpRow>> s_rows = new(() => RowsFor(OperatingSystem.IsWindows()));

    /// <summary>The four panes with settings rows, in the toolbar's order, each with its whole tab strip.</summary>
    public static readonly IReadOnlyList<HelpPane> Panes =
    [
        new("/settings", HelpText.SettingsPaneSummary, SettingsMenu.StripTitles),
        new("/tools", HelpText.ToolsPaneSummary, ToolsText.TabTitles),
        new("/skills", HelpText.SkillsPaneSummary, [SkillsText.OfferedTabTitle, SkillsText.ReflectionTabTitle, SkillsText.OptionsTabTitle]),
        new("/mcp", HelpText.McpPaneSummary, McpText.TabTitles),
    ];

    /// <summary>
    /// Every settings row this system shows, pane by pane and tab by tab in strip order: <see cref="RowsFor"/> here. On a Mac the
    /// Windows-only menus' rows are left out (2026-10-22, the user's ask), and with them <c>neon_help</c>'s answers, its search and
    /// <c>/settings</c>' search and changed page.
    /// </summary>
    public static IReadOnlyList<HelpRow> Rows => s_rows.Value;

    /// <summary>The row <paramref name="field"/> is on.</summary>
    public static HelpRow Of(SettingsField field) => Rows.First(r => r.Field == field);

    private static readonly Lazy<IReadOnlyList<HelpRow>> s_otherRows = new(() => RowsFor(!OperatingSystem.IsWindows()));

    /// <summary>
    /// The row <paramref name="field"/> is on in a system's panes (2026-10-25, <c>neon_help</c>'s tool answers built for either system in the
    /// tests); null when that system leaves the row out (a Windows-only menu's on a Mac).
    /// </summary>
    public static HelpRow? Of(SettingsField field, bool windows) =>
        (windows == OperatingSystem.IsWindows() ? Rows : s_otherRows.Value).FirstOrDefault(r => r.Field == field);

    /// <summary>The rows of one tab, in the order the tab shows them (a group tab's, every menu's in turn).</summary>
    public static IReadOnlyList<HelpRow> OnTab(string pane, string tab) =>
        Rows.Where(r => string.Equals(r.Pane, pane, StringComparison.Ordinal) && string.Equals(r.Tab, tab, StringComparison.Ordinal)).ToList();

    /// <summary>The menus on a pane's group tabs, each with its tab (2026-10-09): <c>/tools</c>' Core, Files, Apps, Admin, Databases, Devices and Home, <c>/settings</c>' Client, Local, Frontier and Agents (2026-12-06; Client, Servers and Voice from 2026-10-10); Botchat, a plain tab since 2026-12-07, has none.</summary>
    public static IReadOnlyList<(string Tab, string Menu)> Menus(string pane) =>
        Rows.Where(r => string.Equals(r.Pane, pane, StringComparison.Ordinal) && r.Menu is not null).Select(r => (r.Tab, r.Menu!)).Distinct().ToList();

    /// <summary>The rows of one menu on a group tab, in its order.</summary>
    public static IReadOnlyList<HelpRow> InMenu(string pane, string menu) =>
        Rows.Where(r => string.Equals(r.Pane, pane, StringComparison.Ordinal) && string.Equals(r.Menu, menu, StringComparison.Ordinal)).ToList();

    /// <summary>
    /// The names rows wore before 2026-12-18 (the user's ask: under the Web UI tab's <i>Page</i> the word "controls" says nothing), so someone who
    /// remembers one, or a model that read it in an older conversation, still finds the row in <c>neon_help</c> and in <c>/settings</c>' search.
    /// </summary>
    private static readonly IReadOnlyDictionary<SettingsField, IReadOnlyList<string>> s_oldNames = new Dictionary<SettingsField, IReadOnlyList<string>>
    {
        // /catalog's row (2026-12-23, the user's ask).
        [SettingsField.EmbeddedModels] = ["Embedded models"],

        // Its unit went into the value, and "Max images" alone is another row's (2026-12-20).
        [SettingsField.LlmPictureMegabytes] = ["Max images (MB)"],
        [SettingsField.WebUiChatControls] = ["Chat controls"],
        [SettingsField.WebUiVoice] = ["Voice controls"],
        [SettingsField.WebUiHomeControls] = ["Home controls"],
        [SettingsField.WebUiShoppingControls] = ["Shopping controls"],
        [SettingsField.WebUiYouTubeControls] = ["Video controls"],
        [SettingsField.WebUiBotCheckControl] = ["Bot check control"],
        [SettingsField.WebUiProfileTheme] = ["Profile theme"],
        [SettingsField.WebUiConnectionDetails] = ["Connection details"],
        [SettingsField.WebUiSignInMode] = ["Sign in mode"],
        [SettingsField.WebBrowserBotcheckWindow] = ["Browser botcheck window"],
        // Local › Endpoints, and Common's (2026-12-18, the user's asks); Sampling's two renamed again when the tab took their word (2026-12-30, the user's picks)
        [SettingsField.LlmServers] = ["LLM servers"],
        [SettingsField.LlmPreserveThinking] = ["LLM preserve thinking"],
        [SettingsField.LlmSampling] = ["Sampling", "LLM sampling"],
        [SettingsField.LlmSamplingCards] = ["Sampling cards", "LLM sampling cards"],
        // Client › Mentions (2026-12-28, the user's ask)
        [SettingsField.FileMentionFolderMode] = ["@-mention folder mode"],
        [SettingsField.SkillHashMention] = ["#-mention enabled"],
        [SettingsField.ToolsDollarMention] = ["$-mention enabled"],
        [SettingsField.DatabasePercentMention] = ["%-mention enabled"],   // one row for "SQL %-mention enabled" and the five others (2026-12-29)
        [SettingsField.UncCaretMention] = ["UNC *-mention enabled"],
        [SettingsField.ComfyStarMention] = ["^-mention enabled"],
    };

    /// <summary>The names <paramref name="field"/> wore before its own, the newest first (one each until 2026-12-30); none for a row that kept its own.</summary>
    public static IReadOnlyList<string> OldNames(SettingsField field) => s_oldNames.GetValueOrDefault(field) ?? [];

    /// <summary>
    /// Whether <paramref name="field"/>'s name is a plain word only its tab explains (2026-12-18): <i>WebUI › Video</i> is never the one answer to a bare
    /// "video", which would hide the tools, the bars and the settings named for it (<i>TTS voice</i> for "voice"). "Web UI video" and its old name are.
    /// The Mentions rows are too (2026-12-28): their signs are let go in a search, so <i>% databases</i> would be the one answer to "databases".
    /// </summary>
    public static bool IsPlainWord(SettingsField field) => field is SettingsField.WebUiChatControls or SettingsField.WebUiVoice or SettingsField.WebUiHomeControls
        or SettingsField.WebUiShoppingControls or SettingsField.WebUiYouTubeControls or SettingsField.WebUiBotCheckControl or SettingsField.WebUiProfileTheme
        || (field != SettingsField.FileMentionFolderMode && SettingsMenu.TabFields[(int)SettingsTab.Mentions].Contains(field));

    /// <summary>The tab the rows of Local › Endpoints and Sampling (Common then) were on until 2026-12-18, still found by its name (2026-12-19).</summary>
    private const string OldLocalTab = "Self-hosted";

    /// <summary>
    /// The tabs <paramref name="field"/>'s row was on before it moved or the tab was renamed, the newest first, so a search by an old word still finds it: Self-hosted's four
    /// (2026-12-18), three of them on Common after it until 2026-12-30; since 2026-12-28 (the user's picks) <c>/tools</c> › Core › Options' folds and diffs, the mentions that were on a tab their old name
    /// doesn't say, and "Chat" for the rest of the Interface tab; "Web UI" for the WebUI tab's (2026-12-29), a search going by whole words. None for a row that stayed.
    /// </summary>
    public static IReadOnlyList<string> OldTabs(SettingsField field) => field switch
    {
        SettingsField.LlmServers => [OldLocalTab],
        SettingsField.LlmPreserveThinking or SettingsField.LlmSampling or SettingsField.LlmSamplingCards => ["Common", OldLocalTab],
        SettingsField.ToolCollapseCount or SettingsField.CodeCollapseCount or SettingsField.ShowFileDiffs or SettingsField.DiffMaxLines or SettingsField.DiffCollapseCount
            or SettingsField.ToolsDollarMention or SettingsField.SkillHashMention => ["Options"],
        SettingsField.FileMentionFolderMode => ["File"],
        SettingsField.ComfyStarMention => ["ComfyUI"],
        _ when SettingsMenu.TabFields[(int)SettingsTab.WebUi].Contains(field) => ["Web UI"],
        _ => SettingsMenu.TabFields[(int)SettingsTab.Interface].Contains(field) ? ["Chat"] : [],
    };

    /// <summary>What a search reads as the row's name: its label, its place, its old names and its old tabs'.</summary>
    public static string SearchName(HelpRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return string.Join(" ", [row.Label, row.Place, .. OldNames(row.Field), .. OldTabs(row.Field)]);
    }

    /// <summary>The length a tie between rows goes by, the shorter first: the newest old name's where there is one, so a plain word doesn't jump ahead of the rows it is in.</summary>
    public static int NameLength(HelpRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (OldNames(row.Field).FirstOrDefault() ?? row.Label).Length;
    }

    /// <summary>
    /// The row's value in a fresh profile, as the menu shows it (<see cref="SettingsMenu.FieldValue(SettingsField, AppSettingsData, string)"/>
    /// over a new <see cref="AppSettingsData"/>): never this profile's, which the manual does not read (the user's call, 2026-10-02).
    /// The profile row's value is the root pointer's, not the profile's, so it reads <see cref="Profiles.DefaultName"/>; a value the
    /// menu shows as nothing reads <see cref="HelpText.EmptyDefault"/>.
    /// </summary>
    public static string Default(SettingsField field) => field switch
    {
        SettingsField.WorkingDirectory => HelpText.WorkingDirectoryDefault,
        SettingsField.Profile => Profiles.DefaultName,
        _ when SettingsMenu.ShownOnly(field) => HelpText.ShownOnlyDefault,   // 2026-12-04: no setting behind the row
        _ => SettingsMenu.FieldValue(field, new AppSettingsData(), ProfilePlaceholder) is { Length: > 0 } value ? value : HelpText.EmptyDefault,
    };

    /// <summary>
    /// The rows a system shows (2026-10-22): on Windows every <see cref="SettingsField"/> once (pinned); elsewhere <c>/tools</c>' group tabs
    /// hold only <see cref="ToolsText.ShownMenus(int, bool)"/>, so the Services and Tasks menus' rows are not there. Pure.
    /// </summary>
    public static IReadOnlyList<HelpRow> RowsFor(bool windows)
    {
        var rows = new List<HelpRow>(256);
        for (int s = 0; s < SettingsMenu.StripTitles.Count; s++)
        {
            // A group's tabs (2026-10-10: Client, Servers and Voice; Client, Local, Frontier and Agents since 2026-12-06) name their tab as the menu on it, /tools' groups' shape;
            // a plain tab would name none (Botchat from 2026-12-07 until 2026-12-12, under Agents since: /settings › Agents › Botchat › Botchat camera).
            var held = SettingsMenu.StripTabs[s];
            foreach (var tab in held)
            {
                string? menu = held.Count > 1 ? SettingsMenu.TabTitles[(int)tab] : null;
                rows.AddRange(SettingsMenu.TabFields[(int)tab].Select(field => new HelpRow(field, "/settings", SettingsMenu.StripTitles[s], SettingsMenu.FieldName(field), menu)));
            }
        }

        for (int t = 1; t < ToolsText.TabTitles.Count; t++)
        {
            // A plain tab is its menu; a group tab's rows name their menu too (2026-10-09).
            var menus = ToolsText.ShownMenus(t, windows);
            foreach (int m in menus)
            {
                string? menu = menus.Count > 1 ? ToolsText.MenuTitles[m] : null;
                rows.AddRange(ToolsText.ShownFields(m, windows).Select(field => new HelpRow(field, "/tools", ToolsText.TabTitles[t], SettingsMenu.FieldName(field), menu)));
            }
        }

        Add(rows, "/skills", SkillsMenu.SettingsTabTitles, SettingsMenu.SkillsTabFields);
        Add(rows, "/mcp", [McpText.OptionsTabTitle], SettingsMenu.McpTabFields);
        Add(rows, "/commands", [CustomCommands.CustomCommandText.OptionsTabTitle], SettingsMenu.CommandsTabFields);
        return rows;
    }

    private static void Add(List<HelpRow> rows, string pane, IReadOnlyList<string> titles, IReadOnlyList<IReadOnlyList<SettingsField>> tabs)
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            foreach (var field in tabs[i])
            {
                rows.Add(new HelpRow(field, pane, titles[i], SettingsMenu.FieldName(field)));
            }
        }
    }
}
