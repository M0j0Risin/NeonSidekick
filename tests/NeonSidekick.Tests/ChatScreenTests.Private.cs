using System.Text;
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

    /// <summary>The upper rule's 🕶️ at the idle line, in a 40-row window with the input row at 100 (the upper rule at 99).</summary>
    private int PrivateMarkColumn() => ScreenPane.UpperRule("", folds: false, _console.Profile.Width, hidden: true).PrivateColumn;

    /// <summary>
    /// A double-click on the upper rule's 🕶️ (2026-12-01, the user's ask) asks first: No clears nothing; Yes clears as <c>/clear</c> does, a fresh
    /// private conversation after it. No transcript row for the click.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnThePrivateMark_AsksFirst_NoKeeps_YesClears()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.EnqueueText("One.");
        int x = PrivateMarkColumn();
        StepsWhenIdle(
            Line("/private"),
            Line("before the clear"),
            input => { input.PushClick(x, 99); input.PushClick(x, 99); },
            Key(Keys.Escape),   // No: nothing cleared
            input => { input.PushClick(x, 99); input.PushClick(x, 99); },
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
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.EnqueueText("One ", "two ", "three.");
        int x = PrivateMarkColumn();
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count != 1 || i != 1)
            {
                return;
            }

            for (int click = 0; click < 4; click++)
            {
                _scripted!.PushClick(x, 99);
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
    /// A double-click on the upper rule's 🫧 (2026-12-01, the user's ask) runs <see cref="NeonSidekick.Shell.ShellText.IsolationLandingLine"/>: the Tools pane on
    /// <c>Shell isolation</c>'s row, nothing switched (it switched isolation off for part of that day).
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnTheIsolationMark_LandsOnTheIsolationRow()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellIsolation = true; });
        if (!NeonSidekick.Shell.ShellContainment.Available(_settings.Current))
        {
            return;   // no backend here, so no 🫧 to click
        }

        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        int x = ScreenPane.UpperRule("", folds: false, _console.Profile.Width, isolated: true).IsolatedColumn;
        StepsWhenIdle(input => { input.PushClick(x, 99); input.PushClick(x, 99); }, Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.True(_settings.Current.ShellIsolation);
        Assert.Contains("\n▸ Shell isolation                 🫧 on\n", output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.SavedNotice(SettingsField.ShellIsolation, new AppSettingsData { ShellIsolation = false }, _settings.ProfileDirectory), output, StringComparison.Ordinal);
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
        string folder = Path.Combine(_settings.ProfileImagesDirectory, AppSettingsData.DefaultRenderOutputFolder);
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
            await RunAsync();

            Assert.True(there);
            Assert.Empty(Drawn());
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
        string folder = Path.Combine(_settings.ProfileImagesDirectory, AppSettingsData.DefaultRenderOutputFolder);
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
}
