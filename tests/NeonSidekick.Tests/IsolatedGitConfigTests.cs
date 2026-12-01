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

    [Fact]
    public void NoContainerFolder_SetsNothing_AndTheAppsReadNeverThrows()
    {
        Assert.Empty(IsolatedGitConfig.Mirror("", User, "", "", Global()));
        _ = NeonSidekick.Git.GitGlobalConfig.Read(IsolatedGitConfig.ReadKeys);   // whatever this machine has set, or nothing
    }
}
