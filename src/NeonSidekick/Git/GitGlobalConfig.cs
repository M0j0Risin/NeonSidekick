using System.Text;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Git;

/// <summary>
/// Your global git settings, read from the files themselves (2026-12-01): <c>~/.config/git/config</c>, then <c>~/.gitconfig</c>, the later
/// winning, as git reads its XDG and global levels. For the short list an isolated command's small config carries (<c>Shell.IsolatedGitConfig</c>),
/// which the container can't read for itself. Not LibGit2Sharp: its read outside a repository (<c>Configuration.BuildFrom</c>) came back empty
/// in the published (NativeAOT) build while it worked under the tests' JIT, so the name and email fell to the GitLib fallback and
/// <c>init.defaultBranch</c> went missing (the hand run, the container's written config). Only plain <c>section.name</c> keys are read;
/// <c>[include]</c> isn't followed, and a section with a subsection (<c>[credential "…"]</c>) is skipped.
/// </summary>
public static class GitGlobalConfig
{
    /// <summary>
    /// Each of <paramref name="keys"/> set in <paramref name="userFolder"/>'s global git files, by key (case as asked); nothing when none is readable.
    /// Where git reads them (2026-12-03, the review's #37): <c>$XDG_CONFIG_HOME/git/config</c> when <paramref name="xdgConfigHome"/> is set (else
    /// <c>~/.config/git/config</c>), then <c>$HOME/.gitconfig</c> (<paramref name="home"/>, else the user folder).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Read(IEnumerable<string> keys, string userFolder, string? home = null, string? xdgConfigHome = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(userFolder);
        var wanted = keys.ToDictionary(key => key.ToLowerInvariant(), key => key, StringComparer.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (userFolder.Length == 0)
        {
            return values;
        }

        string xdg = string.IsNullOrEmpty(xdgConfigHome) ? Path.Combine(userFolder, ".config") : xdgConfigHome;
        foreach (string file in new[] { Path.Combine(xdg, "git", "config"), Path.Combine(string.IsNullOrEmpty(home) ? userFolder : home, ".gitconfig") })
        {
            try
            {
                if (!File.Exists(file))
                {
                    continue;
                }

                foreach (var (key, value) in Parse(File.ReadAllText(file)))
                {
                    if (wanted.TryGetValue(key, out string? asked))
                    {
                        values[asked] = value;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Debug("git", "Couldn't read " + file + ": " + ex.Message);
            }
        }

        return values;
    }

    /// <summary>
    /// The <c>section.name</c> entries of a git config file's text, in order, the key lower-cased (git's sections and names ignore case). A
    /// name alone is <c>true</c>; quotes keep spaces and <c>#</c>/<c>;</c>; <c>\"</c>, <c>\\</c>, <c>\n</c>, <c>\t</c> and <c>\b</c> are
    /// unescaped; a trailing <c>\</c> joins the next line. Pure.
    /// </summary>
    public static IEnumerable<(string Key, string Value)> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? section = null;
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimStart();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                int close = line.IndexOf(']', StringComparison.Ordinal);
                string header = close < 0 ? "" : line[1..close].Trim();
                // A subsection ([credential "x"], or the old [section.sub]) is never one of ours.
                section = header.Length == 0 || header.Contains('"', StringComparison.Ordinal) || header.Contains('.', StringComparison.Ordinal) || header.Contains(' ', StringComparison.Ordinal)
                    ? null : header.ToLowerInvariant();
                line = close < 0 ? "" : line[(close + 1)..].TrimStart();
                if (line.Length == 0 || line[0] is '#' or ';')
                {
                    continue;
                }
            }

            int eq = line.IndexOf('=', StringComparison.Ordinal);
            string name = (eq < 0 ? line : line[..eq]).Trim();
            int comment = eq < 0 ? name.IndexOfAny(['#', ';']) : -1;
            if (comment >= 0)
            {
                name = name[..comment].Trim();
            }

            if (section is null || name.Length == 0)
            {
                continue;
            }

            if (eq < 0)
            {
                yield return (section + "." + name.ToLowerInvariant(), "true");
                continue;
            }

            string raw = line[(eq + 1)..];
            while (raw.TrimEnd().EndsWith('\\') && !raw.TrimEnd().EndsWith("\\\\", StringComparison.Ordinal) && i + 1 < lines.Length)
            {
                raw = raw.TrimEnd()[..^1] + lines[++i];
            }

            yield return (section + "." + name.ToLowerInvariant(), Value(raw));
        }
    }

    private static string Value(string raw)
    {
        var sb = new StringBuilder();
        bool quoted = false;
        int keep = 0;   // the length up to the last character that was quoted or not a space, so trailing spaces outside quotes go
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '"')
            {
                quoted = !quoted;
                keep = sb.Length;
                continue;
            }

            if (!quoted && c is '#' or ';')
            {
                break;
            }

            if (c == '\\' && i + 1 < raw.Length)
            {
                char next = raw[++i];
                sb.Append(next switch { 'n' => '\n', 't' => '\t', 'b' => '\b', _ => next });
                keep = sb.Length;
                continue;
            }

            if (sb.Length == 0 && !quoted && c is ' ' or '\t')
            {
                continue;   // leading space
            }

            sb.Append(c);
            if (quoted || c is not (' ' or '\t'))
            {
                keep = sb.Length;
            }
        }

        return sb.ToString(0, keep);
    }
}
