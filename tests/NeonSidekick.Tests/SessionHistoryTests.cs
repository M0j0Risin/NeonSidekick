using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;

namespace NeonSidekick.Tests;

public class SessionHistoryTests
{
    private static ChatMessage CallMessage(string callId, string name, Dictionary<string, object?> arguments) =>
        new(ChatRole.Assistant, [new TextContent("Let me look."), new FunctionCallContent(callId, name, arguments)]);

    [Fact]
    public void ATextTurn_RoundTrips()
    {
        var messages = new List<ChatMessage> { new(ChatRole.User, "hello"), new(ChatRole.Assistant, "Hi there.") };

        var back = SessionHistory.FromJson(SessionHistory.ToJson(messages));

        Assert.Equal(2, back.Count);
        Assert.Equal(ChatRole.User, back[0].Role);
        Assert.Equal("hello", back[0].Text);
        Assert.Equal(ChatRole.Assistant, back[1].Role);
        Assert.Equal("Hi there.", back[1].Text);
        Assert.False(ConversationHistory.IsImageCarrier(back[0]));
    }

    /// <summary>
    /// The made files (2026-11-16, plan lucid-roaming-lantern #41): kept with their ordinals, absent when there are none, and an older row
    /// without the field reads as none.
    /// </summary>
    [Fact]
    public void MadeFiles_RoundTrip_AndAnOlderRowReadsAsNone()
    {
        var messages = new List<ChatMessage> { new(ChatRole.User, "hello") };
        string json = SessionHistory.ToJson(messages, madeFiles: [new StoredMadeFile(@"C:\work\a.txt", 1), new StoredMadeFile(@"C:\work\b.txt")]);
        SessionHistory.FromJsonWhole(json, out var stored);
        Assert.Equal([new StoredMadeFile(@"C:\work\a.txt", 1), new StoredMadeFile(@"C:\work\b.txt")], stored.MadeFiles);

        string none = SessionHistory.ToJson(messages, madeFiles: []);
        Assert.DoesNotContain("MadeFiles", none, StringComparison.Ordinal);
        SessionHistory.FromJsonWhole("{\"SchemaVersion\":1,\"Messages\":[]}", out var older);
        Assert.Null(older.MadeFiles);
    }

    /// <summary>
    /// An <c>/undo</c> note rides in the user's one text and its exact words are saved beside it, so a restored session strips only that
    /// (2026-10-28, review P10-01, P5-08); a summary's checkpoint list survives the store (P2-06).
    /// </summary>
    [Fact]
    public void AnUndoNote_AndASummarysCheckpoints_RoundTrip()
    {
        var history = new ConversationHistory("");
        history.AddUser("what now", [], ConversationHistory.UndoNotePreamble + "x]");
        history.AddUser(ConversationHistory.UndoNotePreamble + "typed, not a note]");
        var summary = new ChatMessage(ChatRole.User, "summary");
        ConversationHistory.SetCheckpointList(summary, ["b", "a"]);

        var back = SessionHistory.FromJson(SessionHistory.ToJson([.. history.Messages, summary]));

        var noted = back[^3];
        Assert.Single(noted.Contents);   // one text part, never two
        Assert.Equal(ConversationHistory.UndoNotePreamble + "x]" + ConversationHistory.NoteBreak + "what now", noted.Text);
        Assert.Equal(ConversationHistory.UndoNotePreamble + "x]", ConversationHistory.UndoNoteOf(noted));
        Assert.Equal("what now", NeonSidekick.App.ConversationRewind.UserLine(noted));
        Assert.Null(ConversationHistory.UndoNoteOf(back[^2]));
        Assert.Equal(ConversationHistory.UndoNotePreamble + "typed, not a note]", NeonSidekick.App.ConversationRewind.UserLine(back[^2]));
        Assert.Equal(["b", "a"], ConversationHistory.CheckpointList(back[^1]));
    }

    [Fact]
    public void AUserTurnWithAPicture_KeepsTheBytesAndTheMediaType()
    {
        var history = new ConversationHistory("");
        history.AddUser("look [Image #1]", [new ImageAttachment("cat.png", [1, 2, 3, 4], "image/png", 2, 2)]);

        var back = SessionHistory.FromJson(SessionHistory.ToJson(history.Messages));

        var message = Assert.Single(back);
        Assert.Equal(2, message.Contents.Count);
        Assert.Equal("look [Image #1]", Assert.IsType<TextContent>(message.Contents[0]).Text);
        var image = Assert.IsType<DataContent>(message.Contents[1]);
        Assert.Equal("image/png", image.MediaType);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, image.Data.ToArray());
    }

    [Fact]
    public void AToolCallAndItsResult_RoundTrip_TheArgumentsAsJsonElements()
    {
        var call = CallMessage("call_1", "read_file", new Dictionary<string, object?> { ["path"] = "notes.md", ["lines"] = 3, ["all"] = true, ["none"] = null });
        var history = new ConversationHistory("");
        history.AddUser("read it");
        history.AddMessage(call);
        history.AddToolResults([new FunctionResultContent("call_1", "1: hello")]);
        history.AddAssistant("It says hello.");

        string json = SessionHistory.ToJson(history.Messages);
        var back = SessionHistory.FromJson(json);

        Assert.Equal(4, back.Count);
        var restoredCall = Assert.Single(back[1].Contents.OfType<FunctionCallContent>());
        Assert.Equal("call_1", restoredCall.CallId);
        Assert.Equal("read_file", restoredCall.Name);
        Assert.NotNull(restoredCall.Arguments);
        Assert.Equal("notes.md", Assert.IsType<JsonElement>(restoredCall.Arguments["path"]).GetString());
        Assert.Equal(3, Assert.IsType<JsonElement>(restoredCall.Arguments["lines"]).GetInt32());
        Assert.True(Assert.IsType<JsonElement>(restoredCall.Arguments["all"]).GetBoolean());
        Assert.Equal(JsonValueKind.Null, Assert.IsType<JsonElement>(restoredCall.Arguments["none"]).ValueKind);
        Assert.Equal("Let me look.", back[1].Text);
        var result = Assert.Single(back[2].Contents.OfType<FunctionResultContent>());
        Assert.Equal(ChatRole.Tool, back[2].Role);
        Assert.Equal("call_1", result.CallId);
        Assert.Equal("1: hello", result.Result);
        Assert.False(ConversationHistory.IsSkillResult(result));
        // The arguments went out through the same writer the log uses, so a second trip is byte-identical.
        Assert.Equal(json, SessionHistory.ToJson(back));
    }

    [Fact]
    public void ASkillResult_KeepsItsTag()
    {
        var history = new ConversationHistory("");
        history.AddUser("#haiku write one");
        var call = new FunctionCallContent("call_1", "load_skill", new Dictionary<string, object?> { ["name"] = "haiku" });
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [call]));
        history.AddToolResults([Assistant.ResultContent(call, "<skill_content name=\"haiku\">write haiku</skill_content>")]);
        var second = new FunctionCallContent("call_2", "load_skill", new Dictionary<string, object?> { ["name"] = "sonnet" });
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [second]));
        history.AddToolResults([Assistant.ResultContent(second, "Error: no such skill")]);

        var back = SessionHistory.FromJson(SessionHistory.ToJson(history.Messages));

        Assert.True(ConversationHistory.IsSkillResult(Assert.Single(back[2].Contents.OfType<FunctionResultContent>())));
        Assert.False(ConversationHistory.IsSkillResult(Assert.Single(back[4].Contents.OfType<FunctionResultContent>())));
        Assert.Equal("call_1", Assert.Single(back[1].Contents.OfType<FunctionCallContent>()).CallId);
    }

    [Fact]
    public void AnImageCarrier_KeepsItsMark_SoItIsNoTurn()
    {
        var history = new ConversationHistory("");
        history.AddUser("show me");
        history.AddToolImages([new ImageAttachment("ladybug.png", [9, 9], "image/png", 1, 2)]);
        history.AddAssistant("A ladybug.");

        var back = SessionHistory.FromJson(SessionHistory.ToJson(history.Messages));

        Assert.Equal(3, back.Count);
        Assert.True(ConversationHistory.IsImageCarrier(back[1]));
        Assert.Equal(ConversationHistory.ImageCarrierText(["ladybug.png"]), Assert.IsType<TextContent>(back[1].Contents[0]).Text);
        var restored = new ConversationHistory("");
        restored.Restore(back);
        Assert.Equal(1, restored.TurnCount);
    }

    /// <summary>The opener (2026-10-30) keeps its mark, so a resumed session still counts one turn and never seeds a second opening.</summary>
    [Fact]
    public void TheOpener_KeepsItsMark_SoItIsNoTurn_AndAnOlderSessionRestoresAsEver()
    {
        var history = new ConversationHistory("");
        history.AddOpener(Assistant.OpeningOpenerText);
        var call = new FunctionCallContent(Assistant.OpeningClockCallId, "get_current_time", new Dictionary<string, object?>());
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [call]));
        history.AddToolResults([new FunctionResultContent(call.CallId, "14:05")]);
        history.AddUser("hi");
        history.AddAssistant("Hello.");

        string json = SessionHistory.ToJson(history.Messages);
        var back = SessionHistory.FromJson(json);

        Assert.Equal(5, back.Count);
        Assert.True(ConversationHistory.IsOpener(back[0]));
        Assert.Equal(Assistant.OpeningOpenerText, back[0].Text);
        Assert.False(ConversationHistory.IsOpener(back[3]));
        Assert.Equal(1, json.Split("\"Opening\"").Length - 1);   // written only on the opener
        var restored = new ConversationHistory("");
        restored.Restore(back);
        Assert.Equal(1, restored.TurnCount);
        Assert.Equal([3], restored.TurnStarts());

        // A session saved before the opener: the pairs after the user's message, one turn, as always.
        var older = SessionHistory.FromJson(SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hi"), history.Messages[1], history.Messages[2], new ChatMessage(ChatRole.Assistant, "Hello.")]));
        restored.Restore(older);
        Assert.Equal(1, restored.TurnCount);
        Assert.DoesNotContain(older, ConversationHistory.IsOpener);
    }

    [Fact]
    public void ACompactionSummary_IsAnOrdinaryUserMessage()
    {
        var summary = new ChatMessage(ChatRole.User, ConversationCompactor.SummaryPreamble + "we talked about cats");
        var back = SessionHistory.FromJson(SessionHistory.ToJson([summary, new ChatMessage(ChatRole.User, "and dogs?")]));

        Assert.Equal(ChatRole.User, back[0].Role);
        Assert.StartsWith(ConversationCompactor.SummaryPreamble, back[0].Text);
        Assert.True(ConversationHistory.IsTurnStart(back[0]));
    }

    [Fact]
    public void PartsThatAreNotConversation_AreDropped_AndAnEmptyMessageWithThem()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 3 })]),
            new(ChatRole.User, "kept"),
        };

        var back = SessionHistory.FromJson(SessionHistory.ToJson(messages));

        Assert.Equal("kept", Assert.Single(back).Text);
    }

    /// <summary>A reply's thinking (2026-09-28): saved only when asked (<c>Sessions › Save thinking</c>), read back whenever it is there.</summary>
    [Fact]
    public void Thinking_IsSavedOnlyWhenAsked_AndReadBackAsThinking()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "q"),
            new(ChatRole.Assistant, [new TextReasoningContent("musing"), new TextContent("answer")]),
        };

        var without = SessionHistory.FromJson(SessionHistory.ToJson(messages));
        Assert.Empty(without[1].Contents.OfType<TextReasoningContent>());
        Assert.Equal("answer", without[1].Text);

        var with = SessionHistory.FromJson(SessionHistory.ToJson(messages, withThinking: true));
        Assert.Equal("musing", Assert.Single(with[1].Contents.OfType<TextReasoningContent>()).Text);
        Assert.Equal("answer", with[1].Text);
        Assert.IsType<TextReasoningContent>(with[1].Contents[0]);   // in its place, ahead of the text
    }

    [Fact]
    public void TheRulesMark_RoundTrips_AndAnOlderRowHasNone()
    {
        // /mark (2026-10-18): kept per session, absent when there is none.
        IReadOnlyList<ChatMessage> messages = [new(ChatRole.User, "hi")];
        string marked = SessionHistory.ToJson(messages, mark: "green");
        Assert.Equal("green", SessionHistory.MarkOf(marked));
        Assert.Contains("\"Mark\":\"green\"", marked);
        string plain = SessionHistory.ToJson(messages);
        Assert.Null(SessionHistory.MarkOf(plain));
        Assert.DoesNotContain("Mark", plain);
        Assert.Null(SessionHistory.MarkOf("not json"));
        Assert.Single(SessionHistory.FromJson(marked));
    }

    [Fact]
    public void ADocumentThatIsNotAHistory_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => SessionHistory.FromJson("not json"));
        Assert.ThrowsAny<JsonException>(() => SessionHistory.FromJson("null"));
        Assert.Empty(SessionHistory.FromJson("{}"));
    }
    /// <summary>The turn's store ordinal (2026-09-30, <c>/rewind</c>) round-trips; a message without one writes no field and an older document reads as none.</summary>
    [Fact]
    public void ATurnOrdinal_RoundTrips_AndIsLeftOutWhenNone()
    {
        var stamped = new ChatMessage(ChatRole.User, "hi");
        ConversationHistory.SetTurnOrdinal(stamped, 7);
        List<ChatMessage> messages = [stamped, new ChatMessage(ChatRole.Assistant, "hello")];

        string json = SessionHistory.ToJson(messages);
        var back = SessionHistory.FromJson(json);

        Assert.Equal(7, ConversationHistory.TurnOrdinal(back[0]));
        Assert.Null(ConversationHistory.TurnOrdinal(back[1]));
        Assert.Equal(1, json.Split("\"Ordinal\"").Length - 1);
        var old = SessionHistory.FromJson("{\"SchemaVersion\":1,\"Messages\":[{\"Role\":\"user\",\"Carrier\":false,\"Parts\":[{\"Kind\":\"text\",\"Text\":\"hi\"}]}]}");
        Assert.Null(ConversationHistory.TurnOrdinal(Assert.Single(old)));
    }

    /// <summary>A picture's path and a carrier's tool (2026-10-03, the picture budget and the prune stub) round-trip; an older document reads as neither.</summary>
    [Fact]
    public void APicturesPath_AndACarriersSource_RoundTrip_AndAnOlderRowHasNeither()
    {
        var history = new ConversationHistory("");
        history.AddUser("draw");
        history.AddToolImages([new ImageAttachment("comfy\\a.png", [9, 9], "image/jpeg", 1, 2)], "generate_image");

        string json = SessionHistory.ToJson(history.Messages);
        var back = SessionHistory.FromJson(json);

        Assert.Equal("generate_image", ConversationHistory.CarrierSource(back[1]));
        Assert.Equal("comfy\\a.png", ConversationHistory.PicturePath(Assert.IsType<DataContent>(back[1].Contents[1])));
        Assert.Null(ConversationHistory.CarrierSource(back[0]));
        Assert.Equal(1, json.Split("\"Source\"").Length - 1);
        var old = SessionHistory.FromJson("{\"SchemaVersion\":1,\"Messages\":[{\"Role\":\"user\",\"Carrier\":true,\"Parts\":[{\"Kind\":\"image\",\"Bytes\":\"CQk=\",\"MediaType\":\"image/png\"}]}]}");
        var carrier = Assert.Single(old);
        Assert.True(ConversationHistory.IsImageCarrier(carrier));
        Assert.Null(ConversationHistory.CarrierSource(carrier));
        Assert.Null(ConversationHistory.PicturePath(Assert.IsType<DataContent>(carrier.Contents[0])));
    }

    /// <summary>A custom command's typed line and the app's own mark survive the store, written only when set (2026-10-31, review P1-5, P8-1).</summary>
    [Fact]
    public void TheTurnMarks_RoundTrip_AndAPlainTurnHasNone()
    {
        var history = new ConversationHistory("");
        history.AddUser("Review src.", [], null, new TurnMark("/review src", false));
        history.AddUser("Look it up.", [], null, TurnMark.App);
        history.AddUser("mine");

        string json = SessionHistory.ToJson(history.Messages);
        var back = SessionHistory.FromJson(json);

        Assert.Equal("/review src", ConversationHistory.TypedOf(back[0]));
        Assert.Equal("/review src", NeonSidekick.App.ConversationRewind.UserLine(back[0]));
        Assert.Equal("Review src.", NeonSidekick.App.ConversationRewind.TypedText(back[0]));   // what the model read stays the text
        Assert.True(ConversationHistory.IsAppWritten(back[1]));
        Assert.False(ConversationHistory.IsAppWritten(back[2]));
        Assert.Null(ConversationHistory.TypedOf(back[2]));
        Assert.Equal(1, json.Split("\"Typed\"").Length - 1);
        Assert.Equal(1, json.Split("\"AppWritten\"").Length - 1);
    }

    /// <summary>
    /// A pass's mark survives the store, written only for a pass (2026-11-24, the session log review), and a reflection's window leaves a pass's
    /// turn out while an app-written one that is no pass stays.
    /// </summary>
    [Fact]
    public void ThePassMark_RoundTrips_AndTheReflectionWindowLeavesPassesOut()
    {
        var history = new ConversationHistory("");
        history.AddUser("Plan it.", [], null, TurnMark.App);
        history.AddAssistant("Planned.");
        history.AddUser("Gap pass 1.", [], null, TurnMark.Pass);
        history.AddAssistant("Pass done.");
        history.AddUser("mine");

        string json = SessionHistory.ToJson(history.Messages);
        var back = SessionHistory.FromJson(json);

        Assert.False(ConversationHistory.IsPass(back[0]));
        Assert.True(ConversationHistory.IsPass(back[2]));
        Assert.True(ConversationHistory.IsAppWritten(back[2]));
        Assert.False(ConversationHistory.IsPass(back[4]));
        Assert.Equal(1, json.Split("\"Pass\"").Length - 1);
        Assert.Equal(["Plan it.", "Planned.", "mine"], ConversationHistory.WithoutPassTurns(back).Select(m => m.Text));

        var plain = new ChatMessage(ChatRole.User, "x");
        ConversationHistory.SetTurnMark(plain, TurnMark.App);
        Assert.False(plain.AdditionalProperties!.ContainsKey(ConversationHistory.PassKey));
    }
}
