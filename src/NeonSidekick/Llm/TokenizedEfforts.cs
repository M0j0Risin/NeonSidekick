using System.Buffers;
using System.Text;
using System.Text.Json;

namespace NeonSidekick.Llm;

/// <summary>
/// The reasoning efforts of a vLLM or SGLang model (2026-12-25), read from what its chat template renders: neither server lists them, but both
/// answer <c>POST /tokenize</c> for a conversation with <c>chat_template_kwargs</c>, generating nothing. One short prompt is asked with no level,
/// with thinking off and with each level: a 400 is a level the template refuses, the same tokens as another level is the same level. Proven live
/// that day on SGLang (Qwen3.8: <c>high</c> refused) and vLLM 0.28.0 (Qwen3.6: every level the same). The ids are compared, not their number: two
/// levels can render to one length. Pure; <see cref="OpenAICompatibleChatClient"/> asks.
/// </summary>
internal static class TokenizedEfforts
{
    /// <summary>One rendering's answer.</summary>
    /// <param name="Tokens">The token ids as the server wrote them, or null without.</param>
    /// <param name="Refused">The template refused it (a 400 or 422).</param>
    /// <param name="Final">Whether asking again would answer the same: not after a timeout or a server's own failure.</param>
    internal sealed record Answer(string? Tokens, bool Refused, bool Final);

    /// <summary>The levels asked, in <see cref="ReasoningLevel.Levels"/>' order without <c>none</c>.</summary>
    internal static readonly IReadOnlyList<string> Asked = ReasoningLevel.Levels[1..];

    /// <summary>The one user line rendered.</summary>
    private const string Prompt = "Say hi.";

    /// <summary>
    /// The body for one rendering: <paramref name="thinking"/> as <c>enable_thinking</c> and <paramref name="effort"/> as <c>reasoning_effort</c>, both
    /// inside <c>chat_template_kwargs</c> (vLLM's <c>/tokenize</c> has no effort field of its own); null leaves one out.
    /// </summary>
    internal static string Body(string model, bool? thinking, string? effort)
    {
        ArgumentNullException.ThrowIfNull(model);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model"u8, model);
            writer.WriteStartArray("messages"u8);
            writer.WriteStartObject();
            writer.WriteString("role"u8, "user"u8);
            writer.WriteString("content"u8, Prompt);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteBoolean("add_generation_prompt"u8, true);
            if (thinking is not null || effort is not null)
            {
                writer.WriteStartObject(OpenAICompatibleChatClient.TemplateKwargsField);
                if (thinking is { } on)
                {
                    writer.WriteBoolean("enable_thinking"u8, on);
                }

                if (effort is not null)
                {
                    writer.WriteString("reasoning_effort"u8, effort);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>What <paramref name="reply"/> says: the <c>tokens</c> array's own text on a 2xx that has one.</summary>
    internal static Answer Read(NativeRequest.NativeReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.Text is null)
        {
            return new Answer(null, reply.Status is 400 or 422, reply.Status is 400 or 422 or 404 or 405 or 501);
        }

        try
        {
            using var document = JsonDocument.Parse(reply.Text);
            string? tokens = document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("tokens"u8, out var ids)
                && ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() > 0
                    ? string.Join(',', ids.EnumerateArray().Select(id => id.GetRawText()))
                    : null;
            return new Answer(tokens, false, true);
        }
        catch (JsonException)
        {
            return new Answer(null, false, true);
        }
    }

    /// <summary>
    /// The efforts those answers make, or null, not known: no plain rendering, no thinking off, the switch or a level that got neither tokens nor a
    /// refusal, every level refused, or every level the same as off (a template can't tell a model that never thinks from one that always does).
    /// </summary>
    /// <param name="plain">No level and no switch: the model's default.</param>
    /// <param name="off">Thinking off as the app sends it, the word <c>none</c> beside the switch.</param>
    /// <param name="offAlone">The switch alone, asked when <paramref name="off"/> was refused; null when it wasn't asked.</param>
    /// <param name="on"><c>enable_thinking=true</c> alone.</param>
    /// <param name="levels">One answer per <see cref="Asked"/> level, asked with the switch on where <see cref="NeedsSwitch"/> says so.</param>
    internal static TemplateEfforts? Efforts(Answer plain, Answer off, Answer? offAlone, Answer on, IReadOnlyList<Answer> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        bool withoutWord = off.Refused;
        string? offTokens = withoutWord ? offAlone?.Tokens : off.Tokens;
        if (plain.Tokens is null || offTokens is null || Unanswered(on) || levels.Any(l => l.Tokens is null && !l.Refused) || levels.All(l => l.Refused))
        {
            return null;
        }

        bool needsSwitch = NeedsSwitch(plain, on);
        var rejected = Asked.Where((_, i) => levels[i].Refused).ToList();
        var distinct = levels.Where(l => !l.Refused).Select(l => l.Tokens!).Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 1 && distinct[0] == offTokens)
        {
            // Every level taken the same as off proves nothing, whatever was refused beside them (2026-12-26, the last-10 review's #96: one refused level
            // took a surviving one for "always thinks").
            return null;
        }

        if (distinct.Count == 1 && rejected.Count == 0)
        {
            // Every level the same, and not off: on or off.
            return new TemplateEfforts([], [], TemplateThinking.Switch) { OffWithoutWord = withoutWord, OnNeedsSwitch = needsSwitch };
        }

        // One level per rendering, named by its highest, as llama.cpp lists them; Snap takes the others up to it.
        var listed = Asked.Where((_, i) => !levels[i].Refused && !levels.Skip(i + 1).Any(l => l.Tokens == levels[i].Tokens)).ToList();
        // Off the same as on and as a level: thinking can't be switched off (2026-12-26, the review's #7), so none is that level. Off the same as the
        // plain prompt alone proves nothing, a model may not think by default.
        string? offIs = on.Tokens == offTokens ? listed.Find(word => levels[Asked.ToList().IndexOf(word)].Tokens == offTokens) : null;
        return new TemplateEfforts(listed, rejected, TemplateThinking.Switch) { OffWithoutWord = withoutWord, OnNeedsSwitch = needsSwitch, OffIs = offIs };
    }

    /// <summary>
    /// Whether thinking is off by default, so a level goes out with <c>enable_thinking=true</c> beside it and is asked about that way too (2026-12-26, the
    /// review's #14: without it Gemma 4's template renders every level as off, and they read as one).
    /// </summary>
    internal static bool NeedsSwitch(Answer plain, Answer on) => on.Tokens is { } switched && switched != plain.Tokens;

    /// <summary>Neither tokens nor a refusal: a timeout or a server's own failure says nothing of the template.</summary>
    internal static bool Unanswered(Answer answer) => answer.Tokens is null && !answer.Refused;
}
