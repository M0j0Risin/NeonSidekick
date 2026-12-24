using System.Collections.Concurrent;
using NeonSidekick.Diagnostics;
using NeonSidekick.Favorites;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

/// <summary>
/// The picture favorites at the screen (2026-11-29, the picture favorites plan): the profile's store, made again when a profile switch moves
/// its folder (<see cref="SavedPromptsNow"/>'s shape, gap review #10 U1), and <c>/favorites</c>: the pane, the list, add, attach, a set in the
/// viewer or thumbnails, random, and the acts of <c>ChatScreen.FavoritesSets.cs</c>.
/// </summary>
internal sealed partial class ChatScreen
{
    private PictureFavorites? _favorites;

    // The picks of /favorites' pane and a picture folder's (2026-12-19) made under a reply that need the idle line (an attach, a copy, a collage…), run by
    // TakeWindowWorkAsync.
    private readonly ConcurrentQueue<FavoritesPick> _favoritesDeferred = new();

    /// <summary>A favorites set's viewer (2026-11-29, phase 4b, <see cref="PictureWindow.OpenSet"/>); <c>Program</c> sets it, null where there is none.</summary>
    internal static Action<FavoriteSetOpen>? FavoritesViewer { get; set; }

    /// <summary>A favorites set's thumbnail browser (<see cref="ThumbsWindow.OpenSet"/>); null where there is none.</summary>
    internal static Action<FavoriteSetOpen>? FavoritesThumbs { get; set; }

    /// <summary>
    /// The thumbnail browser on one favorite's folder, held on it, the keyboard left in the pane (2026-12-19, <see cref="ThumbsWindow.Open(string, string?, bool)"/>;
    /// the viewer's is <see cref="FavoritesViewerQuietly"/>); null where there is none.
    /// </summary>
    internal static Action<string, string?>? FavoritesThumbsQuietly { get; set; }

    /// <summary>
    /// The viewer on one favorite, the keyboard left in the pane, a running slide show stopped (2026-12-20, the review series' #8,
    /// <see cref="PictureWindow.OpenPicked"/>: <c>_showShot</c>'s shots no longer stop one); null where there is none.
    /// </summary>
    internal static Action<string>? FavoritesViewerQuietly { get; set; }

    /// <summary>
    /// A picture shown in Explorer or Finder from the <c>/favorites</c> and picture panes (2026-12-20, <see cref="PictureMenu.ShowInFolderAsync"/>): why it
    /// could not, or null. Null where there is no desktop to show it on (a Mac over SSH).
    /// </summary>
    internal static Func<string, Task<string?>>? FavoritesReveal { get; set; }

    /// <summary>The windows' set closers (G30, <see cref="PictureWindow.CloseSet"/>); <c>Program</c> sets them, null where there are none.</summary>
    internal static Func<bool>? FavoritesCloseSets { get; set; }

    /// <summary>An open viewer moved to a set's picture quietly (review #35, <see cref="PictureWindow.MoveOpenSet"/>): a pick in the thumbnails on a set; null where there is none.</summary>
    internal static Action<FavoriteSetOpen>? FavoritesMoveSet { get; set; }

    /// <summary>
    /// The windows told a category was renamed (to the new name) or deleted (null) in the pane (review #41, <see cref="PictureWindow.SetRenamed"/>):
    /// a window showing that set follows it. Null where there are none.
    /// </summary>
    internal static Action<string, string?>? FavoritesSetRenamed { get; set; }

    // The pane's rename and merge: the pin takes the new name, and the windows showing the set follow it (review #41).
    private void FavoritesRenamed(string from, string to)
    {
        PinRenamed(from, to);
        TellSetRenamed(from, to);
    }

    private static void TellSetRenamed(string from, string? to)
    {
        try
        {
            FavoritesSetRenamed?.Invoke(from, to);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not tell the windows {from} changed: {ex.Message}");
        }
    }

    /// <summary>
    /// A profile switch (gap review G30, from <c>BindProfile</c>): the pin dropped (said), the windows showing a favorites set closed (the set was
    /// the last profile's), the store made again on next use.
    /// </summary>
    private void FavoritesForget()
    {
        ForgetPin(_transcript);
        try
        {
            FavoritesCloseSets?.Invoke();
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            Diagnostics.DiagnosticLog.Warn("Favorites", $"A favorites window could not be closed: {ex.Message}");
        }
    }

    /// <summary>The loaded profile's favorites: the one made for its directory, or a new one once a profile switch moved it.</summary>
    internal PictureFavorites FavoritesNow()
    {
        var favorites = _favorites;
        if (favorites is null || !string.Equals(favorites.ProfileDirectory, Path.TrimEndingDirectorySeparator(Path.GetFullPath(_settings.ProfileDirectory)), StringComparison.OrdinalIgnoreCase))
        {
            favorites = new PictureFavorites(_settings.ProfileDirectory, _time);
            _favorites = favorites;
        }

        return favorites;
    }

    /// <summary>The favorites as they stand; <see cref="FavoritesSnapshot.Unknown"/> (not sure: every delete keeps the file) when they can't be read.</summary>
    private FavoritesSnapshot FavoritesSnapshotNow()
    {
        try
        {
            return FavoritesNow().Snapshot();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Diagnostics.DiagnosticLog.Warn("Favorites", $"The favorites could not be read: {ex.Message}");
            return FavoritesSnapshot.Unknown;
        }
    }

    /// <summary>The completion after <c>/favorites </c>: the words, then the categories (read only when a word takes one).</summary>
    private IReadOnlyList<CompletionItem> FavoriteChoices(string argText) =>
        FavoritesCommand.Complete(argText, () => FavoritesSnapshotNow().Categories.Select(c => c.Name).ToList(),
            folders: prefix => [.. _files.Complete(prefix).Paths.Where(path => path.EndsWith('/'))]);   // copy's folders (2026-12-23, #30)

    /// <summary>
    /// <c>/favorites</c> (2026-11-29, the picture favorites plan's phase 4): every form of <see cref="FavoritesCommand"/>. <paramref name="onWatcher"/>:
    /// under a reply (the pane and the windows' forms only, gap review G27), where a pick that needs the idle line waits for it.
    /// </summary>
    private async Task HandleFavoritesAsync(string args, INoticeSink sink, CancellationToken cancellationToken, bool onWatcher = false)
    {
        var line = FavoritesCommand.Parse(args);
        if (line.Error is { } error)
        {
            sink.Error(error);
            return;
        }

        var snapshot = FavoritesSnapshotNow();
        if (line.Category is { } named && line.Verb is not (FavoritesVerb.Add or FavoritesVerb.Categories) && snapshot.Category(named) is null)
        {
            sink.Error(FavoritesText.NoSuchCategory(named, snapshot.Categories.Select(c => c.Name).ToList()));
            return;
        }

        switch (line.Verb)
        {
            case FavoritesVerb.Pane or FavoritesVerb.Categories when _pane.Enabled:
            {
                var menu = new FavoritesMenu(FavoritesNow, _menuPane, _input, findMissing: FindMissingFavoritesAsync, comfyOffered: ComfyInputOffered(), zone: _time.LocalTimeZone) { Renamed = FavoritesRenamed, Deleted = name => TellSetRenamed(name, null), Suggest = SuggestCategoriesAsync, WorkingFolder = () => _files.Root, Home = UserProfileFolder, Time = _time, Open = OpenFromFavoritesPane, Reveal = FavoritesReveal };
                if (await menu.ShowAsync(line.Category, line.Verb == FavoritesVerb.Categories, cancellationToken).ConfigureAwait(false) is { } pick)
                {
                    if (onWatcher)
                    {
                        _favoritesDeferred.Enqueue(pick);   // the idle line runs it (an attach goes on the line there, a copy writes then)
                        sink.Notice(FavoritesText.AfterTheReply);
                    }
                    else
                    {
                        await RunFavoritesPickAsync(pick, cancellationToken).ConfigureAwait(false);
                    }
                }

                return;
            }

            case FavoritesVerb.Categories:
                foreach (string row in FavoritesCommand.PrintedCategories(snapshot))
                {
                    sink.Notice(row);
                }

                return;
            case FavoritesVerb.Pane or FavoritesVerb.List:
            {
                // Review #75 (2026-11-29): whether each listed file is there is read on a pool task (an offline share would stall the screen).
                Func<string, bool>? exists = null;
                if (snapshot.Set(line.Category) is { Count: > 0 } listed)
                {
                    var (present, cancelled) = await ExistingFavoritesAsync(listed.Take(FavoritesCommand.MaxListed).ToList(), cancellationToken).ConfigureAwait(false);
                    if (cancelled || present is null)
                    {
                        return;
                    }

                    var there = present.Select(i => i.FullPath).ToHashSet(StringComparer.Ordinal);
                    exists = there.Contains;
                }

                foreach (string row in FavoritesCommand.Printed(snapshot, line.Category, exists))
                {
                    if (row.StartsWith("Error: ", StringComparison.Ordinal))
                    {
                        sink.Error(row["Error: ".Length..]);
                    }
                    else
                    {
                        sink.Notice(row);
                    }
                }

                return;
            }

            case FavoritesVerb.Add:
                AddFavorite(line, sink);
                return;
            case FavoritesVerb.Attach:
                await AttachSetAsync(FavoritesSet(line.Category), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Random:
                await AttachRandomFavoriteAsync(line.Category, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.View or FavoritesVerb.Thumbs or FavoritesVerb.Show:
                await OpenFavoritesSetAsync(line.Verb, line.Category, null, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Copy:
                await CopySetAsync(FavoritesSet(line.Category), one: false, line.Folder, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Splash:
                await SplashFavoritesAsync(line.Category, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Collage:
                await CollageSetAsync(FavoritesSet(line.Category), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Album:
                await AlbumSetAsync(FavoritesSet(line.Category), line.Album, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Pin:
                await PinSetAsync(FavoritesSet(line.Category), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesVerb.Unpin:
                UnpinFavorites(sink);
                return;
            case FavoritesVerb.Clear:
                await ClearFavoritesAsync(line.Category, sink, cancellationToken).ConfigureAwait(false);
                return;
        }
    }

    /// <summary>
    /// A pick of <c>/favorites</c>' pane or a picture folder's done, at the idle line. A window's acts never come here: they open over the pane
    /// (<see cref="OpenFromFavoritesPane"/>, <see cref="OpenFromPicturesPane"/>).
    /// </summary>
    private async Task RunFavoritesPickAsync(FavoritesPick pick, CancellationToken cancellationToken)
    {
        var sink = (INoticeSink)_transcript;
        switch (pick.Act)
        {
            case FavoritesAct.AttachSet:
                await AttachSetAsync(Set(), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.PinSet:
                await PinSetAsync(Set(), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.CollageSet:
                await CollageSetAsync(Set(), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.CopySet when pick.Into is { } into && !string.Equals(into, _files.Root, StringComparison.OrdinalIgnoreCase):
                // The yes was for the folder its question named (2026-12-19): one that waited for a reply isn't made in another.
                sink.Error(FavoritesText.CopyFolderChanged(ScreenPane.HomeTilde(into, UserProfileFolder)));
                return;
            case FavoritesAct.CopySet:
                await CopySetAsync(Set(), one: false, null, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.AlbumSet:
                await AlbumSetAsync(Set(), pick.Album, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.AttachOne when pick.Item is { } item:
                await AttachSetAsync(One(item), sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.CopyOne when pick.Item is { } item:
                await CopySetAsync(One(item), one: true, null, sink, cancellationToken).ConfigureAwait(false);
                return;
            case FavoritesAct.ComfyInput when pick.Item is { } item:
                await ComfyInputAsync(item.FullPath, item.Name, sink, cancellationToken).ConfigureAwait(false);
                return;
        }

        PictureSet Set() => pick.Set ?? FavoritesSet(pick.Category);
        PictureSet One(FavoriteItem item) => pick.Set ?? new PictureSet(null, null, [item]);
    }

    /// <summary>A category's pictures as they stand now, with its note; every favorite for null.</summary>
    private PictureSet FavoritesSet(string? category)
    {
        var snapshot = FavoritesSnapshotNow();
        var known = category is null ? null : snapshot.Category(category);
        return new PictureSet(category is null ? null : known?.Name ?? category, known?.Note, snapshot.Set(category) ?? []);
    }

    /// <summary>
    /// A window opened from the pane, which stays open with the keyboard in it (2026-12-19, the user's ask): a set's view, slide show or thumbnails,
    /// or one picture in either. Why it could not, for the pane to say, or null. Never <see cref="OpenFavoritesSetAsync"/>: its watch would read the pane's keys.
    /// </summary>
    private string? OpenFromFavoritesPane(FavoritesPick pick)
    {
        Action? open = pick.Act switch
        {
            FavoritesAct.ViewSet or FavoritesAct.ShowSet when FavoritesViewer is { } viewer => () => viewer(new FavoriteSetOpen(pick.Category, null, pick.Act == FavoritesAct.ShowSet, Quiet: true)),
            FavoritesAct.ThumbsSet when FavoritesThumbs is { } thumbs => () => thumbs(new FavoriteSetOpen(pick.Category, Quiet: true)),
            FavoritesAct.OpenViewer when FavoritesViewerQuietly is { } show && pick.Item is { } item => () => show(item.FullPath),
            FavoritesAct.OpenThumbs when FavoritesThumbsQuietly is { } thumbs && pick.Item is { } item => () => thumbs(Path.GetDirectoryName(item.FullPath)!, item.FullPath),
            _ => null,
        };
        if (open is null)
        {
            return FavoritesMenu.UnavailableFor(pick.Act);
        }

        try
        {
            open();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or PlatformNotSupportedException)
        {
            return FavoritesText.OpenFailed(ex.Message);
        }
    }

    // ── add ──

    /// <summary>
    /// <c>/favorites add [&lt;path&gt;|last] [&lt;category&gt;]</c> (gap review #8 W3, #13 O3): a relative path is the working folder's, a full one
    /// anywhere; <c>last</c> the transcript's newest picture with a lasting file (G23); neither, the strip's highlighted one, else as last.
    /// The category must exist (made in the pane, G34).
    /// </summary>
    private void AddFavorite(FavoritesCommandLine line, INoticeSink sink)
    {
        string? full;
        if (line.Path is { } typed)
        {
            try
            {
                full = Path.IsPathFullyQualified(typed) ? Path.GetFullPath(typed) : Path.GetFullPath(Path.Combine(_files.Root, typed));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                sink.Error(FavoritesText.Refusal(FavoriteOutcome.Missing, typed)!);
                return;
            }
        }
        else
        {
            string? skipped = null;
            full = line.Last ? null : StripPicturePath();
            full ??= NewestLastingPicture(out skipped);
            if (full is null)
            {
                sink.Error(skipped is null ? FavoritesText.NoPictureToAdd : FavoritesText.NewestIsTemporary(skipped));
                return;
            }
        }

        if (!PictureMenu.Markable(full))
        {
            sink.Error(FavoritesText.TemporaryCopy(Path.GetFileName(full)));
            return;
        }

        var store = FavoritesNow();
        string name = Path.GetFileName(full);
        if (line.Category is { } category)
        {
            if (store.Snapshot().Category(category) is not { } known)
            {
                sink.Error(FavoritesText.NoSuchCategory(category, store.Snapshot().Categories.Select(c => c.Name).ToList()));
                return;
            }

            bool was = store.Snapshot().IsFavorite(full);
            var outcome = store.Add(full, known.Name, out _);
            Report(outcome, name, was ? FavoritesText.Tagged(name, known.Name) : FavoritesText.MarkedInto(name, known.Name));
            return;
        }

        var added = store.Add(full, null, out _);
        Report(added, name, FavoritesText.Marked(name));

        void Report(FavoriteOutcome outcome, string what, string done)
        {
            if (outcome == FavoriteOutcome.Done)
            {
                sink.Notice(done + (_private.IsPrivate ? " " + FavoritesText.PrivateMarkNote : ""));
                _ = store.FillLater();
            }
            else if (outcome == FavoriteOutcome.Unchanged)
            {
                sink.Notice(FavoritesText.AlreadyFavorite(what));
            }
            else
            {
                sink.Error(FavoritesText.Refusal(outcome, what) ?? outcome.ToString());
            }
        }
    }

    // The strip's highlighted picture's file (gap review #13 O3); null with none or no file.
    private string? StripPicturePath()
    {
        if (_pictureStrip.SelectedId is not { } id)
        {
            return null;
        }

        lock (_pictures)
        {
            return id >= 0 && id < _pictures.Count && _pictures[id].FullPath is { } path && PictureMenu.Markable(path) && File.Exists(path) ? path : null;
        }
    }

    // The transcript's newest picture with a lasting file (G23); skipped names a newer one that was only a temporary copy.
    private string? NewestLastingPicture(out string? skipped)
    {
        skipped = null;
        lock (_pictures)
        {
            for (int i = _pictures.Count - 1; i >= 0; i--)
            {
                if (_pictures[i].FullPath is not { } path || _pictures[i].WebOnly)
                {
                    skipped ??= _pictures[i].Name;
                    continue;
                }

                if (!PictureMenu.Markable(path))
                {
                    skipped ??= _pictures[i].Name;
                    continue;
                }

                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    // ── attach, random ──

    /// <summary>
    /// A set on the input line (2026-11-29, phase 5): the missing and unreadable left out off the idle loop (gap review #3 S2, under the
    /// watch so Esc stops it), capped at <c>File view image max (per call)</c>, the category's note first and each favorite's note after it
    /// (G7). A folder's pictures (2026-12-19) go without a heading.
    /// </summary>
    private async Task AttachSetAsync(PictureSet set, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (set.Items.Count == 0)
        {
            sink.Error(set.Empty);
            return;
        }

        if (!ModelSeesPictures())
        {
            sink.Warning(FavoritesText.ModelCantSee);
        }

        var (present, cancelled) = await ExistingFavoritesAsync(set.Items, cancellationToken, set.Checking).ConfigureAwait(false);
        if (cancelled || present is null)
        {
            return;
        }

        int missing = set.Items.Count - present.Count;
        int cap = Llm.Tools.ViewImageTool.LimitOf(_effective());
        var taken = present.Take(cap).ToList();
        if (taken.Count == 0)
        {
            sink.Error(set.AllMissing);
            return;
        }

        AttachPictures(taken.Select(i => (i.FullPath, i.Favorite.Note)).ToList(), set.Folder ? null : FavoritesText.AttachHeading(set.Name, set.Note));
        sink.Notice(FavoritesText.Attached(set.Name, taken.Count, missing, present.Count - taken.Count, cap, set.Mark));
        await SayFitAsync(set.Name, taken, sink, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The size check (2026-11-29, the plan's Size check, G14): the attached pictures loaded as the line will fit them, and the conversation with
    /// them run through the app's own picture limits, the same code the next request runs. Said only when the model sees pictures (the warning
    /// before says otherwise); a picture that won't load is left to the line, which says why.
    /// </summary>
    private async Task SayFitAsync(string? name, IReadOnlyList<FavoriteItem> taken, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (!ModelSeesPictures() || taken.Count == 0)
        {
            return;
        }

        var effective = _effective();
        var history = _session.History.Messages.ToList();
        try
        {
            var pictures = await Task.Run(() => taken.Select(i => Files.ImageFile.Load(i.FullPath, out _)).OfType<Files.ImageAttachment>().ToList(), cancellationToken).ConfigureAwait(false);
            if (pictures.Count > 0)
            {
                // Review #80 (2026-11-29): with a pin held, the history keeps what the pin leaves (Assistant.HistoryBudget's rule).
                var budget = new Llm.PictureBudget(effective.LlmPictureKeep, PictureMegabytes(effective));
                int pinnedPictures = 0;
                if (PinnedPartsQuiet().Parts is { } pin)
                {
                    var (count, bytes) = Llm.PictureBudget.Measure([new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, [.. pin])]);
                    budget = budget.Less(count, bytes);
                    pinnedPictures = count;
                }

                sink.Notice(FitNote(name, history, pictures, budget, effective.LlmPictureKeep, PictureMegabytes(effective), pinnedPictures));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// The size check's line for <paramref name="pictures"/> joining <paramref name="history"/> (pure, for the tests): trimmed by
    /// <paramref name="budget"/> (the limits less a pin's share, review #80), worded by the settings' own <paramref name="keep"/> and
    /// <paramref name="megabytes"/> (a reduced number would match no setting) and the pin's <paramref name="pinnedPictures"/>.
    /// </summary>
    internal static string FitNote(string? name, IReadOnlyList<Microsoft.Extensions.AI.ChatMessage> history, IReadOnlyList<Files.ImageAttachment> pictures, Llm.PictureBudget budget, int keep, int megabytes, int pinnedPictures = 0)
    {
        var added = new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User,
            pictures.Select(p => (Microsoft.Extensions.AI.AIContent)new Microsoft.Extensions.AI.DataContent(p.Bytes, p.MediaType)).ToList());
        var (count, bytes) = Llm.PictureBudget.Measure([added]);
        var trim = budget.Apply([.. history, added]);
        return FavoritesText.FitNote(name, count, Llm.PictureBudget.FormatMegabytes(bytes), trim.Pictures, keep, megabytes, pinnedPictures);
    }

    // The set's pictures that are there and are pictures this machine reads, on a pool task under the watch (or the plain spinner under a reply).
    private async Task<(List<FavoriteItem>? Present, bool Cancelled)> ExistingFavoritesAsync(IReadOnlyList<FavoriteItem> set, CancellationToken cancellationToken, string checking = FavoritesText.Checking)
    {
        Task<List<FavoriteItem>> Work(CancellationToken token) => Task.Run(() =>
            set.Where(i =>
            {
                token.ThrowIfCancellationRequested();
                return Files.ImageFile.IsImagePath(i.FullPath) && File.Exists(i.FullPath);
            }).ToList(), token);

        try
        {
            if (_turnRunning)
            {
                return (await Work(cancellationToken).ConfigureAwait(false), false);
            }

            var (result, cancelled) = await UnderWatchAsync<List<FavoriteItem>>(checking, Work, cancellationToken).ConfigureAwait(false);
            return (result, cancelled);
        }
        catch (OperationCanceledException)
        {
            return (null, true);
        }
    }

    /// <summary><c>/favorites random [&lt;category&gt;]</c>: one of the set's present pictures attached (gap review #18 J1: <see cref="FavoritesCommand.Pick"/>).</summary>
    private async Task AttachRandomFavoriteAsync(string? category, INoticeSink sink, CancellationToken cancellationToken)
    {
        var snapshot = FavoritesSnapshotNow();
        var set = snapshot.Set(category) ?? [];
        if (set.Count > 0 && !ModelSeesPictures())
        {
            sink.Warning(FavoritesText.ModelCantSee);   // review #37 (2026-11-29), as attach warns
        }

        var (present, cancelled) = await ExistingFavoritesAsync(set, cancellationToken).ConfigureAwait(false);
        if (cancelled || present is null)
        {
            return;
        }

        if (FavoritesCommand.Pick(present, _random) is not { } item)   // the screen's own Random (review #76), seeded in tests
        {
            sink.Error(set.Count == 0 ? (category is null ? FavoritesText.NoneYetError : FavoritesText.EmptyCategory(snapshot.Category(category)?.Name ?? category)) : FavoritesText.AllMissing(set.Count));
            return;
        }

        AttachPictures([(item.FullPath, item.Favorite.Note)]);
        sink.Notice(FavoritesText.RandomPicked(item.Name));
        await SayFitAsync(snapshot.Category(category)?.Name, [item], sink, cancellationToken).ConfigureAwait(false);
    }

    // ── view, thumbs, show ──

    /// <summary>
    /// A set in the viewer (<c>show</c>: its slide show running) or the thumbnails (2026-11-29, phase 4b). Missing ones are left out by the
    /// window; a set whose every file is missing says so instead of opening an empty window (review #69, 2026-11-29, read on a pool task).
    /// </summary>
    private async Task OpenFavoritesSetAsync(FavoritesVerb verb, string? category, string? select, INoticeSink sink, CancellationToken cancellationToken)
    {
        var open = verb == FavoritesVerb.Thumbs ? FavoritesThumbs : FavoritesViewer;
        if (open is null)
        {
            sink.Error(ViewerText.UnavailableHere);
            return;
        }

        var snapshot = FavoritesSnapshotNow();
        var set = snapshot.Set(category) ?? [];
        if (set.Count == 0)
        {
            sink.Error(category is null ? FavoritesText.NoneYetError : FavoritesText.EmptyCategory(snapshot.Category(category)?.Name ?? category));
            return;
        }

        var (present, cancelled) = await ExistingFavoritesAsync(set, cancellationToken).ConfigureAwait(false);
        if (cancelled || present is null)
        {
            return;
        }

        if (present.Count == 0)
        {
            sink.Error(FavoritesText.AllMissing(set.Count));
            return;
        }

        try
        {
            open(new FavoriteSetOpen(category is null ? null : snapshot.Category(category)!.Name, select, verb == FavoritesVerb.Show));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or PlatformNotSupportedException)
        {
            sink.Error(FavoritesText.OpenFailed(ex.Message));
        }
    }
}
