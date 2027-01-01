using System.Collections.Concurrent;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>How a line submitted while a reply runs is handled (<see cref="ChatScreen.MidTurnPolicy"/>).</summary>
public enum MidTurnClass
{
    /// <summary>Not a command: queued, or left for the idle line, and sent when the reply ends.</summary>
    Message,

    /// <summary>A pane that reads the keys until ESC while the reply streams under it (<c>/help</c>, <c>/settings</c>, <c>/memory</c>, a confirmation).</summary>
    Pane,

    /// <summary>Runs at once on the turn's task, its feedback a notice line in the reply (<c>/tts off</c>, <c>/timer 5m</c>).</summary>
    Quick,

    /// <summary>Cancels the turn like ESC and runs at the idle line that follows (<c>/clear</c>, <c>/new</c>, <c>/exit</c>).</summary>
    Cancel,

    /// <summary>
    /// Waits for the reply to end, then runs as if typed at the idle line (<c>/profile</c>, <c>/server</c>, <c>/compact</c> …).
    /// Dropped with a notice until later on 2026-09-27 (the user's call): now the line joins the queue as a message does
    /// (the pending lines under <c>Queue mode</c> <c>disabled</c> or <c>/botchat</c>), so it follows <c>Queue cancel mode</c> too.
    /// </summary>
    Deferred,
}

/// <summary>
/// Commands while a reply runs (2026-09-15). The turn's key watcher offers every completed line to
/// <see cref="OnMidTurnLineAsync"/> on its own task; what happens next follows <see cref="MidTurnPolicy"/>.
///
/// <para>Two tasks, one rule each. <b>The turn task is the only transcript writer and the only
/// mutator of turn state</b>: a quick command is posted as an <em>act</em> to <see cref="_acts"/>
/// and run where the turn loop selects on "the next event or an act" (<see cref="NextEventAsync"/>),
/// so <c>/tts off</c> lands within a poll even while the model is inside a buffered tool call, and
/// a notice breaks the streamed paragraph exactly as a timer alert does. <b>The watcher task owns
/// the keys and the overlay</b>: a pane command runs its pane phase there — the pane's writes are
/// under the <see cref="ScreenPane"/>'s lock, its reads are of locked or snapshotted state — and
/// posts its act (a memory wipe, the trash) to the turn task. ESC closes the pane, the next ESC
/// cancels the turn. Anything the pane phase would say to the transcript goes through
/// <see cref="FlowSink"/>, which posts while a turn runs and writes directly otherwise. The
/// <c>ask_user</c> tool goes the other way (<see cref="AskUserAsync"/>, 2026-09-15): it runs on the
/// turn task and hands its pane to the watcher as a request, then waits for the answers.</para>
///
/// <para>A reconnect is never run mid-turn — <see cref="LlmSession.Connect"/> disposes the client
/// the turn streams from — so a switch saves at once, flags <see cref="_deferred"/> and the
/// reconnect follows the turn quietly (<see cref="EndTurnAsync"/>). <c>/settings</c> refuses the
/// rows that would need one (<see cref="SettingsMenu.RefusedMidTurn"/>). Without the pane on the
/// screen nothing here runs: the watcher gets no hook and every line is type-ahead as before.</para>
/// </summary>
internal sealed partial class ChatScreen
{
    // Acts the turn task runs at its next select point; the signal wakes the select. A poster
    // enqueues, then completes the signal; the drain swaps a fresh signal in before it empties the
    // queue, so a post between the two is either drained now or wakes the next wait.
    private readonly ConcurrentQueue<Func<Task>> _acts = new();
    private TaskCompletionSource _actSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // True from a turn's start until its pane phase (if any) closed and its acts were drained.
    private volatile bool _turnRunning;

    /// <summary>
    /// A <c>/claude</c> run streams (2026-12-31, the last-10 review's #19): its loop runs the acts, as a turn's does. Until then <see cref="RunOrPost"/>
    /// ran them on the watcher, beside the transcript's one writer.
    /// </summary>
    private volatile bool _asideRunning;

    /// <summary>
    /// Whether a reply runs (2026-11-02, the review: the <c>/usage</c> Context tab said "a reply is running" under any watched wait): set
    /// by <see cref="RunTurnAsync"/> beside <see cref="_turnRunning"/>, never by a wait of <see cref="StartReplyWatch"/> alone (a model load,
    /// <c>/print</c>, a bot's speech); cleared where <see cref="_turnRunning"/> is.
    /// </summary>
    private volatile bool _replyRunning;

    // Fired when the reply ends with a pane still open on it (2026-10-12, the user's ask): the pane's ReplyRun, so the rows the reply
    // held back open where the pane stands. A fresh one per reply (BeginReplyRun); never fired under /botchat or a load, whose end is
    // no idle line (the next bot, the connect).
    private CancellationTokenSource _replyEnded = new();

    // What a pane the reply ended under handed back (2026-10-12), carried out as the pane closes (ApplyPaneHandoverAsync): the settings
    // changes, an embedded model picked. Written on the watcher task, read on the turn task after the pane's await. A session to restore went
    // on 2026-12-04: the /usage Sessions tab's restore runs as a typed /sessions <id> (UsageRunAsTyped), queued to the reply's end.
    private SettingsChanges _handoverChanges;
    private EmbeddedLlm.EmbeddedModel? _handoverEmbedded;

    // Set when the hand-over switched the profile or replaced the conversation: the turn's tail (the plan, the reflection) is about one gone.
    private bool _handoverReset;

    /// <summary>The reply under a pane opened now, asked live (2026-10-12, <see cref="ReplyRun"/>).</summary>
    private ReplyRun Reply => new(_replyEnded.Token);

    /// <summary>A reply starts (2026-10-12): a fresh end signal for the panes opened under it.</summary>
    private void BeginReplyRun()
    {
        var previous = Interlocked.Exchange(ref _replyEnded, new CancellationTokenSource());
        previous.Dispose();
        Interlocked.Exchange(ref _watchOver, new CancellationTokenSource()).Dispose();
    }

    // Whether the turn's stage is a tool's (2026-10-04): the busy row's step clock (ScreenPane.StepClockShown).
    private volatile bool _toolStage;

    // The reconnects the turn's quick switches owe, applied after the turn (the turn task only).
    private SettingsChanges _deferred;

    // Closes a pane opened mid-turn when the turn's end needs the keys back at once (the interrupt's listen).
    private CancellationTokenSource? _paneClose;

    // The embedded model's load under its own watch (LoadUnderWatchAsync, 2026-10-01): its cancel, which a double-click on the
    // spinner's label fires (HintClickLine on the watcher task, the pane's LabelZone on the draw); null otherwise.
    private volatile CancellationTokenSource? _loadCancel;

    /// <summary>Whether the watch running is the embedded model's load, not a reply (<see cref="LoadUnderWatchAsync"/>): the notices say "the load", and <see cref="MidTurnPolicyUnderLoad"/> holds.</summary>
    private bool LoadRunning => _loadCancel is not null;

    // The transcript for the menus' flow lines and the confirmations' pre-checks (see FlowSink).
    private readonly INoticeSink _flow;

    /// <summary>The notice for a command typed while a reply runs that has to wait for it: the line runs when the reply ends (later on 2026-09-27; it was dropped before). Pinned.</summary>
    public static string MidTurnDeferredNotice(string word) => $"({word} runs when the reply ends)";

    /// <summary>
    /// <see cref="MidTurnDeferredNotice(string)"/> under the embedded model's load when <paramref name="load"/> (2026-10-01, the
    /// review's finding: there is no reply to end): <c>(/profile runs when the load ends)</c> — it runs whether the load ends
    /// loaded or cancelled. Pinned.
    /// </summary>
    public static string MidTurnDeferredNotice(string word, bool load) => load ? $"({word} runs when the load ends)" : MidTurnDeferredNotice(word);

    /// <summary>The notice after a switch saved mid-turn: the reconnect it needs follows the reply. Pinned.</summary>
    public static string MidTurnSwitchNotice(string what, bool on) => MidTurnSwitchNotice(what, on, load: false);

    /// <summary><see cref="MidTurnSwitchNotice(string, bool)"/> under the embedded model's load when <paramref name="load"/> (2026-10-01): <c>… connecting when the load ends</c>. Pinned.</summary>
    public static string MidTurnSwitchNotice(string what, bool on, bool load)
    {
        // The switch's own glyph, on and off alike (2026-09-22, the user's pick).
        string glyph = what switch
        {
            SpeechOutputWord => NoticeGlyphs.Tts,
            VoiceInputWord => NoticeGlyphs.Stt,
            WakeWordWord => NoticeGlyphs.Wake,
            InterruptWord => NoticeGlyphs.Interrupt,
            _ => "",
        };
        string end = load ? "the load ends" : "this reply ends";
        return on ? $"({glyph}{what} on — connecting when {end})" : $"({glyph}{what} off — applies when {end})";
    }

    /// <summary>The notice after <c>/reasoning</c> saved a level mid-turn (under the menu's own saved line). Pinned.</summary>
    public const string MidTurnAppliesNotice = "(applies when this reply ends)";

    /// <summary>
    /// <see cref="MidTurnAppliesNotice"/> under the embedded model's load (2026-10-01, the review's finding: no reply to end) —
    /// true whether this load ends loaded (the quiet reconnect after it) or cancelled (the next connect reads the level). Pinned.
    /// </summary>
    public const string LoadAppliesNotice = "(applies when the model has loaded)";

    /// <summary>The notice for a level saved under a reply or a load, whichever runs.</summary>
    private string AppliesNotice => LoadRunning ? LoadAppliesNotice : MidTurnAppliesNotice;

    /// <summary>The words <see cref="MidTurnSwitchNotice"/> names the four switches by. Pinned.</summary>
    public const string SpeechOutputWord = "speech output";
    public const string VoiceInputWord = "voice input";
    public const string WakeWordWord = "wake word";
    public const string InterruptWord = "interrupt";

    /// <summary>The tail a confirmation gets on a console without menus, where the answer is typed. Pinned.</summary>
    public const string TypedConfirmSuffix = " y = yes, anything else = keep";

    /// <summary>A confirmation question as the typed-answer path prints it. Pinned.</summary>
    public static string TypedConfirm(string question) => question + TypedConfirmSuffix;

    /// <summary>
    /// What a line does while a reply runs, by command (the user's lists, 2026-09-15): the info
    /// panes (the bare <c>/help</c>; <c>/help &lt;words&gt;</c> waits since 2026-10-14, a message or a block in the transcript), <c>/settings</c>, <c>/memory</c> every way (2026-09-22: <c>forget</c>'s confirmation
    /// is a pane as the list is, and so was <c>copy &lt;profile&gt;</c>'s until it became <c>/profile push|pull memory</c>
    /// on 2026-10-13 — so the word never changes the class; the standalone
    /// <c>/forget</c> was a pane too, and <c>/memcopy</c> was refused until the word folded in),
    /// <c>/clear history</c>'s (2026-09-25) confirmation (<c>/emptytrash</c>'s too until 2026-10-01) and the <c>/reasoning</c>
    /// picker and <c>/queue</c> (2026-09-18) are <see cref="MidTurnClass.Pane"/> (<c>/expand</c> and <c>/collapse</c>, 2026-09-22 — <c>/tools expand|collapse</c> until later that day — quick like <c>/queue clear</c>), as were <c>/cmdlist</c> (2026-09-21: the <c>Shell › Allowed commands</c> row, which <c>/tools</c> edits under a reply too) and <c>/police</c> (2026-09-22, its <c>Shell › Police</c> row the same way) until they became <c>/tools shell allowed|police</c> (2026-10-09), panes with <c>/tools</c>; the four speech switches, <c>/reasoning</c>
    /// with a level, <c>/queue</c> with a word (<c>clear</c>, 2026-09-21: the drop on the turn task, or the usage error), <c>/copy</c>, <c>/memory remember</c> (<c>/remember</c> until 2026-11-20; quick only in the string form, which reads the word: here every <c>/memory</c> is a pane), <c>/explore</c>, <c>/log</c> (2026-09-22: an editor launch like <c>/explore</c>'s), <c>/timer</c>, <c>/comfy view</c> (2026-09-27, the string form of this policy) and an unknown
    /// command are <see cref="MidTurnClass.Quick"/>; <c>/clear</c>, <c>/new</c>, <c>/splash</c> (2026-09-19), <c>/rewind</c> (2026-09-30: it rewrites the history the turn appends to, so the reply stops and the picker opens at the idle line) and <c>/exit</c> cancel; the rest
    /// (<c>/profile</c>, <c>/theme</c> (2026-09-23, the user's call: a theme change waits for the reply to end, like its <c>Theme</c> row on the settings pane — it cancelled the reply as <c>/splash</c> does until later that day), <c>/server</c>, <c>/model</c>, <c>/compact</c>, <c>/cwd</c>, <c>/tree</c>, <c>/vault</c> (2026-09-22, as <c>/tree</c>),
    /// <c>/learn</c>, <c>/window</c>, <c>/cmdcopy</c> (2026-09-21), <c>/gituser</c> (2026-09-21), <c>/read</c> — the turn owns the transcript and the speaker —, <c>/draft</c> (2026-09-19: it would send a message the turn cannot take), <c>/loop</c> (2026-09-21, the same reason), <c>/botchat</c> (2026-09-24, the same again), <c>/plan</c> (2026-09-26: it sends a message too, and flips the tools the running turn was prepared with), the three prompt files) are refused; <c>/skills</c> is a pane (2026-09-16 as <c>/skills</c>, <c>/skill list</c> then the bare <c>/skill</c> on 2026-09-18, the plural again since 2026-09-19; <c>/skill</c> with a name was refused until later on 2026-09-18, when the name form went — an argument was <see cref="SlashCommand.Overloaded"/>, quick like an unknown command, until <c>/skills edit &lt;name&gt;</c> came on 2026-09-21: an editor launch, refused like <c>/profile edit</c>; since it went on 2026-09-23 <c>/skills</c> took none, an argument was <see cref="SlashCommand.Overloaded"/> again, and the bare word is the pane; <c>/skills</c> with an argument is refused since 2026-09-26 (<c>add</c> then, retired 2026-12-06; <c>new</c> and purge now) — each writes the roots a running <c>load_skill</c> reads). Pure.
    /// <para>Later on 2026-09-27 (the user's picks): "refused" became <see cref="MidTurnClass.Deferred"/> — the line runs when the
    /// reply ends instead of being dropped (so <c>/learn</c> reflects on the reply it waited for); <c>/window</c> and the bare
    /// <c>/cwd</c> are quick notices; <c>/tree</c> and <c>/vault</c> are panes (the info pane, never the transcript the turn
    /// owns); <c>/cmdcopy</c> and the three prompt files' words (<c>/profile persona</c> and its siblings, by the string form) are panes — they write another profile or a file the running
    /// turn's prompt was built from already, and ask their yes/no on the pane. <c>/keycopy</c> (2026-09-28) was one the same
    /// way, and <c>/srvcopy</c>, until all three became <c>/profile push|pull</c>'s sections on 2026-10-09: deferred with
    /// <c>/profile</c> since (a pull changes the loaded profile, which must wait for the reply). <c>/perfbar</c> (later on 2026-09-29) is quick: display only.</para>
    /// <para><c>/ha</c> (2026-09-30, the user's ask: it waited for the reply) is a <see cref="MidTurnClass.Pane"/> though it opens
    /// none: a quick act runs on the turn task, and a Home Assistant call — up to <c>Home Assistant timeout</c>, 10 s by
    /// default — would hold the streaming reply that long. On the watcher the reply streams on, its lines go through the flow
    /// sink, and the turn's end awaits the watcher's line before the idle line (<see cref="EndTurnAsync"/>), so none is lost;
    /// the keys wait only while the call runs. <c>HaSession</c> holds its own lock, as the completion's background read needs.</para>
    /// <para><c>/process</c> (2026-10-05) is a <see cref="MidTurnClass.Pane"/> bare (the list, read-only) and
    /// <see cref="MidTurnClass.Quick"/> with an id (the process window, its own thread, as <c>/log</c>'s).</para>
    /// </summary>
    public static MidTurnClass MidTurnPolicy(SlashCommand command, bool hasArgs) => command switch
    {
        SlashCommand.None => MidTurnClass.Message,
        SlashCommand.Help => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,   // /help <words> (2026-10-14): a message to the model, or the manual's block in the transcript the turn owns
        SlashCommand.Settings or SlashCommand.Memory
            or SlashCommand.Usage or SlashCommand.About or SlashCommand.MsgClear or SlashCommand.Mcp or SlashCommand.Tools
            or SlashCommand.Tree or SlashCommand.Vault or SlashCommand.Delete
            or SlashCommand.HomeAssistant or SlashCommand.Docker or SlashCommand.EventLog or SlashCommand.Net or SlashCommand.Services or SlashCommand.Tasks or SlashCommand.Ad or SlashCommand.KeyCheck or SlashCommand.YouTube or SlashCommand.Video or SlashCommand.Shopping => MidTurnClass.Pane,
        SlashCommand.Reasoning or SlashCommand.Queue or SlashCommand.Sampling => hasArgs ? MidTurnClass.Quick : MidTurnClass.Pane,
        SlashCommand.Session => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,
        SlashCommand.Rename => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,
        SlashCommand.Process => hasArgs ? MidTurnClass.Quick : MidTurnClass.Pane,
        SlashCommand.Downloads => hasArgs ? MidTurnClass.Quick : MidTurnClass.Pane,   // 2026-12-07: the pane over the reply; clear a line
        SlashCommand.Midi => hasArgs ? MidTurnClass.Quick : MidTurnClass.Pane,   // 2026-11-12: the fallback; the args overload reads the word
        SlashCommand.Update => hasArgs ? MidTurnClass.Quick : MidTurnClass.Pane,   // 2026-11-04, self-update: the offer over the reply; notes and cancel answer in lines, and rollback is the Pane above
        SlashCommand.Skills => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,
        // /commands (2026-10-30): the pane over the reply; new and save wait, so "the last message" is the one the reply answers and the editor opens at the idle line.
        SlashCommand.Commands => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,
        SlashCommand.Favorites => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Pane,   // 2026-11-29: the args overload reads the word (G27)
        SlashCommand.HuggingFace => MidTurnClass.Pane,   // 2026-12-05: /hf and /hf <search> both open the pane over the reply, as /youtube list's
        SlashCommand.Custom => MidTurnClass.Deferred,   // a custom command (2026-10-30) sends a message, as /help <words> does
        SlashCommand.Cwd => hasArgs ? MidTurnClass.Deferred : MidTurnClass.Quick,
        SlashCommand.Tts or SlashCommand.Voice or SlashCommand.Copy
            or SlashCommand.Explore or SlashCommand.Open or SlashCommand.Browser or SlashCommand.Prompts or SlashCommand.Terminal or SlashCommand.Code or SlashCommand.Shortcut or SlashCommand.Log or SlashCommand.Timer or SlashCommand.Expand or SlashCommand.Collapse or SlashCommand.Window
            or SlashCommand.Perf or SlashCommand.Toolbar or SlashCommand.Header or SlashCommand.Ask or SlashCommand.Mark or SlashCommand.Unknown or SlashCommand.Overloaded => MidTurnClass.Quick,   // /mark (2026-10-18): the rules' color, display only
        SlashCommand.Clear or SlashCommand.New or SlashCommand.Splash or SlashCommand.Rewind or SlashCommand.Undo or SlashCommand.Exit => MidTurnClass.Cancel,
        _ => MidTurnClass.Deferred,
    };

    /// <summary>
    /// <see cref="MidTurnPolicy(SlashCommand, bool)"/> with the argument read where the word decides the class
    /// (2026-09-27, the user's ask): <c>/comfy view</c> is <see cref="MidTurnClass.Quick"/> — the twin of the
    /// toolbar's 🎞️, which opens the viewer under a reply already; the window is its own thread and holds nothing
    /// the turn does. The bare <c>/comfy</c> (a spinner over the server check), <c>/comfy purge</c> (a confirmation,
    /// and it deletes what a running <c>generate_image</c> may be writing) and <c>/comfy edit</c> still wait. <c>/view</c> with a
    /// path and no <c>--chat</c> (later on 2026-09-27, when <c>/view</c> took to the viewer) is quick for the same reason;
    /// <c>/view --chat</c> draws in the transcript the turn owns, and the bare <c>/view</c> is refused as before. The bare
    /// <c>/sessions title</c> (2026-09-28, the rename box a double-click on the upper rule's session name opens) is a
    /// <see cref="MidTurnClass.Pane"/>: the store holds its own lock and the model's title never lands over a typed one;
    /// <c>/sessions title &lt;text&gt;</c> still waits. <c>/camera list</c> is a <see cref="MidTurnClass.Pane"/> since 2026-10-04 (its list
    /// moved to the info pane, the user's pick). <c>/camera live</c>, <c>watch</c>, <c>off</c>, <c>list</c> (until then) and <c>use</c>
    /// (2026-10-02, the user's ask: <c>/camera off</c> waited for the reply, and an ESC under <c>Queue cancel mode</c> <c>empty</c>
    /// dropped it) are <see cref="MidTurnClass.Quick"/>: the camera has its own thread and the viewer its own window, and none
    /// of them opens a pane or touches the line; a word <c>/camera</c> does not know is its error at once. The bare
    /// <c>/camera</c> (its pane would take the keys from the reply) and <c>/camera snap</c> (the photo goes on the idle line) still
    /// wait. <c>/view &lt;path&gt; --thumbs</c> (<c>/thumbs &lt;folder&gt;</c> until later on 2026-10-04) and <c>/comfy thumbs</c> (2026-10-04)
    /// are <see cref="MidTurnClass.Quick"/> as <c>/view</c> and <c>/comfy view</c> are: a window of its own; a bare <c>--thumbs</c>, or
    /// with <c>--chat</c> as well, is the usage error after the reply. Pure.
    /// The picture folders' purges (2026-10-18, the user's ask: <c>/camera purge</c>, <c>/screen purge</c>, <c>/splash purge</c>, <c>/pasted
    /// purge</c>) wait for the idle line, as <c>/comfy purge</c> does: a question, and a capture or a paste may be writing there.
    /// <c>/splash view|thumbs</c> and <c>/pasted view|thumbs</c> are quick (a window of their own), as is a word either does not know (its
    /// error at once, nothing cancelled); the bare <c>/splash</c> still stops the reply first. <c>/ha stills</c> (2026-10-27) is classed as
    /// <c>/pasted</c> is; every other <c>/ha</c> stays a pane on the watcher. <c>/usage sysprompt</c> (2026-11-23) waits for the reply, its
    /// <c>to=</c> too, so it writes what the next request sends; the bare <c>/usage</c> and its tabs stay panes.
    /// </summary>
    /// <remarks><c>/comfy offered</c> (2026-12-12) is a pane: the workflow manager over the reply.</remarks>
    public static MidTurnClass MidTurnPolicy(SlashCommand command, string args) => command switch
    {
        // A picture folder's browse (2026-12-19): the pane over the reply, ahead of each command's own arms, which would class the word as a window's.
        _ when BrowseFolderOf(command, args) is not null => MidTurnClass.Pane,
        // 2026-11-25 (the private-conversations plan): /private waits for the reply. Since 2026-11-30 (on|off, bare toggles, new gone) every form does,
        // so a toggle never cuts a reply short.
        SlashCommand.Private => MidTurnClass.Deferred,
        SlashCommand.Loop when LoopText.WordOf(args) is not null => MidTurnClass.Quick,   // 2026-12-18: taken ahead of the policy (TakeLoopWord); a loop still waits
        // Bare /compact auto lands on its row over the reply (2026-12-09, Item #22); its set and the compact wait, by the default arm.
        SlashCommand.Compact when CompactArgs.Parse(args) is CompactArgs.AutoLand => MidTurnClass.Pane,
        SlashCommand.Usage when UsageText.IsSysprompt(args) => MidTurnClass.Deferred,
        SlashCommand.Profile when IsPromptFileWord(args) => MidTurnClass.Pane,   // 2026-12-19: the prompt files' editors, /usage's until then; every other /profile waits
        // The bare /stt destination and /stt pttkey (2026-12-19): the first's picker over the reply; the second's when it ends, since a new key
        // reconnects voice, which the settings pane refuses under one. With a value both are quick, as the rest of /stt.
        SlashCommand.Voice when IsSttWordAlone(args, SttDestinationWord) => MidTurnClass.Pane,
        SlashCommand.Voice when IsSttWordAlone(args, SttPttKeyWord) => MidTurnClass.Deferred,
        // 2026-11-04, review P7-1: it hashes for seconds under a pane Esc can close, and a Quick command runs through Post, which isn't built to read a pane's keys.
        SlashCommand.Update when string.Equals(args.Trim(), Updates.UpdateText.RollbackWord, StringComparison.OrdinalIgnoreCase) => MidTurnClass.Pane,
        SlashCommand.Camera when Camera.CameraCommand.Parse(args).Verb == Camera.CameraVerb.Purge => MidTurnClass.Deferred,
        SlashCommand.Undo when UndoText.Parse(args) is { Purge: true } => MidTurnClass.Deferred,   // 2026-10-28: a purge waits for the reply, never stops it
        // A typo (2026-10-28, review P5-12): words /undo or /rewind can't read are their usage error after the reply, never a stopped reply.
        SlashCommand.Undo when UndoText.Parse(args) is null => MidTurnClass.Deferred,
        SlashCommand.Rewind when RewindText.ParseArgs(args) is null => MidTurnClass.Deferred,
        SlashCommand.Screen when NeonSidekick.Screen.ScreenText.IsPurgeWord(args) => MidTurnClass.Deferred,
        SlashCommand.Splash when args.Trim().Length > 0 => UI.SplashCommand.Parse(args) == UI.PictureFolderVerb.Purge ? MidTurnClass.Deferred : MidTurnClass.Quick,
        SlashCommand.Pasted => Images.PastedCommand.Parse(args) == UI.PictureFolderVerb.Purge ? MidTurnClass.Deferred : MidTurnClass.Quick,
        SlashCommand.Render => global::NeonSidekick.Render.RenderCommand.Parse(args) == UI.PictureFolderVerb.Purge ? MidTurnClass.Deferred : MidTurnClass.Quick,   // 2026-11-27, /pasted's
        SlashCommand.Downloads when UI.PictureFolderCommand.Parse(args) == UI.PictureFolderVerb.Purge => MidTurnClass.Deferred,   // 2026-12-31, /pasted's
        SlashCommand.HomeAssistant when HomeAssistant.HaStillsCommand.TryParse(args, out var stills) => stills == UI.PictureFolderVerb.Purge ? MidTurnClass.Deferred : MidTurnClass.Quick,
        SlashCommand.Camera when Camera.CameraCommand.Parse(args).Verb == Camera.CameraVerb.List => MidTurnClass.Pane,
        SlashCommand.Camera when Camera.CameraCommand.Parse(args).Verb is not (Camera.CameraVerb.Shutter or Camera.CameraVerb.Snap) => MidTurnClass.Quick,
        SlashCommand.Comfy when args.Trim().Length == 0 => MidTurnClass.Pane,   // 2026-10-18: the bare word is /tools comfy, a page over the reply as that is
        SlashCommand.Comfy when IsComfyOffered(args) => MidTurnClass.Pane,   // 2026-12-12: the workflow manager over the reply (the Web UI's list card)
        SlashCommand.Comfy when string.Equals(args.Trim(), Viewer.ViewerText.ViewWord, StringComparison.OrdinalIgnoreCase) => MidTurnClass.Quick,
        SlashCommand.Comfy when string.Equals(args.Trim(), Viewer.ThumbsText.ThumbsWord, StringComparison.OrdinalIgnoreCase) => MidTurnClass.Quick,
        // A video path (2026-11-12): a play can wait on a sink's earlier close, so it runs on the watcher as /video does, and so does one with a
        // flag (2026-11-13): its usage error goes through the flow sink at once, and a folder so named opens the viewer's window as the quick arm does.
        SlashCommand.View when ViewsVideo(args) => MidTurnClass.Pane,
        // No flag (2026-12-19): the picture pane over the reply, the bare word's too; a PDF's window at once as before.
        SlashCommand.View when ParseViewArgs(args) is { Chat: false, Thumbs: false, Window: false } view => PdfFile.IsPdfPath(view.Path) ? MidTurnClass.Quick : MidTurnClass.Pane,
        SlashCommand.View when ParseViewArgs(args) is { Chat: false, Path.Length: > 0 } => MidTurnClass.Quick,
        SlashCommand.Screen when NeonSidekick.Screen.ScreenText.IsFolderWord(args) => MidTurnClass.Quick,   // /screen view | thumbs (2026-10-09): a window of its own
        SlashCommand.Session when ParseSessionArgs(args).Kind is SessionActionKind.TitlePane or SessionActionKind.Here => MidTurnClass.Pane,   // here (2026-11-21): the bare pane filtered
        SlashCommand.HomeBar => HomeBarToggles(args) ? MidTurnClass.Quick : MidTurnClass.Pane,   // 2026-10-12: a toggle at once; the picker, a chip's pane or confirm on the watcher
        SlashCommand.Toolbar when ToolbarItems.IsEdit(args) => MidTurnClass.Pane,   // /toolbar edit (2026-10-12): the checklist on the watcher; a toggle stays quick
        SlashCommand.Perf when PerfBarMode.IsEdit(args) => MidTurnClass.Pane,       // /perfbar edit, the same
        SlashCommand.Browser when BrowserCommand.Waits(args) => MidTurnClass.Deferred,   // 2026-12-31: clear downloads and clear all delete files a turn may be reading
        SlashCommand.Browser when BrowserCommand.IsPane(args) => MidTurnClass.Pane,   // later on 2026-10-13: the saved links' pane, a question, a bare save
        SlashCommand.Prompts when PromptsCommand.IsPane(args) => MidTurnClass.Pane,   // 2026-10-13: the saved prompts' pane, list --clear's question
        // /favorites (2026-11-29, gap review G27): the pane, the list and the Categories page over the reply; a set's window at once; every
        // other form (an attach, a copy, a pin…) after the reply, so the line's paste and the request being built are the idle line's.
        SlashCommand.Favorites => Favorites.FavoritesCommand.Parse(args).Verb switch
        {
            // clear (2026-11-29): its yes/no over the reply, as the Categories page's Delete.
            Favorites.FavoritesVerb.Pane or Favorites.FavoritesVerb.List or Favorites.FavoritesVerb.Categories or Favorites.FavoritesVerb.Clear => MidTurnClass.Pane,
            Favorites.FavoritesVerb.View or Favorites.FavoritesVerb.Thumbs or Favorites.FavoritesVerb.Show => MidTurnClass.Quick,
            _ => MidTurnClass.Deferred,
        },
        // /commands (2026-10-31, review P3-11, P8-2): the bare word the pane; save at once on the turn task, so it saves the message the reply
        // answers, never one queued since (one typed during turn 1's opening calls, before the message lands, sees the one before); new
        // opens the editor after the reply.
        SlashCommand.Commands => CustomCommandsCommand.Parse(args).Verb switch
        {
            CustomCommandsVerb.Pane => MidTurnClass.Pane,
            CustomCommandsVerb.Save => MidTurnClass.Quick,
            _ => MidTurnClass.Deferred,
        },
        // /memory remember (2026-11-20, /remember folded in): the add at once, as /remember was; every other /memory stays a pane.
        SlashCommand.Memory when ParseMemoryArgs(args).Kind == MemoryActionKind.Remember => MidTurnClass.Quick,
        // /webui (later on 2026-10-15, the user's ask): the pane over the reply, its buttons acting at once; copy at once; on, off and reset still wait.
        SlashCommand.WebUi when args.Trim().Length == 0 => MidTurnClass.Pane,
        SlashCommand.WebUi when string.Equals(args.Trim(), "copy", StringComparison.OrdinalIgnoreCase) => MidTurnClass.Quick,
        SlashCommand.WebUi when WebUiBrowserArgs(args) is not null => MidTurnClass.Quick,   // later on 2026-10-15: /webui browser opens at once
        // /monitors (2026-10-23): the list at once; the pane and the changes on the watcher (the last screen's yes/no needs a pane). Bare use and
        // bare profile (2026-11-30, saved setups) only read, so at once too.
        SlashCommand.Monitor => Monitors.MonitorCommand.Parse(args) is { ReadsOnly: true } ? MidTurnClass.Quick : MidTurnClass.Pane,
        // /midi (2026-11-12, the MIDI plan): the pane and the learn over the reply; list, on, off, forget and a usage error at once (on and off
        // only flip the setting: the board opens and closes on its own thread, so a slow driver never holds the reply).
        SlashCommand.Midi => Midi.MidiCommand.Parse(args) is { Verb: Midi.MidiVerb.Pane or Midi.MidiVerb.Learn } ? MidTurnClass.Pane : MidTurnClass.Quick,
        // /settings export|import (2026-11-13): wait for the idle line (a spinner and a write); a bare import only lists, so it prints at once (the
        // review's #94). Every other /settings is the pane, as before.
        SlashCommand.Settings when SettingsTransferCommand.Parse(args) is { } transfer
            => transfer.Verb == SettingsTransferText.ImportWord && transfer.Path.Length == 0 ? MidTurnClass.Quick : MidTurnClass.Deferred,
        // /advisor list (2026-11-23, the user's ask): the Advisor list over the reply, as /settings is; every other /advisor waits.
        SlashCommand.Advisor when Advisors.AdvisorText.ParseSetup(args, null) is { Kind: Advisors.AdvisorSetupKind.List } => MidTurnClass.Pane,
        // /shell (2026-12-01, the user's picks): the landings and the forms that ask (yolo, police off) on the watcher over the reply; policy and
        // police set at once and reach the next command; a usage error at once; the reports, the purge and isolation on|off after the reply
        // (a banner block can't land inside a streaming reply, and a running isolated command keeps its grants). isolation network <word>
        // (2026-12-09, Item #1) waits as isolation on|off does, by the default arm; its bare form lands as the others.
        SlashCommand.Shell => ShellCommand.Parse(args) switch
        {
            { Verb: ShellVerb.Tab or ShellVerb.PolicyLand or ShellVerb.PoliceLand or ShellVerb.IsolationLand or ShellVerb.IsolationNetworkLand or ShellVerb.IsolationHostsLand or ShellVerb.ReadFoldersLand } => MidTurnClass.Pane,
            { Verb: ShellVerb.PolicySet or ShellVerb.PoliceSet, Asks: true } => MidTurnClass.Pane,
            { Verb: ShellVerb.PolicySet or ShellVerb.PoliceSet or ShellVerb.PoliceJurisdictionSet or ShellVerb.Usage } => MidTurnClass.Quick,
            // doctor --try (2026-12-04) waits too: its /cmd belongs at the idle line, where the deferred line runs with ReplyRun.Idle.
            _ => MidTurnClass.Deferred,
        },
        SlashCommand.Sampling when SamplingRowOf(args) is not null => MidTurnClass.Pane,   // 🌱's double-click (2026-12-30): the pane, on the seed's row
        // /window reset waits for the reply to end (2026-12-20: a tool may be using the Browser window); size, bare and a bad word answer at once.
        SlashCommand.Window => IsWindowReset(args) ? MidTurnClass.Deferred : MidTurnClass.Quick,
        _ => MidTurnPolicy(command, args.Length > 0),
    };

    /// <summary>
    /// <see cref="MidTurnPolicy(SlashCommand, string)"/> under the embedded model's load (2026-10-01, the review's finding):
    /// <c>/sampling</c>, with a word or without, waits for the load's end. It edits the connected model's entry, and under the
    /// load the endpoint is the one being swapped out, or none: a <c>/sampling temperature 0.2</c> run at once was saved to the
    /// old server's model. <c>/reasoning</c> runs at once as under a reply: the level is the profile's, not the model's, and the
    /// reconnect it owes follows a load that ended loaded (no relaunch: the level is no part of <c>LlamaLaunch</c>) and is
    /// dropped after a cancel (<see cref="ApplyDeferredAsync"/>). Pure.
    /// </summary>
    public static MidTurnClass MidTurnPolicyUnderLoad(SlashCommand command, string args) => command switch
    {
        SlashCommand.Sampling => MidTurnClass.Deferred,
        // No message is in flight under the load (2026-10-31, review P8-2): a save waits for it, to save the last one sent.
        SlashCommand.Commands when CustomCommandsCommand.Parse(args).Verb == CustomCommandsVerb.Save => MidTurnClass.Deferred,
        _ => MidTurnPolicy(command, args),
    };

    /// <summary>The first word of a typed line, for the notices that name a command.</summary>
    private static string CommandWord(string text) => SlashCommands.FirstWord(text);   // the one word cut (2026-10-31, review P1-12)

    /// <summary>
    /// The watcher's line hook (<see cref="KeySource.WatchAsync(CancellationTokenSource, CancellationToken, Func{ConsoleKeyInfo, bool}?, CancellationTokenSource?, Func{KeySource.WatchedLine, Task{bool}}?, Func{bool}?, Func{InputEvent, bool}?, Func{ConsoleKeyInfo, bool}?, Func{InputEvent.Click, string?}?, InputLine.Editor?)"/>),
    /// on the watcher task. True when the line was taken (a pane ran, an act was posted, a refusal
    /// was posted, a message was queued unless <c>Queue mode</c> is <c>disabled</c> — a line holding a paste is always one, its
    /// <c>Text</c> null — or left for the idle line, <see cref="_pendingLines"/>); false leaves it where it was —
    /// on the live row (2026-09-25: the typo intercept's replacement is there instead), or type-ahead for a clicked word.
    /// Since the row became the idle line's editor under a reply (2026-09-25) a message with the queue off and
    /// <c>/clear</c> / <c>/new</c> / <c>/exit</c> (after cancelling the turn) wait in <see cref="_pendingLines"/>, which the
    /// idle loop sends first; they were type-ahead before.
    /// </summary>
    private async Task<bool> OnMidTurnLineAsync(KeySource.WatchedLine line, CancellationTokenSource turnCts, CancellationToken paneToken)
    {
        if (TakeLoopWord(line))
        {
            return true;   // /loop end and /loop kill (2026-12-18): done here and now, whatever the policy, the queue or the load
        }

        if (PromptsCommand.SavesPaste(line.Line) && line.Line is { } pasted)
        {
            // /prompts save with a pasted block (2026-10-13, the user's pick): the one line holding a paste read as the command it reads as,
            // saved on the turn task as a quick save is, never queued or sent; its pictures are left out, as any command's are.
            var (_, pastedArgs) = ParseLine(pasted.Text);
            if (pasted.Images.Count > 0)
            {
                Post(() => _transcript.Notice(ImagesIgnoredNotice(pasted.Images)));
            }

            Post(() => HandlePromptsAsync(pastedArgs, _flow, paneToken));
            return true;
        }

        if (line.Text is not { } text)
        {
            // A paste in the line: never a command (the README's rule); queued like a message
            // under the switch, left for the idle line without it.
            return QueueLine(line);
        }

        var (command, args) = ParseWithCustom(text);
        if (line.Chord && _botChatRunning && command == SlashCommand.BotChat && BotChat.ParseResume(args).Resume)
        {
            // Ctrl+Alt+B under a running /botchat (2026-10-11, the user's pick): the chat ends in one press, not up the ESC
            // ladder. The chord alone: a typed /botchat --resume still waits for the chat's end, as every /botchat does.
            RequestBotEnd();
            return true;
        }

        // A line typed on the live row, which empties itself once the hook takes it (KeySource.FeedAsync); a chord carries a line too but
        // is never emptied, and a clicked word has none. /prompts puts a prompt on that row, so it must know (2026-10-13).
        bool typed = !line.Chord && line.Line is not null;
        if (command == SlashCommand.Prompts && PromptsCommand.Sends(args))
        {
            // /prompts <n> (2026-10-13): on the watcher, ahead of the policy and the load; since 2026-10-16 (the user's ask) the prompt is
            // queued as a typed line would be, where it filled the draft before the row would empty.
            return SendFromNumberMidTurn(args);
        }

        bool load = LoadRunning;
        bool swapping = _benchBatch && Volatile.Read(ref _benchLevel) is null;   // /bench missing between two runs (2026-12-28): a load too
        var policy = load || swapping ? MidTurnPolicyUnderLoad(command, args) : MidTurnPolicy(command, args);
        if (policy != MidTurnClass.Message)
        {
            DiagnosticLog.Debug(AppCategory, MidTurnCommandLogLine(CommandWord(text), policy));
        }

        switch (policy)
        {
            case MidTurnClass.Message:
                // The typo intercept at the Enter (2026-09-25; the idle read's alone before, a queued line meeting it when
                // replayed): a replacement is the row's draft again, the line never sent.
                if (line.Line is not null && await TypoInterceptAsync(text, paneToken).ConfigureAwait(false) is { } replacement)
                {
                    _input.Chat.Load(replacement);
                    return false;
                }

                return QueueLine(line);
            case MidTurnClass.Cancel:
                // The queue goes with the conversation whatever Queue cancel mode says (2026-09-18):
                // the line waits for the idle loop, which sends it before the queue, so under drain
                // a queued message would otherwise reach the conversation about to be forgotten.
                // Where the conversation is forgotten the page's waiting messages go here too (2026-12-28, the last-10 review's #43): left for the
                // command's own drop, the newer ones came back to the page after the older, above them. /splash, /undo and /exit forget none. /rewind's
                // list may be left with Esc, and a private conversation asks first and hands nothing on: what waits there stays until it is really
                // forgotten (RewindTo and EndPrivateAsync drop it), and none of it runs before the line pended here.
                bool clears = command is SlashCommand.Clear or SlashCommand.New;
                bool asks = command is SlashCommand.Rewind || (clears && _private.IsPrivate);
                int waiting = asks ? DropSentQueueLines()
                    : clears ? DropWaiting(web: true, giveBack: true, sent: true)
                    : _queue.Clear() + DropSentQueueLines();   // a line a queue send left too (2026-12-14)
                if (waiting is > 0 and var dropped)
                {
                    Post(() => _transcript.Notice(QueueDroppedNotice(dropped)));
                }

                bool pended = line.Line is { } cancelLine && Pend(cancelLine);
                VoiceSession.SafeCancel(turnCts);
                return pended;
            case MidTurnClass.Deferred:
                // Runs when the reply ends (later on 2026-09-27; dropped before): queued as a message is, so it keeps its place
                // behind lines typed before it; pending under /botchat, whose queue is read as the user's interjections.
                // A line with no live row behind it is left where it was, as QueueLine leaves a message (2026-09-28, code
                // review: the notice promised a run and nothing held the line). A clicked word has no live row: the toolbar's
                // 🪪 /profile (later on 2026-09-29) under a reply is nothing, as a click gets no refusal notice; every watch in
                // the app hands the editor in.
                if (line.Line is not { } deferred)
                {
                    return false;
                }

                Post(() => _transcript.Notice(MidTurnDeferredNotice(CommandWord(text), load)));
                if (_botChatRunning || !QueueLine(line))
                {
                    Pend(deferred);
                }

                return true;
            case MidTurnClass.Quick:
                // A window chord pressed again closes its window (later on 2026-10-02, CloseByChord), asked as the act runs; a window
                // item's double-click on the toolbar the same (2026-10-03) — a clicked word is the one line with no live row behind it.
                bool closes = line.Chord || (line.Line is null && TogglesWindow(text));
                Post(() => closes && CloseByChord(command, args) ? Task.CompletedTask : ByChord(line.Chord, () => HandleQuickAsync(command, args, text, paneToken)));   // a chord's window opens behind the terminal's focus (2026-10-13)
                return true;
            default:
                var (chord, taken) = await PanePhaseAsync(command, args, typed, paneToken).ConfigureAwait(false);
                if (chord is not null)
                {
                    // A chord pressed in the pane that names no pane (2026-10-01): offered as the live row's chord is.
                    await OnMidTurnLineAsync(KeySource.ChordLine(chord), turnCts, paneToken).ConfigureAwait(false);
                }

                return taken;
        }
    }

    /// <summary>
    /// A pane under a reply and what it leaves behind: <c>Chord</c> one pressed in it that names no pane, <c>Taken</c> whether a <paramref name="typed"/>
    /// line is done with. One body since 2026-12-19: <c>/webui</c>'s pane coming back had no hand-overs, so a prompt picked on a pane switched to from it
    /// was held until another pane closed.
    /// </summary>
    private async Task<(string? Chord, bool Taken)> PanePhaseAsync(SlashCommand command, string args, bool typed, CancellationToken paneToken)
    {
        string? chord;
        _promptPick = null;
        _promptsRowIsCommand = typed;
        try
        {
            chord = await RunPaneAsync(command, args, paneToken).ConfigureAwait(false);
        }
        finally
        {
            _promptsRowIsCommand = false;
        }

        // A prompt picked on /prompts' pane (2026-10-13), reached by its own line or by a switch from another pane: queued now
        // (2026-10-16, the user's ask), or with to draft on the draft, the hook answering "kept" for a typed line so the live row
        // does not empty itself over it.
        bool taken = TakePromptPick(typed);
        // An event's ask on /eventlog's pane (2026-10-15): the draft after the pane phase, as a prompt's.
        taken = TakeEventLogDraft(typed) && taken;
        // A repo's ask on /hf's pane (2026-12-05): the same.
        taken = TakeHfDraft(typed) && taken;
        // An admin pane's ask (2026-10-15, the admin-tools plan): the same.
        taken = TakeAdminDraft(typed) && taken;
        // A use on /commands' pane (2026-10-30), a skill's improve (2027-01-01): on the draft, the same.
        taken = TakePaneDraft(typed) && taken;
        return (chord, taken);
    }

    /// <summary>
    /// A message typed under the reply (2026-09-18), on the watcher task: under <c>Queue mode</c> <c>automatic</c>
    /// it goes into the queue and the idle loop sends it once the reply ends, under <c>manual</c> (2026-10-09) into the queue
    /// to wait for the <c>/queue</c> send; under <c>disabled</c> (the switch <c>Queue messages</c> off until then) it waits in
    /// <see cref="_pendingLines"/> (2026-09-25: it was type-ahead until the live row) and is sent as the reply ends
    /// all the same, only never shown as queued. The setting is read here, at each Enter. Under <c>/botchat</c>
    /// (2026-09-24) a line is always queued whatever the mode says: the chat takes it between two
    /// replies as the user's interjection. A blank line, or one with no live row behind it, stays where it was.
    /// </summary>
    private bool QueueLine(KeySource.WatchedLine line) => line.Line is { } submitted && QueueLine(submitted);

    /// <summary>
    /// <see cref="QueueLine(KeySource.WatchedLine)"/> for a line with no watched events behind it (2026-10-16: a saved prompt sent under a
    /// reply, <see cref="SendPrompt"/>): queued, pending or an interjection by the same rules; false for a blank line.
    /// </summary>
    private bool QueueLine(SubmittedLine submitted)
    {
        string label = submitted.Label.Trim();
        if (label.Length == 0)
        {
            return false;
        }

        if (QueueModeNow() == Queueing.Disabled && !_botChatRunning)
        {
            return Pend(submitted);
        }

        _queue.Enqueue(new QueuedMessage(label, submitted));
        if (_botChatRunning)
        {
            // /botchat's speech wait takes the line at once (later on 2026-09-24): its select wakes on the act signal.
            Volatile.Read(ref _actSignal).TrySetResult();
        }

        return true;
    }

    /// <summary>
    /// The lines left for the idle line (2026-09-25): a message under <c>Queue mode</c> <c>disabled</c>, a command that cancels the
    /// reply (<c>/clear</c>, <c>/new</c>, <c>/exit</c>…), or a line sent under a spinner that takes no command. Filled on the
    /// watcher task, emptied by the idle loop ahead of every other line, oldest first.
    /// </summary>
    private readonly ConcurrentQueue<SubmittedLine> _pendingLines = new();

    /// <summary>The line hook of a watch that takes no command (a spinner's, a listen's): every line waits for the idle line (2026-09-25).</summary>
    /// <remarks><c>/loop end</c> and <c>/loop kill</c> first (2026-12-18): a message loop's wait and an audit's are such watches.</remarks>
    private Task<bool> PendLineAsync(KeySource.WatchedLine line) => Task.FromResult(TakeLoopWord(line) || (line.Line is { } submitted && Pend(submitted)));

    /// <summary>
    /// The pane phase of a mid-turn pane command, on the watcher task; its acts are posted. Then
    /// what a double-click off the pane named (later on 2026-09-21, as <c>HandleAsync</c> at idle):
    /// the pane's own word ends there; another <see cref="MidTurnClass.Pane"/> command's opens that
    /// pane; a word refused under the reply (<c>/model</c>, <c>/cwd browse</c>) is the close alone —
    /// a click deserves no refusal notice. A command chord pressed in the pane (2026-10-01, the user's ask) closes it the
    /// same way, and one that is no pane's comes back to the caller, which offers it as the chord on the live row is
    /// (<see cref="OnMidTurnLineAsync"/>): <c>/clear</c> cancels the reply and waits, <c>/profile</c> is deferred.
    /// </summary>
    private async Task<string?> RunPaneAsync(SlashCommand command, string args, CancellationToken cancellationToken)
    {
        while (true)
        {
            await RunPaneOnceAsync(command, args, cancellationToken).ConfigureAwait(false);
            var (next, chord) = TakeOffPane();
            if (next is null)
            {
                return null;
            }

            var (nextCommand, nextArgs) = ParseLine(next);
            if (SamePaneLine(nextCommand, nextArgs, command, args))
            {
                return null;   // the pane's own word (the words too since 2026-10-03: /tools web off the Tools pane is another page; a row's landing since 2026-12-01)
            }

            if (MidTurnPolicy(nextCommand, nextArgs) != MidTurnClass.Pane)
            {
                return chord ? next : null;
            }

            command = nextCommand;
            args = nextArgs;
        }
    }

    private async Task RunPaneOnceAsync(SlashCommand command, string args, CancellationToken cancellationToken)
    {
        if (BrowseFolderOf(command, args) is { } pictures)
        {
            // A picture folder's browse (2026-12-19), ahead of the cases below: /comfy's, /camera's and /ha's never read the word.
            await BrowseFolderAsync(command, pictures, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
            return;
        }

        switch (command)
        {
            case SlashCommand.Help:
                await _info.ShowAsync(InfoPane.Title, HelpTabs(), 0, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Profile:
                // /profile persona|operata|vocalia alone reach here (2026-12-19, /usage's until then; MidTurnPolicy's string form): a file the running
                // turn's prompt was read from already; the yes/no is a pane and every line goes through the flow sink.
                await HandlePromptFilesAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Voice:
                // The bare /stt destination alone reaches here (2026-12-19): its picker over the reply, read at each listen, so nothing reconnects.
                {
                    var reply = Reply;
                    HandOver(reply, await PickSttSettingAsync(SettingsField.SttDestination, reply, cancellationToken).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Usage when UsageTab(args) is { } usageTab:
                await ShowUsagePaneAsync(usageTab, Reply, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Usage:
                _flow.Error(UsageText.UsageError);
                break;
            case SlashCommand.KeyCheck:
                // /keycheck (2026-10-04): its pane over the reply, as /usage's; an error through the flow sink.
                await ShowKeyCheckAsync(_flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Update:
                // The bare /update and /update rollback (2026-11-04, self-update, review P11-16): the offer, or the wait under a pane Esc can close, over the reply; their answers through the flow sink.
                await UpdateCommandAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Process:
                // The bare /process (2026-10-05): its list over the reply; none yet is a line through the flow sink.
                await ListProcessesAsync(_flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Downloads:
                // The bare /downloads (2026-12-07): its live list over the reply.
                await ShowDownloadsAsync("", _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Camera:
                // /camera list (2026-10-04, the user's pick): its pane over the reply; the policy sends no other camera word here.
                await ListCamerasAsync(_flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.About:
                await _info.ShowAsync(AboutText.Label, AboutTabs(), 0, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Skills:
                // A bare /skills: the list shows; a scope pick is refused under the reply (a move could race load_skill).
                // One opened after the reply ended under the pane can close on improve (2027-01-01).
                PaneDraft(await _skillsMenu.ShowAsync(cancellationToken, Reply).ConfigureAwait(false), onWatcher: true);
                break;
            case SlashCommand.Comfy when IsComfyOffered(args):
                // /comfy offered (2026-12-12, the user's ask): the workflow manager over the reply; before the bare word's case, which never reads
                // the arguments. From the Web UI or without the pane, the list as before.
                if (FromWebNow || !_pane.Enabled)
                {
                    await ListComfyOfferedAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    var reply = Reply;
                    HandOver(reply, await _toolsMenu.OpenAsync(SettingsField.ComfyWorkflowsOffered, cancellationToken, reply).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Comfy when ToolsText.SwitchField(ToolbarItems.Comfy) is { } comfyField:
                // The bare /comfy (2026-10-18, the user's ask): /tools comfy's page, as below.
                {
                    var reply = Reply;
                    HandOver(reply, await LandAsync(comfyField, cancellationToken, reply).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Compact:
                // Bare /compact auto (2026-12-09, Item #22): its row over the reply, the changes handed over as a landing's; the policy sends no other form here.
                {
                    var reply = Reply;
                    HandOver(reply, await LandAsync(SettingsField.LlmAutoCompactPercent, cancellationToken, reply).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Shell:
                // /shell's landings and its asking forms (2026-12-01): the pane over the reply, its changes handed over as /tools <group>'s.
                {
                    var reply = Reply;
                    HandOver(reply, await HandleShellAsync(args, _flow, reply, cancellationToken).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Tools when args.Trim().Length > 0:
                // /tools <group> (2026-10-03, the toolbar's tool switches): lands on the switch's row (2026-12-01), which /tools edits under a
                // reply already; a flip is read at the next turn. A word that is no group is its error through the flow sink.
                if (ToolsText.SwitchFieldHere(args) is { } field)
                {
                    // The reply handed in (2026-11-22): an advisor's Switch to profile is refused under it, and one made after it ended is
                    // handed over as the bare /tools' changes are.
                    var reply = Reply;
                    HandOver(reply, await LandAsync(field, cancellationToken, reply).ConfigureAwait(false));
                }
                else
                {
                    _flow.Error(ToolsText.SwitchUsageError);
                }

                break;
            case SlashCommand.Tools:
                // /tools (2026-09-19): a flip saves and is read at the next turn; the settings rows edit as on /settings mid-turn (a
                // reconnect row is refused there, so nothing comes back to apply; the Anthropic API's were on /tools 2026-09-29 to 2026-10-03).
                {
                    var reply = Reply;
                    HandOver(reply, await _toolsMenu.ShowAsync(cancellationToken, reply).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Sampling:
                // /sampling (2026-09-28): an edit saves and is read at the next turn; nothing reconnects.
                await _samplingMenu.ShowAsync(SamplingRowOf(args), cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Mcp:
                // /mcp (2026-09-20): a tool flip saves for the next turn and the edit rows open the files; a server flip, a retry, a reload and the master switch are refused under the reply.
                {
                    var reply = Reply;
                    HandOver(reply, await _mcpMenu.ShowAsync(cancellationToken, reply).ConfigureAwait(false));
                }

                break;
            case SlashCommand.Settings:
                // The rows that would reconnect, switch the profile, move the sandbox or reshape
                // the history are refused while the reply runs. Since 2026-10-12 (the user's ask) a reply that
                // ends under the pane opens them, and their changes are carried out at its close (HandOver).
                {
                    var reply = Reply;
                    var bar = SettingsBarOf(args);   // a bar's open space (2026-12-18), as at the idle line
                    var row = SettingsRowOf(args);   // 💤's double-click (2026-12-31)
                    var changes = await _menu.ShowAsync(cancellationToken, reply, open: bar, words: bar is null && row is null ? args : null, at: row).ConfigureAwait(false);
                    HandOver(reply, changes, reply.Running ? null : _menu.TakePendingEmbeddedModel());
                }

                break;
            case SlashCommand.Advisor:
                // /advisor list alone reaches here (2026-11-23, MidTurnPolicy's string form): the Advisor list over the reply, one Esc
                // closing it, its changes handed over as /settings' are (Switch to profile is refused while the reply runs).
                {
                    var reply = Reply;
                    var changes = await _menu.ShowAsync(cancellationToken, reply, open: SettingsField.AdvisorList, only: true).ConfigureAwait(false);
                    HandOver(reply, changes, reply.Running ? null : _menu.TakePendingEmbeddedModel());
                }

                break;
            case SlashCommand.Memory:
                // /memory (2026-09-22): the list pane, or forget's confirmation — the panes /forget opened
                // (and copy's, /memcopy's fold, until 2026-10-13: /profile push|pull memory since), so both are panes under a reply;
                // edit (2026-09-23) opens the editor and a notice, safe under a reply too.
                await HandleMemoryAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Queue:
                // Under Queue mode manual (2026-10-09, the user's ask) the send is offered over the reply too: the message it takes
                // waits for the idle line, which sends it first once the reply ends.
                if (await _queueMenu.ShowAsync(cancellationToken, () => SendOffered(underReply: true)).ConfigureAwait(false) is { } send)
                {
                    PendFromQueue(send);
                }

                break;
            case SlashCommand.Rename:
            case SlashCommand.Session when ParseSessionArgs(args).Kind == SessionActionKind.TitlePane:
                // The rename box (2026-09-28): the upper rule's session name double-clicked, or the bare /sessions title typed
                // (the bare /rename and its chord since 2026-10-05, Ctrl+N since 2026-10-18; /rename with a name waits, as /sessions title's does).
                await RenameSessionAsync(cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Session:
                // The /usage pane on its Sessions tab (2026-12-04; the picker alone until then): every pick is refused while the reply runs, and
                // once it ends a restore runs as a typed /sessions <id>, queued to the turn's end.
                await ShowUsagePaneAsync(UsageText.SessionsTabIndex, Reply, cancellationToken, ParseSessionArgs(args).Kind == SessionActionKind.Here).ConfigureAwait(false);
                break;
            case SlashCommand.MsgClear:
                // /clear history (2026-09-25): the confirmation is a pane; the wipe is posted to the turn task.
                await MsgClearAsync(cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Tree:
                // /tree and /vault under a reply (later on 2026-09-27; the panes since 2026-12-05): over the reply, an open the shell's, nothing the
                // turn holds; the text walk on the info pane where there is no pane or the line came from the page.
                await HandleTreeAsync(args, _flow, underReply: true, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Vault:
                await HandleVaultAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Delete:
                // /delete under a reply (2026-12-05): the question on the pane over the reply, its lines through the flow.
                await HandleDeleteAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Reasoning:
                if (await _menu.PickReasoningAsync("", _effective().LlmReasoning, cancellationToken).ConfigureAwait(false))
                {
                    Post(() => Defer(SettingsChanges.Llm, AppliesNotice));
                }

                break;
            case SlashCommand.HomeAssistant:
                // /ha (2026-09-30): the call on the watcher, the reply streaming on; its lines through the flow sink.
                await HandleHomeAssistantMidTurnAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.HomeBar:
                // /homebar edit, a chip's pane or its confirm (2026-10-12): on the watcher, the reply streaming on.
                await HandleHomeBarAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Toolbar:
                // /toolbar edit (2026-10-12, the user's ask): the Toolbar row's checklist on the watcher, the reply streaming on.
                await _menu.EditToolbarAsync(own: true, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Perf:
                // /perfbar edit (2026-10-12, the user's ask): the Performance bar row's checklist, the same way.
                await _menu.EditPerformanceBarAsync(own: true, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.YouTube:
                // /youtube (2026-10-05): /ha's way — a search (and its picker) or the wait for the player on the watcher, the
                // reply streaming on, the lines through the flow sink; the turn's end dropping it as it drops a pane.
                try
                {
                    await HandleYouTubeAsync(args, _flow, spinner: false, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    DiagnosticLog.Debug("YouTube", "/youtube under the reply was canceled as the reply ended.");
                }

                break;
            case SlashCommand.Video:
            case SlashCommand.View when ViewsVideo(args):
                // /video and /view <video> (2026-11-12): /youtube's way, the wait on the watcher and the lines through the flow sink.
                try
                {
                    await (command == SlashCommand.Video ? HandleVideoAsync(args, _flow, spinner: false, cancellationToken) : HandleViewVideoAsync(args, _flow, spinner: false, line => ViewMidTurnAsync(line, cancellationToken), cancellationToken)).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    DiagnosticLog.Debug("Video", "/video under the reply was canceled as the reply ended.");
                }

                break;
            case SlashCommand.View:
                // /view without a flag (2026-12-19): the picture pane on the watcher, the reply streaming on; a pick needing the idle line waits for it.
                await ViewMidTurnAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Shopping:
                // /shopping (2026-10-11): /youtube's way — the verb on the watcher, the reply streaming on; the bare word prints the list.
                await HandleShoppingAsync(args, _flow, spinner: false, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Browser:
                // /browser links, links --clear and a bare save (later on 2026-10-13): the saved links' pane, a question, or the
                // window's answer waited on, on the watcher with the reply streaming on (BrowserCommand.IsPane).
                await HandleBrowserAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Commands:
                // The bare /commands (2026-10-30): the pane over the reply; a use is kept (_paneDraft) for the hook after this phase.
                await HandleCommandsAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Favorites:
                // /favorites (2026-11-29): the pane, the list or the Categories page on the watcher; a pick needing the idle line waits for it.
                await HandleFavoritesAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Prompts:
                // /prompts and list --clear (2026-10-13): the pane or the question on the watcher; a pick is only kept (_promptPick), the
                // hook queueing it after this phase (2026-10-16; to draft puts it on the draft there; OnMidTurnLineAsync), and no draft
                // editor runs here.
                await HandlePromptsAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Docker:
                // /docker (2026-10-02, /ha's way): the engine call on the watcher, the reply streaming on; the bare word lists rather than opening the pane.
                await HandleDockerMidTurnAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.EventLog:
                // /eventlog (2026-10-15): the pane on the watcher, the reply streaming on, its reads as at the idle line; an ask is kept for after.
                await HandleEventLogAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.HuggingFace:
                // /hf (2026-12-05): the pane on the watcher, the reply streaming on; an ask is kept for after, as /eventlog's.
                await HandleHuggingFaceAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Net:
                // The admin families' commands (2026-10-15): their panes on the watcher, the reply streaming on; an ask kept for after.
                await HandleNetAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Services:
                await HandleServicesAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Tasks:
                await HandleTasksAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Ad:
                await HandleAdAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Monitor:
                // /monitors (2026-10-23): the pane or a change on the watcher, the reply streaming on.
                await HandleMonitorAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Midi:
                // /midi and /midi learn (2026-11-12): the pane on the watcher, the reply streaming on.
                await HandleMidiAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.WebUi:
                // /webui (later on 2026-10-15): the pane on the watcher, its lines through the flow sink. The reply's end during Serve's ask
                // (2026-11-01, the review's P5-1) is /youtube's: a Debug line, no error.
                try
                {
                    await ShowWebUiMidTurnAsync(_flow, cancellationToken).ConfigureAwait(false);
                    WebUiPaneAfterAsk();
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    DiagnosticLog.Debug(WebUiCategory, "/webui under the reply was canceled as the reply ended.");
                }

                break;
        }
    }

    /// <summary>
    /// <c>/view</c> on the watcher (2026-12-19): the picture pane without a flag, else the window's form (a folder named like a video comes here with its
    /// flags, 2026-11-13).
    /// </summary>
    private async Task ViewMidTurnAsync(string args, CancellationToken cancellationToken)
    {
        var (path, chat, thumbs, window) = ParseViewArgs(args);
        if (!chat && !thumbs && !window && _pane.Enabled)
        {
            await ViewInPaneAsync(path, _flow, onWatcher: true, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            ViewInWindow(args);
        }
    }

    /// <summary>
    /// <c>/view &lt;path&gt; --window</c> under a reply: the viewer's window, or with <c>--thumbs</c> the thumbnail browser's, never the transcript
    /// the turn owns (the quick arm's act). Two flags, or no path, are the usage error, as at the idle line.
    /// </summary>
    private void ViewInWindow(string args)
    {
        var (path, _, thumbs, window) = ParseViewArgs(args);
        if (path.Length == 0 || (thumbs && window))
        {
            _flow.Error(ViewUsageError);
        }
        else if (window && PdfFile.IsPdfPath(path))
        {
            _flow.Error(ViewPdfFlagsError);
        }
        else if (thumbs)
        {
            OpenThumbsAt(path);
        }
        else
        {
            OpenInViewer(path);
        }
    }

    /// <summary>A quick command's act, on the turn task: the handler the idle line runs, with a reconnect deferred where one would follow.</summary>
    private async Task HandleQuickAsync(SlashCommand command, string args, string text, CancellationToken cancellationToken)
    {
        switch (command)
        {
            case SlashCommand.Tts or SlashCommand.Voice:
                await HandleSwitchAsync(command, args, midTurn: true, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Reasoning:
                if (await _menu.PickReasoningAsync(args, _effective().LlmReasoning, cancellationToken).ConfigureAwait(false))
                {
                    Defer(SettingsChanges.Llm, AppliesNotice);
                }

                break;
            case SlashCommand.Queue:
                HandleQueueArgs(args, underReply: true);
                break;
            case SlashCommand.Commands:
                // /commands save under a reply (2026-10-31, review P8-2): on the turn task, so the history read is the turn's own.
                await HandleCommandsAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Monitor:
                // /monitors list (2026-10-23), bare use and bare profile (2026-11-30): the reads on the board's worker, the lines through the flow sink.
                await HandleMonitorAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Settings:
                // A bare /settings import (2026-11-13, the review's #94): Downloads read on the pool, the list through the flow sink.
                await ListSettingsZipsAsync(_flow).ConfigureAwait(false);
                break;
            case SlashCommand.Midi:
                // /midi list|on|off|forget (2026-11-12): a file read or a setting flipped, the lines through the flow sink.
                await HandleMidiAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Perf:
                HandlePerf(args);
                break;
            case SlashCommand.Shell:
                // /shell policy off|ask and police on (2026-12-01): saved at once on the turn task, read by the next command; a usage error the same.
                await HandleShellAsync(args, _flow, Reply, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.HomeBar:
                HandleHomeBarToggle(args);
                break;
            case SlashCommand.Toolbar:
                HandleToolbar(args);
                break;
            case SlashCommand.Header:
                HandleHeader(args);
                break;
            case SlashCommand.Ask:
                // 2026-11-29: its notice says when each takes hold under a reply, so the mid-turn call says so, as /mark's does.
                HandleAsk(args, midTurn: true);
                break;
            case SlashCommand.Mark:
                HandleMark(args, midTurn: true);
                break;
            case SlashCommand.Sampling:
                // /sampling <field> <value> (2026-09-28): the connected model's entry, read at the next turn; a field alone says its value.
                _samplingMenu.Quick(args);
                break;
            case SlashCommand.Expand or SlashCommand.Collapse:
                // The tool runs and code blocks above the reply fold or unfold as it streams (2026-09-22).
                SetFolds(command == SlashCommand.Expand);
                break;
            case SlashCommand.Copy:
                HandleCopy(args);
                break;
            case SlashCommand.Memory when ParseMemoryArgs(args) is { Kind: MemoryActionKind.Remember } add:
                Remember(_transcript, add.Text, add.Here);   // only /memory remember is quick (MidTurnPolicy); any other /memory reaching here does nothing (review #5)
                break;
            case SlashCommand.Explore:
                HandleExplore(args);
                break;
            case SlashCommand.Open:
                HandleOpen(args);
                break;
            case SlashCommand.Browser:
                // /browser (2026-10-13): the Browser window is its own thread, as the log window's; an open, a save of an address, an
                // unsave and the history's clear return at once. The pane, the questions and a bare save are panes (later on 2026-10-13).
                await HandleBrowserAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Favorites:
                // /favorites view, thumbs and show (2026-11-29): a window of their own, at once.
                await HandleFavoritesAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Prompts:
                // /prompts save, remove and list (2026-10-13): the file and the flow sink, nothing the draft holds (<n> fills on the watcher).
                await HandlePromptsAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Terminal:
                HandleTerminal(args);
                break;
            case SlashCommand.Code:
                HandleCode(args);
                break;
            case SlashCommand.Shortcut:
                HandleShortcut(args);
                break;
            case SlashCommand.Log:
                HandleLog(args);
                break;
            case SlashCommand.Update:
                // /update notes and cancel (2026-11-04, self-update, review P11-16): lines through the flow sink, no pane; a wrong word gets the usage.
                await UpdateCommandAsync(args, _flow, cancellationToken, onWatcher: true).ConfigureAwait(false);
                break;
            case SlashCommand.Process:
                // /process <id> (2026-10-05): the window is its own thread, as the log window's.
                OpenProcessWindow(args);
                break;
            case SlashCommand.Downloads:
                // /downloads clear (2026-12-07): a line through the flow sink; view and thumbs (2026-12-31) a window; any other word the usage.
                await ShowDownloadsAsync(args, _flow, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Timer:
                HandleTimer(args);
                break;
            case SlashCommand.WebUi:
                // /webui copy and /webui browser reach here (later on 2026-10-15): their notices through the flow sink, on the turn task; a cancel
                // during copy's Serve ask is a Debug line (2026-11-01, the review's P5-1).
                try
                {
                    await WebUiCommandAsync(args, cancellationToken, _flow).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    DiagnosticLog.Debug(WebUiCategory, "/webui " + args.Trim() + " under the reply was canceled as the reply ended.");
                }

                break;
            case SlashCommand.Window:
                // The window's size in the reply (later on 2026-09-27): read-only. reset waits for the reply (2026-12-20), so only size and a bad word reach here.
                HandleWindow(args);
                break;
            case SlashCommand.Cwd:
                // The bare /cwd alone reaches here (later on 2026-09-27): the path in force, read-only.
                await HandleCwdAsync("", cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Comfy when string.Equals(args.Trim(), Viewer.ThumbsText.ThumbsWord, StringComparison.OrdinalIgnoreCase):
                // /comfy thumbs (2026-10-04): the thumbnail browser's own thread, as the viewer's.
                OpenComfyThumbs();
                break;
            case SlashCommand.Comfy:
                // /comfy view alone reaches here (2026-09-27, MidTurnPolicy's string form); the notice lands in the reply.
                OpenViewer();
                break;
            case SlashCommand.View:
            {
                // /view <path> alone reaches here (later on 2026-09-27): the window, never the transcript the turn owns; with
                // --thumbs (2026-10-04) the thumbnail browser's.
                ViewInWindow(args);
                break;
            }
            case SlashCommand.Camera:
                // /camera live | watch | off | list | use alone reach here (2026-10-02, MidTurnPolicy's string form): the camera's
                // own thread and window; nothing of the turn's is touched. view | thumbs (2026-10-09) too: a window of their own.
                await HandleCameraAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Screen:
                // /screen view | thumbs alone reach here (2026-10-09): the viewer's or the browser's window, nothing of the turn's.
                await HandleScreenAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Splash:
            case SlashCommand.Pasted:
                // /splash and /pasted view | thumbs, and a word either does not know, alone reach here (2026-10-18): a window of its own or the error.
                await (command == SlashCommand.Splash ? HandleSplashWordsAsync(args, cancellationToken) : HandlePastedAsync(args, cancellationToken)).ConfigureAwait(false);
                break;
            case SlashCommand.Render:
                // /render view | thumbs, and a word it does not know, alone reach here (2026-11-27, /pasted's).
                await HandleRenderAsync(args, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.HomeAssistant:
                // /ha stills view | thumbs, and a bare or unknown stills word, alone reach here (2026-10-27): a window of its own or the error.
                _ = HomeAssistant.HaStillsCommand.TryParse(args, out var stillsVerb);
                await HandleHomeStillsAsync(stillsVerb, cancellationToken).ConfigureAwait(false);
                break;
            case SlashCommand.Unknown:
                _transcript.Error(UnknownCommandError(CommandWord(text)));
                break;
            case SlashCommand.Overloaded:
                _transcript.Error(OverloadedError(CommandWord(text)));
                break;
        }
    }

    /// <summary>Whether <paramref name="args"/> is <c>/comfy offered</c>'s word (2026-12-12: the workflow manager, a pane under a reply).</summary>
    private static bool IsComfyOffered(string args) => string.Equals(args.Trim(), ComfyOfferedWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A read-only list on the info pane, one tab under <paramref name="label"/> (later on 2026-09-27 for <c>/tree</c> and <c>/vault</c>
    /// under a reply; 2026-10-04, the user's pick, for every list one reads and dismisses: the trees at the idle line too,
    /// <c>/docker logs</c>, <c>/ha states</c>, <c>/comfy</c>, <c>/comfy offered</c> (the Web UI's and the no-pane form since 2026-12-12), <c>/print printers</c>, <c>/plan open</c> (a picker of its own
    /// since 2026-10-18, <see cref="PlansMenu"/>), <c>/camera list</c>, <c>/screen list</c>); one tab, so the strip is the label alone (<see cref="InfoPane.SingleTabHintText"/>).
    /// Without the pane (a redirected console) the lines as notices through
    /// <paramref name="sink"/>, as before. A failure never comes here: it stays an error line in the chat.
    /// </summary>
    private async Task ShowLinesAsync(string label, IReadOnlyList<string> lines, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (FromWebNow && _pane.Enabled)
        {
            // From the Web UI's page (later on 2026-10-14): the list as a card there and on the info pane here; either's close ends both.
            string shown = string.Join('\n', lines);
            await RaceAsync<bool>(InfoSpec(label, lines), async token =>
            {
                await _info.ShowAsync(label, [new InfoTab(label, () => new Spectre.Console.Text(shown))], 0, token).ConfigureAwait(false);
                return true;
            }, _ => true, "The list pane failed: ", cancellationToken, noticeAnswer: false).ConfigureAwait(false);
            return;
        }

        if (!_pane.Enabled)
        {
            foreach (string line in lines)
            {
                sink.Notice(line);
            }

            return;
        }

        string text = string.Join('\n', lines);
        await _info.ShowAsync(label, [new InfoTab(label, () => new Spectre.Console.Text(text))], 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>/tree</c> or <c>/vault</c>: the walk's lines through <see cref="ShowLinesAsync"/>, or its error line through <paramref name="sink"/>.</summary>
    private Task ShowWalkAsync(IReadOnlyList<string>? lines, string? error, string label, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (lines is null)
        {
            sink.Error(error ?? "");
            return Task.CompletedTask;
        }

        return ShowLinesAsync(label, lines, sink, cancellationToken);
    }

    /// <summary>A switch saved mid-turn: the reconnect it needs is owed to the turn's end, and the line says so.</summary>
    private void Defer(SettingsChanges change, string notice)
    {
        _deferred |= change;
        _transcript.Notice(notice);
    }

    /// <summary>Queues an act for the turn task and wakes its select; it runs under the poster's origin (later on 2026-10-14), whatever the turn's is.</summary>
    private void Post(Func<Task> act)
    {
        var origin = s_origin.Value;
        var page = s_originPage.Value;
        _acts.Enqueue(() => WithOrigin(origin, act, page));
        Volatile.Read(ref _actSignal).TrySetResult();
    }

    private void Post(Action act) => Post(() =>
    {
        act();
        return Task.CompletedTask;
    });

    /// <summary>Runs <paramref name="act"/> here at the idle line, or posts it to the turn task while a turn or <c>/claude</c> runs (the pane phase of a confirmation).</summary>
    private void RunOrPost(Action act)
    {
        if (_turnRunning || _asideRunning)
        {
            Post(act);
        }
        else
        {
            act();
        }
    }

    /// <summary>
    /// The turn loop's wait: <paramref name="pending"/> (the enumerator's next event) or an act,
    /// whichever comes first; the acts are run here and the wait resumes until the event is in.
    /// The same pending task is awaited through every wake, so no event is lost.
    /// </summary>
    private async Task<bool> NextEventAsync(Task<bool> pending)
    {
        while (true)
        {
            var signal = Volatile.Read(ref _actSignal).Task;
            await Task.WhenAny(pending, signal).ConfigureAwait(false);
            await DrainActsAsync().ConfigureAwait(false);
            if (pending.IsCompleted)
            {
                return await pending.ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Runs the acts as they are posted until <paramref name="done"/> completes (2026-10-01, the review's finding: the turn's end
    /// and the embedded model's load each had the loop by hand); nothing when it is done already.
    /// </summary>
    private async Task RunActsUntilAsync(Task done)
    {
        while (!done.IsCompleted)
        {
            await Task.WhenAny(done, Volatile.Read(ref _actSignal).Task).ConfigureAwait(false);
            await DrainActsAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The reply's watch over a wait that is no reply (2026-10-01, the review's finding: <see cref="UnderWatchAsync{T}"/>,
    /// <see cref="WaitForBotSpeechAsync"/> and <see cref="LoadUnderWatchAsync"/> each set it up by hand): <c>_turnRunning</c> set,
    /// a fresh pane-close source linked to <paramref name="cancellationToken"/>, the clicks unpaired, and the watcher started
    /// with the live row, the scroll, the pointer (<see cref="HintClickLine"/>) and every line through
    /// <see cref="OnMidTurnLineAsync"/> — a pane opens here, an act is posted to the waiting flow, a cancel goes through
    /// <paramref name="cts"/>. <paramref name="softCancel"/> and <paramref name="cancel"/> are the watch's own;
    /// <paramref name="spend"/> is asked after the scroll, which every key passes (it ends a click pair). The caller stops <paramref name="stop"/>, awaits the watcher and
    /// ends the wait (<see cref="EndTurnAsync"/>, or <see cref="EndWatchAsync"/>). <paramref name="webUiBack"/> (2026-12-18): a <c>/webui</c> pane that
    /// stepped aside comes back under this watch (a botchat's speech, a looped picture and a loop's named delay); the other waits run with it off.
    /// </summary>
    private Task<Interrupt> StartReplyWatch(CancellationTokenSource cts, CancellationToken stop, CancellationToken cancellationToken, Func<bool>? softCancel = null, Func<ConsoleKeyInfo, bool>? cancel = null, Func<InputEvent, bool>? spend = null, bool webUiBack = false)
    {
        _turnRunning = true;
        BeginReplyRun();
        var paneToken = NewPaneClose(cancellationToken);
        _queuedClicks.Reset();
        _webUiPaneReturns = (cts, paneToken);
        return _keys.WatchAsync(cts, stop, null, null,
            onLine: _pane.Enabled ? line => OnMidTurnLineAsync(line, cts, paneToken) : null,
            softCancel: softCancel,
            spend: e => SpendScroll(e) || (spend is not null && spend(e)),
            cancel: cancel,
            onClick: _pane.Enabled ? HintClickLine : null,
            editor: LiveEditor,
            firstPane: webUiBack ? WebUiPaneReturn() : null);
    }

    /// <summary>The watchers' scroll: a wheel notch or a scroll key pages the transcript, and any of them ends a click pair.</summary>
    private bool SpendScroll(InputEvent e)
    {
        _queuedClicks.Reset();
        return ScrollInput(e);
    }

    /// <summary>Runs every queued act, a fresh signal armed first. A failing act is one error line, never the turn's end.</summary>
    private async Task DrainActsAsync()
    {
        Interlocked.Exchange(ref _actSignal, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        // The Web UI's notices under a reply (2026-10-14): printed by the turn task, the transcript's one writer.
        PrintWebNotices();
        PrintMcpNotices();   // a server that dropped under the reply (2026-11-19): a notice, as the page's
        PrintMonitorNotices();   // the profile's monitor setup, finished under a reply (2026-11-30)
        PrintShellNotices();   // the grants notice ahead of an isolated start's first grant, the admin drop (2026-11-30)
        ShowHomeCameras(idle: false);   // the camera chips' notices and windows; a transcript picture waits for the idle line (2026-10-27)
        while (_acts.TryDequeue(out var act))
        {
            try
            {
                await act().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Error(ScreenPane.Category, "A mid-turn command failed: " + Llm.Assistant.Explain(ex), ex);
            }
        }
    }

    /// <summary>
    /// After a turn: a pane still open on the watcher task is closed when the keys are needed at
    /// once (<paramref name="closePane"/>: the interrupt's listen, the exit) and awaited otherwise
    /// (the reply ended under <c>/help</c>; the user closes it), the acts posted meanwhile run as they come — as the
    /// reply's own wait runs them (<see cref="NextEventAsync"/>; 2026-10-01, the review's finding: Ctrl+Alt+E in a pane the
    /// reply ended under toggled nothing until the pane closed, and twice was no change at all) — and the reconnects the
    /// quick switches owe follow, quietly. <paramref name="run"/> (2026-11-17, the admin-themes-render review's #76): the turn is a run's
    /// (botchat, <c>/bench</c>, an advisor, a custom command), whose handed-over theme repaints at the idle line. <paramref name="before"/>
    /// (2026-12-28, <c>/bench missing</c>) runs once the pane is closed, ahead of every connect: what it must let go first, and the one it owes.
    /// </summary>
    private async Task EndTurnAsync(bool closePane, CancellationToken cancellationToken, bool run = false, Func<Task>? before = null)
    {
        _toolsOfferedDirty = true;   // 2026-10-16: the toolbar's 🛠️ worked out again at the next idle line
        _madeFiles.Touch();   // a shell command may have deleted a listed file: the Files tab reads again (2026-11-16, the review's #26)
        // The hand-overs are a pane's, the PC's hand (later on 2026-10-14): never asked on the page, whatever started the turn.
        s_origin.Value = CommandOrigin.Pc;
        await EndWatchAsync(closePane).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        if (before is not null)
        {
            await before().ConfigureAwait(false);
        }

        // What a pane the reply ended under handed back (2026-10-12): carried out first, as the idle line would after that pane.
        _handoverReset = await ApplyPaneHandoverAsync(cancellationToken, run).ConfigureAwait(false);
        await ApplyDeferredAsync(reconnectLlm: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The hand-over (2026-10-12, the user's ask): what a pane the reply ended under handed back, through the idle line's own code —
    /// <see cref="ApplyMenuChangesAsync"/> for the settings changes and an embedded model picked (a session to restore until 2026-12-04).
    /// True when the profile switched or the conversation was replaced (the turn's tail is about one that is gone). Nothing when nothing was handed.
    /// </summary>
    private async Task<bool> ApplyPaneHandoverAsync(CancellationToken cancellationToken, bool run = false)
    {
        var changes = _handoverChanges;
        var embedded = _handoverEmbedded;
        (_handoverChanges, _handoverEmbedded) = (SettingsChanges.None, null);
        // A theme change is no reset since 2026-11-16 (the repaint keeps the conversation, so the turn's tail still belongs to it).
        bool reset = changes.HasFlag(SettingsChanges.Profile) || changes.HasFlag(SettingsChanges.Conversation);
        if (changes != SettingsChanges.None || embedded is not null)
        {
            if (embedded is not null || (changes & (SettingsChanges.Llm | SettingsChanges.Profile)) != 0)
            {
                // This pass connects by the settings as they stand: the owed connect would be a second one (2026-12-28). It goes along rather than being
                // dropped (2026-12-30, the review's #17): a pick that connects nothing now leaves it to be made.
                changes |= _deferred & SettingsChanges.Llm;
                _deferred &= ~SettingsChanges.Llm;
            }

            await ApplyMenuChangesAsync(changes, embedded, cancellationToken, run).ConfigureAwait(false);
        }

        return reset;
    }

    /// <summary>Whether the last turn's hand-over replaced the conversation (2026-10-12); cleared as it is read.</summary>
    private bool TakeHandoverReset()
    {
        bool reset = _handoverReset;
        _handoverReset = false;
        return reset;
    }

    /// <summary>
    /// What a pane run under the reply returned (2026-10-12), kept for the hand-over when the reply had ended by the pane's close
    /// (<paramref name="reply"/> no longer running); while it runs the pane refused whatever would need carrying out, so there is nothing.
    /// </summary>
    private void HandOver(ReplyRun reply, SettingsChanges changes, EmbeddedLlm.EmbeddedModel? embedded = null)
    {
        if (reply.Running)
        {
            return;
        }

        _handoverChanges |= changes;
        _handoverEmbedded = embedded ?? _handoverEmbedded;
    }

    /// <summary>A fresh pane-close source linked to <paramref name="cancellationToken"/>, the last one disposed: its token, for the panes the watch opens.</summary>
    private CancellationToken NewPaneClose(CancellationToken cancellationToken)
    {
        _paneClose?.Dispose();
        _paneClose = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return _paneClose.Token;
    }

    /// <summary>
    /// A watch with the live row that is no reply's (<c>/claude</c>, <c>/compact</c>, <see cref="WaitUnderWatchAsync"/>'s pointer form, the listen;
    /// 2026-12-05, a review finding): its ☺/Ctrl+J picker reads the pane-close token, which only a turn renewed, so after an Esc'd turn it closed
    /// at once and before any turn it never closed. A fresh one unless a watch outside owns it (<c>_turnRunning</c>); true when it renewed,
    /// for <see cref="EndAsideWatchAsync"/>.
    /// </summary>
    private bool RenewPaneClose(CancellationToken cancellationToken)
    {
        if (_turnRunning)
        {
            return false;
        }

        NewPaneClose(cancellationToken);
        return true;
    }

    /// <summary>
    /// The end of a <see cref="RenewPaneClose"/> watch, after its watcher: a picker still open closes, and its pick lands before the next reader
    /// (<see cref="EndWatchAsync"/>'s close, without the acts: these watches' lines only pend, and <c>/claude</c>, whose loop runs acts, drains its last itself). Nothing when <paramref name="renewed"/> is false,
    /// whose pane close and pending line are the outer watch's.
    /// </summary>
    private async Task EndAsideWatchAsync(bool renewed)
    {
        if (!renewed)
        {
            return;
        }

        if (_paneClose is { } close)
        {
            VoiceSession.SafeCancel(close);
        }

        await _keys.PendingLine.ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="EndTurnAsync"/>'s first half (2026-10-01, split for the embedded model's load): the pane closed or awaited, the
    /// acts run as they come, <c>_turnRunning</c> cleared and the last acts run. The owed reconnects are left in <see cref="_deferred"/>.
    /// </summary>
    private async Task EndWatchAsync(bool closePane)
    {
        // First, whatever closePane says (2026-12-18): /webui's pane steps aside, so the turn can end, and comes back at the idle line or under the next reply.
        VoiceSession.SafeCancel(_watchOver);
        if (closePane && _paneClose is { } close)
        {
            VoiceSession.SafeCancel(close);
        }
        else if (!_botChatRunning && !LoadRunning)
        {
            // The reply is over (2026-10-12, the user's ask): a pane still open on it opens the rows it held back, where it stands, and
            // says so. Not under /botchat or a load, whose end is the next bot or the connect, never the idle line.
            VoiceSession.SafeCancel(_replyEnded);
        }

        var pending = _keys.PendingLine;
        await RunActsUntilAsync(pending).ConfigureAwait(false);
        await pending.ConfigureAwait(false);
        _turnRunning = false;
        _replyRunning = false;
        await DrainActsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="EndTurnAsync"/>'s second half: the reconnects the quick switches owe, quietly. Without <paramref name="reconnectLlm"/>
    /// (2026-10-01, the review's finding: a <c>/reasoning</c> owed under a cancelled load reconnected, which started the load the user
    /// had just cancelled) the LLM's is dropped — its setting is saved, and the next connect reads it. Dropped too while the embedded model the settings
    /// name is asleep by Ctrl+Alt+Z (2026-12-30), or the reply's end would load it again: the next message loads it with the new settings.
    /// </summary>
    private async Task ApplyDeferredAsync(bool reconnectLlm, CancellationToken cancellationToken)
    {
        var owed = _deferred;
        _deferred = SettingsChanges.None;
        if (owed.HasFlag(SettingsChanges.Llm) && reconnectLlm && !StaysAsleep())
        {
            await ConnectLlmAsync(cancellationToken, quiet: true).ConfigureAwait(false);
        }

        if (owed.HasFlag(SettingsChanges.Tts))
        {
            await ConnectSpeechAsync(cancellationToken, quiet: true).ConfigureAwait(false);
        }

        if (owed.HasFlag(SettingsChanges.Voice))
        {
            await ConnectVoiceAsync(cancellationToken, quiet: true).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The <c>ask_user</c> tool's wait (2026-09-15), on the turn task: the questions go to the
    /// watcher as a pane request (<see cref="KeySource.RequestPaneAsync"/>), which runs
    /// <see cref="QuestionMenu.AskAsync"/> on its own task with the keys — the third thing that
    /// runs there, after a line's pane and its acts — under a token linked to the turn's and the
    /// pane-close signal, so the wake phrase, the app token or the turn's end close the pane; ESC
    /// (or Ctrl+C, since 2026-09-17) inside it is the user's decline (a note with it from the decline row, 2026-11-24) and the
    /// reply runs on. The wait itself is
    /// under the turn token: cancelled, the tool's cancellation ends the turn as ESC does.
    /// <see cref="AskReply.NotShown"/> when no watcher could run the pane (never mid-turn on the screen; a guard), when the pane
    /// closed under the user (the wake phrase), and when it failed (one error line, never the turn's end): the model reads the
    /// same "not answered", but the repeat guard never counts them as the user's decline.
    /// </summary>
    private async Task<AskReply?> AskUserAsync(IReadOnlyList<AskQuestion> questions, CancellationToken turnToken)
    {
        // On the PC's pane and the Web UI's page at once (2026-10-14, AskBothAsync), the first answer winning.
        var outcome = await AskBothAsync<AskReply?>(QuestionSpec(questions), token => _questionMenu.AskAsync(questions, token),
            answer => QuestionAnswers(questions, answer), "The question pane failed: ", turnToken).ConfigureAwait(false);
        if (outcome.NeverAsked)
        {
            // No watcher to run the pane: never asked.
            DiagnosticLog.Info(AppCategory, AskUserNotAskedLogLine);
            return AskReply.NotShown;
        }

        var reply = outcome.Value ?? AskReply.NotShown;
        // Shown or not (2026-11-24, the last-7 review's #8): a pane that never reached the user is not their Esc.
        DiagnosticLog.Info(AppCategory, reply.Answers is { } answers ? AskUserAnsweredLogLine(answers.Count(a => !a.Skipped), answers.Count(a => a.Skipped))
            : !reply.Shown ? AskUserNotShownLogLine
            : reply.DeclineNote is not null ? AskUserDeclinedNoteLogLine : AskUserNotAnsweredLogLine);
        return reply;
    }

    /// <summary><c>ask_user: 2 questions answered</c>, and since 2026-11-24 <c>, 1 skipped</c> when any were. Pinned.</summary>
    public static string AskUserAnsweredLogLine(int answered, int skipped = 0) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ask_user: {answered} question{(answered == 1 ? "" : "s")} answered")
        + (skipped > 0 ? ", " + skipped.ToString(System.Globalization.CultureInfo.InvariantCulture) + " skipped" : "");

    /// <summary>The user's decline without a note: Esc, or the decline row left empty. Pinned.</summary>
    public const string AskUserNotAnsweredLogLine = "ask_user: declined.";

    /// <summary>A pane that never reached the user or closed under them (2026-11-24, the last-7 review's #8): no key of theirs. Pinned.</summary>
    public const string AskUserNotShownLogLine = "ask_user: not answered (the questions were not shown).";

    /// <summary>A decline with a note (2026-11-24): the note itself never logged, the user's words. Pinned.</summary>
    public const string AskUserDeclinedNoteLogLine = "ask_user: declined with a note";
    public const string AskUserNotAskedLogLine = "ask_user: never asked (no watcher to run the pane).";

    /// <summary>
    /// The gate's asker (2026-09-21), on the turn task: the <see cref="AskUserAsync"/> shape over the
    /// approval pane (<see cref="CommandApprovalMenu"/>) — the request goes to the watcher as a pane
    /// request, the wait is under the turn token, ESC inside the pane is a deny and the reply runs
    /// on with the tool's refusal. Null (never asked) when no watcher could run the pane: the gate
    /// answers with the no-screen sentence. A Session or Permanent pick is noted on the transcript
    /// here, on its way back to the gate that records it — the pane is gone by then, and the line
    /// reads above the tool's own.
    /// </summary>
    private async Task<CommandChoice?> ApproveCommandAsync(CommandRequest request, CancellationToken turnToken)
    {
        // On the PC's pane and the Web UI's page at once (2026-10-14, AskBothAsync), the first answer winning.
        var outcome = await AskBothAsync<CommandChoice?>(ApprovalSpec(request), async token => await _approvalMenu.AskAsync(request, token).ConfigureAwait(false),
            answer => ApprovalChoice(answer), "The approval pane failed: ", turnToken).ConfigureAwait(false);
        if (outcome.NeverAsked)
        {
            // No watcher to run the pane: never asked.
            DiagnosticLog.Info(AppCategory, ApprovalNotAskedLogLine);
            return null;
        }

        var choice = outcome.Value;

        switch (choice)
        {
            // Only what the pick holds (2026-11-24): printed before the gate holds it, so read through the same rule (CommandAllowList.Holdable).
            case CommandChoice.Session:
                _transcript.Notice(ShellText.SessionAllowedNotice(CommandAllowList.Holdable(request.Prefixes, forSave: false)));
                break;
            case CommandChoice.Permanent:
                _transcript.Notice(ShellText.PermanentAllowedNotice(CommandAllowList.Holdable(request.Prefixes, forSave: true)));
                break;
        }

        return choice;
    }

    public const string ApprovalNotAskedLogLine = "run_command: never asked (no watcher to run the pane).";

    /// <summary>A yes/no question: the pane (<see cref="SettingsMenu.ConfirmAsync"/>) where menus open, else the question with <see cref="TypedConfirmSuffix"/> and a typed <c>y</c> on the input line.</summary>
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        if (FromWebNow)
        {
            // A command from the page (later on 2026-10-14): the question on the page and the PC at once, the first answer winning.
            return await ConfirmFromWebAsync(question, cancellationToken).ConfigureAwait(false) == true;
        }

        if (_menu.CanShowMenus())
        {
            return await _menu.ConfirmAsync(question, cancellationToken).ConfigureAwait(false);
        }

        _transcript.Notice(TypedConfirm(question));
        var answer = await _input.ReadAsync(remember: false, allowEmpty: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        return answer is InputResult.Submitted submitted && IsYes(submitted.Text);
    }

    /// <summary>
    /// The transcript for code that may run on the watcher task (a menu's flow lines, a
    /// confirmation's pre-check): written directly at the idle line, posted to the turn task while
    /// a turn runs, so the streamed reply is never written into from two tasks.
    /// </summary>
    private sealed class FlowSink(ChatScreen screen) : INoticeSink
    {
        public void Notice(string text) => screen.RunOrPost(() => screen._transcript.Notice(text));

        public void Warning(string text) => screen.RunOrPost(() => screen._transcript.Warning(text));

        public void Error(string text) => screen.RunOrPost(() => screen._transcript.Error(text));
    }
}
