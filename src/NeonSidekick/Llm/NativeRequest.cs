using NeonSidekick.Diagnostics;

namespace NeonSidekick.Llm;

/// <summary>
/// One short request to a server's native endpoint, the transport both connect-side probes share
/// (<see cref="ContextLengthProbe"/>, and <see cref="ServerSamplingProbe"/> since 2026-09-28): a per-call ceiling
/// linked to the caller's token, a POST when there is a body, the key as a Bearer header when there is one, and the
/// body's text on a 2xx. Anything else — a status, a timeout, a refused connection — is null and one Debug line.
/// A cancel by the caller is null too, never thrown. <see cref="ReadAsync"/> (2026-12-07, review #31) keeps the status and the Hub's
/// <c>X-Error-Message</c> beside the text, so a caller can tell a refused key from a missing file or a timeout.
/// </summary>
internal static class NativeRequest
{
    /// <summary>One read's answer: the body on a 2xx, the status when a response came, and its <c>X-Error-Message</c>.</summary>
    internal sealed record NativeReply(string? Text, int? Status, string? ErrorMessage);

    public static async Task<string?> TextAsync(HttpClient http, Uri url, string? apiKey, TimeSpan timeout, string category, CancellationToken cancellationToken, string? body = null) =>
        (await ReadAsync(http, url, apiKey, timeout, category, cancellationToken, body).ConfigureAwait(false)).Text;

    public static async Task<NativeReply> ReadAsync(HttpClient http, Uri url, string? apiKey, TimeSpan timeout, string category, CancellationToken cancellationToken, string? body = null)
    {
        try
        {
            // A per-call ceiling on a probe, not the turn budget (the linked-CTS rule is about the turn path).
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(timeout);

            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, url);
            if (body is not null)
            {
                request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            }

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey.Trim());
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, budget.Token).ConfigureAwait(false);
            int status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                DiagnosticLog.Debug(category, $"{url.AbsolutePath}: {status}.");
                return new NativeReply(null, status, HuggingFace.HfHub.HeaderOf(response, "X-Error-Message"));
            }

            return new NativeReply(await response.Content.ReadAsStringAsync(budget.Token).ConfigureAwait(false), status, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new NativeReply(null, null, null);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Debug(category, $"{url.AbsolutePath}: {ex.Message}");
            return new NativeReply(null, null, null);
        }
    }
}
