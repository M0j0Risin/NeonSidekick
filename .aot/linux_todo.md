# Linux to-do

The Linux port (`linux-x64`), done in the Ubuntu 24.04 VM set up per `.notes/LinuxVM.md` (copied by hand). Results go to `.aot/linux_results.md`, one line per
checkbox: passed, failed with the evidence, or not run with why. Tick a box only when it was seen to pass.

The VM has no CUDA: boxes marked **(GPU)** run later in WSL2 or on real hardware.

## The prompt for Claude on Linux

Paste this into a Claude Code session in the repo in the VM. `.aot/` is tracked: this file comes with the branch (commit `.aot/` only
when I say).

```
We're porting NeonSidekick to Linux (linux-x64) on a branch, linux-port. Read CLAUDE.md, then .aot/linux_todo.md, and work through
it phase by phase, in order. Start with Phase 1's sort and show me the list before changing code.

Setup: git fetch, check out linux-port (or create it from origin/main), and tell me the commit you're on.

Rules: CLAUDE.md's hard rules hold here as on Windows (no reflection, zero warnings, invariant culture, process-start sites are a
design decision, new native libraries get a smoke probe). Whole-suite runs are pwsh ./build.ps1 -TestOnly, output to a file, searched.
Work in a scratch home (NEONSIDEKICK_HOME), never the real one. Ask before any large model download, before adding a native
dependency, and before committing. Write results to .aot/linux_results.md; say plainly what you didn't run.
```

## Phase 0: the VM

- [ ] The VM built per `.notes/LinuxVM.md`; `dotnet --version` shows 10, `pwsh` and `clang` are on PATH.
- [ ] `pwsh ./build.ps1 -TestOnly` runs to the end (failures expected); the failure list saved to `linux_results.md` as the baseline.
- [ ] A short Linux section in `CLAUDE.md`: `pwsh ./build.ps1 -TestOnly`, this file, `linux_results.md`.

## Phase 1: the core (TUI, headless, Web UI, LLM, files, web, shell, databases, Docker)

Goal: everything portable works, every OS-specific backend off (null, as `Program` passes off Windows). Today many Unix-generic paths are
gated on `OperatingSystem.IsMacOS()` (~500 OS checks across ~180 files), so Linux falls through to "nothing".

- [ ] **The sort.** Every `IsMacOS()` site classed as *Unix* (becomes `!IsWindows()`, or a new `IsUnix` helper) or *Mac only*
  (AppKit, WebKit, Keychain, ImageIO, AudioQueue, Metal, CoreMIDI, the unified log, `pbcopy`). A list for the user before any change.
- [ ] Known Unix sites in `Program.cs`: `UnixConsoleInput` (line ~383), the SIGTERM/SIGQUIT handlers (~536-537), the signal check
  (~459), `TerminalHandoff.Passed` (~566), `ShellGuard.Asked` (~81). Recheck each against the sort.
- [ ] Likely Unix sites outside `Program`: `Docker/DockerSocket.cs`, `Shell/ShellRunner.cs`, `Shell/NativeRedirect.cs`,
  `Shell/AdminPolice.cs`, `UI/Keys.cs`, `UI/InputLine.Editor.cs`, `UI/LinkText.cs`, `Sql/KerberosSignIn.cs`, `ActiveDirectory/Directory*`.
- [ ] `SmokeChecks.RequiredNativeLibraries` picks `MacNativeLibraries` for anything not Windows: add `LinuxNativeLibraries` (`.so` names
  from the publish folder), each with a probe.
- [ ] `build.ps1`: the package step's `$espeakOwn` picks a macos espeak on `linux-x64`; check what KokoroSharp ships for Linux and pick it.
  Check the `$IsMacOS` chmod/codesign step (Linux wants the chmod, not the codesign) and the CI-like temp folders (line ~134).
- [ ] Tests: `[MacFact]` vs `[UnixFact]` reviewed with the sort (a Unix rule tested only on a Mac becomes a `[UnixFact]`). Add
  `[LinuxFact]` only if a Linux backend needs it.
- [ ] Messages: no message says "needs Windows" or "needs a Mac" on Linux; say what isn't there, or leave it out
  (`ToolsText.WindowsOnlyMenus` already hides Windows-only families off Windows).
- [ ] `pwsh ./build.ps1 -TestOnly` green on Linux with the 80% floor (or a stated lower floor agreed with the user).
- [ ] `pwsh ./build.ps1` (publish + smoke) green in the VM.
- [ ] Hand check: the TUI in GNOME Terminal and one other terminal (Konsole or kitty): input, panes, resize, mouse clicks, Ctrl+C as a key.
- [ ] Hand check: `--headless`, the Web UI from a phone on the LAN, a turn against a server on the Windows host.
- [ ] Docker in the guest: `--docker-check`, the live database facts against the guest's containers.
- [ ] CI: an `ubuntu-latest` row in `.github/workflows/build.yml`; `release.yml` builds `linux-x64` on `ubuntu-22.04` (the glibc floor).
- [ ] Self-update: the manifest and the release asset name for `linux-x64`; `UpdateSim.cs` run against a Linux package.

## Phase 2: the easy backends

- [ ] **Trash:** the freedesktop trash spec (`~/.local/share/Trash/files` + `.trashinfo`), managed code, behind the `RecycleBin` seam.
- [ ] **Perf bar:** CPU and memory from `/proc`; GPU memory from NVML if present (Phase 3 if it means a new native dependency).
- [ ] **Clipboard:** OSC 52 (write) needs no process; reading has no OSC 52 answer in most terminals. `wl-paste`/`xclip` would be a new
  process-start site: ask the user first.
- [ ] **Secrets:** libsecret (Secret Service over D-Bus) behind the secrets seam; GNOME Keyring in the VM. What happens with no keyring
  running (a server, a bare WM): refuse to save, say why.
- [ ] **Printing:** CUPS, probably shared with the Mac's code.
- [ ] **Speech and models:** Whisper.net, Silero, Vosk, Kokoro/onnxruntime on `linux-x64`: `--voice-check`, `--audio-check` once audio lands.
- [ ] **Headless browser:** Edge or Chrome for Linux for PDFs and the web fallback (`Web/HeadlessBrowser.cs`, `Web/BrowserIdentity.cs`).
- [ ] **Embedded model, CPU:** the pinned llama.cpp's Linux build, `LlamaBackendDetect` and `ChildJob` (kill-on-close: a process group or
  `PR_SET_PDEATHSIG` instead of a job object).
- [ ] **Embedded model (GPU):** CUDA and Vulkan builds; `GpuMemory`; the `LoadsEmbeddedModel` tests.

## Phase 3: the medium backends (each a new native dependency: ask first, add a smoke probe)

- [ ] **Audio:** PulseAudio's simple API (`libpulse-simple`, works on PipeWire too) behind `IAudioPlayback`/`IAudioCapture`.
- [ ] **Images:** a codec to replace WIC/ImageIO for `view_image`, resizing and the image tools.
- [ ] **Event logs:** journald through `libsystemd`'s `sd_journal` (read-only), like the Mac's unified log.
- [ ] **MIDI:** ALSA sequencer behind the MIDI seam.
- [ ] **Network:** `net_certs` and the pinger on Linux; `CertificateStores` (the OpenSSL store).

## Phase 4: deferred or left out

- [ ] Decide with the user: camera (V4L2), screen capture (Wayland portals), Browser/video/picture windows (WebKitGTK). Each left out
  says what isn't there.
- [ ] Windows only, stays out: services, scheduled tasks, monitors, Docker servers, NVFP4, the `printer` PDF engine, SQL Server named
  pipes, Tailscale Serve's address.
- [ ] Shell isolation (2026-11-30, the shell sandboxing plan): Linux has no backend yet, so `ShellBackends.Here` is none, the isolation rows
  are hidden, an env switch is ignored and isolation on withholds the shell tools. A bubblewrap or Landlock backend is the port's decision;
  the help's `bool windows` view reads Linux as a Mac and would name the isolation rows the pane hides.

## Docs (at the end, per CLAUDE.md's docs bar)

- [ ] `docs/LINUX.md` (like `MAC.md`: differences, a Known issues list), linked where `MAC.md` is.
- [ ] `README.md` getting started, `docs/BUILD.md` (the Linux toolchain), `TOOLS.md`'s "… on Linux" subsections, `INTERFACE.md` if a key
  differs, `COMPONENTS.md` for new libraries.
- [ ] CLAUDE.md's Portability section: a Linux column for each seam.
