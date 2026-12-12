using System.Collections.Concurrent;
using System.Net;
using NeonSidekick.Viewer;

namespace NeonSidekick.Web;

/// <summary>
/// Where the driven Browser window may load a page (2026-12-09, the twinkling-stream plan's Items #1 and #2): <c>Web › Browser network mode</c> held to
/// the model's page loads, as it is to <c>web_fetch</c>. The app's own pages — the Web UI, its sign-in links, staged PDFs — are refused before
/// anything else (a model driving the Web UI could approve its own asks). Under <c>both</c> everything else goes. A host spelled as this machine or
/// the LAN, or a literal address, is judged at once; a name is looked up (<see cref="AdmitAsync"/>, the same pre-check <c>web_fetch</c> makes) and
/// its answer kept <see cref="CacheFor"/>. A page on this machine or the LAN under <c>internet</c> is <see cref="NavigationVerdict.AskLocal"/>, not
/// refused (Item #2: the user is asked); the internet under <c>lan</c> stays refused.
/// <para>
/// Since 2026-12-11 (review #9): a <i>name</i> on the Web UI's port is looked up whatever the mode (<c>both</c> too) and refused as the app's own
/// page when it reaches this machine, and this machine's public address on that port is refused at once: the Web UI answers there too.
/// </para>
/// </summary>
public sealed class BrowserNavigationGate
{
    /// <summary>How long a looked-up host's verdict is kept.</summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    private readonly Func<NetworkReach> _reach;
    private readonly Func<string, NetworkReach, CancellationToken, Task<(FetchOutcome? Refused, IReadOnlyList<IPAddress>? Addresses)>> _preflight;
    private readonly Func<Uri, bool> _ownPage;
    private readonly Func<int> _webUiPort;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<(string Host, int Port, NetworkReach Reach), (NavigationVerdict Verdict, string? Why, long At)> _cache = new();

    /// <param name="reach">The live <c>Web › Browser network mode</c>.</param>
    /// <param name="preflight">
    /// The fetcher's judgement of a host under a reach (<see cref="WebFetcher.AdmitAsync"/>): the refusal, and the addresses it judged — none for a
    /// name that didn't resolve (2026-12-10, review #14: the refusal alone read a failed lookup as a good one).
    /// </param>
    /// <param name="ownPage">Whether an address is one of the app's own pages.</param>
    /// <param name="webUiPort">The Web UI's port (0: not serving): a name on it is looked up whatever the mode (review #9).</param>
    /// <param name="resolve">A name's addresses (the tests' seam); <see cref="Dns.GetHostAddressesAsync(string, CancellationToken)"/> by default.</param>
    public BrowserNavigationGate(Func<NetworkReach> reach, Func<string, NetworkReach, CancellationToken, Task<(FetchOutcome? Refused, IReadOnlyList<IPAddress>? Addresses)>> preflight,
        Func<Uri, bool> ownPage, Func<int> webUiPort, TimeProvider time, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
    {
        _reach = reach ?? throw new ArgumentNullException(nameof(reach));
        _preflight = preflight ?? throw new ArgumentNullException(nameof(preflight));
        _ownPage = ownPage ?? throw new ArgumentNullException(nameof(ownPage));
        _webUiPort = webUiPort ?? throw new ArgumentNullException(nameof(webUiPort));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _resolve = resolve ?? Dns.GetHostAddressesAsync;
    }

    /// <summary>The verdict without waiting: <see cref="NavigationVerdict.Check"/> for a name not yet looked up.</summary>
    public NavigationVerdict JudgeNow(Uri url) => Judge(url).Verdict;

    private (NavigationVerdict Verdict, string? Why) Judge(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (string.Equals(url.AbsoluteUri, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return (NavigationVerdict.Go, null);
        }

        if (url.Scheme is not ("http" or "https") || _ownPage(url))
        {
            return (NavigationVerdict.Refuse, RefusedWhy(url));
        }

        var reach = _reach();
        string host = url.Host;
        bool literal = IPAddress.TryParse(host.Trim('[', ']'), out var address);
        if (OnWebUiPort(url))
        {
            // The Web UI answers on every address of this machine (review #9): its public address refused at once, a name looked up whatever the
            // mode, before the both early Go.
            if (literal && OnLinkNetworks.IsOwn(address!))
            {
                return (NavigationVerdict.Refuse, BrowserControlText.OwnPage);
            }

            if (!literal)
            {
                return Kept(url, reach) ?? (NavigationVerdict.Check, null);
            }
        }

        if (reach == NetworkReach.Both)
        {
            return (NavigationVerdict.Go, null);
        }

        if (LanPolicy.IsPrivateHost(host))
        {
            return (reach == NetworkReach.Internet ? NavigationVerdict.AskLocal : NavigationVerdict.Go, null);
        }

        // A name spelled as the LAN's (a .local, a single label) is asked about under internet, as web_fetch refuses it; under lan it is looked up
        // like any name, and LanPolicy.Admit decides by where it resolves (2026-12-10, review #6: it was let through unresolved).
        if (LanPolicy.SpelledLan(host) && reach == NetworkReach.Internet)
        {
            return (NavigationVerdict.AskLocal, null);
        }

        if (literal)
        {
            // a public literal
            return reach == NetworkReach.LocalAreaNetwork ? (NavigationVerdict.Refuse, WebText.InternetRefused(host)) : (NavigationVerdict.Go, null);
        }

        return Kept(url, reach) ?? (NavigationVerdict.Check, null);
    }

    private bool OnWebUiPort(Uri url) => _webUiPort() is > 0 and var port && url.Port == port;

    // The cache's key: the host, and the port only on the Web UI's (a name's own-page verdict is that port's alone).
    private (string Host, int Port, NetworkReach Reach) CacheKey(Uri url, NetworkReach reach) => (url.Host.ToLowerInvariant(), OnWebUiPort(url) ? url.Port : 0, reach);

    private (NavigationVerdict Verdict, string? Why)? Kept(Uri url, NetworkReach reach) =>
        _cache.TryGetValue(CacheKey(url, reach), out var kept) && _time.GetElapsedTime(kept.At) < CacheFor ? (kept.Verdict, kept.Why) : null;

    /// <summary>
    /// The verdict, a name looked up first: <see cref="NavigationVerdict.Go"/>, <see cref="NavigationVerdict.Refuse"/> or
    /// <see cref="NavigationVerdict.AskLocal"/> (never <see cref="NavigationVerdict.Check"/>), and why a refusal refused.
    /// </summary>
    public async Task<(NavigationVerdict Verdict, string? Why)> AdmitAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        var now = Judge(url);
        if (now.Verdict != NavigationVerdict.Check)
        {
            return now;
        }

        var reach = _reach();
        if (OnWebUiPort(url))
        {
            // A name on the Web UI's port, looked up here (review #9: under both the fetcher answers with no addresses): one that reaches this
            // machine is the app's own page, kept as any verdict is.
            IPAddress[] found;
            try
            {
                found = await _resolve(url.Host, cancellationToken).ConfigureAwait(false);
            }
            catch (System.Net.Sockets.SocketException)
            {
                found = [];
            }

            if (found.Any(OnLinkNetworks.IsOwn))
            {
                _cache[CacheKey(url, reach)] = (NavigationVerdict.Refuse, BrowserControlText.OwnPage, _time.GetTimestamp());
                return (NavigationVerdict.Refuse, BrowserControlText.OwnPage);
            }

            if (reach == NetworkReach.Both)
            {
                _cache[CacheKey(url, reach)] = (NavigationVerdict.Go, null, _time.GetTimestamp());
                return (NavigationVerdict.Go, null);
            }
        }

        var (refused, addresses) = await _preflight(url.Host, reach, cancellationToken).ConfigureAwait(false);
        if (refused is null && addresses is { Count: 0 })
        {
            // A lookup that failed is no answer (review #14): refused under lan, asked about under internet, and never kept, so the next load asks
            // the resolver again.
            return reach == NetworkReach.LocalAreaNetwork
                ? (NavigationVerdict.Refuse, WebText.InternetRefused(url.Host))
                : (NavigationVerdict.AskLocal, null);
        }

        var verdict = refused switch
        {
            FetchOutcome.LanRefused => NavigationVerdict.AskLocal,   // a name that resolves into the LAN, under internet
            FetchOutcome.InternetRefused => NavigationVerdict.Refuse,
            _ => NavigationVerdict.Go,
        };
        string? why = verdict == NavigationVerdict.Refuse ? WebText.InternetRefused(url.Host) : null;
        _cache[CacheKey(url, reach)] = (verdict, why, _time.GetTimestamp());
        return (verdict, why);
    }

    /// <summary>Why <paramref name="url"/> is refused at once.</summary>
    private string RefusedWhy(Uri url) =>
        url.Scheme is not ("http" or "https") ? BrowserControlText.NotWeb(url.Scheme)
        : _ownPage(url) ? BrowserControlText.OwnPage
        : WebText.InternetRefused(url.Host);
}
