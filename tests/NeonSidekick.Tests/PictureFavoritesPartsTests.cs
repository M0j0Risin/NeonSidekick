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
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));   // a mark's fingerprint fill may still be writing in the folder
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

    /// <summary>
    /// A favorite called <c>@cat.png</c> beside a <c>cat.png</c> with the same bytes (2026-12-30, the review's #2): copied, where it was counted as there already.
    /// </summary>
    [Fact]
    public void CopyInto_AnAtNamedPicture_IsCopied_BesideTheOneWithoutTheSign()
    {
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        string root = Path.Combine(dir, "files"), source = Path.Combine(dir, "from", "@cat.png");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        try
        {
            File.WriteAllBytes(source, FakeHeadlessBrowser.TinyPng);
            File.WriteAllBytes(Path.Combine(root, "cat.png"), FakeHeadlessBrowser.TinyPng);
            var files = new WorkingDirectory(() => root, new ManualTimeProvider());
            var item = new FavoriteItem(new PictureFavorite("f1", source, [], DateTimeOffset.UnixEpoch), source);

            var first = ChatScreen.CopyInto(files, "", [item], CancellationToken.None);
            Assert.Equal((1, 0), (first.Copied, first.Already));
            Assert.True(File.Exists(Path.Combine(root, "@cat.png")));
            var again = ChatScreen.CopyInto(files, "", [item], CancellationToken.None);
            Assert.Equal((0, 1), (again.Copied, again.Already));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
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

    [Fact]
    public void PrintedCategories_ListsTheCategories_NotTheFavorites()
    {
        // Review #36 (2026-11-29): with the pane off, /favorites categories printed the favorites.
        var store = new PictureFavorites(_profile);
        Assert.Equal([FavoritesText.NoCategoriesYet], FavoritesCommand.PrintedCategories(store.Snapshot()));

        store.AddCategory("pets");
        store.AddCategory("art");
        store.Add(Picture("a.png"), "pets", out _);
        var lines = FavoritesCommand.PrintedCategories(store.Snapshot());

        Assert.Equal(FavoritesText.CategoriesHeading(2), lines[0]);
        Assert.Equal("  " + FavoritesText.CategoryRow("pets", 1, null), lines[1]);
        Assert.Equal("  " + FavoritesText.CategoryRow("art", 0, null), lines[2]);
        Assert.DoesNotContain(lines, l => l.Contains("a.png", StringComparison.Ordinal));
    }

    [Fact]
    public void Complete_OffersCategories_AfterAPath_AndInsideAQuotedFirstWord()
    {
        // Review #55 (2026-11-29): add's second word and a quoted first word holding a space get the categories.
        IReadOnlyList<string> Categories() => ["my pets", "art"];

        Assert.Equal(["add a.png \"my pets\""], FavoritesCommand.Complete("add a.png \"m", Categories).Select(i => i.Text));
        Assert.Equal(["add \"my pets\""], FavoritesCommand.Complete("add \"my p", Categories).Select(i => i.Text));
        Assert.Equal(["add \"my cat.png\" art"], FavoritesCommand.Complete("add \"my cat.png\" a", Categories).Select(i => i.Text));
        Assert.Contains("add last", FavoritesCommand.Complete("add l", Categories).Select(i => i.Text));
        Assert.Empty(FavoritesCommand.Complete("add a.png art x", Categories));   // a third word
    }

    [Fact]
    public void Complete_OffersAll_ForPin_AndTheUsageNamesPinAndClearAll()
    {
        // Review #57 (2026-11-29): Parse has always read "pin all"; the completion and the usage line now say so.
        Assert.Contains("pin all", FavoritesCommand.Complete("pin ", () => ["pets"]).Select(i => i.Text));
        Assert.Contains("pin all|<category>", FavoritesText.Usage, StringComparison.Ordinal);
        Assert.Contains("clear all|<category>", FavoritesText.Usage, StringComparison.Ordinal);
        Assert.Equal(FavoritesVerb.Pin, FavoritesCommand.Parse("pin all").Verb);
    }

    [Fact]
    public void ThePagesKey_FoldsByTheFoldersCaseRule()
    {
        // Review #48 (2026-11-29): the page's key folds a path as the favorites match it, so a favorite and its picture share one key.
        string upper = Path.Combine(_pictures, "CAT.png");
        string lower = Path.Combine(_pictures, "cat.png");
        using (CaseRule.Override(_ => false))
        {
            Assert.Equal(WebPictureKey.Of(upper), WebPictureKey.Of(lower));
        }

        using (CaseRule.Override(_ => true))
        {
            Assert.NotEqual(WebPictureKey.Of(upper), WebPictureKey.Of(lower));
        }
    }

    [Fact]
    public void ThePagesCompletion_OffersOnlyItsForms_AndItsHintNamesThem()
    {
        // Review #81 and #82 (2026-11-29): the page runs list, attach, random and clear; the others go to the PC.
        var words = FavoritesCommand.Complete("", () => ["pets"], FavoritesCommand.PageWords).Select(i => i.Text).ToList();
        Assert.Equal(["attach", "list", "random", "clear"], words);
        Assert.Empty(FavoritesCommand.Complete("view ", () => ["pets"], FavoritesCommand.PageWords));
        Assert.Contains("attach pets", FavoritesCommand.Complete("attach ", () => ["pets"], FavoritesCommand.PageWords).Select(i => i.Text));
        foreach (string word in FavoritesCommand.PageWords)
        {
            Assert.Contains(word, FavoritesText.PageForms, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheAttachHeading_StartsWithTheStar()
    {
        // Review #95 (2026-11-29): a category named like a command ("/new") never makes the line a command.
        Assert.Equal(FavoritesText.Star + " /new:", FavoritesText.AttachHeading("/new", null));
        Assert.Equal(FavoritesText.Star + " pets (cute):", FavoritesText.AttachHeading("pets", "cute"));
        Assert.Null(FavoritesText.AttachHeading(null, "x"));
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
        Assert.Equal("Clear 3 pictures from pets? 2 stop being favorites; 1 stay in their other categories. The files stay.", FavoritesText.ClearQuestion("pets", 2, 1));
        Assert.Equal("Unmark all 1 favorite? The categories stay, empty. The files stay.", FavoritesText.ClearQuestion(null, 1, 0));
        Assert.Equal("(pets cleared: 2 unmarked, 1 kept in other categories)", FavoritesText.Cleared("pets", 2, 1));
        Assert.Equal("(47 favorites unmarked)", FavoritesText.Cleared(null, 47, 0));
    }

    /// <summary>
    /// The pane's strip (2026-12-19, the user's pick: four drawn, the rest on the more page): each drawn title starts with its letter after the glyph;
    /// the hidden ones come last, clear the very last, with no letter and Shift+Del; no two keys alike.
    /// </summary>
    [Fact]
    public void ThePanesButtons_ShowTheirLetters_AndClearIsShiftDel()
    {
        var drawn = FavoritesMenu.Buttons.TakeWhile(b => !b.Hidden).ToList();
        Assert.Equal([FavoritesText.AttachButton, FavoritesText.ViewButton, FavoritesText.ThumbsButton, FavoritesText.MoreButton], drawn.Select(b => b.Title));
        Assert.All(drawn, b => Assert.True(b.Title[(b.Title.IndexOf(' ', StringComparison.Ordinal) + 1)..].StartsWith(b.Key!.Value), b.Title));
        Assert.True(drawn[0].RowStart);
        Assert.All(FavoritesMenu.Buttons.Skip(drawn.Count), b => Assert.True(b.Hidden));
        Assert.Equal("avtmspoybcgfxe", string.Concat(FavoritesMenu.Buttons.Select(b => b.Key)));

        Assert.Equal((FavoritesText.RevealButton, (char?)'e'), (FavoritesMenu.Buttons[^1].Title, FavoritesMenu.Buttons[^1].Key));   // last, so leaving it out moves no other (2026-12-20)
        var clear = FavoritesMenu.Buttons[^2];
        Assert.Equal((FavoritesText.ClearButton, (char?)null, (ConsoleKey?)ConsoleKey.Delete, ConsoleModifiers.Shift), (clear.Title, clear.Key, clear.NamedKey, clear.NamedModifiers));
        Assert.Contains("Shift+Del = clear", FavoritesText.PaneKeys);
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

    // ── No ~ list (2026-11-29, the user's call: it collided with "about ~20" and ~/paths) ──

    [Fact]
    public void Tilde_OpensNoList_WithEveryListOn()
    {
        var all = new CompletionLists(true, true, true, true, true, true, true, true);

        Assert.Null(CompletionQuery.Route("look at ~pe", 11, all, null));
        Assert.Null(CompletionQuery.Route("about ~20", 9, all, null));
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
    public void SuggestRead_SkipsABadNumber_KeepsTheRest()
    {
        // Review #23 (2026-11-29): a string or null number threw and failed the whole run; a numeric string is read, the rest skipped.
        var read = SuggestCategoriesTool.Read(Answer("""
            [ { "number": "2", "categories": ["beach"] },
              { "number": null, "categories": ["x"] },
              { "number": "two", "categories": ["y"] },
              { "number": 1.5, "categories": ["z"] },
              { "number": 1, "categories": ["pets"] } ]
            """), 2, []);

        Assert.Equal([1, 2], read.Keys.Order());
        Assert.Equal(["beach"], read[2]);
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
        string note = ChatScreen.FitNote("pets", [], [Fake(3000), Fake(3000)], new PictureBudget(20, 24), 20, 24);

        Assert.Equal(FavoritesText.FitNote("pets", 2, PictureBudget.FormatMegabytes(8000), 0, 20, 24), note);
        Assert.Contains("all fit", note, StringComparison.Ordinal);
    }

    [Fact]
    public void FitNote_CountsTheOlderPicturesTakenOut_OverTheCount()
    {
        var older = new ChatMessage(ChatRole.User, [new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg")]);

        string note = ChatScreen.FitNote(null, [older], [Fake(30), Fake(30)], new PictureBudget(4, 0), 4, 0);

        // five over four: half (two) kept, the new message's untouched, so all three older ones go
        Assert.Equal(FavoritesText.FitNote(null, 2, PictureBudget.FormatMegabytes(80), 3, 4, 0), note);
        Assert.Contains("no limit", note, StringComparison.Ordinal);
    }

    [Fact]
    public void FitNote_WithAPin_TrimsByWhatThePinLeaves_AndSaysItsShare()
    {
        // Review #80 (2026-11-29): six allowed, a pin of two: four for the rest, so the five (three older, two new) lose older ones; the limits named are
        // the settings' own, with the pin's share after them.
        var older = new ChatMessage(ChatRole.User, [new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg"), new DataContent(new byte[30], "image/jpeg")]);

        string free = ChatScreen.FitNote(null, [older], [Fake(30), Fake(30)], new PictureBudget(6, 0), 6, 0);
        string pinned = ChatScreen.FitNote(null, [older], [Fake(30), Fake(30)], new PictureBudget(6, 0).Less(2, 60), 6, 0, pinnedPictures: 2);

        Assert.Contains("all fit", free, StringComparison.Ordinal);
        Assert.DoesNotContain("all fit", pinned, StringComparison.Ordinal);
        Assert.EndsWith(FavoritesText.FitPinShare(2) + ")", pinned, StringComparison.Ordinal);
    }

    [Fact]
    public void Less_KeepsANoCap_AndHalfFits_IsTheOneRule()
    {
        // Review #1 (2026-11-29): an uncapped measure stayed capped at 1 under a pin; the over-half test read MiB on one side.
        Assert.Equal(new PictureBudget(0, 0), new PictureBudget(0, 0).Less(5, 9_000_000));
        Assert.Equal(new PictureBudget(15, 21), new PictureBudget(20, 24).Less(5, 2_500_000));
        Assert.Equal(new PictureBudget(1, 1), new PictureBudget(3, 2).Less(5, 9_000_000));
        Assert.True(new PictureBudget(0, 0).HalfFits(500, long.MaxValue / 4));
        Assert.True(new PictureBudget(10, 24).HalfFits(5, 12_000_000));
        Assert.False(new PictureBudget(10, 24).HalfFits(6, 1));
        Assert.False(new PictureBudget(10, 24).HalfFits(1, 12_000_001));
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

    [Fact]
    public void AlbumCaption_IsOneLine_KeepsABackslash_AndNeverClosesTheAltText()
    {
        // Review #25 (2026-11-29): a blank line in a note ended the image and printed its base64 as text.
        Assert.Equal("first (a) second \\\\ x", ChatScreen.AlbumCaption("first [a]\r\n\r\n  second \\ x"));
    }

    [Fact]
    public void AlbumMarkdown_CountsWhatCouldntBeRead_ApartFromWhatWasCut()
    {
        // Review #26 (2026-11-29): an album of undecodable files said "missing"; Unread counts them.
        var store = new PictureFavorites(_profile);
        store.Add(Picture("bad.png"), null, out _);   // a PNG header alone: never decodes
        string good = Picture("good.png");
        File.WriteAllBytes(good, FakeHeadlessBrowser.TinyPng);
        store.Add(good, null, out _);

        var (markdown, put, cut, unread) = ChatScreen.AlbumMarkdown("t", null, store.Snapshot().Items, CancellationToken.None);

        Assert.Equal((1, 0, 1), (put, cut, unread));
        Assert.Contains("data:image/", markdown, StringComparison.Ordinal);
        Assert.Contains("1 couldn't be read", FavoritesText.AlbumTail(1, 0, 0, 1), StringComparison.Ordinal);
    }

    [Fact]
    public void FindTwin_MatchesTheExactName_PastFiftyCandidates()
    {
        // Review #29 and #30 (2026-11-29): the name was a glob (brackets, braces) and the walk stopped at 50 hits; now the exact name, uncapped,
        // each candidate's size read guarded and the hash taken only on a size match.
        string root = Path.Combine(_dir, "work");
        var store = new PictureFavorites(_profile);
        string picture = Picture("pic[1].png", 7, root);
        store.Add(picture, null, out _);
        Assert.Equal(1, store.FillFingerprints(CancellationToken.None));
        var item = store.Snapshot().Items[0];
        for (int i = 0; i < 60; i++)
        {
            string decoy = Path.Combine(root, "d" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), "pic[1].png");
            Directory.CreateDirectory(Path.GetDirectoryName(decoy)!);
            File.WriteAllBytes(decoy, [1, 2]);   // the same name, another size
        }

        Picture("pic1.png", 7, Path.Combine(root, "glob"));   // the glob's match, never the exact name
        string moved = Path.Combine(root, "zz", "pic[1].png");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(picture, moved);

        var roots = new[] { new WorkingDirectory(() => root, TimeProvider.System) };
        Assert.Equal(moved, ChatScreen.FindTwin(roots, item, CancellationToken.None));
        Assert.All(roots[0].FindNamed("pic[1].png", CancellationToken.None), p => Assert.Equal("pic[1].png", Path.GetFileName(p)));
        Assert.Equal(61, roots[0].FindNamed("pic[1].png", CancellationToken.None).Count());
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

        // The newest user message; pure since review #2 (2026-11-29): the turn marks it sent once the server answers (AssistantTests).
        Assert.Equal(["pin", "second"], first[3].Contents.OfType<TextContent>().Select(t => t.Text));
        Assert.False(assistant.PinnedSent);
        var again = Request();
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

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) =>
        new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public async Task FavoritePictures_List_Pages_ByFrom_NumberingTheWholeSet()
    {
        // Review #71 (2026-11-29): past the first hundred, from= reaches the rest, each row keeping its number in the whole set.
        var store = new PictureFavorites(_profile);
        for (int i = 0; i < FavoritesCommand.MaxListed + 2; i++)
        {
            store.Add(Picture($"p{i:D3}.png", (byte)(i % 250)), null, out _);
        }

        var tool = new FavoritePicturesTool(new WorkingDirectory(() => _pictures, TimeProvider.System), () => store, () => new AppSettingsData());
        int count = FavoritesCommand.MaxListed + 2;

        string first = Assert.IsType<string>(await tool.InvokeAsync(Args(("action", "list"))));
        Assert.EndsWith(FavoritesText.ToolMoreListed(2, FavoritesCommand.MaxListed + 1), first, StringComparison.Ordinal);
        string rest = Assert.IsType<string>(await tool.InvokeAsync(Args(("action", "list"), ("from", Json((FavoritesCommand.MaxListed + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))))));
        var last = store.Snapshot().Set(null)![count - 1];
        Assert.Contains(FavoritesText.ToolListRow(count, last.Name, [], null, FavoritesText.ToolOk), rest, StringComparison.Ordinal);
        Assert.Equal(FavoritesText.ToolFromPastEnd(count + 1, count),
            await tool.InvokeAsync(Args(("action", "list"), ("from", Json((count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))))));
    }

    [Fact]
    public async Task FavoritePictures_View_Capped_NamesTheNumbersLeft_AndANullNumbersIsNotGiven()
    {
        // Review #72 and #14 (2026-11-29).
        var store = new PictureFavorites(_profile);
        for (int i = 0; i < 4; i++)
        {
            string path = Picture($"v{i}.png", (byte)i);
            File.WriteAllBytes(path, [.. FakeHeadlessBrowser.TinyPng, (byte)i]);   // a picture that decodes
            store.Add(path, null, out _);
        }

        var tool = new FavoritePicturesTool(new WorkingDirectory(() => _pictures, TimeProvider.System), () => store, () => new AppSettingsData { FileViewImageMaxPerCall = 2 });

        var capped = await tool.InvokeAsync(Args(("action", "view"), ("numbers", Json("[1, 2, 3, 4]"))));
        Assert.Contains(FavoritesText.ToolViewCappedRest(2, [3, 4]), Assert.IsType<ToolImageResult>(capped).Text, StringComparison.Ordinal);
        var unnumbered = await tool.InvokeAsync(Args(("action", "view"), ("numbers", Json("null"))));
        Assert.Equal(2, Assert.IsType<ToolImageResult>(unnumbered).Images.Count);   // the set's first ones, not an error
    }

    [Fact]
    public async Task FavoriteEdit_Tells_OnlyAChange_WithWhetherItTurnedOn_AndChecksTheNames()
    {
        // Review #67, #7 and #102 (2026-11-29): the screen's private note goes only with a mark or a tag on; an unchanged call tells nothing;
        // names that no longer match the numbers refuse.
        var store = new PictureFavorites(_profile);
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("pets"));
        string cat = Picture("cat.png");
        var told = new List<(string Text, bool On)>();
        var tool = new FavoriteEditTool(new WorkingDirectory(() => _pictures, TimeProvider.System), () => store) { Marked = (text, on) => told.Add((text, on)) };

        await tool.InvokeAsync(Args(("action", "add"), ("path", "cat.png")));
        var again = await tool.InvokeAsync(Args(("action", "add"), ("path", "cat.png")));
        await tool.InvokeAsync(Args(("action", "tag"), ("category", "pets"), ("numbers", Json("[1]"))));
        await tool.InvokeAsync(Args(("action", "untag"), ("category", "pets"), ("numbers", Json("[1]"))));
        var changed = await tool.InvokeAsync(Args(("action", "tag"), ("category", "pets"), ("numbers", Json("[1]")), ("names", Json("[\"dog.png\"]"))));
        var matched = await tool.InvokeAsync(Args(("action", "tag"), ("category", "pets"), ("numbers", Json("[1]")), ("names", Json("[\"CAT.png\"]"))));

        Assert.Equal(FavoritesText.ToolAlready("cat.png", null), again);
        Assert.Equal([true, true, false, true], told.Select(t => t.On));
        Assert.Equal(FavoritesText.ToolListChanged, changed);
        Assert.Equal(FavoritesText.ToolTagged("pets", 1, 0, true), matched);
        Assert.Contains("already in pets", FavoritesText.ToolAlready("cat.png", "pets"), StringComparison.Ordinal);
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
