using NeonSidekick.Bench;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

// ── /bench missing's checklist (2026-12-28) ────────────────────────────────

internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The checklist before a batch (2026-12-28, the user's pick): <see cref="BenchText.MissingStartRow"/> on top, always shown, then a row per model with the
    /// levels it lacks under its server's heading, all ticked but a server off the local network, whose row says why. The count over the list follows
    /// the ticks. The ticked models, or null for Esc.
    /// </summary>
    public async Task<IReadOnlyList<BenchTarget>?> PickBenchMissingAsync(BenchMissingList list, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        var on = list.Ticked.ToHashSet(ReferenceEqualityComparer.Instance);
        var filter = new ChecklistFilter();
        int cursor = 0;
        try
        {
            while (true)
            {
                var (page, matches, targetOf) = BenchMissingPage(list, t => on.Contains(t));
                if (await PickFilteredChecklistAsync(page, matches, cursor, filter, cancellationToken, ChecklistButtons).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                if (pick.Row < 0 && pick.Button < 0)
                {
                    continue;   // the no-match row
                }

                cursor = pick.Row >= 0 ? pick.Row : cursor;
                var pressed = pick.Shown.Select(i => targetOf[i]).OfType<BenchTarget>();
                if (pick.Button == SelectAllIndex)
                {
                    on.UnionWith(pressed);
                }
                else if (pick.Button == SelectNoneIndex)
                {
                    on.ExceptWith(pressed);
                }
                else if (targetOf[pick.Row] is { } target)
                {
                    if (!on.Remove(target))
                    {
                        on.Add(target);
                    }
                }
                else if (on.Count > 0)
                {
                    return [.. list.Targets.Where(t => on.Contains(t))];
                }
                else
                {
                    Sink.Notice(BenchText.MissingNothingTicked);
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>The checklist's page: its rows, the text each is filtered by (null: always shown), and each row's model (null for Start, a heading). Pure.</summary>
    internal static (MenuPage Page, IReadOnlyList<string?> Matches, IReadOnlyList<BenchTarget?> TargetOf) BenchMissingPage(BenchMissingList list, Func<BenchTarget, bool> ticked)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(ticked);
        int width = list.Targets.Count == 0 ? 0 : list.Targets.Max(t => TextCells.Width(t.Name)) + 2;
        var rows = new List<string> { Markup.Escape(BenchText.MissingStartRow) };
        var matches = new List<string?> { null };
        var targetOf = new List<BenchTarget?> { null };
        var headings = new HashSet<int>();
        string? group = null;
        foreach (var target in list.Targets)
        {
            if (target.Group != group)
            {
                group = target.Group;
                headings.Add(rows.Count);
                rows.Add(SectionRule.Markup(group));
                matches.Add("");
                targetOf.Add(null);
            }

            string levels = BenchText.MissingLevels(target);
            rows.Add(Markup.Escape((ticked(target) ? "[x] " : "[ ] ") + target.Name + new string(' ', width - TextCells.Width(target.Name))) + Theme.DimMarkup(levels));
            matches.Add(target.Name + " " + levels);
            targetOf.Add(target);
        }

        var page = new MenuPage(BenchText.MissingTitle, rows, BenchText.MissingKeys)
        {
            SpaceToggles = true,
            Headings = headings,
            Caption = string.Join('\n', list.Notes.Prepend(BenchText.MissingCount([.. list.Targets.Where(ticked)], list.Complete))),
            CaptionKeepLines = true,
            CaptionGap = true,
            Footer = (_, _) => new MenuFooter(BenchText.MissingFooter) { KeepLines = true },
        };
        return (page, matches, targetOf);
    }
}
