using System.Net;
using System.Text;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/shell doctor</c>'s network probes (2026-12-02, the user's ask): the internet (<see cref="ShellDoctor.InternetProbeHost"/>) and the router,
/// each checked from the app first, then connected to from the container and judged against <i>Shell isolation network</i>. The pure parts here;
/// the container's real behavior is a hand check (a blocked connection is dropped, not refused: the 2026-12-01 hand run).
/// </summary>
public class ShellDoctorNetworkTests
{
    private static ShellNetTarget Target(bool allowed) => new(ShellText.InternetLabel, ShellDoctor.InternetProbeHost, 80, ShellDoctor.InternetProbeHost, allowed);

    [Fact]
    public void Judge_Reached_IsGoodWhereAllowed_AndALeakWhereBlocked()
    {
        var allowed = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: true, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetReached(ShellDoctor.InternetProbeHost)), (allowed.Mark, allowed.Detail));

        var leak = ShellDoctor.JudgeNetwork(Target(allowed: false), reached: true, failed: null);
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetReachedBlocked(ShellDoctor.InternetProbeHost)), (leak.Mark, leak.Detail));
    }

    [Fact]
    public void Judge_NoAnswer_IsGoodWhereBlocked_AndBadWhereAllowed()
    {
        var blocked = ShellDoctor.JudgeNetwork(Target(allowed: false), reached: false, failed: null);
        Assert.Equal((ShellMark.Good, ShellText.ProbeNetBlocked), (blocked.Mark, blocked.Detail));

        var missing = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: false, failed: null);
        Assert.Equal((ShellMark.Bad, ShellText.ProbeNetBlockedAllowed(ShellDoctor.InternetProbeHost)), (missing.Mark, missing.Detail));
    }

    [Fact]
    public void Judge_ASkip_OrNoVerdict_IsADimLine()
    {
        var skipped = ShellDoctor.JudgeNetwork(new ShellNetTarget(ShellText.LanLabel, null, 0, "", Allowed: true, ShellText.ProbeNetNoRouter), null, null);
        Assert.Equal((ShellMark.Skip, ShellText.LanLabel, ShellText.ProbeNetNoRouter), (skipped.Mark, skipped.Label, skipped.Detail));

        var notRun = ShellDoctor.JudgeNetwork(Target(allowed: true), reached: null, failed: "Access is denied");
        Assert.Equal((ShellMark.Skip, ShellText.ProbeNotRun("Access is denied")), (notRun.Mark, notRun.Detail));
    }

    [Theory]
    [InlineData("neon-net:reached", true)]
    [InlineData("noise\r\nneon-net:no-answer\r\n", false)]
    [InlineData("The term 'x' is not recognized", null)]
    [InlineData("", null)]
    public void Parse_ReadsTheScriptsVerdict(string output, bool? expected) => Assert.Equal(expected, ShellDoctor.ParseNetProbe(output));

    [Fact]
    public void TheLine_RunsTheEncodedScript_ForItsTarget()
    {
        string line = ShellDoctor.NetProbeLine(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "192.168.1.1", 53);

        Assert.StartsWith("\"C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -EncodedCommand ", line, StringComparison.Ordinal);
        string script = Encoding.Unicode.GetString(Convert.FromBase64String(line[(line.LastIndexOf(' ') + 1)..]));
        Assert.Equal(ShellDoctor.NetProbeScript("192.168.1.1", 53), script);
        Assert.Contains("ConnectAsync('192.168.1.1', 53)", script, StringComparison.Ordinal);
        Assert.Contains("$t.Wait(" + ShellDoctor.ContainerWaitMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")", script, StringComparison.Ordinal);
        Assert.Contains("'ConnectionRefused'", script, StringComparison.Ordinal);   // a refusal is an answer: the target is there
        Assert.DoesNotContain('"', script);   // nothing cmd could take for its own quoting, though encoded anyway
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
        Assert.Equal("the router (192.168.1.1:53)", ShellText.RouterTarget("192.168.1.1", 53));
    }
}
