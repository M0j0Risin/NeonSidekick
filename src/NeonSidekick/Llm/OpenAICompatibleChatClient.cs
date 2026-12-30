using System.Buffers;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace NeonSidekick.Llm;

/// <summary>
/// The production <see cref="IChatClient"/>: Microsoft.Extensions.AI over the OpenAI SDK, pointed
/// at an OpenAI-compatible server (LM Studio, vLLM, SGLang, llama.cpp, Ollama).
///
/// <para>The SDK serialises <c>ChatOptions.Tools</c> and parses streamed <c>tool_calls</c> back
/// into <see cref="FunctionCallContent"/> — fully reassembled, one final update per call — so the
/// turn loop never sees a fragment.</para>
/// </summary>
public sealed partial class OpenAICompatibleChatClient : IChatClient, IReasoningClient
{
    /// <summary>Non-null only when this instance created its own transport, and must dispose it.</summary>
    private readonly HttpClient? _ownedHttpClient;

    private readonly TimeSpan _requestTimeout;
    private readonly ChatClient _innerClient;

    /// <summary>The transport, the caller's or the owned one: the <c>/tokenize</c> request of a reasoning estimate goes over it too.</summary>
    private readonly HttpClient _http;

    /// <summary>The setting <c>Common › Thinking estimate</c>, read at each request (2026-09-29); null estimates nothing.</summary>
    private readonly Func<ReasoningEstimate>? _reasoningEstimate;

    /// <summary>Set once <c>/tokenize</c> failed: this client estimates by the characters from then on, asking no more.</summary>
    private bool _tokenizeUnavailable;

    // The MEAI wrapper is allocated once. AsIChatClient() returns a new wrapper on every call, so
    // caching it is what makes Dispose() and GetService() refer to the object this class owns.
    private readonly IChatClient _wrapped;

    /// <summary>The endpoint actually in use, base URL normalised to <c>/v1</c>.</summary>
    public LlmEndpoint Endpoint { get; }

    /// <summary>
    /// The per-request ceiling in force on the transport.
    ///
    /// <para>Exposed because "the setting was saved" and "the setting is in force" are different
    /// claims. Applied twice: as <see cref="HttpClient.Timeout"/> on an owned transport,
    /// and as the SDK's <c>NetworkTimeout</c> on every path — the SDK's own default (~100 s) would
    /// otherwise cap a request the user had allowed to run longer.</para>
    /// </summary>
    internal TimeSpan AppliedRequestTimeout => _requestTimeout;

    /// <summary>
    /// How long an idle connection stays in the owned transport's pool (2026-12-17, the Mac pass): under uvicorn's 5 s keep-alive, the server
    /// SGLang and vLLM run on. .NET's own minute let a request reuse a connection the server was closing at that very moment: a botchat with no
    /// voice waits *Botchat reading pause* (5 s by default) between replies on one connection, and 5 of 12 requests sent 5 s apart failed at
    /// once as <c>ResponseEnded</c> ("the connection was dropped"), none at 4 s or 6 s. .NET drops an idle connection by a sweep about once a
    /// second, never as it is reused (a 300 ms limit still reused one after 1 s), so 3 s keeps a second clear of the 5 even when the sweep is
    /// late; a tool loop's next request, sooner than that, keeps its connection. Past this a request opens a fresh connection: a connect's
    /// milliseconds on a home network, a TLS handshake on a hosted one. No retry instead, since a resent request may be generated twice.
    /// </summary>
    internal static readonly TimeSpan IdleConnectionLimit = TimeSpan.FromSeconds(3);

    /// <summary>The owned transport: <paramref name="requestTimeout"/> as its ceiling, idle connections dropped after <paramref name="idleLimit"/>.</summary>
    internal static HttpClient Transport(TimeSpan requestTimeout, TimeSpan idleLimit) =>
        new(new SocketsHttpHandler { PooledConnectionIdleTimeout = idleLimit }) { Timeout = requestTimeout };

    /// <summary>Whether this instance owns (and will dispose) its <see cref="HttpClient"/>.</summary>
    internal bool OwnsTransport => _ownedHttpClient is not null;

    /// <param name="endpoint">Where to post; the base URL is normalised to <c>/v1</c>.</param>
    /// <param name="requestTimeout">Per-request ceiling, already interlocked by <see cref="LlmTimeouts.Resolve"/>.</param>
    /// <param name="httpClient">Optional transport. Tests pass one over a stub handler; it stays the caller's to dispose.</param>
    /// <param name="reasoningEstimate">How a reasoning count the server did not report is estimated (<see cref="ReasoningEstimates"/>), read at each request; null estimates nothing.</param>
    /// <param name="hosted">A hosted provider's wire (2026-12-11, the hosted-providers plan's section 6): its request shape, response repairs and one
    /// retry (<see cref="Hosted.HostedShape"/>); null for every other server.</param>
    /// <param name="time">The clock the hosted wire's retry waits on; the system's when null.</param>
    public OpenAICompatibleChatClient(LlmEndpoint endpoint, TimeSpan requestTimeout, HttpClient? httpClient = null, Func<ReasoningEstimate>? reasoningEstimate = null,
        Hosted.HostedShape? hosted = null, TimeProvider? time = null)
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

        // The wire URL (2026-09-29): the embedded model's sentinel base names it, its loopback LiveUrl is where it listens.
        var v1 = LlmEndpoint.NormalizeBaseUrl(endpoint.WireUrl);
        var key = string.IsNullOrWhiteSpace(endpoint.ApiKey) ? LlmEndpoint.DefaultApiKey : endpoint.ApiKey.Trim();
        Endpoint = endpoint.LiveUrl is null ? endpoint with { BaseUrl = v1, ApiKey = key } : endpoint with { LiveUrl = v1, ApiKey = key };
        _requestTimeout = requestTimeout;

        var options = new OpenAIClientOptions
        {
            Endpoint = v1,
            NetworkTimeout = requestTimeout,

            // One attempt per request. The SDK default retries three times with back-off, which
            // (a) turns a refused connection into a six-second wait and a four-way repeated error,
            // and (b) multiplies the request ceiling: four attempts at 75 s each outlive the 90 s
            // turn budget the ceiling exists to stay under. A transient failure surfaces as a
            // Notice and the user resends; that is cheaper than a silent five-minute stall.
            RetryPolicy = hosted is null ? new ClientRetryPolicy(maxRetries: 0) : new Hosted.HostedRetry(hosted.Row, time),
        };

        if (hosted is not null)
        {
            // Per call, outside the retry: only a successful response's content is swapped for a repairing reader (2026-12-11).
            options.AddPolicy(new Hosted.HostedRepairPolicy(hosted.Row), PipelinePosition.PerCall);
        }

        if (httpClient is not null)
        {
            options.Transport = new HttpClientPipelineTransport(httpClient);
        }
        else
        {
            // Fixed for the life of the transport, which is why the request ceiling is
            // restart-scoped while the turn budget can be applied live.
            _ownedHttpClient = Transport(requestTimeout, IdleConnectionLimit);
            options.Transport = new HttpClientPipelineTransport(_ownedHttpClient);
        }

        _innerClient = new ChatClient(Endpoint.ModelId, new ApiKeyCredential(key), options);
        _wrapped = _innerClient.AsIChatClient();
        _http = httpClient ?? _ownedHttpClient!;
        _reasoningEstimate = reasoningEstimate;
        _hosted = hosted;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc/>
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (_hosted is not null)
        {
            return await HostedResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        }

        options = await WithTemplateEffortAsync(options, cancellationToken).ConfigureAwait(false);
        var response = await _wrapped.GetResponseAsync(WithReasoningBack(WithCallArguments(ConversationHistory.DocumentsAsText(messages)), PreservesThinking(options)), WithRawFields(options), cancellationToken).ConfigureAwait(false);
        if (response.Usage is { } usage)
        {
            var thinking = new StringBuilder();
            var tags = new ThinkTagFilter();
            foreach (var content in response.Messages.SelectMany(m => m.Contents))
            {
                if (content is TextReasoningContent reasoning)
                {
                    thinking.Append(reasoning.Text);
                }
                else if (content is TextContent { Text.Length: > 0 } text)
                {
                    tags.Push(text.Text);
                    thinking.Append(tags.TakeThinking());
                }
            }

            await FillReasoningEstimateAsync(usage, thinking, cancellationToken).ConfigureAwait(false);
        }

        return response;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (_hosted is not null)
        {
            await foreach (var hostedUpdate in HostedStreamingAsync(messages, options, cancellationToken).ConfigureAwait(false))
            {
                yield return hostedUpdate;
            }

            yield break;
        }

        // This request's thinking (2026-09-29), for a reasoning count the server leaves out: the reasoning field's text,
        // and what a server left in <think> tags (a filter of its own that only watches; the update goes on unchanged).
        var thinking = new StringBuilder();
        ThinkTagFilter? tags = null;
        options = await WithTemplateEffortAsync(options, cancellationToken).ConfigureAwait(false);
        // An attached PDF goes as its text (2026-10-14, the PDF plan's phase 3): the adapter would send a file part this wire's servers refuse.
        await foreach (var update in _wrapped.GetStreamingResponseAsync(WithReasoningBack(WithCallArguments(ConversationHistory.DocumentsAsText(messages)), PreservesThinking(options)), WithRawFields(options), cancellationToken).ConfigureAwait(false))
        {
            FillTopLevelReasoningTokens(update);
            FillReasoningField(update);
            foreach (var content in update.Contents)
            {
                if (content is TextReasoningContent reasoning)
                {
                    thinking.Append(reasoning.Text);
                }
                else if (content is TextContent { Text.Length: > 0 } text)
                {
                    tags ??= new ThinkTagFilter();
                    tags.Push(text.Text);
                    thinking.Append(tags.TakeThinking());
                }
            }

            foreach (var content in update.Contents)
            {
                if (content is UsageContent usage)
                {
                    await FillReasoningEstimateAsync(usage.Details, thinking, cancellationToken).ConfigureAwait(false);
                }
            }

            yield return update;
        }
    }

    /// <summary>
    /// The <see cref="UsageDetails.AdditionalCounts"/> key that marks <see cref="UsageDetails.ReasoningTokenCount"/> as this
    /// client's guess, not a count (2026-09-29); <see cref="TokenUsage.From"/> reads it into <see cref="TokenUsage.ReasoningEstimated"/>.
    /// Only the characters' ÷ 4 guess carries it since 2026-12-07 (the user's pick): an answered <c>/tokenize</c> count is exact, so it shows plain.
    /// </summary>
    public const string ReasoningEstimatedKey = "neon.reasoning_estimated";

    /// <summary>How long the <c>/tokenize</c> request of a reasoning estimate may take before the characters stand in.</summary>
    internal static readonly TimeSpan TokenizeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The reasoning count of <paramref name="details"/> estimated from <paramref name="thinking"/> (2026-09-29, the setting
    /// <c>Common › Thinking estimate</c>) when the server reported none — llama.cpp and Ollama stream the thinking but do not
    /// count it — and marked with <see cref="ReasoningEstimatedKey"/> when it is the characters' guess (an answered <c>/tokenize</c> count is
    /// not marked, 2026-12-07). A reported count, <c>0</c> included, is left alone, and so is a request that streamed no thinking.
    /// </summary>
    private async Task FillReasoningEstimateAsync(UsageDetails details, StringBuilder thinking, CancellationToken cancellationToken)
    {
        if (details.ReasoningTokenCount is not null || thinking.Length == 0 || _reasoningEstimate?.Invoke() is not { } mode || mode == ReasoningEstimate.Off)
        {
            return;
        }

        var (count, exact) = await EstimateReasoningAsync(thinking.ToString(), mode, cancellationToken).ConfigureAwait(false);
        details.ReasoningTokenCount = count;
        if (!exact)
        {
            details.AdditionalCounts ??= new AdditionalPropertiesDictionary<long>();
            details.AdditionalCounts[ReasoningEstimatedKey] = 1;
        }
    }

    /// <summary>
    /// The token count of <paramref name="thinking"/>: under <see cref="ReasoningEstimate.Tokenize"/>, on a server whose tokenizer the app may ask
    /// (<see cref="OwnTokenizer"/>), its <c>POST /tokenize</c> on the server's root (the live URL for the embedded
    /// LLM, with the endpoint's key), without the special tokens; else, or when that does not answer, the characters over
    /// <see cref="ConversationCompactor.CharsPerToken"/>, rounded up. A <c>/tokenize</c> the server doesn't have (404, 405, 501, or a 2xx
    /// without tokens) is not asked again by this client; a transient failure only this once. <c>Exact</c> says the count is the tokenizer's
    /// (2026-12-07): only the characters' guess is marked <c>~</c>.
    /// </summary>
    internal async Task<(long Count, bool Exact)> EstimateReasoningAsync(string thinking, ReasoningEstimate mode, CancellationToken cancellationToken)
    {
        // 2026-12-08, review fix #7: the thinking and the key go to /tokenize only on a server known to be the user's own kind; any other,
        // hosted ones above all, gets the characters' guess and is never sent the text. vLLM and SGLang too since 2026-12-25 (the user's call).
        if (mode == ReasoningEstimate.Tokenize && !_tokenizeUnavailable && OwnTokenizer)
        {
            var url = ContextLengthProbe.Under(LlmEndpoint.RootUrl(Endpoint.WireUrl), "tokenize");
            var reply = await NativeRequest.ReadAsync(_http, url, Endpoint.ApiKey, TokenizeTimeout, "Llm", cancellationToken, LlamaServer ? TokenizeBody(thinking) : CountBody(Endpoint.ModelId, thinking)).ConfigureAwait(false);
            if (TokenCount(reply.Text) is { } counted)
            {
                return (counted, true);
            }

            // 2026-12-08, review fix #99: only a server that says it has no /tokenize (404, 405, 501) or answers a 2xx without tokens
            // is never asked again; a timeout, a reset or a 503 is this call's characters alone, and the next asks again.
            if (!cancellationToken.IsCancellationRequested && HasNoRoute(reply))
            {
                _tokenizeUnavailable = true;
                DiagnosticLog.Debug("Llm", $"{url} did not count the thinking; estimating it by its characters from now on.");
            }
        }

        return (CharacterEstimate(thinking), false);
    }

    /// <summary>A server that says it has no such route (404, 405, 501), or answers a 2xx the caller couldn't read: never asked again.</summary>
    private static bool HasNoRoute(NativeRequest.NativeReply reply) => reply.Status is 404 or 405 or 501 or (>= 200 and < 300);

    /// <summary>The embedded server, or one detected as llama.cpp (<see cref="LlamaCpp"/>): <c>/props</c> lists its template's levels.</summary>
    private bool LlamaServer => EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(Endpoint.BaseUrl) || LlamaCpp;

    /// <summary>
    /// A vLLM or SGLang server (2026-12-25): one of the app's Docker servers, or one whose model list says so (<see cref="LlmEndpoint.OwnedBy"/>).
    /// Its <c>/tokenize</c> takes a conversation, so it says what its template does with each level (<see cref="TokenizedEfforts"/>).
    /// </summary>
    private bool TokenizesMessages => !LlamaServer && !ApiKeys.IsHostedApi(Endpoint.BaseUrl)
        && (Docker.DockerEndpoint.IsDocker(Endpoint.BaseUrl) || LlmServer.TokenizesMessages(Endpoint.OwnedBy));

    /// <summary>
    /// Whether the conversation's own text may go to this server's tokenizer (2026-12-25, one rule for the thinking estimate, the mid-turn guard and
    /// <c>/usage</c>): the embedded server, a detected llama.cpp, a Docker server, vLLM or SGLang. LM Studio, Ollama, hosted APIs and servers the app
    /// doesn't recognize are never asked.
    /// </summary>
    internal bool OwnTokenizer => LlamaServer || TokenizesMessages;

    /// <summary>
    /// <see cref="CountTokensAsync"/> for a turn's own text (2026-12-25, the mid-turn guard): only where <see cref="OwnTokenizer"/>, and never again
    /// once the server said it has no <c>/tokenize</c>.
    /// </summary>
    internal Task<long?> CountOwnTokensAsync(string text, CancellationToken cancellationToken) =>
        OwnTokenizer && !_tokenizeUnavailable ? CountTokensAsync(text, cancellationToken) : Task.FromResult<long?>(null);

    /// <summary>
    /// The tokens of the whole request <paramref name="messages"/> and <paramref name="options"/> make, counted by the server and nothing generated
    /// (2026-12-25, <c>/usage</c> before a first reply; <see cref="RequestCount"/>), or null: not <see cref="OwnTokenizer"/>, no such route (not asked
    /// again by this client), or no answer. <c>Exact</c> is false where a picture's part is the app's own estimate: SGLang's <c>/tokenize</c> leaves
    /// pictures out (18 tokens against 81, the user's server).
    /// </summary>
    internal async Task<(long Count, bool Exact)?> CountRequestAsync(IReadOnlyList<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (!OwnTokenizer || _hosted is not null || Volatile.Read(ref _requestCountUnavailable))
        {
            return null;
        }

        options = await WithTemplateEffortAsync(options, cancellationToken).ConfigureAwait(false);
        string? body = await RequestCount.BodyAsync(Endpoint.ModelId, WithReasoningBack(WithCallArguments(ConversationHistory.DocumentsAsText(messages)), PreservesThinking(options)),
            WithRawFields(options), cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return null;
        }

        bool llama = LlamaServer;
        var url = llama ? ContextLengthProbe.Under(LlmEndpoint.NormalizeBaseUrl(Endpoint.WireUrl), RequestCount.LlamaRoute) : ContextLengthProbe.Under(LlmEndpoint.RootUrl(Endpoint.WireUrl), "tokenize");
        var reply = await NativeRequest.ReadAsync(_http, url, Endpoint.ApiKey, TokenizeTimeout, "Llm", cancellationToken, llama ? body : RequestCount.TokenizeBody(body)).ConfigureAwait(false);
        if ((llama ? RequestCount.InputTokens(reply.Text) : TokenCount(reply.Text)) is not (> 0 and { } counted))
        {
            if (!cancellationToken.IsCancellationRequested && HasNoRoute(reply))
            {
                Volatile.Write(ref _requestCountUnavailable, true);
            }

            return null;
        }

        long pictures = string.Equals(Endpoint.OwnedBy?.Trim(), LlmServer.SgLangOwner, StringComparison.OrdinalIgnoreCase)
            ? ConversationCompactor.Estimate(messages, messages.Count).PictureTokenCount : 0;
        return (counted + pictures, pictures == 0);
    }

    private bool _requestCountUnavailable;

    /// <summary>
    /// The tokens this server's own tokenizer makes of <paramref name="text"/> (2026-12-24, <c>/bench saturation</c> sizing its prompt before it is
    /// sent), or null when it has none to ask. <c>POST /tokenize</c> on the root as <see cref="EstimateReasoningAsync"/> asks it, in one body with both
    /// spellings (<see cref="CountBody"/>): llama.cpp's, and vLLM's and SGLang's; all three answer a <c>tokens</c> array. The array decides, never the
    /// status: LM Studio answers a route it lacks with a 200 and an <c>error</c>. Never sent to a hosted API. Unlike the thinking estimate it is not held
    /// to llama.cpp (2026-12-08): the only text is the caller's own filler, which the server is about to get whole anyway.
    /// </summary>
    internal async Task<long?> CountTokensAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (ApiKeys.IsHostedApi(Endpoint.BaseUrl))
        {
            return null;
        }

        var url = ContextLengthProbe.Under(LlmEndpoint.RootUrl(Endpoint.WireUrl), "tokenize");
        var reply = await NativeRequest.ReadAsync(_http, url, Endpoint.ApiKey, TokenizeTimeout, "Llm", cancellationToken, CountBody(Endpoint.ModelId, text)).ConfigureAwait(false);
        if (TokenCount(reply.Text) is > 0 and { } counted)
        {
            return counted;
        }

        if (OwnTokenizer && !cancellationToken.IsCancellationRequested && HasNoRoute(reply))
        {
            _tokenizeUnavailable = true;
        }

        return null;
    }

    /// <summary>
    /// <see cref="CountTokensAsync"/>'s body: <c>content</c> and <c>add_special</c> for llama.cpp, <c>model</c>, <c>prompt</c> and
    /// <c>add_special_tokens</c> for vLLM and SGLang; each ignores the names it doesn't know. The text alone, no BOS.
    /// </summary>
    internal static string CountBody(string model, string text)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model"u8, model);
            writer.WriteString("content"u8, text);
            writer.WriteString("prompt"u8, text);
            writer.WriteBoolean("add_special"u8, false);
            writer.WriteBoolean("add_special_tokens"u8, false);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Whether the server is llama.cpp (2026-12-08, review fix #7): set by the session once <c>/props</c> answered as llama.cpp's
    /// (<see cref="App.LlmSession"/>), so a reasoning estimate may ask its <c>/tokenize</c>. False until then; the embedded server needs none.
    /// </summary>
    public bool LlamaCpp
    {
        get => Volatile.Read(ref _llamaCpp);
        set => Volatile.Write(ref _llamaCpp, value);
    }

    private bool _llamaCpp;

    /// <summary>The template's efforts, from <c>/props</c> or <c>/tokenize</c>, asked once per client (<see cref="TemplateEffortsAsync"/>).</summary>
    private Task<TemplateEfforts?>? _efforts;

    /// <summary>The efforts whose snap was logged, so each says so once per client.</summary>
    private readonly HashSet<ReasoningEffort> _snapsSaid = [];

    /// <summary>
    /// <paramref name="options"/> with its reasoning effort as the chat template takes it (2026-12-10, the user's Qwen4 35B A3B on b13146 refused
    /// <c>medium</c> with a 400 on every turn): on the embedded server, a llama.cpp, and since 2026-12-25 a vLLM or SGLang (whose Qwen3.8 refused
    /// <c>high</c> the same way), a level the template doesn't take goes out as the nearest it does (<see cref="TemplateEfforts.Snap"/>), logged once.
    /// vLLM and SGLang also get thinking off without the word where the template refuses <c>none</c>, and <c>enable_thinking=true</c> where thinking is
    /// off by default. No effort, any other server, or one that doesn't say: as they came.
    /// </summary>
    internal async Task<ChatOptions?> WithTemplateEffortAsync(ChatOptions? options, CancellationToken cancellationToken)
    {
        if (options?.Reasoning is not { Effort: { } asked } reasoning || !(LlamaServer ? asked != ReasoningEffort.None : TokenizesMessages))
        {
            return options;
        }

        if (await TemplateEffortsAsync().WaitAsync(cancellationToken).ConfigureAwait(false) is not { } efforts)
        {
            return options;
        }

        var sent = efforts.Snap(asked);
        bool? thinking = sent == ReasoningEffort.None ? (efforts.OffWithoutWord ? false : null) : efforts.OnNeedsSwitch ? true : null;
        if (sent == asked && thinking is null)
        {
            return options;
        }

        if (sent != asked)
        {
            lock (_snapsSaid)
            {
                if (_snapsSaid.Add(asked))
                {
                    DiagnosticLog.Info("Llm", TurnText.EffortSnapped(ReasoningLevel.Name(asked), efforts.Levels, ReasoningLevel.Name(sent)));
                }
            }
        }

        var shaped = options.Clone();
        shaped.Reasoning = sent == ReasoningEffort.None && efforts.OffWithoutWord ? null : new ReasoningOptions { Effort = sent, Output = reasoning.Output };
        if (thinking is { } on)
        {
            shaped.AdditionalProperties = options.AdditionalProperties is { } own ? new AdditionalPropertiesDictionary(own) : [];
            shaped.AdditionalProperties[ThinkingSwitchKey] = on;
        }

        return shaped;
    }

    /// <summary>
    /// The levels as known now (2026-12-25): a hosted provider's by its model's facts, a refused <c>none</c> counted; else the template's once
    /// something asked for them (<see cref="LearnReasoningAsync"/>, or a turn), else what it was told (<see cref="TellReasoning"/>). Null while they aren't
    /// known: LM Studio, Ollama and servers the app doesn't recognize say nothing here themselves.
    /// </summary>
    public ReasoningChoices? ReasoningChoices
    {
        get
        {
            if (_hosted is not null)
            {
                return Llm.ReasoningChoices.OfOpenRouter(Endpoint.HostedFacts, _hosted.NoneRefused);
            }

            return Volatile.Read(ref _efforts) is { IsCompletedSuccessfully: true, Result: { } efforts } && efforts.Choices() is { } own ? own : Volatile.Read(ref _toldReasoning);
        }
    }

    private ReasoningChoices? _toldReasoning;

    /// <inheritdoc/>
    public void TellReasoning(ReasoningChoices choices) => Volatile.Write(ref _toldReasoning, choices);   // a hosted one never reads it

    /// <summary>Whether the server's word on them was kept, or there is nothing to ask; not after a timeout or its own failure, asked again later.</summary>
    public bool ReasoningFinal => _hosted is not null || !OwnTokenizer || Volatile.Read(ref _efforts) is { IsCompletedSuccessfully: true };

    /// <inheritdoc/>
    public async Task<ReasoningChoices?> LearnReasoningAsync(CancellationToken cancellationToken)
    {
        if (_hosted is null && OwnTokenizer)
        {
            _ = await TemplateEffortsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return ReasoningChoices;
    }

    /// <summary>
    /// The template's efforts, the first caller's read shared by the rest (llama.cpp's <c>/props</c>, or vLLM's and SGLang's <c>/tokenize</c>). Kept for the client's life only when the server answered
    /// for good: a 2xx (read or not), or a 404, 405 or 501 (no <c>/props</c> there); a timeout, a refused connection or another status is let
    /// go, so the next turn asks again (2026-12-11, review #6: one slow answer at the start snapped no effort for the whole connection).
    /// </summary>
    private Task<TemplateEfforts?> TemplateEffortsAsync()
    {
        if (Volatile.Read(ref _efforts) is { } asked)
        {
            return asked;
        }

        var source = new TaskCompletionSource<TemplateEfforts?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Interlocked.CompareExchange(ref _efforts, source.Task, null) is { } other)
        {
            return other;
        }

        _ = ReadTemplateEffortsAsync(source);
        return source.Task;
    }

    private async Task ReadTemplateEffortsAsync(TaskCompletionSource<TemplateEfforts?> source)
    {
        TemplateEfforts? efforts = null;
        bool keep = false;
        try
        {
            if (LlamaServer)
            {
                var url = ContextLengthProbe.Under(LlmEndpoint.RootUrl(Endpoint.WireUrl), "props");
                var reply = await NativeRequest.ReadAsync(_http, url, Endpoint.ApiKey, TokenizeTimeout, "Llm", CancellationToken.None).ConfigureAwait(false);
                keep = reply.Status is >= 200 and < 300 or 404 or 405 or 501;
                efforts = TemplateEfforts.Parse(reply.Text);
            }
            else
            {
                (efforts, keep) = await ReadTokenizedEffortsAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            if (!keep)
            {
                _ = Interlocked.CompareExchange(ref _efforts, null, source.Task);   // asked again by the next turn
            }

            source.TrySetResult(efforts);
        }
    }

    // The plain prompt first: a server with no /tokenize for a conversation is asked that one thing only. Then the switch both ways, and the levels as a
    // turn sends them, so with the switch on where thinking is off by default (2026-12-26, the review's #14).
    private async Task<(TemplateEfforts? Efforts, bool Keep)> ReadTokenizedEffortsAsync()
    {
        var url = ContextLengthProbe.Under(LlmEndpoint.RootUrl(Endpoint.WireUrl), "tokenize");
        async Task<TokenizedEfforts.Answer> AskAsync(bool? thinking, string? effort) => TokenizedEfforts.Read(await NativeRequest.ReadAsync(
            _http, url, Endpoint.ApiKey, TokenizeTimeout, "Llm", CancellationToken.None, TokenizedEfforts.Body(Endpoint.ModelId, thinking, effort)).ConfigureAwait(false));

        var plain = await AskAsync(null, null).ConfigureAwait(false);
        if (plain.Tokens is null)
        {
            return (null, plain.Final);
        }

        var offAsk = AskAsync(false, "none");
        var on = await AskAsync(true, null).ConfigureAwait(false);
        var off = await offAsk.ConfigureAwait(false);
        if (TokenizedEfforts.Unanswered(on))
        {
            return (null, on.Final);
        }

        var offAloneAsk = off.Refused ? AskAsync(false, null) : null;
        bool? switched = TokenizedEfforts.NeedsSwitch(plain, on) ? true : null;
        var levels = await Task.WhenAll(TokenizedEfforts.Asked.Select(level => AskAsync(switched, level))).ConfigureAwait(false);
        var offAlone = offAloneAsk is null ? null : await offAloneAsk.ConfigureAwait(false);
        var efforts = TokenizedEfforts.Efforts(plain, off, offAlone, on, levels);
        return (efforts, efforts is not null || (off.Final && on.Final && offAlone is null or { Final: true } && levels.All(l => l.Final)));
    }

    /// <summary>The characters' estimate: the length over <see cref="ConversationCompactor.CharsPerToken"/>, rounded up.</summary>
    internal static long CharacterEstimate(string thinking) =>
        (thinking.Length + ConversationCompactor.CharsPerToken - 1) / ConversationCompactor.CharsPerToken;

    /// <summary><c>{"content":…,"add_special":false,"parse_special":false}</c>: the text alone, no BOS, its tags as plain text.</summary>
    internal static string TokenizeBody(string text)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("content"u8, text);
            writer.WriteBoolean("add_special"u8, false);
            writer.WriteBoolean("parse_special"u8, false);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The length of <c>tokens</c> in a <c>/tokenize</c> answer, or null for anything else.</summary>
    internal static long? TokenCount(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(answer);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("tokens"u8, out var tokens)
                && tokens.ValueKind == JsonValueKind.Array
                    ? tokens.GetArrayLength()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The usage report's reasoning count from the shape the SDK does not model. The adapter maps
    /// OpenAI's <c>completion_tokens_details.reasoning_tokens</c> (LM Studio, vLLM) to
    /// <see cref="UsageDetails.ReasoningTokenCount"/> itself; SGLang puts <c>reasoning_tokens</c> at
    /// the top of <c>usage</c>, which the SDK keeps but names nowhere. Read only when the adapter
    /// left the count empty, so the nested shape wins where a server sends both.
    /// </summary>
    private static void FillTopLevelReasoningTokens(ChatResponseUpdate update)
    {
        foreach (var content in update.Contents)
        {
            if (content is UsageContent { Details.ReasoningTokenCount: null, RawRepresentation: ChatTokenUsage raw } usage)
            {
                usage.Details.ReasoningTokenCount = TopLevelReasoningTokens(raw);
            }
        }
    }

    /// <summary>
    /// SGLang's <c>usage.reasoning_tokens</c>, or null. The SDK keeps a property it does not know and
    /// writes it back through its <see cref="IJsonModel{T}"/> contract, so the report is written out
    /// again and scanned for the field at depth one — the nested <c>completion_tokens_details</c>
    /// object has one of the same name a level down. The SDK's <c>Patch</c> accessor would answer the
    /// same question, but it is gated behind an experimental diagnostic and this project suppresses nothing.
    /// </summary>
    internal static long? TopLevelReasoningTokens(ChatTokenUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ((IJsonModel<ChatTokenUsage>)usage).Write(writer, ModelReaderWriterOptions.Json);
        }

        var reader = new Utf8JsonReader(buffer.WrittenSpan);
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && reader.ValueTextEquals(ReasoningTokensProperty))
            {
                return reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long count) ? count : null;
            }
        }

        return null;
    }

    /// <summary>The top-level field SGLang reports the thinking's share of the completion under.</summary>
    internal static ReadOnlySpan<byte> ReasoningTokensProperty => "reasoning_tokens"u8;

    /// <summary>
    /// The thinking from the field the adapter does not read (2026-09-26, with thinking shown in the
    /// transcript). The adapter maps <c>delta.reasoning_content</c> (SGLang, LM Studio, older vLLM) to
    /// <see cref="TextReasoningContent"/> itself; newer vLLM and Ollama stream <c>delta.reasoning</c>
    /// instead, which the SDK keeps but names nowhere. Looked for only in an update that carries no
    /// text and no reasoning already — a thinking chunk carries neither — so the adapter's mapping
    /// wins where a server sends both, and a reply's chunks are never written out again.
    /// </summary>
    private static void FillReasoningField(ChatResponseUpdate update)
    {
        if (update.RawRepresentation is not StreamingChatCompletionUpdate raw
            || update.Contents.Any(c => c is TextReasoningContent || c is TextContent { Text.Length: > 0 }))
        {
            return;
        }

        if (DeltaReasoning(raw) is { Length: > 0 } reasoning)
        {
            update.Contents.Add(new TextReasoningContent(reasoning));
        }
    }

    /// <summary>
    /// <c>choices[0].delta.reasoning</c> of one streamed chunk as a string, or null. Written out
    /// through the SDK's <see cref="IJsonModel{T}"/> contract, as <see cref="TopLevelReasoningTokens"/>
    /// does, and read back as a document: the chunk is small.
    /// </summary>
    internal static string? DeltaReasoning(StreamingChatCompletionUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ((IJsonModel<StreamingChatCompletionUpdate>)update).Write(writer, ModelReaderWriterOptions.Json);
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.TryGetProperty("choices"u8, out var choices)
            && choices.ValueKind == JsonValueKind.Array
            && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("delta"u8, out var delta)
            && delta.ValueKind == JsonValueKind.Object
            && delta.TryGetProperty(ReasoningProperty, out var reasoning)
            && reasoning.ValueKind == JsonValueKind.String
                ? reasoning.GetString()
                : null;
    }

    /// <summary>The delta field newer vLLM and Ollama stream thinking under.</summary>
    internal static ReadOnlySpan<byte> ReasoningProperty => "reasoning"u8;

    /// <summary>
    /// The <see cref="ChatOptions.AdditionalProperties"/> key <see cref="Assistant.PreserveThinking"/> sets (2026-09-28,
    /// the setting <c>Common › Preserve thinking</c>): send every turn's thinking back, not only the turn in flight's, and ask
    /// the chat template to keep it (<see cref="WithRawFields"/>). Read here and taken off the options before the
    /// adapter sees them; the Anthropic API client ignores it.
    /// </summary>
    public const string PreserveThinkingKey = "neonsidekick.preserve_thinking";

    /// <summary>Whether <paramref name="options"/> carries <see cref="PreserveThinkingKey"/> set to true.</summary>
    internal static bool PreservesThinking(ChatOptions? options) =>
        options?.AdditionalProperties is { } properties && properties.TryGetValue(PreserveThinkingKey, out object? on) && on is true;

    /// <summary>
    /// The <see cref="ChatOptions.AdditionalProperties"/> key <see cref="LlmSampling.ApplyTo"/> sets (2026-09-28, the setting
    /// <c>Common › Sampling</c>): the request's <see cref="LlmSampling"/>, whose top_k, min_p, repetition penalty and extra body
    /// have no slot in the OpenAI schema and go out as raw fields (<see cref="WithRawFields"/>). Read here and taken off
    /// the options before the adapter sees them; the Anthropic API client ignores it.
    /// </summary>
    public const string SamplingKey = "neonsidekick.sampling";

    /// <summary>
    /// The <see cref="ChatOptions.AdditionalProperties"/> key <see cref="WithTemplateEffortAsync"/> sets (2026-12-25): <c>enable_thinking</c> as this
    /// template needs it, true beside a level or false in place of the word <c>none</c>. Taken off the options before the adapter sees them.
    /// </summary>
    internal const string ThinkingSwitchKey = "neonsidekick.enable_thinking";

    /// <summary>The request field a JSON-schema <see cref="ChatOptions.ResponseFormat"/> is written under (<see cref="RawFieldsJson"/>, 2026-09-28).</summary>
    public const string ResponseFormatField = "response_format";

    /// <summary>The request field the template switches go under, and the one extra-body field merged rather than written as it is.</summary>
    public const string TemplateKwargsField = "chat_template_kwargs";

    /// <summary>The <see cref="LlmSampling"/> <paramref name="options"/> carries under <see cref="SamplingKey"/>, or null.</summary>
    internal static LlmSampling? SamplingOf(ChatOptions? options) =>
        options?.AdditionalProperties is { } properties && properties.TryGetValue(SamplingKey, out object? sampling) ? sampling as LlmSampling : null;

    /// <summary>
    /// The server-specific request shaping, the fields the adapter has no slot for. <see cref="ChatOptions.Reasoning"/>
    /// goes out as <c>reasoning_effort</c> through the adapter on its own; but a Qwen-style chat template (vLLM, SGLang,
    /// llama.cpp) ignores that field and switches thinking off only through <c>chat_template_kwargs.enable_thinking=false</c>.
    /// So <see cref="ReasoningEffort.None"/> hands the adapter a pre-built <see cref="ChatCompletionOptions"/> carrying the
    /// kwarg (the adapter overlays tools, the effort and the standard sampling fields on it afterwards). <see cref="PreserveThinkingKey"/>
    /// (2026-09-28) adds <c>preserve_thinking=true</c> (Qwen3.6: the template renders the thinking of earlier turns too,
    /// where it drops them by default) and <c>clear_thinking=false</c> (GLM's name for the same switch) to the same object.
    /// <see cref="SamplingKey"/> (later on 2026-09-28, <c>Common › Sampling</c>) adds top_k, min_p, the repetition penalty and
    /// the extra body (<see cref="RawFieldsJson"/>). A JSON-schema <see cref="ChatOptions.ResponseFormat"/> (2026-09-28,
    /// <c>/bench</c>'s structured-output tests) goes the same way, written as it came: the adapter's own mapping reshapes the
    /// schema for OpenAI's strict mode (<c>minimum</c> moved into a <c>description</c>, found on the published exe) and sends
    /// no <c>strict</c>, where llama.cpp, vLLM and SGLang compile the schema's keywords into their grammar and LLMTester
    /// sends it verbatim. Servers and templates that know none of these ignore them. A caller-supplied factory is left
    /// alone; with nothing to add, the options pass through as they came, the keys only taken off.
    /// </summary>
    internal static ChatOptions? WithRawFields(ChatOptions? options)
    {
        if (options is null)
        {
            return null;
        }

        bool preserve = PreservesThinking(options);
        bool? switched = options.AdditionalProperties is { } own && own.TryGetValue(ThinkingSwitchKey, out object? value) ? value as bool? : null;
        bool off = options.Reasoning?.Effort == ReasoningEffort.None || switched == false;
        bool on = !off && switched == true;
        var sampling = SamplingOf(options);
        bool keyed = options.AdditionalProperties is { } properties
            && (properties.ContainsKey(PreserveThinkingKey) || properties.ContainsKey(SamplingKey) || properties.ContainsKey(ThinkingSwitchKey));
        var schema = options.ResponseFormat is ChatResponseFormatJson { Schema: not null } requested ? requested : null;
        bool raw = (off || on || preserve || sampling is { HasRawFields: true } || schema is not null) && options.RawRepresentationFactory is null;
        if (!keyed && !raw)
        {
            return options;
        }

        var shaped = options.Clone();
        if (keyed)
        {
            var rest = new AdditionalPropertiesDictionary();
            foreach (var (key, kept) in options.AdditionalProperties!)
            {
                if (key is not PreserveThinkingKey and not SamplingKey and not ThinkingSwitchKey)
                {
                    rest[key] = kept;
                }
            }

            shaped.AdditionalProperties = rest.Count > 0 ? rest : null;
        }

        if (raw)
        {
            byte[] json = RawFieldsJson(off, preserve, sampling, schema, on);
            if (schema is not null)
            {
                shaped.ResponseFormat = null;   // written above as it came; the adapter would reshape it
            }

            shaped.RawRepresentationFactory = _ =>
            {
                var reader = new Utf8JsonReader(json);
                return ((IJsonModel<ChatCompletionOptions>)new ChatCompletionOptions()).Create(ref reader, ModelReaderWriterOptions.Json);
            };
        }

        return shaped;
    }

    /// <summary>
    /// The pre-built request's JSON. The extra body's fields first, as they are; then <c>top_k</c>, <c>min_p</c> and the
    /// repetition penalty under both its names (<c>repetition_penalty</c> for vLLM and SGLang, <c>repeat_penalty</c> for
    /// llama.cpp and LM Studio: each server ignores the name it does not know, so no server is told apart); then
    /// <c>{"chat_template_kwargs":{…}}</c> with the extra body's own kwargs, then <c>enable_thinking=false</c> for
    /// <paramref name="thinkingOff"/> (<c>true</c> for <paramref name="thinkingOn"/>, 2026-12-25) and <c>preserve_thinking=true, clear_thinking=false</c> for <paramref name="preserve"/>
    /// — the app's switches win a key the extra body names too. Read through the SDK's own <see cref="IJsonModel{T}"/>
    /// contract: a property the model does not know is kept and written back on the request. The SDK's <c>Patch</c>
    /// accessor would say the same thing, but it is gated behind an experimental diagnostic and this project suppresses
    /// nothing. Pinned by the wire tests.
    /// </summary>
    internal static byte[] RawFieldsJson(bool thinkingOff, bool preserve, LlmSampling? sampling, ChatResponseFormatJson? format = null, bool thinkingOn = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            JsonElement? extraKwargs = null;
            if (sampling is not null)
            {
                foreach (var (name, value) in sampling.Extra)
                {
                    if (name == TemplateKwargsField)
                    {
                        extraKwargs = value;
                        continue;
                    }

                    if (format is not null && name == ResponseFormatField)
                    {
                        continue;   // the request's own schema wins
                    }

                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                }

                if (sampling.TopK is { } topK)
                {
                    writer.WriteNumber("top_k"u8, topK);
                }

                if (sampling.MinP is { } minP)
                {
                    writer.WriteNumber("min_p"u8, minP);
                }

                if (sampling.RepetitionPenalty is { } repetition)
                {
                    writer.WriteNumber("repetition_penalty"u8, repetition);
                    writer.WriteNumber("repeat_penalty"u8, repetition);
                }
            }

            if (format is { Schema: { } schema })
            {
                // {"type":"json_schema","json_schema":{"name":…,"strict":true,"schema":…}}: LLMTester's shape, strict as it sends it.
                writer.WriteStartObject(ResponseFormatField);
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

            if (thinkingOff || thinkingOn || preserve || extraKwargs is not null)
            {
                writer.WriteStartObject(TemplateKwargsField);
                if (extraKwargs is { } kwargs)
                {
                    foreach (var property in kwargs.EnumerateObject())
                    {
                        bool ours = ((thinkingOff || thinkingOn) && property.NameEquals("enable_thinking"u8))
                            || (preserve && (property.NameEquals("preserve_thinking"u8) || property.NameEquals("clear_thinking"u8)));
                        if (!ours)
                        {
                            property.WriteTo(writer);
                        }
                    }
                }

                if (thinkingOff || thinkingOn)
                {
                    writer.WriteBoolean("enable_thinking"u8, !thinkingOff);
                }

                if (preserve)
                {
                    writer.WriteBoolean("preserve_thinking"u8, true);
                    writer.WriteBoolean("clear_thinking"u8, false);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// The model's thinking back on its own messages (2026-09-28, the user's question: "what about preserve thinking?").
    /// The history keeps a reply's thinking as <see cref="TextReasoningContent"/>, but the adapter writes no field for it,
    /// so every request went out without it — the thinking of the turn's earlier tool steps included, which a Qwen3
    /// template renders back by default and DeepSeek and Kimi expect. So an assistant message with thinking in the turn in
    /// flight (after <see cref="ConversationHistory.InFlightStart"/>), or in any turn with <paramref name="preserveAll"/>,
    /// goes out as a clone whose <see cref="ChatMessage.RawRepresentation"/> is the SDK's own message built here with
    /// <c>reasoning_content</c> beside its text and calls: the adapter passes a raw message through as it is. A block
    /// carrying <see cref="TextReasoningContent.ProtectedData"/> is the Anthropic API's or the OpenAI API's and is not this wire's. Every other
    /// message is untouched, and the history's own messages are never changed.
    /// </summary>
    internal static IEnumerable<ChatMessage> WithReasoningBack(IEnumerable<ChatMessage> messages, bool preserveAll)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var list = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        int inFlight = preserveAll ? -1 : ConversationHistory.InFlightStart(list);
        List<ChatMessage>? shaped = null;
        for (int i = 0; i < list.Count; i++)
        {
            var message = list[i];
            if (i > inFlight && message.Role == ChatRole.Assistant && message.RawRepresentation is not OpenAI.Chat.ChatMessage
                && ThinkingOf(message) is { Length: > 0 } thinking)
            {
                shaped ??= list.Take(i).ToList();
                var clone = message.Clone();
                clone.RawRepresentation = AssistantWithThinking(message, thinking);
                shaped.Add(clone);
            }
            else
            {
                shaped?.Add(message);
            }
        }

        return shaped ?? list;
    }

    /// <summary>
    /// A call whose arguments never parsed goes out as <c>{}</c> (2026-10-18, a gap chain's log: the model ran out of context
    /// mid-way through <c>present_plan</c>'s arguments, M.E.AI kept the call with null <see cref="FunctionCallContent.Arguments"/>,
    /// and the next message's request said <c>"arguments":"null"</c>, which SGLang refuses with HTTP 400 "Assistant tool call
    /// function.arguments must be a JSON object", ending the chain). In the turn in flight a call with thinking was already safe,
    /// since <see cref="AssistantWithThinking"/> writes its arguments through <see cref="Assistant.SerializeArguments"/>; once
    /// the turn had settled, or with no thinking at all, the message went through the adapter, which writes <c>null</c>. So an
    /// assistant message holding such a call goes out as a clone with a new contents list, the call an empty dictionary and
    /// its <see cref="ChatMessage.RawRepresentation"/> cleared (a raw SDK message would go out as it is, as in
    /// <see cref="ConversationCompactor"/>'s stubs). The fix sits at the wire because every history reaches it: the chat's,
    /// bots', advisors', reflections' and a restored session's. The history's own messages are never changed (the stored
    /// session already writes <c>{}</c>, and the parse error stays on the original call); with nothing to change the same list
    /// comes back.
    /// </summary>
    internal static IEnumerable<ChatMessage> WithCallArguments(IEnumerable<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var list = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        List<ChatMessage>? shaped = null;
        for (int i = 0; i < list.Count; i++)
        {
            var message = list[i];
            if (message.Role == ChatRole.Assistant && message.Contents.Any(c => c is FunctionCallContent { Arguments: null }))
            {
                shaped ??= list.Take(i).ToList();
                var clone = message.Clone();
                clone.Contents = message.Contents
                    .Select(c => c is FunctionCallContent { Arguments: null } call
                        ? new FunctionCallContent(call.CallId, call.Name, new Dictionary<string, object?>()) { InformationalOnly = call.InformationalOnly }
                        : c)
                    .ToList();
                clone.RawRepresentation = null;
                shaped.Add(clone);
            }
            else
            {
                shaped?.Add(message);
            }
        }

        return shaped ?? list;
    }

    /// <summary>The unsigned thinking of <paramref name="message"/>, joined; empty when it has none.</summary>
    private static string ThinkingOf(ChatMessage message) =>
        string.Concat(message.Contents.OfType<TextReasoningContent>().Where(r => r.ProtectedData is null).Select(r => r.Text));

    /// <summary>
    /// <paramref name="message"/> as the SDK's assistant message plus <c>reasoning_content</c>: its text as one string
    /// (none when it has only calls), its calls as <c>tool_calls</c> with the arguments' JSON
    /// (<see cref="Assistant.SerializeArguments"/>), the adapter's own shape for both. A message with neither text nor calls (a reply that was
    /// only thinking) goes out with <c>"content": ""</c> (2026-11-30, the log of a <c>/loop</c> on the embedded model: such a reply went back as
    /// role and <c>reasoning_content</c> alone, and llama.cpp refused every later request with "Assistant message must contain either
    /// 'content' or 'tool_calls'!"; it checks the keys, so an empty content counts).
    /// </summary>
    internal static OpenAI.Chat.ChatMessage AssistantWithThinking(ChatMessage message, string thinking)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("role"u8, "assistant"u8);
            string text = string.Concat(message.Contents.OfType<TextContent>().Select(t => t.Text));
            var calls = message.Contents.OfType<FunctionCallContent>().ToList();
            if (text.Length > 0 || calls.Count == 0)
            {
                writer.WriteString("content"u8, text);
            }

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

            writer.WriteString(ReasoningContentProperty, thinking);
            writer.WriteEndObject();
        }

        var reader = new Utf8JsonReader(buffer.WrittenSpan);
        return ((IJsonModel<OpenAI.Chat.ChatMessage>)new AssistantChatMessage("")).Create(ref reader, ModelReaderWriterOptions.Json)
            ?? throw new InvalidOperationException("The SDK read no assistant message back.");
    }

    /// <summary>The message field the thinking goes back under: what Qwen and GLM templates read, and what llama.cpp, SGLang and vLLM take.</summary>
    internal static ReadOnlySpan<byte> ReasoningContentProperty => "reasoning_content"u8;

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        // Its own type too (2026-12-24): a caller holding a wrapper (UseTracker) reaches CountTokensAsync through it.
        if (serviceKey is null && (serviceType == typeof(IChatClient) || serviceType == typeof(OpenAICompatibleChatClient) || serviceType == typeof(IReasoningClient)))
        {
            return this;
        }

        return _wrapped.GetService(serviceType, serviceKey);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _wrapped.Dispose();

        // Only ours to dispose. A caller-supplied HttpClient belongs to the caller — tests reuse
        // one across several clients.
        _ownedHttpClient?.Dispose();
    }
}
