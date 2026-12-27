using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The input line's undo and redo, driven as the line's other tests are (2026-11-29, the user's picks): Ctrl+Z undoes a word at a time,
/// Ctrl+Y redoes, on the idle line, the live row and a pane's value; never in a masked field.
/// </summary>
public sealed class InputLineUndoTests : IDisposable
{
    private static readonly ConsoleKeyInfo Undo = new('\x1a', ConsoleKey.Z, false, false, true);
    private static readonly ConsoleKeyInfo Redo = new('\x19', ConsoleKey.Y, false, false, true);
    private readonly TestConsole _console = new TestConsole().Interactive();

    public InputLineUndoTests()
    {
        _console.Profile.Width = 40;
    }

    public void Dispose() => _console.Dispose();

    private static ConsoleKeyInfo[] Chars(string text) => text.Select(Keys.Char).ToArray();

    private static ConsoleKeyInfo ShiftLeft => Keys.Shift(ConsoleKey.LeftArrow);

    private static ConsoleKeyInfo ShiftRight => Keys.Shift(ConsoleKey.RightArrow);

    private (InputLine Line, ScriptedInput Keys, ScreenPane Pane) PaneLine(Func<string, bool>? copy = null, Func<string, MentionResult>? mentions = null, bool clearButton = false)
    {
        _console.Profile.Height = 12;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), new ManualTimeProvider()) { ClearButton = () => clearButton };
        pane.Show();
        var scripted = new ScriptedInput();
        return (new InputLine(pane, new KeySource(scripted, TimeSpan.FromMilliseconds(1)), copyToClipboard: copy, mentions: mentions), scripted, pane);
    }

    private async Task<string> SubmitAsync(InputLine line, bool chat = true, bool mask = false, MentionFolderAction? mentions = null) =>
        Assert.IsType<InputResult.Submitted>(await line.ReadAsync(multiline: !mask, mask: mask, mentions: mentions, editor: chat ? line.Chat : null)).Text;

    [Fact]
    public async Task ATypedWord_IsUndoneInOneStep_AndRedone()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("hello world")).Push(Undo).Push(Keys.Enter);
        Assert.Equal("hello", await SubmitAsync(line));

        keys.Push(Chars("hello world")).Push(Undo, Redo).Push(Keys.Enter);
        Assert.Equal("hello world", await SubmitAsync(line));
    }

    [Fact]
    public async Task ABackspaceRun_IsUndoneInOneStep()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("abc def")).Push(Keys.Backspace, Keys.Backspace, Keys.Backspace).Push(Undo).Push(Keys.Enter);
        Assert.Equal("abc def", await SubmitAsync(line));
    }

    [Fact]
    public async Task EscsClear_IsUndone_AndUpThenShowsTheMessageBefore()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("earlier");
        keys.Push(Chars("junk")).Push(Keys.Escape, Undo).Push(Keys.Enter);
        Assert.Equal("junk", await SubmitAsync(line));

        // The clear's draft entry went with the undo: Up shows the line sent before it, not the very text on the row.
        keys.Push(Chars("draft")).Push(Keys.Escape, Undo, Keys.Up).Push(Keys.Enter);
        Assert.Equal("junk", await SubmitAsync(line));
        Assert.DoesNotContain("draft", line.History);
    }

    /// <summary>
    /// The draft row's ✕ (2026-12-05) clears as Esc does: one step, undone in one Ctrl+Z with the draft entry it remembered, so Up then
    /// shows the line sent before it; without the undo, Up brings the cleared draft back.
    /// </summary>
    [Fact]
    public async Task TheClearButtonsClear_IsUndone_AndUpThenShowsTheMessageBefore()
    {
        var (line, keys, _) = PaneLine(clearButton: true);
        line.Remember("earlier");
        keys.Push(Chars("junk")).PushClick(38, 100).Push(Undo).Push(Keys.Enter);   // the ✕: column 38 of 40 without the ☺
        Assert.Equal("junk", await SubmitAsync(line));

        keys.Push(Chars("draft")).PushClick(38, 100).Push(Undo, Keys.Up).Push(Keys.Enter);
        Assert.Equal("junk", await SubmitAsync(line));
        Assert.DoesNotContain("draft", line.History);

        keys.Push(Chars("gone")).PushClick(38, 100).Push(Keys.Up).Push(Keys.Enter);
        Assert.Equal("gone", await SubmitAsync(line));
    }

    /// <summary>On a reply's live row (2026-12-05) the ✕ clears too (Esc is the watcher's there): the draft remembered, one Ctrl+Z brings it back.</summary>
    [Fact]
    public async Task OnTheLiveRow_TheClearButton_Clears_AndOneUndoBringsItBack()
    {
        var (line, _, _) = PaneLine(clearButton: true);
        var chat = line.Chat;
        chat.BeginLive();
        foreach (var c in "hi there")
        {
            await chat.FeedAsync(new InputEvent.Key(Keys.Char(c)), CancellationToken.None);
        }

        Assert.Equal(EditOutcome.Handled, await chat.FeedAsync(new InputEvent.Click(38, 100, MouseButton.Left), CancellationToken.None));
        Assert.Equal("", chat.Text);
        Assert.Contains("hi there", line.History);

        await chat.FeedAsync(new InputEvent.Key(Undo), CancellationToken.None);
        Assert.Equal("hi there", chat.Text);
        Assert.DoesNotContain("hi there", line.History);
    }

    [Fact]
    public async Task ACut_IsUndone_TheTextBackSelected()
    {
        var copied = new List<string>();
        var (line, keys, _) = PaneLine(copy: text => { copied.Add(text); return true; });
        keys.Push(Chars("abcdef")).Push(Keys.Home, Keys.Right, ShiftRight, ShiftRight, ShiftRight, Keys.Ctrl(ConsoleKey.X), Undo).Push(Chars("X")).Push(Keys.Enter);
        Assert.Equal("aXef", await SubmitAsync(line));   // "bcd" back selected, then typed over
        Assert.Equal(["bcd"], copied);
    }

    [Fact]
    public async Task TypingOverASelection_IsOneStep_AndItsUndoSelectsTheWordAgain()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("a dog")).Push(ShiftLeft, ShiftLeft, ShiftLeft).Push(Chars("cat")).Push(Undo).Push(Chars("X")).Push(Keys.Enter);
        Assert.Equal("a X", await SubmitAsync(line));
    }

    [Fact]
    public async Task APasteToken_ComesBack_AndStillExpandsOnSend()
    {
        var (line, keys, _) = PaneLine();
        string block = string.Join("\n", Enumerable.Range(1, 5).Select(i => "line " + i));
        keys.Push(Chars("q ")).PushPaste(block).Push(Keys.Ctrl(ConsoleKey.A), Keys.Delete, Undo, Keys.End).Push(Keys.Enter);
        Assert.Equal("q " + block, await SubmitAsync(line));
    }

    [Fact]
    public async Task ANewEdit_ClearsRedo()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("ab cd")).Push(Undo).Push(Chars("x")).Push(Redo).Push(Keys.Enter);
        Assert.Equal("abx", await SubmitAsync(line));
    }

    [Fact]
    public async Task AfterASubmit_UndoGivesNothingBack()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("first")).Push(Keys.Enter);
        Assert.Equal("first", await SubmitAsync(line));

        keys.Push(Undo).Push(Chars("z")).Push(Keys.Enter);
        Assert.Equal("z", await SubmitAsync(line));
    }

    [Fact]
    public async Task UpAndDown_BackToTheDraft_KeepItsUndo_AndUpThenUndo_LeavesTheRecalledLine()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("old");
        keys.Push(Chars("draft one")).Push(Keys.Up, Keys.Down, Undo).Push(Keys.Enter);
        Assert.Equal("draft", await SubmitAsync(line));

        keys.Push(Chars("new")).Push(Keys.Up, Undo).Push(Keys.Enter);
        Assert.Equal("draft", await SubmitAsync(line));   // the newest line, recalled; the undo had nothing of its own
    }

    [Fact]
    public async Task AnEditOnARecalledLine_UndoesOnlyBackToTheRecalledText()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("old");
        keys.Push(Keys.Up).Push(Chars(" more")).Push(Undo, Undo).Push(Keys.Enter);
        Assert.Equal("old", await SubmitAsync(line));
    }

    [Fact]
    public async Task UpEscUpDown_GivesTheClearedLinesStacks_NeverTheFirstDrafts()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("old");
        // "first" set aside, "old" recalled and cleared (the walk over), Up sets the empty line aside, Down brings it back with the Esc's step.
        keys.Push(Chars("first")).Push(Keys.Up, Keys.Escape, Keys.Up, Keys.Down, Undo).Push(Keys.Enter);
        Assert.Equal("old", await SubmitAsync(line));
    }

    /// <summary>Each draft set aside keeps an undo of its own (2026-12-27, the last-10 review's #10); one with none gets nobody else's.</summary>
    [Fact]
    public async Task AnEditedRecalledLine_AndTheDraftBeforeIt_KeepAnUndoEach()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("old");
        keys.Push(Chars("draft one")).Push(Keys.Up).Push(Chars(" more")).Push(Keys.Down, Undo).Push(Keys.Enter);
        Assert.Equal("draft", await SubmitAsync(line));

        line.Remember("old");
        keys.Push(Chars("mine")).Push(Keys.Up).Push(Chars(" more")).Push(Keys.Down, Keys.Up, Undo).Push(Keys.Enter);
        Assert.Equal("old", await SubmitAsync(line));

        line.Chat.Load("");
        line.Remember("old");
        keys.Push(Keys.Up).Push(Chars(" more")).Push(Keys.Up, Keys.Down, Keys.Down, Undo).Push(Keys.Enter);
        Assert.Equal("old", await SubmitAsync(line));   // nothing but the blank it was recalled over: it stays, its undo too
    }

    [Fact]
    public async Task AMaskedField_HasNoUndo()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("pw")).Push(Undo).Push(Keys.Enter);   // review #61: Undo alone, so a working undo would show
        Assert.Equal("pw", await SubmitAsync(line, chat: false, mask: true));
    }

    [Fact]
    public async Task APaneValuesUndo_LeavesTheChatDraftAlone()
    {
        var (line, keys, _) = PaneLine();
        line.Chat.Load("chat draft");
        keys.Push(Chars("value")).Push(Undo).Push(Chars("v")).Push(Keys.Enter);
        Assert.Equal("v", await SubmitAsync(line, chat: false));
        Assert.Equal("chat draft", line.Chat.Text);
    }

    [Fact]
    public async Task ALoadedPrompt_OverADraft_IsUndoneBackToTheDraft_AndItsRememberedDraftGoes()
    {
        var (line, keys, _) = PaneLine();
        line.Remember("earlier");
        line.Chat.Load("draft");
        bool remembered = line.RememberDraft("draft");
        Assert.True(remembered);
        line.Chat.Load("prompt", rememberedOld: remembered);
        keys.Push(Undo, Keys.Up).Push(Keys.Enter);
        Assert.Equal("earlier", await SubmitAsync(line));   // the draft back, and Up past it to the line before
    }

    [Fact]
    public async Task ACompletionUndone_PutsThePartialWordBack_WithItsListOpen()
    {
        var (line, keys, pane) = PaneLine(mentions: q => new MentionResult(FileOutcome.Ok, q.StartsWith('t') ? ["test.txt", "top.txt"] : [], false));
        int waits = 0;
        keys.Push(Chars("@t")).Push(Keys.Tab);
        keys.OnWait = () =>
        {
            switch (waits++)
            {
                case 0:
                    Assert.False(pane.OverlayOpen);
                    keys.Push(Undo);
                    break;
                case 1:
                    Assert.True(pane.OverlayOpen);   // the list over "@t" again, to pick another
                    keys.Push(Keys.Down, Keys.Tab, Keys.Enter);
                    break;
            }
        };

        Assert.Equal("@top.txt", (await SubmitAsync(line, mentions: MentionFolderAction.Apply)).TrimEnd());
    }

    [Fact]
    public async Task ADoubleClickedPick_IsUndoneAsTabsIs()
    {
        var (line, keys, pane) = PaneLine(mentions: q => new MentionResult(FileOutcome.Ok, q.StartsWith('t') ? ["test.txt", "top.txt"] : [], false));
        int waits = 0;
        keys.Push(Chars("@t"));
        keys.OnWait = () =>
        {
            switch (waits++)
            {
                case 0:
                    keys.PushClick(5, 100 - pane.OverlayRows + 1);
                    break;
                case 1:
                    keys.PushClick(9, 100 - pane.OverlayRows + 1);   // the pair: top.txt applied
                    break;
                case 2:
                    Assert.False(pane.OverlayOpen);
                    keys.Push(Undo);
                    break;
                case 3:
                    Assert.True(pane.OverlayOpen);
                    keys.Push(Keys.Escape, Keys.Enter);
                    break;
            }
        };

        Assert.Equal("@t", await SubmitAsync(line, mentions: MentionFolderAction.Apply));
    }

    [Fact]
    public async Task AShortBurst_JoinsTheTypedWord_AndTwoChunksOfOnePaste_AreOneStep()
    {
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("x he")).PushPaste("llo").Push(Undo).Push(Keys.Enter);
        Assert.Equal("x", await SubmitAsync(line));

        keys.Push(Chars("x ")).PushPaste("0123456789").PushPaste("abcdefghij", continues: true).Push(Undo).Push(Keys.Enter);
        Assert.Equal("x", await SubmitAsync(line));
    }

    [Fact]
    public async Task OnTheLiveRow_UndoAndRedoWork_AndAPrivateEndForgetsTheStacks()
    {
        var (line, _, _) = PaneLine();
        var chat = line.Chat;
        chat.BeginLive();
        foreach (var c in "hi there")
        {
            await chat.FeedAsync(new InputEvent.Key(Keys.Char(c)), CancellationToken.None);
        }

        await chat.FeedAsync(new InputEvent.Key(Undo), CancellationToken.None);
        Assert.Equal("hi", chat.Text);
        await chat.FeedAsync(new InputEvent.Key(Redo), CancellationToken.None);
        Assert.Equal("hi there", chat.Text);

        chat.ForgetWalk();
        await chat.FeedAsync(new InputEvent.Key(Undo), CancellationToken.None);
        Assert.Equal("hi there", chat.Text);
    }

    [Fact]
    public async Task ADrag_RecordsNoStep_AndMakesNoStacks()
    {
        var (line, _, _) = PaneLine();
        var editor = line.Chat;
        editor.Load("");
        await editor.FeedAsync(new InputEvent.Drag(4, 100), CancellationToken.None);
        await editor.FeedAsync(new InputEvent.Wheel(4, 100, 1), CancellationToken.None);
        Assert.False(editor.HasUndo);
    }

    [Fact]
    public async Task TypeAhead_WithUndo_ReplaysToTheDraftBeforeTheStep()
    {
        var (line, keys, _) = PaneLine();
        var replay = new List<InputEvent>();
        replay.AddRange("hi ab".Select(c => new InputEvent.Key(Keys.Char(c))));
        replay.Add(new InputEvent.Key(Undo));
        keys.Push(Keys.Enter);
        var result = await line.ReadAsync(multiline: true, replay: replay, editor: line.Chat);
        Assert.Equal("hi", Assert.IsType<InputResult.Submitted>(result).Text);
    }

    [Fact]
    public async Task AReplayAsOneStep_IsUndoneWhole()
    {
        // Review #101 (2026-11-29): a /draft file or a photo's path replayed is one undo step; what is typed after it is its own.
        var (line, keys, _) = PaneLine();
        var replay = "hi ab".Select(c => (InputEvent)new InputEvent.Key(Keys.Char(c))).ToList();
        keys.Push(Chars("z")).Push(Undo, Undo).Push(Chars("q")).Push(Keys.Enter);
        var result = await line.ReadAsync(multiline: true, replay: replay, replayOneStep: true, editor: line.Chat);
        Assert.Equal("q", Assert.IsType<InputResult.Submitted>(result).Text);
    }

    [Fact]
    public async Task FastTyping_InContinuingBursts_IsUndoneAWordAtATime()
    {
        // Review #27 (2026-11-29): Windows Terminal's short continuing bursts are typing, not a paste step each.
        var (line, keys, _) = PaneLine();
        keys.Push(Chars("x ")).PushPaste("he").PushPaste("llo", continues: true).Push(Undo).Push(Keys.Enter);
        Assert.Equal("x", await SubmitAsync(line));   // the space starts the word's step, as typed keys do; before, "llo" was a paste step of its own
    }
}
