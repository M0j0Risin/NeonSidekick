using System.Text.Json;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The hosted provider table (2026-12-11, the hosted-providers plan): Gemini and OpenRouter as Frontier servers, each with its own key that never
/// reaches another host, one <see cref="AppSettingsData.HostedApis"/> setting the two tabs read and write.
/// </summary>
public class HostedProvidersTests
{
    [Fact]
    public void TheTable_GeminiThenOpenRouter_EachRowItsOwn()
    {
        Assert.Equal(["gemini", "openrouter"], HostedProviders.All.Select(row => row.Id));   // Gemini first everywhere (the user's call, 2026-12-11)
        Assert.All(HostedProviders.All, row =>
        {
            Assert.Equal(row.Host, row.BaseUrl.Host);
            Assert.Equal(Uri.UriSchemeHttps, row.BaseUrl.Scheme);
            Assert.EndsWith("/v1", row.BaseUrl.AbsolutePath);
            Assert.True(TextCells.Width(row.ServerName) + 2 <= SettingsMenu.ServerNameWidth, row.ServerName);
            Assert.Equal(row.Title, SettingsMenu.TabTitles[(int)row.Tab]);
            Assert.Equal([row.EnabledField, row.KeyField], SettingsMenu.TabFields[(int)row.Tab]);
            Assert.Same(row, HostedProviders.For(row.BaseUrl));
            Assert.Same(row, HostedProviders.ById(row.Id.ToUpperInvariant()));
            Assert.Same(row, HostedProviders.ByTab(row.Tab));
            Assert.Same(row, HostedProviders.ByField(row.KeyField));
        });
        Assert.Equal(4, HostedProviders.All.SelectMany(row => new[] { row.ApiVariable, row.KeyVariable }).Distinct().Count());
        Assert.Equal(4, HostedProviders.All.SelectMany(row => new[] { row.EnabledField, row.KeyField }).Distinct().Count());
        Assert.Equal(["Google Gemini", "OpenRouter"], HostedProviders.All.Select(row => row.ServerName));
        Assert.Equal(["NEONSIDEKICK_GEMINI_API", "NEONSIDEKICK_GEMINI_API_KEY", "NEONSIDEKICK_OPENROUTER_API", "NEONSIDEKICK_OPENROUTER_API_KEY"],
            HostedProviders.All.SelectMany(row => new[] { row.ApiVariable, row.KeyVariable }));
        Assert.Null(HostedProviders.For("https://openrouter.ai.example/api/v1"));
        Assert.Null(HostedProviders.For("not a url"));
        Assert.Null(HostedProviders.For((string?)null));
        Assert.True(ApiKeys.IsHostedApi(new Uri("https://OPENROUTER.ai/api/v1")));
        Assert.True(ApiKeys.IsHostedApi("https://generativelanguage.googleapis.com/v1beta"));
        Assert.False(ApiKeys.IsHostedApi("http://127.0.0.1:8080/v1"));
        Assert.True(ApiKeys.TakesDocuments(HostedProviders.Gemini.BaseUrl));   // Gemini's own client sends a PDF part; the compatible client can't
        Assert.False(ApiKeys.TakesDocuments(HostedProviders.OpenRouter.BaseUrl));
        Assert.True(ApiKeys.TakesDocuments(OpenAIApi.BaseUrl));
    }

    [Theory]
    [InlineData("https://openrouter.ai/api/v1", "https://openrouter.ai/api/v1")]   // the row's own, unchanged
    [InlineData("https://openrouter.ai", "https://openrouter.ai/api/v1")]          // "/v1" appended would miss the real /api/v1
    [InlineData("http://openrouter.ai/v1/", "https://openrouter.ai/api/v1")]       // never in the clear
    [InlineData("https://generativelanguage.googleapis.com/v1", "https://generativelanguage.googleapis.com/v1")]
    [InlineData("generativelanguage.googleapis.com", "https://generativelanguage.googleapis.com/v1")]
    [InlineData("https://generativelanguage.googleapis.com/v1beta", "https://generativelanguage.googleapis.com/v1beta")]   // kept as typed, for the previews
    [InlineData("http://generativelanguage.googleapis.com/v1beta/", "https://generativelanguage.googleapis.com/v1beta")]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai", "https://generativelanguage.googleapis.com/v1")]
    public void A_TypedAddress_OnAProvidersHost_BecomesItsOwn(string typed, string expected)
    {
        string url = typed.Contains("://", StringComparison.Ordinal) ? typed : "https://" + typed;
        Assert.Equal(expected, LlmEndpoint.NormalizeBaseUrl(url).AbsoluteUri.TrimEnd('/'));
        Assert.Equal(expected, SelfHostedServers.Normalize(typed, addScheme: true).AbsoluteUri.TrimEnd('/'));
    }

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("gemini")]
    [InlineData("openrouter")]
    public void Keys_NeverCross_BetweenTheHostedApis_AndALocalServer(string which)
    {
        var data = new AppSettingsData
        {
            AnthropicApiKey = "claude-key",
            OpenAIApiKey = "openai-key",
            HostedApis = new() { ["gemini"] = new(true, "gemini-key"), ["OpenRouter"] = new(true, "openrouter-key") },   // an id in any case
            LlmApiKey = "variable-key",
            LlmServers = [new SelfHostedServer("http://127.0.0.1:1234/v1", ApiKey: "local-key")],
        };
        var (url, key) = which switch
        {
            "anthropic" => (ClaudeApi.BaseUrl, "claude-key"),
            "openai" => (OpenAIApi.BaseUrl, "openai-key"),
            "gemini" => (HostedProviders.Gemini.BaseUrl, "gemini-key"),
            _ => (HostedProviders.OpenRouter.BaseUrl, "openrouter-key"),
        };

        Assert.Equal(key, ApiKeys.For(data, url));
        // The variable never reaches a hosted host, even while its URL is the one in use.
        data.LlmUrl = url.AbsoluteUri;
        Assert.Equal(key, ApiKeys.For(data, url, chosen: true));
        // A saved self-hosted server gets only its entry's; the hosted keys never reach it.
        data.LlmUrl = "http://10.0.0.9:8000/v1";
        Assert.Equal("local-key", ApiKeys.For(data, new Uri("http://127.0.0.1:1234/v1")));
        // No key of its own: none, so the API's 401 says so.
        Assert.Equal("", ApiKeys.For(new AppSettingsData { LlmApiKey = "variable-key", LlmUrl = url.AbsoluteUri }, url));
    }

    [Fact]
    public void Offered_NeedsTheSwitch_AndAKeyThatReads()
    {
        var row = HostedProviders.OpenRouter;
        Assert.False(HostedProviders.Offered(new AppSettingsData(), row));
        Assert.False(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true) } }, row));
        Assert.False(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["openrouter"] = new(false, "k") } }, row));
        Assert.True(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true, "k") } }, row));
        Assert.False(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["openrouter"] = null! } }, row));   // a hand edit's null
        Assert.False(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true, "dpapi:not-ours") } }, row));   // unreadable: no key
        Assert.False(HostedProviders.Offered(new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, "k") } }, row));
    }

    [Fact]
    public void TheSetting_CopiesAsANewDictionary_RoundTrips_AndKeepsUnknownIds()
    {
        var source = new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, "a"), ["future"] = new(true, "z") } };
        var copy = AppSettings.Copy(source);
        Assert.NotSame(source.HostedApis, copy.HostedApis);
        Assert.Equal(new HostedApiEntry(true, "a"), HostedApis.Get(copy.HostedApis, "GEMINI"));

        var changed = HostedApis.With(copy.HostedApis, "Gemini", new HostedApiEntry(false, "b"));
        Assert.Equal(new HostedApiEntry(true, "a"), HostedApis.Get(copy.HostedApis, "gemini"));   // With never edits in place
        Assert.Equal(new HostedApiEntry(false, "b"), HostedApis.Get(changed, "gemini"));
        Assert.Equal(2, changed.Count);   // one entry per id, whatever its case; the unknown one kept

        string json = JsonSerializer.Serialize(source, SettingsJsonContext.Default.AppSettingsData);
        Assert.Contains("\"HostedApis\"", json);
        var back = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettingsData)!;
        Assert.Equal(new HostedApiEntry(true, "z"), HostedApis.Get(back.HostedApis, "future"));
        Assert.Equal(HostedApis.Off, HostedApis.Get(JsonSerializer.Deserialize("""{ "HostedApis": { "gemini": null } }""", SettingsJsonContext.Default.AppSettingsData)!.HostedApis, "gemini"));
        Assert.Equal(new HostedApiEntry(false, null), HostedApis.Get(JsonSerializer.Deserialize("""{ "HostedApis": { "gemini": { } } }""", SettingsJsonContext.Default.AppSettingsData)!.HostedApis, "gemini"));
    }

    [Fact]
    public void TheKeys_AreSecret_KeptOnAPlainReset_WithTheSwitchOff()
    {
        Assert.Equal(["HostedApis: " + SettingsDiff.Redacted], SettingsDiff.Changes(new AppSettingsData(), new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, "secret") } }));
        Assert.Contains(nameof(AppSettingsData.HostedApis), Profiles.ResetKeptSettings);

        var from = new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, "dpapi:g"), ["openrouter"] = new(false, "dpapi:o") } };
        var to = new AppSettingsData();
        Profiles.KeepOnReset(from, to);
        Assert.Equal(new HostedApiEntry(false, "dpapi:g"), HostedApis.Get(to.HostedApis, "gemini"));
        Assert.Equal(new HostedApiEntry(false, "dpapi:o"), HostedApis.Get(to.HostedApis, "openrouter"));
        Assert.True(HostedApis.Get(from.HostedApis, "gemini").On);   // the source untouched
    }

    [Fact]
    public void ProtectAtRest_EncryptsEveryEntrysPlainKey_UnknownIdsToo()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;   // DPAPI; the Keychain's twin is proven on a Mac
        }

        var data = new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, " plain-g "), ["future"] = new(false, "plain-z"), ["openrouter"] = new(true) } };
        var before = data.HostedApis;
        Assert.True(SettingsSecrets.ProtectAtRest(data));
        Assert.NotSame(before, data.HostedApis);   // replaced whole, never edited in place
        Assert.Equal(" plain-g ", before["gemini"].Key);
        Assert.StartsWith(Sql.WindowsCredentials.ProtectedPrefix, data.HostedApis!["gemini"].Key);
        Assert.StartsWith(Sql.WindowsCredentials.ProtectedPrefix, data.HostedApis["future"].Key);
        Assert.Equal("plain-g", HostedProviders.Key(data, HostedProviders.Gemini));
        Assert.True(data.HostedApis["gemini"].On);
        Assert.Null(data.HostedApis["openrouter"].Key);
        Assert.False(SettingsSecrets.ProtectAtRest(data));
    }

    [Fact]
    public void TheVariables_SetOnePartEach_AreWithheldFromChildren_AndNeverLogged()
    {
        var saved = new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true, "saved-key") } };
        var env = new EnvironmentOverrides(name => name switch
        {
            EnvironmentOverrides.OpenRouterApiKeyVariable => " env-key ",
            EnvironmentOverrides.GeminiApiVariable => "on",
            _ => null,
        });
        var effective = env.ApplyTo(saved);
        Assert.Equal(new HostedApiEntry(true, "env-key"), HostedApis.Get(effective.HostedApis, "openrouter"));   // the switch as saved
        Assert.Equal(new HostedApiEntry(true, null), HostedApis.Get(effective.HostedApis, "gemini"));
        Assert.Equal(new HostedApiEntry(true, "saved-key"), HostedApis.Get(saved.HostedApis, "openrouter"));   // the saved snapshot untouched
        Assert.Equal("NEONSIDEKICK_GEMINI_API=on, NEONSIDEKICK_OPENROUTER_API_KEY=" + EnvironmentOverrides.SecretSet, env.Describe());
        Assert.True(ChildEnvironment.IsWithheld(EnvironmentOverrides.GeminiApiKeyVariable));
        Assert.True(ChildEnvironment.IsWithheld(EnvironmentOverrides.OpenRouterApiKeyVariable));
        Assert.Equal(SettingsField.OpenRouterApiKey, EnvironmentOverrides.Fields[EnvironmentOverrides.OpenRouterApiKeyVariable]);
    }

    [Fact]
    public void ProfileKeys_MirrorEachKey_AndServers_CopyTheSwitches_KeysLeft()
    {
        var from = new AppSettingsData { HostedApis = new() { ["gemini"] = new(false, "dpapi:g") } };
        var to = new AppSettingsData { HostedApis = new() { ["gemini"] = new(true, "dpapi:old"), ["openrouter"] = new(true, "dpapi:o") } };
        ChatScreen.CopyKeys(from, to);
        Assert.Equal(new HostedApiEntry(true, "dpapi:g"), HostedApis.Get(to.HostedApis, "gemini"));   // the target's switch left
        Assert.Equal(new HostedApiEntry(true, null), HostedApis.Get(to.HostedApis, "openrouter"));    // mirrored: none in the source clears it

        var switched = ChatScreen.HostedSwitches(new Dictionary<string, HostedApiEntry> { ["openrouter"] = new(true, "dpapi:theirs") }, new Dictionary<string, HostedApiEntry> { ["gemini"] = new(true, "dpapi:mine") });
        Assert.Equal(new HostedApiEntry(false, "dpapi:mine"), HostedApis.Get(switched, "gemini"));
        Assert.Equal(new HostedApiEntry(true, null), HostedApis.Get(switched, "openrouter"));   // keys travel with "keys", never "servers"
    }

    [Fact]
    public void TheTabs_ReadAndFlipTheTablesEntry()
    {
        var data = new AppSettingsData();
        Assert.Equal(["off", "(none)", "off", "(none)"], new[] { SettingsField.GeminiApi, SettingsField.GeminiApiKey, SettingsField.OpenRouterApi, SettingsField.OpenRouterApiKey }.Select(f => SettingsMenu.FieldValue(f, data, "C:\\p")));
        SettingsMenu.SetToggle(SettingsField.OpenRouterApi, data, true);
        Assert.True(SettingsMenu.IsOn(SettingsField.OpenRouterApi, data));
        Assert.False(SettingsMenu.IsOn(SettingsField.GeminiApi, data));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.OpenRouterApi, data, "C:\\p"));
        Assert.Equal("/server offers OpenRouter while a key is set (billed per message)", SettingsMenu.ToggleDescribe(SettingsField.OpenRouterApi, true));
        Assert.Equal("Gemini is not offered", SettingsMenu.ToggleDescribe(SettingsField.GeminiApi, false));
        Assert.All([SettingsField.GeminiApi, SettingsField.GeminiApiKey, SettingsField.OpenRouterApi, SettingsField.OpenRouterApiKey], f => Assert.True(SettingsMenu.IsLlmField(f) && SettingsMenu.RefusedMidTurn(f)));
        Assert.True(SettingsMenu.IsToggle(SettingsField.GeminiApi));
        Assert.False(SettingsMenu.IsToggle(SettingsField.GeminiApiKey));
        Assert.Equal("", SettingsMenu.EditableValue(SettingsField.OpenRouterApiKey, new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true, "k") } }));
        Assert.Equal(SettingsMenu.Mask("sk-or"), SettingsMenu.FieldValue(SettingsField.OpenRouterApiKey, new AppSettingsData { HostedApis = new() { ["openrouter"] = new(true, "sk-or") } }, "C:\\p"));
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.GeminiTabTitle));   // trimmed on the tab since 2026-12-12 (the user's call): API key there, its title saying whose
        Assert.False(SettingsMenu.KeepsWholeNames(SettingsMenu.OpenRouterTabTitle));
        Assert.Equal("API key", SettingsMenu.RowName(SettingsField.GeminiApiKey, SettingsMenu.GeminiTabTitle));
        Assert.Equal("Gemini API key", SettingsMenu.FieldName(SettingsField.GeminiApiKey));   // whole off the tab
        Assert.Equal("OpenRouter API key saved unencrypted: no DPAPI.", HostedText.KeyPlainWarning(HostedProviders.OpenRouter, "no DPAPI"));
        Assert.Equal("Gemini and OpenRouter API keys", HostedText.KeysLabel);
    }
}

/// <summary>
/// A saved server on a hosted provider's host moved to its Frontier tab at load (2026-12-11, the hosted-providers plan's section 4): the key to the
/// provider's entry (switched on unless it has one), the entry dropped, the LLM URL made the provider's own, said once; the older single key too.
/// </summary>
public class HostedServersUpgradeTests
{
    [Fact]
    public void ASavedEntry_MovesItsKey_SwitchesTheProviderOn_AndIsDropped_EvenWithNoSingleKey()
    {
        var data = new AppSettingsData
        {
            LlmUrl = "https://openrouter.ai/api/v1/",
            LlmServers = [new SelfHostedServer("https://openrouter.ai/api/v1", ApiKey: "dpapi:or"), new SelfHostedServer("http://box:8000/v1", ApiKey: "dpapi:box")],
        };
        Assert.Equal("empty", data.LlmApiKey);   // most profiles: the single key's step returns at once
        var moved = new List<HostedProvider>();

        Assert.True(LlmServersUpgrade.Apply(data, moved));

        Assert.Equal([HostedProviders.OpenRouter], moved);
        Assert.Equal(new HostedApiEntry(true, "dpapi:or"), HostedApis.Get(data.HostedApis, "openrouter"));
        Assert.Equal(["http://box:8000/v1"], data.LlmServers!.Select(e => e.Url));
        Assert.Equal("https://openrouter.ai/api/v1", data.LlmUrl);
        Assert.False(LlmServersUpgrade.Apply(data, moved));   // idempotent
        Assert.Single(moved);
        Assert.Equal("Profile work: the saved openrouter.ai server is now OpenRouter, a Frontier server; its key moved to /settings › Frontier › OpenRouter.", HostedText.Moved(HostedProviders.OpenRouter, "work"));
    }

    [Fact]
    public void AProvidersOwnKey_IsKept_TheEntryDroppedAnyway()
    {
        var data = new AppSettingsData
        {
            HostedApis = new() { ["gemini"] = new(false, "dpapi:mine") },
            LlmServers = [new SelfHostedServer("https://generativelanguage.googleapis.com/v1beta", ApiKey: "dpapi:old")],
        };

        Assert.True(LlmServersUpgrade.Apply(data));

        Assert.Equal(new HostedApiEntry(false, "dpapi:mine"), HostedApis.Get(data.HostedApis, "gemini"));
        Assert.Empty(data.LlmServers!);
    }

    [Fact]
    public void TheOlderSingleKey_OnAProvidersUrl_LandsOnItsEntry_NeverThePendingKey()
    {
        var data = new AppSettingsData { LlmUrl = "https://openrouter.ai/api/v1", LlmApiKey = "dpapi:single" };

        Assert.True(LlmServersUpgrade.Apply(data));

        Assert.Equal(new HostedApiEntry(true, "dpapi:single"), HostedApis.Get(data.HostedApis, "openrouter"));
        Assert.Equal("", data.LlmServersPendingKey);
        Assert.Equal("empty", data.LlmApiKey);
        Assert.Null(data.LlmServers);
        Assert.False(SelfHostedServers.IsSelfHosted("https://openrouter.ai/api/v1"));
        Assert.False(SelfHostedServers.IsSelfHosted("https://generativelanguage.googleapis.com/v1"));
    }

    [Fact]
    public void TheLoad_SaysItOnce_AndWritesTheFileBack()
    {
        string home = Path.Combine(Path.GetTempPath(), "neon-hosted-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = Profiles.ProfileFile(home, Profiles.DefaultName);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, """{ "LlmServers": [ { "Url": "https://openrouter.ai/api/v1", "ApiKey": "dpapi:or" } ] }""");

            using var settings = new AppSettings(home);

            Assert.Equal([HostedText.Moved(HostedProviders.OpenRouter, Profiles.DefaultName)], settings.TakeUpgradeNotices());
            Assert.Empty(settings.TakeUpgradeNotices());
            Assert.Equal("dpapi:or", HostedApis.Get(settings.Current.HostedApis, "openrouter").Key);
            Assert.DoesNotContain("openrouter.ai", File.ReadAllText(file), StringComparison.Ordinal);
            using var again = new AppSettings(home);
            Assert.Empty(again.TakeUpgradeNotices());   // the file was written back: never said twice
        }
        finally
        {
            if (Directory.Exists(home))
            {
                Directory.Delete(home, recursive: true);
            }
        }
    }
}
