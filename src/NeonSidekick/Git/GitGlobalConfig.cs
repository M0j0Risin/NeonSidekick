using LibGit2Sharp;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Git;

/// <summary>
/// Your git settings outside any repository, read in-process through LibGit2Sharp (2026-12-01): the system, XDG and global files, the highest
/// level winning, as git itself reads them. For the short list an isolated command's small config carries (<c>Shell.IsolatedGitConfig</c>),
/// which the container can't read for itself.
/// </summary>
public static class GitGlobalConfig
{
    /// <summary>Each of <paramref name="keys"/> that is set, by key; nothing when the settings can't be read (logged).</summary>
    public static IReadOnlyDictionary<string, string> Read(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var config = Configuration.BuildFrom(null);
            foreach (string key in keys)
            {
                if (config.Get<string>(key)?.Value is { Length: > 0 } value)
                {
                    values[key] = value;
                }
            }
        }
        catch (Exception ex) when (ex is LibGit2SharpException or InvalidOperationException or DllNotFoundException)
        {
            DiagnosticLog.Debug("git", "Couldn't read the global git settings: " + ex.Message);
        }

        return values;
    }
}
