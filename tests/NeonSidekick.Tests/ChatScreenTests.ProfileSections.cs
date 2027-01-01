using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Files;
using NeonSidekick.Mcp;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/profile push|pull mcp|links|youtube|midi|monitors|skills</c> (2026-10-25, the user's ask; youtube was videos until 2026-11-08): each section's yes, its overwrite, its nothing to
/// copy (nothing asked) and its no, over the files of two profiles in the fixture's home.
/// </summary>
public sealed partial class ChatScreenTests
{
    private string McpFileHere => McpConfigFile.ProfilePath(_settings.ProfileDirectory);

    private string McpFileOf(string profile) => McpConfigFile.ProfilePath(ProfileDir(profile));

    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // ── mcp ──────────────────────────────────────────────────────────────────

    /// <summary>A push adds what the target lacks, keeps a same-named one that differs (any case), and keeps the target's comments.</summary>
    [Fact]
    public async Task ProfilePushMcp_Yes_AddsMissing_KeepsSameNamed_AndTheComments()
    {
        WorkProfile();
        WriteFile(McpFileHere, """
            { "mcpServers": {
                "files": { "command": "files-server", "env": { "TOKEN": "abc" } },
                "docker": { "command": "docker", "args": ["mcp", "gateway", "run"] },
                "same": { "url": "http://localhost:9000/mcp" }
            } }
            """);
        WriteFile(McpFileOf("work"), """
            {
              // the work servers
              "mcpServers": {
                "Docker": { "command": "docker-old" },
                "same": { "url": "http://localhost:9000/mcp" }
              }
            }
            """);
        PushLine("/profile push mcp work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMcpPrompt(["files"], 0, "work", pull: false), output);
        Assert.Contains(ChatScreen.ProfileMcpCopiedNotice(1, 0, 1, 1, 0, 0, "work", pull: false), output);
        string text = File.ReadAllText(McpFileOf("work"));
        Assert.Contains("// the work servers", text);
        var load = McpConfigFile.Load(McpFileOf("work"));
        Assert.Equal(["Docker", "same", "files"], load.Servers.Select(s => s.Key));
        Assert.Equal("docker-old", load.Servers[0].Value.Command);
        Assert.Equal("abc", McpSecrets.Reveal(load.Servers[2].Value).Config!.Env!["TOKEN"]);   // encrypted by the load where the store can (2026-11-19)
    }

    /// <summary>
    /// A push answered No changes no byte of the other profile's file (2026-11-20, the mcp-ask review's #122): the reads behind the question
    /// only look, so its plain token stays plain until that profile connects, and the question no longer calls the values plain text.
    /// </summary>
    [Fact]
    public async Task ProfilePushMcp_AnsweredNo_ChangesNoByte_OfTheOtherProfilesFile()
    {
        WorkProfile();
        WriteFile(McpFileHere, """{ "mcpServers": { "files": { "command": "files-server", "env": { "GITHUB_TOKEN": "plain-here" } } } }""");
        WriteFile(McpFileOf("work"), """{ "mcpServers": { "other": { "command": "o", "env": { "API_KEY": "plain-there" } } } }""");
        byte[] there = File.ReadAllBytes(McpFileOf("work"));   // this profile's own file is sealed by the start's connect, as designed
        PushLine("/profile push mcp work");
        _console.Input.PushKey(Keys.Enter);   // No is on the cursor
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMcpPrompt(["files"], 0, "work", pull: false), output);
        Assert.EndsWith("Their env, headers and args go as written; an encrypted value stays encrypted.", ChatScreen.ProfileMcpPrompt(["files"], 0, "work", pull: false));
        Assert.Equal(there, File.ReadAllBytes(McpFileOf("work")));
    }

    /// <summary>
    /// A pushed server's <c>ask</c> and <c>instructions</c> (2026-11-19) arrive as written, and the parsed mode never: no <c>askMode</c> key;
    /// a server with a bad <c>ask</c> is a problem, skipped and counted.
    /// </summary>
    [Fact]
    public async Task ProfilePushMcp_CarriesAskAndInstructions_AsWritten_AndNoAskMode()
    {
        WorkProfile();
        WriteFile(McpFileHere, """{ "mcpServers": { "careful": { "command": "c", "ask": "always", "instructions": false }, "typo": { "command": "t", "ask": "sometimes" } } }""");
        WriteFile(McpFileOf("work"), """{ "mcpServers": {} }""");
        PushLine("/profile push mcp work");
        PickYes();
        PushLine("/exit");

        await RunAsync();

        string text = File.ReadAllText(McpFileOf("work"));
        Assert.Contains("\"ask\": \"always\"", text);
        Assert.Contains("\"instructions\": false", text);
        Assert.DoesNotContain("askMode", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("instructionsOn", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("typo", text);
        var careful = Assert.Single(McpConfigFile.Load(McpFileOf("work")).Servers).Value;
        Assert.Equal(McpAskMode.Always, careful.AskMode);
    }

    /// <summary>With overwrite a same-named server (any case) is replaced, the target's spelling kept; MCP off, a note says so.</summary>
    [Fact]
    public async Task ProfilePullMcp_Overwrite_ReplacesSameNamed_KeepingTheTargetsSpelling()
    {
        WorkProfile();
        WriteFile(McpFileHere, """{ "mcpServers": { "Docker": { "command": "docker-old" }, "mine": { "command": "mine" } } }""");
        WriteFile(McpFileOf("work"), """{ "mcpServers": { "docker": { "command": "docker-new" }, "bad": { } } }""");
        PushLine("/profile pull mcp work overwrite");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMcpPrompt(["Docker"], 1, "work", pull: true), output);
        Assert.Contains(ChatScreen.ProfileMcpCopiedNotice(0, 1, 0, 0, 1, 0, "work", pull: true), output);   // the bad entry counted
        Assert.Contains(ChatScreen.ProfileMcpOffNotice, output);
        var load = McpConfigFile.Load(McpFileHere);
        Assert.Equal(["Docker", "mine"], load.Servers.Select(s => s.Key));
        Assert.Equal("docker-new", load.Servers[0].Value.Command);
    }

    /// <summary>A pull with MCP on reloads, so the copied server connects at once.</summary>
    [Fact]
    public async Task ProfilePullMcp_WithMcpOn_Reloads()
    {
        WorkProfile();
        McpServer();
        WriteFile(McpFileOf("work"), """{ "mcpServers": { "other": { "command": "other-server" } } }""");
        PushLine("/profile pull mcp work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMcpCopiedNotice(1, 0, 0, 0, 0, 0, "work", pull: true), output);
        Assert.Contains(McpText.ReloadedNotice(1, 0, 1), output);
        Assert.Equal(["pipe", "other"], _mcpServers.Requested.Select(r => r.Name));
    }

    /// <summary>Every server there already: said, nothing asked; no servers of its own: said too.</summary>
    [Fact]
    public async Task ProfilePushMcp_NothingNew_OrNone_SaysSo()
    {
        WorkProfile();
        PushLine("/profile push mcp work");   // this profile has no mcp.json
        PushLine("/profile pull mcp work");   // work's is empty
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMcpNothingNotice("work", pull: false), output);
        Assert.Contains(ChatScreen.ProfileMcpNothingNotice("work", pull: true), output);
        Assert.DoesNotContain(ChatScreen.KeptNotice, output);
    }

    /// <summary>A target whose mcpServers is null loads as empty but takes no add: the editor's refusal, the file unchanged; a no keeps.</summary>
    [Fact]
    public async Task ProfilePushMcp_ANullSection_IsRefused_AndANoKeeps()
    {
        WorkProfile();
        WriteFile(McpFileHere, """{ "mcpServers": { "files": { "command": "files-server" } } }""");
        const string broken = """{ "mcpServers": null }""";
        WriteFile(McpFileOf("work"), broken);
        PushLine("/profile push mcp work");
        _console.Input.PushKey(Keys.Enter);   // No is on the cursor
        PushLine("/profile push mcp work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + ChatScreen.KeptNotice, output);
        Assert.Contains("Could not copy the MCP servers (0 written first): ", output);
        Assert.Equal(broken, File.ReadAllText(McpFileOf("work")));
    }

    /// <summary>A push into a profile with no folder yet makes it, the file from the empty text.</summary>
    [Fact]
    public async Task ProfilePushMcp_IntoAProfileWithNoFolder_MakesTheFile()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        WriteFile(McpFileHere, """{ "mcpServers": { "files": { "command": "files-server" } } }""");
        PushLine("/profile push mcp work");
        PickYes();
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(["files"], McpConfigFile.Load(McpFileOf("work")).Servers.Select(s => s.Key));
    }

    // ── links ────────────────────────────────────────────────────────────────

    /// <summary>A push appends in order, skipping an address the target holds; the source is untouched.</summary>
    [Fact]
    public async Task ProfilePushLinks_Yes_AppendsAndSkips()
    {
        WorkProfile();
        var here = new BrowserLinks(_settings.ProfileDirectory);
        here.Add("https://example.com/a", "A", out _);
        here.Add("https://example.com/b", "B", out _);
        new BrowserLinks(ProfileDir("work")).Add("https://EXAMPLE.com/b", "Theirs", out _);
        PushLine("/profile push links work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("Copy 2 links into \"work\"?", output);
        Assert.Contains("(1 link copied into \"work\", 1 already there)", output);
        Assert.Equal([("https://EXAMPLE.com/b", "Theirs"), ("https://example.com/a", "A")], new BrowserLinks(ProfileDir("work")).List().Select(l => (l.Url, l.Name)));
        Assert.Equal(2, here.List().Count);
    }

    /// <summary>A pull with overwrite replaces this profile's list and tells an open Browser window.</summary>
    [Fact]
    public async Task ProfilePullLinks_Overwrite_Replaces_AndTellsTheWindow()
    {
        WorkProfile();
        _browserWindow = new FakeBrowserWindow();
        new BrowserLinks(_settings.ProfileDirectory).Add("https://example.com/mine", null, out _);
        new BrowserLinks(ProfileDir("work")).Add("https://example.com/theirs", "Theirs", out _);
        PushLine("/profile pull links work overwrite");
        PickYes();
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(["https://example.com/theirs"], new BrowserLinks(_settings.ProfileDirectory).List().Select(l => l.Url));
        Assert.Equal(1, _browserWindow.LinksChangedCount);
    }

    /// <summary>None to copy: said, nothing asked.</summary>
    [Fact]
    public async Task ProfilePullLinks_FromAProfileWithNone_SaysSo()
    {
        WorkProfile();
        PushLine("/profile pull links work");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileLinksNothingNotice("work", pull: true), output);
    }

    // ── videos ───────────────────────────────────────────────────────────────

    /// <summary>A push appends whole records, skipping an id the target holds; a broken target file is refused and left alone.</summary>
    [Fact]
    public async Task ProfilePushVideos_Yes_AppendsWholeRecords_AndABrokenTargetIsRefused()
    {
        WorkProfile();
        var here = new YouTubeLibrary(_settings.ProfileDirectory);
        here.Add("dQw4w9WgXcQ", "Song", "Rick", 212, position: 60);
        here.Add("aaaaaaaaaaa", "Other");
        new YouTubeLibrary(ProfileDir("work")).Add("aaaaaaaaaaa");
        PushLine("/profile push youtube work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("(1 saved video copied into \"work\", 1 already there)", output);
        var theirs = new YouTubeLibrary(ProfileDir("work")).List();
        Assert.Equal(["aaaaaaaaaaa", "dQw4w9WgXcQ"], theirs.Select(v => v.Id));
        Assert.Equal("Other", theirs[0].Title);   // a skipped one's blank filled
        Assert.Equal(60, theirs[1].Position);
    }

    [Fact]
    public async Task ProfilePushVideos_IntoABrokenFile_IsRefused()
    {
        WorkProfile();
        new YouTubeLibrary(_settings.ProfileDirectory).Add("dQw4w9WgXcQ", "Song");
        string path = new YouTubeLibrary(ProfileDir("work")).FilePath;
        WriteFile(path, "{ not json");
        PushLine("/profile push youtube work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileVideosFailedError(YouTubeImportOutcome.Unreadable, "work", pull: false), output);
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    // ── MIDI bindings (2026-11-12, the MIDI plan) ───────────────────────────────

    /// <summary>A push adds the buttons the target lacks and keeps its own for a button both bind; overwrite replaces its list.</summary>
    [Fact]
    public async Task ProfilePushMidi_Yes_AddsTheNewButtons_AndOverwriteReplaces()
    {
        WorkProfile();
        var pedal = new Midi.MidiTrigger("FS-4", 0, Midi.MidiKind.ControlChange, 1, 80);
        var pad = new Midi.MidiTrigger("Pad", 0, Midi.MidiKind.Note, 10, 36);
        var here = new Midi.MidiBindings(_settings.ProfileDirectory);
        here.Bind(pedal, "/voice");
        here.Bind(pad, "/camera snap");
        var theirs = new Midi.MidiBindings(ProfileDir("work"));
        theirs.Bind(pedal, "/tts toggle");
        PushLine("/profile push midi work");
        PickYes();
        PushLine("/profile push midi work overwrite");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("(1 MIDI binding copied into \"work\", 1 already there)", output);
        Assert.Equal(["/voice", "/camera snap"], theirs.Load().Bindings.Select(b => b.Command));
    }

    [Fact]
    public async Task ProfilePullMidi_FromAProfileWithNone_SaysSo_AsksNothing()
    {
        WorkProfile();
        PushLine("/profile pull midi work");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMidiNothingNotice("work", pull: true), output);
    }

    [Fact]
    public async Task ProfilePullMidi_IntoABrokenFile_IsRefused_AndItIsLeftAlone()
    {
        WorkProfile();
        string path = Profiles.ConfigPath(_settings.ProfileDirectory, Midi.MidiBindings.FileName);
        WriteFile(path, "{ not json");
        new Midi.MidiBindings(ProfileDir("work")).Bind(new Midi.MidiTrigger("FS-4", 0, Midi.MidiKind.ControlChange, 1, 80), "/tts");
        PushLine("/profile pull midi work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMidiFailedError(Midi.MidiImportOutcome.Unreadable, "work", pull: true), output);
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    /// <summary>A pull from a broken source file names the source's problem, never "no bindings" (2026-11-14, the review's #59); nothing changes.</summary>
    [Fact]
    public async Task ProfilePullMidi_FromABrokenFile_SaysSo()
    {
        WorkProfile();
        WriteFile(Profiles.ConfigPath(ProfileDir("work"), Midi.MidiBindings.FileName), "{ not json");
        PushLine("/profile pull midi work");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMidiSourceError("work", pull: true), output);
        Assert.DoesNotContain(ChatScreen.ProfileMidiNothingNotice("work", pull: true), output);
        Assert.False(File.Exists(Profiles.ConfigPath(_settings.ProfileDirectory, Midi.MidiBindings.FileName)));
    }

    // ── monitors ─────────────────────────────────────────────────────────────

    /// <summary>A push merges by monitor key: the target's own name and PC input kept, the rest added.</summary>
    [Fact]
    public async Task ProfilePushMonitors_Yes_Merges()
    {
        Profiles.Create(_dir, "work", new AppSettingsData
        {
            MonitorInputNames = new() { ["key-a/0f"] = "Desk" },
            MonitorPcInputs = ["key-a/11"],
        });
        _settings.Update(d =>
        {
            d.MonitorInputNames = new() { ["key-a/0f"] = "Laptop", ["key-a/11"] = "PC" };
            d.MonitorInputsHidden = ["key-a/12"];
            d.MonitorPcInputs = ["key-a/0F"];
        });
        PushLine("/profile push monitors work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMonitorsPrompt(4, "work", overwrite: false), output);
        Assert.Contains(ChatScreen.ProfileMonitorsCopiedNotice(2, 0, 2, "work", overwrite: false), output);
        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal("Desk", work.MonitorInputNames!["key-a/0f"]);
        Assert.Equal("PC", work.MonitorInputNames["key-a/11"]);
        Assert.Equal(["key-a/12"], work.MonitorInputsHidden);
        Assert.Equal(["key-a/11"], work.MonitorPcInputs);
    }

    /// <summary>A pull with overwrite replaces all three; a source with none has nothing to copy.</summary>
    [Fact]
    public async Task ProfilePullMonitors_Overwrite_Replaces_AndNoneSaysSo()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { MonitorInputsHidden = ["key-b/1b"] });
        Profiles.Create(_dir, "empty", new AppSettingsData());
        _settings.Update(d => d.MonitorInputNames = new() { ["key-a/0f"] = "Laptop" });
        PushLine("/profile pull monitors work overwrite");
        PickYes();
        PushLine("/profile pull monitors empty");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Null(_settings.Current.MonitorInputNames);
        Assert.Equal(["key-b/1b"], _settings.Current.MonitorInputsHidden);
        Assert.Contains(ChatScreen.ProfileMonitorsNothingNotice("empty", pull: true), output);
    }

    /// <summary>
    /// The saved monitor setups go with the section (2026-11-30): merged by name, a same-named one kept and the profile setup copied only into a
    /// profile that has none; a profile with setups alone has something to copy.
    /// </summary>
    [Fact]
    public async Task ProfilePushMonitors_TheSetups_MergedByName_AndTheProfileSetupWhenTheTargetHasNone()
    {
        var mine = new NeonSidekick.Monitors.MonitorSetup("desk", null, [new("key-a", "LG", "0f")]);
        var theirs = new NeonSidekick.Monitors.MonitorSetup("desk", null, [new("key-a", "LG", "11")]);
        var couch = new NeonSidekick.Monitors.MonitorSetup("couch", new("duplicate"), []);
        Profiles.Create(_dir, "work", new AppSettingsData { MonitorSetups = [theirs] });
        _settings.Update(d => { d.MonitorSetups = [mine, couch]; d.MonitorProfileSetup = "couch"; });
        PushLine("/profile push monitors work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileMonitorsPrompt(0, "work", overwrite: false, setups: 2), output);
        Assert.Contains(ChatScreen.ProfileMonitorsCopiedNotice(0, 0, 1, "work", overwrite: false, setups: 1), output);
        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal(["desk", "couch"], work.MonitorSetups!.Select(s => s.Name));
        Assert.Equal("11", work.MonitorSetups![0].Inputs[0].Code);   // theirs kept without overwrite
        Assert.Equal("couch", work.MonitorProfileSetup);
    }

    // ── skills ───────────────────────────────────────────────────────────────

    private static string WriteSkill(string root, string folder, string name)
    {
        string directory = Path.Combine(root, folder);
        WriteFile(Path.Combine(directory, SkillCatalog.FileName), $"---\nname: {name}\ndescription: The {name} skill.\n---\nDo the {name} thing.\n");
        return directory;
    }

    private string SkillsHere => Path.Combine(_settings.ProfileDirectory, SkillRoots.DirectoryName);

    /// <summary>A push copies each skill, skipping a folder twin and a name twin, its markers with it.</summary>
    [Fact]
    public async Task ProfilePushSkills_Yes_Copies_SkippingTwins()
    {
        WorkProfile();
        string notes = WriteSkill(SkillsHere, "notes", "notes");
        File.WriteAllText(Path.Combine(notes, SkillLock.FileName), "");
        WriteSkill(SkillsHere, "todo", "todo");
        WriteSkill(SkillsHere, "plan", "planner");
        string theirs = SkillsMenu.ProfileSkillsRoot(_dir, "work");
        WriteSkill(theirs, "todo", "something-else");   // a folder twin
        WriteSkill(theirs, "planner-skill", "planner");   // a name twin
        PushLine("/profile push skills work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileSkillsPrompt(["notes"], "work", pull: false), output);
        Assert.Contains(ChatScreen.ProfileSkillsCopiedNotice(["notes"], ["plan", "todo"], "work", pull: false), output);
        Assert.True(File.Exists(Path.Combine(theirs, "notes", SkillLock.FileName)));
        Assert.True(File.Exists(Path.Combine(notes, SkillCatalog.FileName)));   // the original stays
        Assert.Empty(Directory.EnumerateDirectories(Path.GetDirectoryName(theirs)!, "skills.~*"));
    }

    /// <summary>
    /// A push of the commands copies the new file and skips one the target has in any case (2026-10-31, review P5-5), ending with the count
    /// (review P4-4); all skipped says so too.
    /// </summary>
    [Fact]
    public async Task ProfilePushCommands_CopiesTheNew_SkipsAnyCaseTwin_AndSaysSo()
    {
        WorkProfile();
        string ours = _settings.ProfileCustomCommandsDirectory;
        string theirs = Path.Combine(_dir, "profiles", "work", NeonSidekick.CustomCommands.CustomCommandRoots.DirectoryName);
        WriteFile(Path.Combine(ours, "review.md"), "Review it.");
        WriteFile(Path.Combine(ours, "sum.md"), "Sum it.");
        WriteFile(Path.Combine(theirs, "Sum.md"), "Theirs.");
        PushLine("/profile push commands work");
        PickYes();
        PushLine("/profile push commands work");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileCustomCommandsCopiedNotice(["/review"], ["/sum"], "work", pull: false), output);
        Assert.Equal("Theirs.", File.ReadAllText(Path.Combine(theirs, "Sum.md")));
        Assert.True(File.Exists(Path.Combine(theirs, "review.md")));
        Assert.Contains(ChatScreen.ProfileCustomCommandsNothingNewNotice(["/review", "/sum"], "work", pull: false), output);
    }

    /// <summary>
    /// A case twin's second file stays behind, with or without overwrite (the Mac pass of 2026-11-01: from a case-sensitive folder the push named
    /// /review twice and, with overwrite, review.md landed last on a case-blind target's Review.md, so /review there ran the skipped file). Only on
    /// a case-sensitive temp folder: elsewhere there is no second file to make.
    /// </summary>
    [Fact]
    public async Task ProfilePushCommands_ACaseTwin_StaysBehind_WithOrWithoutOverwrite()
    {
        WorkProfile();
        string ours = _settings.ProfileCustomCommandsDirectory;
        string theirs = Path.Combine(_dir, "profiles", "work", NeonSidekick.CustomCommands.CustomCommandRoots.DirectoryName);
        WriteFile(Path.Combine(ours, "Review.md"), "One.");
        if (File.Exists(Path.Combine(ours, "review.md")))
        {
            return;   // this folder ignores case (Windows, a default Mac disk): there is no second file to make
        }

        WriteFile(Path.Combine(ours, "review.md"), "Two.");
        WriteFile(Path.Combine(theirs, "Review.md"), "Theirs.");
        PushLine("/profile push commands work");
        PushLine("/profile push commands work overwrite");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileCustomCommandsNothingNewNotice(["/review"], "work", pull: false), output);   // once, not "/review, /review"
        Assert.Contains(ChatScreen.ProfileCustomCommandsPrompt([], ["/review"], "work", pull: false), output);
        Assert.Contains(ChatScreen.ProfileCustomCommandsCopiedNotice(["/review"], [], "work", pull: false), output);
        Assert.Equal("One.", File.ReadAllText(Path.Combine(theirs, "Review.md")));   // the file that runs here, never its twin
        Assert.Equal(["Review.md"], Directory.GetFiles(theirs).Select(Path.GetFileName));
    }

    /// <summary>A pull copies into this profile; a folder name with a bidi character is shown escaped.</summary>
    [Fact]
    public async Task ProfilePullSkills_Copies_AndAnOddNameIsEscaped()
    {
        WorkProfile();
        string odd = "evil‮exe";
        WriteSkill(SkillsMenu.ProfileSkillsRoot(_dir, "work"), odd, "odd");
        PushLine("/profile pull skills work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(NameScrub.Display(odd), output);
        Assert.DoesNotContain(odd, output);
        Assert.True(File.Exists(Path.Combine(SkillsHere, odd, SkillCatalog.FileName)));
    }

    /// <summary>
    /// A skill folder that is a link is skipped as a link, never "there already" (the Mac pass of 2026-10-25: a push named the linked folder
    /// among the target's own); alone, it is said so with nothing asked.
    /// </summary>
    [UnixFact]
    public async Task ProfilePushSkills_ALinkedFolder_IsSkippedAsALink()
    {
        WorkProfile();
        WriteSkill(SkillsHere, "notes", "notes");
        string outside = WriteSkill(Path.Combine(_dir, "outside"), "linked", "linked");
        Directory.CreateSymbolicLink(Path.Combine(SkillsHere, "linked"), outside);
        string theirs = SkillsMenu.ProfileSkillsRoot(_dir, "work");
        WriteSkill(theirs, "todo", "todo");
        WriteSkill(SkillsHere, "todo", "todo");
        PushLine("/profile push skills work");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileSkillsCopiedNotice(["notes"], ["todo"], "work", pull: false, ["linked"]), output);
        Assert.Contains("1 skipped, there already: todo; 1 skipped as a link: linked", output);
        Assert.False(Directory.Exists(Path.Combine(theirs, "linked")));
        Assert.Equal($"({NoticeGlyphs.Skill}nothing to copy: 1 skill folder is a link, never followed: linked)",
            ChatScreen.ProfileSkillsNothingNewNotice([], "work", pull: false, ["linked"]));
    }

    /// <summary>None of its own: said, nothing asked; everything there already: said too.</summary>
    [Fact]
    public async Task ProfilePushSkills_NothingToCopy_SaysSo()
    {
        WorkProfile();
        WriteSkill(SkillsMenu.ProfileSkillsRoot(_dir, "work"), "notes", "notes");
        PushLine("/profile push skills work");
        PushLine("/profile pull skills work");   // into this profile, which has none: copied
        PickYes();
        PushLine("/profile pull skills work");   // now every one is here already
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ProfileSkillsNothingNotice("work", pull: false), output);
        Assert.Contains(ChatScreen.ProfileSkillsNothingNewNotice(["notes"], "work", pull: true), output);
    }

    /// <summary>A persona copied to another profile, or kept through a rename, goes by the new name (2026-12-19): the built-in first line alone.</summary>
    [Fact]
    public async Task Persona_PushedPulledAndRenamed_GoesByItsProfilesName()
    {
        _settings.Update(d => d.TtsOutput = false);
        Profiles.Create(_dir, "work", PreFlipDefaults.Data());
        MyPromptFile(PersonaFile.FileName, Assistant.DefaultPersona);
        string Persona(string profile) => File.ReadAllText(Path.Combine(ProfileDir(profile), PersonaFile.FileName));
        string pushed = "";
        string renamed = "";
        StepsWhenIdle(
            Line("/profile push persona work"),
            _ => PickYes(),
            input => { pushed = Persona("work"); PushLine(input, "/profile rename work office"); },
            input => { renamed = Persona("office"); PushLine(input, "/profile pull persona office overwrite"); },
            _ => PickYes(),
            Line("/exit"));

        await RunAsync();

        Assert.Equal(Assistant.DefaultPersonaFor("work"), pushed);
        Assert.Equal(Assistant.DefaultPersonaFor("office"), renamed);
        Assert.Equal(Assistant.DefaultPersona, File.ReadAllText(Path.Combine(_settings.ProfileDirectory, PersonaFile.FileName)));
    }

    /// <summary>A bare /settings over the page a bar's double-click opened is that pane again, so it closes (2026-12-19); a bar's line over plain settings still lands on its page.</summary>
    [Theory]
    [InlineData("", "bar:perf", true)]
    [InlineData("bar:perf", "", false)]
    [InlineData("bar:home", "bar:perf", false)]
    [InlineData("", "row:idle-unload", true)]   // 💤's double-click (2026-12-31)
    [InlineData("row:idle-unload", "row:idle-unload", true)]
    [InlineData("row:idle-unload", "", false)]
    [InlineData("", "row", false)]   // a search
    [InlineData("", "", true)]
    public void SameLine_ABareSettingsIsTheBarsPage(string next, string current, bool same) =>
        Assert.Equal(same, ChatScreen.SameLine(SlashCommand.Settings, next, SlashCommand.Settings, current));
}
