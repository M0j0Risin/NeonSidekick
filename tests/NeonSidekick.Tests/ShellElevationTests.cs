using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Shell;
using Xunit.Abstractions;

namespace NeonSidekick.Tests;

/// <summary>
/// The admin drop proven where it runs (2026-12-01, the shell sandboxing plan's §3; written after the branch's first CI run showed GitHub's
/// Windows runner is elevated, so every shell test there goes through the drop). The first fact logs the run's elevation for whoever reads
/// the output; the second, only when elevated, runs <c>whoami /groups</c> through the runner and checks Administrators is deny-only and the
/// label Medium; the third makes the normal-user token from this run's own token and reads its label back, which binds every Safer and label
/// entry point on any Windows run, elevated or not.
/// </summary>
public sealed class ShellElevationTests(ITestOutputHelper output)
{
    [WindowsFact]
    public void LogsWhetherThisRunIsElevated()
    {
        var (elevated, type, error) = ShellToken.ReadElevation();
        output.WriteLine($"Elevated: {elevated}; elevation type: {type} (1 default, 2 full, 3 limited){(error.Length > 0 ? "; " + error : "")}");
        Assert.Equal("", error);
        Assert.Equal(elevated, ShellToken.IsElevated);
    }

    [WindowsFact]
    public async Task WhenElevated_AShellCommandRuns_WithAdministratorsDenyOnly_AndAMediumLabel()
    {
        if (!ShellToken.IsElevated)
        {
            output.WriteLine("Not elevated: the drop isn't used on this run.");
            return;
        }

        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var launch = new ProcessLaunch(cmd, null, "/d /c whoami /groups /fo csv", Path.GetTempPath(), "whoami", ShellKinds.Category);
        using var session = new ShellRunner(TimeProvider.System).Start(launch, "elevation-test");
        Assert.True(await session.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None));
        await Task.Delay(200);   // the pump's last lines
        var lines = new List<OutputLine>();
        session.Output.CopyFrom(0, lines);
        string text = string.Join("\n", lines.Select(l => l.Text));
        output.WriteLine(text);

        // By SID, not by name: the names are localized. S-1-5-32-544 is Administrators, S-1-16-8192 the Medium label, S-1-16-12288 High.
        string administrators = Assert.Single(lines, l => l.Text.Contains("S-1-5-32-544", StringComparison.Ordinal)).Text;
        Assert.Contains("deny only", administrators, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("S-1-16-8192", text, StringComparison.Ordinal);
        Assert.DoesNotContain("S-1-16-12288", text, StringComparison.Ordinal);
    }

    [WindowsFact]
    public void TheNormalUserToken_ReadsAMediumLabel()
    {
        var (token, error) = ShellToken.NormalUser();
        Assert.True(token != 0, error);
        try
        {
            var (rid, ridError) = ShellToken.LabelRid(token);
            Assert.Equal("", ridError);
            Assert.Equal(0x2000u, rid);   // Medium
        }
        finally
        {
            ShellToken.Close(token);
        }
    }
}
