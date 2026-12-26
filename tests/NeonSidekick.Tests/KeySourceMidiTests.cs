using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// A MIDI button's line through the keys (2026-11-12, the MIDI plan, <see cref="KeySource.PostCommand"/>): the idle read wakes and returns it
/// as a command chord's event marked MIDI; the watcher under a reply hands it to the line hook as a chord's line and says it took it;
/// with no hook it is dropped, never left to fire at the next idle line.
/// </summary>
public sealed class KeySourceMidiTests
{
    private static readonly TimeSpan FastPoll = TimeSpan.FromMilliseconds(1);

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task PostCommand_WakesTheIdleRead_AsAMidiCommand()
    {
        var keys = new KeySource(new ScriptedInput(), FastPoll);
        var reading = keys.ReadInputAsync(CancellationToken.None);
        await Task.Delay(20);
        Assert.False(reading.IsCompleted);

        keys.PostCommand("/tts toggle");
        var e = await reading.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new InputEvent.Command("/tts toggle", Midi: true), e);
        Assert.Equal(0, keys.PendingCommands);
    }

    [Fact]
    public async Task PostCommand_UnderAReply_IsTheLineHooksChordLine_AndItIsFlashed()
    {
        var keys = new KeySource(new ScriptedInput(), FastPoll);
        var taken = new List<string>();
        keys.MidiTaken = taken.Add;
        var offered = new List<KeySource.WatchedLine>();
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token, null, null, onLine: line => { offered.Add(line); return Task.FromResult(true); });

        keys.PostCommand("/midi list");
        await WaitUntilAsync(() => offered.Count == 1);
        await stop.CancelAsync();
        await watch;

        var line = Assert.Single(offered);
        Assert.True(line.Chord);
        Assert.Equal("/midi list", line.Text);
        Assert.NotNull(line.Line);
        Assert.Equal(["/midi list"], taken);
    }

    /// <summary>With no keyboard, a button's line under a reply still reaches the line hook: it wakes the wait (2026-11-14, the review's #5).</summary>
    [Fact]
    public async Task PostCommand_UnderAReply_WithNoKeyboard_ReachesTheLineHook()
    {
        var keys = new KeySource(new ScriptedInput { NoKeyboard = true }, FastPoll);
        var offered = new List<KeySource.WatchedLine>();
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token, null, null, onLine: line => { lock (offered) { offered.Add(line); } return Task.FromResult(true); });
        await WaitUntilAsync(() => keys.Watching);
        await Task.Delay(20);   // into the no-keyboard wait

        keys.PostCommand("/midi list");
        await WaitUntilAsync(() => { lock (offered) { return offered.Count == 1; } });
        keys.PostCommand("/tts toggle");   // the wait re-armed: a second line wakes it too
        await WaitUntilAsync(() => { lock (offered) { return offered.Count == 2; } });
        await stop.CancelAsync();
        await watch.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["/midi list", "/tts toggle"], offered.Select(l => l.Text));
        Assert.All(offered, l => Assert.True(l.Chord));
    }

    // ----- The actions (2026-12-26) -----

    private static KeySource Keys2(ManualTimeProvider time, bool keyboard = true) => new(new ScriptedInput { NoKeyboard = !keyboard }, FastPoll, time);

    [Fact]
    public async Task PostButton_KeepsItsPlaceAmongTheCommands_AndAStalePressIsDropped_NotACommand()
    {
        var time = new ManualTimeProvider();
        var keys = Keys2(time);
        keys.PostCommand("/tts");
        keys.PostButton(ButtonAction.Top);
        keys.PostCommand("/voice");
        Assert.Equal("/tts", Assert.IsType<InputEvent.Command>(await keys.ReadInputAsync(CancellationToken.None)).Line);
        Assert.Equal(ButtonAction.Top, Assert.IsType<InputEvent.ButtonPress>(await keys.ReadInputAsync(CancellationToken.None)).Action);

        keys.PostButton(ButtonAction.Talk);
        time.Advance(KeySource.ButtonStaleAfter);
        keys.PostButton(ButtonAction.Esc);
        time.Advance(TimeSpan.FromMilliseconds(1));   // the talk is late now, the Esc isn't, and a command never is
        Assert.Equal("/voice", Assert.IsType<InputEvent.Command>(await keys.ReadInputAsync(CancellationToken.None)).Line);
        Assert.Equal(ButtonAction.Esc, Assert.IsType<InputEvent.ButtonPress>(await keys.ReadInputAsync(CancellationToken.None)).Action);
    }

    [Fact]
    public void PostButton_ARepeat_WaitsForTheOneBefore()
    {
        var keys = Keys2(new ManualTimeProvider());
        keys.PostButton(ButtonAction.LineDown);
        keys.PostButton(ButtonAction.LineDown, repeat: true);
        Assert.Equal(1, keys.PendingCommands);
        keys.PostButton(ButtonAction.LineUp, repeat: true);
        keys.PostButton(ButtonAction.LineDown);   // a press always counts
        Assert.Equal(3, keys.PendingCommands);
    }

    /// <summary>Esc under a watch: the soft cancel first, then the cancel; with a keyboard or none.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEscButton_UnderAWatch_IsSoftFirst_ThenCancels(bool keyboard)
    {
        var keys = Keys2(new ManualTimeProvider(), keyboard);
        int soft = 0;
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token, null, null, softCancel: () => Interlocked.Increment(ref soft) == 1);

        keys.PostButton(ButtonAction.Esc);
        await WaitUntilAsync(() => Volatile.Read(ref soft) == 1);
        Assert.False(turn.IsCancellationRequested);
        keys.PostButton(ButtonAction.Esc);

        Assert.Equal(Interrupt.Cancel, await watch.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(turn.IsCancellationRequested);
    }

    /// <summary>A watch Esc doesn't cancel (a connect's spinner) takes no Esc button either.</summary>
    [Fact]
    public async Task AnEscButton_WhereEscDoesNotCancel_IsNothing()
    {
        var keys = Keys2(new ManualTimeProvider());
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token, null, null, cancel: k => k.Key == ConsoleKey.C);
        keys.PostButton(ButtonAction.Esc);
        await WaitUntilAsync(() => keys.PendingCommands == 0);
        await stop.CancelAsync();
        Assert.Equal(Interrupt.None, await watch);
        Assert.False(turn.IsCancellationRequested);
    }

    /// <summary>In a listen (a watch with an accept key) talk and send are "done"; a held talk is not.</summary>
    [Theory]
    [InlineData(ButtonAction.Talk, true)]
    [InlineData(ButtonAction.Send, true)]
    [InlineData(ButtonAction.TalkHold, false)]
    public async Task TalkAndSend_InAListen_AreTheAcceptKey(ButtonAction action, bool accepts)
    {
        var keys = Keys2(new ManualTimeProvider());
        var hooked = new List<ButtonAction>();
        keys.OnButton = (a, _) => hooked.Add(a);
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        using var finish = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token, k => k.Key == ConsoleKey.F4, finish);
        keys.PostButton(action);
        await WaitUntilAsync(() => keys.PendingCommands == 0);
        await stop.CancelAsync();

        Assert.Equal(accepts ? Interrupt.Accept : Interrupt.None, await watch);
        Assert.Equal(accepts, finish.IsCancellationRequested);
        Assert.Empty(hooked);
    }

    /// <summary>Under a reply the scrolls and the talks are the screen's, with the press's own release; send with no live row is nothing.</summary>
    [Fact]
    public async Task TheRest_UnderAWatch_GoToTheScreen_WithTheirRelease()
    {
        var keys = Keys2(new ManualTimeProvider());
        var hooked = new List<(ButtonAction, CancellationToken)>();
        keys.OnButton = (a, released) => hooked.Add((a, released));
        using var held = new CancellationTokenSource();
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token);
        keys.PostButton(ButtonAction.PageUp);
        keys.PostButton(ButtonAction.Send);
        keys.PostButton(ButtonAction.TalkHold, held.Token);
        await WaitUntilAsync(() => hooked.Count == 2);
        await stop.CancelAsync();
        await watch;

        Assert.Equal([(ButtonAction.PageUp, CancellationToken.None), (ButtonAction.TalkHold, held.Token)], hooked);
    }

    [Fact]
    public async Task PostCommand_UnderAWatchWithNoHook_IsDropped()
    {
        var keys = new KeySource(new ScriptedInput(), FastPoll);
        using var turn = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        var watch = keys.WatchAsync(turn, stop.Token);
        keys.PostCommand("/clear");
        await WaitUntilAsync(() => keys.PendingCommands == 0);
        await stop.CancelAsync();
        await watch;

        using var none = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        Assert.Null(await keys.ReadInputAsync(none.Token));
    }
}
