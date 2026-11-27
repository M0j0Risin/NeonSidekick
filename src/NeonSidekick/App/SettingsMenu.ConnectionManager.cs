using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The connection managers (2026-11-27, the user's ask: no entry of the database, UNC and admin families could be deleted, and each family's
/// page split its entries over an offered checklist, an add/edit wizard row and two open-the-file rows): one list per family, as
/// <c>ComfyUI workflows</c> is. The first row walks a new entry in; each entry of the profile's file and the home's follows (built-ins first,
/// then A to Z), Space offering or hiding it, <c>a</c>/<c>n</c> all or none, Del deleting it, Enter opening its actions (Edit, Test, Offer or
/// Hide, Duplicate, Rename, Move, Open the file, Delete); an entry the loader refused is listed under <c>Skipped</c> with its reason. A global
/// entry a profile entry of its name hides is still listed, dim and not offerable, so it can be edited, moved or deleted. A built-in
/// (<c>local</c>, the domain <c>current</c>) is offered and tested but never deleted, renamed, moved or copied. The splices keep the file's
/// comments (<see cref="ConnectionsFileEdit"/>); a password in Credential Manager under the entry's own name goes, moves or is copied with
/// it unless another entry of any family, in any profile, still signs in with it (<see cref="TargetInUseAnywhere"/>).
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>The list's hint (≤119 cells).</summary>
    public const string ConnectionManagerKeys = "Enter = open · Space = offer · a = all · n = none · Del = delete · Esc = back";

    /// <summary>The actions page's one action of its own: the entry's file in the editor.</summary>
    public const string ConnectionOpenFileAction = "Open the file";

    /// <summary>The scope column of a built-in entry.</summary>
    public const string ConnectionScopeBuiltIn = "built in";

    /// <summary>The note of a global entry a profile entry of its name hides.</summary>
    public const string ConnectionHiddenNote = "hidden by this profile's entry";

    public const string ConnectionRenameQuestion = "The new name.";

    public const string ConnectionDuplicateQuestion = "The copy's name.";

    /// <summary>The band of an entry that hides a global one of its name.</summary>
    public static string ConnectionHidesGlobalNote(string noun) => $"It hides the global {noun} of the same name.";

    /// <summary>Space on a hidden global entry: a name is offered once, so the profile's is the one.</summary>
    public static string ConnectionHiddenOfferNotice(string noun, string name) => $"This profile's {noun} '{name}' is the one offered: a name is offered once.";

    /// <summary>Del on a built-in.</summary>
    public static string ConnectionBuiltInNotice(string name) => $"'{name}' is built in: it can't be deleted, renamed, moved or copied.";

    /// <summary>
    /// Delete's question: the entry, its file, what happens to its password (<paramref name="password"/>, one of the <c>ConnectionPassword…</c>
    /// sentences or empty) and the global entry it uncovers.
    /// </summary>
    public static string ConnectionDeleteQuestion(string noun, string name, string path, string password, bool uncovers) =>
        $"Delete {noun} '{name}' from {path}?" + password + (uncovers ? $" The global {noun} '{name}' shows in its place." : "");

    public static string ConnectionPasswordGoes(string target) => $" Its password in {SqlText.CredentialStore} ({target}) goes too.";

    public static string ConnectionPasswordInUse(string target) => $" Its password in {SqlText.CredentialStore} ({target}) stays: another entry signs in with it.";

    public static string ConnectionPasswordUnreadable(string target, string file) =>
        $" Its password in {SqlText.CredentialStore} ({target}) stays: {file} can't be read to check who else uses it.";

    public static string ConnectionPasswordNamed(string target) => $" Its password in {SqlText.CredentialStore} ({target}) stays: it is a credential you named.";

    public static string ConnectionDeletedNotice(string noun, string name, string path) => $"Deleted {noun} '{name}' from {path}.";

    public static string ConnectionPasswordRemovedNotice(string target) => $"Removed its password from {SqlText.CredentialStore} ({target}).";

    /// <summary>A password not let go after a rename or a move away: still read by another entry, or a file that can't be read to tell.</summary>
    public static string ConnectionPasswordKeptNotice(string target, string? unreadable) => unreadable is null
        ? $"Kept the password in {SqlText.CredentialStore} ({target}): another entry signs in with it."
        : $"Kept the password in {SqlText.CredentialStore} ({target}): {unreadable} can't be read to check who else uses it.";

    public static string ConnectionPasswordMovedNotice(string from, string to) => $"Moved its password in {SqlText.CredentialStore} from {from} to {to}.";

    public static string ConnectionPasswordCopiedNotice(string to) => $"Copied its password in {SqlText.CredentialStore} to {to}.";

    /// <summary>A rename or copy refused: the password's new name is another entry's.</summary>
    public static string ConnectionTargetTaken(string target) => $"another entry signs in with {target} in {SqlText.CredentialStore}; pick another name";

    public static string ConnectionDeleteUncoveredNotice(string noun, string name) => $"The global {noun} '{name}' takes its place, offered as before.";

    public static string ConnectionRenamedNotice(string noun, string from, string to, bool global) =>
        $"Renamed {noun} '{from}' to '{to}'." + (global ? " Other profiles that offered it no longer do." : "");

    public static string ConnectionRenameUncoveredNotice(string noun, string name) => $"The global {noun} '{name}' shows again, not offered here.";

    public static string ConnectionDuplicatedNotice(string noun, string from, string to) => $"Copied {noun} '{from}' as '{to}', not offered yet.";

    public static string ConnectionMovedNotice(string noun, string name, bool global) =>
        global ? $"Moved {noun} '{name}' to the global file: every profile sees it now." : $"Moved {noun} '{name}' to this profile: other profiles no longer see it.";

    public static string ConnectionGoneNotice(string noun, string name) => $"The {noun} '{name}' is no longer in its file.";

    public static string ConnectionSkippedBand(string path, string reason) => $"{path}: {reason}";

    /// <summary>A new entry left unsaved (its File page's ESC, or its Cancel's yes): "No connection added.", as each wizard's own constant reads.</summary>
    public static string ConnectionNoneAddedNotice(string noun) => $"No {noun} added.";

    public static string ConnectionOpenedNotice(string path) => $"Opened {path} in the editor; the tools read it at their next call.";

    /// <summary>A usable entry of one file (or a built-in): its name, the family's own object for it, and the dim note its row shows.</summary>
    internal sealed record ConnectionListed(string Name, object Entry, string Note);

    /// <summary>An entry (or a whole file) the loader refused: the name it gives, if any, and why.</summary>
    internal sealed record ConnectionProblem(string? Name, string Reason, bool WholeFile = false);

    /// <summary>
    /// One family's manager (2026-11-27): what the generic list needs from it. The entries are read one file at a time (<see cref="Usable"/>,
    /// <see cref="Problems"/>), so each knows where it lives; the family's own wizard, test and offered rule do the rest.
    /// </summary>
    internal sealed class ConnectionManagerSpec
    {
        /// <summary>The manager's row: the family's offered field.</summary>
        public required SettingsField Field { get; init; }

        /// <summary>What an entry is called ("connection", "database", "share", "computer", "domain"), in the rows, texts and refusals.</summary>
        public required string Noun { get; init; }

        /// <summary>The key the file's entries sit under.</summary>
        public required string Section { get; init; }

        /// <summary>The family's file name (<c>sql.json</c>), for every profile's file in <see cref="TargetInUseAnywhere"/>.</summary>
        public required string FileName { get; init; }

        /// <summary>A fresh file's text, for an add to a file not there yet.</summary>
        public required string EmptyText { get; init; }

        /// <summary>The family's own Credential Manager names (<c>NeonSidekick/sql/</c>); null for a family with no password (SQLite, DuckDB).</summary>
        public string? CredentialPrefix { get; init; }

        /// <summary>The profile's file (false) or the home's (true).</summary>
        public required Func<bool, string> PathOf { get; init; }

        /// <summary>The usable entries of one file.</summary>
        public required Func<string, IReadOnlyList<ConnectionListed>> Usable { get; init; }

        /// <summary>What one file's load refused.</summary>
        public required Func<string, IReadOnlyList<ConnectionProblem>> Problems { get; init; }

        /// <summary>The built-ins (<c>local</c>, AD's <c>current</c>), listed first; a file entry of the name stands for it.</summary>
        public IReadOnlyList<ConnectionListed> BuiltIns { get; init; } = [];

        /// <summary>Whether a built-in with no file entry opens in the wizard (AD's <c>current</c> doesn't: it is this machine's domain).</summary>
        public bool EditsBuiltIn { get; init; } = true;

        /// <summary>The offered list as saved (null: never set).</summary>
        public required Func<AppSettingsData, IReadOnlyList<string>?> Saved { get; init; }

        public required Action<AppSettingsData, List<string>> Write { get; init; }

        /// <summary>The names offered now, of <c>listed</c> (each usable name once), by the family's rule for a null list.</summary>
        public required Func<IReadOnlyList<string>?, IReadOnlyList<string>, IReadOnlySet<string>> On { get; init; }

        /// <summary>The family's wizard on an entry (its summary, prefilled) or a new one (null): whether a setting changed, or null for Esc.</summary>
        public required Func<ConnectionListed?, bool, CancellationToken, Task<bool?>> Wizard { get; init; }

        /// <summary>The family's test of an entry.</summary>
        public required Func<ConnectionListed, bool, CancellationToken, Task> Test { get; init; }

        /// <summary>Why a typed name can't be an entry's (the wizard's Name page rule), or null.</summary>
        public required Func<string, string?> NameProblem { get; init; }

        /// <summary>Whether a refused profile entry still hides a global one of its name (every family's load but UNC's).</summary>
        public bool RefusedHides { get; init; } = true;

        /// <summary>The list's caption: the one next step (the tools off), or none.</summary>
        public Func<string?>? Caption { get; init; }
    }

    /// <summary>One row of a manager: the new row (all null), an entry, or a skipped one.</summary>
    private sealed record ConnectionItem(ConnectionListed? Entry, bool Global, bool BuiltIn, bool FileBacked, bool Hidden, ConnectionProblem? Problem, string? Path);

    /// <summary>What a manager reads at each pass: the items in list order and the names that can be offered.</summary>
    private sealed record ConnectionState(List<ConnectionItem> Items, List<string> Listed, List<string> Present, bool Unknown);

    private bool SameFile(ConnectionManagerSpec spec) =>
        string.Equals(Path.GetFullPath(spec.PathOf(false)), Path.GetFullPath(spec.PathOf(true)), StringComparison.OrdinalIgnoreCase);

    /// <summary>Both files read: the built-ins, the entries A to Z (the profile's first for a name in both), then the skipped ones.</summary>
    private ConnectionState ConnectionRead(ConnectionManagerSpec spec)
    {
        string profile = spec.PathOf(false);
        string global = spec.PathOf(true);
        bool one = SameFile(spec);
        var profileUsable = spec.Usable(profile);
        var globalUsable = one ? [] : spec.Usable(global);
        var profileProblems = spec.Problems(profile);
        var globalProblems = one ? [] : spec.Problems(global);

        bool InProfile(string name) => profileUsable.Any(e => Same(e.Name, name)) || (spec.RefusedHides && profileProblems.Any(p => p.Name is { } n && Same(n, name)));
        var entries = profileUsable.Select(e => (e, false)).Concat(globalUsable.Select(e => (e, true))).ToList();
        var items = new List<ConnectionItem> { new(null, false, false, false, false, null, null) };
        var backing = new HashSet<ConnectionListed>(ReferenceEqualityComparer.Instance);
        foreach (var builtIn in spec.BuiltIns)
        {
            // A file entry of a built-in's name stands for it (the profile's first); a second one of the name is listed as any entry.
            var backed = entries.FirstOrDefault(e => Same(e.e.Name, builtIn.Name));
            if (backed.e is { } file)
            {
                backing.Add(file);
                items.Add(new ConnectionItem(file, backed.Item2, true, true, false, null, spec.PathOf(backed.Item2)));
            }
            else
            {
                items.Add(new ConnectionItem(builtIn, false, true, false, false, null, null));
            }
        }

        foreach (var (entry, isGlobal) in ByName(entries.Where(e => !backing.Contains(e.e)).ToList(), e => e.e.Name))
        {
            items.Add(new ConnectionItem(entry, isGlobal, false, true, isGlobal && InProfile(entry.Name), null, spec.PathOf(isGlobal)));
        }

        items.AddRange(profileProblems.Select(p => new ConnectionItem(null, false, false, true, false, p, profile)));
        items.AddRange(globalProblems.Select(p => new ConnectionItem(null, true, false, true, false, p, global)));
        var listed = items.Where(i => i.Entry is not null && !i.Hidden).Select(i => i.Entry!.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var present = profileProblems.Concat(globalProblems).Select(p => p.Name).OfType<string>().ToList();
        bool unknown = profileProblems.Concat(globalProblems).Any(p => p.WholeFile);
        return new ConnectionState(items, listed, present, unknown);
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A family's list (its offered field's Enter, and its page's offered button). True when anything changed: a tick, an entry written,
    /// renamed, moved or deleted.
    /// </summary>
    private async Task<bool> EditConnectionsAsync(ConnectionManagerSpec spec, CancellationToken cancellationToken)
    {
        bool changed = false;
        string? follow = null;
        bool? followGlobal = null;
        int cursor = 1;
        while (true)
        {
            var state = ConnectionRead(spec);
            changed |= PruneStale(spec.Field, spec.Saved(_settings.Current),
                state.Unknown ? [] : OfferedNames.Stale(spec.Saved(_settings.Current), state.Listed, state.Present, StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase, spec.Write);
            var on = spec.On(spec.Saved(_settings.Current), state.Listed);
            var items = state.Items;
            if (follow is not null)
            {
                int at = items.FindIndex(i => i.Entry is { } e && Same(e.Name, follow) && (followGlobal is null || i.Global == followGlobal));
                at = at >= 0 ? at : items.FindIndex(i => i.Entry is { } e && Same(e.Name, follow));
                cursor = at >= 0 ? at : cursor;
                follow = null;
                followGlobal = null;
            }

            cursor = Math.Clamp(cursor, 0, items.Count - 1);
            var rows = ConnectionRows(items, on);
            var ruled = RuledRows.Of([[Markup.Escape(ConnectionWizardNewRow(spec.Noun))], rows.Entries, rows.Skipped], [null, null, ComfySkippedHeading]);
            var page = new MenuPage(Crumb(FieldName(spec.Field)), ruled.Rows, ConnectionManagerKeys)
            {
                Headings = ruled.Headings,
                SpaceToggles = true,
                Caption = spec.Caption?.Invoke(),
                Footer = (_, row) => ConnectionBand(spec, items, ruled.ItemOf(row)),
            };

            MenuPick? pick;
            if (_pane.Enabled)
            {
                pick = await _pane.PickAsync(page with { Buttons = ChecklistButtons, Removes = true }, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                pick = await PickAsync(page, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false) is { } row ? new MenuPick(0, row) : null;
            }

            if (pick is not { } picked)
            {
                if (!changed)
                {
                    Sink.Notice(UnchangedNotice);
                }

                return changed;
            }

            if (picked.Button == SelectAllIndex || picked.Button == SelectNoneIndex)
            {
                changed |= ConnectionSetOffered(spec, state, on, picked.Button == SelectAllIndex ? [.. state.Listed] : []);
                continue;
            }

            int item = ruled.ItemOf(picked.Row);
            if (item < 0 || item >= items.Count)
            {
                continue;
            }

            cursor = item;
            var target = items[item];
            if (target.Entry is null && target.Problem is null)
            {
                if (picked.Toggle || picked.Remove)
                {
                    continue;   // Space or Del on the add row: nothing
                }

                var added = await spec.Wizard(null, false, cancellationToken).ConfigureAwait(false);
                if (added is null)
                {
                    Sink.Notice(ConnectionNoneAddedNotice(spec.Noun));
                }

                changed |= added == true;
                continue;
            }

            if (picked.Toggle)
            {
                changed |= ConnectionToggle(spec, state, on, target);
                continue;
            }

            if (picked.Remove)
            {
                var (deleted, _) = await ConnectionDeleteAsync(spec, target, cancellationToken).ConfigureAwait(false);
                changed |= deleted;
                continue;
            }

            var acted = await ConnectionActionsAsync(spec, target, cancellationToken).ConfigureAwait(false);
            changed |= acted.Changed;
            follow = acted.Follow;
            followGlobal = acted.Global;
        }
    }

    /// <summary>Space (or Offer/Hide) on an item: a listed entry flipped; a hidden one says the profile's is offered; a skipped one does nothing.</summary>
    private bool ConnectionToggle(ConnectionManagerSpec spec, ConnectionState state, IReadOnlySet<string> on, ConnectionItem target)
    {
        if (target.Entry is not { } entry)
        {
            return false;
        }

        if (target.Hidden)
        {
            Sink.Notice(ConnectionHiddenOfferNotice(spec.Noun, entry.Name));
            return false;
        }

        var next = state.Listed.Where(n => on.Contains(n) != Same(n, entry.Name)).ToList();
        return ConnectionSetOffered(spec, state, on, next);
    }

    /// <summary>
    /// Writes the offered list as <paramref name="next"/> (a concrete list, even where it was never set), keeping a saved name the list doesn't
    /// show now (a refused entry's, or every one while a file can't be read). False when the offered names don't change.
    /// </summary>
    private bool ConnectionSetOffered(ConnectionManagerSpec spec, ConnectionState state, IReadOnlySet<string> on, List<string> next)
    {
        if (next.Count == on.Count && next.All(on.Contains))
        {
            return false;
        }

        if (spec.Saved(_settings.Current) is { } saved)
        {
            next.AddRange(saved.Where(n => !state.Listed.Any(l => Same(l, n))));
        }

        Apply(spec.Field, d => spec.Write(d, next));
        return true;
    }

    /// <summary>The rows as markup: each entry (tick, name, scope, dim note), a hidden one dim without a tick, then each skipped entry with its reason.</summary>
    private static (List<string> Entries, List<string> Skipped) ConnectionRows(List<ConnectionItem> items, IReadOnlySet<string> on)
    {
        var entries = items.Where(i => i.Entry is not null).ToList();
        var skipped = items.Where(i => i.Problem is not null).ToList();
        int width = Math.Min(ComfyNameCap, Math.Max(2, entries.Select(i => i.Entry!.Name.Length).Concat(skipped.Select(i => (i.Problem!.Name ?? Path.GetFileName(i.Path!)).Length)).DefaultIfEmpty(0).Max()));
        string Scope(ConnectionItem i) => i.BuiltIn ? ConnectionScopeBuiltIn : i.Global ? ComfyScopeGlobal : ComfyScopeProfile;
        int scopeWidth = entries.Select(i => Scope(i).Length).DefaultIfEmpty(0).Max();
        var entryRows = entries.Select(i =>
        {
            string name = TextCells.Cell(i.Entry!.Name, width).PadRight(width);
            string scope = Scope(i).PadRight(scopeWidth);
            return i.Hidden
                ? Theme.DimMarkup("    " + name + "  " + scope + "  " + ConnectionHiddenNote)
                : Markup.Escape((on.Contains(i.Entry.Name) ? "[x] " : "[ ] ") + name + "  " + scope + "  ") + Theme.DimMarkup(UntrustedText.OneLine(i.Entry.Note));
        }).ToList();
        var skippedRows = skipped.Select(i => Markup.Escape("    " + TextCells.Cell(i.Problem!.Name ?? Path.GetFileName(i.Path!), width).PadRight(width) + "  ")
            + Theme.DimMarkup(UntrustedText.OneLine(i.Problem.Reason))).ToList();
        return (entryRows, skippedRows);
    }

    /// <summary>The band under the list: the add row's brief, an entry's note and file (and the global one it hides), a skipped entry's file and reason.</summary>
    private MenuFooter? ConnectionBand(ConnectionManagerSpec spec, List<ConnectionItem> items, int item)
    {
        if (item < 0 || item >= items.Count)
        {
            return null;
        }

        var target = items[item];
        if (target.Problem is { } problem)
        {
            return new MenuFooter(ConnectionSkippedBand(target.Path!, problem.Reason));
        }

        if (target.Entry is not { } entry)
        {
            return new MenuFooter(Help.HelpSettings.Brief(spec.Field));
        }

        var lines = new List<string>();
        if (entry.Note.Length > 0)
        {
            lines.Add(UntrustedText.OneLine(entry.Note));
        }

        if (target.Hidden)
        {
            lines.Add(ConnectionHiddenNote + ".");
        }
        else if (!target.Global && target.FileBacked && !SameFile(spec) && spec.Usable(spec.PathOf(true)).Any(e => Same(e.Name, entry.Name)))
        {
            lines.Add(ConnectionHidesGlobalNote(spec.Noun));
        }

        if (target.Path is { } path)
        {
            lines.Add(path);
        }

        return new MenuFooter(string.Join("\n", lines)) { KeepLines = true };
    }

    /// <summary>The item named as <paramref name="item"/> as the files hold it now (the same scope), or null when it is gone.</summary>
    private ConnectionItem? ConnectionFresh(ConnectionManagerSpec spec, ConnectionItem item) =>
        ConnectionRead(spec).Items.FirstOrDefault(i => item.Entry is { } e
            ? i.Entry is { } f && Same(f.Name, e.Name) && i.BuiltIn == item.BuiltIn && (item.BuiltIn || i.Global == item.Global)
            : i.Problem is { } p && item.Problem is { } q && p.Name == q.Name && p.Reason == q.Reason && i.Global == item.Global);

    /// <summary>
    /// An item's actions page. Edit, Test, Offer or Hide and Open come back here; Duplicate, Rename, Move and Delete go back to the list,
    /// which follows <c>Follow</c> by name (and <c>Global</c>, its file).
    /// </summary>
    private async Task<(bool Changed, string? Follow, bool? Global)> ConnectionActionsAsync(ConnectionManagerSpec spec, ConnectionItem item, CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        while (true)
        {
            if (ConnectionFresh(spec, item) is not { } fresh)
            {
                Sink.Error(ConnectionGoneNotice(spec.Noun, item.Entry?.Name ?? item.Problem?.Name ?? ""));
                return (changed, null, null);
            }

            item = fresh;
            var state = ConnectionRead(spec);
            var on = spec.On(spec.Saved(_settings.Current), state.Listed);
            string name = item.Entry?.Name ?? item.Problem!.Name ?? Path.GetFileName(item.Path!);
            List<List<string>> groups;
            if (item.Problem is not null)
            {
                groups = item.Problem.Name is null ? [[ConnectionOpenFileAction]] : [[ConnectionOpenFileAction], [ComfyDeleteAction]];
            }
            else
            {
                var first = new List<string>();
                if (!item.BuiltIn || item.FileBacked || spec.EditsBuiltIn)
                {
                    first.Add(ComfyEditAction);
                }

                first.Add(ComfyTestAction);
                if (!item.Hidden)
                {
                    first.Add(on.Contains(name) ? ComfyHideAction : ComfyOfferAction);
                }

                groups = [first];
                if (!item.BuiltIn)
                {
                    var second = new List<string>();
                    if (!item.Hidden)
                    {
                        second.Add(ComfyDuplicateAction);
                    }

                    second.Add(ComfyRenameAction);
                    if (!SameFile(spec))
                    {
                        second.Add(item.Global ? ComfyMoveToProfileAction : ComfyMoveToGlobalAction);
                    }

                    groups.Add(second);
                }

                if (item.FileBacked)
                {
                    groups.Add([ConnectionOpenFileAction]);
                }

                if (!item.BuiltIn)
                {
                    groups.Add([ComfyDeleteAction]);
                }
            }

            var actions = groups.SelectMany(g => g).ToList();
            var ruled = RuledRows.Of(groups.Select(g => (IReadOnlyList<string>)g.Select(Markup.Escape).ToList()).ToList());
            var page = new MenuPage(Crumb(FieldName(spec.Field) + " › " + name), ruled.Rows, ComfyActionKeys)
            {
                Headings = ruled.Headings,
                Caption = item.Problem is { } skipped ? ConnectionSkippedBand(item.Path!, skipped.Reason) : null,
            };
            if (await PickListAsync(page, ruled.RowOf(Math.Min(cursor, actions.Count - 1)), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return (changed, item.Entry?.Name, item.Global);
            }

            int index = ruled.ItemOf(pick.Row);
            if (index < 0)
            {
                continue;
            }

            cursor = index;
            string action = pick.Remove ? ComfyDeleteAction : actions[index];
            if (pick.Remove && item.BuiltIn)
            {
                Sink.Notice(ConnectionBuiltInNotice(name));
                continue;
            }

            switch (action)
            {
                case ComfyEditAction:
                {
                    changed |= await spec.Wizard(item.FileBacked || item.BuiltIn ? item.Entry : null, item.Global, cancellationToken).ConfigureAwait(false) == true;
                    if (ConnectionFresh(spec, item) is null)
                    {
                        return (changed, null, null);   // renamed in the wizard: the list finds it
                    }

                    continue;
                }

                case ComfyTestAction:
                    await spec.Test(item.Entry!, item.Global, cancellationToken).ConfigureAwait(false);
                    continue;

                case ComfyOfferAction or ComfyHideAction:
                    changed |= ConnectionToggle(spec, state, on, item);
                    continue;

                case ConnectionOpenFileAction:
                    ConnectionOpenFile(spec, item.Path!);
                    continue;

                case ComfyDuplicateAction:
                {
                    string? copy = await ComfyAskNameAsync(page, pick.Row, ConnectionDuplicateQuestion, ConnectionFreeName(spec, name),
                        typed => ConnectionDuplicate(spec, item, typed), cancellationToken).ConfigureAwait(false);
                    if (copy is null)
                    {
                        continue;
                    }

                    Sink.Notice(ConnectionDuplicatedNotice(spec.Noun, name, copy));
                    return (true, copy, item.Global);
                }

                case ComfyRenameAction:
                {
                    string? renamed = await ComfyAskNameAsync(page, pick.Row, ConnectionRenameQuestion, name,
                        typed => string.Equals(typed, name, StringComparison.Ordinal) ? "" : ConnectionRename(spec, item, typed), cancellationToken).ConfigureAwait(false);
                    if (renamed is null || string.Equals(renamed, name, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    return (true, renamed, item.Global);
                }

                case ComfyMoveToGlobalAction or ComfyMoveToProfileAction:
                {
                    if (ConnectionMove(spec, item) is { } error)
                    {
                        Sink.Error(error);
                        continue;
                    }

                    Sink.Notice(ConnectionMovedNotice(spec.Noun, name, !item.Global));
                    return (true, name, !item.Global);
                }

                default:   // Delete
                {
                    var (deleted, done) = await ConnectionDeleteAsync(spec, item, cancellationToken).ConfigureAwait(false);
                    changed |= deleted;
                    if (done)
                    {
                        return (changed, null, null);
                    }

                    continue;
                }
            }
        }
    }

    /// <summary>The entry's file in the editor, made first when missing; no editor or a failed launch is said.</summary>
    private void ConnectionOpenFile(ConnectionManagerSpec spec, string path)
    {
        try
        {
            ConnectionsFileEdit.EnsureExists(path, spec.EmptyText);
            if (_openFile is null)
            {
                Sink.Error(SqlEditFailedError(path, "no editor to open it in"));
                return;
            }

            _openFile(path);
            Sink.Notice(ConnectionOpenedNotice(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Sink.Error(SqlEditFailedError(path, Diagnostics.LogText.Excerpt(ex.Message)));
        }
    }

    /// <summary>A name no entry of either file has: <c>&lt;name&gt;-copy</c>, then <c>-copy2</c> and on.</summary>
    private string ConnectionFreeName(ConnectionManagerSpec spec, string name)
    {
        var taken = ConnectionNamesInFiles(spec);
        string candidate = name + "-copy";
        for (int n = 2; taken.Contains(candidate); n++)
        {
            candidate = name + "-copy" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    /// <summary>Every name of either file, usable or refused (the raw walk: a refused entry's name is taken too).</summary>
    private HashSet<string> ConnectionNamesInFiles(ConnectionManagerSpec spec)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in new[] { spec.PathOf(false), spec.PathOf(true) }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            names.UnionWith(ConnectionsFileEdit.CredentialTargets(path, spec.Section, "").Entries.Select(e => e.Name));
        }

        names.UnionWith(spec.BuiltIns.Select(b => b.Name));
        return names;
    }

    /// <summary>
    /// The password an entry keeps under its own name (<see cref="ConnectionManagerSpec.CredentialPrefix"/> + its name), when its file names no
    /// <c>credential</c> of its own and the store holds one there; else null. <paramref name="named"/> is the custom credential it names, if any.
    /// </summary>
    private static string? OwnStoredTarget(ConnectionManagerSpec spec, string path, string name, out string? named)
    {
        named = null;
        if (spec.CredentialPrefix is not { } prefix)
        {
            return null;
        }

        string own = prefix + name.Trim();
        var targets = ConnectionsFileEdit.CredentialTargets(path, spec.Section, prefix).Entries.Where(e => Same(e.Name, name)).Select(e => e.Target).ToList();
        named = targets.FirstOrDefault(t => t is not null && !string.Equals(t, own, StringComparison.Ordinal));
        if (named is not null)
        {
            return null;
        }

        var stored = WindowsCredentials.ReadGeneric(own);
        return stored.NotFound ? null : own;
    }

    /// <summary>What <see cref="TargetInUseAnywhere"/> found: whether another entry signs in with the target, or the file that can't be read to tell.</summary>
    internal readonly record struct CredentialUse(bool InUse, string? Unreadable)
    {
        public bool Free => !InUse && Unreadable is null;
    }

    /// <summary>
    /// Whether any entry of any family, in any profile's file or the home's, signs in with <paramref name="target"/> (2026-11-27, the managers'
    /// delete, rename and copy, and the wizards' rename): each file walked raw (<see cref="ConnectionsFileEdit.CredentialTargets"/>), so a
    /// refused entry, a name given twice and a UNC share's custom <c>credential</c> count; <paramref name="exclude"/> (a file and a name) is the
    /// entry being changed. A file that can't be read answers for every target it might hold: the password is kept.
    /// </summary>
    internal CredentialUse TargetInUseAnywhere(string target, (string Path, string Name)? exclude = null)
    {
        string? unreadable = null;
        foreach (var spec in ConnectionManagerSpecs())
        {
            if (spec.CredentialPrefix is not { } prefix)
            {
                continue;
            }

            foreach (string path in ConnectionEveryFile(spec))
            {
                var scan = ConnectionsFileEdit.CredentialTargets(path, spec.Section, prefix);
                unreadable ??= scan.Unreadable;
                // A file is one family's (each has its own file name), so the excluded entry is the one of its name in that file.
                string? skip = exclude is { } ex && string.Equals(Path.GetFullPath(ex.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ? ex.Name : null;
                if (scan.Entries.Any(e => e.Target is { } used && WindowsCredentials.SameCredentialItem(used, target) && !(skip is not null && Same(e.Name, skip))))
                {
                    return new CredentialUse(true, null);
                }
            }
        }

        return new CredentialUse(false, unreadable);
    }

    /// <summary>A family's files: the home's, this profile's and every other profile's (those that exist).</summary>
    private IReadOnlyList<string> ConnectionEveryFile(ConnectionManagerSpec spec)
    {
        var paths = new List<string> { spec.PathOf(false) };
        paths.AddRange(Profiles.ExistingConfigFiles(_settings.StorageDirectory, spec.PathOf(true), dir => Profiles.SidekickFilePath(dir, spec.FileName), "Settings",
            (folder, why) => $"could not list the profiles in {folder}: {why}"));
        return paths.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// A copy of the entry as <paramref name="name"/> in its own file (the raw entry, its comments, keys and sealed password with it): its
    /// password under its own name copied first, refused when another entry signs in with the copy's. Null when done, else why not.
    /// </summary>
    private string? ConnectionDuplicate(ConnectionManagerSpec spec, ConnectionItem item, string name)
    {
        if (spec.NameProblem(name) is { } bad)
        {
            return bad;
        }

        string path = item.Path!;
        string from = item.Entry!.Name;
        if (ConnectionNamesInFiles(spec).Contains(name))
        {
            return SqlText.ConnectionAlreadyInFile(name, spec.Noun);
        }

        var (text, error) = ConnectionsFileEdit.EntryValueText(path, from, spec.Section, spec.Noun);
        if (error is not null)
        {
            return error;
        }

        string? copied = null;
        if (OwnStoredTarget(spec, path, from, out _) is { } own)
        {
            string next = spec.CredentialPrefix + name;
            if (!TargetInUseAnywhere(next).Free)
            {
                return ConnectionTargetTaken(next);
            }

            if (CopyCredential(own, next) is { } failed)
            {
                return failed;
            }

            copied = next;
        }

        if (ConnectionsFileEdit.AddConnection(path, name, text!, spec.EmptyText, spec.Section, spec.Noun) is { } added)
        {
            if (copied is not null)
            {
                WindowsCredentials.DeleteGeneric(copied);
            }

            return added;
        }

        if (copied is not null)
        {
            Sink.Notice(ConnectionPasswordCopiedNotice(copied));
        }

        return null;
    }

    /// <summary>The secret at <paramref name="from"/> written at <paramref name="to"/> with its account and host; null when done, else why not.</summary>
    private static string? CopyCredential(string from, string to)
    {
        var read = WindowsCredentials.ReadGeneric(from);
        if (read.Value is not { } secret)
        {
            return read.Error ?? SqlText.NoCredential(from);
        }

        var written = WindowsCredentials.WriteGeneric(to, read.User ?? "", secret, read.Host);
        return written.Error;
    }

    /// <summary>
    /// The entry renamed in its file (its name token alone). A password under its own name moves first (refused when another entry signs in
    /// with the new name's), the old let go after unless still in use; a case-only rename on a store that matches any case keeps it where it is.
    /// The offered tick follows. Null when done, else why not.
    /// </summary>
    private string? ConnectionRename(ConnectionManagerSpec spec, ConnectionItem item, string name)
    {
        if (spec.NameProblem(name) is { } bad)
        {
            return bad;
        }

        string path = item.Path!;
        string from = item.Entry!.Name;
        if (!Same(from, name) && spec.BuiltIns.Any(b => Same(b.Name, name)))
        {
            return SqlText.ConnectionAlreadyInFile(name, spec.Noun);
        }

        string? own = OwnStoredTarget(spec, path, from, out _);
        string? next = own is null ? null : spec.CredentialPrefix + name;
        bool moves = own is not null && !WindowsCredentials.SameCredentialItem(own, next!);
        if (moves)
        {
            if (!TargetInUseAnywhere(next!).Free)
            {
                return ConnectionTargetTaken(next!);
            }

            if (CopyCredential(own!, next!) is { } failed)
            {
                return failed;
            }
        }

        if (ConnectionsFileEdit.RenameConnection(path, from, name, spec.Section, spec.Noun) is { } error)
        {
            if (moves)
            {
                WindowsCredentials.DeleteGeneric(next!);
            }

            return error;
        }

        if (moves)
        {
            var use = TargetInUseAnywhere(own!);
            if (use.Free)
            {
                WindowsCredentials.DeleteGeneric(own!);
                Sink.Notice(ConnectionPasswordMovedNotice(own!, next!));
            }
            else
            {
                Sink.Notice(ConnectionPasswordCopiedNotice(next!));
                Sink.Notice(ConnectionPasswordKeptNotice(own!, use.Unreadable));
            }
        }

        if (spec.Saved(_settings.Current) is { } saved && saved.Any(n => Same(n, from)))
        {
            Apply(spec.Field, d => spec.Write(d, ConnectionOfferedAfterSave(spec.Saved(d), from, name, offer: true)));
        }

        Sink.Notice(ConnectionRenamedNotice(spec.Noun, from, name, item.Global));
        if (!item.Global && !SameFile(spec) && !Same(from, name) && spec.Usable(spec.PathOf(true)).Any(e => Same(e.Name, from)))
        {
            Sink.Notice(ConnectionRenameUncoveredNotice(spec.Noun, from));
        }

        return null;
    }

    /// <summary>
    /// The entry moved to the other file: added there (the raw entry) first, then removed here; a failed remove takes the copy out again.
    /// Its password stays where it is: the moved entry reads the same name. Null when done, else why not.
    /// </summary>
    private string? ConnectionMove(ConnectionManagerSpec spec, ConnectionItem item)
    {
        string from = item.Path!;
        string to = spec.PathOf(!item.Global);
        string name = item.Entry!.Name;
        var (text, error) = ConnectionsFileEdit.EntryValueText(from, name, spec.Section, spec.Noun);
        if (error is not null)
        {
            return error;
        }

        if (ConnectionsFileEdit.AddConnection(to, name, text!, spec.EmptyText, spec.Section, spec.Noun) is { } added)
        {
            return added;
        }

        if (ConnectionsFileEdit.RemoveConnection(from, name, spec.Section, spec.Noun) is { } removed)
        {
            ConnectionsFileEdit.RemoveConnection(to, name, spec.Section, spec.Noun);
            return removed;
        }

        return null;
    }

    /// <summary>
    /// Deletes an entry (or a refused one that names itself) after a yes, No first: the question says what happens to its password and the
    /// global entry it uncovers. Its own password goes when no other entry signs in with it; a credential it names, and a refused entry's,
    /// stay. The offered list drops the name unless a global entry takes its place. (Changed, Done): Done when it is gone.
    /// </summary>
    private async Task<(bool Changed, bool Done)> ConnectionDeleteAsync(ConnectionManagerSpec spec, ConnectionItem item, CancellationToken cancellationToken)
    {
        if (item.Entry is null && item.Problem is null)
        {
            return (false, false);
        }

        if (item.BuiltIn && item.Entry is not null)
        {
            Sink.Notice(ConnectionBuiltInNotice(item.Entry.Name));
            return (false, false);
        }

        if (item.Problem is { Name: null })
        {
            return (false, false);   // a file the loader couldn't read: fixed in the file
        }

        string path = item.Path!;
        string name = item.Entry?.Name ?? item.Problem!.Name!;
        string? own = null;
        string sentence = "";
        if (item.Entry is not null)
        {
            own = OwnStoredTarget(spec, path, name, out string? named);
            if (named is not null)
            {
                sentence = ConnectionPasswordNamed(named);
            }
            else if (own is not null)
            {
                var use = TargetInUseAnywhere(own, (path, name));
                sentence = use.InUse ? ConnectionPasswordInUse(own) : use.Unreadable is { } file ? ConnectionPasswordUnreadable(own, file) : ConnectionPasswordGoes(own);
                own = use.Free ? own : null;
            }
        }

        bool uncovers = item.Entry is not null && !item.Global && !SameFile(spec) && spec.Usable(spec.PathOf(true)).Any(e => Same(e.Name, name));
        if (!await ConfirmAsync(ConnectionDeleteQuestion(spec.Noun, name, path, sentence, uncovers), cancellationToken, close: false).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return (false, false);
        }

        if (ConnectionsFileEdit.RemoveConnection(path, name, spec.Section, spec.Noun) is { } error)
        {
            Sink.Error(SqlText.ConnectionChangeFailed(name, error));
            return (false, false);
        }

        Sink.Notice(ConnectionDeletedNotice(spec.Noun, name, path));
        if (own is not null && WindowsCredentials.DeleteGeneric(own))
        {
            Sink.Notice(ConnectionPasswordRemovedNotice(own));
        }

        if (uncovers)
        {
            Sink.Notice(ConnectionDeleteUncoveredNotice(spec.Noun, name));
        }
        else if (item.Entry is not null && spec.Saved(_settings.Current) is { } saved && saved.Any(n => Same(n, name)))
        {
            Apply(spec.Field, d => spec.Write(d, (spec.Saved(d) ?? []).Where(n => !Same(n, name)).ToList()));
        }

        return (true, true);
    }
}
