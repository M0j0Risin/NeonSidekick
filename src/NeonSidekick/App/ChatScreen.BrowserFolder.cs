using NeonSidekick.Comfy;
using NeonSidekick.Diagnostics;
using NeonSidekick.Downloads;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.App;

/// <summary>
/// The profile's downloads folder at the screen (2026-12-31, the user's ask): what browser sessions saved. <c>/browser downloads</c> opens it,
/// <c>/downloads browse|view|thumbs</c> show its pictures as the other picture folders' do, <c>/downloads purge</c> deletes the pictures alone,
/// <c>/browser clear downloads</c> everything, and <c>/browser clear all</c> that with the window's data. Every purge follows <c>File › Delete to
/// Recycle bin</c>, asks once, and keeps favorites and downloads still running.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The downloads folder within itself: it is one folder, not a folder of folders as <c>images</c> is.</summary>
    internal const string DownloadsRootFolder = ".";

    /// <summary>Which root a picture command's folder is under: the profile's images, or its downloads, as the user's own (<see cref="WorkingDirectoryOptions.DownloadsOfTheUser"/>).</summary>
    private WorkingDirectory FolderOwner(SlashCommand command) => command == SlashCommand.Downloads ? _downloadsOfUser : _images;

    /// <summary>
    /// A picture folder's full path under <paramref name="owner"/>, as a write (its window makes it). The downloads folder's as the app's own: the write
    /// guard keeps everything in the home but the images and the sandbox from a tool, and this is the user's command.
    /// </summary>
    private static FileOutcome ResolvePictureFolder(WorkingDirectory owner, string? folderSetting, out string folder, out string full)
    {
        folder = ComfyStudio.OutputFolder(folderSetting);
        if (!owner.Options.PurgesRoot)
        {
            return owner.Resolve(folder, forWrite: true, out full);
        }

        string within = folder, found = "";
        var outcome = WriteGuard.AsApp(() => owner.Resolve(within, forWrite: true, out found));
        full = found;
        return outcome;
    }

    /// <summary><c>/browser downloads</c>: the folder, made when missing, handed to the shell as <c>/explore</c>'s is.</summary>
    private void OpenDownloadsFolder(INoticeSink sink)
    {
        string folder = _browserDownloads.Folder;
        if (_browserDownloads.TryMakeFolder(out string error) is null)
        {
            sink.Error(BotCheckText.DownloadsFailed(folder, error));
            return;
        }

        try
        {
            _openFile(folder);
            sink.Notice(BotCheckText.DownloadsOpened(folder));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(BrowserDownloads.Category, $"The downloads folder could not be opened: {ex.Message}");
            sink.Error(BotCheckText.DownloadsFailed(folder, ex.Message));
        }
    }

    // The folder listed for a purge; null (said) when there is nothing in it, it can't be read, or Esc stopped the count.
    private async Task<PurgeListing?> ListDownloadsAsync(bool sayEmpty, CancellationToken cancellationToken)
    {
        string full = _downloadsOfUser.Root;
        if (!Directory.Exists(full))
        {
            if (sayEmpty)
            {
                _flow.Notice(PurgeEmptyNotice(full));
            }

            return null;
        }

        if (await ListPurgeAsync(_downloadsOfUser, DownloadsRootFolder, cancellationToken).ConfigureAwait(false) is not { } listing || SaidUnlisted(listing, full))
        {
            return null;
        }

        if (sayEmpty && listing.Entries.Count == 0)
        {
            _flow.Notice(PurgeEmptyNotice(full));
            return null;
        }

        return listing;
    }

    // A download still writes it, or it is Chromium's part file of one: left alone. Read at each look, so one that starts while a question waits is spared.
    private PurgeListing WithoutRunning(PurgeListing listing) => listing.Only(e => !_browserDownloads.IsRunning(e.FullPath), out _);

    /// <summary><c>/downloads purge</c>: the pictures directly in the folder, those <c>browse</c> shows; every other file stays, counted in the question.</summary>
    private async Task PurgeDownloadedPicturesAsync(CancellationToken cancellationToken)
    {
        if (await ListDownloadsAsync(sayEmpty: true, cancellationToken).ConfigureAwait(false) is not { } listing)
        {
            return;
        }

        var pictures = listing.Only(e => !e.IsDirectory && ImageFile.IsImagePath(e.FullPath), out int others);
        if (WithoutRunning(pictures).Entries.Count == 0)
        {
            _flow.Notice(DownloadText.NoPictures(listing.FullPath, others));
            return;
        }

        await PurgeListedAsync(
            new PurgeWork(_downloadsOfUser, listing.FullPath, pictures)
            {
                Narrow = WithoutRunning,
                Prompt = (w, toBin, why) => DownloadText.PicturesPrompt(w.Full, w.Listing.Entries.Count, w.Listing.Bytes, toBin, why, w.Spared, others),
                SentToBin = r => DownloadText.PicturesSent(listing.FullPath, r.Files + r.Links, r.Bytes),
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>/browser clear downloads</c>: everything in the folder but favorites, folders holding one, and what is still coming.</summary>
    private async Task ClearDownloadsFolderAsync(CancellationToken cancellationToken)
    {
        if (await ListDownloadsAsync(sayEmpty: true, cancellationToken).ConfigureAwait(false) is not { } listing)
        {
            return;
        }

        if (WithoutRunning(listing).Entries.Count == 0)
        {
            _flow.Notice(DownloadText.OnlyRunning(listing.FullPath, _browserDownloads.RunningCount));
            return;
        }

        await PurgeListedAsync(WholeFolder(listing), cancellationToken).ConfigureAwait(false);
    }

    private PurgeWork WholeFolder(PurgeListing listing) => new(_downloadsOfUser, listing.FullPath, listing)
    {
        Narrow = WithoutRunning,
        Prompt = (w, toBin, why) => DownloadText.FolderPrompt(w.Full, ContentsOf(w.Listing), toBin, why, w.Spared, _browserDownloads.RunningCount),
    };

    private static string ContentsOf(PurgeListing listing) =>
        TrashContents(listing.Files, listing.Folders, listing.Bytes) + (listing.Links > 0 ? ", " + Plural(listing.Links, "link") : "");

    /// <summary>
    /// <c>/browser clear all</c>: the folder listed first, one question for both parts, then the window's data, then the files (2026-12-31). The data goes first
    /// and is waited for, so one that can't be cleared (a bot check waiting) leaves the files too, and says so. With no downloads the question and
    /// the line read as they always did.
    /// </summary>
    private async Task ClearBrowserAllAsync(IBrowserWindow window, CancellationToken cancellationToken)
    {
        PurgeWork? work = null;
        if (Directory.Exists(_downloadsOfUser.Root))
        {
            if (await ListDownloadsAsync(sayEmpty: false, cancellationToken).ConfigureAwait(false) is not { } listing)
            {
                return;   // said: stopped, or it can't be read; nothing asked, nothing cleared
            }

            var whole = WholeFolder(listing);
            if (!TrySpareFavorites(whole))
            {
                _flow.Error(FavoritesText.FavoritesUnreadable);
                _flow.Notice(BotCheckText.DownloadsLeftOut);
            }
            else if (whole.Listing.Entries.Count > 0)
            {
                work = whole;
            }
        }

        var (bin, _) = work is null ? (null, null) : PurgeWay(work.Full);
        string question = work is null ? BotCheckText.ClearAllQuestion
            : BotCheckText.ClearAllWithDownloads(
                ContentsOf(work.Listing),
                bin is null ? "are deleted for good" : $"go to the {FileText.RecycleBinName}",
                DownloadText.Kept(work.Spared, DownloadText.Running(_browserDownloads.RunningCount)));
        if (!await ConfirmAsync(question, cancellationToken).ConfigureAwait(false))
        {
            _flow.Notice(KeptNotice);
            return;
        }

        string? failure = null;
        bool stopped = await WaitUnderWatchAsync(token => _transcript.WithSpinnerAsync(BotCheckText.ClearingLabel, async () =>
        {
            failure = await ClearWindowAsync(window, BrowserClear.All).WaitAsync(token).ConfigureAwait(false);
            return true;
        }), KeySource.IsTurnCancel, cancellationToken).ConfigureAwait(false);
        if (stopped)
        {
            _flow.Notice(BotCheckText.ClearStopped);
            return;
        }

        if (failure is not null)
        {
            _flow.Error(failure + (work is null ? "" : BotCheckText.DownloadsKept));
            return;
        }

        if (work is null)
        {
            _flow.Notice(BotCheckText.ClearedAll);
            return;
        }

        var result = await PurgeAgreedAsync(work, bin, cancellationToken).ConfigureAwait(false);
        if (result is { Outcome: FileOutcome.Ok, Stop: PurgeStop.None, Left: 0 })
        {
            _flow.Notice(BotCheckText.ClearedAllWithDownloads(
                TrashContents(result.Files, result.Folders, result.Bytes) + PurgeTail(result.Links, result.Vanished),
                result.ToBin ? $"sent the downloads to the {FileText.RecycleBinName}" : "deleted the downloads"));
        }
        else
        {
            _flow.Notice(BotCheckText.ClearedAll);
            if (result is not null)
            {
                ReportPurge(work.Full, result);
            }
        }

        DrainDiagnostics();
    }
}
