using System.Globalization;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Shell;

/// <summary>A line's mark in <c>/shell</c>'s reports: ✓ passed, ✗ failed or refused, ? would ask, – skipped or not found.</summary>
public enum ShellMark
{
    Good,
    Bad,
    Ask,
    Skip,
}

/// <summary>
/// One line of a <c>/shell</c> report (2026-12-01): its markup for any width, its plain form (the page, headless and the tests), and whether the
/// page shows it as a warning. An empty <see cref="Plain"/> is a blank line between blocks. <see cref="Copy"/> (2026-12-01, plan
/// purrfect-sleeping-plum item #5: <c>/shell doctor</c>'s rows) is what its ⧉ or a right-click on it copies on the screen: a full path, or the
/// fix's command; null for nothing. <see cref="Action"/> (2026-12-03, plan reactive-taco item #2: the doctor's <c>+</c> note) is a slash line a
/// click on the line runs on the screen; null for none.
/// </summary>
public sealed record ShellReportLine(Func<int, string> MarkupAt, string Plain, bool Warning = false, string? Copy = null, string? Action = null)
{
    /// <summary>A blank line between a report's blocks.</summary>
    public static readonly ShellReportLine Blank = new(_ => "", "");

    /// <summary>Whether this is <see cref="Blank"/>'s kind.</summary>
    public bool IsBlank => Plain.Length == 0;
}

/// <summary>
/// A <c>/shell doctor</c>, <c>check</c> or <c>env</c> block (2026-12-01, the user's ask: concise, in columns, in the app's look): the banner's
/// twin as a heading (<see cref="TranscriptHeadings.At"/>), its plain form, then the lines. The screen writes it as <c>/bench</c> writes its
/// heading and results; headless prints the plain forms as notices.
/// </summary>
public sealed record ShellReport(Func<int, string> HeadingAt, string HeadingPlain, IReadOnlyList<ShellReportLine> Lines);

/// <summary>
/// <c>/shell</c>'s words and lines (2026-12-01, the user's ask and picks: the shell's guards in one command). Pinned by <c>ShellCommandTests</c>.
/// </summary>
public static partial class ShellText
{
    // ── The command ──────────────────────────────────────────────────────────

    /// <summary>The command's word.</summary>
    public const string Word = "/shell";

    public const string DoctorWord = "doctor";
    public const string CheckWord = "check";
    public const string EnvWord = "env";
    public const string IsolationWord = "isolation";
    public const string PolicyWord = "policy";
    public const string PoliceWord = "police";
    public const string PurgeWord = "purge";
    public const string NetworkWord = "network";   // /shell isolation network (2026-12-09, Item #1)
    public const string ReadFoldersWord = "folders";   // "readfolders" until 2026-12-24, as its setting's name
    public const string HostsWord = "hosts";   // /shell isolation hosts (2026-12-24), the hosts network's list

    /// <summary>
    /// The words after <c>/shell</c>, in completion's order. Pinned. <see cref="ReadFoldersWord"/> left them on 2026-12-20 for
    /// <see cref="IsolationWords"/> (the user's ask: <c>/shell isolation folders</c>).
    /// </summary>
    public static readonly string[] SubWords = [DoctorWord, CheckWord, EnvWord, IsolationWord, PolicyWord, PoliceWord];

    /// <summary>
    /// <c>/shell isolation</c>'s words after it, in completion's order (the help's): <see cref="ReadFoldersWord"/> since 2026-12-20, offered only where
    /// read folders exist (Windows with the isolation backend), <see cref="HostsWord"/> (2026-12-24) there too, and <see cref="PurgeWord"/> only where a container can.
    /// </summary>
    public static readonly string[] IsolationWords = ["on", "off", NetworkWord, HostsWord, ReadFoldersWord, PurgeWord];   // the page's row order since later on 2026-12-24 (folders first until then)

    /// <summary><c>/shell police</c>'s words after it: <c>off</c>, <c>patrol</c>, <c>detective</c> (2026-12-02, the user's names: the police row's three values).</summary>
    public static readonly string[] PoliceWords = [PoliceOff, PolicePatrol, PoliceDetective];

    // ── Shell police's three values (2026-12-02, the user's ask: Shell police and Shell police watch one row) ──────────────────

    /// <summary>The police off: no checks. Pinned.</summary>
    public const string PoliceOff = "off";

    /// <summary>The police on: the forbidden strings and the path, database and admin checks. Pinned.</summary>
    public const string PolicePatrol = "patrol";   // "on" until later on 2026-12-02 (the user's pick, with detective: the officer's 👮 and the detective's 🕵️)

    /// <summary>The old middle word, still taken by <c>/shell police</c> as patrol, never offered.</summary>
    public const string PoliceOnAlias = "on";

    /// <summary>The police on with the watch: the programs a command starts read too (Windows only). Pinned.</summary>
    public const string PoliceDetective = "detective";   // "watch", then "strict", until later on 2026-12-02 (the user's picks)

    /// <summary>The picker's word column: the longest word and a blank.</summary>
    public const int PoliceWordCells = 10;

    /// <summary>
    /// The police row's value from its two stored switches (<c>ShellPolice</c>, <c>ShellPoliceWatch</c>, both kept so no profile changes): <c>off</c>
    /// while the police is off, <c>detective</c> with the watch on where it can run (<paramref name="watchHere"/>), else <c>patrol</c>. Pure.
    /// </summary>
    public static string PoliceMode(bool police, bool watch, bool watchHere) => !police ? PoliceOff : watch && watchHere ? PoliceDetective : PolicePatrol;

    /// <summary>The values offered where <paramref name="watchHere"/> says whether the watch can run: <c>detective</c> only there. Pure.</summary>
    public static IReadOnlyList<string> PoliceModes(bool watchHere) => watchHere ? PoliceWords : [PoliceOff, PolicePatrol];

    /// <summary>What each value does, for the picker and the completion. Pinned.</summary>
    public static string DescribePolice(string mode) => mode switch
    {
        PoliceOff => "shell police disabled",   // the user's wording, 2026-10-03
        PolicePatrol => "checks each command's text before it runs",
        PoliceDetective => "checks the text, and watches the programs a command starts",
        _ => "",
    };

    /// <summary><c>/shell police detective</c> where the watch can't run (a Mac): what isn't there, and the choices that are. Pinned.</summary>
    public const string PoliceDetectiveNotHere = "There's no program watch on this system: Shell › Police takes off or patrol here.";

    /// <summary>Completion's note for each of <see cref="SubWords"/>. Pinned.</summary>
    public static string DescribeWord(string word) => word switch
    {
        DoctorWord => "isolation status, tools and probes",
        CheckWord => "a dry run through the shell's guards",
        EnvWord => "what a shell command's environment holds",
        IsolationWord => "Shell isolation: on, off, network, hosts, folders or purge",   // read folders since 2026-12-20 (its word moved under isolation)
        PolicyWord => "Shell policy: off, ask or yolo",
        PoliceWord => "Shell police: off, patrol or detective, or what it checks",
        _ => "",
    };

    /// <summary>Completion's note for a setting form's value. Pinned.</summary>
    public static string DescribeValue(string word, string value) => (word, value) switch
    {
        (IsolationWord, PurgeWord) => "remove the profile's container and its caches",
        (IsolationWord, ReadFoldersWord) => "Shell isolation folders: add one",   // a word of its own until 2026-12-20
        (IsolationWord, NetworkWord) => "Shell isolation network: " + string.Join(", ", IsolationNetworks.Names.SkipLast(1)) + " or " + IsolationNetworks.Names[^1],
        (IsolationWord, HostsWord) => "Shell isolation hosts: what the hosts network may reach",
        (PolicyWord, "off") => "no shell commands",
        (PolicyWord, "ask") => "ask before a command not on the allowed list",
        (PolicyWord, "yolo") => "run every command unasked",
        (DoctorWord, TryFlag) => "runs /cmd " + ContainerTryLine + ", then the doctor",
        (PoliceWord, ProjectWord) => "Shell › Police jurisdiction: the project file",
        (PoliceWord, StringsWord) => "Shell › Police jurisdiction: the forbidden strings",
        (PoliceWord, DatabasesWord) => "Shell › Police jurisdiction: the database tripwires",
        (PoliceWord, AdminWord) => "Shell › Police jurisdiction: the admin tripwires",
        (PoliceWord, _) => DescribePolice(value),
        (_, "on") => "turn it on",
        (_, "off") => "turn it off",
        _ => "",
    };

    /// <summary>
    /// The line the toolbar's policy slot (🚫, 🔒, 🚀) runs on a double-click (2026-12-01, the user's pick): lands on <c>Shell policy</c> in
    /// <c>/tools</c> › Core › Shell. Pinned.
    /// </summary>
    public const string PolicyLandingLine = Word + " " + PolicyWord;

    /// <summary>The line the police slot (👮, 🕵️, 🥷) runs: lands on <c>Shell › Police</c>. Pinned.</summary>
    public const string PoliceLandingLine = Word + " " + PoliceWord;

    /// <summary>
    /// The line the doctor's <c>+</c> note runs (2026-12-03, plan reactive-taco item #2): <c>/shell isolation folders &lt;folder&gt;</c> (under
    /// isolation since 2026-12-20), the folder in quotes when it holds a blank (the add step unquotes it as the slot unquotes a paste). Pure.
    /// </summary>
    public static string ReadFoldersLine(string folder) =>
        Word + " " + IsolationWord + " " + ReadFoldersWord + " " + (folder.Contains(' ', StringComparison.Ordinal) ? "\"" + folder + "\"" : folder);

    /// <summary>The line the toolbar's isolation item runs on a double-click (the upper rule's 🫧 until 2026-12-02): lands on <c>Shell › Isolation</c>. Pinned.</summary>
    public const string IsolationLandingLine = Word + " " + IsolationWord;

    /// <summary>The line the toolbar's isolation network item runs on a double-click (2026-12-09, Item #13): lands on <c>Shell › Isolation network</c>. Pinned.</summary>
    public const string IsolationNetworkLandingLine = IsolationLandingLine + " " + NetworkWord;

    /// <summary>The line that lands on <c>Shell › Isolation hosts</c> (2026-12-24). Pinned.</summary>
    public const string IsolationHostsLandingLine = IsolationLandingLine + " " + HostsWord;

    /// <summary>
    /// Completion's note for a word after <c>/shell isolation network</c> (2026-12-09, Item #1): its glyph and what it reaches on this system,
    /// <c>🌍 the internet, not a network Windows marks Private</c>. Pure.
    /// </summary>
    public static string DescribeNetwork(string name, bool windows) => IsolationNetworks.Glyph(name) + " " + IsolationNetworks.Describe(name, windows);

    /// <summary>The help's summary. Pinned (40 cells at most).</summary>
    public const string HelpSummary = "check and switch the shell's guards";

    /// <summary>What the page may run of <c>/shell</c>, for its pane refusal. Pinned.</summary>
    public const string WebWorks = "/shell doctor, /shell check <line> or /shell env";

    /// <summary>A word no form takes. Pinned.</summary>
    public const string Usage = "/shell takes doctor [" + TryFlag + "], check <line>, env, isolation [on|off|network [none|internet|lan|both|hosts]|hosts|folders [<folder>]|purge], policy [off|ask|yolo], police ["
        + PoliceOff + "|" + PolicePatrol + "|" + PoliceDetective + "] or police " + JurisdictionForms + " on|off, or nothing for the Shell tab.";   // the police's words since 2026-12-03 (the review's #12); --try and the jurisdiction 2026-12-04

    /// <summary><c>/shell isolation</c> with a word it doesn't take. Pinned.</summary>
    public const string IsolationUsage = "/shell isolation takes on, off, network, hosts, folders [<folder>] or purge, or nothing for its row.";   // folders 2026-12-20

    /// <summary><c>/shell isolation network</c> with a word it doesn't take (2026-12-09, Item #1). Pinned.</summary>
    public const string IsolationNetworkUsage = "/shell isolation network takes none, internet, lan, both or hosts, or nothing for its row.";

    /// <summary>Headless, for <c>/shell isolation network &lt;word&gt;</c> (2026-12-09, Item #1): no variable sets it, the jurisdiction's shape. Pinned.</summary>
    public const string HeadlessNetworkError = "headless doesn't change Shell isolation network: set it in /tools › Core › Shell";

    /// <summary><c>/shell policy</c> with a word it doesn't take. Pinned.</summary>
    public const string PolicyUsage = "/shell policy takes off, ask or yolo, or nothing for its row.";

    /// <summary><c>/shell police</c> with a word it doesn't take (the jurisdiction's form since 2026-12-04). Pinned.</summary>
    public const string PoliceUsage = "/shell police takes off, patrol or detective, " + JurisdictionForms + " on|off, or nothing for its row.";

    // ── The police's jurisdiction (2026-12-04, the user's ask) ───────────────

    /// <summary>The switchable jurisdictions' words in <c>/shell police &lt;word&gt; on|off</c>. Pinned (contract words).</summary>
    public const string ProjectWord = "project";
    public const string StringsWord = "strings";
    public const string DatabasesWord = "databases";
    public const string AdminWord = "admin";

    /// <summary>The switchable words as the usage lines spell them.</summary>
    public const string JurisdictionForms = StringsWord + "|" + ProjectWord + "|" + DatabasesWord + "|" + AdminWord;

    /// <summary>The switchable words, in the checklist's order (strings first since 2026-12-09, Item #14; the words themselves unchanged).</summary>
    public static readonly string[] JurisdictionWords = [StringsWord, ProjectWord, DatabasesWord, AdminWord];

    /// <summary>The always-on jurisdictions' words: <c>/shell police paths off</c> is refused with <see cref="PoliceAlwaysOn"/>.</summary>
    public static readonly string[] AlwaysJurisdictionWords = ["paths", "trusted", "outside"];

    /// <summary>A switchable jurisdiction's word (lower case), or null.</summary>
    public static PoliceJurisdiction? JurisdictionOf(string word) => word switch
    {
        ProjectWord => PoliceJurisdiction.ProjectFile,
        StringsWord => PoliceJurisdiction.Strings,
        DatabasesWord => PoliceJurisdiction.Databases,
        AdminWord => PoliceJurisdiction.Admin,
        _ => null,
    };

    /// <summary>A jurisdiction's command word (the always-on ones by their <see cref="AlwaysJurisdictionWords"/>).</summary>
    public static string JurisdictionWord(PoliceJurisdiction jurisdiction) => jurisdiction switch
    {
        PoliceJurisdiction.ProjectFile => ProjectWord,
        PoliceJurisdiction.Strings => StringsWord,
        PoliceJurisdiction.Databases => DatabasesWord,
        PoliceJurisdiction.Admin => AdminWord,
        _ => "paths",
    };

    /// <summary>
    /// The checklist's row names, in <see cref="PoliceJurisdiction"/>'s order. Pinned. "Database commands" and "Admin commands" since 2026-12-09
    /// (Item #14, the user's ask: "Databases" and "Admin" read like the tool families, not the police's checks on shell commands that reach them),
    /// and the forbidden strings above the project file.
    /// </summary>
    public static readonly string[] PoliceJurisdictionNames = ["Outside and trusted paths", "Forbidden strings", "Project file", "Database commands", "Admin commands"];

    /// <summary>
    /// Each row's glyph before its name in the checklist, in <see cref="PoliceJurisdictionNames"/>' order (2026-12-04, the user's picks):
    /// 🚧 outside and trusted paths, 🤐 the forbidden strings, 📜 the project file, 🛢️ database commands, 🏛️ admin commands. Every one two cells wide.
    /// </summary>
    public static readonly string[] PoliceJurisdictionGlyphs = ["🚧", "🤐", "📜", "🛢️", "🏛️"];

    /// <summary>The always-on rows' dim note in the checklist (2026-12-09, the user's wording; "required while the police is on" until then). Pinned.</summary>
    public const string PoliceAlwaysNote = "required for police";

    /// <summary>
    /// Each row's dim description in the checklist, in <see cref="PoliceJurisdictionNames"/>' order (2026-12-09, Item #14, the user's ask, as the
    /// code-languages checklist has): what the check refuses; the locked row's ends with <see cref="PoliceAlwaysNote"/>. Pinned.
    /// </summary>
    public static readonly string[] PoliceJurisdictionDescriptions =
    [
        "outside the working folder, the app's files · " + PoliceAlwaysNote,
        "policed strings, in any case or spacing",   // the user's wording
        "NEON.md, AGENTS.md or CLAUDE.md; off lets the model manage it",
        "shell commands reaching a database whose tools are on",
        "shell changes to services, tasks, the directory or event logs",   // the user's pick: "shell" says it's the shell's commands
    ];

    /// <summary><c>/shell police paths off</c>, and a pick on a locked checklist row (2026-12-09, the user's pick of wording). Pinned.</summary>
    public const string PoliceAlwaysOn = "Outside and trusted paths can't be turned off: the police always checks them. To stop it, set Shell › Police to off.";

    /// <summary>The jurisdiction row's value: <c>all 5</c> or <c>4 of 5</c>, counting the required one. Pinned.</summary>
    public static string JurisdictionValue(int on) =>
        on == PoliceJurisdictionNames.Length ? "all " + PoliceJurisdictionNames.Length.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{on} of {PoliceJurisdictionNames.Length}");

    /// <summary>The setting a <c>/shell police &lt;word&gt;</c> form names in its already notice: <c>Shell police databases</c>. Pure.</summary>
    public static string JurisdictionSetting(string word) => "Shell police " + word;

    /// <summary>
    /// The checklist's caption while the police isn't in force (it still opens, to set it ahead). The Project file row still steers the file tools
    /// with the police off (2026-12-05, a review finding: "nothing is checked" was wrong for it). Pinned.
    /// </summary>
    public const string JurisdictionPoliceOffNote = "the police is off: the shell isn't checked (the project file's row still holds for the file tools)";

    /// <summary>After a jurisdiction form saved while the police isn't in force. Pinned.</summary>
    public const string JurisdictionPoliceOffNotice = "saved; the police is off, so the shell isn't checked until it's on (the project file's row holds for the file tools now)";

    /// <summary>The forbidden list's caption while the police isn't in force (2026-12-05, a review finding: it said nothing then). Pinned.</summary>
    public const string StringsPoliceOffNote = "not checked: the police is off";

    /// <summary>The forbidden list's caption while the strings are out of the police's jurisdiction. Pinned.</summary>
    public const string StringsOffNote = "not checked: forbidden strings are off in the police's jurisdiction";

    /// <summary>Headless, for <c>/shell police &lt;word&gt; on|off</c>: no variable sets it. Pinned.</summary>
    public const string HeadlessJurisdictionError = "headless doesn't change the police's jurisdiction: set it in /tools › Core › Shell";

    /// <summary>A bare <c>/shell check</c>, or one with options and no line. Pinned.</summary>
    public const string CheckUsage = "/shell check takes a shell line: /shell check [--shell <shell>] <line>.";

    /// <summary><c>/shell check --bg</c>: a dry run starts nothing to send to the background. Pinned.</summary>
    public const string CheckNoBackground = "/shell check runs nothing, so it takes no --bg.";

    /// <summary>Setting a value a setting already has: <c>Shell police: already on</c>, <c>Shell isolation: already isolated</c>. Pinned.</summary>
    public static string AlreadyNotice(string setting, string value) => $"{setting}: already {value}";   // the saved notice's shape since 2026-12-02 ("is already patrol" read badly)

    /// <summary>Headless, for the forms that need the screen. Pinned.</summary>
    public const string HeadlessPaneError = "/shell opens the Shell tab, which needs the interactive screen; headless runs /shell doctor, check and env.";

    /// <summary>Headless, for a setting form: the variable to set instead. Pinned.</summary>
    public static string HeadlessSetError(string variable) =>
        $"headless can't change the shell's guards; start it with {variable} set, or use the interactive screen.";

    /// <summary>
    /// Headless, for <c>/shell isolation folders &lt;folder&gt;</c> (2026-12-03, plan reactive-taco item #2): headless never loosens a guard, and read
    /// folders have no variable. Pinned.
    /// </summary>
    public const string HeadlessReadFolderError = "adding an isolation folder asks a yes on the interactive screen; headless runs /shell doctor, check and env.";

    /// <summary>
    /// <c>/shell isolation folders</c> on a Mac (2026-12-03, plan reactive-taco item #2): Seatbelt reads any folder but the denied ones, so there is
    /// nothing to add (never "needs Windows"). Pinned.
    /// </summary>
    public const string ReadFoldersMacNotice = "Shell › Isolation folders aren't used here: isolated commands may read any folder but the app's own and the credential folders.";

    /// <summary>Headless, for <c>/shell isolation purge</c>. Pinned.</summary>
    public const string HeadlessPurgeError = "/shell isolation purge asks first, which needs the interactive screen.";

    // ── Purge ────────────────────────────────────────────────────────────────

    /// <summary>The purge's question, naming what goes. Pinned.</summary>
    public static string PurgeQuestion(string size, int grants) =>
        $"Remove the shell's container and its caches ({size})? Isolated background commands stop, and the grants come out of "
        + (grants == 1 ? "1 folder." : grants.ToString(CultureInfo.InvariantCulture) + " folders.");

    /// <summary>
    /// The purge's question with no container left, only folders an earlier purge couldn't reach (2026-12-25, the review's #3). Pinned.
    /// </summary>
    public static string PurgeKeptQuestion(int grants) =>
        "The shell's container is gone, but an earlier purge couldn't take its grants out of "
        + (grants == 1 ? "1 folder." : grants.ToString(CultureInfo.InvariantCulture) + " folders.") + " Try again?";

    /// <summary>After <see cref="PurgeKeptQuestion"/>'s yes took one out. Pinned.</summary>
    public const string PurgedKeptNotice = "Took the shell's old grants out.";

    /// <summary>After <see cref="PurgeKeptQuestion"/>'s yes when none came out; the folders are named by their own notices. Pinned.</summary>
    public const string PurgeKeptStillNotice = "The shell's old grants couldn't be taken out yet.";

    /// <summary>After a purge. Pinned.</summary>
    public static string PurgedNotice(string size) => $"Removed the shell's container ({size}). The next isolated command makes a new one.";

    /// <summary>A purge refused (another copy holds the profile's isolation). Pinned.</summary>
    public static string PurgeRefused(string reason) => "Can't remove the shell's container: " + reason + ".";

    /// <summary>A purge with no container to remove. Pinned.</summary>
    public const string NothingToPurgeNotice = "No container to remove.";

    /// <summary>A purge declined. Pinned.</summary>
    public const string PurgeKeptNotice = "Kept the shell's container.";

    /// <summary>A container Windows wouldn't delete twice running (its folder in use). Pinned.</summary>
    public static string PurgeLeftoverNotice(string name) => $"Windows wouldn't delete {name}; its grants are out, and the log says why.";

    /// <summary>A Mac's purge: Seatbelt keeps nothing between commands. Pinned.</summary>
    public const string PurgeMacNotice = "A Mac's isolation keeps no container, so there is nothing to remove.";

    /// <summary>
    /// <c>/shell isolation</c>, on or off where there's no isolation backend (2026-12-03, the review's #13/#81): a notice, the screen's and
    /// headless's alike. Pinned.
    /// </summary>
    public const string IsolationNoBackendNotice = "This system has no shell isolation, so Shell › Isolation can't be turned on here.";

    /// <summary>Headless <c>/shell police detective</c> where the watch can run: the variable that turns it on (2026-12-03, the review's #14). Pinned.</summary>
    public static string HeadlessDetectiveError(string variable) =>
        $"headless can't change the shell's guards; start it with {variable}=on for detective, or use the interactive screen.";

    /// <summary>A purge where there's no isolation backend. Pinned.</summary>
    public const string PurgeNoBackendNotice = "This system has no shell isolation, so there is no container to remove.";

    /// <summary>The spinner while the container's size is read. Pinned.</summary>
    public const string MeasuringLabel = "measuring the shell's container";

    /// <summary>The footer's size before the walk lands. Pinned.</summary>
    public const string Measuring = "measuring…";

    // ── The status block (the isolation page's footer and the doctor's head) ─

    /// <summary>The container's row (🪣 since 2026-12-04, the user's ask: every status label leads with a glyph). Two cells, a surrogate pair.</summary>
    public const string ContainerLabel = "🪣 Container";

    /// <summary>The grants' first row (🗝️ since 2026-12-04, the user's ask). Two cells by the 🗑️ rule (a pair and its selector).</summary>
    public const string GrantedLabel = "🗝️ Granted";

    /// <summary>
    /// The other copies' first row (✊ since 2026-12-04, the user's ask), right under the container's folder since then too. Two cells:
    /// U+270A is in <c>TextCells</c>' wide list.
    /// </summary>
    public const string HoldersLabel = "✊ Holders";

    /// <summary>
    /// The <i>Shell › Isolation</i> page's network row (🌎 since 2026-12-04, the user's ask). The doctor's network joined its
    /// <see cref="IsolationLabel"/> row that day (<see cref="DoctorIsolation"/>), so only the page uses it.
    /// </summary>
    public const string NetworkLabel = "🌎 Network";

    /// <summary>The doctor's row for <c>hosts</c>'s hosts, right under the first (2026-12-24): how many, and whether the firewall holds the shell to them.</summary>
    public const string HostsLabel = IsolationNetworks.HostsGlyph + " Hosts";

    /// <summary>The row of the container the mode in use isn't using (2026-12-24: <c>hosts</c> has its own); a purge takes it too.</summary>
    public const string OtherContainerLabel = "🪣 Other";

    /// <summary>
    /// <c>(none)</c>, <c>1 host</c>, <c>3 hosts</c>, with the internet <c>3 hosts + internet</c> or <c>internet only</c> (2026-12-25), and the firewall's
    /// state when it's asked for. Pinned.
    /// </summary>
    public static string HostsValue(int count, bool internet, string? state) =>
        (count == 0 ? internet ? "internet only" : App.SettingsMenu.EmptyListLabel : Count(count) + (count == 1 ? " host" : " hosts") + (internet ? " + internet" : ""))
        + (state is null || count == 0 ? "" : Separator + state);

    /// <summary>The Mac's one status row. No glyph: it wasn't in the user's list (2026-12-04).</summary>
    public const string SeatbeltLabel = "Seatbelt";

    /// <summary>The doctor's first row (2026-12-04, out of the heading): <c>🫧 Isolated</c> or <c>🦋 Unisolated</c>, the state in the label since 2026-12-24
    /// (the user's ask; "Isolation", the state a word in the value, until then), and the network and the police as glyphs after it
    /// (<see cref="DoctorIsolation"/>).</summary>
    public static string IsolationLabel(bool on) => on ? UI.ScreenPane.IsolationGlyph + " Isolated" : IsolationOffGlyph + " Unisolated";

    /// <summary>
    /// No container while isolation is on (reworded 2026-12-04, the user's wording; "none yet: one is made at the first isolated command" until
    /// then). Pinned.
    /// </summary>
    public const string NoContainerYet = "none: created at the first isolated command";

    /// <summary>
    /// No container while isolation is off (2026-12-04, the user's pick: "made at the first isolated command" is out of place when nothing runs
    /// isolated). Pinned.
    /// </summary>
    public const string NoContainer = "none";

    /// <summary>
    /// The hint under the isolation-on <see cref="NoContainerYet"/> line while <i>Shell policy</i> allows commands (2026-12-04, the user's ask; not
    /// with the policy off, where <c>/cmd</c> is refused and the probes' skip already says why). <c>echo hi</c> runs in every default shell. Its
    /// everyday home is the <i>Shell › Isolation</i> page's footer, as plain text. In the doctor it shows only when the probes couldn't make the
    /// container (they run first and make it), so there its click (<see cref="ContainerTryCommand"/>) is a retry; the user's pick (2026-12-04) is
    /// to keep it there, so don't "fix" its rare showing. Pinned.
    /// </summary>
    public const string ContainerTryHint = "try: /cmd " + ContainerTryLine;

    /// <summary>The shell line <see cref="ContainerTryHint"/> names and <c>/shell doctor --try</c> runs through <c>/cmd</c>.</summary>
    public const string ContainerTryLine = "echo hi";

    /// <summary><c>/shell doctor</c>'s option that runs <see cref="ContainerTryLine"/> through <c>/cmd</c> first (2026-12-04, the user's pick). Pinned.</summary>
    public const string TryFlag = "--try";

    /// <summary>What a click on the doctor's <see cref="ContainerTryHint"/> line runs (2026-12-04, the user's pick): the try, then the doctor again. Pinned.</summary>
    public const string ContainerTryCommand = Word + " " + DoctorWord + " " + TryFlag;

    /// <summary>Headless, for <c>/shell doctor --try</c>: headless has no <c>/cmd</c> (2026-12-04). Pinned.</summary>
    public const string HeadlessTryError = "headless runs no /cmd: use /shell doctor";

    /// <summary>The Mac's one status line. Pinned.</summary>
    public const string SeatbeltStatus = "the app's home, credential folders and Docker denied";

    /// <summary>
    /// The purge line under a leftover container while isolation is off (2026-12-03, the user's ask; until then a dim hint, "/shell isolation purge
    /// removes the container and its caches"): <c>🗑️ purge the container (/shell isolation purge)</c>, a button in the screen's doctor
    /// (<see cref="PurgeLine"/>). The glyph also leads the <i>Shell › Isolation</i> page's <c>🗑️ purge</c> button, one space after it. Pinned.
    /// </summary>
    public const string PurgeGlyph = "🗑️";
    public const string PurgeLabel = "purge the container";
    public const string PurgeCommand = "/shell isolation purge";
    public const string PurgeLineText = PurgeGlyph + " " + PurgeLabel + " (" + PurgeCommand + ")";

    /// <summary>
    /// A holder that is another copy (the only kind listed since 2026-12-02; this copy's own line went): <c>pid 18244</c> since 2026-12-04 (the
    /// user's ask: the <see cref="HoldersLabel"/> already says what it is; <c>another copy (pid 18244)</c> until then). Pinned.
    /// </summary>
    public static string HolderPid(int pid) => string.Create(CultureInfo.InvariantCulture, $"pid {pid}");

    /// <summary>A grant's state. Pinned.</summary>
    public const string GrantOk = "ok";

    /// <summary>A grant's access column: modify on the working folder, read and run on a read folder.</summary>
    public const string GrantWrite = "write";
    public const string GrantRead = "read";

    /// <summary>No grants in the record.</summary>
    public const string NoGrants = "none";

    /// <summary>A grant no one wants, waiting on a running job. Pinned.</summary>
    public const string GrantPending = "pending removal";

    // ── The doctor ───────────────────────────────────────────────────────────

    /// <summary>The doctor's heading title. Pinned.</summary>
    public static readonly string DoctorTitle = TranscriptHeadings.Title("SHELL DOCTOR");

    /// <summary>The check's heading title. Pinned.</summary>
    public static readonly string CheckTitle = TranscriptHeadings.Title("SHELL CHECK");

    /// <summary>The env's heading title. Pinned.</summary>
    public static readonly string EnvTitle = TranscriptHeadings.Title("SHELL ENV");

    /// <summary>The reports' plain headings (the page's, headless's), beside the titles (2026-12-03, the review's #16). Pinned.</summary>
    public const string DoctorHeading = "Shell doctor";
    public const string CheckHeading = "Shell check";
    public const string EnvHeading = "Shell env";

    /// <summary><c>/shell env</c>'s heading word while isolation supplies variables. Pinned.</summary>
    public const string EnvIsolated = "isolated";

    /// <summary>The plain headings' glyph (the page, headless).</summary>
    public const string ReportGlyph = "🐚";

    /// <summary>
    /// The value of the doctor's <see cref="IsolationLabel"/> row (2026-12-24, the user's ask: one row, glyphs only): the network's glyph
    /// (<see cref="IsolationNetworks.Glyph"/>) while isolated, as it is the container's, then <paramref name="police"/> (<see cref="DoctorPolice"/>; null
    /// leaves it out): <c>🏡 · 🕵️ · 🚧 🤐 📜 🛢️ 🏛️</c>. Empty with neither. The police had a <c>🚔 Police</c> row of its own from 2026-12-04 until then, and
    /// the state was a word here. Pure.
    /// </summary>
    public static string DoctorIsolation(bool isolation, IsolationNetwork network, string? police = null) =>
        string.Join(Separator, new[] { isolation ? IsolationNetworks.Glyph(IsolationNetworks.Name(network)) : null, police }.Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>
    /// The police's part of the doctor's first row (2026-12-04, the user's pick of three: glyphs): the mode as the toolbar wears it (👮 patrol, 🕵️
    /// detective; its word went on 2026-12-24, the user's ask), then the glyph of each jurisdiction in force in the checklist's order
    /// (<see cref="PoliceJurisdictionGlyphs"/>), one switched off left out: <c>👮 · 🚧 📜 🤐 🏛️</c>. Off is <c>🥷</c> alone, nothing being checked. Pure.
    /// </summary>
    public static string DoctorPolice(bool police, bool watch, bool watchHere, IReadOnlyList<PoliceJurisdiction> inForce)
    {
        ArgumentNullException.ThrowIfNull(inForce);
        if (!police)
        {
            return App.ChatScreen.NinjaToolGlyph;
        }

        string glyph = PoliceMode(police, watch, watchHere) == PoliceDetective ? App.ChatScreen.WatchToolGlyph : App.ChatScreen.PoliceToolGlyph;
        return glyph + Separator + string.Join(" ", inForce.Select(which => PoliceJurisdictionGlyphs[(int)which]));
    }

    /// <summary>
    /// Isolation off (2026-12-02, the user's pick, "freedom": out of the bubble, free of the cocoon). The toolbar's Isolation item, its row and picker,
    /// and the doctor's heading wear it (the upper rule's 🫧 went on 2026-12-02). Two cells, emoji by default (no selector).
    /// </summary>
    public const string IsolationOffGlyph = "🦋";

    /// <summary>
    /// Shell isolation's state in words (2026-12-04, the user's ask: not a bare on or off): <c>isolated</c> or <c>unisolated</c>, after 🫧 or 🦋 on its
    /// picker, its settings row and their notices, and the toolbar's note (the doctor's row has its own label, <see cref="IsolationLabel"/>). <c>/shell isolation on|off</c> keeps its words. Pinned.
    /// </summary>
    public static string IsolationState(bool on) => on ? IsolatedWord : UnisolatedWord;

    /// <summary><see cref="IsolationState"/>'s words. Pinned.</summary>
    public const string IsolatedWord = "isolated";

    /// <inheritdoc cref="IsolatedWord"/>
    public const string UnisolatedWord = "unisolated";

    /// <summary>The parts' separator.</summary>
    public const string Separator = " · ";

    /// <summary>A tool not found on the PATH. Pinned.</summary>
    public const string DoctorNotFound = "not found";

    /// <summary>A tool reachable through a read folder. Pinned.</summary>
    public const string DoctorViaReadFolder = "via an isolation folder";

    /// <summary>A tool inside the working folder. Pinned.</summary>
    public const string DoctorViaWorkingFolder = "in the working folder";

    /// <summary>
    /// A tool under a Program Files folder, or under Windows' own folders, that isolated commands may read (2026-12-03, the user's ask: every
    /// allowed tool says how it's allowed). Pinned.
    /// </summary>
    public const string DoctorInProgramFiles = "in Program Files";
    public const string DoctorInSystemFolder = "in a system folder";

    /// <summary>A Store <c>pwsh</c> an isolated command runs as Windows PowerShell 5.1. Pinned.</summary>
    public const string DoctorStoreFallback = "runs as Windows PowerShell 5.1 isolated";

    /// <summary>
    /// With isolation off on Windows (2026-12-03, the user's picks): the doctor writes and starts things as you, and each row's note says what
    /// isolation would do: <c>isolated: would run, via an isolation folder</c>, <c>isolated: wouldn't run</c>, <c>isolated: would write</c>. Pinned.
    /// </summary>
    public static string DoctorIsolatedWouldRun(string note) =>
        note == DoctorStoreFallback ? DoctorIsolatedAsPowerShell51 : note.Length == 0 ? "isolated: would run" : "isolated: would run, " + note;

    public const string DoctorIsolatedAsPowerShell51 = "isolated: would run as Windows PowerShell 5.1";
    public const string DoctorIsolatedWouldNotRun = "isolated: wouldn't run";
    public const string DoctorIsolatedWouldWrite = "isolated: would write";
    public const string DoctorIsolatedWouldNotWrite = "isolated: wouldn't write";

    /// <summary>
    /// The line under a started tool (2026-12-03, the user's ask): <c>ran -NoProfile …</c>, or <c>tried --version</c> when it failed; the program
    /// (its file name alone) only when it isn't the row's (the Store's pwsh runs as <c>powershell.exe</c>). Pinned.
    /// </summary>
    public static string DoctorRan(string? program, string arguments, bool ran) =>
        (ran ? "ran " : "tried ") + (program is { Length: > 0 } ? program + " " : "") + arguments;

    /// <summary>The file a write probe wrote, or tried to (2026-12-03, the user's ask): <c>wrote .neon-doctor-…</c> / <c>tried .neon-doctor-…</c>. Pinned.</summary>
    public static string DoctorWrote(string file, bool wrote) => (wrote ? "wrote " : "tried ") + file;

    /// <summary>
    /// The line under <see cref="DoctorWrote"/>'s <c>wrote</c> (2026-12-04, the user's ask: the write and the delete each a line, the delete only
    /// after a write): <c>deleted it</c>, or <c>couldn't delete it</c> (a warning: the probe file is left in the folder).
    /// </summary>
    public static string DoctorDeleted(bool deleted) => deleted ? "deleted it" : "couldn't delete it";

    /// <summary>The probes' skip while Shell policy is off (2026-12-01): no shell command runs, so nothing is granted for them. Pinned.</summary>
    public const string DoctorProbesPolicyOff = "skipped: Shell policy is off, so no shell command runs";

    /// <summary>
    /// The probes' skip on Windows while isolation is off. Pinned. "skipped: they run in the container, and isolation is off" until 2026-12-03
    /// (the user's call: the inside write and the tools now run as you, so the line names what it skips).
    /// </summary>
    public const string DoctorProbesSkipped = "skipped: outside and the network probes run in the container, and isolation is off";

    /// <summary>The probes' skip with no backend here. Pinned.</summary>
    public const string DoctorProbesNoBackend = "skipped: this system has no shell isolation";

    /// <summary>A program whose folder isolated commands can't read: the fix, short.</summary>
    public const string DoctorNeedsFolder = "add its folder to Shell › Isolation folders";

    /// <summary>A program in a Program Files folder with its own permissions: the icacls line goes under it.</summary>
    public const string DoctorNeedsAdmin = "run in an admin terminal";   // "needs an administrator once:" until 2026-12-02, "needs administrator" until 2026-12-03 (the user's wording: say what to do)

    /// <summary>A Store install (an execution alias).</summary>
    public const string DoctorStoreApp = "installed from the Store: use the regular installer's copy";

    /// <summary>An MSYS2 or Cygwin program (Git Bash and its tools).</summary>
    public const string DoctorMsys = "runs on MSYS2, which can't start isolated";

    /// <summary>The isolation line of <c>/shell check</c> when the working folder itself is refused.</summary>
    public static string CheckFolderRefused(string reason) => "the working folder: " + reason;

    /// <summary>The isolation line when isolation is on and can't be had here.</summary>
    public static string CheckIsolationUnavailable(string why) => "not available here: " + why;

    /// <summary>The isolation line when an entry of the hosts list can't be read (2026-12-25, the review's #4). Pinned.</summary>
    public static string CheckHostsUnreadable(string problem) => problem + "; fix it in /shell isolation hosts";

    /// <summary>The isolation line while Windows Firewall doesn't hold <c>hosts</c> to its hosts, and what helps (2026-12-25, the review's #4). Pinned.</summary>
    public static string CheckFirewallRefused(FirewallState state) =>
        FirewallReason(state) + (state == FirewallState.RulesDiffer ? "; set them in /shell isolation hosts" : "");

    /// <summary>The isolation line while a prompt to remove <c>hosts</c>'s rules is open (2026-12-25). Pinned.</summary>
    public const string CheckRulesGoing = "the administrator prompt that removes the firewall rules is still open; answer it first";

    /// <summary>The spinner while <c>/shell check</c> reads the firewall's rules. Pinned.</summary>
    public const string CheckingFirewallLabel = "checking Windows Firewall";

    /// <summary>A program's isolation line when it is refused: <c>node.exe: add its folder …</c>.</summary>
    public static string CheckProgramRefused(string program, string note) => program + ": " + note;

    /// <summary>The isolation line of <c>/shell check</c> when isolation is off.</summary>
    public const string CheckIsolationOff = "off: runs with your own permissions";

    public const string ProbesLabel = "probes";
    /// <summary>
    /// The working folder's row and the outside write's (2026-12-03, the user's asks: "folder" and "write" until then; the access column already
    /// says <c>write</c>, and the two rows read as a pair, inside first).
    /// </summary>
    public const string InsideLabel = "inside";
    public const string OutsideLabel = "outside";
    public const string LoopbackLabel = "loopback";
    public const string InternetLabel = "internet";
    public const string LanLabel = "lan";

    /// <summary>A listed host's row under <c>hosts</c> (2026-12-24, the user's ask), one for each. Pinned.</summary>
    public const string HostLabel = "host";

    /// <summary>
    /// A Mac's one network row of <c>/shell doctor</c> (2026-12-18, the Mac pass's 17.1, the user's pick): Seatbelt can't tell the internet from the
    /// local network, so <c>internet</c>, <c>lan</c> and <c>both</c> all allow it and <c>none</c> blocks it. Pinned.
    /// </summary>
    public const string MacNetLabel = "network";

    /// <summary>
    /// The inside write's failure, the inside row's note (2026-12-03, plan reactive-taco item #7: the inside write folds into the folder row, so its
    /// pass needs no words). Pinned. "writing inside failed" until later on 2026-12-03 (the row's label says inside now).
    /// </summary>
    public const string ProbeWriteInsideFailed = "the write failed";

    /// <summary>
    /// The outside write's pass and failure. Pinned. "outside is refused" and "outside landed (deleted again)" until 2026-12-03 (the row is
    /// labeled outside now).
    /// </summary>
    public const string ProbeWriteOutside = "refused";
    public const string ProbeWriteOutsideLanded = "landed (deleted again)";

    /// <summary>The loopback probe's pass and failure. Pinned.</summary>
    public const string ProbeLoopbackRefused = "refused";
    public const string ProbeLoopbackReached = "reached, but isolation refuses loopback";   // "reached a local listener" until 2026-12-03 (item #4: the row shows the target)

    /// <summary>A network probe the mode allows, and it got through (2026-12-02; the target on the row since 2026-12-03, item #4). Pinned.</summary>
    public const string ProbeNetReached = "reached";

    /// <summary>A network probe the mode should block, and it got through: isolation leaked. Pinned.</summary>
    public const string ProbeNetReachedBlocked = "reached, but Shell › Isolation network blocks it";

    /// <summary>
    /// The router reached where only a network marked Private is closed (2026-12-26, the review's #15): isolation did what Windows' own rule says, and the
    /// network's mark is what to change. Pinned.
    /// </summary>
    public const string ProbeNetNotPrivate = "reached: Windows doesn't mark this network Private, so it counts as the internet";

    /// <summary>A network probe the mode blocks, and it was blocked. Pinned.</summary>
    public const string ProbeNetBlocked = "blocked";

    /// <summary>A network probe the mode allows that got no answer, though the app reached the same target. Pinned.</summary>
    public const string ProbeNetBlockedAllowed = "blocked, but Shell › Isolation network allows it";

    /// <summary>
    /// The router blocked under <c>lan</c> (2026-12-26, the last-10 review's #90): it opens only a network Windows marks Private, so the network's mark is the
    /// first thing to look at. Pinned.
    /// </summary>
    public const string ProbeNetBlockedNotPrivate = "blocked: lan opens only a network Windows marks Private";

    /// <summary>The internet probe's skip: the app itself got no answer, so nothing can be judged. Pinned.</summary>
    public const string ProbeNetAppNoAnswer = "skipped: no answer from the app either";

    /// <summary>A network probe that ran but printed neither verdict (stopped, or its PowerShell failed; the log says which). Pinned.</summary>
    public const string ProbeNetNoVerdict = "the probe gave no verdict (the log says why)";

    /// <summary>The local network probe's skip with no default gateway. Pinned.</summary>
    public const string ProbeNetNoRouter = "skipped: no router found";

    /// <summary>The local network probe's skip when the router answers none of the ports the app tries. Pinned.</summary>
    public const string ProbeNetAllListed = "skipped: Shell › Isolation hosts lists every port the router answered";   // hosts (2026-12-24): only an unlisted one proves the rules

    /// <summary>The router answered none of the ports tried. Pinned.</summary>
    public const string ProbeNetRouterSilent = "skipped: the router answered none of ports 53, 80 and 443";

    /// <summary>A listed host the app reaches and the container doesn't. Pinned.</summary>
    public const string ProbeHostBlocked = "blocked, but Shell › Isolation hosts lists it";

    /// <summary>A listed range: which of its machines should answer isn't known. Pinned.</summary>
    public const string ProbeHostRange = "skipped: a range, no single machine to try";

    /// <summary>A host listed with no port that answers the app on none of the ports tried. Pinned.</summary>
    public const string ProbeHostSilent = "skipped: it answered none of ports 53, 80 and 443";

    /// <summary>The hosts past <see cref="ShellDoctor.HostProbes"/>. Pinned.</summary>
    public static string ProbeHostsMore(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} more not tried");

    /// <summary>A listed host as its row names it, the user's own note after it as the router's is: <c>192.168.1.20:5432 (Postgres)</c>. Pinned.</summary>
    public static string HostTarget(string target, string note) => note.Length == 0 ? target : target + " (" + note + ")";

    /// <summary>How the local network probe's row names its target: <c>192.168.1.1:53 (router)</c> (2026-12-03, item #4: the value first). Pinned.</summary>
    public static string RouterTarget(string address, int port) => string.Create(CultureInfo.InvariantCulture, $"{address}:{port} (router)");

    /// <summary>The router's row when it answered none of the ports: its address alone, dim. Pinned.</summary>
    public static string RouterAddress(string address) => address + " (router)";

    /// <summary>A network probe's access word (2026-12-03, plan reactive-taco item #4). Pinned.</summary>
    public const string ConnectAccess = "connect";

    /// <summary>A tool row's access word when the doctor started it (2026-12-03, the user's ask: a row that runs something says so). Pinned.</summary>
    public const string ExecAccess = "exec";

    /// <summary>
    /// The checklist's state words (2026-12-03, plan reactive-taco item #1): <c>no</c> where the access is refused, <c>ran</c> for a tool started in
    /// the container, <c>failed</c> for one that didn't start or answer (<see cref="GrantOk"/> is a judged pass). Pinned.
    /// </summary>
    public const string StateNo = "no";
    public const string StateRan = "ran";
    public const string StateFailed = "failed";

    /// <summary>A tool started in the container that didn't end within its time. Pinned.</summary>
    public const string DoctorToolNoAnswer = "no answer in 5 s";

    /// <summary>A tool that ended with an error and printed nothing. Pinned.</summary>
    public static string DoctorToolExited(int code) => string.Create(CultureInfo.InvariantCulture, $"exited with code {code}");

    /// <summary>A probe that couldn't run, and why. Pinned.</summary>
    public static string ProbeNotRun(string why) => "couldn't run: " + why;

    /// <summary>The spinner while the probes run. Pinned.</summary>
    public const string ProbingLabel = "probing the container";

    /// <summary>The spinner while isolation is off and the doctor writes inside and starts the tools as you (2026-12-03). Pinned.</summary>
    public const string CheckingUnisolatedLabel = "checking the folder and the tools";

    // ── The check ────────────────────────────────────────────────────────────

    public const string CheckLineLabel = "line";
    public const string CheckPoliceLabel = "police";
    public const string CheckPolicyLabel = "policy";
    public const string CheckIsolationLabel = "isolation";

    /// <summary>The check's outcomes, at the heading's right edge. Pinned.</summary>
    public const string OutcomeRuns = "would run";
    public const string OutcomeAsks = "would ask you";
    public const string OutcomeRefused = "refused";

    /// <summary>The police passed, with every jurisdiction in force (<see cref="CheckPoliceOkFor"/>'s full form). Pinned.</summary>
    public const string CheckPoliceOk = "no forbidden string, no path outside";

    /// <summary>
    /// The police passed (2026-12-04, the jurisdiction): <c>no path outside</c>, led by <c>no forbidden string, </c> while the strings are checked,
    /// then <c> · strings, databases off</c> naming what isn't, so a pass isn't read as covering them. Pinned.
    /// </summary>
    public static string CheckPoliceOkFor(bool strings, IReadOnlyList<PoliceJurisdiction> off)
    {
        ArgumentNullException.ThrowIfNull(off);
        string ok = strings ? CheckPoliceOk : "no path outside";
        return off.Count == 0 ? ok : ok + Separator + string.Join(", ", off.Select(JurisdictionWord)) + " off";
    }

    /// <summary>The police are off. Pinned.</summary>
    public const string CheckPoliceOff = "off: nothing is checked";

    /// <summary>The policy's lines. Pinned.</summary>
    public const string CheckPolicyOff = "off: no shell command runs";
    public const string CheckPolicyYolo = "yolo: runs unasked";
    public const string CheckPolicyAllowed = "ask: every command is on the allowed list";
    public static string CheckPolicyAsks(string prefix) => $"ask: \"{prefix}\" isn't on the allowed list";
    public static string CheckPolicyHeadless(string prefix) => $"ask: \"{prefix}\" isn't on the allowed list, and headless can't ask";

    /// <summary>The isolation line's pass. Pinned.</summary>
    public static string CheckIsolationOk(string program) => program + " runs isolated";

    // ── The env ──────────────────────────────────────────────────────────────

    public const string WithheldLabel = "Withheld";
    public const string SetLabel = "Set";
    public const string IsolatedLabel = "Isolated";
    public const string KeptLabel = "Kept";

    /// <summary>A withheld variable's value. Pinned.</summary>
    public const string ValueNeverShown = "value never shown";

    /// <summary>No withheld variable set now. Pinned.</summary>
    public const string NoneSet = "none set";

    /// <summary>The isolated group before a container exists. Pinned.</summary>
    public const string SetAtFirstIsolated = "set at the first isolated command";

    /// <summary>A kept tool variable's note. Pinned.</summary>
    public const string KeptNote = "yours, inside the working folder";

    /// <summary>The env's right part: <c>2 withheld · 13 set · 11 isolated</c>. Pinned.</summary>
    public static string EnvRight(int withheld, int set, int isolated) =>
        string.Create(CultureInfo.InvariantCulture, $"{withheld} withheld{Separator}{set} set") + (isolated > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Separator}{isolated} isolated") : "");

    /// <summary>The line spelling out the container's folder once: <c>(…\AC is C:\…\AC)</c>. Pinned.</summary>
    public static string ContainerFolderNote(string shortForm, string full) => $"({shortForm} is {full})";

    // ── Lines ────────────────────────────────────────────────────────────────

    /// <summary>The report lines' left margin, the banner's.</summary>
    public const string ReportMargin = "  ";

    /// <summary>A mark's glyph.</summary>
    public static string MarkGlyph(ShellMark mark) => mark switch
    {
        ShellMark.Good => "✓",
        ShellMark.Bad => "✗",
        ShellMark.Ask => "?",
        _ => "–",
    };

    /// <summary>A mark's style: <c>/bench</c>'s colors (<c>BenchText.MarkStyle</c>), ✓ good, ✗ the warning color, ? and – dim.</summary>
    public static Style MarkStyle(ShellMark mark) => mark switch
    {
        ShellMark.Good => Theme.GoodText,
        ShellMark.Bad => Theme.WarnText,
        _ => Theme.DimText,
    };

    /// <summary>
    /// A check's line: <c>  – probes      skipped: Shell policy is off, so no shell command runs</c>, the label padded to <paramref name="labelCells"/>, the detail
    /// dim when <paramref name="dimDetail"/> (a skip, a not found). The detail starts in the ⧉ column (2026-12-04, the user's pick: "all flush";
    /// past the ⧉ column's blanks with <paramref name="copyGlyphs"/> from 2026-12-02 until then), so <paramref name="copyGlyphs"/> changes nothing
    /// here now; the plain text is the same either way. Pure; the colors are taken now.
    /// </summary>
    public static ShellReportLine CheckLine(ShellMark mark, string label, int labelCells, string detail, bool dimDetail = false, bool copyGlyphs = false)
    {
        _ = copyGlyphs;
        string glyph = MarkGlyph(mark);
        string padded = TextCells.Cell(label, labelCells);
        string markup = ReportMargin + Theme.StyleMarkup(MarkStyle(mark), glyph) + " " + Markup.Escape(padded) + "  "
            + (dimDetail ? Theme.StyleMarkup(Theme.DimText, detail) : Markup.Escape(detail));
        return new ShellReportLine(_ => markup, ReportMargin + glyph + " " + padded + "  " + detail, mark == ShellMark.Bad);
    }

    /// <summary>A line under a check's detail, lined up with it (the icacls command under its sentence). Pure.</summary>
    public static ShellReportLine UnderLine(int labelCells, string text, bool warning = false)
    {
        string indent = ReportMargin + new string(' ', 2 + labelCells + 2);
        string markup = indent + Markup.Escape(text);
        return new ShellReportLine(_ => markup, indent + text, warning);
    }

    /// <summary>
    /// A fact's line: the label padded to <paramref name="labelCells"/> (blank under the first of a group), then the columns, each but the last
    /// padded to its width; the last dim when <paramref name="dimLast"/>, the line a warning when <paramref name="warning"/>. The first column
    /// starts in the ⧉ column, where a copying row's ⧉ starts (2026-12-04, the user's pick: "all flush"; past the ⧉ column's blanks with
    /// <paramref name="copyGlyphs"/> from 2026-12-02 until then), so <paramref name="copyGlyphs"/> changes nothing here now. Pure.
    /// </summary>
    public static ShellReportLine FactLine(string label, int labelCells, IReadOnlyList<string> columns, IReadOnlyList<int> widths, bool dimLast = false, bool warning = false,
        bool copyGlyphs = false)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(widths);
        _ = copyGlyphs;
        var plain = new System.Text.StringBuilder(ReportMargin).Append(TextCells.Cell(label, labelCells));
        var markup = new System.Text.StringBuilder(ReportMargin).Append(Markup.Escape(TextCells.Cell(label, labelCells)));
        for (int i = 0; i < columns.Count; i++)
        {
            bool last = i == columns.Count - 1;
            string cell = last || i >= widths.Count ? columns[i] : TextCells.Cell(columns[i], widths[i]);
            string sep = i == 0 ? "" : "  ";
            plain.Append(sep).Append(cell);
            markup.Append(sep).Append(last && dimLast ? Theme.StyleMarkup(Theme.DimText, cell)
                : last && warning ? Theme.StyleMarkup(Theme.WarnText, cell)
                : Markup.Escape(cell));
        }

        string text = plain.ToString().TrimEnd();
        string marked = markup.ToString();
        return new ShellReportLine(_ => marked, text, warning);
    }

    // ── The doctor's path rows (2026-12-01, plan purrfect-sleeping-plum item #5) ──────────────────────────

    /// <summary>
    /// The cells a doctor's path column takes at <paramref name="width"/>: its longest path, or what the row leaves after its
    /// <paramref name="lead"/> and <paramref name="trailing"/> cells and one spare cell (the ⧉ a fallback font draws wider), never under 8. Pure.
    /// </summary>
    public static int DoctorPathCells(int width, int lead, int longest, int trailing) => Math.Max(8, Math.Min(longest, width - 1 - lead - trailing));

    /// <summary>
    /// A doctor row's path in its column, laid out per width (2026-12-01, the user's ask: the full path, copied with a click). With
    /// <paramref name="copyGlyphs"/> the dim ⧉ and a blank come first when the row copies (2026-12-02, the user's ask: the ⧉ before the value,
    /// one column of them per block); a row that copies nothing starts its value where the ⧉ would be (2026-12-04, the user's pick: "all flush";
    /// two blanks in its place until then). Then the path, cut in the middle only when the column can't hold it and padded only when
    /// <paramref name="extra"/> follows after two blanks. Pure.
    /// </summary>
    public static Func<int, string> DoctorPathMarkup(string lead, string path, bool dimPath, bool copies, Func<int, int> pathCellsAt, bool copyGlyphs, string extra = "")
    {
        return width =>
        {
            int cells = pathCellsAt(width);
            string shown = ShortPath(path, cells);
            if (extra.Length > 0)
            {
                shown = TextCells.Cell(shown, cells);
            }

            string glyph = copyGlyphs && copies ? Theme.StyleMarkup(Theme.DimText, CopyLead) : "";
            return lead + glyph + (dimPath ? Theme.StyleMarkup(Theme.DimText, shown) : Markup.Escape(shown)) + (extra.Length > 0 ? "  " + extra : "");
        };
    }

    /// <summary>The ⧉ and its blank before a doctor value (<c>⧉ </c>, 2026-12-02, the user's ask).</summary>
    public const string CopyLead = UI.CodeFoldText.CopyGlyph + " ";

    /// <summary>The ⧉ column's cells before a doctor value (<see cref="CopyLead"/>), or none without the glyphs.</summary>
    public static int CopyLeadCells(bool copyGlyphs) => copyGlyphs ? TextCells.Width(CopyLead) : 0;

    /// <summary>
    /// Blanks as wide as the ⧉ column, for a note under a path (it starts under the path's text), or none without the glyphs. Since 2026-12-04
    /// (the user's pick: "all flush") a value that copies nothing no longer takes them: it starts in the ⧉ column.
    /// </summary>
    public static string CopyLeadPad(bool copyGlyphs) => new(' ', CopyLeadCells(copyGlyphs));

    /// <summary>
    /// A doctor row's note on its own line under the row (2026-12-01, the user's ask and pick: the tree look), at the path column:
    /// <c>└ via an isolation folder</c>, dim, or in the warning color for a fix (<paramref name="warning"/>, the page's warning too). Copies nothing.
    /// With <paramref name="copyGlyphs"/> the markup's └ moves past the ⧉ column (2026-12-02), so the note still starts under its path; the
    /// plain text is unchanged. With <paramref name="action"/> as well (2026-12-03, plan reactive-taco item #2, the user's picks: a plain
    /// <c>+</c> at the note's front, the whole note the button) the markup reads <c>└ + add its folder …</c> and a click runs the action; the
    /// plain text (headless, the page) is the bare note. Pure.
    /// </summary>
    public static ShellReportLine DoctorNoteLine(int pathColumn, string note, bool warning, bool copyGlyphs = false, string? action = null)
    {
        string indent = new(' ', pathColumn);
        string text = Bench.BenchText.TreeLast + note;
        bool button = copyGlyphs && action is not null;
        string markup = indent + CopyLeadPad(copyGlyphs) + Theme.StyleMarkup(warning ? Theme.WarnText : Theme.DimText, button ? Bench.BenchText.TreeLast + AddGlyph + note : text);
        return new ShellReportLine(_ => markup, indent + text, warning, Action: button ? action : null);
    }

    /// <summary>
    /// A note that copies a path (2026-12-13, <c>/comfy doctor --try</c>'s picture): <c>└ ⧉ &lt;path&gt;</c> at <paramref name="noteColumn"/>, the └
    /// kept (unlike <see cref="DoctorCommandLine"/>, which puts the ⧉ in its place), the ⧉ dim with <paramref name="copyGlyphs"/>, the path cut
    /// in the middle to the width; it copies the whole path. The plain text is <c>└ &lt;path&gt;</c>. Pure.
    /// </summary>
    public static ShellReportLine DoctorCopyNoteLine(int noteColumn, string path, bool copyGlyphs)
    {
        ArgumentNullException.ThrowIfNull(path);
        string indent = new(' ', noteColumn);
        int column = noteColumn + TextCells.Width(Bench.BenchText.TreeLast) + CopyLeadCells(copyGlyphs);
        string lead = indent + Theme.StyleMarkup(Theme.DimText, Bench.BenchText.TreeLast) + (copyGlyphs ? Theme.StyleMarkup(Theme.DimText, CopyLead) : "");
        return new ShellReportLine(
            width => lead + Markup.Escape(ShortPath(path, Math.Max(8, width - 1 - column))),
            indent + Bench.BenchText.TreeLast + path, Copy: path);
    }

    /// <summary>The doctor's add button before a note (2026-12-03, the user's pick: a plain <c>+</c>, ➕ until then), with its blank.</summary>
    public const string AddGlyph = "+ ";

    /// <summary>
    /// A fix's command under its note, at the note's text (2026-12-01): the command cut in the middle only when the width can't hold it; it
    /// copies the whole command. With <paramref name="copyGlyphs"/> the note sits past the ⧉ column and the dim ⧉ under its └ (2026-12-02,
    /// the user's ask: the ⧉ before the value), the command after it, still at the note's text; the plain text is unchanged. Pure.
    /// </summary>
    public static ShellReportLine DoctorCommandLine(int pathColumn, string command, bool copyGlyphs)
    {
        int tree = TextCells.Width(Bench.BenchText.TreeLast);
        string indent = new(' ', pathColumn + tree);
        int column = pathColumn + CopyLeadCells(copyGlyphs) + tree;
        string lead = copyGlyphs ? new string(' ', pathColumn + CopyLeadCells(copyGlyphs)) + Theme.StyleMarkup(Theme.DimText, TextCells.Cell(CopyLead, tree)) : indent;
        return new ShellReportLine(
            width => lead + Markup.Escape(ShortPath(command, Math.Max(8, width - 1 - column))),
            indent + command, true, command);
    }

    /// <summary>
    /// The line under a started tool (2026-12-03, the user's ask): <c>└ ran …</c> dim at the note column, as <see cref="DoctorNoteLine"/> draws a
    /// note, the text cut in the middle only when the width can't hold it (the raw text cut first, then styled, which escapes it). Copies nothing;
    /// the plain text holds the whole line, the same with or without <paramref name="copyGlyphs"/>. Pure.
    /// </summary>
    public static ShellReportLine DoctorRanLine(int pathColumn, string text, bool copyGlyphs)
    {
        string indent = new(' ', pathColumn);
        int column = pathColumn + CopyLeadCells(copyGlyphs) + TextCells.Width(Bench.BenchText.TreeLast);
        string lead = indent + CopyLeadPad(copyGlyphs);
        return new ShellReportLine(
            width => lead + Theme.StyleMarkup(Theme.DimText, Bench.BenchText.TreeLast + ShortPath(text, Math.Max(8, width - 1 - column))),
            indent + Bench.BenchText.TreeLast + text);
    }

    /// <summary>
    /// A dim line at the facts' value column (the container folder's note, the doctor's <see cref="ContainerTryHint"/>), in the ⧉ column
    /// (2026-12-04, the user's pick: "all flush"; past the ⧉ column's blanks with <paramref name="copyGlyphs"/> from 2026-12-02 until then). With
    /// <paramref name="copyGlyphs"/> (the screen's pane) and <paramref name="action"/> a click runs the action (2026-12-04, the try hint); the plain
    /// text is the same either way. Pure.
    /// </summary>
    public static ShellReportLine DimFactLine(int labelCells, string text, bool copyGlyphs = false, string? action = null)
    {
        string indent = ReportMargin + new string(' ', labelCells);
        string markup = indent + Theme.StyleMarkup(Theme.DimText, text);
        return new ShellReportLine(_ => markup, indent + text, Action: copyGlyphs ? action : null);
    }

    /// <summary>
    /// The purge line at the facts' value column (2026-12-03, the user's ask, in place of the dim hint): the 🗑️ (never dimmed: dimming a color
    /// emoji does nothing), the label in the body color and the command dim (since 2026-12-04, the user's ask: the whole line is the button, so
    /// the command is only a reminder; in <c>/help</c>'s command color until then). It starts in the ⧉ column (2026-12-04, the user's pick: "all
    /// flush"). With <paramref name="copyGlyphs"/> (the screen's pane) a click runs <see cref="PurgeCommand"/>, which asks first; the plain text
    /// (headless, the page) ends with <see cref="PurgeLineText"/> either way. Since 2026-12-04 (the user's ask) a child of the container's row,
    /// as its folder is: a dim └ first, past the ⧉ column as a note's, so it opens at the └ (<c>ScreenPane.TryHitRowAction</c>). Pure.
    /// </summary>
    public static ShellReportLine PurgeLine(int labelCells, bool copyGlyphs = false)
    {
        string indent = ReportMargin + new string(' ', labelCells);
        string markup = indent + CopyLeadPad(copyGlyphs) + Theme.StyleMarkup(Theme.DimText, Bench.BenchText.TreeLast) + Markup.Escape(PurgeGlyph) + " "
            + Theme.StyleMarkup(Theme.Body, PurgeLabel) + Theme.StyleMarkup(Theme.DimText, " (" + PurgeCommand + ")");
        return new ShellReportLine(_ => markup, indent + Bench.BenchText.TreeLast + PurgeLineText, Action: copyGlyphs ? PurgeCommand : null);
    }

    /// <summary>The plain heading: <c>🐚 Shell doctor · powershell · D:\repo</c>.</summary>
    public static string PlainHeading(string name, params string[] parts) =>
        ReportGlyph + " " + name + string.Concat(parts.Where(part => part.Length > 0).Select(part => Separator + part));

    /// <summary>
    /// <paramref name="path"/> in at most <paramref name="cells"/> cells, cut in the middle as the isolation page cuts it. Pure.
    /// </summary>
    public static string ShortPath(string path, int cells) => TextCells.Width(path) <= cells ? path : App.UsageText.CutMiddle(path, cells);
}
