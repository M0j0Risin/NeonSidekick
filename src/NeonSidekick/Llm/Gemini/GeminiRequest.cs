using System.Buffers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Hosted;

namespace NeonSidekick.Llm.Gemini;

/// <summary>
/// One Interactions API request body (<c>POST {base}/interactions</c>, 2026-12-11, the hosted-providers plan's section 11) from the conversation
/// as <see cref="Assistant"/> holds it. Written with a <see cref="Utf8JsonWriter"/>, no SDK and no serializer, as the two other native clients'
/// are. Stateless (<c>store: false</c> always, which also keeps it out of a paid project's AI Studio logs): every request carries the whole
/// conversation.
/// <list type="bullet">
/// <item>The system messages become <c>system_instruction</c>; the conversation is <c>input</c>, a list of steps: <c>user_input</c> (text,
/// <c>image</c>, <c>document</c> for a PDF), <c>model_output</c>, <c>thought</c> (its <c>signature</c> and <c>summary</c>), <c>function_call</c>
/// and <c>function_result</c> (<c>is_error</c> for a missing result or a tool that threw).</item>
/// <item>Every turn's thoughts go back as received (Google: "always"), thoughts first in a model turn; unsigned thinking (another server's) never.</item>
/// <item>A call goes as a call only when its message still holds a Gemini thought, it carries its own signature, or the stream marked it received
/// with neither (a model with thinking off): any other (restored, another server's, the app's own, a pruned turn's) goes as text with its result,
/// in a user step after the round's real results; Gemini refuses an unsigned call.</item>
/// <item>The reasoning level is <c>generation_config.thinking_level</c> by <see cref="GeminiModelRules"/>, with <c>thinking_summaries: auto</c>;
/// no sampling, no output cap. Tool names as <see cref="AnthropicRequest.ToolName"/> makes them; call ids as <see cref="HostedMessages.CleanCallIds"/>.</item>
/// </list>
/// </summary>
public static class GeminiRequest
{
    /// <summary>The <see cref="TextReasoningContent.ProtectedData"/> prefix of a Gemini thought's signature. Pinned.</summary>
    public const string ThoughtPrefix = "gemini-thought:";

    /// <summary>The <see cref="AIContent.AdditionalProperties"/> key of a call's own signature.</summary>
    public const string CallSignatureKey = "gemini.signature";

    /// <summary>
    /// The <see cref="AIContent.AdditionalProperties"/> key marking a call Gemini made, signed or not (the later parallel calls carry no signature); it
    /// goes back as a call while its message keeps its thinking.
    /// </summary>
    public const string ReceivedKey = "gemini.received";

    /// <summary>
    /// The request body, UTF-8 JSON. <paramref name="withoutThinking"/> sends no earlier turn's thinking and every call without its own thought as
    /// text (the one resend after a signature refusal); <paramref name="withoutLevel"/> sends no <c>thinking_level</c> (after a "Thinking level" 400).
    /// </summary>
    public static byte[] Write(IReadOnlyList<ChatMessage> messages, ChatOptions? options, string modelId, bool withoutThinking = false, bool withoutLevel = false)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(modelId);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model"u8, modelId);
            writer.WriteBoolean("stream"u8, true);
            writer.WriteBoolean("store"u8, false);
            string system = AnthropicRequest.SystemText(messages);
            if (system.Length > 0)
            {
                writer.WriteString("system_instruction"u8, system);
            }

            WriteTools(writer, options?.Tools);
            writer.WriteStartObject("generation_config"u8);
            if (!withoutLevel && GeminiModelRules.For(modelId).Level(options?.Reasoning?.Effort) is { } level)
            {
                writer.WriteString("thinking_level"u8, level);
            }

            writer.WriteString("thinking_summaries"u8, "auto"u8);
            writer.WriteEndObject();
            if (options?.ResponseFormat is ChatResponseFormatJson { Schema: { } schema })
            {
                writer.WriteStartObject("response_format"u8);
                writer.WriteString("type"u8, "text"u8);
                writer.WriteString("mime_type"u8, "application/json"u8);
                writer.WritePropertyName("schema"u8);
                schema.WriteTo(writer);
                writer.WriteEndObject();
            }

            writer.WriteStartArray("input"u8);
            foreach (var step in Shape(HostedMessages.CleanCallIds(messages, modelId), withoutThinking))
            {
                step.Write(writer);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteTools(Utf8JsonWriter writer, IList<AITool>? tools)
    {
        var functions = tools?.OfType<AIFunctionDeclaration>().ToList() ?? [];
        if (functions.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("tools"u8);
        foreach (var function in functions)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "function"u8);
            writer.WriteString("name"u8, AnthropicRequest.ToolName(function.Name));
            if (!string.IsNullOrWhiteSpace(function.Description))
            {
                writer.WriteString("description"u8, function.Description);
            }

            if (function.JsonSchema.ValueKind == JsonValueKind.Object)
            {
                writer.WritePropertyName("parameters"u8);
                function.JsonSchema.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>The conversation as the API's steps (the class summary's rules).</summary>
    internal static List<Step> Shape(IReadOnlyList<ChatMessage> messages, bool withoutThinking = false)
    {
        int inFlight = ConversationHistory.InFlightStart(messages);
        var steps = new List<Step>(messages.Count * 2);
        var called = new HashSet<string>(StringComparer.Ordinal);
        var asText = new Dictionary<string, FunctionCallContent>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in messages)
        {
            foreach (var call in message.Contents.OfType<FunctionCallContent>())
            {
                called.Add(call.CallId);
                names[call.CallId] = AnthropicRequest.ToolName(call.Name);
            }
        }

        var open = new List<(string Id, string Name)>();
        var heldText = new List<string>();   // calls and results as text, written after the round's real results
        var closed = new HashSet<string>(StringComparer.Ordinal);   // calls a Close answered with the missing result (review #8)
        bool any = false;
        for (int i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            if (message.Role == ChatRole.System)
            {
                continue;
            }

            if (message.Role == ChatRole.Assistant)
            {
                Close(steps, open, heldText, closed);
                if (!any)
                {
                    steps.Add(new UserStep([new TextPart(AnthropicRequest.ContinuedPlaceholder)]));   // a trimmed history starting with the reply
                }

                any = true;
                AddModel(steps, message, keepThinking: !withoutThinking || i > inFlight, open, asText);
                continue;
            }

            any = true;
            var parts = new List<Part>();
            foreach (var content in message.Contents)
            {
                switch (content)
                {
                    case FunctionResultContent result when asText.TryGetValue(result.CallId, out var spoken):
                        heldText.Add(CallAsText(spoken) + "\nTool result: " + AnthropicRequest.ResultText(result));
                        open.RemoveAll(o => o.Id == result.CallId);
                        break;
                    case FunctionResultContent result when called.Contains(result.CallId) && !closed.Contains(result.CallId):
                        steps.Add(new ResultStep(result.CallId, names.GetValueOrDefault(result.CallId, ""), AnthropicRequest.ResultText(result), result.Exception is not null));
                        open.RemoveAll(o => o.Id == result.CallId);
                        break;
                    case FunctionResultContent orphan:   // no call, or one already answered as missing (2026-12-12 review #8): text, never a second result
                        parts.Add(new TextPart("Tool result: " + AnthropicRequest.ResultText(orphan)));
                        break;
                    case TextContent text when !string.IsNullOrWhiteSpace(text.Text):
                        parts.Add(new TextPart(text.Text));
                        break;
                    case DataContent data when data.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase):
                        parts.Add(new DataPart("image", data.MediaType, Convert.ToBase64String(data.Data.Span)));
                        break;
                    case DataContent pdf when pdf.MediaType == "application/pdf":
                        parts.Add(new DataPart("document", pdf.MediaType, Convert.ToBase64String(pdf.Data.Span)));
                        break;
                }
            }

            if (parts.Count > 0)
            {
                Close(steps, open, heldText, closed);
                steps.Add(new UserStep(parts));
            }
        }

        Close(steps, open, heldText, closed);
        return steps;
    }

    /// <summary>The round's missing results (<see cref="AnthropicRequest.MissingResult"/>, an error), then its calls spoken as text in one user step.</summary>
    private static void Close(List<Step> steps, List<(string Id, string Name)> open, List<string> heldText, HashSet<string> closed)
    {
        foreach (var (id, name) in open)
        {
            steps.Add(new ResultStep(id, name, AnthropicRequest.MissingResult, IsError: true));
            closed.Add(id);
        }

        open.Clear();
        if (heldText.Count > 0)
        {
            steps.Add(new UserStep([new TextPart(string.Join("\n\n", heldText))]));
            heldText.Clear();
        }
    }

    /// <summary>A call written as text: its name and its arguments' JSON.</summary>
    internal static string CallAsText(FunctionCallContent call)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            AnthropicRequest.WriteValue(writer, call.Arguments ?? new Dictionary<string, object?>());
        }

        return "Tool call: " + call.Name + " " + Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void AddModel(List<Step> steps, ChatMessage message, bool keepThinking, List<(string Id, string Name)> open, Dictionary<string, FunctionCallContent> asText)
    {
        // The message's thoughts, each closed by its signature; unsigned thinking (another server's) is never sent.
        var thoughts = new List<ThoughtStep>();
        var summary = new StringBuilder();
        int firstThought = -1, firstOther = -1, at = 0;
        foreach (var content in message.Contents)
        {
            switch (content)
            {
                case TextReasoningContent reasoning:
                    summary.Append(reasoning.Text);
                    if (reasoning.ProtectedData is { } data)
                    {
                        if (data.StartsWith(ThoughtPrefix, StringComparison.Ordinal))
                        {
                            thoughts.Add(new ThoughtStep(data[ThoughtPrefix.Length..], summary.ToString()));
                            firstThought = firstThought < 0 ? at : firstThought;
                        }

                        summary.Clear();
                    }

                    break;
                case TextContent { Text: { } words } when !string.IsNullOrWhiteSpace(words):
                case FunctionCallContent:
                    firstOther = firstOther < 0 ? at : firstOther;
                    break;
            }

            at++;
        }

        bool hasThought = keepThinking && thoughts.Count > 0;
        bool thoughtsFirst = hasThought && firstOther >= 0 && firstOther < firstThought;
        if (thoughtsFirst)
        {
            steps.AddRange(thoughts);   // a model turn must start with its thought
        }

        var text = new StringBuilder();
        void FlushText()
        {
            if (text.ToString().Trim() is { Length: > 0 } said)
            {
                steps.Add(new OutputStep(said));
            }

            text.Clear();
        }

        int thoughtIndex = 0;
        foreach (var content in message.Contents)
        {
            switch (content)
            {
                case TextReasoningContent { ProtectedData: { } data } when data.StartsWith(ThoughtPrefix, StringComparison.Ordinal):
                    if (hasThought && !thoughtsFirst)
                    {
                        FlushText();
                        steps.Add(thoughts[thoughtIndex]);
                    }

                    thoughtIndex++;
                    break;
                case TextContent { Text: { } said }:
                    text.Append(said);
                    break;
                case FunctionCallContent call:
                    string? own = call.AdditionalProperties?.TryGetValue(CallSignatureKey, out var value) == true ? value as string : null;
                    bool received = call.AdditionalProperties?.ContainsKey(ReceivedKey) == true;
                    // A received call (the later parallel calls carry no signature) goes as a call only while its message keeps its thinking: the resend
                    // without thinking sends every call without its own thought as text (2026-12-12 review #10).
                    if (!hasThought && own is null && (!received || !keepThinking))
                    {
                        asText[call.CallId] = call;   // Gemini refuses an unsigned call: it goes as text with its result
                        break;
                    }

                    FlushText();
                    string name = AnthropicRequest.ToolName(call.Name);
                    steps.Add(new CallStep(call.CallId, name, call.Arguments, own));
                    open.Add((call.CallId, name));
                    break;
            }
        }

        FlushText();
    }

    internal abstract record Step
    {
        public abstract void Write(Utf8JsonWriter writer);
    }

    internal abstract record Part
    {
        public abstract void Write(Utf8JsonWriter writer);
    }

    internal sealed record TextPart(string Text) : Part
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "text"u8);
            writer.WriteString("text"u8, Text);
            writer.WriteEndObject();
        }
    }

    internal sealed record DataPart(string Type, string MimeType, string Base64) : Part
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, Type);
            writer.WriteString("data"u8, Base64);
            writer.WriteString("mime_type"u8, MimeType);
            writer.WriteEndObject();
        }
    }

    internal sealed record UserStep(List<Part> Parts) : Step
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "user_input"u8);
            writer.WriteStartArray("content"u8);
            foreach (var part in Parts)
            {
                part.Write(writer);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }
    }

    internal sealed record OutputStep(string Text) : Step
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "model_output"u8);
            writer.WriteStartArray("content"u8);
            new TextPart(Text).Write(writer);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
    }

    internal sealed record ThoughtStep(string Signature, string Summary) : Step
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "thought"u8);
            writer.WriteString("signature"u8, Signature);
            if (Summary.Trim().Length > 0)
            {
                writer.WriteStartArray("summary"u8);
                new TextPart(Summary).Write(writer);
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }
    }

    internal sealed record CallStep(string Id, string Name, IDictionary<string, object?>? Arguments, string? Signature) : Step
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "function_call"u8);
            writer.WriteString("id"u8, Id);
            writer.WriteString("name"u8, Name);
            writer.WritePropertyName("arguments"u8);
            AnthropicRequest.WriteValue(writer, Arguments ?? new Dictionary<string, object?>());
            if (Signature is { Length: > 0 })
            {
                writer.WriteString("signature"u8, Signature);
            }

            writer.WriteEndObject();
        }
    }

    internal sealed record ResultStep(string CallId, string Name, string Result, bool IsError) : Step
    {
        public override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "function_result"u8);
            writer.WriteString("call_id"u8, CallId);
            writer.WriteString("name"u8, Name);
            writer.WriteString("result"u8, Result);
            if (IsError)
            {
                writer.WriteBoolean("is_error"u8, true);
            }

            writer.WriteEndObject();
        }
    }
}
