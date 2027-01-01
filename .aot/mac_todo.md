# Mac to-do

## The prompt for Claude on the Mac

Paste this into a Claude Code session in the repo on the Mac. `.aot/` is tracked: this file comes with `main`, and the results go
back the same way (commit `.aot/` only when I say).

```
Prove everything still open in .aot/mac_todo.md on this Mac. It is all on main, pushed, through 55a01dc3. Read CLAUDE.md, then every section of .aot/mac_todo.md, newest first.

Setup: git fetch, check out main at origin/main, and tell me the commit you're on. Stop and tell me if 55a01dc3 isn't in its history.

Before running anything, sort every open checkbox into these batches (a list in your reply, each box named by its section), then work batch by batch, never section by section:

1. One full build: pwsh ./build.ps1 (restore, build, the whole suite, publish to publish/output, smoke), output to a file, searched for failures. It covers every "passes on the Mac" box and every box that needs the published app or its --smoke line. Never rerun the whole suite with plain dotnet test; if a class fails, rerun only it with -Filter … -Repeat N.
2. The gated tests, once each, against that build: dotnet test tests/NeonSidekick.Tests -c Release --no-build --filter "FullyQualifiedName~X" with the variable set: NEONSIDEKICK_TEST_BROWSER_WINDOW=1 for LiveBrowserDriveTests, NEONSIDEKICK_TEST_MIDI_DEVICE=<the device> for MidiSystemTests (ask me for the device first).
3. Every box a command can prove (the published app's --*-check modes, headless runs, files and xattr reads), in a scratch home (NEONSIDEKICK_HOME), never my real one.
4. Hand checks that need me, grouped by what they need, one group at a time: iTerm2, then Terminal.app (the same steps back to back where a box names both), the Browser window, a phone, the MIDI device, the claude CLI, a ComfyUI server, Docker. Give the group's steps with exact keys, do them with me one at a time, and say which groups you can't run here.
5. Large downloads last, after one question listing them all with sizes (the llama.cpp runtime, Qwen4 35B A3B, Muse Glimmer 30B, any other model a box needs).

Rules: write the results to .aot/mac_results.md, one line per checkbox (its section and its text): passed, failed with the evidence, or not run with why. Say plainly what you didn't run. Tick a checkbox in mac_todo.md only when you saw it pass.
```

## The prompt for Claude on the PC (the pull after a Mac pass)

Paste this into a Claude Code session in the repo on the PC once the Mac's work is pushed. It runs the PC's own suite over what the Mac
changed.

```
The Mac passes of 2026-12-18 are pushed on main, through 86013622. Pull it and run the PC's suite over it. Read CLAUDE.md, then .aot/mac_results.md for what the Mac proved and changed.

Setup: git fetch, check out main at origin/main, and tell me the commit you're on. Stop and tell me if 86013622 isn't in its history, or if the working tree isn't clean.

What the Mac changed since the PC last ran the suite (36147311 and before were the last pass's):
- d3573769: the Mac's Browser window (MacBrowserWindow, MacBrowserRules.PageTitle); its rule tests in MacBrowserTests run on every OS.
- 04e3f6ea: Speech/OnnxRuntimeExit, called last by Program.cs (it replaced the inline OrtEnv release) and from the test assembly's ProcessExit in ModuleInit. On Windows it does nothing, so the PC's exit must be unchanged.
- 324ceb36 is the PC's own (the Mac Browser window's title and visit after the review of d3573769): the Mac proved it in the afternoon pass (mac_results.md's top section, all seven boxes) and changed no code after it. One finding for you to weigh, not a failure: an https PDF got no title from WebKit 26.6 at all (the window bare, browser_screenshot's Title: (none)), not WebKit's own name as MacBrowserRules.PageTitle's comment expects.
- The .aot/ commits (results and ticks only).

Run: .\build.ps1 -TestOnly from PowerShell (not Git Bash), all output to a file, never cut to its last lines; read failures from that log (Select-String for '^\s+Failed |Failed!|Passed!'). Never rerun the whole suite with plain dotnet test; if a class fails, rerun only it with -Filter … -Repeat N to tell a flake from a failure. No publish unless I ask.

If you start the app at all (this run doesn't need it), start it from a shell that carries my own PATH, never a launcher that passes a bare one, and check with /shell doctor that dotnet, node and npm are found before trusting a "not found". On the Mac on 2026-12-18 an iTerm2 window started with a command got launchd's bare PATH, and the doctor reported all three missing; started from a login shell they were found and ran. CLAUDE.md is local, so the PC's copy lacks the Mac's note on this.

Report: the totals, coverage, the 0-warning build line, and every failure with its message. If something fails, say whether it touches the Mac's changes above, and propose a fix without committing it. Don't commit or push: tell me it's green and I'll decide.
```

Cleared 2026-12-17: every section proven in the pass of 2026-12-15 to 12-17 (on shell-sandboxing through 36147311; results in
`mac_results.md` as of 36147311, 284 boxes ticked, none open) was removed; what needs a 32 GB+ Mac and the video spike stay under Later. Add each new
branch's "prove on a Mac" section below, newest first, above Later. Results go to `mac_results.md`.

## Clicks in the thumbnails and the previews, Show in Finder (2026-12-20)

Built on Windows, unproven on the Mac: `MacPictureWindows.MoveOpen` and `MoveOpenSet` (an open viewer moved, none opened), `MacThumbsWindow`'s
press kept for the double-click, the panes' preview double-click, and `PictureMenu.ShowInFolderAsync` (Finder asked through `AppKitHost.Invoke`).
- [ ] Passes on the Mac: `ThumbsTests`, `MacWindowsTests`, `PicturesMenuTests`, `FavoritesMenuTests`, and `ChatScreenTests`' `ThePicturesStayInStep_*`,
  `APickOnAFavoritesSet_*` and `ShowInTheFileBrowser_*`.
- [ ] `/comfy thumbs`, the viewer closed: a click, the arrows, a right-click and ⌫ twice open nothing; a double-click and Enter open the viewer.
- [ ] A double-click on a tile half cut off at the bottom opens that picture, not the one that scrolls under the pointer.
- [ ] The viewer open on another folder: a click on a tile, the one already selected too, brings it to that picture and the thumbnails keep the
  keyboard. Close the viewer and click again: it stays closed. The same on `/favorites thumbs <category>`.
- [ ] iTerm2, then Terminal.app: in `/comfy browse` and `/favorites` a double-click on the picture beside the list opens the viewer in front, the
  arrows still move the list, and another picture's preview moves the open viewer to it. Over a running reply too.
- [ ] Both panes: *Show in Finder* in a picture's actions, under ⋯ more and on ⌥E opens Finder in front with the picture selected, the pane still up.
- [ ] The picture menu's own *Show in Finder* still works in the viewer and the thumbnails.
- [ ] Over SSH both panes have no *Show in Finder* row and ⌥E does nothing.

## Pictures opened over the /favorites pane (2026-12-19, on main)

Built on Windows, unproven on the Mac: the pane stays open when it opens a window, and the window comes up without the keyboard
(`MacThumbsWindow` takes `activate` through `Start`, `StartSet`, `Retarget` and `RetargetSet`, as the viewer did; `FavoriteSetOpen.Quiet`).
- [ ] `/favorites`, with the viewer closed and again with it open: Enter › Open in the viewer brings the window in front, the terminal keeps
  the keyboard, the pane is still on that picture, and ↓ Enter Enter opens the next. The same for Open in the thumbnails.
- [ ] view (⌥V), thumbs (⌥T) and slide show (⌥S) on a category's tab: the same, the pane on its tab. Over a running reply too.
- [ ] With the slide show running, a picture opened from the pane stops it; a click in the thumbnails does not.
- [ ] F in the viewer unmarks the picture and its row leaves the pane at once, the cursor on the one that took its place.
- [ ] Typed `/favorites view` and `/favorites thumbs` still give the window the keyboard.

## Six panes (2026-12-19, on main)

Built on Windows, unproven on the Mac: `/favorites`' preview reads pictures through ImageIO there.
- [ ] Passes on the Mac (in the suite run): `PicturePreviewsTests`, `FavoritesMenuTests`, `MenuPaneTests` and `SettingsMenuTests`.
- [ ] `/favorites` with a PNG, a JPEG and a HEIC marked: each draws beside the list a moment after the cursor rests on it.
- [ ] `/favorites`, holding ↓ down a long list: the cursor moves smoothly, and only the picture it stops on is drawn.
- [ ] `/favorites`: Alt+M (Option as Meta) opens **⋯ more**, and an Alt+letter there presses its row.
- [ ] `/favorites` in iTerm2 and in Terminal.app: a click on each button of the row under the tabs presses that one.

## The review fixes of 2026-12-19 (55a01dc3, on main)

Built on Windows, unproven on the Mac: the port check reads the system's listener list, and the Browser window's title changes are the Mac's alone.
- [ ] Passes on the Mac (in the suite run): `WebUiTests.ACopyOnLocalhost_*`, `APortSomethingListensOn_*`, `AFailedStart_*`, `MacBrowserTests`,
  `BrowserHistoryTests` and `StarterVaultTests`.
- [ ] Two copies on one port, one with *Reach* `local` and one `lan`, started in either order: the second says another NeonSidekick is already serving
  it. Close the first, then `/webui on` in the second: it serves, with no restart and no port change.
- [ ] Browser window: a page that changes its own address and title as it loads (a script's `history.pushState`, then `document.title`), its first
  address saved as a link with no name: the link and the history keep the first address without the new page's title.
- [ ] Browser window: a titled page reloaded and closed at once still has its title in the history menu.

## The ideas batch of 2026-12-18 (95a32e21 and 93d4d756, on main)

Built on Windows, unproven on the Mac. What differs there: the keys a terminal sends, the port's error, and the glyphs' widths.
- [ ] Passes on the Mac (in the suite run): `KeysTests`, `VtInputParserTests`, `StarterVaultTests`, `WebUiTests.APort*` and
  `ARefusedPort_SaysAccessDenied_TheRangesOnWindowsOnly`, and the Unix twins of the toolbar click tests.
- [ ] Ctrl+Option+F opens `/favorites` in Terminal.app and in iTerm2 (Option as Meta), at the idle line and over a reply; again closes it.
- [ ] `/settings` › Client › WebUI: Option+W opens the `/webui` pane, and Esc there comes back to the same row.
- [ ] Two copies of the app with the Web UI on and the same port: the second says another NeonSidekick is already serving it, once, as a
  plain notice, and its `/webui` pane says the same. With `python3 -m http.server 8765` on the port instead: in use by another program.
- [ ] The `/webui` pane's buttons read `● enabled │ ⌂ local │ ↺ reset │ ⧉  copy` with nothing overlapping, and a click on each glyph works.
- [ ] A double-click on each bar's blank space opens that bar's own page, and Esc there shows the Layout tab on its row.
- [ ] With the `/webui` pane open and no key pressed on the Mac, send two messages from the phone: both are answered, and the pane comes back on
  its tab after each. Esc then closes it for good, and Esc under a reply leaves the reply running.
- [ ] With `/help` open instead, a message from the phone waits, and the page says to close Help.
- [ ] `/settings` › Local reads Embedded · Endpoints · Docker · Common. A key typed on an *Endpoints › Saved servers* entry is said to be in the Keychain.
- [ ] `/vault init` on a folder Obsidian has opened: View, then Write, makes the README, the templates, and the two folders.

## Browser window: the title and visit after the review of 2026-12-18 (324ceb36, on shell-sandboxing)

Built on Windows, unproven on the Mac: the review of d3573769 found the load-end title read could lose a visit and let the last page's
title through. Now a commit takes the view's title only when it is not the last page's (`MacBrowserRules.CommittedTitle`), the visit is
recorded at the load's end at once, and the `document.title` answer only corrects the title, for its own load (`MacBrowserRules.PageTitle`).
- [x] Passes on the Mac (in the suite run): `MacBrowserTests.Rules_AFinishedPagesTitle_*` and `Rules_ACommittedPage_*`; the smoke's `browser:webkit`.
- [x] The finding 24 check again: a page with a `<title>`, then httpbingo's `/redirect-to?url=https://httpbingo.org/html`. The window's
  title is `NeonSidekick browser` alone, the history menu's newest row is the bare address, and the model's `browser_screenshot` says
  `Title: (none)`. Then ⌘R there: the title stays bare.
- [x] Click a link the moment a page finishes loading (example.com's own link): both pages are in the history menu. (An HTTP redirect
  won't do here: its hops never finish.)
- [x] Two pages with the same `<title>` back to back: the window and the history keep it on both.
- [x] An https PDF opened inline: say what the window's title shows (WebKit's own name for it, expected).
- [x] Save a link (⌘D) the moment a new page appears: its name is the new page's title, or none for a page without one, never the last page's.
- [x] Back from a page never recorded (a staged PDF, `open_url` on one) to the newest visit: that row's title in the history menu is unchanged.

## The Whisper abort at a test process's exit (2026-12-17, seen in the last pass's first build, not looked into)

The 2026-12-15 pass saw a test process abort as it exited at 20:51, `ggml_uncaught_exception` in libggml-base-whisper, with no test failed.
That is ggml's handler for a C++ exception nothing caught; on a Mac the process ends through the C exit, which runs native cleanup (Windows
ends at once and skips it). The app and the tests release Whisper first (`VoiceSession`, `using` in `WhisperNetTranscriberTests` and
`SmokeChecksTests.ProbeWhisperVad`), so the cause is unknown. Gather the evidence; no fix is tried here.
- [x] The crash report: `~/Library/Logs/DiagnosticReports/` for a `testhost-…` or `dotnet-…` `.ips` from 2026-12-15 near 20:51. If it is
  there, copy its exception type, the crashed thread's frames and any other thread inside ggml or Whisper.net into `mac_results.md`
  (no user names or paths from this Mac).
- [x] Whether it repeats: with a Whisper model for the model tests (`NEONSIDEKICK_TEST_WHISPER_MODEL`, or one in `~/.neonsidekick/models`),
  `pwsh ./build.ps1 -TestOnly -Filter "FullyQualifiedName~WhisperNetTranscriberTests|FullyQualifiedName~SmokeChecksTests" -Repeat 30`
  (each run its own process). Say how many runs passed, and whether `DiagnosticReports` gained an `.ips` after it; if so, its frames as above.

## Browser window: the bubble and title a new page left behind (2026-12-17, the last pass's finding 24, on shell-sandboxing)

Built on Windows, unproven on the Mac: the window now takes WebKit's `didCommitNavigation`, where it clears the status bubble and reads
the view's title again, and at a load's end reads `document.title` in the app's world before the visit is kept (`MacBrowserWindow.Committed`,
`Finished`, `MacBrowserRules.PageTitle`).
- [x] Passes on the Mac (in the suite run): `MacBrowserTests.Rules_AFinishedPagesTitle_*`; the smoke's `browser:webkit` (the delegate takes the new method).
- [x] Hover a link to another page and click it: once the next page is up, the bubble at the bottom left is gone; hovering a link there shows its own.
- [x] A page with a `<title>`, then a link (through a redirect, as httpbingo's `/redirect-to?url=https://httpbingo.org/html`) to one with
  none: the window's title is `NeonSidekick browser` alone (`model · NeonSidekick browser` while driven), and the history menu's newest row
  is the bare address, not the last page's title. The model's `browser_screenshot` there says `Title: (none)`.

## The picture pane (2026-12-19, `/view` and the picture commands' `browse`)

Built on Windows, unproven on the Mac: `PictureWindow.OpenFolderQuietly` (the viewer on a picture's folder behind the pane, its slide show started
when asked: `MacPictureWindows.Open`'s `slides`, `MacPictureWindow.StartSlides`), and `PictureFolderList`'s watcher over FSEvents.
- [ ] Passes on the Mac: `PicturesMenuTests`, `PictureFolderListTests`, `ChatScreenTests`' `View_OpensThePane_*`, `Browse_*` and `UnderAReply_ThePaneIsOverIt_*`.
- [ ] `/comfy browse`, Alt+V: the viewer opens on the highlighted picture and the terminal keeps the keyboard; ↓ then Alt+V moves it there.
- [ ] Alt+S there starts the slide show from the highlighted picture, with no viewer open and with one open; Alt+V after it stops the show.
- [ ] With `/favorites view` showing a set that holds the picture, Alt+V in the picture pane shows the folder, not the set.
- [ ] Alt+T opens the thumbnails on the folder with the picture selected, the keyboard still in the pane.
- [ ] A picture made while the pane is open (`/comfy imagine`, or a file copied in with Finder) shows on top within a second, the cursor still on its own.
- [ ] Del on a picture: the question says the Trash, and the file is in it.

## One look and one wording across the panes (2026-12-20, ui-polish)

- [ ] `/eventlog` (the unified log): the footer says `←/→ = tabs`, days read `Sunday, December 20, 2026` with a blank row between them, and opening prints one "Reading" line.
- [ ] In Terminal and iTerm2 the cursor's highlight runs the pane's whole width in `/settings`, `/usage`, `/tree` and the `/` list, with no wrapped or leftover cells.
- [ ] At 90 columns every pane's footer keeps its `Esc`.
- [ ] Alt+D removes on `/prompts` (Option sent as Meta), and Del still does.
- [ ] `/view <folder> --thumbs`: drag a thumbnail onto the terminal's line (its path is typed) and onto Finder (a copy; the original stays); a click, a double-click and a Control-click still behave as before.
- [ ] Move the viewer, the thumbnails and the log window, then `/window reset`: all close, and each opens centered next time; the notice counts them. With the Browser window open it closes too and its sign-ins carry over.
- [ ] Move the Browser window during a bot check, then within its 3 s linger after the check `/window reset`; once the linger ends, Ctrl+B opens it centered. Moved again and closed with Ctrl+B, it reopens where it was moved.

## Set up HTTPS in /webui, "Always allow", /catalog, the pinned page header (2026-12-23)

- [ ] Passes on the Mac: `TailscaleServeTests`, `ReflectionConfirmModeTests`, `WebUiPageTests`, `ChatScreenTests`' `*SetupTab*`, `LearnAsk_*` and `Catalog_*`.
- [ ] `/webui` with *HTTPS address* on `auto`: the last tab is `Set up HTTPS`, says "this Mac" throughout, has no ✓ or → and no `↻ check`; Alt+C on it copies `tailscale serve --bg 8765`.
- [ ] A double-click on its step 1 opens https://tailscale.com/download in the default browser, and nothing with `signin` in the address.
- [ ] `/Applications/Tailscale.app/Contents/MacOS/Tailscale serve status` prints the https address once Serve runs; typed into *HTTPS address*, `/webui` opens on the HTTPS tab and the setup tab is gone.
- [ ] Safari, on the Mac and on an iPhone: a long chat scrolls under the page's header, which stays at the top.

## The driven Browser window: glow, rings, Take over, its log and its site's data; glyphs on the draft line (2026-12-24, browser-drive-ui)

- [ ] Passes on the Mac: `DriveGlowTests`, `BrowserToolbarTests`, `BrowserControlTests`, `BrowserRecordTests`, `PasteBlocksTests`, `ChatScreenTests`' `BrowserControl_*`.
- [ ] `LiveBrowserDriveTests` (`NEONSIDEKICK_TEST_BROWSER_WINDOW=1`): both tests, the second with no bodies read (`browser_response` isn't there on a Mac).
- [ ] *Web › Browser open* on `browser-control`, a page driven by the model: the page's edge glows in the theme's color while the title says *model*, below the bar, and goes when the reply ends; clicks and the wheel pass through it.
- [ ] A click is ringed, then ripples where it lands; a scroll shows a chevron at the edge; with the page zoomed (⌘+) the ring still fits the button.
- [ ] While the site's question is open the target stays ringed; its words name it ("click the button ⟪…⟫").
- [ ] **Take over** shows at the right end of the bar while driven, and is gone after. Clicked mid-reply: the page stays, the glow goes, one line in the transcript says so, and the model is refused the window until the reply ends. Clicked while a question is open: the question closes.
- [ ] After Take over, a request to open another page asks before replacing it; a no, and *Allow until this reply ends* on that page, both leave it kept (the next open asks again).
- [ ] While a page is kept: a video the model plays, and a link it opens, go to the default browser; a bot check asks before it loads over the page.
- [ ] The ring let go by a scroll stays gone when a target with no place on the page comes next.
- [ ] `browser_log` on a page with an uncaught error and a failed request: the error shows (console lines don't, and it says so), and the requests show address and status. `/tools` and `/help` don't name `browser_response`.
- [ ] `browser_log` gives the model's own time alone: errors and requests made while you used the page between two replies aren't there, the page the model opened is itself in the list, and after **Take over** nothing from before is.
- [ ] `browser_log` on a page with over 250 requests shows the last ones; the line about timings the browser doesn't keep comes only past 5,000.
- [ ] `browser_fetch` of an address of a signed-in site gives the signed-in data; a site whose `Content-Security-Policy` has `connect-src 'none'` is answered as not allowed.
- [ ] Terminal.app and iTerm2: a pasted picture shows as `[🖼️ #1]`, a long paste as `[📋 #2 +31 lines]`, a dropped PDF as `[📄 #3 name.pdf]`; the cursor, Backspace and a click after each land right (🖼️ may stand tight against the `#`: accepted).

## Isolation network hosts isn't there, and the batch of 2026-12-24

- [ ] *Shell › Isolation network*'s picker and `/shell isolation network ` offer four words, no `hosts`; there is no *Isolation hosts* row, and `/shell isolation ` doesn't offer `hosts`.
- [ ] `/shell isolation network hosts` and `/shell isolation hosts` typed: "There's no hosts network on this system…", nothing saved; the same as `[error]` headless.
- [ ] A settings zip from Windows with `hosts` saved: isolation runs as `none` and says so, the toolbar shows 🧱.
- [ ] `/shell doctor`: one first row, `🫧 Isolated` or `🦋 Unisolated` with its glyphs; a click on a tool's path copies its folder.
- [ ] Take over a driven page, then have the model fetch a page behind a bot check: yes to the question, then Give up before the window leaves your page. The next open there still asks about the page you took over; after a check that loads, it doesn't.
- [ ] **Take over** clicked just as the model starts to act (2026-12-25): the page is yours at once and stays so; the model is refused until the reply ends, never back in the window.

## The Web UI's draft pane, one 🗂️ sheet and the top bar (2026-12-26, webui-draft-pane)

- [ ] The Web UI's page tests pass on the Mac (`WebUiPageTests`, in the full build).
- [ ] Safari and Chrome on the Mac: no darker band behind the message line's pane or the top bar; the gradient lines draw thin and whole at 2x.
- [ ] An iPhone: the same at 3x; the home bar never covers ➤; with the keyboard up the message line and its buttons stay above it, and 📎 🎤 ■ ➤ each take a tap.
- [ ] An iPhone: 🎤, then ✕ where ➤ stood; the 🗂️ sheet's six tabs fit without scrolling, a tap on its filter doesn't zoom the page, and Back closes it.
- [ ] A page added to the Home Screen: the status bar is the top bar's color.

## MIDI buttons run app actions (2026-12-26, midi-actions)

- [ ] `--midi-check` with a pedal: "· press" as it goes down, "· release" as it comes up.
- [ ] `/midi learn talk-hold`: hold the pedal and speak with a pause in the middle; it finishes as you let go, and the whole line is sent.
- [ ] Pull the pedal's cable while holding: the listen ends within a few seconds.
- [ ] `/midi learn line-down`: held, it scrolls on and stops at once on release, during a long reply too.
- [ ] `esc` on a pedal closes `/settings`, and leaves a shell approval pane open; the same with the terminal in the background.

## The Web UI's chat page: header, bar, ghost text and keyboard (2026-12-26, webui-chat-polish)

- [ ] The Browser window on the page: type straight after a click on the transcript, on its title bar, and after Cmd+Tab; each lands in the message box.
- [ ] Leave the Browser window with an address half typed and come back to it: the address box still has the keyboard and what was typed.
- [ ] The working directory under the menu reads from `~`; as the window narrows it loses whole folders at `/`, then goes, before the model's name is cut.
- [ ] Safari on an iPhone: 🗂️ 📎 🔈 🎤 at the left under the message box, the usage on its own row above them; no keyboard until the box is tapped.
- [ ] Safari on the Mac and on an iPhone: the ghost text stays on one row, in the theme's dim, and changes after each message; the conversation's name breaks the upper line cleanly.

## The fixes of the last-10 review (2026-12-26, review-fixes-2026-12-26)

- [ ] Safari with a Japanese or Chinese input method: the Enter that accepts a word sends nothing, in the message box, an `ask_user` answer, Ask the house, the shopping list's boxes and a memory's editor; the next Enter sends.
- [ ] Safari on the Mac: a line of the transcript clicked and another Shift+clicked selects between them; a letter typed after a click on it lands in the message box.
- [ ] An iPhone: the Favorites sheet clears the home bar at its foot, and Back closes it and the usage card without leaving the page.
- [ ] `esc` on a pedal leaves a yes/no question open (Clear the history?, unsaved changes), and still closes `/settings`.

## The fixes of the last-10 review (2026-12-27, review-fixes-2026-12-27)

- [ ] Safari on the Mac, the Home tab: Ctrl+click a tile, close the menu with Esc and click nothing else; a light changed elsewhere still changes its tile within two seconds.
- [ ] The same Ctrl+click on a Home tile, on a room's device and on a Shopping line opens no sheet; a plain long press still does.

## Small settings fixes (2026-12-29)

- [ ] `/downloads` while something downloads: the drive row names no drive ("models drive  ▰▰▱▱ … used · … free"), and its bar and the `‖ pause` button line up in iTerm2 and in Terminal.
- [ ] A new profile's toolbar shows ⚙️ 🛠️ 📊 │ 📣 🪄 🎓 │ 🪪 🦉 🙋 │ 🌐 📁 🔗 │ 💾 📱 🤗 │ and then the shell switches, with no gap where a Windows-only item is left out.
- [ ] Type `@`, pick a file with a space in its name: the line reads `@"a file with spaces.txt"`, and the model reads that file.

## The fixes of the last-15 review (2026-12-30, review-fixes-2026-12-29)

- [ ] `pwsh ./build.ps1 -TestOnly` is green: `MacTidyUpTests.OnMacOS_ThePdfWording_HasNoPrintToPdf` has new words here that Windows can't run.
- [ ] */settings › PDF engine* on `printer`, and *Docker servers* on and off: each says what a Mac lacks (no such printer, no GPU in Docker), never "needs Windows".
- [ ] A file whose name really holds quotes (`"a b".txt`) still opens by that name, and `@"my notes.txt"` and `"my notes.txt"` both find `my notes.txt`.

## The fixes of the last-15 review (2026-12-30, review-fixes-2026-12-30)

- [ ] `pwsh ./build.ps1 -TestOnly` is green, `SeatbeltLiveTests.TheTrustedFiles_HoldInAnyCasing_AndTheGitFolderStaysPut` run, not skipped.
- [ ] *Isolation* on, in a git folder: `mv .git g` and `mv ../<folder> ../other` are refused, and so are writes to `.MCP.json`, `.Claude/settings.json` and `.git/commondir`; `touch .` and a tar with a `./` entry work; a new `node_modules/x/AGENTS.md` can be written.
- [ ] The same: `git commit` and `npm install` still work.
- [ ] `/eventlog` on install.log, a summary of a window a few weeks back: it has entries, and its counts match a search of the same window.
- [ ] A share with an accent in its name (`Café`) already mounted in Finder: the app reads it under that mount and mounts nothing of its own.
- [ ] Terminal.app and iTerm2, Option as Meta: Ctrl+Option+X shows the splash. Ctrl+Option+Z twice puts the embedded model to sleep (💤, the memory freed), and the next message loads it; once only shows the offer, for two seconds.
- [ ] Ctrl+Option+Z held in the picture viewer counts as one press: only the offer shows. In the terminal a long hold may count as two and put it to sleep, as it reports no key-ups.
- [ ] *Embedded idle sleep* at 1: the lower rule counts `💤 00:59` down after a reply, and a double-click there starts the minute again.

## The fixes of the last-10 review (2026-12-31, review-fixes-2026-12-31)

- [ ] `pwsh ./build.ps1 -TestOnly`: the new `UncGuardTests` make a symlink where Windows makes a junction, and run on local outside folders.
- [ ] A readwrite `smb://` share with a read-only one listed in a folder of it, both mounted by the app: `unc_write`, `unc_put`, `unc_copy`, `unc_move` and `unc_delete`
  into the inner one, naming the outer (`share` outer, the path relative and as a full `smb://` one), are refused, and a file beside it is still written. The inner
  root's place under the mount (`UncAccess.PlaceOf`) was never run.
- [ ] The same through a symlink in the outer share that leads to the inner one's folder.
- [ ] `unc_copy` with `from` as `@name` on the mount: copied, and the audit line names the file without the sign.
- [ ] Ctrl+Alt+Z under `/claude` with the embedded model loaded: twice says it sleeps between two of the reply's words, and the reply goes on.
- [ ] `/webui`'s HTTPS tab, its link double-clicked while another copy of the app holds the address: nothing opens, one line says so.

## Browser downloads in the profile (2026-12-31)

- [ ] `pwsh ./build.ps1 -TestOnly`, and `NEONSIDEKICK_TEST_BROWSER_WINDOW=1` with `LiveBrowserDownloadTests` from a desktop session.
- [ ] A file downloaded in `/browser` lands in the profile's `downloads`, quarantined, and nothing in ~/Downloads; a second of the same name gets a number. macOS asks nothing about Downloads.
- [ ] A driven page (`browser-control`): a click that downloads names the file in the answer; one over *Web › Download max* is refused; Take over in the middle lets it finish.
- [ ] A page read in the headless browser that downloads: saved, and named in `web_fetch`'s answer.
- [ ] `/downloads purge`, `/browser clear downloads` and `/browser clear all` with *Delete to Trash* on: the files are in the Trash, a favorite and one still coming stay.
- [ ] `/browser downloads` opens the folder in Finder.

## The fixes of the last-10 review's second series (2027-01-01, review-fixes-2026-12-31b)

- [ ] `pwsh ./build.ps1 -TestOnly`.
- [ ] A driven page's (`browser-control`) download ended three ways: canceled on the Browser window's bar, canceled on `/downloads`, and over *Web › Download max*. Each time its
  `/downloads` row ends at once (canceled, or why), the page's answer comes, and no partial file stays in the profile's `downloads`.
- [ ] *Shell › Isolation* on: `git init` in an empty working directory fails, `git add` and `git commit` in a repository work; off, `git init` works (`docs/MAC.md` says so).
- [ ] The working directory set to the app's home through a symlink: `/tree` and `search_files` leave `downloads` out, and a full path there still reads.

## Small panes (2027-01-01, small-panes-2027-01-01)

- [ ] `pwsh ./build.ps1 -TestOnly`.
- [ ] *Embedded idle sleep* off: Ctrl+Option+Z twice at the idle line frees the model's memory (💤), and the next message loads it again. The same in the middle of a reply.
- [ ] The picture viewer: an older picture's title has no `(paused)`. F9 with the mouse over the window takes the **<** and **>** buttons away at once; F9, Esc or a picture opened from a pane brings them back.
- [ ] `/youtube`: missing lengths fill in while it's open. Option+A takes a link, words and Enter alone; ✓, ↺ and ✕ in the title row are one cell wide in Terminal.app and iTerm2.
- [ ] `/queue` over a running reply: a message edited and moved with Shift+↑/↓ goes out in the new order with the new text.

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
