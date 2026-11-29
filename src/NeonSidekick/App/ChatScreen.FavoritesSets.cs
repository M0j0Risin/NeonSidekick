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
    public sealed record FavoriteToolHooks(Func<string, CancellationToken, Task<bool?>>? Confirm, Func<bool>? IsPrivate = null, Action<string>? Marked = null, string NotAskedTail = "");

    // ── Shared ──

    // The set's present pictures, or null (said) when there are none; cancelled: Esc.
    private async Task<(FavoritesSnapshot Snapshot, string? Name, List<FavoriteItem>? Present, int Missing)> PresentSetAsync(string? category, IReadOnlyList<FavoriteItem>? items, INoticeSink sink, CancellationToken cancellationToken)
    {
        var snapshot = FavoritesSnapshotNow();
        string? name = category is null ? null : snapshot.Category(category)?.Name ?? category;
        var set = items ?? snapshot.Set(category) ?? [];
        if (set.Count == 0)
        {
            sink.Error(category is null ? FavoritesText.NoneYetError : FavoritesText.EmptyCategory(name!));
            return (snapshot, name, null, 0);
        }

        var (present, cancelled) = await ExistingFavoritesAsync(set, cancellationToken).ConfigureAwait(false);
        if (cancelled || present is null)
        {
            return (snapshot, name, null, 0);
        }

        if (present.Count == 0)
        {
            sink.Error(FavoritesText.AllMissing(set.Count));
            return (snapshot, name, null, set.Count);
        }

        return (snapshot, name, present, set.Count - present.Count);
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
    private async Task CopyFavoritesAsync(string? category, IReadOnlyList<FavoriteItem>? items, string? folder, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (_, name, present, missing) = await PresentSetAsync(category, items, sink, cancellationToken).ConfigureAwait(false);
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

        Say(sink, result.Error ?? FavoritesText.CopySummary(name, items is { Count: 1 } ? items[0].Name : null, result.Copied, result.Already, result.Renamed, missing + result.Unread, under.Length == 0 ? FavoritesText.TheWorkingFolder : under));
    }

    internal sealed record CopyResult(int Copied, int Already, int Renamed, int Unread, string? Error = null);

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

        int copied = 0, already = 0, renamed = 0, unread = 0;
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
                if (files.Resolve(tried, forWrite: false, out string there) == FileOutcome.Ok && File.Exists(there))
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
                    return new CopyResult(copied, already, renamed, unread, FileText.Error(written.Outcome, tried, "write", written.Detail));
                }

                copied++;
                renamed += n > 1 ? 1 : 0;
                goto next;
            }

            unread++;
        next:;
        }

        return new CopyResult(copied, already, renamed, unread);
    }

    // ── splash ──

    /// <summary>
    /// <c>/favorites splash [&lt;category&gt;]</c> (gap review G4, #12 P1): each present picture copied into the profile's splash folder through
    /// <see cref="SplashImages.Add"/> off the loop, one summary line.
    /// </summary>
    private async Task SplashFavoritesAsync(string? category, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (_, name, present, missing) = await PresentSetAsync(category, null, sink, cancellationToken).ConfigureAwait(false);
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

        sink.Notice(FavoritesText.SplashSummary(name, counts[0], counts[1], counts[2], counts[3] + missing, counts[4] == 1 && counts[0] > 0, robot));
    }

    // ── collage ──

    /// <summary>
    /// <c>/favorites collage [&lt;category&gt;]</c> (gap review G17): the set's first <see cref="Render.CollageHtml.MaxPictures"/> present pictures,
    /// captioned by their notes (else names), titled by the category, drawn through <c>render_collage</c>'s code and saved in the render
    /// folder, then attached to the line. Needs the browser as the tool does.
    /// </summary>
    private async Task CollageFavoritesAsync(string? category, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_rendering.Executable is null)
        {
            sink.Error(FavoritesText.NeedsBrowser);
            return;
        }

        var (_, name, present, missing) = await PresentSetAsync(category, null, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        var taken = present.Take(global::NeonSidekick.Render.CollageHtml.MaxPictures).ToList();
        var tool = new Llm.Tools.RenderCollageTool(_files.PinnedAt(_files.Root), _rendering, _images, _effective, _time);
        var answer = await FavoritesWorkAsync(FavoritesText.Drawing, async token =>
        {
            var pictures = new List<(byte[] Bytes, string Name, string? Caption)>(taken.Count);
            foreach (var item in taken)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    pictures.Add((await File.ReadAllBytesAsync(item.FullPath, token).ConfigureAwait(false), item.Name, item.Favorite.Note ?? Path.GetFileNameWithoutExtension(item.Name)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Diagnostics.DiagnosticLog.Warn("Favorites", $"The collage left {item.Name} out: {ex.Message}");
                }
            }

            return await tool.CollageAsync(pictures, name ?? FavoritesText.AllFavorites, token).ConfigureAwait(false) ?? "";
        }, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return;
        }

        if (answer is Llm.Tools.ToolImageResult { Images: [{ Path: { } saved }, ..] })
        {
            AttachPictures([(saved, null)]);
            sink.Notice(FavoritesText.CollageMade(name, taken.Count, missing, present.Count - taken.Count, saved));
            return;
        }

        sink.Error(answer.ToString() ?? FavoritesText.FailedError);
    }

    // ── album ──

    /// <summary>
    /// <c>/favorites album pdf|docx [&lt;category&gt;]</c> (gap review G18): a Markdown page built in memory (the title and the category's note,
    /// then each picture fitted to a JPEG with its note or name as caption, in the set's order), cut before the converters'
    /// <see cref="Pdf.PdfConverter.MaxInlineBytes"/>, converted by <c>/pdf</c>'s or <c>/docx</c>'s converter into the working folder's root as
    /// <c>favorites-&lt;category&gt;-&lt;date&gt;-&lt;time&gt;</c>.
    /// </summary>
    private async Task AlbumFavoritesAsync(string? category, FavoritesAlbum kind, INoticeSink sink, CancellationToken cancellationToken)
    {
        var (snapshot, name, present, missing) = await PresentSetAsync(category, null, sink, cancellationToken).ConfigureAwait(false);
        if (present is null)
        {
            return;
        }

        string? note = category is null ? null : snapshot.Category(category)?.Note;
        string title = name ?? FavoritesText.AllFavorites;
        string stem = "favorites-" + Comfy.ComfyStudio.SafeName(name ?? "all") + "-" + TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone).ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string to = stem + (kind == FavoritesAlbum.Pdf ? ".pdf" : Office.DocxConverter.Extension);
        var files = _files.PinnedAt(_files.Root);
        var answer = await FavoritesWorkAsync(FavoritesText.MakingAlbum, async token =>
        {
            var (markdown, put, cut) = await Task.Run(() => AlbumMarkdown(title, note, present, token), token).ConfigureAwait(false);
            if (put == 0)
            {
                return "Error: " + FavoritesText.AllMissing(present.Count);
            }

            string made = kind == FavoritesAlbum.Pdf
                ? await _pdf.ConvertAsync(new Pdf.PdfRequest(Markdown: markdown, Title: title, To: to, ByUser: true), token).ConfigureAwait(false)
                : new Office.DocxConverter(files, _time, _images).Convert(new Office.DocxRequest(Markdown: markdown, Title: title, To: to, ByUser: true), token);
            return made.StartsWith("Error", StringComparison.Ordinal) ? made : made + FavoritesText.AlbumTail(put, missing, cut);
        }, cancellationToken).ConfigureAwait(false);
        if (answer is not null)
        {
            Say(sink, answer.StartsWith("Error:", StringComparison.Ordinal) ? answer : answer);
        }
    }

    /// <summary>The album's Markdown: a heading, the note, then each picture as a fitted JPEG <c>data:</c> address and its caption; cut before the inline cap.</summary>
    internal static (string Markdown, int Put, int Cut) AlbumMarkdown(string title, string? note, IReadOnlyList<FavoriteItem> items, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        text.Append("# ").AppendLine(title).AppendLine();
        if (!string.IsNullOrWhiteSpace(note))
        {
            text.AppendLine(note.Trim()).AppendLine();
        }

        long budget = Pdf.PdfConverter.MaxInlineBytes - 1_000_000;
        int put = 0, cut = 0;
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(item.FullPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (!ImageFile.TryLoad(bytes, item.Name, out var image, out _, photo: true, maxSide: 1600) || image is null)
            {
                continue;
            }

            if (image.Bytes.LongLength > budget)
            {
                cut++;
                continue;
            }

            budget -= image.Bytes.LongLength;
            string caption = (item.Favorite.Note ?? Path.GetFileNameWithoutExtension(item.Name)).Replace('[', '(').Replace(']', ')');
            text.Append("![").Append(caption).Append("](data:").Append(image.MediaType).Append(";base64,").Append(Convert.ToBase64String(image.Bytes)).AppendLine(")");
            text.AppendLine().Append('*').Append(caption.Replace("*", "", StringComparison.Ordinal)).AppendLine("*").AppendLine();
            put++;
        }

        return (text.ToString(), put, cut);
    }

    // ── pin ──

    /// <summary>A pinned set (gap review #17 K2): its category, the pictures as pinned (their parts loaded once), when.</summary>
    private sealed record FavoritesPinned(string? Category, string Label, IReadOnlyList<string> Paths, IReadOnlyList<AIContent> Parts, DateTimeOffset At);

    private FavoritesPinned? _pinned;
    private bool _pinUnseenSaid;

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
        return FavoritesText.PinRule(pinned.Category, pinned.Paths.Count, Volatile.Read(ref _pinUnseenSaid), once);
    }

    /// <summary>What the session saves (G16): the pinned category's name, <c>""</c> for all favorites, null with no pin.</summary>
    private string? PinnedSetName => _pinned is { } pinned ? pinned.Category ?? "" : null;

    /// <summary>
    /// A resumed session's pin (K1): the saved category pinned as it stands now; a name that is no longer a category pins nothing, said.
    /// Quiet when the session had none.
    /// </summary>
    private void RestorePin(string? saved)
    {
        if (saved is null)
        {
            return;
        }

        if (saved.Length > 0 && FavoritesSnapshotNow().Category(saved) is null)
        {
            _transcript.Notice(FavoritesText.PinGone(saved));
            return;
        }

        PinFavorites(saved.Length == 0 ? null : saved, _transcript);
    }

    /// <summary>A category renamed in this conversation (K1): the live pin takes the new name, so the next save writes it.</summary>
    internal void PinRenamed(string from, string to)
    {
        if (_pinned is { Category: { } category } pinned && string.Equals(category, from, StringComparison.OrdinalIgnoreCase))
        {
            _pinned = pinned with { Category = to, Label = FavoritesText.SetLabel(to) };
        }
    }

    /// <summary>
    /// <c>/favorites pin &lt;category&gt;</c> (the pin improvement, G15): the set's present pictures loaded now and frozen (K2), refused when the set
    /// alone is over half of either picture cap or the model can't see pictures. A new pin replaces the old, said.
    /// </summary>
    private void PinFavorites(string? category, INoticeSink sink)
    {
        if (!ModelSeesPictures())
        {
            sink.Error(FavoritesText.ModelCantSee);
            return;
        }

        var snapshot = FavoritesSnapshotNow();
        string? name = category is null ? null : snapshot.Category(category)?.Name ?? category;
        var set = snapshot.Set(category) ?? [];
        var effective = _effective();
        var parts = new List<AIContent>();
        var paths = new List<string>();
        foreach (var item in set)
        {
            if (!File.Exists(item.FullPath) || ImageFile.Load(item.FullPath, out _) is not { } image)
            {
                continue;
            }

            parts.Add(new TextContent(FavoritesText.PinnedPictureLabel(item.Name, item.Favorite.Note)));
            parts.Add(Llm.ConversationHistory.ImagePart(image));
            paths.Add(item.FullPath);
        }

        if (paths.Count == 0)
        {
            sink.Error(set.Count == 0 ? (category is null ? FavoritesText.NoneYetError : FavoritesText.EmptyCategory(name!)) : FavoritesText.AllMissing(set.Count));
            return;
        }

        var (pictures, bytes) = Llm.PictureBudget.Measure([new ChatMessage(ChatRole.User, parts)]);
        if (pictures * 2 > effective.LlmPictureKeep || bytes * 2 > effective.LlmPictureMegabytes * 1024L * 1024L)
        {
            sink.Error(FavoritesText.PinTooLarge(name, pictures, Llm.PictureBudget.FormatMegabytes(bytes), effective.LlmPictureKeep, effective.LlmPictureMegabytes));
            return;
        }

        string? before = _pinned?.Label;
        parts.Insert(0, new TextContent(FavoritesText.PinnedHeading(name, category is null ? null : snapshot.Category(category)?.Note)));
        _pinned = new FavoritesPinned(name, FavoritesText.SetLabel(name), paths, parts, _time.GetLocalNow());
        _pinUnseenSaid = false;
        _session.Assistant?.ResetPinnedSent();
        sink.Notice(FavoritesText.Pinned(name, paths.Count, set.Count - paths.Count, before));
    }

    /// <summary><c>/favorites unpin</c>: the pin dropped, said.</summary>
    private void UnpinFavorites(INoticeSink sink)
    {
        if (_pinned is null)
        {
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
    /// The pin dropped (gap review #4 T1): <c>/new</c>, <c>/clear</c>, a fresh Ralph or audit pass, <c>/project-init</c>, a setting that reshapes
    /// the conversation, a profile switch and a resume each call it; <paramref name="sink"/> says so (null: quietly).
    /// </summary>
    internal void ForgetPin(INoticeSink? sink = null)
    {
        if (_pinned is not { } pinned)
        {
            return;
        }

        _pinned = null;
        sink?.Notice(FavoritesText.Unpinned(pinned.Category));
    }

    /// <summary>
    /// The pin's parts for this turn's request (G15), null with none, a bot's turn or a model that can't see pictures (T3: kept, not sent, said
    /// once); under the Claude Code server, once (G33).
    /// </summary>
    private IReadOnlyList<AIContent>? PinnedParts()
    {
        if (_pinned is not { } pinned)
        {
            return null;
        }

        if (!ModelSeesPictures())
        {
            if (!_pinUnseenSaid)
            {
                _pinUnseenSaid = true;
                _flow.Warning(FavoritesText.PinNotSent(pinned.Category));
            }

            return null;
        }

        _pinUnseenSaid = false;
        return pinned.Parts;
    }

    // ── Find missing ──

    /// <summary>
    /// The pane's Find missing (the relink improvement, gap review #6 Y2, #8 W2): each missing favorite looked for by name in the working folder
    /// and the images folder (<see cref="WorkingDirectory.Find(string, string, CancellationToken, int, int)"/>), the same size and fingerprint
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
    private static string? FindTwin(IReadOnlyList<WorkingDirectory> roots, FavoriteItem item, CancellationToken cancellationToken)
    {
        if (item.Favorite.Size is not long size || item.Favorite.Fingerprint is not { } fingerprint)
        {
            return null;
        }

        foreach (var root in roots)
        {
            var found = root.Find(item.Name, "", cancellationToken, 50, 12);
            if (found.Outcome != FileOutcome.Ok)
            {
                continue;
            }

            foreach (string relative in found.Paths)
            {
                if (root.Resolve(relative, forWrite: false, out string full) != FileOutcome.Ok || !File.Exists(full) || WorkingDirectory.IsOffline(full, File.GetAttributes(full)))
                {
                    continue;
                }

                if (new FileInfo(full).Length == size && PictureFavorites.Fingerprint(full, cancellationToken) is { } found2 && found2.Hash == fingerprint)
                {
                    return full;
                }
            }
        }

        return null;
    }

    // ── ComfyUI input ──

    /// <summary>Whether a row offers Use as ComfyUI input (gap review #14 N1): a ComfyUI address set and a workflow that takes a picture.</summary>
    private bool ComfyInputOffered() =>
        !string.IsNullOrWhiteSpace(_effective().ComfyUrl) && ComfyCatalog(_settings).Workflows.Any(w => w.TakesImage);

    /// <summary>
    /// Use as ComfyUI input (N1): a workflow that takes a picture picked (the one there is, else a page of them), then
    /// <c>/imagine &lt;workflow&gt; --image "&lt;path&gt;" </c> on the line for the prompt; a workflow taking two or three says the rest are the user's.
    /// </summary>
    private async Task ComfyInputAsync(FavoriteItem item, INoticeSink sink, CancellationToken cancellationToken)
    {
        var workflows = ComfyCatalog(_settings).Workflows.Where(w => w.TakesImage).ToList();
        if (workflows.Count == 0 || string.IsNullOrWhiteSpace(_effective().ComfyUrl))
        {
            sink.Error(FavoritesText.NoComfyInput);
            return;
        }

        var workflow = workflows[0];
        if (workflows.Count > 1 && _pane.Enabled)
        {
            var page = new MenuPage(FavoritesText.ComfyPickTitle(item.Name), workflows.Select(w => Spectre.Console.Markup.Escape(w.Name)).ToList(), FavoritesText.ActionKeys);
            var picked = await _menuPane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
            _menuPane.Close();
            if (picked is not { Row: >= 0 } chosen || chosen.Row >= workflows.Count)
            {
                return;
            }

            workflow = workflows[chosen.Row];
        }

        FillDraft($"/imagine {workflow.Name} --image \"{item.FullPath}\" ", keepOld: true);
        if (workflow.ImageCount > 1)
        {
            sink.Notice(FavoritesText.ComfyMoreImages(workflow.Name, workflow.ImageCount));
        }
    }
}
