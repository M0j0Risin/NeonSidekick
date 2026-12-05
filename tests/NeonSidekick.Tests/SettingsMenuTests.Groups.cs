using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/settings</c>' Client, Servers and Voice groups (2026-10-10, the user's pick, <c>/tools</c>' Database and Media shape): Chat (General
/// until later that day), Sessions and Botchat on a second strip under Client, the six server tabs
/// (Common and Http the LLM tab until later that day) under Servers, TTS and STT under Voice; ←/→ walk every tab in the old order, Tab and Shift+Tab step past a group,
/// a group's pickers are titled under it, and a row opened by name lands on its tab inside its group.
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public void TheStrip_AndItsGroups_ArePinned()
    {
        Assert.Equal(["Client", "Servers", "Advisors", "Plans", "Voice", "Layout"], SettingsMenu.StripTitles);   // Toolbars a root tab, last, since 2026-11-29 (the user's ask and pick); Client since later on 2026-10-10 (the user's pick); Advisors before Voice later still (the user's order); Automation between them since 2026-10-21 (the user's ask)
        Assert.Equal(
            [
                [SettingsTab.Chat, SettingsTab.Sessions, SettingsTab.WebUi, SettingsTab.BotChat],   // Web UI since 2026-10-14, before Botchat since 2026-11-29; Toolbars here 2026-11-21..29
                [SettingsTab.Common, SettingsTab.SelfHosted, SettingsTab.Embedded, SettingsTab.Docker, SettingsTab.Anthropic, SettingsTab.OpenAI],   // Embedded before Http, renamed Self-hosted (2026-12-04, the user's asks)
                [SettingsTab.Advisors],
                [SettingsTab.Plans],   // 2026-10-21: plan mode's gap review, the Ralph loop and code audits, off Common
                [SettingsTab.Tts, SettingsTab.Stt],
                [SettingsTab.Layout],   // a root tab, last (2026-11-29)
            ],
            SettingsMenu.StripTabs);
        Assert.Equal(Enum.GetValues<SettingsTab>(), SettingsMenu.StripTabs.SelectMany(t => t));   // every tab once, in the arrows' order

        Assert.Equal((1, 1), SettingsMenu.PlaceOf(SettingsTab.SelfHosted));   // right after Common since 2026-10-10 (after Embedded for part of 2026-12-04, then back, the user's change of mind)
        Assert.Equal((1, 2), SettingsMenu.PlaceOf(SettingsTab.Embedded));
        Assert.Equal([SettingsTab.SelfHosted, SettingsTab.Anthropic], SettingsMenu.DividerBefore.Order());   // Common │ Self-hosted · Embedded · Docker │ Anthropic · OpenAI
        Assert.Equal((1, 5), SettingsMenu.PlaceOf(SettingsTab.OpenAI));
        Assert.Equal((4, 1), SettingsMenu.PlaceOf(SettingsTab.Stt));   // Voice fifth since 2026-10-21 (Plans before it, Automation until 2026-12-05)
        Assert.Equal((3, 0), SettingsMenu.PlaceOf(SettingsTab.Plans));
        Assert.False(SettingsMenu.IsGroup(3));   // a plain tab, as Advisors
        Assert.Equal(SettingsMenu.Title, SettingsMenu.GroupCrumb(SettingsTab.Plans));
        Assert.Equal((0, 1), SettingsMenu.PlaceOf(SettingsTab.Sessions));   // Chat, Sessions, Web UI, Botchat: the user's order (Web UI before Botchat since 2026-11-29)
        Assert.Equal((0, 2), SettingsMenu.PlaceOf(SettingsTab.WebUi));
        Assert.Equal((0, 3), SettingsMenu.PlaceOf(SettingsTab.BotChat));
        Assert.Equal((5, 0), SettingsMenu.PlaceOf(SettingsTab.Layout));   // a root tab, last (2026-11-29, the user's ask and pick); Client's last from 2026-11-21
        Assert.False(SettingsMenu.IsGroup(5));
        Assert.Equal(SettingsMenu.Title, SettingsMenu.GroupCrumb(SettingsTab.Layout));
        Assert.Equal(SettingsMenu.LayoutTabTitle, SettingsMenu.TabTitles[(int)SettingsTab.Layout]);
        Assert.Equal("Layout", SettingsMenu.LayoutTabTitle);   // "Toolbars" until 2026-12-05
        Assert.Equal((2, 0), SettingsMenu.PlaceOf(SettingsTab.Advisors));
        Assert.Equal(SettingsTab.Docker, SettingsMenu.TabAt(1, 3));
        Assert.Equal(SettingsTab.Advisors, SettingsMenu.TabAt(2, -1));   // a plain tab's sub (none) is its one tab
        Assert.True(SettingsMenu.IsGroup(0));
        Assert.True(SettingsMenu.IsGroup(1));
        Assert.False(SettingsMenu.IsGroup(2));
        Assert.False(SettingsMenu.IsGroup(3));   // Plans (Automation until 2026-12-05), a plain tab (2026-10-21)
        Assert.True(SettingsMenu.IsGroup(4));   // Voice

        Assert.Equal(SettingsMenu.Title + " › Servers", SettingsMenu.GroupCrumb(SettingsTab.Anthropic));
        Assert.Equal(SettingsMenu.Title + " › Servers", SettingsMenu.GroupCrumb(SettingsTab.SelfHosted));
        Assert.Equal(SettingsMenu.Title + " › Voice", SettingsMenu.GroupCrumb(SettingsTab.Tts));
        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.BotChat));
        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.Chat));
        Assert.Equal(SettingsMenu.Title, SettingsMenu.GroupCrumb(SettingsTab.Advisors));
    }

    [Fact]
    public async Task OnThePane_TheServersTab_ShowsTheSecondStrip_TheArrowsWalkIt_TabStepsPast()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Tab);                       // Servers, on Common
        Push(Keys.Tab);                       // Advisors (before Voice since later on 2026-10-10, the user's order)
        Push(Keys.Tab);                       // Plans (Automation until 2026-12-05; 2026-10-21, the user's ask: between Advisors and Voice)
        Push(Keys.Tab);                       // Voice, on TTS
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("\n" + Head(SettingsTab.Common) + "\n \n" + MenuLayout.Heading("Connection", 120) + "\n▸ LLM URL ", Output);   // whole names: no row starts "Common " (2026-10-10)
        Assert.EndsWith(" │ ↳ Common │ Self-hosted · Embedded · Docker │ Anthropic · OpenAI ", Head(SettingsTab.Common));   // the dividers since 2026-12-04 (the user's ask)
        Assert.Contains(" │ ↳ Common │ Self-hosted · Embedded · Docker │ Anthropic · OpenAI ", Output);   // as the pane draws it
        Assert.Contains("\n" + Head(SettingsTab.Tts) + "\n \n" + MenuLayout.Heading("Text-to-speech", 120) + "\n▸ Output ", Output);   // headed since later on 2026-10-10
        Assert.EndsWith(" │ ↳ TTS · STT ", Head(SettingsTab.Tts));
        Assert.DoesNotContain("\n▸ Servers enabled", Output);   // Tab went past Embedded
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ShiftTab_ComesBackToTheServersTabLastShown()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Docker);                   // Sessions, Web UI, Botchat, Common, Self-hosted, Embedded, Docker
        Push(Keys.Tab, Keys.ShiftTab);              // Advisors, then Servers again — on Docker
        Push(Keys.Enter, Keys.Escape, Keys.Escape); // Docker's first row: the group's crumb on its page

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(GroupBreadcrumb(SettingsTab.Docker, SettingsMenu.FieldName(SettingsMenu.TabFields[(int)SettingsTab.Docker][0])), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AServersRowsPicker_IsTitledUnderTheGroup_AndItSaves()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.SelfHosted);
        Push(Keys.Enter, Keys.Down, Keys.Enter);   // LLM server scan mode, the Self-hosted tab's first row (Http's from 2026-10-10; the LLM tab's before): remote
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("lan", _settings.Current.LlmScanMode);
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.SelfHosted, "LLM server scan mode")) + "\n", Output);
        Assert.DoesNotContain(Breadcrumb("LLM server scan mode"), Output.Replace(GroupBreadcrumb(SettingsTab.SelfHosted, "LLM server scan mode"), ""));
        Assert.Equal(SettingsMenu.Title, menu.Root);   // put back after the edit
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ARowOpenedByName_LandsOnItsTabInsideItsGroup()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape, Keys.Escape);           // the OpenAI API page, then the list

        await menu.ShowAsync(CancellationToken.None, midTurn: false, open: SettingsField.OpenAIApi);

        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.OpenAI, "OpenAI API enabled")) + "\n", Output);
        Assert.Contains("\n" + Head(SettingsTab.OpenAI) + "\n", Output);   // the list under it, on OpenAI's rows (the status line says the page kept the value)
        Assert.Contains("\n▸ OpenAI API ", Output);
        pane.Dispose();
    }
}
