using System.Globalization;
using NeonSidekick.Sqlite;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The SQLite tab of <c>/tools</c> (2026-10-04), the MySQL tab's rows over <c>sqlite.json</c>: the default pick, the offered
/// checklist, the two edit rows, and <c>SQLite add database</c> — the MySQL wizard's shape cut to what a file needs (no host, no
/// password): which file, the name, the database file, the description, then a summary that opens the draft read-only (how many
/// tables) and saves it. The SQL tab's labels and range wording serve where the words are the same.
/// </summary>
internal sealed partial class SettingsMenu
{

    /// <summary>The value of <c>SQLite databases</c>: how many of the named databases the profile offers, <c>none of N</c> before any is ticked. Pinned.</summary>
    public static string SqliteOfferedValue(IReadOnlyList<string>? offered, SqliteCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Databases.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Databases.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>One row of the <c>SQLite mode</c> pick: the name padded past <c>read-write</c>, then its hint, dim. Pinned.</summary>
    public static string SqliteModeLabel(string name) => Markup.Escape(name.PadRight(12)) + Theme.DimMarkup(SqliteModes.Describe(name));

    /// <summary>
    /// The <c>SQLite mode</c> pick (2026-10-05, the <c>Screen capture ask</c> picker's shape): each mode with its hint, the
    /// saved one under the cursor; true when a pick changed it. Read at every call, so the next one goes by it.
    /// </summary>
    private async Task<bool> PickSqliteModeAsync(Settings.AppSettingsData saved, CancellationToken cancellationToken)
    {
        var values = SqliteModes.Names;
        var rows = values.Select(SqliteModeLabel).ToList();
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SqliteMode)), rows, PickKeys);
        int at = Math.Max(0, Array.FindIndex(values, v => string.Equals(v, saved.SqliteMode?.Trim(), StringComparison.OrdinalIgnoreCase)));
        int? picked = await PickAsync(page, at, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index || index >= values.Length)
        {
            return LeftAsIs();
        }

        string value = values[index];
        Apply(SettingsField.SqliteMode, d => d.SqliteMode = value);
        return true;
    }

    /// <summary>
    /// The value of <c>SQLite statements allowed</c> (later on 2026-10-05): the ticked kinds by name while three or fewer (the default's three), else how many,
    /// <c>none</c> with none; while the mode is not read-write it says the list is unused till then. Pinned.
    /// </summary>
    public static string SqliteStatementsValue(IReadOnlyList<string>? saved, string? mode)
    {
        var kinds = SqliteStatementKinds.Resolve(saved);
        string list = kinds.Count == 0 ? "none"
            : kinds.Count <= 3 ? string.Join(", ", kinds.Select(SqliteStatementKinds.Title))
            : kinds.Count.ToString(CultureInfo.InvariantCulture) + " of " + SqliteStatementKinds.Names.Length.ToString(CultureInfo.InvariantCulture);
        return SqliteModes.TryParse(mode, out var parsed) && parsed == SqliteMode.ReadWrite ? list : list + " (used under read-write)";
    }

    /// <summary>One row of the <c>SQLite statements allowed</c> checklist: the mark, the kind, its statements dim. Pinned.</summary>
    public static string SqliteStatementRow(SqliteStatementKind kind, bool on) =>
        Markup.Escape((on ? "[x] " : "[ ] ") + SqliteStatementKinds.Title(kind).PadRight(20)) + Theme.DimMarkup(SqliteStatementKinds.Statements(kind));

    /// <summary>
    /// <c>SQLite statements allowed</c> (later on 2026-10-05, the user's ask), the Docker containers checklist's shape over the eight
    /// kinds: Enter or Space flips one, A all, N none, D the default (2026-10-05, the user's ask: Show toolbar's button), until ESC.
    /// Saved as the kinds' words in menu order. True when anything changed.
    /// </summary>
    private async Task<bool> EditSqliteStatementsAsync(CancellationToken cancellationToken)
    {
        var kinds = Enum.GetValues<SqliteStatementKind>();
        bool changed = false;
        int cursor = 0;
        var filter = new ChecklistFilter();   // typed to narrow the rows (2026-12-23), kept across the passes
        while (true)
        {
            var on = SqliteStatementKinds.Resolve(_settings.Current.SqliteStatementsAllowed).ToHashSet();
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.SqliteStatementsAllowed)), kinds.Select(k => SqliteStatementRow(k, on.Contains(k))).ToList(), DefaultToggleKeys) { SpaceToggles = true };
            var picked = await PickFilteredChecklistAsync(page, PlainRows(page.Rows), Math.Min(cursor, kinds.Length - 1), filter, cancellationToken, DefaultChecklistButtons).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            if (pick.Row < 0 && pick.Button < 0)
            {
                continue;   // the no-match row
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            // The default resets the whole list; all and none act on the rows the filter shows (2026-12-23).
            var next = pick.Button == DefaultsIndex ? SqliteStatementKinds.Resolve(SqliteStatementKinds.Default()).ToList() : ChecklistNext(kinds, on, pick);
            if (next.Count == on.Count && next.All(on.Contains))
            {
                continue;
            }

            var words = next.Select(SqliteStatementKinds.NameOf).ToList();
            Apply(SettingsField.SqliteStatementsAllowed, d => d.SqliteStatementsAllowed = words);
            changed = true;
        }
    }

    // ── Edit in SQLite databases ───────────────────────────────────────────

    /// <summary>The wizard's rows, one per <see cref="SqliteWizardStep"/> before the summary. Pinned.</summary>
    public static readonly IReadOnlyList<string> SqliteWizardLabels = ["File", "Name", "Database file", "Description"];

    public const string SqliteWizardFileQuestion = "Which sqlite.json: this profile's or the global one?";
    public const string SqliteWizardNameQuestion = "Its name: what the model passes as \"database\" and %name picks on the input line.";
    public static string SqliteWizardPathQuestion => OperatingSystem.IsMacOS()   // a Mac's own example path, 2026-10-06
        ? "The database file: a full path (/Users/you/data/app.db), or one relative to sqlite.json's folder."
        : "The database file: a full path (D:\\data\\app.db), or one relative to sqlite.json's folder.";
    public const string SqliteWizardDescriptionQuestion = "What the database holds, in your words (optional): the model reads it to pick one.";
    public const string SqliteWizardSummaryCaption = "Test opens the database read-only without saving. Enter on a row to change it.";   // two short sentences since 2026-11-28 (the user's pick: "Check the …: …; Enter on a row below changes it." until then)
    public const string SqliteWizardSaveHiddenRow = "Save, hidden from the model until you offer it in SQLite databases";
    public const string SqliteWizardTestRow = "Test the database";
    public const string SqliteWizardPathRequired = "A file is required.";

    public static string SqliteWizardTestOk(string name, int tables) =>
        $"Opened '{name}' read-only: {Sql.SqlText.Count(tables, "table or view", "tables and views")}.";

    public static string SqliteWizardAdded(string name, string path) => $"Added '{name}' to {path}.";

    public static string SqliteWizardAddFailed(string name, string reason) => $"Could not add '{name}': {reason}.";

    public static string SqliteWizardChanged(string name, string path) => $"Saved '{name}' in {path}.";   // 2026-10-05, the wizard's edit

    public static string SqliteWizardChangeFailed(string name, string reason) => $"Could not save '{name}': {reason}.";

    internal enum SqliteWizardStep
    {
        File,
        Name,
        Path,
        Description,
        Summary,
    }

    private sealed class SqliteDraft
    {
        public bool Global { get; set; }

        public string Name { get; set; } = "";

        /// <summary>An edit's entry name in its file (2026-10-05); null for a new database.</summary>
        public string? Original { get; init; }

        /// <summary>An edit's stamp as it opened (2026-11-26, <see cref="ConnectionStamp"/>): what the unsaved-changes question compares.</summary>
        public string? Opened { get; set; }

        public SqliteDatabaseConfig Config { get; init; } = new();
    }

    /// <summary>An edit's draft as it would be written, no password in it (<see cref="ConnectionStamp"/>, 2026-11-26).</summary>
    private static string SqliteWizardStamp(SqliteDraft draft) =>
        ConnectionStamp(draft.Name, draft.Global, draft.Config, SqliteJsonContext.Default.SqliteDatabaseConfig, _ => { });

    /// <summary>Whether an edit has changes Save would write (2026-11-26, the unsaved-changes question). A new entry never is.</summary>
    private static bool SqliteWizardDirty(SqliteDraft draft) =>
        draft.Original is not null && (!string.Equals(SqliteWizardStamp(draft), draft.Opened, StringComparison.Ordinal));

    private string SqliteWizardPath(bool global) =>
        global ? SqliteConfigFile.GlobalPath(_settings.StorageDirectory) : SqliteConfigFile.ProfilePath(_settings.ProfileDirectory);

    private string SqliteWizardTitle => Crumb(QualifiedName(SettingsField.SqliteDatabasesOffered));

    private string SqliteWizardValue(SqliteWizardStep step, SqliteDraft draft) => step switch
    {
        SqliteWizardStep.File => SqlWizardFileRow(draft.Global, SqliteWizardPath(draft.Global)),
        SqliteWizardStep.Name => draft.Name.Length == 0 ? SqlWizardUnset : draft.Name,
        SqliteWizardStep.Path => string.IsNullOrWhiteSpace(draft.Config.Path) ? SqlWizardUnset : draft.Config.Path.Trim(),
        _ => string.IsNullOrWhiteSpace(draft.Config.Description) ? SqlWizardUnset : draft.Config.Description.Trim(),
    };

    private List<string> SqliteWizardRows(SqliteDraft draft)
    {
        int width = SqliteWizardLabels.Max(l => l.Length) + 2;
        return SqliteWizardLabels.Select((label, i) => Markup.Escape(label.PadRight(width) + SqliteWizardValue((SqliteWizardStep)i, draft))).ToList();
    }

    /// <summary>The wizard: its steps in order, ESC one back (before the first — the File page, or an edit's Name: null), a change from the summary back to it. True when a setting changed.</summary>
    private async Task<bool?> RunSqliteWizardAsync(SqliteDraft draft, CancellationToken cancellationToken)
    {
        var step = draft.Original is null ? SqliteWizardStep.File : SqliteWizardStep.Summary;   // an edit opens on its summary (2026-10-05)
        bool fromSummary = draft.Original is not null;
        SqliteWizardStep? back = null;   // the summary row just changed, for its cursor (2026-11-26, the user's report)
        while (true)
        {
            if (step == SqliteWizardStep.Summary)
            {
                var (done, changed, edit) = await SqliteWizardSummaryAsync(draft, back, cancellationToken).ConfigureAwait(false);
                back = edit;
                if (done)
                {
                    return changed;
                }

                if (edit is null && draft.Original is not null)
                {
                    return null;   // an edit's ESC on its summary: back to the list
                }

                step = edit ?? SqliteWizardStep.Description;
                fromSummary = edit is not null;
                continue;
            }

            if (await SqliteWizardStepAsync(step, draft, cancellationToken).ConfigureAwait(false))
            {
                step = fromSummary ? (draft.Name.Length == 0 ? SqliteWizardStep.Name : string.IsNullOrWhiteSpace(draft.Config.Path) ? SqliteWizardStep.Path : SqliteWizardStep.Summary) : step + 1;
                fromSummary = fromSummary && step != SqliteWizardStep.Summary;
                continue;
            }

            if (fromSummary)
            {
                step = SqliteWizardStep.Summary;
                fromSummary = false;
                continue;
            }

            if (step == (draft.Original is null ? SqliteWizardStep.File : SqliteWizardStep.Name))
            {
                return null;
            }

            step--;
        }
    }

    private async Task<bool> SqliteWizardStepAsync(SqliteWizardStep step, SqliteDraft draft, CancellationToken cancellationToken)
    {
        switch (step)
        {
            case SqliteWizardStep.File:
            {
                var page = new MenuPage(SqliteWizardTitle, new[] { SqlWizardFileRow(false, SqliteWizardPath(false)), SqlWizardFileRow(true, SqliteWizardPath(true)) }.Select(Markup.Escape).ToList(), PickKeys) { Caption = SqliteWizardFileQuestion };
                if (!_pane.Enabled)
                {
                    Flow.Notice(SqliteWizardFileQuestion);
                }

                if (await PickAsync(page, draft.Global ? 1 : 0, cancellationToken).ConfigureAwait(false) is not { } picked)
                {
                    return false;
                }

                draft.Global = picked == 1;
                return true;
            }

            case SqliteWizardStep.Name:
                return await SqliteWizardTypeAsync(step, draft, SqliteWizardNameQuestion, draft.Name, allowEmpty: false, text =>
                {
                    string name = text.Trim();
                    if (name.Length == 0)
                    {
                        return SqlWizardNameRequired;
                    }

                    if (name.Any(char.IsWhiteSpace))
                    {
                        return SqlWizardNameSpaces;
                    }

                    string path = SqliteWizardPath(draft.Global);
                    if (SqliteConfigFile.Load(path).Named(name) is { } taken && !string.Equals(taken.Name, draft.Original, StringComparison.OrdinalIgnoreCase))
                    {
                        return SqlWizardNameTaken(name, path);
                    }

                    draft.Name = name;
                    return null;
                }, cancellationToken).ConfigureAwait(false);

            case SqliteWizardStep.Path:
                return await SqliteWizardTypeAsync(step, draft, SqliteWizardPathQuestion, draft.Config.Path ?? "", allowEmpty: false, text =>
                {
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return SqliteWizardPathRequired;
                    }

                    draft.Config.Path = text.Trim().Trim('"');
                    return null;
                }, cancellationToken).ConfigureAwait(false);

            default:
                return await SqliteWizardTypeAsync(step, draft, SqliteWizardDescriptionQuestion, draft.Config.Description ?? "", allowEmpty: true, text =>
                {
                    draft.Config.Description = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                    return null;
                }, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> SqliteWizardTypeAsync(SqliteWizardStep step, SqliteDraft draft, string question, string initial, bool allowEmpty, Func<string, string?> accept, CancellationToken cancellationToken)
    {
        while (true)
        {
            InputResult result;
            if (_pane.Enabled)
            {
                var page = new MenuPage(SqliteWizardTitle, SqliteWizardRows(draft), EditKeys) { Caption = question };
                result = await _pane.EditAsync(page, (int)step, _input, initial, allowEmpty, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                Flow.Notice(PromptTitle(SqliteWizardLabels[(int)step] + " · " + question, EditKeys));
                result = await _input.ReadAsync(initial, remember: false, allowEmpty: allowEmpty, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
            }

            if (result is not InputResult.Submitted submitted)
            {
                return false;
            }

            if (accept(submitted.Text) is not { } error)
            {
                return true;
            }

            Sink.Error(error);
            initial = submitted.Text;
        }
    }

    private async Task<(bool Done, bool Changed, SqliteWizardStep? Edit)> SqliteWizardSummaryAsync(SqliteDraft draft, SqliteWizardStep? back, CancellationToken cancellationToken)
    {
        // Whether the entry is offered now (2026-11-26): the unsaved-changes question's Save keeps it so.
        bool offered = ConnectionWizardStartCursor(draft.Original, _settings.Current.SqliteDatabasesOffered) == 0;
        int cursor = offered ? 0 : 1;
        while (true)
        {
            string[] actions = [SqlWizardSaveOfferedRow, SqliteWizardSaveHiddenRow, SqliteWizardTestRow, SqlWizardCancelRow];
            var ruled = ConnectionWizardSummaryRows(actions, SqliteWizardRows(draft));
            if (back is { } row)
            {
                cursor = actions.Length + (int)row;   // back on the row just changed (2026-11-26, the user's report: it jumped to a save row)
                back = null;
            }

            var rows = ruled.Rows;
            var page = new MenuPage(SqliteWizardTitle, rows, PickKeys) { Headings = ruled.Headings, Caption = SqliteWizardSummaryCaption };
            if (!_pane.Enabled)
            {
                Flow.Notice(SqliteWizardSummaryCaption);
            }

            if (await PickAsync(page, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false) is not { } pickedRow)
            {
                var escLeave = await ConnectionWizardLeaveAsync(false, draft.Original, SqliteWizardDirty(draft), "database", () => SqliteWizardSave(draft, offer: offered), cancellationToken).ConfigureAwait(false);
                if (escLeave.Stay)
                {
                    continue;
                }

                return escLeave.Saved is { } escSaved ? (true, escSaved, null) : (false, false, null);
            }

            int picked = ruled.ItemOf(pickedRow);
            if (picked < 0)
            {
                continue;
            }

            cursor = picked;
            if (picked >= actions.Length)
            {
                var edit = (SqliteWizardStep)(picked - actions.Length);
                if (edit == SqliteWizardStep.File && draft.Original is not null)
                {
                    continue;   // an edit's file is fixed
                }

                return (false, false, edit);
            }

            if (picked == 2)
            {
                await SqliteWizardTestAsync(draft, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (picked == 3)
            {
                var cancelLeave = await ConnectionWizardLeaveAsync(true, draft.Original, SqliteWizardDirty(draft), "database", () => SqliteWizardSave(draft, offer: offered), cancellationToken).ConfigureAwait(false);
                if (cancelLeave.Stay)
                {
                    continue;
                }

                return (true, cancelLeave.Saved ?? false, null);
            }

            if (SqliteWizardSave(draft, offer: picked == 0) is { } changed)
            {
                return (true, changed, null);
            }
        }
    }

    /// <summary>The draft opened read-only, nothing written: how many tables and views, or why it did not open; a failure still lets it be saved.</summary>
    private async Task SqliteWizardTestAsync(SqliteDraft draft, CancellationToken cancellationToken)
    {
        if (draft.Config.Problem is { } problem)
        {
            Sink.Error(problem);
            return;
        }

        var named = new SqliteNamedDatabase(draft.Name.Length == 0 ? "draft" : draft.Name, draft.Config, SqliteWizardPath(draft.Global));
        var run = await Task.Run(() => SqliteAccess.Run(new SqliteTarget(named.Name, named.FullPath), [SqliteCatalogQueries.Count], [], 1, _settings.Current.SqliteQueryTimeoutSeconds, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (run.Outcome != Sql.SqlOutcome.Ok)
        {
            Sink.Error(SqliteText.Error(run));
            return;
        }

        int count = run.Grids is [{ Rows: [var row, ..] }, ..] && int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        Sink.Notice(SqliteWizardTestOk(named.Name, count));
    }

    /// <summary>Writes the draft (an add, or an edit's replace), then the offered list (<see cref="ConnectionOfferedAfterSave"/>). Null when nothing was written.</summary>
    private bool? SqliteWizardSave(SqliteDraft draft, bool offer)
    {
        Func<string, string, string> failed = draft.Original is null ? SqliteWizardAddFailed : SqliteWizardChangeFailed;
        if (draft.Name.Length == 0 || draft.Config.Problem is not null)
        {
            Sink.Error(failed(draft.Name, (draft.Name.Length == 0 ? SqliteWizardLabels[1] : SqliteWizardLabels[2]) + " is not set"));
            return null;
        }

        string path = SqliteWizardPath(draft.Global);
        if ((draft.Original is { } original ? SqliteConfigFile.ReplaceDatabase(path, original, draft.Name, draft.Config) : SqliteConfigFile.AddDatabase(path, draft.Name, draft.Config)) is { } error)
        {
            Sink.Error(failed(draft.Name, error));
            return null;
        }

        Sink.Notice(draft.Original is null ? SqliteWizardAdded(draft.Name, path) : SqliteWizardChanged(draft.Name, path));
        return ApplyOfferedAfterSave(SettingsField.SqliteDatabasesOffered, _settings.Current.SqliteDatabasesOffered, draft.Original, draft.Name, offer, (d, next) => d.SqliteDatabasesOffered = next);
    }
}
