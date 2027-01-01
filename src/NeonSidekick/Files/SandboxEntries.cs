namespace NeonSidekick.Files;

/// <summary>
/// The working directory behind <c>/tree</c>'s pane (<c>/browse</c>'s 2026-10-09 to 2026-12-05, the user's ask: <c>/tree</c>'s reach, <c>/cwd browse</c>'s pane):
/// one root, the sandbox's, and under each folder its subfolders and then its files, each list in
/// <see cref="StringComparer.OrdinalIgnoreCase"/> order. What is listed follows <c>File › Hidden files</c> as <c>/tree</c> does —
/// under <see cref="FileBrowserVisibility.HideHidden"/> a hidden or system entry and every dot-name is left out
/// (<see cref="FileSystemFolders.IsShown(string, FileAttributes)"/>) — and a <c>.git</c> folder is left out either way, as
/// <c>/tree</c> leaves it. A link or junction is never listed (the walks' <c>ReparsePoint</c> skip), so the tree never shows a
/// name from outside the root; an open goes through <see cref="WorkingDirectory.Open"/> all the same. Access failures propagate:
/// the tree turns them into a denied node. Since 2026-12-05 <c>/tree</c>'s pane and <c>/vault</c>'s read it, and each file's length is kept
/// from the listing for the sizes (<see cref="Size"/>).
/// </summary>
public sealed class SandboxEntries : IFolderSource
{
    private readonly string _root;
    private readonly bool _showHidden;
    private readonly string? _leaveOut;
    private readonly Dictionary<string, long> _sizes = new(StringComparer.Ordinal);

    /// <param name="root">The sandbox's root, a full path (<see cref="WorkingDirectory.Root"/>).</param>
    /// <param name="visibility">What <c>File › Hidden files</c> lists.</param>
    /// <param name="leaveOut">A folder under the root that is never listed, its full path in the root's spelling: the profile's downloads folder (<see cref="WorkingDirectory.DownloadsUnder"/>, 2027-01-01).</param>
    public SandboxEntries(string root, FileBrowserVisibility visibility, string? leaveOut = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        _root = root;
        _leaveOut = leaveOut;
        _showHidden = visibility == FileBrowserVisibility.ShowHidden;
    }

    public IReadOnlyList<string> Roots() => [_root];

    public IReadOnlyList<string> Children(string path) =>
        List(new DirectoryInfo(path).EnumerateDirectories(), info => !string.Equals(info.Name, ".git", StringComparison.OrdinalIgnoreCase)
            && !(_leaveOut is { } left && string.Equals(info.FullName, left, CaseRule.Comparison(path))));

    public IReadOnlyList<string> Files(string path) => List(new DirectoryInfo(path).EnumerateFiles(), info =>
    {
        _sizes[info.FullName] = info.Length;
        return true;
    });

    public long? Size(string path) => _sizes.TryGetValue(path, out long length) ? length : null;

    public bool Exists(string path) => Directory.Exists(path);

    private List<string> List<T>(IEnumerable<T> entries, Func<T, bool> keep)
        where T : FileSystemInfo
    {
        var list = new List<string>();
        foreach (var info in entries)
        {
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !keep(info))
            {
                continue;
            }

            if (_showHidden || FileSystemFolders.IsShown(info.Name, info.Attributes))
            {
                list.Add(info.FullName);
            }
        }

        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }
}
