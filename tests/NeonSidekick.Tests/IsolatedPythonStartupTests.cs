using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using NeonSidekick.Files;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="IsolatedPythonStartup"/> (2026-12-09, the user's call: try a workaround for Python's locked temp folders): where the file goes, that it's
/// written once and put back, that a planted link is taken out first, the <c>PYTHONPATH</c> order, and, where Python is installed, what the script
/// does: on Windows <c>tempfile</c>'s folders inherit the folder around them, and the next <c>sitecustomize</c> still runs.
/// </summary>
public sealed class IsolatedPythonStartupTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-pystart-" + Guid.NewGuid().ToString("N"));
    private readonly string _container;
    private readonly string _work;

    public IsolatedPythonStartupTests()
    {
        _container = Path.Combine(_base, "AC");
        _work = Path.Combine(_base, "repo");
        Directory.CreateDirectory(_container);
        Directory.CreateDirectory(_work);
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            Junction.DeleteTree(_base);
        }
        else
        {
            WorkingDirectory.DeleteDirectoryQuietly(_base);
        }
    }

    [Fact]
    public void Folder_IsInTheWorkingFoldersSet_AndEmptyWithNoContainer()
    {
        Assert.Equal("sitecustomize.py", IsolatedPythonStartup.FileName);
        Assert.Equal("", IsolatedPythonStartup.Folder("", _work));
        Assert.Equal(Path.Combine(IsolatedToolFolders.SetFolder(_container, _work), IsolatedPythonStartup.Subfolder), IsolatedPythonStartup.Folder(_container, _work));
        Assert.Null(IsolatedPythonStartup.Write("", _work));
    }

    [Fact]
    public void Write_WritesTheText_OnlyWhenItDiffers()
    {
        string? folder = IsolatedPythonStartup.Write(_container, _work);

        Assert.Equal(IsolatedPythonStartup.Folder(_container, _work), folder);
        string file = Path.Combine(folder!, IsolatedPythonStartup.FileName);
        Assert.Equal(IsolatedPythonStartup.Text, File.ReadAllText(file));
        var stamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, stamp);

        IsolatedPythonStartup.Write(_container, _work);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(file));   // the same text: untouched

        File.WriteAllText(file, "import os\n");
        IsolatedPythonStartup.Write(_container, _work);
        Assert.Equal(IsolatedPythonStartup.Text, File.ReadAllText(file));
    }

    /// <summary>A junction the container planted where the file goes is taken out: the write never lands outside.</summary>
    [WindowsFact]
    public void Write_TakesAPlantedLinkOut()
    {
        string outside = Path.Combine(_base, "outside");
        Directory.CreateDirectory(outside);
        string folder = IsolatedPythonStartup.Folder(_container, _work);
        Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
        Junction.Make(folder, outside);

        Assert.Equal(folder, IsolatedPythonStartup.Write(_container, _work));

        Assert.False(ContainerLinks.IsLink(folder));
        Assert.True(File.Exists(Path.Combine(folder, IsolatedPythonStartup.FileName)));
        Assert.False(File.Exists(Path.Combine(outside, IsolatedPythonStartup.FileName)));
    }

    /// <summary>
    /// The checked write (2026-12-10, review #17): a link planted after the links were taken out is refused by the open handle's own path, and
    /// the file it leads to keeps its text; a write inside replaces shorter text whole and sets the time on the handle.
    /// </summary>
    [WindowsFact]
    public void ContainerFileWrite_RefusesAHandleThatLeadsOut_AndWritesInside()
    {
        string outside = Path.Combine(_base, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "ignore"), "theirs");
        string link = Path.Combine(_container, "git");
        Junction.Make(link, outside);

        Assert.Throws<IOException>(() => ContainerFileWrite.Write(_container, Path.Combine(link, "ignore"), "ours"u8));
        Assert.Equal("theirs", File.ReadAllText(Path.Combine(outside, "ignore")));

        string inside = Path.Combine(_container, "own.txt");
        File.WriteAllText(inside, "a much longer text than the next");
        var stamp = new DateTime(2021, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        Assert.True(ContainerFileWrite.Write(_container, inside, "short"u8, stamp));
        Assert.Equal("short", File.ReadAllText(inside));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(inside));
        Assert.False(ContainerFileWrite.Write(_container, inside, "short"u8));   // the same bytes: not written again
    }

    /// <summary>
    /// The write shares reading and writing (2026-12-12 review #11): a reader that shares both (Python's, git's) or another launch's own open never
    /// makes it fail with a sharing violation.
    /// </summary>
    [WindowsFact]
    [SupportedOSPlatform("windows")]
    public void ContainerFileWrite_OpensBesideAReaderAndAnotherWrite()
    {
        string inside = Path.Combine(_container, "sitecustomize.py");
        File.WriteAllText(inside, "old");
        using (File.Open(inside, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.True(ContainerFileWrite.Write(_container, inside, "new"u8));
            Assert.False(ContainerFileWrite.Write(_container, inside, "new"u8));
        }

        using (AppContainerNative.OpenFileNoFollow(inside))   // another launch's write, open
        {
            Assert.False(ContainerFileWrite.Write(_container, inside, "new"u8));
            Assert.True(ContainerFileWrite.Write(_container, inside, "newer"u8));
        }

        Assert.Equal("newer", File.ReadAllText(inside));
    }

    /// <summary>A link planted at the file's own name (2026-12-11, review #8): refused, and nothing is made where it points.</summary>
    [SymlinkFact]
    public void ContainerFileWrite_RefusesALinkAtTheFilesName_AndMakesNothingThroughIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;   // the container and its no-follow open are Windows'
        }

        string outside = Path.Combine(_base, "outside");
        Directory.CreateDirectory(outside);
        string target = Path.Combine(outside, "planted.txt");
        string name = Path.Combine(_container, "sitecustomize.py");
        File.CreateSymbolicLink(name, target);

        Assert.Throws<IOException>(() => ContainerFileWrite.Write(_container, name, "ours"u8));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void PathFor_PutsOursFirst_ThenTheLaunchsOwn()
    {
        Assert.Equal("ours", IsolatedPythonStartup.PathFor("ours", null));
        Assert.Equal("ours", IsolatedPythonStartup.PathFor("ours", ""));
        Assert.Equal("ours" + Path.PathSeparator + "work", IsolatedPythonStartup.PathFor("ours", "work"));
    }

    /// <summary>
    /// The script itself: on Windows <c>tempfile._os</c> is the proxy and a new temp folder inherits the folder around it (a plain one, on a Python
    /// with the CVE fix, has explicit entries alone); elsewhere nothing changes.
    /// </summary>
    [InterpreterFact("python")]
    public void Script_LetsTempFoldersInherit()
    {
        string temp = Path.Combine(_base, "temp");
        Directory.CreateDirectory(temp);
        string folder = IsolatedPythonStartup.Write(_container, _work)!;

        var (type, made) = MakeTemp(folder, temp);

        Assert.Equal(OperatingSystem.IsWindows() ? "_TempOs" : "module", type);
        if (OperatingSystem.IsWindows())
        {
            // A plain mkdtemp on a Python with the CVE fix gets explicit entries alone (measured 2026-12-09); with the script it takes the parent's.
            Assert.True(AnyInherited(made));
        }
    }

    /// <summary>The next <c>sitecustomize</c> on the path still runs after ours.</summary>
    [InterpreterFact("python")]
    public void Script_ChainsToTheNextSitecustomize()
    {
        string folder = IsolatedPythonStartup.Write(_container, _work)!;
        string other = Path.Combine(_base, "venv-site");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "sitecustomize.py"), "print('neon-chain-marker')\n");

        string output = Run(folder + Path.PathSeparator + other, null, "print('done')");

        Assert.Contains("neon-chain-marker", output);
        Assert.Contains("done", output);
    }

    private (string Type, string Folder) MakeTemp(string? pythonPath, string temp)
    {
        string output = Run(pythonPath, temp, "import tempfile; d = tempfile.mkdtemp(); print(type(tempfile._os).__name__); print(d)");
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.True(lines.Length >= 2, output);
        Assert.StartsWith(temp, lines[^1], StringComparison.OrdinalIgnoreCase);
        return (lines[^2], lines[^1]);
    }

    private static string Run(string? pythonPath, string? temp, string code)
    {
        string python = new Interpreters(Environment.GetEnvironmentVariable).Locate(CodeLanguage.Python)!;
        var start = new ProcessStartInfo(python)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(code);
        start.Environment.Remove("PYTHONPATH");
        if (pythonPath is not null)
        {
            start.Environment["PYTHONPATH"] = pythonPath;
        }

        if (temp is not null)
        {
            start.Environment["TEMP"] = temp;
            start.Environment["TMP"] = temp;
            start.Environment["TMPDIR"] = temp;
        }

        using var child = Process.Start(start)!;
        var error = child.StandardError.ReadToEndAsync();
        string output = child.StandardOutput.ReadToEnd();
        child.WaitForExit();
        Assert.True(child.ExitCode == 0, output + error.Result);
        return output;
    }

    [SupportedOSPlatform("windows")]
    private static bool AnyInherited(string folder) =>
        new DirectoryInfo(folder).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(rule => rule.IsInherited);
}
