using NeonSidekick.App;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

public class MidTurnUsageModeTests
{
    [Theory]
    [InlineData("estimate", MidTurnUsage.Estimate)]
    [InlineData(" Last-Known ", MidTurnUsage.LastKnown)]
    [InlineData("live", MidTurnUsage.Estimate)]   // a hand-edited word: the default (estimate again since 2026-11-30)
    public void Resolve_ReadsTheSavedWord(string saved, MidTurnUsage mode)
    {
        Assert.Equal(mode, MidTurnUsageMode.Resolve(new AppSettingsData { LlmMidTurnUsage = saved }));
        Assert.Equal("estimate", new AppSettingsData().LlmMidTurnUsage);   // the fresh profile's (2026-11-30, the user's call)
        Assert.All(MidTurnUsageMode.Names, name => Assert.NotEmpty(MidTurnUsageMode.Describe(name)));
    }

    /// <summary>The string default and the enum default agree.</summary>
    [Fact]
    public void TheTwoDefaults_Agree()
    {
        Assert.True(MidTurnUsageMode.TryParse(MidTurnUsageMode.Default, out var parsed));
        Assert.Equal(MidTurnUsageMode.DefaultMode, parsed);
    }
}
