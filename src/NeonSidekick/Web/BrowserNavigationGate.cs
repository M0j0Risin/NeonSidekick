using System.Collections.Concurrent;
using System.Net;
using NeonSidekick.Viewer;

namespace NeonSidekick.Web;

/// <summary>
/// Where the driven Browser window may load a page (2026-12-09, the twinkling-stream plan's Items #1 and #2): <c>Web browser network mode</c> held to
/// the model's page loads, as it is to <c>web_fetch</c>. The app's own pages — the Web UI, its sign-in links, staged PDFs — are refused before
/// anything else (a model driving the Web UI could approve its own asks). Under <c>both</c> everything else goes. A host spelled as this machine or
/// the LAN, or a literal address, is judged at once; a name is looked up (<see cref="AdmitAsync"/>, the same pre-check <c>web_fetch</c> makes) and
/// its answer kept <see cref="CacheFor"/>. A page on this machine or the LAN under <c>internet</c> is <see cref="NavigationVerdict.AskLocal"/>, not
/// refused (Item #2: the user is asked); the internet under <c>lan</c> stays refused.
/// </summary>
public sealed class BrowserNavigationGate
{
    /// <summary>How long a looked-up host's verdict is kept.</summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    private readonly Func<NetworkReach> _reach;
    private readonly Func<string, NetworkReach, CancellationToken, Task<(FetchOutcome? Refused, IReadOnlyList<IPAddress>? Addresses)>> _preflight;
    private readonly Func<Uri, bool> _ownPage;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<(string Host, NetworkReach Reach), (NavigationVerdict Verdict, long At)> _cache = new();

    /// <param name="reach">The live <c>Web browser network mode</c>.</param>
    /// <param name="preflight">
    /// The fetcher's judgement of a host under a reach (<see cref="WebFetcher.AdmitAsync"/>): the refusal, and the addresses it judged — none for a
    /// name that didn't resolve (2026-12-10, review #14: the refusal alone read a failed lookup as a good one).
    /// </param>
    /// <param name="ownPage">Whether an address is one of the app's own pages.</param>
    public BrowserNavigationGate(Func<NetworkReach> reach, Func<string, NetworkReach, CancellationToken, Task<(FetchOutcome? Refused, IReadOnlyList<IPAddress>? Addresses)>> preflight,
        Func<Uri, bool> ownPage, TimeProvider time)
    {
        _reach = reach ?? throw new ArgumentNullException(nameof(reach));
        _preflight = preflight ?? throw new ArgumentNullException(nameof(preflight));
        _ownPage = ownPage ?? throw new ArgumentNullException(nameof(ownPage));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>The verdict without waiting: <see cref="NavigationVerdict.Check"/> for a name not yet looked up.</summary>
    public NavigationVerdict JudgeNow(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (string.Equals(url.AbsoluteUri, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return NavigationVerdict.Go;
        }

        if (url.Scheme is not ("http" or "https") || _ownPage(url))
        {
            return NavigationVerdict.Refuse;
        }

        var reach = _reach();
        if (reach == NetworkReach.Both)
        {
            return NavigationVerdict.Go;
        }

        string host = url.Host;
        if (LanPolicy.IsPrivateHost(host))
        {
            return reach == NetworkReach.Internet ? NavigationVerdict.AskLocal : NavigationVerdict.Go;
        }

        // A name spelled as the LAN's (a .local, a single label) is asked about under internet, as web_fetch refuses it; under lan it is looked up
        // like any name, and LanPolicy.Admit decides by where it resolves (2026-12-10, review #6: it was let through unresolved).
        if (LanPolicy.SpelledLan(host) && reach == NetworkReach.Internet)
        {
            return NavigationVerdict.AskLocal;
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out _))
        {
            return reach == NetworkReach.LocalAreaNetwork ? NavigationVerdict.Refuse : NavigationVerdict.Go;   // a public literal
        }

        return _cache.TryGetValue((host.ToLowerInvariant(), reach), out var kept) && _time.GetElapsedTime(kept.At) < CacheFor ? kept.Verdict : NavigationVerdict.Check;
    }

    /// <summary>
    /// The verdict, a name looked up first: <see cref="NavigationVerdict.Go"/>, <see cref="NavigationVerdict.Refuse"/> or
    /// <see cref="NavigationVerdict.AskLocal"/> (never <see cref="NavigationVerdict.Check"/>), and why a refusal refused.
    /// </summary>
    public async Task<(NavigationVerdict Verdict, string? Why)> AdmitAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        var now = JudgeNow(url);
        if (now != NavigationVerdict.Check)
        {
            return (now, now == NavigationVerdict.Refuse ? RefusedWhy(url) : null);
        }

        var reach = _reach();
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
        _cache[(url.Host.ToLowerInvariant(), reach)] = (verdict, _time.GetTimestamp());
        return (verdict, verdict == NavigationVerdict.Refuse ? WebText.InternetRefused(url.Host) : null);
    }

    /// <summary>Why <paramref name="url"/> is refused at once.</summary>
    private string RefusedWhy(Uri url) =>
        url.Scheme is not ("http" or "https") ? BrowserControlText.NotWeb(url.Scheme)
        : _ownPage(url) ? BrowserControlText.OwnPage
        : WebText.InternetRefused(url.Host);
}
