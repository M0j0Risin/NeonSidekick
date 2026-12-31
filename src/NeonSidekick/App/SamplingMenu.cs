using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The <c>/sampling</c> pane (2026-09-28, the user's ask: temperature, top_p, top_k, min_p, presence_penalty and
/// repetition_penalty over the model's defaults, per model, with a free-form extra body — the user's calls): a tabbed
/// <see cref="MenuPane"/> in the <see cref="ToolsMenu"/> shape over <see cref="AppSettingsData.LlmSampling"/>. The first tab
/// is the current model's (there even before it has an entry), then <see cref="SamplingText.AnyModelTabTitle"/> — the
/// <c>*</c> entry every model without a value of its own falls back to — then the other models with an entry. Each
/// value tab's rows are the fields (<see cref="SamplingField.All"/>), the extra body and <see cref="SamplingText.ClearRowName"/>;
/// a field shows its own value, the one it inherits from <c>*</c>, or <see cref="SamplingText.ServerDefault"/>. Enter edits
/// a row as typed text (blank clears it; a value out of range is refused, never clamped); the clear row asks first. An
/// entry left empty is removed. Nothing reconnects: every save is read at the next turn, so the pane opens mid-turn too.
/// <c>/sampling &lt;field&gt; &lt;value&gt;</c> sets the connected model's without the pane (<see cref="Quick"/>). Without the
/// pane the tabs print as plain lines.
///
/// <para>Since 2026-12-07 (the user's asks and picks: sampling that follows <c>/reasoning</c>, with the cards' values) every tab has
/// the sub-tabs Both · Thinking · No thinking (<see cref="SamplingText.SubModes"/>): Both is the entry's own fields, as before, and each
/// mode sub-tab its set (<see cref="LlmSamplingEntry.Thinking"/>, <see cref="LlmSamplingEntry.NoThinking"/>). A blank row shows, dim,
/// what would be sent and where it comes from (<see cref="SamplingText.FieldValue"/>); a model tab with a card has
/// <see cref="SamplingText.ApplyCardRowName"/> over the toggle row.</para>
///
/// <para>Since 2026-12-26 (the user's ask: a tab per model ever set, all equal, said nothing about which one is active) the tabs are roles,
/// <see cref="SamplingTab"/>, and the caption names the current model. The other models are rows of one tab (the user's pick, over hiding
/// them), each opening its own page (<see cref="ModelPage"/>).</para>
/// </summary>
internal sealed class SamplingMenu
{
    private readonly AppSettings _settings;
    private readonly SettingsMenu _menu;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly InputLine _input;
    private readonly Func<LlmEndpoint?> _endpoint;
    private readonly Func<string?> _overriddenBy;
    private readonly Action _changed;
    private readonly Func<CancellationToken, Task<ServerSampling?>> _serverDefaults;
    private readonly Func<AppSettingsData> _effective;
    private readonly Func<bool> _cardsApply;

    /// <param name="settings">The store the edits write to.</param>
    /// <param name="menu">The settings menu, for its yes/no pane.</param>
    /// <param name="transcript">Where the lines outside the pane go: the screen's deferring sink, since the pane may open while a reply runs.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="input">The input line the typed edits run on.</param>
    /// <param name="endpoint">The connected endpoint, whose model the first tab and <see cref="Quick"/> are for; null while nothing is.</param>
    /// <param name="overriddenBy">The variable overriding the sampling for this launch, or null (<c>NEONSIDEKICK_LLM_SAMPLING</c>).</param>
    /// <param name="changed">Called after every save: the screen resolves the connected assistant's sampling again.</param>
    /// <param name="serverDefaults">What the connected server says it applies (<see cref="LlmSession.ServerSamplingAsync"/>), asked once each time the pane opens; null asks nothing.</param>
    /// <param name="effective">The effective settings (2026-12-07), for the mode in force and <c>Sampling › Model cards</c>; null reads the saved ones.</param>
    /// <param name="cardsApply">Whether the cards apply on the connected server (2026-12-08, review fix #13: <see cref="LlmSession.CardsApply"/>),
    /// read after the server's defaults are asked; null, they do.</param>
    public SamplingMenu(AppSettings settings, SettingsMenu menu, INoticeSink transcript, MenuPane pane, InputLine input, Func<LlmEndpoint?> endpoint, Func<string?> overriddenBy, Action changed, Func<CancellationToken, Task<ServerSampling?>>? serverDefaults = null, Func<AppSettingsData>? effective = null, Func<bool>? cardsApply = null)
    {
        _cardsApply = cardsApply ?? (() => true);
        _serverDefaults = serverDefaults ?? (_ => Task.FromResult<ServerSampling?>(null));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _effective = effective ?? (() => settings.Current);
        _menu = menu ?? throw new ArgumentNullException(nameof(menu));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _overriddenBy = overriddenBy ?? throw new ArgumentNullException(nameof(overriddenBy));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
    }

    /// <summary>Where a notice goes: the pane's status line while it is open, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    /// <summary>The row of the extra body on every tab, after the fields.</summary>
    public static int ExtraRow => SamplingField.All.Count;

    /// <summary>The bare rule before the toggle and clear rows (2026-11-24, the user's ask): a heading, never a stop.</summary>
    public static int ClearRuleRow => ExtraRow + 1;

    /// <summary>The tab's on/off row (2026-11-27, the user's ask), under the rule: Enter on it does what Space does anywhere on the tab. On a tab with no <see cref="ApplyRow"/>.</summary>
    public static int ToggleRow => ExtraRow + 2;

    /// <summary>The clear row, last. On a tab with no <see cref="ApplyRow"/>.</summary>
    public static int ClearRow => ExtraRow + 3;

    /// <summary>The <see cref="SamplingText.ApplyCardRowName"/> row (2026-12-07), right under the rule, on a tab that has it (<see cref="HasApply"/>).</summary>
    public static int ApplyRow => ExtraRow + 2;

    /// <summary>The toggle row on a tab with or without the apply row.</summary>
    public static int ToggleRowOf(bool apply) => ToggleRow + (apply ? 1 : 0);

    /// <summary>The clear row on a tab with or without the apply row.</summary>
    public static int ClearRowOf(bool apply) => ClearRow + (apply ? 1 : 0);

    /// <summary>
    /// Whether <paramref name="key"/>'s tab has <see cref="SamplingText.ApplyCardRowName"/> (2026-12-07): a model tab, never <c>*</c>, whose model the
    /// card table knows (<see cref="SamplingCards.For"/>); since 2026-12-11 the card alone (the server's read gives no set to apply).
    /// </summary>
    public static bool HasApply(string key) =>
        key != LlmSampling.AnyModel && SamplingCards.For(key) is not null;

    /// <summary>
    /// What a page shows beyond the map (2026-12-07): the mode in force (<see cref="SamplingModes.For"/>) and whether the cards' values are
    /// sent (<c>Sampling › Model cards</c>).
    /// </summary>
    /// <param name="Local">Whether the connected server takes the cards (2026-12-08, review fix #13: local servers only); false shows no card
    /// value and says why in the caption.</param>
    /// <param name="Others">The mode in force for a model other than the current one (2026-12-26, the last-10 review's #47): by <c>/reasoning</c> alone, since
    /// <paramref name="InForce"/> goes by the current model's levels; null, the same.</param>
    public sealed record View(SamplingMode InForce, bool Cards, bool Local = true, SamplingMode? Others = null)
    {
        /// <summary>
        /// The view another model's values are shown by: its own mode, its card by the setting alone, since the server that would take it is the one it will be
        /// used on; no card on a server sent a model's own values alone (<paramref name="ownOnly"/>, the last-10 review's #8).
        /// </summary>
        public View ForOthers(bool ownOnly) => this with { InForce = Others ?? InForce, Local = !ownOnly };

        /// <summary>Whether a card's values are shown as sent: the setting on and a server that takes them.</summary>
        public bool CardsSent => Cards && Local;

        /// <summary>The view of <paramref name="effective"/>, on a server that takes the cards when <paramref name="local"/>; <paramref name="choices"/> are the model's reasoning levels, when known (2026-12-25).</summary>
        public static View Of(AppSettingsData effective, bool local = true, ReasoningChoices? choices = null)
        {
            ArgumentNullException.ThrowIfNull(effective);
            return new View(SamplingModes.For(effective, choices), effective.LlmSamplingCards, local, SamplingModes.For(effective));
        }

        /// <summary>Thinking in force, no card shown: a page as it read before the cards, for the callers that pass none.</summary>
        public static View Plain { get; } = new(SamplingMode.Thinking, false);
    }

    /// <summary>
    /// The current model and what its server does with sampling (2026-12-26): what <see cref="SamplingTab.This"/> is about and what the tabs
    /// may say is in use.
    /// </summary>
    /// <param name="Model">The session's model, or null while there is none.</param>
    /// <param name="Server">What its server says it applies, or null.</param>
    /// <param name="Ignored">The caption of a server that ignores sampling, or null: then nothing on the pane is in use.</param>
    /// <param name="OwnOnly">Whether the server is sent the model's own values alone (OpenRouter: <see cref="LlmSampling.Resolve(AppSettingsData, string?, bool, bool, ReasoningChoices?)"/>'s <c>ownOnly</c>).</param>
    /// <param name="OverriddenBy">The variable whose values are what is sent for this launch, or null (2026-12-26, the last-10 review's #53): then the saved
    /// ones on the pane aren't in use, and each caption says so.</param>
    public sealed record Current(string? Model, ServerSampling? Server = null, string? Ignored = null, bool OwnOnly = false, string? OverriddenBy = null)
    {
        /// <summary>The current model of <paramref name="endpoint"/>, by its address.</summary>
        public static Current Of(LlmEndpoint? endpoint, ServerSampling? server)
        {
            var hosted = Llm.Hosted.HostedProviders.For(endpoint?.BaseUrl);
            bool gemini = hosted is { Wire: Llm.Hosted.HostedWire.Gemini };
            string? ignored = endpoint is null ? null
                : ClaudeApi.IsClaudeApi(endpoint.BaseUrl) ? SamplingText.ClaudeApiCaption
                : Llm.OpenAIPlatform.OpenAIApi.IsOpenAIApi(endpoint.BaseUrl) ? SamplingText.OpenAIApiCaption
                : Claude.ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) ? SamplingText.ClaudeCodeCaption
                : gemini ? SamplingText.GeminiCaption
                : null;
            return new Current(endpoint?.ModelId, server, ignored, hosted is not null && !gemini);
        }
    }

    /// <summary>The strip's tabs, by role (2026-12-26).</summary>
    public enum SamplingTab
    {
        /// <summary>The current model's values; there only while there is one.</summary>
        This,

        /// <summary>The <c>*</c> entry's.</summary>
        Any,

        /// <summary>The list of the other models that hold something; there only while one does.</summary>
        Others,
    }

    /// <summary>
    /// The entry <paramref name="key"/>'s tab inherits from (2026-11-27): <c>*</c>'s, unless this tab is <c>*</c>, this tab is off (it
    /// sends nothing) or <c>*</c> is off (it lends nothing). So the rows show what is sent.
    /// </summary>
    private static LlmSamplingEntry? Inherited(Dictionary<string, LlmSamplingEntry>? map, string key, LlmSamplingEntry? entry) =>
        key == LlmSampling.AnyModel || entry is { Off: true } ? null : Entry(map, LlmSampling.AnyModel) is { Off: false } any ? any : null;

    /// <summary>The key <paramref name="model"/>'s tab is for, as the map stores it when it does; null without a model.</summary>
    private static string? ThisKey(Dictionary<string, LlmSamplingEntry>? map, string? model) =>
        string.IsNullOrWhiteSpace(model) || model == LlmSampling.AnyModel ? null : LlmSampling.KeyFor(map, model) ?? model;

    /// <summary>
    /// The keys of the other models that hold something (2026-12-26), ignoring case A to Z: neither <paramref name="model"/>'s nor <c>*</c>. With
    /// <paramref name="kept"/>, the ones switched during the visit too (the last-10 review's #32): one turned on that held only its off switch is an empty
    /// entry, and with its row gone a second Space would switch the model under it.
    /// </summary>
    public static IReadOnlyList<string> OtherKeys(Dictionary<string, LlmSamplingEntry>? map, string? model, IReadOnlySet<string>? kept = null) =>
        [.. (map ?? []).Where(p => p.Value is { IsEmpty: false }).Select(p => p.Key).Concat(kept ?? Enumerable.Empty<string>())
            .Where(k => k != LlmSampling.AnyModel && !string.Equals(k, model, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The strip's tabs in order (2026-12-26): this model's while there is one, any model's, the others' while there are some.</summary>
    public static IReadOnlyList<SamplingTab> Tabs(Dictionary<string, LlmSamplingEntry>? map, string? model, IReadOnlySet<string>? kept = null)
    {
        var tabs = new List<SamplingTab>(3);
        if (ThisKey(map, model) is not null)
        {
            tabs.Add(SamplingTab.This);
        }

        tabs.Add(SamplingTab.Any);
        if (OtherKeys(map, model, kept).Count > 0)
        {
            tabs.Add(SamplingTab.Others);
        }

        return tabs;
    }

    /// <summary>
    /// One tab's rows as markup: each field padded to <see cref="SamplingText.LabelWidth"/>, a value it sets in ink, an
    /// inherited one, the server's (<paramref name="server"/>: the connected model's tab alone) or a default dim. On the sub-tab
    /// <paramref name="sub"/> (2026-12-07): its set's own values in ink, the rest what would be sent (<paramref name="view"/>'s mode on Both), dim
    /// with its source; the card's only while <paramref name="view"/> sends cards and the tab is a model's and on.
    /// </summary>
    /// <param name="ownOnly">The server is sent the model's own values alone (2026-12-26, OpenRouter): no <c>*</c> value is shown as if it went out.</param>
    /// <param name="ownPage">Another model's own page (2026-12-26), whose last rows name the model, not the tab.</param>
    public static IReadOnlyList<string> Rows(Dictionary<string, LlmSamplingEntry>? map, string key, ServerSampling? server = null, SamplingMode sub = SamplingMode.Both, View? view = null, bool ownOnly = false, bool ownPage = false)
    {
        ArgumentNullException.ThrowIfNull(key);
        view ??= View.Plain;
        bool anyTab = key == LlmSampling.AnyModel;
        var entry = Entry(map, key);
        var any = ownOnly ? null : Inherited(map, key, entry);
        bool off = entry is { Off: true };   // its own values dim, as the inherited ones are (2026-11-27)
        var card = !anyTab && !off && view.CardsSent ? SamplingCards.For(key) : null;   // an off tab sends no card either
        var set = entry?.Set(sub);
        var rows = new List<string>(ClearRow + 2);
        foreach (var field in SamplingField.All)
        {
            rows.Add(Row(field.Wire, SamplingText.FieldValue(field, entry, any, anyTab, server, sub, view.InForce, card), own: !off && field.Get(set) is not null));
        }

        rows.Add(Row(SamplingText.ExtraRowName, SamplingText.ExtraValue(entry, any, anyTab, sub, view.InForce), own: !off && set?.Extra is { Count: > 0 }));
        rows.Add(SectionRule.Bare);
        if (HasApply(key))
        {
            rows.Add(CardCopied(entry, SamplingCards.For(key)) ? Theme.DimMarkup(SamplingText.CardCopiedRowName) : Markup.Escape(SamplingText.ApplyCardRowName));
        }

        rows.Add(Markup.Escape(ownPage
            ? off ? SamplingText.TurnModelOnRowName : SamplingText.TurnModelOffRowName
            : off ? SamplingText.TurnOnRowName : SamplingText.TurnOffRowName));
        rows.Add(Markup.Escape(SamplingText.ClearRowNameFor(sub, ownPage)));
        return rows;
    }

    private static string Row(string name, string value, bool own) =>
        Markup.Escape(name.PadRight(SamplingText.LabelWidth)) + (own ? Theme.ColorMarkup(Theme.Ink, value) : Theme.DimMarkup(value));

    /// <summary>
    /// A caption (2026-12-26). On a model since 2026-12-29 (the user's ask) a line each: <see cref="SamplingTab.This"/> the current model's whole id, whether
    /// its card is in use on the sub-tab <paramref name="sub"/> (on Both, for the mode in force; for the other mode, only whether it applies) and where the server's values came from; on
    /// <see cref="SamplingTab.Others"/>, for one of them, that it isn't the current one, then whether its card applies. A server that ignores sampling, or the
    /// variable, says so in place of the lines after the first; an off model's last line is what off means. On <see cref="SamplingTab.Any"/> one sentence, what the tab is for.
    /// </summary>
    private static string CaptionOf(Dictionary<string, LlmSamplingEntry>? map, SamplingTab role, string key, Current current, View view, SamplingMode sub)
    {
        var entry = Entry(map, key);
        bool off = entry is { Off: true };
        string? overridden = current.OverriddenBy is { } variable ? SamplingText.OverriddenCaption(variable) : null;   // before the off switch, which the variable undoes
        if (role == SamplingTab.Any)
        {
            return current.Ignored ?? (overridden is not null ? overridden : current.OwnOnly ? SamplingText.OpenRouterAnyCaption : off ? SamplingText.OffCaption(anyTab: true) : SamplingText.AnyModelCaption);
        }

        bool here = role == SamplingTab.This;
        string model = here ? SamplingText.ModelLine(key) : SamplingText.OtherModelLine(key);
        if ((here ? current.Ignored ?? overridden : overridden) is { } instead)
        {
            return model + "\n" + CaptionIndent + instead;
        }

        var card = SamplingCards.For(key);
        var mode = sub == SamplingMode.Both ? view.InForce : sub;
        var state = SamplingText.StateOf(card, entry, current.OwnOnly ? null : Inherited(map, key, entry), here ? current.Server : null, mode, view.Cards, view.Local, off, ownPage: !here);
        string? last = off ? CaptionIndent + SamplingText.OffCaption(anyTab: false)
            : here && current.Server is { } server ? SamplingText.ServerLine(server)
            : null;
        return model + "\n" + SamplingText.CardLine(card, state, mode, here && mode == view.InForce) + (last is null ? "" : "\n" + last);
    }

    /// <summary>A sentence among the caption's lines starts under their labels.</summary>
    private const string CaptionIndent = "  ";

    /// <summary>Whether <paramref name="entry"/>'s mode sets hold every value <paramref name="card"/> names (2026-12-29): the copy was made, so its row says so. False without a card.</summary>
    public static bool CardCopied(LlmSamplingEntry? entry, SamplingCard? card) =>
        card is not null && SamplingText.SubModes.Skip(1).All(mode => SamplingField.All.All(field =>
            field.Get(card.For(mode)) is not { } value || (field.Get(entry?.Set(mode)) is { } own && SamplingField.Format(own) == SamplingField.Format(value))));

    /// <summary>
    /// Whether <paramref name="role"/>'s values are sent now, so the set left out may be dim (2026-12-26): a model there whose server takes
    /// sampling and whose tab isn't off; for <c>*</c>, itself not off either, and a server sent more than the model's own. Never while the variable rules.
    /// </summary>
    private static bool Sent(Dictionary<string, LlmSamplingEntry>? map, SamplingTab role, Current current) =>
        ThisKey(map, current.Model) is { } model && current.Ignored is null && current.OverriddenBy is null && Entry(map, model) is not { Off: true }
        && (role == SamplingTab.This || (role == SamplingTab.Any && !current.OwnOnly && Entry(map, LlmSampling.AnyModel) is not { Off: true }));

    /// <summary>
    /// The tabbed page on <paramref name="tab"/> (<see cref="SamplingTab.Any"/> when that one isn't there). This model's tab and any model's
    /// hold the three sub-tabs (2026-12-07), on <paramref name="subs"/>' index for each (Both when absent), the caption set on each sub-tab
    /// since a group shows its shown sub-tab's; the others' is a list, a row each.
    /// </summary>
    public static MenuPage Page(Dictionary<string, LlmSamplingEntry>? map, Current current, SamplingTab tab = SamplingTab.This, IReadOnlyDictionary<SamplingTab, int>? subs = null, View? view = null, IReadOnlySet<string>? kept = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        view ??= View.Plain;
        var roles = Tabs(map, current.Model, kept);
        var tabs = roles.Select(role =>
        {
            if (role == SamplingTab.Others)
            {
                var others = OtherKeys(map, current.Model, kept);
                return new MenuTab(SamplingText.OthersTabTitle, OtherRows(map, others))
                {
                    Badge = SettingsMenu.ChangedBadge(others.Count),
                    Caption = SamplingText.OthersCaption,
                    Hint = SamplingText.OthersKeys,
                    Removes = true,
                };
            }

            string key = KeyOf(map, role, current.Model);
            var reported = role == SamplingTab.This ? current.Server : null;
            bool sent = Sent(map, role, current);
            var headings = new HashSet<int> { ClearRuleRow };
            var subTabs = SamplingText.SubModes
                .Select(m => new MenuTab(SamplingText.SubTitle(m), Rows(map, key, reported, m, view, current.OwnOnly)) { Caption = CaptionOf(map, role, key, current, view, m), Headings = headings, Off = SamplingText.Unsent(m, view.InForce, sent) })
                .ToList();
            int sub = Math.Clamp(subs?.GetValueOrDefault(role) ?? 0, 0, subTabs.Count - 1);
            string title = role == SamplingTab.This ? SamplingText.ThisModelTabTitle : SamplingText.AnyModelTabTitle;
            return new MenuTab(title + (Entry(map, key) is { Off: true } ? SamplingText.OffMark : ""), subTabs[sub].Rows) { Caption = subTabs[sub].Caption, Headings = headings, SubTabs = subTabs, Sub = sub };
        }).ToList();
        // CaptionGap (2026-12-27, the user's ask): a blank line between the tabs' second row and the caption, on every tab.
        return Structured(MenuPage.Tabbed(SamplingText.Label, tabs, IndexOf(roles, tab), SamplingText.Keys));
    }

    // The caption a line each, its columns as written, a card in use wearing the good color (2026-12-29).
    private static MenuPage Structured(MenuPage page) =>
        page with { SpaceToggles = true, CaptionGap = true, CaptionKeepLines = true, CaptionColumns = true, CaptionGoodMark = SamplingText.CardInUseMark };

    /// <summary>The map key of a value tab: the current model's, or <c>*</c>'s as stored.</summary>
    private static string KeyOf(Dictionary<string, LlmSamplingEntry>? map, SamplingTab role, string? model) =>
        role == SamplingTab.This && ThisKey(map, model) is { } key ? key : LlmSampling.AnyModel;

    /// <summary><paramref name="tab"/>'s place on the strip, or any model's when it isn't there (the last other model cleared).</summary>
    private static int IndexOf(IReadOnlyList<SamplingTab> roles, SamplingTab tab)
    {
        int at = roles.ToList().IndexOf(tab);
        return at >= 0 ? at : roles.ToList().IndexOf(SamplingTab.Any);
    }

    /// <summary>The rows of <see cref="SamplingTab.Others"/> as markup: each id, <see cref="SamplingText.OffMark"/> when it is off, then what it holds, dim, in one column.</summary>
    private static List<string> OtherRows(Dictionary<string, LlmSamplingEntry>? map, IReadOnlyList<string> keys)
    {
        var names = keys.Select(k => k + (Entry(map, k) is { Off: true } ? SamplingText.OffMark : "")).ToList();
        int width = names.Count == 0 ? 0 : names.Max(n => n.Length) + 3;
        return keys.Select((k, i) => Entry(map, k) is { } entry && SamplingText.EntryWords(entry) is { Length: > 0 } words
            ? Markup.Escape(names[i].PadRight(width)) + Theme.DimMarkup(words)
            : Markup.Escape(names[i])).ToList();
    }

    /// <summary>
    /// Another model's own page (2026-12-26): the sets as its plain tabs (a second strip needs a tab over it, and there is none here), the same
    /// rows, by <see cref="View.ForOthers"/>. Of <paramref name="current"/> only what the server is sent counts: a model's own values alone (the last-10
    /// review's #8), or the variable's.
    /// </summary>
    public static MenuPage ModelPage(Dictionary<string, LlmSamplingEntry>? map, string key, int sub, View view, Current? current = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        current ??= new Current(null);
        var own = view.ForOthers(current.OwnOnly);
        var headings = new HashSet<int> { ClearRuleRow };
        var tabs = SamplingText.SubModes
            .Select(m => new MenuTab(SamplingText.SubTitle(m), Rows(map, key, null, m, own, current.OwnOnly, ownPage: true)) { Caption = CaptionOf(map, SamplingTab.Others, key, current, own, m), Headings = headings })
            .ToList();
        return Structured(MenuPage.Tabbed(SamplingText.ModelTitle(key), tabs, sub, SamplingText.ModelKeys));
    }

    /// <summary>
    /// The tabs as plain lines, for a console without the pane: each part's title as a heading (<c>This model: qwen3-8b</c>, <c>Any model</c>,
    /// <c>Other model: gemma</c>), its caption and its rows indented, by the pane's rules; the current model's with the server's values. Since
    /// 2026-12-07 after the Both rows comes each mode set that holds something, or that the card fills, under its sub-tab's title.
    /// </summary>
    public static IEnumerable<string> Lines(Dictionary<string, LlmSamplingEntry>? map, Current current, View? view = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        view ??= View.Plain;
        var parts = Tabs(map, current.Model).Where(t => t != SamplingTab.Others).Select(t => (Role: t, Key: KeyOf(map, t, current.Model)))
            .Concat(OtherKeys(map, current.Model).Select(k => (Role: SamplingTab.Others, Key: k)));
        foreach (var (role, key) in parts)
        {
            bool anyTab = role == SamplingTab.Any;
            var shown = role == SamplingTab.Others ? view.ForOthers(current.OwnOnly) : view;
            var reported = role == SamplingTab.This ? current.Server : null;
            var entry = Entry(map, key);
            var any = current.OwnOnly ? null : Inherited(map, key, entry);
            bool off = entry is { Off: true };
            var card = !anyTab && !off && shown.CardsSent ? SamplingCards.For(key) : null;
            yield return SamplingText.LinesHeading(role, key) + (off ? SamplingText.OffMark : "");
            foreach (string line in CaptionOf(map, role, key, current, shown, SamplingMode.Both).Split('\n'))
            {
                yield return "  " + line;
            }

            foreach (var field in SamplingField.All)
            {
                yield return "  " + field.Wire.PadRight(SamplingText.LabelWidth) + SamplingText.FieldValue(field, entry, any, anyTab, reported, SamplingMode.Both, shown.InForce, card);
            }

            yield return "  " + SamplingText.ExtraRowName.PadRight(SamplingText.LabelWidth) + SamplingText.ExtraValue(entry, any, anyTab, SamplingMode.Both, shown.InForce);
            foreach (var mode in SamplingText.SubModes.Skip(1))
            {
                if (entry?.Set(mode) is not { OwnEmpty: false } && card is null)
                {
                    continue;
                }

                yield return "  " + SamplingText.SubTitle(mode) + ":";
                foreach (var field in SamplingField.All)
                {
                    yield return "    " + field.Wire.PadRight(SamplingText.LabelWidth) + SamplingText.FieldValue(field, entry, any, anyTab, reported, mode, shown.InForce, card);
                }

                yield return "    " + SamplingText.ExtraRowName.PadRight(SamplingText.LabelWidth) + SamplingText.ExtraValue(entry, any, anyTab, mode, shown.InForce);
            }
        }
    }

    private static LlmSamplingEntry? Entry(Dictionary<string, LlmSamplingEntry>? map, string key) =>
        LlmSampling.KeyFor(map, key) is { } stored ? map![stored] : null;

    /// <summary>
    /// Changes <paramref name="key"/>'s entry of <paramref name="data"/> (made when absent, under the stored spelling when
    /// one differs only by case), then drops it when it says nothing, and the map when it is empty. The one mutation.
    /// </summary>
    public static void Mutate(AppSettingsData data, string key, Action<LlmSamplingEntry> change)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(change);
        var map = data.LlmSampling ??= new Dictionary<string, LlmSamplingEntry>(StringComparer.Ordinal);
        string stored = LlmSampling.KeyFor(map, key) ?? key;
        var entry = map.TryGetValue(stored, out var found) && found is not null ? found : new LlmSamplingEntry();
        change(entry);
        if (entry.IsEmpty)
        {
            map.Remove(stored);
        }
        else
        {
            map[stored] = entry;
        }

        if (map.Count == 0)
        {
            data.LlmSampling = null;
        }
    }

    /// <summary>
    /// Changes the set <paramref name="sub"/> of <paramref name="key"/>'s entry (2026-12-07): Both is the entry itself, a mode set made when
    /// absent and dropped again when it ends up empty, before <see cref="Mutate(AppSettingsData, string, Action{LlmSamplingEntry})"/>'s own check.
    /// </summary>
    public static void Mutate(AppSettingsData data, string key, SamplingMode sub, Action<LlmSamplingEntry> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Mutate(data, key, e =>
        {
            change(e.SetFor(sub));
            e.TrimSets();
        });
    }

    /// <summary>One save, the screen told, the notice, and the override reminder while the variable wins.</summary>
    private void Save(string key, Action<LlmSamplingEntry> change, string notice) => Save(key, change, () => notice);

    private void Save(string key, Action<LlmSamplingEntry> change, Func<string> notice)
    {
        _settings.Update(d => Mutate(d, key, change));
        _changed();
        Sink.Notice(notice());
        if (_overriddenBy() is { } overriddenBy)
        {
            Sink.Warning(SettingsMenu.OverrideNotice(overriddenBy));
        }
    }

    /// <summary>The save of one set's change (2026-12-07), through the one save; the notice is made once it is saved, so it can say what fills the row now.</summary>
    private void Save(string key, SamplingMode sub, Action<LlmSamplingEntry> change, Func<string> notice) => Save(key, e =>
    {
        change(e.SetFor(sub));
        e.TrimSets();
    }, notice);

    /// <summary>
    /// What the row of <paramref name="field"/> (the extra body's without one) shows for <paramref name="key"/> now, as the pane draws it but for the server's
    /// own values, which <c>/sampling x clear</c> hasn't asked for (2026-12-26, the last-10 review's #45 and #67). Null where that says nothing of what is
    /// sent: an off entry, and a <c>*</c> row nothing fills, whose models may have a card.
    /// </summary>
    private string? RowNow(string key, SamplingField? field, SamplingMode sub)
    {
        var map = _settings.Current.LlmSampling;
        var entry = Entry(map, key);
        if (entry is { Off: true })
        {
            return null;
        }

        var current = Current.Of(_endpoint(), null);
        bool anyTab = key == LlmSampling.AnyModel;
        var view = anyTab || string.Equals(key, current.Model, StringComparison.OrdinalIgnoreCase) ? ViewNow() : ViewNow().ForOthers(current.OwnOnly);
        var any = current.OwnOnly ? null : Inherited(map, key, entry);
        string shown = field is null ? SamplingText.ExtraValue(entry, any, anyTab, sub, view.InForce)
            : SamplingText.FieldValue(field, entry, any, anyTab, null, sub, view.InForce, !anyTab && view.CardsSent ? SamplingCards.For(key) : null);
        return anyTab && shown is SamplingText.ServerDefault or SamplingText.NoExtra ? null : shown;
    }

    /// <summary>
    /// Sets or clears one field of <paramref name="key"/>'s entry from typed <paramref name="text"/>: blank clears it,
    /// else it must parse in range. False with the refusal on the sink otherwise; the saved value kept. In the set
    /// <paramref name="sub"/> (2026-12-07), which the notices name.
    /// </summary>
    public bool SetField(string key, SamplingField field, string text, SamplingMode sub = SamplingMode.Both)
    {
        ArgumentNullException.ThrowIfNull(field);
        text = text.Trim();
        string named = SamplingText.Named(key, sub);
        if (text.Length == 0 || string.Equals(text, SamplingText.ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            Save(key, sub, e => field.Set(e, null), () => SamplingText.ClearedNotice(named, field.Wire, RowNow(key, field, sub)));
            return true;
        }

        if (!field.TryParse(text, out double value))
        {
            string keeping = field.Get(Entry(_settings.Current.LlmSampling, key)?.Set(sub)) is { } old ? SamplingField.Format(old) : RowNow(key, field, sub) ?? SamplingText.ServerDefault;
            Sink.Error(SamplingText.RangeError(field, keeping));
            return false;
        }

        Save(key, sub, e => field.Set(e, value), () => SamplingText.SavedNotice(named, field.Wire, SamplingField.Format(value)));
        return true;
    }

    /// <summary>Sets or clears <paramref name="key"/>'s extra body from typed JSON; blank (or <c>{}</c>) clears it. In the set <paramref name="sub"/> (2026-12-07).</summary>
    public bool SetExtra(string key, string text, SamplingMode sub = SamplingMode.Both)
    {
        text = text.Trim();
        string named = SamplingText.Named(key, sub);
        if (text.Length == 0 || string.Equals(text, SamplingText.ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            Save(key, sub, e => e.Extra = null, () => SamplingText.ClearedNotice(named, SamplingText.ExtraRowName, RowNow(key, null, sub)));
            return true;
        }

        if (!LlmSampling.TryParseExtra(text, out var extra, out string problem))
        {
            string keeping = SamplingText.ExtraJson(Entry(_settings.Current.LlmSampling, key)?.Set(sub)?.Extra);
            Sink.Error(SamplingText.ExtraError(problem, keeping.Length > 0 ? keeping : RowNow(key, null, sub) ?? SamplingText.NoExtra));
            return false;
        }

        Save(key, sub, e => e.Extra = extra, () => extra is null
            ? SamplingText.ClearedNotice(named, SamplingText.ExtraRowName, RowNow(key, null, sub))
            : SamplingText.SavedNotice(named, SamplingText.ExtraRowName, SamplingText.ExtraJson(extra)));
        return true;
    }

    /// <summary>
    /// Removes <paramref name="key"/>'s whole entry, its off switch too (2026-11-27), so the tab reads on, and its mode sets with it
    /// (2026-12-07). On a mode sub-tab, <paramref name="sub"/>, that set alone.
    /// </summary>
    public void ClearAll(string key, SamplingMode sub = SamplingMode.Both)
    {
        if (sub != SamplingMode.Both)
        {
            Save(key, e =>
            {
                if (sub == SamplingMode.Thinking)
                {
                    e.Thinking = null;
                }
                else
                {
                    e.NoThinking = null;
                }
            }, SamplingText.ClearedAllNotice(SamplingText.Named(key, sub)));
            return;
        }

        Save(key, e =>
        {
            foreach (var field in SamplingField.All)
            {
                field.Set(e, null);
            }

            e.Extra = null;
            e.Off = false;
            e.Thinking = null;
            e.NoThinking = null;
        }, SamplingText.ClearedAllNotice(key));
    }

    /// <summary>
    /// What applying the card's values to an entry does (2026-12-07): <see cref="Source"/> for the notice, each own value it overwrites
    /// (<see cref="Changes"/>), each Both value its fields shadow (<see cref="Shadowed"/>), and the change itself.
    /// </summary>
    public sealed record CardPlan(string Source, IReadOnlyList<string> Changes, IReadOnlyList<string> Shadowed, Action<LlmSamplingEntry> Apply);

    /// <summary>
    /// The plan for <see cref="SamplingText.ApplyCardRowName"/> (2026-12-07, the user's question, the recommendation, the user's OK): a card fills
    /// Thinking and No thinking with the fields it names, never Both (the mode sets win over Both, so the card takes effect, the fields it
    /// doesn't name keep reading Both, and clearing a set brings Both's back). Null without a card.
    /// </summary>
    public static CardPlan? PlanCard(LlmSamplingEntry? entry, SamplingCard? card)
    {
        var changes = new List<string>();
        var shadowed = new List<string>();
        if (card is not null)
        {
            foreach (var mode in SamplingText.SubModes.Skip(1))
            {
                foreach (var field in SamplingField.All)
                {
                    if (field.Get(card.For(mode)) is { } value && field.Get(entry?.Set(mode)) is { } old && old != value)
                    {
                        changes.Add(SamplingText.CardChange(mode, field.Wire, old, value));
                    }
                }
            }

            foreach (var field in SamplingField.All)
            {
                if (field.Get(entry) is { } both && (field.Get(card.Thinking) is not null || field.Get(card.NoThinking) is not null))
                {
                    shadowed.Add(SamplingText.CardShadows(field.Wire, both));
                }
            }

            return new CardPlan(card.Name + " card", changes, shadowed, e =>
            {
                foreach (var mode in SamplingText.SubModes.Skip(1))
                {
                    foreach (var field in SamplingField.All)
                    {
                        if (field.Get(card.For(mode)) is { } value)
                        {
                            field.Set(e.SetFor(mode), value);
                        }
                    }
                }
            });
        }

        return null;
    }

    /// <summary>Applies <paramref name="plan"/> to <paramref name="key"/>'s entry through the one save, the notice naming what it replaced.</summary>
    private void ApplyCard(string key, CardPlan plan) =>
        Save(key, e =>
        {
            plan.Apply(e);
            e.TrimSets();
        }, SamplingText.CardAppliedNotice(key, plan.Source, plan.Changes));

    /// <summary>
    /// Switches <paramref name="key"/>'s tab off or on (2026-11-27, the user's ask): Space, the toggle row and <c>/sampling off|on</c>
    /// alike, through the one save, so the override reminder warns while the variable turns it back on for the launch.
    /// </summary>
    public void SetOff(string key, bool off) =>
        Save(key, e => e.Off = off, off ? SamplingText.OffNotice(key) : SamplingText.OnNotice(key));

    /// <summary>
    /// <c>/sampling</c> with arguments, for the connected model: <c>&lt;field&gt; &lt;value&gt;</c>, <c>&lt;field&gt; clear</c>,
    /// <c>extra {…}</c>, <c>extra clear</c>, or <c>clear</c> alone for the whole entry. The field by its wire name
    /// (<see cref="SamplingField.ByWire"/>). Anything else is <see cref="SamplingText.UsageError"/>; no model connected,
    /// <see cref="SamplingText.NoModelError"/>. True when something was saved. Since 2026-12-07 a leading <c>thinking</c> or
    /// <c>nothinking</c> acts on that set instead of Both, and <c>card</c> alone copies the built-in card's values into the two sets with
    /// no yes/no, its notice naming what it replaced. Since 2026-12-30 (the user's pick) a field alone says its value in effect and saves nothing
    /// (<see cref="ShowField"/>).
    /// </summary>
    public bool Quick(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (_endpoint()?.ModelId is not { Length: > 0 } model)
        {
            _transcript.Error(SamplingText.NoModelError);
            return false;
        }

        var (word, rest) = Split(args);
        var sub = SamplingMode.Both;
        if (string.Equals(word, SamplingText.ThinkingWord, StringComparison.OrdinalIgnoreCase) || string.Equals(word, SamplingText.NoThinkingWord, StringComparison.OrdinalIgnoreCase))
        {
            sub = string.Equals(word, SamplingText.ThinkingWord, StringComparison.OrdinalIgnoreCase) ? SamplingMode.Thinking : SamplingMode.NoThinking;
            if (rest.Length == 0)
            {
                _transcript.Error(SamplingText.UsageError);
                return false;
            }

            (word, rest) = Split(rest);
        }

        if (string.Equals(word, SamplingText.ClearWord, StringComparison.OrdinalIgnoreCase) && rest.Length == 0)
        {
            ClearAll(model, sub);
            return true;
        }

        if (sub == SamplingMode.Both && string.Equals(word, SamplingText.CardWord, StringComparison.OrdinalIgnoreCase) && rest.Length == 0)
        {
            if (PlanCard(Entry(_settings.Current.LlmSampling, model), SamplingCards.For(model)) is not { } plan)
            {
                _transcript.Error(SamplingText.NoCardError(model));
                return false;
            }

            ApplyCard(model, plan);
            return true;
        }

        // off and on alone (2026-11-27); a word after them is a usage error, never a field lookup; never after a mode word (they act on the whole tab).
        bool offWord = string.Equals(word, SamplingText.OffWord, StringComparison.OrdinalIgnoreCase);
        if (sub == SamplingMode.Both && (offWord || string.Equals(word, SamplingText.OnWord, StringComparison.OrdinalIgnoreCase)))
        {
            if (rest.Length > 0)
            {
                _transcript.Error(SamplingText.UsageError);
                return false;
            }

            SetOff(model, offWord);
            return true;
        }

        if (rest.Length == 0)
        {
            if (SamplingField.ByWire(word) is { } asked)
            {
                ShowField(model, asked, sub);
            }
            else
            {
                _transcript.Error(SamplingText.UsageError);
            }

            return false;
        }

        if (string.Equals(word, SamplingText.ExtraWord, StringComparison.OrdinalIgnoreCase))
        {
            return SetExtra(model, rest, sub);
        }

        if (SamplingField.ByWire(word) is not { } field)
        {
            _transcript.Error(SamplingText.UsageError);
            return false;
        }

        return SetField(model, field, rest, sub);
    }

    /// <summary>
    /// <c>/sampling seed</c>, a field with no value (2026-12-30, the user's pick: "Show the seed"): what is in effect and where it comes from, nothing
    /// saved. After a mode word, that set's row. With none (<paramref name="sub"/> Both), the mode in force's set first when it holds the field, since that is
    /// the one sent; the Both row leads with Both's own. A server that ignores sampling, or the variable, says so after it.
    /// </summary>
    private void ShowField(string model, SamplingField field, SamplingMode sub)
    {
        var inForce = ViewNow().InForce;
        bool fromSet = sub == SamplingMode.Both && field.Get(Entry(_settings.Current.LlmSampling, model)?.Set(inForce)) is not null;
        string? now = RowNow(model, field, fromSet ? inForce : sub);
        Sink.Notice(SamplingText.ShownNotice(SamplingText.Named(model, sub), field.Wire, now is not null && fromSet ? now + " " + SamplingText.FromSet(inForce) : now));
        if (Current.Of(_endpoint(), null).Ignored is { } ignored)
        {
            Sink.Warning(ignored);
        }
        else if (_overriddenBy() is { } overriddenBy)
        {
            Sink.Warning(SettingsMenu.OverrideNotice(overriddenBy));
        }
    }

    private static (string Word, string Tail) Split(string text)
    {
        string trimmed = text.Trim();
        int split = trimmed.IndexOfAny([' ', '\t']);
        return split < 0 ? (trimmed, "") : (trimmed[..split], trimmed[(split + 1)..].Trim());
    }

    /// <summary>
    /// The pane: the tabs until ESC, each Enter an edit of the row under the cursor; on the others' tab (2026-12-26) Enter opens the row's
    /// model, Space switches it and Delete clears it, asking.
    /// </summary>
    public Task ShowAsync(CancellationToken cancellationToken) => ShowAsync(null, cancellationToken);

    /// <summary>
    /// The pane with the cursor on <paramref name="open"/>'s row (2026-12-30, the lower rule's 🌱), on the tab and sub-tab that set the value in effect
    /// (<see cref="PlaceOf"/>); null opens it as typed, on its first row.
    /// </summary>
    public async Task ShowAsync(SamplingField? open, CancellationToken cancellationToken)
    {
        var endpoint = _endpoint();
        var current = Current.Of(endpoint, await _serverDefaults(cancellationToken).ConfigureAwait(false)) with { OverriddenBy = _overriddenBy() };
        if (!_pane.Enabled)
        {
            foreach (var line in Lines(_settings.Current.LlmSampling, current, ViewNow()))
            {
                _transcript.Notice(line);
            }

            return;
        }

        var tab = SamplingTab.This;
        int cursor = 0;
        var subs = new Dictionary<SamplingTab, int>();   // each tab's sub-tab, kept across the visit (2026-12-07)
        if (open is not null)
        {
            (tab, var set) = PlaceOf(_settings.Current.LlmSampling, current, open, ViewNow().InForce);
            subs[tab] = SamplingText.SubModes.ToList().IndexOf(set);
            cursor = (int)open.Key;
        }

        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // the other models switched during the visit, listed though empty (OtherKeys)
        try
        {
            while (true)
            {
                var map = _settings.Current.LlmSampling;
                var roles = Tabs(map, current.Model, kept);
                if (!roles.Contains(tab))
                {
                    tab = SamplingTab.Any;   // no model, or the last other one cleared: from its top
                    cursor = 0;
                }

                if (await _pane.PickAsync(Page(map, current, tab, subs, ViewNow(), kept), cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return;
                }

                tab = roles[pick.Tab];
                cursor = pick.Row;
                if (tab == SamplingTab.Others)
                {
                    var others = OtherKeys(map, current.Model, kept);
                    if (cursor < 0 || cursor >= others.Count)
                    {
                        continue;
                    }

                    string other = others[cursor];
                    if (pick.Remove)
                    {
                        await ClearAskedAsync(other, SamplingMode.Both, cancellationToken).ConfigureAwait(false);
                        Unkeep(kept, other);
                    }
                    else if (pick.Toggle)
                    {
                        kept.Add(other);
                        SetOff(other, Entry(map, other) is not { Off: true });
                    }
                    else
                    {
                        await ShowModelAsync(other, current, kept, cancellationToken).ConfigureAwait(false);
                    }

                    continue;
                }

                subs[tab] = Math.Clamp(pick.Sub, 0, SamplingText.SubModes.Count - 1);
                await ActAsync(KeyOf(map, tab, current.Model), SamplingText.SubModes[subs[tab]], pick, Page(map, current, tab, subs, ViewNow(), kept), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// The tab and the set that give <paramref name="field"/> its value in effect (2026-12-30), in <see cref="LlmSampling.Resolve(AppSettingsData, string?, bool, SamplingMode, bool)"/>'s
    /// order: the model's set for the mode <paramref name="inForce"/>, its Both, then <c>*</c>'s two where that is sent. This model's Both when no tab does: nothing sets it, or
    /// the variable, which the caption names. Pure.
    /// </summary>
    internal static (SamplingTab Tab, SamplingMode Set) PlaceOf(Dictionary<string, LlmSamplingEntry>? map, Current current, SamplingField field, SamplingMode inForce)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(field);
        if (current.OverriddenBy is null && ThisKey(map, current.Model) is { } key)
        {
            var entry = Entry(map, key);
            foreach (var (tab, from) in new[] { (SamplingTab.This, entry is { Off: true } ? null : entry), (SamplingTab.Any, current.OwnOnly ? null : Inherited(map, key, entry)) })
            {
                foreach (var set in new[] { inForce, SamplingMode.Both })
                {
                    if (field.Get(from?.Set(set)) is { } value && field.Accepts(value))
                    {
                        return (tab, set);
                    }
                }
            }
        }

        return (SamplingTab.This, SamplingMode.Both);
    }

    /// <summary>What the pages show beyond the map, read again for each draw: the pane may stay open over a <c>/reasoning</c> change.</summary>
    private View ViewNow() => View.Of(_effective(), _cardsApply(), _menu.MainReasoningChoices());

    /// <summary>Another model's own page until ESC (2026-12-26). It stays open once cleared, so a new value can be typed.</summary>
    private async Task ShowModelAsync(string key, Current current, HashSet<string> kept, CancellationToken cancellationToken)
    {
        int sub = 0;
        int cursor = 0;
        while (true)
        {
            var map = _settings.Current.LlmSampling;
            if (await _pane.PickAsync(ModelPage(map, key, sub, ViewNow(), current), cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            sub = pick.Tab;
            cursor = pick.Row;
            bool apply = HasApply(key);
            if (pick.Toggle || pick.Row == ToggleRowOf(apply))
            {
                kept.Add(key);
            }

            await ActAsync(key, SamplingText.SubModes[sub], pick, ModelPage(map, key, sub, ViewNow(), current), cancellationToken).ConfigureAwait(false);
            if (!pick.Toggle && pick.Row == ClearRowOf(apply))
            {
                Unkeep(kept, key);
            }
        }
    }

    // A clear is the user's word that the row may go: listed no more once nothing is left of it.
    private void Unkeep(HashSet<string> kept, string key)
    {
        if (Entry(_settings.Current.LlmSampling, key) is null)
        {
            kept.Remove(key);
        }
    }

    /// <summary>
    /// What a pick on <paramref name="key"/>'s rows does, on a tab of the strip or on the model's own page (<paramref name="shown"/>, the page
    /// an edit's slot goes under): the toggle, the card, the clear, or the edit of a value in the set <paramref name="sub"/>.
    /// </summary>
    private async Task ActAsync(string key, SamplingMode sub, MenuPick pick, MenuPage shown, CancellationToken cancellationToken)
    {
        var entry = Entry(_settings.Current.LlmSampling, key);
        bool apply = HasApply(key);
        if (pick.Toggle || pick.Row == ToggleRowOf(apply))
        {
            // Space on any row of the tab, or Enter on its toggle row (2026-11-27); an edit while off leaves it off. The whole tab, from any sub-tab.
            SetOff(key, entry is not { Off: true });
            return;
        }

        if (apply && pick.Row == ApplyRow)
        {
            if (CardCopied(entry, SamplingCards.For(key)))
            {
                return;   // "Card values copied ✓" (2026-12-29): nothing left to copy
            }

            if (PlanCard(entry, SamplingCards.For(key)) is { } plan
                && (plan.Changes.Count + plan.Shadowed.Count == 0
                    || await _menu.ConfirmAsync(SamplingText.ApplyCardQuestion(key, plan.Changes, plan.Shadowed), cancellationToken, close: false).ConfigureAwait(false)))
            {
                ApplyCard(key, plan);
            }

            return;
        }

        if (pick.Row == ClearRowOf(apply))
        {
            await ClearAskedAsync(key, sub, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (pick.Row > ExtraRow)
        {
            return;   // the rule before Clear (never a stop): never a field past the last
        }

        var set = entry?.Set(sub);
        string initial = pick.Row == ExtraRow
            ? SamplingText.ExtraJson(set?.Extra)
            : SamplingField.All[pick.Row].Get(set) is { } own ? SamplingField.Format(own) : "";
        var result = await _pane.EditAsync(shown with { Hint = SettingsMenu.EditKeys }, pick.Row, _input, initial, allowEmpty: true, cancellationToken).ConfigureAwait(false);
        if (result is not InputResult.Submitted submitted)
        {
            return;
        }

        if (pick.Row == ExtraRow)
        {
            SetExtra(key, submitted.Text, sub);
        }
        else
        {
            SetField(key, SamplingField.All[pick.Row], submitted.Text, sub);
        }
    }

    /// <summary>Clears <paramref name="key"/>'s entry, or its set <paramref name="sub"/>, after a yes; nothing to ask when it holds nothing.</summary>
    private async Task ClearAskedAsync(string key, SamplingMode sub, CancellationToken cancellationToken)
    {
        var entry = Entry(_settings.Current.LlmSampling, key);
        bool something = sub == SamplingMode.Both ? entry is { IsEmpty: false } : entry?.Set(sub) is { OwnEmpty: false };
        string question = sub != SamplingMode.Both ? SamplingText.ClearQuestion(SamplingText.Named(key, sub))
            : entry is { Thinking: not null } or { NoThinking: not null } ? SamplingText.ClearWithSetsQuestion(key)
            : SamplingText.ClearQuestion(key);
        if (something && await _menu.ConfirmAsync(question, cancellationToken, close: false).ConfigureAwait(false))
        {
            ClearAll(key, sub);
        }
    }
}
