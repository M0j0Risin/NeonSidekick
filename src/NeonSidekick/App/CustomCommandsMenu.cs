using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>What a <c>/commands</c> pane row is.</summary>
internal enum CommandsRowKind
{
    /// <summary><c>+ New command…</c>, the first row: a name, a scope, the template in the editor.</summary>
    New,

    /// <summary>
    /// <c>🪄 New with the model…</c> (2026-12-13), under <see cref="New"/> while <c>command_editor</c> is offered: the input line gets a prompt to
    /// finish, unsent.
    /// </summary>
    NewWithModel,

    /// <summary>A command that runs.</summary>
    Command,

    /// <summary>A file a built-in or the profile's command hides.</summary>
    Shadow,

    /// <summary>A file the scan skipped.</summary>
    Problem,

    /// <summary>A heading, a gap, the empty list's line, the no-match line: no act.</summary>
    Other,
}

/// <summary>One row of the pane: its markup and what it is.</summary>
internal sealed record CommandsRow(string Markup, CommandsRowKind Kind, CustomCommand? Command = null, CustomCommandShadow? Shadow = null, CustomCommandProblem? Problem = null, bool Heading = false);

/// <summary>
/// <c>/commands</c> (2026-10-30, the custom commands plan; the <see cref="SkillsMenu"/> shape): one tab, Commands, with sub-tabs all · profile ·
/// global (every visit on the first), the typed filter on each; profile alone while <c>Global commands</c> is off (2026-12-05). Rows: <c>+ New command…</c> first (the filter never hides it, the count leaves it out,
/// a filter that keeps nothing puts the no-match row under it), a gap and a counted Commands heading (2026-12-08), a row per command
/// (<c>/name  hint  description</c>, the scope on all), then a
/// Shadowed and a Skipped block, each heading shown only over a row the filter keeps. The band under the list: the file's path and the body's
/// first lines, cleaned the diff view's way (a tab four cells, a control character <c>·</c>) and escaped by the pane.
/// <para>Enter on a command: use (the word on the draft line, the pane closed), view (since 2026-12-08: the file rendered or as source in the info
/// pane, the page again after), move (the other scope first, then the other profiles), copy (to another profile), rename, edit, arguments (since
/// 2026-12-12: the argument editor, <c>CustomCommandsMenu.Arguments.cs</c>), delete, each with what it does dim beside it (2026-12-08). A Shadowed
/// row: view, rename, edit, arguments, delete, and move to another profile for a global one the profile's hides; a Skipped row: view, edit, delete. Acts run under a reply too: no turn reads the files. No pane: <see cref="CustomCommandText.Lines"/>.</para>
/// <para>Since 2026-11-29 (the user's ask, <c>/skills</c>' shape) an Options tab follows, <see cref="SettingsMenu.CommandsTabFields"/> through the
/// settings menu's seams: <c>Global commands</c>. Off, the global sub-tab, the move to global and the scope question go.</para>
/// </summary>
internal sealed partial class CustomCommandsMenu
{
    /// <summary>The list's hint (≤119 cells). Pinned.</summary>
    public const string Keys = "Enter = actions · ←/→ = tabs · " + MenuFilter.TypeAndCloseKeys;   // the acts named one by one until 2026-12-20: a command's page lists them

    /// <summary>
    /// The scopes the sub-tabs show, in order, null for all (2026-12-05, the user's ask): all, profile and global, or profile alone while
    /// <c>Global commands</c> is off, where all would list exactly what profile lists. <c>/skills</c> keeps the same rule: all only while two
    /// or more scopes have a sub-tab.
    /// </summary>
    public static IReadOnlyList<CustomCommandScope?> ScopesFor(bool globalOn) => globalOn ? [null, CustomCommandScope.Profile, CustomCommandScope.Global] : [CustomCommandScope.Profile];

    /// <summary>The sub-tabs' titles for <see cref="ScopesFor"/> (2026-11-29; profile alone with global off since 2026-12-05).</summary>
    public static IReadOnlyList<string> SubTitlesFor(bool globalOn) =>
        [.. ScopesFor(globalOn).Select(s => s is { } scope ? SkillsText.Capital(CustomCommandText.ScopeName(scope)) : SkillsText.AllSubTitle)];

    /// <summary>The Options tab's index (2026-11-29), after Commands.</summary>
    public const int OptionsTab = 1;

    /// <summary>How many of the body's lines the band shows under the path.</summary>
    public const int FooterBodyLines = 3;

    private readonly Func<CustomCommandScan> _scan;
    private readonly Func<CustomCommandRoots> _roots;
    private readonly AppSettings _settings;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly InputLine _input;
    private readonly Action<string> _openFile;
    private readonly Func<IRecycleBin?> _bin;
    private readonly SettingsMenu _menu;
    private readonly Func<string, IReadOnlyList<InfoTab>, CancellationToken, Task>? _view;
    private readonly Func<bool>? _modelWrites;

    /// <param name="scan">A fresh scan, asked when the pane opens and after every act.</param>
    /// <param name="roots">The two folders as they stand.</param>
    /// <param name="settings">The home and the loaded profile, for the other profiles a move or copy lists.</param>
    /// <param name="transcript">Where a notice goes when the pane isn't open.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="input">The line a name is typed on, under the page.</param>
    /// <param name="openFile">Opens a file in the user's editor (the screen's seam).</param>
    /// <param name="bin">The bin a delete goes to, or null to delete for good (<c>File › Delete to Recycle bin</c>).</param>
    /// <param name="menu">The settings menu, whose seams the Options tab's rows go through (2026-11-29).</param>
    /// <param name="skillRoots">The skills' roots (2026-11-28, Item #14 of the /usage cleanup): a command's page offers convert and clone as a skill. Null = neither word.</param>
    /// <param name="records">The skill records: a skill made here records its creation, by the user.</param>
    /// <param name="skillsOn">Whether <c>Agent skills</c> is on: off, the line says the model isn't offered the new skill yet.</param>
    /// <param name="externalSkills">Whether the external root counts for a name (<c>External skills</c> alone, so a skill written while skills are off can't clash later).</param>
    /// <param name="prompts">The saved prompts (2026-11-30): a command's page offers clone as prompt. Null = no such row.</param>
    /// <param name="view">
    /// Shows a label and tabs read-only in the info pane (2026-12-08, the user's ask, as <see cref="SkillsMenu"/>'s): a page's view row. Null = no
    /// view row, so a menu built without it keeps its rows.
    /// </param>
    /// <param name="modelWrites">
    /// Whether a turn would offer <c>command_editor</c> now (2026-12-13): the list's <c>🪄 New with the model…</c> row and a command's
    /// <c>improve</c> show while true. Null = neither.
    /// </param>
    public CustomCommandsMenu(Func<CustomCommandScan> scan, Func<CustomCommandRoots> roots, AppSettings settings, INoticeSink transcript, MenuPane pane, InputLine input, Action<string> openFile, Func<IRecycleBin?> bin,
        SettingsMenu menu, Func<Skills.SkillRoots>? skillRoots = null, Skills.SkillRecords? records = null, Func<bool>? skillsOn = null, Func<bool>? externalSkills = null,
        Func<Prompts.SavedPrompts>? prompts = null, Func<string, IReadOnlyList<InfoTab>, CancellationToken, Task>? view = null, Func<bool>? modelWrites = null)
    {
        _view = view;
        _modelWrites = modelWrites;
        _skillRoots = skillRoots;
        _prompts = prompts;
        _records = records;
        _skillsOn = skillsOn;
        _externalSkills = externalSkills;
        _scan = scan ?? throw new ArgumentNullException(nameof(scan));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _openFile = openFile ?? throw new ArgumentNullException(nameof(openFile));
        _bin = bin ?? throw new ArgumentNullException(nameof(bin));
        _menu = menu ?? throw new ArgumentNullException(nameof(menu));
    }

    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    /// <summary>The scope a sub-tab shows, null for all, by <see cref="ScopesFor"/> (by place since 2026-12-05: the strip has one or three tabs).</summary>
    public static CustomCommandScope? ScopeOf(int sub, bool globalOn)
    {
        var scopes = ScopesFor(globalOn);
        return scopes[Math.Clamp(sub, 0, scopes.Count - 1)];
    }

    /// <summary>
    /// The rows of one sub-tab under <paramref name="filter"/>, from the lists' shared rows (<see cref="CustomCommandText.Rows"/>, 2026-10-31,
    /// review P6-7), the folders from <c>scan.Roots</c>. Pure.
    /// </summary>
    public static IReadOnlyList<CommandsRow> Rows(CustomCommandScan scan, string filter, CustomCommandScope? scope, bool modelWrites = false)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(filter);
        var rows = new List<CommandsRow> { new(Markup.Escape(CustomCommandText.NewRow), CommandsRowKind.New) };
        if (modelWrites)
        {
            rows.Add(new(Markup.Escape(CustomCommandText.NewWithModelRow), CommandsRowKind.NewWithModel));   // 2026-12-13
        }
        var shown = CustomCommandText.Rows(scan).Where(r => scope is null || r.Scope == scope).Where(r => MenuFilter.Matches(filter, r.Word, r.Detail)).ToList();
        var commands = shown.Where(r => r.Kind == CustomCommandRowKind.Command).ToList();
        var shadows = shown.Where(r => r.Kind == CustomCommandRowKind.Shadow).ToList();
        var problems = shown.Where(r => r.Kind == CustomCommandRowKind.Problem).ToList();
        if (shown.Count == 0)
        {
            rows.Add(new(filter.Length > 0 ? MenuFilter.NoMatchRow(filter) : Theme.DimMarkup(CustomCommandText.EmptyRow), CommandsRowKind.Other));
            return rows;
        }

        if (commands.Count > 0)
        {
            // A gap and a counted heading under the new row (2026-12-08, the user's ask: /skills' + New skill… then Skills · 28), so ↓ from
            // the new row lands on the first command: neither row is a stop on a page with headings.
            rows.Add(new("", CommandsRowKind.Other));
            rows.Add(new(SectionRule.Markup(CustomCommandText.CommandsHeading, commands.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)), CommandsRowKind.Other, Heading: true));
            int wordWidth = commands.Max(r => TextCells.Width(r.Word));
            int hintWidth = Math.Min(commands.Max(r => r.Hint is { } h ? TextCells.Width(h) : 0), HintCap);
            rows.AddRange(commands.Select(r => new CommandsRow(CommandRow(r, scope is null, wordWidth, hintWidth), CommandsRowKind.Command, Command: r.Command)));
        }

        if (shadows.Count > 0)
        {
            rows.Add(new("", CommandsRowKind.Other));
            rows.Add(new(SectionRule.Markup(CustomCommandText.ShadowedHeading), CommandsRowKind.Other, Heading: true));
            rows.AddRange(shadows.Select(r => new CommandsRow(Theme.DimMarkup(r.Word + "  " + r.Detail + (scope is null ? " · " + CustomCommandText.ScopeName(r.Scope) : "")), CommandsRowKind.Shadow, Shadow: r.Shadow)));
        }

        if (problems.Count > 0)
        {
            rows.Add(new("", CommandsRowKind.Other));
            rows.Add(new(SectionRule.Markup(CustomCommandText.SkippedHeading), CommandsRowKind.Other, Heading: true));
            rows.AddRange(problems.Select(r => new CommandsRow(Theme.DimMarkup(r.Word + "  " + r.Detail), CommandsRowKind.Problem, Problem: r.Problem)));
        }

        return rows;
    }

    /// <summary>
    /// The row a filter's edit puts the cursor on (2026-12-23, the review series' #10, <see cref="SkillsMenu.FirstSkillRow"/>'s shape): the first
    /// command, shadowed or skipped row, else 0 (the new command… row). Pure.
    /// </summary>
    public static int FirstMatchRow(IReadOnlyList<CommandsRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Kind is CommandsRowKind.Command or CommandsRowKind.Shadow or CommandsRowKind.Problem)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>The widest the list pads its argument hints to (2026-12-20); a longer one prints whole. Pinned.</summary>
    internal const int HintCap = 24;

    /// <summary>
    /// A command's row: the word in a skill name's cyan (2026-12-20), its hint dim, its description, the scope dim on all, a warning's mark. The word and the
    /// hint are columns of <paramref name="wordWidth"/> and <paramref name="hintWidth"/> cells, so the descriptions line up; 0 for none.
    /// </summary>
    public static string CommandRow(CustomCommandRow row, bool withScope, int wordWidth = 0, int hintWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(row);
        static string Pad(string text, int cells) => new(' ', Math.Max(0, cells - TextCells.Width(text)));
        string markup = $"[{Theme.AccentSecondary.ToMarkup()}]{Markup.Escape(row.Word)}[/]" + Pad(row.Word, wordWidth);
        if (row.Hint is { } hint)
        {
            markup += "  " + Theme.DimMarkup(hint) + Pad(hint, hintWidth);
        }
        else if (hintWidth > 0)
        {
            markup += new string(' ', hintWidth + 2);
        }

        if (row.Detail.Length > 0)
        {
            markup += "  " + Markup.Escape(row.Detail);
        }

        if (withScope)
        {
            markup += Theme.DimMarkup(" · " + CustomCommandText.ScopeName(row.Scope));
        }

        if (row.Command?.Warning is not null)
        {
            markup += Theme.DimMarkup(" (!)");
        }

        return markup;
    }

    /// <summary>
    /// The band for a row: a command's path and its body's first lines (<see cref="FooterBodyLines"/>, each through <see cref="DiffView.Clean"/>),
    /// its warning on the last line; a Shadowed or Skipped row's path and why. Plain text: the pane escapes it. Any other row shows the scan's
    /// <paramref name="note"/> (2026-10-31, review P5-6: a note, no longer a Skipped row), else nothing.
    /// </summary>
    public static MenuFooter? Footer(CommandsRow row, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        switch (row.Kind)
        {
            case CommandsRowKind.Command:
            {
                var command = row.Command!;
                var lines = new List<string> { DiffView.Clean(command.FilePath) };
                lines.AddRange(command.Body.Split('\n').Where(l => l.Trim().Length > 0).Take(FooterBodyLines).Select(DiffView.Clean));
                return new MenuFooter(string.Join('\n', lines), command.Warning is { } warning ? CustomCommandText.NotePrefix + DiffView.Clean(warning) : null) { KeepLines = true };
            }

            case CommandsRowKind.Shadow:
                return new MenuFooter(DiffView.Clean(row.Shadow!.Command.FilePath), CustomCommandText.ShadowReason(row.Shadow));
            case CommandsRowKind.Problem:
                return new MenuFooter(DiffView.Clean(row.Problem!.FilePath), DiffView.Clean(row.Problem.Problem));
            case CommandsRowKind.NewWithModel:
                return new MenuFooter(CustomCommandText.NewWithModelFooter);
            case CommandsRowKind.New:
                // What its Enter does (2026-12-08, the user's ask: /skills' new row says it), the scan's note kept under it.
                return new MenuFooter(CustomCommandText.NewCommandFooter, note is null ? null : CustomCommandText.NotePrefix + DiffView.Clean(note));
            default:
                return note is null ? null : new MenuFooter(CustomCommandText.NotePrefix + DiffView.Clean(note));
        }
    }

    /// <summary>
    /// The page over the sub-tabs (<see cref="SubTitlesFor"/>, from <c>scan.Roots</c>), <paramref name="sub"/> on show, and each sub-tab's rows
    /// (2026-10-31, review P5-8: the pick built them again), indexed by sub-tab. Pure. With <paramref name="menu"/> and <paramref name="saved"/> (2026-11-29) the Options tab follows,
    /// <paramref name="tab"/> the one on show.
    /// </summary>
    public static (MenuPage Page, IReadOnlyList<IReadOnlyList<CommandsRow>> Rows) Page(CustomCommandScan scan, string filter, int sub, SettingsMenu? menu = null, AppSettingsData? saved = null, int tab = 0,
        bool modelWrites = false)
    {
        ArgumentNullException.ThrowIfNull(scan);
        var titles = SubTitlesFor(scan.Roots.GlobalOn);
        bool globalOn = scan.Roots.GlobalOn;
        var built = Enumerable.Range(0, titles.Count).Select(i => Rows(scan, filter, ScopeOf(i, globalOn), modelWrites)).ToList();
        var subTabs = Enumerable.Range(0, titles.Count).Select(i =>
        {
            var scope = ScopeOf(i, globalOn);
            var rows = built[i];
            int total = scan.Commands.Count(c => scope is null || c.Scope == scope);
            return new MenuTab(titles[i], rows.Select(r => r.Markup).ToList())
            {
                Headings = Enumerable.Range(0, rows.Count).Where(r => rows[r].Heading).ToHashSet(),
                Hint = MenuFilter.Hint(Keys, filter),
                Filter = filter,
                Caption = MenuFilter.CaptionOrNull(filter, rows.Count(r => r.Kind == CommandsRowKind.Command), total),
                Footer = r => r >= 0 && r < rows.Count ? Footer(rows[r], scan.Note) : null,
                StartRow = filter.Length > 0 ? FirstMatchRow(rows) : null,   // ←/→ under a filter lands on the match too, not on + New command…
            };
        }).ToList();
        // One scope (Global commands off) is the tab itself, no second strip with one title on it (2026-12-20), as /mcp's Tools under two servers.
        var commands = subTabs.Count == 1 ? subTabs[0] with { Title = CustomCommandText.Label }
            : new MenuTab(CustomCommandText.Label, []) { SubTabs = subTabs, Sub = Math.Clamp(sub, 0, subTabs.Count - 1) };
        if (menu is null || saved is null)
        {
            var plain = MenuPage.Tabbed(CustomCommandText.Title, [commands], 0, Keys) with
            {
                // The sub-tabs' own bands; the page's turns the band on.
                Footer = (_, _) => null,
            };
            return (plain, built);
        }

        var options = menu.FieldsTab(CustomCommandText.OptionsTabTitle, SettingsMenu.CommandsTabFields[0], saved, sections: SettingsMenu.CommandsMenuSections[0]) with { Hint = SettingsMenu.TabKeys };
        var page = MenuPage.Tabbed(CustomCommandText.Title, [commands, options], Math.Clamp(tab, 0, OptionsTab), Keys) with
        {
            TabCursors = [0, 0],
            // The sub-tabs' own bands on Commands; the Options rows' band from the settings menu. The page's turns the band on.
            Footer = (t, row) => t == OptionsTab && OptionsField(row) is { } field ? menu.FieldFooter(field, saved) : null,
        };
        return (page, built);
    }

    /// <summary>
    /// Shows the list until Esc (null) or a <c>use</c> (the word and a space for the draft line, the pane closed). The facts are read on open
    /// and after every act. <paramref name="reply"/> (2026-11-28, Item #14): the reply under the pane, which refuses the two acts that write a skill.
    /// </summary>
    public async Task<string?> ShowAsync(CancellationToken cancellationToken, ReplyRun reply = default)
    {
        var scan = _scan();
        if (!_pane.Enabled)
        {
            foreach (string line in Lines(scan, _settings.Current, _menu))
            {
                _transcript.Notice(line);
            }

            return null;
        }

        int tab = 0;
        int cursor = 0;
        int sub = 0;
        string filter = "";
        _menu.Root = CustomCommandText.Label;
        try
        {
            while (true)
            {
                var saved = _settings.Current;
                var (page, built) = Page(scan, filter, sub, _menu, saved, tab, _modelWrites?.Invoke() == true);
                if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                tab = pick.Tab;
                cursor = pick.Row;
                sub = _pane.ShownSubs is { Count: > 0 } shown ? shown[0] : 0;
                if (tab == OptionsTab)
                {
                    await OptionAsync(page, pick, saved, reply, cancellationToken).ConfigureAwait(false);
                    int before = SubTitlesFor(scan.Roots.GlobalOn).Count;
                    scan = _scan();
                    if (SubTitlesFor(scan.Roots.GlobalOn).Count != before)
                    {
                        // The strip changed (Global commands flipped: three sub-tabs or profile alone): the remembered sub-tab is a
                        // position, so back to the first, as /skills does.
                        sub = 0;
                    }

                    continue;
                }

                if (pick.Filter is { } typed)
                {
                    // On the first match (the review series' #10): row 0 is + New command…, so a typed word then Enter opened that.
                    filter = typed;
                    cursor = typed.Length == 0 ? 0 : FirstMatchRow(Rows(scan, typed, ScopeOf(sub, scan.Roots.GlobalOn), _modelWrites?.Invoke() == true));
                    continue;
                }

                var rows = built[Math.Clamp(sub, 0, built.Count - 1)];
                if (cursor < 0 || cursor >= rows.Count)
                {
                    continue;
                }

                var row = rows[cursor];
                bool changed;
                switch (row.Kind)
                {
                    case CommandsRowKind.New:
                        changed = await NewAsync(page, cursor, ScopeOf(sub, scan.Roots.GlobalOn), cancellationToken).ConfigureAwait(false);
                        break;
                    case CommandsRowKind.NewWithModel:
                        return CustomCommandText.NewWithModelPrompt;   // 2026-12-13: to the input line, unsent, as use's word
                    case CommandsRowKind.Command:
                    {
                        var (use, did) = await CommandPageAsync(row.Command!, reply, cancellationToken).ConfigureAwait(false);
                        if (use is not null)
                        {
                            return use;
                        }

                        changed = did;
                        break;
                    }

                    case CommandsRowKind.Shadow:
                        changed = await ShadowPageAsync(row.Shadow!, cancellationToken).ConfigureAwait(false);
                        break;
                    case CommandsRowKind.Problem:
                        changed = await ProblemPageAsync(row.Problem!, cancellationToken).ConfigureAwait(false);
                        break;
                    default:
                        continue;
                }

                if (changed)
                {
                    scan = _scan();
                }
            }
        }
        finally
        {
            _menu.Root = SettingsMenu.Title;
            _pane.Close();
        }
    }

    /// <summary>
    /// The plain list without the pane (2026-11-29): <see cref="CustomCommandText.Lines"/>, then the Options rows as <c>/mcp</c>'s plain list
    /// prints them.
    /// </summary>
    public static IEnumerable<string> Lines(CustomCommandScan scan, AppSettingsData saved, SettingsMenu menu)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(menu);
        foreach (string line in CustomCommandText.Lines(scan))
        {
            yield return line;
        }

        yield return CustomCommandText.OptionsTabTitle;
        foreach (var field in SettingsMenu.CommandsTabFields[0])
        {
            yield return "  " + menu.PlainRow(field, saved);
        }
    }

    /// <summary>The field on row <paramref name="row"/> of the Options tab, its heading counted; null for the heading or past the rows.</summary>
    private static SettingsField? OptionsField(int row) => SettingsMenu.SectionedField(SettingsMenu.CommandsTabFields[0], SettingsMenu.CommandsMenuSections[0], row);

    // An Options row picked (2026-11-29, /skills' shape): Space flips a switch, Enter edits; works under a reply unless the row is refused there.
    private async Task OptionAsync(MenuPage page, MenuPick pick, AppSettingsData saved, ReplyRun reply, CancellationToken cancellationToken)
    {
        if (OptionsField(pick.Row) is not { } field)
        {
            return;   // the heading or past the rows
        }

        if (reply.Running && SettingsMenu.RefusedMidTurn(field))
        {
            Sink.Notice(SettingsMenu.NotWhileReplyRunsNotice);
            return;
        }

        if (pick.Toggle)
        {
            await _menu.FlipAsync(field, cancellationToken).ConfigureAwait(false);
            return;
        }

        var shown = pick.Tab == page.Tab ? page : MenuPage.Tabbed(CustomCommandText.Title, page.Tabs!, pick.Tab, SettingsMenu.TabKeys) with { Footer = page.Footer, TabCursors = page.TabCursors };
        await _menu.EditAsync(field, saved, shown, pick.Row, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A command page's row (2026-12-08, the user's ask, from the skills page beside it: <c>SkillsMenu.EditRow</c>'s shape): the word padded to
    /// <see cref="CustomCommandText.WordColumn"/>, then what it does, dim. Pure.
    /// </summary>
    public static string PageRow(string word, string does) => Markup.Escape(word.PadRight(CustomCommandText.WordColumn)) + Theme.DimMarkup(does);

    /// <summary>
    /// The move row's line (2026-12-08): to global or another profile's when the move offers the other scope; to another profile's when it
    /// doesn't (<paramref name="otherScope"/> false on a Shadowed page, <c>Global commands</c> off, or one folder for both), as <see cref="MoveAsync"/>
    /// offers them. Pure.
    /// </summary>
    public static string MoveDoes(CustomCommandRoots roots, bool otherScope)
    {
        ArgumentNullException.ThrowIfNull(roots);
        return otherScope && roots.GlobalOn && !roots.Same ? CustomCommandText.MoveDoes : CustomCommandText.MoveToProfileDoes;
    }

    /// <summary>
    /// A command page's acts in groups, each a word and what it does (2026-12-08: the descriptions), for <see cref="CommandPageAsync"/>: use;
    /// view (with the <paramref name="view"/> seam), move, copy, rename, edit, arguments (2026-12-12: its line the command's usage,
    /// <paramref name="hint"/>, or none yet); the conversions offered; delete. Pure.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<(string Word, string Does)>> CommandActs(CustomCommandRoots roots, bool bin, bool view, bool skills, bool prompts, string? hint, bool improve = false)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var changes = new List<(string, string)>();
        if (view)
        {
            changes.Add((CustomCommandText.ViewWord, CustomCommandText.ViewDoes));
        }

        changes.AddRange([(CustomCommandText.MoveWord, MoveDoes(roots, otherScope: true)), (CustomCommandText.CopyWord, CustomCommandText.CopyDoes),
            (CustomCommandText.RenameWord, CustomCommandText.RenameDoes), (CustomCommandText.EditWord, CustomCommandText.EditDoes),
            (CustomCommandText.ArgumentsWord, CustomCommandText.ArgumentsDoes(hint))]);
        // improve (2026-12-13) beside use: both close the pane and fill the input line.
        List<IReadOnlyList<(string Word, string Does)>> groups = [improve ? [(CustomCommandText.UseWord, CustomCommandText.UseDoes), (CustomCommandText.ImproveWord, CustomCommandText.ImproveNote)]
            : [(CustomCommandText.UseWord, CustomCommandText.UseDoes)], changes];
        var conversions = new List<(string, string)>();
        if (skills)
        {
            conversions.AddRange([(ConvertText.ConvertToSkillWord, ConvertText.CommandConvertDoes(bin)), (ConvertText.CloneAsSkillWord, ConvertText.CommandCloneDoes)]);
        }

        if (prompts)
        {
            conversions.Add((ConvertText.CloneAsPromptWord, ConvertText.CommandCloneAsPromptDoes));
        }

        if (conversions.Count > 0)
        {
            groups.Add(conversions);
        }

        groups.Add([(CustomCommandText.DeleteWord, CustomCommandText.DeleteDoes(bin))]);
        return groups;
    }

    // A command's page: use; view (2026-12-08), move, copy, rename, edit; convert to skill, clone as skill (2026-11-28, with the skill seams), clone
    // as prompt (2026-11-30, the user's ask, with the prompts seam); delete. The word to use, or whether the files changed. View alone shows the
    // page again, its cursor on view, as the trust question's View does, and so do the arguments (2026-12-12): after a save the command is found
    // again by its file in a fresh scan, so the row and the caption show the new usage, and a command gone since goes back to the list. Every
    // other act returns.
    private async Task<(string? Use, bool Changed)> CommandPageAsync(CustomCommand command, ReplyRun reply, CancellationToken cancellationToken)
    {
        int cursor = 0;
        bool changed = false;
        while (true)
        {
            // Rules between use, the file's changes, the conversions and delete (2026-11-24, the user's ask); the pick maps back to the word.
            var groups = CommandActs(_roots(), _bin() is not null, _view is not null, _skillRoots is not null, _prompts is not null, command.ArgumentHint, _modelWrites?.Invoke() == true);
            var words = groups.SelectMany(g => g).Select(a => a.Word).ToList();
            var ruled = RuledRows.Of(groups.Select(g => (IReadOnlyList<string>)g.Select(a => PageRow(a.Word, a.Does)).ToList()).ToList());
            var page = new MenuPage(CustomCommandText.PageTitle(command.Word), ruled.Rows, SettingsMenu.PickKeys) { Caption = command.Description, Headings = ruled.Headings };
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: var row } || ruled.ItemOf(row) is var item && (item < 0 || item >= words.Count))
            {
                return (null, changed);
            }

            if (words[item] == CustomCommandText.ViewWord)
            {
                await ViewAsync(command.Word, command.FilePath, cancellationToken).ConfigureAwait(false);
                cursor = row;
                continue;
            }

            if (words[item] == CustomCommandText.ArgumentsWord)
            {
                // In its own branch, never the switch below, whose last arm is delete.
                cursor = row;
                if (!await ArgumentsAsync(command, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                changed = true;
                string path = Path.GetFullPath(command.FilePath);
                if (_scan().Commands.FirstOrDefault(c => string.Equals(Path.GetFullPath(c.FilePath), path, StringComparison.Ordinal)) is not { } fresh)
                {
                    return (null, true);
                }

                command = fresh;
                continue;
            }

            return words[item] switch
            {
                CustomCommandText.UseWord => (command.Word + " ", changed),
                CustomCommandText.ImproveWord => (CustomCommandText.ImprovePrompt(command.Word), changed),   // 2026-12-13
                CustomCommandText.MoveWord => (null, await MoveAsync(command, command.Scope, otherScope: true, cancellationToken).ConfigureAwait(false) || changed),
                CustomCommandText.CopyWord => (null, await CopyAsync(command, cancellationToken).ConfigureAwait(false) || changed),
                CustomCommandText.RenameWord => (null, await RenameAsync(page, row, command.FilePath, command.Scope, command.Name, cancellationToken).ConfigureAwait(false) || changed),
                CustomCommandText.EditWord => (null, Edit(command.FilePath) || changed),
                ConvertText.ConvertToSkillWord => (null, await ToSkillAsync(command, convert: true, page, row, reply, cancellationToken).ConfigureAwait(false) || changed),
                ConvertText.CloneAsSkillWord => (null, await ToSkillAsync(command, convert: false, page, row, reply, cancellationToken).ConfigureAwait(false) || changed),
                ConvertText.CloneAsPromptWord => (null, await ToPromptAsync(command, cancellationToken).ConfigureAwait(false) || changed),
                _ => (null, await DeleteAsync(command.FilePath, command.Scope, command.Word, cancellationToken).ConfigureAwait(false) || changed),
            };
        }
    }

    // A Shadowed row's page: view (2026-12-08), rename, edit, delete; move (to another profile) for a global file the profile's hides. Each row
    // says what it does (2026-12-08); view shows the page again.
    private async Task<bool> ShadowPageAsync(CustomCommandShadow shadow, CancellationToken cancellationToken)
    {
        var command = shadow.Command;
        bool bin = _bin() is not null;
        var acts = new List<(string Word, string Does)>
        {
            (CustomCommandText.RenameWord, CustomCommandText.RenameDoes), (CustomCommandText.EditWord, CustomCommandText.EditDoes),
            (CustomCommandText.ArgumentsWord, CustomCommandText.ArgumentsDoes(command.ArgumentHint)),   // 2026-12-12: it edits that file too
            (CustomCommandText.DeleteWord, CustomCommandText.DeleteDoes(bin)),
        };
        if (shadow.Winner is not null)
        {
            acts.Insert(0, (CustomCommandText.MoveWord, CustomCommandText.MoveToProfileDoes));   // to another profile only (otherScope: false)
        }

        if (_view is not null)
        {
            acts.Insert(0, (CustomCommandText.ViewWord, CustomCommandText.ViewDoes));
        }

        var page = new MenuPage(CustomCommandText.PageTitle(command.Word), acts.Select(a => PageRow(a.Word, a.Does)).ToList(), SettingsMenu.PickKeys) { Caption = CustomCommandText.ShadowReason(shadow) };
        int cursor = 0;
        while (true)
        {
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: var row } || row < 0 || row >= acts.Count)
            {
                return false;
            }

            switch (acts[row].Word)
            {
                case CustomCommandText.ViewWord:
                    await ViewAsync(command.Word, command.FilePath, cancellationToken).ConfigureAwait(false);
                    cursor = row;
                    continue;
                case CustomCommandText.MoveWord:
                    return await MoveAsync(command, command.Scope, otherScope: false, cancellationToken).ConfigureAwait(false);
                case CustomCommandText.RenameWord:
                    return await RenameAsync(page, row, command.FilePath, command.Scope, command.Name, cancellationToken).ConfigureAwait(false);
                case CustomCommandText.EditWord:
                    return Edit(command.FilePath);
                case CustomCommandText.ArgumentsWord:
                    // A case of its own (2026-12-12): the default is delete. A save returns to the list, as this page's other acts do.
                    if (await ArgumentsAsync(command, cancellationToken).ConfigureAwait(false))
                    {
                        return true;
                    }

                    cursor = row;
                    continue;
                default:
                    return await DeleteAsync(command.FilePath, command.Scope, command.Word, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // A Skipped row's page: view (2026-12-08), edit, delete. A folder's row shows its problem, and a file gone since the scan says so and rescans
    // (2026-10-31, review P2-5: Enter on either did nothing at all). The lenient read always gives a body, so view draws it under the warning.
    private async Task<bool> ProblemPageAsync(CustomCommandProblem problem, CancellationToken cancellationToken)
    {
        if (Directory.Exists(problem.FilePath))
        {
            Sink.Notice(CustomCommandText.FolderProblemNotice(Shown(problem), problem.Problem));
            return false;
        }

        if (!File.Exists(problem.FilePath))
        {
            Sink.Notice(CustomCommandText.GoneNotice(Shown(problem)));
            return true;
        }

        var acts = new List<(string Word, string Does)> { (CustomCommandText.EditWord, CustomCommandText.EditDoes), (CustomCommandText.DeleteWord, CustomCommandText.DeleteDoes(_bin() is not null)) };
        if (_view is not null)
        {
            acts.Insert(0, (CustomCommandText.ViewWord, CustomCommandText.ViewDoes));
        }

        string name = Shown(problem);
        var page = new MenuPage(CustomCommandText.PageTitle(name), acts.Select(a => PageRow(a.Word, a.Does)).ToList(), SettingsMenu.PickKeys) { Caption = problem.Problem };
        int cursor = 0;
        while (true)
        {
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: var row } || row < 0 || row >= acts.Count)
            {
                return false;
            }

            switch (acts[row].Word)
            {
                case CustomCommandText.ViewWord:
                    await ViewAsync(name, problem.FilePath, cancellationToken).ConfigureAwait(false);
                    cursor = row;
                    continue;
                case CustomCommandText.EditWord:
                    return Edit(problem.FilePath);
                default:
                    return await DeleteAsync(problem.FilePath, problem.Scope, name, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// A command file read for the view (2026-12-08, the user's ask), the scan's way (<c>CustomCommandCatalog</c>): at most
    /// <see cref="CustomCommandFile.MaxBytes"/> counted as read, a pipe or device refused, decoded by its BOM. Null when it can't be shown.
    /// </summary>
    public static string? ReadForView(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            return RegularFiles.ReadAtMost(path, CustomCommandFile.MaxBytes) is { } bytes ? WorkingDirectory.Decode(bytes, out _) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;   // gone, a pipe or device (NotARegularFileException is an IOException), or refused
        }
    }

    /// <summary>
    /// The view's tabs (2026-12-08, the user's ask, as <c>/skills</c>' view): Rendered (<see cref="CommandView.Of"/>) and Source (the exact text),
    /// or one plain tab titled <paramref name="label"/> with <see cref="CustomCommandText.ViewUnreadableText"/> when <paramref name="text"/> is null. Pure.
    /// </summary>
    public static IReadOnlyList<InfoTab> ViewTabs(string label, string word, string? text)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(word);
        if (text is null)
        {
            return [new InfoTab(label, () => new Text(CustomCommandText.ViewUnreadableText))];
        }

        var rendered = CommandView.Of(word, text);
        var source = new Text(text);
        return [new InfoTab(SkillsText.RenderedTab, () => rendered), new InfoTab(SkillsText.SourceTab, () => source)];
    }

    // The view: the file read off the screen thread, then shown read-only through the seam. Never asks, so it runs under a reply too.
    private async Task ViewAsync(string word, string path, CancellationToken cancellationToken)
    {
        if (_view is not { } view)
        {
            return;
        }

        string? text = await Task.Run(() => ReadForView(path), cancellationToken).ConfigureAwait(false);
        string label = CustomCommandText.ViewTitle(word);
        await view(label, ViewTabs(label, word, text), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The move's targets: the other scope first (<c>to global</c> or <c>to this profile</c>, left out when both folders are one or when
    /// <paramref name="otherScope"/> is false), then every other profile. Pure.
    /// </summary>
    public static IReadOnlyList<(string Label, CustomCommandScope? Scope, string? Profile)> MoveTargets(CustomCommandScope scope, bool sameFolder, bool otherScope, IReadOnlyList<string> otherProfiles)
    {
        ArgumentNullException.ThrowIfNull(otherProfiles);
        var targets = new List<(string, CustomCommandScope?, string?)>();
        if (otherScope && !sameFolder)
        {
            targets.Add(scope == CustomCommandScope.Profile ? (CustomCommandText.ToGlobal, CustomCommandScope.Global, null) : (CustomCommandText.ToThisProfile, CustomCommandScope.Profile, null));
        }

        targets.AddRange(otherProfiles.Select(p => (CustomCommandText.ProfileWhere(p), (CustomCommandScope?)null, (string?)p)));
        return targets;
    }

    private IReadOnlyList<string> OtherProfiles() =>
        Profiles.List(_settings.StorageDirectory).Where(name => !Profiles.NameEquals(name, _settings.ProfileName)).ToList();

    private string ProfileRoot(string profile) => Path.Combine(Profiles.Directory(_settings.StorageDirectory, profile), CustomCommandRoots.DirectoryName);

    private async Task<bool> MoveAsync(CustomCommand command, CustomCommandScope scope, bool otherScope, CancellationToken cancellationToken)
    {
        var roots = _roots();
        // No move to global while Global commands is off (2026-11-29); a global file isn't listed then, so no move from it either.
        var targets = MoveTargets(scope, roots.Same, otherScope && roots.GlobalOn, OtherProfiles());
        if (targets.Count == 0)
        {
            Sink.Notice(CustomCommandText.NoOtherProfile);
            return false;
        }

        var page = new MenuPage(CustomCommandText.MoveTitle(command.Word), targets.Select(t => Markup.Escape(t.Label)).ToList(), SettingsMenu.PickKeys);
        if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { Row: var row } || row < 0 || row >= targets.Count)
        {
            return false;
        }

        var target = targets[row];
        if (!await ConfirmAsync(CustomCommandText.MovePrompt(command.Word, target.Label), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return false;
        }

        var result = target.Scope is { } to
            ? CustomCommandEditor.Move(roots, scope, command.FilePath, to)
            : CustomCommandEditor.MoveToProfile(roots, scope, command.FilePath, ProfileRoot(target.Profile!));
        if (result.Outcome == CustomCommandEditOutcome.Moved)
        {
            Sink.Notice(CustomCommandText.MovedNotice(command.Word, target.Label));
            return true;
        }

        if (result.Outcome == CustomCommandEditOutcome.SharedFolder)
        {
            Sink.Notice(CustomCommandText.SharedFolderNotice(target.Profile));
            return false;
        }

        Sink.Error(result.Outcome == CustomCommandEditOutcome.Exists && target.Profile is { } profile ? CustomCommandText.ExistsInProfileError(result.Name, profile) : Refusal(result));
        return result.Outcome == CustomCommandEditOutcome.Missing;
    }

    private async Task<bool> CopyAsync(CustomCommand command, CancellationToken cancellationToken)
    {
        var others = OtherProfiles();
        if (others.Count == 0)
        {
            Sink.Notice(CustomCommandText.NoOtherProfile);
            return false;
        }

        var page = new MenuPage(CustomCommandText.CopyTitle(command.Word), others.Select(Markup.Escape).ToList(), SettingsMenu.PickKeys);
        if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { Row: var row } || row < 0 || row >= others.Count)
        {
            return false;
        }

        var result = CustomCommandEditor.CopyToProfile(_roots(), command.Scope, command.FilePath, ProfileRoot(others[row]));
        if (result.Outcome == CustomCommandEditOutcome.Copied)
        {
            Sink.Notice(CustomCommandText.CopiedNotice(command.Word, others[row]));
        }
        else if (result.Outcome == CustomCommandEditOutcome.SharedFolder)
        {
            Sink.Notice(CustomCommandText.SharedFolderNotice(others[row]));
        }
        else
        {
            // Another profile's copy named (2026-10-31, review P2-13): "rename or delete the old one on /commands" can't be done from here.
            Sink.Error(result.Outcome == CustomCommandEditOutcome.Exists ? CustomCommandText.ExistsInProfileError(result.Name, others[row]) : Refusal(result));
        }

        return false;
    }

    private async Task<bool> RenameAsync(MenuPage page, int row, string file, CustomCommandScope scope, string current, CancellationToken cancellationToken)
    {
        if (await TypeNameAsync(page, row, current, cancellationToken).ConfigureAwait(false) is not { } name)
        {
            return false;
        }

        if (string.Equals(name, current, StringComparison.Ordinal))
        {
            Sink.Notice(CustomCommandText.UnchangedNotice);
            return false;
        }

        var roots = _roots();
        var result = CustomCommandEditor.Rename(roots, scope, file, name);
        if (result.Outcome != CustomCommandEditOutcome.Renamed)
        {
            Sink.Error(Refusal(result));
            return result.Outcome == CustomCommandEditOutcome.Missing;
        }

        Sink.Notice(CustomCommandText.RenamedNotice("/" + current, name) + OverrideNote(roots, scope, name));
        return true;
    }

    private async Task<bool> NewAsync(MenuPage page, int row, CustomCommandScope? tabScope, CancellationToken cancellationToken)
    {
        if (await TypeNameAsync(page with { Title = CustomCommandText.NewNameTitle }, row, "", cancellationToken).ConfigureAwait(false) is not { } name)
        {
            return false;
        }

        var roots = _roots();
        var scope = tabScope ?? await AskScopeAsync(_pane, roots, CustomCommandText.NewScopeTitle(name), cancellationToken).ConfigureAwait(false);
        if (scope is null)
        {
            return false;
        }

        var result = CustomCommandEditor.Create(roots, scope.Value, name);
        if (result.Outcome != CustomCommandEditOutcome.Created)
        {
            Sink.Error(Refusal(result));
            return false;
        }

        Sink.Notice(CustomCommandText.CreatedNotice(name, result.Path) + OverrideNote(roots, scope.Value, name));
        OpenInEditor(Sink, _openFile, result.Path, opened: null);
        return true;
    }

    /// <summary>
    /// A typed name made a name and judged (2026-10-31, review P2-9: the pane's slot and <c>/prompts</c>' m slot were two copies): the name,
    /// or the refusal in words (<see cref="CustomCommandText.BadNameError"/>, <see cref="CustomCommandText.BuiltInError"/>), which each menu
    /// reports its own way. Pure.
    /// </summary>
    public static (string? Name, string? Refusal) JudgeName(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        string name = CustomCommandName.Normalize(typed);
        if (!CustomCommandName.IsValid(name))
        {
            return (null, CustomCommandText.BadNameError(typed.Trim(), ""));
        }

        return CustomCommandCatalog.BuiltInWord(name) is not null ? (null, CustomCommandText.BuiltInError(name)) : (name, null);
    }

    /// <summary>
    /// The scope page (2026-10-31, review P2-9, shared with <c>/prompts</c>' m): profile or global, each with its folder dim; the pick, or
    /// null on Esc. With only the profile writable (2026-11-29, <c>Global commands</c> off) no page: the profile. The cursor starts on
    /// <paramref name="start"/> (2026-11-30, a skill converted or cloned as a command: its own scope), else the first row.
    /// </summary>
    public static async Task<CustomCommandScope?> AskScopeAsync(MenuPane pane, CustomCommandRoots roots, string title, CancellationToken cancellationToken,
        CustomCommandScope? start = null)
    {
        ArgumentNullException.ThrowIfNull(pane);
        ArgumentNullException.ThrowIfNull(roots);
        var scopes = roots.WritableScopes;
        if (scopes.Count == 1)
        {
            return scopes[0];
        }

        var where = new MenuPage(title, scopes.Select(s => Markup.Escape(CustomCommandText.ScopeName(s).PadRight(9)) + Theme.DimMarkup(roots.Of(s))).ToList(), SettingsMenu.PickKeys);
        int cursor = start is { } first ? Math.Max(0, scopes.ToList().IndexOf(first)) : 0;
        return await pane.PickAsync(where, cursor, cancellationToken).ConfigureAwait(false) is { Row: var picked } && picked >= 0 && picked < scopes.Count ? scopes[picked] : null;
    }

    /// <summary>
    /// A command file opened in the user's editor (2026-10-31, review P7-7: <c>/commands new</c> and the pane's edit were two copies):
    /// <paramref name="opened"/> said once it opens, a failure said as an error.
    /// </summary>
    public static void OpenInEditor(INoticeSink sink, Action<string> open, string path, string? opened)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(open);
        try
        {
            open(path);
            if (opened is not null)
            {
                sink.Notice(opened);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            sink.Error(CustomCommandText.OpenFailedError(ex.Message));
        }
    }

    // A name typed on the slot, made a name and checked; null on Esc or a refusal (said).
    private async Task<string?> TypeNameAsync(MenuPage page, int row, string initial, CancellationToken cancellationToken)
    {
        var typed = await _pane.EditAsync(page with { Hint = SettingsMenu.EditKeys }, row, _input, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var (name, refusal) = JudgeName(text);
        if (refusal is not null)
        {
            Sink.Error(refusal);
        }

        return name;
    }

    private bool Edit(string file)
    {
        OpenInEditor(Sink, _openFile, file, CustomCommandText.EditOpenedNotice(file));
        return false;
    }

    private async Task<bool> DeleteAsync(string file, CustomCommandScope scope, string word, CancellationToken cancellationToken)
    {
        if (!await ConfirmAsync(CustomCommandText.DeletePrompt(word), cancellationToken).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return false;
        }

        var result = CustomCommandEditor.Delete(_roots(), scope, file, _bin());
        if (result.Outcome == CustomCommandEditOutcome.Deleted)
        {
            Sink.Notice(CustomCommandText.DeletedNotice(word, result.Way));
            return true;
        }

        Sink.Error(Refusal(result));
        return result.Outcome == CustomCommandEditOutcome.Missing;
    }

    /// <summary>A profile name over a global one says it runs instead; a global name under a profile one says it's shadowed here; else nothing.</summary>
    public static string OverrideNote(CustomCommandRoots roots, CustomCommandScope scope, string name)
    {
        ArgumentNullException.ThrowIfNull(roots);
        if (roots.Same || !roots.GlobalOn)
        {
            // While Global commands is off (2026-11-29) there is no global one to run instead of or to be shadowed by.
            return "";
        }

        var other = scope == CustomCommandScope.Profile ? CustomCommandScope.Global : CustomCommandScope.Profile;
        if (!CustomCommandEditor.Taken(roots.Of(other), name))
        {
            return "";
        }

        return " " + (scope == CustomCommandScope.Profile ? CustomCommandText.OverridesGlobalNote(name) : CustomCommandText.ShadowedHereNote(name));
    }

    /// <summary>An editor refusal in words (<see cref="CustomCommandText.Refusal"/>, shared with <c>command_editor</c> since 2026-12-13).</summary>
    public static string Refusal(CustomCommandEditResult result) => CustomCommandText.Refusal(result);

    // A Skipped row's file as shown: its path under its folder, cleaned.
    private string Shown(CustomCommandProblem problem) => DiffView.Clean(CustomCommandText.ShownPath(_roots(), problem.Scope, problem.FilePath));

    // The caption (2026-11-28, Item #14): notes under the question, one sentence each.
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken, string? caption = null)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys, Caption = caption, CaptionGrows = caption is not null };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }
}
