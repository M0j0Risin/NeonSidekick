using NeonSidekick.Files;

namespace NeonSidekick.Tests;

/// <summary>
/// The settings import's path check and capped copy (2026-12-06, <see cref="ArchivePaths"/>, moved from the skill installer's archive when
/// <c>/skills add</c> was retired): a path a Windows folder may hold, and a copy that stops past its limit.
/// </summary>
public class ArchivePathsTests
{
    [Fact]
    public void IsSafePath_RefusesTraversalRootsAndDeviceNames()
    {
        Assert.True(ArchivePaths.IsSafePath("scripts/run.py"));
        Assert.True(ArchivePaths.IsSafePath("CONFIG.md"));
        Assert.False(ArchivePaths.IsSafePath("../x"));
        Assert.False(ArchivePaths.IsSafePath("a/./b"));
        Assert.False(ArchivePaths.IsSafePath("/abs"));
        Assert.False(ArchivePaths.IsSafePath("C:/x"));
        Assert.False(ArchivePaths.IsSafePath("a//b"));
        Assert.False(ArchivePaths.IsSafePath(""));
        Assert.False(ArchivePaths.IsSafePath("s/CON.txt"));
        Assert.False(ArchivePaths.IsSafePath("s/nul"));
        Assert.False(ArchivePaths.IsSafePath("s/trailing."));
        Assert.False(ArchivePaths.IsSafePath("s/trailing "));
        Assert.False(ArchivePaths.IsSafePath("s/a:b"));
    }

    /// <summary>2026-12-08, review fix #123: the console names, COM0/LPT0 and the superscript ports are device names too.</summary>
    [Theory]
    [InlineData("s/CONIN$")]
    [InlineData("s/conout$.txt")]
    [InlineData("COM0")]
    [InlineData("s/lpt0.log")]
    [InlineData("COM¹.txt")]
    [InlineData("s/COM³")]
    [InlineData("LPT²")]
    public void IsSafePath_RefusesTheOtherDeviceNames(string path) => Assert.False(ArchivePaths.IsSafePath(path));

    [Fact]
    public void IsSafePath_KeepsNamesThatOnlyLookLikeThem()
    {
        Assert.True(ArchivePaths.IsSafePath("COM10.txt"));
        Assert.True(ArchivePaths.IsSafePath("s/CONINx"));
        Assert.True(ArchivePaths.IsSafePath("LPT⁴"));
    }

    [Fact]
    public void CopyCapped_CopiesUpToTheLimit_AndRefusesOneBytePast()
    {
        byte[] bytes = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
        using (var output = new MemoryStream())
        {
            Assert.True(ArchivePaths.CopyCapped(new MemoryStream(bytes), output, bytes.Length));
            Assert.Equal(bytes, output.ToArray());
        }

        using var cut = new MemoryStream();
        Assert.False(ArchivePaths.CopyCapped(new MemoryStream(bytes), cut, bytes.Length - 1));
    }
}
