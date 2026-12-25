using System.Net;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <i>Isolation network</i>'s <c>hosts</c> (2026-12-24): the hosts list read, the block rules it comes to, the PowerShell that sets them, and
/// <see cref="FirewallRules"/> judging what Windows wrote. All pure.
/// </summary>
public sealed class IsolationHostsTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private const string Sid = "S-1-15-2-3194277964-1175986678-2844397134-2130232910-3000372902-2374232582-1427679744";

    private static uint At(string address) => IsolationHosts.Number(IPAddress.Parse(address));

    private static IReadOnlyList<IsolationHost> Hosts(params string[] entries)
    {
        var (hosts, problem) = IsolationHosts.Read(entries);
        Assert.Null(problem);
        return hosts;
    }

    // ── The entries ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("192.168.1.20", "192.168.1.20", "")]
    [InlineData("192.168.1.20:5432 Postgres on the NAS", "192.168.1.20:5432", "Postgres on the NAS")]
    [InlineData("  10.0.0.5:1\t note  ", "10.0.0.5:1", "note")]
    [InlineData("172.16.0.1:65535", "172.16.0.1:65535", "")]
    [InlineData("192.168.1.0/24:631 printers", "192.168.1.0/24:631", "printers")]
    [InlineData("192.168.1.77/24", "192.168.1.0/24", "")]
    [InlineData("192.168.1.20/32:80", "192.168.1.20:80", "")]
    [InlineData("10.0.0.0/8", "10.0.0.0/8", "")]
    public void AnEntry_ReadsToItsTargetAndNote(string text, string target, string note)
    {
        var (host, error) = IsolationHosts.Parse(text);

        Assert.Null(error);
        Assert.Equal((target, note), (host!.Target, host.Note));
        Assert.Equal(host, IsolationHosts.Parse(host.Saved).Host);
    }

    [Fact]
    public void AnEntryThatCantBeOne_SaysWhy()
    {
        static string? Why(string? text) => IsolationHosts.Parse(text).Error;

        Assert.Equal(ShellText.HostBlank, Why("  "));
        Assert.Equal(ShellText.HostBlank, Why(null));
        Assert.Equal(ShellText.HostNotAddress("nas"), Why("nas:80"));
        Assert.Equal(ShellText.HostNotAddress("nas.local"), Why("nas.local"));
        Assert.Equal(ShellText.HostNotAddress("192.168.1"), Why("192.168.1"));
        Assert.Equal(ShellText.HostNotAddress("192.168.1.0/33"), Why("192.168.1.0/33"));
        Assert.Equal(ShellText.HostNotAddress("192.168.1.0/"), Why("192.168.1.0/"));
        Assert.Equal(ShellText.HostNotAddress(""), Why(":80"));
        Assert.Equal(ShellText.HostV6, Why("fe80::1"));
        Assert.Equal(ShellText.HostV6, Why("[fd00::1]:80"));
        Assert.Equal(ShellText.HostBadPort("0"), Why("192.168.1.1:0"));
        Assert.Equal(ShellText.HostBadPort("65536"), Why("192.168.1.1:65536"));
        Assert.Equal(ShellText.HostBadPort("http"), Why("192.168.1.1:http"));
        Assert.Equal(ShellText.HostBadPort("99999999999"), Why("192.168.1.1:99999999999"));
        Assert.Equal(ShellText.HostBadPort(""), Why("192.168.1.1:"));
        foreach (string outside in new[] { "8.8.8.8", "127.0.0.1", "169.254.1.1", "100.64.0.1", "224.0.0.1", "172.15.255.255", "172.32.0.1", "192.168.0.0/15", "0.0.0.0/0", "10.0.0.0/7" })
        {
            Assert.Equal(ShellText.HostNotLocal, Why(outside));
        }
    }

    /// <summary>This PC's address stays closed to a container whatever is listed; a range around it is fine, and a saved entry is never judged by it.</summary>
    [Fact]
    public void ThisPcsOwnAddress_IsRefusedAsItIsAdded()
    {
        uint[] own = [At("192.168.1.10")];

        Assert.Equal(ShellText.HostOwn, IsolationHosts.Parse("192.168.1.10:80", own).Error);
        Assert.Null(IsolationHosts.Parse("192.168.1.0/24", own).Error);
        Assert.Null(IsolationHosts.Parse("192.168.1.10:80").Error);
    }

    [Fact]
    public void ASavedListWithABadEntry_IsRefusedWhole_NamingIt()
    {
        var (hosts, problem) = IsolationHosts.Read(["192.168.1.20", "nas:80", "10.0.0.1"]);

        Assert.Empty(hosts);
        Assert.Equal(ShellText.HostUnreadable("nas:80", ShellText.HostNotAddress("nas")), problem);
        Assert.Equal((0, null), (IsolationHosts.Read(null).Hosts.Count, IsolationHosts.Read(null).Problem));
    }

    // ── The rules ────────────────────────────────────────────────────────────

    private static string Show(IsolationRule rule) =>
        rule.Protocol + " " + string.Join(",", rule.Addresses.Select(a => IsolationHosts.Text(a.First) + "-" + IsolationHosts.Text(a.Last))) + (rule.AllV6 ? " v6" : "")
        + (rule.Ports.Count == 0 ? "" : " " + string.Join(",", rule.Ports.Select(p => p.First + "-" + p.Last)));

    [Fact]
    public void NoHosts_NoRules() => Assert.Empty(IsolationHosts.RulesFor([], false));

    [Fact]
    public void AHostWithoutAPort_ClosesEveryOtherAddress() =>
        Assert.Equal(["0 0.0.0.0-192.168.1.19,192.168.1.21-255.255.255.255 v6"], IsolationHosts.RulesFor(Hosts("192.168.1.20"), false).Select(Show));

    [Fact]
    public void AHostWithAPort_ClosesItsOtherPortsAndUdp() =>
        Assert.Equal(
            ["0 0.0.0.0-192.168.1.0,192.168.1.2-255.255.255.255 v6", "6 192.168.1.1-192.168.1.1 1-442,444-65535", "17 192.168.1.1-192.168.1.1"],
            IsolationHosts.RulesFor(Hosts("192.168.1.1:443"), false).Select(Show));

    [Fact]
    public void TheFirstAndLastPort_LeaveNoEmptySpan()
    {
        Assert.Equal("6 10.0.0.1-10.0.0.1 2-65535", Show(IsolationHosts.RulesFor(Hosts("10.0.0.1:1"), false)[1]));
        Assert.Equal("6 10.0.0.1-10.0.0.1 1-65534", Show(IsolationHosts.RulesFor(Hosts("10.0.0.1:65535"), false)[1]));
    }

    /// <summary>A host inside a listed range gets both entries' ports, and neither entry's rule blocks the other's.</summary>
    [Fact]
    public void AHostInsideARange_OpensBoth()
    {
        var rules = IsolationHosts.RulesFor(Hosts("192.168.1.0/24:631", "192.168.1.20:5432"), false);

        Assert.Equal(
            [
                "0 0.0.0.0-192.168.0.255,192.168.2.0-255.255.255.255 v6",
                "6 192.168.1.0-192.168.1.19,192.168.1.21-192.168.1.255 1-630,632-65535",
                "6 192.168.1.20-192.168.1.20 1-630,632-5431,5433-65535",
                "17 192.168.1.0-192.168.1.255",
            ],
            rules.Select(Show));
    }

    [Fact]
    public void AWholeHostInsideARange_IsBlockedByNoRule()
    {
        var rules = IsolationHosts.RulesFor(Hosts("192.168.1.0/24:631", "192.168.1.20"), false);

        uint open = At("192.168.1.20");
        Assert.DoesNotContain(rules, rule => rule.Addresses.Any(a => a.First <= open && a.Last >= open));
    }

    /// <summary>Every address and port tried: a rule blocks it exactly when no entry opens it.</summary>
    [Fact]
    public void TheRules_BlockExactlyWhatNoEntryOpens()
    {
        var hosts = Hosts("192.168.1.0/28:80", "192.168.1.4:443", "192.168.1.8/30:22", "192.168.1.9", "10.0.0.0/8:53");
        var rules = IsolationHosts.RulesFor(hosts, false);
        uint[] addresses = [0, At("9.255.255.255"), At("10.0.0.0"), At("10.255.255.255"), At("11.0.0.0"), uint.MaxValue, .. Enumerable.Range(0, 18).Select(i => At("192.168.1.0") + (uint)i - 1)];
        foreach (uint address in addresses)
        {
            foreach (int port in new[] { 1, 21, 22, 23, 53, 80, 443, 65535 })
            {
                bool blocked = rules.Any(rule => rule.Protocol is 0 or IsolationHosts.Tcp && rule.Addresses.Any(a => a.First <= address && a.Last >= address)
                    && (rule.Ports.Count == 0 || rule.Ports.Any(p => p.First <= port && p.Last >= port)));
                Assert.True(blocked != hosts.Any(host => host.Opens(address, port)), IsolationHosts.Text(address) + ":" + port);
            }
        }
    }

    // ── With the internet too (2026-12-25) ───────────────────────────────────

    private const string LocalButTheListed = "0 0.0.0.0-0.255.255.255,10.0.0.0-10.255.255.255,100.64.0.0-100.127.255.255,127.0.0.0-127.255.255.255,169.254.0.0-169.254.255.255,172.16.0.0-172.31.255.255,";

    [Fact]
    public void WithTheInternet_OnlyTheRestOfTheLocalNetworkIsClosed()
    {
        Assert.Empty(IsolationHosts.RulesFor([], true));
        Assert.Equal([LocalButTheListed + "192.168.0.0-192.168.1.19,192.168.1.21-192.168.255.255,224.0.0.0-255.255.255.255 v6"],
            IsolationHosts.RulesFor(Hosts("192.168.1.20"), true).Select(Show));
        Assert.Equal(
            [LocalButTheListed + "192.168.0.0-192.168.0.255,192.168.2.0-192.168.255.255,224.0.0.0-255.255.255.255 v6", "6 192.168.1.0-192.168.1.255 1-630,632-65535", "17 192.168.1.0-192.168.1.255"],
            IsolationHosts.RulesFor(Hosts("192.168.1.0/24:631"), true).Select(Show));
        Assert.DoesNotContain("10.0.0.0", Show(IsolationHosts.RulesFor(Hosts("10.0.0.0/8"), true)[0]), StringComparison.Ordinal);   // a whole block listed leaves nothing of it to close
    }

    /// <summary>Every edge of what isn't the internet, and the internet's own addresses beside them, over entries that overlap; the ports' rules are the same in both states.</summary>
    [Fact]
    public void WithTheInternet_TheRulesBlockExactlyTheUnlistedLocalAddresses()
    {
        var hosts = Hosts("192.168.1.0/28:80", "192.168.1.4:443", "192.168.1.8/30:22", "192.168.1.9", "10.0.0.0/8:53", "172.31.255.255");
        var rules = IsolationHosts.RulesFor(hosts, true);
        string[] local = ["0.0.0.0", "0.255.255.255", "10.0.0.0", "10.255.255.255", "100.64.0.0", "100.127.255.255", "127.0.0.0", "127.255.255.255", "169.254.0.0", "169.254.255.255",
            "172.16.0.0", "172.31.255.255", "192.168.0.0", "192.168.255.255", "224.0.0.0", "239.255.255.250", "255.255.255.255"];
        string[] internet = ["1.0.0.0", "1.1.1.1", "9.255.255.255", "11.0.0.0", "100.63.255.255", "100.128.0.0", "126.255.255.255", "128.0.0.0", "169.253.255.255", "169.255.0.0", "172.15.255.255", "172.32.0.0",
            "192.167.255.255", "192.169.0.0", "223.255.255.255"];
        bool Blocked(uint address, int port) => rules.Any(rule => rule.Protocol is 0 or IsolationHosts.Tcp && rule.Addresses.Any(a => a.First <= address && a.Last >= address)
            && (rule.Ports.Count == 0 || rule.Ports.Any(p => p.First <= port && p.Last >= port)));

        foreach (int port in new[] { 1, 22, 53, 80, 443, 65535 })
        {
            Assert.All(internet, address => Assert.False(Blocked(At(address), port), address));
            Assert.All(local.Select(At).Concat(Enumerable.Range(0, 18).Select(i => At("192.168.1.0") + (uint)i - 1)),
                address => Assert.True(Blocked(address, port) != hosts.Any(host => host.Opens(address, port)), IsolationHosts.Text(address) + ":" + port));
        }

        Assert.True(rules[0].AllV6);
        Assert.Equal(IsolationHosts.RulesFor(hosts, false).Skip(1).Select(rule => rule.Key), rules.Skip(1).Select(rule => rule.Key));
    }

    /// <summary>Set for one state, the rules are out of date for the other, so a flip refuses commands until an administrator sets them again.</summary>
    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("192.168.1.0/24:631", "192.168.1.20:5432")]
    [InlineData("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")]
    public void AFlip_IsAMismatch_BothWays(params string[] entries)
    {
        var hosts = Hosts(entries);
        var firewall = new FakeFirewallSystem();
        foreach (bool internet in new[] { true, false })
        {
            firewall.Apply(Id, Sid, hosts, internet);
            Assert.Equal(FirewallState.Match, FirewallRules.Check(firewall, Id, Sid, hosts, internet));
            Assert.Equal(FirewallState.RulesDiffer, FirewallRules.Check(firewall, Id, Sid, hosts, !internet));
        }
    }

    // ── The PowerShell ───────────────────────────────────────────────────────

    /// <summary>The old rules are read first and removed last, so nothing is open in between; a note never goes in.</summary>
    [Fact]
    public void TheAdminCommand_AddsBeforeItRemoves_AndNeverHoldsANote()
    {
        string command = IsolationHosts.AdminCommand(Id, Sid, Hosts("192.168.1.1:443 '; Remove-Item C:\\ #"), false);

        int old = command.IndexOf("$old = @(Get-NetFirewallRule -Group $g", StringComparison.Ordinal);
        int lastAdd = command.LastIndexOf("New-NetFirewallRule", StringComparison.Ordinal);
        int remove = command.IndexOf("$old | Remove-NetFirewallRule", StringComparison.Ordinal);
        Assert.True(old > 0 && lastAdd > old && remove > lastAdd, command);
        Assert.Equal(3, command.Split("New-NetFirewallRule").Length - 1);
        Assert.DoesNotContain("Remove-Item", command, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', command);
        Assert.Contains("$g = 'NeonSidekick isolation " + Id + "'", command, StringComparison.Ordinal);
        Assert.Contains("Package = '" + Sid + "'", command, StringComparison.Ordinal);
        Assert.Contains("-RemoteAddress '192.168.1.1' -Protocol TCP -RemotePort '1-442','444-65535'", command, StringComparison.Ordinal);
        Assert.Contains("-RemoteAddress '192.168.1.1' -Protocol UDP", command, StringComparison.Ordinal);
        Assert.Contains("-RemoteAddress '0.0.0.0-192.168.1.0','192.168.1.2-255.255.255.255','::/1','8000::/1'", command, StringComparison.Ordinal);
        Assert.Equal("Remove-NetFirewallRule -Group 'NeonSidekick isolation " + Id + "'", IsolationHosts.RemoveCommand(Id));
    }

    /// <summary>
    /// The start an administrator approves (2026-12-25), as data: Windows' own PowerShell by its full path, readable text in an ordinary window, modules
    /// from Windows' folder alone, and nothing in either line that could end the quoted argument early.
    /// </summary>
    [Fact]
    public void TheElevatedStart_IsReadable_AndLoadsOnlyWindowsModules()
    {
        string add = IsolationHosts.AdminCommand(Id, Sid, Hosts("192.168.1.1:443 \"quoted\" note", "10.0.0.0/8:53"), true);
        Assert.Contains("'224.0.0.0-255.255.255.255','::/1','8000::/1'", add, StringComparison.Ordinal);
        foreach (string command in new[] { add, IsolationHosts.RemoveCommand(Id) })
        {
            var start = ElevatedPowerShell.StartInfo(command);

            Assert.Equal(ShellContainment.WindowsPowerShellPath(), start.FileName);
            Assert.Equal(("runas", true, false), (start.Verb, start.UseShellExecute, start.CreateNoWindow));
            Assert.Equal(System.Diagnostics.ProcessWindowStyle.Normal, start.WindowStyle);
            Assert.Equal("-NoProfile -Command \"$env:PSModulePath = $PSHOME + '\\Modules'; " + command + "\"", start.Arguments);
            Assert.Equal(2, start.Arguments.Count(c => c == '"'));
        }

        Assert.Throws<ArgumentException>(() => ElevatedPowerShell.StartInfo("a \" b"));
        Assert.Throws<ArgumentException>(() => ElevatedPowerShell.StartInfo(" "));
    }

    // ── Reading Windows' rules back ──────────────────────────────────────────

    /// <summary>The two rules as Windows wrote them on the user's PC, 2026-12-24, their test group replaced by the app's.</summary>
    private static readonly string[] Real =
    [
        "v2.33|Action=Block|Active=TRUE|Dir=Out|RA4=0.0.0.0-192.168.1.0|RA4=192.168.1.2-255.255.255.255|RA6=::/1|RA6=8000::/1|Name=Neon test: other addresses|AppPkgId=" + Sid + "|EmbedCtxt=NeonSidekick isolation " + Id + "|",
        "v2.33|Action=Block|Active=TRUE|Dir=Out|Protocol=6|RPort2_10=1-442|RPort2_10=444-65535|RA4=192.168.1.1|Name=Neon test: other TCP ports|AppPkgId=" + Sid + "|EmbedCtxt=NeonSidekick isolation " + Id + "|",
    ];

    private static readonly string Udp = "v2.33|Action=Block|Active=TRUE|Dir=Out|Protocol=17|RA4=192.168.1.1|Name=x|AppPkgId=" + Sid + "|EmbedCtxt=NeonSidekick isolation " + Id + "|";

    private static bool Matches(params string[] rules) => FirewallRules.Matches(rules, Id, Sid, Hosts("192.168.1.1:443"), false);

    [Fact]
    public void WindowsOwnSpelling_Matches()
    {
        var wanted = IsolationHosts.RulesFor(Hosts("192.168.1.1:443"), false);
        Assert.Equal(wanted.Take(2).Select(rule => rule.Key), Real.Select(line => FirewallRules.Read(line, Sid)!.Key));
        Assert.True(Matches(Udp, Real[1], Real[0]));
        // Other spellings of the same rules: a mask, a prefix, ::/0, any protocol said, single ports.
        Assert.True(Matches(Real[0].Replace("RA6=::/1|RA6=8000::/1", "RA6=::/0", StringComparison.Ordinal).Replace("Dir=Out|", "Dir=Out|Protocol=256|", StringComparison.Ordinal),
            Real[1].Replace("RA4=192.168.1.1|", "RA4=192.168.1.1/255.255.255.255|", StringComparison.Ordinal), Udp.Replace("RA4=192.168.1.1|", "RA4=192.168.1.1/32|", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnyOtherSetInTheGroup_DoesNot()
    {
        string Change(string from, string to)
        {
            Assert.Contains(from, Real[1], StringComparison.Ordinal);
            return Real[1].Replace(from, to, StringComparison.Ordinal);
        }

        Assert.False(Matches());                                 // none
        Assert.False(Matches(Real[0], Real[1]));                 // the UDP one missing
        Assert.False(Matches(Real[0], Real[1], Udp, Udp));       // one twice
        Assert.False(Matches(Real[0], Real[1], Udp, Udp.Replace("192.168.1.1|", "192.168.1.9|", StringComparison.Ordinal)));
        foreach (string changed in new[]
        {
            Change("Action=Block", "Action=Allow"),
            Change("Active=TRUE", "Active=FALSE"),
            Change("Dir=Out", "Dir=In"),
            Change("RA4=192.168.1.1|", "RA4=192.168.1.2|"),
            Change("RA4=192.168.1.1|", ""),
            Change("RPort2_10=1-442", "RPort2_10=1-441"),
            Change("RPort2_10=1-442", "RPort2_10=soon"),
            Change("Protocol=6", "Protocol=17"),
            Change(Sid, Sid + "1"),
            Change("Name=", "App=C:\\curl.exe|Name="),
            Change("Name=", "Profile=Private|Name="),
            Change("Name=", "LPort=5000|Name="),
        })
        {
            Assert.False(Matches(Real[0], changed, Udp), changed);
        }

        Assert.False(Matches(Real[0].Replace("RA6=8000::/1|", "", StringComparison.Ordinal), Real[1], Udp));   // half of IPv6
        Assert.False(Matches(Real[0].Replace("RA6=::/1|RA6=8000::/1|", "", StringComparison.Ordinal), Real[1], Udp));
    }

    /// <summary>A rule outside the group can't widen the list (a block beats any allow), so it never counts.</summary>
    [Fact]
    public void RulesOutsideTheGroup_AreIgnored()
    {
        string other = Real[1].Replace("Action=Block", "Action=Allow", StringComparison.Ordinal).Replace("isolation " + Id, "isolation ffff", StringComparison.Ordinal);

        Assert.True(Matches([.. Real, Udp, other, "v2.33|Action=Allow|Active=TRUE|Dir=Out|Name=Someone's|", "garbage"]));
        Assert.True(FirewallRules.AnyOf([other, Real[0]], Id));
        Assert.False(FirewallRules.AnyOf([other], Id));
        Assert.False(FirewallRules.AnyOf(null, Id));
    }

    [Fact]
    public void TheCheck_SaysWhatStandsInTheWay()
    {
        var hosts = Hosts("192.168.1.1:443");
        var firewall = new FakeFirewallSystem();
        firewall.Apply(Id, Sid, hosts);

        Assert.Equal(FirewallState.Match, FirewallRules.Check(firewall, Id, Sid, hosts, false));
        Assert.Equal(FirewallState.RulesDiffer, FirewallRules.Check(firewall, Id, Sid, Hosts("192.168.1.1:80"), false));
        Assert.Equal(FirewallState.RulesDiffer, FirewallRules.Check(firewall, null, null, hosts, false));
        Assert.Equal(FirewallState.Unreadable, FirewallRules.Check(null, Id, Sid, hosts, false));
        foreach (var state in Enum.GetValues<FirewallState>().Where(state => state != FirewallState.Match))
        {
            firewall.Charge = state;
            Assert.Equal(state, FirewallRules.Check(firewall, Id, Sid, hosts, false));
            Assert.StartsWith("Error: ", ShellText.IsolationFirewallRefusal(state), StringComparison.Ordinal);
            Assert.Contains(state == FirewallState.RulesDiffer ? "/shell isolation hosts" : "/shell isolation network", ShellText.IsolationFirewallRefusal(state), StringComparison.Ordinal);
        }

        firewall.Charge = FirewallState.Match;
        firewall.Lines = null;
        Assert.Equal(FirewallState.RulesDiffer, FirewallRules.Check(firewall, Id, Sid, hosts, false));
    }
}
