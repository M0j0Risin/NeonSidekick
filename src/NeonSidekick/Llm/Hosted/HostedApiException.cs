using System.Globalization;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// A hosted provider's failure the SDK never sees as one (2026-12-11, the hosted-providers plan's section 7): an <c>error</c> inside a 200 (a stream
/// chunk's, a whole reply's with no <c>choices</c>, or <c>choices[0].error</c>), an <c>error</c> finish, or a filtered reply with no text. Read where
/// the native APIs' exceptions are (<see cref="ModelErrorText"/>, <see cref="ContextOverflow"/>, <see cref="Assistant"/>'s too-big test).
/// </summary>
public sealed class HostedApiException : Exception
{
    public HostedApiException(string providerId, int status, string? errorType, string message)
        : base(Compose(status, errorType, message))
    {
        ProviderId = providerId;
        Status = status;
        ErrorType = errorType ?? "";
        Detail = message;
    }

    public HostedApiException()
    {
        ProviderId = "";
        ErrorType = "";
        Detail = "";
    }

    public HostedApiException(string message)
        : base(message)
    {
        ProviderId = "";
        ErrorType = "";
        Detail = message;
    }

    public HostedApiException(string message, Exception innerException)
        : base(message, innerException)
    {
        ProviderId = "";
        ErrorType = "";
        Detail = message;
    }

    /// <summary>The provider row's id (<c>openrouter</c>, <c>gemini</c>): a key line names only its tab.</summary>
    public string ProviderId { get; }

    /// <summary>The error's status (its <c>code</c>), or 0 when it gave none.</summary>
    public int Status { get; }

    /// <summary>OpenRouter's <c>metadata.error_type</c> or the error's own type (<c>rate_limit_exceeded</c>, <c>context_length_exceeded</c>…); empty for none.</summary>
    public string ErrorType { get; }

    /// <summary>The provider's own words, unwrapped (<c>metadata.raw</c>'s message where OpenRouter wrapped one).</summary>
    public string Detail { get; }

    /// <summary>
    /// Whether a retry may answer: a rate limit, an overloaded or unavailable provider, a timeout, a server error, a 408, 429, 500, 502 or 503; never a
    /// spent quota (2026-12-12 review #9: <c>insufficient_quota</c>, or the free tier's day, as <see cref="HostedRefusal"/> reads a refused request).
    /// </summary>
    public bool IsTransient =>
        !QuotaSpent
        && (ErrorType is "rate_limit_exceeded" or "provider_overloaded" or "provider_unavailable" or "timeout" or "server" or "server_error"
            || Status is 408 or 429 or 500 or 502 or 503);

    private bool QuotaSpent => ErrorType == "insufficient_quota" || Detail.Contains("free-models-per-day", StringComparison.OrdinalIgnoreCase);

    /// <summary><c>HTTP 429: …</c>, or the type and the words for one with no status. Pinned.</summary>
    public static string Compose(int status, string? errorType, string message)
    {
        string head = status > 0 ? "HTTP " + status.ToString(CultureInfo.InvariantCulture) : string.IsNullOrEmpty(errorType) ? "error" : errorType;
        return head + ": " + message;
    }
}
