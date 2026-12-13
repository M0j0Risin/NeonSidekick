using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Anthropic;

namespace NeonSidekick.Llm.Gemini;

/// <summary>
/// The Interactions API's server-sent events as <see cref="ChatResponseUpdate"/>s (2026-12-11, the hosted-providers plan's section 11; shapes read
/// live the same day): <c>interaction.created</c>, <c>step.start</c>, <c>step.delta</c> (<c>text</c>, <c>thought_summary</c> with its text in
/// <c>delta.content</c>, <c>thought_signature</c>, <c>arguments_delta</c>), <c>step.stop</c>, <c>interaction.completed</c> and <c>error</c>, each
/// named by <c>event_type</c> in its data and steps by <c>index</c>. Text and the thought summary stream as they come; a thought closes with an
/// empty <see cref="TextReasoningContent"/> carrying its signature behind <see cref="GeminiRequest.ThoughtPrefix"/>; a call comes whole at its
/// <c>step.stop</c>, a <see cref="StreamProgress"/> mark as it starts. <c>completed</c> is a stop, <c>requires_action</c> tool calls,
/// <c>incomplete</c> and <c>requires_continuation</c> length; <c>failed</c>, <c>cancelled</c>, an <c>error</c> event or an unknown status a
/// <see cref="GeminiApiException"/>. Unknown events and delta types (media, built-in tools) are skipped.
/// </summary>
public sealed class GeminiStream
{
    private const string Category = "Llm";

    private readonly string _modelId;
    private readonly IReadOnlyDictionary<string, string> _toolNames;
    private readonly Dictionary<int, StepBlock> _blocks = [];
    private string? _id;
    private string? _model;
    private UsageDetails? _usage;

    /// <param name="modelId">The model asked for.</param>
    /// <param name="toolNames">Wire name → the tool's own, for a name <see cref="AnthropicRequest.ToolName"/> changed.</param>
    public GeminiStream(string modelId, IReadOnlyDictionary<string, string> toolNames)
    {
        _modelId = modelId ?? throw new ArgumentNullException(nameof(modelId));
        _toolNames = toolNames ?? throw new ArgumentNullException(nameof(toolNames));
    }

    /// <summary>Whether <c>interaction.completed</c> arrived: a stream that ends without it was cut.</summary>
    public bool Stopped { get; private set; }

    /// <summary>Whether anything was handed on: a failure after it is never resent.</summary>
    public bool Started { get; private set; }

    private sealed class StepBlock
    {
        public string Type = "";
        public string? Id;
        public string? Name;
        public JsonElement? WholeArguments;
        public readonly StringBuilder Arguments = new();
        public bool ArgumentDelta;
        public string? Signature;
        public bool Thought;
    }

    /// <summary>The updates for one event; <paramref name="data"/> is its JSON. A failure throws <see cref="GeminiApiException"/>.</summary>
    public IEnumerable<ChatResponseUpdate> Handle(string? eventName, string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var updates = new List<ChatResponseUpdate>(1);
        if (data == "[DONE]")
        {
            return updates;
        }

        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        switch (Str(root, "event_type") ?? eventName ?? "")
        {
            case "interaction.created":
                if (root.TryGetProperty("interaction"u8, out var created) && created.ValueKind == JsonValueKind.Object)
                {
                    _id = Str(created, "id") ?? _id;
                    _model = Str(created, "model") ?? _model;
                }

                break;

            case "step.start":
                Start((int)(Number(root, "index") ?? 0), root.TryGetProperty("step"u8, out var step) ? step : default, updates);
                break;

            case "step.delta":
                if (root.TryGetProperty("delta"u8, out var delta) && delta.ValueKind == JsonValueKind.Object)
                {
                    Delta(BlockAt((int)(Number(root, "index") ?? 0)), delta, updates);
                }

                break;

            case "step.stop":
                Stop((int)(Number(root, "index") ?? 0), updates);
                break;

            case "interaction.completed":
                Finish(root.TryGetProperty("interaction"u8, out var done) && done.ValueKind == JsonValueKind.Object ? done : root, updates);
                break;

            case "error":
                throw Error(root.TryGetProperty("error"u8, out var error) ? error : root, 0, data);
        }

        Started |= updates.Count > 0;
        return updates;
    }

    private StepBlock BlockAt(int index)
    {
        if (!_blocks.TryGetValue(index, out var block))
        {
            block = new StepBlock();
            _blocks[index] = block;
        }

        return block;
    }

    private void Start(int index, JsonElement step, List<ChatResponseUpdate> updates)
    {
        var block = BlockAt(index);
        if (step.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        block.Type = Str(step, "type") ?? "";
        switch (block.Type)
        {
            case "function_call":
                block.Id = Str(step, "id");
                block.Name = Str(step, "name");
                block.Signature = Signature(step) ?? block.Signature;
                if (step.TryGetProperty("arguments"u8, out var arguments) && arguments.ValueKind is JsonValueKind.Object or JsonValueKind.String)
                {
                    block.WholeArguments = arguments.Clone();
                }

                updates.Add(StreamProgress.Mark(Update([])));
                break;
            case "thought":
                block.Thought = true;
                block.Signature = Signature(step) ?? block.Signature;
                if (SummaryText(step) is { Length: > 0 } summary)
                {
                    updates.Add(Update([new TextReasoningContent(summary)]));
                }
                else
                {
                    updates.Add(StreamProgress.Mark(Update([])));
                }

                break;
            case "model_output":
                if (OutputText(step) is { Length: > 0 } text)
                {
                    updates.Add(Update([new TextContent(text)]));
                }

                break;
        }
    }

    private static void Delta(StepBlock block, JsonElement delta, List<ChatResponseUpdate> updates, Func<List<AIContent>, ChatResponseUpdate> make)
    {
        switch (Str(delta, "type"))
        {
            case "text":
                if (Str(delta, "text") is { Length: > 0 } text)
                {
                    updates.Add(make([new TextContent(text)]));
                }

                break;
            case "thought_summary":
                if (delta.TryGetProperty("content"u8, out var content) && ItemText(content) is { Length: > 0 } summary)
                {
                    updates.Add(make([new TextReasoningContent(summary)]));
                }

                break;
            case "thought_signature":
                block.Signature = Signature(delta) ?? block.Signature;
                block.Thought |= block.Type is "" or "thought";
                break;
            case "arguments_delta":
                block.ArgumentDelta = true;
                if (delta.TryGetProperty("arguments"u8, out var arguments) || delta.TryGetProperty("partial_arguments"u8, out arguments))
                {
                    if (arguments.ValueKind == JsonValueKind.String)
                    {
                        block.Arguments.Append(arguments.GetString());
                    }
                    else if (arguments.ValueKind == JsonValueKind.Object)
                    {
                        block.WholeArguments = arguments.Clone();
                        block.ArgumentDelta = false;
                    }
                }

                break;
        }
    }

    private void Delta(StepBlock block, JsonElement delta, List<ChatResponseUpdate> updates) => Delta(block, delta, updates, Update);

    private void Stop(int index, List<ChatResponseUpdate> updates)
    {
        if (!_blocks.Remove(index, out var block))
        {
            return;
        }

        if (block.Type == "function_call")
        {
            string wire = block.Name ?? "";
            string name = _toolNames.TryGetValue(wire, out var original) ? original : wire;
            string input = block.ArgumentDelta ? block.Arguments.ToString()
                : block.WholeArguments is { ValueKind: JsonValueKind.String } s ? s.GetString() ?? ""
                : block.WholeArguments?.GetRawText() ?? "";
            var call = AnthropicStream.Call(block.Id ?? "", name, input);
            call.AdditionalProperties ??= [];
            if (block.Signature is { Length: > 0 } own)
            {
                call.AdditionalProperties[GeminiRequest.CallSignatureKey] = own;
            }

            call.AdditionalProperties[GeminiRequest.ReceivedKey] = true;   // made by Gemini: sent back as a call even with thinking off
            updates.Add(Update([call]));
            return;
        }

        if (block.Thought && block.Signature is { Length: > 0 } signature)
        {
            updates.Add(Update([new TextReasoningContent("") { ProtectedData = GeminiRequest.ThoughtPrefix + signature }]));
        }
    }

    private void Finish(JsonElement interaction, List<ChatResponseUpdate> updates)
    {
        Stopped = true;
        _model = Str(interaction, "model") ?? _model;
        _id = Str(interaction, "id") ?? _id;
        if (interaction.TryGetProperty("usage"u8, out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            _usage = Usage(usage);
        }

        string status = Str(interaction, "status") ?? "completed";
        ChatFinishReason reason;
        switch (status)
        {
            case "completed":
                reason = ChatFinishReason.Stop;
                break;
            case "requires_action":
                reason = ChatFinishReason.ToolCalls;
                break;
            case "incomplete" or "requires_continuation":
                DiagnosticLog.Warn(Category, GeminiApiText.Incomplete(_model ?? _modelId, status));
                reason = ChatFinishReason.Length;
                break;
            default:
                var error = interaction.TryGetProperty("error"u8, out var cause) ? cause : interaction;
                throw Error(error, 0, status);
        }

        // A block still open at the end (2026-12-12 review #4: a function_call with no step.stop before interaction.completed) is stopped here, in
        // index order, so its call is never dropped.
        foreach (int open in _blocks.Keys.Order().ToList())
        {
            Stop(open, updates);
        }

        var update = Update([]);
        update.FinishReason = reason;
        if (_usage is { } details)
        {
            update.Contents.Add(new UsageContent(details));
        }

        updates.Add(update);
    }

    /// <summary>
    /// The usage (live 2026-12-11: 17 + 23 + 671 = 711): thinking is outside <c>total_output_tokens</c> and the app's output counts it, so output is
    /// the two together when the total says so; cached tokens are inside the input, as the app counts them.
    /// </summary>
    internal static UsageDetails Usage(JsonElement usage)
    {
        long input = Number(usage, "total_input_tokens") ?? 0;
        long output = Number(usage, "total_output_tokens") ?? 0;
        long thought = Number(usage, "total_thought_tokens") ?? 0;
        long tools = Number(usage, "total_tool_use_tokens") ?? 0;
        long? total = Number(usage, "total_tokens");
        if (total is { } sum && sum >= input + output + thought + tools && thought > 0)
        {
            output += thought;
        }

        return new UsageDetails
        {
            InputTokenCount = input,
            OutputTokenCount = output,
            TotalTokenCount = total ?? input + output,
            CachedInputTokenCount = Number(usage, "total_cached_tokens") ?? 0,
            ReasoningTokenCount = thought,
        };
    }

    /// <summary>
    /// An error object as a <see cref="GeminiApiException"/>: its <c>code</c> a word (a URI's last segment) or a number, its <c>status</c> otherwise;
    /// <paramref name="fallback"/> when it has no words.
    /// <para>
    /// Since 2026-12-13 (review #8) its <c>details</c> are read as Google documents them (<c>google.rpc</c>): a <c>QuotaFailure</c> violation whose
    /// <c>quotaId</c> names a day (<c>GenerateRequestsPerDayPerProjectPerModel-FreeTier</c>) makes it <c>quota_exceeded</c>, a spent quota never
    /// retried; a <c>RetryInfo</c>'s <c>retryDelay</c> (<c>"41s"</c>) is kept as <see cref="GeminiApiException.RetryDelay"/>.
    /// </para>
    /// </summary>
    internal static GeminiApiException Error(JsonElement error, int status, string fallback)
    {
        if (error.ValueKind != JsonValueKind.Object)
        {
            return new GeminiApiException(status, "error", fallback);
        }

        string? code = Str(error, "code");
        if (code is not null && code.LastIndexOf('/') is var slash && slash >= 0)
        {
            code = code[(slash + 1)..];
        }

        int number = Number(error, "code") is { } n ? (int)n : status;
        string type = code ?? Str(error, "status") ?? "error";
        TimeSpan? retry = null;
        if (error.TryGetProperty("details"u8, out var details) && details.ValueKind == JsonValueKind.Array)
        {
            foreach (var detail in details.EnumerateArray())
            {
                if (Str(detail, "retryDelay") is { } delay && RetryDelayOf(delay) is { } wait)
                {
                    retry = wait;
                }

                if (detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("violations"u8, out var violations) && violations.ValueKind == JsonValueKind.Array
                    && violations.EnumerateArray().Any(v => Str(v, "quotaId") is { } quota && quota.Contains("PerDay", StringComparison.Ordinal)))
                {
                    type = "quota_exceeded";
                }
            }
        }

        return new GeminiApiException(number, type, Str(error, "message") ?? fallback) { RetryDelay = retry };
    }

    /// <summary>A <c>google.rpc.RetryInfo</c> wait: seconds with an <c>s</c>, decimals allowed (<c>"41s"</c>, <c>"0.5s"</c>); null for any other text.</summary>
    internal static TimeSpan? RetryDelayOf(string text) =>
        text.EndsWith('s') && double.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
            && seconds >= 0 && seconds < 86_400 * 7
            ? TimeSpan.FromSeconds(seconds)
            : null;

    private static string? Signature(JsonElement element) =>
        Str(element, "signature") is { Length: > 0 } signature ? signature : null;

    private static string? SummaryText(JsonElement step) =>
        step.TryGetProperty("summary"u8, out var summary) ? ItemText(summary) : null;

    private static string? OutputText(JsonElement step) =>
        step.TryGetProperty("content"u8, out var content) ? ItemText(content) : null;

    /// <summary>The text of a content item or a list of them; pictures and other kinds skipped.</summary>
    private static string? ItemText(JsonElement content)
    {
        switch (content.ValueKind)
        {
            case JsonValueKind.String:
                return content.GetString();
            case JsonValueKind.Object:
                return Str(content, "type") is null or "text" ? Str(content, "text") : null;
            case JsonValueKind.Array:
                var text = new StringBuilder();
                foreach (var item in content.EnumerateArray())
                {
                    text.Append(ItemText(item));
                }

                return text.ToString();
            default:
                return null;
        }
    }

    private ChatResponseUpdate Update(List<AIContent> contents) => new(ChatRole.Assistant, contents)
    {
        MessageId = _id,
        ResponseId = _id,
        ModelId = _model ?? _modelId,
    };

    private static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) ? number : null;
}

/// <summary>
/// A Gemini API request that failed (2026-12-11): the HTTP status (0 for a failure the stream reported), the error's kind (its <c>code</c>'s word, or
/// <c>status</c>: <c>PERMISSION_DENIED</c>, <c>RESOURCE_EXHAUSTED</c>…) and its message, as the other native clients' exceptions.
/// </summary>
public sealed class GeminiApiException : Exception
{
    public GeminiApiException(int status, string errorType, string message)
        : base(Compose(status, errorType, message))
    {
        Status = status;
        ErrorType = errorType;
        Detail = message;
    }

    public GeminiApiException()
    {
        ErrorType = "";
        Detail = "";
    }

    public GeminiApiException(string message)
        : base(message)
    {
        ErrorType = "";
        Detail = message;
    }

    public GeminiApiException(string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorType = "";
        Detail = message;
    }

    /// <summary>The HTTP status, or 0 for a failure the stream reported.</summary>
    public int Status { get; }

    /// <summary>The error's kind: a word (<c>too_many_requests</c>, <c>invalid_request</c>) or a status (<c>INVALID_ARGUMENT</c>).</summary>
    public string ErrorType { get; }

    /// <summary>Google's own words.</summary>
    public string Detail { get; }

    /// <summary>The wait the error's <c>RetryInfo</c> asks for (2026-12-13, review #8), or null; the send loop's one retry takes it when no header gave one.</summary>
    public TimeSpan? RetryDelay { get; init; }

    /// <summary>A bad key: Google's 400 <c>API_KEY_INVALID</c> ("API key not valid"), a 401, or <c>authentication</c>.</summary>
    public bool KeyRefused =>
        Status == 401 || ErrorType is "authentication" or "API_KEY_INVALID" || Detail.Contains("API key not valid", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a later try may answer: 429 and 5xx, and the stream's busy kinds; never a spent day's quota (<c>quota_exceeded</c>), a model with no free
    /// quota ("limit: 0"), a key or a request Google refused.
    /// </summary>
    public bool IsTransient =>
        !NoFreeQuota && ErrorType != "quota_exceeded"
        && (Status is 429 or 500 or 502 or 503 or 504
            || ErrorType is "rate_limit_exceeded" or "too_many_requests" or "api_error" or "service_unavailable" or "gateway_timeout" or "deadline_exceeded"
                or "malformed_function_call" or "malformed_tool_call" or "UNAVAILABLE" or "RESOURCE_EXHAUSTED" or "INTERNAL");

    /// <summary>A model with no free quota: "limit: 0" on the free tier.</summary>
    public bool NoFreeQuota => Detail.Contains("limit: 0", StringComparison.Ordinal) && Detail.Contains("free", StringComparison.OrdinalIgnoreCase);

    /// <summary>Google blocked the reply (safety and the other blocked codes).</summary>
    public bool Blocked => ErrorType is "safety" or "jailbreak" or "recitation" or "language" or "prohibited_content" or "spii" or "blocklist" or "content_blocked";

    /// <summary><c>HTTP 429: …</c>, or the kind and the words for a stream's failure. Pinned.</summary>
    public static string Compose(int status, string errorType, string message) =>
        (status > 0 ? "HTTP " + status.ToString(CultureInfo.InvariantCulture) : errorType) + ": " + message;
}
