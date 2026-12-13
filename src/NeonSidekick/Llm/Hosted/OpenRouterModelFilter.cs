using NeonSidekick.UI;

namespace NeonSidekick.Llm.Hosted;

/// <summary>The OpenRouter model picker's orders (2026-12-13, Item #1): A to Z, newest first, cheapest first, widest window first.</summary>
public enum OpenRouterModelSort
{
    Name,
    Newest,
    Price,
    Context,
}

/// <summary>
/// The OpenRouter model picker's buttons (2026-12-13, Item #1, the user's picks: its list runs to some 300 models): the maker, a price ceiling, a
/// window floor, reasoning and pictures switches and the order, kept for the run (never saved; <see cref="None"/> at each start). Built like
/// <see cref="EmbeddedLlm.EmbeddedModelFilter"/>: <see cref="Buttons"/> and <see cref="Press"/> read one layout, <see cref="Matches"/> and
/// <see cref="Arrange"/> the list. Pure.
/// </summary>
/// <param name="Maker">The id's part before its slash (<c>anthropic</c>), case ignored; null for every maker.</param>
/// <param name="Price">The price stop: 0 any, 1 free, 2 at most $1 and 3 at most $5 per million input tokens (<see cref="PriceCaps"/>).</param>
/// <param name="Window">The window stop: 0 any, then 128k+, 256k+, 1M+ (<see cref="WindowFloors"/>).</param>
/// <param name="Reasons">Only models whose list entry carries reasoning.</param>
/// <param name="Pictures">Only models that take pictures.</param>
/// <param name="Sort">The order shown.</param>
public sealed record OpenRouterModelFilter(string? Maker, int Price, int Window, bool Reasons, bool Pictures, OpenRouterModelSort Sort)
{
    /// <summary>Nothing set: every model, A to Z, today's list.</summary>
    public static readonly OpenRouterModelFilter None = new(null, 0, 0, false, false, OpenRouterModelSort.Name);

    /// <summary>The price stops' ceilings in dollars per million input tokens; null for any. Pinned.</summary>
    public static readonly IReadOnlyList<decimal?> PriceCaps = [null, 0m, 1m, 5m];

    /// <summary>The window stops' floors in tokens; 0 for any. Pinned.</summary>
    public static readonly IReadOnlyList<int> WindowFloors = [0, 128_000, 256_000, 1_000_000];

    public const int MakerIndex = 0;
    public const int PriceIndex = 1;
    public const int WindowIndex = 2;
    public const int ReasonsIndex = 3;
    public const int PicturesIndex = 4;
    public const int SortIndex = 5;

    public const char MakerKey = 'm';
    public const char PriceKey = 'p';
    public const char WindowKey = 'c';
    public const char ReasonsKey = 'r';
    public const char PicturesKey = 'i';
    public const char SortKey = 'o';

    /// <summary>The longest a maker's name shows on its button, in cells; a longer one is cut with <c>…</c>, so the row never widens. Pinned.</summary>
    public const int MakerCells = 16;

    /// <summary>Whether any button thins the list (the order never does).</summary>
    public bool Active => Maker is not null || Price != 0 || Window != 0 || Reasons || Pictures;

    /// <summary>The maker of <paramref name="id"/>: its part before the slash (<c>openrouter/auto</c> is <c>openrouter</c>'s), the whole id without one.</summary>
    public static string MakerOf(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.IndexOf('/', StringComparison.Ordinal) is > 0 and var slash ? id[..slash] : id;
    }

    /// <summary>The buttons in their order, each lit while it thins the list; the sort's never is, its title names the order.</summary>
    public IReadOnlyList<MenuButton> Buttons() =>
    [
        new(HostedText.MakerButton(Maker), MakerKey, Maker is not null),
        new(HostedText.PriceButton(Price), PriceKey, Price != 0),
        new(HostedText.WindowButton(Window), WindowKey, Window != 0),
        new(HostedText.ReasoningButton, ReasonsKey, Reasons),
        new(HostedText.PicturesButton, PicturesKey, Pictures),
        new(HostedText.SortButton(Sort), SortKey),
    ];

    /// <summary>
    /// <see cref="Buttons"/>' layout with each at its widest title (the maker's at <see cref="MakerCells"/> or the longest of <paramref name="makers"/>):
    /// whether they share one row is decided on these, so a press never makes the row jump. Pure.
    /// </summary>
    public static IReadOnlyList<MenuButton> WidestButtons(IEnumerable<string> makers)
    {
        ArgumentNullException.ThrowIfNull(makers);
        static string Widest(IEnumerable<string> titles) => titles.MaxBy(TextCells.Width)!;
        return
        [
            new(Widest([HostedText.MakerButton(null), .. makers.Select(m => HostedText.MakerButton(m))]), MakerKey),
            new(Widest(Enumerable.Range(0, PriceCaps.Count).Select(HostedText.PriceButton)), PriceKey),
            new(Widest(Enumerable.Range(0, WindowFloors.Count).Select(HostedText.WindowButton)), WindowKey),
            new(HostedText.ReasoningButton, ReasonsKey),
            new(HostedText.PicturesButton, PicturesKey),
            new(Widest(Enum.GetValues<OpenRouterModelSort>().Select(HostedText.SortButton)), SortKey),
        ];
    }

    /// <summary>
    /// The filter after the button at <paramref name="index"/> is pressed: price and window step to the next stop, wrapping; the switches flip; the
    /// sort steps to the next order. The maker's opens its own list (the picker's), so its press changes nothing here, nor does any other index.
    /// </summary>
    public OpenRouterModelFilter Press(int index) => index switch
    {
        PriceIndex => this with { Price = (Price + 1) % PriceCaps.Count },
        WindowIndex => this with { Window = (Window + 1) % WindowFloors.Count },
        ReasonsIndex => this with { Reasons = !Reasons },
        PicturesIndex => this with { Pictures = !Pictures },
        SortIndex => this with { Sort = (OpenRouterModelSort)(((int)Sort + 1) % Enum.GetValues<OpenRouterModelSort>().Length) },
        _ => this,
    };

    /// <summary>
    /// Whether <paramref name="id"/> passes with what its list entry says (<paramref name="facts"/>, null for none). A price stop takes the input price
    /// per million tokens; free is both prices 0; a router's (negative) or an unknown price passes only any. The window is the one the footer shows.
    /// Pictures needs a known yes.
    /// </summary>
    public bool Matches(string id, HostedModelFacts? facts)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (Maker is { } maker && !string.Equals(MakerOf(id), maker, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (PriceCaps[Math.Clamp(Price, 0, PriceCaps.Count - 1)] is { } cap)
        {
            if (facts?.PromptPrice is not { } prompt || prompt < 0)
            {
                return false;
            }

            bool passes = cap == 0
                ? prompt == 0 && facts.CompletionPrice is 0m
                : prompt * 1_000_000m <= cap;
            if (!passes)
            {
                return false;
            }
        }

        if (WindowFloors[Math.Clamp(Window, 0, WindowFloors.Count - 1)] is var floor and > 0 && (facts is null || facts.Window.Tokens < floor))
        {
            return false;
        }

        if (Reasons && facts is not { Reasons: true })
        {
            return false;
        }

        return !Pictures || facts?.Pictures == true;
    }

    /// <summary>
    /// <paramref name="ids"/> in <see cref="Sort"/>'s order: A to Z (case folded, the exact spelling breaking a tie, the model picker's own order);
    /// newest first by <see cref="HostedModelFacts.Created"/>; free first, then the cheapest input; the widest window first. What a sort can't read
    /// (no date, no price, a router's) goes last, and every tie falls back to A to Z.
    /// </summary>
    public List<string> Arrange(IEnumerable<string> ids, Func<string, HostedModelFacts?> facts)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(facts);
        var list = ids.ToList();
        IOrderedEnumerable<string> ordered = Sort switch
        {
            OpenRouterModelSort.Newest => list.OrderBy(id => facts(id)?.Created is null).ThenByDescending(id => facts(id)?.Created),
            OpenRouterModelSort.Price => list.OrderBy(id => facts(id)?.PromptPrice is not >= 0m).ThenBy(id => facts(id)?.PromptPrice is >= 0m and var p ? p : 0m),
            OpenRouterModelSort.Context => list.OrderBy(id => facts(id) is null).ThenByDescending(id => facts(id)?.Window.Tokens ?? 0),
            _ => list.OrderBy(_ => 0),
        };
        return [.. ordered.ThenBy(id => id, StringComparer.OrdinalIgnoreCase).ThenBy(id => id, StringComparer.Ordinal)];
    }
}
