using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.Speech;
using NeonSidekick.UI;

namespace NeonSidekick.Downloads;

/// <summary>The <c>/downloads</c> pane's and the downloads' words (2026-12-07, the <c>/downloads</c> plan). Pinned where said.</summary>
public static class DownloadText
{
    /// <summary>The command.</summary>
    public const string Word = "/downloads";

    /// <summary>The pane's title. Pinned.</summary>
    public const string Title = "📥 Downloads";

    /// <summary>
    /// The pane's hint row for what the cursor's row takes (2026-12-29, the user's pick: hints that match the row, in place of one row naming every key):
    /// <paramref name="words"/>, a <c>key = word</c> an act in the buttons' order, then the move keys on a queued row that has another to pass, then
    /// Esc. Fits 119 cells with every act. Pinned.
    /// </summary>
    public static string KeysFor(IEnumerable<string> words, bool moves) =>
        string.Join(" · ", [.. words, .. moves ? [MoveWord] : Array.Empty<string>(), "Esc = close"]);

    /// <summary>The hint row's move keys. Pinned.</summary>
    public const string MoveWord = "Shift+↑/↓ = move";

    /// <summary><c>/downloads</c>' own argument and its completion note; the other four are the downloaded pictures' (<see cref="Words"/>). Pinned.</summary>
    public const string ClearWord = "clear";

    public const string ClearNote = "take the finished downloads off the list; no file is deleted";

    /// <summary>
    /// The argument list's words and notes (2026-12-31, the user's ask: the pictures browser sessions saved, as every other picture folder has). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<CompletionItem> Words =
    [
        new(ClearWord, ClearNote),
        new(PictureFolderCommand.BrowseWord, "the pictures browser sessions saved, in a pane: a list with a preview"),
        new(PictureFolderCommand.ViewWord, "open the picture viewer on the browser downloads folder"),
        new(PictureFolderCommand.ThumbsWord, "open the browser downloads folder as thumbnails"),
        new(PictureFolderCommand.PurgeWord, "delete the pictures there; /browser clear downloads deletes every file"),
    ];

    /// <summary>The folder's words headless. Pinned.</summary>
    public const string NeedsScreen = "/downloads browse, view, thumbs and purge need the screen: their windows and the purge's question are the interactive app's.";

    /// <summary>The help line's summary.</summary>
    public const string HelpSummary = "see, pause, resume and cancel downloads";

    /// <summary>The usage of a word <c>/downloads</c> doesn't take. Pinned.</summary>
    public const string Usage = "Usage: /downloads [clear|browse|view|thumbs|purge]";

    // ── The downloads folder's purges (2026-12-31) ──

    /// <summary><c>/downloads purge</c>'s question: the pictures alone, with how many other items stay. Pinned.</summary>
    public static string PicturesPrompt(string path, int pictures, long bytes, bool toBin, string? noBinWhy, int spared, int others) =>
        (toBin ? $"🗑️ Send the pictures in {path} to the {FileText.RecycleBinName} — " : $"🗑️ Delete the pictures in {path} for good" + Why(noBinWhy) + " — ")
        + $"{FileText.Count(pictures, "picture", "pictures")}, {FileText.Size(bytes)}"
        + Kept(spared, others == 0 ? "" : $"{FileText.Count(others, "other item", "other items")} kept") + "?";

    /// <summary><c>/downloads purge</c> with no picture there, or none but favorites. Pinned.</summary>
    public static string NoPictures(string path, int others) =>
        $"(🗑️ no pictures in {path}" + (others == 0 ? ")" : $"; {FileText.Count(others, "other item", "other items")} kept, /browser clear downloads takes them)");

    /// <summary>The pictures went to the bin. Pinned.</summary>
    public static string PicturesSent(string path, int pictures, long bytes) =>
        $"(🗑️ sent the pictures in {path} to the {FileText.RecycleBinName}: {FileText.Count(pictures, "picture", "pictures")}, {FileText.Size(bytes)})";

    /// <summary><c>/browser clear downloads</c>' question. Pinned.</summary>
    public static string FolderPrompt(string path, string contents, bool toBin, string? noBinWhy, int spared, int running) =>
        (toBin ? $"🗑️ Send everything in {path} to the {FileText.RecycleBinName} — " : $"🗑️ Delete everything in {path} for good" + Why(noBinWhy) + " — ")
        + contents + Kept(spared, Running(running)) + "?";

    /// <summary>Nothing there but what is still coming. Pinned.</summary>
    public static string OnlyRunning(string path, int running) => $"(🗑️ nothing to delete in {path}: {Running(running)})";

    /// <summary>The downloads a purge leaves, as they aren't done; blank for none. Pinned.</summary>
    public static string Running(int running) => running == 0 ? "" : $"{FileText.Count(running, "download", "downloads")} still running {(running == 1 ? "is" : "are")} left alone";

    /// <summary>What stays, in the question's own parentheses; blank for nothing. Pinned.</summary>
    public static string Kept(int spared, string others)
    {
        string favorites = spared > 0 ? Favorites.FavoritesText.PurgeSpared(spared) : "";
        string both = favorites.Length > 0 && others.Length > 0 ? favorites + "; " + others : favorites + others;
        return both.Length == 0 ? "" : " (" + both + ")";
    }

    private static string Why(string? noBinWhy) => string.IsNullOrEmpty(noBinWhy) ? "" : $" ({noBinWhy})";

    /// <summary>The section headings. Pinned.</summary>
    public const string RunningHeading = "Running";

    public const string QueuedHeading = "Queued";

    public const string PausedHeading = "Paused";

    public const string FinishedHeading = "Finished";

    /// <summary>Nothing to list. Pinned.</summary>
    public const string NoneYet = "No downloads yet.";

    // ── The title row's buttons, each shown only where it applies to the cursor's row ──

    /// <summary>
    /// The home bar's own paused mark (2026-12-29, the user's ask: ⏸ is drawn as a blue emoji among one-color marks): one cell, in the text's color, so
    /// the two spaces ⏸ needed went with it. Pinned.
    /// </summary>
    public const string PauseButton = HomeAssistant.HomeBarText.PausedMark + "pause";

    public const string ResumeButton = "▶ resume";

    public const char PauseKey = 'p';

    public const string CancelButton = "✕ cancel";

    public const char CancelKey = 'x';

    public const string StartNowButton = "⏵ start now";

    public const char StartNowKey = 's';

    public const string ClearButton = "🧹 clear";

    public const char ClearKey = 'c';

    public const string DeleteButton = "🗑️ delete";

    public const char DeleteKey = 'd';

    public const string PurgeButton = "🗑️ purge orphans";

    public const char PurgeKey = 'o';

    /// <summary>A kind's glyph. Pinned.</summary>
    public static string Glyph(DownloadKind kind) => kind switch
    {
        DownloadKind.Model => "🦙",
        DownloadKind.Shared => "🧩",
        DownloadKind.Runtime => "⚙️",
        DownloadKind.Voice => "🎙️",
        DownloadKind.Update => "📦",
        DownloadKind.Image => "🐳",
        _ => "📄",
    };

    /// <summary>The update's row: <c>update v0.6.0</c>. Pinned.</summary>
    public static string UpdateRow(string version) => "update " + (version.StartsWith('v') ? version : "v" + version);

    /// <summary>An install's band while it fetches its second of three files. Pinned.</summary>
    public static string FileOf(int number, int count, string name) =>
        "file " + number.ToString(CultureInfo.InvariantCulture) + " of " + count.ToString(CultureInfo.InvariantCulture) + " · " + name;

    /// <summary>An install waiting on another's download of the same file. Pinned.</summary>
    public static string WaitingFor(string name) => "waiting for " + name;

    /// <summary>Callers waiting on one download. Pinned.</summary>
    public static string WaitingCount(int count) => "+" + count.ToString(CultureInfo.InvariantCulture) + " waiting";

    /// <summary>A pull's layers: <c>layers 3/7</c>. Pinned.</summary>
    public static string Layers(int done, int count) =>
        "layers " + done.ToString(CultureInfo.InvariantCulture) + "/" + count.ToString(CultureInfo.InvariantCulture);

    /// <summary>A disk refusal's tail when another download shares the drive (2026-12-07). Pinned.</summary>
    public static string SharingDisk(string other) => " (" + other + " is downloading to the same drive)";

    /// <summary>
    /// An embedded model's row name, its quant after its name (2026-12-07): the catalog holds several builds of one model under one name (four
    /// "Gemma 4 12B"s), so the name alone can't tell a queued row from the running one. Pinned.
    /// </summary>
    public static string ModelName(string display, string quant) => display + " " + quant;

    /// <summary>
    /// The llama.cpp runtime's row name, from <c>LlamaRelease.Name</c>: <c>llama.cpp (cuda)</c>. Pinned. The pick's row, the partials scan and
    /// the pane all name it this one way (2026-12-08, review fix #22: "Cuda" against "cuda" kept a paused row and its partial apart).
    /// </summary>
    public static string RuntimeName(string backend) => "llama.cpp (" + backend + ")";

    /// <summary>An install-only download ended whole. Pinned.</summary>
    public static string Installed(string name) => "📥 " + name + " installed";

    /// <summary>The lower rule's 📥 count of the other running downloads: <c>+2</c>. Pinned.</summary>
    public static string More(int count) => "+" + count.ToString(CultureInfo.InvariantCulture);

    /// <summary>A cancel under way. American spelling (2026-12-08, review fix #30), as every cancel word here.</summary>
    public const string Cancelling = "canceling…";

    /// <summary>✕ on a download that ran: stopped, its partial deleted. Pinned.</summary>
    public static string Cancelled(string name) => "📥 " + name + ": download canceled; its partial deleted";

    /// <summary>
    /// ✕ on a download whose partial wasn't all deleted (2026-12-08, review fix #82): a file another download writes or shares, or none of its
    /// own yet (a cancel while it waited). Pinned.
    /// </summary>
    public static string CancelledKept(string name) => "📥 " + name + ": download canceled";

    /// <summary>🗑️ on a partial a download writes now (2026-12-08, review fix #68): refused before anything goes. Pinned.</summary>
    public const string DownloadingNow = "it is downloading now";

    /// <summary>▶ or ⏵ under a reply (2026-12-08, review fixes #95 and #97): it starts at the idle line, never on the reply's watch. Pinned.</summary>
    public static string AfterTheReply(string name) => "📥 " + name + " starts when the reply ends";

    /// <summary>▶ on the runtime while a runtime download runs or waits already (2026-12-08, review fix #75). Pinned.</summary>
    public static string AlreadyInLine(string name) => "📥 " + name + " is downloading or queued already";

    /// <summary>✕ on a queued one: taken out of the line. Pinned.</summary>
    public static string Unqueued(string name) => "📥 " + name + " taken out of the queue";

    /// <summary>⏸ asked. Pinned.</summary>
    public static string Pausing(string name) => "📥 pausing " + name + "; ▶ resumes it where it stopped";

    /// <summary>▶ on a paused one: back in the line. Pinned.</summary>
    public static string Resuming(string name) => "📥 resuming " + name;

    /// <summary>🧹: how many went. Pinned.</summary>
    public static string Cleared(int count) => count == 0
        ? "no finished downloads to clear"
        : count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " finished download cleared" : " finished downloads cleared");

    /// <summary>A model's tool call stopped from the pane. Pinned.</summary>
    public const string CancelledByUser = "Error: the download was canceled by the user in /downloads.";

    /// <summary><c>docker_pull</c> stopped from the pane: the engine may go on. Pinned.</summary>
    public const string PullCancelledByUser = "Error: the pull was canceled by the user in /downloads; the engine may still finish it on its own.";

    /// <summary><c>docker_pull</c>'s audit outcome when the pane stopped it. Pinned.</summary>
    public const string PullCancelledAudit = "canceled in /downloads";

    /// <summary>✕'s yes/no. Pinned.</summary>
    public static string CancelPrompt(string name) => "Cancel " + name + " and delete what it downloaded?";

    /// <summary>
    /// 🗑️'s yes/no on a partial or an orphan. Pinned. <paramref name="toBin"/> (2026-12-08, review fix #72): the bin by its own name (the Trash
    /// on a Mac) when the delete goes there, "deleted for good" when <c>File › Delete to Recycle bin</c> is off.
    /// </summary>
    public static string DeletePrompt(string name, long bytes, bool toBin) =>
        "Delete " + name + " (" + ModelStore.SizeLabel(bytes) + ")? " + (toBin ? "It goes to the " + Files.FileText.RecycleBinName + "." : "It is deleted for good.");

    /// <summary>The purge's yes/no, worded as <see cref="DeletePrompt"/>, "it" for one (2026-12-08, review #56). Pinned.</summary>
    public static string PurgePrompt(int count, long bytes, bool toBin) =>
        "Delete " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " orphaned partial" : " orphaned partials") + " (" + ModelStore.SizeLabel(bytes) + ")? "
        + (count == 1
            ? (toBin ? "It goes to the " + Files.FileText.RecycleBinName + "." : "It is deleted for good.")
            : (toBin ? "They go to the " + Files.FileText.RecycleBinName + "." : "They are deleted for good."));

    /// <summary>A delete done. Pinned.</summary>
    public static string Deleted(string name) => "🗑️ " + name + " deleted";

    /// <summary>The purge done. Pinned.</summary>
    public static string Purged(int count) => "🗑️ " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " orphan deleted" : " orphans deleted");

    /// <summary>A delete that failed (the file in use). Pinned.</summary>
    public static string DeleteFailed(string name, string why) => "couldn't delete " + name + ": " + why;

    /// <summary>The caption while <c>/downloads</c>' first disk scan runs (2026-12-11: the page draws first, the scan lands after). Pinned.</summary>
    public const string CheckingDisk = "checking the disk…";

    /// <summary>The drive row's bar, in cells: <see cref="DriveCells"/>, half in a window under <see cref="DriveWideWidth"/> columns (2026-12-29).</summary>
    public const int DriveCells = 20;

    public const int DriveWideWidth = 100;

    /// <summary>
    /// The caption's drive row (2026-12-29, the user's ask: "why not have a bar there that shows the used and free space too"):
    /// <c>models drive C:  ▰▰▰▱▱  1,793.8 GB used · 253 GB free · 23 GB to come</c>, <paramref name="pending"/> (what the running and queued downloads still
    /// write) only while there is some, with the bar's lit and pending cells. Used is the total less the free. The bar rounds down, so it is full only
    /// on a full drive, but shows a cell of anything there is. With no total to read, the free space alone and no bar. Pinned.
    /// </summary>
    public static (string Text, (int Lit, int Pending)? Meter) DriveLine(ModelStore.DriveSpace? drive, long pending, int cells)
    {
        if (drive is not { } d)
        {
            return ("models drive", null);
        }

        string name = "models drive" + (d.Name.Length > 0 ? " " + d.Name : "");
        if (d.Total <= 0)
        {
            return (name + " " + DriveSize(d.Free) + " free", null);
        }

        long used = Math.Clamp(d.Total - d.Free, 0, d.Total);
        long coming = Math.Clamp(pending, 0, d.Total - used);
        int lit = used == 0 ? 0 : Math.Max(1, CellsOf(used));
        int next = coming == 0 ? 0 : Math.Clamp(CellsOf(used + coming) - lit, Math.Min(1, cells - lit), cells - lit);
        return (name + "  " + UI.LedMeter.Text(lit, next, cells) + "  " + DriveSize(used) + " used · " + DriveSize(d.Free) + " free"
            + (pending > 0 ? " · " + DriveSize(pending) + " to come" : ""), (lit, next));

        int CellsOf(long bytes) => (int)(bytes / (double)d.Total * cells);
    }

    /// <summary>The partials' own row under it: <c>3 partials hold 18.2 GB</c>. Pinned.</summary>
    public static string PartialsLine(int partials, long bytes) =>
        partials.ToString(CultureInfo.InvariantCulture) + (partials == 1 ? " partial holds " : " partials hold ") + ModelStore.SizeLabel(bytes);

    // A drive's sizes run past a terabyte: thousands apart, in GB as every other size here.
    private static string DriveSize(long bytes) => bytes >= 1_000_000_000_000
        ? (bytes / 1_000_000_000.0).ToString("#,0.#", CultureInfo.InvariantCulture) + " GB"
        : ModelStore.SizeLabel(bytes);

    /// <summary>A queued pick, said in place of the started notice. Pinned.</summary>
    public static string Queued(string name, string ahead) => "📥 " + name + " queued behind " + ahead + "; " + Word + " lists the line";

    /// <summary>A queue emptied (the switch off, a profile switch): how many paused or dropped. Pinned.</summary>
    public static string QueueEmptied(int count) =>
        "📥 " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " queued download" : " queued downloads") + " stopped; " + Word + " lists what's paused";

    /// <summary>A shared partial's words: the model's projector or its drafter (2026-12-08, review fix #105). Pinned.</summary>
    public const string ProjectorWord = "projector";

    public const string DrafterWord = "drafter";

    /// <summary>A shared file's or drafter's partial under a model's name: <c>drafter · 40%</c>.</summary>
    public static string PartOf(string part, double? fraction) =>
        fraction is { } f ? part + " · " + Math.Floor(f * 100).ToString(CultureInfo.InvariantCulture) + "%" : part;

    /// <summary>An orphan: a partial no catalog entry claims, or a stale temporary file.</summary>
    public const string OrphanNote = "orphan: no download claims it";

    /// <summary>A runtime partial for an older llama.cpp.</summary>
    public const string OldRuntimeNote = "an older llama.cpp's";

    /// <summary>The band's lines for a row.</summary>
    public static IReadOnlyList<string> Footer(DownloadEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var lines = new List<string>();
        if (entry.Host.Length > 0)
        {
            lines.Add("from " + entry.Host);
        }

        if (entry.Target.Length > 0)
        {
            lines.Add("to " + entry.Target);
        }

        if (entry.Detail is { Length: > 0 } detail)
        {
            lines.Add(detail);
        }

        if (entry.Waiting > 0)
        {
            lines.Add(WaitingCount(entry.Waiting));
        }

        if (entry.State == DownloadState.Verifying)
        {
            lines.Add("verifying its SHA-256 and size");
        }

        if (entry.Error is { Length: > 0 } error)
        {
            lines.Add("error: " + error);
        }

        return lines;
    }

    /// <summary>
    /// A row's text, plain (the pane escapes it): the glyph, the name padded to <paramref name="nameCells"/>, then a running one's bar, percent,
    /// sizes, rate and ETA; a finished one's size, time and result. Pinned.
    /// </summary>
    public static string Row(DownloadEntry entry, int nameCells)
    {
        var (head, bar, tail) = RowParts(entry, nameCells);
        return head + (bar ? Bar(entry.Fraction) : "") + tail;
    }

    /// <summary>A row's pieces: what stands before its bar, whether it has one, and what follows (2026-12-29: the pane draws the bar in the theme's LEDs).</summary>
    public static (string Head, bool Bar, string Tail) RowParts(DownloadEntry entry, int nameCells)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string name = UI.TextCells.Cell(entry.Name, Math.Max(8, nameCells));
        string head = Glyph(entry.Kind) + " " + name + "  ";
        string sizes = entry.Total is > 0 ? ModelStore.SizeLabel(entry.Received) + " / " + ModelStore.SizeLabel(entry.Total.Value) : ModelStore.SizeLabel(entry.Received);
        switch (entry.State)
        {
            case DownloadState.Running:
            case DownloadState.Verifying:
            {
                string row = " " + Percent(entry.Fraction) + "  " + sizes;
                if (entry.State == DownloadState.Verifying)
                {
                    return (head, true, row + "  verifying");
                }

                if (entry.Stopping)
                {
                    return (head, true, row + "  " + Cancelling);
                }

                if (entry.Rate > 0)
                {
                    row += "  " + ModelStore.SizeLabel((long)entry.Rate) + "/s";
                }

                if (entry.Eta is { } eta)
                {
                    row += "  ETA " + Clock(eta);
                }

                return (head, true, row);
            }

            case DownloadState.Queued:
                return (head + (entry.Total is > 0 ? ModelStore.SizeLabel(entry.Total.Value) : "") + "  queued", false, "");
            case DownloadState.Paused:
                return (head, true, " " + Percent(entry.Fraction) + "  " + sizes + "  paused");
            case DownloadState.Done:
                return (head + ModelStore.SizeLabel(entry.Total ?? entry.Received) + " · " + Clock((entry.Ended ?? entry.Started) - entry.Started) + " · done", false, "");
            case DownloadState.Cancelled:
                return (head + sizes + " · canceled", false, "");
            default:
                return (head + sizes + " · failed", false, "");
        }
    }

    /// <summary>A 10-cell bar: <c>█</c> done, <c>░</c> to go; all <c>░</c> without a total.</summary>
    public static string Bar(double? fraction)
    {
        int full = BarFilled(fraction);
        return new string('█', full) + new string('░', BarCells - full);
    }

    /// <summary>A row's bar, in cells.</summary>
    public const int BarCells = 10;

    /// <summary>A row's done cells, rounded down, so the bar is full only at 100%; none without a total.</summary>
    public static int BarFilled(double? fraction) => fraction is { } f ? (int)Math.Round(Math.Clamp(f, 0, 1) * BarCells, MidpointRounding.ToZero) : 0;

    /// <summary><c>42%</c>, right-aligned in four cells; <c>  —</c> without a total.</summary>
    public static string Percent(double? fraction) =>
        fraction is { } f ? (Math.Floor(Math.Clamp(f, 0, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%").PadLeft(4) : "   —";

    /// <summary>A span as <c>1:40</c> or <c>1:02:03</c>.</summary>
    public static string Clock(TimeSpan span)
    {
        long seconds = Math.Max(0, (long)span.TotalSeconds);
        return seconds >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    /// <summary>Headless <c>/downloads</c> (2026-12-07): the list's lines, <c>clear</c>'s answer, or the usage, or that the folder's words need the screen, as an error line.</summary>
    public static IReadOnlyList<string> Headless(string args, DownloadRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(registry);
        string word = args.Trim();
        if (string.Equals(word, ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            return [Cleared(registry.ClearFinished())];
        }

        if (PictureFolderCommand.Parse(word) is not (PictureFolderVerb.Bare or PictureFolderVerb.Unknown))
        {
            return ["[error] " + NeedsScreen];   // 2026-12-31, as /pasted's
        }

        return word.Length > 0 ? ["[error] " + Usage] : Lines(registry.Snapshot());
    }

    /// <summary>
    /// Headless's and the pane-less screen's lines: a heading per section with rows, <see cref="NoneYet"/> for none; the queued rows in the line's
    /// order (<paramref name="queued"/>, the pick queue's row ids), as the pane has them.
    /// </summary>
    public static IReadOnlyList<string> Lines(IReadOnlyList<DownloadEntry> entries, IReadOnlyList<int>? queued = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return [NoneYet];
        }

        int cells = NameCells(entries);
        var lines = new List<string>();
        foreach (var (heading, rows) in Sections(entries, queued ?? []))
        {
            lines.Add(heading + ":");
            lines.AddRange(rows.Select(e => "  " + Row(e, cells)));
        }

        return lines;
    }

    /// <summary>The name column's width: the widest name, at most 32 cells.</summary>
    public static int NameCells(IEnumerable<DownloadEntry> entries) => Math.Min(32, entries.Select(e => UI.TextCells.Width(e.Name)).DefaultIfEmpty(8).Max());

    /// <summary>
    /// The entries under their headings, in the pane's order: Running (Verifying with it), Queued in the line's order (<paramref name="queued"/>;
    /// a row it doesn't hold after, by id), Paused, Finished newest first; empty sections left out. The pane's list and the lines without it are
    /// both built from this (2026-12-08, review fix #108: the lines had the queue by id and the finished oldest first).
    /// </summary>
    public static IReadOnlyList<(string Heading, IReadOnlyList<DownloadEntry> Rows)> Sections(IReadOnlyList<DownloadEntry> entries, IReadOnlyList<int> queued)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(queued);
        var sections = new List<(string, IReadOnlyList<DownloadEntry>)>();
        void Add(string heading, IEnumerable<DownloadEntry> rows)
        {
            var list = rows.ToList();
            if (list.Count > 0)
            {
                sections.Add((heading, list));
            }
        }

        Add(RunningHeading, entries.Where(e => e.Active));
        Add(QueuedHeading, entries.Where(e => e.State == DownloadState.Queued).OrderBy(e => IndexIn(queued, e.Id)).ThenBy(e => e.Id));
        Add(PausedHeading, entries.Where(e => e.State == DownloadState.Paused));
        // The latest end first (2026-12-08, review #9): rows end out of their start order, so the reversed list wasn't it.
        Add(FinishedHeading, entries.Where(e => e.Finished).OrderByDescending(e => e.Ended ?? e.Started).ThenByDescending(e => e.Id));
        return sections;
    }

    private static int IndexIn(IReadOnlyList<int> queued, int id)
    {
        for (int i = 0; i < queued.Count; i++)
        {
            if (queued[i] == id)
            {
                return i;
            }
        }

        return int.MaxValue;
    }
}
