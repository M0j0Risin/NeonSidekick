using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Context's History parts on the screen (2026-11-29, Item #31): Enter opens History in place, Space on a prune row with
/// nothing older to stub says so with no question, a turn's Enter ends the visit into <c>/rewind</c>'s picker; and the Models section above
/// Trend (Item #19).
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task UsagePane_HistoryOpensInPlace_AndSpaceOnToolCalls_WithNothingOlder_SaysThereIsNothingToPrune()
    {
        UsagePane();
        ReplyWithUsage();
        ReplyWithUsage();
        var steps = new List<Action<ScriptedInput>> { Line("a"), Line("b"), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // onto History
        // Open it; compact, Messages, then Tool calls; Space there.
        steps.AddRange([Key(Keys.Enter), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Char(' ')), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.HistoryLabel + " " + UsageText.ExpandedMark, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.MessagesLabel, output, StringComparison.Ordinal);
        Assert.Contains("= move · " + UsageText.KeyPrune, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingToPruneNotice(_settings.Current.LlmCompactKeepRecent), output, StringComparison.Ordinal);
        Assert.DoesNotContain("Prune the older turns?", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsagePane_EnterOnATurn_EndsTheVisit_IntoRewindsPicker()
    {
        UsagePane();
        ReplyWithUsage();
        ReplyWithUsage();
        var steps = new List<Action<ScriptedInput>> { Line("a"), Line("b"), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // onto History
        // Open it; compact, Messages, Tool calls, Tool results, the replies' three tools, then Turns; open Turns, onto #1 and Enter.
        steps.AddRange([Key(Keys.Enter), .. Enumerable.Repeat(Key(Keys.Down), 8), Key(Keys.Enter), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter)]);   // past the opening's dim row
        steps.AddRange([Key(Keys.Escape), Line("/exit")]);   // Esc leaves the picker, nothing rewound
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.TurnsNote, output, StringComparison.Ordinal);
        Assert.Contains("= move · " + UsageText.KeyRewind, output, StringComparison.Ordinal);
        Assert.Contains(RewindText.Title, output, StringComparison.Ordinal);
        Assert.Contains(_session.History.Messages, m => m.Text == "b");   // nothing rewound
        Assert.Contains("  " + UsageText.OpeningTurnLabel[..10], output, StringComparison.Ordinal);   // the opening pair's row first
    }

    /// <summary><c>/usage models</c> opens the pane on Context with the Models heading in view (2026-11-29, Item #19), and ↑ brings the tree back.</summary>
    [Fact]
    public async Task UsagePane_UsageModels_OpensContext_AtTheModelsHeading()
    {
        UsagePane();
        _console.Profile.Height = 30;
        ReplyWithUsage();
        StepsWhenIdle(Line("a"), Line("/usage models"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int opened = output.IndexOf("/usage models", StringComparison.Ordinal);
        string pane = output[opened..];
        Assert.Contains(SectionRule.Lead + " " + UsageText.ModelsHeading, pane, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.ContextLabelHeading, pane[..pane.IndexOf(SectionRule.Lead + " " + UsageText.ModelsHeading, StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsagePane_TheContextTab_DrawsModelsAboveTrend()
    {
        UsagePane();
        ReplyWithUsage();
        StepsWhenIdle(Line("a"), Line("/usage"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int models = output.IndexOf(SectionRule.Lead + " " + UsageText.ModelsHeading, StringComparison.Ordinal);
        int trend = output.IndexOf(SectionRule.Lead + " " + UsageText.TrendHeading, StringComparison.Ordinal);
        Assert.True(models > 0, "the Models section");
        Assert.True(trend < 0 || trend > models, "Models above Trend");
    }
}
