using NeonSidekick.App;
using NeonSidekick.Monitors;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Saved monitor setups (2026-11-30, feature idea #55, the user's design): what a capture holds, the steps a setup takes and their order, the
/// end state's "no screen" judgment, <c>back</c>, the Setups table's columns, the names, the list transforms, the headless forms with their undo,
/// and a step refused while the rest run — over <see cref="FakeMonitorSystem"/> (the LG ULTRAWIDE and the XG27UQDMS, both on DisplayPort-1).
/// </summary>
public sealed class MonitorSetupsTests
{
    private const string LgKey = "gsm7768-uid4353";
    private const string XgKey = "ausaa34-uid4355";
    private const string DellKey = "dela0b1-uid4357";

    private readonly FakeMonitorSystem _fake = new();
    private readonly MonitorActions _actions;

    public MonitorSetupsTests() => _actions = new MonitorActions(new MonitorCalls(_fake, retryGap: TimeSpan.Zero), settle: TimeSpan.Zero);

    private async Task<(MonitorState State, MonitorWords Words)> ReadAsync(AppSettingsData? effective = null)
    {
        var state = await _actions.ReadAllAsync(CancellationToken.None);
        return (state, MonitorsMenu.WordsFor(effective ?? new AppSettingsData(), state.Topology));
    }

    private static MonitorSetup Setup(string name, MonitorSetupLayout? layout, params (string Key, string Name, string Code)[] inputs) =>
        new(name, layout, inputs.Select(i => new MonitorSetupInput(i.Key, i.Name, i.Code)).ToList());

    private static MonitorInfo Of(MonitorState state, string target) => state.Topology.Monitors.Single(m => m.Target == target);

    [Fact]
    public async Task Capture_Extended_TheLayoutWithItsPrimary_AndEachInputRead()
    {
        var (state, words) = await ReadAsync();
        var capture = MonitorSetups.Capture(state, words, "desk");

        Assert.Equal("desk", capture.Setup.Name);
        Assert.Equal(new MonitorSetupLayout(MonitorSetups.ExtendKind, null, LgKey), capture.Setup.Layout);
        Assert.Equal([new MonitorSetupInput(LgKey, "LG ULTRAWIDE", "0f"), new MonitorSetupInput(XgKey, "XG27UQDMS", "0f")], capture.Setup.Inputs);
        Assert.Empty(capture.Skipped);
    }

    [Fact]
    public async Task Capture_Duplicated_LeavesTheSharedInputsOut_OnlyOne_NamesIt_AndAnUnreadOneIsSkipped()
    {
        _fake.Layout(MonitorLayout.Duplicate, null, validateOnly: false);
        var (dup, dupWords) = await ReadAsync();
        var duplicated = MonitorSetups.Capture(dup, dupWords, "mirror");
        Assert.Equal(new MonitorSetupLayout(MonitorSetups.DuplicateKind), duplicated.Setup.Layout);
        Assert.Empty(duplicated.Setup.Inputs);   // a duplicated monitor's input can't be switched
        Assert.Empty(duplicated.Skipped);

        _fake.Layout(MonitorLayout.Only, FakeMonitorSystem.Xg, validateOnly: false);
        var (only, onlyWords) = await ReadAsync();
        Assert.Equal(new MonitorSetupLayout(MonitorSetups.OnlyKind, XgKey), MonitorSetups.Capture(only, onlyWords, "solo").Setup.Layout);

        _fake.Layout(MonitorLayout.Extend, null, validateOnly: false);
        _fake.Of(FakeMonitorSystem.Xg).DdcFail = "No DDC/CI.";
        var (unread, unreadWords) = await ReadAsync();
        var skipped = MonitorSetups.Capture(unread, unreadWords, "desk");
        Assert.Equal([LgKey], skipped.Setup.Inputs.Select(i => i.Key));
        Assert.Equal([Of(unread, FakeMonitorSystem.Xg).Label], skipped.Skipped);
    }

    [Fact]
    public async Task Steps_TheLayoutFirst_ThenThePrimary_ThenTowardThisPc_AndAwayLast()
    {
        _fake.Of(FakeMonitorSystem.Xg).Input = 0x11;   // the XG on HDMI-1: another machine, by its cable
        var (state, words) = await ReadAsync();
        var setup = Setup("couch", new MonitorSetupLayout(MonitorSetups.ExtendKind, null, XgKey), (LgKey, "LG ULTRAWIDE", "11"), (XgKey, "XG27UQDMS", "0f"));

        var plan = MonitorSetups.Steps(setup, state, words);

        Assert.Equal(3, plan.Steps.Count);   // already extended: no Extend step
        Assert.Equal((MonitorLayout.Primary, FakeMonitorSystem.Xg), (plan.Steps[0].Layout, plan.Steps[0].Monitor!.Target));
        Assert.Equal(((byte?)0x0F, FakeMonitorSystem.Xg), (plan.Steps[1].Input, plan.Steps[1].Monitor!.Target));   // toward this PC
        Assert.Equal(((byte?)0x11, FakeMonitorSystem.Lg), (plan.Steps[2].Input, plan.Steps[2].Monitor!.Target));   // away, last
        Assert.All(plan.Steps, s => Assert.False(s.Return));
        Assert.Empty(plan.Missing);
        Assert.False(plan.LeavesNoScreen);   // the XG comes to this PC as the LG leaves
    }

    [Fact]
    public async Task Steps_WhatIsAlreadyTrue_IsLeftOut_AMissingMonitorIsNamed_AndAMovedCableStillMatches()
    {
        var (state, words) = await ReadAsync();
        var desk = Setup("desk", new MonitorSetupLayout(MonitorSetups.ExtendKind, null, LgKey), (LgKey, "LG ULTRAWIDE", "0f"));
        Assert.Empty(MonitorSetups.Steps(desk, state, words).Steps);
        Assert.True(MonitorSetups.Matches(desk, state, words));
        Assert.False(MonitorSetups.Matches(Setup("empty", null), state, words));   // holds nothing: never "now"

        var dell = Setup("dell", null, (DellKey, "DELL P2419H", "0f"), (XgKey, "XG27UQDMS", "11"));
        var plan = MonitorSetups.Steps(dell, state, words);
        Assert.Equal(["DELL P2419H"], plan.Missing);
        Assert.Equal([FakeMonitorSystem.Xg], plan.Steps.Select(s => s.Monitor!.Target));
        Assert.False(MonitorSetups.Matches(dell, state, words));

        var moved = Setup("moved", null, ("ausaa34-uid4999", "XG27UQDMS", "11"));   // the same model on another port
        var movedPlan = MonitorSetups.Steps(moved, state, words);
        Assert.Empty(movedPlan.Missing);
        Assert.Equal(((byte?)0x11, FakeMonitorSystem.Xg), (movedPlan.Steps.Single().Input, movedPlan.Steps.Single().Monitor!.Target));
    }

    [Fact]
    public async Task Steps_OnlyOneMonitor_IsTheLayoutStep_AndLeavesNoScreen_JudgesTheEnd()
    {
        var (state, words) = await ReadAsync();
        var solo = Setup("solo", new MonitorSetupLayout(MonitorSetups.OnlyKind, XgKey));
        var only = Assert.Single(MonitorSetups.Steps(solo, state, words).Steps);
        Assert.Equal((MonitorLayout.Only, FakeMonitorSystem.Xg), (only.Layout, only.Monitor!.Target));
        Assert.False(MonitorSetups.Steps(solo, state, words).LeavesNoScreen);

        var away = Setup("away", null, (LgKey, "LG ULTRAWIDE", "11"), (XgKey, "XG27UQDMS", "12"));
        Assert.True(MonitorSetups.Steps(away, state, words).LeavesNoScreen);
        var half = Setup("half", null, (LgKey, "LG ULTRAWIDE", "11"));
        Assert.False(MonitorSetups.Steps(half, state, words).LeavesNoScreen);
        var soloAway = Setup("solo-away", new MonitorSetupLayout(MonitorSetups.OnlyKind, XgKey), (XgKey, "XG27UQDMS", "11"));
        Assert.True(MonitorSetups.Steps(soloAway, state, words).LeavesNoScreen);   // the LG leaves the desktop, the XG another machine
    }

    [Fact]
    public async Task Back_SwitchesWhatShowsElsewhere_ToThisPcsInput_AndNamesOneWhoseIsNotKnown()
    {
        _fake.Of(FakeMonitorSystem.Lg).Input = 0x11;   // HDMI-1: the LG offers two DisplayPorts, so this PC's isn't guessed
        _fake.Of(FakeMonitorSystem.Xg).Input = 0x12;   // HDMI-2: the XG's one DisplayPort is
        var (state, words) = await ReadAsync();

        var back = MonitorSetups.Back(state, words);

        var step = Assert.Single(back.Steps);
        Assert.Equal(((byte?)0x0F, FakeMonitorSystem.Xg), (step.Input, step.Monitor!.Target));
        Assert.Equal([Of(state, FakeMonitorSystem.Lg).Label], back.Missing);
        Assert.False(back.LeavesNoScreen);

        var picked = new AppSettingsData { MonitorPcInputs = [LgKey + "/10"] };
        var (_, pickedWords) = await ReadAsync(picked);
        Assert.Equal([FakeMonitorSystem.Lg, FakeMonitorSystem.Xg], MonitorSetups.Back(state, pickedWords).Steps.Select(s => s.Monitor!.Target));
    }

    [Fact]
    public async Task Table_TheHeading_TheColumnsLinedUp_LeavesAlone_AndOneNotConnected()
    {
        var (state, words) = await ReadAsync();
        var desk = Setup("desk", new MonitorSetupLayout(MonitorSetups.ExtendKind, null, LgKey), (LgKey, "LG ULTRAWIDE", "0f"), (XgKey, "XG27UQDMS", "0f"));
        var couch = Setup("couch", new MonitorSetupLayout(MonitorSetups.OnlyKind, XgKey), (XgKey, "XG27UQDMS", "11"), (DellKey, "DELL P2419H", "0f"));

        var lines = MonitorSetups.Table([desk, couch], state, words, "COUCH", 120);

        Assert.Equal(MonitorText.SetupsHeading("desk", "couch"), lines[0]);
        Assert.Equal(5, lines.Count);
        string header = lines[1];
        Assert.StartsWith("  " + MonitorText.SetupColumn + "  ", header, StringComparison.Ordinal);
        Assert.Contains(MonitorText.NotConnectedHeader("DELL P2419H"), header);
        Assert.StartsWith("  back ", lines[2], StringComparison.Ordinal);
        Assert.StartsWith("  desk ", lines[3], StringComparison.Ordinal);
        Assert.Contains(MonitorText.ExtendedPrimaryCell("LG ULTRAWIDE"), lines[3]);
        Assert.Contains(MonitorText.OnlyCell("XG27UQDMS"), lines[4]);
        Assert.Contains("HDMI-1", lines[4]);
        Assert.Contains("DisplayPort-1", lines[4]);   // the DELL's input by its standard name, not connected

        // Every row's cells start where the header's do.
        foreach (string column in new[] { MonitorText.LayoutColumn, "LG ULTRAWIDE", "XG27UQDMS", MonitorText.NotConnectedHeader("DELL P2419H") })
        {
            int at = header.IndexOf(column, StringComparison.Ordinal);
            Assert.All(lines.Skip(2), row => Assert.True(row[at - 1] == ' ' && row[at] != ' ', column + " in: " + row));
        }

        Assert.Equal(MonitorSetups.Leaves, lines[3][header.IndexOf("DELL", StringComparison.Ordinal)].ToString());   // desk leaves the DELL alone
        Assert.Equal(MonitorSetups.Leaves, lines[4][header.IndexOf("LG ULTRAWIDE", StringComparison.Ordinal)].ToString());

        Assert.All(MonitorSetups.Table([desk, couch], state, words, null, 50), line => Assert.True(TextCells.Width(line) <= 50, line));
    }

    [Fact]
    public async Task Table_NothingSaved_IsTheBackRow_AndHowToSaveOne()
    {
        var (state, words) = await ReadAsync();
        var lines = MonitorSetups.Table(null, state, words, "gone", 120);
        Assert.Equal(MonitorText.SetupsHeading(null, null), lines[0]);
        Assert.StartsWith("  back ", lines[2], StringComparison.Ordinal);
        Assert.Equal(MonitorText.NoSetupsYet, lines[^1]);
        Assert.Equal(4, lines.Count);
    }

    [Fact]
    public void NameProblem_OneWord_NotReserved_NotTakenInAnyCase()
    {
        var saved = new[] { Setup("desk", null) };
        Assert.Null(MonitorSetups.NameProblem("desk-2_x", saved));
        Assert.Equal(MonitorText.SetupNameNeeded, MonitorSetups.NameProblem("  ", saved));
        Assert.Equal(MonitorText.SetupNameBad(MonitorSetups.MaxName), MonitorSetups.NameProblem("my desk", saved));
        Assert.Equal(MonitorText.SetupNameBad(MonitorSetups.MaxName), MonitorSetups.NameProblem(new string('a', MonitorSetups.MaxName + 1), saved));
        Assert.Null(MonitorSetups.NameProblem(new string('a', MonitorSetups.MaxName), saved));
        Assert.Equal(MonitorText.SetupNameReserved("Back"), MonitorSetups.NameProblem("Back", saved));
        Assert.Equal(MonitorText.SetupNameReserved("none"), MonitorSetups.NameProblem("none", saved));
        Assert.Equal(MonitorText.SetupNameTaken("DESK"), MonitorSetups.NameProblem("DESK", saved));
        Assert.Null(MonitorSetups.NameProblem("Desk", saved, except: "desk"));   // a rename to its own name in another case
    }

    [Fact]
    public void RenameDeleteMove_CarryTheProfileSetup_AndKeepTheOrder()
    {
        var list = new[] { Setup("desk", null), Setup("couch", null), Setup("game", null) };

        var renamed = MonitorSetups.Rename(list, "Desk", "desk", "work");
        Assert.Equal(["work", "couch", "game"], renamed.Setups!.Select(s => s.Name));
        Assert.Equal("work", renamed.Profile);
        Assert.Equal("couch", MonitorSetups.Rename(list, "couch", "desk", "work").Profile);

        var deleted = MonitorSetups.Delete(list, "couch", "COUCH");
        Assert.Equal(["desk", "game"], deleted.Setups!.Select(s => s.Name));
        Assert.Null(deleted.Profile);
        Assert.Equal("desk", MonitorSetups.Delete(list, "desk", "game").Profile);
        Assert.Null(MonitorSetups.Delete([Setup("desk", null)], null, "desk").Setups);   // none left: null, as the settings keep it

        Assert.Equal(["couch", "game", "desk"], MonitorSetups.Move(list, "desk", 5)!.Select(s => s.Name));
        Assert.Equal(["couch", "desk", "game"], MonitorSetups.Move(list, "couch", -1)!.Select(s => s.Name));
        Assert.Equal(["desk", "couch", "game"], MonitorSetups.Move(list, "nope", 1)!.Select(s => s.Name));

        Assert.Equal(["desk", "couch", "game"], MonitorSetups.Save(list, Setup("couch", new MonitorSetupLayout("duplicate"))).Select(s => s.Name));
        Assert.Equal(["desk", "couch", "game", "tv"], MonitorSetups.Save(list, Setup("tv", null)).Select(s => s.Name));
    }

    [Fact]
    public void Merge_AddsByName_KeepsOrReplacesTheSameName_AndCopiesTheProfileSetupWhenItIsThere()
    {
        var mine = new[] { Setup("desk", null, (LgKey, "LG ULTRAWIDE", "0f")), Setup("couch", null) };
        var theirs = new[] { Setup("desk", null, (LgKey, "LG ULTRAWIDE", "11")), Setup("couch", null), Setup("game", null) };

        var kept = MonitorSetups.Merge(theirs, "game", mine, null, overwrite: false);
        Assert.Equal(["desk", "couch", "game"], kept.Setups!.Select(s => s.Name));
        Assert.Equal("0f", kept.Setups![0].Inputs[0].Code);   // mine kept
        Assert.Equal((1, 0), (kept.Added, kept.Replaced));
        Assert.Equal(["desk"], kept.Kept);   // couch alike: neither
        Assert.Equal("game", kept.Profile);   // mine had none

        var over = MonitorSetups.Merge(theirs, "game", mine, "couch", overwrite: true);
        Assert.Equal("11", over.Setups![0].Inputs[0].Code);
        Assert.Equal((1, 1), (over.Added, over.Replaced));
        Assert.Empty(over.Kept);
        Assert.Equal("game", over.Profile);

        Assert.Equal("couch", MonitorSetups.Merge(theirs, "game", mine, "couch", overwrite: false).Profile);   // mine kept without overwrite
        Assert.Null(MonitorSetups.Merge([], "gone", null, null, overwrite: true).Profile);   // not there after the merge
    }

    private static void Said(string line, bool failed, (IReadOnlyList<string> Lines, bool Failed) got)
    {
        Assert.Equal(line, Assert.Single(got.Lines));
        Assert.Equal(failed, got.Failed);
    }

    private Task<(IReadOnlyList<string> Lines, bool Failed)> Headless(AppSettingsData effective, string line) =>
        SidekickApp.MonitorLinesAsync(_actions, effective, line, apply => apply(effective), CancellationToken.None);

    [Fact]
    public async Task Headless_SaveUseUndo_ProfileRenameDelete_AsTheScreenRunsThem_AskingNothing()
    {
        var effective = new AppSettingsData();

        var saved = await Headless(effective, "save desk");
        Assert.False(saved.Failed);
        Assert.Equal(MonitorText.SetupSaved("desk", MonitorText.ExtendedPrimaryCell("LG ULTRAWIDE"), 2, []), saved.Lines[0]);
        Assert.Equal("desk", Assert.Single(effective.MonitorSetups!).Name);
        Said(MonitorText.SetupNameTaken("DESK"), true, await Headless(effective, "save DESK"));

        await Headless(effective, "1 input hdmi-1");
        var used = await Headless(effective, "use desk");
        Assert.False(used.Failed);
        Assert.StartsWith(MonitorText.Glyph + " desk: ", used.Lines[0], StringComparison.Ordinal);
        Assert.Equal(["input A:4353 11", "input A:4353 0F"], _fake.Changes);
        Assert.Equal(MonitorText.AlreadyShowing("desk"), (await Headless(effective, "use desk")).Lines[0]);

        var undone = await Headless(effective, "undo");
        Assert.False(undone.Failed);
        Assert.StartsWith(MonitorText.Glyph + " " + MonitorText.UndoName + ": ", undone.Lines[0], StringComparison.Ordinal);
        Assert.Equal(["input A:4353 11", "input A:4353 0F", "input A:4353 11"], _fake.Changes);
        Said(MonitorText.NothingToUndo, true, await Headless(effective, "undo"));   // one level

        var list = await Headless(effective, "list");
        Assert.Contains(MonitorText.SetupsHeading(null, null), list.Lines);   // the LG on HDMI-1: desk isn't showing
        Assert.Contains(list.Lines, l => l.StartsWith("  desk ", StringComparison.Ordinal));
        var now = await _actions.ReadAllAsync(CancellationToken.None);
        Assert.Equal(MonitorSetups.Table(effective.MonitorSetups, now, MonitorsMenu.WordsFor(effective, now.Topology), null, MonitorSetupRun.PlainWidth), (await Headless(effective, "use")).Lines);

        Said(MonitorText.NoSuchSetup("couch", ["desk"]), true, await Headless(effective, "use couch"));
        Said(MonitorText.UseNoneRefused, true, await Headless(effective, "use none"));

        Assert.Equal(MonitorText.ProfileSetupNow(null), (await Headless(effective, "profile")).Lines[0]);
        Assert.Equal(MonitorText.ProfileSetupNow("desk"), (await Headless(effective, "profile Desk")).Lines[0]);
        Assert.Equal("desk", effective.MonitorProfileSetup);
        Assert.Equal(MonitorText.ProfileBackRefused, (await Headless(effective, "profile back")).Lines[0]);

        Assert.Equal(MonitorText.SetupRenamed("desk", "work", profile: true), (await Headless(effective, "rename desk work")).Lines[0]);
        Assert.Equal(("work", "work"), (effective.MonitorSetups!.Single().Name, effective.MonitorProfileSetup));

        Assert.Equal(MonitorText.SetupDeleted("work"), (await Headless(effective, "delete work")).Lines[0]);   // headless: no question
        Assert.Null(effective.MonitorSetups);
        Assert.Null(effective.MonitorProfileSetup);
        Assert.Equal(["input A:4353 11", "input A:4353 0F", "input A:4353 11"], _fake.Changes);   // the edits changed no monitor
    }

    [Fact]
    public async Task Headless_Back_SwitchesTowardThisPc_ThenSaysEveryMonitorShowsIt_AndUndoPutsItBack()
    {
        var effective = new AppSettingsData();
        _fake.Of(FakeMonitorSystem.Xg).Input = 0x12;

        var back = await Headless(effective, "back");
        Assert.False(back.Failed);
        Assert.Equal(["input A:4355 0F"], _fake.Changes);
        Assert.Equal(MonitorText.AllShowThisPc, (await Headless(effective, "use back")).Lines[0]);

        await Headless(effective, "undo");
        Assert.Equal(["input A:4355 0F", "input A:4355 12"], _fake.Changes);
    }

    [Fact]
    public async Task ApplySetup_AStepRefused_IsNamed_AndTheRestStillRun()
    {
        var (state, words) = await ReadAsync();
        var away = Setup("away", null, (LgKey, "LG ULTRAWIDE", "11"), (XgKey, "XG27UQDMS", "12"));
        var plan = MonitorSetups.Steps(away, state, words);
        _fake.Of(FakeMonitorSystem.Lg).DdcFail = "No DDC/CI.";

        var (line, failed, ran) = await MonitorSetupRun.RunAsync(_actions, "away", plan, state, words, recordUndo: true, back: false, null, CancellationToken.None);

        Assert.True(ran);
        Assert.False(failed);   // one step ran
        Assert.Equal(["input A:4355 12"], _fake.Changes);
        Assert.StartsWith(MonitorText.Glyph + " away: ", line, StringComparison.Ordinal);
        Assert.Contains(MonitorText.StepRefused(Of(state, FakeMonitorSystem.Lg).Label, "No DDC/CI."), line);   // the refused one named
    }

    [Fact]
    public async Task RunAsync_LeavingNoScreen_AsksFirst_AndANoChangesNothing()
    {
        var (state, words) = await ReadAsync();
        var away = Setup("away", null, (LgKey, "LG ULTRAWIDE", "11"), (XgKey, "XG27UQDMS", "12"));
        var plan = MonitorSetups.Steps(away, state, words);
        string? asked = null;

        var (line, failed, ran) = await MonitorSetupRun.RunAsync(_actions, "away", plan, state, words, recordUndo: true, back: false,
            (question, _) => { asked = question; return Task.FromResult(false); }, CancellationToken.None);

        Assert.Equal(MonitorText.SetupLeavesNoScreen("away"), asked);
        Assert.Equal((MonitorText.SetupNotApplied("away"), false, false), (line, failed, ran));
        Assert.Empty(_fake.Changes);
        Assert.Null(_actions.TakeUndo());   // nothing ran, nothing to undo
    }

    /// <summary>
    /// <c>undo</c>'s plan reads the record without taking it (2026-12-03, the review's #3): a stop before the steps keeps it for another try, and the
    /// run takes it as it applies.
    /// </summary>
    [Fact]
    public async Task Undo_ThePlanKeepsTheRecord_UntilTheRunApplies()
    {
        var (state, words) = await ReadAsync();
        var away = Setup("away", null, (XgKey, "XG27UQDMS", "12"));
        await MonitorSetupRun.RunAsync(_actions, "away", MonitorSetups.Steps(away, state, words), state, words, recordUndo: true, back: false, null, CancellationToken.None);
        var record = _actions.UndoRecord;
        Assert.NotNull(record);

        (state, words) = await ReadAsync();
        var (name, plan, _, error, undo) = MonitorSetupRun.PlanFor(new MonitorArgs(MonitorVerb.Undo), new Settings.AppSettingsData(), _actions, state, words);
        Assert.Null(error);
        Assert.Same(record, undo);
        Assert.Same(record, _actions.UndoRecord);   // planned, not taken

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            MonitorSetupRun.RunAsync(_actions, name, plan!, state, words, recordUndo: false, back: false, null, new CancellationToken(true), undo));
        Assert.Same(record, _actions.UndoRecord);   // a stop keeps it

        await MonitorSetupRun.RunAsync(_actions, name, plan!, state, words, recordUndo: false, back: false, null, CancellationToken.None, undo);
        Assert.Null(_actions.UndoRecord);   // applied: taken
    }
}
