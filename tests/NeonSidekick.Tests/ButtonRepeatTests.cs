using NeonSidekick.Midi;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>A held line scroll's repeat (2026-12-26, <see cref="ButtonRepeat"/>), on the manual clock.</summary>
public sealed class ButtonRepeatTests : IDisposable
{
    private readonly ManualTimeProvider _time = new();
    private readonly List<ButtonAction> _steps = [];
    private readonly ButtonRepeat _repeat;

    public ButtonRepeatTests() => _repeat = new ButtonRepeat(_time, _steps.Add);

    public void Dispose() => _repeat.Dispose();

    [Fact]
    public void AHeldLineScroll_RepeatsAfterTheDelay_UntilItsRelease()
    {
        using var held = new CancellationTokenSource();
        _repeat.Press(ButtonAction.LineDown, held.Token);
        _time.Advance(ButtonRepeat.Delay - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_steps);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Single(_steps);
        _time.Advance(ButtonRepeat.Every * 3);
        Assert.Equal(Enumerable.Repeat(ButtonAction.LineDown, 4), _steps);

        held.Cancel();
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(4, _steps.Count);
    }

    [Fact]
    public void AnotherScroll_EndsIt_AndItsOwnReleaseIsNothingToTheNext()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        _repeat.Press(ButtonAction.LineDown, first.Token);
        _repeat.Press(ButtonAction.LineUp, second.Token);
        first.Cancel();
        _time.Advance(ButtonRepeat.Delay);
        Assert.Equal([ButtonAction.LineUp], _steps);

        _repeat.Press(ButtonAction.Esc, CancellationToken.None);   // no scroll: it goes on
        _time.Advance(ButtonRepeat.Every);
        Assert.Equal(2, _steps.Count);
        _repeat.Press(ButtonAction.PageUp, CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(2, _steps.Count);
    }

    [Fact]
    public void WithNoReleaseToWaitFor_OrOneAlreadyHere_OrDisposed_NothingRepeats()
    {
        using var gone = new CancellationTokenSource();
        gone.Cancel();
        _repeat.Press(ButtonAction.LineDown, CancellationToken.None);   // a program change
        _repeat.Press(ButtonAction.LineDown, gone.Token);
        using var held = new CancellationTokenSource();
        _repeat.Press(ButtonAction.TalkHold, held.Token);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(_steps);

        _repeat.Press(ButtonAction.LineDown, held.Token);
        _repeat.Dispose();
        _repeat.Press(ButtonAction.LineDown, held.Token);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(_steps);
    }
}
