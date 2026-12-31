namespace NeonSidekick.UI;

/// <summary>
/// The key contract, in one place: <b>ESC cancels or backs out and never quits.</b> No single key quits: <c>/exit</c>,
/// Ctrl+C twice within two seconds at an idle line (<see cref="IsInterrupt"/>, since 2026-09-17)
/// and the app token (Ctrl+Break) do. The factories exist so tests and the input line build the
/// same <see cref="ConsoleKeyInfo"/> shapes.
/// </summary>
public static class Keys
{
    /// <summary>ESC: stop the speech, clear the line, cancel the turn, back out of a menu.</summary>
    public static bool IsCancel(ConsoleKeyInfo key) => key.Key == ConsoleKey.Escape;

    /// <summary>
    /// Ctrl+C: copy the line's selection, else stop the speech, else cancel the turn, else back out
    /// of a menu — and at an idle line with nothing to do, twice to exit, never once. Control held,
    /// Alt not (Ctrl+Alt+C is AltGr+C, a character on some layouts), Shift not looked at, and no
    /// character but the console's own ETX (<c>'\x03'</c>; a test <see cref="Ctrl"/> builds <c>'\0'</c>):
    /// a key that types a character is never the chord — Spectre's test input marks every
    /// upper-case letter with Control, and a typed "C" must stay a "C".
    /// </summary>
    public static bool IsInterrupt(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.C
        && key.KeyChar is '\0' or '\x03'
        && (key.Modifiers & ConsoleModifiers.Control) != 0
        && (key.Modifiers & ConsoleModifiers.Alt) == 0;

    /// <summary>
    /// Ctrl+Enter: a line break typed into the chat line's draft, never a send (2026-09-22, the
    /// user's call). The console reports it as Enter with Control held (the character is the LF the
    /// record carries, not looked at); a plain Enter sends. The type-ahead under a reply
    /// (<see cref="KeySource"/>) ends a line only on a plain Enter for the same reason, and a field
    /// that is not multi-line (a settings slot) takes Ctrl+Enter as Enter.
    /// Shift+Enter too since 2026-12-06 (the user's ask; the Web UI's box already worked so). A Mac
    /// terminal sends Shift+Enter as a plain Return, so there it still sends and Ctrl+Enter stays the line break.
    /// </summary>
    public static bool IsLineBreak(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.Enter && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Shift)) != 0;

    /// <summary>
    /// Ctrl+O: every tool run in the transcript unfolded, or folded again (2026-09-22, the user's
    /// ask) — on the idle line and under a reply. <see cref="IsInterrupt"/>'s shape: Control held,
    /// Alt not, and no character but the console's own SI (<c>'\x0f'</c>; a test <see cref="Ctrl"/>
    /// builds <c>'\0'</c>), so a typed "O" stays an "O".
    /// </summary>
    public static bool IsToolToggle(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.O
        && key.KeyChar is '\0' or '\x0f'
        && (key.Modifiers & ConsoleModifiers.Control) != 0
        && (key.Modifiers & ConsoleModifiers.Alt) == 0;

    /// <summary>
    /// Ctrl+Up/Down, or Alt (Option) with them, and no Shift: a message jump (2026-11-01; one home since 2026-11-02, the review), read by
    /// the line's editor and by <c>/find</c>. With Shift the chord stays the selecting row move.
    /// </summary>
    public static bool IsMessageJump(ConsoleKeyInfo key) =>
        key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow
        && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) != 0
        && (key.Modifiers & ConsoleModifiers.Shift) == 0;

    /// <summary>Ctrl+O as the console delivers it: the SI character with the key and Control.</summary>
    public static ConsoleKeyInfo CtrlO => new('\x0f', ConsoleKey.O, false, false, true);

    /// <summary>Ctrl+E as the console delivers it: the ENQ character with the key and Control (<c>/explore</c>, <see cref="ShortcutLine"/>).</summary>
    public static ConsoleKeyInfo CtrlE => new('\x05', ConsoleKey.E, false, false, true);

    /// <summary>Ctrl+F as the console delivers it: the ACK character with the key and Control (<c>/find</c> since 2026-10-18).</summary>
    public static ConsoleKeyInfo CtrlF => new('\x06', ConsoleKey.F, false, false, true);

    /// <summary>Ctrl+H as the console delivers it: the BS character with the H key (never Backspace) and Control (<c>/help</c>).</summary>
    public static ConsoleKeyInfo CtrlH => new('\x08', ConsoleKey.H, false, false, true);

    /// <summary>Ctrl+P as the console delivers it: the DLE character with the key and Control (<c>/profile</c>).</summary>
    public static ConsoleKeyInfo CtrlP => new('\x10', ConsoleKey.P, false, false, true);

    /// <summary>Ctrl+U as the console delivers it: the NAK character with the key and Control (<c>/usage</c>).</summary>
    public static ConsoleKeyInfo CtrlU => new('\x15', ConsoleKey.U, false, false, true);

    /// <summary>Ctrl+M as the console delivers it: the CR character with the M key (never Enter) and Control (<c>/model</c>).</summary>
    public static ConsoleKeyInfo CtrlM => new('\r', ConsoleKey.M, false, false, true);

    /// <summary>Ctrl+R as the console delivers it: the DC2 character with the key and Control (<c>/reasoning</c>).</summary>
    public static ConsoleKeyInfo CtrlR => new('\x12', ConsoleKey.R, false, false, true);

    /// <summary>Ctrl+S as the console delivers it: the DC3 character with the key and Control (<c>/server</c>).</summary>
    public static ConsoleKeyInfo CtrlS => new('\x13', ConsoleKey.S, false, false, true);

    /// <summary>Ctrl+B as the console delivers it: the STX character with the key and Control (<c>/browser</c>, 2026-10-18).</summary>
    public static ConsoleKeyInfo CtrlB => new('\x02', ConsoleKey.B, false, false, true);

    /// <summary>Ctrl+N as the console delivers it: the SO character with the key and Control (<c>/rename</c>, 2026-10-18).</summary>
    public static ConsoleKeyInfo CtrlN => new('\x0e', ConsoleKey.N, false, false, true);

    /// <summary>Ctrl+W as the console delivers it: the ETB character with the key and Control (<c>/webui browser</c>, 2026-10-18).</summary>
    public static ConsoleKeyInfo CtrlW => new('\x17', ConsoleKey.W, false, false, true);

    /// <summary>Ctrl+T as the console delivers it: the DC4 character with the key and Control (<c>/tools</c> since 2026-10-18).</summary>
    public static ConsoleKeyInfo CtrlT => new('\x14', ConsoleKey.T, false, false, true);

    /// <summary>Ctrl+/ as the console delivers it on a US layout: no character, the Oem2 key with Control (<c>/settings</c>).</summary>
    public static ConsoleKeyInfo CtrlSlash => new('\0', ConsoleKey.Oem2, false, false, true);

    /// <summary>Ctrl+. as the console delivers it: no character, the OemPeriod key with Control (<c>/terminal</c> from 2026-10-03, <c>/code</c> since 2026-12-13).</summary>
    public static ConsoleKeyInfo CtrlPeriod => new('\0', ConsoleKey.OemPeriod, false, false, true);

    /// <summary>
    /// The chat line's command chords (2026-09-30, the user's ask): Ctrl+Alt+C is <c>/clear</c>, Ctrl+Alt+N <c>/new</c> and
    /// Ctrl+Alt+S <c>/splash</c> — at the idle line and under a reply, run as the typed command would be. The user asked for
    /// Ctrl+Shift first; Windows Terminal keeps Ctrl+Shift+N (a new window) and Ctrl+Shift+C (its copy) by default, and leaves
    /// Ctrl+Alt with these letters alone, so all three moved to Ctrl+Alt. Control and Alt held, Shift not, and no character but
    /// the console's own control one for the letter (ETX, SO, DC3; a test builds <c>'\0'</c>): AltGr is Ctrl+Alt, and an AltGr
    /// key that types a character (ć, ń, ś on some layouts) stays that character. Null for every other key.
    /// Eleven more came later on 2026-09-30 (the user's ask), each its bare command as typed: Ctrl+Alt+T <c>/tools</c>, K
    /// <c>/skills</c>, P <c>/profile</c>, Y <c>/sys</c> (plain Ctrl+Y from 2026-10-03 until 2026-11-07, below), G <c>/usage</c>, E <c>/perfbar</c> (the performance bar shown or hidden),
    /// M <c>/memory</c>, D <c>/mcp</c>, L <c>/cmdlist</c>, O <c>/police</c> (the Shell police page; <c>/tools shell allowed</c> and <c>/tools shell police</c> since 2026-10-09, the words folded under the shell's switch) and B <c>/toolbar</c> (the
    /// toolbar shown or hidden). Under a reply each goes where its typed line would: a pane over the reply, <c>/perfbar</c> and
    /// <c>/toolbar</c> at once, <c>/profile</c> left for the idle line. Their control characters (DC4, VT, DLE, EM, BEL, ENQ, CR,
    /// EOT, FF, SI, STX) count as no character, as ETX does for C; an AltGr key that types one (€ on AltGr+E, ł, ó) is still
    /// that character.
    /// Ctrl+Alt+H <c>/help</c> came on 2026-10-01 (the user's ask), its BS (<c>'\x08'</c>) no character as the others' are.
    /// In a pane too since 2026-10-01 (the user's ask: "operate the same there as everywhere"): every pane reader hands the
    /// chord to <see cref="ScreenPane.Chord"/>, which closes the stack for the screen to run it, or toggles the bar in place
    /// (<c>/perfbar</c>, <c>/toolbar</c>), or ignores it under a tool's question.
    /// Ctrl+E <c>/explore</c> came later on 2026-10-01 (the user's ask), the first plain-Ctrl chord: Control held, Alt and Shift
    /// not, and no character but the console's own ENQ (<c>'\x05'</c>; a test <see cref="Ctrl"/> builds <c>'\0'</c>) — the
    /// <see cref="IsToolToggle"/> shape, so a typed "E" stays an "E" and Ctrl+Alt+E is still <c>/perfbar</c> (until Ctrl+F took it, below).
    /// Ctrl+M <c>/model</c>, Ctrl+R <c>/reasoning</c> and Ctrl+S <c>/server</c> came later still that day (the user's ask), the
    /// three pickers, in the same shape: their CR, DC2 and DC3 count as no character. Ctrl+M's CR rides on
    /// <see cref="ConsoleKey.M"/>, never on <see cref="ConsoleKey.Enter"/> (the console reports the key, as for Ctrl+Alt+M), so it
    /// never sends the line; Ctrl+Alt+M and Ctrl+Alt+S are still <c>/memory</c> and <c>/splash</c>.
    /// Later still on 2026-10-01 (the user's ask) <c>/help</c>, <c>/profile</c> and <c>/usage</c> moved to plain Ctrl+H, P and U,
    /// and Ctrl+Alt+H, P and G went: their BS, DLE and NAK count as no character. Ctrl+H's BS rides on <see cref="ConsoleKey.H"/>;
    /// Backspace is its own key, never <see cref="ConsoleKey.H"/>, so the two do not meet.
    /// Later still on 2026-10-01 (the user's ask) <c>/splash</c> moved to Ctrl+Alt+P, free since <c>/profile</c> left it, and
    /// <c>/skills</c> to Ctrl+Alt+S, so Ctrl+Alt+K went; P's DLE counts as no character as S's DC3 does. And Ctrl+/ is
    /// <c>/settings</c> (the user asked for Ctrl+Alt+/ first, then plain Ctrl+/), Ctrl+E's shape on <see cref="ConsoleKey.Oem2"/>:
    /// the console reports it with no character (US's <c>'\x1f'</c> counts too, should one send it), and a typed "/" carries its
    /// character, so it stays a "/" and the slash list still opens. Oem2 is the "/" key of a US layout; elsewhere it is
    /// whatever key sits there (# on a German one), since a "/" that needs Shift cannot be told from Ctrl+Shift.
    /// On 2026-10-12 (the user's ask) <c>/homebar</c> is plain Ctrl+W (Ctrl+Alt+W for a few hours before): its ETB counts as no
    /// character. Windows Terminal closes a pane on Ctrl+Shift+W, not Ctrl+W, and macOS's Terminal closes a window on Cmd+W.
    /// Later still on 2026-10-01 (the user's ask) <c>/toolbar</c> moved to plain Ctrl+T and <c>/perfbar</c> to Ctrl+F, and Ctrl+Alt+B
    /// and Ctrl+Alt+E went: their DC4 and ACK count as no character. Ctrl+Alt+T is still <c>/tools</c>.
    /// Later still on 2026-10-01 (the user's ask) Ctrl+Alt+H is <c>/header</c>, free since <c>/help</c> left it for Ctrl+H: <c>Show
    /// header</c> flipped, at the next wipe; its BS counts as no character, as it did for <c>/help</c>.
    /// On 2026-10-02 (the user's ask) three windows outside the terminal: Ctrl+Alt+G <c>/log</c> (the log window; G free since
    /// <c>/usage</c> left it), Ctrl+Alt+U <c>/comfy view</c> (the picture viewer) and Ctrl+Alt+V <c>/camera live</c> (the camera's
    /// live view) — the first lines with a word after the command, run as typed. Their BEL, NAK and SYN count as no character;
    /// an AltGr key that types one (@ on AltGr+V, € on AltGr+U on some layouts) stays that character. Ctrl+Alt+V was never
    /// the line's paste (Ctrl+V or Alt+V, one of the two). Later on 2026-10-02 (the user's ask) each closes its window when it
    /// is open (<c>ChatScreen.CloseByChord</c>); the typed command still opens it or brings it forward.
    /// On 2026-10-03 (the user's ask) <c>/sys</c> moved to plain Ctrl+Y and Ctrl+Alt+Y went: its EM counts as no character (plain Ctrl+Y freed
    /// on 2026-11-07, and <c>/sessions</c> there since 2026-11-08, below).
    /// Later on 2026-10-03 (the user's ask) Ctrl+Alt+E is <c>/sessions</c>, free since <c>/perfbar</c> left it for Ctrl+F: its ENQ
    /// counts as no character, and an AltGr+E that types € is still €. Under a reply it opens the list over the reply, as the
    /// typed line does.
    /// Later still on 2026-10-03 (the user's ask, Ctrl+. chosen over Ctrl+Shift+.) Ctrl+. is <c>/terminal</c>, Ctrl+/'s shape on
    /// <see cref="ConsoleKey.OemPeriod"/>: "." has no control character, so the console reports the key with none, and a typed
    /// "." carries its character and stays a ".". OemPeriod is the "." key of a US layout and of most others; Shift, Alt and
    /// Ctrl+Alt are no chord.
    /// On 2026-10-04 (the user's ask) Ctrl+Z is <c>/theme</c>, the theme picker: its SUB counts as no character. Nothing in the
    /// app used Ctrl+Z (the line had no undo then; it has since 2026-11-29, below), and the app's windows handed it back to the terminal.
    /// On 2026-10-05 (the user's pick, the Ctrl+Alt letters running low) the bare F-keys became a chord space of their own: F9
    /// <c>/camera snap</c> and F10 <c>/screen</c>, no modifier held and no character (an F-key types none). Both came off the
    /// push-to-talk key's list that day (<c>SettingsMenu.PushToTalkKeys</c>), so a key means one thing everywhere. Neither runs
    /// in place: in a pane the pane closes and the screen runs it, and under a reply both wait for the idle line, as typed.
    /// Later on 2026-10-05 (the user's ask): Ctrl+Alt+R the bare <c>/rename</c> (the rename box; the chord the NVIDIA overlay held until
    /// the user freed it on 2026-10-04), Ctrl+Q <c>/queue</c> (the queue pane; the key that quit once, a plain key since) and
    /// Ctrl+Alt+Q <c>/queue clear</c>. AltGr+Q (a German layout's <c>@</c>) brings its character, so it types as before.
    /// On 2026-10-07 (the user's picks) three chords a Mac terminal cannot send got Mac-only stand-ins: Ctrl+. sends a bare ".", so
    /// Ctrl+] (GS) is <c>/terminal</c> there; Ctrl+M sends CR, which is Enter, so Ctrl+D (EOT; nothing in the app used it) is
    /// <c>/model</c>; Ctrl+Alt+M sends ESC CR, Alt+Enter, so Ctrl+Option+A (ESC SOH) is <c>/memory</c> — plain Ctrl+A stays the
    /// line's select-all. Windows' chords are unchanged and these are not Windows' (each arm is guarded).
    /// On 2026-10-11 (the user's ask: a key to carry a stopped <c>/botchat</c> on, or to stop the servers it left, without typing)
    /// Ctrl+Alt+B is <c>/botchat --resume</c> and Ctrl+Alt+K <c>/botchat --kill</c>, both free since <c>/toolbar</c> and
    /// <c>/skills</c> left them: their STX and VT count as no character. Under a running chat Ctrl+Alt+B ends it in one press
    /// (<c>ChatScreen.RequestBotEnd</c>, the chord alone; the typed line still waits), and Ctrl+Alt+K waits for the chat's end, as typed.
    /// On 2026-10-12 (the user's ask) <c>/log</c> moved to plain Ctrl+G and Ctrl+Alt+G went: its BEL counts as no character, as it
    /// did there. Nothing in the app used Ctrl+G; Windows Terminal leaves it alone, and macOS's Terminal sends BEL, which this reads.
    /// On 2026-10-13 (the user's pick) Ctrl+Alt+W is <c>/prompts</c>, the saved prompts' pane, free since <c>/homebar</c> moved to Ctrl+W:
    /// its ETB counts as no character. A chord keeps the draft, so the pane's save draft has it.
    /// On 2026-10-18 (the user's picks, the map rearranged so the most-used commands sit on the shortest chords) every chord that
    /// only showed or hid a bar went, the commands staying: Ctrl+F (<c>/perfbar</c>), Ctrl+T (<c>/toolbar</c>), Ctrl+W (<c>/homebar</c>)
    /// and Ctrl+Alt+H (<c>/header</c>). Plain Ctrl+B is <c>/browser</c> (the Browser window on its home page, closed again by a second
    /// press: <c>ChatScreen.CloseByChord</c>), Ctrl+F <c>/find</c> (Ctrl+Shift+F until then; the Ctrl+Shift arm went with it, so Windows
    /// Terminal's own find has its chord back), Ctrl+N <c>/rename</c> (Ctrl+Alt+R until then), Ctrl+T <c>/tools</c> (Ctrl+Alt+T until
    /// then) and Ctrl+W <c>/webui browser</c> (the Web UI on this PC, signed in). Ctrl+Alt+P is <c>/prompts</c> (Ctrl+Alt+W until then),
    /// Ctrl+Alt+T <c>/tools shell allowed</c> (Ctrl+Alt+L until then; free since 2026-12-01, with O), Ctrl+Alt+W <c>/webui</c> (its pane), Ctrl+Alt+Y <c>/sessions</c>
    /// (Ctrl+Alt+E until then) and Ctrl+Alt+Z <c>/splash</c> (Ctrl+Alt+P until then); Ctrl+Alt+E, H, L and R are free (E and H taken again
    /// on 2026-11-29, below). Their STX, ACK,
    /// SO, DC4, ETB, DLE, EM and SUB count as no character, and an AltGr key that types one (ż on AltGr+Z, € on AltGr+E) is still that
    /// character. A freed chord does nothing and says nothing (the user's pick): the editor types no control character.
    /// On 2026-11-07 (the user's pick) plain Ctrl+Y went with the bare <c>/sys</c>, whose pane's tabs moved to <c>/usage</c> (Ctrl+U): its EM
    /// counts as no character, and the chord did nothing until the next day.
    /// On 2026-11-08 (the user's pick) <c>/sessions</c> moved to plain Ctrl+Y and Ctrl+Alt+Y went: the EM counts as no character on both, so
    /// Ctrl+Alt+Y does nothing and says nothing, as every freed chord does. Under a reply it opens the list over the reply, as before.
    /// On 2026-11-29 (the user's pick) Ctrl+Z and Ctrl+Y are the input line's undo and redo (<see cref="LineUndo"/>), so neither is a
    /// chord any more: <c>/sessions</c> moved back to Ctrl+Alt+E and <c>/theme</c> to Ctrl+Alt+H, both free since 2026-10-18. Their ENQ
    /// and BS count as no character, and an AltGr+E that types € is still €. On a Mac, ESC ENQ and ESC BS reach them with Option as
    /// Meta; Ctrl+Option+Delete sends ESC BS too, so it opens <c>/theme</c> there. Ctrl+Alt+Y stays free.
    /// On 2026-11-30 (the user's ask) Ctrl+Alt+L, free since 2026-10-18 (a RegisterHotKey probe found it free globally that day), is
    /// <c>/learn</c>: a background learning turn on the last turn, as typed. Its FF counts as no character, so an AltGr+L that types ł is
    /// still ł; Ctrl+L alone stays the reflection's cancel (<see cref="IsLearnCancel"/>). On a Mac, ESC FF reaches it with Option as Meta.
    /// On 2026-12-18 (the user's ask) Ctrl+Alt+F, never used before (a RegisterHotKey probe found it free globally that day), is
    /// <c>/favorites</c>. Its ACK counts as no character, so an AltGr+F that types [ is still [; plain Ctrl+F stays <c>/find</c>. On a Mac,
    /// ESC ACK reaches it with Option as Meta.
    /// On 2026-12-14 (the user's ask) Ctrl+Alt+Q is <c>/queue send</c>, the queue pane's ➤ send, in place of <c>/queue clear</c>: clearing
    /// is left to the pane's <c>x</c> and the typed <c>/queue clear</c>, with no chord. Its DC1 still counts as no character.
    /// On 2026-12-30 (the user's ask) Ctrl+Alt+X is <c>/splash</c> and Ctrl+Alt+Z the kill switch (<see cref="IsKillSwitch"/>), the two swapped. Its CAN
    /// counts as no character, so an AltGr+X that types ź is still ź.
    /// </summary>
    public static string? ShortcutLine(ConsoleKeyInfo key)
    {
        var held = key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift);
        if (held == 0)
        {
            return (key.Key, key.KeyChar) switch
            {
                (ConsoleKey.F9, '\0') => "/camera snap",
                (ConsoleKey.F10, '\0') => "/screen",
                _ => null,
            };
        }

        if (held == ConsoleModifiers.Control)
        {
            return (key.Key, key.KeyChar) switch
            {
                (ConsoleKey.B, '\0' or '\x02') => "/browser",   // 2026-10-18, the user's pick (free until then)
                (ConsoleKey.E, '\0' or '\x05') => "/explore",
                (ConsoleKey.F, '\0' or '\x06') => "/find",   // 2026-10-18, the user's pick (Ctrl+Shift+F until then; /perfbar before)
                (ConsoleKey.G, '\0' or '\x07') => "/log",   // 2026-10-12, the user's pick (Ctrl+Alt+G until then)
                (ConsoleKey.H, '\0' or '\x08') => "/help",
                (ConsoleKey.M, '\0' or '\r') => "/model",
                (ConsoleKey.N, '\0' or '\x0e') => "/rename",   // 2026-10-18, the user's pick (Ctrl+Alt+R until then)
                (ConsoleKey.P, '\0' or '\x10') => "/profile",
                (ConsoleKey.Q, '\0' or '\x11') => "/queue",
                (ConsoleKey.R, '\0' or '\x12') => "/reasoning",
                (ConsoleKey.S, '\0' or '\x13') => "/server",
                (ConsoleKey.T, '\0' or '\x14') => "/tools",   // 2026-10-18, the user's pick (Ctrl+Alt+T until then; /toolbar before)
                (ConsoleKey.U, '\0' or '\x15') => "/usage",
                (ConsoleKey.W, '\0' or '\x17') => "/webui browser",   // 2026-10-18, the user's pick (/homebar until then)
                // Ctrl+Y and Ctrl+Z are the line's redo and undo since 2026-11-29 (the user's pick): /sessions and /theme moved to Ctrl+Alt+E and H.
                (ConsoleKey.Oem2, '\0' or '\x1f') => "/settings",
                (ConsoleKey.OemPeriod, '\0') => "/code",   // 2026-12-13, the user's pick (/terminal until then, now Ctrl+Alt+.)
                (ConsoleKey.Oem6, '\0' or '\x1d') when OperatingSystem.IsMacOS() => "/terminal",
                (ConsoleKey.D, '\0' or '\x04') when OperatingSystem.IsMacOS() => "/model",
                _ => null,
            };
        }

        if (held != (ConsoleModifiers.Control | ConsoleModifiers.Alt))
        {
            return null;
        }

        return (key.Key, key.KeyChar) switch
        {
            (ConsoleKey.OemPeriod, '\0') => "/terminal",   // 2026-12-13, the user's pick (Ctrl+. until then); an AltGr+. that types a character types it
            (ConsoleKey.B, '\0' or '\x02') => App.BotChat.ResumeLine,
            (ConsoleKey.C, '\0' or '\x03') => "/clear",
            (ConsoleKey.K, '\0' or '\x0b') => App.BotChat.KillLine,
            (ConsoleKey.L, '\0' or '\x0c') => "/learn",   // 2026-11-30, the user's ask (free since 2026-10-18)
            (ConsoleKey.N, '\0' or '\x0e') => "/new",
            (ConsoleKey.P, '\0' or '\x10') => "/prompts",   // 2026-10-18, the user's pick (Ctrl+Alt+W until then; /splash before)
            (ConsoleKey.Q, '\0' or '\x11') => "/queue send",   // 2026-12-14, the user's ask (/queue clear until then)
            // Ctrl+Alt+T was /tools shell allowed from 2026-10-18 and Ctrl+Alt+O /tools shell police until 2026-12-01 (the user's pick: the
            // toolbar's shell items land on their rows in Tools › Core › Shell, and /tools shell allowed|police went): both free since.
            (ConsoleKey.S, '\0' or '\x13') => "/skills",
            (ConsoleKey.M, '\0' or '\r') => "/memory",
            (ConsoleKey.D, '\0' or '\x04') => "/mcp",
            (ConsoleKey.E, '\0' or '\x05') => App.SlashCommands.SessionsWord,   // 2026-11-29, the user's pick (plain Ctrl+Y until then)
            (ConsoleKey.F, '\0' or '\x06') => Favorites.FavoritesCommand.Word,   // 2026-12-18, the user's ask
            (ConsoleKey.H, '\0' or '\x08') => "/theme",   // 2026-11-29, the user's pick (plain Ctrl+Z until then)
            (ConsoleKey.U, '\0' or '\x15') => "/comfy view",
            (ConsoleKey.V, '\0' or '\x16') => "/camera live",
            (ConsoleKey.W, '\0' or '\x17') => "/webui",   // 2026-10-18, the user's pick (/prompts until then)
            // Ctrl+Alt+Y was /sessions from 2026-10-18 until 2026-11-08 (the user's pick): freed for plain Ctrl+Y, and still free since
            // 2026-11-29, when /sessions moved to Ctrl+Alt+E.
            (ConsoleKey.X, '\0' or '\x18') => "/splash",   // 2026-12-30, the user's ask (Ctrl+Alt+Z until then, the kill switch's now)
            (ConsoleKey.A, '\0' or '\x01') when OperatingSystem.IsMacOS() => "/memory",
            _ => null,
        };
    }

    /// <summary>
    /// Ctrl+Alt+Z, the embedded model's kill switch (2026-10-01, the user's ask: "immediately unload an embedded model if one
    /// is loaded", nothing with any other server; Ctrl+Alt+X until 2026-12-30, which is <c>/splash</c> now: the user's pick). A chord with no command, so never a <see cref="ShortcutLine"/>: the chord
    /// lines run through the dispatch, the mid-turn hook and the panes as typed commands, and a spinner's watch holds them for
    /// the idle line — a kill switch cannot wait for any of that. <see cref="KeySource.KillSwitch"/> spends it wherever the
    /// key is read instead. <see cref="ShortcutLine"/>'s shape: Control and Alt held, Shift not, and no character but the
    /// console's own SUB (<c>'\x1a'</c>; a test builds <c>'\0'</c>), so an AltGr+Z that types ż stays that character.
    /// Every press is spent on the hook: the screen's puts the model to sleep on one and unloads it for good on two in a row (2026-12-30, the user's
    /// ask; one only armed it from later on 2026-10-01 until then). A held key is one press (<see cref="HeldChord"/>).
    /// </summary>
    public static bool IsKillSwitch(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.Z
        && key.KeyChar is '\0' or '\x1a'
        && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) == (ConsoleModifiers.Control | ConsoleModifiers.Alt);

    /// <summary>
    /// Ctrl+L, the background learning's cancel (2026-10-04, the user's ask: "cancels a running background learning turn") — what a
    /// double-click on the lower rule's 🧠 does, from the keyboard. A chord with no command, so never a <see cref="ShortcutLine"/>:
    /// <see cref="KeySource.LearnCancel"/> spends it wherever the key is read, <see cref="IsKillSwitch"/>'s way, so it never waits
    /// for a reply or a pane and a pane stays open. Control held, Alt and Shift not (Ctrl+Alt+L was the allowed-commands list until 2026-10-18, free then, and
    /// <c>/learn</c> since 2026-11-30, which starts one), and no
    /// character but the console's own FF (<c>'\x0c'</c>; a test <see cref="Ctrl"/> builds <c>'\0'</c>), so a typed "L" stays an "L".
    /// One press: a cancelled reflection costs nothing to start again (<c>/learn</c>).
    /// </summary>
    public static bool IsLearnCancel(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.L
        && key.KeyChar is '\0' or '\x0c'
        && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) == ConsoleModifiers.Control;

    /// <summary>Ctrl+L as the console delivers it: the FF character with the key and Control (the background learning's cancel).</summary>
    public static ConsoleKeyInfo CtrlL => new('\x0c', ConsoleKey.L, false, false, true);

    /// <summary>
    /// Ctrl+J, the emoji picker (2026-10-12, the user's ask): what a click on the draft row's ☺ does, from the keyboard — the chat
    /// line's read ends as <see cref="InputResult.EmojiButton"/> and the pick lands at the cursor. A chord with no command, so never a
    /// <see cref="ShortcutLine"/>: the chat line's editor reads it, as the button takes clicks, at the idle line and on a reply's live
    /// row (2026-12-05: the watcher opens the picker over the reply, <see cref="EditOutcome.EmojiPick"/>); a pane's own editor leaves it be. <see cref="IsLearnCancel"/>'s shape: Control held, Alt and Shift not, and no character but the
    /// console's own LF (<c>'\n'</c>; a test <see cref="Ctrl"/> builds <c>'\0'</c>), on <see cref="ConsoleKey.J"/> — Ctrl+Enter's LF
    /// rides on <see cref="ConsoleKey.Enter"/>, so the line break is untouched. On a Mac a terminal sends Ctrl+J as the very LF byte
    /// Ctrl+Enter sends, which <see cref="VtInputParser"/> reads as the line break: there the chord stays the line break.
    /// </summary>
    public static bool IsEmojiPicker(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.J
        && key.KeyChar is '\0' or '\n'
        && (key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) == ConsoleModifiers.Control;

    /// <summary>Ctrl+J as the console delivers it: the LF character with the J key (never Enter) and Control (the emoji picker).</summary>
    public static ConsoleKeyInfo CtrlJ => new('\n', ConsoleKey.J, false, false, true);

    /// <summary>Ctrl+Alt+C, Ctrl+Alt+N and Ctrl+Alt+S as a US layout delivers them: no character, the key with Control and Alt.</summary>
    public static ConsoleKeyInfo CtrlAltC => new('\0', ConsoleKey.C, false, true, true);

    public static ConsoleKeyInfo CtrlAltN => new('\0', ConsoleKey.N, false, true, true);

    public static ConsoleKeyInfo CtrlAltS => new('\0', ConsoleKey.S, false, true, true);

    /// <summary>The Ctrl+Alt chord for <paramref name="key"/> as a US layout delivers it (later on 2026-09-30): no character, Control and Alt.</summary>
    public static ConsoleKeyInfo CtrlAlt(ConsoleKey key) => new('\0', key, false, true, true);

    /// <summary>A plain Enter (or Alt+Enter): the key that sends a line and ends a type-ahead line; Ctrl+Enter and Shift+Enter are <see cref="IsLineBreak"/> (2026-12-06).</summary>
    public static bool IsSend(ConsoleKeyInfo key) => key.Key == ConsoleKey.Enter && !IsLineBreak(key);

    /// <summary>A printable character with no <see cref="ConsoleKey"/> (what a pasted or typed glyph looks like).</summary>
    public static ConsoleKeyInfo Char(char c) => new(c, ConsoleKey.None, false, false, false);

    /// <summary>A bare special key.</summary>
    public static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);

    /// <summary>A key with Control held.</summary>
    public static ConsoleKeyInfo Ctrl(ConsoleKey key) => new('\0', key, false, false, true);

    /// <summary>
    /// <paramref name="c"/> typed with Alt (2026-12-09, Item #11: a pane that filters or finds presses its buttons with Alt+letter), its
    /// <see cref="ConsoleKey"/> the letter's or digit's as Windows sends it.
    /// </summary>
    public static ConsoleKeyInfo Alt(char c)
    {
        char lower = char.ToLowerInvariant(c);
        var key = lower is >= 'a' and <= 'z' ? ConsoleKey.A + (lower - 'a') : lower is >= '0' and <= '9' ? ConsoleKey.D0 + (lower - '0') : ConsoleKey.None;
        return new(c, key, false, true, false);
    }

    /// <summary>A key with Shift held (Shift+arrow extends the input line's selection).</summary>
    public static ConsoleKeyInfo Shift(ConsoleKey key) => new('\0', key, true, false, false);

    public static ConsoleKeyInfo Enter => Key(ConsoleKey.Enter);

    /// <summary>Ctrl+Enter as the console delivers it: the LF character with the key and Control (a line break in the draft).</summary>
    public static ConsoleKeyInfo CtrlEnter => new('\n', ConsoleKey.Enter, false, false, true);

    /// <summary>Shift+Enter as the console delivers it: the CR character with the key and Shift (a line break in the draft since 2026-12-06).</summary>
    public static ConsoleKeyInfo ShiftEnter => new('\r', ConsoleKey.Enter, true, false, false);
    public static ConsoleKeyInfo Escape => Key(ConsoleKey.Escape);
    public static ConsoleKeyInfo Backspace => Key(ConsoleKey.Backspace);
    public static ConsoleKeyInfo Delete => Key(ConsoleKey.Delete);
    public static ConsoleKeyInfo Left => Key(ConsoleKey.LeftArrow);
    public static ConsoleKeyInfo Right => Key(ConsoleKey.RightArrow);
    public static ConsoleKeyInfo Up => Key(ConsoleKey.UpArrow);
    public static ConsoleKeyInfo Down => Key(ConsoleKey.DownArrow);
    public static ConsoleKeyInfo Home => Key(ConsoleKey.Home);
    public static ConsoleKeyInfo End => Key(ConsoleKey.End);
    public static ConsoleKeyInfo PageUp => Key(ConsoleKey.PageUp);
    public static ConsoleKeyInfo PageDown => Key(ConsoleKey.PageDown);

    /// <summary>The default push-to-talk key, as a terminal delivers it: no character.</summary>
    public static ConsoleKeyInfo F4 => Key(ConsoleKey.F4);

    /// <summary>Ctrl+C as the console delivers it: the ETX character with the key and Control.</summary>
    public static ConsoleKeyInfo CtrlC => new('\x03', ConsoleKey.C, false, false, true);

    /// <summary>Tab, as a terminal delivers it: the tab character with the key (the info pane's next tab).</summary>
    public static ConsoleKeyInfo Tab => new('\t', ConsoleKey.Tab, false, false, false);

    /// <summary>Shift+Tab (the info pane's previous tab).</summary>
    public static ConsoleKeyInfo ShiftTab => new('\t', ConsoleKey.Tab, true, false, false);
}
