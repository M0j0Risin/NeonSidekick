using NeonSidekick.Perf;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The setting <c>Performance bar</c> as a checklist (2026-09-30, the user's ask: the toolbar's shape — pick the
/// meters, none picked is no bar — in place of the one word that was both the switch and the look): one id per meter, in
/// the bar's order, saved in <see cref="Settings.AppSettingsData.PerformanceBarItems"/>. Null there is <see cref="Defaults"/>
/// (2026-10-02, the user's ask: the bar shown by default, the toolbar's shape; none until then) and an empty list is none:
/// no row, nothing sampled. The network's three (NET, NET↓, NET↑) came with it, each a choice of its own (the user's
/// pick). PROC (2026-10-05, the user's ask) is the last: the model's background processes still running, the app's own count
/// rather than the machine's, so no reader samples it and every look writes it as a number alone (the user's pick); off by default.
/// The look is <see cref="Settings.AppSettingsData.PerformanceBarLook"/>, picked by <c>/perfbar</c> (on the same page's title row until 2026-10-12).
/// <see cref="Resolve"/> is the one place the saved list becomes the set: a display setting, so an unknown word is dropped
/// without a warning. The bar's order is the user's to change since 2026-10-12 (the user's ask, the home bar picker's move keys on
/// this checklist): <see cref="Order"/> over <see cref="Settings.AppSettingsData.PerformanceBarOrder"/>; <see cref="Names"/> is the
/// default order, which <c>⊡ default</c> puts back with the checks. Later on 2026-10-13 (the user's ask: the home bar's pinning) each
/// meter is pinned left, center or right (<see cref="Sides"/>), center by default, so a bar never pinned is centred as it always was.
/// CTX (2026-11-21, the user's ask) sits between NET↑ and PROC: the share of the model's context window in use, counted as the Status bar counts it,
/// passed in by the screen as PROC's count is, so no reader samples it either; off by default until 2026-11-30, then among <see cref="Defaults"/> (the
/// user's ask). A saved order without it gets it after NET↑ (<see cref="ItemOrder.Resolve"/> puts a new id beside its neighbour).
/// TOKS (2026-12-05, the user's ask) sits between CTX and PROC: the Status bar's tok/s figure as a number alone (<see cref="UsageText.TokensPerSecond"/>),
/// passed in by the screen as CTX's share is; off by default, as PROC. A saved order without it gets it after CTX.
/// TTFT (2026-12-06, the user's ask) sits between TOKS and PROC: the latest request's wait for its first token (<see cref="UsageText.FirstTokenWait"/>),
/// passed in by the screen as TOKS' figure is; off by default. A saved order without it gets it after TOKS.
/// </summary>
public static class PerfBarItems
{
    public const string Cpu = "cpu";
    public const string Ram = "ram";
    public const string Gpu = "gpu";
    public const string Vram = "vram";
    public const string Net = "net";
    public const string NetDown = "netdown";
    public const string NetUp = "netup";
    public const string Ctx = "ctx";     // 2026-11-21, the user's ask
    public const string Toks = "toks";   // 2026-12-05, the user's ask
    public const string Ttft = "ttft";   // 2026-12-06, the user's ask
    public const string Proc = "proc";   // 2026-10-05, the user's ask

    /// <summary>Every meter in the bar's order. Pinned.</summary>
    public static readonly string[] Names = [Cpu, Ram, Gpu, Vram, Net, NetDown, NetUp, Ctx, Toks, Ttft, Proc];

    /// <summary>
    /// The default meters: what a bare <c>/perfbar</c> (or Ctrl+F until 2026-10-18) shows when nothing was ever picked — the bar as it
    /// was before the checklist, CPU, RAM, GPU and VRAM, with CTX since 2026-11-30 (the user's ask), TOKS and TTFT since 2026-12-13 (the user's ask: the
    /// neon profile's) — and, since 2026-10-02 (the user's ask, Show
    /// toolbar's shape), what the checklist's <c>⊡ default</c> button checks. <c>Restored</c> until then. What a profile that never chose shows since
    /// later that day (null). In <see cref="Names"/> order, as <see cref="Save"/> writes. Pinned.
    /// </summary>
    public static readonly string[] Defaults = [Cpu, Ram, Gpu, Vram, Ctx, Toks, Ttft];

    /// <summary>The meter's label, the bar's own. Pinned.</summary>
    public static string Title(string id) => id switch
    {
        Cpu => PerfText.CpuLabel,
        Ram => PerfText.RamLabel,
        Gpu => PerfText.GpuLabel,
        Vram => PerfText.VramLabel,
        Net => PerfText.NetLabel,
        NetDown => PerfText.NetDownLabel,
        NetUp => PerfText.NetUpLabel,
        Ctx => PerfText.CtxLabel,
        Toks => PerfText.ToksLabel,
        Ttft => PerfText.TtftLabel,
        Proc => PerfText.ProcLabel,
        _ => id,
    };

    /// <summary>The checklist's dim note beside a meter (the wording <see cref="PerfText"/>'s). Pinned.</summary>
    public static string Describe(string id) => id switch
    {
        Cpu => PerfText.CpuNote,
        Ram => PerfText.RamNote,
        Gpu => PerfText.GpuNote,
        Vram => PerfText.VramNote,
        Net => PerfText.NetNote,
        NetDown => PerfText.NetDownNote,
        NetUp => PerfText.NetUpNote,
        Ctx => PerfText.CtxNote,
        Toks => PerfText.ToksNote,
        Ttft => PerfText.TtftNote,
        Proc => PerfText.ProcNote,
        _ => "",
    };

    /// <summary>
    /// The readers <paramref name="on"/>'s meters need (later on 2026-09-30): the sampler runs those alone, and none at all
    /// with nothing checked. GPU and VRAM are one reader, the network's three another; PROC, CTX, TOKS and TTFT none (the screen supplies them).
    /// </summary>
    public static PerfReads Reads(IReadOnlySet<string> on)
    {
        ArgumentNullException.ThrowIfNull(on);
        var reads = PerfReads.None;
        foreach (string id in on)
        {
            reads |= id switch
            {
                Cpu => PerfReads.Cpu,
                Ram => PerfReads.Ram,
                Gpu or Vram => PerfReads.Gpu,
                Net or NetDown or NetUp => PerfReads.Net,
                _ => PerfReads.None,
            };
        }

        return reads;
    }

    /// <summary>The checklist's name column: "VRAM" (4) plus four.</summary>
    public const int TitleWidth = 8;

    /// <summary>One row of the checklist: the mark, the label and <see cref="Describe"/> dimmed. Pinned.</summary>
    public static string Label(string id, bool on) =>
        Markup.Escape((on ? "[x] " : "[ ] ") + Title(id).PadRight(TitleWidth)) + Theme.DimMarkup(Describe(id));

    /// <summary>The meters <paramref name="saved"/> names: <see cref="Defaults"/> when null (2026-10-02), the known ids (trimmed, any case) otherwise.</summary>
    public static IReadOnlySet<string> Resolve(IReadOnlyList<string>? saved)
    {
        if (saved is null)
        {
            return Defaults.ToHashSet(StringComparer.Ordinal);
        }

        // A null in a hand-edited list is skipped (later on 2026-09-30): this runs on the pane's tick, where a throw repeats.
        var wanted = saved.OfType<string>().Select(w => w.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        return Names.Where(wanted.Contains).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// What saves for <paramref name="on"/>: the ids in <see cref="Names"/> order, an empty list for none — never null, which
    /// is <see cref="Defaults"/> since 2026-10-02 (null was none until then).
    /// </summary>
    public static List<string> Save(IReadOnlySet<string> on)
    {
        ArgumentNullException.ThrowIfNull(on);
        return Names.Where(on.Contains).ToList();
    }

    /// <summary>
    /// The checklist's and the bar's order for <paramref name="saved"/> (<see cref="Settings.AppSettingsData.PerformanceBarOrder"/>,
    /// 2026-10-12): every meter, <see cref="Names"/>' order for null (<see cref="ItemOrder.Resolve"/>).
    /// </summary>
    public static List<string> Order(IReadOnlyList<string>? saved) => ItemOrder.Resolve(saved, Names);

    /// <summary>What saves for <paramref name="order"/>: null for <see cref="Names"/>' own order (<see cref="ItemOrder.Save"/>).</summary>
    public static List<string>? SaveOrder(IReadOnlyList<string> order) => ItemOrder.Save(order, Names);

    /// <summary>
    /// The bar in its three groups (later on 2026-10-13, the user's ask): <see cref="Order"/> of <paramref name="order"/> split by
    /// <paramref name="left"/> and <paramref name="right"/> (<see cref="Settings.AppSettingsData.PerformanceBarLeft"/>,
    /// <see cref="Settings.AppSettingsData.PerformanceBarRight"/>; known ids, trimmed, any case); every other meter is center. Pure.
    /// </summary>
    public static ItemOrder.Sided Sides(IReadOnlyList<string>? order, IReadOnlyList<string>? left, IReadOnlyList<string>? right) =>
        ItemOrder.SplitCentered(Order(order), Known(left), Known(right));

    /// <summary>What saves for a side's meters: null for none, else the ids in the group's order. Pure.</summary>
    public static List<string>? SaveSide(IReadOnlyList<string> side)
    {
        ArgumentNullException.ThrowIfNull(side);
        return side.Count > 0 ? [.. side] : null;
    }

    // The known ids a saved side names; none for null.
    private static HashSet<string> Known(IReadOnlyList<string>? saved) =>
        saved is null ? new HashSet<string>(StringComparer.Ordinal) : Resolve(saved).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The <c>Performance bar</c> row's value: <c>off</c> with nothing checked, else the checked meters and the look —
    /// <c>CPU, RAM, NET↓ · gauge</c>, or <c>all · gauge</c> with every one, in the bar's order (<paramref name="order"/>, the
    /// saved <see cref="Settings.AppSettingsData.PerformanceBarOrder"/>, 2026-10-12; left, center, then right since later on 2026-10-13,
    /// <paramref name="left"/> and <paramref name="right"/>). Pinned.
    /// </summary>
    public static string Value(IReadOnlyList<string>? saved, string? look, IReadOnlyList<string>? order = null, IReadOnlyList<string>? left = null, IReadOnlyList<string>? right = null)
    {
        var on = Resolve(saved);
        if (on.Count == 0)
        {
            return PerfText.NoMeters;
        }

        string meters = on.Count == Names.Length ? PerfText.AllMeters : string.Join(", ", Sides(order, left, right).All.Where(on.Contains).Select(Title));
        return meters + " · " + PerfBarMode.Name(PerfBarMode.Parse(look));
    }
}
