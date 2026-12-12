using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using SearXNG.Net;
using SearXNG.Net.Engines;

namespace NeonSidekick.Web;

/// <summary>
/// The built-in metasearch (<c>metasearch</c> under <see cref="SearchMethod"/>): the SearXNG.Net library asks Bing, Brave, DuckDuckGo,
/// Startpage and Wikipedia at once in this process, then merges and ranks what they say, with no SearXNG server to run. One instance
/// lives on <see cref="WebAccess"/>, unlike <see cref="SearxngSearch"/>'s one per call, because the library remembers which engines are
/// resting after a refusal; <see cref="For"/> carries a search's settings over it. Every request goes through the app's client (<see cref="HopClientHandler"/>), so
/// <see cref="LanPolicy"/> judges every connection, but stays out of its cookie jar (<see cref="WebHttp.NoCookiesKey"/>).
/// A search reaches several outside services instead of one. With a <c>Web › Metasearch Brave API key</c> (2026-11-07, the user's ask), the
/// <c>brave</c> row asks the Brave Search API (<see cref="BraveApiEngine"/>) instead of reading Brave's results page.
/// </summary>
public sealed class BuiltInMetaSearch
{
    /// <summary>The gap between two searches, as the DuckDuckGo scrape's was until it went (2026-11-07): a model can search in bursts, and these sites rate-limit.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// The most one answer may hold: real pages were at most about 313 KB, and an uncapped client would buffer up to 2 GB of whatever a site or a
    /// decompression bomb sends. It's this low because a hostile page's parse can't be canceled and grows much faster than its size (47 s at 1 MB,
    /// against 5.4 s at this size). Past it the engine fails and the others still answer.
    /// </summary>
    internal const long MaxResponseBytes = 512 * 1024;

    /// <summary>The engines by name: the setting's words and the menu's rows, in the order they're asked. A test holds it to the real engines'.</summary>
    public static readonly IReadOnlyList<string> EngineNames = ["bing", "brave", "duckduckgo", "startpage", "wikipedia"];

    /// <summary>The filter asked for until the setting says otherwise (2026-11-06, the user's call: off).</summary>
    public const string DefaultSafeSearch = "off";

    /// <summary>The setting's words in menu order.</summary>
    public static readonly string[] SafeSearchNames = [DefaultSafeSearch, "moderate", "strict"];

    /// <summary>The library's name for Brave over its API, which stands in for <c>brave</c> while a key is set. Not one of <see cref="EngineNames"/>: the menu has one Brave row.</summary>
    internal const string BraveApiName = "braveapi";

    /// <summary>Brave's name in <see cref="EngineNames"/>, the setting's word for both Braves (2026-11-16, the web-tools review's #39).</summary>
    private const string BraveName = "brave";

    /// <summary>An engine's name as the setting and the answers say it: <see cref="BraveApiName"/> reads as <see cref="BraveName"/>.</summary>
    private static string SettingName(string library) => library == BraveApiName ? BraveName : library;

    // The same language the other two engines ask for.
    private const string Locale = "en-US";
    private const string Category = "Web";

    private readonly MetaSearch _search;
    private readonly SearchPacer _pacer;
    private readonly IReadOnlyList<IEngine> _engines;

    /// <summary>
    /// The Brave Search API key of the search under way, read by <see cref="BraveApiEngine"/>. Async-local, not a field, so two searches under
    /// two profiles' keys (bots on their own profiles) each send their own: the engines run in the search's flow, so they see its value.
    /// </summary>
    private readonly AsyncLocal<string?> _braveApiKey = new();

    public BuiltInMetaSearch(HttpClient http, TimeProvider time)
        : this(engines: null, http, time)
    {
    }

    internal static IEngine[] RealEngines(TimeProvider time, Func<string?> braveApiKey) =>
    [
        new BingEngine(),
        new BraveEngine(),
        new BraveApiEngine(braveApiKey),
        new DuckDuckGoEngine(time),
        new StartpageEngine(time),

        // Wikimedia asks API clients to say who they are and how to reach them: the project's page, not a person's address.
        new WikipediaEngine { UserAgent = App.SidekickApp.UserAgent() + " (+" + App.AboutText.RepositoryUrl + ")" },
    ];

    /// <param name="engines">The engines to ask; null for <see cref="RealEngines"/>, reading this instance's key.</param>
    internal BuiltInMetaSearch(IEnumerable<IEngine>? engines, HttpClient http, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(time);
        _pacer = new SearchPacer(time, MinInterval);
        var client = new HttpClient(new HopClientHandler(http, keyHeaders: [BraveApiEngine.KeyHeader]), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxResponseBytes };
        var asked = (engines ?? RealEngines(time, CurrentBraveApiKey)).ToList();
        _engines = asked;
        _search = new MetaSearch(asked, client, new MetaSearchOptions(), time);
    }

    /// <summary>The key <see cref="BraveApiEngine"/> sends in this search, for an engine list a test passes in.</summary>
    internal string? CurrentBraveApiKey() => _braveApiKey.Value;

    /// <summary>The Brave Search API key under <paramref name="effective"/>, decrypted at use as <c>YouTubeDataApi.Key</c> does; null with none set.</summary>
    public static string? BraveKey(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return SettingsSecrets.Reveal(effective.WebMetasearchBraveApiKey) is { Length: > 0 } key && !string.IsNullOrWhiteSpace(key) ? key.Trim() : null;
    }

    /// <summary>
    /// The library's names to ask: for no saved list, every engine this instance has but the Brave it isn't using; for a list, its names with
    /// <c>brave</c> as <see cref="BraveApiName"/> while there's a key. Always a list, so the two Braves are never asked together.
    /// </summary>
    private IReadOnlySet<string> LibraryNames(IReadOnlyList<string>? saved, bool braveKey)
    {
        string unused = braveKey ? BraveName : BraveApiName;
        return saved is null
            ? _engines.Select(e => e.Name).Where(name => name != unused).ToHashSet(StringComparer.Ordinal)
            : EnginesOn(saved).Select(name => braveKey && name == BraveName ? BraveApiName : name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// A search under <paramref name="effective"/>'s <c>Web › Metasearch engines</c> and <c>Web › Metasearch safe search</c> (2026-11-06). Made per
    /// search, as the settings can change between two, over this one instance, so the pacing and the rests carry over.
    /// </summary>
    public ISearchEngine For(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var saved = effective.WebMetasearchEngines;
        foreach (string unknown in (saved ?? []).Where(s => !EngineNames.Contains(s?.Trim(), StringComparer.OrdinalIgnoreCase)))
        {
            DiagnosticLog.Warn(Category, $"{nameof(AppSettingsData.WebMetasearchEngines)} has '{unknown}', which is not one of {string.Join(", ", EngineNames)}. Skipping it.");
        }

        var key = BraveKey(effective);
        return new Configured(this, LibraryNames(saved, key is not null), ResolveSafeSearch(effective.WebMetasearchSafeSearch), key);
    }

    /// <summary>The engines a saved list turns on, in <see cref="EngineNames"/>' order: all of them for null, the known names in any case otherwise.</summary>
    public static IReadOnlyList<string> EnginesOn(IReadOnlyList<string>? saved) =>
        saved is null ? EngineNames : EngineNames.Where(name => saved.Any(s => string.Equals(s?.Trim(), name, StringComparison.OrdinalIgnoreCase))).ToList();

    /// <summary>The menu hint next to a safe-search word. Pinned.</summary>
    public static string DescribeSafeSearch(string name) => name switch
    {
        "off" => WebText.SafeSearchOffHint,
        "moderate" => WebText.SafeSearchModerateHint,
        "strict" => WebText.SafeSearchStrictHint,
        _ => "",
    };

    /// <summary>The saved word as the library's level: trimmed, in any case; anything else reads as off with a warning, as <see cref="SearchMethod.Resolve"/> does.</summary>
    private static SafeSearch ResolveSafeSearch(string? saved)
    {
        switch (saved?.Trim().ToLowerInvariant())
        {
            case "off": return SafeSearch.Off;
            case "moderate": return SafeSearch.Moderate;
            case "strict": return SafeSearch.Strict;
            default:
                DiagnosticLog.Warn(Category, $"{nameof(AppSettingsData.WebMetasearchSafeSearch)}='{saved}' is not one of {string.Join(", ", SafeSearchNames)}. Using {DefaultSafeSearch}.");
                return SafeSearch.Off;
        }
    }

    /// <summary>
    /// Whether one of <paramref name="engines"/> can filter by date (2026-11-15, the web-tools plan's §4, feature idea #25). Every one that can't sits a ranged search out, so with
    /// none the search is refused before any request, naming the engines that can.
    /// </summary>
    private bool CanFilter(IReadOnlySet<string> engines) => _engines.Any(e => engines.Contains(e.Name) && e.TimeRangeSupport);

    /// <summary>The setting's names of the engines that can filter by date, for the refusal.</summary>
    private IReadOnlyList<string> Filtering() =>
        [.. _engines.Where(e => e.TimeRangeSupport).Select(e => SettingName(e.Name)).Distinct(StringComparer.Ordinal)];

    private static TimeRange RangeOf(SearchSince since) => since switch
    {
        SearchSince.Day => TimeRange.Day,
        SearchSince.Week => TimeRange.Week,
        SearchSince.Month => TimeRange.Month,
        _ => TimeRange.Year,
    };

    /// <summary>One search's settings over the shared instance.</summary>
    private sealed class Configured(BuiltInMetaSearch core, IReadOnlySet<string> engines, SafeSearch safeSearch, string? braveApiKey) : ISearchEngine
    {
        public string Name => WebText.MetaSearchName;

        public Task<SearchOutcome> SearchAsync(string query, int max, FetchOptions options, CancellationToken cancellationToken, SearchSince? since = null) =>
            engines is { Count: 0 } ? Task.FromResult(SearchOutcome.Failed(WebText.MetaSearchNoEngines))
            : core.SearchAsync(query, max, options, engines, safeSearch, braveApiKey, since, cancellationToken);
    }

    private async Task<SearchOutcome> SearchAsync(string query, int max, FetchOptions options, IReadOnlySet<string> engines, SafeSearch safeSearch, string? braveApiKey, SearchSince? since, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);

        // Set in this method's flow, so it goes back when the method returns and reaches only this search's engines.
        _braveApiKey.Value = braveApiKey;

        // Every engine is on the internet (2026-11-06). Asking would make five DNS lookups to hear the same refusal five times, then leave
        // every engine resting for a moment after a switch back. The socket check stays the real enforcement.
        if (options.Reach == NetworkReach.LocalAreaNetwork)
        {
            DiagnosticLog.Info(Category, $"Metasearch \"{query}\": not asked under network mode lan.");
            return SearchOutcome.Failed(WebText.MetaSearchNeedsInternet);
        }

        // After the lan check (2026-11-16, the web-tools review's #102): under lan no engine could run, so asking to turn one on misleads.
        if (since is not null && !CanFilter(engines))
        {
            return SearchOutcome.Failed(WebText.MetaSearchNoTimeRange(Filtering()));
        }

        var asked = new EngineQuery(query.Trim(), SafeSearch: safeSearch, Locale: Locale, Engines: engines, TimeRange: since is { } recent ? RangeOf(recent) : null);
        if (_search.AnyAvailable(asked))
        {
            await _pacer.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        var response = await _search.SearchAsync(asked, cancellationToken).ConfigureAwait(false);
        // Each engine's message can carry the server's own words (an API's error, a parser's): fenced, the engine's name bare (2026-11-16,
        // the web-tools review's #123). The port is untouched.
        string failures = string.Join("; ", response.Failures.Select(f => f.Engine + ": " + Llm.Tools.UntrustedText.Quote(Llm.Tools.UntrustedText.OneLine(Llm.Tools.UntrustedText.Cut(f.Message)))));
        string logged = string.Join("; ", response.Failures.Select(f => f.Engine + ": " + f.Message));   // the log is the user's: bare

        // Info, not a warning (2026-11-06): warnings reach the transcript and headless output, and a slow or resting engine would print a
        // line on every search. A search this leaves empty tells the model why, below.
        if (failures.Length > 0)
        {
            DiagnosticLog.Info(Category, $"Metasearch \"{query}\": no answer from some engines. {logged}");
        }

        // The app's one rule for links, before anything is counted: a hit it couldn't show takes no slot, and only such hits are no results.
        var usable = response.Results
            .Select(r => (Hit: r, Link: Files.SafeText.WebLink(r.Url)))
            .Where(r => r.Link is not null)
            .ToList();
        if (response.Results.Count > usable.Count)
        {
            DiagnosticLog.Info(Category, $"Metasearch \"{query}\": left out {(response.Results.Count - usable.Count).ToString(CultureInfo.InvariantCulture)} hit(s) with no link the app would show.");
        }

        // Any failure with no results is an error (2026-11-06), even when another engine answered empty: "no results" would say the web
        // has nothing when most of the engines were never heard. Only when none answered and all refused would a retry be pointless.
        if (usable.Count == 0 && response.Failures.Count > 0)
        {
            bool refused = response.Timings.Count == 0 && response.Failures.All(f => IsRefusal(f.Kind == EngineFailureKind.Suspended ? f.RestCause : f.Kind));
            // A ranged search that left engines out says so even when the ones it asked failed or rest (2026-11-16, the web-tools review's
            // #99): the model drops since instead of retrying the same.
            string hint = SinceHintOf(since, response);
            return SearchOutcome.Failed(refused ? WebText.MetaSearchRefused(failures, hint) : WebText.SearchFailed(WebText.MetaSearchName, failures, hint));
        }

        var results = usable
            .Take(max)
            .Select(r => new SearchResult(HtmlToMarkdown.Collapse(r.Hit.Title), r.Link!.Target, HtmlToMarkdown.Collapse(r.Hit.Content)))
            .ToArray();
        DiagnosticLog.Info(Category, $"Metasearch \"{query}\": {results.Length.ToString(CultureInfo.InvariantCulture)} results.");

        // A ranged search names the engines that answered, so a thin result reads as thin (the others sat it out, response.Skipped).
        string scope = since is null ? "" : string.Join(", ", response.Timings.Select(t => SettingName(t.Engine)));
        return new SearchOutcome(results, "") { Scope = scope, SinceHint = SinceHintOf(since, response) };
    }

    // The hint a ranged search adds when its Skipped named an engine (2026-11-16, the web-tools review's #16, #26); empty otherwise.
    private static string SinceHintOf(SearchSince? since, MetaSearchResponse response) =>
        since is not null && response.Skipped.Count > 0 ? WebText.NoResultsSinceHint : "";

    private static bool IsRefusal(EngineFailureKind? kind) =>
        kind is EngineFailureKind.AccessDenied or EngineFailureKind.Captcha or EngineFailureKind.TooManyRequests;
}
