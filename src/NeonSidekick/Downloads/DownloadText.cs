using System.Globalization;
using NeonSidekick.Speech;

namespace NeonSidekick.Downloads;

/// <summary>The <c>/downloads</c> pane's and the downloads' words (2026-12-07, the <c>/downloads</c> plan). Pinned where said.</summary>
public static class DownloadText
{
    /// <summary>The command.</summary>
    public const string Word = "/downloads";

    /// <summary>The pane's title. Pinned.</summary>
    public const string Title = "📥 Downloads";

    /// <summary>The pane's hint row. Pinned; fits 119 cells.</summary>
    public const string Keys = "p = pause/resume · x = cancel · s = start now · Shift+↑/↓ = move · c = clear finished · Esc = close";

    /// <summary><c>/downloads</c>' one argument and its completion note. Pinned.</summary>
    public const string ClearWord = "clear";

    public const string ClearNote = "take the finished downloads off the list";

    /// <summary>The help line's summary.</summary>
    public const string HelpSummary = "see, pause, resume and cancel downloads";

    /// <summary>The usage of a word <c>/downloads</c> doesn't take. Pinned.</summary>
    public const string Usage = "/downloads [clear]";

    /// <summary>The section headings. Pinned.</summary>
    public const string RunningHeading = "Running";

    public const string QueuedHeading = "Queued";

    public const string PausedHeading = "Paused";

    public const string FinishedHeading = "Finished";

    /// <summary>Nothing to list. Pinned.</summary>
    public const string NoneYet = "No downloads yet.";

    // ── The title row's buttons, each shown only where it applies to the cursor's row ──

    public const string PauseButton = "⏸ pause";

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

    /// <summary>The llama.cpp runtime's row name (a partial of it resumed): <c>llama.cpp (Cuda)</c>. Pinned.</summary>
    public static string RuntimeName(string backend) => "llama.cpp (" + backend + ")";

    /// <summary>An install-only download ended whole. Pinned.</summary>
    public static string Installed(string name) => "📥 " + name + " installed";

    /// <summary>The lower rule's 📥 count of the other running downloads: <c>+2</c>. Pinned.</summary>
    public static string More(int count) => "+" + count.ToString(CultureInfo.InvariantCulture);

    /// <summary>A cancel under way.</summary>
    public const string Cancelling = "cancelling…";

    /// <summary>✕ on a download that ran: stopped, its partial deleted. Pinned.</summary>
    public static string Cancelled(string name) => "📥 " + name + ": download cancelled; its partial deleted";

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
    public const string CancelledByUser = "Error: the download was cancelled by the user in /downloads.";

    /// <summary><c>docker_pull</c> stopped from the pane: the engine may go on. Pinned.</summary>
    public const string PullCancelledByUser = "Error: the pull was cancelled by the user in /downloads; the engine may still finish it on its own.";

    /// <summary>✕'s yes/no. Pinned.</summary>
    public static string CancelPrompt(string name) => "Cancel " + name + " and delete what it downloaded?";

    /// <summary>🗑️'s yes/no on a partial or an orphan. Pinned.</summary>
    public static string DeletePrompt(string name, long bytes) => "Delete " + name + " (" + ModelStore.SizeLabel(bytes) + ")? It goes to the Recycle Bin.";

    /// <summary>The purge's yes/no. Pinned.</summary>
    public static string PurgePrompt(int count, long bytes) =>
        "Delete " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " orphaned partial" : " orphaned partials") + " (" + ModelStore.SizeLabel(bytes) + ")? They go to the Recycle Bin.";

    /// <summary>A delete done. Pinned.</summary>
    public static string Deleted(string name) => "🗑️ " + name + " deleted";

    /// <summary>The purge done. Pinned.</summary>
    public static string Purged(int count) => "🗑️ " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " orphan deleted" : " orphans deleted");

    /// <summary>A delete that failed (the file in use). Pinned.</summary>
    public static string DeleteFailed(string name, string why) => "couldn't delete " + name + ": " + why;

    /// <summary>The caption's disk line: <c>models drive 412 GB free · 3 partials hold 18.2 GB</c>. Pinned.</summary>
    public static string DiskLine(long? free, int partials, long partialBytes)
    {
        string drive = free is { } bytes ? "models drive " + ModelStore.SizeLabel(bytes) + " free" : "models drive";
        return partials == 0 ? drive
            : drive + " · " + partials.ToString(CultureInfo.InvariantCulture) + (partials == 1 ? " partial holds " : " partials hold ") + ModelStore.SizeLabel(partialBytes);
    }

    /// <summary>A queued pick, said in place of the started notice. Pinned.</summary>
    public static string Queued(string name, string ahead) => "📥 " + name + " queued behind " + ahead + "; " + Word + " lists the line";

    /// <summary>A queue emptied (the switch off, a profile switch): how many paused or dropped. Pinned.</summary>
    public static string QueueEmptied(int count) =>
        "📥 " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " queued download" : " queued downloads") + " stopped; " + Word + " lists what's paused";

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
        ArgumentNullException.ThrowIfNull(entry);
        string name = UI.TextCells.Cell(entry.Name, Math.Max(8, nameCells));
        string head = Glyph(entry.Kind) + " " + name + "  ";
        string sizes = entry.Total is > 0 ? ModelStore.SizeLabel(entry.Received) + " / " + ModelStore.SizeLabel(entry.Total.Value) : ModelStore.SizeLabel(entry.Received);
        switch (entry.State)
        {
            case DownloadState.Running:
            case DownloadState.Verifying:
            {
                string row = head + Bar(entry.Fraction) + " " + Percent(entry.Fraction) + "  " + sizes;
                if (entry.State == DownloadState.Verifying)
                {
                    return row + "  verifying";
                }

                if (entry.Stopping)
                {
                    return row + "  " + Cancelling;
                }

                if (entry.Rate > 0)
                {
                    row += "  " + ModelStore.SizeLabel((long)entry.Rate) + "/s";
                }

                if (entry.Eta is { } eta)
                {
                    row += "  ETA " + Clock(eta);
                }

                return row;
            }

            case DownloadState.Queued:
                return head + (entry.Total is > 0 ? ModelStore.SizeLabel(entry.Total.Value) : "") + "  queued";
            case DownloadState.Paused:
                return head + Bar(entry.Fraction) + " " + Percent(entry.Fraction) + "  " + sizes + "  paused";
            case DownloadState.Done:
                return head + ModelStore.SizeLabel(entry.Total ?? entry.Received) + " · " + Clock((entry.Ended ?? entry.Started) - entry.Started) + " · done";
            case DownloadState.Cancelled:
                return head + sizes + " · cancelled";
            default:
                return head + sizes + " · failed";
        }
    }

    /// <summary>A 10-cell bar: <c>█</c> done, <c>░</c> to go; all <c>░</c> without a total.</summary>
    public static string Bar(double? fraction)
    {
        int full = fraction is { } f ? (int)Math.Round(Math.Clamp(f, 0, 1) * 10, MidpointRounding.ToZero) : 0;
        return new string('█', full) + new string('░', 10 - full);
    }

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

    /// <summary>Headless <c>/downloads</c> (2026-12-07): the list's lines, <c>clear</c>'s answer, or the usage as an error line.</summary>
    public static IReadOnlyList<string> Headless(string args, DownloadRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(registry);
        string word = args.Trim();
        if (string.Equals(word, ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            return [Cleared(registry.ClearFinished())];
        }

        return word.Length > 0 ? ["[error] " + Usage] : Lines(registry.Snapshot());
    }

    /// <summary>Headless's and the pane-less screen's lines: a heading per section with rows, <see cref="NoneYet"/> for none.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyList<DownloadEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return [NoneYet];
        }

        int cells = NameCells(entries);
        var lines = new List<string>();
        foreach (var (heading, rows) in Sections(entries))
        {
            lines.Add(heading + ":");
            lines.AddRange(rows.Select(e => "  " + Row(e, cells)));
        }

        return lines;
    }

    /// <summary>The name column's width: the widest name, at most 32 cells.</summary>
    public static int NameCells(IEnumerable<DownloadEntry> entries) => Math.Min(32, entries.Select(e => UI.TextCells.Width(e.Name)).DefaultIfEmpty(8).Max());

    /// <summary>The entries under their headings, in the pane's order: Running (Verifying with it), Queued, Paused, Finished; empty sections left out.</summary>
    public static IReadOnlyList<(string Heading, IReadOnlyList<DownloadEntry> Rows)> Sections(IReadOnlyList<DownloadEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sections = new List<(string, IReadOnlyList<DownloadEntry>)>();
        void Add(string heading, Func<DownloadEntry, bool> keep)
        {
            var rows = entries.Where(keep).ToList();
            if (rows.Count > 0)
            {
                sections.Add((heading, rows));
            }
        }

        Add(RunningHeading, e => e.Active);
        Add(QueuedHeading, e => e.State == DownloadState.Queued);
        Add(PausedHeading, e => e.State == DownloadState.Paused);
        Add(FinishedHeading, e => e.Finished);
        return sections;
    }
}
