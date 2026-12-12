namespace NeonSidekick.App;

/// <summary>
/// The Connect a model page's rows (2026-10-04, <see cref="ChatScreen.ConnectRows"/>; here since 2026-10-22, a review: the scan row's note changed in
/// place, out of reach of a test and of the help that names the same rows). Each row's label and its dim note.
/// </summary>
public static class ConnectText
{
    /// <summary>The self-hosted row (2026-12-11, the user's pick: the scan row and the URL row in one, opening <c>LLM servers</c>).</summary>
    public const string SelfHostedLabel = "Add a self-hosted server";

    /// <summary>Its note (the user's wording, 2026-12-11: llama.cpp is the embedded row's).</summary>
    public const string SelfHostedNote = "LM Studio, Ollama, SGLang, vLLM… by URL, or scan for one";

    public const string EmbeddedLabel = "Download an embedded model";

    public const string EmbeddedNote = "selected GGUF models from Hugging Face";

    public const string DockerLabel = "Connect Docker container";

    public const string DockerNote = "a vLLM or SGLang container in Docker Desktop";

    public const string AnthropicLabel = "Use the Anthropic API";

    public const string OpenAILabel = "Use the OpenAI API";

    /// <summary>A hosted provider's row (2026-12-11, the hosted-providers plan): <c>Use Gemini</c>, <c>Use OpenRouter</c>.</summary>
    public static string Use(Llm.Hosted.HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return "Use " + row.Title;
    }

    /// <summary>The hosted APIs' note.</summary>
    public const string ApiNote = "your API key, billed per message";

    public const string ClaudeCliLabel = "Use Claude Code";

    public const string ClaudeCliNote = "the claude CLI on this machine, with your Claude subscription";

    public const string NotNowLabel = "Not now";

    public const string NotNowNote = "/server connects later";

    /// <summary>
    /// A connect's spinner (2026-10-26, the review's R39: here from <c>ChatScreen</c>, so the session puts it back after a Docker clear said
    /// "🐳 stopping …"). Pinned.
    /// </summary>
    public const string Connecting = "looking for an LLM server";
}
