using System.Globalization;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Models tab (2026-11-21, feature idea #7: a scorecard from real use) ─────────────────────────────────────────────────────────────
// One row per model over the saved turns (SessionStore.ModelStats), the seven figures right-aligned, each column as wide as its widest figure
// (2026-11-22, the review's #94), the right-most dropped when even the narrowest model column wouldn't fit; the model column takes what is left, a long id cut in the middle so its size and quant suffix stay, and written whole on a
// dim line under the table (the pane scrolls text; it has no row to select). The PC's alone: the page's usage card stays the Statistics.
// Since 2026-11-27 the table is the Bench tab's In use section (UsageText.Bench.cs), the tab named for /bench's results beside it.
// Since 2026-11-29 (the user's ask and picks) it is the Context tab's Models section, under the tree and above Trend (ModelsSection), and
// /usage models opens Context at it.
// Since 2026-11-30 (the user's ask and picks) the full table is Bench's again, at its top as Models (no Model column word, no rules, the
// model in use marked), and Context keeps a one-row copy headed Model (ModelSection: the model in use, unmarked); /usage models is gone.

public static partial class UsageText
{
    /// <summary>
    /// The Models table's heading (2026-11-29, the user's pick of a name for In use): Context's section until 2026-11-30, Bench's top since
    /// (the user's ask). Pinned.
    /// </summary>
    public const string ModelsHeading = "Models";

    /// <summary>The Context tab's one-model copy's heading (2026-11-30, the user's pick). Pinned.</summary>
    public const string ModelHeading = "Model";

    /// <summary>The copy's line when the model in use has no saved turns (2026-11-30, the user's pick). Pinned.</summary>
    public static string ModelNoTurns(string model) => "No saved turns for " + model + " yet.";

    /// <summary>
    /// What the Models table and its Context copy draw (2026-11-30; <c>ContextModels</c> until then): the saved sessions' models, Session
    /// logging, the privacy note, and the model in use (<c>ShownModelId</c>; null with none connected).
    /// </summary>
    public sealed record ModelsFacts(IReadOnlyList<ModelStat> Stats, bool Logging, bool IsPrivate, string? Current);

    /// <summary>
    /// One <see cref="ModelsRows"/> row drawn (2026-11-30): a marked row's name bold in the accent (<see cref="Theme.MarkedMarkup"/>) and its
    /// figures in their own style; a blank row one empty line.
    /// </summary>
    internal static IRenderable ModelsRowShown((string Text, bool Dim, string? Marked) row)
    {
        var style = row.Dim ? Theme.DimText : Theme.Body;
        if (row.Text.Length == 0)
        {
            return new Text(" ");
        }

        return row.Marked is { } marked
            ? new FittedMarkup(Theme.MarkedMarkup(marked) + "[" + style.ToMarkup() + "]" + Markup.Escape(row.Text[marked.Length..]) + "[/]")
            : new Text(row.Text, style);
    }

    /// <summary>
    /// The Context tab's copy (2026-11-30, the user's ask and picks): its rule over the one row of the model in use (unmarked: the user's call,
    /// with one model there's nothing to pick out), else <see cref="ModelNoTurns"/> dim with the private or logging-off note; empty with no
    /// model connected. <paramref name="width"/> is the body's. Pure.
    /// </summary>
    public static IReadOnlyList<IRenderable> ModelSection(ModelsFacts facts, int width) =>
        [.. ModelCopy(facts, width) is { } rows
            ? rows.Select(r => (IRenderable)new Indented(ModelsRowShown(r), SystemPromptSummary.BodyIndent)).Prepend(new SectionRule(SectionRule.Markup(ModelHeading)))
            : []];

    /// <summary>The copy's plain lines (2026-11-30): its heading's line, then its rows indented; none with no model connected. Pure.</summary>
    public static IEnumerable<string> ModelLines(ModelsFacts facts, int width)
    {
        if (ModelCopy(facts, Math.Max(1, width - SystemPromptSummary.BodyIndent)) is not { } rows)
        {
            yield break;
        }

        yield return SectionRule.Lead + " " + ModelHeading;
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        foreach (var (text, _, _) in rows)
        {
            yield return text.Length == 0 ? "" : indent + text;
        }
    }

    /// <summary>The copy's rows, or null with no model connected: the model in use's stats (by any case, side turns out) through <see cref="ModelsRows"/>.</summary>
    private static IReadOnlyList<(string Text, bool Dim, string? Marked)>? ModelCopy(ModelsFacts facts, int width)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Current is not { } current)
        {
            return null;
        }

        var mine = facts.Stats.Where(s => !SessionText.IsSideTurnModel(s.Model) && s.Model.Equals(current, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count > 0)
        {
            return ModelsRows(mine, facts.Logging, Math.Max(1, width), facts.IsPrivate);
        }

        var rows = new List<(string, bool, string?)>();
        void Wrapped(string text) => rows.AddRange(TextCells.WrapWords(text, Math.Max(1, width)).Select(line => (line, true, (string?)null)));
        Wrapped(ModelNoTurns(current));
        if (facts.IsPrivate)
        {
            Wrapped(PrivateText.UsageNote);
        }
        else if (!facts.Logging)
        {
            Wrapped(ModelsLoggingOff);
        }

        return rows;
    }

    /// <summary>The tab with nothing saved. Pinned.</summary>
    public const string ModelsEmpty = "No saved turns yet. These figures come from saved sessions.";

    /// <summary>
    /// The tab when every saved turn is a command's (2026-11-23): there are saved turns, just none a model answered, so "No saved turns yet"
    /// would be untrue. Alone since 2026-11-28 (Item #7 of the /usage cleanup: the commands' note is gone).
    /// </summary>
    public const string ModelsNoModelTurns = "No turns a model answered are saved yet.";

    /// <summary>The label over the cut ids written whole (2026-11-23, the user's ask: a bare id at the end read as stray).</summary>
    public const string ModelsFullNamesLabel = "Full names:";

    /// <summary>Added to <see cref="ModelsEmpty"/> while Session logging is off.</summary>
    public const string ModelsLoggingOff = "Session logging is off, so new turns aren't saved.";

    /// <summary>The note under the table for a model with fewer than <see cref="ModelsFewTurns"/> turns, which shows dim.</summary>
    public static string ModelsFewNote => "Dim rows: fewer than " + ModelsFewTurns.ToString(CultureInfo.InvariantCulture) + " turns, too few to judge by.";

    /// <summary>The note under the table once a turn from before the per-turn model counted under its session's model.</summary>
    public const string ModelsUntaggedNote = "Turns saved without a model count under their session's model.";   // no version named (2026-11-22, #140, #71)

    /// <summary>A row whose session stored no model.</summary>
    public const string ModelsNoModel = "(no model)";

    /// <summary>Fewer turns than this show dim.</summary>
    public const int ModelsFewTurns = 20;

    /// <summary>The figure columns' headings, each column right-aligned, two cells apart, as wide as its widest figure (#94).</summary>
    internal static readonly string[] ModelsHeadings = ["Turns", "Sessions", "Calls/turn", "Errors", "Canceled", "Out/turn", "tok/s"];

    /// <summary>The model column's narrowest (its heading <c>Model</c> went on 2026-11-30, the user's ask: the section's heading says it).</summary>
    public const int ModelsModelMin = 12;

    private const int ModelsGap = 2;

    /// <summary>Each figure column's width: its heading's or its widest figure's (2026-11-22, the review's #94: 100,000 turns stay in line).</summary>
    internal static int[] FigureWidths(IReadOnlyList<ModelStat> stats) =>
        ModelsHeadings.Select((heading, i) => Math.Max(TextCells.Width(heading), stats.Select(s => TextCells.Width(Figures(s).ElementAt(i))).DefaultIfEmpty(0).Max())).ToArray();

    /// <summary>The cells every figure column takes, gaps included.</summary>
    internal static int FiguresWidth(IReadOnlyList<ModelStat> stats) => FigureWidths(stats).Sum(w => w + ModelsGap);

    /// <summary>
    /// The In use section's lines (the Bench tab's since 2026-11-27, its caption above them there), which show dim and which name is marked:
    /// the heading, a row a model (dim under <see cref="ModelsFewTurns"/>), then the notes and each cut id in full under <see cref="ModelsFullNamesLabel"/>.
    /// Since 2026-11-30 (the user's ask) the heading's model column is blank, as the Bench grid's is, and the two rules of 2026-11-23 are gone:
    /// one blank row sits before the notes, only when a note follows. <paramref name="current"/> (the model in use, by any case) marks its row's
    /// shown name (<c>Marked</c>), even when it's the only row; null marks none. Every line fits <paramref name="width"/> cells
    /// (2026-11-22, the review's #65): the caption, notes and ids word-wrapped, the table's right-most columns dropped when the model column couldn't
    /// keep <see cref="ModelsModelMin"/>. Since 2026-11-23 (the user's asks) the turns a command answered (<see cref="SessionText.IsSideTurnModel"/>)
    /// leave the table, and the models go by turns, most first, then by last use. The note that counted those turns went on 2026-11-28 (Item #7
    /// of the /usage cleanup, the user's ask: it wrapped and grew with every advisor); COMMANDS' and the help's <c>/usage bench</c> rows say
    /// they're left out. Pure.
    /// </summary>
    public static IReadOnlyList<(string Text, bool Dim, string? Marked)> ModelsRows(IReadOnlyList<ModelStat> stats, bool logging, int width, bool isPrivate = false,
        string? current = null)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var rows = new List<(string, bool, string?)>();
        void Wrapped(string text, int indent = 0) =>
            rows.AddRange(TextCells.WrapWords(text, Math.Max(1, width - indent)).Select(line => (new string(' ', indent) + line, true, (string?)null)));
        var models = stats.Where(s => !SessionText.IsSideTurnModel(s.Model))
            .OrderByDescending(s => s.Turns).ThenByDescending(s => s.LastUsed).ThenBy(s => s.Model, StringComparer.Ordinal).ToList();
        if (models.Count == 0)
        {
            Wrapped(stats.Count == 0 ? ModelsEmpty : ModelsNoModelTurns);
            if (isPrivate)
            {
                Wrapped(PrivateText.UsageNote);   // 2026-11-25: a private conversation's turns, as logging off says its own
            }
            else if (!logging)
            {
                Wrapped(ModelsLoggingOff);
            }

            return rows;
        }

        stats = models;   // from here every note reads the shown rows: a hidden /cmd of 2 turns adds no few-turns note

        int[] widths = FigureWidths(stats);
        int columns = widths.Length;
        while (columns > 0 && ModelsModelMin + widths.Take(columns).Sum(w => w + ModelsGap) > width)
        {
            columns--;
        }

        widths = widths[..columns];
        int modelWidth = Math.Max(ModelsModelMin, width - widths.Sum(w => w + ModelsGap));
        rows.Add((Row("", ModelsHeadings, widths, modelWidth), true, null));
        var cut = new List<string>();
        foreach (var stat in stats)
        {
            string name = stat.Model.Length == 0 ? ModelsNoModel : stat.Model;
            string shown = CutMiddle(name, modelWidth);
            if (shown != name)
            {
                cut.Add(name);
            }

            bool marked = current is not null && stat.Model.Equals(current, StringComparison.OrdinalIgnoreCase);
            rows.Add((Row(shown, Figures(stat), widths, modelWidth), stat.Turns < ModelsFewTurns, marked ? shown : null));
        }

        int notes = rows.Count;
        if (stats.Any(s => s.Turns < ModelsFewTurns))
        {
            Wrapped(ModelsFewNote);
        }

        if (stats.Any(s => s.Untagged > 0))
        {
            Wrapped(ModelsUntaggedNote);
        }

        if (isPrivate)
        {
            Wrapped(PrivateText.UsageNote);
        }
        else if (!logging)
        {
            Wrapped(ModelsLoggingOff);
        }

        if (cut.Count > 0)
        {
            Wrapped(ModelsFullNamesLabel);
            foreach (string name in cut)
            {
                Wrapped(name, indent: 2);
            }
        }

        if (rows.Count > notes)
        {
            rows.Insert(notes, ("", false, null));   // one blank line, so a dim few-turns row doesn't run into the dim note under it
        }

        return rows;
    }

    /// <summary>A model's seven figures in <see cref="ModelsHeadings"/>' order.</summary>
    internal static IEnumerable<string> Figures(ModelStat stat) =>
    [
        Count(stat.Turns),
        Count(stat.Sessions),
        stat.CallsPerTurn.ToString("0.0", CultureInfo.InvariantCulture),
        stat.ErrorRate is { } errors ? Percent(errors) : Dash,
        Percent(stat.CancelledRate),
        Math.Round(stat.OutputPerTurn, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture),
        stat.TokensPerSecond is { } speed ? speed.ToString("0.0", CultureInfo.InvariantCulture) : Dash,
    ];

    private const string Dash = "—";

    private static string Count(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static string Percent(double share) => Math.Round(share * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";

    private static string Row(string model, IEnumerable<string> figures, int[] widths, int modelWidth)
    {
        string head = model + new string(' ', Math.Max(0, modelWidth - TextCells.Width(model)));
        return head + string.Concat(figures.Zip(widths, (f, w) => new string(' ', ModelsGap) + new string(' ', Math.Max(0, w - TextCells.Width(f))) + f));
    }

    /// <summary><paramref name="text"/> in <paramref name="cells"/>, cut in the middle with <c>…</c> when longer, so both ends stay. Pure.</summary>
    public static string CutMiddle(string text, int cells)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (TextCells.Width(text) <= cells)
        {
            return text;
        }

        if (cells <= 1)
        {
            return TextCells.Cut("…", cells);
        }

        int tail = (cells - 1) / 2;
        int head = cells - 1 - tail;
        string start = TextCells.Cut(text, head + 1);   // the head's cells and its … (the text is longer, so it always cuts)
        // The tail's cells from the end, cluster by cluster.
        int end = text.Length;
        int taken = 0;
        while (end > 0)
        {
            int before = TextCells.ElementLengthBefore(text, end);
            int w = TextCells.Width(text.Substring(end - before, before));
            if (taken + w > tail)
            {
                break;
            }

            taken += w;
            end -= before;
        }

        return start + text[end..];
    }
}
