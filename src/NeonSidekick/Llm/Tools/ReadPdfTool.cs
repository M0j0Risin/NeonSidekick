using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.Unc;
using NeonSidekick.Web;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>read_pdf(path, pages?, pictures?, find?, share?)</c> (2026-10-14, the PDF plan's phase 1, the user's ask: the app carried pdf.js for
/// the shopping list alone, and a PDF was "not a text file" to every other tool): a PDF's text page by page through
/// <see cref="PdfReading"/> (pdf.js in the headless browser, the texts cached under the file's stamp). The answer's first line is its
/// header, as <c>read_file</c>'s is — <c>report.pdf (pages 1–12 of 87; next: pages "13-")</c> — so the transcript's note says what came
/// back; pages follow under <c>--- page N ---</c> headings (the printed label beside the number when they differ, gap 92) until
/// <see cref="WorkingDirectory.MaxReadChars"/>, the first page always (cut, with a note, when it alone is longer: gap 90).
///
/// <para>Without <c>pages</c> the answer starts with the outline's first two levels (gap 91), so a long document can be read by its
/// sections. <c>pictures: true</c> draws the pages too — up to <c>File view image max (per call)</c> of them — and sends them after the
/// result as <c>view_image</c> sends its pictures (<see cref="ToolImageResult"/>), with no file and marked as a PDF's page (gaps 21, 32) so a
/// stored session and a trimmed request name the page instead. <c>find</c> lists the pages holding every word with a line each
/// (<see cref="PdfFind"/>, gap 93), reading the whole text once. <c>share</c> (or a full <c>\\server\share</c> path) reads a PDF on an
/// offered UNC share where it is: the stamp and the bytes under the share's sign-in, the browser outside it.</para>
///
/// <para><c>fields: true</c> (later on 2026-10-14, the PDF plan's gap 98) lists a form's fields instead — each name, kind, value and the
/// values it takes, what <c>pdf_edit</c>'s <c>fill_form</c> sets — cached with the texts under the file's stamp.</para>
/// </summary>
public sealed class ReadPdfTool : FileTool, IAcceptsArguments
{
    public const string ToolName = "read_pdf";
    public const string PagesArgument = "pages";
    public const string PicturesArgument = "pictures";
    public const string FindArgument = "find";
    public const string FieldsArgument = "fields";
    public const string AnnotationsArgument = "annotations";
    public const string TablesArgument = "tables";

    /// <summary>
    /// Where one page's text starts (2026-10-22, review S8: a page past the cap was cut with no way to its rest, and the hint sent a text-only
    /// model to pictures): with a single page in <c>pages</c>, the character to start at; a cut page's note names it.
    /// </summary>
    public const string FromCharArgument = "from_char";
    public const string ShareArgument = UncTool.ShareArgument;

    /// <summary><c>share</c> while the schema hides it (no read-write shares offered): read for <see cref="UncText.NoSharesOffered"/> (2026-11-15, #42).</summary>
    public IReadOnlyCollection<string> ExtraArguments => [ShareArgument];

    /// <summary>The most pages one call reads for its text (the rest are the next call's).</summary>
    public const int PagesPerCall = 40;

    /// <summary>The outline's caps in an answer (gap 91): <see cref="PdfText.AppendOutline"/>'s, <c>web_fetch</c>'s too.</summary>
    public const int MaxOutlineLines = PdfText.MaxOutlineLines;

    public const int MaxOutlineChars = PdfText.MaxOutlineChars;

    private static readonly JsonElement Schema = SchemaFor(shares: false);
    private static readonly JsonElement ShareSchema = SchemaFor(shares: true);

    private static JsonElement SchemaFor(bool shares) => ToolSchema.Parse($$"""
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The PDF to read, relative to the working directory{{(shares ? " (or to the share when share is given)" : "")}}." },
            "pages": { "type": "string", "description": "Which pages, by physical page number from 1: \"3\", \"2-5\", \"5-\" (to the end) or \"1,3,7-9\". Leave it out to start at page 1 with the PDF's outline; after a partial read, call again with the pages its header names as next." },
            "pictures": { "type": "boolean", "description": "true also sends the pages themselves as pictures (a scan, a chart, a form, a page with no text), a few per call." },
            "find": { "type": "string", "description": "Words to look for: lists the pages that hold every word, with a line from each, instead of the text. Combine with pages to search only those." },
            "fields": { "type": "boolean", "description": "true lists the PDF's form fields instead of its text: each name, kind, value and the values it takes, for pdf_edit's fill_form." },
            "annotations": { "type": "boolean", "description": "true lists the comments, highlights and notes reviewers left instead of the text, each with its page, author and the text it marks; pages narrows it." },
            "tables": { "type": "boolean", "description": "true rebuilds clearly aligned tables on the pages read as Markdown tables, from the text's positions." },
            "from_char": { "type": "integer", "description": "With one page in pages: the character of its text to start at, to read on past a long page's cut (its note names the number)." }{{(shares ? ShareProperty : "")}}
          },
          "required": ["path"]
        }
        """);

    private const string ShareProperty =
        """
        ,
            "share": { "type": "string", "description": "A UNC share's name (unc_shares lists them) to read the PDF there instead of the working directory; not needed when path is a full \\\\server\\share path under one." }
        """;

    /// <summary>The description. Pinned.</summary>
    public const string BaseDescription =
        "Reads a PDF under the working directory (the user's cwd / current directory): its text page by page, starting with the outline of its bookmarks when no pages are given. " +
        "pages takes physical page numbers (\"3\", \"2-5\", \"5-\", \"1,3,7-9\"); a page's printed number shows beside it when it differs. " +
        "A long PDF comes back in part, its header naming the pages to read next. find lists the pages that hold every word given. " +
        "pictures: true sends the pages as pictures too (for a scan, a chart or a form; it needs a model that sees pictures). fields: true lists a form's fields. " +
        "annotations: true lists comments, highlights and notes with their authors. tables: true rebuilds clearly aligned tables as Markdown. read_file cannot read a PDF.";

    private const string ShareDescription = " With share, or a full \\\\server\\share path, it reads a PDF on that UNC share where it is.";

    private readonly PdfReading _reading;
    private readonly Func<AppSettingsData> _effective;
    private readonly UncAccess? _unc;

    /// <param name="files">The working directory.</param>
    /// <param name="reading">The reader and its cache, shared with the rest of the app.</param>
    /// <param name="effective">The settings in force: the picture cap and the offered shares, read at every call.</param>
    /// <param name="unc">The UNC shares' door; null = the working directory alone.</param>
    /// <param name="images">The profile's images folder, read by its full paths; null = the working directory alone.</param>
    public ReadPdfTool(WorkingDirectory files, PdfReading reading, Func<AppSettingsData> effective, UncAccess? unc = null, WorkingDirectory? images = null) : base(files, images)
    {
        _reading = reading ?? throw new ArgumentNullException(nameof(reading));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _unc = unc;
    }

    public override string Name => ToolName;

    public override string Description => WithDownloads(SharesOffered ? BaseDescription + ShareDescription : BaseDescription);

    public override JsonElement JsonSchema => SharesOffered ? ShareSchema : Schema;

    private bool SharesOffered => _unc is not null && _unc.IsOffered(_effective());

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!RequirePath(arguments, PathArgument, out string path, out string error))
        {
            return error;
        }

        if (ReadFlag(arguments, PicturesArgument, out string raw) is not { } pictures)
        {
            return FileText.BadBoolean(PicturesArgument, raw);
        }

        if (ReadFlag(arguments, FieldsArgument, out raw) is not { } fields)
        {
            return FileText.BadBoolean(FieldsArgument, raw);
        }

        if (ReadFlag(arguments, AnnotationsArgument, out raw) is not { } annotations)
        {
            return FileText.BadBoolean(AnnotationsArgument, raw);
        }

        if (ReadFlag(arguments, TablesArgument, out raw) is not { } tables)
        {
            return FileText.BadBoolean(TablesArgument, raw);
        }

        string find = ToolArguments.ReadString(arguments, FindArgument).Trim();
        string spec = ToolArguments.ReadString(arguments, PagesArgument).Trim().Trim('"');
        if (find.Length > 0 && pictures)
        {
            return PdfText.FindNoPictures;
        }

        if (fields && (find.Length > 0 || pictures || spec.Length > 0 || annotations || tables))
        {
            return PdfText.FieldsAlone;
        }

        if (tables && !annotations && (find.Length > 0 || pictures))
        {
            return PdfText.TablesWith;
        }

        PdfPageRange? range = null;
        if (spec.Length > 0 && !PdfPageRange.TryParse(spec, out range, out string bad))
        {
            return bad;
        }

        if (!ToolArguments.TryReadInt32(arguments, FromCharArgument, out var fromChar, out string rawFrom) || fromChar < 0)
        {
            return ClockText.BadInteger(FromCharArgument, rawFrom);
        }

        if (annotations && (find.Length > 0 || pictures || tables || fromChar > 0))
        {
            return PdfText.AnnotationsWith;
        }

        // 2026-12-08, review fix #134: range.Single, never Resolve(int.MaxValue), which for an open range ("1-") walked ~2 billion pages.
        if (fromChar > 0 && range?.Single is null)
        {
            return PdfText.FromCharNeedsOnePage;
        }

        var request = new Request(spec, range, pictures, find, ViewImageTool.LimitOf(_effective()), fields, fromChar ?? 0, annotations, tables);
        string? share = ToolArguments.ReadString(arguments, ShareArgument).Trim() is { Length: > 0 } named ? named : null;
        return share is null && !OnAShare(path)
            ? await ReadLocalAsync(path, request, cancellationToken).ConfigureAwait(false)
            : await ReadOnShareAsync(share, path, request, cancellationToken).ConfigureAwait(false);
    }

    private sealed record Request(string Spec, PdfPageRange? Range, bool Pictures, string Find, int PictureLimit, bool Fields = false, int FromChar = 0, bool Annotations = false, bool Tables = false);

    private async Task<object?> ReadLocalAsync(string path, Request request, CancellationToken cancellationToken)
    {
        var files = FilesFor(path);
        if (Stamped(files, path, out var key, out string display) is { } refused)
        {
            return refused;
        }

        // A downloaded document's text is its author's (2026-11-15, the web-tools plan's §3): fenced when the file carries the mark of the web,
        // read on every call, since read_pdf's cache keys a document by a stamp an unblock doesn't change.
        return await AnswerAsync(key!, display, token => Task.FromResult(Bytes(files, path)), request, MarkOfTheWeb.IsFromInternet(files, path), cancellationToken).ConfigureAwait(false);
    }

    private async Task<object?> ReadOnShareAsync(string? share, string path, Request request, CancellationToken cancellationToken)
    {
        if (!SharesOffered)
        {
            return UncText.NoSharesOffered;
        }

        var target = _unc!.Resolve(share, path, out string relative, out string? error, mention: true);
        if (target is null)
        {
            return error!;
        }

        // The mark read under the call's impersonation, beside the stamp (2026-11-15): NTFS shares carry the stream.
        var stamped = await _unc.RunAsync(target, write: false, files => (Refused: Stamped(files, relative, out var key, out string display), Key: key, Display: display, Marked: MarkOfTheWeb.IsFromInternet(files, relative)), cancellationToken).ConfigureAwait(false);
        if (stamped.Error is { } failed)
        {
            return failed;
        }

        var (refused, docKey, shown, marked) = stamped.Value;
        if (refused is not null)
        {
            return UncText.Scoped(refused, target);
        }

        // Kept apart from every other reader's copy of the same file (2026-10-22, review M3).
        docKey = docKey! with { Reader = "unc:" + target.Name + ":" + UncAccess.Account(target) };

        // The root named for the share while the answer is built, the PDF's own text never rewritten (2026-10-22, review H2).
        using var naming = FileText.NamingRoot(UncText.ShareName(target));
        return await AnswerAsync(docKey!, shown, async token =>
        {
            var read = await _unc.RunAsync(target, write: false, files => Bytes(files, relative), token).ConfigureAwait(false);
            return read.Error is { } e ? (null, e) : read.Value;
        }, request, marked, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a call without a share means one: a full path outside the working directory (and the images folder) while a share is offered (<c>open</c>'s rule).</summary>
    private bool OnAShare(string path)
    {
        string spelled = UncPath.Spell(MentionName.Path(path) ?? path, OperatingSystem.IsWindows());
        return UncCatalog.IsAbsolute(spelled) && SharesOffered && (UncPath.IsNetwork(spelled, OperatingSystem.IsWindows()) || FilesFor(spelled).Resolve(spelled, forWrite: false, out _) != FileOutcome.Ok);
    }

    private static string? Stamped(WorkingDirectory files, string path, out PdfDocKey? key, out string display) => PdfReading.Locate(files, path, out key, out display);

    private static (byte[]? Bytes, string? Error) Bytes(WorkingDirectory files, string path) => PdfReading.BytesOf(files, path);

    /// <summary>The read asked of <see cref="PdfReading"/> for the request, then the answer composed from what it holds.</summary>
    /// <remarks>
    /// <paramref name="marked"/> (2026-11-16, the web-tools review's #2, #89): a file carrying the mark of the web has each piece of its text
    /// fenced where it is built — page text, <c>find</c> contexts, outline titles, form fields — and the answer ends with the note; the
    /// headings, page numbers and the app's notes stay outside. The fence follows the mark, never the answer's text.
    /// </remarks>
    private async Task<object?> AnswerAsync(PdfDocKey key, string display, Func<CancellationToken, Task<(byte[]? Bytes, string? Error)>> bytes, Request request, bool marked, CancellationToken cancellationToken)
    {
        var fence = UntrustedText.FenceIf(marked);
        Func<string, string> scope = marked ? UntrustedText.WithNote : static text => text;
        if (request.Fields)
        {
            // The form alone (gap 98): no page's text, the fields cached with the document.
            var form = await _reading.ReadAsync(key, display, bytes, new PdfAsk([], [], Outline: false, Labels: false, MaxPages: 0, Fields: true), cancellationToken).ConfigureAwait(false);
            return form.Error ?? scope(PdfText.FieldList(display, form.Fields ?? [], form.PureXfa, fence));
        }

        if (request.Annotations)
        {
            // The marks alone (2026-12-05, Item #22): every page's from the range's first, cached with the document when read whole.
            int from = request.Range?.First ?? 1;
            var reviewed = await _reading.ReadAsync(key, display, bytes, new PdfAsk([], [], Outline: false, Labels: false, MaxPages: 0, Annotations: true, AnnotationsFrom: from), cancellationToken).ConfigureAwait(false);
            if (reviewed.Error is { } failed)
            {
                return failed;
            }

            if (reviewed.PageCount == 0)
            {
                return PdfText.NoPages(display);
            }

            var within = request.Range?.Resolve(reviewed.PageCount) ?? [.. Enumerable.Range(1, reviewed.PageCount)];
            return within.Count == 0
                ? PdfText.PastTheEnd(display, reviewed.PageCount, request.Spec)
                : scope(AnnotationsAnswer(display, reviewed, within, from, fence));
        }

        bool finding = request.Find.Length > 0;
        IReadOnlyList<int>? pages = request.Range?.Resolve(PdfPageRange.LastOf(request.Range.First, PdfReading.MaxPagesPerRead));
        var pictures = !request.Pictures ? [] : (pages ?? [.. Enumerable.Range(1, request.PictureLimit)]).Take(request.PictureLimit).ToList();
        var ask = finding
            ? new PdfAsk(pages, [], Outline: false, Labels: true, AllPages: pages is null, MaxPages: PdfReading.MaxPagesPerRead)
            : new PdfAsk(pages?.Take(PagesPerCall).ToList(), pictures, Outline: request.Range is null, Labels: true, MaxPages: PagesPerCall,
                ItemPages: request.Tables ? [.. (pages ?? [.. Enumerable.Range(1, PagesPerCall)]).Take(PagesPerCall)] : null);
        var read = await _reading.ReadAsync(key, display, bytes, ask, cancellationToken).ConfigureAwait(false);
        if (read.Error is { } error)
        {
            return error;
        }

        if (finding)
        {
            return scope(FindAnswer(display, request, read, fence));
        }

        // A PDF of no pages is said as one (2026-10-22, review K17: it was "pages "" names none of them").
        if (read.PageCount == 0)
        {
            return PdfText.NoPages(display);
        }

        var asked = request.Range?.Resolve(read.PageCount) ?? [.. Enumerable.Range(1, read.PageCount)];
        if (asked.Count == 0)
        {
            return PdfText.PastTheEnd(display, read.PageCount, request.Spec);
        }

        var (text, shownPages) = TextAnswer(display, request, read, asked, fence);
        var drawn = read.Pictures.Where(p => p.Png is not null).OrderBy(p => p.Number).ToList();
        if (!request.Pictures)
        {
            return scope(text);
        }

        // The pages left out of the pictures are among those the text showed (review K17: with no pages, every page past the text's was named).
        var wantedPictures = asked.Take(request.PictureLimit).ToList();
        var leftOut = shownPages.Skip(request.PictureLimit).Take(PagesPerCall).ToList();
        var notDrawn = wantedPictures.Where(n => drawn.All(p => p.Number != n)).ToList();
        var sb = new StringBuilder(text);
        if (drawn.Count > 0)
        {
            sb.Append('\n').Append(PdfText.PicturesNote([.. drawn.Select(p => p.Number)], leftOut));
        }

        if (notDrawn.Count > 0)
        {
            sb.Append('\n').Append(PdfText.NotDrawn(notDrawn));
        }

        string answer = scope(sb.ToString());
        if (drawn.Count == 0)
        {
            return answer;
        }

        var images = drawn.Select(p => new ImageAttachment("", p.Png!, ImageFile.Png, p.Width, p.Height) { PdfPage = display + "#" + p.Number.ToString(CultureInfo.InvariantCulture) }).ToList();
        return new ToolImageResult(answer, images);
    }

    /// <summary>The header, the outline when no pages were given, and the pages' text up to the cap.</summary>
    private static (string Text, IReadOnlyList<int> Shown) TextAnswer(string display, Request request, PdfPages read, IReadOnlyList<int> asked, Func<string, string> fence)
    {
        var body = new StringBuilder();
        if (request.Range is null && read.Outline is { Count: > 0 } outline)
        {
            PdfText.AppendOutline(body, outline, fence);
        }

        var shown = new List<int>();
        bool anyText = false;
        int budget = WorkingDirectory.MaxReadChars;
        var tableNotes = new List<(int Page, string Note)>();
        bool rebuilt = false;
        foreach (int page in asked)
        {
            if (!read.Texts.TryGetValue(page, out string? pageText))
            {
                break;   // not read: past this call's pages, or the read stopped short
            }

            // tables (2026-12-05, Item #24): the page rebuilt from its text's positions before from_char and the cut, so both work on it.
            if (request.Tables)
            {
                if (read.Items?.TryGetValue(page, out var items) != true)
                {
                    tableNotes.Add((page, PdfText.TablesNotRead(page)));
                }
                else
                {
                    var tables = PdfTables.Rebuild(items!);
                    if (tables.Text is { } withTables)
                    {
                        pageText = withTables;
                        rebuilt = true;
                    }

                    if (tables.Unsure > 0)
                    {
                        tableNotes.Add((page, PdfText.TableUnsure(page)));
                    }
                }
            }

            // A long page read on from where its cut said (2026-10-22, review S8).
            int skipped = 0;
            if (request.FromChar > 0)
            {
                skipped = NeonSidekick.Files.TextCut.SafeStart(pageText, Math.Min(request.FromChar, pageText.Length));
                pageText = pageText[skipped..];
            }

            string heading = PdfText.PageHeading(page, read.LabelOf(page));
            int room = budget - body.Length - heading.Length - 2;
            if (shown.Count > 0 && pageText.Length > room)
            {
                break;
            }

            body.Append(body.Length > 0 ? "\n" : "").Append(heading);
            if (pageText.Length > 0)
            {
                anyText = true;
                if (pageText.Length > Math.Max(room, 0) && shown.Count == 0)
                {
                    int cut = NeonSidekick.Files.TextCut.SafeLength(pageText, Math.Min(Math.Max(room, 1000), pageText.Length));
                    body.Append('\n').Append(fence(pageText[..cut])).Append('\n').Append(PdfText.PageCut(page, skipped + cut, skipped + pageText.Length, request.Tables ? PdfText.KeepTables : ""));
                }
                else
                {
                    body.Append('\n').Append(fence(pageText));
                }
            }

            shown.Add(page);
        }

        if (shown.Count > 0 && !anyText)
        {
            body.Append('\n').Append(PdfText.NoTextLayer);
        }

        int? next = shown.Count < asked.Count ? asked[shown.Count] : null;
        if (next is not null && read.Detail.Length > 0 && !read.Texts.ContainsKey(next.Value))
        {
            body.Append('\n').Append(PdfText.StoppedShort(read.Detail));
        }

        // The rest of what was asked, its end and its gaps kept (2026-10-22, review T1: "10-60" said next "50-", which read past 60); with no
        // pages given, the rest of the document as an open range.
        var rest = asked.Skip(shown.Count).ToList();
        string? nextSpec = rest.Count == 0 ? null : request.Range is null ? rest[0].ToString(CultureInfo.InvariantCulture) + "-" : PdfText.Spec(rest);
        string header = shown.Count == 0
            ? PdfText.ReadFailed(display, read.Detail.Length > 0 ? read.Detail : "no page could be read")
            : PdfText.HeaderNext(display, shown, read.PageCount, nextSpec);
        if (rebuilt)
        {
            header += "\n" + PdfText.TablesRebuilt;
        }

        foreach (var (_, note) in tableNotes.Where(n => shown.Contains(n.Page)))
        {
            body.Append('\n').Append(note);
        }

        return (body.Length == 0 ? header : header + "\n" + body, shown);
    }

    /// <summary>
    /// <c>annotations</c>' answer (2026-12-05, Item #22): the header, then the marks of the pages asked in page order, whole pages while they fit
    /// <see cref="WorkingDirectory.MaxReadChars"/> (a page alone past it cut at a mark's end), then where to go on: a list cut for room, a read
    /// that stopped short, or the cap reached. Each mark's author, comment and covered text fenced where built.
    /// </summary>
    private static string AnnotationsAnswer(string display, PdfPages read, IReadOnlyList<int> within, int from, Func<string, string> fence)
    {
        int through = Math.Min(read.AnnotationsThrough, read.PageCount);
        if (through < from)
        {
            // 2026-12-08, review fix #126: no batch from the first page asked came back; never "no comments" over a backwards range.
            return PdfText.ReadFailed(display, PdfText.AnnotationsUnread);
        }

        var wanted = within.Where(p => p >= from && p <= through).ToHashSet();

        // 2026-12-08, review fix #90: the marks of the wanted pages are chosen before the replies nest, so a reply on a wanted page under
        // a parent on a page not asked is still listed (as a mark of its own), never dropped with its parent.
        var marks = PdfAnnotations.ToMarks((read.Annotations ?? []).Where(a => wanted.Contains(a.Page)).ToList());
        var byPage = marks.GroupBy(m => m.Page).OrderBy(g => g.Key).ToList();

        // Where to go on (one tail, the "ask again with pages:" line), and the facts about one page (their own lines before it, never lost to
        // a later tail: 2026-12-06, reviews #14 and #44). The cap is reached only by one page holding it alone (the reader drops a capped last
        // page otherwise): its first marks listed and said, and the tail pointing past it, never at it again; none when it is the last page.
        var pageNotes = new List<string>();
        string? tail = null;
        bool capped = read.Annotations is { Count: >= BrowserPdfReader.MaxAnnotations } all && wanted.Contains(all[^1].Page);
        if (capped)
        {
            pageNotes.Add(PdfText.AnnotationsPageCapped(read.Annotations![^1].Page, BrowserPdfReader.MaxAnnotations));
        }

        if (through < read.PageCount && within.Where(p => p > through).ToList() is { Count: > 0 } after)
        {
            tail = capped
                ? PdfText.AnnotationsCapped(BrowserPdfReader.MaxAnnotations, PdfText.Spec(after))
                : PdfText.AnnotationsStoppedAt(from, through, read.PageCount, PdfText.Spec(after));
        }

        if (marks.Count == 0)
        {
            return PdfText.NoAnnotations(display) + (tail is null ? "" : "\n" + tail);
        }

        var body = new StringBuilder();
        int budget = WorkingDirectory.MaxReadChars - 600;   // the header, the page notes and the tail
        int lastListed = 0;
        bool cut = false;
        foreach (var group in byPage)
        {
            string block = ReviewMarks.Format(group.Select(g => g.Mark), fence);
            if (body.Length + block.Length + 1 > budget)
            {
                if (body.Length == 0)
                {
                    // One page alone past the room (review #14): listed compactly, each mark one line with its replies counted, each line
                    // cut to its share of the room; what still won't fit is said.
                    var pageMarks = group.ToList();
                    int share = Math.Max(MinMarkChars, budget / pageMarks.Count);
                    int listed = 0;
                    foreach (var (_, mark) in pageMarks)
                    {
                        int replies = RepliesUnder(mark);
                        string count = replies > 0 ? " " + PdfText.RepliesCount(replies) : "";
                        string line = ReviewMarks.Format([mark with { Replies = null }], fence);
                        int room = share - count.Length;
                        line = (line.Length <= room ? line : UntrustedText.CutClosed(line, room - 1) + "…") + count;
                        if (body.Length + line.Length + 1 > budget)
                        {
                            break;
                        }

                        body.Append(body.Length > 0 ? "\n" : "").Append(line);
                        listed++;
                    }

                    if (listed < pageMarks.Count)
                    {
                        pageNotes.Add(PdfText.AnnotationsPageCut(group.Key, listed, pageMarks.Count));
                    }

                    lastListed = group.Key;
                }

                cut = true;
                break;
            }

            body.Append(body.Length > 0 ? "\n" : "").Append(block);
            lastListed = group.Key;
        }

        // The cut tail overwrites a stopped or capped one: it always points earlier.
        if (cut && within.Where(p => p > lastListed).ToList() is { Count: > 0 } rest)
        {
            tail = PdfText.AnnotationsCut(lastListed, PdfText.Spec(rest));
        }

        string notes = pageNotes.Count == 0 ? "" : "\n" + string.Join("\n", pageNotes);
        return PdfText.AnnotationsHeader(display, marks.Count, byPage.Count) + "\n" + body + notes + (tail is null ? "" : "\n" + tail);
    }

    /// <summary>The least room a mark's line gets on a page listed compactly (review #14).</summary>
    private const int MinMarkChars = 200;

    /// <summary>Every reply under a mark, at any depth, counted without recursion.</summary>
    private static int RepliesUnder(ReviewMark mark)
    {
        int count = 0;
        var stack = new Stack<ReviewMark>([mark]);
        while (stack.Count > 0)
        {
            foreach (var reply in stack.Pop().Replies ?? [])
            {
                count++;
                stack.Push(reply);
            }
        }

        return count;
    }

    /// <summary><c>find</c>'s answer: the pages holding every word (the first <see cref="PdfFind.MaxResults"/>), a line from each.</summary>
    private static string FindAnswer(string display, Request request, PdfPages read, Func<string, string> fence)
    {
        var words = PdfFind.Words(request.Find);
        var within = request.Range?.Resolve(read.PageCount) ?? [.. Enumerable.Range(1, read.PageCount)];
        var searched = within.Where(read.Texts.ContainsKey).ToList();
        var matches = words.Count == 0 ? [] : searched.Where(n => PdfFind.Matches(read.Texts[n], words)).ToList();
        string stopped = searched.Count < within.Count && read.Detail.Length > 0 ? "\n" + PdfText.StoppedShort(read.Detail) : "";
        if (matches.Count == 0)
        {
            return PdfText.NotFound(display, request.Find, searched.Count, read.PageCount) + stopped;
        }

        var sb = new StringBuilder(PdfText.Found(display, request.Find, matches.Count, searched.Count, read.PageCount));
        foreach (int page in matches.Take(PdfFind.MaxResults))
        {
            sb.Append('\n').Append(PdfText.FoundLine(page, read.LabelOf(page), fence(PdfFind.Context(read.Texts[page], words))));
        }

        if (matches.Count > PdfFind.MaxResults)
        {
            sb.Append('\n').Append(PdfText.FoundMore(matches.Count - PdfFind.MaxResults));
        }

        return sb + stopped;
    }
}
