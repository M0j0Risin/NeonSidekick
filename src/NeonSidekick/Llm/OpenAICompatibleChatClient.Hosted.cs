using System.Buffers;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Hosted;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace NeonSidekick.Llm;

// ── The hosted wire (2026-12-11, the hosted-providers plan's sections 6 to 9): OpenRouter over this client ──────────────

public sealed partial class OpenAICompatibleChatClient
{
    /// <summary>The hosted provider's wire, or null for every other server.</summary>
    private readonly HostedShape? _hosted;

    /// <summary>The clock the hosted wire's waits run on.</summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// The prefix of OpenRouter's reasoning details kept on a reply (<see cref="TextReasoningContent.ProtectedData"/>): then the model id, a line
    /// break, and the details' JSON array. Not any other wire's: Claude's, OpenAI's and Gemini's request writers skip it. Pinned.
    /// </summary>
    public const string DetailsPrefix = "openrouter-details:";

    /// <summary>Set once a request naming <c>reasoning_content</c> was refused: DeepSeek's resend goes at effort <c>none</c> from then on.</summary>
    private bool _reasoningContentRefused;

    /// <summary>Set once a request naming thinking or a signature was refused: OpenRouter's details go back no more.</summary>
    private bool _detailsRefused;

    private HostedReplay Replay => _hosted!.Row.Wire == HostedWire.Compatible
        && (Endpoint.ModelId.StartsWith("deepseek/", StringComparison.Ordinal) || Endpoint.ModelId.StartsWith("~deepseek/", StringComparison.Ordinal))
            ? HostedReplay.ReasoningContentAllTurns
            : HostedReplay.OpenRouterDetails;

    /// <summary>
    /// The model's thinking goes back on every turn (DeepSeek's models), not the turn in flight only (2026-12-11): the answer
    /// <c>Assistant.ThinkingSent</c> reads for this wire.
    /// </summary>
    public bool SendsThinkingEveryTurn => _hosted is not null && Replay == HostedReplay.ReasoningContentAllTurns;

    private async IAsyncEnumerable<ChatResponseUpdate> HostedStreamingAsync(IEnumerable<ChatMessage> messages, ChatOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var list = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        var (tools, back) = HostedMessages.WireTools(options?.Tools);
        for (int attempt = 0; ; attempt++)
        {
            var thinking = new StringBuilder();
            var details = new List<JsonElement>();
            bool marked = false, yielded = false;
            var stream = _wrapped.GetStreamingResponseAsync(HostedMessagesFor(list), HostedOptions(options, tools), cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    ChatResponseUpdate? update = null;
                    Exception? failure = null;
                    try
                    {
                        if (await stream.MoveNextAsync().ConfigureAwait(false))
                        {
                            update = stream.Current;
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        failure = ex;
                    }

                    if (failure is not null)
                    {
                        if (!yielded && attempt == 0 && await ResendAsync(failure, cancellationToken).ConfigureAwait(false))
                        {
                            break;
                        }

                        ExceptionDispatchInfo.Capture(failure).Throw();
                    }

                    if (update is null)
                    {
                        yield break;
                    }

                    MapNamesBack(update, back);
                    FillReasoningField(update);
                    bool shown = ReadDetails(update, details, thinking);
                    foreach (var content in update.Contents)
                    {
                        if (content is TextReasoningContent reasoning)
                        {
                            thinking.Append(reasoning.Text);
                        }
                    }

                    if (!shown && !marked && details.Count > 0 && update.Contents.Count == 0)
                    {
                        marked = true;
                        yielded = true;
                        yield return StreamProgress.Mark(new ChatResponseUpdate { Role = ChatRole.Assistant, MessageId = update.MessageId, ResponseId = update.ResponseId });
                    }

                    foreach (var content in update.Contents)
                    {
                        if (content is UsageContent usage)
                        {
                            FillCost(usage);
                            await FillReasoningEstimateAsync(usage.Details, thinking, cancellationToken).ConfigureAwait(false);
                        }
                    }

                    if (update.FinishReason is not null && details.Count > 0 && Replay == HostedReplay.OpenRouterDetails)
                    {
                        // Yielded once, before the finish, so it rides the same message through coalescing and clones.
                        yielded = true;
                        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent("") { ProtectedData = DetailsFor(details) }])
                        {
                            MessageId = update.MessageId,
                            ResponseId = update.ResponseId,
                            ModelId = update.ModelId,
                        };
                        details.Clear();
                    }

                    yielded = true;
                    yield return update;
                }
            }
            finally
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task<ChatResponse> HostedResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        var list = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        var (tools, back) = HostedMessages.WireTools(options?.Tools);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var response = await _wrapped.GetResponseAsync(HostedMessagesFor(list), HostedOptions(options, tools), cancellationToken).ConfigureAwait(false);
                foreach (var message in response.Messages)
                {
                    for (int i = 0; i < message.Contents.Count; i++)
                    {
                        if (message.Contents[i] is FunctionCallContent call && back.TryGetValue(call.Name, out string? own))
                        {
                            message.Contents[i] = new FunctionCallContent(call.CallId, own, call.Arguments) { RawRepresentation = call.RawRepresentation, AdditionalProperties = call.AdditionalProperties };
                        }
                    }
                }

                if (response.Usage is { } usage)
                {
                    FillCost(new UsageContent(usage) { RawRepresentation = (response.RawRepresentation as ChatCompletion)?.Usage });
                }

                return response;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && attempt == 0)
            {
                if (!await ResendAsync(ex, cancellationToken).ConfigureAwait(false))
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="failure"/>, before anything streamed, is worth the one resend, and what changes for it: a <c>none</c> a mandatory
    /// model refuses goes again at its lowest level; DeepSeek's 400 naming <c>reasoning_content</c> goes again at <c>none</c>; a 400 naming thinking or
    /// a signature goes again with no details; an error the stream carried first (every provider failed) waits the default delay when transient. Each
    /// is logged; never the same body twice, never an overflow.
    /// </summary>
    private async Task<bool> ResendAsync(Exception failure, CancellationToken cancellationToken)
    {
        string text = failure is ClientResultException result ? ResultText(result) : failure.Message;
        int status = failure is ClientResultException withStatus ? withStatus.Status : failure is HostedApiException hosted ? hosted.Status : 0;
        if (ContextOverflowMatch.IsOverflowText(text))
        {
            return false;
        }

        if (status == 400 && text.Contains("Reasoning is mandatory", StringComparison.OrdinalIgnoreCase) && !_hosted!.NoneRefused)
        {
            _hosted.NoneRefused = true;
            DiagnosticLog.Warn("Llm", HostedText.MandatoryResend(Endpoint.ModelId));
            return true;
        }

        if (status == 400 && Replay == HostedReplay.ReasoningContentAllTurns && text.Contains("reasoning_content", StringComparison.Ordinal) && !_reasoningContentRefused)
        {
            _reasoningContentRefused = true;
            DiagnosticLog.Warn("Llm", $"{Endpoint.ModelId} refused its reasoning_content; sending again with reasoning off.");
            return true;
        }

        if (Replay == HostedReplay.OpenRouterDetails && !_detailsRefused && Anthropic.AnthropicChatClient.IsThinkingRefusal(status, text))
        {
            _detailsRefused = true;
            DiagnosticLog.Warn("Llm", $"{Endpoint.ModelId} refused the earlier reasoning sent back; sending again without it.");
            return true;
        }

        if (failure is HostedApiException { IsTransient: true })
        {
            DiagnosticLog.Warn("Llm", HostedText.Retrying(_hosted!.Row, status, Anthropic.AnthropicChatClient.DefaultRetryDelay));
            await Task.Delay(Anthropic.AnthropicChatClient.DefaultRetryDelay, _time, cancellationToken).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    /// <summary>A refused request's own words, unwrapped (<see cref="HostedErrors"/>), else the exception's message.</summary>
    private static string ResultText(ClientResultException result)
    {
        string body = result.GetRawResponse()?.Content?.ToString() ?? "";
        if (ErrorBody.Parse(body) is { } parsed)
        {
            string unwrapped = body.Contains("\"raw\"", StringComparison.Ordinal) && System.Text.Json.Nodes.JsonNode.Parse(body) is System.Text.Json.Nodes.JsonObject root
                ? HostedErrors.Read(root["error"]).Message
                : "";
            return string.Join('\n', new[] { parsed.Text, unwrapped }.Where(s => s.Length > 0));
        }

        return result.Message;
    }

    /// <summary>The conversation as the hosted wire sends it: PDFs as text, null arguments as <c>{}</c>, shaped (<see cref="HostedMessages"/>), reasoning back by the row's replay.</summary>
    private IEnumerable<ChatMessage> HostedMessagesFor(IReadOnlyList<ChatMessage> list)
    {
        var shaped = HostedMessages.Shape(WithCallArguments(ConversationHistory.DocumentsAsText(list)).ToList(), Endpoint.ModelId);
        return Replay == HostedReplay.ReasoningContentAllTurns
            ? WithReasoningContentEveryTurn(shaped)
            : _detailsRefused ? shaped : WithDetailsBack(shaped, Endpoint.ModelId);
    }

    /// <summary>
    /// The options as the hosted wire sends them: the app's keys taken off, no adapter-written effort (the <c>reasoning</c> object is written once),
    /// no output cap, the tools under their wire names, the rest of the body pre-built (<see cref="HostedShape.RawFieldsJson"/>).
    /// </summary>
    private ChatOptions HostedOptions(ChatOptions? options, IList<AITool>? tools)
    {
        var shaped = options?.Clone() ?? new ChatOptions();
        var sampling = SamplingOf(options);
        var schema = options?.ResponseFormat is ChatResponseFormatJson { Schema: not null } requested ? requested : null;
        ReasoningEffort? asked = options?.Reasoning?.Effort;
        if (Replay == HostedReplay.ReasoningContentAllTurns && _reasoningContentRefused)
        {
            asked = ReasoningEffort.None;
        }

        if (shaped.AdditionalProperties is { } properties)
        {
            var rest = new AdditionalPropertiesDictionary();
            foreach (var (key, value) in properties)
            {
                if (key is not PreserveThinkingKey and not SamplingKey)
                {
                    rest[key] = value;
                }
            }

            shaped.AdditionalProperties = rest.Count > 0 ? rest : null;
        }

        shaped.Reasoning = null;
        shaped.MaxOutputTokens = null;
        shaped.Tools = tools;
        if (schema is not null)
        {
            shaped.ResponseFormat = null;   // written raw when the model takes one, else left out
        }

        byte[] json = _hosted!.RawFieldsJson(Endpoint.ModelId, Endpoint.HostedFacts, asked, sampling, schema);
        shaped.RawRepresentationFactory = _ =>
        {
            var reader = new Utf8JsonReader(json);
            return ((IJsonModel<ChatCompletionOptions>)new ChatCompletionOptions()).Create(ref reader, ModelReaderWriterOptions.Json);
        };
        return shaped;
    }

    /// <summary>A call's wire name put back to its tool's own.</summary>
    private static void MapNamesBack(ChatResponseUpdate update, IReadOnlyDictionary<string, string> back)
    {
        if (back.Count == 0)
        {
            return;
        }

        for (int i = 0; i < update.Contents.Count; i++)
        {
            if (update.Contents[i] is FunctionCallContent call && back.TryGetValue(call.Name, out string? own))
            {
                update.Contents[i] = new FunctionCallContent(call.CallId, own, call.Arguments) { RawRepresentation = call.RawRepresentation, AdditionalProperties = call.AdditionalProperties };
            }
        }
    }

    /// <summary>
    /// A chunk's <c>delta.reasoning_details</c> added to <paramref name="details"/> (OpenRouter's, not DeepSeek's); when the chunk shows no thinking of
    /// its own (<c>delta.reasoning</c>), the details' <c>text</c> or <c>summary</c> is shown. True when something was shown.
    /// </summary>
    private bool ReadDetails(ChatResponseUpdate update, List<JsonElement> details, StringBuilder thinking)
    {
        if (Replay != HostedReplay.OpenRouterDetails || update.RawRepresentation is not StreamingChatCompletionUpdate raw)
        {
            return false;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ((IJsonModel<StreamingChatCompletionUpdate>)raw).Write(writer, ModelReaderWriterOptions.Json);
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        if (!document.RootElement.TryGetProperty("choices"u8, out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0
            || !choices[0].TryGetProperty("delta"u8, out var delta) || delta.ValueKind != JsonValueKind.Object
            || !delta.TryGetProperty("reasoning_details"u8, out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        bool hasReasoning = update.Contents.Any(c => c is TextReasoningContent);
        var shown = new StringBuilder();
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            details.Add(entry.Clone());
            if (!hasReasoning && (Str(entry, "text") ?? Str(entry, "summary")) is { Length: > 0 } words)
            {
                shown.Append(words);
            }
        }

        if (shown.Length == 0)
        {
            return false;
        }

        update.Contents.Add(new TextReasoningContent(shown.ToString()));
        return true;
    }

    /// <summary>
    /// The details as kept: <see cref="DetailsPrefix"/>, the model id, a line break, then the entries joined as OpenRouter's SDK joins them —
    /// consecutive <c>reasoning.text</c> until one carries a signature, consecutive <c>reasoning.summary</c> as one, <c>reasoning.encrypted</c> as
    /// they come (their <c>index</c> unusable, often 0).
    /// </summary>
    internal string DetailsFor(IReadOnlyList<JsonElement> details)
    {
        var joined = new List<(string Type, StringBuilder Text, JsonElement First, JsonElement? Last)>();
        foreach (var entry in details)
        {
            string type = Str(entry, "type") ?? "";
            string field = type == "reasoning.summary" ? "summary" : "text";
            if (type is "reasoning.text" or "reasoning.summary" && joined.Count > 0 && joined[^1].Type == type
                && (type == "reasoning.summary" || Str(joined[^1].Last ?? joined[^1].First, "signature") is null))
            {
                joined[^1].Text.Append(Str(entry, field));
                joined[^1] = joined[^1] with { Last = entry };
                continue;
            }

            joined.Add((type, new StringBuilder(Str(entry, field) ?? ""), entry, null));
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var (type, text, first, last) in joined)
            {
                if (type is not ("reasoning.text" or "reasoning.summary"))
                {
                    first.WriteTo(writer);
                    continue;
                }

                writer.WriteStartObject();
                foreach (var property in first.EnumerateObject())
                {
                    if (!property.NameEquals("text"u8) && !property.NameEquals("summary"u8) && !property.NameEquals("signature"u8))
                    {
                        property.WriteTo(writer);
                    }
                }

                writer.WriteString(type == "reasoning.summary" ? "summary" : "text", text.ToString());
                if (Str(last ?? first, "signature") is { } signature)
                {
                    writer.WriteString("signature"u8, signature);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return DetailsPrefix + Endpoint.ModelId + "\n" + Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// OpenRouter's details back on the model's own messages: in the turn in flight only, to the same model only, unreordered, as
    /// <c>reasoning_details</c> (<see cref="AssistantWithDetails"/>); an entry naming a call not sent with it, an encrypted entry with no
    /// <c>data</c>, and a Claude or Gemini <c>reasoning.text</c> with no signature left out. Never <c>reasoning_content</c> here.
    /// </summary>
    internal static IEnumerable<ChatMessage> WithDetailsBack(IReadOnlyList<ChatMessage> messages, string modelId)
    {
        int inFlight = ConversationHistory.InFlightStart(messages);
        var callIds = messages.SelectMany(m => m.Contents.OfType<FunctionCallContent>()).Select(c => c.CallId).ToHashSet(StringComparer.Ordinal);
        bool strict = modelId.TrimStart('~').StartsWith("anthropic/", StringComparison.Ordinal) || modelId.TrimStart('~').StartsWith("google/", StringComparison.Ordinal);
        List<ChatMessage>? shaped = null;
        for (int i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            if (i > inFlight && message.Role == ChatRole.Assistant && DetailsOf(message, modelId) is { Count: > 0 } entries)
            {
                var own = message.Contents.OfType<FunctionCallContent>().Select(c => c.CallId).ToHashSet(StringComparer.Ordinal);
                var kept = entries.Where(e =>
                    !(Str(e, "id") is { } id && callIds.Contains(id) && !own.Contains(id))
                    && !(Str(e, "type") == "reasoning.encrypted" && string.IsNullOrEmpty(Str(e, "data")))
                    && !(strict && Str(e, "type") == "reasoning.text" && Str(e, "signature") is null)).ToList();
                if (kept.Count > 0)
                {
                    shaped ??= messages.Take(i).ToList();
                    var clone = message.Clone();
                    clone.RawRepresentation = AssistantWithDetails(message, kept);
                    shaped.Add(clone);
                    continue;
                }
            }

            shaped?.Add(message);
        }

        return shaped ?? messages;
    }

    /// <summary>The details <paramref name="message"/> kept for <paramref name="modelId"/>, or null (another model's, none, or unreadable).</summary>
    private static List<JsonElement>? DetailsOf(ChatMessage message, string modelId)
    {
        foreach (var reasoning in message.Contents.OfType<TextReasoningContent>())
        {
            if (reasoning.ProtectedData is { } data && data.StartsWith(DetailsPrefix + modelId + "\n", StringComparison.Ordinal))
            {
                try
                {
                    using var document = JsonDocument.Parse(data[(DetailsPrefix.Length + modelId.Length + 1)..]);
                    return document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList() : null;
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }

        return null;
    }

    /// <summary>DeepSeek's models over OpenRouter: <c>reasoning_content</c> on every assistant message of every turn, an empty string where there is none.</summary>
    internal static IEnumerable<ChatMessage> WithReasoningContentEveryTurn(IReadOnlyList<ChatMessage> messages)
    {
        var shaped = new List<ChatMessage>(messages.Count);
        foreach (var message in messages)
        {
            if (message.Role == ChatRole.Assistant && message.RawRepresentation is not OpenAI.Chat.ChatMessage)
            {
                var clone = message.Clone();
                clone.RawRepresentation = AssistantWithThinking(message, ThinkingOf(message));
                shaped.Add(clone);
            }
            else
            {
                shaped.Add(message);
            }
        }

        return shaped;
    }

    /// <summary><paramref name="message"/> as the SDK's assistant message with OpenRouter's <c>reasoning_details</c> beside its text and calls.</summary>
    internal static OpenAI.Chat.ChatMessage AssistantWithDetails(ChatMessage message, IReadOnlyList<JsonElement> details)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("role"u8, "assistant"u8);
            string text = string.Concat(message.Contents.OfType<TextContent>().Select(t => t.Text));
            var calls = message.Contents.OfType<FunctionCallContent>().ToList();
            writer.WriteString("content"u8, text);
            if (calls.Count > 0)
            {
                writer.WriteStartArray("tool_calls"u8);
                foreach (var call in calls)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id"u8, call.CallId);
                    writer.WriteString("type"u8, "function"u8);
                    writer.WriteStartObject("function"u8);
                    writer.WriteString("name"u8, call.Name);
                    writer.WriteString("arguments"u8, Assistant.SerializeArguments(call.Arguments));
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            writer.WriteStartArray("reasoning_details"u8);
            foreach (var entry in details)
            {
                entry.WriteTo(writer);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var reader = new Utf8JsonReader(buffer.WrittenSpan);
        return ((IJsonModel<OpenAI.Chat.ChatMessage>)new AssistantChatMessage("")).Create(ref reader, ModelReaderWriterOptions.Json)
            ?? throw new InvalidOperationException("The SDK read no assistant message back.");
    }

    /// <summary>
    /// OpenRouter's cost (always sent, the final chunk's <c>usage.cost</c>) as <see cref="Anthropic.AnthropicStream.CostKey"/> (billionths of a
    /// dollar), the provider's own on a key of your own (<c>is_byok</c>: <c>cost_details.upstream_inference_cost</c> added), and the prompt the cache
    /// wrote (<c>prompt_tokens_details.cache_write_tokens</c>) as <see cref="Anthropic.AnthropicStream.CacheWriteKey"/>. Gemini shows no cost.
    /// </summary>
    private void FillCost(UsageContent usage)
    {
        if (_hosted?.Row.Wire != HostedWire.Compatible || usage.RawRepresentation is not ChatTokenUsage raw)
        {
            return;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ((IJsonModel<ChatTokenUsage>)raw).Write(writer, ModelReaderWriterOptions.Json);
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        decimal? cost = Number(root, "cost");
        if (root.TryGetProperty("is_byok"u8, out var byok) && byok.ValueKind == JsonValueKind.True
            && root.TryGetProperty("cost_details"u8, out var costDetails) && costDetails.ValueKind == JsonValueKind.Object && Number(costDetails, "upstream_inference_cost") is { } upstream)
        {
            cost = (cost ?? 0) + upstream;
        }

        if (cost is { } dollars)
        {
            usage.Details.AdditionalCounts ??= new AdditionalPropertiesDictionary<long>();
            usage.Details.AdditionalCounts[Anthropic.AnthropicStream.CostKey] = (long)Math.Round(dollars * 1_000_000_000m);
        }

        if (root.TryGetProperty("prompt_tokens_details"u8, out var prompt) && prompt.ValueKind == JsonValueKind.Object
            && prompt.TryGetProperty("cache_write_tokens"u8, out var written) && written.ValueKind == JsonValueKind.Number && written.TryGetInt64(out long tokens) && tokens > 0)
        {
            usage.Details.AdditionalCounts ??= new AdditionalPropertiesDictionary<long>();
            usage.Details.AdditionalCounts[Anthropic.AnthropicStream.CacheWriteKey] = tokens;
        }
    }

    private static decimal? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out decimal number) ? number : null;

    private static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
