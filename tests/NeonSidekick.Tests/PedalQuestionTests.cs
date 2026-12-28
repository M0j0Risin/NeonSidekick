using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// A MIDI button never answers a question for its whole ask (2026-12-27, the last-10 review's #2, #3 and #17): the note typed for it and the View
/// opened off it too, where a press was taken for the page's Esc.
/// </summary>
public sealed class PedalQuestionTests : IDisposable
{
    private readonly TestConsole _console = new();
    private readonly ScriptedInput _input = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ScreenPane _pane;
    private readonly KeySource _keys;
    private readonly MenuPane _menuPane;
    private readonly InputLine _line;

    public PedalQuestionTests()
    {
        _console.Interactive();
        _console.Profile.Width = 100;
        _console.Profile.Height = 40;
        _pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        _keys = new KeySource(_input, TimeSpan.FromMilliseconds(1));
        _menuPane = new MenuPane(_pane, _keys);
        _line = new InputLine(_pane, _keys);
        _pane.Show();
    }

    public void Dispose()
    {
        _pane.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void PressEveryWay()
    {
        _keys.PostButton(ButtonAction.Esc);
        _keys.PostCommand("/echo the pedal spoke");
    }

    /// <summary>The steps in turn, one each time the pane waits for a key with nothing left of the pedal's.</summary>
    private void Steps(params Action[] steps)
    {
        int at = 0;
        _input.OnWait = () =>
        {
            if (_keys.PendingCommands == 0 && at < steps.Length)
            {
                steps[at++]();
            }
        };
    }

    private void Type(string text)
    {
        foreach (char c in text)
        {
            _input.Push(Keys.Char(c));
        }
    }

    [Theory]
    [InlineData(RalphAskKind.Checkpoint)]
    [InlineData(RalphAskKind.ByHand)]
    public async Task ARalphCheckpoint_KeepsItsNote_AndItsView(RalphAskKind kind)
    {
        Steps(
            () => _input.Push(Keys.Char('v'), Keys.Enter),
            PressEveryWay,                                // the changes are open
            () => _input.Push(Keys.Escape),
            () => _input.Push(Keys.Char('r'), Keys.Enter),
            () => Type("the other "),
            PressEveryWay,                                // the note is half typed
            () => { Type("way"); _input.Push(Keys.Enter); });

        var answer = await new RalphCheckpointMenu(_menuPane, _line, kind).AskAsync("a step", "+ a line", CancellationToken.None);

        Assert.Equal(new RalphCheckpointAnswer(RalphCheckpointChoice.Redo, "the other way"), answer);
        Assert.False(_menuPane.Dismissed);
        Assert.False(_pane.PedalOff);   // let go with the ask
    }

    [Fact]
    public async Task APlansApproval_KeepsItsFeedback()
    {
        Steps(
            () => _input.Push(Keys.Char('r'), Keys.Enter),
            () => Type("add "),
            PressEveryWay,
            () => { Type("tests"); _input.Push(Keys.Enter); });

        var verdict = await new PlanApprovalMenu(_menuPane, _line).AskAsync(new PlanPresentation("G", "p.md", 1, ""), CancellationToken.None);

        Assert.Equal((PlanChoice.Refine, "add tests"), (verdict!.Choice, verdict.Feedback));
        Assert.False(_pane.PedalOff);
    }

    /// <summary>A field being typed in is never closed by a press (2026-12-28, the last-10 review's #42): what was typed went with it.</summary>
    [Fact]
    public async Task AFieldBeingTypedIn_KeepsItsText()
    {
        Steps(
            () => Type("half "),
            PressEveryWay,
            () => { Type("done"); _input.Push(Keys.Enter); });

        var typed = await _menuPane.EditAsync(new MenuPage("A setting", ["a value"], "keys"), 0, _line, "", allowEmpty: true, CancellationToken.None);

        Assert.Equal("half done", Assert.IsType<InputResult.Submitted>(typed).Text);
        Assert.False(_menuPane.Dismissed);
        Assert.False(_pane.PedalOff);
    }

    [Fact]
    public async Task AVaultsStarterFiles_AreStillAskedForAfterTheirView()
    {
        bool off = false;
        Steps(
            () => _input.Push(Keys.Enter),   // View, where the cursor starts
            () => _input.Push(Keys.Char('w'), Keys.Enter));

        bool write = await new VaultInitMenu(_menuPane).AskAsync(["a vault"], _ => { off = _pane.PedalOff; return Task.CompletedTask; }, CancellationToken.None);

        Assert.Equal((true, true), (off, write));
        Assert.False(_pane.PedalOff);
    }

    /// <summary>#2: the unsaved arguments' own question; a press closed the whole pane and the edits with it.</summary>
    [Fact]
    public async Task ACommandsUnsavedArguments_AreStillThere_AfterAPress()
    {
        using var settings = new AppSettings(_dir);
        using var speech = new SpeechSession(_ => new FakeSynthesizer { Exists = false }, _ => new FakeAudioPlayback(), new ModelStore(Path.Combine(_dir, "models"), new HttpClient(new StubHttpMessageHandler())));
        var roots = new CustomCommandRoots(Path.Combine(_dir, "profile", "commands"), Path.Combine(_dir, "commands"));
        Directory.CreateDirectory(roots.Profile);
        string path = Path.Combine(roots.Profile, "review.md");
        File.WriteAllText(path, "---\ndescription: R\nargument-hint: <style>\narguments: [style]\n---\nUse it.\n");
        var settingsMenu = new SettingsMenu(new ConsoleWithInput(_pane, _keys), settings, _ => null, _line, new TranscriptRenderer(_pane), speech, _menuPane, _ => null);
        var menu = new CustomCommandsMenu(new CustomCommandCatalog(() => roots, new ManualTimeProvider()).Scan, () => roots, settings, new TranscriptRenderer(_pane), _menuPane, _line, _ => { }, () => null, settingsMenu,
            view: (_, _, _) => Task.CompletedTask);
        Steps(
            () => _input.Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter),
            () => _input.Push(Keys.Char(' '), Keys.Escape),   // the argument's mark flipped, then out: the question
            PressEveryWay,
            () => _input.Push(Keys.Down, Keys.Enter),         // Save
            () => _input.Push(Keys.Escape, Keys.Escape, Keys.Escape));

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.LeaveQuestion(CustomCommandText.ArgumentsLeaveName("/review")), _console.Output);
        Assert.Contains("argument-hint: [style]", File.ReadAllText(path));
    }
}
