using NeonSidekick.UI;
using Xunit;
using static NeonSidekick.UI.LineUndo;

namespace NeonSidekick.Tests;

/// <summary>The input line's undo stacks on their own (2026-11-29, the user's picks): word-sized steps, the caps, redo and the walk's set-aside.</summary>
public sealed class LineUndoTests
{
    // Types `text` at the end of `draft` one character at a time, recording each as the editor would.
    private static string Type(LineUndo undo, string draft, string text, bool overSelection = false)
    {
        foreach (char c in text)
        {
            var before = new Snapshot(draft, draft.Length, -1);
            draft += c;
            undo.Record(before, StepKind.Typing, draft.Length, c, c, startsRun: overSelection);
            overSelection = false;
        }

        return draft;
    }

    [Fact]
    public void ATypedWord_IsOneStep_AndABlankAfterAWordStartsTheNext()
    {
        var undo = new LineUndo();
        string draft = Type(undo, "", "hello world");

        Assert.Equal(2, undo.UndoCount);   // "hello" and " world"
        Assert.True(undo.TryUndo(new Snapshot(draft, draft.Length, -1), out var step));
        Assert.Equal("hello", step.State.Text);
        Assert.True(undo.TryUndo(step.State, out step));
        Assert.Equal("", step.State.Text);
        Assert.False(undo.TryUndo(step.State, out _));
    }

    [Fact]
    public void Redo_GivesBackWhatUndoTook_AndANewEditClearsIt()
    {
        var undo = new LineUndo();
        string draft = Type(undo, "", "cat");
        Assert.True(undo.TryUndo(new Snapshot(draft, 3, -1), out var step));
        Assert.Equal("", step.State.Text);
        Assert.True(undo.TryRedo(step.State, out step));
        Assert.Equal("cat", step.State.Text);
        Assert.Equal(3, step.State.Cursor);

        Assert.True(undo.TryUndo(step.State, out step));
        Type(undo, step.State.Text, "d");
        Assert.False(undo.CanRedo);
    }

    [Fact]
    public void ABackspaceRun_IsOneStep_ButBackspaceThenDelete_AreTwo()
    {
        var undo = new LineUndo();
        undo.Record(new Snapshot("abcd", 4, -1), StepKind.DeletingBack, 3, 'd', 'd');
        undo.Record(new Snapshot("abc", 3, -1), StepKind.DeletingBack, 2, 'c', 'c');
        Assert.Equal(1, undo.UndoCount);

        // At the same spot, Delete leaves the cursor where Backspace left it: still a step of its own.
        undo.Record(new Snapshot("ab", 2, -1), StepKind.DeletingForward, 2, 'x', 'x');
        Assert.Equal(2, undo.UndoCount);
    }

    [Fact]
    public void TypingOverASelection_StartsItsOwnRun_AndKeepsTheAnchor()
    {
        var undo = new LineUndo();
        Type(undo, "", "a ");
        // "dog" selected (2..5) and typed over with "cat": the first letter starts a run, the next two join it.
        undo.Record(new Snapshot("a dog", 5, 2), StepKind.Typing, 3, 'c', 'c', startsRun: true);
        undo.Record(new Snapshot("a c", 3, -1), StepKind.Typing, 4, 'a', 'a');
        undo.Record(new Snapshot("a ca", 4, -1), StepKind.Typing, 5, 't', 't');

        Assert.True(undo.TryUndo(new Snapshot("a cat", 5, -1), out var step));
        Assert.Equal(new Snapshot("a dog", 5, 2), step.State);
    }

    [Fact]
    public void AnOtherStep_NeverJoins_AndAContinuingPasteJoinsThePasteBeforeIt()
    {
        var undo = new LineUndo();
        undo.Record(new Snapshot("", 0, -1), StepKind.Other, 1);
        undo.Record(new Snapshot("x", 1, -1), StepKind.Other, 2);
        Assert.Equal(2, undo.UndoCount);

        undo.Record(new Snapshot("xy", 2, -1), StepKind.Paste, 10);
        undo.Record(new Snapshot("xy01234567", 10, -1), StepKind.Paste, 20, continues: true);
        Assert.Equal(3, undo.UndoCount);
        undo.Record(new Snapshot("xy0123456789abcdefghij", 20, -1), StepKind.Paste, 25);   // a new paste
        Assert.Equal(4, undo.UndoCount);
    }

    [Fact]
    public void AContinuingTypedBurst_JoinsAPasteBeforeIt_ElseTheTypingRule()
    {
        // Review #27 (2026-11-29): a paste's short tail joins the paste; fast typing's continuing bursts join as typing does, split at a space.
        var undo = new LineUndo();
        undo.Record(new Snapshot("", 0, -1), StepKind.Paste, 10);
        undo.Record(new Snapshot("0123456789", 10, -1), StepKind.Typing, 12, 'a', 'b', continues: true);
        Assert.Equal(1, undo.UndoCount);
        undo.Record(new Snapshot("0123456789ab", 12, -1), StepKind.Typing, 13, 'c', 'c');   // not continuing: a step of its own
        Assert.Equal(2, undo.UndoCount);
        undo.Record(new Snapshot("0123456789abc", 13, -1), StepKind.Typing, 15, 'd', 'e', continues: true);
        Assert.Equal(2, undo.UndoCount);
        undo.Record(new Snapshot("0123456789abcde", 15, -1), StepKind.Typing, 17, ' ', 'f', continues: true);   // a space after a word
        Assert.Equal(3, undo.UndoCount);
    }

    [Fact]
    public void AfterAnUndo_TheNextTypingStartsAStepOfItsOwn()
    {
        var undo = new LineUndo();
        string draft = Type(undo, "", "ab");
        undo.Record(new Snapshot(draft, 2, -1), StepKind.Other, 0);
        Assert.True(undo.TryUndo(new Snapshot("", 0, -1), out var step));
        Type(undo, step.State.Text, "c");
        Assert.Equal(2, undo.UndoCount);
    }

    [Fact]
    public void TheStepCap_DropsTheOldest()
    {
        var undo = new LineUndo();
        for (int i = 0; i < MaxSteps + 20; i++)
        {
            undo.Record(new Snapshot(new string('x', i), i, -1), StepKind.Other, i + 1);
        }

        Assert.Equal(MaxSteps, undo.UndoCount);
        Snapshot state = new(new string('x', MaxSteps + 20), MaxSteps + 20, -1);
        while (undo.TryUndo(state, out var step))
        {
            state = step.State;
        }

        Assert.Equal(20, state.Text.Length);   // the first 20 steps went
    }

    [Fact]
    public void TheCharacterBudget_DropsTheOldestSteps()
    {
        var undo = new LineUndo();
        string draft = new('x', 20_000);
        for (int i = 0; i < MaxSteps; i++)
        {
            undo.Record(new Snapshot(draft, draft.Length, -1), StepKind.Other, draft.Length);
        }

        Assert.True(undo.Chars <= MaxChars);
        Assert.Equal(MaxChars / 20_000, undo.UndoCount);
        Assert.True(undo.TryUndo(new Snapshot(draft, 0, -1), out _));
        Assert.True(undo.Chars <= MaxChars);
    }

    [Fact]
    public void DetachAndAttach_SetTheStacksAsideAndBack()
    {
        var undo = new LineUndo();
        Type(undo, "", "draft");
        var aside = undo.Detach();
        Assert.False(undo.CanUndo);

        Type(undo, "recalled", "!");
        undo.Clear();
        undo.Attach(aside);
        Assert.True(undo.TryUndo(new Snapshot("draft", 5, -1), out var step));
        Assert.Equal("", step.State.Text);
    }

    [Fact]
    public void AMarkedStep_KeepsItsMark_ThroughUndoAndRedo_UnlessUnmarked()
    {
        var undo = new LineUndo();
        undo.Record(new Snapshot("old", 3, -1), StepKind.Other, 0, remembered: "old");
        Assert.True(undo.TryUndo(new Snapshot("", 0, -1), out var step));
        Assert.Equal("old", step.Remembered);
        Assert.True(undo.TryRedo(step.State, out step));
        Assert.Equal("old", step.Remembered);
        undo.UnmarkTop();
        Assert.True(undo.TryUndo(step.State, out step));
        Assert.Null(step.Remembered);
    }
}
