using System.Net.Http.Headers;

namespace NeonSidekick.Llm.Gemini;

/// <summary>
/// Gemini's own API (2026-12-11, the hosted-providers plan's section 11): its address and headers. The key goes in <c>x-goog-api-key</c>, never
/// <c>?key=</c>, and no redirect is followed (.NET keeps a custom header on a redirect to another host).
/// </summary>
public static class GeminiApi
{
    /// <summary>The <c>Api-Revision</c> Google's REST examples send.</summary>
    public const string ApiRevision = "2026-05-20";

    /// <summary>Whether <paramref name="url"/> is Gemini's own API.</summary>
    public static bool IsGeminiApi(Uri? url) => Hosted.HostedProviders.For(url) is { Wire: Hosted.HostedWire.Gemini };

    /// <summary><c>{base}/interactions</c>, the base as normalized (<c>/v1</c>, or <c>/v1beta</c> as typed).</summary>
    public static Uri InteractionsUrl(Uri v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        return new Uri(v1.AbsoluteUri.TrimEnd('/') + "/interactions");
    }

    /// <summary>The key and revision headers on <paramref name="request"/>.</summary>
    public static void AddHeaders(HttpRequestMessage request, string? key)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.IsNullOrWhiteSpace(key))
        {
            request.Headers.TryAddWithoutValidation("x-goog-api-key", key.Trim());
        }

        request.Headers.TryAddWithoutValidation("Api-Revision", ApiRevision);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
    }
}
