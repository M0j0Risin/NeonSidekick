using NeonSidekick.App;
using NeonSidekick.Perf;
using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>One run of the performance bar's row in one style.</summary>
public readonly record struct PerfSegment(string Text, Style Style);

/// <summary>
/// The performance bar's row as the pane writes it: styled runs, and their text for the change check. <paramref name="Shown"/>: the meters
/// drawn whole (2026-12-06, review #20: the Status bar left out CTX and TOKS whenever the bar was up, though a narrow row had dropped them).
/// </summary>
public sealed record PerfRow(IReadOnlyList<PerfSegment> Segments, IReadOnlySet<string>? Shown = null)
{
    /// <summary>The row's text, what the pane compares with the drawn one.</summary>
    public string Text { get; } = string.Concat(Segments.Select(s => s.Text));
}

/// <summary>
/// The performance bar's row (2026-09-29, the user's ask: a third bar under the toolbar with CPU %, RAM %, GPU % and VRAM %,
/// in four looks — "let's do all of them"; since 2026-09-30 the meters the <c>Performance bar</c> checklist checks,
/// <see cref="PerfBarItems"/>, the network's among them — NET a share like the rest, NET↓ and NET↑ written as rates and
/// drawn as shares of the link): <see cref="PerfBarStyle.Text"/> writes each meter's label and value;
/// <see cref="PerfBarStyle.Gauge"/> draws a heavy line in half-cell steps (eighth blocks, a cell tall, until 2026-09-30);
/// <see cref="PerfBarStyle.Led"/> ten segments lit along the theme's gradient (a sparkline look, spark, went on 2026-10-12, the
/// user's call). Values and the gauge's cells take the load's colour (<see cref="LoadColor"/>); labels,
/// separators and unlit cells are dim. Spectre's own charts (<c>BarChart</c>, <c>BreakdownChart</c>) are several rows of
/// the transcript's flow and have no one-row form, so the glyphs are drawn here in the theme's colours. A meter the machine
/// cannot read is left out. Too narrow a window shrinks the meters, then falls back to the text look, then cuts the row.
/// Later on 2026-09-29 (the user's asks) every look is centred on its row (<see cref="Centered"/>; at the row's right for a
/// few hours before), and the text look's values keep four cells as the drawn looks' do (<c>  8%</c>, <c>100%</c>), so
/// nothing shifts as a value gains a digit; a cut row stays at the left. PROC (2026-10-05, the user's ask and pick) is a count, the
/// model's background processes running, passed in: every look writes its label and number alone (no gauge or LEDs —
/// a count has no share to fill), dim at none and <see cref="Theme.Good"/> while any run. Later on 2026-10-13 (the user's ask: the home
/// bar's pinning on this bar too) the meters sit in three groups, pinned left, center or right (<see cref="PerfBarItems.Sides"/>): the left
/// from the row's start, the right ending on its last cell, the center centred between and pushed aside by them, center the default so a
/// bar never pinned is the centred row it was. Pure: the tests drive it.
/// </summary>
public static class PerfBar
{
    /// <summary>A drawn meter's widest, in cells. Pinned.</summary>
    public const int MeterCells = 10;

    /// <summary>Below this share the load is <see cref="Theme.Good"/>; below <see cref="WarnBelow"/> <see cref="Theme.Warn"/>; else <see cref="Theme.Bad"/>.</summary>
    public const double GoodBelow = 60;

    public const double WarnBelow = 85;

    // The widths a drawn meter tries, widest first, before the row falls back to text.
    private static readonly int[] MeterWidths = [MeterCells, 8, 6, 4];

    /// <summary>
    /// The row of the meters <paramref name="items"/> checks (<see cref="PerfBarItems"/>, 2026-09-30) in <paramref name="style"/>
    /// in <paramref name="cells"/> cells; null — no row — with none checked. A checked meter the machine cannot read is left
    /// out, so a row may be empty (GPU alone on a machine without one): the row stays, and the pane's layout with it.
    /// <paramref name="processes"/> is PROC's count, the background processes running. The meters go in <paramref name="order"/>
    /// (the user's, 2026-10-12, <see cref="PerfBarItems.Order"/>; <see cref="PerfBarItems.Names"/> when null), the ones in
    /// <paramref name="left"/> pinned left and those in <paramref name="right"/> pinned right (later on 2026-10-13), the rest center.
    /// Too narrow a row (the home bar's order, the user's call): every meter shrinks together, then the row falls back to the text
    /// look; then the right group's meters go, from its inner end, then the left's, from theirs; then the center (the left group, or the
    /// right, with no center) is cut at the row's left. A meter that goes leaves nothing behind. <paramref name="context"/> is CTX's share
    /// (2026-11-21, the user's ask): the model's context window in use, drawn as a share like CPU's, its value past 100 as the Status bar
    /// writes it; null while the window is unknown, which draws CTX as a dim dash (<see cref="PerfText.CtxUnknown"/>, a review), not left out.
    /// <paramref name="speed"/> is TOKS' figure (2026-12-05, the user's ask): the model's tokens per second, a whole number alone as PROC's
    /// count, a dim dash while null (no reply yet, or another model's).
    /// <paramref name="wait"/> is TTFT's figure (2026-12-06, the user's ask): the latest request's wait for its first token, in seconds
    /// (<see cref="PerfText.Seconds"/>), a dim dash while null.
    /// </summary>
    public static PerfRow? Render(PerfBarStyle style, IReadOnlySet<string> items, PerfSnapshot latest, int cells, int processes = 0, IReadOnlyList<string>? order = null,
        IReadOnlySet<string>? left = null, IReadOnlySet<string>? right = null, double? context = null, double? speed = null, TimeSpan? wait = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return null;
        }

        var none = new HashSet<string>(StringComparer.Ordinal);
        var sides = ItemOrder.SplitCentered(order ?? PerfBarItems.Names, left ?? none, right ?? none);
        var groups = new[] { sides.Left, sides.Center!, sides.Right }.Select(g => Meters(items, latest, processes, context, speed, wait, g)).ToArray();
        if (style != PerfBarStyle.Text)
        {
            foreach (int width in MeterWidths)
            {
                var drawn = groups.Select(g => Drawn(style, g, width)).ToArray();
                if (Width(drawn) <= cells)
                {
                    return Lay(drawn, cells) with { Shown = Ids(groups) };
                }
            }
        }

        var text = groups.Select(Text).ToArray();
        if (Width(text) <= cells)
        {
            return Lay(text, cells) with { Shown = Ids(groups) };
        }

        // Room for the center (later on 2026-10-13): the text look, the right group giving way from its inner end, then the left.
        var kept = groups.Select(g => g.ToList()).ToArray();
        foreach (int side in (int[])[2, 0])
        {
            while (kept[side].Count > 0 && Width(kept.Select(Text).ToArray()) > cells)
            {
                kept[side].RemoveAt(side == 2 ? 0 : kept[side].Count - 1);
            }
        }

        var squeezed = kept.Select(Text).ToArray();
        if (squeezed.Any(g => g.Count > 0) && Width(squeezed) <= cells)
        {
            return Lay(squeezed, cells) with { Shown = Ids(kept) };
        }

        // The last resort cuts one group's row at the left: a meter counts as shown only when its whole text fits, so a CTX cut mid-value
        // still reads as not shown (review #20).
        var group = new[] { groups[1], groups[0], groups[2] }.FirstOrDefault(g => g.Count > 0) ?? [];
        var whole = new HashSet<string>(StringComparer.Ordinal);
        for (int k = 1; k <= group.Count && Width(Text(group.GetRange(0, k))) <= cells; k++)
        {
            whole.Add(group[k - 1].Id);
        }

        return new PerfRow(Cut(Text(group), cells), whole);
    }

    private static HashSet<string> Ids(IEnumerable<List<Meter>> groups) => groups.SelectMany(g => g.Select(m => m.Id)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The least blank between two groups that draw (later on 2026-10-13): a drawn look's separator.</summary>
    public static readonly int GroupGap = TextCells.Width(PerfText.MeterSeparator);

    /// <summary>The load's colour: <see cref="Theme.Good"/> under <see cref="GoodBelow"/>, <see cref="Theme.Warn"/> under <see cref="WarnBelow"/>, else <see cref="Theme.Bad"/>.</summary>
    public static Color LoadColor(double percent) => percent < GoodBelow ? Theme.Good : percent < WarnBelow ? Theme.Warn : Theme.Bad;

    /// <summary>The heavy-line bar for <paramref name="percent"/> in <paramref name="cells"/> cells, in half-cell steps: the filled part, then the track. Pinned.</summary>
    public static (string Filled, string Track) Gauge(double percent, int cells)
    {
        int halves = (int)Math.Round(PerfMath.Clamp(percent) / 100 * cells * 2, MidpointRounding.AwayFromZero);
        int whole = halves / 2;
        bool half = halves % 2 == 1;
        string filled = string.Concat(Enumerable.Repeat(PerfText.GaugeFull, whole)) + (half ? PerfText.GaugeHalf : "");
        int used = whole + (half ? 1 : 0);
        return (filled, string.Concat(Enumerable.Repeat(PerfText.GaugeTrack, cells - used)));
    }

    /// <summary>How many of <paramref name="cells"/> LED segments <paramref name="percent"/> lights (a started segment counts). Pinned.</summary>
    public static int LedsLit(double percent, int cells) => (int)Math.Ceiling(Math.Round(PerfMath.Clamp(percent) / 100 * cells, 6));

    /// <summary>
    /// One meter as the row draws it: its label, the share that fills its gauge, colours it and lights its LEDs, and the value
    /// written after it — the share, or a network direction's rate (2026-09-30). A count (2026-10-05, PROC) is written alone, in
    /// <see cref="Color"/>, with nothing drawn.
    /// </summary>
    private readonly record struct Meter(string Label, double Value, string ValueText, Color? Count = null)
    {
        /// <summary>The meter's <see cref="PerfBarItems"/> id (2026-12-06, review #20): which ones a row shows.</summary>
        public string Id { get; init; } = "";
    }

    /// <summary>The colour a meter's value takes: a count's own, else the load's.</summary>
    private static Style ValueStyle(Meter meter) => new(meter.Count ?? LoadColor(meter.Value));

    private static List<Meter> Meters(IReadOnlySet<string> items, PerfSnapshot latest, int processes, double? context, double? speed, TimeSpan? wait, IReadOnlyList<string> order)
    {
        var meters = new List<Meter>(PerfBarItems.Names.Length);
        foreach (string id in order.Where(items.Contains))
        {
            int before = meters.Count;
            switch (id)
            {
                case PerfBarItems.Cpu: Share(PerfText.CpuLabel, s => s.Cpu); break;
                case PerfBarItems.Ram: Share(PerfText.RamLabel, s => s.Ram); break;
                case PerfBarItems.Gpu: Share(PerfText.GpuLabel, s => s.Gpu); break;
                case PerfBarItems.Vram: Share(PerfText.VramLabel, s => s.Vram); break;
                case PerfBarItems.Net: Share(PerfText.NetLabel, s => PerfMath.NetPercent(s.NetDown, s.NetUp, s.NetLink)); break;
                case PerfBarItems.NetDown: Rate(PerfText.NetDownLabel, s => s.NetDown); break;
                case PerfBarItems.NetUp: Rate(PerfText.NetUpLabel, s => s.NetUp); break;
                case PerfBarItems.Ctx:
                    // 2026-11-21: the screen's figure, no reader's. Its value past 100 as the Status bar shows it (the gauge clamps), and a
                    // dim dash while the window is unknown, written alone as a count is, so a bar of CTX alone is never a blank row (a review).
                    meters.Add(context is { } share
                        ? new Meter(PerfText.CtxLabel, PerfMath.Clamp(share), PerfText.Share(share))
                        : new Meter(PerfText.CtxLabel, 0, PerfText.CtxUnknown, Theme.Dim));
                    break;
                case PerfBarItems.Toks:
                    // 2026-12-05: the Status bar's tok/s rounded as UsageText.Speed's F0 rounds (to even at a half, Math.Round's default too).
                    meters.Add(speed is { } rate
                        ? new Meter(PerfText.ToksLabel, 0, PerfText.Count((int)Math.Round(rate)), Theme.Good)
                        : new Meter(PerfText.ToksLabel, 0, PerfText.CtxUnknown, Theme.Dim));
                    break;
                case PerfBarItems.Ttft:
                    // 2026-12-06: the latest request's wait, in TOKS' color, a dim dash until one is known.
                    meters.Add(wait is { } seconds
                        ? new Meter(PerfText.TtftLabel, 0, PerfText.Seconds(seconds), Theme.Good)
                        : new Meter(PerfText.TtftLabel, 0, PerfText.CtxUnknown, Theme.Dim));
                    break;
                case PerfBarItems.Proc:
                    meters.Add(new Meter(PerfText.ProcLabel, 0, PerfText.Count(processes), processes > 0 ? Theme.Good : Theme.Dim));
                    break;
            }

            if (meters.Count > before)
            {
                meters[^1] = meters[^1] with { Id = id };
            }
        }

        return meters;

        void Share(string label, Func<PerfSnapshot, double?> read)
        {
            if (read(latest) is { } value)
            {
                meters.Add(new Meter(label, PerfMath.Clamp(value), PerfText.Percent(value)));
            }
        }

        // A direction's rate (2026-09-30): written as bits/s, drawn as its share of the link (none while the link is unknown).
        void Rate(string label, Func<PerfSnapshot, double?> rate)
        {
            if (rate(latest) is { } value)
            {
                meters.Add(new Meter(label, PerfMath.LinkPercent(value, latest.NetLink) ?? 0, PerfText.Rate(value)));
            }
        }
    }

    private static List<PerfSegment> Text(List<Meter> meters)
    {
        var row = new List<PerfSegment>();
        foreach (var meter in meters)
        {
            if (row.Count > 0)
            {
                row.Add(new PerfSegment(PerfText.TextSeparator, Theme.DimText));
            }

            row.Add(new PerfSegment(meter.Label + " ", Theme.DimText));
            row.Add(new PerfSegment(meter.ValueText, ValueStyle(meter)));
        }

        return row;
    }

    private static List<PerfSegment> Drawn(PerfBarStyle style, List<Meter> meters, int cells)
    {
        var row = new List<PerfSegment>();
        foreach (var meter in meters)
        {
            if (row.Count > 0)
            {
                row.Add(new PerfSegment(PerfText.MeterSeparator, Theme.DimText));
            }

            row.Add(new PerfSegment(meter.Label + " ", Theme.DimText));
            if (meter.Count is not null)
            {
                row.Add(new PerfSegment(meter.ValueText, ValueStyle(meter)));   // four cells, as a share's: nothing shifts
                continue;
            }

            switch (style)
            {
                case PerfBarStyle.Gauge:
                    var (filled, track) = Gauge(meter.Value, cells);
                    row.Add(new PerfSegment(filled, new Style(LoadColor(meter.Value))));
                    row.Add(new PerfSegment(track, Theme.DimText));
                    break;
                default:
                    int lit = LedsLit(meter.Value, cells);
                    for (int i = 0; i < cells; i++)
                    {
                        row.Add(i < lit
                            ? new PerfSegment(PerfText.LedOn, new Style(Theme.SampleGradient(cells == 1 ? 0 : i / (double)(cells - 1), Theme.GradientStops)))
                            : new PerfSegment(PerfText.LedOff, Theme.DimText));
                    }

                    break;
            }

            row.Add(new PerfSegment(" " + meter.ValueText, new Style(LoadColor(meter.Value))));
        }

        return row;
    }

    /// <summary>
    /// The three groups (left, center, right) on one row of <paramref name="cells"/> (later on 2026-10-13): the left from column 0, the
    /// right ending on the last cell, the center centred on the row — half the room, the odd cell at its right — and pushed aside by them,
    /// <see cref="GroupGap"/> at least between two. The center alone is the centred row the bar always drew; an empty row stays empty.
    /// </summary>
    private static PerfRow Lay(IReadOnlyList<List<PerfSegment>> groups, int cells)
    {
        var (left, center, right) = (groups[0], groups[1], groups[2]);
        int rightStart = cells - Width(right);
        int centerStart = 0;
        if (center.Count > 0)
        {
            int min = left.Count > 0 ? Width(left) + GroupGap : 0;
            int max = (right.Count > 0 ? rightStart - GroupGap : cells) - Width(center);
            centerStart = Math.Clamp((cells - Width(center)) / 2, min, Math.Max(min, max));
        }

        var row = new List<PerfSegment>();
        int at = 0;
        foreach (var (group, start) in new[] { (left, 0), (center, centerStart), (right, rightStart) })
        {
            if (group.Count == 0)
            {
                continue;
            }

            if (start > at)
            {
                row.Add(new PerfSegment(new string(' ', start - at), Style.Plain));
                at = start;
            }

            row.AddRange(group);
            at += Width(group);
        }

        return new PerfRow(row);
    }

    // The groups' cells together, GroupGap between two that draw.
    private static int Width(IReadOnlyList<List<PerfSegment>> groups)
    {
        var drawn = groups.Where(g => g.Count > 0).ToList();
        return drawn.Sum(Width) + GroupGap * Math.Max(0, drawn.Count - 1);
    }

    private static int Width(IEnumerable<PerfSegment> row) => row.Sum(s => TextCells.Width(s.Text));

    /// <summary>The runs cut to <paramref name="cells"/> cells, the last one shortened where the edge falls.</summary>
    private static List<PerfSegment> Cut(List<PerfSegment> row, int cells)
    {
        var cut = new List<PerfSegment>();
        int left = Math.Max(0, cells);
        foreach (var segment in row)
        {
            int width = TextCells.Width(segment.Text);
            if (width <= left)
            {
                cut.Add(segment);
                left -= width;
                continue;
            }

            if (left > 0)
            {
                cut.Add(segment with { Text = segment.Text[..left] });   // the text look is one cell per character
            }

            break;
        }

        return cut;
    }
}
