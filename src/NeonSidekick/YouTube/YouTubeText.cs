using System.Globalization;
using NeonSidekick.Viewer;

namespace NeonSidekick.YouTube;

/// <summary>
/// The YouTube tools' and <c>/youtube</c>'s words (2026-10-05, the YouTube plan): why a search found nothing, where a key comes
/// from, and how a hit reads. The video window's own (its title, no runtime) are <c>VideoText</c>'s. Pinned where a test says so.
/// </summary>
public static class YouTubeText
{
    /// <summary>The quota a search costs and the day's allowance, as the key's help says it.</summary>
    public const string QuotaNote = "a search costs 100 of the project's 10,000 units a day, about 100 searches";

    /// <summary>Where a key comes from: the steps, short enough for a tool result and the menu row's description.</summary>
    public const string KeySteps = "in the Google Cloud Console (console.cloud.google.com), create a project, enable YouTube Data API v3 under APIs & Services › Library, then create an API key under Credentials and restrict it to that API";

    /// <summary>
    /// No key set: the listing was not asked. Since 2026-12-07 (the keyless search) only a playlist's listing needs the key, so the
    /// sentence says so; searching and playing need none.
    /// </summary>
    public const string NoKey = "Error: listing a playlist's videos needs a YouTube Data API key, and none is set. The user can add one as YouTube › API key on /tools › Apps › YouTube (or NEONSIDEKICK_YOUTUBE_API_KEY): " + KeySteps + ". Searching, and playing a video or playlist by its id or link, need no key.";

    /// <summary>
    /// The note leading a search's answer when the key was refused and the page was read (2026-12-07): never a broken key hidden. Pinned.
    /// </summary>
    public static string KeyRefusedNote(YouTubeFailure failure) => "The YouTube key was refused (" + failure switch
    {
        YouTubeFailure.Quota => "quota used up",
        YouTubeFailure.KeyInvalid => "not valid or expired",
        YouTubeFailure.NotEnabled => "YouTube Data API v3 isn't enabled on its project",
        YouTubeFailure.KeyRestricted => "its restrictions refuse this app",
        _ => "refused",
    } + "); this search read YouTube's page.";

    /// <summary>A saved order the page can't sort by (2026-12-07): the search sorted by relevance, said first. Pinned.</summary>
    public static string SavedOrderNote(string order) => "Sorted by relevance: sorting by " + order + " needs the YouTube API key.";

    /// <summary>
    /// A language set (saved or asked for) on a search that read the page (2026-12-08, review fix #10): the page is always read in English,
    /// so it isn't applied, and the note says so rather than leaving it quietly dropped. Pinned.
    /// </summary>
    public static string LanguageNotAppliedNote(string language) => "Language " + language + " not applied: it needs the YouTube API key.";

    /// <summary>
    /// Safe search off with no key (2026-12-08, review #16): the results page filters as YouTube does by default, so turning it off needs the
    /// key, and the note says so rather than leaving it quietly applied. Pinned.
    /// </summary>
    public const string SafeSearchNotAppliedNote = "Safe search none not applied: it needs the YouTube API key.";

    /// <summary>An asked-for order the page can't sort by, with no key (2026-12-07). Pinned.</summary>
    public static string OrderNeedsKey(string order) => "sorting by " + order + " needs the YouTube API key; leave the order out, or use relevance or views";

    /// <summary>Strict safe search with no key (2026-12-07): never searched unfiltered. Pinned.</summary>
    public const string StrictNeedsKey = "strict safe search needs the YouTube API key";

    /// <summary>The page didn't read (2026-12-07, <see cref="YouTubeFailure.PageChanged"/>). Pinned.</summary>
    public const string PageChanged = "Error: YouTube's page didn't read as expected; a YouTube API key makes search dependable.";

    /// <summary>An answer led by the search's <see cref="YouTubeSearchOutcome.Note"/> on its own line (2026-12-07), or the answer alone.</summary>
    public static string WithNote(string note, string answer) => string.IsNullOrEmpty(note) ? answer : note + "\n" + answer;

    /// <summary>youtube_search with nothing to look for.</summary>
    public const string EmptyQuery = "Error: \"query\" is empty; say what to look for.";

    /// <summary>youtube_search's <c>max</c> out of the setting's own range (2026-10-06: here, from the bounds, rather than inline as "1 to 20").</summary>
    public static readonly string BadMax =
        "Error: \"max\" must be " + Settings.AppSettingsData.MinYouTubeSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " to " +
        Settings.AppSettingsData.MaxYouTubeSearchMaxResults.ToString(CultureInfo.InvariantCulture) + ".";

    /// <summary>The spinner's label while <c>/youtube</c> searches.</summary>
    public const string Searching = "Searching YouTube…";

    /// <summary>A failed search as one sentence for the model or the chat.</summary>
    public static string Failure(YouTubeFailure failure, string detail) => failure switch
    {
        YouTubeFailure.NoKey => NoKey,
        YouTubeFailure.Quota => "Error: the YouTube API key's daily quota is used up (" + QuotaNote + "); it resets at midnight Pacific time.",
        YouTubeFailure.KeyInvalid => "Error: YouTube refused the API key as not valid or expired (" + detail + "). The user can set a new one as YouTube › API key on /tools › Apps › YouTube.",
        YouTubeFailure.NotEnabled => "Error: YouTube Data API v3 is not enabled on the API key's Google Cloud project (" + detail + "). The user can enable it under APIs & Services › Library in the Google Cloud Console.",
        YouTubeFailure.KeyRestricted => "Error: the API key's restrictions refuse this app (" + detail + "). In the Google Cloud Console its application restrictions should be None, and its API restrictions YouTube Data API v3.",
        YouTubeFailure.Refused => detail.Length > 0 ? detail : "Error: the network mode keeps the internet, and YouTube with it, off limits.",
        YouTubeFailure.Timeout => "Error: YouTube did not answer within " + YouTubeDataApi.Timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " seconds; try again.",
        YouTubeFailure.BadFilter => "Error: YouTube refused the search's filters (" + (detail.Length > 0 ? detail : "no reason given") + ").",
        YouTubeFailure.NotFound => "Error: YouTube lists no such public playlist" + (detail.Length > 0 ? " (" + detail + ")" : "") + ": it may be private, removed, or a mix made for one viewer, which only plays. Playing it by its link may still work.",
        YouTubeFailure.PageChanged => PageChanged,
        YouTubeFailure.KeyOnly => "Error: " + (detail.Length > 0 ? detail : "that needs the YouTube API key") + ".",
        _ => "Error: the YouTube search failed (" + (detail.Length > 0 ? detail : "no reason given") + ").",
    };

    /// <summary>A length as a player shows it: <c>3:07</c>, <c>1:02:03</c>; <c>live</c> for a broadcast, empty when unknown.</summary>
    public static string Length(YouTubeHit hit) => hit.Live switch
    {
        YouTubeLive.Live => "live",
        YouTubeLive.Upcoming => "upcoming",
        _ => hit.Duration is { } d ? YouTubeIds.FormatTime(d.TotalSeconds) : "",
    };

    /// <summary>A view count the short way: <c>950</c>, <c>12K</c>, <c>3.4M</c>, <c>1.2B</c>; empty when hidden.</summary>
    public static string Views(long? views) => views switch
    {
        null => "",
        < 1_000 => views.Value.ToString(CultureInfo.InvariantCulture),
        < 1_000_000 => Short(views.Value / 1_000d) + "K",
        < 1_000_000_000 => Short(views.Value / 1_000_000d) + "M",
        _ => Short(views.Value / 1_000_000_000d) + "B",
    };

    /// <summary>
    /// A search's answer: a header (the transcript's note) and a numbered line per hit, its id last for youtube_play: a video's
    /// <c>id</c>, a playlist's <c>playlist</c> and a channel's <c>channel</c> (2026-10-08, the other kinds).
    /// </summary>
    /// <remarks>The tool's answer is <paramref name="fenced"/> (2026-11-15, the web-tools plan's §3): each title and channel fenced in place.</remarks>
    public static string Results(string query, IReadOnlyList<YouTubeHit> hits, YouTubeKind kind = YouTubeKind.Video, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count == 0)
        {
            return $"YouTube: no {Noun(kind, 2)} for \"{query}\".";
        }

        var lines = new List<string> { $"YouTube: {hits.Count.ToString(CultureInfo.InvariantCulture)} {Noun(kind, hits.Count)} for \"{query}\":" };
        for (int i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            string facts = string.Join(" · ", Facts(hit, withId: true, fenced: fenced));
            lines.Add($"{(i + 1).ToString(CultureInfo.InvariantCulture)}. {Outside(hit.Title, fenced)}{(hit.Kind == YouTubeKind.Channel ? " · " : " — ")}{facts}");
        }

        return string.Join('\n', lines);
    }

    /// <summary><c>video</c>/<c>videos</c>, <c>playlist</c>/<c>playlists</c>, <c>channel</c>/<c>channels</c> (2026-10-08).</summary>
    public static string Noun(YouTubeKind kind, int count) => kind switch
    {
        YouTubeKind.Playlist => count == 1 ? "playlist" : "playlists",
        YouTubeKind.Channel => count == 1 ? "channel" : "channels",
        _ => count == 1 ? "video" : "videos",
    };

    // A hit's facts after its title: a video's channel, length, views and year; a playlist's channel, count and year; a channel's
    // subscribers and videos; then its id when asked for.
    private static IEnumerable<string> Facts(YouTubeHit hit, bool withId, bool withYear = true, bool fenced = false)
    {
        // An approximate year (2026-12-07, the keyless search: worked out from "4y ago") reads ~2022.
        string year = withYear && hit.Published is { } published ? (hit.PublishedApprox ? "~" : "") + published.Year.ToString(CultureInfo.InvariantCulture) : "";
        string count = hit.Count is { } n ? Views(n) + (n == 1 ? " video" : " videos") : "";
        var parts = hit.Kind switch
        {
            YouTubeKind.Playlist => [Outside(hit.Channel, fenced), count, year, withId ? "playlist " + hit.Id : ""],
            YouTubeKind.Channel => [Views(hit.Subscribers) is { Length: > 0 } subs ? subs + " subscribers" : "", count, withId ? "channel " + hit.Id : ""],
            _ => new[] { Outside(hit.Channel, fenced), Length(hit), Views(hit.Views) is { Length: > 0 } views ? views + " views" : "", year, withId ? "id " + hit.Id : "" },
        };
        return parts.Where(p => p.Length > 0);
    }

    /// <summary>A search filter's word not among <paramref name="words"/> (2026-10-08).</summary>
    public static string NotOneOf(string argument, string? text, IEnumerable<string> words) => $"Error: \"{argument}\" must be one of {string.Join(", ", words)}, not \"{text}\".";

    /// <summary>A <c>since</c> that is no word and no date (2026-10-08).</summary>
    public static string NotASince(string? text) => $"Error: \"since\" must be today, week, month, year or a date like 2026-01-31, not \"{text}\".";

    /// <summary>A region that is not two letters (2026-10-08).</summary>
    public static string NotARegion(string? text) => $"Error: \"region\" must be a two-letter country code like US or GB, not \"{text}\".";

    /// <summary>A language that is no language code (2026-10-08).</summary>
    public static string NotALanguage(string? text) => $"Error: \"language\" must be a language code like en, es or zh-Hans, not \"{text}\".";

    /// <summary>A video-only filter on a playlist or channel search (2026-10-08). Pinned.</summary>
    public const string VideoOnlyFilter = "Error: length, live and captions filter videos only; leave them out to search for playlists or channels.";

    /// <summary>A <c>/youtube search</c> switch it does not know (2026-10-08).</summary>
    public static string UnknownSwitch(string? text) => $"Unknown switch \"{text}\"; {SearchSwitchesNote}.";

    /// <summary>The search switches in a line, for the usage and the help (2026-10-08). Pinned.</summary>
    public const string SearchSwitchesNote = "/youtube search takes --playlists, --channels, --order <relevance|date|views|rating|title>, --length <short|medium|long>, --since <today|week|month|year|date>, --region <cc>, --lang <code>, --live, --captions and --safe <none|moderate|strict> before its words";

    /// <summary>No window open.</summary>
    public const string NoVideo = "No video is open; youtube_play opens one.";

    /// <summary>A mix asked for as a playlist (2026-10-09, the review): YouTube's embedded player cannot play one as a list. Pinned.</summary>
    public static string Mix(string? text) =>
        $"Error: \"{text}\" is a YouTube mix, made for one viewer as they watch; the embedded player cannot play it as a list. Play its video (the link's v=) or a playlist (PL…) instead.";

    /// <summary>A playlist named no way youtube_play reads (2026-10-08).</summary>
    public static string NotAPlaylist(string? text) => $"Error: \"{text}\" names no YouTube playlist: give its id (PL…), a link with list=, or a channel's id (UC…) or link for its uploads.";

    /// <summary>next, previous or entry with no playlist in the window (2026-10-08). Pinned.</summary>
    public const string NoPlaylist = "Error: the video window is not playing a playlist; youtube_play with a playlist starts one.";

    /// <summary>An entry number out of the playlist (2026-10-08).</summary>
    public static string NotAnEntry(string? text, int? count) =>
        $"Error: \"entry\" must be a number from 1{(count is { } n ? " to " + n.ToString(CultureInfo.InvariantCulture) : "")}, not \"{text}\".";

    /// <summary>youtube_playlist's <c>max</c> out of its range (2026-10-08).</summary>
    public static readonly string BadPlaylistMax = "Error: \"max\" must be 1 to " + YouTubeDataApi.MaxPlaylistEntries.ToString(CultureInfo.InvariantCulture) + ".";

    /// <summary>youtube_playlist with no playlist named and none playing (2026-10-08).</summary>
    public const string NoPlaylistNamed = "Error: name a playlist (its id or a link); none is playing to list.";

    /// <summary>
    /// youtube_playlist's answer (2026-10-08): the playlist, then a numbered line per entry — its place in the list, the number
    /// youtube_play's <c>entry</c> takes — a deleted or private one said so.
    /// </summary>
    /// <remarks>The tool's answer is <paramref name="fenced"/> (2026-11-15): the playlist's, each entry's title and channel fenced in place.</remarks>
    public static string PlaylistEntries(YouTubePlaylist playlist, IReadOnlyList<YouTubePlaylistEntry> entries, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentNullException.ThrowIfNull(entries);
        string by = playlist.Channel.Length > 0 ? " by " + Outside(playlist.Channel, fenced) : "";
        string shown = entries.Count < playlist.Count ? $", the first {entries.Count.ToString(CultureInfo.InvariantCulture)} listed" : "";
        var lines = new List<string> { $"Playlist {Named(playlist, fenced)}{by}: {playlist.Count.ToString(CultureInfo.InvariantCulture)} {Noun(YouTubeKind.Video, playlist.Count)}{shown}; youtube_play with playlist {playlist.Id} and an entry number plays from it:" };
        foreach (var entry in entries)
        {
            string number = (entry.Position + 1).ToString(CultureInfo.InvariantCulture);
            lines.Add(entry.Available
                ? $"{number}. {Outside(entry.Title, fenced)} — {Outside(entry.Channel, fenced)} · id {entry.VideoId}"
                : $"{number}. ({Outside(entry.Title.ToLowerInvariant(), fenced)}, which the player skips)");
        }

        return string.Join('\n', lines);
    }

    // A playlist in a sentence: its title in quotes (fenced for the model), or its id when YouTube named none (a channel's uploads).
    private static string Named(YouTubePlaylist playlist, bool fenced = false) =>
        playlist.Title.Length == 0 ? playlist.Id : $"\"{(fenced ? Llm.Tools.UntrustedText.Fenced(playlist.Title) : playlist.Title)}\"";

    /// <summary>
    /// YouTube's words (a title, a channel) as an answer shows them (2026-11-15, the web-tools plan's §3): fenced for the model, as written
    /// for the user; blank text stays blank, so a fallback around it is never fenced.
    /// </summary>
    private static string Outside(string? text, bool fenced) =>
        fenced ? Llm.Tools.UntrustedText.QuoteOr(text, text ?? "") : text ?? "";

    // ── Chapters (2026-12-07, feature idea #52) ─────────────────────────────

    /// <summary>The most chapters an answer lists; the rest are counted (<c>+n more</c>).</summary>
    public const int MaxChaptersListed = 30;

    /// <summary>The chapters couldn't be read in time (the watch page, and the key's description, failed or are still on the way). Pinned.</summary>
    public const string ChaptersUnread = "chapters: not read yet";

    /// <summary>A chapter asked for on a video without any. Pinned.</summary>
    public const string NoChapters = "Error: this video has no chapters.";

    /// <summary>A chapter asked for before its chapters could be read. Pinned.</summary>
    public const string ChaptersNotRead = "Error: the video's chapters couldn't be read yet; try again in a moment.";

    /// <summary>A chapter asked for with nothing open to read them from: no YouTube video playing. Pinned.</summary>
    public const string NoChaptersHere = "Error: chapters are a YouTube video's; none is playing.";

    /// <summary>
    /// A chapter move whose video changed while the chapters were read or picked (2026-12-08, review fixes #56 and #67): nothing sought,
    /// never the old video's chapter in the new one. Pinned.
    /// </summary>
    public const string ChapterVideoChanged = "Error: another video started while the chapters were read; nothing was moved. Ask again for this one's.";

    /// <summary>
    /// The chapter <paramref name="position"/> is in, as a status line: <c>chapter 3/12 · Setup (4:10–9:55)</c>; the last one's end the
    /// video's length. Empty before the first. The title fenced for the model.
    /// </summary>
    public static string ChapterNow(IReadOnlyList<YouTubeChapter> chapters, double position, double duration, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        if (YouTubeChapters.At(chapters, position) is not { } chapter)
        {
            return "";
        }

        return "chapter " + chapter.Number.ToString(CultureInfo.InvariantCulture) + "/" + chapters.Count.ToString(CultureInfo.InvariantCulture)
            + " · " + Outside(chapter.Title, fenced) + " (" + Span(chapters, chapter, duration) + ")";
    }

    /// <summary>
    /// The chapters as numbered lines (<c>3. 4:10 Setup</c>), at most <see cref="MaxChaptersListed"/> then <c>+n more</c>; the one
    /// <paramref name="position"/> is in marked <c>▸</c> when given.
    /// </summary>
    public static IReadOnlyList<string> ChapterLines(IReadOnlyList<YouTubeChapter> chapters, double? position = null, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        var current = position is { } at ? YouTubeChapters.At(chapters, at) : null;
        var lines = chapters.Take(MaxChaptersListed)
            .Select(c => (ReferenceEquals(c, current) ? "▸ " : "") + c.Number.ToString(CultureInfo.InvariantCulture) + ". " + YouTubeIds.FormatTime(c.Start) + " " + Outside(c.Title, fenced))
            .ToList();
        if (chapters.Count > MaxChaptersListed)
        {
            lines.Add("+" + (chapters.Count - MaxChaptersListed).ToString(CultureInfo.InvariantCulture) + " more");
        }

        return lines;
    }

    /// <summary>
    /// <c>youtube_status</c>'s chapter part (2026-12-07): the chapter playing and the list under <c>chapters:</c>; <see cref="ChaptersUnread"/>
    /// when they weren't read; empty for a video without any.
    /// </summary>
    public static string ChapterStatus(YouTubeChapterRead read, double position, double duration, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (!read.Read)
        {
            return ChaptersUnread;
        }

        if (read.Chapters.Count == 0)
        {
            return "";
        }

        var lines = new List<string>();
        if (ChapterNow(read.Chapters, position, duration, fenced) is { Length: > 0 } now)
        {
            lines.Add(now);
        }

        lines.Add("chapters:");
        lines.AddRange(ChapterLines(read.Chapters, null, fenced));
        return string.Join('\n', lines);
    }

    /// <summary>A chapter's span: <c>4:10–9:55</c>, its end the next one's start or the video's length.</summary>
    public static string Span(IReadOnlyList<YouTubeChapter> chapters, YouTubeChapter chapter, double duration)
    {
        double end = YouTubeChapters.EndOf(chapters, chapter, duration);
        return YouTubeIds.FormatTime(chapter.Start) + (end > chapter.Start ? "–" + YouTubeIds.FormatTime(end) : "");
    }

    /// <summary>A chapter asked for by a number or name none has (2026-12-07): what there is, listed. Pinned.</summary>
    public static string NotAChapter(string text, IReadOnlyList<YouTubeChapter> chapters, bool fenced = false) =>
        "Error: no chapter is \"" + text + "\". The chapters: " + string.Join(", ", chapters.Take(MaxChaptersListed).Select(c => c.Number.ToString(CultureInfo.InvariantCulture) + ". " + Outside(c.Title, fenced)))
        + (chapters.Count > MaxChaptersListed ? ", +" + (chapters.Count - MaxChaptersListed).ToString(CultureInfo.InvariantCulture) + " more" : "") + ".";

    /// <summary>A name that matches several chapters (2026-12-07): they're listed, to say which. Pinned.</summary>
    public static string SeveralChapters(string text, IReadOnlyList<YouTubeChapter> matches, bool fenced = false) =>
        "Error: \"" + text + "\" matches several chapters: " + string.Join(", ", matches.Select(c => c.Number.ToString(CultureInfo.InvariantCulture) + ". " + Outside(c.Title, fenced))) + "; say which by its number.";

    /// <summary>The spinner's words while a video's chapters are read (2026-12-07).</summary>
    public const string ReadingChapters = "Reading the video's chapters…";

    /// <summary>The chapters picker's hint row (2026-12-07). Pinned.</summary>
    public const string ChaptersPickKeys = "Enter = go to the chapter · Esc = back";

    /// <summary>The chapters picker's title (2026-12-07).</summary>
    public static string ChaptersPickTitle(string title) => "Chapters · " + title;

    /// <summary>The picker's row for a chapter: its number, start and title.</summary>
    public static string ChapterRow(YouTubeChapter chapter) =>
        chapter.Number.ToString(CultureInfo.InvariantCulture) + ". " + YouTubeIds.FormatTime(chapter.Start) + "  " + chapter.Title;

    /// <summary>The picker's title over a playlist's entries (2026-10-08).</summary>
    public static string PlaylistPickTitle(YouTubePlaylist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        return $"YouTube playlist: {Named(playlist)} ({playlist.Count.ToString(CultureInfo.InvariantCulture)} {Noun(YouTubeKind.Video, playlist.Count)})";
    }

    /// <summary>
    /// A playlist's entries as the picker's rows (2026-10-08; in columns 2026-10-09, the search picker's way): the entry's number
    /// right-aligned, its title and channel; a deleted or private one in brackets. Pinned.
    /// </summary>
    public static IReadOnlyList<string> PlaylistPickRows(IReadOnlyList<YouTubePlaylistEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return Table(entries.Select(entry => new Column[]
        {
            new((entry.Position + 1).ToString(CultureInfo.InvariantCulture) + ".", 0, Right: true),
            new(entry.Available ? entry.Title : "(" + entry.Title.ToLowerInvariant() + ")", SavedTitleWidth),
            new(entry.Available ? entry.Channel : "", SavedChannelWidth),
        }).ToList());
    }

    /// <summary>The footer under the playlist's picker for <paramref name="entry"/> (2026-10-08): the whole title, then its place and id.</summary>
    public static UI.MenuFooter PlaylistPickFooter(YouTubePlaylist playlist, YouTubePlaylistEntry entry)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentNullException.ThrowIfNull(entry);
        string place = $"entry {(entry.Position + 1).ToString(CultureInfo.InvariantCulture)} of {playlist.Count.ToString(CultureInfo.InvariantCulture)}";
        return new UI.MenuFooter(entry.Title, string.Join(" · ", new[] { entry.Channel, place, "id " + entry.VideoId }.Where(p => p.Length > 0)));
    }

    /// <summary>The spinner's label while <c>/youtube playlist</c> reads a playlist (2026-10-08).</summary>
    public const string ReadingPlaylist = "Reading the playlist from YouTube…";

    /// <summary><c>/youtube playlist</c> with no key (2026-10-08): the user's own sentence.</summary>
    public const string NoKeyForPlaylist = "Listing a playlist's videos needs a YouTube Data API key: add one as YouTube › API key on /tools › Apps › YouTube. Playing it needs none: /youtube play <playlist link>.";

    /// <summary>A video named no way youtube_play reads.</summary>
    public static string NotAVideo(string? text) => $"Error: \"{text}\" names no YouTube video: give its 11-character id or a youtube.com or youtu.be link.";

    /// <summary>A time youtube_play or youtube_control could not read.</summary>
    public static string NotATime(string argument, string? text) => $"Error: \"{argument}\" must be seconds or a time like 1:30, not \"{text}\".";

    /// <summary>A volume out of 0–100.</summary>
    public static string NotAVolume(string? text) => $"Error: \"value\" must be a volume from 0 to 100, not \"{text}\".";

    /// <summary>A command's unreadable time for the user (2026-11-13: <c>/video seek</c> hands its raw text to the tool, which names the command).</summary>
    public static string NotATimeForUser(string command, string? text) => $"Error: {command} <time> takes seconds or a time like 1:30, not \"{text}\".";

    /// <summary>A command's volume out of 0–100, for the user (<c>/video volume</c>).</summary>
    public static string NotAVolumeForUser(string command, string? text) => $"Error: {command} <0-100> takes a volume from 0 to 100, not \"{text}\".";

    /// <summary>An action youtube_control does not know.</summary>
    public static string NotAnAction(string? text, IEnumerable<string> actions) => $"Error: \"action\" must be one of {string.Join(", ", actions)}, not \"{text}\".";

    /// <summary>
    /// YouTube's <c>onError</c> for a video as a sentence: 2 a bad id, 100 not found, and 101/150 — which YouTube also gives a
    /// private, age-restricted, region-blocked or missing video (the Phase 0 spike: a made-up id gave 150) — not playable embedded.
    /// Each points at open_url for the watch page; without <paramref name="wayOut"/> (2026-11-13: the Web UI's Home card, read on the phone)
    /// it is the cause alone, as a plain sentence.
    /// </summary>
    public static string Refused(string? id, int code, bool wayOut = true)
    {
        string watch = id is { Length: > 0 } ? YouTubeIds.WatchUrl(id) : "the video's page";
        string what = code switch
        {
            2 => $"YouTube says \"{id}\" is not a valid video id",
            5 => $"the player could not play video {id} (an HTML5 player error)",
            100 => $"YouTube found no video {id} (it was removed or made private)",
            // 2026-10-16: only the Web UI's page sees these, YouTube getting no usable referrer from its address; the PC window's own https host never does.
            152 or 153 => $"YouTube will not play video {id} on the Web UI's page (error {code.ToString(CultureInfo.InvariantCulture)}: it got no usable referrer from the page's address)",
            _ => $"YouTube will not play video {id} in an embedded player: its uploader may have turned embedding off, or it is private, age-restricted or unavailable",
        };
        return wayOut ? $"Error: {what}. open_url can open {watch} in the browser instead." : Capitalized(what) + ".";
    }

    /// <summary>
    /// What the window reports, as one line: <c>Playing "Big Buck Bunny" (Blender) at 0:31 of 10:35, volume 25%, muted · video aqz-KE-bpKQ</c>;
    /// a refusal (<see cref="Refused"/>) or the window's failure as its sentence; <see cref="NoVideo"/> with none open.
    /// </summary>
    public static string Status(VideoSnapshot? snapshot, bool forUser = false)
    {
        if (snapshot is null)
        {
            return NoVideo;
        }

        // A video file's report (2026-11-12): its own words, so a file's error is never read as YouTube's code; /video's form for the user.
        if (snapshot.IsFile)
        {
            return VideoText.FileStatus(snapshot, forUser);
        }

        if (snapshot.State == VideoState.Failed)
        {
            return "Error: " + (snapshot.Failure ?? "the video window's browser could not start.");
        }

        if (snapshot.Error is { } code)
        {
            return Refused(snapshot.VideoId, code) + (snapshot.Skipping ? " The playlist moves on to the next entry." : "");
        }

        // A held video's state is Opening (2026-10-16): its own sentence first, so it never reads "Opening … in the video window".
        if (snapshot.Held is { } held)
        {
            return Held(snapshot, held);
        }

        if (snapshot.State == VideoState.Opening)
        {
            return snapshot.VideoId is null && snapshot.PlaylistId is { } opening
                ? $"Opening playlist {opening} in {PlaceName(snapshot.Place)}; youtube_status says when it plays."
                : $"Opening video {snapshot.VideoId} in {PlaceName(snapshot.Place)}; youtube_status says when it plays.";
        }

        // The model's form (2026-11-15, the web-tools plan's §3) fences the title inside the app's quotes, and the channel; the user's form
        // is bare.
        string title = string.IsNullOrWhiteSpace(snapshot.Title) ? "video " + snapshot.VideoId : $"\"{(forUser ? snapshot.Title : Llm.Tools.UntrustedText.Fenced(snapshot.Title))}\"";
        string author = string.IsNullOrWhiteSpace(snapshot.Author) ? "" : $" ({Outside(snapshot.Author, !forUser)})";
        string id = string.IsNullOrWhiteSpace(snapshot.Title) ? "" : $" · video {snapshot.VideoId}";
        return StateWord(snapshot.State, "Cued (press play to start)") + " " + title + author + WhereAndSound(snapshot) + id + InPlaylist(snapshot) + OnTheTab(snapshot);
    }

    /// <summary>
    /// A status line's first word (2026-11-13, shared with <c>VideoText.FileStatus</c>): <paramref name="cued"/> says the cued state, which
    /// YouTube calls cued and a file ready.
    /// </summary>
    internal static string StateWord(VideoState state, string cued) => state switch
    {
        VideoState.Playing => "Playing",
        VideoState.Paused => "Paused",
        VideoState.Buffering => "Buffering",
        VideoState.Ended => "Ended",
        VideoState.Cued => cued,
        _ => "Loaded, not started",
    };

    /// <summary>A status line's place and sound (2026-11-13, shared): <c> at 0:31 of 10:35, volume 25%, muted</c>.</summary>
    internal static string WhereAndSound(VideoSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string where = snapshot.Duration > 0
            ? $" at {YouTubeIds.FormatTime(snapshot.Position)} of {YouTubeIds.FormatTime(snapshot.Duration)}"
            : snapshot.Position > 0 ? $" at {YouTubeIds.FormatTime(snapshot.Position)}" : "";
        return where + $", volume {snapshot.Volume.ToString(CultureInfo.InvariantCulture)}%{(snapshot.Muted ? ", muted" : "")}";
    }

    /// <summary><paramref name="text"/> with its first letter in capitals (a clause made a sentence's start).</summary>
    public static string Capitalized(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// The Web UI's tab after a state line (2026-10-16): where it plays, and the tap a phone wants — to start a video its autoplay blocked
    /// (<see cref="VideoState.Unstarted"/>), or for sound when it could only start muted (<see cref="VideoSnapshot.NeedsTap"/>). Empty for the window.
    /// </summary>
    internal static string OnTheTab(VideoSnapshot snapshot) => snapshot.Place != VideoPlace.WebTab ? "" : snapshot switch
    {
        { State: VideoState.Unstarted } => " · in " + WebTabName + "; tap the video on the phone to start",
        { State: VideoState.Playing or VideoState.Buffering, NeedsTap: true } => " · in " + WebTabName + "; playing muted until the video is tapped",
        _ => " · in " + WebTabName,
    };

    /// <summary>The Web UI's tab as a sentence names it.</summary>
    public const string WebTabName = "the Web UI's Video tab";

    /// <summary>Where a place plays, in a sentence: <c>the video window</c>, or <see cref="WebTabName"/>.</summary>
    public static string PlaceName(VideoPlace place) => place == VideoPlace.WebTab ? WebTabName : "the video window";

    /// <summary>How long a video waits for a Video tab before it is dropped (2026-10-16).</summary>
    public static readonly TimeSpan HoldFor = TimeSpan.FromMinutes(10);

    /// <summary>
    /// A video waiting for a Video tab (2026-10-16): with an open page asked to switch to it, or with none that will see the ask, when it
    /// plays as one opens; or (later that day) with Video tabs open but none in view, when one comes into view.
    /// </summary>
    public static string Held(VideoSnapshot snapshot, VideoHold held)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(held);
        // A video file's own name (2026-11-12): its VideoId is null, and the wait is for the tab either way.
        string what = snapshot.FileName is { } file ? file : snapshot.VideoId is null && snapshot.PlaylistId is { } list ? "playlist " + list : "video " + snapshot.VideoId;
        return held.TabsHidden
            ? $"Waiting for a Video tab in view: {what} plays in {WebTabName} as soon as one comes into view (a Video tab is open but hidden, or the phone is locked); the open Web UI pages were asked to switch to it."
            : held.Nudged
            ? $"Waiting for a Video tab: {what} plays in {WebTabName} as soon as it opens; the open Web UI page was asked to switch to it."
            : $"Waiting for a Video tab: no Web UI page is open now, so {what} plays when the user opens {WebTabName} on their phone or browser (it waits up to {((int)HoldFor.TotalMinutes).ToString(CultureInfo.InvariantCulture)} minutes).";
    }

    /// <summary>
    /// The status with a browser in the picture (2026-10-16): <paramref name="handoff"/>'s line when the last video went to one, else
    /// <see cref="Status(VideoSnapshot?)"/>. Shared by youtube_status and <c>/youtube status</c>.
    /// </summary>
    public static string StatusOrHandoff(VideoSnapshot? snapshot, VideoHandoff? handoff, bool forUser = false) =>
        snapshot is null && handoff is not null ? HandedOffStatus(handoff, forUser) : Status(snapshot, forUser);

    /// <summary>A browser's name in a sentence: <c>the app's Browser window</c> or <c>the user's default browser</c>, <c>your</c> in <c>/youtube</c>'s own answers (<paramref name="forUser"/>, 2026-12-16).</summary>
    public static string BrowserName(YouTubeOpenLinksInKind to, bool forUser = false) =>
        to == YouTubeOpenLinksInKind.BrowserWindow ? "the app's Browser window" : forUser ? "your default browser" : "the user's default browser";

    // A hand-off's video or playlist, in a sentence.
    private static string What(VideoHandoff handoff) =>
        handoff.VideoId is null && handoff.PlaylistId is { } list ? "playlist " + list : "video " + handoff.VideoId;

    /// <summary>youtube_play's answer for a video sent to a browser (2026-10-16): opened there, out of the app's sight and control.</summary>
    public static string HandedOff(VideoHandoff handoff, bool forUser = false)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        return $"Opened {What(handoff)} in {BrowserName(handoff.To, forUser)} ({handoff.Url}); it plays there, where {(forUser ? "/youtube can't control it" : "youtube_status and youtube_control can't see or control it")}.";
    }

    /// <summary>youtube_status after a hand-off (2026-10-16): where the video went, and that no player of the app's own has one open.</summary>
    public static string HandedOffStatus(VideoHandoff handoff, bool forUser = false)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        return $"The last video, {What(handoff)}, went to {BrowserName(handoff.To, forUser)} ({handoff.Url}), which the app can't see into; no video is open in its own players.";
    }

    /// <summary>youtube_control after a hand-off (2026-10-16): nothing to drive.</summary>
    public static string HandedOffControl(VideoHandoff handoff, bool forUser = false)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        return $"Error: {What(handoff)} is in {BrowserName(handoff.To, forUser)}, which the app can't control; {(forUser ? "you" : "the user")} can pause or close it there.";
    }

    /// <summary>Why the Web UI can't take a play: it isn't serving (2026-11-13, a whole clause both families' notes share).</summary>
    public const string WebUiNotServing = "the Web UI isn't serving";

    /// <summary>Why the Web UI can't take a play: <i>WebUI › Video</i> is off, so there is no tab.</summary>
    public const string WebUiControlsOff = "WebUI › Video is off";

    /// <summary>A play's note when <c>webui-window</c> fell back to the window (2026-11-13: one sentence for both families, its noun theirs).</summary>
    public static string FellBackToWindow(string reason, string noun) => $"{Capitalized(reason)}, so the {noun} plays in the video window instead. ";

    /// <summary>The note before a play's answer when <c>webui-window</c> fell back to the window (2026-10-16): the Web UI isn't serving.</summary>
    public static readonly string WebUiOffFellBack = FellBackToWindow(WebUiNotServing, "video");

    /// <summary>The note when <c>webui-window</c> fell back to the window because <i>WebUI › Video</i> is off (2026-10-16): there is no tab.</summary>
    public static readonly string WebUiControlsOffFellBack = FellBackToWindow(WebUiControlsOff, "video");

    /// <summary>The note when <c>browser-window</c> went to the default browser (2026-10-16): the Browser window's reason.</summary>
    public static string BrowserFellBack(string reason) => $"The Browser window can't take it now ({reason}), so it went to the default browser. ";

    /// <summary>The note when there is no Browser window here at all (a Mac, 2026-10-16).</summary>
    public const string NoBrowserWindowHere = "there is no Browser window here";

    /// <summary><see cref="NoPlaylist"/> worded for <paramref name="place"/> (2026-10-16); the window's byte for byte.</summary>
    public static string NoPlaylistIn(VideoPlace place) => place == VideoPlace.WebTab
        ? "Error: " + WebTabName + " is not playing a playlist; youtube_play with a playlist starts one."
        : NoPlaylist;

    /// <summary><see cref="Closed"/> worded for <paramref name="place"/> (2026-10-16).</summary>
    public static string ClosedIn(VideoPlace place) => place == VideoPlace.WebTab ? "Closed the video in " + WebTabName + "." : Closed;

    /// <summary><see cref="ClosedMeanwhile"/> worded for <paramref name="place"/> (2026-10-16).</summary>
    public static string ClosedMeanwhileIn(VideoPlace place) => place == VideoPlace.WebTab ? "The video in " + WebTabName + " was closed." : ClosedMeanwhile;

    /// <summary>
    /// The spinner's words under <c>/youtube play</c> for where the play is going (2026-10-16): <see cref="WaitingForPlayer"/> for the window.
    /// </summary>
    public static string WaitingFor(YouTubeOpenLinksInKind target) => target switch
    {
        YouTubeOpenLinksInKind.WebUiWindow => "Waiting for the Web UI's Video tab…",
        YouTubeOpenLinksInKind.BrowserWindow => "Opening the video in the Browser window…",
        YouTubeOpenLinksInKind.DefaultBrowser => "Opening the video in the default browser…",
        _ => WaitingForPlayer,
    };

    /// <summary><see cref="StoppedWaiting"/> worded for what the player shows now (2026-10-16): a held video still waits; the tab plays on.</summary>
    public static string StoppedWaitingFor(VideoSnapshot? snapshot) => StoppedWaitingFor(snapshot, "video", "/youtube");

    /// <summary>
    /// <see cref="StoppedWaitingFor(VideoSnapshot?)"/> for either family (2026-11-13): its <paramref name="noun"/> and status
    /// <paramref name="command"/>; with <c>video</c> and <c>/youtube</c>, YouTube's words exactly.
    /// </summary>
    public static string StoppedWaitingFor(VideoSnapshot? snapshot, string noun, string command) => snapshot switch
    {
        { Held: not null } => $"(stopped waiting; the {noun} still waits for a Video tab: {command} status says so)",
        { Place: VideoPlace.WebTab } => $"(stopped waiting; the {noun} is still in {WebTabName}: {command} status says where it is)",
        _ => $"(stopped waiting; the video window is still open: {command} status says where it is)",
    };

    /// <summary>open_url's note before a YouTube link it passed on to the browser because YouTube refused it in the player (2026-10-16).</summary>
    public const string WontEmbedHere = "YouTube won't play it embedded here, so it goes to the browser instead. ";

    /// <summary>open_url's note before a YouTube link it passed on because no player could take it (2026-10-16).</summary>
    public static string CouldNotPlay(string reason) => $"The app's player couldn't take it ({reason.TrimEnd('.')}), so it goes to the browser instead. ";

    /// <summary>A player's close that failed (2026-10-16), for the log.</summary>
    public static string CloseFailedLogLine(VideoPlace place) => "Closing the video in " + PlaceName(place) + " failed.";

    /// <summary>
    /// Where a playlist's video stands in it (2026-10-08): <c> · entry 3 of 25 in playlist PL…</c>, <c> · in playlist PL…</c> before the
    /// player says; empty for one video.
    /// </summary>
    public static string InPlaylist(VideoSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.PlaylistId is not { } list)
        {
            return "";
        }

        string entry = snapshot.PlaylistEntry is { } at
            ? "entry " + (at + 1).ToString(CultureInfo.InvariantCulture) + (snapshot.PlaylistCount is { } count ? " of " + count.ToString(CultureInfo.InvariantCulture) : "") + " "
            : "";
        return $" · {entry}in playlist {list}";
    }

    /// <summary><c>/youtube</c>'s line in the help's list: a few words, lowercase.</summary>
    public const string HelpSummary = "search and play YouTube videos";

    /// <summary>A <c>/youtube</c> verb without what it needs.</summary>
    public const string CommandUsage = "/youtube [<words> | play <id|link> [<time>] | play <playlist|link> [<entry>] | next | previous | entry <n> | playlist [<id|link>] | pause | resume | seek <time> | chapters | chapter <n|name> | volume <0-100> | mute | unmute | close | status | save [<id|link>|playlist] | list [--clear] | unsave <n|id|link> | search [--switches] <words>]";

    // ── The saved videos (2026-10-07, the user's ask) ─────────────────────────

    /// <summary>The saved-videos pane's label. Pinned.</summary>
    public const string SavedLabel = "📺 Saved videos";

    /// <summary>
    /// The saved-videos pane's hint row (type to filter since 2026-10-07; <c>c = clear all</c> for <c>d = remove</c> on 2026-10-08, and
    /// later that day both, the user's ask; the move keys and a filter's Shift on 2026-10-13, the user's ask; add, watched and rewind on
    /// 2027-01-01, which fills the 119 cells). Pinned.
    /// </summary>
    public const string SavedKeys = "Enter = play · Shift+↑/↓ = move · Alt + a add · w watched · r rewind · d remove · c clear · " + UI.MenuFilter.TypeAndCloseKeys;

    /// <summary>The saved pane's add button (2027-01-01, the user's ask): a link, an id or words typed on the input row.</summary>
    public const string AddButton = "⊕ add";

    /// <summary>The key that is <see cref="AddButton"/>.</summary>
    public const char AddKey = 'a';

    /// <summary>The saved pane's watched button (2027-01-01, the user's ask): the highlighted row marked watched, or not watched when it was.</summary>
    public const string WatchedButton = "✓ watched";

    /// <summary>The key that is <see cref="WatchedButton"/>.</summary>
    public const char WatchedKey = 'w';

    /// <summary>The saved pane's rewind button (2027-01-01, the user's ask): the highlighted row's place back at the start.</summary>
    public const string RewindButton = "↺ rewind";

    /// <summary>The key that is <see cref="RewindButton"/>.</summary>
    public const char RewindKey = 'r';

    /// <summary>The empty pane's row (2027-01-01: the pane stays, to add one), worded as the prompts' and the links' are. Pinned.</summary>
    public const string EmptyRow = "No saved videos yet: Alt+A adds one.";

    /// <summary>The add where there is no input row to type on.</summary>
    public const string AddNeedsInput = "Typing a link needs the input row: /youtube save <id|link> adds one.";

    /// <summary>The add's hint row.</summary>
    public const string AddKeys = "Enter = add · Esc = back";

    /// <summary>The caption over the add's line: what each kind of text does, and Enter alone only while <paramref name="playing"/> names a video to save.</summary>
    public static string AddCaption(string? playing) =>
        "Paste a YouTube link or id to save it, or type words to search." + (playing is null ? "" : $" Enter alone saves the one playing, {playing}.");

    /// <summary>
    /// A list's remove button: the highlighted row taken off after a yes/no (the skills' version list's, the saved-videos pane's, which said
    /// <c>remove selected</c> from 2026-10-08 to 2026-12-20). ✕ since 2027-01-01, as <c>ProcessMenu.KillButton</c>'s.
    /// </summary>
    public const string RemoveButton = "✕ remove";

    /// <summary>The key that is <see cref="RemoveButton"/>.</summary>
    public const char RemoveKey = 'd';

    /// <summary>The search picker's title-row button: the highlighted hit saved without playing it. Pinned.</summary>
    public const string SaveButton = "+ save";

    /// <summary>The key that is <see cref="SaveButton"/>.</summary>
    public const char SaveKey = 's';

    /// <summary>The search picker's hint row: <c>SettingsMenu.PickKeys</c> with the save key. Pinned.</summary>
    public const string PickKeys = "Enter = play · s = save · Esc = back";

    /// <summary>The <c>/youtube playlist</c> picker's second title-row button (2026-11-08, saved playlists): the whole playlist saved. Pinned.</summary>
    public const string SaveListButton = "+ save playlist";

    /// <summary>The key that is <see cref="SaveListButton"/>.</summary>
    public const char SaveListKey = 'l';

    /// <summary>The <c>/youtube playlist</c> picker's hint row (2026-11-08): <see cref="PickKeys"/> with both saves. Pinned.</summary>
    public const string PlaylistPickKeys = "Enter = play · s = save the video · l = save the playlist · Esc = back";

    /// <summary>The mark before a saved playlist's title (2026-11-08, U+25A4, one cell wide), in the pane, the lists and the Web UI. Pinned.</summary>
    public const string PlaylistMark = "▤";

    /// <summary>No saved videos to show.</summary>
    public const string NoneSaved = "No saved videos yet: /youtube save keeps the one playing, /youtube save <id|link> any other video or playlist.";

    /// <summary>The model's answer with nothing saved.</summary>
    public const string NoneSavedForModel = "No saved YouTube videos; " + Llm.Tools.YouTubeSaveTool.ToolName + " adds one.";

    /// <summary><c>/youtube save</c>, or youtube_save's <c>current</c>, with no video in the window.</summary>
    public const string NothingToSave = "No video is open to save; give its id or a link.";

    /// <summary><c>/youtube save playlist</c>, or youtube_save's playlist <c>current</c>, with no playlist playing (2026-11-08).</summary>
    public const string NoPlaylistToSave = "No playlist is playing to save; give its id or a link.";

    /// <summary>The spinner's label while <c>/youtube save &lt;id|link&gt;</c> looks the video up (2026-10-07).</summary>
    public const string LookingUp = "Looking the video up on YouTube…";

    /// <summary>The spinner's label while <c>/youtube save</c> looks a playlist up (2026-11-08, the review).</summary>
    public const string LookingUpPlaylist = "Looking the playlist up on YouTube…";

    /// <summary>
    /// A save of the playlist playing before the player has said which entry it is on (2026-11-08, the review): saved then, it would pair
    /// one entry's number with another's video.
    /// </summary>
    public const string PlaylistNotReady = "The playlist hasn't said which entry it's on yet; try again in a moment.";

    /// <summary>youtube_save's add or remove with neither <c>video</c> nor <c>playlist</c> (2026-11-08, the review).</summary>
    public const string NameVideoOrPlaylist = "Error: give \"video\" or \"playlist\" (\"current\" for the one playing).";

    /// <summary>
    /// The search picker's <c>s</c>, or the playlist picker's <c>l</c>, on a list that can't be saved (2026-11-08, the review): a mix, or a
    /// list whose id the player can't play again by itself.
    /// </summary>
    public const string CannotSaveHit = "This one can't be saved: the player can't play it again from the saved list.";

    /// <summary>
    /// The spinner's label while <c>/youtube</c> waits for the player to start a video or playlist, or move through one (2026-10-09:
    /// the wait, up to <see cref="YouTubeWait.Play"/>, held the screen with nothing on it, found playing a channel the page never started).
    /// </summary>
    public const string WaitingForPlayer = "Waiting for the video window…";

    /// <summary>ESC or Ctrl+C under <see cref="WaitingForPlayer"/>: only the wait stops, the window carries on (2026-10-09).</summary>
    public const string StoppedWaiting = "(stopped waiting; the video window is still open: /youtube status says where it is)";

    /// <summary>The spinner's label while <c>/youtube list</c> looks up the titles still missing (2026-10-07).</summary>
    public const string LookingUpTitles = "Looking up the saved videos' titles…";

    /// <summary>The list could not be written (the log has why).</summary>
    public const string SaveFailed = "Could not write the saved videos (" + YouTubeLibrary.FileName + "); the log says why.";

    /// <summary>
    /// How a saved video is named in a sentence: its title in quotes once the player has told it, else its id. A playlist (2026-11-08)
    /// says so: <c>the playlist "Title"</c>, or <c>playlist PL…</c>.
    /// </summary>
    public static string Name(YouTubeSaved video, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(video);
        if (video.Playlist)
        {
            return video.Title is { Length: > 0 } listTitle ? "the playlist " + Quoted(listTitle, fenced) : "playlist " + video.Id;
        }

        return video.Title is { Length: > 0 } title ? Quoted(title, fenced) : "video " + video.Id;
    }

    // A title in a sentence, in the app's quotes, fenced inside them for the model (2026-11-15), so the user's unfenced view reads as it always has.
    private static string Quoted(string title, bool fenced) => $"\"{(fenced ? Llm.Tools.UntrustedText.Fenced(title) : title)}\"";

    // A name that leads a sentence: "video …" and "playlist …" capitalized.
    private static string Lead(string name) => name.Length > 0 && char.IsAsciiLetterLower(name[0]) ? char.ToUpperInvariant(name[0]) + name[1..] : name;

    /// <summary>
    /// Whether a saved row is seen and done (2027-01-01): watched, and not left partway since. The one rule for the pane's dim row, the Web UI's,
    /// and the word <see cref="Place"/> uses.
    /// </summary>
    public static bool Done(YouTubeSaved video)
    {
        ArgumentNullException.ThrowIfNull(video);
        return video is { Watched: true, Entry: 0, Position: <= 0 };
    }

    /// <summary>Whether a saved row reads <c>not played</c> (2027-01-01), the count line's third part.</summary>
    public static bool NotPlayed(YouTubeSaved video)
    {
        ArgumentNullException.ThrowIfNull(video);
        return video is { Watched: false, LastPlayed: null, Entry: 0, Position: <= 0 };
    }

    /// <summary>
    /// Where a saved video stands: <c>at 12:34 of 45:00</c>, <c>watched · 45:00</c>, <c>watching again · at …</c> for one watched and left
    /// partway since (2027-01-01: "watched · at …" contradicted itself), <c>not played · 45:00</c> (the user's wording, "not played yet"
    /// until then), or <c>from the start · 45:00</c> for one played before. The length once it is known.
    /// </summary>
    public static string Place(YouTubeSaved video)
    {
        ArgumentNullException.ThrowIfNull(video);
        if (video.Playlist)
        {
            return PlaylistPlace(video);
        }

        string at = video.Position <= 0 ? "" : At(video.Position, video.Duration);
        string length = video.Duration > 0 ? " · " + YouTubeIds.FormatTime(video.Duration) : "";
        if (Done(video))
        {
            return "watched" + length;
        }

        return video.Watched ? WatchingAgain + at
            : at.Length > 0 ? at
            : NotPlayed(video) ? "not played" + length
            : "from the start" + length;
    }

    private const string WatchingAgain = "watching again · ";

    /// <summary>
    /// Where a saved playlist stands (2026-11-08): <c>entry 4 of 24 · at 3:10 of 12:00</c> (no count before the player gives one),
    /// <c>watched · 24 videos</c> once its last entry ended, <c>watching again</c> before its entry when it was started again (2027-01-01), or
    /// <c>not played · 24 videos</c>. Watched is asked first: one marked watched before it ever played is not "not played".
    /// </summary>
    private static string PlaylistPlace(YouTubeSaved list)
    {
        if (Done(list) || NotPlayed(list))
        {
            return (list.Watched ? "watched" : "not played") + (list.Count > 0 ? $" · {list.Count.ToString(CultureInfo.InvariantCulture)} {Noun(YouTubeKind.Video, list.Count)}" : "");
        }

        var parts = new List<string>();
        parts.Add("entry " + (list.Entry + 1).ToString(CultureInfo.InvariantCulture) + (list.Count > 0 ? " of " + list.Count.ToString(CultureInfo.InvariantCulture) : ""));
        if (list.Position > 0)
        {
            parts.Add(At(list.Position, list.Duration));
        }

        return (list.Watched ? WatchingAgain : "") + string.Join(" · ", parts);
    }

    // "at 3:10 of 12:00", or "at 3:10" with no length known: a video's place and a playlist entry's alike (2026-11-08, one phrase).
    private static string At(double position, double duration) =>
        duration > 0 ? $"at {YouTubeIds.FormatTime(position)} of {YouTubeIds.FormatTime(duration)}" : $"at {YouTubeIds.FormatTime(position)}";

    /// <summary>A saved video as the pane's row and the printed list's: <c>Title — Channel · at 12:34 of 45:00</c>; a playlist's title after <see cref="PlaylistMark"/>.</summary>
    public static string SavedRow(YouTubeSaved video, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(video);
        return SavedTitle(video, fenced) + (video.Author is { Length: > 0 } author ? " — " + Outside(author, fenced) : "") + " · " + Place(video);
    }

    /// <summary>The saved pane's title column at most (2026-10-08): a longer title is cut with an ellipsis, the footer showing it whole. Pinned.</summary>
    public const int SavedTitleWidth = 56;

    /// <summary>The saved pane's channel column at most (2026-10-08), cut the same way.</summary>
    public const int SavedChannelWidth = 24;

    /// <summary>
    /// The saved pane's title and channel columns over <paramref name="videos"/> (2026-10-08, the user's ask: uniform columns): the
    /// widest of each in cells, capped at <see cref="SavedTitleWidth"/> and <see cref="SavedChannelWidth"/>. Taken over the whole list,
    /// so a filter typed leaves the columns where they are.
    /// </summary>
    public static (int Title, int Channel) SavedColumns(IReadOnlyList<YouTubeSaved> videos)
    {
        ArgumentNullException.ThrowIfNull(videos);
        int title = videos.Count == 0 ? 0 : videos.Max(v => UI.TextCells.Width(SavedTitle(v)));
        int channel = videos.Count == 0 ? 0 : videos.Max(v => UI.TextCells.Width(v.Author ?? ""));
        return (Math.Min(title, SavedTitleWidth), Math.Min(channel, SavedChannelWidth));
    }

    /// <summary>
    /// A saved video as the pane's row (2026-10-08, the user's ask: uniform columns; <see cref="SavedRow"/> until then, which the printed
    /// list keeps): the title and the channel each padded to its column of <see cref="SavedColumns"/> (cut with an ellipsis past it),
    /// then the place, two blanks between; no channel column when no video has one. Pinned.
    /// </summary>
    public static string SavedPaneRow(YouTubeSaved video, int titleWidth, int channelWidth)
    {
        ArgumentNullException.ThrowIfNull(video);
        string row = Cell(SavedTitle(video), titleWidth) + "  ";
        if (channelWidth > 0)
        {
            row += Cell(video.Author ?? "", channelWidth) + "  ";
        }

        return row + Place(video);
    }

    // A row's title: a playlist's after its mark (2026-11-08), and an untitled one's id said as what it is.
    private static string SavedTitle(YouTubeSaved video, bool fenced = false)
    {
        string title = video.Title is { } named ? Outside(named, fenced) : (video.Playlist ? "playlist " : "video ") + video.Id;
        return video.Playlist ? PlaylistMark + " " + title : title;
    }

    /// <summary><paramref name="text"/> in exactly <paramref name="width"/> cells: cut with an ellipsis, or padded with blanks.</summary>
    private static string Cell(string text, int width)
    {
        string fitted = UI.ScreenPane.Fit(text, width);
        return fitted + new string(' ', Math.Max(0, width - UI.TextCells.Width(fitted)));
    }

    /// <summary>
    /// The footer under the saved list for <paramref name="video"/> (2026-10-07, the user's ask: the place is the row's end, cut first):
    /// the whole title and channel, then <c>at 12:34 of 45:00 · saved 2026-10-07 · last played 2026-10-07 21:45 · id …</c>. Pinned.
    /// </summary>
    public static UI.MenuFooter SavedFooter(YouTubeSaved video, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(zone);
        string title = SavedTitle(video) + (video.Author is { Length: > 0 } author ? " — " + author : "");
        var facts = new List<string> { Place(video), "saved " + Sessions.SessionText.Moment(video.Added, zone) };
        if (video.LastPlayed is { } played)
        {
            facts.Add("last played " + Sessions.SessionText.Moment(played, zone));
        }

        facts.Add("id " + video.Id);
        return new UI.MenuFooter(title, string.Join(" · ", facts));
    }

    /// <summary>Whether <paramref name="video"/> stays under <paramref name="filter"/>: its title, channel or id holds it (2026-10-07).</summary>
    public static bool SavedMatches(string filter, YouTubeSaved video)
    {
        ArgumentNullException.ThrowIfNull(video);
        return UI.MenuFilter.Matches(filter, video.Title ?? "", (video.Author ?? "") + " " + video.Id);
    }

    /// <summary>
    /// The footer under a search's picker for <paramref name="hit"/> (2026-10-07): the whole title, then
    /// <c>Blender · 10:35 · 21M views · 2014 · id aqz-KE-bpKQ</c>. Pinned.
    /// </summary>
    public static UI.MenuFooter PickFooter(YouTubeHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        return new UI.MenuFooter(hit.Title, string.Join(" · ", Facts(hit, withId: true)));
    }

    /// <summary>
    /// The count over the pane's rows (2027-01-01, the user's pick: "12 saved videos and 1 playlist; each resumes where it was left." until then,
    /// which the title and the rows say already): <c>12 videos · 1 playlist · 6 not played</c>, a part that is zero left out. The last counts the
    /// rows that say so, playlists too. Pinned.
    /// </summary>
    public static string SavedCaption(IReadOnlyList<YouTubeSaved> videos)
    {
        ArgumentNullException.ThrowIfNull(videos);
        int playlists = videos.Count(v => v.Playlist), unplayed = videos.Count(NotPlayed);
        var parts = new List<string>();
        foreach (var (count, kind) in new[] { (videos.Count - playlists, YouTubeKind.Video), (playlists, YouTubeKind.Playlist) })
        {
            if (count > 0)
            {
                parts.Add(count.ToString(CultureInfo.InvariantCulture) + " " + Noun(kind, count));
            }
        }

        if (unplayed > 0)
        {
            parts.Add(unplayed.ToString(CultureInfo.InvariantCulture) + " not played");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The list printed without a pane has no title over it, so its first line names it (2027-01-01): <c>📺 Saved videos: 12 videos · …</c>.</summary>
    public static string SavedCaptionPrinted(IReadOnlyList<YouTubeSaved> videos) => SavedLabel + ": " + SavedCaption(videos);

    /// <summary>youtube_saved's answer: a numbered line per video, its id last for youtube_play.</summary>
    /// <remarks>The tool's answer is <paramref name="fenced"/> (2026-11-15): each title and channel fenced in place.</remarks>
    public static string SavedList(IReadOnlyList<YouTubeSaved> videos, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(videos);
        if (videos.Count == 0)
        {
            return NoneSavedForModel;
        }

        var lines = new List<string> { $"Saved YouTube videos ({videos.Count.ToString(CultureInfo.InvariantCulture)}); youtube_play resumes each where it was left:" };
        for (int i = 0; i < videos.Count; i++)
        {
            lines.Add($"{(i + 1).ToString(CultureInfo.InvariantCulture)}. {SavedRow(videos[i], fenced)} · {(videos[i].Playlist ? "playlist id" : "id")} {videos[i].Id}");
        }

        return string.Join('\n', lines);
    }

    /// <summary>A save done, or found done already.</summary>
    public static string Saved(YouTubeSaved video, YouTubeSaveOutcome outcome, bool fenced = false) => outcome switch
    {
        YouTubeSaveOutcome.AlreadySaved => $"{Lead(Name(video, fenced))} is saved already ({Place(video)}).",
        YouTubeSaveOutcome.Failed => "Error: " + SaveFailed,
        _ when video.Playlist => $"Saved {Name(video, fenced)}; it resumes at the entry and place it is left at.",
        _ => $"Saved {Name(video, fenced)}; it resumes where it is left.",
    };

    /// <summary>A mark done (2027-01-01), with the place <paramref name="before"/> had, since nothing asks first: <c>Rewound "…"; it was at 16:02.</c></summary>
    public static string Marked(YouTubeSaved before, YouTubeMark mark)
    {
        ArgumentNullException.ThrowIfNull(before);
        string at = before.Position > 0 ? YouTubeIds.FormatTime(before.Position) : "";
        string place = before.Playlist && (before.Entry > 0 || at.Length > 0)
            ? "entry " + (before.Entry + 1).ToString(CultureInfo.InvariantCulture) + (at.Length > 0 ? ", " + at : "")
            : at;
        string was = place.Length > 0 ? $"; it was at {place}." : ".";
        return mark switch
        {
            YouTubeMark.Watched => $"Marked {Name(before)} watched{was}",
            YouTubeMark.Unwatched => $"Marked {Name(before)} not watched.",
            _ when place.Length == 0 => $"{Lead(Name(before))} is at its start already.",
            _ => $"Rewound {Name(before)}{was}",
        };
    }

    /// <summary>A mark refused for the row the player saves by itself (2027-01-01, <see cref="YouTubeResume.Keeps"/>).</summary>
    public static string MarkWhilePlaying(YouTubeSaved video)
    {
        ArgumentNullException.ThrowIfNull(video);
        return $"Error: {Name(video)} is open in the player, which saves its place by itself; close the player first.";
    }

    /// <summary>A saved video taken off the list.</summary>
    public static string Unsaved(YouTubeSaved video, bool fenced = false) => $"Removed {Name(video, fenced)} from the saved videos.";

    /// <summary>The question before the pane's remove selected.</summary>
    public static string RemovePrompt(YouTubeSaved video) => $"📺 Remove {Name(video)} from the saved videos?";

    /// <summary>The question before the pane's clear all and <c>/youtube list --clear</c> (2026-10-08). Pinned.</summary>
    public static string ClearPrompt(int count) => count == 1
        ? "📺 Remove the one saved video? Where it was left goes with it."
        : $"📺 Remove all {Videos(count)}? Where each was left goes with them.";

    /// <summary>Every saved video taken off the list (2026-10-08). Pinned.</summary>
    public static string Cleared(int count) => $"Removed {Videos(count)}.";

    /// <summary>
    /// What a clear answers, from <see cref="YouTubeLibrary.Clear"/>'s count: <see cref="Cleared"/>, <see cref="NoneSaved"/> for none
    /// (another clear got there first), or the write's failure led by <c>Error: </c>.
    /// </summary>
    public static string ClearAnswer(int? cleared) => cleared switch
    {
        null => "Error: " + SaveFailed,
        0 => NoneSaved,
        _ => Cleared(cleared.Value),
    };

    private static string Videos(int count) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} saved video{(count == 1 ? "" : "s")}";

    /// <summary>What names no saved video.</summary>
    public static string NotSaved(string? text) => $"Error: \"{text}\" is no saved video or playlist: give its number in the saved list, its id or a link to it.";

    /// <summary>youtube_play's lead when a saved video picked up where it was left.</summary>
    public static string Resumed(double seconds) => $"Resumed the saved video at {YouTubeIds.FormatTime(seconds)}, a moment before where it was left. ";

    /// <summary>
    /// youtube_play's lead when a saved playlist picked up where it was left (2026-11-08): its entry (0-based here, 1-based said), and the
    /// place in that entry's video when there is one.
    /// </summary>
    public static string ResumedEntry(int entry, double seconds)
    {
        string at = "entry " + (entry + 1).ToString(CultureInfo.InvariantCulture);
        return seconds > 0
            ? $"Resumed the saved playlist at {at}, {YouTubeIds.FormatTime(seconds)} in, a moment before where it was left. "
            : $"Resumed the saved playlist at {at}. ";
    }

    /// <summary>youtube_save given both a video and a playlist (2026-11-08).</summary>
    public const string VideoOrPlaylist = "Error: give \"video\" or \"playlist\", not both.";

    /// <summary>youtube_save's <c>action</c> neither add nor remove.</summary>
    public static string NotASaveAction(string? text) => $"Error: \"action\" must be add or remove, not \"{text}\".";

    /// <summary>The picker's title over a search's hits.</summary>
    public static string PickTitle(string query) => $"YouTube: \"{query}\"";

    /// <summary>
    /// A search's hits as the picker's rows, in columns (2026-10-09, the user's ask: the saved list's uniform columns, 2026-10-08): a
    /// video's title, channel, length and views; a playlist's title, channel and count; a channel's name, subscribers and videos. The
    /// title and channel are cut at <see cref="SavedTitleWidth"/> and <see cref="SavedChannelWidth"/> (the footer has them whole), the
    /// numbers right-aligned; the year and the id are the footer's. Pinned.
    /// </summary>
    public static IReadOnlyList<string> PickRows(IReadOnlyList<YouTubeHit> hits)
    {
        ArgumentNullException.ThrowIfNull(hits);
        return Table(hits.Select(hit =>
        {
            string count = hit.Count is { } n ? Views(n) + (n == 1 ? " video" : " videos") : "";
            return hit.Kind switch
            {
                YouTubeKind.Playlist => new Column[] { new(hit.Title, SavedTitleWidth), new(hit.Channel, SavedChannelWidth), new(count, 0, Right: true) },
                YouTubeKind.Channel => [new(hit.Title, SavedTitleWidth), new(Views(hit.Subscribers) is { Length: > 0 } subs ? subs + " subscribers" : "", 0, Right: true), new(count, 0, Right: true)],
                _ => [new(hit.Title, SavedTitleWidth), new(hit.Channel, SavedChannelWidth), new(Length(hit), 0, Right: true), new(Views(hit.Views) is { Length: > 0 } views ? views + " views" : "", 0, Right: true)],
            };
        }).ToList());
    }

    // One cell of a picker's table: its text, its width at most (0 for none) and whether it sits right (a number).
    private readonly record struct Column(string Text, int Cap, bool Right = false);

    // Rows of cells as lines in columns: each column as wide as its widest cell (held to its cap, cut with an ellipsis past it), two
    // blanks between, an empty column left out, the line's end trimmed.
    private static List<string> Table(IReadOnlyList<Column[]> rows)
    {
        int count = rows.Count == 0 ? 0 : rows.Max(r => r.Length);
        var widths = new int[count];
        foreach (var row in rows)
        {
            for (int i = 0; i < row.Length; i++)
            {
                int width = UI.TextCells.Width(row[i].Text);
                widths[i] = Math.Max(widths[i], row[i].Cap > 0 ? Math.Min(width, row[i].Cap) : width);
            }
        }

        return rows.Select(row => string.Join("  ", row.Select((cell, i) => (cell, i)).Where(c => widths[c.i] > 0)
            .Select(c => c.cell.Right ? RightCell(c.cell.Text, widths[c.i]) : Cell(c.cell.Text, widths[c.i]))).TrimEnd()).ToList();
    }

    // Text in exactly width cells, padded on the left (a number's column).
    private static string RightCell(string text, int width)
    {
        string fitted = UI.ScreenPane.Fit(text, width);
        return new string(' ', Math.Max(0, width - UI.TextCells.Width(fitted))) + fitted;
    }

    /// <summary>Headless, and off Windows: every verb but a search wants the video window.</summary>
    public const string NeedsScreen = "/youtube plays videos in the app's video window, which a headless run has none of; /youtube <words> lists what a search finds.";

    /// <summary>No video window to play in (neither Windows nor a Mac; 2026-10-11, the user's ask: no longer "it needs Windows", since a Mac plays too). Pinned.</summary>
    public const string NoWindow = "There is no video window here (it needs Windows, or a Mac with macOS 14 or later); /youtube <words> still searches.";

    /// <summary>
    /// <see cref="NoWindow"/> on a Mac (2026-10-07: the window plays there too, but needs a desktop session and macOS 14 or later).
    /// </summary>
    public const string NoWindowMac = "There is no video window here (it needs a desktop session and macOS 14 or later); /youtube <words> still searches.";

    /// <summary>
    /// The error for this system (2026-10-11, the user's ask: the saved-videos pane said "it needs Windows" on a Mac too):
    /// <see cref="NoWindowMac"/> on a Mac, <see cref="NoWindow"/> elsewhere.
    /// </summary>
    public static string NoWindowHere => OperatingSystem.IsMacOS() ? NoWindowMac : NoWindow;

    /// <summary>The window closed.</summary>
    public const string Closed = "Closed the video window.";

    /// <summary>A command sent, the window gone before it could show it.</summary>
    public const string ClosedMeanwhile = "The video window was closed.";

    private static string Short(double value) =>
        (value < 10 ? Math.Floor(value * 10) / 10 : Math.Floor(value)).ToString("0.#", CultureInfo.InvariantCulture);
}
