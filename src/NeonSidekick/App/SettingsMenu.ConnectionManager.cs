using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The connection managers (2026-11-27, the user's ask: no entry of the database, UNC and admin families could be deleted, and each family's
/// page split its entries over an offered checklist, an Edit wizard row and two open-the-file rows): one list per family, as
/// <c>ComfyUI › Workflows</c> is. The first row walks a new entry in; each entry of the profile's file and the home's follows (built-ins first,
/// then A to Z), Space offering or hiding it, <c>a</c>/<c>n</c> all or none, <c>o</c> opening a file, Del deleting it, Enter opening its
/// actions (Edit, Test, Offer or Hide, Duplicate, Rename, Move, Open the file, Delete); an entry the loader refused is listed under
/// <c>Skipped</c> with its reason. A global entry a profile entry of its name hides is still listed, dim and not offerable, so it can be
/// edited, moved or deleted. A built-in (<c>local</c>, the domain <c>current</c>) is offered and tested; a file entry of its name can be
/// edited and deleted (the built-in returns), never renamed, moved or copied. The splices keep the file's comments
/// (<see cref="ConnectionsFileEdit"/>); a password in Credential Manager under the entry's own name goes, moves or is copied with it unless
/// another entry of any family, in any profile, still signs in with it (<see cref="TargetInUseAnywhere"/>), and a new or renamed entry whose
/// target another entry already signs in with shares it, said (2026-11-28, the a9235f1e review's #15/#76, the user's call).
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>The list's hint (≤119 cells).</summary>
    public const string ConnectionManagerKeys = "Enter = open · Space = offer · Del = delete · Alt + a all · n none · o open a file · " + MenuFilter.TypeAndBackKeys;   // the Alt form and the filter since 2026-12-23

    /// <summary>The list's hint without the pane (2026-11-28, #52): its rows are picked by number, so only Enter and Esc.</summary>
    public const string ConnectionManagerPlainKeys = "Enter = open · Esc = back";

    /// <summary>The list's third title-row button (2026-11-28, #54, the user's call when the file rows went): a file in the editor.</summary>
    public const string ConnectionOpenFileButton = "≡ open a file";

    /// <summary>The key that is <see cref="ConnectionOpenFileButton"/>.</summary>
    public const char ConnectionOpenFileKey = 'o';

    private const int ConnectionOpenFileIndex = 2;

    /// <summary>The actions page's one action of its own: the entry's file in the editor; the no-pane list's last row too.</summary>
    public const string ConnectionOpenFileAction = "Open the file";

    /// <summary>The <c>o</c> button's question when the profile's file and the home's are two.</summary>
    public const string ConnectionOpenWhichQuestion = "Open which file?";

    /// <summary>The scope column of a built-in entry.</summary>
    public const string ConnectionScopeBuiltIn = "built in";

    /// <summary>The note of a global entry a profile entry of its name hides.</summary>
    public const string ConnectionHiddenNote = "hidden by this profile's entry";

    public const string ConnectionRenameQuestion = "The new name.";

    public const string ConnectionDuplicateQuestion = "The copy's name.";

    /// <summary>Space or Del on a skipped entry, or Del on one named twice (2026-11-28, #17/#100/#45): it is fixed in its file.</summary>
    public const string ConnectionFixInFileNotice = "Fix it in the file: Open the file.";

    /// <summary>A failed listing of the profiles folder, logged once per check (2026-11-28, #3/#8).</summary>
    public static string ConnectionProfilesUnlisted(string folder, string why) => $"could not list the profiles in {folder}: {why}";

    /// <summary>The band of the + New row (2026-11-28, #115).</summary>
    public static string ConnectionNewBand(string noun) => $"A new {noun}, step by step: its file, then each setting.";

    /// <summary>The band of an entry that hides a global one of its name.</summary>
    public static string ConnectionHidesGlobalNote(string noun) => $"It hides the global {noun} of the same name.";

    /// <summary>
    /// Space on a hidden global entry, and an Edit of one that kept its name (2026-11-28, #38): a name is offered once, so the profile's is the
    /// one.
    /// </summary>
    public static string ConnectionHiddenOfferNotice(string noun, string name) => $"This profile's {noun} '{name}' hides it, and is the one offered.";

    /// <summary>Del on a built-in with no file entry; Rename, Move or Duplicate of a built-in's name.</summary>
    public static string ConnectionBuiltInNotice(string name) => $"'{name}' is built in: it can't be deleted, renamed, moved or copied.";

    /// <summary>
    /// Delete's question: the entry, its file, what happens to its password (<paramref name="password"/>, one of the <c>ConnectionPassword…</c>
    /// sentences or empty) and what follows (<paramref name="after"/>: the global entry it uncovers, the built-in that returns, the profiles
    /// that lose a global one).
    /// </summary>
    public static string ConnectionDeleteQuestion(string noun, string name, string path, string password, string after) =>
        $"Delete {noun} '{name}' from {path}?" + password + after;

    /// <summary>Delete's question when the entry hides a global one (2026-11-28, #23/#48: its offer goes with it).</summary>
    public static string ConnectionDeleteUncovers(string noun, string name) => $" The global {noun} '{name}' shows in its place, not offered.";

    /// <summary>Delete's question for a global entry (2026-11-28, #110).</summary>
    public const string ConnectionDeleteGlobalLoses = " Every profile that reads the global file loses it.";

    /// <summary>Delete's question and notice for a file entry of a built-in's name (2026-11-28, #28).</summary>
    public static string ConnectionBuiltInReturns(string name) => $" The built-in {name} returns.";

    public static string ConnectionPasswordGoes(string target) => $" Its password in {SqlText.CredentialStore} ({target}) goes too.";

    public static string ConnectionPasswordInUse(string target) => $" Its password in {SqlText.CredentialStore} ({target}) stays: another entry signs in with it.";

    public static string ConnectionPasswordUnreadable(string target, string file, string? reason = null) =>
        $" Its password in {SqlText.CredentialStore} ({target}) stays: {file} can't be read to check who else uses it" + (reason is null ? "." : $" ({reason}).");

    public static string ConnectionPasswordNamed(string target) => $" Its password in {SqlText.CredentialStore} ({target}) stays: it is a credential you named.";

    /// <summary>Delete's question when the entry's own password can't be read (2026-11-28, #12: a locked Keychain, a store failure).</summary>
    public static string ConnectionPasswordReadFailed(string target, string error) => $" Its password in {SqlText.CredentialStore} ({target}) stays: it can't be read ({error}).";

    /// <summary>Delete's question for a skipped entry (2026-11-28, #131): its password isn't looked at.</summary>
    public static string ConnectionSkippedPasswordStays => $" Its password, if it has one in {SqlText.CredentialStore}, stays.";

    public static string ConnectionDeletedNotice(string noun, string name, string path) => $"Deleted {noun} '{name}' from {path}.";

    /// <summary>A delete refused by its file (2026-11-28, #106).</summary>
    public static string ConnectionDeleteFailed(string name, string path, string detail) => $"Could not delete '{name}' from {path}: {detail}.";

    public static string ConnectionPasswordRemovedNotice(string target) => $"Removed its password from {SqlText.CredentialStore} ({target}).";

    /// <summary>A password the store wouldn't remove (2026-11-28, #21/#98).</summary>
    public static string ConnectionPasswordNotRemoved(string target) => $"Its password in {SqlText.CredentialStore} ({target}) couldn't be removed: remove it there by hand.";

    /// <summary>A password not let go after a rename or a move away: still read by another entry, or a file that can't be read to tell.</summary>
    public static string ConnectionPasswordKeptNotice(string target, string? unreadable, string? reason = null) => unreadable is null
        ? $"Kept the password in {SqlText.CredentialStore} ({target}): another entry signs in with it."
        : $"Kept the password in {SqlText.CredentialStore} ({target}): {unreadable} can't be read to check who else uses it" + (reason is null ? "." : $" ({reason}).");

    public static string ConnectionPasswordMovedNotice(string from, string to) => $"Moved its password in {SqlText.CredentialStore} from {from} to {to}.";

    public static string ConnectionPasswordCopiedNotice(string to) => $"Copied its password in {SqlText.CredentialStore} to {to}.";

    /// <summary>
    /// A new, renamed or copied entry whose default target another entry already signs in with (2026-11-28, #15/#76, the user's call: warn and
    /// share): no password written, moved or copied over the other's.
    /// </summary>
    public static string ConnectionPasswordSharedNotice(string name, string target, bool typed = false) =>
        $"'{name}' signs in with the password another entry already keeps in {SqlText.CredentialStore} ({target})"
        + (typed ? "; the password typed was not saved" : "") + ". Name a credential in its file to give it its own.";

    /// <summary>A rename or copy refused (2026-11-28, #22/#55): a password no entry names sits at the new target.</summary>
    public static string ConnectionTargetOrphan(string target) => $"an unnamed password is already stored at {target} in {SqlText.CredentialStore}; remove it or pick another name";

    /// <summary>A save, rename or copy refused (2026-11-28, #6): a file can't be read to tell whether another entry signs in with the target.</summary>
    public static string ConnectionUnreadableRefusal(string file, string? reason) =>
        $"{file} can't be read to check who else signs in with the password" + (reason is null ? "" : $" ({reason})") + "; fix it and try again";

    /// <summary>A name taken (2026-11-28, #39): where.</summary>
    public static string ConnectionNameTaken(string noun, string name, string where) => $"a {noun} named '{name}' is already in {where}";

    public const string ConnectionWhereThisFile = "this file";

    public const string ConnectionWhereGlobalFile = "the global file";

    public const string ConnectionWhereProfileFile = "this profile's file";

    /// <summary>A rename refused, whole (2026-11-28, #107).</summary>
    public static string ConnectionRenameFailed(string name, string detail) => $"Could not rename '{name}': {detail}.";

    /// <summary>A copy refused, whole (2026-11-28, #107).</summary>
    public static string ConnectionDuplicateFailed(string name, string detail) => $"Could not copy '{name}': {detail}.";

    /// <summary>A move refused, whole (2026-11-28, #107).</summary>
    public static string ConnectionMoveFailed(string name, string path, string detail) => $"Could not move '{name}' to {path}: {detail}.";

    /// <summary>A move whose rollback failed too (2026-11-28, #5/#96).</summary>
    public static string ConnectionMoveLeftInBoth(string name, string from, string to, string detail) =>
        $"Could not move '{name}': {detail}. It is left in both {from} and {to}; delete one.";

    /// <summary>A moved SQLite or DuckDB entry whose relative path was written in full (2026-11-28, #44).</summary>
    public static string ConnectionPathNowNotice(string full) => $"Its path is now {full}.";

    /// <summary>Other profiles' offers of a global name renamed, moved or deleted (2026-11-28, #35/#90): kept until each reads the list.</summary>
    public static string ConnectionOthersKeep(string name, bool admin) =>
        $" Other profiles' offers of '{name}' stay until each opens this list" + (admin ? " or starts its next turn." : ".");

    public static string ConnectionDeleteUncoveredNotice(string noun, string name) => $"The global {noun} '{name}' shows in its place, not offered.";

    public static string ConnectionRenamedNotice(string noun, string from, string to, bool global, bool admin = false) =>
        $"Renamed {noun} '{from}' to '{to}'." + (global && !Same(from, to) ? ConnectionOthersKeep(from, admin) : "");

    public static string ConnectionRenameUncoveredNotice(string noun, string name) => $"The global {noun} '{name}' shows again, not offered here.";

    public static string ConnectionDuplicatedNotice(string noun, string from, string to) => $"Copied {noun} '{from}' as '{to}', not offered yet.";

    public static string ConnectionMovedNotice(string noun, string name, bool global, bool admin = false) =>
        global ? $"Moved {noun} '{name}' to the global file: profiles without their own '{name}' list it."
            : $"Moved {noun} '{name}' to this profile: other profiles no longer list it." + ConnectionOthersKeep(name, admin);

    public static string ConnectionGoneNotice(string noun, string name) => $"The {noun} '{name}' is no longer in its file.";

    public static string ConnectionSkippedBand(string path, string reason) => $"{path}: {reason}";

    /// <summary>A new entry left unsaved (its File page's Esc, or its Cancel's yes): "No connection added.", as each wizard's own constant read.</summary>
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

        /// <summary>
        /// The names an offered list keeps whatever the files hold (2026-11-28, #19/#77: <see cref="OfferedTicks.Pruned"/>'s built-ins):
        /// <c>local</c> for the admin families, <c>current</c> for Active Directory even off a domain.
        /// </summary>
        public IReadOnlyList<string> KeepNames { get; init; } = [];

        /// <summary>Whether a built-in with no file entry opens in the wizard (AD's <c>current</c> doesn't: it is this machine's domain).</summary>
        public bool EditsBuiltIn { get; init; } = true;

        /// <summary>Whether the family runs on the admin turns, whose prune also drops other profiles' stale offers (2026-11-28, #35).</summary>
        public bool Admin { get; init; }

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

        /// <summary>
        /// A moved entry's value text rewritten for its new file (2026-11-28, #44: SQLite's and DuckDB's relative <c>path</c> read from the
        /// file's folder), from the value and the file it leaves: the new text and the full path (both null for no change), or why not.
        /// </summary>
        public Func<string, string, (string? Text, string? Full, string? Error)>? RewriteForMove { get; init; }
    }

    /// <summary>
    /// One row of a manager: the new row (all null), an entry, or a skipped one. <c>Backing</c>: the file entry that stands for a built-in;
    /// <c>HidesGlobal</c>: a profile entry with a global one of its name (read once, #41).
    /// </summary>
    private sealed record ConnectionItem(ConnectionListed? Entry, bool Global, bool BuiltIn, bool FileBacked, bool Hidden, ConnectionProblem? Problem, string? Path,
        bool Backing = false, bool HidesGlobal = false);

    /// <summary>What a manager reads at each pass: the items in list order, the names that can be offered, and whether no file refused anything.</summary>
    private sealed record ConnectionState(List<ConnectionItem> Items, List<string> Listed, bool Clean);

    private bool SameFile(ConnectionManagerSpec spec) =>
        string.Equals(Path.GetFullPath(spec.PathOf(false)), Path.GetFullPath(spec.PathOf(true)), CaseRule.Comparison(_settings.StorageDirectory));

    /// <summary>
    /// Both files read: the built-ins, the entries A to Z (the profile's first for a name in both), then the skipped ones. A built-in's row is
    /// backed by the entry the tools read (2026-11-28, #78/#123): the profile's, or the global's when the profile has none (a refused profile
    /// entry of the name leaving the plain built-in); every other file entry of a built-in's name is listed as one too.
    /// </summary>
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
        bool IsBuiltIn(string name) => spec.BuiltIns.Any(b => Same(b.Name, name)) || spec.KeepNames.Any(k => Same(k, name));
        var entries = profileUsable.Select(e => (e, false)).Concat(globalUsable.Select(e => (e, true))).ToList();
        var items = new List<ConnectionItem> { new(null, false, false, false, false, null, null) };
        var backing = new HashSet<ConnectionListed>(ReferenceEqualityComparer.Instance);
        foreach (var builtIn in spec.BuiltIns)
        {
            var backed = profileUsable.FirstOrDefault(e => Same(e.Name, builtIn.Name)) is { } mine ? (mine, false)
                : !InProfile(builtIn.Name) && globalUsable.FirstOrDefault(e => Same(e.Name, builtIn.Name)) is { } theirs ? (theirs, true)
                : ((ConnectionListed?)null, false);
            if (backed.Item1 is { } file)
            {
                backing.Add(file);
                items.Add(new ConnectionItem(file, backed.Item2, true, true, false, null, spec.PathOf(backed.Item2), Backing: true,
                    HidesGlobal: !backed.Item2 && globalUsable.Any(e => Same(e.Name, file.Name))));
            }
            else
            {
                items.Add(new ConnectionItem(builtIn, false, true, false, false, null, null));
            }
        }

        foreach (var (entry, isGlobal) in ByName(entries.Where(e => !backing.Contains(e.e)).ToList(), e => e.e.Name))
        {
            items.Add(new ConnectionItem(entry, isGlobal, IsBuiltIn(entry.Name), true, isGlobal && (InProfile(entry.Name) || spec.BuiltIns.Any(b => Same(b.Name, entry.Name))),
                null, spec.PathOf(isGlobal), HidesGlobal: !isGlobal && globalUsable.Any(e => Same(e.Name, entry.Name))));
        }

        items.AddRange(profileProblems.Select(p => new ConnectionItem(null, false, false, true, false, p, profile)));
        items.AddRange(globalProblems.Select(p => new ConnectionItem(null, true, false, true, false, p, global)));
        var listed = items.Where(i => i.Entry is not null && !i.Hidden).Select(i => i.Entry!.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new ConnectionState(items, listed, profileProblems.Count == 0 && globalProblems.Count == 0);
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>An entry name as a row, band, title or sentence shows it (2026-11-28, #18/#40/#114): one line, no control characters.</summary>
    private static string Shown(string name) => UntrustedText.OneLine(name);

    /// <summary>Both files' bytes and entry names (scope with each), taken around a wizard (2026-11-28, #26/#46/#68).</summary>
    private sealed record ConnectionSnapshot(byte[]? Profile, byte[]? Global, IReadOnlyList<(string Name, bool Global)> Names);

    private ConnectionSnapshot ConnectionSnap(ConnectionManagerSpec spec)
    {
        static byte[]? Bytes(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        string profile = spec.PathOf(false);
        string global = spec.PathOf(true);
        var names = (ConnectionsFileEdit.EntryNames(profile, spec.Section) ?? []).Select(n => (n, false))
            .Concat(SameFile(spec) ? [] : (ConnectionsFileEdit.EntryNames(global, spec.Section) ?? []).Select(n => (n, true)))
            .Distinct().ToList();
        return new ConnectionSnapshot(Bytes(profile), SameFile(spec) ? null : Bytes(global), names);
    }

    /// <summary>Whether a wizard wrote either file, and the first name it added (with its scope), against <paramref name="before"/>.</summary>
    private (bool Wrote, (string Name, bool Global)? Added) ConnectionSince(ConnectionManagerSpec spec, ConnectionSnapshot before)
    {
        var after = ConnectionSnap(spec);
        static bool Equal(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);
        bool wrote = !Equal(before.Profile, after.Profile) || !Equal(before.Global, after.Global);
        var added = after.Names.FirstOrDefault(n => !before.Names.Any(b => b.Global == n.Global && Same(b.Name, n.Name)));
        return (wrote, added.Name is null ? null : added);
    }

    /// <summary>
    /// A family's list (its offered field's Enter, and its page's offered button). True when anything changed: an offer, an entry written,
    /// renamed, moved or deleted.
    /// </summary>
    private async Task<bool> EditConnectionsAsync(ConnectionManagerSpec spec, CancellationToken cancellationToken)
    {
        bool Gone() => _pane.Dismissed || cancellationToken.IsCancellationRequested;
        bool changed = false;
        string? follow = null;
        bool? followGlobal = null;
        int cursor = 1;
        var filter = new ChecklistFilter();   // typed to narrow the list (2026-12-23, the user's ask: these lists get large); + New always shows
        while (true)
        {
            var state = ConnectionRead(spec);
            changed |= ConnectionPrune(spec, state);
            var on = spec.On(spec.Saved(_settings.Current), state.Listed);
            var items = state.Items;
            bool followed = false;   // the cursor went to a named entry, which the filter mustn't hide
            if (follow is not null)
            {
                int at = items.FindIndex(i => i.Entry is { } e && Same(e.Name, follow) && (followGlobal is null || i.Global == followGlobal));
                at = at >= 0 ? at : items.FindIndex(i => i.Entry is { } e && Same(e.Name, follow));
                cursor = at >= 0 ? at : cursor;
                followed = at >= 0;
                follow = null;
                followGlobal = null;
            }

            cursor = Math.Clamp(cursor, 0, items.Count - 1);
            var rows = ConnectionRows(items, on);
            // Each item's row (the add row, the entries, then the skipped ones: the items' own order), the columns laid out over all of them, so
            // a filter never moves them; the filter keeps the add row and the items whose row holds it (the name, the scope, the note or reason).
            List<string> itemRows = [Markup.Escape(ConnectionWizardNewRow(spec.Noun)), .. rows.Entries, .. rows.Skipped];
            string typed = _pane.Enabled ? filter.Text : "";
            List<int> ShownUnder(string text) => Enumerable.Range(0, items.Count).Where(i => i == 0 || MenuFilter.Matches(text, RowText(itemRows[i]), null)).ToList();
            var shownItems = ShownUnder(typed);
            if (followed && !shownItems.Contains(cursor))
            {
                // A filter that would hide the entry just made, renamed or copied gives way (the review series' #9), as /memory's does.
                typed = filter.Text = "";
                shownItems = ShownUnder(typed);
            }

            List<IReadOnlyList<string>> groups =
            [
                [itemRows[0]],
                [.. shownItems.Where(i => items[i].Entry is not null).Select(i => itemRows[i])],
                [.. shownItems.Where(i => items[i].Problem is not null).Select(i => itemRows[i])],
            ];
            List<string?> headings = [null, null, ComfySkippedHeading];
            if (!_pane.Enabled)
            {
                groups.Add([Markup.Escape(ConnectionOpenFileAction)]);   // the no-pane list's stand-in for the o button (#54)
                headings.Add(null);
            }

            var ruled = RuledRows.Of(groups, headings);
            int ItemAt(int row) => ruled.ItemOf(row) is var k && k >= 0 && k < shownItems.Count ? shownItems[k] : k == shownItems.Count ? items.Count : -1;
            int shownAt = shownItems.IndexOf(cursor);
            int startRow = ruled.RowOf(shownAt >= 0 ? shownAt : shownItems.Count > 1 ? 1 : 0);
            string keys = _pane.Enabled ? ConnectionManagerKeys : ConnectionManagerPlainKeys;
            var page = new MenuPage(Crumb(QualifiedName(spec.Field)), ruled.Rows, _pane.Enabled ? MenuFilter.Hint(keys, typed) : keys)
            {
                Headings = ruled.Headings,
                SpaceToggles = true,
                Footer = (_, row) => ConnectionBand(spec, items, ItemAt(row)),
            };

            MenuPick? pick;
            if (_pane.Enabled)
            {
                // No no-match row: + New always shows; the caption says how many of the rest are left.
                pick = await _pane.PickAsync(page with
                {
                    Buttons = ConnectionChecklistButtons,
                    Removes = true,
                    Filter = typed,
                    Caption = MenuFilter.CaptionOrNull(typed, shownItems.Count - 1, items.Count - 1),
                }, startRow, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                pick = await PickAsync(page, startRow, cancellationToken).ConfigureAwait(false) is { } row ? new MenuPick(0, row) : null;
            }

            if (pick is not { } picked)
            {
                return changed;   // Esc itself says nothing (2026-12-20)
            }

            if (picked.Filter is { } edited)
            {
                filter.Text = edited;
                // Never on + New, which always shows (the review series' #5): a typo left the cursor there, and Enter then opened the wizard.
                cursor = ItemAt(picked.Row) is var stood and > 0 && stood < items.Count ? stood : Math.Max(cursor, 1);
                continue;
            }

            if (picked.Button == SelectAllIndex || picked.Button == SelectNoneIndex)
            {
                // All and none act on the rows the filter shows (2026-12-23); the rest keep their ticks.
                var pressed = shownItems.Where(i => items[i].Entry is not null && !items[i].Hidden).Select(i => items[i].Entry!.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var next = picked.Button == SelectAllIndex
                    ? state.Listed.Where(n => on.Contains(n) || pressed.Contains(n)).ToList()
                    : state.Listed.Where(n => on.Contains(n) && !pressed.Contains(n)).ToList();
                changed |= ConnectionSetOffered(spec, state, on, next);
                continue;
            }

            if (picked.Button == ConnectionOpenFileIndex)
            {
                await ConnectionOpenEitherAsync(spec, page, picked.Row, cancellationToken).ConfigureAwait(false);
                continue;
            }

            int item = ItemAt(picked.Row);
            if (item == items.Count && !_pane.Enabled)
            {
                await ConnectionOpenEitherAsync(spec, page, picked.Row, cancellationToken).ConfigureAwait(false);
                continue;
            }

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

                var before = ConnectionSnap(spec);
                var added = await spec.Wizard(null, false, cancellationToken).ConfigureAwait(false);
                var (wrote, name) = ConnectionSince(spec, before);
                if (added is null && !wrote && !Gone())
                {
                    Sink.Notice(ConnectionNoneAddedNotice(spec.Noun));
                }

                changed |= added == true || wrote;
                if (name is { } found)
                {
                    (follow, followGlobal) = (found.Name, found.Global);
                }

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

    /// <summary>
    /// The offered list pruned as the turns prune it (2026-11-28, #19/#77: <see cref="OfferedTicks.Pruned"/>): only when neither file refused
    /// anything, never on a load with no entries of its own, the family's <see cref="ConnectionManagerSpec.KeepNames"/> always kept.
    /// </summary>
    private bool ConnectionPrune(ConnectionManagerSpec spec, ConnectionState state)
    {
        var saved = spec.Saved(_settings.Current);
        var kept = Computers.OfferedTicks.Pruned(saved, state.Listed, state.Clean, [.. spec.KeepNames]);
        var stale = kept is null || saved is null ? [] : saved.Where(n => !kept.Contains(n, StringComparer.Ordinal)).ToList();
        return PruneStale(spec.Field, saved, stale, StringComparer.OrdinalIgnoreCase, spec.Write);
    }

    /// <summary>
    /// Space (or Offer/Hide) on an item: a listed entry flipped; a hidden one says the profile's hides it; a skipped one says it is fixed in
    /// its file (2026-11-28, #17/#100).
    /// </summary>
    private bool ConnectionToggle(ConnectionManagerSpec spec, ConnectionState state, IReadOnlySet<string> on, ConnectionItem target)
    {
        if (target.Entry is not { } entry)
        {
            if (target.Problem is not null)
            {
                Sink.Notice(ConnectionFixInFileNotice);
            }

            return false;
        }

        if (target.Hidden)
        {
            Sink.Notice(ConnectionHiddenOfferNotice(spec.Noun, Shown(entry.Name)));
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

    private static string ConnectionScope(ConnectionItem i) =>
        i.BuiltIn && (i.Backing || !i.FileBacked) ? ConnectionScopeBuiltIn : i.Global ? ComfyScopeGlobal : ComfyScopeProfile;

    /// <summary>
    /// The rows as markup: each entry (tick, name, scope, dim note), a hidden one dim without a tick, then each skipped entry with its scope
    /// (#89) and reason. The columns are sized in cells on the names as shown (2026-11-28, #10/#18).
    /// </summary>
    private static (List<string> Entries, List<string> Skipped) ConnectionRows(List<ConnectionItem> items, IReadOnlySet<string> on)
    {
        var entries = items.Where(i => i.Entry is not null).ToList();
        var skipped = items.Where(i => i.Problem is not null).ToList();
        string SkippedName(ConnectionItem i) => Shown(i.Problem!.Name ?? Path.GetFileName(i.Path!));
        int width = Math.Min(ComfyNameCap, Math.Max(2, entries.Select(i => TextCells.Width(Shown(i.Entry!.Name))).Concat(skipped.Select(i => TextCells.Width(SkippedName(i)))).DefaultIfEmpty(0).Max()));
        int scopeWidth = entries.Concat(skipped).Select(i => TextCells.Width(ConnectionScope(i))).DefaultIfEmpty(0).Max();
        var entryRows = entries.Select(i =>
        {
            string name = TextCells.Cell(Shown(i.Entry!.Name), width);
            string scope = TextCells.Cell(ConnectionScope(i), scopeWidth);
            return i.Hidden
                ? Theme.DimMarkup("    " + name + "  " + scope + "  " + ConnectionHiddenNote)
                : Markup.Escape((on.Contains(i.Entry.Name) ? "[x] " : "[ ] ") + name + "  " + scope + "  ") + Theme.DimMarkup(UntrustedText.OneLine(i.Entry.Note));
        }).ToList();
        var skippedRows = skipped.Select(i => Markup.Escape("    " + TextCells.Cell(SkippedName(i), width) + "  " + TextCells.Cell(ConnectionScope(i), scopeWidth) + "  ")
            + Theme.DimMarkup(UntrustedText.OneLine(i.Problem!.Reason))).ToList();
        return (entryRows, skippedRows);
    }

    /// <summary>The band under the list: the add row's brief, an entry's note and file (and the global one it hides), a skipped entry's file and reason.</summary>
    private static MenuFooter? ConnectionBand(ConnectionManagerSpec spec, List<ConnectionItem> items, int item)
    {
        if (item < 0 || item >= items.Count)
        {
            return null;
        }

        var target = items[item];
        if (target.Problem is { } problem)
        {
            return new MenuFooter(ConnectionSkippedBand(target.Path!, UntrustedText.OneLine(problem.Reason)));
        }

        if (target.Entry is not { } entry)
        {
            return new MenuFooter(ConnectionNewBand(spec.Noun));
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
        else if (target.HidesGlobal)
        {
            lines.Add(ConnectionHidesGlobalNote(spec.Noun));
        }

        if (target.Path is { } path)
        {
            lines.Add(path);
        }

        return new MenuFooter(string.Join("\n", lines)) { KeepLines = true };
    }

    /// <summary>
    /// The item named as <paramref name="item"/> as the files hold it now (the same scope), or null when it is gone. A skipped one matches by
    /// its name and scope only, its reason free to change, and falls back to a usable entry of the name once it is fixed (2026-11-28,
    /// #27/#117); a whole-file one by its file.
    /// </summary>
    private ConnectionItem? ConnectionFresh(ConnectionManagerSpec spec, ConnectionItem item)
    {
        var items = ConnectionRead(spec).Items;
        if (item.Entry is { } e)
        {
            bool stands = item.Backing || (item.BuiltIn && !item.FileBacked);
            return items.FirstOrDefault(i => i.Entry is { } f && Same(f.Name, e.Name) && (stands ? i.Backing || (i.BuiltIn && !i.FileBacked) : i.Global == item.Global && !i.Backing));
        }

        if (item.Problem is not { } q)
        {
            return null;
        }

        return items.FirstOrDefault(i => i.Problem is { } p && i.Global == item.Global
                && (q.Name is null ? p.Name is null && string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase) : p.Name is { } n && Same(n, q.Name)))
            ?? (q.Name is { } named ? items.FirstOrDefault(i => i.Entry is { } f && Same(f.Name, named) && i.Global == item.Global) : null);
    }

    /// <summary>Whether <paramref name="name"/> is given more than once in <paramref name="path"/> (the raw walk, #45).</summary>
    private static bool ConnectionNamedTwice(ConnectionManagerSpec spec, string path, string name) =>
        (ConnectionsFileEdit.EntryNames(path, spec.Section) ?? []).Count(n => Same(n, name)) > 1;

    /// <summary>Whether the other file holds an entry of the name, usable or refused (2026-11-28, #24/#101: Move is offered only when it doesn't).</summary>
    private static bool ConnectionInOtherFile(ConnectionManagerSpec spec, ConnectionItem item) =>
        ConnectionsFileEdit.EntryNames(spec.PathOf(!item.Global), spec.Section) is not { } names || names.Any(n => Same(n, item.Entry!.Name));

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
                Sink.Error(ConnectionGoneNotice(spec.Noun, Shown(item.Entry?.Name ?? item.Problem?.Name ?? "")));
                return (changed, null, null);
            }

            item = fresh;
            var state = ConnectionRead(spec);
            var on = spec.On(spec.Saved(_settings.Current), state.Listed);
            string name = item.Entry?.Name ?? item.Problem!.Name ?? Path.GetFileName(item.Path!);
            List<List<string>> groups;
            if (item.Problem is not null)
            {
                groups = item.Problem.Name is null || ConnectionNamedTwice(spec, item.Path!, item.Problem.Name)
                    ? [[ConnectionOpenFileAction]]
                    : [[ConnectionOpenFileAction], [ComfyDeleteAction]];
            }
            else
            {
                var first = new List<string>();
                if (!item.BuiltIn || item.FileBacked || spec.EditsBuiltIn)
                {
                    first.Add(ComfyEditAction);
                }

                if (!item.Hidden)
                {
                    first.Add(ComfyTestAction);   // a hidden global is never what the tools reach (#124)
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
                    if (!SameFile(spec) && !ConnectionInOtherFile(spec, item))
                    {
                        second.Add(item.Global ? ComfyMoveToProfileAction : ComfyMoveToGlobalAction);
                    }

                    groups.Add(second);
                }

                if (item.FileBacked)
                {
                    groups.Add([ConnectionOpenFileAction]);
                    groups.Add([ComfyDeleteAction]);   // a file entry of a built-in's name too: the built-in returns (#28)
                }
            }

            var actions = groups.SelectMany(g => g).ToList();
            var ruled = RuledRows.Of(groups.Select(g => (IReadOnlyList<string>)g.Select(Markup.Escape).ToList()).ToList());
            var page = new MenuPage(Crumb(QualifiedName(spec.Field) + " › " + Shown(name)), ruled.Rows, ComfyActionKeys)
            {
                Headings = ruled.Headings,
                Caption = item.Problem is { } skipped ? ConnectionSkippedBand(item.Path!, UntrustedText.OneLine(skipped.Reason)) : null,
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
            if (pick.Remove && !actions.Contains(ComfyDeleteAction))
            {
                Sink.Notice(item.Problem is not null ? ConnectionFixInFileNotice : ConnectionBuiltInNotice(Shown(name)));
                continue;
            }

            switch (action)
            {
                case ComfyEditAction:
                {
                    var before = ConnectionSnap(spec);
                    var hidden = item.Hidden ? spec.Saved(_settings.Current)?.ToList() : null;
                    var result = await spec.Wizard(item.FileBacked || item.BuiltIn ? item.Entry : null, item.Global, cancellationToken).ConfigureAwait(false);
                    var (wrote, added) = ConnectionSince(spec, before);
                    changed |= result == true || wrote;
                    bool stays = ConnectionFresh(spec, item) is not null;
                    if (item.Hidden)
                    {
                        // The shared name's offer belongs to the profile's entry (#1/#73): put it back as it was; a new name's offer stays.
                        changed |= ConnectionRestoreOffer(spec, hidden, name);
                        if (stays && (result is not null || wrote))
                        {
                            Sink.Notice(ConnectionHiddenOfferNotice(spec.Noun, Shown(name)));
                        }
                    }

                    if (!stays)
                    {
                        return (changed, added?.Name, added?.Global);   // renamed in the wizard: the list follows the new name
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

                    Sink.Notice(ConnectionDuplicatedNotice(spec.Noun, Shown(name), Shown(copy)));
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

    /// <summary>
    /// <paramref name="name"/>'s offer put back as <paramref name="before"/> had it (in its place), whatever a wizard on a hidden global did to
    /// it (#1/#73: the name's offer is the profile's entry's); the other names as the wizard left them. True when it wrote.
    /// </summary>
    private bool ConnectionRestoreOffer(ConnectionManagerSpec spec, List<string>? before, string name)
    {
        var now = spec.Saved(_settings.Current);
        int at = before?.FindIndex(n => Same(n, name)) ?? -1;
        bool had = at >= 0;
        bool has = now?.Any(n => Same(n, name)) ?? false;
        if (had == has && (now is null) == (before is null))
        {
            return false;
        }

        if (before is null && now is not null && !has)
        {
            return false;   // the list was never set and still names nothing of it: the null rule's answer is unchanged in effect
        }

        var next = (now ?? []).Where(n => !Same(n, name)).ToList();
        if (had)
        {
            next.Insert(Math.Min(at, next.Count), before![at]);
        }

        Apply(spec.Field, d => spec.Write(d, next));
        return true;
    }

    /// <summary>
    /// The list's <c>o</c> (and the no-pane list's last row, #54): the one file when the profile's and the home's are the same, else a pick of
    /// the two. The file is made from its template first.
    /// </summary>
    private async Task ConnectionOpenEitherAsync(ConnectionManagerSpec spec, MenuPage page, int row, CancellationToken cancellationToken)
    {
        if (SameFile(spec))
        {
            ConnectionOpenFile(spec, spec.PathOf(false));
            return;
        }

        string profile = spec.PathOf(false);
        string global = spec.PathOf(true);
        var rows = new List<string> { Markup.Escape(ComfyScopeProfile + "  " + profile), Markup.Escape(ComfyScopeGlobal + "  " + global) };
        var which = new MenuPage(page.Title, rows, ComfyActionKeys) { Caption = ConnectionOpenWhichQuestion };
        if (await PickListAsync(which, 0, cancellationToken).ConfigureAwait(false) is { } picked && picked.Row is 0 or 1)
        {
            ConnectionOpenFile(spec, picked.Row == 0 ? profile : global);
        }
    }

    /// <summary>The entry's file in the editor, made first when missing; no editor (checked first, #105) or a failed launch is said.</summary>
    private void ConnectionOpenFile(ConnectionManagerSpec spec, string path)
    {
        if (_openFile is null)
        {
            Sink.Error(SqlEditFailedError(path, Comfy.ComfyText.NoEditor));
            return;
        }

        try
        {
            ConnectionsFileEdit.EnsureExists(path, spec.EmptyText);
            _openFile(path);
            Sink.Notice(ConnectionOpenedNotice(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Sink.Error(SqlEditFailedError(path, LogText.Excerpt(ex.Message)));
        }
    }

    /// <summary>
    /// A name no entry of either file has and whose own password target no entry signs in with (2026-11-28, #56; the targets read once):
    /// <c>&lt;name&gt;-copy</c>, then <c>-copy2</c> and on.
    /// </summary>
    private string ConnectionFreeName(ConnectionManagerSpec spec, string name)
    {
        var taken = ConnectionNamesInFiles(spec).Names;
        var targets = spec.CredentialPrefix is null ? null : ConnectionAllTargets();
        bool Free(string candidate) => !taken.Contains(candidate) && (targets is null || !targets.Contains(spec.CredentialPrefix + candidate));
        string candidate = name + "-copy";
        for (int n = 2; !Free(candidate) && n < 1000; n++)
        {
            candidate = name + "-copy" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    /// <summary>
    /// Every name of either file, usable or refused (the raw walk: a refused entry's name is taken too), and the first file that can't be read
    /// to tell (2026-11-28, #83: a copy is then refused) with why.
    /// </summary>
    private (HashSet<string> Names, string? Unreadable, string? Reason) ConnectionNamesInFiles(ConnectionManagerSpec spec)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? unreadable = null;
        string? reason = null;
        foreach (string path in ConnectionBothFiles(spec))
        {
            var scan = ConnectionsFileEdit.CredentialTargets(path, spec.Section, "");
            if (scan.Unreadable is not null && unreadable is null)
            {
                (unreadable, reason) = (scan.Unreadable, scan.Reason);
            }

            names.UnionWith(scan.Entries.Select(e => e.Name));
        }

        names.UnionWith(spec.BuiltIns.Select(b => b.Name));
        names.UnionWith(spec.KeepNames);
        return (names, unreadable, reason);
    }

    /// <summary>The profile's file and the home's, once each when they are the same (by full path, the home's case rule, #102).</summary>
    private IReadOnlyList<string> ConnectionBothFiles(ConnectionManagerSpec spec) =>
        new[] { spec.PathOf(false), spec.PathOf(true) }.DistinctBy(Path.GetFullPath, CaseRule.Comparer(_settings.StorageDirectory)).ToList();

    /// <summary>
    /// Why <paramref name="name"/> can't be taken in this family (2026-11-28, #2/#39): given in this file, in the other one or built in; a file
    /// that can't be read refuses (#83). A rename to its own name in another case (<paramref name="from"/>) is free. Null when free.
    /// </summary>
    private string? ConnectionNameRefusal(ConnectionManagerSpec spec, ConnectionItem item, string name, string? from)
    {
        if (from is not null && Same(from, name))
        {
            return null;
        }

        if (spec.BuiltIns.Any(b => Same(b.Name, name)) || spec.KeepNames.Any(k => Same(k, name)))
        {
            return ConnectionBuiltInNotice(Shown(name)).TrimEnd('.');
        }

        foreach (string path in ConnectionBothFiles(spec))
        {
            var scan = ConnectionsFileEdit.CredentialTargets(path, spec.Section, "");
            if (scan.Unreadable is not null)
            {
                return ConnectionUnreadableRefusal(scan.Unreadable, scan.Reason);
            }

            if (scan.Entries.Any(e => Same(e.Name, name)))
            {
                bool here = string.Equals(Path.GetFullPath(path), Path.GetFullPath(item.Path!), CaseRule.Comparison(_settings.StorageDirectory));
                bool global = string.Equals(Path.GetFullPath(path), Path.GetFullPath(spec.PathOf(true)), CaseRule.Comparison(_settings.StorageDirectory));
                return ConnectionNameTaken(spec.Noun, Shown(name), here ? ConnectionWhereThisFile : global ? ConnectionWhereGlobalFile : ConnectionWhereProfileFile);
            }
        }

        return null;
    }

    /// <summary>What an entry's own password is (2026-11-28, #12/#14/#63/#76/#25/#87): how its file names it and what the store holds there.</summary>
    private enum OwnKind
    {
        /// <summary>No password of its own: the file store, Windows sign-in, a family without one.</summary>
        None,

        /// <summary>A <c>credential</c> the file names (any value, its default's too): never moved, copied or deleted.</summary>
        Named,

        /// <summary>The default target holds a password.</summary>
        Stored,

        /// <summary>The default target holds an item with an empty secret: no password, but the entry's item.</summary>
        Empty,

        /// <summary>The default target holds nothing.</summary>
        NotFound,

        /// <summary>The store couldn't be read (a locked Keychain, a store failure); <c>Detail</c> says why.</summary>
        ReadFailed,

        /// <summary>Its file can't be walked; <c>Detail</c> says why.</summary>
        Unreadable,
    }

    private readonly record struct OwnPassword(OwnKind Kind, string? Target, string? Detail = null)
    {
        /// <summary>Whether the entry reads its default target: a rename moves it, a copy copies it, the new name's is checked.</summary>
        public bool ReadsDefault => Kind is OwnKind.Stored or OwnKind.Empty or OwnKind.NotFound;
    }

    /// <summary>
    /// The password entry <paramref name="name"/> of <paramref name="path"/> keeps under its own name (<see cref="ConnectionManagerSpec.CredentialPrefix"/>
    /// + its name): only when its raw-walk row reads the default target (the <c>credman</c> store and no <c>credential</c>, so the file store
    /// and Windows sign-in never read the store), and what the store holds there. A <c>credential</c> the file names counts as named whatever
    /// its value: a rename splices only the name token, so it would still name the old target.
    /// </summary>
    private static OwnPassword OwnStoredTarget(ConnectionManagerSpec spec, string path, string name)
    {
        if (spec.CredentialPrefix is not { } prefix)
        {
            return new OwnPassword(OwnKind.None, null);
        }

        var scan = ConnectionsFileEdit.CredentialTargets(path, spec.Section, prefix);
        if (scan.Unreadable is not null)
        {
            return new OwnPassword(OwnKind.Unreadable, null, scan.Reason);
        }

        var rows = scan.Entries.Where(e => Same(e.Name, name)).ToList();
        if (rows.FirstOrDefault(e => e.Explicit) is { Target: { } named })
        {
            return new OwnPassword(OwnKind.Named, named);
        }

        if (rows.FirstOrDefault(e => !e.Explicit && e.Target is not null) is not { Target: { } own })
        {
            return new OwnPassword(OwnKind.None, null);
        }

        var read = WindowsCredentials.ReadGeneric(own);
        return read.Value is not null ? new OwnPassword(OwnKind.Stored, own)
            : read.Empty ? new OwnPassword(OwnKind.Empty, own)
            : read.NotFound ? new OwnPassword(OwnKind.NotFound, own)
            : new OwnPassword(OwnKind.ReadFailed, own, read.Error);
    }

    /// <summary>Whether the store holds anything at <paramref name="target"/> (2026-11-28, #22/#55): a password, an empty item, or a read that failed.</summary>
    private static bool TargetOccupied(string target) => !WindowsCredentials.ReadGeneric(target).NotFound;

    /// <summary>What <see cref="TargetInUseAnywhere"/> found: whether another entry signs in with the target, or the file that can't be read to tell and why.</summary>
    internal readonly record struct CredentialUse(bool InUse, string? Unreadable, string? Reason = null)
    {
        public bool Free => !InUse && Unreadable is null;
    }

    /// <summary>
    /// Whether any entry of any family, in any profile's file or the home's, signs in with <paramref name="target"/> (2026-11-27, the managers'
    /// delete, rename and copy, and the wizards' saves): each file walked raw (<see cref="ConnectionsFileEdit.CredentialTargets"/>), so a
    /// refused entry, a name given twice and a UNC share's custom <c>credential</c> count; <paramref name="exclude"/> (a file and a name) is the
    /// entry being changed. A file that can't be read answers for every target it might hold: the password is kept. The profiles are listed
    /// once per check (2026-11-28, #3/#121): a folder that can't be listed is said once and answers as a file that can't be read.
    /// </summary>
    internal CredentialUse TargetInUseAnywhere(string target, (string Path, string Name)? exclude = null)
    {
        var (profiles, unlisted) = ConnectionProfiles();
        string? unreadable = unlisted;
        string? reason = null;
        var comparison = CaseRule.Comparison(_settings.StorageDirectory);
        foreach (var spec in ConnectionManagerSpecs())
        {
            if (spec.CredentialPrefix is not { } prefix)
            {
                continue;
            }

            foreach (string path in ConnectionEveryFile(spec, profiles))
            {
                var scan = ConnectionsFileEdit.CredentialTargets(path, spec.Section, prefix);
                if (scan.Unreadable is not null && unreadable is null)
                {
                    (unreadable, reason) = (scan.Unreadable, scan.Reason);
                }

                // A file is one family's (each has its own file name), so the excluded entry is the one of its name in that file.
                string? skip = exclude is { } ex && string.Equals(Path.GetFullPath(ex.Path), Path.GetFullPath(path), comparison) ? ex.Name : null;
                if (scan.Entries.Any(e => e.Target is { } used && WindowsCredentials.SameCredentialItem(used, target) && !(skip is not null && Same(e.Name, skip))))
                {
                    return new CredentialUse(true, null);
                }
            }
        }

        return new CredentialUse(false, unreadable, reason);
    }

    /// <summary>Every credential target any entry of any family signs in with, read once (2026-11-28, #56: a copy's free name).</summary>
    private HashSet<string> ConnectionAllTargets()
    {
        var targets = new HashSet<string>(OperatingSystem.IsMacOS() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var (profiles, _) = ConnectionProfiles();
        foreach (var spec in ConnectionManagerSpecs())
        {
            if (spec.CredentialPrefix is { } prefix)
            {
                foreach (string path in ConnectionEveryFile(spec, profiles))
                {
                    targets.UnionWith(ConnectionsFileEdit.CredentialTargets(path, spec.Section, prefix).Entries.Select(e => e.Target).OfType<string>());
                }
            }
        }

        return targets;
    }

    /// <summary>The home's profiles, listed once; a folder that can't be listed logged once and answered as unreadable (its path).</summary>
    private (IReadOnlyList<string> Profiles, string? Unlisted) ConnectionProfiles()
    {
        string home = _settings.StorageDirectory;
        try
        {
            return (Profiles.List(home), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string root = Profiles.Root(home);
            DiagnosticLog.Warn("Settings", ConnectionProfilesUnlisted(root, LogText.Excerpt(ex.Message)));
            return ([], root);
        }
    }

    /// <summary>
    /// A family's files: this profile's, the home's and every listed profile's (those that exist), once each by full path under the home's
    /// case rule (#102/#112).
    /// </summary>
    private IReadOnlyList<string> ConnectionEveryFile(ConnectionManagerSpec spec, IReadOnlyList<string> profiles)
    {
        string home = _settings.StorageDirectory;
        var paths = new List<string> { spec.PathOf(false), spec.PathOf(true) };
        paths.AddRange(profiles.Select(p => Profiles.SidekickFilePath(Profiles.Directory(home, p), spec.FileName)));
        return paths.Where(File.Exists).DistinctBy(Path.GetFullPath, CaseRule.Comparer(home)).ToList();
    }

    /// <summary>
    /// The warn-and-share rule for a new default target (2026-11-28, #15/#76, the user's call), run before anything is written: only when the
    /// target is new to the entry (a new entry, a rename, a changed store or credential), so an unchanged entry's own is left as it is.
    /// <c>Shared</c>: another entry already signs in with it, so no password is written there (said); <c>Refusal</c>: a file can't be read to
    /// tell, so the save stops (#6). Neither: the target is the entry's own.
    /// </summary>
    internal (bool Shared, string? Refusal) ConnectionShareCheck(string? nextDefault, string? originalTarget, (string Path, string Name)? self)
    {
        if (nextDefault is null || (originalTarget is not null && WindowsCredentials.SameCredentialItem(originalTarget, nextDefault)))
        {
            return (false, null);
        }

        var use = TargetInUseAnywhere(nextDefault, self);
        return use.InUse ? (true, null) : use.Unreadable is { } file ? (false, ConnectionUnreadableRefusal(file, use.Reason)) : (false, null);
    }

    /// <summary>The store's item at <paramref name="target"/> removed; a failure is said (2026-11-28, #21/#98). Whether it went.</summary>
    private bool ForgetCredential(string target)
    {
        if (WindowsCredentials.DeleteGeneric(target))
        {
            return true;
        }

        Sink.Notice(ConnectionPasswordNotRemoved(target));
        return false;
    }

    /// <summary>
    /// A copy of the entry as <paramref name="name"/> in its own file (the raw entry, its comments, keys, sealed password and note with it). Its
    /// password under its own name is copied first; a copy's target another entry signs in with is shared (said), one an unnamed password sits
    /// at refused, a file that can't be read refused. Null when done, else why not.
    /// </summary>
    private string? ConnectionDuplicate(ConnectionManagerSpec spec, ConnectionItem item, string name)
    {
        string from = item.Entry!.Name;
        if (item.BuiltIn)
        {
            return ConnectionBuiltInNotice(Shown(from)).TrimEnd('.');
        }

        if ((spec.NameProblem(name) ?? ConnectionNameRefusal(spec, item, name, null)) is { } bad)
        {
            return ConnectionDuplicateFailed(Shown(from), bad);
        }

        string path = item.Path!;
        var value = ConnectionsFileEdit.EntryValueText(path, from, spec.Section, spec.Noun);
        if (value.Error is { } error)
        {
            return ConnectionDuplicateFailed(Shown(from), error);
        }

        string? copied = null;
        string? shared = null;
        var own = OwnStoredTarget(spec, path, from);
        if (own.Kind is OwnKind.ReadFailed or OwnKind.Unreadable)
        {
            return ConnectionDuplicateFailed(Shown(from), own.Detail ?? SqlText.NoCredential(own.Target ?? from));
        }

        if (own.ReadsDefault)
        {
            string next = spec.CredentialPrefix + name;
            var use = TargetInUseAnywhere(next);
            if (use.InUse)
            {
                shared = next;
            }
            else if (use.Unreadable is { } file)
            {
                return ConnectionDuplicateFailed(Shown(from), ConnectionUnreadableRefusal(file, use.Reason));
            }
            else if (TargetOccupied(next))
            {
                return ConnectionDuplicateFailed(Shown(from), ConnectionTargetOrphan(next));
            }
            else if (own.Kind == OwnKind.Stored)
            {
                if (CopyCredential(own.Target!, next) is { } failed)
                {
                    return ConnectionDuplicateFailed(Shown(from), failed);
                }

                copied = next;
            }
        }

        if (ConnectionsFileEdit.AddConnection(path, name, value.Text!, spec.EmptyText, spec.Section, spec.Noun, value.Trailing) is { } added)
        {
            if (copied is not null)
            {
                ForgetCredential(copied);   // only what this call wrote
            }

            return ConnectionDuplicateFailed(Shown(from), added);
        }

        if (copied is not null)
        {
            Sink.Notice(ConnectionPasswordCopiedNotice(copied));
        }
        else if (shared is not null)
        {
            Sink.Notice(ConnectionPasswordSharedNotice(Shown(name), shared));
        }

        return null;
    }

    /// <summary>
    /// The secret at <paramref name="from"/> written at <paramref name="to"/> with its account and host; null when done, else why not. A read
    /// that finds nothing is said for any family (2026-11-28, #108: the store's own sentence named the SQL tab).
    /// </summary>
    private static string? CopyCredential(string from, string to)
    {
        var read = WindowsCredentials.ReadGeneric(from);
        if (read.NotFound)
        {
            return SqlText.NoCredentialAt(from);
        }

        if (read.Value is not { } secret)
        {
            return read.Error ?? SqlText.NoCredentialAt(from);
        }

        var written = WindowsCredentials.WriteGeneric(to, read.User ?? "", secret, read.Host);
        return written.Error;
    }

    /// <summary>
    /// The entry renamed in its file (its name token alone). A password under its own name moves first (shared when another entry signs in
    /// with the new name's, refused when an unnamed one sits there or a file can't be read to tell), the old let go after unless still in use;
    /// a case-only rename on a store that matches any case keeps it where it is. The offered entry follows, but a hidden global's name stays
    /// the profile entry's (#1). Null when done, else why not.
    /// </summary>
    private string? ConnectionRename(ConnectionManagerSpec spec, ConnectionItem item, string name)
    {
        string from = item.Entry!.Name;
        if (item.BuiltIn)
        {
            return ConnectionBuiltInNotice(Shown(from)).TrimEnd('.');
        }

        if ((spec.NameProblem(name) ?? ConnectionNameRefusal(spec, item, name, from)) is { } bad)
        {
            return ConnectionRenameFailed(Shown(from), bad);
        }

        string path = item.Path!;
        var own = OwnStoredTarget(spec, path, from);
        if (own.Kind is OwnKind.ReadFailed or OwnKind.Unreadable)
        {
            return ConnectionRenameFailed(Shown(from), own.Detail ?? SqlText.NoCredentialAt(own.Target ?? from));
        }

        string? next = own.ReadsDefault ? spec.CredentialPrefix + name : null;
        bool moves = next is not null && !WindowsCredentials.SameCredentialItem(own.Target!, next);
        bool shared = false;
        bool copied = false;
        if (moves)
        {
            var use = TargetInUseAnywhere(next!, (path, from));
            if (use.InUse)
            {
                shared = true;
            }
            else if (use.Unreadable is { } file)
            {
                return ConnectionRenameFailed(Shown(from), ConnectionUnreadableRefusal(file, use.Reason));
            }
            else if (TargetOccupied(next!))
            {
                return ConnectionRenameFailed(Shown(from), ConnectionTargetOrphan(next!));
            }
            else if (own.Kind == OwnKind.Stored)
            {
                if (CopyCredential(own.Target!, next!) is { } failed)
                {
                    return ConnectionRenameFailed(Shown(from), failed);
                }

                copied = true;
            }
        }

        if (ConnectionsFileEdit.RenameConnection(path, from, name, spec.Section, spec.Noun) is { } error)
        {
            if (copied)
            {
                ForgetCredential(next!);   // only what this call wrote
            }

            return ConnectionRenameFailed(Shown(from), error);
        }

        if (moves && own.Kind is OwnKind.Stored or OwnKind.Empty)
        {
            var use = TargetInUseAnywhere(own.Target!);
            bool forgot = use.Free && ForgetCredential(own.Target!);
            if (copied && forgot)
            {
                Sink.Notice(ConnectionPasswordMovedNotice(own.Target!, next!));
            }
            else
            {
                if (copied)
                {
                    Sink.Notice(ConnectionPasswordCopiedNotice(next!));
                }

                if (!use.Free)
                {
                    Sink.Notice(ConnectionPasswordKeptNotice(own.Target!, use.Unreadable, use.Reason));
                }
            }
        }

        if (shared)
        {
            Sink.Notice(ConnectionPasswordSharedNotice(Shown(name), next!));
        }

        if (!item.Hidden && spec.Saved(_settings.Current) is { } saved && saved.Any(n => Same(n, from)))
        {
            Apply(spec.Field, d => spec.Write(d, ConnectionOfferedAfterSave(spec.Saved(d), from, name, offer: true)));
        }

        Sink.Notice(ConnectionRenamedNotice(spec.Noun, Shown(from), Shown(name), item.Global, spec.Admin));
        if (!item.Global && !SameFile(spec) && !Same(from, name) && spec.Usable(spec.PathOf(true)).Any(e => Same(e.Name, from)))
        {
            Sink.Notice(ConnectionRenameUncoveredNotice(spec.Noun, Shown(from)));
        }

        return null;
    }

    /// <summary>
    /// The entry moved to the other file: added there (the raw entry, its note, a relative path written in full, #44) first, then removed
    /// here only while it still reads as copied (#65); a failed remove takes the copy out again, a file the move made going too, and a
    /// rollback that fails is said (#5/#96). Its password stays where it is: the moved entry reads the same name. Null when done, else why not.
    /// </summary>
    private string? ConnectionMove(ConnectionManagerSpec spec, ConnectionItem item)
    {
        string from = item.Path!;
        string to = spec.PathOf(!item.Global);
        string name = item.Entry!.Name;
        if (item.BuiltIn)
        {
            return ConnectionBuiltInNotice(Shown(name));
        }

        var value = ConnectionsFileEdit.EntryValueText(from, name, spec.Section, spec.Noun);
        if (value.Error is { } error)
        {
            return ConnectionMoveFailed(Shown(name), to, error);
        }

        string text = value.Text!;
        string? full = null;
        if (spec.RewriteForMove is { } rewrite)
        {
            var rewritten = rewrite(text, from);
            if (rewritten.Error is { } bad)
            {
                return ConnectionMoveFailed(Shown(name), to, bad);
            }

            (text, full) = (rewritten.Text ?? text, rewritten.Full);
        }

        bool existed = File.Exists(to);
        if (ConnectionsFileEdit.AddConnection(to, name, text, spec.EmptyText, spec.Section, spec.Noun, value.Trailing) is { } added)
        {
            return ConnectionMoveFailed(Shown(name), to, added);
        }

        if (ConnectionsFileEdit.RemoveConnection(from, name, spec.Section, spec.Noun, expectedValue: value.Text) is { } removed)
        {
            if (ConnectionsFileEdit.RemoveConnection(to, name, spec.Section, spec.Noun) is { } back)
            {
                return ConnectionMoveLeftInBoth(Shown(name), from, to, removed + "; " + back);
            }

            if (!existed)
            {
                try
                {
                    File.Delete(to);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DiagnosticLog.Warn("Settings", SqlEditFailedError(to, LogText.Excerpt(ex.Message)));
                }
            }

            return ConnectionMoveFailed(Shown(name), to, removed);
        }

        Sink.Notice(ConnectionMovedNotice(spec.Noun, Shown(name), !item.Global, spec.Admin));
        if (full is not null)
        {
            Sink.Notice(ConnectionPathNowNotice(full));
        }

        return null;
    }

    /// <summary>
    /// SQLite's and DuckDB's move rewrite (2026-11-28, #44): a relative <c>path</c> (not rooted, not <c>~</c>) read from the file the entry
    /// leaves, written in full, so the moved entry opens the same file; the key matched in any case, comments skipped. No change (both null)
    /// for a rooted or <c>~</c> path or none; a path that can't be one refuses the move.
    /// </summary>
    internal static (string? Text, string? Full, string? Error) RewriteRelativePath(string valueText, string fromFile)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(valueText);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return (null, null, null);
            }

            int start = -1;
            int end = -1;
            string? path = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isPath = string.Equals(reader.GetString(), "path", StringComparison.OrdinalIgnoreCase);
                reader.Read();
                if (isPath && reader.TokenType == JsonTokenType.String)
                {
                    start = (int)reader.TokenStartIndex;
                    end = start + reader.ValueSpan.Length + 2;
                    path = reader.GetString();
                }
                else
                {
                    reader.Skip();
                }
            }

            string trimmed = path?.Trim() ?? "";
            if (start < 0 || trimmed.Length == 0 || trimmed.StartsWith('~') || Path.IsPathRooted(trimmed))
            {
                return (null, null, null);
            }

            if (Sqlite.SqliteNamedDatabase.Expand(trimmed, Path.GetDirectoryName(fromFile)) is not { } full)
            {
                return (null, null, Sqlite.SqliteText.BadPath(trimmed));
            }

            string token = "\"" + JsonEncodedText.Encode(full, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
            return (Encoding.UTF8.GetString(bytes, 0, start) + token + Encoding.UTF8.GetString(bytes, end, bytes.Length - end), full, null);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return (null, null, ConnectionsFileEdit.ReadProblem(ex));
        }
    }

    /// <summary>
    /// Deletes an entry (or a refused one that names itself once) after a yes, No first: the question says what happens to its password and
    /// what follows. Its own password goes when no other entry signs in with it; a credential it names, one that can't be read, and a refused
    /// entry's stay. The offered list drops the name (2026-11-28, #23/#48, the user's call: an uncovered global shows not offered), except a
    /// hidden global's (the profile entry's offer, #1) and a built-in's (the built-in, or a global entry of the name, still answers to it, #28).
    /// (Changed, Done): Done when it is gone.
    /// </summary>
    private async Task<(bool Changed, bool Done)> ConnectionDeleteAsync(ConnectionManagerSpec spec, ConnectionItem item, CancellationToken cancellationToken)
    {
        if (item.Entry is null && item.Problem is null)
        {
            return (false, false);
        }

        if (item.BuiltIn && !item.FileBacked)
        {
            Sink.Notice(ConnectionBuiltInNotice(Shown(item.Entry!.Name)));
            return (false, false);
        }

        if (item.Problem is { } problem && (problem.Name is null || ConnectionNamedTwice(spec, item.Path!, problem.Name)))
        {
            Sink.Notice(ConnectionFixInFileNotice);   // a file the loader couldn't read, or a name given twice: fixed in the file
            return (false, false);
        }

        string path = item.Path!;
        string name = item.Entry?.Name ?? item.Problem!.Name!;
        OwnPassword? own = null;
        string sentence = "";
        if (item.Entry is not null)
        {
            var found = OwnStoredTarget(spec, path, name);
            switch (found.Kind)
            {
                case OwnKind.Named:
                    sentence = ConnectionPasswordNamed(found.Target!);
                    break;
                case OwnKind.ReadFailed:
                    sentence = ConnectionPasswordReadFailed(found.Target!, found.Detail ?? "");
                    break;
                case OwnKind.Stored or OwnKind.Empty:
                {
                    var use = TargetInUseAnywhere(found.Target!, (path, name));
                    sentence = use.InUse ? ConnectionPasswordInUse(found.Target!)
                        : use.Unreadable is { } file ? ConnectionPasswordUnreadable(found.Target!, file, use.Reason)
                        : ConnectionPasswordGoes(found.Target!);
                    own = use.Free ? found : null;
                    break;
                }
            }
        }
        else if (spec.CredentialPrefix is not null)
        {
            sentence = ConnectionSkippedPasswordStays;
        }

        bool uncovers = !item.Global && !SameFile(spec) && (item.Entry is not null || spec.RefusedHides)
            && spec.Usable(spec.PathOf(true)).Any(e => Same(e.Name, name));
        bool returns = item.FileBacked && !item.Hidden && !uncovers && spec.BuiltIns.Any(b => Same(b.Name, name));
        string after = (uncovers ? ConnectionDeleteUncovers(spec.Noun, Shown(name)) : "")
            + (returns ? ConnectionBuiltInReturns(Shown(name)) : "")
            + (item.Global && !SameFile(spec) ? ConnectionDeleteGlobalLoses : "");
        if (!await ConfirmAsync(ConnectionDeleteQuestion(spec.Noun, Shown(name), path, sentence, after), cancellationToken, close: false).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return (false, false);
        }

        if (ConnectionsFileEdit.RemoveConnection(path, name, spec.Section, spec.Noun) is { } error)
        {
            Sink.Error(ConnectionDeleteFailed(Shown(name), path, error));
            return (false, false);
        }

        Sink.Notice(ConnectionDeletedNotice(spec.Noun, Shown(name), path) + (item.Global && !SameFile(spec) && !item.BuiltIn ? ConnectionOthersKeep(Shown(name), spec.Admin) : ""));
        if (own is { Target: { } target } && ForgetCredential(target) && own.Value.Kind == OwnKind.Stored)
        {
            Sink.Notice(ConnectionPasswordRemovedNotice(target));
        }

        if (uncovers)
        {
            Sink.Notice(ConnectionDeleteUncoveredNotice(spec.Noun, Shown(name)));
        }
        else if (returns)
        {
            Sink.Notice(ConnectionBuiltInReturns(Shown(name)).TrimStart());
        }

        if (!item.Hidden && !item.BuiltIn && spec.Saved(_settings.Current) is { } saved && saved.Any(n => Same(n, name)))
        {
            Apply(spec.Field, d => spec.Write(d, (spec.Saved(d) ?? []).Where(n => !Same(n, name)).ToList()));
        }

        return (true, true);
    }
}
