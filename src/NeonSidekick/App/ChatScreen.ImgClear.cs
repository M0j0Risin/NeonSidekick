using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>/clear pictures</c> (2026-12-13, the user's ask): the six picture folders' purges at once, one count, one question, favorites kept and
/// <c>splash</c> left alone. It reuses the single purge's parts (<see cref="WorkingDirectory.ListPurge"/>, <see cref="RunPurgeAsync"/>,
/// <see cref="IRecycleBin.Probe"/>, the favorites' sparing) but not <see cref="PurgePictureFolderAsync"/>, which asks per folder.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The folders <c>/clear pictures</c> clears, in its order (Item #2's fixed names and the Home Assistant stills'). Pinned.</summary>
    internal static IReadOnlyList<string> PictureFolderNames { get; } = Images.PictureFolders.Fixed.Select(f => f.Name).ToList();

    private sealed record ImgClearFolder(string Name, string Full, PurgeListing Listing);

    private async Task ClearPictureFoldersAsync(CancellationToken cancellationToken)
    {
        // 1. Count, every folder on a pool thread under one spinner, Esc watched.
        var folders = new List<ImgClearFolder>();
        var empty = new List<string>();
        var errors = new List<string>();
        bool stopped = await WaitUnderWatchAsync(token => _transcript.WithSpinnerAsync(ImgClearText.Counting, async () =>
        {
            await Task.Run(() =>
            {
                foreach (string name in PictureFolderNames)
                {
                    token.ThrowIfCancellationRequested();
                    var outcome = _images.Resolve(name, forWrite: true, out string full);
                    if (outcome != FileOutcome.Ok)
                    {
                        errors.Add(FileText.Error(outcome, name, "purge"));
                        continue;
                    }

                    var listing = _images.ListPurge(name, token);
                    if (listing.Outcome == FileOutcome.Missing || (listing.Outcome == FileOutcome.Ok && listing.Entries.Count == 0))
                    {
                        empty.Add(name);
                    }
                    else if (listing.Outcome == FileOutcome.IsAFile)
                    {
                        errors.Add(PurgeFailedError(full, "it is a file, not a folder"));
                    }
                    else if (listing.Outcome != FileOutcome.Ok)
                    {
                        errors.Add(PurgeFailedError(full, listing.Detail.Length > 0 ? listing.Detail : listing.Outcome.ToString()));
                    }
                    else
                    {
                        folders.Add(new ImgClearFolder(name, full, listing));
                    }
                }
            }, token).ConfigureAwait(false);
            return true;
        }), KeySource.IsTurnCancel, cancellationToken).ConfigureAwait(false);
        if (stopped)
        {
            _flow.Notice(PurgeListingStoppedNotice);
            return;
        }

        foreach (string error in errors)
        {
            _flow.Error(error);
        }

        // 2. One favorites snapshot spares them from every folder.
        if (!SpareFavoritesAll(folders, empty, out int spared))
        {
            return;
        }

        if (folders.Count == 0)
        {
            _flow.Notice(ImgClearText.Nothing(spared));
            return;
        }

        // 3. The way, decided once: any folder whose drive has no bin makes the whole question for good.
        IRecycleBin? bin = null;
        string? noBinWhy = null;
        if (_effective().FileDeletesToRecycleBin && _recycleBin is { } recycle)
        {
            foreach (var folder in folders)
            {
                if (recycle.Probe(folder.Full) is { } refused)
                {
                    noBinWhy = refused.Outcome == RecycleOutcome.NoBin || refused.Message.Length == 0 ? FileText.RecycleNoBinHere : refused.Message;
                    break;
                }
            }

            bin = noBinWhy is null ? recycle : null;
        }

        // 4. One question: the totals in the title, a row per folder in the caption.
        if (!await ConfirmAsync(ImgClearQuestion(folders, empty, spared, bin is not null, noBinWhy), cancellationToken).ConfigureAwait(false))
        {
            _flow.Notice(KeptNotice);
            return;
        }

        // A picture marked while the question waited is spared too.
        if (!SpareFavoritesAll(folders, empty, out int more))
        {
            return;
        }

        spared += more;

        // 5. Each folder in turn; Esc stops between items, the folders done stay done.
        int binFiles = 0, binFolders = 0, goodFiles = 0, goodFolders = 0;
        long binBytes = 0, goodBytes = 0;
        var lines = new List<string>();
        var pending = new List<ImgClearFolder>(folders);
        while (pending.Count > 0)
        {
            var folder = pending[0];
            pending.RemoveAt(0);
            var result = await RunPurgeAsync(_images, folder.Listing, bin, cancellationToken).ConfigureAwait(false);
            Add(result);
            if (result.Stop == PurgeStop.NoBin && result.Recycled == 0 && bin is not null)
            {
                // The bin wasn't there after all: the rest of every folder asked again, for good, once.
                var rest = folder with { Listing = folder.Listing.Rest(result.Done) };
                pending.Insert(0, rest);
                bin = null;
                if (!await ConfirmAsync(ImgClearQuestion(pending, [], spared, toBin: false, FileText.RecycleNoBinHere), cancellationToken).ConfigureAwait(false))
                {
                    break;
                }

                // A picture marked while this second question waited is spared too (2026-12-14, review #20), as after the first: these deletes
                // are for good. Unreadable favorites stop here, the done ones reported.
                if (!SpareFavoritesAll(pending, [], out int again))
                {
                    break;
                }

                spared += again;
                continue;
            }

            if (result.Stop != PurgeStop.None)
            {
                string why = result.Stop == PurgeStop.Cancelled ? PurgeCancelledWhy : result.Stop == PurgeStop.NoBin ? PurgeNoBinWhy : result.Detail;
                lines.Add(PurgeStoppedError(folder.Full, result.Removed, result.Entries, why));
                break;
            }

            if (result.Left > 0)
            {
                lines.Add(PurgeLeftError(folder.Full, result.Removed, result.Entries, result.Left, result.Detail));
            }
            else if (result.Outcome != FileOutcome.Ok)
            {
                lines.Add(PurgeFailedError(folder.Full, result.Detail.Length > 0 ? result.Detail : result.Outcome.ToString()));
            }
        }

        _transcript.Notice(ImgClearText.Cleared(binFiles, binFolders, binBytes, goodFiles, goodFolders, goodBytes, spared));
        foreach (string line in lines)
        {
            _transcript.Error(line);
        }

        DrainDiagnostics();

        void Add(PurgeResult result)
        {
            if (result.ToBin)
            {
                binFiles += result.Files;
                binFolders += result.Folders;
                binBytes += result.Bytes;
            }
            else
            {
                goodFiles += result.Files;
                goodFolders += result.Folders;
                goodBytes += result.Bytes;
            }
        }
    }

    /// <summary>
    /// The favorites taken out of every folder's listing from one fresh read, a folder left with nothing moved to <paramref name="empty"/>.
    /// False (said) when the favorites can't be read for certain: it can't tell what to spare.
    /// </summary>
    private bool SpareFavoritesAll(List<ImgClearFolder> folders, List<string> empty, out int spared)
    {
        spared = 0;
        var snapshot = FavoritesSnapshotNow();
        if (!snapshot.Sure)
        {
            _flow.Error(Favorites.FavoritesText.FavoritesUnreadable);
            return false;
        }

        var favorites = snapshot.Items.Select(i => i.FullPath).ToList();
        for (int i = folders.Count - 1; i >= 0; i--)
        {
            var listing = folders[i].Listing.Sparing(favorites, out int more);
            spared += more;
            if (listing.Entries.Count == 0)
            {
                empty.Add(folders[i].Name);
                folders.RemoveAt(i);
            }
            else
            {
                folders[i] = folders[i] with { Listing = listing };
            }
        }

        return true;
    }

    /// <summary>The question: the totals as the title, then a caption (the reason for good, where, a row per folder, the closing row).</summary>
    private string ImgClearQuestion(IReadOnlyList<ImgClearFolder> folders, IReadOnlyList<string> empty, int spared, bool toBin, string? noBinWhy)
    {
        int files = folders.Sum(f => f.Listing.Files), count = folders.Sum(f => f.Listing.Folders);
        long bytes = folders.Sum(f => f.Listing.Bytes);
        var lines = new List<string> { ImgClearText.Title(files, count, bytes, toBin) };
        if (!toBin && !string.IsNullOrEmpty(noBinWhy))
        {
            lines.Add(noBinWhy);
        }

        lines.Add(ImgClearText.In(_images.Root));
        int width = folders.Max(f => f.Name.Length);
        lines.AddRange(folders.Select(f => ImgClearText.Row(f.Name, width, f.Listing.Files, f.Listing.Folders, f.Listing.Bytes)));
        lines.Add(ImgClearText.Closing(spared, PictureFolderNames.Where(empty.Contains).ToList()));
        return string.Join('\n', lines);
    }
}
