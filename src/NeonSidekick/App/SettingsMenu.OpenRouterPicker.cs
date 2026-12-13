using System.Globalization;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// OpenRouter's model picker (2026-12-13, Item #1, the user's picks): its ~300 models with buttons that stay put on a pinned row under the title,
/// maker, price, window, reasoning, pictures and the order, kept for the run (<see cref="_openRouterFilter"/>, never saved). Every other server keeps
/// <see cref="PickFilteredModelAsync"/>.
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>The OpenRouter picker's buttons for the run: <see cref="OpenRouterModelFilter.None"/> at each start, written at each press.</summary>
    private OpenRouterModelFilter _openRouterFilter = OpenRouterModelFilter.None;

    /// <summary>
    /// The facts the OpenRouter picker reads (2026-12-13, Item #1): every model's entry in <paramref name="listed"/>, only when
    /// <paramref name="baseUrl"/> is OpenRouter; null for every other server, which keeps the plain picker.
    /// </summary>
    public static IReadOnlyDictionary<string, HostedModelFacts>? OpenRouterFacts(ProbeResult listed, Uri? baseUrl) =>
        ReferenceEquals(HostedProviders.For(baseUrl), HostedProviders.OpenRouter) && listed.ModelsJson is { Length: > 0 } json
            ? HostedModels.AllFacts(HostedProviders.OpenRouter, json)
            : null;

    /// <summary>
    /// The picker over OpenRouter's list on the pane (2026-12-13, Item #1): the buttons on a pinned row under the title (two rows when the window is
    /// narrow, decided on each button's widest title), the rows they pass in their order and narrowed by the typed text, the caption counting what
    /// shows. The model in use and the <see cref="FirstListedLabel"/> row always show. Alt+M opens the maker's list (<see cref="PickMakerAsync"/>).
    /// The id chosen, or null on Esc; the pane closes as it lands with <paramref name="close"/>.
    /// </summary>
    private async Task<string?> PickOpenRouterModelAsync(IReadOnlyList<string> ids, int cursor, string title, bool close, Func<string, string?>? notes,
        IReadOnlyDictionary<string, HostedModelFacts> facts, CancellationToken cancellationToken)
    {
        string? inUse = cursor >= 0 && cursor < ids.Count ? ids[cursor] : null;
        string? at = inUse;
        string text = "";
        HostedModelFacts? FactsOf(string id) => facts.TryGetValue(id, out var found) ? found : null;
        List<string> lead = ids.Contains(FirstListedLabel, StringComparer.Ordinal) ? [FirstListedLabel] : [];
        var models = ids.Where(id => !string.Equals(id, FirstListedLabel, StringComparison.Ordinal)).ToList();
        var makers = models.Select(OpenRouterModelFilter.MakerOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        try
        {
            while (true)
            {
                var filter = _openRouterFilter;
                var passing = filter.Arrange(models.Where(id => string.Equals(id, inUse, StringComparison.Ordinal) || filter.Matches(id, FactsOf(id))), FactsOf);
                var shown = lead.Concat(passing).Where(id => MenuFilter.Matches(text, id, null)).ToList();
                int shownModels = shown.Count(id => !string.Equals(id, FirstListedLabel, StringComparison.Ordinal));
                bool joined = TextCells.Width(MenuPane.ButtonRowLead + MenuPane.ButtonRowText(OpenRouterModelFilter.WidestButtons(makers))) <= _pane.ListWidth(false);
                List<string> block = [.. Enumerable.Repeat("", joined ? 1 : 2), ""];
                List<string> rows = shown.Count > 0 ? [.. shown.Select(Markup.Escape)]
                    : text.Length > 0 ? [MenuFilter.NoMatchNameRow(text)] : [Theme.DimMarkup(HostedText.NoFilterMatch)];
                var buttons = filter.Buttons().Select((b, k) => !joined && k == OpenRouterModelFilter.ReasonsIndex ? b with { RowStart = true } : b).ToList();
                var page = new MenuPage(title, [.. block, .. rows], MenuFilter.HintBeforeEsc(HostedText.OpenRouterPickerKeys, text))
                {
                    Placeholder = shown.Count == 0,
                    Filter = text,
                    Caption = HostedText.FilterCaption(text, shownModels, models.Count, filter.Active),
                    Notes = Enumerable.Range(0, block.Count).ToHashSet(),
                    ButtonsAt = 0,
                    PinnedRows = shown.Count > 0 ? block.Count : 0,
                    Buttons = buttons,
                    Footer = (_, row) => row - block.Count is var i && i >= 0 && i < shown.Count && !string.Equals(shown[i], FirstListedLabel, StringComparison.Ordinal)
                        ? ModelFooter(shown[i], string.Equals(shown[i], inUse, StringComparison.Ordinal), notes?.Invoke(shown[i]))
                        : null,
                };
                if (await _pane.PickAsync(page, block.Count + Math.Max(0, at is null ? 0 : shown.IndexOf(at)), cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                if (pick.Filter is { } typed)
                {
                    text = typed;
                    at = null;   // the first row left
                    continue;
                }

                int item = pick.Row - block.Count;
                if (pick.Button >= 0)
                {
                    at = item >= 0 && item < shown.Count ? shown[item] : at;   // the cursor stays on its model while it shows
                    if (pick.Button == OpenRouterModelFilter.MakerIndex)
                    {
                        var (chosen, maker) = await PickMakerAsync(models, filter, FactsOf, title, cancellationToken).ConfigureAwait(false);
                        _openRouterFilter = chosen ? filter with { Maker = maker } : filter;
                    }
                    else
                    {
                        _openRouterFilter = filter.Press(pick.Button);
                    }

                    continue;
                }

                if (item >= 0 && item < shown.Count)
                {
                    return shown[item];
                }
            }
        }
        finally
        {
            if (close)
            {
                _pane.Close();
            }
        }
    }

    /// <summary>
    /// The maker's list (2026-12-13, Item #1): <see cref="HostedText.AllMakers"/> first, then each maker A to Z with how many of its models the other
    /// buttons pass (one with none left out, the chosen one kept), the cursor on the maker set, filtering as it is typed. Whether one was chosen and
    /// which (null for all makers); Esc chooses none, which keeps the one set.
    /// </summary>
    private async Task<(bool Chosen, string? Maker)> PickMakerAsync(IReadOnlyList<string> models, OpenRouterModelFilter filter, Func<string, HostedModelFacts?> facts,
        string title, CancellationToken cancellationToken)
    {
        var others = filter with { Maker = null };
        var passing = models.Where(id => others.Matches(id, facts(id))).ToList();
        var counts = passing.GroupBy(OpenRouterModelFilter.MakerOf, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        if (filter.Maker is { } set && !counts.ContainsKey(set))
        {
            counts[set] = 0;
        }

        var makers = counts.Keys.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ThenBy(m => m, StringComparer.Ordinal).ToList();
        int width = Math.Max(TextCells.Width(HostedText.AllMakers), makers.Count == 0 ? 0 : makers.Max(TextCells.Width)) + 2;
        string Row(string name, int count) => name + new string(' ', Math.Max(1, width - TextCells.Width(name))) + count.ToString(CultureInfo.InvariantCulture).PadLeft(5);
        List<string> rows = [Row(HostedText.AllMakers, passing.Count), .. makers.Select(m => Row(m, counts[m]))];
        int cursor = filter.Maker is { } current ? 1 + makers.FindIndex(m => string.Equals(m, current, StringComparison.OrdinalIgnoreCase)) : 0;
        int? picked = await PickFilteredAsync(rows, Math.Max(0, cursor), title + " › " + HostedText.MakerCrumb, PickKeys, null, null, close: false, cancellationToken).ConfigureAwait(false);
        return picked switch
        {
            null => (false, null),
            0 => (true, null),
            int i => (true, makers[i - 1]),
        };
    }
}
