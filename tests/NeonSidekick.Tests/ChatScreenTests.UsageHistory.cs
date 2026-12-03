using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;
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
        // Open it; Messages, then Tool calls (the compact row went on 2026-12-01); Space there.
        steps.AddRange([Key(Keys.Enter), Key(Keys.Down), Key(Keys.Down), Key(Keys.Char(' ')), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.HistoryLabel + " " + UsageText.ExpandedMark, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.MessagesLabel, output, StringComparison.Ordinal);
        Assert.Contains("= move · " + UsageText.KeyPrune + " · " + UsageText.KeyExpand, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingToPruneNotice(new PruneScope(PruneTarget.Arguments, null), _settings.Current.LlmCompactKeepRecent), output, StringComparison.Ordinal);
        Assert.DoesNotContain("Prune every tool's", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsagePane_EnterOnATurn_EndsTheVisit_IntoRewindsPicker()
    {
        UsagePane();
        ReplyWithUsage();
        ReplyWithUsage();
        var steps = new List<Action<ScriptedInput>> { Line("a"), Line("b"), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // onto History
        // Open it; Messages, Tool calls, Tool results (closed since 2026-11-30), then Turns; open Turns, onto #1 and Enter.
        steps.AddRange([Key(Keys.Enter), .. Enumerable.Repeat(Key(Keys.Down), 4), Key(Keys.Enter), Key(Keys.Down), Key(Keys.Enter)]);   // #1, the first row (the opening's dim row went 2026-12-02)
        steps.AddRange([Key(Keys.Escape), Line("/exit")]);   // Esc leaves the picker, nothing rewound
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.TurnsNote, output, StringComparison.Ordinal);
        Assert.Contains("= move · " + UsageText.KeyRewind, output, StringComparison.Ordinal);
        Assert.Contains(RewindText.Title, output, StringComparison.Ordinal);
        Assert.Contains(_session.History.Messages, m => m.Text == "b");   // nothing rewound
        Assert.DoesNotContain("before the first tu", output, StringComparison.Ordinal);   // the opening pair rides #1 (2026-12-02)
    }

    /// <summary>
    /// Enter on Tool results opens its tools in place, asking nothing (2026-11-30, the user's ask), and Enter on a tool row closes it with the
    /// cursor back on Tool results; the history is untouched.
    /// </summary>
    [Fact]
    public async Task UsagePane_EnterOnToolResults_OpensItsTools_AndEnterOnAToolClosesIt()
    {
        UsagePane();
        ReplyWithUsage();
        ReplyWithUsage();
        var steps = new List<Action<ScriptedInput>> { Line("a"), Line("b"), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // onto History
        // Open it; Messages, Tool calls, Tool results; open it, onto its first tool, Enter closes it.
        steps.AddRange([Key(Keys.Enter), .. Enumerable.Repeat(Key(Keys.Down), 3), Key(Keys.Enter), Key(Keys.Down), Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.ToolResultsLabel + " ", output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + UsageText.ExpandedMark + " " + UsageText.ToolResultsLabel, output, StringComparison.Ordinal);
        Assert.Contains("= move · " + UsageText.KeyPrune + " · " + UsageText.KeyCollapse, output, StringComparison.Ordinal);
        Assert.DoesNotContain("Prune ", output, StringComparison.Ordinal);
        Assert.Contains(_session.History.Messages, m => m.Text == "b");   // nothing pruned or rewound
    }

    /// <summary><c>/usage models</c> is an unknown word since 2026-11-30 (the user's ask: <c>/usage bench</c> suffices).</summary>
    [Fact]
    public async Task UsageModels_IsUnknown_AndAnswersTheUsageError()
    {
        UsagePane();
        StepsWhenIdle(Line("/usage models"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.UsageError, output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Context draws the one-model copy (<c>── Model </c>, 2026-11-30) above Trend with the connected model's row, and Bench draws the full
    /// table (<c>── Models</c>) first. The rule's text with the space after it tells the two apart.
    /// </summary>
    [Fact]
    public async Task UsagePane_TheContextTab_DrawsTheModelCopyAboveTrend_AndBenchTheModels()
    {
        UsagePane();
        ReplyWithUsage();
        StepsWhenIdle(Line("a"), Line("/usage"), Key(Keys.Escape), Line("/usage bench"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int bench = output.IndexOf("/usage bench", StringComparison.Ordinal);
        string context = output[..bench];
        int model = context.IndexOf(SectionRule.Lead + " " + UsageText.ModelHeading + " ", StringComparison.Ordinal);
        int trend = context.IndexOf(SectionRule.Lead + " " + UsageText.TrendHeading, StringComparison.Ordinal);
        Assert.True(model > 0, "the Model copy");
        Assert.True(trend < 0 || trend > model, "Model above Trend");
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, context, StringComparison.Ordinal);
        Assert.Contains(SectionRule.Lead + " " + UsageText.ModelsHeading, output[bench..], StringComparison.Ordinal);
    }

    /// <summary>
    /// A saved session of three turns, the first with a long <c>run_command</c> result (the larger, so its row comes first) and a long
    /// <c>web_fetch</c> one; the last two turns are the kept recent ones (2026-11-30, Item #9).
    /// </summary>
    private long SeedToolSession()
    {
        using var store = OpenSessions();
        long id = store.Begin("run it", "llama")!.Value;
        store.AppendTurn(id, "run it", "Ran it.", 2, [], [], 0, 3, 4, false);
        var history = new ConversationHistory("");
        history.AddUser("run it");
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("r1", "run_command", new Dictionary<string, object?> { ["command"] = "dir" })]));
        history.AddToolResults([new FunctionResultContent("r1", new string('r', 4_000))]);
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("w1", "web_fetch", new Dictionary<string, object?> { ["url"] = "https://example.com/" })]));
        history.AddToolResults([new FunctionResultContent("w1", new string('w', 700))]);
        history.AddAssistant("Ran it.");
        history.AddUser("two");
        history.AddAssistant("reply two");
        history.AddUser("three");
        history.AddAssistant("reply three");
        store.SaveHistory(id, SessionHistory.ToJson(history.Messages));
        return id;
    }

    private string? ResultNow(string callId) =>
        _session.History.Messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().FirstOrDefault(r => r.CallId == callId)?.Result as string;

    /// <summary>
    /// Space on a tool under Tool results prunes that tool's results alone (2026-11-30, the user's ask): its question names the tool, a yes
    /// stubs its older result and keeps another tool's.
    /// </summary>
    [Fact]
    public async Task UsagePane_SpaceOnAToolUnderToolResults_PrunesThatToolsResultsAlone()
    {
        UsagePane();
        long id = SeedToolSession();
        var steps = new List<Action<ScriptedInput>> { Line("/sessions " + id), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // onto History
        // Open it; Messages, Tool calls, Tool results; open it, onto run_command (the largest), Space, yes.
        steps.AddRange([Key(Keys.Enter), .. Enumerable.Repeat(Key(Keys.Down), 3), Key(Keys.Enter), Key(Keys.Down), Key(Keys.Char(' ')), Key(Keys.Char('y')), Key(Keys.Enter)]);
        steps.AddRange([Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains("Prune run_command's results in the older turns?", output, StringComparison.Ordinal);
        Assert.Contains(UsageText.PruneCaption, output, StringComparison.Ordinal);
        Assert.Equal(NeonSidekick.Llm.ConversationCompactor.PrunedStub(4_000), ResultNow("r1"));
        Assert.Equal(new string('w', 700), ResultNow("w1"));   // another tool's result kept
    }

    /// <summary>Space on Tool calls with no long argument says so for every tool's arguments, and asks nothing (2026-11-30).</summary>
    [Fact]
    public async Task UsagePane_SpaceOnToolCalls_WithNoLongArgument_SaysSo_AndKeepsTheResults()
    {
        UsagePane();
        long id = SeedToolSession();
        var steps = new List<Action<ScriptedInput>> { Line("/sessions " + id), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));
        steps.AddRange([Key(Keys.Enter), .. Enumerable.Repeat(Key(Keys.Down), 2), Key(Keys.Char(' ')), Key(Keys.Escape), Line("/exit")]);   // Tool calls
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.NothingToPruneNotice(new PruneScope(PruneTarget.Arguments, null), _settings.Current.LlmCompactKeepRecent), output, StringComparison.Ordinal);
        Assert.DoesNotContain("Prune every tool's", output, StringComparison.Ordinal);
        Assert.Equal(new string('r', 4_000), ResultNow("r1"));
    }

    /// <summary>
    /// A picture taken out on /usage › Context (2026-12-03, the review's #73) forgets the last request's figure, as /rewind does: it counted the
    /// picture, and the headline would go on showing it.
    /// </summary>
    [Fact]
    public async Task UsagePane_TakingAPictureOut_ForgetsTheLastRequestsFigure()
    {
        UsagePane();
        _clipboardImage = () => SmokeChecks.SolidBmp(4, 4);
        ReplyWithUsage();
        var steps = new List<Action<ScriptedInput>>
        {
            input =>
            {
                foreach (char c in "see ")
                {
                    input.Push(Keys.Char(c));
                }

                input.Push(new ConsoleKeyInfo('v', ConsoleKey.V, false, true, false)).Push(Keys.Enter);   // Alt+V pastes the picture
            },
            Line("/usage"),
        };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns + 1));   // past History onto Pictures
        steps.AddRange([Key(Keys.Enter), Key(Keys.Down), Key(Keys.Char(' ')), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);
        TokenUsage? before = null;
        steps.Insert(1, input => { before = _session.Usage.LastRequest; Line("/usage")(input); });
        steps.RemoveAt(2);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.NotEqual(TokenUsage.Zero, before);
        Assert.Contains(UsageText.PicturesLabel, output, StringComparison.Ordinal);
        Assert.Contains("taken out of the conversation", output, StringComparison.Ordinal);
        Assert.Equal(TokenUsage.Zero, _session.Usage.LastRequest);
    }
}
