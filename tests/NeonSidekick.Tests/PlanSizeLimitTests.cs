using NeonSidekick.Plans;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Plan size limit</c> (2026-12-08, the user's ask and mockup): every string that names the limit spells the one it is given, the setting is
/// clamped where it is read, and a Ralph pass sends a plan whole up to 1.2× it, still a quarter of the window at most. Pure.
/// </summary>
public sealed class PlanSizeLimitTests
{
    [Theory]
    [InlineData(20_000, "20,000")]
    [InlineData(50_000, "50,000")]
    public void EveryString_SpellsTheLimitItIsGiven(int limit, string spelled)
    {
        Assert.Contains("under " + spelled + " characters", PlanText.PlanSizeLine(limit));
        Assert.Equal("Fold what they name in within the " + spelled + " limit: trim restatement to make room.", PlanText.AdvisorFitLine(limit));
        Assert.Contains("over the " + spelled + " limit", PlanText.OverCapResult(limit + 1, limit));
        Assert.Contains("over the " + spelled + " limit", PlanText.OverCapOnDiskSentence(limit + 1, limit));
        Assert.Contains("under the " + spelled + " limit", PlanText.SizeSentence(limit - 1, limit));
        Assert.Contains("over the " + spelled + " limit", PlanText.SizeSentence(limit + 1, limit));
        Assert.Contains("Trimming a plan past " + spelled + " characters", PlanText.GapReviewLines(new PlanGapState(1, 5, PlanReviewer.Model), false, false, limit));
        Assert.Contains(PlanText.AdvisorFitLine(limit), PlanText.GapReviewLines(new PlanGapState(1, 5, PlanReviewer.Advisor), true, false, limit));
        Assert.Contains("the " + spelled + " limit", PlanText.GapPassResult("p.md", 2, 1, bodyChars: 100, sizeLimit: limit));
        Assert.Contains("the " + spelled + " limit", PlanText.CleanPassResult("p.md", 2, 1, 2, bodyChars: 100, sizeLimit: limit));
        Assert.Contains("the " + spelled + " limit", PlanText.CleanHeldResult("p.md", 2, bodyChars: 100, sizeLimit: limit));
    }

    [Fact]
    public void TheDirective_NamesTheLimitItIsGiven()
    {
        var gap = new PlanGapState(1, 5, PlanReviewer.Model);
        string directive = PlanText.Directive("Add a guide", null, 0, null, gap, null, default, null, 50_000);

        Assert.Contains(PlanText.PlanSizeLine(50_000), directive);
        Assert.Contains("Trimming a plan past 50,000 characters", directive);
        Assert.DoesNotContain("20,000", directive);
        Assert.Contains(PlanText.PlanSizeLine(), PlanText.Directive("Add a guide", null, 0, null, gap, null, default, null));   // the shorter overloads: the default
    }

    [Fact]
    public void ThePassMessage_SaysAPlanOverTheLimitItIsGiven()
    {
        Assert.DoesNotContain("on disk at", PlanText.GapPassMessage("p.md", 2, 5, PlanReviewer.Model, 0, null, 30_000, sizeLimit: 50_000));
        Assert.EndsWith(" " + PlanText.OverCapOnDiskSentence(30_000), PlanText.GapPassMessage("p.md", 2, 5, PlanReviewer.Model, 0, null, 30_000));
    }

    [Fact]
    public void SizeLimitOf_ClampsAHandEditedValue()
    {
        Assert.Equal(AppSettingsData.MinPlanSizeLimit, PlanText.SizeLimitOf(new AppSettingsData { PlanSizeLimit = 0 }));
        Assert.Equal(AppSettingsData.MaxPlanSizeLimit, PlanText.SizeLimitOf(new AppSettingsData { PlanSizeLimit = 999_999 }));
        Assert.Equal(30_000, PlanText.SizeLimitOf(new AppSettingsData { PlanSizeLimit = 30_000 }));
        Assert.Equal(PlanText.PlanSizeLimit, PlanText.SizeLimitOf(new AppSettingsData()));
        Assert.Equal(PlanText.PlanSizeLimit, AppSettingsData.DefaultPlanSizeLimit);   // one source
    }

    [Fact]
    public void TheInlineLimit_IsAFifthOverThePlanLimit_AQuarterOfTheWindowAtMost()
    {
        Assert.Equal(24_000, RalphText.InlineLimit(0));
        Assert.Equal(RalphText.InlinePlanChars, RalphText.InlineLimit(0, PlanText.PlanSizeLimit));
        Assert.Equal(48_000, RalphText.InlineLimit(0, 40_000));
        Assert.Equal(48_000, RalphText.InlineLimit(1_000_000, 40_000));
        Assert.Equal(10_000, RalphText.InlineLimit(40_000, 40_000));   // a small window's quarter wins
    }

    [Fact]
    public void APass_SendsAPlanWholeUpToItsLimit()
    {
        const string head = "# Plan\n\n## Steps\n- [ ] Do it\n\n## Context\n\n";
        string body = head + new string('x', 30_000 - head.Length);
        Assert.Equal(30_000, body.Length);

        string raised = RalphText.PassMessage("p.md", body, 1, 1, "Do it", null, 0, 30_000);
        Assert.Contains("The plan:\n\n", raised);
        Assert.DoesNotContain("too long to send whole", raised);

        string standard = RalphText.PassMessage("p.md", body, 1, 1, "Do it", null, 0);
        Assert.Contains("The plan is too long to send whole; its headings:", standard);
    }

    [Fact]
    public void TheBandsWindowLine_ShowsOnlyWhenTheWindowCutsThePass()
    {
        Assert.Equal("On qwen's 32k context, a Ralph pass sends a plan whole only up to 32,768 characters; a longer one is read from its file.",
            PlanText.SizeLimitWindowLine("qwen", 32_768, 80_000));
        Assert.Null(PlanText.SizeLimitWindowLine("qwen", 262_144, 80_000));
        Assert.Null(PlanText.SizeLimitWindowLine("qwen", 0, 80_000));   // the window unknown
        Assert.StartsWith("On a 32k context,", PlanText.SizeLimitWindowLine(null, 32_768, 80_000));
    }
}
