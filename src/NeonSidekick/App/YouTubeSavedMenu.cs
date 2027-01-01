using NeonSidekick.Llm.Tools;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.YouTube;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// <c>/youtube list</c> (2026-10-07, the user's ask): the profile's saved videos on a <see cref="MenuPane"/> page in the order they
/// were saved, each row <see cref="YouTubeText.SavedPaneRow"/>'s in uniform columns (2026-10-08, the user's ask; a watched one dim) under
/// the count (<see cref="YouTubeText.SavedCaption"/>).
/// Enter or a double-click plays the highlighted one in the video window — where it was left (<see cref="YouTubeLibrary.ResumeAt"/>,
/// through the play the screen hands in) — the pane kept open with the player's answer on its status line.
/// <see cref="YouTubeText.RemoveButton"/> (a click, or <see cref="YouTubeText.RemoveKey"/>; back later on 2026-10-08, the user's
/// ask) takes the highlighted one off after a yes/no (the last one gone closed the pane until 2027-01-01); the <see cref="QueueMenu.ClearAllButton"/> (a click, or <see cref="QueueMenu.ClearAllKey"/>; 2026-10-08, the user's call: it was the
/// highlighted video's remove, and one at a time is <c>/youtube unsave</c>'s) takes every saved video off the list after a yes/no (the
/// cursor on No), the whole list whatever the filter shows, and closes the pane with <see cref="YouTubeText.Cleared"/> on the
/// transcript — <c>/queue</c>'s clear all. The <see cref="ProcessMenu"/> shape, the list read again after every act. Without the pane
/// the screen prints the rows instead (<c>ChatScreen.ShowSavedVideosAsync</c>). The order is the user's since 2026-10-13 (the user's
/// ask, with the Browser window's saved links): <see cref="MenuPage.Moves"/> while nothing is typed — Shift/Alt+↑↓ a place,
/// Shift/Alt+Home/End to the top or bottom, silently (<see cref="YouTubeLibrary.Move"/>) — and Delete is the remove's key too. A change made
/// elsewhere while it is open (later on 2026-10-16: the Web UI's Video tab plays, moves, removes, saves) redraws it within a second, the
/// <see cref="ShoppingMenu"/>'s watch, the cursor following its video.
///
/// <para>Since 2027-01-01 (the user's four gaps): <see cref="YouTubeText.AddButton"/> takes a link, an id or words on the input row (the screen's
/// add, which may open its search picker over this pane), <see cref="YouTubeText.WatchedButton"/> and <see cref="YouTubeText.RewindButton"/>
/// change where the row stands (<see cref="YouTubeMarks"/>), and every missing length is looked up while the list is open, the watch drawing each as
/// it lands. The empty list keeps the pane, to add one.</para>
/// </summary>
internal sealed class YouTubeSavedMenu
{
    /// <summary>The page's buttons: add, watched and rewind (2027-01-01), then remove and clear all, the queue pane's (2026-10-08; the skills' version list's pair).</summary>
    public static readonly IReadOnlyList<MenuButton> Buttons =
    [
        new(YouTubeText.AddButton, YouTubeText.AddKey),
        new(YouTubeText.WatchedButton, YouTubeText.WatchedKey),
        new(YouTubeText.RewindButton, YouTubeText.RewindKey),
        new(YouTubeText.RemoveButton, YouTubeText.RemoveKey),
        new(QueueMenu.ClearAllButton, QueueMenu.ClearAllKey) { NamedKey = ConsoleKey.Delete, NamedModifiers = ConsoleModifiers.Shift },   // Shift+Del clears too (2026-11-29, the user's pick)
    ];

    private const int AddOne = 0;
    private const int Watched = 1;
    private const int Rewind = 2;
    private const int RemoveSelected = 3;
    private const int ClearAll = 4;

    private readonly Func<YouTubeLibrary> _library;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly Func<YouTubeSaved, CancellationToken, Task<string>>? _play;
    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider? _time;
    private readonly Adding? _adding;
    private readonly Func<VideoSnapshot?>? _open;
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task>? _lengths;

    /// <summary>
    /// How the add button saves (2027-01-01): the input row it is typed on (null: it says so), the video playing that Enter alone would save, as a
    /// sentence names it (null for none, or one saved already), and the add itself, which answers on the pane's status line.
    /// </summary>
    public sealed record Adding(InputLine? Input, Func<string?> Playing, Func<string, CancellationToken, Task> Add);

    /// <summary>How often an open list looks for a change made elsewhere (later on 2026-10-16), <see cref="ShoppingMenu.WatchEvery"/>'s.</summary>
    public static readonly TimeSpan WatchEvery = ShoppingMenu.WatchEvery;

    /// <param name="library">The loaded profile's saved videos, read when the pane opens and after every act.</param>
    /// <param name="transcript">Where the lines outside the pane go.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="play">What Enter hands a video to: the screen's play, answering as youtube_play does; null with no video window (Enter then says so).</param>
    /// <param name="zone">The zone the footer's dates are shown in.</param>
    /// <param name="time">The clock the open list is re-read on (later on 2026-10-16); null watches nothing.</param>
    /// <param name="adding">The add button's hands (2027-01-01); null: it says it can't.</param>
    /// <param name="open">What the player has open, whose place no mark changes; null for no player.</param>
    /// <param name="lengths">The lookup of these videos' lengths into the library, never throwing but on a cancel; null looks nothing up.</param>
    public YouTubeSavedMenu(Func<YouTubeLibrary> library, INoticeSink transcript, MenuPane pane, Func<YouTubeSaved, CancellationToken, Task<string>>? play, TimeZoneInfo? zone = null, TimeProvider? time = null,
        Adding? adding = null, Func<VideoSnapshot?>? open = null, Func<IReadOnlyList<string>, CancellationToken, Task>? lengths = null)
    {
        _adding = adding;
        _open = open;
        _lengths = lengths;
        _time = time;
        _zone = zone ?? TimeZoneInfo.Local;
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _play = play;
    }

    /// <summary>A row: <see cref="YouTubeText.SavedPaneRow"/> in the columns given, escaped, dim once seen and done (<see cref="YouTubeText.Done"/>; since 2027-01-01 one being watched again is not).</summary>
    public static string RowMarkup(YouTubeSaved video, (int Title, int Channel) columns)
    {
        ArgumentNullException.ThrowIfNull(video);
        string row = YouTubeText.SavedPaneRow(video, columns.Title, columns.Channel);
        return YouTubeText.Done(video) ? Theme.DimMarkup(row) : Markup.Escape(row);
    }

    /// <summary>Shows the list until Esc, or a clear all; an empty one shows <see cref="YouTubeText.EmptyRow"/> and can still be added to (2027-01-01).</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        string? on = null;   // the video the cursor follows, by id
        int stood = 0;       // the place in the list it stood on, for when that video is gone
        string filter = "";
        var asked = new HashSet<string>(StringComparer.Ordinal);   // the lengths looked up in this visit
        var looking = new List<Task>();
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            while (true)
            {
                // The list again at every turn: a play fills in a title and moves a place, the model or the phone may save one meanwhile.
                var videos = _library().List();
                LookUpLengths(videos, asked, looking, closing.Token);
                bool empty = videos.Count == 0;

                // The rows under the filter and the cursor's footer (2026-10-07): indices into the list.
                var shown = Enumerable.Range(0, videos.Count).Where(i => YouTubeText.SavedMatches(filter, videos[i])).ToList();
                var columns = YouTubeText.SavedColumns(videos);
                List<string> rows = empty ? [Theme.DimMarkup(YouTubeText.EmptyRow)]
                    : shown.Count > 0 ? shown.Select(i => RowMarkup(videos[i], columns)).ToList() : [MenuFilter.NoMatchRow(filter)];

                // The same video wherever it went, or the row it stood on once it is gone.
                int found = on is null ? -1 : shown.FindIndex(i => videos[i].Id == on);
                int cursor = found >= 0 ? found : Math.Clamp(on is null ? 0 : shown.FindLastIndex(i => i <= stood), 0, rows.Count - 1);
                var page = new MenuPage(YouTubeText.SavedLabel, rows, MenuFilter.Hint(YouTubeText.SavedKeys, filter))
                {
                    Buttons = Buttons,
                    Filter = empty ? null : filter,
                    Placeholder = shown.Count == 0,
                    Caption = empty ? null : MenuFilter.CaptionOrNull(filter, shown.Count, videos.Count) ?? YouTubeText.SavedCaption(videos),
                    CaptionGap = true,   // a blank row apart from the title (2027-01-01, the user's ask)
                    Footer = (_, row) => row < shown.Count ? YouTubeText.SavedFooter(videos[shown[row]], _zone) : null,
                    Moves = !empty && filter.Length == 0,   // the order is the whole list's: no moves while a filter shows part of it
                    Removes = shown.Count > 0,     // Delete removes a filtered row too (2026-10-16, the user's ask)
                };
                MenuPick? picked;
                using (var stale = new CancellationTokenSource())
                {
                    var watching = Watch(ListKey(videos), stale, cancellationToken);
                    try
                    {
                        picked = await _pane.PickAsync(page, cursor, cancellationToken, stale: stale.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        await stale.CancelAsync().ConfigureAwait(false);
                        await watching.ConfigureAwait(false);
                    }
                }

                if (picked is not { } pick)
                {
                    return;
                }

                var video = pick.Row >= 0 && pick.Row < shown.Count ? videos[shown[pick.Row]] : null;
                if (video is not null)
                {
                    (on, stood) = (video.Id, shown[pick.Row]);
                }

                if (pick.Refresh)
                {
                    continue;   // changed elsewhere: drawn again
                }

                if (pick.Filter is { } typed)
                {
                    filter = typed;
                    on = null;   // the first row left
                    continue;
                }

                if (pick.Button == AddOne)
                {
                    if (await AddAsync(page, pick.Row, cancellationToken).ConfigureAwait(false) is { } added)
                    {
                        on = added.Id;
                        filter = YouTubeText.SavedMatches(filter, added) ? filter : "";   // a filter that would hide the new one goes
                    }
                }
                else if (pick.Button == ClearAll && !empty)
                {
                    // Clear all (2026-10-08): the whole list, asked about by its count; a yes closes the pane, so the line goes to the transcript.
                    if (await ConfirmAsync(YouTubeText.ClearPrompt(_library().List().Count), cancellationToken).ConfigureAwait(false))
                    {
                        Tell(YouTubeText.ClearAnswer(_library().Clear()));
                        return;
                    }

                    _pane.Notice(ChatScreen.KeptNotice);
                }
                else if (video is null)
                {
                    continue;   // the empty list's row, the no-match row
                }
                else if (pick.Move != 0)
                {
                    // A move (2026-10-13): silent, the row going with the cursor.
                    _library().Move(video.Id, pick.Move);
                }
                else if (pick.Button is Watched or Rewind)
                {
                    // From the row as it is now: the player may have moved its place since it was drawn.
                    var library = _library();
                    var now = library.Find(video.Id) ?? video;
                    Say(YouTubeMarks.Apply(library, _open?.Invoke(), now, pick.Button == Rewind ? YouTubeMark.Start : now.Watched ? YouTubeMark.Unwatched : YouTubeMark.Watched));
                }
                else if (pick.Button == RemoveSelected || pick.Remove)
                {
                    if (await ConfirmAsync(YouTubeText.RemovePrompt(video), cancellationToken).ConfigureAwait(false))
                    {
                        Say(YouTubeSaveTool.Remove(_library(), null, video.Id));
                    }
                    else
                    {
                        _pane.Notice(ChatScreen.KeptNotice);
                    }
                }
                else
                {
                    Say(_play is null ? "Error: " + YouTubeText.NoWindowHere : await _play(video, cancellationToken).ConfigureAwait(false));
                }
            }
        }
        finally
        {
            _pane.Close();
            await closing.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(looking).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private const string ErrorPrefix = "Error: ";

    // The lengths still missing and due, each asked about once a visit, in the background: the watch draws them as they land.
    private void LookUpLengths(IReadOnlyList<YouTubeSaved> videos, HashSet<string> asked, List<Task> looking, CancellationToken cancellationToken)
    {
        if (_lengths is not { } lookUp)
        {
            return;
        }

        var library = _library();
        var due = videos.Where(v => library.LengthDue(v) && asked.Add(v.Id)).Select(v => v.Id).ToList();
        if (due.Count > 0)
        {
            looking.Add(Task.Run(() => lookUp(due, cancellationToken), CancellationToken.None));
        }
    }

    // The add button: a line typed under the list, handed to the screen's add. The newest video saved by it, or null for none.
    private async Task<YouTubeSaved?> AddAsync(MenuPage page, int row, CancellationToken cancellationToken)
    {
        if (_adding is not { Input: { } input } adding)
        {
            _pane.Error(YouTubeText.AddNeedsInput);
            return null;
        }

        var typing = page with { Caption = YouTubeText.AddCaption(adding.Playing()), Hint = YouTubeText.AddKeys };
        if (await _pane.EditAsync(typing, Math.Max(0, row), input, "", allowEmpty: true, cancellationToken).ConfigureAwait(false) is not InputResult.Submitted { Text: var text })
        {
            return null;
        }

        var before = _library().List().Select(v => v.Id).ToHashSet(StringComparer.Ordinal);
        await adding.Add(text.Trim(), cancellationToken).ConfigureAwait(false);
        return _library().List().LastOrDefault(v => !before.Contains(v.Id));
    }

    /// <summary>
    /// What the open list shows, as a key: each video's id, title and place, in order; another means it changed elsewhere. A playlist's entry
    /// (2026-11-08) is in its place already: any entry but the first of a list never played reads "entry n".
    /// </summary>
    private static string ListKey(IReadOnlyList<YouTubeSaved> videos) =>
        string.Join("\n", videos.Select(v => v.Id + "|" + v.Title + "|" + YouTubeText.Place(v)));

    /// <summary>
    /// Re-reads the list every <see cref="WatchEvery"/> while a pick waits, and ends it (the page's <c>stale</c> token) when its key differs from
    /// <paramref name="drawn"/>; nothing without a clock. Ends quietly with the pick.
    /// </summary>
    private async Task Watch(string drawn, CancellationTokenSource stale, CancellationToken cancellationToken)
    {
        if (_time is null)
        {
            return;
        }

        try
        {
            using var both = CancellationTokenSource.CreateLinkedTokenSource(stale.Token, cancellationToken);
            while (true)
            {
                await Task.Delay(WatchEvery, _time, both.Token).ConfigureAwait(false);
                if (!string.Equals(ListKey(_library().List()), drawn, StringComparison.Ordinal))
                {
                    await stale.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The pick ended, or the change was found.
        }
    }

    /// <summary>An answer on the transcript, for one the pane closes after: an error as one, anything else a notice.</summary>
    private void Tell(string result)
    {
        if (result.StartsWith(ErrorPrefix, StringComparison.Ordinal))
        {
            _transcript.Error(result[ErrorPrefix.Length..]);
        }
        else
        {
            _transcript.Notice(result);
        }
    }

    /// <summary>An answer on the pane's status line: an error as one, anything else a notice.</summary>
    private void Say(string result)
    {
        if (result.StartsWith(ErrorPrefix, StringComparison.Ordinal))
        {
            _pane.Error(result[ErrorPrefix.Length..]);
        }
        else
        {
            _pane.Notice(result);
        }
    }

    /// <summary>The yes/no page kept under the list (<see cref="SettingsMenu.ConfirmAsync"/>'s rows, keys and hotkeys, the cursor on No): true for Enter on Yes alone.</summary>
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }
}
