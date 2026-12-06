namespace NeonSidekick.Files;

/// <summary>
/// The working directory behind <c>/tree</c>'s pane (<c>/browse</c>'s 2026-10-09 to 2026-12-05, the user's ask: <c>/tree</c>'s reach, <c>/cwd browse</c>'s pane):
/// one root, the sandbox's, and under each folder its subfolders and then its files, each list in
/// <see cref="StringComparer.OrdinalIgnoreCase"/> order. What is listed follows <c>File browser/tree mode</c> as <c>/tree</c> does —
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
    private readonly Dictionary<string, long> _sizes = new(StringComparer.Ordinal);

    /// <param name="root">The sandbox's root, a full path (<see cref="WorkingDirectory.Root"/>).</param>
    /// <param name="visibility">What <c>File browser/tree mode</c> lists.</param>
    public SandboxEntries(string root, FileBrowserVisibility visibility)
    {
        ArgumentNullException.ThrowIfNull(root);
        _root = root;
        _showHidden = visibility == FileBrowserVisibility.ShowHidden;
    }

    public IReadOnlyList<string> Roots() => [_root];

    public IReadOnlyList<string> Children(string path) =>
        List(new DirectoryInfo(path).EnumerateDirectories(), info => !string.Equals(info.Name, ".git", StringComparison.OrdinalIgnoreCase));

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
