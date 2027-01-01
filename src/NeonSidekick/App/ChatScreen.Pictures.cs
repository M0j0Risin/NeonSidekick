using NeonSidekick.Comfy;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

/// <summary>
/// The picture folders' pane at the screen (2026-12-19, the user's ask): <c>browse</c> on the picture commands (<see cref="BrowseFolderOf"/>)
/// and <c>/view</c> without a flag (<see cref="ViewInPaneAsync"/>). The pane is <see cref="PicturesMenu"/>; its picks run as <c>/favorites</c>' do.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// The viewer on a picture's folder, held on it, its slide show started when asked, the keyboard left in the pane
    /// (<see cref="PictureWindow.OpenFolderQuietly"/>); <c>Program</c> sets it, null where there is none.
    /// </summary>
    internal static Action<string, bool>? PicturesViewer { get; set; }

    /// <summary>
    /// The folder under the profile's <c>images</c> that <paramref name="command"/>'s <c>browse</c> opens the pane on, or null for any other line. One
    /// test for the dispatch, the mid-turn class and its pane phase, each ahead of the command's own arms. <c>/downloads</c>' is the profile's
    /// <c>downloads</c> itself (2026-12-31, <see cref="FolderOwner"/>). Pure.
    /// </summary>
    internal static string? BrowseFolderOf(SlashCommand command, string args) => command switch
    {
        SlashCommand.Comfy when string.Equals(args.Trim(), PicturesText.BrowseWord, StringComparison.OrdinalIgnoreCase) => Settings.AppSettingsData.ComfyFolderName,
        SlashCommand.Screen when global::NeonSidekick.Screen.ScreenText.IsBrowseWord(args) => Settings.AppSettingsData.ScreenFolderName,
        SlashCommand.Camera when Camera.CameraCommand.Parse(args).Verb == Camera.CameraVerb.Browse => Settings.AppSettingsData.CameraFolderName,
        SlashCommand.Splash when SplashCommand.Parse(args) == PictureFolderVerb.Browse => SplashImages.ProfileFolderName,
        SlashCommand.Pasted when Images.PastedCommand.Parse(args) == PictureFolderVerb.Browse => Settings.AppSettingsData.PastedFolderName,
        SlashCommand.Render when global::NeonSidekick.Render.RenderCommand.Parse(args) == PictureFolderVerb.Browse => Settings.AppSettingsData.RenderFolderName,
        SlashCommand.HomeAssistant when HomeAssistant.HaStillsCommand.TryParse(args, out var stills) && stills == PictureFolderVerb.Browse => HomeAssistant.HaCamera.FolderName,
        SlashCommand.Downloads when PictureFolderCommand.Parse(args) == PictureFolderVerb.Browse => DownloadsRootFolder,
        _ => null,
    };

    private static string BrowseCommandWord(SlashCommand command) => command switch
    {
        SlashCommand.Comfy => "/comfy",
        SlashCommand.Screen => "/screen",
        SlashCommand.Camera => "/camera",
        SlashCommand.Splash => "/splash",
        SlashCommand.Pasted => Images.PastedCommand.Word,
        SlashCommand.Render => global::NeonSidekick.Render.RenderCommand.Word,
        SlashCommand.Downloads => Downloads.DownloadText.Word,
        _ => "/ha " + HomeAssistant.HaStillsCommand.Word,
    };

    /// <summary>
    /// A picture command's <c>browse</c>: its folder in the pane, made when missing, as <c>view</c> makes it. <paramref name="onWatcher"/>: under a
    /// reply, where a pick that needs the idle line waits for it.
    /// </summary>
    private async Task BrowseFolderAsync(SlashCommand command, string folderName, INoticeSink sink, CancellationToken cancellationToken, bool onWatcher = false)
    {
        if (!_pane.Enabled)
        {
            sink.Error(PicturesText.NeedsScreen(BrowseCommandWord(command)));
            return;
        }

        var outcome = ResolvePictureFolder(FolderOwner(command), folderName, out string folder, out string full);
        if (outcome != FileOutcome.Ok)
        {
            sink.Error(FileText.Error(outcome, folder, "watch"));
            return;
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            sink.Error(PicturesText.FolderFailed(full, ex.Message));
            return;
        }

        await ShowPicturesAsync(full, null, command == SlashCommand.Splash ? SplashCommand.BuiltInNotice : null, sink, onWatcher, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/view</c> without a flag: the working directory's own pictures for the bare word, a folder's, or a picture's folder with the cursor on
    /// it. <paramref name="path"/> is judged as the window form judges it (<see cref="OpenInViewer"/>).
    /// </summary>
    private async Task ViewInPaneAsync(string path, INoticeSink sink, bool onWatcher, CancellationToken cancellationToken)
    {
        if (path.Length == 0)
        {
            await ShowPicturesAsync(_files.Root, null, null, sink, onWatcher, cancellationToken).ConfigureAwait(false);
            return;
        }

        var files = ViewFiles(path);
        var outcome = files.Resolve(path, forWrite: false, out string full);
        if (outcome != FileOutcome.Ok)
        {
            sink.Error(FileText.Error(outcome, files.Named(outcome, path), "view"));
            return;
        }

        bool folder = Directory.Exists(full);
        if (!folder && !File.Exists(full))
        {
            sink.Error(FileText.Error(FileOutcome.Missing, files.Relative(full), "view"));
            return;
        }

        if (!folder && !ImageFile.IsImagePath(full))
        {
            sink.Error(FileText.Error(FileOutcome.NotAnImage, files.Relative(full), "view"));
            return;
        }

        await ShowPicturesAsync(folder ? full : Path.GetDirectoryName(full) ?? full, folder ? null : full, null, sink, onWatcher, cancellationToken).ConfigureAwait(false);
    }

    // The pane on a folder, then its pick: at the idle line at once, under a reply after it.
    private async Task ShowPicturesAsync(string folder, string? select, string? emptyNote, INoticeSink sink, bool onWatcher, CancellationToken cancellationToken)
    {
        using var list = new PictureFolderList(folder, _time);
        try
        {
            await list.OpenAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;   // the reply ended, or the app is closing, before the folder was listed: no pane to open
        }

        var menu = new PicturesMenu(list, PicturesText.Label(folder), FavoritesNow, _menuPane, copies: !_files.Contains(folder))
        {
            WorkingFolder = () => _files.Root,
            Home = UserProfileFolder,
            Time = _time,
            Open = OpenFromPicturesPane,
            Reveal = FavoritesReveal,
            ComfyOffered = ComfyInputOffered(),
            IsPrivate = () => _private.IsPrivate,
            EmptyNote = emptyNote,
        };
        if (await menu.ShowAsync(select, cancellationToken).ConfigureAwait(false) is not { } pick)
        {
            return;
        }

        if (onWatcher)
        {
            _favoritesDeferred.Enqueue(pick);
            sink.Notice(PicturesText.AfterTheReply);
        }
        else
        {
            await RunFavoritesPickAsync(pick, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A window opened from the pane (<see cref="OpenFromFavoritesPane"/>'s twin): the picture's whole folder, held on it. Why it could not, or null.</summary>
    private string? OpenFromPicturesPane(FavoritesPick pick)
    {
        string path = pick.Item!.FullPath;
        Action? open = pick.Act switch
        {
            FavoritesAct.OpenViewer or FavoritesAct.ShowSet when PicturesViewer is { } viewer => () =>
            {
                viewer(path, pick.Act == FavoritesAct.ShowSet);
                PointAt(path);   // a point for the Web UI's page, as /view <picture> --window is
            },
            FavoritesAct.OpenThumbs when FavoritesThumbsQuietly is { } thumbs => () => thumbs(Path.GetDirectoryName(path)!, path),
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
}
