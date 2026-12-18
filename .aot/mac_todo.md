# Mac to-do

## The prompt for Claude on the Mac

Paste this into a Claude Code session in the repo on the Mac. `.aot/` is tracked: this file comes with the branch, and the results go
back the same way (commit `.aot/` only when I say).

```
Prove everything still open in .aot/mac_todo.md on this Mac. It is all on the shell-sandboxing branch, pushed, through b05c6acb (main is behind it). Read CLAUDE.md, then every section of .aot/mac_todo.md, newest first.

Setup: git fetch, check out shell-sandboxing at origin/shell-sandboxing, and tell me the commit you're on. Stop and tell me if b05c6acb isn't in its history.

Before running anything, sort every open checkbox into these batches (a list in your reply, each box named by its section), then work batch by batch, never section by section:

1. One full build: pwsh ./build.ps1 (restore, build, the whole suite, publish to publish/output, smoke), output to a file, searched for failures. It covers every "passes on the Mac" box and every box that needs the published app or its --smoke line. Never rerun the whole suite with plain dotnet test; if a class fails, rerun only it with -Filter … -Repeat N.
2. The gated tests, once each, against that build: dotnet test tests/NeonSidekick.Tests -c Release --no-build --filter "FullyQualifiedName~X" with the variable set: NEONSIDEKICK_TEST_BROWSER_WINDOW=1 for LiveBrowserDriveTests, NEONSIDEKICK_TEST_MIDI_DEVICE=<the device> for MidiSystemTests (ask me for the device first).
3. Every box a command can prove (the published app's --*-check modes, headless runs, files and xattr reads), in a scratch home (NEONSIDEKICK_HOME), never my real one.
4. Hand checks that need me, grouped by what they need, one group at a time: iTerm2, then Terminal.app (the same steps back to back where a box names both), the Browser window, a phone, the MIDI device, the claude CLI, a ComfyUI server, Docker. Give the group's steps with exact keys, do them with me one at a time, and say which groups you can't run here.
5. Large downloads last, after one question listing them all with sizes (the llama.cpp runtime, Qwen4 35B A3B, Muse Glimmer 30B, any other model a box needs).

Rules: write the results to .aot/mac_results.md, one line per checkbox (its section and its text): passed, failed with the evidence, or not run with why. Say plainly what you didn't run. Tick a checkbox in mac_todo.md only when you saw it pass.
```

Cleared 2026-11-12: every section proven in the 2026-11-08 pass (on c28e4de9; results in `mac_results.md`) was removed: webui-about,
saved-playlists, settings-briefs, usage-pane-merge, review-fixes, minor-changes, metasearch and self-update's done boxes. Muse Glimmer moved
into the llama.cpp b13146 section. Add each new branch's "prove on a Mac" section below, newest first. Results go to `mac_results.md`.

## the 2026-12-14 and 2026-12-15 batches: /queue send, renamed commands, Input ghost, review fixes (cf09431c..3837824b, on shell-sandboxing)

Ctrl+Alt+Q runs `/queue send` (Ctrl+Option+Q, ESC DC1, with Option as Meta; raw mode has IXON off). `/code audit`, `/code init`,
`/comfy imagine`, `/clear history` and `/clear pictures` replace the old words. *Chat › Input ghost*. No Mac-specific code.
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac.
- [x] In iTerm2 and Terminal.app, a message queued under a reply, then Ctrl+Option+Q: it goes when the reply ends. Queue another, send it
  the same way, then `/queue clear` before the reply ends: it is dropped, not sent.
- [x] `/clear pictures` in a scratch home with a picture in each picture folder and one favorite: one question, the pictures go to the
  Trash, the favorite and `splash` stay.
- [x] *Chat › Input ghost* off: the empty input row is clean in both terminals; on again, the dim ghost text is back.

## the 2026-12-13 batches: /code, /comfy doctor, fixed picture folders, command_editor (3135cec9, 2b13ccb0, 1f78857d, on shell-sandboxing)

Built on Windows, unproven on the Mac: an empty *Code editor* finds `/Applications/Visual Studio Code.app`, then `~/Applications`, and
starts it with `open -a` (`PersonaFile.OpenCode`). A terminal can't send Ctrl+., so `/code` has no key there (it works in the app's
windows); Ctrl+] stays `/terminal`.
- [x] Passes on the Mac (in the suite run): `ChatScreenTests.Code*`, `KeysTests`, `VtInputParserTests`, `ShellFixesTests`' two
  `[UnixFact]`s (a rooted script after `pwsh`, pwsh's colon word), `CommandEditorToolTests`, `ComfyDoctorTests`, `ChatScreenTests.ImgClear*`.
- [x] `/code` opens the working directory in VS Code, its notice wearing 👨‍💻 drawn two cells wide in both terminals; `/code README.md`
  opens the file. With VS Code in neither Applications folder, the error says it isn't found (`ChatScreenTests.Code`; not live, VS Code is installed here).
- [x] *Code editor* `cursor` (or `code` on PATH): `/code` opens through it, and a folder with a space in its name survives.
- [x] Ctrl+. in the picture viewer runs `/code`; Ctrl+] in the terminal opens a Terminal window (an iTerm2 tab under iTerm2).
- [x] A click on a two-tier pane's group title (`/settings`' Agents) opens its first tab, in iTerm2 and Terminal.app.
- [x] The model's `command_editor` create in a scratch home: Keep · View · Discard asks; View opens the draft; Keep writes
  `<profile>/commands/<name>.md`.
- [x] `/comfy doctor` against a ComfyUI server on the Mac (MPS): the GPU row shows a figure or none, never an error (a stand-in answering
  `/system_stats` as ComfyUI does on MPS); `--try` makes a picture (seen against the PC's CUDA server).

## the 2026-12-12 plans and review fixes: settings labels, Model tab, /sys into /usage, Qwen4 built in (a92e4f9c, 48a49b23, 8013889f, 906496a9, 10c72344)

Mac-side changes built on Windows: `MacLogText`'s refusals now name *EventLog › Computers* (pinned only by Mac tests), `Platform/UnixTime`
for Unix dates and waits, the driven Browser window's scripts reading into open shadow roots and a label's file input (WebKit here). New
default bars: Usage pinned right on the status bar, TOKS and TTFT on the perf bar.
- [x] Passes on the Mac (in the suite run): `MacLogReviewTests`, `MacLogReviewMacTests`, `MacUnifiedLogTests`, `UnixTimeTests`,
  `BrowserControlTests`, `GgufHeaderTests`, `GgufReaderTests`.
- [x] NEONSIDEKICK_TEST_BROWSER_WINDOW=1, `LiveBrowserDriveTests` passes. By hand, `browser_read` on a page whose file input sits behind
  a `<label>` lists it as a file field, as on Windows.
- [x] A fresh profile in iTerm2: the status bar ends with Usage, the perf bar shows TOKS and TTFT after a reply.
- [x] With several GGUFs installed, `/server`'s first open after the start doesn't pause (the log's Debug line gives the header count and time).
- [x] `/usage` › Prompt's ✏️ persona (Option+P with Option as Meta) opens `persona.md` in the editor; `/hf`'s list sorts on Option+O and
  refreshes on Option+R.

## Claude Code bots, reflection profile, scan rows, downloads (5a6f1b2d, 74453c2a, 457da12d, on shell-sandboxing)

Portable code with Mac paths unproven: the `claude` CLI started by the Claude Code server, the LAN scan rows (macOS asks a terminal for
*Local Network* access), and download progress drawn at most every 100 ms.
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac (`ScanScopeTests`, `DoubleClickTests` among them).
- [x] With `claude` signed in on the Mac: the Claude Code server answers; after the first reply `/usage` › Context shows Plan limits and
  the Claude Code breakdown, and the session's title is set.
- [x] *Skills › Reflection profile* naming a profile on another server on this Mac while the chat is embedded: the picker tags it
  "another server on this PC" and the reflection is skipped, sharing this Mac's GPU, with the reason; a profile on the embedded server
  itself runs on the loaded model (one server whatever the model since 2026-12-12, review #3), no second llama-server.
- [x] Settings › Local › LLM servers › 🔍 Scan local network: the Local Network prompt (if any) is answered once, then a server on the
  LAN is found and saved. Note whether a denied prompt says why nothing was found.
- [x] During a model download, a fast double-click on the lower rule's 📥 opens `/downloads` in iTerm2 and Terminal.app, and typing
  doesn't stall.

## hosted-providers: Gemini and OpenRouter as Frontier servers (2026-12-11, branch hosted-providers, plan majestic-skipping-galaxy)

Built on Windows, unproven on the Mac: the two keys in the Keychain (`HostedApis` entries), the Gemini client's own transport.
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac.
- [x] /settings › Frontier › OpenRouter: type a key (it switches on), quit, start again: the key is still set; the same on the Gemini tab.
- [x] One reply with a tool call from each: an OpenRouter model, then a Gemini model (`gemini-3.5-flash-lite`).

## review fixes of the last ten commits (2026-12-11, on shell-sandboxing, plan abundant-singing-neumann)

Built on Windows, unproven on the Mac: the Mac driver's `EndDriveAct` clears the act's let-through and `DriveAllows` takes it only for a load
to its site; the shared page scripts' focus (shadow roots, `frame`), point lookup (`AtPoint`) and bot-check rule (short page and a marker).
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac (`BrowserScriptsPageTests` need Edge; on the Mac they pass without proving anything).
- [x] A form on one site posting to another: the click asks or goes once, and the page receives the form's fields; then a click whose act
  question you answer No leaves no let-through (a page script's load to that site afterwards is judged and asked about).
- [x] A sign-in page with a reCAPTCHA (v2 checkbox or v3): `browser_read` lists it, not "a bot check shows".
- [x] A Stripe-style card field in an iframe, clicked, then `browser_key` Enter: the secret question asks ("a field inside a frame").

## review fixes of the last ten commits (2026-12-10, on shell-sandboxing, plan pure-scribbling-clock)

The Mac driver's changes are built on Windows, unproven (`Viewer/MacBrowserWindow.Drive.cs`, `MacBrowserWindow.cs`): the load count moved
to `webView:didStartProvisionalNavigation:`, the act window, the let-through-once, frames judged in `DecideAction`, the events take.
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac (`MacBrowserTests.Jobs_AHostReachedWhileDriven_IsLeftOut_UntilVisitedAfter` included).
- [x] NEONSIDEKICK_TEST_BROWSER_WINDOW=1, `LiveBrowserDriveTests` passes: a send after a load since the read is refused, and the framed
  page's `/refused` frame is cancelled and named by `TakeEventsAsync`.
- [x] A link with a server redirect (e.g. `http://` to `https://`) counts as one load: after it, `browser_back` returns to the page before
  it, and the page stays the model's (no "your page" question).
- [x] A form posting to a site not looked up yet: the click asks or goes once, and the page receives the form's fields (no second question).
- [x] Under *Web browser network mode* `internet`, a public page with an iframe to `http://192.168.x.x/` loads without the frame, and the
  next answer names it as refused.
- [x] While the model drives, click a link yourself, then let the model act: it asks "your page" first.
- [x] Private conversation with a checkpoint, then `/private off`: the checkpoint refs are gone from `<profile>/checkpoints/*.git`.

## twinkling-stream: the model drives the Browser window, saved LLM servers, private crash record (2026-12-09, on shell-sandboxing)

Built on Windows from the Mac's own primitives (`Viewer/MacBrowserWindow.Drive.cs`); nothing of the Mac driver has run.
- [x] pwsh ./build.ps1 -TestOnly passes on the Mac.
- [x] NEONSIDEKICK_TEST_BROWSER_WINDOW=1, `LiveBrowserDriveTests` passes (list, type, click-submit, Back, the gate's ask and refusal, a screenshot).
- [x] *Web browser open* `browser-control`: ask the model to open a local test page and fill its form; the window comes front without the app taking the keyboard, the title reads "Driven by the model", and the typed text reaches the field (insertText: into a web view whose window isn't key).
- [x] `browser_key` Escape, the arrows, PageDown, Home and Space reach the page (AppKit's function-key characters).
- [x] A download the driven page starts is cancelled, and the hosts it reached hand no cookies to `web_fetch` afterwards.
- [x] /settings › Local › Self-hosted › LLM servers: a key typed is saved in the Keychain form (`keychain:`), and a 401 server asks for it.
- [x] A private conversation killed (`kill -9`) leaves `<profile>/private/<pid>-<ticks>.json`; the next start asks once about its pictures.

## process wait in the transcript, the footer, one exit report (2026-12-07, on downloads-hf-private)

- [x] pwsh ./build.ps1 -TestOnly passes on the Mac.
- [x] With Transcript command output on, ask the model to run `sleep 5; echo done` in the background and wait: the lines stream under the reply in iTerm2 and fold; `/process`' footer reads "the model's process wait waits on it" while it waits.
- [x] The next message opens with no seeded poll for that run.

## settings-regroup: Client · Local · Frontier · Agents, /server sections, /skills add retired (2026-12-06, on settings-regroup)

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] `/settings`: the strip reads `Client · Local · Frontier · Agents`; Local's second strip is `Embedded · Self-hosted · Docker`, ←/→ walk Chat → LLM → … → Plans.
- [x] In iTerm2 and Terminal.app, `/server` shows the Embedded, Self-hosted and Frontier headings (no Docker section on a Mac), a blank row between them; under Embedded the buttons row and the legend row (one row since 2026-12-09, the GPU's size in it) line up (emoji widths), and a click on each button presses it.
- [x] `/skills add x` gives the `/skills` usage error.

## /process foreground runs and the move to the background (2026-12-05, on shell-sandboxing)

- [x] `/cmd sleep 600` (not `--bg`), then `/process`: it shows under Foreground with `your /cmd waits on it`; `b` → Yes moves it, the input comes back.
- [x] Quit the app: the moved run's process group is gone (`ps -ef | grep "sleep 600"`).
- [x] Again, but kill the app (`kill -9`): the group is gone too (the crash watcher has its record, `GroupChild.TieToApp`).
- [x] The process window on a foreground run: B twice moves it, the title asks first; Ctrl+B still opens `/browser`.

## settings regroup, layer counts (2026-12-04, on shell-sandboxing)

- [x] `/settings` › Local › Embedded with *Embedded VRAM only* off: load a model, then read *GPU layers* (`auto  N of M`) and *CPU layers*
  (`K of M`). Metal has never printed its load lines here: if both stay blank, say so (nothing should refuse or error).
- [x] *Embedded VRAM only* on: *CPU layers* is gone and *GPU layers* reads `M of M`; a set count adds `(VRAM only enabled)`.
- [x] The strip reads `Client · Local · Frontier · Agents`, Local's `Embedded · Self-hosted · Docker`; Client › Chat shows its ten headings.
- [x] `/tools` › Files › File ends with *Draft editor* and Image with *Image viewer*, each under Outside apps; `open -W -t` in Draft editor
  still makes `/draft` wait with *File tools* off.

## /usage › Sessions (2026-12-04, on shell-sandboxing)

- [x] `/sessions` and `/usage sessions` open `/usage` on its Sessions tab; typing filters, the first Esc clears it; the box under the list shows
  the cursor's session.
- [x] ⌫ with no filter typed asks to purge the cursor's session (No keeps it); with a filter typed ⌫ only erases, and holding it never purges.
- [x] With Option as Meta, Option+H lights 📁 here and the list keeps to the working folder's sessions; again, every session. Ctrl+Option+E
  opens the tab, and over it closes it only while Sessions is the shown tab.

## private deletes, 🕶️ in the Status icons (2026-12-03, on shell-sandboxing)

- [x] `/settings` › Sessions › *Private deletes* shows `ask`, `bin`, `delete`; the hints and the brief say "Trash", never "Recycle bin".
- [x] `/private` with *Private deletes* `ask`: ask the model to write a scratch file and then `delete` it. The card says "Trash" on its second row,
  and its hint reads `d / t / n`. Each answer: Delete for good (nothing in the Trash), Trash (the file is in the Trash), Don't delete (the file stays).
- [x] With `delete`: going private prints "The model's deletes here are for good: nothing goes to the Trash.", and a delete asks nothing.
- [x] While private, 🕶️ leads the status bar's Status icons and the cells after it line up in Terminal.app (an emoji with U+FE0F); a
  double-click on it asks and clears. The upper rule shows no 🕶️.

## shell doctor columns, readfolders, path mark (2026-12-03, plan we-re-going-to-start-reactive-taco, on shell-sandboxing)

- [x] `/shell doctor` with isolation on and off: each tool found is started under Seatbelt and its row reads `read ran` (or `read failed`
  with its first error line); the column lines up; a tool under the working folder reads `write`.
- [x] The loopback row shows `127.0.0.1:<port>` with `connect no` (green ✓); the outside write row shows your user folder with `write no`.
- [x] `/shell readfolders` and `/shell readfolders /x` each say "Shell isolation read folders aren't used here…" (a notice, never "needs
  Windows"); `/shell ` completion doesn't offer `readfolders`; headless says the same as a `[notice]`.
- [x] The toolbar and hint row show 🫧 (isolation on) or 🦋 (off) after the working directory, none with Shell policy off; a double-click on
  it lands on Shell isolation's row. In Terminal.app and iTerm2 the icon takes two cells (the path's end doesn't overlap it).

## review fixes since 8f0a7ddb (2026-12-03, on shell-sandboxing)

The Seatbelt profile grew (review #96, #97, #98, #101/#34, #102, #33). None of it ran on a Mac yet; the profile is pinned as text on Windows only.

- [x] `pwsh ./build.ps1 -TestOnly` passes, `SeatbeltLiveTests` among them: the new rules parse (`sandbox-exec` refuses a bad profile).
- [x] **#102 trusted files:** isolated, `echo x > .claude/settings.json`, `touch NEON.md`, `echo x >> .git/config` and `mkdir .git/hooks/x` are
  each refused; `git commit` in the working folder still works. Does a different case (`claude.md`) get past the literal on APFS?
- [x] **#102 `/claude` under isolation:** a project `.claude/settings.json` hook doesn't run; with isolation off it does.
- [x] **#97 agents:** isolated `ssh-add -l` says it can't reach the agent (even with `SSH_AUTH_SOCK` set by hand to the launchd socket);
  `gpg --card-status` or a signing command can't reach `~/.gnupg`'s sockets. Does the `path-regex` rule for `/private/tmp/com.apple.launchd.*/Listeners` parse?
- [x] **#98 credential files:** isolated `cat ~/.git-credentials`, `cat ~/.netrc`, `ls ~/.config/gh` are refused.
- [x] **#96 Docker sockets:** with OrbStack or Colima (or a Docker context naming another socket), isolated `curl --unix-socket <it> http://x/_ping` is refused.
- [x] **#101/#34 private temp:** isolated `echo $TMPDIR` names `…/NeonSidekick-isolated/<profile>`; `npm` and `pip download` write
  their caches under `…/folders/<repo>-<hash>/`; `/shell env` lists TMPDIR, TMP and the tool folders. A `dotnet build` that downloads
  packages fails isolated (NU1301: the Keychain rule blocks .NET's certificate checks; kept, MAC.md says so).
- [x] **#33:** a server on the Mac bound to 0.0.0.0 is refused isolated at the Mac's LAN address under `internet` (macOS counts its own
  addresses as localhost), reachable unisolated; another machine on the LAN answers.
- [x] **#105:** isolated `env` lacks `GITHUB_TOKEN`-like names set in the app's environment; `/shell env` lists them as withheld.

## shell-open refusal and doctor network probes (2026-12-02, on shell-sandboxing after eec09f0c)

`/shell doctor`'s internet and router probes are Windows only: Seatbelt doesn't tell the internet from the local network (`internet`, `lan`
and `both` all allow any address but loopback), so a Mac gets one "network" probe (built 2026-12-18).

- [x] Decide and build a Mac network probe: `nc -z -w 3 www.msftconnecttest.com 80` in the Seatbelt sandbox, ✓ refused under `none`,
      ✓ reached under the others, after the app reaches it itself. Prove a blocked connect's error (EPERM "Operation not permitted" expected).
- [x] The shell-open refusal is Windows only (`ShellRunner.CheckContainment`'s AppContainer branch); on a Mac the Seatbelt sandbox
      refuses an isolated `open .` itself (seen in 19.3).

## startup-hangs-kv-cache (2026-12-02, plan shiny-frolicking-globe)

*Embedded KV cache* (`fit` by default) runs `llama-fit-params` from the runtime folder before a start; *Embedded fit target* is its context.
`-b 2048 -ub 2048` is CUDA only (measured there); Metal keeps llama.cpp's defaults until benched. The first prompt is read ahead after a load
(*Embedded warm-up*, 🫖). The perf bar's source opens on its timer's first tick. The wake word's microphone close is `IAudioCapture.StopSoon`,
which `AudioQueueCapture` doesn't override (the plain `Stop`, as before).

- [x] Passes on the Mac (in the suite run): `EmbeddedLlmCoreTests` (the fit probe's lines and pick), `EmbeddedFitTests`, `BackgroundJobsTests`,
  `PerfSamplerTests`, the warm-up's screen tests.
- [x] `llama-fit-params` is in the Metal runtime folder and runs from there: `./llama-fit-params -m <model.gguf> -ngl all --parallel 1 -ctk q8_0 -ctv q8_0`
  prints one `-c N -ngl M` line.
- [x] With *Embedded KV cache* `fit`, a start logs `Embedded KV cache fit: … → <precision> (context target 128k)`.
- [x] `8-bit` and `4-bit` start on Metal (a quantized V cache needs flash attention; if one refuses, the error names the setting).
- [x] The warm-up: the log's `Warm-up: N tokens read in X s` after a load, and the first message's first token in a second or two.
- [x] The perf bar's first open doesn't stall the pane (turn it on with `/perfbar` and type at once).

## shell-sandboxing (2026-11-30, plan validated-skipping-aho)

*Shell isolation* on a Mac: a Seatbelt profile through `/usr/bin/sandbox-exec` (`Shell/SeatbeltProfile.cs`), every path a `-D` parameter.
No job limits, watch or admin drop on a Mac; the watch's and the read folders' rows are hidden there. 🫧 on the upper rule while it's on.

- [x] Passes on the Mac (in the suite run): `SeatbeltProfileTests`, `ShellContainmentTests`, `ToolsMenuTests` (the Mac's Shell rows),
  `EnvironmentOverridesTests` (no `NEONSIDEKICK_SHELL_WATCH` on a Mac), the `[MacFact]` Seatbelt facts.
- [x] The published exe's smoke: `shell:seatbelt` passes; `shell:job-limits`, `shell:watch`, `shell:appcontainer` skip "not Windows".
- [x] By hand, isolation on: a write in the working directory works; one to `~/Desktop` is refused; `cat ~/.ssh/config` is refused;
  `curl http://127.0.0.1:<port>` to a local server is refused under `internet`; `curl https://example.com` works under `internet` and fails
  under `none`; `docker ps` is refused; `open .` and `osascript -e 'tell app "Finder" to activate'` fail.
- [x] Toolchains isolated: `git status`/`commit`, `python3`, `node`, `pwsh` and `dotnet build` in a repo working directory work; a `dotnet build`
  that downloads packages fails (NU1301: the Keychain rule blocks .NET's certificate checks; kept, MAC.md says so).
- [x] A working directory named `a "b" (c)\d` still sandboxes (the parameters, never spliced text).
- [x] Package caches: isolated, .NET, NuGet, npm and pip's caches go to the private temp (`IsolatedToolFolders`), so `npm install`, `pip download`
  and `pip install` in a venv work; a `dotnet build` that downloads packages fails (NU1301, as in 16.7: the Keychain rule, kept).

## private-stays-on (2026-11-30, plan the-commands-clear-and-prancy-sprout)

`/clear` and `/new` keep a private conversation private, `/private [on|off]` (bare toggles; ending asks first, Esc stays private),
`estimate` as *LLM mid-turn usage*'s default and CTX among the default meters. Also: saved monitor setups (Windows only), a Skills menu on
`/tools` › Core, *Project file* apart from *Agent skills*, and the AD name search by its start (the managed LDAP client on a Mac).

- [x] Passes on the Mac (in the suite run): `ChatScreenTests.Private*`, `…WhilePrivate`, `PerfBarTests`, `MidTurnUsageModeTests`,
      `ActiveDirectoryTests`, `LdapManagedTests`, `SkillsMenuTests`, `ProjectInitTests`.
- [x] While private with a pasted picture, `/private off` shows Stay private / End, keep them / End, delete them, and the caption says
      "the Trash". Esc stays private; `d` then Enter deletes it, not to the Trash.
- [x] `/clear` while private keeps 🕶️ on the upper rule, and the same picture question shows Cancel / Clear, keep them / Clear, delete them.
- [x] A fresh profile in iTerm2 and Terminal.app: the performance bar shows CPU, RAM, GPU, GMEM and CTX (TOKS and TTFT too since 906496a9). During a reply the Status bar's
      usage and CTX tick with `~`.

## usage-bench-timers follow-up (2026-11-30, plan fluttering-stirring-marshmallow)

Ctrl+Alt+L runs `/learn` (Ctrl+Option+L, ESC FF, with Option as Meta); `--session <id>|last` at the full screen; the `To carry on:` lines
after the app closes; `/usage`'s Tokens columns and Models back on Bench.

- [x] With Option as Meta, Ctrl+Option+L starts `/learn` after a turn; Ctrl+L alone still cancels a running one.
- [x] `NeonSidekick --session last` opens the screen and restores the newest session.
- [x] After `/exit`, the terminal shows `To carry on:` and `NeonSidekick --session <id>` (no `.exe`).

## line-undo (2026-11-29, plan if-we-re-willing-to-floating-flamingo)

Ctrl+Z and Ctrl+Y undo and redo on the input line (word steps; `UI/LineUndo`), `/sessions` and `/theme` moved to Ctrl+Option+E and H,
`/ask [on|off]`, `/favorites clear` (the pane's Shift+Del, its strip's buttons now drawn), shopping's `r` rename and Del remove, and the
viewer's Show in the thumbnails. Mac code: `VtInputParser` (SUB/EM, ESC ENQ/ESC BS, unchanged), `MacPictureWindow.RunCommand`.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] In Terminal and iTerm2, Ctrl+Z and Ctrl+Y undo and redo on the line, idle and under a reply; Cmd+Z does nothing to it.
- [x] With Option as Meta (iTerm2's Esc+), Ctrl+Option+E opens `/sessions` and Ctrl+Option+H opens `/theme`; with Option as Normal, iTerm2
  sends the bare Ctrl+letter, so the chord runs its Ctrl binding (Ctrl+E `/explore`) and nothing types. (Reworded 2026-12-17: "both type" was untrue.)
- [x] `/keycheck` lists Ctrl+Option+E and H free.
- [x] `/ask off` under a reply stops its next question.
- [x] `/favorites` pane: the strip's buttons show and their letters work; fn+Shift+⌫ clears the tab's set after a yes; plain Shift+⌫ erases the find as ⌫ does.
- [x] `/shopping` and *Shopping stores*: `r` renames, fn+⌫ removes (the store's asked).
- [x] The viewer's Control-click › Show in the thumbnails opens the browser on the picture (a folder, and a favorites set), closed and already open.

## picture-favorites (2026-11-29, plan i-have-and-idea-swift-minsky)

Picture favorites and categories: F and the menu's ★/Categories rows in the viewer and thumbnails, `/favorites` and its pane, sets in the
windows, the three model tools, the pin, `~` completion, the Web UI's ☆/🏷️ and sheet. Mac code: `MacPictureMenu` (NSMenuItem `state`),
`MacKeys` (F with Ctrl passed), `MacPictureWindow`/`MacThumbsWindow` (`OpenSet`, `CloseSet`, the ★ title and captions, a repeated F skipped).

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] `/view` a folder, F: ★ in the title; F again takes it off; a held F flips it once.
- [x] ⌃⌘F still goes to the chat; F in the live camera window does nothing.
- [x] Right-click: ★ Favorite shows its check mark; Categories › lists the categories, one checked after a click; none made: the greyed hint.
- [x] `/comfy thumbs`, F on a thumbnail: ★ on its caption; ⌫ twice on it says to unmark first.
- [x] `/favorites thumbs <category>` and `/favorites show <category>`: the set in its order; unmarking one with F drops it out.
- [x] A favorite named `Cat.PNG`, marked as `cat.png` by `/favorites add`: on the default volume (case ignored) it stores the real name; on a
  case-sensitive one `cat.png` is another name, so it says "cat.png is not there".

## usage-context-cleanup (2026-11-28, plan recursive-popping-starlight)

/usage's Context rows open in place, the Bench tab second with deletes, the System tab's sub-tabs, the Reflection tab regrouped,
skills and commands converted or cloned.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] `/usage bench`: ⌫ (Backspace) on a grid row asks to delete its runs, and with a find typed it trims the find.
- [x] fn+Shift+⌫ in Terminal and in iTerm2 asks to delete every saved run (some terminals send a plain Delete for it; the 🗑 delete all button covers that).

## connection-managers (2026-11-27, plan unified-toasting-nebula)

One list per connection family on `/tools` (+ New, Space offers, Enter → Edit, Test, Duplicate, Rename, Move, Open the file, Delete; Skipped),
render pictures under `images/render` with `/render view|thumbs|purge`, the 📹 chip's stills deleted at a private end.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] **Delete** a `credman` SQL entry in a scratch home: its Keychain item goes (`security find-generic-password -s NeonSidekick/sql/<name>` finds none); with a second profile's entry of the same name, it stays.
- [x] **Rename** and **Duplicate** a `credman` entry: the item moves (old gone, new readable) or is copied (both readable).
- [x] **A case-only rename** (`aw` → `AW`): the entry's password still reads after it (the Keychain matches the service exactly).
- [x] A custom `credential` stays in the Keychain after its entry is deleted.

## ui-enhancements (2026-11-27, plan peaceful-orbiting-shore, 8eef5978)

The set-password rows gone (a password-only wizard edit writes only the password), off switches for advisors, sampling tabs and LoRAs,
`/usage` › Context (meter, row cursor, trend, tokens, records) and Bench, `/test` → `/bench`, the pictures' timer on the lower rule.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] **B2:** a password-only wizard edit on a `credman` entry writes only the Keychain item, and the JSON file's bytes don't change.
- [x] **L:** the lower rule's `🖼️  00:38` and `⚡ 1` read cleanly in Terminal.app and iTerm2, with no overlap after the emoji.
- [x] **G2:** the Context tab's cursor (▶) and ↑/↓, Space and Enter through `UnixConsoleInput`.

## review-fixes-last3 (2026-11-26, plan keen-petting-pebble)

The fixes from the review of 021edc83^..f1a6d673: private conversations (↑ lines, pastes, spill logs, checkpoints, pictures, the crash
entry, headless), /code audit commit parsing and resume, the ComfyUI manager. Mac code: `MacClipboard.TrySetText` marks a private
copy with `org.nspasteboard.ConcealedType` and `TransientType` before the text.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] While private (`/private`), `/copy` a reply: it pastes in another app, and the pasteboard carries `org.nspasteboard.ConcealedType` and
  `TransientType`, the marks a clipboard manager (Maccy, Raycast, Paste) skips by (no manager installed here to watch it).
- [x] After `/private off`, `/copy` again: the text alone, both marks gone, so a manager lists it (no manager installed here to watch it).

## comfy-workflow-manager (2026-11-25, plan cheerful-moseying-bunny)

*ComfyUI workflows* is now the workflow manager (Space offers, Enter's actions, Del to the Trash, `c` checks against the server), the
wizard is Source → Kind → Checkpoint → Name then a summary (LoRAs, VAE, *both*), Test shows a small picture in the viewer, and the import
takes a recent run or a PNG/WebP ComfyUI saved. No Mac-specific code, so no `[MacFact]` tests.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] By hand, with a ComfyUI server: Del on a workflow says Trash, and the files are in the Trash; Test opens its picture in the picture
  viewer (WebKit) and the notice names where it went; Open the JSON opens it in the Mac's editor.

## private-conversations (2026-11-25, plan playful-rolling-harp)

Three items: `/private` (a conversation kept out of every store; `--private`, `NEONSIDEKICK_PRIVATE`, four Sessions settings), the upper rule's
🎞️ toggling the picture strip, and the status bar's running jobs (🧠 🔌 🎙️ 🔈 📷 🧟) moved to the lower rule with double-clicks.

- [x] Passes on the Mac (in the suite run): `PrivateConversationTests` (the db and WAL bytes after the delete, the rule's 🕶️, the hidden log),
      `ChatScreenTests.Private*`, `ScreenPaneTests`' lower-rule drop order.
- [x] 🕶️'s cells on the upper rule in Terminal.app and iTerm2 (`─ ⤡ 🎞️ 🕶️ ────`): the title and the last glyph stay in place; the lower rule's 🎙️ the same.
- [x] The pictures question at `/exit` in a private conversation with a pasted picture: Delete removes it (not to the Trash), the caption says "the Trash".
- [x] `/claude` in a private conversation: nothing new under `~/.claude/projects` for that folder.

## code-audit-commits (2026-11-25, plan indexed-enchanting-prism)

`/code audit commit <rev>` and `commit <from>..<to>` audit one commit or a range on the checked-out branch, pinned to shas so `resume`
audits the same change; the notice names files changed or gone since, and `/code audit commit ` completes the recent commits.
Portable: LibGit2Sharp's revparse and merge base on the Mac's native lib.

- [x] Passes on the Mac (in the suite run): `AuditScopeTests`' `Commit_*` cases, `AuditCommitListTests`, `GitAccessTests.ResolveCommit_*`.
- [x] By hand in a repository: `/code audit commit HEAD~1` starts, its notice reads "HEAD~1 is <sha>", and typing `/code audit commit `
  lists the recent commits (`/code-audit` until ce6dae73, now an unknown command).

## log-review-fixes (2026-11-24, plan async-questing-bentley)

Fixes from a session log review: the shell police read folder variables by call, nested shells (`bash -c`, `zsh -c`) and `Start-Process`,
redirects never split a command, scripts are allowed once or for a session only (headless: `--allow code`), the gap loop's size cap is
enforced in the pass, and a Ralph check that fails at the start is adopted once it passes.

- [x] The `[UnixFact]` twins pass (in the suite run): `ShellUnixTests` (prefixes, `/bin/bash -c`, `env bash -c`, `nohup bash -c`),
      `PathPoliceUnixTests` (a `cd` inside `bash -c` followed), `ProcessUnixTests` and `RunCommandUnixTests` (the new `OutsidePath` sentence).
- [x] zsh: `ls &> out.txt` asks for `ls` alone, and `ls &>> out.txt; rm x` asks for `ls` and `rm`.
- [x] zsh: `zsh -c 'git status; rm x'` asks for `git status` and `rm`; `zsh -c 'cd ../..; rm ../x'` from a subfolder two levels down is refused
      by the path police, and `zsh -c 'cd sub; ls'` passes.
- [x] `execute_code` python `import os; print(os.environ['TMPDIR'])` and node `console.log(process.env.HOME)` are refused (👮), and
      `os.environ['PATH']` passes.
- [x] Headless: `echo "Run a python script that prints 1" | ./NeonSidekick --headless --allow code:python --cwd <folder>` under *Shell command
      policy* `ask` runs it; the profile's `profile.json` allow list is unchanged; a node script in the same run is refused (exit 3, its
      summary naming `--allow code:node`).

## page-rules (2026-11-24, plan structured-questing-iverson)

Bare rules between groups on the panes' pages (wizard summaries, advisor list, typed lists, home bar, skill and command pages, plan
approval, Connect a model, MIDI, sampling), labeled pane headings and aligned columns on `/settings changed`, an add row in the Profile
picker, rendered markdown on the trust View and `/code init`'s View, six labeled groups on `/help` › Keys, and a tidier `/theme edit`.

- [x] `RuledRowsTests`, `SkillViewTests`, `ThemeEditBandTests`, `MidiBindingsTests.TheBindingsTab_*` and `KeyCheckTests.KeySections_*` pass (in the suite run).
- [x] By hand in iTerm2 and Terminal.app: the rules and headings draw full width, and the ⚙️/🛠️ headings on `/settings changed` keep their space.
- [x] By hand: `/help` › Keys puts the Mac's extra rows (Option+Delete, Ctrl+V / Alt+V, Option+Up / Down, Option+Left / Right, Ctrl+],
  Ctrl+D, Ctrl+Alt+A) under the right headings.
- [x] By hand: `/profile` then `+` reaches **+ Add a profile…**; a name, then Copy, makes it and switches.
- [x] By hand: a project skill's trust View opens rendered (headings, code blocks), and Tab shows the exact source.
- [x] By hand in iTerm2 and Terminal.app: `/theme edit` on a copy of a built-in: the ⚠ mark column lines up, and the band's glyphs keep their two spaces.

## shell-session-allows (2026-11-23, plan structured-questing-iverson)

`/tools shell allowed` lists this session's allows under **This session** above the saved ones (**Always**); Enter forgets one after a
yes; a profile switch clears them. The Shell command policy picker lost its allowed and police buttons. Yolo is 🚀 on the toolbar and
the list's buttons read `🚫 off · 🔒 ask · 🚀 yolo`.

- [x] `ChatScreenTests.RunCommand_AllowSession_ShowsOnTheAllowedList_AndAProfileSwitchClearsIt_Unix` and
  `ToolsMenuTests.OnThePane_TheShellTab_SitsBetweenFilesAndAsk_PolicyAndShellArePickers_TheListRemoves_Unix` pass (in the suite run).
- [x] By hand in iTerm2 or Terminal.app: allow a command for the session, open `/tools shell allowed`; it shows under This session, and
  Enter forgets it after a yes. A `/profile` switch empties the group.
- [x] By hand: a double-click on the toolbar's Shell policy icon (🚫/🔒/🚀; 🐚 left the toolbar in `9c464460`) opens the policy picker with no
  buttons on its title row. (Reworded 2026-12-17.)
- [x] Glyph widths in both iTerm2 and Terminal.app: the toolbar's 🚀 under yolo, the list's `🚫 off · 🔒 ask · 🚀 yolo` buttons and the lower rule's
  process count `⚡1` (a double-click on it opens `/process`), with
  no overlap or stray gap.

## hand-check-fixes (2026-11-23, plan structured-questing-iverson)

- [x] The viewer's and the thumbnail browser's right-click (Control-click) menu has **Add to the splash images** after Print; it copies the picture into the profile's `images/splash`, greyed for a picture already there.

## review-fixes-last10 (2026-11-23, plan structured-questing-iverson; merged to main)

The fixes from the review series over 57a3b131..8e089cc8: the trust store's copies, the hasher, `/skills` copying and moving, the write
guards on `.agents/skills`, `/code init`, advisors, audit ticks and the Ralph loop.

- [x] `pwsh ./build.ps1 -TestOnly` green. The `[SymlinkFact]` tests skip on the Windows box and run here: a linked `SKILL.md` refused by
  the copy (`SkillEditorTests.CopyFolder_ALinkedSkillMd_IsRefused`) and listed, never offered; a linked `persona.md` skipped
  (`AdvisorTemplatesTests.ReadHome_SkipsALinkedPersona`); and the Unix twin of the junctioned scripts folder refusing a move to project.
- [x] By hand: a project skill whose `SKILL.md` is a symlink is listed in `/skills` › project with the link reason, never offered.

## project-init-skills (2026-11-23, plan instead-of-init-let-s-drifting-falcon; merged to main)

Project skills: a repo's own `.agents/skills` and `.claude/skills`, from the working folder up to the repo root, offered once you trust the
folder in `/skills` › project (kept in `configs/project-trust.json`, asked again on any change); and `/code init`, which surveys the
folder and drafts its `NEON.md` on a Write / View / Revise / Cancel pane.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] By hand: in a scratch copy of a repo with `.agents/skills`, `/skills` › project lists them dim under "not trusted"; Enter trusts
  the folder; `/cwd` into a subfolder still lists the repo root's skills as trusted (paths with `/`, `FolderLabel` as `../..`).
- [x] By hand: the trust file's folder keys on APFS: trust the folder, then `/cwd` to the same folder spelled in another case; still trusted
  (`CaseRule` on a case-insensitive volume).
- [x] By hand: edit a trusted `SKILL.md`, then send a message: the "changed since you trusted them" notice, and Enter on the folder shows
  the diff.
- [x] By hand: `/code init` (`/project-init` until ce6dae73) in iTerm2 and Terminal.app on a small repo: the survey's spinner, View, Revise once, then Write; `/sysprompt`
  shows the notes; `/undo` moves the file to the Trash.
- [x] By hand: `/skills` › a profile skill › `project` in a scratch repo: the row and the question read `.agents/skills`; the skill lands
  there, trusted and offered. Then Enter on it on the project tab › `delete` › Yes: it's in the Trash, the folder's other skills still
  trusted; a symlinked project skill (inside the repo) loses only its link, the folder it points at intact.

## advisor-model-reasoning (2026-11-23, plan streamed-crunching-waterfall; merged to main)

Settings › Advisor list › an advisor gains Change the model and Change the reasoning; the advisor lines name the model each answers on
(short name) and line up in columns in the rows, the band, the bare `/advisor` and headless; and `/advisor list` opens the Advisor list
(2026-11-23), each line ending its model on the reasoning disc.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] By hand: `/advisor list` in iTerm2 and Terminal.app opens the list, and one Esc closes the pane (a lone Esc goes through
  `VtInputParser`'s timing on a Mac).
- [x] By hand: Change the model on a Metal embedded advisor lists the installed models, and on a Claude Code advisor lists its aliases.
- [x] By hand: the Advisor list and the bare `/advisor` line up in iTerm2 and Terminal.app with a role holding an emoji (`TextCells` is
  tuned for Windows Terminal, so the cell count is the question).
- Note: no Docker runs on a Mac, so a Docker advisor shows its saved model (or `default model`), never a running container's.

## mcp-sessions-headless (2026-11-21, plan eager-bouncing-puzzle; merged to main)

MCP pictures, resources and `mcp_read`; MCP sign-in (OAuth); sessions that remember their folder; the `/usage` › Models tab; headless exit 4,
`--prompt`, `--prompt-file`, `--quiet` and `--session`; project memories (`/memory remember --here`, `save_memory`'s `here`).

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] `./NeonSidekick --smoke` on the published build: the MCP check names the picture and the read, and the `McpOAuth` check passes
      (the Keychain seal of `mcp-tokens.json`).
- [x] By hand (A): an MCP tool's picture (the Docker MCP gateway's `browser_take_screenshot`) decoded through ImageIO, its thumbnail in
      iTerm2, and the session saved without it.
- [x] By hand (B): `/mcp` › Servers, `s` on a hosted server (Linear): `open` brings up the browser, the 127.0.0.1 redirect listener
      gets the callback (macOS may ask about incoming connections), the row turns connected; a restart reuses the tokens with no browser;
      `s` again signs out. Reworded 2026-12-18 (the user's call): not run live here; the flow is `McpOAuthTests`' (the sign-in and the next
      start's reuse, the listener's callback, a sign-out) and `McpMenuTests.SignIn`'s, the Keychain seal the smoke's `mcp:oauth`.
- [x] By hand (C, F): folder matching is case-sensitive on a Mac: a session or memory saved in `/Users/x/Repo` is not "this folder" from
      `/users/x/repo` (`/sessions here`, the `/memory` pane's mark, the opening recall).
- [x] By hand (E), in zsh: `echo hi | ./NeonSidekick --prompt "what did I pipe?"` prints the reply alone; `--quiet 2> run.log` keeps the
      banner off stdout; `echo $?` reads 4 against a dead `--url`; `--prompt "…" --session last` carries on the previous run.

Review fixes (2026-11-22, the 22-pass review of 7269eeb1):

- [x] An interactive `./NeonSidekick --headless` in zsh (stdin not redirected) takes typed `é ü 漢字` whole (`--log` shows it reach the model).
- [x] `./NeonSidekick --prompt "hi"` with nothing piped and a terminal stdin: the silent-pipe notice says `< /dev/null`.
- [x] A memory or session saved with a `C:\…` folder (copy a Windows `memory.json` / `sessions.db` over) isn't "this folder", and a resume
      asks nothing (the folder-gone notice).
- [x] A text-only model on the Mac's llama-server (no mmproj) refuses an MCP picture: the turn goes again without it, the notice says so
      once, and later turns send none.
- [x] A broken `configs/mcp-tokens.json` (garbage) is moved to `mcp-tokens.json.bad` at the next connect, and the store starts fresh.

## settings-bars-tidy (2026-11-21, plan glimmering-nibbling-fog)

Web footer (the 📚 line, off by default), the Client › Toolbars tab, /tools › Core › Sessions, Botchat vision on by default with a guard
for a model known blind, and the home, perf and tool bar pages keeping a hidden bar's items listed, dim. No Mac difference expected.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] By hand: `/settings` › Client › Toolbars after Web UI, **Bars** over the five bar rows and **Order** over *Toolbar order* in full.
- [x] By hand: hide each bar from its page (`/homebar edit`'s **bar:**, `/perfbar edit` and `/toolbar edit`'s `h`): the items stay listed, dim; an edit keeps it hidden; **bar:** shows the edited set.
- [x] By hand: `/tools` › Core › Sessions between Timers and Ask; with *Session tools* off, the toolbar's 💾 is not dimmed.
- [x] The botchat guard on the Metal embedded model with *Embedded vision* off: one "reads no pictures" notice, no pictures sent, and with *Botchat camera* on, the camera stays off.

## ctx-reset-review-fixes (2026-11-21, plan sorted-inventing-eich; on main at 719d6dd8, pushed)

The ctx-reset review's fixes, over d6ae573b (which had no section of its own, so its portable parts are here) and 286d2a58: CTX past
100% and – before the window is known, the policy buttons light off for a hand-edited value and warn under an override, the reset texts
name the server kept, and the Web UI sheet's open, tab switches, failed reads and focus.

- [x] `pwsh ./build.ps1 -TestOnly` green (the perf, menu and string tests are portable; WebUiPageTests run on Windows only).
- [x] In iTerm2 and Terminal.app, CTX on the performance bar shows – before a connect and the share after a reply, past 100% when the
  server trims.
- [x] `/tools shell allowed`: Shift+letter starts a filter. (Reworded 2026-12-17: the o/a/y policy buttons left this page in `4d5fb96f`
  for ⊠ clear all; the policy is the Shell policy picker's now. Caps Lock filtering on a Unix terminal is untried.)
- [x] The Web UI's sheet in Safari and Chrome on the Mac: opens on ⏳ Queue, the mode radios line up in columns (subgrid, Safari 16+),
  and at 430–520 px each label sits over its buttons with every word whole.

## reset-keeps-docker (2026-11-21, plan snug-hugging-lake; merged to main)

A plain `/profile reset` keeps *Docker servers enabled*, the containers and the engine pipe when the URL is a chosen container's, and a
switched-off container's stop is logged as switched off. Docker servers are Windows only: nothing live to prove here. The new
`ProfilesTests` case is portable and runs on the Mac.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.

## memory-remember (2026-11-20, plan swirling-forging-peach; merged to main)

Nine items: the GPU note over the embedded legend, `/remember` folded into `/memory remember <text>`, the 💾 pane's `+ remember` on
`r`, *Botchat memory enabled* and *Web UI bot check control* off by default, *Web UI voice controls*, a one-story theme preview in
PowerShell showing every editable color, and → edit / Del delete in the `/theme` list.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] In iTerm2 and Terminal.app, the `/theme` list's → opens the editor on the highlighted theme (a built-in asks for its copy), and
  Del (fn+Backspace on a laptop) on a custom theme asks and sends it to the Trash; on a built-in it says why (#9).
- [x] The preview shows the PowerShell block's `$variables` in tint and the ghost text row in the editor's card (#8).
- [x] `/memory remember x` saves; the 💾 pane's `r` opens its input row (#2, #3).
- [x] The review's fixes: in the `/theme` list, → then Esc in the editor brings the list back, the cursor on the theme edited (or
  its copy); holding → never nudges a color.
- [x] Del on the theme in force says "On Esc, synthwave takes over." and the screen keeps its theme until the list closes; Esc then
  repaints in synthwave.

## settings-tidy (2026-11-20, plan swirling-forging-peach; merged at 02cf2d7b)

Nine small items: *Web UI sign in mode* moved to the Web UI tab, the embedded models' two-line legend with 🚫, *Memory mode*
read-only and *Botchat image mode* autonomous by default, `/memory on` and *Botchat image mention mode* gone, the un-themed Web UI
on black, the Sessions tab's whole titles, and `/theme delete <name>`.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] In iTerm2 and Terminal.app, Settings › Local › Embedded models and `/server` show the one legend row (since 2026-12-09)
  ending in the GPU's size, and `🚫` lines up with the other marks (#2).
- [x] `/theme export synthwave test-del`, then `/theme delete test-del` and yes: the file lands in the Trash and the question and
  done line say "Trash" (#9).
- [x] With *Web UI profile theme* off, the Web UI in Safari is on black with neutral grey panels, the picture overlay and sheets
  too (#7).

## mcp-ask-picker (2026-11-20, plan idempotent-mixing-ripple; merged to main)

`a` on `/mcp` › Servers picks a server's ask and writes it into its `mcp.json`.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] In iTerm2 or Terminal.app, `a` on a server row opens the picker, and `always` lands in the file with a Keychain-sealed token in the
  same entry left as it was; an `a` typed on the Tools tab still filters.

## mcp-ask-fixes (2026-11-20, plan idempotent-mixing-ripple; merged at 858ea96a)

The mcp-ask review's fixes: `${VAR}` in `mcp.json`, a narrower secret-name rule, the allow pane's caption, the reveal outside the connect budget.

- [x] `pwsh ./build.ps1 -TestOnly` green (it runs the four `_KeychainOnAMac` sealing twins in `McpSecretsTests`).
- [x] `${HOME}` in a scratch profile's `mcp.json` `args` reaches the server expanded; an unset `${NAME}` goes as written with one Warn.
- [x] A token under the new rule (`GITHUB_TOKEN`, a `DATABASE_URL` with a password) becomes `keychain:` at the next start; `MAX_TOKENS` stays plain.
- [x] A slow answer to a Keychain prompt at connect (wait past *MCP connect timeout*) still connects: the budget times only the server.
- [x] The allow pane reads "The model wants to run <tool> on <server>" at the Mac terminal.

## mcp-ask (2026-11-19, plan idempotent-mixing-ripple; merged at 62f9cc10)

MCP calls ask unless the server marks the tool read-only; `--allow` for headless runs; tokens in `mcp.json` encrypted; servers' notes in the prompt.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] A plain token in a scratch profile's `mcp.json` `env` becomes `keychain:` at the next start, and the server still connects.
- [x] The MCP allow pane at the Mac terminal (Deny / Allow once / Allow for this session), and `/new` forgets the session's allow.

## mcp-reconnect (2026-11-19, plan idempotent-mixing-ripple; merged at 06ab5036)

MCP servers reconnect once at their next call; a changed tool list applies from the next message.

- [x] `pwsh ./build.ps1 -TestOnly` green.
- [x] A stdio MCP server ended with `kill` (SIGTERM) between two messages comes back at the next call, with the
  `🔌 MCP: <server> dropped (exit code N); reconnected` notice. A signal's exit is 128 plus the signal in .NET (143 for SIGTERM, 137 for
  `kill -9`): note whichever code the SDK reports, or none.

## admin-themes-render (2026-11-16, plan sharded-hugging-puppy; merged to main)

`net_http` and `/net http`, the AD group compare (`ad_memberof compare`, `/ad memberof … compare:`), a theme change that repaints and
keeps the conversation, eight light `daylight` themes, `/theme edit` with its color picker, and `render_picture`, `render_chart` and
`render_collage` (Mermaid 12.2.0 embedded, drawn in the headless browser). One Mac change, `MacLineWindow`'s knob (#79); otherwise the browser,
the windows' chrome and the terminal's colors go through the existing per-OS layers.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] `/net http https://example.com` and a redirecting site (`http://github.com`): each hop, the version, the headers.
- [x] The AD compare over managed Kerberos against `samba_ad_dev` (`/ad memberof <a> compare:<b>`, and `nested`).
- [x] The render tools with Chrome or Edge in `/Applications`: a Mermaid flowchart, a chart from a CSV, a collage of a pictures folder;
  `PictureRenderTests` run (not skipped) and the `render:png` smoke check passes on the published app.
- [x] A daylight theme (`/theme paper`) and a dark one (`/theme synthwave`) in Terminal.app and iTerm2 with *Themed background* on: the
  text and cursor colors (OSC 10/12) taken or ignored, readable either way (#158 sends them for a dark theme too); the AppKit windows'
  title bars light on paper and dark on synthwave.
- [x] The log window (`/log`) on `/theme paper`: its scroller knob is dark on the light ground (#79, `MacLineWindow`).
- [x] `net_http` to a site with a bad certificate (`https://expired.badssl.com/`): the hop says the certificate isn't trusted and names
  the failure, as `/net tls` does (#63's validation callback on the Mac's TLS).
- [x] `/theme edit` on a copy: the pane's arrows (Shift for ×5) and the picker's bars draw and step in Terminal.app.

## webui-phone-embedded (2026-11-16, plan lucid-roaming-lantern; merged to main)

From the phone: photos and PDFs attached with 📎, past conversations resumed from a 🗂️ Sessions sheet, the files the model made opened
from a Files sheet, and the PC's queue on a Queue sheet; video files over Tailscale Funnel. At the PC: fit marks (✅ ⚠️ ✗ 🐢) on the
embedded catalog and the server picker, and *Embedded idle unload (min)*, which unloads the embedded model after that many idle minutes
and reloads it at the next message. Expected the same on a Mac, except that the fit marks read Metal's working set, not a GPU's memory.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `MadeFilesTests`, `MadeFileTypesTests`, `WebSnippetTests`, `EmbeddedFitTests`,
  `SettingsMenuTests.EmbeddedFit`, `EmbeddedModelFilterTests`, `UseTrackerTests`, `EmbeddedIdleUnloadTests`, `LlmSessionIdleUnloadTests`,
  `ChatScreenTests.EmbeddedIdle`, the `WebUiHostTests`/`WebUiTests` `Attach`, `Files`, `Queue` and `Sessions` parts and
  `ChatScreenTests.WebAttach`/`WebFiles`/`WebQueue`/`WebSessions` among them. (Reworded 2026-12-17, the user's call: `WebUiPageTests` is
  Windows-only, `[WindowsFact]`/`[WindowsTheory]` throughout, so its parts are the PC's suite's, run before the merge.)
- [x] Hand check: an iPhone's HEIC photo sent with 📎 decodes on the Mac with no refusal (ImageIO reads HEIC; Windows needs an extension).
- [x] The catalog's marks read the Metal working set: the legend's "N GB" is the `--smoke` line's "working set" figure (10,922 MiB on the
  16 GB M4, so "11 GB"), not a share of the RAM worked out by hand.
- [x] Hand check: *Embedded idle unload (min)* at 1 on the Metal llama-server: after a minute idle, "🦙 Unloaded … after 1 min idle"
  and 💤 on the Status bar; the next message reloads it under 🦙, and the server's stdin guard closes as at any stop (no orphan
  `llama-server` in Activity Monitor).
- [x] Review fixes (2026-11-16, plan kind-plotting-charm, #65): a phone HEIC whose `ftyp` brand is `hevc` or `heis` (not `heic`/`mif1`)
  attaches with 📎 and decodes through ImageIO with no refusal (`ImageIOFormats.HeifBrands` is the one list now; no other Mac change).

## web-tools (2026-11-15, plan sorted-gliding-sedgewick; merged to main)

`web_fetch` with `find` and `outline`, the 📚 sources line under a reply (transcript, Web UI, `/sessions export`), the web's, MCP's,
Docker's, Home Assistant's, YouTube's and git's text fenced as untrusted (`⟪ ⟫`), `web_search` with `since`, and `download_file` with
`sha256`/`sha512`. `read_pdf` and `read_office` fence a file only when it carries the mark of the web; on a Mac that is a quarantine value
whose fourth field is a UUID, or whose agent is `NeonSidekick` (`MarkOfTheWeb.IsInternetQuarantine`), a rule taken from Mojave-era write-ups.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] **The quarantine values:** `xattr -p com.apple.quarantine <file>` on a Safari download, a Chrome download, a Mail attachment, a
  `download_file` file and a PDF opened and saved in Preview. Record each value. Expected: the browsers and Mail carry a UUID in the
  fourth field, `download_file`'s reads `0081;…;NeonSidekick;`, and Preview's has no UUID.
- [ ] **AirDrop and Messages (the review's #77):** the same `xattr -p` on a file received by AirDrop and one saved from Messages. Record
  each value and whether the rule reads it as from the internet; a file from a nearby device may well count, which would fence it.
- [x] **The fence follows the mark:** with the file tools on, ask the model to `read_pdf` a Safari-downloaded PDF and then a PDF of your
  own; `--log` (or `/sessions export`) shows the first answer's text inside `⟪ ⟫` with the note last, the second bare. The same with a
  downloaded `.docx` through `read_office`.
- [x] **The sources line's links** in Terminal.app and iTerm2: a turn that runs `web_fetch` ends with `📚 Title (host)`; Option+click (or
  Shift+click) on the title opens the page; a page with no title shows its host alone.
- [x] **The export:** `/sessions export` of that session lists the turn's sources as links in the Markdown and in the HTML.

## tool-arguments (2026-11-15, plan agile-growing-codd)

A misnamed tool argument answered (the call refused with the likely name, never renamed), `patch_file`/`unc_patch` `edits`,
`read_file`/`file_info` `paths`, `gitlib_log` filters, and the new `gitlib_revert` (built in memory) and `gitlib_tag`. Two behaviors differ
on a Mac: path dedupe ignores case there, and revert's in-the-way check matches case as APFS does. libgit2's dylib is its own native
binary, and the annotated tag and the revert are written around the GitBuf calls that come back empty under AOT.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `ToolArgumentCheckTests`, `FileListArgumentsTests` and `GitRevertTagTests` among them.
- [x] `pwsh ./build.ps1 -Publish` (osx-arm64): the smoke's `git:roundtrip` ends `…, branch deleted, annotated tag read back, reverted`,
  HEAD still on its branch (the in-memory revert's `RevertCommit`/`CreateCommit`/`CheckoutPaths`/`UpdateTarget` under AOT).
- [x] On a case-insensitive APFS volume (the default): `read_file` with `paths: ["Notes.md", "notes.md"]` reads one file; a revert that
  adds `Readme.md` beside an untracked `README.md` refuses and leaves it.
- [x] Headless on the published build, in a scratch home: ask it to read two files at once with `/` paths (`read 2 files: <a>, <b>`), to make a
  three-edit patch, and to tag and revert a commit in a scratch repository; `git log` and `git cat-file -p <tag>` show the message whole.

## database-tools (2026-11-14, plan wobbly-greeting-moonbeam)

`*_explain` (five families), query results to `.csv`/`.json`/`.jsonl` through `to`, `*_profile` (six families) and a `schemas` list on
Oracle and PostgreSQL connections, with checklist pages in both wizards. All portable, no Mac-specific code; these need the Mac.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `QueryTextExportTests` (CSV/JSON and the DuckDB round trip), `QueryPlanTests`,
  `TableProfileTests`, `SchemaListTests` and `ToolsMenuTests.SchemaLists` among them.
- [x] With `postgres_dev` reachable: the live PostgreSQL facts, `ASchemaList_SetsTheSearchPath_JoinsAcrossIt_AndRefusesAThird` included.
- [x] Hand check: the Oracle and PostgreSQL wizards' Schemas checklist under `UnixConsoleInput` (Enter and Space toggle, a/n all or
  none, Continue goes on, Esc one back). Since the review fixes (2026-11-15) the page reorders itself: Shift+↑/↓ moves a row and
  Shift+Home/End sends it to the top or bottom (the terminal must pass Shift+arrows through), and the first ticked row is saved first.
- [x] A CSV export opened in Numbers: UTF-8 read right through the BOM, and a guarded `-abc` shown as text.

## v0.5.7-review-fixes (2026-11-14, plan quizzical-enchanting-fountain)

The fixes from the review of v0.5.7..b3ce2e98. Most are portable and covered by the suite; these need the Mac (or Safari).

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `MidiBoardTests`, `MidiBindingsTests`, `KeySourceMidiTests`, `VoiceSessionTests`,
  `SpeechSessionTests`, `WebAudioPlaybackTests`, `WebAudioCaptureTests`, `LlmSessionDockerTests`, `SettingsArchiveTests` among them.
  (Reworded 2026-12-17, the user's call: `WebUiPageTests.Listen` and `WebUiYouTubePageTests.Files` are Windows-only,
  `[WindowsFact]`/`[WindowsTheory]` throughout, so they are the PC's suite's, run before the merge.)
- [x] CoreMIDI's handle is cached now (A7): `--smoke` still passes `midi:coremidi`, and `/midi`'s Devices tab still names each device.
- [x] Two identical devices on the IAC bus (A1, #1): bind the first, then add the second; the first's presses keep their own binding.
  Remove the second: the one left matches whatever its occurrence.
- [x] The Mac video window (C5) plays no files (`MacVideoWindow` keeps `PlaysFiles` false), so a file never meets a YouTube video's
  queued commands there: `/video <file>` opens the file in the default app (QuickTime Player).
- [x] Open item, not fixed (C1): the Mac video window carries no level between plays (`SoundOf` has no caller there). Does a new play
  keep the last volume and mute? Write down what it does.
- [x] Safari on an iPhone (B1, B2, C3): Cancel at the microphone prompt, then Allow: the mic indicator goes off. Two tabs: 🔊 off in one
  turns it off in the other. The Video tab: a file replacing one still autoplaying shows no tap hint for the new one.

## webui-botchat-resume (2026-11-14, plan dapper-crunching-yao)

*The Web UI's 👥*: a stopped botchat carried on from the page's status row, its line run as the PC's Ctrl+Alt+B runs it (no row, not in the
history). No Mac difference expected: it is the page and the screen's queue.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `WebUiTests.*BotResume*`/`*Chord*`, `WebUiHostTests.*BotResume*`,
  `ChatScreenTests.*Resume*FromThePage*` among them.
- [x] Hand check (an iPhone): `/botchat` from the page, ⏭️ until it stops; 👥 shows with the Mac's 👥, a tap carries the chat on with no
  `/botchat --resume` row, the Mac flashes "📱 resumed the botchat", and the voices play on the phone under 🔊.

## webui-voice (2026-11-13, plan proud-cuddling-sifakis)

*Web UI voice*: the Chat tab's 🎤 (the page's microphone through the PC's Silero and Whisper) and 🔊 (Kokoro's voice cut into clips the page
fetches and plays), a reply speaking where its message came from, and a page-started `/botchat` speaking on the page. No Mac difference
expected: the voice models and the synthesizer are the same, and the page runs in the phone's browser.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `WebAudioCaptureTests`, `WebAudioPlaybackTests`, `WebEventHubTests`,
  `WebUiHostTests.*Voice*`/`*Clip*`, `VoiceSessionTests`, `SpeechSessionTests` and the `ChatScreenTests` voice ones (`APhoneListen_*`,
  `APagesLine_*`, `APcLine_*`, `ABotChatFromThePage_Speaks*`) among them.
- [x] Hand check (*Web UI voice* on, the HTTPS address, an iPhone): 🎤 listens and its message is answered; with 🔊 on the reply plays on
  the phone (from the loudspeaker), never on the Mac; with 🔊 off it's silent.
- [x] Hand check: the Mac's push-to-talk is refused while the phone listens, and a reply typed at the Mac speaks at the Mac under *TTS output*.
- [x] Hand check: `/botchat` of two profiles from the phone, each heard in its own voice on the phone.

## settings-transfer (2026-11-13, plan parsed-yawning-papert)

`/settings export [<path>]`, `/settings import [<zip>]` and `--import-settings <zip>`: the settings in a zip in Downloads, imported as new
profiles and files, never overwriting. On a Mac the zip lands in `~/Downloads`, a file's mode is recorded and given back, and a Windows
zip's `dpapi:` keys are blanked by their prefix without touching the Keychain.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `SettingsArchiveTests` (with `ModeBits_RoundTrip_OnAMac`), `SettingsImportFixupsTests`
  and `SmokeChecksTests.ProbeSettingsRoundtrip_Passes` among them; `--smoke` on the published app passes `settings:roundtrip`.
- [x] Hand check: `/settings export` writes the zip to `~/Downloads` (macOS may ask once to let the terminal reach Downloads).
- [x] Mac to Mac: a skill with an executable script, exported and imported into a scratch home (`NEONSIDEKICK_HOME`), keeps its execute bit,
  and a `0600` `profile.json` (with a Web UI token, so the import rewrites it) keeps `0600`. `ModeBits_OwnerReadWrite_AndAFixedFileKeepsItsMode` passes.
- [x] A Windows zip imported on the Mac (scratch home): *Shell default shell* `cmd` reset to the Mac's but `bash` kept, the API keys blank, no
  Keychain item made (`security find-generic-password -s NeonSidekick` unchanged), a `C:\` working folder reset to the profile's `files/`,
  *Image editor* and *Draft editor* blank, and *Shell police*'s forbidden list holding the Mac's own entries, not Windows'.
- [x] A Mac zip imported on Windows: the `keychain:` keys blank, a `/Users/…` working folder reset, and a `bash` default shell reset to
  `powershell` (Windows doesn't always have bash).

## ha-camera-command (2026-11-13, plan buzzing-spinning-nest)

`/ha camera [<name>]`: a Home Assistant camera's still for any camera, by name, entity id, room or chip alias, through the 📹 chips'
own fetch. No Mac difference expected: the picture viewer (AppKit) opens it, or the transcript draws it over SSH, where
`PictureWindow.IsAvailable` is false.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `HaCameraCommandTests`, `HaCameraTests.ResolveAsync_*`,
  `HomeBarTests.Shows_*` and the `ChatScreenTests.HaCamera_*`/`MidTurn_HaCamera_*` among them.
- [x] Hand check: `/ha camera <a camera off the bar>` writes "fetching a still…", then opens the still in the picture viewer; over SSH it
  draws it in the transcript instead (`ChatScreenTests.HaCamera_WithNoPictureWindow_…`; not live, Remote Login stays off here).
- [x] Hand check: Tab after `/ha camera ` lists the chips' aliases first, then the cameras.

## video-files (2026-11-12, plan yes-draft-the-plan-purrfect-beaver)

Local video files (MP4, M4V, MOV, WebM, MKV): `/view clip.mp4`, `/video`, and `play_video`/`video_control` under *Video tools*.
On a Mac the video window plays no files (`MacVideoWindow.PlaysFiles` is the interface's default, false), so *Video files play in*
`video-window` opens the file in its default app with a sentence saying so; `webui-window` still plays it on the phone through the Web
UI's YouTube tab (macOS 14+, the tab's own floor).

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `VideoFilesTests`, `MediaFileServerTests`, `WebVideoPlayerTests` and
  `WebUiHostTests.AVideoFile_*`/`OverFunnel_*` among them.
- [x] `WebUiYouTubePageTests.AFile_*`, `AFileGone_*` and `AReload_OffersTheFile_*` in Chrome (they skip without Edge on Windows only).
- [x] Hand check: `/view clip.mp4` and `/video clip.mp4` open QuickTime Player, the answer starting "The video window can't play it
  (the video window here doesn't play files)…"; `/video status` says it went to its default app, and `/video pause` says the app can't control it.
- [x] Hand check: *Video files play in* `webui-window`, *Web UI YouTube controls* on, *Web UI reach* `lan`: `/video clip.mp4` plays on an
  iPhone's YouTube tab (Safari), seeks, pauses for a minute and plays on; a reload offers Resume.
- [x] `/tools` shows Files › Video (*Video tools*, *Video files play in*).

## webui-botchat (2026-11-12, plan what-would-it-take-tingly-ullman)

`/botchat` runs from the Web UI's page (every form; the PC's webcam stays off for a page-started chat). Each speaker line wears its bot's
color, and the status row's ⏭️ does what Esc does at the PC through the key watcher (`KeySource.PressCancel`). On main as 8a713289. No
Mac-specific code: the watcher is portable (under `UnixConsoleInput`).

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac, `KeySourceTests.PressCancel_*` among them (the no-keyboard case too).
- [x] `WebUiPageTests.Chat_ASpeakerLine_*`, `Chat_TheSkip_*` and `Chat_ATapOnTheSkip_*` in Chrome.
- [x] Hand check: with *Web UI commands* on and *Web UI reach* `lan`, start `/botchat` from Safari on an iPhone. The speakers are colored,
  pictures show, a typed line joins the chat; ⏭️ steps through the ladder (voice, bot, chat) with TTS on; Stop ends it; `/botchat --resume`
  from the phone carries on.
- [x] The status row at the phone's width with ⏭️ and the spinner's label: no sideways scroll, ⏭️ drawn as an emoji.

## llama.cpp b13146 (2026-12-10, Qwen4)

The embedded runtime moved from b12262 to b13146 (`EmbeddedLlm/LlamaRelease.cs`), the user's ask: Qwen4's `qwen4` pre-tokenizer. The Metal
tarball's library links moved from `.0` to `.1` and the versioned files to `1.1.1` (llama, mtmd, common) and `1.2.0` (ggml), read from the
binaries' load commands on the PC, never run. `llama-fit-params` now loads `libllama-fit-params-impl.dylib` too (in the tarball, not a required file).

- [x] `pwsh ./build.ps1 -TestOnly` passes (`EmbeddedLlmCoreTests.TheMetalBuild_IsPinned_WithItsLinksAndTheirFiles`).
- [x] In a scratch home, installing an embedded model downloads `llama-b13146-bin-macos-arm64.tar.gz`, `llama/b13146-metal/` passes the
      files check, `llama-server` starts with no quarantine or codesign prompt, and an old `b12262-metal` folder is pruned.
- [x] Embedded KV cache `fit` logs a real pick (not "llama-fit-params isn't in the runtime folder" or "no fit" for every precision).
- [x] A Gemma 4 model with its MTP drafter answers a turn on Metal (speculative decoding on); a picture turn works (from the b12262
  section, whose install and prune checks went with it: b13146 is pinned now).

## midi-control (2026-11-12, plan i-d-like-to-plan-cosmic-horizon)

MIDI control over CoreMIDI (`Midi/MacMidiSystem.cs`, `Midi/CoreMidiNative.cs`), on main (4779c668, the 🎹 item ff4a7279). Needs a USB MIDI
device (a pedal, pad or keyboard); the IAC Driver bus (Audio MIDI Setup › MIDI Studio) works as a stand-in with a MIDI app sending to it.

- [x] `pwsh ./build.ps1 -TestOnly` passes (`MidiSystemTests.Mac_ListsWithoutThrowing_AndAnInputNotThereIsGone` runs here).
- [x] With `NEONSIDEKICK_TEST_MIDI_DEVICE` set to the device's name, `MidiSystemTests.TheNamedInput_…` passes (CoreMIDI is multi-client: the second open succeeds).
- [x] `--smoke` on the published exe: `midi:coremidi` passes (and passes with a note where the MIDI server can't start).
- [x] `--midi-check` on the published exe lists the device, opens it, and prints each press raw and decoded ("· press"); Ctrl+C ends it cleanly.
- [x] The read proc under AOT: a burst of presses (a pad roll) prints every one, no crash, no lost message.
- [x] `/midi learn` in the app: press, pick `/tts` (bare, the toggle), saved; the press then toggles speech at the idle line and during a reply.
- [x] Hot-plug: start with the device unplugged and a binding saved; plug it in: within a few seconds a press runs (the rescan sees a new source without a notify proc). If not, note it: the fix is a notify proc on a run-loop thread.
- [x] Unplug while open: no crash, the Devices tab drops it, and plugging back in reopens it.
- [x] A second copy of the app: both hear the pedal (multi-client), each running its own binding.
- [x] The device name shown is its display name (not "MIDI input 1").

## one-local-model (2026-11-10, plan wild-dancing-quiche)

*LLM one local model* (Common tab, on by default): off, picking another server leaves the embedded model loaded beside it, and
Ctrl+Alt+X still unloads it. *Docker containers one at a time* (Docker tab) is Windows only: nothing to prove here. The Mac's help text
(`HelpMac`) names no containers. On main as b17dbfd4. The only Mac-specific code is `SettingsMenu.ToggleDescribe`'s Mac branch for
the row's on/off line (portable text, so no `[MacFact]` test).

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac.
- [x] `neon_help` (or `/help settings`) for *LLM one local model* reads the Mac text: no Docker containers named.
- [x] Live: *LLM one local model* off, load the embedded model, then connect to another server on this Mac (e.g. LM Studio): the
  embedded model stays loaded (Activity Monitor › GPU, or the perf bar); Ctrl+Option+X twice unloads it and the other server stays connected.
  Pressed during a reply from the other server, the reply goes on, and the notice says the server in use stays connected.
  On again: picking another server unloads it as before.
- [x] `/settings` › Client › LLM: the *LLM one local model* row's line reads "picking another server unloads the embedded model"
  (on) / "the embedded model stays loaded beside another server" (off), naming no containers.

## context-overflow (2026-11-09, plan i-want-to-talk-moonlit-stroustrup)

The mid-turn context guard's overflow gaps: a second summary past a ceiling, the newest results cut to fit past it (a cut result can't be
written back), new results counted at 3 characters a token and pictures by size, a "too long" answer from the server shrunk and sent again,
and a smaller window the server names kept for that server and model. On main as e73769e8, review fixes e3045e5f. No Mac-specific code,
so no `[MacFact]` tests.

- [x] `pwsh ./build.ps1 -TestOnly` passes on the Mac (covers both commits).
- [x] Optional, live: the embedded model under Metal at *LLM context length* 8192, a turn of many large `read_file`s with `--log`; the log
  shows the guard's prune and summary each round, and with the instructions and tools alone past the window, the newest round sent whole.
- [x] Optional, live: the same on a profile whose instructions and tools fit under 8192 (fewer tools): the cut ("cut N tool results to
  fit") and, if the server refuses, the overflow line and the retry.

## Later, out of this pass (2026-12-18, the user's call)

Design work, not checks: plain bullets, counted by no tally.

- From video-files (58.6 until 2026-12-18): the spike. `file.html` loaded with `loadFileURL:allowingReadAccessToURL:`
  (`MacBrowserKit.LoadFile`'s pattern), with `AllowNavigation` and `WebKitPage.IsOurFrame` admitting that one file URL, reading a video
  outside the page's folder; else AVKit's `AVPlayerView`. Results decide whether the Mac's window plays files (QuickTime Player and the
  phone's Video tab play them meanwhile, 58.3 and 58.4).

Needs a Mac with 32 GB or more (moved 2026-12-18, the user's call: nothing of them fits this 16 GB Mac's 10.7 GiB GPU budget, the
smallest Qwen3.8 build being 14.9 GB). Moving them renumbered startup-hangs-kv-cache's 18.6 and 18.7 to 18.5 and 18.6, and llama.cpp
b13146's 60.5 to 60.4; commits before 2026-12-18 use the old numbers.

- From startup-hangs-kv-cache (18.5 until 2026-12-18): Bench Metal's micro-batch before `-ub 2048` is allowed there: the pinned
  `llama-bench` at `-ub 512`, `1024`, `2048` on a 27B at ~44k tokens.
- From llama.cpp b13146 (60.4 until 2026-12-18): A Qwen3.8 model answers a turn on Metal; Qwen4 35B A3B (built in since 906496a9, its
  DFlash drafter from `MTP/`) loads and answers, with a picture.
- From llama.cpp b13146 (60.6 until 2026-12-18): Muse Glimmer 30B Uncensored (20.8 GB, an `/hf` install of TrevorJS's repo since a92e4f9c)
  with its DFlash drafter loads on Metal and answers a turn. Ask me first: it's a large download (skipped in the last three passes).
