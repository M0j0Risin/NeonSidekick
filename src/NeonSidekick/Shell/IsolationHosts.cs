using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NeonSidekick.Network;

namespace NeonSidekick.Shell;

/// <summary>
/// One entry of <i>Shell › Isolation hosts</i> (2026-12-24, the user's ask): the addresses it opens, its TCP port (null: everything on them) and
/// the note after it, which is the user's alone: never in a rule, never told to the model.
/// </summary>
public sealed record IsolationHost(uint First, uint Last, int Prefix, int? Port, string Note)
{
    /// <summary>The entry without its note, spelled one way whatever was typed: <c>192.168.1.20:5432</c>, <c>192.168.1.0/24:631</c>.</summary>
    public string Target => IsolationHosts.Text(First)
        + (Prefix < 32 ? "/" + Prefix.ToString(CultureInfo.InvariantCulture) : "")
        + (Port is { } port ? ":" + port.ToString(CultureInfo.InvariantCulture) : "");

    /// <summary>The entry as the setting holds it: the target, then the note.</summary>
    public string Saved => Note.Length == 0 ? Target : Target + " " + Note;

    /// <summary>Whether it opens a TCP connection to <paramref name="address"/> on <paramref name="port"/>.</summary>
    public bool Opens(uint address, int port) => address >= First && address <= Last && (Port is null || Port == port);
}

/// <summary>
/// One block rule (2026-12-24): what it blocks, each list sorted and joined so two spellings of the same rule compare equal
/// (<see cref="Key"/>). <paramref name="Protocol"/> is 0 for all, 6 TCP, 17 UDP; <paramref name="Ports"/> empty for every port;
/// <paramref name="AllV6"/> for the whole of IPv6 too.
/// </summary>
public sealed record IsolationRule(int Protocol, IReadOnlyList<(uint First, uint Last)> Addresses, bool AllV6, IReadOnlyList<(int First, int Last)> Ports)
{
    /// <summary>The rule as text, for comparing.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Protocol}|{string.Join(",", Addresses.Select(a => a.First + "-" + a.Last))}|{AllV6}|{string.Join(",", Ports.Select(p => p.First + "-" + p.Last))}");
}

/// <summary>
/// <i>Shell › Isolation network</i>'s <c>hosts</c> (2026-12-24, the user's ask: open single machines on the local network and nothing else, with no
/// new process in the container): the hosts list read, and the Windows Firewall rules it comes to. A container's LAN capability opens the whole
/// local network; block rules naming the container alone close all of it but the list, and Windows does the blocking whatever program runs. Rules
/// need an administrator to make, so the app writes the PowerShell and the user runs it (<see cref="AdminCommand"/>); reading them back needs none
/// (<see cref="FirewallRules"/>). Private IPv4 addresses only, the user's call: a name's address can change behind a rule. Pure.
/// </summary>
public static class IsolationHosts
{
    /// <summary>TCP's protocol number.</summary>
    public const int Tcp = 6;

    /// <summary>UDP's protocol number.</summary>
    public const int Udp = 17;

    private static readonly (uint First, uint Last)[] Private =
    [
        (0x0A000000, 0x0AFFFFFF),   // 10.0.0.0/8
        (0xAC100000, 0xAC1FFFFF),   // 172.16.0.0/12
        (0xC0A80000, 0xC0A8FFFF),   // 192.168.0.0/16
    ];

    /// <summary>What isn't the internet (2026-12-25): closed under <c>hosts</c> with the internet open too, but for the listed hosts.</summary>
    private static readonly (uint First, uint Last)[] Local =
    [
        (0x00000000, 0x00FFFFFF),   // 0.0.0.0/8
        (0x0A000000, 0x0AFFFFFF),   // 10.0.0.0/8
        (0x64400000, 0x647FFFFF),   // 100.64.0.0/10, a provider's own network and Tailscale's
        (0x7F000000, 0x7FFFFFFF),   // 127.0.0.0/8
        (0xA9FE0000, 0xA9FEFFFF),   // 169.254.0.0/16
        (0xAC100000, 0xAC1FFFFF),   // 172.16.0.0/12
        (0xC0A80000, 0xC0A8FFFF),   // 192.168.0.0/16
        (0xE0000000, 0xFFFFFFFF),   // multicast, reserved and broadcast
    ];

    /// <summary>
    /// One entry read, or the clause saying why it can't be one. <paramref name="own"/> (as one is added, never for a saved one: an address can
    /// move) are this PC's own addresses, which stay closed to a container whatever is listed.
    /// </summary>
    public static (IsolationHost? Host, string? Error) Parse(string? text, IReadOnlyCollection<uint>? own = null)
    {
        string entry = (text ?? "").Trim();
        if (entry.Length == 0)
        {
            return (null, ShellText.HostBlank);
        }

        int blank = entry.IndexOfAny([' ', '\t']);
        string target = blank < 0 ? entry : entry[..blank];
        string note = blank < 0 ? "" : Note(entry[(blank + 1)..]);
        if (target.Contains('[', StringComparison.Ordinal) || target.Count(c => c == ':') > 1)
        {
            return (null, ShellText.HostV6);
        }

        int? port = null;
        int colon = target.IndexOf(':', StringComparison.Ordinal);
        string addresses = colon < 0 ? target : target[..colon];
        if (colon >= 0)
        {
            string word = target[(colon + 1)..];
            if (!int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number is < 1 or > 65535)
            {
                return (null, ShellText.HostBadPort(word));
            }

            port = number;
        }

        int prefix = 32;
        int slash = addresses.IndexOf('/', StringComparison.Ordinal);
        string first = slash < 0 ? addresses : addresses[..slash];
        if (!HostRules.TryParseAddress(first, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return (null, ShellText.HostNotAddress(addresses));
        }

        if (slash >= 0)
        {
            string word = addresses[(slash + 1)..];
            if (word.Length is 0 or > 2 || !word.All(char.IsAsciiDigit) || (prefix = int.Parse(word, NumberStyles.None, CultureInfo.InvariantCulture)) > 32)
            {
                return (null, ShellText.HostNotAddress(addresses));
            }
        }

        uint size = prefix == 0 ? uint.MaxValue : (uint)((1UL << (32 - prefix)) - 1);
        uint low = Number(address) & ~size;
        uint high = low | size;
        if (!Private.Any(block => low >= block.First && high <= block.Last))
        {
            return (null, ShellText.HostNotLocal);
        }

        return low == high && own is not null && own.Contains(low)
            ? (null, ShellText.HostOwn)
            : (new IsolationHost(low, high, prefix, port, note), null);
    }

    /// <summary>
    /// The saved list read whole: the hosts, or the first entry that can't be read and why (<see cref="ShellText.HostUnreadable"/>). One bad entry
    /// refuses the list rather than being dropped, so a hand edit is seen and never quietly changes what is open.
    /// </summary>
    public static (IReadOnlyList<IsolationHost> Hosts, string? Problem) Read(IEnumerable<string?>? saved)
    {
        var hosts = new List<IsolationHost>();
        foreach (string? text in saved ?? [])
        {
            var (host, error) = Parse(text);
            if (host is null)
            {
                return ([], ShellText.HostUnreadable((text ?? "").Trim(), error!));
            }

            hosts.Add(host);
        }

        return (hosts, null);
    }

    /// <summary>
    /// The block rules that leave <paramref name="hosts"/> alone open (none for an empty list: the container then has no network at all). First every
    /// address not listed, IPv6 whole; then, for each set of addresses opened on the same ports, the other TCP ports; and all UDP on every address
    /// opened by port. The addresses are cut where any entry starts or ends, so a host inside a listed range gets the ports of both entries and
    /// neither blocks the other. With <paramref name="internet"/> (2026-12-25, the user's ask) the first rule closes only the <see cref="Local"/>
    /// addresses not listed; IPv6 stays closed whole, since a machine at home can have a public IPv6 address. Never a default: every caller says which.
    /// </summary>
    public static IReadOnlyList<IsolationRule> RulesFor(IReadOnlyList<IsolationHost> hosts, bool internet)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        if (hosts.Count == 0)
        {
            return [];
        }

        const ulong End = 1UL << 32;
        var cuts = new SortedSet<ulong> { 0, End };
        foreach (var (first, last) in hosts.Select(host => (host.First, host.Last)).Concat(internet ? Local : []))
        {
            cuts.Add(first);
            cuts.Add((ulong)last + 1);
        }

        var closed = new List<(uint First, uint Last)>();
        var byPorts = new SortedDictionary<string, (List<(uint First, uint Last)> Addresses, SortedSet<int> Ports)>(StringComparer.Ordinal);
        ulong start = 0;
        foreach (ulong cut in cuts.Skip(1))
        {
            var span = ((uint)start, (uint)(cut - 1));
            var covering = hosts.Where(host => host.First <= span.Item1 && host.Last >= span.Item2).ToList();
            start = cut;
            if (covering.Count == 0)
            {
                if (!internet || Local.Any(range => range.First <= span.Item1 && range.Last >= span.Item2))
                {
                    closed.Add(span);
                }
            }
            else if (covering.All(host => host.Port is not null))
            {
                var ports = new SortedSet<int>(covering.Select(host => host.Port!.Value));
                string key = string.Join(",", ports.Select(port => port.ToString("D5", CultureInfo.InvariantCulture)));
                if (!byPorts.TryGetValue(key, out var group))
                {
                    byPorts[key] = group = ([], ports);
                }

                group.Addresses.Add(span);
            }
        }

        var rules = new List<IsolationRule> { new(0, Join(closed), true, []) };
        foreach (var (addresses, ports) in byPorts.Values)
        {
            rules.Add(new IsolationRule(Tcp, Join(addresses), false, OtherPorts(ports)));
        }

        if (byPorts.Count > 0)
        {
            rules.Add(new IsolationRule(Udp, Join(byPorts.Values.SelectMany(group => group.Addresses)), false, []));
        }

        return rules;
    }

    /// <summary>The firewall group a container's rules are in: how they are found again, and replaced or removed together. Pinned.</summary>
    public static string Group(string containerId) => "NeonSidekick isolation " + containerId;

    /// <summary>
    /// The PowerShell an administrator runs to set <see cref="RulesFor"/>'s rules for the container <paramref name="sid"/>, one line. The group's old
    /// rules are taken first, the new ones added, and only then are the old removed, so nothing is open in between; an add that fails stops the
    /// block with the old ones in place. Only numbers the app worked out itself go in, never a note. <c>ErrorAction</c> rides each call: the
    /// firewall cmdlets are a module's and don't see a preference set out here.
    /// </summary>
    public static string AdminCommand(string containerId, string sid, IReadOnlyList<IsolationHost> hosts, bool internet)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        var text = new StringBuilder()
            .Append("& { $g = '").Append(Group(containerId)).Append("'; $old = @(Get-NetFirewallRule -Group $g -ErrorAction SilentlyContinue); ")
            .Append("$r = @{ Group = $g; Direction = 'Outbound'; Action = 'Block'; Package = '").Append(sid).Append("'; ErrorAction = 'Stop' }; ");
        foreach (var rule in RulesFor(hosts, internet))
        {
            string name = rule.Protocol switch { Tcp => "other TCP ports", Udp => "UDP", _ => "other addresses" };
            var addresses = rule.Addresses.Select(a => a.First == a.Last ? Text(a.First) : Text(a.First) + "-" + Text(a.Last)).Concat(rule.AllV6 ? ["::/1", "8000::/1"] : []);
            text.Append("New-NetFirewallRule @r -DisplayName 'NeonSidekick isolation: ").Append(name).Append("' -RemoteAddress ").Append(Quoted(addresses));
            if (rule.Protocol != 0)
            {
                text.Append(rule.Protocol == Tcp ? " -Protocol TCP" : " -Protocol UDP");
            }

            if (rule.Ports.Count > 0)
            {
                text.Append(" -RemotePort ").Append(Quoted(rule.Ports.Select(p => p.First == p.Last ? N(p.First) : N(p.First) + "-" + N(p.Last))));
            }

            text.Append(" | Out-Null; ");
        }

        return text.Append("$old | Remove-NetFirewallRule -ErrorAction Stop; 'The isolation firewall rules are set.' }").ToString();
    }

    /// <summary>The line that takes a container's rules out, for an administrator too.</summary>
    public static string RemoveCommand(string containerId) => "Remove-NetFirewallRule -Group '" + Group(containerId) + "'";

    /// <summary><paramref name="address"/> as a number, its first byte the highest.</summary>
    public static uint Number(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());
    }

    /// <summary>The dotted form of <paramref name="address"/>.</summary>
    public static string Text(uint address) =>
        string.Create(CultureInfo.InvariantCulture, $"{address >> 24}.{(address >> 16) & 255}.{(address >> 8) & 255}.{address & 255}");

    /// <summary>The spans sorted, the ones that touch or overlap joined.</summary>
    internal static IReadOnlyList<(uint First, uint Last)> Join(IEnumerable<(uint First, uint Last)> spans)
    {
        var joined = new List<(uint First, uint Last)>();
        foreach (var (first, last) in spans.OrderBy(span => span.First).ThenBy(span => span.Last))
        {
            if (joined.Count > 0 && (ulong)joined[^1].Last + 1 >= first)
            {
                joined[^1] = (joined[^1].First, Math.Max(joined[^1].Last, last));
            }
            else
            {
                joined.Add((first, last));
            }
        }

        return joined;
    }

    /// <summary><see cref="Join(IEnumerable{ValueTuple{uint, uint}})"/> for ports.</summary>
    internal static IReadOnlyList<(int First, int Last)> JoinPorts(IEnumerable<(int First, int Last)> spans) =>
        [.. Join(spans.Select(span => ((uint)span.First, (uint)span.Last))).Select(span => ((int)span.First, (int)span.Last))];

    /// <summary>Every port from 1 to 65535 but <paramref name="open"/>.</summary>
    private static IReadOnlyList<(int First, int Last)> OtherPorts(SortedSet<int> open)
    {
        var others = new List<(int First, int Last)>();
        int next = 1;
        foreach (int port in open)
        {
            if (port > next)
            {
                others.Add((next, port - 1));
            }

            next = port + 1;
        }

        if (next <= 65535)
        {
            others.Add((next, 65535));
        }

        return others;
    }

    /// <summary>A note as one plain line.</summary>
    private static string Note(string text) => new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();

    private static string Quoted(IEnumerable<string> values) => string.Join(",", values.Select(value => "'" + value + "'"));

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
