using System.Text.Json;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The gap review's clean passes in a row and what came with them (2026-10-17, the user's report: one "0 gaps" pass ended a review the next
/// pass would still have found plenty in): the loop's streak and its limit, the confirming focus, <c>present_plan</c>'s <c>checked</c> and
/// <c>minor</c>, the summary and each pass's cost, the <c>review:</c> line and <c>/plan open</c>'s mark, the <c>confirm</c> reviewer, and
/// <c>/plan chat</c>'s session state.
/// </summary>
public class PlanCleanPassesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly WorkingDirectory _files;
    private readonly PlanSession _session = new();
    private readonly List<PlanPresentation> _presented = new();
    private PlanVerdict _verdict = new(PlanChoice.Refine);
    private readonly PresentPlanTool _tool;
    private int _sizeLimit = PlanText.PlanSizeLimit;   // Plan size limit (2026-12-08): the tool reads it at each call

    // Steps with their Done when lines (2026-10-22): a clean pass on a plan with a structural problem is refused (PlanText.ShapeCleanResult).
    private const string Plan = "# Guide\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n";
    private const string Revised = "# Guide\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n- [ ] Test it\n  Done when: the guide's check passes\n";

    /// <summary>The body's length a pass's result says (2026-10-21, <see cref="PlanText.SizeSentence"/>).</summary>
    private static int BodyChars(string markdown) => PlanGapLoopTests.BodyChars(markdown);
    private static readonly string[] Checked = PlanGapLoopTests.Checked;

    public PlanCleanPassesTests()
    {
        _files = new WorkingDirectory(() => _dir, _time);
        _tool = new PresentPlanTool(_session, _files, _time, (plan, _) =>
        {
            _presented.Add(plan);
            return Task.FromResult(_verdict);
        }, () => 5, () => 2, sizeLimit: () => _sizeLimit);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string FileText() => File.ReadAllText(Path.Combine(_dir, _session.Path!.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>A plan presented once, then a loop of <paramref name="clean"/> clean passes on its first pass.</summary>
    private async Task<PlanGapLoop> PassOneAsync(int clean = 2, int limit = 5, PlanReviewer reviewer = PlanReviewer.Model, string plan = Plan)
    {
        _session.Enter("Add a guide");
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", plan));
        var loop = _session.StartClosing(reviewer, limit, clean);
        loop.BeginPass(PlanDocument.Body(FileText()));
        _presented.Clear();
        return loop;
    }

    private void NextPass(PlanGapLoop loop)
    {
        Assert.Null(loop.Next(true, false, PlanDocument.Body(FileText())));
        loop.BeginPass(PlanDocument.Body(FileText()));
    }

    // ── The loop ────────────────────────────────────────────────────────────

    [Fact]
    public void Loop_CleanThenClean_ConvergesAtTwo_AndClean_Gaps_CleanStartsAgain()
    {
        var loop = new PlanGapLoop(PlanReviewer.Model, 0, 2);
        loop.BeginPass("a");
        Assert.False(loop.WouldConverge);
        loop.MarkClean();
        Assert.Null(loop.Next(true, false, "a"));                // an unchanged body on a clean pass is no stall
        loop.BeginPass("a");
        Assert.Equal(1, loop.CleanStreak);
        Assert.Equal(1, loop.Confirmation);
        loop.Record(["found one"]);                               // the confirming pass finds a gap: the streak resets
        Assert.Null(loop.Next(true, false, "b"));
        loop.BeginPass("b");
        Assert.Equal(0, loop.CleanStreak);
        Assert.Equal(0, loop.Confirmation);
        loop.MarkClean();
        Assert.Null(loop.Next(true, false, "b"));
        loop.BeginPass("b");
        Assert.True(loop.WouldConverge);
        Assert.Equal(2, loop.Confirmation);                       // counted across streaks: the next focus
        loop.MarkConverged();
        Assert.Equal(PlanGapStop.Converged, loop.Next(true, false, "b"));
    }

    [Fact]
    public void Loop_OneCleanPass_IsTheBehaviorBefore()
    {
        var loop = new PlanGapLoop(PlanReviewer.Model, 5, 1);
        loop.BeginPass("a");
        Assert.True(loop.WouldConverge);
        Assert.Equal(1, new PlanGapLoop(PlanReviewer.Model, 5).CleanPasses);
    }

    [Fact]
    public void Loop_AGapThenNoneInOnePass_StartsNoStreak_AndAPassNeverConfirmsItself()
    {
        // 2026-11-19: a pass that recorded a gap counts 0, not 1 (an audit pass under one clean pass ended on the pass that found something).
        var loop = new PlanGapLoop(PlanReviewer.Model, 0, 2);
        loop.BeginPass("a");
        loop.Record(["gap"]);
        Assert.Equal(0, loop.CleanCount);
        loop.MarkClean();
        Assert.Equal(0, loop.CleanCount);                        // a clean report after it in the same pass adds nothing
        Assert.False(loop.WouldConverge);
        Assert.Null(loop.Next(true, false, "b"));
        loop.BeginPass("b");
        Assert.Equal(0, loop.CleanStreak);
        Assert.False(loop.WouldConverge);
        loop.MarkClean();
        Assert.Null(loop.Next(true, false, "c"));
        loop.BeginPass("c");
        Assert.Equal(1, loop.CleanStreak);
        Assert.True(loop.WouldConverge);
    }

    [Fact]
    public void Loop_AGapPassWithAnUnchangedBody_StillStalls()
    {
        var loop = new PlanGapLoop(PlanReviewer.Model, 0, 2);
        loop.BeginPass("a");
        loop.Record(["gap"]);
        Assert.Equal(PlanGapStop.Stalled, loop.Next(true, false, "a"));
    }

    [Fact]
    public void Loop_AtTheLimit_ACleanPassIsUnconfirmed_AGapPassTheLimit()
    {
        var clean = new PlanGapLoop(PlanReviewer.Model, 2, 3);
        clean.BeginPass("a");
        clean.Record(["gap"]);
        Assert.Null(clean.Next(true, false, "b"));
        clean.BeginPass("b");
        clean.MarkClean();
        Assert.Equal(PlanGapStop.Unconfirmed, clean.Next(true, false, "b"));

        var gaps = new PlanGapLoop(PlanReviewer.Model, 1, 1);
        gaps.BeginPass("a");
        gaps.Record(["gap"]);
        Assert.Equal(PlanGapStop.Limit, gaps.Next(true, false, "b"));
    }

    [Theory]
    [InlineData(0, 0, 1, false)]   // clamped up
    [InlineData(0, 9, 5, false)]   // clamped down
    [InlineData(1, 2, 1, true)]    // a limit with no room lowers it
    [InlineData(2, 3, 2, true)]
    [InlineData(0, 2, 2, false)]   // no cap never lowers it
    [InlineData(5, 2, 2, false)]
    public void Loop_TheCleanCount_IsClamped_AndLoweredByAShortLimit(int limit, int clean, int expected, bool lowered)
    {
        var loop = new PlanGapLoop(PlanReviewer.Model, limit, clean);

        Assert.Equal(expected, loop.CleanPasses);
        Assert.Equal(lowered, loop.CleanLowered);
    }

    [Fact]
    public void Loop_Confirm_RaisesTheCountToTwo_ThenAShortLimitLowersIt_AndTheAdvisorTakesConfirmingPasses()
    {
        var raised = new PlanGapLoop(PlanReviewer.Confirm, 5, 1);
        Assert.Equal(2, raised.CleanPasses);
        Assert.False(raised.CleanLowered);
        var lowered = new PlanGapLoop(PlanReviewer.Confirm, 1, 1);
        Assert.Equal(1, lowered.CleanPasses);
        Assert.False(lowered.CleanLowered);                       // only confirm's raise undone: no notice

        raised.BeginPass("a");
        Assert.Equal(PlanReviewer.Model, raised.PassReviewer);
        raised.MarkClean();
        Assert.Null(raised.Next(true, false, "a"));
        raised.BeginPass("a");
        Assert.Equal(PlanReviewer.Advisor, raised.PassReviewer);
        raised.Record(["gap"]);
        Assert.Null(raised.Next(true, false, "b"));
        raised.BeginPass("b");
        Assert.Equal(PlanReviewer.Model, raised.PassReviewer);
        Assert.Equal(PlanReviewer.Any, new PlanGapLoop(PlanReviewer.Any, 5).PassReviewer);
    }

    [Fact]
    public void Loop_History_OnePerEndedPass_WithFocusAndCost()
    {
        var start = new DateTimeOffset(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
        var loop = new PlanGapLoop(PlanReviewer.Confirm, 0, 2);
        loop.BeginPass("a", new PlanPassMeter(start, 1_000, 0));
        loop.Record(["g1", "g2"], ["typo"]);
        Assert.Null(loop.Next(true, false, "b", new PlanPassMeter(start.AddSeconds(30), 6_000, 0)));
        loop.BeginPass("b", new PlanPassMeter(start.AddSeconds(30), 6_000, 0));
        loop.MarkClean(["steps"]);
        Assert.Null(loop.Next(true, false, "b", new PlanPassMeter(start.AddSeconds(90), 9_000, 0)));
        loop.BeginPass("b", new PlanPassMeter(start.AddSeconds(90), 9_000, 0), advisorsOffered: true);
        loop.MarkConverged(["risks"]);
        Assert.Equal(PlanGapStop.Converged, loop.Next(true, false, "b", new PlanPassMeter(start.AddSeconds(150), 12_000, 4_000)));
        Assert.Equal(PlanGapStop.Converged, loop.Next(true, false, "b"));   // judged again: recorded once

        Assert.Equal(
            [
                new PlanPassRecord(1, 2, 1, false, -1, false, TimeSpan.FromSeconds(30), 5_000, 0),
                new PlanPassRecord(2, 0, 0, true, -1, false, TimeSpan.FromSeconds(60), 3_000, 0),
                new PlanPassRecord(3, 0, 0, true, 0, true, TimeSpan.FromSeconds(60), 3_000, 4_000),
            ],
            loop.History);
        Assert.Equal(1, loop.MinorFixed);
        Assert.Equal(2, loop.Closed);
        Assert.Equal(["risks"], loop.PassChecked);
    }

    [Fact]
    public void Loop_TheFifthConfirmation_IsTheSizeFocus_AndTheSixthWrapsToTheFirst()
    {
        var loop = new PlanGapLoop(PlanReviewer.Model, 0, 5);
        loop.BeginPass("a");
        for (int i = 1; i <= 5; i++)
        {
            loop.MarkClean();
            if (i == 5)
            {
                loop.Record(["gap"]);
            }

            Assert.Null(loop.Next(true, false, "a" + i));
            loop.BeginPass("a" + i);
        }

        loop.MarkClean();
        Assert.Null(loop.Next(true, false, "x"));
        loop.BeginPass("x");
        Assert.Equal(5, loop.Confirmation);
        loop.MarkClean();
        loop.Next(true, false, "x");
        Assert.Equal(4, loop.History[^1].Focus);                  // the fifth confirmation: each step's size (later on 2026-10-18)
        Assert.Equal("size", PlanText.ConfirmFocusLabels[loop.History[^1].Focus]);
        loop.BeginPass("y");
        Assert.Equal(6, loop.Confirmation);
        loop.MarkClean();
        loop.Next(true, false, "y");
        Assert.Equal(0, loop.History[^1].Focus);                  // the sixth: focus 1 again
        Assert.Equal(-1, loop.History[0].Focus);
    }

    // ── The directive ───────────────────────────────────────────────────────

    [Fact]
    public void Directive_TheFirstBullet_NamesTheStreak_AndOneCleanPassIsAsBefore()
    {
        string one = PlanText.GapReviewLines(new PlanGapState(1, 5, PlanReviewer.Model), advisorsOffered: false);
        string two = PlanText.GapReviewLines(new PlanGapState(1, 5, PlanReviewer.Model, 0, 2), advisorsOffered: false);

        Assert.StartsWith("- A gap review is running (pass 1 of 5): present_plan's gaps lists what each revision closed; only a pass with no gaps returns the plan to the user.\n", one);
        Assert.StartsWith("- A gap review is running (pass 1 of 5): present_plan's gaps lists what each revision closed; only 2 passes in a row with no gaps return the plan to the user.\n", two);
        Assert.DoesNotContain("checks again", two);
        Assert.Contains("- Then call present_plan with the whole revised plan and gaps, one short line for each gap this pass closed, each starting with [high] (the plan would fail or build the wrong thing), [medium] (someone would have to guess a choice that matters, or stop to ask) or [low] (a short stop or a little rework, quickly sorted out: a step missing its Done when:, say); put a small fix that is not a gap (wording, formatting, a clarification nobody would stop over) in minor instead. If you find no gaps, call present_plan with the plan as it stands (or with only minor fixes), gaps empty, and checked: one short line for each part you checked. Call present_plan once a pass, with every gap the pass closed: a second call is refused, and the next pass reviews what you saved.", one);
    }

    [Fact]
    public void Directive_AConfirmingPass_HasItsBullet_WithThePassFocus()
    {
        string first = PlanText.GapReviewLines(new PlanGapState(2, 5, PlanReviewer.Model, 1, 2, 1), advisorsOffered: false);
        string second = PlanText.GapReviewLines(new PlanGapState(4, 5, PlanReviewer.Model, 1, 2, 2), advisorsOffered: false);

        Assert.Contains("- The last pass found no gaps; this pass checks again (clean pass 2 of 2). Review the plan as if seeing it for the first time, and look hardest at " + PlanText.ConfirmFocuses[0] + ", which an earlier pass may have skimmed; then the rest as usual. Report every gap you find; an empty gaps list is right only when you find none.\n", first);
        Assert.Contains(PlanText.ConfirmFocuses[1], second);
        Assert.DoesNotContain(PlanText.ConfirmFocuses[0], second);
    }

    private static readonly IReadOnlyList<AdvisorEntry> Advisors = [new("architect", "software architect")];

    [Fact]
    public void Directive_Confirm_ClosingPassIsTheModels_ConfirmingPassTheAdvisorsWithItsFocus()
    {
        string closing = PlanText.Directive("R", "p.md", 1, Advisors, new PlanGapState(1, 5, PlanReviewer.Confirm, 0, 2, 0, PlanReviewer.Model));
        string confirming = PlanText.Directive("R", "p.md", 1, Advisors, new PlanGapState(2, 5, PlanReviewer.Confirm, 1, 2, 1, PlanReviewer.Advisor));
        string none = PlanText.Directive("R", "p.md", 1, null, new PlanGapState(2, 5, PlanReviewer.Confirm, 1, 2, 1, PlanReviewer.Advisor));

        Assert.Contains("Review it yourself; do not consult advisors on this pass.", closing);
        Assert.DoesNotContain(PlanText.AdvisorsLine(Advisors), closing);
        Assert.Contains("- Ask at least one advisor with neon_advisor, the one whose role fits best, to find the gaps: put the plan's text and this pass's focus in the question, then close what they name.", confirming);
        Assert.Contains(PlanText.AdvisorsLine(Advisors), confirming);
        Assert.Contains("No advisors are offered: review it yourself.", none);
    }

    [Fact]
    public void Turn_AfterAClean_TheNextPassCarriesTheConfirmingBullet()
    {
        _session.Enter("R");
        var loop = _session.StartClosing(PlanReviewer.Model, 5, 2);
        loop.BeginPass("b");
        loop.MarkClean();
        Assert.Contains("A gap review is running (pass 1 of 5)", _session.Turn(_tool)!.Directive);
        Assert.Null(loop.Next(true, false, "b"));
        loop.BeginPass("b");

        Assert.Contains("this pass checks again (clean pass 2 of 2)", _session.Turn(_tool)!.Directive);
    }

    // ── Plans › Gap review › Ask user (Plan gap ask user from 2026-10-18 until 2026-12-05) ──

    [Fact]
    public void Directive_AskUserOff_AsksNothing_AndTheUsersCallsAreOpenQuestionsInTheRisks()
    {
        string off = PlanText.Directive("R", "p.md", 1, null, new PlanGapState(1, 5, PlanReviewer.Model, AskUser: false));
        string offWeb = PlanText.Directive("R", "p.md", 1, null, new PlanGapState(1, 5, PlanReviewer.Model, AskUser: false), [WebSearchTool.ToolName]);

        Assert.Equal("- Do not ask the user anything during this review: settle what research can, and fold the user's later messages into the plan.", PlanText.GapNoAskLine);
        Assert.Equal("A decision only the user can make, write into ## Risks as a plain bullet starting \"Open question (your call):\", never a checkbox; it is not a gap, so leave it out of gaps and list it in minor as \"open question: …\".", PlanText.GapOpenQuestionSentence);
        Assert.Equal("A choice only the user can make (a preference, a trade-off, the scope, anything no file or page can tell you) is theirs: ask them with ask_user, a few questions in one call, rather than picking for them, and close the gap with their answer; settle yourself what research can. " +
            "Ask too about any \"Open question (your call):\" bullet in ## Risks you have not asked about yet. " +
            "A question the user declines (the result says the questions were not answered) goes into ## Risks as such a bullet, never a checkbox, unless their note settles it, which you act on; it is not a gap, so leave it out of gaps, list it in minor as \"open question: …\", and do not ask it again. " +
            "A question they skip (answered \"(skipped)\") is yours to settle: close the gap with your own pick, write it into ## Risks as an \"Assumed (left to me): …\" bullet so they can still change it, and do not ask it again.", PlanText.GapAskSentence);
        Assert.Equal(" (one only the user can make is closed by asking them, or by your own pick, noted in ## Risks, when they skip it; one they declined, written into ## Risks as an open question unless their note settles it, is not a gap)", PlanText.GapAskException);
        Assert.Contains(PlanText.GapNoAskLine + "\n", off);
        Assert.Contains("- Research what you need with the read-only tools. " + PlanText.GapOpenQuestionSentence + "\n", off);
        Assert.Contains("a missing or out-of-order step, a choice left open (except an open question written into ## Risks as the user's call), a file", off);
        Assert.DoesNotContain("ask_user", off);
        Assert.DoesNotContain(PlanText.GapAskException, off);
        Assert.DoesNotContain("- Ask what you need to know", off);
        Assert.Contains("on the web for whatever the plan rests on from outside the working directory. " + PlanText.GapOpenQuestionSentence + "\n", offWeb);
        Assert.DoesNotContain("ask_user", offWeb);
    }

    [Fact]
    public void Directive_AskUserOn_AsksForTheUsersCalls_AndNoGapStateIsUnchanged()
    {
        string on = PlanText.Directive("R", "p.md", 1, null, new PlanGapState(1, 5, PlanReviewer.Model));
        string none = PlanText.Directive("R", "p.md", 1, null, null);

        Assert.Equal(on, PlanText.Directive("R", "p.md", 1, null, new PlanGapState(1, 5, PlanReviewer.Model, AskUser: true)));
        Assert.Contains("- Ask what you need to know, a few questions at a time (with ask_user when it is offered), and fold the user's answers and later messages into the plan.\n", on);
        Assert.Contains("- Research what you need with the read-only tools. " + PlanText.GapAskSentence + "\n", on);
        Assert.Contains("a missing or out-of-order step, a choice left open" + PlanText.GapAskException + ", a file", on);
        Assert.DoesNotContain("with ask_user when it is offered).\n", on);   // 2026-10-21: the old half sentence, gone from the research bullet
        Assert.DoesNotContain(PlanText.GapNoAskLine, on);
        Assert.DoesNotContain(PlanText.GapOpenQuestionException, on);
        Assert.Contains("- Ask what you need to know", none);
        Assert.DoesNotContain(PlanText.GapAskSentence, none);
        Assert.DoesNotContain(PlanText.GapNoAskLine, none);
    }

    [Fact]
    public void Tools_WithoutAsking_AddsTheEightAndKeepsTheSetsOwn()
    {
        var union = PlanTools.WithoutAsking(new HashSet<string>(StringComparer.Ordinal) { "web_fetch" });

        // The browser's reads since 2026-12-09: each may ask before the model sees a page the user opened.
        Assert.Equal(new[] { AskUserTool.ToolName, CameraCaptureTool.ToolName, ScreenCaptureTool.ToolName, "browser_read", "browser_screenshot", "browser_scroll", "browser_log", "browser_response", "web_fetch" }.Order(StringComparer.Ordinal), union.Order(StringComparer.Ordinal));
        Assert.Equal(8, PlanTools.WithoutAsking(new HashSet<string>()).Count);
        Assert.DoesNotContain(ScreenListTool.ToolName, PlanTools.AskingTools);
        Assert.All(PlanTools.AskingTools, t => Assert.True(PlanTools.Allowed(t)));   // each is a plan-mode read: only a review may drop it
    }

    [Fact]
    public void Session_Reviewing_OnlyOnceAPassBegins_AndTurnCarriesTheSetting()
    {
        _session.Enter("R");
        Assert.False(_session.Reviewing);
        var loop = _session.StartClosing(PlanReviewer.Model, 5, 2);
        Assert.False(_session.Reviewing);   // pending: the turn whose pane chose Close gaps… keeps asking
        Assert.DoesNotContain(PlanText.GapNoAskLine, _session.Turn(_tool, gapAsks: false)!.Directive);
        loop.BeginPass("b");

        Assert.True(_session.Reviewing);
        Assert.Contains(PlanText.GapNoAskLine, _session.Turn(_tool, gapAsks: false)!.Directive);
        Assert.DoesNotContain(PlanText.GapNoAskLine, _session.Turn(_tool)!.Directive);
        _session.StopClosing();
        Assert.False(_session.Reviewing);
    }

    // ── present_plan ────────────────────────────────────────────────────────

    [Fact]
    public async Task Tool_PassOneClean_NoPane_ThePassTwoClean_ConvergesConfirmed()
    {
        var loop = await PassOneAsync();

        object? first = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 1, 1, 2, bodyChars: BodyChars(Plan)), first);
        Assert.Equal("No gaps found in this pass of .neon/plans/guide.md (revision 1), 1 of 2 clean passes in a row. Reply with one short line and call no more tools; the next review pass starts by itself."
            + " " + PlanText.SizeSentence(BodyChars(Plan)), first);
        Assert.Empty(_presented);
        Assert.True(loop.PassClean);
        Assert.Equal(Checked, loop.PassChecked);
        NextPass(loop);

        object? second = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.RefineResult(_session.Path!, null), second);
        Assert.Equal(PlanText.ConvergedNote(2, 0, 2), Assert.Single(_presented).Note);
        Assert.EndsWith(", confirmed by 2 clean passes", Assert.Single(_presented).Note);
        Assert.Null(_session.Closing);
        Assert.Same(loop, _session.TakeFinished(out string? path));
        Assert.Equal(_session.Path, path);
    }

    [Fact]
    public async Task Tool_TwoCleanReportsInOnePass_NeverConverge()
    {
        var loop = await PassOneAsync();

        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));
        object? again = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        // Since 2026-11-17 (one revision a pass) the second report is refused outright: the baseline's version-flag-1 sent four in one pass.
        Assert.Equal(PlanText.PassAlreadySavedResult(_session.Path!, 1), again);
        Assert.Equal(1, loop.Presented);
        Assert.False(loop.Converged);
        Assert.Empty(_presented);
    }

    [Fact]
    public async Task Tool_ASecondGapCallInOnePass_IsRefused_TheFirstRevisionAndItsGapsStand()
    {
        // 2026-11-17, one revision a pass: the severity bench's csv-import-1 saved four gap revisions in one pass past "call no more tools".
        var loop = await PassOneAsync();

        object? first = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "[high] No test step" }));
        object? second = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised + "- [ ] Ship it\n  Done when: it ships\n", new[] { "[low] No ship step" }));

        Assert.StartsWith("Revision 2 of .neon/plans/guide.md is saved with 1 gap closed.", Assert.IsType<string>(first));
        Assert.Equal(PlanText.PassAlreadySavedResult(".neon/plans/guide.md", 2), second);
        Assert.Equal(["[high] No test step"], loop.PassGaps);
        Assert.Equal(1, loop.Presented);
        Assert.Equal(2, _session.Revision);
        Assert.DoesNotContain("Ship it", FileText());
        Assert.Equal("Error: this pass already saved revision 2 of .neon/plans/guide.md; nothing was saved or counted. Reply with one short line and call no more tools; "
            + "the next review pass reviews that revision and closes what is left.", second);
    }

    [Fact]
    public async Task Tool_ACleanCallAfterAGapCall_IsRefused_SoThePassNeverStartsAStreak()
    {
        // The csv-import-1 shape: gaps, then a clean report in the same pass, which the loop would have counted clean 1 of 2.
        var loop = await PassOneAsync();

        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "[medium] No test step" }));
        object? clean = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.PassAlreadySavedResult(".neon/plans/guide.md", 2), clean);
        Assert.False(loop.PassClean);
        NextPass(loop);
        Assert.Equal(0, loop.CleanStreak);
    }

    [Fact]
    public async Task Tool_ARefusedFirstCall_ThenAGoodOne_Saves_AndTheNextPassTakesACallAgain()
    {
        var loop = await PassOneAsync();

        // Refused before anything is saved: no title. A second-save refusal would be wrong here; the retry is the pass's one revision.
        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("", Revised, new[] { "[low] No test step" }));
        object? good = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "[low] No test step" }));

        Assert.Equal(PlanText.TitleRequired, refused);
        Assert.StartsWith("Revision 2 of", Assert.IsType<string>(good));
        Assert.Equal(1, loop.Presented);
        NextPass(loop);
        Assert.Equal(0, loop.Presented);

        object? next = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), Checked));

        Assert.StartsWith("No gaps found in this pass of .neon/plans/guide.md (revision 2)", Assert.IsType<string>(next));
        Assert.Equal(1, loop.Presented);
    }

    [Fact]
    public async Task Tool_ASecondCallMissingItsTitle_IsRefusedAsASecondSave_NotForItsTitle()
    {
        // The check comes before the arguments are read, so the model isn't sent back to fix a call that would be refused anyway.
        await PassOneAsync();
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "[low] No test step" }));

        object? second = await _tool.InvokeAsync(PlanGapLoopTests.Args("", "", new[] { "x" }));

        Assert.Equal(PlanText.PassAlreadySavedResult(".neon/plans/guide.md", 2), second);
    }

    [Fact]
    public async Task Tool_NoGapsWithoutChecked_IsRefused_NothingSavedOrCounted()
    {
        var loop = await PassOneAsync();

        object? missing = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>()));
        object? empty = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), new[] { "  " }));
        object? bad = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), JsonDocument.Parse("[1]").RootElement));
        object? badMinor = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "gap" }, null, JsonDocument.Parse("{}").RootElement));

        Assert.Equal(PlanText.CheckedRequiredResult, missing);
        Assert.Equal(PlanText.CheckedRequiredResult, empty);
        Assert.Equal(PlanText.CheckedInvalidResult("[1]"), bad);
        Assert.Equal(PlanText.MinorInvalidResult("{}"), badMinor);
        Assert.Equal(0, loop.Presented);
        Assert.Equal(1, _session.Revision);
        Assert.DoesNotContain("Test it", FileText());
    }

    [Fact]
    public async Task Tool_WithGaps_CheckedIsIgnored_AndMinorCountsApart()
    {
        var loop = await PassOneAsync();

        object? result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "Add a test step" }, new[] { "ignored" }, new[] { "fix a typo", "reword the title" }));

        Assert.Equal(PlanText.GapPassResult(_session.Path!, 2, 1, 2, bodyChars: BodyChars(Revised)), result);
        Assert.Equal("Revision 2 of .neon/plans/guide.md is saved with 1 gap closed and 2 minor fixes. Reply with one short line and call no more tools; the next review pass starts by itself."
            + " " + PlanText.SizeSentence(BodyChars(Revised)), result);
        Assert.Equal(1, loop.Closed);
        Assert.Equal(2, loop.MinorFixed);
        Assert.Empty(loop.PassChecked);
        Assert.Equal(["fix a typo", "reword the title"], loop.PassMinor);
    }

    // ── A plan's shape (2026-10-21 for steps no loop can read; every structural problem since 2026-10-22, the user's call) ──

    private const string HeadingPlan = "# Guide\n\n## Steps\n\n" + PlanFitTests.HeadingSteps + "\n";

    /// <summary>HeadingPlan's steps as task lines: a clean pass in box forms over them loses no step (2026-11-17, PlanLoss).</summary>
    private const string HeadingPlanAsTasks = "# Guide\n\n## Steps\n- [ ] Step 1 — Rewrite `hello_world.py`\n  Done when: it runs\n- [ ] Step 2 — Check it\n  Done when: it exits 0\n";

    [Theory]
    [InlineData(HeadingPlan, "- [ ] Step 2 — Check it", HeadingPlanAsTasks)]
    [InlineData("# Guide\n\n## Steps\n\n[ ] Write it\n  Done when: it runs\n", "- [ ] Write it", Plan)]
    public async Task Tool_ACleanPassOnBoxForms_IsSavedAsTaskLines_AndCounts(string markdown, string written, string first)
    {
        var loop = await PassOneAsync(plan: first);

        object? result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", markdown, Array.Empty<string>(), Checked));

        Assert.StartsWith("No gaps found in this pass", (string)result!, StringComparison.Ordinal);
        Assert.Contains(written, FileText(), StringComparison.Ordinal);
        Assert.True(loop.PassClean);
        Assert.Equal(2, _session.Revision);
    }

    [Fact]
    public async Task Tool_ACleanPassThatDropsAStep_IsRefused_AndAGapRevisionThatDoesIsSaved_TheModelNotTold()
    {
        // 2026-11-17, the gap-audit-reliability plan (PlanLoss): a clean report may not remove unfinished content; a gap revision may.
        // 2026-11-19: the gap revision's result no longer names the loss (every one in the benches was a rewritten step); only the log does.
        var loop = await PassOneAsync(plan: Revised);
        var loss = PlanLoss.Compare(PlanDocument.Body(FileText()), PlanDocument.SavedBody("Guide", Plan));
        Assert.Equal(["Test it"], loss.Steps);

        object? clean = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));
        Assert.Equal(PlanText.LossCleanResult(loss), clean);
        Assert.StartsWith("Error: this pass found no gaps but removed the unfinished step \"Test it\"", (string)clean!, StringComparison.Ordinal);
        Assert.Equal(0, loop.Presented);
        Assert.Equal(1, _session.Revision);

        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { lock (lines) { lines.Add(e.Message); } };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        object? gap;
        try
        {
            gap = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, new[] { "Test it was the same as Write it" }));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.DoesNotContain("removed", (string)gap!, StringComparison.Ordinal);
        lock (lines)
        {
            Assert.Contains(PlanText.LossLogLine(loop.Pass, loss, refused: false), lines);
        }
        Assert.Equal(1, loop.Presented);
        Assert.Equal(2, _session.Revision);
    }

    [Theory]
    [InlineData("# Guide\n\n## Steps\n\n### [ ] Build it\n\n- [ ] Write it\n  Done when: it runs\n", "1 step has no indented Done when line")]
    [InlineData("# Guide\n\n## Steps\n- [ ] Write it\n", "1 step has no indented Done when line")]
    [InlineData("# Guide\n\n## Steps\n- [ ] Write it\n  Done when: it runs\n\n## Phase 2\n- [ ] Test it\n  Done when: it passes\n", "1 step is outside ## Steps")]
    public async Task Tool_ACleanPassOnAStructuralProblem_IsRefused_NothingSavedOrCounted(string markdown, string problem)
    {
        var loop = await PassOneAsync();

        object? result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", markdown, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.ShapeCleanResult([problem]), result);
        Assert.Equal(0, loop.Presented);
        Assert.Equal(0, loop.CleanStreak);
        Assert.False(loop.PassClean);
        Assert.Equal(1, _session.Revision);
        Assert.Empty(_presented);
    }

    [Fact]
    public async Task Tool_ACleanPassOnNoSteps_IsRefused()
    {
        await PassOneAsync();

        object? result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", "# Guide\n\n## Goal\n\nSay hello.\n", Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.ShapeCleanResult([RalphText.FitNoSteps]), result);
        Assert.Equal(1, _session.Revision);
    }

    [Fact]
    public async Task Tool_AGapPass_SaysTheStructuralProblemsAsGaps_ThenTheFixedPlanCounts()
    {
        var loop = await PassOneAsync();

        const string Unchecked = "# Guide\n\n## Steps\n\n- [ ] Rewrite it\n- [ ] Check it\n";
        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Unchecked, new[] { "Split the steps" }));   // 2026-11-18: sent back once a pass

        Assert.Equal(PlanText.ShapeGapResult([RalphText.FitNoDoneWhen(2)]), refused);
        Assert.Equal(1, _session.Revision);
        object? gap = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Unchecked, new[] { "Split the steps" }));   // the next call is taken as it is

        Assert.Equal(2, _session.Revision);
        Assert.EndsWith("The app measured: " + RalphText.FitNoDoneWhen(2) + ". Each is a gap; close it in the next pass: no pass is clean while one stands.", (string)gap!);
        NextPass(loop);

        const string Fixed = "# Guide\n\n## Steps\n\n- [ ] Rewrite it\n  Done when: python hello_world.py runs\n- [ ] Check it\n  Done when: python hello_world.py --test exits 0\n";
        object? clean = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Fixed, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 3, 1, 2, bodyChars: BodyChars(Fixed)), clean);
        Assert.True(loop.PassClean);
    }

    [Fact]
    public async Task Tool_TheLength_IsSaid_AsNoGap()
    {
        // 2026-10-22, the user's call after a review: a plan past what a Ralph pass sends whole (the model's window) is said, and a clean pass counts.
        var tool = new PresentPlanTool(_session, _files, _time, (plan, _) => Task.FromResult(_verdict), () => 5, () => 2, inlineLimit: () => 40);
        _session.Enter("Add a guide");
        await tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan));
        var loop = _session.StartClosing(PlanReviewer.Model, 5, 2);
        loop.BeginPass(PlanDocument.Body(FileText()));

        object? clean = await tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        int chars = BodyChars(Plan);
        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 1, 1, 2, bodyChars: chars, tooLong: RalphText.FitTooLong(chars, 40)), clean);
        Assert.EndsWith(" Also, the plan is " + chars + " characters; a pass sends it whole only up to 40: a shorter plan suits a Ralph loop better, but this alone is not a gap.", (string)clean!);
        Assert.True(loop.PassClean);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tool_CloseGaps_StartsAReview_ThatPicksByChange_AsTheSettingSays(bool byChange)
    {
        // 2026-11-18, Phase 3 item 3: the review the pane's Close gaps… starts reads Confirm focus by change through the tool.
        _verdict = new PlanVerdict(PlanChoice.CloseGaps, Reviewer: PlanReviewer.Model);
        var tool = new PresentPlanTool(_session, _files, _time, (plan, _) => Task.FromResult(_verdict), () => 5, () => 2, focusByChange: () => byChange);
        _session.Enter("Add a guide");

        await tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan));

        Assert.Equal(byChange, _session.Closing!.PicksByChange);
    }

    [Fact]
    public async Task Tool_OnlyMinorFixes_IsClean_SavesItsRevision_AndTheStreakBuilds()
    {
        var loop = await PassOneAsync();

        object? result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), Checked, new[] { "reword" }));

        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 2, 1, 2, 1, bodyChars: BodyChars(Revised)), result);
        Assert.Contains("(revision 2) with 1 minor fix, 1 of 2", (string)result!);
        Assert.Equal(2, _session.Revision);
        Assert.True(loop.PassClean);
        Assert.Equal(0, loop.Closed);
        NextPass(loop);
        Assert.Equal(1, loop.CleanStreak);
    }

    [Fact]
    public async Task Tool_OneCleanPass_StillConvergesAtOnce_ButMustSayWhatItChecked()
    {
        await PassOneAsync(clean: 1);

        Assert.Equal(PlanText.CheckedRequiredResult, await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>())));
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.ConvergedNote(1, 0), Assert.Single(_presented).Note);
    }

    [Fact]
    public async Task Tool_CloseGapsOnTheConvergedPane_KeepsTheFinishedReview_AndStartsAnother()
    {
        var first = await PassOneAsync(clean: 1);
        _verdict = new PlanVerdict(PlanChoice.CloseGaps, Reviewer: PlanReviewer.Model);

        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        Assert.NotSame(first, _session.Closing);
        Assert.True(_session.Closing!.Pending);
        Assert.Equal(2, _session.Closing.CleanPasses);
        Assert.Same(first, _session.TakeFinished(out _));
        Assert.Null(_session.TakeFinished(out _));
    }

    [Fact]
    public async Task Session_FinishedSurvivesExit_ButNotRestoreOrForget()
    {
        await PassOneAsync(clean: 1);
        _verdict = new PlanVerdict(PlanChoice.Cancel);
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan, Array.Empty<string>(), Checked));

        Assert.False(_session.Active);
        Assert.NotNull(_session.Finished);
        _session.ForgetFinished();
        Assert.Null(_session.Finished);

        var other = new PlanSession();
        other.Enter("x");
        other.StartClosing(PlanReviewer.Model, 5).BeginPass("b");
        other.Closing!.MarkConverged(["x"]);
        other.FinishClosing();
        other.Restore(null);
        Assert.Null(other.Finished);
    }

    // ── The words ───────────────────────────────────────────────────────────

    [Fact]
    public void Words_TheCleanPassSentences_ArePinned()
    {
        Assert.Equal("Gap review pass 3 of 5 for the plan in p.md (reviewer: model): the last pass found no gaps; review it again, close any you find, then call present_plan.", PlanText.GapPassMessage("p.md", 3, 5, PlanReviewer.Model, cleanSoFar: 1));
        Assert.Equal(PlanText.Glyph + " Gap review pass 2 of 5: no gaps found (1 of 2 clean passes); checking again.", PlanText.CleanPassNotice(2, 5, 1, 2));
        Assert.Equal(PlanText.Glyph + " Gap review pass 2 of 5: no gaps found (1 of 2 clean passes), 2 minor fixes; checking again.", PlanText.CleanPassNotice(2, 5, 1, 2, 2));
        Assert.Equal(PlanText.Glyph + " The pass limit (1) is below Plans › Gap review › Clean streak (2): this review finishes on 1 clean pass.", PlanText.CleanLoweredNotice(1, 2));
        Assert.Equal(PlanText.Glyph + " The pass limit (2) is below Plans › Gap review › Clean streak (3): this review finishes on 2 clean passes in a row.", PlanText.CleanLoweredNotice(2, 3));
        Assert.Equal("no gaps in the last pass, but the limit came after 1 of 2 clean passes", PlanText.StoppedNote(PlanGapStop.Unconfirmed, 5, 0, 1, 2));
        Assert.Equal(PlanText.Glyph + " Gap review stopped at its limit after 5 passes, 3 gaps closed: the last pass found no gaps, but there was no pass left to check it again.", PlanText.GapStopNotice(PlanGapStop.Unconfirmed, 5, 3));
        Assert.Equal("no gaps left after 3 passes, 1 gap closed, confirmed by 2 clean passes", PlanText.ConvergedNote(3, 1, 2));
        Assert.Equal(PlanText.Glyph + " Gap review done: no gaps left in p.md after 3 passes, 1 gap closed, confirmed by 2 clean passes.", PlanText.ConvergedNotice("p.md", 3, 1, 2));
        Assert.Equal(PlanText.Glyph + " Gap review done: no gaps left in p.md after 1 pass, 0 gaps closed.", PlanText.ConvergedNotice("p.md", 1, 0));
        Assert.Equal("Error: with gaps empty, checked is required: one short line for each part of the plan you checked this pass. Call present_plan again with it.", PlanText.CheckedRequiredResult);
        Assert.Equal("plan gaps: pass 2 clean (1 of 2): checked: steps | risks; minor: typo", PlanText.CleanPassLogLine(2, 1, 2, ["steps", "risks"], ["typo"]));
        Assert.Equal("plan gaps: pass 1, revision 2, 2 gaps closed, 1 minor fix: a | b; minor: c", PlanText.PassLogLine(1, 2, ["a", "b"], advisorAsked: false, ["c"]));
        Assert.Equal(5, PlanText.ConfirmFocuses.Count);
        Assert.Equal(["order", "verification", "risks", "assumptions", "size"], PlanText.ConfirmFocusLabels);
        Assert.Equal("each step's size: whether a fresh session reading only this plan could do it and check it in one sitting, and whether the plan reads short, with no history of its review", PlanText.ConfirmFocuses[4]);
        Assert.Equal("confirm", PlanText.ReviewerWord(PlanReviewer.Confirm));
        Assert.Equal(PlanReviewer.Confirm, PlanText.ParseReviewer("CONFIRM"));
        Assert.Equal("Close gaps (model, advisor confirms)", PlanText.ReviewerRows[3]);
    }

    [Fact]
    public void Words_TheNoticeLines_CapCheckedAndMinorAtTen()
    {
        var lines = PlanText.CleanPassNoticeLines(2, 5, 1, 2, [.. Enumerable.Range(1, 8).Select(i => "part " + i)], ["typo", "wording", "title"]);

        Assert.Equal(PlanText.CleanPassNotice(2, 5, 1, 2, 3), lines[0]);
        Assert.Equal("  · checked: part 1", lines[1]);
        Assert.Equal("  · minor: typo", lines[9]);
        Assert.Equal("  … and 1 more", lines[^1]);
        Assert.Equal(PlanText.PassNoticeGaps + 2, lines.Count);
        Assert.Equal(["  · gap", "  · minor: typo"], PlanText.PassNoticeLines(1, 5, 2, ["gap"], ["typo"]).Skip(1));
        Assert.Equal(PlanText.Glyph + " Gap review pass 1 of 5: revision 2 saved, 1 gap closed, 1 minor fix.", PlanText.PassNoticeLines(1, 5, 2, ["gap"], ["typo"])[0]);
    }

    [Fact]
    public void Words_TheSummary_ForEachEnding()
    {
        var at = TimeSpan.FromSeconds(112);
        IReadOnlyList<PlanPassRecord> history =
        [
            new(1, 4, 1, false, -1, false, at, 41_200, 0),
            new(2, 1, 0, false, -1, false, at, 41_200, 0),
            new(3, 0, 0, true, -1, false, at, 41_200, 0),
            new(4, 2, 0, false, 1, false, at, 41_200, 12_000),
            new(5, 0, 0, true, 0, true, at, 41_200, 0),
        ];

        Assert.Equal(
            [
                // The advisors' tokens in the total too, as each pass's line counts them (2026-10-20, a review).
                PlanText.Glyph + " Gap review, 5 passes, 9m 20s, 206.0k tokens (12.0k advisor):",
                "  pass 1: 4 gaps, 1 minor fix · 1m 52s · 41.2k tokens",
                "  pass 2: 1 gap · 1m 52s · 41.2k tokens",
                "  pass 3: clean · 1m 52s · 41.2k tokens",
                "  pass 4: 2 gaps (verification) · 1m 52s · 41.2k tokens (12.0k advisor)",
                "  pass 5: clean (order, advisor), confirmed · 1m 52s · 41.2k tokens",
            ],
            PlanText.ReviewSummaryLines(history, PlanGapStop.Converged, 2));
        Assert.Equal(
            [PlanText.Glyph + " Gap review, 1 pass:", "  pass 1: clean, no gaps left"],
            PlanText.ReviewSummaryLines([new PlanPassRecord(1, 0, 0, true, -1)], PlanGapStop.Converged, 1));
        Assert.EndsWith("pass 1: clean, cut short", PlanText.ReviewSummaryLines([new PlanPassRecord(1, 0, 0, true, -1)], PlanGapStop.Unconfirmed, 2)[^1]);
        Assert.EndsWith("pass 1: nothing presented, stopped", PlanText.ReviewSummaryLines([new PlanPassRecord(1, 0, 0, false, -1)], PlanGapStop.Stopped)[^1]);
        Assert.Equal(PlanText.Glyph + " Gap review, 1 pass, 4.0s:", PlanText.ReviewSummaryLines([new PlanPassRecord(1, 1, 0, false, -1, false, TimeSpan.FromSeconds(4), 0, 0)], PlanGapStop.Limit)[0]);   // no tokens reported: left out
        Assert.Empty(PlanText.ReviewSummaryLines([], PlanGapStop.Stopped));
        // The fifth focus (later on 2026-10-18): each step's size.
        Assert.EndsWith("pass 6: clean (size), stopped", PlanText.ReviewSummaryLines([new PlanPassRecord(6, 0, 0, true, 4)], PlanGapStop.Stopped)[^1]);
    }

    [Fact]
    public void Directive_TheFifthConfirmingPass_LooksHardestAtTheSize()
    {
        string fifth = PlanText.GapReviewLines(new PlanGapState(6, 9, PlanReviewer.Model, 1, 2, 5), advisorsOffered: false);
        string sixth = PlanText.GapReviewLines(new PlanGapState(7, 9, PlanReviewer.Model, 1, 2, 6), advisorsOffered: false);

        Assert.Contains("look hardest at " + PlanText.ConfirmFocuses[4] + ", which", fifth);
        Assert.Contains("look hardest at " + PlanText.ConfirmFocuses[0] + ", which", sixth);
    }

    // ── The review line ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(PlanGapStop.Converged, 2, "5 passes, 7 gaps closed, confirmed by 2 clean passes (body 3f9a1c07)", true, 2)]
    [InlineData(PlanGapStop.Converged, 1, "5 passes, 7 gaps closed, no gaps left after 1 clean pass (body 3f9a1c07)", true, 1)]
    [InlineData(PlanGapStop.Unconfirmed, 2, "5 passes, 7 gaps closed, cut short at the limit (body 3f9a1c07)", false, 1)]
    [InlineData(PlanGapStop.Limit, 2, "5 passes, 7 gaps closed, stopped at the limit with gaps left (body 3f9a1c07)", false, 1)]
    [InlineData(PlanGapStop.Stalled, 2, "5 passes, 7 gaps closed, stalled (body 3f9a1c07)", false, 1)]
    public void ReviewLine_EachOutcome_AndReadBack(PlanGapStop outcome, int clean, string line, bool converged, int cleanRead)
    {
        Assert.Equal(line, PlanText.ReviewLine(5, 7, outcome, clean, "3f9a1c07"));
        var back = PlanReview.TryParse(line)!;
        Assert.Equal(new PlanReview(5, 7, converged, cleanRead, "3f9a1c07"), back);
    }

    [Theory]
    [InlineData("")]
    [InlineData("five passes, confirmed (body 3f9a1c07)")]
    [InlineData("5 passes, 7 gaps closed, confirmed by 2 clean passes (body XYZ)")]
    public void ReviewLine_AGarbledLine_IsNoReview(string line) => Assert.Null(PlanReview.TryParse(line));

    [Fact]
    public void Fingerprint_TicksAside_CrlfAside_AWordChanged()
    {
        const string body = "# Guide\n\n- [ ] Write it\n1. [ ] Test it\n```\n- [x] in code\n```";

        Assert.Matches("^[0-9a-f]{8}$", PlanDocument.Fingerprint(body));
        Assert.Equal(PlanDocument.Fingerprint(body), PlanDocument.Fingerprint(body.Replace("- [ ] Write", "- [x] Write", StringComparison.Ordinal).Replace("1. [ ]", "1. [X]", StringComparison.Ordinal)));
        Assert.Equal(PlanDocument.Fingerprint(body), PlanDocument.Fingerprint(body.Replace("\n", "\r\n", StringComparison.Ordinal) + "\n\n"));
        Assert.NotEqual(PlanDocument.Fingerprint(body), PlanDocument.Fingerprint(body.Replace("Write", "Draft", StringComparison.Ordinal)));
        Assert.NotEqual(PlanDocument.Fingerprint(body), PlanDocument.Fingerprint(body.Replace("- [x] in code", "- [ ] in code", StringComparison.Ordinal)));   // a fence's lines are not task lines
    }

    [Fact]
    public void Header_TheReviewLine_WrittenOnlyWhenSet_AndReadBack()
    {
        var now = new DateTimeOffset(2026, 10, 17, 14, 2, 0, TimeSpan.Zero);
        var header = new PlanHeader(PlanStatus.Draft, 2, now, now, "R", 1, 3);

        Assert.DoesNotContain("review:", PlanDocument.HeaderText(header));
        string text = PlanDocument.HeaderText(header with { Review = "1 pass, 0 gaps closed, stalled (body 00000000)" });
        Assert.EndsWith("progress: 1/3\nreview: 1 pass, 0 gaps closed, stalled (body 00000000)\n---\n", text);
        Assert.Equal("1 pass, 0 gaps closed, stalled (body 00000000)", PlanDocument.TryParse(text + "\n# Body\n")!.Review);
        Assert.Null(PlanDocument.TryParse("---\nstatus: draft\nreview:\nwhatever: x\n---\n")!.Review);
    }

    [Fact]
    public async Task MarkReview_KeepsBodyAndStatus_ApprovalKeepsIt_ANewRevisionDropsIt_AndListMarksIt()
    {
        _session.Enter("Add a guide");
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan));
        string path = _session.Path!;
        string body = PlanDocument.Body(FileText());
        string review = PlanText.ReviewLine(2, 1, PlanGapStop.Converged, 2, PlanDocument.Fingerprint(body));

        Assert.Null(PlanFiles.MarkReview(_files, path, review, _time.GetLocalNow(), "Add a guide"));
        Assert.Equal(body, PlanDocument.Body(FileText()));
        Assert.Equal(review, PlanDocument.TryParse(FileText())!.Review);
        Assert.Equal(PlanReviewMark.Confirmed, Assert.Single(PlanFiles.List(_files)).Review);
        Assert.Null(PlanFiles.MarkFile(_files, path, PlanStatus.Approved, _time.GetLocalNow(), "Add a guide"));
        Assert.Equal(review, PlanDocument.TryParse(FileText())!.Review);

        // Ticking a box is no edit; changing a word is.
        File.WriteAllText(Path.Combine(_dir, path.Replace('/', Path.DirectorySeparatorChar)), FileText().Replace("- [ ] Write it", "- [x] Write it", StringComparison.Ordinal));
        Assert.Equal(PlanReviewMark.Confirmed, Assert.Single(PlanFiles.List(_files)).Review);
        Assert.Contains("(approved · confirmed · 1/1", PlanText.ListLine(Assert.Single(PlanFiles.List(_files))));
        Assert.StartsWith("approved · confirmed · 1/1 · Guide", PlanText.CompletionNote(Assert.Single(PlanFiles.List(_files))));
        File.WriteAllText(Path.Combine(_dir, path.Replace('/', Path.DirectorySeparatorChar)), FileText().Replace("Write it", "Draft it", StringComparison.Ordinal));
        Assert.Equal(PlanReviewMark.EditedSince, Assert.Single(PlanFiles.List(_files)).Review);
        Assert.Contains("edited since review", PlanText.ListLine(Assert.Single(PlanFiles.List(_files))));

        // A single clean pass is reviewed; a cut-short line marks nothing; a new revision drops the line.
        PlanFiles.MarkReview(_files, path, PlanText.ReviewLine(1, 0, PlanGapStop.Converged, 1, PlanDocument.Fingerprint(PlanDocument.Body(FileText()))), _time.GetLocalNow(), "R");
        Assert.Equal(PlanReviewMark.Reviewed, Assert.Single(PlanFiles.List(_files)).Review);
        PlanFiles.MarkReview(_files, path, PlanText.ReviewLine(5, 9, PlanGapStop.Unconfirmed, 2, PlanDocument.Fingerprint(PlanDocument.Body(FileText()))), _time.GetLocalNow(), "R");
        Assert.Equal(PlanReviewMark.None, Assert.Single(PlanFiles.List(_files)).Review);
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised));
        Assert.Null(PlanDocument.TryParse(FileText())!.Review);
    }

    // ── /plan chat's state ──────────────────────────────────────────────────

    [Fact]
    public void Session_EnterChat_Talking_NoteMessage_Settle_AndTheStoredRow()
    {
        _session.EnterChat();
        Assert.True(_session.Active);
        Assert.True(_session.Talking);
        Assert.Equal("", _session.Requirement);
        Assert.False(_session.NoteMessage("   "));                // a picture-only message leaves it for the next
        Assert.True(_session.NoteMessage("  Let's talk about a guide  "));
        Assert.False(_session.NoteMessage("something else"));
        Assert.Equal("Let's talk about a guide", _session.Requirement);
        Assert.True(_session.RequirementIsOpening);

        var back = new PlanSession();
        back.Restore(_session.ToStored());
        Assert.True(back.Talking);
        Assert.True(back.RequirementIsOpening);
        Assert.Equal("Let's talk about a guide", back.Requirement);

        var empty = new PlanSession();
        var fresh = new PlanSession();
        fresh.EnterChat();
        empty.Restore(fresh.ToStored());
        Assert.True(empty.Active);                                // talking with nothing said yet survives a restore too

        _session.Presented("p.md", "Contributing guide", 1, _time.GetLocalNow());
        Assert.False(_session.Talking);
        Assert.False(_session.RequirementIsOpening);
        Assert.Equal("Contributing guide", _session.Requirement);
        _session.Presented("p.md", "A new title", 2, _time.GetLocalNow());
        Assert.Equal("Contributing guide", _session.Requirement);   // later revisions keep it
        _session.ResumeTalking();
        Assert.True(_session.Talking);
        _session.StartClosing(PlanReviewer.Model, 5);
        Assert.False(_session.Talking);
        _session.Exit();
        Assert.False(_session.Talking);
        Assert.False(new StoredPlan().Talking);                   // an older row reads false
    }

    [Fact]
    public void Directive_Talking_TheOpenings_AndTheTalkingBullet_DefaultAsBefore()
    {
        string before = PlanText.Directive("R", null, 0, null, null, null, new PlanTalk(true, false));
        string opening = PlanText.Directive("let's talk", null, 0, null, null, null, new PlanTalk(true, true));
        string settled = PlanText.Directive("Guide", "p.md", 1, null, null, null, default);

        Assert.StartsWith("PLAN MODE is on. The user wants to talk a plan through before anything is done; they haven't said what it is for yet.\n", PlanText.Directive("", null, 0, null, null, null, new PlanTalk(true, false)));
        Assert.StartsWith("PLAN MODE is on. The user wants to talk a plan through before anything is done. The conversation began with: \"let's talk\"\n", opening);
        Assert.DoesNotContain("Their requirement", opening);
        Assert.Contains(PlanText.TalkingLine + "\n", opening);
        Assert.DoesNotContain("When no open question is left", opening);
        Assert.Contains("Their requirement: \"R\"", before);
        Assert.Equal(PlanText.Directive("Guide", "p.md", 1, null, null, null), settled);
        Assert.Contains("When no open question is left, call present_plan", settled);
    }

    [Fact]
    public void Words_ChatAndReady_ArePinned()
    {
        Assert.Equal("I'm ready: present the plan now with present_plan.", PlanText.ReadyMessage);
        Assert.Equal("Say what the plan is for first: your first message becomes its requirement", PlanText.ReadyTooSoonError);
        Assert.Equal(PlanText.Glyph + " I ❤️ it when a plan comes together.", PlanText.ComesTogetherNotice);
        Assert.Equal("Usage: /plan <what you want done>, or /plan chat to talk it through first — the model plans it with you and nothing is changed until you approve", PlanText.UsageError);
    }

    // ── The heart's space on a Mac ──────────────────────────────────────────

    [Fact]
    public void TextCells_TheHeartGetsItsSpace_OnlyWhereItIsDrawnOneCell()
    {
        Assert.Equal(PlanText.Glyph + " I ❤️  it when a plan comes together.", TextCells.SpaceSelectorSequences(PlanText.ComesTogetherNotice, narrow: true));
        Assert.Equal(PlanText.ComesTogetherNotice, TextCells.SpaceSelectorSequences(PlanText.ComesTogetherNotice, narrow: false));
        Assert.True(TextCells.NarrowOnMainScreen("Apple_Terminal"));
        Assert.False(TextCells.NarrowOnMainScreen("iTerm.app"));
        Assert.False(TextCells.NarrowOnMainScreen(null));
        Assert.False(TextCells.NarrowOnMainScreen("vscode"));
    }

    [Fact]
    public void TranscriptRenderer_ANotice_IsSpacedWhereTheHeartIsOneCell_TheWebFeedPlain()
    {
        var console = new TestConsole().Width(120).Interactive();
        var feed = new NeonSidekick.WebUi.TranscriptFeed();
        console.Profile.Height = 20;
        using var pane = new ScreenPane(console, new ScreenGeometry(() => null), new NeonSidekick.Tests.Fakes.ManualTimeProvider()) { Hint = () => "idle" };
        var transcript = new TranscriptRenderer(pane) { Feed = feed };
        bool was = TextCells.NarrowSelectorSequences;
        try
        {
            TextCells.NarrowSelectorSequences = true;
            pane.Show();
            transcript.Notice(PlanText.ComesTogetherNotice);
        }
        finally
        {
            TextCells.NarrowSelectorSequences = was;
        }

        Assert.Contains("I ❤️  it when", console.Output);   // one blank more, once: the pane's (2026-12-16; the notice gave a second)
        Assert.Equal(PlanText.ComesTogetherNotice, Assert.Single(feed.Snapshot(text => text)).Text);
        Assert.Contains(PlanText.ComesTogetherNotice, TranscriptRenderer.NoticeMarkup(PlanText.ComesTogetherNotice));   // off again: Windows unchanged
    }

    // ── Known problems up front (2026-11-18, phase 3 item 2) ────────────────

    private const string NoCheck = "# Guide\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n- [ ] Test it\n";

    [Fact]
    public async Task Tool_AGapRevisionWithAMeasuredProblem_IsSentBackOnce_ThenTakenAsItIs()
    {
        var loop = await PassOneAsync();

        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", NoCheck, new[] { "Add a test step" }));

        Assert.Equal(PlanText.ShapeGapResult([RalphText.FitNoDoneWhen(1)]), refused);
        Assert.Equal(1, _session.Revision);
        Assert.Contains("revision: 1", FileText());
        Assert.Empty(loop.PassGaps);
        Assert.Equal(0, loop.Presented);
        Assert.False(loop.ShapeRefusalLeft);
        Assert.Empty(_presented);

        object? saved = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", NoCheck, new[] { "Add a test step" }));

        Assert.Equal(2, _session.Revision);
        Assert.EndsWith(PlanText.MeasuredSentence([RalphText.FitNoDoneWhen(1)]), (string)saved!);
        Assert.Equal(1, loop.Presented);
    }

    [Fact]
    public async Task Tool_AFixedCallAfterTheRefusal_SavesWithNothingMeasured()
    {
        var loop = await PassOneAsync();
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", NoCheck, new[] { "Add a test step" }));

        object? saved = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "Add a test step" }));

        Assert.Equal(PlanText.GapPassResult(_session.Path!, 2, 1, bodyChars: BodyChars(Revised)), saved);
        Assert.DoesNotContain("The app measured", (string)saved!);
        Assert.Equal(["Add a test step"], loop.PassGaps);
    }

    [Fact]
    public async Task Tool_AWellShapedGapRevision_NeverSpendsTheRefusal_AndTheNextPassGetsItsOwn()
    {
        var loop = await PassOneAsync();
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "Add a test step" }));
        Assert.True(loop.ShapeRefusalLeft);   // taken last: a call without a problem leaves it
        NextPass(loop);

        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised + "- [ ] Ship it\n", new[] { "Add a ship step" }));

        Assert.Equal(PlanText.ShapeGapResult([RalphText.FitNoDoneWhen(1)]), refused);
        Assert.Equal(2, _session.Revision);
    }

    [Fact]
    public async Task Tool_ACleanReportWithAMeasuredProblem_IsStillRefusedEveryTime()
    {
        var loop = await PassOneAsync();

        object? first = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", NoCheck, Array.Empty<string>(), Checked));
        object? second = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", NoCheck, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.ShapeCleanResult([RalphText.FitNoDoneWhen(1)]), first);
        Assert.Equal(first, second);
        Assert.Equal(1, _session.Revision);
        Assert.True(loop.ShapeRefusalLeft);   // the clean refusal is not the gap one
    }

    [Fact]
    public async Task Tool_ACleanReportThatAddsAStep_IsLogged_AndCountsAsClean()
    {
        var loop = await PassOneAsync();
        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { lock (lines) { lines.Add(e.Message); } };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        object? result;
        try
        {
            result = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, Array.Empty<string>(), Checked, new[] { "Added a test step" }));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 2, 1, 2, 1, bodyChars: BodyChars(Revised)), result);
        Assert.True(loop.PassClean);
        var report = new PlanStepChangeReport(["Test it"], [], [], []);
        string line;
        lock (lines) { line = Assert.Single(lines, l => l.StartsWith(PlanText.StepChangesLogPrefix, StringComparison.Ordinal)); }
        Assert.Equal(PlanText.StepChangesLogLine(1, report, false, false), line);
        Assert.Equal("plan gaps steps: pass 1's clean report changed 1 added, 0 removed, 0 moved, 0 Done when lines", line);
    }

    [Fact]
    public async Task Tool_ACleanReportThatChangesNoStep_LogsNothing()
    {
        await PassOneAsync();
        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { lock (lines) { lines.Add(e.Message); } };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Plan.Replace("Write it", "Write the guide", StringComparison.Ordinal), Array.Empty<string>(), Checked, new[] { "Reworded" }));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        lock (lines) { Assert.DoesNotContain(lines, l => l.StartsWith(PlanText.StepChangesLogPrefix, StringComparison.Ordinal)); }
    }

    // ── The 20,000 cap in the pass (2026-11-24, the session log review) ─────

    /// <summary><see cref="Revised"/> with a context section that takes its body past the cap.</summary>
    private static string Over(int extra = 10) => "# Guide\n\n## Context\n\n" + new string('x', PlanText.PlanSizeLimit + extra) + "\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n- [ ] Test it\n  Done when: the guide's check passes\n";

    [Fact]
    public async Task Tool_AGapRevisionOverTheCap_IsSentBackOnce_ThenSaved()
    {
        var loop = await PassOneAsync();
        int chars = PlanDocument.CapChars(PlanDocument.SavedBody("Guide", Over()));

        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Over(), new[] { "Add context" }));

        Assert.Equal(PlanText.OverCapResult(chars), refused);
        Assert.Equal("Error: nothing was saved: the body is 20,042 characters, over the 20,000 limit; cut restatement and send the whole plan again in this pass.", PlanText.OverCapResult(20_042));
        Assert.Equal(1, _session.Revision);
        Assert.Equal(0, loop.Presented);
        Assert.False(loop.CapRefusalLeft);

        object? saved = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Over(), new[] { "Add context" }));

        Assert.Equal(2, _session.Revision);
        Assert.Contains(PlanText.SizeSentence(chars), (string)saved!);   // the count after the save is the count before it
    }

    [Fact]
    public async Task Tool_ACleanReportOverTheCap_IsSentBackToo_AndEachPassGetsItsOwnRefusal()
    {
        var loop = await PassOneAsync();
        int chars = PlanDocument.CapChars(PlanDocument.SavedBody("Guide", Over()));

        Assert.Equal(PlanText.OverCapResult(chars), await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Over(), Array.Empty<string>(), Checked)));
        Assert.Equal(PlanText.CleanPassResult(_session.Path!, 2, 1, 2, bodyChars: chars), await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Over(), Array.Empty<string>(), Checked)));
        NextPass(loop);
        Assert.True(loop.CapRefusalLeft);   // reset as the pass begins

        Assert.Equal(PlanText.OverCapResult(PlanDocument.CapChars(PlanDocument.SavedBody("Guide", Over(20)))), await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Over(20), new[] { "More context" })));
    }

    /// <summary>A plan whose body takes about <paramref name="chars"/> characters, its steps whole.</summary>
    private static string Sized(int chars) => "# Guide\n\n## Context\n\n" + new string('x', chars) + "\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n- [ ] Test it\n  Done when: the guide's check passes\n";

    /// <summary>The cap follows <c>Plan size limit</c> (2026-12-08, the user's ask): a raised one saves a revision the default would send back.</summary>
    [Fact]
    public async Task Tool_ARaisedSizeLimit_SavesARevisionOverTheDefault()
    {
        _sizeLimit = 30_000;
        var loop = await PassOneAsync();
        int chars = PlanDocument.CapChars(PlanDocument.SavedBody("Guide", Sized(25_000)));

        object? saved = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Sized(25_000), new[] { "Add context" }));

        Assert.Equal(2, _session.Revision);
        Assert.True(loop.CapRefusalLeft);
        Assert.Contains(PlanText.SizeSentence(chars, 30_000), (string)saved!);
        Assert.Contains("under the 30,000 limit", (string)saved!);
    }

    [Fact]
    public async Task Tool_ALoweredSizeLimit_SendsARevisionBackOnce()
    {
        _sizeLimit = 15_000;
        var loop = await PassOneAsync();
        int chars = PlanDocument.CapChars(PlanDocument.SavedBody("Guide", Sized(16_000)));

        object? refused = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Sized(16_000), new[] { "Add context" }));

        Assert.Equal(PlanText.OverCapResult(chars, 15_000), refused);
        Assert.Contains("over the 15,000 limit", (string)refused!);
        Assert.Equal(1, _session.Revision);
        Assert.False(loop.CapRefusalLeft);
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Sized(16_000), new[] { "Add context" }));
        Assert.Equal(2, _session.Revision);   // once a pass: the next call is saved
    }

    [Fact]
    public void Tool_TheSchema_NamesTheLimitInForce()
    {
        string Markdown() => _tool.JsonSchema.GetProperty("properties").GetProperty("markdown").GetProperty("description").GetString()!;

        Assert.StartsWith("The whole plan as Markdown, under 20,000 characters:", Markdown());
        _sizeLimit = 45_000;
        Assert.StartsWith("The whole plan as Markdown, under 45,000 characters:", Markdown());   // a change mid-session reaches the next request
        Assert.Contains("under 12,000 characters", PresentPlanTool.SchemaFor(12_000).GetProperty("properties").GetProperty("markdown").GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tool_ARevisionUnderTheCap_NeverSpendsTheRefusal()
    {
        var loop = await PassOneAsync();
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", Revised, new[] { "Add a test step" }));
        Assert.True(loop.CapRefusalLeft);
    }

    [Fact]
    public void CapChars_LeavesTheAppsReferencesOut()
    {
        string body = "# Guide\n\n## Steps\n- [ ] Write it\n  Done when: guide.md exists\n\n## Context\n\n" + new string('x', PlanText.PlanSizeLimit - 100);
        string withReferences = body + "\n\n## References\n" + string.Concat(Enumerable.Range(1, 40).Select(i => $"- picture-{i}.png: a screenshot of step {i}\n"));

        Assert.True(withReferences.Length > PlanText.PlanSizeLimit);
        Assert.Equal(body.TrimEnd().Length, PlanDocument.CapChars(withReferences));
        Assert.Equal(body.Length, PlanDocument.CapChars(body));
        Assert.Equal(PlanDocument.CapChars(withReferences.Replace("\n", "\r\n", StringComparison.Ordinal)), PlanDocument.CapChars(withReferences));
    }

    [Fact]
    public void ThePassMessage_SaysAPlanOnDiskOverTheCap_AsAMinorFix()
    {
        Assert.Equal("The app counted the plan on disk at 20,500 characters, over the 20,000 limit: trim it to fit in this pass, as a minor fix.", PlanText.OverCapOnDiskSentence(20_500));
        Assert.EndsWith(" " + PlanText.OverCapOnDiskSentence(20_500), PlanText.GapPassMessage("p.md", 2, 5, PlanReviewer.Model, 0, null, 20_500));
        Assert.DoesNotContain("on disk at", PlanText.GapPassMessage("p.md", 2, 5, PlanReviewer.Model, 0, null, 20_000));
        Assert.DoesNotContain("Each is a gap", PlanText.GapPassMessage("p.md", 2, 5, PlanReviewer.Model, 0, null, 20_500));   // a sentence of its own, not a measured gap
        string advisor = PlanText.GapReviewLines(new PlanGapState(2, 5, PlanReviewer.Advisor), advisorsOffered: true);
        Assert.Contains("then close what they name. " + PlanText.AdvisorFitLine(), advisor);
        Assert.Equal("Fold what they name in within the 20,000 limit: trim restatement to make room.", PlanText.AdvisorFitLine());
    }

    // ── A clean report that changes steps never ends the review (2026-11-24) ─

    [Fact]
    public async Task Tool_AConvergingCleanReportThatChangesADoneWhenLine_IsHeld_AndTheNextCleanPassConverges()
    {
        var loop = await PassOneAsync(clean: 1);
        string reworded = Plan.Replace("guide.md exists", "guide.md exists and links work", StringComparison.Ordinal);

        object? held = await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", reworded, Array.Empty<string>(), Checked));

        Assert.Equal(PlanText.CleanHeldResult(_session.Path!, 2, bodyChars: BodyChars(reworded)), held);
        Assert.True(loop.PassClean);
        Assert.True(loop.PassHeld);
        Assert.False(loop.Converged);
        Assert.Empty(_presented);

        NextPass(loop);
        Assert.False(loop.PassHeld);   // cleared as the pass begins
        await _tool.InvokeAsync(PlanGapLoopTests.Args("Guide", reworded, Array.Empty<string>(), Checked));

        Assert.True(loop.Converged);
        Assert.Single(_presented);
    }

    [Fact]
    public void TheHeldNotice_AndLogLine_ArePinned_AndAStreakPastItsTarget_ShowsAtIt()
    {
        Assert.Equal("📝 Gap review pass 3 of 5: no gaps found, but the steps changed; one more pass checks the change.", PlanText.CleanHeldNotice(3, 5));
        Assert.Equal("plan gaps: pass 3 held: no gaps, but it changed the steps; one more pass checks the change", PlanText.CleanHeldLogLine(3));
        Assert.Equal(PlanText.CleanHeldNotice(3, 5), PlanText.CleanPassNoticeLines(3, 5, 3, 2, ["the steps"], held: true)[0]);
        Assert.StartsWith("plan gaps: pass 4 clean (2 of 2)", PlanText.CleanPassLogLine(4, 3, 2, ["the steps"]));
        Assert.Equal("no gaps in the last pass, but the limit came after 2 of 2 clean passes", PlanText.StoppedNote(PlanGapStop.Unconfirmed, 5, 0, 4, 2));
    }

    [Fact]
    public async Task PlanShow_AfterTwoHeldPasses_ShowsTheStreakAtItsTarget()
    {
        var loop = await PassOneAsync();
        loop.MarkClean();
        NextPass(loop);
        loop.MarkClean(held: true);
        NextPass(loop);
        loop.MarkClean(held: true);
        NextPass(loop);

        Assert.Equal(3, loop.CleanStreak);
        Assert.Contains(PlanText.ShowLines(_session), l => l.EndsWith(", 2 of 2 clean passes", StringComparison.Ordinal));
        Assert.DoesNotContain(PlanText.ShowLines(_session), l => l.Contains("3 of 2", StringComparison.Ordinal));
    }
}
