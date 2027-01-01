using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Office;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.Unc;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>compare_documents(old, new, from_char?)</c> (2026-12-05, Item #21, feature idea #34, the user's pick): what changed between two
/// versions of a document, computed sentence by sentence by <see cref="DocumentCompare"/> rather than two whole reads compared in the model's
/// head. Either side is a PDF (every page's text up to <see cref="PdfReading.MaxPagesPerRead"/>, through <c>read_pdf</c>'s reader and cache), a
/// Word body (<see cref="OfficeReader.WordBody"/>: no notes, markers or hidden text, as a PDF made of it has none), or a text file (<c>read_file</c>'s
/// decoding and binary refusal), up to <see cref="DocumentCompare.MaxChars"/> a side. Excel and PowerPoint are refused, and so is a side on a
/// UNC share (copy it in first: <c>unc</c> is read for that sentence alone). A plan-mode read: it marks nothing seen and writes nothing.
/// The changes are paged with <c>from_char</c> as <c>read_office</c> pages a document, cut at a change's start; a side carrying the mark of the
/// web has every change's sentences fenced.
/// </summary>
public sealed class CompareDocumentsTool : FileTool
{
    public const string ToolName = "compare_documents";
    public const string OldArgument = "old";
    public const string NewArgument = "new";
    public const string FromCharArgument = "from_char";

    private static readonly JsonElement Schema = ToolSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "old": { "type": "string", "description": "The earlier version, relative to the working directory: a PDF, a Word document (.docx) or a text file." },
            "new": { "type": "string", "description": "The later version: a PDF, a Word document or a text file, either kind against either." },
            "from_char": { "type": "integer", "description": "Where to go on in a long comparison, as its header names." }
          },
          "required": ["old", "new"]
        }
        """);

    /// <summary>The description. Pinned.</summary>
    public const string BaseDescription =
        "Compares two versions of a document under the working directory (PDF, Word or text, either kind against either) sentence by sentence and lists what was removed, added " +
        "or changed, with each change's page or heading. Formatting isn't compared. A long answer comes back in part, its header naming the from_char to ask for next.";

    private readonly PdfReading? _reading;
    private readonly Func<AppSettingsData> _effective;
    private readonly UncAccess? _unc;

    /// <param name="files">The working directory.</param>
    /// <param name="reading">The PDF reader and its cache, shared with <c>read_pdf</c>; null = no browser, a PDF side refused with its sentence.</param>
    /// <param name="effective">The settings in force: whether a share is offered, for a share path's refusal.</param>
    /// <param name="unc">The UNC shares' door, read for the refusal's wording alone; null = none.</param>
    /// <param name="images">The profile's images folder, read by its full paths; null = the working directory alone.</param>
    public CompareDocumentsTool(WorkingDirectory files, PdfReading? reading, Func<AppSettingsData> effective, UncAccess? unc = null, WorkingDirectory? images = null) : base(files, images)
    {
        _reading = reading;
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _unc = unc;
    }

    public override string Name => ToolName;

    public override string Description => WithDownloads(BaseDescription);

    public override JsonElement JsonSchema => Schema;

    /// <summary>One side read: its sentences, its display path and size, its cut note, whether it is a PDF and carries the web's mark; or the refusal.</summary>
    private sealed record Side(string? Error, string Display = "", string Text = "", IReadOnlyList<(int Page, string Text)>? Pages = null, bool Markdown = false, string Size = "", string? Note = null, bool Marked = false, int PageCount = 0, IReadOnlyList<int>? BlankPages = null);

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!RequirePath(arguments, OldArgument, out string oldPath, out string error) || !RequirePath(arguments, NewArgument, out string newPath, out error))
        {
            return error;
        }

        if (!ToolArguments.TryReadInt32(arguments, FromCharArgument, out var fromChar, out string rawFrom) || fromChar < 0)
        {
            return ClockText.BadInteger(FromCharArgument, rawFrom);
        }

        // Each side's ending is judged before the file is looked for, so a mention's sign and quotes go first (2026-12-30, the review's #14).
        oldPath = FilesFor(oldPath).Unmentioned(oldPath);
        newPath = FilesFor(newPath).Unmentioned(newPath);
        if ((Refuse(oldPath) ?? Refuse(newPath)) is { } refused)
        {
            return refused;
        }

        var old = await ReadAsync(oldPath, cancellationToken).ConfigureAwait(false);
        if (old.Error is not null)
        {
            return old.Error;
        }

        var @new = await ReadAsync(newPath, cancellationToken).ConfigureAwait(false);
        if (@new.Error is not null)
        {
            return @new.Error;
        }

        return await Task.Run(() => Answer(old, @new, fromChar ?? 0), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The refusal a path alone gives: a share's, a workbook's or deck's, an Office name <c>read_office</c> refuses; null to read it.</summary>
    private string? Refuse(string path)
    {
        bool windows = OperatingSystem.IsWindows();
        if (UncPath.IsNetwork(UncPath.Spell(path, windows), windows))
        {
            return CompareText.OnShare(path, _unc is not null && _unc.IsOffered(_effective()));
        }

        if (PdfFile.IsPdfPath(path) || !OfficeFile.IsAnyOfficePath(path))
        {
            return null;
        }

        return OfficeReader.RefuseByName(path) ?? (OfficeFile.Kind(path) == OfficeKind.Word ? null : CompareText.NotComparable(path));
    }

    private async Task<Side> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var files = FilesFor(path);
        if (PdfFile.IsPdfPath(path))
        {
            return await PdfAsync(files, path, cancellationToken).ConfigureAwait(false);
        }

        bool marked = MarkOfTheWeb.IsFromInternet(files, path);
        if (OfficeFile.IsAnyOfficePath(path))
        {
            var word = await Task.Run(() => OfficeReader.WordBody(files, path, DocumentCompare.MaxChars, cancellationToken), cancellationToken).ConfigureAwait(false);
            // A read that stopped early (damage, a part too large) says so: its missing sentences would otherwise read as removed (review #23).
            return word.Refusal is { } refused
                ? new Side(refused)
                : new Side(null, word.Display, word.Markdown!, Markdown: true, Size: CompareText.Characters(word.Markdown!.Length),
                    Note: word.Note is { } stopped ? CompareText.ReadStopped(word.Display, stopped)
                        : word.Cut ? CompareText.ComparedChars(DocumentCompare.MaxChars, word.Display) : null, Marked: marked);
        }

        var read = await Task.Run(() => files.ReadText(path, null, null, DocumentCompare.MaxChars), cancellationToken).ConfigureAwait(false);
        return read.Outcome != FileOutcome.Ok
            ? new Side(FileText.Error(read.Outcome, read.Relative, "read", read.Detail))
            : new Side(null, read.Relative, read.Text, Size: CompareText.Characters(read.Text.Length),
                Note: read.Truncated || read.LineCut ? CompareText.ComparedChars(DocumentCompare.MaxChars, read.Relative) : null, Marked: marked);
    }

    /// <summary>A PDF's pages through the shared reader (<c>find</c>'s read: every page, the cache's), those read in order from page 1.</summary>
    private async Task<Side> PdfAsync(WorkingDirectory files, string path, CancellationToken cancellationToken)
    {
        if (_reading is null)
        {
            return new Side(PdfText.NoBrowserToRead);
        }

        if (PdfReading.Locate(files, path, out var key, out string display) is { } refused)
        {
            return new Side(refused);
        }

        var ask = new PdfAsk(null, [], Outline: false, Labels: false, AllPages: true, MaxPages: PdfReading.MaxPagesPerRead);
        var read = await _reading.ReadAsync(key!, display, _ => Task.FromResult(PdfReading.BytesOf(files, path)), ask, cancellationToken).ConfigureAwait(false);
        if (read.Error is { } error)
        {
            return new Side(error);
        }

        // Pages after a gap aren't used: a page missing from the middle never reads as all its sentences removed.
        var pages = new List<(int, string)>();
        var blank = new List<int>();
        for (int n = 1; n <= read.PageCount && read.Texts.TryGetValue(n, out string? text); n++)
        {
            pages.Add((n, text));
            if (string.IsNullOrWhiteSpace(text))
            {
                blank.Add(n);
            }
        }

        // A scan (2026-12-07, review #66): every page read is blank, as read_pdf's own test (a page of spaces counts as blank here), so the
        // comparison would be all one side's sentences. Refused, with the way to see its pages; some blank pages are a note.
        if (pages.Count > 0 && blank.Count == pages.Count)
        {
            return new Side(CompareText.NoText(display));
        }

        return new Side(null, display, Pages: pages, Size: CompareText.Pages(read.PageCount), Marked: MarkOfTheWeb.IsFromInternet(files, path), PageCount: read.PageCount,
            BlankPages: blank.Count > 0 ? blank : null);
    }

    /// <summary>The two sides compared and the answer written: the header, the notes, then the changes from <paramref name="fromChar"/> within the budget.</summary>
    private static string Answer(Side old, Side @new, int fromChar)
    {
        // One sentence rule for both sides: paragraph ends split only when both sides are the same kind (two Word bodies, two text files);
        // a Word body's lines and a text file's blank lines differ, so a .docx against its .txt reads at sentences alone (2026-12-06, review #25).
        bool paragraphs = old.Pages is null && @new.Pages is null && old.Markdown == @new.Markdown;
        bool fenced = old.Marked || @new.Marked;
        var fence = UntrustedText.FenceIf(fenced);
        var result = DocumentCompare.Compare(Units(old, paragraphs, fenced), Units(@new, paragraphs, fenced));
        if (result is null)
        {
            return CompareText.TooDifferent(old.Display, @new.Display);
        }

        var notes = new List<string>();
        AddNote(notes, old, @new);
        AddNote(notes, @new, old);
        if (result.Hunks.Count == 0)
        {
            return string.Join("\n", [CompareText.Same(old.Display, @new.Display), .. notes]);
        }

        // The changes as blocks, each its heading and its lines; paged in these raw characters, fenced as they are shown.
        var blocks = new List<(string Heading, string Lines)>(result.Hunks.Count);
        for (int n = 0; n < result.Hunks.Count; n++)
        {
            var hunk = result.Hunks[n];
            blocks.Add((CompareText.HunkHeading(n + 1, hunk.OldWhere, hunk.NewWhere), string.Join("\n", hunk.Lines)));
        }

        var starts = new List<int>(blocks.Count);
        int total = 0;
        foreach (var (heading, lines) in blocks)
        {
            total += starts.Count > 0 ? 2 : 0;
            starts.Add(total);
            total += heading.Length + 1 + lines.Length;
        }

        if (fromChar > 0 && fromChar >= total)
        {
            return CompareText.PastTheEnd(total, fromChar);
        }

        string header = CompareText.Header(old.Display, old.Size, @new.Display, @new.Size, result.Hunks.Count, result.Removed, result.Added);
        int budget = Math.Max(WorkingDirectory.MaxReadChars - header.Length - notes.Sum(n => n.Length + 1) - 120, 1_000);
        // 2026-12-08, review fix #70: a from_char inside a surrogate pair starts one later, so a page never opens on half an emoji.
        string raw = Raw(blocks);
        int start = TextCut.SafeStart(raw, fromChar);
        int end = Math.Min(total, start + budget);
        if (end < total)
        {
            // Cut at a change's start; a change longer than the budget alone is cut at a line's end, else where the budget ends. A change
            // starting right at (or two past) `start` is no cut: end = its start − 2 would page nowhere (2026-12-06, review #11).
            int lastStart = starts.LastOrDefault(s => s > start + 2 && s <= end, -1);
            if (lastStart > start)
            {
                end = lastStart - 2;
            }
            else
            {
                // 2026-12-08, review fix #130: never at a heading's own newline, which left a page of "## N · where" alone and the lines on
                // the next without it; a first line past the budget is cut where the budget ends instead.
                var headingEnds = blocks.Select((b, n) => starts[n] + b.Heading.Length).ToHashSet();
                int newline = raw.LastIndexOf('\n', end - 1, end - start);
                while (newline > start && headingEnds.Contains(newline))
                {
                    newline = raw.LastIndexOf('\n', newline - 1, newline - start);
                }

                end = newline > start ? newline : start + TextCut.SafeLength(raw.AsSpan(start), end - start);
            }
        }

        var sb = new StringBuilder(header);
        foreach (string note in notes)
        {
            sb.Append('\n').Append(note);
        }

        if (start > 0 || end < total)
        {
            sb.Append('\n').Append(CompareText.Part(start, end, total));
        }

        sb.Append('\n');
        for (int b = 0; b < blocks.Count; b++)
        {
            var (heading, lines) = blocks[b];
            int blockStart = starts[b];
            int linesStart = blockStart + heading.Length + 1;
            int blockEnd = linesStart + lines.Length;
            if (blockEnd <= start || blockStart >= end)
            {
                continue;
            }

            sb.Append('\n');
            if (start <= blockStart)
            {
                sb.Append(heading).Append('\n');
            }

            int from = Math.Max(start, linesStart) - linesStart;
            int to = Math.Min(end, blockEnd) - linesStart;
            if (to > from)
            {
                sb.Append(fence(lines[from..to].Trim('\n')));
            }

            sb.Append('\n');
        }

        string answer = UntrustedText.Scrub(sb.ToString().TrimEnd('\n'));
        return fenced ? UntrustedText.WithNote(answer) : answer;
    }

    private static string Raw(List<(string Heading, string Lines)> blocks) => string.Join("\n\n", blocks.Select(b => b.Heading + "\n" + b.Lines));

    /// <summary>A side's sentences; a Word side's headings fenced when <paramref name="fenced"/> (they place every change, review #13).</summary>
    private static IReadOnlyList<DocumentCompare.Unit> Units(Side side, bool paragraphs, bool fenced) =>
        side.Pages is { } pages ? DocumentCompare.FromPages(pages)
        : side.Markdown ? DocumentCompare.FromMarkdown(side.Text, paragraphs, fenced ? UntrustedText.Fenced : null)
        : DocumentCompare.FromText(side.Text, paragraphs);

    /// <summary>A side's notes: a PDF read short (named against the other side), or a text past the cap; and a PDF's blank pages (2026-12-07, review #66).</summary>
    private static void AddNote(List<string> notes, Side side, Side other)
    {
        if (side.Pages is { } pages && side.PageCount > pages.Count)
        {
            notes.Add(CompareText.ComparedPages(pages.Count, side.PageCount, side.Display, other.Display));
        }
        else if (side.Note is { } note)
        {
            notes.Add(note);
        }

        if (side.BlankPages is { Count: > 0 } blank)
        {
            notes.Add(CompareText.BlankPages(side.Display, blank));
        }
    }
}
