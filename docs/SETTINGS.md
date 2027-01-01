# Settings & menus

Every setting on the `/settings`, `/skills`, `/tools` and `/mcp` panes, its default, and what `/usage` shows of the system prompt. Keys, bars and windows are in [Using the app](INTERFACE.md), the basics in the [README](../README.md#getting-started).

* In the app, a pane's highlighted row explains itself, and the model's `neon_help` answers questions about any setting.
* One-launch overrides: [Environment variables](ENVIRONMENT.md). Paths use Windows' `\`; on a Mac read `/`.

## Contents

- [Panes](#panes)
- [App settings (`/settings`)](#app-settings-settings):
  - [Client](#client): [Interface](#interface), [Model](#model), [Sessions](#sessions), [WebUI](#webui), [Voice](#voice), [Layout](#layout), [Mentions](#mentions)
  - [Local](#local): [Embedded](#embedded), [Endpoints](#endpoints), [Docker](#docker), [Sampling](#sampling)
  - [Frontier](#frontier): [Anthropic](#anthropic), [OpenAI](#openai), [Gemini](#gemini), [OpenRouter](#openrouter)
  - [Agents](#agents): [Advisors](#advisors), [Plans](#plans), [Botchat](#botchat)
- [Skills settings (`/skills`)](#skills-settings-skills): Offered, Reflection, Options, and managing skills
- [Tools settings (`/tools`)](#tools-settings-tools): Offered · [Core](#core) · [Files](#files) · [Apps](#apps) · [Admin](#admin) · [Databases](#databases) · [Devices](#devices) · [Home](#home)
- [MCP servers (`/mcp`)](#mcp-servers-mcp)
- [Custom commands (`/commands`)](#custom-commands-commands)
- [System prompt (`/usage`)](#system-prompt-usage)

## Panes

* `/settings`: the app, the LLM, voice, the header, the menus, the bars and the mentions (Client), the servers you run (Local), the hosted APIs and Claude (Frontier), advisors, and the gap review, code audit and Ralph loop (Agents).
* `/skills`: agent skills and self-reflection. `/tools`: the model's tools, by the tabs below. `/mcp`: external MCP servers. `/commands`: your custom commands.
* `/usage`: LLM usage statistics (tok/s, time to first token…), what fills the context, and a read-only view of what the model is sent; no settings.

## App settings (`/settings`)

### Client

#### Interface

| Setting | What it does | Default |
|---|---|---|
| Profile | Switches profile for this run, or adds one from the picker's top row; each has its own settings, persona, memory, skills and sessions. | `neon` |
| Working directory (cwd) | The folder the file and GitLib tools work in. Enter opens the [folder picker](INTERFACE.md#folder-picker); `/cwd <path>` sets one. | empty (the profile's `files\` folder) |
| Memory mode | Each conversation opens with the memories unless `off`. `read-write`: the model also saves them. `read-only`: it never saves one. `off`: none. `/memory remember` saves in every mode. | `read-only` |
| Theme | One of sixty-eight built-in themes, dark and light, or your own ([Custom themes](COMMANDS.md#custom-themes)). A change redraws the latest turns in it (`/sessions` has the rest); a light one wants *Themed background* on, or a light terminal. | `cyberpunk` |
| Themed background | The terminal takes the theme's background, text and cursor colors while the app runs. | on |
| Themed external windows | The [app's own windows](INTERFACE.md#the-apps-windows) wear the theme; off, they stay black. | on |
| Gradient rules | The rules around the input line and pane headings shade along the theme's gradient, and so do the Web UI's lines while *WebUI › Theme* is on. Solid themes and a theme's own `paneRule` stay flat. | on |
| Welcome splash | What shows under the banner at startup until your first line: `image`, `robot` or `off` ([The welcome splash](INTERFACE.md#the-welcome-splash)). | `off` |
| Model avatar | The profile's emoji, leading its replies, `/botchat` lines and the window title. Enter (or `/avatar model`) opens the [avatar picker](INTERFACE.md#the-avatar-picker). | 🤖 |
| User avatar | Your emoji, leading your lines in place of `›`. Enter opens the [picker](INTERFACE.md#the-avatar-picker); 🚫 goes back to `›`. | 🙊 |
| Message history | Saves the ↑/↓ history (newest 100 lines, the Web UI's too) in `sessions.db`, except a private conversation's. Off deletes it at the next profile load; `/clear history` empties it. | on |
| Command typo intercept | A command typed without its slash (`clear`), or with extra ones, asks *Did you mean /clear?* first. | on |
| Show /exit in autocomplete | Lists `/exit` in the `/` list; typed in full it works either way. | off |
| Input ghost | Dim text on the empty input row: `/help`, `/settings` and a few more commands, others each time it shows (plan mode's line in plan mode). The Web UI's message box has its own, with the commands it can run. Off keeps both clean. | on |
| Clear button | A dim ✕ before the ☺ while there's a draft; a click clears it, as Esc does (↑ brings it back). While a reply runs it clears the draft and the reply runs on. | on |
| Emoji picker | A dim ☺ at the input row's right end; a click opens the emoji picker, while a reply runs too. Ctrl+J opens it too, shown or not (not on a Mac). | off |
| MIDI input | Runs the commands and actions your MIDI buttons are bound to ([the MIDI pane](INTERFACE.md#the-midi-pane)), even with the terminal in the background. Only bound devices are opened. | off |
| Queue mode | `automatic`: a message sent during a reply waits in `/queue` and goes when it ends. `manual`: each waits for `➤ send` (`s`), `/queue send` or the Web UI's *Send now*, the page's messages too. `off`: no list. | `automatic` |
| Queue cancel mode | A canceled reply's queue: `hold` keeps it until your next message (a Web UI message too; the page's **Resume** sends it), `drain` sends the next at once, `empty` drops it (a message already sent with ➤ send still goes). | `hold` |
| User line style | Your sent line, here and on the Web UI's Chat tab: `quiet` (plain), `slab` (on a faint fill) or `bold` (in the user color). | `bold` |
| Paste preview lines | Lines of a long paste shown dim under its `[📋 #n]` placeholder (0–200). | 25 |
| Show markdown | Renders replies as Markdown, with code highlighted. A single line break starts a new line, here, on the Web UI and in `/print`, `/pdf` and `/docx reply`. | on |
| Show thinking | Streams thinking as a dim block, folded to one line when the answer starts (click it, Ctrl+O or `/expand`). Thinking is never spoken or logged. | off |
| Show command output | Streams a running command's last lines, or a background one's while the model waits on it, folded to `▸ ⌸ N lines of output` when it ends. [`/process`](COMMANDS.md) shows output live either way. | off |
| Show thumbnails | `off`, or the thumbnails' size in columns × rows: `tiny` 32×8, `small` 48×12, `medium` 64×16, `large` 80×20, `xlarge` 96×24, or `fullsize`. For pictures you send, a tool fetches or makes, or `/botchat` and `/comfy imagine` draw; `/view` and the 📹 camera chip show theirs either way. | `small` |
| Reply footer | A dim line under each reply: time, tokens, speed, tool calls, model, and a tool's time from 2 s (not counting time you spent answering; PC only). | off |
| Web footer | A dim 📚 line under a reply listing the pages and files it read and its searches, as links; also on the Web UI and in loaded sessions. | off |
| Tool collapse count | A run of more tool calls than this folds to one summary line (0–100; 0 never folds). | 2 |
| Code collapse count | A finished code block longer than this folds to its label (0–100; 0 never folds). Needs *Interface › Show markdown*. | 20 |
| Show file diffs | A file edit shows its diff under its line, added lines on green, removed on red. The model's result is the same. | on |
| Edit diff max lines | The most rows of an edit's diff shown (0–500; 0 shows the header line alone). | 10 |
| Diff collapse count | A diff longer than this folds once its tool run ends (0–500; 0 never folds). | 10 |
| Check for updates at start | Asks GitHub for a newer release at each start, sending nothing about you, and shows a line and the 📦 marker. Off, nothing is asked; [`/update`](COMMANDS.md#updating) still works. | on |

To open a folded block or diff: click it, Ctrl+O, **⤡** or `/expand`.

#### Model

| Setting | What it does | Default |
|---|---|---|
| One local model | An embedded load or a local server's connect stops the chosen Docker containers (Windows only); picking another server unloads the embedded model. Off: both keep running; on again, the next connect stops them. | on |
| Server | The server in use: an endpoint's URL (`http://127.0.0.1:1234/v1`), `embedded` or `docker:<container>`. Enter opens the `/server` picker. Empty: the app asks your saved servers, then you pick at startup. | empty |
| Model ID | The model the server runs. Enter picks from the server's list; *(first listed)* clears it, taking the first the server lists. `/model <id>` sets one by name. | empty (first listed) |
| Reasoning | How hard the model thinks (`/reasoning`): `none`, `low`, `medium`, `high`, `xhigh`, or only what the model has, such as `none` and `on`. A saved level it lacks goes out as the nearest one. | `none` |
| Offer tools | Whether the model gets any tools; off for chat templates with no tool role. A change starts a new conversation. | on |
| Max tool iterations | Tool round trips one message may make (1–10000). | 10000 |
| Request timeout | The longest one HTTP request may take (up to 3600). | 3,600 seconds |
| Turn timeout | The longest one whole turn may take, tool calls included (up to 21600). | 21,600 seconds |
| Context length | The context window in tokens, for the usage percentage; 0 takes the server's. A smaller window the server names in an error is kept for that server and model until this setting or the server's own window changes. | 0 (the server's) |
| Mid-turn usage | The status bar's usage during a reply: `estimate` (live) or `last-known` (the last finished request's). | `estimate` |
| Turns kept | User turns the model sees before the oldest drop off (1–500). `auto` keeps all while auto compact can run, else 24. | `auto` |
| Preserve thinking | Sends earlier turns' thinking back to the model and asks its template to keep it; costs context. Local servers only. | off |
| Auto compact | How full the context may get before the next message compacts it (50–99, or off); `/compact auto <n\|off>` sets it. It and the mid-reply check leave room for a reply as large as the largest so far (or the plan file), at most a quarter of the window. | 90 % |
| Compact end-turn | `/compact`: `summary` folds older turns into a summary the model writes; `prune` swaps bulky tool results and long arguments for stubs. Both first stub a plan's earlier revisions and reads. | `summary` |
| Compact mid-turn | When tool calls reach the auto-compact share mid-reply, or the server says too long: `compact` (prune, summarize), `prune` (stub), `stop` (end the turn) or `off`. Near the window's end, older turns (pictures too) are pruned, then the newest results cut. | `compact` |
| Compact keep recent | Recent user turns a compact keeps word for word (0–24). | 2 |
| Compact show summary | After a compact, shows the summary (or pruned results) and how many messages were kept. | off |
| Max images | The most pictures one request carries, a PDF counting as one (0–500; 0 is no cap). The oldest leave first (`view_image` can show one again); a PDF keeps its text. | 20 |
| Max images size | The most megabytes of pictures and PDFs one request carries, or one message attaches (0–1000; 0 is no cap). The oldest leave first. Gemini takes 16 at most. | 24 MB |
| Fun verbs | The spinner shows a random verb in place of `thinking` / `writing`. | off |

#### Sessions

| Setting | What it does | Default |
|---|---|---|
| Session logging | Saves every turn to the profile's `sessions.db`, for `/sessions` to list, search and restore; never a [private conversation](INTERFACE.md#private-conversations)'s. Each reply's figures go with it, for `/usage`'s all-time records and a restored conversation's trend and totals. | on |
| Save thinking | Saves each reply's thinking, so a resumed session can send it back under *Model › Preserve thinking*. | off |
| Retention | Deletes older sessions at startup (0–3650; 0 keeps them forever), with their file checkpoints, so those turns can't be undone. A profile.json that can't be read keeps every session. | 365 days |
| Naming mode | `model-written` asks the model for a title after the first turn; `first-line` uses your first line. | `model-written` |
| Show name | Titles shown above the input row and the Web UI's message box: `all`, `model-written` (written by the model or you) or `none`. | `model-written` |
| Tab title | What the terminal tab names: `profile`, `profile-session` (`🤖 neon · HELLO`) or `session` (`🤖 HELLO`). Without a name above the input row, the profile. | `profile` |
| Private at start | Every conversation starts [private](INTERFACE.md#private-conversations). `--private` and `NEONSIDEKICK_PRIVATE` set it for one run. | off |
| Private pictures | At a private conversation's end: `ask` whether to keep or delete its pictures and phone PDFs, `keep` them, or `delete` them for good (favorites stay). After a crash, at the next start ([INTERFACE](INTERFACE.md#private-conversations)). | `ask` |
| Private deletes | What the model's `delete` and `vault_delete` do in a private conversation: `ask` first (headless uses the bin), `bin` as usual, or `delete` for good. A change takes effect at the next private conversation, `/clear` and `/new` included. | `ask` |
| Private learning | Lets reflection learn skills and the model save memories in a private conversation. | off |

#### WebUI

A browser front end for this profile, on this computer or (with *Reach* `lan` or Tailscale Serve) a phone: the chat (with voice), Home Assistant, the shopping list and Video. Each tab shows only while its own setting below is on ([the Web UI](INTERFACE.md#web-ui)).

| Setting | What it does | Default |
|---|---|---|
| Web UI | Serves this profile's pages; `/webui` shows the sign-in link. A profile switch follows the new profile's settings. Refused while a reply runs. The model has no tool that turns it on or changes it; it only plays YouTube on the Video tab when *YouTube › Open links in* is `webui-window`. | off |
| Port | The TCP port (1024–65535); one in use or reserved keeps it off with a notice. A change signs browsers out, and [Tailscale Serve](INTERFACE.md#https-through-tailscale-serve) needs its command again. | 8765 |
| Reach | `local` (this computer, and what a proxy on it forwards, such as Tailscale Serve) or `lan` (your home network and Tailscale tailnet). Either way, a browser signs in with `/webui`'s link. | `local` |
| HTTPS address | `auto` (or empty) offers Tailscale Serve's address (Windows only; on a Mac, type it), `off` none (and no **Set up HTTPS** tab in `/webui`), or your proxy's `https://host[:port]`. `/webui browser` opens there when it answers. Its link holds the token: type only an address that reaches this computer. | `auto` |
| Sign-in mode | How `/webui browser` and a double-click on `/webui`'s link or QR code sign your default browser in: `one-time-link` (good once, for a minute, so history keeps no token) or `url-with-token` (the usual link, which history may keep). See [Web UI](INTERFACE.md#web-ui). | `one-time-link` |
| Commands | Chat tab: lets the page run the slash commands that work from a phone ([Commands from the page](INTERFACE.md#commands-from-the-page)). Off, it only sends messages. | off |
| Connection notes | Chat tab: the page's dropdown shows the `%` and `^` connections' server and database, not just names. The chat shows what the model says either way. | off |
| Bot check | Chat tab: the page shows a running bot check live and your taps and typing go into it ([A bot check from the page](INTERFACE.md#a-bot-check-from-the-page)). Off: only the allow question and *Give up*. | off |
| Theme | Dresses the pages in the profile's theme, following a `/theme` at once; your lines and review lines take the terminal's colors. Off, they keep their own look. | on |
| Chat | Shows the Chat tab: transcript, message line and the app's questions. Off, the page opens on another [tab](INTERFACE.md#web-ui), with no voice; the PC is unchanged. | on |
| Voice | Chat tab: 🎤 to speak a message and 🔊 to hear replies on the page ([Voice](INTERFACE.md#voice)). While the Chat tab is on, the PC downloads and loads the voice models for it, even with its own voice off. | off |
| Home | Shows the [Home tab](INTERFACE.md#the-home-tab) and lets it act. Unlocking, opening a garage, gate or door, and disarming still ask; `/ha` in the chat follows *Commands*. | off |
| Shopping | Shows the Shopping tab: add, tick, change, place and remove lines, and change the store. `/shopping` at the PC is unchanged. | off |
| Video | Shows the [Video tab](INTERFACE.md#the-video-tab) (macOS 14+ on a Mac): it plays videos started there and keeps the saved list. Off, `webui-window` (either setting) plays in the PC's video window. | off |

#### Voice

Speech output sets up in the background (🔈 on the lower rule); replies are text only until it's ready. Voice input does too (🎙️).

| Setting | What it does | Default |
|---|---|---|
| TTS output | Reads replies aloud (`/tts`); never code blocks or tables. | off |
| TTS source | `in-process` runs Kokoro inside the app (downloaded on first use); `http` uses a Kokoro-FastAPI server. | `in-process` |
| TTS URL | The Kokoro-FastAPI base URL (`http://localhost:8880/v1`), for `http`. | empty |
| TTS voice preview | The voice pickers speak the highlighted voice. | on |
| TTS voice preset | Sets voice, second voice, mix and speed at once. Built in: `amanda`, `neon`, `richard`, `hunter`, `larry`, `jack`, `willow` ([Voice presets](COMMANDS.md#voice-presets)). | `neon` |
| TTS voice | The Kokoro voice. | `af_heart` |
| TTS voice 2 | A second voice blended in; `(none)` for the first alone. | `am_eric` |
| TTS voice mix | The first voice's share of the blend (0–100). | 80 % |
| TTS speed | How fast the voice speaks (0.5–2.0). | 1.2 |
| STT input | Turns the microphone on: the push-to-talk key records a message (`/stt`). On a Mac, macOS asks once whether your terminal may use it. | off |
| STT destination | `chat` sends what you say to the model; `draft` puts it on the input line to edit (`/stt destination`). | `chat` |
| STT push-to-talk key | `F1`–`F8`, `Insert`, `Home`, `End`, `PageUp` or `PageDown` (`/stt pttkey`). | `F4` |
| STT Whisper model | `ggml-tiny.en.bin`, `ggml-base.en.bin` or `ggml-small.en.bin` (downloaded on first use). | `ggml-base.en.bin` |
| STT wake | Saying the wake phrase at the idle line starts listening (`/stt wake`). | off |
| STT wake phrase | One to three words; also the interrupt phrase. | `hey neon` |
| STT Vosk model | The wake-word model: `vosk-model-small-en-us-0.15`, `vosk-model-en-us-0.22-lgraph` or `vosk-model-small-en-in-0.4`. | `vosk-model-small-en-us-0.15` |
| STT interrupt | Saying the wake phrase while a reply is spoken cuts it short and listens (`/stt interrupt`). | off |
| STT interrupt echo guard | Ignores the assistant's own voice saying something close to the wake phrase (50–100; 100 is the exact phrase only). | 100 % |
| STT interrupt hold | How long the phrase must hold before it counts (0–2000). | 200 ms |

#### Layout

The banner at the top, under **Header**, the menus' height, under **Menus**, the bars under the input line, under **Bars**, and their order, under **Order**.

| Setting | What it does | Default |
|---|---|---|
| Show header | The banner at startup and after `/clear`, `/splash`, `/theme` and a profile switch. `/header` flips it. | on |
| Working directory in header | Shows the working directory at the right of the banner's title line. | off |
| Menus max height | How much of the window a pane may take: `half`, `three-quarters` or `full`. Longer lists scroll. | `full` |
| Hints bar | `auto` (its own bar over the status bar while there is a hint, held until the next send), `always`, or `off` (hints share the status bar). See [The hints bar](INTERFACE.md#the-hints-bar). | `auto` |
| Status bar | The status bar's sections, order and sides. Enter opens the [checklist](INTERFACE.md#bar-checklists); see [The status bar](INTERFACE.md#the-status-bar). | `default`: every section but Working directory; Usage, KV cache, Model and Working directory pinned right |
| Tool bar | The toolbar's icons, order and sides: Enter (or `/toolbar edit`) opens [the checklist](INTERFACE.md#the-toolbar), whose [**bar:**](INTERFACE.md#bar-checklists) hides it. | Settings, Profile, Web UI, Tools, Skills, Commands, Usage, Memory, Prompts, Ask, Shell policy, Shell police, Shell isolation, Shell isolation network, Files, Web, Advisors, UNC, HuggingFace, path (20 of 52), with five dividers |
| Performance bar | Its meters and places: Enter (or `/perfbar edit`) opens the checklist. **look:** (Alt+L) or `/perfbar text`, `gauge` or `led` picks the look ([The performance bar](INTERFACE.md#the-performance-bar)); [**bar:**](INTERFACE.md#bar-checklists) (Alt+H) hides or shows it. | CPU, RAM, GPU, VRAM, CTX, TOKS, TTFT, `led` |
| Home bar | Home Assistant rooms and devices, and the shopping list's 🛒, as chips on their own row. Enter (or `/homebar edit`) opens the [picker](INTERFACE.md#the-home-bar); [**bar:**](INTERFACE.md#bar-checklists) hides or shows it. | off |
| Toolbar order | The order of the five bars under the input line. Enter opens the list; Shift+↑/↓ moves a bar. | `default` (hints bar, status bar, toolbar, performance bar, home bar) |

#### Mentions

What the input line lists as you type a sign and part of a name, here and in the Web UI's message box. Turn one off and its sign is plain text.

| Setting | What it does | Default |
|---|---|---|
| @ files | `@` lists the working directory's files and folders; a pick writes `@path`. Paths after a command (`/read`, `/view`) complete either way. The Web UI's list also needs *File tools*. | on |
| @ folder pick | Picking a folder from the `@` list or a command's paths: `remain` opens it in the list; `apply` writes it and closes the list. | `remain` |
| # skills | `#` lists the skills; a pick writes `#name`. Needs *Agent skills* and *Model › Offer tools*. | on |
| $ tools | `$` lists the tools the next turn offers; a pick writes `$name`. Needs *Model › Offer tools*. | on |
| % databases | `%` lists the offered databases of every type whose tools are on; a pick writes `%name`. | on |
| ^ UNC shares | `^` lists the offered shares; a pick writes `^name`. Needs *UNC tools*. | on |
| \* ComfyUI workflows | `*` lists the offered workflows; a pick writes `*name`. Needs *ComfyUI tools*, its URL and an offered workflow. | on |

### Local

The servers you run: embedded models, OpenAI-compatible servers and Docker containers.

#### Embedded

A model the app downloads and runs itself on llama.cpp's `llama-server`, on Windows x64 and Apple Silicon Macs.

* **Install:** *Install and use* on a model's page downloads it in the background (📥 on the lower rule; a double-click opens `/downloads`), then switches to it; *Install only* stays put. A second one queues behind it.
* **From `/hf`:** Alt+I on a quant in no catalog reviews and installs it into your catalog; it then wears 🤗 here and reads `hf` in `/server`'s band. *Remove* keeps its row, *Forget* drops it.
* **Switch:** needs *Embedded servers enabled*; Connect a model's *Download an embedded model* turns it on as your model's download starts (at once when it's installed already). While it's off, `/downloads` shows ▶ on a paused download but says to turn it on first.
* **Use:** `/server` and the startup picker list an **Embedded** row per installed model; `/model` picks between them.
* **Loading:** the status bar shows `🦙 loading <model>`; Esc, Ctrl+C or a double-click on the spinner cancels.
* **Each row:** the name, quantization, size and state (`installed`, `download`, `partial · 42%`, `update` when the catalog has replaced the file), the context it got at its last load with these settings, else an estimate (`~`) (installed models), a fit mark for this GPU alone (`✅` fits, `⚠️` small context only, `🚫` won't fit, `🐢` partly on the CPU), then ⚡ a drafter, 👁️ images, 🛠️ tool calls, ⛓️‍💥 uncensored, 🤗 installed from `/hf`.
* **Layout** (here, on `/server` and on `/hf`'s Files tab): one control row above the rows, *Embedded KV cache* and *Embedded VRAM budget* (not on `/server`) then the filter buttons (two rows in a narrow window). Below the rows, a legend of the marks shown and the GPU's size. `/server` has the size on the Embedded heading and says the highlighted model's marks in the details box.
* **Buttons** filter by size (any, `fits` when the GPU is read, up to 8 GB, up to 16 GB) and installed or not, sort by name or size, and filter by drafter. While the catalog holds an uncensored build, one more steps through 🌗 all, ⛓️‍💥 uncensored and ⛓️ aligned. Typing filters the rows; the model in use is marked. Keys: [Pane keys](INTERFACE.md#pane-keys).
* **The catalog opens on `fits`** when the GPU is read, or on `any` when the model in use isn't marked ✅ or ⚠️, so its row shows. It opens on aligned, or on uncensored when that is the model in use. The marks follow *Embedded KV cache*.

The catalog, one row per model; the pane lists each build with its size.

* **An id's suffix** is the quantization: none is UD-Q4_K_XL; `-q2`, `-q3`, `-q5`, `-q6`, `-q8` are UD-Q2_K_XL, UD-Q3_K_XL, UD-Q5_K_XL, UD-Q6_K_XL, UD-Q8_K_XL; `-bf16` is BF16; `-qat` is a QAT build at UD-Q4_K_XL.
* **Builds:** the quantized ones are Unsloth's, the NVFP4 one esatapedico's. Uncensored builds come from `/hf`.

| Model | Ids | Download | Drafter |
|---|---|---|---|
| Gemma 4 E2B | `gemma-4-e2b`, `-q5`, `-q6`, `-q8`, `-bf16` | 4.3–10.4 GB | MTP (file) |
| Gemma 4 E4B | `gemma-4-e4b`, `-q5`, `-q6`, `-q8`, `-bf16`, `-qat` | 5.3–16.1 GB | MTP (file) |
| Gemma 4 12B | `gemma-4-12b`, `-q5`, `-q6`, `-bf16`, `-qat` | 7.1–24.5 GB | MTP (file) |
| Gemma 4 26B A4B | `gemma-4-26b-a4b`, `-q5`, `-q6`, `-qat` | 15.7–25 GB | MTP (file) |
| Gemma 4 31B | `gemma-4-31b`, `-q2`, `-q3`, `-q5`, `-qat` | 13.5–23.6 GB | MTP (file) |
| Muse Glimmer 30B | `muse-glimmer-30b`, `-q5` | 19.6–25.5 GB | DFlash (file) |
| Qwen3.8 27B | `qwen3.8-27b`, `-q5`, `-q6` | 18.5–26.2 GB | MTP (built in) |
| Qwen3.8 27B NVFP4 (esatapedico) | `qwen3.8-27b-nvfp4-` and `very-low`, `compact-low`, `low`, `medium`, `mid-high`, `high`, `very-high` or `highest` | 15.8–24.1 GB | MTP (built in) |
| Qwen4 35B A3B | `qwen4-35b-a3b`, `-q2`, `-q3` | 29–37.6 GB | DFlash (file) |

**Drafter:** **MTP (file)** is a small file downloaded with the model; **MTP (built in)** is in the model's weights; **DFlash (file)** is a separate drafter file.

| Setting | What it does | Default |
|---|---|---|
| Embedded servers enabled | Offers the embedded models; off, `/server` lists none, a running one stops and installed models stay on disk. Connect a model turns it on, and a plain `/profile reset` keeps it with an embedded URL. | off |
| Embedded catalog | The embedded models; `/catalog` opens them directly. Enter opens a model's page: *Use now* and *Remove* when installed, *Install and use* or *Install only* when not; `/hf` opens the same page. | — |
| Embedded download mode | `parallel` fetches each file over 8 connections (about twice as fast); `single` uses one. | `parallel` |
| Embedded warm-up | After each load, reads the next message's system prompt and tools ahead (🫖 on the lower rule; a double-click cancels it), so the first reply starts sooner. A message sent meanwhile waits for it; [not in headless runs](HEADLESS.md#flags-in-headless-runs). | on |
| Embedded idle sleep | Puts the embedded model to sleep, and any extra server a bot or an advisor started, after this many idle minutes (0–1440; 0 is off): its memory is freed, and the next use loads it again. [Ctrl+Alt+Z](INTERFACE.md#keyboard-shortcuts) works with it off too. One parked behind another server waits for `/server`; [not in headless runs](HEADLESS.md#flags-in-headless-runs). | `off` |
| Embedded context length | The context window in tokens: 0 (**fit**) is the largest that fits on the GPU within *Embedded VRAM budget*, else 512–1,048,576, held to the model's own window. | 0 (fit) |
| Embedded KV cache | How precisely the context is held: `fit 32k` to `fit 256k` pick the most precise cache that holds that much on this GPU (with *Embedded context length* set, that length); `16-bit` (llama.cpp's default), `8-bit` (half the memory, as fast) or `4-bit` (a quarter; can cost quality on long contexts). The row shows what `fit` picked and why. A change restarts the server; `/hf` can compare other values without saving. | `fit 128k` |
| Embedded backend | The llama.cpp build: `auto` (CUDA with NVIDIA driver 580+, else Vulkan, else CPU), `cuda`, `vulkan` or `cpu`. On a Mac, `auto` and `metal` both pick Metal. | `auto` |
| Embedded VRAM only | Keeps the whole model on the GPU: if any lands in system RAM, the server stops and says what to lower. On Windows, no copy of the model file stays in RAM. Refused on the CPU backend. | on |
| Embedded VRAM budget | How full the GPU may get (other programs count): `fit` (95 %, lowered by itself by up to 1 GiB after a spill under *Embedded VRAM only*, what worked remembered per model), `off` (llama.cpp leaves 1 GiB free) or 10–99 %. It shrinks the context first, then moves layers to the CPU (much slower). A change restarts the server. | `fit` |
| Embedded GPU layers | Layers on the GPU: `auto` (as many as free VRAM holds) or a number (0 runs on the CPU); once loaded, the count too (`53 of 65`). Unused under *Embedded VRAM only*, the way to put every layer on the GPU. | `auto` |
| Embedded CPU layers | The running model's layers left in system memory, read at its load (`12 of 65`); blank before one. Shown only, and hidden while *Embedded VRAM only* is on. | none: shown only |
| Embedded vision | Loads the vision projector so the model reads images (about 1 GB more for most). Off, images sent to it are refused. | on |
| Embedded drafter | Drafts tokens ahead and checks them, for faster replies with the same text. Turn it off if a model misbehaves. | on |

* **NVFP4 builds** need the CUDA backend on an NVIDIA Blackwell GPU (RTX 50 series or newer); a Mac's catalog leaves them out.
* **Downloads** are checked against Hugging Face's SHA-256; a stopped one resumes when you pick the model again.
* **llama.cpp** downloads on first start (662 MB for CUDA, 39 MB Vulkan, 26 MB CPU, 17 MB Metal). If CUDA won't start under `auto`, the app tries Vulkan, unless the model itself can't be read.
* **The server** listens on `127.0.0.1` only, with a fresh key, and stops when you pick another server ([Model › One local model](#model)) or quit. One runs at a time, besides a `multi-server` botchat's or advisor's extras.
* **Files** (under the home folder): weights in `models\llm\<id>\`, shared projectors and drafters in `models\llm\_shared\`, llama.cpp in `llama\`. `/about` shows them.
* **Sampling** follows each model card: its thinking or no-thinking values, by `/reasoning`; `/sampling` overrides it.
* **Memory:** a model needs roughly its download size in VRAM, plus the context, less the input embeddings llama.cpp keeps in system memory (large for Gemma 4 E2B and E4B and Qwen4). The 26B A4B and Qwen4 35B A3B (mixture-of-experts) run faster than their size suggests; E2B and E4B call tools less reliably.
* **Never in system RAM (Windows, NVIDIA):** in NVIDIA Control Panel › *Manage 3D settings* › *Program Settings*, add `llama-server.exe` (under `llama\`) and set *CUDA - Sysmem Fallback Policy* to *Prefer No Sysmem Fallback*.

#### Endpoints

Servers the app connects to by address and never starts: LM Studio, llama.cpp, vLLM, SGLang, Ollama or any other OpenAI-compatible server, on this computer or your network.

| Setting | What it does | Default |
|---|---|---|
| Saved servers | Your saved servers: URL, an optional name shown in `/server`, and an optional key, saved encrypted (Keychain on a Mac). Its scan rows add what answers on localhost, the local network, or both; nothing scans on its own. A server you use joins; a 401 asks for its key once, at the start too. Changing an address to another host drops its key. Removing the server in use clears *Model › Server* and *Model › Model ID*; one a scan finds again rejoins keyless. | none |

#### Docker

Your own LLM containers (vLLM, SGLang, anything serving an OpenAI-compatible API) as `/server` choices ([Docker servers](TOOLS.md#docker-servers)). Windows only: on a Mac, Docker Desktop passes no GPU to containers.

| Setting | What it does | Default |
|---|---|---|
| Docker servers enabled | Offers the chosen containers in `/server`. Off: this run's containers stop at the reconnect. A plain `/profile reset` keeps it, the list and the pipe while the URL is a chosen container's. | off |
| Docker server containers | A checklist of the engine's LLM servers: containers matching *Docker server match words* or labeled `neonsidekick.llm=true`. | empty |
| Docker server match words | Words in an image or command that mark an LLM server. `r` restores the defaults; empty lists every container. | `aphrodite`, `koboldcpp`, `llama-server`, `llama.cpp`, `lmdeploy`, `localai`, `nvcr.io/nim`, `ollama`, `sglang`, `text-generation`, `trtllm`, `vllm` |
| Docker container stop timeout | How long a stopping container gets before the engine kills it (0–120). | 30 seconds |
| Docker container post-stop delay | The wait after a stop (a container or the embedded model) before the next model loads, so GPU memory frees (0–60). | 2 seconds |
| Docker container ready timeout | How long a started container may take to answer on its OpenAI-compatible API (30–3600). | 900 seconds |
| Docker containers one at a time | Starting a chosen container stops the other chosen ones first. Off: they run side by side, even through a profile switch, each needing its own host port and GPU share. | on |
| Docker containers stop on exit | Once the app has started one, stops the running chosen containers when it exits, the window's close button included. | off |

#### Sampling

The sampling every local server gets: the embedded model, your endpoints and Docker containers. The Anthropic, OpenAI and Gemini APIs and Claude Code ignore it; OpenRouter takes only the *This model* values of `/sampling`.

| Setting | What it does | Default |
|---|---|---|
| Your values | Sampling overrides per model; Enter opens `/sampling` ([Sampling per model](#sampling-per-model)). | empty (the server's defaults) |
| Model cards | Sends a known model's card values (Qwen, Gemma 4, Muse Glimmer) to a local server (embedded, Docker or llama.cpp): thinking or no thinking, by `/reasoning`. Your own values win. | on |

#### Sampling per model

Until you set something, sampling is left to the server and the model.

* `/sampling` (or *Sampling › Your values*) has up to three tabs:
  * **This model:** the current model's values. The lines under the tabs give its name, whether its card is in use (below) and where the server's own values were read.
  * **Any model:** fills in what a model's own tab leaves blank.
  * **Other models:** the rest you've set something for, a row each. Enter opens one; its values apply when you switch to it.
* **Both · Thinking · No thinking:** each model's three sets. Thinking is used while the model thinks, No thinking while it doesn't, and Both in either. The set not being sent now is dim.
* **Each field** comes from the first of these that sets it, else isn't sent:
  1. the model's set for the mode in use
  2. the model's Both
  3. *Any model*'s set for the mode
  4. *Any model*'s Both
  5. the model card's values for the mode, while *Sampling › Model cards* is on and the server is local (embedded, Docker or llama.cpp)
* A blank row shows dim what would be sent and where from (`(from Both)`, `(from Any model)`, `(card)`). Changes apply next turn; a blank value clears a field, an out-of-range one is refused.
* **Model cards:** Qwen3, Qwen3.5, Qwen3.6, Qwen3.8, Qwen4, Gemma 4 and Muse Glimmer are known. *Copy card values* copies the card into Thinking and No thinking, asking first when it replaces yours; the row then reads **Card values copied ✓**.
* **The Card line** says how much of the card is in effect for the mode shown: `✓` all of it, `◐` part, `✗` none, with the reason. An embedded model starts with its card's temperature, top_p and top_k, so it can be in use with *Model cards* off.
* **Off:** Space, or a tab's turn-off row, switches a tab off. That model gets the server's own defaults (no card either), an off *Any model* lends nothing, and your values are kept.

| Field | Accepts | Sent as | Servers that honor it |
|---|---|---|---|
| temperature | 0 to 5 | `temperature` | all |
| top_p | above 0, up to 1 | `top_p` | all |
| top_k | a whole number from -1 (0 or -1 is off, depending on the server) | `top_k` | vLLM, SGLang, llama.cpp, LM Studio |
| min_p | 0 to 1 | `min_p` | vLLM, SGLang, llama.cpp |
| presence_penalty | -2 to 2 | `presence_penalty` | all |
| frequency_penalty | -2 to 2 | `frequency_penalty` | all |
| repetition_penalty | above 0, up to 2 (1 is none) | `repetition_penalty` **and** `repeat_penalty` | vLLM and SGLang read the first, llama.cpp and LM Studio the second |
| seed | a whole number from 0 to 4294967294; blank is the server's own, normally random | `seed` | all; on OpenRouter, the models that take one |
| extra body | a JSON object | its fields, at the top level | whatever the server knows: `{"typical_p":0.9,"dry_multiplier":0.8,"mirostat":2}` |

* **A fixed seed** usually, but not always, repeats a reply. Sending the same prompt again then tends to give the same answer. While one is sent, 🌱 and its number show on the [lower rule](INTERFACE.md#the-screen).
* **Server defaults** show dim on *This model* (`0.8 (server)`) where the server reports them (llama.cpp, Ollama).
* **The extra body** may not set fields the app writes (`model`, `messages`, `tools`…) or the named fields above.
* **Without the pane:** `/sampling temperature 0.6`, `/sampling thinking top_k 20`, `/sampling top_k clear`, `/sampling seed 42`, `/sampling extra {"mirostat":2}`, `/sampling card`, `/sampling clear`. `NEONSIDEKICK_LLM_SAMPLING` overrides every model for one run.
* The Anthropic API, OpenAI API and Claude Code server are not affected.

### Frontier

The hosted APIs: Anthropic (with Claude Code), OpenAI, Gemini and OpenRouter.

#### Anthropic

The Anthropic API, then Claude Code (for `/claude` and as a `/server` choice).

| Setting | What it does | Default |
|---|---|---|
| Anthropic API enabled | Offers the Anthropic API on `/server` while a key is set. | off |
| Anthropic API key | Your Anthropic key (`sk-ant-…`), saved encrypted; an empty entry clears it. | empty |
| Anthropic API max tokens | The output cap per request, thinking included (1,024–128,000). | 32,000 |
| Anthropic API prompt caching | Uses Anthropic's prompt cache, so each request re-reads the last one's content cheaply. | on |
| Claude Code executable | The Claude Code CLI, for `/claude` and the Claude Code server. Blank looks on the PATH, then in `%USERPROFILE%\.local\bin` (`~/.local/bin` on a Mac); the band shows the one it finds. | empty (auto) |
| Claude Code server enabled | Offers Claude Code on `/server` while it is found. | off |
| Permissions | What `/claude` may do: `read-only` (read, search, web) or `read-write` (file edits too, no commands), in the working directory, outside the app's sandbox and approvals. | `read-only` |
| Model | `/claude`'s `--model`: Claude Code's default, `fable`, `opus`, `sonnet`, `haiku`, or *Other…*. | empty (Claude Code's default) |
| Effort | `/claude`'s `--effort`: Claude Code's default, `low`, `medium`, `high`, `xhigh` or `max`. | empty (Claude Code's default) |

**The Anthropic API** is the **Anthropic API** row in `/server`, with the account's models.
* Every message is billed to the key's account; the key goes only to Anthropic.
* *Model › Reasoning* `low` to `xhigh` turns on thinking at that effort; `none` turns it off where the model allows.
* `/usage` adds *Cache* and *Cost* rows (an estimate at list price).

**Claude Code** is first under Frontier in `/server` (or `/server claude-code`), with `fable`, `opus`, `sonnet` and `haiku`.
* One `claude` process runs per session; `/clear`, `/new` and a profile switch start a new one. Messages count against your Claude Code plan.
* Its own tools are off; it gets the app's tools, so approvals and `ask_user` apply as for any model.
* Esc interrupts the reply. Claude Code compacts its own conversation (the window it reports for the model, 200,000 until the first reply), so *LLM auto compact* does nothing.
* A session's title is written by `haiku`, whatever the chat's model.
* Near or at a plan limit, a 🖥️ notice says so once per window; `/usage` › Context lists each window's use and reset.

#### OpenAI

The OpenAI API as a `/server` choice, over the Responses API (nothing is stored on OpenAI's side).

| Setting | What it does | Default |
|---|---|---|
| OpenAI API enabled | Offers the OpenAI API on `/server` while a key is set. | off |
| OpenAI API key | Your OpenAI key (`sk-…`), saved encrypted; an empty entry clears it. | empty |
| OpenAI API max tokens | The output cap per request, thinking included: 0 for the model's own limit, else 1,024–128,000. | 0 (the model's own) |
| OpenAI API organization | The `OpenAI-Organization` header, for an account in several organizations; empty sends none. | empty |
| OpenAI API project | The `OpenAI-Project` header; empty sends none. | empty |

**The OpenAI API** is the **OpenAI API** row in `/server`, with the account's chat models, newest first.
* Every message is billed to the key's account; the key goes only to api.openai.com.
* *Model › Reasoning* is sent as the reasoning effort; the thinking shows as OpenAI's summary.
* *Sampling › Your values* is not sent; *Model › Context length* sets the window the app counts.
* `/usage` adds *Cache* and *Cost* rows (an estimate at list price).

#### Gemini

Google's Gemini API as a `/server` choice, over its Interactions API (nothing is stored on Google's side).

| Setting | What it does | Default |
|---|---|---|
| Gemini API enabled | Offers Gemini on `/server` while a key is set. Variable `NEONSIDEKICK_GEMINI_API`. | off |
| Gemini API key | Your key from Google AI Studio, saved encrypted; an empty entry clears it. A first key also switches Gemini on. Variable `NEONSIDEKICK_GEMINI_API_KEY`. | empty |

**Gemini** is the **Google Gemini** row in `/server`, the newest Flash model first.
* Every message is billed to the key's project; the key goes only to generativelanguage.googleapis.com.
* With an unpaid key Google may use prompts and replies to improve its products, and reviewers may read them. Paid or not, Google keeps them 55 days to check for abuse.
* *Model › Reasoning* is sent as the thinking level, and the thinking shows as Google's summary. *Sampling › Your values* is not sent.
* Type `https://generativelanguage.googleapis.com/v1beta` in `/server` for the preview models. Google advises 10 to 20 tools; `/tools` turns families off.

#### OpenRouter

OpenRouter as a `/server` choice: one key for many providers' models.

| Setting | What it does | Default |
|---|---|---|
| OpenRouter API enabled | Offers OpenRouter on `/server` while a key is set. Variable `NEONSIDEKICK_OPENROUTER_API`. | off |
| OpenRouter API key | Your OpenRouter key (`sk-or-…`), saved encrypted; an empty entry clears it. A first key also switches OpenRouter on. Variable `NEONSIDEKICK_OPENROUTER_API_KEY`. | empty |

**OpenRouter** is the **OpenRouter** row in `/server`, with the models that take tools; `openrouter/auto` first. `/model` shows each model's price and window, with buttons to narrow the list.
* Every message is billed to the key's account; the key goes only to openrouter.ai. OpenRouter keeps no prompt or reply unless your account turns logging on; the model's provider gets the messages.
* While private, only providers that keep no data are used. *Model › Reasoning* is sent as the reasoning effort.
* *Sampling › Your values* sends only `/sampling`'s *This model* values, never *Any model*'s. `/usage`'s *Cost* row is the account's own figure.

### Agents

#### Advisors

Other profiles this one consults, each in a role you give it: `neon_advisor` for the model, `/advisor` for you ([Advisors](TOOLS.md#advisors), [Advisor](COMMANDS.md#advisor)). An advisor answers on its own profile's server, model and persona, may use this chat's read-only tools, and remembers its earlier questions for the session.

| Setting | What it does | Default |
|---|---|---|
| Advisors enabled | Offers the model `neon_advisor` while the list holds an advisor. `/advisor` works either way. | off |
| Advisor list | The advisors: profiles the model can ask, each with a role and when to ask it. *+ Add an advisor…* adds a profile, *+ New advisor from a template…* makes one; Enter on one changes it, switches to it or removes it; Space switches one off, keeping it, until it's back on. | empty |
| Context | What the model's calls send: `brief` (the question and context) or `recent` (the last 10 messages too). `/advisor` always sends the last 10. A gap review or code audit pass sends only the question and context. | `brief` |
| Max calls per turn | The most advisor calls one reply may make (1–10). | 2 |
| Max tool iterations | Tool round trips an advisor may make before answering (0–10; 0 is text only). | 4 |
| Confirm | Each call waits for your yes; headless refuses them unless `--allow advisor`. | off |
| Thread length | Earlier questions and answers each advisor remembers (1–50); `/new` starts over. | 10 |
| Embedded mode | An advisor on another embedded model: `parent-server` answers on the running model; `multi-server` runs an extra `llama-server` for its model. | `parent-server` |

* **Servers:** a blank *Model › Server* in the advisor's profile borrows this chat's server. An embedded advisor needs *Embedded servers enabled*.
* **On the Claude Code server** each advisor runs its own `claude` process, until the conversation ends or this chat's server or model changes; the next question resumes it, except in a gap review or code audit pass, which starts afresh.

#### Plans

A plan's size limit, then gap reviews, code audits and the Ralph loop: jobs the model runs pass after pass.

| Setting | What it does | Default |
|---|---|---|
| Plan size limit | The most characters a plan should take (10,000–80,000). The model is asked to keep under it, a gap review trims past it, and a Ralph pass sends the whole plan up to 1.2× this. | 20,000 |
| Max passes | The most passes [plan mode](COMMANDS.md#plan-mode)'s **Close gaps…** review runs (0–100; 0 is no cap, 100 headless). Esc stops it; a count on `/plan gaps` overrides it. | 50 |
| Clean streak | Passes in a row with no gaps that end the review (1–5); a lower pass limit lowers it. `/plan gaps confirm` needs at least 2. | 1 |
| Ask user | Whether a pass may use `ask_user`, `camera_capture` and `screen_capture`. Off, or without `ask_user` (headless), a call only you can make goes into `## Risks`. | on |
| Stop tone | Rung when a review stops on its own (done, at the limit, stalled, a failed pass), never on Esc or a message: silent, chime, bell, beep or alarm. | silent |
| Max passes | The most passes a [code audit](COMMANDS.md#code-audit) runs before its done pane (0–100; 0 is no cap, 100 headless). Esc stops it; a count on `/code audit` overrides it. | 50 |
| Clean streak | Passes in a row finding nothing new that end an audit (1–5). A pass after a clean one reads unread files first; `/code audit confirm` needs at least 2. | 1 |
| Low keeps streak | On, a pass that changed only low findings (or a finding's line, fix or evidence) still counts toward *Clean streak*. Medium or higher, a retraction or new detail restarts it. | off |
| Ask user | Whether a pass may ask you, take a photo or capture the screen. Off, or without `ask_user`, a question only you can answer goes in the report's Open questions. | on |
| Focus | What a `/code audit` naming none covers: security, correctness, performance, maintainability and tests; at least one stays ticked. | all |
| Web research | Gives passes `web_search`, `web_fetch` and `web_links`. Off by default: audited code may carry instructions that send code out. Off, an advisor asked in a pass gets none either. | off |
| Pass tool calls | Tool calls a pass is asked to report within (0–500; 0 is no budget). Guidance, not a cut-off: the next pass reads what one leaves. A lower *Model › Max tool iterations* is named instead. | 40 |
| Stop tone | Rung when an audit stops on its own (done, at the limit, stalled, a failed pass), never on Esc or a message: silent, chime, bell, beep or alarm. | silent |
| Confirm focus by change | On, a pass after a clean one looks hardest at what the last change touched, in gap reviews and code audits alike; off, it takes the next area in turn. Read when a review or audit starts. | off |
| Reviewer | Who reviews a [Ralph loop](COMMANDS.md#ralph-loop) step once its check passes: `off`, `model` (one request), `advisor` (the first, its thread untouched) or `any` (an advisor if offered, else the model). A fail unticks the step. | `any` |
| Checkpoint | Asks Keep, Redo, View or Stop after every N steps that stand (0–20; 0 is off). Only with it on may a pass, or the reviewer's `needs_user`, ask you; a `By hand:` step asks either way. | 0 (off) |
| Max passes | The most passes a loop runs (0–200; 0 is three a step, plus one for the final check's fix). A count on `/plan ralph` overrides it. | 0 (three a step) |
| Max step passes | The most passes one step may take before the loop stops (1–20). | 4 |
| Check timeout | Seconds a check command may run before it's stopped and the step unticked (30–3600). | 600 |
| Token budget | Tokens a loop may spend, passes and reviews together (0 is no budget). | 0 (none) |
| Stop tone | Rung when a loop stops on its own (done, blocked, stalled…) or a step waits for your check, never on Esc: silent, chime, bell, beep or alarm. | silent |

#### Botchat

What `/botchat` bots get. See [Bot conversations](COMMANDS.md#bot-conversations).

| Setting | What it does | Default |
|---|---|---|
| Botchat servers | `single`: every bot uses this profile's server, model and reasoning. `multi`: each uses its own profile's (a blank URL borrows this one's server). | `single` |
| Botchat embedded mode | Under `multi`, bots on another embedded model: `parent-server` shares the running model; `multi-server` runs one more `llama-server` per model (more memory). | `parent-server` |
| Botchat stop extra servers | Stops the bots' `multi-server` extras when the chat ends (never an advisor's). Off, they run until `/botchat --kill`, *Embedded idle sleep*, or you quit. | on |
| Botchat reading pause | A pause to read each reply while no voice plays (*TTS output* off, or a page-started chat's 🔊 off; 0–30); a line you send ends it. | 5 seconds |
| Botchat max turns | Ends a chat after this many replies when `/botchat` has no `--turns` (0–1000; 0 is no limit). A resume goes on for as many again. | 0 |
| Botchat limited workflows | The installed workflows the bots draw with (a checklist); needs *ComfyUI tools* and a *ComfyUI › URL*. None ticked: no pictures. | none |
| Botchat image mode | `automatic`: the app writes a prompt from each reply and draws it. `autonomous`: the bots get `generate_image` ([Botchat pictures](#botchat-pictures)). | `autonomous` |
| Botchat rework source | What a rework may start from: the `latest` picture, or any of the last 8 (`chat-history`). Needs an image → image workflow. | `latest` |
| Botchat image async | On: the next bot speaks while a picture renders. Off: each reply waits for its picture. | on |
| Botchat limited tools | The bots' tools, from the Camera, Clock, Image, Questions, Screen, Timers, Web and YouTube groups (a checklist). None ticked: no tools. | none |
| Botchat limited skills | The skills the bots may load (a checklist); needs *Agent skills*. None ticked: no skill tool. | none |
| Botchat memory enabled | Gives every bot `save_memory` and `recall_memory`, overriding every profile's *Memory mode* inside `/botchat`. | off |
| Botchat memory mode | Whose memories: `shared-parent` (the starting profile's) or `independent` (each bot's own profile's). | `shared-parent` |
| Botchat vision enabled | Shows each bot the newest 4 pictures since it last spoke. Needs models that read images; skipped when the app knows the model can't read pictures. | on |
| Botchat camera | Each bot turn gets a fresh camera picture of you, kept in memory only. Needs models that read images, and it stays off when the app knows the model can't; never for a chat started from the Web UI. | off |
| Botchat recent context | Tells every bot the last 10 messages from before `/botchat`, so the topic can point at them. | off |

##### Botchat pictures

* **Workflows:** those ticked in *Botchat limited workflows*. Text → image ones draw new pictures; image → image ones rework the chat's.
* **`automatic`:** after each reply the model writes an image prompt and the app draws it; bots get no tool. With *Botchat limited skills* ticked, the prompt writer may load a skill first ("use the pony-prompts skill for pictures").
* **`autonomous`:** the bots get `generate_image`, limited to those workflows. A call written as text still runs.
* **Reworks:** with a picture and an image → image workflow, the prompt writer picks a new picture or a rework.
* **Async on:** 🖼️ (🎨 for a rework) shows on the lower rule while a picture renders. **Async off:** Esc cuts a waiting reply short; Esc under the picture's spinner skips the picture.

## Skills settings (`/skills`)

Skills are folders of instructions the model can load ([Skills](TOOLS.md#skills)). *Agent skills*, *Skill editor* and *Command editor* are on [`/tools` › Core › Skills](#skills).

### Offered

The loaded skills with scope (`profile`, `global`, `external` or `project`), version, last change and description, then shadowed duplicates and skipped folders with the reason. A second tab row narrows to one scope; the `project` tab holds a repo's own skills ([Project skills and trust](#project-skills-and-trust)). Enter on a skill can:

* move it between the profile and global folders (while *Global skills* is on) or to another profile, copy it to another profile (with no history), or rename it;
* move it into the working folder's `.agents/skills`, where it becomes the repo's skill ([Project skills and trust](#project-skills-and-trust)); refused when the repo's `.agents` is a link leading outside it;
* ask the model to improve it: it suggests changes first, and saves them once you agree;
* edit its `SKILL.md` in your editor, or revert it to a kept version ([Skill history](#skill-history));
* lock it (`🔒 v4`; [Locking a skill](#locking-a-skill)) or disable it (`⛔ v4` on a dim row; [Disabling a skill](#disabling-a-skill));
* delete it, after a yes.

### Reflection

| Setting | What it does | Default |
|---|---|---|
| Auto-run | After enough tool calls, or a recovered tool error, a background reflection writes or improves a skill; off, only `/learn` does. Loop passes (gap review, audit, Ralph, `/code init`) never feed one. | on |
| Tool-call threshold | How many of the model's tool calls since the last reflection start an automatic one (3–20). A recovered tool error starts one too; `/learn` ignores it. | 4 |
| Cooldown | How long automatic reflections wait after one wrote a skill (0–1440; 0 is off). | 5 minutes |
| Cooldown mode | `last-written-skill`: only turns that used the skill just written wait. `all-skills`: every automatic reflection waits. | `last-written-skill` |
| Yield to turns | A message sent during a reflection pauses it, so the reply gets the server. Only when reflection runs on the chat's server. Off if your server handles parallel requests. | on |
| Window | Recent turns a reflection reads (1–5). | 3 |
| Include sessions | Starts from earlier sessions matching the turn, and can search them. | on |
| Profile | Runs reflections on another profile's server, model, key and reasoning, never its persona. A missing profile, a failed link or another server on this PC means no reflection; on the chat's own local server it uses the loaded model. | this profile |
| Reasoning | Its reasoning effort: a level its model has, or `profile` (the profile's level, or *Profile*'s when set). | `profile` |
| Max requests | Model requests one reflection may spend (1–20). | 4 |
| Writes | `create-update`: a new skill or an improvement. `update-only`: improvements only; with none to improve, no reflection runs and `/learn` says so. | `create-update` |
| Confirm mode | When a reflection asks before writing: `none`, `all`, `new` (a new skill) or `edit`, as **Keep**, **Always allow**, **View** or **Discard** at the idle line or a Web UI page. **Always allow** changes this setting for that kind of write. With no bottom pane, `all` runs no reflection. | `all` |
| Edit supporting files | Lets a reflection change a skill's supporting files, not just its `SKILL.md`. | off |

### Options

| Setting | What it does | Default |
|---|---|---|
| Global skills | Reads the home folder's `skills` folder, shared by every profile. Off, this profile sees and writes only its own; `/skills new --global` is refused. | on |
| External skills (.agents\skills) | Also reads `%USERPROFILE%\.agents\skills` (`~/.agents/skills` on a Mac), read-only. | off |
| Project skills | Reads a repo's own `.agents/skills` and `.claude/skills` folders once you trust them ([Project skills and trust](#project-skills-and-trust)). Off, none are read; saved trust is kept. Needs *Agent skills*. | on |
| Project file | Reads the working directory's `NEON.md`, else `AGENTS.md`, else `CLAUDE.md` (cut at 16,000 characters) into the prompt as project notes; never `.claude\CLAUDE.md` or `CLAUDE.local.md`, and `@path` imports read as plain text. Works even with [*Agent skills*](#skills) off. | on |
| Skill compact mode | `protected` keeps a loaded skill's instructions through a prune; `unprotected` prunes them like any tool result. | `protected` |

### Skill records and purging unused skills

* `skills.db`, in the home's `db\skills`, records every global and profile skill's scope and when it was created, last changed and last used. External and project skills are never recorded or purged.
* `/skills purge list <age>` lists skills unused that long; `/skills purge commit <age>` deletes them after a yes. The age is days (`30`) or a duration (`12h`, `1d 6h`).
* Only global skills (under *Global skills*) and the loaded profile's count; a global skill used in any profile is used.

### Skill history

`skills.db` also keeps each skill's history, which reflection reads: who changed it (the model, a reflection, a revert or you; an old install's rows say so) and each turn that loaded it, with any errors after.

* **Earlier versions:** the last 10 texts per skill are kept, each saved before an overwrite.
* **Reverting:** Enter on a skill, then `revert`, lists them newest first. Putting one back asks first and keeps the current text, so you can go back and forth.
* **Removing versions:** the list removes one or clears them all, each after a yes ([Pane keys](INTERFACE.md#pane-keys)).

### Locking a skill

Enter on a skill, then `lock`, keeps it as it is until `unlock`. While locked:

* The model and reflection can load it but not change it; a reflection writes a companion skill instead (unless *Reflection › Writes* is `update-only`).
* Rename, move, delete and revert refuse with "unlock it first"; `edit` still opens it, a copy arrives locked, and `/skills purge` leaves it out.
* The lock is a `.neon-lock` file in the skill's folder: the app's refusal, not a file-system guard, so a shell command can still reach it.

### Disabling a skill

Enter on a skill, then `disable`, switches it off without removing it; `enable` turns it back on. While disabled:

* The model is never offered it: not in the prompt's list, not loadable, not in `#` mentions or to `/botchat` bots. Reflection sees it as off, so writes no second skill for the topic.
* Rename, move, copy, delete and `edit` still work (a copy arrives disabled); revert refuses with "enable it first"; `/skills purge` leaves it out.
* It keeps its name, so a global skill of that name stays shadowed.
* The switch is a `.neon-disabled` file in the skill's folder; a disabled global skill is off in every profile.

### Project skills and trust

A repo can carry its own skills. While *Project skills* is on, the app looks for them and offers them only once you trust them.

* **Where:** each folder's `.agents/skills`, then `.claude/skills`, from the working folder up to the repo root, nearest first; outside a repo, the working folder alone. Never your user folder or the app's home.
* **Trust per folder:** the `project` tab of `/skills` lists them under each folder. Its `trust` row views each whole `SKILL.md`, rendered, with the exact text on a Source tab and hidden links named; trust saves exactly what you saw.
* **Asked again on any change:** an edit, an added or removed skill or a changed bundled file stops it being offered. The next turn says so, and the question shows what changed, with a diff for a changed `SKILL.md`.
* **Your own move or delete** from `/skills` keeps the folder trusted when nothing else in it changed; otherwise it waits like any change.
* **Ranked last:** your profile, global and external skills win a name clash; the trust tells you which are hidden. At most 50 project skills are offered.
* **A linked `SKILL.md`** is listed, never offered.
* **At the PC only:** the Web UI page shows the notice but never asks. Headless uses saved trust and prints a `[notice]` for a folder not trusted.
* **Claude Code's fields grant nothing:** `allowed-tools`, `hooks`, `model` and the like are ignored. A `.claude/skills` skill marked `disable-model-invocation` is listed, never offered; in `.agents/skills` that field is ignored too.
* **The model never changes one:** nor does reflection.
* **Enter on one** can edit it (asking for trust again), copy it out (refused if it changed since you trusted it), disable it, or delete it after a yes, refused if its folder links outside the repo.
* **Untrust** from the folder's row. A skill this conversation already loaded stays in it until `/clear` or a new session.
* **Where trust is kept:** `configs/project-trust.json` and its `project-trust` copies in the profile, left out of the settings zip. The model's tools can't reach them, so it can't trust a folder for itself.

## Tools settings (`/tools`)

Each group's tools and what they do are in [Tools](TOOLS.md); this section covers their settings.

### Offered

Every tool, grouped, with the description the model reads. Enter or Space switches one; a group switched off is dim. A new profile starts with `gitlib_delete`, `unc_delete`, `docker_remove`, `docker_prune`, `ha_todo` and `service_start_type` off.

### Core

The tools most profiles use.

#### Shell

| Setting | What it does | Default |
|---|---|---|
| Shell policy | How the model may run shell commands: `off` (no shell tools), `ask` (anything not on the allowed list asks first) or `yolo` (runs unasked; the shell police still checks). See [Shell guards](#shell-guards). | `off` |
| Allowed commands | Command prefixes allowed for good (`git status`, `dotnet build`); *Allow … always* or the list's add row adds one, never a script. Entries that aren't commands are dropped as the profile loads; the list also shows this session's allows ([Pane keys](INTERFACE.md#pane-keys)). | empty |
| Police | `patrol` refuses a command, script or process input naming a path outside the working directory or a [trusted file](TOOLS.md#shell). `detective` (Windows only, [Mac](MAC.md#shell-isolation)) also watches the programs a command starts and stops it when one breaks the rules; a tripwire that may miss. `off` asks first, and stops every check. Its *jurisdiction* row turns off the forbidden strings, the project file, database commands or admin commands. | `patrol` |
| Police jurisdiction | What the police checks: outside and [trusted paths](TOOLS.md#shell), required for police; forbidden strings, the project file, database commands and admin commands each on or off. Project file off lets the model manage `NEON.md`/`AGENTS.md`/`CLAUDE.md`: the shell may name it and the file tools write it unasked. `/shell police project\|strings\|databases\|admin on\|off` sets one. | `all 5` |
| Police forbidden | Strings the police refuses outright, ignoring case and spacing; an entry starting with a letter matches only at the start of a word. Checked only while *Police jurisdiction* has them on. A new profile starts with a list of harmful actions; `r` restores it, `/profile push policestrings` copies it. | the starter list |
| Isolation | Runs the app's shell tools isolated, so a command can write only in the working directory and reach no local server or Docker. See [Shell isolation](#shell-isolation). | 🦋 unisolated |
| Isolation network | What an isolated command may reach: 🧱 `none`, 🌍 `internet`, 🏡 `lan`, 🌉 `both` or 🛡️ `hosts` (what *Isolation hosts* opens; Windows only); `/shell isolation network <word>` sets it. Loopback and Docker stay closed, and Windows Firewall blocks incoming connections without asking. | `none` |
| Isolation hosts | Windows only. The local machines and ports 🛡️ `hosts` opens: `192.168.1.20`, `192.168.1.20:5432` or `192.168.1.0/24:631`, then an optional note. *Beyond this list* opens the internet as well. After a change press `s` to update the firewall ([how](#only-the-machines-you-list)). A plain reset keeps both. | none, `blocked` |
| Isolation folders | Windows only. Folders an isolated command may read and run programs from, such as a toolchain in your user folder. Add one by pasting its path, `b` to browse, or `/shell isolation folders <folder>`. Credential folders are refused, and so is one only an administrator can change, until it is opened as [Tools](TOOLS.md) says. One that isn't there is skipped with a notice. | none |
| Prefer native tools | Sends back a lone shell command one of the app's own tools covers, once a turn. | on |
| Default shell | The shell when a call names none: `powershell` (pwsh if installed, else 5.1), `cmd` or `bash` (Git Bash). On a Mac: `zsh`, `bash` or `powershell`. | `powershell` (`zsh` on a Mac) |
| Default timeout | How long a foreground command without its own `timeout` may run (1–3600). | 180 seconds |
| Max timeout | The longest any foreground command may run (10–3600). | 600 seconds |
| Output max chars | The output one result carries (2000–500000). Past it, the start and end are kept and the whole text goes to the working directory's `.neon\shell\<id>.log`. | 30000 |
| Code languages | What `execute_code` may run: `powershell`, `python` and `node`, each when its interpreter is found. | all three |
| Code default timeout | How long a script without its own `timeout` may run (1–3600). | 300 seconds |

##### Shell guards

* **Approval (`ask`):** Deny, Allow once, Allow for this session (until the app closes or the profile changes), or Allow always; **≡ view** (`v`) shows the whole command. `--yolo` and `NEONSIDEKICK_COMMAND_POLICY` set the policy for one launch.
* **Prefixes:** a command is allowed by its program, plus the verb where it takes one (`git status`); a PowerShell value or keyword never is, and `2>&1` never splits one. A program run by its path keeps its folder (`./build`), so `.\git.cmd` is never `git`.
* **Programs that run another:** `env`, `nohup`, `nice`, `timeout`, `stdbuf`, `setsid` and `caffeinate` are read through (`nohup git push` is `git push`), as is `Start-Process` with known parameters. These always ask:
  * `sudo`, `xargs`, `watch` and the like, `eval`, and PowerShell's `Invoke-Expression` (`iex`) and `Set-Alias`.
  * `Start-Process` with `-Verb`, `-Credential`, a shell, a document or a URL.
  * `find -exec` or `-delete`, and docker's `--context`.
* **Options that run a command** always ask, however written (quoted, glued, bundled as `-avze`, shortened as `--to-comm=`):
  * `tar -I`, `--to-command` or `--checkpoint-action`; `rsync -e` or `--rsync-path`; `zip -TT`; `man -P`; `less +…`; `vim -c` or `+…`.
  * `ssh`, `scp` and `sftp` with `-F`, or a `-o` past the plain connection settings (`ProxyCommand`, `LocalCommand`…); `scp -S`, `sftp -b`.
  * `git rebase -x`, `git fetch --upload-pack`, `git clone -c` or `--template`, `git submodule foreach`, `git bisect run`, `git -c`.
  * `go test -exec`, `npm --script-shell`, `make -f` or `--eval`, `kubectl --kubeconfig`, after the verb too.
  * Any of these programs with a variable, unquoted glob, brace expansion or PowerShell splat (`@a`) among its words (`tar cf a.tar *`): a file's name can become an option.
  * Their variables (`TAR_OPTIONS`, `RSYNC_RSH`, `VIMINIT`, `LESS`…) ask as `PATH` does.
* **Shells given a line:** `powershell -Command`, `cmd /c` and `bash`/`sh`/`zsh -c` are allowed by the commands in their line, so an allowed `powershell` never runs any line. An unknown switch or `-Command -` asks.
* **Scripts run in the shell** are allowed one by one: `source ./a.sh` is `source ./a`, PowerShell's `. .\a.ps1` is `. ./a`, `cmd`'s `call a.bat` is `a`.
* **PowerShell jobs** too: `Start-Job -FilePath .\a.ps1` is `start-job ./a` (`Invoke-Command`, `Start-ThreadJob`, `sajb`, `icm` alike). A `-ScriptBlock`, `{ … }`, variable or splat always asks.
* **The working folder:** `cmd` runs a program there only by its path (`.\build.bat`), as PowerShell does, never by its bare name.
* **Every command in the line** must be allowed: each part of a pipe or `&&` chain, and each command a substitution runs. A substitution the app can't read always asks.
* **Path police:** refuses an absolute path (`C:\…`, a UNC share, `/etc/hosts`), a `..` that climbs out, `~` or a folder variable (`%USERPROFILE%`, `$HOME`, `!TEMP!`), named or read by call (`os.environ['TEMP']`, `Env:TEMP`), in switches and URLs too. The transcript shows 👮.
* **What the police sees:** only the text written, not what runs, so a computed path gets past it. With *Police* at `detective` (Windows only), the programs a command starts are read too, as a tripwire that may miss. `--no-police` and `NEONSIDEKICK_SHELL_POLICE` override it; `--yolo` doesn't.
* **Forbidden strings:** while the police is on and they're in its jurisdiction, a line holding a listed string is refused, even under `yolo` and even when it only searches for it. Case is ignored and runs of spaces count as one (`rm -rf` catches `RM   -RF`). A tripwire, not a sandbox.
  * **The starter list:** actions that do harm anywhere, such as `reset --hard`, `push --force`, `| iex` and `.ssh/id_`; on Windows also `Format-Volume` and `diskpart`, on a Mac `diskutil erase` and `dump-keychain`.
  * **Stricter entries you can add:** `rm -rf`, `Remove-Item -Recurse -Force`, `git clean`, `taskkill /f`, upload sites (`pastebin.com`, `ngrok`), and on a Mac `osascript` or `.zshrc`.
* **Databases:** while the police (with Database commands in its jurisdiction) and a database family's tools are both on, a command or script reaching that family is refused, even under `yolo`.
  * **SQLite:** the word `sqlite` (or `apsw`), a database file by any of its extensions (wildcards too), or a file `sqlite.json` names.
  * **DuckDB:** the word `duckdb`, a `.duckdb` or `.ddb` file (its `.wal` too), or a file `duckdb.json` names.
  * **Server families:** their clients and drivers (`sqlcmd`, `sqlplus`, `mysql`, `psql`, ODBC and JDBC names…) and their connections' hosts. A one-word host (`db`) counts only where a host stands (`-h db`, `@db`, `db:5432`).
* **Scripts:** the police reads a command's scripts too, past an interpreter's options, a `cmd` command's `.bat` or `.cmd`, a script a `$( )`, `@( )` or backtick substitution runs, and the scripts those name; so are those an `execute_code` script names.
  * **Large scripts:** while the police is on, whatever its jurisdiction, a script file over 1 MB that a command runs is refused as too big to check.
* **Package commands and lookups:** a command that only installs, removes or lists packages (`pip install …`, `npm install …`), a search (`grep`, `findstr`, `Select-String`) and a `git commit` message skip the database rules.
* **Prefer native tools:** a lone command an offered tool replaces comes back once a turn naming it (`cat` → `read_file`, `curl` → `web_fetch`, `sqlcmd` → `sql_query`…). Sent again, it goes to the approval.

##### Shell isolation

* **What it covers:** `run_command` and its background runs, `execute_code`, `/cmd` and the Ralph loop's checks, whatever the server. MCP servers and `/claude` aren't isolated; `/claude` leaves out the project's settings while it's on.
* **What a command may do:** write only under the working directory; read Windows' own folders, most of Program Files and *Isolation folders*; no local servers ([a Mac's differ](MAC.md#shell-isolation)), no Docker. The model is told, and each result says `isolated`.
* **Your files' permissions:** isolation gives the shell its own permission entry on every file in the working directory, and takes it out when you turn it off or move away. While *Shell policy* is `off`, it adds and removes nothing. Turn it off before uninstalling or going back to an older version.
* **The working directory:** must be local, and not a drive's root, your user folder or the app's own files. Nothing above it is reachable, so make it the project's root.
* **What counts as the internet** (Windows): every network Windows doesn't mark Private, so WSL's, and one marked Public such as a café's Wi-Fi, are open under `internet`. `lan` opens only networks marked Private. A work domain's network counts as Private.
* **Drives without permissions** (FAT32 or exFAT sticks and cards) are open to isolated commands, as to every program.
* **Remote git and local servers** need isolation off; for an uncontained shell use `/terminal`. `NEONSIDEKICK_SHELL_ISOLATION` sets it for one launch. On a Mac it works differently: see [MAC.md](MAC.md#shell-isolation).

##### Only the machines you list

*Isolation network* 🛡️ `hosts` opens single machines on your local network and, if you want it, the internet (Windows only).

1. Add them to *Isolation hosts*. A port means TCP; without one, everything on that address is open.
2. Choose *Beyond this list*: 🧱 `blocked` (nothing else, the default) or 🌍 `internet` (the internet too, but no other private address).
3. Press `s` and approve Windows' administrator prompt. It sets Windows Firewall rules for the isolated shell alone.
4. Set *Isolation network* to `hosts`.

* **Checked before every command:** if the rules don't match the page, or Windows Firewall isn't in charge (or is switched off for a network connection), the command isn't run. It never falls back to `lan`.
* **After any change on the page,** the switch included, press `s` again. An empty list needs no rules: it opens nothing, or [what `internet` opens](#shell-isolation).
* **The prompt comes only from your key press.** Leaving the page never raises it, and the model can't. To run the command yourself, press `c` and paste it into a PowerShell started as administrator; while the rules match, it is the one that removes them.
* **Local IPv4 addresses only:** no names, and never this PC or its Docker ports. With `blocked`, name lookups still work, so a command can still send a little out through one.
* **A listed machine can still receive your files:** list only ones you trust. With `internet`, what a command reads from one can also be sent out.
* **While hosts are listed, the internet is IPv4 only:** a site with no IPv4 address isn't reached. A machine on your network with a public IPv4 address counts as the internet.
* **Its own package caches:** `hosts` keeps them apart from the other modes'. A purge clears both and leaves the firewall rules, which still fit afterwards.
* **To take the rules out,** press `r` in *Isolation hosts* and approve the prompt. It is refused while an isolated command that uses them still runs. While hosts are listed, `hosts` then runs nothing until you set the rules again.

#### Web

| Setting | What it does | Default |
|---|---|---|
| Web tools | Offers `web_search`, `web_fetch`, `open_url`, `web_links`, `web_save_link` and `download_file`; the link tools read and change the profile's links ([Web](TOOLS.md#web)). | off |
| Browser mode | `auto`: HTTP, falling back to a headless browser for a blocked or empty page. `http`: never falls back. `browser`: the browser for every page but a PDF (over HTTP). | `auto` |
| Browser path | The Chromium-based browser for headless fetches and for making, reading and editing PDFs. Empty finds Edge, Chrome or Brave (on a Mac, Chromium too, in `/Applications`). | empty (found) |
| Browser bot check window | A bot check the web tools can't pass: `ask` asks (at the PC and on a connected Web UI page), then opens it in the Browser window for you to solve; `automatic` opens it unasked; `off` never. Windows and macOS 14+. | `ask` |
| Browser home page | Where the Browser window's home button and a bare `/browser` go: an address (`example.com`, `localhost:3000`), or empty for a blank page. | empty |
| Browser privacy | `keep-history` keeps the Browser window's visited pages for its history menu; `clear-history` clears them on close. Cookies, sign-ins and downloads stay (`/browser clear all` removes them). | `clear-history` |
| Browser open | Where `open_url` links go: `default-browser`, `browser-window` (the app's Browser window, one page at a time; else the default browser), or `browser-control` (the window, and the model drives it: [TOOLS.md](TOOLS.md#driving-the-browser-window)). A YouTube link follows *YouTube › Open links in*. | `browser-window` |
| Browser network mode | Where a fetch may reach: `internet` (public addresses), `lan` (the app's computer and the LAN, its adapters' prefixes included) or `both`. Under `browser-control`, a local page asks instead ([TOOLS.md](TOOLS.md#driving-the-browser-window)). | `internet` |
| Search method | `metasearch` (built in: asks the engines in *Metasearch engines*, never opens a bot check, skips an engine that refuses) or `searxng`. A profile keeps its saved method; the old `duckduckgo` reads as `metasearch`. | `metasearch` |
| Search max results | Hits per search (1–20). | 20 |
| Metasearch engines | Which engines `metasearch` asks: Bing, Brave, DuckDuckGo, Startpage and Wikipedia. With none on, a search asks nobody; only some filter by date ([`since`](TOOLS.md#web)). | all |
| Metasearch safe search | The filter `metasearch` asks for: `off`, `moderate` or `strict`. It reaches Bing, Brave and Startpage, and can't change DuckDuckGo's own default. | `off` |
| Metasearch Brave API key | A [Brave Search API](https://brave.com/search/api/) key. While set, Brave is asked through its API instead of its results page; searches count against your Brave plan. Saved encrypted. | empty |
| SearXNG URL | The SearXNG instance, for `searxng`. With no usable address, `searxng` uses the metasearch. | empty |
| Download max | The largest file `download_file`, a page read or a page the model drives saves (1–102,400). Your own downloads in the Browser window have no limit. | 50 MB |

#### Skills

Reflection, installing and trust are on [`/skills`](#skills-settings-skills).

| Setting | What it does | Default |
|---|---|---|
| Agent skills | Lists the skills in the prompt and offers `load_skill` and `skill_editor`. Off, no skill reaches the model. `/tools skills` opens its on/off page. | on |
| Skill editor | Lets the model create and update skills during a turn; off, it only reads them. Reflection and `/learn` still write. | on |
| Command editor | Lets the model write your custom commands with `command_editor`, asking you each time; off, it can't. Never in a private conversation. | on |

#### Sessions

| Setting | What it does | Default |
|---|---|---|
| Session tools | Offers `session_manager`, to search, list and read earlier sessions (never restore or purge). `/tools sessions` opens its on/off page. | on |
| Session search max results | Sessions one search or list returns (1–20). | 10 |

#### Ask

| Setting | What it does | Default |
|---|---|---|
| Ask user | Offers `ask_user`: questions you answer in the app, by choice or in your own words. `/ask` switches it; `/tools ask` and the toolbar's 🙋 open its on/off page. | on |
| Ask repeat guard | On, the same questions with the same choices, asked again in one reply after you declined them, aren't shown; the model is told you declined. | off |
| Max questions | Questions per call (1–10). | 10 |
| Max choices per question | Options per question (2–15). | 10 |

#### Help

| Setting | What it does | Default |
|---|---|---|
| Help tools | Offers `neon_help`, the app's manual. Off, the prompt drops the manual's sentence and `/help <words>` shows the manual's own answer. `/tools help` opens its on/off page. | on |

#### Clock

| Setting | What it does | Default |
|---|---|---|
| Clock tools | Offers `get_current_time`, `shift_date` and `date_difference`. Off, the prompt drops the clock sentence and a conversation no longer opens with the time. `/tools clock` opens its on/off page. | on |

#### Timers

| Setting | What it does | Default |
|---|---|---|
| Timer tools | Offers `start_timer`, `stop_timer` and `list_timers`. Off, the prompt drops the timer sentence; `/timer` and running timers keep working. `/tools timers` opens its on/off page. | off |
| Timer tone | What a timer rings at each repeat until silenced or stopped, mid-reply too: `silent`, `chime`, `bell`, `beep` or `alarm`. For `/timer`'s and the model's timers, even with *Timer tools* off; never a stopwatch or on the Web UI. The picker plays each. | silent |
| Command priority | How a timer's prompt (`/timer … -- <prompt>`) goes when it ends. `queue-bypass`: at the idle line, in every *Queue mode*. `queue-honor`: queued as a typed message, so `manual` holds it and *Queue cancel mode* applies. | queue-bypass |
| Loop priority | A timer's prompt that ends during a Ralph loop, gap review, code audit or `/loop`. `loop-wait`: sent when the run ends. `loop-pause`: sent at once, pausing the run; a `/loop` ends after its pass. A `/loop end` or `/loop kill` prompt acts at once either way. | loop-wait |

### Files

The file tools and the places beyond the working directory they reach.

#### File

| Setting | What it does | Default |
|---|---|---|
| File tools | Offers the sandboxed file tools (read, write, patch, search, move, copy, zip, read_pdf, read_office, convert_to_docx, convert_to_xlsx, convert_to_pdf, pdf_edit…), which reach only the working directory. A query's `to` needs it, with `convert_to_xlsx` on. | off |
| Delete to Recycle bin | Sends deletes to the Recycle bin (*Delete to Trash* on a Mac): `delete` (in a private conversation, *Private deletes*), `/undo`, `/rewind … files`, the picture windows and pane, *ComfyUI › Workflows*, the Web UI and the purges (`/comfy`, `/camera`, `/screen`, `/splash`, `/pasted`, `/downloads`, `/render`, `/ha stills purge`, `/browser clear downloads` and `all`). | on |
| Checkpoints | Keeps what the file tools change each turn, so `/undo` and `/rewind … files` can put it back ([what's covered](TOOLS.md#undoing-file-changes)). Turned off, kept ones can still be undone. | on |
| Checkpoints keep | Checkpoints older than this are cleared when the profile loads (startup or a switch; 0–3650; 0 clears none by age). A gone working folder's are kept as long. | 90 days |
| Checkpoints max | The most one working folder's checkpoints may hold (100–102400); the oldest go first, the newest always stays. | 2,048 MB |
| Checkpoints per file | The largest file a checkpoint keeps (1–2048); a bigger one is still changed but can't be put back. | 64 MB |
| Hidden files | `hide-hidden` leaves hidden, system and dot entries out of the folder browsers and `/tree`; `show-hidden` lists them. | `show-hidden` |
| Tree max entries | The most entries ⊞ expand all opens in `/tree` and `/vault`, and the text tree prints where there is no pane (1–10000). | 500 |
| Tree show sizes | `/tree` and `/vault` show each file's size. | on |
| Max view image | Pictures one `view_image` call loads, and pages one `read_pdf` call with pictures draws (1–100). | 10 |
| Max search results | The most rows one `search_files` or `unc_search` call returns (1–5000). | 200 |
| Draft editor | The program `/draft` opens (`code --wait`, `notepad`…); it must wait for the file to close. Works with *File tools* off. | empty (the system's editor for `.txt` files) |
| Code editor | The program `/code` opens a folder or file with (`code`, `cursor`, a quoted path). Works with *File tools* off. | empty (VS Code) |

What *Delete to Recycle bin* can't send to the bin is gone for good: a file on a share or removable drive (a purge there asks first), one too big for the bin, and a command's or script's deletes.

#### Image

| Setting | What it does | Default |
|---|---|---|
| Image tools | Offers `view_image`, `image_info`, `image_edit` and `set_splash_image` (with or without *File tools*), over pictures in the working directory and the profile's `images` and (to look at) `downloads` folders; with a browser found, `render_picture`, `render_chart` and `render_collage` too. | off |
| Edit quality | The JPEG (or JPEG XL, HEIF) quality `image_edit` uses when the model gives none (1–100). A Mac writes no JPEG XL. | 90 |
| Keep metadata | Metadata `image_edit` keeps: `none`, `basic` (author, date taken, camera…) or `all` (basic plus GPS position). | `none` |
| Edit mode | `beside-original` writes an edit to a new file beside the source; `overwrite-original` replaces the source without asking. For `image_edit` and the picture windows' right-click menu. | `beside-original` |
| Edit output | Where `image_edit` writes when the model names no `to`: a folder under the profile's `images`. Empty writes beside the source. Not one of the app's picture folders (`comfy`, `camera`, `screen`, `pasted`, `render`, `home-cameras`), or a folder inside one. | empty (beside the source) |
| Image viewer | Where a double-clicked picture opens: empty for the [picture viewer](INTERFACE.md#the-picture-viewer), `system` for the system's app, or a command given the path (`mspaint`). Works with *Image tools* off. | empty (the picture viewer) |

#### Video

| Setting | What it does | Default |
|---|---|---|
| Video tools | Offers `play_video` and `video_control`, which play a video file from the working directory and pause, seek or close it ([Video](TOOLS.md#video)). | off |
| Video player | Where `/view`, `/video` and `play_video` play a file: `video-window`, `webui-window` (the [Video tab](INTERFACE.md#the-video-tab), else the window) or `default-app`. With no window that can play it, the default app. | `video-window` |

#### UNC

Network shares and folders outside the working directory ([UNC shares](TOOLS.md#unc-shares-and-outside-folders); on a Mac, [UNC shares on a Mac](TOOLS.md#unc-shares-on-a-mac)). The rows work like the [SQL](#sql) tab's, over `unc.json`.

| Setting | What it does | Default |
|---|---|---|
| UNC tools | Offers `unc_shares`, `unc_search`, `unc_info`, `unc_read`, plus `unc_fetch` while *File tools* is on. | off |
| UNC writes | The master switch for changes: a share with `access: readwrite` also gets the write, move, copy and delete tools. Changes are permanent. | off |
| UNC shares | As *SQL connections*, over `unc.json`; Edit's test lists the root under its account. | empty |

#### Git

| Setting | What it does | Default |
|---|---|---|
| GitLib tools | Offers the built-in git tools (status, log, diff, stage, commit…) over the working directory's repository; off, git goes through the shell. The Ralph loop and `/code audit` still read it, never write. | off |
| Diff max lines | Where a `gitlib_diff` patch is cut (20–5000). | 500 |
| Log max commits | Commits `gitlib_log` returns by default (1–200). | 20 |
| User email | The `user.email` `/gituser` writes into the repository's config. Isolated git also uses it when your git settings set none, GitLib tools on or off; Windows only ([Mac](MAC.md#shell-isolation)). | empty |
| User name | The `user.name` `/gituser` writes beside it, and isolated git's fallback as for the email. | empty |

### Apps

The apps and services the tools reach. `/claude`'s settings are on `/settings` › Frontier › [Anthropic](#anthropic).

#### Docker

| Setting | What it does | Default |
|---|---|---|
| Docker tools | Offers the read-only Docker tools (containers, logs, inspect, stats, resources, compose); `/docker` works either way. See [Docker](TOOLS.md#docker), [Docker on a Mac](TOOLS.md#docker-on-a-mac). | off |
| Docker writes | The master switch for the model's changes: `docker_lifecycle`, `docker_pull`, `docker_remove` and `docker_prune`. Every call asks first; headless refuses them unless `--allow docker`. | off |
| Docker engine pipe | The engine's named pipe (`docker_engine` is Docker Desktop's). On a Mac the row is *Docker engine socket*, the engine's Unix socket; empty finds it as the `docker` command does. | `\\.\pipe\docker_engine` (on a Mac, found) |

#### ComfyUI

| Setting | What it does | Default |
|---|---|---|
| ComfyUI tools | Offers `generate_image` once *URL* is set and a workflow is installed. | off |
| URL | The ComfyUI server, often on your LAN (`http://gpu-box:8188`). | empty |
| Test connection | Asks the server for its version with the saved URL. | — |
| Workflows | Your installed workflows; the ticked ones are offered to the model, and `/comfy imagine <name>` can still use a hidden one. **+ New workflow** adds one ([Managing workflows](TOOLS.md#managing-workflows)). | none offered |
| Timeout | How long to wait for one generation, queue included (10–3600). | 300 seconds |
| Max images per call | The most pictures one `generate_image` call or `/comfy imagine --count` makes (1–16). | 5 |
| Reinforce negatives | When the model writes the prompt, adds a few negative tags where the image model tends to drift. | on |
| Show prompts | Shows the `prompt:`, `negative:` and `params:` lines under each picture. | on |
| Picture strip | The session's pictures as thumbnails above the input line: with the line empty, ←/→ highlight one, Enter opens it; **×**, or **🎞️** on the rule under it, hides the strip until **🎞️**. Also rules the Web UI's picture drawer. | on |

#### YouTube

| Setting | What it does | Default |
|---|---|---|
| YouTube tools | Offers the [YouTube tools](TOOLS.md#youtube): search, and playback where *Open links in* says. The [video window](INTERFACE.md#the-video-window) needs WebView2 on Windows, or macOS 14+. | off |
| API key | A YouTube Data API v3 key from the [Google Cloud Console](https://console.cloud.google.com/). Search works without it; it adds playlists, the date, rating and title orders and strict safe search. Saved encrypted. | empty |
| Max results | Results a search lists (1–20). | 8 |
| Search order | `relevance`, `date` (newest first), `views`, `rating` or `title`, unless a search names one. Without a key, `date`, `rating` and `title` sort by relevance, and the answer says so. | `relevance` |
| Safe search | How much restricted content a search leaves out: `none`, `moderate` or `strict`. | `moderate` |
| Region | A two-letter country code (`US`, `GB`) a search asks for; empty for any. | empty (any region) |
| Language | A language code (`en`, `es`) whose results rank higher; empty for any. | empty (any language) |
| Open links in | Where videos play: `youtube-window`, `browser-window` (else the default browser), `default-browser` or `webui-window` (the [Video tab](INTERFACE.md#the-video-tab)). Covers `youtube_play`, `/youtube play` and its lists, the video window's links, and `open_url` on a video link under *YouTube tools*. The model can't see or steer a video in a browser. | `youtube-window` |
| Autoplay | Whether a played video starts at once or waits for play. | on |
| While speaking | What a playing video (a video file too) does while the app speaks or listens: `pause`, `duck` (to 15 %) or `none`. | `pause` |

#### Obsidian

| Setting | What it does | Default |
|---|---|---|
| Obsidian tools | Offers the vault tools (search, list, read, links, daily, write, properties, move) once a vault is set. | off |
| Vault | The vault's folder (the one holding `.obsidian`), separate from the working directory. A `README.md` at its root is read before other vault work. | empty |
| Allow delete (.trash) | Offers `vault_delete`: a note or attachment goes to the system's bin or the vault's `.trash`, as the vault's *Deleted files* setting says. | on |

#### HuggingFace

| Setting | What it does | Default |
|---|---|---|
| Hugging Face tools | Offers the [Hugging Face tools](TOOLS.md#hugging-face): search models, list a repo's quants with what fits this PC, read a model card. Read-only; `/hf` works either way. | off |
| Access token | A read-only access token (huggingface.co › Settings › Access Tokens): raises the rate limit, opens gated repos to `/hf` and the tools, and installs gated models once you accept their terms. Sent only to huggingface.co; saved encrypted. | empty |

### Admin

Network checks, event logs, services, scheduled tasks and Active Directory ([Admin](TOOLS.md#admin)). On a Mac, Network, EventLog (the Mac's own logs) and Directory work; Services and Tasks are Windows only ([MAC.md](MAC.md#what-works)).

#### Network

See [Network](TOOLS.md#network).

| Setting | What it does | Default |
|---|---|---|
| Network tools | Offers `net_dns`, `net_ping`, `net_trace`, `net_port`, `net_tls` and `net_http`, one host a call, held to the reach, host lists and turn budget. `/net` works either way. | off |
| Network tools reach | What a host may resolve to: `same-as-web` follows *Web › Browser network mode*; `internet`, `lan` or `both` for these tools alone. | `same-as-web` |
| Max hosts per turn | Distinct hosts (by address) the model's calls may reach in one turn, advisors' included (1–64). A Ralph run, `/loop` or camera watch gets this many for the whole run. | 8 |
| Max ports per turn | Distinct ports `net_port`, `net_tls` and `net_http` may try in one turn (1–256); one budget for a whole automation run. | 32 |
| Allowed hosts | If set, the only hosts reached: names, `*.corp.example` wildcards or address blocks (`10.20.0.0/16`). A bad entry is refused as you type. | empty (anything the reach admits) |
| Denied hosts | Hosts never reached, in the same forms (a name by its addresses too); wins over the allowed list. | empty |

#### EventLog

See [Event logs](TOOLS.md#event-logs). On a Mac only *Event log tools*, `local` in *Computers* (not offered, only `.logarchive` folders are read), the max events, the scan limit and `local`'s `detail` in `eventlog.json` apply ([Event logs on a Mac](TOOLS.md#event-logs-on-a-mac)).

| Setting | What it does | Default |
|---|---|---|
| Event log tools | Offers `eventlog_logs`, `eventlog_search`, `eventlog_summary` and `eventlog_event`, read-only, over the offered computers and the working directory's `.evtx` files. `/eventlog` works either way; the on/off page's `o` opens *Computers*. | off |
| Computers | As *SQL connections*, with `local` (the computer running NeonSidekick) first. Edit's test reads the newest System event; with none offered, the tools read `.evtx` files alone. | `local` |
| Max events | Events a search lists when the model names no `limit`, and a page of `/eventlog` (1–100). | 20 |
| Scan limit | The most events one search reads before it stops and says how far back it got (1,000–30,000); a quarter of it on a remote computer. | 20,000 |

#### Services

See [Services](TOOLS.md#services). The computer rows work like EventLog's, over `services.json`.

| Setting | What it does | Default |
|---|---|---|
| Service tools | Offers `service_list` and `service_info`, read-only, over the offered computers; with *Service writes* also `service_control` and `service_start_type`. `/services` works either way. | off |
| Service writes | The master switch for start, stop, restart and start type. Each call asks first, only on a `readwrite` computer within its `control` and `controlActions`; never a driver or protected service, never headless. | off |
| Computers | As *EventLog › Computers*. Edit: host, sign-in, access, the services visible, and under `readwrite` what may change, the actions allowed and its own protected list; its test lists the services. | `local` |

#### Tasks

See [Scheduled tasks](TOOLS.md#scheduled-tasks). The same rows over `tasks.json`.

| Setting | What it does | Default |
|---|---|---|
| Task tools | Offers `task_list` and `task_info`, read-only; with *Task writes* also `task_control`. `/tasks` works either way. | off |
| Task writes | The master switch for `task_control` (run, end, enable, disable). Each call asks first, only on a `readwrite` computer within its `control` and `controlActions`, never headless; a privileged task's run, end or enable needs `privileged` in the entry. | off |
| Computers | As *Services › Computers*, with the folders visible in place of services and *Privileged* in place of the protected list; its test lists the tasks. | `local` |

#### Directory

See [Active Directory](TOOLS.md#active-directory). Always read-only. On a Mac: Kerberos only, no `current` ([Active Directory on a Mac](TOOLS.md#active-directory-on-a-mac)).

| Setting | What it does | Default |
|---|---|---|
| Directory tools | Offers `ad_user`, `ad_group`, `ad_memberof`, `ad_computer`, `ad_find`, `ad_ou` and `ad_domain` over the offered domains; the directory is never written. A list's `to` writes a CSV, only with *File tools* on and not in plan mode. `/ad` works either way. | off |
| Domains | As *SQL connections*, with `current` (the domain this computer is joined to, if any) first. Edit: name, server, base, LDAPS, sign-in and detail; its test binds, reads the root object and finds a user. | `current` when joined, else none |

### Databases

The six database families, each read-only unless you choose `read-write` and the connection's entry allows it ([How the database tools work](TOOLS.md#how-the-database-tools-work)).

* **Statement kinds** (the *… statements allowed* checklists): changing data, deleting, creating, changing structure, dropping, upkeep, procedures and triggers (for SQLite and DuckDB, settings), and reading.
* **A statement** needs the kind of every change in it; with none ticked, the `_execute` tool isn't offered.

#### SQL

| Setting | What it does | Default |
|---|---|---|
| SQL tools | Offers the SQL Server tools (connections, tables, columns, describe, relationships, indexes, query, explain, profile) over `sql.json`'s connections, each held to its own database. | off |
| SQL mode | `read-only`: the tools only read. `read-write`: `sql_execute` too, on connections marked `"access": "readwrite"`, each change asking you ([Read-write mode](TOOLS.md#read-write-mode)). | `read-only` |
| SQL statements allowed | Under `read-write`, the kinds of statement `sql_execute` may run (a checklist). | changing data, creating, reading |
| SQL connections | Both `sql.json` files' connections: Space offers one (none until you do; a hidden one is invisible to every tool), Enter opens its actions, Del deletes it ([Managing connections](TOOLS.md#managing-connections)). | empty |
| SQL max rows | Rows `sql_query` returns unless the call says otherwise (1–100000). | 100 |
| SQL query timeout | How long one batch may run on the server (1–600). A profile's passes share it. | 30 seconds |
| SQL query result max chars | The most characters of table a database query or change returns, every family (1000–1000000). Explain and profile answers keep to 6,000 at most. | 32,000 |

The other database tabs work like this one, over `mysql.json`, `sqlite.json`, `duckdb.json`, `postgres.json` and `oracle.json`.

#### MySQL

| Setting | What it does | Default |
|---|---|---|
| MySQL tools | Offers the MySQL tools, for MySQL 8.0.16+ and MariaDB 10.2+, each connection held to its own database. | off |
| MySQL mode | As *SQL mode*, with `mysql_execute`. | `read-only` |
| MySQL statements allowed | As *SQL statements allowed*, for `mysql_execute`. | changing data, creating, reading |
| MySQL connections | As *SQL connections*; Edit's test warns when the account could change data. See [MySQL and MariaDB](TOOLS.md#mysql-and-mariadb). | empty |
| MySQL max rows | As *SQL max rows*, for `mysql_query`. | 100 |
| MySQL query timeout | How long one statement may run (1–600). A profile's passes share it. | 30 seconds |

#### PostgreSQL

| Setting | What it does | Default |
|---|---|---|
| PostgreSQL tools | Offers the PostgreSQL tools, each connection held to its own database (and to its schema or schemas when its entry names them). | off |
| PostgreSQL mode | As *SQL mode*, with `postgres_execute`. | `read-only` |
| PostgreSQL statements allowed | As *SQL statements allowed*, for `postgres_execute`. | changing data, creating, reading |
| PostgreSQL connections | As *SQL connections*. In Edit the database is required, *Schemas* optional (none: every schema), the first ticked first on the search path ([keys](INTERFACE.md#pane-keys)); its test warns when the role could change data. See [PostgreSQL](TOOLS.md#postgresql). | empty |
| PostgreSQL max rows | As *SQL max rows*, for `postgres_query`. | 100 |
| PostgreSQL query timeout | How long one statement may run (1–600). A profile's passes share it. | 30 seconds |

#### Oracle

| Setting | What it does | Default |
|---|---|---|
| Oracle tools | Offers the Oracle tools, each connection held to its schema or schemas. | off |
| Oracle mode | As *SQL mode*, with `oracle_execute`. | `read-only` |
| Oracle statements allowed | As *SQL statements allowed*, for `oracle_execute`. | changing data, creating, reading |
| Oracle connections | As *SQL connections*. In Edit, *Schemas* ticks the ones the connection may reach (none: the user's own), the first ticked current ([keys](INTERFACE.md#pane-keys)); its test warns when the account could change data. See [Oracle](TOOLS.md#oracle). | empty |
| Oracle max rows | As *SQL max rows*, for `oracle_query`. | 100 |
| Oracle query timeout | How long one statement may run on the server (1–600). A profile's passes share it. | 30 seconds |

#### SQLite

| Setting | What it does | Default |
|---|---|---|
| SQLite tools | Offers the SQLite tools (databases, tables, describe, query, explain, profile) over the databases `sqlite.json` names. While on, the shell and file tools keep out of SQLite files ([SQLite](TOOLS.md#sqlite)). | off |
| SQLite mode | `read-only`: the tools only read. `read-write`: `sqlite_execute` too, one change per call, each asking first. | `read-only` |
| SQLite statements allowed | Under `read-write`, the kinds of statement `sqlite_execute` may run (a checklist). | changing data, creating, reading |
| SQLite databases | As *SQL connections*, over `sqlite.json`; Edit's test opens the file read-only and counts the tables. | empty |
| SQLite sandbox files | The model may also open any SQLite file in the working directory by path, and create one there. | on |
| SQLite max rows | As *SQL max rows*, for `sqlite_query`. | 100 |
| SQLite query timeout | How long one statement may run before it is stopped (1–600). A profile's passes share it. | 30 seconds |

#### DuckDB

| Setting | What it does | Default |
|---|---|---|
| DuckDB tools | Offers the DuckDB tools (databases, tables, describe, query, explain, profile) over the databases `duckdb.json` names and the working directory's data files. While on, the shell and file tools keep out of DuckDB files ([DuckDB](TOOLS.md#duckdb)). | off |
| DuckDB mode | `read-only`: the tools only read. `read-write`: `duckdb_execute` too, one change per call, each asking first. | `read-only` |
| DuckDB statements allowed | Under `read-write`, the kinds of statement `duckdb_execute` may run (a checklist). | changing data, creating, reading |
| DuckDB databases | As *SQL connections*, over `duckdb.json`; Edit's test opens the file read-only and counts the tables. | empty |
| DuckDB sandbox files | The model may also read the working directory's DuckDB, CSV, Parquet and JSON files by path, and create a database there. | on |
| DuckDB max rows | As *SQL max rows*, for `duckdb_query`. | 100 |
| DuckDB query timeout | How long one statement may run before it is stopped (1–600). A profile's passes share it. | 30 seconds |

### Devices

The camera, screen, monitor and printer tools.

#### Camera

| Setting | What it does | Default |
|---|---|---|
| Camera tools | Offers `camera_capture`, so the model can ask you for a photo; never headless or to an embedded model without vision. `/camera` works either way. On a Mac: macOS 14 or later. | off |
| Shutter | `user`: you see the request and take, retake, send or decline the photo ([keys](INTERFACE.md#pane-keys)); the Web UI offers **Take and send** (no preview) or **Cancel**. `model`: you allow or deny, and the app takes it. | `user` |
| Preview | `live`: a [camera window](INTERFACE.md#the-camera-window) shows the picture while you frame it. `post`: the picture viewer opens on the photo. `off`: no window. | `live` |
| Device | The camera, by its system name (of two with one name, the one chosen). `(first camera)`, or one not connected, uses the first. | empty (the first camera) |
| Resolution | The size asked for (`640x480`, `1280x720` or `1920x1080`); the camera uses its nearest. | `1280x720` |
| Keep in sessions | Keeps photos, and Home Assistant camera stills, in stored sessions. Off, a line naming the photo is kept instead. | off |
| Watch interval | How often `/camera watch` looks (2–3600). | 10 seconds |
| Watch change | How much of the picture must change to count (1–100). `--camera-check` prints your camera's noise. | 8 % |
| Watch unprompted | On, the model is shown a changed picture unasked when nothing else is going on. Off, it rides your next message. | off |
| Watch min gap | The least time between unprompted watch turns (30–3600). | 120 seconds |

#### Screen

| Setting | What it does | Default |
|---|---|---|
| Screen tools | Offers `screen_capture` and `screen_list`, so the model can see a monitor or window; never headless or to an embedded model without vision. On a Mac: macOS 14 or later, with the [Screen Recording permission](MAC.md#install-and-first-run). | off |
| Policy | `ask`: asks you first, naming what would be captured and why. `allow`: taken without asking. | `ask` |
| Preview | The picture viewer opens on each screenshot, so you see what was sent. | on |
| Keep in sessions | Keeps screenshots in stored sessions. Off, a line naming the screenshot is kept instead. | off |

#### Monitors

Windows only.

| Setting | What it does | Default |
|---|---|---|
| Monitor tools | Offers the [monitor tools](TOOLS.md#monitors) (`monitor_list`, `monitor_input`, `monitor_layout`, `monitor_setup`); changes ask first, and only with the pane. `/monitors` works either way. | off |
| Profile monitor setup | The saved monitor setup applied when this profile loads, at start or on a switch; `none` leaves the monitors alone. Works even with *Monitor tools* off. | none |

Each monitor's input names, hidden inputs, *This PC's input* and the saved setups are set per profile on the [monitors pane](INTERFACE.md#the-monitors-pane); a plain `/profile reset` keeps them, and `/settings import` drops the PC's input picks and the setups.

#### Print

| Setting | What it does | Default |
|---|---|---|
| Print tools | Offers `list_printers` and `print_file`; `/print` works either way. On a Mac they print through CUPS, to the printers in System Settings. | off |
| Policy | `off`: list printers only. `ask`: each print waits for your yes (refused headless unless `--allow print`). `allow`: prints without asking. `/print` never asks. | `ask` |
| Default printer | Where a print goes when none is named. | empty (the system default) |
| Font size | The body text size for printed listings and Markdown (6–24). | 10 pt |
| PDF engine | What makes PDFs for `convert_to_pdf` and `/pdf`: `auto` (a Chromium browser, else Microsoft Print to PDF), `browser` or `printer` (Windows only). Editing a PDF always needs the browser ([Making PDFs](TOOLS.md#making-pdfs)). | `auto` |

### Home

The household's tools.

#### HomeAssistant

| Setting | What it does | Default |
|---|---|---|
| Home Assistant tools | Offers the Home Assistant tools (`ha_overview`, `ha_states`, `ha_history`, `ha_camera`, `ha_lights`, `ha_scene`, `ha_media`, `ha_todo`, `ha_call_service`, `ha_assist`) once a URL and token are set. | off |
| URL | Your server (`http://localhost:8123`, or one on your LAN). | empty |
| API key | A long-lived access token (your Home Assistant profile › Security), saved encrypted; empty clears it. | empty |
| Test connection | Asks the server for its version with the saved URL and token. | — |
| Action policy | `off`: read only. `ask`: lights, scenes, media and to-do lists run; anything else (a switch, script, automation, a sentence for Assist) asks first, refused headless unless `--allow ha`. `allow`: everything runs. `/ha` never asks. | `ask` |
| Assist agent | The conversation agent `ha_assist` and `/ha say` use. | empty (Home Assistant's default) |
| Timeout | How long one request may take (2–60); a camera's picture gets at least 15 s. | 10 seconds |

The services that run unasked under `ask` can be changed in `profile.json` (`HomeAssistantSafeServices`); adding `conversation.process` there lets `ha_assist` run unasked.

#### Shopping

| Setting | What it does | Default |
|---|---|---|
| Shopping tools | Offers the shopping list's tools ([Shopping list](TOOLS.md#shopping-list)); the list and stores live in the profile's `db\shopping\shopping.db`. | off |
| Shopping list | Enter opens the shopping list, as `/shopping` and the toolbar's 🛒 do. | — |
| Shopping stores | Enter opens the stores' manager: add, rename or remove a store, choose the one the list is ordered for, and edit its layout (`l`). | — |

## MCP servers (`/mcp`)

Outside programs that give the model more tools.

### Servers

One row per server in `mcp.json` (the profile's, then the home's; the profile's entry wins on a name clash), with its state: `connected · N tools`, `connecting`, `needs sign-in`, `signing in…`, `failed: …` or `off`. Enter or Space turns one on or off; Enter on a failed one retries, and on a needs-sign-in one signs in (`s` too; Esc calls a waiting sign-in off). A connected server's footer says how it asks and how long its notes are: `notes 2000 of 5000 chars` when cut, `notes left out (over 6000 in all)` when every server's together are too long. Below: `edit profile mcp.json`, `edit global mcp.json`, `reload`, and any skipped entries.

### Tools

Every connected server's tools, as `<server>__<tool>`, with their descriptions; Enter or Space switches one. While a server offers resources, the built-in `mcp_read` heads the list. A tool that asks before each call (by its server's `"ask"`) is tagged `asks` (typing `asks` filters to them), and its footer says whether it asks or is allowed for this session. With two or more servers, a second tab row shows one server's tools.

### Options

| Setting | What it does | Default |
|---|---|---|
| MCP servers enabled | The master switch: every enabled server starts at launch and its tools are offered. | off |
| MCP connect timeout | How long a server gets to connect and list its tools (5–300). | 30 seconds |
| MCP keep in sessions | Keeps the pictures MCP tools return in stored sessions. Off, a line naming each picture is kept instead. | off |

## Custom commands (`/commands`)

Your own `/name` prompts ([Custom commands](COMMANDS.md#custom-commands)) on the Commands tab; the setting on Options.

### Options

| Setting | What it does | Default |
|---|---|---|
| Global commands | Reads the home folder's `commands` folder, shared by every profile. Off, this profile sees and writes only its own; `--global` is refused. | on |

## System prompt (`/usage`)

The Prompt, Tools and Skills tabs of `/usage` (`/usage prompt`, `tools`, `skills`) are a read-only view of what the next request sends the model: the prompt section by section, every tool, and the skills block. `/profile persona`, `/profile operata` and `/profile vocalia` open its three files in your editor (`reset` restores the default); `/profile push|pull persona|operata|vocalia <name> [overwrite]` copies one to or from another profile.

### Prompt

The system prompt section by section, each with its status:

* **Persona** (built in, under the profile's name, or `persona.md`)
* **Operata** (built in, or `operata.md`)
* **Project notes** (`NEON.md`, else `AGENTS.md`, else `CLAUDE.md`; see *Project file*)
* **Memory**
* **MCP server notes** (what connected servers say about their tools; a server's `"instructions": false` leaves its notes out)
* **Voice directive** (`vocalia.md`, when it has text; spoken turns only)

### Tools

Every tool the reply may call, grouped as on `/tools` (plus one group per MCP server, and Plan in plan mode), with the description the model reads. Switched-off tools are left out.

### Skills

The skills block's directive, word for word, then each skill the model is offered. Each shows its scope (profile, global or external), whether it's locked, its description, its `SKILL.md` file and any warning from loading it. When the catalog isn't sent, the heading says why (*Agent skills* or *Model › Offer tools* off).
