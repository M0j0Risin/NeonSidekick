using NeonSidekick.Plans;
using NeonSidekick.Printing;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

/// <summary>What a slash command from the Web UI's page comes to: it runs, it shows a pick card, it shows a list card, or it is refused.</summary>
public enum WebCommandKind
{
    Run,
    Pick,
    List,
    Refused,

    /// <summary>Opens on the page itself (later on 2026-10-15: bare <c>/prompts</c>, the page's saved prompts): answered by the session, never queued for the PC.</summary>
    Page,
}

/// <summary>
/// A verdict on a command from the page (later on 2026-10-14): its kind, the sentence a refusal shows, whether the page may send the line as a
/// message instead (<see cref="AsText"/>: an unknown command) and the line it may use instead (<see cref="Use"/>: <c>//tools</c> → <c>/tools</c>).
/// </summary>
public sealed record WebCommandVerdict(WebCommandKind Kind, string? Reason = null, bool AsText = false, string? Use = null)
{
    /// <summary>Whether the command may run from the page at the PC (a <see cref="WebCommandKind.Page"/> line opens on the page instead, never queued).</summary>
    public bool Allowed => Kind is not (WebCommandKind.Refused or WebCommandKind.Page);

    /// <summary>What the page opens for a <see cref="WebCommandKind.Page"/> verdict (later on 2026-10-15): <c>prompts</c>.</summary>
    public string? Open { get; init; }

    public static readonly WebCommandVerdict Run = new(WebCommandKind.Run);

    public static readonly WebCommandVerdict Pick = new(WebCommandKind.Pick);

    public static readonly WebCommandVerdict List = new(WebCommandKind.List);

    /// <summary>Bare <c>/prompts</c> from the page (later on 2026-10-15): the Prompts panel; refused with its reason if it ever reached the PC.</summary>
    public static readonly WebCommandVerdict PromptsSheet = new(WebCommandKind.Page, WebUiText.OpensOnThePage) { Open = WebUiText.OpenPrompts };

    /// <summary>Bare <c>/favorites</c> and <c>attach</c> from the page (2026-11-29, G13): the page's own Favorites sheet.</summary>
    public static readonly WebCommandVerdict FavoritesSheet = new(WebCommandKind.Page, WebUiText.OpensOnThePage) { Open = WebUiText.OpenFavorites };

    /// <summary>Bare <c>/sessions</c> from the page (2026-11-16, #40): the 🗂️ sheet's Sessions tab.</summary>
    public static readonly WebCommandVerdict SessionsTab = new(WebCommandKind.Page, WebUiText.OpensOnThePage) { Open = WebUiText.OpenSessions };

    /// <summary><c>/sessions here</c> from the page (2026-11-22, the review's #52): the Sessions tab with this folder's rows alone.</summary>
    public static readonly WebCommandVerdict SessionsTabHere = new(WebCommandKind.Page, WebUiText.OpensOnThePage) { Open = WebUiText.OpenSessionsHere };

    /// <summary>Bare <c>/queue</c> from the page (2026-11-16, #42): the Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then).</summary>
    public static readonly WebCommandVerdict QueueTab = new(WebCommandKind.Page, WebUiText.OpensOnThePage) { Open = WebUiText.OpenQueue };
}

/// <summary>
/// The settings a verdict reads: <i>Web UI › Commands</i>, the switches <c>/tree</c> and <c>/vault</c> need, and whether the page has its Shopping
/// tab (later on 2026-10-15: bare <c>/shopping</c> points at the tab, or at the setting while the tab is off) and (later on 2026-10-16) its
/// Video tab, for <c>/youtube list</c> (and the bare <c>/youtube</c> since 2026-10-18). <see cref="CustomNames"/> (2026-10-30, the custom
/// commands plan): the names of the custom commands that run, any case, without their <c>/</c>; null is none (no settings wired).
/// <see cref="HomeTab"/> (2026-11-13): whether the page has its Home tab, for <c>/ha camera</c>'s pointer (the tab's cameras, or the setting).
/// <see cref="AdvisorTemplateIds"/> (2026-11-22, the advisor templates): the template ids, any case, so <c>/advisor new &lt;template&gt;</c> is told
/// from a question (<see cref="Advisors.AdvisorText.ParseSetup"/>); null is none, and every <c>/advisor</c> line is a question.
/// </summary>
public readonly record struct WebCommandSettings(bool Commands, bool FileTools, bool ObsidianTools, bool ShoppingTab = true, bool YouTubeTab = false, IReadOnlySet<string>? CustomNames = null, bool HomeTab = false, IReadOnlySet<string>? AdvisorTemplateIds = null);

/// <summary>
/// Which slash commands the Web UI's page may run (later on 2026-10-14, the user's calls): a phone has no PC pane to answer and no PC window to
/// look at, so a command runs from the page only where everything it shows reaches the page — its notices, a yes/no raced on the page and the
/// PC, a pick card (bare <c>/model</c>, <c>/reasoning</c>, <c>/rewind</c>), a list card (<c>/ha states</c>, <c>/docker logs</c>, the trees…).
/// Some are never the page's (<see cref="Never"/>: they end the app, change the server, run a shell line, switch the profile or use the PC's own
/// devices); every other
/// form that opens a pane or a window is refused with a hint at the form that works. Classed by the commands' own parsers, never by whether
/// the PC would open a pane. Pure. Read twice: when the page sends (<see cref="WebUiSession.Send"/>) and as the screen dispatches the line.
/// </summary>
public static class WebCommands
{
    /// <summary>The commands never run from the page, whatever their words.</summary>
    public static readonly IReadOnlySet<SlashCommand> Never = new HashSet<SlashCommand>
    {
        SlashCommand.Exit,
        SlashCommand.WebUi,
        SlashCommand.Cmd,
        SlashCommand.Profile,
        SlashCommand.Skills,
        SlashCommand.YouTube,
        SlashCommand.Video,   // 2026-11-12: as /youtube; the phone has the Video tab and the Home remote
        SlashCommand.Sampling,
        SlashCommand.Server,
        SlashCommand.Usage,
        SlashCommand.Commands,   // 2026-10-30: new opens an editor on the PC, and a phone shouldn't write files under the home
        SlashCommand.Midi,   // 2026-11-12: the device is the PC's
        SlashCommand.HuggingFace,   // 2026-12-05: a pane only, the PC's; the page asks the model (hf_search) instead
        SlashCommand.Catalog,   // 2026-12-23: a pane of the PC's own models, as /server and /hf
        SlashCommand.Downloads,   // 2026-12-07: a pane of the PC's downloads; no Web UI list (the user's pick)
        SlashCommand.Export,   // 2026-12-23: a file into the PC's working folder, as /sessions export
    };

    /// <summary>The commands some form of which may run from the page: the dropdown offers these alone.</summary>
    public static readonly IReadOnlySet<SlashCommand> Offered = new HashSet<SlashCommand>
    {
        SlashCommand.Help, SlashCommand.Clear, SlashCommand.New, SlashCommand.Splash, SlashCommand.Rewind, SlashCommand.Undo, SlashCommand.Compact,
        SlashCommand.Model, SlashCommand.Reasoning, SlashCommand.Tts, SlashCommand.Voice, SlashCommand.Ask, SlashCommand.Memory,   // /ask (2026-11-29): on|off, as /tts
        SlashCommand.Timer, SlashCommand.Cwd, SlashCommand.Tree, SlashCommand.Vault, SlashCommand.Delete, SlashCommand.Browser, SlashCommand.Prompts, SlashCommand.Favorites,
        SlashCommand.Code,   // 2026-12-14: /code audit and /code init live under it (the bare word and a path are an editor at the PC)
        SlashCommand.Plan, SlashCommand.CodeAudit, SlashCommand.ProjectInit, SlashCommand.VaultInit, SlashCommand.Process, SlashCommand.Learn, SlashCommand.Imagine, SlashCommand.Comfy, SlashCommand.HomeAssistant,
        SlashCommand.Docker, SlashCommand.EventLog, SlashCommand.Net, SlashCommand.Services, SlashCommand.Tasks, SlashCommand.Ad, SlashCommand.Monitor, SlashCommand.Camera, SlashCommand.Screen, SlashCommand.Shopping, SlashCommand.Print, SlashCommand.Pdf, SlashCommand.Docx,
        SlashCommand.Rename, SlashCommand.Tangent, SlashCommand.Claude, SlashCommand.Advisor, SlashCommand.Bench, SlashCommand.Avatar, SlashCommand.Loop,
        SlashCommand.Shell,   // 2026-12-01: doctor, check and env alone; the forms that change the guards are the PC's
        SlashCommand.MsgClear, SlashCommand.Mark,   // /mark (2026-10-18): the PC's rules, set from the page too
        SlashCommand.Private,   // 2026-11-25: the private-conversations plan, its yes and its pictures question raced on the page and the PC
        SlashCommand.Custom,   // 2026-10-30: the user's own commands, a message once expanded
        SlashCommand.Update,   // 2026-11-04, self-update: /update notes alone
        SlashCommand.BotChat,   // 2026-11-12, the user's ask: every form, the chat shown on the page (no webcam from the page)
        SlashCommand.Queue,   // 2026-11-16 (#42): the bare word opens the Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then)
        SlashCommand.Session,   // 2026-11-16 (#40): its Sessions tab; a restore and a title run
    };

    /// <summary>Whether any form of <paramref name="command"/> may run from the page (the dropdown's commands).</summary>
    public static bool Offers(SlashCommand command) => Offered.Contains(command);

    /// <summary>
    /// The commands the page's ghost text names (2026-12-26, the user's pick: the terminal's ghost, made of what the page can run): <c>/help</c>'s
    /// Basic list (<see cref="SlashCommands.BasicCommands"/>), as <see cref="ChatScreen.PlaceholderPool"/> is, less <c>/export</c> and every one
    /// refused bare under <paramref name="settings"/>, so nothing it suggests is turned down when typed. A to Z; none with commands off.
    /// </summary>
    public static IReadOnlyList<string> GhostPool(WebCommandSettings settings) =>
        [.. SlashCommands.BasicCommands
            .Where(word => word != SlashCommands.ExportWord && Check(word, settings).Kind != WebCommandKind.Refused)
            .Order(StringComparer.Ordinal)];

    /// <summary>The verdict on <paramref name="line"/>, a line that parses as a command.</summary>
    public static WebCommandVerdict Check(string line, WebCommandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(line);
        var (command, args) = Parse(line, settings);
        return Check(command, args, line, settings);
    }

    /// <summary>
    /// <see cref="SlashCommands.Parse(string, Func{string, bool}?)"/> with <paramref name="settings"/>' custom names (2026-10-30): one word rule
    /// for the page's send, its dropdown and the screen's guard.
    /// </summary>
    public static (SlashCommand Command, string Args) Parse(string line, WebCommandSettings settings) =>
        SlashCommands.Parse(line, settings.CustomNames is { Count: > 0 } names ? word => word.StartsWith('/') && names.Contains(word[1..]) : null);

    /// <summary>The verdict on <paramref name="command"/> with <paramref name="args"/>; <paramref name="line"/> names it in a refusal.</summary>
    public static WebCommandVerdict Check(SlashCommand command, string args, string line, WebCommandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(line);
        string word = Word(line);
        if (command == SlashCommand.None)
        {
            return WebCommandVerdict.Run;   // a message
        }

        // A custom command (2026-10-30): run, or refused as a built-in is with commands off — never offered as text, which would send /review x
        // to the model unexpanded. Since 2026-10-31 (review P1-13) the callers pass Parse's answer with the custom names, so it is Custom here
        // already; the check no longer works it out again.
        if (command == SlashCommand.Custom)
        {
            return settings.Commands ? WebCommandVerdict.Run : Refused(WebUiText.CommandsOff);
        }

        if (command == SlashCommand.Unknown)
        {
            // A path or a word the app does not know: the page may send it as a message, and //word may be the command meant (a custom one too).
            var known = TypoList(settings.CustomNames);
            string? use = ChatScreen.TypoSlashes(line, known) is { } typo ? typo.Line.TrimEnd() : null;
            return new WebCommandVerdict(WebCommandKind.Refused, settings.Commands ? WebUiText.UnknownCommand(word) : WebUiText.CommandsOff, AsText: true, Use: settings.Commands ? use : null);
        }

        if (!settings.Commands)
        {
            return Refused(WebUiText.CommandsOff);
        }

        string text = args.Trim();
        string first = FirstWord(text);

        // /youtube list (and list --clear) point at the Video tab's saved list (later on 2026-10-16), the Shopping tab's way, and so does
        // the bare /youtube since 2026-10-18 (the user's ask: the bare word is the saved list now); every other /youtube form stays the PC's.
        if (command == SlashCommand.YouTube && (text.Length == 0 || Is(first, "list")))
        {
            return Refused(settings.YouTubeTab ? WebUiText.UseYouTubePage : WebUiText.YouTubeTabOff);
        }

        if (Never.Contains(command))
        {
            return Refused(WebUiText.PcOnly(word));
        }

        return command switch
        {
            SlashCommand.Overloaded => Refused(ChatScreen.OverloadedError(word)),
            SlashCommand.Help => text.Length > 0 ? WebCommandVerdict.Run : Pane(word, "/help <words>"),
            SlashCommand.Splash when text.Length > 0 => Pane(word, "/splash"),   // 2026-10-18: view|thumbs|purge are a window or a question on the PC
            // 2026-11-22 (the advisor templates): /advisor new makes a profile under the home, which the page never does (/profile's and
            // /commands' rule); templates and the questions run.
            SlashCommand.Advisor when Advisors.AdvisorText.ParseSetup(args, settings.AdvisorTemplateIds) is { Kind: Advisors.AdvisorSetupKind.New } =>
                Refused(WebUiText.PcOnly(word + " " + Advisors.AdvisorText.NewWord)),
            // 2026-11-23: /advisor list opens the Advisor list, a pane at the PC; the page is pointed at the bare /advisor, which lists here.
            SlashCommand.Advisor when Advisors.AdvisorText.ParseSetup(args, settings.AdvisorTemplateIds) is { Kind: Advisors.AdvisorSetupKind.List } =>
                Pane(word + " " + Advisors.AdvisorText.ListWord, Advisors.AdvisorText.Word),
            // /shell (2026-12-01, the user's pick): the reports run, their blocks reaching the page as the transcript's lines; the landings open a
            // pane at the PC; purge and the setting forms never run from the page, so a phone never loosens the shell's guards.
            SlashCommand.Shell => Shell.ShellCommand.Parse(args) switch
            {
                { Verb: Shell.ShellVerb.Doctor, Try: true } => Refused(WebUiText.ShellTryPcOnly),   // 2026-12-04: it runs /cmd first, never the page's
                { Reads: true } or { Verb: Shell.ShellVerb.Usage } => WebCommandVerdict.Run,
                { Verb: Shell.ShellVerb.Tab or Shell.ShellVerb.PolicyLand or Shell.ShellVerb.PoliceLand or Shell.ShellVerb.IsolationLand or Shell.ShellVerb.IsolationNetworkLand or Shell.ShellVerb.IsolationHostsLand
                    or Shell.ShellVerb.ReadFoldersLand } =>
                    Pane(text.Length == 0 ? word : word + " " + FirstWord(text), Shell.ShellText.WebWorks),
                _ => Refused(WebUiText.ShellGuardsPcOnly(word + " " + FirstWord(text))),
            },
            // Bare /compact auto opens its row at the PC (2026-12-09, Item #22); its set runs from the page, a harmless setting as /reasoning <word>.
            SlashCommand.Compact when CompactArgs.Parse(args) is CompactArgs.AutoLand => Pane(word + " " + CompactionText.AutoWord, "/compact auto <50–99|off>"),
            SlashCommand.Clear or SlashCommand.New or SlashCommand.Splash or SlashCommand.Compact or SlashCommand.Timer or SlashCommand.Mark or SlashCommand.Private
                or SlashCommand.Claude or SlashCommand.Advisor or SlashCommand.Bench or SlashCommand.Pdf or SlashCommand.Docx or SlashCommand.Imagine => WebCommandVerdict.Run,
            // 2026-10-16, the user's ask: the page shares the message history now, so it may clear it; the yes is asked on the page and the PC.
            SlashCommand.MsgClear => WebCommandVerdict.Run,
            SlashCommand.ImgClear => Refused(WebUiText.PcOnly(SlashCommands.ClearPicturesWord)),   // 2026-12-13: every purge is the PC's; named whole since 2026-12-14 (/clear itself runs)
            SlashCommand.Rewind => WebCommandVerdict.Pick,
            // 2026-10-28 (the checkpoints plan): /undo asks one yes/no, raced on the page and the PC; its purges are the PC's, as every purge is.
            SlashCommand.Undo when UndoText.Parse(args) is { Purge: true } => Pane(word + " " + UndoText.PurgeWord, null),
            SlashCommand.Undo => WebCommandVerdict.Run,
            SlashCommand.Model or SlashCommand.Reasoning => text.Length > 0 ? WebCommandVerdict.Run : WebCommandVerdict.Pick,
            // Bare /plan open and /plan open --chat are the plans picker (2026-10-18), a pick card on the page; a list until then. /plan edit
            // (2026-10-20) opens an editor on the PC: refused, unless its several words are detail or a requirement (the handler's fallback).
            SlashCommand.Plan => ChatScreen.ParsePlanArgs(args, planning: false, out string planRest) switch
            {
                ChatScreen.PlanCommand.List or ChatScreen.PlanCommand.ListChat => WebCommandVerdict.Pick,
                ChatScreen.PlanCommand.ListEdit => Refused(WebUiText.PcOnly("/plan edit")),
                ChatScreen.PlanCommand.Edit when !planRest.Any(char.IsWhiteSpace) => Refused(WebUiText.PcOnly("/plan edit")),
                _ => WebCommandVerdict.Run,
            },
            // 2026-10-18: the reports' list is lines; a report, a fix, a resume and an audit run (their pane asked on the page too).
            SlashCommand.CodeAudit => Is(first, Audits.AuditText.OpenWord) && FirstWord(text[first.Length..].Trim()).Length == 0 ? WebCommandVerdict.List : WebCommandVerdict.Run,
            SlashCommand.Learn => Is(first, LearnSessionsWord) ? Pane(word, "/learn [<note>]") : WebCommandVerdict.Run,
            SlashCommand.Print => text.Length == 0 || Is(text, PrintText.PrintersWord) ? WebCommandVerdict.List : WebCommandVerdict.Run,
            SlashCommand.Avatar => Emojis.AvatarCommand.ParseLine(args) switch
            {
                null => Refused(Emojis.AvatarCommand.UsageError),   // 2026-12-28: whose avatar must be said
                { Verb: Emojis.AvatarVerb.Set or Emojis.AvatarVerb.Clear } => WebCommandVerdict.Run,
                _ => Pane(word, "/avatar user|model <emoji>|clear"),
            },
            SlashCommand.Rename => text.Length > 0 ? WebCommandVerdict.Run : Pane(word, "/rename <name>"),
            SlashCommand.Tangent => WebCommandVerdict.Run,   // 2026-12-20: its refusals and notice land on the page
            // /ask (2026-11-29) as /tts and /voice: from a phone a flip is a guess, so the page says which.
            SlashCommand.Tts or SlashCommand.Voice or SlashCommand.Ask => Is(text, "on") || Is(text, "off") ? WebCommandVerdict.Run : Pane(word, word + " on|off"),
            // /memory remember <text> (2026-11-20, /remember folded in) runs as /remember did, its usage error too.
            // The screen's own grammar (2026-11-20, review #6): a mode word, disabled among them, as at the PC.
            SlashCommand.Memory => ChatScreen.ParseMemoryArgs(text).Kind is MemoryActionKind.Mode or MemoryActionKind.Remember ? WebCommandVerdict.Run
                : Pane(word, "/memory read-write|read-only|off|remember <text>"),
            SlashCommand.Cwd => text.Length == 0 ? WebCommandVerdict.Run : Refused(WebUiText.PcOnly(word + " <path>")),
            // 2026-10-27: /ha stills is the PC's (its windows, and a purge from the phone must not delete files without the PC's yes).
            SlashCommand.HomeAssistant => Is(first, "states") ? WebCommandVerdict.List
                : Is(first, HomeAssistant.HaStillsCommand.Word) ? Pane(word + " " + HomeAssistant.HaStillsCommand.Word, null)
                // /ha camera (2026-11-13, the user's pick): a window at the PC, so the page points at its own Home tab cameras, or the setting.
                : Is(first, HomeAssistant.HaCameraCommand.Word) ? Refused(settings.HomeTab ? WebUiText.UseHomeCamerasPage : WebUiText.HomeTabOff)
                : WebCommandVerdict.Run,
            SlashCommand.Docker => Is(first, "logs") ? WebCommandVerdict.List : WebCommandVerdict.Run,
            SlashCommand.EventLog => WebCommandVerdict.List,   // 2026-10-15: the events as a list card, /docker's way from a web line
            SlashCommand.Net or SlashCommand.Services or SlashCommand.Tasks or SlashCommand.Ad => WebCommandVerdict.List,   // 2026-10-15, the admin-tools plan: their lines as a list card
            SlashCommand.About => Refused(WebUiText.UseAboutPage),   // 2026-11-08, the user's pick: the page has an About card of its own
            SlashCommand.Shopping => text.Length == 0 || Is(text, "add") ? Refused(settings.ShoppingTab ? WebUiText.UseShoppingPage : WebUiText.ShoppingTabOff) : WebCommandVerdict.Run,
            // 2026-11-16 (#42): the bare word opens the Queue panel; its send and modes are the tab's buttons; a clear-all is the PC's. Classed by the
            // PC's own parser, so /queue clear all is the usage answer, never PC-only.
            // 2026-11-16 (#40): the bare word opens the Sessions tab; a restore and a title run (as /rename); purges and exports are the PC's.
            // Classed by the PC's own parser, so the page and the PC never read a line two ways.
            SlashCommand.Session => ChatScreen.ParseSessionArgs(args).Kind switch
            {
                SessionActionKind.Pane => WebCommandVerdict.SessionsTab,
                SessionActionKind.Here => WebCommandVerdict.SessionsTabHere,   // this folder's rows alone (2026-11-22, the review's #52)
                SessionActionKind.Restore or SessionActionKind.Title => WebCommandVerdict.Run,
                SessionActionKind.TitlePane => Pane(word, "/rename <name>"),
                SessionActionKind.Purge or SessionActionKind.PurgeOlder or SessionActionKind.PurgeAll or SessionActionKind.Export => Refused(WebUiText.PcOnly(word + " " + first)),
                _ => Pane(word, "/sessions <id>|title <text>"),
            },
            SlashCommand.Queue => ChatScreen.ParseQueueArgs(args) switch
            {
                QueueAction.List => WebCommandVerdict.QueueTab,
                QueueAction.Clear => Refused(WebUiText.PcOnly(word + " " + first)),
                QueueAction.Send or QueueAction.Mode or QueueAction.Cancel => Refused(WebUiText.UseQueueTab),
                _ => Pane(word, "/queue"),
            },
            SlashCommand.Prompts => PromptsCommand.Parse(args).Verb switch
            {
                PromptsVerb.Pane => WebCommandVerdict.PromptsSheet,   // later on 2026-10-15: the page's own sheet
                PromptsVerb.ClearList => Pane(word, "/prompts list|<n>|save <text>|remove <n>"),
                _ => WebCommandVerdict.Run,
            },
            // /favorites (2026-11-29, the picture favorites plan): the list as a card; every other form is the PC's (a window, a pane, the line).
            SlashCommand.Favorites => Favorites.FavoritesCommand.Parse(args).Verb switch
            {
                Favorites.FavoritesVerb.List => WebCommandVerdict.List,
                Favorites.FavoritesVerb.Pane or Favorites.FavoritesVerb.Attach or Favorites.FavoritesVerb.Random => WebCommandVerdict.FavoritesSheet,
                Favorites.FavoritesVerb.Clear => WebCommandVerdict.Run,   // 2026-11-29: its yes/no asked on the page and the PC (ConfirmAsync)
                _ => Pane(word, Favorites.FavoritesText.PageForms),   // review #82: every form the page runs
            },
            SlashCommand.Browser => BrowserCommand.Parse(args).Verb is BrowserVerb.Save or BrowserVerb.Unsave ? WebCommandVerdict.Run : Pane(word, "/browser save [<url> [<name>]]|unsave <n>"),
            SlashCommand.Camera => Camera.CameraCommand.Parse(args).Verb == Camera.CameraVerb.List ? WebCommandVerdict.List : Pane(word, "/camera list"),
            SlashCommand.Screen => Is(text, "list") ? WebCommandVerdict.List : Pane(word, "/screen list"),
            // 2026-10-23, the monitors plan: the list as a card; the pane and the single-monitor changes are the PC's (a switch away could take the
            // PC's own screen). 2026-11-30, saved setups: bare use and bare profile print as a card too, and the setup verbs run from the page — a setup
            // that would leave this PC with no screen asks first, on the page and the PC (ConfirmAsync), and back only switches toward this PC.
            SlashCommand.Monitor => Monitors.MonitorCommand.Parse(args) switch
            {
                { ReadsOnly: true } => WebCommandVerdict.List,
                { Verb: Monitors.MonitorVerb.Use or Monitors.MonitorVerb.Back or Monitors.MonitorVerb.Undo or Monitors.MonitorVerb.Profile
                    or Monitors.MonitorVerb.Save or Monitors.MonitorVerb.Rename or Monitors.MonitorVerb.Delete } => WebCommandVerdict.Run,
                _ => Pane(word, Monitors.MonitorText.PageForms),
            },
            SlashCommand.Tree => settings.FileTools ? WebCommandVerdict.List : Refused(WebUiText.Needs(word, "File tools")),
            // /delete (2026-12-05): run on the screen, its question reaching the page; under File tools, as /tree.
            SlashCommand.Delete => settings.FileTools ? WebCommandVerdict.Run : Refused(WebUiText.Needs(word, "File tools")),
            SlashCommand.Vault => settings.ObsidianTools ? WebCommandVerdict.List : Refused(WebUiText.Needs(word, "Obsidian tools")),
            SlashCommand.Process => text.Length == 0 ? WebCommandVerdict.List : Pane(word, "/process"),
            // 2026-11-04, self-update: installing happens at the PC. Notes only read, and the "Updated" line names them.
            // Its own first word (2026-11-04, review P14-8): "/update notes x" read as a PC-only command, where the screen's usage line is the answer.
            SlashCommand.Update => string.Equals(first, Updates.UpdateText.NotesWord, StringComparison.OrdinalIgnoreCase) ? WebCommandVerdict.Run : Refused(WebUiText.PcOnly(text.Length == 0 ? word : word + " " + first)),
            // 2026-10-18: the bare word is /tools comfy (a page on the PC). 2026-12-13: /comfy doctor in /comfy status's place, its report lines
            // reaching the page as /shell doctor's do; --try makes a picture on the PC, so the PC alone runs it.
            SlashCommand.Comfy => ChatScreen.ComfyDoctorArgs(text) switch
            {
                false => WebCommandVerdict.Run,
                true => Refused(WebUiText.ComfyTryPcOnly),
                _ => Is(text, ChatScreen.ComfyOfferedWord) ? WebCommandVerdict.List : Pane(word, "/comfy imagine, /comfy doctor or /comfy offered"),
            },
            SlashCommand.Loop => LoopVerdict(args, settings),
            // 2026-11-12 (plan what-would-it-take-tingly-ullman): every form runs; the chat mirrors to the page (its voices on that page under Web UI voice, 2026-11-13), and a
            // chat the page starts never turns on the PC's webcam (HandleBotChatAsync). Usage errors land on the page as notices.
            SlashCommand.BotChat => WebCommandVerdict.Run,
            // 2026-11-23 (review #41): /code init's questions and its Write pane are asked on the page and the PC (ProjectInitAskAsync, AskBothAsync).
            SlashCommand.ProjectInit => WebCommandVerdict.Run,
            // 2026-12-18: its question is on the page and the PC (RaceAsync), under /vault's own switch.
            SlashCommand.VaultInit => settings.ObsidianTools ? WebCommandVerdict.Run : Refused(WebUiText.Needs(Obsidian.ObsidianText.InitWord, "Obsidian tools")),
            // 2026-12-14: the bare /code and /code <path> open an editor at the PC; the page is pointed at the forms that run.
            SlashCommand.Code => Pane(word, Audits.AuditText.Word + " or " + ProjectInit.ProjectInitText.Word),
            // 2026-11-13 (settings transfer): the zip is written to and read from the PC's Downloads; never from the page.
            SlashCommand.Settings when SettingsTransferCommand.Parse(args) is { } transfer => Refused(WebUiText.PcOnly(word + " " + transfer.Verb)),
            _ => Pane(word, null),
        };
    }

    /// <summary>
    /// <c>/loop</c> from the page (later on 2026-10-15, the user's ask; it was never the page's until then): a loop of messages runs; a looped
    /// command is the page's own verdict on its inner line, but only for the commands the PC loops (<see cref="ChatScreen.LoopableCommands"/>:
    /// <c>/comfy imagine</c> runs, <c>/read</c> is refused with its own reason). Every other line runs and meets the PC's own checks — a usage error, an
    /// unknown command, one that can't be looped — whose words land on the page; the page's <i>send as text</i> offer is never borrowed, as it
    /// would send the whole <c>/loop</c> line to the model.
    /// </summary>
    private static WebCommandVerdict LoopVerdict(string args, WebCommandSettings settings)
    {
        if (!ChatScreen.TryParseLoopArgs(args, out _, out _, out string message) || !message.StartsWith('/'))
        {
            return WebCommandVerdict.Run;
        }

        var (inner, innerArgs) = SlashCommands.Parse(message);
        if (!ChatScreen.LoopableCommands.Contains(inner))
        {
            return WebCommandVerdict.Run;
        }

        var verdict = Check(inner, innerArgs, message, settings);
        return verdict.Allowed ? WebCommandVerdict.Run : Refused(WebUiText.LoopRefused(verdict.Reason ?? ""));
    }

    /// <summary><c>/learn</c>'s word for its stored sessions' form.</summary>
    public const string LearnSessionsWord = "sessions";

    private static WebCommandVerdict Refused(string reason) => new(WebCommandKind.Refused, reason);

    // The typo list for one scan's names (2026-10-31, review P3-9: built on every check), kept against that set's reference; one entry,
    // swapped whole, so a Kestrel thread never reads it torn.
    private sealed record TypoEntry(IReadOnlySet<string>? Names, IReadOnlyList<UI.CompletionItem> List);

    private static TypoEntry? s_typos;

    private static IReadOnlyList<UI.CompletionItem> TypoList(IReadOnlySet<string>? names)
    {
        if (names is not { Count: > 0 })
        {
            return SlashCommands.Completions;
        }

        if (Volatile.Read(ref s_typos) is { } cached && ReferenceEquals(cached.Names, names))
        {
            return cached.List;
        }

        var list = SlashCommands.Completions.Concat(names.Select(name => new UI.CompletionItem("/" + name, ""))).ToList();
        Volatile.Write(ref s_typos, new TypoEntry(names, list));
        return list;
    }

    private static WebCommandVerdict Pane(string word, string? works) => Refused(WebUiText.OpensPane(word, works));

    private static bool Is(string word, string expected) => string.Equals(word, expected, StringComparison.OrdinalIgnoreCase);

    // The one word cut (2026-10-31, review P1-12: this was a copy of it).
    private static string FirstWord(string text) => SlashCommands.FirstWord(text);

    /// <summary>
    /// The command's word as typed: the line's first word, and since 2026-12-04 <c>/usage sessions</c> whole for the <c>/sessions</c> it stands for
    /// (<see cref="SlashCommands.Parse(string)"/>), so a refusal reads <c>/usage sessions purge</c>, not <c>/usage purge</c>.
    /// </summary>
    public static string Word(string line)
    {
        string word = SlashCommands.FirstWord(line ?? "", out string rest);
        return string.Equals(word, "/usage", StringComparison.OrdinalIgnoreCase) && SlashCommands.Parse(line ?? "").Command == SlashCommand.Session
            ? word + " " + SlashCommands.FirstWord(rest)
            : word;
    }
}
