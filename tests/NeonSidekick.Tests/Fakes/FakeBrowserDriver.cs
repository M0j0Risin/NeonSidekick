using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// The driven Browser window in tests (2026-12-09, the twinkling-stream plan's Item #1): a page of a given address and title, script answers by
/// the script's kind (<see cref="Answer"/>, else the canned ones below), every input and Back recorded, the window's state as set. A click on
/// <see cref="NavigatesTo"/> moves the page there.
/// </summary>
public sealed class FakeBrowserDriver : IBrowserDriver
{
    public string Url { get; set; } = "https://example.com/";

    public string Title { get; set; } = "Example Domain";

    public bool OpenedByModel { get; set; } = true;

    public bool Closed { get; set; }

    public int Navigations { get; set; }

    public List<BrowserInput> Inputs { get; } = new();

    public List<string> Hosts { get; } = new();

    public List<string> Scripts { get; } = new();

    public List<Uri?> Begins { get; } = new();

    public int Backs { get; private set; }

    public int Ends { get; private set; }

    /// <summary>The act windows closed (<see cref="IBrowserDriver.EndAct"/>) and the opens undone (<see cref="IBrowserDriver.CancelOpen"/>).</summary>
    public int ActsEnded { get; private set; }

    public int OpensCancelled { get; private set; }

    /// <summary>The targets let through once (<see cref="IBrowserDriver.AdmitOnce"/>).</summary>
    public List<Uri> AdmittedOnce { get; } = new();

    /// <summary>The let-through standing now: set by <see cref="IBrowserDriver.AdmitOnce"/>, gone at <see cref="IBrowserDriver.EndAct"/> (2026-12-11, review #1, #30).</summary>
    public Uri? Armed { get; private set; }

    /// <summary>The let-throughs, inputs and act ends in the order they came (<c>admit &lt;url&gt;</c>, <c>input &lt;kind&gt;</c>, <c>end</c>).</summary>
    public List<string> Log { get; } = new();

    /// <summary>A page load begins while the screenshot is taken (2026-12-11, review #28).</summary>
    public bool LoadDuringShot { get; set; }

    /// <summary>The page loads refused and downloads cancelled the next take reports (2026-12-10, review #40), emptied by it.</summary>
    public List<string> Refused { get; } = new();

    /// <summary>The page's downloads the next take reports (2026-12-31), and whether one still comes.</summary>
    public List<PageDownload> Downloads { get; } = new();

    public bool Downloading { get; set; }

    /// <summary>A held load waits (the settle's <see cref="BrowserDriveState.Pending"/>).</summary>
    public bool Pending { get; set; }

    /// <summary>A page load begins between the read before the ask and the input: the input refuses as a driver does (review #34).</summary>
    public bool LoadDuringAsk { get; set; }

    /// <summary>Inputs the fake sends before it refuses the rest as a moved page would (null: all of them).</summary>
    public int? AcceptInputs { get; set; }

    public bool Driving { get; private set; }

    /// <summary>Run after each input and Back: a screen test steps its manual clock through the settling that follows.</summary>
    public Action? Sent { get; set; }

    /// <summary>False: no window is open for a drive on the user's page.</summary>
    public bool WindowOpen { get; set; } = true;

    /// <summary>An address a tap moves the page to; null: taps stay.</summary>
    public string? NavigatesTo { get; set; }

    /// <summary>The answer to a script, by its kind; null falls back to the canned ones.</summary>
    public Func<string, string?>? Answer { get; set; }

    /// <summary>The element list's JSON (<see cref="BrowserScripts.List"/>).</summary>
    public string List { get; set; } =
        """{"u":"https://example.com/","t":"Example Domain","g":false,"o":false,"n":2,"sy":0,"sh":900,"vh":800,"e":[{"i":1,"r":"link","n":"More information","s":"","v":true,"c":false,"k":"a1"},{"i":2,"r":"input:password","n":"Password","s":"","v":true,"c":false,"k":"b2"}]}""";

    /// <summary>The resolved element's JSON (<see cref="BrowserScripts.Resolve"/>).</summary>
    public string Target { get; set; } = """{"ok":true,"x":0.5,"y":0.25,"v":true,"c":false,"f":"","r":"link","n":"More information","h":"https://example.com/more","a":"","m":"","d":false}""";

    public string Focus { get; set; } = """{"ok":true,"f":"text","r":"input:text","n":"Search","a":"","m":""}""";

    /// <summary>The element at a point's JSON (<see cref="BrowserScripts.AtPoint"/>): nothing interactive by default.</summary>
    public string Point { get; set; } = """{"ok":false,"why":"none"}""";

    public string Page { get; set; } = "<html><head><title>Example Domain</title></head><body><h1>Example Domain</h1><p>Hello.</p></body></html>";

    /// <summary>Run as a begin reaches the window, before the drive is on (2026-12-25): what the user did there just before it.</summary>
    public Action? Beginning { get; set; }

    public Task<bool> BeginAsync(BrowserDriveGate gate, Uri? opening)
    {
        Begins.Add(opening);
        Beginning?.Invoke();
        if (opening is null && !WindowOpen)
        {
            return Task.FromResult(false);
        }

        if (opening is not null)
        {
            Url = opening.AbsoluteUri;
            OpenedByModel = true;
            Navigations++;
        }

        Driving = true;
        if (opening is not null)
        {
            Sent?.Invoke();
        }

        return Task.FromResult(true);
    }

    public Task<BrowserDriveState?> StateAsync(CancellationToken cancellationToken) =>
        Task.FromResult<BrowserDriveState?>(Closed ? BrowserDriveState.Gone : Driving ? new BrowserDriveState(Url, Title, false, true, Navigations, OpenedByModel, Pending, false, Downloading) : null);

    public Task<BrowserDriveEvents> TakeEventsAsync(CancellationToken cancellationToken)
    {
        var taken = new BrowserDriveEvents([.. Refused], [.. Downloads]);
        Refused.Clear();
        Downloads.Clear();
        return Task.FromResult(taken);
    }

    public void AdmitOnce(Uri url)
    {
        AdmittedOnce.Add(url);
        Armed = url;
        Log.Add("admit " + url.AbsoluteUri);
    }

    public void EndAct()
    {
        ActsEnded++;
        Armed = null;
        Log.Add("end");
    }

    public void CancelOpen() => OpensCancelled++;

    public Task<string?> EvaluateAsync(string script, CancellationToken cancellationToken)
    {
        Scripts.Add(script);
        if (Answer?.Invoke(script) is { } answer)
        {
            return Task.FromResult<string?>(answer);
        }

        string? canned =
            script.Contains("A.index - 1", StringComparison.Ordinal) ? Target
            : script.Contains("A.px * vw", StringComparison.Ordinal) ? Point
            : script.Contains("document.activeElement", StringComparison.Ordinal) && !script.Contains("const all = walk()", StringComparison.Ordinal) ? Focus
            : script.Contains("const all = walk();\nconst items", StringComparison.Ordinal) || script.Contains("items.push", StringComparison.Ordinal) ? List
            : script.Contains("outerHTML", StringComparison.Ordinal) ? $$"""{"u":"{{Url}}","t":"{{Title}}","h":{{System.Text.Json.JsonSerializer.Serialize(Page, FakeJson.Default.String)}},"g":false,"o":false}"""
            : script.Contains("scrollBy", StringComparison.Ordinal) ? """{"moved":800}"""
            : $$"""{"u":"{{Url}}","t":"{{Title}}","r":"complete","g":false,"o":false,"m":"10:20"}""";
        return Task.FromResult<string?>(canned);
    }

    public Task<BrowserShot?> ScreenshotAsync(int maxWidth, CancellationToken cancellationToken)
    {
        if (LoadDuringShot)
        {
            LoadDuringShot = false;
            Navigations++;
        }

        return Task.FromResult<BrowserShot?>(new BrowserShot([0xFF, 0xD8, 0xFF, 0xD9], 1280, 720));
    }

    /// <summary>The input or Back after this many never answers (2026-12-24): <see cref="Hung"/> runs, then it waits for its token.</summary>
    public int? HangAfter { get; set; }

    public Action? Hung { get; set; }

    private async Task<string?> HangAsync(CancellationToken cancellationToken)
    {
        Hung?.Invoke();
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return null;
    }

    public Task<string?> InputAsync(BrowserInput input, string expectedSite, int expectedNavigations, CancellationToken cancellationToken)
    {
        if (HangAfter == Inputs.Count)
        {
            return HangAsync(cancellationToken);
        }

        if (LoadDuringAsk)
        {
            LoadDuringAsk = false;
            Navigations++;
        }

        if (expectedNavigations != Navigations)
        {
            return Task.FromResult<string?>(BrowserControlText.PageChanged);
        }

        if (AcceptInputs is { } left)
        {
            if (left <= 0)
            {
                return Task.FromResult<string?>(BrowserControlText.PageChanged);
            }

            AcceptInputs = left - 1;
        }

        Inputs.Add(input);
        Hosts.Add(expectedSite);
        Log.Add("input " + input.Kind);
        Sent?.Invoke();
        if (input.Kind == BrowserInputKind.Tap && NavigatesTo is { } next)
        {
            Url = next;
            Navigations++;
        }

        return Task.FromResult<string?>(null);
    }

    public Task<string?> BackAsync(CancellationToken cancellationToken)
    {
        if (HangAfter == Backs)
        {
            return HangAsync(cancellationToken);
        }

        Backs++;
        Navigations++;
        Sent?.Invoke();
        return Task.FromResult<string?>(null);
    }

    public void End()
    {
        Ends++;
        Driving = false;
    }

    /// <summary>The marks shown, in order (2026-12-23); each steps a screen test's clock as an input does, since the ring is waited on.</summary>
    public List<BrowserMark> Marks { get; } = new();

    public void Mark(BrowserMark mark)
    {
        Marks.Add(mark);
        Log.Add("mark " + mark.Kind);
        if (mark is { Kind: BrowserMarkKind.Hold, Box: not null })
        {
            Sent?.Invoke();
        }
    }

    public event Action<BrowserDriveStop>? Stopped;

    /// <summary>The user in the window: <i>Take over</i> (the page theirs, and kept) or its close.</summary>
    public void Stop(BrowserDriveStop how)
    {
        if (how == BrowserDriveStop.TakenOver)
        {
            OpenedByModel = false;
            KeptPage = Url;
        }
        else
        {
            Closed = true;
        }

        Stopped?.Invoke(how);   // before any call can see the drive gone, as the driver promises
        Driving = false;
    }

    public string? KeptPage { get; set; }

    public void ReleaseKept() => KeptPage = null;

    /// <summary>What the page logged and asked for; null: it doesn't answer.</summary>
    public BrowserRecordView? Record { get; set; } = new([], [], false);

    /// <summary>Whether each look at the record asked for the uncaught errors.</summary>
    public List<bool> UncaughtAsked { get; } = new();

    public Func<int, BrowserBody?> Body { get; set; } = _ => BrowserBody.None(BrowserBodyMiss.Unknown);

    public Task<BrowserRecordView?> RecordAsync(bool uncaught, CancellationToken cancellationToken)
    {
        UncaughtAsked.Add(uncaught);
        return Task.FromResult(Record);
    }

    public bool Bodies { get; set; } = true;

    public Task<BrowserBody?> BodyAsync(int request, CancellationToken cancellationToken) => Task.FromResult(Body(request));
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
internal sealed partial class FakeJson : System.Text.Json.Serialization.JsonSerializerContext;
