using NeonSidekick.Plans;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The plan's approval pane (2026-09-26): what <c>present_plan</c> puts to the user once the plan is
/// saved and printed — the title, path and revision as the caption, four rows (<see cref="Choices"/>:
/// Approve &amp; run, Approve with a clear context, Keep refining, Cancel) with <c>a</c> / <c>f</c> / <c>r</c> /
/// <c>c</c> as hotkeys and the cursor on Keep refining: an Enter while a reply streams must never
/// approve, the <see cref="CommandApprovalMenu"/> shape. Keep refining opens the pane's input slot for
/// what should change (<see cref="MenuPane.EditAsync"/>, the question pane's Other row); ESC in the slot
/// goes back to the rows. ESC on the rows, the token and no keyboard are Keep refining with nothing
/// said. Runs on the watcher task through <see cref="ChatScreen"/>'s pane request.
/// <para>Close gaps… (2026-10-13, the user's ask, <c>g</c>) sends the plan through the gap-closing loop: while advisors are offered
/// it opens a second page for who reviews (model, advisor, any; ESC back to the rows), else the model reviews.</para>
/// </summary>
public sealed class PlanApprovalMenu
{
    private readonly MenuPane _pane;
    private readonly InputLine _input;
    private readonly Func<bool> _advisorsOffered;
    private readonly Func<PlanPresentation, string?> _checkLine;

    /// <param name="advisorsOffered">Whether the turn would offer <c>neon_advisor</c>: the reviewer page is shown only then.</param>
    /// <param name="checkLine">The Ralph loop's check line for a plan (2026-10-18, <see cref="RalphText.PaneCheckLine"/>), after the caption; null for none.</param>
    public PlanApprovalMenu(MenuPane pane, InputLine input, Func<bool>? advisorsOffered = null, Func<PlanPresentation, string?>? checkLine = null)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _advisorsOffered = advisorsOffered ?? (() => false);
        _checkLine = checkLine ?? (_ => null);
    }

    /// <summary>The hotkeys: the rows' letters, lower case.</summary>
    /// <summary>The hotkeys: the rows' letters, lower case (<c>l</c> for the Ralph loop since 2026-10-18).</summary>
    public static readonly IReadOnlyDictionary<char, int> Hotkeys = new Dictionary<char, int> { ['a'] = 0, ['f'] = 1, ['l'] = 2, ['r'] = 3, ['g'] = 4, ['c'] = 5 };

    /// <summary>The choice each row stands for, by index.</summary>
    public static readonly IReadOnlyList<PlanChoice> Choices = [PlanChoice.Approve, PlanChoice.ApproveFresh, PlanChoice.ApproveRalph, PlanChoice.Refine, PlanChoice.CloseGaps, PlanChoice.Cancel];

    /// <summary>The reviewer page's hotkeys: model, advisor, any.</summary>
    public static readonly IReadOnlyDictionary<char, int> ReviewerHotkeys = new Dictionary<char, int> { ['m'] = 0, ['a'] = 1, ['y'] = 2, ['c'] = 3 };   // c (2026-10-17): confirm, beside the main page's own c = Cancel plan, a separate map

    /// <summary>The row the cursor starts on: Keep refining (3 since the Ralph row, 2026-10-18).</summary>
    public const int StartRow = 3;

    /// <summary>The four rows as markup, escaped.</summary>
    public static IReadOnlyList<string> Rows { get; } =
    [
        Markup.Escape(PlanText.ApproveRow),
        Markup.Escape(PlanText.ApproveFreshRow),
        Markup.Escape(RalphText.ApproveRalphRow),
        Markup.Escape(PlanText.RefineRow),
        Markup.Escape(PlanText.CloseGapsRow),
        Markup.Escape(PlanText.CancelRow),
    ];

    /// <summary>
    /// The page's rows ruled (2026-11-24, the user's ask): the three approves, a rule, keep refining and close gaps, a rule, cancel.
    /// <see cref="Rows"/>, <see cref="Choices"/>, <see cref="Hotkeys"/> and <see cref="StartRow"/> stay item lists; the page uses these.
    /// Built at each use, so the rules take the theme in force.
    /// </summary>
    private static RuledRows Ruled => RuledRows.Of([Rows.Take(3).ToList(), Rows.Skip(3).Take(2).ToList(), Rows.Skip(5).ToList()]);

    /// <summary>The page's rows: <see cref="Rows"/> with the rules between their groups.</summary>
    public static IReadOnlyList<string> PageRows => Ruled.Rows;

    /// <summary><see cref="Hotkeys"/> at their page rows.</summary>
    public static IReadOnlyDictionary<char, int> PageHotkeys => Ruled.Hotkeys(Hotkeys);

    /// <summary><see cref="StartRow"/>'s page row.</summary>
    public static int StartPageRow => Ruled.RowOf(StartRow);

    /// <summary>The item (index into <see cref="Choices"/>) a page row stands for; -1 for a rule.</summary>
    public static int ChoiceOfRow(int row) => Ruled.ItemOf(row);

    /// <summary>The reviewer page for <paramref name="plan"/>: who looks for the gaps.</summary>
    public static MenuPage ReviewerPage(PlanPresentation plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return ReviewerPage(PlanText.ReviewerTitle, PlanText.ReviewerRows, PlanText.Caption(plan));
    }

    /// <summary>
    /// A reviewer page with its own <paramref name="title"/>, <paramref name="rows"/> (in <see cref="PlanReviewer"/>'s order) and
    /// <paramref name="caption"/> (2026-10-18: the code audit's More passes… asks who audits in its own words), the plan's hotkeys and hint.
    /// </summary>
    public static MenuPage ReviewerPage(string title, IReadOnlyList<string> rows, string caption)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(caption);
        return new MenuPage(title, rows.Select(Markup.Escape).ToList(), PlanText.ReviewerKeys)
        {
            Caption = caption,
            Hotkeys = ReviewerHotkeys,
            Question = true,
        };
    }

    /// <summary>The page for <paramref name="plan"/>; with <paramref name="checkLine"/> (2026-10-18) the Ralph loop's checks after the caption.</summary>
    public static MenuPage Page(PlanPresentation plan, string? checkLine = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new MenuPage(PlanText.ApprovalTitle, PageRows, PlanText.ApprovalKeys)
        {
            Caption = PlanText.Caption(plan) + (checkLine is { Length: > 0 } line ? " · " + PlanText.RalphCaptionLead + line : ""),
            Hotkeys = PageHotkeys,
            Question = true,
            Headings = Ruled.Headings,
        };
    }

    /// <summary>Shows the question and reads the verdict; null with no pane to draw on.</summary>
    public async Task<PlanVerdict?> AskAsync(PlanPresentation plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!_pane.Enabled)
        {
            return null;
        }

        using var pedal = _pane.SuppressPedal();   // the feedback too
        try
        {
            var page = Page(plan, _checkLine(plan));
            while (true)
            {
                var pick = await _pane.PickAsync(page, StartPageRow, cancellationToken).ConfigureAwait(false);
                if (pick is not { } picked || ChoiceOfRow(picked.Row) is var at && (at < 0 || at >= Choices.Count))
                {
                    return new PlanVerdict(PlanChoice.Refine);
                }

                var choice = Choices[at];
                if (choice == PlanChoice.CloseGaps)
                {
                    if (!_advisorsOffered())
                    {
                        return new PlanVerdict(PlanChoice.CloseGaps, Reviewer: PlanReviewer.Model);
                    }

                    var reviewer = await _pane.PickAsync(ReviewerPage(plan), 0, cancellationToken).ConfigureAwait(false);
                    if (reviewer is { Row: >= 0 and <= (int)PlanReviewer.Confirm } who)
                    {
                        return new PlanVerdict(PlanChoice.CloseGaps, Reviewer: (PlanReviewer)who.Row);
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return new PlanVerdict(PlanChoice.Refine);
                    }

                    // ESC on the reviewer page: back to the rows.
                    continue;
                }

                if (choice != PlanChoice.Refine)
                {
                    return new PlanVerdict(choice);
                }

                var typed = await _pane.EditAsync(page with { Hint = PlanText.FeedbackKeys, Caption = PlanText.FeedbackPrompt }, StartPageRow, _input, "", allowEmpty: true, cancellationToken).ConfigureAwait(false);
                if (typed is InputResult.Submitted submitted)
                {
                    string feedback = submitted.Text.ReplaceLineEndings(" ").Trim();
                    return new PlanVerdict(PlanChoice.Refine, feedback.Length == 0 ? null : feedback);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    return new PlanVerdict(PlanChoice.Refine);
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }
}
