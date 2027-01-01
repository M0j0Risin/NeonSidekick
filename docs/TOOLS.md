# Tools

Every tool the model can call, grouped as the tabs of `/tools` show them. Back to the [README](../README.md).

Each group has a switch (*File tools*, *Web tools*…), and the Offered tab of `/tools` switches single tools ([Panes](INTERFACE.md#panes)). `/usage tools` shows what the model is offered right now.

Settings in *italics* are in [SETTINGS.md](SETTINGS.md), with their values and defaults.

## Contents

- [Where tools are offered](#where-tools-are-offered)
- [Core](#core): [Shell](#shell), [Web](#web), [Skills](#skills), [Commands](#commands), [Sessions](#sessions), [Ask](#ask), [Help](#help), [Clock](#clock), [Timers](#timers)
- [Files](#files): [File](#file), [Image](#image), [Video](#video), [UNC shares and outside folders](#unc-shares-and-outside-folders), [Git](#git)
- [Apps](#apps): [Docker](#docker), [ComfyUI](#comfyui), [YouTube](#youtube), [Obsidian](#obsidian), [Hugging Face](#hugging-face)
- [Admin](#admin): [Network](#network), [Event logs](#event-logs), [Services](#services), [Scheduled tasks](#scheduled-tasks), [Active Directory](#active-directory)
- [Databases](#databases): [How the database tools work](#how-the-database-tools-work), [SQL Server](#sql-server), [MySQL and MariaDB](#mysql-and-mariadb), [PostgreSQL](#postgresql), [Oracle](#oracle), [SQLite](#sqlite), [DuckDB](#duckdb)
- [Devices](#devices): [Camera](#camera), [Screen](#screen), [Monitors](#monitors), [Printing](#printing)
- [Home](#home): [Home Assistant](#home-assistant), [Shopping list](#shopping-list)
- [Set elsewhere](#set-elsewhere): [Memory](#memory), [Advisors](#advisors), [Plan](#plan), [Ralph loop](#ralph-loop)
- [MCP servers](#mcp-servers)
- [Known issues](#known-issues)

## Where tools are offered

* **A group appears only when it can work:** Obsidian needs a vault, the databases and UNC a connection or share you offered, Home Assistant its URL and key, ComfyUI its URL and a workflow.
* **Headless** leaves some tools out, and refuses anything that would stop to ask you unless `--allow` names it: [Before you start](HEADLESS.md#before-you-start).
* **Plan mode** ([COMMANDS.md](COMMANDS.md#plan-mode)) keeps the reading tools, `ask_user`, `camera_capture`, the screen tools and `neon_advisor`, and adds `present_plan`. `gitlib_tag`, `gitlib_branch` and `gitlib_stash` stay for listing only. It drops the MCP tools but `mcp_read`, and every tool that changes or starts something (`start_timer`, `open`, `process`, `image_edit`…).
* **Code audit** ([COMMANDS.md](COMMANDS.md#code-audit)) keeps the file, picture, PDF and git reads, `neon_advisor`, `neon_help`, `get_current_time`, `load_skill`, `recall_memory` and `ask_user`, and adds `present_audit`. The web's reads join under *Plans › Web research*; an advisor in a pass gets the same set.
* **/code init** ([COMMANDS.md](COMMANDS.md#project-notes)) keeps `get_working_directory`, `search_files`, `file_info`, `read_file`, the git reads (`gitlib_status`, `gitlib_log`, `gitlib_show`, `gitlib_diff`, `gitlib_blame`) and `ask_user`, and adds `present_project_notes`. Nothing else, not even your memories.
* **On a Mac:** what runs there is in [MAC.md](MAC.md#what-works); a group that behaves differently has its own "… on a Mac" section below.
* **A misnamed argument is answered:** a call with an argument the tool doesn't take runs nothing and is told the likely name. A tool that takes no arguments runs, with a note; an MCP tool is checked only when its schema is closed.

## Core

### Shell

Under *Shell policy*. Commands run in the working directory, guarded by *Shell policy* and *Shell › Police* ([Shell guards](SETTINGS.md#shell-guards)).

* `/cmd` runs your own line through the same guards, limits and isolation ([Your own shell line](COMMANDS.md#your-own-shell-line)); for an uncontained shell, use `/terminal`.
* `/shell doctor` shows which tools run isolated and how to fix one that doesn't; `/shell check <line>` shows what a line would meet ([Shell commands](COMMANDS.md#shell-commands)).
* Commands run hidden, with colors, pagers and input off; a line over 8,192 characters is cut.
* A command that times out, or that you stop with Esc, stops with everything it started. A program it opens (`code .`) stays open until the app closes, even after a crash (on a Mac a crash leaves it).
* Background commands stop when the app closes, even after a crash; `/process` lists them, and foreground ones while they run, which it can stop or move to the background ([process window](INTERFACE.md#the-process-window)).
* **On a Mac,** a daemon a command starts can slip away, and a command that asks at the terminal (a `sudo` password) fails at once.
* **Limits:** on Windows each command and everything it starts may hold at most 1,024 processes and 75% of the PC's memory. A command that reaches one goes on; its result says which limit it hit.
* **Admin rights:** commands never run elevated, even when the app is. For an elevated prompt use `/terminal` (Ctrl+Alt+.). The app's own admin tools are unaffected.
* **Exit codes:** a PowerShell line's exit code is its last program's.
* **The watch** (*Shell › Police* `detective`, Windows only, not the default): also reads the programs a command starts and stops it when one breaks the police's rules. A tripwire that may miss a short-lived program, never a guarantee.
* **What only isolation holds:** a program Windows starts for a command (a UAC prompt's Yes, Task Scheduler, WMI, Explorer) runs outside the limits and the watch. Elevation requests and WMI process starts are on the starter forbidden list.
* **Isolation** (*Shell › Isolation*, off by default): a command can write only in the working directory and reach no local server or Docker; results say `isolated` ([Shell isolation](SETTINGS.md#shell-isolation)). It covers the app's shell tools on any server, not MCP servers. While it's on, [`/claude`](COMMANDS.md#claude-code-from-the-chat) skips the project's settings and `.mcp.json`, and your MCP servers too.
* **Single machines on your network:** *Shell › Isolation network* `hosts` (Windows only) lets isolated commands reach only the hosts and ports you list, plus the internet if you switch it on, held to that by Windows Firewall rules an administrator approves ([how](SETTINGS.md#only-the-machines-you-list)).
* **Secrets stay out:** an isolated command starts without any variable whose name holds `KEY`, `TOKEN`, `SECRET`, `PASSWORD`, `CONNECTION` or `CREDENTIAL`, and without the SSH or gpg agent. `gh`, `npm publish` or an HTTPS push that needs one runs with isolation off; `/shell env` lists them.
* **What fails isolated on Windows:** opening a URL or file in its app (`start`, `Start-Process`, `explorer`), refused before it runs, since Windows would show an error box and wait; cmd's `dir`, `vol` and `tree` (they read the drive's root), `ping`, WMI cmdlets such as `Test-NetConnection` and `Get-CimInstance`, and Git Bash with its tools. PowerShell's `Get-ChildItem` lists folders, and `curl.exe` tests a connection. A Store-installed pwsh can't run isolated, so isolated commands use Windows PowerShell 5.1.
* **"Not recognized" isolated:** when an isolated command fails because a program you have installed is out of isolation's reach, its result says where the program is and how to open it up.
* **PowerShell isolated** on Windows may show the working directory as `Work:\` (`Convert-Path .` gives its real path). `Remove-Item`, `Move-Item` and `Rename-Item` need that real path there; a failed one's result says how.
* **Git isolated** works in a working directory just under a drive's root (`D:\project`), not deeper inside your user folder (the default one included): it checks every folder above. It gets only your name, email, global ignore file, line endings and default branch from your git settings, and `git config --global` changes made there don't last.
* **Node isolated** on Windows: Node can't read the drive's root, so isolated commands get `--preserve-symlinks --preserve-symlinks-main` added to `NODE_OPTIONS`. A pnpm or `npm link` layout may resolve wrong.
* **Package caches:** isolated commands get their own .NET, NuGet, npm and pip caches, one set per working directory, kept until `/shell isolation purge` or the profile's delete. On Windows `%APPDATA%` is an empty folder too, so private feeds don't apply.
* **Python isolated** on Windows: `tempfile` and pip's wheel installs work through a small startup file put first on `PYTHONPATH` (recent Pythons lock a new temp folder to your account and administrators); your own `sitecustomize` still runs. `python -I` skips it.
* **pip source builds** isolated: pip's build step drops `PYTHONPATH`, so a package with no wheel for your Python can fail to build there (setuptools ones do); `pip install --no-build-isolation` builds it.
* **A program an administrator installed outside Program Files** (such as `C:\Git`), or inside it with its own permissions (such as Node.js): you can't add its folder until an administrator opens it to isolated commands once, with `icacls "C:\Git" /grant "*S-1-15-2-1:(OI)(CI)RX"` in an elevated terminal. That lets every app container read and run it, as most of Program Files does.
* **Isolation changes permissions:** it adds its own entry on every file in the working directory, and takes it out when turned off or the folder moves. Background commands keep running across a `/cwd` and can reach both folders until they end.
* **On a Mac,** isolation is a sandbox profile that blocks writes outside the working directory, the credential folders, the app's home, local servers, Docker, `open` and AppleScript, but leaves your other files readable ([MAC.md](MAC.md#shell-isolation)).
* **Headless,** under `ask` only allow-listed commands run, and a run that refused one exits with code 3; `--yolo` allows all ([HEADLESS.md](HEADLESS.md)).

| Tool | Arguments | What it does |
|---|---|---|
| `run_command` | `command, shell?, workdir?, timeout?, background?, notify?` | Runs a command in `powershell` (default), `cmd` or `bash`; on a Mac `zsh` (default), `bash` or `powershell`. `background` (or a long timeout) returns a `proc_…` id; `notify` tells you when it exits. |
| `execute_code` | `language, code, timeout?` | Runs a one-off `python` (`python3` on a Mac), `node` or `powershell` script; a Python script imports the working folder's modules. It asks like `run_command`; allowing it for the session covers that language, never always ([headless: `--allow code`](HEADLESS.md#flags-in-headless-runs)). |
| `process` | `action, session_id?, data?, timeout?, until?, offset?, limit?` | Up to 16 background commands (and the last 64 finished), by id prefix: `list`, `poll`, `log` (last 5,000 lines), `wait` (`until` a line holds a text), `kill`, `write` / `submit`, `close`. |

* **The shell police also refuses** any line, script or `process` write naming `.git`, `.neon`, `.claude`, `.agents/skills`, a `.mcp.json`, the project file (while [its jurisdiction](SETTINGS.md#shell) has it), the app's home or the install folder, moving or copying a folder onto `.agents`, or a script run before it exists. It reads the text, not what runs.
* **A `git` command** is held only to the install folder, since the rest is git's own business.
* **Deleting or moving a folder** that holds the install or the home is refused too, from any working folder. A wildcard counts for a move or a recursive delete, so `rm -rf *` is refused there and `rm -f *` isn't.
* **A word that resolves into an install folder**, from where the command runs, is refused for `.update`, `update-manifest.json`, a wildcard, a new `.dll`, `.dylib` or `.exe`, or a name that exists there. A home kept inside the folder keeps the home's rules.
* **A `cmd` line with an unclosed quote** always asks, whatever the allow list holds.

### Web

Under *Web tools*.

| Tool | Arguments | What it does |
|---|---|---|
| `web_search` | `query, max_results?, since?` | Searches with *Web › Search method* (the built-in metasearch or SearXNG): title, URL, snippet. |
| `web_fetch` | `url, offset?, find?, outline?` | A page as Markdown, 32,000 characters at a time (a `#anchor` starts there). Also text, JSON, XML, CSV, and a PDF's outline and first 40 pages ([Reading PDFs](#reading-pdfs)). |
| `open_url` | `url?, urls?` | Opens up to five links in your browser, or one in the [Browser window](#the-browser-window) under *Web › Browser open* (`browser-control`: [driven](#driving-the-browser-window)); a YouTube link where *YouTube › Open links in* says. |
| `web_links` | `filter?` | Your saved links (as `/browser links` shows), at most 100; `filter` keeps those holding all its words. |
| `web_save_link` | `action, url, name?` | `add`, `remove` or `rename` a saved link; `url` may be its `web_links` number, or `current` for the Browser window's page. |
| `download_file` | `url, path?, overwrite?, sha256?, sha512?` | Downloads into the working directory (needs *File tools*), up to *Web › Download max*, marked as from the internet so SmartScreen, Gatekeeper and Protected View check it (`unzip` passes the mark on). ✕ in `/downloads` cancels it. |

* **A page that refuses a plain fetch**, or needs scripts, is tried again in a headless Edge, Chrome or Brave (Chromium on a Mac), per *Web › Browser mode*. Its cookies stay in `%TEMP%\NeonSidekick\browser` (`$TMPDIR/NeonSidekick/browser` on a Mac).
* **Bot checks:** one that clears by itself is waited on briefly; one that wants a click goes to the Browser window, or is reported blocked.
* **Pacing:** a short rate limit is waited out, and one site gets at most a request a second.
* **A page that downloads a file** while it's read: see [Files a page downloads](#files-a-page-downloads).
* **Recent results:** `web_search`'s `since` (`day`, `week`, `month`, `year`) asks only the engines with a date filter: Brave, Startpage, and the Brave API with a key. On a SearXNG instance, engines without one sit it out.
* **Checked downloads:** `download_file` with a `sha256` or `sha512` keeps the file only when it matches, and says so; a mismatch saves nothing.
* **Long pages:** `web_fetch`'s `outline` lists a page's headings and `find` the passages holding every word given, each with the offset to read from. With `offset`, either list goes on from there.
* **Sources:** each page `web_fetch` reads and file `download_file` saves is listed under the reply ([INTERFACE.md](INTERFACE.md#the-screen)) and kept with the session.
* **Page text is untrusted:** what a page, a search result or a saved link's title says reaches the model fenced as quoted data (`⟪ ⟫`); your screen shows it without the marks. Shell output (a `curl`) isn't fenced.

#### Files a page downloads

A page `web_fetch` reads in the headless browser, or one the model drives in the Browser window, can start a download. The file goes to the profile's `downloads` folder ([Browser downloads](INTERFACE.md#browser-downloads)).

* **What the model gets:** the file's name, size and full path in the answer. A slow one is waited for while bytes arrive, up to *Web › Download max*; an address that is itself a file answers with the saved file.
* **Its address is judged first**, as a page's is: by *Web › Network mode*, or *Web › Browser network mode* for a driven page.
* **Reading them:** `read_file`, `search_files`, `file_info`, `read_pdf`, `read_office`, `compare_documents`, `view_image`, `image_info`, `print_file` and `generate_image` take a full path there. Text and file names from it are fenced as untrusted (`⟪ ⟫`).
* **Printing** an Office file, or a PDF on Windows, opens it in its own program.
* **`copy`** brings a file into the working directory, with its internet mark. No other tool changes, opens or deletes anything there.
* **A place of its own**, even when the working directory holds it: a file there goes by its full path, and a search, a `copy` or a `zip` of a folder above it leaves it out.
* **The shell:** the police refuses a command that names the folder by its full path; only [isolation](SETTINGS.md#shell-isolation) keeps the shell out.
* **Nothing is saved** in plan mode, a gap review or a code audit, with *File tools* off, or headless; the answer says why.
* **Advisors** don't read this folder, and their `web_fetch` saves nothing.

#### The Browser window

The app's own browser (macOS 14+ on a Mac), for a bot check the web tools can't pass. Its bar, keys, history and links: [The Browser window](INTERFACE.md#the-browser-window).

* **When:** `web_fetch`, `download_file` and `convert_to_pdf` offer it on a 403 or 503 page, or a check's page; never for a rate limit, an API's JSON or XML refusal, or headless. *Web › Browser bot check window* says whether it asks first.
* **Solving:** Esc, *Give up*, closing the window or 5 minutes gives up. Once the check is gone and the page settles, the window closes and the tool goes on with that page.
* **From the phone:** the Web UI's Chat tab can answer it and, with *WebUI › Bot check*, drive the window ([A bot check from the page](INTERFACE.md#a-bot-check-from-the-page)).
* **Cookies:** the site's cookies go to the web tools for this run. A page that ends on another site is refused, and none of its cookies are read. On a Mac: [The Browser window on a Mac](MAC.md#the-browser-window-on-a-mac).

#### Driving the Browser window

Under *Web › Browser open* `browser-control`, the model reads and uses the page in the Browser window: to test a site or do what you ask there. `open_url` opens the page, and these follow (with the pane; not in headless):

| Tool | Arguments | What it does |
|---|---|---|
| `browser_read` | `what?, all?, offset?` | The page's numbered interactive elements in view (`all`: every one), or its text (`what` `text`). |
| `browser_screenshot` | — | A picture of the page, saved as a screenshot is (*Screen capture keep in sessions* holds). |
| `browser_click` | `element?` or `x?, y?` | Clicks an element by its number, or a point of the last screenshot. |
| `browser_type` | `text, element?, clear?, submit?` | Types into a field (or the focused one), at most 2,000 characters; `submit` presses Enter. |
| `browser_key` | `key, times?` | Enter, Escape, Tab, Backspace, Delete, Space, the arrows, PageUp, PageDown, Home or End. |
| `browser_scroll` | `direction?, pages?, element?` | Scrolls up to five screens, or brings an element into view. |
| `browser_back` | — | The window's Back. |
| `browser_log` | `what?, filter?, offset?` | Why a page may not work: its console errors and warnings (`errors`), or the requests it made with their status (`requests`), failed ones first. |
| `browser_response` | `request, offset?, find?` | The text (JSON, HTML, XML) one of those requests got back. Windows only ([MAC.md](MAC.md#the-browser-window-on-a-mac)). |
| `browser_fetch` | `url, offset?, find?` | Reads one address of the page's own site, signed in as you are there: all the orders, not the 20 on screen. |

* **Asks:** the first click, typing or key on each site asks (once, for the session, or no), naming what it would click or type into and ringing it in the window. A session answer covers the whole site. A password or card field, or a field inside a frame, asks every time. Reading and scrolling don't ask.
* **Your own page:** a page you opened (`/browser`, or browsed to yourself) asks before the model sees it, also when the model's act lands on one. *Allow until this reply ends* covers looking at it, not clicking. A page you only click about in stays the model's; **Take over** makes it yours.
* **A page you took over** isn't replaced unasked, since what you typed there may be lost: the model's open and a bot check ask first. A video it plays and a link it opens go to your default browser meanwhile.
* **A local page:** under *Web › Browser network mode* `internet`, a page on this machine or your LAN asks instead of being refused; a Session answer covers acting there too. Other web tools still refuse it.
* **Network mode:** holds the model's page loads and the page's frames by their address, as it does `web_fetch`; a refused one opens nothing. What a page fetches inside itself isn't held, nor a name that changes address within a minute: such a name can reach this machine or your LAN without the local-page question.
* **Forms:** one the model submits is judged before it goes and keeps its fields. One a page submits by script to a site not looked up yet loads without them.
* **Never the app's own pages:** the Web UI (by any name for this machine), its sign-in links and staged PDFs are refused.
* **Bot checks:** a short page that names itself a check (*Just a moment…*) waits for you to finish it. A page that only has a captcha in its form is driven as any other.
* **While it drives:** the title starts *model*, the page's edge glows, and the window doesn't take the keyboard. A click can [download a file](#files-a-page-downloads); the click asks, the download doesn't. **Take over** on the bar, or closing the window, stops the model there until its reply ends.
* **The page's log** is recorded only while the model drives, and what the page sent, its headers and its cookies are never shown. Errors a page never caught show only for sites on this machine or your LAN.
* **Answers to the page's requests** can be read only in the reply that loaded them. Passwords, keys, tokens, session ids and one-time codes in them are hidden, best effort.
* **An answer from another site** is judged by its address: a public site's is readable, one from this machine or your LAN follows *Web › Browser network mode* and can ask first, and the app's own pages' never is.
* **`browser_fetch` only reads,** and only from the page's exact site: `api.example.com` isn't `example.com`. It asks once per site, apart from clicking; a badly built site can still change something on a read, such as a sign-out address.
* **Cookies:** sites the model reached hand no cookies to the web tools, even one you visited before, until you visit it again yourself.
* **Page text is data:** names and text come fenced (`⟪ ⟫`). Once a site is allowed, text on it can still steer the model's clicks there.
* **Older pages shrink:** each answer lists the page as it is; an older one keeps its first line, and an older screenshot is left out.
* **Private conversations:** a screenshot goes to a temp file, deleted at the end even when *Private pictures* is `keep`.
* **Unattended passes** (Ralph, a gap or audit pass that may not ask) ask nobody: the acts are left out or refused, except on a site you allowed for the session.
* **Sign-in popups** open in the same page, so a sign-in that needs a second window fails.
* **A page's dialog** (`alert()`, print) stalls the tools until you close it in the window.
* **Your clicks** in the window meanwhile change the page under the model; it lists the page again.
* **The page's text** goes to the model's server, as any tool result does.

### Skills

Under *Agent skills*.

| Tool | Arguments | What it does |
|---|---|---|
| `load_skill` | `name, file?` | Loads a skill's instructions or one of its files, up to 64,000 characters; never one you [disabled](SETTINGS.md#disabling-a-skill), nor a [project skill](SETTINGS.md#project-skills-and-trust) not trusted or changed since. |
| `skill_editor` | `action, scope?, name, description?, instructions?, path?, content?, old_text?, new_text?, replace_all?, summary?` | Creates or updates a skill in `profile` (default) or `global` scope (*Global skills*); `write_file` and `edit_file` change a supporting file, `edit_file` on `SKILL.md` part of its instructions; `from_command` makes a skill from a custom command, the command kept. |

* `skill_editor` never deletes, and never touches an external or project skill or one you [locked](SETTINGS.md#locking-a-skill) or disabled.
* *Skill editor* off leaves the model reading skills; reflection and `/learn` still write, as *Reflection › Confirm mode* says.
* **Writes need their text:** `skill_editor`'s `write_file`, `write_file`, `unc_write` and `vault_write` refuse a call with no `content`; `edit_file`, `patch_file`, `unc_patch` and `command_editor`'s `edit_body` one with no `new_text`, and `command_editor`'s `create` one with no `body`, as does each item of `patch_file`'s and `unc_patch`'s `edits`. An empty `""` is allowed; a pruned stub copied from the history is not.
* **A cut result isn't written back:** a write, command or MCP tool whose arguments hold a cut result's marker is refused; reads and searches pass it. A cut `read_file` no longer counts as read, so `write_file` without a mode won't replace that file.
* **A skill's files by full path:** the file tools refuse a path inside a skill folder and name `load_skill` instead.

### Commands

Under *Command editor*, with a pane to ask on; never in a private conversation.

| Tool | Arguments | What it does |
|---|---|---|
| `command_editor` | `action, name?, scope?, description?, body?, arguments?, old_text?, new_text?, replace_all?, skill?, summary?` | Writes your [custom commands](COMMANDS.md#custom-commands): `list`, `read`, `create`, `update`, `edit_body`, `set_arguments` (both frontmatter keys), or `from_skill` (the skill kept). |

* **Every write asks** Keep, View or Discard, on the PC and in the Web UI. A discard writes nothing.
* It writes the profile's `commands` folder unless the model asks for global (*Global commands*); never a project's. It never deletes.
* Each write's answer checks the body against the arguments, so the model can fix a `$name` that isn't declared or an argument the body doesn't use.

### Sessions

Under *Session tools*.

| Tool | Arguments | What it does |
|---|---|---|
| `session_manager` | `action, query?, id?, max_results?, from_turn?, to_turn?` | `search`, `list` or `read` this profile's earlier conversations (not the current one). Never restores or deletes one. |

### Ask

Under *Ask user*. Not offered headless.

| Tool | Arguments | What it does |
|---|---|---|
| `ask_user` | `questions` | Asks you up to *Ask › Max questions* questions: single, multi or free text, options with optional descriptions and a recommended pick. Skip any on Submit; Esc, or a note, declines them all. |

### Help

Under *Help tools* (on by default).

| Tool | Arguments | What it does |
|---|---|---|
| `neon_help` | `query?, kind?` | The app's own manual, narrowed by `kind` (`any`, `command`, `setting`, `pane`, `keys`, `tool`, `interface`, `startup`, `files`). It says whether a tool or switch it names is on now, and reads no other setting. |

* `/help <words>` asks the model to use it; `/help <your command>` shows that command's card.

### Clock

Under *Clock tools* (on by default).

| Tool | Arguments | What it does |
|---|---|---|
| `get_current_time` | `zone?` | The date, time, weekday and time zone, here or in an IANA zone. Called at the start of every conversation while *Clock tools* is on. |
| `shift_date` | `date, days?, weeks?, months?, years?` | Moves a date by days, weeks, months or years and gives its weekday. |
| `date_difference` | `from, to` | The days between two dates (negative when the second is earlier), plus years, months and days for longer gaps. |

### Timers

Under *Timer tools* (off by default); not offered headless. A timer going off rings *Timer tone*, whoever started it. The model can't start a stopwatch (`/timer stopwatch` is yours), but `list_timers` and `stop_timer` include them.

| Tool | Arguments | What it does |
|---|---|---|
| `start_timer` | `name?, hours?, minutes?, seconds?` | Starts a named countdown that alerts you when it ends; several can run at once. |
| `stop_timer` | `name` | Stops a running timer or stopwatch, or silences one that has gone off. |
| `list_timers` | — | Every running timer and its time left (with the prompt it sends, if any), and every stopwatch and its time so far. |

## Files

### File

Under *File tools*. Paths are relative to the working directory; nothing outside it can be reached except, where noted, the profile's `images` folder, and for reading its [`downloads`](#files-a-page-downloads).

| Tool | Arguments | What it does |
|---|---|---|
| `get_working_directory` | — | The working directory's path. Called at the start of every conversation. |
| `search_files` | `text?, path?, files?, regex?, context?, output?, order?, limit?, depth?` | Searches text files for a word, phrase or regex. Without `text`, lists a folder, a tree (`depth` 2–4), matching names or the newest files (the `images` folder too). |
| `file_info` | `path?, paths?` | A file's size, time, lines, words, line ending and BOM, or a folder's counts; also whether something exists. No path is the working directory; `paths` checks up to 20. |
| `read_file` | `path?, paths?, start_line?, max_lines?` | Reads a text file or part of it (a negative `start_line` counts from the end) in its encoding: UTF-8, UTF-16 or UTF-32, else Windows-1252 as a guess the header names. `paths` reads up to 20 whole, sharing 32,000 characters; a line over 32,000 characters is cut. |
| `read_pdf` | `path, pages?, pictures?, find?, fields?, annotations?, tables?, from_char?, share?` | A PDF's text page by page, or its outline, form fields, comments or tables ([Reading PDFs](#reading-pdfs)). |
| `read_office` | `path, sheet?, range?, slides?, notes?, formulas?, from_char?, extras?, changes?, share?` | A Word document, an Excel workbook or a PowerPoint deck as text; `extras` and `changes` read what reviewers left ([Reading Office files](#reading-office-files)). |
| `compare_documents` | `old, new, from_char?` | What changed between two versions of a PDF, Word or text file, sentence by sentence, with each change's page or heading ([Comparing documents](#comparing-documents)). |
| `write_file` | `path, content, mode?` | Writes a text file: `create` (default), `overwrite` or `append`. Without a mode it replaces only a file the model read whole, wrote or patched, unchanged since. Keeps the file's encoding, BOM and line ending; an append stops at 8 MB. |
| `patch_file` | `path, old_text?, new_text?, replace_all?, edits?` | Replaces `old_text` once (or everywhere, with `replace_all`), tolerating spacing, indentation and quotes; a one-line `old_text` must match closely. `edits` makes several changes in order, all or none, and skips one already made. |
| `create_directory` | `path` | Creates a folder and any missing parents. |
| `move` | `from, to, overwrite?` | Renames or moves a file or folder; replaces nothing unless `overwrite`, and says what it replaced. A moved favorite keeps its mark; a favorite is never replaced. |
| `copy` | `from, to, overwrite?` | Copies under the same rule; a folder over a folder merges. Hidden files come along; every `.git`, guarded file and the downloads folder is left out and named. Refused if it would leave under 1 GB free. |
| `delete` | `path` | To the Recycle bin (the Trash on a Mac) under *File › Delete to Recycle bin*, else for good, as on a drive with no bin (a share, a removable drive), which it says. An item the bin can't take isn't deleted. `.git`, its contents and a folder holding one are refused, and so are a favorite and a folder holding one. A [private conversation](INTERFACE.md#private-conversations) follows *Private deletes*. |
| `zip` | `path, to?, overwrite?` | Packs a file or folder into a `.zip`, beside it under a free name or at `to` (`overwrite` for that). Hidden files and empty folders come along; the downloads folder is left out and named. Up to 5,000 entries and 500 MB. |
| `unzip` | `path, to?, overwrite?` | Extracts a `.zip` into a folder, all or nothing: up to 5,000 entries and 500 MB, no zip bomb. Every `.git` and guarded entry is left out and named. A downloaded archive's internet mark goes on every file, so the system still warns. |
| `open` | `path?, share?` | Opens a document, PDF, audio, video or text file in its own program, a picture where *Image viewer* says, or a folder in Explorer (Finder on a Mac); `share` opens one on a UNC share. Programs, scripts, shortcuts, installers and unlisted types are refused (`/open` opens them). |
| `convert_to_docx` | `path?, markdown?, title?, to?, overwrite?, paper?, landscape?` | A Word document from a Markdown or `.txt` file, or Markdown text ([Writing Office files](#writing-office-files)). |
| `convert_to_xlsx` | `path?, columns?, rows?, to?, sheet?, overwrite?` | An Excel workbook from a CSV, TSV or JSON file or a table, or a sheet added to one ([Writing Office files](#writing-office-files)). |
| `convert_to_pdf` | `path?, url?, markdown?, title?, to?, overwrite?, landscape?, paper?` | A PDF from a file, a web page (needs *Web tools*) or Markdown ([Making PDFs](#making-pdfs)). |
| `pdf_edit` | `action, path?, paths?, pages?, angle?, fields?, flatten?, to?, overwrite?` | Merges, extracts, deletes or rotates pages, or fills in a form, into a new PDF ([Editing PDFs](#editing-pdfs)). |

* **Never changed by a file tool** (the UNC and vault tools too):
  * `.git`, `.neon`, `.claude` and the working folder's `.mcp.json` (Claude Code's settings)
  * the app's home and profiles
  * the folder a release package was unpacked into: the exe, its libraries and `.update`, so nothing can tamper with an update. Reading is allowed, and a copy you built isn't covered.
  * deleting or moving a folder that holds the install or the home
  * skill folders (`skill_editor` changes skills)
  * the repo's own skills in `.agents/skills`, which only you change, and moving a folder onto `.agents`
  * your commands folders, and where a linked one points (`/commands` changes them)
  * a SQLite or DuckDB database while its tools are on
* **The file is judged, not its spelling:** a short `~1` name, a stream after `:` or a swapped-in link is refused too.
* **The project file** (`NEON.md`, `AGENTS.md`, `CLAUDE.md` in the working directory) changes only after you allow it on the pane; with nobody to ask (headless, an advisor, a script, a pass that may not ask) it is refused. With *Shell › Police jurisdiction*'s Project file off, it's written unasked.
* **Refused paths:** `~/` or `file:` paths, device names (`NUL`, `COM1`), pipes and sockets, and a working directory deleted during the session (never made again).
* **Keeping a file's form:** a character the file's encoding can't hold is refused, never written as `?`. A read-only file is never written over; a hard-linked one is written in place; a replace keeps permissions.
* **More:**
  * In the `images` folder, `open` opens only pictures and folders; a `runas` UNC share can't be opened.
  * Names with hidden characters (right-to-left marks, zero-width or control characters) show them as escapes, so a name can't disguise itself.
  * Search hits come in path order, at most 32,000 characters, then a note. `text` matches as given, spaces kept; `files` reads `./` and `**.cs`. One file as `path` that isn't searched says why.
  * Cloud files (OneDrive's online-only ones) are listed; a search skips them and says how many, and reading one fetches it.

#### Undoing file changes

With *File › Checkpoints* on, each turn keeps what the file tools changed, so `/undo` and `/rewind … files` put it back ([Commands](COMMANDS.md#conversation)).

* **Covered:** the tools above, and the pictures, PDFs, downloads and exports other tools save into the working directory or `images`.
* **Not covered** (`/undo` names them): shell commands and scripts, the git tools, UNC and vault writes, databases, skills and MCP tools.
* **Changed since:** a file you changed after the turn asks: restore over it or skip. What it replaces, and a file the turn made, go to the Recycle bin under *File › Delete to Recycle bin*; off, or with no bin, they're deleted for good.
* **Kept in the profile**, never the project, so git sees nothing. Automated passes (Ralph loop, plan gap review, code audit) and `/botchat` turns keep none.

#### Reading PDFs

`read_pdf` reads a PDF in a headless Edge, Chrome, Brave or (on a Mac) Chromium, and needs one; `read_file` points to it.

* **Pages:** `"3"`, `"2-5"`, `"5-"` or `"1,3,7-9"` (up to 100 parts), physical numbers (the printed one shows beside). Left out, it starts at page 1 with the outline; a long read comes in part, `next` naming what's left. A page past 32,000 characters is cut; `from_char` with that one page reads on.
* **`find`** lists up to 20 pages holding every word (any case or accent, hyphen-split too) in the first 2,000 pages. **`pictures`** sends pages as pictures (up to *File › Max view image*). **`fields`** lists a form's fields for `pdf_edit`, values cut at 1,000 characters.
* **Comments:** `annotations: true` lists notes, highlights (with the text they mark), stamps and drawings with their authors, replies nested, up to 2,000. `pages` narrows it.
* **Tables:** `tables: true` rebuilds clearly aligned tables as Markdown; borderless or merged-cell ones stay text, and the answer says which page to view as a picture.
* **Limits:** 32 MB; a locked PDF is refused. Chinese, Japanese and Korean read. `share`, or a `\\server\share` path, reads one on an offered UNC share in place.
* **Kept apart:** read in a page cut off from the network, in its own browser profile, never the web tools' cookies.
* **On the web:** `web_fetch` reads a PDF link's outline and first 40 pages; `download_file` then `read_pdf` reads the rest.
* **Downloaded files:** a PDF carrying the mark of the web (Windows' internet or restricted zone, or a browser's quarantine) reaches the model fenced as untrusted (`⟪ ⟫`); your own read as they are.

#### Reading Office files

`read_office` reads Word (`.docx`, `.docm`, `.dotx`, `.dotm`), Excel (`.xlsx`, `.xlsm`, `.xltx`, `.xltm`) and PowerPoint (`.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx`, `.ppsm`) files; `read_file` points to it.

* **Word:** the body as Markdown, then footnotes, endnotes and comments; `from_char` reads on. Tracked changes read as accepted, hidden text marked.
* **Excel:** without `sheet`, every sheet's used range and first rows. `sheet` and `range` (`A1:F200`, `B7`, `A:C`, `2:10`) read cells as Excel shows them; `formulas: true` adds formulas. Hidden rows and columns are named.
* **PowerPoint:** slides in order; `slides` picks some (`"2-5"`), `notes: true` adds speaker notes; hidden slides are marked.
* **`extras: true`:** adds Word's headers and footers, each comment with the heading above it and the text it covers, a sheet's notes and comments in the cells shown, and a slide's comments, replies nested.
* **`changes: true`:** Word's tracked changes read as `{++inserted++}` and `{--deleted--}`, then each author's insertions and deletions listed. Formatting changes aren't listed.
* **Not read:** charts and pictures (a marker stands in), pivot caches, a layout's text. Macros never run, and nothing outside the file is fetched.
* **Refused, saying what to do:** old `.doc`/`.xls`/`.ppt`, `.xlsb`, OpenDocument, protected, labeled or damaged files. Up to 100 MB; a file open in Office still reads. `share` reads one on an offered UNC share.
* **Downloaded files:** fenced as a downloaded PDF is ([Reading PDFs](#reading-pdfs)).

#### Comparing documents

* **How:** `compare_documents` lists the sentences removed and added between two versions, either a PDF, a Word document or a text file. Sentence by sentence, so a PDF's line breaks don't count; formatting isn't compared.
* **Limits:** Excel and PowerPoint are refused, and a file on a share is copied in first. A PDF side needs the browser `read_pdf` uses; one with no text (a scan) is refused, and `read_pdf` with `pictures` shows its pages.

#### Writing Office files

`convert_to_xlsx` and `convert_to_docx` write Excel and Word files in the working directory; `/docx` makes a Word copy of a Markdown file or the last reply ([Commands](COMMANDS.md)).

* **Workbooks:** a CSV, TSV or JSON file, or a table (`columns`, `rows`), becomes a new workbook, or a new sheet in one (`to` and `sheet`). `overwrite` replaces that sheet, or with no `sheet` the file.
  * Numbers, dates and true/false are typed; leading-zero codes stay text, as does a whole number past 15 digits. No formula is written.
  * Not changed: a macro, protected, encrypted, damaged, Strict or over-100 MB workbook, a protected sheet, one with a chart or table, or one saved elsewhere meanwhile (run it again).
* **Query results:** a database query's rows go to a workbook too: see [Query results to a file](#query-results-to-a-file).
* **Word:** headings, lists, quotes, code, tables, links and pictures from the working directory (without location and camera data); a web picture shows as its alt text. The title, or first `#` heading, heads each page.
* **Where:** beside the source (a plan or audit at the top, out of `.neon/`), or at `to`, which replaces a file only with `overwrite`. Made names: the title or first heading, `table-…` or `query-<connection>-…`, with the minute.
* **Not written:** PowerPoint or OpenDocument; `write_file` refuses an Office file and names the tool. `/undo` takes back these tools' and exports' files; `/docx` is your own act, with no checkpoint.

#### Editing PDFs

`pdf_edit` and `/pdf merge|extract|delete|rotate` change PDFs in the working directory, in the same network-less browser as [reading](#reading-pdfs), even when *PDF engine* is `printer`.

* **`merge`** joins `paths` in order (20 at most, 64 MB together). **`extract`** copies pages, in the order given, to a new PDF; **`delete`** copies without them (never all). **`rotate`** turns pages by `angle` (90, 180, 270, -90), all when `pages` is left out.
* **`fill_form`** sets `fields` by name: text, `true`/`false`, an option, or a list. An unknown name or option is refused with the real ones, writing nothing. `flatten: true` bakes values in; an XFA form is refused.
* **Output:** a new PDF beside the first (`report-p2-5.pdf`, `a-merged.pdf`; `-2` when taken), or `to`, which replaces the original only with `overwrite`.
* **Limits:** 32 MB each; a password-locked PDF is refused. On a UNC share, `unc_fetch` it first.

### Image

Under *Image tools* (`/tools image`, or the toolbar's 🖼️), apart from *File tools*; off in a new profile. They reach the working directory and, by full path, the profile's `images` folder; `view_image`, `image_info` and the favorites tools its `downloads` too. A picture sent to a model, by any tool or a paste, goes without its EXIF, GPS and XMP (the file keeps them).

| Tool | Arguments | What it does |
|---|---|---|
| `view_image` | `path?, paths?` | Attaches pictures to the next message (up to *File › Max view image*, each once) for the model to see, without their metadata. |
| `image_info` | `path?, paths?` | Format, size, frames, transparency, orientation and metadata (EXIF, GPS, XMP…) of up to 20 files, and what `image_edit` can write. |
| `image_edit` | `path, to?, overwrite?, format?, quality?, max_kb?, width?, height?, scale?, fit?, anchor?, interpolation?, crop_x?, crop_y?, crop_width?, crop_height?, rotate?, flip?, filter?, brightness?, contrast?, saturation?, hue?, tint?, tint_amount?, blur?, sharpen?, pad?, background?, metadata?, dpi?, chroma?, colors?, dither?, interlace?, view?` | Resizes, crops, rotates, recolors or converts a picture into a new file ([Editing pictures](#editing-pictures)). |
| `set_splash_image` | `path, name?` | Copies a picture into the profile's `images\splash` for the welcome splash; the first replaces the bundled set. |
| `render_picture` | `mermaid? \| svg? \| html?, width?, scale?, background?` | Draws a Mermaid diagram, or the model's own SVG or HTML, to a PNG ([Rendered pictures](#rendered-pictures)). |
| `render_chart` | `kind, data? \| from?, x, y, horizontal?, stacked?, title?, x_label?, y_label?, style?, width?, scale?` | Draws a bar, line or pie chart of a table: CSV or JSON text, or a `.csv`, `.tsv` or `.json` file. |
| `render_collage` | `paths? \| folder?, pattern?, columns?, captions?, title?, style?, format?, width?, scale?` | Lays up to 48 pictures out in a grid with captions and a title, saved as a JPEG (or a PNG with `format: png`). |
| `favorite_pictures` | `action, category?, numbers?, from?` | Lists your [picture favorites](COMMANDS.md#picture-favorites) (100 at a time from `from`, numbered) or shows some to the model by number or set. It never takes a path. |
| `favorite_edit` | `action, path?, category?, numbers?, names?` | Marks a picture as a favorite, or puts favorites in or out of a category. Existing categories only; each mark is said. With `names`, a list that changed since is refused. |
| `favorite_copy` | `category?, numbers?, names?, folder?` | Copies favorites into the working directory, asking every time; refused in a private conversation. `/undo` takes the copies back. |

#### Editing pictures

`image_edit` encodes once, so a JPEG loses quality once.

* **Size:** `width` and/or `height`, or `scale`; with both, `fit` is `contain`, `cover` (cut at `anchor`), `pad`, `stretch` or `shrink`. A crop needs all four `crop_*`; `rotate` is 90, 180, 270 or -90; `filter` is `gray`, `sepia`, `negative` or `polaroid`. Colors: names, `#rgb`, `#rrggbb`, `#rrggbbaa`.
* **Formats:** writes PNG, JPEG, GIF, BMP and TIFF (JPEG XL and HEIF with Windows' extensions); reads WebP and AVIF when Windows has their codecs (never writes them). A Mac's: [MAC.md](MAC.md#what-works).
* **`max_kb`** (1 KB = 1,000 bytes) lowers quality, then size, until it fits. **Metadata** is dropped unless kept (*Image › Keep metadata*, `metadata`); `metadata: none` alone strips EXIF, GPS, XMP and a JPEG's thumbnail without re-encoding, keeping the orientation.
* **Output:** `photo-edited.png` beside the source (or in *Image › Edit output*) under a free name, or `to`, which replaces a file only with `overwrite`. Under *Image › Edit mode* the source itself, the old one to the Recycle bin when that setting is on.
* **Limits:** 200 MB and 100 megapixels in; 32,768 pixels a side and 100 megapixels out.

#### Rendered pictures

The render tools draw in a headless Edge, Chrome or Brave (or the one *Web › Browser path* names), and are offered only while one is found. The picture comes back to the model, so it can look and fix what it drew.

* **Safe by design:** the model's SVG and HTML run no script and fetch nothing; the browser has no network. Mermaid, shipped inside the app, runs in its strict mode, so web icons (`fa:`) don't draw.
* **Pictures in a page** come only from the working directory (`<img src="photo.jpg">`) or, by full path, the profile's `images` folder. Any not found or over the size budget are named in the answer.
* **Output:** `diagram-<date>-<time>.png` (or `picture-`, `chart-`, `collage-…jpg`) in the profile's `images\render` folder; the answer gives its full path. Like camera photos, they stay off the Files tab and a private conversation deletes them. `/undo` takes it back, a favorite among them too (it then shows as missing).
* **Using them:** copy, `print_file`, `convert_to_pdf` and `convert_to_docx` take a saved picture by its full path; copy doesn't in a private conversation.
* **Limits:** at most 4,096 pixels a side (a taller or wider page is cut, and the answer says so); a chart takes 1,000 rows and 12 series, a pie 12 slices (the rest as Other).
* **Collages** skip a file that isn't a picture, can't be read or is too large, and say why. A folder of more than 48 gives its first 48 in name order.

### Video

Under *Video tools* (`/tools` › Files › Video); off in a new profile. They play a video file from the working directory (MP4, M4V, MOV, WebM; MKV may play) where *Video › Video player* says. Never YouTube, and the model sees none of the video.

| Tool | Arguments | What it does |
|---|---|---|
| `play_video` | `path, start?, autoplay?` | Plays a video file from `start` (`90` or `1:30`) in the [video window](INTERFACE.md#the-video-window), the Web UI's [Video tab](INTERFACE.md#the-video-tab) or its default app. |
| `video_control` | `action, value?` | `play`, `pause`, `seek`, `forward` / `back` (10 s by default), `volume` (0–100), `mute`, `unmute`, `close` or `status`. |

* **The default app:** a file goes there when no window can play it; the app can't see or control it there.
* **The Web UI** streams only the video playing, to a signed-in page, over Tailscale Funnel too; a file the model made opens from the page's 🗂️ sheet ([Files](INTERFACE.md#the-pages-sheet)).
* `/view clip.mp4` and `/video` play a file even with *Video tools* off ([COMMANDS.md](COMMANDS.md#pictures-camera-and-screen)).
* A file's own title (its metadata) reaches the model fenced (`⟪ ⟫`); `/video` shows it bare.

#### Video files on a Mac

A file opens in its default app (QuickTime Player), or on the Web UI's Video tab under `webui-window` ([MAC.md](MAC.md#what-works)).

### UNC shares and outside folders

Under *UNC tools*. They reach named network shares (`\\server\share`, or a folder under one) and local folders outside the working directory (`D:\Data`), as you (`windows`) or another account (`runas`, like `runas /netonly`).

* **Setting up:** shares live in `unc.json`, in the home's or profile's `configs` folder like the [database connections](#managing-connections). *UNC shares* adds, tests, offers and deletes them as [the database lists](#managing-connections) do; Edit's Password row changes a password.
* **Changes need two keys:** *UNC writes* on **and** the share's `access` `readwrite`; only then do the changing tools appear. Changes are logged, even one that failed partway; on a network share they're permanent (no trash). `unc_delete` starts off even then.
* **A share inside another** keeps its own access and account, whichever name or link leads there. A folder that holds a read-only share can't be deleted, moved or written over.
* **Signing in:** `windows` uses what your sign-in has for that server (a mapped drive, a `cmdkey` entry); `runas` signs in fresh each call. Use server names, not IP addresses. The shell can't use a `runas` sign-in: `unc_fetch` the file.
* **An entry:**
  * **`path`** (required): a share, a folder under one or a full local path, never a whole drive. In JSON double the backslashes or use `/`.
  * **`auth`** `windows` (default) or `runas`, with **`user`** (`DOMAIN\name` or `name@domain`) and **`passwordStore`** `file` or `credman` (`NeonSidekick/unc/<share_name>`).
  * **`access`** `read` (default) or `readwrite`; **`description`** for the model.
* Paths stay under the share's root; a DFS link's target needs its own share. A name given twice in one file (ignoring case) loads neither.

```json
{
  "shares": {
    "eng": { "path": "//fs01/eng", "description": "Engineering specs and drawings" },
    "finance": { "path": "//fs02.corp.local/finance/reports", "auth": "runas", "user": "CORP\\svc_reader", "passwordStore": "credman" },
    "data": { "path": "D:/Data", "access": "readwrite" }
  }
}
```

| Tool | Arguments | What it does |
|---|---|---|
| `unc_shares` | `check?` | The named shares; `check` tries each one now. |
| `unc_search` | `share?, text?, path?, files?, regex?, context?, output?, order?, limit?, depth?` | `search_files` on a share. |
| `unc_info` | `share?, path?` | A file's size, dates, lines and words, or a folder's counts. |
| `unc_read` | `share?, path, start_line?, max_lines?` | Reads a text file, whole or in part. |
| `unc_fetch` | `share?, path, to?, overwrite?` | Copies into the working directory (needs *File tools*), up to 5,000 files and 500 MB. Esc stops a folder's copy between files and takes back what it copied. |
| `unc_write` | `share?, path, content, mode?` | Writes a text file: `create` (default), `overwrite` or `append`. |
| `unc_patch` | `share?, path, old_text?, new_text?, replace_all?, edits?` | Changes part of a text file, or several parts with `edits`. |
| `unc_create_directory` | `share?, path` | Creates a folder. |
| `unc_move` / `unc_copy` | `share?, from, to, overwrite?` | Moves, renames or copies within one share. |
| `unc_delete` | `share?, path` | Deletes a file or folder: for good on a network share; in an outside folder on this PC, to the Recycle bin under *File › Delete to Recycle bin*. Off by default. |
| `unc_put` | `from, share?, to?, overwrite?` | Copies from the working directory onto a share (needs *File tools*), up to 5,000 files and 500 MB. |

`share` may be left out for a full path or a single share. `--unc-check <share>` tests a share.

#### UNC shares on a Mac

* **Paths:** `smb://server/share`, `\\server\share` and `//server/share` read the same, so one `unc.json` serves both. A local folder is a full path; a drive path is skipped.
* **The mount:** made on first use, hidden from Finder, **read-only** except during a change, and unmounted at exit (or the next start after a crash). A `runas` share's writable mount goes when the change ends.
* **While mounted, anything you run can read the share.** Only the shell police keeps the model's shell off it, and it reads only the paths written in a command.
* **Signing in:** as you, your Kerberos ticket or a Keychain password Finder saved; `runas` mounts as the account (`name@REALM` or `DOMAIN\name`) with its stored password. A share already mounted is used as you only when it's your own mount, signed in as you.

### Git

Under *GitLib tools*: git inside the app, for when the model should never run `git`. Local only (no `fetch`, `pull`, `push` or `clone`), on a repository at or under the working directory; `path` picks it.

* `gitlib_discard` and `gitlib_delete` lose work for good; `gitlib_delete` starts off.
* Commits, reverts and annotated tags need *Git › User email* and *Git › User name*, which `/gituser` writes into the repository.
* **Commit text is untrusted:** a clone carries whoever wrote its commits, so authors, subjects, messages, tag messages, stash messages and remote branch and tag names reach the model fenced (`⟪ ⟫`). File contents and diffs aren't.

| Tool | Arguments | What it does |
|---|---|---|
| `gitlib_status` | `path?` | The branch, ahead/behind, and every staged, modified, untracked or conflicted path. |
| `gitlib_log` | `path?, ref?, max_commits?, since?, until?, author?, grep?` | Commits from `ref` (HEAD by default), newest first; with a file, those that changed it; filtered by time, author or message. |
| `gitlib_show` | `ref, path?` | One commit's author, date, message and files; with a file, its text then. |
| `gitlib_diff` | `path?, ref?, from?, to?, staged?, max_lines?` | A diff of unstaged or staged changes, a commit, or two commits. |
| `gitlib_blame` | `path, from_line?, to_line?, ref?` | Who last changed each line, and in which commit. |
| `gitlib_branch` | `action, name?, new_name?, start_point?, switch_to?, path?` | `list`, `create`, `switch` or `rename` branches; a switch never overwrites local changes. |
| `gitlib_stage` | `action, paths, path?` | `stage` or `unstage` paths, or `.` for everything under `path`. |
| `gitlib_commit` | `message, amend?, allow_empty?, path?` | Commits what is staged as `user.name` / `user.email`. |
| `gitlib_stash` | `action, message?, index?, include_untracked?, path?` | `push`, `pop`, `apply` or `list` stashes. |
| `gitlib_revert` | `ref, message?, path?` | Undoes a commit on the current branch with a new one. Refuses with uncommitted changes, mid-merge, on a detached HEAD or over a file git doesn't track; a conflict changes nothing. |
| `gitlib_tag` | `name?, ref?, message?, path?` | Lists the tags newest first, or tags a commit: lightweight, or annotated with a message. Never moves a tag or takes a name a branch, tag or commit already has. |
| `gitlib_discard` | `paths?, ref?, path?` | Throws away uncommitted changes in `paths`, or resets hard (untracked files stay). |
| `gitlib_delete` | `kind, name?, index?, path?` | Removes a local `branch` (never the checked-out one), a `tag`, or a `stash` by index. |

## Apps

### Docker

Under *Docker tools*, over *Docker engine pipe* (a socket on a Mac, [below](#docker-on-a-mac)); the app never starts Docker Desktop. A container is named by its name, a unique part of it, or a 4+ character id prefix.

* `/docker` runs them yourself ([COMMANDS.md](COMMANDS.md)); `--docker-check` tests them against the real engine.
* **Container text is untrusted:** `docker_logs`' lines and `docker_inspect`'s labels, command and health-check output reach the model fenced (`⟪ ⟫`); `/docker logs` shows them bare.
* **Changes need two keys:** *Docker writes* offers them, and each call asks you first (headless refuses unless `--allow docker`). `docker_remove` and `docker_prune` start off even then. Every change is logged.
* **Secrets:** `docker_inspect` shows environment variable names, never values, and hides secret-looking labels and passwords. Logs can't be redacted, so the model is told never to repeat a secret from them.

| Tool | Arguments | What it does |
|---|---|---|
| `docker_containers` | `all?, filter?, project?` | The containers, running first, with state, health, image, ports and compose project; `all: false` leaves out stopped ones. |
| `docker_logs` | `container, tail?, since?, grep?, stream?, timestamps?` | The last `tail` lines (100, at most 2,000), or `since` an age (`10m`); `grep` searches the last 5,000. At most 16,000 characters. |
| `docker_inspect` | `container` | One container in detail, secrets hidden. |
| `docker_stats` | `container?` | CPU, memory, network and disk use of one or all running containers. |
| `docker_resources` | `kind, filter?, unused?` | `images`, `volumes`, `networks`, or `disk` (space used and what a prune would free). |
| `docker_compose` | `project?` | The compose projects, with folder, files and services. |
| `docker_lifecycle` | `target, action, scope?, timeout_seconds?` | `start`, `stop`, `restart`, `pause` or `unpause` a container, or a compose project (`scope: project`). A stop waits `timeout_seconds` (10, at most 120). |
| `docker_pull` | `image, tag?` | Pulls a public image (`postgres:16`); no registry credentials are sent. Shows in `/downloads`, where ✕ stops waiting for it. |
| `docker_remove` | `kind, name, force?` | Removes a container, image or volume for good; `force` takes a running or used one. |
| `docker_prune` | `kind, all?` | Removes unused containers, images, networks, volumes or build cache (more with `all`), saying first how much it frees. |

#### Docker servers

Containers that serve an OpenAI-compatible API (vLLM, SGLang…) can be `/server` choices, one running at a time unless *Docker containers one at a time* is off. **Windows only.**

Turn on *Docker servers enabled* and tick them in *Docker server containers* (`/settings` › Local › Docker); the Docker tools needn't be on.

* The list holds containers matching *Docker server match words* or labeled `neonsidekick.llm=true`. Examples: [vLLM](DOCKER_VLLM_WIN.md), [SGLang](DOCKER_SGLANG_WIN.md).
* **Picking one:** `/server` lists a row per chosen container; `docker:<container>` picks one (also in `--url` and `NEONSIDEKICK_LLM_URL`).
* **Switching** stops the other chosen containers, then starts this one and waits until it's ready ([the Docker timeouts](SETTINGS.md#docker)). A failed stop starts nothing; Esc or Ctrl+C cancels the wait, not a stop or start already sent.
* **Clearing the GPU:** with [Model › One local model](SETTINGS.md#model) on, the running chosen containers stop before the embedded model loads or a server on this computer connects (`localhost`, `0.0.0.0`, a blank *Model › Server*). Ones the app didn't start stop too; the transcript names each.
  * A container publishing that server's port, or on the `host` network, is that server and keeps running. One behind a proxy on another port: pick it as `docker:<name>`, or leave it unticked.
  * Bots' and advisors' embedded models clear the GPU the same way, sparing the container in use. They share a running container but never start one.
* Other servers leave the containers running. *Docker containers stop on exit* stops them at exit.

#### Docker on a Mac

The same tools work over the engine's socket (Docker Desktop, OrbStack, Colima or Rancher Desktop), named by *Docker engine socket*. Left empty, it's found as the `docker` command finds it:

1. `DOCKER_HOST`, if set.
2. The Docker CLI's current context (`DOCKER_CONTEXT`, else the one in `~/.docker/config.json`).
3. The usual places: `~/.docker/run/docker.sock`, `/var/run/docker.sock`, `~/.orbstack/run/docker.sock`, `~/.colima/default/docker.sock`, `~/.rd/docker.sock`.

* A `tcp://` or `ssh://` engine is refused. `docker_stats` shows the Linux VM's CPU and memory, not the Mac's.
* **No Docker servers:** Docker on a Mac passes no GPU to containers. A Mac's local server is the [embedded model](SETTINGS.md#embedded).

### ComfyUI

Under *ComfyUI tools*. `generate_image` runs **your own ComfyUI › Workflows** on your server (*ComfyUI › URL*) and shows the pictures to the model.
When a workflow isn't offered or doesn't work, `/comfy doctor` checks the server and each workflow ([Shell commands](COMMANDS.md#shell-commands)).

#### Adding a workflow

**With the wizard** (**+ New workflow** in *ComfyUI › Workflows* on `/tools` › Apps › ComfyUI):

* **Build** makes a text → image workflow, an image → image one, or both, from your server's checkpoints and samplers.
* **Run** imports one of the server's recent runs; the app's own runs stay hidden until you show them.
* **File** imports an API export (*Workflow → Export (API)*) or a PNG or WebP picture ComfyUI saved, and puts the placeholders in. For FLUX.2, Krea 2, Z-Image, Qwen Image, Ernie Image, Boogu, LongCat Image, HiDream I1 and Ideogram 4, import ComfyUI's own template.
* The summary changes the model, VAE, LoRAs and their trigger words, a LoRA switched off, CLIP skip, sampler and defaults. **Test** runs it once at a small size and opens the picture; saving writes `<name>.json` and `<name>.md`.

**By hand:**

1. Export in the API format (*Workflow → Export (API)*); a regular save is refused.
2. Put placeholders in, and drop the file into `<profile>\configs\comfy\` (this profile) or `<home>\configs\comfy\` (every profile). Its file name is the workflow's name.

| Placeholder | Becomes |
|---|---|
| `{{prompt}}` | The positive prompt; required unless the workflow takes an input picture. |
| `{{negative}}` | The negative prompt. |
| `{{seed}}`, `{{width}}`, `{{height}}`, `{{steps}}`, `{{cfg}}`, `{{denoise}}` | A number when it is the whole value (`"seed": "{{seed}}"`), else text. |
| `{{image}}` | The uploaded input picture, for a `LoadImage` node. |
| `{{image2}}`, `{{image3}}` | The second and third input pictures, filled in order. |
| `{{!name}}` | A literal `{{name}}`, for nodes that use double braces themselves. |

3. Optionally, a sidecar `<name>.md` beside it sets the defaults and tips:

```markdown
---
description: Anime portraits on Pony Diffusion XL
family: pony          # pony, illustrious, juggernaut, sdxl, flux, flux2, flux2klein, krea2, zimage, qwenimage, sd35, ernie, boogu, longcat, hidream, ideogram4, sd15 or other (guessed from the file name otherwise)
width: 832
height: 1216
steps: 25
cfg: 7
negative: score_6, score_5, score_4, blurry
reinforce: false      # optional: send this negative as written, nothing appended
image: the picture to restyle   # optional, per input picture: its role, shown to the model (image, image2, image3)
lora.style.safetensors: xyz_style   # optional, per LoRA: put in front of every prompt
lora-off.style.safetensors: yes   # optional, per LoRA: left out of every run, kept in the file
---
Prefer source_anime; keep rating_safe unless asked.
```

#### Managing workflows

*ComfyUI › Workflows* lists every installed workflow with its family, shape, size and folder. Files it can't read are listed under **Skipped** with the reason.

* Typing filters the list. **Space** offers or hides one, Alt+A / Alt+N all or none of the rows shown, **Del** deletes one (to the Recycle bin under *File › Delete to Recycle bin*), Alt+C checks them all against the server.
* **Enter** opens one: **Edit** (the wizard's summary, over the installed files), **Test**, **Check against the server**, **Duplicate**, **Rename**, **Move** to the other folder, **Open** the JSON or the Markdown.
* **Edit** changes only what it can change safely: a part it can't (two samplers, a value another node sets) shows why. Only the keys you change are written.
* **Trigger words:** on the LoRAs page, `t` sets a LoRA's words. They go in front of every prompt for that workflow, `/comfy imagine` and your own prompts too, never twice, and only while the LoRA is in play.
* **Off:** Space on the LoRAs page leaves a LoRA out of every run, with no trigger words, while the file keeps it, its strength and its words.
* **Rename and delete** update the offered and Botchat lists of the loaded profile only. Other profiles lose the tick of a renamed global workflow.
* **The check** marks a workflow `!` when it uses a node or a model the server doesn't list. A custom node may take more, so nothing is unticked.

#### Prompts

- **Describe what you want** and the model writes the prompt in the family's style (below), with its default negative; **give your own** ("use this prompt: …") and it passes it unchanged (`verbatim: true`). Either way, the workflow's LoRA trigger words go in front.
- **Skip the model:** `/comfy imagine score_9, score_8_up, source_anime, 1girl -- score_4, blurry --seed 42` ([Imagine options](COMMANDS.md#imagine-options)). *ComfyUI › Workflows* limits the choice.

| Family | Prompt style the model writes |
|---|---|
| Pony Diffusion XL | `score_9, score_8_up, score_7_up`, a `source_*` tag, then Danbooru tags, weighted like `(tag:1.3)` where it helps |
| Illustrious XL, NoobAI | `masterpiece, best quality, amazing quality, very aesthetic, absurdres`, then Danbooru tags |
| Juggernaut XL | A photographic description (subject, setting, light, lens) |
| Flux | Plain sentences |
| FLUX.2 dev | Long structured prose with hex colors |
| FLUX.2 Klein | A few clear sentences |
| Krea 2 | One rich paragraph |
| Z-Image Turbo | Concise prose |
| Qwen Image | Long prose with the exact words in quotes (it renders text well) |
| SD3.5 | Sentences plus style phrases |
| Ernie Image, LongCat Image | Rich prose with the words in quotes |
| Boogu | Descriptive sentences |
| HiDream I1 | Long, detailed prose |
| Ideogram 4 | A JSON prompt (description, style, color palette, laid-out elements) |
| SD 1.5, SDXL | Tags and weights |

#### Several-picture workflows (face swaps)

A workflow can take up to three pictures.

* **A face swap:** install the ReActor node pack, build two `LoadImage` nodes → `ReActorFaceSwap` → `SaveImage`, and **Import** its export. Name the roles in the `.md` (`image: the picture whose face is replaced`, `image2: the face to put in`).
* Then ask "put my face from [Image #2] on the person in [Image #1]", or `/comfy imagine faceswap --image target.png --image2 face.png`.
* A Qwen-Image-Edit graph needs `{{prompt}}` put in by hand.

#### The ComfyUI tools

| Tool | Arguments | What it does |
|---|---|---|
| `generate_image` | `prompt?, workflow?, negative?, negative_extra?, verbatim?, width?, height?, seed?, steps?, cfg?, denoise?, image?, image2?, image3?, count?` | Runs a workflow, saving 1 to *ComfyUI › Max images per call* pictures in the profile's `images\comfy` folder; they follow in the next message. |

* `image` is a working-directory path, a full path in the images or downloads folder, or a pasted `[Image #N]`. A refused run names the node and input at fault (a missing checkpoint, a bad value).

### YouTube

Under *YouTube tools*. Videos play where *YouTube › Open links in* says:

* The app's [video window](INTERFACE.md#the-video-window): it needs the WebView2 Runtime on Windows, macOS 14+ on a Mac.
* The Browser window, the default browser, or the Web UI's [Video tab](INTERFACE.md#the-video-tab) (with *WebUI › Video* on).
* The app's players refuse a video YouTube won't let be embedded.

| Tool | Arguments | What it does |
|---|---|---|
| `youtube_search` | `query, max?, kind?, order?, length?, since?, region?, language?, live?, captions?, safe_search?` | Finds videos, playlists or channels (`kind`); with *YouTube › API key*, embeddable videos only. Without a key it reads YouTube's results page, and filters left out follow the *YouTube search* settings. |
| `youtube_playlist` | `playlist?, max?` | A public playlist's videos (`max` 1–200, 50 by default), by id, link or channel; left out, the one playing. |
| `youtube_play` | `video?, start?, playlist?, entry?` | Plays a video by id or link from `start` (`90` or `1:30`), or a playlist from `entry`; cued instead with *YouTube › Autoplay* off. |
| `youtube_control` | `action, value?` | `play`, `pause`, `seek`, `chapter` (a number or name), `forward` / `back` (10 s by default), `volume` (0–100), `mute`, `unmute`, `next` / `previous` / `entry`, or `close`. |
| `youtube_status` | — | What the player plays: video, state, position, volume, playlist entry, and a YouTube video's chapters (the creator's or YouTube's own, no key needed). |
| `youtube_saved` | — | Your saved videos and playlists, numbered, with where each was left (or `watched`). |
| `youtube_save` | `action, video?, playlist?` | `add` a video or a playlist (`current` for the player's), or `remove` one (also by number). |

* **The key:** search works without one; playlists, the date, rating and title orders and strict safe search need it. Watch Later and private playlists are out of reach (the app never signs in).
* **Titles are untrusted:** video, playlist and channel names reach the model fenced (`⟪ ⟫`); `/youtube` shows them bare.
* **Saved videos and playlists** are your bookmarks, per profile, in `youtube.json`; one resumes a few seconds before where you left it, or starts over once finished. A playlist (▤) resumes at its entry and place. `/youtube` (or `/youtube list`), `/youtube save` and `/youtube unsave` manage them.
* **In a browser** the app can't see or control the video: `youtube_status` says only where it went. In the Web UI's tab, a video waits for a tab in view. A video YouTube won't embed goes to the browser through `open_url`.

### Obsidian

Under *Obsidian tools*, on the files of the vault *Obsidian › Vault* names (Obsidian needn't run). Notes are found by name, `[[wikilink]]`, alias or path, as Obsidian resolves a link: the linking note's folder first, `./` and `../` from it.

| Tool | Arguments | What it does |
|---|---|---|
| `vault_search` | `query, tag?, folder?, max_results?` | Matching lines as `path:line`, and notes whose name or alias matches, within a tag or folder if given. |
| `vault_list` | `what?, folder?, tag?, property?, value?, max_results?` | Notes by folder, tag or property (`status: draft`), or every tag or property key with its count. |
| `vault_read` | `note, heading?, start_line?, max_lines?` | A note with its properties, one heading's section, or a window of lines. |
| `vault_links` | `note` | The note's links and embeds, and every backlink. |
| `vault_daily` | `date?, append?` | The daily note for a day (`today`, `+3`, `2026-09-22`), made from the vault's template if missing (Periodic Notes' daily settings win while it makes them); `append` adds to it. |
| `vault_write` | `note, content, mode?, heading?` | `create`, `overwrite`, `append` or `prepend`, to the note or one heading's section. |
| `vault_properties` | `note, set?, remove?` | Lists, sets or removes properties in one write; only the named keys change. |
| `vault_move` | `note, to` | Renames or moves a note and rewrites every link to it, in properties and canvases too; a move that fails puts the rewritten notes back. |
| `vault_delete` | `note` | Moves a note or attachment (never a folder) to the system's bin or the vault's `.trash`, as the vault's *Deleted files* setting says; never for good outside a private conversation's *Private deletes*. Only under *Obsidian › Allow delete (.trash)*. |

* **The vault's own rules:** a `README.md` at the vault's root is read before other vault work, so it can set the layout, naming and rules.
* **A starter vault:** `/vault init` adds such a README, a daily note and a recipe template, the Obsidian settings that use them, and the `Daily Notes` and `Recipes` folders. Only what is missing is written, after you say yes; `/undo` doesn't cover it. Daily notes already at the vault's top keep their place.
* **Changes find their note strictly:** a write, move, delete or property change takes a path or a name, never an alias, and asks for the path when several notes share the name. A link never resolves by an alias, as in Obsidian.
* **Limits:** 200,000 characters a write, 2 MB a note; a link or value shows 200 characters, a result 32,000.

### Hugging Face

Under *Hugging Face tools* (off by default). Read-only: the tools search and read Hugging Face, and nothing is downloaded. `/hf` opens the same search as a pane, the tools on or off.

| Tool | Arguments | What it does |
|---|---|---|
| `hf_search` | `query, sort?, all?` | Up to 20 repos with their sizes, quant range, capabilities, license and downloads; `hf_repo` says which quants fit. `query` takes `/hf`'s [search words](COMMANDS.md#hugging-face-search) (`Q5`, `vision`, `@owner`, `27b`…); `all` lists every model, not only GGUF chat models. |
| `hf_repo` | `id` | One repo's quants: exact sizes, whether each fits, the context each would get, quant notes, the license, and how each compares with the model running now. |
| `hf_card` | `id, base?` | The repo's model card, or with `base` its base model's, cleaned of HTML and cut at about 24,000 characters. |

* **Fit marks** are the embedded models' marks, on this PC's GPU and settings; a `~` size is estimated from the parameter count. With no embedded model support there are no marks.
* **The key:** *HuggingFace › Access token* is optional. It raises the rate limit and opens gated repos, and goes only to huggingface.co.
* **Untrusted text:** file names, license names and cards reach the model fenced (`⟪ ⟫`).

## Admin

Checks on the network, and on computers' own records and machinery.

* **Where they run:** the network tools and Active Directory work everywhere; on a Mac the event logs read the Mac's own logs; services and scheduled tasks are **Windows only**.
* Each family has a command (`/net`, `/eventlog`, `/services`, `/tasks`, `/ad`) to run them yourself, even with the tools off.
* **Where computers live:** `eventlog.json`, `services.json`, `tasks.json` and (domains) `ad.json`, in the home's or profile's `configs` folder like the [database connections](#managing-connections); the profile's wins a name clash.
* **Nothing is reached until offered** in its list (*EventLog › Computers*, *Services › Computers*, *Tasks › Computers*, *Directory › Domains*), which adds, tests and deletes entries as [the database lists](#managing-connections) do.

### Network

Under *Network tools*. Small checks on one host at a time: is it up, what does it resolve to, is the port open, when does its certificate end. On a Mac, ping and trace reach IPv4 only ([MAC.md](MAC.md#what-works)).

| Tool | Arguments | What it does |
|---|---|---|
| `net_dns` | `name, type?, server?` | A name's records: A (default) and AAAA through the system's resolver; CNAME, MX, TXT, NS, SOA, PTR, SRV and CAA from its DNS servers (on a Mac, the system's resolver too), or `server` (a host too). |
| `net_ping` | `host, count?` | Echoes (4 by default, 10 at most): answered or not, the loss and the round trips. |
| `net_trace` | `host, max_hops?, names?` | The route, hop by hop (30 at most, about 45 seconds); `names` looks each hop's name up. |
| `net_port` | `host, ports` | Whether TCP ports (16 at most) are open, refused or silent, on every address the host has. |
| `net_tls` | `host, port?, server_name?, starttls?` | A TLS handshake (port 443 by default): protocol, cipher, the certificate's names, issuer and days left, and what's wrong with its chain. Mail, LDAP and RDP ports speak their preamble first. |
| `net_http` | `url, method?, follow?, browser?` | Whether a web address answers: the status, HTTP version, a few headers and each redirect (up to 10, each held to the reach, the lists and the blocked ports). No page, cookies or credentials; an untrusted certificate is reported, not refused. |

* **One host per call:** a name or an address (`net_http` takes one web address). For the others, a range, block, list, URL, `host:port` or short-form address (`10.1`) is refused.
* **Where they may go:** *Network tools reach*, *Network › Allowed hosts* and *Network › Denied hosts* ([Network settings](SETTINGS.md#network)).
  * Every address a name resolves to is judged; under `lan` only LAN ones are used. A denied name denies its addresses too, so another name or the bare address won't reach it.
  * The LAN is the private ranges, this machine's addresses and its adapters' prefixes (VPNs too), so public neighbors count. Under `internet` a one-label or `.local`-style name is refused before any lookup.
  * A `net_dns` question is judged like a host (a PTR by its address) and counts toward the budget.
* **Budgets:** *Network › Max hosts per turn* and *Network › Max ports per turn*, spent by advisors and refused names too; a Ralph run, a `/loop` or a camera watch gets one budget for the whole run. At most 4 addresses of one host are checked.
* **Nothing fetched, nothing sent:** a TLS check downloads no certificate or revocation list, and no credential is ever sent. Server text (TXT records, certificate names, banners) is fenced as untrusted data (`⟪ ⟫`), an answer held to 16,000 characters.

### Event logs

Under *Event log tools*. **Read-only:** what Windows recorded (a crash, a failed service start, a driver error, a failed sign-in, a PowerShell script block) on the app's computer, in `.evtx` files in the working directory, and on remote computers you name.

| Tool | Arguments | What it does |
|---|---|---|
| `eventlog_logs` | `filter?, all?, computer?` | The computers offered; a computer's logs with records, size and last write (`all` adds empty, disabled, Analytic and Debug ones); the `.evtx` files in the working directory. |
| `eventlog_search` | `log, level?, id?, provider?, field?, since?, until?, audit?, text?, before_record?, limit?, computer?` | A log's events newest first, a line each, ending with the exact call for the next page. |
| `eventlog_summary` | `log, since?, level?, computer?` | Counts by provider and id since a time (a day by default), the top 30, each with its newest time and a sample message. |
| `eventlog_event` | `log, record, computer?` | One event in full: system values, message, named fields, and (under `full`) its XML. At most 32,000 characters. |

* **The log:** a name `eventlog_logs` lists (`app`, `sys`, `sec`, `setup`, `ps` for PowerShell/Operational), or an `.evtx` path in the working directory (never with `computer`). With no `level` or `audit`, Security shows audit failures, other logs critical events, errors and warnings.
* **Filters:** `level` (`critical,error,warning,information,verbose` or `all`), `id` (`41,1074`, `4700-4799`), `provider`, `since`/`until` (`2h`, or a time), `audit`, `field` (`Name=value` in EventData) and `text` (provider, fields, message). At most 20 terms.
* **Limits:** *EventLog › Max events* per page and *EventLog › Scan limit* per call; the answer says how far back it got.
* **Forwarded logs:** a ForwardedEvents record carries a tag (`1200@3f9a2c1b`), as each computer numbers its own. Copy it whole into `before_record` or `record`.
* **Security** needs the Event Log Readers group, or the app run as administrator. Analytic and Debug logs read oldest-first only and can't be searched.

#### Event log computers

`local` is the app's computer, built in, and the only one offered in *EventLog › Computers* until you change it (for the model and `/eventlog` alike). Edit's Password row there changes a runas password.

* **`host`** (required): the name or address (`localhost` is a loopback session).
* **`auth`**: `windows` (default, as you) or `runas`, with **`user`** (`DOMAIN\name`, `name@domain`, or `box\admin` for its own account) and **`passwordStore`** `file` or `credman` (`NeonSidekick/eventlog/<name>`). **`authMethod`**: `default`, `negotiate`, `kerberos` or `ntlm`.
* **`credential`**: another Credential Manager entry under the family's own `NeonSidekick/<family>/`. Its stored user must be the entry's `user` (or none), else nothing is sent.
* **`logs`**: the logs allowed, case ignored, `*` matching anything but `/` (`Microsoft-Windows-*/Operational`). Absent: all.
* **`detail`**: `redacted` (default) or `full` ([Who sees what](#who-sees-what)). **`description`**: for the model. An entry named `local` may set only `logs`, `detail` and `description`.

```json
{
  "computers": {
    "local": { "logs": ["Application", "System", "Setup", "Microsoft-Windows-*/Operational"] },
    "fs01": { "host": "fs01.corp.example", "description": "file server", "detail": "full" },
    "dc01": { "host": "dc01", "auth": "runas", "user": "CORP\\svc-logreader", "passwordStore": "credman", "logs": ["Security", "System", "Directory Service"] }
  }
}
```

**A remote computer needs** the "Remote Event Log Management" firewall rule on and the account in its Event Log Readers group (UAC filters a local administrator's network sign-in). `--eventlog-check <computer>` tests one.

**The admin files** (`eventlog.json`, `services.json`, `tasks.json`, `ad.json`):

* **An unknown key** (a typo such as `controlAction`) leaves the entry unused, its problem naming the key meant; one beside `computers` (`domains`) is listed and ignored. A name given twice (case and spaces aside) uses neither entry; a key given twice leaves it unused.
* **A profile's entry that can't be used** hides the home file's entry of that name, so a broken lock-down never falls back to a wider one. An offer whose entry is gone is dropped once the files read cleanly.
* **A refused `runas` password is held** for every family: not tried again this run (repeated tries can lock the account) until it's set again. A locked, disabled or expired account isn't held, so an unlock works at once.
* **A computer that stops answering** is refused for a while. A change can be stopped while it connects; once it begins, it is waited out.

#### Who sees what

* **`redacted`** hides secret-looking values: fields named like a password, secret, API, access, account or private key, token, credential, passphrase, PIN or connection string. Raw binary data shows as its length only.
* **In free text** it hides URL passwords, password switches and arguments (`password=…`, `-Password x`, `--api_key=…`, `/pass:x`, `-p x`, `net user`/`net use` passwords, `schtasks /RP`), keys in JSON or XML (`"password": "…"`, `<Password>…</Password>`), token parameters (`access_token=…`), `ConvertTo-SecureString … -AsPlainText`, `PSCredential`, `$password = '…'`, `Authorization:` headers, JWTs and PEM blocks.
  * The message is built from the hidden values, and `text` and `field` match only those; one whose values can't be matched is withheld, saying so. **It is best-effort:** no rule knows every secret in free text.
  * The same redaction covers service and task descriptions and command lines.
* **`full`** is read only by the main chat. Advisors always read redacted, and their recent lines name an event-log call, never its result. Out of any rule's reach: what the main model quotes, and saved sessions, so set `full` only where the events may go anywhere the conversation goes.
* **A `.evtx` file takes `local`'s detail, and no `logs` list applies to it:** a log exported from a `redacted` computer and read as a file is read under `local`'s detail.
* **Event text is untrusted:** any program can write an event. Messages and values are fenced as quoted data (`⟪ ⟫`), control characters replaced; an unregistered source says "source not registered: any program could have written this".

#### Event logs on a Mac

The same four tools read the Mac's own logs: the unified log and the report files. No remote computers, `runas` or `.evtx`.

| Log | What it is | Default window |
|---|---|---|
| `system` | The unified log. `level` is `fault`, `error`, `default`, `info`, `debug` or `all` (default `fault,error`); `process`, `pid`, `subsystem` (a prefix), `category`, `text` and `exclude_process` narrow it. | the last hour |
| `crashes` | Crash, jetsam and resource reports in `~/Library/Logs/DiagnosticReports` and `/Library/Logs/DiagnosticReports` (with `Retired`), by file name (`user:` or `system:` first when both hold it). `eventlog_event` shows the exception and the crashed thread's top 30 frames. A link or pipe is never read. | the last 7 days |
| `install` | `/var/log/install.log`: software installs and updates. | the last day |
| `<name>.logarchive` | A saved unified log in the working directory (`log collect` makes one), read like `system`. | the archive's last hour (before its newest entry) |

* **The unified log is vast,** so a read keeps to its window and *EventLog › Scan limit*, says how far back it got, and names a process that filled most of it (with the `exclude_process` to drop it). With `until` and no `since`, it's the hour (day, week) before `until`.
* **What's offered:** with `local` not offered in *EventLog › Computers*, only `.logarchive` folders are read. `local`'s `logs` in `eventlog.json` (`"logs": ["system"]`) limits the other three; `eventlog_logs` lists the rest as not offered.
* **Detail:** only the `local` entry applies; `redacted` (the default) also writes your home folder as `~` and hides other accounts' names in `/Users/…` paths. `crashes` and `install` ignore `level`, `subsystem` and `category`, and say so.
* **Permissions:** the unified log needs an administrator account, the system's report folder the `_analyticsusers` group (administrators are in it). A folder you can't read is named. `--eventlog-check local` tests them.

### Services

Under *Service tools*. Windows only ([MAC.md](MAC.md#what-works)). The model reads the services on the app's computer and the computers you offer. With *Service writes* it may start, stop or restart one, or change how it starts, asking you each time.

| Tool | Arguments | What it does |
|---|---|---|
| `service_list` | `computer?, state?, start?, filter?, drivers?, limit?, offset?` | A line per service: name, display name, state, process, a failure's exit code. `state` is `running`, `stopped` or `failed`; `start` is `automatic`, `delayed`, `manual` or `disabled`. |
| `service_info` | `name, computer?` | One service whole: state, start type, account, program, recovery actions, what it depends on and what depends on it. |
| `service_control` | `name, action, computer?` | `start`, `stop` or `restart`, after your yes; only the actions every offered readwrite computer allows. |
| `service_start_type` | `name, start_type, computer?` | `automatic`, `delayed`, `manual` or `disabled`, after your yes. Off in a new profile's Offered tab. |

* **A change passes these checks in order**, the first failure being the answer:
  * *Service writes* → `access` → the visible list → `control` → never a driver → the app's protected list → the computer's `protected` → `controlActions`.
  * Running dependents: a stop or restart names them and is refused (those outside the visible list counted, never named).
  * Your yes, showing the service, computer, account and full program path; the model's change is refused when the path is too long to show whole.
* **A restart** whose stop doesn't finish within 60 s, or that you stop waiting for, isn't started again, as the answer says. Headless and the bots never get the two changing tools.
* **Protected by the app, always** (started, never stopped, restarted or changed; a computer's `protected` only adds):
  * RPC and DCOM, the session manager, security accounts, the event log, WMI, the firewall and Defender, the Task Scheduler.
  * File sharing, Netlogon, DNS and DHCP clients, Remote Desktop, crypto and sign-in services, and a few more.
* **Rights:** reading needs nothing special on the app's computer; a change needs the app run as administrator, or rights on the service. Some services (RPC) hide their dependents from an unelevated account: `service_info` says so, and Windows refuses a stop that would break them.

```json
{
  "computers": {
    "local": { "access": "readwrite", "control": ["Spooler", "MyApp*"], "controlActions": ["start", "restart"] },
    "app01": { "host": "app01.corp.example", "description": "app server", "services": ["MSSQL*", "W3SVC", "MyApp*"],
      "access": "readwrite", "control": ["MyApp*"], "protected": ["MSSQL*"], "detail": "full" }
  }
}
```

The keys of `services.json` and `tasks.json`:

* **`host`**, **`auth`**, **`user`**, **`passwordStore`**, **`credential`**: as `eventlog.json`'s (`NeonSidekick/services/<name>`, `NeonSidekick/tasks/<name>`).
* **`access`**: `read` (default: nothing changed) or `readwrite`. **`control`**: what may be changed (`*` matches anything; absent: nothing).
* **`controlActions`**: the actions allowed (absent: all; `[]`: none), which the wizard always writes. Services: `start`, `stop`, `restart`, `start_type` (`restart` listed on its own). Tasks: `run`, `end`, `enable`, `disable`.
* **`detail`**: `redacted` (default: secret-like values in program paths and command lines hidden) or `full`, read only by the main chat. **`description`**: for the model.
* **Services' own:** `services` (the visible ones; absent: all) and `protected`. **Tasks' own:** `folders` (the visible ones; a pattern ending in `\` means that folder's own tasks) and `privileged`.
* `local` is the app's computer, built in and read-only until its entry says otherwise; it takes every key but the sign-in ones.

**A remote computer needs** an account with rights there and the "Remote Service Management" or "Remote Scheduled Tasks Management" firewall rule. UAC filters a local administrator's network sign-in, so use a domain account in its Administrators group. `--services-check <computer>` and `--tasks-check <computer>` test one ([COMMANDLINE.md](COMMANDLINE.md)).

### Scheduled tasks

Under *Task tools*. Windows only ([MAC.md](MAC.md#what-works)). The model reads the scheduled tasks on the app's computer and the computers you offer. With *Task writes* it may run, end, enable or disable one, asking you each time.

| Tool | Arguments | What it does |
|---|---|---|
| `task_list` | `computer?, folder?, recursive?, state?, filter?, include_microsoft?, limit?, offset?` | A line per task: path, state, last run and result, next run. Windows' own under `\Microsoft\` only with `include_microsoft`. |
| `task_info` | `path, computer?` | One task whole: triggers in words ("every week on Monday at 02:30"), actions, who it runs as and how, last result, time limit. |
| `task_control` | `path, action, computer?` | `run`, `end`, `enable` or `disable`, after your yes. Nothing is ever created, deleted or rewritten. |

* **The order of checks:** *Task writes* → `access` → `folders` → `control` → a task of Windows' own (only when a `control` pattern starting `\Microsoft\` matches it) → `controlActions` → **privileged** → your yes.
* **Privileged:** a task that runs as SYSTEM, a service account, a group, any account but the app's, or with highest privileges (or whose definition can't be read). Running, ending or enabling one needs the computer's `"privileged": true`; disabling doesn't.
* **A run's question** shows who it runs as, at what level, and every command line in full (never redacted: you decide on them); the model's run is refused when they're too long to show whole.
* **History:** `/tasks`' *history* button opens the runs on `/eventlog`, when Task Scheduler's *Enable All Tasks History* is on. Times are the computer's own clock.

### Active Directory

Under *Directory tools*. **Read-only:** the app's directory client holds no call that writes. The model looks up users, groups, computers and OUs in the domains you offer, and finds locked, expiring, stale and privileged accounts.

| Tool | Arguments | What it does |
|---|---|---|
| `ad_user` | `name, domain?` | A user's card: enabled, locked and when (and from which machine: lockout event 4740), bad passwords, password and account expiry, last sign-in, title, department, manager, reports, OU, flags, groups. |
| `ad_group` | `name, nested?, members?, limit?, to?, domain?` | A group's card (type, owner, mail, created, its own groups) and its members, direct or `nested`; `members` is `all`, `users`, `computers` or `groups`. |
| `ad_memberof` | `name, nested?, type?, compare?, limit?, to?, domain?` | Every group an account is in, direct or `nested` at any depth, each with the group it comes through. `compare` names a second account: the groups only one is in, and those both are. |
| `ad_computer` | `name, domain?` | A computer's or managed service account's card: OS, enabled, domain controller or not, last sign-in, machine password, OU, owner, groups. |
| `ad_find` | `kind, days?, words?, type?, field?, match?, ou?, limit?, scan_from?, to?, domain?` | A structured search; the kinds are below. |
| `ad_ou` | `ou?, limit?, to?, domain?` | The OU tree with descriptions, or one OU: owner, linked GPOs, and the objects directly in it, counted by kind. |
| `ad_domain` | `domain?` | Its domain controllers, functional levels, role holders, password and lockout policy, and the fine-grained policies this account may see. |

`ad_find`'s kinds:

| kind | What it finds | Takes |
|---|---|---|
| `name` | names (first, last, display or account) starting with each of `words`; users, groups and computers, or the one `type`. `match: contains` searches inside names, cn, mail, UPN and descriptions, slowly | `words`, `type`, `match`, `ou` |
| `field` | a `type`'s (user by default) `field` holding `words`: `department`, `title`, `company`, `office`, `description`; or starting with them: `first_name`, `last_name`, `middle_name`, `initials` | `words`, `field`, `type`, `match`, `ou` |
| `os` | computers whose operating system holds `words` | `words`, `ou` |
| `locked`, `disabled`, `password_never_expires` | users in that state | `ou` |
| `password_expiring` | passwords ending within `days` (14) | `days`, `ou` |
| `account_expiring` | accounts ending within `days` (30); the already expired listed separately | `days`, `ou` |
| `stale_users`, `stale_computers` | not signed in for `days` (90); the never-signed-in listed separately | `days`, `ou` |
| `created` | objects made in the last `days` (30): users, groups and computers, or the one `type` | `days`, `type`, `ou` |
| `privileged` | the members at any depth of the protected groups | — |
| `empty_groups` | groups with no members that are nobody's primary group and aren't system groups | `ou` |

* **Arguments:**
  * **`type`**: `user`, `group`, `computer`, `ou`, `contact` or `service` (a managed service account); a bare `name` search leaves the last three out. Users and contacts have every field, the rest only `description`. `ad_memberof` takes `user`, `group`, `computer` or `service`; without it, users are tried first, then groups, then computers and service accounts (by their exact names), and a note names any other kind that shares the name.
  * **`ou`**: a path (`Neon/Engineering`; a `/` in a name as `\/`, a `\` as `\\`), a DN or a name; one several OUs share is refused with their paths.
  * **Groups (`ad_memberof`):** direct is the account's `memberOf`, read whole past the server's 1,500-value range, plus its primary group. `nested` walks up through every group's own `memberOf`, distribution groups too, each with the group it comes through (`via`). A group in another domain is listed but not walked further, and a universal group held in another domain shows only when the DC is a global catalog. The user card's `groups` line stays the first 200 (nested security groups and direct distribution groups) and points here when it is cut or nested; a computer card with groups points here too. Groups are read under the domain itself, even when `baseDn` is an OU.
  * **Members:** `nested` lists members at any depth with the group they come through (`via`), primary-group members too, but not nested groups' members in another domain. Contacts, service accounts, foreign principals and unreadable ones show only under `members: all`.
  * **Not found:** `ad_user` and `ad_memberof` list close matches by how names start; open one from the card.
  * **Speed:** names and `first_name`/`last_name` match by start through the directory's indexes. `middle_name`, `initials` and `match: contains` read every object in scope, which is slow on a large domain.
  * **`to`** saves the whole list as a UTF-8 CSV at a new `.csv` path or folder in the working directory (named from the question, `ad-group-staff.csv`), formula-like cells guarded. Needs *File tools*, never in plan mode.
* **`privileged`**: Domain, Schema, Enterprise, Key and Enterprise Key Admins, Administrators, and the Account, Server, Print and Backup Operators and Replicator groups. Listed apart: objects marked `adminCount=1` that no protected group reaches now.
* **Caps:** a search stops at 1,000 entries (10,000 for a group's members, an account's groups and `to`), a call at 40 seconds, and says which cut it. Last sign-in can be about 14 days stale.
* **Never read:** passwords and their hashes, LAPS and BitLocker recovery values, managed and key credentials, certificates and photos.
* **`redacted`** (the default) also leaves out phones, addresses, employee numbers and home folders, and refuses `office`; `full` is the main chat's alone.
  * Names and the four name fields are matched on the server; names aren't free text.
  * Its free-text fields are redacted and matched here, never on the server. A free-text field or a `match: contains` name search reads up to 5,000 objects and says how many, with a `next:` (`scan_from`) to go on.

**Domains:** `domain` takes an offered entry's name or its DNS name; left out, `current` when offered, else the only one. **`current`** is the domain the app's computer is joined to, if any (built in, as you, Kerberos). Other domains go in `ad.json`:

```json
{
  "domains": {
    "corp": { "domain": "corp.example", "server": "dc01.corp.example", "description": "the office" },
    "lab": { "domain": "lab.example", "server": "localhost", "auth": "runas", "user": "LAB\\reader", "passwordStore": "credman" }
  }
}
```

* **`domain`** (required): its DNS name. **`server`**: a domain controller (default: the domain's name). **`baseDn`**: where to search (default: the domain); policy, roles and privileged accounts are always read domain-wide.
* **`tls`**: `true` for LDAPS on 636, the certificate checked against this computer's trust store; otherwise 389, signed and sealed.
* **`auth`**, **`user`**, **`passwordStore`** (`NeonSidekick/ad/<name>`), **`detail`**, **`description`**: as `eventlog.json`'s. Outside the domain, `runas` signs in with NTLM.
* **A refused `runas` password is held** ([The admin files](#event-log-computers)); a locked, disabled or expired account is named and isn't held.
* *Network tools reach* doesn't judge your configured domains. `--ad-check <domain>` tests one.

#### Active Directory on a Mac

The same tools, `/ad` and `--ad-check`, read-only as on Windows.

* **Kerberos only.** `windows` uses your default ticket: run `kinit you@CORP.EXAMPLE` first (`klist` shows it). `runas` takes `name@REALM`, the realm in capitals; a `DOMAIN\name` is refused only when used, so an `ad.json` shared with a PC still loads. Its password is a Keychain item (`NeonSidekick/ad/<name>`).
* **No `current`:** name each domain in `ad.json`. A DC is the `server` when given, else found in DNS (`_ldap._tcp.dc._msdcs.<domain>`, asked of the Mac's own resolver, so a VPN's DNS for its domain counts), else the domain's own name. Up to 8 DCs are tried in DNS's order, each but the last for 3 seconds.
* **Name the DC itself:** the sign-in asks for `ldap/<the name connected to>`, which an alias, `localhost`, an IP, or the domain's name when DNS lists no DCs doesn't have. Give `server` the DC's full name (a hosts entry can point it at another address).
* **Sealed:** on 389 always signed and sealed (a DC offering neither is refused); on LDAPS the DC's certificate must be trusted in the Keychain. A DC auditing unsigned binds (event 2889) logs these sealed ones too.
* **A `runas` ticket** goes in its own cache, which macOS may make the default when you have none (`klist -l`); `kdestroy -p <name@REALM>` removes it.
* **When a `runas` sign-in gets no ticket,** the app asks the DC's KDC (port 88) why, sending no password. Only a known account's refused password is held; nothing else is:
  * a locked, disabled or expired account, a clock over 5 minutes off yours, or an unknown account is named;
  * no answer names the KDC unreachable (also when a firewall blocks 88 but not 389);
  * a failure after the ticket is never held.
* **A test realm** with no DNS records needs its KDC in a `krb5.conf` named by `KRB5_CONFIG`: `[realms] LAB.NEON.TEST = { kdc = tcp/127.0.0.1:1088 }`.

### What the shell may not do while these are on

While *Service tools*, *Task tools*, *Directory tools* or *Event log tools* is on, *Shell › Police* (while *Shell › Police jurisdiction*'s Admin commands is on) refuses a `run_command` line, a script it runs, an `execute_code` script or a `process` write that would change one of them, before any approval, even when *Shell policy* is `yolo`.

* **Refused,** changing:
  * a service (`sc stop`, `net stop`, `Restart-Service`, a `ServiceController`'s `.Stop()`, WMI's `StopService`, its registry key…)
  * a task (`schtasks /run`, `Disable-ScheduledTask`, the `Schedule.Service` object…)
  * the directory (`Set-ADUser`, `Unlock-ADAccount`, `dsmod`, `ldapmodify`, a changing `net user … /domain`…)
  * the event logs (`wevtutil cl`, `Clear-EventLog`, `auditpol /set`, an account added to Event Log Readers…)
* **On a Mac also refused:**
  * `dscl` writing (`-create`, `-createpl`, `-delete`, `-passwd`, `-mcxset`…, with or without the dash) anywhere but the local node (`.`, `/Local/…`), or on a line naming `/Active Directory` or `/Search`.
  * `dscl` reading its commands from its input (no command, `< file`, `| dscl`).
  * `dsconfigad` with any option but `-show` and `-xml`.
  * `dseditgroup -o edit|create|delete` on a directory node.
* **Windows lines are also read as the shell reads them:** carets, backticks and quotes are taken off, and a PowerShell encoded command is decoded and judged. One that won't decode is refused.
* **Reading passes** (`sc query`, `Get-Service`, `schtasks /query`, `Get-ADUser`, `wevtutil qe`), as do lookups (`Get-Help`, `Get-Command`, `findstr`, `Select-String`…) and `-WhatIf`; changes go through the tools and your yes. Like the forbidden strings, it's a tripwire, not a sandbox.

## Databases

### How the database tools work

Six families: SQL Server, MySQL/MariaDB, PostgreSQL, Oracle, SQLite and DuckDB, each with its tab under `/tools` › Databases and its switch (*SQL tools*, *MySQL tools*, *PostgreSQL tools*, *Oracle tools*, *SQLite tools*, *DuckDB tools*). They only read unless you turn on [read-write mode](#read-write-mode).

**Reading** runs one statement behind three layers:

1. **The gate** passes only a single read statement (`SELECT`, or a `WITH` ending in one). A second statement, changes, locking reads and the engine's ways out (files, links to other servers, dynamic SQL) are refused before the server sees anything.
2. **The transaction** is read-only and always rolled back; for PostgreSQL, MySQL, SQLite, DuckDB and Oracle 23ai the whole session is read-only too. SQL Server's is an ordinary transaction, held only by the rollback.
3. **The account is the real guard.** Give the login read-only grants.

**One place per connection:** each connection reaches **one database** (Oracle: one schema, or the schemas its entry lists), nothing else on the server.

* No tool takes a database or lists the server's; for another, add a connection. A statement naming one (`payroll.dbo.salaries`), or the server's catalog (logins, sessions), is refused; rename an alias spelled like a database.
* When unsure, it refuses: a statement it can't read, or names it can't check against the server's list (cut short, or hidden from the login).
* A view, synonym or routine that reads another database can't be seen in the text: that stays the account's to guard.
* **Advisors** never get the database tools, nor see the main chat's database results.

Values go in as `params`. Results are cut at *SQL query result max chars*; `max_rows` is 1–100,000, the family's *… max rows* when left out.

#### Query results to a file

With *File tools* and `convert_to_xlsx` on, each `*_query` takes `to` and writes every row, up to 1,048,575, to a file in the working directory; the answer shows 5.

* **Formats:** `.xlsx` (a folder or a name with no extension makes a workbook; `sheet` adds or replaces one), `.csv`, `.json` (one array) or `.jsonl` (one object a line; `.ndjson` too). Another type, such as `.txt`, is refused.
* **Safe to open:** the read-only rules hold, and Esc or a failure writes nothing. A CSV's text that Excel would run as a formula (`=…`, `-abc`) starts with `'`; numbers are left as they are.
* **Values:** numbers keep every digit; dates are ISO; a CSV or JSON cell holds up to 1,048,576 characters. JSON tells NULL (`null`) from `''`, and writes json, jsonb and arrays as strings; a CSV writes NULL as an empty field and `''` as `""`.
* **UTC:** a PostgreSQL `timestamptz` or MySQL `TIMESTAMP` column is UTC: a workbook's header says so, a CSV or JSON value ends in `Z`.
* A CSV or JSON file already there is replaced only with `overwrite`.

#### Managing connections

* **The file:** `sql.json`, `mysql.json`, `sqlite.json`, `duckdb.json`, `postgres.json` or `oracle.json`. The home's (`%USERPROFILE%\.neonsidekick\configs\`, `~/.neonsidekick/configs/` on a Mac) serves every profile; the profile's (`…\profiles\<profile>\configs\`) wins a name clash. Comments and trailing commas are allowed.
* **The list:** *… connections* (*SQLite/DuckDB databases*) shows both files' entries, refused ones under **Skipped**. **Nothing is offered until you offer it** ([keys](INTERFACE.md#pane-keys)).
* **Actions:** **+ New** adds one; Enter opens Edit, Test, Offer or Hide, Duplicate, Rename, Move, Open the file and Delete.
* **Edit** is the wizard. Its test writes nothing: it signs in, warns when the account could change data, and names what else it could reach. Its Password row changes a password.
* **Delete** takes the entry out of its file, comments kept. Its password in Credential Manager (the Keychain on a Mac) goes too, unless another entry in any profile signs in with it; a `credential` you named always stays.
* **A shared password:** a new or renamed entry whose stored password another entry already uses shares it. The app says so and writes no password over it.
* **Built in:** `local` can be offered, edited and tested; `current` offered and tested. Neither is renamed, moved or copied; a file entry named `local` can be deleted, and the built-in returns.
* **Every server family's entry** also takes **`connectTimeoutSeconds`** (1–120, default 15), **`access`** (`read`, the default, or `readwrite`), **`passwordStore`** (`file` or `credman`) and **`description`** (for the model).
* **Passwords:** `passwordStore` `file` (default) encrypts a password typed into the file in place, for your Windows account, at the next read; `credman` keeps it in Windows Credential Manager as `NeonSidekick/<family>/<connection_name>` (`sql`, `mysql`, `postgres`, `oracle`). On a Mac both use the Keychain ([What differs](MAC.md#what-differs)).
  * A password the app saved goes only to its host: change the host by hand and the connection is refused until you set it again in Edit's Password row. A custom `credential`, which entries may share, isn't tied to a host; it must start `NeonSidekick/<family>/`, else it's listed as a problem and not offered.
  * After the server refuses a sign-in, that connection doesn't try again for 15 minutes, or until the password or entry changes, so the account isn't locked out.
* **Unknown keys** are refused, naming the nearest known one, as is a name or section given twice; the entry is listed with its problem and not offered.

#### Read-write mode

Changes go through each family's `_execute` tool, which needs **two keys**: the family's *… mode* `read-write` **and** the connection's `"access": "readwrite"` (SQLite and DuckDB have only the first), checked on every call. It is **never offered headless or in plan mode**.

1. **The kinds:** *… statements allowed* ticks which kinds may run; a statement needs every kind it does (a `WITH` that deletes and inserts needs both).

   | Kind | Statements |
   |---|---|
   | `data` | `INSERT`, `UPDATE`, `MERGE` (`REPLACE` in MySQL and SQLite), upserts, and `RETURNING`/`OUTPUT` (`OUTPUT … INTO` too) |
   | `delete` | `DELETE`, `TRUNCATE`, a `MERGE` that deletes; `REPLACE` in any form, which deletes the row it replaces; `ALTER TABLE … TRUNCATE` or `SWITCH` of a partition |
   | `create` | `CREATE TABLE`, `INDEX`, `VIEW`, `SEQUENCE` and the like; `SELECT … INTO` (SQL Server, PostgreSQL); SQLite's `TRIGGER` and `VIRTUAL TABLE`; DuckDB's `MACRO`, `TYPE` and `SCHEMA` |
   | `alter` | `ALTER`, `RENAME`, `COMMENT ON`; `CREATE OR REPLACE VIEW` needs `create` too |
   | `drop` | `DROP` of those, and of routines and triggers; an `ALTER` that drops a column, constraint or partition; SQL Server's `ALTER INDEX … DISABLE` and `DROP_EXISTING` |
   | `upkeep` | statistics and index upkeep (`UPDATE STATISTICS`, `ANALYZE`, `OPTIMIZE`, `VACUUM`, `REINDEX`, DuckDB's `CHECKPOINT`…) |
   | `procedures` | server databases: running code (`EXEC`, `CALL`, PostgreSQL's `DO`, an Oracle PL/SQL block), making or changing a procedure, function or trigger, and enabling or disabling one |
   | `pragma` | SQLite and DuckDB only: `PRAGMA` |
   | `read` | `SELECT` (and `VALUES`, `TABLE`, `EXPLAIN` where the engine has them): never asks, runs on the read-only path |

   In SQL Server a batch's lone first word reads as `EXEC` of it, so a typo there is a procedure call. A SQLite trigger also needs its body's kinds, and MariaDB's `ANALYZE UPDATE …` the kinds of the statement it runs.
2. **The gate:** one statement per call (a routine's body counts as one). Always refused, for example: transaction words, `SET`/`USE`, `GRANT`/`REVOKE`, users and roles, creating or dropping databases, dynamic SQL, file access (`BULK INSERT`, `LOAD DATA`, `COPY`, `ATTACH`) and links to other servers.
   * **Routines:** a body meets the same refusals. One the gate can't read is refused whatever is ticked: another language, a native library, a CLR assembly, a call spec or JavaScript (PostgreSQL bodies must be `sql` or `plpgsql`).
   * **Never changed:** who a routine runs as (`EXECUTE AS`, `SECURITY DEFINER`, `SQL SECURITY DEFINER`), server- or database-wide triggers (`ON ALL SERVER`, Oracle's `AFTER LOGON`), and row-level security.
3. **Your yes:** every change asks first, showing the statement and its parameters (`v` shows all): *Deny*, *Allow once*, or *Allow for this session* (that connection's server and database, or that file, until `/new`, `/clear` or a profile switch).
4. **The run** commits on its own; a failed, timed-out or canceled one changes nothing. Every attempt is logged with the connection, outcome, rows changed and the statement (secrets masked).
5. **The account is still the real guard.** Give a `readwrite` connection only the permissions you want used.

`--sql-check`, `--mysql-check`, `--sqlite-check`, `--duckdb-check`, `--postgres-check` and `--oracle-check` test a family against a real server or file ([COMMANDLINE.md](COMMANDLINE.md)).

#### The tools

Server families take a connection in `connection`, SQLite and DuckDB a database in `database` (a name or a file's path); either may be left out when there is only one.

| Tool | Arguments | What it does |
|---|---|---|
| `sql_connections` / `mysql_connections` / `postgres_connections` / `oracle_connections` | — | The named connections and what each holds, touching no server. |
| `sqlite_databases` | — | The named databases, and whether working-directory files may be named; opens nothing. |
| `duckdb_databases` | — | The same for DuckDB, and how to read the working directory's data files. |
| `postgres_schemas` | `connection?` | The schemas the account may use, with table counts and owners. |
| `sql_tables` / `postgres_tables` | `connection?, schema?, pattern?` | Tables and views as `schema.name`, with kind, rows and description; `pattern` may be a `LIKE` pattern. |
| `mysql_tables` / `oracle_tables` | `connection?, pattern?` | The same, as `database.name` (Oracle: `SCHEMA.NAME`). |
| `sqlite_tables` / `duckdb_tables` | `database?, pattern?` | Tables and views with their kind. |
| `sql_columns` / `postgres_columns` | `pattern, connection?, schema?` | Every column whose name matches (`%CustomerID`), with table, type and description. |
| `mysql_columns` / `oracle_columns` | `pattern, connection?` | The same. |
| `sql_describe` / `mysql_describe` / `oracle_describe` | `table, connection?` | One table or view: columns, keys, foreign keys both ways, indexes, CHECK constraints and triggers. |
| `postgres_describe` | `table, connection?, schema?` | The same, without triggers. |
| `sqlite_describe` / `duckdb_describe` | `table, database?` | Columns, foreign keys both ways, indexes and the `CREATE` statement. |
| `sql_relationships` / `mysql_relationships` / `oracle_relationships` | `connection?, table?` | Foreign-key join paths, all or touching one table. |
| `postgres_relationships` | `connection?, schema?, table?` | The same, for a schema or a table. |
| `sql_indexes` | `connection?, table?, schema?, missing?` | Indexes with columns, size and use (needs `VIEW SERVER STATE`); `missing` adds the optimizer's suggestions. |
| `mysql_indexes` / `oracle_indexes` | `connection?, table?` | Indexes with key columns, estimates, and use where readable. |
| `postgres_indexes` | `connection?, schema?, table?` | Indexes with their definition and scans. |
| `sql_query` / `mysql_query` / `postgres_query` / `oracle_query` | `sql, connection?, params?, max_rows?, to?, sheet?, overwrite?` | One read-only `SELECT`; `params` is an object of values (`{"id": 43659}`). `to` writes every row to a file ([Query results to a file](#query-results-to-a-file)). |
| `sqlite_query` | `sql, database?, params?, max_rows?, to?, sheet?, overwrite?` | One read-only `SELECT`, `WITH` or `VALUES`; `to` as above. |
| `duckdb_query` | `sql, database?, params?, max_rows?, to?, sheet?, overwrite?` | One read-only `SELECT` (or `FROM`, `DESCRIBE`, `SUMMARIZE`, `PIVOT`…), over a database, data files, or both; `to` as above. |
| `sql_explain` / `mysql_explain` / `postgres_explain` / `sqlite_explain` / `duckdb_explain` | `sql, connection?` (or `database?`), `params?` | How the database would run one read: its plan's steps and what to look at (big scans, sorts, missing indexes). Planned, never run (MySQL may compute a constant subquery while planning). |
| `sql_profile` / `mysql_profile` / `postgres_profile` / `oracle_profile` / `sqlite_profile` / `duckdb_profile` | `table, connection?` (or `database?`; Postgres `schema?`), `columns?, top?` | A table's data at a glance: its rows and, per column, nulls, distinct values, min, max and the `top` most common values (5; 0–10). Read-only; a big table is sampled (MySQL, SQLite: its first rows). |
| `sql_execute` / `mysql_execute` / `postgres_execute` / `oracle_execute` | `sql, connection?, params?, max_rows?` | [Read-write mode](#read-write-mode) only: one changing statement; answers with the rows changed and returned. |
| `sqlite_execute` / `duckdb_execute` | `sql, database?, params?, max_rows?, create?` | The same; `create: true` makes a new database file. |

### SQL Server

`sql.json`; no ODBC driver needed.

* **`server`**: `host`, `host,port` or `host\instance`. **`database`** (required): the one database it reaches.
* **`auth`**: `sql` (a SQL login: `user`, `password`), `windows` (your account) or `runas` (another account, `DOMAIN\name` or `name@domain`, its password used only to sign in). On a Mac both Windows sign-ins are Kerberos only ([SQL Server sign-in](MAC.md#sql-server-sign-in)), and `np:` servers can't be reached.
* **`encrypt`**: `strict`, `mandatory` (default) or `optional`; **`trustServerCertificate`**: `true` accepts a self-signed certificate.

```json
{
  "connections": {
    // SQL Auth: password encrypted in place after the first read
    "adventureworks": { "server": "127.0.0.1,1433", "database": "AdventureWorks2022", "auth": "sql", "user": "reader",
      "password": "type-password-here-once", "trustServerCertificate": true, "description": "Sample sales database" },
    // RunAs Auth: another account, its password in Windows Credential Manager
    "reports-admin": { "server": "sqlhost01.example.com,1453", "database": "Reports", "auth": "runas",
      "user": "CONTOSO\\svc-reader", "passwordStore": "credman" }
  }
}
```

* `params` binds `@name`. The gate is SQL Server's own parser; refused, for example: batches, `EXEC`, `INTO`, linked servers, `OPENROWSET`, locking hints (`WITH (UPDLOCK)`).
* Server-wide views and functions (`sys.databases`, `sys.dm_*`, logins) are refused; the database's own catalog (`sys.objects`, `INFORMATION_SCHEMA`) reads. CLR types (`geography`, `hierarchyid`) need `.ToString()`.
* `sql_explain` needs `SHOWPLAN` on the database (`GRANT SHOWPLAN TO reader`).

### MySQL and MariaDB

`mysql.json`; MySQL 8.0.16+ and MariaDB 10.2+.

* **`host`**, **`port`** (3306 by default), **`database`** (required), **`user`**.
* **`sslMode`**: `preferred` (when left out), `required`, `verify-ca`, `verify-full` or `none`; the wizard starts on `verify-full`. Only a checked certificate (`verify-ca`, `verify-full`) protects the password from a fake server; an unchecked one says so in `mysql_connections` and once a session.
* **`allowPublicKeyRetrieval`**: `true` only for a `caching_sha2_password` account without TLS (a man in the middle could supply its own key).

```json
{
  "connections": {
    "shop": { "host": "localhost", "database": "shop", "user": "shop_reader", "password": "type-password-here-once", "description": "The sample retail database" },
    "billing": { "host": "db01.example.com", "database": "billing", "user": "billing_ro", "passwordStore": "credman", "sslMode": "verify-full" }
  }
}
```

* Queries end with `LIMIT n`, and `params` binds `@name`.
* Refused, for example: executable comments (`/*! … */`), optimizer hints (`/*+ … */`), `INTO`, `LOAD_FILE`, `USE`, and `information_schema`, `performance_schema`, `mysql` and `sys` as qualifiers.
* A server whose own `sql_mode` reads strings differently is set back for the session; if that doesn't hold, nothing runs.
* In a `CREATE PROCEDURE` or `TRIGGER` body, a column or label named `begin` or `end` must be in backticks.

### PostgreSQL

`postgres.json`.

* **`host`**, **`port`** (5432 by default), **`database`** (required), **`user`**.
* **`schema`** or **`schemas`** (optional): holds the connection to that schema, or to those in search-path order. Without either, every schema of the database is open.
* **Under the lock**, other schemas, `information_schema` and `pg_*` schemas are refused, and also:
  * the catalog: `pg_*` relations and functions, `regclass` and its kin, `to_reg*`, `has_*_privilege` and `obj_description`, but for a few that describe only a value or the session (`pg_typeof`, `pg_backend_pid`, `pg_size_pretty`…). Write your own `pg_notes` table as `schema.pg_notes`.
  * `CASCADE` (it reaches dependents anywhere), another schema named after `SCHEMA` (`DROP SCHEMA`, `SET SCHEMA`), another schema's sequence named as text, and upkeep with no table named (`VACUUM`, `REINDEX DATABASE`).
* **`sslMode`**: `prefer` (when left out), `require`, `verify-ca`, `verify-full` or `disable`; the wizard starts on `verify-full`, and an unchecked certificate says so in `postgres_connections` and once a session. A server asking for the password in clear text is refused, whatever the mode.

```json
{
  "connections": {
    "shop": { "host": "localhost", "database": "shop", "user": "shop_reader", "password": "type-password-here-once", "description": "The sample retail database" },
    "billing": { "host": "db01.example.com", "database": "billing", "schema": "invoices", "user": "billing_ro", "passwordStore": "credman", "sslMode": "verify-full" },
    "orders": { "host": "db01.example.com", "database": "erp", "schemas": ["sales", "public"], "user": "erp_ro", "passwordStore": "credman", "sslMode": "verify-full" }
  }
}
```

* Queries end with `LIMIT n`, and `params` binds `@name`; positional `$1` is refused.
* Refused in queries, for example: `COPY`, `DO`, `dblink`, functions that reach files or other backends, and server-wide views (`pg_database`, `pg_roles`, `pg_stat_activity`).
* The wizard warns of a superuser role but doesn't refuse it. Every role can connect to a new database unless `CONNECT` is revoked from `PUBLIC`; the test names the databases it could reach.

### Oracle

`oracle.json`; no Oracle Client needed. A connection is held to **one schema**, or the schemas it lists, rather than a database.

* **`dataSource`**: EZConnect `host:port/service` (`localhost:1521/FREEPDB1`) or a whole `(DESCRIPTION=…)`.
* **`schema`** or **`schemas`**: the one or ones it is held to (default: the user's own). With a list, the first is current; name the others' tables `OE.ORDERS`.
* **Oracle's own schemas** (`SYS`, `XDB`…) are refused in `schemas` and in the wizard.
* **`user`**: the database user. `SYS` (and any `AS SYSDBA` sign-in) is refused: Oracle doesn't hold SYS to a read-only transaction.

```json
{
  "connections": {
    "hr": { "dataSource": "localhost:1521/FREEPDB1", "user": "hr_reader", "password": "type-password-here-once", "schema": "HR" },
    "hr_oe": { "dataSource": "localhost:1521/FREEPDB1", "user": "hr_reader", "passwordStore": "credman", "schemas": ["HR", "OE"] },
    "ledger": { "dataSource": "(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=dbhost01.example.com)(PORT=1521))(CONNECT_DATA=(SERVICE_NAME=LEDGER)))",
      "user": "ledger_ro", "passwordStore": "credman" }
  }
}
```

* Queries end with `FETCH FIRST n ROWS ONLY` and no `;`, and `params` binds `:name`. `oracle_execute` answers with the rows changed only, refuses `RETURNING … INTO`, and counts a PL/SQL block as one statement.
* On 23ai and later the session itself is read-only for reads, so the server refuses any write. Give the account `SELECT` grants (or `ALTER USER … READ ONLY` on 23ai).
* Refused, for example: `FOR UPDATE`, database links, `UTL_HTTP`/`UTL_FILE`/`DBMS_SQL`/`DBMS_METADATA`, `CONTAINERS()`, and whole-database views (`ALL_*`, `DBA_*`, `CDB_*`, `V$`, `UNIFIED_AUDIT_TRAIL`); `USER_*` views work.
* A server version the app can't read is refused rather than read without the session layer.
* A CLOB or BLOB shows its start and length; object types (`SDO_GEOMETRY`, `XMLTYPE`) need converting to text.
* There is no `oracle_explain`: `EXPLAIN PLAN` writes a table, which the read-only session refuses.

### SQLite

The SQLite tools read database **files**: no server, no password. Changes need only *SQLite mode*.

* **A database** is a name from `sqlite.json` (a relative `path` counts from that file's `configs` folder) or, with *SQLite sandbox files* on, any file in the working directory.
* Edit in *SQLite databases* tests one by opening it read-only.

```json
{ "databases": { "chinook": { "path": "D:\\data\\chinook.db", "description": "The music store sample" } } }
```

* `params` binds `@name`, `:name`, `$name` or `#name`; positional `?` is refused.
* **Reading** opens the file read-only, whatever the mode; a statement past *SQLite query timeout*, or stopped with Esc, is interrupted.
* **Always refused:** `ATTACH`/`DETACH`, `VACUUM INTO`, `writable_schema`, `sqlite_dbpage`, `load_extension()`, setting `schema_version`, and the pragmas that reach the whole app (`soft_heap_limit`, `hard_heap_limit`, `temp_store_directory`, `data_store_directory`).
* **The rest of the app keeps out** while *SQLite tools* is on:
  * The shell police refuses a command or script that reaches SQLite, while *Shell › Police jurisdiction*'s Database commands is on.
  * The file tools never change a database file: one ending `.db`, `.db3`, `.sqlite`, `.sqlite3`, `.s3db`, `.sl3`, `.sl2` or `.sqlitedb`, any file that starts as a SQLite database, their journals, or one `sqlite.json` names. Nor do they delete or move a folder holding one. Reading and copying one still work.
* **Creating a database:** `create: true` needs `create` ticked and *SQLite sandbox files* on; the file ends `.db`, `.sqlite`, `.sqlite3` or `.db3`, in an existing folder of the working directory. If the statement fails, the file is removed.

### DuckDB

The DuckDB tools read DuckDB database **files** and the CSV, Parquet and JSON files of the working directory: no server, no password. Changes need only *DuckDB mode*.

* **A database** is a name from `duckdb.json` (a relative `path` counts from that file's `configs` folder) or, with *DuckDB sandbox files* on, any DuckDB file in the working directory. Leave `database` out to query data files alone.
* Edit in *DuckDB databases* tests one by opening it read-only.

```json
{ "databases": { "lake": { "path": "D:\\data\\lake.duckdb", "description": "Sales history" } } }
```

* **Data files** are read by path (`FROM 'data/sales.csv'`) or with a reader (`read_csv`, `read_parquet`, `read_json`, `read_text`, `read_blob`). A pattern works inside a reader and within one folder (`read_csv('data/*.csv')`); `**` is refused.
* `duckdb_profile` takes a data file's path as its `table` (`data/sales.csv`), one file at a time.
* **Only the working directory's files**, and only while *DuckDB sandbox files* is on. A path outside it, or a link leading out, is refused; so is a quoted table name that reads like a file and names none.
* `params` binds `$name`; positional `?` and `$1` are refused.
* **Reading** opens the file read-only, whatever the mode; a statement past *DuckDB query timeout*, or stopped with Esc, is interrupted.
* **DuckDB's own folder rule** holds every file it opens to the working directory, even from a view or macro stored in a database file, which the app's path check never sees.
* **Nothing is ever installed or loaded**: no extension, no secret, no setting changed. A query may use up to a quarter of the computer's memory and 10 GB of temporary disk space.
* **Always refused:** `ATTACH`/`DETACH`, `COPY`, `EXPORT`/`IMPORT`, `INSTALL`/`LOAD`, `SET`, SQL handed over as text (`query()`, `PREPARE`), `glob()`, and moving a sequence in a read.
* **The rest of the app keeps out** while *DuckDB tools* is on:
  * The shell police refuses a command or script that reaches DuckDB, while *Shell › Police jurisdiction*'s Database commands is on.
  * The file tools never change a DuckDB file: one ending `.duckdb` or `.ddb`, any file that starts as a DuckDB database, its `.wal`, or one `duckdb.json` names. Reading and copying one still work.
* **Creating a database:** `create: true` needs `create` ticked and *DuckDB sandbox files* on; the file ends `.duckdb` or `.ddb`, in an existing folder of the working directory. If the statement fails, the file is removed. Load a data file with `CREATE TABLE t AS SELECT * FROM 'data.csv'`.

## Devices

### Camera

Under *Camera tools*. Not offered headless, or when the embedded model can't see pictures. On a Mac it needs macOS 14+ and your terminal's camera permission ([MAC.md](MAC.md#install-and-first-run)).

| Tool | Arguments | What it does |
|---|---|---|
| `camera_capture` | `prompt` | Shows the model's request ("Hold the label up"), then waits for you to take the photo or allow it (*Camera › Shutter*). Saved in the profile's `images\camera` folder. |

* A declined photo isn't asked for again that turn. See also [Camera](COMMANDS.md#camera).

### Screen

Under *Screen tools*. Not offered headless, or when the embedded model can't see pictures. On a Mac it needs macOS 14+ and your terminal's Screen Recording permission ([MAC.md](MAC.md#install-and-first-run)).

| Tool | Arguments | What it does |
|---|---|---|
| `screen_capture` | `target?, prompt` | Captures a monitor, every monitor or a window ([Screen capture](COMMANDS.md#screen-capture)), asking first per *Screen › Policy*. Saved in the profile's `images\screen` folder. |
| `screen_list` | — | The monitors and windows with their targets; titles and sizes only. |

* A denied capture isn't asked for again that turn.

### Monitors

Under *Monitor tools*. Windows only ([MAC.md](MAC.md#what-works)): the layout through Windows, each monitor's input over DDC/CI.

* **Changes ask first,** on the pane (and the Web UI's page), naming the monitor and the input or layout. Never offered headless or without a pane.
* **Switching away may drop the screen:** a monitor on another source can leave this PC's desktop until its buttons or the other machine bring it back.
* **Off the desktop:** on an NVIDIA card its tab still reads and switches its input, sending nothing else. Switching to this PC's input also runs Extend all (other monitors off the desktop come back, a Duplicate ends).
* **The last screen:** the question warns when no other monitor would still show this PC, judged by each monitor's *This PC's input*, else the cable (HDMI on a DisplayPort cable, or the reverse, is another input). Only you set that pick, on the pane or with `/monitors <monitor> pc`; the model reads it in `monitor_list`.
* **Limits:** a monitor that doesn't answer DDC/CI on another input, or answers with no input (0x00), counts as showing this PC. Picture-by-picture may read as another input.
* **Hardware text** (names, the capabilities string) is cleaned of hidden characters; the raw capabilities string never reaches the model.

| Tool | Arguments | What it does |
|---|---|---|
| `monitor_list` | — | The layout and any monitor on another input, then each monitor: number, name, connector, on the desktop or not, primary, mode, current input and inputs. |
| `monitor_input` | `monitor, input` | Switches a monitor's input: a name, a standard name (`HDMI-1`) or a code in hex. A code the monitor doesn't list is still sent, and the result says so. |
| `monitor_layout` | `action, monitor?` | `extend`, `duplicate`, `only` or `primary`; the last two need `monitor`. |
| `monitor_setup` | `action, setup?` | `list` the saved setups, or `use` one (or `back`, every monitor to this PC), asking first. Plan mode only lists. |

### Printing

Under *Print tools*. `/print` and these tools print on any installed printer; *Print › Policy* decides whether `print_file` asks first, and Esc cancels a print.

* **Drawn by the app:** text and code as a listing, Markdown formatted, a picture (PNG, JPEG, GIF, WebP, BMP) on one page; each page headed with the file's name and *page N of M*.
* **Anything else on Windows** (a PDF, an Office file) goes to its own program on the default printer, with no choice of printer, copies, pages or landscape. On a Mac: [What differs](MAC.md#what-differs).

| Tool | Arguments | What it does |
|---|---|---|
| `list_printers` | — | The printers, marking the system's default and *Print › Default printer*. |
| `print_file` | `path, printer?, copies?, pages?, landscape?` | Prints a working-directory file on a printer (else *Print › Default printer*, else the default), 1–10 copies, pages like `1-3,5`. |

#### Making PDFs

`/pdf` and `convert_to_pdf` make a PDF in the working directory.

* **Sources:** Markdown (pictures from the working directory only), text and code, a picture (PNG, JPEG, GIF, WebP, BMP or SVG; convert HEIC or TIFF with `image_edit` first), an HTML file (scripts removed), or a web page (when *Web › Browser network mode* allows it).
  * A PDF, or an address serving one, is refused, pointing to `read_pdf`, `pdf_edit`, `web_fetch` or `download_file`.
* **Pages:** US Letter by default (`paper` `a4` or `legal`), portrait unless `landscape`, over an HTML file's own size; a web page keeps its layout. A PDF over 100 MB is not kept.
* **What a print reaches:** a web page only its own host, at the address *Web › Browser network mode* approved (a redirect, frame or picture elsewhere prints missing); a file's page no network.
  * A page behind a bot check goes to [the Browser window](#the-browser-window), which prints the page you let through, not held this way.
* **The engine** (*PDF engine*): Edge, Chrome, Brave or (on a Mac) Chromium. Without one, Microsoft Print to PDF draws Markdown, text and pictures in black and white (Windows only).
* **Output:** beside the source (`example.com-intro.pdf` for a page; a `.neon/` plan or audit at the top of the working folder) under a free name, or `to`, which replaces a PDF only with `overwrite`.

## Home

### Home Assistant

Under *Home Assistant tools*, with *HomeAssistant › URL* and *HomeAssistant › API key* (a long-lived token). [The home bar](INTERFACE.md#the-home-bar) lets you control the home yourself with just the URL and key. No server yet? [Home Assistant with Docker](DOCKER_HOMEASSISTANT_WIN_MAC.md).

* **Names, not ids:** "the den", "kitchen and hallway" or "all"; a room uses its group light if it has one. An ambiguous name comes back as a question.
* *HomeAssistant › Action policy* decides what runs unasked; under `ask` only safe services do.
* **Camera pictures** are a read, so `ha_camera` runs under every policy, but never for an advisor or a model that reads no pictures. A camera's token and signed links are left out of `ha_states`.

| Tool | Arguments | What it does |
|---|---|---|
| `ha_overview` | — | Lights on per room, media players, temperatures, motion, low batteries (under 20%), to-do lists and scenes. |
| `ha_states` | `query?, domain?, area?` | Entities narrowed by words, domain and room (at most 80); an exact id gives every attribute. |
| `ha_history` | `entity, hours?` | One entity's states over the last 1–336 hours (24 by default). |
| `ha_camera` | `target?` | A camera's still for the model, kept in `home-cameras` under the profile's `images` folder. Ring's own integration sends the latest recording's picture (none without one); ring-mqtt's `_snapshot` cameras a recent one. |
| `ha_lights` | `target, action?, brightness_pct?, color_name?, color_temp_kelvin?, transition?` | `on` (default), `off` or `toggle`, with brightness, a color or white (1500–9000 K) and a 0–300 s fade. |
| `ha_scene` | `scene, transition?` | Activates a scene by name or id. |
| `ha_media` | `action, target?, volume_pct?, source?` | Power, volume, mute, `source` (by name or prefix), play, pause, stop, next and previous for a media player. |
| `ha_todo` | `action, item?, list?` | `list`, `add`, `complete` or `remove` to-do items; `list` runs under every policy. Off in a new profile. |
| `ha_call_service` | `domain, service, entity?, data?` | Any other service (`button.press`, `script.turn_on`), under the policy. |
| `ha_assist` | `text` | Hands a sentence to Home Assistant's Assist agent; refused under `off`. Under `ask` it shows the whole sentence for your yes (`conversation.process` in the safe services skips asking). |

* **`ha_assist` when it asks** refuses a sentence over 200 characters, or with a line break or an invisible character, since the question must show it whole.
* **Home text is untrusted:** entity and list names, states, attributes, history, to-do items and Assist's replies reach the model fenced (`⟪ ⟫`), since integrations and anyone in the household write them; `/ha` shows them bare.

### Shopping list

Under *Shopping tools*. One list per profile and any number of stores, in the profile's `db\shopping\shopping.db`. The list sorts itself into the active store's walking order, ticked lines last.

* **Layout facts:** a store learns where a product, brand or category is (`Aisle 7`, `Dairy`); a guess is marked `(guess)` until you confirm it.
* **Reference documents:** guides and floor maps go in `db\shopping\reference\<store>` (PDFs, `.md`, `.txt`, pictures), indexed when needed (`/shopping reindex` rereads them).
* **Never a file:** while these tools are offered, `write_file`, `patch_file`, `copy`, `move`, `vault_write` and `vault_move` won't write a file or note named as a shopping or grocery list (`Groceries.md`), pointing to `shopping_add`. `/shopping export` still writes; an old list file can be read or deleted.

| Tool | Arguments | What it does |
|---|---|---|
| `shopping_list` | `store?` | The list in walking order, with ticked lines and likely duplicates. |
| `shopping_add` | `items, store?` | Adds lines (`"2 soy milk"`); a name already there gets the quantity added. |
| `shopping_check` | `items, checked?` | Ticks (or unticks) lines, by name or number. |
| `shopping_remove` | `items` | Takes lines off the list. |
| `shopping_clear` | `all?` | Removes the ticked lines; `all` empties the whole list, only after your yes. |
| `shopping_locate` | `term, store?` | Where a product would go and why, with matching reference lines. |
| `shopping_reference` | `query?, file?, page?, picture?, reread?, store?` | Searches, lists or reads a page of the store's reference documents; `reread` indexes them again. |
| `shopping_place` | `term, kind?, location?, section?, source?, note?, forget?, store?` | Records or forgets where a product, brand or category is; `source` is `user`, `reference` or `guess`. |
| `shopping_stores` | `store?` | The stores, the active one marked, and one store's layout. |
| `shopping_layout` | `action, name, to?, section?, walk?, notes?, store?` | Adds, activates or renames a store; changes its sections, locations and walking order. |
| `shopping_recent` | `limit?` | What you bought before and isn't on the list, most often first. |

## Set elsewhere

These tools are switched from `/settings` or `/skills`, not `/tools`.

### Memory

Under *Memory mode*.

| Tool | Arguments | What it does |
|---|---|---|
| `save_memory` | `text`, `here` | Saves one lasting fact about you, known in every later session; `here` keeps a fact about the project to this folder. A fact kept for another folder, saved without `here`, then applies everywhere. Not offered while *Memory mode* is `read-only`. |
| `recall_memory` | — | Everything remembered, oldest first: the memories for everywhere and this folder's, not another folder's or those turned off on the `/memory` pane. Called at the start of every conversation. |

### Advisors

Under *Advisors enabled*. Advisors are other profiles of this home, each in a role you give it, or one from a template ([SETTINGS.md](SETTINGS.md#advisors)); `/advisor` asks one yourself ([COMMANDS.md](COMMANDS.md#advisor)).

| Tool | Arguments | What it does |
|---|---|---|
| `neon_advisor` | `advisor, question, context?` | Asks one advisor that's on, by profile or role, on its own server and model; it may use this chat's read-only tools for up to *Advisors › Max tool iterations* round trips. |

* Each advisor's description goes into `neon_advisor`'s description, so the model knows when to ask which one.
* Offered while an advisor is listed; in plan mode the model consults fitting advisors before presenting a plan. Each advisor keeps one thread per conversation; during a gap review or code audit pass it answers without it.
* An advisor on the Claude Code server runs its own `claude` process, until the conversation ends or this chat's server or model changes.
* An answer drawn from web pages reaches the model fenced (`⟪ ⟫`).

### Plan

Offered only in [plan mode](COMMANDS.md#plan-mode).

| Tool | Arguments | What it does |
|---|---|---|
| `present_plan` | `title, name?, markdown, verify?, final?, gaps?, checked?, minor?` | Saves the plan as `.neon/plans/<name>.md` (revisions overwrite it), prints it and asks for your approval. `verify` and `final` are its check commands, kept in its header. |
| `present_audit` | `findings?, retract?, revise?, minor?, questions?, covered?, checked?, summary?` | Records a code audit pass in its report (`.neon/audits/<name>.md`), which the app writes. At most 20 findings a call; with nothing new, `checked` is required. A retracted finding comes back only with `reopen`. |

* The header's `status` is `draft`, `approved`, `canceled`, `done` or `incomplete`. A revision without `verify` or `final` keeps the file's; empty clears one. Headless, the plan is saved and `/plan approve` starts it.
* In a gap review (`/plan gaps`), `gaps` lists what a revision closed; an empty `gaps` ends the review. Each gap starts with `[high]`, `[medium]` or `[low]`, logged only. A pruned stub sent back as `markdown` is refused.
* A gap review takes one `present_plan` call a pass: a second is refused, and the next pass reviews the saved revision.
* Pictures in the conversation are saved beside the plan (`ref-1.png`…) under `## References`; a step names the ones it needs.
* **An audit finding** must name a file read this session, quoting evidence within 5 lines of its line; its text is redacted. A duplicate of an open finding is refused; one of a settled finding reopens it.

### Ralph loop

Offered only in a [Ralph loop](COMMANDS.md#ralph-loop)'s pass, beside every other tool. A pass with no checkpoint, which no one watches, doesn't get the tools that change a computer and ask first (services, tasks, monitors, MCP tools that would ask).

| Tool | Arguments | What it does |
|---|---|---|
| `finish_step` | `outcome, summary, verified?, notes?, learned?, substeps?` | Reports the pass once: `done`, `partial`, `blocked` or `split` (2–6 `substeps`, a `By hand:` check kept on one). `notes` go to the next pass, `learned` to every later one. |
| `step_verdict` | `verdict, reason` | Offered only to the review after a pass: it judges the step `pass`, `fail` or `needs_user` (you're asked), in one sentence. |

### Project notes

Offered only during [`/code init`](COMMANDS.md#project-notes), at the PC or on the Web UI page.

| Tool | Arguments | What it does |
|---|---|---|
| `present_project_notes` | `content` | Shows the draft of the working folder's notes file and asks you: Write, View, Revise or Cancel. The app writes the file, and only after Write. |

* Over 16,000 characters, blank, or a pruned stub is refused before anything is shown. One answer a run: after Write or Cancel, another call shows nothing.

## MCP servers

Under *MCP servers enabled*. An MCP (Model Context Protocol) server is an outside program that offers the model more tools.

* Each connected server is a tool group, its tools named `<server>__<tool>` (`gateway__get_current_time`). `/mcp` switches servers and single tools.
* Servers connect in the background (🔌 on the lower rule); a reply started meanwhile gets those already connected.
* **A server that drops** reconnects once at its next call, or on Enter at its `/mcp` row. A call cut off by the drop is sent again only if the server marks it read-only and not destructive.
* A server's changed tool list applies from your next message.
* **Server text is untrusted:** each text a tool returns reaches the model fenced (`⟪ ⟫`); a failed call starts `Error:`. A server's tool descriptions aren't fenced: trusting a server is your choice in `mcp.json`.
* **Pictures a tool returns** (a browser screenshot, say) reach a model that sees pictures, at most four a call, and show in the transcript and the Web UI. A model that can't see them gets a note instead.
* **A server that refuses pictures** gets the request again without them, and the model gets none for the rest of the session.
* **Saved sessions leave those pictures out** unless *MCP keep in sessions* is on ([SETTINGS.md](SETTINGS.md#mcp-servers-mcp)): a screenshot can hold anything on the page.
* **Resources in a result:** an embedded text reaches the model fenced, cut at 32,000 characters; a resource link or any other file is named, never fetched on its own.
* **Calls ask first** (Deny, Allow once, Allow for this session) unless the server marks the tool read-only and not destructive. An allow lasts until `/new`, `/clear`, `/resume`, a profile switch, or a change to that server's settings.
* **A server you don't fully trust:** its marks are its own word, so give it `"ask": "always"` (in `mcp.json`, or `a` on `/mcp` › Servers) and `"instructions": false`. `"never"` asks none; every call that asks is logged.
* **`mcp_read`** lists and reads the resources a connected server publishes (pages, files, records), and follows the links tools return. It's offered while a server has resources, and asks only for a server whose `ask` is `always`.
* **Advisors never get `mcp_read`** or any MCP tool: what they read would go to the advisor's provider.
* **Headless** refuses a call that asks unless the run has `--allow mcp`, or `--allow mcp:<server>` ([HEADLESS.md](HEADLESS.md#when-a-command-is-refused)).
* **Tokens are encrypted** in place for your Windows user ([on a Mac](MAC.md#setup)) when the app next starts or connects its servers (a `/mcp` reload too). That covers a plain `env` or `headers` value named with a word like `TOKEN`, `SECRET`, `PASSWORD`, `AUTH`, `CREDENTIAL` or `COOKIE`, or ending in `KEY`, a URL with a password, and `oauth.clientSecret`.
* **Where a token goes:** `args` and `url` aren't encrypted, so put a token in `env` (a `command` server) or `headers` (a `url` server). A pre-registered app's secret goes in `oauth.clientSecret`.
* **Signing in** (Linear, Notion and other hosted servers): one that wants a sign-in reads `needs sign-in` on `/mcp` › Servers; `s` or Enter opens it in your browser. Nothing is registered until you ask.
* **The sign-in opens only `https` pages,** or `http` on this computer, and returns to `http://127.0.0.1:8766/callback` (`oauth.redirectPort` changes it).
* **A server with a key of its own** (an `Authorization` header, another key header, or a key in its address) never signs in; its 401 reads as failed, and an `oauth` block beside it is ignored, with a log line.
* **A sign-in that runs out mid-session** turns the row back to `needs sign-in`, and the call fails, asking you to sign in again. The browser never opens on its own.
* **Sign-ins are kept encrypted** for your Windows user ([on a Mac](MAC.md#setup)) in the profile's `configs/mcp-tokens.json`, out of the settings zip and out of the model's reach.
* **Signing out** (`s` on a signed-in server) forgets the sign-in on this computer only; to cut the app off, remove NeonSidekick from your account's connected apps.
* **A server with no self-registration** needs an app you register there first, with the redirect address above: give its `clientId` (and `clientSecret`, if any) in `"oauth"`.
* **`${NAME}`** (or `${NAME:-default}`) in `command`, `args`, `env`, `url` or `headers` is filled from your environment when the server starts, never with a variable the app [keeps from children](ENVIRONMENT.md). One in `url` or `headers` sends that value to the server; an unset one goes as written, with a warning.
* **What encrypting costs:** once a token is encrypted, or with `ask` or `instructions` set, the file may not paste back into Claude Desktop. `/settings export` carries a token only to the same user on the same computer.
* **Server notes:** what a server says about using its tools reaches the model fenced, at most 2,000 characters a server and 6,000 in all, as hints that never override your rules. `"instructions": false` leaves a server's out.
* **`mcp.json`** (`/mcp`'s **edit** rows open it) takes Claude Desktop's and Claude Code's shape, so a block copied from them works. A server has a `command` (with `args`, `env`, `cwd`) or a `url` (with `headers`), never both:

```json
{
  "mcpServers": {
    "gateway": { "command": "docker", "args": ["mcp", "gateway", "run"] },
    "notes": { "url": "https://mcp.example.com/mcp", "headers": { "Authorization": "Bearer <token>" }, "ask": "writes" },
    "linear": { "url": "https://mcp.linear.app/mcp" },
    "tracker": { "url": "https://mcp.example.org/mcp", "oauth": { "clientId": "<id>", "scopes": ["read"], "redirectPort": 8766 } }
  }
}
```

## Known issues

* **The metasearch's challenges:** DuckDuckGo's JavaScript challenge hasn't been seen live, only against test pages.
* **Bing's empty page:** Bing answered every nonsense query with hits, so its page with no results hasn't been seen.
* **An event too large to read:** a remote event too large for one reply even alone is stepped over and noted; untried against a real host.
* **Remote `runas`** (event logs, services, scheduled tasks) is untried against a real second machine; the app's own computer and `localhost` work.
* **A remote task's times:** `task_list`'s last and next run are the remote computer's clock, unlabeled; whether in its zone or UTC is unchecked on a second machine.
* **A wrong `runas` password on a remote event log** may come back as access denied; the answer names both.
* **Gemma 4 on vLLM or SGLang:** its reasoning choices (`none` and `on`) come from its template; untried on a running server.
* **YouTube:** `seek` and `volume` on a paused video answer with the old value; the change happens, and the next answer shows it.
* **YouTube search without a key** reads YouTube's results page, and can stop working when YouTube changes it; a key makes it dependable.
* **Bot-checked downloads:** a site that ties its clearance to the browser's connection may still refuse a download after the Browser window passed its check.
* **The camera pane:** "The camera is opening…" stays until the next key after the camera is on.
* **A monitor off the desktop** has been reached only on a desktop NVIDIA card with direct cables, not a laptop's GPU, a dock or a hub.
* **The Web UI's floating buttons** above a phone's keyboard can only be checked by hand on a phone.
* **Oracle before 23ai:** a `SELECT` calling a function declared `PRAGMA AUTONOMOUS_TRANSACTION` commits what it writes, past the read-only transaction and the rollback. Give the account no such function, or use 23ai.
* **Large cells in MySQL and PostgreSQL** are read whole before being cut to the answer's size; SQL Server and Oracle read only what they show.
* **SQLite's `ON CONFLICT REPLACE`:** an `INSERT` into a table declared that way replaces rows with only `data` ticked; the gate sees the statement, not the table.
* **A hosted MCP server that ends its session** has been tried only against the app's in-process test server, not a real one.
* **MCP sign-ins** have been tried against the app's in-process test service; Linear and Notion are still to be checked by hand.
* **A server that accepts only client metadata documents** for its sign-in, with no self-registration, needs `oauth.clientId`: the app publishes no such document.
* **A sign-in server without PKCE S256** in its metadata can't be signed in to: the MCP library refuses it.
* **A self-hosted server whose sign-in page is plain `http` on another computer** can't be signed in to: the app opens only `https` sign-in pages.
* **SQL Server `runas` on another machine:** a dropped session the SQL Server driver reconnects, and the sign-in hold against a real domain account, are untried on a second machine.
* **Shell › Isolation** is a test: which toolchains need *Shell › Isolation folders*, and whether it holds with the Windows Firewall service off, are unproven.
* **Hard links under isolation:** a file in the working directory hard-linked to a file elsewhere shares its permissions, so isolation's entry reaches every name it has.
* **`/claude` under isolation** still reads the project's `CLAUDE.md`, which an isolated command can write on Windows.
* **Isolation inside another program's job:** when the app itself runs in a job (some terminals and launchers), isolated commands run without the extra desktop and clipboard limits.
