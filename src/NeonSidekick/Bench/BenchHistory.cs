using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Bench;

/// <summary>
/// The profile's saved <c>/bench</c> runs (2026-09-28, the user's call: kept, so runs compare across models), in
/// <see cref="FileName"/> beside <c>memory.json</c>: the last <see cref="MaxRuns"/>, oldest first. Read on each use — the
/// file is small and read only when <c>/bench</c> is typed. Missing is empty. A save that fails is logged and reported false, never thrown: the run's results are on
/// the screen whatever happens to the file.
/// <para>A file another program holds is neither (2026-12-30, the review's #12 and #22): read as empty, one held for a moment lost every saved run to the
/// next save. A save or a delete tries the read and the replace again for about 2 seconds (<see cref="Tries"/>), and writes nothing when the read stays refused.</para>
/// <para>Nor is a damaged one (later that day, the last-15 review's #5): <c>/bench missing</c> took every level for missing, and the next save wrote its one run
/// over all of them. It is a refused read (<see cref="DamagedException"/>) for <see cref="TryRuns"/>, a delete and a note; a save moves it aside to
/// <see cref="BadSuffix"/> first. What only prints (<see cref="Runs"/>, <see cref="ReadOnce"/>) shows none, with a warning.</para>
/// </summary>
public sealed class BenchHistory
{
    public const string FileName = "tests.json";

    /// <summary>
    /// The runs kept; the oldest go first. 50 until 2026-12-28, the user's call: one <c>/bench missing</c> batch is about that many, and would have pushed
    /// out full runs that then counted as missing again.
    /// </summary>
    public const int MaxRuns = 1000;

    /// <summary>What a file that won't parse is moved to before a save, as the app's others are.</summary>
    internal const string BadSuffix = ".bad";

    private const string Category = BenchText.LogCategory;

    /// <summary>A file that won't parse. An <see cref="IOException"/>, so every caller's filter takes it for a refused read; no wait helps it.</summary>
    internal sealed class DamagedException(string detail, Exception inner) : IOException(BenchText.RunsDamaged(detail), inner);

    /// <summary>How often a refused read or replace is tried, <see cref="Pause"/> apart: a scanner or a backup lets go within a second or two.</summary>
    internal const int Tries = 10;

    internal static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    private readonly Lock _gate = new();
    private readonly string _filePath;
    private readonly Action _wait;

    /// <param name="directory">The profile's directory; the file is <see cref="FileName"/> under it.</param>
    public BenchHistory(string directory)
        : this(directory, null)
    {
    }

    /// <param name="directory">The profile's directory.</param>
    /// <param name="wait">The wait before a refused file is tried again; <see cref="Pause"/> unless a test brings its own.</param>
    internal BenchHistory(string directory, Action? wait)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _filePath = NeonSidekick.Settings.Profiles.ConfigPath(Path.GetFullPath(directory), FileName);   // <profile>\configs since 2026-10-16
        _wait = wait ?? (() => Thread.Sleep(Pause));
    }

    public string FilePath => _filePath;

    /// <summary>The saved runs, oldest first, for what only prints them: a refused read is none, with a warning. <see cref="TryRuns"/> where it matters.</summary>
    public IReadOnlyList<BenchRun> Runs()
    {
        try
        {
            return ReadOnce();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}: {ex.Message}", ex);
            return [];
        }
    }

    /// <summary>
    /// The saved runs, oldest first, a held file tried again (<see cref="Tries"/>); false with the reason when it stays refused (2026-12-30, the review's
    /// #12), so <c>/bench missing</c> never takes every level for missing, nor an export or a delete the runs for none.
    /// </summary>
    public bool TryRuns(out IReadOnlyList<BenchRun> runs, out string? error)
    {
        try
        {
            (runs, error) = (Load(), null);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}: {ex.Message}", ex);
            (runs, error) = ([], ex.Message);
            return false;
        }
    }

    /// <summary>
    /// The saved runs read once, for a reader that comes back at every keystroke; a refused read throws (<see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>), but a damaged file is none, with a warning: thrown, it would be read and logged again at each key.
    /// </summary>
    internal IReadOnlyList<BenchRun> ReadOnce()
    {
        try
        {
            using var reader = new StreamReader(ContendedFile.Open(_filePath));
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (DamagedException ex)
        {
            DiagnosticLog.Warn(Category, ex.Message + ".");
            return [];
        }
    }

    /// <summary>
    /// Each test's latest result against <paramref name="model"/> (ignoring case), with its run's time: what the listing
    /// shows beside the test. A skip does not replace an earlier verdict.
    /// </summary>
    public IReadOnlyDictionary<string, (BenchResult Result, DateTimeOffset At)> Latest(string model) =>
        LatestOf(Runs().Where(r => r.Model.Equals(model, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Each test's latest result against <paramref name="model"/> at <paramref name="reasoning"/>, a <see cref="BenchRun.Level"/> (both ignoring case; null matches
    /// the runs saved before the level was), 2026-11-27: the Bench tab's grid row and a bare <c>/bench</c> at the current level, so
    /// a row never mixes two levels' verdicts. A skip does not replace an earlier verdict.
    /// </summary>
    public IReadOnlyDictionary<string, (BenchResult Result, DateTimeOffset At)> Latest(string model, string? reasoning) =>
        LatestOf(Runs().Where(r => r.Model.Equals(model, StringComparison.OrdinalIgnoreCase) && SameLevel(r.Level, reasoning)));

    /// <summary>Each test's latest non-skip result over <paramref name="runs"/> (oldest first), with its run's time.</summary>
    internal static IReadOnlyDictionary<string, (BenchResult Result, DateTimeOffset At)> LatestOf(IEnumerable<BenchRun> runs)
    {
        var latest = new Dictionary<string, (BenchResult, DateTimeOffset)>(StringComparer.OrdinalIgnoreCase);
        foreach (var run in runs)
        {
            foreach (var result in run.Results.Where(r => r.Verdict != BenchVerdict.Skipped))
            {
                latest[result.Test] = (result, run.At);
            }
        }

        return latest;
    }

    /// <summary>Whether two levels are the same: null only with null, a word with the same word ignoring case.</summary>
    internal static bool SameLevel(string? a, string? b) =>
        a is null ? b is null : b is not null && a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The run a finished <paramref name="run"/> compares with (2026-11-27, the user's call): the newest saved run of the same model at
    /// the same reasoning level that graded a test this one graded; null for none. A run saved without its level matches none, so a
    /// level change is never read as a verdict change. Read before <paramref name="run"/> is appended.
    /// </summary>
    public BenchRun? Previous(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Previous(Runs(), run);
    }

    /// <summary><see cref="Previous(BenchRun)"/> over <paramref name="runs"/>, oldest first.</summary>
    internal static BenchRun? Previous(IReadOnlyList<BenchRun> runs, BenchRun run)
    {
        if (run.Level is null)
        {
            return null;
        }

        var graded = run.Results.Where(r => r.Verdict != BenchVerdict.Skipped).Select(r => r.Test).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            var earlier = runs[i];
            if (!ReferenceEquals(earlier, run)
                && earlier.Model.Equals(run.Model, StringComparison.OrdinalIgnoreCase)
                && earlier.Level is not null && SameLevel(earlier.Level, run.Level)
                && earlier.Results.Any(r => r.Verdict != BenchVerdict.Skipped && graded.Contains(r.Test)))
            {
                return earlier;
            }
        }

        return null;
    }

    /// <summary>
    /// Adds <paramref name="run"/> as the newest, dropping the oldest past <see cref="MaxRuns"/>; a damaged file is moved aside first, with a warning. False
    /// (logged) when the file could not be written, or not moved.
    /// </summary>
    public bool Append(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_gate)
        {
            if (LoadToWrite(out _, moveDamaged: true) is not { } runs)
            {
                return false;
            }

            runs.Add(run);
            if (runs.Count > MaxRuns)
            {
                runs.RemoveRange(0, runs.Count - MaxRuns);
            }

            return Write(runs, out _);
        }
    }

    /// <summary>
    /// Notes on a full run of <paramref name="model"/> that the container <paramref name="containerId"/> serves it, with its <paramref name="levels"/>
    /// (2026-12-28, <c>/bench missing</c>): a container started only to find nothing missing isn't started for that again. The newest full run that names no
    /// container, else one of several that name another, so no container's last note goes. Nothing when a run names it already. The run's own levels stay
    /// (2026-12-30, the review's #7).
    /// </summary>
    public void NoteContainer(string model, string containerId, IReadOnlyList<string>? levels)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(containerId);
        lock (_gate)
        {
            if (LoadToWrite(out _) is not { } runs)
            {
                return;
            }

            var full = runs.Where(r => r.Model.Equals(model, StringComparison.OrdinalIgnoreCase) && BenchMissing.IsFull(r)).Reverse().ToList();
            if (full.Any(r => r.ContainerId == containerId && (r.ContainerLevels ?? r.Levels) is not null))
            {
                return;
            }

            var noted = full.FirstOrDefault(r => r.ContainerId is null || r.ContainerId == containerId)
                ?? full.FirstOrDefault(r => full.Count(other => other.ContainerId == r.ContainerId) > 1);
            if (noted is null)
            {
                return;
            }

            noted.ContainerId = containerId;
            noted.ContainerLevels = levels?.ToList();
            _ = Write(runs, out _);
        }
    }

    /// <summary><see cref="Remove(Func{BenchRun, bool}, out string?)"/> without the reason.</summary>
    public int? Remove(Func<BenchRun, bool> match) => Remove(match, out _);

    /// <summary>
    /// Deletes the saved runs <paramref name="match"/> picks (2026-11-28, Item #8 of the /usage cleanup, the user's ask: one run, a grid row,
    /// all), the rest kept in order, through <see cref="Append"/>'s atomic write: the count removed, or null (logged, <paramref name="error"/>
    /// the reason) when the file could not be read or written, the file as it was.
    /// </summary>
    /// <remarks>
    /// It writes only when something matched (review 3, pass 6): with nothing matched the count is 0 and the file is untouched. A damaged file is null and
    /// its reason since 2026-12-30: "nothing to delete" said its runs were gone.
    /// </remarks>
    public int? Remove(Func<BenchRun, bool> match, out string? error)
    {
        ArgumentNullException.ThrowIfNull(match);
        error = null;
        lock (_gate)
        {
            if (LoadToWrite(out error) is not { } runs)
            {
                return null;
            }

            int removed = runs.RemoveAll(r => match(r));
            if (removed == 0)
            {
                return 0;
            }

            return Write(runs, out error) ? removed : null;
        }
    }

    /// <summary>Deletes every saved run (<see cref="Remove(Func{BenchRun, bool}, out string?)"/> of all).</summary>
    public int? RemoveAll(out string? error) => Remove(_ => true, out error);

    /// <summary>The file written as <paramref name="runs"/> through a temporary file and a move; false (logged, the reason out) when it couldn't be. Caller holds the lock.</summary>
    private bool Write(List<BenchRun> runs, out string? error)
    {
        error = null;
        string tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            File.WriteAllText(tempPath, JsonSerializer.Serialize(new BenchHistoryFile { Runs = runs }, BenchJsonContext.Default.BenchHistoryFile));
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(tempPath, _filePath, overwrite: true);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < Tries)
                {
                    _wait();   // held against the replace; the last refusal is the outer catch's
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tempPath); } catch { /* best effort */ }
            DiagnosticLog.Error(Category, $"Could not write {FileName}: {ex.Message}", ex);
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// The file's runs before a write over them; null (logged, the reason out) when it can't be read, and then nothing is written. With
    /// <paramref name="moveDamaged"/> one that won't parse is moved aside and there are none. Caller holds the lock.
    /// </summary>
    private List<BenchRun>? LoadToWrite(out string? error, bool moveDamaged = false)
    {
        try
        {
            error = null;
            try
            {
                return Load();
            }
            catch (DamagedException ex) when (moveDamaged)
            {
                File.Move(_filePath, _filePath + BadSuffix, overwrite: true);
                DiagnosticLog.Warn(Category, $"{FileName} won't parse ({ex.InnerException!.Message}); moved to {FileName}{BadSuffix}, and the saved runs start again.");
                return [];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Error(Category, $"Could not read {FileName}, so nothing was written: {ex.Message}", ex);
            error = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// The file's runs; missing is empty, one that stays refused throws, and a damaged one at once. The wait is around <see cref="ContendedFile.ReadText"/> and not its own
    /// <c>pause</c>, which runs once for a missing file too: every first run would sit through it.
    /// </summary>
    private List<BenchRun> Load()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return Parse(ContendedFile.ReadText(_filePath, _gate));
            }
            catch (Exception ex) when (ex is not DamagedException and (IOException or UnauthorizedAccessException) && attempt < Tries)
            {
                _wait();
            }
        }
    }

    private static List<BenchRun> Parse(string? text)
    {
        if (text is null)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(text, BenchJsonContext.Default.BenchHistoryFile)?.Runs ?? [];
        }
        catch (JsonException ex)
        {
            throw new DamagedException(ex.Message, ex);
        }
    }
}
