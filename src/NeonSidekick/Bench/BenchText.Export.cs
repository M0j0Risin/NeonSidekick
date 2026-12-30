using System.Globalization;
using NeonSidekick.Office;

namespace NeonSidekick.Bench;

// ── Exporting the saved runs (2026-12-29, the user's ask: the Bench tab's data "as a report, preferably a spreadsheet") ───────────────────

public static partial class BenchText
{
    /// <summary>The word <c>/bench export</c> takes; not a test id, so no clash. Pinned.</summary>
    public const string ExportWord = "export";

    /// <summary>Its note in the completion.</summary>
    public const string ExportNote = "the saved runs to a spreadsheet";

    /// <summary>The argument list's note beside <c>export to=</c>, worded as <c>/pdf</c>'s.</summary>
    public const string ExportToNote = "to=reports/bench.xlsx, or a folder";

    /// <summary>Anything but the bare word and one <c>to=</c> after it.</summary>
    public const string ExportUsage = "/bench export takes to=<file or folder> or nothing.";

    /// <summary>The file's extension.</summary>
    public const string ExportExtension = ".xlsx";

    /// <summary>The document's title in its properties.</summary>
    public const string ExportTitle = "Neon Sidekick bench runs";

    /// <summary>Whether <paramref name="args"/> starts with <see cref="ExportWord"/> (alone or with words after it), in any case.</summary>
    public static bool IsExportWord(string args) =>
        Printing.PrintCommand.Words(args ?? "").FirstOrDefault() is { } first && string.Equals(first, ExportWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The words after <see cref="ExportWord"/>, split as <c>/usage sysprompt</c>'s are (a quoted path whole): one <c>to=</c> that names something, or
    /// nothing; else <see cref="ExportUsage"/>. Pure.
    /// </summary>
    public static (string? To, string? Error) ParseExport(string args)
    {
        var words = Printing.PrintCommand.Words(args ?? "").Skip(1).ToList();
        if (words.Count == 0)
        {
            return (null, null);
        }

        string to = words[0].StartsWith(Pdf.PdfText.ToWord, StringComparison.OrdinalIgnoreCase) ? words[0][Pdf.PdfText.ToWord.Length..] : "";
        return words.Count > 1 || string.IsNullOrWhiteSpace(to) ? (null, ExportUsage) : (to, null);
    }

    /// <summary>The made-up name: <c>neon-bench-2026-12-29-1812.xlsx</c>, then <c>-2</c>, <c>-3</c>… before the extension. Pinned.</summary>
    public static string ExportFileName(DateTimeOffset at, int n) =>
        "neon-bench-" + at.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture) + (n > 1 ? "-" + n.ToString(CultureInfo.InvariantCulture) : "") + ExportExtension;

    /// <summary>The Bench tab's question (the user's ask: "a confirmation for the export"), the file's full path its caption.</summary>
    public static string ExportQuestion(int count, string path) =>
        (count == 1 ? "Export the saved bench run to a spreadsheet?" : string.Create(CultureInfo.InvariantCulture, $"Export {count} saved bench runs to a spreadsheet?"))
        + "\n" + path;

    /// <summary>The notice after the write.</summary>
    public static string Exported(int count, string shownPath) =>
        string.Create(CultureInfo.InvariantCulture, $"(wrote {count} bench {(count == 1 ? "run" : "runs")} to {shownPath})");

    /// <summary>A <c>to=</c> naming a file already there: never written over.</summary>
    public static string ExportExists(string shownPath) => $"{shownPath} is already there; /bench export never writes over a file.";

    /// <summary>A write that failed (locked, no access).</summary>
    public static string ExportFailed(string shownPath, string reason) => $"Could not write {shownPath}: {reason}";

    // The workbook's three sheets. Pinned.
    public const string SummarySheet = "Summary";
    public const string RunsSheet = "Runs";
    public const string ResultsSheet = "Results";

    // The columns more than one sheet has, or a test reads.
    public const string ModelColumn = "Model";
    public const string ReasoningColumn = "Reasoning";
    public const string PassedColumn = "Passed";
    public const string CountedColumn = "Counted";
    public const string RunAtColumn = "Run at";
    public const string SecondsColumn = "Seconds";
    public const string InputSpeedColumn = "Input tok/s";
    public const string OutputSpeedColumn = "Output tok/s";
    public const string OutputTokensColumn = "Output tokens";
    public const string ThinkingTokensColumn = "Thinking tokens";
    public const string VerdictColumn = "Verdict";

    /// <summary>A row a model and level: the tests under their full ids. Passed and Counted apart, since Excel makes a date of an edited <c>9/9</c>.</summary>
    public static IReadOnlyList<string> SummaryColumns { get; } =
        [ModelColumn, ReasoningColumn, .. BenchCatalog.All.Select(t => t.Id), PassedColumn, CountedColumn, InputSpeedColumn, OutputSpeedColumn, "Last run"];

    /// <summary>A row a saved run.</summary>
    public static IReadOnlyList<string> RunsColumns { get; } =
    [
        RunAtColumn, ModelColumn, ReasoningColumn, "Server", "Window", "Sampling", "Ran", PassedColumn, CountedColumn, "Canceled", SecondsColumn,
        InputSpeedColumn, "Input tokens", OutputSpeedColumn, OutputTokensColumn, ThinkingTokensColumn,
    ];

    /// <summary>A row a test of a run.</summary>
    public static IReadOnlyList<string> ResultsColumns { get; } =
    [
        RunAtColumn, ModelColumn, ReasoningColumn, "Test", "Group", VerdictColumn, "Reason", "Answer", SecondsColumn, "Prompt tokens", OutputTokensColumn,
        ThinkingTokensColumn, "Thinking estimated", OutputSpeedColumn,
    ];

    /// <summary>The verdicts' colors, Excel's own light fills with their dark text: green, red, amber. A skip stays plain.</summary>
    public static IReadOnlyList<WordColor> VerdictColors { get; } =
    [
        new(Word(BenchVerdict.Pass), "C6EFCE", "006100"),
        new(Word(BenchVerdict.Fail), "FFC7CE", "9C0006"),
        new(Word(BenchVerdict.Error), "FFEB9C", "9C5700"),
    ];
}
