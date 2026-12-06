using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Obsidian;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

// ── /tree, /vault and /delete (2026-12-05: /browse merged into /tree, the user's ask) ─────────────────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary><c>/tree</c>'s line on the pane's path row after Enter opened a file in its default app. Pinned.</summary>
    public static string TreeOpenedLine(string relative) => NoticeGlyphs.OpenFile + "opened " + FileText.Name(relative) + " in its default app";

    /// <summary><c>/delete</c> with no path. Pinned.</summary>
    public const string DeleteUsageError = "Usage: /delete <path>";

    /// <summary><c>/delete</c>'s No (or the question closed). Pinned.</summary>
    public const string DeleteNothingNotice = "(nothing deleted)";

    /// <summary>Headless <c>/delete</c> (2026-12-05): never a message to the model, nothing deleted. Pinned.</summary>
    public const string DeleteNeedsScreen = "/delete works on the screen or the Web UI, where it can ask first.";

    /// <summary>
    /// <c>/delete</c>'s question (2026-12-05, the user's ask: always after a yes): a link says only the link goes; a folder that everything
    /// in it goes; then where it goes, the bin or for good. The drive's own lack of a bin shows only after (<see cref="FileText.Deleted"/>). Pinned.
    /// </summary>
    public static string DeletePrompt(DeleteResult check, bool toBin)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.IsLink)
        {
            return TrashGlyph + "Delete the link " + FileText.Name(check.Relative) + "? Only the link goes; what it points to stays.";
        }

        string what = check.IsDirectory ? "the folder " + FileText.Name(check.Relative) + " and everything in it" : FileText.Name(check.Relative);
        return TrashGlyph + "Delete " + what + "? " + (toBin ? "It goes to the " + FileText.RecycleBinName + "." : "It is deleted for good.");
    }

    /// <summary><c>/delete</c>'s line after a Yes: the glyph and <see cref="FileText.Deleted"/>'s sentence. Pinned.</summary>
    public static string DeletedLine(DeleteResult done) => TrashGlyph + FileText.Deleted(done);

    /// <summary>
    /// <c>/tree [folder|file]</c> (2026-12-05, the user's ask: <c>/browse</c>'s pane under <c>/tree</c>'s name; until then <c>/tree</c> printed the
    /// text tree and <c>/browse</c> had the pane): the working directory's folders and files as 🌳 Tree on the pane, rooted at the sandbox's
    /// root and opened on the folder named, a file's folder with the file at the cursor. Enter opens a file as <see cref="OpenFromTreeAsync"/>
    /// says, the pane staying; Del deletes after a yes; Alt+M (or <c>@ mention</c>) closes it with the row on the input line. From the Web UI,
    /// or with no pane, the text tree (<see cref="TreeLines"/>) as before. <paramref name="underReply"/>: the mention waits for the live row's
    /// line to be taken (<see cref="InputLine.Editor.InsertLater"/>).
    /// </summary>
    private async Task HandleTreeAsync(string args, INoticeSink sink, bool underReply, CancellationToken cancellationToken)
    {
        if (FromWebNow || !_folderPane.Enabled)
        {
            await ShowWalkAsync(TreeLines(args, out string? error), error, TreeText.PaneLabel("/tree", args), sink, cancellationToken).ConfigureAwait(false);
            return;
        }

        // A file as well as a folder (2026-11-01, clickable links and paths): its folder opens with the file at the cursor.
        string folder = args.Trim();
        var outcome = _files.Resolve(folder, forWrite: false, out string full);
        bool file = false;
        if (outcome == FileOutcome.Ok && folder.Length > 0 && !Directory.Exists(full))
        {
            file = File.Exists(full);
            outcome = file ? FileOutcome.Ok : FileOutcome.Missing;
        }

        if (outcome != FileOutcome.Ok)
        {
            sink.Error(FileText.Error(outcome, folder, "list"));
            return;
        }

        string root = _files.Root;
        try
        {
            Directory.CreateDirectory(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left to the tree: the root opens as denied.
        }

        var effective = _effective();
        var tree = new FolderTree(new SandboxEntries(root, FileBrowserMode.Resolve(effective)), withFiles: true);
        int cursor = tree.ExpandTo(folder.Length == 0 ? root : full, selectFile: file);
        if (cursor < 0 || cursor >= tree.Visible.Count || !tree.Visible[cursor].IsFile)
        {
            tree.Expand(cursor);   // the folder named (or the root, or a hidden file's folder) open, its entries in view
        }

        var browse = new FolderBrowse(FolderText.TreeTitle, FolderText.TreeHint, OpenFromTreeAsync)
        {
            Delete = DeleteFromTreeAsync,
            Mention = true,
            ShowSizes = effective.FileTreeShowSizes,
            ExpandCap = TreeCap(effective),
        };
        if (await _folderPane.BrowseAsync(tree, cursor, browse, cancellationToken).ConfigureAwait(false) is { } mentioned
            && MentionOf(mentioned) is { } mention)
        {
            // Under a reply with a live row the mention waits for the line the watcher runs; with none (2026-12-06, review #5: nothing would ever
            // take it) it goes in at once.
            if (underReply && _keys.LiveRow)
            {
                _input.Chat.InsertLater(mention);
            }
            else
            {
                _input.Chat.InsertAtCursor(mention);
            }
        }
    }

    /// <summary><c>File /tree max entries</c>, clamped: the text tree's cap and ⊞ expand all's.</summary>
    private static int TreeCap(AppSettingsData effective) =>
        Math.Clamp(effective.FileTreeMaxLength, WorkingDirectory.MinTreeLength, WorkingDirectory.MaxTreeLength);

    /// <summary>
    /// The mention for a row's full path (2026-12-05), spelled as a pick from the <c>@</c> list writes one: relative, <c>/</c>-spelled, a
    /// folder with a trailing <c>/</c>, a space after; null for the root, which has no name to mention.
    /// </summary>
    private string? MentionOf(string full)
    {
        bool folder = Path.EndsInDirectorySeparator(full);
        string relative = _files.Relative(Path.TrimEndingDirectorySeparator(full)).Replace('\\', '/');
        if (relative.Length == 0 || relative == ".")
        {
            return null;
        }

        return "@" + relative + (folder && !relative.EndsWith('/') ? "/" : "") + " ";
    }

    /// <summary>
    /// 🌳's Enter on a file (2026-12-05, the user's pick: "smart Enter"): a picture to the picture viewer, a PDF to the Browser window's
    /// viewer, a video where video files play, as <c>/view</c> sends each; anything else (and a picture where there is no viewer) to its
    /// default app. The line the route answers goes on the path row, never the transcript.
    /// </summary>
    private async Task<(string Line, bool Error)> OpenFromTreeAsync(string full, CancellationToken cancellationToken)
    {
        string relative = _files.Relative(full);
        var sink = new PathRowSink();
        if (PdfFile.IsPdfPath(full))
        {
            OpenPdf(relative, sink);
            return sink.Answer;
        }

        if (ImageFile.IsImagePath(full) && _viewPicture is not null)
        {
            OpenInViewer(relative, sink);
            return sink.Answer;
        }

        if (VideoFile.IsVideoPath(full))
        {
            await PlayFileAsync(relative, sink, spinner: false, cancellationToken).ConfigureAwait(false);
            return sink.Answer;
        }

        var result = _files.Open(relative, _openFile, filesOnly: true);
        return result.Outcome == FileOutcome.Ok ? (TreeOpenedLine(result.Relative), false) : (FileText.Opened(result), true);
    }

    /// <summary>
    /// What a route said, for the pane's path row (2026-12-05): its first notice (the viewer's "opened" line, not the keys line after
    /// it), or its error, which wins.
    /// </summary>
    private sealed class PathRowSink : INoticeSink
    {
        private string? _notice;
        private string? _error;

        public (string Line, bool Error) Answer => _error is { } error ? (error, true) : (_notice ?? "", false);

        public void Notice(string text) => _notice ??= text;

        public void Warning(string text) => _notice ??= text;

        public void Error(string text) => _error ??= text;
    }

    // The favorites' guard (2026-12-06, review #12): the file tools', /delete's and the tree's Del, one rule.
    private readonly Favorites.FavoriteFileHooks _favoriteHooks;

    /// <summary>
    /// 🌳's Del (2026-12-05, the user's ask): <c>/delete</c>'s check, question and delete on the row, the question over the tree and the tree
    /// handed back. A refusal is the path row's error, nothing asked; No is the nothing line.
    /// </summary>
    private async Task<(string Line, bool Error, bool Removed)> DeleteFromTreeAsync(string full, CancellationToken cancellationToken)
    {
        string relative = _files.Relative(Path.TrimEndingDirectorySeparator(full));
        var check = await Task.Run(() => _files.DeleteCheck(relative, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (check.Outcome != FileOutcome.Ok)
        {
            return (FileText.Deleted(check), true, false);
        }

        // A favorite, or a folder holding one, is refused as the model's delete refuses it (2026-12-06, review #12): nothing asked.
        if (check.Full is { } full2 && _favoriteHooks.DeleteRefusal(full2) is { } favorite)
        {
            return (favorite, true, false);
        }

        var bin = _files.RecycleDeletes?.Invoke();
        if (!await _menu.ConfirmAsync(DeletePrompt(check, bin is not null), cancellationToken, close: false).ConfigureAwait(false))
        {
            return (DeleteNothingNotice, false, false);
        }

        var done = await Task.Run(() => _files.Delete(check, bin), cancellationToken).ConfigureAwait(false);
        return done.Outcome == FileOutcome.Ok ? (DeletedLine(done), false, true) : (FileText.Deleted(done), true, false);
    }

    /// <summary>
    /// <c>/delete &lt;path&gt;</c> (2026-12-05, the user's ask: as <c>/open</c> opens a file): the model's <c>delete</c> by the user's
    /// hand, always after a yes. <see cref="WorkingDirectory.DeleteCheck"/>'s refusals first (the root, <c>.git</c>, a folder holding a database
    /// or the app's folders), asked nothing; then the question (the page and the PC from the Web UI, the menu's yes/no on the screen, a typed
    /// <c>y</c> with no menus), then the delete to the bin under <c>File deletes to Recycle bin</c>. Never in a checkpoint: <c>/undo</c> can't
    /// bring it back, only the bin. Under a reply it asks on the pane over the reply, its lines through <paramref name="sink"/>.
    /// </summary>
    private async Task HandleDeleteAsync(string args, INoticeSink sink, CancellationToken cancellationToken)
    {
        string path = args.Trim();
        if (path.Length > 1 && path[0] == '"' && path[^1] == '"')
        {
            path = path[1..^1];
        }

        if (path.Length == 0)
        {
            sink.Error(DeleteUsageError);
            return;
        }

        var check = await Task.Run(() => _files.DeleteCheck(path, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (check.Outcome != FileOutcome.Ok)
        {
            sink.Error(FileText.Deleted(check));
            return;
        }

        if (check.Full is { } full && _favoriteHooks.DeleteRefusal(full) is { } favorite)
        {
            sink.Error(favorite);   // review #12: as the model's delete
            return;
        }

        var bin = _files.RecycleDeletes?.Invoke();
        if (!await ConfirmAsync(DeletePrompt(check, bin is not null), cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(DeleteNothingNotice);
            return;
        }

        var done = await Task.Run(() => _files.Delete(check, bin), cancellationToken).ConfigureAwait(false);
        if (done.Outcome == FileOutcome.Ok)
        {
            sink.Notice("(" + DeletedLine(done) + ")");
        }
        else
        {
            sink.Error(FileText.Deleted(done));
        }
    }

    /// <summary>
    /// <c>/vault [folder|file]</c> (2026-12-05, the user's pick: the same pane as <c>/tree</c>, 💎 Vault): <see cref="VaultRoot"/>'s checks
    /// unchanged, a path through a dot-folder the missing one as before, then the vault's notes and folders on the pane, dot-entries out.
    /// Enter opens a note in its default app; Del deletes a note or an attachment as <c>vault_delete</c> does, after a yes; no mention (the
    /// vault isn't under the sandbox). From the Web UI, or with no pane, the text tree (<see cref="VaultLines"/>).
    /// </summary>
    private async Task HandleVaultAsync(string args, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (FromWebNow || !_folderPane.Enabled)
        {
            await ShowWalkAsync(VaultLines(args, out string? walkError), walkError, TreeText.PaneLabel("/vault", args), sink, cancellationToken).ConfigureAwait(false);
            return;
        }

        var effective = _effective();
        if (VaultRoot(effective, out string? error) is not { } root)
        {
            sink.Error(error ?? "");
            return;
        }

        string folder = args.Trim();
        if (NamesADotFolder(folder))
        {
            sink.Error(TreeText.Error(new FileTreeResult(FileOutcome.Missing, folder, "", [], false)));
            return;
        }

        var vault = new WorkingDirectory(() => root, _time);
        var outcome = vault.Resolve(folder, forWrite: false, out string full);
        bool file = false;
        if (outcome == FileOutcome.Ok && folder.Length > 0 && !Directory.Exists(full))
        {
            file = File.Exists(full);
            outcome = file ? FileOutcome.Ok : FileOutcome.Missing;
        }

        if (outcome != FileOutcome.Ok)
        {
            sink.Error(FileText.Error(outcome, folder, "list"));
            return;
        }

        var tree = new FolderTree(new SandboxEntries(vault.Root, FileBrowserVisibility.HideHidden), withFiles: true);
        int cursor = tree.ExpandTo(folder.Length == 0 ? vault.Root : full, selectFile: file);
        if (cursor < 0 || cursor >= tree.Visible.Count || !tree.Visible[cursor].IsFile)
        {
            tree.Expand(cursor);
        }

        var browse = new FolderBrowse(FolderText.VaultTitle, FolderText.VaultHint, (path, _) =>
        {
            var result = vault.Open(vault.Relative(path), _openFile, filesOnly: true);
            return Task.FromResult(result.Outcome == FileOutcome.Ok ? (TreeOpenedLine(result.Relative), false) : (FileText.Opened(result), true));
        })
        {
            Delete = (path, token) => DeleteFromVaultAsync(vault.Root, path, token),
            ShowSizes = effective.FileTreeShowSizes,
            ExpandCap = TreeCap(effective),
        };
        await _folderPane.BrowseAsync(tree, cursor, browse, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 💎's Del (2026-12-05, the user's ask): the vault's own delete (<see cref="ObsidianVault.DeleteCheck"/>, then
    /// <see cref="ObsidianVault.Delete(VaultDeletePlan, bool)"/>, never for good), so a note goes where the vault sends deleted files and its
    /// links stay; the question names the notes still linking to it. A folder row is refused unasked. Not gated by
    /// <c>Obsidian allow delete (.trash)</c>: that switch is the model's; this is the user's own hand.
    /// </summary>
    private async Task<(string Line, bool Error, bool Removed)> DeleteFromVaultAsync(string root, string full, CancellationToken cancellationToken)
    {
        if (Directory.Exists(full))
        {
            return (ObsidianText.PaneFolderNotDeleted, true, false);
        }

        string target = Path.GetRelativePath(root, full).Replace('\\', '/');
        VaultDeletePlan? plan = null;
        string? refusal = await Task.Run(() => _vault.DeleteCheck(target, out plan, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (refusal is not null || plan is null)
        {
            return (refusal ?? "", true, false);
        }

        if (!await _menu.ConfirmAsync(ObsidianText.PaneDeletePrompt(plan.Relative, plan.ToBin, plan.LinkedFrom), cancellationToken, close: false).ConfigureAwait(false))
        {
            return (DeleteNothingNotice, false, false);
        }

        string done = await Task.Run(() => _vault.Delete(plan, forGood: false), cancellationToken).ConfigureAwait(false);
        if (done.StartsWith("Error: ", StringComparison.Ordinal))
        {
            return (done, true, false);
        }

        // The vault's sentence is several lines (the linking notes after its head): its first line, without the colon that led to the list.
        string first = done.Split('\n')[0].TrimEnd(':');
        return (ObsidianToolGlyph + " " + first, false, true);
    }
}
