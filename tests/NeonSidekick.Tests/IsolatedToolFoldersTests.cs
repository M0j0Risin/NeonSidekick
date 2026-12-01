using NeonSidekick.Files;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// The package caches and tool folders an isolated command gets (2026-12-01, the headless hand run): the seven variables pinned, a value of your
/// own kept only when it is a full path inside the working folder, and the folders made. Every path under a temp base, so the Mac leg runs them too.
/// </summary>
public sealed class IsolatedToolFoldersTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-toolfolders-" + Guid.NewGuid().ToString("N"));
    private readonly string _container;
    private readonly string _work;

    public IsolatedToolFoldersTests()
    {
        _container = Path.Combine(_base, "AC");
        _work = Path.Combine(_base, "repo");
    }

    public void Dispose() => WorkingDirectory.DeleteDirectoryQuietly(_base);

    private static readonly Dictionary<string, string> None = [];

    [Fact]
    public void TheSevenVariables_AndTheirFolders_ArePinned()
    {
        Assert.Equal(
            [
                "DOTNET_CLI_HOME=dotnet", "APPDATA=Roaming", "NUGET_PACKAGES=nuget-packages", "NUGET_HTTP_CACHE_PATH=nuget-http",
                "NUGET_PLUGINS_CACHE_PATH=nuget-plugins", "npm_config_cache=npm-cache", "PIP_CACHE_DIR=pip-cache",
            ],
            IsolatedToolFolders.Folders.Select(folder => folder.Key + "=" + folder.Value));
    }

    [Fact]
    public void EachVariable_PointsIntoTheContainersFolder()
    {
        var variables = IsolatedToolFolders.For(_container, _work, None);
        Assert.Equal(7, variables.Count);
        foreach (var (name, subfolder) in IsolatedToolFolders.Folders)
        {
            Assert.Equal(Path.Combine(_container, subfolder), variables[name]);
        }
    }

    [Fact]
    public void NoContainerFolder_SetsNothing() => Assert.Empty(IsolatedToolFolders.For("", _work, None));

    [Fact]
    public void YourValueInsideTheWorkingFolder_IsKept_AnythingElseReplaced()
    {
        string inside = Path.Combine(_work, "pkgs");
        var variables = IsolatedToolFolders.For(_container, _work, new Dictionary<string, string>
        {
            ["NUGET_PACKAGES"] = inside,
            ["PIP_CACHE_DIR"] = Path.Combine(_base, "elsewhere"),
            ["npm_config_cache"] = "relative" + Path.DirectorySeparatorChar + "cache",
            ["APPDATA"] = Path.Combine(_work, "..", "other"),   // spelled inside, lies outside
        });

        Assert.False(variables.ContainsKey("NUGET_PACKAGES"));
        Assert.Equal(Path.Combine(_container, "pip-cache"), variables["PIP_CACHE_DIR"]);
        Assert.Equal(Path.Combine(_container, "npm-cache"), variables["npm_config_cache"]);
        Assert.Equal(Path.Combine(_container, "Roaming"), variables["APPDATA"]);
        Assert.Equal(6, variables.Count);
    }

    [Fact]
    public void AWorkingFolderWithATrailingSeparator_StillKeepsYourValue()
    {
        var variables = IsolatedToolFolders.For(_container, _work + Path.DirectorySeparatorChar, new Dictionary<string, string> { ["NUGET_PACKAGES"] = Path.Combine(_work, "pkgs") });
        Assert.False(variables.ContainsKey("NUGET_PACKAGES"));
    }

    [Fact]
    public void Ensure_MakesEveryFolder()
    {
        IsolatedToolFolders.Ensure(_container);
        foreach (var (_, subfolder) in IsolatedToolFolders.Folders)
        {
            Assert.True(Directory.Exists(Path.Combine(_container, subfolder)), subfolder);
        }
    }
}
