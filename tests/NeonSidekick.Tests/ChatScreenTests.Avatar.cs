using NeonSidekick.App;
using NeonSidekick.Emojis;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The profile's avatar on the screen (2026-10-10, the user's ask): it opens the profile's replies, stands on a <c>/botchat</c>
/// speaker line, goes before the name in the window title, and <c>/avatar</c> sets, clears and says it.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task AReply_OpensWithTheAvatar_InPlaceOfTheDot()
    {
        _settings.Update(d => d.ModelAvatar = "🦊");
        _chat.EnqueueText("Hello.");
        PushLine("hi");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("🦊 Hello.", output);
        Assert.DoesNotContain(TranscriptRenderer.AssistantGlyph + "Hello.", output);
        Assert.Equal("🦊 neon", _titles[0]);
    }

    [Fact]
    public async Task AvatarCommand_WithoutThePane_TakesAWord_ClearsIt_AndTheTitleFollows()
    {
        // The test console types no emoji, so the avatar starts as one; without the pane /avatar model reads a typed emoji or word.
        _settings.Update(d => d.ModelAvatar = "🐙");
        PushLine("/avatar model");
        PushLine("fox");                      // the best of a search: the fox
        PushLine("/avatar model clear");
        PushLine("/avatar model clear");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(["🐙 neon", "🦊 neon", "neon"], _titles);
        Assert.Equal("", _settings.Current.ModelAvatar);
        Assert.Contains("Model avatar: 🦊 fox", output);
        Assert.Contains("Model avatar: " + SettingsMenu.NoAvatarLabel, output);
        Assert.Contains(SettingsMenu.UnchangedNotice, output);   // the second clear
    }

    /// <summary>A line that doesn't say whose avatar is the usage, and changes neither (2026-12-28, the user's ask).</summary>
    [Theory]
    [InlineData("/avatar")]
    [InlineData("/avatar clear")]
    [InlineData("/avatar fox")]
    public async Task AvatarCommand_WithoutUserOrModel_IsTheUsage_AndChangesNothing(string line)
    {
        _settings.Update(d =>
        {
            d.ModelAvatar = "🐙";
            d.UserAvatar = "🦉";
        });
        PushLine(line);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(AvatarCommand.UsageError, output);
        Assert.Equal("🐙", _settings.Current.ModelAvatar);
        Assert.Equal("🦉", _settings.Current.UserAvatar);
        Assert.Equal(["🐙 neon"], _titles);
    }

    /// <summary>
    /// The user avatar (2026-10-12, the user's ask): a sent line opens with it in place of ›, its second line indented under the
    /// words; none (the default) keeps ›.
    /// </summary>
    [Fact]
    public async Task ASentLine_OpensWithTheUserAvatar_InPlaceOfThePrompt()
    {
        _settings.Update(d => d.UserAvatar = "🦉");
        _chat.EnqueueText("Hello.");
        PushLine("hi there");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("🦉 hi there", output);
        Assert.DoesNotContain(InputLine.PromptGlyph + "hi there", output);
    }

    [Fact]
    public void TheUserGlyph_IsTheAvatarAndASpace_OrThePrompt_AndASecondLineSitsUnderTheWords()
    {
        Assert.Equal("🦉 ", InputLine.UserGlyph("🦉", null));
        Assert.Equal(InputLine.PromptGlyph, InputLine.UserGlyph(null, null));
        Assert.Equal(InputLine.PromptGlyph, InputLine.UserGlyph("", "owl"));
        Assert.Equal(InputLine.PromptGlyph, InputLine.UserGlyph("owl", ""));   // not an emoji: none
        Assert.Equal(" › ", InputLine.UserGlyph("", "🦊"));   // the model's alone (2026-12-28): the words in the same cell as its
        Assert.Equal("🦉 ", InputLine.UserGlyph("🦉", "🦊"));
        Assert.Equal("🦉 one\n   two", Markup.Remove(InputLine.SubmittedMarkup("one\ntwo", UserLineStyle.Bold, "🦉 ")));
        Assert.Equal(InputLine.PromptGlyph + "one\n" + InputLine.ContinuationIndent + "two", Markup.Remove(InputLine.SubmittedMarkup("one\ntwo", UserLineStyle.Bold)));
    }

    [Theory]
    [InlineData("neon", "🦊", "🦊 neon")]
    [InlineData("neon", "", "neon")]
    [InlineData("neon", "fox", "neon")]   // not an emoji: no avatar
    [InlineData("averyveryverylongprofilename1234", "🦊", "🦊 averyveryverylongprof…")]
    public void WindowTitle_PutsTheAvatarFirst_WithinTheCut(string profile, string avatar, string title)
    {
        Assert.Equal(title, ChatScreen.WindowTitle(profile, avatar));
        Assert.True(TextCells.Width(title) <= ChatScreen.WindowTitleCells);
    }

    [Fact]
    public void TheGlyph_IsTheAvatarAndASpace_OrTheDot()
    {
        Assert.Equal("🦊 ", TranscriptRenderer.GlyphFor("🦊", null));
        Assert.Equal("👍🏽 ", TranscriptRenderer.GlyphFor(" 👍🏽 ", "🦉"));
        Assert.Equal(TranscriptRenderer.AssistantGlyph, TranscriptRenderer.GlyphFor("", ""));
        Assert.Equal(TranscriptRenderer.AssistantGlyph, TranscriptRenderer.GlyphFor(null, null));
        Assert.Equal(TranscriptRenderer.AssistantGlyph, TranscriptRenderer.GlyphFor("two words", "owl"));
        Assert.Equal(" ● ", TranscriptRenderer.GlyphFor("", "🦉"));   // the user's alone (2026-12-28)
    }

    [Fact]
    public void ASpeakerLine_WearsTheBotsAvatar_InPlaceOfTheDiamond()
    {
        string withAvatar = Markup.Remove(TranscriptRenderer.SpeakerMarkup("ada", Color.Red, "🦊"));
        Assert.Equal("🦊 ada", withAvatar);
        Assert.Equal(TranscriptRenderer.SpeakerGlyph + "ada", Markup.Remove(TranscriptRenderer.SpeakerMarkup("ada", Color.Red)));
        Assert.Equal(" ◆ ada", Markup.Remove(TranscriptRenderer.SpeakerMarkup("ada", Color.Red, other: "🦉")));
        Assert.Equal("🦊 ada", Markup.Remove(TranscriptRenderer.SpeakerMarkup("ada", Color.Red, "🦊", "🦉")));
    }

    /// <summary>
    /// The words of a sent line and of a reply start in one cell whichever avatars are set (2026-12-28, the user's report: with one set, the other
    /// side was a cell to the left), wrapped lines under them, styled and plain; without any, both keep their two cells.
    /// </summary>
    [Theory]
    [InlineData("", "", 2)]
    [InlineData("🐙", "", 3)]
    [InlineData("", "🦉", 3)]
    [InlineData("🐙", "🦉", 3)]
    public async Task BothSidesWords_StartInOneCell_WhicheverAvatarsAreSet(string model, string user, int cell)
    {
        _console.Profile.Width = 60;
        _settings.Update(d =>
        {
            d.ModelAvatar = model;
            d.UserAvatar = user;
        });
        string reply = string.Join(' ', Enumerable.Repeat("answer", 14));
        _chat.EnqueueText(reply);
        LinesWhenIdle("question here", "/exit");

        string output = await RunAsync();

        // The test console keeps what was drawn over: the typed row, then the line as sent.
        string mark = user.Length > 0 ? user + " " : model.Length > 0 ? " › " : "› ";
        Assert.Equal(cell, TextCells.Width(mark));
        Assert.Contains(mark + "question here", output);
        Assert.Equal(model.Length > 0 && user.Length == 0, output.Contains(" › question here", StringComparison.Ordinal));
        string[] rows = output.Replace("\r", "").Split('\n');
        string answer = rows.First(row => row.Contains("answer answer", StringComparison.Ordinal));
        Assert.Equal(cell, TextCells.Width(answer[..answer.IndexOf("answer", StringComparison.Ordinal)]));

        // The pane's styled reply, its wrapped lines under the first.
        var console = new TestConsole().Width(40);
        console.Write(new ReplyBlock(reply, glyph: true, glyphText: TranscriptRenderer.GlyphFor(model, user)));
        Assert.All(console.Output.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries),
            row => Assert.Equal(cell, TextCells.Width(row[..row.IndexOf("answer", StringComparison.Ordinal)])));
    }

    /// <summary>Claude's name and reply, a rewound conversation and the find's own line with one avatar set (2026-12-28): each keeps to the avatar's cells.</summary>
    [Fact]
    public async Task ClaudesReply_ARewoundOne_AndFind_KeepToTheAvatarsCells()
    {
        UsePane();
        _settings.Update(d => { d.ModelAvatar = "🐙"; d.UserAvatar = ""; });
        _claudeCli.EnqueueReply("s-1", "Ahoy.");
        _chat.EnqueueText("First.").EnqueueText("Second.").EnqueueText("Third.");
        StepsWhenIdle(
            Line("/claude hello"),
            Line("apple one"),
            Line("apple two"),
            Line("/rewind 1"), Key(Keys.Enter), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Enter),   // the last message sent again
            input => { PushLine(input, "/find apple"); input.Push(Keys.Escape); },
            Line("/exit"));

        string output = await RunAsync();

        output = LastTranscript(output);   // drawn again by the rewind
        Assert.Contains(" ◆ " + NeonSidekick.Claude.ClaudeText.SpeakerName, output);
        Assert.Contains(" ● Ahoy.", output);
        Assert.Contains("🐙 First.", output);
        Assert.Contains(" › apple one", output);
        Assert.DoesNotContain(NeonSidekick.UI.TranscriptFind.Hint(0, 0), output);
        Assert.Contains(" › /find apple", output);
    }

    /// <summary>The argument list asks whose avatar, then offers the clear (2026-12-28).</summary>
    [Fact]
    public void AvatarCompletion_IsWhose_ThenClear()
    {
        var sources = new ChatScreen.ArgumentSources(() => [], "default", [], _ => [], _ => new NeonSidekick.Files.MentionResult(NeonSidekick.Files.FileOutcome.Ok, [], false), _ => new NeonSidekick.Files.MentionResult(NeonSidekick.Files.FileOutcome.Ok, [], false));
        Assert.Equal(["user", "model"], ChatScreen.ArgumentItems("/avatar", "", sources).Select(i => i.Text));
        Assert.Equal(["model"], ChatScreen.ArgumentItems("/avatar", "m", sources).Select(i => i.Text));
        Assert.All(["user ", "model "], who => Assert.Contains(ChatScreen.ArgumentItems("/avatar", who, sources), i => i.Text.EndsWith("clear", StringComparison.Ordinal)));
    }

    /// <summary>Claude's reply and its name keep their marks and line up too (2026-12-28), a stored turn's as a live one's.</summary>
    [Fact]
    public void AMarkOfOneCell_MovesForAnyAvatar()
    {
        Assert.Equal(" ● ", TranscriptRenderer.Marked(TranscriptRenderer.AssistantGlyph, "", "🦉"));
        Assert.Equal(" ● ", TranscriptRenderer.Marked(TranscriptRenderer.AssistantGlyph, "🐙", null));
        Assert.Equal("● ", TranscriptRenderer.Marked(TranscriptRenderer.AssistantGlyph, "", null, "owl"));
        Assert.Equal("● ", TranscriptRenderer.Marked(TranscriptRenderer.AssistantGlyph));
    }

    [Fact]
    public void AReplyBlock_WithAnAvatar_IndentsItsWrappedLines_UnderIt()
    {
        var console = new TestConsole().Width(24);
        console.Write(new ReplyBlock("one two three four five six seven eight", glyph: true, glyphText: "🦊 "));
        var lines = console.Output.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("🦊 one", lines[0]);
        Assert.All(lines.Skip(1), line => Assert.StartsWith("   ", line));
        Assert.All(lines.Skip(1), line => Assert.NotEqual(' ', line[3]));
        Assert.True(lines.Length > 1);
    }

    [Fact]
    public void ThePlainPath_WritesTheGlyphItWasGiven()
    {
        var console = new TestConsole().Width(80);
        var transcript = new TranscriptRenderer(console);
        transcript.BeginAssistant(markdown: false, TranscriptRenderer.GlyphFor("🐙", null));
        transcript.AppendDelta("Hi.");
        transcript.EndAssistant();
        Assert.StartsWith("🐙 Hi.", console.Output);
    }

    /// <summary>
    /// The draft row's emoji button (2026-10-11, the user's ask): a click on the ☺ opens the emoji picker over the draft; ESC leaves
    /// the draft as it was, a search and Enter put the emoji at its cursor, on the Recent list too, and Enter sends the line.
    /// </summary>
    [Fact]
    public async Task TheEmojiButton_OpensThePicker_AndThePickLandsInTheDraft()
    {
        _console.Profile.Height = 40;
        _console.Profile.Width = 120;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _settings.Update(d => d.EmojiPicker = true);
        _chat.EnqueueText("Purr.");
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        StepsWhenIdle(
            input => { input.Push(Keys.Char('h'), Keys.Char('i'), Keys.Char(' ')); input.PushClick(118, 100); },   // the ☺: column 118 of 120
            input => input.Push(Keys.Escape),                                                                         // the picker: nothing picked
            input => input.PushClick(118, 100),
            input => input.Push(Keys.Char('c'), Keys.Char('a'), Keys.Char('t'), Keys.Enter),                          // a search, its first emoji
            Key(Keys.Enter),                                                                                          // the line, sent
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.Equal("hi " + cat, _chat.Requests[0].Last(m => m.Role == Microsoft.Extensions.AI.ChatRole.User).Text);
        Assert.Equal(cat, EmojiPrefs.Load(_settings.ProfileDirectory).Recent[0]);
    }

    /// <summary>
    /// Ctrl+J (2026-10-12, the user's ask): the ☺'s picker from the keyboard, the pick at the draft's cursor — with the button hidden
    /// too (<c>Emoji picker</c> off is the ☺'s alone).
    /// </summary>
    [Fact]
    public async Task CtrlJ_OpensThePicker_AndThePickLandsAtTheCursor_WithTheButtonHidden()
    {
        _console.Profile.Height = 40;
        _console.Profile.Width = 120;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _settings.Update(d => d.EmojiPicker = false);
        _chat.EnqueueText("Purr.");
        string cat = EmojiSearch.Rank("cat", EmojiCatalog.Shipped.Entries).First().Emoji;
        StepsWhenIdle(
            input => input.Push(Keys.Char('h'), Keys.Char('i'), Keys.Char(' '), Keys.Char('!'), Keys.Key(ConsoleKey.LeftArrow), Keys.CtrlJ),
            input => input.Push(Keys.Char('c'), Keys.Char('a'), Keys.Char('t'), Keys.Enter),   // a search, its first emoji
            Key(Keys.Enter),                                                                   // the line, sent
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(EmojiText.PickerTitle, output);
        Assert.Equal("hi " + cat + "!", _chat.Requests[0].Last(m => m.Role == Microsoft.Extensions.AI.ChatRole.User).Text);
    }

    /// <summary>
    /// <c>/avatar user</c> (2026-10-12, the user's ask): a pick sets the user avatar, a sent line opens with it, <c>clear</c> puts › back;
    /// the model's avatar and the window title are untouched.
    /// </summary>
    [Fact]
    public async Task AvatarUser_SetsAndClearsTheUserAvatar_LeavingTheModels()
    {
        _settings.Update(d => d.ModelAvatar = "🐙");
        _chat.EnqueueText("Hello.");
        PushLine("/avatar user");
        PushLine("owl");                      // without the pane the picker is a typed word: the best of a search
        PushLine("hi there");
        PushLine("/avatar user clear");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("🦉 hi there", output);
        Assert.Equal("", _settings.Current.UserAvatar);
        Assert.Equal("🐙", _settings.Current.ModelAvatar);
        Assert.Equal(["🐙 neon"], _titles);   // a user avatar never touches the title
    }
}
