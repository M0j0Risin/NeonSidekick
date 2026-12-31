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
        string text = SeatbeltProfile.Text(IsolationNetwork.Internet, credentials: 8, sockets: 2, depth: 3);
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
        string text = SeatbeltProfile.Text(IsolationNetwork.Internet, 2, 1, 3);
        int home = text.IndexOf("(subpath (param \"APP_HOME\"))", StringComparison.Ordinal);
        int again = text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal);
        Assert.True(home >= 0 && again > home);
        Assert.Contains("(deny file-write*)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNetwork_ClosesLoopbackAlways_AndAllIpUnderNone()
    {
        string internet = SeatbeltProfile.Text(IsolationNetwork.Internet, 0, 1, 3);
        Assert.Contains("(deny network-outbound (remote ip \"localhost:*\"))", internet, StringComparison.Ordinal);
        Assert.DoesNotContain("(deny network-outbound (remote ip))", internet, StringComparison.Ordinal);
        foreach (var mode in new[] { IsolationNetwork.Lan, IsolationNetwork.Both })
        {
            Assert.Equal(internet, SeatbeltProfile.Text(mode, 0, 1, 3));   // SBPL can't split them
        }

        string none = SeatbeltProfile.Text(IsolationNetwork.None, 0, 1, 3);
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
        string text = SeatbeltProfile.Text(IsolationNetwork.Both, 0, 0, 3);
        int root = text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal);
        int trusted = text.IndexOf("(param \"TRUSTED_DIR_0\")", StringComparison.Ordinal);
        Assert.True(root > 0 && trusted > root);
        Assert.Contains("(literal (param \"TRUSTED_FILE_6\"))", text, StringComparison.Ordinal);
        Assert.Contains("path-regex #\"" + SeatbeltProfile.LaunchdListeners + "\"", text, StringComparison.Ordinal);

        var want = new ShellIsolationWant(IsolationNetwork.None, "/w", [], null, "/h", "/Users/a", null);
        var args = SeatbeltLaunch.Wrap(new ProcessLaunch("/bin/zsh", ["-c", "true"], null, "/w", "true", ShellKinds.Category), SeatbeltPaths.Of(want, "/tmp", p => p)).ArgumentList!;
        Assert.Contains("TRUSTED_DIR_0=/w/.claude", args);
        Assert.Contains("TRUSTED_FILE_0=/w/.mcp.json", args);
        Assert.Contains("TRUSTED_FILE_6=/w/CLAUDE.md", args);
    }

    /// <summary>
    /// <c>.git</c> and the working folder can't be renamed away and back (2026-12-30, the last-15 review's #7): each denied by its own path, after ROOT is
    /// allowed, and nothing under <c>.git</c> but the trusted names.
    /// </summary>
    [Fact]
    public void TheGitFolder_AndTheWorkingFolder_AreDeniedThemselves()
    {
        string text = SeatbeltProfile.Text(IsolationNetwork.Both, 0, 0, 3);
        int root = text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal);
        int denied = text.IndexOf("(deny file-write-unlink (literal (param \"ROOT\")))\n(deny file-write*\n  (literal (param \"GIT\"))", StringComparison.Ordinal);
        Assert.True(root > 0 && denied > root);
        Assert.DoesNotContain("(subpath (param \"GIT\"))", text, StringComparison.Ordinal);
        Assert.Contains("GIT=/Users/a/.neonsidekick/profiles/p/files/.git", SeatbeltLaunch.Wrap(new ProcessLaunch("/bin/sh", ["-c", "true"], null, "/w", "true", ShellKinds.Category), Paths()).ArgumentList!);
    }

    /// <summary>The trusted names in any casing (2026-12-30, the last-15 review's #8), in the working folder alone: a package's own file in a subfolder stays writable.</summary>
    [Theory]
    [InlineData("/Users/a/repo/.MCP.json", true)]
    [InlineData("/Users/a/repo/.mcp.json", true)]
    [InlineData("/Users/a/repo/.mcp.j\u017fon", true)]          // ſ folds to s
    [InlineData("/Users/a/repo/.Claude/settings.json", true)]
    [InlineData("/Users/a/repo/.CLAUDE", true)]
    [InlineData("/Users/a/repo/.GIT", true)]
    [InlineData("/Users/a/repo/.GIT/Config", true)]
    [InlineData("/Users/a/repo/.git/Con\ufb01g", true)]        // ﬁ folds to fi
    [InlineData("/Users/a/repo/.git/HOO\u212aS/pre-commit", true)]   // K folds to k
    [InlineData("/Users/a/repo/agents.MD", true)]
    [InlineData("/Users/a/repo/.git/CommonDir", true)]
    [InlineData("/Users/a/repo/.git/worktrees/w/commondir", false)]   // git's own
    [InlineData("/Users/a/repo/.git/index.lock", false)]
    [InlineData("/Users/a/repo/.git/objects/ab/cdef", false)]
    [InlineData("/Users/a/repo/.gitignore", false)]
    [InlineData("/Users/a/repo/.claude.json", false)]
    [InlineData("/Users/a/repo/xmcp.json", false)]
    [InlineData("/Users/a/repo/node_modules/AGENTS.md", false)]
    [InlineData("/Users/a/repo/node_modules/pkg/AGENTS.md", false)]
    [InlineData("/Users/a/repo/src/CLAUDE.md", false)]
    public void TheTrustedNames_AreDeniedInAnyCasing_InTheWorkingFolderAlone(string path, bool denied)
    {
        string text = SeatbeltProfile.Text(IsolationNetwork.Both, 0, 0, depth: 3);
        int at = text.IndexOf("(deny file-write* (require-all (subpath (param \"ROOT\")) (require-any", StringComparison.Ordinal);
        Assert.True(at > text.IndexOf("(allow file-read* file-write* (subpath (param \"ROOT\")))", StringComparison.Ordinal));
        string rule = text[at..text.IndexOf(")))\n", at, StringComparison.Ordinal)];
        var patterns = System.Text.RegularExpressions.Regex.Matches(rule, "\\(regex #\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(1 + SeatbeltProfile.TrustedFolders.Count + SeatbeltProfile.TrustedFiles.Count, patterns.Count);
        Assert.All(patterns, p => Assert.True(p.All(char.IsAscii)));
        Assert.Equal(denied, patterns.Any(p => System.Text.RegularExpressions.Regex.IsMatch(path, p, System.Text.RegularExpressions.RegexOptions.CultureInvariant)));
    }

    /// <summary>The private temp a profile's isolated commands get on a Mac (2026-12-03, the review's #101): one per profile, under the temp folder.</summary>
    [Fact]
    public void ThePrivateTemp_IsOnePerProfile()
    {
        Assert.Equal(Path.Combine("/tmp", "NeonSidekick-isolated", "work"), SeatbeltPaths.PrivateTemp("/tmp", Path.Combine("/h", "profiles", "work")));
        Assert.Equal(Path.Combine("/tmp", "NeonSidekick-isolated", "default"), SeatbeltPaths.PrivateTemp("/tmp", null));
    }
}
