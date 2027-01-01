using NeonSidekick.Bench;
using NeonSidekick.Files;
using NeonSidekick.Office;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/bench export</c>'s workbook (2026-12-29, the user's ask): its three sheets read back as the app reads any workbook, and the words after it.</summary>
public class BenchExportTests
{
    private static readonly ManualTimeProvider Clock = new();   // UTC-07:00
    private static readonly DateTimeOffset T0 = new(2026, 12, 29, 20, 30, 15, TimeSpan.Zero);

    private static BenchResult Result(string test, BenchVerdict verdict, string answer = "", double seconds = 10, long? prompt = 100, long? output = 50, double? speed = 25.04, long? thinking = null) => new()
    {
        Test = test, Verdict = verdict, Reason = "because", Answer = answer, Seconds = seconds, PromptTokens = prompt, CompletionTokens = output, TokensPerSecond = speed,
        ReasoningTokens = thinking, ReasoningEstimated = thinking is not null,
    };

    private static BenchRun Run(int hours, string model, string? level, params BenchResult[] results) => new()
    {
        At = T0.AddHours(hours), Model = model, Reasoning = level, Server = "http://localhost:1234/v1", ContextWindow = 32768, Sampling = "", Results = [.. results],
    };

    /// <summary>A sheet's rows as <c>read_office</c> shows them, the header first, each cell's text.</summary>
    private static List<string[]> Rows(byte[] book, string sheet) =>
        [.. OfficeWriterTests.Read(book, new OfficeRequest(Sheet: sheet)).Split('\n').Where(l => l.StartsWith("| ", StringComparison.Ordinal) && char.IsAsciiDigit(l[2]))
            .Select(l => l.Split(" | ").Select(c => c.Trim(' ', '|')).Skip(1).ToArray())];

    private static string Cell(List<string[]> rows, int row, string column) => rows[row][Array.IndexOf(rows[0], column)];

    [Fact]
    public void Workbook_IsValid_ItsSheetsInOrder_ItsHeadersTheColumns()
    {
        byte[] book = BenchExport.Workbook([Run(0, "qwen", "low", Result("grid", BenchVerdict.Pass))], Clock);

        OfficeSchema.ValidWorkbook(book);
        string workbook = OfficeWriterTests.Part(book, "xl/workbook.xml");
        int[] at = [.. new[] { BenchText.SummarySheet, BenchText.RunsSheet, BenchText.ResultsSheet }.Select(s => workbook.IndexOf("name=\"" + s + "\"", StringComparison.Ordinal))];
        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.Order(), at);
        Assert.Equal(BenchText.SummaryColumns, Rows(book, BenchText.SummarySheet)[0]);
        Assert.Equal(BenchText.RunsColumns, Rows(book, BenchText.RunsSheet)[0]);
        Assert.Equal(BenchText.ResultsColumns, Rows(book, BenchText.ResultsSheet)[0]);
        Assert.All(new[] { BenchText.SummarySheet, BenchText.RunsSheet, BenchText.ResultsSheet }, s => Assert.False(SheetName.Problem(s)));
        Assert.Contains("<dc:title>" + BenchText.ExportTitle + "</dc:title>", OfficeWriterTests.Part(book, "docProps/core.xml"), StringComparison.Ordinal);
    }

    /// <summary>Summary is the grid: a row a model and level, each test's latest verdict, a test never run blank, the figures to one decimal, the last run local.</summary>
    [Fact]
    public void Summary_IsTheGrid()
    {
        byte[] book = BenchExport.Workbook(
        [
            Run(0, "qwen", "low", Result("grid", BenchVerdict.Fail), Result("mind", BenchVerdict.Pass)),
            Run(1, "qwen", "low", Result("grid", BenchVerdict.Pass), Result("json", BenchVerdict.Skipped, seconds: 0, prompt: null, output: null, speed: null)),
            Run(2, "gemma", null, Result("mind", BenchVerdict.Error, prompt: null, output: null, speed: null)),
        ], Clock);

        var rows = Rows(book, BenchText.SummarySheet);
        Assert.Equal(3, rows.Count);
        Assert.Equal(("gemma", "", "error", "0", "1", ""),
            (Cell(rows, 1, BenchText.ModelColumn), Cell(rows, 1, BenchText.ReasoningColumn), Cell(rows, 1, "mind"), Cell(rows, 1, BenchText.PassedColumn), Cell(rows, 1, BenchText.CountedColumn),
                Cell(rows, 1, BenchText.OutputSpeedColumn)));
        Assert.Equal(("qwen", "low", "pass", "pass", "", "2", "2", "25"),
            (Cell(rows, 2, BenchText.ModelColumn), Cell(rows, 2, BenchText.ReasoningColumn), Cell(rows, 2, "grid"), Cell(rows, 2, "mind"), Cell(rows, 2, "json"), Cell(rows, 2, BenchText.PassedColumn),
                Cell(rows, 2, BenchText.CountedColumn), Cell(rows, 2, BenchText.OutputSpeedColumn)));
        Assert.Equal("2026-12-29T14:30:15", Cell(rows, 2, "Last run"));
    }

    [Fact]
    public void Runs_NewestFirst_ACanceledRun_AndWhatIsMissingBlank()
    {
        var old = Run(0, "qwen", null, Result("grid", BenchVerdict.Pass, prompt: null, output: null, speed: null));
        (old.Sampling, old.ContextWindow, old.Cancelled) = (null, null, true);
        byte[] book = BenchExport.Workbook([old, Run(1, "gemma", "high", Result("grid", BenchVerdict.Pass, thinking: 30), Result("mind", BenchVerdict.Fail))], Clock);

        var rows = Rows(book, BenchText.RunsSheet);
        Assert.Equal(("2026-12-29T14:30:15", "gemma", "high", "32768", BenchText.SamplingServerDefaults, "grid, mind", "1", "2", "FALSE", "20"),
            (Cell(rows, 1, BenchText.RunAtColumn), Cell(rows, 1, BenchText.ModelColumn), Cell(rows, 1, BenchText.ReasoningColumn), Cell(rows, 1, "Window"), Cell(rows, 1, "Sampling"), Cell(rows, 1, "Ran"),
                Cell(rows, 1, BenchText.PassedColumn), Cell(rows, 1, BenchText.CountedColumn), Cell(rows, 1, "Canceled"), Cell(rows, 1, BenchText.SecondsColumn)));
        Assert.Equal(("200", "100", "30", "25"),
            (Cell(rows, 1, "Input tokens"), Cell(rows, 1, BenchText.OutputTokensColumn), Cell(rows, 1, BenchText.ThinkingTokensColumn), Cell(rows, 1, BenchText.OutputSpeedColumn)));
        Assert.Equal(("qwen", "TRUE", "grid " + BenchText.CanceledMark), (Cell(rows, 2, BenchText.ModelColumn), Cell(rows, 2, "Canceled"), Cell(rows, 2, "Ran")));
        Assert.All(new[] { BenchText.ReasoningColumn, "Window", "Sampling", "Input tokens", BenchText.OutputTokensColumn, BenchText.ThinkingTokensColumn, BenchText.OutputSpeedColumn, BenchText.InputSpeedColumn },
            c => Assert.Equal("", Cell(rows, 2, c)));
    }

    /// <summary>An answer is text whatever it starts with, its line ends a cell's, cut at Excel's cap; a skip has no seconds, a test since gone no group.</summary>
    [Fact]
    public void Results_ARowATest_AnswersAreText_ASkipHasNoSeconds()
    {
        byte[] book = BenchExport.Workbook(
        [
            Run(0, "qwen", "low", Result("grid", BenchVerdict.Pass, "=1+1"), Result("json", BenchVerdict.Skipped, seconds: 0, prompt: null, output: null, speed: null),
                Result("gone", BenchVerdict.Fail, "one\r\ntwo", thinking: 7), Result("mind", BenchVerdict.Pass, new string('x', XlsxValue.MaxChars + 5))),
        ], Clock);

        OfficeSchema.ValidWorkbook(book);
        var rows = Rows(book, BenchText.ResultsSheet);
        Assert.Equal(["grid", "json", "gone", "mind"], rows.Skip(1).Select(r => r[Array.IndexOf(rows[0], "Test")]));
        Assert.Equal(("Reasoning", "pass", "because", "=1+1", "10", "100", "50", "", "", "25"),
            (Cell(rows, 1, "Group"), Cell(rows, 1, BenchText.VerdictColumn), Cell(rows, 1, "Reason"), Cell(rows, 1, "Answer"), Cell(rows, 1, BenchText.SecondsColumn), Cell(rows, 1, "Prompt tokens"),
                Cell(rows, 1, BenchText.OutputTokensColumn), Cell(rows, 1, BenchText.ThinkingTokensColumn), Cell(rows, 1, "Thinking estimated"), Cell(rows, 1, BenchText.OutputSpeedColumn)));
        Assert.Equal(("skipped", ""), (Cell(rows, 2, BenchText.VerdictColumn), Cell(rows, 2, BenchText.SecondsColumn)));
        Assert.Equal(("", "one\\ntwo", "7", "TRUE"), (Cell(rows, 3, "Group"), Cell(rows, 3, "Answer"), Cell(rows, 3, BenchText.ThinkingTokensColumn), Cell(rows, 3, "Thinking estimated")));
        string sheet = OfficeWriterTests.Part(book, "xl/worksheets/sheet3.xml");
        Assert.DoesNotContain("<f>", sheet, StringComparison.Ordinal);
        Assert.Contains(new string('x', XlsxValue.MaxChars - 1) + "…<", sheet, StringComparison.Ordinal);
    }

    /// <summary>The verdict columns alone are colored: Summary's tests, Results' Verdict, nothing on Runs, and no rule for a skip.</summary>
    [Fact]
    public void Verdicts_AreColored_OnSummaryAndResults()
    {
        byte[] book = BenchExport.Workbook([Run(0, "qwen", "low", Result("grid", BenchVerdict.Pass))], Clock);

        string summary = OfficeWriterTests.Part(book, "xl/worksheets/sheet1.xml");
        Assert.Contains("<conditionalFormatting sqref=\"C2:C2 D2:D2 E2:E2 F2:F2 G2:G2 H2:H2 I2:I2 J2:J2 K2:K2\">", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("conditionalFormatting", OfficeWriterTests.Part(book, "xl/worksheets/sheet2.xml"), StringComparison.Ordinal);
        Assert.Contains("<conditionalFormatting sqref=\"F2:F2\">", OfficeWriterTests.Part(book, "xl/worksheets/sheet3.xml"), StringComparison.Ordinal);
        Assert.All(new[] { "pass", "fail", "error" }, w => Assert.Contains("<formula>\"" + w + "\"</formula>", summary, StringComparison.Ordinal));
        Assert.DoesNotContain("skipped", summary, StringComparison.Ordinal);
    }

    /// <summary>A run stopped before its first test ended leaves Results empty: no color rule over no rows, and still a valid workbook.</summary>
    [Fact]
    public void ARunWithNoResults_LeavesResultsEmpty()
    {
        byte[] book = BenchExport.Workbook([Run(0, "qwen", "low")], Clock);

        OfficeSchema.ValidWorkbook(book);
        Assert.Single(Rows(book, BenchText.ResultsSheet));
        Assert.DoesNotContain("conditionalFormatting", OfficeWriterTests.Part(book, "xl/worksheets/sheet3.xml"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("export", null, false)]
    [InlineData("EXPORT to=a.xlsx", "a.xlsx", false)]
    [InlineData("export \"to=my runs/a.xlsx\"", "my runs/a.xlsx", false)]
    [InlineData("export to=", null, true)]
    [InlineData("export \"to= \"", null, true)]
    [InlineData("export a.xlsx", null, true)]
    [InlineData("export to=a b", null, true)]
    public void ParseExport_TakesOneTo_OrNothing(string args, string? to, bool usage)
    {
        Assert.True(BenchText.IsExportWord(args));
        Assert.Equal((to, usage ? BenchText.ExportUsage : null), BenchText.ParseExport(args));
    }

    [Fact]
    public void TheWords_NameTheCountAndTheFile()
    {
        Assert.False(BenchText.IsExportWord("exports"));
        Assert.Null(BenchCatalog.Find(BenchText.ExportWord));
        Assert.Equal("neon-bench-2026-12-29-1812.xlsx", BenchText.ExportFileName(new DateTimeOffset(2026, 12, 29, 18, 12, 40, TimeSpan.Zero), 1));
        Assert.Equal("neon-bench-2026-12-29-1812-2.xlsx", BenchText.ExportFileName(new DateTimeOffset(2026, 12, 29, 18, 12, 40, TimeSpan.Zero), 2));
        Assert.Equal("Export 82 saved bench runs to a spreadsheet?\nC:/x.xlsx", BenchText.ExportQuestion(82, "C:/x.xlsx"));
        Assert.StartsWith("Export the saved bench run ", BenchText.ExportQuestion(1, "x"), StringComparison.Ordinal);
        Assert.Equal("(wrote 1 bench run to x.xlsx)", BenchText.Exported(1, "x.xlsx"));
    }

    /// <summary>A made-up name taken between the plan and the write (the question's wait) moves on to the next; the file there is untouched.</summary>
    [Fact]
    public void ANameTakenAfterThePlan_MovesOn()
    {
        string dir = Directory.CreateTempSubdirectory("neon-bench-export").FullName;
        try
        {
            var files = new WorkingDirectory(() => dir, Clock);
            var (target, error) = BenchExport.Plan(files, null, Clock);
            Assert.Null(error);
            Assert.Equal(BenchText.ExportFileName(Clock.GetLocalNow(), 1), Path.GetFileName(target!.Full));
            File.WriteAllText(target.Full, "theirs");

            var (line, failed) = BenchExport.Write(target, [Run(0, "qwen", "low")], Clock);

            Assert.False(failed);
            Assert.Equal(BenchText.Exported(1, BenchText.ExportFileName(Clock.GetLocalNow(), 2)), line);
            Assert.Equal("theirs", File.ReadAllText(Path.Combine(dir, BenchText.ExportFileName(Clock.GetLocalNow(), 1))));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>All three sheets have the level as the model has it (2027-01-01), so the workbook reads as the tab does.</summary>
    [Fact]
    public void Workbook_HasTheLevelAsTheModelHasIt()
    {
        var run = Run(0, "gemma", "xhigh", Result("grid", BenchVerdict.Pass));
        run.Levels = [.. NeonSidekick.Llm.ReasoningChoices.OnOff.ByLevel];
        byte[] book = BenchExport.Workbook([run], Clock);
        Assert.All(new[] { BenchText.SummarySheet, BenchText.RunsSheet, BenchText.ResultsSheet }, s => Assert.Equal("on", Cell(Rows(book, s), 1, BenchText.ReasoningColumn)));
    }
}
