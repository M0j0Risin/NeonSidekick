using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/tangent [&lt;name&gt;]</c> on the screen (2026-12-20, the user's ask and picks): the session kept as it stands, the conversation going on in a
/// stored copy; the next turn lands in the copy alone, the original keeps its checkpoints and the copy reaches none of them.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task Tangent_TheNextTurnLandsInTheCopyAlone_AndTheOriginalStaysAsItWas()
    {
        CheckpointsOn();
        _chat.Enqueue(FakeChatClient.Call("c1", WriteFileTool.ToolName, WriteArgs("note.txt", "hello")))
            .EnqueueText("Written.")
            .EnqueueText("Two.");
        StepsWhenIdle(Line("write a note"), Line("/tangent Side trip"), Line("two"), Line("/exit"));

        string output = await RunAsync();

        using var store = OpenSessions();
        var sessions = store.List(0);
        Assert.Equal(2, sessions.Count);
        var copy = sessions.Single(s => s.Title == "Side trip");
        var original = sessions.Single(s => s.Id != copy.Id);
        Assert.Contains("· " + TangentText.StartedNotice(copy.Id, "Side trip", original.Id), output);
        Assert.Equal(["write a note"], store.Load(original.Id)!.Turns.Select(t => t.UserText));
        Assert.Equal(["write a note", "two"], store.Load(copy.Id)!.Turns.Select(t => t.UserText));
        Assert.Equal(TitleSource.User, copy.TitleSource);

        // The original's history keeps its turn's checkpoint; the copy's carries none of it, so /undo there can't reach the original's turn.
        var originalMessages = SessionHistory.FromJson(store.Load(original.Id)!.HistoryJson);
        var copyMessages = SessionHistory.FromJson(store.Load(copy.Id)!.HistoryJson);
        Assert.Contains(originalMessages, m => ConversationHistory.TurnCheckpoint(m) is not null);
        Assert.DoesNotContain(copyMessages.Take(originalMessages.Count), m => ConversationHistory.TurnCheckpoint(m) is not null);
        Assert.Equal(2, copyMessages.Count(ConversationHistory.IsTurnStart));
        Assert.Equal(["write a note", "two"], UserLines(_chat.Requests[^1]));   // the same conversation going on
    }

    /// <summary><c>/undo</c> in the copy doesn't reach a turn from before the tangent: there is nothing of its own to put back.</summary>
    [Fact]
    public async Task Tangent_UndoInTheCopy_DoesNotReachTheOriginalsTurn()
    {
        CheckpointsOn();
        _chat.Enqueue(FakeChatClient.Call("c1", WriteFileTool.ToolName, WriteArgs("note.txt", "hello")))
            .EnqueueText("Written.");
        StepsWhenIdle(Line("write a note"), Line("/tangent"), Line("/undo"), Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain(UndoText.Question(["write a note"]), output);
        Assert.True(File.Exists(WorkFile("note.txt")));
        Assert.NotEmpty(_checkpoints!.Records);   // the original's, untouched
    }

    /// <summary>
    /// Going private in the copy deletes the copy's row alone: the original and the line typed before the tangent stay, and the question names the
    /// original as keeping the turns they share (2026-12-21, the review series' #3).
    /// </summary>
    [Fact]
    public async Task Tangent_GoingPrivateInTheCopy_KeepsTheOriginal_AndItsTypedLine()
    {
        _console.Profile.Width = 200;   // the question's lines whole
        _settings.Update(d => d.TtsOutput = false);
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One.");
        StepsWhenIdle(Line("one"), Line("/tangent Side trip"), Line("/private"), Key(Keys.Char('y')), Key(Keys.Enter), Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.DeletedNotice(2), output, StringComparison.Ordinal);   // the copy, #2
            Assert.Contains(PrivateText.SharedTurnsLine([1]), output, StringComparison.Ordinal);   // the original, #1, keeps the shared turn
            Assert.Contains(PrivateText.StartNotice, output, StringComparison.Ordinal);
            using var store = OpenSessions();
            var left = Assert.Single(store.List(0));
            Assert.NotEqual("Side trip", left.Title);
            Assert.Equal(["one"], store.Load(left.Id)!.Turns.Select(t => t.UserText));
            Assert.Contains("one", store.CommandHistory());
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>The plan in each stored row: the plan mode's and the one being carried out.</summary>
    private (StoredPlan? Plan, StoredPlan? Executing) StoredPlansOf(SessionStore store, long id)
    {
        SessionHistory.FromJson(store.Load(id)!.HistoryJson, out var plan, out var executing);
        return (plan, executing);
    }

    private string PlanFileAt(string relative) =>
        Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// Plan mode with a presented plan (2026-12-20, the review series' #2): the copy goes on in its own copy of the plan file, the same text, and the
    /// original's row keeps the original's file, so the two never save over one file.
    /// </summary>
    [Fact]
    public async Task Tangent_InPlanMode_TheCopyGetsItsOwnPlanFile()
    {
        PlanFixture([[Keys.Escape]], "/plan Add a guide", "/tangent Side trip", "/exit");
        _chat.Enqueue(PresentPlanCall());
        _chat.EnqueueText("Here it is.");

        string output = await RunAsync();

        using var store = OpenSessions();
        var sessions = store.List(0);
        var copy = sessions.Single(s => s.Title == "Side trip");
        var original = sessions.Single(s => s.Id != copy.Id);
        Assert.Equal(PlanPath, StoredPlansOf(store, original.Id).Plan?.Path);
        var copied = StoredPlansOf(store, copy.Id).Plan;
        Assert.Equal(".neon/plans/add-guide-tangent.md", copied?.Path);
        Assert.Equal(1, copied!.Revision);
        Assert.Equal(File.ReadAllText(PlanFile), File.ReadAllText(PlanFileAt(copied.Path!)));
        Assert.DoesNotContain(TangentText.PlanNotCopiedWarning, output);
    }

    /// <summary>A plan being carried out moves to the copy's own file too; the original's row keeps carrying out the original's.</summary>
    [Fact]
    public async Task Tangent_WhileAPlanIsCarriedOut_TheCopyCarriesOutItsOwnFile()
    {
        PlanFixture([[Keys.Escape]], "/plan Add a guide", "/plan approve", "/tangent Side trip", "/exit");
        _chat.Enqueue(PresentPlanCall());
        _chat.EnqueueText("Here it is.");
        _chat.EnqueueText("Started.");

        await RunAsync();

        using var store = OpenSessions();
        var sessions = store.List(0);
        var copy = sessions.Single(s => s.Title == "Side trip");
        var original = sessions.Single(s => s.Id != copy.Id);
        Assert.Equal(PlanPath, StoredPlansOf(store, original.Id).Executing?.Path);
        string? copied = StoredPlansOf(store, copy.Id).Executing?.Path;
        Assert.Equal(".neon/plans/add-guide-tangent.md", copied);
        Assert.True(File.Exists(PlanFileAt(copied!)));
    }

    /// <summary>A plan file that can't be copied (gone here): the copy keeps plan mode without a file, said so; the original's row keeps its path.</summary>
    [Fact]
    public async Task Tangent_APlanFileThatCantBeCopied_IsLetGoInTheCopy_AndSaid()
    {
        PlanGapsFixture(
            [[Keys.Escape]],
            Line("/plan Add a guide"),
            input =>
            {
                File.Delete(PlanFile);
                PushLine(input, "/tangent Side trip");
            },
            Line("/exit"));
        _chat.Enqueue(PresentPlanCall());
        _chat.EnqueueText("Here it is.");

        string output = await RunAsync();

        Assert.Contains("  ! " + TangentText.PlanNotCopiedWarning, output);
        using var store = OpenSessions();
        var sessions = store.List(0);
        var copy = sessions.Single(s => s.Title == "Side trip");
        var original = sessions.Single(s => s.Id != copy.Id);
        Assert.Equal(PlanPath, StoredPlansOf(store, original.Id).Plan?.Path);
        var copied = StoredPlansOf(store, copy.Id).Plan;
        Assert.NotNull(copied);
        Assert.Null(copied!.Path);
        Assert.Equal(0, copied.Revision);
    }

    /// <summary>Each refusal says why and changes nothing: no stored session yet, and Session logging off.</summary>
    [Fact]
    public async Task Tangent_Refusals_SaySoAndChangeNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One.");
        StepsWhenIdle(Line("/tangent"), Line("one"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("  ✗ " + TangentText.NothingYetError, output);
        using var store = OpenSessions();
        Assert.Single(store.List(0));
    }

    [Fact]
    public async Task Tangent_WithSessionLoggingOff_IsRefused()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionLogging = false; });
        _chat.EnqueueText("One.");
        StepsWhenIdle(Line("one"), Line("/tangent"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("  ✗ " + TangentText.LoggingOffError, output);
    }

    /// <summary>The copy's name without one typed: the title with (tangent), the next number free, the title cut so the ending shows, never nesting.</summary>
    [Fact]
    public void TangentTitle_TakesTheTitle_TheNextFreeNumber_AndCutsTheTitleFirst()
    {
        Assert.Equal("Trip plan (tangent)", ChatScreen.TangentTitle("", "Trip plan", []));
        Assert.Equal("Trip plan (tangent 2)", ChatScreen.TangentTitle("", "Trip plan", ["Trip plan (tangent)"]));
        Assert.Equal("Trip plan (tangent 3)", ChatScreen.TangentTitle("", "Trip plan (tangent 2)", ["Trip plan (tangent)", "Trip plan (tangent 2)"]));
        Assert.Equal("Trip plan (tangent 2)", ChatScreen.TangentTitle("", "Trip plan (tangent)", ["Trip plan (tangent)"]));   // counts on, never nests
        Assert.Equal("Side trip", ChatScreen.TangentTitle("  Side   trip \n more", "Trip plan", []));   // typed, as /rename takes it

        string longTitle = new('x', 70);
        string cut = ChatScreen.TangentTitle("", longTitle, []);
        Assert.Equal(SessionText.MaxTitleChars, cut.Length);
        Assert.EndsWith("… (tangent)", cut, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Side trip")]
    public void Tangent_WaitsForAReply(string args)
    {
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Tangent, args));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Tangent, args.Length > 0));
    }
}
