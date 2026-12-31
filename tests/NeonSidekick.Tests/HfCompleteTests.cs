using NeonSidekick.App;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>/hf</c>'s auto-complete (2026-12-05, the user's ask): what completes, the ranking, the ghost, and what never does.</summary>
public sealed class HfCompleteTests
{
    private static readonly IReadOnlyList<HfRepo> Rows =
    [
        HfTestData.Repo("unsloth/Qwen3-8B-GGUF", [new HfFile("Qwen3-8B-Q5_K_M.gguf", 1), new HfFile("Qwen3-8B-Q5_K_S.gguf", 1)], parameters: 8_000_000_000),
        HfTestData.Repo("unsloth/Qwen3-14B-GGUF", [new HfFile("Qwen3-14B-Q5_K_M.gguf", 1)], parameters: 14_000_000_000),
        HfTestData.Repo("bartowski/gemma-coder-GGUF", [new HfFile("gemma-Q5_0.gguf", 1)], parameters: 8_000_000_000),
    ];

    [Fact]
    public void AKeyword_GhostsItsRest_WithItsNote()
    {
        var offer = HfComplete.For("qwen vi", Rows);
        Assert.NotNull(offer);
        Assert.Equal("vi", offer.Typed);
        Assert.Equal("sion", offer.Ghost);
        Assert.Equal("vision", offer.Matches[0].Word);
        // fits is a plain word since 2026-12-07 (the user's call): no keyword to offer.
        Assert.DoesNotContain(HfComplete.For("fi", Rows)?.Matches ?? [], m => m.Word == "fits");
    }

    /// <summary>The drafter kinds complete with their notes (2026-12-12, the user's ask).</summary>
    [Fact]
    public void TheDrafterKinds_Complete_WithTheirNotes()
    {
        foreach (var (stem, word, note) in new[] { ("df", "dflash", "a DFlash drafter"), ("mt", "mtp", "an MTP drafter"), ("eag", "eagle3", "an EAGLE-3 drafter"),
            ("dsp", "dspark", "a DSpark drafter") })
        {
            var offer = HfComplete.For("qwen " + stem, Rows);
            Assert.NotNull(offer);
            Assert.Contains(offer.Matches, m => m.Word == word && m.Note == note);
        }
    }

    /// <summary>The sorts (2026-12-30, the user's ask): from <c>so</c> on, all seven once <c>sort:</c> is typed; a lone <c>s</c> still completes to names, and none after a minus.</summary>
    [Fact]
    public void TheSorts_Complete()
    {
        string[] all = [.. HfText.Sorts.Select(s => "sort:" + s.Title)];
        Assert.Equal("sort:downloads", HfComplete.For("qwen so", Rows)!.Matches[0].Word);
        Assert.Equal("rt:downloads", HfComplete.For("so", Rows)!.Ghost);
        var every = HfComplete.For("sort:", Rows)!;
        Assert.Equal(all, every.Matches.Select(m => m.Word));
        Assert.All(every.Matches, m => Assert.Equal("", m.Note));
        Assert.Equal("sort:model", Assert.Single(HfComplete.For("sort:m", Rows)!.Matches).Word);
        Assert.Null(HfComplete.For("sort:model", Rows));
        Assert.Null(HfComplete.For("-sort:", Rows));
        Assert.DoesNotContain(HfComplete.For("s", [HfTestData.Repo("a/smol-GGUF")])?.Matches ?? [], m => m.Word.StartsWith("sort:", StringComparison.Ordinal));
        Assert.Equal("catalog sort:repo", Assert.Single(ChatScreen.HfArgumentItems("catalog sort:r")).Text);
    }

    [Fact]
    public void Aligned_Completes_WithItsNote()
    {
        var match = HfComplete.For("qwen al", [])!.Matches[0];
        Assert.Equal(("aligned", "not uncensored"), (match.Word, match.Note));
    }

    [Fact]
    public void Quants_RankedByHowManyRepos()
    {
        var offer = HfComplete.For("Q5", Rows)!;
        Assert.Equal(["Q5_K_M", "Q5_0", "Q5_K_S"], offer.Matches.Take(3).Select(m => m.Word));
        Assert.Equal("in 2 repos", offer.Matches[0].Note);
    }

    [Fact]
    public void Owners_TheLoadedOnesFirst_ThenTheFixedList()
    {
        var offer = HfComplete.For("@un", Rows)!;
        Assert.Equal("@unsloth", offer.Matches[0].Word);
        Assert.Equal("in 2 rows", offer.Matches[0].Note);
        Assert.Equal("@bartowski", HfComplete.For("@ba", [])!.Matches[0].Word);

        // 2026-12-06: three the user follows, each in the Hub's own case (its owner filter is case-sensitive).
        Assert.Equal("@HauhauCS", HfComplete.For("@h", [])!.Matches[0].Word);
        Assert.Equal("@esatapedico", HfComplete.For("@e", [])!.Matches[0].Word);
        Assert.Equal("@TrevorJS", HfComplete.For("@trev", [])!.Matches[0].Word);
        var hau = HfComplete.For("@hau", [])!;
        Assert.Equal("@HauhauCS", hau.Matches[0].Word);
        Assert.Equal(HfText.CycleGhost("@HauhauCS"), hau.Ghost);   // another case: the whole word (2026-12-07, review #4)
        Assert.Equal("hauCS", HfComplete.For("@Hau", [])!.Ghost);
        Assert.Equal("@Qwen", HfComplete.For("@qw", [HfTestData.Repo("Qwen/Qwen3-8B")])!.Matches[0].Word);
        // A word that isn't an owner keeps the typed case.
        Assert.Equal("VISion", HfComplete.For("VIS", [])!.Matches[0].Word);
    }

    [Fact]
    public void Digits_SizesFromTheRows_AndContextForms()
    {
        Assert.Equal("8b", HfComplete.For("8", Rows)!.Matches[0].Word);
        Assert.Equal("128k+", HfComplete.For("128k", [])!.Matches[0].Word);
    }

    [Fact]
    public void AMinusWord_CompletesAsAnExclusion()
    {
        Assert.Equal("-vision", HfComplete.For("-vi", [])!.Matches[0].Word);
    }

    /// <summary>"-@owner" is no exclusion Parse reads (it would leave out the text "@owner"), so nothing is offered for it (2026-12-08, review fix #129).</summary>
    [Fact]
    public void AMinusOwner_OffersNothing()
    {
        Assert.Null(HfComplete.For("-@uns", Rows));
        Assert.Null(HfComplete.Fixed("-@Hau"));
        Assert.NotNull(HfComplete.Fixed("@Hau"));
        Assert.Equal("in 1 row", HfText.InRows(1));
        Assert.Equal("in 3 repos", HfText.InRepos(3));
    }

    [Fact]
    public void Nothing_ForAQuotedWord_AFullKeyword_ATrailingSpace_OrNoMatch()
    {
        Assert.Null(HfComplete.For("\"vi", Rows));
        Assert.Null(HfComplete.For("vision", Rows));
        Assert.Null(HfComplete.For("vi ", Rows));
        Assert.Null(HfComplete.For("zzz", Rows));
        Assert.Null(HfComplete.For("", Rows));
    }

    [Fact]
    public void TheGhost_OnlyAdds_KeepingTheTypedCase()
    {
        var offer = HfComplete.For("VI", [])!;
        Assert.Equal("VIsion", offer.Matches[0].Word);
        Assert.Equal("sion", offer.Ghost);
    }

    [Fact]
    public void TheLine_LeadsWithTab()
    {
        var offer = HfComplete.For("Q5", Rows)!;
        Assert.StartsWith(HfText.CompleteLead + " · Q5_K_M  in 2 repos", HfComplete.Line(offer));
    }

    [Fact]
    public void TheChatInput_GetsTheWholeArgument_WithTheLastWordDone()
    {
        var items = ChatScreen.HfArgumentItems("unsloth qwen vi");
        Assert.Equal("unsloth qwen vision", items[0].Text);
        Assert.DoesNotContain(ChatScreen.HfArgumentItems("unsloth qwen fi"), i => i.Text.EndsWith(" fits", StringComparison.Ordinal));
        Assert.Empty(ChatScreen.HfArgumentItems("unsloth qwen "));
        Assert.Contains(ChatScreen.HfArgumentItems("@hau"), i => i.Text == "@HauhauCS");
    }
}
