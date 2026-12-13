using System.Buffers;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// The hosted wire's request shape on <see cref="OpenAICompatibleChatClient"/> (2026-12-11, the hosted-providers plan's section 6): built from the
/// provider row by <c>SidekickApp.DefaultChatClient</c>. What a request to a hosted provider carries beside the conversation: never a chat template's
/// switches, the reasoning written once in the provider's shape, only the sampling the model takes, OpenRouter's prompt caching for Anthropic's
/// models, one provider per conversation (<see cref="SessionId"/>), and while private, providers that keep no data.
/// </summary>
public sealed class HostedShape
{
    /// <param name="row">The provider.</param>
    /// <param name="isPrivate">Whether a private conversation is on, read per request (<see cref="Diagnostics.PrivateMode.Active"/>); null reads it.</param>
    /// <param name="stretch">The private stretch's number (<see cref="Diagnostics.PrivateMode.Stretch"/>); null reads it.</param>
    public HostedShape(HostedProvider row, Func<bool>? isPrivate = null, Func<int>? stretch = null)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        _private = isPrivate ?? (() => Diagnostics.PrivateMode.Active);
        _stretch = stretch ?? (() => Diagnostics.PrivateMode.Stretch);
    }

    private readonly Func<bool> _private;
    private readonly Func<int> _stretch;
    private readonly object _privateGate = new();
    private (int Stretch, string Id)? _privateSession;

    /// <summary>
    /// The <c>session_id</c> of private stretch <paramref name="stretch"/> (2026-12-13, review #12): random per stretch and never <see cref="SessionId"/>,
    /// so OpenRouter can't tie a private stretch to the stored conversation or to another stretch; the same id for the stretch's every request.
    /// </summary>
    public string PrivateSessionId(int stretch)
    {
        lock (_privateGate)
        {
            if (_privateSession is not { } known || known.Stretch != stretch)
            {
                _privateSession = (stretch, "neon-" + Guid.NewGuid().ToString("N"));
            }

            return _privateSession.Value.Id;
        }
    }

    /// <summary>The provider.</summary>
    public HostedProvider Row { get; }

    /// <summary>One provider per conversation: a top-level <c>session_id</c>, random per client, never saved.</summary>
    public string SessionId { get; } = "neon-" + Guid.NewGuid().ToString("N");

    /// <summary>Whether this request is private.</summary>
    public bool Private => _private();

    /// <summary>Set once a <c>none</c> was refused as "Reasoning is mandatory": the lowest level is sent in its place from then on.</summary>
    public bool NoneRefused { get; set; }

    /// <summary>The reasoning words OpenRouter knows, lowest first (2026-11-25: minimal, low, medium, high, xhigh, max).</summary>
    public static readonly IReadOnlyList<string> EffortOrder = ["minimal", "low", "medium", "high", "xhigh", "max"];

    /// <summary>
    /// The <c>reasoning.effort</c> OpenRouter is sent for <paramref name="asked"/> on a model with <paramref name="facts"/> (the plan's section 6
    /// table), or null for no field: no reasoning fact, no field. <c>none</c> is <c>none</c>, but a mandatory model's lowest (<c>low</c> without an
    /// effort list), as is a <c>none</c> already refused (<paramref name="noneRefused"/>). A level is the nearest the model lists (a tie goes down,
    /// never <c>none</c>), the word as is when it lists none.
    /// </summary>
    public static string? OpenRouterEffort(HostedModelFacts? facts, ReasoningEffort? asked, bool noneRefused = false)
    {
        if (facts is not { Reasons: true })
        {
            return null;
        }

        var listed = facts.Efforts.Where(e => EffortOrder.Contains(e, StringComparer.Ordinal)).OrderBy(Rank).ToList();
        if (asked is null or ReasoningEffort.None)
        {
            if (!facts.Mandatory && !noneRefused)
            {
                return "none";
            }

            return listed.Count > 0 ? listed[0] : "low";
        }

        string word = ReasoningLevel.Name(asked.Value);
        if (listed.Count == 0)
        {
            return word;
        }

        int want = Rank(word);
        return listed.OrderBy(e => Math.Abs(Rank(e) - want)).ThenBy(Rank).First();
    }

    private static int Rank(string effort)
    {
        for (int i = 0; i < EffortOrder.Count; i++)
        {
            if (EffortOrder[i] == effort)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Whether <paramref name="modelId"/> is one of Anthropic's on OpenRouter, which take a top-level prompt-cache mark (live 2026-11-26).</summary>
    public static bool CachesPrompt(string modelId) =>
        modelId.StartsWith("anthropic/", StringComparison.Ordinal) || modelId.StartsWith("~anthropic/", StringComparison.Ordinal);

    /// <summary>
    /// The pre-built request's JSON for a hosted request: the extra body as typed but <c>chat_template_kwargs</c>, its own <c>reasoning</c> (dropped
    /// on OpenRouter) and <c>provider</c> (merged); <c>top_k</c>, <c>min_p</c>, <c>repetition_penalty</c> only where the model's
    /// <c>supported_parameters</c> names them (never <c>repeat_penalty</c>); the JSON schema as it came when the model takes one; the
    /// <c>reasoning</c> object; the prompt-cache mark and <c>session_id</c> unless the extra body names them (the user's written once); the private
    /// data policy, and while private always the stretch's own <c>session_id</c>, never the extra body's (2026-12-13, review #3: the stored
    /// conversation's id went out with a private stretch). Never a chat template's switches.
    /// </summary>
    public byte[] RawFieldsJson(string modelId, HostedModelFacts? facts, ReasoningEffort? asked, LlmSampling? sampling, ChatResponseFormatJson? format)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            JsonElement? userProvider = null;
            var extra = sampling?.Extra ?? new Dictionary<string, JsonElement>();
            bool isPrivate = Private;   // read once: the id and the policy agree (2026-12-13, review #12)
            foreach (var (name, value) in extra)
            {
                if (name is OpenAICompatibleChatClient.TemplateKwargsField or "reasoning" or "enable_thinking" or "preserve_thinking" or "clear_thinking"
                    || (format is not null && name == OpenAICompatibleChatClient.ResponseFormatField)
                    || (isPrivate && name == "session_id"))   // a private stretch keeps its own id (2026-12-13, review #3)
                {
                    continue;
                }

                if (name == "provider")
                {
                    userProvider = value;
                    continue;
                }

                writer.WritePropertyName(name);
                value.WriteTo(writer);
            }

            if (sampling is not null)
            {
                if (sampling.TopK is { } topK && facts?.Takes("top_k") == true)
                {
                    writer.WriteNumber("top_k"u8, topK);
                }

                if (sampling.MinP is { } minP && facts?.Takes("min_p") == true)
                {
                    writer.WriteNumber("min_p"u8, minP);
                }

                if (sampling.RepetitionPenalty is { } repetition && facts?.Takes("repetition_penalty") == true)
                {
                    writer.WriteNumber("repetition_penalty"u8, repetition);
                }
            }

            if (format is { Schema: { } schema } && TakesSchema(facts))
            {
                writer.WriteStartObject(OpenAICompatibleChatClient.ResponseFormatField);
                writer.WriteString("type"u8, "json_schema"u8);
                writer.WriteStartObject("json_schema"u8);
                writer.WriteString("name"u8, format.SchemaName ?? "response");
                if (format.SchemaDescription is { } description)
                {
                    writer.WriteString("description"u8, description);
                }

                writer.WriteBoolean("strict"u8, true);
                writer.WritePropertyName("schema"u8);
                schema.WriteTo(writer);
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            if (Row.Wire == HostedWire.Compatible && OpenRouterEffort(facts, asked, NoneRefused) is { } effort)
            {
                writer.WriteStartObject("reasoning"u8);
                writer.WriteString("effort"u8, effort);
                writer.WriteEndObject();
            }

            if (CachesPrompt(modelId) && !extra.ContainsKey("cache_control"))
            {
                writer.WriteStartObject("cache_control"u8);
                writer.WriteString("type"u8, "ephemeral"u8);
                writer.WriteEndObject();
            }

            if (isPrivate || !extra.ContainsKey("session_id"))
            {
                writer.WriteString("session_id"u8, isPrivate ? PrivateSessionId(_stretch()) : SessionId);
            }

            if (isPrivate || userProvider is not null)
            {
                writer.WriteStartObject("provider"u8);
                if (userProvider is { ValueKind: JsonValueKind.Object } own)
                {
                    foreach (var property in own.EnumerateObject())
                    {
                        if (!(isPrivate && (property.NameEquals("data_collection"u8) || property.NameEquals("zdr"u8))))
                        {
                            property.WriteTo(writer);
                        }
                    }
                }

                if (isPrivate)
                {
                    writer.WriteString("data_collection"u8, "deny"u8);
                    writer.WriteBoolean("zdr"u8, true);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Whether the model takes <c>/bench</c>'s JSON schema: on OpenRouter when its <c>supported_parameters</c> holds <c>structured_outputs</c>, or
    /// isn't known (an ignored schema would read as the model failing, so a known "no" skips the structured tests instead).
    /// </summary>
    public static bool TakesSchema(HostedModelFacts? facts) => facts?.Parameters is not { } parameters || parameters.Contains("structured_outputs");
}
