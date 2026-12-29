using NeonSidekick.App;
using NeonSidekick.Hotkeys;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/keycheck</c>'s pure part (2026-10-04): the labels parsed, the chords chosen from the Keys tab, the report and its wording.</summary>
public class KeyCheckTests
{
    private static KeyChord Ctrl(ConsoleKey key) => new(true, false, false, key);

    private static KeyChord CtrlAlt(ConsoleKey key) => new(true, true, false, key);

    [Theory]
    [InlineData("Ctrl+Alt+M", true, true, false, ConsoleKey.M)]
    [InlineData("ctrl+alt+x", true, true, false, ConsoleKey.X)]
    [InlineData("Ctrl+.", true, false, false, ConsoleKey.OemPeriod)]
    [InlineData("Ctrl+/", true, false, false, ConsoleKey.Oem2)]
    [InlineData("Ctrl+Home", true, false, false, ConsoleKey.Home)]
    [InlineData("Ctrl+End", true, false, false, ConsoleKey.End)]
    [InlineData("Ctrl+Enter", true, false, false, ConsoleKey.Enter)]
    [InlineData("Alt+V", false, true, false, ConsoleKey.V)]
    [InlineData("Shift+F10", false, false, true, ConsoleKey.F10)]
    [InlineData("F4", false, false, false, ConsoleKey.F4)]
    [InlineData("F24", false, false, false, ConsoleKey.F24)]
    [InlineData("Ctrl+1", true, false, false, ConsoleKey.D1)]
    public void TryParse_TheKeysTabsLabels(string label, bool ctrl, bool alt, bool shift, ConsoleKey key)
    {
        Assert.True(KeyChord.TryParse(label, out var chord));
        Assert.Equal(new KeyChord(ctrl, alt, shift, key), chord);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Esc Esc")]
    [InlineData("Up / Down")]
    [InlineData("say \"hey neon\"")]
    [InlineData("Ctrl+")]
    [InlineData("Win+E")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Nope")]
    public void TryParse_AnythingElse_IsNoChord(string label) => Assert.False(KeyChord.TryParse(label, out _));

    [Fact]
    public void AChord_IsRegisterHotKeysModifiersAndVirtualKey()
    {
        var chord = new KeyChord(true, true, true, ConsoleKey.OemPeriod);
        Assert.Equal(0x0007u, chord.Modifiers);   // MOD_CONTROL | MOD_ALT | MOD_SHIFT
        Assert.Equal(0xBEu, chord.VirtualKey);    // VK_OEM_PERIOD
        Assert.Equal(0xBFu, Ctrl(ConsoleKey.Oem2).VirtualKey);
        Assert.Equal(0x4Du, CtrlAlt(ConsoleKey.M).VirtualKey);
        Assert.False(new KeyChord(false, false, false, ConsoleKey.F4).HasModifier);
    }

    [Fact]
    public void Chords_AreTheKeysTabsChords_ThePushToTalkKeyOnlyWhenGiven()
    {
        var rows = ChatScreen.KeyRows(voiceOn: true, ConsoleKey.F4, wakeReady: true, "hey neon");
        var chords = KeyCheck.Chords(rows.Select(r => r.Pair), ConsoleKey.F4);
        Assert.Contains(chords, c => c.Label == "F4" && !c.Chord.HasModifier);
        Assert.Contains(chords, c => c.Label == "Ctrl+Alt+M" && c.Chord == CtrlAlt(ConsoleKey.M) && c.Meaning == (OperatingSystem.IsMacOS() ? "open the memory pane (in the app's windows; Ctrl+Alt+A in the terminal) (/memory)" : "open the memory pane (/memory)"));
        Assert.DoesNotContain(chords, c => c.Label is "Enter" or "Esc" or "Up / Down" or "PgUp / PgDn" or "Up" or "PgUp");
        Assert.Equal(rows.Where(r => KeyChord.TryParse(r.Key, out var k) && k.HasModifier).Select(r => r.Key), chords.Where(c => c.Chord.HasModifier && rows.Any(r => r.Key == c.Label)).Select(c => c.Label));   // the tab's order

        Assert.DoesNotContain(KeyCheck.Chords(ChatScreen.KeyRows(voiceOn: false, ConsoleKey.F4, false, "").Select(r => r.Pair), null), c => !c.Chord.HasModifier);
    }

    /// <summary>
    /// A row naming two keys is two chords (2026-10-11): <c>Ctrl+Left / Right</c> (Mission Control's on a Mac, kept out until then),
    /// a Mac's <c>Ctrl+V / Alt+V</c> as written, Windows' <c>Ctrl+Backspace / Delete</c>; each with the row's meaning, in its place.
    /// </summary>
    [Fact]
    public void ARowNamingTwoKeys_IsTwoChords_TheBareOneTakingTheFirstsModifiers()
    {
        var chords = KeyCheck.Chords([("Up / Down", "move"), ("Ctrl+Left / Right", "word"), ("Ctrl+V / Alt+V", "paste"), ("Ctrl+Backspace / Delete", "delete"), ("Ctrl+A / Nope", "x")], null);
        Assert.Equal(["Ctrl+Left", "Ctrl+Right", "Ctrl+V", "Alt+V", "Ctrl+Backspace", "Ctrl+Delete", "Ctrl+A"], chords.Select(c => c.Label));
        Assert.Equal(Ctrl(ConsoleKey.RightArrow), chords[1].Chord);
        Assert.Equal(new KeyChord(false, true, false, ConsoleKey.V), chords[3].Chord);
        Assert.Equal(Ctrl(ConsoleKey.Delete), chords[5].Chord);
        Assert.Equal("word", chords[1].Meaning);

        var mac = KeyCheck.Chords(ChatScreen.KeyRows(false, ConsoleKey.F4, false, "", mac: true).Select(r => r.Pair), null).Select(c => c.Label).ToList();
        Assert.Contains("Ctrl+Left", mac);
        Assert.Contains("Ctrl+Right", mac);
        Assert.Contains("Alt+V", mac);
        Assert.Contains("Ctrl+Up", mac);   // the message jumps (2026-11-01): Mission Control's by default, so the probe can say it is held
        Assert.Contains("Ctrl+Down", mac);
        Assert.Contains("Ctrl+Enter", mac);
        Assert.DoesNotContain("Shift+Enter", mac);   // a Mac terminal sends it as Return (2026-12-06)
        var windows = KeyCheck.Chords(ChatScreen.KeyRows(false, ConsoleKey.F4, false, "", mac: false).Select(r => r.Pair), null).Select(c => c.Label).ToList();
        Assert.Contains("Ctrl+Right", windows);
        Assert.Contains("Ctrl+Delete", windows);
        Assert.Contains("Ctrl+Enter", windows);
        Assert.Contains("Shift+Enter", windows);   // the new line's second key (2026-12-06)
    }

    /// <summary>The message jumps' rows (2026-11-01): <c>Ctrl+Up / Down</c> is two chords to probe; <c>Option+Up / Down</c> none, as Option+Delete.</summary>
    [Fact]
    public void TheJumpRows_CtrlIsTwoChords_OptionNone()
    {
        var chords = KeyCheck.Chords([("Ctrl+Up / Down", "jump"), ("Option+Up / Down", "jump")], null);
        Assert.Equal(["Ctrl+Up", "Ctrl+Down"], chords.Select(c => c.Label));
        Assert.Equal(Ctrl(ConsoleKey.UpArrow), chords[0].Chord);
        Assert.Equal(Ctrl(ConsoleKey.DownArrow), chords[1].Chord);
    }

    /// <summary>
    /// The Keys tab is the one list (2026-10-04): every chord the key handling answers to — the command chords, the kill switch,
    /// the learning's cancel, the fold toggle, Ctrl+C — is on it, so <c>/keycheck</c> (and <c>/help</c>) never miss one.
    /// </summary>
    [Fact]
    public void EveryChordTheKeysAnswerTo_IsOnTheKeysTab()
    {
        var listed = KeyCheck.Chords(ChatScreen.KeyRows(false, ConsoleKey.F4, false, "").Select(r => r.Pair), null).Select(c => c.Chord).ToHashSet();
        var keys = Enumerable.Range('A', 26).Select(c => (ConsoleKey)c).Append(ConsoleKey.Oem2).Append(ConsoleKey.OemPeriod).Append(ConsoleKey.Oem6);   // Ctrl+], a Mac's /terminal, 2026-10-07
        foreach (var key in keys)
        {
            foreach (bool alt in new[] { false, true })
            {
                var info = new ConsoleKeyInfo('\0', key, shift: false, alt: alt, control: true);
                if (Keys.ShortcutLine(info) is not null || Keys.IsKillSwitch(info) || Keys.IsLearnCancel(info) || Keys.IsToolToggle(info) || Keys.IsInterrupt(info))
                {
                    Assert.Contains(new KeyChord(true, alt, false, key), listed);
                }
            }
        }
    }

    /// <summary>
    /// The panes' Alt+ keys (2026-12-28, the user's ask): every row Alt and a key, none twice; 23 letters, <c>Alt+-</c> and, off a Mac, the six
    /// named keys. No filtering pane has a button on J, Q or Z.
    /// </summary>
    [Theory]
    [InlineData(false, 30)]
    [InlineData(true, 24)]
    public void PaneAltKeys_AreAltChords_EachOnce(bool mac, int count)
    {
        var rows = PaneAltKeys.Rows(mac);
        var chords = KeyCheck.Chords(rows, null);

        Assert.Equal(count, chords.Count);
        Assert.All(chords, c => Assert.True(c.Chord is { Alt: true, Ctrl: false, Shift: false }, c.Label));
        Assert.Equal(count, chords.Select(c => c.Chord).Distinct().Count());
        Assert.DoesNotContain(chords, c => c.Meaning.Contains(") (", StringComparison.Ordinal));
        Assert.Equal("ABCDEFGHIKLMNOPRSTUVWXY", string.Concat(chords.Where(c => c.Chord.Key is >= ConsoleKey.A and <= ConsoleKey.Z).Select(c => c.Chord.Key)));
        Assert.Contains(chords, c => c.Label == "Alt+-" && c.Chord.Key == ConsoleKey.OemMinus);
        Assert.Equal(!mac, chords.Any(c => c.Chord.Key is ConsoleKey.UpArrow or ConsoleKey.LeftArrow or ConsoleKey.Home));
        Assert.Equal("refresh (/docker, /eventlog, /services, /tasks, /hf)", chords.Single(c => c.Label == "Alt+R").Meaning.Split(KeyCheck.MeaningSeparator)[0]);
    }

    /// <summary>Alt+V is a row of the Keys tab and a pane's button (2026-12-28): one chord with both meanings, in the Keys tab's place; the rest follow that tab's.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckedKeys_TheKeysTabsRowsThenThePanes_AltVOnce(bool mac)
    {
        var tab = KeyCheck.Chords(ChatScreen.KeyRows(false, ConsoleKey.F4, false, "", mac).Select(r => r.Pair), null);
        var all = KeyCheck.Chords(ChatScreen.CheckedKeys(false, ConsoleKey.F4, false, "", mac), null);

        Assert.Equal(tab.Select(c => c.Label), all.Take(tab.Count).Select(c => c.Label));
        Assert.Equal((mac ? 23 : 29) + tab.Count, all.Count);
        Assert.All(all.Skip(tab.Count), c => Assert.StartsWith("Alt+", c.Label, StringComparison.Ordinal));
        string both = Assert.Single(all, c => c.Label == "Alt+V").Meaning;
        Assert.StartsWith(tab.Single(c => c.Label == "Alt+V").Meaning + KeyCheck.MeaningSeparator, both, StringComparison.Ordinal);
        Assert.Contains("view (/favorites, /view)", both);
    }

    /// <summary>Every Alt+letter INTERFACE.md names is asked about (2026-12-28): the Browser window's own Alt+D line and Alt+F4 aside. One way: Alt+Y isn't in the docs.</summary>
    [Fact]
    public void TheDocsAltLetters_AreAllInTheTable()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeonSidekick.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string docs = File.ReadAllText(Path.Combine(dir.FullName, "docs", "INTERFACE.md"));
        var named = System.Text.RegularExpressions.Regex.Matches(docs, @"(?<!Ctrl\+)Alt\+([A-Z])(?![0-9A-Za-z])").Select(m => m.Groups[1].Value).Distinct().ToList();
        var asked = PaneAltKeys.Rows(mac: false).Select(r => r.Key).ToHashSet();

        Assert.True(named.Count > 15);
        Assert.All(named, letter => Assert.Contains("Alt+" + letter, asked));
    }

    [Fact]
    public void Run_TheHeldOnesFirst_ThenTheRestInOrder_AndTheCount()
    {
        var probe = new FakeHotkeyProbe();
        probe.Held.Add(CtrlAlt(ConsoleKey.S));
        probe.Held.Add(Ctrl(ConsoleKey.A));
        probe.Errors[CtrlAlt(ConsoleKey.X)] = 5;
        (string, string)[] rows = [("Enter", "send"), ("Ctrl+A", "select all"), ("Ctrl+E", "explore"), ("Ctrl+Alt+S", "skills"), ("Ctrl+Alt+X", "kill switch")];

        var report = KeyCheck.Run(rows, null, probe);

        Assert.Equal(2, report.Held);
        Assert.Equal(["Ctrl+A", "Ctrl+Alt+S", "Ctrl+E", "Ctrl+Alt+X"], report.Rows.Select(r => r.Label));
        Assert.Equal(new HotkeyProbeResult(HotkeyStatus.Unknown, 5), report.Rows[^1].Result);
        Assert.Equal(4, probe.Asked.Count);   // Enter is no chord: never asked
        Assert.Equal(1, probe.Begun);
        Assert.False(report.Mac);
    }

    /// <summary>
    /// A held chord the console delivered this session (2026-12-08, the user's ask and pick): reached, out of the held count, after the held ones and
    /// before the rest; a free one that arrived is just free.
    /// </summary>
    [Fact]
    public void Run_AHeldChordThatArrived_IsReached_AfterTheHeld_BeforeTheRest()
    {
        var probe = new FakeHotkeyProbe();
        probe.Held.Add(CtrlAlt(ConsoleKey.S));
        probe.Held.Add(Ctrl(ConsoleKey.A));
        (string, string)[] rows = [("Ctrl+E", "explore"), ("Ctrl+Alt+S", "skills"), ("Ctrl+A", "select all")];
        var arrived = new HashSet<KeyChord> { CtrlAlt(ConsoleKey.S), Ctrl(ConsoleKey.E) };

        var report = KeyCheck.Run(rows, null, probe, arrived.Contains);

        Assert.Equal(1, report.Held);
        Assert.Equal(1, report.Reached);
        Assert.Equal(["Ctrl+A", "Ctrl+Alt+S", "Ctrl+E"], report.Rows.Select(r => r.Label));
        Assert.Equal([false, true, false], report.Rows.Select(r => r.Reached));
    }

    /// <summary>With nothing told of what arrived, the check is as before: every held chord held.</summary>
    [Fact]
    public void Run_WithoutArrived_EveryHeldChordIsHeld()
    {
        var probe = new FakeHotkeyProbe();
        probe.Held.Add(CtrlAlt(ConsoleKey.S));

        var report = KeyCheck.Run([("Ctrl+Alt+S", "skills"), ("Ctrl+E", "explore")], null, probe);

        Assert.Equal(1, report.Held);
        Assert.Equal(0, report.Reached);
        Assert.All(report.Rows, r => Assert.False(r.Reached));
    }

    /// <summary>Review #40 (2026-12-08): with some chords unanswered, "All" counts the checked ones, never every chord.</summary>
    [Fact]
    public void TheHeaders_CountTheCheckedChords_WhenSomeWentUnanswered()
    {
        Assert.Equal("All 38 checked chords are free: no other program holds them.", KeyCheckText.Header(0, 40, checkedCount: 38));
        Assert.Equal("All 38 checked chords reach the app; 1 registered by another program is passed on.", KeyCheckText.Header(0, 40, reached: 1, checkedCount: 38));
        Assert.Equal("All 40 chords are free: no other program holds them.", KeyCheckText.Header(0, 40, checkedCount: 40));
        Assert.StartsWith("All 39 checked chords are free", KeyCheckText.MacHeader(0, 40, checkedCount: 39), StringComparison.Ordinal);
    }

    /// <summary>The three headers (2026-12-08): held and not seen, every held one passed on (is/are), and none held.</summary>
    [Fact]
    public void TheHeaders_HeldPassedAndFree_SingularAndPlural()
    {
        Assert.Equal("2 of 40 chords registered by another program, which may take those keys before the app sees them.", KeyCheckText.Header(2, 40, reached: 1));
        Assert.Equal("All 40 chords reach the app; 1 registered by another program is passed on.", KeyCheckText.Header(0, 40, reached: 1));
        Assert.Equal("All 40 chords reach the app; 2 registered by another program are passed on.", KeyCheckText.Header(0, 40, reached: 2));
        Assert.Equal("All 40 chords are free: no other program holds them.", KeyCheckText.Header(0, 40));
        Assert.Equal("All 40 chords reach the app; 1 taken by macOS, another app or the terminal is passed on.", KeyCheckText.MacHeader(0, 40, reached: 1));
        Assert.Equal("All 40 chords reach the app; 3 taken by macOS, another app or the terminal are passed on.", KeyCheckText.MacHeader(0, 40, reached: 3));
        Assert.Equal("2 of 40 chords taken: macOS, another app or the terminal may keep those keys from the app.", KeyCheckText.MacHeader(2, 40, reached: 3));
        var held = new HotkeyProbeResult(HotkeyStatus.Held);
        Assert.Equal("passed", KeyCheckText.PassedWord);
        Assert.Equal("held · passed", KeyCheckText.Status(held, reached: true));
        Assert.Equal("macOS shortcut · passed", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Held, 0, HotkeyCause.System), reached: true));
        Assert.Equal("free", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Free), reached: true));   // only a held word takes it
    }

    /// <summary>The lines pad the status column to the longer word, and the reached-only header leads them.</summary>
    [Fact]
    public void TheLines_PadToHeldPassed()
    {
        var probe = new FakeHotkeyProbe();
        probe.Held.Add(CtrlAlt(ConsoleKey.S));
        var lines = KeyCheckText.Lines(KeyCheck.Run([("Ctrl+E", "explore"), ("Ctrl+Alt+S", "skills")], null, probe, c => c == CtrlAlt(ConsoleKey.S)));
        Assert.Equal(
        [
            "All 2 chords reach the app; 1 registered by another program is passed on.",
            KeyCheckText.Caveat,
            "  held · passed  Ctrl+Alt+S  skills",
            "  free           Ctrl+E      explore",
        ], lines);
    }

    /// <summary>A Mac's report (2026-10-11): the probe's words and notes ride on it, and the lines carry them under the caveat.</summary>
    [Fact]
    public void AMacProbe_GivesTheReportItsWords_AndItsNotes()
    {
        var probe = new FakeHotkeyProbe { Mac = true };
        probe.Notes.Add("note one");
        probe.Held.Add(Ctrl(ConsoleKey.LeftArrow));
        probe.Causes[Ctrl(ConsoleKey.LeftArrow)] = HotkeyCause.System;
        probe.Held.Add(new KeyChord(false, true, false, ConsoleKey.V));
        probe.Causes[new KeyChord(false, true, false, ConsoleKey.V)] = HotkeyCause.Terminal;

        var report = KeyCheck.Run([("Ctrl+E", "explore"), ("Ctrl+Left / Right", "word"), ("Ctrl+V / Alt+V", "paste")], null, probe);

        Assert.True(report.Mac);
        Assert.Equal(2, report.Held);
        Assert.Equal(
        [
            KeyCheckText.MacHeader(2, 5),
            KeyCheckText.MacCaveat,
            "note one",
            "  macOS shortcut        Ctrl+Left   word",
            "  held by the terminal  Alt+V       paste",
            "  free                  Ctrl+E      explore",
            "  free                  Ctrl+Right  word",
            "  free                  Ctrl+V      paste",
        ], KeyCheckText.Lines(report));
    }

    [Fact]
    public void TheMacWording_HeaderCausesAndTheTerminalsOptionKey()
    {
        Assert.Equal("All 3 chords are free: no macOS shortcut, exclusive app hotkey or terminal setting takes them.", KeyCheckText.MacHeader(0, 3));
        Assert.Equal("2 of 40 chords taken: macOS, another app or the terminal may keep those keys from the app.", KeyCheckText.MacHeader(2, 40));
        Assert.Equal("macOS shortcut", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Held, 0, HotkeyCause.System)));
        Assert.Equal("held by an app", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Held, 0, HotkeyCause.OtherApp)));
        Assert.Equal("held by the terminal", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Held, 0, HotkeyCause.Terminal)));
        Assert.Equal("not checked (the app was busy)", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Unknown, MacHotkeyRules.MainThreadBusy)));
        Assert.Equal("not checked", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Unknown, 0, HotkeyCause.NoKeyCode)));
        Assert.Equal("Terminal's default profile, Pro: Use Option as Meta key is on, so the Option chords arrive.", KeyCheckText.TerminalAppOption("Pro", true));
        Assert.Equal("iTerm2, profile Default: the left Option key sends Esc+, so the Option chords arrive with it (not with the right one).", KeyCheckText.ItermOption("Default", true, false));
        Assert.Equal("The Option key's setting in Ghostty is not known here: if Option types characters, the Option chords never arrive.", KeyCheckText.UnknownOption("Ghostty"));
        Assert.Equal("The key check needs Windows or macOS: it asks the system which keys other programs hold.", KeyCheckText.Unsupported);
        Assert.StartsWith("Only macOS's own shortcuts, hotkeys an app holds exclusively and the terminal's Option key show here;", KeyCheckText.MacCaveat, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWording_HeaderStatusAndLines()
    {
        Assert.Equal("All 3 chords are free: no other program holds them.", KeyCheckText.Header(0, 3));
        Assert.Equal("1 of 39 chords registered by another program, which may take those keys before the app sees them.", KeyCheckText.Header(1, 39));
        Assert.Equal("free", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Free)));
        Assert.Equal("held", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Held)));
        Assert.Equal("unknown (error 5)", KeyCheckText.Status(new HotkeyProbeResult(HotkeyStatus.Unknown, 5)));

        var probe = new FakeHotkeyProbe();
        probe.Held.Add(CtrlAlt(ConsoleKey.S));
        var lines = KeyCheckText.Lines(KeyCheck.Run([("Ctrl+E", "explore"), ("Ctrl+Alt+S", "skills")], null, probe));
        Assert.Equal(
        [
            KeyCheckText.Header(1, 2),
            KeyCheckText.Caveat,
            "  held  Ctrl+Alt+S  skills",
            "  free  Ctrl+E      explore",
        ], lines);
    }

    /// <summary>The real probe on a chord no keyboard has: Windows answers free or held, never an error (the smoke's keys:hotkey too).</summary>
    [Fact]
    public void TheWindowsProbe_Answers_OnAChordNoKeyboardHas()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = new WindowsHotkeyProbe().Probe(new KeyChord(true, true, true, ConsoleKey.F24));
        Assert.NotEqual(HotkeyStatus.Unknown, result.Status);
        Assert.True(SmokeChecks.ProbeHotkey().Passed);
    }

    /// <summary>
    /// The Mac probe for real (2026-10-11): HIToolbox binds, macOS lists its shortcuts, the terminal's note comes, and a chord no shortcut
    /// uses answers free or held, never an error (the smoke's keys:carbon too). Without a window server there is nothing to ask.
    /// </summary>
    [MacFact]
    public void TheMacProbe_Answers_OnAChordNoShortcutUses()
    {
        if (!OperatingSystem.IsMacOS() || !NeonSidekick.Viewer.AppKitNative.HasWindowServer())
        {
            return;
        }

        var probe = new MacHotkeyProbe("Apple_Terminal", null);
        var notes = ((IHotkeyProbe)probe).Begin();
        Assert.NotEmpty(notes);
        Assert.DoesNotContain(notes, n => n.StartsWith("macOS did not list", StringComparison.Ordinal));
        var result = probe.Probe(new KeyChord(true, true, true, ConsoleKey.F19));
        Assert.NotEqual(HotkeyStatus.Unknown, result.Status);
        Assert.Equal(HotkeyStatus.Unknown, probe.Probe(new KeyChord(true, false, false, ConsoleKey.F24)).Status);   // no Mac key: not asked
        var smoke = SmokeChecks.ProbeCarbonHotkeys();
        Assert.True(smoke.Passed, smoke.Detail);
    }
    /// <summary>
    /// /help › Keys in six labeled groups (2026-11-24, the user's ask): every row of both lists, voice on and off, has a group, the groups come
    /// in order with none coming back once another starts, and flattened they are the flat list /keycheck and neon_help read.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void KeySections_GroupEveryRow_InOrder_AndFlattenToKeyRows(bool mac, bool voice)
    {
        var sections = ChatScreen.KeySections(voice, ConsoleKey.F4, voice, "hey neon", mac);

        Assert.Equal(ChatScreen.KeyRows(voice, ConsoleKey.F4, voice, "hey neon", mac), sections.SelectMany(s => s.Rows));
        Assert.Equal(sections.Select(s => s.Group).Order(), sections.Select(s => s.Group));
        Assert.Equal(sections.Count, sections.Select(s => s.Group).Distinct().Count());
        Assert.Equal(6, sections.Count);
        Assert.Equal("Enter", sections[0].Rows[0].Key);
        Assert.Equal("Ctrl+Left / Right", sections[1].Rows[0].Key);
        Assert.Equal("PgUp / PgDn", sections[2].Rows[0].Key);
        // A Mac's Option rows in their own groups (2026-11-24, the last-7 review's #5): the word moves in Editing, the jumps last in Transcript.
        Assert.Equal(mac, sections[1].Rows.Any(r => r.Key == "Option+Left / Right"));
        Assert.Equal(mac ? "Option+Up / Down" : "Ctrl+Up / Down", sections[2].Rows[^1].Key);
        Assert.Equal("Ctrl+Alt+.", sections[5].Rows[0].Key);   // /terminal heads the group since 2026-12-13 ("." before the letters)
        Assert.Equal(mac ? "Ctrl+Alt+A" : "Ctrl+Alt+B", sections[5].Rows[1].Key);
        Assert.All(sections[4].Rows, r => Assert.StartsWith("Ctrl+", r.Key, StringComparison.Ordinal));
        Assert.All(sections[4].Rows, r => Assert.False(r.Key.StartsWith("Ctrl+Alt+", StringComparison.Ordinal)));
    }

    [Fact]
    public void KeySections_VoiceOff_TalkAndCaptureHoldsF9AndF10()
    {
        var talk = ChatScreen.KeySections(false, ConsoleKey.F4, false, "", mac: false).Single(s => s.Group == KeyGroup.TalkAndCapture);

        Assert.Equal(["F9", "F10"], talk.Rows.Select(r => r.Key));
    }

    /// <summary>The Keys tab draws the six headings in order, and the command column starts in the same cell across groups.</summary>
    [Fact]
    public void KeysTab_DrawsTheHeadings_AndOneCommandColumn()
    {
        var console = new Spectre.Console.Testing.TestConsole();
        console.Profile.Width = 140;
        console.Write(ChatScreen.KeysTab(ChatScreen.KeySections(false, ConsoleKey.F4, false, "", mac: false)));
        string drawn = console.Output;

        var at = KeyCheckText.GroupNames.Select(name => drawn.IndexOf("── " + name + " ", StringComparison.Ordinal)).ToList();
        Assert.All(at, i => Assert.True(i >= 0));
        Assert.Equal(at.Order(), at);
        var lines = drawn.Split('\n');
        int camera = lines.Single(l => l.StartsWith("  F9 ", StringComparison.Ordinal)).IndexOf("/camera snap", StringComparison.Ordinal);
        int terminal = lines.Single(l => l.StartsWith("  Ctrl+. ", StringComparison.Ordinal)).IndexOf("/code", StringComparison.Ordinal);   // /code since 2026-12-13
        Assert.Equal(camera, terminal);

        var narrow = new Spectre.Console.Testing.TestConsole();
        narrow.Profile.Width = 80;
        narrow.Write(ChatScreen.KeysTab(ChatScreen.KeySections(false, ConsoleKey.F4, false, "", mac: false)));
        var narrowLines = narrow.Output.Split('\n');
        Assert.Equal(
            narrowLines.Single(l => l.StartsWith("  Ctrl+H ", StringComparison.Ordinal)).IndexOf("/help", StringComparison.Ordinal),
            narrowLines.Single(l => l.StartsWith("  Ctrl+Alt+Q ", StringComparison.Ordinal)).IndexOf("/queue send", StringComparison.Ordinal));
    }
}
