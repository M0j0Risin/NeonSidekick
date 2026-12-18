# Mac results

## The pass of 2026-12-18 (afternoon) at `112c952a` (through `324ceb36`)

On `shell-sandboxing` at `112c952a`, macOS 15.8.3 (24H241), arm64, 16 GB. One section was open: *Browser window: the title and visit
after the review of 2026-12-18*, numbered 1 here (the two prompts are not counted; the older pass below numbers its sections as they
stood at `0f203dbf`).

The full build (`pwsh ./build.ps1`): the suite 26,498 passed, 0 failed, 1,018 skipped; 0 warnings; coverage 87.2%; publish; the first
smoke `SMOKE PASS  134 checks` (`mcp:oauth` passed this time); no new crash report.
The gated `LiveBrowserDriveTests` (`NEONSIDEKICK_TEST_BROWSER_WINDOW=1`), run as an extra: **not run in effect**, it failed at once at
`BeginAsync` (line 50), as recorded in the pass of 2026-12-15..17: `dotnet test` gives a Mac no AppKit loop, and that pass ran it from a
scratch host on the main thread. No box asked for it; the hand checks below drove the real window.

The hand checks ran in the published app (iTerm2, a scratch home, a profile with *Web tools* on and *Web › Browser open*
`browser-control`). The SGLang server was down (port 30000 closed), so the model was a loopback scripted stand-in calling exactly the
tool asked for: the transcript shows the tool's own result line.

- 1.1 **passed** `MacBrowserTests.Rules_AFinishedPagesTitle_IsTheDocumentsOwn_AnEmptyOneTheViewsOnlyWhenItIsNotTheLastPages` and
  `Rules_ACommittedPage_TakesTheViewsTitle_OnlyWhenItIsNotTheLastPages` passed in the suite and by name; smoke `browser:webkit` PASS.
- 1.2 **passed** `/browser https://httpbingo.org/links/5/0` ("Links"), then `/browser …/redirect-to?url=https://httpbingo.org/html`:
  `browser_screenshot`'s result read `Title: (none)  URL: https://httpbingo.org/html`; the window's title bare and the history menu's
  newest row the bare address under "Links" (the user's eyes); ⌘R there kept the title bare.
- 1.3 **passed** (the user) `example.com` typed in the bar, its link clicked as the page appeared: both "Example Domain" and IANA's
  page are in the history menu.
- 1.4 **passed** `/browser …/links/5/0` then `…/links/5/1`, both titled "Links": the window's title and both history rows "Links".
- 1.5 **passed (said)** `https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf` typed in the bar showed inline, and the
  window's title was `NeonSidekick browser` alone (the user's screenshot); `browser_screenshot` there said `Title: (none)`. So WebKit
  26.6 gave this PDF no name of its own, not the one `PageTitle`'s comment expects; nothing stale was shown either (the page before was
  example.com's).
- 1.6 **passed** (the user) ⌘D the moment a new page appeared: from "Example Domain" to `httpbingo.org/html` the name was empty, never
  "Example Domain"; from "Example Domain" to `httpbingo.org/links/5/2` it was "Links".
- 1.7 **passed** (the user) On `/links/5/2`, `/view staged.pdf` (a PDF in the working directory, staged on `files.neonsidekick.example`),
  then Back: the history's newest row still "Links" for `/links/5/2`, no row for the staged PDF, the window's title `Links · NeonSidekick browser`.

Not run: nothing of the section. The scratch home was deleted and the test window closed with `/exit`.

## The pass of 2026-12-18 (morning) at `0f203dbf`

The pass of 2026-12-18 on `shell-sandboxing` at `0f203dbf` (through `d3573769`), macOS 15.8.3 (24H241), arm64, 16 GB.
Boxes are `section.box`, counted from the second `## ` heading of `mac_todo.md`.

The full build (`pwsh ./build.ps1`): the suite 26,497 passed, 0 failed, 1,018 skipped; publish; the first smoke failed only `mcp:oauth`
("the check's 30 s ran out", the fresh publish's Keychain prompt); `--smoke` again: `SMOKE PASS  134 checks`.

## 1. The Whisper abort at a test process's exit

- 1.1 **passed (gathered)** The crash report. `~/Library/Logs/DiagnosticReports/dotnet-2026-12-15-205112.ips` is there (20:51:12 -0600), and
  so are 11 more `dotnet-*.ips` from 12-16 and 12-17 like it, and one from this pass's full build (23:35:54, the test process launched at
  23:25:51, its run's whole length: the suite passed). All 13 are the same:
  - Exception `EXC_CRASH (SIGABRT)`, "abort() called".
  - The crashed thread is the main thread, at the process's exit, in a static destructor's throw:
    `dyld start` → `dyld4::LibSystemHelpers::exit` → `exit` → `__cxa_finalize_ranges` → `std::terminate` → `std::__terminate` →
    `ggml_uncaught_exception()` (libggml-base-whisper) → `_objc_terminate()` → `demangling_terminate_handler()` → `abort_message` → `abort`.
    So a C++ exception left a destructor run by `__cxa_finalize` (a static object's, or a library's at unload). ggml's handler is only
    the one that caught it, not the thrower.
  - Other threads inside ggml or Whisper.net: in 10 of the 13 one dispatch worker sits in
    `__ggml_metal_rsets_init_block_invoke` (libggml-metal-whisper) → `usleep` → `nanosleep`, ggml-metal's residency-set keep-alive loop,
    still running while `exit` destroys the statics; in the other 3 no ggml frame is on any thread. No thread is in libwhisper itself.
  - The reports don't name the exception's type: libc++ writes "terminating due to uncaught exception of type …" to stderr, and the
    test host's stderr isn't kept after it has said goodbye (vstest's `--diag` logs, tried here, end at "Testhost process exiting").
- 1.2 **passed (gathered)** Whether it repeats: with `~/.neonsidekick/models/ggml-base.en.bin` (no Whisper test skipped),
  `pwsh ./build.ps1 -TestOnly -Filter "FullyQualifiedName~WhisperNetTranscriberTests|FullyQualifiedName~SmokeChecksTests" -Repeat 30`:
  **30 of 30 runs passed** (33 passed, 6 skipped each: probes a Mac skips), and **13 new `.ips`** came in during those
  three minutes (08:10:33 to 08:12:36), every one the same exit-path abort with the metal keep-alive thread alive, as above. So it repeats
  in about 4 runs in 10, never failing a test. Each class alone after it, the same way (`build.ps1 -TestOnly -Filter … -Repeat 10`):
  `WhisperNetTranscriberTests` 10 of 10 passed, **no** report; `SmokeChecksTests` 10 of 10 passed, **1** report (08:18:14, the same
  exit-path abort, no ggml frame on another thread). By plain `dotnet test --diag`, 6 runs each of `WhisperNetTranscriberTests` and of
  `SmokeChecksTests.ProbeWhisper*` alone gave none. So the smoke class carries it alone at a lower rate, the transcriber class never in
  16 runs, and the pair most often; the `ProbeWhisperVad` probe by itself didn't show it in 6.
  No fix tried in the boxes' own run; the fix came after, below.

**The cause and the fix (after the boxes, the same day, `04e3f6ea`).** It was never Whisper's. `dotnet test --diag` caught the test
host's stderr on an aborted run: `libc++abi: terminating due to uncaught exception of type std::__1::system_error: mutex lock failed:
Invalid argument`. A scratch `DYLD_INSERT_LIBRARIES` interposer over `pthread_mutex_lock` (printing the stack and `dladdr` of the mutex
on EINVAL; lldb attached to the test host stalled CoreCLR) named it on its first run: the mutex is ONNX Runtime's
`onnxruntime::webgpu::WebGpuContextFactory::mutex_` in `libonnxruntime.dylib`, locked by `WebGpuContextFactory::Cleanup()` from the
static `std::unique_ptr<OrtEnv>`'s destructor under `exit()` → `__cxa_finalize_ranges`, after the mutex was destroyed. ggml's
`ggml_uncaught_exception` is only the process's terminate handler (installed when Whisper.net loads ggml), so it reported every abort.
`Program.cs` has released the ORT environment before exiting since 2026-10-06; the test assembly never did, and the smoke's ONNX and Kokoro
probes make one. The fix: `Speech/OnnxRuntimeExit.Release()`, called last by `Program.cs` and from the test assembly's `ProcessExit`
(`ModuleInit`). After it, on this Mac:
- The pair, `build.ps1 -TestOnly … -Repeat 30`: 30 of 30 passed, **0** new `.ips` (13 of 30 before).
- With the interposer loaded, 10 more runs: no failed lock, every test host's exit code 0.
- The whole suite, `pwsh ./build.ps1 -TestOnly`: 26,497 passed, 0 failed, 0 warnings, coverage 87.2%, no new `.ips`.

## 2. Browser window: the bubble and title a new page left behind

- 2.1 **passed** `MacBrowserTests.Rules_AFinishedPagesTitle_IsTheDocumentsOwn_AnEmptyOneMeaningNone_TheViewsWithNoAnswer` passed in the
  suite and by name; smoke `browser:webkit` PASS ("WebKit as Safari 26.6: … a visit's close handed 2 cookies over").
- 2.2 **passed** (the user's eyes) In `/browser https://httpbingo.org/links/5/0`: a link hovered and clicked, the bubble gone once the next
  page was up; a link there hovered showed its own address.
- 2.3 **passed** From that titled page ("Links"), `https://httpbingo.org/redirect-to?url=https://httpbingo.org/html` typed in the
  address bar (the page has no `<title>`): the window's title `NeonSidekick browser` alone and the history menu's newest row the bare
  address (the user's eyes); the model (SGLang Qwen3.8 27B, *Web › Browser open* `browser-control`, Allow once) called
  `browser_screenshot` and its reply quoted `Title: (none)` and `URL: https://httpbingo.org/html` (unprompted, in the tool's own format;
  the stored result itself not read). The driven title (`model · NeonSidekick browser`) was not looked at.

Not run: nothing. Scratch home deleted after; the test window closed with `/exit`.
