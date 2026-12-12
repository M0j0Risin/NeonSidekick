using System.IO.Enumeration;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>What the tripwire found, each with a sentence of its own (2026-11-04, review P14-3): "use the app's tools" is false of the install, which no tool changes.</summary>
public enum TrustedFinding
{
    /// <summary><c>.git</c>, <c>.neon</c>, Claude Code's files, the project file or the app's home.</summary>
    Trusted,

    /// <summary>A package's install folder, or the update files inside it.</summary>
    Install,

    /// <summary>A delete or a move of a folder holding the install or the home.</summary>
    HoldsAppFolder,

    /// <summary>A move or a copy onto <c>.agents</c> that would plant a repo's own skills folder (2026-11-24, review #44).</summary>
    ProjectSkills,
}

/// <summary>
/// The trusted files' tripwire (2026-10-22, the fix plan's D8, after the reviews found the shell could do what the file tools refuse): a
/// <c>run_command</c> line, a script file it runs, an <c>execute_code</c> script or a <c>process</c> write that names <c>.git</c>,
/// <c>.neon</c> or <c>.claude</c> (a path segment, not <c>.gitignore</c> or <c>.claudeignore</c>), a <c>.mcp.json</c> (since 2026-11-02,
/// review P12-2: <c>/claude</c> loads both), the project file (<see cref="Llm.ProjectFile.FileNames"/>), the app's home or a package's install folder (2026-11-04, self-update) is
/// refused, the same inputs and callers as <see cref="SqlitePolice"/>, under <c>Shell › Police</c>.
///
/// <para>A <c>git</c> command is read for the install alone (review P9-1): git reaching its own folder is git's business, and <c>git add CLAUDE.md</c> must go on working, but <c>git -C</c> into the install isn't. Words come from <see cref="CommandPrefix"/>'s own reading of each shell, so a quoted run is read whole and a comment, which runs nothing, doesn't trip it (reviews P16-3, P19-4), and a word holding a blank or punctuation is read in pieces too, so <c>os.system("rm -rf .git")</c> and <c>open('.git/config','w')</c> name what they name (reviews P22-3, P22-4). Install checks ask <see cref="WriteGuard"/> itself, identity included, so a package in a home, an 8.3 name, a link, <c>/tmp</c> and NFC can't make the two disagree (reviews P8-4, P16-4, P19-3).</para>
///
/// <para>A tripwire like the others: lexical, it sees the text, not what runs (a name built at run time passes), and says so in TOOLS.md. It's for plain spellings with no false refusals (the user's call, 2026-11-04): the write guard is the real protection. Pure but for the facts and, for a word that could resolve into the install, a look at the disk, each distinct word and folder once, since a script can be 1 MB. Never a look at another computer (review P22-1): a URL's <c>//host/a/b</c> is a UNC path to Windows, and opening it would send the user's credentials there before anyone approved the line.</para>
/// </summary>
public static class TrustedFilesPolice
{
    /// <summary>What a judgement is held to: the app's home (null when none is known), the working directory, a package's install folder (null for none), and the folder the command runs in, for what a relative word means (2026-11-04, reviews P8-3, P16-1), the working directory when none is given.</summary>
    public sealed record Guard(string? Home, string Root, string? InstallFolder = null, string? Workdir = null)
    {
        internal string Base => Workdir ?? Root;

        /// <summary>The tests' seam: each path about to be looked at on disk, so a test can hold that none is on another computer (review P22-1).</summary>
        internal Action<string>? Looked { get; init; }

        /// <summary>Whether the project file is held (2026-12-04, the user's ask: its own jurisdiction, <see cref="PoliceJurisdiction.ProjectFile"/>); off, naming it passes.</summary>
        public bool ProjectFile { get; init; } = true;
    }

    /// <summary>The guard over <paramref name="root"/> with the process's facts, or null while none are set (tests without an app).</summary>
    public static Guard? For(string root, string? workdir = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return WriteGuard.Facts is { } facts ? new Guard(facts.Home(), root, facts.InstallFolder?.Invoke(), workdir) : null;
    }

    /// <summary>The first word of <paramref name="text"/> that names a trusted file or folder, else null.</summary>
    public static string? Find(string text, Guard guard) => Find(text, guard, out _);

    /// <summary>
    /// <see cref="Find(string, Guard)"/>, saying what it found. <paramref name="kind"/> is the shell's name, as a request carries it; one that names no shell (<c>execute_code</c>'s languages) and a script read by PowerShell's rules. A script is cut at its line breaks first (review P16-3): a stray apostrophe in a JavaScript comment would otherwise join the lines after it into one string and hide a program.
    /// </summary>
    public static string? Find(string text, Guard guard, out TrustedFinding finding, string? kind = null, bool isScript = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(guard);
        finding = TrustedFinding.Trusted;
        var shell = ShellKind.PowerShell;
        if (!isScript)
        {
            ShellKinds.TryParse(kind, out shell);
        }

        var judging = new Judging(guard, shell, isScript);
        if (judging.BaseInUpdateFolder())
        {
            finding = TrustedFinding.Install;
            return guard.Base;
        }

        foreach (string line in isScript ? text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries) : [text])
        {
            foreach (string segment in CommandPrefix.Segments(line, shell))
            {
                var words = Words(segment, shell);
                bool git = IsGit(words);
                foreach (string raw in words)
                {
                    foreach (string word in Readings(raw, git))
                    {
                        if (word.Length == 0 || IsSwitch(word, shell))
                        {
                            continue;
                        }

                        foreach (string spelled in Spellings(word, isScript))
                        {
                            foreach (string value in ValuesOf(spelled))
                            {
                                if (!git && NamesTrusted(value, guard, shell, isScript))
                                {
                                    return word;
                                }

                                if (judging.NamesInstall(value))
                                {
                                    finding = TrustedFinding.Install;
                                    return word;
                                }
                            }
                        }
                    }
                }

                if (!git && judging.DropsAppFolder(segment, words) is { } dropped)
                {
                    finding = TrustedFinding.HoldsAppFolder;
                    return dropped;
                }

                // Outside DropsAppFolder's early return (2026-11-24, review #44): it needs neither an install nor a home.
                if (!git && judging.MovesOntoAgents(segment, words) is { } planted)
                {
                    finding = TrustedFinding.ProjectSkills;
                    return planted;
                }
            }
        }

        return null;
    }

    private static readonly char[] WordEdges = ['"', '\'', '`', '(', ')', ';', ',', '&', '|', '{', '}', '[', ']'];

    // The programs a delete or a move of a folder takes, with their aliases, in lower case as CommandPrefix.Of answers (2026-11-04, review P19-5, the user's call).
    private static readonly IReadOnlySet<string> DropPrograms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "rm", "rmdir", "del", "erase", "rd", "ri", "remove-item",
        "mv", "move", "mi", "move-item",
        "ren", "rename", "rni", "rename-item",
    };

    private static readonly IReadOnlySet<string> MovePrograms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "mv", "move", "mi", "move-item", "ren", "rename", "rni", "rename-item",
    };

    // The copies that plant a folder as a move does (2026-11-24, review #44): cp -r tmp .agents made .agents/skills from tmp/skills. Their destination
    // is also the last plain word or -Destination. robocopy stays out (its file list follows the destination): the hash trust is its backstop, as for git.
    private static readonly IReadOnlySet<string> CopyPrograms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "cp", "copy", "xcopy", "cpi", "copy-item",
    };

    private static readonly string[] DestinationOptions = ["-destination", "-newname", "--target-directory"];

    private const string ShortDeleteFlags = "rRfvdiI";

    /// <summary>
    /// A segment's words as its shell reads them. A word read to the end from an unbalanced apostrophe is read again split at blanks (review P16-3): in <c>echo don't touch .git/x</c> the apostrophe is literal to a reader, and it mustn't hide the rest.
    /// </summary>
    private static List<string> Words(string segment, ShellKind shell)
    {
        var tokens = CommandPrefix.Tokens(segment, shell, out bool lastIsOpen);
        if (lastIsOpen && tokens.Count > 0)
        {
            string open = tokens[^1];
            tokens.RemoveAt(tokens.Count - 1);
            tokens.AddRange(open.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        return tokens;
    }

    /// <summary>
    /// What to read of one word (2026-11-05, reviews P22-3, P22-4): the word whole, so <c>--out="C:/My Apps/x.dll"</c> and <c>--git-dir=.git</c> keep their names, then, outside a git line, its pieces. A word holding a call or a string names what's in it: <c>os.system("rm -rf .git")</c> passed once words stopped being cut at quotes, as did <c>open('.git/config','w')</c>. A git line's quoted text is a message, and a message runs nothing.
    /// </summary>
    private static IEnumerable<string> Readings(string raw, bool git)
    {
        yield return raw.Trim(WordEdges);
        if (!git && HasBreak(raw))
        {
            foreach (string piece in PathPolice.Tokens(raw))
            {
                yield return piece;
            }
        }
    }

    private static bool HasBreak(string word) => word.Any(c => char.IsWhiteSpace(c) || PathPolice.Delimiters.Contains(c));

    /// <summary>Whether a segment is a git command: <c>git</c> (or <c>git.exe</c>) as its program, after any variable assignments. A script's <c>git = shutil.rmtree( '.git' )</c> assigns to a variable of that name, and loses no checks (2026-11-05, review P22-8).</summary>
    private static bool IsGit(List<string> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i].Trim('"', '\'');
            if (word.Contains('=', StringComparison.Ordinal) && !word.StartsWith('-'))
            {
                continue;   // FOO=1 git …
            }

            string name = Path.GetFileName(word.Replace('\\', '/'));
            return (name.Equals("git", StringComparison.OrdinalIgnoreCase) || name.Equals("git.exe", StringComparison.OrdinalIgnoreCase))
                && !(i + 1 < words.Count && words[i + 1] is var next && (next.StartsWith('=') || next.StartsWith("+=", StringComparison.Ordinal) || next.StartsWith(":=", StringComparison.Ordinal)));
        }

        return false;
    }

    // On Windows a lone /s is a switch, not a folder at the drive's root (review P16-5: rmdir /s read as naming D:\s). On a Mac it stays a path. As PathPolice reads one.
    private static bool IsSwitch(string word, ShellKind shell) =>
        OperatingSystem.IsWindows() && shell != ShellKind.Bash && word.Length == 2 && word[0] == '/' && char.IsAsciiLetter(word[1]);

    // Off Windows a command line's backslash escapes (review P19-4), so My\ Apps reads as the shell does, and as spelled too, so .git\config still trips on both systems. A script's isn't the shell's escape, as in PathPolice.
    private static IEnumerable<string> Spellings(string word, bool isScript)
    {
        yield return word;
        if (!isScript && !OperatingSystem.IsWindows() && word.Contains('\\', StringComparison.Ordinal))
        {
            yield return PathPolice.Unescape(word);
        }
    }

    /// <summary>
    /// What a word may name: with its quotes gone and split at a redirect joined to it (<c>evil.dll&gt;D:/x.dll</c>, <c>1&gt;D:/x.dll</c>), a rooted path whole, even past a later <c>=</c>, and a relative word on both sides of an <c>=</c> or a switch's colon, so <c>--git-dir=.git</c> is read and <c>.git/hooks/pre=commit</c> keeps its <c>.git</c>. A drive needs a Windows host and a slash (2026-11-04, reviews P7-3, P9-4, P14-2, P16-2).
    /// </summary>
    internal static List<string> ValuesOf(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        string flat = word.Replace('\\', '/').Replace("\"", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
        var values = new List<string>();
        foreach (string piece in flat.Split(['<', '>'], StringSplitOptions.RemoveEmptyEntries))
        {
            AddValues(piece, values);
        }

        return values;
    }

    // A loop over the piece, no copies (2026-11-05, review P22-2): recursing per = or : ended the app with a stack overflow on a few hundred KB of minified JSON in a script, and copied the rest each time.
    private static void AddValues(string piece, List<string> values)
    {
        int start = 0;
        while (start < piece.Length)
        {
            var rest = piece.AsSpan(start);
            int cut = IsRooted(rest) ? -1 : rest.IndexOfAny('=', ':');
            if (cut < 0)
            {
                values.Add(rest.ToString());
                return;
            }

            if (cut > 0)
            {
                values.Add(rest[..cut].ToString());
            }

            start += cut + 1;
        }
    }

    private static bool IsRooted(ReadOnlySpan<char> value) =>
        (value.Length > 0 && value[0] is '/' or '~') || (OperatingSystem.IsWindows() && value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] == '/');

    private static string[] PartsOf(string value) => value.Split('/', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Whether <paramref name="word"/> (a word <see cref="Find(string, Guard)"/> returned) names Claude Code's files: a <c>.claude</c> segment or a
    /// <c>.mcp.json</c> (2026-11-02, review P12-2). Those get their own refusal: no tool of the model's changes them, only the user.
    /// </summary>
    public static bool IsClaudeFile(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return ValuesOf(word).Any(IsClaudeValue);
    }

    private static bool IsClaudeValue(string value)
    {
        // Trailing dots and spaces dropped, as Windows drops them (2026-11-24, review #9's neighbors): .claude.\settings.json reached the real file.
        var parts = PartsOf(value);
        return parts.Any(part => Trimmed(part).Equals(WriteGuard.ClaudeFolderName, StringComparison.OrdinalIgnoreCase))
            || (parts.Length > 0 && Trimmed(parts[^1]).Equals(WriteGuard.ClaudeMcpFileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether <paramref name="word"/> names a repo's own skills, an <c>.agents</c> segment followed by <c>skills</c> (2026-11-23, review #25).</summary>
    public static bool IsProjectSkillsFile(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return ValuesOf(word).Any(IsProjectSkillsValue);
    }

    private static bool IsProjectSkillsValue(string value)
    {
        var parts = SidePartsOf(value);
        for (int i = 1; i < parts.Count; i++)
        {
            if (parts[i - 1].Equals(Skills.SkillRoots.ExternalDirectoryName, StringComparison.OrdinalIgnoreCase)
                && parts[i].Equals(Skills.SkillRoots.DirectoryName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // A part as Windows reads it: trailing dots and spaces dropped (2026-11-24, review #9 and its neighbors).
    private static string Trimmed(string part) => part.TrimEnd('.', ' ');

    /// <summary>
    /// The parts of <paramref name="value"/> as the OS walks them, for the checks that need two side by side (2026-11-24, review #9's plan): each
    /// trimmed, a <c>.</c> skipped and a <c>..</c> dropping the part before it, so <c>.agents/./skills</c> and <c>.agents/x/../skills</c> read as <c>.agents/skills</c>.
    /// </summary>
    private static List<string> SidePartsOf(string value)
    {
        var kept = new List<string>();
        foreach (string part in PartsOf(value))
        {
            if (part.TrimEnd(' ') == "..")
            {
                if (kept.Count > 0)
                {
                    kept.RemoveAt(kept.Count - 1);
                }

                continue;
            }

            string bare = Trimmed(part);
            if (bare.Length > 0)
            {
                kept.Add(bare);
            }
        }

        return kept;
    }

    // The name of the folder a command runs in, for what a relative word joins (2026-11-24, review #19): a working folder that is .agents.
    private static string BaseName(Guard guard) => Path.GetFileName(Path.TrimEndingDirectorySeparator(guard.Base));

    /// <summary>Whether <paramref name="value"/> names <c>.git</c>, <c>.neon</c>, Claude Code's files, a repo's own skills, the project file, the project skills' trust file or copies, the app's folder name, or a path under the home. It can't tell a read from a write, so a full path there is refused either way; a relative one from a working folder inside the home passes.</summary>
    private static bool NamesTrusted(string value, Guard guard, ShellKind shell, bool isScript)
    {
        if (IsClaudeValue(value) || IsProjectSkillsValue(value) || (!IsRooted(value) && IsProjectSkillsValue(BaseName(guard) + "/" + value)))
        {
            return true;
        }

        // Each part as Windows reads it (2026-11-24, review #9's neighbors): .git.\config and project-trust.json. reach the real thing.
        var parts = PartsOf(value);
        foreach (string part in parts)
        {
            string bare = Trimmed(part);
            if (bare.Equals(WorkingDirectory.GitFolderName, StringComparison.OrdinalIgnoreCase)
                || bare.Equals(Plans.PlanSlug.AppFolder, StringComparison.OrdinalIgnoreCase)
                || bare.Equals(HomeFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string last = parts.Length > 0 ? Trimmed(parts[^1]) : "";
        if (guard.ProjectFile && parts.Length > 0 && Llm.ProjectFile.FileNames.Any(n => n.Equals(last, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // The project skills' trust (2026-11-23, feature idea #16): by name wherever it points, since a relative ../configs/project-trust.json from the
        // default files folder passes the full-path check below. The model never trusts a folder for itself.
        if (parts.Length > 0 && (last.Equals(Skills.ProjectSkillTrust.FileName, StringComparison.OrdinalIgnoreCase)
            || last.Equals(Skills.ProjectSkillTrust.FileName + Skills.ProjectSkillTrust.BadSuffix, StringComparison.OrdinalIgnoreCase)
            || IsCopiesFolder(value)))
        {
            return true;
        }

        return IsRooted(value) && guard.Home is { Length: > 0 } home && Full(value, guard, shell, isScript) is { } full && WorkingDirectory.IsInside(Path.GetFullPath(home), Path.TrimEndingDirectorySeparator(full));
    }

    // The trust's copies folder: a project-trust segment right under configs (2026-11-23, review #10: any segment of that name tripped it, a repo's
    // src/project-trust among them). Walked as the OS walks it, each part trimmed (2026-11-24, review #9).
    private static bool IsCopiesFolder(string value)
    {
        var parts = SidePartsOf(value);
        for (int i = 1; i < parts.Count; i++)
        {
            if (parts[i].Equals(Skills.ProjectSkillTrust.CopiesFolderName, StringComparison.OrdinalIgnoreCase)
                && parts[i - 1].Equals(Settings.Profiles.ConfigsDirectoryName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // The word on disk, from the folder the command runs in. Null for one no path can be made of.
    private static string? Full(string value, Guard guard, ShellKind shell, bool isScript)
    {
        try
        {
            string spelled = value.StartsWith('~') ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), value.TrimStart('~', '/'))
                : (isScript || shell == ShellKind.Bash) && PathPolice.IsBashDrive(value, shell, isScript) ? char.ToUpperInvariant(value[1]) + ":/" + (value.Length > 3 ? value[3..] : "")   // review P22-6: a script's own shell isn't known
                : value;
            return Path.GetFullPath(spelled, Path.GetFullPath(guard.Base));   // the base's own drive for a rooted /x, not the current one's
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // The ? of a \\?\ prefix is no wildcard (2026-11-05, found writing review P10-12's test): the write guard's own spelling read as a pattern that matched nothing. Nor is it a step (review P22-7).
    private static string Bare(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal) ? path[4..] : path;

    private static bool HasWildcard(string path) => Bare(path).AsSpan().IndexOfAny('*', '?') >= 0;

    private static string[] Steps(string path) => Bare(path).Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Whether a full path is on another computer, so that only its spelling may be judged (2026-11-05, review P22-1): any look at it (<see cref="FileIdentity"/>, <c>File.Exists</c>, a volume's case rule) opens a connection nobody approved, and hands that host the user's NTLM credentials. A <c>\\?\X:\</c> or <c>\\.\X:\</c> is a local spelling, and the loopback's <c>\\localhost\D$</c> reaches nowhere, so both keep their look: they're how the install gets spelled around its name.
    /// </summary>
    internal static bool IsRemote(string full)
    {
        ArgumentNullException.ThrowIfNull(full);
        if (!OperatingSystem.IsWindows() || !full.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        string rest = full[2..];
        if (rest.StartsWith(@"?\", StringComparison.Ordinal) || rest.StartsWith(@".\", StringComparison.Ordinal))
        {
            return !(rest.Length >= 4 && char.IsAsciiLetter(rest[2]) && rest[3] == ':');
        }

        return !(rest.StartsWith(@"localhost\", StringComparison.OrdinalIgnoreCase) || rest.StartsWith(@"127.0.0.1\", StringComparison.Ordinal));
    }

    // Whether a remote folder holds a target, under the target's case rule: a look at the folder's own would open it.
    private static bool SpelledAbove(string folder, string target)
    {
        var comparison = CaseRule.Comparison(target);
        return string.Equals(folder, target, comparison)
            || (target.Length > folder.Length && target.StartsWith(folder, comparison) && (Path.EndsInDirectorySeparator(folder) || target[folder.Length] is '/' or '\\'));
    }

    // A delete's recursive switch, in each shell's spelling (2026-11-05, review P22-9): rm -rf, rm -R, --recursive, -Recurse by any start PowerShell takes, and cmd's /s. -Force is none of them.
    private static bool IsRecursive(string word, ShellKind shell)
    {
        if (word.Length >= 3 && "--recursive".StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (word.Length >= 2 && "-recurse".StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (word.Length >= 2 && word[0] == '-' && word.AsSpan(1).IndexOfAnyExcept(ShortDeleteFlags) < 0 && word.AsSpan(1).IndexOfAny('r', 'R') >= 0)
        {
            return true;
        }

        return IsSwitch(word, shell) && word[1] is 's' or 'S';
    }

    // A wildcard path against a target, step by step, under the target's case rule: true when every step they share could match. The caller decides what a shorter or longer pattern means.
    private static bool StepsMatch(string[] pattern, string[] target, string caseFolder)
    {
        bool ignoreCase = CaseRule.Comparison(caseFolder) == StringComparison.OrdinalIgnoreCase;
        for (int i = 0; i < Math.Min(pattern.Length, target.Length); i++)
        {
            if (!FileSystemName.MatchesSimpleExpression(pattern[i], target[i], ignoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>One <see cref="Find(string, Guard, out TrustedFinding, string?, bool)"/>'s answers, each distinct word and folder judged once (review P8-3's cost): relative words now reach the disk, identity opens every ancestor, and a script can be 1 MB.</summary>
    private sealed class Judging(Guard guard, ShellKind shell, bool isScript)
    {
        private readonly string? _install = guard.InstallFolder is { Length: > 0 } install ? Path.GetFullPath(install) : null;
        private readonly Dictionary<string, bool> _words = new(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _folders = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Full, string Target), bool> _holds = [];
        private bool? _baseInInstall;

        public bool BaseInUpdateFolder() =>
            _install is { } install && WorkingDirectory.IsInside(Path.Combine(install, Updates.UpdateFolder.Name), Path.TrimEndingDirectorySeparator(Path.GetFullPath(guard.Base)));

        public bool NamesInstall(string value)
        {
            if (_install is null)
            {
                return false;
            }

            if (!_words.TryGetValue(value, out bool named))
            {
                named = Judge(value, _install);
                _words[value] = named;
            }

            return named;
        }

        // With an install known (review P2-6): a rooted word into it always, since the police can't tell a read from a write. A relative word resolves from where the command runs (reviews P8-3, P16-1), and counts for .update and the manifest by name, only there (review P14-1: CSS in D:\site named .update too), a wildcard, what exists, or a new library's name (review P8-5). Nothing else, or every switch and new name would be refused, and not inside a home kept there, or a portable install's sandbox would refuse every command.
        private bool Judge(string value, string install)
        {
            bool rooted = IsRooted(value);

            // A word with no separator takes its folder's answer unless the folder is in the install: no disk for the common case. The install's own name still counts.
            if (!rooted && !value.Contains('/', StringComparison.Ordinal) && value is not ("." or "..") && !BaseInInstall(install) && !Trimmed(value).Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(install)), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (Full(value, guard, shell, isScript) is not { } full || !Into(full, install))
            {
                return false;
            }

            if (rooted)
            {
                return true;
            }

            // Each part trimmed, as Windows drops trailing dots and spaces (2026-11-24, review #9's neighbors): a new x.dll. landed as x.dll.
            var parts = PartsOf(value);
            return parts.Length > 0
                && (parts.Any(part => Trimmed(part).Equals(Updates.UpdateFolder.Name, StringComparison.OrdinalIgnoreCase))
                    || Trimmed(parts[^1]).Equals(Updates.UpdateManifest.FileName, StringComparison.OrdinalIgnoreCase)
                    || HasWildcard(value)
                    || Exists(full)
                    || Path.GetExtension(Trimmed(parts[^1])) is { } extension && (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || extension.Equals(".dylib", StringComparison.OrdinalIgnoreCase) || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)));
        }

        private bool Exists(string full)
        {
            if (IsRemote(full))
            {
                return false;
            }

            guard.Looked?.Invoke(full);
            return File.Exists(full) || Directory.Exists(full);
        }

        private bool BaseInInstall(string install)
        {
            _baseInInstall ??= WriteGuard.InInstall(install, guard.Home, Path.TrimEndingDirectorySeparator(Path.GetFullPath(guard.Base)));
            return _baseInInstall.Value;
        }

        // What the write guard says, a wildcard read step by step, and a folder's answer once: only a folder that exists can be the install itself, so what isn't in a folder outside it never opens its ancestors again.
        private bool Into(string full, string install)
        {
            if (HasWildcard(full))
            {
                string[] pattern = Steps(full);
                string[] target = Steps(install);
                if (pattern.Length >= target.Length && StepsMatch(pattern, target, install))
                {
                    return true;
                }

                int wild = Array.FindIndex(pattern, step => HasWildcard(step));
                string fixedPart = string.Join(Path.DirectorySeparatorChar, pattern[..wild]);
                return wild > 0 && !IsRemote(full) && FolderInInstall(full.StartsWith('/') ? Path.DirectorySeparatorChar + fixedPart : fixedPart, install);
            }

            string plain = Path.TrimEndingDirectorySeparator(full);
            if (IsRemote(plain))
            {
                return WorkingDirectory.IsInside(install, plain);
            }

            if (Path.GetDirectoryName(plain) is { } folder && FolderInInstall(folder, install))
            {
                return true;
            }

            guard.Looked?.Invoke(plain);
            return Directory.Exists(plain) && WriteGuard.InInstall(install, guard.Home, plain);
        }

        private bool FolderInInstall(string folder, string install)
        {
            if (!_folders.TryGetValue(folder, out bool inside))
            {
                guard.Looked?.Invoke(folder);
                inside = WriteGuard.InInstall(install, guard.Home, folder);
                _folders[folder] = inside;
            }

            return inside;
        }

        /// <summary>
        /// The word of a delete or move that takes a folder holding the install or the home, or null (2026-11-04, review P19-5, the user's call): <c>rm -rf /Users/me/*</c> took the app with it, as the file tools refuse. Read with <see cref="CommandPrefix.Of"/>, so <c>env</c> and <c>nohup</c> are read through; for what it can't read (<c>sudo</c>, <c>xargs</c>, <c>eval</c>) or a shell given a line (<c>cmd /c rd /s /q …</c>, <c>pwsh -c "Remove-Item … -Recurse"</c>; review P22-5) any word on the list counts, in a quoted string too. A move's destination doesn't count, so <c>mv report.txt ~</c> passes, and <c>ls ~</c> does, since only this list counts. A delete's wildcard counts only with a recursive switch (review P22-9): <c>del *.*</c> and <c>rm -f *</c> take top-level files, never the folder.
        /// </summary>
        public string? DropsAppFolder(string segment, List<string> words)
        {
            if (_install is null && guard.Home is not { Length: > 0 })
            {
                return null;
            }

            // The cheap test first, as most segments delete nothing (review P22-14): CommandPrefix.Of is the costly part.
            var pieces = words.SelectMany(word => HasBreak(word) ? PathPolice.Tokens(word) : [word]).ToList();
            if (!pieces.Exists(IsDropWord))
            {
                return null;
            }

            // A shell given a line is judged by its every word, as is a Start-Process line (2026-11-24): its quoted -ArgumentList ('-rf','apps')
            // is one word to the plain branch, though CommandPrefix reads the program through it. A shell by its file name (/bin/bash) too.
            string prefix = CommandPrefix.Of(segment, shell: shell);
            bool unreadable = prefix == CommandPrefix.Unreadable || CommandPrefix.StartsProcess(segment, shell);
            string first = CommandPrefix.Program(prefix.Split(' ')[0]);
            if (unreadable || ShellLaunchers.IsShell(first))
            {
                return Dropped(words, unreadable) ?? Dropped(pieces, unreadable);
            }

            return DropPrograms.Contains(first) ? Dropped(words, unreadable: false) : null;
        }

        private static bool IsDropWord(string word) => DropPrograms.Contains(CommandPrefix.Program(word.Trim(WordEdges)));

        private string? Dropped(List<string> words, bool unreadable)
        {
            int program = words.FindIndex(IsDropWord);
            if (program < 0)
            {
                return null;
            }

            int destination = DestinationAt(words, program, shell);
            bool wildcardsCount = unreadable
                || MovePrograms.Contains(CommandPrefix.Program(words[program].Trim(WordEdges)))
                || words.Skip(program + 1).Any(word => IsRecursive(word.Trim(WordEdges), shell));
            for (int i = program + 1; i < words.Count; i++)
            {
                string word = words[i].Trim(WordEdges);
                if (i == destination || word.Length == 0 || IsSwitch(word, shell))
                {
                    continue;
                }

                foreach (string spelled in Spellings(word, isScript))
                {
                    foreach (string value in ValuesOf(spelled))
                    {
                        if (!value.StartsWith('-') && Full(value, guard, shell, isScript) is { } full && (wildcardsCount || !HasWildcard(full)) && (Holds(full, _install) || Holds(full, guard.Home)))
                        {
                            return word;
                        }
                    }
                }
            }

            return null;
        }

        // The destination's index, or -1: the value of -Destination or -t if it has one, else the last plain word when there are two or more. A move's
        // or a copy's (2026-11-24, review #44), and a cmd switch is never plain: xcopy tmp .agents /e /i read /i as the destination.
        private static int DestinationAt(List<string> words, int program, ShellKind shell)
        {
            string name = CommandPrefix.Program(words[program].Trim(WordEdges));
            if (!MovePrograms.Contains(name) && !CopyPrograms.Contains(name))
            {
                return -1;
            }

            int lastPlain = -1;
            int plain = 0;
            for (int i = program + 1; i < words.Count; i++)
            {
                string word = words[i].Trim(WordEdges);
                string head = word.Split(['=', ':'], 2)[0];
                if (head.Equals("-t", StringComparison.Ordinal) || (head.Length > 2 && DestinationOptions.Any(option => option.StartsWith(head, StringComparison.OrdinalIgnoreCase))))
                {
                    return word.Length > head.Length ? i : i + 1;   // joined to its option, or the next word
                }

                if (!word.StartsWith('-') && !IsSwitch(word, shell))
                {
                    plain++;
                    lastPlain = i;
                }
            }

            return plain >= 2 ? lastPlain : -1;
        }

        /// <summary>
        /// The destination word of a move or a copy that lands on <c>.agents</c> while some source isn't an existing plain file, or null (2026-11-24,
        /// review #44): <c>mv tmp .agents</c> and <c>cp -r tmp .agents</c> make <c>.agents/skills</c> from <c>tmp/skills</c>, and <c>mv skills .agents</c>
        /// puts it there. A plain file can't make a skills folder, so <c>cp README.md .agents/</c> passes. Read as <see cref="DropsAppFolder"/> reads its programs.
        /// </summary>
        public string? MovesOntoAgents(string segment, List<string> words)
        {
            var pieces = words.SelectMany(word => HasBreak(word) ? PathPolice.Tokens(word) : [word]).ToList();
            if (!pieces.Exists(IsPlantWord))
            {
                return null;
            }

            // A shell given a line is judged by its every word, as is a Start-Process line (2026-11-24): its quoted -ArgumentList ('-rf','apps')
            // is one word to the plain branch, though CommandPrefix reads the program through it. A shell by its file name (/bin/bash) too.
            string prefix = CommandPrefix.Of(segment, shell: shell);
            bool unreadable = prefix == CommandPrefix.Unreadable || CommandPrefix.StartsProcess(segment, shell);
            string first = CommandPrefix.Program(prefix.Split(' ')[0]);
            if (unreadable || ShellLaunchers.IsShell(first))
            {
                return Planted(words) ?? Planted(pieces);
            }

            return MovePrograms.Contains(first) || CopyPrograms.Contains(first) ? Planted(words) : null;
        }

        private static bool IsPlantWord(string word)
        {
            string name = CommandPrefix.Program(word.Trim(WordEdges));
            return MovePrograms.Contains(name) || CopyPrograms.Contains(name);
        }

        private string? Planted(List<string> words)
        {
            int program = words.FindIndex(IsPlantWord);
            if (program < 0)
            {
                return null;
            }

            int destination = DestinationAt(words, program, shell);
            if (destination < 0 || destination >= words.Count)
            {
                return null;
            }

            string word = words[destination].Trim(WordEdges);
            if (!LandsOnAgents(word))
            {
                return null;
            }

            for (int i = program + 1; i < words.Count; i++)
            {
                string source = words[i].Trim(WordEdges);
                if (i == destination || source.Length == 0 || source.StartsWith('-') || IsSwitch(source, shell))
                {
                    continue;
                }

                if (!IsPlainFile(source))
                {
                    return word;
                }
            }

            return null;
        }

        // Whether a destination's last part, walked as the OS walks it, is .agents: its option head and quotes gone, a relative one joined to the
        // name of the folder the command runs in, so mv ../x/skills . from a working folder that is .agents counts.
        private bool LandsOnAgents(string word)
        {
            string value = word;
            if (value.StartsWith('-') && value.IndexOfAny([':', '=']) is > 0 and var cut)
            {
                value = value[(cut + 1)..];
            }

            value = Unquoted(value);
            if (OperatingSystem.IsWindows())
            {
                value = value.Replace('\\', '/');
            }

            var parts = SidePartsOf(IsRooted(value) ? value : BaseName(guard) + "/" + value);
            return parts.Count > 0 && parts[^1].Equals(Skills.SkillRoots.ExternalDirectoryName, StringComparison.OrdinalIgnoreCase);
        }

        private static string Unquoted(string value) =>
            value.Replace("\"", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);

        // An existing plain file. A wildcard, a name no path is made of, or one on another computer, which is never looked at (review P22-1), is not.
        private bool IsPlainFile(string source)
        {
            foreach (string spelled in Spellings(Unquoted(source), isScript))
            {
                if (HasWildcard(spelled) || Full(spelled, guard, shell, isScript) is not { } full || IsRemote(full))
                {
                    continue;
                }

                guard.Looked?.Invoke(full);
                if (File.Exists(full))
                {
                    return true;
                }
            }

            return false;
        }

        private bool Holds(string full, string? target)
        {
            if (target is not { Length: > 0 })
            {
                return false;
            }

            // Each word and target once (review P22-15): 1,000 rm lines opened every ancestor twice per word before the pane.
            if (!_holds.TryGetValue((full, target), out bool holds))
            {
                holds = HoldsNow(full, Path.GetFullPath(target));
                _holds[(full, target)] = holds;
            }

            return holds;
        }

        private bool HoldsNow(string full, string goal)
        {
            if (HasWildcard(full))
            {
                // cmd's *.* is every name, a dot or none (review P22-9); Git Bash's needs the dot.
                string[] pattern = Steps(full).Select(step => step == "*.*" && OperatingSystem.IsWindows() && shell != ShellKind.Bash ? "*" : step).ToArray();
                string[] steps = Steps(goal);
                return pattern.Length <= steps.Length && StepsMatch(pattern, steps, goal);
            }

            string plain = Path.TrimEndingDirectorySeparator(full);
            if (IsRemote(plain))
            {
                return SpelledAbove(plain, goal);
            }

            guard.Looked?.Invoke(plain);
            return WriteGuard.HoldsFolder(plain, goal);
        }
    }

    /// <summary>The app's own folder name under a user's profile (the default home).</summary>
    public const string HomeFolderName = ".neonsidekick";
}
