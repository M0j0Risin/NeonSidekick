using System.Text;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// Python's temp folders for an isolated command on Windows (2026-12-09, the user's call: try a workaround). Recent Pythons (the CVE-2024-4030
/// fix: 3.12.4, 3.13 on, and the older lines' security releases) make every <c>tempfile.mkdtemp</c>/<c>TemporaryDirectory</c> folder with
/// <c>os.mkdir(path, 0o700)</c>, which on Windows sets explicit entries for SYSTEM, Administrators and OWNER RIGHTS alone, none inherited. An
/// AppContainer process isn't on that list, so it can't use the folder it just made (Errno 13): <c>pip install</c> and any script with a temp
/// folder failed (2026-12-01, <c>shell_isolation_results.md</c>), and nothing set on the container's Temp helps. So every isolated launch gets a
/// <c>sitecustomize.py</c> first on <c>PYTHONPATH</c> that swaps <c>tempfile</c>'s private <c>_os</c> for a proxy whose <c>mkdir</c> turns
/// <c>0o700</c> into the default (<c>tempfile.py:381</c> calls <c>_os.mkdir(file, 0o700)</c>; <c>os.mkdir</c> on Windows honors no other mode),
/// so the folder inherits the container Temp's entries (measured 2026-12-09: the plain folder got three explicit entries, the patched one the
/// parent's four, each inherited). Nothing else in Python changes, and the next <c>sitecustomize</c> on <c>sys.path</c> (a venv's, a distro's)
/// still runs. The costs, said in <c>TOOLS.md</c>: Python started with <c>-I</c>, <c>-E</c> or <c>-S</c> skips it, as does an embeddable Python
/// whose <c>._pth</c> ignores <c>PYTHONPATH</c>; and pip's build isolation (its default) replaces <c>PYTHONPATH</c> outright
/// (<c>build_env\virtual.py:104-110</c>, <c>venv.py:115-117</c>), so a source build that makes a temp folder (setuptools does,
/// <c>build_meta.py:398</c>) still fails there, while <c>--no-build-isolation</c> (<c>noop.py</c>, the environment left alone) builds. Both were
/// measured outside a container and seen isolated on 2026-12-09 (a wrapper standing in for the app: with build isolation Errno 13 in setuptools'
/// <c>TemporaryDirectory</c>, without it "Successfully built"). The file lives in the working folder's own set
/// (<see cref="IsolatedToolFolders.SetFolder"/>), so one repository's command can't change what runs in another's, and is written again at
/// every start; best effort, as <see cref="IsolatedGitConfig"/>: a failure is logged and the launch goes on without it.
/// </summary>
public static class IsolatedPythonStartup
{
    /// <summary>The file's name: Python's own contract. Pinned.</summary>
    public const string FileName = "sitecustomize.py";

    /// <summary>The subfolder of the working folder's set that holds it.</summary>
    public const string Subfolder = "python";

    /// <summary>The script. What it does is proven by running it (<c>IsolatedPythonStartupTests</c>), not by its letters.</summary>
    public const string Text =
        "# Written by NeonSidekick for isolated commands; replaced at each start.\n" +
        "# Recent Pythons make a temp folder open to your account and administrators alone, which shuts an isolated command out of it:\n" +
        "# tempfile makes its folders as the folder around them allows instead. Then the next sitecustomize on sys.path runs.\n" +
        "import os as _os, sys as _sys, types as _types\n" +
        "if _sys.platform == \"win32\":\n" +
        "    try:\n" +
        "        import tempfile as _tempfile\n" +
        "        class _TempOs(_types.ModuleType):\n" +
        "            def __getattr__(self, name):\n" +
        "                return getattr(_os, name)\n" +
        "            @staticmethod\n" +
        "            def mkdir(path, mode=0o777, *, dir_fd=None):\n" +
        "                return _os.mkdir(path, 0o777 if mode == 0o700 else mode, dir_fd=dir_fd)\n" +
        "        _tempfile._os = _TempOs(\"os\")\n" +
        "    except Exception:\n" +
        "        pass\n" +
        "def _chain():\n" +
        "    import importlib.machinery, importlib.util\n" +
        "    here = _os.path.normcase(_os.path.dirname(_os.path.abspath(__file__)))\n" +
        "    rest = [p for p in _sys.path if _os.path.normcase(_os.path.abspath(p or \".\")) != here]\n" +
        "    spec = importlib.machinery.PathFinder.find_spec(\"sitecustomize\", rest)\n" +
        "    if spec is not None and spec.loader is not None:\n" +
        "        module = importlib.util.module_from_spec(spec)\n" +
        "        _sys.modules[\"sitecustomize\"] = module\n" +
        "        spec.loader.exec_module(module)\n" +
        "_chain()\n";

    /// <summary>The folder that holds the file for <paramref name="workingFolder"/> under <paramref name="containerFolder"/>; empty with no container folder. Pure.</summary>
    public static string Folder(string containerFolder, string workingFolder)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(workingFolder);
        return containerFolder.Length == 0 ? "" : Path.Combine(IsolatedToolFolders.SetFolder(containerFolder, workingFolder), Subfolder);
    }

    /// <summary>
    /// Writes the file (only when its text differs) and returns its folder; null with no container folder or on a failure (logged). Every step
    /// below the container's folder is one the container can write, so a link at any of them is taken out first (<see cref="ContainerLinks"/>),
    /// and the file is written through <see cref="ContainerFileWrite"/>, which refuses a handle that a link planted since leads out (2026-12-10).
    /// </summary>
    public static string? Write(string containerFolder, string workingFolder)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(workingFolder);
        if (containerFolder.Length == 0)
        {
            return null;
        }

        string set = IsolatedToolFolders.SetFolder(containerFolder, workingFolder);
        string folder = Path.Combine(set, Subfolder);
        string file = Path.Combine(folder, FileName);
        try
        {
            var steps = new List<string>();
            if (!string.Equals(set, containerFolder, StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(Path.Combine(containerFolder, IsolatedToolFolders.PerFolder));
                steps.Add(set);
            }

            steps.Add(folder);
            steps.Add(file);
            foreach (string step in steps)
            {
                ContainerLinks.Unlink(step);
            }

            Directory.CreateDirectory(folder);
            ContainerFileWrite.Write(containerFolder, file, new UTF8Encoding(false).GetBytes(Text));   // by its handle: a link planted since is refused
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, "Shell isolation: Python's startup file wasn't written for the container: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// The <c>PYTHONPATH</c> a launch gets: <paramref name="folder"/> first, then the launch's own value (<c>execute_code</c>'s working directory)
    /// when it has one. The inherited value is joined after both by <see cref="ChildEnvironment.Apply"/>. Pure.
    /// </summary>
    public static string PathFor(string folder, string? launchOwn)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return string.IsNullOrEmpty(launchOwn) ? folder : folder + Path.PathSeparator + launchOwn;
    }
}
