using NeonSidekick.Diagnostics;
using NeonSidekick.Favorites;
using NeonSidekick.Images;
using static NeonSidekick.Viewer.ViewerNative;

namespace NeonSidekick.Viewer;

/// <summary>
/// The picture menu both picture windows open on a right-click (2026-10-04, the user's ask: the image tools on a thumbnail, or on
/// the viewer's picture, one picture at a time — the user's pick, no multi-select): its rows (<see cref="Build"/>), the edits run off
/// the window's thread through <see cref="PictureActions"/>, and the file's own actions — the path to the clipboard, Explorer
/// opened on the picture (shell32's <c>SHOpenFolderAndSelectItems</c>: the shell's own window, no process of ours started), the
/// picture attached to the chat or printed (both handed to the chat, <see cref="Attach"/> and <see cref="Print"/>, which runs them
/// on its own thread), and Delete, which the window does itself (its list changes). What a row did is told to the chat
/// (<see cref="Reported"/>), the windows having no line of their own. The app supplies the hooks (<c>Program</c>); with none, the
/// row does nothing and says so in the log.
/// </summary>
public static class PictureMenu
{
    /// <summary>The settings an edit reads, asked on the window's thread at each edit (<c>Program</c>: the effective settings). The defaults until then.</summary>
    public static Func<PictureEditSettings> Settings { get; set; } = static () => PictureEditSettings.Default;

    /// <summary>The picture (a full path) attached to the chat's next message. Called on a window's thread; must not block.</summary>
    public static Action<string>? Attach { get; set; }

    /// <summary>The picture (a full path) printed on the chat's thread. Called on a window's thread; must not block.</summary>
    public static Action<string>? Print { get; set; }

    /// <summary>
    /// Whether Use as ComfyUI input… is offered now (2026-12-05): a <c>ComfyUI › URL</c> and a workflow that takes a picture, read at each
    /// right-click; null, false or a throw leaves the row out, as <c>/favorites</c> does.
    /// </summary>
    public static Func<bool>? ComfyOffered { get; set; }

    /// <summary>The picture (a full path) used as a ComfyUI workflow's input on the chat's idle line (2026-12-05). Called on a window's thread; must not block.</summary>
    public static Action<string>? ComfyInput { get; set; }

    /// <summary>A line for the chat: what a row did (false) or why it failed (true). Any thread; must not block.</summary>
    public static Action<string, bool>? Reported { get; set; }

    /// <summary>
    /// Whether the chat is in a private conversation now (review #88, 2026-11-29): a mark or tag made in a window then says the favorite
    /// outlives it, as the chat's own marks do. Any thread; must not block. Null: never private.
    /// </summary>
    public static Func<bool>? IsPrivate { get; set; }

    // The private note after a mark that turned on, when the chat is private (a throw reads as not private: the note is advice).
    private static string WithPrivateNote(string line)
    {
        try
        {
            return IsPrivate?.Invoke() == true ? line + " " + FavoritesText.PrivateMarkNote : line;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Trace("Viewer", $"Private check failed: {ex.Message}");
            return line;
        }
    }

    /// <summary>
    /// A new file an edit wrote (2026-11-26, the review's #24): the source's full path and the new file's, never an overwrite. The chat lists it with
    /// the conversation's pictures when its source is one, so a private end deletes it with them. A pool thread; must not block.
    /// </summary>
    public static Action<string, string>? Created { get; set; }

    /// <summary>
    /// The loaded profile's splash folder, read at each press (2026-11-23, the user's ask: Add to the splash images), so a profile switch is
    /// followed; null greys the row.
    /// </summary>
    public static Func<string?>? SplashFolder { get; set; }

    /// <summary>Whether <c>Welcome splash</c> is <c>robot</c> now (2026-11-23): the added line says when the pictures show.</summary>
    public static Func<bool>? RobotSplash { get; set; }

    /// <summary>
    /// The loaded profile's folder, whose favorites the windows mark (2026-11-29, the picture favorites; gap review #10 U1), read at each
    /// use from any window thread, so a profile switch is followed; null (or no hook) leaves the favorite rows out and F doing nothing.
    /// </summary>
    public static Func<string?>? FavoritesProfile { get; set; }

    /// <summary>The first category row's command (2026-11-29): a category row is this plus its index in the list the menu was built with.</summary>
    public const int CategoryCommandBase = 1000;

    /// <summary>
    /// The rows for the picture at <paramref name="path"/>: Open in the viewer first in the thumbnail browser, and Show in the thumbnails first
    /// in the viewer (2026-11-29, the user's ask; greyed when <paramref name="thumbsAvailable"/> is false); Rotate and flip, Colour,
    /// Resize, Convert to (the picture's own format greyed) and Shrink the file as submenus; Strip metadata (lossless; greyed but for
    /// a JPEG, PNG, WebP or GIF, 2026-10-05); the file's actions; Delete apart; and the
    /// edit mode as a last row that cannot be chosen. Add to the splash images (2026-11-23) is greyed with no <paramref name="splashFolder"/>
    /// or for a picture already in it. Use as ComfyUI input… (2026-12-05) follows Attach only with <paramref name="comfyOffered"/>. Pure.
    /// </summary>
    public static IReadOnlyList<ContextMenuItem> Build(bool thumbs, string path, string mode, string? splashFolder = null, FavoriteMark? favorite = null, bool thumbsAvailable = true, bool comfyOffered = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(mode);
        var own = ImageFormats.ByExtension(path);
        var rows = new List<ContextMenuItem>();
        if (thumbs)
        {
            rows.Add(Row(PictureMenuText.OpenInViewer, PictureCommand.OpenInViewer));
            rows.Add(ContextMenuItem.Separator);
        }
        else
        {
            rows.Add(new ContextMenuItem(PictureMenuText.ShowInThumbs, (int)PictureCommand.ShowInThumbs, Enabled: thumbsAvailable));
            rows.Add(ContextMenuItem.Separator);
        }

        rows.Add(new ContextMenuItem(PictureMenuText.Rotate, Children:
        [
            Row(PictureMenuText.RotateRight, PictureCommand.RotateRight),
            Row(PictureMenuText.RotateLeft, PictureCommand.RotateLeft),
            Row(PictureMenuText.Rotate180, PictureCommand.Rotate180),
            ContextMenuItem.Separator,
            Row(PictureMenuText.FlipHorizontal, PictureCommand.FlipHorizontal),
            Row(PictureMenuText.FlipVertical, PictureCommand.FlipVertical),
        ]));
        rows.Add(new ContextMenuItem(PictureMenuText.Colour, Children:
        [
            Row(PictureMenuText.Grey, PictureCommand.Grey),
            Row(PictureMenuText.Sepia, PictureCommand.Sepia),
            Row(PictureMenuText.Negative, PictureCommand.Negative),
            Row(PictureMenuText.Polaroid, PictureCommand.Polaroid),
        ]));
        rows.Add(new ContextMenuItem(PictureMenuText.Resize, Children:
        [
            Row(PictureMenuText.Half, PictureCommand.Half),
            Row(PictureMenuText.Quarter, PictureCommand.Quarter),
            ContextMenuItem.Separator,
            .. new[] { PictureCommand.Fit3840, PictureCommand.Fit1920, PictureCommand.Fit1280, PictureCommand.Fit1024, PictureCommand.Fit512 }
                .Select(c => Row(PictureMenuText.Fit(PictureActions.FitSide(c)!.Value), c)),
        ]));
        rows.Add(new ContextMenuItem(PictureMenuText.Convert, Children:
        [
            .. new[] { PictureCommand.ToPng, PictureCommand.ToJpeg, PictureCommand.ToGif, PictureCommand.ToBmp }
                .Select(c => PictureActions.FormatOf(c)!)
                .Select((f, i) => new ContextMenuItem(f.Label, (int)(PictureCommand.ToPng + i), Enabled: f != own)),
        ]));
        rows.Add(new ContextMenuItem(PictureMenuText.Shrink, Children:
        [
            .. new[] { PictureCommand.Under2Mb, PictureCommand.Under1Mb, PictureCommand.Under500Kb, PictureCommand.Under200Kb }
                .Select(c => Row(PictureMenuText.Under(PictureActions.MaxKb(c)!.Value), c)),
        ]));
        rows.Add(new ContextMenuItem(PictureMenuText.StripMetadata, (int)PictureCommand.StripMetadata, Enabled: MetadataStripper.ContainerOfPath(path) is not null));
        rows.Add(ContextMenuItem.Separator);
        rows.Add(Row(PictureMenuText.CopyPath, PictureCommand.CopyPath));
        rows.Add(Row(PictureMenuText.ShowInFolderHere, PictureCommand.ShowInExplorer));
        rows.Add(Row(PictureMenuText.Attach, PictureCommand.Attach));
        if (comfyOffered)
        {
            rows.Add(Row(PictureMenuText.ComfyInput, PictureCommand.ComfyInput));
        }

        rows.Add(Row(PictureMenuText.Print, PictureCommand.Print));   // a Mac's too since 2026-10-08 (CUPS; left out from 2026-10-07 until then)
        rows.Add(new ContextMenuItem(PictureMenuText.AddToSplash, (int)PictureCommand.AddToSplash, Enabled: splashFolder is not null && !InFolder(path, splashFolder)));
        if (favorite is not null)
        {
            rows.Add(ContextMenuItem.Separator);
            rows.AddRange(FavoriteRows(favorite));
        }

        rows.Add(ContextMenuItem.Separator);
        rows.Add(Row(PictureMenuText.Delete, PictureCommand.Delete));
        rows.Add(ContextMenuItem.Separator);
        rows.Add(new ContextMenuItem(PictureMenuText.ModeNote(mode), Enabled: false));
        return rows;
    }

    /// <summary>
    /// ★ Favorite (checked on a favorite; greyed on a temporary copy, gap review G23, or while the store can't be written, review #53) and the Categories submenu (2026-11-29): one checked row
    /// per category in the user's order, the first <see cref="FavoritesText.MenuMaxCategories"/>, a greyed row naming the rest; with none, a
    /// greyed row saying where they're made. A click tags one category (the menu closes on it, gap review G3). Pure.
    /// </summary>
    public static IReadOnlyList<ContextMenuItem> FavoriteRows(FavoriteMark favorite)
    {
        ArgumentNullException.ThrowIfNull(favorite);
        var children = new List<ContextMenuItem>();
        if (favorite.Categories.Count == 0)
        {
            children.Add(new ContextMenuItem(FavoritesText.MenuNoCategories, Enabled: false));
        }
        else
        {
            for (int i = 0; i < Math.Min(favorite.Categories.Count, FavoritesText.MenuMaxCategories); i++)
            {
                var (name, on) = favorite.Categories[i];
                children.Add(new ContextMenuItem(name, CategoryCommandBase + i, Enabled: favorite.Markable, Checked: on));
            }

            if (favorite.Categories.Count > FavoritesText.MenuMaxCategories)
            {
                children.Add(new ContextMenuItem(FavoritesText.MenuMoreCategories(favorite.Categories.Count - FavoritesText.MenuMaxCategories), Enabled: false));
            }
        }

        return
        [
            favorite.Temporary
                ? new ContextMenuItem(FavoritesText.MenuTemporary, Enabled: false, Checked: false)
                : favorite.StoreWritable
                    ? new ContextMenuItem(FavoritesText.MenuFavorite, (int)PictureCommand.ToggleFavorite, Checked: favorite.IsFavorite)
                    : new ContextMenuItem(FavoritesText.MenuUnwritable, Enabled: false, Checked: favorite.IsFavorite),
            new ContextMenuItem(FavoritesText.MenuCategories, Children: children),
        ];
    }

    /// <summary>The category a row's command names in <paramref name="categories"/> (the list the menu was built with), or null. Pure.</summary>
    public static string? CategoryOf(int command, IReadOnlyList<string>? categories) =>
        categories is not null && command >= CategoryCommandBase && command - CategoryCommandBase < categories.Count ? categories[command - CategoryCommandBase] : null;

    /// <summary>The rows for the picture at <paramref name="path"/> with the edit mode in force now.</summary>
    internal static IReadOnlyList<ContextMenuItem> BuildNow(bool thumbs, string path) => BuildNow(thumbs, path, out _);

    /// <summary>The rows now, and the category names the category rows stand for (kept by the window beside the path, for the click).</summary>
    internal static IReadOnlyList<ContextMenuItem> BuildNow(bool thumbs, string path, out IReadOnlyList<string> categories)
    {
        var mark = MarkNow(path);
        categories = mark?.Categories.Select(c => c.Name).ToList() ?? [];
        return Build(thumbs, path, ImageWords.EditModeNames[(int)SettingsNow().Mode], SplashFolderNow(), mark, ThumbsWindow.IsAvailable, ComfyOfferedNow());
    }

    /// <summary>
    /// Show in the thumbnails (2026-11-29, the user's ask), from the viewer's own thread: a favorites set (<paramref name="isSet"/>) opens the
    /// browser on the same set, <paramref name="path"/> selected; any other picture opens it on its folder, the picture selected. The browser
    /// opens, or the open one is pointed there and brought forward. A failure is logged as a warning; nothing is told to the chat.
    /// </summary>
    internal static void ShowInThumbs(string path, string? setCategory, bool isSet) =>
        ShowInThumbs(path, setCategory, isSet, ThumbsWindow.Open, ThumbsWindow.OpenSet);

    /// <summary><see cref="ShowInThumbs(string, string?, bool)"/> over the given opens (tests pass fakes).</summary>
    internal static void ShowInThumbs(string path, string? setCategory, bool isSet, Action<string, string?> open, Action<FavoriteSetOpen> openSet)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            if (isSet)
            {
                openSet(new FavoriteSetOpen(setCategory, Select: path));
            }
            else if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            {
                open(folder, path);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or ArgumentException or IOException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not open the thumbnails on {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    // ── Favorites (2026-11-29) ───────────────────────────────────────────

    /// <summary>The store of the profile loaded now, or null with none (no hook, or it failed: logged).</summary>
    internal static PictureFavorites? FavoritesNow()
    {
        try
        {
            return FavoritesProfile?.Invoke() is { Length: > 0 } directory ? new PictureFavorites(directory) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The favorites could not be reached: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The favorites as they stand, empty with no store (a paint's one read); <see cref="FavoritesSnapshot.Unknown"/> when they can't be read
    /// (review #32: not sure, so a delete keeps the file). Any thread; never throws.
    /// </summary>
    public static FavoritesSnapshot SnapshotNow()
    {
        try
        {
            return FavoritesNow()?.Snapshot() ?? FavoritesSnapshot.Empty;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The favorites could not be read: {ex.Message}");
            return FavoritesSnapshot.Unknown;
        }
    }

    /// <summary>
    /// What a delete must keep of <paramref name="path"/> (2026-11-29, review #32): a favorite, or anything while the favorites can't be read
    /// for certain. <see cref="IsFavorite"/> stays the titles' and captions' ★. Any thread; never throws.
    /// </summary>
    public static FavoriteGuard Protects(string path) => SnapshotNow().Guard(path);

    /// <summary>Whether the picture at <paramref name="path"/> is a favorite now (the titles' ★, the captions', the refused Del). Any thread; never throws.</summary>
    public static bool IsFavorite(string path)
    {
        try
        {
            return FavoritesNow()?.Snapshot().IsFavorite(path) == true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The favorites could not be read: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Whether a picture can be a favorite (gap review G23): a lasting file, not a temporary copy under the app's temp pictures folder. Pure but
    /// for the temp folder's path.
    /// </summary>
    public static bool Markable(string path) =>
        !string.IsNullOrEmpty(path) && !InTree(path, NeonSidekick.App.ChatScreen.PictureTempFolder);

    /// <summary>
    /// A favorites set as a window lists it (2026-11-29, phase 4b): its label (★ and the category's name, or All favorites) and the paths
    /// that are there, in the set's order; null when the category is gone. Read on a window's thread at each open and change; a missing
    /// file is left out (gap review #8 W2: an offline file is kept, read when shown).
    /// </summary>
    public static (string Label, IReadOnlyList<string> Paths)? SetNow(string? category)
    {
        var snapshot = SnapshotNow();
        if (snapshot.Set(category) is not { } set)
        {
            return null;
        }

        string label = FavoritesText.SetLabel(category is null ? null : snapshot.Category(category)?.Name ?? category);
        var paths = new List<string>(set.Count);
        foreach (var item in set)
        {
            try
            {
                if (File.Exists(item.FullPath) && NeonSidekick.Files.ImageFile.IsImagePath(item.FullPath))
                {
                    paths.Add(item.FullPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DiagnosticLog.Trace("Favorites", $"Left {item.Name} out of the set: {ex.Message}");
            }
        }

        return (label, paths);
    }

    /// <summary>The favorite rows' facts for the picture now; null with no store.</summary>
    internal static FavoriteMark? MarkNow(string path)
    {
        if (FavoritesNow() is not { } store)
        {
            return null;
        }

        try
        {
            var snapshot = store.Snapshot();
            var on = snapshot.CategoriesOf(path);
            return new FavoriteMark(snapshot.IsFavorite(path), !Markable(path), snapshot.Writable, snapshot.Categories.Select(c => (c.Name, on.Contains(c.Name, StringComparer.OrdinalIgnoreCase))).ToList());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The favorites could not be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// F or ★ Favorite on the picture at <paramref name="path"/> (any window's thread): marked or unmarked, the chat told. A temporary copy is
    /// refused (G23). A mark's size and fingerprint are filled on a pool thread after (G21). False when nothing changed.
    /// </summary>
    public static bool ToggleFavorite(string path)
    {
        string name = Path.GetFileName(path);
        if (FavoritesNow() is not { } store)
        {
            return false;
        }

        if (!Markable(path))
        {
            Report(FavoritesText.TemporaryCopy(name), true);
            return false;
        }

        var outcome = store.Toggle(path, out bool favorite);
        if (outcome != FavoriteOutcome.Done)
        {
            Report(FavoritesText.Refusal(outcome, name) ?? outcome.ToString(), true);
            return false;
        }

        Report(favorite ? WithPrivateNote(FavoritesText.Marked(name)) : FavoritesText.Unmarked(name), false);
        DiagnosticLog.Info("Viewer", $"{(favorite ? "Marked" : "Unmarked")} {path} a favorite.");
        if (favorite)
        {
            _ = store.FillLater();
        }

        return true;
    }

    /// <summary>A category row on the picture: tagged when it wasn't (marking it a favorite), untagged when it was. A category gone since the menu opened is said, never made (G34).</summary>
    public static bool ToggleCategory(string path, string category)
    {
        string name = Path.GetFileName(path);
        if (FavoritesNow() is not { } store)
        {
            return false;
        }

        if (!Markable(path))
        {
            Report(FavoritesText.TemporaryCopy(name), true);
            return false;
        }

        bool on = !store.Snapshot().CategoriesOf(path).Contains(category, StringComparer.OrdinalIgnoreCase);
        var outcome = store.SetCategory(path, category, on);
        if (outcome == FavoriteOutcome.Unchanged)
        {
            return false;
        }

        if (outcome != FavoriteOutcome.Done)
        {
            Report(FavoritesText.Refusal(outcome, outcome == FavoriteOutcome.CategoryNotFound ? category : name) ?? outcome.ToString(), true);
            return false;
        }

        Report(on ? WithPrivateNote(FavoritesText.Tagged(name, category)) : FavoritesText.Untagged(name, category), false);
        _ = store.FillLater();
        return true;
    }

    // Whether path lies under folder (any depth), by the folder's case rule.
    private static bool InTree(string path, string folder)
    {
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(root, Files.CaseRule.Comparison(folder));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>ComfyOffered at a right-click: a throw reads as not offered (logged), the row left out.</summary>
    internal static bool ComfyOfferedNow()
    {
        try
        {
            return ComfyOffered?.Invoke() == true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The ComfyUI workflows could not be read: {ex.Message}");
            return false;
        }
    }

    /// <summary>The hook's splash folder, null when none is wired or it throws (its summary back on it: 2026-12-06, review #48).</summary>
    private static string? SplashFolderNow()
    {
        try
        {
            return SplashFolder?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"The splash folder could not be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>Whether <paramref name="path"/> sits directly in <paramref name="folder"/>.</summary>
    private static bool InFolder(string path, string folder) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), Files.CaseRule.Comparison(folder));   // the folder's own case rule (review #25)

    /// <summary>
    /// An edit row run on the picture at <paramref name="path"/> on a pool thread; <paramref name="done"/> gets the outcome there (the
    /// window keeps it and posts itself a message). The outcome's line is told to the chat as it ends.
    /// </summary>
    internal static void Edit(string path, PictureCommand command, Action<PictureEditOutcome> done)
    {
        var settings = SettingsNow();
        _ = Task.Run(() =>
        {
            PictureEditOutcome outcome;
            try
            {
                outcome = PictureActions.Edit(path, command, settings);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                outcome = PictureEditOutcome.Failure(ImageText.Failed(ex.Message));
            }

            if (!outcome.Failed && outcome.Removed is { Length: > 0 } removed && outcome.Written is { Length: > 0 } converted)
            {
                // overwrite-original's conversion took the source: its favorite follows the new file (2026-11-29).
                try
                {
                    FavoritesNow()?.Repoint(removed, converted);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    DiagnosticLog.Warn("Viewer", $"The favorite could not follow {Path.GetFileName(converted)}: {ex.Message}");
                }
            }

            if (!outcome.Failed && outcome.Written is { Length: > 0 } rewritten)
            {
                // An in-place edit changed a favorite's bytes (2026-11-29, review #13): its old fingerprint goes, and a fill is queued.
                try
                {
                    if (FavoritesNow() is { } store)
                    {
                        store.ForgetFingerprint(rewritten);
                        _ = store.FillLater();
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    DiagnosticLog.Warn("Viewer", $"The favorite's fingerprint could not be dropped: {ex.Message}");
                }
            }

            if (!outcome.Failed && !outcome.Replaced && outcome.Written is { Length: > 0 } written)
            {
                try
                {
                    Created?.Invoke(path, written);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    DiagnosticLog.Warn("Viewer", Files.FileText.CreatedListenerFailedLogLine(ex.GetType().Name), ex);
                }
            }

            Report(outcome.Failed ? PictureMenuText.Failed(Path.GetFileName(path), outcome.Line) : PictureMenuText.Edited(outcome.Line), outcome.Failed);
            DiagnosticLog.Info("Viewer", $"Picture menu {command} on {path}: {outcome.Line}");
            done(outcome);
        });
    }

    /// <summary>
    /// A file action the window has nothing to change for — the path copied, Explorer, attach, print — run now, on the window's
    /// thread (an STA with OLE, which Explorer's call wants). False for any other command.
    /// </summary>
    internal static bool RunFileAction(string path, PictureCommand command, IReadOnlyList<string>? categories = null)
    {
        if (CategoryOf((int)command, categories) is { } category)
        {
            ToggleCategory(path, category);
            return true;
        }

        switch (command)
        {
            case PictureCommand.ToggleFavorite:
                ToggleFavorite(path);
                return true;
            case PictureCommand.CopyPath:
                if (OperatingSystem.IsMacOS() ? NeonSidekick.UI.MacClipboard.TrySetText(path) : NeonSidekick.UI.WindowsClipboard.TrySetText(path))
                {
                    Report(PictureMenuText.Copied(path), false);
                }
                else
                {
                    Report(PictureMenuText.CopyFailed, true);
                }

                return true;
            case PictureCommand.ShowInExplorer:
                if (OperatingSystem.IsMacOS())
                {
                    MacPictureMenu.ShowInFinder(path);   // Finder on the picture (2026-10-07), on the main thread the menu ran on
                }
                else if (ShowInExplorer(path) is { } error)
                {
                    Report(PictureMenuText.Failed(Path.GetFileName(path), error), true);
                }

                return true;
            case PictureCommand.Attach:
                Hand(Attach, path, "attach");
                return true;
            case PictureCommand.Print:
                Hand(Print, path, "print");
                return true;
            case PictureCommand.ComfyInput:
                Hand(ComfyInput, path, "use as ComfyUI input");
                return true;
            case PictureCommand.AddToSplash:
                AddToSplash(path);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The picture deleted (the viewer's double-Del's way, no confirmation — the user's call): to the Recycle bin while <c>File deletes to
    /// Recycle bin</c> is on (later on 2026-10-15; for good until then), else for good. True when it went.
    /// </summary>
    internal static bool Delete(string path)
    {
        if (Protects(path) is var guard && guard != FavoriteGuard.None)
        {
            Report(FavoritesText.DeleteGuardLine(guard, Path.GetFileName(path)), true);   // 2026-11-29: a favorite is unmarked first; none while unsure (review #32)
            return false;
        }

        try
        {
            var way = PictureDeletes.Delete(path);
            DiagnosticLog.Info("Viewer", $"Deleted {path} from the picture menu{PictureDeletes.LogTail(way)}.");
            Report(PictureMenuText.Deleted(Path.GetFileName(path), way), false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Report(PictureMenuText.Failed(Path.GetFileName(path), ViewerText.DeleteFailed(Path.GetFileName(path), ex.Message)), true);
            return false;
        }
    }

    /// <summary>The style the menu wears now: the theme in force, or the black look with <c>Themed external windows</c> off.</summary>
    internal static MenuStyle StyleNow(WindowChrome chrome) => MenuStyle.For(NeonSidekick.UI.Theme.Current, chrome.Themed());

    private static ContextMenuItem Row(string label, PictureCommand command) => new(label, (int)command);

    private static PictureEditSettings SettingsNow()
    {
        try
        {
            return Settings();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not read the image edit settings: {ex.Message}");
            return PictureEditSettings.Default;
        }
    }

    private static void Report(string line, bool error)
    {
        try
        {
            Reported?.Invoke(line, error);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn("Viewer", $"Could not tell the chat: {ex.Message}");
        }
    }

    /// <summary>
    /// Add to the splash images (2026-11-23, the user's ask): the picture copied into the profile's splash folder by <see cref="NeonSidekick.UI.SplashImages.Add"/>,
    /// as <c>set_splash_image</c> copies one; told to the chat either way. What the window owns (the folder, whether the robot is the splash) is
    /// read first on its thread, then the copy runs on a pool thread as <see cref="Edit"/>'s work does (2026-11-24, the last-7 review's #39: a
    /// large file held the window), so two adds may overlap: <see cref="NeonSidekick.UI.SplashImages.Add"/> takes the next free name then.
    /// </summary>
    private static void AddToSplash(string path)
    {
        string name = Path.GetFileName(path);
        if (SplashFolderNow() is not { } folder)
        {
            DiagnosticLog.Warn("Viewer", $"Nothing to add {name} to the splash images with: no splash folder.");
            return;
        }

        bool robot;
        try
        {
            robot = RobotSplash?.Invoke() == true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            robot = false;
        }

        _ = Task.Run(() => AddToSplash(path, name, folder, robot));
    }

    private static void AddToSplash(string path, string name, string folder, bool robot)
    {
        NeonSidekick.UI.SplashAdd added;
        try
        {
            added = NeonSidekick.UI.SplashImages.Add(folder, path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            added = new NeonSidekick.UI.SplashAdd(NeonSidekick.UI.SplashAddResult.Failed, "", false, ex.Message);
        }

        switch (added.Result)
        {
            case NeonSidekick.UI.SplashAddResult.Added:
                Report(PictureMenuText.AddedToSplash(Path.GetFileName(added.Target), added.Only, robot), false);
                DiagnosticLog.Info("Viewer", $"Picture menu AddToSplash: {path} to {added.Target}");
                break;
            case NeonSidekick.UI.SplashAddResult.Already:
                Report(PictureMenuText.SplashAlready(name), true);
                break;
            case NeonSidekick.UI.SplashAddResult.NotAnImage:
                Report(PictureMenuText.SplashNotAnImage(name), true);
                break;
            default:
                Report(PictureMenuText.SplashFailed(name, added.Detail), true);
                break;
        }
    }

    private static void Hand(Action<string>? hook, string path, string what)
    {
        if (hook is null)
        {
            DiagnosticLog.Warn("Viewer", $"Nothing to {what} {Path.GetFileName(path)} with: the chat is not listening.");
            return;
        }

        try
        {
            hook(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Report(PictureMenuText.Failed(Path.GetFileName(path), ex.Message), true);
        }
    }

    /// <summary>How long <see cref="ShowInFolderAsync"/> waits for the file browser: past it the pane goes on, and a failure that comes later is only logged.</summary>
    private static readonly TimeSpan ShowInFolderCap = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The picture shown in Explorer or Finder for a caller that is on no window's thread (2026-12-20, the user's ask: the <c>/favorites</c> and
    /// picture panes, which run on the pool); why it could not, or null. Never longer than <see cref="ShowInFolderCap"/>: a file on a share that has
    /// gone holds the thread it is asked on, not the pane.
    /// </summary>
    public static async Task<string?> ShowInFolderAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var shown = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            string? error;
            try
            {
                error = !File.Exists(path) ? PicturesText.AllGone(1)
                    : (OperatingSystem.IsMacOS() ? InFinder(path) : InExplorer(path)) is { } detail ? PictureMenuText.Failed(Path.GetFileName(path), detail)
                    : null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                error = PictureMenuText.Failed(Path.GetFileName(path), ex.Message);
            }

            if (error is not null)
            {
                DiagnosticLog.Warn("Viewer", $"Not shown in the file browser: {error}");   // the pane may have gone on without the answer
            }

            shown.TrySetResult(error);
        })
        {
            IsBackground = true,
            Name = "NeonSidekick show in folder",
        };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);   // the shell's call wants OLE, and OLE an STA (PictureWindowDrag)
        }

        thread.Start();
        try
        {
            return await shown.Task.WaitAsync(ShowInFolderCap).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            DiagnosticLog.Info("Viewer", $"The file browser has not answered for {Path.GetFileName(path)} yet.");
            return null;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static string? InFinder(string path) =>
        AppKitHost.Invoke(() =>
        {
            MacPictureMenu.ShowInFinder(path);
            return true;
        }, out _) ? null : "Finder could not be asked";

    // Explorer's window may come in front of the terminal only when the process in front lets it: AllowSetForegroundWindow, which is itself the
    // foreground's to give, so the input is shared with the terminal for that one call (WindowChrome.BringForward's way) and let go before the
    // shell is asked. Never held across the shell's call: one stuck on a dead share would hold the terminal's keyboard with it.
    // Since 2026-12-20 (the review series' #7, the user's pick) the right goes to the shell's Explorer alone, not to any process (ASFW_ANY): a folder
    // window Explorer runs in a process of its own (its "separate process" option) may open behind the terminal; no shell, nothing granted.
    private static unsafe string? InExplorer(string path)
    {
        int ole = OleInitialize(IntPtr.Zero);
        try
        {
            IntPtr foreground = GetForegroundWindow();
            uint theirs = foreground == IntPtr.Zero ? 0 : GetWindowThreadProcessId(foreground, IntPtr.Zero);
            uint ours = GetCurrentThreadId();
            bool attached = theirs != 0 && theirs != ours && AttachThreadInput(ours, theirs, true);
            try
            {
                IntPtr shell = GetShellWindow();
                uint pid = 0;
                if (shell != IntPtr.Zero && GetWindowThreadProcessId(shell, (IntPtr)(&pid)) != 0 && pid != 0)
                {
                    AllowSetForegroundWindow(pid);
                }
            }
            finally
            {
                if (attached)
                {
                    AttachThreadInput(ours, theirs, false);
                }
            }

            return ShowInExplorer(path);
        }
        finally
        {
            if (ole >= 0)
            {
                OleUninitialize();
            }
        }
    }

    // Explorer on the picture's folder with it selected: the shell's own call (an open folder window is reused), no process of ours. Why it
    // could not, or null.
    private static unsafe string? ShowInExplorer(string path)
    {
        IntPtr pidl = IntPtr.Zero;
        uint attributes = 0;
        int hr = SHParseDisplayName(path, IntPtr.Zero, &pidl, 0, &attributes);
        if (hr >= 0 && pidl != IntPtr.Zero)
        {
            try
            {
                hr = SHOpenFolderAndSelectItems(pidl, 0, null, 0);
            }
            finally
            {
                ILFree(pidl);
            }
        }

        return hr < 0 ? $"Explorer could not show it (0x{hr:X8})" : null;
    }
}
