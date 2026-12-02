namespace NeonSidekick.Files;

/// <summary>
/// <c>/cwd</c>'s path list (2026-10-05, the user's ask: <c>/cwd D:\</c> lists the folders under <c>D:\</c>): the folders of
/// any local drive, not the sandbox's — <c>/cwd</c> takes a full path, and <see cref="WorkingDirectory.Complete"/> reaches
/// nothing outside the working directory. The typed text up to its last <c>\</c> or <c>/</c> is the folder, kept as typed so
/// a pick replaces the whole argument; the rest is a name prefix. One level only (no subtree walk, unlike the <c>@</c> list:
/// a drive's tree is too big to walk per keystroke), folders only, by name ignoring case, each row the folder text, the
/// name and the separator the user typed last (<c>\</c> unless a <c>/</c>), so the folder mode sees a folder. A bare
/// <c>X:</c> offers <c>X:\</c> when that drive is there. What is hidden follows the folder picker's
/// <see cref="FileBrowserVisibility"/> (<see cref="FileSystemFolders.IsShown(DirectoryInfo)"/>), so the list and
/// <c>/cwd browse</c> show the same folders. A UNC path and a mapped network drive list nothing: the list is read on the
/// input row's thread at each keystroke, and a slow share would stall typing. The same holds for an optical drive (a disc
/// spinning up takes seconds) and a path that passes through a symbolic link to a share or one of those drives (2026-10-06,
/// the code review's catch: the drive letter's type alone let both through); each folder of the typed path is looked at
/// from the root down, so nothing past such a link is read. A folder that is missing, a file or unreadable lists nothing.
/// </summary>
public static class FolderCompleter
{
    /// <summary>The rows <paramref name="typed"/> completes to; at most <see cref="WorkingDirectory.MaxMentionMatches"/>, the read stopping after <see cref="WorkingDirectory.MaxMentionVisited"/> folders (either cut sets <c>Truncated</c>).</summary>
    public static MentionResult Complete(string typed, FileBrowserVisibility visibility = FileBrowserVisibility.HideHidden)
    {
        string text = (typed ?? "").TrimStart();
        if (!OperatingSystem.IsWindows())
        {
            return CompleteUnix(text, visibility);
        }

        if (!IsDrivePath(text))
        {
            return Nothing;
        }

        string root = char.ToUpperInvariant(text[0]) + @":\";
        if (IsSlowDrive(root))
        {
            return Nothing;
        }

        if (text.Length == 2)
        {
            return Directory.Exists(root) ? new MentionResult(FileOutcome.Ok, [text + @"\"], false) : Nothing;
        }

        int cut = text.LastIndexOfAny(['\\', '/']);
        return List(text[..(cut + 1)], text[(cut + 1)..], text[cut], visibility);
    }

    /// <summary>
    /// The list off Windows (2026-10-06, the user's report: <c>/cwd</c> listed nothing on a Mac): an absolute path, <c>/</c> its
    /// one separator, the folder up to the last <c>/</c> and the rest a name prefix, as a drive path is on Windows. A path on a
    /// network or optical volume, or under the automounter's <c>/net</c> and <c>/Network</c>, lists nothing, for the same reason a
    /// share does there (<see cref="IsSlowUnixPath"/>). <c>~</c> is not the home folder here: <c>/cwd ~</c> is the default folder.
    /// </summary>
    private static MentionResult CompleteUnix(string text, FileBrowserVisibility visibility)
    {
        if (!IsMachinePath(text))
        {
            return Nothing;
        }

        int cut = text.LastIndexOf('/');
        string folder = text[..(cut + 1)];
        return IsSlowUnixPath(folder) ? Nothing : List(folder, text[(cut + 1)..], '/', visibility);
    }

    /// <summary>The folders under <paramref name="folder"/> (as typed, ending in its separator) whose names start with <paramref name="prefix"/>, each a row ending in <paramref name="separator"/>.</summary>
    private static MentionResult List(string folder, string prefix, char separator, FileBrowserVisibility visibility)
    {
        try
        {
            if (PassesSlowLink(folder))
            {
                return Nothing;
            }

            var directory = new DirectoryInfo(folder);
            if (!directory.Exists)
            {
                return Nothing;
            }

            var names = new List<string>();
            bool truncated = false;
            int seen = 0;
            foreach (var child in directory.EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None }))   // IsShown decides what is hidden
            {
                if (++seen > WorkingDirectory.MaxMentionVisited)
                {
                    truncated = true;
                    break;
                }

                if (child.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && (visibility == FileBrowserVisibility.ShowHidden || FileSystemFolders.IsShown(child)))
                {
                    names.Add(child.Name);
                }
            }

            names.Sort(StringComparer.OrdinalIgnoreCase);
            if (names.Count > WorkingDirectory.MaxMentionMatches)
            {
                names.RemoveRange(WorkingDirectory.MaxMentionMatches, names.Count - WorkingDirectory.MaxMentionMatches);
                truncated = true;
            }

            return new MentionResult(FileOutcome.Ok, names.Select(name => folder + name + separator).ToList(), truncated);
        }
        catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
        {
            return new MentionResult(FileOutcome.Failed, [], false, ex.Message);
        }
    }

    /// <summary>
    /// Whether <paramref name="text"/> is a path <see cref="Complete"/> lists: on Windows one that starts as a drive path
    /// (<see cref="IsDrivePath"/>), elsewhere an absolute one (2026-10-06, the Mac). Until then <c>/cwd</c> shows its words.
    /// </summary>
    public static bool IsMachinePath(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return OperatingSystem.IsWindows() ? IsDrivePath(text) : text.StartsWith('/');
    }

    /// <summary>Whether <paramref name="text"/> starts as a drive path: a letter and a colon, then nothing or a separator. Pure.</summary>
    public static bool IsDrivePath(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length >= 2 && char.IsAsciiLetter(text[0]) && text[1] == ':' && (text.Length == 2 || text[2] is '\\' or '/');
    }

    private static readonly MentionResult Nothing = new(FileOutcome.Ok, [], false);

    /// <summary>
    /// Whether a link's target is somewhere a read could stall: a UNC path (<c>\\server\share</c>, <c>\\?\UNC\…</c>,
    /// <c>UNC\…</c> as a link's substitute name has it), or a path on a network or optical drive. <c>\\?\</c> and <c>\??\</c>
    /// before a drive path are looked through. Relative targets are the caller's to make full.
    /// </summary>
    public static bool IsSlowTarget(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        string t = target;
        foreach (string prefix in new[] { @"\\?\", @"\??\", @"\\.\" })
        {
            if (t.StartsWith(prefix, StringComparison.Ordinal))
            {
                t = t[prefix.Length..];
                break;
            }
        }

        if (t.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) || t.StartsWith(@"\\", StringComparison.Ordinal) || t.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        if (!OperatingSystem.IsWindows() && t.StartsWith('/'))
        {
            return IsSlowUnixPath(t);
        }

        return t.Length >= 2 && char.IsAsciiLetter(t[0]) && t[1] == ':' && IsSlowDrive(char.ToUpperInvariant(t[0]) + @":\");
    }

    /// <summary>
    /// Off Windows, whether reading <paramref name="path"/> could stall: under the automounter's <c>/net</c> or <c>/Network</c>
    /// (a lookup there can wait on a server), or on a network or optical volume (<see cref="DriveInfo"/> of the path reads the
    /// type of the file system holding it: smbfs, nfs, afpfs, webdav, cd9660…). A path that is not there is not slow.
    /// </summary>
    public static bool IsSlowUnixPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (string automount in new[] { "/net", "/Network" })
        {
            if (path.Equals(automount, StringComparison.OrdinalIgnoreCase) || path.StartsWith(automount + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string probe = path;
        while (probe.Length > 1 && !Directory.Exists(probe))
        {
            probe = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(probe)) ?? "/";
        }

        return IsSlowDrive(probe);
    }

    // Each folder of the path from the root down: a link whose target is slow ends the walk before anything under it is read.
    private static bool PassesSlowLink(string folder)
    {
        string root = Path.GetPathRoot(folder) ?? "";
        string[] parts = folder[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        string path = root;
        foreach (string part in parts)
        {
            path = Path.Combine(path, part);
            var info = new DirectoryInfo(path);
            if (!info.Exists)
            {
                return false;   // nothing to list below a missing folder
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 && IsSlowChain(path, root))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The most links followed from one folder (2026-10-22, review M7).</summary>
    public const int MaxLinkHops = 8;

    /// <summary>
    /// Whether the link at <paramref name="path"/>, or any link its target leads to, points somewhere slow (2026-10-22, review M7: only the
    /// first hop was read, so a link to a local link to a share passed and the share was walked on the input thread). Each hop reads only
    /// the link itself; a hop that is slow ends the walk before it is read; past <see cref="MaxLinkHops"/> the chain counts as slow.
    /// </summary>
    private static bool IsSlowChain(string path, string root)
    {
        string at = path;
        for (int hop = 0; hop < MaxLinkHops; hop++)
        {
            var info = new DirectoryInfo(at);
            if ((info.Attributes & FileAttributes.ReparsePoint) == 0 || info.LinkTarget is not { Length: > 0 } target)
            {
                return false;
            }

            string full = Path.IsPathFullyQualified(target) || target.StartsWith(@"\??\", StringComparison.Ordinal) ? target : Path.GetFullPath(target, Path.GetDirectoryName(at) ?? root);
            if (IsSlowTarget(full))
            {
                return true;
            }

            if (full.StartsWith(@"\??\", StringComparison.Ordinal))
            {
                full = full[4..];
            }

            if (!Directory.Exists(full))
            {
                return false;
            }

            at = full;
        }

        return true;
    }

    private static bool IsSlowDrive(string root)
    {
        try
        {
            return new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
