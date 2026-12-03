using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>
/// The package caches and tool folders an isolated command gets on Windows (2026-12-01, the headless hand run: <c>dotnet build</c> died in its
/// first-run setup, "Access to the path 'C:\Users' is denied", then on <c>%APPDATA%\NuGet\NuGet.Config</c>, since the container can't read or
/// write your user folder; with these variables pointed into the container's folder it built). The user's call, on Claude's recommendation:
/// the app sets them for every AppContainer launch, as <see cref="IsolatedGitConfig"/> sets git's, because the model can't (the path police
/// refuses <c>$env:</c> paths). NuGet's HTTP and plugins caches default under <c>%LOCALAPPDATA%</c> too (Microsoft Learn's NuGet folders table),
/// so they are set as well; <c>NUGET_SCRATCH</c> defaults under <c>%TEMP%</c>, already the container's. A value you set yourself is kept when it
/// is a full path inside the working folder (the container can write there already); anything else is replaced, and a variable the launch sets
/// itself (<c>execute_code</c>'s <c>PYTHONPATH</c>) is never touched. The costs, said in <c>TOOLS.md</c>: an isolated command's first build
/// downloads its packages again, and <c>%APPDATA%</c> is an empty folder, so settings kept there (a private NuGet feed) don't apply. The folders
/// live in the container's own folder, which goes only with the profile (<c>ShellContainer.ForgetProfile</c>, run off the screen's thread, so
/// a large cache's removal never freezes it); turning isolation off keeps them. Since 2026-12-03 (the review's #104, the user's pick) each working
/// folder has its own set, under <c>folders\&lt;name&gt;-&lt;hash&gt;</c> (<see cref="CheckpointStore.BaseName"/>), so nothing one repository's
/// commands write there (a Python <c>.pth</c>, a <c>NuGet.Config</c>, an unpacked package's <c>.targets</c>) runs in another's; each repository
/// downloads its packages once.
/// </summary>
public static class IsolatedToolFolders
{
    /// <summary>
    /// Each variable and its subfolder of the container's folder. Pinned. The packages folder isn't <c>nuget</c> (2026-12-01, the live check): the
    /// container's folder is its own LocalAppData, where NuGet writes <c>NuGet\Migrations</c>, and Windows folder names ignore case.
    /// </summary>
    public static readonly IReadOnlyList<KeyValuePair<string, string>> Folders =
    [
        new("DOTNET_CLI_HOME", "dotnet"),
        new("APPDATA", "Roaming"),
        new("NUGET_PACKAGES", "nuget-packages"),
        new("NUGET_HTTP_CACHE_PATH", "nuget-http"),
        new("NUGET_PLUGINS_CACHE_PATH", "nuget-plugins"),
        new("npm_config_cache", "npm-cache"),
        new("PIP_CACHE_DIR", "pip-cache"),
    ];

    /// <summary>The variables' names, for <see cref="ShellContainment.From"/>'s snapshot of the ones you set.</summary>
    public static IEnumerable<string> Names => Folders.Select(folder => folder.Key);

    /// <summary>The subfolder of the container's folder that holds the per-working-folder sets.</summary>
    public const string PerFolder = "folders";

    /// <summary>Where <paramref name="workingFolder"/>'s set lives under <paramref name="containerFolder"/> (the container's own folder when the working folder isn't a full path). Pure.</summary>
    public static string SetFolder(string containerFolder, string workingFolder)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(workingFolder);
        return Path.IsPathFullyQualified(workingFolder) ? Path.Combine(containerFolder, PerFolder, CheckpointStore.BaseName(workingFolder)) : containerFolder;
    }

    /// <summary>
    /// The variables to set for an isolated launch: each of <see cref="Folders"/> under <paramref name="workingFolder"/>'s set in <paramref name="containerFolder"/>
    /// (<see cref="SetFolder"/>), but for a value in
    /// <paramref name="inherited"/> that is a full path inside <paramref name="workingFolder"/> (both sides normalized: <c>IsInside</c> compares
    /// by spelling, so <c>repo\..\other</c> must not pass). Nothing with no container folder. Pure.
    /// </summary>
    public static IReadOnlyDictionary<string, string> For(string containerFolder, string workingFolder, IReadOnlyDictionary<string, string> inherited)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(workingFolder);
        ArgumentNullException.ThrowIfNull(inherited);
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (containerFolder.Length == 0)
        {
            return variables;
        }

        string? root = Path.IsPathFullyQualified(workingFolder) ? ShellContainment.Trim(Path.GetFullPath(workingFolder)) : null;
        string set = SetFolder(containerFolder, workingFolder);
        foreach (var (name, subfolder) in Folders)
        {
            if (root is not null && inherited.TryGetValue(name, out string? own) && Kept(own, root))
            {
                continue;
            }

            variables[name] = Path.Combine(set, subfolder);
        }

        return variables;
    }

    /// <summary>Makes each of <see cref="Folders"/> in <paramref name="workingFolder"/>'s set under <paramref name="containerFolder"/>, best effort: a failure is logged, never a refusal (the tool makes its own).</summary>
    public static void Ensure(string containerFolder, string workingFolder)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(workingFolder);
        string set = SetFolder(containerFolder, workingFolder);
        foreach (var (_, subfolder) in Folders)
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(set, subfolder));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: couldn't make the container's " + subfolder + " folder: " + ex.Message);
            }
        }
    }

    private static bool Kept(string value, string root)
    {
        if (!Path.IsPathFullyQualified(value))
        {
            return false;
        }

        try
        {
            return WorkingDirectory.IsInside(root, Path.GetFullPath(value));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
