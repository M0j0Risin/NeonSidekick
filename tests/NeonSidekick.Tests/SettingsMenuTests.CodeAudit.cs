using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The code audit's six rows (2026-10-18; seven since 2026-10-21, the stop tone; eight since 2026-11-17, low keeps streak): the Code audit section of Servers › Common after Plan mode, their values and editors.</summary>
public partial class SettingsMenuTests
{
    [Fact]
    public void TheCodeAuditRows_AreASectionAfterGapReview_LabeledLLM()
    {
        var automation = SettingsMenu.TabFields[(int)SettingsTab.Plans].ToList();   // Servers › Common until 2026-10-21
        Assert.Equal(automation.IndexOf(SettingsField.PlanGapStopTone) + 1, automation.IndexOf(SettingsField.CodeAuditPasses));   // right after Gap review since 2026-12-05 (the user's order; the Ralph loop's seven rows between from later on 2026-10-18)
        var section = SettingsMenu.TabSections[SettingsTab.Plans].Single(s => s.Title == "Code audit");
        Assert.Equal(SettingsField.CodeAuditPasses, section.First);
        Assert.Equal(
            ["Code audit max passes", "Code audit clean streak", "Code audit low keeps streak", "Code audit ask user", "Code audit focus", "Code audit web research", "Code audit pass tool calls", "Code audit stop tone"],
            new[] { SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditLowKeepsStreak, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus, SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls, SettingsField.CodeAuditStopTone }.Select(SettingsMenu.FieldName));
        Assert.True(SettingsMenu.IsToggle(SettingsField.CodeAuditAskUser));
        Assert.True(SettingsMenu.IsToggle(SettingsField.CodeAuditWebResearch));
        Assert.True(SettingsMenu.IsToggle(SettingsField.CodeAuditLowKeepsStreak));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.CodeAuditPasses));
    }

    [Fact]
    public void TheLowKeepsStreakRow_IsAToggle_OffByDefault()
    {
        // 2026-11-17, phase 3 of the gap and audit improvements: the shadow rule adopted behind a toggle, off by default.
        Assert.False(new AppSettingsData().CodeAuditLowKeepsStreak);
        Assert.True(SettingsMenu.IsToggle(SettingsField.CodeAuditLowKeepsStreak));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.CodeAuditLowKeepsStreak, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.CodeAuditLowKeepsStreak, new AppSettingsData { CodeAuditLowKeepsStreak = true }, _settings.ProfileDirectory));
    }

    [Fact]
    public void TheCodeAuditRows_DefaultsAndValues()
    {
        var data = new AppSettingsData();
        Assert.Equal((50, 1, true, false, 40), (data.CodeAuditPasses, data.CodeAuditCleanPasses, data.CodeAuditAskUser, data.CodeAuditWebResearch, data.CodeAuditPassToolCalls));
        Assert.Equal(NeonSidekick.Audits.AuditFocus.Dimensions, data.CodeAuditFocus);
        Assert.Equal("50 passes", SettingsMenu.FieldValue(SettingsField.CodeAuditPasses, data, _settings.ProfileDirectory));   // 50 since 2026-12-05 (the user's ask; 5 until then)
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.CodeAuditAskUser, data, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.CodeAuditWebResearch, data, _settings.ProfileDirectory));
        Assert.Equal("40 tool calls", SettingsMenu.FieldValue(SettingsField.CodeAuditPassToolCalls, data, _settings.ProfileDirectory));
        Assert.Equal("no budget", SettingsMenu.ToolCallBudget(0));
        // The focus row's three forms, a null focus read as all.
        Assert.Equal("all", SettingsMenu.CodeAuditFocusValue(data.CodeAuditFocus));
        Assert.Equal("all", SettingsMenu.CodeAuditFocusValue(null));
        Assert.Equal("security, tests", SettingsMenu.CodeAuditFocusValue(["tests", "security"]));
        Assert.Equal("4 of 5", SettingsMenu.CodeAuditFocusValue(["security", "correctness", "performance", "tests"]));
        // The ranges are the plan gap loop's own.
        Assert.Equal((AppSettingsData.MinPlanGapPasses, AppSettingsData.MaxPlanGapPasses), (AppSettingsData.MinCodeAuditPasses, AppSettingsData.MaxCodeAuditPasses));
        Assert.Equal((AppSettingsData.MinPlanGapCleanPasses, AppSettingsData.MaxPlanGapCleanPasses), (AppSettingsData.MinCodeAuditCleanPasses, AppSettingsData.MaxCodeAuditCleanPasses));
    }

    [Fact]
    public void TheFocusChecklist_HasAllAndDefault_NoNone()
    {
        Assert.Equal([SettingsMenu.SelectAllButton, SettingsMenu.DefaultsButton], SettingsMenu.CodeAuditFocusButtons.Select(b => b.Title));
        Assert.DoesNotContain("none", SettingsMenu.CodeAuditFocusKeys);
    }

    [Fact]
    public async Task TheFocusChecklist_FlipsADimension()
    {
        Down((int)SettingsField.CodeAuditFocus);
        Push(Keys.Enter, Keys.Enter, Keys.Escape, Keys.Escape);   // open, flip security off, leave the checklist, leave

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["correctness", "performance", "maintainability", "tests"], _settings.Current.CodeAuditFocus);
    }

    [Fact]
    public async Task TheFocusChecklist_RefusesToUntickTheLast()
    {
        _settings.Update(d => d.CodeAuditFocus = ["security"]);
        Down((int)SettingsField.CodeAuditFocus);
        Push(Keys.Enter, Keys.Enter, Keys.Escape, Keys.Escape);

        await _menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["security"], _settings.Current.CodeAuditFocus);
        Assert.Contains(SettingsMenu.CodeAuditFocusLastError, Output);
    }

    [Theory]
    [InlineData(SettingsField.CodeAuditPasses, "101")]
    [InlineData(SettingsField.CodeAuditCleanPasses, "0")]
    [InlineData(SettingsField.CodeAuditPassToolCalls, "501")]
    public async Task TheTypedRows_RefuseOutOfRange(SettingsField field, string typed)
    {
        Down((int)field);
        Push(Keys.Enter);
        Backspace(5);
        Push([.. typed.Select(Keys.Char), Keys.Enter, Keys.Escape]);

        await _menu.ShowAsync(CancellationToken.None);

        string error = field switch
        {
            SettingsField.CodeAuditPasses => SettingsMenu.CodeAuditPassesRangeError,
            SettingsField.CodeAuditCleanPasses => SettingsMenu.CodeAuditCleanPassesRangeError,
            _ => SettingsMenu.CodeAuditPassToolCallsRangeError,
        };
        Assert.Contains(SettingsMenu.FieldName(field) + " " + error, Output);
    }
}
