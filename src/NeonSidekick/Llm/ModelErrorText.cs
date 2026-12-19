using System.ClientModel;
using System.Globalization;
using System.Net.Http;
using System.Net.Sockets;

namespace NeonSidekick.Llm;

/// <summary>
/// A failed model request said in one line with what to do next (2026-10-04, the UI review: the transcript read
/// <c>Model error: ClientResultException: No connection could be made… -&gt; SocketException: No connection could be made…</c>,
/// twice over and with no way on). <see cref="Readable"/> knows the failures a user can act on — the server not reachable
/// (refused, a name that does not resolve, no answer), the key refused, no such model, the rate limit, the server's own
/// failure — and leaves every other to <see cref="Assistant.Explain"/>'s chain; the chain always goes to the log. Pure;
/// the words are pinned.
/// </summary>
public static class ModelErrorText
{
    /// <summary>What to do about a server that cannot be reached. Pinned.</summary>
    public const string UnreachableNextStep = "/server picks another; /settings › Client › Model › Server changes it.";

    /// <summary>
    /// What to do about a refused key, the Frontier tabs named from the table (2026-12-11, the hosted-providers plan): "Anthropic, OpenAI,
    /// Gemini or OpenRouter". Pinned.
    /// </summary>
    public static readonly string KeyNextStep = "/settings › Local › Endpoints › " + LlmServerText.ListName + " sets the server's key (/settings › Frontier › "
        + FrontierTabs() + " for theirs).";

    private static string FrontierTabs()
    {
        var tabs = new List<string> { "Anthropic", "OpenAI" };
        tabs.AddRange(Llm.Hosted.HostedProviders.All.Select(row => row.Title));
        return string.Join(", ", tabs.Take(tabs.Count - 1)) + " or " + tabs[^1];
    }

    /// <summary>What to do about a model the server does not have. Pinned.</summary>
    public const string ModelNextStep = "/model picks one the server lists.";

    /// <summary>The server could not be reached: <c>Could not reach the LLM server at 127.0.0.1:9 (connection refused).</c> Pinned.</summary>
    public static string Unreachable(string? where, string why) =>
        "Could not reach the LLM server" + (string.IsNullOrEmpty(where) ? "" : " at " + where) + " (" + why + "). " + UnreachableNextStep;

    /// <summary>
    /// The one line for <paramref name="ex"/>'s failure, or null when it is none of the kinds this knows (the caller keeps the
    /// chain then). Walks the inner exceptions (and an aggregate's first) for the socket error or the server's status.
    /// </summary>
    public static string? Readable(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        // A context overflow first (2026-11-09), on the whole chain: LM Studio's 500 would otherwise read as the server failing on its side,
        // and the two APIs' exceptions as nothing this knows.
        if (ContextOverflowMatch.From(ex) is { } overflow)
        {
            return TooLong(overflow);
        }

        string? where = null;
        foreach (var current in Assistant.ExceptionChain(ex))
        {
            if (current is HttpRequestException http)
            {
                where ??= Where(http.Message);
            }

            if (current is Llm.Hosted.HostedApiException hosted)
            {
                return HostedLine(hosted);
            }

            if (current is Llm.Gemini.GeminiApiException gemini)
            {
                return GeminiLine(gemini);
            }

            if (EndedEarly(current))
            {
                return Unreachable(where, "the connection was dropped");
            }

            if (current is SocketException socket)
            {
                return socket.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => Unreachable(where, "connection refused"),
                    SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => Unreachable(where, "the name did not resolve"),
                    SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable => Unreachable(where, "no answer"),
                    SocketError.ConnectionReset or SocketError.ConnectionAborted => Unreachable(where, "the connection was dropped"),
                    _ => null,
                };
            }

            if (current is ClientResultException { Status: > 0 } failed)
            {
                string detail = Assistant.ServerDetail(failed) ?? "HTTP " + failed.Status.ToString(CultureInfo.InvariantCulture);
                string body = failed.GetRawResponse()?.Content?.ToString() ?? "";
                if (failed.Status == 404 && Llm.Hosted.HostedText.DataPolicyTexts.Any(t => body.Contains(t, StringComparison.OrdinalIgnoreCase)))
                {
                    return Llm.Hosted.HostedText.PrivateNoProvider(detail);
                }

                if (failed.Status == 429 && FreeLimit(failed, body, detail) is { } limit)
                {
                    return limit;
                }

                return failed.Status switch
                {
                    401 or 403 => "The LLM server refused the key (" + detail + "). " + KeyNextStep,
                    402 => Llm.Hosted.HostedText.NoCredit(detail),
                    404 => "The LLM server has no such model or endpoint (" + detail + "). " + ModelNextStep,
                    429 => "The LLM server is limiting requests (" + detail + "); wait a moment and send again.",
                    >= 500 and < 600 => "The LLM server failed on its side (" + detail + "); send again, or " + UnreachableNextStep,
                    _ => null,
                };
            }
        }

        return null;
    }

    /// <summary>
    /// A hosted provider's own failure (2026-12-11, the hosted-providers plan's section 7): a refused key names only its tab, OpenRouter's 403 is
    /// moderation or the key's own limit (no key step), a 402 is not enough credit for this request, the rest by status.
    /// </summary>
    private static string HostedLine(Llm.Hosted.HostedApiException hosted)
    {
        var row = Llm.Hosted.HostedProviders.ById(hosted.ProviderId);
        string detail = hosted.Detail.Length > 0 ? hosted.Detail : "HTTP " + hosted.Status.ToString(CultureInfo.InvariantCulture);
        return hosted.Status switch
        {
            401 when row is not null => Llm.Hosted.HostedText.KeyRefused(row, detail),
            403 when row is { Wire: Llm.Hosted.HostedWire.Compatible } => Llm.Hosted.HostedText.Forbidden(row, detail),
            401 or 403 => "The LLM server refused the key (" + detail + "). " + KeyNextStep,
            402 => Llm.Hosted.HostedText.NoCredit(detail),
            429 => "The LLM server is limiting requests (" + detail + "); wait a moment and send again.",
            _ => Llm.Hosted.HostedText.Failed(row, detail),
        };
    }

    /// <summary>
    /// Gemini's own failure (2026-12-11, the hosted-providers plan's section 11): a bad key (a 400 <c>API_KEY_INVALID</c> as often as a 401) names
    /// its tab, a 403 the key's project, a model with no free quota, a spent quota, a busy model, a model the key can't use, a blocked reply, a
    /// refused schema; the rest in Google's words.
    /// </summary>
    private static string GeminiLine(Llm.Gemini.GeminiApiException gemini)
    {
        string detail = gemini.Detail.Length > 0 ? gemini.Detail : Llm.Gemini.GeminiChatClient.Status(gemini);
        if (gemini.KeyRefused)
        {
            return Llm.Gemini.GeminiApiText.KeyRefused(detail);
        }

        if (gemini.NoFreeQuota)
        {
            return Llm.Gemini.GeminiApiText.NoFreeQuota;
        }

        if (gemini.Blocked)
        {
            return Llm.Gemini.GeminiApiText.Blocked(gemini.ErrorType);
        }

        if (gemini.ErrorType == "quota_exceeded")
        {
            return Llm.Gemini.GeminiApiText.QuotaSpent(detail);
        }

        if (gemini.Status == 400 && detail.Contains("schema", StringComparison.OrdinalIgnoreCase))
        {
            return Llm.Gemini.GeminiApiText.SchemaRefused(detail);
        }

        return gemini.Status switch
        {
            402 => Llm.Hosted.HostedText.NoCredit(detail),
            403 => Llm.Gemini.GeminiApiText.Forbidden(detail),
            404 => Llm.Gemini.GeminiApiText.NoModel(detail),
            429 => "The LLM server is limiting requests (" + detail + "); wait a moment and send again.",
            >= 500 and < 600 => Llm.Gemini.GeminiApiText.Busy(detail),
            _ => Llm.Hosted.HostedText.Failed(Llm.Hosted.HostedProviders.Gemini, detail),
        };
    }

    /// <summary>OpenRouter's free-model limits and a provider's shared pool, read from a 429's body; null for any other 429.</summary>
    private static string? FreeLimit(ClientResultException failed, string body, string detail)
    {
        var response = failed.GetRawResponse();
        string? reset = null, remaining = null, date = null;
        response?.Headers.TryGetValue("X-RateLimit-Reset", out reset);
        response?.Headers.TryGetValue("X-RateLimit-Remaining", out remaining);
        response?.Headers.TryGetValue("Date", out date);
        var refusal = Llm.Hosted.HostedRefusal.Parse(429, body, reset, remaining);
        var now = DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : DateTimeOffset.UtcNow;
        if (refusal.FreeDayAt(now))
        {
            return Llm.Hosted.HostedText.FreeDay(refusal.Reset);
        }

        if (refusal.FreeMinute)
        {
            return Llm.Hosted.HostedText.FreeMinute(refusal.Reset is { } r && r > now ? r - now : null);
        }

        return refusal.SharedPool ? "The LLM server is limiting requests (" + detail + ")." + Llm.Hosted.HostedText.SharedPool : null;
    }

    /// <summary>
    /// Whether <paramref name="ex"/> is a server failure that may pass on its own (2026-11-17, the gap-audit-reliability plan: a gap review's
    /// or an audit's pass is sent once more after one): the connection refused, reset, aborted, timed out or unreachable; HTTP 429 or 5xx
    /// (the OpenAI SDK's, and the two hand-written clients' by status or, mid-stream with status 0, by their error kind); a stream cut short,
    /// or a response the server ended early.
    /// Never a context overflow (checked first, as <see cref="Readable"/> does: LM Studio sends it as a 500), the request timeout (another
    /// wait of it could be an hour, and a one-slot server would still be busy with the request the client gave up on), a spent quota, a
    /// name that does not resolve, or a refused key. Pure.
    /// </summary>
    public static bool IsTransient(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        if (ContextOverflowMatch.From(ex) is not null || Assistant.LooksLikeRequestTimeout(ex))
        {
            return false;
        }

        foreach (var current in Assistant.ExceptionChain(ex))
        {
            if (EndedEarly(current))
            {
                return true;
            }

            switch (current)
            {
                case SocketException socket:
                    return socket.SocketErrorCode is SocketError.ConnectionRefused or SocketError.ConnectionReset or SocketError.ConnectionAborted
                        or SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable;
                case ClientResultException { Status: > 0 } failed:
                    return TransientStatus(failed.Status, failed.Message + " " + Assistant.ServerDetail(failed));
                case NeonSidekick.Llm.OpenAIPlatform.OpenAIApiException openAi:
                    return openAi.Status > 0
                        ? TransientStatus(openAi.Status, openAi.ErrorType + " " + openAi.Message)
                        : openAi.ErrorType is "server_error" or "rate_limit_exceeded";
                case NeonSidekick.Llm.Anthropic.AnthropicApiException anthropic:
                    return anthropic.Status > 0
                        ? TransientStatus(anthropic.Status, anthropic.ErrorType)
                        : anthropic.ErrorType is "overloaded_error" or "api_error" or "rate_limit_error";
                case NeonSidekick.Llm.Hosted.HostedApiException hosted:
                    return hosted.IsTransient;
                case NeonSidekick.Llm.Gemini.GeminiApiException gemini:
                    return gemini.IsTransient;
                case IOException io when io.Message is NeonSidekick.Llm.OpenAIPlatform.OpenAIApiChatClient.StreamCutMessage
                    or NeonSidekick.Llm.Anthropic.AnthropicChatClient.StreamCutMessage or NeonSidekick.Llm.Hosted.HostedRepairStream.StreamCutMessage
                    or NeonSidekick.Llm.Gemini.GeminiApiText.StreamCut:
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The server closed the connection mid-response (2026-11-17, the hand check of the gap-audit-reliability plan: a server going away
    /// mid-stream reached the OpenAI SDK as <c>HttpIOException: The response ended prematurely. (ResponseEnded)</c>, no socket error inside,
    /// so a review pass that lost its server was never retried, and the line read as the raw chain).
    /// </summary>
    private static bool EndedEarly(Exception ex) =>
        ex is HttpIOException { HttpRequestError: HttpRequestError.ResponseEnded } or HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded };

    // 429 and 5xx, but never a spent quota (the OpenAI API's insufficient_quota, as OpenAIApiChatClient.IsRetryable reads it; OpenRouter's free
    // tier's day since 2026-12-12, review #9).
    private static bool TransientStatus(int status, string text) =>
        (status == 429 && !text.Contains("insufficient_quota", StringComparison.Ordinal) && !text.Contains("free-models-per-day", StringComparison.OrdinalIgnoreCase))
        || status is >= 500 and < 600;

    /// <summary>
    /// What to do about a request too long for the window (2026-11-10, review P3-8/P9-4): <c>/compact</c>, the tool compact mode, and the
    /// window, which a lower <c>Model › Context length</c> makes the guard act within while the server's own is set on the server. Pinned.
    /// </summary>
    public const string TooLongNextStep = "/compact shrinks the conversation; Model › Compact mid-turn (compact or prune) shrinks a long reply's tool results; " + WindowNextStep;

    /// <summary>
    /// <see cref="TooLongNextStep"/> under the tool compact modes that shrink (compact, prune), whose retry just failed, so turning one on
    /// is no advice (2026-11-10, review P3-8). Pinned.
    /// </summary>
    public const string TooLongShrinkingNextStep = "/compact shrinks the conversation; " + WindowNextStep;

    /// <summary>The window's half of the advice (2026-11-10, review P9-4). Pinned.</summary>
    public const string WindowNextStep = "a lower Model › Context length makes the guard act sooner, and the server's own window is set on the server (Embedded context size for the embedded model).";

    /// <summary>The way on when the user's message alone is past the window (2026-11-10, review P11-2/P24-2). Pinned.</summary>
    public const string MessageNextStep = "Your message and its attachments alone are past the window: send it in parts, or attach less.";

    /// <summary>The too-long message's tail while a favorites set is pinned (2026-11-29, S4): the pin is part of what's always sent.</summary>
    public static string UnpinNextStep(string pinned) => $"A pinned set rides every request too: /favorites unpin ({pinned}).";

    /// <summary>The way on when the fixed part (the instructions and the tool list) alone is past the window (2026-11-10, review P3-1). Pinned.</summary>
    public const string FixedNextStep = "The instructions and tool list alone are past the window: turn off tool families in /tools, or use a larger window on the server.";

    /// <summary>
    /// A request the server refused as too long for the window, which the turn loop could not recover from (2026-11-09):
    /// <c>The request was too long for the model's context window (41,200 of 32,768 tokens). …</c>, the figures when both were parsed
    /// (<see cref="ContextOverflow.Figures"/>, the reply counted in), the reply asked for when it is what blocked the retry
    /// (<see cref="ContextOverflow.ReplyBlocks"/>), and the way on: by <paramref name="reason"/> when the turn ended without a shrink
    /// (2026-11-10), else by <paramref name="mode"/>.
    /// </summary>
    public static string TooLong(ContextOverflow overflow, ToolCompactMode? mode = null, TooLongReason reason = TooLongReason.None)
    {
        ArgumentNullException.ThrowIfNull(overflow);
        string reply = overflow is { Output: { } output } && overflow.ReplyBlocks(null)
            ? string.Create(CultureInfo.InvariantCulture, $"; the request asks for {output:N0} tokens of reply")
            : "";
        string next = reason switch
        {
            TooLongReason.Message => MessageNextStep,
            TooLongReason.Fixed => FixedNextStep,
            _ => mode is ToolCompactMode.Compact or ToolCompactMode.Prune ? TooLongShrinkingNextStep : TooLongNextStep,
        };
        return "The request was too long for the model's context window" + overflow.Figures + reply + ". " + next;
    }

    /// <summary>The <c>host:port</c> an <see cref="HttpRequestException"/>'s message ends with in parentheses, or null.</summary>
    private static string? Where(string message)
    {
        int open = message.LastIndexOf('(');
        if (open < 0 || !message.EndsWith(')'))
        {
            return null;
        }

        string inside = message[(open + 1)..^1];
        return inside.Length > 0 && inside.Length <= 255 && inside.Contains(':', StringComparison.Ordinal) && !inside.Contains(' ', StringComparison.Ordinal) ? inside : null;
    }
}

/// <summary>
/// Why a too-long turn ended without a shrink (2026-11-10, review P11-2/P24-2/P3-1), for <see cref="ModelErrorText.TooLong"/>'s way on:
/// none (the shrink ran and didn't fit, or no shrink applies), the user's message alone past the window, or the fixed part alone past it.
/// </summary>
public enum TooLongReason
{
    None,
    Message,
    Fixed,
}
