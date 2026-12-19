using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

/// <summary><see cref="ScanScope"/>'s helper, kept for <c>Saved servers</c>' scan rows when the scan setting was retired (2026-12-11).</summary>
public class ScanScopeTests
{
    [Fact]
    public void IncludesNetwork_IsRemoteOrBoth()
    {
        Assert.False(ScanScopes.IncludesNetwork(ScanScope.Local));
        Assert.True(ScanScopes.IncludesNetwork(ScanScope.Remote));
        Assert.True(ScanScopes.IncludesNetwork(ScanScope.Both));
        Assert.False(ScanScopes.IncludesNetwork(ScanScope.Disabled));
    }
}
