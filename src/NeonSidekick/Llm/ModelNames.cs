namespace NeonSidekick.Llm;

/// <summary>
/// A model id as the status bar names it (2026-11-22, shared that day with the advisor lines, from the user's screenshot of
/// <c>gittensor-model-hub/Qwen3.8-27B-NVFP4-RTX5090</c> shown whole in the Advisor list while the status bar said
/// <c>Qwen3.8-27B-NVFP4-RTX5090</c>). Pure.
/// </summary>
public static class ModelNames
{
    /// <summary>
    /// The id's last path segment (LM Studio's <c>lyf/Qwen…</c>, llama.cpp's file path): <c>Qwen3-30B</c>; an id with no <c>/</c> or
    /// <c>\</c>, or one ending in one, as it is; empty for none. OpenRouter's own routers keep their whole id (2026-12-11, the hosted-providers
    /// plan): <c>openrouter/auto</c>, never a bare <c>auto</c>.
    /// </summary>
    public static string Short(string? modelId)
    {
        if (string.IsNullOrEmpty(modelId))
        {
            return "";
        }

        if (modelId.StartsWith("openrouter/", StringComparison.Ordinal))
        {
            return modelId;
        }

        int cut = modelId.LastIndexOfAny(['/', '\\']);
        return cut >= 0 && cut < modelId.Length - 1 ? modelId[(cut + 1)..] : modelId;
    }

    /// <summary>
    /// An embedded model's alias in id form (2026-12-13, the user's ask: "Qwen3.8 27B TURBO Fable" on the status bar as
    /// <c>qwen3.8-27b-turbo-fable</c>): trimmed, lowercased, each run of whitespace one <c>-</c>, a <c>/</c> or <c>\</c> a <c>-</c> too (the
    /// footer keeps only an id's last path segment, <see cref="Short"/>); every other character as typed.
    /// </summary>
    public static string AliasId(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        var id = new System.Text.StringBuilder(alias.Length);
        bool gap = false;
        foreach (char c in alias.Trim().ToLowerInvariant())
        {
            if (char.IsWhiteSpace(c) || c is '/' or '\\')
            {
                gap = true;
                continue;
            }

            if (gap && id.Length > 0)
            {
                id.Append('-');
            }

            gap = false;
            id.Append(c);
        }

        return id.ToString();
    }

    /// <summary>
    /// The name a bar shows for the model (2026-12-13): the alias in id form (<see cref="AliasId"/>) when the model carries one, else
    /// <see cref="Short"/>'s, as before.
    /// </summary>
    public static string Shown(string? modelId, string? alias) =>
        string.IsNullOrWhiteSpace(alias) || AliasId(alias) is not { Length: > 0 } id ? Short(modelId) : id;
}
