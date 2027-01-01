using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A gated file Hugging Face won't hand over (2026-12-31): the message is <see cref="HfText.GatedRefusal"/>'s sentence, which
/// <see cref="Llm.Assistant.Explain"/> shows alone. Not an <see cref="HttpRequestException"/>, so a parallel download stops at once
/// instead of trying it three times.
/// </summary>
public sealed class HfAccessException(string message) : InvalidOperationException(message);

/// <summary>
/// The embedded models' downloads with the user's Hugging Face access token, for the files that need it (2026-12-31, the user's pick: gated
/// models install once their terms are accepted). Every request goes out without the token first; a 401 or 403 from huggingface.co itself is
/// asked once more with it, and that file's later requests (its other parts, a resume) then carry it at once.
///
/// <para><b>Where the token goes.</b> Over https to exactly <see cref="HfHub.Host"/>, never to the server it redirects to: .NET drops the
/// <c>Authorization</c> header on every redirect (<c>HfTokenHandlerTests</c> holds it). It drops it on one within huggingface.co too (a renamed
/// repository), so the second try goes straight to the address that refused. In no log line, error or file.</para>
/// </summary>
internal sealed class HfTokenHandler(HttpClient http, Func<string?> token) : HttpMessageHandler
{
    // The files that needed the token this run: the address asked for, and the one that refused (another after a renamed repository's redirect).
    private readonly ConcurrentDictionary<string, Uri> _keyed = new(StringComparer.Ordinal);

    /// <summary>A client with no timeout of its own over <paramref name="http"/>, reading <paramref name="token"/> at each request that needs it.</summary>
    public static HttpClient Client(HttpClient http, Func<string?> token)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(token);
        return new HttpClient(new HfTokenHandler(http, token), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string asked = request.RequestUri!.AbsoluteUri;
        string? key = _keyed.TryGetValue(asked, out var direct) ? token() : null;
        var response = await SendOnceAsync(request, key is null ? request.RequestUri : direct!, key, cancellationToken).ConfigureAwait(false);
        if (key is null && Refused(response) && Address(response, request) is { } refused && IsHub(refused) && token() is { } saved)
        {
            DiagnosticLog.Info(HfHub.Category, $"{refused.AbsolutePath}: needs the access token; asking again with it");
            response.Dispose();
            key = saved;
            response = await SendOnceAsync(request, refused, key, cancellationToken).ConfigureAwait(false);
            if (!Refused(response))
            {
                _keyed[asked] = refused;
            }
        }

        if (Refused(response) && Address(response, request) is { } last && IsHub(last)
            && HfHub.RefusalOf(response, key is not null, api: false) is { } failure && HfText.GatedRefusal(failure, key is not null) is { } sentence)
        {
            response.Dispose();
            throw new HfAccessException(sentence);
        }

        return response;
    }

    private static bool Refused(HttpResponseMessage response) => response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    /// <summary>The address that answered: the last of the client's own redirects.</summary>
    private static Uri? Address(HttpResponseMessage response, HttpRequestMessage request) => response.RequestMessage?.RequestUri ?? request.RequestUri;

    /// <summary>huggingface.co itself over https, on its own port: the one place the token goes.</summary>
    internal static bool IsHub(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && string.Equals(url.Host, HfHub.Host, StringComparison.OrdinalIgnoreCase);

    // A message can only be sent once, and the outer client has already sent this one.
    private async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage request, Uri url, string? key, CancellationToken cancellationToken)
    {
        using var copy = new HttpRequestMessage(request.Method, url) { Version = request.Version, VersionPolicy = request.VersionPolicy };
        foreach (var header in request.Headers.NonValidated)
        {
            foreach (string value in header.Value)
            {
                copy.Headers.TryAddWithoutValidation(header.Key, value);
            }
        }

        if (key is not null && IsHub(url))
        {
            copy.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        return await http.SendAsync(copy, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            http.Dispose();
        }

        base.Dispose(disposing);
    }
}
