using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// A Mac's isolation profile and wrap as data (2026-11-30, the shell sandboxing plan's §5): fixed text that holds no path, every path a
/// <c>-D</c> parameter, the working directory allowed again after the app's home, loopback and Docker denied, all IP under <c>none</c>, and
/// links followed so the profile matches real paths. Pure, so it runs on every system.
/// </summary>
public sealed class SeatbeltProfileTests
{
    private static SeatbeltPaths Paths(IsolationNetwork network = IsolationNetwork.Internet) => new(
        network,
        "/Users/a/.neonsidekick/profiles/p/files",
        "/private/var/folders/xy/T",
        "/Users/a/.neonsidekick",
        ["/Users/a/.ssh", "/Users/a/.aws"],
        ["/var/run/docker.sock"]);

    [Fact]
    public void TheText_HoldsNoPath_AndNamesEachParameter()
    {
        string text = SeatbeltProfile.Text(IsolationNetwork.Internet, credentials: 8, sockets: 2);
        Assert.DoesNotContain("/Users", text, StringComparison.Ordinal);
        Assert.Contains("(param \"ROOT\")", text, StringComparison.Ordinal);
        Assert.Contains("(param \"TMP\")", text, StringComparison.Ordinal);
        Assert.Contains("(param \"APP_HOME\")", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(param \"HOME\")", text, StringComparison.Ordinal);
        Assert.Contains("(param \"CRED_7\")", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CRED_8", text, StringComparison.Ordinal);
        Assert.Contains("(param \"SOCKET_1\")", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SOCKET_2", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWorkingDirectory_IsAllowedAgain_AfterTheAppsHomeIsDenied()
    {
        string text = SeatbeltProfile.Text(IsolationNetwork.Internet, 2, 1);
        int home = text.IndexOf("(subpath (param \"APP_HOME\"))", StringComparison.Ordinal);
        int again = text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal);
        Assert.True(home >= 0 && again > home);
        Assert.Contains("(deny file-write*)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNetwork_ClosesLoopbackAlways_AndAllIpUnderNone()
    {
        string internet = SeatbeltProfile.Text(IsolationNetwork.Internet, 0, 1);
        Assert.Contains("(deny network-outbound (remote ip \"localhost:*\"))", internet, StringComparison.Ordinal);
        Assert.DoesNotContain("(deny network-outbound (remote ip))", internet, StringComparison.Ordinal);
        foreach (var mode in new[] { IsolationNetwork.Lan, IsolationNetwork.Both })
        {
            Assert.Equal(internet, SeatbeltProfile.Text(mode, 0, 1));   // SBPL can't split them
        }

        string none = SeatbeltProfile.Text(IsolationNetwork.None, 0, 1);
        Assert.Contains("(deny network-outbound (remote ip))", none, StringComparison.Ordinal);
        Assert.Contains("(remote unix-socket (path-literal (param \"SOCKET_0\")))", none, StringComparison.Ordinal);
        Assert.Contains("(deny appleevent-send)", none, StringComparison.Ordinal);
        Assert.Contains("(global-name-regex #\"^com\\.apple\\.coreservices\\.\")", none, StringComparison.Ordinal);   // launchservicesd, appleevents, …
        Assert.Contains("(global-name-regex #\"^com\\.apple\\.lsd\\.\")", none, StringComparison.Ordinal);
        Assert.Contains("(deny process-exec (literal \"/usr/bin/open\") (literal \"/usr/bin/osascript\"))", none, StringComparison.Ordinal);
    }

    [Fact]
    public void Wrap_RunsTheProgramUnderSandboxExec_WithEachPathAParameter()
    {
        var launch = new ProcessLaunch("/bin/zsh", ["-lc", "echo hi"], null, "/w", "echo hi", ShellKinds.Category);
        var wrapped = SeatbeltLaunch.Wrap(launch, Paths());
        Assert.Equal(ShellHost.SandboxExec, wrapped.Executable);
        Assert.Null(wrapped.Arguments);
        var args = wrapped.ArgumentList!;
        Assert.Equal("-p", args[0]);
        Assert.DoesNotContain("/Users", args[1], StringComparison.Ordinal);
        Assert.Contains("ROOT=/Users/a/.neonsidekick/profiles/p/files", args);
        Assert.Contains("TMP=/private/var/folders/xy/T", args);
        Assert.Contains("APP_HOME=/Users/a/.neonsidekick", args);
        Assert.Contains("CRED_1=/Users/a/.aws", args);
        Assert.Contains("SOCKET_0=/var/run/docker.sock", args);
        Assert.Equal(["/bin/zsh", "-lc", "echo hi"], args.Skip(args.Count - 3));
        Assert.Equal("/w", wrapped.WorkingDirectory);
    }

    [Fact]
    public void Wrap_PassesAQuoteOrBracketInAPath_AsItIs()
    {
        var odd = Paths() with { Root = "/Users/a/a \"b\" (c)\\d" };
        var wrapped = SeatbeltLaunch.Wrap(new ProcessLaunch("/bin/sh", ["-c", "true"], null, odd.Root, "true", ShellKinds.Category), odd);
        Assert.Contains("ROOT=/Users/a/a \"b\" (c)\\d", wrapped.ArgumentList!);
        Assert.DoesNotContain("(c)", wrapped.ArgumentList![1], StringComparison.Ordinal);
    }

    [Fact]
    public void RealPath_FollowsLinks_AndKeepsTheRest()
    {
        var links = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/tmp"] = "private/tmp",
            ["/var"] = "/private/var",
            ["/Users/a/link"] = "../b/real",
            ["/loop1"] = "/loop2",
            ["/loop2"] = "/loop1",
        };
        string? Target(string path) => links.GetValueOrDefault(path);
        Assert.Equal("/private/tmp/x/y", SeatbeltPaths.RealPath("/tmp/x/y", Target));
        Assert.Equal("/private/var/folders/T", SeatbeltPaths.RealPath("/var/folders/T/", Target));
        Assert.Equal("/Users/b/real/z", SeatbeltPaths.RealPath("/Users/a/link/z", Target));
        Assert.Equal("relative/path", SeatbeltPaths.RealPath("relative/path", Target));
        Assert.StartsWith("/loop", SeatbeltPaths.RealPath("/loop1", Target), StringComparison.Ordinal);   // a cycle ends
    }

    [Fact]
    public void ThePaths_TakeTheMacsCredentialFolders_AndTheSockets_EachResolved()
    {
        var want = new ShellIsolationWant(IsolationNetwork.None, "/w", [], null, "/h", "/Users/a", null, DeniedSockets: ["/var/run/docker.sock", "/var/run/docker.sock"]);
        var paths = SeatbeltPaths.Of(want, "/tmp", p => "R" + p);
        Assert.Equal("R/w", paths.Root);
        Assert.Equal("R/tmp", paths.Tmp);
        Assert.Equal("R/h", paths.AppHome);
        Assert.Equal(CredentialFolders.For(windows: false).Count, paths.Credentials.Count);
        Assert.Contains("R" + Path.Combine("/Users/a", ".ssh"), paths.Credentials);
        // The socket once, then gpg-agent's in ~/.gnupg (2026-12-03, the review's #97).
        Assert.Equal(["R/var/run/docker.sock", .. SeatbeltPaths.GpgSockets.Select(name => "R" + Path.Combine("/Users/a", ".gnupg", name))], paths.DeniedSockets);
        Assert.Equal(IsolationNetwork.None, paths.Network);
    }

    /// <summary>
    /// The working folder's trusted files can't be written (2026-12-03, the review's #102): a deny after the ROOT allow, each a parameter, so
    /// it holds before they exist; launchd's agent sockets refused by pattern (#97).
    /// </summary>
    [Fact]
    public void TheTrustedFiles_AreDeniedAfterTheRoot_AndLaunchdsListeners()
    {
        string text = SeatbeltProfile.Text(IsolationNetwork.Both, 0, 0);
        int root = text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal);
        int trusted = text.IndexOf("(param \"TRUSTED_DIR_0\")", StringComparison.Ordinal);
        Assert.True(root > 0 && trusted > root);
        Assert.Contains("(literal (param \"TRUSTED_FILE_4\"))", text, StringComparison.Ordinal);
        Assert.Contains("path-regex #\"" + SeatbeltProfile.LaunchdListeners + "\"", text, StringComparison.Ordinal);

        var want = new ShellIsolationWant(IsolationNetwork.None, "/w", [], null, "/h", "/Users/a", null);
        var args = SeatbeltLaunch.Wrap(new ProcessLaunch("/bin/zsh", ["-c", "true"], null, "/w", "true", ShellKinds.Category), SeatbeltPaths.Of(want, "/tmp", p => p)).ArgumentList!;
        Assert.Contains("TRUSTED_DIR_0=/w/.claude", args);
        Assert.Contains("TRUSTED_FILE_0=/w/.mcp.json", args);
        Assert.Contains("TRUSTED_FILE_4=/w/CLAUDE.md", args);
    }

    /// <summary>The private temp a profile's isolated commands get on a Mac (2026-12-03, the review's #101): one per profile, under the temp folder.</summary>
    [Fact]
    public void ThePrivateTemp_IsOnePerProfile()
    {
        Assert.Equal(Path.Combine("/tmp", "NeonSidekick-isolated", "work"), SeatbeltPaths.PrivateTemp("/tmp", Path.Combine("/h", "profiles", "work")));
        Assert.Equal(Path.Combine("/tmp", "NeonSidekick-isolated", "default"), SeatbeltPaths.PrivateTemp("/tmp", null));
    }
}
