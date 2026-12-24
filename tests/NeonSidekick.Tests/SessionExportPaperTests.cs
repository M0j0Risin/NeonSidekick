using System.IO.Compression;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Llm;
using NeonSidekick.Pdf;
using NeonSidekick.Printing;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// A session exported as a PDF and as a Word document (2026-12-23, the user's asks): the page's look on paper, the print and what it leaves behind,
/// the Word document read back with the app's own reader, their picture budget, and a cancel. One print runs in the machine's own browser, skipped
/// where none is installed.
/// </summary>
public sealed class SessionExportPaperTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = ManualTimeProvider.DefaultZone;
    private static readonly DateTimeOffset At = ManualTimeProvider.DefaultUtcNow;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "export-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _temp;
    private readonly FakeHeadlessBrowser _browser = new();
    private readonly WorkingDirectory _files;

    public SessionExportPaperTests()
    {
        _root = Path.Combine(_dir, "files");
        _temp = Path.Combine(_dir, "temp");
        Directory.CreateDirectory(_root);
        _files = new WorkingDirectory(() => _root, TimeProvider.System);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private PdfConverter Pdf(IHeadlessBrowser? browser = null)
    {
        var web = new WebAccess(new HttpClient(new StubHttpMessageHandler()), browser ?? _browser, TimeProvider.System);
        return new PdfConverter(web.Browser, web.Fetcher, new PrintService(new FakePrintSpooler(), _files, () => new AppSettingsData(), TimeProvider.System), _files, () => new AppSettingsData(), TimeProvider.System, _temp);
    }

    private Task<(string? Path, string? Error)> Export(SessionRecord record, SessionExportFormat format, CancellationToken cancellationToken = default, IHeadlessBrowser? browser = null) =>
        SessionExport.WriteAsync(_files, record, format, Zone, Theme.Current, Pdf(browser), new ManualTimeProvider(), cancellationToken);

    private static SessionTurn Turn(int ordinal, string user, string reply, int toolCalls = 0, IReadOnlyList<string>? names = null, bool cancelled = false) =>
        new(ordinal, At.AddMinutes(ordinal), user, reply, toolCalls, names ?? [], [], 0, 1, 1, cancelled);

    private static SessionRecord Record(IReadOnlyList<SessionTurn> turns, string history = "", string title = "Vosk wiring") =>
        new(new SessionSummary(12, At, At.AddMinutes(30), title, TitleSource.FirstLine, "qwen3", turns.Count), turns, history);

    /// <summary>One turn with <paramref name="picture"/> attached, the history as a run leaves it.</summary>
    private static SessionRecord Pictured(byte[] picture, string mediaType, string name = "pony.png", string reply = "A pony.")
    {
        var history = new ConversationHistory("");
        history.AddUser("look", [new ImageAttachment(name, picture, mediaType, 4, 4)]);
        history.AddAssistant(reply);
        ConversationHistory.SetTurnOrdinal(history.LastTurnStart()!, 1);
        return Record([Turn(1, "look", reply)], SessionHistory.ToJson(history.Messages));
    }

    private byte[] Bytes(string relative) => File.ReadAllBytes(Path.Combine(_root, relative));

    private static List<string> Media(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx, writable: false), ZipArchiveMode.Read);
        return zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("word/media/", StringComparison.Ordinal)).ToList();
    }

    // ── PDF ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Pdf_PrintsAPageDressedForPaper_WithNoNetwork_AndLeavesNoTempFile()
    {
        var (path, error) = await Export(Pictured(ImageFileTests.BlackPng(4, 4), ImageFile.Png), SessionExportFormat.Pdf);

        Assert.Null(error);
        Assert.Equal("Vosk-wiring-2026-09-11-1405.pdf", path);
        Assert.Equal(_browser.PdfBytes, Bytes(path!));
        string page = Assert.Single(_browser.PdfPages);
        Assert.Contains("size: Letter", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@top-left { content: \"Vosk wiring\"", page, StringComparison.Ordinal);
        Assert.Contains("src=\"data:image/png;base64,", page, StringComparison.Ordinal);
        Assert.DoesNotContain("var(--", page, StringComparison.Ordinal);   // never the theme's tokens
        Assert.DoesNotContain("color-scheme: dark", page, StringComparison.Ordinal);
        Assert.Same(PrintReach.Nothing, Assert.Single(_browser.PdfReaches));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
        Assert.Single(Directory.EnumerateFileSystemEntries(_root));

        // The name taken: the next number, as the other formats.
        Assert.Equal("Vosk-wiring-2026-09-11-1405-2.pdf", (await Export(Record([Turn(1, "hi", "hello")]), SessionExportFormat.Pdf)).Path);
    }

    [Fact]
    public async Task Pdf_NoBrowser_AFailedPrint_ACancel_AndTooManyPictures_LeaveNothing()
    {
        var record = Record([Turn(1, "hi", "hello")]);
        _browser.Executable = null;
        Assert.Equal((null, SessionText.ExportNoBrowserError), await Export(record, SessionExportFormat.Pdf));

        _browser.Executable = "/usr/bin/msedge";
        _browser.PdfFailure = "it printed nothing";
        Assert.Equal((null, PdfText.BrowserFailed("msedge", "it printed nothing")), await Export(record, SessionExportFormat.Pdf));

        _browser.PdfFailure = null;
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Export(record, SessionExportFormat.Pdf, stopped.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Export(record, SessionExportFormat.Docx, stopped.Token));

        int runs = _browser.PdfRuns.Count;
        byte[] big = new byte[PdfConverter.MaxInlineBytes + 1];
        ImageFileTests.BlackPng(4, 4).CopyTo(big, 0);
        var heavy = Pictured(big, ImageFile.Png);
        Assert.Equal((null, SessionText.ExportPicturesTooLargeError(64)), await Export(heavy, SessionExportFormat.Pdf));
        Assert.Equal((null, SessionText.ExportPicturesTooLargeError(64)), await Export(heavy, SessionExportFormat.Docx));
        Assert.Equal(runs, _browser.PdfRuns.Count);   // refused before the browser starts

        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    /// <summary>The machine's own browser prints it, and the app's own reader finds the words again.</summary>
    [Fact]
    public async Task Pdf_InTheRealBrowser_ReadsBack()
    {
        var browser = new HeadlessBrowser();
        if (browser.Locate("") is not { } executable)
        {
            return;
        }

        string wide = "| " + string.Join(" | ", Enumerable.Range(1, 14).Select(i => "column" + i)) + " |\n|" + string.Concat(Enumerable.Repeat("---|", 14)) + "\n| " + string.Join(" | ", Enumerable.Range(1, 14).Select(i => "value-" + i)) + " |\n";
        var (path, error) = await Export(Record([Turn(1, "Zebra question", "# Heading\n\n" + wide + "\n```\n" + new string('x', 300) + "\n```\n\nQuagga answer")]), SessionExportFormat.Pdf, browser: browser);

        Assert.Null(error);
        var read = await browser.ReadPdfAsync(executable, Bytes(path!), new PdfReadOptions(), CancellationToken.None);
        string text = string.Join("\n", read.Pages.Select(p => p.Text));
        Assert.Contains("Zebra question", text, StringComparison.Ordinal);
        Assert.Contains("Quagga answer", text, StringComparison.Ordinal);
        Assert.Contains("value-14", text.ReplaceLineEndings("").Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);   // the last column is on the paper
        Assert.Contains("page 1 of", text, StringComparison.Ordinal);
    }

    // ── Word ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Docx_ReadsBack_TurnByTurn_WithTheUsersTextAsTyped()
    {
        var record = Record(
        [
            Turn(1, "# not a heading\n*as typed*\n\nsecond part", "# Big\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n```csharp\nvar open = 1;\n", 2, ["read_file", "read_file"]),
            Turn(2, "go on", "> ## Quoted head\n\nDone.", cancelled: true),
        ]);

        var (path, error) = await Export(record, SessionExportFormat.Docx);

        Assert.Null(error);
        Assert.Equal("Vosk-wiring-2026-09-11-1405.docx", path);
        string text = WordWriterTests.ReadBack(Bytes(path!));
        Assert.Contains("# Vosk wiring", text, StringComparison.Ordinal);
        Assert.Contains("## Turn 1 · ", text, StringComparison.Ordinal);
        Assert.Contains("## Turn 2 · ", text, StringComparison.Ordinal);   // an open code fence in the reply before didn't swallow it
        Assert.Contains("### Big", text, StringComparison.Ordinal);        // under the turn's heading
        Assert.Contains("# not a heading", text, StringComparison.Ordinal);
        Assert.Contains("*as typed*", text.Replace("\\", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("second part", text, StringComparison.Ordinal);
        Assert.Contains("2 tool calls: read_file", text, StringComparison.Ordinal);
        Assert.Contains("var open = 1;", text, StringComparison.Ordinal);
        Assert.Contains("Quoted head", text, StringComparison.Ordinal);
        Assert.Contains(SessionText.ExportCancelledNote, text, StringComparison.Ordinal);
        Assert.Contains("| 1 | 2 |", text, StringComparison.Ordinal);
        Assert.Empty(Media(Bytes(path!)));
    }

    /// <summary>The session's own pictures go in; an address a reply wrote never does, whether it names a file on the disk or an export's own name.</summary>
    [Fact]
    public async Task Docx_HoldsTheSessionsPictures_AndNoFileAReplyNames()
    {
        string secret = Path.Combine(_root, "secret.png");
        File.WriteAllBytes(secret, ImageFileTests.BlackPng(8, 8));
        var record = Pictured(ImageFileTests.BlackPng(4, 4), ImageFile.Png, reply: "![mine](" + secret.Replace('\\', '/') + ") ![again](turn-1-1.png) ![rel](secret.png)");

        byte[] docx = Bytes((await Export(record, SessionExportFormat.Docx)).Path!);

        Assert.Single(Media(docx));
        string text = WordWriterTests.ReadBack(docx);
        Assert.Contains("mine", text, StringComparison.Ordinal);
        Assert.Contains("again", text, StringComparison.Ordinal);
    }

    /// <summary>Word takes no WebP: it becomes a PNG where the system can read one, else the placeholder. The document is made either way.</summary>
    [Fact]
    public async Task Docx_AWebP_BecomesAPng()
    {
        byte[] webp = Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA");
        byte[] docx = Bytes((await Export(Pictured(webp, "image/webp", "pony.webp"), SessionExportFormat.Docx)).Path!);

        bool reads = ImageEditor.Apply(webp, new ImageEditRequest(), ImageFormats.Png).Result is not null;
        Assert.Equal(reads ? ["word/media/image1.png"] : [], Media(docx));
        Assert.Contains("A pony.", WordWriterTests.ReadBack(docx), StringComparison.Ordinal);
    }
}
