using System.Text;
using NeonSidekick.Web;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// The headless-browser seam without a browser: <see cref="Executable"/> is what <see cref="Locate"/>
/// finds (null = none installed), <see cref="Html"/> what a run dumps (null = the run fails with
/// <see cref="Failure"/>), and every run is recorded. A print to PDF (2026-10-03) writes <see cref="PdfBytes"/> to its output
/// path, or fails with <see cref="PdfFailure"/> when that is set.
/// </summary>
public sealed class FakeHeadlessBrowser : IHeadlessBrowser
{
    /// <summary>Edge's place on this OS (2026-10-06, the macOS build: a Windows path reads as one name there, so its <c>msedge</c> was lost).</summary>
    public string? Executable { get; set; } = OperatingSystem.IsWindows()
        ? @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
        : "/Applications/Microsoft Edge.app/Contents/MacOS/msedge";

    public string? Html { get; set; }

    /// <summary>The cookies a run with <see cref="Html"/> hands back (2026-10-11), and the address it says the page ended on.</summary>
    public List<BrowserCookie> Cookies { get; } = new();

    public string FinalUrl { get; set; } = "";

    /// <summary>What <see cref="Identify"/> answers (2026-10-11): never the machine's own browser, so a header pin holds anywhere.</summary>
    public BrowserIdentity Identity { get; set; } = BrowserIdentity.Fallback;

    public string Failure { get; set; } = "it printed nothing";

    public List<Uri> Runs { get; } = new();

    public List<string> LocateCalls { get; } = new();

    public List<(Uri Page, string Output)> PdfRuns { get; } = new();

    /// <summary>The HTML of each page the app wrote, read at the run (the converter deletes it after).</summary>
    public List<string> PdfPages { get; } = new();

    public string? PdfFailure { get; set; }

    /// <summary>Awaited by a print to PDF before it writes (2026-12-24): a slow one an Esc stops.</summary>
    public Func<CancellationToken, Task>? PdfHold { get; set; }

    public byte[] PdfBytes { get; set; } = Encoding.ASCII.GetBytes("%PDF-1.7 fake browser");

    public string? Locate(string configuredPath)
    {
        LocateCalls.Add(configuredPath);
        return configuredPath.Length > 0 ? configuredPath : Executable;
    }

    public BrowserIdentity Identify(string configuredPath) => Identity;

    /// <summary>The downloads the next runs report, and what each run was told it may save (2026-12-31).</summary>
    public List<PageDownload> Downloads { get; } = new();

    public List<PageSave?> Saves { get; } = new();

    public Task<BrowserDump> DumpDomAsync(string executable, Uri url, PageSave? save, CancellationToken cancellationToken)
    {
        Runs.Add(url);
        Saves.Add(save);
        return Task.FromResult((Html is null ? new BrowserDump(null, Failure) : new BrowserDump(Html, "", FinalUrl, Cookies.ToList())) with { Downloads = Downloads.ToList() });
    }

    /// <summary>Each print's reach (2026-10-22, review R1), in run order.</summary>
    public List<PrintReach?> PdfReaches { get; } = [];

    public async Task<BrowserPdf> PrintToPdfAsync(string executable, Uri page, string outputPath, PrintReach? reach, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PdfRuns.Add((page, outputPath));
        PdfReaches.Add(reach);
        if (page.IsFile && File.Exists(page.LocalPath))
        {
            PdfPages.Add(File.ReadAllText(page.LocalPath));
        }

        if (PdfHold is { } hold)
        {
            await hold(cancellationToken);
        }

        if (PdfFailure is not null)
        {
            return new BrowserPdf(false, PdfFailure);
        }

        File.WriteAllBytes(outputPath, PdfBytes);
        return new BrowserPdf(true, "");
    }

    /// <summary>
    /// What a PDF read answers (2026-10-11, the shopping list's reference documents): <see cref="PdfReadPages"/>'s pages, the count of them
    /// unless <see cref="PdfReadCount"/> says more; every read's size recorded. Since 2026-10-14 (the PDF plan) it honors the options as the
    /// real reader does — <see cref="PdfReadOptions.Pages"/> and <see cref="PdfReadOptions.PicturePages"/> (a page drawn keeps the picture it
    /// was given, a page not given is the tiny PNG; one not drawn loses it), the outline and labels when asked (<see cref="PdfOutline"/>, <see cref="PdfLabels"/>),
    /// a <see cref="PdfLocked"/> file — records each read's options in <see cref="PdfReadOptionsSeen"/>, and stops after
    /// <see cref="PdfStopAfter"/> pages with <see cref="PdfStopDetail"/>, as a run that timed out keeps what it read.
    /// </summary>
    public List<PdfPageRead> PdfReadPages { get; } = new();

    public int? PdfReadCount { get; set; }

    public List<int> PdfReads { get; } = new();

    public List<PdfReadOptions> PdfReadOptionsSeen { get; } = new();

    public List<PdfOutlineItem> PdfOutline { get; } = new();

    public List<string> PdfLabels { get; } = new();

    public bool PdfLocked { get; set; }

    /// <summary>The form a read answers when asked for its fields (2026-10-14, gap 98), and whether it is XFA alone.</summary>
    public List<PdfFormField> PdfFields { get; } = new();

    public bool PdfPureXfa { get; set; }

    /// <summary>
    /// The annotations a read answers when asked (2026-12-05, Item #22), those from the asked first page on; <see cref="PdfAnnotationsThrough"/>
    /// null reads them all, else the run stopped after that page (with <see cref="PdfStopDetail"/>).
    /// </summary>
    public List<PdfAnnotation> PdfAnnotations { get; } = new();

    public int? PdfAnnotationsThrough { get; set; }

    /// <summary>The text items with their places by page (2026-12-05, Item #24), answered for the asked item pages read; a page left out has none.</summary>
    public Dictionary<int, List<PdfTextItem>> PdfItems { get; } = new();

    public int? PdfStopAfter { get; set; }

    public string PdfStopDetail { get; set; } = "stopped after 2 min";

    /// <summary>A one-pixel PNG, the picture a drawn page gets when <see cref="PdfReadPages"/> gives none.</summary>
    public static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public Task<PdfRead> ReadPdfAsync(string executable, byte[] pdf, PdfReadOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PdfReads.Add(pdf.Length);
        PdfReadOptionsSeen.Add(options);
        if (PdfLocked)
        {
            return Task.FromResult(new PdfRead(false, HeadlessBrowser.PdfLockedDetail, 0, []) { Locked = true });
        }

        int count = PdfReadCount ?? PdfReadPages.Count;
        var wanted = options.PagesOf(count);
        var pages = new List<PdfPageRead>();
        string detail = "";
        foreach (int number in wanted)
        {
            if (PdfStopAfter is { } stop && pages.Count >= stop)
            {
                detail = PdfStopDetail;
                break;
            }

            // A page the test gave is drawn as given (its Png may be null on purpose: a page with no picture); one it did not give is
            // blank text, and drawn as the tiny PNG.
            var given = PdfReadPages.FirstOrDefault(p => p.Number == number);
            var page = given ?? new PdfPageRead(number, "", TinyPng, 1, 1);
            pages.Add(options.Draws(number) ? page : page with { Png = null });
        }

        if (detail.Length == 0 && options.Pages is null && pages.Count < count)
        {
            detail = $"read the first {pages.Count} of {count} pages";
        }

        int through = options.Annotations ? Math.Min(count, PdfAnnotationsThrough ?? count) : 0;
        if (options.Annotations && through < count)
        {
            detail = PdfStopDetail;
        }

        // As the real reader: at most MaxAnnotations come back, and a capped last page is dropped (review #44).
        var annotations = options.Annotations ? PdfAnnotations.Where(a => a.Page >= options.AnnotationsFrom && a.Page <= through).Take(BrowserPdfReader.MaxAnnotations).ToList() : null;
        if (annotations is not null)
        {
            through = BrowserPdfReader.CapAnnotations(annotations, options.AnnotationsFrom, through);
        }

        var items = options.ItemPages is { } itemPages
            ? pages.Where(p => itemPages.Contains(p.Number) && PdfItems.ContainsKey(p.Number)).ToDictionary(p => p.Number, p => (IReadOnlyList<PdfTextItem>)PdfItems[p.Number])
            : null;
        bool ok = pages.Count > 0 || (wanted.Count == 0 && count > 0);
        return Task.FromResult(new PdfRead(ok, ok ? detail : Failure, count, pages)
        {
            Annotations = annotations,
            AnnotationsThrough = through,
            Items = items,
            Outline = options.Outline ? PdfOutline.ToList() : null,
            Labels = options.Labels ? PdfLabels.ToList() : null,
            Fields = options.Fields ? PdfFields.ToList() : null,
            PureXfa = options.Fields && PdfPureXfa,
        });
    }

    /// <summary>
    /// What a PDF edit answers (2026-10-14, the PDF plan's phase 4b): every job recorded in <see cref="EditJobs"/>; the pages worked out
    /// from <see cref="EditPageCount"/> through the job's own rule (its refusal answered as the real run answers it); then
    /// <see cref="EditOutcome"/> when set (a locked input, a form's refusal, a failure), else <see cref="EditBytes"/> made, of
    /// <see cref="EditResultPages"/> pages.
    /// </summary>
    public List<PdfEditJob> EditJobs { get; } = new();

    public int EditPageCount { get; set; } = 3;

    public int EditResultPages { get; set; } = 2;

    public PdfEdit? EditOutcome { get; set; }

    public byte[] EditBytes { get; set; } = Encoding.ASCII.GetBytes("%PDF-1.7 edited by the fake");

    public Task<PdfEdit> EditPdfAsync(string executable, PdfEditJob job, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EditJobs.Add(job);
        if (EditOutcome is { LockedInput: not null } locked)
        {
            return Task.FromResult(locked);
        }

        var (pages, error) = job.PagesFor(EditPageCount);
        if (pages is null)
        {
            return Task.FromResult(new PdfEdit(false, error ?? "no pages", null, EditPageCount) { Refused = error });
        }

        return Task.FromResult(EditOutcome ?? new PdfEdit(true, "", EditBytes, EditResultPages) { Pages = pages });
    }

    /// <summary>
    /// Each draw asked for (2026-11-16, plan sharded-hugging-puppy #9), and what it answers: <see cref="RenderOutcome"/> when set, else
    /// <see cref="RenderBytes"/> (a real 4×3 PNG, so the tools can fit it for the model) at <see cref="RenderWidth"/>×<see cref="RenderHeight"/>.
    /// </summary>
    public List<RenderJob> RenderJobs { get; } = new();

    public PictureRender? RenderOutcome { get; set; }

    public byte[] RenderBytes { get; set; } = RenderPng;

    public int RenderWidth { get; set; } = 4;

    public int RenderHeight { get; set; } = 3;

    /// <summary>A 4×3 opaque PNG.</summary>
    public static readonly byte[] RenderPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAQAAAADCAIAAAA7ljmRAAAAEElEQVR4nGM4YRMFRww4OQBFShBp3JawGAAAAABJRU5ErkJggg==");

    public Task<PictureRender> RenderPictureAsync(string executable, RenderJob job, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RenderJobs.Add(job);
        return Task.FromResult(RenderOutcome ?? new PictureRender(true, "", RenderBytes, RenderWidth, RenderHeight));
    }
}
