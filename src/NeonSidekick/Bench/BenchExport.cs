using NeonSidekick.Files;
using NeonSidekick.Office;

namespace NeonSidekick.Bench;

/// <summary>
/// The saved <c>/bench</c> runs as a workbook (2026-12-29, the user's ask): Summary, the Bench tab's grid; Runs, a row a run; Results, a row a test of a
/// run (the user's pick of three sheets). Every figure comes from what the tab reads (<see cref="BenchGrid"/>, <see cref="BenchText.PromptSpeed(IEnumerable{BenchResult})"/>,
/// <see cref="BenchText.OutputSpeed"/>), so the file can't disagree with the pane; numbers whole, not <c>9.3k</c>, times as local dates Excel sorts, and
/// a figure that isn't there a blank cell.
/// </summary>
public static class BenchExport
{
    // Past this a folder holds a thousand exports of one minute.
    private const int Tries = 1000;

    /// <summary>Where an export goes (<see cref="NewFileTarget.Plan"/>): <paramref name="to"/>, else a made-up name in the working folder.</summary>
    internal static (NewFileTarget? Target, string? Error) Plan(WorkingDirectory files, string? to, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetLocalNow();
        return NewFileTarget.Plan(files, to, BenchText.ExportExtension, n => BenchText.ExportFileName(now, n), Tries);
    }

    /// <summary><paramref name="runs"/> written to <paramref name="target"/>: the line, and whether it is an error. Nothing saved is one.</summary>
    internal static (string Line, bool Failed) Write(NewFileTarget target, IReadOnlyList<BenchRun> runs, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(runs);
        if (runs.Count == 0)
        {
            return (BenchText.NoneSaved, true);
        }

        var (shown, error) = target.Write(Workbook(runs, time), BenchText.ExportExists, BenchText.ExportFailed);
        return shown is null ? (error!, true) : (BenchText.Exported(runs.Count, shown), false);
    }

    /// <summary><c>/bench export [to=…]</c> as typed (<paramref name="args"/> from the word on), at the screen and headless: no question, the typing is the yes.</summary>
    internal static (string Line, bool Failed) Run(string args, BenchHistory history, WorkingDirectory files, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(history);
        var (to, usage) = BenchText.ParseExport(args);
        if (usage is not null)
        {
            return (usage, true);
        }

        if (!history.TryRuns(out var runs, out string? unread))
        {
            return (BenchText.RunsUnread(unread), true);
        }

        if (runs.Count == 0)
        {
            return (BenchText.NoneSaved, true);
        }

        var (target, error) = Plan(files, to, time);
        return target is null ? (error!, true) : Write(target, runs, time);
    }

    /// <summary>The workbook of <paramref name="runs"/> (oldest first, as saved). Pure.</summary>
    public static byte[] Workbook(IReadOnlyList<BenchRun> runs, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(time);
        XlsxValue Local(DateTimeOffset at)
        {
            var local = TimeZoneInfo.ConvertTime(at, time.LocalTimeZone).DateTime;
            return XlsxValue.OfDateTime(local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond)));
        }

        using var buffer = new MemoryStream();
        using (var book = new ExcelWriter(buffer, BenchText.SummarySheet, time, BenchText.ExportTitle, BenchText.VerdictColors))
        {
            var sheet = book.Sheet;
            sheet.ColorColumns(BenchText.SummaryColumns.Index().Where(c => BenchCatalog.All.Any(t => t.Id == c.Item)).Select(c => c.Index));
            _ = sheet.Begin(BenchText.SummaryColumns);
            foreach (var row in BenchGrid.Rows(runs))
            {
                var latest = row.Latest.Values.Select(v => v.Result).ToList();
                _ = sheet.Add(
                [
                    XlsxValue.OfText(row.Model), XlsxValue.OfText(row.Reasoning),
                    .. BenchCatalog.All.Select(t => row.Latest.TryGetValue(t.Id, out var last) ? XlsxValue.OfText(BenchText.Word(last.Result.Verdict)) : XlsxValue.Blank),
                    XlsxValue.From(row.Passed), XlsxValue.From(row.Counted), Tenths(BenchText.PromptSpeed(latest)), Tenths(BenchText.OutputSpeed(latest)), Local(row.LastRun),
                ]);
            }

            sheet = book.NextSheet(BenchText.RunsSheet);
            _ = sheet.Begin(BenchText.RunsColumns);
            foreach (var run in runs.Reverse())
            {
                _ = sheet.Add(
                [
                    Local(run.At), XlsxValue.OfText(run.Model), XlsxValue.OfText(run.Reasoning), XlsxValue.OfText(run.Server), XlsxValue.From(run.ContextWindow),
                    XlsxValue.OfText(run.Sampling is { Length: 0 } ? BenchText.SamplingServerDefaults : run.Sampling), XlsxValue.OfText(BenchGrid.WhatRan(run)),
                    XlsxValue.From(run.Passed), XlsxValue.From(run.Counted), XlsxValue.OfBool(run.Cancelled), Tenths(run.Results.Sum(r => r.Seconds)),
                    Tenths(BenchText.PromptSpeed(run)), Total(run, r => r.PromptTokens), Tenths(BenchText.OutputSpeed(run.Results)),
                    Total(run, r => r.CompletionTokens), Total(run, r => r.ReasoningTokens),
                ]);
            }

            sheet = book.NextSheet(BenchText.ResultsSheet);
            sheet.ColorColumns(BenchText.ResultsColumns.Index().Where(c => c.Item == BenchText.VerdictColumn).Select(c => c.Index));
            _ = sheet.Begin(BenchText.ResultsColumns);
            foreach (var run in runs.Reverse())
            {
                foreach (var result in run.Results)
                {
                    _ = sheet.Add(
                    [
                        Local(run.At), XlsxValue.OfText(run.Model), XlsxValue.OfText(run.Reasoning), XlsxValue.OfText(result.Test),
                        XlsxValue.OfText(BenchCatalog.Find(result.Test) is { } test ? BenchText.GroupName(test.Category) : null),   // a test since gone has none
                        XlsxValue.OfText(BenchText.Word(result.Verdict)), XlsxValue.OfText(Lines(result.Reason)), XlsxValue.OfText(Lines(result.Answer)),
                        result.Verdict == BenchVerdict.Skipped ? XlsxValue.Blank : Tenths(result.Seconds),   // never sent; saved as 0
                        XlsxValue.From(result.PromptTokens), XlsxValue.From(result.CompletionTokens), XlsxValue.From(result.ReasoningTokens),
                        result.ReasoningTokens is null ? XlsxValue.Blank : XlsxValue.OfBool(result.ReasoningEstimated), Tenths(result.TokensPerSecond),
                    ]);
                }
            }

            _ = book.Finish();
        }

        return buffer.ToArray();
    }

    private static XlsxValue Tenths(double? value) => value is { } v ? XlsxValue.OfDouble(Math.Round(v, 1, MidpointRounding.AwayFromZero)) : XlsxValue.Blank;

    /// <summary>A run's tokens summed; blank when no test reported any.</summary>
    private static XlsxValue Total(BenchRun run, Func<BenchResult, long?> tokens) =>
        run.Results.Any(r => tokens(r) is not null) ? XlsxValue.From(run.Results.Sum(r => tokens(r) ?? 0)) : XlsxValue.Blank;

    /// <summary>A model's line ends as a cell's: a carriage return would show as <c>_x000D_</c>.</summary>
    private static string? Lines(string? text) => text?.Replace("\r\n", "\n", StringComparison.Ordinal);
}
