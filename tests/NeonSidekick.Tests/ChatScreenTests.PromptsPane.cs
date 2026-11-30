using NeonSidekick.App;
using NeonSidekick.Prompts;
using NeonSidekick.UI;
using Xunit;

namespace NeonSidekick.Tests;

// The prompts pane's buttons in the lists' order, from draft (f) and to draft (t), and Shift+Del on every ⊠ clear all that asks
// (2026-11-29, the user's picks).
public sealed partial class ChatScreenTests
{
    private static readonly ConsoleKeyInfo PromptsShiftDelete = new('\0', ConsoleKey.Delete, shift: true, alt: false, control: false);
    private static readonly ConsoleKeyInfo PromptsShiftBackspace = new('\0', ConsoleKey.Backspace, shift: true, alt: false, control: false);

    [Fact]
    public void Prompts_TheButtons_AreInTheListsOrder_ThenThePanesOwn()
    {
        Assert.Equal(["⊕ add", "✎ edit", SavedPromptText.RemoveButton, QueueMenu.ClearAllButton, "⇪ from draft", "↧ to draft", "» as command"],
            SavedPromptsMenu.Buttons.Select(b => b.Title));
        Assert.Equal('f', SavedPromptText.FromDraftKey);
        Assert.Equal('t', SavedPromptText.ToDraftKey);
        Assert.Equal(ConsoleKey.Delete, SavedPromptsMenu.Buttons[3].NamedKey);
        Assert.Equal(ConsoleModifiers.Shift, SavedPromptsMenu.Buttons[3].NamedModifiers);
        Assert.Equal("Enter = send · e = edit · r = remove · f = from draft · t = to draft · " + MenuFilter.TypeOrShiftAndCloseKeys, SavedPromptText.PaneKeys);
        Assert.Equal("No prompts yet: a adds one, and f adds the draft.", SavedPromptText.EmptyRow);
        Assert.Equal("📣 Prompts", SavedPromptText.PaneTitle);
    }

    /// <summary>Every ⊠ clear all that asks has Shift+Del (2026-11-29, the user's pick); the queue's, which empties at once, doesn't.</summary>
    [Fact]
    public void ClearAll_HasShiftDel_OnTheListsThatAsk_NotTheQueue()
    {
        foreach (var buttons in new[] { SavedPromptsMenu.Buttons, BrowserLinksMenu.Buttons, YouTubeSavedMenu.Buttons, SkillsMenu.VersionButtons })
        {
            var clear = Assert.Single(buttons, b => b.Title == QueueMenu.ClearAllButton);
            Assert.Equal(ConsoleKey.Delete, clear.NamedKey);
            Assert.Equal(ConsoleModifiers.Shift, clear.NamedModifiers);
            Assert.Equal(QueueMenu.ClearAllKey, clear.Key);   // the letter stays beside the chord
        }

        Assert.DoesNotContain(QueueMenu.Buttons(send: true, modes: null), b => b.NamedKey == ConsoleKey.Delete);
    }

    /// <summary>A plain <c>s</c> filters now (save draft's key until 2026-11-29): the matching prompt is sent, nothing saved.</summary>
    [Fact]
    public async Task Prompts_APlainS_Filters_NoLongerSavesTheDraft()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        SavePrompts("Review the diff", "Summarize this.");
        _chat.EnqueueText("Done.");
        StepsWhenIdle(
            Line("/prompts"),
            Key(Keys.Char('s')),
            Key(Keys.Char('u')),
            Key(Keys.Enter),   // the one match sent
            Line("/exit"));

        await RunAsync();

        Assert.Equal(2, SavedPromptsHere().List().Count);
        Assert.Single(_chat.Requests);
        Assert.Equal("Summarize this.", UserText(_chat.Requests[0]));
    }

    /// <summary>Shift+Del presses ⊠ clear all (2026-11-29): the question, cursor on No; a yes empties the list.</summary>
    [Fact]
    public async Task Prompts_ShiftDel_AsksToClearAll_AndAYesEmptiesTheList()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        SavePrompts("One", "Two");
        PushLine("/prompts");
        _console.Input.PushKey(PromptsShiftDelete);
        PickYes();
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(SavedPromptText.ClearPrompt(2), output);
        Assert.Contains(SavedPromptText.Cleared(2), output);
        Assert.Empty(SavedPromptsHere().List());
    }

    /// <summary>Shift+Backspace with no filter typed is Shift+Del (2026-11-29); a No keeps the list.</summary>
    [Fact]
    public async Task Prompts_ShiftBackspace_AsksToClearAll_AndANoKeepsThem()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        SavePrompts("One", "Two");
        PushLine("/prompts");
        _console.Input.PushKey(PromptsShiftBackspace);
        _console.Input.PushKey(Keys.Enter);   // No
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(SavedPromptText.ClearPrompt(2), output);
        Assert.Equal(2, SavedPromptsHere().List().Count);
    }

    /// <summary>Plain Del still removes the highlighted prompt, asking (2026-11-29: Shift+Del is the clear all).</summary>
    [Fact]
    public async Task Prompts_PlainDel_StillRemovesOne()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        SavePrompts("One", "Two");
        PushLine("/prompts");
        _console.Input.PushKey(Keys.Delete);
        PickYes();
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.DoesNotContain(SavedPromptText.ClearPrompt(2), output);
        Assert.Equal(["Two"], SavedPromptsHere().List().Select(p => p.Text));
    }
}
