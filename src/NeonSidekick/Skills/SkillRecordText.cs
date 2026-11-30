using System.Globalization;
using NeonSidekick.Sessions;

namespace NeonSidekick.Skills;

/// <summary>
/// The words of the skill records and <c>/skills purge</c> (2026-09-30, the user's ask). <c>/skills purge list &lt;age&gt;</c> only
/// lists the skills unused for that long, and <c>/skills purge commit &lt;age&gt;</c> deletes them after a yes/no (the user's
/// grammar, revised twice the same day). The usage error, the notices, the yes/no and the log lines live here, pinned.
/// </summary>
public static class SkillRecordText
{
    public const string PurgeWord = "purge";
    public const string ListWord = "list";
    public const string CommitWord = "commit";

    /// <summary>The screen's <c>/skills</c> usage error: the installer's, and the purge's two forms (<c>/skills revert</c> went on 2026-10-04 for the pane's revert). Pinned.</summary>
    public const string SkillsUsageError = SkillInstallText.UsageError + ", /skills new <name> [--global], or /skills purge list|commit <age>";   // new since 2026-11-30 (Item #27)

    /// <summary>The completion notes on <c>purge list</c> and <c>purge commit</c>. Pinned.</summary>
    public const string ListNote = "show the skills not used for that long: an age, 30 (days), 12h, 90m";

    public const string CommitNote = "delete the skills not used for that long, after a yes/no";

    /// <summary>The completion note on <c>purge</c>. Pinned.</summary>
    public const string PurgeNote = "purge list <age> shows the skills unused for that long; purge commit <age> deletes them";

    /// <summary>The broom the purge's notices wear.</summary>
    public const string Glyph = "🧹 ";

    /// <summary>What <c>/skills purge</c> was given, read by <see cref="ParsePurge"/>.</summary>
    public enum PurgeKind
    {
        /// <summary>Not a purge at all: the caller's other words, or its usage error.</summary>
        None,

        /// <summary><c>purge</c> with words that do not parse: the usage error.</summary>
        Invalid,

        /// <summary><c>purge list &lt;age&gt;</c>: the dry run.</summary>
        List,

        /// <summary><c>purge commit &lt;age&gt;</c>: the delete, after a yes/no.</summary>
        Commit,
    }

    /// <summary>
    /// <c>/skills</c>' argument as a purge: <c>purge list &lt;age&gt;</c> or <c>purge commit &lt;age&gt;</c>, words without case, the age
    /// <see cref="SessionText.TryParseAge"/>'s (<c>30</c> days, <c>12h</c>, <c>90m</c>, <c>1d 6h</c>). <see cref="PurgeKind.None"/> when the
    /// first word is not <c>purge</c>. Pure; pinned.
    /// </summary>
    public static (PurgeKind Kind, TimeSpan Age) ParsePurge(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string[] words = args.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words[0].Equals(PurgeWord, StringComparison.OrdinalIgnoreCase))
        {
            return (PurgeKind.None, TimeSpan.Zero);
        }

        if (words.Length < 3)
        {
            return (PurgeKind.Invalid, TimeSpan.Zero);
        }

        var kind = words[1].Equals(ListWord, StringComparison.OrdinalIgnoreCase) ? PurgeKind.List
            : words[1].Equals(CommitWord, StringComparison.OrdinalIgnoreCase) ? PurgeKind.Commit
            : PurgeKind.Invalid;
        return kind != PurgeKind.Invalid && SessionText.TryParseAge(string.Join(' ', words.Skip(2)), out var age) ? (kind, age) : (PurgeKind.Invalid, TimeSpan.Zero);
    }

    /// <summary><c>1 skill</c> / <c>3 skills</c>.</summary>
    public static string Skills(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " skill" : " skills");

    /// <summary>With nothing that old: <c>(🧹 no skills unused for 30 days)</c>. Pinned.</summary>
    public static string NoneNotice(TimeSpan age) => "(" + Glyph + "no skills unused for " + SessionText.Age(age) + ")";

    /// <summary>The dry run's head line: <c>(🧹 2 skills unused for 30 days; /skills purge commit 30 days deletes them)</c>. Pinned.</summary>
    public static string ListNotice(int count, TimeSpan age, string ageWords) =>
        "(" + Glyph + Skills(count) + " unused for " + SessionText.Age(age) + "; /skills purge commit " + ageWords + " deletes " + (count == 1 ? "it" : "them") + ")";

    /// <summary>
    /// One skill under the dry run's head line, and in the yes/no's caption:
    /// <c>pdf · global · last used 2026-08-01 14:05</c>, or <c>· never used, modified 2026-07-30 09:12</c>. Pinned.
    /// </summary>
    public static string Line(SkillRecord record, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(zone);
        string when = record.LastUsed is { } used
            ? "last used " + SessionText.Moment(used, zone)
            : "never used, modified " + SessionText.Moment(record.Reference, zone);
        return record.Folder + " · " + SkillScopes.Name(record.Scope) + " · " + when;
    }

    /// <summary>The table's column titles, in order. Pinned.</summary>
    public static readonly IReadOnlyList<string> TableHeaders = ["Skill", "Scope", "Last used", "Modified"];

    /// <summary>The last-used cell of a skill never loaded. Pinned.</summary>
    public const string NeverUsed = "never";

    /// <summary>The space between two columns of <see cref="Table"/>.</summary>
    public const int ColumnGap = 3;

    /// <summary>
    /// The dry run's list as a table (2026-09-30, the user's ask: straighter columns than one dotted line per skill). The rows
    /// are a header (<see cref="TableHeaders"/>), then one per skill: its folder, <c>global</c> or <c>profile</c>, when it was last
    /// used (<see cref="NeverUsed"/> for never), and when it was last changed. Each column is padded to its widest cell in
    /// terminal cells (<see cref="UI.TextCells.Width"/>), so a wide character in a folder name keeps the columns straight. The
    /// last column carries no padding.
    /// </summary>
    public static IReadOnlyList<string> Table(IReadOnlyList<SkillRecord> records, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(zone);
        var rows = new List<string[]> { TableHeaders.ToArray() };
        foreach (var record in records)
        {
            rows.Add(
            [
                record.Folder,
                SkillScopes.Name(record.Scope),
                record.LastUsed is { } used ? SessionText.Moment(used, zone) : NeverUsed,
                SessionText.Moment(record.Modified > record.Created ? record.Modified : record.Created, zone),
            ]);
        }

        int columns = TableHeaders.Count;
        var widths = new int[columns];
        foreach (var row in rows)
        {
            for (int c = 0; c < columns; c++)
            {
                widths[c] = Math.Max(widths[c], UI.TextCells.Width(row[c]));
            }
        }

        var lines = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            var line = new System.Text.StringBuilder();
            for (int c = 0; c < columns; c++)
            {
                line.Append(row[c]);
                if (c < columns - 1)
                {
                    line.Append(' ', widths[c] - UI.TextCells.Width(row[c]) + ColumnGap);
                }
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    /// <summary>The yes/no: <c>🧹 Delete 2 skills unused for 30 days?</c> Pinned.</summary>
    public static string CommitPrompt(int count, TimeSpan age) => Glyph + "Delete " + Skills(count) + " unused for " + SessionText.Age(age) + "?";

    /// <summary>After the commit: <c>(🗑️ deleted 2 skills unused for 30 days: pdf, haiku)</c>. Pinned.</summary>
    public static string PurgedNotice(IReadOnlyList<string> folders, TimeSpan age)
    {
        ArgumentNullException.ThrowIfNull(folders);
        return "(🗑️ deleted " + Skills(folders.Count) + " unused for " + SessionText.Age(age) + ": " + string.Join(", ", folders) + ")";
    }

    /// <summary>A skill whose folder would not go: <c>Could not delete the skill pdf (global): …</c>; its record stays. Pinned.</summary>
    public static string PurgeFailedError(SkillRecord record, string detail)
    {
        ArgumentNullException.ThrowIfNull(record);
        return "Could not delete the skill " + record.Folder + " (" + SkillScopes.Name(record.Scope) + ")" + (string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail);
    }

    // ── log lines (Skills) ──────────────────────────────────────────────────

    public static string CreatedLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " created";

    public static string ModifiedLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " modified";

    public static string UsedLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " used";

    public static string MovedLogLine(SkillScope from, SkillScope to, string folder) => "Skill record: " + Key(from, folder) + " moved to " + SkillScopes.Name(to);

    public static string MovedToProfileLogLine(string folder, string profile) => "Skill record: " + Key(SkillScope.Profile, folder) + " moved to profile " + profile;

    public static string RenamedLogLine(SkillScope scope, string from, string to) => "Skill record: " + Key(scope, from) + " renamed to " + to;

    public static string DeletedLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " deleted";

    public static string FoundLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " found on disk, added";

    public static string GoneLogLine(SkillScope scope, string folder) => "Skill record: " + Key(scope, folder) + " gone from disk, removed";

    public static string ProfileRenamedLogLine(string from, string to, int rows) =>
        string.Create(CultureInfo.InvariantCulture, $"Skill records: profile \"{from}\" renamed to \"{to}\" ({rows} rows)");

    public static string ProfileForgottenLogLine(string profile) => "Skill records: profile \"" + profile + "\" no longer exists, its rows removed";

    /// <summary><c>Skill record: global/pdf data/big.json's earlier text is too long to keep as a revision</c>. Pinned.</summary>
    public static string RevisionSkippedLogLine(SkillScope scope, string folder, string path) =>
        "Skill record: " + Key(scope, folder) + " " + path + "'s earlier text is too long to keep as a revision";

    /// <summary><c>Skill record: profile/haiku SKILL.md's hand edit is not kept (too long, or not read)</c> (2026-10-04). Pinned.</summary>
    public static string HandCopySkippedLogLine(SkillScope scope, string folder) =>
        "Skill record: " + Key(scope, folder) + " " + SkillCatalog.FileName + "'s hand edit is not kept (too long, or not read)";

    /// <summary>
    /// <c>Skill reverted: profile/haiku SKILL.md to before a reflection write at 2026-10-02T…</c>; <c>… SKILL.md to the hand edit of …</c>
    /// for a hand-edit copy (2026-10-04). Pinned.
    /// </summary>
    public static string RevertedLogLine(SkillScope scope, string folder, SkillRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return "Skill reverted: " + Key(scope, folder) + " " + RevertDetail(revision);
    }

    /// <summary>
    /// The revert's event detail and log line's tail: <c>SKILL.md to before a model write at …</c>, <c>SKILL.md to the hand edit of …</c>,
    /// <c>SKILL.md to before a revert at …</c>.
    /// </summary>
    public static string RevertDetail(SkillRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        string at = SessionStore.Stamp(revision.At);
        return revision.IsHandEdit ? revision.Path + " to the hand edit of " + at
            : revision.Actor == SkillActors.Revert ? revision.Path + " to before a revert at " + at
            : revision.Path + " to before a " + revision.Actor + " write at " + at;
    }

    /// <summary><c>Skill records: imported 14 events from profile "neon"'s sessions.db</c>. Pinned.</summary>
    public static string ImportedLogLine(string profile, int events) =>
        string.Create(CultureInfo.InvariantCulture, $"Skill records: imported {events} events from profile \"{profile}\"'s {SessionStore.FileName}");

    // ── The Skills pane's revert (2026-10-04; /skills revert from 2026-10-02 until then) ───────

    /// <summary>The skill page's row word. Pinned.</summary>
    public const string RevertWord = "revert";

    /// <summary>The version list's caption. Pinned.</summary>
    public const string VersionsCaption = "Pick a version to put back; the current text is kept first, so you can come back to it.";

    /// <summary>The version list's caption led by the version the skill is at now (2026-10-07), as the Offered tab counts it: <c>Now v4. Pick…</c>. Pinned.</summary>
    public static string VersionsCaptionAt(int current) =>
        "Now v" + current.ToString(System.Globalization.CultureInfo.InvariantCulture) + ". " + VersionsCaption;

    /// <summary>The revert row on a skill with no version kept. Pinned.</summary>
    public static string NoVersionsNotice(string name) =>
        "(" + RevertGlyph + "nothing to revert: no earlier version of " + name + " is kept yet)";

    /// <summary>
    /// A version's words on the list, after its path: <c>before the model's change at 2026-10-04 14:05</c>, <c>not there before the
    /// model's change at …</c> (restoring removes the file), <c>your edit of …</c>, <c>before a revert at …</c>. Pinned.
    /// </summary>
    public static string VersionText(SkillRevision revision, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(zone);
        string at = SessionText.Moment(revision.At, zone);
        if (revision.IsHandEdit)
        {
            return "your edit of " + at;
        }

        if (revision.Actor == SkillActors.Revert)
        {
            return (revision.Content is null ? "not there " : "") + "before a revert at " + at;
        }

        return (revision.Content is null ? "not there " : "") + "before " + ActorPhrase(revision.Actor) + " change at " + at;
    }

    /// <summary>The mark after the version the file holds now. Pinned.</summary>
    public const string CurrentMark = "· current";

    /// <summary>
    /// The one place a revert's outcome becomes words: the notice for a revert done, else the error (an unchanged file is a notice too,
    /// with nothing done). The bool says whether the skill changed.
    /// </summary>
    public static (bool Ok, string Text) RevertText(string name, SkillRevert revert, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(revert);
        return revert.Outcome switch
        {
            SkillRevertOutcome.Reverted => (true, RevertedNotice(name, revert.Revision!, zone)),
            SkillRevertOutcome.NoRevision => (false, VersionGoneError(name)),
            SkillRevertOutcome.Unchanged => (false, UnchangedNotice(name)),
            SkillRevertOutcome.NotKept => (false, NotKeptError(name, revert.Revision?.Path ?? SkillCatalog.FileName)),
            SkillRevertOutcome.Locked => (false, LockedNotice(name)),
            SkillRevertOutcome.Disabled => (false, DisabledNotice(name)),
            // Its own arm (2026-10-13): the fallback below would read as a failure with no reason.
            SkillRevertOutcome.GlobalOff => (false, GlobalOffNotice(name)),
            _ => (false, RevertFailedError(name, revert.Edit?.Detail ?? "")),
        };
    }

    /// <summary>The removing of one kept version (2026-10-07), the yes/no's title: <c>↩️ Remove v3 of haiku?</c>. Pinned.</summary>
    public static string RemoveVersionQuestion(string name, string label) =>
        RevertGlyph + "Remove " + (label.Length > 0 ? label : "this entry") + " of " + name + "?";

    /// <summary>Under it, which version: <c>SKILL.md, before the model's change at …; it can no longer be put back.</c> Pinned.</summary>
    public static string RemoveVersionCaption(SkillRevision revision, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return revision.Path + ", " + VersionText(revision, zone) + "; it can no longer be put back.";
    }

    /// <summary>The putting back of a kept version (later on 2026-10-07, the user's ask), the yes/no's title: <c>↩️ Put v2 of haiku back?</c>. Pinned.</summary>
    public static string PutBackQuestion(string name, string label) =>
        RevertGlyph + "Put " + (label.Length > 0 ? label : "this entry") + " of " + name + " back?";

    /// <summary>Under it, which version and that nothing is lost: <c>SKILL.md, before the model's change at …; the text in place is kept first.</c> Pinned.</summary>
    public static string PutBackCaption(SkillRevision revision, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return revision.Path + ", " + VersionText(revision, zone) + "; the text in place is kept first.";
    }

    /// <summary>The clearing of every kept version (2026-10-07), the yes/no's title. Pinned.</summary>
    public static string ClearVersionsQuestion(string name, int count) =>
        RevertGlyph + "Remove all " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " kept version" : " kept versions") + " of " + name + "?";

    /// <summary>Under it. Pinned.</summary>
    public const string ClearVersionsCaption = "The text in place stays; none of them can be put back.";

    /// <summary>After one is removed. Pinned.</summary>
    public static string VersionRemovedNotice(string name, string label) =>
        "(" + RevertGlyph + "removed " + (label.Length > 0 ? label : "an entry") + " of " + name + ")";

    /// <summary>After all are cleared. Pinned.</summary>
    public static string VersionsClearedNotice(string name, int count) =>
        "(" + RevertGlyph + "removed " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " kept version" : " kept versions") + " of " + name + ")";

    /// <summary><c>Skill versions forgotten: global/haiku, 9</c>. Pinned.</summary>
    public static string VersionsForgottenLogLine(SkillScope scope, string folder, int count) =>
        "Skill versions forgotten: " + Key(scope, folder) + ", " + count.ToString(CultureInfo.InvariantCulture);

    // ── The lock (2026-10-07, the user's ask: SkillLock) ───────

    /// <summary>The lock's glyph, on the Offered tab's version cell, the notices and the footer.</summary>
    public const string LockGlyph = "🔒";

    /// <summary>The unlock's glyph, its notice's.</summary>
    public const string UnlockGlyph = "🔓";

    /// <summary>A change refused on the pane because the skill is locked: <c>(🔒 haiku is locked: unlock it first)</c>. Pinned.</summary>
    public static string LockedNotice(string name) => "(" + LockGlyph + " " + name + " is locked: unlock it first)";

    /// <summary>After the page's lock row: <c>(🔒 locked haiku)</c> / <c>(🔓 unlocked haiku)</c>. Pinned.</summary>
    public static string LockSetNotice(string name, bool locked) => "(" + (locked ? LockGlyph + " locked " : UnlockGlyph + " unlocked ") + name + ")";

    /// <summary>The lock file could not be written or removed. Pinned.</summary>
    public static string LockFailedError(string name, string detail) => "Could not change the lock of " + name + ": " + detail;

    /// <summary>The Offered tab's footer line under a locked skill's description. Pinned.</summary>
    public const string LockedFooter = LockGlyph + " Locked: only you can change it; unlock it on its page.";

    /// <summary><c>Skill locked: profile/haiku</c> / <c>Skill unlocked: …</c>. Pinned.</summary>
    public static string LockedLogLine(SkillScope scope, string folder, bool locked) => "Skill " + (locked ? "locked: " : "unlocked: ") + Key(scope, folder);

    // ── The disable (2026-10-09, the user's ask: SkillDisable) ───────

    /// <summary>The disable's glyph (the user's pick), in the lock's place on the Offered tab's version cell (it wins over the lock), the notices and the footer.</summary>
    public const string DisabledGlyph = "⛔";

    /// <summary>The enable's glyph, its notice's.</summary>
    public const string EnabledGlyph = "✅";

    /// <summary>
    /// A change refused because the skill is a global one and this profile has <c>Global skills</c> off (2026-10-13): the pane's notice
    /// for a revert, a move, a rename, a delete, a lock, a disable, and the purge's. Pinned.
    /// </summary>
    public static string GlobalOffNotice(string name) => "(" + name + " is a global skill and Global skills is off for this profile: nothing changed)";

    /// <summary>The Debug line for a record a profile with <c>Global skills</c> off left alone (2026-10-13).</summary>
    public static string GlobalOffSkippedLogLine(string what) => "Global skills is off for this profile: the global record of " + what + " left as it is";

    /// <summary>A content change refused on the pane because the skill is disabled: <c>(⛔ haiku is disabled: enable it first)</c>. Pinned.</summary>
    public static string DisabledNotice(string name) => "(" + DisabledGlyph + " " + name + " is disabled: enable it first)";

    /// <summary>After the page's disable row: <c>(⛔ disabled haiku)</c> / <c>(✅ enabled haiku)</c>. Pinned.</summary>
    public static string DisableSetNotice(string name, bool disabled) => "(" + (disabled ? DisabledGlyph + " disabled " : EnabledGlyph + " enabled ") + name + ")";

    /// <summary>The disable file could not be written or removed. Pinned.</summary>
    public static string DisableFailedError(string name, string detail) => "Could not change whether " + name + " is disabled: " + detail;

    /// <summary>The Offered tab's footer line under a disabled skill's description. Pinned.</summary>
    public const string DisabledFooter = DisabledGlyph + " Disabled: never offered; a reflection sees it but cannot change it. Enable it on its page.";

    /// <summary><c>Skill disabled: profile/haiku</c> / <c>Skill enabled: …</c>. Pinned.</summary>
    public static string DisabledLogLine(SkillScope scope, string folder, bool disabled) => "Skill " + (disabled ? "disabled: " : "enabled: ") + Key(scope, folder);

    /// <summary>The undo glyph the revert's notices wear.</summary>
    public const string RevertGlyph = "↩️ ";

    /// <summary>A version dropped from the list since it was shown (past the cap). Pinned.</summary>
    public static string VersionGoneError(string name) => "Not reverted: that version of " + name + " is no longer kept.";

    /// <summary>The file holds the picked version already. Pinned.</summary>
    public static string UnchangedNotice(string name) => "(" + RevertGlyph + name + " holds that version already: nothing changed)";

    /// <summary>After the revert: <c>(↩️ haiku: SKILL.md is back as it was before a reflection's change at 2026-10-02 14:05)</c>; <c>… removed, as before …</c> for a file the change created. Pinned.</summary>
    public static string RevertedNotice(string name, SkillRevision revision, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(zone);
        string at = SessionText.Moment(revision.At, zone);
        if (revision.IsHandEdit)
        {
            // A hand edit's copy (2026-10-04): (↩️ haiku: SKILL.md is back to your edit of …).
            return "(" + RevertGlyph + name + ": " + revision.Path + " is back to your edit of " + at + ")";
        }

        string what = revision.Content is null ? revision.Path + " is removed: it did not exist" : revision.Path + " is back as it was";
        string before = revision.Actor == SkillActors.Revert ? "before a revert at " : "before " + ActorPhrase(revision.Actor) + " change at ";
        return "(" + RevertGlyph + name + ": " + what + " " + before + at + ")";
    }

    /// <summary>
    /// The revert refused because the file's current text cannot be kept first (2026-10-04: longer than
    /// <see cref="SkillRecordStore.MaxRevisionChars"/>, or not read), so the restore would lose it. Pinned.
    /// </summary>
    public static string NotKeptError(string name, string path) =>
        "Not reverted: " + name + "'s " + path + " is too long to keep (over " + SkillRecordStore.MaxRevisionChars.ToString("N0", CultureInfo.InvariantCulture) + " characters) or could not be read, so a revert would lose it; change it by hand instead.";

    /// <summary>The revert that could not write: <c>Could not revert haiku: …</c>. Pinned.</summary>
    public static string RevertFailedError(string name, string detail) => "Could not revert " + name + (string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail);

    /// <summary><c>a reflection's</c>, <c>the model's</c>, <c>an install's</c>, <c>your</c>.</summary>
    public static string ActorPhrase(string actor) => actor switch
    {
        SkillActors.Reflection => "a reflection's",
        SkillActors.Model => "the model's",
        SkillActors.Install => "an install's",
        SkillActors.Revert => "a revert's",
        _ => "your",
    };

    /// <summary>The install update page's warning when reflections changed the installed skill (2026-10-02). Pinned.</summary>
    public static string ChangedSinceInstallWarning(int writes) =>
        string.Create(CultureInfo.InvariantCulture, $"A reflection changed this skill {writes}× since it was installed; updating replaces that (the skill's revert in /skills brings the SKILL.md back).");

    /// <summary><c>Skills reconciled: 2 added, 1 removed, 1 modified (global + profile neon)</c>. Pinned.</summary>
    public static string ReconciledLogLine(SkillReconcile result, string profile) =>
        string.Create(CultureInfo.InvariantCulture, $"Skills reconciled: {result.Added} added, {result.Removed} removed, {result.Modified} modified{(result.ProfilesForgotten > 0 ? $", {result.ProfilesForgotten} profiles forgotten" : "")} (global + profile {profile})");

    /// <summary><c>Skill purged: global/pdf (last used never, modified 2026-07-30T…)</c>. Pinned.</summary>
    public static string PurgedLogLine(SkillRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return "Skill purged: " + Key(record.Scope, record.Folder) + " (last used " + (record.LastUsed is { } used ? SessionStore.Stamp(used) : "never") + ", modified " + SessionStore.Stamp(record.Modified) + ")";
    }

    /// <summary><c>Skills purge: 2 deleted, 0 failed, unused for 30 days</c>. Pinned.</summary>
    public static string PurgeSummaryLogLine(int deleted, int failed, TimeSpan age) =>
        string.Create(CultureInfo.InvariantCulture, $"Skills purge: {deleted} deleted, {failed} failed, unused for {SessionText.Age(age)}");

    private static string Key(SkillScope scope, string folder) => SkillScopes.Name(scope) + "/" + folder;
}
