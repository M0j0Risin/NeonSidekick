namespace NeonSidekick.Shell;

/// <summary>
/// What a grant or a revoke over a tree did (2026-11-30, the shell sandboxing plan's §4): the root's own failure (with whether the folder is
/// simply gone, or its drive), and every node below it the walk couldn't set, by path and Win32 error, the walk going on past each.
/// </summary>
/// <param name="RootError">Why the root itself couldn't be read or set; null when it was.</param>
/// <param name="RootMissing">The root isn't there on a volume that is (deleted, or moved elsewhere on it).</param>
/// <param name="DriveMissing">The root's volume isn't there (an unplugged drive).</param>
/// <param name="Skipped">The nodes under the root the walk couldn't reach.</param>
public sealed record TreeResult(string? RootError, bool RootMissing, bool DriveMissing, IReadOnlyList<(string Path, uint Error)> Skipped)
{
    /// <summary>A walk that set every node.</summary>
    public static readonly TreeResult Done = new(null, false, false, []);

    /// <summary>Whether the root was set (whatever was skipped below it).</summary>
    public bool Ok => RootError is null;
}

/// <summary>
/// The side effects shell isolation needs on Windows (2026-11-30, the shell sandboxing plan's §4, the gap review's split): make or find a
/// profile's container and read its folder, delete it, grant and revoke its entry over a tree, and read a volume's kind. One seam so
/// <see cref="ShellContainer"/>'s reconcile, holders, record and refusals stay covered on both CI legs over a fake, while
/// <see cref="WindowsShellContainerSystem"/> doing the calls is proven on Windows by the live facts and the smoke.
/// </summary>
public interface IShellContainerSystem
{
    /// <summary>The container <paramref name="name"/>'s SID as a string (made, or found when it exists); null and why when neither worked.</summary>
    (string? Sid, string Error) CreateOrFind(string name);

    /// <summary>
    /// The container <paramref name="name"/>'s SID and folder when it exists, never making it (2026-12-03, the review's #15: the status must not
    /// make a container a purge just deleted); null folder and why when it isn't there or can't be read.
    /// </summary>
    (string? Sid, string? Folder, string Error) Find(string name);

    /// <summary>Deletes the container <paramref name="name"/> (a missing one deletes as success); null when done, else why.</summary>
    string? Delete(string name);

    /// <summary>The container's own local app data folder (its <c>Temp</c> goes under it); null and why when it can't be read.</summary>
    (string? Folder, string Error) FolderOf(string sid);

    /// <summary>Grants <paramref name="sid"/> an inheritable entry on <paramref name="folder"/> and everything under it: modify, or read and execute.</summary>
    TreeResult Grant(string folder, string sid, bool modify);

    /// <summary>Takes every entry naming <paramref name="sid"/> off <paramref name="folder"/> and everything under it.</summary>
    TreeResult Revoke(string folder, string sid);

    /// <summary>The volume <paramref name="folder"/> is on.</summary>
    ShellVolume Volume(string folder);

    /// <summary>Whether every app container may read <paramref name="folder"/> already, and whether this user may change its permissions.</summary>
    ShellFolderAccess Access(string folder);
}
