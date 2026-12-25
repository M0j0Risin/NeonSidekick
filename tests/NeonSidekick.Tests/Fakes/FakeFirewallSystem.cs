using System.Globalization;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests.Fakes;

/// <summary><see cref="IFirewallSystem"/> in memory (2026-12-24, isolation's <c>hosts</c>): the rules and who is in charge as set, the reads counted.</summary>
internal sealed class FakeFirewallSystem : IFirewallSystem
{
    /// <summary>The rules as the registry spells them; null for a key that can't be read.</summary>
    public List<string>? Lines { get; set; } = [];

    public FirewallState Charge { get; set; } = FirewallState.Match;

    /// <summary>How many times <see cref="InCharge"/> was asked: once for every check.</summary>
    public int Reads { get; private set; }

    /// <summary>What a check does first: a change made between two launches.</summary>
    public Action? OnRead { get; set; }

    public IReadOnlyList<string>? Rules() => Lines;

    public FirewallState InCharge()
    {
        Reads++;
        OnRead?.Invoke();
        return Charge;
    }

    /// <summary>What an administrator who ran the app's command would leave: the container's group replaced by the list's rules.</summary>
    public void Apply(string containerId, string sid, IReadOnlyList<IsolationHost> hosts, bool internet = false)
    {
        Lines ??= [];
        Lines.RemoveAll(line => line.Contains("|EmbedCtxt=" + IsolationHosts.Group(containerId) + "|", StringComparison.Ordinal));
        Lines.AddRange(IsolationHosts.RulesFor(hosts, internet).Select(rule => Line(rule, containerId, sid)));
    }

    /// <summary>A rule in the registry's own spelling, as Windows wrote the two read on the user's PC.</summary>
    public static string Line(IsolationRule rule, string containerId, string sid) =>
        "v2.33|Action=Block|Active=TRUE|Dir=Out|"
        + (rule.Protocol == 0 ? "" : "Protocol=" + N(rule.Protocol) + "|")
        + string.Concat(rule.Ports.Select(p => "RPort2_10=" + N(p.First) + "-" + N(p.Last) + "|"))
        + string.Concat(rule.Addresses.Select(a => "RA4=" + IsolationHosts.Text(a.First) + (a.First == a.Last ? "" : "-" + IsolationHosts.Text(a.Last)) + "|"))
        + (rule.AllV6 ? "RA6=::/1|RA6=8000::/1|" : "")
        + "Name=NeonSidekick isolation|AppPkgId=" + sid + "|EmbedCtxt=" + IsolationHosts.Group(containerId) + "|";

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
