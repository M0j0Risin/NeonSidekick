namespace NeonSidekick.Shell;

/// <summary>
/// The shell containment's sentences (2026-11-30, the shell sandboxing plan): the job limits' note, the admin drop, the descendant watch's stop
/// and the isolation's refusals, notices and the model's description. Pinned by <c>ShellTests</c>, beside the rest of <see cref="ShellText"/>.
/// </summary>
public static partial class ShellText
{
    // ── The job limits (§1) ──────────────────────────────────────────────────

    /// <summary>
    /// The note after a command's real exit header when a limit was reached: naming the limit so a false hit is easy to spot, never a stop
    /// (the command went on to exit by itself). Pinned.
    /// </summary>
    public static string LimitNote(ShellLimitHit hit) => hit switch
    {
        ShellLimitHit.Memory => "(hit the memory limit: allocations failed)",
        ShellLimitHit.Processes => "(hit the process limit: new processes failed to start)",
        _ => "(came within 64 MB of the memory limit: allocations may have failed)",
    };

    /// <summary>The short tail a state word gains for a limit: <c>, hit the memory limit</c>. Pinned.</summary>
    public static string LimitTail(ShellLimitHit? hit) => hit switch
    {
        null => "",
        ShellLimitHit.Processes => ", hit the process limit",
        _ => ", hit the memory limit",
    };

    // ── The admin drop (§3) ──────────────────────────────────────────────────

    /// <summary>The refusal when the app is elevated and the normal-user token couldn't be made: fail closed. Pinned.</summary>
    public static string CouldNotDropAdmin(string detail) =>
        $"Error: the app runs as administrator and couldn't start the command without admin rights ({detail}); it wasn't run. For an elevated prompt, the user can use /terminal (Ctrl+Alt+.)";

    /// <summary>The once-per-session line when an elevated app starts its first shell (Info, the transcript, headless's <c>[notice]</c>). Pinned.</summary>
    public const string AdminDroppedNote = "Shell commands run without admin rights, even though the app is elevated. For an elevated prompt, use /terminal (Ctrl+Alt+.)";

    // ── The descendant watch (§2) ────────────────────────────────────────────

    /// <summary>The state word for a command the watch stopped (2026-11-30). Pinned.</summary>
    public const string StoppedByPoliceWords = "stopped by the police";

    /// <summary><c>stopped by the police after 1.2 s (cmd): build.cmd</c>: the header for a command whose grandchild tripped the watch. Pinned.</summary>
    public static string StoppedHeader(string kind, TimeSpan elapsed, string label) =>
        $"{StoppedByPoliceWords} after {Elapsed(elapsed)} ({kind}): {label}";

    /// <summary><c>stopped by the police after 2.3 s (python): import os</c>: <see cref="StoppedHeader"/> for a script. Pinned.</summary>
    public static string ScriptStoppedHeader(string language, TimeSpan elapsed, string firstLine) =>
        $"{StoppedByPoliceWords} after {Elapsed(elapsed)} ({language}): {firstLine}";

    /// <summary>The user's 👮 line for a forbidden string the watch found in a program the command started: <c>forbidden string 'x' in cleanup.exe — stopped</c>. Pinned.</summary>
    public static string ForbiddenShown(string entry, string program, bool stopped) =>
        $"forbidden string '{entry}' in {program} — {(stopped ? "stopped" : "not run")}";

    /// <summary><see cref="ForbiddenLogLine(CommandRequest, string)"/> with the program the watch read it in. Pinned.</summary>
    public static string ForbiddenLogLine(CommandRequest request, string entry, string program)
    {
        ArgumentNullException.ThrowIfNull(request);
        return $"police: forbidden ('{entry}') in {program} — {request.Kind} {Quote(request.Command)}";
    }

    /// <summary>A shown line's "— not run" turned into "— stopped" (the program did start): the watch's twin of each family's 👮 line. Pinned.</summary>
    public static string Stopped(string shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        const string NotRun = " — not run";
        return shown.EndsWith(NotRun, StringComparison.Ordinal) ? shown[..^NotRun.Length] + " — stopped" : shown + " — stopped";
    }

    /// <summary>The watch's log line for each program a command starts, its line already redacted. Pinned.</summary>
    public static string WatchSawLogLine(string id, string program, string line) => $"{id}: started {program}: {line}";

    /// <summary>The watch's log line for a process it couldn't read (gone, refused, or an id another program reused). Pinned.</summary>
    public static string WatchUnreadLogLine(string id, int pid, string why) => $"{id}: process {N(pid)} unread ({why})";

    // ── Isolation (§4, §5) ───────────────────────────────────────────────────

    /// <summary>The tag every header and log line naming an isolated command's end gains. Pinned.</summary>
    public const string IsolatedTag = " · isolated";

    /// <summary><paramref name="text"/> with <see cref="IsolatedTag"/> when <paramref name="isolated"/>.</summary>
    public static string Tagged(string text, bool isolated) => isolated ? text + IsolatedTag : text;

    /// <summary>What <c>run_command</c> and <c>execute_code</c> tell the model while isolation is on, on Windows. Pinned.</summary>
    public const string IsolatedSentence = "It runs isolated: it can write only under the working directory and cannot reach local servers, Docker or files outside the folders it was given.";

    /// <summary><see cref="IsolatedSentence"/> on a Mac, where reads stay open: no reading clause, so the model is never told something false. Pinned.</summary>
    public const string IsolatedSentenceMac = "It runs isolated: it can write only under the working directory and cannot reach local servers or Docker.";

    /// <summary>
    /// The network clause after the isolated sentence (fifth gap review, pass 18), so a <c>pip install</c> under <c>none</c> fails with a reason
    /// the model can see: <c>none</c>, <c>internet</c> and <c>lan</c> each say theirs, <c>both</c> nothing; on a Mac only <c>none</c>, since
    /// Seatbelt can't split the other three. Pinned per system. <c>hosts</c> (2026-12-24) names its <paramref name="hosts"/>, never their notes:
    /// the first <see cref="HostsTold"/>, then how many more; none listed (or a list that can't be read) is no network. With <paramref name="internet"/>
    /// (2026-12-25, <i>Beyond this list</i>) it says so first, and none listed reads as <c>internet</c>.
    /// </summary>
    public static string IsolatedNetworkClause(IsolationNetwork mode, bool windows, IReadOnlyList<IsolationHost>? hosts = null, bool internet = false) => (mode, windows) switch
    {
        (IsolationNetwork.None, _) => " It has no network access.",
        (IsolationNetwork.Hosts, true) when hosts is { Count: > 0 } => (internet ? " It can reach the internet, but on the local network only " : " On the network it can reach only ")
            + string.Join(", ", hosts.Take(HostsTold).Select(host => host.Target))
            + (hosts.Count > HostsTold ? " and " + Count(hosts.Count - HostsTold) + " more" : "") + " (a port is TCP).",
        (IsolationNetwork.Hosts, true) when internet => IsolatedNetworkClause(IsolationNetwork.Internet, true),
        (IsolationNetwork.Hosts, _) => " It has no network access.",
        (IsolationNetwork.Internet, true) => " It can reach the internet but not a local network Windows marks Private.",   // 2026-12-26 (the review's #15): WSL's and a public Wi-Fi are open
        (IsolationNetwork.Lan, true) => " It can reach a local network Windows marks Private, but not the internet.",   // the mark: the last-10 review's #90
        _ => "",
    };

    /// <summary>How many of <c>hosts</c>'s hosts the model is told.</summary>
    public const int HostsTold = 20;

    /// <summary>
    /// What fails inside Windows' container whatever is granted (2026-12-01, the user's first hand test, then a probe in a throwaway
    /// container): cmd's <c>dir</c>, <c>vol</c> and <c>tree</c> read the drive's root, which a container can't open, and <c>ping</c> needs
    /// ICMP, which a container can't send; Git Bash's runtime (MSYS2) doesn't start in one at all (2026-12-01, the second hand run). Told so the
    /// model reaches for what works instead. Its last sentence (2026-12-01, gap review 9): Windows PowerShell's location line may name the
    /// working folder <c>Work:\</c>, a drive no native program can read. Its very last (2026-12-09, measured isolated): through <c>Work:</c>,
    /// Remove-Item, Move-Item and Rename-Item fail with a bare "Access is denied" while New-Item, Set-Content and Copy-Item work; given the real
    /// path (<c>-LiteralPath (Convert-Path x)</c>) all three work. Windows only. Pinned.
    /// </summary>
    public const string IsolatedLimitsSentence = " cmd's dir, vol and tree, ping, WMI cmdlets such as Test-NetConnection and Get-CimInstance, and bash (Git Bash) fail there; list folders with PowerShell's Get-ChildItem and test a connection with curl.exe. PowerShell may name the working directory Work:\\; give other programs relative paths, or the real path from Convert-Path . Remove-Item, Move-Item and Rename-Item need that real path there: -LiteralPath (Convert-Path x).";

    /// <summary>The isolated sentence and its network clause as a shell tool's description gains them (a leading space). Pure, per system.</summary>
    public static string IsolatedDescription(bool windows, IsolationNetwork mode, IReadOnlyList<IsolationHost>? hosts = null, bool internet = false) =>
        " " + (windows ? IsolatedSentence : IsolatedSentenceMac) + IsolatedNetworkClause(mode, windows, hosts, internet) + (windows ? IsolatedLimitsSentence : "");

    /// <summary>
    /// What <paramref name="effective"/> adds to <c>run_command</c>'s and <c>execute_code</c>'s descriptions: <see cref="IsolatedDescription"/>
    /// while isolation is on here, nothing otherwise (with no backend the tools are withheld). An unknown network word reads <c>none</c>, unlogged.
    /// With <paramref name="pwshFallsBack"/> (2026-12-03, the review's #75: the Store's pwsh runs as Windows PowerShell 5.1 isolated) the model is
    /// told 5.1's limits, so it doesn't write 7's operators.
    /// </summary>
    public static string IsolationDescriptionFor(Settings.AppSettingsData effective, bool pwshFallsBack = false)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (!effective.ShellIsolation || !ShellContainment.Available(effective))
        {
            return "";
        }

        IsolationNetworks.TryParse(effective.ShellIsolationNetwork, out var mode);
        // A list that can't be read refuses every command, so the internet isn't promised either (2026-12-25).
        var (hosts, problem) = mode == IsolationNetwork.Hosts ? IsolationHosts.Read(effective.ShellIsolationHosts) : (null, null);
        return IsolatedDescription(!OperatingSystem.IsMacOS(), mode, hosts, problem is null && effective.ShellIsolationHostsInternet) + (pwshFallsBack ? PwshFallsBackSentence : "");
    }

    /// <summary>The isolated description's note when the Store's pwsh gives way to Windows PowerShell 5.1 (2026-12-03). Pinned.</summary>
    public const string PwshFallsBackSentence = " PowerShell runs as Windows PowerShell 5.1 there: no &&, ||, ?: or ??.";

    /// <summary>The Process.Start fallback's reason when the admin drop's token couldn't start the program (2026-12-03, the review's #9). Pinned.</summary>
    public const string DroppedTokenStartFailed = "the program couldn't be started under the dropped token";

    /// <summary>The refusal when isolation is wanted but can't be had for this command: never run unisolated. Pinned.</summary>
    public const string IsolationUnavailable = "Error: Shell › Isolation is on, but this command can't be isolated here, so it wasn't run. The user can turn it off in /tools › Core › Shell.";

    // ── Isolation network hosts (2026-12-24) ────────────────────────────────

    /// <summary>The refusal when an entry of <i>Shell › Isolation hosts</i> can't be read (a hand edit): the list is never quietly shortened. Pinned.</summary>
    public static string IsolationHostsUnreadable(string problem) =>
        $"Error: Shell › Isolation hosts has an entry that can't be read: {problem}. The command wasn't run; the user can fix it with /shell isolation hosts.";

    /// <summary>
    /// The refusal while Windows Firewall doesn't hold <c>hosts</c> to its hosts: why, and what the user does about it. The command never runs with
    /// more of the network open than was listed. Pinned.
    /// </summary>
    public static string IsolationFirewallRefusal(FirewallState state) =>
        $"Error: {FirewallReason(state)}, so the command wasn't run. "
        + (state == FirewallState.RulesDiffer
            ? "The user can set them in /shell isolation hosts."
            : "Shell › Isolation network hosts needs Windows Firewall in charge; the user can turn it back on, or choose another mode with /shell isolation network.");

    /// <summary>
    /// The refusal while a prompt to remove <c>hosts</c>'s rules is open (2026-12-25): the command would be running when they go. Pinned.
    /// </summary>
    public const string IsolationRulesGoingRefusal =
        "Error: the administrator prompt that removes the isolation firewall rules is still open, so the command wasn't run. The user can answer it, or choose another mode with /shell isolation network.";

    /// <summary>Why the hosts list isn't held to, as a clause. Pinned.</summary>
    public static string FirewallReason(FirewallState state) => state switch
    {
        FirewallState.RulesDiffer => "the firewall rules don't match Shell › Isolation hosts",
        FirewallState.ServiceStopped => "the Windows Firewall service isn't running",
        FirewallState.Off => "Windows Firewall is off",
        FirewallState.ConnectionExcluded => "Windows Firewall is off for a network connection",
        FirewallState.PolicyOverrides => "a policy on this PC overrides its own firewall rules",
        FirewallState.OtherProduct => "another security product has taken over the firewall's rules",
        FirewallState.Unreadable => "Windows Firewall's state couldn't be read",
        _ => "the firewall rules match Shell › Isolation hosts",
    };

    /// <summary>The state in a few words, for the settings row and <c>/shell doctor</c>. Pinned.</summary>
    public static string FirewallShort(FirewallState state) => state switch
    {
        FirewallState.Match => "firewall rules match",
        FirewallState.RulesDiffer => "firewall rules out of date",
        FirewallState.ServiceStopped => "firewall service stopped",
        FirewallState.Off => "firewall off",
        FirewallState.ConnectionExcluded => "firewall off for a connection",
        FirewallState.PolicyOverrides => "firewall rules overridden by a policy",
        FirewallState.OtherProduct => "firewall rules taken over",
        _ => "firewall state unreadable",
    };

    /// <summary>The settings row's state while the firewall is being read. Pinned.</summary>
    public const string FirewallChecking = "checking the firewall…";

    /// <summary>The hosts page's state line while it is. Pinned.</summary>
    public const string HostsRulesChecking = "Checking the firewall…";

    /// <summary>The hosts page's state lines. Pinned.</summary>
    public const string HostsRulesMatch = HostsMatchMark + " The firewall rules match this page.";

    /// <summary>After the <c>Isolation folders</c> row's count (2026-12-24, the user's pick). Pinned.</summary>
    public const string FoldersReadOnly = "read only";

    /// <summary>What <see cref="HostsRulesMatch"/> opens with, drawn green as the doctor's (2026-12-24, the user's ask).</summary>
    public const string HostsMatchMark = "✓";

    /// <summary>
    /// The hosts page's state line for anything but a match. The warning sign in its wide form (2026-12-24, the user's screenshot): Windows Terminal
    /// draws the plain one two cells wide though it counts one, so it covered the space after it. Pinned.
    /// </summary>
    public static string HostsRulesTrouble(FirewallState state) => state == FirewallState.RulesDiffer
        ? "⚠️ The firewall rules don't match this page, so the hosts network won't run commands."
        : "⚠️ " + char.ToUpperInvariant(FirewallReason(state)[0]) + FirewallReason(state)[1..] + ", so the hosts network won't run commands.";

    /// <summary>Under <see cref="HostsRulesTrouble"/> while the rules are out of date, where the page can set them (2026-12-25). Pinned.</summary>
    public const string HostsSetHint = "   Press s to set them. Windows asks for an administrator.";

    /// <summary>
    /// The hosts page's state line over an empty list whose rules are still there (2026-12-24, the user's ask: the way back). They can only block more, so
    /// nothing is refused; with <paramref name="internet"/> on they may block that (2026-12-25). Pinned.
    /// </summary>
    public static string HostsRulesLeft(bool internet) =>
        "⚠️ The list is empty, but its old firewall rules are still there" + (internet ? " and may block the internet." : ".");

    /// <summary>Under <see cref="HostsRulesLeft"/>, where the page can remove them (2026-12-25). Pinned.</summary>
    public const string HostsRemoveHint = "   Press r to remove them. Windows asks for an administrator.";

    /// <summary>Under either line where the page can only copy the command. Pinned.</summary>
    public const string HostsCopyHint = "   Press c, then paste into an elevated PowerShell.";

    /// <summary>The hosts page's state line while an entry can't be read. Pinned.</summary>
    public static string HostsUnreadableLine(string problem) => $"⚠️ {problem}, so the hosts network won't run commands.";

    /// <summary>An entry of the hosts list that can't be read, and why. Pinned.</summary>
    public static string HostUnreadable(string entry, string reason) => $"'{entry}' can't be read ({reason})";

    /// <summary>The reasons an entry is refused, each a clause. Pinned.</summary>
    public const string HostBlank = "it is empty";

    /// <summary>A name, or an address not written out in full.</summary>
    public static string HostNotAddress(string text) => $"{(text.Length == 0 ? "it has no address" : $"'{text}' isn't an IPv4 address")}; use one such as 192.168.1.20, or a range such as 192.168.1.0/24";

    /// <summary>An IPv6 address.</summary>
    public const string HostV6 = "IPv6 isn't taken; use the machine's IPv4 address";

    /// <summary>A port that isn't one.</summary>
    public static string HostBadPort(string text) => $"{(text.Length == 0 ? "the port is missing" : $"'{text}' isn't a port")}; use 1 to 65535";

    /// <summary>An address, or part of a range, that isn't private.</summary>
    public const string HostNotLocal = "only local addresses are taken: 10.0.0.0/8, 172.16.0.0/12 or 192.168.0.0/16";

    /// <summary>One of this PC's own addresses: Windows closes them to every container.</summary>
    public const string HostOwn = "it's this PC's own address, which stays closed to isolated commands";

    /// <summary>After the add command is copied. Pinned.</summary>
    public const string HostsCommandCopied = "Firewall add command copied: paste it into an elevated PowerShell.";

    /// <summary>After the remove command is copied. Pinned.</summary>
    public const string HostsRemoveCopied = "Firewall remove command copied: paste it into an elevated PowerShell. Until the rules are set again, the hosts network won't run commands while any are listed.";

    /// <summary>While the add command is made: another copy can hold the record for minutes. Pinned.</summary>
    public const string HostsCommandMaking = "Making the firewall add command…";

    /// <summary>After Esc over <see cref="HostsCommandMaking"/>. Pinned.</summary>
    public const string HostsCommandCanceled = "Canceled; nothing copied.";

    /// <summary>The same when the command was being made to run it (2026-12-25). Pinned.</summary>
    public const string HostsSetCanceled = "Canceled; nothing changed.";

    /// <summary>What the administrator's prompt that <paramref name="removes"/> the rules, or sets them, is there for (2026-12-26, the review's #11).</summary>
    private static string HostsPromptDoes(bool removes) => removes ? "removes the firewall rules" : "sets the firewall rules";

    /// <summary>While an administrator's PowerShell is asked for or runs (2026-12-25), saying which of the two it is. Pinned.</summary>
    public static string HostsPromptWaiting(bool removes) => $"Waiting for the administrator prompt that {HostsPromptDoes(removes)}…";

    /// <summary>The hint under <see cref="HostsPromptWaiting"/>: Esc can't take the prompt back. Pinned.</summary>
    public const string HostsPromptWaitingKeys = "Esc = stop waiting";

    /// <summary>After Esc over <see cref="HostsPromptWaiting"/>. Pinned.</summary>
    public static string HostsPromptStillOpen(bool removes) =>
        $"The administrator prompt that {HostsPromptDoes(removes)} is still open; Yes there still {(removes ? "removes" : "sets")} them.";

    /// <summary>
    /// A key of the hosts page while a prompt opened for something else is still up (2026-12-26, the review's #11): the page never waits on it as if it
    /// were the one asked for. Pinned.
    /// </summary>
    public static string HostsPromptBusy(bool removes, bool earlierList, bool otherProfile) =>
        "The administrator prompt that " + (otherProfile ? HostsPromptDoes(removes) + " of another profile"
            : earlierList && !removes ? "sets the rules for the earlier list" : HostsPromptDoes(removes)) + " is still open; answer it first.";

    /// <summary>After the administrator prompt was declined. Pinned.</summary>
    public const string HostsPromptDeclined = "Not changed: the administrator prompt was declined.";

    /// <summary>When the administrator's PowerShell couldn't be started. Pinned.</summary>
    public static string HostsPromptNotStarted(string reason) => $"The administrator prompt couldn't be opened: {reason}. Press c to copy the command instead.";

    /// <summary>When the command ran and failed: its window's text can't be read from here, so pasting it is how to see the error. Pinned.</summary>
    public static string HostsPromptFailed(int exitCode) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The firewall command failed (exit code {exitCode}). To see why, press c and paste it into an elevated PowerShell.");

    /// <summary>When the rules can't be taken out yet (<see cref="ShellContainer.RulesInUse"/>). Pinned.</summary>
    public static string HostsRulesInUse(string reason) => $"The firewall rules can't be removed yet: {reason}.";

    /// <summary>Why, while a command still runs in <c>hosts</c>'s container. Pinned.</summary>
    public const string HostsRulesJobRunning = "an isolated command is still running, and the whole local network would be open to it";

    /// <summary>When the add command couldn't be made. Pinned.</summary>
    public static string HostsCommandFailed(string reason) => $"The firewall add command couldn't be made: {reason}.";

    /// <summary>Over the add or remove command when it is printed: no clipboard, or no pane. Pinned.</summary>
    public const string HostsCommandPrinted = "An administrator runs this in PowerShell:";

    /// <summary>After a purge that left <c>hosts</c>'s firewall rules (2026-12-24, the user's ask; the page's key since 2026-12-25): why they stay, and where the way back is. Pinned.</summary>
    public const string PurgeRulesLeftNotice = "The firewall rules for Isolation hosts are still there, and still fit if you use the hosts network again. Press r in /shell isolation hosts to remove them.";

    /// <summary>After a profile whose firewall rules are still there is deleted: the line that takes them out, on its own row. Pinned.</summary>
    public static string IsolationRulesLeftNotice(string command) => "The profile's isolation firewall rules are still there. An administrator can remove them with:\n" + command;

    /// <summary><c>/shell isolation network hosts</c> or <c>/shell isolation hosts</c> where there is no <c>hosts</c> (a Mac). Pinned.</summary>
    public const string IsolationHostsNotHere = "There's no hosts network on this system: Shell › Isolation network takes none, internet, lan or both here.";

    /// <summary>The refusal when the container couldn't be given its permission on a folder; nothing recorded. Pinned.</summary>
    public static string IsolationGrantFailed(string folder, string reason) =>
        $"Error: Shell isolation couldn't give the shell access to {folder} ({reason}), so the command wasn't run.";

    /// <summary>
    /// The command that opens <paramref name="folder"/> to every app container for reading and running, as most of Program Files is (2026-12-01): run once
    /// by an administrator, for a folder this user can't change. <c>*S-1-15-2-1</c> is <c>ALL APPLICATION PACKAGES</c>, spelled as a SID so it
    /// works in any language. Pinned.
    /// </summary>
    public static string OpenToContainersCommand(string folder) => $"icacls \"{folder}\" /grant \"*S-1-15-2-1:(OI)(CI)RX\"";

    /// <summary>
    /// The refusal when a read folder's permissions can't be changed by this user and no app container may read it yet, the command on a line
    /// of its own (2026-12-01, the user's ask: shorter, the command easy to copy). Pinned.
    /// </summary>
    public static string IsolationReadFolderNeedsAdmin(string folder) =>
        $"Error: only an administrator can open {folder} to isolated commands, so the command wasn't run. The user can run this once in an elevated terminal:\n"
        + OpenToContainersCommand(folder);

    /// <summary>The refusal for a working folder too broad to grant, or one inside the app's own files. Pinned.</summary>
    public static string IsolationFolderTooBroad(string reason) =>
        $"Error: Shell isolation won't open this working folder to the shell: {reason}. The command wasn't run; the user can move to a project folder with /cwd.";

    /// <summary>The refusal for a working folder on the network, whose permissions live on a server that can't know the container. Pinned.</summary>
    public const string IsolationNetworkFolder = "Error: isolated commands need a local working folder, and this one is on the network, so the command wasn't run.";

    /// <summary>The refusal for a program outside the folders an isolated command may run from, naming the folder to add. Pinned.</summary>
    public static string IsolationNeedsFolder(string folder) =>
        $"Error: isolated commands can't run programs from {folder}, so the command wasn't run. The user can add it to Shell › Isolation folders on the Shell tab of /tools.";

    /// <summary>
    /// After a failed isolated command whose shell said <paramref name="name"/> isn't recognized, when the app finds it at <paramref name="path"/>
    /// outside the container and isolation can't run it (2026-12-01, the user's ask: <c>python</c> read as missing three times): the doctor's short
    /// note, and the administrator's command on a line of its own when there is one (<see cref="IsolationMiss"/>). For the model and the user. Pinned.
    /// </summary>
    public static string IsolationMissHint(string name, string path, string note, string? under) =>
        $"Isolation: {name} is installed at {path}, but isolated commands can't reach it; {note}" + (under is null ? "" : "\n" + under);

    /// <summary>
    /// After a failed isolated command whose PowerShell refused Remove-Item, Move-Item or Rename-Item through the location line's <c>Work:</c>
    /// drive (5.1's bare "Remove-Item : Access is denied", pwsh 7's "Access to the path 'D:\' is denied."): those three work given the real
    /// path (2026-12-09, measured isolated in both).
    /// Added once by <see cref="IsolationMiss.Hint"/>, after any program's sentence. For the model and the user. Pinned.
    /// </summary>
    public const string IsolationWorkDriveHint = "Isolation: PowerShell can't remove, move or rename through its Work:\\ drive here; give Remove-Item, Move-Item and Rename-Item the real path, as in Remove-Item -LiteralPath (Convert-Path x).";

    /// <summary>The refusal for a program installed from the Store (an app execution alias). Pinned.</summary>
    public static string IsolationStoreApp(string name) =>
        $"Error: {name} was installed from the Store; isolated commands need the regular installer's copy, or Windows PowerShell, so the command wasn't run.";

    /// <summary>
    /// The refusal for a line that hands a URL or file to the Windows shell to open in its app (2026-12-02, the user's hand run: cmd's
    /// <c>start "" https://…</c> raised Windows' "cannot access" box on the desktop and waited 17 s for its OK; PowerShell's
    /// <c>Start-Process</c> failed "Access is denied"). Pinned.
    /// </summary>
    public const string IsolationShellOpen =
        "Error: opening a URL or file in its app can't work isolated (Windows refuses it, and may show an error box until someone clicks OK), so the command wasn't run. Use open_url for a web page, or the user can turn Shell › Isolation off in /tools › Core › Shell.";

    /// <summary>The same for <c>/shell check</c>'s isolation line, short. Pinned.</summary>
    public const string CheckShellOpen = "opening a URL or file in its app can't work isolated: use open_url, or turn isolation off";

    /// <summary>The refusal for an MSYS2 or Cygwin program (Git Bash and its tools), whose runtime can't start in the container. Pinned.</summary>
    public static string IsolationMsys(string name) =>
        $"Error: {name} runs on MSYS2 or Cygwin (as Git Bash does), whose runtime can't start isolated, so the command wasn't run. Use PowerShell or cmd, or the user can turn Shell › Isolation off in /tools › Core › Shell.";

    /// <summary>The refusal when another copy held the record's lock past <c>ShellContainer.LockWait</c>. Pinned.</summary>
    public const string IsolationBusy = "Error: another copy of the app is still setting up isolation for this folder; try again shortly.";

    /// <summary>A profile delete refused while another copy's isolated shell holds the profile. Pinned.</summary>
    public const string IsolationProfileInUse = "another copy of the app is using this profile's isolated shell; close it first";

    /// <summary>
    /// The refusal when the profile's isolation record exists but couldn't be read (2026-12-03, the review's #1: locked, or its folder's
    /// permissions changed): never read as "no record", which would make a new container.
    /// </summary>
    public static string IsolationRecordUnreadable(string reason) =>
        $"Error: Shell isolation couldn't read its record for this profile ({reason}), so the command wasn't run; try again shortly.";

    /// <summary>A profile delete's or purge's refusal when the record couldn't be read or written (2026-12-03, the review's #39): a clause, as <see cref="IsolationProfileInUse"/>.</summary>
    public static string IsolationForgetFailed(string reason) => $"the isolation record couldn't be read or written: {reason}";

    /// <summary>A read folder that isn't there any more (2026-12-03, the review's #40): skipped, not a refusal. Said once per folder.</summary>
    public static string IsolationReadFolderMissing(string folder) =>
        $"Shell isolation folder {folder} isn't there; isolated commands run without it";

    /// <summary>What the tools return when the turn was canceled while isolation set up the folder. Pinned.</summary>
    public const string IsolationPrepareCancelled = "Error: canceled while Shell isolation was setting up the working folder; the command wasn't run.";

    /// <summary>
    /// Said before isolation's first grant and when it is turned on: what it does to the user's files, and (2026-12-02, the user's ask) where to see
    /// what runs isolated. Pinned.
    /// </summary>
    public const string IsolationGrantsNotice = "Isolation adds its own permission entry to the working folder's files and removes it when you turn it off or move away. /shell doctor shows which of your tools run isolated and how to fix the rest.";

    /// <summary>The exit's spinner while isolation takes its entries off the working folder (2026-12-03, the review's #74).</summary>
    public const string IsolationExitWait = "taking Shell isolation's entries off the working folder";

    /// <summary>The lower rule's and <c>/cmd</c>'s status while a first grant runs (propagation can take time). Pinned.</summary>
    public static string IsolationPreparing(string folder) => $"setting up Shell isolation for {folder}";

    /// <summary>After a first grant that couldn't reach part of the tree (protected permissions, files another account made). Pinned.</summary>
    public static string IsolationGrantSkipped(int count, string folder, string firstPath) =>
        $"Isolated commands can't reach {Count(count)} {(count == 1 ? "item" : "items")} under {folder}: their permissions don't let the app add one (first: {firstPath})";

    /// <summary>When a reconcile couldn't take its entry out of a folder; kept in the record and tried again. Pinned.</summary>
    public static string IsolationRevokeFailedNotice(string folder) =>
        $"Shell isolation couldn't take its permission entry out of {folder}; it will try again at the next start";

    /// <summary>At a <c>/cwd</c> into a folder isolation would refuse: the folder still works for every other tool. Pinned.</summary>
    public static string IsolationFolderRefusedNotice(string reason) => $"Shell commands will be refused here while Shell › Isolation is on: {reason}.";

    /// <summary>The reasons a working folder can't be granted (the pure judgments), each pinned.</summary>
    public const string FolderDriveRoot = "a drive's root is too broad";

    /// <summary>The user folder itself.</summary>
    public const string FolderUserFolder = "your user folder is too broad";

    /// <summary>A folder holding the app's home or its install folder.</summary>
    public const string FolderHoldsApp = "it holds the app's own files";

    /// <summary>A credential folder, or one holding one.</summary>
    public const string FolderCredential = "it is or holds a credential folder";

    /// <summary>Inside the app's home (anywhere but a profile's files folder) or its install folder.</summary>
    public const string FolderAppFiles = "it is part of the app's own files";

    /// <summary>A read folder that isn't an existing absolute folder. Pinned.</summary>
    public const string ReadFolderNotAFolder = "it isn't an existing folder";

    /// <summary>
    /// A read folder this user can't change and no app container may read yet (the editor's reason; see <see cref="IsolationReadFolderNeedsAdmin"/>):
    /// the editor prints <see cref="OpenToContainersCommand"/> on the row below it (2026-12-01, the user's ask). Pinned.
    /// </summary>
    public const string ReadFolderNeedsAdmin = "only an administrator can open it. Run this once in an elevated terminal, then add it again:";

    /// <summary>A read folder isolated commands can read already: Windows' own folders, most of Program Files, or a drive that keeps no permissions. Pinned.</summary>
    public const string ReadFolderAlreadyReadable = "isolated commands can already read it";

    /// <summary>A folder on the network (for <see cref="IsolationFolderRefusedNotice"/>).</summary>
    public const string FolderNetwork = "isolated commands need a local working folder";

    // ── A command's end, as every header and log line names it ──────────────

    /// <summary>
    /// A foreground command's header at its own end (2026-11-30, the shell sandboxing plan): <see cref="StoppedHeader"/> when the watch stopped
    /// it, else <see cref="ExitHeader"/>; tagged when it ran isolated; and the limit's note after it. The watch is read before the exit code.
    /// </summary>
    public static string EndHeader(ProcessSession session, string kind, string label)
    {
        ArgumentNullException.ThrowIfNull(session);
        string header = session.StoppedBy == ShellStop.Watch
            ? StoppedHeader(kind, session.Elapsed, label)
            : session.StoppedByUser
                ? UserStoppedHeader(kind, session.Elapsed, label)
                : ExitHeader(kind, session.ExitCode ?? -1, session.Elapsed, label);
        return WithLimit(Tagged(header, session.Isolated), session.LimitHit);
    }

    /// <summary>
    /// <c>stopped by the user after 1.2 s (powershell): dotnet test</c> (2026-12-05): a foreground run the user stopped from <c>/process</c>,
    /// read after the watch's stop and before the exit code (a killed run exits 1, which would read as a failure). Scripts too. Pinned.
    /// </summary>
    public static string UserStoppedHeader(string kind, TimeSpan elapsed, string label) =>
        $"{StoppedByUserWords} after {Elapsed(elapsed)} ({kind}): {label}";

    /// <summary><see cref="EndHeader"/> for <c>execute_code</c>: <see cref="ScriptStoppedHeader"/> or <see cref="ScriptExitHeader"/>.</summary>
    public static string ScriptEndHeader(ProcessSession session, string language, string firstLine)
    {
        ArgumentNullException.ThrowIfNull(session);
        string header = session.StoppedBy == ShellStop.Watch
            ? ScriptStoppedHeader(language, session.Elapsed, firstLine)
            : session.StoppedByUser
                ? UserStoppedHeader(language, session.Elapsed, firstLine)
                : ScriptExitHeader(language, session.ExitCode ?? -1, session.Elapsed, firstLine);
        return WithLimit(Tagged(header, session.Isolated), session.LimitHit);
    }

    /// <summary>
    /// The outcome a command's log line names at its end: <c>exit 0 in 1.2 s</c>, <c>stopped by the police after 1.2 s</c>, <c>stopped by the user after
    /// 1.2 s</c> (2026-12-05), tagged when isolated. Pinned.
    /// </summary>
    public static string EndOutcome(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string outcome = session.StoppedBy == ShellStop.Watch
            ? $"{StoppedByPoliceWords} after {Elapsed(session.Elapsed)}"
            : session.StoppedByUser
                ? $"{StoppedByUserWords} after {Elapsed(session.Elapsed)}"
                : $"exit {N(session.ExitCode ?? -1)} in {Elapsed(session.Elapsed)}";
        return Tagged(outcome + LimitTail(session.LimitHit), session.Isolated);
    }

    /// <summary><paramref name="header"/> and the limit's note after it, unchanged with none.</summary>
    public static string WithLimit(string header, ShellLimitHit? hit) => hit is { } reached ? header + " " + LimitNote(reached) : header;

    /// <summary>
    /// A finished command's result as the tool returns it: the text alone, or, when the watch stopped it, the family's unnamed words ahead of the
    /// text for the model and the 👮 line for the user (<see cref="Llm.Tools.ToolShownResult"/>, as a police refusal returns); else, with an
    /// isolation <paramref name="hint"/> (already in <paramref name="result"/>), the hint as the user's line (<see cref="IsolationMiss"/>).
    /// </summary>
    public static object Finished(ProcessSession session, string result, string? hint = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(result);
        return session.WatchHit is { } hit ? new Llm.Tools.ToolShownResult(hit.ModelText + "\n" + result, hit.Shown)
            : hint is not null ? new Llm.Tools.ToolShownResult(result, hint)
            : result;
    }

    /// <summary>The log line naming a launch's isolation, once per prepared container.</summary>
    public static string IsolationLogLine(string container, string folder, IsolationNetwork mode, bool hostsInternet = false) =>
        $"isolation: container {container}, working folder {folder}, network {IsolationNetworks.Name(mode)}{(mode == IsolationNetwork.Hosts && hostsInternet ? " + internet" : "")}";
}
