using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Monitors;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Saved monitor setups on the screen (2026-11-30, feature idea #55): the typed forms with their question, the profile's setup at start and on
/// a switch, the pane's Setups tab, and <c>monitor_setup</c> — over <see cref="FakeMonitorSystem"/> (the LG ULTRAWIDE and the XG27UQDMS).
/// </summary>
public partial class ChatScreenTests
{
    private const string SetupLgKey = "gsm7768-uid4353";
    private const string SetupXgKey = "ausaa34-uid4355";

    // A setup with the LG on HDMI-1: another machine's, the XG still this PC's.
    private static MonitorSetup LgAway(string name = "desk") => new(name, null, [new MonitorSetupInput(SetupLgKey, "LG ULTRAWIDE", "11")]);

    [Fact]
    public async Task MonitorSetup_SaveUseUndoListDelete_Typed_TheDeleteAsks()
    {
        var fake = MonitorsFixture(pane: false);
        PushLine("/monitors save desk");
        PushLine("/monitors 1 input hdmi-1");
        PushLine("/monitors use desk");
        PushLine("/monitors undo");
        PushLine("/monitors list");
        PushLine("/monitors profile desk");
        PushLine("/monitors delete desk");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(MonitorText.SetupSaved("desk", MonitorText.ExtendedPrimaryCell("LG ULTRAWIDE"), 2, []), output);
        Assert.Equal(["input A:4353 11", "input A:4353 0F", "input A:4353 11"], fake.Changes);
        Assert.Contains(MonitorText.Glyph + " desk: ", output);
        Assert.Contains(MonitorText.Glyph + " " + MonitorText.UndoName + ": ", output);
        Assert.Contains(MonitorText.SetupsHeading(null, null), output);   // the list's block: desk not showing after the undo
        Assert.Contains(MonitorText.ProfileSetupNow("desk"), output);
        Assert.Contains(MonitorText.DeleteQuestion("desk", profile: true), output);
        Assert.Contains(MonitorText.SetupDeleted("desk"), output);
        Assert.Null(_settings.Current.MonitorSetups);
        Assert.Null(_settings.Current.MonitorProfileSetup);
    }

    [Fact]
    public async Task MonitorSetup_ThatLeavesNoScreen_Asks_AndANoChangesNothing()
    {
        var fake = MonitorsFixture(pane: false);
        _settings.Update(d => d.MonitorSetups = [new("away", null, [new MonitorSetupInput(SetupLgKey, "LG ULTRAWIDE", "11"), new MonitorSetupInput(SetupXgKey, "XG27UQDMS", "12")])]);
        PushLine("/monitors use away");
        PushLine("n");
        PushLine("/monitors delete away");
        PushLine("n");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(MonitorText.SetupLeavesNoScreen("away"), output);
        Assert.Contains(MonitorText.SetupNotApplied("away"), output);
        Assert.Empty(fake.Changes);
        Assert.Equal("away", Assert.Single(_settings.Current.MonitorSetups!).Name);   // the delete's no keeps it
    }

    [Fact]
    public async Task MonitorSetup_TheProfilesSetup_IsAppliedAtStart_OnceIdle()
    {
        var fake = MonitorsFixture(pane: false);
        _settings.Update(d => { d.MonitorSetups = [LgAway()]; d.MonitorProfileSetup = "desk"; });
        GatedSteps(Shown(MonitorText.Glyph + " desk: ", input => PushLine(input, "/exit")));   // run behind the line, its notice printed once idle

        string output = await RunAsync();

        Assert.Equal(["input A:4353 11"], fake.Changes);
        Assert.Contains(MonitorText.Glyph + " desk: ", output);
    }

    [Fact]
    public async Task MonitorSetup_AProfileSwitch_AppliesTheLoadedProfilesSetup_AndOneNotSavedSaysSo()
    {
        var fake = MonitorsFixture(pane: false);
        Profiles.Create(_dir, "work", new AppSettingsData { ShortcutOffered = true, MonitorSetups = [LgAway("couch")], MonitorProfileSetup = "couch" });
        Profiles.Create(_dir, "home", new AppSettingsData { ShortcutOffered = true, MonitorProfileSetup = "gone" });
        GatedSteps(
            Now(Line("/profile work")),
            (() => fake.Changes.Count > 0, input => PushLine(input, "/profile home")),
            Shown(MonitorText.ProfileSetupMissing("gone"), input => PushLine(input, "/exit")));

        string output = await RunAsync();

        Assert.Equal(["input A:4353 11"], fake.Changes);
        Assert.Contains(MonitorText.Glyph + " couch: ", output);
        Assert.Contains(MonitorText.ProfileSetupMissing("gone"), output);
    }

    [Fact]
    public async Task MonitorsPane_TheSetupsTab_EnterApplies_AndPMakesItThisProfiles()
    {
        var fake = MonitorsFixture(pane: true);
        _settings.Update(d => d.MonitorSetups = [LgAway()]);
        GatedSteps(
            Now(Line("/monitors")),
            Shown(MonitorText.SaveSetupRow, input => input.Push(Keys.Down, Keys.Down, Keys.Char('p'))),   // the save row, back, desk
            (() => _settings.Current.MonitorProfileSetup is not null, input => input.Push(Keys.Enter)),
            Now(input =>
            {
                Until(() => fake.Changes.Count > 0);   // the setup runs once the pane closes
                PushLine(input, "/exit");
            }));

        string output = await RunAsync();

        Assert.Equal("desk", _settings.Current.MonitorProfileSetup);
        Assert.Equal(["input A:4353 11"], fake.Changes);
        Assert.Contains(MonitorText.SetupsKeys, output);
    }

    [Fact]
    public async Task MonitorSetupTool_ListsAndAsks_AndItsPlanTwinOnlyLists()
    {
        var fake = new FakeMonitorSystem();
        using var board = new MonitorBoard(fake, quick: true);
        var effective = new AppSettingsData { MonitorSetups = [LgAway()] };
        string? asked = null;
        bool? answer = false;
        var tools = ChatScreen.MonitorTools(board, () => effective, (question, _) => { asked = question; return Task.FromResult(answer); });
        var setup = tools.Single(t => t.Name == MonitorSetupTool.ToolName);

        string list = (string)(await setup.InvokeAsync(new() { ["action"] = "list" }))!;
        Assert.Contains(MonitorText.SetupsHeading(null, null), list);
        Assert.Contains("  desk ", list);
        Assert.Equal(MonitorText.SetupToolNeedsName, await setup.InvokeAsync(new() { ["action"] = "use" }));
        Assert.StartsWith("Error: " + MonitorText.NoSuchSetup("couch", ["desk"]), (string)(await setup.InvokeAsync(new() { ["action"] = "use", ["setup"] = "couch" }))!, StringComparison.Ordinal);

        await setup.InvokeAsync(new() { ["action"] = "use", ["setup"] = "desk" });
        Assert.Equal(MonitorText.SetupToolQuestion("desk", leavesNoScreen: false), asked);
        Assert.Empty(fake.Changes);   // a no
        answer = true;
        await setup.InvokeAsync(new() { ["action"] = "use", ["setup"] = "desk" });
        Assert.Equal(["input A:4353 11"], fake.Changes);

        var twin = (IListOnlyTwin)((IListOnlyTwin)setup).AsListOnly();
        Assert.NotNull(twin.Refusal(new Dictionary<string, object?> { ["action"] = "use", ["setup"] = "desk" }));
        Assert.Null(twin.Refusal(new Dictionary<string, object?> { ["action"] = "list" }));
        Assert.Equal(twin.Refusal(new Dictionary<string, object?> { ["action"] = "back" }), await ((Microsoft.Extensions.AI.AIFunction)twin).InvokeAsync(new() { ["action"] = "back" }));
        Assert.Equal(["input A:4353 11"], fake.Changes);   // the twin's use ran nothing
    }
}
