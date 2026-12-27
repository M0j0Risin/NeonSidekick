using System.Text.Json;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The wording of <c>/sampling</c> and its pane (<see cref="SamplingMenu"/>, 2026-09-28, the user's ask: sampling overrides
/// per model): the labels, the values as the rows show them, the notices and the refusals. Everything the user reads
/// about sampling is here, so the tests can pin it.
/// </summary>
public static class SamplingText
{
    /// <summary>The pane's title and the crumb of its edits. Pinned.</summary>
    public const string Label = "🎲 Sampling";

    /// <summary>The current model's tab title (2026-12-26, the user's ask: which tab is active wasn't plain when each was a model's id). Pinned.</summary>
    public const string ThisModelTabTitle = "This model";

    /// <summary>The <c>*</c> entry's tab title, <c>any model (*)</c> until 2026-12-26: the strip names roles, and nothing on it explained the star. Pinned.</summary>
    public const string AnyModelTabTitle = "Any model";

    /// <summary>The title of the tab listing the other models that hold something (2026-12-26, the user's pick: in a list, not a tab each). Pinned.</summary>
    public static string OthersTabTitle(int count) => $"Other models ({count})";

    /// <summary>
    /// The key as a notice or a question names it (2026-12-26): a model's id, or <c>the Any model tab</c> for <c>*</c>. Never plain "any model":
    /// "Clear every sampling override for any model?" reads as all of them. A name already made stays as it is. Pinned.
    /// </summary>
    public static string KeyName(string key) => key == LlmSampling.AnyModel ? "the " + AnyModelTabTitle + " tab" : key;

    /// <summary>A field no layer sets: the server's own default stands. Pinned.</summary>
    public const string ServerDefault = "(server default)";

    /// <summary>The <c>Common › Sampling</c> settings row with no entry at all. Pinned.</summary>
    public const string ServerDefaults = "(server defaults)";

    /// <summary>The extra body's row name. Pinned.</summary>
    public const string ExtraRowName = "extra body";

    /// <summary>The last row of every tab: the tab's entry removed. Pinned.</summary>
    public const string ClearRowName = "Clear all on this tab";

    /// <summary>The hint of the pane, which edits every row by typing. <c>blank = clear</c> since 2026-12-26 (the last-10 review's #45): the server's default is only one of what may fill the row then. Pinned.</summary>
    public const string Keys = "Enter = edit · Space = on/off · blank = clear · ←/→ = tabs · Esc = close";   // ←/→ walk the sub-tabs too since 2026-12-07, as /settings' hint says

    /// <summary>The hint of the <see cref="OthersTabTitle"/> tab (2026-12-26). Pinned.</summary>
    public const string OthersKeys = "Enter = open · Space = on/off · Del = clear · ←/→ = tabs · Esc = close";

    /// <summary>The hint of another model's own page (2026-12-26): <see cref="Keys"/>, going back to the list. Pinned.</summary>
    public const string ModelKeys = "Enter = edit · Space = on/off · blank = clear · ←/→ = tabs · Esc = back";

    /// <summary>The toggle row of an on tab (2026-11-27, the off switch), above the clear row. Pinned.</summary>
    public const string TurnOffRowName = "Turn this tab off";

    /// <summary>The toggle row of an off tab. Pinned.</summary>
    public const string TurnOnRowName = "Turn this tab on";

    /// <summary>The toggle row on another model's own page (2026-12-26), whose tabs are the sets: "this tab" would read as one of them. Pinned.</summary>
    public const string TurnModelOffRowName = "Turn this model off";

    /// <summary>See <see cref="TurnModelOffRowName"/>. Pinned.</summary>
    public const string TurnModelOnRowName = "Turn this model on";

    /// <summary>The clear row on another model's own page, on Both (2026-12-26): the whole entry. Pinned.</summary>
    public const string ClearModelRowName = "Clear all for this model";

    /// <summary>An off tab's title ends with this, and so does its key in <see cref="Summary"/>. Pinned.</summary>
    public const string OffMark = " (off)";

    /// <summary>
    /// An off tab's caption (2026-11-27), in place of the source caption: a model's gets the server's defaults, the <c>*</c> tab lends
    /// nothing. Pinned.
    /// </summary>
    public static string OffCaption(bool anyTab) => anyTab
        ? "Off: no model falls back to these; your values are kept."
        : "Off: this model gets the server's own defaults; your values are kept.";

    /// <summary>The status line after a tab is switched off. Pinned.</summary>
    public static string OffNotice(string key) => $"{NoticeGlyphs.Llm}Sampling: {KeyName(key)} off";

    /// <summary>The status line after a tab is switched back on. Pinned.</summary>
    public static string OnNotice(string key) => $"{NoticeGlyphs.Llm}Sampling: {KeyName(key)} on";

    /// <summary><c>/sampling off</c>: the connected model's tab off (2026-11-27). Pinned.</summary>
    public const string OffWord = "off";

    /// <summary><c>/sampling on</c>: back on. Pinned.</summary>
    public const string OnWord = "on";

    /// <summary>The note beside <see cref="OffWord"/> in the completion.</summary>
    public const string OffCompletionNote = "the server's own defaults for the connected model, your values kept";

    /// <summary>The note beside <see cref="OnWord"/> in the completion.</summary>
    public const string OnCompletionNote = "the connected model's overrides back on";

    /// <summary>The caption while the Anthropic API is connected: its requests carry none of this. Pinned.</summary>
    public const string ClaudeApiCaption = "The Anthropic API ignores sampling; these apply to OpenAI-compatible servers.";

    /// <summary>The caption while the OpenAI API is the server (2026-10-03): its client sends none of these. Pinned.</summary>
    public const string OpenAIApiCaption = "The OpenAI API ignores sampling; these apply to local servers.";

    /// <summary>The caption while Gemini's own API is the server (2026-12-11): its client sends none of these. Pinned.</summary>
    public const string GeminiCaption = "Google Gemini ignores sampling; these apply to local servers.";

    /// <summary>The caption while the Claude Code server is the server (2026-12-26): <c>claude</c> takes none of these, and the pane never said so. Pinned.</summary>
    public const string ClaudeCodeCaption = "Claude Code ignores sampling; these apply to local servers.";

    /// <summary>The <see cref="AnyModelTabTitle"/> tab's caption while OpenRouter is the server (2026-12-11): only a model's own values are sent there. Pinned.</summary>
    public const string OpenRouterAnyCaption = "OpenRouter takes only This model's values; these aren't sent there.";

    /// <summary>The <see cref="AnyModelTabTitle"/> tab's caption (2026-12-26). Pinned.</summary>
    public const string AnyModelCaption = "Fills in what a model's own tab leaves blank.";

    /// <summary>
    /// What a page's caption says while <paramref name="variable"/> rules the launch (2026-12-26, the last-10 review's #53): its values lie over every
    /// entry and turn an off one on, so nothing shown is said to be in use. Pinned.
    /// </summary>
    public static string OverriddenCaption(string variable) => $"{variable} is what is sent for this launch; these are the saved values.";

    /// <summary>The <see cref="OthersTabTitle"/> tab's caption, whatever the server (2026-12-26). Pinned.</summary>
    public const string OthersCaption = "Saved for other models; each applies when you switch to it.";

    /// <summary>
    /// What leads the <see cref="ThisModelTabTitle"/> tab's caption (2026-12-26): the whole id. Not "connected": the session keeps its model while
    /// the server doesn't answer. Pinned.
    /// </summary>
    public static string CurrentModel(string id) => $"{id}, the current model.";

    /// <summary>What leads the caption of another model's own page (2026-12-26). Pinned.</summary>
    public static string NotCurrentModel(string id) => $"{id}, not the current model; applies when you switch to it.";

    /// <summary>The label column: the longest row name plus two cells.</summary>
    public static readonly int LabelWidth = SamplingField.All.Select(f => f.Wire.Length).Append(ExtraRowName.Length).Max() + 2;

    /// <summary>The title of another model's own page (2026-12-26): the pane's, then the id, a long one cut to 32 cells with an ellipsis. Pinned.</summary>
    public static string ModelTitle(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Label + " › " + (key.Length <= 32 ? key : key[..31] + "…");
    }

    /// <summary>A part's heading in the plain lines (2026-12-26): <c>This model: qwen3-8b</c>, <c>Any model</c>, <c>Other model: gemma</c>. Pinned.</summary>
    internal static string LinesHeading(SamplingMenu.SamplingTab role, string key) => role switch
    {
        SamplingMenu.SamplingTab.This => ThisModelTabTitle + ": " + key,
        SamplingMenu.SamplingTab.Any => AnyModelTabTitle,
        _ => "Other model: " + key,
    };

    /// <summary>
    /// What an entry holds, for its row on the <see cref="OthersTabTitle"/> tab (2026-12-26): Both's fields, then each mode set's under its name,
    /// <c>top_k 20 · Thinking: temperature 1</c>, an extra body's by name alone, as <see cref="LlmSampling.Describe"/> says them. Empty for an entry
    /// that is only off. Pinned.
    /// </summary>
    public static string EntryWords(LlmSamplingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var sets = new List<string>();
        foreach (var mode in SubModes)
        {
            var set = entry.Set(mode);
            var parts = SamplingField.All.Where(f => f.Get(set) is not null).Select(f => f.Wire + " " + SamplingField.Format(f.Get(set)!.Value))
                .Concat(set?.Extra?.Keys.Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>()).ToList();
            if (parts.Count > 0)
            {
                sets.Add((mode == SamplingMode.Both ? "" : SubTitle(mode) + ": ") + string.Join(LlmSampling.DescribeSeparator, parts));
            }
        }

        return string.Join(LlmSampling.DescribeSeparator, sets);
    }

    /// <summary>
    /// What a named field's row shows for <paramref name="key"/>'s tab: its own value; else, on a model's tab, the
    /// <c>*</c> value it inherits (<c>0.7 (from Any model)</c>, <see cref="FromAny"/>); else, on the connected model's tab, what the server said it
    /// applies (<paramref name="server"/>, 2026-09-28: <see cref="ServerValue"/>); else <see cref="ServerDefault"/>.
    /// Since 2026-12-07 (the user's asks: sampling by <c>/reasoning</c>) on the sub-tab <paramref name="sub"/>: its own set's value, else
    /// what would be sent in that mode (on Both, the mode in force, <paramref name="inForce"/>) with where it comes from, in
    /// <see cref="LlmSampling.Resolve(AppSettingsData, string?, bool)"/>'s order: the mode set (<c>(from Thinking)</c>, on Both), Both (<see cref="FromBoth"/>, on a mode sub-tab),
    /// <c>*</c>'s mode set and Both (<see cref="FromAny"/>), the card's (<see cref="FromCard"/>, <paramref name="card"/>), the server's.
    /// </summary>
    public static string FieldValue(SamplingField field, LlmSamplingEntry? entry, LlmSamplingEntry? any, bool anyTab, ServerSampling? server = null,
        SamplingMode sub = SamplingMode.Both, SamplingMode inForce = SamplingMode.Thinking, SamplingCard? card = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (field.Get(entry?.Set(sub)) is { } own)
        {
            return SamplingField.Format(own);
        }

        var mode = sub == SamplingMode.Both ? inForce : sub;
        if (sub == SamplingMode.Both && field.Get(entry?.Set(mode)) is { } fromSet)
        {
            return SamplingField.Format(fromSet) + " " + FromSet(mode);
        }

        if (sub != SamplingMode.Both && field.Get(entry) is { } fromBoth)
        {
            return SamplingField.Format(fromBoth) + " " + FromBoth;
        }

        if (!anyTab && (field.Get(any?.Set(mode)) ?? field.Get(any)) is { } inherited)
        {
            return SamplingField.Format(inherited) + " " + FromAny;
        }

        if (field.Get(card?.For(mode)) is { } carded)
        {
            return SamplingField.Format(carded) + " " + FromCard;
        }

        return server?.Value(field.Key) is { } reported ? ServerValue(reported) : ServerDefault;
    }

    /// <summary>A value a model's tab takes from the <c>*</c> entry: <c>(from *)</c> until 2026-12-26, when the strip stopped explaining the star. Pinned.</summary>
    public const string FromAny = "(from " + AnyModelTabTitle + ")";

    /// <summary>A value a mode sub-tab takes from Both (2026-12-07). Pinned.</summary>
    public const string FromBoth = "(from Both)";

    /// <summary>A value from the model card's set for the mode (2026-12-07, <see cref="SamplingCards"/>). Pinned.</summary>
    public const string FromCard = "(card)";

    /// <summary>A value the Both sub-tab shows from the mode set in force (2026-12-07): <c>(from Thinking)</c>. Pinned.</summary>
    public static string FromSet(SamplingMode mode) => "(from " + SubTitle(mode) + ")";

    /// <summary>The sub-tabs in order (2026-12-07, the user's pick): Both, Thinking, No thinking.</summary>
    public static IReadOnlyList<SamplingMode> SubModes { get; } = [SamplingMode.Both, SamplingMode.Thinking, SamplingMode.NoThinking];

    /// <summary>A sub-tab's title: <c>Both</c>, <c>Thinking</c>, <c>No thinking</c>. Pinned.</summary>
    public static string SubTitle(SamplingMode mode) => mode switch
    {
        SamplingMode.Thinking => "Thinking",
        SamplingMode.NoThinking => "No thinking",
        _ => "Both",
    };

    /// <summary>What the mode in use wears on the strip (2026-12-26): the reasoning glyph before it read as a level, not as "active". Pinned.</summary>
    public const string InUseMark = " ● in use";

    /// <summary>
    /// A sub-tab's title on the strip: <c>Thinking ● in use</c> for the mode in force (<see cref="InUseMark"/>), while the tab's values are sent
    /// (<paramref name="sent"/>). Pinned.
    /// </summary>
    public static string SubTitleShown(SamplingMode mode, SamplingMode inForce, bool sent) =>
        sent && mode == inForce && mode != SamplingMode.Both ? SubTitle(mode) + InUseMark : SubTitle(mode);

    /// <summary>
    /// The card part of a model tab's caption (2026-12-07), ahead of <see cref="SourceCaption"/>: <c>Card: Qwen3.8, thinking in use.</c>,
    /// or <c>Card: Qwen3.8, off in Settings.</c> while <c>Common › Sampling cards</c> is off, or (2026-12-08, review fix #13) <c>Card: Qwen3.8, not
    /// sent: local servers only.</c> on a server the cards aren't for (<paramref name="local"/> false). Pinned.
    /// </summary>
    public static string CardCaption(SamplingCard card, SamplingMode inForce, bool on, bool local = true)
    {
        ArgumentNullException.ThrowIfNull(card);
        return !on ? $"Card: {card.Name}, off in Settings."
            : !local ? $"Card: {card.Name}, not sent: local servers only."
            : $"Card: {card.Name}, {SamplingModes.Words(inForce)} in use.";
    }

    /// <summary>
    /// The card part of another model's caption (2026-12-26): <c>Card: Qwen3.</c>, or <c>Card: Qwen3, off in Settings.</c>; never "in use", nor what the
    /// connected server takes, which is the current model's, unless it is one no card ever goes to (<paramref name="local"/> false: OpenRouter, the
    /// last-10 review's #8). Pinned.
    /// </summary>
    public static string OtherCardCaption(SamplingCard card, bool on, bool local = true)
    {
        ArgumentNullException.ThrowIfNull(card);
        return on && local ? $"Card: {card.Name}." : CardCaption(card, SamplingMode.Thinking, on, local);
    }

    /// <summary>The key as a notice names a set (2026-12-07): <c>qwen3-8b (thinking)</c>, or the key alone for Both.</summary>
    public static string Named(string key, SamplingMode sub) => sub == SamplingMode.Both ? KeyName(key) : $"{KeyName(key)} ({SamplingModes.Words(sub)})";

    /// <summary>The clear row on a mode sub-tab (2026-12-07): <c>Clear all on Thinking</c>; Both keeps <see cref="ClearRowName"/>, or <see cref="ClearModelRowName"/> on another model's page. Pinned.</summary>
    public static string ClearRowNameFor(SamplingMode sub, bool ownPage = false) => sub == SamplingMode.Both ? ownPage ? ClearModelRowName : ClearRowName : "Clear all on " + SubTitle(sub);

    /// <summary>
    /// The row that copies the card's values into the model's sets (2026-12-07), under the rule before the toggle row, on a model tab with
    /// a card. Pinned.
    /// </summary>
    public const string ApplyCardRowName = "Apply card values";

    /// <summary>
    /// The yes/no before the card's values overwrite your own (2026-12-07): each change, then each Both value the card's fields will
    /// shadow. Pinned.
    /// </summary>
    public static string ApplyCardQuestion(string key, IReadOnlyList<string> changes, IReadOnlyList<string> shadowed)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(shadowed);
        string list = string.Join("; ", changes.Concat(shadowed));
        return $"Apply the card's values to {key}? {list}.";
    }

    /// <summary>One overwritten value in <see cref="ApplyCardQuestion"/> and the notice: <c>Thinking temperature 0.6 → 1</c>. Pinned.</summary>
    public static string CardChange(SamplingMode set, string wire, double old, double value) =>
        $"{SubTitle(set)} {wire} {SamplingField.Format(old)} → {SamplingField.Format(value)}";

    /// <summary>A Both value the card's set shadows (2026-12-07): <c>Both's top_p 0.9 stops applying here; the card names top_p</c>. Pinned.</summary>
    public static string CardShadows(string wire, double value) =>
        $"Both's {wire} {SamplingField.Format(value)} stops applying here; the card names {wire}";

    /// <summary>The status line after the card's values were applied (2026-12-07), naming what they replaced. Pinned.</summary>
    public static string CardAppliedNotice(string key, string source, IReadOnlyList<string> replaced)
    {
        ArgumentNullException.ThrowIfNull(replaced);
        return $"{NoticeGlyphs.Llm}Sampling for {KeyName(key)}: {source} values set" + (replaced.Count > 0 ? "; replaced " + string.Join(", ", replaced) : "");
    }

    /// <summary><c>/sampling card</c> for a model the card table doesn't know (2026-12-07). Pinned.</summary>
    public static string NoCardError(string model) => $"No built-in card knows {model}; set its values on /sampling.";

    /// <summary>The yes/no before Both is cleared while the entry also holds mode sets (2026-12-07): they go with it. Pinned.</summary>
    public static string ClearWithSetsQuestion(string key) => $"Clear every sampling override for {KeyName(key)}, its Thinking and No thinking sets too?";

    /// <summary>The mode words <c>/sampling</c> takes first (2026-12-07): <c>thinking</c>, <c>nothinking</c>. Pinned.</summary>
    public const string ThinkingWord = "thinking";

    /// <summary>See <see cref="ThinkingWord"/>. Pinned.</summary>
    public const string NoThinkingWord = "nothinking";

    /// <summary><c>/sampling card</c>: the card's values into the connected model's sets, no yes/no (2026-12-07). Pinned.</summary>
    public const string CardWord = "card";

    /// <summary>The note beside <see cref="ThinkingWord"/> in the completion.</summary>
    public const string ThinkingCompletionNote = "set the values used while the model thinks";

    /// <summary>The note beside <see cref="NoThinkingWord"/> in the completion.</summary>
    public const string NoThinkingCompletionNote = "set the values used under /reasoning none";

    /// <summary>The note beside <see cref="CardWord"/> in the completion.</summary>
    public const string CardCompletionNote = "copy the model card's values into Thinking and No thinking";

    /// <summary>The note beside <see cref="ClearWord"/> after a mode word in the completion (2026-12-07).</summary>
    public const string ClearSetCompletionNote = "this set's overrides";

    /// <summary>A value the server reported: <c>0.8 (server)</c>. Pinned.</summary>
    public static string ServerValue(double value) => SamplingField.Format(value) + " (server)";

    /// <summary>The connected model's tab caption: where its <see cref="ServerValue"/>s were read. Pinned.</summary>
    public static string SourceCaption(ServerSampling server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.Source switch
        {
            ServerSamplingSource.LlamaProps => "Defaults from llama.cpp's /props.",
            _ => "Defaults from Ollama's /api/show (the Modelfile's parameters).",
        };
    }

    /// <summary>The extra body as its row shows it and its edit starts from: compact JSON, or empty for none.</summary>
    public static string ExtraJson(Dictionary<string, JsonElement>? extra)
    {
        if (extra is not { Count: > 0 })
        {
            return "";
        }

        return "{" + string.Join(",", extra.Select(p => "\"" + JsonEncodedText.Encode(p.Key).ToString() + "\"" + ":" + p.Value.GetRawText())) + "}";
    }

    /// <summary>
    /// The extra body row's value: every layer that adds a key to what is sent, each with where it comes from, the row's own whole and first
    /// (2026-12-26, the last-10 review's #65: it stopped at the first layer with a body, though they merge, so a sent <c>seed</c> could stand nowhere).
    /// In <see cref="LlmSampling.Resolve(AppSettingsData, string?, bool, SamplingMode, bool)"/>'s order, the winner of a key showing it: the mode's set
    /// (<see cref="FromSet"/>, on Both the mode in force's), Both (<see cref="FromBoth"/>), then <c>*</c>'s set and Both together
    /// (<see cref="FromAny"/>). <see cref="NoExtra"/> for none.
    /// </summary>
    public static string ExtraValue(LlmSamplingEntry? entry, LlmSamplingEntry? any, bool anyTab, SamplingMode sub = SamplingMode.Both, SamplingMode inForce = SamplingMode.Thinking)
    {
        var mode = sub == SamplingMode.Both ? inForce : sub;
        var parts = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var own = entry?.Set(sub)?.Extra;
        if (own is { Count: > 0 })
        {
            parts.Add(ExtraJson(own));   // what the row's edit starts from, a key the mode in force's set wins included
        }

        if (sub == SamplingMode.Both && mode != SamplingMode.Both)
        {
            Add(entry?.Set(mode)?.Extra, FromSet(mode));   // 2026-12-08, review fix #39: it goes out too, over Both's
        }

        seen.UnionWith(own?.Keys ?? Enumerable.Empty<string>());
        if (sub != SamplingMode.Both)
        {
            Add(entry?.Extra, FromBoth);
        }

        if (!anyTab)
        {
            var lent = new Dictionary<string, JsonElement>(any?.Set(mode)?.Extra ?? [], StringComparer.Ordinal);
            foreach (var (name, value) in any?.Extra ?? [])
            {
                lent.TryAdd(name, value);
            }

            Add(lent, FromAny);
        }

        return parts.Count == 0 ? NoExtra : string.Join(LlmSampling.DescribeSeparator, parts);

        void Add(Dictionary<string, JsonElement>? extra, string from)
        {
            var added = (extra ?? []).Where(p => seen.Add(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            if (added.Count > 0)
            {
                parts.Add(ExtraJson(added) + " " + from);
            }
        }
    }

    /// <summary>The extra body row with nothing in any layer. Pinned.</summary>
    public const string NoExtra = "(none)";

    /// <summary>
    /// The <c>Common › Sampling</c> settings row: the keys that have an entry (<see cref="AnyModelTabTitle"/> first, for <c>*</c>), an off one marked <see cref="OffMark"/>
    /// (2026-11-27), or <see cref="ServerDefaults"/>. Pinned.
    /// </summary>
    public static string Summary(Dictionary<string, LlmSamplingEntry>? map)
    {
        var keys = map?.Where(p => p.Value is { IsEmpty: false }).ToList() ?? [];
        if (keys.Count == 0)
        {
            return ServerDefaults;
        }

        return string.Join(", ", keys.OrderBy(p => p.Key == LlmSampling.AnyModel ? 0 : 1).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => (p.Key == LlmSampling.AnyModel ? AnyModelTabTitle : p.Key) + (p.Value.Off ? OffMark : "")));
    }

    /// <summary>The status line after a save: <c>🖥️ Sampling for qwen3-8b: temperature 0.6</c>. Pinned.</summary>
    public static string SavedNotice(string key, string name, string value) => $"{NoticeGlyphs.Llm}Sampling for {KeyName(key)}: {name} {value}";

    /// <summary>
    /// The status line after a field is cleared: what its row shows now (<paramref name="now"/>), <c>temperature cleared, now 0.7 (from Any model)</c>,
    /// the server's default only when nothing else fills it (2026-12-26, the last-10 review's #45); null, plainly cleared. Pinned.
    /// </summary>
    public static string ClearedNotice(string key, string name, string? now) =>
        $"{NoticeGlyphs.Llm}Sampling for {KeyName(key)}: {name} " + (now is null ? "cleared" : now is ServerDefault or NoExtra ? "back to the server's default" : "cleared, now " + now);

    /// <summary>The status line after a whole tab is cleared. Pinned.</summary>
    public static string ClearedAllNotice(string key) => $"{NoticeGlyphs.Llm}Sampling for {KeyName(key)}: every override cleared";

    /// <summary>The yes/no before a tab is cleared. Pinned.</summary>
    public static string ClearQuestion(string key) => $"Clear every sampling override for {KeyName(key)}?";

    /// <summary>The refusal of a value out of range, the saved one kept. Pinned.</summary>
    public static string RangeError(SamplingField field, string keeping)
    {
        ArgumentNullException.ThrowIfNull(field);
        return $"{field.Wire} must be {field.RangeText}; keeping {keeping}.";
    }

    /// <summary>The refusal of an extra body. Pinned.</summary>
    public static string ExtraError(string problem, string keeping) => $"The {ExtraRowName} {problem}; keeping {keeping}.";

    /// <summary>What <c>/sampling</c> with arguments answers when nothing is connected to set them for. Pinned.</summary>
    public const string NoModelError = "No model is connected, so there is nothing to set; use /sampling alone to edit the " + AnyModelTabTitle + " tab.";

    /// <summary>What <c>/sampling</c> answers to arguments it cannot read. Pinned.</summary>
    public static readonly string UsageError =
        "/sampling takes nothing (the pane), [thinking|nothinking] <field> <value>|clear, [thinking|nothinking] extra <json>|clear, "
        + "[thinking|nothinking] clear, card, off or on; <field> is one of "
        + string.Join(", ", SamplingField.All.Select(f => f.Wire)) + ".";   // the mode words and card since 2026-12-07

    /// <summary>The word that clears a field, or the whole entry alone. Pinned.</summary>
    public const string ClearWord = "clear";

    /// <summary>The word for the extra body in <c>/sampling extra {…}</c>. Pinned.</summary>
    public const string ExtraWord = "extra";

    /// <summary>The note beside a field in <c>/sampling</c>'s completion: its range.</summary>
    public static string CompletionNote(SamplingField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.RangeText;
    }

    /// <summary>The note beside <see cref="ExtraWord"/> in the completion.</summary>
    public const string ExtraCompletionNote = "a JSON object of extra request fields";

    /// <summary>The note beside <see cref="ClearWord"/> in the completion.</summary>
    public const string ClearCompletionNote = "every override of the connected model";

    /// <summary>The note beside <c>&lt;field&gt; clear</c> and <c>extra clear</c> in the completion (2026-10-27).</summary>
    public const string ClearFieldCompletionNote = "take this override off";
}
