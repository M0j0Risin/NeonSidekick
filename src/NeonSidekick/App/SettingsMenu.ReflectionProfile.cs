using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// What the Skills menu's Reflection rows read about the chat for the <c>Reflection › Profile</c> setting (2026-12-11, the user's ask): the chat's live
/// endpoint, the loaded profile's effective settings, and the model a profile's link would answer on without asking a server
/// (<see cref="LlmSession.LinkedModelOf"/>), and how that endpoint resolves some settings' sampling (<see cref="LlmSession.ResolveSampling"/>).
/// </summary>
internal sealed record ReflectionProfileFacts(LlmEndpoint? Chat, AppSettingsData ChatSettings, Func<AppSettingsData, string?> LinkedModel, Func<AppSettingsData, LlmSampling>? Sampling = null);

// ── /skills › Reflection › Where it runs (2026-12-11, the user's ask and mockup) ─────────────────────────────

internal sealed partial class SettingsMenu
{
    /// <summary>The chat's facts for the <c>Reflection › Profile</c> notes and picker; null (the tests) names no server.</summary>
    public Func<ReflectionProfileFacts>? ReflectionFacts { get; set; }

    /// <summary>The reflection profile <paramref name="saved"/> names, with its settings on disk (null when it is gone), or null for this profile.</summary>
    private (string Name, AppSettingsData? Saved)? ReflectionTargetOf(AppSettingsData saved) =>
        ReflectionProfile.Named(saved.ReflectionProfile, _settings.ProfileName) is { } name
            ? (name, Advisors.AdvisorServer.ReadSaved(_settings.StorageDirectory, name))
            : null;

    /// <summary>
    /// The Reflection rows' dim notes while a profile is set: its own row's server and model (or <c>(missing)</c>, or the GPU rule's tag), the
    /// reasoning row's <c>ada's: low</c> under <c>profile</c>, the yield row's "not needed" when it runs on another server. Null for none.
    /// </summary>
    private string? ReflectionProfileNote(SettingsField field, AppSettingsData saved)
    {
        if (field is not (SettingsField.ReflectionProfile or SettingsField.ReflectionReasoning or SettingsField.ReflectionYieldsToTurns)
            || ReflectionTargetOf(saved) is not { } target)
        {
            return null;
        }

        if (target.Saved is not { } profile)
        {
            return field == SettingsField.ReflectionProfile ? "(missing)" : null;
        }

        var facts = ReflectionFacts?.Invoke();
        return field switch
        {
            SettingsField.ReflectionProfile => ReflectionProfile.Note(target.Name, profile, facts?.Chat, facts?.ChatSettings ?? saved, facts?.LinkedModel ?? (_ => null), facts?.Sampling),
            SettingsField.ReflectionReasoning when Skills.ReflectionReasoning.TryParse(saved.ReflectionReasoning, out var effort) && effort is null
                => ReflectionProfile.ReasoningNote(target.Name, profile, ReflectionReasoningChoices(saved)),
            SettingsField.ReflectionYieldsToTurns when !ReflectionProfile.SameServer(profile.LlmUrl, facts?.Chat) => ReflectionProfile.YieldNote(target.Name),
            _ => null,
        };
    }

    /// <summary>
    /// <paramref name="footer"/> with the <c>Reflection › Profile</c> row's lines while one is set: that its persona isn't used, and the privacy line
    /// when it sends the turns to a provider the chat doesn't (<see cref="ReflectionProfile.PrivacyNote"/>).
    /// </summary>
    private MenuFooter WithReflectionProfile(SettingsField field, AppSettingsData saved, MenuFooter footer)
    {
        if (field != SettingsField.ReflectionProfile || ReflectionTargetOf(saved) is not { Saved: { } profile } target)
        {
            return footer;
        }

        string text = footer.Text + " " + ReflectionProfile.PersonaNote;
        if (ReflectionProfile.PrivacyNote(target.Name, profile, ReflectionFacts?.Invoke().Chat) is { } privacy)
        {
            text += " " + privacy;
        }

        return footer with { Text = text };
    }

    /// <summary>
    /// The <c>Reflection › Profile</c> picker (2026-12-11): <see cref="ReflectionProfile.ThisProfile"/> first, then every other profile as the advisors'
    /// picker lists them (avatars first, <see cref="PickerNames"/> less the loaded one), the ones the GPU rule would skip tagged dim
    /// (<see cref="ReflectionProfile.AnotherServerOnThisPc"/>: listed all, marked, skipped — the user's pick). The saved one under the cursor.
    /// </summary>
    private async Task<bool> PickReflectionProfileAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        string home = _settings.StorageDirectory;
        string loaded = _settings.ProfileName;
        var names = PickerNames(Profiles.List(home), loaded).Where(n => !Profiles.NameEquals(n, loaded)).ToList();
        var chat = ReflectionFacts?.Invoke().Chat;
        var rows = new List<string>(names.Count + 1) { Markup.Escape(new string(' ', ProfileAvatarCells + 1) + ReflectionProfile.ThisProfile) };
        foreach (string name in names)
        {
            string row = ProfilePickerRow(name, ProfileAvatar(name));
            bool skipped = Advisors.AdvisorServer.ReadSaved(home, name) is { } profile && ReflectionProfile.SharesGpu(profile, chat);
            rows.Add(skipped ? row + Theme.DimMarkup("  " + ReflectionProfile.AnotherServerOnThisPc) : row);
        }

        int at = ReflectionProfile.Named(saved.ReflectionProfile, loaded) is { } current ? names.FindIndex(n => Profiles.NameEquals(n, current)) + 1 : 0;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ReflectionProfile)), rows, PickKeys) { JumpNames = [ReflectionProfile.ThisProfile, .. names] };
        if (await PickAsync(page, Math.Max(0, at), cancellationToken).ConfigureAwait(false) is not { } picked)
        {
            return LeftAsIs();
        }

        string value = picked == 0 ? "" : names[picked - 1];
        Apply(SettingsField.ReflectionProfile, d => d.ReflectionProfile = value);
        return true;
    }
}
