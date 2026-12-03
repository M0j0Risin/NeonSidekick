using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// The small git config an isolated command gets (2026-12-01, the isolation hand run; the user's call: only a short list of keys, read by the app,
/// never a copy of the whole <c>.gitconfig</c>). Over temp folders standing in for the user folder and the container's folder.
/// </summary>
public sealed class IsolatedGitConfigTests : IDisposable
{
    private readonly string _base = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "neon-gitmirror-" + Guid.NewGuid().ToString("N"))).FullName;

    private string User => Path.Combine(_base, "user");

    private string Container => Path.Combine(_base, "container");

    public void Dispose() => Directory.Delete(_base, recursive: true);

    private static Dictionary<string, string> Global(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void OnlyTheListedKeys_AreWritten_AndAnythingElseStaysOut()
    {
        var global = Global(("user.name", "A \"B\""), ("user.email", "a@b"), ("core.autocrlf", "true"), ("init.defaultBranch", "main"),
            ("alias.co", "checkout"), ("credential.helper", "manager"), ("url.https://tok@host/.insteadOf", "https://host/"));
        string text = IsolatedGitConfig.ConfigText(global, "", "", null);

        Assert.Contains("[user]\n\tname = \"A \\\"B\\\"\"\n\temail = \"a@b\"\n", text, StringComparison.Ordinal);
        Assert.Contains("[core]\n\tautocrlf = \"true\"\n", text, StringComparison.Ordinal);
        Assert.Contains("[init]\n\tdefaultBranch = \"main\"\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("alias", text, StringComparison.Ordinal);
        Assert.DoesNotContain("credential", text, StringComparison.Ordinal);
        Assert.DoesNotContain("tok", text, StringComparison.Ordinal);
        Assert.Equal(["user.name", "user.email", "core.autocrlf", "core.eol", "init.defaultBranch"], IsolatedGitConfig.Keys);
    }

    [Fact]
    public void ANameOrEmailSetNowhere_TakesTheGitLibSettings_AndALineBreakIsLeftOut()
    {
        string text = IsolatedGitConfig.ConfigText(Global(("user.email", "own@x")), "GitLib Name", "gitlib@x", null);
        Assert.Contains("\tname = \"GitLib Name\"\n\temail = \"own@x\"\n", text, StringComparison.Ordinal);   // git's own email kept over the fallback

        Assert.DoesNotContain("evil", IsolatedGitConfig.ConfigText(Global(("user.name", "a\n[core]\nevil = 1")), "", "", null), StringComparison.Ordinal);
        Assert.DoesNotContain("[user]", IsolatedGitConfig.ConfigText(Global(), "", "", null), StringComparison.Ordinal);
    }

    [Fact]
    public void TheIgnoreFile_IsCopied_AndTheConfigPointsAtTheCopy()
    {
        Directory.CreateDirectory(Path.Combine(User, ".config", "git"));
        File.WriteAllText(Path.Combine(User, ".config", "git", "ignore"), "*.log\n");

        var variables = IsolatedGitConfig.Mirror(Container, User, "", "", Global(("user.name", "A")));

        string config = variables[IsolatedGitConfig.GlobalVariable];
        string copy = Path.Combine(Container, "git", "ignore");
        Assert.Equal(Path.Combine(Container, "git", "gitconfig"), config);
        Assert.Equal(Path.Combine(Container, "git", "xdg"), variables[IsolatedGitConfig.XdgVariable]);
        Assert.True(Directory.Exists(variables[IsolatedGitConfig.XdgVariable]));
        Assert.Equal("*.log\n", File.ReadAllText(copy));
        Assert.Contains("\texcludesFile = \"" + copy.Replace('\\', '/') + "\"\n", File.ReadAllText(config), StringComparison.Ordinal);

        // core.excludesFile with ~/ reads that file; gone, the copy and the key go too.
        File.WriteAllText(Path.Combine(User, "my-ignore"), "bin/\n");
        IsolatedGitConfig.Mirror(Container, User, "", "", Global(("core.excludesFile", "~/my-ignore")));
        Assert.Equal("bin/\n", File.ReadAllText(copy));
        File.Delete(Path.Combine(User, "my-ignore"));
        IsolatedGitConfig.Mirror(Container, User, "", "", Global(("core.excludesFile", "~/my-ignore")));
        Assert.False(File.Exists(copy));
        Assert.DoesNotContain("excludesFile", File.ReadAllText(config), StringComparison.Ordinal);
    }

    /// <summary>The app's own read of the global files (2026-12-01: LibGit2Sharp's came back empty in the AOT build): the global file over the XDG one.</summary>
    [Fact]
    public void TheGlobalFiles_AreRead_TheGlobalOneWinning_SubsectionsAndOtherKeysLeftOut()
    {
        Directory.CreateDirectory(Path.Combine(User, ".config", "git"));
        File.WriteAllText(Path.Combine(User, ".config", "git", "config"), "[init]\n\tdefaultBranch = trunk\n[core]\n\teol = lf\n");
        File.WriteAllText(Path.Combine(User, ".gitconfig"),
            "# mine\r\n[user]\r\n\temail = cnelson@example.com\r\n\tname = \"Chris  N\" ; a comment\r\n[init]\r\n\tdefaultBranch = main\r\n"
            + "[credential \"https://x\"]\r\n\tusername = secret\r\n[alias]\r\n\tco = checkout\r\n[Core] autocrlf\r\n");

        var read = NeonSidekick.Git.GitGlobalConfig.Read(IsolatedGitConfig.ReadKeys, User);

        Assert.Equal("cnelson@example.com", read["user.email"]);
        Assert.Equal("Chris  N", read["user.name"]);
        Assert.Equal("main", read["init.defaultBranch"]);   // the global file over the XDG one
        Assert.Equal("lf", read["core.eol"]);
        Assert.Equal("true", read["core.autocrlf"]);   // a name alone, its section in capitals
        Assert.Equal(5, read.Count);
    }

    [Theory]
    [InlineData("[user]\n\tname = a b  ", "user.name", "a b")]
    [InlineData("[user]\n\tname = \"a # b\" # c", "user.name", "a # b")]
    [InlineData("[user]\n\tname = a\\\"b\\\\c", "user.name", "a\"b\\c")]
    [InlineData("[user]\n\tname = a \\\n  b", "user.name", "a   b")]
    [InlineData("[user] name = x", "user.name", "x")]
    [InlineData("[USER]\n\tNAME=x", "user.name", "x")]
    public void Parse_ReadsGitsValueRules(string text, string key, string value) =>
        Assert.Equal([(key, value)], NeonSidekick.Git.GitGlobalConfig.Parse(text));

    [Fact]
    public void NoContainerFolder_SetsNothing_AndNoUserFolderReadsNothing()
    {
        Assert.Empty(IsolatedGitConfig.Mirror("", User, "", "", Global()));
        Assert.Empty(NeonSidekick.Git.GitGlobalConfig.Read(IsolatedGitConfig.ReadKeys, ""));
    }

    /// <summary>git's global files where HOME and XDG_CONFIG_HOME put them (2026-12-03, the review's #37), not always under the user folder.</summary>
    [Fact]
    public void TheGlobalFiles_FollowHomeAndXdg()
    {
        string home = Path.Combine(_base, "home");
        string xdg = Path.Combine(_base, "xdg");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(Path.Combine(xdg, "git"));
        File.WriteAllText(Path.Combine(home, ".gitconfig"), "[user]\n\temail = home@example.com\n");
        File.WriteAllText(Path.Combine(xdg, "git", "config"), "[core]\n\teol = lf\n");

        var read = NeonSidekick.Git.GitGlobalConfig.Read(IsolatedGitConfig.ReadKeys, User, home, xdg);

        Assert.Equal("home@example.com", read["user.email"]);
        Assert.Equal("lf", read["core.eol"]);
        Assert.Equal(Path.Combine(xdg, "git", "ignore"), IsolatedGitConfig.ExcludesSource(Global(), User, home, xdg));
        Assert.Equal(Path.Combine(home, "my-ignore"), IsolatedGitConfig.ExcludesSource(Global(("core.excludesFile", "~/my-ignore")), User, home, xdg));
    }

    /// <summary>A global ignore file in a credential folder is never copied in (2026-12-03, the review's #95/#100): a key named as one stays out.</summary>
    [Fact]
    public void AnExcludesFileInACredentialFolder_IsNotCopied()
    {
        string ssh = Path.Combine(User, ".ssh");
        Directory.CreateDirectory(ssh);
        File.WriteAllText(Path.Combine(ssh, "id_ed25519"), "PRIVATE KEY");

        Assert.Null(IsolatedGitConfig.ExcludesSource(Global(("core.excludesFile", "~/.ssh/id_ed25519")), User, forbidden: [ssh]));
        IsolatedGitConfig.Mirror(Container, User, "", "", Global(("core.excludesFile", "~/.ssh/id_ed25519")));
        Assert.False(File.Exists(Path.Combine(Container, "git", "ignore")));
    }
}
