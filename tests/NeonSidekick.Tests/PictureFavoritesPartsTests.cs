using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Computers;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The picture favorites' parts outside the store (2026-11-29, the picture favorites plan): the command's forms, the <c>~</c> route, the
/// suggestions' answer, the size check, the copy, the pin's request, the session's pinned name, the tools' list and their classes.
/// </summary>
public sealed class PictureFavoritesPartsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-favparts-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile;
    private readonly string _pictures;
    private readonly IDisposable _cache = ConfigCache.Scope();

    public PictureFavoritesPartsTests()
    {
        _profile = Path.Combine(_dir, "profiles", "default");
        _pictures = Path.Combine(_dir, "pictures");
        Directory.CreateDirectory(_profile);
        Directory.CreateDirectory(_pictures);
    }

    public void Dispose()
    {
        _cache.Dispose();
        Junction.DeleteTree(_dir);
    }

    private string Picture(string name, byte last = 1, string? folder = null)
    {
        string path = Path.Combine(folder ?? _pictures, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, last]);
        return path;
    }

    // ── The command ──

    [Theory]
    [InlineData("", FavoritesVerb.Pane, null)]
    [InlineData("list", FavoritesVerb.List, null)]
    [InlineData("list all", FavoritesVerb.List, null)]
    [InlineData("list my pets", FavoritesVerb.List, "my pets")]
    [InlineData("attach \"my pets\"", FavoritesVerb.Attach, "my pets")]
    [InlineData("view pets", FavoritesVerb.View, "pets")]
    [InlineData("thumbs", FavoritesVerb.Thumbs, null)]
    [InlineData("show pets", FavoritesVerb.Show, "pets")]
    [InlineData("collage pets", FavoritesVerb.Collage, "pets")]
    [InlineData("pin pets", FavoritesVerb.Pin, "pets")]
    [InlineData("unpin", FavoritesVerb.Unpin, null)]
    [InlineData("splash", FavoritesVerb.Splash, null)]
    [InlineData("random pets", FavoritesVerb.Random, "pets")]
    [InlineData("categories", FavoritesVerb.Categories, null)]
    [InlineData("clear all", FavoritesVerb.Clear, null)]   // 2026-11-29
    [InlineData("clear pets", FavoritesVerb.Clear, "pets")]
    [InlineData("clear \"my pets\"", FavoritesVerb.Clear, "my pets")]
    public void Parse_ReadsEveryOneArgumentForm(string args, FavoritesVerb verb, string? category)
    {
        var line = FavoritesCommand.Parse(args);

        Assert.Null(line.Error);
        Assert.Equal(verb, line.Verb);
        Assert.Equal(category, line.Category);
    }

    [Fact]
    public void Parse_TellsAPathFromACategory_InAddAndCopy()
    {
        Assert.Equal(("cat.png", (string?)null, false), Of(FavoritesCommand.Parse("add cat.png")));
        Assert.Equal(((string?)null, "pets", false), Of(FavoritesCommand.Parse("add pets")));
        Assert.Equal(((string?)null, "pets", true), Of(FavoritesCommand.Parse("add last pets")));
        Assert.Equal(("my cat.png", "my pets", false), Of(FavoritesCommand.Parse("add \"my cat.png\" \"my pets\"")));

        var folder = FavoritesCommand.Parse("copy art/refs");
        Assert.Equal(("art/refs", (string?)null), (folder.Folder, folder.Category));
        var both = FavoritesCommand.Parse("copy pets art");
        Assert.Equal(("art", "pets"), (both.Folder, both.Category));

        static (string?, string?, bool) Of(FavoritesCommandLine line) => (line.Path, line.Category, line.Last);
    }

    [Fact]
    public void Parse_RefusesAPinWithNoCategory_AnAlbumWithNoKind_AndAnUnknownWord()
    {
        Assert.Equal(FavoritesText.PinNeedsCategory, FavoritesCommand.Parse("pin").Error);
        Assert.Equal(FavoritesText.ClearNeedsTarget, FavoritesCommand.Parse("clear").Error);   // 2026-11-29: everything takes the word all
        Assert.Equal("Usage: /favorites clear <category> (or /favorites clear all)", FavoritesText.ClearNeedsTarget);
        Assert.Equal(FavoritesText.AlbumUsage, FavoritesCommand.Parse("album pets").Error);
        Assert.Equal(FavoritesText.Usage, FavoritesCommand.Parse("frobnicate").Error);
        Assert.Equal(FavoritesAlbum.Docx, FavoritesCommand.Parse("album docx pets").Album);
    }

    [Fact]
    public void Pick_FollowsTheGivenRandom_AndIsNullForNone()
    {
        var store = new PictureFavorites(_profile);
        store.Add(Picture("a.png"), null, out _);
        store.Add(Picture("b.png"), null, out _);
        var set = store.Snapshot().Items;

        Assert.Null(FavoritesCommand.Pick([], new Random(1)));
        Assert.Equal(FavoritesCommand.Pick(set, new Random(7))!.Id, FavoritesCommand.Pick(set, new Random(7))!.Id);
    }

    [Fact]
    public void Headless_PrintsTheList_AndRefusesTheScreensForms()
    {
        var store = new PictureFavorites(_profile);
        store.Add(Picture("a.png"), null, out _);

        Assert.Contains(FavoritesCommand.Headless(store.Snapshot(), "list"), l => l.Contains("a.png", StringComparison.Ordinal));
        Assert.Equal(["Error: " + FavoritesText.NeedsScreen], FavoritesCommand.Headless(store.Snapshot(), "attach"));
    }

    // ── Clear (2026-11-29) ──

    [Fact]
    public void ClearCategory_UnmarksItsOnlyPictures_UntagsTheRest_AndKeepsTheCategoryAndItsNote()
    {
        var store = new PictureFavorites(_profile);
        store.AddCategory("pets");
        store.AddCategory("best");
        store.SetCategoryNote("pets", "the cats");
        string a = Picture("a.png", 1), b = Picture("b.png", 2), c = Picture("c.png", 3);
        store.Add(a, "pets", out _);
        store.Add(b, "pets", out _);
        store.SetCategory(b, "best", on: true);
        store.Add(c, null, out _);
        Assert.Equal((1, 1), PictureFavorites.ClearCounts(store.Snapshot(), "PETS"));
        Assert.Null(PictureFavorites.ClearCounts(store.Snapshot(), "dogs"));
        int changes = 0;
        void Count(string path)
        {
            if (path == store.FilePath)
            {
                changes++;
            }
        }

        PictureFavorites.Changed += Count;
        FavoriteOutcome outcome;
        int unmarked, kept;
        try
        {
            outcome = store.ClearCategory("pets", out unmarked, out kept);
        }
        finally
        {
            PictureFavorites.Changed -= Count;
        }

        Assert.Equal(FavoriteOutcome.Done, outcome);
        Assert.Equal((1, 1, 1), (unmarked, kept, changes));   // one write
        var snapshot = store.Snapshot();
        Assert.False(snapshot.IsFavorite(a));
        Assert.Equal(["best"], snapshot.CategoriesOf(b));
        Assert.True(snapshot.IsFavorite(c));
        Assert.Equal("the cats", snapshot.Category("pets")!.Note);
        Assert.Empty(snapshot.Set("pets")!);
        Assert.True(File.Exists(a));
        Assert.Equal(FavoriteOutcome.Unchanged, store.ClearCategory("pets", out _, out _));
        Assert.Equal(FavoriteOutcome.CategoryNotFound, store.ClearCategory("dogs", out _, out _));
    }

    [Fact]
    public void ClearAll_UnmarksEveryFavorite_AndKeepsTheCategories()
    {
        var store = new PictureFavorites(_profile);
        store.AddCategory("pets");
        store.Add(Picture("a.png", 1), "pets", out _);
        store.Add(Picture("b.png", 2), null, out _);
        Assert.Equal((2, 0), PictureFavorites.ClearCounts(store.Snapshot(), null));

        Assert.Equal(FavoriteOutcome.Done, store.ClearAll(out int unmarked));

        Assert.Equal(2, unmarked);
        Assert.Equal(0, store.Snapshot().Count);
        Assert.Equal(["pets"], store.Snapshot().Categories.Select(k => k.Name));
        Assert.Equal(FavoriteOutcome.Unchanged, store.ClearAll(out int none));
        Assert.Equal(0, none);
    }

    [Fact]
    public void ClearTexts_NameTheCounts()
    {
        Assert.Equal("Clear pets's 3 pictures? 2 stop being favorites; 1 stay in their other categories. The files stay.", FavoritesText.ClearQuestion("pets", 2, 1));
        Assert.Equal("Unmark all 1 favorite? The categories stay, empty. The files stay.", FavoritesText.ClearQuestion(null, 1, 0));
        Assert.Equal("(pets cleared: 2 unmarked, 1 kept in other categories)", FavoritesText.Cleared("pets", 2, 1));
        Assert.Equal("(47 favorites unmarked)", FavoritesText.Cleared(null, 47, 0));
    }

    /// <summary>
    /// The pane's strip (2026-11-29): a button's letter is findable on its title, the seven that start with theirs after the glyph and the five
    /// that don't ending with it; the clear button has no letter and is Shift+Del. The hints name Shift+Del.
    /// </summary>
    [Fact]
    public void ThePanesButtons_ShowTheirLetters_AndClearIsShiftDel()
    {
        foreach (var button in FavoritesMenu.Buttons.Where(b => b.Key is not null))
        {
            string word = button.Title[(button.Title.IndexOf(' ', StringComparison.Ordinal) + 1)..];
            Assert.True(word.StartsWith(button.Key!.Value) || word.EndsWith(" " + button.Key.Value, StringComparison.Ordinal), button.Title);
        }

        var clear = FavoritesMenu.Buttons[^1];
        Assert.Equal((FavoritesText.ClearButton, (char?)null, (ConsoleKey?)ConsoleKey.Delete, ConsoleModifiers.Shift), (clear.Title, clear.Key, clear.NamedKey, clear.NamedModifiers));
        Assert.Contains("Shift+Del = clear", FavoritesText.PaneKeys);
        Assert.Contains("Shift+Del = clear", FavoritesText.CategoryKeys);
        Assert.Equal(FavoritesText.ClearPicturesRow, FavoritesMenu.CategoryActionLabels[4]);
        Assert.Equal(FavoritesText.DeleteCategoryRow, FavoritesMenu.CategoryActionLabels[^1]);
    }

    // ── The Web UI's verdicts and the mid-reply classes ──

    [Theory]
    [InlineData("", "sheet")]
    [InlineData("attach pets", "sheet")]
    [InlineData("random", "sheet")]
    [InlineData("list", "list")]
    [InlineData("view pets", "pane")]
    [InlineData("clear pets", "run")]   // 2026-11-29: its yes/no asked on the page
    public void WebCommands_ClassTheForms(string args, string expected)
    {
        var verdict = WebCommands.Check(("/favorites " + args).Trim(), new WebCommandSettings(Commands: true, FileTools: true, ObsidianTools: false));

        switch (expected)
        {
            case "sheet":
                Assert.Same(WebCommandVerdict.FavoritesSheet, verdict);
                break;
            case "list":
                Assert.Same(WebCommandVerdict.List, verdict);
                break;
            case "run":
                Assert.Equal(WebCommandKind.Run, verdict.Kind);
                break;
            default:
                Assert.Equal(WebCommandKind.Refused, verdict.Kind);   // a PC pane: the page names the form that works
                break;
        }
    }

    [Theory]
    [InlineData("", MidTurnClass.Pane)]
    [InlineData("list", MidTurnClass.Pane)]
    [InlineData("view pets", MidTurnClass.Quick)]
    [InlineData("show", MidTurnClass.Quick)]
    [InlineData("attach pets", MidTurnClass.Deferred)]
    [InlineData("pin pets", MidTurnClass.Deferred)]
    [InlineData("clear pets", MidTurnClass.Pane)]   // 2026-11-29: its question over the reply
    [InlineData("clear", MidTurnClass.Deferred)]    // the usage error waits, as a bare pin's
    public void UnderAReply_TheFormsAreClassed(string args, MidTurnClass expected) =>
        Assert.Equal(expected, ChatScreen.MidTurnPolicy(SlashCommand.Favorites, args));

    // ── The ~ completion (G19) ──

    [Fact]
    public void Tilde_RoutesOnlyWhileItsListIsOn()
    {
        var on = new CompletionLists(false, false, false, false, false, false, false, false, Tilde: true);
        var off = on with { Tilde = false };

        var route = CompletionQuery.Route("look at ~pe", 11, on, null);
        Assert.NotNull(route);
        Assert.Equal(('~', "pe", 8), (route!.Trigger, route.Query, route.Start));
        Assert.Null(CompletionQuery.Route("look at ~pe", 11, off, null));
    }

    [Fact]
    public void Tilde_FetchesTheFavoritesList()
    {
        var sources = new CompletionSources(() => [], (_, _) => new ArgumentList([]), () => [], () => [], () => [], () => [], () => [],
            _ => new MentionResult(FileOutcome.Ok, [], false), () => [new CompletionItem("pets", "2 pictures"), new CompletionItem("pets/biscuit.png", "")]);
        var route = new CompletionRoute(CompletionKind.Mention, 0, 3, "pe", Trigger: '~');

        var answer = CompletionQuery.Fetch(route, sources);

        Assert.NotNull(answer);
        Assert.Equal(["pets", "pets/biscuit.png"], answer!.Matches);
        Assert.Equal("~", answer.Prefix);
    }

    // ── The suggestions' answer (Y1) ──

    private static Dictionary<string, object?> Answer(string json) =>
        new() { ["pictures"] = JsonDocument.Parse(json).RootElement.Clone() };

    [Fact]
    public void SuggestRead_KeepsGoodNames_InTheExistingSpelling_AtMostThree()
    {
        var read = SuggestCategoriesTool.Read(Answer("""
            [ { "number": 1, "categories": ["PETS", " dogs ", "pets", "all", "", "beach", "sun"] },
              { "number": 3, "categories": ["x"] },
              { "number": 0, "categories": ["y"] },
              { "number": 2, "categories": [] } ]
            """), 2, ["pets"]);

        Assert.Equal([1], read.Keys);
        Assert.Equal(["pets", "dogs", "beach"], read[1]);
    }

    [Fact]
    public void SuggestRead_IsEmptyForNoCall()
    {
        Assert.Empty(SuggestCategoriesTool.Read(null, 3, []));
        Assert.Empty(SuggestCategoriesTool.Read(new Dictionary<string, object?>(), 3, []));
    }

    // ── The size check ──

    private static ImageAttachment Fake(int bytes) => new("x.jpg", new byte[bytes], "image/jpeg", 10, 10);

    [Fact]
    public void FitNote_SaysAllFit_UnderTheLimits()
    {
        string note = ChatScreen.FitNote("pets", [], [Fake(3000), Fake(3000)], 20, 24);

        Assert.Equal(FavoritesText.FitNote("pets", 2, PictureBudget.FormatMegabytes(8000), 0, 20, 24), note);
        Assert.Contains("all fit", note, StringComparison.Ordinal);
    }

    [Fact]
    public void FitNote_CountsTheOlderPicturesTakenOut_OverTheCount()
    {
        var older = new ChatMessage(ChatRole.User, [new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg")]);

        string note = ChatScreen.FitNote(null, [older], [Fake(30), Fake(30)], 4, 0);

        // five over four: half (two) kept, the new message's untouched, so all three older ones go
        Assert.Equal(FavoritesText.FitNote(null, 2, PictureBudget.FormatMegabytes(80), 3, 4, 0), note);
        Assert.Contains("no limit", note, StringComparison.Ordinal);
    }

    // ── The copy ──

    [Fact]
    public void CopyInto_SkipsTheSameFile_NumbersATakenName_AndNeverOverwrites()
    {
        string root = Path.Combine(_dir, "work");
        Directory.CreateDirectory(Path.Combine(root, "refs"));
        var store = new PictureFavorites(_profile);
        string a = Picture("a.png", 1);
        string b = Picture("b.png", 2);
        store.Add(a, null, out _);
        store.Add(b, null, out _);
        File.Copy(a, Path.Combine(root, "refs", "a.png"));
        File.WriteAllBytes(Path.Combine(root, "refs", "b.png"), [9, 9]);

        var result = ChatScreen.CopyInto(new WorkingDirectory(() => root, TimeProvider.System), "refs", store.Snapshot().Items, CancellationToken.None);

        Assert.Equal((1, 1, 1), (result.Copied, result.Already, result.Renamed));   // b-2.png is a copy, and a renamed one
        Assert.Equal([9, 9], File.ReadAllBytes(Path.Combine(root, "refs", "b.png")));
        Assert.Equal(File.ReadAllBytes(b), File.ReadAllBytes(Path.Combine(root, "refs", "b-2.png")));
    }

    // ── The pin (G15, G33) ──

    private static List<ChatMessage> Request() =>
    [
        new(ChatRole.System, "sys"),
        new(ChatRole.User, "first"),
        new(ChatRole.Assistant, "reply"),
        new(ChatRole.User, "second"),
    ];

    [Fact]
    public void WithPinned_PutsThePicturesIntoTheFirstUserMessage_AClone()
    {
        var assistant = new Assistant(new FakeChatClient(), new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))) { Pinned = [new TextContent("pin")] };
        var request = Request();

        var sent = assistant.WithPinned(request);

        Assert.NotSame(request, sent);
        Assert.Equal(["pin", "first"], sent[1].Contents.OfType<TextContent>().Select(t => t.Text));
        Assert.Single(request[1].Contents);   // the history's own message untouched
        Assert.Same(request[3], sent[3]);
    }

    [Fact]
    public void WithPinned_Once_GoesWithTheNewestUserMessage_OneTime()
    {
        var assistant = new Assistant(new FakeChatClient(), new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))) { Pinned = [new TextContent("pin")], PinnedOnce = true };

        var first = assistant.WithPinned(Request());
        var again = Request();

        Assert.Equal(["pin", "second"], first[3].Contents.OfType<TextContent>().Select(t => t.Text));
        Assert.True(assistant.PinnedSent);
        Assert.Same(again, assistant.WithPinned(again));
        assistant.ResetPinnedSent();
        Assert.NotSame(again, assistant.WithPinned(again));
    }

    [Fact]
    public void WithPinned_LeavesTheRequestAlone_WithNoPin()
    {
        var assistant = new Assistant(new FakeChatClient(), new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)));
        var request = Request();

        Assert.Same(request, assistant.WithPinned(request));
    }

    [Fact]
    public void ThePinnedSet_RidesTheStoredSession()
    {
        string json = SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hi")], pinnedSet: "pets");

        Assert.Equal("pets", SessionHistory.PinnedSetOf(json));
        Assert.Null(SessionHistory.PinnedSetOf(SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hi")])));
    }

    // ── The tools ──

    [Fact]
    public async Task FavoritePictures_List_NumbersTheSet_WithItsCategories()
    {
        var store = new PictureFavorites(_profile);
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        string cat = Picture("cat.png");
        store.Add(cat, "pets", out _);
        var tool = new FavoritePicturesTool(new WorkingDirectory(() => _pictures, TimeProvider.System), () => store, () => new AppSettingsData());

        var answer = await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["action"] = "list" }));

        string text = Assert.IsType<string>(answer);
        Assert.Contains(FavoritesText.ToolListRow(1, "cat.png", ["pets"], null, FavoritesText.ToolOk), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FavoritePictures_RefusesAnUnknownCategory()
    {
        var store = new PictureFavorites(_profile);
        var tool = new FavoritePicturesTool(new WorkingDirectory(() => _pictures, TimeProvider.System), () => store, () => new AppSettingsData());

        var answer = await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["action"] = "list", ["category"] = "nope" }));

        Assert.IsType<string>(answer);
        Assert.Empty(store.Snapshot().Categories);
    }

    [Fact]
    public void TheTools_AreClassed_ForPlanModeAndCheckpoints()
    {
        Assert.Contains(FavoritePicturesTool.ToolName, PlanTools.ReadOnly);
        Assert.Contains(FavoriteEditTool.ToolName, PlanTools.Mutating);
        Assert.Contains(FavoriteCopyTool.ToolName, PlanTools.Mutating);
        Assert.Contains(FavoriteCopyTool.ToolName, PlanTools.ConfirmingTools);
        Assert.Contains(FavoriteCopyTool.ToolName, CheckpointTools.Tracked);
        Assert.Contains(FavoriteEditTool.ToolName, CheckpointTools.NoFiles);
        Assert.DoesNotContain(SuggestCategoriesTool.AnswerName, PlanTools.ReadOnly);
    }

    // ── The page ──

    [Fact]
    public void WebPictureKey_IsKey_TakesOnlySixteenLowerHex()
    {
        Assert.True(WebPictureKey.IsKey(WebPictureKey.Of(Picture("k.png"))));
        Assert.False(WebPictureKey.IsKey("ABCDEF0123456789"));
        Assert.False(WebPictureKey.IsKey("abc"));
        Assert.False(WebPictureKey.IsKey("../../etc/passwd0"));
    }
}
