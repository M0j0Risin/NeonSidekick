using NeonSidekick.Diagnostics;
using NeonSidekick.Obsidian;
using NeonSidekick.UI;
using NeonSidekick.WebUi;
using Spectre.Console;

namespace NeonSidekick.App;

// ── /vault init (2026-12-18) ──────────────────────────────────────────────
// The starter vault added to the profile's own (the user's design, in /code init's manner: look, then ask, then write). No model turn: the files
// are written already, so the app compares and copies.

internal sealed partial class ChatScreen
{
    private const string VaultWriteId = "write";
    private const string VaultCancelId = "cancel";

    private readonly VaultInitMenu _vaultInitMenu;

    /// <summary>
    /// <c>/vault init</c>: <see cref="VaultRoot"/>'s checks and errors, what is missing (<see cref="StarterVault.Plan"/>), the question on the PC's pane
    /// and, from the page, on both (<see cref="RaceAsync"/>), then only the missing items written. The vault is never created and no setting changes.
    /// </summary>
    private async Task HandleVaultInitAsync(CancellationToken cancellationToken)
    {
        if (VaultRoot(_effective(), out string? error) is not { } root)
        {
            _transcript.Error(error ?? "");
            return;
        }

        StarterPlan plan;
        try
        {
            plan = await Task.Run(() => StarterVault.Plan(root, _vault.DailySettings(root)), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            DiagnosticLog.Info(ObsidianVault.Category, ObsidianText.InitWord + " could not read the vault: " + ex.Message);
            _transcript.Error(VaultUnreachableError(root));
            return;
        }

        if (plan.Missing.Count == 0)
        {
            _transcript.Notice(ObsidianText.StarterNothingMissing(plan.Root));
            foreach (string note in plan.Notes)
            {
                _transcript.Notice(note);
            }

            return;
        }

        if (!FromWebNow && !_menuPane.Enabled)
        {
            _transcript.Error(ObsidianText.InitNoPaneError);
            return;
        }

        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        string text = StarterVault.ViewText(plan, today);
        var caption = ObsidianText.StarterCaption(plan);
        var outcome = await RaceAsync<bool>(VaultInitSpec(caption, text),
            token => _vaultInitMenu.AskAsync(caption, view => _info.ShowAsync(ObsidianText.StarterTitle, [new InfoTab(ObsidianText.StarterTitle, () => new Text(text))], 0, view), token),
            answer => answer.Choice == VaultWriteId, "The " + ObsidianText.InitWord + " question failed: ", cancellationToken).ConfigureAwait(false);
        if (!outcome.Value)
        {
            _transcript.Notice(ObsidianText.StarterCanceled);
            return;
        }

        var wrote = await Task.Run(() => StarterVault.Write(plan, today), CancellationToken.None).ConfigureAwait(false);
        DiagnosticLog.Info(ObsidianVault.Category, ObsidianText.InitWord + ": " + (wrote.Error ?? wrote.Created.Count + " created, " + wrote.Kept.Count + " kept"));
        if (wrote.Error is { } failed)
        {
            _transcript.Error(failed);
            return;
        }

        _transcript.Notice(ObsidianText.StarterWrote(wrote));
    }

    /// <summary>The page's card: the caption's lines, the new files' text folded under View, Write and Cancel.</summary>
    internal static WebAskSpec VaultInitSpec(IReadOnlyList<string> caption, string text) => new("confirm", ObsidianText.StarterTitle,
        [new WebChoice(VaultWriteId, ObsidianText.StarterWriteRow), new WebChoice(VaultCancelId, ObsidianText.StarterCancelRow)],
        Body: string.Join("\n", caption), Detail: text, DetailLabel: ObsidianText.StarterViewRow);
}
