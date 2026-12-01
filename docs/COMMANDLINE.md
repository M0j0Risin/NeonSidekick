# Command-line options

Everything `NeonSidekick.exe` (`./NeonSidekick` on a Mac) takes on its command line. Back to the [README](../README.md).

* **For this launch only:** options are never saved, and a flag outranks its environment variable and the saved setting.
* **Two spellings:** `--option value` or `--option=value`; use the `=` form for a value that starts with `-`. `--prompt` and `--prompt-file` take one that starts with a single `-` either way.
* **See also:** [HEADLESS.md](HEADLESS.md) for scripted runs, and [ENVIRONMENT.md](ENVIRONMENT.md) for the variables.

| Option | What it does |
|---|---|
| (none) | Opens the interactive app (the TUI). |
| `--url <url>` | Uses this LLM server: a URL, `embedded` (also turns *Embedded servers enabled* on for the run), `claude-code` or `docker:<container>` (Windows only). |
| `--model <id>` | Uses this model. |
| `--cwd <path>` | Uses this working directory; a relative path starts from where you launch. |
| `--profile <name>` | Opens this profile for this launch (without it, `neon`). An unknown name lists the profiles and exits with code 2. |
| `--import-settings <zip>` | Adds a [settings zip](COMMANDS.md#moving-settings-to-another-computer)'s profiles and files before the start; a relative path starts from where you launch. A refused zip exits with code 2; a zip already imported is skipped. |
| `--yolo` | Runs every shell command and script without asking; the shell police still applies unless you add `--no-police`. |
| `--no-police` | Turns off the shell police: commands may name paths outside the working directory, and the forbidden-string and database checks and the watch stop. |
| `--allow <list>` | Headless only: runs this run's calls that would ask, `docker`, `print`, `ha`, `advisor`, `favorites`, `mcp`, `code`, `mcp:<server>` or `code:<language>`, comma-separated ([HEADLESS.md](HEADLESS.md#flags-in-headless-runs)). Without `--headless` or `--prompt`, exit 2; so is a server name that matches none or several, or an unknown language. |
| `--prompt "<text>"` | Asks one question and exits; implies `--headless`. stdout gets the reply alone, and piped stdin joins a message as context ([One question, one answer](HEADLESS.md#one-question-one-answer)). |
| `--prompt-file <file>` | As `--prompt`, the whole file as one message, never a command; a relative path starts from where you launch. A missing or blank file is exit 2. |
| `--quiet` | Headless only: stdout gets only the replies; everything else goes to stderr. Without `--headless` or `--prompt`, exit 2. |
| `--session <id>\|last` | Carries on a stored session (`last`: the one updated most recently). At the screen it restores it as `/sessions <id>` does; headless, in its folder for this run ([Carrying on a session](HEADLESS.md#carrying-on-a-session)). With a check mode, or headless with an unknown id, exit 2. |
| `--private` | Every conversation of this run is [private](INTERFACE.md#private-conversations); `--session` opens a private copy. |
| `--log <path>` | Appends every diagnostic line to a file (making its folder); `/log file` opens it. `{ts}` becomes the start time (`logs/neon_{ts}.log` → `logs/neon_20261003-142530.log`). |
| `--headless` | A plain text prompt over stdin/stdout, no TUI; it loads `neon` unless `--profile` or `NEONSIDEKICK_PROFILE` names another ([HEADLESS.md](HEADLESS.md)). |
| `--smoke` | Checks that the native parts load, then exits. |
| `--audio-check` | Plays a 440 Hz test tone through the speech output, then exits. |
| `--voice-check` | Records up to 5 seconds from the microphone and transcribes it, then exits. On a Mac the terminal needs the Microphone permission. |
| `--sql-check <connection>` | Tests the SQL tools against a connection in `sql.json`, then exits. |
| `--oracle-check <connection>` | The same for a connection in `oracle.json`. |
| `--mysql-check <connection>` | The same for a connection in `mysql.json`. |
| `--sqlite-check <database>` | The same for a database in `sqlite.json`, or a SQLite file in the working directory. |
| `--duckdb-check <database>` | The same for a database in `duckdb.json`, or a DuckDB file in the working directory; it also checks that data files outside the working directory are refused. |
| `--postgres-check <connection>` | The same for a connection in `postgres.json`. |
| `--unc-check <share>` | The same for a share in `unc.json`. On a Mac it mounts the share and unmounts it on exit. |
| `--eventlog-check <computer>` | The same for a computer in `eventlog.json`, or `local`: the sign-in, the newest System event, and whether the Security log is readable. On a Mac only `local`: the unified log, crash reports and install.log. |
| `--network-check <host>` | Tests the network tools against a host (a DNS lookup, a ping, port 443, a TLS handshake, an HTTP request) and opens a certificate store. Reads only. |
| `--services-check <computer>` | The same for a computer in `services.json`, or `local`: its services listed and one read in full. Changes nothing. Windows only. |
| `--tasks-check <computer>` | The same for a computer in `tasks.json`, or `local`: the Task Scheduler connected, the tasks listed and one read. Windows only. |
| `--ad-check <domain>` | The same for a domain in `ad.json`, or `current`: the bind, the domain's root object and policy, and one user read. On a Mac the bind line says how it connected, and there's no `current`. |
| `--docker-check` | The same for the Docker engine: Docker Desktop's pipe on Windows, the engine's socket on a Mac. |
| `--camera-check` | Opens the camera, reports brightness and noise, and encodes a test photo (nothing saved; the light comes on briefly), then exits. On a Mac: macOS 14+ and the terminal's Camera permission. |
| `--monitor-check` | Lists the monitors and reads each one's capabilities and current input over DDC/CI, then exits. Changes nothing. Windows only. |
| `--midi-check` | Lists the MIDI inputs, opens them and prints what each button sends for a minute (Ctrl+C ends it). Nothing is saved. |
| `--version` | Prints the version and exits. |
| `--help` (`-h`, `-?`, `/?`) | Prints the help text and exits. |

The check modes change nothing: they read only (`--sql-check` makes one temporary table inside a transaction that is rolled back). Each tool's section in [TOOLS.md](TOOLS.md) says what its check covers. `--headless` ignores them.

On a release package, a check's start can still undo an interrupted update or tidy `.update` ([Updating](COMMANDS.md#updating)).

**Exit codes:** 0 done (a check passed), 1 a check failed, 2 a bad argument, an unknown profile, an `--allow mcp:<server>` naming no server or several, an `--allow code:<language>` naming no language it knows, or an old copy started during or just after an [update](COMMANDS.md#updating), 3 a headless run in which a shell command or a call `--allow` covers was refused, 4 a headless run in which a message or a command failed ([Exit codes](HEADLESS.md#exit-codes)).

`--mcp-relay`, `--llama-guard`, `--shell-guard` and `--update-probe` are for when the app starts its own executable: the Claude Code server, on a Mac stopping the embedded model's server or background commands if the app crashes, and test-starting an update. Don't pass them yourself.
