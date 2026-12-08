using NeonSidekick.App;
using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Plan size limit</c> (2026-12-08, the user's ask and mockup): a typed row, 10,000 to 80,000 characters, first on Agents › Plans under a Plan
/// heading of its own; its band says when the loaded model's window cuts what a Ralph pass sends whole.
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public async Task ThePlanSizeLimitRow_IsTyped_TenToEightyThousand_OutOfRangeRefused()
    {
        _console.Profile.Width = 240;
        Assert.Equal("Plan size limit", SettingsMenu.FieldName(SettingsField.PlanSizeLimit));
        Assert.Equal("20,000 characters", SettingsMenu.FieldValue(SettingsField.PlanSizeLimit, new AppSettingsData(), _settings.ProfileDirectory));
        Assert.Equal("45,000 characters", SettingsMenu.FieldValue(SettingsField.PlanSizeLimit, new AppSettingsData { PlanSizeLimit = 45_000 }, _settings.ProfileDirectory));
        Assert.Equal("20000", SettingsMenu.EditableValue(SettingsField.PlanSizeLimit, new AppSettingsData()));
        Assert.Equal("must be 10,000 to 80,000 characters", SettingsMenu.PlanSizeLimitRangeError);
        Assert.False(SettingsMenu.IsToggle(SettingsField.PlanSizeLimit) || SettingsMenu.IsLlmField(SettingsField.PlanSizeLimit));
        Assert.Equal("20,000 characters", HelpLocation.Default(SettingsField.PlanSizeLimit));   // the band's Default: line

        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Plans);                // its first row
        Push(Keys.Enter);
        foreach (var _ in "20000")
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("9000");
        Push(Keys.Enter);                       // refused
        Push(Keys.Enter);
        foreach (var _ in "20000")
        {
            Push(Keys.Backspace);
        }

        _console.Input.PushText("30,000");      // its commas are fine
        Push(Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));
        pane.Dispose();
        Assert.Equal(30_000, _settings.Current.PlanSizeLimit);
        Assert.Contains("Plan size limit " + SettingsMenu.PlanSizeLimitRangeError + "; keeping 20000.", Output);
    }

    [Fact]
    public void ThePlanSizeLimitRow_LeadsThePlansTab_UnderAPlanHeading_BeforeGapReview()
    {
        Assert.Equal(SettingsField.PlanSizeLimit, SettingsMenu.TabFields[(int)SettingsTab.Plans][0]);
        var sections = SettingsMenu.TabSections[SettingsTab.Plans];
        Assert.Equal(("Plan", SettingsField.PlanSizeLimit), (sections[0].Title, sections[0].First));
        Assert.Equal("Gap review", sections[1].Title);
        Assert.Equal(SettingsField.PlanSizeLimit, SettingsMenu.SectionedField(SettingsMenu.TabFields[(int)SettingsTab.Plans], sections, 1));   // under its heading
    }

    [Fact]
    public void ThePlanSizeLimitBand_SaysWhenTheWindowCutsARalphPass()
    {
        _settings.Update(d => d.PlanSizeLimit = 80_000);
        _menu.ModelWindow = () => ("qwen", 32_768);
        string small = _menu.FieldFooter(SettingsField.PlanSizeLimit, _settings.Current).Text;
        Assert.StartsWith(SettingsMenu.PlainHelp(HelpSettings.Brief(SettingsField.PlanSizeLimit)), small);
        Assert.EndsWith(" On qwen's 32k context, a Ralph pass sends a plan whole only up to 32,768 characters; a longer one is read from its file.", small);

        _menu.ModelWindow = () => ("qwen", 262_144);
        Assert.DoesNotContain("On qwen", _menu.FieldFooter(SettingsField.PlanSizeLimit, _settings.Current).Text, StringComparison.Ordinal);

        _menu.ModelWindow = null;
        Assert.Equal(SettingsMenu.PlainHelp(HelpSettings.Brief(SettingsField.PlanSizeLimit)), _menu.FieldFooter(SettingsField.PlanSizeLimit, _settings.Current).Text);
        Assert.DoesNotContain("On qwen", _menu.FieldFooter(SettingsField.PlanGapPasses, _settings.Current).Text);   // that row alone
    }
}
