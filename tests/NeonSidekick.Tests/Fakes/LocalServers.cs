using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// This machine's usual ports as saved servers (2026-12-11): what the retired <c>LLM server scan mode</c> <c>local</c> asked on every connect, for
/// the tests written against it. A connect asks the saved servers alone now, and the first that answers wins, so saving all six finds the stub
/// wherever it listens; a picker lists the silent ones as rows to fix, so the picker scripts save only the stub's port (<see cref="At"/>).
/// </summary>
internal static class LocalServers
{
    /// <summary>Every candidate port on 127.0.0.1, in the scan's order.</summary>
    public static List<SelfHostedServer> All => [.. LlmEndpointProbe.CandidateBaseUrls.Select(u => new SelfHostedServer(SelfHostedServers.Spelled(u)))];

    /// <summary>The given ports on 127.0.0.1, in order: the stubs a script listens on, so no silent row joins a picker.</summary>
    public static List<SelfHostedServer> At(params int[] ports) => [.. ports.Select(port => new SelfHostedServer($"http://127.0.0.1:{port}/v1"))];
}
