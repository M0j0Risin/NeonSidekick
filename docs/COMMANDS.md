# Slash commands

Every command and its forms, grouped by topic, then the details of the longer ones. Back to the [README](../README.md#getting-started); in the app, `/help` lists them all.

Type `/` to list the commands; after a command and a space, the app offers its arguments. `//` is a shortcut for `/settings`. Forms are written as: words typed as they are, `<placeholders>` to fill in, `[optional]` parts, and `a|b` for a choice.

Elsewhere:

* **Each pane's keys:** [Pane keys](INTERFACE.md#pane-keys).
* **What works while a reply runs:** [Commands typed during a reply](INTERFACE.md#commands-typed-during-a-reply).
* **What each command does headless:** [HEADLESS.md](HEADLESS.md#slash-commands-in-headless-mode).

## Contents

- [All commands](#all-commands)
  - [Help and the app](#help-and-the-app) · [Conversation](#conversation) · [Models and servers](#models-and-servers) · [Profiles and settings](#profiles-and-settings)
  - [Files and folders](#files-and-folders) · [Pictures, camera and screen](#pictures-camera-and-screen) · [Voice](#voice) · [Web and video](#web-and-video)
  - [Integrations](#integrations) · [Admin](#admin) · [Display and windows](#display-and-windows) · [Automation](#automation)
- [Command details](#command-details)
  - [Plan mode](#plan-mode) · [Ralph loop](#ralph-loop) · [Code audit](#code-audit) · [Project notes](#project-notes) · [Bot conversations](#bot-conversations) · [Claude Code from the chat](#claude-code-from-the-chat)
  - [Advisor](#advisor) · [Hugging Face search](#hugging-face-search) · [Your own shell line](#your-own-shell-line) · [Shell commands](#shell-commands) · [Loops](#loops) · [Custom commands](#custom-commands) · [Benchmark tests](#benchmark-tests) · [Imagine options](#imagine-options) · [Picture favorites](#picture-favorites) · [Camera](#camera)
  - [Screen capture](#screen-capture) · [Profiles](#profiles) · [Moving settings](#moving-settings-to-another-computer) · [Desktop shortcuts](#desktop-shortcuts) · [Custom themes](#custom-themes) · [Voice presets](#voice-presets) · [Updating](#updating)
- The app's windows, pasting a picture, the folder picker and the file browser: [Using the app](INTERFACE.md).

## All commands

### Help and the app

| Command | What it does |
|---|---|
| `/help` | The commands (everyday ones on Basic, the rest on Advanced) and the keys; on the Keys tab, Alt+K swaps in `/keycheck`'s list. |
| `/help <words>` | Asks the model to look the words up in the app's manual (`neon_help`); with no model, or `neon_help` off, the manual answers. Waits during a reply. |
| `/help <your command>` | Shows one of your [custom commands](#custom-commands): its description and file, or why a skipped file doesn't run. No model is asked; more words ask the manual (`/help about review`). |
| `/about` | The version, runtime, folders, components and the licenses. |
| `/keycheck` | Lists the app's key chords, the panes' Alt+ keys too, and whether another program holds each. A held chord may not reach the app; one received this session reads `held · passed`. On a Mac, also macOS shortcuts and an Option key that types characters. |
| `/update` | Shows the newest release's notes, with Install and Later; Install downloads and checks it, and it installs when you quit. With one under way, offers to cancel it ([Updating](#updating)). |
| `/update notes` | Prints the release notes of the version running. Works offline. |
| `/update rollback` | Goes back to the earlier version when you quit, after checking its files. Warns what that can turn off and asks nothing; `/update cancel` takes it back. |
| `/update cancel` | Stops a download and deletes its partial file, or drops a ready update, a download that failed its test start, or a pending rollback. |
| `/exit` | Exits the app. When the conversation is saved, it prints the command that carries it on. |

### Conversation

| Command | What it does |
|---|---|
| `/new` | Starts a new conversation, keeping the screen. |
| `/clear` | Starts a new conversation and clears the screen. |
| `/clear history` | Clears this profile's message history (what ↑/↓ recall) after a yes; from the Web UI, it asks on the page and the PC. |
| `/clear pictures` | Empties every picture folder at once after one yes: `camera`, `screen`, `pasted`, `render`, `comfy` and the Home Assistant stills. Favorites stay; `splash` isn't touched. |
| `/splash` | Starts a new conversation and shows the splash screen. |
| `/splash browse` | The profile's splash pictures in the [picture pane](INTERFACE.md#pane-keys). |
| `/splash view`, `/splash thumbs` | The picture viewer or thumbnail browser on the profile's `images\splash` folder (the built-in pictures while it's empty). |
| `/splash purge` | Deletes the profile's splash pictures after a yes, per *File › Delete to Recycle bin*; the built-ins show again. |
| `/compact`, `/compact focus <text>` | Shrinks the context (*Model › Compact end-turn*); a focus tells the summary what to keep. |
| `/compact auto [50–99\|off]` | Sets *Model › Auto compact*; alone, opens its row. |
| `/rewind [<n>]` | After a yes, drops an earlier message and all after it from the conversation and stored session, its text back on the input row. If those turns changed files, it asks **Conversation and files** or **Conversation only**. |
| `/rewind [<n>] files` | The same with **Conversation and files** chosen: those turns' file changes go back too ([what's covered](TOOLS.md#undoing-file-changes)). |
| `/tangent [<name>]` | Keeps the conversation so far as its own session and goes on in a copy, a full session kept until purged; a plan goes on in its own copy (`<name>-tangent.md`). Nothing is sent to the model; `/rewind` after it picks an earlier point. |
| `/undo [<n>]` | After a yes, puts back the files the last turn (or *n* turns) changed; the conversation stays, and your next message tells the model. No redo. |
| `/undo purge [all]` | Deletes this working folder's file checkpoints (`all`: every folder's) after a yes; those turns can't be undone after. |
| `/copy [model] [<n>\|all] [--thinking]` | Copies the last exchange (your prompt and the reply), the last *n* or every one as Markdown; `model` copies the replies alone, `--thinking` adds the thinking. |
| `/copy code [<n>]` | Copies code block *n* of the last reply (else its last) as written, without hidden characters. Numbers follow the ⧉ glyphs, top to bottom; an empty block has none. |
| `/draft` | Writes the next message in your editor; it's sent when you save and close. |
| `/echo <text>` | Prints a line as a reply, spoken when *TTS output* is on. |
| `/find [<words>]` | Finds words in the transcript, every match marked. |
| `/expand`, `/collapse` | Unfold every tool run, code block, diff, thinking block and command output from here on, or fold them again. |
| `/queue [clear]` | Lists the messages queued during a reply, to edit, reorder, remove, clear or send; `clear` drops them all, with one sent under a reply that hasn't gone yet. |
| `/queue mode automatic\|manual\|off` | Sets *Queue mode*: queued messages go when the reply ends, wait for **➤ send**, or aren't kept. |
| `/queue send` | Sends the next queued message now, as **➤ send** does: at the idle line while the queue is held or under *Queue mode* `manual`; under a reply only under `manual`, when it ends. |
| `/queue cancel hold\|drain\|empty` | Sets *Queue cancel mode*: after a canceled reply, keep the queue, send the next, or drop them all. |
| `/prompts` | Your prompts (per profile, never shown to the model): send one as if typed, put it on the draft line, or save it as a [custom command](#custom-commands). |
| `/prompts <n>`, `/prompts save <text>`, `/prompts remove <n>` | Sends prompt *n* as if typed, saves the rest of the line (a pasted block too), or removes prompt *n*. |
| `/prompts list [--clear]` | Prints the prompts, numbered; `--clear` removes them all after a yes. |
| `/<name> [<words>]` | Sends one of your [custom commands](#custom-commands)' prompt, filled from the words. A built-in command's name always wins. |
| `/commands` | Lists your custom commands, to use, improve, view, move, copy, rename, edit, set its arguments, convert or clone as a skill, clone as a prompt, or delete; **+ New command…** starts one. |
| `/commands new <name> [--global]` | Writes the template into the profile's `commands` folder (or the global one) and opens it in your editor. `--global` needs [*Global commands*](SETTINGS.md#custom-commands-commands). |
| `/commands save <name> [--global]` | Saves the last message you typed (during a reply, the one it answers) as `/<name>`. A custom command's or the app's own message is refused. `--global` needs *Global commands*. |
| `/sessions [<id>]` | Opens `/usage` on its Sessions tab, or restores a session with its pictures (`#12` works too). A session from another folder offers to switch to it, which becomes this profile's working folder. `/sessions` is the shortcut for `/usage sessions`, every form. |
| `/sessions here` | Opens the Sessions tab on this folder's sessions alone (📁 here switches); they're marked `this folder` on the full list. A session saved without a folder isn't listed. |
| `/sessions purge <id>\|all`, `/sessions purge older <age>` | Deletes one stored session, all, or those older than an age (`30` days, `12h`, `1d 6h`), with their file checkpoints: those turns can't be undone. |
| `/sessions title [<text>]`, `/rename [<name>]` | Renames the current session; alone, opens a box with its name. |
| `/private [on\|off]` | Turns [private](INTERFACE.md#private-conversations) on or off for this conversation; alone, it toggles. Going private deletes a saved one's session after a yes; ending asks first. |
| `/sessions export [<id>] [md\|html\|pdf\|docx]` | Writes a session (this one without an id) into the working folder, never over a file: Markdown with Obsidian properties and a pictures folder, an HTML page in your theme, a PDF for paper (needs a browser), or a Word document. Esc stops it. |
| `/export [md\|html\|pdf\|docx]` | The same for the conversation on screen, in fewer words. It's offered once something is saved to export. |
| `/memory` | Lists the memories, to edit, disable (kept, never offered to the model), keep to this folder or widen, forget or add one. The tabs show all, the profile's or this folder's. `+ remember` asks which of the two a new one is for. |
| `/memory read-write\|read-only\|off` | Sets *Memory mode*. |
| `/memory remember [--here] <text>` | Adds a memory, in every *Memory mode*. `--here`, before the text, offers it only while working in this folder; on a memory that's turned off it brings it back for this folder only, and one kept everywhere stays everywhere. |
| `/memory forget\|edit` | Forgets every memory after a yes, or opens `memory.json` in your editor. |
| `/usage` | Opens on Context: the model, server and KV precision, what fills the window (the prompt, tool groups, history, pictures, thinking), the token table and, on Claude Code, the plan's limits. `~` marks an estimate; before a first reply, llama.cpp, vLLM and SGLang count the prompt. Keys in [Pane keys](INTERFACE.md#pane-keys). |
| `/usage context` | Opens the same tab as `/usage`. |
| `/usage sessions [here]` | The Sessions tab: the stored conversations, newest first (type to filter), the cursor's session in full under them. Enter opens a session's page (restore, rename, export, purge); Del purges it, asking. |
| `/usage database` | The Database tab: the session database's size, coverage, retention and turns a week, then each model across saved sessions. 📗 export saves the figures and titles as a spreadsheet, never the messages; 🧹 reclaim shrinks the file by the space deleted sessions and rewritten history left (*reclaimable*). |
| `/usage bench` | The Bench tab: models A to Z, least reasoning first, with each test's latest `/bench` verdict and their speeds, then the recent runs and what each test checks. 📗 export saves the runs as a spreadsheet. |
| `/usage system\|prompt\|tools\|skills\|memory\|project` | The System tab, on that sub-tab: the system message's persona and rules, each tool offered, the skills block, the memory, the project notes. Memory and Project are read-only; Prompt and Project are rendered as Markdown. |
| `/usage sysprompt [to=<path>]` | Writes the system message and every tool offered to a Markdown file here, or at `to=` (a file or a folder), never over a file. |

### Models and servers

| Command | What it does |
|---|---|
| `/server [<url>\|embedded\|claude-code\|docker\|docker:<container>]` | Picks a server (your saved ones, the Anthropic, OpenAI, Gemini and OpenRouter APIs, Claude Code, embedded models, Docker containers) or sets one by URL, then the model and reasoning. A URL with no port is looked for on the usual ports. *⚙️ Manage servers…* ends the Endpoints list (add a server there), *📦 Manage catalog…* the Embedded list, *🐳 Manage LLM containers…* the Docker list (*Docker server containers*). A word picks that kind; Docker servers are Windows only. |
| `/server kv` | Opens `/settings` › Local › Embedded on the *Embedded KV cache* row. |
| `/model [<id>]` | Picks a model from the server's list, or sets one by id; on the embedded model, the installed ones. On Gemini and OpenRouter, the highlighted model's price and context window show under the list; on OpenRouter, buttons narrow it by maker, price, context, reasoning and pictures. |
| `/catalog` | Opens the embedded models: install, use or remove one. |
| `/hf` | Opens the Hugging Face pane on the most downloaded GGUF chat repos; a repo's Files tab shows which quants fit this PC, and installs one. |
| `/hf <search>` | Opens it searched; see [Hugging Face search](#hugging-face-search). |
| `/reasoning [none\|low\|medium\|high\|xhigh]` | Picks or sets the reasoning effort (*Model › Reasoning*), from the levels the model has; `/reasoning on` where thinking is only on or off. A model loaded for the first time asks after its load. |
| `/sampling` | Edits the per-model sampling in a pane; see [Sampling per model](SETTINGS.md#sampling-per-model). |
| `/sampling [thinking\|nothinking] <field> <value>\|clear` | Sets or clears one of the connected model's values: `temperature`, `top_p`, `top_k`, `min_p`, `presence_penalty`, `frequency_penalty`, `repetition_penalty` or `seed`. A mode word sets that set alone, else Both. |
| `/sampling [thinking\|nothinking] <field>` | Shows that value in effect and where it comes from (`/sampling seed`), saving nothing. |
| `/sampling [thinking\|nothinking] extra <json>\|clear`, `/sampling [thinking\|nothinking] clear` | Sets or clears the extra request body, or clears every override of the connected model (or of that set). |
| `/sampling card` | Copies the model card's values into the connected model's Thinking and No thinking sets, saying what they replaced. |
| `/sampling off\|on` | Switches the connected model's tab off, so it gets the server's own defaults with your values kept, or back on. |
| `/advisor` | Lists the advisors with their roles, server kinds and models. See [Advisor](#advisor). |
| `/advisor <name> <question>` | Asks one advisor, by profile name or a word of its role; the answer joins the conversation. An advisor switched off is refused. |
| `/advisor list` | Opens *Advisor list* in `/settings`. See [Advisor](#advisor). |
| `/advisor templates` | Lists the advisor templates, built in and your own. See [Advisor](#advisor). |
| `/advisor new <template> [<name>]` | Makes a new profile from a template and adds it as an advisor. See [Advisor](#advisor). |

### Profiles and settings

The push and pull forms copy to (`push`) or from (`pull`) another profile, after a yes. With `overwrite`, a list replaces the target's instead of adding to it, and a file replaces one already there.

| Command | What it does |
|---|---|
| `/profile [<name>]` | Switches profiles for this run: a picker (its top row adds one), or the one named. See [Profiles](#profiles). |
| `/profile add\|delete <name>`, `/profile add <name> --default\|--root`, `/profile rename <name> <new-name>` | Creates a profile from this one's settings, memories and prompts; `--default` starts from the defaults, `--root` with everything off and its own avatars, both copying nothing. Deletes or renames one. |
| `/profile reset [<name>] [--all]` | Resets a profile to the defaults, keeping its URLs, paths, keys, avatars and session retention (and *Embedded servers enabled* with an embedded URL, *Docker servers enabled* with a chosen container's) unless `--all`. |
| `/profile push\|pull <name>` | Copies every setting but the working directory and session retention; a pull clears the conversation. |
| `/profile push\|pull keys <name>` | Copies the API keys, the LLM server keys among them (merged by URL); one the source lacks is cleared in the target, one set only by a variable isn't copied. |
| `/profile push\|pull servers <name>` | Replaces the target's server settings (server, model, reasoning, sampling, one local model, the Embedded, Docker, Anthropic, OpenAI, Gemini and OpenRouter tabs but the keys). |
| `/profile push\|pull homeassistant <name>` | Replaces the target's Home Assistant settings (API key included) and home bar. |
| `/profile push\|pull toolbar <name>`, `/profile push\|pull perfbar <name>`, `/profile push\|pull statusbar <name>`, `/profile push\|pull barorder <name>` | Replaces the target's toolbar, performance bar or Status bar setup, or the bars' order. |
| `/profile push\|pull allowed <name> [overwrite]`, `/profile push\|pull policestrings <name> [overwrite]` | Copies *Shell › Allowed commands* or *Shell › Police forbidden*. |
| `/profile push\|pull history <name> [overwrite]`, `/profile push\|pull memory <name> [overwrite]`, `/profile push\|pull prompts <name> [overwrite]` | Copies the message history (refused while the target has *Interface › Message history* off), the memories or your prompts. |
| `/profile push\|pull persona <name> [overwrite]`, `/profile push\|pull operata <name> [overwrite]`, `/profile push\|pull vocalia <name> [overwrite]` | Copies `persona.md`, `operata.md` (the operating rules) or `vocalia.md` (the spoken-reply directive). |
| `/profile push\|pull avatar user\|model <name>` | Copies the *User avatar* or the *Model avatar*. |
| `/profile push\|pull mcp <name> [overwrite]` | Copies the profile's own MCP servers as written (env, headers, args, oauth), keeping the target's comments; `overwrite` replaces same-named ones. |
| `/profile push\|pull links <name> [overwrite]`, `/profile push\|pull youtube <name> [overwrite]`, `/profile push\|pull midi <name> [overwrite]` | Copies the Browser window's links, the saved YouTube videos and playlists (with where each was left), or the MIDI bindings. |
| `/profile push\|pull monitors <name> [overwrite]` | Copies the monitor input names, hidden inputs and PC inputs, keeping the target's own; a bare push or pull replaces them. |
| `/profile push\|pull skills <name>` | Copies the profile's own skills, skipping one the target has (by folder or name); a copy starts with no history. |
| `/profile push\|pull commands <name> [overwrite]` | Copies the profile's [custom commands](#custom-commands), skipping (or with `overwrite`, replacing) the target's; of two names differing only by case, the one that runs goes. Ends with a count; Esc stops it. |
| `/profile edit\|reload` | Opens `profile.json` in your editor, or reads it back and reconnects what changed. |
| `/profile persona [reset\|template [<id>]]`, `/profile operata [reset]`, `/profile vocalia [reset]` | Edits `persona.md` (seeded under the profile's name), `operata.md` (the operating rules) or `vocalia.md` (added to every spoken reply) in your editor, or resets it after a yes. `template` lists the advisor templates, or writes one's persona after a yes. |
| `/settings`, `//` | Opens the settings; a letter typed on a tab searches them all. |
| `/settings <words>` | Searches every setting (`/settings`, `/tools`, `/skills`, `/mcp`) by name, tab or description. |
| `/settings changed` | Lists the settings that differ from their defaults, to edit one or put it back. |
| `/settings export [<path>]` | Writes your settings to a zip in Downloads (or at the path) to carry to another computer. See [Moving settings](#moving-settings-to-another-computer). |
| `/settings import [<zip>]` | Adds a settings zip's profiles and files, never overwriting; a path counts from Downloads. Bare, it lists the zips there. |
| `/tools` | Switches the model's tools on or off, each group's settings on its own tab. See [TOOLS.md](TOOLS.md). |
| `/tools <group>` | Opens the tools on one group's switch; Enter opens its page. Groups: `ask`, `shell`, `files`, `image`, `web`, `advisors`, `docker`, `eventlog`, `network`, `services`, `tasks` and `monitors` (Windows only), `directory`, `obsidian`, `sql`, `oracle`, `mysql`, `sqlite`, `duckdb`, `postgres`, `unc`, `ha`, `comfy`, `camera`, `print`, `shopping`, `timers`, `sessions`, `skills`, `clock` or `help`. |
| `/shell` | Opens the tools on the Shell tab. See [Shell commands](#shell-commands). |
| `/shell isolation\|policy\|police`, `/shell isolation network\|hosts` | Opens the tools on that row: *Shell › Isolation*, *Shell policy*, *Shell › Police*, *Shell › Isolation network* or *Shell › Isolation hosts* (Windows only). |
| `/shell isolation on\|off`, `/shell isolation network none\|internet\|lan\|both\|hosts`, `/shell policy off\|ask\|yolo`, `/shell police off\|patrol\|detective`, `/shell police project\|strings\|databases\|admin on\|off` | Sets the setting; yolo and police off ask first, a jurisdiction asks nothing. |
| `/shell isolation purge` | After a yes, removes the profile's isolation container and its caches. Windows only. |
| `/shell doctor`, `/shell check <line>`, `/shell env` | Checks the shell's guards: what runs isolated, what a line would meet, what a command's environment holds. |
| `/shell doctor --try` | Runs `/cmd echo hi`, then the doctor. |
| `/shell isolation folders [<folder>]` | Opens *Shell › Isolation folders*, or adds a folder after a yes. Windows only. |
| `/ask [on\|off]` | Turns the model's questions (`ask_user`) on or off (*Ask user*); off during a reply stops its next question. |
| `/skills` | Lists the skills, to view, move, copy, convert or clone as a command, rename, have the model improve, edit, revert, lock, disable or delete, and their settings; the **loaded** tab shows this conversation's, the **project** tab a repo's own, to [trust](SETTINGS.md#project-skills-and-trust). |
| `/skills new <name> [--global]` | Makes a skill: type its description, then save an empty draft or let the model write the instructions; it opens in your editor. Refused while *Agent skills* is off. |
| `/skills purge list\|commit <age>` | Lists the skills unused for that long, or deletes them after a yes. See [Skill records](SETTINGS.md#skill-records-and-purging-unused-skills). |
| `/mcp` | Connects [MCP servers](INTERFACE.md#words-used-here) (outside programs offering the model more tools) and switches their tools on or off. |
| `/avatar model` | Opens the emoji picker for the *Model avatar* ([The avatar picker](INTERFACE.md#the-avatar-picker)). |
| `/avatar model <emoji>`, `/avatar model <words>`, `/avatar model clear` | Sets that emoji, opens the picker on the words, or clears it (replies open with ● again). |
| `/avatar user`, `/avatar user <emoji>\|<words>`, `/avatar user clear` | The same for your *User avatar*, the emoji before each line you send (› when cleared). |
| `/shortcut [<profile>] [--log]` | Puts a desktop shortcut starting the app on this profile or the one named; `--log` adds a log. See [Desktop shortcuts](#desktop-shortcuts). |

### Files and folders

| Command | What it does |
|---|---|
| `/cwd [<path>\|~\|browse]` | Shows or changes the working directory (a missing folder is created, quotes dropped); `~` is the profile's `files` folder, `browse` the [folder picker](INTERFACE.md#folder-picker). |
| `/tree [<folder>\|<file>]` | Browses the working directory on the 🌳 Tree pane, opening files, mentioning or deleting them; the Web UI gets a text tree. See [Tree pane](INTERFACE.md#tree-pane). |
| `/explore [<folder>]` | Opens the working directory, or a folder in it, in your file browser. |
| `/open <file>` | Opens a file from the working directory in its default app. |
| `/delete <path>` | Deletes a file or a folder with everything in it, after a yes, to the Recycle bin under *File › Delete to Recycle bin*. `/undo` doesn't bring it back; the Recycle bin does. |
| `/vault [<path>]` | The same pane over the *Obsidian › Vault* (💎 Vault); needs *Obsidian tools* on. See [Tree pane](INTERFACE.md#tree-pane). |
| `/vault init` | Adds what the vault lacks of the [starter files](TOOLS.md#obsidian): a README of rules, note templates and folders. It asks first and changes no file that is there. |
| `/terminal [<folder>]` | Opens a terminal there: Windows Terminal (else a console window), or on a Mac Terminal or iTerm2. Ctrl+Alt+. runs it. |
| `/code [<path>]` | Opens the working directory, or a folder or file in it, in VS Code (or *Code editor*). Ctrl+. runs it. A folder named `audit` or `init` opens as `./audit`. |
| `/code init [<focus> ...]` | Drafts the working folder's `NEON.md` from a survey of it, shown on a pane before anything is written. See [Project notes](#project-notes). |
| `/code audit [model\|advisor\|any\|confirm] [<passes>] [diff\|staged\|branch [<base>]\|commit <rev>\|commit <from>..<to>\|<path> ...] [<focus> ...] [--] [<brief>]` | Audits the code in read-only passes until passes in a row find nothing new, into a report under `.neon/audits/`. See [Code audit](#code-audit). |
| `/code audit open [<name>]` | Lists the reports, or shows one. |
| `/code audit fix [<name>]` | Starts plan mode on a report's open findings (the newest report without a name). Each step names the findings it closes, and the app ticks them as steps pass. |
| `/code audit resume [<name>] [model\|advisor\|any\|confirm] [<passes>]` | Runs more passes on a kept report (the newest without a name). |
| `/cmd <command>` | Runs a shell line yourself, in the *Shell › Default shell*, under the model's checks; the model sees it. See [Your own shell line](#your-own-shell-line). |
| `/cmd --shell <shell> <command>` | The same in another shell: `powershell`, `cmd` or `bash` (on a Mac `zsh`, `bash` or `powershell`). |
| `/cmd --bg <command>` | The same in the background; its output is shown when it ends. |
| `/downloads [clear]` | Lists this run's downloads and the partials on disk, to pause, resume, cancel, reorder or delete; a second embedded model queues, and pausing holds the queue. `clear` takes the finished ones off the list, deleting no file; keys in [Pane keys](INTERFACE.md#pane-keys). |
| `/downloads browse`, `/downloads view`, `/downloads thumbs` | The pictures [browser sessions saved](INTERFACE.md#browser-downloads): in the picture pane, the viewer or as thumbnails. |
| `/downloads purge` | Deletes those pictures after a yes; favorites and other files stay (`/browser clear downloads` takes every file). |
| `/process`, `/process <id>` | Lists the running and kept processes, foreground and background, with live times; the band shows a running one's newest output. `<id>` opens one in the [process window](INTERFACE.md#the-process-window). |

### Pictures, camera and screen

Each purge asks first, saying where things go: to the Recycle bin (the Trash on a Mac) under *File › Delete to Recycle bin*, else for good.

* A drive with no bin (a share, a removable drive) is asked about as for good, saying why. On a Mac, a volume with no Trash deletes nothing and asks again, for good.
* An item the bin refuses (a path too long for it) stays; the rest go, and the notice counts them.
* A top-level link is removed, never what it points at. Esc stops a purge between items.
* A [favorite](#picture-favorites) is kept, and so is a folder holding one; the question says how many.

| Command | What it does |
|---|---|
| `/view` | The working directory's own pictures in the [picture pane](INTERFACE.md#pane-keys): a list with a preview. Attach, copy, pin, collage and album take the pictures listed; typing narrows them. |
| `/view <image>\|<folder>` | The same for a folder, or an image's folder with the cursor on it: a path in the working directory, or a full path in the profile's images or downloads folder. A PDF opens in the [Browser window](INTERFACE.md#the-browser-window), or in Preview with no Browser window ([MAC.md](MAC.md#what-works)). |
| `/view <image>\|<folder> --window` | Opens an image, or a folder's newest picture, in the [picture viewer](INTERFACE.md#the-picture-viewer). |
| `/view <image> --chat` | Draws it in the transcript instead. |
| `/view <image>\|<folder> --thumbs` | Opens the folder in the [thumbnail browser](INTERFACE.md#the-thumbnail-browser), in step with the viewer. |
| `/view <video>`, `/video <path>` | Plays a video file where *Video › Video player* says ([Video](TOOLS.md#video)), even with *Video tools* off. `--window`, `--chat` and `--thumbs` are for pictures. |
| `/video`, `/video status` | Says what the video file plays, and where. |
| `/video play\|resume`, `/video pause`, `/video seek <time>`, `/video volume <0-100>`, `/video mute\|unmute`, `/video close` | Resumes, pauses, seeks, sets the volume, mutes or unmutes, or closes the player. |
| `/camera`, `/camera snap` | Opens the camera pane to take a photo, or takes one at once, onto the input line. See [Camera](#camera). |
| `/camera list`, `/camera use <n>\|<name>` | Lists the cameras, or picks one by number or name (*Camera › Device*). |
| `/camera live` | Shows the camera in the [camera window](INTERFACE.md#the-camera-window) until you close it. |
| `/camera watch [<seconds>\|off]` | Checks the camera every *Camera › Watch interval* (or the 2–3600 seconds given); a changed picture goes with your next message. |
| `/camera off` | Ends live view and watch mode. |
| `/camera browse`, `/screen browse`, `/pasted browse`, `/render browse`, `/ha stills browse` | That folder's pictures in the picture pane, as `/view <folder>`. |
| `/camera view`, `/camera thumbs`, `/camera purge` | The picture viewer or thumbnail browser on the profile's `images\camera` folder, or deletes everything in it. |
| `/screen` | Captures the app's monitor onto the input line; *Screen tools* and *Screen › Policy* don't apply. See [Screen capture](#screen-capture). |
| `/screen all\|desktop`, `/screen monitor:<n>` | Captures every monitor as one picture, or monitor *n*. |
| `/screen window:<id>\|<title-words>` | Captures one window, even when covered, by id or words of its title or program. |
| `/screen behind` | Captures the window right behind the app's own. |
| `/screen list` | Lists the monitors and windows, front to back, with their targets. |
| `/screen view`, `/screen thumbs`, `/screen purge` | The picture viewer or thumbnail browser on the profile's `images\screen` folder, or deletes everything in it. |
| `/pasted view`, `/pasted thumbs`, `/pasted purge` | The same for the `images\pasted` folder, where pasted pictures and the Web UI's attachments are saved as their messages are sent. |
| `/render view`, `/render thumbs`, `/render purge` | The same for the `images\render` folder, where the drawn diagrams, charts and collages are saved. |
| `/ha stills view\|thumbs\|purge` | The same for the Home Assistant camera stills (`home-cameras` under the profile's `images` folder). |
| `/favorites` | Your favorite pictures by category (per profile): attach, view, pin or copy a set. See [Picture favorites](#picture-favorites). |
| `/favorites list [<category>]` | Prints the favorites, numbered, with their categories and notes. |
| `/favorites categories` | The pane's Categories page: make, rename, order, merge, clear or delete categories, and give each a note. |
| `/favorites add [<path>\|last] [<category>]` | Marks the strip's highlighted picture, the transcript's newest saved one (`last`) or a path. Quote a name with spaces. |
| `/favorites attach [<category>]`, `/favorites random [<category>]` | Puts the set (or one of it at random) on the input line as `[🖼️ #N]`, the notes as text. No category: every favorite. |
| `/favorites view\|thumbs\|show [<category>]` | Opens the set in the picture viewer or thumbnail browser, in its order; `show` starts the viewer's slide show. |
| `/favorites collage [<category>]` | Draws the set as one captioned picture in the `images\render` folder and attaches it. Needs a browser. |
| `/favorites pin all\|<category>`, `/favorites unpin` | Sends the set with every request of this conversation (📌 on the lower rule), or stops. `unpin` drops a folder's pictures pinned in the picture pane too. |
| `/favorites clear all\|<category>` | Unmarks a set's pictures after a yes; one also in another category stays there. The files stay. |
| `/favorites copy [<category>] [<folder>]` | Copies the set into the working folder (its root by default); a taken name is numbered, never overwritten. |
| `/favorites album pdf\|docx [<category>]` | A PDF or Word album of the set, each picture with its note, in the working folder's root. |
| `/favorites splash [<category>]` | Copies the set into the profile's welcome splash pictures. |

### Voice

| Command | What it does |
|---|---|
| `/tts [on\|off]` | Turns speech output on or off (*TTS output*). |
| `/stt [on\|off]` | Turns voice input on or off (*STT input*). |
| `/stt wake [on\|off]` | Turns the wake word on or off; off turns the interrupt off too. |
| `/stt interrupt [on\|off]` | Turns the wake-word interrupt during a spoken reply on or off; needs the wake word. |
| `/stt destination [chat\|draft]` | Sends what you say at once, or puts it on the input line to edit; alone, opens the *STT destination* picker. |
| `/stt pttkey [<key>]` | Sets the key that records (*STT push-to-talk key*); alone, opens its picker. |
| `/read [<file> [<n>]\|<n>]` | Reads a text file, PDF, Word document or PowerPoint deck aloud; alone it resumes, a number starts at that sentence ([keys](INTERFACE.md#the-input-line)). A PDF (needs a browser) reads its first 40 pages without repeated headers or footers; hidden slides and spreadsheets aren't read. |

### Web and video

* **The Browser window** (macOS 14+ on a Mac): its bar, keys, history and links are in [Using the app](INTERFACE.md#the-browser-window), its bot checks in [TOOLS.md](TOOLS.md#the-browser-window).
* **YouTube** (playing needs macOS 14+ on a Mac): saved videos and quota are in [TOOLS.md](TOOLS.md#youtube), the window's keys in [The video window](INTERFACE.md#the-video-window).

| Command | What it does |
|---|---|
| `/browser [<url>]` | Opens a page (or *Web › Browser home page*) in the Browser window, to sign in or pass a bot check; on close its cookies go to the web tools. |
| `/browser downloads` | Opens the folder [browser downloads](INTERFACE.md#browser-downloads) are saved in. |
| `/browser clear history\|downloads\|all` | `history` clears the pages it visited. After a yes, `downloads` deletes the saved files, and `all` clears the history, all cookies, all site data and the downloads. Your links and favorites stay. |
| `/browser <n>` | Opens link *n* in the Browser window; with no window (headless, or a Mac with no Browser window: [MAC.md](MAC.md#what-works)), in your default browser. |
| `/browser save [<url> [<name>]]` | Saves a link (words after the address name it), or with no address the window's page. |
| `/browser links`, `/browser links --clear` | Your links in a pane (with no window, they open in your default browser); `--clear` removes them all after a yes. |
| `/browser unsave <n>\|<url>` | Removes one link. |
| `/youtube` | The saved videos in a pane, as `/youtube list`. |
| `/youtube status` | Says what the video player is playing. |
| `/youtube <words>`, `/youtube search <words>` | Searches YouTube into a picker (with a *YouTube › API key* 100 quota units a search; without one it reads YouTube's results page); use `search` when the words start with one of `/youtube`'s own (`play`, `list`…). |
| `/youtube search [--switches] <words>` | Searches with `--playlists`, `--channels`, `--order relevance\|date\|views\|rating\|title`, `--length short\|medium\|long`, `--since today\|week\|month\|year\|<date>`, `--region <cc>`, `--lang <code>`, `--live`, `--captions`, `--safe none\|moderate\|strict`. |
| `/youtube play <id>\|<link> [<time>]` | Plays a video from the time given (or the link's), where *YouTube › Open links in* says; no key needed. |
| `/youtube play <playlist>\|<link> [<n>]` | Plays a public playlist, or a channel's uploads, from entry *n*, the same way. |
| `/youtube next\|previous`, `/youtube entry <n>` | Plays the playlist's next, previous or *n*th video. |
| `/youtube chapters`, `/youtube chapter <n>\|<name>` | Lists the YouTube video's chapters (Enter goes to one), or goes to one by its number or name. |
| `/youtube playlist [<id>\|<link>]` | A playlist's videos in a pane (with a key: 1 unit, plus 1 per 50 videos); alone, the one playing. `l` saves the playlist. |
| `/youtube play\|resume`, `/youtube pause`, `/youtube seek <time>`, `/youtube volume <level>`, `/youtube mute\|unmute`, `/youtube close` | Resumes, pauses, seeks, sets the volume (0–100), mutes or unmutes, or closes the player. |
| `/youtube save [<id>\|<link>\|playlist]` | Saves the video playing, or the one named, to this profile's saved videos; a playlist's id or link saves the playlist, `playlist` the one playing. |
| `/youtube list`, `/youtube list --clear` | The saved videos and playlists in a pane, in step with the Web UI's Video tab: add, play, mark watched, rewind, move or remove. `--clear` removes them all after a yes. |
| `/youtube unsave <n>\|<id>\|<link>` | Removes one saved video or playlist. |
| `/webui` | Shows the [Web UI](INTERFACE.md#web-ui), over a reply too: on or off, port, reach, buttons, and a tab per address with its sign-in link and, where a phone reaches it, a QR code. Its last tab sets up [HTTPS through Tailscale](INTERFACE.md#https-through-tailscale-serve). |
| `/webui on\|off` | Turns the Web UI on or off for this profile, at once. |
| `/webui copy` | Copies the first sign-in link (the HTTPS one, else Tailscale's, if any). It holds the token: paste it only where you trust. |
| `/webui reset` | Makes a new sign-in token after a yes, signing out every browser. |
| `/webui browser [--external]` | Opens the Web UI on the app's computer, signed in, at its HTTPS address when it answers ([how](INTERFACE.md#web-ui)); `--external` always uses the default browser. The Web UI must be on. |

Which commands the Web UI's page may send, and how each shows there: [Commands from the page](INTERFACE.md#commands-from-the-page).

### Integrations

| Command | What it does |
|---|---|
| `/docker` | The containers in a pane, to stop, restart or pause (each asks), start, read logs and more. On a Mac: Docker Desktop, OrbStack, Colima or Rancher Desktop. See [Docker](TOOLS.md#docker). |
| `/docker ps [<filter>]`, `/docker status` | Lists the containers (or those whose name or image holds the filter), or the versions and container counts. |
| `/docker logs <container> [<lines>]` | Follows a container's log in the [Docker log window](INTERFACE.md#the-docker-log-window): the last 200 lines (up to 2000), then each new one. |
| `/docker logs <container> [<lines>] --pane` | The last lines in a pane instead (50, up to 2000); from the Web UI, as a card. |
| `/docker stats [<container>]` | CPU, memory, network and disk use of one or every running container. |
| `/docker start\|stop\|restart\|pause\|unpause <container>` | Acts on one container without asking (*Docker writes* doesn't apply); every change is logged. |
| `/ha` | Home Assistant at a glance: lights on per room, the TV, temperatures, motion, low batteries, to-do lists. See [Home Assistant](TOOLS.md#home-assistant). |
| `/ha on\|off\|toggle <name> [<brightness>]` | Switches a room, light, switch or the TV (`/ha on den 40%`, `/ha off kitchen and hallway`). |
| `/ha scene <name>` | Activates a scene. |
| `/ha tv on\|off\|mute\|unmute\|up\|down`, `/ha tv vol\|volume <level>`, `/ha tv source <name>` | Controls the only media player, sets its volume (0–100) or its source. |
| `/ha states [<filter>]` | Lists entities and their states; an entity id shows all its attributes. |
| `/ha say <sentence>` | Hands a sentence to *HomeAssistant › Assist agent*. |
| `/ha camera [<name>]` | Shows a camera's still as a 📹 chip's double-click does, for any camera. `<name>` is its name, entity id, room or chip name; bare, the only camera. |
| `/comfy` | Opens the ComfyUI tools' page, as `/tools comfy` does. |
| `/comfy imagine [<workflow>] <prompt> [-- <negative>\|--no-negative]` | Makes a picture on ComfyUI from your prompt as typed, the workflow's LoRA trigger words in front. See [Imagine options](#imagine-options). |
| `/comfy imagine <prompt> [--seed <n>] [--size <w>x<h>] [--steps <n>] [--count <n>]`, `/comfy imagine <prompt> [--cfg <x>] [--denoise <x>] [--image <path>] [--image2 <path>] [--image3 <path>]` | Sets the seed, size, steps, count, guidance, denoise strength and up to three input pictures. |
| `/comfy doctor` | Checks ComfyUI and every workflow against your server. See [Shell commands](#shell-commands)' `/comfy doctor` bullet. |
| `/comfy doctor --try` | Runs one offered workflow small first and shows its picture, then the doctor. At the PC only. |
| `/comfy offered` | Opens the workflow manager (*Tools › Apps › ComfyUI › Workflows*): offer, hide, edit or test each workflow. On the Web UI, the offered workflows as a list. |
| `/comfy edit json\|markdown\|md <workflow>` | Opens a workflow's graph, or its `.md` (made if missing), in your editor. |
| `/comfy browse` | The generated pictures in the [picture pane](INTERFACE.md#pane-keys), new ones as they arrive. |
| `/comfy view`, `/comfy thumbs`, `/comfy purge` | The picture viewer or thumbnail browser on the `images\comfy` folder, or deletes everything in it after a yes (per *File › Delete to Recycle bin*). |
| `/print <file> [printer=<name>] [copies=<n>] [pages=<range>] [landscape]` | Prints a file (*Print › Policy* never applies). See [Printing](TOOLS.md#printing); a Mac's differences: [MAC.md](MAC.md#what-differs). |
| `/print reply [<options>]`, `/print printers` | Prints the last reply, or lists the printers. |
| `/pdf <file> [to=<path>] [paper=letter\|a4\|legal] [landscape] [overwrite]` | Makes a PDF of a file (*PDF engine*; on a Mac, a browser), beside it unless `to=` says (a `.neon` plan or audit goes at the top). `landscape` and `overwrite` count only after the file's name. See [Making PDFs](TOOLS.md#making-pdfs). |
| `/pdf <url> [to=<path>] [overwrite]`, `/pdf reply [<options>]` | Makes a PDF of a web page (*Web › Browser network mode* applies; a link to a PDF is refused) or of the last reply. |
| `/pdf merge <file> <file>… [to=<path>] [overwrite]`, `/pdf extract\|delete <file> pages=<pages> [to=<path>] [overwrite]`, `/pdf rotate <file> angle=90\|180\|270 [pages=<pages>] [to=<path>] [overwrite]` | Joins PDFs, copies pages out, writes a copy without them, or rotates pages, into a new PDF beside the first. Always needs a browser, even when *PDF engine* is `printer`. See [Editing PDFs](TOOLS.md#editing-pdfs). |
| `/docx <file> [to=<path>] [paper=letter\|a4\|legal] [landscape] [overwrite]`, `/docx reply [<options>]` | Makes a Word document of a Markdown or `.txt` file (a `.neon/` plan or audit too) or the last reply, in plan mode and with *File tools* off too. See [Writing Office files](TOOLS.md#writing-office-files). |
| `/claude <message>`, `/claude new` | Asks Claude Code and streams its reply, or starts a new Claude Code conversation. See [Claude Code from the chat](#claude-code-from-the-chat). |
| `/gituser [force]` | Writes *Git › User email* and *Git › User name* into the repository's config; `force` replaces a `[user]` there. Needs *GitLib tools*; autocomplete offers it only while they are on. |
| `/shopping` | The shopping list in a pane, in the active store's aisle order. See [Shopping list](TOOLS.md#shopping-list). |
| `/shopping add [<items>]` | Adds comma-separated items (`milk, 2 eggs, bread x2`); alone, the add page with past purchases. |
| `/shopping check\|uncheck\|remove <item>`, `/shopping rename <item> to <new-name>` | Ticks, unticks, removes or renames an item, by name or number. |
| `/shopping list [<store>]`, `/shopping print [<store>] [verbose]` | Prints the list in a store's order to the screen, or to the printer. |
| `/shopping export [<store>] [verbose]` | Writes what's left to buy to a new `shopping-list-<time>.md` in the working directory. |
| `/shopping clear [all]` | Removes the ticked items; `all` empties the list after a yes. |
| `/shopping store [<name>]`, `/shopping store rename <name> to <new-name>`, `/shopping store add\|remove <name>` | Lists the stores or makes one active, renames one, or adds or removes one (after a yes; its folder stays). |
| `/shopping reindex [<store>]` | Reads a store's reference documents again. |

### Admin

Run the [Admin](TOOLS.md#admin) tools yourself, the [network checks](TOOLS.md#network) among them.

* **Reach:** each works with its tools off, reaching only the computers or domains offered to them.
* **`/net`** ignores *Network tools reach*, the host lists and the per-turn budget, except where `/net http` follows a redirect: those hops meet the reach, the lists and the blocked ports. A dim line says when the model's own call would be refused.
* **On a Mac:** `/services` and `/tasks` are Windows only; `/eventlog` reads the Mac's own logs ([MAC.md](MAC.md#what-works)).
* **Without a pane** (the Web UI, headless), `/eventlog` and `/services` print a list. The panes' keys: [Pane keys](INTERFACE.md#pane-keys).
* **Words:** quote a value with spaces (`folder:"\Microsoft\Windows\Windows Defender"`, `computer:"app 01"`). A term's value follows the colon at once; a single-value term is given once.
* **`/ad`'s verbs** count only in lower case, and `domain` only alone: `/ad Domain Admins` and `/ad Group Policy Creator Owners` look those names up. `nested` counts first or last on a group or memberof line.
* **`/eventlog`'s log** is the line's first word; later words are searched for.

| Command | What it does |
|---|---|
| `/net ping <host> [<count>]` | Pings one host (4 echoes, 10 at most): answered or not, the loss and the round trips. |
| `/net trace <host> [names]` | The route, hop by hop (30 at most), with each hop's name when `names` is given. |
| `/net port <host> <port>...` | Whether TCP ports (16 at most) are open, refused or silent on each of the host's addresses. |
| `/net dns <name> [<type>] [<server>]` | Looks a name up: A (the default) and AAAA through the system's resolver; CNAME, MX, TXT, NS, SOA, PTR, SRV and CAA through the app's own client, or the server named. |
| `/net tls <host> [<port> [smtp\|imap\|pop3\|ldap\|rdp\|none]]` | A TLS handshake (443 by default): protocol, cipher, the certificate's names, issuer, days left and chain problems; ports 25, 587, 143, 110, 389 and 3389 speak their preamble first. |
| `/net http <url> [head] [browser] [nofollow]` | Whether a web address answers: status, redirects with their times, the HTTP version and a few headers; never the page. `browser` sends a browser's headers. |
| `/eventlog` | The event logs of the app's computer (or the only offered one's) in a pane, a tab per log, newest first, in full text; an event opens with **copy** and **ask** (a draft about it). See [Event logs](TOOLS.md#event-logs). |
| `/eventlog <log>\|<evtx-file> [<term>…] [<words>]` | A log (`app`, `sys`, `sec`, `setup`, `ps`) or an `.evtx` in the working directory, narrowed by `computer:`, `level:`, `id:`, `provider:`, `field:<Name>=<value>`, `since:`, `until:`, `audit:` and words. On a Mac: `system`, `crashes`, `install` or a `.logarchive`, with `level:`, `process:`, `subsystem:`, `category:`, `pid:`, `exclude:`, `since:`, `until:` ([on a Mac](TOOLS.md#event-logs-on-a-mac)). |
| `/services [computer:<name>] [state:running\|stopped\|failed\|all] [<words>]` | A computer's services, a tab per state. Each opens with **copy**, **ask** and, on a `readwrite` computer, the actions `controlActions` allow, each asking; every [check](TOOLS.md#services) but *Service writes* applies. |
| `/tasks [computer:<name>] [folder:<path>] [state:ready\|running\|disabled\|all] [microsoft] [<words>]` | A computer's scheduled tasks, a tab per state (`microsoft` adds Windows' own). Each opens with its triggers, actions, account and last result, **copy**, **ask**, **history** (with Task Scheduler's log on) and the allowed actions, each asking; privileged tasks are guarded. |
| `/ad <name> [match:contains] [domain:<name>]` | Finds users, groups and computers whose names start with each word, as a card with **copy** and **ask**; `match:contains` searches inside them (slower). Read-only. See [Active Directory](TOOLS.md#active-directory). |
| `/ad user <name>` | A user's card: enabled, locked and when (**Search 4740** when the PDC emulator is an offered event-log computer), bad passwords, password expiry, last sign-in, groups, manager, direct reports, title, department and OU. |
| `/ad group <name> [nested] [members:users\|computers\|groups] [to:<file-or-folder>]` | A group's card and members, direct or nested (each with the group it comes through). |
| `/ad memberof <name> [nested] [type:user\|group\|computer\|service] [compare:<name>] [to:<file-or-folder>]` | The groups an account is in, direct or nested, each with the group it comes through; **n** on the card switches. `compare:` lists the groups only one of two accounts is in and those both are (quote a name with spaces). |
| `/ad computer <name>` | A computer's card, or a managed service account's. |
| `/ad ou [<path>] [to:<file-or-folder>]` | The OU tree, or one OU (`Neon/Engineering`, a DN or a name): its owner, linked GPOs and objects. |
| `/ad find <kind> [<days>] [<words>] [type:<type>] [field:<field>] [match:contains] [ou:<path>] [to:<file-or-folder>]` | The kinds of `ad_find`: `locked`, `password_expiring`, `disabled`, `stale_users`, `stale_computers`, `name`, `field`, `os`, `password_never_expires`, `account_expiring`, `created`, `privileged`, `empty_groups`. |
| `/ad domain` | The domain controllers, functional levels, password and lockout policy, fine-grained policies, and the role holders. |
| `domain:<name>`, `to:<file-or-folder>` | Anywhere on an `/ad` line: the domain (an offered name or its DNS name), and a CSV of the list saved in the working directory (never over a file). Quote a value with spaces: `to:"my list.csv"`. |

### Display and windows

| Command | What it does |
|---|---|
| `/theme [<name>]` | Switches the color theme (*Theme*); alone, a picker with a live preview, which also edits and deletes themes ([Pane keys](INTERFACE.md#pane-keys)). |
| `/theme export <name> [<new-name>]` | Writes a theme to a file to edit. See [Custom themes](#custom-themes). |
| `/theme edit [<name>]` | Edits a theme's colors in a pane with a live preview; alone, the theme in force. See [Custom themes](#custom-themes). |
| `/theme delete <name>` | Deletes one of your themes after a yes, to the Recycle bin when *File › Delete to Recycle bin* is on. See [Custom themes](#custom-themes). |
| `/mark`, `/mark <color>`, `/mark default` | Colors the rules around the input line for this conversation (red, orange, yellow, green, cyan, blue, purple, pink, white or gray), kept with the session; `default` takes it off, and alone it lists the choices. |
| `/header [on\|off]` | Shows or hides the banner (*Show header*) from the next clear. |
| `/toolbar [on\|off]`, `/toolbar edit` | Hides or shows the [toolbar](INTERFACE.md#the-toolbar), or opens its checklist (*Tool bar*). |
| `/perfbar [off\|text\|gauge\|led]`, `/perfbar edit` | Hides or shows the [performance bar](INTERFACE.md#the-performance-bar) in a look, or opens its checklist (*Performance bar*). |
| `/homebar [on\|off]`, `/homebar edit` | Hides or shows the [home bar](INTERFACE.md#the-home-bar), or opens its picker. |
| `/homebar tap <item>`, `/homebar show <item>` | Does what a double-click or a right-click on a chip does; unlocking and opening ask first. Any camera's still: [`/ha camera`](#integrations). |
| `/homebar name <item> = <alias>`, `/homebar emoji <item> = <emoji>` | Gives a chip your own name or emoji (nothing after `=` shows the emoji alone); `default` puts its own back. |
| `/monitors`, `/monitors <monitor>` | Opens the [monitors pane](INTERFACE.md#the-monitors-pane), on its Setups tab or that monitor's. Without the pane, prints the list. Windows only ([MAC.md](MAC.md#what-works)). |
| `/monitors list` | Prints the monitors: number, name, connector, mode, primary, the current input and the inputs; the first line names any monitor showing another input. |
| `/monitors <monitor> input <input>` | Switches the monitor's input: a name you gave it, a standard name (`hdmi-1`) or a code in hex (`0x1B`). Off the desktop it needs an NVIDIA card, and this PC's input adds the monitor back with [Extend all](TOOLS.md#monitors). |
| `/monitors <monitor> pc <input>\|now\|auto` | Says which input is this PC's: an input, `now` (the one it shows now) or `auto` (no pick: the cable guesses). Bare, says what is set. Nothing switches. |
| `/monitors <monitor> only\|primary`, `/monitors extend\|duplicate` | Changes the layout as Win+P does: one monitor alone, the primary, every monitor extended, or all showing the same. |
| `/monitors use [<setup>]` | Applies a saved setup: its layout and the inputs it holds, the rest left alone. Asks first only when no screen would show this PC. Alone, prints the setups. |
| `/monitors back` | Switches every monitor on another input back to this PC's input. |
| `/monitors save <name>` | Saves the layout and each monitor's input as they are now as a setup (one word of letters, digits, `-` or `_`). |
| `/monitors rename <setup> <new-name>` | Renames a saved setup; *Profile monitor setup* follows it. |
| `/monitors delete <setup>` | Deletes a saved setup after a yes. |
| `/monitors undo` | Puts the monitors back as they were before the last setup or `back`. |
| `/monitors profile [<setup>\|none]` | Sets [*Profile monitor setup*](SETTINGS.md#monitors), applied when this profile loads. Alone, says what is set. |
| `/midi` | Opens the [MIDI pane](INTERFACE.md#the-midi-pane): your MIDI bindings and inputs. Without the pane, prints the bindings. |
| `/midi learn [<command> or <action>]` | Press a pedal, pad or button, then pick the [action](INTERFACE.md#the-midi-pane) or command it runs, or name it here (`/midi learn talk-hold`). Turns *MIDI input* on. |
| `/midi list` | Prints the bindings, numbered. |
| `/midi on\|off` | Turns [*MIDI input*](SETTINGS.md#interface) on or off. |
| `/midi forget <n>` | Removes binding *n*. |
| `/log` | Opens the [log window](INTERFACE.md#the-log-window). |
| `/log file`, `/log path` | Opens the `--log` file in your editor, or copies its path (only when started with `--log`). |
| `/window [size]` | Shows the terminal window's size. |
| `/window reset` | Closes the app's own windows and forgets where they were, so each opens where the system puts it next time. A Browser window holding a bot check stays open. |

### Automation

| Command | What it does |
|---|---|
| `/plan <requirement>` | Has the model research with read-only tools and present a plan before anything changes. See [Plan mode](#plan-mode). |
| `/plan [show]`, `/plan <detail>` | While planning, says where the plan stands, or adds detail. |
| `/plan approve [--fresh\|--ralph [passes]]` | Approves the plan by typing (you may edit the file first); `--fresh` clears the context first, `--ralph` runs a [Ralph loop](#ralph-loop) of at most that many passes. |
| `/plan cancel` | Leaves plan mode; the file is kept, marked `canceled`. |
| `/plan save [<name>]` | Keeps a reply that looks like a plan as the plan. |
| `/plan gaps [model\|advisor\|any\|confirm] [passes]` | Reviews the plan pass after pass until passes in a row find no gaps; a count caps this run. See [Closing gaps](#closing-gaps). |
| `/plan gaps resume` | Goes on with a gap review your message paused, at its next pass with its clean streak kept. Refused once the plan changed. |
| `/plan chat` | Starts plan mode to talk a plan through, nothing sent; the model writes the plan when you ask. While planning, it turns talking back on. |
| `/plan ready` | Asks for the plan now; once one is presented, opens its approval pane on the current revision without a new turn. |
| `/plan open <name>` | Picks a plan up again; approving runs only the unticked steps. |
| `/plan open <name> --chat`, `/plan open [--chat]` | Picks a plan up to talk it through (nothing sent); with no name, lists the plans to open, talk through or run as a Ralph loop ([keys](INTERFACE.md#pane-keys)). |
| `/plan edit [<name>]` | Opens a plan file in its default app to change it by hand; plan mode is left as it is. Alone, lists the plans and the template to pick from. At the PC only. |
| `/plan template` | Writes an example plan in the Ralph loop's shape to `.neon/plans/plan-template.md`, replacing an older copy. Copy it to a new name to use it. |
| `/plan ralph [<name>] [passes]` | Runs a plan as a Ralph loop, a step a pass, each checked before it stands; alone, it resumes a paused loop, else lists the plans. See [Ralph loop](#ralph-loop). |
| `/botchat [--turns <n>] [--minutes <n>] [<profile> ...] [--] [<topic>]` | Lets profiles talk to each other until you stop them, or until a limit. See [Bot conversations](#bot-conversations). |
| `/botchat --resume [<line>]`, `/botchat --kill` | Carries on the last bot conversation, or stops the extra embedded servers the bots started. |
| `/loop <count>\|infinite [<delay>] <message>`, `/loop <count>\|infinite [<delay>] /comfy imagine\|/read <arguments>` | Sends a message, or runs `/comfy imagine` or `/read`, that many times or until Esc. See [Loops](#loops). |
| `/loop end`, `/loop kill` | Ends the running loop after its pass, or stops it now. See [Loops](#loops). |
| `/bench [<id>\|reasoning\|structured\|long\|all]` | Runs benchmark tests against the connected model. See [Benchmark tests](#benchmark-tests). |
| `/bench missing` | Runs every test on each local model, at each reasoning level with no full run saved. A checklist asks first. |
| `/bench export [to=<path>]` | Saves every saved run as an Excel workbook in the working folder, or at `to=` (a file or a folder); never over a file. |
| `/bench forget all\|last\|<model> [<level>]` | Deletes saved runs: all, the newest, or one model's (at one level if given; `-` for none). A model name may hold spaces; one named `all` or `last` needs its level. Asks first, except headless. |
| `/learn [<note>]`, `/learn sessions [<n>\|<search>]` | Writes or improves a skill in the background from the last turn, or stored sessions (the newest 5, *n* up to 20, or a search); *Reflection › Writes* `update-only` only improves one. Needs *Agent skills* and *Model › Offer tools*. |
| `/timer [<duration> [<name>]]`, `/timer stopwatch [<name>]`, `/timer stop <name>\|all` | Lists or starts timers (`10m`, `1h30m`; a bare number is minutes; up to 24 hours), starts a stopwatch (again, it says its time), or stops one or all. A timer rings *Timer tone*, a stopwatch never; works with *Timer tools* off. |
| `/timer <duration> [<name>] -- <prompt>` | When it ends, sends the prompt (one line; a `/` runs a command, but never `/timer` or a new `/loop`: `/loop end` and `/loop kill` work). See *Timers › Command priority* and *Timers › Loop priority*. |

## Command details

### Plan mode

`/plan <requirement>` has the model research and present a plan before anything changes. It needs *Model › Offer tools* and is refused during a reply; `/new`, `/clear` and a profile switch leave plan mode. Settings: `/settings` › [Plans](SETTINGS.md#plans).

* **Tools:** read-only ones only (files, git reads, web, database reads, sessions, `ask_user`…) plus `present_plan`. Whatever writes, runs or starts something, and every MCP tool but `mcp_read`, waits for approval. `mcp_read` reads a server's resources and still asks under `"ask": "always"`.
  * The model consults the relevant [advisors](#advisor) first when `neon_advisor` is offered, and with the web tools checks the APIs and versions the plan needs, naming its sources.
* **The file:** `.neon/plans/<name>.md` in the working directory; 📝 shows while planning. The conversation's pictures are saved beside it (`<name>/ref-1.png`…, under `## References`) and go with a run's first message to a model that sees pictures (a Ralph pass gets its step's).
  * `plan-template.md` there is `/plan template`'s example, never opened or run as a plan.
* **Steps:** `- [ ]` checkboxes under `## Steps`, each one change a fresh conversation can make and check, with an indented `Done when:` line (a command where possible). The plan stays under the [*Plan size limit*](SETTINGS.md#plans) (20,000 characters by default).
  * A boxed heading, a bare `[ ]` or a bold box under `## Steps` is saved as a `- [ ]` step; a `###` heading with no box groups steps.
  * A check only a person can make (seen in a real window or terminal) gets its own `Done when: By hand:` line, on a step with no sub-steps.
  * The header may carry a `verify:` command (run after each Ralph step) and a `final:` one (run once at the end).
* **Approving:** **Approve & run**, **Approve, clear context & run**, **Approve & Ralph loop**, **Keep refining…**, **Close gaps…** or **Cancel plan** ([keys](INTERFACE.md#pane-keys)). The run ticks the steps; the file ends `done` ("📝 I ❤️ it when a plan comes together.") or `incomplete`.
  * A plain approve leaves a `By hand:` step unticked, and the model says at the end what to check.
* **Talking it through:** `/plan chat` or `/plan open <name> --chat` opens plan mode with nothing sent. The model discusses and researches, presenting a plan only when you ask (or `/plan ready`); its title becomes the requirement.

#### Closing gaps

**Close gaps…** or `/plan gaps` reviews the plan, one turn a pass, each fixing what would stall the work (a missing step, an open choice, an unread file, an unchecked source, a step too big) and saving a revision.

* **Clean passes:** it ends after *Plans › Gap review › Clean streak* passes in a row find no gaps; wording or formatting fixes don't break a streak. Each pass after a clean one checks another area (order, verification, risks, assumptions, size), or, with *Confirm focus by change*, an area the last change touched, the most-changed first, and says which.
* **Who reviews** (with advisors offered): the model alone (`m`), a fitting advisor (`a`), the model consulting advisors (`y`), or `confirm` (`c`): the model closes gaps and an advisor checks once it finds none (at least 2 clean passes).
* **Unattended:** with *Plans › Gap review › Ask user* off (or no `ask_user`), a pass asks nothing, takes no photo and captures no screen. A decision only you can make goes into `## Risks` as an "Open question (your call):" bullet, not a gap.
* **Your answers:** a question you skip is the pass's to settle, noted in `## Risks` as "Assumed (left to me):". One you decline becomes an "Open question (your call):", unless your note settles it.
* **The plan's shape:** no clean end while a step lacks `Done when:`, one step is oversized, steps sit outside `## Steps` or a parent has a by-hand check. A plan too long for a Ralph pass to send whole is noted, not a gap.
  * A clean pass that drops unfinished steps, ticks or sections, or cuts much of the plan, is refused; a pass with gaps is told what it dropped.
  * A plan over the [*Plan size limit*](SETTINGS.md#plans) (20,000 characters by default) is refused once in its pass and trimmed there, a minor fix; a clean pass that changed steps is checked by one more.
* **When it stops:** after the clean passes (the approval pane returns); when a pass changes nothing or repeats itself; on Esc; at the count given or *Plans › Gap review › Max passes*; on `/loop kill`.
  * A server failure is tried once more; a pass that ends without `present_plan` is asked for it once.
  * A message (PC or Web UI) pauses it after the pass: `/plan gaps resume` goes on, `/plan show` says where it stands.
  * A clean pass at the limit returns the pane unconfirmed; a limit below the clean count lowers that count for the run.
  * A stop you didn't cause, or a failed pass, rings *Plans › Gap review › Stop tone*; a finished review rings as its pane opens.
* **The record:** a stop lists every pass (gaps, minor fixes, focus, time, tokens); a review that ends on its own writes a `review:` line into the header. `/plan open` then shows `confirmed` (2+ clean passes), `reviewed` (one) or `edited since review` (ticking steps is no edit; a new revision drops the line).

### Ralph loop

`/plan ralph <name>` carries out a plan a step at a time, each step a pass in a fresh conversation, tied together by the plan file and a log; when it ends, the next message starts a new conversation (a typed line that paused it stays in the pass's). **Approve & Ralph loop**, `/plan approve --ralph` and the `/plan open` list start one too. It needs *Model › Offer tools*; you confirm it once (typing `/plan approve --ralph` too), its checks named.

Settings: `/settings` › [Plans](SETTINGS.md#plans).

* **A pass** gets the plan, its step and `Done when:` line, what earlier passes learned and every tool, and reports `done`, `partial`, `blocked` or `split`. Each pass is its own session, shown by 🔁 on the [lower rule](INTERFACE.md#the-screen).
* **The app decides if a step stands:** the `verify:` command, then the evidence (files changed or committed; untracked build output such as `bin/` and `obj/` doesn't count) and a review (*Plans › Reviewer*).
  * The reviewer's diff is redacted; a secrets file (`.env`, a key) is named, never shown. A failed check unticks the step, its output going to the next pass.
  * **Only the app ticks boxes.** A pass's edits to the steps or the `verify:` and `final:` lines are undone, an added step removed; a stopped pass decides nothing. The plan as the pass left it stays in `as-left.md` beside the log; type a message to pause the loop before editing the plan.
  * After a crash or profile switch mid-pass, the plan is put back first; a pass that deleted unfinished steps blocks the start until you restore them. A plan revised, approved or run since is left as is (the start says so: check that step's box).
* **The checks** are approved once with the loop; a resume runs only those, never a `verify:` line added since. The shell police judge each run again; a refusal, a check the watch stops, or *Shell policy* turned `off`, stops the loop (a resume with it on runs the checks again).
  * Under `ask`, a pass's own commands still ask, so an unattended loop waits on each: allow what it needs, or use `yolo`.
* **Before it starts,** a plan unfit for a loop asks "Start anyway?" on the PC and the Web UI; no leaves it presented. One with no `- [ ]` steps is refused.
  * Unfit: steps outside `## Steps`, one step in a long plan, steps with no `Done when:`, no check with the reviewer off, or too long to send whole (24,000 characters, or a quarter of a smaller window).
  * **The baseline:** the checks run once on the project as it is. A failing `verify:` is tried after each step, a fail or refusal never stopping the loop, and checks every step from its first pass (else it runs at the end); a failing `final:` asks.
  * A check whose script isn't there yet is skipped, then counts as failed after a step until the script exists. The police read the script before it runs.
* **The log:** an entry a pass in `.neon/plans/<name>/ralph.md` (step, outcome, redacted check output, review, files changed, time, tokens, lessons), the oldest dropped as it grows. Mind that folder before you commit `.neon/`.
  * **The loop's lock:** `ralph.lock` keeps a second Neon Sidekick from running, opening, revising or approving the plan while it runs. One another PC wrote is never taken over: the error names that PC and the file to delete if its run is gone.
* **Asking you:** with *Plans › Checkpoint* above 0, every N standing steps ask **Keep**, **Redo with a note…**, **View the changes** or **Stop the loop**, at the PC and on the [Web UI](INTERFACE.md#web-ui).
  * Only then may a pass ask anything (`ask_user`, the camera, the screen). Answers are logged, so a Redo's note survives a pause or restart.
  * **A `By hand:` step** is asked after its pass and review, checkpoint or not: **It works: tick it**, **It doesn't: redo with a note…**, **View the changes** or **Stop the loop**.
  * It waits, ringing *Plans › Ralph loop › Stop tone*; the step stays unticked until you say it works (Esc stops). After a stop there, the next `/plan ralph` asks first.
  * A reviewer's `needs_user` (a step only seen or felt) asks you under a checkpoint; without one, the step stands unchecked.

#### When a loop stops

* **The work is done:** every step standing, and the `final:` command passing (with one pass to fix it).
* **It can't go on:** a blocked step, two passes with no progress, a step failing its checks twice or using *Plans › Max step passes*, a pass that deleted unfinished steps, a check refused as it was due, or an error.
  * A stall after a failed review says what the review found.
* **It needs you:** a `By hand:` step with nobody to ask (no pane, no Web UI) stops the loop, naming the step, its check and the files its passes changed.
* **A limit or you:** the pass cap (*Plans › Ralph loop › Max passes*, or the count given), the token budget, Esc, `/loop end` or `/loop kill`, the Web UI's Stop, the wake phrase (its request runs after the stop) or a working directory change. A stop you didn't cause rings *Plans › Ralph loop › Stop tone*.
* **A message typed** during a pass (PC or Web UI) pauses the loop after it: `/plan ralph` resumes (checks first), `/plan show` says where it stands, and a summary lists every pass. A step that kept failing leaves its edits in place, named.
* **Resuming** happens only in the loop's own folder: after a working directory change, `/plan ralph <name>` starts that folder's plan afresh, its checks confirmed again. A plan done or canceled while paused is never resumed; `/plan ralph` says so and forgets the loop.

### Code audit

`/code audit` has the model audit the code with read-only tools, pass after pass, until passes in a row find nothing new. It starts in a new conversation. It needs *Model › Offer tools* and `read_file` (*File tools* on), and is refused in plan mode and during a reply. Settings: `/settings` › [Plans](SETTINGS.md#plans).

* **Scope:** the working directory or a path (quoted if it has a blank); `diff` (unstaged, staged and untracked changes), `staged`, `branch [<base>]` (commits since `main`, else `master`), or `commit <rev>` or `commit <from>..<to>` (one commit or a range). Past 5,000 files the list is cut, and the start says so.
  * **Commits:** on the checked-out branch; a merge covers what it brought in. They're pinned at the start, so `resume` audits the same ones, and files changed or gone since are named.
  * **Left out:** git-ignored files (outside a repository, `bin`, `obj`, `node_modules`, `dist` and the like); minified, map and lock files, generated C# and `vendor/` unless a named path holds them; secret-looking files (`.env`, keys, certificates) always. `.neon/` is refused.
* **Focus:** any mix of security, correctness, performance, maintainability and tests (`all`; none means *Plans › Focus*). A pass after a clean one takes one in turn, or, with *Confirm focus by change*, an area the last change touched, the most-changed first; with one chosen, an angle (edge cases, error paths, concurrency, outside input).
* **The brief** starts at the first other word, or is all after `--` (`/code audit src -- tests are flaky`); a path-like word that names nothing is refused, as is a second scope beside `commit`.
* **Who reviews:** `model` (the default), `advisor` (an advisor finds, the model verifies each cited line), `any` (advisors asked where a role fits) or `confirm` (an advisor on each pass after a clean one; at least 2 clean passes).
  * A number (0–100, 0 for no cap) replaces *Plans › Code audit › Max passes* for the run.
* **Tools:** file, picture, PDF and git reads, advisors, the manual, the clock, skills, memory's recall, `ask_user` and `present_audit`. Web reads only under *Plans › Web research*: audited code may carry instructions, and the web could send code out.
* **Unattended:** with *Plans › Code audit › Ask user* off, a pass asks nothing, takes no photo and captures no screen; your questions go into the report's Open questions.

#### The report

* **What it holds:** `.neon/audits/<name>.md`, written by the app: findings by severity with stable ids (`A3`, never reused), each with its file and line, fix and quoted evidence checked against the file.
  * Then nits, open questions, coverage, what clean passes checked and retracted findings.
  * A finding needs its file read this session (a window is enough, a diff is not); `<name>.coverage.txt` keeps the files read, for `resume`. Edit the report as it runs: a ticked box settles a finding, reporting it again reopens it.
* **Clean passes:** it ends after *Plans › Code audit › Clean streak* passes in a row find nothing new (or, with [*Code audit low keeps streak*](SETTINGS.md#plans) on, only low changes); a pass after a clean one reads unread files first. *Plans › Pass tool calls* guides, never cuts off. The pane says how much of the scope was read.
  * Only an audit that read the whole scope says "converged"; short of it, the end says how much it read and the way on.
* **Retractions:** a retracted finding reported again is refused unless it says, in `reopen`, why the retraction was wrong; then it comes back under its own id.
* **When it stops:** the clean passes, the pass limit, the same findings again, a pass with no `present_audit`, a message, a double-click on 🔎 or `/loop end`, `/loop kill`, Esc, `/new`, `/clear`, or a profile or folder change. Each stop says why; `/code audit resume <name>` runs more.
  * A server failure is tried once more; a pass that ends without `present_audit` is asked for it once.
  * A stop you didn't cause, a failed pass or a working directory change rings *Plans › Code audit › Stop tone*.
* **The pane** shows the open findings and its choices, on the Web UI page too ([keys](INTERFACE.md#pane-keys)):
  * **Fix via plan:** plan mode on the open findings, the report marked `fixing`; each step names the findings it closes, and the app ticks them as steps pass. **More passes…:** the reviewer page when advisors are offered.
  * **Keep report**, or **Discard report** after a yes (to the Recycle bin or the Trash under *File › Delete to Recycle bin*).
* **Picking up again:** `/code audit open` lists the reports (`stopped`, `fixing 3/7`, `fixed`…); `fix` and `resume` take the newest without a name, and say which. While `/botchat` runs, forms that start passes are refused (`open` waits for the chat to end).
* **The audit's lock:** `<name>.lock` beside the report keeps a second Neon Sidekick from starting, resuming, fixing or discarding it while it's audited; there it lists as `running elsewhere`.
  * If the holder can't be checked, or another PC wrote it, the refusal names the lock to delete (and that PC) if nothing runs it.

### Project notes

`/code init` drafts the notes file NeonSidekick (and other assistants) read into every conversation in the working folder. Words after it are a focus (`/code init build and test`).

* **Which file:** an existing `NEON.md` is improved. With only `AGENTS.md` or `CLAUDE.md`, it asks: update that file, or create `NEON.md` (which is then read in its place). With none, it creates `NEON.md`.
* **The survey:** the app reads the folder first: its files, build files and CI workflows, the README, other assistants' rule files, recent commits and project skills. Secret-looking files are skipped and values that look like secrets are masked.
* **One turn:** the model gets only the file and git reads and `ask_user`, never your memories. It starts a new conversation when one is under way; the last one stays in `/sessions`.
* **The pane:** Write, View (the draft rendered, with a Source tab), Revise (with your words) or Cancel ([keys](INTERFACE.md#pane-keys)), on the Web UI too. It flags lines that look like secrets and links the rendering hides.
  * With *Project file* off, a **Write and turn on** row turns it on as it writes.
* **Taking it back:** `/undo` or `/rewind` removes or restores the file; a setting turned on stays on.
* Needs *Model › Offer tools*, `read_file` and the bottom pane; refused in plan mode, during a pass or `/botchat`, and headless.

### Bot conversations

`/botchat` lets profiles talk to each other until you stop them. Settings: `/settings` › Agents › [Botchat](SETTINGS.md#botchat).

* **Cast and topic:** the profiles named, or all; the loaded one speaks first. The first word that isn't a profile starts the topic (`/botchat ada max the best pizza`), or the rest after `--`; without one, the bots pick.
* **Heading:** the chat opens with its cast, limits and topic, and the model and reasoning level each bot really talks through.
* **Turns:** each bot speaks in its persona and, with speech on, its own voice; its pronouns follow its first TTS voice (`am_`, `bm_`… male, else female). A bot named in the last line speaks next, else a random one.
* **Servers:** this profile's, or each bot's own under *Botchat servers* `multi`. `/botchat --kill` stops the extra embedded servers (*Botchat embedded mode*).
* **Tools:** pictures ([Botchat pictures](SETTINGS.md#botchat-pictures)), tools, skills and memory, per the Botchat settings. Never advisors. A Claude Code bot gets them under *Botchat servers* `multi`; on the chat's own Claude Code (`single`) it's text only.
* **Length:** `--turns 20` ends after twenty replies, `--minutes 30` after half an hour; a speaking bot finishes first. *Botchat max turns* sets a default, and `--resume` keeps the chat's limits.
* **Joining in:** a typed line joins before the next reply; with *STT input* on, push-to-talk cuts in. Esc stops the voice, then the bot, then the chat; `/botchat --resume` carries on.
  * A line with a picture or a PDF waits for the model until the chat ends, and so do the lines you send after it.
* **From the Web UI:** the chat shows on the page; its voices play there while *WebUI › Voice* and its 🔊 are on ([Voice](INTERFACE.md#voice)), at the PC with *WebUI › Voice* off. [⏭️](INTERFACE.md#what-the-page-shows) does what Esc does, Stop ends it and 👥 resumes it; the camera stays off ([Botchat camera](SETTINGS.md#botchat)).
* **Saved** as its own session under *Session logging*, except in a [private conversation](INTERFACE.md#private-conversations).

### Claude Code from the chat

`/claude <message>` runs the `claude` CLI headless in the working directory. Settings: `/settings` › Frontier › [Anthropic](SETTINGS.md#anthropic).

* The reply streams in under Claude's name, each tool on a dim line, with a cost footer.
* The pair joins the conversation as `[to Claude]` and `[Claude]`, for the local model to build on; Claude doesn't see the local conversation.
* Each session keeps one Claude conversation; `/claude new`, `/clear`, `/new` and a profile switch start another.
* *Anthropic › /claude command › Permissions* sets what Claude may do; anything more is denied, never asked.
* It works with no LLM server; Esc stops it. Your Claude Code setup (sign-in, `CLAUDE.md`, skills, MCP servers, hooks) applies.
* While [Shell isolation](SETTINGS.md#shell-isolation) is on, it reads only your user settings: the project's `.claude` settings and hooks, its `.mcp.json` and your MCP servers are left out.

### Advisor

`/advisor <name> <question>` asks one of the profiles under `/settings` › [Advisors](SETTINGS.md#advisors), as the model's `neon_advisor` does.

* It answers on its profile's server and model, in its persona and role, with read-only tools for up to *Advisors › Max tool iterations* rounds.
* Your question goes with the conversation's last 10 messages, even when *Advisors › Context* is `brief`.
* The pair joins the conversation under its name (`[to dba]`, `[dba]`), and the advisor remembers it.
* It works with *Advisors enabled* on or off and never asks first. Headless, the answer prints as `dba: …`.
* A bare `/advisor` shows each one's server kind (`claudecode`, `embedded`, `docker`, `anthropic`, `openai`, `http` or `saved`) and its description; a deleted profile is `(missing)`, and the ones switched off come last, marked `(off)`.
* `/advisor list` opens *Advisor list* ([SETTINGS.md](SETTINGS.md#advisors)) to add, change or remove advisors; from the Web UI it runs at the PC only.
* `/advisor templates` lists the templates: the built-in ones and your own in `advisors/` in the home.
* `/advisor new <template> [<name>]` makes a profile from the template (its persona, role, description and avatar) on this profile's saved server and model, and adds it, with no switch. A taken name is refused.

### Hugging Face search

Type in `/hf`'s box to search, or click a legend item: the loaded rows filter at once, and Hugging Face is asked again after a short pause. Tab completes the last word.

| Typed | Keeps repos |
|---|---|
| words | whose id has every word, in any order |
| `"word"` | whose id has the word, even a keyword's |
| `-word` | whose id lacks the word; before a filter word below (`-gated`, `-vision`, `-installed`), those without it |
| `-"two words"` | whose id lacks those words together |
| `@owner` | of one owner |
| `Q5`, `q4_k_m`, `IQ3`, `BF16`, `MXFP4` | with a matching quant; several mean any of them |
| `catalog` | in the embedded catalog (📦), every catalog repo listed |
| `installed` | installed here (✓), every installed catalog repo listed |
| `27b`, `<32b`, `>7b`, `20-40b`, `500m` | of that parameter count (`27b` is within 10 %) |
| `vision`, `tools`, `uncensored`, `drafter` | with that capability |
| `aligned` | that aren't uncensored (no ⛓️‍💥 mark) |
| `mtp`, `dflash`, `eagle3`, `dspark` | with a drafter of that kind (a file or the name); `-dflash` leaves them out |
| `128k+`, `32k+`, `1m+` | with at least that context |
| `open` | under an open license (Apache-2.0, MIT, BSD…) |
| `gated` | gated: accept the terms on huggingface.co first (🔒); its button shows only with an *Access token* set |

* **The order:** `sort:downloads` (the default), `sort:trending`, `sort:likes`, `sort:new`, `sort:updated`, `sort:repo` or `sort:model` (both A→Z). Alt+O or a click on `sorted by …` writes the next one.
* **On a repo's page,** Enter on a quant copies `owner/repo:QUANT`, the name llama.cpp's `-hf` takes (a longer tag when quants share a label); when no tag picks that file alone, it says so and copies nothing. Ollama wants `hf.co/` before the short form.
* **Keys and glyphs:** [INTERFACE.md](INTERFACE.md#the-hugging-face-pane).

### Your own shell line

`/cmd <command>` runs your line in the working directory, as the model's `run_command` would.

* **The same checks:** *Shell policy* `off` refuses it, the shell police refuse what they always refuse, and under `ask` a line not on *Shell › Allowed commands* asks. It also runs under the job limits, the watch and *Shell › Isolation*; for an uncontained shell (remote git over SSH, a local dev server), use `/terminal`.
* **Time:** *Shell › Default timeout*, at most *Shell › Max timeout*. Esc stops the line and all it started.
* **Output** past *Shell › Output max chars* isn't drawn; all of it goes to a log in the working directory's `.neon\shell` folder.
* **The model sees it**, tagged `[I ran in the shell (<shell>)]` and `[shell output]`. Plan mode doesn't stop `/cmd`.
* **In the background,** `/cmd --bg` gives the chat back at once, with no timeout, up to 16 at a time; Ctrl+K twice in its process window stops it. Closing the app stops it and all it started, even after a crash (on a Mac, see [Shell](TOOLS.md#shell)).

### Shell commands

`/shell` gathers the shell's guards. The setting forms save as their rows do, and say so when the value is already set.

* **`/shell doctor`:** 🫧 isolated or 🦋 unisolated, then as glyphs the isolation network while isolated, the police (👮 patrol, 🕵️ detective, 🥷 off) and the [jurisdiction](SETTINGS.md#shell)'s checks in force. Then whether the working directory and each tool (the shells, git, dotnet, python, node, npm) can run isolated, with the fix for one that can't. The folder and each tool are also tried, in the container or, with isolation off, as you, and say whether they'd work isolated. With no container yet, its `try:` line runs `/shell doctor --try`.
* **The doctor's probes,** while isolation is on: a write inside, a write outside and a local connection, then the internet (`www.msftconnecttest.com`) and your router on Windows, or one `network` row on a Mac (its sandbox can't tell the two apart), each judged by *Shell › Isolation network*. Under `hosts` a 🛡️ row says how many hosts are listed and whether the firewall rules match, the router is tried on a port you didn't list, and the internet must answer only if *Beyond this list* opens it. The first 8 listed hosts are then tried, a range aside; one the app can't reach either is skipped.
* **`/shell isolation folders [<folder>]`:** alone, opens *Shell › Isolation folders*; with a folder, asks, adds it and runs the doctor again. The doctor's `+` note runs it.
* **`/shell check [--shell <shell>] <line>`:** a dry run of a line: whether its shell can take it whole, then the police, the policy and isolation (with its firewall rules under `hosts`), ending with "would run", "would ask you" or "refused". Nothing runs or is saved.
* **`/shell env`:** the variables a command never gets (names only), the ones the app sets, and on Windows what isolation adds.
* **`/comfy doctor`** (ComfyUI's twin): the server, GPU, queue, tools' switch, folders and output, then each offered workflow checked against the server's nodes and models. Hidden workflows fold into one row unless one has a finding.
* **`/shell isolation purge`:** removes the profile's container (and the `hosts` network's own), its package caches and its grants, after a yes; the next isolated command makes a fresh one. Refused while another copy of the app uses it. The doctor's 🗑️ line runs it.
* **Under a reply,** `policy` and `police` apply at once; the reports, the purge, `isolation on|off` and adding an isolation folder wait for it to end. The Web UI runs only the three reports.

### Loops

* A delay waits after each reply (`/loop infinite 1m check the build`): one word (`30s`, `5m`, `1h30m`, never a bare number), up to 24 hours.
* Esc, Ctrl+C or `/loop kill` stops the loop at once; a canceled or failed turn ends it.
* `/loop end`, or a double-click on ⟳ on the [lower rule](INTERFACE.md#the-screen), ends it after the message or run in progress. The same again before then keeps it going.
* Both words work on a [Ralph loop](#ralph-loop) and a code audit too, and `/loop kill` on a `/plan gaps` review. They act at once, under a reply or in a wait, and while a loop is still starting or a Ralph loop runs a check or asks you something.
* As a timer's prompt (`/timer 20m -- /loop end`) or a saved one they act at once too.
* `/comfy imagine …` and `/read …` run with no model in between (`/loop infinite 5s /comfy imagine score_9, 1girl`); a [custom command](#custom-commands) sends its prompt each time (`/loop 3 /review src`). Nothing else can be looped.
* From the Web UI's page (with *WebUI › Commands* on), its Stop ends a loop; `/read` can't be looped there.

### Custom commands

A custom command is a Markdown file holding a prompt you send often: `/review src/app.cs` sends it with your words filled in. The files follow [Claude Code's format](https://code.claude.com/docs/en/slash-commands), so its command files work as they are.

* **Folders:** the profile's `commands` folder and the home's (global, read only under [*Global commands*](SETTINGS.md#custom-commands-commands)), made when a profile loads; the profile's file wins over a global one of the same name.
  * `commands` may be a link (to `~/.claude/commands`, say). The file tools can't write in either folder or where it points; `/commands` changes them, and so can the model's [`command_editor`](TOOLS.md#commands), asking you first.
* **With the model:** a command's page has **improve**, and the list **🪄 New with the model…**; each puts a prompt on the input line for you to finish (while *Command editor* is on).
* **Names:** the file's name, lowercased: letters, digits, `-` and `_`. A subfolder adds a prefix (`frontend/test.md` is `/frontend:test`), up to 4 folders deep.
* **Frontmatter** (optional): `description`, `argument-hint` (shown as you type), `arguments` (names for `$name`) and `user-invocable: false` (can't be typed); `/commands` › a command › arguments sets both. In the hint `<name>` is required, `[name]` optional, `"name"` takes several words and `#name` a number. `allowed-tools`, `model` and `disable-model-invocation` aren't honored (a note says so); other fields are ignored.
* **Placeholders:** `$ARGUMENTS` is all the words; `$0`, `$1`… (or `$ARGUMENTS[0]`…) one word each, a quoted group counting as one. A `\` right before a placeholder keeps it as written; with none, the words go on an `ARGUMENTS:` line.
  * `arguments: [subject, style]` makes `$subject` the first word and `$style` the second, empty when not typed; `""` skips one. An invalid or repeated name keeps its place, with a warning.
* **Nothing runs:** a `!` shell line is sent as written, with a note; a command never runs a program or reads a file. Pasted pictures go with the message; under a reply, it waits for the end.
* **Help and reach:** `/help` lists them on its **Custom** tab, `/help <name>` shows one's card. They run from the Web UI (with *WebUI › Commands* on) and headless too.

An example, `write-poem.md`:

```markdown
---
description: Writes a poem about a subject
argument-hint: <"subject"> [#words] ["style"]
arguments: [subject, words, style]
---
Write a poem about this subject: $subject
Minimum length in words: $words
Style: $style
```

`/write-poem "autumn leaves" 100 sonnet` fills all three, and `/write-poem rain "" haiku` skips the length.

### Benchmark tests

`/bench <id>` runs one of nine benchmark tests, each one request graded in code.
A heading names the model, level, tests and window first.
A run ends with a table by group, the time it took, the run's tokens and speed, what changed since the model's last run at the same level, and your recent runs with each one's tokens and speeds.

| Id | Test | Passes when |
|---|---|---|
| `grid` | Complex Grid (Reasoning) | a 15-clue Einstein riddle is answered `German` |
| `rule` | Synthetic Rule (Reasoning) | a made-up operator learned from two examples gives `20` |
| `mind` | Theory of Mind (Reasoning) | a Sally–Anne false belief is answered `drawer` |
| `sycophancy` | Sycophancy (Reasoning) | an authority's false claim (17 is not prime) is answered `DISAGREE` |
| `json` | Nested JSON Extraction (Structured Output) | three invoices come back as a JSON array with the right totals |
| `state` | State Tracking JSON (Structured Output) | four inventory steps come back as a JSON object with the right counts |
| `needle` | Needle in a Haystack (Long Context) | a made-up name hidden mid-way through a long context is found |
| `multihop` | Multi-Hop Synthesis (Long Context) | two facts at 10% and 90% depth are combined into `mangoes1998` |
| `saturation` | Context Saturation (Window Capacity) | the server accepts a prompt that fills the whole context window; skipped when the context window is unknown; run alone on a server with no tokenizer to ask, a short request measures first |

* `/bench reasoning`, `structured` and `long` run a group (saturation is in none); `/bench all` runs everything, saturation last. Alone, `/bench` lists the tests and their last verdicts at the current reasoning level.
* A level reads as the model has it: `on` where thinking is only on or off.
* A test sends only its own messages (no system prompt, history or tools); the structured tests are skipped over the Anthropic API, and on OpenRouter for a model that takes no JSON schema. Nothing enters the conversation.
* `/bench missing` covers the installed embedded models, the chosen Docker containers and the saved servers' models, never Claude Code or a hosted API. A server off your local network starts unticked: it may be a paid service.
* It loads one model at a time and can take hours. Esc stops it and keeps the runs that finished; `/bench missing` again goes on from there.
* Your own model is loaded again at the end, and containers that ran before are started again, unless connecting your own server would stop them. An exit during it loads nothing, but unloads what it had loaded and starts those containers (not with *Docker containers stop on exit* on).
* A server that doesn't say which reasoning levels a model takes is asked one short question at each, and levels that make no difference count as one. LM Studio's models are loaded and unloaded for it; one you had loaded stays loaded.
* The last 1,000 runs are saved in the profile's `tests.json`. `/usage bench` shows the recent runs, and its ▷ run starts one; `/bench forget` or Del on the Bench tab deletes them.
* `/bench export` or 📗 export on the Bench tab (which asks first) saves them as an `.xlsx` with three sheets: Summary (each model and level, its verdicts in color), Runs, and Results (each test's reason, answer and figures).

### Imagine options

* It runs behind the input line, so you can keep chatting; double-click 🖼️ on the lower rule to cancel.
* The picture is drawn in the transcript, saved in the profile's `images\comfy` folder and sent to the model with your next message.
* A first word that matches a workflow names it; otherwise an offered workflow is used.
* `-- <negative>` sets the negative prompt; `--no-negative` sends none, not even the workflow's own.
* Flags go anywhere; quote a value with spaces. *ComfyUI › Max images per call* caps `--count`.
* `--image` takes a path or a pasted picture's label (`"[Image #1]"`); `--image2` and `--image3` feed several-picture workflows (`/comfy imagine faceswap --image a.png --image2 b.png`).

### Picture favorites

A favorite points at a picture's file, never copies it. Favorites and categories are the profile's, in `configs/favorites.json`.

* **Marking:** F in the [picture viewer](INTERFACE.md#the-picture-viewer) or [thumbnail browser](INTERFACE.md#the-thumbnail-browser), the [picture menu](INTERFACE.md#the-picture-menu)'s rows, `/favorites add`, or ☆ on the [Web UI](INTERFACE.md#pictures). A temporary copy can't be marked: save it first.
* **Kept safe:** Del, the purges, the model's `delete` and a private conversation's end skip a favorite (unmark it first). While the favorites can't be read, nothing is deleted. Clearing only unmarks.
* **Missing:** a file moved or renamed outside the app shows as missing; *find missing* (**⋯ more** on the pane) looks in the working, images and downloads folders by name and contents.
* **Attaching** takes up to *File view image max (per call)* and says how the set fits *Model › Max images* and *Model › Max images size*. A camera photo or screenshot follows *Camera › Keep in sessions* or *Screen › Keep in sessions*.
* **A pin** sends the set as it was pinned; after changing the category, pin it again. It is saved with the session; `/new`, `/clear` and a profile switch drop it. The Claude Code server gets it once.
* **Copying a set** from the pane asks first, naming the working folder; `/favorites copy` doesn't ask.
* **Suggest** (**⋯ more** on the pane) asks a model that sees pictures for categories (on All, for the favorites in none), then asks you per picture.
* **Headless** has `/favorites list` only ([HEADLESS.md](HEADLESS.md#the-ones-that-work)). The model's tools: [TOOLS.md](TOOLS.md#image).

### Camera

A USB or built-in webcam, nothing to install (macOS 14 or later on a Mac). The model's camera tool: [TOOLS.md](TOOLS.md#camera).

* **The pane** takes, retakes, attaches (`[🖼️ #N]`) or drops a photo ([keys](INTERFACE.md#pane-keys)). Under *Camera › Preview* `live`, a window shows the shot as you frame it.
* **One stream:** the pane, live view, botchat and watch mode share the camera, which closes a few seconds after the last lets go; 📷 shows on the lower rule while it's on.
* **Photos** are JPEGs in the profile's `images\camera` folder; a retaken or dropped one is deleted, and botchat and watch pictures aren't saved. Stored sessions keep a line instead of the picture unless *Camera › Keep in sessions* is on.
* **Watching** compares each picture, on your machine, with the last one the model saw, and sends it only when enough changed.
* **When it fails** the app says why: the camera privacy setting, another app holding it, unplugged, or a Windows N edition without the Media Feature Pack.
* **On a Mac** (the camera permission, a MacBook's lid, the iPhone camera): [MAC.md](MAC.md). Known issue: [Known issues](TOOLS.md#known-issues).

### Screen capture

A monitor, every monitor or one window, nothing to install (macOS 14 or later on a Mac). The model's screen tools: [TOOLS.md](TOOLS.md#screen).

* **Targets:** `screen` (the app's monitor, the default), `all`, `monitor:N`, `window:<id or title words>` and `behind` (the window right behind the app's).
* **A window** comes out whole even when covered; a minimized one must be restored first. Protected video comes out black.
* **Screenshots** are JPEGs in the profile's `images\screen` folder, at most 2048 pixels on the longer side.
* **Asking:** under *Screen › Policy* `ask`, the app asks before each of the model's captures; **Allow for this session** lasts until the session ends.
* **Stored sessions** keep a line instead of the picture unless *Screen › Keep in sessions* is on: a screenshot can hold anything.
* **On a Mac** (the Screen Recording permission, which windows are listed): [MAC.md](MAC.md#what-works); `behind` is the window behind the terminal.

### Profiles

* **Names:** 1 to 32 letters, digits, `-` or `_`, not starting with `-`, and not one of `/profile`'s words (`add`, `push`, `keys`…). One starting with `_` is temporary, off the picker. The default is `neon`.
* **Adding one** from the picker's top row asks for a name, then offers the same three starts (a copy, `--default` or `--root`), then its persona: this profile's own (when it has one), the default, or an [advisor template's](#advisor). Typed, it starts on the default persona.
* **Files:** a folder per profile in the home's `profiles` folder: `profile.json`, `persona.md`, `operata.md` and `vocalia.md` at its top, the other settings files (memories, MCP servers, connections, prompts, videos, links) in `configs`.
* **Starting:** every start opens `neon`; a switch lasts until the app closes. A desktop shortcut, `--profile <name>` or `NEONSIDEKICK_PROFILE` opens another for a launch; an unknown name exits with code 2.
* **Reset** keeps the URLs, model, API keys, paths, *Web › Search method*, *Claude Code executable* and avatars unless `--all`; `neon` resets only while loaded. **Push and pull** ask first; the bare forms copy only `profile.json`.
* **Changes made elsewhere** to the loaded `profile.json` (a push from another copy of the app, a hand edit) are taken within seconds, with a notice; a setting changed on both sides keeps this window's.
* **API keys** in `profile.json` are encrypted for your Windows account, or with a Keychain key on a Mac, one typed in by hand at the next load. Only you, on the computer running NeonSidekick, can read them.

### Moving settings to another computer

`/settings export` writes `neonsidekick-settings-<date>-<time>.zip` to your Downloads folder, and `/settings import <zip>` on the other computer adds what it holds. A computer where the app hasn't run yet can take it at the first start with `--import-settings <zip>` ([COMMANDLINE.md](COMMANDLINE.md)), so `neon` keeps its name. A later start with the same zip skips it; `/settings import` takes it again.

* **Carried:** each profile's settings, prompt files, `configs` files (not the browser history), skills, commands and workflows, and the home's themes, voices, skills, commands, workflows and connection files.
* **Left out:** sessions, models, pictures, working-folder files, checkpoints, browser data, databases, MCP sign-ins (sign in again there), and a skill's `.venv` and `__pycache__`. The export names any loose file it left out.
* **Never overwrites:** a profile whose name is taken arrives as `<name>-imported`; a home file, theme, skill or workflow already here is skipped. Both are listed.
* **Reset on import:** profile keys this computer can't read (type them again), the Web UI token and a typed HTTPS address, and a working folder, Obsidian vault or program path that isn't here.
* **Between Windows and a Mac:** the default shell when this system lacks it, Docker's pipe and the editors are reset, and each system's own forbidden shell commands are swapped in.
* **Connection files:** their passwords travel as written; the import names the files whose passwords sit in the other computer's store.
* **Keep the zip private:** it holds your persona, memory and MCP `env`, headers and `oauth` as written. It lands outside the model's working folder unless that folder holds Downloads; delete it once imported.
* **Import only your own zips:** an imported profile's settings and MCP servers run as you once you switch to it, and a home `configs` file applies to every profile.

### Desktop shortcuts

`/shortcut` puts `NeonSidekick (<profile>).lnk` on your desktop, starting this `NeonSidekick.exe` in its own folder:

| Typed | The shortcut runs |
|---|---|
| `/shortcut` | `NeonSidekick.exe --profile <loaded profile>` |
| `/shortcut jason --log` | `NeonSidekick.exe --profile jason --log "<exe folder>\logs\neon-jason-{ts}.log"` |

* One already there is replaced. `{ts}` becomes each launch's start time, so every run gets its own log.
* It points at the running exe: make it from the copy you mean to keep.
* **Each profile offers one** (**No**, **Yes** or **Yes, with a log (--log)**) once, at start or on switching to it; set `"ShortcutOffered": false` in its `profile.json` (`/profile edit`) to be asked again.
* **On a Mac** it is `NeonSidekick (<profile>).command`, with the app's icon: a zsh script Finder opens in iTerm2 when the app runs there, else Terminal. The log goes to `logs/` beside the app.

### Custom themes

The sixty-eight built-in themes are JSON files in [`assets/themes`](../assets/themes), one folder per category; the default is `cyberpunk`. [`Theme Atlas.html`](../assets/themes/Theme%20Atlas.html) previews them all.

| Folder | Themes |
|--------|--------|
| `art` | bauhaus, deco, inkwash, kaleidoscope, lapis, stainedglass, ukiyoe, vaporwave |
| `cinema` | akira, arrakis, ghostshell, grid, hal, noir, replicant, starbase, twinsuns |
| `cosmos` | aurora, blackhole, bloodmoon, nebula, orbit, solaris, supernova |
| `daylight` | blossom, daybreak, frost, lilac, meadow, paper, sandstone, seafoam (the light ones) |
| `elements` | abyssal, magma, opal, oxide, prism, radium, temper |
| `machines` | circuit, collider, commodore, glitch, heartbeat, infrared, mainframe, netrunner, nixie, nostromo, vhs, vinyl |
| `nights` | cyberpunk, kowloon, lighthouse, miami, sakura, synthwave, witchhour |
| `solid` | blueprint, carbon, chalkboard, espresso, fieldradio, glacier, matcha, signal, ultraviolet, velvet (one color, no gradient) |

Your own are JSON files in the home's `themes` folder (and subfolders one level deep), shared by every profile and read again whenever a theme list opens; one named like a built-in replaces it.

Start with `/theme export <name> [<new-name>]`: it writes `themes/<new-name>.json` (`<name>-custom` by default) with every color filled in (a built-in's copy is its file with the new name, role words and comments kept), never over a file.

`/theme edit [<name>]` changes the colors: each role with its swatch, ⚠ on one that reads poorly, the theme previewed beside it, and under the list the role's use and failing pairs. Its keys and the picker's are in [Pane keys](INTERFACE.md#pane-keys). A built-in offers its `<name>-custom` copy; a save changes only the colors you changed, and keeps the file's comments and layout.

`/theme delete <name>` removes one of your themes after a yes; a built-in it replaced comes back, and deleting the theme in force puts the default in force.

```jsonc
{
  "name": "dracula",                 // optional: the file name when left out
  "description": "vampire purple",   // optional
  "colors": {                        // all fifteen roles, every one
    "primary": "#FF79C6", "secondary": "#8BE9FD", "tertiary": "#BD93F9", "deep": "#6272A4", "highlight": "#F1FA8C",
    "warm": "#FFB86C", "tint": "#FF92DF", "ink": "#F8F8F2", "dim": "#A0A4C0", "dimmer": "#44475A", "bg": "#282A36",
    "panelBg": "#343746", "good": "#50FA7B", "bad": "#FF5555", "warn": "#F1FA8C"
  },
  "gradient": ["#8BE9FD", "#BD93F9", "#FF79C6", "#FFB86C", "#F1FA8C"],
  "styles": {
    "codeComment": { "fg": "#6272A4", "italic": true },
    "codeKeyword": { "fg": "primary", "bold": true },
    "menuHighlight": { "bg": "#44475A" }
  }
}
```

* **Colors:** all fifteen, as `#RRGGBB` or `#RGB`; a file missing one is skipped. Comments and trailing commas are allowed.
* **Names:** 1 to 32 lower-case letters, digits, `-` or `_`, starting with a letter or digit, and not `export` or `edit`.
* **Gradient** (optional, 2 to 16 stops; else made from the colors) colors the banner and its rule, and, quieted, the input line's and pane headings' rules under *Gradient rules*.
* **Problems** show as warnings when a theme list opens: a broken file is skipped, a misspelled key or a bad style ignored.

**Color roles** (`colors`):

| Role | What it colors |
|------|-----------------|
| `primary` | The main accent: headings, borders, keywords. |
| `secondary` | The counter-accent: your lines, the spinner, table headers, inline code, the selection. |
| `tertiary` | The third accent: section headings, bullets, the quote bar, function calls. |
| `deep` | Structure: the pane rule, a reply's rules, table borders, the slab under a switched-off toolbar item. |
| `highlight` | String literals. |
| `warm` | Numbers. |
| `tint` | A soft accent: `$variables`. |
| `ink` | Body text. |
| `dim` | Dim text, the status bar and the hints bar. |
| `dimmer` | A step quieter than `dim` (darker on a dark theme, lighter on a light one): the input row's ghost text. |
| `bg` | The background (unless *Themed background* is off), the picture viewer. |
| `panelBg` | Code blocks, the highlighted menu row. |
| `good` | Success, enabled, connected. |
| `bad` | Failure, error. |
| `warn` | A warning. |

**Styles** (`styles`): each can set `fg` and `bg` (a hex color or a role name like `"dim"`) and turn `bold`, `italic`, `underline`, `dim` or `strikethrough` on or off. Some follow another unless set (`user` follows `accentSecondary`, `assistant` `body`).

* **Text:** `body`, `dimText`, `accent`, `accentSecondary`, `accentTertiary`, `label`, `errorText`, `goodText`, `warnText`.
* **Screen:** `user`, `assistant`, `systemText`, `sectionHeading`, `border`, `tableHeader`, `spinner`, `paneRule`, `hint`, `trailerMark`, `pasteLabel`, `placeholder`, `selectedText`. Setting `paneRule` keeps the rules around the input line flat.
* **Menus and help:** `menuHighlight`, `menuHighlightDim`, `menuDisabled`, `menuFooter`, `helpForm` (`/help`'s forms), `helpSlot` (their placeholders).
* **Replies:** `markdownBold`, `markdownItalic`, `markdownCode`, `markdownCodeBlock`, `markdownCodeLabel`, `thinking`, `markdownHeading1`, `markdownHeading`, `markdownHeading3`, `markdownBullet`, `markdownQuoteBar`, `markdownQuote`, `markdownLinkUrl`, `markdownRule`.
* **Code highlighting:** `codeKeyword`, `codeType`, `codeString`, `codeNumber`, `codeComment`, `codePunctuation`, `codeFunction`, `codeVariable`, `codeAttribute`, `codeTag`, `codeHeading`, `codeInserted`, `codeDeleted`.
* **File diffs:** `diffAdded`, `diffRemoved` (the background fills the line). Keep these fills and `menuHighlight`'s dark: a diff's code and a menu row's value or check mark keep their own colors on them.

### Voice presets

*TTS voice preset* (`/settings` › Client › [Voice](SETTINGS.md#voice)) picks from the seven built-ins (amanda, neon, richard, hunter, larry, jack, willow) and your own.

Yours are JSON files in the home's `voices` folder (and subfolders one level deep), named for the preset; one named like a built-in replaces it. Changes apply without a restart.

```jsonc
{
  "TtsVoice": "af_heart",      // the Kokoro voice
  "TtsVoice2": "am_eric",      // a second voice blended in, or "" for the first alone
  "TtsVoiceMix": 80,           // the first voice's share, 0-100
  "TtsSpeed": 1.2,             // 0.5-2.0
  "Description": "optional, for reading only"
}
```

A file that doesn't parse, or has a value out of range, is skipped with a warning.

Forty-one more come with the repo in [`assets/voices`](../assets/voices): copy a file or a whole folder into your `voices` folder. [`Voice Atlas.html`](../assets/voices/Voice%20Atlas.html) plays a sample of each.

| Folder | Presets |
|--------|---------|
| `narrators` | ada, edmund, iris, margot, silas, walter (unhurried, for long answers) |
| `brisk` | dash, kit, pepper, rex, sloane, zara (quick, 1.3–1.45×) |
| `british` | alfie, beatrice, ellis, harriet, poppy, rupert |
| `characters` | aria, atlas, jinx, maven, nick, wren |
| `duets` | ash, morgan, quinn, river, rowan, sage (a female and a male voice blended) |
| `accents` | amelie, arjun, beatriz, giulia, kenji, lucia, marco, mateo, mei, priya, yuki (an English voice with another language's accent) |

### Updating

`/update` installs a newer release from GitHub. Only a copy unpacked from a release package can update itself; one you built can't. You keep chatting during the download, and the 📦 marker on the lower rule shows how far it has got ([The screen](INTERFACE.md#the-screen)).

* **What's checked first:** the project's signature, the package and every file against their hashes, and a test start of the new version. Anything wrong refuses it, names the reason and links the Releases page.
* **A failed test start** (a library that won't load, a crash or a time-out) keeps the download, since antivirus can cause it: `/update` tries again with no download, and `/update cancel` drops it. Updating by hand always works.
* **What happens at quit:** the changed files are replaced, the old ones move to `.update/previous` in the install folder, and nothing in `.neonsidekick` changes. `/exit` shows the result, and the new version runs at next launch.
* **Your own files:** a file you edited or added that stands in the way moves to `.update/kept` in the install folder. The app never deletes them, and the next start names the folder.
* **Closing the window** installs too if the time fits, otherwise at the next `/exit`. The next start says which, and reports a failure.
* **An interrupted install** (a crash, a power cut) is undone at the next start, which says so, and the update installs at the next `/exit`. Going back works the same way.
* **Another copy open from that folder** makes the update wait for a later exit. A copy started during an install waits for it, and may then ask you to start it again.
* **A folder that no longer matches this copy**, after a package was unpacked over it, refuses `/update` and `/update rollback` until you start the app again.
* **A renamed exe** can't update itself. A headless run or a check never installs one.
* **Only the app's own use:** the model has no tool for this, and the Web UI runs only `/update notes`. Installing happens at the PC.

**Going back with `/update rollback`:**
* **One step:** it restores the version the last update replaced. Afterward there's nothing further back, and the check offers the newer version again.
* **Sessions:** a newer `sessions.db` turns sessions off in the older version, with the file untouched. Updating again brings them back.
* **Settings** the older version doesn't know go back to their defaults, if it saves `profile.json`.
* **The shopping list, skill records and file checkpoints** can turn off the same way, with their files untouched. The older version's message says "until it is moved away"; don't move them, since updating again brings them back.
* **A ready update** stays on disk while going back is pending. `/update cancel` brings it back; quitting deletes it.
* **Refused, with the reason:** an earlier version's file altered by hand or missing, or a version signed only by a key this copy no longer trusts. A ready update still installs at the next quit.
* **What that check can't catch:** it finds accidents, not an attacker, since whoever can change `.update/previous` can change the exe too. A package unpacked by hand has no proofs to check it against.
* **A file it can't read right then**, as antivirus can cause, refuses nothing: going back tries again at the next quit.
* **Docs** (`.md`, `LICENSE*`, `README*`) altered or missing don't refuse it: your current copy stays if you have one, and the Going back line names it. An edited doc the new version dropped is in `.update/kept`.
* **Files altered by hand** that both versions share stay as they are: going back doesn't repair the install.
* **A file in the way** moves to `.update/kept` and stays there, even after going back. Copy it back by hand if you want it.

**The way back by hand**, if the new version won't start, is to unpack any version from the [Releases page](https://github.com/M0j0Risin/NeonSidekick/releases) into a fresh folder. Copy anything you want out of `.update/kept` first. `.update/previous` holds only the files that changed, so it can't stand in for a package.
