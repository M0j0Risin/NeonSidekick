using System.Buffers;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;

namespace NeonSidekick.Llm;

/// <summary>
/// A whole chat request's tokens by the server that would read it, with nothing generated (2026-12-25, <c>/usage</c> before a first reply): the body
/// <see cref="OpenAICompatibleChatClient"/> would send, sent to llama.cpp's <c>/v1/chat/completions/input_tokens</c> as it is, or to vLLM's and
/// SGLang's <c>/tokenize</c> as <see cref="TokenizeBody"/> puts it.
/// </summary>
internal static class RequestCount
{
    /// <summary>llama.cpp's route, under the <c>/v1</c> base.</summary>
    internal const string LlamaRoute = "chat/completions/input_tokens";

    /// <summary>
    /// The body the SDK writes for <paramref name="messages"/> and <paramref name="options"/>: a client of its own over a transport that keeps the body and
    /// sends nothing, so there is no second writer to keep in step with the wire.
    /// </summary>
    internal static async Task<string?> BodyAsync(string model, IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        using var keeper = new BodyKeeper();
        using var http = new HttpClient(keeper, disposeHandler: false);
        var client = new ChatClient(model, new ApiKeyCredential(LlmEndpoint.DefaultApiKey), new OpenAIClientOptions
        {
            Endpoint = new Uri("http://nowhere.invalid/v1"),
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
            Transport = new HttpClientPipelineTransport(http),
        });
        using var wrapped = client.AsIChatClient();
        await wrapped.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        return keeper.Body;
    }

    /// <summary>
    /// A chat body as vLLM's and SGLang's <c>/tokenize</c> takes it: the model, the messages, the tools and the template's kwargs, with a top-level
    /// <c>reasoning_effort</c> moved in among them (vLLM's <c>/tokenize</c> has no such field).
    /// </summary>
    internal static string TokenizeBody(string chatBody)
    {
        ArgumentNullException.ThrowIfNull(chatBody);
        using var document = JsonDocument.Parse(chatBody);
        var root = document.RootElement;
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (string name in (string[])["model", "messages", "tools"])
            {
                if (root.TryGetProperty(name, out var value))
                {
                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                }
            }

            writer.WriteBoolean("add_generation_prompt"u8, true);
            bool kwargs = root.TryGetProperty(OpenAICompatibleChatClient.TemplateKwargsField, out var given) && given.ValueKind == JsonValueKind.Object;
            bool effort = root.TryGetProperty("reasoning_effort"u8, out var word) && word.ValueKind == JsonValueKind.String;
            if (kwargs || effort)
            {
                writer.WriteStartObject(OpenAICompatibleChatClient.TemplateKwargsField);
                if (kwargs)
                {
                    foreach (var pair in given.EnumerateObject().Where(p => !effort || !p.NameEquals("reasoning_effort"u8)))
                    {
                        pair.WriteTo(writer);
                    }
                }

                if (effort)
                {
                    writer.WritePropertyName("reasoning_effort"u8);
                    word.WriteTo(writer);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>llama.cpp's answer, <c>{"object":"response.input_tokens","input_tokens":11}</c>; null for anything else.</summary>
    internal static long? InputTokens(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("input_tokens"u8, out var tokens)
                && tokens.ValueKind == JsonValueKind.Number && tokens.TryGetInt64(out long count) && count > 0 ? count : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Keeps the one request's body and answers an empty reply; nothing leaves the process.</summary>
    private sealed class BodyKeeper : HttpMessageHandler
    {
        private const string EmptyReply = """{"id":"none","object":"chat.completion","created":0,"model":"none","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":""}}]}""";

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = request.Content is { } content ? await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false) : null;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(EmptyReply, Encoding.UTF8, "application/json"), RequestMessage = request };
        }
    }
}
