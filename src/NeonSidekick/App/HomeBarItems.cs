using NeonSidekick.Emojis;
using NeonSidekick.HomeAssistant;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>What one home bar item names: a whole area (room), one entity, or the app's own shopping list (later on 2026-10-12).</summary>
public enum HomeItemKind
{
    Area,
    Entity,
    Shopping,
    Divider,   // 2026-10-13, the user's ask: a dim │ between chips, any number of them (divider:1, divider:2…)
    Monitors,  // 2026-10-23, the monitors plan: one 🖥️ for every monitor of this PC (monitors:all)
}

/// <summary>What <c>/homebar</c> saves (<see cref="HomeBarItems.Toggle"/>): the items shown (empty: hidden), the ones a later show brings back, and whether there is nothing to show yet (the picker opens instead).</summary>
public sealed record HomeToggle(List<string> Items, List<string>? LastItems, bool NeedsPicker = false)
{
    /// <summary>Writes the toggle into <paramref name="d"/> (2026-11-08, the review: one writer for <c>/homebar</c> and the picker's <b>bar:</b>).</summary>
    public void SaveTo(Settings.AppSettingsData d)
    {
        ArgumentNullException.ThrowIfNull(d);
        d.HomeBarItems = Items;
        d.HomeBarLastItems = LastItems;
    }
}

/// <summary>
/// The home bar's items (2026-10-12, the user's ask: a bar of Home Assistant rooms and devices under the perf bar, the user
/// choosing what is on it and in what order): one reference per chip, <c>area:&lt;area_id&gt;</c> or
/// <c>entity:&lt;entity_id&gt;</c>, saved in <see cref="Settings.AppSettingsData.HomeBarItems"/>. The perf bar's shape with one
/// difference: <b>the saved order is the bar's order</b>, which the picker's move keys change (<see cref="Move"/>). Null or
/// empty is no bar: there is no default, a home is the user's own. <see cref="Resolve"/> is the one place the saved list
/// becomes the items; a display setting, so a malformed reference is dropped without a warning (the pane's tick reads it). Since
/// later on 2026-10-13 (the user's ask) the order is in three groups, pinned left, center or right (<see cref="Sides"/>), the
/// saved list holding them in that order and the two side lists naming the left and the right ones.
/// </summary>
public static class HomeBarItems
{
    public const string AreaPrefix = "area:";

    public const string EntityPrefix = "entity:";

    public const string ShoppingPrefix = "shopping:";

    /// <summary>The monitors' prefix (2026-10-23): not <c>monitor:</c>, which the screen capture already spells its targets with (<c>monitor:2</c>).</summary>
    public const string MonitorsPrefix = "monitors:";

    /// <summary>
    /// The monitors' item (2026-10-23, the monitors plan): one 🖥️ for all of this PC's monitors, the glyph alone on the bar; its right-click
    /// opens the monitors pane (a Layout tab, a tab per monitor). No name to change (<see cref="IsNameless"/>); its emoji can be. Windows only:
    /// without a monitor system the bar leaves it out and the picker marks it not on this PC.
    /// </summary>
    public const string Monitors = MonitorsPrefix + "all";

    /// <summary>
    /// The shopping list's item (later on 2026-10-12, the user's ask): 🛒 and the lines still to get, the app's own list rather than
    /// Home Assistant's, so it needs no Home Assistant. It has no name to change (<see cref="IsNameless"/>); its emoji can be.
    /// </summary>
    public const string Shopping = ShoppingPrefix + "list";

    /// <summary>The domains an area chip counts and switches: its lights.</summary>
    public static readonly string[] AreaDomains = ["light"];

    /// <summary>The reference for an area.</summary>
    public static string Area(string areaId) => AreaPrefix + areaId;

    /// <summary>The reference for an entity.</summary>
    public static string Entity(string entityId) => EntityPrefix + entityId;

    /// <summary>
    /// A reference's kind and id: <c>area:kitchen</c>, <c>entity:light.desk</c> (the prefix any case, the id trimmed; an
    /// entity id needs its dot). False for anything else. Pure.
    /// </summary>
    public static bool TryParse(string? reference, out HomeItemKind kind, out string id)
    {
        kind = HomeItemKind.Entity;
        id = "";
        string text = reference?.Trim() ?? "";
        if (text.StartsWith(AreaPrefix, StringComparison.OrdinalIgnoreCase))
        {
            kind = HomeItemKind.Area;
            id = text[AreaPrefix.Length..].Trim();
            return id.Length > 0;
        }

        if (text.StartsWith(ItemOrder.DividerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            kind = HomeItemKind.Divider;
            id = text[ItemOrder.DividerPrefix.Length..].Trim();
            return ItemOrder.IsDivider(ItemOrder.DividerPrefix + id);
        }

        if (text.StartsWith(ShoppingPrefix, StringComparison.OrdinalIgnoreCase))
        {
            kind = HomeItemKind.Shopping;
            id = text[ShoppingPrefix.Length..].Trim().ToLowerInvariant();
            return id == "list";
        }

        if (text.StartsWith(MonitorsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            kind = HomeItemKind.Monitors;
            id = text[MonitorsPrefix.Length..].Trim().ToLowerInvariant();
            return id == "all";
        }

        if (text.StartsWith(EntityPrefix, StringComparison.OrdinalIgnoreCase))
        {
            id = text[EntityPrefix.Length..].Trim().ToLowerInvariant();
            return id.IndexOf('.', StringComparison.Ordinal) is > 0 and int dot && dot < id.Length - 1;
        }

        return false;
    }

    /// <summary>A reference in its one spelling (the prefix lower case, an entity id lower case), or null when it is none. Pure.</summary>
    public static string? Normalize(string? reference) =>
        TryParse(reference, out var kind, out string id) ? kind switch { HomeItemKind.Area => Area(id), HomeItemKind.Shopping => Shopping, HomeItemKind.Monitors => Monitors, HomeItemKind.Divider => ItemOrder.DividerPrefix + id, _ => Entity(id) } : null;

    /// <summary>An item with no name to change (later on 2026-10-12, the user's call): the shopping list's 🛒 shows its count alone; a divider (2026-10-13) none at all; the monitors' 🖥️ (2026-10-23) its glyph alone. Pure.</summary>
    public static bool IsNameless(string reference) => TryParse(reference, out var kind, out _) && kind is HomeItemKind.Shopping or HomeItemKind.Divider or HomeItemKind.Monitors;

    /// <summary>Whether <paramref name="reference"/> is the monitors' item (2026-10-23). Pure.</summary>
    public static bool IsMonitors(string reference) => TryParse(reference, out var kind, out _) && kind == HomeItemKind.Monitors;

    /// <summary>Whether <paramref name="reference"/> is a divider's (2026-10-13): a dim │, no chip, no name, no emoji. Pure.</summary>
    public static bool IsDivider(string reference) => TryParse(reference, out var kind, out _) && kind == HomeItemKind.Divider;

    /// <summary>
    /// <paramref name="sides"/> with a new divider at the center's end (2026-10-13, the bar tab's <c>+ Add divider</c>; at the bar's end
    /// until the groups came later that day; <see cref="ItemOrder.NextDivider"/>), and where it landed in <see cref="ItemOrder.Sided.All"/>. Pure.
    /// </summary>
    public static (ItemOrder.Sided Sides, int Index) AddDivider(ItemOrder.Sided sides) => ItemOrder.AddDivider(Centered(sides), -1);

    /// <summary>
    /// The bar in its three groups (later on 2026-10-13, the user's ask: any item pinned left, center or right, and center the one that
    /// wins the room): <paramref name="items"/>' order (<see cref="Resolve"/>) split by <paramref name="left"/> and <paramref name="right"/>
    /// (<see cref="Settings.AppSettingsData.HomeBarLeft"/>, <see cref="Settings.AppSettingsData.HomeBarRight"/>, spelt as <see cref="Normalize"/>
    /// spells them); every other item is center, as the whole bar was until then. A side's id that is not on the bar is ignored. Pure.
    /// </summary>
    public static ItemOrder.Sided Sides(IReadOnlyList<string>? items, IReadOnlyList<string>? left, IReadOnlyList<string>? right) =>
        ItemOrder.SplitCentered(Resolve(items), Resolve(left).ToHashSet(StringComparer.Ordinal), Resolve(right).ToHashSet(StringComparer.Ordinal));

    /// <summary>What saves for <paramref name="sides"/>: the whole order (left, center, right) and each side's items, null for an empty side. Pure.</summary>
    public static (List<string> Items, List<string>? Left, List<string>? Right) SaveSides(ItemOrder.Sided sides) =>
        (sides.All, sides.Left.Count > 0 ? [.. sides.Left] : null, sides.Right.Count > 0 ? [.. sides.Right] : null);

    /// <summary><paramref name="sides"/> with <paramref name="reference"/> added at the center's end, or taken out of whichever group holds it. Pure.</summary>
    public static ItemOrder.Sided Flip(ItemOrder.Sided sides, string reference)
    {
        sides = Centered(sides);
        if (Normalize(reference) is not { } r)
        {
            return sides;
        }

        return sides.All.Contains(r, StringComparer.Ordinal) ? Without(sides, r) : sides with { Center = [.. sides.Center!, r] };
    }

    /// <summary><paramref name="sides"/> without <paramref name="reference"/>, from whichever group holds it (Delete, a flip off): its side goes with it. Pure.</summary>
    public static ItemOrder.Sided Without(ItemOrder.Sided sides, string reference)
    {
        bool Keep(string id) => !string.Equals(id, reference, StringComparison.Ordinal);
        return new ItemOrder.Sided(sides.Left.Where(Keep).ToList(), sides.Right.Where(Keep).ToList(), (sides.Center ?? []).Where(Keep).ToList());
    }

    // An order with a center group, an empty one when it had none.
    private static ItemOrder.Sided Centered(ItemOrder.Sided sides) => sides.HasCenter ? sides : sides with { Center = [] };

    /// <summary>
    /// What the picker lists (2026-11-21, the user's ask: the perf bar's checklist keeps its rows while hidden, so should the home bar's):
    /// the shown items, or, with none shown and some kept by a hide (<paramref name="last"/>), the kept ones with <c>Hidden</c> set, so the
    /// picker lists them dim and its edits change them without showing the bar. Never picked (both empty) is not hidden. Pure.
    /// </summary>
    public static (IReadOnlyList<string> List, bool Hidden) Kept(IReadOnlyList<string>? items, IReadOnlyList<string>? last)
    {
        var shown = Resolve(items);
        if (shown.Count > 0)
        {
            return (shown, false);
        }

        var kept = Resolve(last);
        return kept.Count > 0 ? (kept, true) : (shown, false);
    }

    /// <summary>The items <paramref name="saved"/> names, in its order, each once; malformed ones and nulls skipped. Pure.</summary>
    public static IReadOnlyList<string> Resolve(IReadOnlyList<string>? saved)
    {
        if (saved is null || saved.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<string>(saved.Count);
        foreach (string? one in saved)
        {
            if (Normalize(one) is { } reference && seen.Add(reference))
            {
                items.Add(reference);
            }
        }

        return items;
    }

    /// <summary>Whether <paramref name="items"/> holds <paramref name="reference"/>.</summary>
    public static bool Contains(IReadOnlyList<string> items, string reference) => Normalize(reference) is { } r && items.Contains(r, StringComparer.Ordinal);

    /// <summary>To the top (<see cref="int.MinValue"/>), to the bottom (<see cref="int.MaxValue"/>), or so many places down (positive) or up (negative).</summary>
    public const int Top = int.MinValue;

    public const int Bottom = int.MaxValue;

    /// <summary>
    /// <paramref name="items"/> with the one at <paramref name="index"/> moved by <paramref name="delta"/> (<see cref="Top"/>,
    /// <see cref="Bottom"/>, or a step clamped to the ends), and where it landed. An index out of range moves nothing. Pure.
    /// </summary>
    public static (List<string> Items, int Index) Move(IReadOnlyList<string> items, int index, int delta)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        if (index < 0 || index >= list.Count)
        {
            return (list, index);
        }

        int target = delta switch
        {
            Top => 0,
            Bottom => list.Count - 1,
            _ => (int)Math.Clamp((long)index + delta, 0, list.Count - 1),
        };
        string moved = list[index];
        list.RemoveAt(index);
        list.Insert(target, moved);
        return (list, target);
    }

    /// <summary>
    /// What <c>/homebar</c> saves, pure (<see cref="PerfBarMode.Toggle"/>'s shape): bare, the bar hidden while it shows (its
    /// items kept in <paramref name="last"/>), else shown again with the last ones; <c>on</c> shows, <c>off</c> hides; null
    /// for any other word, the usage error. Showing with nothing ever picked is <see cref="HomeToggle.NeedsPicker"/>.
    /// </summary>
    public static HomeToggle? Toggle(string args, IReadOnlyList<string>? items, IReadOnlyList<string>? last)
    {
        ArgumentNullException.ThrowIfNull(args);
        var shown = Resolve(items);
        string word = args.Trim();
        if (word.Length == 0)
        {
            return shown.Count > 0 ? Hide() : Show();
        }

        if (string.Equals(word, HomeBarText.OnWord, StringComparison.OrdinalIgnoreCase))
        {
            return Show();
        }

        return string.Equals(word, HomeBarText.OffWord, StringComparison.OrdinalIgnoreCase) ? Hide() : null;

        HomeToggle Hide() => new([], shown.Count > 0 ? shown.ToList() : last?.ToList());

        HomeToggle Show()
        {
            if (shown.Count > 0)
            {
                return new(shown.ToList(), last?.ToList());
            }

            var back = Resolve(last);
            return back.Count > 0 ? new(back.ToList(), back.ToList()) : new([], last?.ToList(), NeedsPicker: true);
        }
    }

    /// <summary>
    /// The entity ids the bar keeps current for <paramref name="items"/>: each entity, and each area's lights
    /// (<see cref="AreaDomains"/>, from the registries; none until they are read). Pure.
    /// </summary>
    public static IReadOnlySet<string> EntityIds(IReadOnlyList<string> items, HaCatalog? catalog)
    {
        ArgumentNullException.ThrowIfNull(items);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string item in items)
        {
            if (!TryParse(item, out var kind, out string id))
            {
                continue;
            }

            if (kind == HomeItemKind.Entity)
            {
                ids.Add(id);
            }
            else if (kind == HomeItemKind.Area && catalog is not null)
            {
                ids.UnionWith(catalog.MembersOf(id, AreaDomains));
            }
        }

        return ids;
    }

    /// <summary>
    /// The <c>Home bar</c> row's value: <c>off</c> with nothing on it, else how many items and the first few names
    /// (an area's or an entity's from <paramref name="catalog"/>, the id made readable without one: the settings list has none). Pure.
    /// </summary>
    public static string Value(IReadOnlyList<string>? saved, HaCatalog? catalog)
    {
        var items = Resolve(saved).Where(i => !IsDivider(i)).ToList();   // a divider is no item to count (2026-10-13)
        return items.Count == 0 ? HomeBarText.NoItems : HomeBarText.ItemsValue(items.Select(i => NameOf(i, catalog)).ToList());
    }

    /// <summary>An item's name: the area's, the entity's, else its id made readable (<see cref="Readable"/>). Pure.</summary>
    public static string NameOf(string reference, HaCatalog? catalog)
    {
        if (!TryParse(reference, out var kind, out string id))
        {
            return reference;
        }

        if (kind == HomeItemKind.Area)
        {
            return catalog?.Area(id)?.Name ?? Readable(id);
        }

        if (kind == HomeItemKind.Shopping)
        {
            return HomeBarText.ShoppingName;
        }

        if (kind == HomeItemKind.Divider)
        {
            return HomeBarText.DividerName;
        }

        if (kind == HomeItemKind.Monitors)
        {
            return HomeBarText.MonitorsName;
        }

        return catalog is null ? Readable(id) : catalog.NameOf(id);
    }

    /// <summary>
    /// The alias the chip of <paramref name="reference"/> shows instead of its name (2026-10-12, the user's ask: "Den PC Monitor"
    /// as "PC"; <see cref="Settings.AppSettingsData.HomeBarAliases"/>), trimmed; empty for the emoji alone (later on 2026-10-12, the
    /// user's ask: no name and no value, a room's 🏠 without its 2/5); null for none. Pure.
    /// </summary>
    public static string? AliasOf(IReadOnlyDictionary<string, string>? aliases, string reference) =>
        aliases is not null && !IsNameless(reference) && Normalize(reference) is { } r && aliases.TryGetValue(r, out string? alias) && alias is not null ? alias.Trim() : null;

    /// <summary>
    /// The camera entity id <paramref name="reference"/> names (<c>entity:camera.porch</c> → <c>camera.porch</c>), else null: the one test
    /// of "this item is a camera" (2026-11-13, the review: the chip, the page's tiles and sheet, and the aliases each spelled it out). Pure.
    /// </summary>
    public static string? CameraId(string? reference) =>
        reference is not null && TryParse(reference, out var kind, out string id) && kind == HomeItemKind.Entity
        && string.Equals(HaCatalog.DomainOf(id), Llm.Tools.HaCameraTool.Domain, StringComparison.Ordinal) ? id : null;

    /// <summary>
    /// The camera chips' aliases (2026-11-13, <c>/ha camera</c>: a chip's name is a name the command takes): each camera entity's alias with its
    /// entity id, in the dictionary's order. An empty alias (the emoji alone) names nothing and is left out. Pure.
    /// </summary>
    public static IReadOnlyList<(string Alias, string EntityId)> CameraAliases(IReadOnlyDictionary<string, string>? aliases)
    {
        if (aliases is null)
        {
            return [];
        }

        var found = new List<(string, string)>();
        foreach (var (reference, alias) in aliases)
        {
            if (alias?.Trim() is { Length: > 0 } text && CameraId(reference) is { } id)
            {
                found.Add((text, id));
            }
        }

        return found;
    }

    /// <summary>
    /// The camera entity id one chip alias names (2026-11-13, <c>/ha camera Door</c>): <paramref name="target"/> trimmed, any case, against
    /// <see cref="CameraAliases"/>. Null when no alias matches, when several cameras share it (Home Assistant's names decide then), and
    /// always for a null or blank target. Pure.
    /// </summary>
    public static string? AliasedCamera(string? target, IReadOnlyDictionary<string, string>? aliases)
    {
        string text = target?.Trim() ?? "";
        if (text.Length == 0)
        {
            return null;
        }

        var ids = CameraAliases(aliases).Where(a => string.Equals(a.Alias, text, StringComparison.OrdinalIgnoreCase)).Select(a => a.EntityId)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <summary>
    /// <paramref name="aliases"/> with <paramref name="reference"/>'s alias set to <paramref name="alias"/> (blank: the emoji alone,
    /// later on 2026-10-12; until then blank took it off), or taken out when it is null or the item's own <paramref name="name"/>
    /// (any case); null when none is left, as the setting's default. A malformed reference, or a nameless one
    /// (<see cref="IsNameless"/>), changes nothing. Pure.
    /// </summary>
    public static Dictionary<string, string>? Rename(IReadOnlyDictionary<string, string>? aliases, string reference, string? alias, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var next = aliases is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(aliases, StringComparer.Ordinal);
        if (!IsNameless(reference) && Normalize(reference) is { } r)
        {
            string? text = alias?.Trim();
            if (text is null || string.Equals(text, name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                next.Remove(r);
            }
            else
            {
                next[r] = text;
            }
        }

        return next.Count > 0 ? next : null;
    }

    /// <summary>
    /// The emoji of the user's own the chip of <paramref name="reference"/> shows in place of its glyph (later on 2026-10-12, the
    /// user's ask; <see cref="Settings.AppSettingsData.HomeBarGlyphs"/>): one emoji (<see cref="AvatarRules.Normalize"/>, a
    /// hand-edited word ignored); null for none. Pure.
    /// </summary>
    public static string? GlyphOf(IReadOnlyDictionary<string, string>? glyphs, string reference) =>
        glyphs is not null && Normalize(reference) is { } r && glyphs.TryGetValue(r, out string? glyph) && AvatarRules.Normalize(glyph) is { Length: > 0 } emoji ? emoji : null;

    /// <summary>
    /// <paramref name="glyphs"/> with <paramref name="reference"/>'s emoji set to <paramref name="emoji"/>, or taken out when it is
    /// blank, not one emoji, or the item's own <paramref name="defaultGlyph"/>; null when none is left, as the setting's default
    /// (<see cref="Rename"/>'s shape). A malformed reference changes nothing. Pure.
    /// </summary>
    public static Dictionary<string, string>? SetGlyph(IReadOnlyDictionary<string, string>? glyphs, string reference, string? emoji, string defaultGlyph)
    {
        ArgumentNullException.ThrowIfNull(defaultGlyph);
        var next = glyphs is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(glyphs, StringComparer.Ordinal);
        if (Normalize(reference) is { } r)
        {
            string text = AvatarRules.Normalize(emoji);
            if (text.Length == 0 || string.Equals(text, defaultGlyph.Trim(), StringComparison.Ordinal))
            {
                next.Remove(r);
            }
            else
            {
                next[r] = text;
            }
        }

        return next.Count > 0 ? next : null;
    }

    /// <summary>
    /// The item of <paramref name="items"/> that <paramref name="item"/> names (<c>/homebar name</c>, <c>tap</c>, <c>show</c>): its
    /// reference, its alias, its name or its bare id, in that order, any case; null for none. Pure.
    /// </summary>
    public static string? Find(IReadOnlyList<string> items, string item, HaCatalog? catalog, IReadOnlyDictionary<string, string>? aliases)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        string text = item.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        items = items.Where(i => !IsDivider(i)).ToList();   // a divider is never the one named (2026-10-13)
        if (Normalize(text) is { } reference && items.Contains(reference, StringComparer.Ordinal))
        {
            return reference;
        }

        return items.FirstOrDefault(i => AliasOf(aliases, i) is { Length: > 0 } alias && string.Equals(alias, text, StringComparison.OrdinalIgnoreCase))
            ?? items.FirstOrDefault(i => string.Equals(NameOf(i, catalog), text, StringComparison.OrdinalIgnoreCase))
            ?? items.FirstOrDefault(i => TryParse(i, out _, out string id) && string.Equals(id, text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// <c>/homebar</c>'s argument list (2026-10-27, the user's ask): the seven words with no space typed; after <c>tap </c> and <c>show </c> the
    /// <paramref name="drawn"/> chips (the only ones those reach, so a hidden bar offers none); after <c>name </c> and <c>emoji </c> the
    /// <paramref name="named"/> items (<c>name</c> leaves out a nameless one, offered by its reference); after <c>name &lt;item&gt; =</c> or
    /// <c>emoji &lt;item&gt; =</c> its <see cref="HomeBarText.DefaultWord"/>, once a letter of it is typed (Enter takes an open list's pick, so
    /// a list open on the bare <c>=</c> would take the blank form away); nothing after <c>on</c>, <c>off</c>, <c>edit</c> or any other word.
    /// The lists come from <see cref="Lists"/>. Pure.
    /// </summary>
    public static IReadOnlyList<CompletionItem> Complete(string argText, IReadOnlyList<CompletionItem> drawn, IReadOnlyList<CompletionItem> named)
    {
        ArgumentNullException.ThrowIfNull(argText);
        ArgumentNullException.ThrowIfNull(drawn);
        ArgumentNullException.ThrowIfNull(named);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return MentionCompleter.Matches(HomeBarText.Words.Select(word => new CompletionItem(word, HomeBarText.Describe(word))).ToList(), argText);
        }

        string verb = argText[..space].ToLowerInvariant();
        string head = argText[..(space + 1)];
        int equals = argText.IndexOf('=', StringComparison.Ordinal);
        string after = equals < 0 ? "" : argText[(equals + 1)..].TrimStart();

        // name|emoji <item> then = (2026-12-23, the completion review's #31): the step was never offered, so default came only by typing "= d".
        // Picked with no blank after it (MentionCompleter.TakesSpace), and default still waits for a letter. The items that still match follow it
        // (the review series' #4): with Kitchen and Kitchen Lights both there, the step alone hid the longer name.
        if (equals < 0 && verb is HomeBarText.NameWord or HomeBarText.EmojiWord
            && named.Where(i => argText[head.Length..].StartsWith(i.Text + " ", StringComparison.OrdinalIgnoreCase)).MaxBy(i => i.Text.Length) is { } item)
        {
            string itemHead = argText[..(head.Length + item.Text.Length + 1)];
            return MentionCompleter.Matches([new(itemHead + "=", verb == HomeBarText.NameWord ? HomeBarText.EqualsNameNote : HomeBarText.EqualsEmojiNote),
                .. named.Where(i => verb == HomeBarText.EmojiWord || !IsNameless(i.Text)).Select(i => i with { Text = head + i.Text })], argText);
        }

        IEnumerable<CompletionItem> items = verb switch
        {
            HomeBarText.TapWord or HomeBarText.ShowWord => drawn,
            HomeBarText.NameWord when equals < 0 => named.Where(i => !IsNameless(i.Text)),
            HomeBarText.EmojiWord when equals < 0 => named,
            HomeBarText.NameWord or HomeBarText.EmojiWord when after.Length > 0 =>
                [new(argText[..(argText.Length - after.Length)] + HomeBarText.DefaultWord, verb == HomeBarText.NameWord ? HomeBarText.DefaultNameNote : HomeBarText.DefaultEmojiNote)],
            _ => [],
        };
        return equals >= 0 && verb is HomeBarText.NameWord or HomeBarText.EmojiWord
            ? MentionCompleter.Matches(items.ToList(), argText)
            : MentionCompleter.Matches(items.Select(i => i with { Text = head + i.Text }).ToList(), argText);
    }

    /// <summary>
    /// <see cref="Complete"/>'s two lists (2026-10-27): the drawn chips (dividers left out), and the items <c>name</c> and <c>emoji</c> take —
    /// the drawn chips, else (the bar hidden) <paramref name="saved"/>'s items built as the bar would build them over no live states, named
    /// through <paramref name="catalog"/> and the saved aliases, the monitors' 🖥️ only where <paramref name="monitors"/> (a monitor system;
    /// a profile copied to a Mac keeps it saved, never drawn). Each item is the name the bar shows (the alias, else the name; a nameless item
    /// by its reference), noted with its glyph and reference; distinct by text, any case. A name more than one item shows completes as each
    /// item's reference instead (2026-10-27, the review): the name alone would always reach the first. With <paramref name="naming"/> false
    /// (a verb that never reads the second list) it is empty and no item is built for it (2026-10-27, the review). Pure.
    /// </summary>
    public static (IReadOnlyList<CompletionItem> Drawn, IReadOnlyList<CompletionItem> Named) Lists(IReadOnlyList<HomeChip>? drawnChips, Settings.AppSettingsData saved, HaCatalog? catalog, bool monitors, bool naming = true)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var drawn = (drawnChips ?? []).Where(c => !c.Divider && (monitors || !IsMonitors(c.Reference))).ToList();
        var named = drawn.Count > 0 || !naming
            ? (naming ? drawn : [])
            : Resolve(saved.HomeBarItems).Where(i => !IsDivider(i) && (monitors || !IsMonitors(i)))
                .Select(i => HomeChips.Build(i, NoStates, catalog, HomeChipMark.None, stale: true, saved.HomeBarAliases, saved.HomeBarGlyphs)).ToList();
        return (Items(drawn), Items(named));

        static IReadOnlyList<CompletionItem> Items(IReadOnlyList<HomeChip> chips)
        {
            var shared = chips.Where(c => !IsNameless(c.Reference)).GroupBy(c => c.Shown, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(c => c.Reference).Distinct(StringComparer.Ordinal).Skip(1).Any())
                .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return chips.Select(c => new CompletionItem(IsNameless(c.Reference) || shared.Contains(c.Shown) ? c.Reference : c.Shown, c.Glyph + " " + c.Reference))
                .DistinctBy(i => i.Text, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    private static readonly IReadOnlyDictionary<string, HaLiveEntity> NoStates = new Dictionary<string, HaLiveEntity>(StringComparer.Ordinal);

    /// <summary>An id as words, for where no names are at hand (the settings row): <c>light.desk_lamp</c> → <c>desk lamp</c>, <c>living_room</c> → <c>living room</c>. Pure.</summary>
    public static string Readable(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        int dot = id.IndexOf('.', StringComparison.Ordinal);
        return (dot >= 0 ? id[(dot + 1)..] : id).Replace('_', ' ');
    }
}
