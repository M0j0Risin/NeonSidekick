using NeonSidekick.Claude;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The reasoning pickers' levels (2026-12-25, the user's ask: only the choices the model has): the main picker, an advisor's and <c>Reflection ›
/// Reasoning</c>, each over its own model's, with the rows' values and the notices naming the level in force.
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The levels of the model some settings answer on (the screen's <see cref="LlmSession.ReasoningChoicesFor"/>), from memory; the flag says the settings
    /// are an advisor's or a reflection's. Null, or a null answer: not known, all five.
    /// </summary>
    public Func<AppSettingsData, bool, ReasoningChoices?>? ReasoningChoicesOf { get; set; }

    /// <summary>Asks a picked, running server for its model's levels before the picker opens (<see cref="LlmSession.AskReasoningAsync(AppSettingsData, LlmServer, CancellationToken)"/>); null asks nothing.</summary>
    public Func<AppSettingsData, LlmServer, CancellationToken, Task>? AskReasoning { get; set; }

    /// <summary>The model's levels for the main picker and row: under the settings in force, whose server and model a variable may name.</summary>
    internal ReasoningChoices? MainReasoningChoices() => ReasoningChoicesOf?.Invoke(Effective?.Invoke() ?? _settings.Current, false);

    /// <summary>The levels of the model reflections run on: the chat's, or <c>Reflection › Profile</c>'s, which on the chat's own local server uses the loaded model.</summary>
    private ReasoningChoices? ReflectionReasoningChoices(AppSettingsData saved)
    {
        if (ReflectionTargetOf(saved) is not { Saved: { } profile })
        {
            return MainReasoningChoices();
        }

        var chat = ReflectionFacts?.Invoke().Chat;
        bool loaded = chat is not null && !ApiKeys.IsHostedApi(chat.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(chat.BaseUrl) && ReflectionProfile.SameServer(profile.LlmUrl, chat);
        return loaded ? MainReasoningChoices() : ReasoningChoicesOf?.Invoke(profile, true);
    }

    /// <summary>
    /// <paramref name="saved"/> as <paramref name="field"/>'s row and notice read it: the two reasoning rows name the level in force (<c>on</c> for a
    /// saved <c>medium</c> on Gemma 4), any other row and an unknown model the settings themselves. For display only, never saved.
    /// </summary>
    private AppSettingsData AsShown(SettingsField field, AppSettingsData saved)
    {
        if (field == SettingsField.LlmReasoning && MainReasoningChoices() is { } main && ReasoningLevel.TryParse(saved.LlmReasoning, out _))
        {
            var shown = AppSettings.Copy(saved);
            shown.LlmReasoning = main.InForce(saved.LlmReasoning).Word;
            return shown;
        }

        if (field == SettingsField.ReflectionReasoning && Skills.ReflectionReasoning.TryParse(saved.ReflectionReasoning, out var effort) && effort is { } level
            && ReflectionReasoningChoices(saved) is { } reflection)
        {
            var shown = AppSettings.Copy(saved);
            shown.ReflectionReasoning = reflection.InForce(ReasoningLevel.Name(level)).Word;
            return shown;
        }

        return saved;
    }

    /// <summary>One <see cref="ReasoningLabel"/> row per level the model has.</summary>
    private static List<string> ReasoningRows(ReasoningChoices choices) => [.. choices.Rows.Select(row => ReasoningLabel(row.Word))];

    /// <summary>The row under the cursor: the level in force, the first row for a hand-edited word that is none of the levels.</summary>
    private static int ReasoningCursor(ReasoningChoices choices, string level) => ReasoningLevel.TryParse(level, out _) ? choices.CursorOf(level) : -1;
}
