# Using the app

The screen, the input line, panes, keys, the bars and the app's own windows. Back to the [README](../README.md). Settings named in *italics* are in [SETTINGS.md](SETTINGS.md), with their values and defaults.

## Contents

- [Words used here](#words-used-here) · [The screen](#the-screen) · [The input line](#the-input-line) ([completion lists](#completion-lists))
- [Panes](#panes) · [Keyboard shortcuts](#keyboard-shortcuts) · [Commands typed during a reply](#commands-typed-during-a-reply)
- [The hints bar](#the-hints-bar) · [The status bar](#the-status-bar) · [The toolbar](#the-toolbar) · [The performance bar](#the-performance-bar)
- [The home bar](#the-home-bar) · [Bar checklists](#bar-checklists) · [The avatar picker](#the-avatar-picker) · [The welcome splash](#the-welcome-splash)
- [The app's windows](#the-apps-windows) · [Private conversations](#private-conversations)
  - [picture viewer](#the-picture-viewer) · [picture menu](#the-picture-menu) · [thumbnail browser](#the-thumbnail-browser) · [log](#the-log-window)
  - [process](#the-process-window) · [Docker log](#the-docker-log-window) · [camera](#the-camera-window) · [video](#the-video-window) · [Browser](#the-browser-window)
- [Web UI](#web-ui)
  - [signing in](#signing-in) · [tabs](#the-tabs) · [Chat](#the-chat-tab) · [Shopping](#the-shopping-tab) · [Home](#the-home-tab)
  - [Video](#the-video-tab) · [commands](#commands-from-the-page) · [bot checks](#a-bot-check-from-the-page) · [safety](#safety-and-the-network)

## Words used here

* **Pane:** the box that opens at the bottom of the screen for settings, lists and questions. Esc closes it.
* **Tab:** one page of a pane. Some tabs hold a second row of tabs.
* **Profile:** a named set of settings, memories, sessions and files, each in its own folder (`/profile`).
* **Working directory:** the only folder the model's file tools can reach. It starts as the profile's `files` folder; `/cwd` changes it.
* **The model:** the language model answering you. **Server:** where it runs (`/server`).
* **Embedded model:** a model Neon Sidekick downloads and runs itself, with no server to install.
* **Tool:** something the model can do, such as read a file or run a command (`/tools`).
* **Skill:** a folder of instructions (`SKILL.md`) the model loads when a task calls for it.
* **MCP server:** an outside program that offers the model more tools (`/mcp`).
* **Session:** one saved conversation (`/sessions`).
* **Headless:** running without the screen, for scripts ([HEADLESS.md](HEADLESS.md)).
* **Checkpoint:** a copy of a file kept before a tool changes it, so `/undo` and `/rewind … files` can put it back ([COMMANDS.md](COMMANDS.md#conversation)).
* **Custom command:** a Markdown file holding a prompt you send often, run as its own slash command ([COMMANDS.md](COMMANDS.md#custom-commands)).
* **Tailscale, tailnet:** Tailscale links your own devices into one private network, your tailnet ([Away from home](#away-from-home)).
* **Ralph loop:** carries out a plan one step at a time, each step a pass in a fresh conversation ([COMMANDS.md](COMMANDS.md#ralph-loop)).

## The screen

From top to bottom:

* **The transcript**, under the banner (*Show header*). PgUp/PgDn scroll, Ctrl+Home/Ctrl+End jump to the ends. A resize lays notices and the banner out again; replies re-wrap only when narrower.
* **Message jumps:** Ctrl+↑/↓ goes to the previous or next message (Option+↑/↓ on a Mac, [MAC.md](MAC.md#keys--mouse)).
* **Scrolled up**, a row under the transcript counts the rows written since you left the bottom and names the top message; a double-click goes back down.
* **Links and paths:** Ctrl+click opens a link in your browser, or a path in `/tree`; hovering shows where it goes. A Mac's chord differs ([MAC.md](MAC.md#keys--mouse)).
* **Sources:** with [Web footer](SETTINGS.md#interface) on, under a reply that read a page or saved a file, 📚 lists the first five (📥 for a file), each title with its site, then how many more and how many searches. Each title is a link, opened as above.
* **The picture strip**, while there are ComfyUI pictures: × closes it. The [picture viewer](#the-picture-viewer) opens with Ctrl+Alt+U.
* **The upper rule:** the session's name (a double-click renames it), **⤡** (a click folds or unfolds everything, like Ctrl+O), and 🎞️ (a click closes or opens the picture strip).
* **[The input line](#the-input-line).** A dim ✕ at its right end clears the draft (*Clear button*), and a ☺ after it opens the emoji picker (*Emoji picker*).
* **The lower rule** shows the pictures under way, the queued count and the timers at its left and the running jobs at its right, whatever the Status section shows: `─ 🖼️  00:38 ── ⏳ 2 queued ── ⏰ pasta 07:12 ── 📦 0.5.9 at quit ── 🔁 step 2/5 · pass 3 ── ⠋ 📥 42% ── ⠋ 🔌 1/3 ── ⠋ 🎙️ 42% ── ⠋ 🔈 ── ⠋ 🫖 ── ⠋ 🧠 ── 🧟 ── 📷 ── 💤 00:57 ── 📌 pets 12 ── 🌱 313 ── ⚡ 1 ─`.
  * **🖼️** (🎨 for a rework) ComfyUI pictures under way, with the oldest one's time (`🖼️  00:38`, or `🖼️  2 · 00:38` for two).
  * **⏳** your messages waiting to be sent (`⏳ 2 queued`), shown while any wait.
  * **⏰** the timers running: countdowns, `ringing`, ⏱️ stopwatches, ➤ one that sends a prompt.
  * **📦** a new version and how its [update](COMMANDS.md#updating) stands (`📦 0.5.7`, `42%`, `checking`, `at quit`, `back to 0.5.6 at quit`); *Check for updates at start* off hides the plain `📦 0.5.7`.
  * **The loop:** 🔁 a [Ralph loop](COMMANDS.md#ralph-loop) (`🔁 step 2/5 · pass 3`), 🔎 a [code audit](COMMANDS.md#code-audit) (`🔎 2/5`), ⟳ a [`/loop`](COMMANDS.md#loops) (`⟳ 3/10`, `⟳ 3/∞` with no end). A double-click, or `/loop end`, ends it after the pass in progress (`· ending`); another before then takes that back.
  * **📥** any download, `+n` for more at once (a double-click opens `/downloads`); **🔌**, **🎙️**, **🔈** the MCP servers, voice input and speech output setting up; **🫖** the embedded model reading its first prompt ahead ([Embedded warm-up](SETTINGS.md#embedded)); **🫧** a shell command setting up [Shell isolation](SETTINGS.md#shell-isolation) for its folder.
  * A spinner left of an item means it's working: 📦 downloading or checking, 📥, 🫧, 🔌, 🎙️, 🔈, 🫖 and 🧠 (still while it waits for your Keep or Discard).
  * **🧠** background learning, **🧟** a botchat's extra embedded servers left running, **📷** the camera on, **⚡ n** the running processes.
  * **💤** the last minute before the embedded model goes to sleep ([Embedded idle sleep](SETTINGS.md#embedded)), counted down (`💤 00:57`) while nothing uses it.
  * **📌** a [pinned set of favorites](COMMANDS.md#picture-favorites), or a folder's pictures pinned in the picture pane, and its count (`sent once` on the Claude Code server, `not sent` while the model can't see pictures or the set no longer fits the picture limits); `· unpinning` while an unpin waits for the reply's end.
  * **🌱** the [fixed seed](SETTINGS.md#sampling-per-model) sent with every request (`🌱 313`), hidden on a server or a model that ignores one.
  * **A narrow window** drops 🌱, 📦, 💤, 📌, 🧠, 🔈 and 🫖, 🎙️, 🔌, 📥 and 🫧, the loop, 🧟, ⏳, then ⚡ n and 🖼️; ⏰ stays longest, and 📷 always stays. Each is shown whole, except one left alone, which is cut to fit.

| Double-click on the lower rule | Does |
|---|---|
| 📦 | `/update` |
| 🔁 | pauses the loop after the pass in progress (`/plan ralph` goes on); again before then takes it back; Esc stops it at once |
| 🔎 | stops the audit after the pass in progress, the report kept for `/code audit resume`; again before then takes it back |
| ⟳ | ends the loop after the message or run in progress; again before then takes it back; Esc ends it at once |
| 📥 | `/downloads` |
| 🔌 / 🎙️ / 🔈 | cancels that setup |
| 🫖 | cancels the warm-up; the first message reads the whole prompt |
| 🖼️/🎨 | cancels the pictures; the reply goes on |
| 🧠 | cancels the learning, like Ctrl+L |
| 🧟 | `/botchat --kill` (after a reply, if one is running) |
| 📷 | `/camera off` |
| 💤 | keeps the model awake: the full minutes start again |
| 📌 | `/favorites unpin` (after a reply, if one is running) |
| 🌱 | `/sampling`, on the seed's row |
| ⚡ n | `/process` |
| ⏳ n queued | `/queue` |
| ⏰ | asks, then cancels them all (at the idle line) |

Over an open pane, 📥, ⏳, ⚡, 🌱 and 📦 close it and open their own (or only close it, when it is their own); the other items only close the pane.
* **A mark:** `/mark <color>` colors both rules and puts the session's name on a slab of that color for the conversation, kept with its session; `/mark default` takes it off.
* **Five bars**, in *Toolbar order*: [hints](#the-hints-bar) (while there is a hint), [status](#the-status-bar), [toolbar](#the-toolbar), [performance](#the-performance-bar), [home](#the-home-bar).
* **A short window** drops the home bar, then the performance bar, then the toolbar; the hints bar goes last.

## The input line

* **Empty line:** dim text names `/help`, `/settings`, `/tools`, `/usage`, `/about` and up to three more commands, others each time it shows.
* **Editing**, even during a reply: ←/→, Home/End (again for the whole message), Ctrl+←/→ by word (Option+←/→ on a Mac, [MAC.md](MAC.md#keys--mouse)), Shift to select. Ctrl+Backspace and Ctrl+Delete delete a word. Ctrl+Z undoes the line's last edit, a word at a time, and Ctrl+Y redoes (not in a password field); `/undo` puts back files a turn changed.
* **Enter** sends; Ctrl+Enter or Shift+Enter starts a new line (Ctrl+Enter alone on a Mac, [MAC.md](MAC.md#keys--mouse)). ↑/↓ step through earlier messages and move through a wrapped draft.
  * An earlier message you change is kept: ↓ goes on to the draft you left, and ↑ comes back to the change.
* **Copy and paste:** Ctrl+A or a drag selects, Ctrl+C copies, Ctrl+X cuts, Ctrl+V pastes text. A right-click on the line, or Alt+V, pastes pictures too.
* **Ctrl+C** with nothing selected stops the speech, else cancels the reply; twice at an idle line, it exits.
* **Lists:** `/` commands, `@` files, `#` skills, `$` tools, `%` database connections, `^` UNC shares, `*` ComfyUI › Workflows. They work inside a command's text too, except in `/read`, `/view`, `/print`, `/pdf` and `/docx` ([Completion lists](#completion-lists)).
* **Drop a picture** from the picture strip or the transcript onto the input row to attach it (**🖼️ drop on line**).
* **During a reply** Enter queues the message. Esc stops the speech, then closes an open list, then cancels the reply; it never clears your draft.
* **At the idle line** Esc clears the draft (↑ brings it back); Esc twice on an empty line opens `/rewind`.
* **Voice:** with *STT input* on, the *STT push-to-talk key* records a message; with *STT wake* on, so does saying the wake phrase.
* **Tool calls** show as `🛠️ read_file notes.md`, the result under them (`→ 4 lines`, ✗ on a failure). Long results fold once the run ends; Ctrl+O or `/expand` opens them. A running command's output streams under it (*Interface › Show command output*).
* **Code blocks:** ⧉ on a block's label, or a right-click anywhere on the block, copies it.
* **`/shell doctor`:** a click on a row's ⧉ or the path after it, or a right-click on the row, copies its full path (a tool's folder, ready for *Shell › Isolation folders*, or the outside write's folder), or an `icacls` line's command.
* **`/comfy doctor`:** a click on ⧉ or the path after it copies a folder's path or the try's picture; a click on a dim note runs what it says (`/tools comfy`, `/comfy offered`).
* **A `+` note** in `/shell doctor`: a click adds that tool's folder to *Shell › Isolation folders* after a yes, and runs the doctor again. With isolation off and no other copy holding the container, a click on the 🗑️ line runs `/shell isolation purge` (asks first). The `try:` line runs `/shell doctor --try`.
* **Tables** too wide for the window show each row as a card of header and value lines, every other card shaded (with no color, a line between cards).
* **During `/read`** (📖): Space on an empty line pauses and resumes; ←/→ step a sentence.
* **The mouse:** a double-click selects a word, and on the `›` the whole draft.

### Pasting a picture or a PDF

* **A picture:** a right-click on the line or Alt+V pastes a copied picture as `[🖼️ #n]`; so does Ctrl+V where the terminal passes it on (Windows Terminal keeps it for text). With no picture, the text is pasted.
* Once sent, the picture is saved in the profile's `images\pasted` folder, and the model gets its path. The model and commands know 🖼️ #1 as `[Image #1]`: name it so in a command.
* **A network share path** (`\\server\share\…`) is attached only when its server is a configured UNC share's or a mapped drive's. Any other stays text, unopened, and the line says so: a stranger's path is never signed in to.
* **A PDF** dropped on the line (or its path pasted) is attached as `[📄 #n report.pdf]`; on a `/command` line it stays a path. Sending waits while its text is read (*Reading the attached PDF*; Esc keeps the draft).
  * The Anthropic and OpenAI APIs get the PDF itself (Anthropic reads 100 pages at most and warns of more).
  * Other servers get its first 100 pages' text; a scan or a locked PDF is refused. Text over half the context window is cut, the rest left to `read_pdf`.
  * A line's pictures and PDFs may total *Model › Max images size*; a PDF sent as text counts its text (32 MB a file at most). A saved session keeps the PDF's text, not the file.
* **On a Mac** the paste keys differ (Cmd+V is text only), and Option+Delete deletes a word: [What differs](MAC.md#what-differs).

### Completion lists

A list opens over the input line as you type `/` at the start, a command's argument, or `@`, `#`, `$`, `%`, `^` or `*` before a word.

* **Keys:** ↑/↓ move the highlight, Enter or Tab applies it, Esc closes the list (it stays closed for that word).
* **Mouse:** the row under the pointer is marked. A click highlights a row, a double-click applies it. The wheel over the list moves the highlight; elsewhere it scrolls the transcript. A click on the `▲▼` row pages.
* **A path with spaces** is written in quotes (`@"my notes.txt"`), so the assistant sees where it ends.
* **Keys with values:** a pick ending in `:` or `=` (`state:`, `to=`) adds no space, so its values list next.
* **Options in any order** (`/services`, `/eventlog`, `/ad`, `/code audit`…): each is offered once; the list still opens at every blank with what's left.
* **Turn one off** (`@`, `#`, `$`, `%`, `^`, `*`) on [`/settings` › Client › Mentions](SETTINGS.md#mentions), if it gets in the way.

## Panes

* **Keys:** ←/→ switch tabs, ↑/↓ move, Enter edits or toggles, Space flips an on/off row, Esc closes or goes back a page.
* **Second row of tabs** (`/settings`, `/tools`, `/skills`' Offered, `/mcp`'s Tools, `/usage`' System, `/sampling`): ←/→ step through each sub-tab and on into the next tab; Tab and Shift+Tab jump a whole tab. A click on a tab's name opens its first sub-tab.
* **Under the list:** the row's description and default. A number after a tab's name (`Client³`) counts its settings changed from the default.
* **Messages** (what a change did, or why it was refused) show on the rule over the pane until your next action there; a long one, or several, show under the tabs.
* **Dim tabs** (`/tools`): a menu whose switch is off is dim and italic, as is a group whose menus are all off.
* **Type to filter** on `/usage` › Sessions, `/server`, `/model`, `/docker`, `/memory`, the saved lists, the allowed commands, the Offered tabs, every settings checklist and the connection and workflow lists; the first Esc clears it. There a button answers Alt+its letter, so every letter types.
* **Find** on the read-only panes (`/help`, `/usage`, `/about`, `/docker logs --pane`…): type to mark every match; Enter or F3 goes to the next, Shift+Enter or Shift+F3 back.
* **Lettered buttons:** where you can type to filter or find (`/docker`, `/webui`, an `/ad` card, `/help`…), Alt+letter presses a button and every letter types; elsewhere the letter alone presses it.
* **Pasting** into a filter or a find (Ctrl+V or a right-click) adds its first line, up to 40 characters.
* **Asking first:** a remove asks, with No highlighted; `y` or `n` answers.
* **Mouse:** the row under the pointer is marked. A click moves the cursor, a double-click picks a row or tab, a click on the `▲▼` row pages. The × at the top right is Esc; a double-click outside a pane closes it.
* **A long label** beside the tabs and buttons (a folder's path on `/tasks`) is shortened with `…` when it would push them past three rows or off the edge. What comes before the last ` · ` stays whole.
* **On a Mac:** selecting terminal text with the mouse, and going back in a find: [What differs](MAC.md#what-differs).

### Pane keys

* **In every list** ↑/↓ move, Enter or a double-click picks, Esc closes; key letters act at once (with Alt where the pane filters or finds).
* **Where rows can be removed**, Del removes the highlighted one, asking where that list asks. So do the settings' lists: the Docker server match words, the Network host lists, the connection lists, the *Advisor list*, your own advisor templates.

| Pane | Keys |
|---|---|
| **Conversation** | |
| `/memory` | ←/→ all, the profile's, this folder's · Enter: edit, disable/enable, folder / everywhere, forget (asks) · Del forgets (asks) · Alt+R remember, then for the profile or this folder · Alt+M *Memory mode* · type to filter |
| `/queue` | Enter or Del removes (asks) · `e` edit (Ctrl+Enter for a new line) · Shift+↑/↓, Shift+Home/End move · `x` clear all (on the empty pane too, while a sent message waits for the reply's end) · `s` send (while held, or under *Queue mode* `manual`) · `m` *Queue mode* · `c` *Queue cancel mode* |
| `/rewind` | Enter rewinds to before the message |
| `/rewind`'s files question | `f` conversation and files · `c` conversation only · Enter chooses · Esc cancels |
| Files changed since (`/undo`, `/rewind … files`) | `r` restore over them (yours to the Recycle bin first) · `s` skip them · Esc cancels |
| `/plan open` | Enter opens (with `--chat`, to talk it through) · Alt+O open · Alt+C talk it through · Alt+L [Ralph loop](COMMANDS.md#ralph-loop) (outside plan mode) · type to filter |
| `/plan edit` | Enter opens the file in its default app · type to filter |
| The plan approval pane | `a` approve & run · `f` clear context & run · `l` Ralph loop · `r` keep refining · `g` close gaps · `c` cancel plan · Esc keeps refining |
| Close gaps: who reviews? (after `g`, while advisors are offered) | `m` the model · `a` an advisor finds the gaps · `y` any (the model asks an advisor where one fits) · `c` the model, an advisor confirms · Esc back |
| A Ralph loop's checkpoint | `k` keep · `r` redo with a note (typed below) · `v` view the changes · `s` stop the loop · Esc keeps |
| A Ralph loop's by-hand check | `w` it works · `r` redo with a note (typed below) · `v` view the changes (where it opens, so Enter alone ticks nothing) · `s` stop the loop · Esc stops |
| `/code init`'s draft pane | `w` write · `t` write and turn on (when a setting keeps the notes out) · `v` view the change · `r` revise (typed below; Esc back) · `c` cancel · Esc cancels |
| `/vault init`'s pane | `w` write · `v` view the new files · `c` cancel · Esc cancels |
| `/code init`'s questions (which file, a long file, a new conversation) | Enter chooses · Esc cancels |
| A code audit's done pane | `p` fix via plan (with a finding open) · `g` more passes… · `k` keep the report · `d` discard it · Esc keeps |
| `/find` | type to find (a paste or right-click adds a first line) · Enter or F3 older · Shift+Enter or Shift+F3 newer · PgUp/PgDn scroll · Ctrl+↑/↓ previous or next message · Esc, Ctrl+F or a double-click outside done |
| Info panes (`/help`, `/usage`, `/about`…) | ↑/↓, PgUp/PgDn scroll · ←/→ or Tab switch tabs · type to find (Sessions filters) · Esc closes |
| `/usage` › Context | ↑/↓ rows, then scroll · Space switches a group, a tool, an MCP server, a skill or *Model › Preserve thinking*; under Off, a group and its tools, again off · Enter opens or closes a group, the prompt, Skills, a loaded skill (what the history holds of it), History, Tool calls, Tool results, load_skill (by skill), Pictures or Off (on a row under one, that one) · Enter on a skill, another section, Tools or Thinking: its tab, the Tools tab, its page · Space on History compacts; on the 📌 pinned row, unpins · Space on Tool calls, Tool results, Pictures, a tool under them or a skill under load_skill prunes what the row counts in the older turns; on one picture, takes it out · Enter on a turn rewinds · Alt+- collapses all |
| `/usage` › Sessions | ↑/↓ the sessions · Enter opens a session's page (restore, rename, export, purge) · Del, or Backspace with no filter typed, purges it, asking · type to filter, Esc clears it · Alt+H or 📁 here this folder's sessions alone |
| `/usage` › Database | Alt+E or 📗 export saves every session's figures and title as a spreadsheet, asking · Alt+R or 🧹 reclaim gives the file's free space back, after the reply; shown while there is 1 MB or more |
| `/usage` › System › Prompt, Project | Rendered as Markdown · Alt+P (Prompt) opens `persona.md` in your editor, asking first when the profile has none · Alt+R (Prompt) resets it to the default, asking first; shown while the profile has one |
| `/usage` › Bench | ↑/↓ the grid's rows and the recent runs · Enter or a double-click on a model's row lists its runs; Del there deletes one, asking; Esc comes back · Alt+R or ▷ run picks what `/bench` runs (every test, a group, one test, or what is missing on all local models) and runs it · Alt+E or 📗 export saves every run as a spreadsheet, asking · Enter or Space on a test under About the tests opens or closes what it checks · Del or Backspace deletes the row's runs or the run, asking · Shift+Del, Shift+Backspace or 🗑️ delete all deletes every saved run, asking |
| *Shell › Isolation hosts* | Enter add or edit, or switch *Beyond this list* · Del remove (asks) · s **🛡️ set firewall rules** (while the rules don't match) · r **🛡️ remove firewall rules** (while there are any) · c **⧉ copy command** (the one that sets them, or removes them when that is all there is to do) · Esc back; while it waits for the administrator prompt, Esc stops waiting |
| Advisor list | Enter add or change · Space on/off · Del remove (asks) · Esc back |
| `/sampling` | Enter edits · Space switches the tab off or on · ←/→ tabs · Esc closes. On *Other models*: Enter opens a model (Esc back), Space switches it, Del clears it (asks). |
| `/update` | `i` install · `l` later · ↑/↓, PgUp/PgDn scroll · a double-click on the release link opens it · Esc is later. Typing finds nothing here. |
| `/update`, with one under way | `c` cancel update · `k` keep · Esc keeps. Typing finds nothing here. |
| `/update` or `/update rollback` checking, under a reply | Esc stops it. |
| `/help` › Keys | Alt+K **⌨ key check**: swaps in `/keycheck`'s list; pressed again, shows the keys |
| **Saved lists** | |
| `/eventlog` | ←/→ logs · Enter opens the event (Alt+C copy, Alt+A ask, Esc back to the list) · Alt+R refresh · Alt+M more · Alt+C computer · type to filter |
| `/services` | ←/→ states · Enter opens the service (Alt+C copy, Alt+A ask, and on a readwrite computer Alt+S start, Alt+X stop, Alt+R restart, Alt+T start type, each asking) · Alt+R refresh · Alt+C computer · type to filter |
| `/tasks` | ←/→ states · Enter opens the task (Alt+C copy, Alt+A ask, Alt+H history, and as allowed Alt+R run, Alt+E end, Alt+N enable, Alt+D disable, each asking) · Alt+R refresh · Alt+C computer · Alt+F folder · Alt+W Windows' own · type to filter |
| `/ad` card | Long columns cut to the pane · a double-click on a row (member, result, group, manager or owner) opens its card, Esc back · Alt+C copy the card · Alt+A ask · type to find |
| `/ad` card, on a group or a locked user | on a group, Alt+N nested or direct, Alt+U users only or all · on a locked user, **Search 4740** opens the PDC emulator's lockout events on `/eventlog` · a name several accounts share opens as a card of them |
| `/ad` card, on a user, group or computer, and an account's groups | Alt+G opens every group it is in, at any depth · on that card, Alt+N switches to the direct groups and back (each read kept) · a picked candidate of an ambiguous `/ad memberof` opens its groups |
| `/youtube`, `/youtube list` | Enter plays (a playlist, marked ▤, at its entry) · Alt+A add: a link or id saves it, words search, Enter alone saves the one playing · Alt+W watched or not · Alt+R back to the start |
| `/youtube <words>` | Enter plays · `s` saves the hit (a video, a playlist, or a channel's uploads) |
| `/youtube playlist` | Enter plays from that entry · `s` saves the video · `l` saves the playlist |
| `/hf` | type to search, ←/→ move in it · Alt+O sort (or click `sorted by …`), written as `sort:repo` · Tab completes while a word is offered · Alt+R refresh · Esc or the search row's ✕ clears the search, Esc then closes · Enter opens the repo's page: ↑/↓ a quant, Enter opens its model page · Alt+I install · Alt+A ask · Alt+O open on huggingface.co · Alt+K KV cache, Alt+B VRAM budget to compare (never saved) · type to find |
| `/favorites` | Enter: the picture's actions (open, show in Explorer or Finder, categories, note, attach, copy, ComfyUI input, remove); on Duplicates it keeps that one and unmarks its twins; on More it opens the category · opening a picture or a set leaves the pane open, with the keyboard in it · Del unmarks (asks) · on a category's tab Shift+↑/↓, Shift+Home/End order it · Alt+M **⋯ more**: the rest of the set's actions, each with its own Alt+letter · Shift+Del clears the set (asks) · type to filter. The sets are All's and the categories'. Alt+E shows the highlighted picture in Explorer (Finder on a Mac). Beside the list, that picture, as large as the pane allows, in a window about 80 columns wide or more: a double-click opens it in the viewer |
| `/view`, `browse` after `/comfy`, `/render`, `/screen`, `/camera`, `/pasted`, `/downloads`, `/splash` or `/ha stills` (the picture pane) | Enter: the picture's actions (open, show in Explorer or Finder, attach, copy, ComfyUI input, favorite, delete) · Alt+A, Alt+V, Alt+T: attach, view, thumbs · Alt+M **⋯ more**: slide show, copy, pin, collage, album · Alt+E shows the picture in Explorer (Finder on a Mac) · the picture beside the list, as large as the pane allows: a double-click opens it in the viewer · Del deletes (asks; never a favorite) · type to filter. Attach, copy, pin, collage and album take the rows listed; the windows open the whole folder over the pane. No copy for the working directory's own pictures |
| `/favorites categories` | Enter: rename, note, show its pictures, merge, clear its pictures (asks), delete · Shift+↑/↓ order the categories · Del deletes (asks; its pictures stay favorites) |
| `/prompts` | Enter sends (queued during a reply) · Alt+A add · Alt+E edit (a long one in the draft editor) · Alt+D or Del removes, Alt+C or Shift+Del clears all (both ask) · Alt+F adds the draft · Alt+T to the draft line · Alt+M save as a [custom command](COMMANDS.md#custom-commands) · Shift+↑/↓, Shift+Home/End move · type to filter |
| `/browser links` | Enter opens in the [Browser window](#the-browser-window) · Alt+A add · Alt+N name · Alt+E address |
| `/youtube`, `/youtube list`, `/browser links` | Alt+D or Del removes (asks) · Alt+C or Shift+Del clears all (asks) · Shift+↑/↓, Shift+Home/End move · type to filter |
| **Tools and safety** | |
| `/tools` › Offered | Enter or Space switches a tool · Space on a heading switches its group, Enter opens its settings · type to filter |
| *Shell › Allowed commands* | top row adds (a command; its prefixes are saved) · Enter or Del removes (asks; a *This session* row is forgotten for the session) · Alt+C or Shift+Del clears all (asks) · type to filter |
| *Shell › Isolation* | `p` or 🗑️ purge removes the profile's container and its caches (asks; Windows, while isolation is off, one exists and no other copy holds it); the container, its grants and the network show under the choices |
| *Shell › Police forbidden* | top row adds · Enter or Del removes (asks) · `r` restore defaults (asks) |
| `/tools web` | `m` *Web › Browser mode* · `o` opens the Browser window (Windows, macOS 14+) |
| `/tools files` · `image` · `obsidian` · `advisors` · `print` | `b` *File › Hidden files* · `e` *Image › Edit mode* · `v` *Obsidian › Vault* · `a` *Advisor list* · `p` *Print › Default printer* |
| `/tools` › Files › Video | `p` *Video › Video player* |
| `/tools` › Core › Shell | `d` runs `/shell doctor`, `e` runs `/shell env` (the pane closes, the report lands in the transcript) |
| `/tools` › Apps › ComfyUI | `d` runs `/comfy doctor` (the pane closes, the report lands in the transcript) |
| `/settings` › Client › WebUI | Alt+W opens the `/webui` pane, the sign-in links; Esc there comes back |
| `/tools camera` | `w` watch · `l` live · `s` snap · `c` screen |
| *ComfyUI › Workflows* | Type to filter · Space offers or hides · Alt+A all · Alt+N none (of the rows shown) · Alt+C checks against the server · Enter opens a workflow's actions · Del deletes (asks) · the top row adds one |
| The connection lists (*SQL connections* … *UNC shares*, *EventLog › Computers*, *Services › Computers*, *Tasks › Computers*, *Directory › Domains*) | Type to filter · Space offers or hides · Alt+A all · Alt+N none (of the rows shown) · Alt+O opens a file · Enter opens an entry's actions · Del deletes (asks) · the top row adds one |
| A ComfyUI workflow's LoRAs page | Enter strength · Space on/off · `t` trigger words · Del removes · Esc back |
| A ComfyUI test or check under way | Esc cancels it |
| A wizard's summary, a ComfyUI workflow's Edit | Enter on a row changes it, the cursor coming back to it · Esc or Cancel with unsaved changes asks: Save (offered or hidden as it was), Discard or Keep editing · Cancel on a new one asks first |
| The camera pane | Space takes · `r` retake · Enter attaches · Esc drops |
| The question pane (`ask_user`) | ←/→ questions · Enter chooses, or toggles on a multi · Space marks or clears · 1–9 jump · Other… types your own · Submit (skipped ones go as skipped) · Decline with a note… · Esc declines |
| The shell approval | `d` deny · `o` once · `s` session · `a` always · `v` the whole command · Esc denies. A script has no `a`; a line with nothing readable to hold has only `d` and `o`. |
| A database write's approval | `d` deny · `o` once · `s` session · `v` the whole statement · Esc denies |
| `/mcp` › Servers | `a` the server's ask (writes, always, never), written into its mcp.json; also on a skipped server whose ask is a typo. `s` signs in or out; Enter on a needs-sign-in row signs in, Esc calls a waiting sign-in off |
| An MCP call's approval | `d` deny · `o` once · `s` session · `v` the arguments · Esc denies |
| The project file's approval | `d` deny · `o` once · `s` session · Esc denies: the model's change to `NEON.md`, `AGENTS.md` or `CLAUDE.md` |
| **Servers and processes** | |
| `/server`, `/model` | Enter chooses · type to filter · on `/server`'s Embedded section Alt+K KV cache · Alt+S size · Alt+O sort · Alt+X 🌗 all, ⛓️‍💥 uncensored or ⛓️ aligned (when an uncensored one is installed) · *📦 Manage catalog…* ends the section and opens the catalog (Alt+C too; Esc back) · *🐳 Manage LLM containers…* ends the Docker section and opens *Docker server containers* (Esc back to the list) |
| `/model` on OpenRouter | Alt+M maker · Alt+P price · Alt+C context · Alt+R reasoning · Alt+I pictures · Alt+O sort · the maker list's Esc goes back; the buttons stay set until the app closes |
| `/catalog` (*Embedded catalog*) | type to filter (name or alias, quantization or `installed`) · Enter opens the model's page · Alt+K KV cache · Alt+B VRAM budget · Alt+S size · Alt+I installed or not · Alt+O sort · Alt+D drafter · Alt+X 🌗 all, ⛓️‍💥 uncensored or ⛓️ aligned (when it holds an uncensored one) |
| Model page (`/catalog`, `/hf`) | Enter on a row: *Use now*, *Remove*, *Install and use*, *Install only*, *Stop the download*, *Alias* (shown in the lists as typed, and as an id such as `qwen3.8-27b-turbo-fable` on the bars, `/usage` and the Web UI; not on /hf), *Vision*, *Drafter* (this build only), *Forget* (🤗 hf), the other view's link, *Copy file name* |
| `/hf` install page | Enter changes a row (name, weights, vision, drafter, sampling) · I installs · Esc cancels, nothing written |
| `/downloads` | `p` pause (the queue waits) or resume · `x` cancel (a resumable download asks; a queued one leaves the queue) · `s` start a queued one now · Shift+↑/↓ move a queued one · `d` delete a partial (asks) · `c` clear finished · `o` purge orphans (asks) |
| `/process` | Enter opens the [window](#the-process-window) · `k` kills (asks) · `b` moves a foreground run to the background (asks) · `f` running, ended, all (opens on running while any runs) |
| `/docker` | Enter opens · Alt+R refresh · Alt+L LLM servers only · Alt+F running only · type to filter |
| **Skills** | |
| `/skills` › + New skill… | Enter: type the name, then the description (Esc goes back a step) · choose save empty draft or draft with the model (Esc stops a draft) |
| `/skills` › a skill | Enter on a row: view (its SKILL.md rendered and as source, and its files), move (asks), copy (asks), convert or clone as a command (profile or global; asks), rename, improve (a prompt for the model to the draft line), edit, revert, lock/unlock, disable/enable, delete (asks) · an external skill: view · clone as command (asks) |
| `/skills` › a skill › `revert` | Enter puts the version back · `d` or Del removes it (asks) · `c` or Shift+Del clears all (asks) |
| `/skills` › `project` | Enter on a folder's `trust` row reviews its skills · `untrust` (asks) · on a trusted skill: edit, copy to profile or global (asks), clone as command (asks), disable/enable, delete (asks) |
| Its trust question | Enter on `trust` trusts what is shown · Enter on a skill views its `SKILL.md`, or the change since its trust · Esc cancels |
| `/commands` | ←/→ the scopes (none shown while there is only one), then the Options tab · **+ New command…** asks a name and where, then opens the template · type to filter |
| `/commands` › a command | Enter: use (to the draft line), improve (a prompt for the model to the draft line), view (rendered and source), move, copy, rename, edit, arguments, convert or clone as a skill (profile or global), clone as a prompt (its text only), delete; changes ask · a Shadowed file: view, rename, edit, arguments, delete (a hidden global one: move) · a Skipped file: view, edit, delete |
| A reflection's ask | Keep writes · Always allow writes and stops asking for new skills, or for edits (*Reflection › Confirm mode*) · View shows the change whole · Discard or Esc writes nothing |
| `command_editor`'s ask | Keep writes · View shows the new file whole, the old one under it · Discard or Esc writes nothing |
| `/commands` › a command › arguments | `a` adds · `n` or Enter renames · `r` or Space marks required · `t` (or `q`) steps the type: open, numeric, quoted · `d` or Del removes · Shift+↑/↓ moves · `s` saves both keys · Esc with changes asks first |
| **Shopping** | |
| `/shopping` | Enter or Space ticks · `i` add · `p` place at an aisle or section · `r` rename · Del remove · `a` tick all · `c` clear ticked · `s` stores · `+` / `-` quantity |
| Its add page (`i`) | Enter on the first row types new items · Enter on a past item adds it · `x` or Del forgets it · type to filter |
| *Shopping stores* (`s`) | Enter shops there (the first row adds one) · `l` layout · `r` rename · Del remove (asks) · `f` its folder · `i` reindex |
| A store's layout (`l`) | tabs **Aisles**, **Sections**, **Facts**, **Guesses** · Enter renames, moves or removes · Del removes · on **Aisles**, Shift+↑/↓ move an aisle along the walk, Shift+Home/End to either end |
| **Settings and bars** | |
| `/settings changed` | Enter edits · `r` back to default |
| `/profile` | `+` goes to **+ Add a profile…** (a name, what it starts from, its persona) · a letter jumps to a profile |
| `/theme` | a letter jumps to the next theme with it · → edit (as `/theme edit`), then back to the list · Del deletes one of yours (asks) |
| `/theme edit` | ←/→ lighter or darker (Shift ×5) · Enter opens the color picker · `s` save · `r` the row back · Esc close, asking Save, Discard or Keep editing when there are changes |
| `/theme edit`'s color picker | ↑/↓ a bar · ←/→ move it (Shift ×5) · Enter uses the color, or on *Hex value* types one · Esc back, unchanged |
| The Oracle and PostgreSQL wizards' *Schemas* page | Type to filter · Enter or Space ticks · Alt+A all · Alt+N none · Shift+↑/↓, Shift+Home/End move (not while filtering): the first ticked is current (Oracle) or first on the search path · Continue goes on · Esc back |
| `/toolbar edit`, `/perfbar edit`, *Status bar* | [Bar checklists](#bar-checklists) |
| `/homebar edit` | **On the bar**: [Bar checklists](#bar-checklists); Enter for rename and emoji · other tabs: Space or Enter adds or removes, type to filter |
| A room's pane on the home bar | Space switches a device · Enter its actions |
| **Monitors** | |
| The monitors pane (`/monitors`, the 🖥️ chip) | ←/→ a tab · Enter switches an input or applies a layout row or setup · on Setups: `e` edit · `p` this profile's · `r` rename · Del delete · Shift+↑/↓ move · Esc closes |
| A monitor's *Input names…* | Enter renames (empty clears it) · `h` hides or shows · Del clears the name · Esc back to the monitor's tab |
| A monitor's *This PC's input…* | Enter picks · Esc back to the monitor's tab |
| **MIDI** | |
| The MIDI pane (`/midi`) | Enter edits a command or picks another action · `l` learns · `r` relearns the button · `o` turns *MIDI input* on or off · Del removes (asks) · Esc closes |
| The learn's list of actions and commands | Type to filter · Enter picks · Esc back |

### The event log pane

`/eventlog` shows a computer's events, newest first.

* **Tabs:** one per log (Application, System, Security, Setup, and the one you named). A tab Windows refused reads "(no access)".
* **A row:** the time, a level icon, the provider, the id and the message's first line; a dim line marks each new day. Icons: ◆ critical, ● error, ▲ warning, ○ information; ✗ and ✓ Security's audit failures and successes.
* **Buttons** on the title row: `⟳ refresh`, `more` (lit while there is a next page) and `computer` (with more than one offered).
* **An event's page** shows everything recorded, its XML too, as plain text: nothing in an event is read as markup or a terminal code.
* **On a Mac** the title is `🪵 Event logs · this Mac`, with tabs `system`, `crashes` and `install` (and a `.logarchive` you named), each read when first opened; no `computer` button. Icons: ◆ fault, ● error or a crash, ▲ a jetsam, ○ default and the other reports, · the rest.

### The Hugging Face pane

`/hf` lists Hugging Face repos: GGUF chat models only. Nothing is downloaded until you install a quant.

* **A row:** the id, parameters (the file's count; the details line names the name's size when it differs; `A3B` for a mixture of experts' active ones) and context, 📦 in the embedded catalog, ✓ installed, the capability columns (⚡ drafter, 👁️ vision, 🛠️ tools, `?` unknown, ⛓️‍💥 uncensored), then 🔒 gated.
* **Hidden:** speech, image, video and embedding models are left out.
* **The legend's items are filters** over `Search:`: 📦 catalog, ✓ installed and the capabilities each add or take out their word. On a wide window they share one row.
* **🌗 all** steps to ⛓️‍💥 uncensored (only the repos with that mark), then ⛓️ aligned (only those without it), and back.
* **A repo's page:** Files lists each quant's size, fit mark and the context it would get, from the real file sizes; a quant that needs a llama.cpp fork says so. Card shows the model card.

### The services and tasks panes

Windows only.

* **`/services`:** a row per service (name, display name, state, a failure's exit code), a tab per state.
* **`/tasks`:** the scheduled tasks (path, state, last run and result, next run when there's room); Windows' own under `\Microsoft\` stay hidden until `w`.
* **Enter** opens one whole, with the actions its computer allows as buttons. Each asks first; a refusal (protected, a driver, privileged, not in `control`) says why.
* Times are the computer's own clock.

### The monitors pane

Windows only. `/monitors` or a right-click on the home bar's 🖥️.

* **Setups tab** (first): *+ Save the current setup…*, `back` (every monitor to this PC) and your saved setups in columns. Enter applies one; it asks first only when no screen would show this PC.
* **A setup's edit page** (`e`): its Layout and a row a monitor. Enter picks, Space keeps or leaves out, `f` takes it from now, Del drops a monitor that isn't connected.
* **Layout tab** (with two or more monitors): Extend all, Duplicate, Only *n* and Make *n* primary, leaving out a row that would change nothing. Its caption names a monitor showing another input.
* **A tab per monitor:** its inputs (● current, ↩ the one the app switched it away from, `this PC` your pick), then Only this monitor, Make primary, *This PC's input…*, *Enter a code…* and *Input names…*.
* **This PC's input…** picks which input this PC is on: the one shown now, one by name, or none (the cable guesses: an HDMI input on a DisplayPort cable, or the reverse, is another input). An adapter cable can fool the guess; a pick fixes it.
* **Numbers** are the screen capture's (`monitor:2`).
* **Off the desktop:** on an NVIDIA card, a monitor still lists and switches its inputs, and this PC's input adds it back with [Extend all](TOOLS.md#monitors). Otherwise it's dim, with only the rows that bring it back.
* **Asks first** when a switch would leave no monitor showing this PC, or a layout row affects one on another input (judged by your pick, else the cable, else the app's own switch).
* **No inputs?** Many monitors ship with DDC/CI off in their own on-screen menu (look for "DDC/CI"); a duplicated monitor's inputs can't be told apart until Extend.

### The MIDI pane

`/midi` binds a MIDI pedal, pad or button to any slash command, your own too, or to an action.

* **Bindings tab:** each button and what it runs, then *Learn a button…*. With *MIDI input* off, its first line says `o` turns it on.
* **Devices tab:** the MIDI inputs, which are open, and the last message heard, *press* or *release*, to see what a pedal sends (`--midi-check` too).
* **Learning:** press the button, then pick an action, or a command and add its words (type to filter). A note, a program change or a controller rising past halfway is a press.
* **While this pane is open,** buttons only show what they send; nothing runs.
* **A press** runs its command as a [keyboard shortcut](#keyboard-shortcuts) does, with a 🎹 flash. A pane that asks you something ignores any that would close it, so a pedal never answers a question or closes a field you are typing in.
* **Only bound devices open,** so other apps keep the rest. One another app holds shows *in use*; a second copy of this app may find the pedal in use, or both hear it.
* **The model can't change your bindings:** they live in the profile's `configs/midi.json`.

| Action | What it does |
|---|---|
| `talk` | Push-to-talk: press to listen, press again to finish. Not during a reply, but in a `/botchat` it cuts the bot short. |
| `talk-hold` | Listens while the button is down, through pauses, for up to two minutes. |
| `esc` | Silences a timer or the voice, stops a reply, discards a recording or closes a pane. It never clears your draft or opens `/rewind`. |
| `send` | Sends the draft as Enter does; finishes a recording. |
| `page-up` `page-down` `top` `bottom` | Scroll the transcript, during a reply too. |
| `line-up` `line-down` | Scroll a few lines, again and again while held. |
| `message-up` `message-down` | The previous or next message. |
| `play-pause` | Pauses or plays the `/read` reading. |

* **Which pedals:** `talk` suits pads, momentary pedals and program changes. On a latching pedal use `talk-hold`: on listens, off finishes. A program change has no release, so it can't use `talk-hold`.
* **Works backwards?** If the Devices tab shows *release* as your foot goes down, flip the pedal's polarity switch.
* **A pedal pulled out while held** counts as let go within a few seconds, so the microphone never stays open.
* **With text on the line** a talk button does nothing, unless [*STT destination*](SETTINGS.md#voice) is `draft`.

### Folder picker

* **Opens from** `/cwd browse` and the *Working directory (cwd)* and *Obsidian › Vault* rows: a folder tree, with `⌂ profile` (the profile's `files` folder) and `▣ images` above the drives.
* **Keys:** Space, → and ← (or a click on a folder's icon) open and close folders, `-` collapses all, and Enter or a double-click on a name chooses.

### Tree pane

* **`/tree [<folder>|<file>]`** (🌳 Tree) opens a tree of the working directory, folders first; **`/vault`** (💎 Vault) the same over the Obsidian vault. *File › Hidden files* decides what `/tree` lists; `.git` folders, links and the profile's downloads folder are left out.
* **Keys:** Space, → and ← open and close folders, `-` collapses all and `+` expands all. Enter or a double-click opens a file: a picture in the picture viewer, a PDF or video as `/view` does, anything else in its default app (always on 💎).
* **Alt+M** (or `@ mention`, 🌳 only) closes the pane with the row as an `@` mention on the input line. **Del** deletes the row after a yes; on 💎 one note or attachment, where the vault sends deleted files.

## Keyboard shortcuts

Each runs its command as if typed and keeps your draft. The last column says what it does during a reply: runs at once, opens over it, waits for it, or stops it first.

| Shortcut | Runs | During a reply |
|---|---|---|
| Ctrl+. | `/code` | at once |
| Ctrl+/ | `/settings` | over it |
| Ctrl+B | `/browser` (the [Browser window](#the-browser-window)) | at once |
| Ctrl+E | `/explore` | at once |
| Ctrl+F | `/find` | waits |
| Ctrl+G | `/log` (the [log window](#the-log-window)) | at once |
| Ctrl+H | `/help` | over it |
| Ctrl+J | the emoji picker (not on a Mac) | over it |
| Ctrl+L | cancels the background learning (🧠) | at once |
| Ctrl+M | `/model` | waits |
| Ctrl+N | `/rename` | over it |
| Ctrl+O | folds or unfolds tool calls, code, diffs, thinking and command output | at once |
| Ctrl+P | `/profile` | waits |
| Ctrl+Q | `/queue` | over it |
| Ctrl+R | `/reasoning` | over it |
| Ctrl+S | `/server` | waits |
| Ctrl+T | `/tools` | over it |
| Ctrl+U | `/usage` | over it |
| Ctrl+W | `/webui browser` (the [Web UI](#web-ui) on the app's computer, at its HTTPS address when it answers) | at once |
| Ctrl+Alt+. | `/terminal` | at once |
| Ctrl+Alt+B | `/botchat --resume` | ends a running botchat at once, else waits |
| Ctrl+Alt+C | `/clear` | stops it first |
| Ctrl+Alt+D | `/mcp` | over it |
| Ctrl+Alt+E | `/sessions` (`/usage` › Sessions) | over it |
| Ctrl+Alt+F | `/favorites` | over it |
| Ctrl+Alt+H | `/theme` | waits |
| Ctrl+Alt+K | `/botchat --kill` (the extra embedded servers a botchat left) | waits |
| Ctrl+Alt+L | `/learn` | waits |
| Ctrl+Alt+M | `/memory` | over it |
| Ctrl+Alt+N | `/new` | stops it first |
| Ctrl+Alt+P | `/prompts` | over it |
| Ctrl+Alt+Q | `/queue send` | at once (under *Queue mode* `manual`, when it ends) |
| Ctrl+Alt+S | `/skills` | over it |
| Ctrl+Alt+U | `/comfy view` (the [picture viewer](#the-picture-viewer)) | at once |
| Ctrl+Alt+V | `/camera live` (the [camera window](#the-camera-window)) | at once |
| Ctrl+Alt+W | `/webui` (the Web UI pane) | over it |
| Ctrl+Alt+X | `/splash` | stops it first |
| Ctrl+Alt+Z, twice | puts the embedded model to sleep | at once |
| F9 | `/camera snap`, attached to the line | waits |
| F10 | `/screen`, attached to the line | waits |

* **In a pane** a shortcut closes the pane and runs. Ctrl+., Ctrl+Alt+., Ctrl+E, Ctrl+W, Ctrl+L, the window chords and Ctrl+Alt+Z leave it open; Ctrl+F in a find closes it. A pane that asks you something ignores them all.
* **Window chords** (Ctrl+G, Ctrl+B, Ctrl+Alt+U, Ctrl+Alt+V) close their window when pressed again (Ctrl+B a minimized Browser window too); the typed command only opens it. Ctrl+B leaves the Browser window open while a bot check waits in it.
* **A MIDI button** you bound runs its command as a shortcut does, or its action, here and during a reply, even with the terminal in the background ([The MIDI pane](#the-midi-pane)).
* **Bars** have no shortcut: `/perfbar`, `/toolbar`, `/homebar` and `/header` show or hide them.
* **Ctrl+Alt+Z** twice within two seconds puts the embedded model to sleep: its memory is freed and your next message loads it again.
  * It stops any reply, load, botchat or loop on the model first, and queued messages wait. An open `/draft` or `/prompts` editor stays open.
  * One press alone only shows the offer, and it works with *Embedded idle sleep* off too.
  * While it sleeps, `/usage` and the bars keep its last figures, marked 💤.
  * A model kept loaded behind another server ([One local model](SETTINGS.md#model)) sleeps the same way: that server's reply goes on, and `/server` loads it again.
* **F9 and F10** need no modifier; the picture viewer and thumbnail browser use them for their own keys.
* **On a Mac**, Ctrl+] stands in for Ctrl+Alt+. (`/terminal`), Ctrl+D for Ctrl+M and Ctrl+Option+A for Ctrl+Alt+M (the originals work in the app's windows). Ctrl+Option chords need Option as Meta ([What differs](MAC.md#what-differs)).
* **A chord that does nothing**, a pane's Alt+ key too, may be another program's global hotkey: `/keycheck`, or Alt+K on `/help`'s Keys tab, shows which are held.

## Commands typed during a reply

* **Open their pane over the reply:**
  * Info: `/help`, `/about`, `/usage`, `/keycheck`, `/tree`, `/vault`, `/delete`
  * Settings: `/settings`, `/profile persona`, `/profile operata`, `/profile vocalia`, `/stt destination`, `/tools`, `/mcp`, `/skills`, `/commands`, `/comfy`, `/reasoning`, `/sampling`, `/webui`, `/toolbar edit`, `/perfbar edit`, `/homebar edit`, a home bar chip's pane
  * Conversation: `/memory`, `/queue`, `/sessions`, `/sessions here`, `/sessions title`, `/rename`, `/clear history`, `/prompts`
  * Lists: `/docker`, `/eventlog`, `/net`, `/services`, `/tasks`, `/monitors`, `/midi` (and `learn`), `/ad`, `/youtube`, `/hf`, `/shopping`, `/browser links`, `/camera list`, `/ha states`, `/view` and the picture commands' `browse`, `/process`, `/downloads`, `/update`, `/update rollback`
* **Run at once:**
  * Display: `/mark`, `/header`, `/toolbar`, `/perfbar`, `/homebar` (and `on`, `off`), `/expand`, `/collapse`, `/window` (and `size`; `reset` waits), `/log`, `/terminal`, `/code`, `/shortcut`, `/explore`, `/open`, `/cwd`
  * Voice and camera: `/tts`, `/stt` (and `wake`, `interrupt`, `destination <value>`, `pttkey <key>`), `/camera live`, `watch`, `off`, `use`, `view` and `thumbs`, `/screen view` and `thumbs`
  * Pictures: `/view <path> --window` or `--thumbs`, `/view <file.pdf>`, and `view` or `thumbs` after `/comfy`, `/splash`, `/pasted`, `/downloads`, `/render` or `/ha stills`
  * The reply's settings: `/reasoning <level>`, `/sampling <field>`, `/sampling <field> <value>`, `/sampling off|on`, `/queue clear`, `/queue send`, `/queue mode <word>`, `/queue cancel <word>`
  * Others: `/update notes` and `cancel`, `/downloads clear`, `/browser downloads`, `/copy`, `/memory remember`, `/timer`, `/ha`, `/webui copy`, `/webui browser`, `/browser <url>`, `/prompts <n>`, `/process <id>`, `/docker logs <container>`, `/monitors list`, `/midi list`, `on`, `off` and `forget`, `/commands save <name>` (saves the message the reply answers)
* **Stop the reply first:** `/clear`, `/new`, `/splash`, `/rewind`, `/undo` (`/undo purge` waits instead), `/exit`
* **Everything else** waits for the reply, queued behind earlier messages (*Queue cancel mode* applies).

In a pane over a reply, rows that would disturb it (a reconnect, the profile, the working directory, the theme, a session, a skill's page, an MCP server) answer *(not while a reply runs)*.

## The hints bar

The keys that apply right now, on a row of their own over the status bar (*Hints bar*). It shows one hint at a time, the first of:

1. The offer after Ctrl+Alt+Z: press it again to put the model to sleep.
2. A waiting second press: Ctrl+C to exit, Esc to rewind, Del for a splash picture.
3. A custom command's argument hint (`/review <subject>`) while you type its arguments and no list is open.
4. An open pane's keys.
5. The link or path under the pointer.
6. What the arrows do right now: the splash's pictures, the picture strip, `/read`'s keys.

* **auto** (the default): the row comes with a hint and stays, blank, until you send, a reply ends, a pane opens or closes, the window is resized, or 10 idle seconds pass. Typing never moves the input line; a hover never brings the row up.
* **always** keeps the row; **off** puts the hints at the end of the status bar's left group.
* During a reply it shows only a pane's keys or the Ctrl+Alt+Z offer; **Esc to stop** stays on the status bar.
* A double-click or a right-click opens its setting, *Layout › Hints bar*. It moves with the other bars in *Toolbar order*.

## The status bar

The row under the hints bar (*Status bar*); [Bar checklists](#bar-checklists) moves and pins its sections.

* **Left by default:** **Status** (🕶️, 🔊 🎤 👂 ✋, 🏷️, 📝, 👥), **Spinner** (during a reply, with its clock and **Esc to stop**; always on), **Reading** (`/read`, `/echo`).
* **Right by default:** **Usage** (context and tokens), **KV cache** (an embedded model's KV precision, like `8-bit`; nothing on other servers), **Model** (name and reasoning icon, 💤 while asleep, [when idle](SETTINGS.md#embedded) or by Ctrl+Alt+Z) and **Working directory** (off by default). The busy row keeps the same sides.
* **The spinner's word:** `thinking`, `writing` for the text, `writing present_audit` while the model writes a tool call, then the tool's name while it runs.
* **A call's size**, `(41.0k chars)`, shows past 1,000 characters where the server sends the call as it's written; elsewhere nothing shows until it's done.
* **A runaway `present_audit` call** (the model repeating itself) is stopped, and the reply ends on an error.
* **Narrow window:** the model's name and the path shrink, then go; then the right group gives way, then the left. The spinner goes last.
* **Background setups** (MCP servers connecting, the voice models' first load) show 🔌, 🎙️ or 🔈 on [the lower rule](#the-screen); the input line stays yours.
* **Leading the Status section:** 🕶️ while the conversation is [private](#private-conversations), then 📝 in plan mode. Jobs (loops, downloads, setups, learning, the camera), the queued count and the timers show on [the lower rule](#the-screen).
* **An audit that ends on its own** prints its open findings as a table (most severe first, at most 40) and opens its done pane on **Keep report** ([Pane keys](#pane-keys), [Code audit](COMMANDS.md#code-audit)).

| Double-click | Does |
|---|---|
| the model name (an embedded model's alias, as an id) | `/server` |
| the reasoning icon (the level the model gets) | `/reasoning` |
| 💤 after it (the embedded model is asleep) | *Embedded idle sleep* in `/settings` |
| the KV cache's precision, like `8-bit` | `/server kv` |
| the working directory | `/cwd browse` |
| the tokens or spinner | `/usage` |
| 🕶️ (private) | clears the conversation, as `/clear`, after a yes |
| 👥 (after a botchat) | `/botchat --resume` |
| blank space (a right-click too) | *Layout › Status bar*, its checklist; Esc there goes to the Layout tab |

## The toolbar

Icons under the status bar (*Tool bar*), each shown while checked there. A click names an icon; a double-click or a right-click opens it, a tool switch on its row in `/tools`. "Dark" means on a dark background, as a group that is off shows.

| Toolbar item | Shown | Opens |
|---|---|---|
| ⚙️ 🪪 🧮 🔌 🪄 💬 📊 | always | `/settings`, `/profile`, `/theme`, `/mcp`, `/commands`, `/sessions`, `/usage` |
| 🛠️ | dark while no tool is offered (*Model › Offer tools* off, or all off on `/tools`' Offered tab) | `/tools` |
| 🎓 | dark while *Agent skills* is off | `/skills` |
| 📱 | dark while *Web UI* is off | `/webui` |
| 🎹 | dark while *MIDI input* is off | `/midi` |
| 💾 | dark while *Memory mode* is `off` | `/memory` |
| 📣 | always | `/prompts` |
| ⏳ | dark while *Queue mode* is `off` | `/queue` |
| 🙋 | dark while *Ask user* is off | `/tools ask` |
| 🔒 / 🚀 / 🚫 | *Shell policy* `ask` / `yolo` / `off` | `/shell policy` |
| 👮 / 🥷 / 🕵️ | *Shell › Police* `patrol` / `off` / `detective` (Windows only); dark while the policy is `off` | `/shell police` |
| 🫧 / 🦋 | *Shell › Isolation* `on` / `off`; dark while the policy is `off` | `/shell isolation` |
| 🧱 / 🌍 / 🏡 / 🌉 / 🛡️ | *Shell › Isolation network* (what an isolated command may reach; 🛡️ `hosts` is Windows only); dark while the policy is `off` or isolation is off | `/shell isolation network` |
| 📁 🖼️ 🌐 🦉 🐳 💎 🛢️ 🔮 🐬 🪶 🦆 🐘 🔗 🏠 🎨 📸 🖨️ | dark while off | `/tools files`, `image`, `web`, `advisors`, `docker`, `obsidian`, `sql`, `oracle`, `mysql`, `sqlite`, `duckdb`, `postgres`, `unc`, `ha`, `comfy`, `camera`, `print` |
| 🪵 | dark while off, or where there are no event logs to read | `/tools eventlog` |
| 📡 | dark while off | `/tools network` |
| 🧩 📅 | dark while off; Windows only ([MAC.md](MAC.md#what-works)) | `/tools services`, `tasks` |
| 🏢 | dark while off, or on a system other than Windows or macOS | `/tools directory` |
| 📄 ⚡ | always | the [log window](#the-log-window); `/process` |
| 💖 | always | `/favorites` ([picture favorites](COMMANDS.md#picture-favorites)) |
| 📺 🤗 📥 ⭐ 🛒 | always | `/youtube list`, `/hf`, `/downloads`, `/browser links`, `/shopping` |
| the working directory (`~` for your user folder) | pinned right | `/cwd browse` |
| **Model name** (an embedded model's alias, as an id) and its icon | pinned right, with a server connected | `/server`; the icon `/reasoning`; 💤 *Embedded idle sleep* |
| **KV cache** | off by default, pinned right before the model; an embedded model's KV precision, like `8-bit`, nothing on other servers | `/server kv` |
| blank space | — | *Layout › Tool bar*, its checklist |

* **Dividers** (`│`) show only between two visible items ([Bar checklists](#bar-checklists)).
* **Narrow window:** the icons come first; the model name and the path shrink, then go; then items drop from the right group, then the left.

## The performance bar

Meters updated once a second (*Performance bar*): **CPU**, **RAM**, **GPU**, **VRAM** (**GMEM** on a Mac), **NET**, **NET↓**, **NET↑**, **CTX**, **TOKS**, **TTFT** and **PROC**. `/perfbar text`, `gauge` or `led` (or Alt+L on its checklist) picks the look; `/perfbar` hides it.

* Values turn amber from 60 % and red from 85 %. A meter the machine can't read is left out.
* NET is the share of the link speed, NET↓ and NET↑ bits per second, on the busiest adapter with a gateway. PROC counts the commands still running, a foreground one once it has run 2 s.
* CTX is the share of the model's context window in use, counted as the Status bar counts it. It shows – until the window is known.
* TOKS is tokens per second, the Status bar's figure, as a number; – until a reply has run.
* TTFT is the wait for the model's first token on the latest request, in seconds; – until one is known.
* While the bar shows CTX or TOKS, the Status bar leaves out its % or tok/s.
* **On a Mac** RAM is Activity Monitor's *Memory Used*; GMEM is the GPU's share of what macOS lets it use.
* Meters are pinned left, center (the default) or right. On a narrow row they shrink, then show numbers only, then the side groups give way.
* A double-click or a right-click on the bar opens its checklist, *Layout › Performance bar*.

## The home bar

Chips for Home Assistant rooms and devices, the shopping list and this PC's monitors (*Home bar*); see [TOOLS.md](TOOLS.md#home-assistant). `/homebar` hides or shows it.

* **Chips:** a light wears its own color, a room counts its lights on (`2/5`), sensors show values, thermostats current → target, players ▸ or ‖. Off is dim.
* **Alerts:** an open door, a leak, a jammed lock or a low battery turns amber or red. Every chip goes dim while Home Assistant is unreachable.
* **🛒 n** counts the shopping lines still to get and opens `/shopping`; it needs no Home Assistant.
* **🖥️** (Windows only, the glyph alone) is this PC's monitors: a double-click or right-click opens [the monitors pane](#the-monitors-pane) on its Setups tab.
* **📹** is a camera: a double-click or right-click shows its still in [the picture viewer](#the-picture-viewer) (else the transcript), kept in `home-cameras` in the profile's `images` folder. `…` while it comes, `!` if none came.
* **A click** shows a chip's state. **A double-click** toggles a light, switch or fan, turns a room's lights off (or on), runs a scene, plays or pauses, or moves a cover.
* **A right-click** opens the chip's actions (a room's: its devices). A chip shows `…` until a change is reported, `!` after six seconds without.
* **Asks first:** unlocking, opening a garage, gate or door, and disarming an alarm. An alarm that wants a code is disarmed in Home Assistant itself.
* **Live:** while shown, the bar follows its devices. A refused key isn't retried until the URL or key changes.
* **Narrow window:** names shrink, the side groups give way, then the center pages behind ‹ ›. A double-click or right-click on blank space opens the bar's setting, *Layout › Home bar*.

**The picker** (Enter on *Home bar*, or `/homebar edit`):

* **On the bar:** the chips under **Pinned left**, **Pinned center** and **Pinned right** ([Bar checklists](#bar-checklists)). Enter on one also offers:
  * **Rename on the bar…**: an alias ("PC"; blank shows the emoji alone). **Default name** puts Home Assistant's back; panes keep the real name.
  * **Change emoji…**: the [emoji grid](#the-avatar-picker), fixed whatever the state; **Default emoji** or 🚫 puts the chip's own back. `/homebar emoji <item> = <emoji>` does the same.
  * **+ Add divider** (the last row): a dim `│`, shown only between two chips of its group.
* **Other tabs:** **Rooms** (by floor), **Lights**, **Switches** (and fans), **Sensors**, **Climate**, **Media**, **Scenes** (and scripts), **Security** (locks, covers, alarms, cameras), **Zones** (people in each), **Other**, **Monitors** (Windows only), **Shopping**.
  * Space or Enter adds or removes; typing filters by name, id, room or label.
  * Without Home Assistant only **On the bar**, **Monitors** and **Shopping** show.
* **bar:** at the end of the tab strip: see [Bar checklists](#bar-checklists).

## Bar checklists

The *Status bar*, *Tool bar* (`/toolbar edit`) and *Performance bar* (`/perfbar edit`) checklists, and the home bar's **On the bar**, share these keys:

* Space or Enter checks or unchecks; Del unchecks (on the home bar, takes off). None checked hides the toolbar or the performance bar.
* **bar:** on the title row hides the bar and keeps its items, as `/toolbar`, `/perfbar` and `/homebar` do; again brings them back. While hidden, the page still lists them, dim, and changes keep it hidden. Its key is Alt+H on the Tool bar and Performance bar pages.
* On the home bar picker, **bar:** is at the end of the tab strip and has no key, because the tabs filter as you type.
* The Tool bar's **bar:** reads hidden whenever nothing checked is drawn, such as only 🧩 and 📅 on a Mac.
* Typing filters the list; while it does, moves, pins and dividers wait until Esc clears it.
* Alt+A and Alt+N pick all or none of the rows shown; Alt+D the default, which also puts back the default order, sides and dividers.
* Shift+←/→ (or Alt+←/→) pins the item to the other side; on the performance and home bars, to the next group over (left ↔ center ↔ right).
* Shift+↑/↓ (or Alt+↑/↓) moves it a place, crossing into the next group at the edge; Shift+Home/End to its group's top or bottom.
* **Performance bar:** **look:** on the title row (Alt+L) steps text, gauge, led.
* **Status bar:** the Spinner can only be moved, not unchecked. The row reads `default`, `all`, `none`, or the left group's sections, `|`, then the right group's.
* **Tool bar dividers:** Alt+V (*+ divider* on the title row) puts a dim `│` after the item under the cursor; it moves like an item, and Del takes it out. The default draws five: `⚙️ 🛠️ 📊 │ 📣 🪄 🎓 │ 🪪 🦉 🙋 │ 🌐 📁 🔗 │ 💾 📱 🤗 │ 🚫 👮 🦋 🧱`.

*Toolbar order* orders the five bars: Shift+↑/↓ (or Alt+↑/↓) moves the bar under the cursor, Shift+Home/End to the top or bottom, `d` the default. A bar that is off keeps its place.

## The avatar picker

* Enter on *Model avatar* (or `/avatar model`) opens a grid of every emoji your terminal draws (no flags); *User avatar* (or `/avatar user`) opens it for your own lines.
* **Tabs:** **⭐ For you** (matching the profile's name and persona), **🕘 Recent**, then the Unicode groups. Tab and Shift+Tab step them, the arrows move, a double-click picks.
* Type to search (`fox`, `red heart`) or paste an emoji; Esc clears. 🎲 picks at random; 🚫 clears the avatar.
* Enter on a hand or a person opens its six skin tones. Other profiles' avatars are marked.
* Recent picks and the last skin tone are kept per profile (`emoji.json` in its `configs`).

## The welcome splash

* *Welcome splash* `image`: one picture; ←/→ step through them. Del twice on an empty line moves one of the profile's pictures to the folder's `.trash`.
* The whole picture shows, never cropped, centered in the room above the draft line, and it is fitted again when you resize the window.
* *Welcome splash* `robot`: a robot above the draft line follows the mouse (where the terminal reports it) and your typing; your first line takes it away. Short of room it shows just its head, or nothing.
* **Your own pictures** in the profile's `images\splash\` replace the built-in ones; the [picture menu](#the-picture-menu) adds one, `/splash browse`, `view` or `thumbs` opens the folder, `/splash purge` empties it.
* `/splash` shows the splash even when *Welcome splash* is `off` (the picture then).
* **On the Web UI** the picture leads the transcript until the first message from either side; the robot isn't shown.

## The app's windows

What every window shares:

* **Focus:** opened by its key chord, a window stays behind the terminal; by a typed command, it comes to the front; from the `/favorites` or picture pane, it comes to the front and the keyboard stays in the pane. However it closes (Esc, Alt+F4, ×, its chord), the terminal gets the keyboard back.
* **Keys:** Tab brings the terminal forward; a Ctrl or Alt chord the window doesn't use runs in the chat, except Ctrl+Z and Ctrl+Y, which do nothing there. The Browser window keeps every key for its pages; on Windows the video window keeps Tab.
* **Place and look:** a window reopens where it last closed, closes with the app, and wears the theme unless *Themed external windows* is off. `/window reset` closes them all and puts them back where the system places a new window.
* **On a Mac:** the shared keys (⌘W, ⌃⌘F) and why there are no windows over SSH: [What differs](MAC.md#what-differs).

### The picture viewer

* **Opened by** a double-click on a picture in the transcript (*Image viewer* can name another program), `/view <image or folder> --window` (following new pictures), the picture pane and `/favorites` (a double-click on the picture beside the list too), and `/comfy view`, `/camera view`, `/screen view`, `/splash view`, `/pasted view`, `/downloads view`, `/render view`, `/ha stills view` or [`/ha camera`](COMMANDS.md#integrations).
* With no window, `/view --window` draws in the transcript; a PDF goes to [the Browser window](#the-browser-window).

| Key | Action |
|---|---|
| ← / →, the wheel, **<** / **>** | Newer / older (newest at the left, where it follows new pictures) |
| Home / End | Newest / oldest |
| Right-click, Apps key, Shift+F10 | The [picture menu](#the-picture-menu) |
| F11 or double-click | Full screen |
| Drag the picture | Copies the picture where you drop it; on the terminal's line, attaches it |
| Del twice within 2 s | Deletes the picture: to the Recycle bin (the Trash on a Mac) under *File › Delete to Recycle bin*, else for good. Refused on a favorite |
| F | Marks or unmarks the picture as a [favorite](COMMANDS.md#picture-favorites) (★ in the title); Ctrl+F still goes to the chat |
| F9 · ↑ / ↓ · F10 | Slide show on or off (5 s; the **<** and **>** buttons hide while it plays) · a second more or less · folder or random order |
| Esc | Stops the slide show, then leaves full screen, then closes |

* The viewer, the thumbnail browser and the picture strip follow each other's selection. A set of favorites (`/favorites view`) shows in its own order.
* **On a Mac** ⌫ is Del, a two-finger swipe steps, Control-click is a right-click.

### The picture menu

A right-click in the viewer or the thumbnail browser.

* **The other window:** Open in the viewer (in the thumbnail browser), Show in the thumbnails (in the viewer: the picture's folder, or the favorites set it's showing, the picture selected).
* **Edits:** rotate and flip, color (grayscale, sepia, negative, polaroid), resize, convert (PNG, JPEG, GIF, BMP), shrink the file under a size, strip metadata losslessly. *Image › Edit mode* decides whether an edit writes `photo-edited.png` or replaces the picture.
* **The file:** copy its path, show it in Explorer (Finder on a Mac), attach, use as ComfyUI input, print, add to the splash images, or delete it unasked (for good unless *File › Delete to Recycle bin* is on). Attach and ComfyUI input work mid-reply.
* **Favorites:** ★ Favorite marks or unmarks it; Categories › puts it in one category per click (several at once: the `/favorites` pane or the Web UI). Make categories in `/favorites`.

### The thumbnail browser

`/view <folder> --thumbs`, `/comfy thumbs`, `/camera thumbs`, `/screen thumbs`, `/splash thumbs`, `/pasted thumbs`, `/downloads thumbs`, `/render thumbs`, `/ha stills thumbs` and the picture pane show a folder's pictures, oldest first, new ones at the end.

| Key | Action |
|---|---|
| Click / double-click or Enter | Select (an open viewer follows) / open in the viewer |
| Arrows, PgUp / PgDn, Home / End, the wheel | Move, scroll |
| + / − or Ctrl+wheel | Bigger / smaller thumbnails |
| F5 | Re-read the folder and fit the thumbnails |
| Del twice within 2 s | Deletes the picture, as in the viewer (to the Recycle bin or Trash, else for good); refused on a favorite |
| F | Marks or unmarks the selected picture as a favorite (★ on its caption) |
| F11 or double-click between thumbnails | Full screen |
| Drag a thumbnail | Copies the picture where you drop it; on the terminal's line, attaches it |
| Esc | Closes the menu, then leaves full screen, then closes |

* A right-click opens the picture menu, with *Open in the viewer* first.
* **On a Mac** ⌫ is Del; ⌘= and ⌘− or a pinch change the size.

### The log window

`/log` (Ctrl+G, 📄) shows this run's diagnostic log from the start, with or without `--log`: the newest 20,000 lines, colored by level. At the bottom it follows new lines; scrolled up it holds still (*paused*). Drag selects, Shift+click extends.

| Key | Action |
|---|---|
| ↑ / ↓, PgUp / PgDn, the wheel | Scroll; at the bottom it follows again |
| Ctrl+Home / Ctrl+End or Ctrl+E | First line / last line, following |
| Ctrl+A / Ctrl+C | Select all / copy |
| F11 or double-click | Full screen |
| Esc | Leaves full screen, then closes |

* **On a Mac** ⌘A and ⌘C select and copy, ⌘↑ and ⌘↓ go to the top and bottom.

### The process window

* `/process <id>` (or Enter on `/process`'s list, ⚡) shows a process's last 5,000 lines live, a foreground run's too, with the log window's keys, stderr in the warning color. The title shows the id, command and state (`running`, `exited 0`, `stopped by you`).
* **Ctrl+K** twice within 3 seconds stops it and everything it started; the model hears of it.
* **B** twice within 3 seconds moves a foreground `run_command` or `/cmd` run to the background: the wait ends and it keeps running.

### The Docker log window

* `/docker logs <container>` (or **logs** on a container in `/docker`'s pane, 🐳) follows a container's log live, with the log window's keys, stderr in the warning color.
* It starts with the last 200 lines, or the number you give. Another container switches the window in place.
* A stop, restart or a new container of the same name gets a dim line, and the window follows on, showing nothing twice.
* The title shows the container and whether it is following, waiting for it to start, waiting for Docker, or unable to read the log.
* None of it goes to the model, the session or the Web UI.
* A very long line from a container started with a terminal (`-t`) may show a time in the middle.

### The camera window

`/camera live` (Ctrl+Alt+V) shows the camera live until you close the window or type `/camera off` (macOS 14+ on a Mac).

* It never takes the keyboard. F11 or a double-click is full screen; Esc leaves full screen, then closes it.
* *Camera › Preview* `live` shows the camera pane's shot here as you frame it.
* Live view, the pane, watch mode and `/botchat` can share the camera at once. Ctrl+Alt+V closes only a window `/camera live` opened.
* **An unplugged camera freezes the window silently** on its last frame, with nothing in the transcript, until `/camera off`.

### The video window

Where YouTube videos play under *YouTube › Open links in* `youtube-window`, the default ([TOOLS.md](TOOLS.md#youtube)), and video files under *Video › Video player* `video-window` ([TOOLS.md](TOOLS.md#video)).

* A video or playlist link clicked in it (the YouTube logo, an end screen) plays where the setting says; anything else opens in your default browser.
* It doesn't take the keyboard. F11 is full screen; Esc leaves it, then closes the window. YouTube's own keys (Space or K, ←/→, F, M) work once you click into the video.
* **A video file** plays in the window's own player, with the same keys at once. One it can't decode says so.
* **On a Mac** (macOS 14+, WebKit) the player's own full-screen button fills a Space of its own; Esc brings it back.

### The Browser window

A browser window of the app's own (Windows; macOS 14+ on a Mac, where it is WebKit: [The Browser window on a Mac](MAC.md#the-browser-window-on-a-mac)). When you close it, its cookies go to the web tools.

* **What opens it:** the web tools, for a bot check ([TOOLS.md](TOOLS.md#the-browser-window)), which a Web UI page can also see and drive with *WebUI › Bot check* on ([A bot check from the page](#a-bot-check-from-the-page)). `/browser [url]` opens it for you (bare, on *Web › Browser home page*).
* **Driven by the model** (*Web › Browser open* `browser-control`): its title starts *model*, the page's edge glows, and what it clicks or types into is ringed. It doesn't take the keyboard ([TOOLS.md](TOOLS.md#driving-the-browser-window)).
* **Take over:** a button on the bar while the model drives. The page stays as it is and becomes yours, and the model leaves the window alone until its reply ends; closing the window stops it too.
* **The bar:** back, forward, reload (✕ stops a load), home, a padlock (https) or a warning (http), the address box, Go, and open in your default browser.
* **The address box:** words that aren't an address search with *Web › Search method* (DuckDuckGo's site under `metasearch`, which has no results page); `file:`, `javascript:` and local paths are refused.
* **Keys:** Ctrl+W closes; F5 or Ctrl+R reloads; Alt+← / Alt+→ go back and forward; Ctrl+L, Alt+D or F6 go to the address box (Esc there restores it).
* **More keys:** Ctrl+H the history; Ctrl+D saves or unsaves the page; Ctrl+Shift+O the links; Esc stops a load and never closes the window.
* **Its keys win:** inside it, Ctrl+W and Ctrl+H are its own, not the terminal's. Ctrl+B in the terminal opens and closes it (never under tmux, whose prefix is Ctrl+B).
* **On a Mac**, Safari's keys (its other differences: [The Browser window on a Mac](MAC.md#the-browser-window-on-a-mac)):
  * ⌘W closes, ⌘R reloads, ⌘[ / ⌘] (or a mouse's side buttons) go back and forward, ⌘L the address box, ⌘⇧H home.
  * ⌘Y the history, ⌘D saves, ⌘⇧O or ⌘⌥B the links, ⌘. or Esc stops.
  * ⌘F finds (⌘G, ⌘⇧G), ⌘+ ⌘- ⌘0 zoom, ⌘P prints; ⌘C, ⌘V and the other editing keys work in the address box and the page.
  * Full screen is ⌃⌘F; a page's own full screen fills a Space of its own, as in Safari.
* **Full screen:** F11, keeping the bar. A page's own full screen (a video's button) takes the window and hides the bar. Esc leaves the page's first, then F11's.
* **History** (🕘, Ctrl+H): newest first, older by day, with **Clear history**. *Web › Browser privacy* `clear-history` clears it at each close; `keep-history` keeps it in `<profile>\configs\browser-history.json`. Cookies and sign-ins stay either way.
* **Links** (☆, ★ on a saved page): up to 190, the first 15 on the menu, the rest in submenus, all on `/browser links` (⭐). Kept in `<profile>\configs\browser-links.json`.
* An address holding a user name or password is never saved. The model reaches the links with `web_links` and `web_save_link` ([TOOLS.md](TOOLS.md#web)).
* **Per profile:** sign-ins and solved checks are kept per profile (a Mac's: [MAC.md](MAC.md#the-browser-window-on-a-mac)); switching profiles closes the window. Two copies of the app can each open it on different profiles; a second copy on the same profile can't open it.
* **Clearing:** `/browser clear history` clears the pages it visited. `/browser clear all` asks, then clears the history, all cookies, all site data and the [downloads](#browser-downloads); your links stay.
* **A PDF:** `/view report.pdf` shows a PDF (in the working directory, or by its full path in the profile's images or downloads folder) in the window's viewer, from a copy deleted when the window closes; the open button opens the file in its own program.
  * Not kept in the history, can't be saved as a link, hands no cookies over. A policy that makes Edge download PDFs makes the window download it.
  * Where the window can't take it (a bot check waiting, no WebView2 runtime, a Mac before macOS 14 or over SSH), it opens in its own program (Preview on a Mac).

### Browser downloads

What a browser session of the app downloads is saved in `<profile>\downloads`, never in your own Downloads folder.

* **Which sessions:** the Browser window, for you or driven by the model, and the page reads of `web_fetch` ([TOOLS.md](TOOLS.md#files-a-page-downloads)). `download_file` still saves into the working directory.
* **Names:** a taken name gets a number, never an overwrite. The file is marked as from the internet, so Windows or macOS checks it as any download.
* **Finding them:** `/browser downloads` opens the folder; `/downloads browse`, `view` and `thumbs` show its pictures, which can be favorites.
* **The model** reads the files there and can copy one into the working directory, but changes none.
* **Deleting:** `/downloads purge` takes the pictures, `/browser clear downloads` every file. Both ask, follow *File › Delete to Recycle bin*, and keep favorites and downloads still running.
* `/profile delete` deletes them for good with the profile; its question says how many there are.

## Private conversations

A private conversation leaves nothing in the session history. `/private on` makes the one on screen private, `/private off` ends it, and `/private` alone toggles. 🕶️ among the status bar's Status icons marks it; a double-click clears it, as `/clear`, after a yes.

* **Going private:** a saved conversation asks first, then its session, input lines and file checkpoints are deleted; the question names any `/tangent` copy or original, which keeps the turns they share. An unsaved one with file checkpoints asks too.
* **Every conversation:** `--private`, `NEONSIDEKICK_PRIVATE` or [Private at start](SETTINGS.md#sessions). Under the flag or variable `/private off` is refused.
* **It ends** with `/private off`, a profile switch, restoring a session (it asks first) or the exit.
* **Ending asks first:** yes/no, or Stay private / End, keep them / End, delete them when there are pictures. Esc stays private.
* `/new`, `/clear`, `/splash` and `/bench` clean up this conversation as an end does, then start a fresh private one. Timed prompts (`/timer … -- <prompt>`) and `/botchat --resume` carry over.
* **Clearing:** `/clear`'s pictures question has Cancel, which keeps the conversation. A reply it stopped stays stopped.
* **What goes at the end:** its screen, ↑ lines, pastes, `/log` lines, timed prompts (the timers still ring), the shell's cut-output logs in `.neon/shell`, the Browser window's screenshots, and its file checkpoints (`/undo` of a private turn works only until then).
* **What stays:** files the model saved, [browser downloads](#browser-downloads) among them; `/browser clear downloads` deletes those.
* **Pictures:** under *Private pictures* `ask` (the default), the end asks whether to keep or delete this conversation's pictures and phone PDFs, from before the switch too. A delete is permanent. Favorites are always kept, and counted.
* **After a crash:** the next start cleans up what a private conversation left, as *Private pictures* says (`ask` asks then).
* **Deletes:** under *Private deletes* `ask` (the default), the model's `delete` and `vault_delete` ask first: Delete for good, the Recycle bin (or the vault's `.trash`), or Don't delete. `delete` deletes for good; `bin` as usual.
* **Under the flag,** restoring a session opens a private copy: the stored session isn't changed.
* **Headless,** `--private` covers the whole run ([HEADLESS.md](HEADLESS.md#carrying-on-a-session)).

Not kept:

* Turns, titles and typed lines in `sessions.db`, and the session's Claude Code threads, with no folder for the working directory under `~/.claude/projects`.
* Reflections, skill uses and the model's own memories, unless *Private learning* is on.
* The words in the `--log` file: each line reads `[private]`, and `crash.log` keeps no messages. Database, Docker, admin, monitor and Home Assistant audit lines stay whole.
* Its copies in the clipboard history: `/copy` and the windows' copies are marked to stay out of it (Win+V, cloud sync, clipboard managers).
* The pictures you choose to delete.

Kept on purpose:

* What the tools change (files, commits, databases, the home).
* What you save yourself: `/memory remember`, `/learn`, prompts, commands, exports, prints, plans, audits and links.

Out of its reach:

* What servers it talks to keep: the LLM, speech and MCP servers, Home Assistant, ComfyUI and the sites it reads. On OpenRouter only providers that keep no data are used ([OpenRouter](SETTINGS.md#openrouter)); Gemini still gets the messages ([Gemini](SETTINGS.md#gemini)).
* What the system keeps: the search index, Recall, the page file, a crash dump, backups and sync, and a deleted file's bytes on the disk.
* Windows left open, the same session open in another copy of the app, and the Browser and video windows' own history and cookies (the Browser window's in `browser-history.json` under *Web › Browser privacy* `keep-history`).
* Without the screen (a redirected console), the terminal keeps what was printed.
* A copy made with the terminal's own selection, or from the Web UI page: the app can't mark those.

## Web UI

A browser front end for the loaded profile, on your phone or another computer: the chat as it happens, the questions the model's tools ask, the house, the shopping list and a video player.

Turn it on with `/webui on` or *Web UI* (`/settings` › Client › WebUI). Not headless.

Out of the box only this computer reaches it. For a phone, set *WebUI › Reach* to `lan` (Alt+L in the pane), or keep `local` and turn on [HTTPS through Tailscale Serve](#https-through-tailscale-serve).

☰ › ℹ️ About shows the version, its licenses and a link to this version's source code on GitHub. A build between releases may link to a tag that doesn't exist yet, or to an older one without its changes.

### Signing in

* **The pane:** `/webui` (Ctrl+Alt+W, the toolbar's 📱, or Alt+W on its settings tab) shows a tab per address of the computer running NeonSidekick, each with its sign-in link, and a QR code wherever a phone can reach it. Scan the code with the phone's camera, or open the link in a browser that reaches that address (`localhost`: this computer alone).
* **The page keeps working** while the pane is open. Any other pane at the computer holds the page's messages, and the page says which one to close.
* **The addresses:** the HTTPS one first when there is one ([Tailscale Serve](#https-through-tailscale-serve)), then Tailscale's ([Away from home](#away-from-home)), then the home network's adapters, fastest first (`localhost` under `local`).
* **HTTPS only:** keep *WebUI › Reach* at `local`; the tabs are then the HTTPS one and `localhost`.
* Other VPN tunnels (and WSL's virtual switch on Windows) aren't listed, but a browser through them connects with the address typed.
* **The link** signs the browser in and leaves the address bar at once; the browser keeps a cookie for a year.
* **The token:** each profile has its own, kept encrypted. `/webui reset`, or a new port, makes a new one and signs every browser out.
* A link sent through a messaging service hands it the token too: run `/webui reset` afterwards.
* **Without the pane** (a redirected console), `/webui` prints the links as notices, so the token reaches the scrollback.

#### The pane's buttons

* **The strip:** `📱 Web UI │ HTTPS · 100.78.20.125 · 192.168.1.217 │ ● enabled │ ⇄ lan │ ↺ reset │ ⧉  copy`, the address tabs, then the buttons.
* Alt+E turns *Web UI* on or off, Alt+L switches *WebUI › Reach* between `lan` and `local`, Alt+R makes a new token after a yes (as `/webui reset`). The server restarts at once.
* **copy** (Alt+C) puts the shown tab's sign-in link on the clipboard; `/webui copy` puts the first tab's. On **Set up HTTPS** it copies the command.
* **↻ check** (Alt+K, Windows only) is there with the **Set up HTTPS** tab: it asks Tailscale again.
* **A double-click on the link or the QR code** opens it on the app's computer, as `/webui browser` does. The HTTPS tab's opens only when this copy of the app answers there.
* **Over a reply** the buttons act at once; a phone watching that reply drops for a moment and reconnects.

#### On the app's computer: `/webui browser`

* `/webui browser` (or Ctrl+W) opens the Web UI signed in, at its HTTPS address when it answers there, else at `127.0.0.1`: in the Browser window under *Web › Browser open* `browser-window` or `browser-control`, else in your default browser (always, with `--external`).
* **The link:** the default browser signs in as *WebUI › Sign-in mode* says. The Browser window gets a one-time link (good once, for a minute) while *Web › Browser privacy* is `keep-history`, else the usual one.
* The transcript and the log say where it opened, never the link. The Browser window keeps no sign-in link in its history or links, never shows one to the model, and never hands the Web UI's cookie to the web tools.

#### Away from home

* Install Tailscale on both devices and sign them in to one tailnet; `/webui`'s **Set up HTTPS** tab has the steps. Scan the HTTPS tab's code once, or the Tailscale tab's without Serve.
* Nothing to open on the router; *WebUI › Reach* must be `lan`, or `local` with [Tailscale Serve](#https-through-tailscale-serve). If Windows calls Tailscale's network Public, the phone can't connect over plain http ([the firewall](#safety-and-the-network)).

#### HTTPS through Tailscale Serve

The page is plain HTTP. Tailscale Serve puts HTTPS in front of it with a real certificate, reachable only on your tailnet.

With HTTPS the page works at home or away, and can use the phone's microphone.

* **The steps are in `/webui`:** its last tab, **Set up HTTPS**, shows them until an HTTPS address is found. On Windows it also marks the ones done. The app shows and copies the command, and never runs it.
* **On the app's computer:** run `tailscale serve --bg <port>`, where `<port>` is *WebUI › Port*. If it prints a link, open it and allow HTTPS. `tailscale serve status` shows the address, `https://<computer>.<tailnet>.ts.net`. For HTTPS alone, keep *WebUI › Reach* at `local` ([Signing in](#signing-in)).
* **If HTTPS still doesn't work,** turn on MagicDNS and HTTPS certificates by hand, on the DNS page of Tailscale's admin console. HTTPS puts the computer's name in a public certificate log.
* **Signing in:** `/webui` then opens on an **HTTPS** tab with that address's QR code and link. Windows finds the address itself; on a Mac, type it into *WebUI › HTTPS address*.
* **Use `tailscale serve`, not `tailscale funnel`:** under `local`, Funnel puts the page on the internet with only the token in the way; `lan` refuses Funnel's requests. The HTTPS tab says which; a Funnel address gets only one-time links, each good once for a minute.
* **Another port:** Serve doesn't follow a new *WebUI › Port*: run `tailscale serve --bg <port>` again. A second profile takes its own HTTPS port, e.g. `tailscale serve --bg --https=8443 8766`.
* **To stop:** `tailscale serve reset`.
* The cookie is per address: a phone signed in over http signs in again over https.

### The tabs

* **The tabs:** Chat, Home, Shopping and Video, each shown only while its setting is on: *WebUI › Chat* (on by default), *WebUI › Home*, *WebUI › Shopping* and *WebUI › Video* (off).
* **The ☰ menu:** Chat is a link in the header; the other tabs that are on sit behind ☰, which names the open one (🏠 Home ▾); ℹ️ About is last.
* **With Chat off** the page opens on Home, else Shopping, else Video, and the phone gets no transcript, message line or questions (the PC asks as always).
* With none on, the page names the four settings and opens a tab once one is on. A tab turned off while open moves to one that's on.

### The Chat tab

#### Messages

* **Drafts:** the page and the PC never see each other's drafts (one set aside with Esc at the PC included). Sent lines share the profile's message history, so ↑/↓ on either side bring them back.
* **Sending:** Enter sends on a desktop; on a phone it adds a line (tap ➤). ✕ clears the box and *Undo* puts it back. Stop (■) shows while a reply runs or this page's voice plays on.
* **On a desktop** the message box takes the keyboard when the page opens, when you come to its window and when you click an empty spot; selected text stays selected.
* **📎 Attach:** up to 4 pictures or PDFs go with your next message: 20 MB each, 60 MB in all, counting waiting messages'.
* **Attachments are saved** in the profile's `images\pasted` folder, a picture's location data stripped. An iPhone's HEIC photo needs Windows' HEIF extension, or *Most Compatible* in its camera settings (Windows only; [MAC.md](MAC.md#what-works)).
* **The dropdown** completes the `@ # $ % ^ *` mentions and, with *WebUI › Commands* on, the commands the page may run. `@` lists files only while *File tools* and *Mentions › @ files* are on. *WebUI › Connection notes* adds a `%` or `^` connection's server and database.
* **Queued:** a message goes after the PC's queue. During a reply it waits (in Queued and in the [Queue panel](#the-pages-sheet), not in `/queue`) and goes when the reply ends. At most 20 wait, 48 KB each. Over the message box the first three show, then *+n more*.
* **Under *Queue mode* `manual`** a message joins the PC's `/queue`, after the reply if one runs, until *Send now* in the Queue panel or `/queue send`. Commands and spoken messages still go at once.
* **After a cancel** under *Queue cancel mode* `hold`, waiting messages are held under a **Resume** banner; a new message runs first.
* **Dropped** by `/clear`, `/new`, a resume, a rewind, a profile switch or *Queue cancel mode* `empty`. Their text and attachments go back to the page, except on a profile switch or when a private conversation ends. `/queue clear` drops only those in the PC's queue.
* **Stop** ends a reply, a compact, a botchat, an advisor, `/comfy imagine`, `/bench` or a `/loop`, and stops speech (after the reply, only this page's voice); before the reply's first word it takes the message back. It never stops a model loading (Esc or Ctrl+C at the PC) or your editor under `/draft`.

#### What the page shows

* **The transcript** as the terminal shows it: your lines, the replies (Markdown), pictures, tool lines, notices, thinking (*Interface › Show thinking*), diffs and folded tool runs; not the panes you open at the PC.
* **Folds** follow *Interface › Edit diff max lines*, *Diff collapse count* and *Tool collapse count*; a tap opens one. The chevrons at the top right open or close every fold, as Ctrl+O does; ⤒ and ⤓ go to the top and bottom.
* It starts afresh when the screen does (`/clear`, a rewind, a resume, a theme change, a profile switch). A dropped connection keeps your place, an open picture and the folds you opened.
* **The conversation's name** sits on the line above the message box, as at the terminal (*Sessions › Show name*); a narrow window shortens it, a tiny one hides it.
* **The model and its reasoning level** (the terminal's disc and the word; a phone shows the disc alone) are under the profile's name. With *WebUI › Commands* on, a tap opens the `/model` or `/reasoning` picker, once a running reply has stopped; not during a Ralph loop, a code audit or a gap review.
* **The working directory** is at the right under the menu, beside the model's name (`~` is your user folder). A narrow window drops its first folders, then all of it.
* **The status row** over the message box shows the PC's spinner and clock while it works.
* **The usage** under the message box is live under *Model › Mid-turn usage*; a phone shows it on a row above the buttons. A tap on it opens the `/usage` figures in a card (typed `/usage` stays refused).
* **🧠** leads the row while a reflection runs; two taps cancel it, as Ctrl+L does.
* **⏭️** shows during a botchat and does what Esc does at the PC: stops the voice, then the bot, then the chat. Over a picture's spinner it skips the picture.
* **👥** shows after a botchat stops, as at the PC; a tap carries it on as Ctrl+Alt+B does, its voices on this page under 🔊.

#### The page's sheet

**🗂️** under the message box opens a sheet with four tabs, on the last one used. **⏳** and **📣** open the Queue and Prompts panels in the same place, all three with *WebUI › Commands* off too. Back, ✕, Esc or the button again (on a circle while its panel is open) closes it.

* **💬 Sessions:** the newest 50, the one on screen marked; the filter searches titles, and from three letters what was said. Two taps on another resume it, as `/sessions <id>` does; it needs *WebUI › Commands* and an idle PC.
* **📄 Files:** what the model made in this conversation with the file tools, newest first; a tap opens it. It lists what `/undo` covers ([not covered](TOOLS.md#undoing-file-changes)), and `/clear` or `/new` empties it.
* **What a file opens as:** PDFs, pictures and text show in the browser; Office files download for Word or Excel; anything else downloads as is.
* **🕘 History:** a tap puts an earlier line on the message line. *Clear all* empties the history, stored and at the PC, as `/clear history` does.
* **💾 Memory:** ⇪ saves the message line as a memory, as `/memory remember` does. A tap on a memory edits it (kept half-typed until you save or cancel) or turns it off or on. A memory for one folder is marked "this folder" or "another folder".
* **⏳ Queue:** the PC's waiting messages and the page's. 📱 marks a page's in the PC's queue. Two taps on ✕ take one back (a page's goes to the draft); *Send now* and *Resume* show when they apply, and both queue modes can be set, the one in force marked.
* A tap on the ⏳ lines over the message box opens the Queue panel too.
* **📣 Prompts:** a tap sends a prompt as if typed; ✎ puts it on the message line; ⇪ saves the message line as a new one.
* A 🗑️ and *Clear all* take two taps. The PC's hint row flashes what the page saved, edited or deleted.

#### Pictures

* **Every picture the chat holds** shows as a thumbnail, even with *Interface › Show thumbnails* `off`. The model's own `camera_capture` and `screen_capture` pictures show nowhere, as at the PC.
* **A tap** opens it full screen: swipe or ‹ › to step; *Open original* opens the file itself. On the newest picture it's live, replaced as new ones arrive.
* **It follows the PC:** moving to a picture at the PC (strip, viewer or thumbnail browser) moves an open full view to it.
* **🎞️** (while *ComfyUI › Picture strip* is on and there are pictures) opens a drawer of the strip, the PC's pick outlined; a tap there moves the PC's strip, viewer and thumbnail browser too.
* **🗑️** (two taps) deletes a picture as the viewer's Del does: to the Recycle bin or Trash under *File › Delete to Recycle bin*, else for good. A pasted or phone picture or a camera watch frame has none; a favorite's is dimmed.
* **☆/★** marks or unmarks a picture with a saved file as a [favorite](COMMANDS.md#picture-favorites); **🏷️** (with categories made at the PC) checks it into them.
* **`/favorites`** opens the Favorites sheet: a tab per category, tiles that open full view, **Attach** (the set as chips for the next message, as many as the page holds), 🎲 one at random, and 🗑️ **clear** (tap twice: unmarks the tab's set; the files stay).
* A picture is served only while the page's transcript holds it: after `/clear` or a rewind its address answers nothing.
* **On a Mac**, where the app makes no thumbnails, the page shows the originals scaled down.

#### Questions

* **On both sides at once** (the first answer wins): a command's approval, `ask_user`, an allow (camera, screen, a database write, an MCP call), a yes/no, the plan's approval, a code audit's done pane and a reflection's skill.
* The page shows a command, a statement or an MCP call's arguments whole, and a reflection's skill or a `command_editor` write as its summary with **Keep** and **Discard**; a reflection's also has **Always allow**.
* **`ask_user`** on the page: **Submit** sends your answers, the rest as skipped; a second tap clears a pick. **Decline** opens a note box; a second tap or Send declines them all. Answers survive a reconnect.
* **The camera's shutter** (*Camera › Shutter* `user`) offers **Take and send**: the PC's camera takes the photo, with no preview.
* **At the PC only:** the plan's Close gaps and a code audit's reviewer page; meanwhile the page says "waiting for an answer at the PC".
* **A bot check:** the allow question, then a card ([A bot check from the page](#a-bot-check-from-the-page)).
* **The Chat badge:** on the other tabs, a dot while a reply runs and a count while a question waits, in the tab's title too (`(n)`). An Android phone also vibrates once on a new question.

#### Voice

With *WebUI › Voice* on, the Chat tab talks both ways. While the tab is on, the PC readies its voice models for the page, even with *TTS output* and *STT input* off.

* **🎤** listens, on a circle as 🔊 is while on, until you stop talking; a second tap sends at once, and Cancel (or Esc on a desktop) drops it. It needs the HTTPS address ([HTTPS through Tailscale Serve](#https-through-tailscale-serve)).
* **What you said** goes where *STT destination* says: sent as a message (never a command), or put in this page's box. A message takes the attached pictures along and waits for one still uploading.
* **🔊** speaks the replies to this page's messages here. It starts off, and each browser and address keeps its own (a home-screen app too).
* **Where a reply speaks:** where its message came from. A PC line speaks at the PC under *TTS output*; a page's line with 🔊 off stays silent.
* **While you talk,** a reply's voice waits until you finish. 🎤 over a reply stops it first.
* **A botchat started or resumed from the page** speaks there, each bot in its own voice. 🎤 mid-chat stops the bot and listens, as push-to-talk does.
* **One listen at a time** across the PC and every page. Only the Chat tab speaks, and the screen stays on while voice runs.

#### The PC sees the phone

* Each change made on the page (a shopping line, a tile, a scene, the video remote, a saved video, a prompt…) flashes on the PC's hint row (📱 Kitchen light: toggle). None of it goes in the PC's transcript unless it changed the PC's own messages or settings, which also leave a dim line.
* **A page's listen** flashes on the hint row too; the PC's push-to-talk is refused until it ends.

### The Shopping tab

* **The list** in the active store's aisle order, as the model reads it; a tap ticks or unticks a line. The count left to get is at the top. With two or more stores, a *Store* picker switches the active one (as `/shopping store <name>`).
* **Adding:** the *Add items* line takes what `/shopping add` does (`2 milk, eggs`), at most 100 at once. 🕘 lists past items, to add again or forget.
* **A line's sheet** (its ›, or a long-press): − and + change the quantity, rename (another line's name merges the two), ⌖ place picks where it is or forgets it, 🗑️ removes.
* **The whole list:** under it, *Tick all* ticks every line (*Untick all* once they are); *Clear ticked* takes the ticked lines off as bought. Removes and clears take two taps.
* **At the PC only:** adding, renaming or removing stores, the layout editor, a store's folder and reindex, and clearing the whole list.
* **The PC follows:** its open `/shopping` pane shows the page's changes within a second.

### The Home tab

**Home** is the house and the PC at a glance, shown only with *WebUI › Home* on (off by default).

* **The tiles:** the home bar's items in its order, names and emoji, live and colored as on the bar (🛒 stays on Shopping).
  * A tap does what a double-click on the chip does; a camera's opens its sheet with a still and ↻.
  * A long-press or › opens the tile's sheet of actions.
* **Rooms:** a box per room (as `/homebar show <room>`), each Hue zone, and *No area* for scenes in no room. The home bar's rooms come first and open; the others are folded.
* **A box:** its lights on (`3 of 5 on`) and its switch (off if any light is on, else on), then *All lights*, a row per device with its switch or first action, and its scenes.
* **Reach:** only the home bar's and the rooms' devices can be read or acted on. Unlocking, opening a garage, gate or door, and disarming ask on the page first.
* **Ask the house:** a line for Home Assistant's Assist (as `/ha say`), its answer under it.
* **Now playing** (while a video is open, in the PC's window or on the Video tab): its title and a remote.
* **The PC:** CPU, RAM, GPU, VRAM, the network's rates, and the model's name (💤 while asleep), server, context window and usage.
* **The log:** each action and camera still viewed is logged with the phone's address; what was asked of the house is not. `/ha` typed in Chat follows *WebUI › Commands*, not this tab's setting.

### The Video tab

**YouTube** plays videos on the phone (or a browser) in the app's own player, so `youtube_control`, `youtube_status`, `/youtube pause` and Home's Now playing reach it.

* **Where plays go:** the model's plays go to the tab while *YouTube › Open links in* is `webui-window`.
* **The fallback:** with *WebUI › Video* off (the default), or the Web UI not serving, `webui-window` plays in the PC's video window. Without a video window (a Mac before macOS 14) there is no tab.
* **With it on**, the tab ignores *YouTube › Open links in*: a video you start there plays there; `youtube_play`, `/youtube` and `open_url` follow the setting.
* **The jump:** a play with no Video tab in view waits for one, and the open pages go there; while you're typing or answering, a *▶ A video is waiting — Watch* banner shows instead. Unopened, it goes after 10 minutes.
* **Which tab plays:** the one shown most recently; a playing tab keeps playing, even hidden. The others offer *Play here*, taking the video over from about 3 seconds back.
* **Sound:** a phone starts a video only after a tap on it. The tab tries with sound, then muted, else asks for the tap.
* **Chapters:** a YouTube video's chapters list under the player, the one playing lit; a tap goes to one.
* **Resume:** leaving the tab, locking the phone or a reload stops the video and keeps its place; coming back offers *Resume "title" at 3:12*.
* **Video files** from the PC play here under *Video › Video player* `webui-window`, tagged *file on the PC*. Only that file is served, to a signed-in page, over Tailscale Funnel too.
* **A file's keys:** Space or K pause and play, ← → go 5 s, M mutes, F full screen; a focused button keeps its own keys.
* **On an iPhone** a file's volume is the phone's buttons: Home hides quieter and louder for it; mute works.
* **Saved videos** (`/youtube list`'s) sit under the player: a tap always plays one here; ⋯ moves, marks (watched or not), rewinds or removes it. Above the player, ☆ saves the playing video, or the playing playlist (▤, resumed at its entry).
* **⛶ Fill window** fills the browser's window with the video under a slim bar (YouTube's own button is still full screen). ✕ Exit, Esc or Back leave (after a tap on the video, Esc is YouTube's).
* **Limits:** on an iPhone *YouTube › While speaking* `duck` does nothing (`pause` works).
* `/youtube` typed in Chat is refused, except bare `/youtube` and `/youtube list`, which point to this tab's saved videos; ask the model to play instead.
* **Trust:** the tab runs YouTube's player script in the Web UI's own page, so while it's open that script can do what the page can, but never read the sign-in cookie.
* The page lets in only YouTube's player script, its frame, and its thumbnails (`i.ytimg.com`).

### Commands from the page

With *WebUI › Commands* on (off by default), the page sends slash commands too. They run at the idle line as if typed at the PC, after anything queued there; under a `/botchat` they wait for its end. Off, every command is refused, naming the setting.

* **A command's questions** ask at the PC and on the page at once; the first answer wins.

| Kind | Commands | On the page |
|---|---|---|
| Run | Your [custom commands](COMMANDS.md#custom-commands), `/update notes`, `/new`, `/clear`, `/splash`, `/compact`, `/compact focus <text>`, `/compact auto <50–99\|off>`, `/plan …` (`/plan ralph` too), `/mark <color>`, `/code audit …`, `/code init [<focus> ...]`, `/vault init` (needs *Obsidian tools*), `/claude`, `/advisor`, `/help <words>`, `/comfy imagine`, `/loop …`, `/botchat …`, `/learn [<note>]`, `/bench …`, `/pdf …`, `/docx …`, `/print <file\|reply>`, `/avatar user\|model <emoji>\|clear`, `/timer …`, `/rename <name>`, `/tangent [<name>]`, `/sessions <id>`, `/sessions title <text>`, `/tts on\|off`, `/stt on\|off`, `/memory <mode>`, `/memory remember <text>`, `/cwd`, `/model <id>`, `/reasoning <level>`, `/ha …` (not `stills` or `camera`), `/docker …`, `/shopping …`, `/prompts list\|save\|remove\|<n>`, `/browser save\|unsave`, `/clear history`, `/undo [<n>]`, `/shell doctor\|check\|env` (not `doctor --try`), `/comfy doctor` (not `--try`), `/monitors use\|back\|undo\|save\|rename\|delete\|profile`, `/delete` (needs *File tools*) | Their lines; the status row shows its spinner while it runs |
| Pick | `/model`, `/reasoning`, `/rewind [<n>]`, `/plan open [--chat]` | A card with the choices, the one in use marked, a filter for a long list |
| List | `/ha states`, `/docker logs`, `/eventlog …`, `/net …`, `/services …`, `/tasks …`, `/ad …`, `/code audit open`, `/print`, `/print printers`, `/camera list`, `/screen list`, `/monitors list`, bare `/monitors use\|profile`, `/tree` (needs *File tools*), `/vault` (needs *Obsidian tools*), `/process`, `/comfy offered` | A card with the lines; Close |
| Never | `/exit`, `/webui`, `/cmd`, `/profile`, `/plan edit`, `/cwd <path>`, `/advisor new`, `/sessions purge\|export` (and their `/usage sessions` twins), `/export`, `/skills`, `/commands`, `/youtube` (bare and `list` point at the tab), `/video`, `/queue clear`, `/sampling`, `/server`, `/usage` (but `/usage sessions` is `/sessions`), `/midi`, `/hf`, `/catalog`, `/downloads`, `/settings export\|import`, `/clear pictures`, the `/shell` forms that change a setting or purge | Refused: they run at the PC only |
| Page | bare `/prompts`, `/sessions` (or `/usage sessions`), `/queue` | Opens that [tab or panel](#the-pages-sheet) (its button opens it too, even with *WebUI › Commands* off) |
| Other | Every form that opens a pane or a window at the PC, and `/update`'s others, since installing happens at the PC (`/settings`, bare `/compact auto`, `/advisor list`, `/code` and `/code <path>`, `/theme`, `/view`, `/prompts list --clear`, `/camera`, `/screen`, `/ha stills`, `/undo purge`…) | Refused, naming the form that works here when there is one |

* **A Ralph loop:** its confirm, checkpoint and by-hand check ask on both sides; the status row shows 🔁 (🔎 for an audit, ⟳ for a `/loop`), and Stop ends the loop.
* **`/loop`** runs as at the PC (a looped `/read` is refused); `/loop end` and `/loop kill` act at once.
* **Pointers:** bare `/shopping` points at the Shopping tab; bare `/youtube` and `/youtube list` at the Video tab's saved videos (or its setting while the tab is off). Bare `/about` points at ☰ › About.
* **`/queue send|mode|cancel`** point at the [Queue panel](#the-pages-sheet).
* **`/ha camera`** points at the Home tab's camera tiles, for the cameras on the home bar (or at its setting while the tab is off).
* **What differs:** `/ha` and `/docker` ask before a change (at the PC they don't), though `/ha` runs a read or a *Home Assistant safe services* call unasked. A bare `/docker` lists the containers.
* `/clear history` asks on both sides at once. `/rewind` puts the text on the page's draft; its pictures, PDFs and pasted blocks come back on the PC's line only.
* **Refused when it runs:** `/model <id>` and `/reasoning`, when connecting would mean looking for a server or an embedded model not installed (those pickers and that download are the PC's); `/tts on` and `/stt on` when their voice models aren't downloaded.
* **Stop** ends `/claude` too, but not a model loading (Esc or Ctrl+C at the PC).
* **An unknown command:** the page offers *Send as a message*, and for `//tools` *Use /tools*.
* **The log:** each command from the page is logged with its name, the address and the verdict, never the rest of the line.

### A bot check from the page

A bot check (a Cloudflare click, a captcha) runs in the PC's Browser window, since its pass is a cookie only that browser can use ([TOOLS.md](TOOLS.md#the-browser-window)). The Chat tab brings it to you:

* **The allow question** (*Web › Browser bot check window* `ask`): Deny, Allow once or Allow for this session, on both sides at once; the first answer wins.
* **The card** offers *Give up*; with *WebUI › Bot check* on, it also shows the window live:
  * **Tap** to click; **touch and hold** to press and hold, let go to release.
  * 🔍 zooms (fit, 2×, 3×); ▲ ▼ scroll the page.
  * The text box types into the field you tapped; ⏎ ⌫ ⇥ send Enter, Backspace and Tab.
* **It ends** when the page gets through, on *Give up* or Esc at either side, on the page's Stop, or after 5 minutes.
* **The PC:** the first input from a page flashes on the hint row (📱) and is logged with the phone's address; what you type is never logged.
* A minimized window is restored, without taking the keyboard, so it draws; a locked PC keeps drawing it, a sleeping one stops. A Mac: [The Browser window on a Mac](MAC.md#the-browser-window-on-a-mac).

### Safety and the network

* **Who may connect,** always with the cookie: under `lan`, a private address (home network, tailnet), Funnel's internet requests refused; under `local`, this computer and what a proxy on it forwards.
* Private here doesn't mean safe (a router's NAT loopback, Docker or Tailscale can present one): the token is the gate.
* **Plain HTTP:** the page itself is plain HTTP; for HTTPS, see [HTTPS through Tailscale Serve](#https-through-tailscale-serve).
* **The firewall:** Windows asks to let the app through the first time it serves the network; allow it on private networks (on one Windows calls Public, the phone can't connect). A Mac asks too.
* **A port that won't open:** another running NeonSidekick serves the Web UI there, another program uses it, or Windows reserves it (`netsh int ipv4 show excludedportrange protocol=tcp` lists the reserved ranges). The notice says which. To run two copies, give one profile another *WebUI › Port*.
* **Too fast:** taps, uploads, a bot check card's input, Ask the house, voice and pasted sign-ins are limited per address; past that the page says to slow down.
* **Voice:** a page's audio goes only to and from a signed-in page, and is never saved.
* **Files:** the video file playing and the files the model made serve only to a signed-in page, over Tailscale Funnel too. Made files come whole and never run as the page.

### The page's look

* **The theme:** with *WebUI › Theme* on (the default), the pages take the profile's theme and follow a `/theme` at once; off, they keep their own look: black, like the app's windows with *Themed external windows* off.
* **Add to Home Screen** installs the page as an app that opens full screen on Chat. One added from Safari keeps its own cookies: paste the sign-in link (or its token) on its sign-in page.
* **Reduced motion:** with the phone's reduce-motion on, the spinner and animations stand still. The controls carry labels for a screen reader.
* **A new version** reloads the page once, its draft kept.
