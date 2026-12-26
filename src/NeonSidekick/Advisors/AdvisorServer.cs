using NeonSidekick.Settings;

namespace NeonSidekick.Advisors;

/// <summary>
/// What an advisor's saved profile answers on: its server's kind (<see cref="AdvisorServer.Kind"/>), its model, and since 2026-11-23
/// (the user's ask: the reasoning shown in the Advisor list) the reasoning level it answers with (<see cref="AdvisorServer.Reasoning"/>),
/// the one in force on its model where that model's levels are known (2026-12-25).
/// </summary>
public sealed record AdvisorServerFacts(string Kind, string Model, string Reasoning = Llm.ReasoningLevel.Default);

/// <summary>
/// An advisor's server and model as the lists name them (2026-10-10, the user's ask: <c>Advisor list</c>'s band, its editor and a bare
/// <c>/advisor</c> say what each advisor runs on, one advisor a line): the kind read from the saved <c>Model › Server</c> the way the session
/// tells its providers apart (the sentinels first, then the two hosted APIs), and the saved <c>Model › Model ID</c>. A plain URL is
/// <see cref="Http"/>, not its host (the user's pick). Pure, but for <see cref="Read"/>.
/// </summary>
public static class AdvisorServer
{
    /// <summary>The Claude Code server. Pinned.</summary>
    public const string ClaudeCode = "claudecode";

    /// <summary>The embedded model. Pinned.</summary>
    public const string Embedded = "embedded";

    /// <summary>A chosen Docker container. Pinned.</summary>
    public const string Docker = "docker";

    /// <summary>The Anthropic API. Pinned.</summary>
    public const string Anthropic = "anthropic";

    /// <summary>The OpenAI API. Pinned.</summary>
    public const string OpenAI = "openai";

    /// <summary>Any other OpenAI-compatible server by URL. Pinned.</summary>
    public const string Http = "http";

    /// <summary>
    /// A blank URL: the profile connects to the first of its saved servers that answers when it loads (2026-12-11: <c>scan</c> until no connect
    /// scanned any more). Pinned.
    /// </summary>
    public const string Saved = "saved";

    /// <summary>A blank model on a server that picks its own (the first it lists). Pinned.</summary>
    public const string DefaultModel = "default model";

    /// <summary>The kind of server <paramref name="url"/> (a saved <c>Model › Server</c>, possibly blank, an alias or malformed) names.</summary>
    public static string Kind(string? url) =>
        Claude.ClaudeCliEndpoint.IsClaudeCli(url) ? ClaudeCode
        : EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(url) ? Embedded
        : NeonSidekick.Docker.DockerEndpoint.IsDocker(url) ? Docker
        : Llm.Anthropic.ClaudeApi.IsClaudeApi(url) ? Anthropic
        : Llm.OpenAIPlatform.OpenAIApi.IsOpenAIApi(url) ? OpenAI
        : Llm.Hosted.HostedProviders.For(url) is { } hosted ? hosted.Id   // gemini, openrouter (2026-12-11, the hosted-providers plan)
        : string.IsNullOrWhiteSpace(url) ? Saved
        : Http;

    /// <summary>The model <paramref name="saved"/> answers on: its <c>Model › Model ID</c>; blank is <c>sonnet</c> on Claude Code (as the CLI is started), else <see cref="DefaultModel"/>.</summary>
    public static string Model(AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (Claude.ClaudeCliEndpoint.IsClaudeCli(saved.LlmUrl))
        {
            return Claude.ClaudeCliEndpoint.ModelOf(saved.LlmModel);
        }

        return string.IsNullOrWhiteSpace(saved.LlmModel) ? DefaultModel : saved.LlmModel.Trim();
    }

    /// <summary>
    /// The kind and model of <paramref name="saved"/>. Since 2026-11-22 (the user's screenshot of a Docker advisor's <c>default model</c>)
    /// the model is the one its link would answer on when <paramref name="linkedModel"/> (the session's <c>LlmSession.LinkedModelOf</c>)
    /// knows it without asking a server, else the saved one; either by its short name (<see cref="Llm.ModelNames.Short"/>), as the
    /// status bar names a model. <see cref="DefaultModel"/> stays only where only the server could say.
    /// </summary>
    /// <param name="choices">The levels of the model it answers on (<c>LlmSession.ReasoningChoicesFor</c>, 2026-12-25); null, or a null answer: not known, the saved level.</param>
    public static AdvisorServerFacts Of(AppSettingsData saved, Func<AppSettingsData, string?>? linkedModel = null, Func<AppSettingsData, Llm.ReasoningChoices?>? choices = null)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string model = linkedModel?.Invoke(saved) is { Length: > 0 } linked ? linked.Trim() : Model(saved);
        string level = Reasoning(saved).Level;
        return new AdvisorServerFacts(Kind(saved.LlmUrl), Llm.ModelNames.Short(model), choices?.Invoke(saved)?.InForce(level).Word ?? level);
    }

    /// <summary>
    /// The reasoning level <paramref name="saved"/> answers with (2026-11-23): its <c>Model › Reasoning</c> as one of the levels, else
    /// <see cref="Llm.ReasoningLevel.Default"/> with <c>Known</c> false — what <see cref="Llm.ReasoningLevel.Resolve"/> gives the
    /// advisor's link. One home for the rows, the band and Change the reasoning's cursor. Pure.
    /// </summary>
    public static (string Level, bool Known) Reasoning(AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return Llm.ReasoningLevel.TryParse(saved.LlmReasoning, out var effort) ? (Llm.ReasoningLevel.Name(effort), true) : (Llm.ReasoningLevel.Default, false);
    }

    /// <summary>
    /// <paramref name="profile"/>'s facts as saved under <paramref name="home"/>: null when it is not there or its <c>profile.json</c>
    /// cannot be read (a corrupt one is never overwritten here, only not described).
    /// </summary>
    public static AdvisorServerFacts? Read(string home, string profile, Func<AppSettingsData, string?>? linkedModel = null, Func<AppSettingsData, Llm.ReasoningChoices?>? choices = null) =>
        ReadSaved(home, profile) is { } saved ? Of(saved, linkedModel, choices) : null;

    /// <summary><paramref name="profile"/>'s saved settings under <paramref name="home"/>: null when it is not there or cannot be read.</summary>
    public static AppSettingsData? ReadSaved(string home, string profile)
    {
        try
        {
            return Profiles.Resolve(home, profile) is { } onDisk ? Profiles.ReadProfileFile(Profiles.ProfileFile(home, onDisk)) : null;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
