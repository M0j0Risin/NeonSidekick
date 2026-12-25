using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace NeonSidekick.Shell;

/// <summary>Whether Windows Firewall holds isolation's <c>hosts</c> to its list now, or why it doesn't (2026-12-24); each but the first refuses the command.</summary>
public enum FirewallState
{
    /// <summary>The rules match the list and Windows Firewall applies them.</summary>
    Match,

    /// <summary>The container's rules are missing, differ from the list or can't be read.</summary>
    RulesDiffer,

    /// <summary>Windows Firewall's service isn't running: its settings still read "on" then.</summary>
    ServiceStopped,

    /// <summary>Windows Firewall is off for a network type.</summary>
    Off,

    /// <summary>Windows Firewall is on but switched off for one of this PC's network connections (its excluded interfaces), where no rule applies.</summary>
    ConnectionExcluded,

    /// <summary>A policy overrides this PC's own firewall rules.</summary>
    PolicyOverrides,

    /// <summary>Another product has taken over the firewall rules.</summary>
    OtherProduct,

    /// <summary>Whether the firewall is in charge couldn't be read.</summary>
    Unreadable,
}

/// <summary>What isolation's <c>hosts</c> reads of Windows Firewall (2026-12-24), none of it needing an administrator; <see cref="WindowsFirewallSystem"/>, a fake in the tests.</summary>
public interface IFirewallSystem
{
    /// <summary>Every local firewall rule in the registry's own text; null when they can't be read.</summary>
    IReadOnlyList<string>? Rules();

    /// <summary>Whether the firewall applies those rules: <see cref="FirewallState.Match"/>, or what stands in the way.</summary>
    FirewallState InCharge();
}

/// <summary>
/// The container's firewall rules judged against the hosts list (2026-12-24, the user's ask: <c>hosts</c>): read before every isolated launch,
/// since anyone with an administrator's prompt can change them in between, and a mismatch refuses the command. Rules outside the container's own
/// group don't count: a block beats any allow, so none of them can widen the list, and counting them would leave a mismatch the pasted command
/// can't clear. Pure over <see cref="IFirewallSystem"/>.
/// </summary>
public static class FirewallRules
{
    /// <summary>The state for <paramref name="hosts"/>, with <paramref name="internet"/> or without, and the container <paramref name="containerId"/>; no container yet (or no reader) has no rules either.</summary>
    public static FirewallState Check(IFirewallSystem? system, string? containerId, string? sid, IReadOnlyList<IsolationHost> hosts, bool internet)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        if (system is null)
        {
            return FirewallState.Unreadable;
        }

        if (system.InCharge() is not FirewallState.Match and var why)
        {
            return why;
        }

        return containerId is not null && sid is not null && system.Rules() is { } rules && Matches(rules, containerId, sid, hosts, internet)
            ? FirewallState.Match
            : FirewallState.RulesDiffer;
    }

    /// <summary>Whether <paramref name="rules"/> hold any in <paramref name="containerId"/>'s group (a deleted profile's, which only an administrator can remove).</summary>
    public static bool AnyOf(IReadOnlyList<string>? rules, string containerId) => rules is not null && InGroup(rules, containerId).Any();

    /// <summary>Whether the group's rules are exactly the wanted ones: each once, in any order and spelling.</summary>
    internal static bool Matches(IReadOnlyList<string> rules, string containerId, string sid, IReadOnlyList<IsolationHost> hosts, bool internet)
    {
        var found = new List<string>();
        foreach (string text in InGroup(rules, containerId))
        {
            if (Read(text, sid) is not { } rule)
            {
                return false;
            }

            found.Add(rule.Key);
        }

        return found.Order(StringComparer.Ordinal).SequenceEqual(IsolationHosts.RulesFor(hosts, internet).Select(rule => rule.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    private static IEnumerable<string> InGroup(IReadOnlyList<string> rules, string containerId)
    {
        string group = "|EmbedCtxt=" + IsolationHosts.Group(containerId) + "|";
        return rules.Where(rule => (rule + "|").Contains(group, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// One rule's registry text (<c>v2.33|Action=Block|Active=TRUE|Dir=Out|…</c>) as a rule of <paramref name="sid"/>'s, or null when it isn't one the
    /// app writes: off, an allow, incoming, another container's, or narrowed by anything (a program, a network type, a local port), known or not.
    /// </summary>
    internal static IsolationRule? Read(string text, string sid)
    {
        ArgumentNullException.ThrowIfNull(text);
        int protocol = 0;
        bool block = false, active = false, outbound = false, mine = false;
        var v4 = new List<(uint First, uint Last)>();
        var v6 = new List<(UInt128 First, UInt128 Last)>();
        var ports = new List<(int First, int Last)>();
        foreach (string field in text.Split('|', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            int equals = field.IndexOf('=', StringComparison.Ordinal);
            string value = equals < 0 ? "" : field[(equals + 1)..];
            switch (equals < 0 ? field : field[..equals])
            {
                case "Action":
                    block = value.Equals("Block", StringComparison.OrdinalIgnoreCase);
                    break;
                case "Active":
                    active = value.Equals("TRUE", StringComparison.OrdinalIgnoreCase);
                    break;
                case "Dir":
                    outbound = value.Equals("Out", StringComparison.OrdinalIgnoreCase);
                    break;
                case "AppPkgId":
                    mine = value.Equals(sid, StringComparison.OrdinalIgnoreCase);
                    break;
                case "Protocol":
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out protocol))
                    {
                        return null;
                    }

                    protocol = protocol == 256 ? 0 : protocol;   // 256 is any, as leaving it out is
                    break;
                case "RA4":
                    if (Span(value, AddressFamily.InterNetwork) is not { } span4)
                    {
                        return null;
                    }

                    v4.Add(((uint)span4.First, (uint)span4.Last));
                    break;
                case "RA6":
                    if (Span(value, AddressFamily.InterNetworkV6) is not { } span6)
                    {
                        return null;
                    }

                    v6.Add(span6);
                    break;
                case "RPort" or "RPort2_10":
                    string[] ends = value.Split('-');
                    if (ends.Length > 2 || !int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out int low)
                        || !int.TryParse(ends[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int high) || high < low)
                    {
                        return null;
                    }

                    ports.Add((low, high));
                    break;
                case "Name" or "Desc" or "EmbedCtxt":
                    break;
                default:
                    return null;
            }
        }

        // No addresses at all would be every address, which is never one of ours; part of IPv6 neither.
        bool allV6 = v6.Count > 0;
        return block && active && outbound && mine && v4.Count > 0 && (!allV6 || WholeV6(v6))
            ? new IsolationRule(protocol, IsolationHosts.Join(v4), allV6, IsolationHosts.JoinPorts(ports))
            : null;
    }

    /// <summary><c>a</c>, <c>a-b</c>, <c>a/prefix</c> or IPv4's <c>a/mask</c> as its first and last address; null for anything else.</summary>
    private static (UInt128 First, UInt128 Last)? Span(string value, AddressFamily family)
    {
        int bits = family == AddressFamily.InterNetwork ? 32 : 128;
        UInt128? Address(string text) => IPAddress.TryParse(text, out var address) && address.AddressFamily == family
            ? address.GetAddressBytes().Aggregate(UInt128.Zero, (sum, b) => (sum << 8) | b)
            : null;

        int dash = value.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            return Address(value[..dash]) is { } from && Address(value[(dash + 1)..]) is { } to && to >= from ? (from, to) : null;
        }

        int slash = value.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return Address(value) is { } one ? (one, one) : null;
        }

        string tail = value[(slash + 1)..];
        if (Address(value[..slash]) is not { } start)
        {
            return null;
        }

        UInt128 host;
        if (int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out int prefix) && prefix <= bits)
        {
            host = prefix == 0 ? (bits == 128 ? UInt128.MaxValue : uint.MaxValue) : (UInt128.One << (bits - prefix)) - 1;
        }
        else if (family == AddressFamily.InterNetwork && Address(tail) is { } mask)
        {
            host = ~(uint)mask;
            if ((host & (host + 1)) != 0)
            {
                return null;   // not a run of ones
            }
        }
        else
        {
            return null;
        }

        return (start & ~host, start | host);
    }

    private static bool WholeV6(List<(UInt128 First, UInt128 Last)> spans)
    {
        UInt128 next = 0;
        foreach (var (first, last) in spans.OrderBy(span => span.First))
        {
            if (first > next)
            {
                return false;
            }

            if (last == UInt128.MaxValue)
            {
                return true;
            }

            next = UInt128.Max(next, last + 1);
        }

        return false;
    }
}
