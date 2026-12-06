using System.Net;

namespace NeonSidekick.Web;

/// <summary>
/// Hands a library's or a hub's requests to the app's client. That client follows no redirects, because <see cref="WebFetcher"/> judges each
/// hop, but some callers rely on them (Wikipedia's API sends a title on to its article's; Hugging Face sends a file read to its CDN). So this
/// follows them, with each hop a new request through the same client. It only follows to https, sends a cookie and key
/// (<see cref="CredentialHeaders"/>) to that site alone, and leaves a redirect that would resend a form for the caller to report. The app's
/// client only reads the headers, so a body is buffered once, under the outer client's cap. Moved out of <see cref="BuiltInMetaSearch"/>
/// (2026-12-05) for <c>/hf</c>'s <c>HfHub</c>, which shares it.
/// </summary>
/// <param name="http">The app's client, which judges every connection.</param>
/// <param name="allowHop">Which redirect targets may be followed; null for any https host (the metasearch's case). Any other target ends the
/// chain with the redirect response itself.</param>
/// <param name="keyHeaders">A caller's own key headers, left behind like <see cref="CredentialHeaders"/> (the metasearch's Brave key); the
/// handler names none itself, so the SearXNG library stays reached through its adapter alone.</param>
internal sealed class HopClientHandler(HttpClient http, Func<Uri, bool>? allowHop = null, IReadOnlyCollection<string>? keyHeaders = null) : HttpMessageHandler
{
    internal const int MaxRedirects = 3;

    /// <summary>The headers a hop to another site always leaves behind: a cookie and a bearer key (the Brave Search API's key since 2026-11-07, through <c>keyHeaders</c>).</summary>
    internal static readonly IReadOnlySet<string> CredentialHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Cookie", "Authorization" };

    private readonly HashSet<string> _left = new(CredentialHeaders.Concat(keyHeaders ?? []), StringComparer.OrdinalIgnoreCase);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // A message can only be sent once, and the library's HttpClient has already sent this one.
        var current = Copy(request, request.Method, request.RequestUri!, request.Content, keepCredentials: true);
        for (int hop = 0; ; hop++)
        {
            var response = await http.SendAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);   // the outer client reads the body, under its cap
            if (hop == MaxRedirects || RedirectTarget(current, response) is not { } target || (allowHop is not null && !allowHop(target)))
            {
                response.RequestMessage ??= current;
                return response;
            }

            response.Dispose();
            current = Copy(current, HttpMethod.Get, target, content: null, keepCredentials: SameOrigin(current.RequestUri!, target));
        }
    }

    /// <summary>Where to go next as a GET, or null to hand the response to the caller.</summary>
    private static Uri? RedirectTarget(HttpRequestMessage request, HttpResponseMessage response)
    {
        if (response.Headers.Location is not { } location)
        {
            return null;
        }

        // These two keep the method, and only a GET is safe to repeat at an address the caller didn't choose.
        bool followable = response.StatusCode switch
        {
            HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther => true,
            HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect => request.Method == HttpMethod.Get,
            _ => false,
        };
        var target = new Uri(request.RequestUri!, location);
        return followable && target.Scheme == Uri.UriSchemeHttps ? target : null;
    }

    private static bool SameOrigin(Uri a, Uri b) =>
        a.Scheme == b.Scheme && a.Port == b.Port && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A fresh request for the next hop: the headers carried (so a <c>Range</c> survives), out of the cookie jar, and with the request's
    /// <see cref="WebHttp.RawBodyKey"/> carried over (2026-12-05, for <c>/hf</c>'s ranged GGUF read, whose bytes come from the CDN hop).
    /// </summary>
    private HttpRequestMessage Copy(HttpRequestMessage request, HttpMethod method, Uri url, HttpContent? content, bool keepCredentials)
    {
        var copy = new HttpRequestMessage(method, url)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy,
            Content = content,
        };
        copy.Options.Set(WebHttp.NoCookiesKey, true);
        if (request.Options.TryGetValue(WebHttp.RawBodyKey, out bool raw) && raw)
        {
            copy.Options.Set(WebHttp.RawBodyKey, true);
        }

        foreach (var header in request.Headers.NonValidated)
        {
            if (keepCredentials || !_left.Contains(header.Key))
            {
                foreach (var value in header.Value)
                {
                    copy.Headers.TryAddWithoutValidation(header.Key, value);
                }
            }
        }

        return copy;
    }
}
