using NeonSidekick.Comfy;
using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

// ── Settings search and the changed settings (2026-10-04, the UI review) ──────

internal sealed partial class SettingsMenu
{
    /// <summary>The search page's breadcrumb: <c>⚙️ Settings › Search: voice</c>. Pinned.</summary>
    public static string SearchCrumbLabel(string query) => "Search: " + query;

    /// <summary>The search page's hint row. Pinned.</summary>
    public const string SearchKeys = "Enter = edit · type = search · Esc = clear, then close";

    /// <summary>The search page's one row while nothing is typed. Pinned.</summary>
    public const string SearchEmptyLine = "Type words from a setting's name, its tab or what it does.";

    /// <summary>The changed settings page's breadcrumb label. Pinned.</summary>
    public const string ChangedLabel = "Changed";

    /// <summary>The changed settings page's hint row. Pinned.</summary>
    public const string ChangedKeys = "Enter = edit · r = back to the default · Esc = close";

    /// <summary>The changed settings page's reset button. Pinned.</summary>
    public const string ResetButton = "↺ default";
    public const char ResetKey = 'r';

    /// <summary>The changed settings page's one row while every setting is its default. Pinned.</summary>
    public const string NothingChangedLine = "Every setting here is at its default.";

    /// <summary>The word <c>/settings changed</c> takes. Pinned.</summary>
    public const string ChangedWord = "changed";

    /// <summary>
    /// A tab's badge in the strip (2026-10-07, the user's ask): how many of its rows differ from the default, in superscript
    /// digits (<c>Client³</c>), so it hugs the title without a cell of its own between; null for none changed. Pinned.
    /// </summary>
    public static string? ChangedBadge(int changed)
    {
        if (changed <= 0)
        {
            return null;
        }

        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        var text = changed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return string.Concat(text.Select(c => digits[c - '0']));
    }

    /// <summary>The footer's last line for a row whose value is not its default: the default and a note. Pinned.</summary>
    public const string ChangedNote = " · this profile differs";

    /// <summary>
    /// Whether <paramref name="field"/>'s value in <paramref name="data"/> differs from a fresh profile's, as the menu shows both
    /// (<see cref="FieldValue(SettingsField, AppSettingsData, string)"/> over the same profile folder, so the default working
    /// directory or a path under the profile compares equal). Never for the rows that are no value of the profile's: the
    /// profile, the embedded catalog and backend doors, the sampling door. Pure.
    /// </summary>
    public static bool IsChanged(SettingsField field, AppSettingsData data, string profileDirectory)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (field is SettingsField.Profile or SettingsField.EmbeddedModels or SettingsField.EmbeddedBackend or SettingsField.LlmSampling || ShownOnly(field))
        {
            return false;
        }

        return !string.Equals(FieldValue(field, data, profileDirectory), FieldValue(field, new AppSettingsData(), profileDirectory), StringComparison.Ordinal);
    }

    /// <summary>The footer for <paramref name="field"/> as this profile has it: <see cref="FieldFooter(SettingsField)"/>, its last line noting a value that is not the default.</summary>
    internal MenuFooter FieldFooter(SettingsField field, AppSettingsData saved)
    {
        var footer = WithMentionNote(field, saved, WithReflectionProfile(field, saved, WithPlanWindow(field, saved, WithClaudeFound(field, (field == SettingsField.AdvisorList ? AdvisorListFooter(saved) : null) ?? FieldFooter(field)))));
        return IsChanged(field, saved, _settings.ProfileDirectory) ? footer with { Last = footer.Last + ChangedNote } : footer;
    }

    /// <summary>
    /// <paramref name="footer"/> with why a mention's list is empty (<see cref="MentionNote"/>), for the Mentions tab's rows (2026-12-28): on the
    /// family's own tab the switch was right above, here it isn't. The workflows are read from disk for <c>^</c> alone, as its count on <c>/tools</c> is.
    /// </summary>
    private MenuFooter WithMentionNote(SettingsField field, AppSettingsData saved, MenuFooter footer)
    {
        var effective = Effective?.Invoke() ?? saved;
        return MentionNote(field, effective, () => ComfyWorkflowCatalog.Offered(InstalledComfyWorkflows(_settings.ProfileDirectory), effective.ComfyWorkflowsOffered).Count > 0) is { } note
            ? footer with { Text = footer.Text + " " + note }
            : footer;
    }

    /// <summary>
    /// The sentence a mention's row adds while its list is empty because something else is off: the family's tools, <c>Model › Offer tools</c>,
    /// ComfyUI's URL or workflows (<paramref name="workflowOffered"/>, asked last). Null when the list has its source, when the row itself is off (then it says so),
    /// and for every other row. The conditions are the lists' own in <c>ChatScreen</c> (<c>HashChoices</c>, <c>DollarChoices</c>, <c>PercentChoices</c>, <c>CaretChoices</c>, <c>StarChoices</c>). Pinned.
    /// </summary>
    public static string? MentionNote(SettingsField field, AppSettingsData effective, Func<bool> workflowOffered)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(workflowOffered);
        if (!IsToggle(field) || !IsOn(field, effective))
        {
            return null;
        }

        static string Off(SettingsField source, string what) => QualifiedName(source) + " is off, so " + what + ".";
        const string connections = "% lists none of its connections";
        const string databases = "% lists none of its databases";
        return field switch
        {
            SettingsField.SkillHashMention when !effective.AgentSkills => Off(SettingsField.AgentSkills, "# lists nothing"),
            SettingsField.SkillHashMention when !effective.LlmOfferTools => Off(SettingsField.LlmOfferTools, "# lists nothing"),
            SettingsField.ToolsDollarMention when !effective.LlmOfferTools => Off(SettingsField.LlmOfferTools, "$ lists nothing"),
            SettingsField.UncStarMention when !effective.UncTools => Off(SettingsField.UncTools, "* lists nothing"),
            SettingsField.ComfyCaretMention when !effective.ComfyTools => Off(SettingsField.ComfyTools, "^ lists nothing"),
            SettingsField.ComfyCaretMention when ComfyStudio.ServerOf(effective) is null => QualifiedName(SettingsField.ComfyUrl) + " isn't set, so ^ lists nothing.",
            SettingsField.ComfyCaretMention when !workflowOffered() => "No ComfyUI workflow is offered, so ^ lists nothing.",
            SettingsField.SqlPercentMention when !effective.SqlTools => Off(SettingsField.SqlTools, connections),
            SettingsField.MySqlPercentMention when !effective.MySqlTools => Off(SettingsField.MySqlTools, connections),
            SettingsField.PostgresPercentMention when !effective.PostgresTools => Off(SettingsField.PostgresTools, connections),
            SettingsField.OraclePercentMention when !effective.OracleTools => Off(SettingsField.OracleTools, connections),
            SettingsField.SqlitePercentMention when !effective.SqliteTools => Off(SettingsField.SqliteTools, databases),
            SettingsField.DuckDbPercentMention when !effective.DuckDbTools => Off(SettingsField.DuckDbTools, databases),
            _ => null,
        };
    }

    /// <summary>
    /// <paramref name="footer"/> with <c>Plan size limit</c>'s window line (2026-12-08, the user's mockup) for that row alone, through
    /// <see cref="ModelWindow"/>: when the loaded model's context cuts what a Ralph pass sends whole under 1.2× the saved limit, it says so
    /// (<see cref="Plans.PlanText.SizeLimitWindowLine"/>).
    /// </summary>
    private MenuFooter WithPlanWindow(SettingsField field, AppSettingsData saved, MenuFooter footer)
    {
        if (field != SettingsField.PlanSizeLimit || ModelWindow?.Invoke() is not { } window
            || Plans.PlanText.SizeLimitWindowLine(window.Model, window.Tokens, Plans.PlanText.SizeLimitOf(saved)) is not { } line)
        {
            return footer;
        }

        return footer with { Text = footer.Text + " " + line };
    }

    /// <summary>
    /// <paramref name="footer"/> with <c>Claude Code executable</c>'s found path after its brief (2026-12-05, the user's ask), for that row alone and
    /// only with <see cref="LocateClaude"/>. It locates the value that runs: the override's while one holds, else the saved one. The lookup stats the
    /// PATH's folders, so it runs at the band's first draw and is kept for the visit, keyed by that value: an edit looks again.
    /// </summary>
    private MenuFooter WithClaudeFound(SettingsField field, MenuFooter footer)
    {
        if (field != SettingsField.ClaudeCodeExecutable || LocateClaude is not { } locate)
        {
            return footer;
        }

        bool overridden = OverriddenNow(field) is not null;
        string? value = overridden ? Effective?.Invoke().ClaudeCodeExecutable : _settings.Current.ClaudeCodeExecutable;
        if (_claudeFound is not { } kept || !string.Equals(kept.Value, value, StringComparison.Ordinal))
        {
            kept = (value, locate(value));
            _claudeFound = kept;
        }

        string line = kept.Found is { } path ? Claude.ClaudeText.ExecutableFound(path)
            : overridden ? Claude.ClaudeText.ExecutableNotFoundOverride
            : Claude.ClaudeText.ExecutableNotFound(set: !string.IsNullOrWhiteSpace(value));
        return footer with { Text = footer.Text + " " + line };
    }

    /// <summary>The flags a saved <paramref name="field"/> asks the screen for, as <see cref="ShowAsync"/> gathers them.</summary>
    private static SettingsChanges ChangesOf(SettingsField field)
    {
        var changes = SettingsChanges.None;
        if (IsLlmField(field))
        {
            changes |= SettingsChanges.Llm;
        }

        if (IsTtsField(field))
        {
            changes |= SettingsChanges.Tts;
        }

        if (IsVoiceField(field))
        {
            changes |= SettingsChanges.Voice;
        }

        if (IsWebVoiceField(field))
        {
            changes |= SettingsChanges.Tts | SettingsChanges.Voice;   // what the sessions load for the Web UI (2026-11-13)
        }

        if (field == SettingsField.LlmOfferTools)
        {
            changes |= SettingsChanges.Conversation;
        }

        if (IsMcpField(field))
        {
            changes |= SettingsChanges.Mcp;
        }

        if (IsWebUiField(field))
        {
            changes |= SettingsChanges.WebUi;
        }

        return changes;
    }

    /// <summary>
    /// One row of a search or changed page: the setting's full name padded to <paramref name="width"/>, its value, and dim after it
    /// <paramref name="tail"/> (where it lives, or its default).
    /// </summary>
    private static string FoundRow(HelpRow row, string value, int width, int valueWidth, string tail) =>
        Markup.Escape(PadCells(row.Label, width))
        + Theme.ColorMarkup(Theme.Ink, value)
        + Theme.DimMarkup(new string(' ', Math.Max(0, valueWidth - TextCells.Width(value))) + "  " + tail);

    /// <summary><paramref name="row"/>'s value as its tab shows it, plain.</summary>
    private string FoundValue(HelpRow row, AppSettingsData saved, string? located) =>
        FieldValue(row.Field, AsShown(row.Field, saved), _settings.ProfileDirectory, row.Field == SettingsField.WebBrowserPath ? located : null);

    /// <summary>The widest a search or changed page pads its value and default columns to (2026-11-24, the last-7 review's #37), and cuts them to on the pane (2026-12-07). Pinned.</summary>
    internal const int FoundValueCap = 40;

    /// <summary>
    /// The changed page's two caps (2026-12-20): its value and its <c>Default: …</c> column, so the place after them fits a 120-column window (both 40
    /// until then, and the place was cut on every row). The search, with no default column, keeps <see cref="FoundValueCap"/>. Pinned.
    /// </summary>
    internal const int ChangedValueCap = 30;
    internal const int ChangedLeadCap = 24;

    /// <summary><paramref name="text"/> padded with blanks to <paramref name="cells"/> cells; as it is when it is that wide already.</summary>
    private static string PadCells(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));

    /// <summary>
    /// The rows of a search or changed page in aligned columns (2026-11-24, the user's note): the name, the value and each tail's first
    /// part (<paramref name="lead"/>, the changed page's <c>Default: …</c>; none on the search) padded to the widest across the rows, by
    /// cell width, so the place column after them lines up. With <paramref name="cut"/> (the pane's pages) a value or lead past
    /// <see cref="FoundValueCap"/> is cut with an ellipsis, so every column holds (2026-12-07, the user's call); the band shows the value whole
    /// (<see cref="WithWholeValue"/>). Without the pane the lines print whole.
    /// </summary>
    private List<string> FoundRows(IReadOnlyList<HelpRow> rows, AppSettingsData saved, string? located, Func<HelpRow, string?> lead, Func<HelpRow, string> place, bool cut,
        int valueCap = FoundValueCap, int leadCap = FoundValueCap, int width = int.MaxValue)
    {
        var values = rows.Select(r => FoundValue(r, saved, located)).Select(v => cut ? ScreenPane.Fit(v, valueCap) : v).ToList();
        int nameWidth = rows.Count == 0 ? 0 : rows.Max(r => TextCells.Width(r.Label)) + LabelGap;
        // The padding capped (2026-11-24, the last-7 review's #37), and on the pane the value cut to it too (2026-12-07, the user's call: the
        // Docker containers, Advisor list and browser path rows pushed their own Default: out of line; the 2026-11-24 rule drew them whole).
        int valueWidth = Math.Min(values.Select(TextCells.Width).DefaultIfEmpty(0).Max(), valueCap);
        var leads = rows.Select(lead).Select(l => cut && l is not null ? ScreenPane.Fit(l, leadCap) : l).ToList();
        int leadWidth = Math.Min(leads.Select(l => l is null ? 0 : TextCells.Width(l)).DefaultIfEmpty(0).Max(), leadCap);
        // The place column only where the widest place fits whole (2026-12-20): cut short it says nothing, and the band names the place then.
        int before = nameWidth + valueWidth + 2 + (leadWidth > 0 ? leadWidth + 2 : 0);
        bool placed = !cut || PlaceFits(rows, place, before, width);
        return rows.Select((r, i) => FoundRow(r, values[i], nameWidth, valueWidth, (leads[i] is { } l ? PadCells(l, leadWidth) + "  " : "") + (placed ? place(r) : ""))).ToList();
    }

    /// <summary>Whether the widest place of <paramref name="rows"/> fits after <paramref name="before"/> cells in a list <paramref name="width"/> cells wide. Pure.</summary>
    private static bool PlaceFits(IReadOnlyList<HelpRow> rows, Func<HelpRow, string> place, int before, int width) =>
        rows.Count == 0 || before + rows.Max(r => TextCells.Width(place(r))) <= width - TextCells.Width(MenuPane.NoPointer);

    /// <summary>
    /// <paramref name="footer"/> with <paramref name="value"/> whole on its first rows when the row cut it (wider than <paramref name="valueCap"/>,
    /// 2026-12-07); as it is otherwise, and for a band that lists the value already (<see cref="MenuFooter.KeepLines"/>, Advisor list's). A
    /// <paramref name="lead"/> the row cut too (the changed page's <c>Default: …</c>, 2026-12-08, review fix #16) goes whole on the next line of
    /// those rows (<see cref="MenuFooter.Lead"/>, whose rows are kept first, review #12), in place of the band's last line, which cut it to one row.
    /// </summary>
    internal static MenuFooter? WithWholeValue(MenuFooter? footer, string value, string? lead = null, int valueCap = FoundValueCap, int leadCap = FoundValueCap)
    {
        if (footer is null || footer.KeepLines)
        {
            return footer;
        }

        bool valueCut = TextCells.Width(value) > valueCap;
        bool leadCut = lead is not null && TextCells.Width(lead) > leadCap;
        if (!valueCut && !leadCut)
        {
            return footer;
        }

        if (!leadCut)
        {
            return footer with { First = value };
        }

        return footer with { First = valueCut ? value : null, Lead = lead, Last = null };
    }

    /// <summary><paramref name="footer"/> opening with the row's tab when the list had no room for its column (2026-12-20); as it is otherwise. Pure.</summary>
    internal static MenuFooter? WithPlace(MenuFooter? footer, string? place) =>
        footer is null || place is null ? footer : footer with { Text = place + ". " + footer.Text };

    /// <summary>A changed row's lead, its default (<c>Default: …</c>), as the row and the band both show it.</summary>
    private static string ChangedLead(HelpRow row) => DefaultLabel + HelpLocation.Default(row.Field);

    /// <summary>The pane label a <see cref="HelpRow.Pane"/> stands for, the glyph and its space as the crumbs have them (2026-11-24).</summary>
    internal static string PaneLabel(string pane) => pane switch
    {
        "/tools" => ToolsText.Label,
        "/skills" => SkillsText.Label,
        "/mcp" => Mcp.McpText.Label,
        _ => Title,
    };

    /// <summary>
    /// The settings search (2026-10-04, the UI review: <c>/settings &lt;words&gt;</c>, or a letter typed on a settings tab): every
    /// pane's settings scored by <see cref="NeonHelp.FindSettings"/>, each row its name, value and <c>pane › tab</c>, the footer
    /// describing the highlighted one; typing refines the words (the page's filter), Enter edits the row in place as its own
    /// tab would. The first ESC clears the words, the next closes. Returns what the saves ask the screen for.
    /// </summary>
    internal async Task<SettingsChanges> SearchAsync(string query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var changes = SettingsChanges.None;
        int cursor = 0;
        string root = Root;
        Root = Title;
        try
        {
            while (true)
            {
                var saved = _settings.Current;
                var found = NeonHelp.FindSettings(query);
                string? located = _locateBrowser("");
                IReadOnlyList<string> rows = found.Count > 0
                    ? FoundRows(found, saved, located, _ => null, r => r.Pane + HelpText.PathSeparator + r.Place, _pane.Enabled)
                    : [query.Length == 0 ? Theme.DimMarkup(SearchEmptyLine) : MenuFilter.NoMatchRow(query)];
                if (!_pane.Enabled)
                {
                    // No pane on an interactive console (2026-11-24, the plan's check): the rows as lines, as other lists print without it.
                    foreach (string line in rows)
                    {
                        Flow.Notice(Markup.Remove(line));
                    }

                    return changes;
                }

                var page = new MenuPage(Crumb(SearchCrumbLabel(query)), rows, SearchKeys)
                {
                    Filter = query,
                    Placeholder = found.Count == 0,
                    Footer = (_, row) => row < found.Count ? WithWholeValue(FieldFooter(found[row].Field, _settings.Current), FoundValue(found[row], _settings.Current, located)) : null,
                };
                if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return changes;
                }

                if (pick.Filter is { } typed)
                {
                    query = typed;
                    cursor = 0;
                    continue;
                }

                cursor = pick.Row;
                if (pick.Row >= found.Count)
                {
                    continue;
                }

                var field = found[pick.Row].Field;
                if (_reply.Running && RefusedMidTurn(field))
                {
                    Sink.Notice(NotWhileReplyRunsNotice);
                    continue;
                }

                if (field == SettingsField.Profile)
                {
                    if (await PickProfileAsync(Crumb(QualifiedName(SettingsField.Profile)), SwitchKeys, close: false, cancellationToken).ConfigureAwait(false))
                    {
                        return changes | SettingsChanges.Profile;   // another profile: its settings, so the search ends
                    }

                    continue;
                }

                if (await EditAsync(field, saved, page, pick.Row, cancellationToken).ConfigureAwait(false))
                {
                    changes |= ChangesOf(field);
                    if (field == SettingsField.EmbeddedModels)
                    {
                        return changes;   // a use or an install: the screen takes the model from here, as from the tab
                    }
                }

                if (TakeProfileSwitched())
                {
                    return changes | SettingsChanges.Profile;   // an advisor's Switch to profile (2026-11-22): its settings now, so the search ends
                }

                if (_embeddedLlmCleared)
                {
                    _embeddedLlmCleared = false;
                    changes |= SettingsChanges.Llm;
                }
            }
        }
        finally
        {
            Root = root;
        }
    }

    /// <summary>
    /// <c>/settings changed</c> (2026-10-04, the UI review): every setting of every pane whose value is not a fresh profile's
    /// (<see cref="IsChanged"/>), its value and its default; Enter edits the row, R (the title row's button) puts it back to the
    /// default (<see cref="ResetToDefault"/>). Returns what the saves ask the screen for.
    /// </summary>
    internal async Task<SettingsChanges> ChangedAsync(CancellationToken cancellationToken)
    {
        var changes = SettingsChanges.None;
        int cursor = 0;
        string root = Root;
        Root = Title;
        try
        {
            while (true)
            {
                var saved = _settings.Current;
                var changed = HelpLocation.Rows.Where(r => IsChanged(r.Field, saved, _settings.ProfileDirectory)).ToList();
                string? located = _locateBrowser("");
                // A labeled heading per pane, in HelpLocation.Rows' order (2026-11-24, the user's pick), so each tail drops the pane; the
                // columns aligned across the whole list. The cursor stays an item (a changed row); headings map to -1.
                var found = FoundRows(changed, saved, located, ChangedLead, r => r.Place, _pane.Enabled, ChangedValueCap, ChangedLeadCap, _pane.Enabled ? _pane.ListWidth(side: false) + 1 : int.MaxValue);
                bool placed = found.Count == 0 || found[0].Contains(Markup.Escape(changed[0].Place), StringComparison.Ordinal);
                var rows = new List<string>();
                var headings = new HashSet<int>();
                var items = new List<int>();   // the changed row each page row is, -1 for a heading or the blank over it
                foreach (var pane in changed.Select((r, i) => (r.Pane, Index: i)).GroupBy(p => p.Pane))
                {
                    if (rows.Count > 0)
                    {
                        rows.Add("");   // a blank row over a heading that follows rows (2026-12-20)
                        items.Add(-1);
                    }

                    headings.Add(rows.Count);
                    rows.Add(SectionRule.Markup(PaneLabel(pane.Key), pane.Count().ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    items.Add(-1);
                    foreach (var one in pane)
                    {
                        rows.Add(found[one.Index]);
                        items.Add(one.Index);
                    }
                }

                if (changed.Count == 0)
                {
                    rows.Add(Theme.DimMarkup(NothingChangedLine));
                    items.Add(-1);
                }

                if (!_pane.Enabled)
                {
                    // No pane on an interactive console (2026-11-24, the plan's check): the rows under their pane headings as lines.
                    for (int i = 0; i < rows.Count; i++)
                    {
                        Flow.Notice(headings.Contains(i) ? Markup.Remove(rows[i]) : "  " + Markup.Remove(rows[i]));
                    }

                    return changes;
                }

                int ItemOf(int row) => row >= 0 && row < items.Count ? items[row] : -1;
                var page = new MenuPage(Crumb(ChangedLabel), rows, ChangedKeys)
                {
                    Buttons = changed.Count > 0 ? [new MenuButton(ResetButton, ResetKey)] : null,
                    Placeholder = changed.Count == 0,
                    Headings = headings.Count > 0 ? headings : null,
                    Footer = (_, row) => ItemOf(row) is >= 0 and var at ? WithPlace(WithWholeValue(WithClaudeFound(changed[at].Field, FieldFooter(changed[at].Field)), FoundValue(changed[at], saved, located), ChangedLead(changed[at]), ChangedValueCap, ChangedLeadCap), placed ? null : changed[at].Place) : null,
                };
                int start = changed.Count == 0 ? 0 : items.IndexOf(Math.Clamp(cursor, 0, changed.Count - 1));
                if (await _pane.PickAsync(page, start, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return changes;
                }

                int item = ItemOf(pick.Row);
                if (item < 0 || item >= changed.Count)
                {
                    continue;
                }

                cursor = item;
                var field = changed[item].Field;
                if (_reply.Running && RefusedMidTurn(field))
                {
                    Sink.Notice(NotWhileReplyRunsNotice);
                    continue;
                }

                if (pick.Button >= 0 ? ResetToDefault(field) : await EditAsync(field, saved, page, pick.Row, cancellationToken).ConfigureAwait(false))
                {
                    changes |= ChangesOf(field);
                }

                if (TakeProfileSwitched())
                {
                    return changes | SettingsChanges.Profile;   // an advisor's Switch to profile (2026-11-22): another profile's changes now
                }
            }
        }
        finally
        {
            Root = root;
        }
    }

    /// <summary>
    /// <paramref name="field"/> put back to its default, saved with its row's notice: every property of the profile whose fresh
    /// value moves the row as the menu shows it, copied from a fresh <see cref="AppSettingsData"/> through the source-generated
    /// property accessors (no table to keep, no reflection). False when the row already reads its default.
    /// </summary>
    internal bool ResetToDefault(SettingsField field)
    {
        var current = _settings.Current;
        // Skill editor is a row over ToolsDisabled (2026-11-30): its default is skill_editor off that list, the other switched-off tools kept.
        if (field is SettingsField.SkillEditor or SettingsField.CommandEditor)
        {
            if (IsOn(field, current))
            {
                return Unchanged();
            }

            Apply(field, data => SetToggle(field, data, on: true));
            return true;
        }

        var properties = DefaultingProperties(field, current, _settings.ProfileDirectory);
        if (properties.Count == 0)
        {
            return Unchanged();
        }

        var fresh = new AppSettingsData();
        Apply(field, data =>
        {
            foreach (var property in properties)
            {
                property.Set!(data, property.Get!(fresh));
            }
        });
        return true;
    }

    /// <summary>The profile's properties that, put back to a fresh profile's value one at a time, change how <paramref name="field"/>'s row reads. Pure.</summary>
    internal static IReadOnlyList<System.Text.Json.Serialization.Metadata.JsonPropertyInfo> DefaultingProperties(SettingsField field, AppSettingsData current, string profileDirectory)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!IsChanged(field, current, profileDirectory))
        {
            return [];
        }

        var fresh = new AppSettingsData();
        string have = FieldValue(field, current, profileDirectory);
        var found = new List<System.Text.Json.Serialization.Metadata.JsonPropertyInfo>();
        foreach (var property in SettingsJsonContext.Default.AppSettingsData.Properties)
        {
            if (property.Get is null || property.Set is null)
            {
                continue;
            }

            var trial = AppSettings.Copy(current);
            property.Set(trial, property.Get(fresh));
            if (!string.Equals(FieldValue(field, trial, profileDirectory), have, StringComparison.Ordinal))
            {
                found.Add(property);
            }
        }

        return found;
    }
}
