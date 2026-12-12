using System.Text.Json.Nodes;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;

namespace NeonSidekick.Tests;

/// <summary>
/// The hosted providers' error lines (2026-12-11, the hosted-providers plan's section 7): the key step built from the table, a provider's refused key
/// naming only its tab, OpenRouter's 403 and 402, the free-model limits, OpenRouter's wrapped errors unwrapped, and the over-128-tools line.
/// </summary>
public class HostedErrorTextTests
{
    [Fact]
    public void TheKeyStep_NamesEveryFrontierTab()
    {
        Assert.EndsWith("(/settings › Frontier › Anthropic, OpenAI, Gemini or OpenRouter for theirs).", ModelErrorText.KeyNextStep, StringComparison.Ordinal);
    }

    [Fact]
    public void AHostedFailure_ReadsByItsStatus_AKeyNamingOnlyItsTab()
    {
        var key = ModelErrorText.Readable(new HostedApiException("openrouter", 401, null, "No auth credentials found"))!;
        Assert.Equal(HostedText.KeyRefused(HostedProviders.OpenRouter, "No auth credentials found"), key);
        Assert.Contains(HostedText.TabPath(HostedProviders.OpenRouter), key, StringComparison.Ordinal);
        Assert.DoesNotContain("Anthropic", key, StringComparison.Ordinal);
        Assert.Equal(HostedText.Forbidden(HostedProviders.OpenRouter, "flagged"), ModelErrorText.Readable(new HostedApiException("openrouter", 403, null, "flagged")));
        Assert.Equal(HostedText.NoCredit("needs 300 credits"), ModelErrorText.Readable(new HostedApiException("openrouter", 402, null, "needs 300 credits")));
        Assert.True(ModelErrorText.IsTransient(new HostedApiException("openrouter", 0, "provider_overloaded", "busy")));
        Assert.False(ModelErrorText.IsTransient(new HostedApiException("openrouter", 400, "invalid_request", "bad")));
        // A spent quota is never transient (2026-12-12 review #9): the free tier's day, or insufficient_quota; a plain rate limit still is.
        Assert.False(ModelErrorText.IsTransient(new HostedApiException("openrouter", 429, "rate_limit_exceeded", "Rate limit exceeded: free-models-per-day.")));
        Assert.False(ModelErrorText.IsTransient(new HostedApiException("openrouter", 429, "insufficient_quota", "quota")));
        Assert.True(ModelErrorText.IsTransient(new HostedApiException("openrouter", 429, "rate_limit_exceeded", "Rate limit exceeded: free-models-per-min.")));
        Assert.True(ModelErrorText.IsTransient(new IOException(HostedRepairStream.StreamCutMessage)));
    }

    [Fact]
    public void OpenRoutersWrappedError_IsReadFromItsRaw_EveryShape()
    {
        var json = ErrorBody.Parse("{\"error\":{\"code\":400,\"message\":\"Provider returned error\",\"metadata\":{\"raw\":\"{\\\"error\\\":{\\\"message\\\":\\\"This model's maximum context length is 8192 tokens\\\",\\\"type\\\":\\\"invalid_request_error\\\"}}\",\"provider_name\":\"X\"}}}")!;
        Assert.Equal("This model's maximum context length is 8192 tokens", json.Message);
        var text = ErrorBody.Parse("{\"error\":{\"code\":400,\"message\":\"Provider returned error\",\"metadata\":{\"raw\":\"Google: Requests ending with a function call are not allowed\"}}}")!;
        Assert.Equal("Google: Requests ending with a function call are not allowed", text.Message);
        var kind = ErrorBody.Parse("{\"error\":{\"code\":400,\"message\":\"too long\",\"metadata\":{\"error_type\":\"context_length_exceeded\"}}}")!;
        Assert.Equal("context_length_exceeded", kind.Type);
        Assert.Equal("upstream down", HostedErrors.Read(JsonNode.Parse("{\"code\":502,\"message\":\"Provider returned error\",\"metadata\":{\"raw\":\"Upstream: {\\\"error\\\":{\\\"message\\\":\\\"upstream down\\\"}}\"}}")).Message);
    }

    [Fact]
    public void TheFreeLimits_AndTheSharedPool_SayWhatTheyAre()
    {
        Assert.Equal("The free models' daily limit is reached; it resets at 00:00 UTC. /model picks a paid one.", HostedText.FreeDay(new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero)));
        Assert.Contains("45s", HostedText.FreeMinute(TimeSpan.FromSeconds(45)), StringComparison.Ordinal);
        Assert.StartsWith(" Another model", HostedText.SharedPool, StringComparison.Ordinal);
        Assert.Contains("/private off", HostedText.PrivateNoProvider("No endpoints found matching your data policy"), StringComparison.Ordinal);
        Assert.Equal("196 tools were offered and some models take 128; /tools turns families off.", HostedText.ManyTools(196));
    }

    [Fact]
    public void TheManagersRefusal_NamesTheProvidersTab()
    {
        Assert.Contains(HostedText.TabPath(HostedProviders.OpenRouter), HostedText.UseItsTab(HostedProviders.OpenRouter), StringComparison.Ordinal);
        Assert.Contains(HostedText.TabPath(HostedProviders.Gemini), HostedText.UseItsTab(HostedProviders.Gemini), StringComparison.Ordinal);
    }
}
