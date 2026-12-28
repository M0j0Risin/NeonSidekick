using NeonSidekick.Midi;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The board (2026-11-12, the MIDI plan, <see cref="MidiBoard"/>) over <see cref="FakeMidiSystem"/>, its work run inline: only the bound inputs
/// open, and only while <i>MIDI input</i> is on; a press runs its binding's line and a CC's release doesn't; the pane's hold shows and never
/// runs; a learn hears every input and gives the inputs back after; an input another app holds is listed as in use and said once; a pedal
/// plugged in later or pulled out; a profile switch; two identical pedals told apart.
/// </summary>
public sealed class MidiBoardTests : IDisposable
{
    private static readonly byte[] Down = [0xB0, 80, 127];
    private static readonly byte[] Up = [0xB0, 80, 0];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly List<string> _lines = [];
    private readonly List<string> _notices = [];

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string Profile(string name = "default") => Path.Combine(_dir, name);

    private MidiBoard Board(FakeMidiSystem fake) =>
        new(fake, line => { lock (_lines) { _lines.Add(line); } }, _notices.Add, _time, run: work => work());

    private void Bind(MidiTrigger trigger, string command, string profile = "default") => new MidiBindings(Profile(profile)).Bind(trigger, command);

    [Fact]
    public void Off_OpensNothing_AndListsNothing()
    {
        var fake = new FakeMidiSystem("FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(false, Profile());
        _time.Advance(MidiBoard.RescanEvery * 3);
        Assert.Empty(fake.Opened);
        Assert.Equal(0, fake.Listed);
        Assert.Single(board.Bindings.Bindings);
    }

    /// <summary>The last-10 review of 2026-12-26 (#98): until the new profile's bindings are read, a press is nobody's; the old profile's command never runs in it.</summary>
    [Fact]
    public void APressBetweenAProfileSwitchAndItsRead_RunsNothing()
    {
        var fake = new FakeMidiSystem("FS-4");
        var pedal = new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80);
        Bind(pedal, "/tts toggle");
        Bind(pedal, "/voice", "other");
        Action? waiting = null;
        bool slow = false;
        using var board = new MidiBoard(fake, line => { lock (_lines) { _lines.Add(line); } }, _notices.Add, _time, run: work => { if (slow) { waiting = work; } else { work(); } });
        board.Apply(true, Profile());
        fake.Send("FS-4", Down);
        fake.Send("FS-4", Up);

        slow = true;   // a driver that takes its time
        board.Apply(true, Profile("other"));
        fake.Send("FS-4", Down);
        fake.Send("FS-4", Up);
        Assert.Equal(["/tts toggle"], _lines);

        slow = false;
        waiting!();
        fake.Send("FS-4", Down);
        Assert.Equal(["/tts toggle", "/voice"], _lines);
    }

    [Fact]
    public void On_OpensOnlyTheBoundInputs_APressRunsItsLine_AndTheReleaseDoesNot()
    {
        var fake = new FakeMidiSystem("Keys", "2- FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts toggle");
        using var board = Board(fake);
        long before = board.Version;
        board.Apply(true, Profile());

        Assert.Equal(["2- FS-4"], fake.Opened);
        Assert.True(board.Version > before);
        Assert.Equal([("Keys", false), ("FS-4", true)], board.Inputs.Select(i => (i.Name, i.Open)));
        Assert.True(fake.Send("2- FS-4", Down));
        Assert.True(fake.Send("2- FS-4", Up));
        Assert.True(fake.Send("2- FS-4", [.. Down, 0xF8, .. Down]));   // held: a repeat is no press
        Assert.True(fake.Send("2- FS-4", [0xB0, 81, 127]));   // a button nothing binds
        Assert.Equal(["/tts toggle", "/tts toggle"], _lines);
        Assert.Equal(new MidiSeen(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 81), 127, true), board.LastSeen);

        board.Apply(false, Profile());
        Assert.Equal(["2- FS-4"], fake.Closed);
        Assert.Empty(board.Inputs);
    }

    [Fact]
    public void Held_ShowsWhatIsHeard_AndRunsNothing_UntilTheLeaseGoes()
    {
        var fake = new FakeMidiSystem("FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.Note, 1, 60), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());
        var lease = board.Hold();
        Assert.True(board.Held);
        fake.Send("FS-4", [0x90, 60, 100]);
        Assert.Empty(_lines);
        Assert.Equal(60, board.LastSeen?.Trigger.Number);

        lease.Dispose();
        lease.Dispose();
        Assert.False(board.Held);
        fake.Send("FS-4", [0x90, 60, 100]);
        Assert.Equal(["/tts"], _lines);
    }

    [Fact]
    public void Held_WithMidiOff_ListsTheInputs_ForTheDevicesTab()
    {
        var fake = new FakeMidiSystem("FS-4", "Keys");
        using var board = Board(fake);
        board.Apply(false, Profile());
        using (board.Hold())
        {
            Assert.Equal(["FS-4", "Keys"], board.Inputs.Select(i => i.Name));
            Assert.Empty(fake.Opened);
        }

        Assert.Empty(board.Inputs);
    }

    [Fact]
    public async Task Learn_HearsEveryInput_TakesTheFirstPress_AndGivesTheExtraInputsBack()
    {
        var fake = new FakeMidiSystem("FS-4", "Keys");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());
        Assert.Equal(["FS-4"], fake.Opened);

        var learning = board.LearnAsync(CancellationToken.None);
        Assert.True(board.Learning);
        Assert.Equal(["FS-4", "Keys"], fake.Opened);
        fake.Send("Keys", [0xB0, 7, 20]);   // below the edge: not a press
        fake.Send("Keys", [0x80, 60, 0]);   // a Note Off
        fake.Send("Keys", [0x90, 60, 100]);
        var trigger = await learning.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new MidiTrigger("Keys", 0, MidiKind.Note, 1, 60), trigger);
        Assert.Empty(_lines);   // a learn's press runs nothing

        SpinWait.SpinUntil(() => fake.Closed.Contains("Keys"), TimeSpan.FromSeconds(10));
        Assert.Equal(["Keys"], fake.Closed);
        Assert.True(fake.IsOpen("FS-4"));
        Assert.False(board.Learning);
    }

    [Fact]
    public async Task Learn_Cancelled_IsNull_AndAnInputAnotherAppHolds_IsListedAsInUse()
    {
        var fake = new FakeMidiSystem("FS-4", "DAW port");
        fake.Held.Add("DAW port");
        using var board = Board(fake);
        board.Apply(false, Profile());
        using var cts = new CancellationTokenSource();
        var learning = board.LearnAsync(cts.Token);
        var held = Assert.Single(board.Inputs, i => i.Name == "DAW port");
        Assert.True(held.InUse);
        Assert.False(held.Open);
        Assert.Empty(_notices);   // nothing bound there: nothing said

        await cts.CancelAsync();
        Assert.Null(await learning.WaitAsync(TimeSpan.FromSeconds(10)));
        SpinWait.SpinUntil(() => fake.Closed.Contains("FS-4"), TimeSpan.FromSeconds(10));
        Assert.Equal(["FS-4"], fake.Closed);
    }

    [Fact]
    public void ABoundInputAnotherAppHolds_IsSaidOnce_AndOpensWhenFreed()
    {
        var fake = new FakeMidiSystem("FS-4");
        fake.Held.Add("FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());
        _time.Advance(MidiBoard.RescanEvery);
        _time.Advance(MidiBoard.RescanEvery);
        Assert.Equal([MidiText.OpenFailedNotice("FS-4", MidiText.InUse)], _notices);

        fake.Held.Clear();
        _time.Advance(MidiBoard.RescanEvery);
        Assert.Equal(["FS-4"], fake.Opened);
    }

    /// <summary>Turned off and on, an input that still can't open is said again (2026-11-14, the review's #18).</summary>
    [Fact]
    public void ABoundInputAnotherAppHolds_IsSaidAgain_AfterMidiInputOffAndOn()
    {
        var fake = new FakeMidiSystem("FS-4");
        fake.Held.Add("FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());
        _time.Advance(MidiBoard.RescanEvery);
        Assert.Single(_notices);

        board.Apply(false, Profile());
        board.Apply(true, Profile());
        _time.Advance(MidiBoard.RescanEvery);

        Assert.Equal([MidiText.OpenFailedNotice("FS-4", MidiText.InUse), MidiText.OpenFailedNotice("FS-4", MidiText.InUse)], _notices);
    }

    [Fact]
    public void APedalPluggedInLater_IsOpenedByTheRescan_AndOnePulledOut_IsClosed()
    {
        var fake = new FakeMidiSystem("Keys");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());
        Assert.Empty(fake.Opened);

        fake.Plug("FS-4");
        _time.Advance(MidiBoard.RescanEvery);
        Assert.Equal(["FS-4"], fake.Opened);
        fake.Send("FS-4", Down);

        fake.Unplug("FS-4");
        _time.Advance(MidiBoard.RescanEvery);
        Assert.Equal(["FS-4"], fake.Closed);

        // Back in: a fresh edge, so a held-down pedal's next press still fires.
        fake.Plug("FS-4");
        _time.Advance(MidiBoard.RescanEvery);
        fake.Send("FS-4", Down);
        Assert.Equal(["/tts", "/tts"], _lines);
    }

    [Fact]
    public void AProfileSwitch_ReadsItsBindings_AndOpensItsInputs()
    {
        var fake = new FakeMidiSystem("FS-4", "Pad");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        Bind(new MidiTrigger("Pad", 0, MidiKind.Note, 10, 36), "/camera snap", "work");
        using var board = Board(fake);
        board.Apply(true, Profile());
        board.Apply(true, Profile("work"));
        Assert.Equal(["FS-4", "Pad"], fake.Opened);
        Assert.Equal(["FS-4"], fake.Closed);
        fake.Send("Pad", [0x99, 36, 90]);
        Assert.Equal(["/camera snap"], _lines);

        // A save from the pane: read again.
        Bind(new MidiTrigger("Pad", 0, MidiKind.Note, 10, 37), "/clear", "work");
        board.Reload();
        fake.Send("Pad", [0x99, 37, 90]);
        Assert.Equal(["/camera snap", "/clear"], _lines);
    }

    [Fact]
    public void TwoIdenticalPedals_AreToldApartByOccurrence()
    {
        var fake = new FakeMidiSystem("FS-4", "2- FS-4");
        Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), "/tts");
        Bind(new MidiTrigger("FS-4", 1, MidiKind.ControlChange, 1, 80), "/voice");
        using var board = Board(fake);
        board.Apply(true, Profile());
        fake.Send("2- FS-4", Down);
        fake.Send("FS-4", Down);
        Assert.Equal(["/voice", "/tts"], _lines);
    }

    /// <summary>A twin plugged in after the first pedal opened makes the first match by its own occurrence (2026-11-14, the review's #1).</summary>
    [Fact]
    public void ATwinPluggedInLater_MakesTheFirstPedalMatchItsOwnOccurrence()
    {
        var fake = new FakeMidiSystem("FS-4");
        Bind(new MidiTrigger("FS-4", 1, MidiKind.ControlChange, 1, 80), "/voice");   // the twin's: a lone pedal with none of its own takes it
        using var board = Board(fake);
        board.Apply(true, Profile());
        fake.Send("FS-4", Down);
        Assert.Equal(["/voice"], _lines);
        _lines.Clear();

        fake.Plug("2- FS-4");
        _time.Advance(MidiBoard.RescanEvery);
        fake.Send("FS-4", Up);
        fake.Send("FS-4", Down);

        Assert.Empty(_lines);   // two of them now: occurrence 0 has none
        fake.Send("2- FS-4", Down);
        Assert.Equal(["/voice"], _lines);
        Assert.Equal(["FS-4", "2- FS-4"], fake.Opened);   // the first never reopened
    }

    /// <summary>
    /// A pad replugged comes back under Windows' next number (2026-11-14, the user's STARRYPAD MINI: "2 - ", then "3 - "): a binding learned on
    /// the old name still fires, after a slow replug (gone a rescan, then back at the end of the list) and a quick one (renamed in place
    /// within one rescan, the review's #8: reopened, not kept on the dead handle).
    /// </summary>
    [Fact]
    public void APadReplugged_UnderWindowsNextNumber_KeepsItsBinding_SlowOrQuick()
    {
        var fake = new FakeMidiSystem("Keys", "2 - STARRYPAD MINI");
        Bind(new MidiTrigger("2 - STARRYPAD MINI", 0, MidiKind.ControlChange, 1, 80), "/tts");
        using var board = Board(fake);
        board.Apply(true, Profile());

        fake.Unplug("2 - STARRYPAD MINI");
        _time.Advance(MidiBoard.RescanEvery);
        fake.Plug("3 - STARRYPAD MINI");
        _time.Advance(MidiBoard.RescanEvery);
        Assert.True(fake.Send("3 - STARRYPAD MINI", Down));
        fake.Send("3 - STARRYPAD MINI", Up);

        fake.Replug("3 - STARRYPAD MINI", "4 - STARRYPAD MINI");
        _time.Advance(MidiBoard.RescanEvery);
        Assert.True(fake.Send("4 - STARRYPAD MINI", Down));

        Assert.Equal(["/tts", "/tts"], _lines);
        Assert.Equal(["2 - STARRYPAD MINI", "3 - STARRYPAD MINI", "4 - STARRYPAD MINI"], fake.Opened);
        Assert.Equal(["2 - STARRYPAD MINI", "3 - STARRYPAD MINI"], fake.Closed);
    }

    /// <summary>Its twin pulled out, the pedal left alone matches whatever its occurrence again (2026-11-14, the review's #1).</summary>
    [Fact]
    public void ATwinPulledOut_LeavesTheOtherMatchingWhateverItsOccurrence()
    {
        var fake = new FakeMidiSystem("FS-4", "2- FS-4");
        Bind(new MidiTrigger("FS-4", 1, MidiKind.ControlChange, 1, 80), "/voice");
        using var board = Board(fake);
        board.Apply(true, Profile());
        fake.Send("FS-4", Down);
        Assert.Empty(_lines);   // occurrence 0 has no binding while its twin is there

        fake.Unplug("FS-4");
        _time.Advance(MidiBoard.RescanEvery);
        fake.Send("2- FS-4", Up);
        fake.Send("2- FS-4", Down);

        Assert.Equal(["/voice"], _lines);
    }

    [Fact]
    public void ALonePedal_MatchesWhateverItsOccurrence()
    {
        var set = new MidiBindingSet([new MidiBinding(new MidiTrigger("FS-4", 1, MidiKind.ControlChange, 1, 80), "/tts")], [], MidiFileState.Ok);
        var pressed = new MidiTrigger("fs-4", 0, MidiKind.ControlChange, 1, 80);
        Assert.Equal("/tts", MidiBoard.BindingFor(set, pressed, unique: true)?.Command);
        Assert.Null(MidiBoard.BindingFor(set, pressed, unique: false));
        Assert.True(MidiBoard.Names(set, "FS-4", 0, sameNamed: 1));
        Assert.False(MidiBoard.Names(set, "FS-4", 0, sameNamed: 2));
    }

    /// <summary>Two pads bound, one unplugged (2026-12-28, the last-10 review's #52): the one left runs its own binding, not the first in the list.</summary>
    [Fact]
    public void ALonePedal_RunsItsOwnOccurrence_BeforeItsTwins()
    {
        var first = new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80);
        var second = first with { Occurrence = 1 };
        var set = new MidiBindingSet([new MidiBinding(second, "/voice"), new MidiBinding(first, "/tts")], [], MidiFileState.Ok);
        Assert.Equal("/tts", MidiBoard.BindingFor(set, first, unique: true)?.Command);
        Assert.Equal("/voice", MidiBoard.BindingFor(set, second, unique: true)?.Command);
        Assert.Equal("/voice", MidiBoard.BindingFor(set, second, unique: false)?.Command);
        Assert.Equal("/voice", MidiBoard.BindingFor(set, first with { Occurrence = 2 }, unique: true)?.Command);
        Assert.Null(MidiBoard.BindingFor(set, first with { Occurrence = 2 }, unique: false));
    }

    // ----- The held actions' release (2026-12-26) -----

    private readonly List<(ButtonAction Action, CancellationToken Released)> _actions = [];

    private MidiBoard ActionBoard(FakeMidiSystem fake) =>
        new(fake, _lines.Add, _notices.Add, _time, run: work => work(), onAction: (action, released) => _actions.Add((action, released)));

    private void BindHold(int number = 80) => new MidiBindings(Profile()).Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, number), ButtonAction.TalkHold);

    [Fact]
    public void AHeldAction_IsReleasedByItsOwnButtonAlone()
    {
        var fake = new FakeMidiSystem("FS-4");
        BindHold(80);
        BindHold(81);
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());

        fake.Send("FS-4", Down);
        fake.Send("FS-4", [0xB0, 81, 127]);
        Assert.Equal([ButtonAction.TalkHold, ButtonAction.TalkHold], _actions.Select(a => a.Action));
        Assert.All(_actions, a => Assert.False(a.Released.IsCancellationRequested));

        fake.Send("FS-4", Up);
        Assert.True(board.LastSeen!.Released);
        Assert.EndsWith(" · release", MidiText.Heard(board.LastSeen));
        Assert.True(_actions[0].Released.IsCancellationRequested);
        Assert.False(_actions[1].Released.IsCancellationRequested);   // the other foot's still down
        Assert.Empty(_lines);
    }

    /// <summary>A note released by a Note Off, and one struck again with none between: the first press is let go.</summary>
    [Fact]
    public void AHeldNote_IsReleasedByItsNoteOff_OrByItsNextPress()
    {
        var fake = new FakeMidiSystem("FS-4");
        new MidiBindings(Profile()).Bind(new MidiTrigger("FS-4", 0, MidiKind.Note, 1, 60), ButtonAction.LineDown);
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());

        fake.Send("FS-4", [0x90, 60, 100]);
        fake.Send("FS-4", [0x90, 60, 100]);
        Assert.True(_actions[0].Released.IsCancellationRequested);
        Assert.False(_actions[1].Released.IsCancellationRequested);
        fake.Send("FS-4", [0x80, 60, 64]);
        Assert.True(_actions[1].Released.IsCancellationRequested);
    }

    /// <summary>An action that isn't held, and any on a program change, has no release to wait for.</summary>
    [Fact]
    public void AnActionNotHeld_AndAProgramChange_CarryNoRelease()
    {
        var fake = new FakeMidiSystem("FS-4");
        var file = new MidiBindings(Profile());
        file.Bind(new MidiTrigger("FS-4", 0, MidiKind.ControlChange, 1, 80), ButtonAction.Talk);
        file.Bind(new MidiTrigger("FS-4", 0, MidiKind.ProgramChange, 1, 3), ButtonAction.LineDown);
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());

        fake.Send("FS-4", Down);
        fake.Send("FS-4", [0xC0, 3]);

        Assert.Equal([ButtonAction.Talk, ButtonAction.LineDown], _actions.Select(a => a.Action));
        Assert.All(_actions, a => Assert.False(a.Released.CanBeCanceled));
    }

    /// <summary>Every other end of a hold: the cable, <i>MIDI input</i> off, another profile, the MIDI pane, the board gone.</summary>
    [Theory]
    [InlineData("unplug")]
    [InlineData("off")]
    [InlineData("profile")]
    [InlineData("pane")]
    [InlineData("dispose")]
    public void AHeldAction_IsReleasedWhenItsButtonCanNoLongerSaySo(string end)
    {
        var fake = new FakeMidiSystem("FS-4");
        BindHold();
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());
        fake.Send("FS-4", Down);
        var released = Assert.Single(_actions).Released;
        Assert.False(released.IsCancellationRequested);

        switch (end)
        {
            case "unplug":
                fake.Unplug("FS-4");
                _time.Advance(MidiBoard.RescanEvery);
                break;
            case "off":
                board.Apply(false, Profile());
                break;
            case "profile":
                board.Apply(true, Profile("work"));
                break;
            case "pane":
                board.Hold();
                break;
            case "dispose":
                board.Dispose();
                break;
        }

        Assert.True(released.IsCancellationRequested);
    }

    /// <summary>A binding forgotten while its button is down is still let go.</summary>
    [Fact]
    public void AHeldActionsBindingForgotten_IsStillReleased()
    {
        var fake = new FakeMidiSystem("FS-4");
        BindHold(80);
        BindHold(81);   // keeps the input open
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());
        fake.Send("FS-4", Down);
        new MidiBindings(Profile()).Forget(0);
        board.Reload();

        fake.Send("FS-4", Up);

        Assert.True(Assert.Single(_actions).Released.IsCancellationRequested);
    }

    /// <summary>A press still on the pump as its input closes is let go with it, never left holding the microphone.</summary>
    [Fact]
    public void APressDuringTheClose_IsReleased()
    {
        var fake = new FakeMidiSystem("FS-4");
        BindHold();
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());
        fake.Closing = name => fake.Send(name, Down);

        fake.Unplug("FS-4");
        _time.Advance(MidiBoard.RescanEvery);

        Assert.True(Assert.Single(_actions).Released.IsCancellationRequested);
    }

    /// <summary>A pane's hold taken between a press's judging and its hand-out: the press arrives already let go.</summary>
    [Fact]
    public void AHoldTakenBeforeThePressIsHandedOn_FindsItReleased()
    {
        var fake = new FakeMidiSystem("FS-4");
        BindHold();
        using var board = ActionBoard(fake);
        board.Apply(true, Profile());
        bool held = false;
        board.Changed += () =>
        {
            if (!held)
            {
                held = true;
                board.Hold();
            }
        };

        fake.Send("FS-4", Down);

        Assert.True(Assert.Single(_actions).Released.IsCancellationRequested);
    }

    [Fact]
    public async Task Dispose_ClosesEveryInput_AndEndsALearn()
    {
        var fake = new FakeMidiSystem("FS-4");
        var board = Board(fake);
        board.Apply(false, Profile());
        var learning = board.LearnAsync(CancellationToken.None);
        Assert.True(fake.IsOpen("FS-4"));
        board.Dispose();
        board.Dispose();
        Assert.Null(await learning.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(fake.IsOpen("FS-4"));
    }
}
