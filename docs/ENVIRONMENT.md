# Environment variables

Every variable Neon Sidekick reads. Back to the [README](../README.md).

Each starts with `NEONSIDEKICK_`, overrides a setting for one launch and is never saved. Settings are in [SETTINGS.md](SETTINGS.md), options in [COMMANDLINE.md](COMMANDLINE.md); [HEADLESS.md](HEADLESS.md) shows the variables in scripted runs.

* **Precedence:** command-line flag > variable > saved setting > default. A settings row a variable overrides says so.
* **Values:** blank means unset; word values ignore case. **on/off** also takes `true`/`false`, `1`/`0` and `yes`/`no`. A value that doesn't parse is logged and ignored.
* **Logging:** with `--log`, the log lists the variables in force, keys only as `(set)`.
* **Children:** every program the app starts (a command or script, an MCP stdio server, `llama-server`, the headless browser) inherits the environment:
  * except the secrets: every `NEONSIDEKICK_*` variable whose name holds `KEY`, `TOKEN`, `SECRET`, `PASSWORD`, `CONNECTION` or `CREDENTIAL`, and every `NEONSIDEKICK_TEST_*` one
  * an MCP server's own `env` entries still reach it.

## Contents

- [Where and who](#where-and-who)
- [LLM](#llm)
- [Embedded LLM](#embedded-llm)
- [Shell](#shell)
- [Claude](#claude)
- [OpenAI](#openai)
- [Gemini](#gemini)
- [OpenRouter](#openrouter)
- [Speech](#speech)
- [Integrations](#integrations)
- [System variables it reads](#system-variables-it-reads)
- [Test suite](#test-suite)

## Where and who

| Variable | What it does | Accepts |
|---|---|---|
| `NEONSIDEKICK_HOME` | The home folder: settings, profiles, models, llama.cpp, skills and the connection files. | A folder path. Default `%USERPROFILE%\.neonsidekick` (`~/.neonsidekick` on a Mac). |
| `NEONSIDEKICK_PROFILE` | The profile for this launch (`--profile` wins; with neither, `neon`). An unknown name exits with code 2. | A profile name. |
| `NEONSIDEKICK_PRIVATE` | *Private at start* (`--private` wins): every conversation [private](INTERFACE.md#private-conversations); `off` beats a saved on. | on/off |

## LLM

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_LLM_URL` | *Model › Server* (`--url` wins) | A base URL (`http://127.0.0.1:1234/v1`), or `embedded`, `claude-code` or `docker:<container>` (Windows only). `embedded` also turns *Embedded servers enabled* on for the run. |
| `NEONSIDEKICK_LLM_MODEL` | *Model › Model ID* (`--model` wins) | A model id, or an embedded model's id (`gemma-4-e2b`). |
| `NEONSIDEKICK_LLM_API_KEY` | *Saved servers* | The key of the server in use (with *Model › Server* blank, the saved or local server that asks for a key), in place of its saved one; no key is asked for while it's set. Never sent to another server; never logged. |
| `NEONSIDEKICK_LLM_REASONING` | *Model › Reasoning* | `none`, `low`, `medium`, `high`, `xhigh`; the nearest the model has is sent. |
| `NEONSIDEKICK_LLM_REQUEST_TIMEOUT` | *Model › Request timeout* | Seconds, above 0 and up to 3600. |
| `NEONSIDEKICK_LLM_TURN_TIMEOUT` | *Model › Turn timeout* | Seconds, above 0 and up to 21600. |
| `NEONSIDEKICK_LLM_CONTEXT` | *Model › Context length* | Tokens, a whole number above 0; used in place of the server's own figure. |
| `NEONSIDEKICK_LLM_SAMPLING` | *Sampling › Your values*, for every model | A JSON object (`{"temperature":0.6,"top_k":20}`); known fields must be in range (a seed out of range is left out, the rest kept), others pass through, saved values fill in the rest. `when_thinking` and `when_not_thinking` objects set those sets; it turns an off tab back on. |

## Embedded LLM

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_EMBEDDED_BACKEND` | *Embedded backend* | `auto`, `cuda`, `vulkan`, `cpu`; on a Mac `auto`, `metal`. |
| `NEONSIDEKICK_EMBEDDED_CONTEXT` | *Embedded context length* | Tokens: 0 (fit) or 512–1048576. |

## Shell

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_COMMAND_POLICY` | *Shell policy* (`--yolo` wins) | `off`, `ask`, `yolo`. Headless under `ask`, only allow-listed commands run. |
| `NEONSIDEKICK_SHELL_POLICE` | *Shell › Police* (`--no-police` wins) | on/off |
| `NEONSIDEKICK_SHELL_NATIVE` | *Shell › Prefer native tools* | on/off |
| `NEONSIDEKICK_SHELL_ISOLATION` | *Shell › Isolation* | on/off |
| `NEONSIDEKICK_SHELL_WATCH` | The watch of *Shell › Police* (`on` makes it `detective`; `--no-police` turns it off). Windows only ([Mac](MAC.md#shell-isolation)). | on/off |

## Claude

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_CLAUDE_CODE_EXE` | *Claude Code executable* | The Claude Code CLI's full path. |
| `NEONSIDEKICK_CLAUDE_CODE_PERMISSIONS` | *Anthropic › /claude command › Permissions* | `read-only`, `read-write`. |
| `NEONSIDEKICK_ADVISORS` | *Advisors enabled* (the model's `neon_advisor`) | on/off |
| `NEONSIDEKICK_ANTHROPIC_API` | *Anthropic API enabled* | on/off |
| `NEONSIDEKICK_ANTHROPIC_API_KEY` | *Anthropic API key* | The key as issued. Never logged. Requests are billed to its account. |
| `NEONSIDEKICK_CLAUDE_CODE_SERVER` | *Claude Code server enabled* | on/off |

## OpenAI

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_OPENAI_API` | *OpenAI API enabled* | on/off |
| `NEONSIDEKICK_OPENAI_API_KEY` | *OpenAI API key* | The key as issued. Never logged. Requests are billed to its account. |

## Gemini

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_GEMINI_API` | *Gemini API enabled* | on/off |
| `NEONSIDEKICK_GEMINI_API_KEY` | *Gemini API key* | The key as issued. Never logged. Requests are billed to its project. |

## OpenRouter

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_OPENROUTER_API` | *OpenRouter API enabled* | on/off |
| `NEONSIDEKICK_OPENROUTER_API_KEY` | *OpenRouter API key* | The key as issued. Never logged. Requests are billed to its account. |

## Speech

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_TTS_URL` | *TTS URL* | A Kokoro HTTP server's URL. |
| `NEONSIDEKICK_TTS_VOICE` | *TTS voice* | A voice name (`af_heart`). |
| `NEONSIDEKICK_TTS_VOICE2` | *TTS voice 2* | A voice name. It can't clear a saved second voice; `NEONSIDEKICK_TTS_MIX=100` plays the first alone. |
| `NEONSIDEKICK_TTS_MIX` | *TTS voice mix* | Percent, 0–100. |
| `NEONSIDEKICK_TTS_SPEED` | *TTS speed* | 0.5–2.0. |
| `NEONSIDEKICK_WHISPER_MODEL` | *STT Whisper model* | A model name or a ggml file's path. |
| `NEONSIDEKICK_INTERRUPT_ECHO` | *STT interrupt echo guard* | Percent, 50–100. |
| `NEONSIDEKICK_INTERRUPT_CONFIRM` | *STT interrupt hold* | Milliseconds, 0–2000. |

## Integrations

| Variable | Overrides | Accepts |
|---|---|---|
| `NEONSIDEKICK_SEARXNG_URL` | *Web › SearXNG URL* | The instance's URL; *Web › Search method* still picks the engine. |
| `NEONSIDEKICK_OBSIDIAN_VAULT` | *Obsidian › Vault* | The folder holding `.obsidian`. |
| `NEONSIDEKICK_COMFY_URL` | *ComfyUI › URL* | The server's URL (`http://gpu-box:8188`). |
| `NEONSIDEKICK_HA_URL` | *HomeAssistant › URL* | The server's URL (`http://localhost:8123`). |
| `NEONSIDEKICK_HA_TOKEN` | *HomeAssistant › API key* | A long-lived token as issued. Never logged. |
| `NEONSIDEKICK_BRAVE_API_KEY` | *Web › Metasearch Brave API key* | A Brave Search API key as issued. Never logged. |
| `NEONSIDEKICK_YOUTUBE_API_KEY` | *YouTube › API key* | A YouTube Data API v3 key as issued. Never logged. Each search costs 100 of its daily quota units. |
| `NEONSIDEKICK_HF_TOKEN` | *HuggingFace › Access token* | A Hugging Face access token, read-only is enough. Never logged. |
| `NEONSIDEKICK_DOCKER_PIPE` | *Docker engine pipe* (*Docker engine socket* on a Mac) | A pipe name, `\\.\pipe\name` or `npipe:////./pipe/name`; on a Mac a socket's path or `unix:///path` (see below). |

On a Mac, with neither `NEONSIDEKICK_DOCKER_PIPE` nor the setting, the app finds the socket as the `docker` command does: from `DOCKER_HOST` (never a `tcp://` or `ssh://` one) or the CLI's current context (`DOCKER_CONTEXT`, `DOCKER_CONFIG`); see [the order](TOOLS.md#docker-on-a-mac).

## System variables it reads

* `PATH` to find shells and interpreters, with `PATHEXT`, `ProgramFiles`, `ProgramW6432` and `LocalAppData` on Windows.
* `USERPROFILE` (`HOME` on a Mac) to find Claude Code where its installer puts it.
* On a Mac, `TERM_PROGRAM` to tell Terminal.app and iTerm2 apart, and `ITERM_PROFILE` for the iTerm2 profile whose Option key `/keycheck` reads.
* On Windows, `WT_SESSION` and `TERM_PROGRAM` to leave a link's Ctrl+click to Windows Terminal or VS Code.

## Test suite

Only for running the tests from source; each live test skips unless its resource is there.

* `NEONSIDEKICK_TEST_LLM_URL`, `NEONSIDEKICK_TEST_TTS_URL`, `NEONSIDEKICK_TEST_SQL_CONNECTION`: a server to test against.
* `NEONSIDEKICK_TEST_ORACLE_CONNECTION`: an ODP.NET connection string (`User Id=…;Password=…;Data Source=localhost:1521/FREEPDB1`) for a user that may create tables (`gvenzl/oracle-free` works).
* `NEONSIDEKICK_TEST_MYSQL_CONNECTION`: a MySqlConnector connection string (`Server=127.0.0.1;Port=3306;User ID=…;Password=…;Database=…`) to a database the user owns (`mysql:8.4` and `mariadb:11` work).
* `NEONSIDEKICK_TEST_POSTGRES_CONNECTION`: an Npgsql connection string (`Host=127.0.0.1;Port=5432;Username=…;Password=…;Database=…`).
* `NEONSIDEKICK_TEST_UNC_SHARE`: a readable `\\server\share` path (`\\localhost\C$\Windows`); on a Mac `smb://server/share` (your Public share with File Sharing on works), mounted and unmounted by each test. Reads only.
  * `NEONSIDEKICK_TEST_UNC_USER` and `NEONSIDEKICK_TEST_UNC_PASSWORD` add an account for the runas path.
* `NEONSIDEKICK_TEST_DOCKER_CONTAINER`: a running container to read (`mysql_dev`); `NEONSIDEKICK_TEST_DOCKER_PIPE` names another pipe (a socket's path on a Mac). Reads only.
* `NEONSIDEKICK_TEST_EVENTLOG_COMPUTER`: a computer's host whose event logs are read over RPC as you (`localhost` is a loopback session). Windows only; reads only.
* `NEONSIDEKICK_TEST_NETWORK_HOST`: a host to look up, ping and (when 443 answers) shake hands with (`example.com`). Reads only.
* `NEONSIDEKICK_TEST_SERVICES_COMPUTER`: a computer whose services are read as you (`localhost` works). Windows only.
  * With `NEONSIDEKICK_TEST_SERVICE_CONTROL` naming a harmless service on the test machine, the test restarts it, only when run elevated.
* `NEONSIDEKICK_TEST_TASKS_COMPUTER`: a computer whose scheduled tasks are read as you (`localhost` needs an elevated run). Windows only.
  * With `NEONSIDEKICK_TEST_TASK_CONTROL` naming a task you made on the test machine, the test runs, disables and re-enables it.
* `NEONSIDEKICK_TEST_AD_DOMAIN`: `Domain=…;Server=…;User=DOMAIN\name;Password=…`, read through a scratch home's `ad.json`. Reads only.
  * For the `samba_ad_dev` container: `Domain=lab.neon.test;Server=localhost;User=LAB\reader` and its password.
  * On a Mac the user is `name@REALM`: `Server=dc1.lab.neon.test;User=reader@LAB.NEON.TEST`, with a hosts entry for that name and a `krb5.conf` for the realm ([TESTCONTAINERS.md](TESTCONTAINERS.md#samba_ad_dev-on-a-mac)).
* `NEONSIDEKICK_TEST_CAMERA`: `1` or a camera's name (the light comes on); `NEONSIDEKICK_TEST_CAMERA_OUT`: a folder to keep the test photo in.
* `NEONSIDEKICK_TEST_MIDI_DEVICE`: a MIDI input's name (`FS-4`); the test opens and closes it, no press needed.
* `NEONSIDEKICK_TEST_NVIDIA_MONITOR`: `1` reads a monitor off the desktop through an NVIDIA card (Windows; leave one connected but off the desktop). Reads only.
* `NEONSIDEKICK_TEST_BROWSER_WINDOW`: `1` runs the Browser window's bot-check test against a local page (Windows, macOS 14+; the window shows briefly).
* `NEONSIDEKICK_TEST_VIDEO_WINDOW`: `1` runs the video window's video-file test on a short clip (Windows; the window shows briefly, with sound).
* `NEONSIDEKICK_TEST_RECYCLE`: `1` runs the real Recycle bin test (the Trash on a Mac), which leaves a temp file in it.
* `NEONSIDEKICK_TEST_PRINTER`: a printer's CUPS queue name on a Mac (`Brother_HL_L2340D_series`). Jobs are held and canceled, so nothing prints.
* `NEONSIDEKICK_TEST_HA_URL` with `NEONSIDEKICK_TEST_HA_TOKEN`: a Home Assistant to read from.
* `NEONSIDEKICK_TEST_YOUTUBE_API_KEY`: a YouTube Data API key for the live search and playlist tests (about 103 quota units a run).
* `NEONSIDEKICK_TEST_HF=1`: the live Hugging Face test (a search, one repo and a 64 KB header read; skips when Hugging Face is limiting requests).
* `NEONSIDEKICK_TEST_WHISPER_MODEL`, `NEONSIDEKICK_TEST_SILERO_MODEL`, `NEONSIDEKICK_TEST_VOSK_MODEL`, `NEONSIDEKICK_TEST_KOKORO_MODEL`: a model outside the home's `models` folder.
* `NEONSIDEKICK_TEST_CLAUDE=1`: the live Claude Code tests (Haiku, a few cents a run).
* `NEONSIDEKICK_TEST_CLAUDE_API_KEY`: the live Anthropic API tests (a few cents a run).
* `NEONSIDEKICK_TEST_OPENAI_API_KEY`: the live OpenAI API tests (cheap models, a few cents a run); `NEONSIDEKICK_TEST_OPENAI_SWEEP=1` also checks every listed chat model's reasoning levels.
* `NEONSIDEKICK_TEST_EMBEDDED_MODEL`: the model id the live embedded test runs (else the first installed; it needs llama.cpp and a model installed).
* `NEONSIDEKICK_TEST_LLAMA_EXE` with `NEONSIDEKICK_TEST_TINY_GGUF`: any `llama-server` and a small GGUF (`stories15M-q4_0.gguf`, 19 MB) for the server host's test.
