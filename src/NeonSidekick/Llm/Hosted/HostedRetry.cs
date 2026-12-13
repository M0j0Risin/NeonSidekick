using System.ClientModel.Primitives;
using System.Globalization;
using System.Text.Json;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// What a hosted provider's refusal says about trying again (2026-12-11, the hosted-providers plan's section 7): its type and words, OpenRouter's
/// free-model limit (<c>metadata.limit_source</c>, the message's <c>free-models-per-min</c> or <c>-per-day</c>, the reset in
/// <c>metadata.headers</c> or the response's <c>X-RateLimit-Reset</c>, ms since the epoch; each may be missing) and a provider's shared pool.
/// </summary>
public sealed record HostedRefusal(int Status, string? Type, string Message, string? LimitSource, DateTimeOffset? Reset, int? Remaining)
{
    /// <summary>OpenRouter's own per-minute free-model limit: transient.</summary>
    public bool FreeMinute => !FreeDay && (LimitSource == "openrouter_free_tier_per_minute" || Message.Contains("free-models-per-min", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// OpenRouter's daily free-model limit: a spent quota, never retried. Its source or message says day; else no requests left with a reset more
    /// than two minutes after the response's <paramref name="now"/>.
    /// </summary>
    public bool FreeDayAt(DateTimeOffset now) =>
        FreeDay || (Remaining == 0 && Reset is { } reset && reset - now > TimeSpan.FromMinutes(2));

    private bool FreeDay => (LimitSource?.Contains("day", StringComparison.OrdinalIgnoreCase) == true && LimitSource.StartsWith("openrouter_free", StringComparison.Ordinal))
        || Message.Contains("free-models-per-day", StringComparison.OrdinalIgnoreCase);

    /// <summary>A provider's shared pool ran dry (<c>upstream_provider_shared_pool</c>): transient; another model or a provider key of your own avoids it.</summary>
    public bool SharedPool => LimitSource == "upstream_provider_shared_pool";

    /// <summary>A spent account: <c>insufficient_quota</c>, never retried.</summary>
    public bool QuotaSpent => Type == "insufficient_quota";

    /// <summary>OpenRouter's in-flight budget (a 402 with <c>in_flight_budget_exhausted</c>): transient, retried once.</summary>
    public bool InFlightBudget => Status == 402 && Type == "in_flight_budget_exhausted";

    /// <summary>The refusal in <paramref name="body"/> with the response's own reset and remaining headers as fallbacks.</summary>
    public static HostedRefusal Parse(int status, string body, string? resetHeader, string? remainingHeader)
    {
        string? type = null, message = null, source = null;
        DateTimeOffset? reset = Epoch(resetHeader);
        int? remaining = int.TryParse(remainingHeader, NumberStyles.Integer, CultureInfo.InvariantCulture, out int left) ? left : null;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error"u8, out var error) && error.ValueKind == JsonValueKind.Object)
            {
                message = Str(error, "message");
                type = Str(error, "type") ?? Str(error, "code");
                if (error.TryGetProperty("metadata"u8, out var metadata) && metadata.ValueKind == JsonValueKind.Object)
                {
                    type = Str(metadata, "error_type") ?? type;
                    source = Str(metadata, "limit_source");
                    if (Str(metadata, "raw") is { } raw && HostedErrors.Unwrap(raw) is { } inner)
                    {
                        message = inner.Message ?? message;
                        type ??= inner.Type;
                    }

                    if (metadata.TryGetProperty("headers"u8, out var headers) && headers.ValueKind == JsonValueKind.Object)
                    {
                        reset = Epoch(Str(headers, "X-RateLimit-Reset")) ?? reset;
                        remaining = int.TryParse(Str(headers, "X-RateLimit-Remaining"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : remaining;
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return new HostedRefusal(status, type, message ?? "", source, reset, remaining);
    }

    // Through UnixTime (2026-12-13, review #10): a reset past DateTimeOffset's range threw out of the parse and ModelErrorText.FreeLimit.
    private static DateTimeOffset? Epoch(string? ms) =>
        long.TryParse(ms, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? Platform.UnixTime.FromMilliseconds(value) : null;

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        } : null;
}

/// <summary>
/// One retry for a hosted provider's 429, 500, 502 and 503 before anything streamed (2026-12-11, the hosted-providers plan's section 7), in the
/// compatible client's <c>maxRetries: 0</c> slot: <c>AnthropicChatClient</c>'s delay rule over the header's value (or the free limit's reset),
/// capped at <see cref="Anthropic.AnthropicChatClient.MaxRetryDelay"/>, waited on the client's clock, each retry logged naming the status and the
/// wait. An error's body is buffered to read its type; an exception is never retried. Never: any other 402, <c>insufficient_quota</c>, and
/// OpenRouter's free-model limit when it is the day's or resets past the cap. OpenRouter's in-flight 402 is retried once.
/// </summary>
public sealed class HostedRetry : ClientRetryPolicy
{
    private const string Category = "Llm";
    private readonly HostedProvider _row;
    private readonly TimeProvider _time;

    public HostedRetry(HostedProvider row, TimeProvider? time = null)
        : base(maxRetries: 1)
    {
        _row = row ?? throw new ArgumentNullException(nameof(row));
        _time = time ?? TimeProvider.System;
    }

    protected override bool ShouldRetry(PipelineMessage message, Exception? exception) =>
        ShouldRetryAsync(message, exception).AsTask().GetAwaiter().GetResult();

    protected override async ValueTask<bool> ShouldRetryAsync(PipelineMessage message, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (exception is not null || message.Response is not { } response || response.Status is not (402 or 429 or 500 or 502 or 503))
        {
            return false;
        }

        // One retry a request: the base class's count is skipped by this override, so the message carries its own mark.
        if (message.TryGetProperty(typeof(HostedRetry), out object? tried) && tried is true)
        {
            return false;
        }

        await response.BufferContentAsync(message.CancellationToken).ConfigureAwait(false);
        string body = response.Content.ToString();
        response.Headers.TryGetValue("X-RateLimit-Reset", out string? resetHeader);
        response.Headers.TryGetValue("X-RateLimit-Remaining", out string? remainingHeader);
        var refusal = HostedRefusal.Parse(response.Status, body, resetHeader, remainingHeader);
        var now = Date(response) ?? _time.GetUtcNow();
        var delay = Delay(response, refusal, now);
        bool retry = Decide(refusal, now, delay);
        if (retry)
        {
            message.SetProperty(typeof(HostedRetry), true);
            var wait = delay ?? Anthropic.AnthropicChatClient.MaxRetryDelay;
            // The wait rides on its own message (2026-12-12 review #13): one policy serves every request of the client, so a field could hand one
            // request another's wait.
            message.SetProperty(typeof(DelayKey), wait);
            DiagnosticLog.Warn(Category, HostedText.Retrying(_row, response.Status, wait));
        }

        return retry;
    }

    /// <summary>Whether <paramref name="refusal"/> is worth the one retry, <paramref name="delay"/> null when it would wait past the cap.</summary>
    internal static bool Decide(HostedRefusal refusal, DateTimeOffset now, TimeSpan? delay)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        if (refusal.Status == 402)
        {
            return refusal.InFlightBudget;
        }

        if (refusal.QuotaSpent || refusal.FreeDayAt(now))
        {
            return false;
        }

        if (refusal.FreeMinute && delay is null)
        {
            return false;   // resets past the cap
        }

        return true;
    }

    /// <summary>The wait: <c>Retry-After</c>, else the free limit's reset, capped; null when the free limit resets past the cap; the default 2 s with neither.</summary>
    internal static TimeSpan? Delay(PipelineResponse response, HostedRefusal refusal, DateTimeOffset now)
    {
        var cap = Anthropic.AnthropicChatClient.MaxRetryDelay;
        if (response.Headers.TryGetValue("Retry-After", out string? after) && after is not null)
        {
            // NaN, Infinity or 1e30 never throw out of the retry (2026-12-13, review #14): a non-finite value falls through to the date and the default.
            if (double.TryParse(after, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && Platform.UnixTime.Seconds(seconds) is { } told)
            {
                return told > cap ? (refusal.FreeMinute ? null : cap) : told;
            }

            if (DateTimeOffset.TryParse(after, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
            {
                var wait = date - now;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > cap ? (refusal.FreeMinute ? null : cap) : wait;
            }
        }

        if (refusal.FreeMinute && refusal.Reset is { } reset)
        {
            var wait = reset - now;
            return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > cap ? null : wait;
        }

        return Anthropic.AnthropicChatClient.DefaultRetryDelay;
    }

    private static DateTimeOffset? Date(PipelineResponse response) =>
        response.Headers.TryGetValue("Date", out string? date) && DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    protected override TimeSpan GetNextDelay(PipelineMessage message, int tryCount) =>
        message is not null && message.TryGetProperty(typeof(DelayKey), out object? value) && value is TimeSpan wait ? wait : Anthropic.AnthropicChatClient.DefaultRetryDelay;

    // The key a message's wait is kept under: a type of its own, never TimeSpan (another policy could use it) or HostedRetry (the one-retry mark's).
    private sealed class DelayKey;

    protected override async Task WaitAsync(TimeSpan time, CancellationToken cancellationToken)
    {
        if (time > TimeSpan.Zero)
        {
            await Task.Delay(time, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    protected override void Wait(TimeSpan time, CancellationToken cancellationToken) =>
        WaitAsync(time, cancellationToken).GetAwaiter().GetResult();
}
