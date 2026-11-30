using System.Text;
using NeonSidekick.Files;

namespace NeonSidekick.Skills;

/// <summary>What a <see cref="SkillEditor"/> act came to.</summary>
public enum SkillEditOutcome
{
    Created,
    Updated,
    BadName,
    Exists,
    Missing,
    EmptyDescription,
    DescriptionTooLong,
    EmptyInstructions,
    InstructionsTooLong,
    NothingToChange,
    Unparseable,
    Failed,

    /// <summary>A create for a name that is already a skill in another writable root (the result's scope is where it lives): a copy would hide it (2026-09-16).</summary>
    ExistsElsewhere,

    /// <summary>A create or update for a name that is a skill in the external folder, which the app never writes (2026-09-16).</summary>
    ExternalReadOnly,

    /// <summary>The pane moved the folder between the profile and global roots (<see cref="SkillEditor.Move"/>, 2026-09-18); the result's scope is the destination.</summary>
    Moved,

    /// <summary>The pane removed the folder and everything in it (<see cref="SkillEditor.Delete"/>, 2026-09-18), after a confirmation.</summary>
    Deleted,

    /// <summary>The pane renamed the folder and rewrote the frontmatter's <c>name</c> line (<see cref="SkillEditor.Rename"/>, 2026-09-21); the result's name is the new one.</summary>
    Renamed,

    /// <summary><c>write_file</c> wrote a supporting file beside the SKILL.md (2026-09-27); the result's detail is the file tools' sentence (<c>FileText.Wrote</c>).</summary>
    FileWritten,

    /// <summary><c>edit_file</c> changed a supporting file (2026-09-27); the detail is <c>FileText.Edited</c>'s sentence.</summary>
    FileEdited,

    /// <summary>A file action named the SKILL.md, the app's <c>.neon-source.json</c> or a path in a folder the skill never keeps (<see cref="SkillCatalog.SkippedFolders"/>); the result's path is what was named.</summary>
    ProtectedFile,

    /// <summary>A file action the file layer refused (outside the folder, too long, <c>old_text</c> not found…); the detail is its sentence.</summary>
    FileRefused,

    /// <summary>The skill is locked (2026-10-07, <see cref="SkillLock"/>): no change of any kind until the user unlocks it.</summary>
    Locked,

    /// <summary>
    /// The skill is disabled (2026-10-09, <see cref="SkillDisable"/>): its content is not changed — an update, a file action, a revert —
    /// and its name is not created again until the user enables it; the pane's rename, move and delete still act.
    /// </summary>
    Disabled,

    /// <summary>
    /// The user said no to a reflection's write (2026-10-12, <c>Reflection confirm mode</c>, <see cref="SkillProposal"/>): nothing was written,
    /// and the reflection ends there.
    /// </summary>
    Declined,

    /// <summary>
    /// The global root is switched off for this profile (2026-10-13, <c>Global skills</c>, <see cref="SkillRoots.GlobalOn"/>): nothing is
    /// written there — a create, a move to or from it, a rename, delete or revert of a skill that lives there, an install into it.
    /// </summary>
    GlobalOff,

    /// <summary>
    /// The folder was copied into another profile's skills (2026-10-25, <see cref="SkillEditor.CopyFolder"/>: <c>/profile push|pull skills</c>
    /// and the Skills pane's copy); the original stays where it was.
    /// </summary>
    Copied,

    /// <summary>A convert's delete found no bin on the drive (2026-11-29, the review of 48472034's #36): nothing was deleted; the caller asks before deleting for good.</summary>
    NoBin,
}

/// <summary>
/// The outcome, the skill's name and scope, the bytes written, a detail for the failures; and
/// <paramref name="Summary"/> — the model's own sentence on what changed, from the tool's
/// <c>summary</c> argument (2026-09-19; empty when it gave none), never part of the skill.
/// <paramref name="Path"/> is the supporting file a <c>write_file</c> / <c>edit_file</c> named (2026-09-27), relative to the skill folder.
/// </summary>
public sealed record SkillEditResult(SkillEditOutcome Outcome, string Name, SkillScope Scope, long Bytes = 0, string Detail = "", int Length = 0, string Summary = "", string Path = "")
{
    /// <summary>
    /// What a write replaced (2026-10-02, the revisions the Skills pane's revert puts back): the SKILL.md's text before an update, a
    /// supporting file's before a <c>write_file</c> / <c>edit_file</c>. Null when nothing was there (<see cref="Existed"/> false) or the old
    /// text was longer than <see cref="SkillRecordStore.MaxRevisionChars"/> and not read.
    /// </summary>
    public string? Previous { get; init; }

    /// <summary>How <see cref="SkillEditor.Recycle"/> removed the folder (2026-11-28, Item #14 of the /usage cleanup): the bin, or for good.</summary>
    public Files.DeleteWay Way { get; init; }

    /// <summary>Whether the file the write replaced was there before it (false for a create, a new supporting file).</summary>
    public bool Existed { get; init; }
}

/// <summary>
/// The write side of the skills, used by <c>skill_editor</c> (<see cref="Create"/>, <see cref="Update"/>)
/// and, since 2026-09-18, by the <c>/skill</c> pane (<see cref="Move"/>, <see cref="Delete"/>, and <see cref="Rename"/> since 2026-09-21):
/// <see cref="Create"/> makes <c>&lt;root&gt;\&lt;name&gt;\SKILL.md</c> from a description and the
/// instructions, <see cref="Update"/> rewrites one or both in an existing file and carries its other
/// frontmatter lines through, <see cref="Move"/> renames the folder under the other writable root and
/// <see cref="Delete"/> removes it with everything in it; <see cref="WriteFile"/> and <see cref="EditFile"/>
/// (2026-09-27) write the files beside the <c>SKILL.md</c>, never it. Only the profile and global roots are written
/// (<see cref="SkillScopes.Writable"/>); the external folder is other clients' and read-only here. The
/// model's tool never deletes or moves a skill — the pane does, after a confirmation, and only a folder
/// that sits right under its root (<see cref="Move"/> and <see cref="Delete"/> check before they act).
/// The file is written whole to a temp name and moved over (the <c>MemoryStore</c> shape), UTF-8 without
/// a BOM. A model's mistake is an outcome, never an exception.
///
/// <para>A name is one skill across the roots (2026-09-16, after a model asked to update a global
/// skill wrote a profile copy that shadowed it): <see cref="Create"/> refuses a name that is a skill
/// in any root the catalog reads (<see cref="Find"/>), and <see cref="Update"/> changes the skill
/// where it lives when the named root has none — the result carries the real scope.</para>
///
/// <para>A name may be any valid one, a built-in command's word included: from 2026-09-17 until
/// later on 2026-09-18 <see cref="Create"/> refused <c>help</c>, <c>learn</c>, <c>exit</c> and the
/// rest, since under <c>Skill slash commands</c> every loaded skill was a <c>/&lt;name&gt;</c>
/// command that a base command won; the commands went with the switch (the user's call: the
/// <c>#</c>-mention never collides), and the rule with them.</para>
/// </summary>
public static class SkillEditor
{
    /// <summary>Characters of instructions accepted at most — the specification wants a body under 500 lines.</summary>
    public const int MaxInstructionChars = 64_000;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Where <paramref name="name"/> is already a skill (a folder holding <c>SKILL.md</c>), checked
    /// in precedence order; null when nowhere. The external root only while <paramref name="external"/>
    /// says the catalog reads it — a skill there is invisible otherwise, and no reason to refuse. The global root only while the
    /// roots read it (2026-10-13, <see cref="SkillRoots.GlobalOn"/>), for the same reason.
    /// </summary>
    public static SkillScope? Find(SkillRoots roots, string name, bool external)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        foreach (var scope in new[] { SkillScope.Profile, SkillScope.Global, SkillScope.External })
        {
            if ((scope == SkillScope.External && !external) || !roots.Reads(scope))
            {
                continue;
            }

            if (File.Exists(Path.Combine(roots.Of(scope), name, SkillCatalog.FileName)))
            {
                return scope;
            }
        }

        // A trusted project skill's name (2026-11-23): only when the caller passed them (the editors), and never a folder to open.
        return roots.ProjectNames.Contains(name, StringComparer.Ordinal) ? SkillScope.Project : null;
    }

    /// <summary>A new skill; refused when the folder is already there, or the name is a skill in any other root the catalog reads.</summary>
    /// <param name="external">Whether the external root is read (the setting <c>Use external skills</c>): a skill there blocks the name too.</param>
    /// <param name="blankBody">The frontmatter alone, no instructions (2026-11-30, Item #27, the user's ask: <c>/skills</c>' <c>new skill…</c> ›
    /// <c>save empty draft</c>, the body written later in the editor): the empty-instructions refusal skipped, every other check kept.</param>
    public static SkillEditResult Create(SkillRoots roots, SkillScope scope, string name, string description, string instructions, bool external, bool blankBody = false)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(instructions);
        name = name.Trim();
        if (roots.Hides(scope))
        {
            // The global root switched off for this profile (2026-10-13): nothing new goes there.
            return new SkillEditResult(SkillEditOutcome.GlobalOff, name, scope);
        }

        if (!SkillFrontmatter.IsValidName(name))
        {
            return new SkillEditResult(SkillEditOutcome.BadName, name, scope);
        }

        string flat = SkillFrontmatter.Flatten(description);
        if (Check(flat, blankBody ? "x" : instructions, name, scope) is { } refused)
        {
            return refused;
        }

        if (blankBody)
        {
            instructions = "";
        }

        string directory = Path.Combine(roots.Of(scope), name);
        if (Directory.Exists(directory) || File.Exists(directory))
        {
            // A disabled skill's name says why it is taken (2026-10-09): the model sees no such skill in its catalog.
            return new SkillEditResult(SkillDisable.IsDisabled(directory) ? SkillEditOutcome.Disabled : SkillEditOutcome.Exists, name, scope);
        }

        // The name is one skill across the roots: a copy here would shadow the one there.
        switch (Find(roots, name, external))
        {
            case SkillScope.External or SkillScope.Project:
                return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, name, Find(roots, name, external)!.Value, Detail: Llm.Tools.SkillEditorTool.CreateAction);
            case { } elsewhere:
                return new SkillEditResult(SkillDisable.IsDisabled(Path.Combine(roots.Of(elsewhere), name)) ? SkillEditOutcome.Disabled : SkillEditOutcome.ExistsElsewhere, name, elsewhere);
        }

        return Write(directory, name, scope, SkillFrontmatter.Write(name, flat, [], instructions), SkillEditOutcome.Created);
    }

    /// <summary>
    /// A new description, new instructions or both for an existing skill. When the named root has no
    /// such skill the one in the other writable root is changed instead (the result's scope says which);
    /// a skill in the external folder alone is refused. A file whose frontmatter cannot be read is
    /// rewritten only when both are given (its other lines are lost then). With the global root switched off for this profile
    /// (2026-10-13, <see cref="SkillRoots.GlobalOn"/>) a global <paramref name="scope"/> is read as the profile's — an update's scope is
    /// only a first guess, and a global skill the profile cannot see answers <see cref="SkillEditOutcome.Missing"/> like any other.
    /// </summary>
    /// <param name="external">Whether the external root is read: a skill only there answers <see cref="SkillEditOutcome.ExternalReadOnly"/>, not <see cref="SkillEditOutcome.Missing"/>.</param>
    public static SkillEditResult Update(SkillRoots roots, SkillScope scope, string name, string? description, string? instructions, bool external)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        // Before the root is read (2026-10-13, the review's finding): a global scope went straight to the global file.
        scope = Visible(roots, scope);
        if (!SkillFrontmatter.IsValidName(name))
        {
            return new SkillEditResult(SkillEditOutcome.BadName, name, scope);
        }

        string directory = Path.Combine(roots.Of(scope), name);
        string file = Path.Combine(directory, SkillCatalog.FileName);
        if (!File.Exists(file))
        {
            // Not here: where it lives, if anywhere — never a hint to create a copy of a skill that exists.
            switch (Find(roots, name, external))
            {
                case SkillScope.External or SkillScope.Project:
                    return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, name, Find(roots, name, external)!.Value);
                case { } found:
                    scope = found;
                    directory = Path.Combine(roots.Of(scope), name);
                    file = Path.Combine(directory, SkillCatalog.FileName);
                    break;
                default:
                    return new SkillEditResult(SkillEditOutcome.Missing, name, scope);
            }
        }

        if (SkillLock.IsLocked(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, name, scope);
        }

        if (SkillDisable.IsDisabled(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Disabled, name, scope);
        }

        bool hasDescription = !string.IsNullOrWhiteSpace(description);
        bool hasInstructions = !string.IsNullOrWhiteSpace(instructions);
        if (!hasDescription && !hasInstructions)
        {
            return new SkillEditResult(SkillEditOutcome.NothingToChange, name, scope);
        }

        string? flat = hasDescription ? SkillFrontmatter.Flatten(description!) : null;
        // The absent half is checked as a stand-in: only what was given can be wrong.
        if (Check(flat ?? "x", hasInstructions ? instructions! : "x", name, scope) is { } refused)
        {
            return refused;
        }

        string text;
        try
        {
            text = WorkingDirectory.Decode(File.ReadAllBytes(file), out _);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, name, scope, Detail: ex.Message);
        }

        IReadOnlyList<string> other = [];
        string body = "";
        string current = "";
        if (SkillFrontmatter.TryParse(text, out var frontmatter, out body, out string? problem))
        {
            other = frontmatter!.OtherLines;
            current = frontmatter.Description;
        }
        else if (!hasDescription || !hasInstructions)
        {
            return new SkillEditResult(SkillEditOutcome.Unparseable, name, scope, Detail: problem ?? "");
        }

        var written = Write(directory, name, scope, SkillFrontmatter.Write(name, flat ?? current, other, hasInstructions ? instructions! : body), SkillEditOutcome.Updated);
        return written.Outcome == SkillEditOutcome.Updated ? written with { Previous = Kept(text), Existed = true } : written;
    }

    /// <summary>
    /// <paramref name="scope"/> as an update or a file action reads it (2026-10-13): the profile's in place of a global root this profile
    /// has switched off, so the write can only land in a root the profile sees — a hidden global skill is <see cref="SkillEditOutcome.Missing"/>.
    /// </summary>
    private static SkillScope Visible(SkillRoots roots, SkillScope scope) => roots.Hides(scope) ? SkillScope.Profile : scope;

    /// <summary>A replaced text as a revision keeps it: null past <see cref="SkillRecordStore.MaxRevisionChars"/>.</summary>
    private static string? Kept(string? text) => text is null || text.Length > SkillRecordStore.MaxRevisionChars ? null : text;

    /// <summary>
    /// The revert (2026-10-02; the Skills pane's since 2026-10-04, <see cref="SkillRecords.Restore"/>): <paramref name="content"/> put back as the whole of <paramref name="path"/> (<c>SKILL.md</c> or a
    /// supporting file, relative to the folder) of the skill in <paramref name="directory"/>, or the file removed when
    /// <paramref name="content"/> is null (the write being undone created it). Raw text, no frontmatter check: the revision was the
    /// file as it was. The external root is never written (<see cref="SkillEditOutcome.ExternalReadOnly"/>); a path outside the
    /// folder is <see cref="SkillEditOutcome.FileRefused"/>. The result carries what it replaced, as every write does.
    /// </summary>
    public static SkillEditResult Restore(SkillRoots roots, SkillScope scope, string directory, string name, string path, string? content)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(path);
        if (SkillScopes.IsReadOnly(scope))
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, name, scope);
        }

        if (roots.Hides(scope))
        {
            // The global root switched off for this profile (2026-10-13): a revert there is refused like any write.
            return new SkillEditResult(SkillEditOutcome.GlobalOff, name, scope);
        }

        if (SkillLock.IsLocked(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, name, scope);
        }

        if (SkillDisable.IsDisabled(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Disabled, name, scope);
        }

        bool skillFile = string.Equals(path, SkillCatalog.FileName, StringComparison.OrdinalIgnoreCase);
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            string full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return new SkillEditResult(SkillEditOutcome.FileRefused, name, scope, Detail: path, Path: path);
            }

            bool existed = File.Exists(full);
            string? previous = existed ? Kept(WorkingDirectory.Decode(File.ReadAllBytes(full), out _)) : null;
            var done = skillFile ? SkillEditOutcome.Updated : SkillEditOutcome.FileWritten;
            if (content is null)
            {
                if (skillFile)
                {
                    // A skill always has its SKILL.md; a revision never says it had none.
                    return new SkillEditResult(SkillEditOutcome.FileRefused, name, scope, Detail: path, Path: path);
                }

                File.Delete(full);
                return new SkillEditResult(done, name, scope, Path: path) { Previous = previous, Existed = existed };
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            string temp = $"{full}.{Guid.NewGuid():N}.tmp";
            byte[] bytes = Utf8NoBom.GetBytes(content);
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, full, overwrite: true);
            }
            catch
            {
                try { File.Delete(temp); } catch { /* best effort */ }
                throw;
            }

            return new SkillEditResult(done, name, scope, bytes.Length, Path: skillFile ? "" : path) { Previous = previous, Existed = existed };
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, name, scope, Detail: ex.Message, Path: path);
        }
    }

    /// <summary>
    /// <c>skill_editor</c>'s <c>write_file</c> (2026-09-27, the user's ask: a skill's data files — a
    /// mapping, examples — were readable through <c>load_skill</c> and changeable by nothing): a file
    /// beside the SKILL.md of an existing skill, created or replaced whole. The skill is found as
    /// <see cref="Update"/> finds it (the other writable root when the named one has none; external
    /// read-only); the write goes through a <see cref="WorkingDirectory"/> rooted at the skill folder,
    /// so the sandbox's confinement, its <see cref="WorkingDirectory.MaxWriteChars"/> cap and its atomic
    /// write are the file tools' own. Never the SKILL.md (<see cref="Create"/> and <see cref="Update"/>
    /// write that, frontmatter checked), the app's sidecar or a folder the skill never keeps
    /// (<see cref="SkillEditOutcome.ProtectedFile"/>). The previous version is replaced for good (its copy into the
    /// skill's own <c>.trash</c> under <c>File safe edits</c> went with that setting on 2026-10-01, the user's call).
    /// </summary>
    public static SkillEditResult WriteFile(SkillRoots roots, SkillScope scope, string name, string path, string content, bool external, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(content);
        return InFile(roots, scope, name, path, external, time, (files, relative, where) =>
        {
            var written = files.WriteText(relative, content, overwrite: true);
            return new SkillEditResult(written.Outcome == FileOutcome.Ok ? SkillEditOutcome.FileWritten : SkillEditOutcome.FileRefused, where.Name, where.Scope, written.Bytes, FileText.Wrote(written), Path: relative);
        });
    }

    /// <summary>
    /// <c>skill_editor</c>'s <c>edit_file</c> (2026-09-27): <paramref name="oldText"/> replaced with
    /// <paramref name="newText"/> in a supporting file — <c>patch_file</c>'s <see cref="WorkingDirectory.EditText"/>
    /// with its fuzzy match, line endings and BOM kept — under <see cref="WriteFile"/>'s rules.
    /// </summary>
    public static SkillEditResult EditFile(SkillRoots roots, SkillScope scope, string name, string path, string oldText, string newText, bool replaceAll, bool external, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(oldText);
        ArgumentNullException.ThrowIfNull(newText);
        return InFile(roots, scope, name, path, external, time, (files, relative, where) =>
        {
            var edited = files.EditText(relative, oldText, newText, replaceAll);
            return new SkillEditResult(edited.Outcome == FileOutcome.Ok ? SkillEditOutcome.FileEdited : SkillEditOutcome.FileRefused, where.Name, where.Scope, 0, FileText.Edited(edited), Path: relative);
        });
    }

    /// <summary>
    /// <c>skill_editor</c>'s <c>edit_file</c> on the SKILL.md itself (2026-10-17, the toki-pona session: a one-line change was refused and
    /// the model resent the whole 10 KB body through <c>update</c>): <paramref name="oldText"/> → <paramref name="newText"/> in the body alone
    /// — the text <c>load_skill</c> serves, <see cref="SkillFrontmatter.TryParse"/>'s, so the frontmatter and its <c>name:</c> are out of
    /// reach — by <c>patch_file</c>'s fuzzy match, then written through <see cref="Update"/>, whose checks, caps, frontmatter rewrite and
    /// revision are the edit's: the result is <see cref="SkillEditOutcome.Updated"/>. A match that replaced nothing is
    /// <see cref="SkillEditOutcome.FileRefused"/> with the file tools' sentence (path <c>SKILL.md</c>); a body the edit leaves blank is
    /// <see cref="SkillEditOutcome.EmptyInstructions"/>.
    /// </summary>
    public static SkillEditResult EditBody(SkillRoots roots, SkillScope scope, string name, string oldText, string newText, bool replaceAll, bool external)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(oldText);
        ArgumentNullException.ThrowIfNull(newText);
        name = name.Trim();
        scope = Visible(roots, scope);
        if (!SkillFrontmatter.IsValidName(name))
        {
            return new SkillEditResult(SkillEditOutcome.BadName, name, scope);
        }

        if (!File.Exists(Path.Combine(roots.Of(scope), name, SkillCatalog.FileName)))
        {
            switch (Find(roots, name, external))
            {
                case SkillScope.External or SkillScope.Project:
                    return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, name, Find(roots, name, external)!.Value);
                case { } found:
                    scope = found;
                    break;
                default:
                    return new SkillEditResult(SkillEditOutcome.Missing, name, scope);
            }
        }

        string directory = Path.Combine(roots.Of(scope), name);
        if (SkillLock.IsLocked(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, name, scope);
        }

        if (SkillDisable.IsDisabled(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Disabled, name, scope);
        }

        // edit_file's own refusals first, in EditText's order.
        string needle = WorkingDirectory.NormalizeNewlines(oldText);
        string replacement = WorkingDirectory.NormalizeNewlines(newText);
        EditResult? refused = oldText.Trim().Length == 0 ? new EditResult(FileOutcome.Empty, SkillCatalog.FileName, 0, 0)
            : newText.Length > WorkingDirectory.MaxWriteChars ? new EditResult(FileOutcome.TooLong, SkillCatalog.FileName, 0, 0)
            : string.Equals(needle, replacement, StringComparison.Ordinal) ? new EditResult(FileOutcome.Same, SkillCatalog.FileName, 0, 0)
            : null;
        if (refused is not null)
        {
            return BodyRefused(refused, name, scope);
        }

        string text;
        try
        {
            text = WorkingDirectory.Decode(File.ReadAllBytes(Path.Combine(directory, SkillCatalog.FileName)), out _);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, name, scope, Detail: ex.Message);
        }

        if (!SkillFrontmatter.TryParse(text, out _, out string body, out string? problem))
        {
            return new SkillEditResult(SkillEditOutcome.Unparseable, name, scope, Detail: problem ?? "");
        }

        var match = FuzzyMatch.Replace(WorkingDirectory.NormalizeNewlines(body), needle, replacement, replaceAll);
        if (WorkingDirectory.EditRefusal(match, SkillCatalog.FileName) is { } missed)
        {
            return BodyRefused(missed, name, scope);
        }

        return match.Content.Trim().Length == 0
            ? new SkillEditResult(SkillEditOutcome.EmptyInstructions, name, scope)
            : Update(roots, scope, name, null, match.Content, external);
    }

    private static SkillEditResult BodyRefused(EditResult refused, string name, SkillScope scope) =>
        new(SkillEditOutcome.FileRefused, name, scope, Detail: FileText.Edited(refused), Path: SkillCatalog.FileName);

    /// <summary>The skill's folder found as <see cref="Update"/> finds it, the path checked, then <paramref name="act"/> over a <see cref="WorkingDirectory"/> rooted there.</summary>
    private static SkillEditResult InFile(SkillRoots roots, SkillScope scope, string name, string path, bool external, TimeProvider time, Func<WorkingDirectory, string, (string Name, SkillScope Scope), SkillEditResult> act)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(time);
        name = name.Trim();
        string relative = path.Trim();
        // As Update reads it (2026-10-13): a global scope is the profile's while this profile has the global root switched off.
        scope = Visible(roots, scope);
        if (!SkillFrontmatter.IsValidName(name))
        {
            return new SkillEditResult(SkillEditOutcome.BadName, name, scope);
        }

        if (!File.Exists(Path.Combine(roots.Of(scope), name, SkillCatalog.FileName)))
        {
            // Not here: where it lives, if anywhere — a file never makes a skill.
            switch (Find(roots, name, external))
            {
                case SkillScope.External or SkillScope.Project:
                    return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, name, Find(roots, name, external)!.Value);
                case { } found:
                    scope = found;
                    break;
                default:
                    return new SkillEditResult(SkillEditOutcome.Missing, name, scope);
            }
        }

        string directory = Path.Combine(roots.Of(scope), name);
        if (SkillLock.IsLocked(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, name, scope);
        }

        if (SkillDisable.IsDisabled(directory))
        {
            return new SkillEditResult(SkillEditOutcome.Disabled, name, scope);
        }

        var files = new WorkingDirectory(() => directory, time);
        // The skill's own protected files first (2026-10-22): the write guard refuses a .git too, and the skill's sentence is the clearer one.
        if (files.Resolve(relative, forWrite: false, out string full) == FileOutcome.Ok && IsProtected(files.Root, full))
        {
            return new SkillEditResult(SkillEditOutcome.ProtectedFile, name, scope, Path: relative);
        }

        var resolved = files.Resolve(relative, forWrite: true, out full);
        if (resolved != FileOutcome.Ok)
        {
            return new SkillEditResult(SkillEditOutcome.FileRefused, name, scope, Detail: FileText.Error(resolved, relative, "write"), Path: relative);
        }

        // What the write replaces, read first (2026-10-02, the revisions): a file past the revision cap is not read at all.
        bool existed = false;
        string? previous = null;
        try
        {
            var info = new FileInfo(full);
            existed = info.Exists;
            if (existed && info.Length <= SkillRecordStore.MaxRevisionChars * 4L)
            {
                previous = Kept(WorkingDirectory.Decode(File.ReadAllBytes(full), out _));
            }
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            previous = null;
        }

        var result = act(files, relative, (name, scope));
        return result.Outcome is SkillEditOutcome.FileWritten or SkillEditOutcome.FileEdited ? result with { Previous = previous, Existed = existed } : result;
    }

    /// <summary>
    /// Whether <paramref name="full"/> is a file a file action never writes: the folder itself, the
    /// SKILL.md or the sidecar right under it (any case — the disk's), or anything in a
    /// <see cref="SkillCatalog.SkippedFolders"/> folder at any depth.
    /// </summary>
    private static bool IsProtected(string root, string full)
    {
        string relative = Path.GetRelativePath(root, full);
        if (relative == ".")
        {
            return true;
        }

        var segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 1
            && (string.Equals(segments[0], SkillCatalog.FileName, StringComparison.OrdinalIgnoreCase) || string.Equals(segments[0], SkillProvenance.FileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(segments[0], SkillLock.FileName, StringComparison.OrdinalIgnoreCase) || string.Equals(segments[0], SkillDisable.FileName, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return segments.Take(segments.Length - 1).Any(s => SkillCatalog.SkippedFolders.Contains(s, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The <c>/skill</c> pane's move (2026-09-18): <paramref name="skill"/>'s folder renamed under
    /// the root of <paramref name="to"/>, the skill's files with it. Refused for the external root as
    /// the source or the destination (<see cref="SkillEditOutcome.ExternalReadOnly"/>), for the scope it
    /// is in already (<see cref="SkillEditOutcome.NothingToChange"/>), for a folder that is not right
    /// under its root or has no <c>SKILL.md</c> any more (<see cref="SkillEditOutcome.Missing"/>) and
    /// when the destination root already holds the folder's name (<see cref="SkillEditOutcome.Exists"/>,
    /// the result's scope the destination) — by the folder's name, since a skill's name may differ
    /// from its folder. A file failure is <see cref="SkillEditOutcome.Failed"/> with the detail.
    /// </summary>
    public static SkillEditResult Move(SkillRoots roots, Skill skill, SkillScope to)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        if (SkillScopes.IsReadOnly(skill.Scope) || SkillScopes.IsReadOnly(to))
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, SkillScopes.IsReadOnly(skill.Scope) ? skill.Scope : to);
        }

        if (roots.Hides(skill.Scope) || roots.Hides(to))
        {
            // The global root switched off for this profile (2026-10-13): nothing moves into it or out of it.
            return new SkillEditResult(SkillEditOutcome.GlobalOff, skill.Name, roots.Hides(to) ? to : skill.Scope);
        }

        if (SkillLock.IsLocked(skill.Directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, skill.Name, skill.Scope);
        }

        if (to == skill.Scope)
        {
            return new SkillEditResult(SkillEditOutcome.NothingToChange, skill.Name, skill.Scope);
        }

        if (!IsUnderItsRoot(roots, skill))
        {
            return new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope);
        }

        return MoveInto(skill, roots.Of(to), to);
    }

    /// <summary>
    /// The Skills pane's move to another profile (2026-10-13, the user's ask): a profile skill's folder renamed under
    /// <paramref name="profileSkillsRoot"/>, another profile's <c>skills</c> folder, made when it is not there yet. <see cref="Move"/>'s
    /// refusals: <see cref="SkillEditOutcome.ExternalReadOnly"/> for anything but a profile skill, <see cref="SkillEditOutcome.Locked"/>,
    /// <see cref="SkillEditOutcome.NothingToChange"/> for the skill's own root, <see cref="SkillEditOutcome.Missing"/> and
    /// <see cref="SkillEditOutcome.Exists"/> (by the folder's name); a file failure is <see cref="SkillEditOutcome.Failed"/>.
    /// </summary>
    public static SkillEditResult MoveToProfile(SkillRoots roots, Skill skill, string profileSkillsRoot)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileSkillsRoot);
        if (skill.Scope != SkillScope.Profile)
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, skill.Scope);
        }

        if (SkillLock.IsLocked(skill.Directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, skill.Name, skill.Scope);
        }

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileSkillsRoot));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetFullPath(roots.Profile)), StringComparison.OrdinalIgnoreCase))
        {
            return new SkillEditResult(SkillEditOutcome.NothingToChange, skill.Name, skill.Scope);
        }

        if (!IsUnderItsRoot(roots, skill))
        {
            return new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope);
        }

        return MoveInto(skill, root, SkillScope.Profile);
    }

    /// <summary>
    /// The Skills pane's copy to another profile (2026-10-25, the user's ask): <see cref="MoveToProfile"/>'s refusals but the lock (a copy
    /// changes nothing here, so a locked skill copies, its lock with it), then <see cref="CopyFolder"/>.
    /// </summary>
    public static SkillEditResult CopyToProfile(SkillRoots roots, Skill skill, string profileSkillsRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileSkillsRoot);
        if (skill.Scope != SkillScope.Profile)
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, skill.Scope);
        }

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileSkillsRoot));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetFullPath(roots.Profile)), StringComparison.OrdinalIgnoreCase))
        {
            return new SkillEditResult(SkillEditOutcome.NothingToChange, skill.Name, skill.Scope);
        }

        if (!IsUnderItsRoot(roots, skill))
        {
            return new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope);
        }

        return CopyFolder(skill.Directory, root, cancellationToken) with { Name = skill.Name };
    }

    /// <summary>
    /// The Skills pane's move into the working folder (2026-11-23, the user's ask): a profile or global skill's folder copied into
    /// <paramref name="destinationRoot"/> (a level's <c>.agents\skills</c>) by <see cref="CopyFolder"/> without the app's markers, which mean nothing in a
    /// repo, then the source deleted for good (the copy is the keeper). Copied, not renamed: the home and a repo can be on different volumes. <see cref="Move"/>'s
    /// refusals for the source: <see cref="SkillEditOutcome.ExternalReadOnly"/>, <see cref="SkillEditOutcome.GlobalOff"/>, <see cref="SkillEditOutcome.Locked"/>,
    /// <see cref="SkillEditOutcome.Missing"/>; the copy's own (<see cref="SkillEditOutcome.Exists"/>, <see cref="SkillEditOutcome.Failed"/>) as they come.
    /// <see cref="SkillEditOutcome.Moved"/> (scope <see cref="SkillScope.Project"/>) when both went; <see cref="SkillEditOutcome.Copied"/> with the detail
    /// when the copy landed but the source would not go (both stay). <paramref name="bound"/> is the repo (null: the level, two folders above
    /// <paramref name="destinationRoot"/>): a <c>.agents</c> or <c>.agents\skills</c> linked outside it is refused as <see cref="SkillEditOutcome.Failed"/>
    /// with <see cref="SkillText.DestinationLinked"/> (2026-11-24, review #28), checked just before the copy, so a link made after the page opened counts.
    /// </summary>
    public static SkillEditResult MoveToProject(SkillRoots roots, Skill skill, string destinationRoot, CancellationToken cancellationToken = default, string? bound = null)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationRoot);
        if (SkillScopes.IsReadOnly(skill.Scope))
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, skill.Scope);
        }

        if (roots.Hides(skill.Scope))
        {
            return new SkillEditResult(SkillEditOutcome.GlobalOff, skill.Name, skill.Scope);
        }

        if (SkillLock.IsLocked(skill.Directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, skill.Name, skill.Scope);
        }

        if (!IsUnderItsRoot(roots, skill))
        {
            return new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope);
        }

        string level = Path.GetDirectoryName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationRoot)))!)!;
        if (ProjectSkillWalk.SkillsLinkedAway(level, bound ?? level))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, SkillScope.Project, Detail: SkillText.DestinationLinked);
        }

        // A link inside refuses the move (2026-11-23, review #33): the copy would skip it, then the source and what it held would be deleted.
        var copied = CopyFolder(skill.Directory, destinationRoot, cancellationToken, dropMarkers: true, refuseLinks: true);
        if (copied.Outcome != SkillEditOutcome.Copied)
        {
            return copied with { Name = skill.Name, Scope = SkillScope.Project };
        }

        try
        {
            FileDeletes.Remove(skill.Directory, isDirectory: true, isLink: false, bin: null);
            return new SkillEditResult(SkillEditOutcome.Moved, skill.Name, SkillScope.Project, copied.Bytes);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Copied, skill.Name, SkillScope.Project, copied.Bytes, Detail: ex.Message);
        }
    }

    /// <summary>
    /// The folder names and the frontmatter names of the profile skills under <paramref name="root"/>, any case (2026-10-25: a copy into it
    /// refuses either twin, since a same-scope twin would be shadowed). Empty for a missing root; a <c>SKILL.md</c> that won't parse gives its folder alone.
    /// <paramref name="claude"/> reads them by Claude Code's rules (2026-11-23, review #49: a <c>.claude\skills</c> folder, where a nameless skill is
    /// named by its folder).
    /// </summary>
    public static (IReadOnlySet<string> Folders, IReadOnlySet<string> Names) ProfileSkillNames(string root, bool claude = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in SkillCatalog.Folders(root))
        {
            folders.Add(Path.GetFileName(folder));
            if (FrontmatterName(folder, claude) is { } name)
            {
                names.Add(name);
            }
        }

        return (folders, names);
    }

    /// <summary>
    /// The <c>name</c> in <paramref name="folder"/>'s <c>SKILL.md</c> frontmatter, or null when it can't be read or parsed; under
    /// <paramref name="claude"/> by Claude Code's rules (<see cref="SkillFrontmatter.TryParseClaude"/>), so a nameless skill gives its folder's name.
    /// </summary>
    public static string? FrontmatterName(string folder, bool claude = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        try
        {
            string text = File.ReadAllText(Path.Combine(folder, SkillCatalog.FileName));
            bool parsed = claude
                ? SkillFrontmatter.TryParseClaude(text, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), out var frontmatter, out _, out _)
                : SkillFrontmatter.TryParse(text, out frontmatter, out _, out _);
            return parsed && frontmatter!.Name.Length > 0 ? frontmatter.Name : null;
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return null;
        }
    }

    // The temp folder beside a profile's skills folder: skills.~<32hex>.neon-tmp (its infix and suffix, for the sweep too).
    private const string CopyTempInfix = ".~";
    private const string CopyTempSuffix = ".neon-tmp";

    /// <summary>
    /// A skill folder copied under <paramref name="profileSkillsRoot"/> (2026-10-25, the user's ask: <c>/profile push|pull skills</c> and the
    /// Skills pane's copy), its marker files (<c>.neon-source.json</c>, the lock, the disable) with it. The folder, not a <see cref="Skill"/>: a
    /// pull's source profile isn't loaded. Refused as <see cref="SkillEditOutcome.Missing"/> with no <c>SKILL.md</c>, as
    /// <see cref="SkillEditOutcome.Exists"/> when the root holds the folder's name (nothing is ever replaced), and as
    /// <see cref="SkillEditOutcome.Failed"/> for a folder that is itself a link, over the file tools' transfer caps
    /// (<see cref="WorkingDirectory.TransferCapDetail"/>) or the volume's room (<see cref="WorkingDirectory.FreeSpaceRefusal"/>), or on a
    /// file failure. Links inside are skipped, never followed. The copy is made in a temp folder beside the skills folder (inside it, a scan
    /// would list a half-made skill) and moved into place, so a failure or a cancel (checked between files, then thrown) leaves nothing; a
    /// crash's leftover temp folder is swept at the next copy. The copy starts with no history: the revisions and events are keyed by profile.
    /// </summary>
    /// <remarks>
    /// A repo's skill copied into this profile or the global skills (2026-11-23, feature idea #16) passes <paramref name="dropMarkers"/>: its
    /// <c>.neon-source.json</c>, lock and disable markers are a stranger's claims (a forged origin would let a later <c>/skills add</c> replace your copy),
    /// so they're left out. <paramref name="rewriteSkill"/> rewrites the copy's <c>SKILL.md</c> in the temp folder before the move: a <c>.claude</c> skill
    /// read with Claude Code's defaults gets them written in, so the profile's rules read it too. The repo's file is never touched.
    /// <para>2026-11-23 (review #33/#64/#67/#102/#104): a <c>SKILL.md</c> that is a link is refused (skipped, the copy would land without one); the
    /// dropped markers are matched in any case and their bytes aren't counted; <paramref name="refuseLinks"/> (a move into a repo, whose source is
    /// deleted after) refuses any link inside rather than skip it; <paramref name="destinationName"/> names the copy (a project skill's copy is
    /// named by its skill, not its repo folder).</para>
    /// </remarks>
    public static SkillEditResult CopyFolder(string folder, string profileSkillsRoot, CancellationToken cancellationToken = default, bool dropMarkers = false, Func<string, string>? rewriteSkill = null,
        bool refuseLinks = false, string? destinationName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileSkillsRoot);
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string name = destinationName ?? Path.GetFileName(source);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileSkillsRoot));
        string destination = Path.Combine(root, name);
        string? temp = null;

        // The folders this call makes (2026-11-24, review #70): a cancelled move into a repo with no .agents left an empty one behind.
        string? madeParent = null;
        string? madeRoot = null;
        bool copied = false;
        try
        {
            var info = new DirectoryInfo(source);
            if (!info.Exists || !File.Exists(Path.Combine(source, SkillCatalog.FileName)))
            {
                return new SkillEditResult(SkillEditOutcome.Missing, name, SkillScope.Profile);
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: SkillText.CopyLinkedFolder);
            }

            if (new FileInfo(Path.Combine(source, SkillCatalog.FileName)).LinkTarget is not null)
            {
                return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: SkillText.CopyLinkedSkillFile);
            }

            if (Directory.Exists(destination) || File.Exists(destination))
            {
                return new SkillEditResult(SkillEditOutcome.Exists, name, SkillScope.Profile);
            }

            var folders = new List<string>();
            var files = new List<string>();
            long bytes = 0;
            int links = 0;
            Collect(info, "", folders, files, ref bytes, ref links, dropMarkers);
            if (refuseLinks && links > 0)
            {
                return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: SkillText.CopyHoldsLinks(links));
            }

            if (files.Count > WorkingDirectory.MaxTransferFiles || bytes > WorkingDirectory.MaxTransferBytes)
            {
                return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: WorkingDirectory.TransferCapDetail(files.Count, bytes));
            }

            string parent = Path.GetDirectoryName(root) ?? root;
            if (WorkingDirectory.FreeSpaceRefusal(parent, bytes) is { } full)
            {
                return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: full);
            }

            madeParent = Directory.Exists(parent) ? null : parent;
            madeRoot = Directory.Exists(root) ? null : root;
            SweepCopyTemps(root);
            temp = Path.Combine(parent, Path.GetFileName(root) + CopyTempInfix + Guid.NewGuid().ToString("N") + CopyTempSuffix);
            string staged = Path.Combine(temp, name);
            Directory.CreateDirectory(staged);
            foreach (string relative in folders)
            {
                Directory.CreateDirectory(Path.Combine(staged, relative));
            }

            foreach (string relative in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Copy(Path.Combine(source, relative), Path.Combine(staged, relative));
            }

            if (rewriteSkill is not null)
            {
                string skillFile = Path.Combine(staged, SkillCatalog.FileName);
                string text = WorkingDirectory.Decode(File.ReadAllBytes(skillFile), out _);
                File.WriteAllText(skillFile, rewriteSkill(text), new System.Text.UTF8Encoding(false));
            }

            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(root);
            if (Directory.Exists(destination) || File.Exists(destination))
            {
                return new SkillEditResult(SkillEditOutcome.Exists, name, SkillScope.Profile);
            }

            try
            {
                // On Windows the move refuses any folder there; on a Mac rename(2) lands only on an empty one (ENOTEMPTY otherwise).
                Directory.Move(staged, destination);
            }
            catch (IOException) when (Directory.Exists(destination))
            {
                return new SkillEditResult(SkillEditOutcome.Exists, name, SkillScope.Profile);
            }

            copied = true;
            return new SkillEditResult(SkillEditOutcome.Copied, name, SkillScope.Profile, bytes);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, name, SkillScope.Profile, Detail: ex.Message);
        }
        finally
        {
            if (temp is not null)
            {
                DeleteCopyTemp(temp);
            }

            if (!copied)
            {
                RemoveIfEmpty(madeRoot);
                RemoveIfEmpty(madeParent);
            }
        }
    }

    // A folder this call made, gone again when nothing is in it (2026-11-24, review #70); never one that holds anything.
    private static void RemoveIfEmpty(string? folder)
    {
        if (folder is null)
        {
            return;
        }

        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            // best effort: an empty folder left is harmless
        }
    }

    // The folders and files under directory, relative to the copy's top, links skipped (and counted) and never followed; bytes summed. Under
    // dropMarkers the top's app markers are left out in any case, their bytes uncounted (2026-11-23, review #64/#104).
    private static void Collect(DirectoryInfo directory, string relative, List<string> folders, List<string> files, ref long bytes, ref int links, bool dropMarkers)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                links++;
                continue;
            }

            if (dropMarkers && relative.Length == 0 && entry is FileInfo && IsMarker(entry.Name))
            {
                continue;
            }

            string path = relative.Length == 0 ? entry.Name : Path.Combine(relative, entry.Name);
            if (entry is DirectoryInfo sub)
            {
                folders.Add(path);
                Collect(sub, path, folders, files, ref bytes, ref links, dropMarkers);
            }
            else if (entry is FileInfo file)
            {
                files.Add(path);
                bytes += file.Length;
            }
        }
    }

    private static bool IsMarker(string name) =>
        string.Equals(name, SkillProvenance.FileName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, SkillLock.FileName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, SkillDisable.FileName, StringComparison.OrdinalIgnoreCase);

    // Any temp folder an earlier copy left beside root (a crash), deleted; one that won't go is logged and tried again next time.
    private static void SweepCopyTemps(string root)
    {
        if (Path.GetDirectoryName(root) is not { } parent || !Directory.Exists(parent))
        {
            return;
        }

        foreach (string leftover in Directory.EnumerateDirectories(parent, Path.GetFileName(root) + CopyTempInfix + "*" + CopyTempSuffix))
        {
            DeleteCopyTemp(leftover);
        }
    }

    // A copy's temp folder deleted, read-only flags cleared first (File.Copy keeps them, and a recursive delete fails on one on Windows).
    private static void DeleteCopyTemp(string temp)
    {
        try
        {
            if (Directory.Exists(temp))
            {
                FileDeletes.ClearReadOnly(temp);
                Directory.Delete(temp, recursive: true);
            }
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            Diagnostics.DiagnosticLog.Warn(SkillCatalog.Category, SkillText.CopyTempLeftLogLine(temp, ex.Message));
        }
    }

    // The folder renamed under root (made when missing): Exists when root holds the folder's name already, Failed on a file failure.
    private static SkillEditResult MoveInto(Skill skill, string root, SkillScope to)
    {
        string destination = Path.Combine(root, skill.FolderName);
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            return new SkillEditResult(SkillEditOutcome.Exists, skill.Name, to);
        }

        try
        {
            Directory.CreateDirectory(root);
            Directory.Move(skill.Directory, destination);
            return new SkillEditResult(SkillEditOutcome.Moved, skill.Name, to);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, to, Detail: ex.Message);
        }
    }

    /// <summary>
    /// The <c>/skill</c> pane's delete (2026-09-18, behind a confirmation; behind <c>Allow skill
    /// delete</c> too until that setting went on 2026-09-23, the user's call):<paramref name="skill"/>'s folder and everything in it. Refused for the external
    /// root (<see cref="SkillEditOutcome.ExternalReadOnly"/>) and for a folder that is not right under
    /// its root or has no <c>SKILL.md</c> any more (<see cref="SkillEditOutcome.Missing"/>) — the
    /// guard a recursive delete owes. A file failure is <see cref="SkillEditOutcome.Failed"/>.
    /// </summary>
    public static SkillEditResult Delete(SkillRoots roots, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        if (DeleteRefusal(roots, skill) is { } refused)
        {
            return refused;
        }

        try
        {
            Directory.Delete(skill.Directory, recursive: true);
            return new SkillEditResult(SkillEditOutcome.Deleted, skill.Name, skill.Scope);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, skill.Scope, Detail: ex.Message);
        }
    }

    /// <summary>
    /// A skill converted to a command (2026-11-28, Item #14 of the /usage cleanup, the user's pick: the original to the bin): <see cref="Delete"/>'s
    /// refusals, then the folder through <see cref="Files.FileDeletes.Remove"/> — the bin when one is given, for good on a drive with none, and a bin
    /// that refuses deletes nothing (<see cref="SkillEditOutcome.Failed"/> with its sentence). The way rides <see cref="SkillEditResult.Way"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="forGoodOnNoBin"/> false (2026-11-29, the review of 48472034's #36: the convert's yes was to the bin): a drive with no bin
    /// deletes nothing and answers <see cref="SkillEditOutcome.NoBin"/>, so the caller asks before deleting for good. A link is never handed to
    /// the bin: only the link is removed.
    /// </remarks>
    public static SkillEditResult Recycle(SkillRoots roots, Skill skill, Files.IRecycleBin? bin, bool forGoodOnNoBin = true)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        if (DeleteRefusal(roots, skill) is { } refused)
        {
            return refused;
        }

        try
        {
            string full = Path.GetFullPath(skill.Directory);
            bool link = (new DirectoryInfo(skill.Directory).Attributes & FileAttributes.ReparsePoint) != 0;
            if (!forGoodOnNoBin && bin is not null && !link)
            {
                var moved = bin.Move(full);
                return moved.Outcome switch
                {
                    Files.RecycleOutcome.Recycled => new SkillEditResult(SkillEditOutcome.Deleted, skill.Name, skill.Scope) { Way = Files.DeleteWay.Recycled },
                    Files.RecycleOutcome.NoBin => new SkillEditResult(SkillEditOutcome.NoBin, skill.Name, skill.Scope),
                    _ => new SkillEditResult(SkillEditOutcome.Failed, skill.Name, skill.Scope, Detail: moved.Message.Length > 0 ? moved.Message : Files.FileText.RecycleNoAnswer),
                };
            }

            var way = Files.FileDeletes.Remove(full, isDirectory: true, isLink: link, bin);
            return new SkillEditResult(SkillEditOutcome.Deleted, skill.Name, skill.Scope) { Way = way };
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, skill.Scope, Detail: ex.Message);
        }
    }

    // What refuses a delete before anything is touched (shared by Delete and Recycle since 2026-11-28): a read-only scope, a hidden global, the lock,
    // a folder not right under its root or without its SKILL.md. Internal since 2026-11-29 (#20): a convert asks it before its question too.
    internal static SkillEditResult? DeleteRefusal(SkillRoots roots, Skill skill)
    {
        if (SkillScopes.IsReadOnly(skill.Scope))
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, skill.Scope);
        }

        if (roots.Hides(skill.Scope))
        {
            // A skill shown before the global root was switched off (2026-10-13): this profile no longer deletes it.
            return new SkillEditResult(SkillEditOutcome.GlobalOff, skill.Name, skill.Scope);
        }

        if (SkillLock.IsLocked(skill.Directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, skill.Name, skill.Scope);
        }

        return !IsUnderItsRoot(roots, skill) ? new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope) : null;
    }

    /// <summary>
    /// The <c>/skills</c> pane's rename (2026-09-21, the user's ask): <paramref name="skill"/>'s folder
    /// renamed to <paramref name="newName"/> under its own root and the frontmatter's <c>name</c> line
    /// rewritten to match, the description, the other lines and the body carried through. Refused for
    /// the external root (<see cref="SkillEditOutcome.ExternalReadOnly"/>), a name that is not a skill
    /// name (<see cref="SkillEditOutcome.BadName"/> — the pane kebab-cases what was typed first), the
    /// name it has (<see cref="SkillEditOutcome.NothingToChange"/>), a folder not right under its root
    /// or without a <c>SKILL.md</c> (<see cref="SkillEditOutcome.Missing"/>), a folder of that name in
    /// its root already (<see cref="SkillEditOutcome.Exists"/>; on a case-insensitive disk a change of
    /// case alone is that too, and a kebab name is lower case anyway), a skill of that name in any root
    /// (<see cref="SkillEditOutcome.ExistsElsewhere"/>, the external one read whatever the setting says —
    /// the rename would shadow it the moment the switch flips) and a <c>SKILL.md</c> whose frontmatter
    /// cannot be read (<see cref="SkillEditOutcome.Unparseable"/>: the name line could not be rewritten).
    /// The folder moves first — the likely failure (a locked file) fails whole; a write failure after
    /// it leaves the folder renamed with the old <c>name</c> line, which the catalog still loads under
    /// its name-mismatch warning, so the list shows what happened. A file failure is
    /// <see cref="SkillEditOutcome.Failed"/> with the detail.
    /// </summary>
    public static SkillEditResult Rename(SkillRoots roots, Skill skill, string newName)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(newName);
        newName = newName.Trim();
        if (SkillScopes.IsReadOnly(skill.Scope))
        {
            return new SkillEditResult(SkillEditOutcome.ExternalReadOnly, skill.Name, skill.Scope);
        }

        if (roots.Hides(skill.Scope))
        {
            // A skill shown before the global root was switched off (2026-10-13): this profile no longer renames it.
            return new SkillEditResult(SkillEditOutcome.GlobalOff, skill.Name, skill.Scope);
        }

        if (SkillLock.IsLocked(skill.Directory))
        {
            return new SkillEditResult(SkillEditOutcome.Locked, skill.Name, skill.Scope);
        }

        if (!SkillFrontmatter.IsValidName(newName))
        {
            return new SkillEditResult(SkillEditOutcome.BadName, newName, skill.Scope);
        }

        if (string.Equals(newName, skill.Name, StringComparison.Ordinal) && string.Equals(newName, skill.FolderName, StringComparison.Ordinal))
        {
            return new SkillEditResult(SkillEditOutcome.NothingToChange, skill.Name, skill.Scope);
        }

        if (!IsUnderItsRoot(roots, skill))
        {
            return new SkillEditResult(SkillEditOutcome.Missing, skill.Name, skill.Scope);
        }

        string destination = Path.Combine(roots.Of(skill.Scope), newName);
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            return new SkillEditResult(SkillEditOutcome.Exists, newName, skill.Scope);
        }

        if (Find(roots, newName, external: true) is { } elsewhere)
        {
            return new SkillEditResult(SkillScopes.IsReadOnly(elsewhere) ? SkillEditOutcome.ExternalReadOnly : SkillEditOutcome.ExistsElsewhere, newName, elsewhere, Detail: SkillScopes.IsReadOnly(elsewhere) ? Llm.Tools.SkillEditorTool.CreateAction : "");
        }

        string text;
        try
        {
            text = WorkingDirectory.Decode(File.ReadAllBytes(skill.FilePath), out _);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, skill.Scope, Detail: ex.Message);
        }

        if (!SkillFrontmatter.TryParse(text, out var frontmatter, out string body, out string? problem))
        {
            return new SkillEditResult(SkillEditOutcome.Unparseable, skill.Name, skill.Scope, Detail: problem ?? "");
        }

        try
        {
            Directory.Move(skill.Directory, destination);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new SkillEditResult(SkillEditOutcome.Failed, skill.Name, skill.Scope, Detail: ex.Message);
        }

        return Write(destination, newName, skill.Scope, SkillFrontmatter.Write(newName, frontmatter!.Description, frontmatter.OtherLines, body), SkillEditOutcome.Renamed);
    }

    /// <summary>Whether <paramref name="skill"/>'s folder holds a <c>SKILL.md</c> and sits right under the root of its scope — what a move or a delete acts on, never a folder a hand-built record points elsewhere.</summary>
    private static bool IsUnderItsRoot(SkillRoots roots, Skill skill)
    {
        try
        {
            if (!File.Exists(skill.FilePath) || Path.GetDirectoryName(Path.GetFullPath(skill.Directory)) is not string parent)
            {
                return false;
            }

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(roots.Of(skill.Scope)));
            return string.Equals(Path.TrimEndingDirectorySeparator(parent), root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return false;
        }
    }

    private static SkillEditResult? Check(string description, string instructions, string name, SkillScope scope)
    {
        if (description.Length == 0)
        {
            return new SkillEditResult(SkillEditOutcome.EmptyDescription, name, scope);
        }

        if (description.Length > SkillFrontmatter.MaxDescriptionLength)
        {
            return new SkillEditResult(SkillEditOutcome.DescriptionTooLong, name, scope, Length: description.Length);
        }

        if (string.IsNullOrWhiteSpace(instructions))
        {
            return new SkillEditResult(SkillEditOutcome.EmptyInstructions, name, scope);
        }

        if (instructions.Length > MaxInstructionChars)
        {
            return new SkillEditResult(SkillEditOutcome.InstructionsTooLong, name, scope, Length: instructions.Length);
        }

        return null;
    }

    private static SkillEditResult Write(string directory, string name, SkillScope scope, string content, SkillEditOutcome done)
    {
        string file = Path.Combine(directory, SkillCatalog.FileName);
        string temp = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(directory);
            byte[] bytes = Utf8NoBom.GetBytes(content);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, file, overwrite: true);
            return new SkillEditResult(done, name, scope, bytes.Length);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            try { File.Delete(temp); } catch { /* best effort */ }
            return new SkillEditResult(SkillEditOutcome.Failed, name, scope, Detail: ex.Message);
        }
    }

    private static bool IsFileFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException;
}
