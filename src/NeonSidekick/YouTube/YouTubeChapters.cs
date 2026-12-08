using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.YouTube;

/// <summary>One chapter of a video (2026-12-07, feature idea #52): its number (1-based), where it starts (seconds) and its title, the owner's words.</summary>
public sealed record YouTubeChapter(int Number, double Start, string Title);

/// <summary>
/// What a chapter read found (2026-12-07): the chapters (empty for a video without any), or <see cref="Read"/> false when neither the watch
/// page nor the key's description could be read.
/// </summary>
public sealed record YouTubeChapterRead(IReadOnlyList<YouTubeChapter> Chapters, bool Read)
{
    public static YouTubeChapterRead Unread { get; } = new([], false);
}

/// <summary>
/// A video's chapters (2026-12-07, feature idea #52), from the watch page without a key: first the player bar's markers in
/// <c>ytInitialData</c> (<c>DESCRIPTION_CHAPTERS</c>, the creator's, then <c>AUTO_CHAPTERS</c>, YouTube's own; each a
/// <c>chapterRenderer</c> with its title and <c>timeRangeStartMillis</c>, checked live that day), else the description in
/// <c>ytInitialPlayerResponse</c> read by YouTube's own rule (<see cref="ParseDescription"/>). Pure; pinned.
/// </summary>
public static partial class YouTubeChapters
{
    /// <summary>YouTube's rule: at least three chapters.</summary>
    public const int MinChapters = 3;

    /// <summary>YouTube's rule: each at least ten seconds long.</summary>
    public const double MinSeconds = 10;

    /// <summary>The watch page for <paramref name="videoId"/>, in English. Pinned.</summary>
    public static Uri WatchUrl(string videoId) => new("https://www.youtube.com/watch?v=" + Uri.EscapeDataString(videoId) + "&hl=en");

    /// <summary>
    /// A watch page's chapters: the markers first, then the description; an empty list when it has neither; null when the page didn't read
    /// (no <c>ytInitialData</c> and no <c>ytInitialPlayerResponse</c>).
    /// </summary>
    public static IReadOnlyList<YouTubeChapter>? ParseWatchPage(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        using var data = YouTubePage.InitialJson(html, "ytInitialData");
        using var player = YouTubePage.InitialJson(html, "ytInitialPlayerResponse");
        if (data is null && player is null)
        {
            return null;
        }

        if (data is not null && Markers(data.RootElement) is { Count: > 0 } marked)
        {
            return marked;
        }

        return player is not null && YouTubePage.TryPath(player.RootElement, out var description, "videoDetails", "shortDescription")
            && description.ValueKind == JsonValueKind.String
            ? ParseDescription(description.GetString())
            : [];
    }

    // The player bar's chapters: the creator's (DESCRIPTION_CHAPTERS) before YouTube's own (AUTO_CHAPTERS).
    private static IReadOnlyList<YouTubeChapter> Markers(JsonElement root)
    {
        var maps = new List<JsonElement>();
        Find(root, "markersMap", maps, 0);
        foreach (string key in new[] { "DESCRIPTION_CHAPTERS", "AUTO_CHAPTERS" })
        {
            foreach (var map in maps.Where(m => m.ValueKind == JsonValueKind.Array))
            {
                foreach (var entry in map.EnumerateArray())
                {
                    if (YouTubePage.Text(entry, "key") != key || !YouTubePage.TryPath(entry, out var chapters, "value", "chapters") || chapters.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    // 2026-12-08, review fix #55: every step checks its kind first (TryPath walks only objects, the start must be a
                    // number), so a malformed marker is passed over instead of throwing and losing the description's fallback.
                    var read = new List<YouTubeChapter>();
                    foreach (var chapter in chapters.EnumerateArray())
                    {
                        if (YouTubePage.TryPath(chapter, out var renderer, "chapterRenderer") && YouTubePage.TryPath(renderer, out var start, "timeRangeStartMillis")
                            && start.ValueKind == JsonValueKind.Number && start.TryGetDouble(out double ms) && YouTubePage.Runs(renderer, "title") is { Length: > 0 } title)
                        {
                            read.Add(new YouTubeChapter(read.Count + 1, ms / 1000, title.Trim()));
                        }
                    }

                    if (read.Count > 0)
                    {
                        return read;
                    }
                }
            }
        }

        return [];

        static void Find(JsonElement e, string name, List<JsonElement> found, int depth)
        {
            if (depth > 40)
            {
                return;
            }

            if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject())
                {
                    if (p.NameEquals(name))
                    {
                        found.Add(p.Value);
                    }
                    else
                    {
                        Find(p.Value, name, found, depth + 1);
                    }
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var v in e.EnumerateArray())
                {
                    Find(v, name, found, depth + 1);
                }
            }
        }
    }

    /// <summary>
    /// A description's chapters by YouTube's rule: a time at a line's start (after any decoration, <c>⌨️ (0:00) Intro</c>) or at its end
    /// (<c>Intro - 0:00</c>), the rest of the line the title, cut of separators. The run from the first 0:00 while each rises ten seconds or
    /// more (a stray time before it or after it is passed over), kept only when it holds three or more; otherwise none. Pure; pinned.
    /// </summary>
    public static IReadOnlyList<YouTubeChapter> ParseDescription(string? text)
    {
        var found = new List<(double Start, string Title)>();
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = raw.Trim();
            var match = LeadingTime().Match(line);
            if (!match.Success)
            {
                match = TrailingTime().Match(line);
            }

            if (match.Success && YouTubeIds.ParseTime(match.Groups["t"].Value) is { } start && Title(match.Groups["title"].Value) is { Length: > 0 } title)
            {
                found.Add((start, title));
            }
        }

        // 2026-12-08, review fix #31: a stray time elsewhere in the description (a "Premieres 19:00" above the list, a credit's
        // "Track – 2:45" below it) no longer throws the whole list away. The chapters are the run that starts at the first 0:00,
        // kept while each rises by MinSeconds or more and ended at the first that doesn't; the three-or-more rule holds on that run.
        int first = found.FindIndex(f => f.Start == 0);
        if (first < 0)
        {
            return [];
        }

        var run = new List<(double Start, string Title)> { found[first] };
        for (int i = first + 1; i < found.Count && found[i].Start - run[^1].Start >= MinSeconds; i++)
        {
            run.Add(found[i]);
        }

        return run.Count < MinChapters ? [] : run.Select((f, i) => new YouTubeChapter(i + 1, f.Start, f.Title)).ToList();
    }

    // A title cut of the separators around it, and of a bracket left open before a trailing "(12:30)" (the greedy title keeps it).
    private static string Title(string text) => text.Trim().TrimEnd('(', '[').Trim().Trim('-', '–', '—', '|', ':', '•', '·', ' ', '\t').Trim();

    /// <summary>Where <paramref name="chapter"/> ends: the next one's start, the last at <paramref name="duration"/> (0 when unknown).</summary>
    public static double EndOf(IReadOnlyList<YouTubeChapter> chapters, YouTubeChapter chapter, double duration)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        ArgumentNullException.ThrowIfNull(chapter);
        return chapter.Number < chapters.Count ? chapters[chapter.Number].Start : duration;
    }

    /// <summary>The chapter <paramref name="position"/> is in; null before the first or with none.</summary>
    public static YouTubeChapter? At(IReadOnlyList<YouTubeChapter> chapters, double position)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        return chapters.LastOrDefault(c => c.Start <= position + 0.5);
    }

    /// <summary>
    /// The chapter <paramref name="text"/> names: a number (1-based), else a title matching it whole (ignoring case), else one that starts
    /// with it, else one that contains it. <c>Several</c> lists the matches when more than one is left at the step that found any.
    /// </summary>
    public static (YouTubeChapter? Chapter, IReadOnlyList<YouTubeChapter> Several) Find(IReadOnlyList<YouTubeChapter> chapters, string text)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        text = (text ?? "").Trim();
        if (text.Length == 0)
        {
            return (null, []);
        }

        // 2026-12-08, review fix #14: a number picks a chapter only when one has that number; any other number ("1984") falls
        // through to the title rules, so a chapter named by digits can still be picked.
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= chapters.Count)
        {
            return (chapters[number - 1], []);
        }

        foreach (var keep in new Func<YouTubeChapter, bool>[]
        {
            c => c.Title.Equals(text, StringComparison.OrdinalIgnoreCase),
            c => c.Title.StartsWith(text, StringComparison.OrdinalIgnoreCase),
            c => c.Title.Contains(text, StringComparison.OrdinalIgnoreCase),
        })
        {
            var matches = chapters.Where(keep).ToList();
            if (matches.Count == 1)
            {
                return (matches[0], []);
            }

            if (matches.Count > 1)
            {
                return (null, matches);
            }
        }

        return (null, []);
    }

    [GeneratedRegex(@"^[^\p{L}\p{N}]*?[(\[]?(?<t>(?:\d{1,2}:)?\d{1,2}:\d{2})[)\]]?(?:\s+|\s*[-–—|:•·]\s*)(?<title>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingTime();

    // 2026-12-08, review fix #1: the greedy title once ate the time's first digit ("Part two - 12:30" read as "Part two - 1" at 2:30);
    // the lookbehind keeps a digit or colon from standing right before the time, so the time is always read whole.
    [GeneratedRegex(@"^(?<title>.*\S)\s*(?:[-–—|:•·]\s*)?[(\[]?(?<![\d:])(?<t>(?:\d{1,2}:)?\d{1,2}:\d{2})[)\]]?$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingTime();
}

/// <summary>
/// The screen's chapter reads (2026-12-07, feature idea #52), one book per screen shared by the tools, <c>/youtube chapters</c> and the Web
/// UI's Video tab: keyed by video id, one read in flight per id with its own 8 s budget (<see cref="YouTubeDataApi.LookupTimeout"/>), never the
/// caller's token, so a caller that gives up leaves it running for the next. A list found is kept for the run; none, or a failure, is read
/// again after <see cref="RetryAfter"/>. The watch page first; when it fails and a key is set, the description from <c>videos.list</c> (one
/// unit, <see cref="YouTubeDataApi.DescriptionAsync"/>), read by the same rule.
/// </summary>
public sealed class YouTubeChapterBook
{
    /// <summary>How long none, or a failure, is remembered before the next ask reads again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    private const string Category = "YouTube";
    private readonly YouTubePage _page;
    private readonly Func<string?> _key;
    private readonly Func<string, string, CancellationToken, Task<string?>>? _description;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (Task<YouTubeChapterRead> Read, DateTimeOffset Started)> _reads = new(StringComparer.Ordinal);

    /// <param name="key">The YouTube key at each read (null or empty for none).</param>
    /// <param name="description">The key's fallback: a video's description by id and key; null for none (tests, headless).</param>
    public YouTubeChapterBook(YouTubePage page, Func<string?> key, Func<string, string, CancellationToken, Task<string?>>? description = null, TimeProvider? time = null)
    {
        _page = page ?? throw new ArgumentNullException(nameof(page));
        _key = key ?? throw new ArgumentNullException(nameof(key));
        _description = description;
        _time = time ?? TimeProvider.System;
    }

    /// <summary><paramref name="videoId"/>'s chapters: the cached read, the one in flight, or a new one. Waits for it unless <paramref name="cancellationToken"/> fires.</summary>
    public Task<YouTubeChapterRead> ReadAsync(string videoId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);
        Task<YouTubeChapterRead> read;
        lock (_gate)
        {
            if (!_reads.TryGetValue(videoId, out var known) || Stale(known.Read, known.Started))
            {
                known = (Task.Run(() => FetchAsync(videoId)), _time.GetUtcNow());
                _reads[videoId] = known;
            }

            read = known.Read;
        }

        return read.WaitAsync(cancellationToken);
    }

    /// <summary><paramref name="videoId"/>'s finished read, without asking; null while none is cached or one is still in flight.</summary>
    public YouTubeChapterRead? Cached(string videoId)
    {
        lock (_gate)
        {
            return _reads.TryGetValue(videoId, out var known) && known.Read.IsCompletedSuccessfully && !Stale(known.Read, known.Started) ? known.Read.Result : null;
        }
    }

    // A finished read with no chapters (none, or a failure) is read again once RetryAfter has passed; a list is kept for the run.
    private bool Stale(Task<YouTubeChapterRead> read, DateTimeOffset started) =>
        read.IsCompleted && (!read.IsCompletedSuccessfully || read.Result.Chapters.Count == 0) && _time.GetUtcNow() - started >= RetryAfter;

    // 2026-12-08, review fix #2 + #55: the page read gets no token of ours, only its own LookupTimeout (GetAsync's budget), so a timeout
    // comes back as YouTubeFailure.Timeout instead of a cancellation that faulted the cached read and threw out of youtube_status;
    // the description fallback has a budget of its own, not what the page left; and anything else thrown (a page or answer shaped
    // in a way nobody foresaw) reads as unread, never a faulted task cached for RetryAfter.
    private async Task<YouTubeChapterRead> FetchAsync(string videoId)
    {
        try
        {
            var (body, failure) = await _page.GetAsync(YouTubeChapters.WatchUrl(videoId), CancellationToken.None, YouTubeDataApi.LookupTimeout).ConfigureAwait(false);
            if (failure is null && YouTubeChapters.ParseWatchPage(body!) is { } found)
            {
                DiagnosticLog.Info(Category, $"chapters of {videoId}: {found.Count.ToString(CultureInfo.InvariantCulture)} from the watch page.");
                return new YouTubeChapterRead(found, true);
            }

            string why = failure is null ? "the page didn't read" : $"{failure.Failure} {failure.Detail}";
            if (_description is not null && _key() is { Length: > 0 } key)
            {
                try
                {
                    using var budget = new CancellationTokenSource(YouTubeDataApi.LookupTimeout);
                    if (await _description(videoId, key, budget.Token).ConfigureAwait(false) is { } description)
                    {
                        var parsed = YouTubeChapters.ParseDescription(description);
                        DiagnosticLog.Info(Category, $"chapters of {videoId}: watch page {why}; {parsed.Count.ToString(CultureInfo.InvariantCulture)} from videos.list's description.");
                        return new YouTubeChapterRead(parsed, true);
                    }
                }
                catch (OperationCanceledException)
                {
                    // the budget spent: unread, below
                }
            }

            DiagnosticLog.Info(Category, $"chapters of {videoId}: watch page {why}; not read.");
            return YouTubeChapterRead.Unread;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Info(Category, $"chapters of {videoId}: not read ({ex.GetType().Name}: {ex.Message}).");
            return YouTubeChapterRead.Unread;
        }
    }
}
