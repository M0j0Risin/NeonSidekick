using NeonSidekick.Llm.Tools;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.Help;
using NeonSidekick.Prompts;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Custom slash commands on the screen (2026-10-30, plan i-want-to-talk-golden-sunbeam): a file in the profile's or the home's
/// <c>commands</c> folder typed as <c>/name</c> sends its body filled from the words after it, under the 🪄 notice; a built-in always
/// wins; under a reply it runs when the reply ends; <c>/help</c> has a Custom tab and a card; <c>/commands new</c> and <c>save</c> write files.
/// </summary>
public sealed partial class ChatScreenTests
{
    /// <summary>
    /// The fixture without <c>command_editor</c> (2026-12-13): <c>/commands</c>' list and pages keep the rows these tests count, with no
    /// <c>🪄 New with the model…</c> row or <c>improve</c> act.
    /// </summary>
    private void QuietCommandsPane() => _settings.Update(d => { d.TtsOutput = false; d.ToolsDisabled = [CommandEditorTool.ToolName]; });

    private string WriteCustomCommand(string name, string text, bool global = false)
    {
        string root = global ? _settings.GlobalCustomCommandsDirectory : _settings.ProfileCustomCommandsDirectory;
        string path = Path.Combine(root, name.Replace(':', Path.DirectorySeparatorChar) + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private const string ReviewFile = "---\ndescription: review a file\nargument-hint: <file> [focus]\n---\nReview $0 with care, looking at $1.";

    private static CustomCommand ReviewCommand(string path) =>
        new("review", CustomCommandScope.Profile, path, "review a file", "<file> [focus]", [], null, "Review $0 with care, looking at $1.");

    [Fact]
    public async Task CustomCommand_Typed_SendsItsFilledPrompt_UnderTheNotice()
    {
        QuietCommandsPane();
        string path = WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Reviewed.");
        PushLine("/review src/x.cs bugs");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("Review src/x.cs with care, looking at bugs.", UserText(Assert.Single(_chat.Requests)));
        Assert.Contains("› /review src/x.cs bugs", output);   // the typed line is the user row, never the prompt
        Assert.Contains("  · " + CustomCommandText.SentNotice(ReviewCommand(path)), output);
        Assert.DoesNotContain("› Review src/x.cs", output);
    }

    [Fact]
    public async Task CustomCommand_TitlesANewSession_WithTheTypedLine()
    {
        QuietCommandsPane();
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Reviewed.");
        PushLine("/review src/x.cs");
        PushLine("/exit");

        await RunAsync();

        using var store = new SessionStore(_settings.ProfileDirectory, _time);
        Assert.Equal("/review src/x.cs", Assert.Single(store.List(5)).Title);
    }

    [Fact]
    public async Task CustomCommand_ABuiltInWins_AndTheFileIsAnnouncedOnce()
    {
        QuietCommandsPane();
        WriteCustomCommand("usage", "Tell me about usage.");
        PushLine("/usage");
        PushLine("/usage");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);   // /usage ran both times
        Assert.Equal(1, Count(output, CustomCommandText.ShadowedByBuiltInNotice([new(new("usage", CustomCommandScope.Profile, Path.Combine(_settings.ProfileCustomCommandsDirectory, "usage.md"), null, null, [], null, "Tell me about usage."), "/usage", null)])));
    }

    [Fact]
    public async Task CustomCommand_NoModel_IsNoAssistantError_WithNoNotice()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmServers = []; d.LlmUrl = ""; });
        WriteCustomCommand("review", ReviewFile);
        PushLine("/review x");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Contains("  ✗ " + ChatScreen.NoAssistantError, output);
        Assert.DoesNotContain(CustomCommandText.Glyph + " /review from", output);
    }

    [Fact]
    public async Task CustomCommand_ABlankExpansion_IsItsError_AndNothingIsSent()
    {
        QuietCommandsPane();
        // "query", not "ask": /ask is built in since 2026-11-29 and would hide it.
        WriteCustomCommand("query", "---\nargument-hint: <question>\n---\n$ARGUMENTS");
        PushLine("/query");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Contains("  ✗ " + CustomCommandText.EmptyPromptError("/query", "<question>"), output);
    }

    [Fact]
    public async Task CustomCommand_ABareWord_IsSentAsText()
    {
        QuietCommandsPane();
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Sure.");
        PushLine("review");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal("review", UserText(Assert.Single(_chat.Requests)));
    }

    [Fact]
    public async Task WithGeometry_CustomCommand_TypedWithExtraSlashes_IsOfferedFixed()
    {
        QuietCommandsPane();
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Reviewed.");
        StepsWhenIdle(Line("//review a.cs"), Key(Keys.Enter), Key(Keys.Enter), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(Titled(ChatScreen.TypoTitle("/review a.cs")), output);
        Assert.StartsWith("Review a.cs with care", UserText(Assert.Single(_chat.Requests)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomCommand_UnderAReply_RunsWhenTheReplyEnds()
    {
        WriteCustomCommand("review", ReviewFile);
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/review a.cs");
            }
        });
        _chat.EnqueueText("Reviewed.");

        string output = await RunAsync();

        Assert.Contains("  · " + ChatScreen.MidTurnDeferredNotice("/review"), output);
        Assert.Contains(_chat.Requests, r => r.Last(m => m.Role == ChatRole.User).Text is { } text && text.StartsWith("Review a.cs with care", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CustomCommand_InALoop_SendsItsPromptEachPass()
    {
        QuietCommandsPane();
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("One.").EnqueueText("Two.");
        PushLine("/loop 2 /review a.cs");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.All(_chat.Requests, r => Assert.Equal("Review a.cs with care, looking at $1.", r.Last(m => m.Role == ChatRole.User).Text));
        using var store = new SessionStore(_settings.ProfileDirectory, _time);
        Assert.Equal("/review a.cs", Assert.Single(store.List(5)).Title);   // 2026-10-31, review P1-3: the typed line, as the idle line titles
    }

    /// <summary>A message loop with no model says so once and sends nothing (2026-10-31, review P3-2: each pass said it, and an endless loop spun).</summary>
    [Fact]
    public async Task ALoop_WithNoModel_SaysSoOnce()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmServers = []; d.LlmUrl = ""; });
        WriteCustomCommand("review", ReviewFile);
        PushLine("/loop 3 /review x");
        PushLine("/loop 3 hello");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Equal(2, Count(output, "✗ " + ChatScreen.NoAssistantError));
        Assert.DoesNotContain(CustomCommandText.Glyph + " /review from", output);
    }

    /// <summary>
    /// <c>/rewind</c> lists a custom command's turn by the line typed for it, not the prompt it sent (2026-10-31, review P1-5); a later
    /// <c>/commands save</c> refuses it (the user's call).
    /// </summary>
    [Fact]
    public async Task CustomCommand_RewindShowsTheTypedLine_AndSaveRefusesIt()
    {
        QuietCommandsPane();
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Reviewed.");
        StepsWhenIdle(Line("/review a.cs"), Line("/commands save again"), Line("/rewind"), Key(Keys.Enter), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(Titled(RewindText.ConfirmPrompt(new RewindTurn(1, 0, "/review a.cs", 0), new RewindCut(1, [], false, null, false))), output);
        Assert.Contains("✗ " + CustomCommandText.FromCustomCommandError("/review"), output);
        Assert.False(File.Exists(Path.Combine(_settings.ProfileCustomCommandsDirectory, "again.md")));
    }

    /// <summary>
    /// <c>/commands save</c> under a reply saves the message that reply answers, at once, never one queued since (2026-10-31, review P8-2).
    /// </summary>
    [Fact]
    public async Task CommandsSave_UnderAReply_SavesTheMessageItAnswers()
    {
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("the next one");
                PushLine("/commands save hi");
            }
        });
        _chat.EnqueueText("Two.");

        string output = await RunAsync();

        string path = Path.Combine(_settings.ProfileCustomCommandsDirectory, "hi.md");
        Assert.True(File.Exists(path));
        Assert.Contains("hi", CustomCommandFile.Read(File.ReadAllText(path)).Body, StringComparison.Ordinal);
        Assert.DoesNotContain("the next one", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/commands"), output);
    }

    [Fact]
    public async Task CustomCommand_HelpWithItsWord_ShowsTheCard_WithNoModelCall()
    {
        QuietCommandsPane();
        _console.Profile.Width = 400;
        string path = WriteCustomCommand("review", ReviewFile);
        PushLine("/help review");
        PushLine("/help /review");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Equal(2, Count(output, "/review <file> [focus] — your custom command, from the profile's commands."));
        Assert.Contains(path, output);
        Assert.DoesNotContain(HelpText.NotAskedNotice, output);
        Assert.Equal(2, Count(output, CustomCommandText.ManualWayOut("/review")));   // 2026-10-31, the user's call
    }

    /// <summary>A Skipped file named after /help has a short card with its reason, no model asked (2026-10-31, review P4-6).</summary>
    [Fact]
    public async Task CustomCommand_HelpWithASkippedFilesName_ShowsWhy()
    {
        QuietCommandsPane();
        _console.Profile.Width = 400;
        WriteCustomCommand("broken", "---\ndescription: x\n---\n");
        PushLine("/help broken");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Contains(CustomCommandText.SkippedCardHead, output);
        Assert.Contains(CustomCommandText.EmptyBodyProblem, output);
    }

    [Fact]
    public async Task CustomCommand_TheHelpLines_ListItUnderCustom()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmServers = []; d.LlmUrl = ""; });
        _console.Profile.Width = 400;
        WriteCustomCommand("review", ReviewFile);
        PushLine("/help");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.All(CustomCommandText.HelpLines(new CustomCommandScan([ReviewCommand(Path.Combine(_settings.ProfileCustomCommandsDirectory, "review.md"))], [], [])),
            line => Assert.Contains(line.TrimEnd(), output));
    }

    [Fact]
    public async Task CustomCommand_CommandsNew_WritesTheTemplate_AndOpensIt()
    {
        QuietCommandsPane();
        PushLine("/commands new triage");
        PushLine("/commands new triage");
        PushLine("/exit");

        string output = await RunAsync();

        string path = Path.Combine(_settings.ProfileCustomCommandsDirectory, "triage.md");
        Assert.Equal(CustomCommandText.Template("triage"), File.ReadAllText(path).ReplaceLineEndings("\n"));
        Assert.Equal([path], _openedFiles);
        Assert.Contains("  · " + CustomCommandText.CreatedNotice("triage", path), output);
        Assert.Contains("  ✗ " + CustomCommandText.ExistsError("triage", CustomCommandScope.Profile), output);   // the second never overwrites
    }

    [Fact]
    public async Task CustomCommand_CommandsSave_ThenTyped_SendsTheSameText()
    {
        QuietCommandsPane();
        _chat.EnqueueText("First.").EnqueueText("Again.");
        PushLine("Summarize the diff in three bullets");
        PushLine("/commands save sum");
        PushLine("/sum");
        PushLine("/exit");

        string output = await RunAsync();

        string path = Path.Combine(_settings.ProfileCustomCommandsDirectory, "sum.md");
        Assert.True(File.Exists(path));
        Assert.Contains(CustomCommandText.SavedNotice("sum", path, "Summarize the diff in three bullets"), output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(UserText(_chat.Requests[0]), _chat.Requests[1].Last(m => m.Role == ChatRole.User).Text);
    }

    [Fact]
    public async Task CustomCommand_CommandsSave_WithNothingSent_IsItsError()
    {
        QuietCommandsPane();
        PushLine("/commands save sum");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ " + CustomCommandText.NothingToSaveError, output);
        Assert.False(Directory.Exists(_settings.ProfileCustomCommandsDirectory) && Directory.EnumerateFiles(_settings.ProfileCustomCommandsDirectory).Any());
    }

    [Fact]
    public async Task CustomCommand_ASavedPromptOfItsWord_RunsIt()
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        SavePrompts("/review a.cs");
        _chat.EnqueueText("Reviewed.");
        StepsWhenIdle(Line("/prompts"), Key(Keys.Enter), Line("/exit"));

        await RunAsync();

        Assert.StartsWith("Review a.cs with care", UserText(Assert.Single(_chat.Requests)), StringComparison.Ordinal);
    }

    /// <summary><c>/prompts</c>' <c>m</c>: a name typed, the scope picked, the prompt saved as a command that then runs.</summary>
    [Fact]
    public async Task CustomCommand_APromptsM_SavesTheSavedPromptAsACommand()
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        SavePrompts("Summarize the diff.");
        _chat.EnqueueText("Summed.");
        var steps = new List<Action<ScriptedInput>> { Line("/prompts"), Key(Keys.Alt(SavedPromptText.AsCommandKey)) };
        steps.AddRange("sum".Select(c => Key(Keys.Char(c))));
        steps.AddRange([Key(Keys.Enter), Key(Keys.Enter), Key(Keys.Escape), Line("/sum"), Line("/exit")]);   // the name, profile, the pane closed
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        string path = Path.Combine(_settings.ProfileCustomCommandsDirectory, "sum.md");
        Assert.Contains(SavedPromptText.AsCommandScopeTitle("sum"), output);
        Assert.True(File.Exists(path));
        Assert.Equal("Summarize the diff.", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(SavedPromptText.AsCommandButton, SavedPromptsMenu.Buttons[6].Title);   // last, after to draft (2026-11-29, the user's order)
    }

    [Fact]
    public async Task CustomCommand_ThePanesUse_PutsTheWordOnTheDraft()
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        _chat.EnqueueText("Reviewed.");
        StepsWhenIdle(
            Line("/commands"),
            Key(Keys.Down),    // /review, under + New command… (the gap and the Commands heading are no stops)
            Key(Keys.Enter),   // its page
            Key(Keys.Enter),   // use
            Key(Keys.Char('x')),
            Key(Keys.Enter),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(CustomCommandText.PageTitle("/review"), output);
        Assert.Contains("› /review x", output);
        Assert.StartsWith("Review x with care", UserText(Assert.Single(_chat.Requests)), StringComparison.Ordinal);
    }

    /// <summary>The review series' #10: a typed word then Enter opens the command it finds, on this scope's tab and on the next; the cursor sat on + New command….</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CustomCommand_ThePane_ATypedWordThenEnter_OpensTheMatch(bool nextScope)
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        WriteCustomCommand("triage", "Triage it.");
        var steps = new List<Action<ScriptedInput>> { Line("/commands"), Key(Keys.Char('t')), Key(Keys.Char('r')), Key(Keys.Char('i')) };
        if (nextScope)
        {
            steps.Add(Key(Keys.Right));   // the profile's tab
        }

        steps.AddRange([Key(Keys.Enter), Key(Keys.Escape), Key(Keys.Escape), Key(Keys.Escape), Line("/exit")]);   // its page, the list, the filter, the pane
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(CustomCommandText.PageTitle("/triage"), output);
    }

    [Fact]
    public async Task CustomCommand_ThePane_ListsCommandsAndTheNewRow()
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        WriteCustomCommand("review", ReviewFile);
        WriteCustomCommand("triage", "Triage it.", global: true);
        StepsWhenIdle(Line("/commands"), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(CustomCommandText.NewRow, output);
        Assert.Contains("/review  <file> [focus]  review a file · profile", output);
        Assert.Contains("/triage                  Triage it. · global", output);   // no description: the body's first line, Claude Code's way
        Assert.Empty(_chat.Requests);
        Assert.Contains(CustomCommandText.Title, output);   // the heading wears the glyph (2026-11-01, the user's ask)
        Assert.Equal("🪄 Commands › /review", CustomCommandText.PageTitle("/review"));
    }

    /// <summary>
    /// The 🪄 toolbar item (2026-11-01, the user's ask): off by default; ticked, a double-click opens the pane as <c>/commands</c> does, and the
    /// typed draft is still on the row after Esc.
    /// </summary>
    [Fact]
    public async Task CustomCommands_TheToolbarsItem_OpensThePane_TheDraftStays()
    {
        Assert.Contains(ToolbarItems.Commands, ToolbarItems.Defaults);   // on by default since 2026-11-07 (the user's ask); off until then
        _settings.Update(d => { d.TtsOutput = false; d.ToolbarItems = [ToolbarItems.Commands]; });
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);   // the line: row 100, the rule 101, the hint row 102, the toolbar 103
        WriteCustomCommand("triage", "Triage it.", global: true);
        _chat.EnqueueText("Drafted.");
        StepsWhenIdle(
        [
            .. Typed("my draft"),
            input => { input.PushClick(0, 103); input.PushClick(0, 103); },   // 🪄
            Key(Keys.Escape),                                                  // the pane closed
            Key(Keys.Enter),                                                   // the draft, still on the row, sent
            Line("/exit"),
        ]);

        string output = await RunAsync();

        Assert.Contains(CustomCommandText.Title, output);
        Assert.Contains("/triage  Triage it. · global", output);   // no command here takes arguments: no column for them
        Assert.Equal("my draft", UserText(Assert.Single(_chat.Requests)));
    }

    /// <summary>
    /// The argument editor's save reaches the <c>/</c> list (2026-12-12): the pane's close calls <c>CommandsChanged()</c>, so typing the command
    /// after it shows the new hint in its note, no other wiring.
    /// </summary>
    [Fact]
    public async Task CustomCommand_ArgumentsSaved_TheSlashListShowsTheNewHint()
    {
        CommandsPane();
        string path = WriteCustomCommand("poem", "---\ndescription: write a poem\n---\nWrite a poem about $subject.");
        StepsWhenIdle([Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            .. Enumerable.Repeat(Key(Keys.Down), 6), Key(Keys.Enter),   // arguments
            Key(Keys.Char('a')), .. "subject".Select(c => Key(Keys.Char(c))), Key(Keys.Enter),
            Key(Keys.Char(' ')), Key(Keys.Char('s')),                   // required, saved
            Key(Keys.Escape), Key(Keys.Escape),                         // the page, the list
            Key(Keys.Char('/')), Key(Keys.Char('p')), Key(Keys.Char('o')), Key(Keys.Char('e')),
            Key(Keys.Escape), Key(Keys.Escape), Line("/exit")]);

        string output = await RunAsync();

        Assert.Contains("argument-hint: <subject>\narguments: [subject]\n", File.ReadAllText(path));
        string saved = CustomCommandText.ArgumentsSavedNotice("/poem", "<subject>");
        string note = CustomCommandText.CompletionNote(new CustomCommand("poem", CustomCommandScope.Profile, path, "write a poem", "<subject>", ["subject"], null, ""));
        Assert.Contains(saved, output);
        Assert.True(output.LastIndexOf(note, StringComparison.Ordinal) > output.IndexOf(saved, StringComparison.Ordinal));
    }

    // ── Convert and clone as a skill (2026-11-28, Item #14 of the /usage cleanup) ─────────────

    private void CommandsPane()
    {
        QuietCommandsPane();
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
    }

    private string SkillFile(string name) => Path.Combine(_settings.SkillsView.ProfileSkills, name, NeonSidekick.Skills.SkillCatalog.FileName);

    /// <summary>
    /// Clone as skill (2026-11-28): <c>/frontend:component</c> becomes skill <c>frontend-component</c> with the description and body, no argument
    /// hint and no <c>model:</c>; an escaped placeholder is plain text, a live one named on the caption; the command stays.
    /// </summary>
    [Fact]
    public async Task CustomCommand_CloneAsSkill_WritesTheSkill_AndTheCommandStays()
    {
        CommandsPane();
        string path = WriteCustomCommand("frontend:component", "---\ndescription: make a component\nargument-hint: <name>\nmodel: opus\n---\nBuild $ARGUMENTS as a component; keep \\$1 literal.");
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),   // clone as skill
            Key(Keys.Enter),   // where: the source's own scope (2026-11-30)
            Key(Keys.Down), Key(Keys.Enter),   // Yes
            Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        string text = File.ReadAllText(SkillFile("frontend-component"));
        Assert.Contains("name: frontend-component\n", text);
        Assert.Contains("description: make a component\n", text);
        Assert.Contains("Build $ARGUMENTS as a component; keep $1 literal.", text);
        Assert.DoesNotContain("argument-hint", text);
        Assert.DoesNotContain("model:", text);
        Assert.True(File.Exists(path));
        Assert.Contains(ConvertText.CloneCommandQuestion("/frontend:component", "frontend-component"), output);
        Assert.Contains(ConvertText.PlaceholdersNote(["$ARGUMENTS"]), output);
        Assert.Contains(ConvertText.CommandKeysNote(["model"]), output);
        Assert.Contains(ConvertText.CommandClonedNotice("/frontend:component", "frontend-component", NeonSidekick.Skills.SkillScope.Profile), output);
    }

    /// <summary>Convert to skill: the skill written, then the command's file through the bin.</summary>
    [Fact]
    public async Task CustomCommand_ConvertToSkill_SendsTheFileToTheBin()
    {
        CommandsPane();
        _settings.Update(d => { d.FileDeletesToRecycleBin = true; d.ToolsDisabled = [CommandEditorTool.ToolName]; });
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        string path = WriteCustomCommand("review", ReviewFile);
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),   // convert to skill
            Key(Keys.Enter),   // where: the source's own scope (2026-11-30)
            Key(Keys.Down), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.True(File.Exists(SkillFile("review")));
        Assert.Equal(Path.GetFullPath(path), Assert.Single(bin.Moved));
        Assert.False(File.Exists(path));
        Assert.Contains(ConvertText.CommandConvertedNotice("/review", "review", NeonSidekick.Skills.SkillScope.Profile, NeonSidekick.Files.DeleteWay.Recycled), output);
    }

    /// <summary>
    /// The bin's probe finds no bin on the command's drive (2026-11-29, the review of 48472034's #36): the question says for good with the reason,
    /// and Yes deletes the file for good, nothing handed to the bin.
    /// </summary>
    [Fact]
    public async Task CustomCommand_ConvertToSkill_TheProbeFindsNoBin_AsksForGood()
    {
        CommandsPane();
        _settings.Update(d => { d.FileDeletesToRecycleBin = true; d.ToolsDisabled = [CommandEditorTool.ToolName]; });
        var bin = new FakeRecycleBin { ProbeAnswer = new NeonSidekick.Files.RecycleResult(NeonSidekick.Files.RecycleOutcome.NoBin) };
        _recycleBin = bin;
        string path = WriteCustomCommand("review", ReviewFile);
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),   // convert to skill
            Key(Keys.Enter),   // where: the source's own scope (2026-11-30)
            Key(Keys.Down), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ConvertText.CommandForGoodNote(NeonSidekick.Files.FileText.RecycleNoBinHere), output);
        Assert.Empty(bin.Moved);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(SkillFile("review")));
        Assert.Contains(ConvertText.CommandConvertedNotice("/review", "review", NeonSidekick.Skills.SkillScope.Profile, NeonSidekick.Files.DeleteWay.DeletedNoBin), output);
    }

    /// <summary>
    /// A command whose frontmatter has no closing line (2026-11-29, #51): convert is refused before any question (it would lose the frontmatter),
    /// and the file stays.
    /// </summary>
    [Fact]
    public async Task CustomCommand_ConvertToSkill_AFrontmatterWarning_IsRefused()
    {
        CommandsPane();
        string path = WriteCustomCommand("broken", "---\ndescription: half a header\nCheck the build.\n");
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),   // convert to skill
            Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ConvertText.FrontmatterConvertError("/broken"), output);
        Assert.DoesNotContain(ConvertText.ConvertCommandQuestion("/broken", "broken"), output);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(SkillFile("broken")));
    }

    /// <summary>With Agent skills off the two words still write the skill (the user's call), the line saying the model isn't offered it yet.</summary>
    [Fact]
    public async Task CustomCommand_CloneAsSkill_WithAgentSkillsOff_WritesIt_AndSaysSo()
    {
        CommandsPane();
        _settings.Update(d => { d.AgentSkills = false; d.ToolsDisabled = [CommandEditorTool.ToolName]; });
        WriteCustomCommand("review", ReviewFile);
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Enter),   // where: the source's own scope (2026-11-30)
            Key(Keys.Down), Key(Keys.Enter), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.True(File.Exists(SkillFile("review")));
        Assert.Contains(ConvertText.SkillsOffNote, output);
    }

    /// <summary>
    /// A body over a skill's 64,000 characters (a command file may hold 64 KiB) is refused before any question, with nothing written. A blank
    /// body never gets here: the list shows it as a Skipped row.
    /// </summary>
    [Fact]
    public async Task CustomCommand_CloneAsSkill_ABodyTooLongForASkill_IsRefused()
    {
        CommandsPane();
        WriteCustomCommand("empty", "---\ndescription: a long one\n---\n" + new string('a', NeonSidekick.Skills.SkillEditor.MaxInstructionChars + 500) + "\n");
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ConvertText.TooLongCommandError("/empty"), output);
        Assert.DoesNotContain(ConvertText.CloneCommandQuestion("/empty", "empty"), output);
        Assert.False(File.Exists(SkillFile("empty")));
    }

    /// <summary>
    /// The external root counts for the name by External skills alone (2026-11-28): with Agent skills off and an external <c>review</c>, clone as
    /// skill on <c>/review</c> asks for another name, and Esc there writes nothing.
    /// </summary>
    [Fact]
    public async Task CustomCommand_CloneAsSkill_AnExternalSkillsName_AsksForAnother()
    {
        CommandsPane();
        _settings.Update(d => { d.AgentSkills = false; d.ExternalSkills = true; d.ToolsDisabled = [CommandEditorTool.ToolName]; });
        string external = Path.Combine(_dir, "agents-skills", "review");
        Directory.CreateDirectory(external);
        File.WriteAllText(Path.Combine(external, NeonSidekick.Skills.SkillCatalog.FileName), "---\nname: review\ndescription: d\n---\n\nbody\n");
        WriteCustomCommand("review", ReviewFile);
        StepsWhenIdle(Line("/commands"), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter),
            Key(Keys.Enter),   // where: the source's own scope (2026-11-30)
            Key(Keys.Escape), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ConvertText.SkillNameTakenError("review", NeonSidekick.Skills.SkillScope.External), output);
        Assert.False(File.Exists(SkillFile("review")));
    }
}
