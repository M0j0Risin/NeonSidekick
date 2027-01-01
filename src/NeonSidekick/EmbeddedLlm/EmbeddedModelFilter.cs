using NeonSidekick.HuggingFace;
using NeonSidekick.UI;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The embedded model lists' filters (later on 2026-09-29, the user's ask): the buttons on the title row of Settings ›
/// Catalog, <c>/server</c>'s LLM server pane and the startup picker — <c>8GB</c> and <c>16GB</c> as radio
/// buttons (<c>32GB</c> too until 2026-10-05, when the user took it out: every model in the catalog is under 32 GB, so it
/// thinned nothing) (one at a time; the lit one pressed again goes dark), <c>uncensored</c> on its own. A size keeps the models
/// at most that big by the size their row shows (<see cref="Bytes"/>; the weights alone were a choice, the setting
/// <c>Embedded filter type</c>, from later on 2026-09-29 until 2026-10-02, the user's call), uncensored the <see cref="EmbeddedModel.Uncensored"/>
/// ones; both together, both. Nothing is saved: every visit to a pane starts at <see cref="None"/> (or <see cref="For"/>).
/// The catalog alone (later still on 2026-09-29, the user's ask) carries <c>installed</c> and <c>uninstalled</c> between the
/// sizes and uncensored, a radio pair of their own (<see cref="Installed"/>; <c>/server</c> lists installed models only).
/// <c>sort size</c> (2026-09-30, the user's ask) is last on every list and no filter: pressed, <see cref="Arrange"/> orders the
/// embedded rows smallest first by the same bytes the sizes measure; pressed again, they keep the catalog's order, which is by
/// name. Not saved either. Later that day (the user's ask) it named the order a press gives — <c>sort size</c> in name
/// order, <c>sort name</c> sorted by size; since 2026-10-02 (the user's ask) it names the order shown — <c>sort (name)</c> in
/// the catalog's order, <c>sort (size)</c> sorted by size — and is still never lit: the title carries the state.
/// <c>drafter</c> (later on 2026-09-30, the user's ask) sits after sort (2026-12-06, the user's ask: sort before drafter;
/// it sat between the size and sort until then), a switch of its own like uncensored: lit, it keeps the models that can draft ahead (<see cref="EmbeddedModel.HasMtp"/>: a drafter file, MTP
/// or DFlash, or a head built into the weights — README's Drafter column, <c>drafter</c> or <c>built in</c>). The catalog's alone since
/// 2026-12-06 (the user's ask: not important on <c>/server</c>, whose buttons read <c>📏 size · ⇅ sort · ⛓️‍💥 uncensored</c>, the last only
/// while an uncensored build is listed).
/// <para>Uncensored flipped later still on 2026-09-30 (the user's ask): the uncensored builds are left out by default, so a
/// visit starts with the normal ones alone; lit, the list is the uncensored builds alone, dark the normal ones alone — two
/// halves, never both. It moved last, after sort size, on the key X; uninstalled took U, and N went. A pane whose model in
/// use is uncensored starts with it lit (<see cref="For"/>, the user's pick), so that row shows.</para>
/// <para>Two cycling buttons since later on 2026-10-13 (the user's call, <c>/queue</c>'s shape): the sizes are one button,
/// <c>size: any|fits|8GB|16GB</c> on S (<see cref="NextSize"/>), and the catalog's installed and uninstalled one more,
/// <c>show: all|installed|uninstalled</c> on I (<see cref="NextInstalled"/>), each lit while it thins the list; sort moved to O.</para>
/// <para><see cref="Fits"/> (2026-11-16, plan lucid-roaming-lantern #43): the size button's first stop after any, offered where a fit mark
/// can be given (<see cref="EmbeddedFit.WhyNone"/> is null), keeps the ✅ and ⚠️ rows. Never saved, as the rest.</para>
/// <para>Uncensored steps through three since 2026-12-31 (the user's ask: <c>/hf</c>'s button, on both panes): 🌗 all (<see cref="AllBuilds"/>),
/// ⛓️‍💥 uncensored, ⛓️ aligned, its title the half in force; with neither <see cref="AllBuilds"/> nor <see cref="Uncensored"/> it is aligned, so
/// <see cref="None"/> keeps what it always kept.</para>
/// Pure: the tests drive it.
/// </summary>
public sealed record EmbeddedModelFilter(int? MaxGb, bool Uncensored, bool? Installed = null, bool SortSize = false, bool Drafter = false, bool Fits = false)
{
    /// <summary>Both halves (2026-12-31): the uncensored test is skipped. Off by default, so <see cref="Uncensored"/> alone says which half.</summary>
    public bool AllBuilds { get; init; }

    /// <summary>Every normal model, the uncensored builds left out (later on 2026-09-30): ⛓️ aligned.</summary>
    public static readonly EmbeddedModelFilter None = new(null, false);

    /// <summary>
    /// A visit's first filter (later on 2026-09-30, the user's pick): <see cref="None"/>, with uncensored on when
    /// <paramref name="inUse"/> — the model in use, never the row under the cursor (2026-12-31) — is an uncensored build, so its row is shown;
    /// all when only uncensored builds are listed, so the list isn't empty (2026-12-31).
    /// </summary>
    public static EmbeddedModelFilter For(EmbeddedModel? inUse, bool uncensoredListed, bool alignedListed) =>
        (inUse is { Uncensored: true } ? None with { Uncensored = true } : None).Judged(uncensoredListed, alignedListed);

    /// <summary>
    /// This filter over a list that changed under it (2026-12-31: a model removed or installed in the catalog): with no uncensored build listed the
    /// button is gone, so both halves' marks go with it; aligned with only uncensored builds listed becomes all. Pure.
    /// </summary>
    public EmbeddedModelFilter Judged(bool uncensoredListed, bool alignedListed) =>
        !uncensoredListed ? this with { Uncensored = false, AllBuilds = false }
        : !alignedListed && !Uncensored ? this with { AllBuilds = true }
        : this;

    /// <summary>
    /// The catalog's first filter (2026-12-02, the user's ask: Settings › Local › Catalog opens on <c>size: fits</c>): <see cref="For"/>
    /// with <see cref="Fits"/> lit where a mark can be given (<paramref name="fit"/> not null), unless <paramref name="inUse"/> isn't marked ✅ or
    /// ⚠️, whose row then wouldn't show (the user's call: <c>any</c> then). <c>/server</c>'s list and the startup picker keep <see cref="For"/>. Pure.
    /// </summary>
    public static EmbeddedModelFilter ForCatalog(EmbeddedModel? inUse, Func<EmbeddedModel, FitMark?>? fit, bool uncensoredListed, bool alignedListed)
    {
        var first = For(inUse, uncensoredListed, alignedListed);
        if (fit is null)
        {
            return first;
        }

        bool inUseShows = inUse is null || fit(inUse) is FitMark.Fits or FitMark.SmallContext;
        return inUseShows ? first with { Fits = true } : first;
    }

    /// <summary>
    /// The catalog's show button (later on 2026-10-13; the installed and uninstalled radio pair from later on 2026-09-29): what it keeps,
    /// <c>show: all</c>, <c>show: installed</c> or <c>show: uninstalled</c>. Pinned.
    /// </summary>
    public static string ShowButton(bool? installed) => "show: " + installed switch
    {
        true => "installed",
        false => "uninstalled",
        _ => "all",
    };

    /// <summary>The show button's key: I (installed and uninstalled were I and U until later on 2026-10-13).</summary>
    public const char ShowKey = 'i';

    /// <summary>What the show button keeps after <paramref name="installed"/>: all, installed, uninstalled, all again. Pure.</summary>
    public static bool? NextInstalled(bool? installed) => installed switch
    {
        null => true,
        true => false,
        false => null,
    };

    /// <summary>The sizes' gigabytes, in the size button's order after <c>any</c> (32 went on 2026-10-05: every catalog model is under it). Pinned.</summary>
    public static readonly int[] Sizes = [8, 16];

    /// <summary>
    /// The size button (later on 2026-10-13; one button per size from later on 2026-09-29): <c>size: any</c>, <c>size: fits</c>
    /// (<paramref name="fits"/>, 2026-11-16), <c>size: 8GB</c>, <c>size: 16GB</c>. Pinned.
    /// </summary>
    public static string SizeTitle(int? maxGb, bool fits = false) => "size: " + (fits ? FitsWord : maxGb is { } gb ? SizeButton(gb) : "any");

    /// <summary>The size button's fit stop's word (2026-11-16, #43). Pinned.</summary>
    public const string FitsWord = "fits";

    /// <summary>The size button's key: S (the sizes were 1 and 2, and S sort, until later on 2026-10-13).</summary>
    public const char SizeKey = 's';

    /// <summary>
    /// The size after <paramref name="maxGb"/> and <paramref name="fits"/>: any, then fits (2026-11-16, #43; skipped unless
    /// <paramref name="canFit"/>, a mark could be given here), then each of <see cref="Sizes"/>, then any again; a size not among them
    /// goes to any. Pure.
    /// </summary>
    public static (int? MaxGb, bool Fits) NextSize(int? maxGb, bool fits, bool canFit)
    {
        if (fits)
        {
            return (Sizes[0], false);
        }

        if (maxGb is not { } gb)
        {
            return canFit ? (null, true) : (Sizes[0], false);
        }

        int at = Array.IndexOf(Sizes, gb);
        return (at < 0 || at + 1 >= Sizes.Length ? null : Sizes[at + 1], false);
    }

    /// <summary>
    /// The uncensored button's title on both panes (2026-12-31, the user's ask; <c>◌ uncensored</c> in the catalog and <c>⛓️‍💥 uncensored</c> on
    /// <c>/server</c>, on or off, until then): the step in force, one of <c>/hf</c>'s <see cref="HfText.UncensoredSteps"/>. Pure.
    /// </summary>
    public string UncensoredTitle => AllBuilds ? HfText.AllTitle : Uncensored ? HfText.UncensoredTitle : HfText.AlignedTitle;

    /// <summary>The uncensored button's key: X (U until later on 2026-09-30).</summary>
    public const char UncensoredKey = 'x';

    /// <summary>
    /// The uncensored button's index: last (later on 2026-09-30): the catalog's after drafter, <c>/server</c>'s after sort (2026-12-06, no
    /// drafter there).
    /// </summary>
    public static int UncensoredIndex(bool withInstalled = false) => (DrafterIndex(withInstalled) ?? SortSizeIndex(withInstalled)) + 1;

    /// <summary>
    /// The sort button's title while sorted by size: the order shown (2026-10-02, the user's ask; <c>sort size</c>, then the
    /// name-order title, until then). Pinned.
    /// </summary>
    public const string SortSizeButton = "⇅ sort (size)";

    /// <summary>The sort button's title in the catalog's (name) order: the order shown (2026-10-02, the user's ask). Pinned.</summary>
    public const string SortNameButton = "⇅ sort (name)";

    /// <summary>The sort button's key: O (S until later on 2026-10-13, when the size button took it).</summary>
    public const char SortSizeKey = 'o';

    /// <summary>
    /// The catalog's drafter button's title (later on 2026-09-30; <c>/server</c> has none since 2026-12-06): the rows' own ⚡ since 2026-12-31 (the
    /// user's ask; ⇉ until then), as <c>/hf</c>'s button. Pinned.
    /// </summary>
    public const string DrafterButton = EmbeddedLlmText.DrafterGlyph + " drafter";

    /// <summary>
    /// The size button's glyph (2026-12-06, the user's ask: the app's glyphs on its buttons): 📏, one code point, two cells; on the catalog's
    /// too since 2026-12-10 (the user's ask). Pinned.
    /// </summary>
    public const string SizeGlyph = "📏";

    /// <summary>
    /// The catalog's show button's glyph, its step's own since 2026-12-31 (the user's pick; ✓ on all three from 2026-12-10), as <c>/hf</c> uses
    /// them: 📦 the whole catalog, ✓ installed, ⬇ to install. Pinned.
    /// </summary>
    public static string ShowGlyph(bool? installed) => installed switch
    {
        true => HfText.InstalledGlyph,
        false => HfText.InstallGlyph,
        _ => HfText.CatalogGlyph,
    };

    /// <summary>The drafter button's key.</summary>
    public const char DrafterKey = 'd';

    /// <summary>The size button's index: first.</summary>
    public const int SizeIndex = 0;

    /// <summary>The catalog's show button's index: after the size.</summary>
    public const int ShowIndex = 1;

    /// <summary>
    /// The sort size button's index: after the size, and after the show button <paramref name="withInstalled"/> (2026-12-06, the user's ask:
    /// sort before drafter).
    /// </summary>
    public static int SortSizeIndex(bool withInstalled = false) => withInstalled ? ShowIndex + 1 : SizeIndex + 1;

    /// <summary>The drafter button's index: the catalog's, after sort (2026-12-06); null on <c>/server</c>'s, which has none since 2026-12-06.</summary>
    public static int? DrafterIndex(bool withInstalled = false) => withInstalled ? SortSizeIndex(withInstalled) + 1 : null;

    /// <summary>
    /// The filters' part of <c>/server</c>'s hint row. Pinned. Shortened later on 2026-09-30 (the user's ask): <c>1 / 2 = GB</c> for the
    /// size buttons, <c>s = sort</c>, <c>x = unc</c>; since later on 2026-10-13 the one size button is <c>s = size</c> and sort <c>o = sort</c>;
    /// <c>d = drafter</c> went 2026-12-06 with the button (the user's ask). Alt keys since 2026-12-09 (Item #11): the picker types to filter.
    /// </summary>
    public const string Keys = "Alt + s size · o sort · x uncensored";

    /// <summary><see cref="Keys"/> while no uncensored build is listed, so the button is hidden (2026-12-06, the user's ask). Pinned.</summary>
    public const string KeysNoUncensored = "Alt + s size · o sort";

    /// <summary>
    /// The settings row's part of the catalog's hint (2026-12-09, Items #2 and #15): KV and VRAM budget, Alt keys (VRAM only off the panes since
    /// 2026-12-10, the user's ask; set in <c>/settings</c>). Pinned.
    /// </summary>
    public const string SettingsAltWords = KvAltWords + " · b budget";

    /// <summary><c>/server</c>'s part (2026-12-29, the user's ask: the VRAM budget left it): the KV cache alone. Pinned.</summary>
    public const string KvAltWords = "k KV";

    /// <summary>
    /// <c>/server</c>'s Alt keys (2026-12-09, Item #2, the user's pick of three: one Alt prefix): the settings row's first when <paramref name="settings"/>
    /// (never the startup picker or an advisor's), then the filters, <c>x uncensored</c> only while an uncensored build is listed, then the catalog's. Pinned.
    /// </summary>
    public static string ServerAltKeys(bool uncensored, bool settings, bool catalog = false) =>
        "Alt + " + (settings ? KvAltWords + " · " : "") + "s size · o sort" + (uncensored ? " · x uncensored" : "") + (catalog ? " · c catalog" : "");

    /// <summary>
    /// <c>/server</c>'s Alt+C into the catalog (Item #11's rule): a hidden button since 2026-12-10, the Embedded section's <c>📦 Manage catalog…</c>
    /// row being the way in shown (the user's ask; the filter row's <c>📦 catalog</c> button before).
    /// </summary>
    public const char CatalogKey = 'c';

    /// <summary>
    /// The catalog's Alt keys, with the show and drafter buttons (later on 2026-09-29 as <c>i / u = inst / uninst</c>; <c>i = show</c> since later on
    /// 2026-10-13), the settings row's first since 2026-12-09 (Item #15). Pinned.
    /// </summary>
    public const string CatalogKeys = CatalogKeysNoUncensored + " · x uncensored";

    /// <summary><see cref="CatalogKeys"/> while the catalog holds no uncensored build, so the button is hidden (2026-12-31), as <c>/server</c>'s. Pinned.</summary>
    public const string CatalogKeysNoUncensored = "Alt + " + SettingsAltWords + " · s size · i show · o sort · d drafter";

    /// <summary>A size button's title: <c>8GB</c>. Pinned.</summary>
    public static string SizeButton(int gb) => gb.ToString(System.Globalization.CultureInfo.InvariantCulture) + "GB";

    /// <summary>
    /// Whether the user's own filters thin the list (sort size thins nothing, so it is not one). ⛓️ aligned is left out though its button is lit:
    /// it is where most visits start, and a row of no known catalog model shows only while this is false.
    /// </summary>
    public bool Active => MaxGb is not null || Fits || Uncensored || Installed is not null || Drafter;

    /// <summary>
    /// The buttons, the lit ones <see cref="MenuButton.On"/>. The catalog's (<paramref name="withInstalled"/>): the size on S, the show button on
    /// I, each lit while it thins the list (later on 2026-10-13), sort on O, drafter on D (sort first since 2026-12-06, the user's ask) and
    /// uncensored on X last (later on 2026-09-30). <c>/server</c>'s (2026-12-06, the user's asks): <c>📏 size</c>, sort and
    /// uncensored, no drafter. On both the uncensored button only while <paramref name="uncensored"/> (an uncensored build is listed; the
    /// catalog's too since 2026-12-31), its title the step in force, lit on uncensored and aligned as <c>/hf</c>'s is. <see cref="Press"/> reads the same layout.
    /// </summary>
    public IReadOnlyList<MenuButton> Buttons(bool withInstalled = false, bool uncensored = true)
    {
        if (!withInstalled)
        {
            var server = new List<MenuButton>(3)
            {
                new(SizeGlyph + " " + SizeTitle(MaxGb, Fits), SizeKey, MaxGb is not null || Fits),
                new(SortSize ? SortSizeButton : SortNameButton, SortSizeKey),   // the order shown, never lit
            };
            if (uncensored)
            {
                server.Add(new MenuButton(UncensoredTitle, UncensoredKey, !AllBuilds));
            }

            return server;
        }

        List<MenuButton> catalog =
        [
            new(SizeGlyph + " " + SizeTitle(MaxGb, Fits), SizeKey, MaxGb is not null || Fits),   // 📏 as /server's since 2026-12-10
            new MenuButton(ShowTitle(Installed), ShowKey, Installed is not null),
            new MenuButton(SortSize ? SortSizeButton : SortNameButton, SortSizeKey),   // the order shown, never lit
            new MenuButton(DrafterButton, DrafterKey, Drafter),
        ];
        if (uncensored)
        {
            catalog.Add(new MenuButton(UncensoredTitle, UncensoredKey, !AllBuilds));
        }

        return catalog;
    }

    /// <summary>The show button's whole title: <c>📦 show: all</c>.</summary>
    private static string ShowTitle(bool? installed) => ShowGlyph(installed) + " " + ShowButton(installed);

    /// <summary>
    /// <see cref="Buttons"/>' layout with each button at its widest title (2026-12-10, Items #7 and #10, the user's pick: whether the settings and
    /// filter buttons share one row is decided on these, never on the values shown, so a press never makes the row jump). Pure.
    /// </summary>
    public static IReadOnlyList<MenuButton> WidestButtons(bool withInstalled = false, bool uncensored = true)
    {
        static string Widest(IEnumerable<string> titles) => titles.MaxBy(UI.TextCells.Width)!;
        string size = SizeGlyph + " " + Widest([SizeTitle(null), SizeTitle(null, fits: true), .. Sizes.Select(gb => SizeTitle(gb))]);
        string sort = Widest([SortSizeButton, SortNameButton]);
        MenuButton[] last = uncensored ? [new MenuButton(Widest(HfText.UncensoredSteps), UncensoredKey)] : [];
        if (!withInstalled)
        {
            return [new(size, SizeKey), new(sort, SortSizeKey), .. last];
        }

        return
        [
            new(size, SizeKey),
            new(Widest([ShowTitle(null), ShowTitle(true), ShowTitle(false)]), ShowKey),
            new(sort, SortSizeKey),
            new(DrafterButton, DrafterKey),
            .. last,
        ];
    }

    /// <summary>
    /// The filter after the button at <paramref name="index"/> of <see cref="Buttons"/> is pressed: the size steps to the next
    /// (<see cref="NextSize"/>), the show button likewise (<see cref="NextInstalled"/>); sort size and drafter flip, uncensored steps all, uncensored, aligned (2026-12-31). Each
    /// leaves the others be; any other index changes nothing. <paramref name="canFit"/> (2026-11-16, #43) has no default, so each
    /// picker says whether its size button may stop at fits.
    /// </summary>
    public EmbeddedModelFilter Press(int index, bool canFit, bool withInstalled = false)
    {
        if (index == SizeIndex)
        {
            var (maxGb, fits) = NextSize(MaxGb, Fits, canFit);
            return this with { MaxGb = maxGb, Fits = fits };
        }

        if (withInstalled && index == ShowIndex)
        {
            return this with { Installed = NextInstalled(Installed) };
        }

        if (DrafterIndex(withInstalled) is int drafter && index == drafter)
        {
            return this with { Drafter = !Drafter };
        }

        if (index == SortSizeIndex(withInstalled))
        {
            return this with { SortSize = !SortSize };
        }

        return index != UncensoredIndex(withInstalled) ? this
            : AllBuilds ? this with { AllBuilds = false, Uncensored = true }
            : Uncensored ? this with { Uncensored = false }
            : this with { AllBuilds = true };
    }

    /// <summary>
    /// Whether <paramref name="model"/> passes. The size is compared as a row shows it — gigabytes of 10⁹ to one decimal, as
    /// <c>ModelStore.SizeLabel</c> writes them — so a row that reads "8 GB" passes 8GB. <paramref name="installed"/> is the
    /// model's state on disk (a paused download is not installed); <c>/server</c>'s rows are all installed. Uncensored picks a
    /// half (later on 2026-09-30): on, the uncensored builds alone; off, the others alone; under <see cref="AllBuilds"/> both (2026-12-31). Under <see cref="Fits"/> (2026-11-16, #43)
    /// only a ✅ or ⚠️ mark from <paramref name="fit"/> passes.
    /// </summary>
    public bool Matches(EmbeddedModel model, bool installed = true, Func<EmbeddedModel, FitMark?>? fit = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (Fits && fit?.Invoke(model) is not (FitMark.Fits or FitMark.SmallContext))
        {
            return false;
        }

        if (!AllBuilds && Uncensored != model.Uncensored)
        {
            return false;
        }

        if (Drafter && !model.HasMtp)
        {
            return false;
        }

        if (Installed is { } wanted && wanted != installed)
        {
            return false;
        }

        if (MaxGb is not { } max)
        {
            return true;
        }

        return Math.Round(Bytes(model) / 1_000_000_000.0, 1, MidpointRounding.AwayFromZero) <= max;
    }

    /// <summary>
    /// The bytes the sizes and sort size measure <paramref name="model"/> by: the size its row shows — the weights, the vision
    /// projector and the drafter (<see cref="EmbeddedModelCatalog.TotalBytes"/>; the only way since 2026-10-02).
    /// </summary>
    public static long Bytes(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return EmbeddedModelCatalog.TotalBytes(model);
    }

    /// <summary>
    /// The rows in the order they are shown (2026-09-30): <paramref name="shown"/> as it is while sort size is dark; lit, the
    /// entries <paramref name="modelAt"/> names a model for are re-ordered among their own slots, smallest first by
    /// <see cref="Bytes"/> and the list's order between equals, and every other entry (a server on the network, the Claude
    /// API) keeps its place.
    /// </summary>
    public List<int> Arrange(List<int> shown, Func<int, EmbeddedModel?> modelAt)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(modelAt);
        if (!SortSize)
        {
            return shown;
        }

        var slots = new List<int>();
        var models = new List<(int Entry, long Bytes)>();
        for (int position = 0; position < shown.Count; position++)
        {
            if (modelAt(shown[position]) is { } model)
            {
                slots.Add(position);
                models.Add((shown[position], Bytes(model)));
            }
        }

        // OrderBy is stable: equal sizes keep the list's order.
        var sorted = models.OrderBy(m => m.Bytes).ToList();
        var arranged = shown.ToList();
        for (int i = 0; i < slots.Count; i++)
        {
            arranged[slots[i]] = sorted[i].Entry;
        }

        return arranged;
    }
}
