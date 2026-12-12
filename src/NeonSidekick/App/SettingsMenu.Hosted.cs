using NeonSidekick.Llm.Hosted;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

// ── The Gemini and OpenRouter tabs of /settings › Frontier (2026-12-11, the hosted-providers plan) ──────────────

internal sealed partial class SettingsMenu
{
    /// <summary>The Gemini tab's strip title (2026-12-11, the user's call: one Frontier tab per provider, Gemini before OpenRouter). Pinned.</summary>
    public const string GeminiTabTitle = "Gemini";

    /// <summary>The OpenRouter tab's strip title (2026-12-11), Frontier's last. Pinned.</summary>
    public const string OpenRouterTabTitle = "OpenRouter";

    /// <summary>The <see cref="AppSettingsData.HostedApis"/> entry a hosted row (<paramref name="field"/>, its switch or key) reads; an off one for any other field.</summary>
    private static HostedApiEntry HostedEntry(SettingsField field, AppSettingsData data) =>
        HostedProviders.ByField(field) is { } row ? HostedApis.Get(data.HostedApis, row.Id) : HostedApis.Off;
}
