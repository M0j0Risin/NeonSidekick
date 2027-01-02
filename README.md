# <img src="assets/icon.svg" alt="" height="32"> Neon Sidekick
[![Release](https://img.shields.io/github/v/release/M0j0Risin/NeonSidekick)](https://github.com/M0j0Risin/NeonSidekick/releases/latest)
![License](https://img.shields.io/github/license/M0j0Risin/NeonSidekick)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512bd4?logo=dotnet)
![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat&logo=windows&logoColor=white)
![macOS](https://img.shields.io/badge/macOS-Apple%20Silicon-000000?logo=apple&logoColor=white)

Neon Sidekick is an AI agent with a feature-rich terminal user interface, built primarily for local inference with frontier capabilities. It's one app for research, IT and admin work, software development, smart home and creative projects.

Native tools help models work efficiently (see [Tools](docs/TOOLS.md)). Search the web, download files, create documents, write code, design databases, take notes in Obsidian, examine your computer's event logs, control smart home devices, generate images and many more. 

Tools are provided to edit skills and commands with and without the model's help. Automatic reflection learns and improves skills as you work. Share skills and commands between profiles or keep them separate. Convert skills into commands and vice-versa. Quickly reference commands, tools, skills, files and folders in chat with intelligent auto-complete and direct mentions.

For developers, there are tools for planning, building and auditing code projects. `Plan mode` builds Ralph-loop-friendly plans. `Gap review` finds and closes gaps in plans. Then, execute plans with or without a `Ralph loop`. Frontier models can stay out of the way entirely, run the whole plan, simply advise during planning or confirm at key points. `Code audit` finds issues in commits (ranges or branches) and feeds its findings back into `Plan mode` for continuous integration.

Full keyboard and mouse support with on-screen menus for easy edits. There are 68 terminal themes to choose from and customizable toolbars. Beyond the terminal, windows open for a web browser, pictures, videos and logs. A built-in Web UI lets you use it on the go. Voice and MIDI-device support add unique options for accessibility.

Just for fun, `botchat` lets your profiles (and you) chat with eachother in a continuous, topic-driven group conversation with limited tools; optionally with spoken character voices and image output.

<p align="center">
  <img src="assets/screenshots/screen_splash.png" alt="Neon Sidekick screenshot" width="50%">
</p>
<p align="center">
  <b>v0.6.0 releasing soon!</b>
</p>

## Privacy first, No black box

- With an embedded model, your entire conversation stays self-contained within the app; only tools you turn on can reach outside it.
- With a local OpenAI-compatible endpoint like LM Studio, Ollama or Unsloth the conversation can also remain on your computer or network.
- Frontier models all have their own policies for what they keep, but every attempt has been made to maintain maximum privacy within their respective frameworks.
- Sessions and checkpoints allow rename, restore, rewind, tangent, copy, export, purge and undo operations.
- `/usage` shows **everything** the model is sent: the entire system prompt, every tool and every skill.
- `/bench` provides benchmark tests to quickly validate model responses and reasoning levels.
- `/private` allows unlogged sessions with deletes handled discreetly.
- Modify any profile's `persona` (general behavior) with the included templates or create your own.

## Local first, Frontier flexible

- One self-contained app: it installs no services or background daemons and requires no .Net runtime.
- Optimized for local, single-GPU workflows.
- Purpose-built tools recover when small local models fumble a call.
- Flexible auto-compaction for local and frontier models alike.
- Multiple `profiles` and `advisors` allow local and frontier models to be freely mixed for any workflow.
- Keys, passwords and sign-ins are saved encrypted and never put in the conversation or logs.
- Shell policy, police and isolation modes to secure the processes and builds run by models.
- `/shell doctor` checks your shell configuration and offers solutions for common isolation problems.

## Embedded server

On Windows or an Apple Silicon Mac, the app can run a model itself, privately, on a built-in llama.cpp.

- A starter catalog of suggested models is included, ready to download; each with tools, vision and drafter support.
- Browse Hugging Face (`/hf`) with simple filters, see which quants fit your computer, and install more into your own catalog.
- GPU layers, KV cache and context adjust automatically to fit your VRAM budget and quality preferences.
- Available reasoning levels adjust automatically per-model.
- Customizable sampling settings adjust automatically for thinking and non-thinking modes.
- Selectable vision projectors and drafters.
- Simple aliasing for local models with extremely long or complex names.
- Intelligent `VRAM-only` mode keeps every model layer in VRAM or a Mac's unified memory.
  * Only the prompt cache can grow in system RAM, up to 8 GB by default.
  * Optional `idle sleep` automatically frees GPU resources when not in use.
- Support for optimized NVFP4 quants on NVIDIA Blackwell GPUs, RTX 50 series or newer (Windows only).

## Local servers

Full support for most OpenAI-compatible LLM servers on your machine or network; add one by URL, or let the app scan for it.

- LM Studio
- Ollama
- SGLang
- vLLM
- Unsloth
- llama.cpp

Your LLM servers in Docker containers can be managed too (Windows only).

## Frontier servers

Connect a frontier model as your main model, an advisor or both; an advisor gets read-only tools. Claude Code is a subscription, so you must have logged in as your account in the terminal first. The other APIs simply use the key you provide (stored encrypted) and bill per message.

- Claude Code: your subscription, via MCP through the CLI; the selected model works with Neon's skills and tools only.
- Anthropic API
- OpenAI API
- Gemini API
- OpenRouter API

## Shell safety

The file tools are restricted to the working directory by design, so they police themselves. Every other tool has file and network safety built-in relative to the job it does, but the shell can do almost **anything**. So, the shell tools must be held by three **tiers** which you can set to fit your needs from completely **locked down** to the **wild west!**

**Tier 1** - The `shell policy` decides whether the model gets a shell at all, and whether a command not on your `allowed list` asks first.

- 🚫 **off** (default)
  * No shell or script tool is offered. The model is restricted to offered native `/tools` only.
- 🔒 **ask**
  * You approve or deny each command not on the `allowed list`.  
- 🚀 **yolo**
  * Commands run unasked; the `shell police` still check for infractions when enabled.

**Tier 2** - The `shell police` monitor their jurisdictions for infractions with varying attention.

- 🥷 **off**
  * All commands run unchecked by the police. Good luck!
- 👮 **patrol** (default)
  * Checks each command's text before it runs. Infractions cancel the command with no advice to work around it.
- 🕵️ **detective**
  * As patrol, and watches any other programs a command starts (Windows only).

  **Jurisdictions:** areas the shell police must monitor for infractions when enabled, all on by default.

  - 🚧 **Outside and trusted paths (required for police)**: the model can't name a path outside the working directory or the app's own files in a shell command.
  
  - 🤐 **Forbidden strings**: the model can't run a command holding a blocklisted string, such as a disk wipe or a force push, in any case or spacing.
  
  - 📜 **Project file**: the model can't rewrite its own project instructions (`NEON.md`, `AGENTS.md` or `CLAUDE.md`) in the working directory without asking.
  
  - 🛢️ **Database commands**: the model can't use the shell to get around the native database tools, which keep databases read-only unless you allow writes.
  
  - 🏛️ **Admin commands**: the model can't use the shell to get around the native admin tools, which ask before making any changes.

**Tier 3** - `shell isolation` runs the shell in a container, as an unprivileged identity ([Sandbox on a Mac](docs/MAC.md#shell-isolation)).

- 🦋 **unisolated** (default)
  * Shell commands run normally, with your own identity and rights.  
- 🫧 **isolated**
  * The operating system holds the permissions boundary, so even a command that slips past the police can't write outside the working directory, read your personal files, or reach local servers and Docker. On a Mac, credentials are blocked but [your other files stay readable](docs/MAC.md#shell-isolation).

  **Network:** under isolation, the container's network can be cut off or opened as needed.

  - 🧱 **none** (default): no network at all.
  
  - 🌍 **internet**: the whole internet.
  
  - 🏡 **lan**: your private local network.
  
  - 🌉 **both**: the internet and your private local network.
  
  - 🛡️ **hosts**: Windows firewall enforces only the local machines and ports you list, plus the internet if you want it (Windows only).

## Getting started

### What you need

- **A 64-bit Windows 10 or 11 PC** or **Apple Silicon Mac**
  * Windows:  Intel or AMD processor with AVX2 (from about 2015 on)
  * Mac: M1 and later
  * No .NET runtime required.
  
- **Windows Terminal:** the app is built for it. It comes with Windows 11; on Windows 10, install it from the Microsoft Store.
  * On a Mac, [iTerm2](https://iterm2.com) works best ([why](docs/MAC.md#install-and-first-run)); Terminal.app works, with less.
  
- **A language model:** an [embedded](#embedded-server) one the app runs itself, one on [your own server](#local-servers), or a [frontier model](#frontier-servers).
  * For local models, a graphics card with **16 GB of VRAM or more** (NVIDIA with driver 580 or newer, or any Vulkan card) **or an Apple Silicon Mac.**
  
  * A larger graphics card with **32 GB of VRAM or more** can run the biggest (20-35B) quants in the default embedded catalog and many more on Hugging Face. Most local testing for this app was done on Windows 11 and a GeForce RTX 5090 with 32 GB VRAM and 64 GB system RAM.
  
  * Support for highly-intelligent models on smaller cards is limited. But, many smaller models, including the small Gemma models (E2B, E4B & 12B) can load on cards below 16 GB, including 16 GB MacBooks which share that 16 GB with the system. Gemma 4 12B, in particular, calls tools well enough and can be a good driver for some workflows. The built-in catalog and Hugging Face browsers help you choose the best quants to fit your specific hardware and context length requirements.
  
  * When running a local model isn't an option, or you want some frontier power, use the frontier servers. Frontier services are priced differently per-model. But, generally speaking, the less-expensive, lower-tier models like Anthropic's Haiku, OpenAI's GPT 6 Luna or Gemini's 3.8 Flash can keep up with most 20-35B local models for pennies. Then, use the more expensive, higher-tier models only when you need them, as a main model or advisor. 
  
  * With the Claude Code server, billing works the same as using Claude Code in the terminal where each message counts against your hourly/weekly usage. It works completely in the background and you can still use Claude Code in another terminal alongside it. It's easily the most cost-effective way to run this app with a frontier model as a daily driver. Use Haiku for the easy stuff and Sonnet, Opus and Fable for the bigger challenges. As the others, profiles using Claude Code server can function as a main model or advisor. The app also offers the `/claude` command which calls Claude Code directly in any session.

Only for some features:

- **Web pages that need a real browser, and PDFs:** Edge, Chrome or Brave (or Chromium on a Mac).
- **`/claude` and the Claude Code server:** Claude Code installed.
- **Scripts in Python or Node:** Python or Node installed.
- **`bash` on Windows:** Git Bash.
- **PowerShell on a Mac:** PowerShell 7 (`pwsh`).
- **The video and Browser windows on Windows 10:** the free Microsoft Edge WebView2 Runtime (Windows 11 has it).
- **Voice and the embedded model on Windows:** [Microsoft's Visual C++ runtime](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). Most PCs have it, and the app says so if yours doesn't.
- **The integrations:** the thing itself, such as Home Assistant, ComfyUI, Docker Desktop, an Obsidian vault or a YouTube API key.
- **Other web search:** a SearXNG server ([setup with Docker](docs/DOCKER_SEARXNG_WIN_MAC.md)), or an MCP web-search server.
- **On a Mac?** A few features need Windows or macOS 14; [On a Mac](docs/MAC.md) covers setup and every difference.

### Install

1. Download `NeonSidekick-v<version>-win-x64.zip` from the [Releases page](https://github.com/M0j0Risin/NeonSidekick/releases).
2. Unzip it into any folder and run `NeonSidekick.exe`. Keep everything in the folder together.
3. The app isn't signed, so Windows may say it protected your PC: choose **More info**, then **Run anyway**.

On a Mac:

1. Download `NeonSidekick-v<version>-osx-arm64.tar.gz` from the same page and unpack it (double-click, or `tar -xzf`).
2. The build isn't notarized, so clear macOS's quarantine once: `xattr -dr com.apple.quarantine NeonSidekick-v<version>-osx-arm64`.
3. In iTerm2 (recommended) or Terminal, run `./NeonSidekick` in that folder. Keep everything in the folder together.
4. When macOS asks whether the app may use its Keychain key, choose **Always Allow**. For the Ctrl+Option shortcuts, let Option act as Meta ([how](docs/MAC.md#install-and-first-run)).

Each download's `.sha256` file checks it arrived intact (`Get-FileHash` on Windows, `shasum -a 256` on a Mac).

At first start, **Connect a model** walks you through connecting a server and picking a model. Follow the on-screen help for more info.

### Updating

- **In the app:** at each start it asks GitHub for a newer release, sending nothing about you. `/update` shows what's new, and the new version installs when you quit. *Check for updates at start* in `/settings` turns the asking off.
- **Checked first:** Windows and Apple don't vouch for the app, but every update must carry the project's own signature. Details and the way back: [Updating](docs/COMMANDS.md#updating).
- **By hand:** unpack the new version into a fresh folder; on a Mac, clear its quarantine again. Your settings, memories and conversations live in `.neonsidekick`, so they carry over.

## License

GPLv3; see [LICENSE](LICENSE). The built-in metasearch is AGPL-3.0-or-later; see [its license](LICENSE-AGPL), which a release package carries as `LICENSE-AGPL`. Built on the libraries in [COMPONENTS.md](docs/COMPONENTS.md).

## Documentation

  - [The interface, in full](docs/INTERFACE.md): every key, bar and window
  - [Slash commands](docs/COMMANDS.md)
  - [Tools](docs/TOOLS.md)
  - [Settings reference](docs/SETTINGS.md)
  - [On a Mac](docs/MAC.md)
  - [Headless and scripted runs](docs/HEADLESS.md)
  - [Command-line options](docs/COMMANDLINE.md)
  - [Environment variables](docs/ENVIRONMENT.md)
  - Setup guides: [SearXNG](docs/DOCKER_SEARXNG_WIN_MAC.md), [vLLM](docs/DOCKER_VLLM_WIN.md), [SGLang](docs/DOCKER_SGLANG_WIN.md) and [Home Assistant with MQTT](docs/DOCKER_HOMEASSISTANT_WIN_MAC.md) in Docker (vLLM and SGLang on Windows only)
- For developers:
  - [Building from source](docs/BUILD.md)
  - [Components & libraries](docs/COMPONENTS.md)
  - [Test containers](docs/TESTCONTAINERS.md)