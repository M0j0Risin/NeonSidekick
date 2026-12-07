using NeonSidekick.HuggingFace;

namespace NeonSidekick.Tests;

/// <summary>A model card cleaned for the Card tab and <c>hf_card</c> (2026-12-05): front matter, HTML, entities, the thin test.</summary>
public sealed class HfCardTests
{
    [Fact]
    public void WithoutFrontMatter_DropsTheYamlBlock()
    {
        Assert.Equal("# Title\nBody", HfCard.WithoutFrontMatter("---\nlicense: mit\nbase_model: a/b\n---\n# Title\nBody"));
        Assert.Equal("# No front matter", HfCard.WithoutFrontMatter("# No front matter"));
        Assert.Equal("---\nnever closed", HfCard.WithoutFrontMatter("---\nnever closed"));
    }

    [Fact]
    public void Clean_TurnsTheCommonHtmlIntoMarkdown()
    {
        string readme = string.Join("\n",
            "---",
            "license: apache-2.0",
            "---",
            "<div align=\"center\">",
            "<img src=\"logo.png\" width=\"200\">",
            "</div>",
            "<!-- a comment -->",
            "See <a href=\"https://example.com/docs\">the <b>docs</b></a> first.<br>Then run it.",
            "<img src=\"chart.png\" alt=\"Benchmark chart\">",
            "<details><summary>More</summary>",
            "Fish &amp; chips &lt;3",
            "</details>");
        string cleaned = HfCard.Clean(readme);
        Assert.Equal(
            "See [the docs](https://example.com/docs) first.\nThen run it.\nBenchmark chart\nMore\nFish & chips <3",
            cleaned);
    }

    /// <summary>
    /// A code block's blank lines stay (2026-12-07, review #32); a commented-out block goes with its comment, and a comment closed on its own
    /// line leaves the next fence a code block (review #34).
    /// </summary>
    [Fact]
    public void Clean_ACodeBlocksBlanksStay_ACommentedOutBlockGoesWhole()
    {
        Assert.Contains("x\n\n\ny", HfCard.Clean("a\n```\nx\n\n\ny\n```\nb"));

        string commented = HfCard.Clean("a\n<!--\n```\ncode\n```\n-->\nb");
        Assert.DoesNotContain("code", commented);
        Assert.DoesNotContain("```", commented);
        Assert.Contains("b", commented);

        Assert.Contains("```\n<b>t</b>\n```", HfCard.Clean("<!-- x -->\n```\n<b>t</b>\n```"));
    }

    [Fact]
    public void Clean_BlankRunsBecomeOne()
    {
        Assert.Equal("a\n\nb", HfCard.Clean("a\n\n\n\n<div>\n</div>\n\nb"));
    }

    [Fact]
    public void IsThin_CountsProse_NotImagesOrLinkOnlyLines()
    {
        string thin = "# Model\n![logo](logo.png)\n[Docs](https://example.com)\nShort words.";
        Assert.True(HfCard.IsThin(thin));
        Assert.False(HfCard.IsThin(new string('x', HfCard.ThinChars)));
    }

    [Fact]
    public void Clean_LeavesACodeBlock_Untouched()
    {
        // Review #53: a chat template's tags and comments inside a code block were stripped as HTML.
        string readme = "Intro <b>bold</b>\n```\n<start_of_turn>user\n<!-- kept -->\n&amp; <think>\n```\nAfter <i>it</i>\n~~~~\n<tool_call>\n~~~~";
        string cleaned = HfCard.Clean(readme);
        Assert.Equal("Intro bold\n```\n<start_of_turn>user\n<!-- kept -->\n&amp; <think>\n```\nAfter it\n~~~~\n<tool_call>\n~~~~", cleaned);
    }
}
