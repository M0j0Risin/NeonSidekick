using NeonSidekick.Shell;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// <see cref="IShellContainerSystem"/> in memory (2026-12-01, the <c>/shell</c> item's verification, and the first unit tests of
/// <see cref="ShellContainer"/>'s prepare and purge, gap review 8's pass 7): containers by name with a made-up SID and a folder under
/// <paramref name="packages"/>, every grant and revoke recorded, deletes that can be made to fail, and every folder local and closed to containers.
/// </summary>
internal sealed class FakeShellContainerSystem(string packages) : IShellContainerSystem
{
    private readonly Dictionary<string, string> _containers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _sids = new(StringComparer.Ordinal);

    /// <summary>The containers that exist now, by name.</summary>
    public IReadOnlyCollection<string> Containers => _containers.Keys;

    /// <summary>Every name a create or find was asked for, in order.</summary>
    public List<string> Created { get; } = [];

    /// <summary>Every delete asked for, in order.</summary>
    public List<string> Deleted { get; } = [];

    /// <summary>Every grant: folder, SID, modify.</summary>
    public List<(string Folder, string Sid, bool Modify)> Grants { get; } = [];

    /// <summary>Every revoke: folder, SID.</summary>
    public List<(string Folder, string Sid)> Revokes { get; } = [];

    /// <summary>How many deletes fail before one works (every one when negative).</summary>
    public int FailDeletes { get; set; }

    public (string? Sid, string Error) CreateOrFind(string name)
    {
        Created.Add(name);
        if (!_containers.TryGetValue(name, out string? sid))
        {
            _containers[name] = sid = SidOf(name);
        }

        return (sid, "");
    }

    /// <summary>A name's SID, the same whether or not its container exists, as Windows derives it (2026-12-24); another name's is another.</summary>
    public string SidOf(string name)
    {
        if (!_sids.TryGetValue(name, out string? sid))
        {
            _sids[name] = sid = "S-1-15-2-" + (_sids.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return sid;
    }

    /// <summary>Every name a find (never a create) was asked for, in order.</summary>
    public List<string> Found { get; } = [];

    public (string? Sid, string? Folder, string Error) Find(string name)
    {
        Found.Add(name);
        string sid = SidOf(name);
        if (!_containers.ContainsKey(name))
        {
            return (sid, null, "no such container");
        }

        return (sid, FolderOverride ?? FolderOf(sid).Folder, "");
    }

    /// <summary>A folder <see cref="Find"/> reports in place of the container's own (2026-12-09: a purge never deletes one not named for it).</summary>
    public string? FolderOverride { get; set; }

    public string? Delete(string name)
    {
        Deleted.Add(name);
        if (FailDeletes != 0)
        {
            FailDeletes = FailDeletes > 0 ? FailDeletes - 1 : FailDeletes;
            return "in use";
        }

        _containers.Remove(name);
        return null;
    }

    public (string? Folder, string Error) FolderOf(string sid)
    {
        string? name = _containers.FirstOrDefault(pair => pair.Value == sid).Key;
        return name is null ? (null, "no such container") : (Path.Combine(packages, name.ToLowerInvariant(), "AC"), "");
    }

    /// <summary>Folders a grant finds missing (2026-12-03, the review's #40), as the real walk reports a deleted folder.</summary>
    public HashSet<string> MissingFolders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public TreeResult Grant(string folder, string sid, bool modify)
    {
        Grants.Add((folder, sid, modify));
        return MissingFolders.Contains(folder) ? new TreeResult("not found", RootMissing: true, false, []) : TreeResult.Done;
    }

    /// <summary>What a folder's revoke answers in place of done (2026-12-25, the review's #3): an unplugged drive, a refusal.</summary>
    public Dictionary<string, TreeResult> RevokeResults { get; } = new(StringComparer.OrdinalIgnoreCase);

    public TreeResult Revoke(string folder, string sid)
    {
        Revokes.Add((folder, sid));
        return RevokeResults.GetValueOrDefault(folder) ?? TreeResult.Done;
    }

    public ShellVolume Volume(string folder) => ShellVolume.Local;

    public ShellFolderAccess Access(string folder) => new(AppPackagesRead: false, CanChangePermissions: true);
}
