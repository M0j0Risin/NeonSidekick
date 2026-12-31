using System.Text.Json;
using NeonSidekick.Files;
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

    /// <summary>
    /// The title of the tab listing the other models that hold something (2026-12-26, the user's pick: in a list, not a tab each). Their count is the tab's
    /// badge, <c>Other models²</c>, since 2026-12-29 (the user's ask: the raised numbers <c>/tools</c> has); <c>Other models (2)</c> until then. Pinned.
    /// </summary>
    public const string OthersTabTitle = "Other models";

    /// <summary>
    /// The key as a notice or a question names it (2026-12-26): a model's id, or <c>the Any model tab</c> for <c>*</c>. Never plain "any model":
    /// "Clear every sampling override for any model?" reads as all of them. A name already made stays as it is. Pinned.
    /// </summary>
    public static string KeyName(string key) => key == LlmSampling.AnyModel ? "the " + AnyModelTabTitle + " tab" : key;

    /// <summary>The mark of a fixed seed on the lower rule (2026-12-30, the user's idea). Pinned.</summary>
    public const string SeedGlyph = "🌱";

    /// <summary>The lower rule's item while a fixed seed is sent: <c>🌱 313</c>. Pinned.</summary>
    public static string SeedRule(long seed) => SeedGlyph + " " + seed.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A field no layer sets: the server's own default stands. Pinned.</summary>
    public const string ServerDefault = "(server default)";

    /// <summary>The <c>Sampling › Your values</c> settings row with no entry at all. Pinned.</summary>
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
    /// A line of the values tabs' caption (2026-12-29, the user's ask: one run of text said neither what it was about nor whether a card was in use): the
    /// <paramref name="mark"/> (the <see cref="CardUse"/>'s, a blank on the other lines), its label in one column, its words. Pinned.
    /// </summary>
    private static string CaptionLine(string label, string words, string mark = " ") => mark + " " + label.PadRight(CaptionLabelWidth) + words;

    private const int CaptionLabelWidth = 9;

    /// <summary>
    /// The <see cref="ThisModelTabTitle"/> tab's first line: the whole id, <c>  Model    qwen3-8b</c>. Not "connected": the session keeps its model while
    /// the server doesn't answer. Pinned.
    /// </summary>
    public static string ModelLine(string id) => CaptionLine("Model", id);

    /// <summary>The first line of another model's own page (2026-12-26). Pinned.</summary>
    public static string OtherModelLine(string id) => CaptionLine("Model", id + ", not the current model; applies when you switch to it");

    /// <summary>The label column: the longest row name plus two cells.</summary>
    public static readonly int LabelWidth = SamplingField.All.Select(f => f.Wire.Length).Append(ExtraRowName.Length).Max() + 2;

    /// <summary>The title of another model's own page (2026-12-26): the pane's, then the id, a long one cut to 32 cells with an ellipsis. Pinned.</summary>
    public static string ModelTitle(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Label + " › " + (key.Length <= 32 ? key : TextCut.Safe(key, 31) + "…");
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

    /// <summary>Which layer gives a field its value (2026-12-29): what its row names, and what the card's line is worked out from.</summary>
    public enum ValueFrom
    {
        /// <summary>No layer: the server's own default, unknown.</summary>
        Nothing,

        /// <summary>The shown set's own.</summary>
        Own,

        /// <summary>The mode in force's set, on Both.</summary>
        ModeSet,

        /// <summary>Both, on a mode sub-tab.</summary>
        Both,

        /// <summary>The <c>*</c> entry's.</summary>
        Any,

        /// <summary>The model card's, sent by the app.</summary>
        Card,

        /// <summary>What the server said it applies.</summary>
        Server,
    }

    /// <summary>A field's value and the layer it comes from, in <see cref="FieldValue"/>'s order; <see cref="ValueFrom.Nothing"/> with none.</summary>
    internal static (double Value, ValueFrom From) Value(SamplingField field, LlmSamplingEntry? entry, LlmSamplingEntry? any, bool anyTab, ServerSampling? server,
        SamplingMode sub, SamplingMode inForce, SamplingCard? card)
    {
        var mode = sub == SamplingMode.Both ? inForce : sub;
        return field.Get(entry?.Set(sub)) is { } own ? (own, ValueFrom.Own)
            : sub == SamplingMode.Both && field.Get(entry?.Set(mode)) is { } fromSet ? (fromSet, ValueFrom.ModeSet)
            : sub != SamplingMode.Both && field.Get(entry) is { } fromBoth ? (fromBoth, ValueFrom.Both)
            : !anyTab && (field.Get(any?.Set(mode)) ?? field.Get(any)) is { } inherited ? (inherited, ValueFrom.Any)
            : field.Get(card?.For(mode)) is { } carded ? (carded, ValueFrom.Card)
            : server?.Value(field.Key) is { } reported ? (reported, ValueFrom.Server)
            : (0, ValueFrom.Nothing);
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
        var (value, from) = Value(field, entry, any, anyTab, server, sub, inForce, card);
        return from switch
        {
            ValueFrom.Own => SamplingField.Format(value),
            ValueFrom.ModeSet => SamplingField.Format(value) + " " + FromSet(sub == SamplingMode.Both ? inForce : sub),
            ValueFrom.Both => SamplingField.Format(value) + " " + FromBoth,
            ValueFrom.Any => SamplingField.Format(value) + " " + FromAny,
            ValueFrom.Card => SamplingField.Format(value) + " " + FromCard,
            ValueFrom.Server => ServerValue(value),
            _ => ServerDefault,
        };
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

    /// <summary>
    /// Whether <paramref name="mode"/>'s set is the one left out now, so its sub-tab is dim (<see cref="UI.MenuTab.Off"/>, 2026-12-29, the user's pick; the
    /// mode in force said <c>● in use</c> until then, words in a title that moved the tab beside it): the tab's values are <paramref name="sent"/> and
    /// the other mode is in force. Never Both, which goes with either.
    /// </summary>
    public static bool Unsent(SamplingMode mode, SamplingMode inForce, bool sent) => sent && mode != SamplingMode.Both && mode != inForce;

    /// <summary>How much of a model's card is in effect (2026-12-29): the mark its line opens with.</summary>
    public enum CardUse
    {
        /// <summary>No card known: <c>–</c>.</summary>
        None,

        /// <summary>Every value the card names for the mode: <c>✓</c>.</summary>
        InUse,

        /// <summary>Some of them: <c>◐</c>.</summary>
        Partly,

        /// <summary>None of them: <c>✗</c>.</summary>
        NotInUse,
    }

    /// <summary>
    /// The state of a model's card for one mode (2026-12-29, the user's ask: whether it is applied was not plain, "thinking in use" said even while your own
    /// values replaced all of it). Worked out from the values in effect, never from the setting: the embedded server starts with its card's values, so a card
    /// can be in use with <i>Model cards</i> off.
    /// </summary>
    /// <param name="Use">How much of it is in effect.</param>
    /// <param name="From">Where every value in effect comes from, when it is one place: <see cref="ValueFrom.Own"/> for your own sets, <see cref="ValueFrom.Server"/>
    /// for the server's own defaults; else <see cref="ValueFrom.Card"/>.</param>
    /// <param name="Missing">The wire names whose value isn't the card's, under <see cref="CardUse.Partly"/>.</param>
    /// <param name="Why">Why nothing of it is, under <see cref="CardUse.NotInUse"/>.</param>
    public sealed record CardState(CardUse Use, ValueFrom From, IReadOnlyList<string> Missing, string? Why);

    /// <summary>
    /// The state of <paramref name="card"/> for <paramref name="mode"/>, from what would be sent (<paramref name="entry"/>, <paramref name="any"/>, the card itself
    /// while <paramref name="cardsOn"/> and <paramref name="local"/>), else what the server said it applies. An <paramref name="off"/> tab sends nothing. Pure.
    /// </summary>
    public static CardState StateOf(SamplingCard? card, LlmSamplingEntry? entry, LlmSamplingEntry? any, ServerSampling? server, SamplingMode mode, bool cardsOn, bool local, bool off, bool ownPage = false)
    {
        var fields = SamplingField.All.Where(f => f.Get(card?.For(mode)) is not null).ToList();
        if (card is null || fields.Count == 0)
        {
            return new CardState(CardUse.None, ValueFrom.Nothing, [], null);
        }

        bool sent = !off && cardsOn && local;
        // The mode's own set over Both, as they are sent: never Both, whose sub-tab leads with its own value.
        var values = fields.Select(f => (Field: f, Got: Value(f, off ? null : entry, off ? null : any, anyTab: false, server, mode, mode, sent ? card : null))).ToList();
        var same = values.Where(v => v.Got.From != ValueFrom.Nothing && SamplingField.Format(v.Got.Value) == SamplingField.Format(v.Field.Get(card.For(mode))!.Value)).ToList();
        if (same.Count == 0)
        {
            bool yours = sent || values.All(v => Yours(v.Got.From));
            return new CardState(CardUse.NotInUse, ValueFrom.Nothing, [], off ? ownPage ? ModelOffWhy : TabOffWhy : yours ? YoursWhy : !local ? LocalOnlyWhy : CardsOffWhy);
        }

        var from = same.All(v => Yours(v.Got.From)) ? ValueFrom.Own : same.All(v => v.Got.From == ValueFrom.Server) ? ValueFrom.Server : ValueFrom.Card;
        return same.Count == values.Count ? new CardState(CardUse.InUse, from, [], null)
            : new CardState(CardUse.Partly, from, [.. values.Except(same).Select(v => v.Field.Wire)], null);
    }

    // A value of the user's: the model's own sets, or the Any model tab's.
    private static bool Yours(ValueFrom from) => from is ValueFrom.Own or ValueFrom.ModeSet or ValueFrom.Both or ValueFrom.Any;

    /// <summary>Why a card isn't in use (2026-12-29): your values stand in for every one of its own. Pinned.</summary>
    public const string YoursWhy = "your own values replace it";

    /// <summary>See <see cref="YoursWhy"/>: the switch, and where it is. Pinned.</summary>
    public const string CardsOffWhy = "Model cards is off (/settings › Local › Sampling)";

    /// <summary>See <see cref="YoursWhy"/>: a server the cards aren't for (2026-12-08, review fix #13). Pinned.</summary>
    public const string LocalOnlyWhy = "cards go to local servers only";

    /// <summary>See <see cref="YoursWhy"/>. Pinned.</summary>
    public const string TabOffWhy = "this tab is off";

    /// <summary><see cref="TabOffWhy"/> on another model's own page, whose tabs are the sets. Pinned.</summary>
    public const string ModelOffWhy = "this model is off";

    /// <summary>The mark of a card in use, in the theme's good color (<see cref="UI.MenuPage.CaptionGoodMark"/>). Pinned.</summary>
    public const string CardInUseMark = "✓";

    /// <summary>
    /// The card's line of a values tab's caption (2026-12-29): <c>✓ Card     in use for thinking, from your saved copy · Qwen3</c>, <c>◐ Card     partly in use for
    /// thinking, all but top_k · Qwen3</c>, <c>✗ Card     not in use: your own values replace it · Qwen3</c>, or <c>– Card     none known for this model</c>. The
    /// card's name ends it, so a narrow window cuts that first. On another model's page, or for the mode not in force (<paramref name="current"/> false), nothing is in use: it applies, or doesn't. Pinned.
    /// </summary>
    public static string CardLine(SamplingCard? card, CardState state, SamplingMode mode, bool current)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (card is null || state.Use == CardUse.None)
        {
            return CaptionLine("Card", "none known for this model", "–");
        }

        string how = state.From switch
        {
            ValueFrom.Own => ", from your saved copy",
            ValueFrom.Server => ", as the server's own defaults",
            _ => "",
        };
        string words = SamplingModes.Words(mode);
        var (mark, says) = state.Use switch
        {
            CardUse.InUse => (CardInUseMark, (current ? "in use for " : "applies for ") + words + how),
            CardUse.Partly => ("◐", (current ? "partly in use for " : "partly applies for ") + words + ", all but " + BotChat.JoinNames(state.Missing)),
            _ => ("✗", (current ? "not in use: " : "doesn't apply: ") + state.Why),
        };
        return CaptionLine("Card", says + " · " + card.Name, mark);
    }

    /// <summary>The key as a notice names a set (2026-12-07): <c>qwen3-8b (thinking)</c>, or the key alone for Both.</summary>
    public static string Named(string key, SamplingMode sub) => sub == SamplingMode.Both ? KeyName(key) : $"{KeyName(key)} ({SamplingModes.Words(sub)})";

    /// <summary>The clear row on a mode sub-tab (2026-12-07): <c>Clear all on Thinking</c>; Both keeps <see cref="ClearRowName"/>, or <see cref="ClearModelRowName"/> on another model's page. Pinned.</summary>
    public static string ClearRowNameFor(SamplingMode sub, bool ownPage = false) => sub == SamplingMode.Both ? ownPage ? ClearModelRowName : ClearRowName : "Clear all on " + SubTitle(sub);

    /// <summary>
    /// The row that copies the card's values into the model's sets (2026-12-07), under the rule before the toggle row, on a model tab with
    /// a card. Pinned.
    /// </summary>
    public const string ApplyCardRowName = "Copy card values";   // "Apply" until 2026-12-29: it is a copy, and the card may be in use without it

    /// <summary>That row once your sets hold every value of the card's (2026-12-29); Enter there does nothing. Pinned.</summary>
    public const string CardCopiedRowName = "Card values copied ✓";

    /// <summary>
    /// The yes/no before the card's values overwrite your own (2026-12-07): each change, then each Both value the card's fields will
    /// shadow. Pinned.
    /// </summary>
    public static string ApplyCardQuestion(string key, IReadOnlyList<string> changes, IReadOnlyList<string> shadowed)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(shadowed);
        string list = string.Join("; ", changes.Concat(shadowed));
        return $"Copy the card's values to {key}? {list}.";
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

    /// <summary>The server's line of the current model's caption, only when it reported values: where its <see cref="ServerValue"/>s were read. Pinned.</summary>
    public static string ServerLine(ServerSampling server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return CaptionLine("Server", server.Source switch
        {
            ServerSamplingSource.LlamaProps => "llama.cpp's /props gives the values marked (server)",
            _ => "Ollama's /api/show (the Modelfile's parameters) gives the values marked (server)",
        });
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
    /// (2026-12-26, the last-10 review's #65: it stopped at the first layer with a body, though they merge, so a sent <c>mirostat</c> could stand nowhere).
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
    /// The <c>Sampling › Your values</c> settings row: the keys that have an entry (<see cref="AnyModelTabTitle"/> first, for <c>*</c>), an off one marked <see cref="OffMark"/>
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

    /// <summary>
    /// What <c>/sampling seed</c>, a field alone, answers (2026-12-30): the value in effect with where it comes from,
    /// <c>Sampling for qwen3-8b: seed 42 (from Any model)</c>, or <c>seed (server default)</c>; null, the model is off. Pinned.
    /// </summary>
    public static string ShownNotice(string key, string name, string? now) =>
        $"{NoticeGlyphs.Llm}Sampling for {KeyName(key)}: " + (now is null ? $"off, so {name} is the server's default" : $"{name} {now}");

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
        "/sampling takes nothing (the pane), [thinking|nothinking] <field> [<value>|clear], [thinking|nothinking] extra <json>|clear, "
        + "[thinking|nothinking] clear, card, off or on; <field> is one of "
        + string.Join(", ", SamplingField.All.Select(f => f.Wire)) + ".";   // the mode words and card since 2026-12-07; a field alone shows its value since 2026-12-30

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
