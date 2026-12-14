using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/private</c> on the screen (2026-11-25, the private-conversations plan).</summary>
public partial class ChatScreenTests
{
    private string SessionsFile => Path.Combine(_settings.ProfileDirectory, SessionStore.FolderName, SessionStore.FileName);

    /// <summary>
    /// The Status icons' 🕶️ (the upper rule's until 2026-12-03), in a 40-row window with the input row at 100: the status row at 102, 🕶️ leading
    /// it at column 0 (speech off, so nothing else in the section; the default order, the Status icons ahead of the spinner).
    /// </summary>
    private const int PrivateMarkColumn = 0;

    private const int PrivateMarkRow = 102;

    /// <summary>
    /// A double-click on the Status icons' 🕶️ (2026-12-01 on the upper rule, the user's ask) asks first: No clears nothing; Yes clears as <c>/clear</c> does, a fresh
    /// private conversation after it. No transcript row for the click.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnThePrivateMark_AsksFirst_NoKeeps_YesClears()
    {
        _settings.Update(d => { d.TtsOutput = false; d.StatusBarOrder = null; });   // the default order: the Status icons first, at idle and under a reply
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.EnqueueText("One.");
        int x = PrivateMarkColumn;
        StepsWhenIdle(
            Line("/private"),
            Line("before the clear"),
            input => { input.PushClick(x, PrivateMarkRow); input.PushClick(x, PrivateMarkRow); },
            Key(Keys.Escape),   // No: nothing cleared
            input => { input.PushClick(x, PrivateMarkRow); input.PushClick(x, PrivateMarkRow); },
            Key(Keys.Char('y')),
            Key(Keys.Enter),
            Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.ClearQuestion, output, StringComparison.Ordinal);
            Assert.Contains(PrivateText.NotClearedNotice, output, StringComparison.Ordinal);
            int no = output.IndexOf(PrivateText.NotClearedNotice, StringComparison.Ordinal);
            Assert.True(output.IndexOf(PrivateText.NewNotice, no, StringComparison.Ordinal) > no, "cleared after the yes");
            Assert.DoesNotContain("› " + ChatScreen.PrivateClearLine, output, StringComparison.Ordinal);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>
    /// A double-click on 🕶️ under a reply (2026-12-01) never stops it: the clear waits for its end, said once, then asks and clears; a second
    /// double-click meanwhile adds nothing.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnThePrivateMark_UnderAReply_WaitsForItsEnd()
    {
        _settings.Update(d => { d.TtsOutput = false; d.StatusBarOrder = null; });   // the default order: the Status icons ahead of the spinner
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.EnqueueText("One ", "two ", "three.");
        int x = PrivateMarkColumn;
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count != 1 || i != 1)
            {
                return;
            }

            for (int click = 0; click < 4; click++)
            {
                _scripted!.PushClick(x, PrivateMarkRow);
            }

            Assert.True(SpinWait.SpinUntil(() => !_scripted!.IsAvailable, TimeSpan.FromSeconds(5)), "the clicks were never read");
            await Task.CompletedTask;
        };
        StepsWhenIdle(Line("/private"), Line("a question"), Key(Keys.Char('y')), Key(Keys.Enter), Line("/exit"));

        try
        {
            string output = await RunAsync();

            string deferred = ChatScreen.MidTurnDeferredNotice(ChatScreen.PrivateClearLine);
            int said = output.IndexOf(deferred, StringComparison.Ordinal);
            Assert.True(said > 0, "the wait said");
            Assert.Equal(said, output.LastIndexOf(deferred, StringComparison.Ordinal));
            Assert.True(output.IndexOf("three.", StringComparison.Ordinal) > 0, "the reply went on");
            Assert.True(output.IndexOf(PrivateText.ClearQuestion, StringComparison.Ordinal) > said);
            Assert.True(output.LastIndexOf(PrivateText.NewNotice, StringComparison.Ordinal) > said, "cleared at the reply's end");
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>
    /// The model's <c>delete</c> in a private conversation under <c>Private deletes</c> <c>ask</c> (2026-12-03, the user's hand run): the card asks,
    /// the cursor on Delete for good; Enter deletes for good, the bin's key and Enter send it there, Esc keeps it and the model reads that.
    /// </summary>
    [Theory]
    [InlineData("forgood")]
    [InlineData("keep")]
    [InlineData("decline")]
    public async Task APrivateDelete_UnderAsk_TheCardAsks_AndEachAnswerHolds(string answer)
    {
        _settings.Update(d => { d.TtsOutput = false; d.FileDeletesToRecycleBin = true; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        string files = Path.Combine(_settings.ProfileDirectory, "files");
        Directory.CreateDirectory(files);
        string scratch = Path.Combine(files, "scratch.md");
        File.WriteAllText(scratch, "x");
        _chat.Enqueue(FakeChatClient.Call("d1", Llm.Tools.DeleteTool.ToolName, new Dictionary<string, object?> { ["path"] = "scratch.md" }));
        _chat.EnqueueText("Done.");
        ConsoleKeyInfo[] keys = answer switch
        {
            "forgood" => [Keys.Enter],
            "keep" => [Keys.Char(PrivateText.DeleteKeepKey(Llm.Tools.PrivateDeleteKeeper.Bin)), Keys.Enter],
            _ => [Keys.Escape],
        };
        var input = Scripted();
        StepsWhenIdle(Line("/private"), Line("tidy up"), Line("/exit"));
        var idle = input.OnWait!;
        bool answered = false;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false })
            {
                if (!answered)
                {
                    answered = true;
                    input.Push(keys);
                }

                return;
            }

            idle();
        };

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.DeleteQuestion("scratch.md"), output, StringComparison.Ordinal);
            Assert.Contains(PrivateText.DeleteForGoodRow, output, StringComparison.Ordinal);
            string result = _chat.Requests[^1].SelectMany(m => m.Contents.OfType<FunctionResultContent>()).Single(r => r.CallId == "d1").Result?.ToString() ?? "";
            switch (answer)
            {
                case "forgood":
                    Assert.False(File.Exists(scratch));
                    Assert.Empty(bin.Moved);
                    Assert.Equal("deleted scratch.md", result);
                    break;
                case "keep":
                    Assert.False(File.Exists(scratch));
                    Assert.Equal([scratch], bin.Moved);
                    break;
                default:
                    Assert.True(File.Exists(scratch));
                    Assert.Empty(bin.Moved);
                    Assert.Equal(PrivateText.DeleteDeclined("scratch.md"), result);
                    break;
            }
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>Going private under <c>Private deletes</c> <c>delete</c> says the model's deletes skip the bin (2026-12-03); <c>ask</c> and <c>bin</c> say nothing of it.</summary>
    [Theory]
    [InlineData("delete", true)]
    [InlineData("ask", false)]
    [InlineData("bin", false)]
    public async Task GoingPrivate_UnderDelete_SaysTheDeletesAreForGood(string mode, bool said)
    {
        _settings.Update(d => { d.TtsOutput = false; d.PrivateDeletes = mode; });
        StepsWhenIdle(Line("/private"), Line("/exit"));
        try
        {
            string output = await RunAsync();
            Assert.Contains(PrivateText.EnteredNotice, output, StringComparison.Ordinal);
            Assert.Equal(said, output.Contains(PrivateText.DeletesForGoodNote, StringComparison.Ordinal));
        }
        finally
        {
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>A private turn, its line and the <c>/private</c> line itself reach neither the sessions nor the input-line history.</summary>
    [Fact]
    public async Task Private_OnAFreshConversation_KeepsItsTurnsAndLinesOutOfTheStore()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Noted.");
        PushLine("/private");
        PushLine("the ZebraQuartz phrase");
        PushLine("/exit");

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.EnteredNotice, output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
            Assert.DoesNotContain(store.CommandHistory(), l => l.Contains("ZebraQuartz", StringComparison.Ordinal) || l.StartsWith("/private", StringComparison.Ordinal));
            Assert.False(PrivateMode.Active);   // the exit ends it
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>A saved conversation asks first; a yes deletes its row and its input lines, and no copy of its words stays in the file.</summary>
    [Fact]
    public async Task Private_OnASavedConversation_AsksThenDeletesItsRowAndLines_FromTheFileToo()
    {
        _settings.Update(d => d.TtsOutput = false);
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One ZebraQuartz.").EnqueueText("Two.");
        StepsWhenIdle(Line("first ZebraQuartz line"), Line("/private"), Key(Keys.Char('y')), Key(Keys.Enter), Line("after private"), Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.DeletedNotice(1)[..20], output);
            using (var store = OpenSessions())
            {
                Assert.Equal(0, store.Count);
                Assert.DoesNotContain(store.CommandHistory(), l => l.Contains("ZebraQuartz", StringComparison.Ordinal) || l.Contains("after private", StringComparison.Ordinal));
            }

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (string file in new[] { SessionsFile, SessionsFile + "-wal" }.Where(File.Exists))
            {
                byte[] bytes = File.ReadAllBytes(file);
                Assert.True(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes("ZebraQuartz")) < 0, file);
                Assert.True(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes("zebraquartz")) < 0, file);
            }
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary><c>/private off</c> ends it as <c>/clear</c> does; the next conversation is saved.</summary>
    [Fact]
    public async Task PrivateOff_EndsIt_AndTheNextConversationIsSaved()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hidden.").EnqueueText("Saved.");
        StepsWhenIdle(Line("/private"), Line("a private line"), Line("/private off"), Key(Keys.Down), Key(Keys.Enter), Line("a saved line"), Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.OffNotice, output);
            using var store = OpenSessions();
            Assert.Equal("a saved line", Assert.Single(store.List(0)).Title);
            Assert.DoesNotContain("a private line", store.CommandHistory());
            Assert.Contains("a saved line", store.CommandHistory());
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>Under <c>--private</c> every conversation is private: <c>/private off</c> is refused, saying why, and <c>/new</c> starts a fresh private one.</summary>
    [Fact]
    public async Task UnderTheFlag_EveryConversationIsPrivate_AndOffIsRefused()
    {
        _settings.Update(d => { d.TtsOutput = false; d.PrivateAtStart = true; });
        _overriddenBy = field => field == SettingsField.PrivateAtStart ? SidekickOptions.PrivateFlag : null;
        _chat.EnqueueText("One.").EnqueueText("Two.");
        PushLine("hello");
        PushLine("/private off");
        PushLine("/new");
        PushLine("again");
        PushLine("/exit");

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.OffRefused(SidekickOptions.PrivateFlag), output);
            Assert.Contains(PrivateText.NewNotice, output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
            Assert.Empty(store.CommandHistory());
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>
    /// A file checkpoint made while private is kept under the private excerpt and removed at the end (2026-11-26, the review's #15/#31, the user's
    /// call): /undo of a private turn works only until then.
    /// </summary>
    [Fact]
    public async Task Private_ACheckpointMadeWhilePrivate_GoesAtTheEnd()
    {
        CheckpointsOn();
        _chat.Enqueue(FakeChatClient.Call("c1", NeonSidekick.Llm.Tools.WriteFileTool.ToolName, WriteArgs("note.txt", "hello")))
            .EnqueueText("Written.");
        string? id = null;
        StepsWhenIdle(
            Line("/private"),
            Line("write a ZebraQuartz note"),
            input => { id = Assert.Single(_checkpoints!.Records).Id; PushLine(input, "/private off"); },
            Key(Keys.Down),
            Key(Keys.Enter),
            Line("/exit"));

        try
        {
            await RunAsync();

            Assert.NotNull(id);
            Assert.Equal([id!], _checkpoints!.RemovedNow);
            Assert.Empty(_checkpoints.Records);
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>
    /// A picture a render tool drew while private lands in the images folder's render folder and goes at the end, as a camera photo does
    /// (2026-11-27, the user's ask: it landed in the working directory, untracked, until then).
    /// </summary>
    [Fact]
    public async Task Private_ARenderedPicture_IsDeletedAtTheEnd()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ImageTools = true; d.PrivatePictures = "delete"; });
        _browser.Executable = OperatingSystem.IsWindows() ? @"C:\edge\msedge.exe" : "/Applications/Edge.app";
        _chat.Enqueue(FakeChatClient.Call("c1", NeonSidekick.Llm.Tools.RenderPictureTool.ToolName, new Dictionary<string, object?> { ["mermaid"] = "graph TD\nA-->B" }))
            .EnqueueText("Drawn.");
        string folder = Path.Combine(_settings.ProfileImagesDirectory, AppSettingsData.RenderFolderName);
        string[] Drawn() => Directory.Exists(folder) ? Directory.GetFiles(folder, "diagram-*.png") : [];   // stamped since 2026-11-28 (#13)
        bool there = false;
        StepsWhenIdle(
            Line("/private"),
            Line("draw a flowchart"),
            input => { there = Drawn().Length == 1; PushLine(input, "/private off"); },
            Key(Keys.Down),
            Key(Keys.Enter),
            Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.True(there);
            Assert.Empty(Drawn());
            // Going private under delete says so, and offers a favorite as the way to keep one (2026-12-14, the user's words: a favorite is never deleted).
            Assert.Contains(PrivateText.DeleteNote, output);
            Assert.Contains("favorite", PrivateText.DeleteNote);
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>While private and without Private learning, <c>save_memory</c> and <c>skill_editor</c> aren't offered; outside it they are.</summary>
    [Fact]
    public async Task Private_WithholdsTheLearningTools_UnlessPrivateLearningIsOn()
    {
        _settings.Update(d => { d.TtsOutput = false; d.AgentSkills = true; });
        _chat.EnqueueText("One.").EnqueueText("Two.");
        StepsWhenIdle(Line("/private"), Line("during"), Line("/private off"), Key(Keys.Down), Key(Keys.Enter), Line("after"), Line("/exit"));

        string output;
        try
        {
            output = await RunAsync();
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }

        Assert.True(_chat.Options.Count >= 2, output);
        var during = _chat.Options[0]!.Tools!.Select(t => t.Name).ToList();
        var before = _chat.Options[1]!.Tools!.Select(t => t.Name).ToList();   // after the private conversation ended
        Assert.Contains(NeonSidekick.Llm.Tools.SaveMemoryTool.ToolName, before);
        Assert.DoesNotContain(NeonSidekick.Llm.Tools.SaveMemoryTool.ToolName, during);
        Assert.DoesNotContain(NeonSidekick.Llm.Tools.SkillEditorTool.ToolName, during);
        Assert.DoesNotContain(NeonSidekick.Llm.Tools.CommandEditorTool.ToolName, during);   // 2026-12-13
    }

    /// <summary>
    /// <c>command_editor</c> (2026-12-13) is withheld in every private conversation, whatever <c>Private learning</c> says: the learning tools come
    /// back under it, the command tool doesn't.
    /// </summary>
    [Fact]
    public async Task Private_WithholdsTheCommandEditor_EvenWithPrivateLearningOn()
    {
        _settings.Update(d => { d.TtsOutput = false; d.AgentSkills = true; d.PrivateLearning = true; });
        _chat.EnqueueText("One.");
        StepsWhenIdle(Line("/private"), Line("during"), Line("/exit"));

        try
        {
            await RunAsync();
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }

        var during = _chat.Options[0]!.Tools!.Select(t => t.Name).ToList();
        Assert.Contains(NeonSidekick.Llm.Tools.SkillEditorTool.ToolName, during);
        Assert.DoesNotContain(NeonSidekick.Llm.Tools.CommandEditorTool.ToolName, during);
    }

    /// <summary><c>/private</c>'s two words complete (2026-11-30: on and off, the <c>/tts</c> shape); nothing after a word.</summary>
    [Fact]
    public void Private_ArgumentList_OffersOnAndOff()
    {
        var sources = new ChatScreen.ArgumentSources(() => [], "default", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false));

        Assert.Equal(
        [
            new CompletionItem(PrivateText.OnWord, PrivateText.OnWordNote),
            new CompletionItem(PrivateText.OffWord, PrivateText.OffWordNote),
        ], ChatScreen.ArgumentItems(PrivateText.Command, "", sources));
        Assert.Equal([PrivateText.OnWord, PrivateText.OffWord], ChatScreen.ArgumentItems(PrivateText.Command, "o", sources).Select(i => i.Text));
        Assert.Equal([PrivateText.OffWord], ChatScreen.ArgumentItems(PrivateText.Command, "of", sources).Select(i => i.Text));
        Assert.Empty(ChatScreen.ArgumentItems(PrivateText.Command, "off ", sources));
    }

    private void EndPrivateMode()
    {
        PrivateMode.Active = false;
        PrivateMode.HideLog = false;
        PrivateMode.HidAtExit = false;
    }

    /// <summary><c>/clear</c> in a private conversation starts a fresh private one (2026-11-30, the user's ask): nothing is saved before or after it.</summary>
    [Fact]
    public async Task Clear_WhilePrivate_StartsAFreshPrivateOne()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One.").EnqueueText("Two.");
        PushLine("/private");
        PushLine("before the clear");
        PushLine("/clear");
        PushLine("after the clear");
        PushLine("/exit");

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.NewNotice, output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
            Assert.Empty(store.CommandHistory());
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary><c>/new</c> in a private conversation stays private, as <c>/clear</c> does.</summary>
    [Fact]
    public async Task New_WhilePrivate_StaysPrivate()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One.").EnqueueText("Two.");
        PushLine("/private");
        PushLine("before the new");
        PushLine("/new");
        PushLine("after the new");
        PushLine("/exit");

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.NewNotice, output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
            Assert.Empty(store.CommandHistory());
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary><c>/clear</c> in a private conversation ends its stretch: a checkpoint made in it goes, and a new stretch starts, still private.</summary>
    [Fact]
    public async Task Clear_WhilePrivate_EndsTheOldStretch()
    {
        CheckpointsOn();
        _chat.Enqueue(FakeChatClient.Call("c1", NeonSidekick.Llm.Tools.WriteFileTool.ToolName, WriteArgs("note.txt", "hello")))
            .EnqueueText("Written.");
        string? id = null;
        string stretch = "";
        bool stillPrivate = false;
        string newStretch = "";
        StepsWhenIdle(
            Line("/private"),
            Line("write a ZebraQuartz note"),
            input => { id = Assert.Single(_checkpoints!.Records).Id; stretch = _running!.Private.StretchId; PushLine(input, "/clear"); },
            input => { stillPrivate = _running!.Private.IsPrivate; newStretch = _running.Private.StretchId; PushLine(input, "/exit"); });

        try
        {
            await RunAsync();

            Assert.NotNull(id);
            Assert.Equal([id!], _checkpoints!.RemovedNow);
            Assert.True(stillPrivate);
            Assert.NotEqual("", stretch);
            Assert.NotEqual(stretch, newStretch);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>Bare <c>/private</c> toggles (2026-11-30): on, then off after the end's yes; only the second line is saved.</summary>
    [Fact]
    public async Task Private_Bare_Toggles()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hidden.").EnqueueText("Saved.");
        StepsWhenIdle(Line("/private"), Line("a private line"), Line("/private"), Key(Keys.Down), Key(Keys.Enter), Line("a saved line"), Line("/exit"));

        try
        {
            string output = await RunAsync();

            int entered = output.IndexOf(PrivateText.EnteredNotice, StringComparison.Ordinal);
            Assert.True(entered >= 0, output);
            Assert.True(output.IndexOf(PrivateText.OffNotice, entered, StringComparison.Ordinal) > entered, output);
            using var store = OpenSessions();
            Assert.Equal("a saved line", Assert.Single(store.List(0)).Title);
            Assert.DoesNotContain("a private line", store.CommandHistory());
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary><c>/private on</c> while private says so; <c>/private new</c> (gone) is the usage line; the conversation stays private.</summary>
    [Fact]
    public async Task PrivateOn_WhilePrivate_SaysAlready_AndNew_IsTheUsage()
    {
        _settings.Update(d => d.TtsOutput = false);
        bool stillPrivate = false;
        StepsWhenIdle(
            Line("/private on"),
            Line("/private on"),
            Line("/private new"),
            input => { stillPrivate = _running!.Private.IsPrivate; PushLine(input, "/exit"); });

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.AlreadyNotice, output);
            Assert.Contains(PrivateText.Usage, output);
            Assert.True(stillPrivate);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>A no at the end's question stays private (2026-11-30, the user's answer: a way back out); the next line isn't saved.</summary>
    [Fact]
    public async Task PrivateOff_No_StaysPrivate()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hidden.");
        StepsWhenIdle(Line("/private"), Line("/private off"), Key(Keys.Char('n')), Key(Keys.Enter), Line("still hidden"), Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.StayedNotice, output);
            Assert.DoesNotContain(PrivateText.OffNotice, output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
            Assert.DoesNotContain("still hidden", store.CommandHistory());
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>A rendered picture under <c>Private pictures</c> <c>ask</c>, with the pane on: the three-row questions' fixture.</summary>
    private (Func<string[]> Drawn, string Folder) PrivatePictureOnThePane()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ImageTools = true; d.PrivatePictures = "ask"; });
        _geometry = new ScreenGeometry(() => null);
        _browser.Executable = OperatingSystem.IsWindows() ? @"C:\edge\msedge.exe" : "/Applications/Edge.app";
        _chat.Enqueue(FakeChatClient.Call("c1", NeonSidekick.Llm.Tools.RenderPictureTool.ToolName, new Dictionary<string, object?> { ["mermaid"] = "graph TD\nA-->B" }))
            .EnqueueText("Drawn.");
        string folder = Path.Combine(_settings.ProfileImagesDirectory, AppSettingsData.RenderFolderName);
        return (() => Directory.Exists(folder) ? Directory.GetFiles(folder, "diagram-*.png") : [], folder);
    }

    /// <summary>
    /// <c>/private off</c> with a picture to ask about (2026-11-30, the user's answer): Esc stays private and touches nothing; then <c>d</c> and Enter end
    /// it and delete the picture.
    /// </summary>
    [Fact]
    public async Task PrivateOff_OnThePane_EscStays_ThenDeleteEnds()
    {
        var (drawn, _) = PrivatePictureOnThePane();
        bool privateAfterEsc = false;
        int afterEsc = -1;
        bool privateAtEnd = true;
        StepsWhenIdle(
            Line("/private"),
            Line("draw a flowchart"),
            Line("/private off"),
            Key(Keys.Escape),
            input => { privateAfterEsc = _running!.Private.IsPrivate; afterEsc = drawn().Length; PushLine(input, "/private off"); },
            Key(Keys.Char('d')),
            Key(Keys.Enter),
            input => { privateAtEnd = _running!.Private.IsPrivate; PushLine(input, "/exit"); });

        try
        {
            string output = await RunAsync();

            Assert.True(privateAfterEsc, output);
            Assert.Equal(1, afterEsc);
            Assert.Contains(PrivateText.StayedNotice, output);
            Assert.False(privateAtEnd, output);
            Assert.Empty(drawn());
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>
    /// <c>/clear</c> in a private chat with a picture to ask about (2026-11-30): Esc is Cancel and clears nothing; then <c>k</c> and Enter clear it, keep
    /// the picture and stay private in a new stretch.
    /// </summary>
    [Fact]
    public async Task Clear_WhilePrivate_OnThePane_EscCancels_ThenKeepClears()
    {
        var (drawn, _) = PrivatePictureOnThePane();
        string stretch = "", afterEsc = "", afterKeep = "";
        bool privateAtEnd = false;
        int pictures = -1;
        StepsWhenIdle(
            Line("/private"),
            Line("draw a flowchart"),
            input => { stretch = _running!.Private.StretchId; PushLine(input, "/clear"); },
            Key(Keys.Escape),
            input => { afterEsc = _running!.Private.StretchId; PushLine(input, "/clear"); },
            Key(Keys.Char('k')),
            Key(Keys.Enter),
            input => { afterKeep = _running!.Private.StretchId; privateAtEnd = _running.Private.IsPrivate; pictures = drawn().Length; PushLine(input, "/exit"); });

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.NotClearedNotice, output);
            Assert.Equal(stretch, afterEsc);
            Assert.True(privateAtEnd, output);
            Assert.NotEqual(stretch, afterKeep);
            Assert.Equal(1, pictures);
        }
        finally
        {
            EndPrivateMode();
            foreach (string file in drawn())
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>Under <c>--private</c> the bare toggle is refused as <c>/private off</c> is.</summary>
    [Fact]
    public async Task UnderTheFlag_BarePrivate_IsRefusedAsOffIs()
    {
        _settings.Update(d => { d.TtsOutput = false; d.PrivateAtStart = true; });
        _overriddenBy = field => field == SettingsField.PrivateAtStart ? SidekickOptions.PrivateFlag : null;
        PushLine("/private");
        PushLine("/exit");

        try
        {
            string output = await RunAsync();

            Assert.Contains(PrivateText.OffRefused(SidekickOptions.PrivateFlag), output);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>
    /// A record a crashed copy left (2026-12-09, Item #5): its picture under <c>ask</c>, in this profile, with the copy that wrote it gone (the liveness
    /// seam swapped; put back by the returned scope).
    /// </summary>
    private (string Picture, string Record, IDisposable Restore) CrashedPrivateRecord()
    {
        string picture = Path.Combine(_settings.ProfileImagesDirectory, "camera", "left.png");
        Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
        File.WriteAllText(picture, "png");
        var data = new PrivateRecordFile
        {
            Pid = 987_654,
            Started = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            Host = Environment.MachineName,
            Stretch = "abc",
            Pictures = "ask",
            PictureFiles = [picture],
        };
        string record = Path.Combine(_settings.ProfileDirectory, PrivateRecord.FolderName, PrivateRecord.FileNameOf(data.Owner));
        PrivateRecord.Write(record, data);
        var (live, cannot) = (NeonSidekick.Files.OwnerLock.LiveOwner, NeonSidekick.Files.OwnerLock.CannotCheck);
        NeonSidekick.Files.OwnerLock.LiveOwner = owner => owner == NeonSidekick.Files.OwnerLock.Me;
        NeonSidekick.Files.OwnerLock.CannotCheck = _ => false;
        return (picture, record, new Undo(() => (NeonSidekick.Files.OwnerLock.LiveOwner, NeonSidekick.Files.OwnerLock.CannotCheck) = (live, cannot)));
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>
    /// The start finishes a crashed private conversation (2026-12-09, Item #5): under <c>ask</c> it asks once on the pane, Delete deletes the picture
    /// for good and removes the record, and the line says so.
    /// </summary>
    [Fact]
    public async Task Start_ACrashedPrivateConversation_AsksOnce_ThenDeleteDeletes()
    {
        _settings.Update(d => d.TtsOutput = false);
        _geometry = new ScreenGeometry(() => null);
        var (picture, record, restore) = CrashedPrivateRecord();
        using (restore)
        {
            StepsWhenIdle(Key(Keys.Char('d')), Key(Keys.Enter), Line("/exit"));

            string output = await RunAsync();

            Assert.False(File.Exists(picture), output);
            Assert.False(File.Exists(record));
            Assert.Contains(PrivateText.SweptDeletedLine(1, 0), output);
        }
    }

    /// <summary>
    /// The start's question cancelled as the app ends (2026-12-11, review #4) is no answer: the picture and the record wait for the next start.
    /// </summary>
    [Fact]
    public async Task Start_ACrashedPrivateConversation_ACancelIsNoAnswer_TheRecordStays()
    {
        _settings.Update(d => d.TtsOutput = false);
        _geometry = new ScreenGeometry(() => null);
        var (picture, record, restore) = CrashedPrivateRecord();
        using (restore)
        {
            using var stop = new CancellationTokenSource();
            var run = RunAsync(Scripted(), stop.Token);
            Assert.True(SpinWait.SpinUntil(() => Output.Contains(PrivateText.PicturesHint, StringComparison.Ordinal), TimeSpan.FromSeconds(10)));
            stop.Cancel();
            string output = await run;

            Assert.True(File.Exists(picture), output);
            Assert.True(File.Exists(record), output);
            Assert.DoesNotContain(PrivateText.SweptKeptLine(1, 0), output);
        }
    }

    /// <summary>
    /// <c>/private</c> on a conversation with no row but file checkpoints (2026-12-11, review #32): the ids stay on the private record until the
    /// store says they went, so a removal that failed is tried again by the next start's sweep.
    /// </summary>
    [Fact]
    public async Task Private_WithNoRowButCheckpoints_KeepsTheIdsOnTheRecord_UntilTheyGo()
    {
        CheckpointsOn();
        _settings.Update(d => d.SessionLogging = false);
        _checkpoints!.RemoveNowResult = false;
        _chat.Enqueue(FakeChatClient.Call("c1", NeonSidekick.Llm.Tools.WriteFileTool.ToolName, WriteArgs("note.txt", "hello")))
            .EnqueueText("Written.");
        string? id = null;
        StepsWhenIdle(
            Line("write a ZebraQuartz note"),
            input => { id = Assert.Single(_checkpoints!.Records).Id; PushLine(input, "/private"); },
            Key(Keys.Char('y')),
            Key(Keys.Enter),
            Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.NotNull(id);
            Assert.Contains(id!, _checkpoints.RemovedNow);
            string folder = Path.Combine(_settings.ProfileDirectory, PrivateRecord.FolderName);
            Assert.True(Directory.Exists(folder), output);
            Assert.Contains(id!, Directory.GetFiles(folder, "*.json").Select(PrivateRecord.Read).SelectMany(r => r!.Checkpoints));
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>The same question's Esc keeps the picture as the user's: the record goes, so it is never asked about again.</summary>
    [Fact]
    public async Task Start_ACrashedPrivateConversation_EscKeeps_AndIsNotAskedAgain()
    {
        _settings.Update(d => d.TtsOutput = false);
        _geometry = new ScreenGeometry(() => null);
        var (picture, record, restore) = CrashedPrivateRecord();
        using (restore)
        {
            StepsWhenIdle(Key(Keys.Escape), Line("/exit"));

            string output = await RunAsync();

            Assert.True(File.Exists(picture), output);
            Assert.False(File.Exists(record));
            Assert.Contains(PrivateText.SweptKeptLine(1, 0), output);
        }
    }
}
