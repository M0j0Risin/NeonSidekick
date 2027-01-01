using System.Collections.Immutable;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// The theme role a <see cref="TranscriptRenderer.Notice(string, NoticeTone)"/> is drawn in (2026-10-18): plain, as an error, as a warning, dim,
/// and (2026-10-21) <see cref="Progress"/>. The Web UI's page gets it too, as <see cref="WebUi.TranscriptFeed"/>'s entry word.
/// </summary>
public enum NoticeTone
{
    Plain,
    Bad,
    Warn,
    Dim,

    /// <summary>
    /// A review's pass, done and stop lines (2026-10-21, the user's ask: they were lost among the dim notices): the tertiary accent's style,
    /// bold, since the user's own lines (and each pass's request line) wear the user color, the secondary; bold so the monochrome themes
    /// (hal, noir: a gray tertiary next to the dim notices) still set them apart.
    /// </summary>
    Progress,
}

/// <summary>
/// The append-only transcript: what the user said, the assistant's streamed reply, and the
/// notices, tool activity and diagnostics that land between them. Everything renders to the
/// injected <see cref="IAnsiConsole"/>; nothing is ever repainted — except the reply in progress
/// when it is <em>styled</em>: with the pane on the screen and <c>Interface › Show markdown</c> on, the
/// reply accumulates in the pane's live slot as a <see cref="ReplyBlock"/> (the whole text every
/// time, the pane lays it out on its tick) and becomes transcript when it ends or a line-shaped
/// write needs the flow (<see cref="ScreenPane.CommitLive"/>). The plain path streams tokens as
/// they come and is the only path without the pane (headless, a redirected console).
///
/// <para>Streamed text goes through <see cref="RawText"/>, never <c>Markup</c>: model output is
/// data, so there is nothing to escape and nothing to fold. Every line-shaped write escapes its
/// text and is built by a public static so tests pin the wording. Tool text is truncated
/// <em>before</em> escaping: escaping expands <c>[</c> to <c>[[</c>, and truncating afterwards can
/// cut that pair in half and emit exactly the malformed markup the escape exists to prevent.</para>
///
/// <para>Three cursor states drive line discipline: at the start of a line, after the assistant
/// glyph with nothing said yet, and in the middle of streamed text. A notice starts a new line only
/// in the last case; after a bare glyph it continues the glyph's line (<c>● (cancelled)</c>).</para>
///
/// <para>Whitespace at the end of a streamed stretch is <em>held</em>, not written: it goes out
/// ahead of the next token when more text follows, and is dropped when a line-shaped write or the
/// end of the reply comes first. LM Studio + Gemma 4 streams a newline content delta beside each
/// tool call it generates, and seventeen quiet <c>move</c> calls after a sentence were seventeen
/// blank rows before the first <c>🛠️</c> line (2026-09-14). A paragraph break inside a reply is
/// untouched: its newlines are written before the word that follows them.</para>
///
/// <para>Tool runs (2026-09-22, the user's ask): with the pane on the screen, consecutive tool lines
/// (<see cref="Tool"/>, <see cref="ToolResult"/> and the notes) are one run in the pane's store,
/// which folds it under a summary line past <see cref="ToolCollapseCount"/> — the last lines kept
/// while it runs, the summary alone once anything else is said (<see cref="ScreenPane.WriteToolLine"/>).
/// Every other write ends the run: a notice, the user's line, pictures, the reply speaking again,
/// the reply's end.</para>
///
/// <para>Thinking (2026-09-26, the user's ask): on the styled path the model's thinking takes the
/// slot as a <see cref="ThinkingBlock"/> while it streams (<see cref="AppendThinking"/>), and the next
/// write of any kind — the answer, a tool line, a notice, the reply's end — commits it, which folds it
/// to one <c>▸ 💭 thought for 4.2s</c> line (<see cref="ScreenPane.CommitLive"/>). A reply that had said
/// nothing yet keeps its glyph for the answer after it. The plain path shows no thinking: its glyph
/// is already in the flow, and printed text cannot fold.</para>
/// </summary>
public sealed class TranscriptRenderer : INoticeSink
{
    public const string AssistantGlyph = "● ";

    /// <summary>
    /// The glyph the manual's own answer to <c>/help &lt;words&gt;</c> opens with (2026-10-14, the user's pick): the help pane's ❓
    /// (<see cref="InfoPane.Title"/>), so the block never reads as the model's words. Three cells, as an avatar's.
    /// </summary>
    public const string HelpGlyph = "❓ ";

    /// <summary>
    /// The glyph a profile's reply opens with (2026-10-10, the user's ask): its avatar and a space when it has one
    /// (<see cref="Emojis.AvatarRules"/>; three cells, the reply's lines under it indented to match), else <see cref="AssistantGlyph"/>.
    /// With no avatar of its own but one on the other side (<paramref name="other"/>, the user's), the dot takes three cells too
    /// (<see cref="Marked"/>). A <c>/botchat</c> bot and <c>/claude</c> keep the dot: their speaker line says whose the reply is. Pure.
    /// </summary>
    public static string GlyphFor(string? avatar, string? other) =>
        Emojis.AvatarRules.Normalize(avatar) is { Length: > 0 } face ? face + " " : Marked(AssistantGlyph, other);

    /// <summary>
    /// A one-cell mark and its space (<c>●</c>, <c>›</c>, <c>◆</c>), led by a space when any of <paramref name="avatars"/> is one (2026-12-28, the
    /// user's report and pick: with one avatar set the other side's words started a cell to the left of its; nearer the words, not at the edge),
    /// so every line's words start in the fourth cell. With none set, the mark as it was. Pure.
    /// </summary>
    public static string Marked(string mark, params ReadOnlySpan<string?> avatars)
    {
        foreach (string? avatar in avatars)
        {
            if (Emojis.AvatarRules.Normalize(avatar).Length > 0)
            {
                return " " + mark;
            }
        }

        return mark;
    }

    public const string NoticeGlyph = "  · ";
    public const string WarningGlyph = "  ! ";
    public const string ErrorGlyph = "  ✗ ";
    // The hammer and wrench (2026-09-21, the user's call; the gear ⚙ before it): U+1F6E0 with the
    // U+FE0F selector is a true two-cell emoji, so one space after it keeps the five-cell indent the
    // gear had with two — the gear was Neutral, one cell to the terminal, and the font overdrew the next.
    public const string ToolGlyph = "  🛠️ ";

    /// <summary>
    /// What an advisor's question line and footer open with (2026-10-10, the user's ask): the advisor profile's avatar in the tool glyph's
    /// five cells when it has one (<see cref="Emojis.AvatarRules"/>, as <see cref="GlyphFor"/> reads it), else <see cref="ToolGlyph"/>.
    /// Its own tool lines keep <see cref="ToolGlyph"/>, so they still read as tool calls. Pure.
    /// </summary>
    public static string AdvisorGlyph(string? avatar) =>
        Emojis.AvatarRules.Normalize(avatar) is { Length: > 0 } face ? "  " + face + " " : ToolGlyph;

    /// <summary>
    /// A tool result that failed (2026-10-04, the UI review: a failure read as dim as a success): its own mark in the warning colour,
    /// the tool glyph's five cells. Pinned.
    /// </summary>
    public const string ToolFailedGlyph = "  ✗  ";

    /// <summary>What a failed tool result starts with: every tool's own refusals and errors read <c>Error: …</c>. Pinned.</summary>
    public const string ToolErrorPrefix = "Error:";

    /// <summary>Whether a tool's result (or note) says it failed (<see cref="ToolErrorPrefix"/>, blanks before it let go). Pure.</summary>
    public static bool IsToolFailure(string text) =>
        text is not null && text.AsSpan().TrimStart().StartsWith(ToolErrorPrefix, StringComparison.Ordinal);

    /// <summary>
    /// A skill line's glyph (later on 2026-09-21, the user's call): the mortarboard the toolbar and the
    /// Skills pane wear, so <c>loaded skill 'x'</c> and the skill editor's <c>created skill 'x'</c> read as
    /// the skills' and not as any other tool's. A surrogate pair, two cells, the indent <see cref="ToolGlyph"/>'s.
    /// </summary>
    public const string SkillGlyph = "  🎓 ";

    /// <summary>
    /// The police's line (2026-09-22, the user's call): a shell tool's result the outside-paths police refused
    /// (<see cref="Shell.ShellText.IsOutside"/>) wears the officer in place of the tools' glyph, so a refusal
    /// reads as the police's and not as the command's own error. A surrogate pair, two cells, the indent <see cref="ToolGlyph"/>'s.
    /// </summary>
    public const string PoliceGlyph = "  👮 ";
    public const string AlertGlyph = "  ⏰ ";

    /// <summary>A background process's exit (2026-09-21): its own glyph, so it never reads as a timer.</summary>
    public const string ProcessGlyph = "  " + ProcessMark + " ";

    /// <summary>
    /// The bolt alone (2026-10-05, the code review): the toolbar's Process item, its pane and the process window's notice
    /// (<c>ChatScreen.ProcessToolGlyph</c>) take it from here, so a change to the alert's glyph reaches them all.
    /// </summary>
    public const string ProcessMark = "⚡";
    public const string NoReplyText = "(no reply)";

    /// <summary>Tool arguments and results are cut to this many characters on the transcript.</summary>
    public const int ToolTextLimit = 200;

    private enum LineState
    {
        AtLineStart,
        GlyphOnly,
        MidText,
    }

    private readonly IAnsiConsole _console;
    private readonly ScreenPane? _pane;
    private LineState _state = LineState.AtLineStart;
    private bool _assistantOpen;

    // A speaker's line marked this reply's start (2026-11-01, message jumps): BeginAssistant sets no second mark; EndAssistant clears it.
    private bool _speakerMarked;
    private bool _skipLeadingWhitespace;

    // Trailing whitespace of the streamed text so far, written only ahead of more text.
    private readonly System.Text.StringBuilder _heldWhitespace = new();

    // The styled reply: it lives in the pane's slot until it is committed. _glyph says the open
    // block carries the assistant glyph (the reply's first stretch; a stretch after a tool line is flush-left).
    private bool _slot;
    private bool _glyph;
    private readonly System.Text.StringBuilder _reply = new();

    // The thinking block in the slot (2026-09-26): its text so far, how long it has streamed, and
    // whether the reply had said nothing before it (the answer after it then opens with the glyph).
    private bool _thinkingOpen;
    private readonly System.Text.StringBuilder _thinking = new();
    private TimeSpan _thinkingElapsed;
    private bool _glyphAfterThinking;

    // The open reply's glyph (2026-10-10): the profile's avatar or the dot, as BeginAssistant was given it.
    private string _openGlyph = AssistantGlyph;

    // The reply's glyph not drawn yet (2026-10-04, the UI review: it landed on the first tool line): a tool line, a notice or a
    // break that comes while only the glyph stood takes it out of the slot, and the reply's first text puts it back.
    private bool _glyphPending;

    /// <param name="console">Where the lines go; a <see cref="ScreenPane"/> on the screen also takes the spinner into its hint row.</param>
    public TranscriptRenderer(IAnsiConsole console)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _pane = console as ScreenPane;
    }

    /// <summary>True when the next write starts a fresh line.</summary>
    public bool AtLineStart => _state == LineState.AtLineStart;

    // ── Markup builders (pinned) ────────────────────────────────────────────

    public static string UserMarkup(string text) => InputLine.SubmittedMarkup(text);

    /// <summary>The glyph ahead of a <c>/botchat</c> speaker's name (2026-09-24). Pinned.</summary>
    public const string SpeakerGlyph = "◆ ";

    /// <summary>
    /// A <c>/botchat</c> speaker's name line: the glyph and the name in bold, in its colour; the profile's <paramref name="avatar"/> and a
    /// space in place of <see cref="SpeakerGlyph"/> when it has one (2026-10-10, the user's call: the line names the bot, the reply under
    /// it keeps <see cref="AssistantGlyph"/>). Without one, <paramref name="other"/>'s being set moves the glyph a cell right (<see cref="Marked"/>). Escaped.
    /// </summary>
    public static string SpeakerMarkup(string name, Color color, string? avatar = null, string? other = null) =>
        string.Concat("[", Theme.ToHex(color), " bold]", Markup.Escape(SpeakerText(name, avatar, other)), "[/]");

    /// <summary><see cref="SpeakerMarkup"/>'s words, plain (2026-12-31): the botchat heading measures its columns by them.</summary>
    public static string SpeakerText(string name, string? avatar = null, string? other = null) =>
        (Emojis.AvatarRules.Normalize(avatar) is { Length: > 0 } face ? face + " " : Marked(SpeakerGlyph, other)) + name;

    /// <summary>
    /// A notice line: its glyph and text in the system style. Plain text: the blank a Mac's terminal needs after a glyph it draws one cell wide is
    /// given where the line is drawn, by <see cref="ScreenPane"/>, in the transcript as in a pane (<see cref="NarrowGaps"/>). It was given here as
    /// well from 2026-10-17 to 2026-12-16, so <c>(🕶️ kept…)</c> had one blank more than a tool's line. The panes' notice lines
    /// (<see cref="MenuPane"/>, <see cref="FolderPane"/>) draw through here too.
    /// </summary>
    public static string NoticeMarkup(string text) => Theme.StyleMarkup(Theme.SystemText, NoticeGlyph + text);

    public static string WarningMarkup(string text) => Theme.ColorMarkup(Theme.Warn, WarningGlyph + text);

    public static string ErrorMarkup(string text) => Theme.StyleMarkup(Theme.ErrorText, ErrorGlyph + text);

    /// <summary>A timer alert: the warning colour behind its own glyph, so it stands out from a diagnostic.</summary>
    public static string AlertMarkup(string text) => Theme.ColorMarkup(Theme.Warn, AlertGlyph + text);

    /// <summary>A process's exit: the warning colour behind <see cref="ProcessGlyph"/>.</summary>
    public static string ProcessAlertMarkup(string text) => Theme.ColorMarkup(Theme.Warn, ProcessGlyph + text);

    /// <summary>A tool call's line: the glyph, the name and the call's values (2026-10-04, <see cref="ToolCallText.Brief"/>; the raw JSON until then).</summary>
    public static string ToolMarkup(string name, string argumentsJson) => ToolMarkup(name, ToolCallText.BriefWithTarget(argumentsJson));

    /// <summary><see cref="ToolMarkup(string, string)"/> over a brief already parsed (2026-11-02, review P2-8: a call's JSON was parsed four times).</summary>
    internal static string ToolMarkup(string name, ToolCallText.BriefTarget found) =>
        Theme.ColorMarkup(Theme.Dim, (ToolGlyph + name + " " + Truncate(found.Brief, ToolTextLimit)).TrimEnd());

    /// <summary>
    /// A tool result's one line where no run holds it (the plain path): under its call's line, the arrow and the result flattened
    /// (2026-10-04: the name is the call's line's; it was repeated here until then). On the pane the result is a <see cref="ToolResultView"/>.
    /// </summary>
    public static string ToolResultMarkup(string name, string text) =>
        IsToolFailure(text)
            ? Theme.ColorMarkup(Theme.Warn, $"{ToolFailedGlyph}{ToolResultView.Arrow}{Truncate(text, ToolTextLimit)}")
            : Theme.ColorMarkup(Theme.Dim, $"{ToolAnswerIndent}{ToolResultView.Arrow}{Truncate(text, ToolTextLimit)}");

    /// <summary>A tool's outcome on one line without its name or arguments (<c>🛠️ remembered: …</c>), for a tool whose result says it all.</summary>
    public static string ToolNoteMarkup(string text) => ToolNoteMarkup(text, ToolGlyph);

    /// <summary><see cref="ToolNoteMarkup(string)"/> behind <paramref name="glyph"/> (an advisor's, <see cref="AdvisorGlyph"/>); a failure keeps ✗.</summary>
    public static string ToolNoteMarkup(string text, string glyph) =>
        IsToolFailure(text)
            ? Theme.ColorMarkup(Theme.Warn, ToolFailedGlyph + Truncate(text, ToolTextLimit))
            : Theme.ColorMarkup(Theme.Dim, glyph + Truncate(text, ToolTextLimit));

    /// <summary>A skill tool's outcome as <see cref="ToolNoteMarkup"/> is a tool's, behind <see cref="SkillGlyph"/>.</summary>
    public static string SkillNoteMarkup(string text) =>
        Theme.ColorMarkup(Theme.Dim, SkillGlyph + Truncate(text, ToolTextLimit));

    /// <summary>A shell tool's refusal by the police as <see cref="ToolNoteMarkup"/> is a tool's, behind <see cref="PoliceGlyph"/>.</summary>
    public static string PoliceNoteMarkup(string text) =>
        Theme.ColorMarkup(Theme.Dim, PoliceGlyph + Truncate(text, ToolTextLimit));

    public static string DiagnosticMarkup(DiagnosticEvent evt) =>
        Theme.ColorMarkup(DiagnosticColor(evt.Level), $"  [{evt.Category}] {evt.Message}");

    /// <summary>
    /// One line of at most <paramref name="max"/> cells; newlines become spaces, an overflow ends in an ellipsis (<see cref="TextCells.Cut"/>,
    /// between clusters: 2026-10-04, it counted UTF-16 units, so an emoji could be split in half and a wide text ran past its budget).
    /// </summary>
    public static string Truncate(string text, int max)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TextCells.Cut(text.ReplaceLineEndings(" "), max);
    }

    // ── Lines ───────────────────────────────────────────────────────────────

    /// <summary>What the user said, in the same shape the input line leaves behind (the user avatar too, <see cref="ScreenPane.UserGlyph"/>). Voice input uses this.</summary>
    public void User(string text)
    {
        Feed?.Add(WebUi.FeedKind.User, text);
        EndRun();
        BreakIfMidText();
        // A message starts here (2026-11-01, message jumps), the start carried by the line's own write (2026-11-02, the review).
        MessageLine(InputLine.SubmittedMarkup(text, _pane?.UserLineStyle(), _pane?.UserGlyph()));
        _state = LineState.AtLineStart;
    }

    /// <summary>
    /// Who speaks next in a <c>/botchat</c> (2026-09-24): the name on a line of its own above the reply, which
    /// opens with its glyph as any reply does — the reply's own rendering is untouched. <paramref name="slot"/> (2026-11-12) is the speaker's
    /// palette slot, 0–5, sent to the Web UI's page so it colors the name from its own palette. <paramref name="other"/> (2026-12-28) is another
    /// avatar on the screen, which a speaker without one of its own lines up with.
    /// </summary>
    public void Speaker(string name, Color color, string? avatar = null, int? slot = null, string? other = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        Feed?.Add(WebUi.FeedKind.Speaker, string.IsNullOrEmpty(avatar) ? name : avatar + " " + name, speaker: slot);
        EndRun();
        BreakIfMidText();
        // The speaker's line starts the bot's reply (2026-11-01, message jumps): the reply's own first row is no second start.
        _speakerMarked = true;
        MessageLine(SpeakerMarkup(name, color, avatar, other));
        _state = LineState.AtLineStart;
    }

    /// <summary>A markup line that starts a message (2026-11-02): through the pane's start-carrying write, else the console's as ever.</summary>
    private void MessageLine(string markup)
    {
        if (_pane is not null)
        {
            _pane.WriteMessageStart(new Markup(markup + Environment.NewLine));
        }
        else
        {
            _console.MarkupLine(markup);
        }
    }

    /// <summary>
    /// The sent pictures under the user's line, tiled left to right (<see cref="ImageStrip"/>); nothing for none. With
    /// <paramref name="ids"/> (later on 2026-09-24) the pane keeps where each tile landed, so a double-click opens it.
    /// </summary>
    /// <remarks>
    /// <paramref name="webIds"/> (later on 2026-10-14) are the pictures the Web UI's entry offers — every picture of the set, a codec-refused one too
    /// — written before the PC's early return, so a set the terminal drew none of still reaches the page; without them, <paramref name="ids"/>.
    /// Returns the entry's seq, or null with no feed or nothing to record. (A <c>splash</c> flag marked the tiled welcome splash's entry from 2026-10-18 until the tiled splash went, 2026-10-20.)
    /// </remarks>
    public long? Images(IReadOnlyList<ImageThumbnail> thumbnails, IReadOnlyList<int>? ids = null, IReadOnlyList<int>? webIds = null)
    {
        ArgumentNullException.ThrowIfNull(thumbnails);
        long? seq = webIds is { Count: > 0 } ? FeedPictures(webIds, webIds.Count) : FeedPictures(ids ?? [], thumbnails.Count);
        if (thumbnails.Count == 0)
        {
            return seq;
        }

        EndRun();
        BreakIfMidText();
        var strip = new ImageStrip(thumbnails, ids);
        if (ids is not null && _pane is { Enabled: true } pane)
        {
            pane.WritePictures(strip);
        }
        else
        {
            _console.Write(strip);
        }

        _state = LineState.AtLineStart;
        return seq;
    }

    /// <summary>
    /// One picture on its own, centred in the transcript's width (<c>/view</c>, 2026-09-17): the
    /// canvas under Spectre's <see cref="Align"/>, which pads its rows to the render width — the
    /// console's, so the picture sits in the middle of the window as it is now. The strip under a
    /// sent line (<see cref="Images"/>) stays at the left, under the line it belongs to. The welcome splash (<paramref name="splash"/>)
    /// stands under <paramref name="above"/> blank rows and ends its last row (2026-12-26, <see cref="CenteredPicture"/>); fitted again to a
    /// resized window it keeps the Web UI's entry it has (<paramref name="feed"/> false, null returned).
    /// </summary>
    public long? Picture(ImageThumbnail thumbnail, int? id = null, bool splash = false, int above = 0, bool feed = true)
    {
        ArgumentNullException.ThrowIfNull(thumbnail);
        long? seq = feed ? FeedPictures(id is { } web ? [web] : [], 1, splash) : null;
        EndRun();
        BreakIfMidText();
        if (id is { } key && _pane is { Enabled: true } pane)
        {
            // Where it landed kept (later on 2026-09-24): a double-click opens it.
            pane.WritePictures(new CenteredPicture(thumbnail, key, above, closed: splash));
        }
        else
        {
            _console.Write(Align.Center(thumbnail.ToCanvas()));
        }

        _state = LineState.AtLineStart;
        return seq;
    }

    public void Notice(string text)
    {
        // The Web UI's feed takes the text as it is, and so does the pane, which spaces what it draws (NoticeMarkup).
        Feed?.Add(WebUi.FeedKind.Notice, text);
        Line(NoticeMarkup(text), Theme.StyleMarkup(Theme.SystemText, text));
    }

    /// <summary>
    /// A notice in one of the theme's existing roles (2026-10-18, the code audit's severities: critical and high as errors are, medium as
    /// warnings, low dim): the same glyph and feed as <see cref="Notice(string)"/>, no new theme key. <see cref="NoticeTone.Progress"/>
    /// (2026-10-21) is the tertiary accent's style; since that day the feed carries the tone, so the page draws each in its own role too.
    /// </summary>
    public void Notice(string text, NoticeTone tone)
    {
        if (tone == NoticeTone.Plain)
        {
            Notice(text);
            return;
        }

        Feed?.Add(WebUi.FeedKind.Notice, text, tone: tone);
        string inline = tone switch
        {
            NoticeTone.Bad => Theme.StyleMarkup(Theme.ErrorText, text),
            NoticeTone.Warn => Theme.ColorMarkup(Theme.Warn, text),
            NoticeTone.Progress => Theme.StyleMarkup(Theme.AccentTertiary, text),
            _ => Theme.DimMarkup(text),
        };
        Line(Theme.StyleMarkup(Theme.SystemText, NoticeGlyph) + inline, inline);
    }

    /// <summary>
    /// The banner's sunset rule across the transcript (<c>/new</c>, 2026-09-16): a divider between
    /// the conversation that ended and the one that starts under it. Drawn across the whole width it is rendered at (no cap since
    /// 2026-09-16, as the pane's rules; <see cref="WidthMarkup"/>, 2026-10-29: a resize spans it across the new width, in the gradient it
    /// was drawn with), on a line of its own — streamed text ahead of it is broken first.
    /// </summary>
    public void Rule()
    {
        Feed?.Add(WebUi.FeedKind.Separator, "");
        EndRun();
        BreakIfMidText();
        var stops = Theme.GradientStops.ToArray();
        _console.Write(new WidthMarkup(width => Theme.Rule(width, stops)));
        _state = LineState.AtLineStart;
    }

    /// <summary>
    /// A heading over a run (2026-11-29, <c>/bench</c>'s, the banner's twin): <paramref name="title"/> laid out per width, then the banner's
    /// sunset rule, on lines of their own. The page gets a separator and <paramref name="plain"/> as a notice.
    /// </summary>
    public void Heading(Func<int, string> title, string plain)
    {
        ArgumentNullException.ThrowIfNull(title);
        Feed?.Add(WebUi.FeedKind.Separator, "");
        Feed?.Add(WebUi.FeedKind.Notice, plain);
        EndRun();
        BreakIfMidText();
        var stops = Theme.GradientStops.ToArray();
        _console.Write(new WidthMarkup(title));
        _console.Write(new WidthMarkup(width => Theme.Rule(width, stops)));
        _state = LineState.AtLineStart;
    }

    /// <summary>
    /// A line of its own laid out per width with no notice glyph (2026-11-29, <c>/bench</c>'s group and result lines): the steps a notice's
    /// line takes (the tool run ended, streamed text broken), a resize laying it out again. The page gets <paramref name="plain"/> as
    /// <paramref name="kind"/>, so a fail still reads as a warning there. A <paramref name="copy"/> (2026-12-01, <c>/shell doctor</c>'s rows)
    /// marks the line in the pane's store, for its ⧉ and a right-click on it; an <paramref name="action"/> (2026-12-03, the doctor's <c>+</c>
    /// note) the slash line a click on its text runs.
    /// </summary>
    public void MarkupLine(Func<int, string> markup, WebUi.FeedKind kind, string plain, string? copy = null, string? action = null)
    {
        ArgumentNullException.ThrowIfNull(markup);
        Feed?.Add(kind, plain);
        EndRun();
        BreakIfMidText();
        _console.Write(new WidthMarkup(markup));
        if (copy is not null)
        {
            _pane?.MarkLastLineRowCopy(copy);
        }

        if (action is not null)
        {
            _pane?.MarkLastLineRowAction(action);
        }

        _state = LineState.AtLineStart;
    }

    /// <summary>An empty line (2026-11-29, between <c>/bench</c>'s blocks); nothing to the page, whose feed has no blank lines.</summary>
    public void Blank()
    {
        EndRun();
        BreakIfMidText();
        _console.WriteLine();
        _state = LineState.AtLineStart;
    }

    public void Warning(string text)
    {
        Feed?.Add(WebUi.FeedKind.Warning, text);
        Line(WarningMarkup(text), Theme.ColorMarkup(Theme.Warn, text));
    }

    /// <summary>
    /// A warning for the PC alone (2026-11-16, plan lucid-roaming-lantern #39): a phone attachment's failed save names the PC's path, which the page
    /// never reads; the page gets its own short words instead.
    /// </summary>
    public void WarningAtPc(string text) => Line(WarningMarkup(text), Theme.ColorMarkup(Theme.Warn, text));

    public void Error(string text)
    {
        Feed?.Add(WebUi.FeedKind.Error, text);
        Line(ErrorMarkup(text), Theme.StyleMarkup(Theme.ErrorText, text));
    }

    public void Alert(string text)
    {
        Feed?.Add(WebUi.FeedKind.Alert, text);
        Line(AlertMarkup(text), Theme.ColorMarkup(Theme.Warn, text));
    }

    public void ProcessAlert(string text)
    {
        Feed?.Add(WebUi.FeedKind.Alert, text);
        Line(ProcessAlertMarkup(text), Theme.ColorMarkup(Theme.Warn, text));
    }

    /// <summary>A tool call's one line as plain text (the Web UI's feed): <see cref="ToolMarkup"/> without its markup.</summary>
    public static string ToolText(string name, string argumentsJson) => ToolText(name, ToolCallText.BriefWithTarget(argumentsJson));

    private static string ToolText(string name, ToolCallText.BriefTarget found) =>
        (ToolGlyph.TrimStart() + name + " " + Truncate(found.Brief, ToolTextLimit)).TrimEnd();

    public void Tool(string name, string argumentsJson)
    {
        // The arguments parsed once, for the feed's text, the line's markup and its link (2026-11-02, review P2-8).
        var found = ToolCallText.BriefWithTarget(argumentsJson);
        Feed?.Add(WebUi.FeedKind.Tool, ToolText(name, found));
        string markup = ToolMarkup(name, found);
        ToolLine(markup, markup.TrimStart(), link: ToolTarget(name, found));
        _callOpen = true;   // its result joins this call's unit (2026-10-04)
    }

    /// <summary>
    /// The names of the tools whose <c>path</c> is the working folder's (2026-11-02, review P2-6; <c>TurnToolSet.WorkingFolderNamesOf</c>,
    /// set each turn): only their tool lines link a path, so a <c>unc_read</c> or an Obsidian path never links a same-named local file. Null
    /// (smoke, the tests that set none) links any tool's path, as before.
    /// </summary>
    public IReadOnlySet<string>? WorkingFolderTools { get; set; }

    /// <summary>
    /// A tool line's link (2026-11-01, the user's call: the argument alone, never the name or the other values): where the call's
    /// <c>url</c> or <c>path</c> value sits in <see cref="ToolMarkup"/>'s text and what it opens — the web address, or the path through
    /// <see cref="ResolvePath"/> (none without one, or outside the working folder). A value cut short links its shown part, never the
    /// <c>…</c>; one past the brief's three values, none.
    /// </summary>
    internal ToolLink? ToolTarget(string name, string argumentsJson) => ToolTarget(name, ToolCallText.BriefWithTarget(argumentsJson));

    private ToolLink? ToolTarget(string name, ToolCallText.BriefTarget found)
    {
        if (found.Value is not { } value || found.Start < 0)
        {
            return null;
        }

        string? target = found.Key == "url"
            ? LinkText.IsWeb(value) && LinkText.IsLinkable(value, web: true) ? value : null
            : WorkingFolderTools is { } local && !local.Contains(name) ? null
            : ReplyResolverForTool(value) is { } full && LinkText.IsLinkable(full, web: false) ? LinkText.PathLink(full) : null;
        if (target is null)
        {
            return null;
        }

        string shown = Truncate(found.Brief, ToolTextLimit);
        int visible = shown.Length == found.Brief.Length ? shown.Length : shown.Length - 1;   // the characters before the ellipsis
        int end = Math.Min(found.Start + found.Length, visible);
        if (end <= found.Start)
        {
            return null;
        }

        int offset = ToolGlyph.Length + name.Length + 1;
        return new ToolLink(target, offset + found.Start, end - found.Start);
    }

    // A tool line's path asks the disk once, as the line is written (no reply cache: the line is drawn once).
    private string? ReplyResolverForTool(string value)
    {
        try
        {
            return ResolvePath?.Invoke(value);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>A link inside a one-line markup's text (2026-11-01): what it opens, where it starts in the line's plain text and how many characters it covers.</summary>
    internal readonly record struct ToolLink(string Target, int Start, int Length);

    /// <summary>
    /// A tool's result under its call. <paramref name="time"/> (2026-11-01, the reply footer; an argument since 2026-11-02, the review: a
    /// slot armed by the screen could land on another writer's line) is a slow tool's suffix, <c> · 2.1s</c> (<see cref="App.UsageText.ToolTime"/>),
    /// drawn dim after the cut text on the screen only, never the page; null or empty for none. The other one-line writers take it alike.
    /// </summary>
    public void ToolResult(string name, string text, string? time = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        // On the pane: the result under its call, its first line and the next ones that fold with the run (2026-10-04); on the page, the same unit (2026-10-15).
        bool sameUnit = TakeCall();
        time ??= "";
        Feed?.Add(WebUi.FeedKind.ToolResult, Truncate(text, ToolTextLimit), failed: IsToolFailure(text), joins: sameUnit);
        ToolWrite(new ToolResultView(text, time), () => WriteLine(ToolResultMarkup(name, text), (ToolResultMarkup(name, text) + TimeMarkup(time)).TrimStart(), tail: time), sameUnit);
        CountFailure(text);
    }

    /// <summary>A slow tool's suffix in the dim color, or nothing.</summary>
    internal static string TimeMarkup(string? time) => string.IsNullOrEmpty(time) ? "" : Theme.DimMarkup(time);

    /// <summary>Whether the write that follows completes a call just written (its result or note): it joins the call's unit, so a run's keep count counts calls.</summary>
    private bool TakeCall()
    {
        bool open = _callOpen;
        _callOpen = false;
        return open;
    }

    /// <summary>A tool's one dim line behind the tools' glyph; <paramref name="time"/> as <see cref="ToolResult"/> takes it.</summary>
    public void ToolNote(string text, string? time = null) => Note(text, ToolGlyph, time ?? "");

    /// <summary>
    /// An advisor's question line or footer (2026-10-10, the user's ask): <see cref="ToolNote"/> behind <see cref="AdvisorGlyph"/>, still a
    /// tool line, so the run folds as before.
    /// </summary>
    public void AdvisorNote(string text, string? avatar) => Note(text, AdvisorGlyph(avatar), "");

    private void Note(string text, string glyph, string time)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool sameUnit = TakeCall();
        Feed?.Add(WebUi.FeedKind.Tool, glyph.TrimStart() + Truncate(text, ToolTextLimit), failed: IsToolFailure(text), joins: sameUnit);
        ToolLine(ToolNoteMarkup(text, glyph), sameUnit: sameUnit, inlineMarkup: (IsToolFailure(text)
            ? Theme.ColorMarkup(Theme.Warn, ToolFailedGlyph.TrimStart() + Truncate(text, ToolTextLimit))
            : Theme.ColorMarkup(Theme.Dim, glyph.TrimStart() + Truncate(text, ToolTextLimit))) + TimeMarkup(time), tail: time);
        CountFailure(text);
    }

    /// <summary>A failed result counted for the run's summary (<c>· 1 failed</c>, 2026-10-04), the summary pushed again.</summary>
    private void CountFailure(string text)
    {
        if (!IsToolFailure(text))
        {
            return;
        }

        _failed++;
        FeedSummary();
        if (_run)
        {
            PushSummary();
        }
    }

    /// <summary>The run's summary for the Web UI's page (2026-10-15): as the tally reads now, whether or not the pane holds a run.</summary>
    private void FeedSummary() => Feed?.ToolSummary(ToolGroupText.Bare(_tally, _failed), _failed > 0);

    /// <summary>
    /// A tool note's detail line (later still on 2026-09-24, <c>ComfyUI › Show prompts</c>): the same dim line behind the tools'
    /// glyph, but whole — wrapped by the window, never cut at <see cref="ToolTextLimit"/> — since a prompt is read in full.
    /// </summary>
    public void ToolDetail(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string flat = text.ReplaceLineEndings(" ");
        Feed?.Add(WebUi.FeedKind.Tool, ToolGlyph.TrimStart() + flat);
        ToolLine(Theme.ColorMarkup(Theme.Dim, ToolGlyph + flat), Theme.ColorMarkup(Theme.Dim, ToolGlyph.TrimStart() + flat));
    }

    /// <summary>
    /// An advisor's answer under its tool line (<c>claude_code_advisor</c>'s, 2026-09-27; <c>neon_advisor</c>'s since 2026-10-10, the first retired that day): each line whole — wrapped by the window,
    /// never cut — in the speaker's <paramref name="color"/>, indented under the tools' glyph; blank lines skipped. Part of
    /// the tool run, so a run folded by <c>Tool collapse count</c> folds it too.
    /// </summary>
    public void ToolAnswer(string text, Color color)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                Feed?.Add(WebUi.FeedKind.ToolResult, line.Trim());
                ToolLine(Theme.ColorMarkup(color, ToolAnswerIndent + line.TrimEnd()), Theme.ColorMarkup(color, line.Trim()));
            }
        }
    }

    /// <summary>
    /// A file edit's note and its diff under it (2026-10-03, the user's ask: Claude Code's look): <paramref name="note"/> as
    /// <see cref="ToolNote"/> draws it, then <see cref="DiffView"/>'s rows, cut at <paramref name="maxLines"/>. One write, so a
    /// tool run counts it once and folds it whole past <c>Tool collapse count</c>, Ctrl+O and <c>/expand</c> opening it again. A diff
    /// of more rows than <paramref name="collapseCount"/> (2026-10-04, <c>Diff collapse count</c>; 0 never) folds on its own under its
    /// summary row once the run is over — with no run, at the next write — on the screen's pane only.
    /// </summary>
    public void ToolDiff(string note, FileDiff diff, int maxLines, int collapseCount = 0, string? time = null)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(diff);
        // The page gets the rows too (2026-10-15), cut and folded as here. A slow edit's time on its note line (2026-11-02), the screen's only.
        Feed?.Add(WebUi.FeedKind.Tool, ToolGlyph.TrimStart() + Truncate(note, ToolTextLimit), diff: WebUi.WebDiffs.From(diff, maxLines, collapseCount));
        var full = new DiffView(new Markup(ToolNoteMarkup(note) + TimeMarkup(time)), diff, maxLines, collapseCount);
        var inline = new DiffView(new Markup(Theme.ColorMarkup(Theme.Dim, ToolGlyph.TrimStart() + Truncate(note, ToolTextLimit)) + TimeMarkup(time)), diff, maxLines, collapseCount);
        ToolWrite(full, () => WriteBlock(full, inline));
    }

    /// <summary>What stands before each line of a <see cref="ToolAnswer"/>: the width of <see cref="ToolGlyph"/>, blank.</summary>
    public const string ToolAnswerIndent = "     ";

    /// <summary>The custom commands' glyph on a tool line (2026-12-13, <c>command_editor</c>), as <see cref="SkillGlyph"/> is the skills'.</summary>
    public const string CommandGlyph = "  " + CustomCommands.CustomCommandText.Glyph + " ";

    /// <summary><see cref="ToolNote"/> for <c>command_editor</c>'s result (2026-12-13): the same dim line behind <see cref="CommandGlyph"/>.</summary>
    public void CommandNote(string text, string? time = null) => Note(text, CommandGlyph, time ?? "");

    /// <summary><see cref="ToolNote"/> for a skill tool's result: the same dim line behind <see cref="SkillGlyph"/>.</summary>
    public void SkillNote(string text, string? time = null)
    {
        Feed?.Add(WebUi.FeedKind.Tool, SkillGlyph.TrimStart() + Truncate(text, ToolTextLimit));
        SkillLine(text, time ?? "");
    }

    private void SkillLine(string text, string time = "") =>
        ToolLine(SkillNoteMarkup(text), Theme.ColorMarkup(Theme.Dim, SkillGlyph.TrimStart() + Truncate(text, ToolTextLimit)) + TimeMarkup(time), tail: time);

    /// <summary><see cref="ToolNote"/> for a result the police refused: the same dim line behind <see cref="PoliceGlyph"/>.</summary>
    public void PoliceNote(string text)
    {
        Feed?.Add(WebUi.FeedKind.Tool, PoliceGlyph.TrimStart() + Truncate(text, ToolTextLimit));
        PoliceLine(text);
    }

    private void PoliceLine(string text) => ToolLine(PoliceNoteMarkup(text), Theme.ColorMarkup(Theme.Dim, PoliceGlyph.TrimStart() + Truncate(text, ToolTextLimit)));

    /// <summary>
    /// One line a <c>/cmd</c> run printed (2026-10-09): whole — wrapped by the window, never cut — in the body colour, stderr's in
    /// the warning colour, under <see cref="ToolAnswerIndent"/>. Not a tool's line: a run of them never folds.
    /// </summary>
    public void ShellOutput(string text, bool isError)
    {
        ArgumentNullException.ThrowIfNull(text);
        string markup = ShellOutputMarkup(text, isError);
        // The page's copy (2026-10-15): the stream's lines together, never in a tool run.
        Feed?.AppendOutput(text, isError);
        Line(markup, markup);
    }

    /// <summary>
    /// <see cref="ShellOutput"/>'s markup: the indent and the line, its tabs as four blanks and every other control character
    /// (a stray escape, a carriage return) dropped, so the terminal draws only text. Pinned.
    /// </summary>
    public static string ShellOutputMarkup(string text, bool isError)
    {
        ArgumentNullException.ThrowIfNull(text);
        var clean = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\t')
            {
                clean.Append("    ");
            }
            else if (!char.IsControl(c))
            {
                clean.Append(c);
            }
        }

        return Theme.ColorMarkup(isError ? Theme.Warn : Theme.Ink, ToolAnswerIndent + clean.ToString().TrimEnd());
    }

    /// <summary>
    /// How many lines of a tool run stay while it runs (<c>Tool collapse count</c>, 2026-09-22): read
    /// when a run opens; 0 (the default here, and every console without the pane) folds nothing.
    /// </summary>
    public Func<int> ToolCollapseCount { get; set; } = static () => 0;

    /// <summary>
    /// The Web UI's copy of the transcript (2026-10-14): every line drawn here is recorded there as well, plain — the user's line, a
    /// speaker, a reply growing by its deltas, a tool's one line and its result's, the notices, the rule, a picture's place. Thinking is
    /// not. Null records nothing (headless, the tests that do not ask for it).
    /// </summary>
    public WebUi.TranscriptFeed? Feed { get; set; }

    /// <summary>
    /// A registered picture as the Web UI's entry carries it (later on 2026-10-14): its addresses, size and name, by the screen's id; null for an
    /// id it does not know. Null (the default) leaves a picture entry its words alone.
    /// </summary>
    public Func<int, WebUi.WebPicture?>? WebPicture { get; set; }

    /// <summary>The words a picture entry carries: "a picture" or "N pictures" (the page's alt text, and its whole line before pictures were served).</summary>
    public static string PictureWords(int count) =>
        count == 1 ? "a picture" : count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " pictures";

    /// <summary>The feed's picture entry for <paramref name="ids"/>: its pictures where the screen describes them, marked as the splash's with <paramref name="splash"/>; its seq, or null with no feed.</summary>
    private long? FeedPictures(IReadOnlyList<int> ids, int count, bool splash = false)
    {
        if (Feed is not { } feed || count == 0)
        {
            return null;
        }

        List<WebUi.WebPicture>? pictures = null;
        if (WebPicture is { } describe)
        {
            pictures = [.. ids.Select(describe).OfType<WebUi.WebPicture>()];
        }

        return feed.Add(WebUi.FeedKind.Picture, PictureWords(count), pictures: pictures, splash: splash);
    }

    /// <summary>
    /// Pictures for the Web UI's page alone (later on 2026-10-14): what the PC does not draw — <c>Interface › Show thumbnails</c> <c>off</c>, a picture the
    /// terminal's codecs refused — the page still offers. Nothing at the PC; the entry's seq, or null with no feed or no id.
    /// </summary>
    public long? WebOnlyPictures(IReadOnlyList<int> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Count == 0 ? null : FeedPictures(ids, ids.Count);
    }

    /// <summary>
    /// How many lines a top-level code block of a styled reply may have before the transcript folds
    /// it to its label line (<c>Code collapse count</c>, 2026-09-22): read when a reply opens and
    /// carried by its <see cref="ReplyBlock"/>; 0 (the default here) folds nothing.
    /// </summary>
    public Func<int> CodeCollapseCount { get; set; } = static () => 0;

    // The Code collapse count the open styled reply was begun with.
    private int _codeKeep;

    /// <summary>
    /// Turns a path a reply or a tool line names into the full path of an existing file or folder inside the working folder, or null
    /// (2026-11-01, clickable links and paths): such a path carries a <see cref="LinkText.PathScheme"/> link. Null (the default: smoke, and
    /// every test that does not set one) makes no path links. <c>ChatScreen</c> sets it over its working folder's read-side resolve.
    /// </summary>
    public Func<string, string?>? ResolvePath { get; set; }

    // The path answers (2026-11-02, review P2-4: the disk was asked on the pane's tick, under its lock, so a slow share froze the screen).
    // The layout reads them and never waits: a span not known yet is queued to one background worker and draws unlinked until it answers,
    // when the reply is laid out again (ReplaceLive). _found holds the paths found for the session (the model often writes a file, then
    // names it again); _missed the spans with no file, for this reply only (ClearReply: a file named before it exists links once written);
    // _queued what's asked and not answered. ForgetPaths empties them all when the working folder moves (the answers are full paths under
    // the old one), and _generation keeps an answer for the old folder out. Read on the tick thread, the worker and the renderer's: locked.
    private readonly Dictionary<string, string> _found = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _queued = new(StringComparer.Ordinal);
    private readonly Queue<string> _toResolve = new();
    private readonly Lock _resolvedLock = new();
    private int _generation;
    private bool _resolving;

    // The ReplyBlock last put in the live slot (the worker lays it out again), and the one SettleReply last settled.
    private volatile ReplyBlock? _liveReply;
    private ReplyBlock? _settledReply;

    /// <summary>
    /// Where the path worker runs (2026-11-02, review P2-4): a pool thread. Tests run it inline, or hold it to show the layout doesn't wait.
    /// </summary>
    internal Action<Action> RunResolver { get; set; } = static work => _ = Task.Run(work);

    /// <summary>The resolver the reply's blocks get: <see cref="ResolvePath"/> through the cache, null without one.</summary>
    private Func<string, string?>? ReplyResolver => ResolvePath is null ? null : ResolveCached;

    // The open reply's table-cell glyph style (2026-11-29, BeginAssistant's cellMark), null for every other reply.
    private Func<string, Style?>? _cellMark;

    /// <summary>The cache's answer for <paramref name="text"/>, never the disk: null while it's unknown (then asked in the background) or missing.</summary>
    private string? ResolveCached(string text)
    {
        bool start;
        lock (_resolvedLock)
        {
            if (_found.TryGetValue(text, out var full))
            {
                return full;
            }

            if (_missed.Contains(text) || !_queued.Add(text))
            {
                return null;
            }

            _toResolve.Enqueue(text);
            start = !_resolving;
            _resolving = true;
        }

        if (start)
        {
            RunResolver(ResolveQueued);
        }

        return null;
    }

    /// <summary>The worker: each queued span through <see cref="ResolvePath"/>, then the live reply laid out again when one was found.</summary>
    private void ResolveQueued()
    {
        bool anyFound = false;
        while (true)
        {
            string text;
            int generation;
            lock (_resolvedLock)
            {
                if (!_toResolve.TryDequeue(out text!))
                {
                    _resolving = false;
                    break;
                }

                generation = _generation;
            }

            string? full = AskDisk(text);
            lock (_resolvedLock)
            {
                if (generation != _generation)
                {
                    continue;   // the working folder moved while it was asked
                }

                _queued.Remove(text);
                if (full is not null)
                {
                    _found[text] = full;
                    anyFound = true;
                }
                else
                {
                    _missed.Add(text);
                }
            }
        }

        // Recorded before the block is read: a block put in the slot after this lays itself out with the answer.
        if (anyFound && _liveReply is { } live)
        {
            _pane?.ReplaceLive(live, live.Again());
        }
    }

    /// <summary><see cref="ResolvePath"/> on <paramref name="text"/>, a failure none.</summary>
    private string? AskDisk(string text)
    {
        try
        {
            return ResolvePath?.Invoke(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Before the live reply commits (2026-11-02, review P2-4): its spans the worker hasn't answered are asked here, on the renderer's
    /// thread, and the reply is laid out again when any links, so a reply committed in the tick its last words came in still links its
    /// paths. Rows the pane committed earlier, while the reply streamed, stay as they were drawn: a span answered after its row committed
    /// stays unlinked (rare: a local look takes well under a tick). Once per block.
    /// </summary>
    private void SettleReply()
    {
        if (ResolvePath is null || _liveReply is not { } live || ReferenceEquals(live, _settledReply))
        {
            return;
        }

        bool linked = false;
        foreach (string text in live.PathCandidates)
        {
            int generation;
            lock (_resolvedLock)
            {
                if (_found.ContainsKey(text))
                {
                    linked = true;
                    continue;
                }

                if (_missed.Contains(text))
                {
                    continue;
                }

                generation = _generation;
            }

            string? full = AskDisk(text);
            lock (_resolvedLock)
            {
                if (generation != _generation)
                {
                    continue;
                }

                if (full is not null)
                {
                    _found[text] = full;
                    linked = true;
                }
                else
                {
                    _missed.Add(text);
                }
            }
        }

        if (linked)
        {
            var again = live.Again();
            _pane!.SetLive(again);
            _liveReply = again;
            live = again;
        }

        _settledReply = live;
    }

    /// <summary>
    /// The path answers forgotten (2026-11-02, review P2-4): <c>ChatScreen</c> calls it when the working folder moves (<c>/cwd</c>, a
    /// profile switch), since every answer is a full path under the old one. An answer on its way is dropped.
    /// </summary>
    public void ForgetPaths()
    {
        lock (_resolvedLock)
        {
            _found.Clear();
            _missed.Clear();
            _queued.Clear();
            _toResolve.Clear();
            _generation++;
        }
    }

    /// <summary>A reply block into the live slot, kept for the path worker's second layout.</summary>
    private void SetReplyLive(ReplyBlock block)
    {
        _liveReply = block;
        _pane!.SetLive(block);
    }

    /// <summary>The reply's text emptied, and with it this reply's "no such file" answers (2026-11-01; the found ones kept, 2026-11-02).</summary>
    private void ClearReply()
    {
        _reply.Clear();
        _liveReply = null;
        _settledReply = null;
        lock (_resolvedLock)
        {
            _missed.Clear();
        }
    }

    /// <summary>
    /// A tool call the turn made (<c>ChatScreen.Render</c>, every call, the quiet ones too): counted
    /// by name for the run's summary line (<see cref="ToolGroupText.Summary"/>). The count is the
    /// run's — the calls since anything else was said — whether or not its line is written yet.
    /// </summary>
    public void CountToolCall(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int at = _tally.FindIndex(t => string.Equals(t.Name, name, StringComparison.Ordinal));
        if (at < 0)
        {
            _tally.Add((name, 1));
        }
        else
        {
            _tally[at] = (name, _tally[at].Count + 1);
        }

        FeedSummary();
        if (_run)
        {
            PushSummary();
        }
    }

    /// <summary>A quiet tool's result as one <see cref="ToolNote"/> per line of <paramref name="text"/> (the question tool's answers), blank lines skipped; nothing for a blank text.</summary>
    public void ToolNotes(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var line in text.Split('\n'))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                ToolNote(line);
            }
        }
    }

    public void Diagnostic(DiagnosticEvent evt)
    {
        Feed?.Add(evt.Level >= DiagnosticLevel.Error ? WebUi.FeedKind.Error : WebUi.FeedKind.Warning, Markup.Remove(DiagnosticMarkup(evt)).Trim());
        Line(DiagnosticMarkup(evt), DiagnosticMarkup(evt).TrimStart());
    }

    // ── The assistant's reply ───────────────────────────────────────────────

    /// <summary>
    /// Opens a reply: the glyph, then nothing until the first token. <paramref name="markdown"/>
    /// styles the reply through the pane's live slot (see the class summary); without the pane it
    /// is the plain path whatever the flag says. <paramref name="glyph"/> (2026-10-10) is the reply's glyph, <see cref="GlyphFor"/>'s;
    /// null for <see cref="AssistantGlyph"/>. <paramref name="cellMark"/> (2026-11-29, <c>/bench</c>'s Verdict column in the Bench grid's
    /// colors) styles a table cell's first glyph for this reply only (<see cref="MarkdownView"/>'s); cleared at <see cref="EndAssistant"/>.
    /// </summary>
    public void BeginAssistant(bool markdown = false, string? glyph = null, Func<string, Style?>? cellMark = null)
    {
        if (_assistantOpen)
        {
            return;
        }

        _cellMark = cellMark;

        // The opening calls' lines come before the glyph: a run of their own, the reply's calls another.
        EndRun();
        BreakIfMidText();
        // The reply's ⧉ glyphs are numbered from here (2026-11-02, the copy-code findings): once a turn, so every piece a tool line cut counts.
        _pane?.MarkCopyFloor();
        _openGlyph = string.IsNullOrEmpty(glyph) ? AssistantGlyph : glyph;
        Feed?.Begin(_openGlyph.Trim());
        _slot = markdown && _pane is { Enabled: true };
        if (_slot)
        {
            // The reply's first committed row starts a message (2026-11-01, message jumps): owed to the slot's first commit, or the
            // reply's first tool line or run (2026-11-02, the review: a notice written first took it).
            if (!_speakerMarked)
            {
                _pane!.OweMessageStart();
            }

            ClearReply();
            _glyph = true;
            _codeKeep = CodeCollapseCount();
            SetReplyLive(new ReplyBlock("", glyph: true, codeKeep: _codeKeep, glyphText: _openGlyph, resolvePath: ReplyResolver, cellMark: _cellMark));
        }
        else if (_pane is not null && !_speakerMarked)
        {
            _pane.WriteMessageStart(new RawText(_openGlyph, Theme.Accent));   // the plain path's glyph is the reply's start
        }
        else
        {
            _console.Write(new RawText(_openGlyph, Theme.Accent));
        }

        _state = LineState.GlyphOnly;
        _assistantOpen = true;
        _skipLeadingWhitespace = true;
    }

    /// <summary>The open reply is styled through the pane's live slot.</summary>
    public bool StyledReply => _assistantOpen && _slot;

    /// <summary>
    /// One streamed token, written as-is up to its last non-whitespace character; what trails it
    /// is held (see the class summary). Leading whitespace and blank lines of a reply are dropped
    /// (a thinking-style model streams two empty lines before it says anything).
    /// </summary>
    public void AppendDelta(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_thinkingOpen)
        {
            // The blank lines between the thinking and the answer are nobody's: the block stays until words come.
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            EndFolding();
        }

        if (_skipLeadingWhitespace)
        {
            text = text.TrimStart();
            if (text.Length == 0)
            {
                return;
            }

            _skipLeadingWhitespace = false;
        }

        if (_run && !string.IsNullOrWhiteSpace(text))
        {
            // The reply speaks again: the tool run above it is over.
            EndRun();
        }

        Feed?.Append(text);
        if (_slot)
        {
            // The whole reply again; the pane lays it out on its tick. A slot that was committed
            // behind this class's back (a flow write straight to the pane) starts a fresh, glyph-less block.
            if (_state == LineState.MidText && !_pane!.LiveOpen)
            {
                ClearReply();
                _glyph = false;
            }

            if (_reply.Length == 0 && _glyphPending)
            {
                _glyph = true;   // the reply's first text after a tool line or a notice: the glyph it waited for (2026-10-04)
                _glyphPending = false;
            }

            _reply.Append(text);
            SetReplyLive(new ReplyBlock(_reply.ToString(), _glyph, codeKeep: _codeKeep, glyphText: _openGlyph, resolvePath: ReplyResolver, cellMark: _cellMark));
            _state = LineState.MidText;
            return;
        }

        int end = text.Length;
        while (end > 0 && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        if (end > 0)
        {
            string written = _heldWhitespace.Length == 0 ? text[..end] : _heldWhitespace.Append(text, 0, end).ToString();
            _heldWhitespace.Clear();
            _console.Write(new RawText(written, Theme.Assistant));
            _state = LineState.MidText;
        }

        _heldWhitespace.Append(text, end, text.Length - end);
    }

    /// <summary>
    /// Closes the reply: a dim <c>(no reply)</c> if nothing was said, then the line is ended and a
    /// blank line separates it from what follows. Safe to call when no reply is open, and the
    /// caller's <c>finally</c> should always call it: a reply left open swallows every later line.
    /// <paramref name="footer"/> (2026-11-01, the reply footer) is a dim line under the reply's last, ahead of the blank line: the screen
    /// only, never the page's feed; nothing with no reply open. <paramref name="sources"/> (2026-11-15, the web-tools plan's §2) draw the
    /// 📚 line above it (<see cref="SourcesLine"/>), on the screen and as the feed's own entry; its own gate, so the two never gate each other.
    /// </summary>
    public void EndAssistant(string? footer = null, IReadOnlyList<Web.WebSource>? sources = null)
    {
        _cellMark = null;
        Feed?.End();
        EndThinking();
        CloseShellOutput();   // the reply's end clears a watched run, never a pause (2026-12-07, review #16)
        EndRun();
        _glyphPending = false;
        _speakerMarked = false;
        if (!_assistantOpen)
        {
            return;
        }

        if (Web.WebSources.HasLine(sources))
        {
            Feed?.AddSources(Web.WebSources.LineMarkdown(sources!));
        }

        _heldWhitespace.Clear();
        if (_slot)
        {
            if (_state == LineState.MidText)
            {
                SettleReply();   // its paths asked outside the pane's lock (2026-11-02, review P2-4)
            }

            // One lift and one draw for the block, its blank line, or the glyph line nothing followed.
            using (_pane!.Batch())
            {
                if (_state == LineState.GlyphOnly)
                {
                    DropSlot();
                    _pane!.WriteOwedStart(new RawText(_openGlyph, Theme.Accent));   // the start still owed, when no tool line took it
                    _console.Markup(Theme.DimMarkup(NoReplyText));
                    _console.WriteLine();
                }
                else if (_state == LineState.MidText)
                {
                    CommitSlot();
                }

                WriteSources(sources);
                WriteFooter(footer);
                _console.WriteLine();
            }

            _slot = false;
        }
        else
        {
            if (_state == LineState.GlyphOnly)
            {
                _console.Markup(Theme.DimMarkup(NoReplyText));
                _state = LineState.MidText;
            }

            if (_state != LineState.AtLineStart)
            {
                _console.WriteLine();
            }

            WriteSources(sources);
            WriteFooter(footer);
            _console.WriteLine();
        }

        _state = LineState.AtLineStart;
        _assistantOpen = false;
        _pane?.ForgoMessageStart();   // a reply that committed nothing leaves no mark for the next notice
    }

    /// <summary>The 📚 line at a line's start (2026-11-15); nothing for a turn that read no page and saved no file.</summary>
    private void WriteSources(IReadOnlyList<Web.WebSource>? sources)
    {
        if (Web.WebSources.HasLine(sources))
        {
            _console.Write(SourcesLine(sources!));
            _console.WriteLine();
        }
    }

    /// <summary>
    /// The 📚 line under a reply (2026-11-15, the web-tools plan's §2, feature idea #27): <c>📚 Title (host) · 📥 file (host) · +3 more ·
    /// 2 searches</c>. Each title is the page's own words, so it is shown through <see cref="Llm.Tools.UntrustedText.OneLine"/> (one line, bidi
    /// overrides and hidden characters escaped; since 2026-11-16, the web-tools review's #47, a joiner and a direction mark kept, so an emoji
    /// family and a right-to-left title read as written) and appended as plain text, never markup, its host after it in the dim color, and it carries its URL as the
    /// reply's links do (<see cref="LinkText.WebTarget"/>: the hover hint, the link chord, OSC 8); one the vetting refuses stays plain text.
    /// The first <see cref="Web.WebText.SourcesShown"/>, then a count, so a resize's reflow keeps it whole: it wraps like any line. Pure.
    /// </summary>
    public static Paragraph SourcesLine(IReadOnlyList<Web.WebSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var dim = Theme.DimText;
        var line = new Paragraph();
        line.Append(Web.WebText.SourcesGlyph + " ", dim);
        var listed = Web.WebSources.Listed(sources);
        int searches = Web.WebSources.Searches(sources);
        bool first = true;
        void Separator()
        {
            if (!first)
            {
                line.Append(Web.WebText.SourcesSeparator, dim);
            }

            first = false;
        }

        foreach (var source in listed.Take(Web.WebText.SourcesShown))
        {
            Separator();
            var (label, host) = Web.WebSources.Label(source);
            line.Append(Llm.Tools.UntrustedText.OneLine(label), Theme.Assistant, MarkdownView.LinkOf(LinkText.WebTarget(source.Url)));
            if (host is not null)
            {
                line.Append(" (" + Llm.Tools.UntrustedText.OneLine(host) + ")", dim);
            }
        }

        if (listed.Count > Web.WebText.SourcesShown)
        {
            Separator();
            line.Append(Web.WebText.SourcesMore(listed.Count - Web.WebText.SourcesShown), dim);
        }

        if (searches > 0)
        {
            Separator();
            line.Append(Web.WebText.SourcesSearches(searches), dim);
        }

        return line;
    }

    /// <summary>The reply footer's dim line at a line's start (2026-11-01); nothing for null or empty.</summary>
    private void WriteFooter(string? footer)
    {
        if (!string.IsNullOrEmpty(footer))
        {
            _console.Write(new Markup(Theme.DimMarkup(footer)));
            _console.WriteLine();
        }
    }

    /// <summary>
    /// A piece of the model's thinking, <paramref name="elapsed"/> since its first piece (2026-09-26):
    /// on the styled path it streams in the slot as a <see cref="ThinkingBlock"/> — the bare glyph or the
    /// reply said so far out of it first, a tool run ended — and folds when anything else is written
    /// (<see cref="EndThinking"/>). Leading whitespace is dropped; nothing on the plain path or outside
    /// a reply.
    /// </summary>
    public void AppendThinking(string text, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_assistantOpen)
        {
            // The page's copy (2026-10-15), whatever the pane does: streamed, folded when anything else is written.
            Feed?.AppendThinking(text, elapsed);
        }

        if (!_assistantOpen || !_slot)
        {
            return;
        }

        if (!_thinkingOpen)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            EndRun();
            if (_state == LineState.MidText)
            {
                SettleReply();
            }

            using (_pane!.Batch())
            {
                _glyphAfterThinking = _state == LineState.GlyphOnly;
                if (_glyphAfterThinking)
                {
                    DropSlot();
                }
                else if (_state == LineState.MidText)
                {
                    CommitSlot();
                }
            }

            _heldWhitespace.Clear();
            _thinking.Clear();
            _thinkingOpen = true;
            _state = LineState.AtLineStart;
        }

        _thinking.Append(text);
        _thinkingElapsed = elapsed;
        _pane!.SetLive(new ThinkingBlock(_thinking.ToString()));
    }

    /// <summary>The thinking is streaming in the slot (<see cref="AppendThinking"/>).</summary>
    public bool ThinkingOpen => _thinkingOpen;

    /// <summary>
    /// Whatever folds in the slot ended, the thinking or a command's output (2026-12-06, Item #9): the one call every other write makes first,
    /// so no write lands under a live block.
    /// </summary>
    private void EndFolding()
    {
        EndThinking();
        EndShellOutput();
    }

    // A command's output in the slot (2026-12-06, Item #9): the view's header and summary (count, expanded), the lines kept (a frozen snapshot each
    // block holds as it is, 2026-12-07 review #3) and their characters, the lines handed to the part on show (_partLines: what a paused part folds
    // to, kept or past the cut), whether the block is on show yet (it opens on the first line, a continuation too, or on the cut alone), whether
    // the cap was passed and its row drawn (_outputCutShown: one cut row a run), and whether the reply had said nothing before it.
    private Func<string>? _outputHeader;
    private Func<long, bool, string>? _outputSummary;
    private ImmutableList<(string Text, bool IsError)> _outputLines = ImmutableList<(string Text, bool IsError)>.Empty;
    private long _partLines;
    private long _outputChars;
    private int _outputMax;
    private string? _outputCut;
    private string? _outputGap;   // the dim row for lines dropped before they were drawn (2026-12-08, review fix #32)
    private long _outputGapLines;   // how many, in this part (review #35: the count ran on across parts while the row was per part)
    private Func<long, string>? _outputGapText;
    private bool _outputCutShown;
    private bool _outputShown;
    private bool _glyphAfterOutput;

    /// <summary>A command's output is being watched (<see cref="BeginShellOutput"/>), shown or not yet.</summary>
    public bool ShellOutputOpen => _outputHeader is not null;

    /// <summary>
    /// Whether <see cref="BeginShellOutput"/> would watch a run now (2026-12-07, review #1): a styled reply is open. Pure, so the tool's flow can
    /// ask it before posting the begin to the turn task, which asks again.
    /// </summary>
    public bool CanShowShellOutput => _assistantOpen && _slot;

    /// <summary>
    /// A foreground command's output to stream into the slot (2026-12-06, Item #9): <paramref name="header"/> read at every draw (its time ticks),
    /// <paramref name="summary"/> the fold's words for a line count, the lines kept up to <paramref name="maxChars"/> and then <paramref name="cut"/>
    /// once. Nothing is drawn until the first line (<see cref="AppendShellOutput"/>). False, and nothing is watched, on the plain path or outside a
    /// reply: the caller waits as before then.
    /// </summary>
    public bool BeginShellOutput(Func<string> header, Func<long, bool, string> summary, int maxChars, string cut, Func<long, string>? gap = null)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(summary);
        if (!CanShowShellOutput)
        {
            return false;
        }

        EndThinking();
        CloseShellOutput();
        _outputHeader = header;
        _outputSummary = summary;
        _outputLines = ImmutableList<(string Text, bool IsError)>.Empty;
        _partLines = 0;
        _outputChars = 0;
        _outputMax = Math.Max(1, maxChars);
        _outputCut = null;
        _outputGap = null;
        _outputGapLines = 0;
        _outputGapText = gap;
        _outputCutShown = false;
        _pendingCut = cut;
        _outputShown = false;
        return true;
    }

    private string? _pendingCut;

    /// <summary>
    /// The lines printed since the last call, kept until the cap; none is a tick, the block laid out again with its header read afresh. The
    /// first line opens the block: the reply said so far settled, the bare glyph out of the slot, a tool run ended (as thinking opens). A
    /// continuation after a pause (<see cref="EndShellOutput"/>) opens on its first line too, or on the cut alone.
    /// </summary>
    public void AppendShellOutput(IReadOnlyList<(string Text, bool IsError)> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (_outputHeader is null)
        {
            return;
        }

        _partLines += lines.Count;
        foreach (var line in lines)
        {
            if (_outputCut is not null)
            {
                break;
            }

            if (_outputChars + line.Text.Length > _outputMax)
            {
                if (_outputChars == 0)
                {
                    // The run's first line is over the cap alone (2026-12-07, review #2): its start is kept, so the block and its cut row show.
                    string start = TextCut.Safe(line.Text, _outputMax);
                    _outputLines = _outputLines.Add((start, line.IsError));
                    _outputChars += start.Length + 1;
                }

                _outputCut = _pendingCut;
                break;
            }

            _outputLines = _outputLines.Add(line);
            _outputChars += line.Text.Length + 1;
        }

        if (!_outputShown)
        {
            if (_outputLines.Count == 0 && (_outputCut is null || _outputCutShown))
            {
                return;   // a run that prints nothing shows no block; a part past a cut already drawn opens none either
            }

            EndRun();
            if (_state == LineState.MidText)
            {
                SettleReply();
            }

            using (_pane!.Batch())
            {
                _glyphAfterOutput = _state == LineState.GlyphOnly;
                if (_glyphAfterOutput)
                {
                    DropSlot();
                }
                else if (_state == LineState.MidText)
                {
                    CommitSlot();
                }
            }

            _heldWhitespace.Clear();
            _outputShown = true;
            _state = LineState.AtLineStart;
        }

        // The block binds what it holds now (2026-12-07, reviews #3 and #16): a pane flush of the streaming block keeps this count and these lines.
        var kept = _outputLines;
        long n = _partLines;
        var summary = _outputSummary!;
        _pane!.SetLive(new ShellOutputBlock(_outputHeader(), kept, _outputCut, e => summary(n, e), ended: false, _outputGap));
        if (_outputCut is not null)
        {
            _outputCutShown = true;
        }
    }

    /// <summary>The watched run's state cleared, a shown block committed folded to the lines its part was handed (the reply's end, a new run).</summary>
    private void CloseShellOutput() => EndShellOutput(final: true, total: _partLines);

    /// <summary>
    /// A shown block into the transcript, folded to its summary, the bare glyph back in the slot when the reply had said nothing before it;
    /// nothing when no line came. Another write pauses the block (<see cref="EndFolding"/>, 2026-12-07, review #16): the part so far commits
    /// folded to its own lines and the next line opens a continuation under the same header. Only the run's end (<paramref name="final"/>)
    /// folds to <paramref name="total"/> and clears the run.
    /// </summary>
    public void EndShellOutput(bool final = false, long total = 0)
    {
        if (_outputHeader is not { } header)
        {
            return;
        }

        long count = final ? total : _partLines;
        var summary = _outputSummary!;
        _partLines = 0;
        if (final)
        {
            _outputHeader = null;
            _outputSummary = null;
        }

        if (!_outputShown)
        {
            return;
        }

        // Both words frozen from the count (2026-12-07, review #43): the committed fold no longer reads the session.
        string folded = summary(count, false);
        string open = summary(count, true);
        _outputShown = false;
        using (_pane!.Batch())
        {
            _pane.SetLive(new ShellOutputBlock(header(), _outputLines, _outputCut, e => e ? open : folded, ended: true, _outputGap));
            _pane.CommitLive();
            if (_glyphAfterOutput)
            {
                ClearReply();
                _glyph = true;
                SetReplyLive(new ReplyBlock("", glyph: true, codeKeep: _codeKeep, glyphText: _openGlyph, resolvePath: ReplyResolver, cellMark: _cellMark));
                _state = LineState.GlyphOnly;
            }
            else
            {
                _state = LineState.AtLineStart;
            }
        }

        _outputLines = ImmutableList<(string Text, bool IsError)>.Empty;
        _outputGap = null;   // said once, in the part it came with
        _outputGapLines = 0;
        _skipLeadingWhitespace = true;
    }

    /// <summary>
    /// <paramref name="lines"/> more of the watched run's lines were dropped before they could be drawn (2026-12-08, review fix #32): counted in
    /// this part (review #35) and shown as the dim row under its header from the next draw on, in the words <see cref="BeginShellOutput"/> was
    /// given (<c>ShellText.OutputGap</c>); none given, no row.
    /// </summary>
    public void ShellOutputGap(long lines)
    {
        if (_outputHeader is not null && _outputGapText is { } text && lines > 0)
        {
            _outputGapLines += lines;
            _outputGap = text(_outputGapLines);
        }
    }

    /// <summary>
    /// The thinking block into the transcript, folded to its summary with the last elapsed time; the
    /// slot then holds the bare glyph again when the reply had said nothing before it. Nothing
    /// without one. Every other write calls it first.
    /// </summary>
    public void EndThinking()
    {
        if (!_thinkingOpen)
        {
            return;
        }

        _thinkingOpen = false;
        using (_pane!.Batch())
        {
            _pane.SetLive(new ThinkingBlock(_thinking.ToString(), _thinkingElapsed));
            _pane.CommitLive();
            if (_glyphAfterThinking)
            {
                ClearReply();
                _glyph = true;
                SetReplyLive(new ReplyBlock("", glyph: true, codeKeep: _codeKeep, glyphText: _openGlyph, resolvePath: ReplyResolver, cellMark: _cellMark));
                _state = LineState.GlyphOnly;
            }
            else
            {
                _state = LineState.AtLineStart;
            }
        }

        _thinking.Clear();
        _skipLeadingWhitespace = true;
    }

    // ── Spinner ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs <paramref name="work"/> behind a themed spinner. With the pane on the screen the
    /// spinner is the pane's hint row and the transcript is untouched. Otherwise it is Spectre's
    /// <c>Status</c>, which needs the start of a line and erases its own region on exit, so nothing
    /// may be written while it runs: callers open the assistant glyph <em>after</em> this returns,
    /// never before. On a non-interactive console the work simply runs.
    /// </summary>
    public Task<T> WithSpinnerAsync<T>(string label, Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return WithSpinnerAsync(label, _ => work());
    }

    /// <summary>
    /// <see cref="WithSpinnerAsync{T}(string, Func{Task{T}})"/> whose work can change the label
    /// (a download's progress, "transcribing…") through the spinner's own API, which is the one
    /// write allowed while it runs. The setter may be called from any thread; on a non-interactive
    /// console it does nothing.
    /// </summary>
    public async Task<T> WithSpinnerAsync<T>(string label, Func<Action<string>, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        // The Web UI's page shows this spinner on its status row (2026-10-15, ScreenPane.BusyNow), so the transcript gets no line for it.
        return await SpinAsync(label, work).ConfigureAwait(false);
    }

    private async Task<T> SpinAsync<T>(string label, Func<Action<string>, Task<T>> work)
    {
        if (_pane is { Enabled: true })
        {
            using (var busy = _pane.BeginBusy(label))
            {
                return await work(busy.SetLabel).ConfigureAwait(false);
            }
        }

        if (!_console.Profile.Capabilities.Interactive)
        {
            return await work(_ => { }).ConfigureAwait(false);
        }

        if (_state != LineState.AtLineStart)
        {
            _console.WriteLine();
            _state = LineState.AtLineStart;
        }

        return await _console.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Theme.SpinnerStyle)
            .StartAsync(Theme.DimMarkup(label), ctx => work(text =>
            {
                // Refresh as well as set: the spinner repaints on its own tick, and a label that
                // changes and finishes between two ticks would never be seen.
                ctx.Status(Theme.DimMarkup(text));
                ctx.Refresh();
            }))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The pane's spinner (<see cref="ScreenPane.BeginBusy"/>: the label with its elapsed count in
    /// the hint row) held by the caller until the scope is disposed, with the transcript written
    /// under it meanwhile — the pane draws its own hint row under every write, so a reply can
    /// stream and its 🛠️ lines print while the spinner runs; the scope's <see cref="ScreenPane.BusyScope.SetLabel"/>
    /// renames it as the turn's stage changes. Null without the pane: Spectre's <c>Status</c>
    /// cannot span a write, and there <see cref="WithSpinnerAsync{T}(string, Func{Task{T}})"/>
    /// over the first wait is all a turn gets.
    /// </summary>
    public ScreenPane.BusyScope? BeginBusy(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _pane is { Enabled: true } ? _pane.BeginBusy(label) : null;
    }

    // ── Internals ───────────────────────────────────────────────────────────

    /// <summary>
    /// A tool run's line (2026-09-22): with the pane on the screen and a <see cref="ToolCollapseCount"/>
    /// above 0 it joins the open run — one is opened first, the reply's bare glyph becoming its lead
    /// (dropped from the slot, or taken back out of the flow on the plain path) — and past the count
    /// the pane folds the run under its summary. Otherwise the plain line it always was.
    /// </summary>
    /// <remarks><paramref name="tail"/>: a slow tool's time (2026-11-02, review P2-1), kept apart from <paramref name="fullMarkup"/> so the
    /// line keeps its hanging shape; the inline markup carries it glued, as a line with no indent to keep.</remarks>
    private void ToolLine(string fullMarkup, string inlineMarkup, bool sameUnit = false, ToolLink? link = null, string? tail = null) =>
        ToolWrite(new EndedLine(Hanging(fullMarkup, link, tail)), () => WriteLine(fullMarkup, inlineMarkup, link, tail), sameUnit);

    /// <summary>
    /// A one-line markup (<c>[style]  · text[/]</c>, every line builder's shape) as a renderable whose wrapped rows start under its
    /// text, not at column 0 (2026-10-04, the UI review: a long path in a 🛠️ line wrapped to the window's edge): the leading
    /// blanks, the glyph and the blanks after it are the first row's prefix, as many blanks the others'. Any other shape — nested
    /// markup, nothing after the glyph — is the plain line it was. <paramref name="tail"/> (2026-11-02, review P2-1: a slow tool's time glued
    /// onto the markup made it a second span, so a long line wrapped to column 0 again) is dim text at the body's end, inside the indent.
    /// </summary>
    internal static IRenderable Hanging(string markup, ToolLink? link = null, string? tail = null)
    {
        ArgumentNullException.ThrowIfNull(markup);
        string glued = markup + TimeMarkup(tail);
        int close = markup.IndexOf(']', StringComparison.Ordinal);
        if (!markup.StartsWith('[') || markup.StartsWith("[[", StringComparison.Ordinal) || close < 0 || !markup.EndsWith("[/]", StringComparison.Ordinal))
        {
            return new Markup(glued);
        }

        string tag = markup[1..close];
        string inner = markup[(close + 1)..^3];
        if (inner.Replace("[[", "", StringComparison.Ordinal).Contains('['))
        {
            return new Markup(glued);   // a span inside: drawn whole
        }

        if (link is not null)
        {
            return HangingLinked(tag, inner, link.Value, tail) ?? new Markup(glued);
        }

        int start = 0;
        while (start < inner.Length && inner[start] == ' ')
        {
            start++;
        }

        int end = start;
        while (end < inner.Length && inner[end] != ' ')
        {
            end++;
        }

        int text = end;
        while (text < inner.Length && inner[text] == ' ')
        {
            text++;
        }

        if (start == end || text == end || text == inner.Length)
        {
            return new Markup(glued);
        }

        string prefix = inner[..text].Replace("[[", "[", StringComparison.Ordinal).Replace("]]", "]", StringComparison.Ordinal);
        Style style;
        try
        {
            style = Style.Parse(tag);
        }
        catch (InvalidOperationException)
        {
            return new Markup(glued);
        }

        return new UI.Markdown.HangingIndent(prefix, new string(' ', TextCells.Width(prefix)), style, new Markup("[" + tag + "]" + inner[text..] + "[/]" + TimeMarkup(tail)));
    }

    /// <summary>
    /// <see cref="Hanging"/>'s shape with <paramref name="link"/> in its body (2026-11-01): the same prefix and indent (drawn in the line's
    /// style, which has no link, so blank cells and the glyph never open anything), the body a <see cref="Paragraph"/> of up to three runs
    /// in the line's style — before, the link, after — which wraps exactly as the markup's own paragraph did. Null for a shape it cannot read.
    /// </summary>
    private static IRenderable? HangingLinked(string tag, string inner, ToolLink link, string? tail = null)
    {
        Style style;
        try
        {
            style = Style.Parse(tag);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        string plain = Unescape(inner);
        int start = 0;
        while (start < plain.Length && plain[start] == ' ')
        {
            start++;
        }

        int end = start;
        while (end < plain.Length && plain[end] != ' ')
        {
            end++;
        }

        int text = end;
        while (text < plain.Length && plain[text] == ' ')
        {
            text++;
        }

        if (start == end || text == end || text == plain.Length || link.Start < text)
        {
            return WithTail(LinkedRuns(style, plain, link), tail);   // no prefix to hang under: the whole line, linked
        }

        string prefix = plain[..text];
        var body = WithTail(LinkedRuns(style, plain[text..], link with { Start = link.Start - text }), tail);
        return new UI.Markdown.HangingIndent(prefix, new string(' ', TextCells.Width(prefix)), style, body);
    }

    /// <summary><paramref name="paragraph"/> with <paramref name="tail"/> after it in the dim color, as <see cref="TimeMarkup"/> draws it.</summary>
    private static Paragraph WithTail(Paragraph paragraph, string? tail)
    {
        if (!string.IsNullOrEmpty(tail))
        {
            paragraph.Append(tail, new Style(foreground: Theme.Dim));
        }

        return paragraph;
    }

    /// <summary>
    /// <paramref name="text"/> (plain, already unescaped) as a <see cref="Paragraph"/> in <paramref name="style"/>, the stretch
    /// <paramref name="link"/> covers carrying its target (2026-11-01). Each run goes through <see cref="Emoji.Replace(string)"/> as a
    /// <see cref="Markup"/>'s text does, so a linked line reads exactly as it would unlinked. The one builder for <see cref="Hanging"/>'s
    /// body and <see cref="WriteLine"/>'s glyph-side lines, so they cannot drift.
    /// </summary>
    internal static Paragraph LinkedRuns(Style style, string text, ToolLink link)
    {
        int start = Math.Clamp(link.Start, 0, text.Length);
        int end = Math.Clamp(link.Start + link.Length, start, text.Length);
        var paragraph = new Paragraph();
        if (start > 0)
        {
            paragraph.Append(Emoji.Replace(text[..start]), style);
        }

        if (end > start)
        {
            paragraph.Append(Emoji.Replace(text[start..end]), style, UI.Markdown.MarkdownView.LinkOf(link.Target));
        }

        if (end < text.Length)
        {
            paragraph.Append(Emoji.Replace(text[end..]), style);
        }

        return paragraph;
    }

    /// <summary>A one-line markup's text with its escapes read back (<c>[[</c> to <c>[</c>, <c>]]</c> to <c>]</c>).</summary>
    private static string Unescape(string inner) => inner.Replace("[[", "[", StringComparison.Ordinal).Replace("]]", "]", StringComparison.Ordinal);

    /// <summary>A one-line markup's style and plain text, or null for any other shape.</summary>
    private static (Style Style, string Text)? OneLine(string markup)
    {
        int close = markup.IndexOf(']', StringComparison.Ordinal);
        if (!markup.StartsWith('[') || markup.StartsWith("[[", StringComparison.Ordinal) || close < 0 || !markup.EndsWith("[/]", StringComparison.Ordinal))
        {
            return null;
        }

        string inner = markup[(close + 1)..^3];
        if (inner.Replace("[[", "", StringComparison.Ordinal).Contains('['))
        {
            return null;
        }

        try
        {
            return (Style.Parse(markup[1..close]), Unescape(inner));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// A renderable and a line break after it: a tool run's member must end with one. <see cref="IReflowable"/> (2026-10-29): every
    /// caller wraps <see cref="Hanging"/>'s markup, so a notice, a warning or an error is laid out again on a resize.
    /// </summary>
    private sealed class EndedLine(IRenderable inner) : IRenderable, IReflowable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            foreach (var segment in inner.Render(options, maxWidth))
            {
                yield return segment;
            }

            yield return Segment.LineBreak;
        }
    }

    /// <summary>
    /// <see cref="ToolLine"/> for any write (2026-10-03, an edit's diff of many rows): <paramref name="member"/> joins the run —
    /// it must end with a line break — or, with no run to join, <paramref name="alone"/> writes it the way it always was.
    /// </summary>
    private void ToolWrite(IRenderable member, Action alone, bool sameUnit = false)
    {
        EndFolding();
        bool open = _run && _pane!.ToolGroupOpen;
        int keep = open ? 0 : ToolCollapseCount();
        if (!open && (_pane is not { Enabled: true } || keep <= 0))
        {
            _run = false;
            if (_pane is not null)
            {
                _pane.OwedStartWrite(alone);   // no run: the reply's first tool line still takes its owed start (2026-11-02)
            }
            else
            {
                alone();
            }

            return;
        }

        _heldWhitespace.Clear();
        using (_pane!.Batch())
        {
            if (!open)
            {
                if (_state == LineState.GlyphOnly)
                {
                    bool plain = !_slot;
                    if (_slot)
                    {
                        // The glyph waits for the reply's text (2026-10-04): the run starts with no lead.
                        DropSlot();
                        _glyphPending = true;
                        _pane.BeginToolGroup(keep);
                    }
                    else
                    {
                        _pane.BeginToolGroup(keep, new RawText(_openGlyph, Theme.Accent), absorbOpenLine: plain);
                    }
                }
                else
                {
                    BreakIfMidText();
                    _pane.BeginToolGroup(keep);
                }

                _run = true;
                PushSummary();
            }
            else
            {
                BreakIfMidText();
            }

            _pane.WriteToolLine(member, sameUnit);
        }

        _state = LineState.AtLineStart;
    }

    /// <summary><see cref="WriteLine"/> for a block that renders its own rows and line breaks (<see cref="ToolDiff"/>).</summary>
    private void WriteBlock(IRenderable full, IRenderable inline)
    {
        EndFolding();
        _heldWhitespace.Clear();
        if (_state == LineState.GlyphOnly)
        {
            if (_slot)
            {
                using (_pane!.Batch())
                {
                    DropSlot();
                    _glyphPending = true;   // the glyph kept for the reply's text (2026-10-04)
                    _console.Write(full);
                }
            }
            else
            {
                _console.Write(inline);
            }
        }
        else
        {
            BreakIfMidText();
            _console.Write(full);
        }

        _state = LineState.AtLineStart;
    }

    /// <summary>The open run's summary from the tally, folded and unfolded, into the pane.</summary>
    private void PushSummary() =>
        _pane!.SetToolGroupSummary(new Markup(ToolGroupText.SummaryMarkup(_tally, expanded: false, _failed)), new Markup(ToolGroupText.SummaryMarkup(_tally, expanded: true, _failed)));

    /// <summary>
    /// Something other than a tool line is said: the open run is over (the pane shrinks a folded
    /// one to its summary) and the tally starts again.
    /// </summary>
    private void EndRun()
    {
        _tally.Clear();
        _failed = 0;
        _callOpen = false;
        Feed?.EndToolRun();
        if (_run)
        {
            _run = false;
            _pane?.EndToolGroup();
        }
    }

    // The open tool run (the pane holds it) and the calls counted for its summary.
    private bool _run;

    // A call's line was the last tool write (2026-10-04): its result or note joins its unit.
    private bool _callOpen;
    private readonly List<(string Name, int Count)> _tally = new();

    // The run's failed results (2026-10-04): the summary's "· N failed".
    private int _failed;

    /// <summary>A line-shaped write that is not a tool's: it ends the tool run, then <see cref="WriteLine"/>.</summary>
    private void Line(string fullMarkup, string inlineMarkup)
    {
        EndRun();
        WriteLine(fullMarkup, inlineMarkup);
    }

    /// <summary>
    /// A line-shaped write: its own line, except right after a bare glyph where it continues that line. <paramref name="link"/> (2026-11-01,
    /// a tool line's target, plan review D68: the plain path runs with the pane on the screen too, at <c>Tool collapse count</c> 0) is drawn
    /// only while the pane is on the screen: no pane, no clicks.
    /// </summary>
    private void WriteLine(string fullMarkup, string inlineMarkup, ToolLink? link = null, string? tail = null)
    {
        string glued = fullMarkup + TimeMarkup(tail);
        EndFolding();
        _heldWhitespace.Clear();
        if (_pane is not { Enabled: true })
        {
            link = null;
        }

        if (_state == LineState.GlyphOnly)
        {
            if (_slot)
            {
                // The bare glyph is in the slot: dropped, the line on its own, the glyph kept for the reply's text (2026-10-04).
                using (_pane!.Batch())
                {
                    DropSlot();
                    _glyphPending = true;
                    MarkupLineLinked(glued, link);
                }
            }
            else
            {
                MarkupLineLinked(inlineMarkup, link);
            }
        }
        else
        {
            BreakIfMidText();
            _console.Write(new EndedLine(Hanging(fullMarkup, link, tail)));   // wrapped rows under the text (2026-10-04), the time inside (P2-1)
        }

        _state = LineState.AtLineStart;
    }

    /// <summary><see cref="AnsiConsoleExtensions.MarkupLine(IAnsiConsole, string)"/>, or with a <paramref name="link"/> the same text as <see cref="LinkedRuns"/> and a line break.</summary>
    private void MarkupLineLinked(string markup, ToolLink? link)
    {
        if (link is { } linked && OneLine(markup) is { } line)
        {
            // The link's place is counted in the full line's text, which starts with the tool glyph's blanks; an inline form without
            // them moves it left by as many.
            int lead = ToolGlyph.Length - ToolGlyph.TrimStart().Length;
            bool trimmed = !line.Text.StartsWith(ToolGlyph, StringComparison.Ordinal) && line.Text.StartsWith(ToolGlyph.TrimStart(), StringComparison.Ordinal);
            _console.Write(LinkedRuns(line.Style, line.Text, trimmed ? linked with { Start = linked.Start - lead } : linked));
            _console.WriteLine();
            return;
        }

        _console.MarkupLine(markup);
    }

    private void BreakIfMidText()
    {
        EndFolding();
        _heldWhitespace.Clear();
        if (_state == LineState.AtLineStart)
        {
            return;
        }

        if (_slot && _assistantOpen)
        {
            if (_state == LineState.GlyphOnly)
            {
                // The bare glyph out of the slot, kept for the reply's text (2026-10-04): no lone glyph line.
                DropSlot();
                _glyphPending = true;
            }
            else
            {
                // The block's lines go into the flow, ended: the next write starts its own line.
                CommitSlot();
            }
        }
        else
        {
            _console.WriteLine();
        }

        _state = LineState.AtLineStart;
    }

    /// <summary>The slot's text becomes transcript; the next stretch of this reply is flush-left.</summary>
    private void CommitSlot()
    {
        SettleReply();   // a no-op when the caller settled it already, outside the lock
        _pane!.CommitLive();
        ClearReply();
        _glyph = false;
    }

    /// <summary>The slot is emptied without writing (nothing was said in it).</summary>
    private void DropSlot()
    {
        _pane!.DiscardLive();
        ClearReply();
        _glyph = false;
    }

    private static Color DiagnosticColor(DiagnosticLevel level) => level switch
    {
        DiagnosticLevel.Error => Theme.Bad,
        DiagnosticLevel.Warning => Theme.Warn,
        _ => Theme.Dim,
    };
}
