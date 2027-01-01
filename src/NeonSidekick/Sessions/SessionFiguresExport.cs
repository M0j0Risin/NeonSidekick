using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Office;

namespace NeonSidekick.Sessions;

/// <summary>
/// The saved sessions' figures as a workbook (2026-12-31, the user's ask: what <see cref="Bench.BenchExport"/> does for the Bench tab, for the Database
/// one): Models, the tab's table; Sessions, a row a session; Turns, a row a turn. Figures, titles and folders alone (their pick), never what the user or
/// the model wrote. <c>/sessions export</c> (<see cref="SessionExport"/>) is the one that saves a conversation. Numbers whole, times as local dates Excel
/// sorts, a figure that wasn't measured a blank cell, a title always text.
/// </summary>
public static class SessionFiguresExport
{
    // Past this a folder holds a thousand exports of one minute.
    private const int Tries = 1000;

    /// <summary>Where the export goes: a made-up name in the working folder.</summary>
    internal static (NewFileTarget? Target, string? Error) Plan(WorkingDirectory files, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetLocalNow();
        return NewFileTarget.Plan(files, null, SessionFiguresText.Extension, n => SessionFiguresText.FileName(now, n), Tries);
    }

    /// <summary>The store read and written to <paramref name="target"/>: the line, and whether it is an error. A store that can't be read makes no file.</summary>
    internal static (string Line, bool Failed) Write(NewFileTarget target, SessionStore store, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(store);
        var (figures, unread) = store.Figures();
        if (figures is null)
        {
            return (SessionFiguresText.Unread(unread!), true);
        }

        if (figures.Sessions.Count == 0)
        {
            return (SessionFiguresText.NoneSaved, false);
        }

        var (shown, error) = target.Write(Workbook(figures, time), SessionFiguresText.Exists, SessionFiguresText.WriteFailed);
        return shown is null ? (error!, true) : (SessionFiguresText.Exported(figures.Sessions.Count, shown), false);
    }

    /// <summary>The workbook of <paramref name="figures"/>. Pure.</summary>
    public static byte[] Workbook(SessionFigures figures, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(figures);
        ArgumentNullException.ThrowIfNull(time);
        XlsxValue Local(DateTimeOffset at)
        {
            var local = TimeZoneInfo.ConvertTime(at, time.LocalTimeZone).DateTime;
            return XlsxValue.OfDateTime(local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond)));
        }

        var timed = figures.Turns.Where(t => t.Timed).GroupBy(t => t.Model, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        using var buffer = new MemoryStream();
        using (var book = new ExcelWriter(buffer, SessionFiguresText.ModelsSheet, time, SessionFiguresText.Title))
        {
            var sheet = book.Sheet;
            _ = sheet.Begin(SessionFiguresText.ModelsColumns);
            foreach (var model in UsageText.ModelsShown(figures.Models))
            {
                _ = sheet.Add(
                [
                    XlsxValue.OfText(model.Model.Length == 0 ? UsageText.ModelsNoModel : model.Model), XlsxValue.From(model.Turns), XlsxValue.From(model.Sessions),
                    Rounded(model.CallsPerTurn, 1), Rounded(model.ErrorRate * 100, 1), Rounded(model.CancelledRate * 100, 1), Rounded(model.OutputPerTurn, 0),
                    Rounded(model.TokensPerSecond, 1), XlsxValue.From(timed.GetValueOrDefault(model.Model)), Local(model.LastUsed),
                ]);
            }

            sheet = book.NextSheet(SessionFiguresText.SessionsSheet);
            _ = sheet.Begin(SessionFiguresText.SessionsColumns);
            foreach (var session in figures.Sessions)
            {
                _ = sheet.Add(
                [
                    XlsxValue.From(session.Id), XlsxValue.OfText(session.Title), Local(session.Started), Local(session.LastUsed), XlsxValue.OfText(session.Model),
                    XlsxValue.OfText(session.Folder), XlsxValue.From(session.Turns), XlsxValue.From(session.ToolCalls), XlsxValue.From(session.Errors),
                    XlsxValue.From(session.Cancelled), XlsxValue.From(session.Input), XlsxValue.From(session.Output), Speed(session.TimedOutput, session.OutputMs),
                ]);
            }

            sheet = book.NextSheet(SessionFiguresText.TurnsSheet);
            _ = sheet.Begin(SessionFiguresText.TurnsColumns);
            foreach (var turn in figures.Turns)
            {
                _ = sheet.Add(
                [
                    XlsxValue.From(turn.SessionId), XlsxValue.From(turn.Ordinal), Local(turn.At), XlsxValue.OfText(turn.Model), XlsxValue.OfText(turn.Folder),
                    XlsxValue.From(turn.ToolCalls), XlsxValue.OfText(turn.Tools.Replace(",", ", ", StringComparison.Ordinal)), XlsxValue.From(turn.Errors),
                    XlsxValue.OfBool(turn.Cancelled), XlsxValue.From(turn.Input), XlsxValue.From(turn.Output), XlsxValue.From(turn.Reasoning), XlsxValue.From(turn.Context),
                    Rounded(turn.FirstTokenMs / 1000.0, 2), Rounded(turn.OutputMs / 1000.0, 2), Speed(turn.TimedOutput ?? 0, turn.OutputMs ?? 0),
                ]);
            }

            _ = book.Finish();
        }

        return buffer.ToArray();
    }

    private static XlsxValue Speed(long output, long ms) => ms > 0 && output > 0 ? Rounded(output / (ms / 1000.0), 1) : XlsxValue.Blank;

    private static XlsxValue Rounded(double? value, int digits) =>
        value is { } v ? XlsxValue.OfDouble(Math.Round(v, digits, MidpointRounding.AwayFromZero)) : XlsxValue.Blank;
}
