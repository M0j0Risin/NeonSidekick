using System.Net;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The hosted providers' model lists (2026-12-11, the hosted-providers plan's section 5): OpenRouter's <c>/models/user</c> and Gemini's pages,
/// filtered to the chat models the app can drive, ordered for the picker, each model's window and facts read from the same body, never another's.
/// </summary>
public class HostedModelsTests
{
    /// <summary>A trimmed <c>/models/user</c> answer, shaped as the live list read on 2026-12-11.</summary>
    private const string OpenRouterList = """
        { "data": [
          { "id": "anthropic/claude-haiku-5.5", "context_length": 200000, "top_provider": { "context_length": 200000 },
            "pricing": { "prompt": "0.000001", "completion": "0.000005" }, "architecture": { "input_modalities": ["text", "image"], "output_modalities": ["text"] },
            "supported_parameters": ["tools", "reasoning", "structured_outputs"], "reasoning": { "mandatory": false, "supported_efforts": ["high", "medium", "low"] },
            "endpoints": ["/api/v1/chat/completions", "/api/v1/messages"] },
          { "id": "openrouter/auto", "context_length": 2000000, "pricing": { "prompt": "-1", "completion": "-1" },
            "architecture": { "output_modalities": ["text", "image"] }, "supported_parameters": [] },
          { "id": "openrouter/fusion", "supported_parameters": ["tools"] },
          { "id": "openrouter/free", "context_length": 128000, "pricing": { "prompt": "0", "completion": "0" } },
          { "id": "meta/muse-ember-1.1:free", "context_length": 65536, "top_provider": { "context_length": 32768 },
            "pricing": { "prompt": "0", "completion": "0" }, "architecture": { "input_modalities": ["text"], "output_modalities": ["text"] },
            "supported_parameters": ["tools", "reasoning"], "reasoning": { "mandatory": true, "supported_efforts": ["max", "low", "minimal"] } },
          { "id": "x/batchy:batch", "supported_parameters": ["tools"] },
          { "id": "x/no-tools", "supported_parameters": ["temperature"] },
          { "id": "x/painter", "supported_parameters": ["tools"], "architecture": { "output_modalities": ["image"] } },
          { "id": "x/batch-only", "supported_parameters": ["tools"], "endpoints": ["/api/v1/batches"] },
          { "id": "upstage/solar-mini-4-5", "context_length": 32000, "pricing": { "prompt": "0.00000001", "completion": "0.00000004" },
            "supported_parameters": ["tools", "top_k", "min_p"] }
        ] }
        """;

    /// <summary><c>created</c> is read through UnixTime, a non-number or out-of-range one skipped (2026-12-13, Item #1); AllFacts and Notes agree.</summary>
    [Fact]
    public void Created_IsRead_AndAllFactsAndNotesAgree()
    {
        const string List = """{ "data": [ { "id": "a/new", "created": 1790000000 }, { "id": "a/text", "created": "soon" }, { "id": "a/huge", "created": 99999999999999 } ] }""";
        var facts = HostedModels.AllFacts(HostedProviders.OpenRouter, List);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_790_000_000), facts["a/new"].Created);
        Assert.Null(facts["a/text"].Created);
        Assert.Null(facts["a/huge"].Created);

        var all = HostedModels.AllFacts(HostedProviders.OpenRouter, OpenRouterList);
        var notes = HostedModels.Notes(HostedProviders.OpenRouter, OpenRouterList);
        Assert.All(all, pair => Assert.Equal(HostedText.ModelNote(HostedProviders.OpenRouter, pair.Value), notes(pair.Key)));
        Assert.Null(notes("not/listed"));
        Assert.Empty(HostedModels.AllFacts(HostedProviders.OpenRouter, "not json"));
    }

    private static string GeminiPage(string? next, params string[] names) =>
        "{ \"models\": [" + string.Join(", ", names.Select(n =>
            $$"""{ "name": "models/{{n}}", "inputTokenLimit": 1048576, "thinking": true, "supportedGenerationMethods": ["generateContent", "countTokens"] }""")) + "]"
        + (next is null ? "" : ", \"nextPageToken\": \"" + next + "\"") + " }";

    [Fact]
    public void OpenRouter_KeepsTheChatModelsTheAppCanDrive_AutoFirst()
    {
        Assert.Equal(["openrouter/auto", "anthropic/claude-haiku-5.5", "openrouter/free", "meta/muse-ember-1.1:free", "upstage/solar-mini-4-5"],
            HostedModels.ChatModels(HostedProviders.OpenRouter, OpenRouterList));
        Assert.Empty(HostedModels.ChatModels(HostedProviders.OpenRouter, "not json"));
        Assert.Equal("https://openrouter.ai/api/v1/models/user", HostedModels.ListUrl(HostedProviders.OpenRouter, HostedProviders.OpenRouter.BaseUrl).AbsoluteUri);
    }

    [Fact]
    public void OpenRouter_Facts_AreTheModelsOwn_NeverAnothers()
    {
        var row = HostedProviders.OpenRouter;
        var haiku = HostedModels.Facts(row, OpenRouterList, "anthropic/claude-haiku-5.5");
        Assert.Equal(new ContextLength(200_000, ContextLengthProbe.ContextLengthSource), haiku.Window);
        Assert.True(haiku.Reasons);
        Assert.False(haiku.Mandatory);
        Assert.Equal(["high", "medium", "low"], haiku.Efforts);
        Assert.True(haiku.Pictures);
        Assert.True(haiku.Takes("structured_outputs"));
        Assert.Equal("$1.00 in · $5.00 out per M tokens · 200k context", HostedText.ModelNote(row, haiku));

        var muse = HostedModels.Facts(row, OpenRouterList, "meta/muse-ember-1.1:free");   // an exact :free wins over its base
        Assert.Equal(new ContextLength(32_768, ContextLengthProbe.TopProviderContextSource), muse.Window);   // the smaller figure
        Assert.True(muse.Mandatory);
        Assert.False(muse.Pictures);
        Assert.Equal("free · 33k context", HostedText.ModelNote(row, muse));

        var nitro = HostedModels.Facts(row, OpenRouterList, "anthropic/claude-haiku-5.5:nitro");   // a routing suffix: the id before it
        Assert.Equal((haiku.Window, haiku.PromptPrice, haiku.Pictures), (nitro.Window, nitro.PromptPrice, nitro.Pictures));
        Assert.Equal(haiku.Efforts, nitro.Efforts);

        var unknown = HostedModels.Facts(row, OpenRouterList, "someone/else");   // the list lacks it: the fallback, no facts lent
        Assert.Equal(new ContextLength(131_072, ContextLengthProbe.ProviderDefaultSource), unknown.Window);
        Assert.False(unknown.Reasons);
        Assert.Null(unknown.Pictures);
        Assert.Null(unknown.Parameters);
        Assert.False(unknown.Takes("tools"));

        var auto = HostedModels.Facts(row, OpenRouterList, HostedModels.AutoModel);
        Assert.Equal(new ContextLength(131_072, ContextLengthProbe.ProviderDefaultSource), auto.Window);   // not the 2,000,000 it lists
        Assert.Equal("price set by the model it picks · 131k context", HostedText.ModelNote(row, auto));
        Assert.Equal("$0.01 in · $0.04 out per M tokens · 32k context", HostedText.ModelNote(row, HostedModels.Facts(row, OpenRouterList, "upstage/solar-mini-4-5")));
        Assert.Equal("$0.0036", HostedText.PerMillion(0.0000000036m));
        Assert.Equal("1M", HostedText.Window(1_048_576));
        Assert.Equal("1.5M", HostedText.Window(1_500_000));

        var notes = HostedModels.Notes(row, OpenRouterList);
        Assert.Equal("$1.00 in · $5.00 out per M tokens · 200k context", notes("anthropic/claude-haiku-5.5"));
        Assert.Null(notes("typed/by-hand"));   // a typed id keeps the plain footer
        Assert.Equal(new UI.MenuFooter("x\nfree · 33k context", SettingsMenu.ModelInUseNote) { KeepLines = true }, SettingsMenu.ModelFooter("x", inUse: true, "free · 33k context"));
        Assert.Equal(new UI.MenuFooter("x"), SettingsMenu.ModelFooter("x", inUse: false));
        Assert.Equal("1M context · " + SettingsMenu.ModelInUseNote, ChatScreen.WebModelNote("1M context", inUse: true));
        Assert.Null(ChatScreen.WebModelNote(null, inUse: false));
        Assert.Equal("openrouter/auto", ModelNames.Short("openrouter/auto"));   // never a bare "auto"
        Assert.Equal("claude-haiku-5.5", ModelNames.Short("anthropic/claude-haiku-5.5"));
    }

    [Fact]
    public void Gemini_KeepsItsChatModels_TheNewestPlainFlashFirst_PrefixStripped()
    {
        string body = HostedModels.JoinPages([
            GeminiPage("p2", "gemini-2.5-pro", "gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-2.5-flash-image", "embedding-001"),
            GeminiPage(null, "gemini-3.8-flash", "gemini-4-hydrogen", "gemini-3.1-flash-live", "gemini-flash-latest"),
        ]);

        Assert.Equal(["gemini-3.8-flash", "gemini-2.5-pro", "gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-4-hydrogen", "gemini-flash-latest"],
            HostedModels.ChatModels(HostedProviders.Gemini, body));
        var facts = HostedModels.Facts(HostedProviders.Gemini, body, "gemini-4-hydrogen");
        Assert.Equal(new ContextLength(1_048_576, ContextLengthProbe.InputTokenLimitSource), facts.Window);
        Assert.True(facts.Reasons);
        Assert.Null(facts.PromptPrice);
        Assert.Equal("1M context", HostedText.ModelNote(HostedProviders.Gemini, facts));
        Assert.Equal("p2", HostedModels.NextPageToken(GeminiPage("p2")));
        Assert.Null(HostedModels.NextPageToken(GeminiPage(null)));
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000&pageToken=a%2Bb",
            HostedModels.ListUrl(HostedProviders.Gemini, new Uri("https://generativelanguage.googleapis.com/v1beta"), "a+b").AbsoluteUri);
    }

    /// <summary>A later Gemini page that throws keeps the pages read (2026-12-13, review #18): Exists, with page one's models, never Missing.</summary>
    [Fact]
    public async Task TheProbe_AGeminiPageThatThrows_KeepsThePagesRead()
    {
        var http = new StubHttpMessageHandler()
            .Map("https://generativelanguage.googleapis.com/v1/models", (request, _) => request.RequestUri!.Query.Contains("pageToken=p2", StringComparison.Ordinal)
                ? throw new HttpRequestException("reset")
                : Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, GeminiPage("p2", "gemini-3.5-flash-lite"))));
        var probe = new LlmEndpointProbe(new HttpClient(http), TimeSpan.FromSeconds(5));

        var gemini = await probe.ProbeAsync(HostedProviders.Gemini.BaseUrl, "gm-key", CancellationToken.None);

        Assert.True(gemini.Exists);
        Assert.Equal(["gemini-3.5-flash-lite"], gemini.ModelIds);
    }

    [Fact]
    public async Task TheProbe_AsksEachProvider_WithItsOwnKeyHeader_AndJoinsGeminisPages()
    {
        var http = new StubHttpMessageHandler()
            .Map("https://openrouter.ai/api/v1/models/user", HttpStatusCode.OK, OpenRouterList)
            .Map("https://generativelanguage.googleapis.com/v1/models", (request, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK,
                request.RequestUri!.Query.Contains("pageToken=p2", StringComparison.Ordinal) ? GeminiPage(null, "gemini-3.8-flash") : GeminiPage("p2", "gemini-3.5-flash-lite"))));
        var seen = new List<HttpRequestMessage>();
        var probe = new LlmEndpointProbe(new HttpClient(new Recording(http, seen)), TimeSpan.FromSeconds(5));

        var openRouter = await probe.ProbeAsync(new Uri("https://openrouter.ai"), "sk-or", CancellationToken.None);
        Assert.True(openRouter.Exists);
        Assert.Equal("5 chat models", openRouter.Detail);
        Assert.Equal("Bearer sk-or", seen[0].Headers.Authorization?.ToString());

        var gemini = await probe.ProbeAsync(HostedProviders.Gemini.BaseUrl, "gm-key", CancellationToken.None);
        Assert.Equal(["gemini-3.8-flash", "gemini-3.5-flash-lite"], gemini.ModelIds);
        Assert.All(seen.Skip(1), r =>
        {
            Assert.Null(r.Headers.Authorization);
            Assert.Equal("gm-key", Assert.Single(r.Headers.GetValues("x-goog-api-key")));
            Assert.DoesNotContain("key=", r.RequestUri!.Query, StringComparison.Ordinal);
        });
        Assert.Equal(3, seen.Count);   // both of Gemini's pages
        Assert.Equal(OpenRouterList, probe.LastList(HostedProviders.OpenRouter));

        var endpoint = LlmEndpointProbe.Endpoint(LlmServer.From(HostedProviders.OpenRouter.BaseUrl, openRouter), "sk-or", configuredModel: null, configured: true);
        Assert.Equal(HostedModels.AutoModel, endpoint.ModelId);
        Assert.Equal(new ContextLength(131_072, ContextLengthProbe.ProviderDefaultSource), endpoint.PublishedContextLength);
        Assert.NotNull(endpoint.HostedFacts);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", "401 on /api/v1/models/user; check OpenRouter API key", true)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}", "400 on /v1/models; check Gemini API key", true)]
    [InlineData(HttpStatusCode.NotFound, "", "404 on /api/v1/models/user", false)]
    public async Task AKeyRefused_NamesTheRowsKey_AndNoOtherAnswer_SaysNotCompatible(HttpStatusCode status, string body, string detail, bool exists)
    {
        bool gemini = detail.Contains("Gemini", StringComparison.Ordinal);
        var row = gemini ? HostedProviders.Gemini : HostedProviders.OpenRouter;
        var http = new StubHttpMessageHandler().Map(row.BaseUrl.AbsoluteUri, status, body);
        var probe = new LlmEndpointProbe(new HttpClient(http), TimeSpan.FromSeconds(5));

        var result = await probe.ProbeAsync(row.BaseUrl, "bad", CancellationToken.None);

        Assert.Equal(detail, result.Detail);
        Assert.Equal(exists, result.Exists);
        Assert.Equal(exists, result.NeedsKey);
    }

    [Fact]
    public void TheHostedCeiling_IsTenSeconds_ForEveryHostedApi()
    {
        var probe = new LlmEndpointProbe(new HttpClient(), TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(10), probe.CeilingFor(HostedProviders.OpenRouter.BaseUrl));
        Assert.Equal(TimeSpan.FromSeconds(10), probe.CeilingFor(HostedProviders.Gemini.BaseUrl));
        Assert.Equal(TimeSpan.FromSeconds(3), probe.CeilingFor(new Uri("http://127.0.0.1:8080/v1")));
    }

    /// <summary>Copies each request's headers before the stub answers, so a test can read them after the call.</summary>
    private sealed class Recording(HttpMessageHandler inner, List<HttpRequestMessage> seen) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var copy = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
            {
                copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            seen.Add(copy);
            return base.SendAsync(request, cancellationToken);
        }
    }
}
