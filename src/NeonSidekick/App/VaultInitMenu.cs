using NeonSidekick.Obsidian;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// <c>/vault init</c>'s pane (2026-12-18, <see cref="ProjectNotesApprovalMenu"/>'s shape): the caption (<see cref="ObsidianText.StarterCaption"/>, the
/// page card's lines too) and Write / View / Cancel with <c>w</c> / <c>v</c> / <c>c</c>. The cursor starts on View, so an Enter typed ahead never
/// writes; View shows the new files in the info pane and comes back. Esc, the token and no keyboard are Cancel.
/// </summary>
public sealed class VaultInitMenu
{
    private const int WriteRow = 0;
    private const int ViewRow = 1;

    private readonly MenuPane _pane;

    public VaultInitMenu(MenuPane pane) => _pane = pane ?? throw new ArgumentNullException(nameof(pane));

    public static MenuPage Page(IReadOnlyList<string> caption)
    {
        ArgumentNullException.ThrowIfNull(caption);
        return new MenuPage(ObsidianText.StarterTitle, new[] { ObsidianText.StarterWriteRow, ObsidianText.StarterViewRow, ObsidianText.StarterCancelRow }.Select(Markup.Escape).ToList(), ObsidianText.StarterKeys)
        {
            Caption = string.Join("\n", caption),
            CaptionGrows = true,
            CaptionKeepLines = true,
            Question = true,
            Hotkeys = new Dictionary<char, int> { ['w'] = WriteRow, ['v'] = ViewRow, ['c'] = 2 },
        };
    }

    /// <summary>Whether to write; <paramref name="view"/> shows the new files' text and returns when it is closed.</summary>
    public async Task<bool> AskAsync(IReadOnlyList<string> caption, Func<CancellationToken, Task> view, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        var page = Page(caption);
        using var pedal = _pane.SuppressPedal();   // the view too
        try
        {
            while (await _pane.PickAsync(page, ViewRow, cancellationToken).ConfigureAwait(false) is { Row: WriteRow or ViewRow } pick)
            {
                if (pick.Row == WriteRow)
                {
                    return true;
                }

                await view(cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }
            }

            return false;
        }
        finally
        {
            _pane.Close();
        }
    }
}
