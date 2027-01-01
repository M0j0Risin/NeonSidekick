using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;

namespace NeonSidekick.Comfy;

/// <summary>
/// One generation asked for, by the model (<c>generate_image</c>) or the user (<c>/comfy imagine</c>). Null numbers and a
/// null <see cref="Negative"/> take the workflow's fallbacks; <see cref="Verbatim"/> (2026-09-24, the user's ask: their
/// own <c>score_9, …</c> prompts sent as typed) drops the family's default negative, so nothing is added to what was
/// given — a negative the workflow's sidecar names is the user's own setting and still applies. <see cref="AnyWorkflow"/>
/// (later on 2026-09-24, <c>/comfy imagine</c>'s) lets a named workflow be any installed one, not only those
/// <c>ComfyUI workflows offered</c> gives the model; with no name the offered ones are still the choice.
/// <see cref="Images"/> (later still on 2026-09-24, the face swap; one <c>Image</c> before) are the input pictures in
/// slot order — <c>image</c>, <c>image2</c>, <c>image3</c> — each a sandbox path or a pasted picture's label; null or
/// empty is none.
/// </summary>
public sealed record ComfyRequest(
    string Prompt,
    string? Workflow = null,
    string? Negative = null,
    bool Verbatim = false,
    long? Seed = null,
    int? Width = null,
    int? Height = null,
    int? Steps = null,
    double? Cfg = null,
    double? Denoise = null,
    IReadOnlyList<string>? Images = null,
    int Count = 1,
    bool AnyWorkflow = false,
    string? NegativeExtra = null,
    bool UserInput = false)
{
    // UserInput (review #73, 2026-11-29): set only on the user's own /comfy imagine (ChatScreen.Imagine), never by generate_image: a favorite outside
    // the sandbox is then read by its full path (the pane's Use as ComfyUI input). The model never reaches a picture outside the sandbox by path.

    /// <summary>How many input pictures were given.</summary>
    public int ImageCount => Images?.Count ?? 0;
}

/// <summary>What a generation came to: the result text (an <c>Error:</c> sentence on failure) and the saved pictures as the model sees them.</summary>
public sealed record ComfyGeneration(string Text, IReadOnlyList<ImageAttachment> Images)
{
    public bool Ok => Images.Count > 0;
}

/// <summary>
/// The image tools' engine (2026-09-24): picks the workflow, uploads the input picture, fills the template, runs it on
/// the ComfyUI server named by <c>ComfyUI › URL</c> (<see cref="ComfyClient"/>) and saves what comes back under the
/// working directory's <c>comfy</c> folder — <c>comfy\pony-txt2img-1234.png</c>, a number added when the
/// name is taken, never an overwrite. One engine for the tool and <c>/comfy imagine</c>, so a picture is made, named and
/// reported the same way whoever asked. The client is kept while the URL stays the same.
/// </summary>
public sealed class ComfyStudio : IDisposable
{
    private const string Category = "Comfy";

    /// <summary>
    /// The most pictures one call makes (<c>count</c>) as the settings stand: <c>ComfyUI max pictures per call</c> clamped
    /// into its range (later on 2026-09-24; a fixed 4 before). Pure.
    /// </summary>
    public static int MaxCountOf(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return Math.Clamp(effective.ComfyMaxPicturesPerCall, AppSettingsData.MinComfyMaxPicturesPerCall, AppSettingsData.MaxComfyMaxPicturesPerCall);
    }

    /// <summary>The ranges the numbers are held to — wide, since a workflow may be anything, but no typo reaches the GPU.</summary>
    public const int MinSide = 64;
    public const int MaxSide = 4096;
    public const int MaxSteps = 200;
    public const double MaxCfg = 30;

    private readonly ComfyWorkflowCatalog _catalog;
    private readonly WorkingDirectory _files;
    private readonly WorkingDirectory? _images;
    private readonly WorkingDirectory? _downloads;
    private readonly Func<AppSettingsData> _effective;
    private readonly Func<Uri, ComfyClient> _clientFactory;
    private readonly Random _random;
    private readonly object _gate = new();
    private readonly Func<int, PastedPicture?>? _pasted;
    private readonly Func<int, PastedPicture?>? _pastedSource;
    private readonly TimeProvider _time;

    // The drain (2026-09-28, the hint row's double-click on the 🖼️ / 🎨): every generation's token is linked to the one in
    // force when it starts; Drain cancels it and puts a fresh one in, so what starts later runs. Both under _gate.
    private CancellationTokenSource _drain = new();
    private int _inFlight;
    private ComfyClient? _client;
    private string? _clientUrl;

    /// <param name="clientFactory">Makes the client for a URL; null = <see cref="ComfyClient"/> over its own transport. Tests pass one over a stub handler.</param>
    /// <param name="pasted">The session's pasted pictures at full size by number (<c>UI.PasteBlocks.Original</c> in the app, later still on 2026-09-24): what an <c>image</c> of <c>[Image #N]</c> reads; null = no paste is ever an input (headless, tests that pass none).</param>
    /// <param name="time">The clock a clipboard paste's upload name is stamped from when it has no file (<see cref="PastedStem"/>); null = the system's.</param>
    /// <param name="images">
    /// The profile's images folder (2026-10-09, the user's ask): the <c>comfy</c> folder is under it, and an input picture named by
    /// its full path there is read from it. Null = the working directory holds both, as before (the tests that pass none).
    /// </param>
    /// <param name="pastedSource">
    /// A paste's source by number without saving it (2026-11-24, review #5: <c>UI.PasteBlocks.Original</c>): what a label's file is compared with.
    /// Null = <paramref name="pasted"/> answers, as before.
    /// </param>
    /// <param name="downloads">The profile's downloads folder (2026-12-31): an input picture named by its full path there is read from it.</param>
    public ComfyStudio(ComfyWorkflowCatalog catalog, WorkingDirectory files, Func<AppSettingsData> effective, Func<Uri, ComfyClient>? clientFactory = null, Random? random = null, Func<int, PastedPicture?>? pasted = null, TimeProvider? time = null, WorkingDirectory? images = null,
        Func<int, PastedPicture?>? pastedSource = null, WorkingDirectory? downloads = null)
    {
        _time = time ?? TimeProvider.System;
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _images = images;
        _downloads = downloads;
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _clientFactory = clientFactory ?? (url => new ComfyClient(url));
        _random = random ?? Random.Shared;
        _pasted = pasted;
        _pastedSource = pastedSource;
    }

    public ComfyWorkflowCatalog Catalog => _catalog;

    /// <summary>
    /// Whether a full path is one of the user's favorites (review #73, 2026-11-29): consulted only for a <see cref="ComfyRequest.UserInput"/>
    /// request's input the sandbox refused. Null: none is.
    /// </summary>
    public Func<string, bool>? IsFavorite { get; init; }

    /// <summary>Whether <c>ComfyUI › Reinforce negatives</c> is on, as the settings stand now.</summary>
    public bool ReinforceNegatives => _effective().ComfyReinforceNegatives;

    /// <summary>
    /// Whether <paramref name="request"/>'s <c>negative_extra</c> is appended: the setting on, some given, the model's own prompt
    /// (not verbatim), no negative set for the call (that one is the whole negative), and a workflow that takes it
    /// (<see cref="ComfyWorkflow.TakesReinforcement"/>). Pure.
    /// </summary>
    public static bool Reinforces(ComfyRequest request, ComfyWorkflow workflow, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(effective);
        return effective.ComfyReinforceNegatives && !string.IsNullOrWhiteSpace(request.NegativeExtra) && !request.Verbatim && request.Negative is null && workflow.TakesReinforcement;
    }

    /// <summary><paramref name="extra"/> after <paramref name="negative"/>, one comma between them, either side's stray commas trimmed. Pure.</summary>
    public static string JoinNegative(string negative, string extra)
    {
        ArgumentNullException.ThrowIfNull(negative);
        ArgumentNullException.ThrowIfNull(extra);
        string head = negative.Trim().TrimEnd(',').TrimEnd();
        string tail = extra.Trim().Trim(',').Trim();
        return head.Length == 0 ? tail : tail.Length == 0 ? head : head + ", " + tail;
    }

    /// <summary>
    /// <paramref name="words"/> (a workflow's <see cref="ComfyWorkflow.TriggerWords"/>) in front of <paramref name="prompt"/>, one <c>, </c>
    /// between (2026-11-26, the user's ask). A phrase the prompt already holds as a whole phrase, in any case, is left out
    /// (<see cref="ComfyWorkflow.HasPhrase"/>), and so is a repeat. With nothing to add the prompt comes back exactly as given, so a verbatim
    /// prompt goes byte for byte; otherwise only the join's side of it loses its spaces and commas. An empty prompt gets the words alone. Pure.
    /// </summary>
    public static string JoinPositive(IReadOnlyList<string>? words, string prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var add = new List<string>();
        foreach (string phrase in (words ?? []).SelectMany(w => ComfyWorkflow.SplitWords(w)))
        {
            if (!ComfyWorkflow.HasPhrase(prompt, phrase) && !add.Any(a => ComfyWorkflow.HasPhrase(a, phrase)))
            {
                add.Add(phrase);
            }
        }

        if (add.Count == 0)
        {
            return prompt;
        }

        string head = string.Join(", ", add);
        string tail = prompt.TrimStart().TrimStart(',').TrimStart();
        return tail.Trim().Length == 0 ? head : head + ", " + tail;
    }

    /// <summary>The pictures-per-call cap as the settings stand now (<see cref="MaxCountOf"/>).</summary>
    public int MaxCount => MaxCountOf(_effective());

    /// <summary>The installed workflows the model is offered: <c>ComfyUI workflows offered</c> as the settings stand (later on 2026-09-24).</summary>
    public IReadOnlyList<ComfyWorkflow> OfferedWorkflows() => ComfyWorkflowCatalog.Offered(_catalog.Workflows, _effective().ComfyWorkflowsOffered);

    /// <summary>The server as the settings stand, or null when <c>ComfyUI › URL</c> is empty or no http(s) URL.</summary>
    public static Uri? ServerOf(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return Uri.TryCreate(effective.ComfyUrl?.Trim(), UriKind.Absolute, out var url) && Web.WebFetcher.IsHttp(url) ? url : null;
    }

    /// <summary>The client for the URL in force, made again when the URL changed; null without one.</summary>
    public ComfyClient? Client()
    {
        if (ServerOf(_effective()) is not { } url)
        {
            return null;
        }

        lock (_gate)
        {
            if (_client is null || !string.Equals(_clientUrl, url.AbsoluteUri, StringComparison.Ordinal))
            {
                _client?.Dispose();
                _client = _clientFactory(url);
                _clientUrl = url.AbsoluteUri;
            }

            return _client;
        }
    }

    /// <summary>
    /// The workflow for <paramref name="request"/>: the one named (any case), else the only one of the right kind —
    /// taking as many input pictures as <paramref name="images"/> (later still on 2026-09-24; image or no image before)
    /// — else an error naming the candidates.
    /// </summary>
    public static (ComfyWorkflow? Workflow, string? Error) Pick(IReadOnlyList<ComfyWorkflow> workflows, string? name, int images)
    {
        ArgumentNullException.ThrowIfNull(workflows);
        if (!string.IsNullOrWhiteSpace(name))
        {
            // Passed with its mention sign (2026-12-29): no workflow's name holds a *, so *portrait can only mean portrait.
            string wanted = Llm.MentionName.Without(name, '*') ?? name.Trim();
            var named = workflows.FirstOrDefault(w => string.Equals(w.Name, wanted, StringComparison.OrdinalIgnoreCase));
            return named is null ? (null, ComfyText.UnknownWorkflow(name.Trim(), workflows)) : (named, null);
        }

        var fit = workflows.Where(w => w.ImageCount == images).ToList();
        return fit.Count == 1 ? (fit[0], null)
            : workflows.Count == 1 ? (workflows[0], null)
            : (null, ComfyText.WhichWorkflow(fit.Count > 0 ? fit : workflows));
    }

    /// <summary>
    /// Runs <paramref name="request"/>: every refusal (no server, no workflow, a bad number, a bad input picture,
    /// ComfyUI's own) is an <c>Error:</c> text with no picture; the caller's cancellation is rethrown.
    /// <paramref name="narrow"/> (2026-09-27, <c>/botchat</c>'s bots: their two workflows alone) chooses the workflows from every
    /// installed one — <c>ComfyUI workflows offered</c> has no say (later that day, the user's call) — before the pick, so a name
    /// outside them is unknown as any other; never applied to <c>/comfy imagine</c>'s any-by-name.
    /// </summary>
    public async Task<ComfyGeneration> GenerateAsync(ComfyRequest request, CancellationToken cancellationToken, Func<IReadOnlyList<ComfyWorkflow>, IReadOnlyList<ComfyWorkflow>>? narrow = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        CancellationToken drain;
        lock (_gate)
        {
            drain = _drain.Token;
            _inFlight++;
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, drain);
            return await GenerateCoreAsync(request, linked.Token, narrow).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _inFlight--;
            }
        }
    }

    /// <summary>Whether a generation is running (<see cref="GenerateAsync"/> entered and not left).</summary>
    public bool Busy
    {
        get { lock (_gate) { return _inFlight > 0; } }
    }

    /// <summary>
    /// The token a generation's work is linked to until the next <see cref="Drain"/> (2026-09-28): what waits to be sent — a
    /// <c>/botchat</c> picture in <c>BotPicturePacer</c> — links to it too, so a drain takes it with the running ones.
    /// </summary>
    public CancellationToken DrainToken
    {
        get { lock (_gate) { return _drain.Token; } }
    }

    /// <summary>
    /// Every generation running now cancelled (2026-09-28, the user's ask: a double-click on the hint row's 🖼️ / 🎨 cancels
    /// the ComfyUI requests): its token cancelled — each <see cref="ComfyClient.RunAsync"/> takes its prompt out of ComfyUI's
    /// queue and interrupts it — and a fresh one in force, so a generation started after runs. Its caller's own token is
    /// untouched: <see cref="GenerateAsync"/> throws <see cref="OperationCanceledException"/> while it is still live, which is
    /// how a caller tells a drain from its own cancel. Returns how many were running.
    /// </summary>
    public int Drain()
    {
        CancellationTokenSource drained;
        int running;
        lock (_gate)
        {
            drained = _drain;
            _drain = new CancellationTokenSource();
            running = _inFlight;
        }

        // Not disposed: a generation may still be linking to its token. Nothing on it needs freeing (no timer).
        drained.Cancel();
        DiagnosticLog.Info(Category, $"Drained {running.ToString(CultureInfo.InvariantCulture)} generation(s).");
        return running;
    }

    private async Task<ComfyGeneration> GenerateCoreAsync(ComfyRequest request, CancellationToken cancellationToken, Func<IReadOnlyList<ComfyWorkflow>, IReadOnlyList<ComfyWorkflow>>? narrow)
    {
        var effective = _effective();
        if (Client() is not { } client)
        {
            return Fail(ComfyText.NoServer);
        }

        var installed = _catalog.Workflows;
        if (installed.Count == 0)
        {
            return Fail(ComfyText.NoWorkflows(_catalog.Roots));
        }

        // The model sees the offered ones only (later on 2026-09-24); /comfy imagine may name any installed one.
        bool anyByName = request.AnyWorkflow && !string.IsNullOrWhiteSpace(request.Workflow);
        var workflows = anyByName ? installed
            : narrow is not null ? narrow(installed)
            : ComfyWorkflowCatalog.Offered(installed, effective.ComfyWorkflowsOffered);
        if (workflows.Count == 0)
        {
            return Fail(ComfyText.NoneOffered);
        }

        var inputs = request.Images ?? [];
        int given = inputs.Count;
        var (workflow, pickError) = Pick(workflows, request.Workflow, given);
        if (workflow is null)
        {
            return Fail(pickError!);
        }

        // Only a workflow that has a {{prompt}} needs one (later still on 2026-09-24: a face swap has nothing to say).
        if (workflow.TakesPrompt && string.IsNullOrWhiteSpace(request.Prompt))
        {
            return Fail(ComfyText.NoPrompt);
        }

        if (given != workflow.ImageCount)
        {
            return Fail(given > 0 && !workflow.TakesImage ? ComfyText.TakesNoImage(workflow.Name)
                : given == 0 && workflow.ImageCount == 1 ? ComfyText.NeedsImage(workflow.Name)
                : ComfyText.WrongImageCount(workflow, given));
        }

        int maxCount = MaxCountOf(effective);
        if (Check(request, maxCount) is { } rangeError)
        {
            return Fail(rangeError);
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(effective.ComfyTimeoutSeconds, AppSettingsData.MinComfyTimeoutSeconds, AppSettingsData.MaxComfyTimeoutSeconds));
        // Each input picture read and uploaded in slot order (later still on 2026-09-24: a face swap's target, then its face).
        var uploaded = new List<string>(given);
        var inputNotes = new List<string>();
        foreach (string image in inputs)
        {
            var input = ReadInput(image, request.UserInput);
            if (input.Error is not null)
            {
                return Fail(input.Error);
            }

            if (input.Saved is not null && ComfyText.TryPastedLabel(image, out int pastedNumber))
            {
                // Where the paste was written, so the model can name the file from now on.
                string note = ComfyText.PastedInput(input.Saved, pastedNumber);
                if (!inputNotes.Contains(note))
                {
                    inputNotes.Add(note);
                }
            }

            var (name, uploadError) = await client.UploadAsync(input.Bytes!, input.FileName!, timeout, cancellationToken).ConfigureAwait(false);
            if (name is null)
            {
                return Fail(uploadError!);
            }

            uploaded.Add(name);
        }

        string? inputNote = inputNotes.Count == 0 ? null : string.Join("\n", inputNotes);

        var defaults = workflow.Defaults;
        string negative = request.Negative ?? (request.Verbatim ? workflow.Negative ?? "" : defaults.Negative);
        if (Reinforces(request, workflow, effective))
        {
            // The model's reinforcing tags after the workflow's own negative (later still on 2026-09-24).
            negative = JoinNegative(negative, request.NegativeExtra!);
        }
        // The LoRAs' trigger words in front (2026-11-26, the user's ask: every run, /comfy imagine and verbatim too), after the blank-prompt check
        // above, which stays on what was asked. The reports say the prompt as sent.
        string positive = JoinPositive(workflow.TriggerWords, request.Prompt);
        var asSent = request with { Prompt = positive };
        long seed = request.Seed ?? NextSeed();
        int count = Math.Clamp(request.Count, 1, maxCount);
        var saved = new List<string>();
        var images = new List<ImageAttachment>();
        ComfyParameters? parameters = null;
        for (int i = 0; i < count; i++)
        {
            long thisSeed = seed + i;
            var values = new ComfyValues(positive, negative, thisSeed, request.Width, request.Height, request.Steps, request.Cfg, request.Denoise, uploaded.Count == 0 ? null : uploaded);
            var graph = workflow.Fill(values);
            // The first run's parameters as sent (2026-09-25): the report's seed is the first one too.
            parameters ??= ComfyWorkflow.ReadParameters(graph);
            var run = await client.RunAsync(graph, timeout, cancellationToken).ConfigureAwait(false);
            if (!run.Ok)
            {
                // What was saved before the failure stays saved, and is said.
                return saved.Count == 0 ? Fail(run.Error!) : new ComfyGeneration(Report(workflow, seed, asSent, saved, negative, images.Count > 0, inputNote, parameters) + "\n" + run.Error, images);
            }

            for (int j = 0; j < run.Images.Count; j++)
            {
                var picture = run.Images[j];
                string extension = Path.GetExtension(picture.FileName) is { Length: > 0 } e ? e.ToLowerInvariant() : ".png";
                string stem = SafeName(workflow.Name) + "-" + thisSeed.ToString(CultureInfo.InvariantCulture) + (run.Images.Count > 1 ? "-" + (j + 1).ToString(CultureInfo.InvariantCulture) : "");
                var (relative, saveError) = Save(Settings.AppSettingsData.ComfyFolderName, stem, extension, picture.Bytes);
                if (relative is null)
                {
                    return saved.Count == 0 ? Fail(saveError!) : new ComfyGeneration(Report(workflow, seed, asSent, saved, negative, images.Count > 0, inputNote, parameters) + "\n" + saveError, images);
                }

                saved.Add(relative);
                // As a JPEG for the model (2026-10-03): a render is a painting, not a screenshot, and rides every request after.
                if (ImageFile.TryLoad(picture.Bytes, relative, out var attachment, out _, photo: true) && attachment is not null)
                {
                    images.Add(attachment with { Path = relative });
                }
            }
        }

        DiagnosticLog.Info(Category, $"Generated {saved.Count.ToString(CultureInfo.InvariantCulture)} picture(s) with {workflow.Name}, seed {seed.ToString(CultureInfo.InvariantCulture)}.");
        return new ComfyGeneration(Report(workflow, seed, asSent, saved, negative, images.Count > 0, inputNote, parameters), images);
    }

    private static string Report(ComfyWorkflow workflow, long seed, ComfyRequest request, IReadOnlyList<string> saved, string negative, bool attached, string? input, ComfyParameters? parameters)
    {
        var d = workflow.Defaults;
        int width = request.Width ?? d.Width;
        int height = request.Height ?? d.Height;
        // What the graph carries wins (a template may hardcode its steps, 2026-09-25); what was asked for fills the rest.
        // Denoise, the sampler and the scheduler are the graph's alone: a graph with none has none to report.
        var sent = parameters is null ? null : parameters with
        {
            Width = parameters.Width ?? width,
            Height = parameters.Height ?? height,
            Steps = parameters.Steps ?? request.Steps ?? d.Steps,
            Cfg = parameters.Cfg ?? request.Cfg ?? d.Cfg,
            Seed = parameters.Seed ?? seed,
        };
        // A prompt the workflow has no {{prompt}} for never reached the picture, so it is not reported as sent.
        return ComfyText.Generated(workflow.Name, seed, width, height, saved, workflow.TakesPrompt ? request.Prompt : "", negative, attached, input, sent);
    }

    private static ComfyGeneration Fail(string text) => new(text, []);

    private long NextSeed()
    {
        lock (_gate)
        {
            // ComfyUI's seeds are unsigned 64-bit; a positive 48-bit one is plenty and survives every JSON reader.
            return _random.NextInt64(1, 1L << 48);
        }
    }

    /// <summary>The first number out of its range, as the error; null when all fit. <paramref name="maxCount"/> is <see cref="MaxCountOf"/>'s.</summary>
    public static string? Check(ComfyRequest request, int maxCount)
    {
        ArgumentNullException.ThrowIfNull(request);
        string side = $"{MinSide.ToString(CultureInfo.InvariantCulture)} to {MaxSide.ToString(CultureInfo.InvariantCulture)}";
        if (request.Width is { } w && (w < MinSide || w > MaxSide)) return ComfyText.OutOfRange("width", N(w), side);
        if (request.Height is { } h && (h < MinSide || h > MaxSide)) return ComfyText.OutOfRange("height", N(h), side);
        if (request.Steps is { } s && (s < 1 || s > MaxSteps)) return ComfyText.OutOfRange("steps", N(s), "1 to " + N(MaxSteps));
        if (request.Cfg is { } c && (!double.IsFinite(c) || c < 0 || c > MaxCfg)) return ComfyText.OutOfRange("cfg", c.ToString(CultureInfo.InvariantCulture), "0 to " + MaxCfg.ToString(CultureInfo.InvariantCulture));
        if (request.Denoise is { } d && (!double.IsFinite(d) || d < 0 || d > 1)) return ComfyText.OutOfRange("denoise", d.ToString(CultureInfo.InvariantCulture), "0 to 1");
        if (request.Seed is { } seed && seed < 0) return ComfyText.OutOfRange("seed", seed.ToString(CultureInfo.InvariantCulture), "0 or more");
        if (request.Count < 1 || request.Count > maxCount) return ComfyText.OutOfRange("count", N(request.Count), "1 to " + N(maxCount));
        return null;

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The input picture's own bytes — never the model's downscale — and its file name, or the reason it cannot be used.
    /// A pasted picture's label (<c>[Image #N]</c>, later still on 2026-09-24) is <see cref="ReadPasted"/>'s, with where it lives.
    /// A full path in the profile's images folder (a saved output, a photo, a paste; 2026-10-09) is read there.
    /// </summary>
    private (byte[]? Bytes, string? FileName, string? Saved, string? Error) ReadInput(string path, bool userInput)
    {
        if (ComfyText.TryPastedLabel(path, out int number, out string? labelPath))
        {
            // A whole sent label names its file (2026-11-24, the last-7 review's #2): the paste store only when that paste is the same
            // file (this session, a picture attached from outside the sandbox kept working); else, after a restart or with the number now
            // another paste's, the label's own path, through the sandbox as any path is — the right picture or a plain refusal.
            // The source is only looked up, never saved (2026-11-24, review #5): a probe of a clipboard paste no longer writes it.
            if (labelPath is null || ((_pastedSource ?? _pasted)?.Invoke(number) is { Path: { Length: > 0 } own } && SameFile(own, labelPath)))
            {
                return ReadPasted(number);
            }

            path = labelPath;
        }

        var files = Llm.Tools.FileTool.For(_files, _images, path, _downloads);
        var outcome = files.Resolve(path, forWrite: false, out string full);
        if (outcome != FileOutcome.Ok && userInput && FavoriteOutside(path) is { } favorite)
        {
            full = favorite;   // the user's own /comfy imagine naming a favorite by its full path: read with the same checks below
        }
        else if (outcome != FileOutcome.Ok)
        {
            return (null, null, null, FileText.Error(outcome, files.Named(outcome, path), "read"));
        }

        try
        {
            if (!File.Exists(full))
            {
                return (null, null, null, ComfyText.BadInput(path, "no such file"));
            }

            if (!ImageFile.IsImagePath(full))
            {
                return (null, null, null, ComfyText.BadInput(path, "not a png, jpg, gif, webp or bmp file"));
            }

            if (new FileInfo(full).Length > ImageFile.MaxFileBytes)
            {
                return (null, null, null, ComfyText.BadInput(path, "over 20 MB"));
            }

            return (File.ReadAllBytes(full), Path.GetFileName(full), null, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, null, null, ComfyText.BadInput(path, ex.Message));
        }
    }

    // A typed full path the favorites store holds, made full; null otherwise (or when the check throws).
    private string? FavoriteOutside(string path)
    {
        try
        {
            if (IsFavorite is null || !Path.IsPathFullyQualified(path))
            {
                return null;
            }

            string full = Path.GetFullPath(path);
            return IsFavorite(full) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// A clipboard paste's file stem, stamped with the local time it was saved (later still on 2026-09-24, the user's call over
    /// <c>pasted-N</c>, whose N began again with every run): <c>pasted-20260924-153012</c>. The <c>pasted</c> folder's
    /// names since 2026-10-09. Pinned.
    /// </summary>
    public static string PastedStem(DateTimeOffset local) => PastedStem("pasted-", local);

    /// <summary>A saved picture's stem with its own <paramref name="prefix"/> (a phone's <c>phone-</c>, 2026-11-16): the same stamp.</summary>
    public static string PastedStem(string prefix, DateTimeOffset local) => prefix + local.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>
    /// A pasted picture as the input (later still on 2026-09-24): the paste's own bytes — a clipboard picture before the 2048
    /// downscale the model saw, a dropped file read again — uploaded under its file's name. Where it lives comes back so the result
    /// can name it: a dropped file's own path, or the file the screen saved a clipboard picture as (the <c>pasted</c> hook saves one
    /// not yet sent, 2026-10-09: the <c>.pasted</c> subfolder this wrote into until then went with the <c>pasted</c> folder). A
    /// clipboard picture with no file (the write refused, a host that saves none) is uploaded under a <see cref="PastedStem"/> name.
    /// </summary>
    private (byte[]? Bytes, string? FileName, string? Saved, string? Error) ReadPasted(int number)
    {
        if (_pasted?.Invoke(number) is not { } picture)
        {
            return (null, null, null, ComfyText.NoPastedPicture(number));
        }

        if (picture.Bytes.Length > ImageFile.MaxFileBytes)
        {
            return (null, null, null, ComfyText.BadInput(NeonSidekick.UI.PasteBlocks.ImageLabel(number), "over 20 MB"));
        }

        string name = picture.Path is { Length: > 0 } path ? Path.GetFileName(path)
            : picture.FileName is { Length: > 0 } own ? own
            : PastedStem(_time.GetLocalNow()) + ImageFile.ExtensionOf(picture.Bytes);
        return (picture.Bytes, name, picture.Path, null);
    }

    /// <summary>Whether two paths are the same file: full paths compared (a relative one taken against the working folder), case aside on Windows.</summary>
    private bool SameFile(string a, string b)
    {
        try
        {
            string Full(string p) => Path.IsPathFullyQualified(p) ? Path.GetFullPath(p) : Path.GetFullPath(p, _files.Root);
            return string.Equals(Full(a), Full(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>The output folder as a path under the images folder (the sandbox until 2026-10-09): the setting trimmed, <c>.</c> for empty.</summary>
    public static string OutputFolder(string? setting) => string.IsNullOrWhiteSpace(setting) ? "." : setting.Trim();

    /// <summary>Where the pictures are saved: the profile's images folder (2026-10-09), or the working directory when none was given.</summary>
    public WorkingDirectory Output => _images ?? _files;

    /// <summary>
    /// Writes the picture under a free name — <c>stem.png</c>, then <c>stem-2.png</c>, … — and returns its path as <see cref="Output"/>
    /// names it (the full path under the images folder), or the refusal.
    /// </summary>
    private (string? Relative, string? Error) Save(string? folder, string stem, string extension, byte[] bytes)
    {
        string dir = OutputFolder(folder);
        for (int n = 1; n < 1000; n++)
        {
            string name = stem + (n == 1 ? "" : "-" + n.ToString(CultureInfo.InvariantCulture)) + extension;
            var result = Output.WriteBytes(dir == "." ? name : Path.Combine(dir, name), bytes, overwrite: false);
            if (result.Outcome == FileOutcome.Ok)
            {
                return (result.Relative, null);
            }

            if (result.Outcome != FileOutcome.Exists)
            {
                return (null, FileText.Error(result.Outcome, result.Relative, "write", result.Detail));
            }
        }

        return (null, FileText.Error(FileOutcome.Exists, Path.Combine(dir, stem + extension), "write"));
    }

    /// <summary>A workflow name as a file name's stem: characters a file name cannot hold become <c>-</c>.</summary>
    public static string SafeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 || char.IsWhiteSpace(c) ? '-' : c).ToArray());
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}
