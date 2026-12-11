using NeonSidekick.Files;

namespace NeonSidekick.Tests;

/// <summary><see cref="DocumentCompare"/> (2026-12-05, Item #21): sentences, not lines, each placed where it began.</summary>
public sealed class DocumentCompareTests
{
    private static DocumentCompare.Result Diff(IReadOnlyList<DocumentCompare.Unit> a, IReadOnlyList<DocumentCompare.Unit> b) => DocumentCompare.Compare(a, b)!;

    [Fact]
    public void OneSentenceChanged_IsOneHunk_WithASentenceOfContextEachSide()
    {
        var old = DocumentCompare.FromText("One is here. Two is here. Three is here. Four is here. Five is here.", paragraphs: false);
        var @new = DocumentCompare.FromText("One is here. Two is here. Three was here. Four is here. Five is here.", paragraphs: false);

        var result = Diff(old, @new);

        var hunk = Assert.Single(result.Hunks);
        Assert.Equal(["  Two is here.", "- Three is here.", "+ Three was here.", "  Four is here."], hunk.Lines);
        Assert.Equal((1, 1), (result.Removed, result.Added));
    }

    [Fact]
    public void AMovedSentence_IsRemovedAndAdded()
    {
        var old = DocumentCompare.FromText("Alpha one. Beta two. Gamma three. Delta four.", false);
        var @new = DocumentCompare.FromText("Beta two. Gamma three. Delta four. Alpha one.", false);

        var result = Diff(old, @new);

        Assert.Equal((1, 1), (result.Removed, result.Added));
        Assert.Contains(result.Hunks.SelectMany(h => h.Lines), l => l == "- Alpha one.");
        Assert.Contains(result.Hunks.SelectMany(h => h.Lines), l => l == "+ Alpha one.");
    }

    [Fact]
    public void APdfWrappedOtherwise_AgainstWordsMarkdown_IsTheSame_HyphensJoined_MarksIgnored()
    {
        var pdf = DocumentCompare.FromPages([(1, "Terms\nThe buyer pays on re-\nceipt of the invoice. Payment is due\nwithin 30 days."), (2, "Disputes go to the courts\nof Ohio. See [the] rules.")]);
        // The reader escapes brackets only in a link's text (2026-12-08, review fix #91): "[the]" in the body is written as it is.
        var word = DocumentCompare.FromMarkdown("# Terms\n\nThe buyer pays on receipt of the invoice. Payment is due within 30 days.\n\n- Disputes go to the courts of Ohio. See [the] [rules](https://example.com).", paragraphs: false);

        Assert.Empty(Diff(pdf, word).Hunks);
    }

    [Fact]
    public void ASentenceOverAPagesEnd_StaysOne_PlacedWhereItBegins()
    {
        var units = DocumentCompare.FromPages([(1, "First one. The second runs"), (2, "over the page. Third.")]);

        Assert.Equal(["First one.", "The second runs over the page.", "Third."], units.Select(u => u.Text));
        Assert.Equal(["p. 1", "p. 1", "p. 2"], units.Select(u => u.Where));
    }

    [Fact]
    public void Places_AreTheHeadingAbove_StartBeforeIt_AndALinesNumber()
    {
        var word = DocumentCompare.FromMarkdown("Intro text.\n\n## Payment terms\n\nPay soon.\n\n| a | b |\n| --- | --- |\n| c\\|d | e |", paragraphs: true);
        Assert.Equal([("Intro text.", "start"), ("Payment terms", "\"Payment terms\""), ("Pay soon.", "\"Payment terms\""), ("a b", "\"Payment terms\""), ("c|d e", "\"Payment terms\"")], word.Select(u => (u.Text, u.Where)));

        var text = DocumentCompare.FromText("Line one\nwraps here.\n\nNew paragraph", paragraphs: true);
        Assert.Equal([("Line one wraps here.", "line 1"), ("New paragraph", "line 4")], text.Select(u => (u.Text, u.Where)));
    }

    [Fact]
    public void AHunksPlaces_AreEachSidesFirstChange()
    {
        var old = DocumentCompare.FromPages([(3, "Keep this. Old words here."), (4, "End.")]);
        var @new = DocumentCompare.FromMarkdown("# Terms\n\nKeep this. New words here. End.", paragraphs: false);

        var hunk = Assert.Single(Diff(old, @new).Hunks, h => h.Lines.Any(l => l.StartsWith('-')));

        Assert.Equal("p. 3", hunk.OldWhere);
        Assert.Equal("\"Terms\"", hunk.NewWhere);
    }

    [Fact]
    public void ALongOneLineText_SplitsInBoundedTime_EachSentenceInPlace()
    {
        // Review #24: the builder was shortened once per sentence, quadratic on a 2M-character line.
        var text = string.Concat(Enumerable.Range(0, 80_000).Select(i => "Word number " + i + " ends here. "));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var units = DocumentCompare.FromText(text, paragraphs: false);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
        Assert.Equal(80_000, units.Count);
        Assert.Equal("Word number 0 ends here.", units[0].Text);
        Assert.Equal("Word number 79999 ends here.", units[^1].Text);
        Assert.All(units, u => Assert.Equal("line 1", u.Where));
    }

    [Fact]
    public void ASentenceStartingInALaterPiece_IsPlacedThere()
    {
        var units = DocumentCompare.FromText("One. Two runs\non. Three.\nFour.", paragraphs: false);

        Assert.Equal([("One.", "line 1"), ("Two runs on.", "line 1"), ("Three.", "line 2"), ("Four.", "line 3")], units.Select(u => (u.Text, u.Where)));
    }

    /// <summary>#91: a UNC path's backslashes and a table's escapes are read once; only a link's text is unescaped.</summary>
    [Fact]
    public void AWordSidesBackslashes_AreKept_AndATableIsUnescapedOnce()
    {
        var word = DocumentCompare.FromMarkdown("The share is \\\\server\\docs today. See [a \\[b\\] c](https://x.test) now.\n\n| \\\\\\\\host\\\\x | y |", paragraphs: true);
        Assert.Equal(["The share is \\\\server\\docs today.", "See a [b] c now.", "\\\\host\\x y"], word.Select(u => u.Text));

        var text = DocumentCompare.FromText("The share is \\\\server\\docs today.", paragraphs: false);
        Assert.Empty(Diff(DocumentCompare.FromMarkdown("The share is \\\\server\\docs today.", paragraphs: false), text).Hunks);
    }

    /// <summary>#51: a compound joined over a line's end on one side matches the other's hyphenated one, each shown as written.</summary>
    [Fact]
    public void ACompoundJoinedAtALinesEnd_MatchesItsHyphenatedSelf()
    {
        var pdf = DocumentCompare.FromPages([(1, "The unit is self-\ncontained and small. It ships today.")]);
        var word = DocumentCompare.FromMarkdown("The unit is self-contained and small. It ships tomorrow.", paragraphs: false);
        Assert.Equal("The unit is self" + DocumentCompare.SoftHyphen + "contained and small.", pdf[0].Text);   // the join marked (review #4)

        var hunk = Assert.Single(Diff(pdf, word).Hunks);

        Assert.Equal(["  The unit is self-contained and small.", "- It ships today.", "+ It ships tomorrow."], hunk.Lines);
        Assert.Equal("selfcontained", DocumentCompare.Key("self-contained"));
        Assert.Equal("a - b 3-4", DocumentCompare.Key("a - b 3-4"));   // a dash between words or digits stays
    }

    /// <summary>Review #3 (2026-12-08): every hyphen of a run of letters goes from the key, not every other one.</summary>
    [Fact]
    public void Key_DropsEveryHyphenOfAChain()
    {
        Assert.Equal("abc", DocumentCompare.Key("a-b-c"));
        Assert.Equal("stateoftheart", DocumentCompare.Key("state-of-the-art"));
        Assert.Equal(DocumentCompare.Key("selfcontained"), DocumentCompare.Key("self" + DocumentCompare.SoftHyphen + "contained"));
    }

    /// <summary>
    /// Review #4 (2026-12-08): a hyphen written on both sides of the same key is a change when neither side was joined over a line's end
    /// ("re-sign" is not "resign"); a line-broken compound still matches its hyphenated self.
    /// </summary>
    [Fact]
    public void AHyphenWrittenOrNot_IsAChange_UnlessALineEndJoinedIt()
    {
        var before = DocumentCompare.FromMarkdown("Please re-sign the form. It ships today.", paragraphs: false);
        var after = DocumentCompare.FromMarkdown("Please resign the form. It ships today.", paragraphs: false);
        var hunk = Assert.Single(Diff(before, after).Hunks);
        Assert.Contains("- Please re-sign the form.", hunk.Lines);
        Assert.Contains("+ Please resign the form.", hunk.Lines);

        var joined = DocumentCompare.FromPages([(1, "Please re-\nsign the form. It ships today.")]);
        Assert.Empty(Diff(joined, before).Hunks);
    }

    /// <summary>Review #59 (2026-12-10): a join in one word forgives that word only; another word's hyphen in the same sentence is still a change.</summary>
    [Fact]
    public void AJoinInOneWord_DoesNotForgiveAnotherWordsHyphen()
    {
        var joined = DocumentCompare.FromPages([(1, "The com-\npany will re-sign the form. It ships today.")]);
        var plain = DocumentCompare.FromMarkdown("The company will resign the form. It ships today.", paragraphs: false);
        var hunk = Assert.Single(Diff(joined, plain).Hunks);
        Assert.Contains("+ The company will resign the form.", hunk.Lines);

        var same = DocumentCompare.FromMarkdown("The company will re-sign the form. It ships today.", paragraphs: false);
        Assert.Empty(Diff(joined, same).Hunks);
    }

    [Fact]
    public void TooManyDistinctSentences_IsNull()
    {
        var many = Enumerable.Range(0, Git.UnifiedDiff.MaxDistinctLines + 1).Select(i => new DocumentCompare.Unit("S" + i + ".", "x")).ToList();
        Assert.Null(DocumentCompare.Compare(many, [new DocumentCompare.Unit("Other.", "x")]));
    }
}
