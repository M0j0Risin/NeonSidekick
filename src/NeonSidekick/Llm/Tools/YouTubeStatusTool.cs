using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Viewer;
using NeonSidekick.YouTube;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>youtube_status()</c> (2026-10-05, the YouTube plan): what the video window last reported — the video, its state, where it is
/// and how long it runs, the volume — or that none is open. It reads the window's snapshot and never waits on the window. Since
/// 2026-10-16 (<c>YouTube › Open links in</c>) the player may be the Web UI's Video tab, and a video sent to a browser is named as such
/// (<see cref="YouTubeText.StatusOrHandoff"/>), since nothing can be read from one. Since 2026-12-07 (feature idea #52) a YouTube video's
/// chapters follow: the one playing and the list (<see cref="YouTubeText.ChapterStatus"/>), the first call for a video waiting for the
/// read up to its budget and saying <see cref="YouTubeText.ChaptersUnread"/> past it.
/// </summary>
public sealed class YouTubeStatusTool : AIFunction
{
    public const string ToolName = "youtube_status";

    private static readonly JsonElement Schema = ToolSchema.Parse("{ \"type\": \"object\", \"properties\": {} }");

    private readonly IVideoPlayer _player;
    private readonly Func<VideoHandoff?>? _handoff;
    private readonly Func<YouTubeOpenLinksInKind>? _target;
    private readonly Func<string?>? _videoPointer;
    private readonly Func<string, CancellationToken, Task<YouTubeChapterRead>>? _chapters;
    private readonly TimeSpan _chaptersWait;

    /// <summary>
    /// The most the status waits for a video's chapters (2026-12-08, review #27: a slow watch page held the whole answer for up to its timeout):
    /// past it the status says <see cref="YouTubeText.ChaptersUnread"/>, and the read goes on for the next call.
    /// </summary>
    public static readonly TimeSpan ChaptersWait = TimeSpan.FromSeconds(3);

    /// <param name="handoff">The video last sent to a browser (the router's <see cref="RoutedVideoPlayer.LastHandoff"/>); null for none.</param>
    /// <param name="target">Where a play goes now, for the description; null is the video window.</param>
    /// <param name="videoPointer"><c>video_control</c>'s name when it is offered this turn (2026-11-12), for the file-open answer; null names none.</param>
    /// <param name="chapters">A video's chapters by id (the screen's <see cref="YouTubeChapterBook.ReadAsync"/>, 2026-12-07); null for none.</param>
    /// <param name="chaptersWait">How long the status waits on a chapters read (<see cref="ChaptersWait"/> by default; the tests' shorter).</param>
    public YouTubeStatusTool(IVideoPlayer player, Func<VideoHandoff?>? handoff = null, Func<YouTubeOpenLinksInKind>? target = null, Func<string?>? videoPointer = null,
        Func<string, CancellationToken, Task<YouTubeChapterRead>>? chapters = null, TimeSpan? chaptersWait = null)
    {
        _videoPointer = videoPointer;
        _chapters = chapters;
        _chaptersWait = chaptersWait ?? ChaptersWait;
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _handoff = handoff;
        _target = target;
    }

    public override string Name => ToolName;

    /// <summary>Follows <c>YouTube › Open links in</c> (2026-10-16); the window's is the text before it, byte for byte. Pinned.</summary>
    public override string Description => DescriptionFor(_target?.Invoke() ?? YouTubeOpenLinksInKind.YouTubeWindow);

    /// <summary>The description where a play goes to <paramref name="target"/>.</summary>
    public static string DescriptionFor(YouTubeOpenLinksInKind target) => target switch
    {
        YouTubeOpenLinksInKind.WebUiWindow =>
            "Says what the Web UI's Video tab is playing: the video and channel, playing or paused, the position and length, the volume, and its chapters, or that it waits for the tab to open. " + Use,
        YouTubeOpenLinksInKind.BrowserWindow or YouTubeOpenLinksInKind.DefaultBrowser =>
            "Says what the app's own video players are playing; a video opened in a browser can't be seen, so it only says where that one went. " + Use,
        _ => "Says what the video window is playing: the video and channel, playing or paused, the position and length, the volume, and its chapters. " + Use,
    };

    private const string Use = "Use it before answering a question about the video, or to see whether a video started.";

    public override JsonElement JsonSchema => Schema;

    /// <summary>
    /// The status, or (2026-11-12) with a video file open, video_control's pointer: a file is not this tool's. A YouTube video with a length
    /// gets its chapters after it (2026-12-07); a live one (no length) and one waiting for its tab, none.
    /// </summary>
    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (_player.FileSnapshot() is { } file)
        {
            return VideoText.FileIsOpen(file.FileName, _videoPointer?.Invoke());
        }

        var snapshot = _player.Snapshot;
        string status = YouTubeText.StatusOrHandoff(snapshot, _handoff?.Invoke());
        if (_chapters is not null && snapshot is { VideoId: { } id, Duration: > 0, Held: null, State: not VideoState.Failed })
        {
            // 2026-12-08, review fix #76: the chapter playing is judged at the position after the read (it may take seconds), from a
            // fresh snapshot; a video that changed meanwhile gets no chapters, never the old one's.
            YouTubeChapterRead read;
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                wait.CancelAfter(_chaptersWait);
                try
                {
                    read = await _chapters(id, wait.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    return UntrustedText.WithNote(status + "\n" + YouTubeText.ChaptersUnread);   // the wait's own end, not the caller's
                }
            }

            if (_player.Snapshot is { VideoId: { } still } fresh && still == id
                && YouTubeText.ChapterStatus(read, fresh.Position, fresh.Duration, fenced: true) is { Length: > 0 } part)
            {
                status += "\n" + part;
            }
        }

        return UntrustedText.WithNote(status);
    }
}
