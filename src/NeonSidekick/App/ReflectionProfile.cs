using NeonSidekick.Advisors;
using NeonSidekick.Claude;
using NeonSidekick.Computers;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// What a reflection was decided to run on (2026-12-11, the user's ask: <c>Reflection › Profile</c>), read once at the decision and kept on the
/// pending reflection, so a queued or paused one links exactly what it decided: <see cref="Name"/> blank for this profile (the chat's own
/// server and model, as before); else the profile as it is on disk, the saved settings it links with (<see cref="Saved"/>, null when it is
/// missing), why it is skipped (<see cref="Skip"/>: missing, or another server on this PC), and whether its link reaches the chat's own server
/// (<see cref="OnChatServer"/>: <c>Reflection › Yield to turns</c> applies only there).
/// </summary>
internal sealed record ReflectionTarget(string Name, AppSettingsData? Saved, string? Skip, bool OnChatServer)
{
    /// <summary>This profile: the chat's own server and model.</summary>
    public static readonly ReflectionTarget Chat = new("", null, null, true);

    /// <summary>Whether it runs on the chat's own assistant (no profile set).</summary>
    public bool IsChat => Name.Length == 0;
}

/// <summary>
/// The <c>Reflection › Profile</c> setting's rules (2026-12-11, the user's ask and picks), pure: which profile it names, whether its link would load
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
    /// Whether a saved <c>Model › Server</c> runs on this PC: the embedded server, a Docker container, or a URL whose host is this PC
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
    /// Whether a saved <c>Model › Server</c> reaches the chat's own server: a blank URL borrows it; the embedded server is one server whatever model; a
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

        return Parse(url) is { } parsed && SameBase(parsed, chat.BaseUrl);
    }

    /// <summary>
    /// Whether two server addresses are one server: the same scheme, host and path, or both loopback under another name (<c>localhost</c> and
    /// <c>127.0.0.1</c>) on the same port and path, <see cref="SelfHostedServers.LoopbackTwin"/>'s rule (2026-12-12 review #3).
    /// </summary>
    private static bool SameBase(Uri a, Uri b) =>
        Uri.Compare(a, b, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0
        || (a.IsLoopback && b.IsLoopback && string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port
            && string.Equals(a.AbsolutePath.TrimEnd('/'), b.AbsolutePath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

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
        chat is not null && !ApiKeys.IsHostedApi(endpoint.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) && SameBase(endpoint.WireUrl, chat.WireUrl);

    // ── the words ───────────────────────────────────────────────────────────

    /// <summary>A failed reflection's detail when the profile is gone. Pinned.</summary>
    public static string MissingReason(string name) => $"the Reflection › Profile {name} no longer exists";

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
    /// <param name="sampling">How the connection resolves some settings (<see cref="LlmSession.ResolveSampling"/>; 2026-12-30, the last-15 review's #24): by its
    /// cards, its hosted rule and its model's levels, which no name says. Null (the menus of tests): a local server's.</param>
    public static string Note(string name, AppSettingsData saved, LlmEndpoint? chat, AppSettingsData chatSettings, Func<AppSettingsData, string?> linkedModel, Func<AppSettingsData, LlmSampling>? sampling = null)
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

            sampling ??= settings => LlmSampling.Resolve(settings, chat.ModelId, local: true);
            if (!SameSampling(sampling(saved), sampling(chatSettings)))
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
        && a.FrequencyPenalty == b.FrequencyPenalty && a.RepetitionPenalty == b.RepetitionPenalty && a.Seed == b.Seed
        && a.Extra.Count == b.Extra.Count && a.Extra.All(e => b.Extra.TryGetValue(e.Key, out var other) && e.Value.GetRawText() == other.GetRawText());

    /// <summary>The <c>Reflection › Reasoning</c> row's note under <c>profile</c> while one is set: <c>ada's: low</c>, the level in force on its model where <paramref name="choices"/> are known. Pinned.</summary>
    public static string ReasoningNote(string name, AppSettingsData saved, ReasoningChoices? choices = null) =>
        $"{name}'s: {(AdvisorServer.Reasoning(saved).Level is var level && choices is not null ? choices.InForce(level).Word : level)}";

    /// <summary>The <c>Reflection › Yield to turns</c> row's note when the profile runs elsewhere. Pinned.</summary>
    public static string YieldNote(string name) => $"not needed: {name} runs on another server";

    /// <summary>
    /// The band's privacy line (2026-12-11): a profile on a hosted API or Claude Code sends the recent turns there.
    /// <c>ada is on Claude Code: your recent turns go to Anthropic.</c> Null when the profile isn't on such a server, or the chat's turns already go
    /// to the same company (2026-12-12 review #12: a chat on Gemini and a profile on Claude Code still says Anthropic).
    /// </summary>
    public static string? PrivacyNote(string name, AppSettingsData saved, LlmEndpoint? chat)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string? url = saved.LlmUrl;
        if (!Away(url))
        {
            return null;
        }

        string kind = AdvisorServer.Kind(url);
        string server = UsageText.ServerWord(kind) ?? kind;
        string company = Company(kind);
        if (chat is not null && Away(chat.BaseUrl.AbsoluteUri) && Company(AdvisorServer.Kind(chat.BaseUrl.AbsoluteUri)) == company)
        {
            return null;
        }

        return $"{name} is on {server}: your recent turns go to {company}.";
    }

    // Whether turns sent to url leave this PC for a company: a hosted API or Claude Code.
    private static bool Away(string? url) => ClaudeCliEndpoint.IsClaudeCli(url) || ApiKeys.IsHostedApi(url);

    // The company a server kind's turns go to: Claude Code's and Anthropic's to Anthropic, else the server's own word.
    private static string Company(string kind) =>
        kind is AdvisorServer.ClaudeCode or AdvisorServer.Anthropic ? "Anthropic" : UsageText.ServerWord(kind) ?? kind;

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
