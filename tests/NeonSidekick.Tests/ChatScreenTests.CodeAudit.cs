using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/code-audit</c> on the screen (2026-10-18): read-only passes, each one turn, until enough clean passes in a row; <c>present_audit</c>'s
/// notices instead of its call line; the done pane's four choices; the stops, the refusals, and the refusal under a running <c>/botchat</c>.
/// </summary>
public partial class ChatScreenTests
{
    private const string AuditSource = "class A\n{\n    void Run(string name) => Execute(\"SELECT \" + name);\n}\n";

    private string AuditRoot => Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);

    private WorkingDirectory AuditFiles() => new(() => AuditRoot, _time);

    /// <summary>The working directory with <c>src/a.cs</c>, the pane on, steps at the idle line.</summary>
    private void AuditFixture(params Action<ScriptedInput>[] steps)
    {
        Directory.CreateDirectory(Path.Combine(AuditRoot, "src"));
        File.WriteAllText(Path.Combine(AuditRoot, "src", "a.cs"), AuditSource);
        PlanGapsFixture([], steps);
    }

    private static ChatResponseUpdate ReadCall(string id, string path = "src/a.cs") =>
        FakeChatClient.Call(id, ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = path });

    private static ChatResponseUpdate AuditCall(string id, string json)
    {
        using var document = JsonDocument.Parse(json);
        return FakeChatClient.Call(id, PresentAuditTool.ToolName, document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()));
    }

    private static ChatResponseUpdate FindingCall(string id, string title = "SQL built from input") => AuditCall(id,
        "{\"findings\":[{\"severity\":\"high\",\"dimension\":\"security\",\"file\":\"src/a.cs\",\"line\":3,\"title\":\"" + title + "\",\"detail\":\"The name is joined into the query.\",\"evidence\":\"Execute(\\\"SELECT \\\" + name)\"}]}");

    private static ChatResponseUpdate CleanCall(string id) => AuditCall(id, "{\"checked\":[\"the queries\"]}");

    private static Action<ScriptedInput> Keys2(params ConsoleKeyInfo[] keys) => input => input.Push(keys);

    /// <summary>The one report the run made: its path relative to the working directory.</summary>
    private string AuditPath => NeonSidekick.Audits.AuditFiles.List(AuditFiles()).Single().Path;

    private AuditReport AuditReportNow => NeonSidekick.Audits.AuditFiles.Read(AuditFiles(), AuditPath)!;

    /// <summary>Pass 1 finds one, pass 2 is clean, pass 3 confirms: the audit converges and the done pane opens.</summary>
    private void ThreePasses()
    {
        _chat.Enqueue(ReadCall("r1"));        // 0: pass 1 reads the file
        _chat.Enqueue(FindingCall("a1"));     // 1: and reports one finding
        _chat.EnqueueText("Pass 1 done.");    // 2
        _chat.Enqueue(CleanCall("a2"));       // 3: pass 2, clean (1 of 2)
        _chat.EnqueueText("Pass 2 done.");    // 4
        _chat.Enqueue(CleanCall("a3"));       // 5: pass 3 confirms: converged
        _chat.EnqueueText("Pass 3 done.");    // 6
    }

    /// <summary>The audit's pass lines and its done line in the progress style (2026-10-21, as the gap review's); a finding keeps its severity's.</summary>
    [Fact]
    public async Task CodeAudit_ThePassAndDoneLines_AreTheProgressStyle()
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 2);   // the confirming pass is this test's subject (1 is the default since 2026-11-19)
        AuditFixture(Line("/code-audit src security"), Key(Keys.Enter), Line("/exit"));
        _console.EmitAnsiSequences();
        ThreePasses();

        string output = await RunAsync();

        Assert.Contains(ProgressStart(AuditText.PassDoneNotice(1, 5, 1, 0, 1, 1)), output);
        Assert.Contains(ProgressStart(AuditText.CleanPassNotice(2, 5, 1, 2)), output);
        Assert.Contains(ProgressStart(AuditText.ConvergedNotice(Path.GetFileNameWithoutExtension(AuditPath), 3, 2, 1, 1, pane: true)), output);
        Assert.DoesNotContain(ProgressStart("🔎 Pass 1: A1 [high]"), output);
    }

    [Fact]
    public async Task CodeAudit_ConvergesAfterTwoCleanPasses_ThePaneOpensOnKeep()
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 2);   // the confirming pass is this test's subject (1 is the default since 2026-11-19)
        AuditFixture(Line("/code-audit src security"), Key(Keys.Enter), Line("/exit"));
        ThreePasses();
        var shadow = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Message.StartsWith(AuditText.ShadowLogPrefix, StringComparison.Ordinal)) shadow.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        string output;
        try
        {
            output = await RunAsync();
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        // The shadow rule's line every pass (2026-11-17, step 8), on the screen too.
        Assert.Equal(3, shadow.Count);
        Assert.Contains("shadow streak 2 of 2, would converge", shadow[2]);

        Assert.Equal(7, _chat.Requests.Count);
        string path = AuditPath;
        Assert.Equal(AuditText.PassMessage("src", path, 1, 5, PlanReviewer.Model, "security"), LastUserText(_chat.Requests[0]));   // the fixture's 5 (PreFlipDefaults; the default is 50 since 2026-12-05)
        Assert.Equal(AuditText.PassMessage("src", path, 2, 5, PlanReviewer.Model, "security"), LastUserText(_chat.Requests[3]));
        Assert.Equal(AuditText.PassMessage("src", path, 3, 5, PlanReviewer.Model, "security: " + AuditText.ConfirmAngles[0], cleanSoFar: 1), LastUserText(_chat.Requests[5]));
        Assert.Contains("CODE AUDIT is on: a read-only review of src, pass 1 of 5.", _chat.Requests[0][0].Text);
        Assert.Contains("this pass checks again (clean pass 2 of 2)", _chat.Requests[5][0].Text);
        // The pass's tools: the reads and present_audit, nothing that writes, no web with web research off.
        var tools = OfferedNames(_chat.Options[0]);
        Assert.Contains(PresentAuditTool.ToolName, tools);
        Assert.Contains(ReadFileTool.ToolName, tools);
        Assert.DoesNotContain(WriteFileTool.ToolName, tools);
        Assert.DoesNotContain(RunCommandTool.ToolName, tools);
        Assert.DoesNotContain(WebSearchTool.ToolName, tools);
        Assert.DoesNotContain(PresentPlanTool.ToolName, tools);
        // present_audit's notices, never its call line.
        Assert.Contains("🔎 Pass 1: A1 [high] src/a.cs:3 — SQL built from input", output);
        Assert.DoesNotContain(TranscriptRenderer.ToolGlyph.TrimStart() + PresentAuditTool.ToolName, output);
        Assert.Contains(AuditText.PassDoneNotice(1, 5, 1, 0, 1, 1), output);
        Assert.Contains(AuditText.CleanPassNotice(2, 5, 1, 2), output);
        string name = Path.GetFileNameWithoutExtension(path);
        Assert.Contains(AuditText.ConvergedNotice(name, 3, 2, 1, 1, pane: true), output);
        Assert.Contains(AuditText.Glyph + " Code audit, 3 passes", output);
        // The findings table before the pane, the pane's title and keys, Enter on Keep.
        Assert.Contains("  A1    high     src/a.cs:3  SQL built from input", output);
        Assert.Contains(AuditText.DoneTitle(name, [(AuditSeverity.High, 1)], 1, 1), output);
        Assert.Contains(AuditText.DoneKeys(hasFix: true), output);
        Assert.Contains(AuditText.KeptNotice(name), output);
        var report = AuditReportNow;
        Assert.Equal(AuditStatus.Converged, report.Header.Status);
        Assert.Equal("3 passes, 2 clean in a row, 1 of 1 files read (100%)", report.Header.Passes);
        Assert.Equal(["src/a.cs"], NeonSidekick.Audits.AuditFiles.ReadCoverage(AuditFiles(), path));
    }

    [Fact]
    public async Task CodeAudit_LowKeepsStreak_ALowPassShowsItsFinding_ThenTheLowChangeLine_AndConverges()
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 2);   // the confirming pass is this test's subject (1 is the default since 2026-11-19)
        // 2026-11-17, phase 3 (Code audit low keeps streak on): pass 2 adds only a low finding, so its finding shows and then the clean line
        // naming the low change; pass 3 confirms. Nothing calls pass 2 "nothing new".
        _settings.Update(d => d.CodeAuditLowKeepsStreak = true);
        AuditFixture(Line("/code-audit src security"), Key(Keys.Enter), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.EnqueueText("Pass 1 done.");
        _chat.Enqueue(AuditCall("a2", "{\"findings\":[{\"severity\":\"low\",\"dimension\":\"security\",\"file\":\"src/a.cs\",\"line\":1,\"title\":\"Class not sealed\",\"detail\":\"Could be sealed.\"}]}"));
        _chat.EnqueueText("Pass 2 done.");
        _chat.Enqueue(CleanCall("a3"));
        _chat.EnqueueText("Pass 3 done.");
        var log = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Message.StartsWith("code audit", StringComparison.Ordinal)) log.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        string output;
        try
        {
            output = await RunAsync();
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        string path = AuditPath;
        string name = Path.GetFileNameWithoutExtension(path);
        Assert.Contains("🔎 Pass 2: A2 [low] src/a.cs:1 — Class not sealed", output);
        Assert.Contains(AuditText.CleanNotice(2, 1, 2, [], light: 1), output);
        Assert.Contains(AuditText.CleanPassNotice(2, 5, 1, 2, light: 1), output);
        Assert.Contains(log, l => l.StartsWith("code audit: pass 2 ended, 1 low change only", StringComparison.Ordinal));
        Assert.DoesNotContain(log, l => l.StartsWith("code audit: pass 2 ended, nothing new", StringComparison.Ordinal));
        Assert.Equal(AuditText.PassMessage("src", path, 3, 5, PlanReviewer.Model, "security: " + AuditText.ConfirmAngles[0], cleanSoFar: 1, lastLight: 1), LastUserText(_chat.Requests[5]));
        Assert.Contains("- The last pass found only low changes; this pass checks again (clean pass 2 of 2)", _chat.Requests[5][0].Text);
        Assert.Contains(AuditText.ConvergedNotice(name, 3, 2, 1, 1, pane: true, light: true), output);
        Assert.Equal(AuditStatus.Converged, AuditReportNow.Header.Status);
        Assert.Equal("3 passes, 2 clean in a row, 1 of 1 files read (100%)", AuditReportNow.Header.Passes);
    }

    [Fact]
    public async Task CodeAudit_TheWorkingDirectoryChangedMidPass_RecordsNothing_AndStopsInItsOwnFolder()
    {
        // 2026-10-19, after the Ralph loop's reviews: the audit read and wrote its report through the working directory as the settings have it, so a
        // change mid-audit sent its writes and coverage to the new folder's .neon/audits/, where an audit of the same name could be.
        string elsewhere = Path.Combine(_settings.ProfileDirectory, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        AuditFixture(Line("/code-audit src security"), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));        // 0: pass 1 reads the file
        _chat.Enqueue(FindingCall("a1"));     // 1: the working directory moves first; then present_audit
        _chat.EnqueueText("Pass 1 done.");    // 2
        _chat.BeforeUpdateOf = (request, update, _) =>
        {
            if (request == 1 && update == 0)
            {
                _settings.Update(d => d.WorkingDirectory = elsewhere);
            }

            return Task.CompletedTask;
        };

        string output = await RunAsync();

        Assert.Equal(3, _chat.Requests.Count);   // no second pass
        string path = AuditPath;                 // the audit's own folder's report
        string name = Path.GetFileNameWithoutExtension(path);
        string moved = AuditText.WorkdirMovedNotice(name, "<root>");
        Assert.Contains(moved[..moved.IndexOf("<root>", StringComparison.Ordinal)], output);
        var report = AuditReportNow;
        Assert.Equal(AuditStatus.Stopped, report.Header.Status);
        Assert.Empty(report.Open);               // present_audit recorded nothing
        Assert.Contains(_chat.Requests[2], m => m.Contents.OfType<FunctionResultContent>().Any(r => r.Result?.ToString() == AuditText.WorkdirMovedResult));
        Assert.False(Directory.Exists(Path.Combine(elsewhere, ".neon")));   // nothing written in the new folder
        // The pass is in the summary (2026-10-20, a review: it was left out while the report counted it).
        Assert.Contains(AuditText.Glyph + " Code audit, 1 pass", output);
    }

    [Fact]
    public async Task CodeAudit_AMessageFromThePageDuringAPass_StopsItAfterThePass_ThenRuns()
    {
        // 2026-10-20, a review: only the PC's queue (and only when it drained) stopped an audit, so a page's message waited out every pass.
        AuditFixture(Line("/code-audit src security"), Line("/exit"));
        _chat.BeforeUpdateOf = (request, update, _) =>
        {
            if (request == 0 && update == 0)
            {
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "how is it going?" }, null).Outcome);
            }

            return Task.CompletedTask;
        };
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.EnqueueText("Pass 1 done.");
        _chat.EnqueueText("Going well.");

        string output = await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Contains(AuditText.StopNotice(PlanGapStop.UserSpoke, Path.GetFileNameWithoutExtension(AuditPath), 1), output);
        Assert.Equal("how is it going?", LastUserText(_chat.Requests[3]));
        Assert.DoesNotContain(PresentAuditTool.ToolName, OfferedNames(_chat.Options[3]));
    }

    /// <summary>
    /// 🔎 on the lower rule (2026-11-23, the user's ask): a double-click there shows <c>· ending</c>, lets the pass finish and stops the audit
    /// with its own notice, the report kept for <c>/code-audit resume</c>.
    /// </summary>
    [Fact]
    public async Task CodeAudit_ADoubleClickOnTheLowerRule_StopsItAfterThePass()
    {
        AuditFixture(Line("/code-audit src security"), Line("/exit"));
        _console.Profile.Width = 80;
        _geometry = new ScreenGeometry(() => null, () => 100);   // the lower rule at 101
        bool item = false;
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 0)
            {
                _time.Advance(ScreenPane.Tick);
                item = Output.Contains(" " + AuditText.Glyph + " 1/", StringComparison.Ordinal);
                Scripted().PushClick(78, 101);
                Scripted().PushClick(78, 101);
                await UntilAsync(() =>
                {
                    _time.Advance(ScreenPane.Tick);
                    return Output.Contains(LoopText.EndingTail + " ─", StringComparison.Ordinal);
                }, ct);
            }
        };
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.EnqueueText("Pass 1 done.");
        _chat.EnqueueText("never");

        string output = await RunAsync();

        string name = Path.GetFileNameWithoutExtension(AuditPath);
        Assert.True(item);
        Assert.Equal(3, _chat.Requests.Count);
        Assert.Contains("Code audit stopped after 1 pass, as asked.", output);   // the notice, wrapped at 80 columns after it
        Assert.DoesNotContain("for your message", output);
        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
        Assert.Equal($"🔎 Code audit stopped after 1 pass, as asked. /code-audit resume {name} runs more passes.", AuditText.StopNotice(PlanGapStop.UserSpoke, name, 1, clicked: true));
    }

    /// <summary>
    /// 🔎's click during a pass that reports nothing (2026-11-24, the last-7 review's #23): the pass is still followed up, as a typed line would
    /// not let it be, and then the audit stops as asked.
    /// </summary>
    [Fact]
    public async Task CodeAudit_ADoubleClickDuringAReportlessPass_StillFollowsUp_ThenStops()
    {
        AuditFixture(Line("/code-audit src security"), Line("/exit"));
        _console.Profile.Width = 80;
        _geometry = new ScreenGeometry(() => null, () => 100);   // the lower rule at 101
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 0)
            {
                _time.Advance(ScreenPane.Tick);
                Scripted().PushClick(78, 101);
                Scripted().PushClick(78, 101);
                await UntilAsync(() =>
                {
                    _time.Advance(ScreenPane.Tick);
                    return Output.Contains(LoopText.EndingTail + " ─", StringComparison.Ordinal);
                }, ct);
            }
        };
        _chat.Enqueue(ReadCall("r1"));        // 0
        _chat.EnqueueText("Read it.");        // 1: no report
        _chat.Enqueue(FindingCall("a1"));     // 2: the follow-up
        _chat.EnqueueText("Pass 1 done.");    // 3
        _chat.EnqueueText("never");

        string output = await RunAsync();

        string name = Path.GetFileNameWithoutExtension(AuditPath);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(AuditText.FollowUpMessage(name, 1), LastUserText(_chat.Requests[2]));
        Assert.Contains("Code audit stopped after 1 pass, as asked.", output);
        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
    }

    [Fact]
    public async Task CodeAudit_FixViaPlan_EntersPlanMode_OnTheOpenFindings()
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 2);   // the confirming pass is this test's subject (1 is the default since 2026-11-19)
        AuditFixture(Line("/code-audit src/"), Keys2(Keys.Char('p'), Keys.Enter), Line("/exit"));
        ThreePasses();
        _chat.EnqueueText("Here is how I'd fix it.");   // 7: plan mode's first turn

        string output = await RunAsync();

        Assert.Equal(8, _chat.Requests.Count);
        string path = AuditPath;
        Assert.Equal(AuditText.FixRequirement(path, ["A1"]), LastUserText(_chat.Requests[7]));
        Assert.Contains("PLAN MODE is on.", _chat.Requests[7][0].Text);
        Assert.Contains(PresentPlanTool.ToolName, OfferedNames(_chat.Options[7]));
        Assert.Equal(AuditStatus.Fixing, AuditReportNow.Header.Status);
        Assert.Contains(AuditText.FixingNotice(Path.GetFileNameWithoutExtension(path), newest: false), output);
    }

    [Fact]
    public async Task CodeAudit_Discard_AsksThenDeletesTheReportAndItsCoverage()
    {
        AuditFixture(Line("/code-audit src/"), Keys2(Keys.Char('d'), Keys.Enter), Keys2(Keys.Char('y'), Keys.Enter), Line("/exit"));
        ThreePasses();

        string output = await RunAsync();

        Assert.Empty(NeonSidekick.Audits.AuditFiles.List(AuditFiles()));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(AuditRoot, ".neon", "audits")));
        Assert.Contains(AuditText.Glyph + " .neon/audits/", output);
    }

    [Fact]
    public async Task CodeAudit_MorePasses_RunsAFreshLoopOnTheSameReport()
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 1);
        AuditFixture(Line("/code-audit src/"), Keys2(Keys.Char('g'), Keys.Enter), Key(Keys.Escape), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));        // 0
        _chat.Enqueue(FindingCall("a1"));     // 1
        _chat.EnqueueText("Pass 1.");         // 2
        _chat.Enqueue(CleanCall("a2"));       // 3: pass 2 clean: converged on one
        _chat.EnqueueText("Pass 2.");         // 4: the pane; More passes…
        _chat.Enqueue(CleanCall("a3"));       // 5: the fresh loop's pass 1: converged again
        _chat.EnqueueText("Again.");          // 6: the pane; Esc keeps

        string output = await RunAsync();

        Assert.Equal(7, _chat.Requests.Count);
        Assert.Equal(AuditText.PassMessage("src", AuditPath, 1, 5, PlanReviewer.Model, "all"), LastUserText(_chat.Requests[5]));
        Assert.Contains("- Open findings (1)", _chat.Requests[5][0].Text);
        Assert.Single(NeonSidekick.Audits.AuditFiles.List(AuditFiles()));
        Assert.Equal(AuditStatus.Converged, AuditReportNow.Header.Status);
    }

    [Fact]
    public async Task CodeAudit_AtTheLimit_ThePaneComesBack_AndANoReportPassStops()
    {
        _settings.Update(d => d.CodeAuditPasses = 1);
        AuditFixture(Line("/code-audit src/"), Key(Keys.Escape), Line("/code-audit resume"), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));        // 0
        _chat.Enqueue(FindingCall("a1"));     // 1
        _chat.EnqueueText("Pass 1.");         // 2: the limit: the pane; Esc keeps
        _chat.EnqueueText("Which database is this?");   // 3: resume's pass 1 asks in prose: no report
        _chat.EnqueueText("I need the database first.");   // 4: its one follow-up (2026-11-17): still no report

        string output = await RunAsync();

        string name = Path.GetFileNameWithoutExtension(AuditPath);
        Assert.Contains(AuditText.StopNotice(PlanGapStop.Limit, name, 1), output);
        Assert.Contains(AuditText.ResumedNotice(name, newest: true), output);
        Assert.Equal(AuditText.FollowUpMessage(name, 1), LastUserText(_chat.Requests[4]));
        Assert.Contains(AuditText.StopNotice(PlanGapStop.NoRevision, name, 1), output);
        Assert.Contains("ended without calling present_audit", output);
        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
        Assert.EndsWith("; no report", AuditReportNow.Header.Passes);
    }

    [Fact]
    public async Task CodeAudit_TheStrip_AndTheResumeOfAGoneScope()
    {
        _settings.Update(d => d.CodeAuditPasses = 1);
        AuditFixture(Line("/code-audit src/"), Key(Keys.Escape), Line("/code-audit resume"), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.BeforeUpdate = (i, _) =>
        {
            if (_chat.Requests.Count == 3 && i == 0)
            {
                Directory.Delete(Path.Combine(AuditRoot, "src"), recursive: true);   // the scope's folder gone before resume
            }

            return Task.CompletedTask;
        };
        _chat.EnqueueText("Pass 1.");

        string output = await RunAsync();

        Assert.Equal(3, _chat.Requests.Count);
        Assert.Contains(AuditText.NoSuchPath("src"), output);
    }

    [Fact]
    public async Task CodeAudit_WebResearchOn_OffersTheWeb_AndAskUserOff_NoAsking()
    {
        _settings.Update(d => { d.WebTools = true; d.CodeAuditWebResearch = true; d.CodeAuditAskUser = false; d.CodeAuditCleanPasses = 1; });
        AuditFixture(Line("/code-audit src/"), Key(Keys.Escape), Line("/exit"));
        _chat.Enqueue(CleanCall("a1"));
        _chat.EnqueueText("Clean.");

        await RunAsync();

        var tools = OfferedNames(_chat.Options[0]);
        Assert.Contains(WebSearchTool.ToolName, tools);
        Assert.DoesNotContain(AskUserTool.ToolName, tools);
        Assert.Contains(AuditText.NoAskLine, _chat.Requests[0][0].Text);
    }

    [Fact]
    public async Task CodeAudit_TheRefusals()
    {
        AuditFixture(Line("/code-audit .neon"), Line("/code-audit src/nope.cs"), Line("/code-audit model advisor"), Line("/code-audit diff"), Line("/code-audit fix"), Line("/code-audit open"), Line("/plan Add a guide"), Line("/code-audit src/"), Line("/exit"));
        _chat.EnqueueText("What should it cover?");

        string output = await RunAsync();

        Assert.Single(_chat.Requests);   // only /plan's turn
        Assert.Contains(AuditText.AppFolderPath, output);
        Assert.Contains(AuditText.NoSuchPath("src/nope.cs"), output);
        Assert.Contains(AuditText.TwoReviewers, output);
        Assert.Contains("is not inside a git repository", output);
        Assert.Contains(AuditText.NoReportsNotice, output);
        Assert.Contains(AuditText.PlanningError, output);
    }

    [Fact]
    public async Task CodeAudit_RefusedWithToolsOff_AndWithReadFileOff()
    {
        AuditFixture(Line("/code-audit src/"), Line("/exit"));
        _settings.Update(d => d.ToolsDisabled = [ReadFileTool.ToolName]);
        string output = await RunAsync();
        Assert.Empty(_chat.Requests);
        Assert.Contains(AuditText.NeedsReadFileError, output);
    }

    [Fact]
    public async Task CodeAudit_RefusedWithOfferToolsOff()
    {
        AuditFixture(Line("/code-audit src/"), Line("/exit"));
        _settings.Update(d => d.LlmOfferTools = false);
        string output = await RunAsync();
        Assert.Empty(_chat.Requests);
        Assert.Contains(AuditText.NeedsToolsError, output);
    }

    [Fact]
    public async Task CodeAudit_APassWithdrawnByEsc_PutsNoDraftBack()
    {
        // 2026-10-19, the second review: the audit stopped, and the pass message came back on the row, so Enter sent it as an ordinary turn.
        _settings.Update(d => d.TtsOutput = false);
        AuditFixture(Line("/code-audit src/"), Key(Keys.Enter), Line("/exit"));
        _chat.EnqueueText("Never shown.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 0 && _chat.Requests.Count == 1)
            {
                _scripted!.Push(Keys.Escape);
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains(AuditText.StopNotice(PlanGapStop.Stopped, Path.GetFileNameWithoutExtension(AuditPath), 1), output);
        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
    }

    /// <summary>
    /// A present_audit call streamed past its ceiling in a pass (2026-10-30, review F96): the stop sentence and the audit's own resume line,
    /// never "ask again" (the user resumes the audit, not the turn), and the report keeps no finding from it.
    /// </summary>
    [Fact]
    public async Task CodeAudit_ARunawayReport_StopsThePass_WithTheResumeLine_NotAskAgain()
    {
        AuditFixture(Line("/code-audit src security"), Line("/exit"));
        int ceiling = PresentAuditTool.FixedArgumentChars + PresentAuditTool.PerScopeFileChars;   // the scope is one file
        var stream = new List<ChatResponseUpdate> { FakeChatClient.ArgumentDelta(0, "a1", PresentAuditTool.ToolName, "{\"findings\":[") };
        for (int i = 0; i <= ceiling / 1_000; i++)
        {
            stream.Add(FakeChatClient.ArgumentDelta(0, null, null, new string('x', 1_000)));
        }

        stream.Add(FindingCall("a1"));
        _chat.Enqueue([.. stream]);

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        string stopped = TurnText.RunawayNotice(PresentAuditTool.ToolName, ceiling);
        Assert.Contains(stopped, output);
        Assert.DoesNotContain(stopped + TurnText.AskAgain, output);
        Assert.Contains("/code-audit resume " + Path.GetFileNameWithoutExtension(AuditPath), output);
        Assert.Empty(AuditReportNow.Open);
    }

    [Fact]
    public void AuditSession_InPass_HoldsThroughTheConvergingPass()
    {
        // 2026-10-19, the second review: the tools' narrowing read Reviewing, false once present_audit converged, so an advisor asked later in that
        // turn was offered the web. InPass holds until the audit stops.
        var files = AuditFiles();
        var session = new AuditSession(files);
        var scope = new AuditScope(AuditScopeKind.Tree, [], null, ["src/a.cs"], 0, [], 0, 0, 0, false);
        var loop = session.Start(".neon/audits/a.md", scope, AuditFocus.Dimensions, "", PlanReviewer.Model, 5, 1);
        Assert.False(session.InPass);   // pending
        loop.BeginPass("");
        Assert.True(session.InPass && session.Reviewing);
        loop.MarkConverged();
        Assert.False(session.Reviewing);
        Assert.True(session.InPass);
        session.Stop();
        Assert.False(session.InPass);
    }

    [Fact]
    public async Task CodeAudit_ANewMidPass_StopsIt_SayingHowToGoOn()
    {
        AuditFixture(Line("/code-audit src/"), Line("/exit"));
        _chat.Enqueue(ReadCall("r1"));
        _chat.EnqueueText("Reading on…");
        PushLineDuringTurn(2, "/new");

        string output = await RunAsync();

        Assert.Contains(AuditText.StopNotice(PlanGapStop.Stopped, Path.GetFileNameWithoutExtension(AuditPath), 1), output);
        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
    }

    [Fact]
    public async Task CodeAudit_UnderABotChat_IsRefusedAtOnce_ButOpenWaits()
    {
        BotChatFixture();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        Directory.CreateDirectory(Path.Combine(AuditRoot, "src"));
        File.WriteAllText(Path.Combine(AuditRoot, "src", "a.cs"), AuditSource);
        _chat.EnqueueText("Hello ", "from Neon.");
        _chat.EnqueueText("Hello ", "from Ada.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                PushLine("/code-audit src/");
                PushLine("/code-audit open");
                for (int wait = 0; wait < 1000 && !Output.Contains(AuditText.BotChatError[..30], StringComparison.Ordinal); wait++)
                {
                    await Task.Delay(10, CancellationToken.None);
                }
            }
            else if (_chat.Requests.Count == 2 && i == 1)
            {
                // The chat's stop: the first Esc cuts this bot short, the second ends the chat as the next turn starts.
                _console.Input.PushKey(Keys.Escape);
                _console.Input.PushKey(Keys.Escape);
                PushLine("/exit");
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        PushLine("/botchat the best pizza");

        string output = await RunAsync();

        Assert.Contains(AuditText.BotChatError[..30], output);   // the line wraps at the console's width
        Assert.Contains(AuditText.NoReportsNotice, output);       // open was held and ran after the chat
        Assert.DoesNotContain(_chat.Requests, r => r.Any(m => (m.Text ?? "").Contains("Code audit pass", StringComparison.Ordinal)));
        Assert.Empty(NeonSidekick.Audits.AuditFiles.List(AuditFiles()));
    }

    [Fact]
    public void Pend_TheRefusalsTest_ReadsTheBotchatDrainsShape()
    {
        Assert.True(AuditCommand.StartsPasses("src"));
        Assert.False(AuditCommand.StartsPasses("open"));
        // A multi-line draft or one holding a paste token is no command (CommandText null), so it is never refused.
        Assert.Null(new SubmittedLine("/code-audit\nmore", "/code-audit\nmore", [], "").CommandText);
    }

    [Fact]
    public async Task CodeAudit_ACommitScope_SaysItsNotice_AndWithGitLibOff_NamesTheChangeWithoutTheCall()
    {
        // 2026-11-25, /code-audit commit: GitLib tools is off by default, so the directive names the change but never a tool the turn lacks.
        AuditFixture(Line("/code-audit commit HEAD"), Key(Keys.Escape), Line("/exit"));
        _settings.Update(d => { d.CodeAuditPasses = 1; d.GitLibTools = false; });   // the fixture opts in
        GitAccessTests.Init(AuditRoot);
        string sha = GitAccessTests.CommitFile(AuditRoot, "src/a.cs", AuditSource, "first");
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.EnqueueText("Pass 1.");

        string output = await RunAsync();

        string shortSha = sha[..NeonSidekick.Git.GitAccess.ShortShaLength];
        Assert.Contains($"{AuditText.Glyph} HEAD is {shortSha}.", output);
        Assert.Contains($"- The change is commit {shortSha}.\n", _chat.Requests[0][0].Text);
        Assert.DoesNotContain("gitlib_diff with", _chat.Requests[0][0].Text);
    }
}
