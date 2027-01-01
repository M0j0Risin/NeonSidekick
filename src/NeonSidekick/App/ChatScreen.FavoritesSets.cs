using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>/favorites</c>' acts on a set (2026-11-29, the picture favorites plan's improvements): copy into the working folder, the splash pictures, a
/// collage, an album, the pin, Find missing and the ComfyUI input. Each long one runs under the idle line's watch (gap review #8 W1), so Esc
/// stops it; under a reply the plain spinner.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// The favorites tools' hooks (2026-11-29, G25, G9): <c>favorite_copy</c>'s ask (null: refused, nobody to ask), whether the conversation is
    /// private, <c>favorite_edit</c>'s notice, and the headless "allow it with" tail.
    /// </summary>
    public sealed record FavoriteToolHooks(Func<string, CancellationToken, Task<bool?>>? Confirm, Func<bool>? IsPrivate = null, Action<string, bool>? Marked = null, string NotAskedTail = "");

    // ── Shared ──

    // The set's present pictures, or null (said) when there are none; cancelled: Esc.
    private async Task<(List<FavoriteItem>? Present, int Missing)> PresentSetAsync(PictureSet set, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (set.Items.Count == 0)
        {
            sink.Error(set.Empty);
            return (null, 0);
        }

        var (present, cancelled) = await ExistingFavoritesAsync(set.Items, cancellationToken, set.Checking).ConfigureAwait(false);
        if (cancelled || present is null)
        {
            return (null, 0);
        }

        if (present.Count == 0)
        {
            sink.Error(set.AllMissing);
            return (null, set.Items.Count);
        }

        return (present, set.Items.Count - present.Count);
    }

    // Long work under the idle line's watch (Esc stops it), or the plain spinner under a reply; null when stopped.
    private async Task<T?> FavoritesWorkAsync<T>(string label, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) where T : class
    {
        try
        {
            if (_turnRunning)
            {
                return await _transcript.WithSpinnerAsync(label, () => work(cancellationToken)).ConfigureAwait(false);
            }

            var (result, cancelled) = await UnderWatchAsync(label, work, cancellationToken).ConfigureAwait(false);
            if (cancelled && !cancellationToken.IsCancellationRequested)
            {
                _transcript.Notice(FavoritesText.Stopped);
            }

            return cancelled ? null : result;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static void Say(INoticeSink sink, string line)
    {
        if (line.StartsWith("Error: ", StringComparison.Ordinal))
        {
            sink.Error(line["Error: ".Length..]);
        }
        else
        {
            sink.Notice(line);
        }
    }

    /// <summary>A file's SHA-256 as hex, null when it can't be read (the copy's "already there" check).</summary>
    private static string? Sha256Of(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ── copy ──

    /// <summary>
    /// <c>/favorites copy [&lt;category&gt;] [&lt;folder&gt;]</c> and the pane's copy (the copy improvement): each present favorite once, in the set's
    /// order, into one flat folder of the working folder (its root by default, made when missing), through <see cref="WorkingDirectory.WriteBytes"/>
    /// so <c>WriteGuard</c> refuses <c>.git</c>, <c>.neon</c> and the home. A taken name: the same size and SHA-256 is already there; another
    /// file gets <c>cat-2.png</c> (gap review #11 Q1); nothing is overwritten.
    /// </summary>
    private async Task CopySetAsync(PictureSet set, bool one, string? folder, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (present, missing) = await PresentSetAsync(set, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        string under = (folder ?? "").Trim().Trim('"').Replace('\\', '/').TrimEnd('/');
        under = under is "." ? "" : under;
        var files = _files.PinnedAt(_files.Root);
        var result = await FavoritesWorkAsync(FavoritesText.Copying, token => Task.Run(() => CopyInto(files, under, present, token), token), cancellationToken).ConfigureAwait(false);
        if (result is null)
        {
            return;
        }

        Say(sink, result.Error ?? FavoritesText.CopySummary(set.Name, one ? set.Items[0].Name : null, result.Copied, result.Already, result.Renamed, missing + result.Unread, under.Length == 0 ? FavoritesText.TheWorkingFolder : under, result.NoName, set.Mark));
    }

    internal sealed record CopyResult(int Copied, int Already, int Renamed, int Unread, string? Error = null, int NoName = 0);

    /// <summary>
    /// A favorite's file fit to read (review #100, 2026-11-29, the suggest, collage and album readers): there, at most
    /// <see cref="ImageFile.MaxFileBytes"/>, and not a cloud-only file (<see cref="WorkingDirectory.IsOffline"/>, never pulled down). Never throws.
    /// </summary>
    internal static bool Readable(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length <= ImageFile.MaxFileBytes && !WorkingDirectory.IsOffline(path, info.Attributes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    // The copy's work, off the loop: the folder made, each picture written new.
    internal static CopyResult CopyInto(WorkingDirectory files, string under, IReadOnlyList<FavoriteItem> present, CancellationToken cancellationToken)
    {
        if (under.Length > 0)
        {
            var made = files.CreateDirectory(under);
            if (made.Outcome is not (FileOutcome.Ok or FileOutcome.Exists))
            {
                return new CopyResult(0, 0, 0, 0, FileText.Error(made.Outcome, under, "create", made.Detail));
            }
        }

        int copied = 0, already = 0, renamed = 0, unread = 0, noName = 0;
        foreach (var item in present)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(item.FullPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unread++;
                continue;
            }

            string target = (under.Length == 0 ? "" : under + "/") + Path.GetFileName(item.FullPath);
            string? hash = null;
            for (int n = 1; n <= Images.ImageOutput.MaxNumbered; n++)
            {
                string tried = Images.ImageOutput.Numbered(target, n);
                if (files.ResolveAsWritten(tried, out string there) == FileOutcome.Ok && File.Exists(there))
                {
                    hash ??= Convert.ToHexString(SHA256.HashData(bytes));
                    if (new FileInfo(there).Length == bytes.LongLength && Sha256Of(there) == hash)
                    {
                        already++;
                        goto next;
                    }

                    continue;
                }

                var written = files.WriteBytes(tried, bytes, overwrite: false);
                if (written.Outcome == FileOutcome.Exists)
                {
                    continue;
                }

                if (written.Outcome != FileOutcome.Ok)
                {
                    return new CopyResult(copied, already, renamed, unread, FileText.Error(written.Outcome, tried, "write", written.Detail), noName);
                }

                if (MarkOfTheWeb.Read(item.FullPath) is { } mark && files.ResolveAsWritten(written.Relative, out string made) == FileOutcome.Ok)
                {
                    MarkOfTheWeb.Carry(mark, [made]);   // 2026-12-31: a downloaded favorite's copy is still the internet's
                }

                copied++;
                renamed += n > 1 ? 1 : 0;
                goto next;
            }

            noName++;   // review #20: every numbered name taken, not "couldn't be read"
        next:;
        }

        return new CopyResult(copied, already, renamed, unread, NoName: noName);
    }

    // ── splash ──

    /// <summary>
    /// <c>/favorites splash [&lt;category&gt;]</c> (gap review G4, #12 P1): each present picture copied into the profile's splash folder through
    /// <see cref="SplashImages.Add"/> off the loop, one summary line.
    /// </summary>
    private async Task SplashFavoritesAsync(string? category, INoticeSink sink, CancellationToken cancellationToken)
    {
        var set = FavoritesSet(category);
        var (present, missing) = await PresentSetAsync(set, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        string folder = _settings.ProfileSplashDirectory;
        bool robot = SplashMode.TryParse(_effective().WelcomeSplashMode, out var style) && style == SplashStyle.Robot;
        var counts = await FavoritesWorkAsync(FavoritesText.Copying, token => Task.Run(() =>
        {
            bool hadNone = false;
            int added = 0, already = 0, notShown = 0, failed = 0;
            foreach (var item in present)
            {
                token.ThrowIfCancellationRequested();
                var outcome = SplashImages.Add(folder, item.FullPath);
                switch (outcome.Result)
                {
                    case SplashAddResult.Added: added++; hadNone |= outcome.Only; break;
                    case SplashAddResult.Already: already++; break;
                    case SplashAddResult.NotAnImage: notShown++; break;
                    default: failed++; break;
                }
            }

            return new int[] { added, already, notShown, failed, hadNone ? 1 : 0 };
        }, token), cancellationToken).ConfigureAwait(false);
        if (counts is null)
        {
            return;
        }

        sink.Notice(FavoritesText.SplashSummary(set.Name, counts[0], counts[1], counts[2], counts[3] + missing, counts[4] == 1 && counts[0] > 0, robot));
    }

    // ── collage ──

    /// <summary>
    /// <c>/favorites collage [&lt;category&gt;]</c> (gap review G17): the set's first <see cref="Render.CollageHtml.MaxPictures"/> present pictures,
    /// captioned by their notes (else names), titled by the category, drawn through <c>render_collage</c>'s code and saved in the render
    /// folder, then attached to the line. Needs the browser as the tool does.
    /// </summary>
    private async Task CollageSetAsync(PictureSet set, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_rendering.Executable is null)
        {
            sink.Error(FavoritesText.NeedsBrowser);
            return;
        }

        var (present, missing) = await PresentSetAsync(set, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        var taken = present.Take(global::NeonSidekick.Render.CollageHtml.MaxPictures).ToList();
        var tool = new Llm.Tools.RenderCollageTool(_files.PinnedAt(_files.Root), _rendering, _images, _effective, _time);
        var skipped = new List<(string Name, string Reason)>();   // the reads' skips and the draw's (review #34)
        var answer = await FavoritesWorkAsync(FavoritesText.Drawing, async token =>
        {
            var pictures = new List<(byte[] Bytes, string Name, string? Caption)>(taken.Count);
            foreach (var item in taken)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (!Readable(item.FullPath))   // review #100: the size and an offline file checked before reading
                    {
                        skipped.Add((item.Name, FavoritesText.SkipUnreadable));
                        continue;
                    }

                    pictures.Add((await File.ReadAllBytesAsync(item.FullPath, token).ConfigureAwait(false), item.Name, item.Favorite.Note ?? Path.GetFileNameWithoutExtension(item.Name)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Diagnostics.DiagnosticLog.Warn("Favorites", $"The collage left {item.Name} out: {ex.Message}");
                    skipped.Add((item.Name, FavoritesText.SkipUnreadable));
                }
            }

            return await tool.CollageAsync(pictures, set.Title, token, skipped).ConfigureAwait(false) ?? "";
        }, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return;
        }

        string skips = global::NeonSidekick.Render.RenderText.Skipped(skipped);
        if (answer is Llm.Tools.ToolImageResult { Images: [{ Path: { } saved }, ..] })
        {
            AttachPictures([(saved, null)]);
            sink.Notice(FavoritesText.CollageMade(set.Name, taken.Count - skipped.Count, missing, present.Count - taken.Count, saved, set.Mark) + skips);
            return;
        }

        string text = answer.ToString() ?? "";
        if (text.StartsWith(global::NeonSidekick.Render.RenderText.NoPictures, StringComparison.Ordinal))
        {
            sink.Error(FavoritesText.CollageNoneDrawn + skips);
            return;
        }

        Say(sink, text.Length == 0 ? "Error: " + FavoritesText.FailedError : text);
    }

    // ── album ──

    /// <summary>
    /// <c>/favorites album pdf|docx [&lt;category&gt;]</c> (gap review G18): a Markdown page built in memory (the title and the category's note,
    /// then each picture fitted to a JPEG with its note or name as caption, in the set's order), cut before the converters'
    /// <see cref="Pdf.PdfConverter.MaxInlineBytes"/>, converted by <c>/pdf</c>'s or <c>/docx</c>'s converter into the working folder's root as
    /// <c>favorites-&lt;category&gt;-&lt;date&gt;-&lt;time&gt;</c>, a folder's (2026-12-19) as <c>&lt;folder&gt;-&lt;date&gt;-&lt;time&gt;</c>.
    /// </summary>
    private async Task AlbumSetAsync(PictureSet set, FavoritesAlbum kind, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (present, missing) = await PresentSetAsync(set, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        string title = set.Title;
        string stem = Comfy.ComfyStudio.SafeName(set.FileStem) + "-" + TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone).ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string to = stem + (kind == FavoritesAlbum.Pdf ? ".pdf" : Office.DocxConverter.Extension);
        var files = _files.PinnedAt(_files.Root);
        var answer = await FavoritesWorkAsync(FavoritesText.MakingAlbum, async token =>
        {
            var (markdown, put, cut, unread) = await Task.Run(() => AlbumMarkdown(title, set.Note, present, token), token).ConfigureAwait(false);
            if (put == 0)
            {
                return "Error: " + (unread == 0 ? FavoritesText.AlbumNoneFit(cut) : FavoritesText.AlbumNoneRead(unread + cut));   // review #26
            }

            string made = kind == FavoritesAlbum.Pdf
                ? await _pdf.ConvertAsync(new Pdf.PdfRequest(Markdown: markdown, Title: title, To: to, ByUser: true), token).ConfigureAwait(false)
                : new Office.DocxConverter(files, _time, _images).Convert(new Office.DocxRequest(Markdown: markdown, Title: title, To: to, ByUser: true), token);
            return made.StartsWith("Error", StringComparison.Ordinal) ? made : made + FavoritesText.AlbumTail(put, missing, cut, unread);
        }, cancellationToken).ConfigureAwait(false);
        if (answer is not null)
        {
            Say(sink, answer);   // review #78: an error shown as one
        }
    }

    /// <summary>
    /// The album's Markdown: a heading, the note, then each picture as a fitted JPEG <c>data:</c> address and its caption; cut before the inline
    /// cap. <c>Unread</c> (review #26, 2026-11-29): the ones not read (#100's check) or not decoded.
    /// </summary>
    internal static (string Markdown, int Put, int Cut, int Unread) AlbumMarkdown(string title, string? note, IReadOnlyList<FavoriteItem> items, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        text.Append("# ").AppendLine(title).AppendLine();
        if (!string.IsNullOrWhiteSpace(note))
        {
            text.AppendLine(note.Trim()).AppendLine();
        }

        long budget = Pdf.PdfConverter.MaxInlineBytes - 1_000_000;
        int put = 0, cut = 0, unread = 0;
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes;
            try
            {
                if (!Readable(item.FullPath))   // review #100
                {
                    unread++;
                    continue;
                }

                bytes = File.ReadAllBytes(item.FullPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unread++;
                continue;
            }

            if (!ImageFile.TryLoad(bytes, item.Name, out var image, out _, photo: true, maxSide: 1600) || image is null)
            {
                unread++;
                continue;
            }

            if (image.Bytes.LongLength > budget)
            {
                cut++;
                continue;
            }

            budget -= image.Bytes.LongLength;
            string caption = AlbumCaption(item.Favorite.Note ?? Path.GetFileNameWithoutExtension(item.Name));
            text.Append("![").Append(caption).Append("](data:").Append(image.MediaType).Append(";base64,").Append(Convert.ToBase64String(image.Bytes)).AppendLine(")");
            text.AppendLine().Append('*').Append(caption.Replace("*", "", StringComparison.Ordinal)).AppendLine("*").AppendLine();
            put++;
        }

        return (text.ToString(), put, cut, unread);
    }

    /// <summary>
    /// A caption fit for the album's Markdown (review #25, 2026-11-29): one line (a blank line in a note ended the image and printed its base64 as
    /// text), a backslash kept as itself, brackets made parentheses so the image's alt text never closes early.
    /// </summary>
    internal static string AlbumCaption(string caption) =>
        string.Join(' ', caption.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Replace("\\", "\\\\", StringComparison.Ordinal).Replace('[', '(').Replace(']', ')');

    // ── pin ──

    /// <summary>
    /// A pinned set (gap review #17 K2): its category, the pictures as pinned (their parts loaded once), when. <see cref="Folder"/> (2026-12-19): the
    /// label of the folder whose pictures these are, no category's; every line names the pin by <see cref="Name"/>.
    /// </summary>
    private sealed record FavoritesPinned(string? Category, string Label, IReadOnlyList<string> Paths, IReadOnlyList<AIContent> Parts, DateTimeOffset At, string? Folder = null)
    {
        public string? Name => Folder ?? Category;
    }

    private FavoritesPinned? _pinned;

    /// <summary>Why the pin isn't sent (review #92, 2026-11-29): a text-only model, or over half a picture limit lowered since.</summary>
    private enum PinSkip
    {
        None,
        Unseen,
        TooLarge,
    }

    // The reason last said (a PinSkip as an int, read by the lower rule on any thread): a warning is said when the reason differs from it.
    private int _pinSkipSaid;

    /// <summary>The pinned set's name for the lower rule and the pane, null with none.</summary>
    internal string? PinnedLabel => _pinned?.Label;

    /// <summary>
    /// The lower rule's <c>📌 pets 12</c> (G20), any thread: "not sent" while the model can't see pictures (T3), "sent once" under the Claude
    /// Code server (G33); null with no pin.
    /// </summary>
    private string? PinnedRuleText()
    {
        if (Volatile.Read(ref _pinned) is not { } pinned)
        {
            return null;
        }

        bool once = Claude.ClaudeCliEndpoint.IsClaudeCli(_session.Endpoint?.BaseUrl);
        return FavoritesText.PinRule(pinned.Name, pinned.Paths.Count, Volatile.Read(ref _pinSkipSaid) != (int)PinSkip.None, once)
            + (UnpinWaiting() ? FavoritesText.UnpinningTail : "");
    }

    /// <summary>
    /// 📌's double-click under a reply (2026-11-30, the user's ask): set until the idle loop's top takes it and unpins; <see cref="ForgetPin"/>
    /// clears it, so a pin dropped meanwhile leaves no stray "nothing is pinned" line.
    /// </summary>
    private int _unpinOnIdle;

    /// <summary>
    /// Whether an unpin waits for the reply's end (2026-11-30, the user's pick: the rule's <c>· unpinning</c>): the click's flag, or a
    /// <c>/favorites unpin</c> line waiting in the queue or the pending lines, read as the dispatch reads it (a line sent as text isn't one),
    /// so a line dropped before it runs takes the mark with it. Any thread.
    /// </summary>
    private bool UnpinWaiting()
    {
        if (Volatile.Read(ref _unpinOnIdle) != 0)
        {
            return true;
        }

        foreach (var queued in _queue.Snapshot())
        {
            if (IsUnpinLine(queued.Line))
            {
                return true;
            }
        }

        foreach (var pended in _pendingLines)
        {
            if (IsUnpinLine(pended))
            {
                return true;
            }
        }

        return false;

        static bool IsUnpinLine(SubmittedLine line) =>
            !line.AsText && line.CommandText is { } text && ParseLine(text) is (SlashCommand.Favorites, var args)
            && FavoritesCommand.Parse(args).Verb == FavoritesVerb.Unpin;
    }

    /// <summary>The idle loop's top (2026-11-30): a 📌 double-click under the reply unpins now, no transcript row, as at idle.</summary>
    private void TakeUnpinOnIdle()
    {
        if (Interlocked.Exchange(ref _unpinOnIdle, 0) != 0)
        {
            UnpinFavorites(_transcript);
        }
    }

    /// <summary>
    /// What the session saves (G16): the pinned category's name, <c>""</c> for all favorites, null with no pin; a resumed pin that couldn't be
    /// rebuilt because the favorites couldn't be read keeps its saved name (review #11, 2026-11-29), so a save doesn't drop it, and so does one
    /// still waiting for the idle line to load it (2026-12-20, <see cref="_pinRestore"/>).
    /// </summary>
    private string? PinnedSetName =>
        _pinned is { } pinned ? pinned.Folder is null ? pinned.Category ?? "" : null
        : _pinRestore is { } restore ? restore.Folder is null ? restore.Saved : null
        : _pinUnrestored;

    /// <summary>
    /// What the session saves of a pinned folder (2026-12-19): its label and the files pinned, beside <see cref="PinnedSetName"/>, never with it; a
    /// resumed one not loaded yet, or whose folder couldn't be reached (2026-12-20, the review series' #5), as it was saved.
    /// </summary>
    private Sessions.StoredPinnedPictures? PinnedPicturesNow =>
        _pinned is { } pinned ? pinned.Folder is { } folder ? new() { Label = folder, Paths = [.. pinned.Paths] } : null
        : _pinRestore is { } restore ? restore.Folder
        : _pinPicturesUnrestored;

    // A resumed session's saved pin that the favorites couldn't be read to rebuild (review #11); any pin, unpin or forget clears it.
    private string? _pinUnrestored;

    // A resumed session's pinned folder that couldn't be reached, or whose load was stopped (2026-12-20, the review series' #5): kept for the save,
    // cleared as _pinUnrestored is.
    private Sessions.StoredPinnedPictures? _pinPicturesUnrestored;

    /// <summary>A resumed session's pin waiting for the idle line (2026-12-20): the saved category's name, or a folder's label and files.</summary>
    private sealed class PinRestore(string? saved, Sessions.StoredPinnedPictures? folder)
    {
        public string? Saved { get; } = saved;

        public Sessions.StoredPinnedPictures? Folder { get; } = folder;
    }

    /// <summary>
    /// The resumed pin <see cref="TakePinRestoreAsync"/> loads at the idle line's top, and the token its load commits by: a pin, an unpin or a forget
    /// (another resume's too) during the load clears it, and the load's result is dropped (acts run under the watch).
    /// </summary>
    private PinRestore? _pinRestore;

    /// <summary>
    /// A resumed session's pin (K1), noted for the idle line's top (<see cref="TakePinRestoreAsync"/>), which loads it off the screen's thread
    /// (2026-12-20, the review series' #6: a folder of hundreds decoded on it froze the screen). Quiet when the session had none.
    /// </summary>
    private void RestorePin(string? saved, Sessions.StoredPinnedPictures? folder)
    {
        bool hasFolder = folder is { Label.Length: > 0, Paths.Count: > 0 };
        _pinRestore = hasFolder || saved is not null ? new PinRestore(hasFolder ? null : saved, hasFolder ? folder : null) : null;
    }

    /// <summary>
    /// The idle line's top (2026-12-20): a resumed pin loaded under the watch (Esc stops it, and the session keeps the pin). The saved category pinned
    /// as it stands now; a name that is no longer a category pins nothing, said. Since review #11 (2026-11-29) neither the vision check nor the size
    /// check runs (the pin is kept and <see cref="PinnedParts"/> says why it isn't sent), and favorites that can't be read keep the saved name instead
    /// of saying it's gone. A folder's (2026-12-19): the files pinned then, those still there; none there with no folder of theirs reachable (a share
    /// offline, a drive not mounted, the review series' #5) keeps the pin, said, and none there in a folder that is there is gone, said.
    /// </summary>
    private async Task TakePinRestoreAsync(CancellationToken cancellationToken)
    {
        if (_pinRestore is not { } restore)
        {
            return;
        }

        if (restore.Folder is { } folder)
        {
            var files = new PictureSet(folder.Label, null, [.. folder.Paths.Select(p => PictureSet.OfFile(p))]) { Folder = true };
            var loaded = await FavoritesWorkAsync(FavoritesText.Pinning, token => Task.Run(() => RestoredPin(files, folder.Paths, token), token), cancellationToken).ConfigureAwait(false);
            if (!ReferenceEquals(_pinRestore, restore))
            {
                return;   // pinned, unpinned or forgotten while it loaded
            }

            _pinRestore = null;
            if (loaded is null)
            {
                _pinPicturesUnrestored = folder;
                SayRestoreStopped(folder.Label, cancellationToken);
            }
            else if (loaded.Pinned is { } back)
            {
                Commit(back, files.Items.Count, _transcript);
            }
            else if (loaded.Unreachable)
            {
                _pinPicturesUnrestored = folder;
                _transcript.Warning(Viewer.PicturesText.PinUnreachable(folder.Label));
            }
            else
            {
                _transcript.Notice(Viewer.PicturesText.PinGone(folder.Label));
            }

            return;
        }

        string saved = restore.Saved!;
        var snapshot = FavoritesSnapshotNow();
        if (!snapshot.Sure)
        {
            _pinRestore = null;
            _pinUnrestored = saved;
            _transcript.Warning(FavoritesText.PinUnrestored(saved.Length == 0 ? null : saved));
            return;
        }

        if (saved.Length > 0 && snapshot.Category(saved) is null)
        {
            _pinRestore = null;
            _transcript.Notice(FavoritesText.PinGone(saved));
            return;
        }

        string? category = saved.Length == 0 ? null : saved;
        var set = FavoritesSet(category);
        // No limits: PinnedParts says why one isn't sent.
        var built = await FavoritesWorkAsync(FavoritesText.Pinning, token => Task.Run(() => RestoredPin(set, [.. set.Items.Select(i => i.FullPath)], token), token), cancellationToken).ConfigureAwait(false);
        if (!ReferenceEquals(_pinRestore, restore))
        {
            return;
        }

        _pinRestore = null;
        if (built is null)
        {
            _pinUnrestored = saved;
            SayRestoreStopped(category ?? FavoritesText.AllFavorites, cancellationToken);
        }
        else if (built.Pinned is { } pin)
        {
            Commit(pin, set.Items.Count, _transcript);
        }
        else if (built.Unreachable)
        {
            _pinUnrestored = saved;   // as a picture folder's pin (2026-12-24, the review's #12: a share offline lost it for good)
            _transcript.Warning(FavoritesText.PinUnreachable(category));
        }
        else
        {
            _transcript.Error(built.Error!);
        }
    }

    // A resumed pin's load stopped with Esc: the session keeps it, said; quiet when the screen is ending.
    private void SayRestoreStopped(string label, CancellationToken cancellationToken)
    {
        if (!cancellationToken.IsCancellationRequested)
        {
            _transcript.Warning(FavoritesText.PinRestoreStopped(label));
        }
    }

    /// <summary>
    /// A resumed pin's files loaded (any thread), a folder's or a category's (since 2026-12-24): none there and no folder of theirs reachable is
    /// <see cref="PinBuild.Unreachable"/>: a share offline or a drive not mounted is not the files gone. A set with no pictures is only empty.
    /// </summary>
    private PinBuild RestoredPin(PictureSet files, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var built = BuildPin(files, default, cancellationToken);
        if (built.Pinned is null && paths.Count > 0 && !paths.Any(p => Path.GetDirectoryName(p) is { Length: > 0 } parent && Directory.Exists(parent)))
        {
            return built with { Unreachable = true };
        }

        return built;
    }

    /// <summary>
    /// A category renamed in this conversation (K1): the live pin takes the new name, so the next save writes it, and its heading part names
    /// it (review #96, 2026-11-29: the model was still told the old name).
    /// </summary>
    internal void PinRenamed(string from, string to)
    {
        if (_pinned is { Category: { } category } pinned && string.Equals(category, from, StringComparison.OrdinalIgnoreCase))
        {
            var parts = pinned.Parts.ToList();
            if (parts.Count > 0 && parts[0] is TextContent)
            {
                parts[0] = new TextContent(FavoritesText.PinnedHeading(to, FavoritesSnapshotNow().Category(to)?.Note));
            }

            _pinned = pinned with { Category = to, Label = FavoritesText.SetLabel(to), Parts = parts };
        }
    }

    /// <summary>
    /// <c>/favorites pin &lt;category&gt;</c> (the pin improvement, G15): the set's present pictures loaded now and frozen (K2), refused when the set
    /// alone is over half of either picture cap or the model can't see pictures. A new pin replaces the old, said. Since 2026-12-19 a picture folder's
    /// rows too, and loaded under the watch (Esc stops it): a folder of hundreds would hold the screen for seconds.
    /// </summary>
    private async Task PinSetAsync(PictureSet set, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (!ModelSeesPictures())
        {
            sink.Error(FavoritesText.ModelCantSee);
            return;
        }

        var effective = _effective();
        var limits = new Llm.PictureBudget(effective.LlmPictureKeep, PictureMegabytes(effective));
        if (await FavoritesWorkAsync(FavoritesText.Pinning, token => Task.Run(() => BuildPin(set, limits, token), token), cancellationToken).ConfigureAwait(false) is not { } built)
        {
            return;
        }

        if (built.Pinned is not { } pin)
        {
            sink.Error(built.Error!);
            return;
        }

        var (pictures, bytes) = Llm.PictureBudget.Measure([new ChatMessage(ChatRole.User, [.. pin.Parts])]);
        if (!limits.HalfFits(pictures, bytes))   // review #1: 0 is no limit, Apply's MB
        {
            sink.Error(FavoritesText.PinTooLarge(pin.Name, pictures, Llm.PictureBudget.FormatMegabytes(bytes), effective.LlmPictureKeep, PictureMegabytes(effective)));
            return;
        }

        Commit(pin, set.Items.Count, sink);
    }

    /// <summary>Tests: called with the load's token before each picture a pin loads (2026-12-19), so an Esc lands while it is loading.</summary>
    internal Action<CancellationToken>? PinLoadingForTests { get; set; }

    // A pin loaded, or why not.
    private sealed record PinBuild(FavoritesPinned? Pinned, string? Error = null, bool Unreachable = false);

    /// <summary>
    /// The set's present pictures loaded into a pin (review #11, 2026-11-29: shared by a new pin and a resumed one), its heading first; null with
    /// why (none there, or past half of either of <paramref name="limits"/> already, review #6: decoding stops there; a limit of 0 is none). Reads
    /// files only, so any thread (2026-12-19).
    /// </summary>
    private PinBuild BuildPin(PictureSet set, Llm.PictureBudget limits, CancellationToken cancellationToken)
    {
        var parts = new List<AIContent>();
        var paths = new List<string>();
        long bytes = 0;
        foreach (var item in set.Items)
        {
            PinLoadingForTests?.Invoke(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!limits.HalfFits(paths.Count + 1, 0))
            {
                // Review #6 (2026-11-29): one more is over half the count cap already; stop decoding (a big set took seconds) and refuse.
                return new PinBuild(null, FavoritesText.PinTooManyPictures(set.Name, limits.Pictures));
            }

            if (!File.Exists(item.FullPath) || ImageFile.Load(item.FullPath, out _) is not { } image)
            {
                continue;
            }

            bytes += image.Bytes.LongLength;
            if (!limits.HalfFits(0, bytes) && !ReferenceEquals(item, set.Items[^1]))
            {
                return new PinBuild(null, FavoritesText.PinTooManyMegabytes(set.Name, limits.Megabytes));   // the last one's whole size is known: the caller says it
            }

            parts.Add(new TextContent(FavoritesText.PinnedPictureLabel(item.Name, item.Favorite.Note)));
            parts.Add(Llm.ConversationHistory.ImagePart(image));
            paths.Add(item.FullPath);
        }

        if (paths.Count == 0)
        {
            return new PinBuild(null, set.Items.Count == 0 ? set.Empty : set.AllMissing);
        }

        parts.Insert(0, new TextContent(FavoritesText.PinnedHeading(set.Name, set.Note)));
        return new PinBuild(new FavoritesPinned(set.Folder ? null : set.Name, set.Mark + " " + set.Title, paths, parts, _time.GetLocalNow(), set.Folder ? set.Title : null));
    }

    // A built pin made the conversation's, the one before replaced (said), the skip warning and the once-sent mark reset.
    private void Commit(FavoritesPinned pin, int setCount, INoticeSink sink)
    {
        string? before = _pinned?.Label;
        _pinned = pin;
        _pinUnrestored = null;
        _pinPicturesUnrestored = null;
        _pinRestore = null;
        Volatile.Write(ref _pinSkipSaid, (int)PinSkip.None);
        _session.Assistant?.ResetPinnedSent();
        sink.Notice(FavoritesText.Pinned(pin.Name, pin.Paths.Count, setCount - pin.Paths.Count, before));
    }

    /// <summary><c>/favorites unpin</c>: the pin dropped, said.</summary>
    private void UnpinFavorites(INoticeSink sink)
    {
        if (_pinned is null)
        {
            _pinUnrestored = null;
            _pinPicturesUnrestored = null;
            _pinRestore = null;
            sink.Notice(FavoritesText.NothingPinned);
            return;
        }

        ForgetPin(sink);
    }

    /// <summary>
    /// <c>/favorites clear all|&lt;category&gt;</c> (2026-11-29, the user's ask): the counts asked first (<see cref="PictureFavorites.ClearCounts"/>),
    /// then one write and the counts the clear itself made. Nothing to clear is said, unasked. The question is <see cref="ConfirmAsync"/>'s: the
    /// pane at the PC (over a reply too, <see cref="MidTurnClass.Pane"/>), on the page and the PC for the page's command. Files stay.
    /// </summary>
    private async Task ClearFavoritesAsync(string? category, INoticeSink sink, CancellationToken cancellationToken)
    {
        var store = FavoritesNow();
        var snapshot = store.Snapshot();
        if (PictureFavorites.ClearCounts(snapshot, category) is not { } counts)
        {
            sink.Error(FavoritesText.NoSuchCategory(category!, snapshot.Categories.Select(c => c.Name).ToList()));
            return;
        }

        string? named = category is null ? null : snapshot.Category(category)!.Name;
        if (counts.Unmarked + counts.Kept == 0)
        {
            sink.Notice(FavoritesText.NothingToClear(named));
            return;
        }

        if (!await ConfirmAsync(FavoritesText.ClearQuestion(named, counts.Unmarked, counts.Kept), cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(KeptNotice);
            return;
        }

        int unmarked, kept = 0;
        var outcome = named is null ? store.ClearAll(out unmarked) : store.ClearCategory(named, out unmarked, out kept);
        switch (outcome)
        {
            case FavoriteOutcome.Done:
                sink.Notice(FavoritesText.Cleared(named, unmarked, kept));
                break;
            case FavoriteOutcome.Unchanged:
                sink.Notice(FavoritesText.NothingToClear(named));
                break;
            default:
                sink.Error(FavoritesText.Refusal(outcome, named ?? FavoritesCommand.AllWord) ?? outcome.ToString());
                break;
        }
    }

    /// <summary>
    /// The pin dropped (gap review #4 T1): <c>/new</c>, <c>/clear</c>, a fresh Ralph or audit pass, <c>/code init</c>, a setting that reshapes
    /// the conversation, a profile switch and a resume each call it; <paramref name="sink"/> says so (null: quietly).
    /// </summary>
    internal void ForgetPin(INoticeSink? sink = null)
    {
        _pinUnrestored = null;
        _pinPicturesUnrestored = null;
        _pinRestore = null;
        Volatile.Write(ref _unpinOnIdle, 0);
        if (_pinned is not { } pinned)
        {
            return;
        }

        _pinned = null;
        sink?.Notice(FavoritesText.Unpinned(pinned.Name));
    }

    /// <summary>
    /// The pin's parts for this turn's request (G15), null with none, a bot's turn or a model that can't see pictures (T3: kept, not sent, said
    /// once); under the Claude Code server, once (G33).
    /// </summary>
    private IReadOnlyList<AIContent>? PinnedParts()
    {
        var (parts, skip) = PinnedPartsQuiet();
        if (_pinned is { } pinned && skip != PinSkip.None && Volatile.Read(ref _pinSkipSaid) != (int)skip)
        {
            var effective = _effective();
            _flow.Warning(skip == PinSkip.Unseen
                ? FavoritesText.PinNotSent(pinned.Name)
                : FavoritesText.PinNotSentTooLarge(pinned.Name, effective.LlmPictureKeep, PictureMegabytes(effective)));
        }

        Volatile.Write(ref _pinSkipSaid, (int)skip);
        return parts;
    }

    /// <summary>
    /// The pin's parts as the next request would carry them, and why not when it wouldn't (review #12, 2026-11-29): no warning, no flag, so
    /// <c>/usage</c>, its export and the size check can ask. Not sent to a model that can't see pictures, nor while the set is over half of a
    /// picture limit (<see cref="Llm.PictureBudget.HalfFits"/>, the rule the pin was taken by; review #92).
    /// </summary>
    private (IReadOnlyList<AIContent>? Parts, PinSkip Skip) PinnedPartsQuiet()
    {
        if (_pinned is not { } pinned)
        {
            return (null, PinSkip.None);
        }

        if (!ModelSeesPictures())
        {
            return (null, PinSkip.Unseen);
        }

        var effective = _effective();
        var (pictures, bytes) = Llm.PictureBudget.Measure([new ChatMessage(ChatRole.User, [.. pinned.Parts])]);
        return new Llm.PictureBudget(effective.LlmPictureKeep, PictureMegabytes(effective)).HalfFits(pictures, bytes)
            ? (pinned.Parts, PinSkip.None)
            : (null, PinSkip.TooLarge);
    }

    // ── Find missing ──

    /// <summary>
    /// The pane's Find missing (the relink improvement, gap review #6 Y2, #8 W2): each missing favorite looked for by name in the working folder,
    /// the images folder and the downloads folder (<see cref="WorkingDirectory.Find(string, string, CancellationToken, int, int)"/>), the same size and fingerprint
    /// relinked; under the watch. The notice counts found and still missing.
    /// </summary>
    private async Task<string> FindMissingFavoritesAsync(CancellationToken cancellationToken)
    {
        var store = FavoritesNow();
        var missing = store.Snapshot().Items.Where(i => !File.Exists(i.FullPath)).ToList();
        if (missing.Count == 0)
        {
            return FavoritesText.NoneMissing;
        }

        var roots = new List<WorkingDirectory> { _files.PinnedAt(_files.Root) };
        if (_images is { } images)
        {
            roots.Add(images);
        }

        roots.Add(_downloads);   // 2026-12-31: a downloaded picture can be a favorite too

        var result = await FavoritesWorkAsync(FavoritesText.Searching, token => Task.Run(() =>
        {
            int found = 0;
            foreach (var item in missing)
            {
                token.ThrowIfCancellationRequested();
                if (FindTwin(roots, item, token) is { } twin && store.Relink(item.Id, twin) == FavoriteOutcome.Done)
                {
                    found++;
                }
            }

            return new int[] { found };
        }, token), cancellationToken).ConfigureAwait(false);
        return result is null ? FavoritesText.Stopped : FavoritesText.FoundMissing(result[0], missing.Count - result[0]);
    }

    // A file by the favorite's name whose size and fingerprint match (only a favorite with both; W2: an offline file is never read).
    internal static string? FindTwin(IReadOnlyList<WorkingDirectory> roots, FavoriteItem item, CancellationToken cancellationToken)
    {
        if (item.Favorite.Size is not long size || item.Favorite.Fingerprint is not { } fingerprint)
        {
            return null;
        }

        // Review #29 and #30 (2026-11-29): the exact name (never a glob), no cap on the candidates (the walk's own budget holds), each one's size
        // read guarded (a file that can't be read is passed over), and hashed only on a size match.
        foreach (var root in roots)
        {
            foreach (string full in root.FindNamed(item.Name, cancellationToken, 12))
            {
                long length;
                try
                {
                    var info = new FileInfo(full);
                    if (!info.Exists || WorkingDirectory.IsOffline(full, info.Attributes))
                    {
                        continue;
                    }

                    length = info.Length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                if (length == size && PictureFavorites.Fingerprint(full, cancellationToken) is { } found && found.Hash == fingerprint)
                {
                    return full;
                }
            }
        }

        return null;
    }

    // ── ComfyUI input ──

    /// <summary>
    /// Whether a row offers Use as ComfyUI input (gap review #14 N1): a ComfyUI address set and a workflow that takes a picture. Since
    /// 2026-12-05 the picture menus ask too, on a window's thread at each right-click: the catalog scans under its own lock.
    /// </summary>
    internal bool ComfyInputOffered() =>
        !string.IsNullOrWhiteSpace(_effective().ComfyUrl) && ComfyCatalog(_settings).Workflows.Any(w => w.TakesImage);

    /// <summary>
    /// Use as ComfyUI input (N1): a workflow that takes a picture picked (the one there is, else a page of them), then
    /// <c>/comfy imagine &lt;workflow&gt; --image "&lt;path&gt;" </c> on the line for the prompt; a workflow taking two or three says the rest are the user's.
    /// <c>/favorites</c>' row and the picture menus' (2026-12-05) share it: <paramref name="fullPath"/> the picture, <paramref name="name"/> its
    /// name on the pick page.
    /// </summary>
    private async Task ComfyInputAsync(string fullPath, string name, INoticeSink sink, CancellationToken cancellationToken)
    {
        // A path holding " would split the draft's --image "…" (2026-12-06, review #33: a Mac file name may hold one): refused first, before any
        // workflow is picked, the draft left as it is.
        if (fullPath.Contains('"', StringComparison.Ordinal))
        {
            sink.Error(FavoritesText.ComfyInputQuote(name));
            return;
        }

        var workflows = ComfyCatalog(_settings).Workflows.Where(w => w.TakesImage).ToList();
        if (workflows.Count == 0 || string.IsNullOrWhiteSpace(_effective().ComfyUrl))
        {
            sink.Error(FavoritesText.NoComfyInput);
            return;
        }

        var workflow = workflows[0];
        if (workflows.Count > 1 && _pane.Enabled)
        {
            var page = new MenuPage(FavoritesText.ComfyPickTitle(name), workflows.Select(w => Spectre.Console.Markup.Escape(w.Name)).ToList(), FavoritesText.ActionKeys);
            var picked = await _menuPane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
            _menuPane.Close();
            if (picked is not { Row: >= 0 } chosen || chosen.Row >= workflows.Count)
            {
                return;
            }

            workflow = workflows[chosen.Row];
        }

        FillDraft($"/comfy imagine {workflow.Name} --image \"{fullPath}\" ", keepOld: true);
        if (workflow.ImageCount > 1)
        {
            sink.Notice(FavoritesText.ComfyMoreImages(workflow.Name, workflow.ImageCount));
        }
    }
}
