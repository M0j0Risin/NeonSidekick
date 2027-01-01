using System.Text;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Pdf;

namespace NeonSidekick.Office;

/// <summary>
/// What <c>read_office</c> asks of a file: a workbook's sheet, range and formulas; a presentation's slides and notes; where a long text goes
/// on from; and (2026-12-05, Item #23) what it otherwise leaves out (<paramref name="Extras"/>) and Word's tracked changes as changes.
/// </summary>
public sealed record OfficeRequest(string? Sheet = null, string? Range = null, PdfPageRange? Slides = null, string SlidesSpec = "", bool Notes = false, bool Formulas = false, int FromChar = 0, bool Extras = false, bool Changes = false);

/// <summary>
/// The door to the three readers (2026-10-28, the Office plan), shared by <c>read_office</c> and <c>/read</c>: the refusals a name alone
/// decides (a lock file, a legacy or binary format, OpenDocument), then the file opened with <see cref="FileShare.ReadWrite"/> and
/// <see cref="FileShare.Delete"/> (a workbook open in Excel still reads), its first bytes judged (an OLE container is a password, encryption
/// or a label; anything but a zip isn't Office), the package's main part handed to <see cref="WordReader"/>, <see cref="ExcelReader"/> or
/// <see cref="SlidesReader"/>. Damage is one <see cref="OfficeText.Damaged"/> answer, never an exception out. No cache in v1: each call opens
/// the file again (parsing XML is cheap beside <c>read_pdf</c>'s headless browser); a cache would key on <c>PdfDocKey</c>'s rule, never the path.
/// Every answer goes through <see cref="UntrustedText.Scrub"/> once at the end (2026-10-28, review P2-11: only <c>_xHHHH_</c> escapes were
/// scrubbed, so a literal C1 control in a cell or a run reached the transcript), and every failure through <see cref="Refusal"/> (review
/// P6-03/P11-13: an <see cref="IOException"/> mid-inflate escaped to the caller).
/// </summary>
public static class OfficeReader
{
    /// <summary>The refusal <paramref name="path"/>'s name alone gives, or null when it names a file to open.</summary>
    public static string? RefuseByName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (OfficeFile.IsLockFile(path))
        {
            string name = Path.GetFileName(path.Trim().TrimEnd('/', '\\'));
            string folder = path.Trim()[..^name.Length];
            string tail = name[OfficeFile.LockFilePrefix.Length..];

            // Word puts "~$" over a longer name's first characters (2026-10-28, review P2-05: ~$port.docx is report.docx's), so a tail of
            // six or more letters may have lost one or two; Excel and PowerPoint put it in front of the whole name.
            return OfficeFile.Kind(path) == OfficeKind.Word && Path.GetFileNameWithoutExtension(tail).Length >= 6
                ? OfficeText.LockFileOf(path, tail)
                : OfficeText.LockFile(path, folder + tail);
        }

        return OfficeFile.IsLegacyPath(path) ? OfficeText.Legacy(path)
            : OfficeFile.IsBinaryWorkbookPath(path) ? OfficeText.BinaryWorkbook(path)
            : OfficeFile.IsOpenDocumentPath(path) ? OfficeText.OpenDocument(path)
            : !OfficeFile.IsOfficePath(path) ? OfficeText.NotAnOfficePath(path)
            : null;
    }

    /// <summary><paramref name="path"/> in <paramref name="files"/> read as <paramref name="request"/> asks; the answer, or the sentence why not.</summary>
    /// <remarks>
    /// <paramref name="marked"/> (2026-11-16, the web-tools review's #2, #89): a file carrying the mark of the web has its text fenced where
    /// it is built — a document's text, each slide's — and the answer ends with the note; a workbook's cells are fenced as one block under
    /// its header line. The headers and the app's cut notes stay outside. The fence follows the mark, never the answer's text.
    /// </remarks>
    public static string Read(WorkingDirectory files, string path, OfficeRequest request, CancellationToken cancellationToken, bool marked, OfficeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(request);
        limits ??= OfficeLimits.Default;
        if (Open(files, path, limits, out string display, out var refused) is not { } stream)
        {
            return refused!;
        }

        using (stream)
        {
            return Read(stream, display, OfficeFile.Kind(display) ?? OfficeKind.Word, request, limits, cancellationToken, marked);
        }
    }

    /// <summary>
    /// The text <c>/read</c> speaks: a Word document's paragraphs or a presentation's slides (titles as sentences), no markers, cut at
    /// <see cref="WorkingDirectory.MaxReadChars"/> as a text file is (<c>Cut</c> then); a workbook refused. <c>Text</c> or <c>Error</c>.
    /// Hidden slides aren't spoken (2026-10-28, review P7-10: <c>read_office</c> marks them, <c>/read</c> had no way to) and a slide that
    /// won't read is passed over; only a deck with none read is refused.
    /// </summary>
    public static (string? Text, bool Cut, string? Error) ReadAloud(WorkingDirectory files, string path, CancellationToken cancellationToken, OfficeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (OfficeFile.Kind(path) == OfficeKind.Excel)
        {
            return (null, false, OfficeText.NotReadAloud(path));
        }

        if (RefuseByName(path) is { } byName)
        {
            return (null, false, byName);
        }

        limits ??= OfficeLimits.Default;
        if (Open(files, path, limits, out string display, out var refused) is not { } stream)
        {
            return (null, false, refused);
        }

        using (stream)
        {
            try
            {
                using var package = Package(stream, display, limits, out string? main, out var kind, out string? error);
                if (error is not null)
                {
                    return (null, false, error);
                }

                string text = "";
                bool cut = false;
                if (kind == OfficeKind.Word)
                {
                    var read = new WordReader(package!, main!, WorkingDirectory.MaxReadChars + 1, aloud: true, cancellationToken).Read();
                    (text, cut) = (read.Text, read.More);
                }
                else if (kind == OfficeKind.Slides)
                {
                    var slides = new SlidesReader(package!, main!, cancellationToken);
                    var sb = new StringBuilder();
                    OfficeReadException? failure = null;
                    bool any = false;

                    // On while there is room (review P11-08: ">=" marked a deck cut that ended exactly at the cap); the overflow is cut below.
                    for (int n = 1; n <= slides.Count && sb.Length <= WorkingDirectory.MaxReadChars; n++)
                    {
                        SlideText slide;
                        try
                        {
                            slide = slides.Read(n, notes: false, aloud: true, limit: WorkingDirectory.MaxReadChars + 1 - sb.Length);
                        }
                        catch (OfficeReadException ex)
                        {
                            failure ??= ex;
                            continue;
                        }

                        any = true;
                        string spoken = slide.Hidden ? "" : SlidesReader.Aloud(slide);
                        if (spoken.Length > 0)
                        {
                            sb.Append(sb.Length > 0 ? "\n\n" : "").Append(spoken);
                        }
                    }

                    if (!any && failure is not null)
                    {
                        return (null, false, Refusal(failure, display));
                    }

                    text = sb.ToString();
                }
                else
                {
                    return (null, false, OfficeText.NotReadAloud(display));
                }

                cut |= text.Length > WorkingDirectory.MaxReadChars;
                text = UntrustedText.Scrub(TextCut.Safe(text, WorkingDirectory.MaxReadChars)).Trim();
                return text.Length == 0 ? (null, false, OfficeText.NothingToRead(display)) : (text, cut, null);
            }
            catch (Exception ex) when (IsRefusal(ex))
            {
                return (null, false, Refusal(ex, display));
            }
        }
    }

    /// <summary>
    /// The sentence for a read that failed (2026-10-28, review P6-03/P11-13: the one mapping both entry points share): damage, a part too
    /// large (held whole or streamed), or the file itself failing to read (a share dropping, Office's range lock), as <c>Open</c> says it.
    /// </summary>
    public static string Refusal(Exception ex, string display)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex switch
        {
            OfficeDamagedException damaged => OfficeText.Damaged(display, damaged.Part),
            OfficeReadException large => OfficeText.PartTooLarge(display, large.Part),
            _ => FileText.Error(FileOutcome.Failed, display, "read", ex.Message),
        };
    }

    private static bool IsRefusal(Exception ex) => ex is OfficeReadException or IOException or UnauthorizedAccessException;
    /// <summary>The file opened for reading, other programs' handles allowed; null with the refusal (outside the sandbox, missing, a folder, too large).</summary>
    private static FileStream? Open(WorkingDirectory files, string path, OfficeLimits limits, out string display, out string? refused)
    {
        display = path;
        refused = null;
        var outcome = files.Resolve(path, forWrite: false, out string full);
        if (outcome != FileOutcome.Ok)
        {
            refused = FileText.Error(outcome, files.Named(outcome, path), "read");
            return null;
        }

        display = files.Relative(full);
        if (Directory.Exists(full))
        {
            refused = FileText.Error(FileOutcome.IsDirectory, files.Relative(full, isDirectory: true), "read");
            return null;
        }

        if (!File.Exists(full))
        {
            refused = FileText.Error(FileOutcome.Missing, display, "read");
            return null;
        }

        try
        {
            var stream = RegularFiles.OpenRead(full, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > limits.MaxFileBytes)
            {
                stream.Dispose();
                refused = OfficeText.TooBig(display, limits.MaxFileBytes);
                return null;
            }

            return stream;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            refused = FileText.Error(FileOutcome.Failed, display, "read", ex.Message);
            return null;
        }
    }

    /// <summary>The read of an open stream: the package judged, then the reader for its kind.</summary>
    public static string Read(Stream stream, string display, OfficeKind kind, OfficeRequest request, OfficeLimits limits, CancellationToken cancellationToken, bool marked = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (answer, refused) = WithPackage(stream, display, kind, limits, (package, main) =>
        {
            var fence = UntrustedText.FenceIf(marked);
            return kind switch
            {
                OfficeKind.Word => Word(package, main, display, request, cancellationToken, fence),
                OfficeKind.Excel => FenceUnderHeader(new ExcelReader(package, main, cancellationToken).Read(display, request.Sheet, request.Range, request.Formulas, WorkingDirectory.MaxReadChars, request.Extras), marked),
                _ => Slides(package, main, display, request, cancellationToken, fence),
            };
        });
        if (refused is not null)
        {
            return refused;
        }

        answer = UntrustedText.Scrub(answer!);
        return marked && !answer.StartsWith("Error", StringComparison.Ordinal) ? UntrustedText.WithNote(answer) : answer;
    }

    /// <summary>
    /// A Word document's body for <c>compare_documents</c> (2026-12-05, Item #21): the Markdown <see cref="WordReader"/> writes under
    /// <see cref="WordReader.BodyOnly"/>, up to <paramref name="limit"/> characters (<c>Cut</c> when there was more), scrubbed, with its display path; or the sentence
    /// <c>read_office</c> would give (the same opening, size, password, kind and damage refusals, through one <see cref="WithPackage"/>).
    /// <c>Note</c> is the read's own note (<see cref="OfficeText.DamagedPast"/>, <see cref="OfficeText.RestTooLarge"/>): the body stops early
    /// there, so the caller says so rather than read the rest as removed (2026-12-06, review #23).
    /// </summary>
    public static (string? Markdown, bool Cut, string Display, string? Refusal, string? Note) WordBody(WorkingDirectory files, string path, int limit, CancellationToken cancellationToken, OfficeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        limits ??= OfficeLimits.Default;
        if (Open(files, path, limits, out string display, out var refused) is not { } stream)
        {
            return (null, false, display, refused, null);
        }

        using (stream)
        {
            bool cut = false;
            string? note = null;
            var (text, error) = WithPackage(stream, display, OfficeKind.Word, limits, (package, main) =>
            {
                var read = new WordReader(package, main, limit + 1, aloud: false, cancellationToken) { BodyOnly = true }.Read();
                cut = read.More || read.Text.Length > limit;
                note = read.Note;
                return TextCut.Safe(read.Text, limit);
            });
            return error is not null ? (null, false, display, error, null) : (UntrustedText.Scrub(text!), cut, display, null, note);
        }
    }

    /// <summary>
    /// An open stream's package judged (its size, a password, not a zip, no main part, another kind than <paramref name="kind"/>), then
    /// <paramref name="read"/> over it; every read failure mapped to its sentence (2026-12-05: <see cref="Read(Stream, string, OfficeKind, OfficeRequest, OfficeLimits, CancellationToken, bool)"/>
    /// and <see cref="WordBody"/> share it, so neither copy drifts). The text, or the refusal.
    /// </summary>
    private static (string? Text, string? Refusal) WithPackage(Stream stream, string display, OfficeKind kind, OfficeLimits limits, Func<OfficePackage, string, string> read)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(limits);
        if (stream.Length > limits.MaxFileBytes)
        {
            return (null, OfficeText.TooBig(display, limits.MaxFileBytes));
        }

        try
        {
            using var package = Package(stream, display, limits, out string? main, out var actual, out string? error);
            if (error is not null)
            {
                return (null, error);
            }

            return actual != kind ? (null, OfficeText.OtherKind(display, actual)) : (read(package!, main!), null);
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return (null, Refusal(ex, display));
        }
    }

    /// <summary>The zip opened and its main part found and judged by its root element; <paramref name="error"/> when it isn't an Office document.</summary>
    private static OfficePackage? Package(Stream stream, string display, OfficeLimits limits, out string? main, out OfficeKind kind, out string? error)
    {
        main = null;
        kind = OfficeKind.Word;
        error = null;
        Span<byte> head = stackalloc byte[8];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        if (OfficeFile.LooksLikeCompoundFile(head[..read]))
        {
            error = OfficeText.Protected(display);
            return null;
        }

        if (!OfficeFile.LooksLikeZip(head[..read]))
        {
            error = OfficeText.NotOffice(display);
            return null;
        }

        var package = OfficePackage.Open(stream, limits);
        bool keep = false;
        try
        {
            main = package.MainPart();
            if (main is null)
            {
                error = OfficeText.NotOffice(display);
                return null;
            }

            string part = main;
            var x = new OfficeXml();
            var root = OfficePackage.Guard(part, () =>
            {
                using var reader = package.Streamed(part);
                reader.MoveToContent();
                return (Local: reader.LocalName, Ns: x.Key(reader.NamespaceURI));
            });

            OfficeKind? found = root switch
            {
                ("document", OfficeXml.W) => OfficeKind.Word,
                ("workbook", OfficeXml.S) => OfficeKind.Excel,
                ("presentation", OfficeXml.P) => OfficeKind.Slides,
                _ => null,
            };

            if (found is null)
            {
                error = OfficeText.NotOffice(display);
                return null;
            }

            kind = found.Value;
            keep = true;
            return package;
        }
        finally
        {
            // Disposed on every way out but the one that hands it on (2026-10-28, review P6-03: a throw from Guard leaked it).
            if (!keep)
            {
                package.Dispose();
            }
        }
    }

    /// <summary>
    /// A workbook's answer with the lines under its header fenced as one block (2026-11-16): its cells are laid out in a table the reader
    /// builds whole. A refusal (<c>Error</c>) and a one-line answer pass as they are.
    /// </summary>
    private static string FenceUnderHeader(string answer, bool marked)
    {
        int newline = answer.IndexOf('\n');
        if (!marked || newline < 0 || answer.StartsWith("Error", StringComparison.Ordinal) || answer[(newline + 1)..].Trim().Length == 0)
        {
            return answer;
        }

        return answer[..(newline + 1)] + UntrustedText.Fenced(answer[(newline + 1)..]);
    }

    private static string Word(OfficePackage package, string main, string display, OfficeRequest request, CancellationToken cancellationToken, Func<string, string> fence)
    {
        int budget = WorkingDirectory.MaxReadChars;

        // Held at int.MaxValue (2026-10-28, review P1-15: a large from_char overflowed into a negative limit), PdfPageRange.LastOf's way.
        int limit = (int)Math.Min((long)request.FromChar + budget + 1, int.MaxValue);
        var read = new WordReader(package, main, limit, aloud: false, cancellationToken) { Extras = request.Extras, Changes = request.Changes }.Read();
        string text = read.Text;
        if (request.FromChar > 0 && request.FromChar >= text.Length)
        {
            return OfficeText.PastTheText(display, text.Length, request.FromChar);
        }

        int start = request.FromChar > 0 ? TextCut.SafeStart(text, Math.Min(request.FromChar, text.Length)) : 0;
        int length = TextCut.SafeLength(text.AsSpan(start), Math.Min(budget, text.Length - start));
        int end = start + length;
        bool more = end < text.Length || read.More;
        string header = OfficeText.WordHeader(display, start, end, more ? null : text.Length, more ? end : null);
        string body = text.Substring(start, length);
        return header + (body.Length > 0 ? "\n" + fence(body) : "") + (read.Note is { } note ? "\n" + note : "");
    }

    private static string Slides(OfficePackage package, string main, string display, OfficeRequest request, CancellationToken cancellationToken, Func<string, string> fence)
    {
        var reader = new SlidesReader(package, main, cancellationToken);
        int count = reader.Count;
        if (count == 0)
        {
            return OfficeText.NoSlides(display);
        }

        var asked = request.Slides?.Resolve(count) ?? [.. Enumerable.Range(1, count)];
        if (asked.Count == 0)
        {
            return OfficeText.SlidesPastTheEnd(display, count, request.SlidesSpec);
        }

        int budget = WorkingDirectory.MaxReadChars;

        // A slide's text read to well past what one answer shows (review P5-03), so its cut and from_char still work.
        int slideLimit = (int)Math.Min((long)request.FromChar + 4L * budget, int.MaxValue);
        var body = new StringBuilder();
        var shown = new List<int>();
        OfficeReadException? failure = null;
        int read = 0;
        foreach (int number in asked)
        {
            string text;
            bool own = false;
            try
            {
                text = SlidesReader.Render(reader.Read(number, request.Notes, aloud: false, slideLimit, request.Extras));
                read++;
            }
            catch (OfficeReadException ex)
            {
                // A slide that won't read is a line in its place, the rest read on (2026-10-28, review P2-04/P3-07: a damaged or oversized
                // slide threw away every slide before it); it counts as shown, so it is never offered again as next.
                failure ??= ex;
                if (request.FromChar > 0)
                {
                    return Refusal(ex, display);
                }

                text = OfficeText.SlideNotRead(number, ex.Part, ex.TooLarge);
                own = true;
            }

            Func<string, string> piece = own ? static t => t : fence;

            int skipped = 0;
            if (request.FromChar > 0)
            {
                if (request.FromChar >= text.Length)
                {
                    return OfficeText.PastTheText(display, text.Length, request.FromChar);
                }

                skipped = TextCut.SafeStart(text, request.FromChar);
                text = text[skipped..];
            }

            int room = budget - body.Length - (body.Length > 0 ? 2 : 0);   // the "\n\n" before it (review P13-03)
            if (shown.Count > 0 && text.Length > room)
            {
                break;
            }

            body.Append(body.Length > 0 ? "\n\n" : "");
            if (text.Length > Math.Max(room, 0) && shown.Count == 0)
            {
                int cut = TextCut.SafeLength(text, Math.Min(Math.Max(room, 1000), text.Length));
                body.Append(piece(text[..cut])).Append('\n').Append(OfficeText.SlideCut(number, skipped + cut, skipped + text.Length));
            }
            else
            {
                body.Append(piece(text));
            }

            shown.Add(number);
        }

        if (failure is not null && read == 0)
        {
            return Refusal(failure, display);   // nothing read at all: the first refusal, not a page of "not read" lines
        }

        var rest = asked.Skip(shown.Count).ToList();
        string? next = rest.Count == 0 ? null : PdfText.Spec(rest);
        return OfficeText.SlidesHeader(display, shown, count, next) + "\n" + body;
    }
}
