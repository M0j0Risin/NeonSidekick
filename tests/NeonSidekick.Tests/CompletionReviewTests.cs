using System.Text.Json;
using NeonSidekick.ActiveDirectory;
using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.CustomCommands;
using NeonSidekick.Docker;
using NeonSidekick.EventLog;
using NeonSidekick.Files;
using NeonSidekick.HomeAssistant;
using NeonSidekick.HuggingFace;
using NeonSidekick.Network;
using NeonSidekick.Services;
using NeonSidekick.Tasks;
using NeonSidekick.Timers;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The completion review of 2026-12-23 (the user's ask: lists with problems, missing items or a recursive structure, then "fix all of
/// them"): a pick ending in a key takes no blank, a free-order list offers each option once, an inner command lists its own words, and the
/// rest of the findings, each with the line the review quoted.
/// </summary>
public sealed class CompletionReviewTests
{
    private static readonly MentionResult NoPaths = new(FileOutcome.Ok, [], false);

    private static ChatScreen.ArgumentSources Sources() => new(() => [], "default", [], _ => [], _ => NoPaths, _ => NoPaths);

    private static IEnumerable<string> Texts(IEnumerable<CompletionItem> items) => items.Select(i => i.Text);

    // ── the pick (#9) ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("monitor:", true, false)]
    [InlineData("to=", true, false)]
    [InlineData("folder:\\", true, false)]
    [InlineData("state:running", true, true)]
    [InlineData("C:\\", false, true)]   // a path is the caller's: /cwd's drive list
    [InlineData("landscape", true, true)]
    public void TakesSpace_NotAfterAKey(string pick, bool wordList, bool expected) =>
        Assert.Equal(expected, MentionCompleter.TakesSpace(pick, wordList));

    [Fact]
    public void Matches_AKeyTypedWhole_StaysOpenOnItsValues()
    {
        CompletionItem[] items = [new("monitor:", ""), new("monitor:1", ""), new("monitor:2", ""), new("off", "")];
        Assert.Equal(["monitor:1", "monitor:2"], Texts(MentionCompleter.Matches(items, "monitor:")));
        Assert.Empty(MentionCompleter.Matches(items, "off"));   // any other word typed whole closes, as before
    }

    // ── the shared helpers ──────────────────────────────────────────────────

    [Fact]
    public void Words_KeepAQuotedStretchWhole()
    {
        Assert.Equal(["computer:My Server", "state:running"], CompletionWord.Words("computer:\"My Server\"  state:running"));
        Assert.Equal(8, CompletionWord.WordStart("a \"b c\" "));
        Assert.Equal(2, CompletionWord.WordStart("a \"b c"));   // inside an open quote: the word runs on
        Assert.Equal(["a", "b c"], CompletionWord.Before("a \"b c\" d"));
    }

    [Fact]
    public void Unused_DropsAWordGiven_AndAKeyWhateverItsValue()
    {
        string[] options = ["computer:", "folder:\\", "state:", "microsoft"];
        Assert.Equal(["computer:"], CompletionWord.Unused(options, ["state:running", "folder:\\Microsoft", "MICROSOFT"]));
        Assert.True(CompletionWord.Given("nested", ["Nested"]));
        Assert.False(CompletionWord.Given("nested", ["nestedx"]));
    }

    [Fact]
    public void Narrow_QuoteBlind_ClosesOnAWordButNotOnAKey()
    {
        CompletionItem[] pool = [new("computer:\"My Server\"", ""), new("computer:db1", "")];
        Assert.Equal(["x computer:\"My Server\""], Texts(CompletionWord.Narrow("x ", "computer:My", pool)));
        Assert.Empty(CompletionWord.Narrow("x ", "computer:db1", pool));
        Assert.Equal(["x state:all"], Texts(CompletionWord.Narrow("x ", "state:", [new("state:", ""), new("state:all", "")])));
    }

    // ── each option once (the free-order lists) ─────────────────────────────

    [Fact]
    public void Services_EachOnce_AndAComputerWithABlank_Quoted()
    {
        Assert.Empty(ServiceCommand.Complete("state:running computer:x ", ["x"]));
        Assert.Equal(["computer:\"My Server\""], Texts(ServiceCommand.Complete("computer:", ["My Server"])));   // #10
        Assert.Equal(["state:running computer:"], Texts(ServiceCommand.Complete("state:running c", [])));
    }

    [Fact]
    public void Tasks_EachOnce()
    {
        Assert.Equal(["folder:\\Microsoft computer:", "folder:\\Microsoft state:", "folder:\\Microsoft microsoft"], Texts(TaskCommand.Complete("folder:\\Microsoft ", [])));
        Assert.Equal(["computer:\"Build Box\""], Texts(TaskCommand.Complete("computer:B", ["Build Box"])));
    }

    [Fact]
    public void EventLog_KeysOnce_TheRemainingLevels_OneSetup_AndAQuotedFile()
    {
        var texts = Texts(EventLogCommand.Complete("System level:error ", [], [])).ToList();
        Assert.DoesNotContain("System level:error level:", texts);   // #6: a second level: is the "given twice" error
        Assert.Contains("System level:error field:", texts);         // field: may come again
        Assert.Equal(["level:error,critical", "level:error,warning", "level:error,information", "level:error,verbose"], Texts(EventLogCommand.Complete("level:error,", [], [])));   // #27
        Assert.Single(EventLogCommand.Complete("set", [], []), i => string.Equals(i.Text, "Setup", StringComparison.OrdinalIgnoreCase));   // #16
        Assert.Equal(["\"My Log.evtx\""], Texts(EventLogCommand.Complete("\"My L", [], ["My Log.evtx"])));   // #16: the blank inside the quote
    }

    [Fact]
    public void Ad_EachOnce_FindKindsOwnOptions_MatchAfterAName_DomainAfterAVerb()
    {
        Assert.DoesNotContain("group nested Admins nested", Texts(DirectoryCommand.Complete("group nested Admins ", [])));   // #5
        Assert.Equal(["find locked ou:", "find locked to:", "find locked domain:"], Texts(DirectoryCommand.Complete("find locked ", [])));   // #17
        Assert.Equal(["smith match:", "smith domain:"], Texts(DirectoryCommand.Complete("smith ", [])));   // #26
        Assert.Equal(["user bob domain:"], Texts(DirectoryCommand.Complete("user bob ", [])));
        Assert.Empty(DirectoryCommand.Complete("user bob domain:corp ", []));
        Assert.Equal(["domain:corp user", "domain:corp group"], Texts(DirectoryCommand.Complete("domain:corp ", ["corp"])).Take(2));   // the verbs, no domain: again
    }

    [Fact]
    public void Audit_ReviewersAsOneGroup_FocusOnce_ClosesInTheBrief_BranchesAfterBranch()
    {
        var after = Texts(AuditCommand.Complete("model ", null, _ => [])).ToList();
        Assert.DoesNotContain("model advisor", after);   // #2: a second reviewer is refused
        Assert.DoesNotContain("model security security", Texts(AuditCommand.Complete("model security ", null, _ => [])));
        Assert.Empty(AuditCommand.Complete("check the login ", null, _ => [], existing: _ => null));   // #14
        Assert.Empty(AuditCommand.Complete("diff -- check ", null, _ => []));
        Assert.Equal("branch main", AuditCommand.Complete("branch ", null, _ => [], branches: () => [new("main", "tip")]).First().Text);   // #29
        Assert.DoesNotContain("diff branch", Texts(AuditCommand.Complete("diff ", null, _ => [])));
    }

    /// <summary>The focus words still offered after <paramref name="head"/>, without the head.</summary>
    private static List<string> FocusAfter(string head) =>
        [.. Texts(AuditCommand.Complete(head, null, _ => ["src/"])).Select(t => t[head.Length..]).Where(t => t == AuditFocus.AllWord || AuditFocus.Parse(t) is not null)];

    /// <summary>Later on 2026-12-23 (the user's calls): <c>all</c> covers the five, and would cancel one just named, so each hides the other.</summary>
    [Fact]
    public void Audit_AllAndTheFocusWords_HideEachOther()
    {
        string[] every = [.. AuditFocus.Dimensions, AuditFocus.AllWord];
        Assert.Equal(every, FocusAfter(""));
        Assert.Empty(FocusAfter("all "));
        Assert.Empty(FocusAfter("ALL "));
        Assert.Equal(["correctness", "performance", "maintainability", "tests"], FocusAfter("security "));
        Assert.Equal(["correctness", "performance", "maintainability"], FocusAfter("Security model tests "));
        Assert.Empty(FocusAfter("security correctness performance maintainability tests "));
        Assert.Equal(every, FocusAfter("commit all "));   // the revision, not the focus
        Assert.Equal(every, FocusAfter("model advisor "));   // a refused line has no focus: Enter says why

        var after = Texts(AuditCommand.Complete("all ", null, _ => ["src/"])).ToList();
        Assert.Contains("all model", after);
        Assert.Contains("all diff", after);
        Assert.Contains("all src/", after);
    }

    [Fact]
    public void YouTube_Docker_Commands_Hf_EachOnce()
    {
        Assert.DoesNotContain("search --live --live", Texts(YouTube.YouTubeCommand.Complete("search --live --")));   // #3
        DockerContainer[] last = [new("1", "web", "nginx", "sha256:1", "running", "Up", 0, [], new Dictionary<string, string>(), [], [])];
        Assert.Equal(["logs --pane web"], Texts(DockerCommand.Complete(last, "logs --pane ")));   // #4
        Assert.Equal(["logs web --pane"], Texts(DockerCommand.Complete(last, "logs web ")));
        Assert.Empty(CustomCommandsCommand.Complete("new --global "));   // #8
        Assert.Empty(ChatScreen.ArgumentItems("/skills", "new --global ", Sources()));
        Assert.DoesNotContain(HfComplete.For("vision vi", [])?.Matches ?? [], m => m.Word == "vision");   // #39
    }

    // ── the inner commands (#1, #20, #21, #24) ──────────────────────────────

    private static ChatScreen.ArgumentSources WithCommands() => Sources() with
    {
        Commands = () => [new("/timer", ""), new("/loop", ""), new("/read", ""), new("/comfy", ""), new("/midi", ""), new("/review", "a custom command")],
    };

    [Fact]
    public void TimerPrompt_NoTimer_LoopOnlyToEndOrKill_AndTheCommandsOwnWords()
    {
        var listed = Texts(ChatScreen.ArgumentItems("/timer", "1m -- /", WithCommands())).ToList();
        Assert.DoesNotContain("1m -- /timer", listed);
        Assert.Contains("1m -- /read", listed);
        Assert.Contains("1m -- /review", listed);
        Assert.Equal(["1m -- /loop end", "1m -- /loop kill"], Texts(ChatScreen.ArgumentItems("/timer", "1m -- /loop ", WithCommands())));
        Assert.Empty(ChatScreen.ArgumentItems("/timer", "1m -- /timer ", WithCommands()));
        Assert.Contains("1m -- /loop", listed);   // on its way to those two
        Assert.True(ChatScreen.TimerPromptAllows("/loop kill"));
        Assert.False(ChatScreen.TimerPromptAllows("/loop"));   // alone it only asks how to use it (2026-12-25, the review's #21)
        Assert.False(ChatScreen.TimerPromptAllows("/loop 3 hi"));
        Assert.False(ChatScreen.TimerPromptAllows("/timer 5m tea"));
    }

    [Fact]
    public void Loop_ListsWhatItRuns_ThenTheirOwnWords_AndPaths()
    {
        Assert.Equal(["3 /read", "3 /comfy"], Texts(ChatScreen.ArgumentItems("/loop", "3 /", WithCommands())));
        var comfy = Texts(ChatScreen.ArgumentItems("/loop", "infinite 5s /comfy ", WithCommands())).ToList();
        Assert.Contains("infinite 5s /comfy imagine", comfy);
        Assert.DoesNotContain(comfy, t => t.StartsWith("infinite 5s /comfy edit", StringComparison.Ordinal));
        var files = Sources() with { Commands = WithCommands().Commands };
        files = files with { TextFiles = q => new MentionResult(FileOutcome.Ok, new[] { "notes.txt" }.Where(p => p.StartsWith(q, StringComparison.Ordinal)).ToList(), false) };
        Assert.Equal(["3 /read notes.txt"], ChatScreen.ArgumentPaths("/loop", "3 /read n", files)!.Paths);
    }

    [Fact]
    public void MidiLearn_TheCommandsOwnWords_NeverItself()
    {
        Assert.DoesNotContain("learn /midi", Texts(ChatScreen.ArgumentItems("/midi", "learn /", WithCommands())));
        Assert.Contains("learn /timer stop", Texts(ChatScreen.ArgumentItems("/midi", "learn /timer ", WithCommands())));
        Assert.Empty(ChatScreen.ArgumentItems("/midi", "learn /midi ", WithCommands()));
    }

    // ── the rest ────────────────────────────────────────────────────────────

    /// <summary>A domain with a blank is offered quoted (2026-12-24, the review's #30), at the line's start and after <c>domain:</c>, and parses back whole.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("dom")]
    [InlineData("domain:")]
    [InlineData("domain:my")]
    public void Directory_ADomainWithABlank_IsQuoted(string typed)
    {
        string offered = Assert.Single(Texts(ActiveDirectory.DirectoryCommand.Complete(typed, ["My Lab"])), t => t.StartsWith("domain:", StringComparison.Ordinal));
        Assert.Equal("domain:\"My Lab\"", offered);
        Assert.Equal(["domain:My Lab", "domain"], CompletionWord.Words(offered + " domain"));
    }

    /// <summary>A branch the parser would read as another word is not offered as branch's base (2026-12-24, the review's #35).</summary>
    [Fact]
    public void Audit_OffersOnlyBranchesTheParserTakesAsABase()
    {
        List<CompletionItem> branches = [new("main", "tip"), new("security", "tip"), new("12", "tip"), new("all", "tip"), new("src", "tip"), new("feature/x", "tip")];
        var offered = Texts(AuditCommand.Complete("branch ", null, _ => [], branches: () => branches, existing: w => w == "src" ? "src" : null)).ToList();

        Assert.Contains("branch main", offered);
        Assert.Contains("branch feature/x", offered);
        Assert.DoesNotContain("branch 12", offered);
        Assert.DoesNotContain("branch src", offered);
        Assert.Single(offered, "branch security");   // the focus word's own, not the branch's
        Assert.Single(offered, "branch all");
    }

    [Fact]
    public void Help_OffersTheCustomCommands()   // #22
    {
        Assert.Equal(["review"], Texts(ChatScreen.ArgumentItems("/help", "rev", WithCommands())));
    }

    [Fact]
    public void CustomArgumentHint_TheWordAndItsHint_ForACustomCommandOnly()   // #23
    {
        var scan = new CustomCommandScan([new CustomCommand("review", CustomCommandScope.Profile, "x.md", "Review a file", "<subject> [\"style\"]", [], null, "Review $ARGUMENTS")], [], []);
        Assert.Equal("/review <subject> [\"style\"]", ChatScreen.CustomArgumentHint("/review lib", scan));
        Assert.Null(ChatScreen.CustomArgumentHint("/review", scan));   // the word still being typed
        Assert.Null(ChatScreen.CustomArgumentHint("/read x", scan));
    }

    [Fact]
    public void HomeAssistant_IdsForNamesThatSplitOrClash_AllAndEverything_AndTheNextTarget()
    {
        var empty = JsonDocument.Parse("{}").RootElement;
        var snapshot = new HaSnapshot(
            [
                new HaEntity("light.salt_and_pepper", "Salt and Pepper", "on", null, empty, null),
                new HaEntity("light.lamp_1", "Lamp", "on", null, empty, null),
                new HaEntity("light.lamp_2", "Lamp", "off", null, empty, null),
                new HaEntity("light.kitchen", "Kitchen", "on", null, empty, null),
            ],
            [new HaArea("living_and_dining", "Living and Dining", []), new HaArea("kitchen", "Kitchen", []), new HaArea("den", "Den", [])],
            DateTimeOffset.UnixEpoch);
        var texts = Texts(HaCommand.Complete(snapshot, "on ")).ToList();
        Assert.Contains("on light.salt_and_pepper", texts);   // #11: the name would split
        Assert.Contains("on light.lamp_1", texts);            // and a shared one
        Assert.Contains("on light.lamp_2", texts);
        Assert.Contains("on living_and_dining", texts);       // a room so named, by its area id
        Assert.DoesNotContain("on Kitchen", texts.Where(t => t == "on Kitchen").Skip(1));   // the entity, the room left out
        Assert.Contains("on all", texts);                     // #25
        Assert.Contains("on everything", texts);
        var next = Texts(HaCommand.Complete(snapshot, "off Kitchen and ")).ToList();   // #40
        Assert.Contains("off Kitchen and Den", next);
        Assert.DoesNotContain("off Kitchen and Kitchen", next);
        Assert.DoesNotContain("off Kitchen and all", next);
        // A second blank with no target named (the review series' #1) threw on the line's own key; the blanks stay in the pick, all still first.
        Assert.Equal("on  all", Texts(HaCommand.Complete(snapshot, "on  ")).First());
        Assert.Contains("off   Den", Texts(HaCommand.Complete(snapshot, "off   ")));
        Assert.Equal(["on  Kitchen"], Texts(HaCommand.Complete(snapshot, "on  k")));
    }

    [Fact]
    public void HomeBar_OffersTheEqualsStep()   // #31
    {
        CompletionItem[] named = [new("Kitchen", "💡 light.kitchen")];
        Assert.Equal(["name Kitchen ="], Texts(HomeBarItems.Complete("name Kitchen ", named, named)));
        Assert.Empty(HomeBarItems.Complete("name Kitchen =", named, named));   // default still waits for a letter
        // A longer name goes on completing past a shorter one it starts with (the review series' #4), the step first.
        CompletionItem[] both = [.. named, new("Kitchen Lights", "💡 light.kitchen_lights")];
        Assert.Equal(["name Kitchen =", "name Kitchen Lights"], Texts(HomeBarItems.Complete("name Kitchen ", both, both)));
        Assert.Equal(["name Kitchen Lights"], Texts(HomeBarItems.Complete("name Kitchen L", both, both)));
        Assert.Equal(["emoji Kitchen Lights"], Texts(HomeBarItems.Complete("emoji Kitchen L", both, both)));
    }

    [Fact]
    public void Net_Ports_AndTheUsualTlsPorts()   // #33
    {
        Assert.Equal(["port", "ports"], Texts(NetworkCommand.Complete("po")));
        Assert.Contains("tls example.com 443", Texts(NetworkCommand.Complete("tls example.com ")));
    }

    [Fact]
    public void Server_TheSavedAndOfferedAddresses()   // #33
    {
        var data = new Settings.AppSettingsData { LlmServers = [new Settings.SelfHostedServer("http://box:8080/v1", "Box")] };
        Assert.Contains(new CompletionItem("http://box:8080/v1", "Box"), ChatScreen.ServerUrlItems(data));
    }

    [Fact]
    public void VaultInit_WithWordsAfterIt_IsAFoldersLine()   // #19
    {
        var sources = Sources() with { VaultFolders = q => new[] { "init ideas/" }.Where(f => f.StartsWith(q, StringComparison.OrdinalIgnoreCase)).ToList() };
        Assert.Equal(["init ideas/"], Texts(ChatScreen.ArgumentItems("/vault", "init i", sources)));
    }

    [Fact]
    public void ReadFolders_AnyDrivesFolders()   // #28
    {
        var sources = Sources() with { MachineFolders = q => new MentionResult(FileOutcome.Ok, [q + "Tools\\"], false) };
        Assert.Equal(["isolation folders C:\\Tools\\"], ChatScreen.ArgumentPaths("/shell", "isolation folders C:\\", sources)!.Paths);
        Assert.True(ChatScreen.TakesPathArgument("/shell isolation folders C:\\"));
    }

    [Fact]
    public void Favorites_AddListsPictures_CopyListsFolders()   // #30
    {
        var sources = Sources() with
        {
            ImageFiles = q => new MentionResult(FileOutcome.Ok, new[] { "cat.png", "notes.pdf" }.Where(p => p.StartsWith(q, StringComparison.Ordinal)).ToList(), false),
            Favorites = text => Favorites.FavoritesCommand.Complete(text, () => ["cats"]),
        };
        Assert.Equal(["add cats", "add cat.png"], ChatScreen.ArgumentPaths("/favorites", "add cat", sources)!.Paths);
        Assert.Equal(["copy cats docs/"], Texts(Favorites.FavoritesCommand.Complete("copy cats d", () => ["cats"], folders: _ => ["docs/"])));
    }

    /// <summary>A folder with a blank in its name leaves its quote open, and the list goes on inside it (2026-12-25, the review's #23).</summary>
    [Fact]
    public void Favorites_Add_GoesOnInsideAQuotedFolder()
    {
        var sources = Sources() with
        {
            ImageFiles = q => new MentionResult(FileOutcome.Ok, (q.Contains('/', StringComparison.Ordinal) ? new[] { "My Pics/cat 1.png", "My Pics/dog.png" } : ["My Pics/", "Mona.png"])
                .Where(p => p.StartsWith(q, StringComparison.Ordinal)).ToList(), false),
            Favorites = text => Favorites.FavoritesCommand.Complete(text, () => ["Mine"]),
        };
        List<string>? Paths(string typed) => ChatScreen.ArgumentPaths("/favorites", typed, sources)?.Paths.ToList();

        Assert.Equal(["add Mine", "add \"My Pics/", "add Mona.png"], Paths("add M"));
        Assert.Equal(["add \"My Pics/cat 1.png\"", "add \"My Pics/dog.png\""], Paths("add \"My Pics/"));
        Assert.Equal(["add \"My Pics/cat 1.png\""], Paths("add \"My Pics/cat "));   // a blank inside the quote ends nothing
        Assert.Equal(["add \"My Pics/", "add \"Mona.png\""], Paths("add \"M"));
        Assert.Empty(Paths("add \"My Pics/zebra")!);
        Assert.Null(Paths("add \"My Pics/cat 1.png\""));      // closed: the categories, in the word list
        Assert.Null(Paths("add \"My Pics/cat 1.png\" M"));
        Assert.Null(Paths("add Mona.png M"));
    }
}
