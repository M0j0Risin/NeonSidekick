namespace NeonSidekick.Shell;

/// <summary>
/// Node's flags for an isolated command on Windows (2026-12-03, the user's hand run of the published 6bab5d2a: <c>/shell doctor</c>'s npm row failed
/// with <c>node:fs:2745</c>, and <c>/cmd node t.js</c> in <c>C:\MyProject3</c> with <c>Error: EPERM: operation not permitted, lstat 'C:\'</c>). Node's
/// module loader takes a script's real path (<c>realpathSync</c>), which on Windows starts by reading the drive's root, and no app container may read
/// <c>C:\</c>, so every isolated <c>node script.js</c> and npm failed. <c>--preserve-symlinks --preserve-symlinks-main</c> skip that step (the user's
/// hand run: <c>npm --version</c> and <c>node t.js</c> both ran with them). The user's call, on Claude's recommendation: the app adds them to
/// <c>NODE_OPTIONS</c> for every AppContainer launch, after your own value, as it sets the tool folders (<see cref="IsolatedToolFolders"/>). The
/// cost, said in <c>TOOLS.md</c>: a package linked into <c>node_modules</c> (pnpm's layout, <c>npm link</c>) resolves its own imports from the link,
/// not its real folder. A Mac's sandbox reads the root, so it never needs them. Pure.
/// </summary>
public static class IsolatedNodeOptions
{
    /// <summary>The variable. Pinned.</summary>
    public const string Variable = "NODE_OPTIONS";

    /// <summary>The flags added. Pinned.</summary>
    public static readonly IReadOnlyList<string> Flags = ["--preserve-symlinks", "--preserve-symlinks-main"];

    /// <summary>
    /// <paramref name="own"/> (your value, or the launch's; null or blank for none) with each of <see cref="Flags"/> it doesn't hold already appended,
    /// one blank apart.
    /// </summary>
    public static string For(string? own)
    {
        string value = (own ?? "").Trim();
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (string flag in Flags)
        {
            if (!words.Contains(flag, StringComparer.Ordinal))
            {
                value = value.Length == 0 ? flag : value + " " + flag;
            }
        }

        return value;
    }
}
