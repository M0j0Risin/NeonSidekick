namespace NeonSidekick.Llm;

/// <summary>
/// Where discovery looks for an LLM server (<see cref="LlmEndpointProbe.DiscoverAllAsync"/>). Since 2026-12-11 (the user's call: no automatic
/// scanning) only <c>Settings › Local › Saved servers</c>' scan rows scan; every connect and <c>/server</c> pass <see cref="Disabled"/>, asking the
/// saved servers alone. The scan setting that picked one (<c>local</c>/<c>lan</c>/<c>both</c>/<c>off</c>) is retired.
/// </summary>
public enum ScanScope
{
    /// <summary>The usual ports on 127.0.0.1 alone.</summary>
    Local,

    /// <summary>The usual ports on every other machine of the local network; this machine skipped.</summary>
    Remote,

    /// <summary>This machine first, then the local network.</summary>
    Both,

    /// <summary>No scan at all: the saved servers (and a server named by hand) alone are asked.</summary>
    Disabled,
}

/// <summary>Helpers over <see cref="ScanScope"/>.</summary>
public static class ScanScopes
{
    /// <summary>Whether <paramref name="scope"/> reaches beyond this machine.</summary>
    public static bool IncludesNetwork(ScanScope scope) => scope is ScanScope.Remote or ScanScope.Both;
}
