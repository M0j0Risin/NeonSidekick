namespace NeonSidekick.Help;

/// <summary>One way to type a command and what it does: <c>/camera watch [&lt;seconds&gt;|off]</c>, then its sentence.</summary>
public sealed record CommandForm(string Syntax, string Meaning);

/// <summary>A slash command with every form it takes, the first its plainest.</summary>
public sealed record CommandHelp(string Command, IReadOnlyList<CommandForm> Forms);

/// <summary>
/// Every slash command's forms (2026-10-02, for <c>neon_help</c>, <see cref="NeonHelp"/>), A to Z by command: seeded from README's
/// Slash commands table, a subcommand a form of its own. <see cref="App.SlashCommands.HelpEntries"/> holds each command's short
/// description; <c>NeonHelpCatalogTests</c> pins that the two name the same commands, so a new command needs its forms here (and
/// its docs/COMMANDS.md row, README's until 2026-10-05). Since 2026-10-05 (the user's ask: <c>/help</c>'s Commands tabs were too tight) these are also the forms
/// <c>/help</c> shows in its third column (<see cref="HelpSyntax.Forms"/>), so every syntax keeps <see cref="HelpSyntax"/>'s
/// notation — the command, then subcommands, keywords and <c>--flags</c> as typed, <c>&lt;lowercase-hyphenated&gt;</c>
/// placeholders, <c>[optional]</c> parts, <c>a|b</c> choices with no blanks, <c>...</c> for a repeat — one shape per form, and
/// <c>HelpSyntaxTests</c> holds every one to it. The same day every command's parser was read against this list and the forms it
/// lacked were added (<c>/botchat --resume</c> and <c>--kill</c>, <c>/docker ps &lt;filter&gt;</c>, <c>/ha tv volume</c>,
/// <c>/sampling extra clear</c>, <c>/screen desktop</c>, <c>/theme export</c> and others).
/// </summary>
public static class HelpCommands
{
    /// <summary>
    /// A convert's delete as the help says it (2026-11-29, the review of 48472034's #15, a safety fact): to the bin while the setting is on, else
    /// for good, and a drive with no bin asks again. <paramref name="mac"/> names the Trash and its row.
    /// </summary>
    private static string ConvertDeletes(string what, bool mac) =>
        mac ? $"a convert deletes {what} after a yes: to the Trash while *File deletes to Trash* is on, else for good; a volume with no Trash asks again"
            : $"a convert deletes {what} after a yes: to the Recycle bin while *File deletes to Recycle bin* is on, else for good; a drive with no bin asks again";

    /// <summary>The <c>/commands</c> form, the Mac's (<see cref="HelpMac.Forms"/>) with its Trash row.</summary>
    internal static string CommandsForm(bool mac) =>
        "Open your custom commands: your own `/name` prompts, a Markdown file each in the profile's or the home's `commands` folder. Tabs all, profile and global; **new command…** starts one, and Enter on a command offers use, move, copy, rename, edit, convert to skill, clone as skill and delete (" + ConvertDeletes("the file", mac) + "). Type to filter. Works while a reply runs.";

    /// <summary>The <c>/skills</c> form, the Mac's (<see cref="HelpMac.Forms"/>) with its Trash row.</summary>
    internal static string SkillsForm(bool mac) =>
        "Open the Skills pane: the skills on Offered, then the Reflection and Options settings. Enter on a skill opens its page: move it (between the profile and global skills while *Global skills* is on, or to another profile), copy it to another profile, convert or clone it as a `/command` (" + ConvertDeletes("the skill", mac) + "; one installed with `/skills add` is only cloned), rename, edit, revert to a kept version, lock, disable or delete it, each change after a yes. A locked skill cannot be changed by the model, a reflection or an update until it is unlocked; a disabled one (⛔, its row dim) stays in its folder but is never offered to the model. The project tab lists a repo's own skills: Enter on a folder's trust row reviews and trusts them, and a trusted one can be edited, copied to your skills, cloned as a command or disabled. On Offered, typing narrows the list; Backspace erases, Esc clears it, a second Esc closes.";

    /// <summary>The forms as written here, every system's but where <see cref="HelpMac.Forms"/> has a Mac text.</summary>
    internal static readonly IReadOnlyList<CommandHelp> AsWritten =
    [
        new("/about",
        [
            new("/about", "Show the app's version, runtime, folders, components, the embedded models' Hugging Face pages and the licenses."),
        ]),
        new("/ad",
        [
            new("/ad <name> [domain:<name>]", "Look up a name in Active Directory: users, groups and computers whose account name, display name, cn, mail, UPN or description holds it. The answer opens as a card in columns with **copy** and **ask**; a double-click on a row opens that object's card, Esc goes back. Read-only; it works with *Directory tools* off, reaches only the domains offered in *Directory domains*. The key words (" + string.Join(", ", ActiveDirectory.DirectoryCommand.Keys.Select(k => "`" + k + ":`")) + ") may stand anywhere on the line."),
            new("/ad user <name>", "A user's card: enabled, locked and when (with the PDC emulator where Security event 4740 records the source machine, and a **Search 4740** button when that DC is an offered event-log computer), bad passwords, password expiry, last sign-in, groups (nested security groups and direct distribution groups), manager, direct reports, title, department and OU. On the card **g** opens every group it is in."),
            new("/ad group <name> [nested] [members:users|computers|groups] [to:<file-or-folder>]", "A group's card (type, owner, the groups it is in) and its members, direct or (with `nested`) at any depth, each with the group it comes through, and the members by primary group; `members:` keeps one kind. On the card **n** switches nested and direct, **u** users only and all, **g** opens the groups it is in. `to:` saves every member (up to 10,000) as a CSV in the working directory, never over a file."),
            new("/ad memberof <name> [nested] [type:" + string.Join('|', ActiveDirectory.DirectoryQueries.MemberOfTypes) + "] [compare:<name>] [to:<file-or-folder>]", "Every group an account (a user, group, computer or service account) is in: its direct groups and its primary group, or (with `nested`) every group above them at any depth, security and distribution alike, each with the group it comes through. `type:` is " + ActiveDirectory.DirectoryText.Join(ActiveDirectory.DirectoryQueries.MemberOfTypes) + "; without it users are tried first, then groups, then computers and service accounts. On the card **n** switches nested and direct. `compare:` names a second account (quoted when it has spaces) and lists the groups only one is in and those both are. `to:` saves every group (up to 10,000) as a CSV in the working directory, never over a file; a compare's three lists go in one CSV with a `section` column."),
            new("/ad computer <name>", "A computer's card, or a managed service account's: its operating system, whether it is enabled, its last sign-in, OU, description, owner and groups. On the card **g** opens every group it is in."),
            new("/ad ou [<path>] [to:<file-or-folder>]", "The OU tree as paths with descriptions, or one OU (a path such as `Neon/Engineering`, a DN or a name): its owner, linked GPOs and the objects directly in it, counted by kind."),
            new("/ad find <kind> [<days>] [<words>] [type:<type>] [field:<field>] [ou:<path>] [to:<file-or-folder>]", "A structured search; the kinds are " + ActiveDirectory.DirectoryText.Join(ActiveDirectory.DirectoryQueries.FindKinds) + ". In turn: locked users, passwords ending within the days (14 by default), disabled users, users or computers not signed in for the days (90; the never-signed-in listed separately), names or a field (department, title, company, office, description) or an OS holding the words, passwords that never expire, accounts expiring (30 days), new objects (30 days), privileged accounts, empty groups. `type:` is user, group, computer, ou, contact or service; `ou:` holds the search to one OU."),
            new("/ad domain", "The domain: its domain controllers, functional levels, password and lockout policy, the fine-grained password policies this account may see, and the role holders including the PDC emulator."),
        ]),
        new("/advisor",
        [
        new("/advisor", "List the advisors from *Advisor list*: each profile, its role, the kind of server and the model it is on, and its description, a missing one marked."),
            new("/advisor list", "Open *Advisor list* in `/settings` at once: add an advisor, change one's role, description, persona, server, model or reasoning, switch to its profile, or remove it."),
            new("/advisor templates", "List the advisor templates, the built-in ones and your own from `advisors/` in the home, each with its role."),
            new("/advisor new <template> [<name>]", "Make a new profile from a template (named after it unless you give a one-word name) with its persona, role, description and avatar, and add it as an advisor. It answers on this profile's saved server and model; no switch, and a taken name is refused."),
            new("/advisor <name> <question>", "Ask one advisor, named by its profile or a word of its role, on its own profile's server and model, with the last 10 messages of this conversation. It may use this chat's read-only tools, and its answer joins the conversation, so the model can build on it. Works whether or not *Advisors enabled* is on."),
        ]),
        new("/avatar",
        [
            new("/avatar", "Open the emoji picker for the profile's *Model avatar*. Its tabs are For you (from the profile's name and persona), Recent, then each Unicode group; type to search names and keywords, Enter on a hand or a person for its skin tones, 🎲 for one at random."),
            new("/avatar <emoji>", "Set the avatar to that emoji at once (one emoji, typed or pasted)."),
            new("/avatar <words>", "Open the picker searching for the words (headless: set the best match)."),
            new("/avatar clear", "Clear the avatar: replies open with ● again, and the window title shows the name alone."),
            new("/avatar model [<emoji>|<words>|clear]", "Do the same, naming the *Model avatar* outright."),
            new("/avatar user", "Open the emoji picker for your *User avatar*, the emoji that opens each line you send in place of ›."),
            new("/avatar user <emoji>|<words>", "Set your avatar to that emoji, or open the picker searching for the words (headless: set the best match)."),
            new("/avatar user clear", "Clear your avatar: your lines open with › again."),
        ]),
        new("/bench",
        [
            new("/bench [<id>|reasoning|structured|long|all]", "Run benchmark tests against the connected model and save the results: one test by its id, a group (`reasoning`, `structured`, or `long` for the needle and multi-hop tests; saturation is in none) or `all`. A run ends with a table by group, its time and what changed since the model's last run at the same reasoning level. `/usage bench` shows the saved runs. Alone, it lists the tests with their last verdicts at the current reasoning level. The ids are `grid`, `rule`, `mind`, `sycophancy`, `json`, `state`, `needle`, `multihop` and `saturation`."),
            new("/bench forget all|last|<model> [<level>]", "Delete saved runs: all of them, the newest, or one model's runs, at one level when it's given (`-` is the level for runs saved without one). A model's name may hold spaces; a model named `all` or `last` is reached with a level. It asks first, except headless. Del on `/usage bench`'s rows does the same."),
        ]),
        new("/botchat",
        [
            new("/botchat [<profile> ...] [--] [<topic>]", "Let profiles talk to each other, each in its own persona, until you stop them. Leading words that name profiles are the cast (every profile when none is named; the loaded one speaks first); the first other word starts the topic, and `--` makes everything after it the topic. Its settings are on `/settings` › Client › Botchat."),
            new("/botchat --resume [<line>]", "Carry on the last bot conversation, with an optional line of your own first. Ctrl+Alt+B, a double-click on the status bar's 👥, or the Web UI's 👥 resumes it without a line; during a bot conversation, Ctrl+Alt+B ends it at once."),
            new("/botchat --kill", "Stop the extra embedded servers the bots started (Ctrl+Alt+K, or a double-click on the lower rule's 🧟 while any run)."),
        ]),
        new("/browse",
        [
            new("/browse [<folder>|<file>]", "Browse the working directory, or a folder in it, as a tree in a pane (Tab completes the folder); a file opens its folder with the file at the cursor, as a path's Ctrl+click in the transcript does. Space, → and ← open and close folders, `-` collapses all, and Enter (or a double-click on a name) opens or closes a folder, or opens a file in its default app with the pane left open. Hidden, system and dot entries show only when *File browser/tree mode* is `show-hidden`; `.git` folders are left out. Works while a reply runs."),
        ]),
        new("/browser",
        [
            new("/browser [<url>]", "Open the page, or *Web browser home page* (a blank page when that is empty), in the Browser window, the app's own browser, to sign in to a site or get past its bot check. When you close it, its cookies for the sites it visited go to the web tools for this run, so `web_fetch` and `download_file` reach those sites as you did; the window keeps its own cookies between runs in the profile's `webview2-browser` folder, each profile its own. Its bar has back, forward, reload, home, history (🕘), saved links (☆, ★ on a saved page), an address box (words search with *Web search method*) and a button that opens the page in your default browser. Ctrl+W closes it, F5 reloads, Alt+← and Alt+→ go back and forward, Ctrl+L goes to the address box, Ctrl+H opens the history, Ctrl+D saves or unsaves the page, Ctrl+Shift+O opens the saved links and F11 goes full screen (Esc leaves it). The web tools open the same window on a bot check they cannot get past, per *Web browser botcheck window*. Ctrl+B opens it on the home page and closes it again. Works while a reply runs. Not headless."),
            new("/browser clear history|all", "Clear the Browser window's history, its list of visits too (`history`), or everything it keeps for this profile: history, cookies, sign-ins, cache and site settings (`all`, after a yes). Your saved links stay. The web tools also forget the cookies the window gave them. The window opens hidden for it when it isn't open. *Web browser privacy* `clear-history` clears the history by itself at each close."),
            new("/browser <n>", "Open saved link n, its number in `/browser list`, in the Browser window."),
            new("/browser save [<url> [<name>]]", "Save a link to the profile's saved links: the address with the words after it as its name, or with no address the page the Browser window shows, its title as the name. A link saved by its address alone takes its page's title once the window visits it. Headless, give the address."),
            new("/browser list", "Show the saved links on a pane: Enter or a double-click opens one in the Browser window. `a` adds an address, `n` renames, `e` changes the address, `d` removes and `c` clears the list (each removal after a yes); Shift+↑↓ and Shift+Home/End move a link. Type to filter; Shift+letter starts a filter with a button's letter. The toolbar's ⭐ opens it too. Headless, the list is printed."),
            new("/browser list --clear", "Take every saved link off the list, after a yes (headless: without asking). `d` on the pane or `/browser unsave` takes one."),
            new("/browser unsave <n>|<url>", "Take a saved link off the list, by its number in `/browser list` or its address. Works headless too."),
        ]),
        new("/camera",
        [
            new("/camera", "Open the camera pane to take a photo: Space takes it, `r` takes it again, Enter puts it on the input line as `[Image #N]`, Esc drops it. Under *Camera preview* `live` a camera window of its own shows the shot as you frame it. The photo is saved in the *Camera output folder* under the profile's `images` folder. Without the pane, it takes one at once."),
            new("/camera snap", "Take a photo at once and put it on the input line."),
            new("/camera list", "List the cameras in a pane, numbered, the chosen one marked."),
            new("/camera use <n>|<name>", "Choose the camera by its number in the list, its name, or the start of its name (*Camera device*)."),
            new("/camera live", "Show the camera live in its own window until you close the window or `/camera off`."),
            new("/camera watch [<seconds>|off]", "Start watch mode: the camera looks every *Camera watch interval (s)* seconds (or the seconds given, 2–3600), and a picture that changed rides your next message. With *Camera watch unprompted* on, the model may also be shown it unasked. Watch mode never starts on its own; `/camera watch off` stops it."),
            new("/camera off", "Stop `/camera live` and watch mode; the camera closes a few seconds later."),
            new("/camera view", "Open the picture viewer on the *Camera output folder*. Works while a reply runs."),
            new("/camera thumbs", "Open the thumbnail browser on the *Camera output folder*. Works while a reply runs."),
            new("/camera purge", "Delete every photo in the *Camera output folder*, to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Refused when the folder is the profile's `images` folder itself. Waits for a running reply."),
        ]),
        new("/claude",
        [
            new("/claude <message>", "Send the message to Claude Code (the `claude` CLI) and stream its reply into the transcript. Its settings are on `/settings` › Servers › Anthropic."),
            new("/claude new", "Start a new Claude Code conversation; the next `/claude` begins it. `/clear`, `/new` and a profile switch start one too."),
        ]),
        new("/clear",
        [
            new("/clear", "Start a new conversation and clear the screen."),
        ]),
        new("/cmd",
        [
            new("/cmd <command>", "Run a shell line yourself in the working directory, in the *Shell default shell*, its output drawn as it prints; Esc kills it. It passes the model's checks: *Shell command policy* `off` refuses it, the shell police refuse what they refuse under any policy, and under `ask` a line not on *Shell allowed commands* goes to the approval pane. The line and its output go into the conversation, so the model sees them, cut at *Shell output max chars* (the whole in `.neon\\shell\\cmd_….log`)."),
            new("/cmd --shell <shell> <command>", "Run the line in another shell: `powershell`, `cmd` or `bash` on Windows; `zsh`, `bash` or `powershell` on a Mac."),
            new("/cmd --bg <command>", "Run the line in the background while you chat, after the same checks (with `--shell` too, in either order). `/process` lists it and its window shows the output live; Ctrl+K twice there stops it. When it ends or is stopped, its output is shown (cut at *Shell output max chars*, the whole in `.neon\\shell\\proc_….log`) and goes into the conversation before your next message; the model's process tool never sees it."),
        ]),
        new("/code-audit",
        [
            new("/code-audit [model|advisor|any|confirm] [<passes>] [diff|staged|branch [<base>]|commit <rev>|commit <from>..<to>|<path> ...] [<focus> ...] [--] [<brief>]", "Audit the code in read-only passes, each reporting through `present_audit` into a report under `.neon/audits/`, until *Code audit clean passes* in a row find nothing new. The scope is the whole working directory, a path (quote one with blanks), `diff`, `staged`, `branch` (main, else master) or `commit` (one commit, or a range, on the checked-out branch); the focus is security, correctness, performance, maintainability or tests (*Code audit focus* by default); the reviewers are `/plan gaps`' words; a number caps the passes (0–100); the first other word, or everything after `--`, is the brief (a second scope beside `commit` is refused). It starts in a new conversation. The done pane offers Fix via plan (each step names the findings it closes, and the app ticks them as steps pass), More passes…, Keep and Discard. A report is locked while it is audited, so a second NeonSidekick can't start, resume, fix or discard it; a lock left by one that crashed is taken over."),
            new("/code-audit open [<name>]", "List the reports with their status, open findings and passes; with a name, show that report. One another NeonSidekick is auditing lists as running elsewhere."),
            new("/code-audit fix [<name>]", "Plan mode on a report's open findings (the newest report without a name), each step naming the findings it closes, which the app ticks as steps pass; the report is marked fixing."),
            new("/code-audit resume [<name>] [model|advisor|any|confirm] [<passes>]", "More passes on a kept report (the newest without a name): its scope, focus and brief from its header, the files listed again, what earlier passes read carried over."),
        ]),
        new("/collapse",
        [
            new("/collapse", "Fold the tool runs, code blocks, diffs and thinking again."),
        ]),
        new("/comfy",
        [
            new("/comfy", "Open the ComfyUI tools' page, as `/tools comfy` does: the switch and its offered button. Opens over a reply too."),
            new("/comfy status", "Show the ComfyUI server's status in a pane: the workflows found (family, input, size, placeholders), the skipped files and where workflows go. A server that does not answer is an error line in the chat."),
            new("/comfy offered", "List the workflows offered to the model in a pane, one bullet each (name, family, input, size, description), without asking the server."),
            new("/comfy edit json|markdown|md <workflow>", "Open a workflow's graph, or its `.md`, in your editor; a missing `.md` is created with the family filled in."),
            new("/comfy view", "Open the picture viewer on the output folder. Ctrl+Alt+U opens it behind the terminal, which keeps the keyboard, or closes it. Works while a reply runs."),
            new("/comfy thumbs", "Open the thumbnail browser on the output folder. Works while a reply runs."),
            new("/comfy purge", "Delete everything in the output folder (under the profile's `images` folder), to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Refused when the output folder is the `images` folder itself."),
        ]),
        new("/commands",
        [
            new("/commands", CommandsForm(mac: false)),
            new("/commands new <name> [--global]", "Write a new command from the template into the profile's `commands` folder (`--global`: the home's, every profile's) and open it in your editor. A built-in's name, or one the folder has, is refused."),
            new("/commands save <name> [--global]", "Save the last message you typed in this conversation as a command, its pictures left out; `/<name>` then sends it again. A custom command's or the app's own message is refused: copy that command on `/commands` instead. During a reply, it saves the message that reply answers, at once."),
        ]),
        new("/compact",
        [
            new("/compact [<focus>]", "Shrink the conversation's context, as *LLM compact mode* says. A focus tells the summary what to keep (under `prune` there is no summary, so it is not used)."),
        ]),
        new("/copy",
        [
            new("/copy [<n>|all] [--thinking]", "Copy the last reply, the last *n*, or the whole transcript (`all`) to the clipboard as Markdown. `--thinking`, before or after, includes the model's thinking, quoted under `💭 **Thinking**` where it happened."),
            new("/copy code [<n>]", "Copy code block *n* of the last reply, or its last block, as written. The numbers follow the ⧉ glyphs on the blocks' labels, top to bottom (an empty block has none), and hidden characters are left out. The ⧉ copies its block with a click."),
        ]),
        new("/cwd",
        [
            new("/cwd [<path>|~|browse]", "Show or change the working directory. A path is a full one, unquoted, and a folder that does not exist is created; once it starts with a drive (`D:\\`), the list completes that folder's subfolders. `~` returns to the profile's `files\\` folder; `browse` opens the folder picker."),
        ]),
        new("/docker",
        [
            new("/docker", "Show the Docker engine's containers on a pane, running first, with their state, health and ports. Enter on one offers what fits its state: stop, restart or pause (each asks first), start or unpause, its log in the Docker log window, open a published port in the browser, copy the id. `l` narrows the list to the LLM servers (by *Docker server match words*, plus those ticked in *Docker server containers*). Type to filter; Shift+letter starts a filter with `r` or `l`. Without the pane, it lists them."),
            new("/docker ps [<filter>]", "List the containers, or those whose name or image holds the filter."),
            new("/docker status", "Show Docker Desktop's and the engine's versions, with the container counts."),
            new("/docker logs <container> [<lines>]", "Follow a container's log in the Docker log window: its last 200 lines unless you give a number (up to 2000), then each new one. It waits through a stop or a restart and goes on."),
            new("/docker logs <container> [<lines>] --pane", "Show a container's last lines in a pane instead: 50 unless you give a number, up to 2000."),
            new("/docker stats [<container>]", "Show the CPU, memory, network and disk use of one running container or all of them."),
            new("/docker start|stop|restart|pause|unpause <container>", "Act on one container, named by its name, a unique part of its name, or its id (4 or more leading characters). As your own command, it skips *Docker writes*, asks nothing, and every change is logged. Works while a reply runs."),
        ]),
        new("/docx",
        [
            new("/docx <file> [to=<path>] [paper=letter|a4|legal] [landscape] [overwrite]", "Make a Word document of a Markdown or text file in the working directory, beside it unless `to=` names a file or folder (a plan or audit under `.neon` goes at the top); an existing document is replaced only with `overwrite`. Headings, lists, tables, links, quotes and code become Word's own, and pictures beside it go in without their metadata. A text file keeps its lines. The page shows the first `#` heading at the top and \"Page X of Y\" at the foot. Alone, `/docx` shows how to use it."),
            new("/docx reply [<options>]", "Make a Word document of the last reply, formatted as Markdown."),
        ]),
        new("/draft",
        [
            new("/draft", "Write the next message in your editor. It is sent when you save and close the file."),
        ]),
        new("/echo",
        [
            new("/echo <text>", "Print a line as a reply, read aloud when *TTS output* is on."),
        ]),
        new("/eventlog",
        [
            new("/eventlog", "Show this PC's event logs on a pane (or the only offered computer's): Application, System, Security and Setup as tabs, newest first, each on its usual view (Security's audit failures, the others' critical events, errors and warnings). `r` reads the tab again, `m` adds the next page, `c` picks another offered computer. Enter on an event opens its page in full, with **copy** (`c`) and **ask** (`a`: a draft asking the model about it). Type to filter; Shift+letter starts a filter with `r`, `m` or `c`. It works with *Event log tools* off, reaches only the computers offered in *Event log computers*, and shows full text. Windows only."),
            new("/eventlog <log>|<evtx-file> [<term>…] [<words>]", "Open on that log (`app`, `sys`, `sec`, `setup`, `ps` for short; quote a name with spaces) or an `.evtx` file in the working directory, narrowed by terms: `computer:<name>`, `level:error,warning`, `id:41,1074` or `id:4700-4799`, `provider:<name>`, `field:<Name>=<value>`, `since:2h` or `since:2026-10-14T21:00`, `until:<time>`, `audit:failure|success`; other words are found in the provider, fields or message. Without the pane, and from the Web UI, it lists the events."),
        ]),
        new("/exit",
        [
            new("/exit", "Exit the app."),
        ]),
        new("/expand",
        [
            new("/expand", "Unfold every folded tool run, code block, diff and thinking block, now and from here on. Ctrl+O switches between this and `/collapse`, as does ⤡ on the line above the input row (without a notice)."),
        ]),
        new("/explore",
        [
            new("/explore [<folder>]", "Open the working directory, or a folder in it, in your file browser. Ctrl+E runs it too."),
        ]),
        new("/find",
        [
            new("/find [<words>]", "Find words in the transcript: a find row opens over the input row, every match is marked, and the transcript scrolls to the newest. Typing changes the words, and a paste (Ctrl+V or a right-click) adds its first line; Enter or F3 goes to the next match up (older), Shift+Enter or Shift+F3 back down, PgUp/PgDn scroll, Ctrl+Up/Down jump to the previous or next message. Folded blocks that hold a match open, and fold again when the find ends. Esc, Ctrl+F or a double-click outside it ends it at the bottom of the transcript. Ctrl+F runs it too."),
        ]),
        new("/gituser",
        [
            new("/gituser [force]", "Write *GitLib user email* and *GitLib user name* into the repository's config as `user.email` / `user.name`. An existing `[user]` section is kept unless you add `force`. Does nothing while *GitLib tools* is off."),
        ]),
        new("/ha",
        [
            new("/ha", "Show Home Assistant at a glance: the server, the lights on in each room, the TV, temperatures, motion, low batteries and to-do lists."),
            new("/ha on|off|toggle <name> [<brightness>]", "Switch a room (its group light), a light, a switch or the TV (`/ha on den 40%`, `/ha off kitchen and hallway`). A brightness (0–100, the `%` optional) is only for `on` and lights."),
            new("/ha scene <name>", "Activate a scene (`/ha scene den relax`)."),
            new("/ha tv on|off|mute|unmute|up|down", "Control the only media player."),
            new("/ha tv vol|volume <level>", "Set the media player's volume (0–100, the `%` optional)."),
            new("/ha tv source <name>", "Switch the media player's source (`/ha tv source hdmi 2`)."),
            new("/ha states [<filter>]", "List entities with their ids and states in a pane: a domain, words of their names, or an entity id (which shows all of its attributes)."),
            new("/ha say <sentence>", "Hand a sentence to Home Assistant's Assist agent (*Home Assistant Assist agent*)."),
            new("/ha camera [<name>]", "Show a camera's still in the picture viewer (else the transcript), as a 📹 chip's double-click does, for any camera: its name, entity id, room or chip name; bare, the only camera. Kept in `home-cameras`."),
            new("/ha stills view", "Open the picture viewer on the camera stills the 📹 chip, `/ha camera` and `ha_camera` save (`home-cameras` under the profile's `images` folder). Works while a reply runs, and with no Home Assistant URL or key."),
            new("/ha stills thumbs", "Open the thumbnail browser on the camera stills' folder. Works while a reply runs, and with no Home Assistant URL or key."),
            new("/ha stills purge", "Delete every still in `home-cameras`, to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Waits for a running reply. Works with no Home Assistant URL or key."),
        ]),
        new("/header",
        [
            new("/header [on|off]", "Show or hide the banner (*Show header*): alone it flips the setting; `on` and `off` say which. The change shows at the next `/clear`, `/splash`, `/theme` or profile switch; nothing is redrawn now. Works while a reply runs."),
        ]),
        new("/help",
        [
            new("/help", "Show the commands and keys: everyday commands on Basic, the rest on Advanced, your own on Custom, then Keys. The Keys tab's **⌨ key check** button (`k`) swaps in `/keycheck`'s list, and pressed again shows the keys. Ctrl+H runs it too."),
            new("/help <words>", "Ask the model to look the words up in the app's manual (`neon_help`) and answer (`/help claude`, `/help change the voice`). With no model connected, or the tool off, the manual's own answer shows instead. One of your custom commands (`/help review`) shows its card, no model asked, or a skipped file's reason; more words go to the manual (`/help about review`). During a reply, it runs when the reply ends."),
        ]),
        new("/homebar",
        [
            new("/homebar [on|off]", "Show or hide the home bar, the row of Home Assistant chips and the shopping list's 🛒 (*Home bar*; under the performance bar unless *Toolbar order* moves it). Alone, it hides the bar or shows it again with its last items; the first time, with nothing picked, it opens the picker. Works while a reply runs."),
            new("/homebar edit", "Choose the bar's items, their order and their sides on the picker. Its first tab lists the items under Pinned left, center and right: Shift+←/→ pins one a group over, Shift+↑/↓ moves it, Shift+Home/End to its group's top or bottom, Delete takes it off, and Enter offers the same as a list plus Rename on the bar…, Change emoji… and their defaults. The other tabs (Rooms, Lights, Switches, Sensors, Climate, Media, Scenes, Security, Zones, Other, Monitors (Windows only) and Shopping) add or remove an item with Space or Enter; typing filters. Without Home Assistant it opens with the bar, Monitors (Windows only) and Shopping. **bar:** at the end of the tab strip hides or shows the bar (a click)."),
            new("/homebar tap <item>", "Do what a double-click on a chip does, by its item (`entity:light.desk`, `area:kitchen`) or its name. A light, switch or fan toggles, a room's lights go off or on, a scene or script runs, a player plays or pauses. Unlocking, opening a garage, gate or door, and disarming an alarm ask first."),
            new("/homebar show <item>", "Open a chip's pane, as a right-click does: its actions (on, off, brightness, volume, open, close, lock…), or a room's devices to switch one by one."),
            new("/homebar name <item> = <alias>", "Show an item's chip under a name of your own (`/homebar name Den PC Monitor = PC`), the item named by its id, name or alias. Nothing after the `=` shows the chip's emoji alone (no name and no value: a room's 🏠 without its count); `default` puts its own name back. Only the chip's label changes: a click's note and its pane keep Home Assistant's name."),
            new("/homebar emoji <item> = <emoji>", "Show an item's chip with an emoji of your own in place of its icon (`/homebar emoji Den Lamp = 🛋️`), the item named by its id, name or alias. Nothing after the `=`, or `default`, puts its own icon back. One emoji only; it stays fixed, so a lock's 🔒/🔓 no longer follows its state."),
        ]),
        new("/imagine",
        [
            new("/imagine [<workflow>] <prompt> [-- <negative>|--no-negative]", "Generate a picture on ComfyUI from your own prompt, sent as typed with no model in between, the workflow's LoRA trigger words in front. The first word is the workflow when it names one; a workflow that takes no prompt runs without one. It renders behind the input line and is drawn when done; double-click 🖼️ on the lower rule to cancel."),
            new("/imagine <prompt> [--seed <n>] [--size <w>x<h>] [--steps <n>] [--count <n>]", "Set the seed, size, steps and picture count (at most *ComfyUI max images per call*). The size's `x` may be `X` or `*`. Flags go anywhere on the line, in any case; a value with spaces goes in double quotes."),
            new("/imagine <prompt> [--cfg <x>] [--denoise <x>] [--image <path>] [--image2 <path>] [--image3 <path>]", "Set the guidance and denoise strength, and up to three input pictures (a path, or a pasted picture's label such as `\"[Image #1]\"`); `--image2` needs `--image`, and `--image3` needs `--image2`."),
        ]),
        new("/keycheck",
        [
            new("/keycheck", "List the app's key chords and whether another program holds each as a global hotkey, the held ones first; `/help`'s Keys tab shows this list too. A held chord never reaches the app: free it in the program that holds it, such as a graphics card's overlay. Only hotkeys registered with the system show; a keyboard hook or a terminal key binding can still take a key."),
        ]),
        new("/learn",
        [
            new("/learn [<note>]", "Write or improve a skill in the background from the last turn, a note steering what to keep; under *Reflection writes* `update-only` it only improves an existing skill. Needs *Agent skills* and *LLM offer tools* on."),
            new("/learn sessions [<n>|<search>]", "Do the same from stored sessions: the newest 5, the newest n (1–20), or those a search finds."),
        ]),
        new("/log",
        [
            new("/log", "Open the log window: this run's diagnostic lines, colored by level, following the newest while it is at the bottom. Scrolling away pauses it; Ctrl+E, Ctrl+End or scrolling back to the bottom follows again, and Ctrl+Home goes to the top. Drag to select, Ctrl+A selects all, Ctrl+C copies; F11 or a double-click is full screen, and Esc leaves full screen, then closes the window. Tab brings the terminal forward, and any other Ctrl or Alt chord runs in the chat (Ctrl+G closes the window). Opened by Ctrl+G, it stays behind the terminal, which keeps the keyboard."),
            new("/log file", "Open the diagnostic log file in your editor; only when the app was started with `--log <path>`."),
            new("/log path", "Copy the diagnostic log file's path to the clipboard; only when the app was started with `--log <path>`."),
        ]),
        new("/loop",
        [
            new("/loop <count>|infinite [<delay>] <message>", "Send the message that many times, or until Esc or Ctrl+C, waiting for each reply; a double-click on ⟳ on the lower rule ends it after the message in progress. A delay is one word such as `30s`, `5m` or `1h30m` (never a bare number), up to 24 hours."),
            new("/loop <count>|infinite [<delay>] /imagine|/read <arguments>", "Run `/imagine` or `/read` itself on each pass, with no model in between; no other command can be looped."),
        ]),
        new("/mark",
        [
            new("/mark <color>", "Draw the rules around the draft line in a color of their own, so this window is told apart from the others at a glance: red, orange, yellow, green, cyan, blue, purple, pink, white or gray. The session keeps it, and it comes back when the session is restored; a new chat starts unmarked. Works while a reply runs."),
            new("/mark default", "Draw the rules in the theme's color again."),
            new("/mark", "Say which color the rules are in, and list the colors."),
        ]),
        new("/mcp",
        [
            new("/mcp", "Open the MCP pane: connect external MCP servers and switch their tools on or off. On the Servers tab, a sets a server's ask (writes, always or never) in its mcp.json. On the Tools tab, typing narrows the list to the tools whose name or description holds the text; Backspace erases, Esc clears it, a second Esc closes."),
        ]),
        new("/memory",
        [
            new("/memory", "List the memories on a pane. Enter on one offers **edit** (its text on the input row), **disable** (kept and grayed out, but never offered to the model; **enable** undoes it) and **folder** or **everywhere** (a memory for one folder is marked; another folder's shows dim), **forget** (after a yes); **+ remember** (`r`) types a new one. **mode: …** (`m`) on the title row steps *Memory mode*: read-write, read-only, off."),
            new("/memory read-write|read-only|off", "Set *Memory mode*."),
            new("/memory remember [--here] <text>", "Add a memory, whatever *Memory mode* says. `--here`, before the text, offers it only while working in this folder."),
            new("/memory forget|edit", "Forget every memory, after a yes (`forget`), or open `memory.json` in your editor (`edit`; invalid JSON is ignored with a warning)."),
        ]),
        new("/midi",
        [
            new("/midi", "Open the MIDI pane: Bindings (each learned button and its command; Enter edits, `l` learns, `r` relearns, `o` turns *MIDI input* on or off, Del removes) and Devices (the inputs and the last message heard). While it is open, buttons only show what they send."),
            new("/midi learn [<command>]", "Learn a button: press a pedal, pad or key, then pick the command it runs and add its arguments. With a command, it binds that line as typed. *MIDI input* is turned on if it was off."),
            new("/midi list", "Print the bindings, numbered. Works while a reply runs."),
            new("/midi on|off", "Turn *MIDI input* on or off: the bound devices are opened or let go."),
            new("/midi forget <n>", "Remove binding number `n` (as `/midi list` numbers them)."),
        ]),
        new("/model",
        [
            new("/model [<id>]", "Pick a model from the server's list, or set one by its id, as typed (the server is not asked). The list is A to Z with the model in use under the cursor; typing narrows it, Backspace erases, Esc clears it, a second Esc keeps the model. On the embedded LLM, it lists the installed embedded models. Ctrl+M runs it too."),
        ]),
        new("/monitor",
        [
            new("/monitor", "Open the monitors pane: a Layout tab (Extend all, Duplicate, Only one monitor, Make one primary) and a tab per monitor with its inputs; Enter on an input switches to it over DDC/CI. A monitor's This PC's input… row picks the input this PC is on. Right-click the home bar's 🖥️ for the same pane. Windows only."),
            new("/monitor list", "Print the monitors: number, name, connector, mode, primary, the current input and the inputs, with the layout. Works while a reply runs."),
            new("/monitor <monitor>", "Open the monitors pane on that monitor's tab: its number (the screen capture's, `monitor:2`) or its name, quoted when it has spaces."),
            new("/monitor <monitor> input <input>", "Switch the monitor's input: a name you gave it, a standard name (`hdmi-1`) or a code in hex (`0x1B`). Switching away the last monitor still showing this PC asks first. Off the desktop it needs an NVIDIA card, and this PC's input also adds the monitor back."),
            new("/monitor <monitor> pc <input>|now|auto", "Say which input of the monitor is this PC's: an input, now (the one it shows now) or auto (no pick: the cable guesses). Bare, it says what is set. It decides when a monitor shows another input."),
            new("/monitor <monitor> only", "Show the desktop on that monitor alone, turning the others off; it asks first when that monitor shows another input (your pick of this PC's input, else the cable)."),
            new("/monitor <monitor> primary", "Make the monitor primary: the taskbar and the desktop's origin move there."),
            new("/monitor extend", "Extend the desktop across every connected monitor, as Win+P's Extend."),
            new("/monitor duplicate", "Show the same desktop on every monitor, as Win+P's Duplicate; a duplicated monitor's inputs can't be switched until Extend."),
        ]),
        new("/msgclear",
        [
            new("/msgclear", "Clear this profile's message history, stored and in memory, after a yes."),
        ]),
        new("/net",
        [
            new("/net ping <host> [<count>]", "Ping one host (4 echoes by default, 10 at most): whether it answers, the loss and the round trips. As your own command, it ignores *Network tools reach*, the host lists and the turn's budget (except where `/net http` follows a redirect: those hops meet the reach, the lists and the blocked ports), and works with *Network tools* off; when the model's call would be refused, a dim line says so."),
            new("/net trace <host> [names]", "The route to one host, hop by hop (30 at most, about 45 seconds), with each hop's name when `names` is given."),
            new("/net port <host> <port>...", "Whether TCP ports (16 at most) are open, refused or silent, on each address the host has."),
            new("/net dns <name> [<type>] [<server>]", "Look a name up: A (the default) and AAAA through this machine's resolver; CNAME, MX, TXT, NS, SOA, PTR, SRV and CAA through the app's own client against this machine's DNS servers, or the server you name."),
            new("/net tls <host> [<port> [smtp|imap|pop3|ldap|rdp|none]]", "A TLS handshake (port 443 by default): the protocol, the cipher, the certificate's names, issuer, days left and chain problems. Ports 25, 587, 143, 110, 389 and 3389 speak their STARTTLS or RDP preamble first."),
            new("/net http <url> [head] [browser] [nofollow]", "Whether a web address answers: the status, each redirect with its status and time, the HTTP version, and headers such as server, cache-control and content-type; the page itself is never read. `head` asks with HEAD, `browser` sends a browser's headers instead of the app's own name, and `nofollow` stops at the first answer."),
            new("/net certs [<store>] [user|machine] [<words>]", "One of this machine's certificate stores (`my` by default, then `root`, `ca`, `trustedpeople`, `trustedpublisher`, `authroot`, `disallowed`, `webhosting`), soonest to end first, filtered by the words; nothing exported."),
        ]),
        new("/new",
        [
        new("/new", "Start a new conversation without clearing the screen."),
        ]),
        new("/open",
        [
            new("/open <file>", "Open a file from the working directory in its default app, as double-clicking it would (Tab completes the path). A folder is refused: `/explore` or `/browse` opens one. Works while a reply runs."),
        ]),
        new("/pasted",
        [
            new("/pasted view", "Open the picture viewer on the *Pasted images folder*, where pasted pictures and the Web UI's attachments are saved as their messages are sent. Works while a reply runs."),
            new("/pasted thumbs", "Open the thumbnail browser on the *Pasted images folder*. Works while a reply runs."),
            new("/pasted purge", "Delete every file in the *Pasted images folder* (pictures, and PDFs sent from the Web UI), to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Refused when the folder is the profile's `images` folder itself. Waits for a running reply."),
        ]),
        new("/pdf",
        [
            new("/pdf <file> [to=<path>] [paper=letter|a4|legal] [landscape] [overwrite]", "Make a PDF of a file in the working directory, beside it unless `to=` names a file or folder (a plan or audit under `.neon` goes at the top); an existing PDF is replaced only with `overwrite`. Markdown keeps its headings, tables, lists, links, colored code and the pictures beside it; text and code become a colored listing; HTML prints as the page, without its scripts or anything outside the working directory; a picture is fitted to one page. Options go anywhere. *PDF engine* chooses what makes it: Edge, Chrome or Brave, or without one Microsoft Print to PDF (Markdown, text and pictures, in black and white). Alone, `/pdf` shows how to use it."),
            new("/pdf <url> [to=<path>] [overwrite]", "Make a PDF of a web page (`http://` or `https://`) as the browser shows it, once *Web browser network mode* allows its address. The page keeps its own layout, so `paper=` and `landscape` are not taken. A link that is a PDF already is refused: `web_fetch` reads it and `download_file` saves it."),
            new("/pdf reply [<options>]", "Make a PDF of the last reply, formatted as Markdown."),
            new("/pdf merge <file> <file>… [to=<path>] [overwrite]", "Join PDFs of the working directory into one, in the order given (quote a name with spaces, or give `paths=a.pdf,b.pdf`), named after the first (`a-merged.pdf`) unless `to=` names a file or folder. Every edit needs Edge, Chrome or Brave, whatever *PDF engine* says, and leaves the original as it is unless `to=` names it with `overwrite`. A PDF locked with a password is refused. A file named like a verb (`merge`) is made a PDF of instead."),
            new("/pdf extract|delete <file> pages=<pages> [to=<path>] [overwrite]", "Copy the pages given into a new PDF (`report-p2-5.pdf`), or write the PDF without them (`report-edited.pdf`; never every page). Pages are physical numbers: `3`, `2-5`, `5-` to the end, or `1,3,7-9`."),
            new("/pdf rotate <file> angle=90|180|270 [pages=<pages>] [to=<path>] [overwrite]", "Rotate pages clockwise, every page when `pages=` is left out, into `report-rotated.pdf`; `angle=-90` rotates the other way. A form is the model's to fill: ask it, and `pdf_edit` sets the fields `read_pdf` lists."),
        ]),
        new("/perfbar",
        [
            new("/perfbar [off|text|gauge|led]", "Show or hide the performance bar (*Performance bar*). Alone, it hides the bar or shows it again with its last meters (CPU, RAM, GPU and VRAM the first time); `off` hides it, and a look (`text`, `gauge`, `led`) sets that look and shows the bar. Works while a reply runs."),
            new("/perfbar edit", "Choose the bar's meters, their order and their sides on the *Performance bar* checklist. Enter or Space checks a meter, Shift+←/→ pins it a group over (left, center, right), Shift+↑/↓ moves it, Shift+Home/End to its group's top or bottom, Delete unchecks; `a`, `n` and `d` pick all, none or the default; `h` hides or shows the bar, keeping its items."),
        ]),
        new("/plan",
        [
            new("/plan <requirement>", "Have the model research with read-only tools and present a plan before anything changes; you approve it on the pane or with `/plan approve`."),
            new("/plan [show]", "While planning, say where the plan stands."),
            new("/plan <detail>", "While planning, add detail."),
            new("/plan approve [--fresh|--ralph [passes]]", "While planning, approve the presented plan by typing instead of on the pane (you may edit the file first). `--fresh` clears the conversation first; `--ralph` runs it as a Ralph loop (see `/plan ralph`), a number capping this run's passes (0–200). A plan that may not suit a loop (steps that aren't `- [ ]` lines, one long step, steps with no `Done when:` line, too long to send whole, no check with the reviewer off) asks first; no leaves it presented. A plan with no `- [ ]` steps is refused."),
            new("/plan cancel", "While planning, leave plan mode; the file is kept, marked `canceled`."),
            new("/plan save [<name>]", "While planning, keep a reply that looks like a plan as the plan when the model never called `present_plan` (a notice says so), and bring up the approval pane."),
            new("/plan gaps [model|advisor|any|confirm] [passes]", "While planning, review the presented plan pass after pass until passes in a row find no gaps, then bring the approval pane back; the pane's *Close gaps…* does the same. *Plan gap clean passes* says how many in a row (2 by default), each pass after a clean one told to look again somewhere new. `model` reviews alone (the default), `advisor` has an advisor find the gaps each pass, `any` consults advisors where a role fits, and `confirm` has the model close the gaps and an advisor check once it finds none. Esc stops it and a message pauses it; *Plan gap max passes* caps the passes, and a number (0–100, 0 for no cap) caps this run instead. A server failure is tried once more, and a pass that reports nothing is asked once."),
            new("/plan gaps resume", "While planning, go on with a gap review your message paused, at its next pass with its clean streak kept; refused once the plan changed since."),
            new("/plan chat", "Start plan mode to talk a plan through first: nothing is sent, your first message opens it, and the model writes the plan only when you ask (or /plan ready). While planning, it turns talking back on."),
            new("/plan ready", "Ask for the plan now; once one is presented, open its approval pane on the current revision without a new turn."),
            new("/plan open <name>", "Pick a plan up again, in or out of plan mode (names complete from `.neon/plans/`). Plan mode turns on over that file, the file goes back to `draft`, and the model reads it and asks what should change; `/plan approve` then carries out only the unticked steps."),
            new("/plan open <name> --chat", "Pick a plan up to talk it through: plan mode turns on over that file as `/plan open <name>` does, but nothing is sent; your next message starts the talk, `/plan ready` asks for the revised plan and `/plan approve` starts it as it stands. `--chat` may come first."),
            new("/plan open [--chat]", "Pick a plan from a list of the plans with their status and progress, the highlighted one's path and requirement under it; type to filter. Enter opens it (with `--chat`, to talk it through), `o` opens, `c` opens to talk and, outside plan mode, `l` runs it as a Ralph loop."),
            new("/plan edit <name>", "Open a plan file in its default app (an editor) to change it by hand, in or out of plan mode; plan mode is left as it is. Names complete from `.neon/plans/`, the template's too. At the PC only."),
            new("/plan edit", "Pick a plan to open in its default app from the plans list, the template included; Enter opens the highlighted one, type to filter."),
            new("/plan template", "Write an example plan in the shape the Ralph loop runs well to `.neon/plans/plan-template.md`, replacing an older copy: a header with example checks, then Goal, Context, Steps with `Done when:` lines (one starting `By hand:`, for a check only a person can make), Files and areas, Risks and Verification. Copy it to a new name before you fill it in: the template itself is never opened or run as a plan."),
            new("/plan ralph [<name>] [passes]", "Outside plan mode, run a plan as a Ralph loop: each pass a fresh conversation that does the next unticked step and reports with `finish_step`, then the app runs the plan's `verify:` command (asked once, with the plan) and a review before the step stands; the passes are logged in `ralph.md` beside the plan. A step whose `Done when:` starts with `By hand:` is asked of you after its pass (it works, redo with a note, or stop), and a resume asks again first. When it ends, the next message starts a new conversation (a typed line that paused it stays in the pass's). Bare, it resumes a paused loop, else lists the plans to pick one. Esc stops it and a message typed during a pass pauses it after that pass; *Ralph loop max passes* caps the passes, and a number (0–200) caps this run. Its confirm also names what may not suit a loop: steps that aren't `- [ ]` lines, one long step, steps with no `Done when:` line, a step with sub-steps whose check is `By hand:`, or a plan too long to send whole. A plan with no `- [ ]` steps is refused before any confirm."),
        ]),
        new("/print",
        [
            new("/print <file> [printer=<name>] [copies=<n>] [pages=<range>] [landscape]", "Print a file from the working directory: text and code as a listing, Markdown formatted, a picture fitted to one page, each page headed with the file's name, the time and *page N of M*. Anything else (a PDF, a Word or Excel file) goes to the program the system has for it, on the default printer, without the options. `printer=` matches a name or part of one (`printer=color`; quote a name with spaces); copies are 1–10; pages are `3`, `1-3`, `4-` or a list such as `1,3-5`. Options go anywhere. *Print action policy* never applies to this command."),
            new("/print reply [<options>]", "Print the last reply, formatted as Markdown."),
            new("/print printers", "List the installed printers in a pane, marking the system default and *Print default printer*. Alone, `/print` shows how to use it and lists them too."),
        ]),
        new("/private",
        [
            new("/private", "Make this conversation [private](INTERFACE.md#private-conversations): nothing of it is saved from here. A saved one's session and input lines are deleted after a yes. Waits for a running reply."),
            new("/private new", "End this conversation as `/clear` does and start a private one; a saved one stays saved."),
            new("/private off", "End the private conversation as `/clear` does; the next one is saved as usual. Refused under `--private` or `NEONSIDEKICK_PRIVATE`."),
        ]),
        new("/process",
        [
            new("/process", "List the background processes on a pane, the model's (`run_command` with `background`) and your `/cmd --bg` ones: the id, running or how it ended, how long it has run, the shell and the command. Enter or a double-click opens one in the process window; **kill** (`k`) stops the highlighted one after a yes; the filter button (`f`) steps from all to the running ones, the ended ones and back. The toolbar's ⚡ opens it too, as does a double-click on the ⚡ count on the rule under the input line."),
            new("/process <id>", "Open the process window on one process (any unique start of its id; Tab completes it). It shows the output live, following the newest line while at the bottom, stderr in the warning color, its state in the title. Scroll, select and copy as in the log window; Tab brings the terminal forward, and `/process` with another id switches the window to that process. Ctrl+K twice within 3 seconds stops it: the chat says you stopped it, and the model hears so on its next turn."),
        ]),
        new("/profile",
        [
            new("/profile [<name>]", "Switch profiles for this run: alone, a picker (a typed letter jumps to the next profile starting with it; `+` or its top row adds one, copying this profile's settings or starting fresh); with a name, straight to that one. Each start opens `neon` unless `--profile`, `NEONSIDEKICK_PROFILE` or a desktop shortcut names another. Profiles whose name starts with `_` stay off the picker and the name list unless loaded; `/profile _name` still switches to one. Ctrl+P runs the bare `/profile`."),
            new("/profile add|delete <name>", "Create or delete a profile."),
            new("/profile add <name> --fresh", "Create a profile from the default settings, copying nothing: no server, keys, memories or saved prompts."),
            new("/profile rename <name> <new-name>", "Rename a profile."),
            new("/profile reset [<name>] [--all]", "Reset a profile to the defaults (the loaded one when no name is given), keeping its URLs, paths, keys, avatars and the server in use; `--all` resets those too."),
            new("/profile push|pull <name>", "Copy every setting but the working directory to another profile (`push`) or from it into this one (`pull`). A pull clears the conversation; a section pulled (the forms below) applies at once, like a settings change, and the conversation stays."),
            new("/profile push|pull keys <name>", "Copy the six API keys (*LLM API key*, *Anthropic API key*, *OpenAI API key*, *Home Assistant API key*, *YouTube API key*, *Web metasearch Brave API key*) to another profile or from it, after a yes. They are mirrored: a key the source lacks is cleared in the target. Only saved keys are copied, encrypted ones as they are; a key set only by a `NEONSIDEKICK_*` variable is not."),
            new("/profile push|pull servers <name>", "Copy the server settings to another profile or from it, after a yes, replacing the target's. They are which server, model and reasoning (*LLM server scan mode*, *LLM URL*, *LLM model*, *LLM reasoning*), *LLM one local model*, *LLM reasoning estimate*, every model's sampling overrides and *LLM sampling from Hugging Face*, and the rows of the Embedded, Docker, Anthropic and OpenAI tabs but the API keys and *Embedded download mode*. The saved values are copied, not a `--url` or variable that overrides only this run; installed embedded models are shared by every profile already."),
            new("/profile push|pull homeassistant <name>", "Copy the Home Assistant settings, the *Home Assistant API key* included, and the home bar (items, sides, names, emoji) to another profile or from it, after a yes, replacing the target's. Safe services come too; the saved values are copied, not a variable's."),
            new("/profile push|pull toolbar <name>", "Copy the toolbar's setup (its items, their order and sides, and what a bare `/toolbar` brings back) to another profile or from it, after a yes, replacing the target's."),
            new("/profile push|pull perfbar <name>", "Copy the performance bar's setup (its meters, their order and sides, its look, and what a bare `/perfbar` brings back) to another profile or from it, after a yes, replacing the target's."),
            new("/profile push|pull statusbar <name>", "Copy the Status bar's setup (its sections, their order and sides) and *Hints bar* to another profile or from it, after a yes, replacing the target's."),
            new("/profile push|pull barorder <name>", "Copy *Toolbar order* (the bars' top-to-bottom order) to another profile or from it, after a yes, replacing the target's."),
            new("/profile push|pull allowed <name> [overwrite]", "Copy *Shell allowed commands* to another profile or from it, after a yes: added to the target's list, or replacing it with `overwrite`."),
            new("/profile push|pull history <name> [overwrite]", "Copy the message history to another profile or from it: added to the target's, or replacing it with `overwrite`. Refused while the target has *Keep message history* off."),
            new("/profile push|pull memory <name> [overwrite]", "Copy the memories to another profile or from it, after a yes: added to the target's (duplicates skipped), or replacing them with `overwrite`. *Memory mode* has no say."),
            new("/profile push|pull prompts <name> [overwrite]", "Copy the saved prompts (`/prompts`) to another profile or from it, after a yes: added to the target's (ones it has skipped), or replacing them with `overwrite`."),
            new("/profile push|pull mcp <name> [overwrite]", "Copy the profile's own MCP servers (its `mcp.json`, not the home's) to another profile or from it, after a yes: servers the target lacks are added, its comments kept, and a same-named one is replaced only with `overwrite`. Their env, headers and args go as written. A copied server takes the place of a home server of that name, and a pull reconnects."),
            new("/profile push|pull links <name> [overwrite]", "Copy the Browser window's saved links to another profile or from it, after a yes: added to the target's (an address it has skipped), or replacing them with `overwrite`."),
            new("/profile push|pull youtube <name> [overwrite]", "Copy the saved YouTube videos and playlists, with where each was left, to another profile or from it, after a yes: added to the target's (one it has skipped), or replacing them with `overwrite`."),
            new("/profile push|pull midi <name> [overwrite]", "Copy the MIDI bindings (`/midi`) to another profile or from it, after a yes: added to the target's (its own kept for a button both bind), or replacing them with `overwrite`."),
            new("/profile push|pull monitors <name> [overwrite]", "Copy *Monitor input names*, *Monitor inputs hidden* and *Monitor PC inputs* to another profile or from it, after a yes: added to the target's (its own kept), or replacing them with `overwrite`. A bare push or pull carries them too, replacing them."),
            new("/profile push|pull commands <name> [overwrite]", "Copy the profile's custom commands (its `commands` folder, subfolders kept) to another profile or from it, after a yes. A same-named file is skipped, or replaced with `overwrite`; a link is never followed. It ends with what was copied, skipped and failed, and Esc stops it."),
            new("/profile push|pull skills <name>", "Copy the profile's own skills to another profile or from it, after a yes. One whose folder or name the target's skills have is skipped, never replaced. A copy starts with no history, and takes the place of a global skill of that name."),
            new("/profile push|pull policestrings <name> [overwrite]", "Copy *Shell police forbidden strings* to another profile or from it, after a yes: added to the target's list, or replacing it with `overwrite`."),
            new("/profile push|pull persona <name> [overwrite]", "Copy `persona.md` (the persona) to another profile or from it, after a yes. One already in the target is replaced only with `overwrite`."),
            new("/profile push|pull operata <name> [overwrite]", "Copy `operata.md` (the operating rules) to another profile or from it, after a yes. One already in the target is replaced only with `overwrite`."),
            new("/profile push|pull vocalia <name> [overwrite]", "Copy `vocalia.md` (the spoken-reply directive) to another profile or from it, after a yes. One already in the target is replaced only with `overwrite`."),
            new("/profile push|pull avatar user|model <name>", "Copy the *User avatar* (`user`) or the *Model avatar* (`model`) to another profile or from it, after a yes, replacing the target's. A profile with none has nothing to copy."),
            new("/profile edit|reload", "Open `profile.json` in your editor (`edit`), or read it back and reconnect only what changed (`reload`)."),
        ]),
        new("/project-init",
        [
            new("/project-init [<focus> ...]", "Draft this folder's `NEON.md` for the model: the app surveys the folder (files, build files, README, other assistants' rule files, recent commits, project skills), then one read-only turn writes a draft, shown on a pane: Write, View the change, Revise or Cancel. An existing `NEON.md` is improved; with only `AGENTS.md` or `CLAUDE.md` it asks which to write. It starts a new conversation (the last one is in `/sessions`); the write can be taken back with `/undo`. Words after it are a focus."),
        ]),
        new("/prompts",
        [
            new("/prompts", "Open your saved prompts, the messages you send often; Enter or a double-click sends one, or queues it while a reply runs. `d` puts one on the draft line instead, in place of what is there; the old draft goes to the history, so Up brings it back. `a` adds one, `s` saves the draft as one, `e` edits (a prompt of several lines in your draft editor), `m` saves one as a custom command, `r` or Del removes and `c` clears the list (each removal after a yes); Shift+↑↓ and Shift+Home/End move a prompt. Type to filter. The toolbar's 📣 and Ctrl+Alt+P open it, keeping the draft for `s`. Works while a reply runs."),
            new("/prompts <n>", "Send saved prompt n, its number in `/prompts`, as if typed; while a reply runs it is queued. Headless, it is printed."),
            new("/prompts save <text>", "Save the rest of the line as a prompt, a pasted block of several lines too."),
            new("/prompts list [--clear]", "Print the saved prompts, numbered; `--clear` takes them all off the list, after a yes (headless: without asking)."),
            new("/prompts remove <n>", "Take saved prompt n off the list."),
        ]),
        new("/queue",
        [
            new("/queue [clear]", "List and prune the messages queued during a reply; Enter or Del removes one (it asks); **⊠ clear all** (`x`) drops them all, and `/queue clear` does so without the pane. **mode: …** (`m`) and **cancel: …** (`c`) on the title row step *Queue mode* and *Queue cancel mode*, on the empty queue too. While the queue is held (*Queue cancel mode* `hold`, after a canceled reply), and always under *Queue mode* `manual`, **➤ send** (`s`) sends the next message now (under a reply, under `manual` only, when it ends), and `/queue send` does so without the pane. The toolbar's ⏳ and Ctrl+Q open it; Ctrl+Alt+Q runs `/queue clear`."),
            new("/queue send", "Send the next queued message now, as **➤ send** does. At the idle line it works while the queue is held or under *Queue mode* `manual`; under a reply only under `manual`, and the message goes when the reply ends. Otherwise the queue sends by itself and nothing is taken off it."),
            new("/queue mode automatic|manual|off", "Set *Queue mode*: `automatic` queues what you send during a reply and sends it when the reply ends, `manual` queues every message for **➤ send**, `off` keeps no list. Works while a reply runs."),
            new("/queue cancel hold|drain|empty", "Set *Queue cancel mode*, what a canceled reply does to the queue: `hold` keeps it until your next message has run, `drain` sends the next one at once, `empty` drops them all. Works while a reply runs."),
        ]),
        new("/read",
        [
            new("/read [<file> [<n>]|<n>]", "Read a text file, a PDF, a Word document or a PowerPoint deck from the working directory aloud as a reply (a PDF's first 40 pages, read with Edge, Chrome or Brave and joined back into sentences; a deck's slide titles as sentences; Esc stops the read; a spreadsheet isn't read aloud). Alone, it resumes; a number starts from that sentence (a file named only with digits is typed `./5`). On an empty line, Space pauses and resumes, and ←/→ step a sentence back or forward (while paused they only move the position, and Space or `/read` plays from there). The hints bar shows the keys that apply: `← → ␣ pause`, `← → ␣ play` or `␣ replay`."),
        ]),
        new("/reasoning",
        [
            new("/reasoning [none|low|medium|high|xhigh]", "Pick or set the reasoning effort (*LLM reasoning*). Ctrl+R runs it too."),
        ]),
        new("/rename",
        [
            new("/rename [<name>]", "Rename the current session, as `/sessions title` does: a name is set at once (after the reply, under one); alone, it opens the rename box with the current name, and works while a reply runs. There is nothing to rename before the first reply. Ctrl+N runs it too."),
        ]),
        new("/render",
        [
            new("/render view", "Open the picture viewer on the *Render output folder*, where `render_picture`, `render_chart` and `render_collage` save their pictures. Works while a reply runs."),
            new("/render thumbs", "Open the thumbnail browser on the *Render output folder*. Works while a reply runs."),
            new("/render purge", "Delete every file in the *Render output folder*, to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Refused when the folder is the profile's `images` folder itself. Waits for a running reply."),
        ]),
        new("/rewind",
        [
            new("/rewind [<n>]", "Go back to an earlier message. A list of the messages you sent opens (the cursor on the last, or n back); after a yes, the picked message and everything after it leave the conversation, and its text returns to the input row, pictures, PDFs and pasted blocks included, to edit and send again. A stored session loses the same turns. When those turns changed files through the file tools, it asks **Conversation and files** (the files put back too, as `/undo` does), **Conversation only** or Cancel; shell commands, git, shares and databases aren't undone either way. Messages compacted into a summary cannot be picked. Esc twice on an empty input line opens it too."),
            new("/rewind [<n>] files", "The same, the cursor on **Conversation and files**: revert the files those turns changed as well. Files you changed since are asked about: restore over them (yours to the Recycle bin first) or skip them."),
        ]),
        new("/sampling",
        [
            new("/sampling", "Edit the per-model sampling overrides on a pane (*LLM sampling*)."),
            new("/sampling <field> <value>|clear", "Set or clear one of the connected model's values: `temperature`, `top_p`, `top_k`, `min_p`, `presence_penalty`, `frequency_penalty` or `repetition_penalty` (`repeat_penalty` too)."),
            new("/sampling extra <json>|clear", "Set the extra request body as a JSON object, or clear it (`{}` clears it too)."),
            new("/sampling clear", "Clear every override of the connected model."),
            new("/sampling off|on", "Switch the connected model's tab off, so it gets the server's own defaults with your values kept, or back on."),
        ]),
        new("/screen",
        [
            new("/screen", "Capture the monitor the app is on and put the screenshot on the input line as `[Image #N]`. It is saved in the *Screen output folder* under the profile's `images` folder, and opens in the picture viewer under *Screen preview*. As your own command, it skips *Screen tools* and *Screen policy*."),
            new("/screen all|desktop", "Capture every monitor as one picture."),
            new("/screen monitor:<n>", "Capture monitor n (`/screen list` numbers them; `monitor <n>` works too)."),
            new("/screen window:<id>|<title-words>", "Capture one window, even when another covers it: by its id from `/screen list`, or words of its title (or its process name)."),
            new("/screen behind", "Capture the window right behind the app's own: the one you were just in."),
            new("/screen list", "List the monitors and the windows (front to back) in a pane, with the target that names each; the argument list after `/screen ` offers them too."),
            new("/screen view", "Open the picture viewer on the *Screen output folder*. Works while a reply runs."),
            new("/screen thumbs", "Open the thumbnail browser on the *Screen output folder*. Works while a reply runs."),
            new("/screen purge", "Delete every screenshot in the *Screen output folder*, to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes. Refused when the folder is the profile's `images` folder itself. Waits for a running reply."),
        ]),
        new("/server",
        [
            new("/server [<url>|embedded|claude-code|docker|docker:<container>]", "Pick an LLM server found on the usual ports, or set one by URL (with its `http://` or `https://`). The list also offers the Anthropic and OpenAI APIs (each when enabled with a key), Claude Code (under *Claude Code server enabled*, when it is found), the installed embedded models (under *Embedded servers enabled*) and the chosen Docker containers (under *Docker servers enabled*). The model and reasoning pickers follow, and one reconnect applies all three. With nothing to list and nothing connected, the Connect a model page opens. `embedded` lists only the installed embedded models (install one on `/settings` › Servers › Embedded); `claude-code` picks Claude Code; `docker` lists only the chosen containers, and `docker:<container>` switches to one, whose model is the one it serves, so no model picker follows. Ctrl+S runs it too."),
        ]),
        new("/services",
        [
            new("/services [computer:<name>] [state:running|stopped|failed|all] [<words>]", "Show a computer's services on a pane: Running, Stopped, Failed and All as tabs, `r` to read again, `c` for another offered computer; type to filter. Enter opens a service's page with **copy**, **ask** and, on a computer whose entry says `\"access\": \"readwrite\"`, the actions its `controlActions` allow (start, stop, restart, start type), each asking first. Your own hand: it skips *Service writes* but every other check of the order. Without the pane, and from the Web UI, it lists the services. Windows only."),
        ]),
        new("/sessions",
        [
            new("/sessions [<id>]", "List the stored sessions on a pane, or restore one by its id (`#12` works too); a session that worked in another folder offers to switch to it. Ctrl+Y runs it too."),
            new("/sessions here", "List only the sessions of the working folder in force; a session saved without a folder isn't listed. Works while a reply runs."),
            new("/sessions purge <id>|all", "Delete one stored session, or every one."),
            new("/sessions purge older <age>", "Delete the sessions older than an age: a number of days (`30`) or a duration (`12h`, `90m`, `2 hours`, `1d 6h`)."),
            new("/sessions title [<text>]", "Rename the current session; alone, it opens a box with the current name (as a double-click on the name above the input row does). Works while a reply runs."),
            new("/sessions export [<id>] [md|html]", "Write a session (this one without an id) to Markdown with Obsidian properties and its pictures in a folder beside it, or to one HTML page in your theme. It goes into the working folder and never replaces a file; a session's `export` on the pane does the same."),
        ]),
        new("/settings",
        [
            new("/settings", "Open the settings pane (`//` too); a letter typed on a tab searches every setting. Ctrl+/ runs it too."),
            new("/settings <words>", "Search every setting (`/settings`, `/tools`, `/skills`, `/mcp`) by its name, tab or description; Enter edits the row found."),
            new("/settings changed", "List the settings that differ from their defaults, each with its default; Enter edits a row, `r` puts it back to its default."),
            new("/settings export [<path>]", "Write the settings to a zip to carry to another computer: each profile's settings, prompt files, configs (not the browser's history), skills, commands and workflows, and the home's themes, voices, skills, commands, workflows and connection files. It lands in Downloads, or at the path, and never overwrites. Keys stay encrypted for this computer."),
            new("/settings import [<zip>]", "Add a settings zip's profiles as new ones (`<name>-imported` when the name is taken) and its home files where none exists, never overwriting. Settings that describe the old computer, and profile keys this one can't read, are reset. Without a zip, list the zips in Downloads."),
        ]),
        new("/shopping",
        [
            new("/shopping", "Open the shopping list on a pane, in the active store's aisle order: each aisle a heading over its items, the ticked ones last. Enter or Space ticks an item; `i` adds items (typed, or from the recently bought), `p` places the highlighted one at an aisle, `+` and `-` change its quantity, `n` renames it, `r` removes it, `a` ticks every item (or unticks them all), `c` clears the ticked ones and `s` opens the stores' manager. The toolbar's 🛒 opens it too; without the pane, the list is printed."),
            new("/shopping add [<items>]", "Put items on the list, separated by commas; a quantity may lead or follow one (`2 milk`, `eggs x3`). An item already there gets the quantity added. Alone, the add page on the pane: type new items, or Enter on one bought before (the most often first) to add it again."),
            new("/shopping check|uncheck|remove <item>", "Tick an item as bought, untick it, or take it off the list, by its name or its number in the order added."),
            new("/shopping rename <item> to <new-name>", "Rename an item, by its name or its number in the order added; its quantity and tick are kept, and it moves to wherever the store places the new name. A name already on the list merges the two, their quantities added."),
            new("/shopping list [<store>]", "Print the list in the active store's aisle order, or the one named."),
            new("/shopping clear [all]", "Remove the ticked items; `all` empties the whole list, after a yes."),
            new("/shopping store [<name>]", "List the stores and the active one's layout; with a name, shop there: the list follows its aisles."),
            new("/shopping store rename <name> to <new-name>", "Rename a store; its reference folder is renamed to match (or left as it was, with the reason, if it cannot be moved). *Shopping stores* (`/tools` › Home › Shopping, or `s` on the `/shopping` pane) adds, renames, removes and reindexes stores on a pane."),
            new("/shopping store add|remove <name>", "Add a store (its reference folder is made), or remove one with its layout, after a yes."),
            new("/shopping export [<store>] [verbose]", "Write the items left to buy at the active store, or the one named, to a new `shopping-list-<time>.md` in the working directory (the local time: `shopping-list-20261011-162530.md`). The compact form is a heading naming the store, then a line per aisle; `verbose` puts a heading per aisle over a checkbox per item."),
            new("/shopping print [<store>] [verbose]", "Print the items left to buy at the active store, or the one named, through `/print`'s printer settings: compact (a line per aisle), or roomy with `verbose`."),
            new("/shopping reindex [<store>]", "Read the active store's reference documents again, or the named one's: every PDF, text file and picture in its folder under `db\\shopping\\reference`. A changed file is read again on its own; this reads them all."),
        ]),
        new("/shortcut",
        [
            new("/shortcut [<profile>] [--log]", "Put a shortcut on the desktop, `NeonSidekick (<profile>)`, that starts the app in the exe's folder on the loaded profile, or the one named (as `--profile <name>`). With `--log` it also writes a log, `logs\\neon-<profile>-{ts}.log` beside the exe, named by the time it starts. One already there is replaced; on a Mac it is a `.command` file. Each profile is offered it once, at start or on switching to it (No, Yes, or Yes with a log)."),
        ]),
        new("/skills",
        [
            new("/skills", SkillsForm(mac: false)),
            new("/skills add <source> [--global|--profile]", "Install an Agent Skill from the web after a preview: search words, `owner/repo[/skill]`, a GitHub URL (the repository, a `/tree/…` folder or a `SKILL.md`) or a `.zip` URL. A pane asks where it goes (the cursor on Cancel); `--global` and the global choice only while *Global skills* is on. Refused while a reply runs."),
            new("/skills purge list|commit <age>", "List the skills unused for that long (`list`; `30` days, `12h`, `90m`), deleting nothing, or delete them, folder and record, after a yes that lists them (`commit`)."),
        ]),
        new("/splash",
        [
            new("/splash", "Start a new conversation and show the splash screen."),
            new("/splash view", "Open the picture viewer on the profile's splash pictures (`images\\splash`), made when missing; an empty folder means the built-in pictures show. Works while a reply runs."),
            new("/splash thumbs", "Open the thumbnail browser on the profile's splash pictures. Works while a reply runs."),
            new("/splash purge", "Delete every splash picture of the profile, to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good, after a yes; the built-in pictures show again. Waits for a running reply."),
        ]),
        new("/stt",
        [
            new("/stt [on|off]", "Turn voice input on or off (*STT input*)."),
            new("/stt wake [on|off]", "Turn the wake word on or off (*STT wake*); off turns the interrupt off too."),
            new("/stt interrupt [on|off]", "Turn the wake-word interrupt during a spoken reply on or off (*STT interrupt*); it needs the wake word on."),
        ]),
        new("/sys",
        [
            new("/sys persona [reset]", "Edit `persona.md` (the persona) in your editor, or reset it to the default."),
            new("/sys persona template [<id>]", "List the advisor templates, or write one's persona to `persona.md` after a yes."),
            new("/sys operata [reset]", "Edit `operata.md` (the operating rules) in your editor, or reset it to the default. A missing file is created with the rules in use now, the sentences for the tools that are on included."),
            new("/sys vocalia [reset]", "Edit `vocalia.md` (the spoken-reply directive, added last to every spoken reply; empty by default) in your editor, or remove it."),
        ]),
        new("/tasks",
        [
            new("/tasks [computer:<name>] [folder:<path>] [state:ready|running|disabled|all] [microsoft] [<words>]", "Show a computer's scheduled tasks on a pane: Ready, Running, Disabled and All as tabs, `r` to read again, `c` for another computer, `f` for a folder, `w` to show Windows' own under \\Microsoft\\. Enter opens a task's page (its triggers in words, its actions, who it runs as, its last result) with **copy**, **ask**, **history** (its runs on `/eventlog`, when the Task Scheduler's log is on) and the actions its computer allows (run, end, enable, disable), each asking first; privileged tasks are guarded. Windows only."),
        ]),
        new("/terminal",
        [
            new("/terminal [<folder>]", "Open a terminal window in the working directory, or in a folder under it (Tab completes the folder): Windows Terminal, or a console window without it. Ctrl+. runs it too."),
        ]),
        new("/theme",
        [
            new("/theme [<name>]", "Switch the color theme (*Theme*), built-in or your own. Alone, it lists the themes, previewing the highlighted one beside the list when the window is wide enough. On the pane, a typed letter jumps to the next theme starting with it, → edits the highlighted theme (the list comes back after) and Del deletes one of yours (after a yes). The theme changes on Enter, or, when a Del took the one in force, as the list closes. During a reply, it runs when the reply ends; Ctrl+Z runs it too."),
            new("/theme export <name> [<new-name>]", "Write a theme to the `themes` folder as a file to edit, under a new name if one is given."),
            new("/theme delete <name>", "Delete one of your themes, after a yes: to the Recycle bin while *File deletes to Recycle bin* is on (a drive with no bin deletes for good), else for good. A built-in can't be deleted; deleting a file that replaces a built-in brings the built-in back. Deleting the theme in force puts the default in force."),
            new("/theme edit [<name>]", "Edit a theme's colors in a pane, previewed live, with pairs that read poorly listed; alone, the theme in force. Enter opens a hue, saturation and lightness picker or takes a hex value. A built-in offers its `<name>-custom` copy. Saving the theme in force redraws the screen in it."),
        ]),
        new("/timer",
        [
            new("/timer [<duration> [<name>]]", "List the timers, or start one: `10m`, `90s`, `1h30m`, `5 min` (a bare number is minutes), up to 24 hours."),
            new("/timer stopwatch [<name>]", "Start a stopwatch that counts up (called `stopwatch` without a name); again, it says how long it has run. `/timer stop <name>` stops it and says the time."),
            new("/timer stop <name>|all", "Stop one timer or stopwatch, or every one."),
        ]),
        new("/toolbar",
        [
            new("/toolbar [on|off]", "Show or hide the toolbar (*Tool bar*): alone it hides the toolbar, or shows it again with the items it last had (the default items the first time); `on` and `off` say which. Works while a reply runs."),
            new("/toolbar edit", "Choose the toolbar's items, their sides and their order on the *Tool bar* checklist. Enter or Space checks an item, Shift+←/→ pins it left or right, Shift+↑/↓ moves it, Shift+Home/End to its group's top or bottom, Delete unchecks, and `+` adds a divider after it; `a`, `n` and `d` pick all, none or the default; `h` hides or shows the bar, keeping its items."),
        ]),
        new("/tools",
        [
            new("/tools", "Open the tools pane: switch the model's tools on or off on Offered, and edit each tool group's settings on its own tab. On Offered, typing narrows the list to the tools whose name or description holds the text; Backspace erases, Esc clears it, a second Esc closes. Ctrl+T runs it too."),
            new("/tools <group>", "Open a group's page: `ask`, `shell`, `files`, `image`, `web`, `advisors`, `docker`, `eventlog`, `network`, `services`, `tasks`, `directory`, `obsidian`, `sql`, `oracle`, `mysql`, `sqlite`, `duckdb`, `postgres`, `unc`, `ha`, `comfy`, `camera`, `print`, `shopping`, `timers`, `sessions`, `clock`, `help` or `monitors`. `shell` opens the *Shell command policy* picker (yolo asks first). Buttons at the top open related settings, and Esc comes back: `web`'s browser modes (`a`, `h`, `b`), `files`' browser mode (`b`), `image`'s edit mode (`e`), `advisors`' list (`a`), `obsidian`'s vault (`v`), `print`'s printer (`p`), `camera`'s watch, live, snap and screen (`w`, `l`, `s`, `c`), and the offered list of the database, UNC and ComfyUI groups. The toolbar's tool icons run it."),
            new("/tools shell allowed", "Open the *Shell allowed commands* list; Enter removes a prefix after a yes. This session's allows show above the saved ones; Enter on one forgets it for the session. The list's buttons `o`, `a` and `y` set *Shell command policy* to off, ask or yolo, the saved one lit (a press warns while a flag or variable overrides it); yolo asks first; Esc closes it. The toolbar's lock and Ctrl+Alt+T run it."),
            new("/tools shell police", "Open the *Shell police* on/off page; turning it off asks first, and **strings** (`s`) opens *Shell police forbidden strings*. The toolbar's officer and Ctrl+Alt+O run it."),
        ]),
        new("/tree",
        [
            new("/tree [<path>]", "Show a tree of the working directory, or a path in it, in a pane, at most *File /tree max entries* long. Hidden, system and dot entries show only when *File browser/tree mode* is `show-hidden`; `.git` folders are left out unless you name one as the path."),
        ]),
        new("/tts",
        [
            new("/tts [on|off]", "Turn speech output on or off (*TTS output*)."),
        ]),
        new("/undo",
        [
            new("/undo [<n>]", "Put back the files the last turn (or the last n turns) changed through the file tools, the conversation kept; it lists the files and asks first. Files changed since are asked about: restore over them (yours to the Recycle bin first) or skip them. Files a turn made go to the Recycle bin. Only turns the model still sees can be undone, and Ralph passes and botchat turns aren't checkpointed; shell commands, git, shares, the vault, databases and MCP tools aren't undone. The next message tells the model what came back. There is no redo."),
            new("/undo purge [all]", "Delete the file checkpoints of this working folder (every conversation's), or with `all` of every folder in the profile, after a yes naming what it frees; deleted for good, never to the Recycle bin, so those turns can no longer be undone."),
        ]),
        new("/update",
        [
            new("/update", "Show the newest version's notes, with Install (`i`) and Later (`l`), asking GitHub unless the start's check found it within the hour. Install downloads and verifies it while you keep chatting, and it installs when you quit. While one is under way, it offers to cancel. A double-click on the 📦 marker on the lower rule opens it too."),
            new("/update notes", "Print the release notes of the version running. They're saved with the update, so this works offline."),
            new("/update rollback", "Go back to the earlier version when you quit, after checking its files. Nothing happens until then, and `/update cancel` takes it back."),
            new("/update cancel", "Stop a download, delete a downloaded update or a partial one, including one that failed its test start, or take back going back."),
        ]),
        new("/usage",
        [
            new("/usage", "Open the Context tab: what fills the window, with Space and Enter on its rows, then the replies' trend, the token table and records; a `~` marks an estimate (*LLM reasoning estimate*). Its Bench tab shows each model's results, and its Automata tab holds the prompt, the tools, the skills, the memory and the project notes; `/usage sysprompt` writes the system prompt to a file. Ctrl+U runs it too."),
            new("/usage context", "Open the same tab as `/usage`: what fills the context window (the system prompt, each tool group, the history, pictures and thinking), each row's share of it. Enter on a group lists its tools under it, Space switches one; the groups switched off sit under one Off row. Space on Thinking switches *LLM preserve thinking*, Enter opens its page."),
            new("/usage bench", "Open it on the Bench tab (`models` also works): each model in use (turns, sessions, tool calls a turn, error and cancel rates, output a turn and speed, from the saved sessions), its latest `/bench` verdict per test at each reasoning level, your setup marked, and the recent runs. Turns a command answered (`/cmd`, `/advisor`, `/claude`) are left out."),
            new("/usage sysprompt [conversation] [to=<path>]", "Write the system message and every tool offered to `neon-sysprompt-<timestamp>.md` in the working folder, or at `to=` (a file or a folder in it), never over a file. With `conversation`, this conversation's messages too (pictures as placeholders): mind it before a commit."),
            new("/usage automata|prompt|tools|skills|memory|project", "Open it on the Automata tab, on that sub-tab (Prompt for `automata`): Prompt is the system message's persona, rules, and plan mode, MCP server notes or the voice directive when they apply; Tools each tool it offers, grouped; Skills the skills block's directive and each skill it offers; Memory what memory sends and costs, read-only (`/memory` manages it); Project the working folder's notes file, read-only (`/project-init` drafts one)."),
        ]),
        new("/vault",
        [
            new("/vault [<path>]", "Show a tree of the *Obsidian vault*, or a folder in it, in a pane, like `/tree`: dot-folders left out, at most *File /tree max entries* long, sizes per *File /tree show sizes*. It fails if *Obsidian tools* is off, no vault is set, or the folder cannot be reached or has no `.obsidian`."),
        ]),
        new("/video",
        [
            new("/video", "Show what the video file playing is doing, as `/video status` does."),
            new("/video <path>", "Play a video file from the working directory (MP4, M4V, MOV, WebM or MKV) where *Video files play in* says: the video window, the Web UI's Video tab, or its own app. An argument ending in a video extension, or in quotes, is always a path, blanks and all. In the video window F11 is full screen and Esc leaves it."),
            new("/video play|resume", "Carry on playing."),
            new("/video pause", "Pause the video file."),
            new("/video seek <time>", "Go to a time in it (`90` or `1:30`)."),
            new("/video volume <level>", "Set the volume (0–100)."),
            new("/video mute|unmute", "Mute or unmute it."),
            new("/video status", "Show what is playing: the file, playing or paused, where it is and the volume."),
            new("/video close", "Close the video file's player."),
        ]),
        new("/view",
        [
            new("/view <image>|<folder>", "Open an image from the working directory in the picture viewer, or a folder there on its newest picture. The arrows or the mouse wheel step through the pictures, and a right-click opens the picture menu (rotate, flip, color, resize, convert, shrink, copy the path, show in the file browser, attach, print, add to the splash images, delete; edits go where *Image edit mode* says). Works while a reply runs. A PDF (`/view report.pdf`) opens in the Browser window's own PDF viewer instead, a copy of it that goes when the window closes; where the window can't take it, in its own program."),
            new("/view <image> --chat", "Draw the image in the transcript instead; `--chat` may be the first or last word."),
            new("/view <image>|<folder> --thumbs", "Open the folder (an image's folder, with the image selected) as thumbnails in a window of their own, in step with the picture viewer and the picture strip. A click shows the picture in the viewer, a double-click or Enter opens it there, and the viewer's own moves select it here; new pictures go on the end, so nothing moves. + and − or Ctrl+wheel resize the tiles, F5 lists and fits again, and a right-click opens the picture menu. `--thumbs` may be the first or last word. Works while a reply runs."),
            new("/view <video>", "Play a video file (MP4, M4V, MOV, WebM or MKV) as `/video <path>` does."),
        ]),
        new("/webui",
        [
            new("/webui", "Show the Web UI: on or off, its port and reach, and a tab per address with its sign-in link to open in a browser and, where a phone can reach it, a QR code to scan (the HTTPS tab first when there is one; Tailscale Serve's works anywhere on your tailnet); its buttons: e turns it on or off, l switches the reach between lan and local, r makes a new token after a yes, c copies the shown link. A double-click on the link or the QR code opens it on this PC, as `/webui browser` does. The link signs the browser in and leaves the address bar at once; the browser keeps a cookie for a year. *Web UI* (`/settings` › Client › Web UI) turns it on. Opens over a reply too. Ctrl+Alt+W runs it too."),
            new("/webui on|off", "Turn the Web UI on or off for this profile: the server starts or stops at once."),
            new("/webui copy", "Copy the first sign-in link (the HTTPS one, else Tailscale's, when there is one) to the clipboard."),
            new("/webui browser [--external]", "Open the Web UI on this PC, signed in: in the Browser window under *Web browser open* `browser-window`, else in your default browser, signed in as *Web UI sign in mode* says (a link good once for a minute, or the usual link). `--external` always uses the default browser. The Web UI must be on. Ctrl+W runs it too."),
            new("/webui reset", "Make a new sign-in token, after a yes: every browser signed in will be signed out, and `/webui` shows the new link."),
        ]),
        new("/window",
        [
            new("/window", "Show the terminal window's width and height."),
        ]),
        new("/youtube",
        [
            new("/youtube", "Show the saved videos on the pane, as `/youtube list` does."),
            new("/youtube <words>", "Search YouTube for the words and pick a video on the pane; Enter plays it where *YouTube open links in* says. It needs a *YouTube API key* (each search costs 100 of its 10,000 daily quota units) and lists only videos that play embedded. Words that start with a verb below search too, unless what follows fits the verb."),
            new("/youtube search <words>", "Search for the words, whatever they start with."),
            new("/youtube search [--switches] <words>", "Search with switches before the words; a line that starts with a switch searches too. The switches are `--playlists` or `--channels` (Enter plays a playlist from its start, a channel's uploads), `--order relevance|date|views|rating|title`, `--length short|medium|long`, `--since today|week|month|year|<date>`, `--region <cc>`, `--lang <code>`, `--live`, `--captions` and `--safe none|moderate|strict`. Without them, the order, region, language and safe search come from `/tools` › Apps › YouTube."),
            new("/youtube play <id>|<link> [<time>]", "Play a video by its id or a YouTube link, from the time given (`90` or `1:30`) or the link's own; a link alone plays too. Needs no key. It plays where *YouTube open links in* says; the video window opens where it last closed, without taking the keyboard, F11 is full screen, and Esc leaves it, then closes the window."),
            new("/youtube play <playlist>|<link> [<n>]", "Play a public playlist through from entry n, by its id, a link with `list=` (from its `index=`, or its video) or a channel's id or link (its uploads); a playlist link alone plays too, where *YouTube open links in* says. Needs no key; an entry the player refuses is skipped."),
            new("/youtube next|previous", "Play the playlist's next video, or the one before (`prev` too)."),
            new("/youtube entry <n>", "Play the playlist's video n, 1 for the first."),
            new("/youtube playlist [<id>|<link>]", "Show a playlist's videos on the pane (with a *YouTube API key*: one quota unit, one more per 50 videos); Enter plays the playlist from the highlighted one, `s` saves that video and `l` the whole playlist. Alone, the playlist playing."),
            new("/youtube play|resume", "Carry on playing."),
            new("/youtube pause", "Pause the video."),
            new("/youtube seek <time>", "Go to a time in the video."),
            new("/youtube volume <level>", "Set the volume (0–100)."),
            new("/youtube mute|unmute", "Mute or unmute the video."),
            new("/youtube close", "Close the video player."),
            new("/youtube status", "Show what the video player is playing: the video, playing or paused, where it is and the volume."),
            new("/youtube save [<id>|<link>|playlist]", "Save the video playing, or the one named, to this profile's saved videos; a playlist's id or link (or a channel's) saves the playlist, and `playlist` the one playing. A named one's title is looked up (YouTube's oEmbed, no key needed, then the Data API with a *YouTube API key*). A saved video resumes where it was left the next time it plays (a time you give wins), and starts over once seen to the end; a saved playlist resumes at its entry and place. `s` in a search's picker saves the highlighted hit."),
            new("/youtube list", "Show the saved videos on the pane, each with where it was left: Enter plays one from there, `d` removes the highlighted one and `c` clears the whole list, each after a yes. Shift+↑↓ and Shift+Home/End move a video; type to filter, Shift+letter starting with `d` or `c`. Missing titles are looked up first."),
            new("/youtube list --clear", "Take every saved video off the list, after a yes (headless: without asking). `d` on the pane or `/youtube unsave` takes one."),
            new("/youtube unsave <n>|<id>|<link>", "Take a saved video or playlist off the list, by its number in `/youtube list`, its id or a link."),
        ]),
    ];

    /// <summary>Every command's forms: <see cref="AsWritten"/>, with <see cref="HelpMac.Forms"/>' texts on macOS (2026-10-06). Declared after it, so it is set first.</summary>
    public static readonly IReadOnlyList<CommandHelp> Commands = OperatingSystem.IsMacOS() ? HelpMac.Apply(AsWritten) : AsWritten;
}
