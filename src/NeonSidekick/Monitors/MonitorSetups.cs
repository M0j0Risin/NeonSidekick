using System.Globalization;
using NeonSidekick.UI;

namespace NeonSidekick.Monitors;

/// <summary>
/// What applying a setup takes (<see cref="MonitorSetups.Steps"/>): the changes in order (the layout, the primary, the input switches toward this PC,
/// then those away from it), the names of the monitors it holds that aren't connected, and whether the end state leaves no screen showing this PC
/// (the one question a setup asks first).
/// </summary>
public sealed record MonitorSetupPlan(IReadOnlyList<MonitorChange> Steps, IReadOnlyList<string> Missing, bool LeavesNoScreen);

/// <summary>What <see cref="MonitorSetups.Capture"/> saw: the setup, and the labels of the monitors on the desktop it couldn't hold (no id, or no input read).</summary>
public sealed record MonitorCapture(MonitorSetup Setup, IReadOnlyList<string> Skipped);

/// <summary>What <see cref="MonitorSetups.Merge"/> made: the target's setups and profile setup, how many were added and replaced, and the names it kept its own of.</summary>
public sealed record MonitorSetupMerge(List<MonitorSetup>? Setups, string? Profile, int Added, int Replaced, IReadOnlyList<string> Kept);

/// <summary>
/// Saved monitor setups (2026-11-30, feature idea #55, the user's design; core only): capture the monitors as they are, plan a setup's changes against
/// the monitors now, the <c>back</c> plan (every monitor to this PC's input), whether a setup is showing now, the Setups table, and the list's edits.
/// A setup's keys are matched to the connected monitors as the input names are (<see cref="MonitorKey.Saved"/>: the same key, else the one held key of
/// that model when exactly one connected monitor has it, a moved cable), so a moved monitor keeps its column. Every change goes through
/// <see cref="MonitorActions.ApplyAsync"/>, which finds its monitor again by <see cref="MonitorInfo.Target"/> after each layout change. Pure.
/// </summary>
public static class MonitorSetups
{
    public const string ExtendKind = "extend";
    public const string DuplicateKind = "duplicate";
    public const string OnlyKind = "only";

    /// <summary>A setup name's longest.</summary>
    public const int MaxName = 24;

    /// <summary>The cell of a part a setup leaves alone.</summary>
    public const string Leaves = "–";

    /// <summary>The names no setup takes: <c>back</c> and <c>none</c> are words of <c>/monitors use</c> and <c>/monitors profile</c>.</summary>
    public static readonly IReadOnlyList<string> Reserved = [MonitorCommand.BackWord, MonitorCommand.NoneWord];

    /// <summary>Why <paramref name="name"/> can't name a setup among <paramref name="existing"/> (any case; <paramref name="except"/> the one being renamed), or null.</summary>
    public static string? NameProblem(string? name, IReadOnlyList<MonitorSetup>? existing, string? except = null)
    {
        string n = name?.Trim() ?? "";
        if (n.Length == 0)
        {
            return MonitorText.SetupNameNeeded;
        }

        if (n.Length > MaxName || !n.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return MonitorText.SetupNameBad(MaxName);
        }

        if (Reserved.Any(r => Same(r, n)))
        {
            return MonitorText.SetupNameReserved(n);
        }

        return existing?.Any(s => Same(s.Name, n) && !Same(s.Name, except)) == true ? MonitorText.SetupNameTaken(n) : null;
    }

    /// <summary>The setup named <paramref name="name"/> (any case), or null.</summary>
    public static MonitorSetup? Find(IReadOnlyList<MonitorSetup>? setups, string? name) =>
        name is null ? null : setups?.FirstOrDefault(s => Same(s.Name, name.Trim()));

    /// <summary>
    /// The monitors as they are now, as a setup named <paramref name="name"/>: extended (with the primary's key when two or more are on the desktop),
    /// duplicated, or one monitor only (with more than one connected); and each monitor's input that reads, under its saved key. A monitor on the
    /// desktop with no key (an indirect or virtual display) or no input read is skipped and named; one off the desktop or duplicated keeps its input
    /// when it reads (a setup restores "the laptop on the right screen", the user's pick, 2026-12-03, the review's #28), its layout left out.
    /// </summary>
    public static MonitorCapture Capture(MonitorState state, MonitorWords words, string name)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(words);
        var topology = state.Topology;
        var active = topology.Active;
        MonitorSetupLayout? layout = topology.Layout switch
        {
            MonitorArrangement.Extended => new MonitorSetupLayout(ExtendKind, null, active.FirstOrDefault(m => m.Primary) is { } p ? words.SavedKey(p) : null),
            MonitorArrangement.Duplicated => new MonitorSetupLayout(DuplicateKind),
            _ when topology.Monitors.Count > 1 && active.Count == 1 && words.SavedKey(active[0]) is { } only => new MonitorSetupLayout(OnlyKind, only),
            _ => null,
        };

        var inputs = new List<MonitorSetupInput>();
        var skipped = new List<string>();
        foreach (var m in topology.Monitors)
        {
            string? key = words.SavedKey(m);
            byte? current = MonitorShowing.Usable(state.InputsOf(m).Current);
            if (key is not null && current is { } code && !m.Shared)
            {
                inputs.Add(new MonitorSetupInput(key, m.Name, Code(code)));
            }
            else if (m.Active && !m.Shared)
            {
                skipped.Add(m.Label);
            }
        }

        return new MonitorCapture(new MonitorSetup(name, layout, inputs), skipped);
    }

    /// <summary>
    /// What applying <paramref name="setup"/> to the monitors in <paramref name="state"/> takes: the layout's change (left out when it changes nothing),
    /// the primary, then each held input that differs from the one read (an unread one is switched), toward this PC first and away from it last. A
    /// setup with a layout never adds a monitor back on its own (no <see cref="MonitorChange.Return"/>): the layout says what is on the desktop. A held
    /// monitor that matches none connected is <see cref="MonitorSetupPlan.Missing"/>. <see cref="MonitorSetupPlan.LeavesNoScreen"/> judges the end
    /// state as a whole (the monitors on the desktop after the layout, each with the setup's input or its own): true when none shows this PC and one did.
    /// </summary>
    public static MonitorSetupPlan Steps(MonitorSetup setup, MonitorState state, MonitorWords words)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(words);
        var topology = state.Topology;
        var held = HeldKeys(setup);
        var steps = new List<MonitorChange>();
        var missing = new List<string>();
        IReadOnlyList<MonitorInfo> after = topology.Active;
        if (setup.Layout is { } layout)
        {
            if (Same(layout.Kind, ExtendKind))
            {
                var extend = MonitorChange.Arrange(MonitorLayout.Extend);
                bool changes = MonitorActions.WouldChange(extend, topology);
                if (changes)
                {
                    steps.Add(extend);
                }

                after = topology.Monitors.Select(m => m with { Active = true, Shared = false }).ToList();
                if (layout.Primary is { } key)
                {
                    if (Match(key, held, topology) is not { } primary)
                    {
                        missing.Add(NameOf(key, setup));
                    }
                    else if (changes || !primary.Primary)
                    {
                        steps.Add(MonitorChange.Arrange(MonitorLayout.Primary, primary));
                    }
                }
            }
            else if (Same(layout.Kind, DuplicateKind))
            {
                var duplicate = MonitorChange.Arrange(MonitorLayout.Duplicate);
                if (MonitorActions.WouldChange(duplicate, topology))
                {
                    steps.Add(duplicate);
                }

                bool shared = topology.Monitors.Count > 1;
                after = topology.Monitors.Select(m => m with { Active = true, Shared = shared }).ToList();
            }
            else if (Same(layout.Kind, OnlyKind) && layout.Only is { } key)
            {
                if (Match(key, held, topology) is not { } only)
                {
                    missing.Add(NameOf(key, setup));
                }
                else
                {
                    var change = MonitorChange.Arrange(MonitorLayout.Only, only);
                    if (MonitorActions.WouldChange(change, topology))
                    {
                        steps.Add(change);
                    }

                    after = [only with { Active = true, Shared = false }];
                }
            }
        }

        var toward = new List<MonitorChange>();
        var away = new List<MonitorChange>();
        var ends = new Dictionary<string, byte>(StringComparer.Ordinal);
        foreach (var input in setup.Inputs)
        {
            if (Match(input.Key, held, topology) is not { } m)
            {
                missing.Add(input.Name);
                continue;
            }

            if (!Mccs.TryParseCode(input.Code, out byte code))
            {
                continue;
            }

            ends[m.Target] = code;
            if (MonitorShowing.Usable(state.InputsOf(m).Current) == code)
            {
                continue;
            }

            var change = state.SwitchTo(m, code, words);
            if (setup.Layout is not null)
            {
                change = change with { Return = false, ExtendsAll = false };
            }

            (state.PcInputOf(m, words) == code ? toward : away).Add(change);
        }

        steps.AddRange(toward);
        steps.AddRange(away);
        bool before = topology.Active.Any(m => state.ShowingOf(m, words).Counts);
        bool afterCounts = after.Any(m => (ends.TryGetValue(m.Target, out byte end)
            ? MonitorShowing.Judge(m, end, null, words.PcInput(m))
            : MonitorShowing.Judge(m, state.InputsOf(m).Current, state.AwayOf(m), words.PcInput(m))).Counts);
        return new MonitorSetupPlan(steps, missing.Distinct(StringComparer.Ordinal).ToList(), before && !afterCounts);
    }

    /// <summary>
    /// <c>/monitors back</c>: each monitor on another input switched to this PC's (the pick, the cable's guess, or the input the app switched it away
    /// from), and each one off the desktop whose read input isn't this PC's (the switch adds it back). It never asks: it only switches toward this PC.
    /// <see cref="MonitorSetupPlan.Missing"/> names those whose PC input isn't known.
    /// </summary>
    public static MonitorSetupPlan Back(MonitorState state, MonitorWords words)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(words);
        var steps = new List<MonitorChange>();
        var unknown = new List<string>();
        foreach (var m in state.Topology.Monitors.Where(m => !m.Shared))
        {
            byte? current = MonitorShowing.Usable(state.InputsOf(m).Current);
            byte? pc = state.PcInputOf(m, words) ?? state.AwayOf(m);
            bool elsewhere = m.Active ? state.ShowingOf(m, words).IsElsewhere : current is not null && pc is not null && pc != current;
            if (!elsewhere)
            {
                continue;
            }

            if (pc is not { } code)
            {
                unknown.Add(m.Label);
                continue;
            }

            steps.Add(state.SwitchTo(m, code, words));
        }

        return new MonitorSetupPlan(steps, unknown, false);
    }

    /// <summary>Whether <paramref name="setup"/> is showing now: every held monitor connected, the layout as it says and every held input read as it says.</summary>
    public static bool Matches(MonitorSetup setup, MonitorState state, MonitorWords words)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.Layout is null && setup.Inputs.Count == 0)
        {
            return false;
        }

        var plan = Steps(setup, state, words);
        return plan.Steps.Count == 0 && plan.Missing.Count == 0;
    }

    /// <summary>A setup's layout as its cell reads: <c>extended</c>, <c>extended, LG primary</c>, <c>duplicated</c>, <c>DELL only</c>, or <see cref="Leaves"/>.</summary>
    public static string LayoutCell(MonitorSetup setup, MonitorSnapshot topology)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(topology);
        var held = HeldKeys(setup);
        string Named(string key) => Match(key, held, topology)?.Name ?? NameOf(key, setup);
        return setup.Layout switch
        {
            { Kind: var k, Primary: { } p } when Same(k, ExtendKind) => MonitorText.ExtendedPrimaryCell(Named(p)),
            { Kind: var k } when Same(k, ExtendKind) => MonitorText.ExtendedCell,
            { Kind: var k } when Same(k, DuplicateKind) => MonitorText.DuplicatedCell,
            { Kind: var k, Only: { } o } when Same(k, OnlyKind) => MonitorText.OnlyCell(Named(o)),
            _ => Leaves,
        };
    }

    /// <summary>
    /// The Setups block: a heading naming the setup showing now and this profile's setup (each only when there is one), then a table — one column a
    /// monitor connected or held by a setup (" (not connected)" on one that isn't), the <c>back</c> row, and a row a setup with its layout and each
    /// monitor's input (<see cref="Leaves"/> for what it leaves alone) — in columns two cells apart, the widest cut with … until it fits
    /// <paramref name="width"/>. With nothing saved, the <c>back</c> row and <see cref="MonitorText.NoSetupsYet"/>.
    /// </summary>
    public static IReadOnlyList<string> Table(IReadOnlyList<MonitorSetup>? setups, MonitorState state, MonitorWords words, string? profileSetup, int width)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(words);
        var list = setups ?? [];
        var topology = state.Topology;
        string? now = list.FirstOrDefault(s => Matches(s, state, words))?.Name;
        string? profile = Find(list, profileSetup)?.Name;
        var lines = new List<string> { MonitorText.SetupsHeading(now, profile) };

        // The columns: each connected monitor, then each held monitor that isn't connected, by key.
        var columns = topology.Monitors.Select(m => (Header: m.Name, Target: (string?)m.Target, Key: (string?)null)).ToList();
        foreach (var setup in list)
        {
            var held = HeldKeys(setup);
            foreach (string key in held)
            {
                if (Match(key, held, topology) is null && !columns.Any(c => string.Equals(c.Key, key, StringComparison.Ordinal)))
                {
                    columns.Add((MonitorText.NotConnectedHeader(NameOf(key, setup)), null, key));
                }
            }
        }

        var rows = new List<string[]>
        {
            new[] { MonitorText.SetupColumn, MonitorText.LayoutColumn }.Concat(columns.Select(c => c.Header)).ToArray(),
            new[] { MonitorCommand.BackWord, Leaves }.Concat(columns.Select(c => c.Target is null ? Leaves : MonitorText.ThisPcTag)).ToArray(),
        };
        foreach (var setup in list)
        {
            var held = HeldKeys(setup);
            var cells = Enumerable.Repeat(Leaves, columns.Count).ToArray();
            foreach (var input in setup.Inputs)
            {
                if (!Mccs.TryParseCode(input.Code, out byte code))
                {
                    continue;
                }

                var m = Match(input.Key, held, topology);
                int at = m is not null ? columns.FindIndex(c => string.Equals(c.Target, m.Target, StringComparison.Ordinal))
                    : columns.FindIndex(c => string.Equals(c.Key, input.Key, StringComparison.Ordinal));
                if (at >= 0)
                {
                    cells[at] = m is not null ? words.Describe(m, code) : words.DescribeByKey(input.Key, code);
                }
            }

            rows.Add(new[] { setup.Name, LayoutCell(setup, topology) }.Concat(cells).ToArray());
        }

        lines.AddRange(Columns(rows, width));
        if (list.Count == 0)
        {
            lines.Add(MonitorText.NoSetupsYet);
        }

        return lines;
    }

    // The rows in columns two cells apart, indented two; the widest column cut a cell at a time until the line fits (none under 4).
    private static IEnumerable<string> Columns(List<string[]> rows, int width)
    {
        int count = rows.Max(r => r.Length);
        int[] widths = Enumerable.Range(0, count).Select(i => rows.Max(r => i < r.Length ? TextCells.Width(r[i]) : 0)).ToArray();
        while (2 + widths.Sum() + 2 * (count - 1) > width && widths.Max() > 4)
        {
            widths[Array.IndexOf(widths, widths.Max())]--;
        }

        return rows.Select(r => ("  " + string.Join("  ", r.Select((cell, i) => TextCells.Cell(cell, widths[i])))).TrimEnd());
    }

    /// <summary><paramref name="setup"/> added, or in place of the one of its name.</summary>
    public static List<MonitorSetup> Save(IReadOnlyList<MonitorSetup>? setups, MonitorSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var list = (setups ?? []).ToList();
        int at = list.FindIndex(s => Same(s.Name, setup.Name));
        if (at >= 0)
        {
            list[at] = setup;
        }
        else
        {
            list.Add(setup);
        }

        return list;
    }

    /// <summary>The setups with <paramref name="from"/> named <paramref name="to"/>, and the profile setup moved with it when it named it.</summary>
    public static (List<MonitorSetup>? Setups, string? Profile) Rename(IReadOnlyList<MonitorSetup>? setups, string? profile, string from, string to)
    {
        var list = (setups ?? []).Select(s => Same(s.Name, from) ? s with { Name = to } : s).ToList();
        return (Saved(list), Same(profile, from) ? to : profile);
    }

    /// <summary>The setups without <paramref name="name"/>, and the profile setup cleared when it named it.</summary>
    public static (List<MonitorSetup>? Setups, string? Profile) Delete(IReadOnlyList<MonitorSetup>? setups, string? profile, string name)
    {
        var list = (setups ?? []).Where(s => !Same(s.Name, name)).ToList();
        return (Saved(list), Same(profile, name) ? null : profile);
    }

    /// <summary>The setups with <paramref name="name"/> moved <paramref name="by"/> places (Shift+↑↓ on the pane), held at the ends.</summary>
    public static List<MonitorSetup>? Move(IReadOnlyList<MonitorSetup>? setups, string name, int by)
    {
        var list = (setups ?? []).ToList();
        int at = list.FindIndex(s => Same(s.Name, name));
        if (at < 0)
        {
            return Saved(list);
        }

        int to = Math.Clamp(at + by, 0, list.Count - 1);
        var setup = list[at];
        list.RemoveAt(at);
        list.Insert(to, setup);
        return Saved(list);
    }

    /// <summary>
    /// <c>/profile push|pull monitors</c>' setups (2026-11-30): <paramref name="from"/>'s merged into <paramref name="to"/>'s by name; a same-named one
    /// replaced under <paramref name="overwrite"/>, else kept and named (one alike counts as neither); the profile setup copied when the target has none
    /// (or under <paramref name="overwrite"/>) and the setup is there after the merge.
    /// </summary>
    public static MonitorSetupMerge Merge(IReadOnlyList<MonitorSetup>? from, string? fromProfile, IReadOnlyList<MonitorSetup>? to, string? toProfile, bool overwrite)
    {
        var list = (to ?? []).ToList();
        int added = 0, replaced = 0;
        var kept = new List<string>();
        foreach (var setup in from ?? [])
        {
            int at = list.FindIndex(s => Same(s.Name, setup.Name));
            if (at < 0)
            {
                list.Add(setup);
                added++;
            }
            else if (Alike(list[at], setup))
            {
                continue;
            }
            else if (overwrite)
            {
                list[at] = setup;
                replaced++;
            }
            else
            {
                kept.Add(list[at].Name);
            }
        }

        string? profile = toProfile;
        if (fromProfile is not null && (toProfile is null || overwrite) && Find(list, fromProfile) is { } there)
        {
            profile = there.Name;
        }

        return new MonitorSetupMerge(Saved(list), profile, added, replaced, kept);
    }

    /// <summary>Whether two setups hold the same (name any case, layout, inputs in order).</summary>
    public static bool Alike(MonitorSetup a, MonitorSetup b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Same(a.Name, b.Name) && a.Layout == b.Layout && a.Inputs.SequenceEqual(b.Inputs);
    }

    /// <summary>A list as the settings keep it: null when empty.</summary>
    public static List<MonitorSetup>? Saved(List<MonitorSetup> list) => list.Count == 0 ? null : list;

    /// <summary>A code as a setup saves it: <c>0f</c>.</summary>
    public static string Code(byte code) => code.ToString("x2", CultureInfo.InvariantCulture);

    /// <summary>The keys <paramref name="setup"/> holds: its inputs' and its layout's.</summary>
    public static IReadOnlyList<string> HeldKeys(MonitorSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var keys = setup.Inputs.Select(i => i.Key).ToList();
        if (setup.Layout?.Only is { } only)
        {
            keys.Add(only);
        }

        if (setup.Layout?.Primary is { } primary)
        {
            keys.Add(primary);
        }

        return keys.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The connected monitor <paramref name="key"/> (one of <paramref name="held"/>) stands for: the same key, else the moved cable's (<see cref="MonitorKey.Saved"/>); null for none.</summary>
    public static MonitorInfo? Match(string key, IReadOnlyList<string> held, MonitorSnapshot topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if (topology.Monitors.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.Ordinal)) is { } exact)
        {
            return exact;
        }

        var connected = topology.Monitors.Select(m => m.Key).ToList();
        return topology.Monitors.FirstOrDefault(m => m.Key is { } k && string.Equals(MonitorKey.Saved(k, held, connected), key, StringComparison.Ordinal));
    }

    // A held key's monitor name: an input's saved name, else the key.
    private static string NameOf(string key, MonitorSetup setup) =>
        setup.Inputs.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.Ordinal))?.Name ?? key;

    private static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
