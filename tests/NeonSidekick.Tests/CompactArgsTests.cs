using NeonSidekick.App;

namespace NeonSidekick.Tests;

/// <summary><c>/compact</c>'s forms (2026-12-09, Item #22, the user's calls): bare, <c>focus &lt;text&gt;</c>, <c>auto [n|off]</c>; anything else its usage.</summary>
public sealed class CompactArgsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Bare_IsACompact_WithNoFocus(string args) => Assert.Equal(new CompactArgs.Run(null), CompactArgs.Parse(args));

    [Theory]
    [InlineData("focus keep the notes", "keep the notes")]
    [InlineData("FOCUS keep the notes", "keep the notes")]
    [InlineData("focus\nkeep the notes", "keep the notes")]            // a line break ends the word, as a space does
    [InlineData("focus keep\nthe notes", "keep\nthe notes")]           // the focus keeps its own line breaks
    public void Focus_IsACompact_WithItsText(string args, string focus) => Assert.Equal(new CompactArgs.Run(focus), CompactArgs.Parse(args));

    [Fact]
    public void Auto_LandsBare_AndSetsWithText()
    {
        Assert.IsType<CompactArgs.AutoLand>(CompactArgs.Parse("auto"));
        Assert.IsType<CompactArgs.AutoLand>(CompactArgs.Parse("Auto "));
        Assert.Equal(new CompactArgs.AutoSet("75"), CompactArgs.Parse("auto 75"));
        Assert.Equal(new CompactArgs.AutoSet("Off"), CompactArgs.Parse("AUTO Off"));
        Assert.Equal(new CompactArgs.AutoSet("tests"), CompactArgs.Parse("auto tests"));   // the menu refuses it, naming the range
        Assert.Equal(new CompactArgs.AutoSet("75"), CompactArgs.Parse("auto\t75"));
    }

    [Theory]
    [InlineData("keep the notes")]   // a plain focus was a focus until 2026-12-09; now an error, so a typo never compacts
    [InlineData("focus")]
    [InlineData("focus   ")]
    [InlineData("prune")]
    [InlineData("summary")]
    [InlineData("autos 75")]
    public void AnythingElse_IsTheUsage(string args)
    {
        Assert.Equal(new CompactArgs.Usage(CompactionText.CompactUsage), CompactArgs.Parse(args));
        Assert.Equal("/compact takes focus <text>, auto <50–99|off>, or nothing.", CompactionText.CompactUsage);
    }
}
