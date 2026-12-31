using System.Globalization;
using System.Text;
using NeonSidekick.Files;
using NeonSidekick.Git;

namespace NeonSidekick.Plans;

/// <summary>
/// A file as a snapshot saw it: its size and time, and in a repository its text (null for a binary file, one too large, one gone).
/// <paramref name="Unread"/> (2026-10-19, the fifth review): its text was not read, the snapshot's text budget spent, so a change to it is listed with no diff.
/// </summary>
public sealed record RalphFileMark(long Length, DateTime Written, string? Text, bool Binary, bool Unread = false);

/// <summary>
/// The working tree before or after a pass (2026-10-18, <see cref="RalphChanges.Snapshot"/>): in a repository the changed files with their text (so a
/// pass's own changes are told apart from what was dirty before it), else every file's size and time; paths relative to the working directory,
/// spelled with <c>/</c>, <c>.neon/</c> never in it. <paramref name="Head"/> is HEAD's commit in a repository (null outside one, or with no commit
/// yet): a pass that commits its work moves it (2026-10-19, the second review: a file changed and committed was in neither snapshot).
/// <paramref name="Taken"/> (2026-10-20, a review) is when it was taken, UTC: past a <paramref name="Cut"/>, a file written before then was no pass's.
/// <paramref name="Unborn"/> (2026-11-24, review #52): the repository has no commit yet, as the HEAD lookup answered, so a null
/// <paramref name="Head"/> is told apart from a lookup that failed.
/// </summary>
public sealed record RalphSnapshotOfFiles(bool Git, IReadOnlyDictionary<string, RalphFileMark> Files, bool Cut, string? Head = null, DateTime Taken = default, bool Unborn = false);

/// <summary>
/// What a pass changed (2026-10-18): the files, the diff (cut to <see cref="RalphChanges.MaxDiffChars"/>), and the evidence's flags. <paramref name="Cut"/>
/// (2026-10-20, a review): a snapshot or the commits' list was cut, so the list may miss a change, and "nothing changed" is never claimed.
/// </summary>
/// <paramref name="UnnamedNew"/> (2026-11-22, the session review: a pass's scratch file outlived the loop) lists the new files the step doesn't name.
public sealed record RalphDelta(IReadOnlyList<string> Changed, string Diff, bool NothingChanged, IReadOnlyList<string> NamedMissing, bool TestsTouched, bool Cut = false, IReadOnlyList<string>? UnnamedNew = null)
{
    /// <summary>The flags as the log and the reviewer read them.</summary>
    public IReadOnlyList<string> Flags =>
    [
        .. NothingChanged ? [RalphText.FlagNothingChanged] : Array.Empty<string>(),
        .. Cut ? [RalphText.FlagEvidenceCut] : Array.Empty<string>(),
        .. NamedMissing.Count > 0 ? [RalphText.FlagNamedMissing(NamedMissing)] : Array.Empty<string>(),
        .. UnnamedNew is { Count: > 0 } unnamed ? [RalphText.FlagUnnamedNew(unnamed)] : Array.Empty<string>(),
        .. TestsTouched ? [RalphText.FlagTestsTouched] : Array.Empty<string>(),
    ];
}

/// <summary>
/// A Ralph pass's evidence (2026-10-18): a snapshot of the working tree before the pass and after it, and the delta — the files the pass changed and a
/// unified diff of them (<see cref="UnifiedDiff"/>, the HEAD text through <see cref="GitAccess.Show"/> for a file that was clean before). In a repository
/// the changed paths come from <see cref="GitAccess.ChangedPaths"/> (an untracked folder walked), filtered under the working directory, and the files
/// of any commit the pass made (HEAD before to HEAD after, diffed from HEAD as the pass began; 2026-10-19, the second review); outside one,
/// every file's size and time (at most <see cref="MaxFiles"/>, never under a folder <see cref="Audits.AuditScopes.WalkSkips"/> names: 2026-10-20, a
/// review, a project's <c>node_modules</c> or build output filled the cap and a source file past it changed unseen), with no diff. A binary file is listed with its size, never diffed; a file past
/// <see cref="UnifiedDiff.MaxDistinctLines"/> is "too large to diff" with its line counts. The flags (nothing changed, a file the step names missing,
/// test files touched) go to the log, the notices and the reviewer, and never untick a step on their own. A secret-looking file
/// (<see cref="Audits.AuditScopes.LooksSecret"/>) is listed, never diffed, and the diff is redacted (<see cref="Llm.Tools.ToolRedaction.Prose"/>;
/// 2026-10-19, the third review: a pass that edited <c>.env</c> sent it whole to the reviewer).
/// </summary>
public static class RalphChanges
{
    /// <summary>The most diff characters a delta keeps.</summary>
    public const int MaxDiffChars = 24_000;

    /// <summary>The most files a snapshot outside a repository stamps.</summary>
    public const int MaxFiles = 20_000;

    /// <summary>The largest file whose text a snapshot keeps.</summary>
    public const long MaxTextBytes = 2_000_000;

    /// <summary>
    /// The most text, in bytes, a snapshot in a repository reads (2026-10-19, the fifth review: it read every changed and untracked file whole, up to
    /// <see cref="MaxTextBytes"/> each, before and after every pass, so a tree of untracked build output cost hundreds of MB a pass). The smallest
    /// files are read first; the rest keep their size and time (<see cref="RalphFileMark.Unread"/>).
    /// </summary>
    public const long MaxSnapshotTextBytes = 16_000_000;

    /// <summary>
    /// A snapshot of <paramref name="files"/>' tree, through <paramref name="git"/> when the working directory is in a repository. Given the snapshot
    /// before the pass (<paramref name="since"/>), a file whose size and time are as it saw them is taken from it unread (2026-10-19, the fifth review):
    /// only the files that changed are read again.
    /// </summary>
    public static RalphSnapshotOfFiles Snapshot(WorkingDirectory files, GitAccess? git, CancellationToken cancellationToken = default, RalphSnapshotOfFiles? since = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        var taken = DateTime.UtcNow;
        if (git is not null && git.ChangedPaths("", cancellationToken, Audits.AuditScopes.WalkSkips) is { Outcome: GitOutcome.Ok } changed)
        {
            // Each file's size and time first; its text then, the smallest first, while the budget lasts.
            var sizes = new Dictionary<string, RalphFileMark>(StringComparer.Ordinal);
            foreach (string raw in changed.Paths)
            {
                string path = Slash(raw);
                if (!Skipped(path))
                {
                    sizes[path] = Mark(files, path, withText: false);
                }
            }

            var marks = new Dictionary<string, RalphFileMark>(StringComparer.Ordinal);
            long budget = MaxSnapshotTextBytes;
            foreach (var (path, stamp) in sizes.OrderBy(s => s.Value.Length).ThenBy(s => s.Key, StringComparer.Ordinal))
            {
                if (since is { Git: true } && since.Files.TryGetValue(path, out var seen) && seen.Length == stamp.Length && seen.Written == stamp.Written)
                {
                    marks[path] = seen;
                }
                else if (stamp.Length < 0)
                {
                    marks[path] = stamp;
                }
                else if (stamp.Length > MaxTextBytes)
                {
                    // Never read, so never diffed against nothing (2026-10-19: its null text read as an empty file before the pass).
                    marks[path] = stamp with { Unread = true };
                }
                else if (stamp.Length <= budget)
                {
                    budget -= stamp.Length;
                    marks[path] = Mark(files, path, withText: true);
                }
                else
                {
                    marks[path] = stamp with { Unread = true };
                }
            }

            var tipLookup = git.MergeBase("", "HEAD", "HEAD");
            string? head = tipLookup is { Outcome: GitOutcome.Ok, Head: { } tip } ? tip : null;
            return new RalphSnapshotOfFiles(true, marks, changed.Truncated, head, taken, tipLookup.Outcome == GitOutcome.Unborn);
        }

        // The walk's own size and time for each file (2026-10-20, a review: each was stat'ed again).
        var listed = files.ListFiles("", MaxFiles, name => Audits.AuditScopes.WalkSkips.Contains(name, StringComparer.OrdinalIgnoreCase), cancellationToken, withStamps: true);
        var stamps = new Dictionary<string, RalphFileMark>(StringComparer.Ordinal);
        for (int i = 0; i < listed.Files.Count; i++)
        {
            string path = Slash(listed.Files[i]);
            if (!Skipped(path))
            {
                var (length, written) = listed.Stamps![i];
                stamps[path] = new RalphFileMark(length, written, null, false);
            }
        }

        return new RalphSnapshotOfFiles(false, stamps, listed.Cut, null, taken);
    }

    /// <summary>
    /// What changed from <paramref name="before"/> to <paramref name="after"/>: the files, their diff (in a repository), and the flags, with
    /// <paramref name="named"/> the paths the step names (missing after the pass is a flag).
    /// </summary>
    public static RalphDelta Delta(RalphSnapshotOfFiles before, RalphSnapshotOfFiles after, WorkingDirectory files, GitAccess? git, IReadOnlyList<string> named)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(named);
        var changed = new List<string>();
        var fresh = new List<string>();
        var diff = new StringBuilder();
        var (committed, committedCut) = Committed(before, after, git);
        bool cut = before.Cut || after.Cut || committedCut;
        foreach (string path in before.Files.Keys.Union(after.Files.Keys, StringComparer.Ordinal).Union(committed, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            before.Files.TryGetValue(path, out var was);
            after.Files.TryGetValue(path, out var now);
            bool differs = (was, now) switch
            {
                // In neither snapshot: clean before and clean again, changed only when a commit of the pass's holds it.
                (null, null) => committed.Contains(path),
                // In one snapshot only, past the other's cut (2026-10-20, a review: a capped list, or a walk stopped by its time at another point,
                // made files the pass never touched read as changed): changed only when the disk says so.
                (null, { } added) when before.Cut && !committed.Contains(path) => added.Length >= 0 && added.Written >= before.Taken,
                ({ } gone, null) when after.Cut && !committed.Contains(path) => Mark(files, path, withText: false) is var there && (there.Length != gone.Length || there.Written != gone.Written),
                (null, _) or (_, null) => true,
                _ => was.Length != now.Length || was.Written != now.Written || !string.Equals(was.Text, now.Text, StringComparison.Ordinal),
            };
            if (!differs)
            {
                continue;
            }

            changed.Add(path);
            if (was is null)
            {
                fresh.Add(path);
            }

            if (!after.Git || diff.Length >= MaxDiffChars)
            {
                continue;
            }

            if (Audits.AuditScopes.LooksSecret(path))
            {
                // Never its text (2026-10-19, the third review): the diff goes to the reviewer (an advisor may be a hosted API), the log and the page.
                diff.Append(RalphText.SecretNotDiffed(path)).Append('\n');
                continue;
            }

            // The text before the pass: the dirty file's own, else HEAD's as the pass began (a file clean before, made dirty or committed by the pass).
            string? oldText = was is not null ? was.Text : HeadText(git, before.Head ?? "HEAD", path);
            // A file the pass cleaned again (back to HEAD's) is no longer in the after snapshot: its text now is HEAD's or the disk's.
            var current = now ?? Mark(files, path, withText: true);
            if ((was?.Binary ?? false) || current.Binary)
            {
                diff.Append(RalphText.BinaryNotDiffed(path, Size(current.Length))).Append('\n');
                continue;
            }

            if ((was?.Unread ?? false) || current.Unread)
            {
                long largest = Math.Max(was?.Length ?? 0, current.Length);
                diff.Append(largest > MaxTextBytes ? RalphText.TooLargeToRead(path, Size(largest)) : RalphText.NotKeptToDiff(path)).Append('\n');
                continue;
            }

            // A file gone from disk is empty now (2026-10-20, a review: a deletion marked in the snapshot took HEAD's text, so it showed as no change,
            // or as a revert of the edits it had before).
            bool deleted = current.Length < 0;
            string newText = deleted ? "" : current.Text ?? HeadText(git, "HEAD", path) ?? "";
            var hunks = UnifiedDiff.Hunks(UnifiedDiff.Split(oldText ?? ""), UnifiedDiff.Split(newText));
            if (hunks is null)
            {
                diff.Append(RalphText.TooLargeToDiff(path, Lines(oldText), Lines(newText))).Append('\n');
                continue;
            }

            diff.Append(UnifiedDiff.Format(oldText is null ? "/dev/null" : "a/" + path, deleted ? "/dev/null" : "b/" + path, hunks));
        }

        // Redacted as a tool result is (a key or a password in an ordinary file's change), before the reviewer, the log or the checkpoint reads it.
        string text = Llm.Tools.ToolRedaction.Prose(diff.ToString());
        if (text.Length > MaxDiffChars)
        {
            text = TextCut.Safe(text, MaxDiffChars) + RalphText.DiffCut(MaxDiffChars);
        }

        var slashedNames = named.Select(Slash).ToList();
        var missing = slashedNames.Where(p => !Exists(files, p)).ToList();
        var unnamed = before.Cut ? [] : UnnamedNewFiles(fresh, before, after, files, git, slashedNames);
        return new RalphDelta(changed, text, changed.Count == 0 && !cut, missing, changed.Any(IsTestPath), cut, unnamed);
    }

    /// <summary>
    /// Of the changed paths the before snapshot did not hold (<paramref name="fresh"/>), the files that are new and still there, which the step doesn't
    /// name and no folder it names holds (2026-11-22, the session review). In a repository a snapshot holds only dirty files, so a tracked file the pass
    /// first edited is not in the before snapshot either: there, new means HEAD as the pass began has no such file (<see cref="GitOutcome.Missing"/>;
    /// never "no text", which a binary blob also gives), asked only for the paths the name checks leave. Never under <c>.neon/</c> (no snapshot
    /// holds it). The caller passes none when the before snapshot was cut: a path past its cut isn't known to be new.
    /// </summary>
    private static List<string> UnnamedNewFiles(List<string> fresh, RalphSnapshotOfFiles before, RalphSnapshotOfFiles after, WorkingDirectory files, GitAccess? git, List<string> named)
    {
        var found = new List<string>();
        // The folder's own case rule (2026-11-23, review #39): a name in another case names the file where the disk ignores case.
        var compare = CaseRule.Comparison(files.Root);
        foreach (string path in fresh)
        {
            if (Skipped(path) || named.Any(n => string.Equals(n, path, compare) || path.StartsWith(n.TrimEnd('/') + "/", compare)))
            {
                continue;
            }

            bool there = after.Files.TryGetValue(path, out var now) ? now.Length >= 0 : Mark(files, path, withText: false).Length >= 0;
            if (!there)
            {
                continue;
            }

            // A repository with no commit yet (2026-11-23, review #30): no HEAD holds any file, so every fresh one is new. Keyed on the before
            // snapshot (2026-11-24, review #52): a HEAD lookup that failed names nothing, where it named every dirty file; a folder made a
            // repository during the pass had no lookup at all, and its fresh files are new as outside one.
            if (before.Git)
            {
                if (before.Head is { } head)
                {
                    if (git?.Show(head, path, asWritten: true) is not { Outcome: GitOutcome.Missing })
                    {
                        continue;
                    }
                }
                else if (!before.Unborn)
                {
                    continue;
                }
            }

            found.Add(path);
        }

        return found;
    }

    /// <summary>Whether <paramref name="path"/> looks like a test file (generic names: a <c>test</c>/<c>tests</c>/<c>spec</c> folder, <c>*Tests.cs</c>, <c>test_*.py</c>, <c>*.test.ts</c>, <c>*_test.go</c>…).</summary>
    public static bool IsTestPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string slashed = Slash(path);
        string lower = slashed.ToLowerInvariant();
        string name = slashed[(slashed.LastIndexOf('/') + 1)..];
        string stem = name.Contains('.') ? name[..name.IndexOf('.')] : name;
        string lowerStem = stem.ToLowerInvariant();
        string lowerName = name.ToLowerInvariant();
        // A folder of tests, a CamelCase *Test/*Tests, test_*, *_test, *.test.*, *.spec.* — never a word that only ends in "test" (Contest).
        return lower.Split('/').SkipLast(1).Any(part => part is "test" or "tests" or "spec" or "specs" or "__tests__")
            || stem.EndsWith("Tests", StringComparison.Ordinal) || stem.EndsWith("Test", StringComparison.Ordinal) || lowerStem is "test" or "tests"
            || lowerStem.StartsWith("test_", StringComparison.Ordinal) || lowerStem.EndsWith("_test", StringComparison.Ordinal) || lowerStem.EndsWith("_tests", StringComparison.Ordinal)
            || lowerName.Contains(".test.", StringComparison.Ordinal) || lowerName.Contains(".spec.", StringComparison.Ordinal);
    }

    private static bool Skipped(string path) => path.StartsWith(PlanSlug.AppFolder + "/", StringComparison.Ordinal) || path == PlanSlug.AppFolder;

    private static RalphFileMark Mark(WorkingDirectory files, string path, bool withText)
    {
        // As written (2026-12-30, the review's #2): git's own name for a file, never a mention of another.
        if (files.ResolveAsWritten(path, out string full) != FileOutcome.Ok)
        {
            return new RalphFileMark(-1, DateTime.MinValue, null, false);
        }

        try
        {
            var info = new FileInfo(full);
            if (!info.Exists)
            {
                return new RalphFileMark(-1, DateTime.MinValue, null, false);
            }

            if (!withText || info.Length > MaxTextBytes)
            {
                // A text asked for but too large to read is unread, not empty (2026-10-19): the diff names it instead of showing a wrong one.
                return new RalphFileMark(info.Length, info.LastWriteTimeUtc, null, false, Unread: withText);
            }

            byte[] bytes = File.ReadAllBytes(full);
            bool binary = WorkingDirectory.LooksBinary(bytes);
            return new RalphFileMark(info.Length, info.LastWriteTimeUtc, binary ? null : Encoding.UTF8.GetString(bytes), binary);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RalphFileMark(-1, DateTime.MinValue, null, false);
        }
    }

    private static string? HeadText(GitAccess? git, string reference, string path) =>
        git?.Show(reference, path, asWritten: true) is { Outcome: GitOutcome.Ok, Text: { } text } ? text : null;

    /// <summary>
    /// The files the commits a pass made hold (HEAD moved from <paramref name="before"/>'s to <paramref name="after"/>'s): a range diff's paths, both
    /// sides of a rename, <c>.neon/</c> left out; none when HEAD stayed or either end is unknown. Paths alone (<see cref="GitAccess.DiffPaths"/>, 2026-10-20,
    /// a review: a whole diff was built for its paths, and it stopped at 200 files unsaid); whether the list was cut.
    /// </summary>
    private static (HashSet<string> Paths, bool Cut) Committed(RalphSnapshotOfFiles before, RalphSnapshotOfFiles after, GitAccess? git)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        if (git is null || before.Head is not { } from || after.Head is not { } to || string.Equals(from, to, StringComparison.Ordinal))
        {
            return (paths, false);
        }

        bool cut = false;
        if (git.DiffPaths(new GitDiffRequest(GitDiffKind.Range, "", From: from, To: to)) is { Outcome: GitOutcome.Ok } range)
        {
            cut = range.FilesTruncated;
            foreach (var change in range.Files)
            {
                foreach (string path in change.OldPath is { } old ? [change.Path, old] : new[] { change.Path })
                {
                    if (Slash(path) is var slashed && !Skipped(slashed))
                    {
                        paths.Add(slashed);
                    }
                }
            }
        }

        return (paths, cut);
    }

    /// <summary>A file or a folder (2026-11-22, the session review: a step naming <c>.neon</c> was flagged as naming a missing file).</summary>
    private static bool Exists(WorkingDirectory files, string path) =>
        files.ResolveAsWritten(path, out string full) == FileOutcome.Ok && (File.Exists(full) || Directory.Exists(full));

    private static string Slash(string path) => path.Replace('\\', '/').TrimStart('/');

    private static int Lines(string? text) => text is null ? 0 : UnifiedDiff.Split(text).Lines.Count;

    private static string Size(long bytes) => bytes < 0 ? "gone" : bytes < 1024 ? bytes.ToString(CultureInfo.InvariantCulture) + " bytes" : (bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
}
