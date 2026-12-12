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
/// is the connected model's (there even before it has an entry), then <see cref="SamplingText.AnyModelTabTitle"/> — the
/// <c>*</c> entry every model without a value of its own falls back to — then every other model with an entry, A to Z. Each
/// tab's rows are the seven fields (<see cref="SamplingField.All"/>), the extra body and <see cref="SamplingText.ClearRowName"/>;
/// a field shows its own value, the one it inherits from <c>*</c>, or <see cref="SamplingText.ServerDefault"/>. Enter edits
/// a row as typed text (blank clears it; a value out of range is refused, never clamped); the clear row asks first. An
/// entry left empty is removed. Nothing reconnects: every save is read at the next turn, so the pane opens mid-turn too.
/// <c>/sampling &lt;field&gt; &lt;value&gt;</c> sets the connected model's without the pane (<see cref="Quick"/>). Without the
/// pane the tabs print as plain lines.
///
/// <para>Since 2026-12-07 (the user's asks and picks: sampling that follows <c>/reasoning</c>, with the cards' values) every tab has
/// the sub-tabs Both · Thinking · No thinking (<see cref="SamplingText.SubModes"/>): Both is the entry's own fields, as before, and each
/// mode sub-tab its set (<see cref="LlmSamplingEntry.Thinking"/>, <see cref="LlmSamplingEntry.NoThinking"/>). A blank row shows, dim,
/// what would be sent and where it comes from (<see cref="SamplingText.FieldValue"/>); a model tab with a card or Hugging Face values has
/// <see cref="SamplingText.ApplyCardRowName"/> over the toggle row.</para>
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
    /// <param name="effective">The effective settings (2026-12-07), for the mode in force and <c>LLM sampling cards</c>; null reads the saved ones.</param>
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
    /// card table knows (<see cref="SamplingCards.For"/>), or whose Hugging Face values the server's read gave.
    /// </summary>
    public static bool HasApply(string key, ServerSampling? server) =>
        key != LlmSampling.AnyModel && (SamplingCards.For(key) is not null || server is { Source: ServerSamplingSource.HuggingFace });

    /// <summary>
    /// What a page shows beyond the map (2026-12-07): the mode in force (<see cref="SamplingModes.For"/>), the <c>/reasoning</c> word for its
    /// glyph, and whether the cards' values are sent (<c>LLM sampling cards</c>).
    /// </summary>
    /// <param name="Local">Whether the connected server takes the cards (2026-12-08, review fix #13: local servers only); false shows no card
    /// value and says why in the caption.</param>
    public sealed record View(SamplingMode InForce, string Reasoning, bool Cards, bool Local = true)
    {
        /// <summary>Whether a card's values are shown as sent: the setting on and a server that takes them.</summary>
        public bool CardsSent => Cards && Local;

        /// <summary>The view of <paramref name="effective"/>, on a server that takes the cards when <paramref name="local"/>.</summary>
        public static View Of(AppSettingsData effective, bool local = true)
        {
            ArgumentNullException.ThrowIfNull(effective);
            return new View(SamplingModes.For(effective), effective.LlmReasoning, effective.LlmSamplingCards, local);
        }

        /// <summary>Thinking in force, no card shown: a page as it read before the cards, for the callers that pass none.</summary>
        public static View Plain { get; } = new(SamplingMode.Thinking, "medium", false);
    }

    /// <summary>
    /// The entry <paramref name="key"/>'s tab inherits from (2026-11-27): <c>*</c>'s, unless this tab is <c>*</c>, this tab is off (it
    /// sends nothing) or <c>*</c> is off (it lends nothing). So the rows show what is sent.
    /// </summary>
    private static LlmSamplingEntry? Inherited(Dictionary<string, LlmSamplingEntry>? map, string key, LlmSamplingEntry? entry) =>
        key == LlmSampling.AnyModel || entry is { Off: true } ? null : Entry(map, LlmSampling.AnyModel) is { Off: false } any ? any : null;

    /// <summary>
    /// The tabs' keys in order: <paramref name="connectedModel"/> (as the map stores it, when it does), <c>*</c>, then every
    /// other key with an entry, ignoring case A to Z.
    /// </summary>
    public static IReadOnlyList<string> TabKeys(Dictionary<string, LlmSamplingEntry>? map, string? connectedModel)
    {
        var keys = new List<string>();
        if (!string.IsNullOrWhiteSpace(connectedModel) && connectedModel != LlmSampling.AnyModel)
        {
            keys.Add(LlmSampling.KeyFor(map, connectedModel) ?? connectedModel);
        }

        keys.Add(LlmSampling.KeyFor(map, LlmSampling.AnyModel) ?? LlmSampling.AnyModel);
        if (map is not null)
        {
            keys.AddRange(map.Keys.Where(k => !keys.Contains(k, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase));
        }

        return keys;
    }

    /// <summary>
    /// One tab's rows as markup: each field padded to <see cref="SamplingText.LabelWidth"/>, a value it sets in ink, an
    /// inherited one, the server's (<paramref name="server"/>: the connected model's tab alone) or a default dim. On the sub-tab
    /// <paramref name="sub"/> (2026-12-07): its set's own values in ink, the rest what would be sent (<paramref name="view"/>'s mode on Both), dim
    /// with its source; the card's only while <paramref name="view"/> sends cards and the tab is a model's and on.
    /// </summary>
    public static IReadOnlyList<string> Rows(Dictionary<string, LlmSamplingEntry>? map, string key, ServerSampling? server = null, SamplingMode sub = SamplingMode.Both, View? view = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        view ??= View.Plain;
        bool anyTab = key == LlmSampling.AnyModel;
        var entry = Entry(map, key);
        var any = Inherited(map, key, entry);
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
        if (HasApply(key, server))
        {
            rows.Add(Theme.DimMarkup(SamplingText.ApplyCardRowName));
        }

        rows.Add(Theme.DimMarkup(off ? SamplingText.TurnOnRowName : SamplingText.TurnOffRowName));
        rows.Add(Theme.DimMarkup(SamplingText.ClearRowNameFor(sub)));
        return rows;
    }

    private static string Row(string name, string value, bool own) =>
        Markup.Escape(name.PadRight(SamplingText.LabelWidth)) + (own ? Theme.ColorMarkup(Theme.Ink, value) : Theme.DimMarkup(value));

    /// <summary>
    /// The tabbed page over <paramref name="keys"/>, on <paramref name="tab"/>; every tab captioned
    /// <see cref="SamplingText.ClaudeApiCaption"/> while <paramref name="claudeApi"/>, else the connected model's tab (the
    /// first, when <paramref name="server"/> is known) captioned with where the server's values came from. Each tab holds the three
    /// sub-tabs (2026-12-07), on <paramref name="subs"/>' index for it (Both when null); a model tab the card table knows leads its caption
    /// with <see cref="SamplingText.CardCaption"/>, one run of text (a caption reads a line break as a space), set on each sub-tab since a
    /// group shows its shown sub-tab's caption.
    /// </summary>
    public static MenuPage Page(Dictionary<string, LlmSamplingEntry>? map, IReadOnlyList<string> keys, int tab, bool claudeApi, ServerSampling? server = null, bool openAIApi = false, IReadOnlyList<int>? subs = null, View? view = null,
        Llm.Hosted.HostedProvider? hosted = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        view ??= View.Plain;
        var tabs = keys.Select((k, i) =>
        {
            var reported = i == 0 && k != LlmSampling.AnyModel ? server : null;
            bool off = Entry(map, k) is { Off: true };
            var card = k == LlmSampling.AnyModel ? null : SamplingCards.For(k);
            string? said = string.Join(" ", new[] { card is null ? null : SamplingText.CardCaption(card, view.InForce, view.Cards, view.Local), reported is null ? null : SamplingText.SourceCaption(reported) }.OfType<string>());
            string? caption = claudeApi ? SamplingText.ClaudeApiCaption : openAIApi ? SamplingText.OpenAIApiCaption
                : hosted is { Wire: Llm.Hosted.HostedWire.Gemini } ? SamplingText.GeminiCaption
                : hosted is not null && k == LlmSampling.AnyModel ? SamplingText.OpenRouterAnyCaption
                : off ? SamplingText.OffCaption(k == LlmSampling.AnyModel)
                : said.Length == 0 ? null : said;
            var headings = new HashSet<int> { ClearRuleRow };
            var subTabs = SamplingText.SubModes
                .Select(m => new MenuTab(SamplingText.SubTitleShown(m, view.InForce, view.Reasoning), Rows(map, k, reported, m, view)) { Caption = caption, Headings = headings })
                .ToList();
            int sub = Math.Clamp(subs is not null && i < subs.Count ? subs[i] : 0, 0, subTabs.Count - 1);
            return new MenuTab(SamplingText.TabTitle(k) + (off ? SamplingText.OffMark : ""), subTabs[sub].Rows) { Caption = caption, Headings = headings, SubTabs = subTabs, Sub = sub };
        }).ToList();
        return MenuPage.Tabbed(SamplingText.Label, tabs, tab, SamplingText.Keys) with { SpaceToggles = true };
    }

    /// <summary>
    /// The tabs as plain lines, for a console without the pane: each tab's title as a heading, its rows indented; the connected model's with
    /// the server's values and their source. Since 2026-12-07 a model the card table knows says its card, and after the Both rows comes each
    /// mode set that holds something, or that the card fills, under its sub-tab's title.
    /// </summary>
    public static IEnumerable<string> Lines(Dictionary<string, LlmSamplingEntry>? map, string? connectedModel, ServerSampling? server = null, View? view = null)
    {
        view ??= View.Plain;
        var keys = TabKeys(map, connectedModel);
        for (int i = 0; i < keys.Count; i++)
        {
            string key = keys[i];
            bool anyTab = key == LlmSampling.AnyModel;
            var reported = i == 0 && !anyTab ? server : null;
            var entry = Entry(map, key);
            var any = Inherited(map, key, entry);
            bool off = entry is { Off: true };
            var known = anyTab ? null : SamplingCards.For(key);
            var card = !off && view.CardsSent ? known : null;
            yield return SamplingText.TabTitle(key) + (off ? SamplingText.OffMark : "");
            if (off)
            {
                yield return "  " + SamplingText.OffCaption(anyTab);
            }
            else
            {
                if (known is not null)
                {
                    yield return "  " + SamplingText.CardCaption(known, view.InForce, view.Cards, view.Local);
                }

                if (reported is not null)
                {
                    yield return "  " + SamplingText.SourceCaption(reported);
                }
            }

            foreach (var field in SamplingField.All)
            {
                yield return "  " + field.Wire.PadRight(SamplingText.LabelWidth) + SamplingText.FieldValue(field, entry, any, anyTab, reported, SamplingMode.Both, view.InForce, card);
            }

            yield return "  " + SamplingText.ExtraRowName.PadRight(SamplingText.LabelWidth) + SamplingText.ExtraValue(entry, any, anyTab, SamplingMode.Both, view.InForce);
            foreach (var mode in SamplingText.SubModes.Skip(1))
            {
                if (entry?.Set(mode) is not { OwnEmpty: false } && card is null)
                {
                    continue;
                }

                yield return "  " + SamplingText.SubTitle(mode) + ":";
                foreach (var field in SamplingField.All)
                {
                    yield return "    " + field.Wire.PadRight(SamplingText.LabelWidth) + SamplingText.FieldValue(field, entry, any, anyTab, reported, mode, view.InForce, card);
                }

                yield return "    " + SamplingText.ExtraRowName.PadRight(SamplingText.LabelWidth) + SamplingText.ExtraValue(entry, any, anyTab, mode, view.InForce);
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
    private void Save(string key, Action<LlmSamplingEntry> change, string notice)
    {
        _settings.Update(d => Mutate(d, key, change));
        _changed();
        Sink.Notice(notice);
        if (_overriddenBy() is { } overriddenBy)
        {
            Sink.Warning(SettingsMenu.OverrideNotice(overriddenBy));
        }
    }

    /// <summary>The save of one set's change (2026-12-07): <see cref="Mutate(AppSettingsData, string, SamplingMode, Action{LlmSamplingEntry})"/> through the one save.</summary>
    private void Save(string key, SamplingMode sub, Action<LlmSamplingEntry> change, string notice)
    {
        _settings.Update(d => Mutate(d, key, sub, change));
        _changed();
        Sink.Notice(notice);
        if (_overriddenBy() is { } overriddenBy)
        {
            Sink.Warning(SettingsMenu.OverrideNotice(overriddenBy));
        }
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
            Save(key, sub, e => field.Set(e, null), SamplingText.ClearedNotice(named, field.Wire));
            return true;
        }

        if (!field.TryParse(text, out double value))
        {
            string keeping = field.Get(Entry(_settings.Current.LlmSampling, key)?.Set(sub)) is { } old ? SamplingField.Format(old) : SamplingText.ServerDefault;
            Sink.Error(SamplingText.RangeError(field, keeping));
            return false;
        }

        Save(key, sub, e => field.Set(e, value), SamplingText.SavedNotice(named, field.Wire, SamplingField.Format(value)));
        return true;
    }

    /// <summary>Sets or clears <paramref name="key"/>'s extra body from typed JSON; blank (or <c>{}</c>) clears it. In the set <paramref name="sub"/> (2026-12-07).</summary>
    public bool SetExtra(string key, string text, SamplingMode sub = SamplingMode.Both)
    {
        text = text.Trim();
        string named = SamplingText.Named(key, sub);
        if (text.Length == 0 || string.Equals(text, SamplingText.ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            Save(key, sub, e => e.Extra = null, SamplingText.ClearedNotice(named, SamplingText.ExtraRowName));
            return true;
        }

        if (!LlmSampling.TryParseExtra(text, out var extra, out string problem))
        {
            string keeping = SamplingText.ExtraJson(Entry(_settings.Current.LlmSampling, key)?.Set(sub)?.Extra);
            Sink.Error(SamplingText.ExtraError(problem, keeping.Length > 0 ? keeping : "(none)"));
            return false;
        }

        Save(key, sub, e => e.Extra = extra, extra is null
            ? SamplingText.ClearedNotice(named, SamplingText.ExtraRowName)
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
    /// doesn't name keep reading Both, and clearing a set brings Both's back); without a card, Hugging Face's one set
    /// (<paramref name="server"/>) fills Both. Null when there is neither.
    /// </summary>
    public static CardPlan? PlanCard(LlmSamplingEntry? entry, SamplingCard? card, ServerSampling? server)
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

        if (server is not { Source: ServerSamplingSource.HuggingFace })
        {
            return null;
        }

        // 2026-12-08, review fix #40: the plan lists only what Apply writes (a value its field accepts), and says where a mode set's own
        // value keeps winning over the Both value written, so the yes/no never promises what won't be sent.
        foreach (var field in SamplingField.All)
        {
            if (server.Value(field.Key) is not { } value || !field.Accepts(value))
            {
                continue;
            }

            if (field.Get(entry) is { } old && old != value)
            {
                changes.Add(SamplingText.CardChange(SamplingMode.Both, field.Wire, old, value));
            }

            foreach (var mode in SamplingText.SubModes.Skip(1))
            {
                if (field.Get(entry?.Set(mode)) is { } held)
                {
                    shadowed.Add(SamplingText.SetShadows(mode, field.Wire, held));
                }
            }
        }

        return new CardPlan(SamplingText.HuggingFaceSource, changes, shadowed, e =>
        {
            foreach (var field in SamplingField.All)
            {
                if (server.Value(field.Key) is { } value && field.Accepts(value))
                {
                    field.Set(e, value);
                }
            }
        });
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
    /// no yes/no, its notice naming what it replaced.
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
            if (PlanCard(Entry(_settings.Current.LlmSampling, model), SamplingCards.For(model), null) is not { } plan)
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
            _transcript.Error(SamplingText.UsageError);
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

    private static (string Word, string Tail) Split(string text)
    {
        string trimmed = text.Trim();
        int split = trimmed.IndexOfAny([' ', '\t']);
        return split < 0 ? (trimmed, "") : (trimmed[..split], trimmed[(split + 1)..].Trim());
    }

    /// <summary>The pane: the tabs until ESC, each Enter an edit of the row under the cursor.</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        var endpoint = _endpoint();
        string? model = endpoint?.ModelId;
        var server = await _serverDefaults(cancellationToken).ConfigureAwait(false);
        if (!_pane.Enabled)
        {
            foreach (var line in Lines(_settings.Current.LlmSampling, model, server, View.Of(_effective(), _cardsApply())))
            {
                _transcript.Notice(line);
            }

            return;
        }

        bool claudeApi = endpoint is not null && ClaudeApi.IsClaudeApi(endpoint.BaseUrl);
        bool openAIApi = endpoint is not null && Llm.OpenAIPlatform.OpenAIApi.IsOpenAIApi(endpoint.BaseUrl);
        var hosted = Llm.Hosted.HostedProviders.For(endpoint?.BaseUrl);
        int tab = 0;
        int cursor = 0;
        string? tabKey = null;   // the tab's model, found again by name after each rebuild (2026-12-08, review #43)
        var subs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // each tab's sub-tab, kept across the visit (2026-12-07)
        try
        {
            while (true)
            {
                var map = _settings.Current.LlmSampling;
                var view = View.Of(_effective(), _cardsApply());
                var keys = TabKeys(map, model);
                // A clear that took an extra model's tab away left the index on the next one's tab with the old cursor: the model's tab by name,
                // else the nearest tab from its top.
                int found = tabKey is null ? -1 : keys.ToList().IndexOf(tabKey);
                if (found >= 0)
                {
                    tab = found;
                }
                else
                {
                    tab = Math.Clamp(tab, 0, keys.Count - 1);
                    if (tabKey is not null)
                    {
                        cursor = 0;
                    }
                }

                var subList = keys.Select(k => subs.GetValueOrDefault(k)).ToList();
                var page = Page(map, keys, tab, claudeApi, server, openAIApi, subList, view, hosted);
                if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return;
                }

                tab = pick.Tab;
                cursor = pick.Row;
                string key = keys[tab];
                tabKey = key;
                int subIndex = Math.Max(0, pick.Sub);
                subs[key] = subIndex;
                var sub = SamplingText.SubModes[Math.Clamp(subIndex, 0, SamplingText.SubModes.Count - 1)];
                var reported = tab == 0 && key != LlmSampling.AnyModel ? server : null;
                bool apply = HasApply(key, reported);
                subList[tab] = subIndex;
                var shown = Page(map, keys, tab, claudeApi, server, openAIApi, subList, view, hosted);
                if (pick.Toggle || cursor == ToggleRowOf(apply))
                {
                    // Space on any row of the tab, or Enter on its toggle row (2026-11-27); an edit while off leaves it off. The whole tab, from any sub-tab.
                    SetOff(key, Entry(map, key) is not { Off: true });
                    continue;
                }

                if (apply && cursor == ApplyRow)
                {
                    var entry = Entry(map, key);
                    if (PlanCard(entry, SamplingCards.For(key), reported) is { } plan
                        && (plan.Changes.Count + plan.Shadowed.Count == 0
                            || await _menu.ConfirmAsync(SamplingText.ApplyCardQuestion(key, plan.Changes, plan.Shadowed), cancellationToken, close: false).ConfigureAwait(false)))
                    {
                        ApplyCard(key, plan);
                    }

                    continue;
                }

                if (cursor == ClearRowOf(apply))
                {
                    var entry = Entry(map, key);
                    bool something = sub == SamplingMode.Both ? entry is { IsEmpty: false } : entry?.Set(sub) is { OwnEmpty: false };
                    string question = sub != SamplingMode.Both ? SamplingText.ClearQuestion(SamplingText.Named(key, sub))
                        : entry is { Thinking: not null } or { NoThinking: not null } ? SamplingText.ClearWithSetsQuestion(key)
                        : SamplingText.ClearQuestion(key);
                    if (something && await _menu.ConfirmAsync(question, cancellationToken, close: false).ConfigureAwait(false))
                    {
                        ClearAll(key, sub);
                    }

                    continue;
                }

                if (cursor > ExtraRow)
                {
                    continue;   // the rule before Clear (never a stop): never a field past the last
                }

                var set = Entry(map, key)?.Set(sub);
                string initial = cursor == ExtraRow
                    ? SamplingText.ExtraJson(set?.Extra)
                    : SamplingField.All[cursor].Get(set) is { } own ? SamplingField.Format(own) : "";
                var result = await _pane.EditAsync(shown with { Hint = SettingsMenu.EditKeys }, cursor, _input, initial, allowEmpty: true, cancellationToken).ConfigureAwait(false);
                if (result is not InputResult.Submitted submitted)
                {
                    continue;
                }

                if (cursor == ExtraRow)
                {
                    SetExtra(key, submitted.Text, sub);
                }
                else
                {
                    SetField(key, SamplingField.All[cursor], submitted.Text, sub);
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }
}
