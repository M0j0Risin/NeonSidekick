using System.Text;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// Git's settings for an isolated command on Windows (2026-12-01, the isolation hand run: the container can't read your user folder, so git warned
/// "unable to access '~/.gitconfig'" and ran with no name or email). The user's call, after a full copy was built first: only a short list of
/// keys, read by the app itself from your global git files (<c>Git.GitGlobalConfig</c>, outside the container) and written as a small config in the container's own folder, so aliases,
/// credential helpers, <c>url.…insteadOf</c> rewrites (which may hold a token) and includes never reach an isolated command. The list:
/// <see cref="Keys"/> and <c>core.excludesFile</c>, whose file is copied in (without it, <c>git status</c> shows what you ignore and a
/// <c>git add -A</c> commits it). A name or email set nowhere falls back to <i>GitLib user name</i> and <i>GitLib user email</i>.
/// The command gets <c>GIT_CONFIG_GLOBAL</c> at the small config (a global one: a repository's own <c>user.email</c> still wins, which the
/// <c>GIT_AUTHOR_*</c> variables wouldn't allow) and <c>XDG_CONFIG_HOME</c> at an empty folder, so git doesn't warn about
/// <c>~/.config/git</c>. Nothing in your user folder changes; a <c>git config --global</c> inside writes the small config, which the next
/// start writes again. Best effort: a failure keeps the last files and is logged, never a refusal.
/// </summary>
public static class IsolatedGitConfig
{
    /// <summary>The variables an isolated command gets. Pinned.</summary>
    public const string GlobalVariable = "GIT_CONFIG_GLOBAL";
    public const string XdgVariable = "XDG_CONFIG_HOME";

    /// <summary>The keys carried as they are (each <c>section.name</c>). Pinned.</summary>
    public static readonly IReadOnlyList<string> Keys = ["user.name", "user.email", "core.autocrlf", "core.eol", "init.defaultBranch"];

    /// <summary>The global ignore file's key: its file is copied in and the key points at the copy.</summary>
    public const string ExcludesKey = "core.excludesFile";

    /// <summary>An ignore file larger than this isn't copied.</summary>
    public const long MaxFileBytes = 1024 * 1024;

    /// <summary>Every key the app reads for the small config.</summary>
    public static IReadOnlyList<string> ReadKeys => [.. Keys, ExcludesKey];

    /// <summary>
    /// The two variables <see cref="Mirror"/> sets, without writing anything (2026-12-01, <c>/shell env</c>): <see cref="GlobalVariable"/> at the
    /// small config, <see cref="XdgVariable"/> at its empty folder. Nothing with no container folder. Pure.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Paths(string containerFolder)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (containerFolder.Length > 0)
        {
            string root = Path.Combine(containerFolder, "git");
            variables[GlobalVariable] = Path.Combine(root, "gitconfig");
            variables[XdgVariable] = Path.Combine(root, "xdg");
        }

        return variables;
    }

    /// <summary>
    /// Writes the small config (and the ignore file's copy) under <paramref name="containerFolder"/><c>\git</c> and returns the variables that point
    /// git at them. <paramref name="global"/> is your global git settings by key (the app's read; the tests' table); with no container folder,
    /// nothing.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Mirror(string containerFolder, string userFolder, string fallbackName, string fallbackEmail, IReadOnlyDictionary<string, string> global,
        string? home = null, string? xdgConfigHome = null)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(userFolder);
        ArgumentNullException.ThrowIfNull(global);
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (containerFolder.Length == 0)
        {
            return variables;
        }

        string root = Path.Combine(containerFolder, "git");
        string config = Path.Combine(root, "gitconfig");
        string ignore = Path.Combine(root, "ignore");
        string xdg = Path.Combine(root, "xdg");
        try
        {
            // The container can write its own folder: a link it planted here would carry these writes out of it (2026-12-03, the review's #51).
            foreach (string path in new[] { root, xdg, config, ignore })
            {
                ContainerLinks.Unlink(path);
            }

            Directory.CreateDirectory(xdg);
            bool ignoreCopied = CopyOrClear(containerFolder, ExcludesSource(global, userFolder, home, xdgConfigHome, ForbiddenSources(userFolder)), ignore);
            string text = ConfigText(global, fallbackName ?? "", fallbackEmail ?? "", ignoreCopied ? ignore : null);
            ContainerFileWrite.Write(containerFolder, config, new UTF8Encoding(false).GetBytes(text));   // by its handle (2026-12-10, review #17)
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, "Shell isolation: git's settings weren't written for the container: " + ex.Message);
        }

        variables[GlobalVariable] = config;
        variables[XdgVariable] = xdg;
        return variables;
    }

    /// <summary>
    /// The small config's text: each of <see cref="Keys"/> that <paramref name="global"/> has (the name and email from the fallbacks when it
    /// hasn't), and <c>core.excludesFile</c> at <paramref name="ignoreCopy"/>; a value holding a line break or NUL is left out. Pure.
    /// </summary>
    public static string ConfigText(IReadOnlyDictionary<string, string> global, string fallbackName, string fallbackEmail, string? ignoreCopy)
    {
        ArgumentNullException.ThrowIfNull(global);
        var values = new List<(string Section, string Name, string Value)>();
        foreach (string key in Keys)
        {
            string? value = global.TryGetValue(key, out var set) && set.Length > 0 ? set
                : key == "user.name" && fallbackName.Length > 0 ? fallbackName
                : key == "user.email" && fallbackEmail.Length > 0 ? fallbackEmail
                : null;
            if (value is not null)
            {
                int dot = key.IndexOf('.', StringComparison.Ordinal);
                values.Add((key[..dot], key[(dot + 1)..], value));
            }
        }

        if (ignoreCopy is not null)
        {
            values.Add(("core", "excludesFile", ignoreCopy.Replace('\\', '/')));
        }

        var sb = new StringBuilder("# Written by NeonSidekick for isolated commands; replaced at each start.\n");
        foreach (var section in values.Where(v => v.Value.IndexOfAny(['\n', '\r', '\0']) < 0).GroupBy(v => v.Section, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append('[').Append(section.Key).Append("]\n");
            foreach (var (_, name, value) in section)
            {
                sb.Append('\t').Append(name).Append(" = \"").Append(value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n");
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Where the global ignore file is: <c>core.excludesFile</c> (a leading <c>~/</c> under <paramref name="home"/>, else <paramref name="userFolder"/>),
    /// else git's default, <c>$XDG_CONFIG_HOME/git/ignore</c> or <c>~/.config/git/ignore</c> (2026-12-03, the review's #37). Null for none, and
    /// for a file under one of <paramref name="forbidden"/> or whose real path lands there (2026-12-03, the review's #95/#100: a
    /// <c>core.excludesFile</c> naming <c>~/.ssh/id_ed25519</c> would copy the key into the container).
    /// </summary>
    public static string? ExcludesSource(IReadOnlyDictionary<string, string> global, string userFolder, string? home = null, string? xdgConfigHome = null, IReadOnlyList<string>? forbidden = null)
    {
        ArgumentNullException.ThrowIfNull(global);
        ArgumentNullException.ThrowIfNull(userFolder);
        string tilde = string.IsNullOrEmpty(home) ? userFolder : home;
        string? source;
        if (global.TryGetValue(ExcludesKey, out var set) && set.Length > 0)
        {
            source = set.StartsWith("~/", StringComparison.Ordinal) || set.StartsWith("~\\", StringComparison.Ordinal)
                ? tilde.Length == 0 ? null : Path.Combine(tilde, set[2..])
                : Path.IsPathRooted(set) ? set : tilde.Length == 0 ? null : Path.Combine(tilde, set);
        }
        else
        {
            source = !string.IsNullOrEmpty(xdgConfigHome) ? Path.Combine(xdgConfigHome, "git", "ignore")
                : userFolder.Length == 0 ? null : Path.Combine(userFolder, ".config", "git", "ignore");
        }

        if (source is null || forbidden is null || forbidden.Count == 0)
        {
            return source;
        }

        string full;
        try
        {
            full = Path.GetFullPath(source);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        string real = Files.WorkingDirectory.FinalPath(full);
        bool refused = forbidden.Where(folder => !string.IsNullOrEmpty(folder)).Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)))
            .Any(folder => Files.WorkingDirectory.IsInside(folder, full) || Files.WorkingDirectory.IsInside(folder, real));
        if (refused)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: the global ignore file " + source + " is in a credential folder or the app's files; not copied");
            return null;
        }

        return source;
    }

    /// <summary>Where a global ignore file is never copied from: the credential folders, the app's home and its install folder.</summary>
    private static IReadOnlyList<string> ForbiddenSources(string userFolder)
    {
        var folders = new List<string>();
        if (userFolder.Length > 0)
        {
            folders.AddRange(CredentialFolders.Under(userFolder, OperatingSystem.IsWindows()));
        }

        foreach (string? app in new[] { Files.WriteGuard.HomeFolder(), Files.WriteGuard.InstallFolder() })
        {
            if (!string.IsNullOrEmpty(app))
            {
                folders.Add(app);
            }
        }

        return folders;
    }

    /// <summary>
    /// Copies <paramref name="source"/> to <paramref name="target"/> when it changed; no source (or an oversized one) deletes a stale copy. Whether
    /// a copy is there. Since 2026-12-10 (review #17) the bytes go through <see cref="ContainerFileWrite"/> and the time is set on its handle, never
    /// by path, so a link planted since the links were taken out is refused.
    /// </summary>
    private static bool CopyOrClear(string containerFolder, string? source, string target)
    {
        var info = source is null ? null : new FileInfo(source);
        if (info is null || !info.Exists || info.Length > MaxFileBytes)
        {
            if (File.Exists(target))
            {
                File.Delete(target);
            }

            return false;
        }

        var copied = new FileInfo(target);
        if (!(copied.Exists && copied.Length == info.Length && copied.LastWriteTimeUtc == info.LastWriteTimeUtc))
        {
            ContainerFileWrite.Write(containerFolder, target, File.ReadAllBytes(info.FullName), info.LastWriteTimeUtc);
        }

        return true;
    }
}
