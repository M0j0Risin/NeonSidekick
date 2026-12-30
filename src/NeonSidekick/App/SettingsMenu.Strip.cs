using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── /settings' strip: the Client, Local, Frontier and Agents groups (2026-12-06; Client and Servers from 2026-10-10), then Botchat, a plain tab (2026-12-07) ─────

internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The group tab holding the Chat, Sessions and Botchat tabs (2026-10-10, the user's pick after a naming round: "General" said
    /// nothing; this side of the connection, as Servers was the other until 2026-12-06; Chat the old General, Sessions and Botchat
    /// off the root strip beside it, in that order; Web UI after Botchat since 2026-10-14, the user's ask, and before it since 2026-11-29, the
    /// user's ask; Toolbars last from 2026-11-21 until 2026-11-29, when it became a root tab; TTS, STT and Layout after Botchat since 2026-12-05,
    /// the user's ask; LLM second, after Chat, since 2026-12-06, the user's change of mind: no Common tab). Botchat left it on 2026-12-07 (the
    /// user's ask), a plain root tab after Agents (<see cref="BotChatTabTitle"/>). Pinned.
    /// </summary>
    public const string ClientTabTitle = "Client";

    /// <summary>
    /// The group tab holding the servers you run: Embedded, Endpoints, Docker and Sampling (2026-12-06, the user's ask: the Servers group, six tabs
    /// with <c>│</c> dividers since 2026-10-10, broken up into Local and <see cref="FrontierTabTitle"/>, LLM moved under Client). Pinned.
    /// </summary>
    public const string LocalTabTitle = "Local";

    /// <summary>The group tab holding the hosted APIs: Anthropic (with the Claude Code server and <c>/claude</c>) and OpenAI (2026-12-06, the user's ask), then Gemini and OpenRouter (2026-12-11, the hosted-providers plan). Pinned.</summary>
    public const string FrontierTabTitle = "Frontier";

    /// <summary>The group tab holding Advisors and Plans (2026-12-06, the user's ask: two plain root tabs until then); last on the strip until Botchat came after it (2026-12-07). Pinned.</summary>
    public const string AgentsTabTitle = "Agents";

    /// <summary>
    /// The Botchat tab, a plain root tab after <see cref="AgentsTabTitle"/> (2026-12-07, the user's ask: off Client, where it was the fifth sub-tab):
    /// a one-tab strip entry, so no sub-strip. Pinned.
    /// </summary>
    public const string BotChatTabTitle = "Botchat";

    /// <summary>
    /// The strip <c>/settings</c> shows (2026-10-10, the user's pick, <c>/tools</c>' Database and Media shape: the strip had grown to ten):
    /// General, Servers, Voice, Sessions, Botchat, and Advisors after it (later that day, the profile advisors); Client, Servers, Voice, Advisors
    /// since later still (the user's call: General renamed Chat and grouped with Sessions and Botchat under <see cref="ClientTabTitle"/>);
    /// Client, Servers, Advisors, Voice later still (the user's order: Advisors before Voice); Client, Servers, Advisors, Automation, Voice since
    /// 2026-10-21 (the user's ask: plan mode's gap review, the Ralph loop and code audits off Servers › Common, a plain tab of their own);
    /// Toolbars last since 2026-11-29 (the user's ask and pick: off Client, a plain root tab after Voice); Automation renamed Plans on 2026-12-05 (the user's pick);
    /// Toolbars renamed Layout on 2026-12-05 (the user's pick); Client, Servers, Advisors, Plans later that day (the user's ask: TTS, STT and Layout
    /// under Client after Botchat, the Voice group's name gone; one row of sub-tabs, so TTS and STT stay two tabs, the user's pick, and one, Voice, since 2026-12-29, the user's ask); Client, Local,
    /// Frontier, Agents since 2026-12-06 (the user's asks: Servers split into the servers you run and the hosted APIs, its Model tab second under
    /// Client, Advisors and Plans grouped), every root tab a group; Botchat last from 2026-12-07 (the user's ask: off Client), the one plain root tab, until
    /// 2026-12-12 (the user's ask), when it became the Agents group's third sub-tab, after Plans: every root tab a group again.
    /// <see cref="TabTitles"/> and <see cref="TabFields"/> stay the leaf tabs (twelve since the Model tab's split, later that day), in the order the
    /// arrows walk them (<see cref="StripTabs"/>), each a sub-tab of its group on the second strip. Pinned.
    /// </summary>
    /// <remarks>Spelled out, never read off <see cref="TabTitles"/>: a static of another part of the class may not be set yet.</remarks>
    public static readonly IReadOnlyList<string> StripTitles = [ClientTabTitle, LocalTabTitle, FrontierTabTitle, AgentsTabTitle];

    /// <summary>The tabs each of <see cref="StripTitles"/> holds, in <see cref="SettingsTab"/> order (the enum follows the walk): one for a plain tab, more for a group. Pinned.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsTab>> StripTabs =
    [
        [SettingsTab.Interface, SettingsTab.Llm, SettingsTab.Sessions, SettingsTab.WebUi, SettingsTab.Voice, SettingsTab.Layout, SettingsTab.Mentions],   // TTS and STT one tab, Voice, since 2026-12-29; Mentions last since 2026-12-28 (the user's asks)   // TTS, STT, Layout since 2026-12-05; LLM second since 2026-12-06; Botchat off it since 2026-12-07 (the user's asks)
        [SettingsTab.Embedded, SettingsTab.SelfHosted, SettingsTab.Docker, SettingsTab.LocalSampling],   // Local (2026-12-06, the user's ask): Embedded first again; Sampling last since 2026-12-18 (Common until 2026-12-30, the user's asks)
        [SettingsTab.Anthropic, SettingsTab.OpenAI, SettingsTab.Gemini, SettingsTab.OpenRouter],   // Frontier (2026-12-06); Gemini and OpenRouter since 2026-12-11 (the hosted-providers plan)
        [SettingsTab.Advisors, SettingsTab.Plans, SettingsTab.BotChat],   // Agents (2026-12-06); Botchat under Agents since 2026-12-12, the user's ask (a plain root tab 2026-12-07 to 2026-12-12)
    ];

    /// <summary>Whether strip tab <paramref name="strip"/> (a <see cref="StripTitles"/> index) is a group: Client, Local, Frontier and Agents, every one (Botchat a plain root tab from 2026-12-07 until 2026-12-12; every one from 2026-12-06 until then); Client and Servers before (Voice too until 2026-12-05). Pure.</summary>
    public static bool IsGroup(int strip) => strip >= 0 && strip < StripTabs.Count && StripTabs[strip].Count > 1;

    /// <summary>Where settings tab <paramref name="tab"/> sits on the strip: its group's index and its own among the group's (0 on a plain tab). Pure.</summary>
    public static (int Strip, int Sub) PlaceOf(SettingsTab tab)
    {
        for (int s = 0; s < StripTabs.Count; s++)
        {
            int sub = IndexOf(StripTabs[s], tab);
            if (sub >= 0)
            {
                return (s, sub);
            }
        }

        throw new ArgumentOutOfRangeException(nameof(tab));
    }

    /// <summary>The settings tab at strip tab <paramref name="strip"/>, sub-tab <paramref name="sub"/> (clamped; −1, a plain tab's, is its one). Pure.</summary>
    public static SettingsTab TabAt(int strip, int sub)
    {
        var tabs = StripTabs[Math.Clamp(strip, 0, StripTabs.Count - 1)];
        return tabs[Math.Clamp(sub, 0, tabs.Count - 1)];
    }

    /// <summary>The settings tab a pane page of <c>/settings</c> shows: its strip tab and the sub-tab on show there.</summary>
    private static int TabOf(MenuPage page) => (int)TabAt(page.Tab, page.Sub);

    /// <summary>
    /// The picker's root under a group's tab (2026-10-10, <c>/tools</c>' <c>GroupCrumb</c>): <c>⚙️ Settings › Client</c> for a row of Chat,
    /// LLM, Sessions, Web UI (2026-10-14), TTS, STT or Layout (TTS, STT and Layout since 2026-12-05, LLM since 2026-12-06),
    /// <c>› Local</c> for Embedded, Endpoints, Docker or Sampling, <c>› Frontier</c> for Anthropic or OpenAI, <c>› Agents</c> for Advisors or Plans
    /// (2026-12-06, every tab under a group; <c>› Servers</c> and the bare title for Advisors and Plans until then), Botchat too since 2026-12-12 (the
    /// bare title while it was a plain tab, 2026-12-07 to 2026-12-12; under Client until then). Pinned.
    /// </summary>
    public static string GroupCrumb(SettingsTab tab) => PlaceOf(tab) is var (strip, _) && IsGroup(strip) ? Title + " › " + StripTitles[strip] : Title;

    /// <summary>The sub-tab on show on each group the last pick left (2026-10-10, <see cref="MenuPane.ShownSubs"/>), so a group came back to finds it.</summary>
    private int[] _stripSubs = new int[StripTabs.Count];

    private static int IndexOf(IReadOnlyList<SettingsTab> tabs, SettingsTab tab)
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            if (tabs[i] == tab)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary><paramref name="tabs"/> with group <paramref name="strip"/> showing sub-tab <paramref name="sub"/>; the same list when it holds none.</summary>
    private static IReadOnlyList<MenuTab> WithSub(IReadOnlyList<MenuTab> tabs, int strip, int sub)
    {
        if (sub < 0 || tabs[strip].SubTabs is not { Count: > 0 })
        {
            return tabs;
        }

        var held = tabs.ToArray();
        held[strip] = held[strip] with { Sub = sub };
        return held;
    }
}
