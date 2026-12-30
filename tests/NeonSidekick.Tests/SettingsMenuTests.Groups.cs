using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/settings</c>' Client, Local, Frontier and Agents groups (2026-12-06, the user's asks: Servers split into the servers you run and the
/// hosted APIs, its Model tab second under Client, Advisors and Plans grouped; Client, Servers and Voice from 2026-10-10, the user's pick,
/// <c>/tools</c>' Database and Media shape): every root tab a group with its tabs on a second strip; ←/→ walk every tab, Tab and Shift+Tab
/// step past a group, a group's pickers are titled under it, and a row opened by name lands on its tab inside its group.
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public void TheStrip_AndItsGroups_ArePinned()
    {
        Assert.Equal(["Client", "Local", "Frontier", "Agents"], SettingsMenu.StripTitles);   // Botchat under Agents since 2026-12-12 (the user's ask), a root tab from 2026-12-07; four groups since 2026-12-06 (the user's asks); Client, Servers, Advisors, Plans until then: TTS, STT and Layout under Client since 2026-12-05 (the user's ask; Voice and Layout root tabs until then); Toolbars a root tab, last, from 2026-11-29 (the user's ask and pick); Client since later on 2026-10-10 (the user's pick); Advisors before Voice later still (the user's order); Automation between them since 2026-10-21 (the user's ask)
        Assert.Equal(
            [
                [SettingsTab.Interface, SettingsTab.Llm, SettingsTab.Sessions, SettingsTab.WebUi, SettingsTab.Voice, SettingsTab.Layout, SettingsTab.Mentions],   // LLM second since 2026-12-06; TTS, STT, Layout since 2026-12-05; Web UI since 2026-10-14; Botchat here until 2026-12-07; Toolbars 2026-11-21..29
                [SettingsTab.Embedded, SettingsTab.SelfHosted, SettingsTab.Docker, SettingsTab.LocalSampling],   // Local (2026-12-06): Embedded first again; Sampling last since 2026-12-18 (Common until 2026-12-30)
                [SettingsTab.Anthropic, SettingsTab.OpenAI, SettingsTab.Gemini, SettingsTab.OpenRouter],   // Frontier (2026-12-06); Gemini and OpenRouter since 2026-12-11
                [SettingsTab.Advisors, SettingsTab.Plans, SettingsTab.BotChat],   // Agents (2026-12-06); Plans a plain tab from 2026-10-21: plan mode's gap review, the Ralph loop and code audits, off Common; Botchat after Plans since 2026-12-12 (a plain root tab from 2026-12-07)
            ],
            SettingsMenu.StripTabs);
        Assert.Equal(Enum.GetValues<SettingsTab>(), SettingsMenu.StripTabs.SelectMany(t => t));   // every tab once, in the arrows' order

        Assert.Equal((0, 1), SettingsMenu.PlaceOf(SettingsTab.Llm));   // Client's second since 2026-12-06 (Servers' first until then)
        Assert.Equal((0, 2), SettingsMenu.PlaceOf(SettingsTab.Sessions));   // Chat, LLM, Sessions, Web UI, TTS (Botchat off Client since 2026-12-07)
        Assert.Equal((0, 3), SettingsMenu.PlaceOf(SettingsTab.WebUi));
        Assert.Equal((3, 2), SettingsMenu.PlaceOf(SettingsTab.BotChat));   // Agents' third since 2026-12-12; (4, 0), a root tab, from 2026-12-07; (0, 4) until then
        Assert.Equal((0, 4), SettingsMenu.PlaceOf(SettingsTab.Voice));   // one tab since 2026-12-29; TTS and STT, under Client, from 2026-12-05
        Assert.Equal((0, 5), SettingsMenu.PlaceOf(SettingsTab.Layout));   // Client's last again since 2026-12-05; a root tab, last, 2026-11-29..12-05; Client's last from 2026-11-21
        Assert.Equal((0, 6), SettingsMenu.PlaceOf(SettingsTab.Mentions));   // Client's last since 2026-12-28 (the user's ask)
        Assert.Equal((1, 0), SettingsMenu.PlaceOf(SettingsTab.Embedded));   // Local's first (2026-12-06)
        Assert.Equal((1, 1), SettingsMenu.PlaceOf(SettingsTab.SelfHosted));
        Assert.Equal((1, 2), SettingsMenu.PlaceOf(SettingsTab.Docker));
        Assert.Equal((1, 3), SettingsMenu.PlaceOf(SettingsTab.LocalSampling));   // 2026-12-18
        Assert.Equal((2, 0), SettingsMenu.PlaceOf(SettingsTab.Anthropic));
        Assert.Equal((2, 1), SettingsMenu.PlaceOf(SettingsTab.OpenAI));
        Assert.Equal((3, 0), SettingsMenu.PlaceOf(SettingsTab.Advisors));
        Assert.Equal((3, 1), SettingsMenu.PlaceOf(SettingsTab.Plans));
        Assert.Equal(SettingsMenu.LayoutTabTitle, SettingsMenu.TabTitles[(int)SettingsTab.Layout]);
        Assert.Equal("Layout", SettingsMenu.LayoutTabTitle);   // "Toolbars" until 2026-12-05
        Assert.Equal(SettingsTab.Docker, SettingsMenu.TabAt(1, 2));
        Assert.Equal(SettingsTab.Advisors, SettingsMenu.TabAt(3, -1));   // a sub below the first clamps to it
        for (int s = 0; s < 4; s++)
        {
            Assert.True(SettingsMenu.IsGroup(s));   // every root tab a group since 2026-12-06 (Advisors and Plans plain tabs until then)
        }

        Assert.False(SettingsMenu.IsGroup(4));   // no fifth root since 2026-12-12 (Botchat, a plain tab there from 2026-12-07)

        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.Interface));
        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.Llm));   // › Servers until 2026-12-06
        Assert.Equal(SettingsMenu.Title + " › Agents", SettingsMenu.GroupCrumb(SettingsTab.BotChat));   // under Agents since 2026-12-12; the bare title from 2026-12-07 (› Client until then)
        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.Voice));
        Assert.Equal(SettingsMenu.Title + " › Client", SettingsMenu.GroupCrumb(SettingsTab.Layout));
        Assert.Equal(SettingsMenu.Title + " › Local", SettingsMenu.GroupCrumb(SettingsTab.SelfHosted));
        Assert.Equal(SettingsMenu.Title + " › Frontier", SettingsMenu.GroupCrumb(SettingsTab.Anthropic));
        Assert.Equal(SettingsMenu.Title + " › Agents", SettingsMenu.GroupCrumb(SettingsTab.Advisors));   // the bare title until 2026-12-06
        Assert.Equal(SettingsMenu.Title + " › Agents", SettingsMenu.GroupCrumb(SettingsTab.Plans));
        Assert.All(Enumerable.Range(0, SettingsMenu.StripTitles.Count), i => Assert.True(SettingsMenu.IsGroup(i)));   // every root a group
    }

    /// <summary>
    /// Botchat, the Agents group's third tab after Plans (2026-12-12, the user's ask; a plain root tab from 2026-12-07): → from Plans reaches it, the
    /// group's second strip shows under the strip, its rows follow, and its badge counts its own changed rows.
    /// </summary>
    [Fact]
    public async Task TheBotchatTab_IsUnderAgents_AfterPlans_ItsBadgeCountsItsRows()
    {
        _settings.Update(d => d.BotChatMaxTurns += 7);
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.BotChat);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        int at = Output.LastIndexOf(Titled(Strip) + "\n", StringComparison.Ordinal);
        Assert.True(at >= 0);
        string page = Output[at..];
        Assert.Contains("Advisors · Plans · Botchat", page.Split('\n')[1], StringComparison.Ordinal);   // the Agents group's second strip
        Assert.Contains("\n \n" + MenuLayout.Heading("Threads and servers", 120) + "\n▸ Servers ", page, StringComparison.Ordinal);   // the "Botchat " prefix cut under the headings
        Assert.Contains("\n  Max turns                7 turns\n", page, StringComparison.Ordinal);
        Assert.Matches("Botchat[⁰¹²³⁴⁵⁶⁷⁸⁹]+", _console.Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheGroups_ShowTheirSecondStrips_TheArrowsWalkThem_TabStepsPast()
    {
        var (menu, pane) = PaneMenu();
        Push(Keys.Right);                     // Client's LLM, second since 2026-12-06
        Push(Keys.Tab);                       // Local, on Embedded
        Push(Keys.Tab);                       // Frontier, on Anthropic
        Push(Keys.Tab);                       // Agents, on Advisors (2026-12-06)
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("\n" + Head(SettingsTab.Llm) + "\n \n" + MenuLayout.Heading("Connection", 120) + "\n▸ One local model              on\n  Server ", Output);   // One local model first since 2026-12-12; whole names under the Model tab too (KeepsWholeNames, 2026-12-05; no row started "Common " 2026-10-10..12-05)
        Assert.EndsWith(" │ ↳ Interface · Model · Sessions · WebUI · Voice · Layout · Mentions ", Head(SettingsTab.Llm));   // the Model tab (LLM until 2026-12-12) under Client since 2026-12-06; Botchat off it since 2026-12-07
        Assert.Contains(" │ ↳ Embedded · Endpoints · Docker · Sampling ", Output);   // Local, no dividers (2026-12-06; LLM │ Self-hosted · Embedded · Docker │ Anthropic · OpenAI from 2026-12-04)
        Assert.Contains(" │ ↳ Anthropic · OpenAI · Gemini · OpenRouter ", Output);   // Frontier (Gemini and OpenRouter since 2026-12-11)
        Assert.Contains(" │ ↳ Advisors · Plans · Botchat ", Output);   // Agents (Botchat since 2026-12-12)
        Assert.DoesNotContain(" │ ↳ Model ", Output);
        Assert.DoesNotContain("Self-hosted", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ShiftTab_ComesBackToTheLocalTabLastShown()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Docker);                   // LLM, Sessions, Web UI, Botchat, TTS, STT, Layout, Embedded, Self-hosted, Docker
        Push(Keys.Tab, Keys.ShiftTab);              // Frontier, then Local again — on Docker (2026-12-06; Advisors, then Servers until then)
        Push(Keys.Enter, Keys.Escape, Keys.Escape); // Docker's first row: the group's crumb on its page

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(GroupBreadcrumb(SettingsTab.Docker, SettingsMenu.FieldName(SettingsMenu.TabFields[(int)SettingsTab.Docker][0])), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AServersRowsPicker_IsTitledUnderTheGroup_AndItSaves()
    {
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Up, Keys.Enter);     // Embedded download mode: single (Common's Thinking estimate until 2026-12-30, retired)
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("single", _settings.Current.EmbeddedHfDownloadType);
        Assert.Contains("\n" + Titled(GroupBreadcrumb(SettingsTab.Embedded, SettingsMenu.QualifiedName(SettingsField.EmbeddedHfDownloadType))) + "\n", Output);
        Assert.DoesNotContain(Breadcrumb(SettingsMenu.FieldName(SettingsField.EmbeddedHfDownloadType)), Output.Replace(GroupBreadcrumb(SettingsTab.Embedded, SettingsMenu.QualifiedName(SettingsField.EmbeddedHfDownloadType)), ""));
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
        Assert.Contains("\n▸ API enabled ", Output);   // the tab's title trimmed off since 2026-12-12
        pane.Dispose();
    }
}
