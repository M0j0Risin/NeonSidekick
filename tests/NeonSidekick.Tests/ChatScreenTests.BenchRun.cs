using NeonSidekick.Bench;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// A <c>/bench</c> run's screen (2026-11-29, Items #20–#24): the heading and its group lines first, the results as a block, the table, and
/// once saved the recent runs and the pointer to <c>/usage bench</c>.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>
    /// The output's lines less the spinner's: its frames and the spaces that erase it. The test console keeps no cursor moves, so the
    /// erase lands as a line of spaces, and a <see cref="UI.TranscriptRenderer.Blank"/> written right after the spinner (the one before
    /// the first result) is one of them too: that gap can't be told apart here. A Blank with no spinner before it is an empty line and stays.
    /// </summary>
    private static List<string> OutputLines(string output) =>
        output.Replace("\r", "", StringComparison.Ordinal).Split('\n')
            .Where(l => !(l.Length > 0 && (Theme.SpinnerFrames.Contains(l[..1]) || l.Trim().Length == 0)))
            .ToList();

    [Fact]
    public async Task BenchRun_OpensWithItsHeading_ThenTheGroupLine_ABlank_TheResults_ABlank_TheTable()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        var lines = OutputLines(output);
        int heading = lines.FindIndex(l => l.StartsWith(BenchText.HeadingTitle, StringComparison.Ordinal));
        Assert.True(heading >= 0, "the heading");
        Assert.Contains("llama", lines[heading]);
        Assert.Contains(BenchText.HeadingRight(1, null), lines[heading]);
        Assert.StartsWith("─", lines[heading + 1]);   // the rule
        Assert.Matches(@"^  Reasoning\s+mind\s*$", lines[heading + 2]);
        Assert.StartsWith(BenchText.Margin + "✓ mind  ", lines[heading + 3]);   // the gap before it is drawn over the spinner's erase (OutputLines)
        Assert.Equal("", lines[heading + 4].Trim());   // the results, then the table
        Assert.Contains("Test", lines[heading + 5]);
        Assert.DoesNotContain(lines, l => l.StartsWith(BenchText.WindowUnknown, StringComparison.Ordinal));   // no window line on the screen
    }

    [Fact]
    public async Task BenchRun_Saved_EndsWithTheRecentRuns_ThenThePointer()
    {
        _settings.Update(d => d.TtsOutput = false);
        SaveBenchRuns([.. Enumerable.Range(0, 11).Select(i => ("qwen", (string?)"low", i))]);
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        var lines = OutputLines(output);
        int recent = lines.FindIndex(l => l.Trim() == BenchText.RecentRunsHeading);
        Assert.True(recent > 0, "the recent runs");
        Assert.Equal("", lines[recent - 1].Trim());
        Assert.Contains(BenchText.ModelLabel, string.Join('\n', lines.Take(recent)));   // under the facts
        Assert.Matches(@"in t/s\s+in tok\s+out t/s\s+out tok$", lines[recent + 1].TrimEnd());   // the heading row (2026-12-06)
        Assert.Contains("llama", lines[recent + 2]);   // this run first
        Assert.All(lines.Skip(recent + 3).Take(9), l => Assert.Contains("qwen", l));
        Assert.Equal("", lines[recent + 12].Trim());
        Assert.Equal(BenchText.Margin + BenchText.SeeResults, lines[recent + 13].TrimEnd());
    }

    /// <summary>A window too narrow for the four figures draws no heading row and no empty row in its place (2026-12-07, review #13).</summary>
    [Fact]
    public async Task BenchRun_Saved_Narrow_HasNoEmptyRowUnderTheRecentRunsHeading()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 60;
        SaveBenchRuns([("qwen", (string?)"low", 0)]);
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        var lines = OutputLines(output);
        int recent = lines.FindIndex(l => l.Trim() == BenchText.RecentRunsHeading);
        Assert.True(recent > 0, "the recent runs");
        Assert.Contains("llama", lines[recent + 1]);   // this run, right under the heading
        Assert.DoesNotContain(lines, l => l.Contains("in tok", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BenchRun_ASaveThatFails_WarnsAndShowsNeitherTheRunsNorThePointer()
    {
        _settings.Update(d => d.TtsOutput = false);
        Directory.CreateDirectory(new BenchHistory(_settings.ProfileDirectory).FilePath);   // a folder where the file goes: the write fails
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BenchText.NotSaved, output);
        Assert.DoesNotContain(BenchText.SeeResults, output);
        Assert.DoesNotContain(OutputLines(output), l => l.Trim() == BenchText.RecentRunsHeading);
    }

    [Fact]
    public async Task BenchRun_StoppedBeforeAnyResult_HasNoBlankAfterTheLineup_NorTable()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Drawer.");   // a reply to stop: with none queued the fake throws before its first update
        _chat.BeforeUpdate = async (i, ct) =>
        {
            _console.Input.PushKey(Keys.Escape);
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(5, CancellationToken.None);
            }
        };
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        var lines = OutputLines(output);
        int heading = lines.FindIndex(l => l.StartsWith(BenchText.HeadingTitle, StringComparison.Ordinal));
        Assert.Contains(BenchText.Cancelled(0, 1), lines[heading + 3]);   // the canceled notice right under the lineup
        Assert.DoesNotContain(BenchText.SeeResults, output);
    }
}
