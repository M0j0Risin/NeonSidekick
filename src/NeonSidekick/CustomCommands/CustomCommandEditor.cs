using System.Text;
using NeonSidekick.Files;

namespace NeonSidekick.CustomCommands;

/// <summary>What a <see cref="CustomCommandEditor"/> call did.</summary>
public enum CustomCommandEditOutcome
{
    Created,
    Saved,
    Renamed,
    Moved,
    Copied,
    Deleted,

    /// <summary>The name is no valid command name (<see cref="CustomCommandName.IsValid"/>).</summary>
    BadName,

    /// <summary>The name is a built-in command's word.</summary>
    BuiltIn,

    /// <summary>The folder holds that name already (any case); nothing is ever replaced.</summary>
    Exists,

    /// <summary>The file is gone, or not under its folder.</summary>
    Missing,

    /// <summary>The file, or a subfolder on the way to the new one, is a link: never written through.</summary>
    Linked,

    /// <summary>The text to save is blank.</summary>
    Blank,

    /// <summary>The text to save is over <see cref="CustomCommandFile.MaxBytes"/>.</summary>
    TooLarge,

    /// <summary>The file is where it would go already.</summary>
    NothingToChange,

    /// <summary>
    /// The two folders a move or copy goes between are one folder (2026-10-31, review P7-2: both linked to one place), so there is nothing to
    /// do; an info notice, not an error.
    /// </summary>
    SharedFolder,

    /// <summary>A file failure: <see cref="CustomCommandEditResult.Detail"/> says what.</summary>
    Failed,

    /// <summary>
    /// A delete asked not to go for good found no bin on the drive (2026-11-29, the review of 48472034's #36): nothing was deleted, so the caller
    /// asks before deleting for good.
    /// </summary>
    NoBin,

    /// <summary>
    /// The scope is global while this profile has <c>Global commands</c> off (2026-11-29): nothing is written there (<see cref="CustomCommandRoots.Hides"/>).
    /// </summary>
    GlobalOff,
}

/// <summary>
/// The outcome, the command's name and scope, the file's path when one was written or moved, a failure's detail; a delete's way
/// (<see cref="Way"/>), and whether a saved text held a <c>\$</c> that may read differently (<see cref="MayReadDifferently"/>).
/// </summary>
public sealed record CustomCommandEditResult(CustomCommandEditOutcome Outcome, string Name, CustomCommandScope Scope, string Path = "", string Detail = "")
{
    public DeleteWay Way { get; init; }

    public bool MayReadDifferently { get; init; }

    /// <summary>For <c>Linked</c>: the file itself is the link, not a folder on the way (2026-10-31, review P4-3).</summary>
    public bool LinkIsFile { get; init; }

    /// <summary>Whether it did what was asked.</summary>
    public bool Done => Outcome is CustomCommandEditOutcome.Created or CustomCommandEditOutcome.Saved or CustomCommandEditOutcome.Renamed
        or CustomCommandEditOutcome.Moved or CustomCommandEditOutcome.Copied or CustomCommandEditOutcome.Deleted;
}

/// <summary>
/// The write side of the custom commands (2026-10-30, the <c>Skills/SkillEditor</c> shape): <see cref="Create"/> writes the template,
/// <see cref="Save"/> a text as a command, and the pane's acts — <see cref="Rename"/>, <see cref="Move"/>, <see cref="MoveToProfile"/>,
/// <see cref="CopyToProfile"/>, <see cref="Delete"/>. A built-in word, a name the folder holds already (any case), a missing file and a link
/// are refused, never overwritten. A <c>:</c> name writes into its subfolder, made as needed, the root too when it's gone; a subfolder on the
/// way that is a link is refused (the scan skips it), the root itself may be one and is written through. What <see cref="Create"/> and
/// <see cref="Save"/> write is UTF-8 without a BOM with <c>\n</c> line endings on both systems; a rename, move or copy keeps a file's bytes.
/// A subfolder a rename, move or delete empties is removed (only when empty). A file failure is an outcome, never an exception.
/// </summary>
public static class CustomCommandEditor
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The longest description <see cref="Save"/> takes from the text's first line.</summary>
    public const int SavedDescriptionLength = 60;

    /// <summary>A new command from the template (<see cref="CustomCommandText.Template"/>), in <paramref name="scope"/>'s folder.</summary>
    public static CustomCommandEditResult Create(CustomCommandRoots roots, CustomCommandScope scope, string name)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, name.Trim(), scope);
        }

        return Write(roots.Of(scope), scope, name.Trim(), CustomCommandText.Template(name.Trim()), CustomCommandEditOutcome.Created, mayReadDifferently: false);
    }

    /// <summary>
    /// <paramref name="text"/> (a sent message, a saved prompt) as a new command: the template's how-to lines, a <c>description</c> from its first
    /// line, then the text made safe (<see cref="CustomCommandTemplate.Escape"/>), so running it with nothing typed sends the text back.
    /// <paramref name="description"/> (2026-11-28, Item #14 of the /usage cleanup: a skill made a command keeps its own) is written in place of the
    /// first line, whole; every other caller passes none.
    /// </summary>
    /// <remarks><paramref name="escape"/> false (2026-11-29, #60, the user's call: a skill made a command) writes the body as it is, its placeholders live.
    /// <paramref name="arguments"/> (2026-12-14, review #1: <c>command_editor</c>'s create wrote the file, then its arguments in a second write that
    /// could fail and leave a file the user never saw) are spliced in before the size check (<see cref="SplicedFile"/>), so the file is written once,
    /// whole, or not at all.</remarks>
    public static CustomCommandEditResult Save(CustomCommandRoots roots, CustomCommandScope scope, string name, string text, string? description = null, bool escape = true,
        IReadOnlyList<CommandArgument>? arguments = null)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        name = name.Trim();
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, name, scope);
        }

        string body = CustomCommandFile.CleanBody(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        if (body.Trim().Length == 0)
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Blank, name, scope);
        }

        string content = SavedFile(body, out bool mayReadDifferently, description, escape);
        if (arguments is { Count: > 0 } && SplicedFile(content, arguments) is { } spliced)
        {
            content = spliced;
        }

        if (Utf8NoBom.GetByteCount(content) > CustomCommandFile.MaxBytes)
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.TooLarge, name, scope);
        }

        return Write(roots.Of(scope), scope, name, content, CustomCommandEditOutcome.Saved, mayReadDifferently);
    }

    /// <summary>
    /// The whole file <see cref="Save"/> writes for <paramref name="body"/> (already folded and cleaned): the description from the first line,
    /// cut to <see cref="SavedDescriptionLength"/>, or <paramref name="description"/> whole when given (its control characters blanked). Pure.
    /// </summary>
    public static string SavedFile(string body, out bool mayReadDifferently, string? description = null, bool escape = true)
    {
        ArgumentNullException.ThrowIfNull(body);
        string first = description ?? CustomCommandFile.FallbackDescription(body) ?? "";
        first = new string(first.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (description is null && first.Length > SavedDescriptionLength)
        {
            // Never between a surrogate pair (2026-10-31, review P3-5: an emoji on the cut wrote half of one).
            first = TextCut.Safe(first, SavedDescriptionLength).TrimEnd() + "…";
        }

        var sb = new StringBuilder();
        sb.Append("---\n");
        foreach (string line in CustomCommandText.TemplateHowTo)
        {
            sb.Append(line).Append('\n');
        }

        // The frontmatter's own scalar rule (2026-10-31, review P4-9), plain when that reads back the same, so the reader and writer agree.
        sb.Append(CustomCommandFile.DescriptionKey).Append(": ").Append(Skills.SkillFrontmatter.Scalar(first)).Append('\n');
        sb.Append("---\n");
        mayReadDifferently = false;
        sb.Append(escape ? CustomCommandTemplate.Escape(body, out mayReadDifferently) : body).Append('\n');
        return sb.ToString();
    }

    /// <summary>The file at <paramref name="file"/> renamed to <paramref name="newName"/> under its own folder, its bytes kept.</summary>
    public static CustomCommandEditResult Rename(CustomCommandRoots roots, CustomCommandScope scope, string file, string newName)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(newName);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, NameOf(roots.Of(scope), file), scope);
        }

        return Relocate(roots.Of(scope), scope, file, roots.Of(scope), scope, newName.Trim(), copy: false, CustomCommandEditOutcome.Renamed);
    }

    /// <summary>The file moved to the other scope's folder under the same name (<c>to global</c>, <c>to this profile</c>).</summary>
    public static CustomCommandEditResult Move(CustomCommandRoots roots, CustomCommandScope scope, string file, CustomCommandScope to)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        if (to == scope)
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.NothingToChange, NameOf(roots.Of(scope), file), scope);
        }

        if (roots.Hides(scope) || roots.Hides(to))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, NameOf(roots.Of(scope), file), scope);
        }

        if (roots.Same)
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.SharedFolder, NameOf(roots.Of(scope), file), scope);
        }

        return Relocate(roots.Of(scope), scope, file, roots.Of(to), to, null, copy: false, CustomCommandEditOutcome.Moved);
    }

    /// <summary>The file moved into another profile's <c>commands</c> folder (<paramref name="profileRoot"/>), made when it's not there.</summary>
    public static CustomCommandEditResult MoveToProfile(CustomCommandRoots roots, CustomCommandScope scope, string file, string profileRoot)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileRoot);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, NameOf(roots.Of(scope), file), scope);
        }

        if (CustomCommandRoots.SameFolder(roots.Of(scope), profileRoot))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.SharedFolder, NameOf(roots.Of(scope), file), scope);
        }

        return Relocate(roots.Of(scope), scope, file, profileRoot, CustomCommandScope.Profile, null, copy: false, CustomCommandEditOutcome.Moved);
    }

    /// <summary>The file copied into another profile's <c>commands</c> folder; the original stays.</summary>
    public static CustomCommandEditResult CopyToProfile(CustomCommandRoots roots, CustomCommandScope scope, string file, string profileRoot)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileRoot);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, NameOf(roots.Of(scope), file), scope);
        }

        if (CustomCommandRoots.SameFolder(roots.Of(scope), profileRoot))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.SharedFolder, NameOf(roots.Of(scope), file), scope);
        }

        return Relocate(roots.Of(scope), scope, file, profileRoot, CustomCommandScope.Profile, null, copy: true, CustomCommandEditOutcome.Copied);
    }

    /// <summary>
    /// A profile copy's one file (<c>/profile push|pull commands</c>): <paramref name="file"/> (under <paramref name="sourceRoot"/>) copied byte
    /// for byte to <paramref name="relative"/> under <paramref name="targetRoot"/>, its folders made. One there already, any case, is
    /// <c>Exists</c> unless <paramref name="overwrite"/>, which replaces that one; a link on the way, or a target that is one, is <c>Linked</c>,
    /// never written through. The same checks as the pane's copy (<see cref="CopyChecked"/>, 2026-10-31, review P6-8).
    /// </summary>
    public static CustomCommandEditResult CopyInto(string sourceRoot, string file, string targetRoot, string relative, bool overwrite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetRoot);
        ArgumentNullException.ThrowIfNull(relative);
        string name = CustomCommandName.FromRelativePath(relative) ?? relative;
        string target = Path.GetFullPath(Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsUnder(targetRoot, target))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.BadName, name, CustomCommandScope.Profile, target);
        }

        return CopyChecked(sourceRoot, CustomCommandScope.Profile, file, targetRoot, CustomCommandScope.Profile, target, name, overwrite, CustomCommandEditOutcome.Copied);
    }

    /// <summary>
    /// The one copy (2026-10-31, review P6-8: the pane's copy and the profile copy checked apart): the source there, a plain file and under its
    /// root; no link on the way to <paramref name="target"/> nor at it; a file there already in any case (<see cref="Existing"/>) <c>Exists</c>,
    /// or replaced with <paramref name="overwrite"/>; a file failure an outcome, a file made there since the check <c>Exists</c>.
    /// </summary>
    private static CustomCommandEditResult CopyChecked(string root, CustomCommandScope scope, string file, string toRoot, CustomCommandScope toScope, string target, string targetName, bool overwrite, CustomCommandEditOutcome done)
    {
        if (Refusal(root, scope, file, targetName) is { } refused)
        {
            return refused;
        }

        if (!RegularFiles.IsPlain(file))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, targetName, scope, file, CustomCommandText.NotAFileProblem);
        }

        try
        {
            if (LinkedOnTheWay(toRoot, target))
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, targetName, toScope, target);
            }

            if (Existing(toRoot, Path.GetRelativePath(toRoot, target)) is { } there)
            {
                if (!overwrite)
                {
                    return new CustomCommandEditResult(CustomCommandEditOutcome.Exists, targetName, toScope, there);
                }

                if (WorkingDirectory.IsLink(new FileInfo(there)) || Directory.Exists(there))
                {
                    return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, targetName, toScope, there) { LinkIsFile = true };
                }

                target = there;   // the one there, in its own case, is what overwrite replaces
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite);
            return new CustomCommandEditResult(done, targetName, toScope, target);
        }
        catch (IOException ex) when (!overwrite && FileErrors.IsExists(ex))
        {
            // Only a name taken since the check is a clash (2026-11-02, review P13-8: any failure with the file there was, a partial copy on a
            // full disk too).
            return new CustomCommandEditResult(CustomCommandEditOutcome.Exists, targetName, toScope, target);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            if (!overwrite)
            {
                DeleteQuietly(target);   // a partial copy of this call's (none stood there: Existing said so)
            }

            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, targetName, toScope, target, ex.Message);
        }
    }

    /// <summary>A file this call made and couldn't finish, removed; a failure to remove it is left (the next scan reads it as it is).</summary>
    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            // Left behind.
        }
    }

    /// <summary>
    /// The new file's stream, never over one there (<see cref="FileMode.CreateNew"/>): a seam for the tests (2026-11-02, review P13-4), which
    /// hand back a stream whose write fails.
    /// </summary>
    internal static Func<string, Stream> OpenNew { get; set; } = static path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

    /// <summary>
    /// The file deleted, through the bin when one is given (<see cref="FileDeletes.Remove"/>); a subfolder it empties goes too. With
    /// <paramref name="forGoodOnNoBin"/> false (2026-11-29, the review of 48472034's #36: a convert asked for the bin) a drive with no bin deletes
    /// nothing and answers <see cref="CustomCommandEditOutcome.NoBin"/>.
    /// </summary>
    public static CustomCommandEditResult Delete(CustomCommandRoots roots, CustomCommandScope scope, string file, IRecycleBin? bin, bool forGoodOnNoBin = true)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        string root = roots.Of(scope);
        string name = NameOf(root, file);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, name, scope);
        }

        if (Refusal(root, scope, file, name) is { } refused)
        {
            return refused;
        }

        try
        {
            DeleteWay way;
            if (!forGoodOnNoBin && bin is not null)
            {
                var moved = bin.Move(Path.GetFullPath(file));
                switch (moved.Outcome)
                {
                    case RecycleOutcome.Recycled:
                        way = DeleteWay.Recycled;
                        break;
                    case RecycleOutcome.NoBin:
                        return new CustomCommandEditResult(CustomCommandEditOutcome.NoBin, name, scope, file);
                    default:
                        return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, moved.Message.Length > 0 ? moved.Message : FileText.RecycleNoAnswer);
                }
            }
            else
            {
                way = FileDeletes.Remove(Path.GetFullPath(file), isDirectory: false, isLink: false, bin);
            }

            RemoveEmptied(root, Path.GetDirectoryName(Path.GetFullPath(file))!);
            return new CustomCommandEditResult(CustomCommandEditOutcome.Deleted, name, scope, file) { Way = way };
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, ex.Message);
        }
    }

    /// <summary>
    /// The refusal a new name meets before anything is written, or null: not a valid name, a built-in's word, or a name <paramref name="root"/>
    /// holds already. The pane's slots ask this before their next question.
    /// </summary>
    public static CustomCommandEditOutcome? NameRefusal(string root, string name)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(name);
        if (!CustomCommandName.IsValid(name))
        {
            return CustomCommandEditOutcome.BadName;
        }

        if (CustomCommandCatalog.BuiltInWord(name) is not null)
        {
            return CustomCommandEditOutcome.BuiltIn;
        }

        return Taken(root, name) ? CustomCommandEditOutcome.Exists : null;
    }

    /// <summary>Whether <paramref name="root"/> holds <paramref name="name"/>'s file already, any case (<see cref="Existing"/>).</summary>
    public static bool Taken(string root, string name)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(name);
        return Existing(root, CustomCommandName.RelativePath(name)) is not null;
    }

    /// <summary>
    /// The entry at <paramref name="relative"/> under <paramref name="root"/> found case-blind segment by segment, its path as it is on disk,
    /// or null (2026-10-31, review P5-5, P7-1: on a case-sensitive volume <c>Front/card.md</c> and <c>front/card.md</c> are two paths for one
    /// command name, and only the stem was compared). Names are lower case, so any case of a path is the one command. A folder on the way
    /// must be a folder; the last segment may be a file or a folder (either blocks a write).
    /// </summary>
    public static string? Existing(string root, string relative)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(relative);
        string[] segments = relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        string current = root;
        try
        {
            for (int i = 0; i < segments.Length; i++)
            {
                if (!Directory.Exists(current))
                {
                    return null;
                }

                // The entry as the disk spells it: the exact spelling first (a case-sensitive volume may hold both), else any case.
                bool last = i == segments.Length - 1;
                var matches = Directory.EnumerateFileSystemEntries(current)
                    .Where(e => string.Equals(Path.GetFileName(e), segments[i], StringComparison.OrdinalIgnoreCase) && (last || Directory.Exists(e)))
                    .ToList();
                if (matches.Count == 0)
                {
                    return null;
                }

                current = matches.FirstOrDefault(e => string.Equals(Path.GetFileName(e), segments[i], StringComparison.Ordinal)) ?? matches[0];
            }

            return current;
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// A command's <c>arguments</c> and <c>argument-hint</c> set to <paramref name="arguments"/> (2026-12-12, the user's ask: the <c>/commands</c>
    /// argument editor), the rest of the file kept byte for byte (<see cref="SplicedFile"/>): read as the other acts check a file (missing, a
    /// link, over <see cref="CustomCommandFile.MaxBytes"/>), decoded with its codec (<see cref="TextFile.Decode"/>) and written back in it, its
    /// mark and line endings kept, through the one replace (<see cref="WorkingDirectory.WriteAtomically(string, byte[], bool)"/>). A frontmatter
    /// that doesn't read is refused, never guessed at, as is a text the file's code page can't hold.
    /// <paramref name="expected"/> (2026-12-14, review #18), when given, is the text the change was shown against: a file that reads otherwise now
    /// was changed while the user was asked, and is refused, never written (<see cref="CustomCommandText.ChangedWhileAsked"/>).
    /// </summary>
    public static CustomCommandEditResult SetArguments(CustomCommandRoots roots, CustomCommandScope scope, string file, IReadOnlyList<CommandArgument> arguments,
        string? expected = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Splice(roots, scope, file, text => SplicedFile(text, arguments) is { } spliced ? (spliced, null) : (null, CustomCommandText.FixFrontmatterFirst), expected);
    }

    /// <summary>
    /// A command's body replaced by <paramref name="body"/>, and its <c>description</c> by <paramref name="description"/> when given (2026-12-13,
    /// <c>command_editor</c>'s update), the other frontmatter lines, the codec, the mark and the line endings kept (<see cref="BodySpliced"/>), as
    /// <see cref="SetArguments"/> keeps them. Null <paramref name="body"/> keeps the body. <paramref name="expected"/> as <see cref="SetArguments"/>'s.
    /// </summary>
    public static CustomCommandEditResult ReplaceBody(CustomCommandRoots roots, CustomCommandScope scope, string file, string? description, string? body,
        string? expected = null) =>
        Splice(roots, scope, file, text => BodySpliced(text, description, body) is { } spliced ? (spliced, null) : (null, CustomCommandText.FixFrontmatterFirst), expected);

    /// <summary>
    /// <paramref name="oldText"/> → <paramref name="newText"/> in a command's body (2026-12-13, <c>command_editor</c>'s edit_body), exactly once
    /// unless <paramref name="all"/>; the frontmatter is never touched. Not found, or found more than once without <paramref name="all"/>, is
    /// <see cref="CustomCommandEditOutcome.Failed"/> with the reason. <paramref name="expected"/> as <see cref="SetArguments"/>'s.
    /// </summary>
    public static CustomCommandEditResult EditBody(CustomCommandRoots roots, CustomCommandScope scope, string file, string oldText, string newText, bool all,
        string? expected = null)
    {
        ArgumentNullException.ThrowIfNull(oldText);
        ArgumentNullException.ThrowIfNull(newText);
        return Splice(roots, scope, file, text => (EditedFile(text, oldText, newText, all, out string? why), why), expected);
    }

    /// <summary>
    /// <paramref name="text"/> (a whole command file) with <paramref name="oldText"/> → <paramref name="newText"/> in its body (2026-12-13,
    /// <see cref="EditBody"/>'s and <c>command_editor</c>'s View's one rule), or null and <paramref name="why"/>: not found, found more than once
    /// without <paramref name="all"/>, or a frontmatter that doesn't read. Pure.
    /// </summary>
    public static string? EditedFile(string text, string oldText, string newText, bool all, out string? why)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(oldText);
        ArgumentNullException.ThrowIfNull(newText);
        why = null;
        if (BodyOf(text) is not { } body)
        {
            why = CustomCommandText.FixFrontmatterFirst;
            return null;
        }

        string old = oldText.Replace("\r\n", "\n", StringComparison.Ordinal);
        string replacement = newText.Replace("\r\n", "\n", StringComparison.Ordinal);
        int count = old.Length == 0 ? 0 : CountOf(body, old);
        if (count == 0 || (count > 1 && !all))
        {
            why = count == 0 ? CustomCommandText.EditNotFound : CustomCommandText.EditFoundTimes(count);
            return null;
        }

        string changed = all ? body.Replace(old, replacement, StringComparison.Ordinal) : ReplaceFirst(body, old, replacement);
        if (BodySpliced(text, null, changed) is { } spliced)
        {
            return spliced;
        }

        why = CustomCommandText.FixFrontmatterFirst;
        return null;
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string ReplaceFirst(string text, string old, string replacement)
    {
        int at = text.IndexOf(old, StringComparison.Ordinal);
        return text[..at] + replacement + text[(at + old.Length)..];
    }

    /// <summary>
    /// The body of <paramref name="text"/> (a whole command file, decoded): what follows the frontmatter's closing fence, or the whole text with no
    /// frontmatter, its line endings folded to <c>\n</c> and a leading mark dropped. Null for a frontmatter with no closing fence. Pure.
    /// </summary>
    public static string? BodyOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string folded = (text.StartsWith('\uFEFF') ? text[1..] : text).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] lines = folded.Split('\n');
        if (lines[0].TrimEnd() != Skills.SkillFrontmatter.Fence)
        {
            return folded;
        }

        int close = Array.FindIndex(lines, 1, l => l.TrimEnd() is "---" or "...");
        return close < 0 ? null : string.Join('\n', lines[(close + 1)..]);
    }

    /// <summary>
    /// <paramref name="text"/> (a whole command file, decoded) with its body replaced by <paramref name="body"/> (null keeps it) and its
    /// <c>description</c> line by <paramref name="description"/> (null keeps it; a missing one goes in first), every other frontmatter line kept
    /// in its place (2026-12-13, <c>command_editor</c>), the body cleaned as <see cref="Save"/> cleans it and ending in one line break. The file's
    /// line ending and a leading mark kept. Null for a frontmatter that doesn't read or has no closing fence. Pure.
    /// </summary>
    public static string? BodySpliced(string text, string? description, string? body)
    {
        ArgumentNullException.ThrowIfNull(text);
        string nl = WorkingDirectory.DetectLineEnding(text);
        string mark = text.StartsWith('\uFEFF') ? "\uFEFF" : "";
        string folded = text[mark.Length..].Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] lines = folded.Split('\n');
        string? descriptionLine = description is null ? null
            : CustomCommandFile.DescriptionKey + ": " + Skills.SkillFrontmatter.Scalar(new string(description.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim());
        List<string> head;
        string oldBody;
        if (lines[0].TrimEnd() != Skills.SkillFrontmatter.Fence)
        {
            head = descriptionLine is null ? [] : [Skills.SkillFrontmatter.Fence, descriptionLine, Skills.SkillFrontmatter.Fence];
            oldBody = folded;
        }
        else
        {
            int close = Array.FindIndex(lines, 1, l => l.TrimEnd() is "---" or "...");
            if (close < 0 || !Skills.SkillFrontmatter.TryReadBlock(lines, close, out var entries, out _))
            {
                return null;
            }

            head = [.. lines[..(close + 1)]];
            if (descriptionLine is not null)
            {
                var entry = entries.FirstOrDefault(e => e.Key.Equals(CustomCommandFile.DescriptionKey, StringComparison.OrdinalIgnoreCase));
                if (entry is null)
                {
                    head.Insert(1, descriptionLine);
                }
                else
                {
                    // The entry's lines go, one line in their place; the blank lines that closed a block description's span are written back
                    // after it (2026-12-14, review #2), as SplicedFile keeps them.
                    int blanksFrom = entry.End;
                    while (blanksFrom > entry.Start + 1 && lines[blanksFrom - 1].Trim().Length == 0)
                    {
                        blanksFrom--;
                    }

                    head.RemoveRange(entry.Start, entry.End - entry.Start);
                    head.InsertRange(entry.Start, [descriptionLine, .. lines[blanksFrom..entry.End]]);
                }
            }

            oldBody = string.Join('\n', lines[(close + 1)..]);
        }

        string newBody = body is null ? oldBody : CustomCommandFile.CleanBody(body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')).TrimEnd('\n') + "\n";
        if (head.Count == 0 && newBody.Split('\n', 2)[0].TrimEnd() == Skills.SkillFrontmatter.Fence)
        {
            // A body whose first line is a fence (a Markdown rule) in a file with no frontmatter would read back as one (2026-12-14, review #12):
            // an empty block goes first, which reads as no keys.
            head = [Skills.SkillFrontmatter.Fence, Skills.SkillFrontmatter.Fence];
        }

        string headText = head.Count == 0 ? "" : string.Join(nl, head) + nl;
        return mark + headText + newBody.Replace("\n", nl, StringComparison.Ordinal);
    }

    /// <summary>
    /// The file checks <see cref="Splice"/> runs first (missing, outside its root, a link or a linked folder on the way), for a caller that asks the
    /// user before it writes (2026-12-14, review #7 of the series over 906496a9^..ce6dae73: <c>command_editor</c> asked, then refused); null = none.
    /// </summary>
    internal static CustomCommandEditResult? Check(CustomCommandRoots roots, CustomCommandScope scope, string file)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        string root = roots.Of(scope);
        return Refusal(root, scope, file, NameOf(root, file));
    }

    /// <summary>
    /// The one read, splice and replace behind <see cref="SetArguments"/>, <see cref="ReplaceBody"/> and <see cref="EditBody"/> (2026-12-13,
    /// factored from <see cref="SetArguments"/>): <paramref name="splice"/> gives the new text, or null and why.
    /// </summary>
    private static CustomCommandEditResult Splice(CustomCommandRoots roots, CustomCommandScope scope, string file, Func<string, (string? Text, string? Refusal)> splice,
        string? expected = null)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(file);
        string root = roots.Of(scope);
        string name = NameOf(root, file);
        if (roots.Hides(scope))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, name, scope, file);
        }

        if (Refusal(root, scope, file, name) is { } refused)
        {
            return refused;
        }

        try
        {
            if (RegularFiles.ReadAtMost(Path.GetFullPath(file), CustomCommandFile.MaxBytes) is not { } bytes)
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.TooLarge, name, scope, file);
            }

            string text = TextFile.Decode(bytes, out var codec);
            if (expected is not null && !string.Equals(text, expected, StringComparison.Ordinal))
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, CustomCommandText.ChangedWhileAsked);
            }

            var (made, why) = splice(text);
            if (made is not { } spliced)
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, why ?? "");
            }

            if (codec.Encode(spliced) is not { } encoded)
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, CustomCommandText.ArgumentsCannotEncode);
            }

            if (encoded.Length > CustomCommandFile.MaxBytes)
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.TooLarge, name, scope, file);
            }

            if (!string.Equals(spliced, text, StringComparison.Ordinal))
            {
                WorkingDirectory.WriteAtomically(Path.GetFullPath(file), encoded);
            }

            return new CustomCommandEditResult(CustomCommandEditOutcome.Saved, name, scope, file);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, ex.Message);
        }
    }

    /// <summary>
    /// <paramref name="text"/> (a whole command file, decoded) with only its <c>argument-hint</c> and <c>arguments</c> lines rewritten for
    /// <paramref name="arguments"/> (2026-12-12): each entry there replaced in place by one line (a <c>- item</c> list's lines going, the blank lines
    /// and indented <c># comments</c> it took written back after it); a missing key beside its partner, the hint first (after the hint, before
    /// <c>arguments</c>), else after <c>description</c>, else before the closing fence; with no frontmatter a new block on top; an empty list
    /// removes both. Every other line keeps its text and order, the file's line ending and a leading mark kept. Null for a frontmatter that
    /// doesn't read or has no closing fence. Pure.
    /// </summary>
    public static string? SplicedFile(string text, IReadOnlyList<CommandArgument> arguments)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(arguments);
        string nl = WorkingDirectory.DetectLineEnding(text);
        string mark = text.StartsWith('\uFEFF') ? "\uFEFF" : "";
        string folded = text[mark.Length..].Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] lines = folded.Split('\n');
        string? hint = CommandArguments.Hint(arguments);
        string? hintLine = hint is null ? null : CustomCommandFile.ArgumentHintKey + ": " + HintValue(hint);
        string? argumentsLine = arguments.Count == 0 ? null : CustomCommandFile.ArgumentsKey + ": [" + string.Join(", ", arguments.Select(a => a.Name)) + "]";
        if (lines[0].TrimEnd() != Skills.SkillFrontmatter.Fence)
        {
            if (hintLine is null || argumentsLine is null)
            {
                return text;   // nothing to write and no block to take it from
            }

            return mark + string.Join(nl, [Skills.SkillFrontmatter.Fence, hintLine, argumentsLine, Skills.SkillFrontmatter.Fence, .. lines]);
        }

        int close = Array.FindIndex(lines, 1, l => l.TrimEnd() is "---" or "...");
        if (close < 0 || !Skills.SkillFrontmatter.TryReadBlock(lines, close, out var entries, out _))
        {
            return null;
        }

        bool IsKey(Skills.SkillFrontmatter.Entry e, string key) => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase);
        var hintEntries = entries.Where(e => IsKey(e, CustomCommandFile.ArgumentHintKey)).ToList();
        var argumentEntries = entries.Where(e => IsKey(e, CustomCommandFile.ArgumentsKey)).ToList();
        var description = entries.FirstOrDefault(e => IsKey(e, CustomCommandFile.DescriptionKey));

        // What replaces each entry of the two keys (its first line; a repeat goes), and what goes in before a line.
        var replaced = new Dictionary<int, (int End, string? Line)>();
        var before = new Dictionary<int, List<string>>();
        void Insert(int at, string line) => (before.TryGetValue(at, out var list) ? list : before[at] = []).Add(line);
        foreach (var entry in hintEntries.Concat(argumentEntries))
        {
            string? line = entry == hintEntries.FirstOrDefault() ? hintLine : entry == argumentEntries.FirstOrDefault() ? argumentsLine : null;
            replaced[entry.Start] = (entry.End, line);
        }

        if (hintEntries.Count == 0 && hintLine is not null)
        {
            if (argumentEntries.Count > 0)
            {
                Insert(argumentEntries[0].Start, hintLine);
            }
            else
            {
                Insert(description is null ? close : description.End, hintLine);
            }
        }

        bool argumentsAfterHint = argumentEntries.Count == 0 && argumentsLine is not null && hintEntries.Count > 0;
        if (argumentEntries.Count == 0 && argumentsLine is not null && !argumentsAfterHint)
        {
            Insert(description is null ? close : description.End, argumentsLine);
        }

        var output = new List<string>(lines.Length + 2);
        for (int i = 0; i < lines.Length;)
        {
            if (before.TryGetValue(i, out var inserted))
            {
                output.AddRange(inserted);
            }

            if (!replaced.TryGetValue(i, out var swap))
            {
                output.Add(lines[i]);
                i++;
                continue;
            }

            if (swap.Line is not null)
            {
                output.Add(swap.Line);
            }

            if (argumentsAfterHint && i == hintEntries[0].Start)
            {
                output.Add(argumentsLine!);   // beside its partner, right after the hint
            }

            // The entry's own lines past its first go; the blank lines and indented comments it took are written back.
            output.AddRange(lines[(i + 1)..swap.End].Where(l => l.Trim().Length == 0 || l.TrimStart().StartsWith('#')));
            i = swap.End;
        }

        return mark + string.Join(nl, output);
    }

    /// <summary>A hint as a frontmatter value: plain, as Claude's docs write hints, or double-quoted when the reader wouldn't read it back as written.</summary>
    private static string HintValue(string hint) =>
        string.Equals(Skills.SkillFrontmatter.Unquote(hint), hint, StringComparison.Ordinal) && !hint.Contains(": ", StringComparison.Ordinal)
            ? hint
            : "\"" + hint.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>The command name <paramref name="file"/> has under <paramref name="root"/> (its raw name when it's no valid one).</summary>
    public static string NameOf(string root, string file)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            return CustomCommandName.RawName(Path.GetRelativePath(root, file));
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
        }
    }

    private static CustomCommandEditResult Write(string root, CustomCommandScope scope, string name, string content, CustomCommandEditOutcome done, bool mayReadDifferently)
    {
        if (NameRefusal(root, name) is { } refused)
        {
            return new CustomCommandEditResult(refused, name, scope);
        }

        string target = Path.Combine(root, CustomCommandName.RelativePath(name));
        if (LinkedOnTheWay(root, target))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, name, scope, target);
        }

        // Whether this call made the file (2026-11-02, review P13-4: a write that failed after the create read as "exists", left a cut
        // command for the next scan, and every retry said "exists").
        bool created = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            byte[] bytes = Utf8NoBom.GetBytes(content.Replace("\r\n", "\n", StringComparison.Ordinal));
            // CreateNew: a file that appeared since the check is never replaced.
            using (var stream = OpenNew(target))
            {
                created = true;
                stream.Write(bytes);
            }

            return new CustomCommandEditResult(done, name, scope, target) { MayReadDifferently = mayReadDifferently };
        }
        catch (IOException ex) when (!created && (FileErrors.IsExists(ex) || File.Exists(target)))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Exists, name, scope, target);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            if (created)
            {
                DeleteQuietly(target);
            }

            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, target, ex.Message);
        }
    }

    // A rename (newName set), a move or a copy (the same name, another root): the file's bytes kept.
    private static CustomCommandEditResult Relocate(string root, CustomCommandScope scope, string file, string toRoot, CustomCommandScope toScope, string? newName, bool copy, CustomCommandEditOutcome done)
    {
        string name = NameOf(root, file);
        if (Refusal(root, scope, file, name) is { } refused)
        {
            return refused;
        }

        string target = newName is null
            ? Path.Combine(toRoot, Path.GetRelativePath(root, Path.GetFullPath(file)))
            : Path.Combine(toRoot, CustomCommandName.RelativePath(newName));
        string targetName = newName ?? name;
        // By the volume's case rule (2026-10-31, review P2-8): on a case-sensitive one Review.md → review.md is a rename.
        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(file), CaseRule.Comparison(root)))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.NothingToChange, targetName, toScope, file);
        }

        if (copy)
        {
            return CopyChecked(root, scope, file, toRoot, toScope, target, targetName, overwrite: false, done);
        }

        if (newName is not null && NameRefusal(toRoot, newName) is { } bad)
        {
            return new CustomCommandEditResult(bad, newName, toScope);
        }

        if (newName is null && Taken(toRoot, name))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Exists, targetName, toScope, target);
        }

        if (LinkedOnTheWay(toRoot, target))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, targetName, toScope, target);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target, overwrite: false);
            RemoveEmptied(root, Path.GetDirectoryName(Path.GetFullPath(file))!);

            return new CustomCommandEditResult(done, targetName, toScope, target);
        }
        catch (IOException ex) when (FileErrors.IsExists(ex))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Exists, targetName, toScope, target);
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            // A move across volumes copies, then deletes the source (2026-11-02, review P13-8): when that delete failed the command stood in
            // both places and read as "exists already". The copy goes, so it stays where it was, and the failure is said as one.
            if (File.Exists(file) && File.Exists(target))
            {
                DeleteQuietly(target);
            }

            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, targetName, toScope, target, ex.Message);
        }
    }

    // The checks every act on an existing file makes: there, a plain file (no link), under its folder.
    private static CustomCommandEditResult? Refusal(string root, CustomCommandScope scope, string file, string name)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || !IsUnder(root, info.FullName))
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Missing, name, scope, file);
            }

            if (WorkingDirectory.IsLink(info))
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, name, scope, file) { LinkIsFile = true };
            }

            if (LinkedOnTheWay(root, info.FullName))
            {
                return new CustomCommandEditResult(CustomCommandEditOutcome.Linked, name, scope, file);
            }

            return null;
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return new CustomCommandEditResult(CustomCommandEditOutcome.Failed, name, scope, file, ex.Message);
        }
    }

    // Whether a folder between root (not counted: it may be a link) and the file at target is a link.
    private static bool LinkedOnTheWay(string root, string target)
    {
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string? folder = Path.GetDirectoryName(Path.GetFullPath(target));
        while (folder is not null && folder.Length > top.Length && IsUnder(top, folder))
        {
            if (Directory.Exists(folder) && WorkingDirectory.RealLinkTarget(folder) is not null)
            {
                return true;
            }

            folder = Path.GetDirectoryName(folder);
        }

        return false;
    }

    // Each folder from folder up to (not including) root removed while it is empty and no link.
    private static void RemoveEmptied(string root, string folder)
    {
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string? current = Path.TrimEndingDirectorySeparator(folder);
        while (current is not null && current.Length > top.Length && IsUnder(top, current))
        {
            try
            {
                if (!Directory.Exists(current) || WorkingDirectory.RealLinkTarget(current) is not null || Directory.EnumerateFileSystemEntries(current).Any())
                {
                    return;
                }

                Directory.Delete(current);
            }
            catch (Exception ex) when (IsFileFailure(ex))
            {
                return;
            }

            current = Path.GetDirectoryName(current);
        }
    }

    // Strictly under root, the root itself not (2026-10-31, review P2-8: the sandbox's own test, so a root at a drive's root, E:\, holds its files).
    private static bool IsUnder(string root, string path)
    {
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return !string.Equals(top, full, CaseRule.Comparison(top)) && WorkingDirectory.IsInside(top, full);
    }

    private static bool IsFileFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException;
}
