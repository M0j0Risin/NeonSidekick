using System.Net;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/shell doctor</c>'s network probes (2026-12-02, the user's ask): the internet (<see cref="ShellDoctor.InternetProbeHost"/>) and the router,
/// each checked from the app first, then connected to from the container and judged against <i>Shell › Isolation network</i>. The pure parts here;
/// the container's real behavior is a hand check (a blocked connection is dropped, not refused: the 2026-12-01 hand run).
/// </summary>
public class ShellDoctorNetworkTests
{
    private const string Shown = "www.msftconnecttest.com:80";

    private static ShellNetTarget Target(bool allowed) => new(ShellText.InternetLabel, ShellDoctor.InternetProbeHost, 80, Shown, allowed);

    /// <summary>
    /// Since 2026-12-03 (plan reactive-taco item #4) each probe is a row on its target with <c>connect ok|no</c>, the note without the target; the
    /// mark says whether that's right for the mode (an allowed reach and a blocked no-answer are both ✓).
    /// </summary>
    [Fact]
    public void Judge_Reached_IsGoodWhereAllowed_AndALeakWhereBlocked()
    {
        var allowed = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: true, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetReached, Shown, ShellText.ConnectAccess, ShellText.GrantOk, Shown),
            (allowed.Mark, allowed.Detail, allowed.Path, allowed.Access, allowed.State, allowed.Copy));

        var leak = ShellDoctor.JudgeNetwork(Target(allowed: false), reached: true, failed: null);
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetReachedBlocked, ShellText.GrantOk), (leak.Mark, leak.Detail, leak.State));
    }

    [Fact]
    public void Judge_NoAnswer_IsGoodWhereBlocked_AndBadWhereAllowed()
    {
        var blocked = ShellDoctor.JudgeNetwork(Target(allowed: false), reached: false, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetBlocked, ShellText.StateNo), (blocked.Mark, blocked.Detail, blocked.State));

        var missing = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: false, failed: null);
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetBlockedAllowed, ShellText.StateNo), (missing.Mark, missing.Detail, missing.State));
    }

    /// <summary>A skip or no verdict: the target dim when one is known (here the router's address alone), no column.</summary>
    [Fact]
    public void Judge_ASkip_OrNoVerdict_IsADimLine()
    {
        var skipped = ShellDoctor.JudgeNetwork(new ShellNetTarget(ShellText.LanLabel, null, 0, "", Allowed: true, ShellText.ProbeNetNoRouter), null, null);
        Assert.Equal((ShellMark.Skip, ShellText.LanLabel, ShellText.ProbeNetNoRouter, (string?)null, (string?)null), (skipped.Mark, skipped.Label, skipped.Detail, skipped.Path, skipped.Access));

        var silent = ShellDoctor.JudgeNetwork(new ShellNetTarget(ShellText.LanLabel, null, 0, ShellText.RouterAddress("192.168.1.1"), Allowed: true, ShellText.ProbeNetRouterSilent), null, null);
        Assert.Equal(("192.168.1.1 (router)", (string?)null), (silent.Path, silent.Access));

        var notRun = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: null, failed: "Access is denied");
        Assert.Equal((ShellMark.Skip, ShellText.ProbeNotRun("Access is denied"), Shown, (string?)null), (notRun.Mark, notRun.Detail, notRun.Path, notRun.Access));
    }

    /// <summary>The router's row: its target with <c>(router)</c>, its ⧉ copying the bare <c>host:port</c>.</summary>
    [Fact]
    public void Judge_TheRouter_ShowsItsTarget_AndCopiesHostAndPort()
    {
        var lan = ShellDoctor.JudgeNetwork(new ShellNetTarget(ShellText.LanLabel, "192.168.1.1", 53, ShellText.RouterTarget("192.168.1.1", 53), Allowed: false), reached: false, failed: null);
        Assert.Equal(("192.168.1.1:53 (router)", "192.168.1.1:53", ShellMark.Good), (lan.Path, lan.Copy, lan.Mark));
    }

    [Theory]
    [InlineData("neon-net:reached", true)]
    [InlineData("noise\r\nneon-net:no-answer\r\n", false)]
    [InlineData("The term 'x' is not recognized", null)]
    [InlineData("At line:1 char:9\n+ if ($e) { 'neon-net:reached' } else { 'neon-net:no-answer' }", null)]   // an error echoing the script (2026-12-03, the review's #2)
    [InlineData("  neon-net:reached  ", true)]
    [InlineData("", null)]
    public void Parse_ReadsTheScriptsVerdict(string output, bool? expected) => Assert.Equal(expected, ShellDoctor.ParseNetProbe(output));

    /// <summary>
    /// The line runs the script as plain <c>-Command</c> text (2026-12-02, the user's hand run: the encoded form was stopped by the police's watch
    /// under <i>strict</i>, <c>-EncodedCommand</c> being a forbidden string): one line, nothing cmd reads, and no default forbidden string at all.
    /// </summary>
    [Fact]
    public void TheLine_RunsThePlainScript_ForItsTarget_AndHoldsNoForbiddenString()
    {
        string script = ShellDoctor.NetProbeScript("192.168.1.1", 53);
        string line = ShellDoctor.NetProbeLine(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "192.168.1.1", 53);

        Assert.Equal("\"C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -Command \"" + script + "\"", line);
        Assert.Contains("ConnectAsync('192.168.1.1', 53)", script, StringComparison.Ordinal);
        Assert.Contains("$t.Wait(" + ShellDoctor.ContainerWaitMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")", script, StringComparison.Ordinal);
        Assert.Contains("'ConnectionRefused'", script, StringComparison.Ordinal);   // a refusal is an answer: the target is there
        Assert.DoesNotContain('\n', script);
        Assert.Equal(-1, script.IndexOfAny(['"', '&', '|', '<', '>', '^', '%']));   // nothing cmd reads inside -Command "…"
        Assert.Null(ForbiddenStrings.Find(line, [.. ForbiddenStrings.SharedDefaults, .. ForbiddenStrings.WindowsDefaults]));
        Assert.Null(ForbiddenStrings.Find(ShellDoctor.NetProbeLine(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", ShellDoctor.InternetProbeHost, 80),
            [.. ForbiddenStrings.SharedDefaults, .. ForbiddenStrings.WindowsDefaults]));
    }

    /// <summary>
    /// A Mac's probe reads Apple's <c>nc -z -v</c> (2026-12-18, the Mac pass's 17.1; each line as this Mac's nc printed it): a success or a refusal is
    /// an answer, Seatbelt's EPERM, a timeout or an unresolved name is none, and anything else (a shell's complaint) is no verdict.
    /// </summary>
    [Theory]
    [InlineData("Connection to www.msftconnecttest.com port 80 [tcp/http] succeeded!", true)]
    [InlineData("nc: connectx to 127.0.0.1 port 1 (tcp) failed: Connection refused", true)]
    [InlineData("nc: connectx to www.msftconnecttest.com port 80 (tcp) failed: Operation not permitted\nnc: connectx to www.msftconnecttest.com port 80 (tcp) failed: Operation not permitted", false)]
    [InlineData("nc: connectx to 10.255.255.1 port 80 (tcp) failed: Operation timed out", false)]
    [InlineData("nc: getaddrinfo: nodename nor servname provided, or not known", false)]
    [InlineData("zsh: command not found: nc", null)]
    [InlineData("", null)]
    public void Parse_ReadsAMacsNc(string output, bool? expected) => Assert.Equal(expected, ShellDoctor.ParseMacNetProbe(output));

    /// <summary>The Mac's line: nc, a connect only, verbose, the container's wait as a 3 s connect limit; no shell syntax and no default forbidden string.</summary>
    [Fact]
    public void TheMacLine_IsNcAlone_WithAConnectLimit_AndHoldsNoForbiddenString()
    {
        string line = ShellDoctor.MacNetProbeLine("/usr/bin/nc", ShellDoctor.InternetProbeHost, ShellDoctor.InternetProbePort);

        Assert.Equal("/usr/bin/nc -z -v -G 3 -w 3 www.msftconnecttest.com 80", line);
        Assert.Equal(-1, line.IndexOfAny(['$', ';', '&', '|', '<', '>', '"', '\'']));
        Assert.Null(ForbiddenStrings.Find(line, [.. ForbiddenStrings.SharedDefaults, .. ForbiddenStrings.MacDefaults]));
    }

    /// <summary>
    /// A Mac's one target (2026-12-18): <see cref="ShellText.MacNetLabel"/> on the internet's host, allowed under every mode but <c>none</c> (Seatbelt
    /// can't tell the internet from the LAN), and a skip with why when the app itself got no answer.
    /// </summary>
    [Fact]
    public void TheMacTarget_IsOneRow_AllowedUnlessNone_AndASkipWithoutTheControl()
    {
        foreach (var mode in Enum.GetValues<IsolationNetwork>())
        {
            var target = ShellDoctor.MacNetTarget(mode, answers: true);
            Assert.Equal((ShellText.MacNetLabel, ShellDoctor.InternetProbeHost, 80, "www.msftconnecttest.com:80", mode != IsolationNetwork.None, (string?)null),
                (target.Label, target.Host, target.Port, target.Shown, target.Allowed, target.Skip));
        }

        var silent = ShellDoctor.MacNetTarget(IsolationNetwork.Internet, answers: false);
        Assert.Equal((null, ShellText.ProbeNetAppNoAnswer, "www.msftconnecttest.com:80"), (silent.Host, silent.Skip, silent.Shown));
        var blocked = ShellDoctor.JudgeNetwork(ShellDoctor.MacNetTarget(IsolationNetwork.None, answers: true), reached: false, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetBlocked, ShellText.MacNetLabel), (blocked.Mark, blocked.Detail, blocked.Label));
    }

    /// <summary>
    /// The router under <c>hosts</c> (2026-12-24): a port that answers and isn't listed, which must be blocked, so a pass proves the firewall applies
    /// the rules; a skip when every one is listed. The other modes take the first that answers, as before.
    /// </summary>
    [Fact]
    public void TheRoutersTarget_UnderHosts_IsAPortNotListed()
    {
        const string router = "192.168.1.1";
        IReadOnlyList<IsolationHost> Listed(params string[] hosts) => IsolationHosts.Read(hosts).Hosts;
        bool[] all = [true, true, true];

        Assert.Equal((53, true), Port(ShellDoctor.RouterNetTarget(IsolationNetwork.Lan, router, all, null)));
        Assert.Equal((80, false), Port(ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, all, Listed("192.168.1.1:53"))));
        Assert.Equal((53, false), Port(ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, all, Listed("192.168.1.20", "192.168.1.1:443"))));
        Assert.Equal((53, false), Port(ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, all, [])));
        foreach (var listed in new[] { Listed("192.168.1.0/24"), Listed("192.168.1.1:443", "192.168.1.1:80", "192.168.1.1:53") })
        {
            var skipped = ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, all, listed);
            Assert.Equal((null, ShellText.ProbeNetAllListed), (skipped.Host, skipped.Skip));
        }

        Assert.Equal(ShellText.ProbeNetAllListed, ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, [false, false, true], Listed("192.168.1.1:443")).Skip);
        Assert.Equal(ShellText.ProbeNetRouterSilent, ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, router, [false, false, false], []).Skip);
        Assert.Equal(ShellText.ProbeNetNoRouter, ShellDoctor.RouterNetTarget(IsolationNetwork.Hosts, null, all, []).Skip);

        static (int, bool) Port(ShellNetTarget target) => (target.Port, target.Allowed);
    }

    /// <summary>
    /// A router reached (2026-12-26, the review's #15) says why where only Windows' mark keeps the network closed: <c>internet</c>, and <c>hosts</c> with
    /// nothing listed and the internet on. With hosts listed the firewall rules close it, so there it is a leak, as under <c>none</c>.
    /// </summary>
    [Fact]
    public void TheRouterReached_SaysTheNetworkIsNotPrivate_WhereThatIsWhy()
    {
        string Said(IsolationNetwork mode, bool internet, params string[] hosts)
        {
            var line = ShellDoctor.JudgeNetwork(ShellDoctor.RouterNetTarget(mode, "192.168.1.1", [true, true, true], IsolationHosts.Read(hosts).Hosts, internet), reached: true, failed: null);
            Assert.Equal(ShellMark.Bad, line.Mark);
            return line.Detail;
        }

        Assert.Equal(ShellText.ProbeNetNotPrivate, Said(IsolationNetwork.Internet, false));
        Assert.Equal(ShellText.ProbeNetNotPrivate, Said(IsolationNetwork.Hosts, true));
        Assert.Equal(ShellText.ProbeNetReachedBlocked, Said(IsolationNetwork.Hosts, true, "192.168.1.20"));
        Assert.Equal(ShellText.ProbeNetReachedBlocked, Said(IsolationNetwork.Hosts, false));
        Assert.Equal(ShellText.ProbeNetReachedBlocked, Said(IsolationNetwork.None, true));
        Assert.Equal(ShellText.ProbeNetBlocked, ShellDoctor.JudgeNetwork(ShellDoctor.RouterNetTarget(IsolationNetwork.Internet, "192.168.1.1", [true, true, true], null), reached: false, failed: null).Detail);

        // Blocked under lan: the mark is the first thing to look at (the last-10 review's #90). both opens the other networks too, as the internet.
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetBlockedNotPrivate), Blocked(IsolationNetwork.Lan));
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetBlockedAllowed), Blocked(IsolationNetwork.Both));

        static (ShellMark, string) Blocked(IsolationNetwork mode)
        {
            var line = ShellDoctor.JudgeNetwork(ShellDoctor.RouterNetTarget(mode, "192.168.1.1", [true, true, true], null), reached: false, failed: null);
            return (line.Mark, line.Detail);
        }
    }

    /// <summary>
    /// The internet's row (2026-12-25): expected blocked under <c>hosts</c>, reached with the internet open beyond the list, there at the IPv4 address the
    /// app looked up, the row still naming the host; the switch means nothing under the other modes. No answer to the app is a skip.
    /// </summary>
    [Fact]
    public void TheInternetsTarget_UnderHosts_FollowsTheSwitch()
    {
        foreach (var mode in Enum.GetValues<IsolationNetwork>())
        {
            bool open = mode is IsolationNetwork.Internet or IsolationNetwork.Both;
            Assert.Equal((ShellDoctor.InternetProbeHost, 80, Shown, open), Of(ShellDoctor.InternetNetTarget(mode, false, ShellDoctor.InternetProbeHost)));
            Assert.Equal(open || mode == IsolationNetwork.Hosts, ShellDoctor.InternetNetTarget(mode, true, "203.0.113.7").Allowed);
        }

        var beyond = ShellDoctor.InternetNetTarget(IsolationNetwork.Hosts, true, "203.0.113.7");
        Assert.Equal(("203.0.113.7", 80, Shown, true), Of(beyond));
        Assert.Equal(ShellMark.Bad, ShellDoctor.JudgeNetwork(beyond, reached: false, failed: null).Mark);
        var silent = ShellDoctor.InternetNetTarget(IsolationNetwork.Hosts, true, null);
        Assert.Equal((null, ShellText.ProbeNetAppNoAnswer, Shown), (silent.Host, silent.Skip, silent.Shown));

        static (string?, int, string, bool) Of(ShellNetTarget target) => (target.Host, target.Port, target.Shown, target.Allowed);
    }

    /// <summary>
    /// The listed hosts under <c>hosts</c> (2026-12-24, the user's ask): each on its own port, or on the first of the router's that answers; a silent one,
    /// a range and the ones past the eighth are skips that say why. The note follows the target, and the ⧉ copies the bare address and port.
    /// </summary>
    [Fact]
    public void TheListedHosts_AreEachATarget_ThatMustBeReached()
    {
        IReadOnlyList<IsolationHost> Listed(params string[] hosts) => IsolationHosts.Read(hosts).Hosts;
        var targets = ShellDoctor.HostTargets(Listed("192.168.1.1:443", "192.168.1.20:5432 Postgres on the NAS", "192.168.1.30", "192.168.1.40:22", "192.168.1.50", "192.168.1.0/24:631 printers"),
            (address, port) => (IsolationHosts.Text(address), port) is ("192.168.1.1", 443) or ("192.168.1.20", 5432) or ("192.168.1.30", 80) or ("192.168.1.30", 443));

        Assert.All(targets, target => Assert.Equal((ShellText.HostLabel, true), (target.Label, target.Allowed)));
        Assert.Equal(
            [("192.168.1.1", 443, "192.168.1.1:443", null), ("192.168.1.20", 5432, "192.168.1.20:5432 (Postgres on the NAS)", null), ("192.168.1.30", 80, "192.168.1.30:80", null),
             (null, 0, "192.168.1.40:22", ShellText.ProbeNetAppNoAnswer), (null, 0, "192.168.1.50", ShellText.ProbeHostSilent), (null, 0, "192.168.1.0/24:631 (printers)", ShellText.ProbeHostRange)],
            targets.Select(target => ((string?)target.Host, target.Port, target.Shown, target.Skip)));

        var reached = ShellDoctor.JudgeNetwork(targets[1], reached: true, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetReached, "192.168.1.20:5432", ShellText.GrantOk), (reached.Mark, reached.Detail, reached.Copy, reached.State));
        var blocked = ShellDoctor.JudgeNetwork(targets[1], reached: false, failed: null);
        Assert.Equal((ShellMark.Bad, ShellText.ProbeHostBlocked, ShellText.StateNo), (blocked.Mark, blocked.Detail, blocked.State));

        Assert.Empty(ShellDoctor.HostTargets([], (_, _) => true));
        var many = ShellDoctor.HostTargets(Listed([.. Enumerable.Range(1, 12).Select(i => "10.0.0." + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":80")]), (_, _) => true);
        Assert.Equal(ShellDoctor.HostProbes + 1, many.Count);
        var more = ShellDoctor.JudgeNetwork(many[^1], null, null);
        Assert.Equal((ShellMark.Skip, "4 more not tried", (string?)null), (more.Mark, more.Detail, more.Path));
    }

    [Fact]
    public void TheGateway_IsTheFirstIPv4_NeverAnyOrIPv6()
    {
        Assert.Equal("192.168.1.1", ShellDoctor.PickGateway([IPAddress.IPv6Loopback, IPAddress.Any, IPAddress.Parse("192.168.1.1"), IPAddress.Parse("10.0.0.1")]));
        Assert.Null(ShellDoctor.PickGateway([IPAddress.Parse("fe80::1"), IPAddress.Any]));
        Assert.Null(ShellDoctor.PickGateway([]));
    }

    [Fact]
    public void TheTargets_AreWindowsOwnCheckHost_AndTheRoutersCommonPorts()
    {
        Assert.Equal(("www.msftconnecttest.com", 80), (ShellDoctor.InternetProbeHost, ShellDoctor.InternetProbePort));
        Assert.Equal([53, 80, 443], ShellDoctor.RouterPorts);
        Assert.Equal("192.168.1.1:53 (router)", ShellText.RouterTarget("192.168.1.1", 53));
    }

    /// <summary>
    /// The tools' start lines (2026-12-03, plan reactive-taco item #1; the e2159a5a lesson: the police's watch reads the doctor's own launches):
    /// each tool's harmless line, the path quoted as the other probes quote theirs, and no default forbidden string in any of them.
    /// </summary>
    [Fact]
    public void TheToolLines_AreHarmless_QuotedAsTheProbes_AndHoldNoForbiddenString()
    {
        Assert.Equal("\"C:\\Windows\\System32\\cmd.exe\" /d /c exit 0", ShellDoctor.ToolProbeLine("cmd", @"C:\Windows\System32\cmd.exe", windows: true));
        Assert.Equal("\"C:\\pf\\dotnet\\dotnet.exe\" --list-runtimes", ShellDoctor.ToolProbeLine("dotnet", @"C:\pf\dotnet\dotnet.exe", windows: true));
        Assert.Equal("'/opt/it'\\''s/git' --version", ShellDoctor.ToolProbeLine("git", "/opt/it's/git", windows: false));
        Assert.Equal("\"C:\\pf\\nodejs\\node.exe\" -e \"require.resolve(process.execPath)\"", ShellDoctor.ToolProbeLine("node", @"C:\pf\nodejs\node.exe", windows: true));   // through the module loader (later on 2026-12-03)
        Assert.Equal("'/opt/node' -e 'require.resolve(process.execPath)'", ShellDoctor.ToolProbeLine("node", "/opt/node", windows: false));
        Assert.Equal("'/bin/zsh' -c 'exit 0'", ShellDoctor.ToolProbeLine("zsh", "/bin/zsh", windows: false));
        string[] labels = ["powershell", "cmd", "bash", "zsh", "git", "dotnet", "python", "node", "npm"];
        foreach (string label in labels)
        {
            string windows = ShellDoctor.ToolProbeLine(label, @"C:\Program Files\Tool\" + label + ".exe", windows: true);
            Assert.Null(ForbiddenStrings.Find(windows, [.. ForbiddenStrings.SharedDefaults, .. ForbiddenStrings.WindowsDefaults]));
            string mac = ShellDoctor.ToolProbeLine(label, "/opt/homebrew/bin/" + label, windows: false);
            Assert.Null(ForbiddenStrings.Find(mac, [.. ForbiddenStrings.SharedDefaults, .. ForbiddenStrings.MacDefaults]));
        }
    }

    /// <summary>
    /// The arguments alone (2026-12-03, split out so the doctor's <c>ran …</c> line shows what ran): each label's, and each tool's line is its
    /// quoted path and these, so the two never drift.
    /// </summary>
    [Fact]
    public void TheToolArguments_AreEachLabels_AndTheLineIsThePathAndThem()
    {
        Assert.Equal("-NoProfile -NonInteractive -Command exit", ShellDoctor.ToolProbeArguments("powershell", windows: true));
        Assert.Equal("/d /c exit 0", ShellDoctor.ToolProbeArguments("cmd", windows: true));
        Assert.Equal("-c \"exit 0\"", ShellDoctor.ToolProbeArguments("bash", windows: true));
        Assert.Equal("-c 'exit 0'", ShellDoctor.ToolProbeArguments("bash", windows: false));
        Assert.Equal("--list-runtimes", ShellDoctor.ToolProbeArguments("dotnet", windows: true));
        Assert.Equal("-e \"require.resolve(process.execPath)\"", ShellDoctor.ToolProbeArguments("node", windows: true));
        Assert.Equal("-e 'require.resolve(process.execPath)'", ShellDoctor.ToolProbeArguments("node", windows: false));
        Assert.All(new[] { "git", "python", "npm" }, label => Assert.Equal("--version", ShellDoctor.ToolProbeArguments(label, windows: true)));
        foreach (string label in new[] { "powershell", "cmd", "bash", "zsh", "git", "dotnet", "python", "node", "npm" })
        {
            Assert.Equal("\"C:\\t\\x.exe\" " + ShellDoctor.ToolProbeArguments(label, windows: true), ShellDoctor.ToolProbeLine(label, @"C:\t\x.exe", windows: true));
            Assert.Equal("'/opt/x' " + ShellDoctor.ToolProbeArguments(label, windows: false), ShellDoctor.ToolProbeLine(label, "/opt/x", windows: false));
        }
    }
}
