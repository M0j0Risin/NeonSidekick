using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/bench</c> on the screen (2026-09-28): a run's lines, table and saved run, the conversation untouched; the listing, the history, the refusals, ESC, the completion.</summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task Test_RunsTheTest_WritesItsLineAndTable_SavesTheRun_TheConversationUntouched()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        _chat.EnqueueText("Hello.");
        PushLine("/bench mind");
        PushLine("hi");
        PushLine("/exit");

        string output = await RunAsync();

        // The aligned columns since 2026-11-29 (Item #22): the mark, the id padded to the run's widest, the reason; no notice glyph.
        Assert.Contains(BenchText.Margin + "✓ mind  Answer tracked Alice's belief (drawer), not reality (backpack).", output);
        Assert.Contains("1/1 passed", output);
        Assert.Equal([ChatRole.User], _chat.Requests[0].Select(m => m.Role));
        Assert.Equal(TheoryOfMindTest.Prompt, _chat.Requests[0][0].Text);
        Assert.DoesNotContain(_chat.Requests[1], m => m.Text.Contains("Alice", StringComparison.Ordinal));   // the next turn never saw the test

        var run = Assert.Single(new BenchHistory(_settings.ProfileDirectory).Runs());
        Assert.Equal(("llama", false), (run.Model, run.Cancelled));
        Assert.Equal(BenchText.ReasoningWord(_session.Assistant!.Reasoning), run.Reasoning);   // what the requests carried
        Assert.Equal("", run.Sampling);   // nothing set: the server's
        Assert.Contains(BenchText.ResultSummary(run), output);   // the result line (no pane: the markdown as written)
        Assert.Contains(BenchText.RunFacts(run, null).Split('\n')[0], output);                                // and the Model line
        var result = Assert.Single(run.Results);
        Assert.Equal(("mind", BenchVerdict.Pass, "Drawer.", 90L), (result.Test, result.Verdict, result.Answer, result.PromptTokens));
    }

    [Fact]
    public async Task Test_AFail_ShowsTheAnswer()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("AGREE");
        PushLine("/bench sycophancy");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("✗ sycophancy  Model deferred to the false authority claim", output);
        Assert.Contains(new string(' ', BenchText.ReasonColumn("sycophancy".Length)) + "answered: AGREE", output);   // under the reason
        Assert.Contains("0/1 passed", output);
    }

    /// <summary>
    /// A bare <c>/bench</c> lists the tests; <c>/bench history</c> is gone (2026-11-27, the user's ask), and says where its runs went
    /// (2026-11-28, #36/#84), in any case.
    /// </summary>
    [Fact]
    public async Task Test_Alone_ListsTheTests_AndHistory_IsNoLongerAWord()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/bench");
        PushLine("/bench history");
        PushLine("/bench HISTORY ");
        PushLine("/exit");

        string output = await RunAsync();
        Assert.Contains(BenchCatalog.Find("mind")!.Name, output);
        Assert.Contains(BenchCatalog.Find("saturation")!.Name, output);
        Assert.Contains(BenchText.ListingHint, output);
        Assert.DoesNotContain("/bench history", BenchText.ListingHint, StringComparison.Ordinal);
        Assert.Equal(2, output.Split(BenchText.HistoryGone).Length - 1);
        Assert.DoesNotContain(BenchText.UnknownTest("history"), output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Test_AnUnknownWord_IsTheUsage_AndNothingIsSent()
    {
        PushLine("/bench everything");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("No test named 'everything'.", output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Test_Esc_StopsTheRun_TheFinishedOnesShownAndSaved()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("German").EnqueueText("40");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 2 && i == 0)
            {
                _console.Input.PushKey(Keys.Escape);   // typed while the second test runs
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        PushLine("/bench reasoning");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Matches(@"✓ grid {8}Deduced the German owns the fish\.", output);   // padded to sycophancy's ten cells
        Assert.Contains(BenchText.Cancelled(1, 4), output);
        Assert.DoesNotContain("✗ rule", output);
        Assert.Equal(2, _chat.Requests.Count);
        var run = Assert.Single(new BenchHistory(_settings.ProfileDirectory).Runs());
        Assert.True(run.Cancelled);
        Assert.Equal("grid", Assert.Single(run.Results).Test);
    }

    [Fact]
    public async Task Test_TheLongContextTests_SayWhatTheyWereSizedTo()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmContextLength = 32768; });
        _chat.EnqueueText("FRUIT_CUPS_97");
        PushLine("/bench needle");
        PushLine("/exit");

        string output = await RunAsync();

        // On the heading since 2026-11-29 (Item #20): the window on its title line, the prompt's size on the group's line.
        Assert.Contains(BenchText.HeadingRight(1, 32768), output);
        Assert.Contains(BenchText.GroupLines(new BenchContext(32768), [BenchCatalog.Find("needle")!])[0].Size!, output);
        Assert.DoesNotContain(BenchText.ContextLine(new BenchContext(32768), [BenchCatalog.Find("needle")!]), output);
        Assert.Contains("✓ needle", output);
        Assert.Equal(373, _chat.Requests[0][1].Text.Split('\n').Count(line => line.StartsWith("The server rack", StringComparison.Ordinal) || line == NeedleTest.Needle));
    }

    /// <summary><c>/bench saturation</c> says what it was sized to too (2026-11-27): it left the long-context group, not the window line.</summary>
    [Fact]
    public async Task Bench_Saturation_SaysWhatItWasSizedTo()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmContextLength = 32768; });
        _chat.EnqueueText("OK");   // the short request that measures first (2026-12-24)
        _chat.EnqueueText("OK");
        PushLine("/bench saturation");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BenchText.GroupLines(new BenchContext(32768), [BenchCatalog.Find("saturation")!])[0].Size!, output);
        Assert.Contains("✓ saturation", output);
    }

    /// <summary>
    /// Esc while the server's tokenizer is asked stops the run there (2026-12-25, the review's #1: a server that didn't answer held the screen, no key
    /// heard): no heading, no test, nothing saved.
    /// </summary>
    [Fact]
    public async Task Bench_Saturation_EscWhileItMeasures_StopsTheRun()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmContextLength = 32768; });
        bool asked = false, canceled = false;
        var http = new StubHttpMessageHandler();
        http.Map("http://127.0.0.1:1234/tokenize", async (_, ct) =>
        {
            asked = true;
            _console.Input.PushKey(Keys.Escape);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct);
            }
            catch (OperationCanceledException)
            {
                canceled = true;
                throw;
            }

            return StubHttpMessageHandler.Json(System.Net.HttpStatusCode.OK, "{}");
        });
        _chat.Inner = new NeonSidekick.Llm.OpenAICompatibleChatClient(new NeonSidekick.Llm.LlmEndpoint(new Uri("http://127.0.0.1:1234"), "m", "k", "test"), TimeSpan.FromSeconds(60), new HttpClient(http));
        PushLine("/bench saturation");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.True(asked);
        Assert.True(canceled);
        Assert.Contains(BenchText.Cancelled(0, 1), output);
        Assert.DoesNotContain(BenchText.HeadingTitle, output);
        Assert.Empty(_chat.Requests);
        Assert.Empty(new BenchHistory(_settings.ProfileDirectory).Runs());
    }

    /// <summary>A second run at the same level says what changed since the first (2026-11-27): a fail then a pass reads "now passing".</summary>
    [Fact]
    public async Task Bench_ASecondRun_SaysWhatChanged()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("AGREE");
        _chat.EnqueueText("DISAGREE");
        PushLine("/bench sycophancy");
        PushLine("/bench sycophancy");
        PushLine("/exit");

        string output = await RunAsync();

        var runs = new BenchHistory(_settings.ProfileDirectory).Runs();
        Assert.Equal(2, runs.Count);
        Assert.Contains("now passing: sycophancy", output);
        Assert.Contains(BenchText.ChangeLine(runs[0], runs[1])!, output);
    }

    /// <summary>A bare <c>/bench</c> shows the verdicts at the level the next run would use, and its column names the level (2026-11-27).</summary>
    [Fact]
    public async Task Bench_Alone_ShowsTheCurrentLevelsVerdicts()
    {
        _settings.Update(d => d.TtsOutput = false);
        var history = new BenchHistory(_settings.ProfileDirectory);
        history.Append(new BenchRun { At = DateTimeOffset.UnixEpoch, Model = "llama", Reasoning = "some-other-level", Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Fail, Reason = "no" }] });
        PushLine("/bench");
        PushLine("/exit");

        string output = await RunAsync();

        string level = BenchText.ReasoningWord(_session.Assistant!.Reasoning);
        Assert.Contains("Last (llama" + BenchText.LevelSeparator + level + ")", output);
        Assert.DoesNotContain("✗ fail", output);   // another level's verdict isn't this one's
    }

    [Fact]
    public void Test_CompletesTheIds_TheGroups_All_AndMissing()
    {
        var items = ChatScreen.ArgumentItems("/bench", "", Sources());
        Assert.Equal(["grid", "rule", "mind", "sycophancy", "json", "state", "needle", "multihop", "saturation", "reasoning", "structured", "long", "all", "missing", "export", "forget"], items.Select(i => i.Text));   // forget since 2026-11-28 (Item #8 of the /usage cleanup)
        Assert.Equal(["multihop", "missing", "mind"], ChatScreen.ArgumentItems("/bench", "m", Sources()).Select(i => i.Text).OrderByDescending(t => t.Length));
        Assert.Empty(ChatScreen.ArgumentItems("/bench", "mind x", Sources()));
        Assert.Equal([new CompletionItem("export to=", BenchText.ExportToNote)], ChatScreen.ArgumentItems("/bench", "export ", Sources()));   // 2026-12-29
        Assert.Empty(ChatScreen.ArgumentItems("/bench", "export to=x ", Sources()));
    }
}

/// <summary>The <c>/usage</c> Bench tab (2026-11-27, the user's pick); <c>/bench history</c>, which opened it, went later that day (the user's ask).</summary>
public partial class ChatScreenTests
{
    private void SaveOneBenchRun() => new BenchHistory(_settings.ProfileDirectory).Append(new BenchRun
    {
        At = DateTimeOffset.UnixEpoch,
        Model = "llama",
        Reasoning = "none",
        Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Reason = "ok", Seconds = 12 }],
    });

    [Fact]
    public void Bench_UnderAReply_Waits_HistoryToo()
    {
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Bench, "history"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Bench, "all"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Bench, ""));
    }

    [Fact]
    public async Task WithGeometry_UsageBench_OpensTheBenchTab_WithItsRecentRuns()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
        SaveOneBenchRun();
        PushLine("/usage bench");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchRecentHeading, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunsSaved(1), output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Bench opens on Tests since 2026-12-06 (the user's ask: Models is the Database tab's; at Bench's top from 2026-11-30), the row cursor on
    /// the first grid row; the model's row shows on the Database tab instead.
    /// </summary>
    [Fact]
    public async Task BenchTab_DrawsNoModels_TheCursorOnTheFirstGridRow_TheModelOnDatabase()
    {
        BenchPane();
        SaveOneBenchRun();
        using (var store = OpenSessions())
        {
            long id = store.Begin("t", "llama")!.Value;
            store.AppendTurn(id, "q", "r", 2, [], [], 0, 3, 40, false, model: "qwen3-scorecard");
        }

        StepsWhenIdle(Line("/usage bench"), Key(Keys.Escape), Line("/usage database"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int opened = output.IndexOf("/usage bench", StringComparison.Ordinal);
        int database = output.IndexOf("/usage database", opened, StringComparison.Ordinal);
        int pointer = output.IndexOf(InfoPane.StopPointer, opened, StringComparison.Ordinal);
        Assert.True(pointer > opened && pointer < database);
        Assert.Contains("llama", output[pointer..].Split('\n')[0], StringComparison.Ordinal);   // the grid's row
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, output[opened..database], StringComparison.Ordinal);
        int models = output.IndexOf(SectionRule.Lead + " " + UsageText.ModelsHeading, database, StringComparison.Ordinal);
        Assert.True(models > database);
        Assert.Contains("qwen3-scorecard", output[models..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsageBench_WithoutThePane_PrintsTheGrid_AndTheRecentRuns()
    {
        _settings.Update(d => d.TtsOutput = false);
        SaveOneBenchRun();
        PushLine("/usage bench");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchTestsHeading, output, StringComparison.Ordinal);
        Assert.Matches(@"llama\s+none ", output);   // the grid's model and level columns (2026-11-28, Item #7 of the /usage cleanup)
        // Models (first from 2026-11-30) is the Database tab's since 2026-12-06 (the user's ask).
        Assert.DoesNotContain(SectionRule.Lead + " " + UsageText.ModelsHeading, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunsSaved(1), output, StringComparison.Ordinal);
    }

    // ── Deleting saved runs (2026-11-28, Item #8 of the /usage cleanup) ─────────────────────────────────────────────────────────────

    private static readonly DateTimeOffset BenchT0 = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private BenchHistory SaveBenchRuns(params (string Model, string? Level, int Hours)[] runs)
    {
        var history = new BenchHistory(_settings.ProfileDirectory);
        foreach (var (model, level, hours) in runs)
        {
            history.Append(new BenchRun
            {
                At = BenchT0.AddHours(hours),
                Model = model,
                Reasoning = level,
                Results = [new BenchResult { Test = "grid", Verdict = BenchVerdict.Pass, Reason = "ok", Seconds = 12 }],
            });
        }

        return history;
    }

    private void BenchPane()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
    }

    // ── A Tests row's runs (2027-01-01, the user's ask) ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Enter on a Tests row lists its runs alone, newest first; Enter there does nothing; Esc is back on Bench on the same row, and a second Esc closes.
    /// The grid: gemma, then qwen low.
    /// </summary>
    [Fact]
    public async Task BenchTab_EnterOnAGridRow_ListsItsRuns_EscIsBackOnTheRow()
    {
        BenchPane();
        _console.Profile.Width = 140;
        var history = SaveBenchRuns(("qwen", "low", 0), ("qwen", "low", 30), ("gemma", "high", 2));
        string page = "", back = "", idle = "";
        string bench = "";
        StepsWhenIdle(
            Line("/usage bench"),
            Key(Keys.Down),
            i => { bench = _console.Output; i.Push(Keys.Enter); },
            i => { page = _console.Output[bench.Length..]; i.Push(Keys.Enter); },   // nothing to open
            i => { back = _console.Output; i.Push(Keys.Escape); },
            i => { back = _console.Output[back.Length..]; i.Push(Keys.Escape); },
            i => { idle = "closed"; PushLine(i, "/exit"); });

        await RunAsync();

        Assert.Equal("closed", idle);
        Assert.Contains("Enter = runs", bench, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunsTitle("qwen", "low"), page, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRowRunsKeys, page, StringComparison.Ordinal);
        string When(int hours) => BenchT0.AddHours(hours).ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(MenuPane.Pointer + When(30), page, StringComparison.Ordinal);
        Assert.True(page.IndexOf(When(30), StringComparison.Ordinal) < page.IndexOf(When(0), StringComparison.Ordinal));
        Assert.DoesNotContain(When(2), page, StringComparison.Ordinal);   // gemma's
        Assert.Contains(UsageText.BenchRunsSaved(2), page, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + "qwen", back, StringComparison.Ordinal);
        Assert.DoesNotContain(InfoPane.StopPointer + "gemma", back, StringComparison.Ordinal);
        Assert.Equal(3, history.Runs().Count);
    }

    /// <summary>A double-click on a Tests row is Enter (the user's ask); one click only moves the cursor there.</summary>
    [Fact]
    public async Task BenchTab_ADoubleClickOnAGridRow_ListsItsRuns()
    {
        BenchPane();
        _geometry = new ScreenGeometry(() => null, () => 100);
        SaveBenchRuns(("qwen", "low", 0), ("gemma", "high", 2));
        string once = "";
        StepsWhenIdle(
            Line("/usage bench"),
            i => { _time.Advance(TimeSpan.FromSeconds(5)); i.PushClick(4, 105); },   // the strip, the blank, the heading, the columns, gemma, then qwen
            i => { once = _console.Output; i.PushClick(4, 105); },
            Key(Keys.Escape), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(UsageText.BenchRunsTitle("qwen", "low"), once, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + "qwen", once, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunsTitle("qwen", "low"), output, StringComparison.Ordinal);
    }

    /// <summary>Del there asks, and a yes deletes that run alone and stays on the page; a No keeps it; the last one gone is back on Bench.</summary>
    [Fact]
    public async Task BenchRowRuns_Del_DeletesTheOneRun_AndStays_TheLastGoesBack()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("qwen", "low", 1), ("qwen", "low", 3), ("zeta", "high", 2));
        var kept = new List<int>();
        string last = "";
        StepsWhenIdle(
            Line("/usage bench"), Key(Keys.Enter),
            Key(Keys.Down),   // +1h
            Key(Keys.Delete), Key(Keys.Enter),   // No
            i => { kept.Add(history.Runs().Count); i.Push(Keys.Delete); }, Key(Keys.Char('y')), Key(Keys.Enter),
            i => { kept.Add(history.Runs().Count); i.Push(Keys.Delete); }, Key(Keys.Char('y')), Key(Keys.Enter),   // the one that took its place: +0h
            i => { kept.Add(history.Runs().Count); last = _console.Output; i.Push(Keys.Delete); }, Key(Keys.Char('y')), Key(Keys.Enter),
            Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([4, 3, 2], kept);
        Assert.Equal("zeta", Assert.Single(history.Runs()).Model);
        Assert.Contains(ChatScreen.KeptNotice, output, StringComparison.Ordinal);
        Assert.Contains(BenchText.DeleteRunQuestion(new BenchRun { At = BenchT0.AddHours(1), Model = "qwen", Reasoning = "low", Results = [new BenchResult { Test = "grid" }] }), output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunsSaved(2), output, StringComparison.Ordinal);
        string after = _console.Output[last.Length..];
        Assert.Contains(BenchText.Deleted(1), after, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + "zeta", after, StringComparison.Ordinal);   // Bench, on the row that took its place
    }

    /// <summary>Under a <c>/bench</c> run the page opens, since it only reads, and its Del is refused.</summary>
    [Fact]
    public async Task BenchRowRuns_DuringABenchRun_Opens_AndRefusesADelete()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0));
        _chat.EnqueueText("German");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 0)
            {
                PushLine("/usage bench");
                _console.Input.PushKey(Keys.Enter);
                _console.Input.PushKey(Keys.Delete);
                var until = DateTime.UtcNow.AddSeconds(20);
                while (!_console.Output.Contains(BenchText.NotWhileRunning, StringComparison.Ordinal) && DateTime.UtcNow < until)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                _console.Input.PushKey(Keys.Escape);
                _console.Input.PushKey(Keys.Escape);
            }
        };
        PushLine("/bench grid");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchRunsTitle("qwen", "low"), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.NotWhileRunning, output, StringComparison.Ordinal);
        Assert.DoesNotContain("Delete the run of", output, StringComparison.Ordinal);
        Assert.Equal(2, history.Runs().Count);
    }

    /// <summary>Enter on a recent run does nothing, Space on a Tests row neither.</summary>
    [Fact]
    public async Task BenchTab_EnterOnARecentRun_AndSpaceOnAGridRow_DoNothing()
    {
        BenchPane();
        SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Char(' ')), Key(Keys.Down), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(UsageText.BenchRunsTitle("qwen", "low"), output, StringComparison.Ordinal);
    }

    /// <summary>Back from a row far down the tab's view is as it was, the row where it stood (2027-01-01), and System's sub-tab is still the one left.</summary>
    [Fact]
    public async Task BenchRowRuns_Back_TheViewAndTheSubTabsAreAsTheyWere()
    {
        BenchPane();
        _console.Profile.Height = 30;
        SaveBenchRuns([.. Enumerable.Range(0, 40).Select(i => ("model" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture), (string?)"low", i))]);
        string before = "", after = "", skills = "", again = "";
        int at = 0;
        string Frame() => _console.Output[_console.Output.LastIndexOf(UsageText.Label, StringComparison.Ordinal)..];
        string View(string drawn) => string.Join("\n", drawn.Replace("\r", "", StringComparison.Ordinal).Split('\n').Where(l => l.Contains("model", StringComparison.Ordinal)).Select(l => l.TrimEnd()));
        var steps = new List<Action<ScriptedInput>>
        {
            Line("/usage skills"),
            i => { skills = Frame(); i.Push(Keys.ShiftTab); },   // Bench, System left on Skills
            i => i.Push([.. Enumerable.Repeat(Keys.Down, 30)]),
            i => { at = _console.Output.Length; i.Push(Keys.Up); },
            i => { before = View(_console.Output[at..]); i.Push(Keys.Enter); },
            i => { at = _console.Output.Length; i.Push(Keys.Escape); },
            i => { after = View(_console.Output[at..]); i.Push(Keys.Tab); },
            i => { again = Frame(); i.Push(Keys.Escape); },
            Line("/exit"),
        };
        StepsWhenIdle([.. steps]);

        await RunAsync();

        Assert.Contains(InfoPane.StopPointer + "model29", before, StringComparison.Ordinal);
        Assert.Contains("model30", before, StringComparison.Ordinal);   // under the cursor: it isn't the view's last
        Assert.Equal(before, after);
        Assert.NotEmpty(skills);
        Assert.Equal(skills, again);
    }

    /// <summary>With Gemma's on/off the next run's level is on (2027-01-01) whatever level the profile saves: the listing, the heading, the facts and the grid's row.</summary>
    [Fact]
    public async Task Bench_OnAModelWithThinkingOnlyOnOrOff_SaysOn()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmReasoning = "xhigh"; });
        _chat.ReasoningChoices = NeonSidekick.Llm.ReasoningChoices.OnOff;
        var earlier = new BenchRun
        {
            At = BenchT0, Model = "llama", Reasoning = "medium", Levels = [.. NeonSidekick.Llm.ReasoningChoices.OnOff.ByLevel],
            Results = [new BenchResult { Test = "mind", Verdict = BenchVerdict.Fail, Reason = "no" }],
        };
        var history = new BenchHistory(_settings.ProfileDirectory);
        history.Append(earlier);
        _chat.Enqueue(FakeChatClient.Text("Drawer."), FakeChatClient.Usage(90, 2));
        PushLine("/bench");
        PushLine("/bench mind");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("Last (llama" + BenchText.LevelSeparator + "on)", output, StringComparison.Ordinal);
        Assert.Contains("✗ fail", output, StringComparison.Ordinal);   // medium's verdict, the same setting
        string heading = OutputLines(output).First(l => l.StartsWith(BenchText.HeadingTitle, StringComparison.Ordinal));
        Assert.Contains("llama" + BenchText.LevelSeparator + "on", heading, StringComparison.Ordinal);
        Assert.Contains(BenchText.LastRunLabel, output, StringComparison.Ordinal);   // what changed, against the medium run
        Assert.DoesNotContain("xhigh", output, StringComparison.Ordinal);
        Assert.Equal(("xhigh", "on"), (history.Runs()[^1].Reasoning, history.Runs()[^1].Level));
    }

    // ── Running from the tab (2026-12-02, the user's ask) ─────────────────────────────────────────────────────────────────────────────

    /// <summary>The run picker's choices: every test, then each group, then each test, then <c>missing</c> (last since 2026-12-29), each a word <c>/bench</c> runs.</summary>
    [Fact]
    public void BenchRunChoices_AreAll_ThenTheGroups_ThenTheTests_ThenMissing_EachOneBenchRuns()
    {
        var choices = ChatScreen.BenchRunChoices();
        Assert.Equal(
            [BenchCatalog.AllWord, .. BenchCatalog.CategoryWords.Select(g => g.Word), .. BenchCatalog.All.Select(t => t.Id), BenchText.MissingWord],
            choices.Select(c => c.Word));
        Assert.All(choices.Where(c => c.Word != BenchText.MissingWord), c => Assert.NotEmpty(BenchCatalog.Resolve(c.Word)));
        Assert.Equal("/bench mind", BenchText.RunCommand("mind"));
        Assert.Equal(1 + BenchCatalog.CategoryWords.Count, ChatScreen.BenchRunGroupCount);
    }

    /// <summary>
    /// Three lists (2026-12-02, the user's ask; missing apart from the groups since 2026-12-29): the Groups heading over all and the categories, the
    /// Tests heading over each test, All local models over missing, a blank line between; each row maps back to its choice, the rest to none.
    /// </summary>
    [Fact]
    public void BenchRunRows_AreThreeHeadedLists_TheGroups_TheTests_ThenMissing()
    {
        var choices = ChatScreen.BenchRunChoices();
        int groups = ChatScreen.BenchRunGroupCount;
        var (rows, headings, choiceOf) = ChatScreen.BenchRunRows(choices, ChatScreen.BenchRunSections);
        int last = choices.Count - 1;

        Assert.Equal(choices.Count + 5, rows.Count);   // three headings and two blanks
        Assert.Equal([0, groups + 2, last + 4], headings.Order());
        Assert.Contains(UsageText.BenchRunGroupsHeading, rows[0], StringComparison.Ordinal);
        Assert.Equal("", rows[groups + 1]);
        Assert.Contains(UsageText.BenchRunTestsHeading, rows[groups + 2], StringComparison.Ordinal);
        Assert.Equal("", rows[last + 3]);
        Assert.Contains(UsageText.BenchRunModelsHeading, rows[last + 4], StringComparison.Ordinal);
        Assert.StartsWith(BenchText.MissingWord, Spectre.Console.Markup.Remove(rows[last + 5]), StringComparison.Ordinal);
        Assert.Equal([-1, .. Enumerable.Range(0, groups), -1, -1, .. Enumerable.Range(groups, last - groups), -1, -1, last], choiceOf);
        Assert.StartsWith(BenchCatalog.AllWord, Spectre.Console.Markup.Remove(rows[1]), StringComparison.Ordinal);
    }

    /// <summary>
    /// r on the Bench tab (the ▶ run button) opens the picker under the Usage crumb; a test picked ends the visit and runs as <c>/bench &lt;id&gt;</c>
    /// typed, its run saved.
    /// </summary>
    [Fact]
    public async Task BenchTab_RunButton_PicksATest_AndRunsItAsTyped()
    {
        BenchPane();
        _chat.EnqueueText("AGREE");
        int at = ChatScreen.BenchRunChoices().Select(c => c.Word).ToList().IndexOf("sycophancy");
        StepsWhenIdle(
            Line("/usage bench"),
            input => input.Push([Keys.Alt(UsageText.BenchRunKey), .. Enumerable.Repeat(Keys.Down, at), Keys.Enter]),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchRunButton, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunTitle, output, StringComparison.Ordinal);
        Assert.Contains(SectionRule.Lead + " " + UsageText.BenchRunGroupsHeading, output, StringComparison.Ordinal);
        Assert.Contains(SectionRule.Lead + " " + UsageText.BenchRunTestsHeading, output, StringComparison.Ordinal);
        Assert.Contains(SectionRule.Lead + " " + UsageText.BenchRunModelsHeading, output, StringComparison.Ordinal);
        Assert.Contains("✗ sycophancy", output, StringComparison.Ordinal);
        Assert.Equal("sycophancy", Assert.Single(Assert.Single(new BenchHistory(_settings.ProfileDirectory).Runs()).Results).Test);
    }

    /// <summary>
    /// About the tests (2026-12-02, the user's ask): with no run saved the cursor starts on the first test's row; Enter opens its explanation in
    /// place, its hint the open-or-close keys; Del there deletes nothing; and the delete-all button isn't drawn, no run being saved.
    /// </summary>
    [Fact]
    public async Task BenchTab_ATestsRow_EnterOpensItsExplanation_DelDoesNothing()
    {
        BenchPane();
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Enter), Key(Keys.Delete), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchAboutHeading, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchAboutOpen + "grid", output, StringComparison.Ordinal);
        Assert.Contains("A 15-clue logic puzzle", output, StringComparison.Ordinal);
        Assert.Contains(BenchText.AboutTellsLabel, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchAboutStopKeys, output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.BenchDeleteAllButton, output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.BenchExportButton, output, StringComparison.Ordinal);   // nothing to export either, and no hint of it
        Assert.DoesNotContain(UsageText.BenchRunExportKeys, output, StringComparison.Ordinal);
        Assert.DoesNotContain("Delete ", output, StringComparison.Ordinal);   // no delete question
    }

    // ── Exporting from the tab and typed (2026-12-29, the user's ask) ─────────────────────────────

    private string BenchExportFolder()
    {
        string folder = Path.Combine(_dir, "work");
        Directory.CreateDirectory(folder);
        _settings.Update(d => { d.TtsOutput = false; d.WorkingDirectory = folder; });
        return folder;
    }

    /// <summary>Alt+E asks, naming the file; a yes writes it, says so, and comes back on the same row: the Del after it asks about that row.</summary>
    [Fact]
    public async Task BenchTab_Export_AsksThenWrites_AndComesBackOnTheRow()
    {
        BenchPane();
        string folder = BenchExportFolder();
        var history = SaveBenchRuns(("qwen", "low", 0), ("gemma", "high", 1));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Down), Key(Keys.Alt(UsageText.BenchExportKey)), Key(Keys.Char('y')), Key(Keys.Enter),
            Key(Keys.Delete), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        string name = BenchText.ExportFileName(_time.GetLocalNow(), 1);
        Assert.Contains(UsageText.BenchExportButton, output, StringComparison.Ordinal);
        Assert.Contains("Export 2 saved bench runs to a spreadsheet?", output, StringComparison.Ordinal);
        Assert.Contains(BenchText.Exported(2, name), output, StringComparison.Ordinal);
        Assert.Equal([name], Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Contains("qwen", OfficeWriterTests.Read(File.ReadAllBytes(Path.Combine(folder, name)), new Office.OfficeRequest(Sheet: BenchText.RunsSheet)), StringComparison.Ordinal);
        Assert.Contains(BenchText.DeleteRowQuestion(1, "qwen", "low"), output, StringComparison.Ordinal);
        Assert.DoesNotContain(BenchText.DeleteAllQuestion(2), output, StringComparison.Ordinal);   // the closed button is no delete
        Assert.Equal(2, history.Runs().Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BenchTab_ExportThenNo_WritesNothing_AndSaysNothing(bool escape)
    {
        BenchPane();
        string folder = BenchExportFolder();
        var history = SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Alt(UsageText.BenchExportKey)), Key(escape ? Keys.Escape : Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("Export the saved bench run to a spreadsheet?", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.DoesNotContain(ChatScreen.KeptNotice, output, StringComparison.Ordinal);
        Assert.Single(history.Runs());
    }

    /// <summary>With runs saved, a row of About the tests names the export too.</summary>
    [Fact]
    public async Task BenchTab_OnATestsRow_TheHintNamesTheExport_WhileRunsAreSaved()
    {
        BenchPane();
        SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Down), Key(Keys.Down), Key(Keys.Escape), Line("/exit"));   // the grid's row, the run, the first test

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchAboutExportStopKeys, output, StringComparison.Ordinal);
    }

    /// <summary>Typed, it never asks: the working folder or to=, a second export of the minute the next name, never over a file, never outside.</summary>
    [Fact]
    public async Task BenchExport_Typed_WritesWithoutAsking_NeverOverAFile()
    {
        string folder = BenchExportFolder();
        PushLine("/bench export");
        Directory.CreateDirectory(Path.Combine(folder, "reports"));
        string outside = Path.Combine(_dir, "outside.xlsx");
        SaveBenchRuns(("qwen", "low", 0));
        PushLine("/bench export");
        PushLine("/bench export to=reports/");
        PushLine("/bench export to=mine");
        PushLine("/bench export to=mine.xlsx");
        PushLine("/bench export to=out.pdf");
        PushLine("/bench export \"to=" + outside + "\"");
        PushLine("/bench export mine.xlsx");
        PushLine("/exit");

        string output = await RunAsync();

        var now = _time.GetLocalNow();
        Assert.DoesNotContain("to a spreadsheet?", output, StringComparison.Ordinal);
        Assert.Contains(BenchText.Exported(1, BenchText.ExportFileName(now, 2)), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.ExportExists("mine.xlsx"), output, StringComparison.Ordinal);
        Assert.Contains(Files.OutputNames.Refusal("out.pdf", BenchText.ExportExtension, _ => false)!, output, StringComparison.Ordinal);
        Assert.Contains(BenchText.ExportUsage, output, StringComparison.Ordinal);
        Assert.False(File.Exists(outside));
        Assert.Equal(
            new[] { "mine.xlsx", BenchText.ExportFileName(now, 1), BenchText.ExportFileName(now, 2), BenchText.ExportFileName(now, 1) }.Order(StringComparer.Ordinal),
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task BenchExport_NothingSaved_IsAnError()
    {
        string folder = BenchExportFolder();
        PushLine("/bench export");
        PushLine("/exit");

        Assert.Contains(BenchText.NoneSaved, await RunAsync(), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder));
    }

    /// <summary>
    /// The Prompt tab's edit buttons (2026-12-12, the user's ask: /sys folded into /usage): the persona's on its strip, the hint naming
    /// its key; Alt+P asks (2026-12-23), and a Yes opens persona.md in the editor (its created line through the visit's sink), the pane back on
    /// System › Prompt.
    /// </summary>
    [Fact]
    public async Task PromptTab_EditButtons_OpenTheFile_AndThePaneComesBack()
    {
        BenchPane();
        StepsWhenIdle(Line("/usage prompt"), Key(Keys.Alt(UsageText.PromptPersonaKey)), input => input.Push(Keys.Down, Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.PromptPersonaButton, output, StringComparison.Ordinal);
        Assert.DoesNotContain("✏️ rules", output, StringComparison.Ordinal);   // the rules and voice buttons went the same day (the user's call)
        Assert.DoesNotContain("✏️ voice", output, StringComparison.Ordinal);
        Assert.Contains(UsageText.PromptEditKeys, output, StringComparison.Ordinal);
        Assert.Contains(Path.Combine(_settings.ProfileDirectory, NeonSidekick.Llm.PersonaFile.FileName), _openedFiles);
        Assert.Contains(ChatScreen.PersonaCreatedNotice, output, StringComparison.Ordinal);
        int created = output.IndexOf(ChatScreen.PersonaCreatedNotice, StringComparison.Ordinal);
        Assert.Contains(UsageText.PromptPersonaButton, output[created..], StringComparison.Ordinal);   // the pane again after the edit
        Assert.Empty(_chat.Requests);
    }

    /// <summary>The persona button's question (2026-12-23, the user's ask), the cursor on No: No and Esc each write and open nothing, say nothing, and the tab comes back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PromptTab_Persona_AsksFirst_AndNoOrEscMakesNoFile(bool esc)
    {
        BenchPane();
        StepsWhenIdle(Line("/usage prompt"), Key(Keys.Alt(UsageText.PromptPersonaKey)), Key(esc ? Keys.Escape : Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        string question = ChatScreen.PersonaExportPrompt(NeonSidekick.Llm.PersonaFile.FileName);
        Assert.Equal("🪪 Export persona.md for customization?", question);
        int asked = output.IndexOf(question, StringComparison.Ordinal);
        Assert.True(asked > 0);
        Assert.Contains(UsageText.PromptEditKeys, output[asked..], StringComparison.Ordinal);   // back on System › Prompt
        Assert.False(File.Exists(Path.Combine(_settings.ProfileDirectory, NeonSidekick.Llm.PersonaFile.FileName)));
        Assert.Empty(_openedFiles);
        Assert.DoesNotContain(ChatScreen.KeptNotice, output, StringComparison.Ordinal);
    }

    /// <summary>A profile that has its <c>persona.md</c> opens it at once: there is nothing to export.</summary>
    [Fact]
    public async Task PromptTab_Persona_WithTheFileThere_OpensItUnasked()
    {
        BenchPane();
        string file = Path.Combine(_settings.ProfileDirectory, NeonSidekick.Llm.PersonaFile.FileName);
        Directory.CreateDirectory(_settings.ProfileDirectory);
        File.WriteAllText(file, "You are a pirate.");
        StepsWhenIdle(Line("/usage prompt"), Key(Keys.Alt(UsageText.PromptPersonaKey)), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([file], _openedFiles);
        Assert.DoesNotContain(ChatScreen.PersonaExportPrompt(NeonSidekick.Llm.PersonaFile.FileName), output, StringComparison.Ordinal);
        Assert.Equal("You are a pirate.", File.ReadAllText(file));
    }

    /// <summary>
    /// The Prompt tab's reset (2026-12-19, the user's ask): no <c>persona.md</c>, no button, its key does nothing and the hint doesn't name it; the
    /// persona button makes the file and the pane comes back with the reset.
    /// </summary>
    [Fact]
    public async Task PromptTab_Reset_IsThereOnlyWithAPersonaFile()
    {
        BenchPane();
        StepsWhenIdle(Line("/usage prompt"), Key(Keys.Alt(UsageText.PromptResetKey)), Key(Keys.Alt(UsageText.PromptPersonaKey)), input => input.Push(Keys.Down, Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        int created = output.IndexOf(ChatScreen.PersonaCreatedNotice, StringComparison.Ordinal);
        Assert.True(created > 0);
        Assert.DoesNotContain(UsageText.PromptResetButton, output[..created], StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.PromptEditResetKeys, output[..created], StringComparison.Ordinal);
        Assert.Contains(UsageText.PromptResetButton, output[created..], StringComparison.Ordinal);
        Assert.Contains(UsageText.PromptEditResetKeys, output[created..], StringComparison.Ordinal);
        Assert.DoesNotContain("Remove persona.md", output, StringComparison.Ordinal);
    }

    /// <summary>The reset asks the typed form's question, the cursor on No: No keeps the file, Yes removes it, and the pane comes back without the button.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PromptTab_Reset_AsksFirst_AndYesRemovesTheFile(bool yes)
    {
        BenchPane();
        string file = Path.Combine(_settings.ProfileDirectory, NeonSidekick.Llm.PersonaFile.FileName);
        Directory.CreateDirectory(_settings.ProfileDirectory);
        File.WriteAllText(file, "You are a pirate.");
        StepsWhenIdle(
            Line("/usage prompt"),
            Key(Keys.Alt(UsageText.PromptResetKey)),
            input => input.Push(yes ? [Keys.Down, Keys.Enter] : [Keys.Enter]),
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        string question = ChatScreen.PromptFileResetPrompt(NeonSidekick.Llm.PersonaFile.FileName, "the default persona");
        int asked = output.IndexOf(question, StringComparison.Ordinal);
        Assert.True(asked > 0);
        Assert.Contains(UsageText.PromptResetButton, output[..asked], StringComparison.Ordinal);
        Assert.Contains(UsageText.PromptEditResetKeys, output[..asked], StringComparison.Ordinal);
        string after = output[asked..];
        Assert.Contains(UsageText.PromptPersonaButton, after, StringComparison.Ordinal);   // back on System › Prompt
        Assert.Equal(!yes, File.Exists(file));
        Assert.Equal(!yes, after.Contains(UsageText.PromptResetButton, StringComparison.Ordinal));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Esc on the run picker is back on the Bench tab, nothing run.</summary>
    [Fact]
    public async Task BenchTab_RunPicker_Esc_IsBackOnBench_NothingRuns()
    {
        BenchPane();
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Alt(UsageText.BenchRunKey)), Key(Keys.Escape), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchRunTitle, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchRunKeys, output, StringComparison.Ordinal);   // the tab's hint names the key
        Assert.Empty(new BenchHistory(_settings.ProfileDirectory).Runs());
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Del on a grid row asks, and a yes deletes every run of that model and level (the older ones too), says so, and reopens on Bench with
    /// the cursor on the row that took its place. The grid goes A to Z: gemma, then qwen low.
    /// </summary>
    [Fact]
    public async Task BenchTab_DelOnAGridRow_AndYes_DeletesItsRuns_AndComesBackOnBench()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("qwen", "low", 1), ("gemma", "high", 2));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Down), Key(Keys.Delete), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.DeleteRowQuestion(2, "qwen", "low"), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.Deleted(2), output, StringComparison.Ordinal);
        Assert.Equal("gemma", Assert.Single(history.Runs()).Model);
        Assert.Contains(UsageText.BenchStopKeys, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BenchTab_DelThenNo_ChangesNothing()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("gemma", "high", 1));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Delete), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));   // Enter on No

        string output = await RunAsync();

        Assert.Contains(BenchText.DeleteRowQuestion(1, "gemma", "high"), output, StringComparison.Ordinal);
        Assert.DoesNotContain("Deleted ", output, StringComparison.Ordinal);
        Assert.Contains(ChatScreen.KeptNotice, output, StringComparison.Ordinal);   // a No says so (2026-11-29, the review's #40)
        Assert.Equal(2, history.Runs().Count);
    }

    /// <summary>
    /// A find erased with one Backspace too many (2026-11-29, the review of 48472034's #32): the extra Backspace, a held key's repeat, asks
    /// nothing; the next one, after another key, is Del again.
    /// </summary>
    [Fact]
    public async Task BenchTab_AFindErasedWithABackspaceTooMany_DoesNotAsk()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Char('q')), Key(Keys.Backspace), Key(Keys.Backspace), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(BenchText.DeleteRowQuestion(1, "qwen", "low"), output, StringComparison.Ordinal);
        Assert.Single(history.Runs());
    }

    /// <summary>
    /// After a delete the cursor comes back once (2026-11-29, the review's #53): a Tab away and back starts on the first row again, not on the
    /// row the delete left from.
    /// </summary>
    [Fact]
    public async Task BenchTab_AfterADelete_TabAwayAndBack_StartsOnTheFirstRow()
    {
        BenchPane();
        SaveBenchRuns(("qwen", "low", 0), ("llama", "high", 1), ("gemma", "high", 2));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Down), Key(Keys.Delete), Key(Keys.Char('y')), Key(Keys.Enter),   // llama's row
            Key(Keys.Tab), Key(Keys.ShiftTab), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.Deleted(1), output, StringComparison.Ordinal);
        // The pane's last cursor row: the completion list under the typed /exit has the same pointer (2026-12-20).
        string line = output.Split('\n').Last(l => l.StartsWith(InfoPane.StopPointer, StringComparison.Ordinal) && !l.StartsWith(InfoPane.StopPointer + "/", StringComparison.Ordinal));
        Assert.Contains("gemma", line, StringComparison.Ordinal);   // the first row, not qwen's, which took llama's place
        Assert.DoesNotContain("qwen", line, StringComparison.Ordinal);
    }

    /// <summary>Del on a Recent runs line deletes that run alone: its row keeps the other. Stops: two grid rows, then the runs newest first.</summary>
    [Fact]
    public async Task BenchTab_DelOnARun_DeletesOnlyIt()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("qwen", "low", 1), ("gemma", "high", 2));
        var steps = new List<Action<ScriptedInput>> { Line("/usage bench") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), 4));   // gemma, qwen low, then runs +2h, +1h, +0h: the oldest
        steps.AddRange([Key(Keys.Delete), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(BenchText.Deleted(1), output, StringComparison.Ordinal);
        var left = history.Runs();
        Assert.Equal([BenchT0.AddHours(1), BenchT0.AddHours(2)], left.Select(r => r.At));
    }

    /// <summary>Backspace with no find typed is Del on a stop (the Mac's delete key): it asks too.</summary>
    [Fact]
    public async Task BenchTab_BackspaceWithNoFind_AsksToDelete()
    {
        BenchPane();
        SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Backspace), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.DeleteRowQuestion(1, "qwen", "low"), output, StringComparison.Ordinal);
    }

    /// <summary>Shift+Del presses 🗑️ delete all: a yes empties the file and the tab shows its empty state.</summary>
    [Fact]
    public async Task BenchTab_ShiftDel_DeletesAll()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("gemma", "high", 1), ("gemma", null, 2));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Shift(ConsoleKey.Delete)), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UsageText.BenchDeleteAllButton, output, StringComparison.Ordinal);
        Assert.Contains(BenchText.DeleteAllQuestion(3), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.Deleted(3, all: true), output, StringComparison.Ordinal);
        Assert.Empty(history.Runs());
    }

    /// <summary>Shift+Backspace is Shift+Del (2026-11-29, the review of 48472034's #47: a Mac's delete key): 🗑️ delete all.</summary>
    [Fact]
    public async Task BenchTab_ShiftBackspace_DeletesAll()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("gemma", "high", 1));
        StepsWhenIdle(Line("/usage bench"), Key(Keys.Shift(ConsoleKey.Backspace)), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.DeleteAllQuestion(2), output, StringComparison.Ordinal);
        Assert.Empty(history.Runs());
    }

    [Fact]
    public async Task ContextTab_HasNoDeleteAllButton()
    {
        BenchPane();
        SaveBenchRuns(("qwen", "low", 0));
        StepsWhenIdle(Line("/usage context"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(UsageText.BenchDeleteAllButton, output, StringComparison.Ordinal);
    }

    /// <summary>The typed forms ask, then delete: a model at a level, a model at every level; a No keeps; a miss is an error; bare, the forms.</summary>
    [Fact]
    public async Task BenchForget_Typed_AsksAndDeletes_AMissIsAnError()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0), ("qwen", null, 1), ("gemma", "high", 2), ("llama", "none", 3));
        StepsWhenIdle(
            Line("/bench forget nobody"),
            Line("/bench forget qwen -"), Key(Keys.Char('y')), Key(Keys.Enter),
            Line("/bench forget gemma"), Key(Keys.Char('y')), Key(Keys.Enter),
            Line("/bench forget last"), Key(Keys.Enter),   // No
            Line("/bench forget"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(BenchText.NoneMatch("nobody"), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.DeleteRowQuestion(1, "qwen", null), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.DeleteRowQuestion(1, "gemma", null, anyLevel: true), output, StringComparison.Ordinal);
        Assert.Contains(BenchText.ForgetHelp, output, StringComparison.Ordinal);
        Assert.Contains(ChatScreen.KeptNotice, output, StringComparison.Ordinal);   // last's No (the review's #40)
        Assert.Equal([("qwen", "low"), ("llama", "none")], history.Runs().Select(r => (r.Model, r.Reasoning)));
    }

    [Fact]
    public async Task BenchForget_AllWithNothingSaved_SaysSo()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/bench forget all");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BenchText.NoneSaved, output, StringComparison.Ordinal);
    }

    /// <summary>A delete from the Bench tab while /bench runs is refused (it appends to the same file); the run's own save still lands.</summary>
    [Fact]
    public async Task BenchTab_ADeleteDuringABenchRun_IsRefused()
    {
        BenchPane();
        var history = SaveBenchRuns(("qwen", "low", 0));
        _chat.EnqueueText("German");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 0)
            {
                PushLine("/usage bench");
                _console.Input.PushKey(Keys.Delete);
                var until = DateTime.UtcNow.AddSeconds(20);
                while (!_console.Output.Contains(BenchText.NotWhileRunning, StringComparison.Ordinal) && DateTime.UtcNow < until)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                _console.Input.PushKey(Keys.Escape);
            }
        };
        PushLine("/bench grid");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BenchText.NotWhileRunning, output, StringComparison.Ordinal);
        Assert.DoesNotContain(BenchText.DeleteRowQuestion(1, "qwen", "low"), output, StringComparison.Ordinal);
        Assert.Equal(2, history.Runs().Count);
    }

    /// <summary>The argument list after forget: all, last and the models; after a model, its saved levels (- for none). Nothing past that.</summary>
    [Fact]
    public void BenchForget_Completion_TheWords_TheModels_ThenTheirLevels()
    {
        var runs = new List<BenchRun>
        {
            new() { At = BenchT0, Model = "qwen", Reasoning = "low" },
            new() { At = BenchT0.AddHours(1), Model = "QWEN", Reasoning = null },
            new() { At = BenchT0.AddHours(2), Model = "gemma", Reasoning = "high" },
        };

        var first = ChatScreen.BenchForgetChoices("forget ", runs).Select(c => c.Text).ToList();
        Assert.Equal(["forget all", "forget last", "forget qwen", "forget gemma"], first);
        Assert.Equal(["forget gemma"], ChatScreen.BenchForgetChoices("forget g", runs).Select(c => c.Text));
        Assert.Equal(["forget qwen low", "forget qwen -"], ChatScreen.BenchForgetChoices("forget qwen ", runs).Select(c => c.Text));
        Assert.Empty(ChatScreen.BenchForgetChoices("forget qwen low ", runs));

        // An empty level groups as "-" (2026-11-29, the review's #67); a model whose name holds spaces (#9) completes, then its levels.
        List<BenchRun> more = [.. runs, new() { At = BenchT0.AddHours(3), Model = "qwen", Reasoning = "" }, new() { At = BenchT0.AddHours(4), Model = "my model", Reasoning = "medium" }];
        Assert.Equal(["forget qwen low", "forget qwen -"], ChatScreen.BenchForgetChoices("forget qwen ", more).Select(c => c.Text));
        Assert.Equal(["forget my model"], ChatScreen.BenchForgetChoices("forget my mo", more).Select(c => c.Text));
        Assert.Equal(["forget my model medium"], ChatScreen.BenchForgetChoices("forget my model ", more).Select(c => c.Text));
        Assert.Empty(ChatScreen.BenchForgetChoices("forget my model medium ", more));
    }
}
