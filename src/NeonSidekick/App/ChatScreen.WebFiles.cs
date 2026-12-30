using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── The 🗂️ sheet's Files tab (2026-11-16, plan lucid-roaming-lantern #41, the user's ask: open the files the model made from the phone) ──
// The list itself is Files/MadeFiles (fed from the checkpoint journal's hooks, per tool call). Here: today's roots, the serve check every
// listed row and every request passes, and the view. Read on a Kestrel thread: the list is lock-guarded and the folders are read live.
// No PC path reaches the page: a row's folder is relative to its root, and its url is built here.

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The working folder and the images folder as today's settings place them, each with its root and the folder name a row shows before its
    /// own (2026-11-16, the review's #31: the roots and the serve check read them in one place).
    /// </summary>
    private List<(WorkingDirectory Directory, string Root, string Prefix)> MadeFileFolders()
    {
        var folders = new List<(WorkingDirectory, string, string)>(2);
        foreach (var (directory, prefix) in (ReadOnlySpan<(WorkingDirectory, string)>)[(_files, ""), (_images, "images")])
        {
            try
            {
                folders.Add((directory, directory.Root, prefix));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
                // A setting that names no folder: nothing under it.
            }
        }

        return folders;
    }

    /// <summary>The working folder and the images folder's roots; the made files' list takes only writes under these.</summary>
    private IReadOnlyList<string> MadeFileRoots() => [.. MadeFileFolders().Select(f => f.Root)];

    /// <summary>
    /// The serve check (2026-11-16, #41), at every request and for every listed row: <paramref name="full"/> under today's working or images
    /// folder, passing that root's read-side <see cref="WorkingDirectory.ResolveAsWritten"/> (no link out of it, no stream
    /// name; since 2026-12-30 never a mention of another file, the review's #2). The folder it is in and the path it resolves to; null: refused, as an unknown token is. A root that refuses it hands it to the next
    /// (the review's #10: an images folder inside the working folder).
    /// </summary>
    private (string Resolved, string Folder)? MadeFileServable(string full)
    {
        foreach (var (directory, root, prefix) in MadeFileFolders())
        {
            if (!MadeFiles.IsUnder(full, root))
            {
                continue;
            }

            string relative = Path.GetRelativePath(root, full);
            if (directory.ResolveAsWritten(relative, out string resolved) != FileOutcome.Ok)
            {
                continue;
            }

            // Joined with '/' on every system: a phone sees out/sub, never out\sub.
            string folder = (Path.GetDirectoryName(relative) ?? "").Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
            folder = prefix.Length == 0 ? folder : folder.Length == 0 ? prefix : prefix + "/" + folder;
            return (resolved, folder);
        }

        return null;
    }

    /// <summary>
    /// The Files tab's view (any thread, reads only): the made files still there and servable, newest first; one serve check and one look at the
    /// disk per row (the review's #13).
    /// </summary>
    private WebFilesView WebFilesNow()
    {
        var rows = new List<WebFileRow>();
        foreach (var file in _madeFiles.Listed(_ => true))
        {
            if (MadeFileServable(file.Full) is not { } served)
            {
                continue;
            }

            long length;
            try
            {
                var info = new FileInfo(served.Resolved);
                if (!info.Exists)
                {
                    continue;
                }

                length = info.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            string name = Path.GetFileName(file.Full);
            var type = MadeFileTypes.Of(name);
            rows.Add(new WebFileRow(name, served.Folder, FileText.Size(length), type.Kind.ToString().ToLowerInvariant(), MadeFileTypes.Glyph(type.Kind),
                WebUiHost.MadeFilePrefix + file.Token + "/" + Uri.EscapeDataString(name)));
        }

        return new WebFilesView(rows, _madeFiles.Trimmed);
    }

    /// <summary>A listed file's path past the serve check, for <paramref name="token"/> (a Kestrel thread); null: a 404. A file gone is the server's 410.</summary>
    private string? WebMadeFileOf(string token) =>
        _madeFiles.PathOf(token) is { } full && MadeFileServable(full) is { } served ? served.Resolved : null;

    /// <summary>
    /// The Files tab's tag: the list's version and today's two roots, hashed, since a <i>Working directory</i> change hides rows without
    /// touching the list.
    /// </summary>
    private string WebFilesTagNow() =>
        _madeFiles.Version.ToString(CultureInfo.InvariantCulture) + "-"
        + ((uint)WorkingDirectory.PathComparer.GetHashCode(string.Join('\n', MadeFileRoots()))).ToString("x", CultureInfo.InvariantCulture);
}
