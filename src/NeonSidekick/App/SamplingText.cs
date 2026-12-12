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

    /// <summary>The <c>*</c> entry's tab title. Pinned.</summary>
    public const string AnyModelTabTitle = "any model (*)";

    /// <summary>A field no layer sets: the server's own default stands. Pinned.</summary>
    public const string ServerDefault = "(server default)";

    /// <summary>The <c>LLM sampling</c> settings row with no entry at all. Pinned.</summary>
    public const string ServerDefaults = "(server defaults)";

    /// <summary>The extra body's row name. Pinned.</summary>
    public const string ExtraRowName = "extra body";

    /// <summary>The last row of every tab: the tab's entry removed. Pinned.</summary>
    public const string ClearRowName = "clear all on this tab";

    /// <summary>The hint of the pane, which edits every row by typing. Pinned.</summary>
    public const string Keys = "Enter = edit · Space = on/off · blank = server default · ←/→ tabs · Esc = close";   // ←/→ walk the sub-tabs too since 2026-12-07, as /settings' hint says

    /// <summary>The toggle row of an on tab (2026-11-27, the off switch), above the clear row. Pinned.</summary>
    public const string TurnOffRowName = "turn this tab off";

    /// <summary>The toggle row of an off tab. Pinned.</summary>
    public const string TurnOnRowName = "turn this tab on";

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
    public static string OffNotice(string key) => $"{NoticeGlyphs.Llm}Sampling: {key} off";

    /// <summary>The status line after a tab is switched back on. Pinned.</summary>
    public static string OnNotice(string key) => $"{NoticeGlyphs.Llm}Sampling: {key} on";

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

    /// <summary>The all-models tab's caption while OpenRouter is the server (2026-12-11): only a model's own tab is sent there. Pinned.</summary>
    public const string OpenRouterAnyCaption = "OpenRouter takes only a model's own tab; this one isn't sent there.";

    /// <summary>The label column: the longest row name plus two cells.</summary>
    public static readonly int LabelWidth = SamplingField.All.Select(f => f.Wire.Length).Append(ExtraRowName.Length).Max() + 2;

    /// <summary>A tab's title: the model id, or <see cref="AnyModelTabTitle"/> for <c>*</c>; a long id cut to 32 cells with an ellipsis.</summary>
    public static string TabTitle(string key) =>
        key == LlmSampling.AnyModel ? AnyModelTabTitle : key.Length <= 32 ? key : key[..31] + "…";

    /// <summary>
    /// What a named field's row shows for <paramref name="key"/>'s tab: its own value; else, on a model's tab, the
    /// <c>*</c> value it inherits (<c>0.7 (from *)</c>); else, on the connected model's tab, what the server said it
    /// applies (<paramref name="server"/>, 2026-09-28: <see cref="ServerValue"/>); else <see cref="ServerDefault"/>.
    /// Since 2026-12-07 (the user's asks: sampling by <c>/reasoning</c>) on the sub-tab <paramref name="sub"/>: its own set's value, else
    /// what would be sent in that mode (on Both, the mode in force, <paramref name="inForce"/>) with where it comes from, in
    /// <see cref="LlmSampling.Resolve(AppSettingsData, string?, bool)"/>'s order: the mode set (<c>(from Thinking)</c>, on Both), Both (<see cref="FromBoth"/>, on a mode sub-tab),
    /// <c>*</c>'s mode set and Both (<c>(from *)</c>), the card's (<see cref="FromCard"/>, <paramref name="card"/>), the server's.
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
            return SamplingField.Format(inherited) + " (from *)";
        }

        if (field.Get(card?.For(mode)) is { } carded)
        {
            return SamplingField.Format(carded) + " " + FromCard;
        }

        return server?.Value(field.Key) is { } reported ? ServerValue(reported, server.Source) : ServerDefault;
    }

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

    /// <summary>
    /// A sub-tab's title on the strip: the mode in force wears the reasoning glyph (<c>Thinking ◔</c>, <c>No thinking ○</c>;
    /// <see cref="ReasoningLevel.Glyph"/>). Pinned.
    /// </summary>
    public static string SubTitleShown(SamplingMode mode, SamplingMode inForce, string reasoning) =>
        mode == inForce && mode != SamplingMode.Both ? SubTitle(mode) + " " + ReasoningLevel.Glyph(mode == SamplingMode.NoThinking ? "none" : reasoning) : SubTitle(mode);

    /// <summary>
    /// The card part of a model tab's caption (2026-12-07), ahead of <see cref="SourceCaption"/>: <c>Card: Qwen3.8, thinking in use.</c>,
    /// or <c>Card: Qwen3.8, off in Settings.</c> while <c>LLM sampling cards</c> is off, or (2026-12-08, review fix #13) <c>Card: Qwen3.8, not
    /// sent: local servers only.</c> on a server the cards aren't for (<paramref name="local"/> false). Pinned.
    /// </summary>
    public static string CardCaption(SamplingCard card, SamplingMode inForce, bool on, bool local = true)
    {
        ArgumentNullException.ThrowIfNull(card);
        return !on ? $"Card: {card.Name}, off in Settings."
            : !local ? $"Card: {card.Name}, not sent: local servers only."
            : $"Card: {card.Name}, {SamplingModes.Words(inForce)} in use.";
    }

    /// <summary>The key as a notice names a set (2026-12-07): <c>qwen3-8b (thinking)</c>, or the key alone for Both.</summary>
    public static string Named(string key, SamplingMode sub) => sub == SamplingMode.Both ? key : $"{key} ({SamplingModes.Words(sub)})";

    /// <summary>The clear row on a mode sub-tab (2026-12-07): <c>clear all on Thinking</c>; Both keeps <see cref="ClearRowName"/>. Pinned.</summary>
    public static string ClearRowNameFor(SamplingMode sub) => sub == SamplingMode.Both ? ClearRowName : "clear all on " + SubTitle(sub);

    /// <summary>
    /// The row that copies the card's values into the model's sets (2026-12-07), under the rule before the toggle row, on a model tab with
    /// a card or Hugging Face values. Pinned.
    /// </summary>
    public const string ApplyCardRowName = "apply card values";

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

    /// <summary>
    /// A mode set's value that keeps shadowing the Both value Hugging Face's apply writes (2026-12-08, review fix #40): <c>Thinking's top_p 0.9
    /// still applies there over Both's</c>. Pinned.
    /// </summary>
    public static string SetShadows(SamplingMode set, string wire, double value) =>
        $"{SubTitle(set)}'s {wire} {SamplingField.Format(value)} still applies there over Both's";

    /// <summary>The status line after the card's values were applied (2026-12-07), naming what they replaced. Pinned.</summary>
    public static string CardAppliedNotice(string key, string source, IReadOnlyList<string> replaced)
    {
        ArgumentNullException.ThrowIfNull(replaced);
        return $"{NoticeGlyphs.Llm}Sampling for {key}: {source} values set" + (replaced.Count > 0 ? "; replaced " + string.Join(", ", replaced) : "");
    }

    /// <summary>The source word of <see cref="CardAppliedNotice"/> for Hugging Face's one set, which fills Both. Pinned.</summary>
    public const string HuggingFaceSource = "Hugging Face";

    /// <summary><c>/sampling card</c> for a model the card table doesn't know (2026-12-07). Pinned.</summary>
    public static string NoCardError(string model) => $"No built-in card knows {model}; set its values on /sampling.";

    /// <summary>The yes/no before Both is cleared while the entry also holds mode sets (2026-12-07): they go with it. Pinned.</summary>
    public static string ClearWithSetsQuestion(string key) => $"Clear every sampling override for {key}, its Thinking and No thinking sets too?";

    /// <summary>The mode words <c>/sampling</c> takes first (2026-12-07): <c>thinking</c>, <c>nothinking</c>. Pinned.</summary>
    public const string ThinkingWord = "thinking";

    /// <summary>See <see cref="ThinkingWord"/>. Pinned.</summary>
    public const string NoThinkingWord = "nothinking";

    /// <summary><c>/sampling card</c>: the card's values into the connected model's sets, no yes/no (2026-12-07). Pinned.</summary>
    public const string CardWord = "card";

    /// <summary>The note beside <see cref="ThinkingWord"/> in the completion.</summary>
    public const string ThinkingCompletionNote = "set the values used while /reasoning is low to xhigh";

    /// <summary>The note beside <see cref="NoThinkingWord"/> in the completion.</summary>
    public const string NoThinkingCompletionNote = "set the values used under /reasoning none";

    /// <summary>The note beside <see cref="CardWord"/> in the completion.</summary>
    public const string CardCompletionNote = "copy the model card's values into Thinking and No thinking";

    /// <summary>The note beside <see cref="ClearWord"/> after a mode word in the completion (2026-12-07).</summary>
    public const string ClearSetCompletionNote = "this set's overrides";

    /// <summary>A value the server reported: <c>0.8 (server)</c>, or <c>0.6 (Hugging Face)</c> from the model card. Pinned.</summary>
    public static string ServerValue(double value, ServerSamplingSource source) =>
        SamplingField.Format(value) + (source == ServerSamplingSource.HuggingFace ? " (Hugging Face)" : " (server)");

    /// <summary>The connected model's tab caption: where its <see cref="ServerValue"/>s were read. Pinned.</summary>
    public static string SourceCaption(ServerSampling server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.Source switch
        {
            ServerSamplingSource.LlamaProps => "Defaults from llama.cpp's /props.",
            ServerSamplingSource.OllamaShow => "Defaults from Ollama's /api/show (the Modelfile's parameters).",
            _ => $"Defaults from huggingface.co/{server.Detail} (generation_config.json).",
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
    /// The extra body row's value: its JSON, or the inherited <c>*</c> one's keys, or <see cref="ServerDefault"/>'s word for none. On a mode
    /// sub-tab (2026-12-07) Both's comes before <c>*</c>'s, marked <see cref="FromBoth"/>; the bodies merge when sent (<see cref="LlmSampling.Resolve(AppSettingsData, string?, bool)"/>).
    /// </summary>
    public static string ExtraValue(LlmSamplingEntry? entry, LlmSamplingEntry? any, bool anyTab, SamplingMode sub = SamplingMode.Both, SamplingMode inForce = SamplingMode.Thinking)
    {
        // 2026-12-08, review fix #39: on Both the mode set in force is sent too (its keys merged over Both's), so it shows, marked
        // FromSet, after Both's own or alone; the row no longer reads (none) while a Thinking seed goes out.
        string? inForceSet = sub == SamplingMode.Both && inForce != SamplingMode.Both && entry?.Set(inForce)?.Extra is { Count: > 0 } set
            ? ExtraJson(set) + " " + FromSet(inForce)
            : null;
        return entry?.Set(sub)?.Extra is { Count: > 0 } own ? ExtraJson(own) + (inForceSet is null ? "" : LlmSampling.DescribeSeparator + inForceSet)
            : inForceSet is not null ? inForceSet
            : sub != SamplingMode.Both && entry?.Extra is { Count: > 0 } both ? ExtraJson(both) + " " + FromBoth
            : !anyTab && (any?.Set(sub == SamplingMode.Both ? inForce : sub)?.Extra is { Count: > 0 } anySet ? anySet : any?.Extra) is { Count: > 0 } inherited ? ExtraJson(inherited) + " (from *)"
            : "(none)";
    }

    /// <summary>
    /// The <c>LLM sampling</c> settings row: the keys that have an entry (<c>*</c> first), an off one marked <see cref="OffMark"/>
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
            .Select(p => p.Key + (p.Value.Off ? OffMark : "")));
    }

    /// <summary>The status line after a save: <c>🖥️ Sampling for qwen3-8b: temperature 0.6</c>. Pinned.</summary>
    public static string SavedNotice(string key, string name, string value) => $"{NoticeGlyphs.Llm}Sampling for {key}: {name} {value}";

    /// <summary>The status line after a field is cleared. Pinned.</summary>
    public static string ClearedNotice(string key, string name) => $"{NoticeGlyphs.Llm}Sampling for {key}: {name} back to the server's default";

    /// <summary>The status line after a whole tab is cleared. Pinned.</summary>
    public static string ClearedAllNotice(string key) => $"{NoticeGlyphs.Llm}Sampling for {key}: every override cleared";

    /// <summary>The yes/no before a tab is cleared. Pinned.</summary>
    public static string ClearQuestion(string key) => $"Clear every sampling override for {key}?";

    /// <summary>The refusal of a value out of range, the saved one kept. Pinned.</summary>
    public static string RangeError(SamplingField field, string keeping)
    {
        ArgumentNullException.ThrowIfNull(field);
        return $"{field.Wire} must be {field.RangeText}; keeping {keeping}.";
    }

    /// <summary>The refusal of an extra body. Pinned.</summary>
    public static string ExtraError(string problem, string keeping) => $"The {ExtraRowName} {problem}; keeping {keeping}.";

    /// <summary>What <c>/sampling</c> with arguments answers when nothing is connected to set them for. Pinned.</summary>
    public const string NoModelError = "No model is connected, so there is nothing to set; use /sampling alone to edit any model (*).";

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

    /// <summary>The note beside <c>&lt;field&gt; clear</c> and <c>extra clear</c> in the completion (2026-10-27): the server's default again.</summary>
    public const string ClearFieldCompletionNote = "take this override off: the server's default again";
}
