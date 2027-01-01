using NeonSidekick.Viewer;

namespace NeonSidekick.YouTube;

/// <summary>What <see cref="YouTubeMarks.Apply"/> does to a saved row.</summary>
public enum YouTubeMark
{
    Watched,
    Unwatched,

    /// <summary>Its place back at the start, watched or not as it was.</summary>
    Start,
}

/// <summary>
/// A saved video or playlist marked watched or not watched, or sent back to its start (2027-01-01, the user's ask), for the saved pane and the
/// Web UI's Video tab alike. Nothing asks first, so the answer names the place it had. Refused for the one the player saves by itself
/// (<see cref="YouTubeResume.Keeps"/>).
/// </summary>
public static class YouTubeMarks
{
    /// <summary>The web page's words for the three, as <c>/api/youtube/saved/mark</c> takes them; null for any other.</summary>
    public static YouTubeMark? Parse(string? word) => word switch
    {
        "watched" => YouTubeMark.Watched,
        "unwatched" => YouTubeMark.Unwatched,
        "start" => YouTubeMark.Start,
        _ => null,
    };

    /// <summary><paramref name="row"/> of <paramref name="library"/> marked, with <paramref name="open"/> what the player has open; the answer as a sentence, <c>Error: </c> leading a refusal.</summary>
    public static string Apply(YouTubeLibrary library, VideoSnapshot? open, YouTubeSaved row, YouTubeMark mark)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(row);
        if (YouTubeResume.Keeps(open, row))
        {
            return YouTubeText.MarkWhilePlaying(row);
        }

        bool done = mark == YouTubeMark.Start ? library.Rewind(row.Id) : library.MarkWatched(row.Id, mark == YouTubeMark.Watched);
        return done ? YouTubeText.Marked(row, mark) : "Error: " + YouTubeText.SaveFailed;
    }
}
