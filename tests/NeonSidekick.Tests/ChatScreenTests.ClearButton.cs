using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Emojis;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The draft row's buttons on the screen (2026-12-05, the user's asks): the ✕ clears the draft as Esc does (↑ or Ctrl+Z brings it back),
/// at the idle line and under a reply, which runs on; the ☺ and Ctrl+J open the picker over a reply, the pick landing in the live draft;
/// and <c>/comfy imagine</c> under <c>Interface › Show thumbnails</c> off draws nothing in the transcript.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The screen at 120 columns with the cursor's row at 100, so a click on the input row lands, and the two buttons as asked.</summary>
    private void ButtonsFixture(bool clear, bool emoji)
    {
        _console.Profile.Height = 40;
        _console.Profile.Width = 120;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _settings.Update(d => { d.ClearButton = clear; d.EmojiPicker = emoji; });
    }

    private string LastUserText(int request) => _chat.Requests[request].Last(m => m.Role == ChatRole.User).Text;

    /// <summary>Both on: the ✕ at column 116 (the ☺ at 118) clears the draft; what's typed after it is sent alone.</summary>
    [Fact]
    public async Task TheClearButton_ClearsTheDraft_BesideTheEmojiButton()
    {
        ButtonsFixture(clear: true, emoji: true);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(
            input => { input.Push(Chars("junk")); input.PushClick(116, 100); input.Push([.. Chars("yo"), Keys.Enter]); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("yo", LastUserText(0));
        Assert.Contains(ScreenPane.ClearGlyph + " " + ScreenPane.EmojiGlyph, output);
        Assert.DoesNotContain(EmojiText.PickerTitle, output);
    }

    /// <summary>The cleared draft comes back with ↑ (it went to the history, as Esc's clear does) or with one Ctrl+Z.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheClearButtonsClear_ComesBack_WithUpOrCtrlZ(bool undo)
    {
        ButtonsFixture(clear: true, emoji: true);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(
            input => { input.Push(Chars("hello there")); input.PushClick(116, 100); input.Push(undo ? Keys.Ctrl(ConsoleKey.Z) : Keys.Up, Keys.Enter); },
            Line("/exit"));

        await RunAsync();

        Assert.Equal("hello there", LastUserText(0));
    }

    /// <summary>
    /// The new defaults (*Clear button* on, *Emoji picker* off): the ✕ takes the ☺'s column 118; with an empty draft it isn't there, and a
    /// click on its column does nothing.
    /// </summary>
    [Fact]
    public async Task TheClearButton_Alone_IsAtColumn118_AndOnlyWithADraft()
    {
        ButtonsFixture(clear: true, emoji: false);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(
            input => { input.PushClick(118, 100); input.Push(Chars("hi")); input.PushClick(118, 100); input.Push([.. Chars("ok"), Keys.Enter]); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("ok", LastUserText(0));
        Assert.DoesNotContain(ScreenPane.EmojiGlyph, output);
    }

    /// <summary>With a draft and both on, a click at 118 is still the ☺'s: the picker opens, Esc leaves the draft, Enter sends it.</summary>
    [Fact]
    public async Task WithBothButtons_TheEmojiButtonKeepsItsColumn()
    {
        ButtonsFixture(clear: true, emoji: true);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(
            input => { input.Push(Chars("hi")); input.PushClick(118, 100); },
            Key(Keys.Escape),
            Key(Keys.Enter),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.Equal("hi", LastUserText(0));
    }

    /// <summary>*Clear button* off: no ✕, the ☺ at 118 as it was.</summary>
    [Fact]
    public async Task TheClearButton_Off_IsNotDrawn()
    {
        ButtonsFixture(clear: false, emoji: true);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(input => input.Push([.. Chars("hi"), Keys.Enter]), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("hi", LastUserText(0));
        Assert.DoesNotContain(ScreenPane.ClearGlyph, output);
        Assert.Contains(ScreenPane.EmojiGlyph, output);
    }

    /// <summary><c>Interface › Input ghost</c> off (2026-12-14, the user's ask): the empty input row has no ghost text, the lead nor its commands.</summary>
    [Fact]
    public async Task TheInputGhost_Off_LeavesTheEmptyRowClean()
    {
        ButtonsFixture(clear: false, emoji: false);
        _settings.Update(d => d.InputGhost = false);
        _chat.EnqueueText("Ok.");
        StepsWhenIdle(input => input.Push([.. Chars("hi"), Keys.Enter]), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("hi", LastUserText(0));
        Assert.DoesNotContain(ChatScreen.InputPlaceholder, output);
        Assert.DoesNotContain("Type a message", output);
    }

    /// <summary>Under a reply the ✕ clears the live draft and the reply runs on: nothing cancelled, the next line sent alone.</summary>
    [Fact]
    public async Task UnderAReply_TheClearButton_ClearsTheDraft_AndTheReplyRunsOn()
    {
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push(Chars("junk"));
            Scripted().PushClick(118, 100);   // Clear button on, Emoji picker off: the ✕ at 118
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });
        ButtonsFixture(clear: true, emoji: false);
        StepsWhenIdle(Line("hi"), input => input.Push([.. Chars("ok"), Keys.Enter]), Line("/exit"));
        _chat.EnqueueText("Second.");

        string output = await RunAsync();

        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.Contains("three.", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("ok", _chat.Requests[1][^1].Text);
    }

    /// <summary>
    /// Under a reply (2026-12-05, the user's ask) the ☺ is drawn on the live row and its click opens the picker over the reply; the pick
    /// lands at the live draft's cursor, the reply runs on, and the line is sent once it ends.
    /// </summary>
    [Fact]
    public async Task UnderAReply_TheEmojiButton_OpensThePicker_AndThePickLandsInTheLiveDraft()
    {
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push(Chars("hi "));
            Scripted().PushClick(118, 100);   // the ☺
            await UntilAsync(() => Scripted().Queued == 0, ct);
            Scripted().Push([.. Chars("cat"), Keys.Enter]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });
        ButtonsFixture(clear: false, emoji: true);
        StepsWhenIdle(Line("hi"), Key(Keys.Enter), Line("/exit"));
        _chat.EnqueueText("Second.");

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.Contains("three.", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("hi " + cat, _chat.Requests[1][^1].Text);
    }

    /// <summary>Ctrl+J under a reply does the same with the ☺ hidden (*Emoji picker* off).</summary>
    [Fact]
    public async Task UnderAReply_CtrlJ_OpensThePicker_WithTheButtonHidden()
    {
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push([.. Chars("hi!"), Keys.Left, Keys.CtrlJ]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
            Scripted().Push([.. Chars("cat"), Keys.Enter]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });
        ButtonsFixture(clear: false, emoji: false);
        StepsWhenIdle(Line("hi"), Key(Keys.Enter), Line("/exit"));
        _chat.EnqueueText("Second.");

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.Equal("hi" + cat + "!", _chat.Requests[1][^1].Text);
    }

    /// <summary>The reply ending with the picker open: the idle line waits for the pick, then the draft carries it.</summary>
    [Fact]
    public async Task UnderAReply_ThePickerOutlivesTheReply_AndThePickStillLands()
    {
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push([.. Chars("hi "), Keys.CtrlJ]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
            _ = Task.Run(async () =>
            {
                await UntilAsync(() => _chat.Requests.Count == 1 && _console.Output.Contains("three.", StringComparison.Ordinal), CancellationToken.None);
                await Task.Delay(200, CancellationToken.None);
                Scripted().Push([.. Chars("cat"), Keys.Enter]);
            }, CancellationToken.None);
        });
        ButtonsFixture(clear: false, emoji: false);
        StepsWhenIdle(Line("hi"), Key(Keys.Enter), Line("/exit"));
        _chat.EnqueueText("Second.");

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("hi " + cat, _chat.Requests[1][^1].Text);
    }

    /// <summary>
    /// Two turns, then <c>/compact</c> held at its summary's second update while <paramref name="underTheCompact"/> runs (the summary streams,
    /// so the compact's own watch is up). The turns' end cancelled the pane-close token the picker reads.
    /// </summary>
    private void CompactHeldFixture(Func<CancellationToken, Task> underTheCompact)
    {
        ButtonsFixture(clear: false, emoji: false);
        _settings.Update(d => { d.TtsOutput = false; d.LlmCompactKeepRecent = 1; });
        _chat.EnqueueText("one").EnqueueText("two").EnqueueText("The user ", "said a ", "and b.").EnqueueText("three");
        bool held = false;
        _chat.BeforeUpdateOf = async (request, i, ct) =>
        {
            if (request == 2 && i == 1 && !held)
            {
                held = true;
                await underTheCompact(ct);
            }
        };
    }

    /// <summary>
    /// Ctrl+J under <c>/compact</c> after a finished turn (2026-12-05, review #12/#28): the picker read the turn's pane-close token, cancelled at
    /// the turn's end, and closed at once; the compact's own watch renews it, so the pick lands and rides with the next message.
    /// </summary>
    [Fact]
    public async Task UnderACompact_AfterATurn_ThePickerStaysOpen_AndThePickLands()
    {
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        CompactHeldFixture(async ct =>
        {
            Scripted().Push([.. Chars("hi "), Keys.CtrlJ]);
            await UntilAsync(() => Scripted().Queued == 0 && _console.Output.Contains(EmojiText.PickerTitle, StringComparison.Ordinal), ct);
            await Task.Delay(200, CancellationToken.None);
            Scripted().Push([.. Chars("cat"), Keys.Enter]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });
        StepsWhenIdle(Line("a"), Line("b"), Line("/compact"), Key(Keys.Enter), Line("/exit"));

        await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal("hi " + cat, LastUserText(3));
    }

    /// <summary>
    /// A picker left open as <c>/compact</c> ends (2026-12-05, review #12/#28) closes with it: the idle line gets the keys typed after, not the
    /// picker's search.
    /// </summary>
    [Fact]
    public async Task UnderACompact_APickerLeftOpen_ClosesWithTheCompact()
    {
        CompactHeldFixture(async ct =>
        {
            Scripted().Push([.. Chars("hi "), Keys.CtrlJ]);
            await UntilAsync(() => Scripted().Queued == 0 && _console.Output.Contains(EmojiText.PickerTitle, StringComparison.Ordinal), ct);
        });
        StepsWhenIdle(Line("a"), Line("b"), Line("/compact"), input => input.Push([.. Chars("there"), Keys.Enter]), Line("/exit"));

        await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal("hi there", LastUserText(3));
    }

    /// <summary>
    /// <c>/comfy imagine</c> under *Interface › Show thumbnails* off (2026-12-05, the user's call: off means off): the picture's line but no picture in
    /// the transcript; the file saved and the picture still riding with the next message.
    /// </summary>
    [WindowsFact]
    public async Task Imagine_UnderThumbnailsOff_DrawsNothing_AndTheNextMessageStillCarriesIt()
    {
        ComfyServer();
        _settings.Update(d => d.TranscriptThumbnails = ThumbnailSize.Off);
        _chat.EnqueueText("A black square.");
        PushLine("/comfy imagine a square --seed 5");
        PushLine("what did you make?");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(NeonSidekick.Comfy.ComfyText.TextToImageGlyph + "generated 1 picture with pony (seed 5, 1024×1024): ", output);
        Assert.True(File.Exists(Path.Combine(_settings.ProfileImagesDirectory, "comfy", "pony-5.png")));
        Assert.DoesNotContain("▀▀▀▀", output);
        var user = _chat.Requests[0].Last(m => m.Role == ChatRole.User);
        Assert.Single(user.Contents.OfType<DataContent>());
    }
}
