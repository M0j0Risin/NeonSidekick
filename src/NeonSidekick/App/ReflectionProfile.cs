using NeonSidekick.Advisors;
using NeonSidekick.Claude;
using NeonSidekick.Computers;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// What a reflection was decided to run on (2026-12-11, the user's ask: <c>Reflection profile</c>), read once at the decision and kept on the
/// pending reflection, so a queued or paused one links exactly what it decided: <see cref="Name"/> blank for this profile (the chat's own
/// server and model, as before); else the profile as it is on disk, the saved settings it links with (<see cref="Saved"/>, null when it is
/// missing), why it is skipped (<see cref="Skip"/>: missing, or another server on this PC), and whether its link reaches the chat's own server
/// (<see cref="OnChatServer"/>: <c>Reflection yield to turns</c> applies only there).
/// </summary>
internal sealed record ReflectionTarget(string Name, AppSettingsData? Saved, string? Skip, bool OnChatServer)
{
    /// <summary>This profile: the chat's own server and model.</summary>
    public static readonly ReflectionTarget Chat = new("", null, null, true);

    /// <summary>Whether it runs on the chat's own assistant (no profile set).</summary>
    public bool IsChat => Name.Length == 0;
}

/// <summary>
/// The <c>Reflection profile</c> setting's rules (2026-12-11, the user's ask and picks), pure: which profile it names, whether its link would load
/// a second model on this PC's GPU (skipped then, never a fallback), whether it reaches the chat's own server, and the words the Skills menu's
/// Reflection tab shows for it.
/// </summary>
internal static class ReflectionProfile
{
    /// <summary>The value a blank setting shows. Pinned.</summary>
    public const string ThisProfile = "this profile";

    /// <summary>The tag of a profile the GPU rule would skip, on the picker and the row. Pinned.</summary>
    public const string AnotherServerOnThisPc = "another server on this PC";

    /// <summary>The row's band. Pinned.</summary>
    public const string Footer = "Runs reflections on another profile's server, model, key and reasoning. This profile runs them on the chat's own.";

    /// <summary>The band's second line while a profile is set. Pinned.</summary>
    public const string PersonaNote = "Its persona isn't used; reflection has its own instructions.";

    /// <summary>The profile <paramref name="setting"/> names, or null for this profile: blank, or the loaded profile's own name (after a <c>/profile push</c>, say).</summary>
    public static string? Named(string? setting, string loaded)
    {
        string name = setting?.Trim() ?? "";
        return name.Length == 0 || Profiles.NameEquals(name, loaded) ? null : name;
    }

    /// <summary>
    /// Whether a saved <c>LLM URL</c> runs on this PC: the embedded server, a Docker container, or a URL whose host is this PC
    /// (<see cref="ComputerConfig.IsThisPc"/>: names and loopback; a profile naming this PC by its LAN address isn't caught, accepted).
    /// A blank URL is the chat's own server, a hosted API or Claude Code never this PC's GPU.
    /// </summary>
    public static bool OnThisPc(string? url)
    {
        string kind = AdvisorServer.Kind(url);
        if (kind is AdvisorServer.Embedded or AdvisorServer.Docker)
        {
            return true;
        }

        return kind == AdvisorServer.Http && Parse(url) is { } parsed && ComputerConfig.IsThisPc(parsed.Host);
    }

    /// <summary>Whether the chat's own server (<paramref name="chat"/>, the live endpoint) is on this PC, by the same rule.</summary>
    public static bool ChatOnThisPc(Uri? chat) =>
        chat is not null && (EmbeddedEndpoint.IsEmbedded(chat) || DockerEndpoint.IsDocker(chat)
            || (!ClaudeCliEndpoint.IsClaudeCli(chat) && !ApiKeys.IsHostedApi(chat) && ComputerConfig.IsThisPc(chat.Host)));

    /// <summary>
    /// Whether a saved <c>LLM URL</c> reaches the chat's own server: a blank URL borrows it; the embedded server is one server whatever model; a
    /// container the same one; any other URL the same base URL.
    /// </summary>
    public static bool SameServer(string? url, LlmEndpoint? chat)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        if (chat is null)
        {
            return false;
        }

        if (EmbeddedEndpoint.IsEmbedded(url))
        {
            return EmbeddedEndpoint.IsEmbedded(chat.BaseUrl);
        }

        if (DockerEndpoint.ContainerOf(url) is { } container)
        {
            return string.Equals(container, DockerEndpoint.ContainerOf(chat.BaseUrl), StringComparison.Ordinal);
        }

        if (ClaudeCliEndpoint.IsClaudeCli(url))
        {
            return ClaudeCliEndpoint.IsClaudeCli(chat.BaseUrl);
        }

        return Parse(url) is { } parsed && Uri.Compare(parsed, chat.BaseUrl, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>
    /// Whether <paramref name="saved"/>'s link is skipped by the GPU rule (the user's pick: list all, mark and skip): the chat's own server is on
    /// this PC and the profile's is another server on this PC, so a second model would load on the same GPU.
    /// </summary>
    public static bool SharesGpu(AppSettingsData saved, LlmEndpoint? chat)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return !string.IsNullOrWhiteSpace(saved.LlmUrl) && ChatOnThisPc(chat?.BaseUrl) && OnThisPc(saved.LlmUrl) && !SameServer(saved.LlmUrl, chat);
    }

    /// <summary>
    /// The decision (<see cref="ReflectionTarget"/>): this profile for a blank setting, else the profile <paramref name="read"/> finds (its saved
    /// settings, null when it is gone), skipped with the reason when it is missing or shares the GPU.
    /// </summary>
    public static ReflectionTarget Decide(string? setting, string loaded, Func<string, AppSettingsData?> read, LlmEndpoint? chat)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (Named(setting, loaded) is not { } name)
        {
            return ReflectionTarget.Chat;
        }

        if (read(name) is not { } saved)
        {
            return new ReflectionTarget(name, null, MissingReason(name), false);
        }

        return new ReflectionTarget(name, saved, SharesGpu(saved, chat) ? SharesGpuReason(name) : null, SameServer(saved.LlmUrl, chat));
    }

    /// <summary>Whether a link to <paramref name="endpoint"/> takes the model the chat has loaded (the user's pick: reflection never swaps models): the chat's own server, neither hosted nor Claude Code.</summary>
    public static bool UsesLoadedModel(LlmEndpoint endpoint, LlmEndpoint? chat) =>
        chat is not null && !ApiKeys.IsHostedApi(endpoint.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) && endpoint.WireUrl == chat.WireUrl;

    // ── the words ───────────────────────────────────────────────────────────

    /// <summary>A failed reflection's detail when the profile is gone. Pinned.</summary>
    public static string MissingReason(string name) => $"the Reflection profile {name} no longer exists";

    /// <summary>A failed reflection's detail when the GPU rule skipped it. Pinned.</summary>
    public static string SharesGpuReason(string name) => $"{name}'s server shares this PC's GPU with the chat";

    /// <summary>A failed reflection's detail when the link failed. Pinned.</summary>
    public static string LinkFailedReason(string name, string? problem) => $"{name}'s server: {problem ?? "no answer"}";

    /// <summary>The <c>--log</c> line when a link takes the loaded model over the profile's (the user's pick). Pinned.</summary>
    public static string LoadedModelLog(string name, string wanted, string loaded) => $"Reflection on {name}: it wants {wanted}; the loaded {loaded} is used.";

    /// <summary>The row's value: <see cref="ThisProfile"/>, or the name; <c>(missing)</c> after a gone one.</summary>
    public static string Value(string? setting, string loaded, bool missing)
    {
        if (Named(setting, loaded) is not { } name)
        {
            return ThisProfile;
        }

        return missing ? name + " (missing)" : name;
    }

    /// <summary>
    /// The row's dim note: <c>Claude Code · haiku</c>; a blank URL <c>this chat's server · qwen3</c>; a profile the GPU rule skips
    /// <see cref="AnotherServerOnThisPc"/>; on the chat's own local server a model it wouldn't get <c>ada wants X; reflections use the loaded Y</c>;
    /// on the chat's own server and model what differs from <paramref name="chatSettings"/> (<c>same server and model; its own sampling</c>), or
    /// <c>same as this chat</c>.
    /// </summary>
    public static string Note(string name, AppSettingsData saved, LlmEndpoint? chat, AppSettingsData chatSettings, Func<AppSettingsData, string?> linkedModel)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(chatSettings);
        ArgumentNullException.ThrowIfNull(linkedModel);
        if (SharesGpu(saved, chat))
        {
            return AnotherServerOnThisPc;
        }

        var facts = AdvisorServer.Of(saved, linkedModel);
        string server = string.IsNullOrWhiteSpace(saved.LlmUrl) ? "this chat's server" : UsageText.ServerWord(facts.Kind) ?? facts.Kind;
        if (chat is not null && SameServer(saved.LlmUrl, chat) && !ApiKeys.IsHostedApi(chat.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(chat.BaseUrl)
            && !string.IsNullOrWhiteSpace(saved.LlmModel) && !string.Equals(saved.LlmModel.Trim(), chat.ModelId, StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} wants {ModelNames.Short(saved.LlmModel.Trim())}; reflections use the loaded {ModelNames.Short(chat.ModelId)}";
        }

        if (chat is not null && SameServer(saved.LlmUrl, chat)
            && (string.IsNullOrWhiteSpace(saved.LlmModel) || string.Equals(saved.LlmModel.Trim(), chat.ModelId, StringComparison.OrdinalIgnoreCase)
                || (!ApiKeys.IsHostedApi(chat.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(chat.BaseUrl))))
        {
            var differs = new List<string>(3);
            if (ReasoningLevel.Resolve(saved) != ReasoningLevel.Resolve(chatSettings))
            {
                differs.Add("reasoning");
            }

            if (!SameSampling(LlmSampling.Resolve(saved, chat.ModelId, local: true), LlmSampling.Resolve(chatSettings, chat.ModelId, local: true)))
            {
                differs.Add("sampling");
            }

            if (!string.Equals(ApiKeys.For(saved, chat.BaseUrl), ApiKeys.For(chatSettings, chat.BaseUrl), StringComparison.Ordinal))
            {
                differs.Add("key");
            }

            return differs.Count == 0 ? SameAsChat : SameServerAndModel + string.Join(" and ", differs);
        }

        return server + " · " + facts.Model;
    }

    /// <summary>The note of a profile that would run exactly as the chat does. Pinned.</summary>
    public const string SameAsChat = "same as this chat";

    /// <summary>The note's lead when only the profile's reasoning, sampling or key differ. Pinned.</summary>
    public const string SameServerAndModel = "same server and model; its own ";

    /// <summary>Whether two samplings send the same values (the record's extra body is a dictionary, so not its equality).</summary>
    private static bool SameSampling(LlmSampling a, LlmSampling b) =>
        a.Temperature == b.Temperature && a.TopP == b.TopP && a.TopK == b.TopK && a.MinP == b.MinP && a.PresencePenalty == b.PresencePenalty
        && a.FrequencyPenalty == b.FrequencyPenalty && a.RepetitionPenalty == b.RepetitionPenalty
        && a.Extra.Count == b.Extra.Count && a.Extra.All(e => b.Extra.TryGetValue(e.Key, out var other) && e.Value.GetRawText() == other.GetRawText());

    /// <summary>The <c>Reflection reasoning</c> row's note under <c>profile</c> while one is set: <c>ada's: low</c>. Pinned.</summary>
    public static string ReasoningNote(string name, AppSettingsData saved) => $"{name}'s: {AdvisorServer.Reasoning(saved).Level}";

    /// <summary>The <c>Reflection yield to turns</c> row's note when the profile runs elsewhere. Pinned.</summary>
    public static string YieldNote(string name) => $"not needed: {name} runs on another server";

    /// <summary>
    /// The band's privacy line (2026-12-11): a profile on a hosted API or Claude Code while the chat isn't sends the recent turns there.
    /// <c>ada is on Claude Code: your recent turns go to Anthropic.</c> Null when the chat is on such a server too, or the profile isn't.
    /// </summary>
    public static string? PrivacyNote(string name, AppSettingsData saved, LlmEndpoint? chat)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string? url = saved.LlmUrl;
        bool away = ClaudeCliEndpoint.IsClaudeCli(url) || ApiKeys.IsHostedApi(url);
        bool chatAway = chat is not null && (ClaudeCliEndpoint.IsClaudeCli(chat.BaseUrl) || ApiKeys.IsHostedApi(chat.BaseUrl));
        if (!away || chatAway)
        {
            return null;
        }

        string kind = AdvisorServer.Kind(url);
        string server = UsageText.ServerWord(kind) ?? kind;
        string company = kind is AdvisorServer.ClaudeCode or AdvisorServer.Anthropic ? "Anthropic" : server;
        return $"{name} is on {server}: your recent turns go to {company}.";
    }

    private static Uri? Parse(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return LlmEndpoint.NormalizeBaseUrl(url.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return null;
        }
    }
}
