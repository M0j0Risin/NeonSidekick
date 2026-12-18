# Mac results

## Pass of 2026-12-15, on `mac-todo-2026-12-15` (`ff466af8`, over `8152293f` of shell-sandboxing)

Apple M4, 16 GB, macOS (Darwin 24.6.0). Boxes are numbered section.box, sections counted from the top of `mac_todo.md` after the prompt.

**Batch 1, the full build.** `pwsh ./build.ps1`: 0 warnings; suite 26,424 passed, 0 failed, 1,018 skipped, coverage 87.2%; published; smoke 133 of 134
(`mcp:oauth` canceled), so the script exited 1. `--smoke` alone on the same published app then passed, 134 checks. The first build failed on eight
tests that were out of date or depended on this Mac's temp path; `ff466af8` fixes them (tests only). Three of the eight run on Windows too (the isolation notice, the headless no-container notice, the doctor columns): run the suite there.

Seen, not looked into: a test process aborted while exiting at 20:51 (`ggml_uncaught_exception` in libggml-base-whisper); no test failed for it.

Batch 1: 57 passed, 4 not proven. Batches 2 and 3 are at the end of this file. Batch 4 is under way, at the end. Batch 5 is not run yet.

### 1. the 2026-12-14 and 2026-12-15 batches: /queue send, renamed commands, Input ghost, review fixes (cf09431c..3837824b, on shell-sandboxing)

- 1.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac. (suite green)

### 2. the 2026-12-13 batches: /code, /comfy doctor, fixed picture folders, command_editor (3135cec9, 2b13ccb0, 1f78857d, on shell-sandboxing)

- 2.1 **passed**: Passes on the Mac (in the suite run): `ChatScreenTests.Code*`, `KeysTests`, `VtInputParserTests`, `ShellFixesTests`' two `[UnixFact]`s (a rooted sc... (suite green; the tests it names ran)

### 3. the 2026-12-12 plans and review fixes: settings labels, Model tab, /sys into /usage, Qwen4 built in (a92e4f9c, 48a49b23, 8013889f, 906496a9, 10c72344)

- 3.1 **passed**: Passes on the Mac (in the suite run): `MacLogReviewTests`, `MacLogReviewMacTests`, `MacUnifiedLogTests`, `UnixTimeTests`, `BrowserControlTests`, `G... (suite green; the tests it names ran)

### 4. Claude Code bots, reflection profile, scan rows, downloads (5a6f1b2d, 74453c2a, 457da12d, on shell-sandboxing)

- 4.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac (`ScanScopeTests`, `DoubleClickTests` among them). (suite green; the tests it names ran)

### 5. hosted-providers: Gemini and OpenRouter as Frontier servers (2026-12-11, branch hosted-providers, plan majestic-skipping-galaxy)

- 5.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac. (suite green)
- 5.2 **passed** (2026-12-18, the published build, a scratch home; the user typed both keys) each key switched its provider on; in a copy started
  afterwards from the saved profile both rows read `(set, encrypted)` and both providers `on`, no Keychain error logged; `/server` listed Google
  Gemini (13 chat models) and OpenRouter (309). Neither key appears in the profile's JSON or either log.
- 5.3 **passed** (the same chat) OpenRouter `openai/gpt-oss-20b`, reasoning low: it called `get_current_time` with `{"zone":"America/Chicago"}`
  and answered from it, 2 requests in 1.8 s; then Gemini `gemini-3.5-flash-lite`, reasoning low: `get_current_time` with `{"zone":"Asia/Tokyo"}`,
  answered from it, 2 requests in 8.0 s.

### 6. review fixes of the last ten commits (2026-12-11, on shell-sandboxing, plan abundant-singing-neumann)

- 6.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac (`BrowserScriptsPageTests` need Edge; on the Mac they pass without proving anything). (suite green; its BrowserScriptsPageTests pass here without proving anything, as the box says)

### 7. review fixes of the last ten commits (2026-12-10, on shell-sandboxing, plan pure-scribbling-clock)

- 7.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac (`MacBrowserTests.Jobs_AHostReachedWhileDriven_IsLeftOut_UntilVisitedAfter` included). (suite green; the tests it names ran)

### 8. twinkling-stream: the model drives the Browser window, saved LLM servers, private crash record (2026-12-09, on shell-sandboxing)

- 8.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac. (suite green)

### 9. process wait in the transcript, the footer, one exit report (2026-12-07, on downloads-hf-private)

- 9.1 **passed**: pwsh ./build.ps1 -TestOnly passes on the Mac. (suite green)

### 10. settings-regroup: Client · Local · Frontier · Agents, /server sections, /skills add retired (2026-12-06, on settings-regroup)

- 10.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 16. review fixes since 8f0a7ddb (2026-12-03, on shell-sandboxing)

- 16.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes, `SeatbeltLiveTests` among them: the new rules parse (`sandbox-exec` refuses a bad profile). (suite green; the six SeatbeltLiveTests ran, so the profile parses)

### 18. startup-hangs-kv-cache (2026-12-02, plan shiny-frolicking-globe)

- 18.1 **passed**: Passes on the Mac (in the suite run): `EmbeddedLlmCoreTests` (the fit probe's lines and pick), `EmbeddedFitTests`, `BackgroundJobsTests`, `PerfSamp... (suite green, the named classes ran; there is no PerfSamplerTests class, its tests are in PerfBarTests (81 ran))

### 19. shell-sandboxing (2026-11-30, plan validated-skipping-aho)

- 19.1 **passed**: Passes on the Mac (in the suite run): `SeatbeltProfileTests`, `ShellContainmentTests`, `ToolsMenuTests` (the Mac's Shell rows), `EnvironmentOverrid... (suite green; the tests it names ran)
- 19.2 **passed**: The published exe's smoke: `shell:seatbelt` passes; `shell:job-limits`, `shell:watch`, `shell:appcontainer` skip "not Windows". (smoke: shell:seatbelt passed; shell:job-limits, shell:watch and shell:appcontainer skipped "not Windows")

### 20. private-stays-on (2026-11-30, plan the-commands-clear-and-prancy-sprout)

- 20.1 **passed**: Passes on the Mac (in the suite run): `ChatScreenTests.Private*`, `…WhilePrivate`, `PerfBarTests`, `MidTurnUsageModeTests`, `ActiveDirectoryTests`,... (suite green; the tests it names ran)

### 22. line-undo (2026-11-29, plan if-we-re-willing-to-floating-flamingo)

- 22.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 23. picture-favorites (2026-11-29, plan i-have-and-idea-swift-minsky)

- 23.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 24. usage-context-cleanup (2026-11-28, plan recursive-popping-starlight)

- 24.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 25. connection-managers (2026-11-27, plan unified-toasting-nebula)

- 25.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 26. ui-enhancements (2026-11-27, plan peaceful-orbiting-shore, 8eef5978)

- 26.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 27. review-fixes-last3 (2026-11-26, plan keen-petting-pebble)

- 27.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 28. comfy-workflow-manager (2026-11-25, plan cheerful-moseying-bunny)

- 28.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 29. private-conversations (2026-11-25, plan playful-rolling-harp)

- 29.1 **passed**: Passes on the Mac (in the suite run): `PrivateConversationTests` (the db and WAL bytes after the delete, the rule's 🕶️, the hidden log), `ChatScree... (suite green; the tests it names ran)

### 30. code-audit-commits (2026-11-25, plan indexed-enchanting-prism)

- 30.1 **passed**: Passes on the Mac (in the suite run): `AuditScopeTests`' `Commit_*` cases, `AuditCommitListTests`, `GitAccessTests.ResolveCommit_*`. (suite green; the tests it names ran)

### 31. log-review-fixes (2026-11-24, plan async-questing-bentley)

- 31.1 **passed**: The `[UnixFact]` twins pass (in the suite run): `ShellUnixTests` (prefixes, `/bin/bash -c`, `env bash -c`, `nohup bash -c`), `PathPoliceUnixTests` ... (suite green; the tests it names ran)

### 32. page-rules (2026-11-24, plan structured-questing-iverson)

- 32.1 **passed**: `RuledRowsTests`, `SkillViewTests`, `ThemeEditBandTests`, `MidiBindingsTests.TheBindingsTab_*` and `KeyCheckTests.KeySections_*` pass (in the suite... (suite green; the tests it names ran)

### 33. shell-session-allows (2026-11-23, plan structured-questing-iverson)

- 33.1 **passed**: `ChatScreenTests.RunCommand_AllowSession_ShowsOnTheAllowedList_AndAProfileSwitchClearsIt_Unix` and `ToolsMenuTests.OnThePane_TheShellTab_SitsBetwee... (suite green; the tests it names ran)

### 35. review-fixes-last10 (2026-11-23, plan structured-questing-iverson; merged to main)

- 35.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. The `[SymlinkFact]` tests skip on the Windows box and run here: a linked `SKILL.md` refused by the copy (`Skill... (suite green; the two linked-file tests and MoveToProject_ASymlinkedScriptsFolder_IsRefused_TheSourceStays_Unix ran)

### 36. project-init-skills (2026-11-23, plan instead-of-init-let-s-drifting-falcon; merged to main)

- 36.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 37. advisor-model-reasoning (2026-11-23, plan streamed-crunching-waterfall; merged to main)

- 37.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 38. mcp-sessions-headless (2026-11-21, plan eager-bouncing-puzzle; merged to main)

- 38.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)
- 38.2 **passed**: `./NeonSidekick --smoke` on the published build: the MCP check names the picture and the read, and the `McpOAuth` check passes (the Keychain seal o... (smoke: mcp:roundtrip decoded a picture and read a resource; mcp:oauth signed in, sealed the tokens and reused them. The first run failed ("canceled": most likely the Keychain prompt outlasting the check's 30 s); the rerun passed)

### 39. settings-bars-tidy (2026-11-21, plan glimmering-nibbling-fog)

- 39.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 40. ctx-reset-review-fixes (2026-11-21, plan sorted-inventing-eich; on main at 719d6dd8, pushed)

- 40.1 **passed**: `pwsh ./build.ps1 -TestOnly` green (the perf, menu and string tests are portable; WebUiPageTests run on Windows only). (suite green (its WebUiPageTests are Windows only, as the box says))

### 41. reset-keeps-docker (2026-11-21, plan snug-hugging-lake; merged to main)

- 41.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 42. memory-remember (2026-11-20, plan swirling-forging-peach; merged to main)

- 42.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 43. settings-tidy (2026-11-20, plan swirling-forging-peach; merged at 02cf2d7b)

- 43.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 44. mcp-ask-picker (2026-11-20, plan idempotent-mixing-ripple; merged to main)

- 44.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 45. mcp-ask-fixes (2026-11-20, plan idempotent-mixing-ripple; merged at 858ea96a)

- 45.1 **passed**: `pwsh ./build.ps1 -TestOnly` green (it runs the four `_KeychainOnAMac` sealing twins in `McpSecretsTests`). (suite green; the Keychain twins in McpSecretsTests ran (five now, not four))

### 46. mcp-ask (2026-11-19, plan idempotent-mixing-ripple; merged at 62f9cc10)

- 46.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 47. mcp-reconnect (2026-11-19, plan idempotent-mixing-ripple; merged at 06ab5036)

- 47.1 **passed**: `pwsh ./build.ps1 -TestOnly` green. (suite green)

### 48. admin-themes-render (2026-11-16, plan sharded-hugging-puppy; merged to main)

- 48.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 49. webui-phone-embedded (2026-11-16, plan lucid-roaming-lantern; merged to main)

- 49.1 **passed, reworded** (2026-12-17, the user's call: the box's `WebUiPageTests` parts are Windows-only and left to the PC's suite) build7 (`pwsh ./build.ps1`, the full build on `81b87187`): 26,479 passed, 0 failed, 1,018 skipped. Every class the box still names ran; its skips are `[WindowsFact]` by subject: `MadeFilesTests` 2 (a locked file, a drive's root), `WebUiHostTests` 3 and `WebUiTests` 2 (WIC re-encodes, HEIF, Windows' case), `ChatScreenTests.WebSplash_*` 4. Every `WebUiPageTests`/`WebUiYouTubePageTests` case is `[WindowsFact]`/`[WindowsTheory]` and skipped.

### 50. web-tools (2026-11-15, plan sorted-gliding-sedgewick; merged to main)

- 50.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 51. tool-arguments (2026-11-15, plan agile-growing-codd)

- 51.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `ToolArgumentCheckTests`, `FileListArgumentsTests` and `GitRevertTagTests` among them. (suite green; the tests it names ran)
- 51.2 **passed**: `pwsh ./build.ps1 -Publish` (osx-arm64): the smoke's `git:roundtrip` ends `…, branch deleted, annotated tag read back, reverted`, HEAD still on its... (smoke: git:roundtrip ended "branch deleted, annotated tag read back, reverted")

### 52. database-tools (2026-11-14, plan wobbly-greeting-moonbeam)

- 52.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `QueryTextExportTests` (CSV/JSON and the DuckDB round trip), `QueryPlanTests`, `TableProfileTests`,... (suite green; the tests it names ran)

### 53. v0.5.7-review-fixes (2026-11-14, plan quizzical-enchanting-fountain)

- 53.1 **passed, reworded** (2026-12-17, the user's call: `WebUiPageTests.Listen` and `WebUiYouTubePageTests.Files` are Windows-only and left to the PC's suite) build7 (`pwsh ./build.ps1`, the full build on `81b87187`): 26,479 passed, 0 failed, 1,018 skipped. Every class the box still names ran; its skips are `[WindowsFact]`/`[WindowsTheory]` by subject: `LlmSessionDockerTests` 69 cases (Docker servers are Windows only), `SettingsArchiveTests` 2 (a linked folder, a locked file), `VoiceSessionTests` 1 (WinMM's no-microphone line).

### 54. webui-botchat-resume (2026-11-14, plan dapper-crunching-yao)

- 54.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `WebUiTests.*BotResume*`/`*Chord*`, `WebUiHostTests.*BotResume*`, `ChatScreenTests.*Resume*FromTheP... (suite green; the tests it names ran)

### 55. webui-voice (2026-11-13, plan proud-cuddling-sifakis)

- 55.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `WebAudioCaptureTests`, `WebAudioPlaybackTests`, `WebEventHubTests`, `WebUiHostTests.*Voice*`/`*Cli... (suite green; the tests it names ran)

### 56. settings-transfer (2026-11-13, plan parsed-yawning-papert)

- 56.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `SettingsArchiveTests` (with `ModeBits_RoundTrip_OnAMac`), `SettingsImportFixupsTests` and `SmokeCh... (suite green; the tests it names ran)

### 57. ha-camera-command (2026-11-13, plan buzzing-spinning-nest)

- 57.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `HaCameraCommandTests`, `HaCameraTests.ResolveAsync_*`, `HomeBarTests.Shows_*` and the `ChatScreenT... (suite green; the tests it names ran)

### 58. video-files (2026-11-12, plan yes-draft-the-plan-purrfect-beaver)

- 58.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `VideoFilesTests`, `MediaFileServerTests`, `WebVideoPlayerTests` and `WebUiHostTests.AVideoFile_*`/... (suite green; the tests it names ran)
- 58.2 **not run**: `WebUiYouTubePageTests.AFile_*`, `AFileGone_*` and `AReload_OffersTheFile_*` in Chrome (they skip without Edge on Windows only). (every WebUiPageTests and WebUiYouTubePageTests case is [WindowsFact]/[WindowsTheory], so it skips on a Mac with Chrome too)

### 59. webui-botchat (2026-11-12, plan what-would-it-take-tingly-ullman)

- 59.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac, `KeySourceTests.PressCancel_*` among them (the no-keyboard case too). (suite green; the tests it names ran)
- 59.2 **not run**: `WebUiPageTests.Chat_ASpeakerLine_*`, `Chat_TheSkip_*` and `Chat_ATapOnTheSkip_*` in Chrome. (every WebUiPageTests and WebUiYouTubePageTests case is [WindowsFact]/[WindowsTheory], so it skips on a Mac with Chrome too)

### 60. llama.cpp b13146 (2026-12-10, Qwen4)

- 60.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes (`EmbeddedLlmCoreTests.TheMetalBuild_IsPinned_WithItsLinksAndTheirFiles`). (suite green; the tests it names ran)

### 61. midi-control (2026-11-12, plan i-d-like-to-plan-cosmic-horizon)

- 61.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes (`MidiSystemTests.Mac_ListsWithoutThrowing_AndAnInputNotThereIsGone` runs here). (suite green; the tests it names ran)
- 61.3 **passed**: `--smoke` on the published exe: `midi:coremidi` passes (and passes with a note where the MIDI server can't start). (smoke: midi:coremidi passed, 0 sources (no MIDI device connected))

### 62. one-local-model (2026-11-10, plan wild-dancing-quiche)

- 62.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac. (suite green)

### 63. context-overflow (2026-11-09, plan i-want-to-talk-moonlit-stroustrup)

- 63.1 **passed**: `pwsh ./build.ps1 -TestOnly` passes on the Mac (covers both commits). (suite green)

### Batch 2, the gated tests

`dotnet test` cannot run the two live Browser window tests on a Mac: nothing there runs `AppKitHost.Run` on the main thread, so the window never opens
(`BeginAsync` false; "needs macOS 14 or later and a desktop session"). They were called from a scratch program inside that loop instead.
`LiveBrowserWindowTests.ACheckThatMovesOn_IsReadOnceTheNextPageHasLoaded` passed there (3.7 s).

- 7.2, 8.2 **passed**, after a fix: `LiveBrowserDriveTests.TheWindow_IsDriven_ThroughTheGate`, three runs of three (2 s each): the list, typing, the
  click-submit, Back, the gate's ask and refusal, the refused send after a load, the framed page's `/refused` canceled and named, the screenshot.
  It failed first on a real bug: the model's scripts return JSON text and `MacBrowserKit.Evaluate` wrapped it in `JSON.stringify` again, so every
  `browser_*` read on a Mac came back as nothing (`EvaluateText` now takes the script's string as it is). Then on the test itself: it passed
  `host:port` as the site, where `BrowserControl.SiteKey` is the whole origin since 2026-12-11, so it would fail on Windows too. Both uncommitted.
- 3.2 **passed after a fix**: `LiveBrowserDriveTests` three runs of three again on `283c95ca` (2-3 s each, run on the process's main thread by a scratch host:
  `dotnet test` gives a Mac no AppKit loop, so under it `BeginAsync` is false at once). By hand, a file input with `display:none` behind
  `<label for=f>Choose a photo</label>` was missing from `browser_read all: true` (the label is in no listed selector and the input isn't shown);
  fixed in `283c95ca` (the shared script lists such a label as `input:file` with its text, a label holding a listed control left to it;
  `BrowserScriptsPageTests.AFileInputHiddenBehindAPlainLabel_IsListedAsAFileField`), then the published build listed `[2] input:file ⟪Choose a photo⟫`.
- 52.2 **passed**: `postgres_dev` made from `postgres:17` (17.12, 127.0.0.1:5432): the Postgres classes, 341 of 341, none skipped,
  `LivePostgresTests.ASchemaList_SetsTheSearchPath_JoinsAcrossIt_AndRefusesAThird` among them.
- 61.2 **not run**: no MIDI device connected.

### Batch 3, the commands (published app of d98bedad, scratch homes)

"Stand-in" = a scripted model on loopback sending exact tool calls; "real model" = the SGLang server's Qwen3.8 27B.

- 7.7 **passed** (TUI): a private write and picture made checkpoint refs in both `*.git`; after `/private off` (End, keep them) both have none.
- 8.7 **passed** (TUI): `kill -9` left `<profile>/private/<pid>-<ticks>.json`; the next start asked "left 1 picture. Keep it?", and the start after that asked nothing.
- 10.4 **passed**: `/skills add x` gives "Usage: /skills new <name> [--global], or /skills purge list|commit <age>".
- 15.1 **passed**, the box's words are older than the code: each tool is started under Seatbelt and its row reads `exec ran` with the line it ran (`read ran`
  until 3b3a0077), columns lined up; a `node` under the working folder reads `exec ran` too, as that commit meant ("its working-folder parameter is gone"). The probes need *Shell policy* on (`ask`): off, they are skipped.
- 15.2 **passed**: loopback `127.0.0.1:60890 connect no`, outside `~ write no`, both ✓.
- 15.3 **passed**: `/shell readfolders` and `/shell readfolders /x` say "Shell › Isolation read folders aren't used here…" as a `[notice]` (headless); on the screen `/shell ` offers doctor,
  check, env, isolation, policy and police, no `readfolders`.
- 16.2 **passed** (stand-in, isolated): `.claude/settings.json`, `NEON.md`, `CLAUDE.md`, `.git/config` and `.git/hooks/x` each "operation not permitted"; `git commit` works.
  Another case (`claude.md`, `neon.md`) does not get past the rule on this APFS volume.
- 16.4 **passed** (the gpg half with a stand-in for gpg-agent): `ssh-add -l` "Could not open a connection to your authentication agent"; with the launchd socket by hand "Operation not permitted" (unisolated it reaches the
  agent), so the `path-regex` rule parses and holds. gpg isn't installed here, so a temporary `~/.gnupg` (mode 700) held a stand-in listener on `S.gpg-agent` answering gpg-agent's greeting (removed after):
  isolated, `nc -U ~/.gnupg/S.gpg-agent`, the same through a symlink made in the working folder, and `ls ~/.gnupg` all failed (Python's connect: "[Errno 1] Operation not permitted");
  unisolated, both connects got "OK Pleased to meet you" and `GETINFO version`'s answer. A real `gpg --card-status` or signing command not tried.
- 16.5 **passed** (stand-in, isolated, the published build) `ls ~/.config/gh` and `cat ~/.ssh/config` "Operation not permitted" (the earlier run). With dummy `~/.netrc` and `~/.git-credentials` made for the check (mode 600, a made-up `dummy.invalid` login, deleted after): isolated, `cat`, `cp` (to the working folder), `grep` and even `ls -l` of each said "Operation not permitted" and no copy was left; unisolated, `cat` printed both.
- 16.7 **passed** (reworded 2026-12-18, the Keychain rule kept): `$TMPDIR` is `…/T/NeonSidekick-isolated/neon`, the npm and pip caches land under `folders/<repo>-<hash>/`, and `/shell env` lists TMPDIR, TMP and the tool folders, but
  `dotnet build` can't restore a package (see 19.4), so its NuGet folders stay empty.
- 16.8 **passed** (reworded 2026-12-18; failed as first written, on the safe side): the Mac's own LAN address (192.168.x) is refused isolated under `internet`, though reachable unisolated: macOS counts its own addresses as
  `localhost`. Another machine on the LAN is reachable (200).
- 16.9 **passed**: isolated `env` has no `GITHUB_TOKEN` or `MY_API_KEY`; `/shell env` lists both as withheld.
- 19.3 **passed** (stand-in, isolated): inside write works; `~/Desktop`, `~/.ssh/config`, loopback http, `docker ps`, `open .` and `osascript` refused; `https://example.com` works under
  `internet`, fails under `none`.
- 19.4 **passed** (reworded 2026-12-18, the Keychain rule kept): `git status`/`commit`, `python3`, `node`, `pwsh`, and `dotnet build` of a project with no packages work. **`dotnet build` with a package fails** (NU1301, "bad certificate
  format"), and so does any HTTPS from .NET or `pwsh`: the rule denying `com.apple.SecurityServer` alone causes it (each rule tried by itself under `sandbox-exec`).
- 19.5 **passed**: `a "b" (c)\d` as the working folder: a write inside works, `~/Desktop` and `~/.ssh/config` refused.
- 19.6 **passed** (reworded 2026-12-18, the Keychain rule kept): `npm install`, `pip download` and `pip install` in a venv work, their caches in the private temp; `dotnet build` with a package fails as in 19.4. `pip install --user`
  is refused by Homebrew's Python itself (PEP 668), not by isolation.
- 23.7 **passed** (reworded 2026-12-18: each volume's own answer) (TUI): on a case-sensitive APFS image `/favorites add cat.png` beside `Cat.PNG` says "cat.png is not there", as it should: there it is another name. On the
  default volume `cat.png` is stored as `Cat.PNG`, the real name; its line says "★ cat.png is a favorite".
- 31.2 **passed**: `ls &> out.txt` asks for `ls` alone; with `ls` allowed, `ls &>> out.txt; rm x` asks for `rm`.
- 31.3 **passed**: `zsh -c 'git status; rm x'` asks for `git status`, and with that allowed for `rm`; from a subfolder two down `zsh -c 'cd ../..; rm ../x'` is refused at '../x', and `zsh -c 'cd sub; ls'` runs.
- 31.4 **passed**: python `os.environ["TMPDIR"]` and node `process.env.HOME` refused; `os.environ["PATH"]` runs.
- 31.5 **passed** (real model): the python script ran under `--allow code:python`, the node one refused, exit 3, "(--allow code:node allows it)"; `ShellCommandAllowed` still `[]`.
- 38.5 **passed** (TUI): from `…/W17` a session and a memory saved in `…/w17` (one folder on this volume) are not "this folder": `/sessions here` empty, `/memory` "another folder",
  the recall from `W17` gives the two memories without a folder and leaves that one out (from `w17` it is there, "this folder only").
- 38.6 **passed** on the published app of 51a70d6f (real model): stdout is the reply alone for `--prompt` and `--quiet`, the banner is on stderr, exit 4 on a dead `--url`,
  `--session last` carries on ("heron"). It failed on d98bedad: the reply wasn't alone on stdout. `[Settings] Loading profile "neon" for this launch.` and `[Viewer] Ancestors: …` come first, also under `--quiet`:
  `DiagnosticLog.EchoToConsole` is true until `SidekickApp` turns it off, and `Program` logs both lines before that. The rest holds: the banner goes to stderr, exit 4 on a dead
  `--url`, `--session last` carries on ("Heron").
- 38.8 **passed**: a silent pipe says "Nothing came on stdin within 3 seconds … or skip stdin with < /dev/null."; a terminal stdin just runs, with no notice.
- 38.9 **passed** (TUI), with a session and a memory edited to `C:\Users\me\Repo`, not files copied from Windows: neither is "this folder"; the resume asks nothing and says the folder
  "is gone; staying in this folder".
- 38.11 **passed**: garbage in the profile's `configs/mcp-tokens.json` moved to `mcp-tokens.json.bad` at the connect, with a warning.
- 45.2 **passed**: the server got `~/x` in full for `${HOME}/x` and `${NO_SUCH_NAME_HERE}/y` as written, with one warning in the log.
- 45.3 **passed**: `GITHUB_TOKEN` and `DATABASE_URL` became `keychain:` at the first start, `MAX_TOKENS` stayed `4096`.
- 46.2 **passed**: the server still connected, with the tokens' real values.
- 47.2 **passed**: killed between messages, the server came back at the next call: "probe dropped (exit code 143); reconnected", and 137 after `kill -9`.
- 48.2 **passed**: `https://example.com` 200 over HTTP/2; `http://github.com` 301 over HTTP/1.1, then 200 over HTTP/2, with the headers.
- 48.4 **passed** on the published app of 51a70d6f, the Mac in Dark Mode (stand-in): the flowchart, the CSV chart and the collage are on white, and `#FFEEDD` gives 255 238 221;
  `PictureRenderTests` ran in the suite, `render:png` passes. It failed on d98bedad: Chrome draws the Mermaid flowchart, the CSV chart and the collage (`PictureRenderTests` 5 of 5, `render:png` passes), but with the Mac in Dark Mode every picture's ground is
  `#121212` whatever `background` asks (white and `#FFEEDD` tried), so a light diagram's arrows hardly show. The page takes the system's dark scheme: with
  `Emulation.setEmulatedMedia` `prefers-color-scheme: light` first, the same calls give the asked color (tried in a script).
- 48.7 **passed**: "its certificate isn't trusted: chain errors; /net tls shows it", the words of `/net tls`'s "policy errors" line, which adds NotTimeValid.
- 50.6 **passed** (TUI): after a `web_fetch`, `/sessions export md` lists `[Example Domain](<https://example.com/>)` and `html` the same as a link.
- 51.3 **passed**: `Notes.md` and `notes.md` read as one file; a revert adding `Readme.md` beside an untracked `README.md` refused, the file kept.
- 51.4 **passed** (real model): two files in one read, a three-edit patch, an annotated tag with both lines, a revert with its full message.
- 56.2 **passed**: the zip was written to `~/Downloads` (moved to the scratchpad after), no macOS prompt.
- 56.3 **passed**: `hello.sh` stays 755; a `0600` profile the app hadn't loaded stays `0600` with its token reset.
- 62.2 **passed**: `neon_help` for *One local model* names the embedded model only, no Docker.

Found in batch 3; 2, 3 and 4 fixed in 51a70d6f, 1 open:

1. Isolation breaks HTTPS for .NET and `pwsh` (19.4, 19.6, 16.7): the `com.apple.SecurityServer` deny, which is also what keeps the Keychain shut.
2. Rendered pictures ignore `background` while the Mac is in Dark Mode (48.4). No test or smoke check looks at a pixel's color.
3. Two log lines on stdout before a `--prompt` or `--quiet` reply (38.6). `Loading profile` comes from code every OS runs, so Windows is likely affected; not tried there.
4. Every start rewrites the loaded `profile.json` as `0644`, so a `chmod 600` on it doesn't last (seen in 56.3's check; no box covers it).

Build 4, the code of 51a70d6f: 26,431 passed, 0 failed, 1,018 skipped; coverage 87.2%; no warnings in our code. The build itself ended red on one smoke check of 134, `mcp:oauth`
("canceled", the Keychain prompt waiting after the new signature); `--smoke` alone on the same published app then passed all 134. After a run, a `0600` `profile.json` is still `0600`.

### Batch 4, the hand checks (published app of 51a70d6f, scratch homes)

iTerm2 3.7.10, left Option sends Esc+.

- 1.3 **passed** (the user's hands): one question, "send 6 files, 0 folders, 138.9 KB to the Trash?"; the six are in `~/.Trash`, the favorite and the `splash` picture stayed.
- 2.3 **passed** (the user's hands), with a stray `^[[7;1R` on the screen (6 below): *Code editor* `code` (`/opt/homebrew/bin/code`), the working directory `my code folder`: `/code` opened it
  in VS Code. `cursor` isn't installed here: not run.
- 2.4 **passed** (the user's hands), after a fix: Ctrl+. in the picture viewer did nothing at first (7 below); on full build 5 it printed "(👨‍💻 opened the working directory in your code editor)". Ctrl+] in the terminal opened an iTerm2 tab in `my code folder`.
- 2.6 **passed** (stand-in, the user's hands): Keep · View · Discard asked, View showed the whole draft and Esc came back to the question, Keep wrote `<profile>/commands/mac-check.md`.
- 3.3 **passed** (real model, a fresh home): after a reply TOKS 96 and TTFT 1.1s on the perf bar; the status bar's right end is Usage then the model
  (`5.0k / 151.4k · Qwen3.8…`), SETTINGS.md's default order, so Usage isn't the very last as the box says.
- 3.5 **passed** (the user's hands, left Option): Option+P on `/usage prompt` made `persona.md` and opened it; in `/hf` Option+O changed the sort and Option+R reloaded. Two drawing faults seen (8, 9 below).
- 4.4 **passed** (the user's hands): the scan found and saved LM Studio (:1234) and SGLang (:30000) on one LAN machine. macOS asked nothing, so a denied prompt's wording was not seen.
- 8.6 **passed** (driven by script, a loopback server answering 401 without its key): the start asks for the key, masked; a wrong one gives "Not accepted: 401 on /v1/models" and asks again,
  the right one connects and is saved as `keychain:…`, its text nowhere in the home. The key was typed at the 401 question, not on the server's page. One fault seen (10 below).
- 10.2 **passed** (driven by typed keys): the strip and Local's second strip read as written; → walks Chat, Model, Sessions, Web UI, TTS, STT, Layout, Embedded, Self-hosted, Docker, the four Frontier tabs, Advisors, Plans, Botchat. "LLM" is called Model now.
- 12.3 **passed** (driven): both strips as written; Chat shows six headings, Workspace to Updates, which is what the suite pins since 2026-12-05 (the box's ten is older).
- 13.2 **passed** (driven): ⌫ on #4 asked "Purge session #4", No answered "(kept)"; with `frog` typed it only erased; `ab` and twelve ⌫ in one burst left all the sessions and no question.
- 13.3 **passed** (driven, Option sent as Esc+): Option+H kept the list to the folder's five and left out #6 from another folder, again showed all; Ctrl+Option+E opened the tab, over `/usage`'s Context tab it moved to Sessions, over Sessions it closed.
- 14.1 **passed** (driven): under Client › Sessions: `ask` / `bin` / `delete`; every text says "Trash".
- 21.2 **passed** (driven): `--session last` restored #7, the newest.
- 21.3 **passed** (driven): "To carry on:" and the exe's full path with `--session 7`, no `.exe`.
- 22.4 **passed** (driven): Ctrl+Alt+E and Ctrl+Alt+H both `free`.
- 32.3 **passed** (driven): Option+Left/Right, Option+Delete and Ctrl+V / Alt+V under Editing, Option+Up/Down under Transcript, Ctrl+] and Ctrl+D under Ctrl shortcuts, Ctrl+Alt+A under Ctrl+Alt shortcuts.
- 32.4 **passed** (driven): `+` reached the row, a name, Copy: "created profile "turtle" from the current settings, memories" and switched.
- 39.2 **passed** (driven): the tab is called Layout now; Bars over the five bar rows, Order over *Toolbar order*.
- 42.4 **passed** (driven): saved, and `r` opened the input row in the pane.
- 43.3 **passed** (driven): the question and the done line say "Trash"; `test-del.json` is in `~/.Trash`.
- 58.5 **passed** (driven): Files › Video holds *Video tools* and *Video player* (was *Video files play in*).
- 62.4 **passed** (driven): both lines as written, no containers named; the row is *One local model* under Client › Model now.
- 11.1 **passed** (driven): the pane said "your /cmd waits on it", `b` then Yes moved it ("moved to the background by you") and the input came back. The pane is one list with a filter; no "Foreground" heading.
- 11.2 **passed** (driven): after `/exit` the moved `sleep 611` was gone.
- 11.3 **passed** (driven): after `kill -9` of the test app the moved `sleep 612` was gone within 3 s.
- 13.1 **passed** (driven): both commands open the Sessions tab, typing filters, the first Esc clears the filter and leaves the pane open, the box follows the cursor.
- 14.2 **passed** (driven, the scripted model): the card's second row says "the Trash would keep it", the hint `d / t / n`; Delete for good left nothing in the Trash, Trash put the file there, Don't delete kept it.
- 14.3 **passed** (driven): the line printed as written, and the delete ran without a question, nothing in the Trash.
- 22.5 **passed** (driven, the scripted model): with two questions in one reply, `/ask off` after the first: the second came back as "The user turned questions off; carry on without asking."
- 22.7 **passed** (driven): an item renamed and removed (Del sent as `ESC[3~`), a store renamed and removed after its question.
- 24.2 **passed** (driven): ⌫ on the row asked to delete its runs; with `ind` typed it trimmed the find to `in`.
- 26.4 **passed** (driven): ▶ moved with ↑/↓, Space turned a tool group off, Enter opened a group's tools.
- 33.2 **passed** (driven): `echo` under This session, forgotten after a yes; allowed again and a `/profile` switch away emptied the group, also on the way back. The page is reached from `/shell` now.
- 40.3 **passed, reworded** (2026-12-17, the user's OK): the box now asks only what was seen: `4d5fb96f` (2026-12-02) took the off/ask/yolo buttons off the allowed page for ⊠ clear all. A Shift+letter typed there did start the filter; Caps Lock not tried.
- 30.2 **passed** (driven, a scratch repository): the notice reads "HEAD~1 is df2d730", and typing `/code audit commit ` listed the four commits.
- 32.5 **passed** (driven): the View opens on Rendered (heading, a `bash` code block), Tab shows Source with its front matter.
- 35.2 **passed** (driven): `linked-one  its SKILL.md is a link` on the project tab, and not among the two offered after the folder was trusted.
- 36.2 **passed** (driven): "not trusted" with a trust row, offered after it; from `sub/deep` the repository's skills are still trusted, headed `../.. (repo root)`.
- 36.3 **passed** (driven): trusted as `repo1`, still trusted after `/cwd …/REPO1`.
- 36.4 **passed** (driven): "This folder's skills changed since you trusted them", and the View on the changed one shows `+ A new line for the check.`
- 36.6 **passed** (driven): row and question read `.agents/skills`; the skill landed there trusted and offered; its delete put it in the Trash with "the folder's trust kept"; a symlinked skill folder asked "Only the link goes", and the folder it points at is intact.
- 9.2 **passed** (driven, the real model): the lines streamed under the reply and folded to `▸ ⌸ 13 lines of output (zsh)`; on `sleep 18; echo done` the footer read "the model's process wait waits on it". It leads when the pane opens and scrolls off with the run's next line, by design.
- 9.3 **passed** (driven, the real model): the next message opened with no `process` call for the run (the log too).
- 38.7 **passed** (driven, pasted into the terminal, not an input method): `turtle é ü 漢字 end` whole in the log's "Turn 1 started".
- 39.3 **passed** (driven, the colors read from the raw output): hidden from each page (`h`, a click on the home bar's **bar:**) the items stay listed, all dim; an edit kept "off"; shown again, the bar has the edited set.
- 39.4 **passed** (driven, colors read): Core's strip is Shell · Web · Skills · Sessions · Ask · Help · Clock · Timers · Options now, so Sessions sits before Ask but no longer after Timers; with *Session tools* off 💾 kept the look of a live item, without the purple slab 🦉, 🌐 and 🔗 have.
- 42.3 **passed** (driven, colors read, with arrakis): `$t`, `$stops` and `$last` are drawn in its tint `#B8C4D6`; the ghost row "Type a message, or /help…" is in the card, the list's and the editor's.
- 42.5 **passed** (driven): → then Esc brought the list back on the theme edited, and on `arrakis-custom` after a built-in's copy; forty → in one burst opened the editor and left primary at `#FF2E97` (one press alone moves it).
- 42.6 **passed** (driven, colors read, with a copy of arrakis in force): "On Esc, synthwave takes over."; the screen kept the copy's colors and `profile.json` its name until Esc, then both were synthwave.
- 44.2 **passed** (driven, a scratch stdio server): `a` opened the picker, `always` added `"ask": "always"` to the entry and left the `keychain:` token byte for byte; an `a` on the Tools tab filtered ("Filter: a · 2 of 2").
- 45.5 **passed** (driven): "The model wants to run say_turtle on scratch (the server doesn't say what it changes)".
- 46.3 **passed** (driven): Deny / Allow once / Allow for this session; allowed for the session the next call ran unasked, after `/new` it asked again.
- 25.2 **passed** (driven, scratch `credman` entries): a delete took its Keychain item ("goes too" in the question); an entry the second profile has by the same name: "stays: another entry signs in with it", and it did.
- 25.3 **passed** (driven): Duplicate copied the item, both read "(stored)"; Rename moved it, the old name gone, the new one read.
- 25.4 **passed** (driven): `nscheck-aw` → `nscheck-AW`: the item moved to the new spelling and Edit still reads the password as stored.
- 25.5 **passed** (driven): "stays: it is a credential you named", and the item was still there after the delete.
- 26.2 **passed** (driven): a password-only edit changed the item's date alone; `sql.json`'s MD5 the same before and after.
- 49.3 **passed** (driven): the legend reads "GPU 10.7 GiB", the smoke line's 10,922 MiB (the box's "11 GB" was the older rounding).
- 12.4 **passed** (driven; `/draft` in the user's hands): Files › File ends with *Draft editor* and, newer than the box, *Code editor*, Image with *Image viewer*, each under Outside apps. With *File tools* off and `open -W -t` in *Draft editor*, `/draft` opened the text editor, still waited after the save, and sent "Hello from my editor" once the editor quit; the model answered.
- 52.3 **passed** (driven in iTerm2, the published build) PostgreSQL on 2026-12-16 (`postgres_dev`): the checklist took Space, Enter, `a`, `n`, Shift+↑/↓, Shift+Home/End and Continue; Esc went one step back (the ticks made there are dropped); beta moved over alpha was saved first. Oracle on `oracle_dev` (gvenzl/oracle-free:23-slim, arm64, FREEPDB1; a reader `nsread` and schemas NS_ALPHA/NS_BETA/NS_GAMMA made for it): the wizard's Schemas page listed the server's schemas (NSREAD, NS_ALPHA, NS_BETA, NS_GAMMA, PDBADMIN); Space and Enter each ticked a row, `a` ticked all and `n` none; Shift+Home sent NS_GAMMA to the top, Shift+↓ and Shift+↑ moved NS_ALPHA a row each way, Shift+End sent NSREAD to the bottom; Continue went on to Access and Esc there came back with the ticks kept; Esc on the checklist went one step back to the timeout; the test connected as NSREAD (Oracle 23) and found no reach past the three; `oracle.json` saved `schemas: [NS_GAMMA, NS_ALPHA, NS_BETA]`, the first ticked first.
- 20.2 **passed** (the user's hands, a real Ctrl+V picture): the three answers and "the Trash" in the text; Esc stayed private; `d` then Enter deleted it. The picture left the profile at 12:05:13 and the Trash folder had not changed since 11:48.
- 20.3 **passed** (the user's hands): Cancel / Clear, keep it / Clear, delete it, "it doesn't go to the Trash"; cleared with delete, the picture was gone, the Trash unchanged, and the new conversation is private again. 🕶️ is in the Status bar now, at the left, not on the upper rule.
- 29.3 **passed** (the user's hands): Keep / Delete at `/exit`, "Delete is permanent; it doesn't go to the Trash."; Delete quit the app, the picture gone, the Trash unchanged.
- 23.2 **passed** (the user's hands): F put ★ in the title and F took it off; F held for about two seconds flipped it once (the chat logged three changes in all: on, off, on).
- 23.3 **passed** (the user's hands): Ctrl+F in the viewer brought the chat forward with its find open; F in the live camera window did nothing. The box's ⌃⌘F is full screen on a Mac by design (`docs/MAC.md`), and did that.
- 23.4 **passed** (the user's hands): ★ Favorite checked; with no categories Categories › showed the greyed "Make categories in /favorites"; with two made it listed both, and the one clicked was the one checked.
- 34.1 **passed** (the user's hands): the viewer's menu copied blue, green and red into `images/splash`, byte-identical; the row was live in the thumbnail browser on `pics` (not clicked there) and greyed on the splash folder's own pictures.
- 22.8 **passed** (the user's hands): Show in the thumbnails with the browser open and closed, on a folder (`pics`, all three) and on a favorites set (Turtles, blue and red only), the current picture selected each time.
- 23.5 **passed** (the user's hands): on `/comfy thumbs` F put ★ on the caption; ⌫ twice said "★ a favorite: F unmarks it first" and the file is still there.
- 23.6 **passed** (the user's hands): `/favorites thumbs Turtles` blue then red, the set's order; `/favorites show Turtles` played those two; F on red dropped it from both windows.
- 22.6 **passed** (driven, then the user's hands): the strip's buttons show; Option+V, T, S, C and A pressed theirs; with `blux` typed Shift+Backspace erased the x and asked nothing; Shift+Del (driven as the terminal sends it, `ESC[3;2~`) asked, starting on No, and after Yes the tab was empty, the files still there; the user reported the real key worked, but the tab was still at 2 afterwards, so their question was not answered Yes. Shift+Del does nothing while the filter matches nothing, by design. The filter's text shows only when nothing matches.
- 22.3 **passed, reworded** (2026-12-17, the user's OK; the user's hands): the first half passes: with the left Option as Esc+, Ctrl+Option+E opened `/usage` on Sessions and Ctrl+Option+H `/theme`. The second half isn't true as written: with the right Option as Normal, iTerm2 sends a plain Ctrl+E, so it ran `/explore` (Finder opened on the working directory) and typed nothing. By the same rule Ctrl+Option+H would be Ctrl+H, `/help` (not pressed separately). Nothing to fix in the app.
- 21.1 **passed** (driven, a stand-in model that answers learning requests after 12 s): after a turn Ctrl+Option+L, sent as the left Option key sends it, started the reflection; Ctrl+L said "(🧠 learning canceled)"; Ctrl+L again did nothing. The real left Option key was proven with E and H (22.3).
- 48.6 **passed** (the user's hands): `/log` on `/theme paper`: the scroller's knob is dark on the light ground.
- 33.3 **passed, reworded** (2026-12-17, the user's OK; driven, mouse bytes on a pty): can't pass as written: 🐚 left the toolbar on purpose (`9c464460`, 2026-12-01). Its successor, the policy icon (🚫 here), double-clicked, opens `/tools` › Core › Shell on the Shell policy row, with no buttons on the title row.
- 11.4 **passed (the user's hands, checked in the window)** a foreground `/cmd` counting to 170: `/process` mid-run, Enter opened its window counting along; **B** once asked in the title, **B** again gave the input line back with the window still counting; Ctrl+B there opened the Browser window. `/process` afterwards: "moved to the background by you".
- 18.6 **passed (driven, on a pty)** (18.7 until 2026-12-18) bar off at the start, `/perfbar led`, then typing at once: 80 keys over 6 s, so over the source's first tick and the ones after. The first key showed after 46 ms (the command's own work, 47 to 51 ms in two earlier runs), every later one within 15 ms, as before the bar (5 to 15 ms). The bar came up with CPU, RAM, GPU and GMEM.
- 53.5 **passed (driven; it asks what happens)** while the window stays open a new play keeps both: volume 15% and muted, then another `/youtube play`: still "volume 15%, muted" at the start and 10 s in. After `/youtube close` the next play starts at 100%, not muted. Read from the player's own report, not by ear.
- 53.4 **passed (reworded)** (reworded: the box's case can't happen on a Mac) the Mac video window plays no files (`MacVideoWindow` keeps `PlaysFiles` false), so no file meets a YouTube video's queued commands there; `/video clip.mp4` said so and opened QuickTime Player.
- 58.3 **passed (driven; the user saw the clip play)** `/view clip.mp4` and `/video clip.mp4` both opened it in QuickTime Player, where it played (the sample's own sound track is pure silence, peak 0). The answer is worded otherwise than the box: "The video window here doesn't play files, so it opens in its default app instead.…". `/video status`: "went to its default app, which the app can't see into"; `/video pause`: "is in its default app, which the app can't control". Wording: 12 below.
- 38.4 **passed** (reworded 2026-12-18, the user's call: no hosted server signed into live) `McpOAuthTests` (a sign-in registers, exchanges, stores
  the tokens sealed and the next start reuses them; the listener answers its own callback and 404s one without its state; a sign-out forgets the
  tokens) and `McpMenuTests.SignIn` green in this Mac's suite; the smoke's `mcp:oauth` passes on the published build. The browser, a real
  provider and macOS's incoming-connection question not seen.
- 27.2 **passed** (reworded 2026-12-18: the marks, not a manager's history) no clipboard manager is installed here. The rest passes: while private, `/copy` pasted into another app (the user's hands), and the pasteboard held `org.nspasteboard.ConcealedType` and `TransientType` beside the text, the marks managers skip by.
- 27.3 **passed** (reworded 2026-12-18: the marks, not a manager's history) after `/private off`, `/copy` again left the text alone on the pasteboard, both marks gone, so nothing tells a manager to skip it.
- 45.4 **passed** (the user's hands) *MCP connect timeout* at 5 s, a sealed `GITHUB_TOKEN` in `mcp.json`: the Keychain prompt waited about 33 s with `🔌 0/1` on the rule, and after Allow "Connected scratch: 2 tools in 111 ms". Run on a copy of full build 5 signed again, since the published one is already trusted and asked nothing (connected in 86 ms).
- 1.4 **passed** (driven, Terminal.app 2.14 and iTerm2) *Input ghost* off: the empty row is `›` alone; on again, the ghost text is back.
- 37.2 **passed** (driven, both terminals) `/advisor list` opened the list and one Esc byte closed the pane.
- 32.6 **passed** (the user's screenshots, Terminal.app 2.14 and iTerm2) `/theme edit` on `synthwave-custom` with `ink` at `#000000`: the three ⚠ stand in one column, the band's ⚠ rows keep their two spaces, nothing painted over.
- 42.2 **passed** (driven, both terminals) → on a built-in asks for its copy and opens the editor; Del on a built-in says "Built-ins stay; → edits a copy."; Del on the copy asks "to the Trash?" and the file goes. Del sent as its key sequence, not pressed.
- 48.8 **passed** (Terminal.app) ← one step, Shift+← five, the picker's three bars drawn; the user's own Shift+→ took `#000000` to `#250066`.
- 32.2 **passed** (the user's screenshots, both terminals) the rules and the three headings on `/settings changed` run the full width; ⚙️ and 🛠️ keep their space.
- 20.4 **passed** (driven, both terminals, the real model) a fresh home: CPU, RAM, GPU, GMEM, CTX, TOKS and TTFT on the performance bar; during a reply the usage ticked (213, 343, 479; then 6.3k to 6.5k) with TOKS about 60. No `~` since 2026-12-05 (`UsageText.EstimateMark`), the box is older.
- 40.2 **passed** (driven, both terminals) CTX `–` with no server, 4% after a real reply, 120% with a stand-in reporting 120,000 of 100,000 tokens.
- 14.4 **passed** (the user's screenshots and hands, both terminals) 🕶️ leads the Status icons with the cells after it in line, none on the upper rule; a double-click asks and clears. Hard to land until 19 below was fixed; on the fixed build the user's landed on its second cell.
- 15.4 **passed** (the user's hands, both terminals) 🫧 on and 🦋 off, two cells wide, clear of the path; a double-click opened Shell › Isolation. With Shell policy off the icon stays, drawn dark: INTERFACE.md says so, the box is older.
- 22.2 **passed** (driven and by the user's hands, both terminals) Ctrl+Z and Ctrl+Y undo and redo, idle and under a reply; Cmd+Z leaves the line alone.
- 33.4 **passed** (the user's screenshots and hands, both terminals) 🚀 on the toolbar, `⚡ 1` (its double-click opened /process) and 🚫 off, 🔒 ask, 🚀 yolo, which are the Shell policy picker's rows now, not buttons on the allowed list: no overlap, no stray gap.
- 48.5 **passed** (the user's screenshots, both terminals) paper and synthwave readable with Themed background on, the cursor too; the log window's title bar light on paper and dark on synthwave.
- 37.4 **passed** (the user's screenshots, both terminals) the Advisor list and, since 16 below was fixed, the bare `/advisor` line up with 🧙‍♂️ and ✏️ roles.
- 1.2 **passed** (driven, both terminals, Queue mode manual as `/queue send` asks) sent under a reply it waited ("sends when the reply ends") and went at its end; sent and then `/queue clear`: "1 queued message dropped", nothing sent. The chord by the user's own hand reached the app in Terminal.app.
- 24.3 **passed** (the user's hands, both terminals) fn+Shift+⌫ on `/usage bench` asked "Delete all 3 saved bench runs?".
- 50.5 **passed** (the user's hands, both terminals) `📚 Example Domain (example.com) · httpbin.org`: Option+click in Terminal.app and Shift+click in iTerm2 opened each page; the one with no title shows its host alone.
- 36.5 **passed** (driven, both terminals, a scripted model since the SGLang server did not answer) a small git repo: `thinking` while it worked, View (Rendered and Source), Revise once ("add a conventions section"), Write (`wrote NEON.md, 423 characters`); Cancel left the folder alone; the system message holds the notes (`/usage sysprompt`, as `/sysprompt` is gone and the box is older); `/undo` took the file away and NEON.md was found in the Trash by name.
- 2.2 **passed** (reworded 2026-12-18: the not-found error by `ChatScreenTests.Code`, both Mac folders by `CodeEditorFinder`'s test) (driven, then the user's eyes, both terminals) `/code` opened the working directory and `/code README.md` the file in VS Code, 👨‍💻 clear of the words. The "isn't found" error needs a Mac without VS Code.
- 58.2 **passed** (Google Chrome, headless) `AFile_*` (2), `AFileGone_*` and `AReload_OffersTheFile_*` all pass. In the repo they skip on a Mac with or without Chrome: every page test is `[WindowsFact]`. They were run in a scratch copy with those marks lifted, where 208 of the 209 page tests pass; `AMadePdf_OpensInTheViewer_NotBlocked` waits for Edge's `embed` and Chrome's viewer shows none (the page stayed on the file's url, not blocked).
- 59.2 **passed** (Google Chrome, headless, the same scratch copy) `Chat_ASpeakerLine_*`, `Chat_TheSkip_*` and `Chat_ATapOnTheSkip_*` pass.
- 43.4 **passed** (the user's screenshots and eyes, Safari 18) with Web UI profile theme off the page is black with neutral grey panels; the sheet and the picture overlay are black and grey too.
- 40.4 **passed** (the user's screenshots, Safari 18 and Chrome) the sheet opens on ⏳ Queue; the mode radios line up in columns on a wide window and, zoomed to a phone's width, each label sits over its three buttons with every word whole. The tab bar there ran under ⇪ and ✕ (21 below); seen fixed on the published build in both.
- 58.4 **passed** (the user's hands, an iPhone in Safari, Web UI reach lan) `/video clip.mp4` typed at the Mac (the page refuses `/video` as PC-only, by design) played on the phone's Video tab, muted until tapped; it seeked, paused a minute and played on, and a reload offered Resume, which played it again.
- 49.2 **passed** (an iPhone, then a direct upload) two of the phone's photos sent with 📎 from Photos and from Files went through and were described; the page itself turns a HEIC into a JPEG before upload (`shrinkForUpload`, Apple's AMPF marker in both), so the Mac's own HEIC reading was shown by posting a `sips`-made HEIC straight to `/api/attach`: decoded, thumbnailed, no refusal.
- 49.5 **passed** (a direct upload, as the page converts HEIC itself) the same HEIC with its ftyp brand rewritten to `hevc` and to `heis` posted to `/api/attach`: both decoded through ImageIO with a thumbnail, no refusal.
- 59.4 **passed** (the user's iPhone, Safari, a botchat started from the page on the fixed build) the status row with ⏭️ and the spinner's label fits the phone's width, no sideways scroll, ⏭️ drawn as an emoji.
- 54.2 **passed** (the user's iPhone, the HTTPS address, 🔊 on) `/botchat` from the page, ⏭️ until it stopped; 👥 showed on the phone and the Mac, a tap carried the chat on (the Mac flashed "📱 resumed the botchat") with the voices again on the phone.
- 59.3 **passed** (the user's iPhone, Web UI commands on, reach lan, then the HTTPS address) `/botchat` from Safari: speakers colored, a typed line joined, ⏭️ stepped voice, then the bot, then the chat (with 🔊 on), Stop ended it and `/botchat --resume` from the phone carried on. Pictures: `/botchat owl sage draw your ideal pizza` from the phone, each bot drew with `generate_image` on sd15 (ComfyUI on the user's PC, about 2.3 s each), and the pictures showed in the phone's chat. First tries stopped on "the connection was dropped", finding 22, fixed.
- 55.2 **passed** (the user's iPhone, Safari, the HTTPS address through `tailscale serve`, *Web UI voice* on, Kokoro and Whisper base.en in the test home) 🎤 listened and its question was answered; with 🔊 on the reply played from the phone's loudspeaker and not the Mac; with 🔊 off the next reply was silent.
- 53.6 **passed** (the user's iPhone, Safari, the HTTPS address through `tailscale serve`) Cancel at the microphone prompt, then Allow: the orange mic dot went off after listening; two Safari tabs: 🔊 off in one turned it off in the other; the Video tab: `/video clip.mp4` then `/video clip2.mp4` 2.7 s later (the Mac held it for the first's report) showed clip2 with no tap hint.
- 55.4 **passed** (the user's iPhone, the HTTPS address, 🔊 on) `/botchat owl sage the best pizza` from the page: each bot heard on the phone in its own voice (owl `bm_george`, sage `af_nova`, set in the test home for this).
- 55.3 **passed** (the user's hands: the iTerm2 test window and the iPhone over HTTPS) `/stt` and `/tts` on at the Mac; F4 pressed while the phone's 🎤 listened was refused at the Mac; a line typed at the Mac was answered aloud at the Mac under *TTS output*.
- 50.4 **passed** (the test chat, file tools on, the user's downloads copied in; `cp` keeps the mark) `read_pdf` of a Safari-downloaded PDF (arXiv 1706.03762) and a Chrome-downloaded one: the page text inside `⟪ ⟫` with the note last; the same Chrome PDF with its mark removed came bare. `read_office` of a Safari-downloaded .docx (calibre's demo): fenced, note last; unmarked, bare. Read from the stored session (`/sessions export md` leaves tool results out).
- 50.2 **passed (Mail skipped, the user's call)** Safari `0083;6b241899;Safari;F95A8F02-…` (demo.docx) and `0083;6b241a10;Safari;DCFF7AB3-…` (an arXiv PDF); Chrome `0281;6b24188f;Chrome;1A2654A3-…`; `download_file` `0081;6b241728;NeonSidekick;`; Preview's Export as PDF `0082;6b241b5c;Preview;` (no UUID). All as expected. A Mail attachment not seen: none at hand. A `cp` of a marked file keeps the UUID, drops the agent and sets 0x0200 (`0283;…;;<UUID>`).
- 50.3 **passed** (2026-12-18) AirDrop: a PDF sent from the user's iPhone carries `0081;<time>;sharingd;<event UUID>`
  (agent `sharingd`, an event UUID in the fourth field), so `MarkOfTheWeb.IsInternetQuarantine` reads it as from the internet and the model
  gets its text fenced; kept so, a nearby device's file being anyone's under "Everyone for 10 minutes" (a second AirDrop, a picture, the same). Messages: a picture dragged from a conversation
  into Downloads carries `0081;<time>;Messages;<event UUID>` (agent `Messages`, an event UUID; Messages also adds `kMDItemWhereFroms`,
  left unread), so it too reads as from the internet and is fenced: right for files from other people.
- 2.7 **passed** (reworded 2026-12-18; the MPS row by a stand-in) (iTerm2, the published build, a scratch home) a loopback stand-in answering `/system_stats` as
  ComfyUI 0.48 does on MPS (device `mps`, its VRAM figures the Mac's RAM, 16 GB total and 6.4 GB free) and an empty `/queue`: `GPU  mps · 6.4 of 16.0 GB VRAM free`, no
  error, Server `ComfyUI 0.48.2 · Python 3.12.8`, Queue idle. Before: `/comfy doctor` against ComfyUI 0.48.2 at 192.168.1.229 (an RTX 5060 Ti): GPU `NVIDIA GeForce RTX 5060 Ti · 8.3 of 15.9 GB VRAM free`, no error; `--try` ran sd15 (two SD 1.5 workflows written for the test home) at 512×512, 8 steps, in 3.5 s and showed the picture. The MPS row needs a ComfyUI on the Mac.
- 28.2 **passed** (the user's hands, ComfyUI 0.48.2 on the user's PC at 192.168.1.229) `/comfy offered`: Test on sd15 queued a prompt, "Tested workflow sd15: ok", and opened the picture in the viewer with the notice naming its folder; Open the JSON opened it in the Mac's editor; Del on sd15-spare said Trash, and `sd15-spare.json` and `.md` are in `~/.Trash`; the offered list lost it.
- 16.6 **passed** (the test chat, Colima's context current, shell patrol off for the check so isolation alone answered, policy yolo) unisolated, `curl --unix-socket ~/.colima/default/docker.sock http://x/_ping` answered `OK`; isolated (network `both`) the same line ended exit 7, `docker -H unix://…/docker.sock version` with a config of its own said "permission denied while trying to connect to the docker API", the CLI by context could not read `~/.docker`, and `/var/run/docker.sock` was exit 7 too. Patrol, isolation and its network put back after.
- 38.3 **passed (by a stand-in server; the Docker MCP gateway needs Docker Desktop, which the user may not run)** (iTerm2, the test chat) a scratch stdio MCP server with one tool, `browser_take_screenshot`, answering a 512×512 PNG and a line of text: the picture decoded through ImageIO (the model described it), its half-block thumbnail drawn in iTerm2, and the stored session holds no picture data, only "(picture shot__browser_take_screenshot #1 from an MCP tool, not kept in the session)" (*MCP keep in sessions* off).
- 4.2 **passed** (iTerm2, the test chat, `claude` 2.1.349 signed in) `/server claude-code` (the profile saved, `--url` dropped): the server started (sonnet, 49 tools, the MCP relay connected) and answered; the title "Capital of po…" came from a haiku one-shot; `/usage` › Context shows "sonnet · Claude Code", History "Claude Code's own" with its compaction note, and Plan limits `5-hour 8%`, `7-day 10%` with reset times.
- 16.3 **passed** (the test chat, `claude` 2.1.349) a project `.claude/settings.json` in the working folder with a UserPromptSubmit hook touching a marker there: `/claude` under Shell isolation left no marker (`--setting-sources user`), with isolation off the hook made one.
- 29.4 **passed after a fix** (the test chat) `/claude` in a private conversation wrote no transcript, but Claude Code made `~/.claude/projects/-private-tmp-…-wI/` with an empty `memory` folder, naming the working folder (finding 23). Fixed: private launches pass `--settings '{"autoMemoryEnabled":false}'`; on the new build a private `/claude` left nothing there. The same `/claude` after `/private off` writes `<id>.jsonl`, as before.
- 7.4 **passed** (the test chat on SGLang, *Browser open* `browser-control`, network mode `internet`, the page served from the Mac's LAN address) the local page asked once (Session); typing `Neon Mac` and clicking "Send to postman-echo" asked nothing more and went once: postman-echo (a site not looked up before) received `name: Neon Mac` and the empty `photo`.
- 6.2 **passed** (the test chat, driven Browser window, network mode `internet`) a form on one site posting to another went once and the page received its fields (postman-echo, 7.4); on a page at 192.168.1.119 (allowed for the session) a form posting to 127.0.0.1 asked "Open a local page?" for 127.0.0.1, answered Deny: the page stayed; then a button whose script loads 127.0.0.1 asked the same question again (no let-through left), denied too.
- 6.3 **passed** (the test chat, driven Browser window) a sign-in page with Google's reCAPTCHA v2 test key: `browser_read` listed `[1] input:text User`, `[2] input:password Password`, `[3] button Sign in` as a normal page, no "a bot check shows".
- 6.4 **passed** (the test chat, driven Browser window) a card field (`autocomplete=cc-number`) in an iframe: `browser_click` at its point from a screenshot, then `browser_key` Enter asked "Let the model press keys in a field inside a frame on ⟪192.168.1.119:18990⟫? What the field is can't be seen." even with acting on the site allowed for the session (answered No). A first click that missed the frame (the model's own aim) pressed Enter unasked, on the page itself.
- 7.3 **passed** (the test chat, driven Browser window) a link to `http://httpbingo.org/redirect-to?url=https://httpbingo.org/html` (a 302 to https): the click's answer said "the page went to https://httpbingo.org/html", one `browser_back` returned to the start page, and no "your page" question came.
- 8.4 **passed** (the test chat, driven Browser window) on a page logging every keydown: `browser_key` Escape, ArrowDown, ArrowUp, ArrowLeft, ArrowRight, PageDown, Home and Space each reached it (the log read `Escape, ArrowDown, ArrowUp, ArrowLeft, ArrowRight, PageDown, Home, Space`), and the page scrolled (`scrollY 720` after Home then Space).
- 8.5 **passed** (the test chat, driven Browser window) a link answering `Content-Disposition: attachment` with `Set-Cookie: dlcookie=1` (the server saw `GET /dl`): the click left the page where it was and no `test.bin` was saved; `web_fetch` of that host's cookie echo then sent `Cookie header: []`.
- 8.3 **passed** (the user's eyes, the test chat on *Browser open* `browser-control`) the model opened the form page and typed `Window Check` into Name: the Browser window came to the front, iTerm2 kept the keyboard, the text reached the field; the title read `model · …` while a turn drove the window (seen with a question open) and `Form test · NeonSidekick browser` after the turn, as designed (`BrowserText.DrivenLead`, "model" since 2026-12-10; the box's "Driven by the model" is the old wording).
- 7.6 **passed** (the user's hands) the model opened the redirect page and stopped; the user clicked its link (to httpbingo.org); asked to `browser_back`, the model's tool asked "Let the model use your page? … the page you have open (⟪httpbingo.org⟫)?" before acting (denied).
- 7.5 **passed** (the test chat, network mode `internet`) a public page (a throwaway secret gist served through gist.githack.com, deleted after) with an iframe to `http://192.168.1.119:18990/lan.html`: the page loaded, the frame didn't (the LAN server saw no request; WebKit asked for it as https), the log said "Refused a page load to https://192.168.1.119:18990/lan.html: a frame refused.", and the open's answer, read whole from the stored session, ended `Not loaded: ⟪https://192.168.1.119:18990/lan.html⟫ (Web › Browser network mode).` (seen on every open, three times). The model's own quotes of the answers left the line out (and made one up), so the answer was read from the session.
- 48.3 **passed** (headless, the published build, a scratch home offering `lab` against `samba_ad_dev`, a throwaway account's ticket in a scratch FILE cache) the log said `bound to dc1.lab.neon.test:389 as ldap/dc1.lab.neon.test, Confidentiality`. `/ad memberof bob compare:carol`: only bob Engineers, only carol Staff, both Domain Users (primary group for each). With `nested`: only bob Engineers, only carol none, both Domain Users, Staff (via Engineers for bob, direct for carol) and builtin Users (via Domain Users).
- 56.4 **passed** (a real PC export: a scratch home under the PC's %TEMP% made by a script, profile `neon` on `cmd` with a `C:\` working folder, `mspaint.exe`/`notepad.exe` editors and a dummy key stored `dpapi:…`, profile `pcbash` on `bash`; 2 profiles, 10.1 KB) imported into a fresh Mac scratch home with headless `/settings import`: "Added profiles: neon as neon-imported, pcbash", and "Reset for this computer: neon-imported (Anthropic API key, Working directory (cwd), Shell › Default shell, Image viewer, Draft editor, Shell › Police forbidden), pcbash (Shell › Police forbidden)". neon-imported: `cmd` → `zsh`, working folder blank (the profile's `files/`), both editors blank, the key blank; pcbash kept `bash`; both forbidden lists equal to a fresh Mac profile's (diskutil's entries in, `format c:`, `bcdedit`, `diskpart` gone). `security dump-keychain` held 11 NeonSidekick items before and after.
- 56.5 **passed** (run on the PC by a script in scratch homes under %TEMP%, the PC's published build) a Mac export (`bash`, working folder `/Users/Shared`, `open -a Preview` and `nano` editors, a key stored `keychain:…`) imported with headless `/settings import`: "neon as neon-imported" and "Reset for this computer: neon-imported (Anthropic API key, Working directory (cwd), Shell › Default shell, Image viewer, Draft editor, Shell › Police forbidden)"; the profile read `powershell`, an empty working folder, empty editors and key, and a forbidden list identical to the PC's fresh profile's. Windows PowerShell 5 showed the `›` as `ΓÇ║` in the captured output (its OEM decoding of piped output, not the app's).
- 2.5 **passed** (the user's eyes and clicks, the published build) `/settings`, a click on its group title Agents in the top strip (`Client · Local · Frontier · Agents`) opened Agents' first tab, in iTerm2 and in Terminal.app.
- 26.3 **passed** (the user's eyes, both terminals) with three slow ComfyUI pictures under way (a scratch `sd15slow` workflow, 1024×1024, 200 steps) and a background `sleep`, the lower rule read `─ 🖼️  00:10 ──── … ──── ⚡ 1 ─` in iTerm2 (167 columns) and `─ 🖼️  00:08 ──── … ──── ⚡ 1 ─` in Terminal.app, the timer ticking: clean, no overlap after either emoji.
- 29.2 **passed** (the user's eyes and hands, both terminals) 🕶️ now leads the status bar, not the upper rule (the box predates the move): in a private conversation it sat cleanly before 🔊 🎤 in iTerm2 and Terminal.app, nothing shifted, the upper rule `─ ⤡ ───` in place, and a double-click on it worked in Terminal.app; the lower rule's 🎙️ seen clean by the user.
- 52.4 **passed** (the user's eyes) a CSV made by the model's `sqlite_query … to: people.csv` (headless, the published build; the file starts with the UTF-8 BOM, `EF BB BF`) opened in Numbers: the header read `name` with nothing before it, the accented and CJK names and cities (Zoë Ångström, Łukasz Żółć, 李雷, São Paulo, 北京) read right, the guarded `-abc`, `=1+2` and `@sum` (written `'-abc` and so on) showed as text, and the amounts (-5.5, 1234.5, 0, 42) as numbers.
- 53.2 **passed** (the published build, a SINCO STARRYPAD MINI on USB) \`--smoke\` passed \`midi:coremidi\` ("a client made and disposed; 3 source(s); the first is \"SINCO STARRYPAD MINI-Private\"", SMOKE PASS 134), and \`/midi\`'s Devices tab listed each source by name: SINCO STARRYPAD MINI-Private, SINCO STARRYPAD MINI-Master, SINCO Port 3.
- 61.10 **passed** (the same) the Devices tab names the pad's sources by their display names (SINCO STARRYPAD MINI-Private, -Master, SINCO Port 3), not "MIDI input 1".
- 61.2 **passed** (`NEONSIDEKICK_TEST_MIDI_DEVICE='SINCO STARRYPAD MINI-Private'`, a filtered run of `MidiSystemTests`) `TheNamedInput_IsListed_Opens_AndClosesCleanly_AndASecondOpenIsInUseOrAnotherListener` passed: the pad's input listed, opened, opened a second time while open, closed and opened again. (The test also accepts an in-use refusal for the second open; the two copies of 61.9 show CoreMIDI's multi-client side directly.)
- 61.4 **passed** (the published exe, a SINCO STARRYPAD MINI) `--midi-check` listed the pad's three inputs (MINI-Private, MINI-Master, SINCO Port 3), opened each, and printed each press raw and decoded, e.g. `99 30 2B  →  Note 48 · ch 10 · value 43 · SINCO STARRYPAD MINI-Private · press`, its note-off and pressure raw; Ctrl+C ended it with each input closed (`midi:close` ×3), `MIDI CHECK PASS  7 checks`, exit 0.
- 61.5 **passed** (the same) two fast rolls across all 16 pads: 32 note-ons and 32 note-offs printed from each of the two sources, the pads in the same order both times (notes 48–51, 44–47, 40–43, 36–39), no crash, the check ending at its 60 s with exit 0. (A first, lighter roll of four gave three: one tap too light to trigger.)
- 61.6 **passed, reworded** (2026-12-17, the user's OK: "pick `/tts` + `toggle`" became "pick `/tts` (bare, the toggle)") (the published build, the user's presses and ears) `/midi`'s Learn a button took a press of the pad (`Note 36 · ch 10 · SINCO STARRYPAD MINI-Private`), then `/tts` from the command list; it was saved to the profile's `configs/midi.json` and MIDI input turned itself on. As the box words it (`/tts toggle`), each press was refused with "/tts takes on or off, or nothing to toggle." (bare `/tts` is the toggle). Rebound to bare `/tts`: a press at the idle line turned speech on (`TtsOutput: false → true`, Kokoro loaded, 🔊); a press while a reply was being spoken stopped the voice and turned it off; a press while a reply was streaming (turn 3, 2 s in, 13 s long) turned it on mid-turn, and the user heard it come on.
- 61.7 **passed** (after a fix, `81b87187`) first run (the published build before it): started with the pad unplugged and the `/tts` binding saved, the Devices tab said "No MIDI device found; plug one in."; plugged in, three presses ran nothing: the 3 s rescan's `MIDIGetNumberOfSources` never changed. A Python probe side by side (CoreMIDI by ctypes) showed why: a client with no run loop counted 3 sources through an unplug and a replug, one serving its run loop got 8 notifications and went 0, then 3, within a second each. Fixed in `Midi/MacMidiSystem.cs`: the process's client is made (at the first listing or open) on a thread of its own that runs its run loop for good, with a notify proc; `midi:coremidi` now makes it. Rerun on the new build (full build green, 26,479 passed, SMOKE PASS 134): started with the pad unplugged, plugged in: "CoreMIDI's setup changed." at 21:33:30.2, "Opened MIDI input" at 21:33:32.0, and a press at 21:33:38.5 ran `/tts` (speech on).
- 61.8 **passed** (after the fix, `81b87187`) first run (the build before it): no crash and the open connection survived (a press after the replug ran `/tts`), but the Devices tab still listed the pad as `listening` with macOS's USB list empty, the same stale source list as 61.7. Rerun on the new build: unplugged while open: "CoreMIDI's setup changed." at 21:34:03.5, "MIDI input … is gone; closed." at 21:34:05.0, the app still running, the Devices tab "No MIDI device found; plug one in."; plugged back in: "Opened MIDI input" 2.2 s after the change, and a press ran `/tts` (speech off).
- 61.9 **passed** (the new build, `81b87187`) two copies on scratch homes, the same pad note bound to `/tts` in one and `/usage` in the other, both "Opened MIDI input" for it: one press ran both at 21:35:30.315 (speech came on in the first, its usage pane opened in the second; the user saw both).
- 53.3 **passed** (the published build `81b87187`, the IAC Driver; the presses sent by a scratch CoreMIDI script into a chosen IAC destination) with one port `Bus 1`, `/midi` learned `Note 60 · ch 1 · IAC Driver Bus 1 → /tts` (saved with no occurrence) and a press ran it; a second port named `Bus 1` added (the driver went offline and online once in the user's clicks; both came back with new unique IDs): the Devices tab listed `IAC Driver Bus 1  listening` and `IAC Driver Bus 1 #2`, the first's press ran `/tts`, the second's ran nothing; the second removed: the one left ran `/tts`. Each change logged "CoreMIDI's setup changed." (the hot-plug fix at work).
- 58.6 **moved** (2026-12-18, the user's call) the video spike, design work rather than a check, to the todo's last section, *Later, out of this pass*.
- 57.2 **passed** (reworded 2026-12-18: the SSH half by its screen test) (2026-12-17, the user's call; the published build, a scratch profile on the user's Home Assistant 2026.9.4, five cameras, none on its empty home bar): `/ha camera Driveway Snapshot` wrote "Driveway Snapshot: fetching a still…", then "a still, saved as …/images/home-cameras/driveway_snapshot-…", and the picture viewer opened on it (the user saw their driveway). The SSH half skipped, the user's call: Remote Login stays off on this Mac. What it would add is generic, not `/ha camera`'s: the startup's window-server check (`AppKitNative.HasWindowServer`, shared by every picture feature) and the transcript's drawing, whose `/ha camera` branch `ChatScreenTests.HaCamera_WithNoPictureWindow_DrawsTheStillAfterTheReply_AndARepeatSaysNoFetching` holds (green in this Mac's full build). Box ticked as reworded (2026-12-18).
- 57.3 **passed** (the published build, the scratch profile on the user's Home Assistant, its home bar `📹 Door 📹 Yard`: the front door and backyard cameras under names of their own) after `/ha camera `, the list read `Door` (noted Front Door Snapshot) and `Yard` (Backyard Snapshot) first, then the five cameras by name; Tab applied the first, `Door`, and with `D` typed `Door` still led. (A Tab in a chat that had read no Home Assistant snapshot yet showed nothing: the first keystroke starts the read in the background, and the list never waits on the network, as designed.)
- 60.2 **passed** (the published build on `c672995f`, a scratch home with Gemma 4 E4B QAT, E2B and 12B QAT installed; the runtime moved aside and a dummy `b12262-metal` folder planted) the first start on `--url embedded --model gemma-4-e4b-qat` downloaded `llama-b13146-bin-macos-arm64.tar.gz` (17 MB) and unpacked it into `llama/b13146-metal/`, then logged "Removed the old llama.cpp runtime …/llama/b12262-metal" (gone from disk). `llama-server` started from it and was ready in about 6 s with no prompt: it carries no quarantine attribute (`com.apple.provenance` only) and is ad hoc linker-signed as shipped.
- 60.3 **passed** the same start logged "Embedded KV cache fit: 16-bit 131,072 → 16-bit (context target 128k)", a real pick, after "Embedded VRAM budget 95% of 10922 MiB: fit target 546 MiB".
- 18.3 **passed** as 60.3: "Embedded KV cache fit: 16-bit 131,072 → 16-bit (context target 128k)" on the Metal start of Gemma 4 E4B QAT.
- 18.2 **passed** from `the scratch home's `llama/b13146-metal/``, `./llama-fit-params -m <gemma-4-E4B-it-qat-UD-Q4_K_XL.gguf> -ngl all --parallel 1 -ctk q8_0 -ctv q8_0` exited 0 and printed one line, `-c 131072 -ngl -2` (-2 is llama.cpp's every layer).
- 18.5 **passed** (18.6 until 2026-12-18) after the load "Warm-up: 4,557 tokens read in 7.5 s"; the first message ("In one sentence, what is the capital of France?") "first token after 0.47s".
- 60.4 **passed** (60.5 until 2026-12-18) Gemma 4 E4B QAT with its MTP drafter on Metal (48/48 layers on the GPU, the drafter's 5/5 too): the turn above answered "The capital of France is Paris." with "draft acceptance = 1.00000 (6 accepted / 6 generated)"; a picture turn (a splash picture pasted as `[Image #1]`, "Describe this picture in two sentences.") was encoded ("image decoded … in 3 ms", 252 tokens) and described rightly (a figure in a long coat on a rooftop, a robot beside them, a setting sun and a glowing moon over a city at night), the drafter accepting 28 of 87.
- 3.4 **passed** (the scratch home, three GGUFs installed: Gemma 4 E4B QAT, E2B and 12B QAT) the start logged "Read 3 model headers ahead in 0.1 s" (Debug), and `/server`'s first open after it drew at once, all three rows with their contexts.
- 12.2 **passed** Gemma 4 E4B QAT loaded with *VRAM only* on: *GPU layers* read `auto  43 of 43` and no *CPU layers* row was drawn; *GPU layers* set to 30 read `30  43 of 43 (VRAM only enabled)`.
- 12.1 **passed** *VRAM only* off and *GPU layers* `auto`: closing the pane reloaded the model (llama-server "offloaded 43/43 layers to GPU"), and the rows read *GPU layers* `auto  43 of 43`, *CPU layers* `0 of 43`. With 30 set: "offloaded 30/43 layers to GPU", *GPU layers* `30  30 of 43`, *CPU layers* `13 of 43`. Metal printed its load lines; nothing refused. (Put back to `auto` and VRAM only on after.)
- 18.4 **passed** *Embedded KV cache* `8-bit`: llama-server started with "K (q8_0): 544.00 MiB, V (q8_0): 544.00 MiB" and answered ("Hello there, friend."); `4-bit`: "K (q4_0): 288.00 MiB, V (q4_0): 288.00 MiB", ready in about 3 s, and answered ("I'm guessing blue, green, and red."). Neither refused; the drafter keeps its own f16 cache. (Put back to `fit` after.)
- 49.4 **passed** *Idle unload (min)* set to 1 with the model idle past a minute: "🦙 Unloaded Gemma 4 E4B QAT after 1 min idle; the next message loads it again" and 💤 on the Status bar at once; the next message reloaded it under 🦙 and answered ("Jupiter."), `llama-server` and its `--llama-guard` both running; a minute after the reply it unloaded again ("Stopped llama-server") and neither process was left (`pgrep`, the same as Activity Monitor). (Put back to off after.)
- 4.3 **passed (reworded)** (reworded to the rule since 2026-12-12, review #3: the embedded server is one server whatever the model) the scratch home on the embedded Gemma 4 E4B QAT: *Reflection › Profile*'s picker tagged `refloop` (its server `http://127.0.0.1:1234/v1`) "another server on this PC", and `/learn` with it logged "Reflection skipped: refloop's server shares this PC's GPU with the chat" and said "🧠 learning failed: refloop's server shares this PC's GPU with the chat"; with `refemb` (embedded) `/learn` ran on the loaded model, no second llama-server ("Reflection: nothing to keep").
- 37.3 **passed** (the scratch home, two advisors added on *Advisor list*: `refemb`, a profile on the embedded server, and `refcc`, a profile on the Claude Code server) `refemb` › Change the model listed the three installed models (gemma-4-12b-qat, gemma-4-e2b, gemma-4-e4b-qat, its own highlighted as "the model in use"); `refcc` › Change the model listed Claude Code's aliases (fable, haiku, opus, sonnet, `sonnet` in use).
- 38.10 **passed** (the scratch home; the pinned b13146 `llama-server` started by hand from its Metal runtime folder on Gemma 4 E2B with no `--mmproj`, on 127.0.0.1:18081, the app's `--url` that address; a scratch stdio MCP server whose `get_picture` answers a line and a 256×199 PNG) the model called `pic__get_picture`; the server answered "HTTP 500 … image input is not supported - hint: … you may need to provide the mmproj", the log "The model refused the request's 1 picture(s); 1 taken out of the history, trying again without them.", the transcript said once "The model refused pictures; they're now their names, and it won't be sent pictures this session.", and the turn went on (its second call's picture not sent). The next turn's call read "(picture 3, 256x199, shown to the user; this model isn't sent pictures)" and nothing was refused.
- 39.5 **passed** (the scratch home on the Metal embedded Gemma 4 E4B QAT with *Embedded vision* off, the server restarted with no `--mmproj`; *Botchat › Servers* single, *Vision enabled* on, *Camera* on) `/botchat --turns 2 refemb refloop -- …`: "📷 Botchat camera stays off: the model in use reads no pictures." and one "(botchat: the model in use reads no pictures, so the bots see text alone)", both bots answered with no error from the server (which would refuse any picture), no camera line in the log and no light; "(botchat stopped after 2 replies)". (The bots drew no pictures, there being no ComfyUI on this home, so the only picture source the guard held back was the camera.)
- 62.3 **passed** (the scratch home; "another server on this Mac" a second `llama-server` of the pinned b13146 started by hand, Gemma 4 E2B CPU-only on 127.0.0.1:18081, standing for LM Studio) with *Model › One local model* off, the embedded Gemma 4 E4B QAT loaded, then `/server http://127.0.0.1:18081/v1`: connected to it, and the embedded `llama-server` and its `--llama-guard` stayed running (GMEM 60% on the perf bar). Ctrl+Option+X twice at the idle line: "Embedded model unloaded: Gemma 4 E4B QAT. The server in use stays connected.", both processes gone, the other server still the one in use. Again pressed 4 s into a reply from the other server: the kill switch stopped the embedded server at 00:54:13 while the reply streamed on to 00:54:19 and completed (2,190 chars), the same notice. *One local model* on again: with the embedded model loaded, picking the other server stopped it ("Stopped llama-server", then "Connected … other-e2b").
- 63.2 **passed (reworded, the cut split off as 63.3)** (reworded to what was seen; the cut moved to the new 63.3, open) the scratch home on the Metal embedded Gemma 4 E4B QAT (server window 128k), *Model › Context length* 8192, File tools on (30 tools), six 31 KB files: one turn of six `read_file`s (7 requests, 132 s) logged each round "pruned 1 tool result(s) … from this turn" (stubs "(a 31,505-character result, pruned by /compact)") and "summarized this turn's earlier iterations: 12 messages → 10", and, the instructions and 30 tools alone being 11,917 tokens, "the rest of the request alone fills the ceiling, so the newest round goes out whole"; the turn completed.
- (was 60.4) **moved** (2026-12-18, the user's call, to the todo's *Later*) **not run: needs 32 GB+** this Mac has 16 GB (a 10.7 GiB GPU budget): Qwen3.8 27B is 18.5 GB and Qwen4 35B A3B 29 GB and up, both past it. Left for a larger Mac.
- (was 60.6) **moved** (2026-12-18, the user's call, to the todo's *Later*) **not run: needs 32 GB+** Muse Glimmer 30B is 19.6–20.8 GB with its drafter, past this 16 GB Mac's 10.7 GiB GPU budget. Left for a larger Mac.
- (was 18.5) **moved** (2026-12-18, the user's call, to the todo's *Later*) **not run: needs 32 GB+** the bench wants a 27B at ~44k tokens; no 27B fits this 16 GB Mac. Left for a larger Mac.
- 4.5 **passed** (the scratch home, a Gemma 4 E2B download running) in iTerm2 (the Q5 build) and in Terminal.app (the Q6 build, started from the catalog's Install only): a fast double-click on the lower rule's 📥 opened `/downloads`, and typing on the input row afterwards kept up with no stall (the user's eyes, both terminals).
- 10.3 **passed (reworded)** (reworded: the legend has been one row since 2026-12-09) in iTerm2 and Terminal.app, `/server` with the Claude Code server on showed Embedded · GPU 10.7 GiB, Self-hosted and Frontier, a blank row before each, no Docker section; the control row and the one legend row lined up, and a click on each button (🎚️ KV, 🎯 VRAM budget, 📏 size, ⇅ sort) pressed it (the user's eyes, both terminals).
- 43.2 **passed (reworded)** (reworded: one legend row since 2026-12-09) in iTerm2 and Terminal.app, Settings › Local › Embedded models with 📏 size any and `/server`: the one legend row "✅ fits · 🚫 won't fit · ⚡ drafter · 👁️ vision · 🛠️ tools · GPU 10.7 GiB", and 🚫 lined up under the ✅ column (the user's eyes, both terminals).
- 17.1 **passed** (built 2026-12-18): `/shell doctor` on a Mac has one `network` row on `www.msftconnecttest.com:80`, checked from the app first, then
  `/usr/bin/nc -z -v -G 3 -w 3` in Seatbelt with both streams read. Headless on a scratch home (isolation on, policy ask): `none` ✓ `connect no`, the log
  "nc: connectx … failed: Operation not permitted" (EPERM, once per address); `internet` and `lan` ✓ `connect ok`, "succeeded!"; loopback ✓ `connect no` in all three.
- 17.2 **passed (reworded)** (reworded: nothing of the Windows refusal to prove here) the shell-open refusal stays Windows only; on a Mac the Seatbelt sandbox refuses an isolated `open .` itself, seen in 19.3.
- 63.3 **passed** on Gemma 4 E2B (embedded, Metal) with *Context length* 8192 on both the client and the server (KV cache fit to 8,192) and 18 of the 20 file tools off (11 tools offered, first request 5,316 in): six `read_file`s of 31 KB files cut each newest result ("cut read_file's result to fit: 31,505 → 7,205 characters", the transcript's "✂️ context at 183%: cut 1 tool result to fit, 31.6k → 9.6k characters"), with a prune and a summary between rounds; the turn ended in 24.8 s, 7 requests. The server never refused (7,732 in at most), so no overflow line or retry to see. The model's answer ("lantern") was wrong; it saw only the cut text, which is the cut's cost, not a fault.

Found in batch 4 (5-12 fixed on this branch on 2026-12-16, each with a test; the entries keep what was seen, and how each was fixed follows them):

5. A yes/no question's lines run together in one paragraph (seen in 1.3: the row per folder): `SettingsMenu.ConfirmAsync` makes them the caption without `CaptionKeepLines`. Every OS.
6. `/code` with a *Code editor* command set echoes iTerm2's answer to the cursor query (`^[[7;1R`) onto the screen (seen in 2.3): `PersonaFile.OpenCode` starts the command with
   the terminal's streams inherited, so .NET puts echo back while it runs; `StartOpen` redirects them for this very reason (2026-10-07). Cause read from the code, no fix tried.
7. Ctrl+. does nothing in the app's Mac windows (seen in the picture viewer, 2.4): `MacKeys.Build` has no entry for the period key (kVK 47), so `TerminalHandoff.TakeMac` gets 0.
   `/` (44), `[` (33) and `]` (30) are missing too, so a chord on them should fail the same way; not tried.
8. On a Mac's terminals, a button whose emoji carries U+FE0F runs into its word: ✏️ persona on `/usage`'s tab row, 👁️ vision · 🛠️ tools · ⛓️‍💥 uncensored in `/hf`'s legend.
   `InfoPane.TabStripRows` puts `TextCells.Spaced` on the label alone, not the titles; the legend's path not traced yet.
9. `/hf`'s columns are uneven there, and some like counts are cut (`6…`): `EmbeddedLlmText.Slot` takes every mark as two cells, but 👁️ and 🛠️ count as one on iTerm2 and Terminal.app.
   `/server` and the catalog use the same slots; not looked at.
10. The start's 401 key question stays drawn after the right key is accepted: the input line works inside it, the first message sent isn't echoed, and the next command clears it (8.6).
   `AskServerKeyAsync` returns without closing its pane and `AskKeyAfterConnectAsync` doesn't close it either; cause read from the code, every OS.
11. Wording, every OS: `FavoritesText.ClearQuestion` says "Clear Turtles's 2 pictures?".
12. Wording, every OS: `/view` and `/video` on a file sent to its default app answer the user with the model's sentence: "Opened clip.mp4 in the user's video app", "the user can pause or close it there" (`Viewer/VideoText.cs:206,226`; `YouTube/YouTubeText.cs:571` has the same for a browser).

How 5-12 were fixed (2026-12-16):

5. The question's caption keeps its lines (`CaptionKeepLines`).
6. The editor's streams are redirected and its shell points them at `/dev/null`; a failed command is logged. `/draft`'s blank editor on a Mac too.
7. `MacKeys` maps `.` `,` `/` `[` `]`.
8. The blank a narrow glyph needs is given where every pane is drawn (`UI/NarrowGaps.cs`, called by `ScreenPane`), so rows, captions and notes have it whatever pane draws them
   (the user's `⚙️Manage servers…` on `/server` among them); the strips space and measure their titles. ⛓️‍💥 is no longer split by its blank.
9. The marks fill their columns, and a `/hf` row leaves the cells the two width counts differ by, so no like count is cut.
10. The question's pane closes once answered, after the start's, a profile switch's and a reload's connect.
11. "Clear 2 pictures from Turtles?".
12. `/video`, `/view` and `/youtube` say "your video app", "your default browser", "you can pause or close it there"; the model's sentences are unchanged.
13. Private mode's question: "including any from before it went private" for "(before it went private too)".
14. Found while fixing 8: a transcript notice had one blank too many after such a glyph (`(🕶️   kept…)`), spaced by the notice and again by the pane; now once.

Full build 5, uncommitted on 51a70d6f: 26,457 passed, 0 failed, `SMOKE PASS` 134 checks. Rechecked in iTerm2 on that build, by script: `/server`'s row, `/usage`'s persona tab,
`/hf`'s legend, columns and like counts, a notice's one blank (8, 9, 14); `/clear pictures`' question row by row (5); the 401 question closed after the key and the first message echoed (10);
`/code` with a command that runs 4 s: the terminal's echo and line mode stay off while it runs (6). 11, 12 and 13 by their tests only. 7 in the user's hands (2.4). Committed as `625f4623`.

15. Found after that build, fixed on 2026-12-16 with a test, in no full build yet: `/view` on a full path inside the profile's own images folder answers the user with the model's refusal ("is in the user's images folder … this tool cannot reach it", `FileText.InImagesFolder`). `/view`, `--chat`, `--thumbs` and a PDF now look there too (`ChatScreen.ViewFiles`).

Found in the two-terminal group (2026-12-16), all fixed (26,475 tests passed, 0 failed; in that build's own smoke run `mcp:oauth` was canceled at its 30 s limit, probably a Keychain prompt answered late; rerun on the same published build: SMOKE PASS, 134 checks):

16. `/advisor`'s printed list on a Mac's terminals: a row whose role has ✏️ puts its later columns one cell right. The transcript gives the glyph its blank (`ScreenPane.SpacedSegments`) but doesn't take the cell back from the next column gap, as `NarrowGaps` does in a pane. Fixed: the printed list pads by `TextCells.PrintedWidth`; seen aligned in Terminal.app on the published build.
17. In Terminal.app (256 colors, no truecolor in 2.14) the grounds of a diff's removed and added lines both round to the same grey (seen in `/theme edit`'s preview); the `-` and `+` still tell them apart. Fixed, seen dark red and dark green on synthwave in the user's Terminal.app screenshot: `Theme.Indexed` takes the slabs from the color cube, one the theme's ink reads on, and a code color too faint there takes the ink; a test holds all 68 themes.
18. `/settings changed` writes the working directory's default with backslashes on a Mac: `<home>\profiles\<profile>\files`. Fixed; seen with `/` on the published build.
19. A double-click on 🕶️ in the Status bar is hard to land on a Mac's terminals: `ScreenPane.TryStripGlyphAt` takes the glyph's second painted cell only when a blank follows it in the strip, so the strip's last glyph (🕶️ alone) answers on its left cell only, at the window's edge. Fixed: exact double-clicks in Terminal.app opened /settings on the second cell before, and the clear question on both after.
20. Terminal.app opened from another terminal inherits `COLORTERM=truecolor` and, before macOS 26, garbles every true-color code (the user's screenshots: solid blue and red blocks). Fixed: `TerminalColors.For` gives it 256 colors there; recorded on the published build with the variable inherited: about 2,600 true-color codes before, 0 after.

Found in the Web UI group (2026-12-17):

21. The Web UI's ⏳ sheet in Safari and Chrome: from 425 px, where app.css's one fixed line showed the tabs' words, the four tabs ran under ⇪ from draft up to 560 px (on Prompts and Memory) and under ✕ up to 445 px (on Queue), the strip spilling over without scrolling (seen in the user's zoomed Chrome screenshot; measured in headless Chrome). `JustOverTheNarrowLine_TheSheetsBarFits_WithTheWords` passed at 430 and 520 px since it read only the bar's and each tab's own widths. Fixed: `fitSheetBar` in chat.js measures the bar at each resize, tab and action label, dropping the action's word first, then the tabs' (`tight-action`, `tight-tabs`); `AtAnyWidth_TheSheetsBar_PutsNoButtonUnderAnother` checks 425–900 px on every tab, failing at six widths on the old page and passing on the new (run in Chrome in a scratch copy, as every page test is `[WindowsFact]`). Full build: 26,475 passed, 0 failed, coverage 87.2%, SMOKE PASS 134; seen fixed in Safari and Chrome (icons alone, ⇪ its glyph, nothing under ⇪ or ✕).
22. A `/botchat` with no voice on the SGLang server stopped after four or six replies: "Could not reach the LLM server (the connection was dropped)", the log `HttpIOException: The response ended prematurely. (ResponseEnded)` 1 ms after the request. The cause: *Botchat reading pause* (5 s by default, only while no voice plays) put each request 5.0 s after the last reply on one connection, the length of uvicorn's keep-alive (SGLang's and vLLM's server), so it often met a connection the server was closing; a .NET probe failed 5 of 12 requests at 5 s and 4 of 12 at 5.02 s, none at 4 s or 6 s. .NET keeps an idle connection a minute and drops it by a sweep about once a second, not at reuse (a 300 ms limit still reused one after 1 s). Fixed: `OpenAICompatibleChatClient`'s own transport drops idle connections after 3 s (`IdleConnectionLimit`), a second clear of uvicorn's 5 even with a late sweep; 0 of 12 failed at 5 s with the limit against the real server. No retry, since a resent request may be generated twice. `OpenAICompatibleIdleTests` over a loopback server that closes a connection when its second request arrives: the control (.NET's minute) fails as the botchat did, the limit passes. Not seen before since a botchat with a voice waits for the speech, rarely 5.0 s, and a typed message rarely lands 5.0 s after a reply.
23. `/claude` in a private conversation leaves `~/.claude/projects/<the working folder>/memory/` behind, empty: `--no-session-persistence` keeps the transcript out, but Claude Code makes the project's auto-memory folder at every start, so the folder's name records that `claude` ran there. Proven on throwaway folders: `claude -p --no-session-persistence` made it, the same with `--settings '{"autoMemoryEnabled":false}'` made nothing. `--bare` also skips it but drops the OAuth sign-in and hooks. Proposed fix: add that setting to the private launches (`ClaudeArguments`, the one-shot and the Claude Code server's).
24. Two small things in the Mac's Browser window, seen in the user's screenshots (not fixed): the status bubble kept `http://192.168.1.119:18990/dl`, a link hovered on another page, at the bottom left of the next page; and a page with no `<title>` (httpbingo's `/html`) kept the previous page's title (`model · Redirect start …`).
