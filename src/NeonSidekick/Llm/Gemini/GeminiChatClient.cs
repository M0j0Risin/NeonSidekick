using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Anthropic;

namespace NeonSidekick.Llm.Gemini;

/// <summary>
/// Gemini's own <see cref="IChatClient"/> over the Interactions API (2026-12-11, the hosted-providers plan's section 11; the user's call
/// 2026-11-25 over Google's OpenAI-compatible endpoint, which is beta and partly undocumented): one streamed <c>POST {base}/interactions</c> per
/// request, written by <see cref="GeminiRequest"/> and read by <see cref="GeminiStream"/>, the other native clients' shape. Its own transport
/// follows no redirect.
///
/// <para>One retry for 429, 500, 502 and 503 (and a busy kind the stream reports first) before anything streamed, after Google's
/// <c>Retry-After</c> capped at <see cref="AnthropicChatClient.MaxRetryDelay"/>; never for a spent quota, a model with no free quota or a wait
/// past the cap. One resend without earlier thinking (its calls as text) when Google refuses the thinking sent back, and one without
/// <c>thinking_level</c> when it refuses the level, none sent from then on. Every other failure is a <see cref="GeminiApiException"/>.</para>
/// </summary>
public sealed class GeminiChatClient : IChatClient, IReasoningClient
{
    private const string Category = "Llm";

    private readonly HttpClient _http;
    private readonly HttpClient? _ownedHttpClient;
    private readonly TimeProvider _time;
    private readonly Uri _url;
    private bool _noLevel;

    /// <param name="endpoint">Gemini's endpoint, its key Gemini's own (<see cref="ApiKeys.For"/>).</param>
    /// <param name="requestTimeout">Per-request ceiling on an owned transport.</param>
    /// <param name="httpClient">Optional transport; tests pass one over a stub handler. It stays the caller's.</param>
    /// <param name="time">The clock the retry waits on; tests pass a manual one.</param>
    public GeminiChatClient(LlmEndpoint endpoint, TimeSpan requestTimeout, HttpClient? httpClient = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (string.IsNullOrWhiteSpace(endpoint.ModelId))
        {
            throw new ArgumentException("Model id must not be blank.", nameof(endpoint));
        }

        if (requestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(requestTimeout), requestTimeout, "The request timeout must be positive.");
        }

        var v1 = LlmEndpoint.NormalizeBaseUrl(endpoint.BaseUrl);
        Endpoint = endpoint with { BaseUrl = v1, ApiKey = endpoint.ApiKey?.Trim() ?? "" };
        _url = GeminiApi.InteractionsUrl(v1);
        _time = time ?? TimeProvider.System;
        if (httpClient is null)
        {
            _ownedHttpClient = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = requestTimeout };
            _http = _ownedHttpClient;
        }
        else
        {
            _http = httpClient;
        }
    }

    /// <summary>The endpoint in use, its base URL normalized.</summary>
    public LlmEndpoint Endpoint { get; }

    /// <inheritdoc/>
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var list = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        var send = new SendState();
        var toolNames = AnthropicChatClient.ToolNames(options?.Tools);
        for (int attempt = 0; ; attempt++)
        {
            var reader = new GeminiStream(Endpoint.ModelId, toolNames);
            using var response = await SendAsync(list, options, send, cancellationToken).ConfigureAwait(false);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var lines = new StreamReader(stream, Encoding.UTF8);
            string? eventName = null;
            var data = new StringBuilder();
            bool again = false;
            while (true)
            {
                string? line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                bool end = line is null;
                IEnumerable<ChatResponseUpdate> updates = [];
                if (end || line!.Length == 0)
                {
                    if (data.Length > 0)
                    {
                        try
                        {
                            updates = reader.Handle(eventName, data.ToString());
                        }
                        catch (GeminiApiException failed) when (!reader.Started && attempt == 0 && failed.IsTransient)
                        {
                            // Every model busy before a word came (an error event first): the one retry, after the default wait.
                            DiagnosticLog.Warn(Category, GeminiApiText.Retrying(failed.Status, AnthropicChatClient.DefaultRetryDelay));
                            await Task.Delay(AnthropicChatClient.DefaultRetryDelay, _time, cancellationToken).ConfigureAwait(false);
                            again = true;
                        }
                    }

                    eventName = null;
                    data.Clear();
                }
                else if (line.StartsWith("event:", StringComparison.Ordinal))
                {
                    eventName = line[6..].Trim();
                }
                else if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (data.Length > 0)
                    {
                        data.Append('\n');
                    }

                    data.Append(line.AsSpan(5).TrimStart());
                }

                if (again)
                {
                    break;
                }

                foreach (var update in updates)
                {
                    yield return update;
                }

                if (end)
                {
                    break;
                }
            }

            if (again)
            {
                continue;
            }

            if (!reader.Stopped)
            {
                throw new IOException(GeminiApiText.StreamCut);
            }

            yield break;
        }
    }

    private sealed class SendState
    {
        public bool RetriedBusy;
        public bool WithoutThinking;
    }

    private async Task<HttpResponseMessage> SendAsync(IReadOnlyList<ChatMessage> list, ChatOptions? options, SendState state, CancellationToken cancellationToken)
    {
        while (true)
        {
            byte[] body = GeminiRequest.Write(list, options, Endpoint.ModelId, state.WithoutThinking, _noLevel);
            using var request = new HttpRequestMessage(HttpMethod.Post, _url) { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            GeminiApi.AddHeaders(request, Endpoint.ApiKey);
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            int status = (int)response.StatusCode;
            string text;
            TimeSpan? after;
            using (response)
            {
                text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                after = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date is { } date ? date - _time.GetUtcNow() : null) : null;
            }

            var failure = Failure(status, text);
            // The body's RetryInfo wait when no header gave one (2026-12-13, review #8); past the cap it is a per-minute limit, not retried and not
            // called a spent quota (a spent day comes as quota_exceeded from its QuotaFailure).
            TimeSpan? bodyWait = after is null ? failure.RetryDelay : null;
            if (!state.RetriedBusy && status is 429 or 500 or 502 or 503 && failure.IsTransient
                && !(after is { } wait && wait > AnthropicChatClient.MaxRetryDelay && status == 429)
                && !(bodyWait is { } said && said > AnthropicChatClient.MaxRetryDelay))
            {
                state.RetriedBusy = true;
                var delay = after is { } given ? (given < TimeSpan.Zero ? TimeSpan.Zero : given > AnthropicChatClient.MaxRetryDelay ? AnthropicChatClient.MaxRetryDelay : given)
                    : bodyWait ?? AnthropicChatClient.DefaultRetryDelay;
                DiagnosticLog.Warn(Category, GeminiApiText.Retrying(status, delay));
                await Task.Delay(delay, _time, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (status == 400 && !_noLevel && text.Contains("Thinking level", StringComparison.OrdinalIgnoreCase) && !ContextOverflowMatch.IsOverflowText(text))
            {
                _noLevel = true;
                DiagnosticLog.Warn(Category, GeminiApiText.LevelDropped(Endpoint.ModelId));
                continue;
            }

            if (status == 400 && !state.WithoutThinking && IsThoughtRefusal(text))
            {
                byte[] plain = GeminiRequest.Write(list, options, Endpoint.ModelId, withoutThinking: true, _noLevel);
                if (!plain.AsSpan().SequenceEqual(body))
                {
                    state.WithoutThinking = true;
                    DiagnosticLog.Warn(Category, GeminiApiText.ThoughtsDropped);
                    continue;
                }
            }

            if (status == 429 && after is { } past && past > AnthropicChatClient.MaxRetryDelay)
            {
                throw new GeminiApiException(status, "quota_exceeded", failure.Detail);   // a wait to the daily reset: a spent quota
            }

            throw failure;
        }
    }

    /// <summary>A 400 naming a thought or a signature, never an overflow's text: the one resend without earlier thinking answers it.</summary>
    internal static bool IsThoughtRefusal(string body) =>
        (body.Contains("thought", StringComparison.OrdinalIgnoreCase) || body.Contains("signature", StringComparison.OrdinalIgnoreCase))
        && !ContextOverflowMatch.IsOverflowText(body);

    /// <summary>
    /// An error body as a <see cref="GeminiApiException"/>: either shape Google sends (<c>{"error":{"code":"invalid_request",…}}</c>, or
    /// <c>{"error":{"code":403,…,"status":"PERMISSION_DENIED"}}</c>, sometimes in an array), the bad key's <c>API_KEY_INVALID</c> reason kept.
    /// </summary>
    internal static GeminiApiException Failure(int status, string text)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            var root = document.RootElement;
            if (root.ValueKind == System.Text.Json.JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                root = root[0];
            }

            if (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("error"u8, out var error))
            {
                var read = GeminiStream.Error(error, status, Assistant.ServerMessage(text));
                return text.Contains("API_KEY_INVALID", StringComparison.Ordinal)
                    ? new GeminiApiException(status, "API_KEY_INVALID", read.Detail) { RetryDelay = read.RetryDelay }
                    : new GeminiApiException(status, read.ErrorType, read.Detail) { RetryDelay = read.RetryDelay };
            }
        }
        catch (System.Text.Json.JsonException)
        {
        }

        return new GeminiApiException(status, "error", Assistant.ServerMessage(text));
    }

    /// <summary>The model's levels, by its rules (2026-12-25); not known once it refused its level and answers at its own default.</summary>
    public ReasoningChoices? ReasoningChoices => _noLevel ? null : Llm.ReasoningChoices.Of(GeminiModelRules.For(Endpoint.ModelId));

    /// <inheritdoc/>
    public Task<ReasoningChoices?> LearnReasoningAsync(CancellationToken cancellationToken) => Task.FromResult(ReasoningChoices);

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(ChatClientMetadata))
        {
            return new ChatClientMetadata("gemini", Endpoint.BaseUrl, Endpoint.ModelId);
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc/>
    public void Dispose() => _ownedHttpClient?.Dispose();

    /// <summary>The status a <see cref="GeminiApiException"/> reports, for the error lines.</summary>
    internal static string Status(GeminiApiException failure) =>
        failure.Status > 0 ? "HTTP " + failure.Status.ToString(CultureInfo.InvariantCulture) : failure.ErrorType;
}
