namespace NeonSidekick.Shell;

/// <summary>
/// The programs that run a file or a line they are given, in one place (2026-11-24, the session log review): the SQLite police's interpreters
/// and their options, the trusted files' shells, and each shell's switches before its script, read by <see cref="CommandPrefix"/>'s nested
/// shells. Not <c>Interpreters</c>: that is the class that finds <c>execute_code</c>'s interpreters.
/// </summary>
public static class ShellLaunchers
{
    /// <summary>
    /// The programs that run the file named after them (2026-10-22, review L4: a script was found by its extension alone, so
    /// <c>bash run</c> or <c>python job</c> ran a file no police read). Matched without case, a <c>.exe</c> off.
    /// </summary>
    public static readonly IReadOnlySet<string> Runners = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "python", "python3", "py", "pythonw", "node", "deno", "bun", "bash", "sh", "zsh", "dash", "ksh", "ruby", "perl", "php", "lua",
        "pwsh", "powershell", "Rscript", "dotnet-script", "cscript", "wscript", "call", "source", ".",
        // 2026-10-24 (review Q2): more shells and launchers that run a file named after them.
        "fish", "tclsh", "wish", "awk", "gawk", "julia", "ts-node", "tsx", "csi", "scriptcs", "osascript", "groovy", "kotlin", "elixir", "swift",
    };

    /// <summary>
    /// The runners that run the next word only at a statement's start (2026-12-09, an isolated hand run: the <c>.</c> of
    /// <c>Convert-Path .</c> read as dot-sourcing the word after it, and <c>echo call me.py</c> would read the same). Read by
    /// <see cref="SqlitePolice.MissingScripts"/>; every other runner runs the word after it wherever it stands.
    /// </summary>
    public static readonly IReadOnlySet<string> StatementRunners = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".", "source", "call" };

    /// <summary>The runners' options whose next word is code or a module, never a script file (<c>-c</c>, <c>-e</c>, <c>-m</c>, <c>-Command</c>).</summary>
    public static readonly IReadOnlySet<string> InlineOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "-c", "-e", "-p", "-m", "-r", "--eval", "--print", "-Command", "-EncodedCommand", "-ec", "-enc", "/c", "/k", "--command",
    };

    /// <summary>The runners' options that take a value before the script (2026-10-24, review Q2: <c>python -X utf8 job</c> ran <c>job</c> unread).</summary>
    public static readonly IReadOnlySet<string> ValueOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "-X", "-W", "--require", "--import", "-ExecutionPolicy", "-ep", "-WindowStyle", "-ConfigurationName", "--allow-read", "--loader",
    };

    /// <summary>
    /// Whether <paramref name="option"/> is one of <see cref="InlineOptions"/> (2026-12-10, review #15): a one-letter <c>-x</c> option by its exact
    /// case (python's <c>-E</c> is a flag, node's <c>-e</c> inline code), every other one without case (PowerShell's <c>-command</c>, cmd's <c>/C</c>).
    /// </summary>
    /// <para>
    /// Since 2026-12-11 (review #26) by <paramref name="runner"/> when it is known: PowerShell's switches as it matches them, a start or an alias
    /// (<c>-Comm</c>, <c>-ec</c>), and perl's <c>-E</c>. Since 2026-12-13 (review #2) only <c>-Command</c>, <c>-EncodedCommand</c> and pwsh's
    /// <c>-CommandWithArgs</c> (<c>-cwa</c>) are inline: an unknown switch (<c>-Login</c>, <c>-NoProfileLoadTime</c>) is a plain flag, so the search
    /// goes on to the script after it (<c>pwsh -Login ./w.ps1</c> ran a file no police read). A word with a colon is judged here by its name before
    /// the colon, but pwsh itself reads no switch in that form (2026-12-14, review #3, probed on 7.7.1): the whole word is its script file, which the
    /// police take first (<see cref="IsPowerShellColonScript"/>).
    /// </para>
    public static bool IsInlineOption(string option, string? runner = null) => Runner(runner) switch
    {
        "powershell" or "pwsh" => PowerShellInline(option),
        "perl" when option == "-E" => true,
        _ => Holds(InlineOptions, option),
    };

    /// <summary>
    /// Whether <paramref name="option"/> is one of <see cref="ValueOptions"/>, one-letter ones by exact case (python's <c>-X utf8</c>, bash's <c>-x</c>
    /// flag); by <paramref name="runner"/> since 2026-12-11 (review #26): PowerShell's value switches by any start (<c>-ex Bypass</c>), and since
    /// 2026-12-13 (review #1) as pwsh matches them, through <see cref="PowerShellSwitchName"/> (<c>-workingdir</c>, <c>/wd</c>, <c>--settingsfile</c>);
    /// a word with a colon never is.
    /// </summary>
    public static bool IsValueOption(string option, string? runner = null) => Runner(runner) switch
    {
        "powershell" or "pwsh" => !option.Contains(':', StringComparison.Ordinal) && PowerShellSwitchKind(option) == PwshKind.Value,
        _ => Holds(ValueOptions, option),
    };

    /// <summary>
    /// Whether <paramref name="word"/> is an option of <paramref name="runner"/>'s, read after the runner and before its script (2026-12-13,
    /// review #1): for PowerShell any dash word (an unknown one a plain flag, so the word after it is still read) and a <c>/</c> word only when it
    /// names a switch (pwsh runs <c>/tmp/x.ps1</c> as its script); for every other runner a dash word or a two-character <c>/x</c>.
    /// </summary>
    /// <summary>
    /// Whether <paramref name="word"/> is what PowerShell runs as its script though it looks like a switch (2026-12-14, review #3, probed on pwsh
    /// 7.7.1): pwsh reads no switch in a colon form (<c>-File:./w.ps1</c>, <c>-Command:x</c>, <c>-ExecutionPolicy:Bypass</c> all answer "not
    /// recognized as the name of a script file"), so the whole word is its script file, on a Mac a real relative path (<c>-File:.</c>, a folder).
    /// The police read it as one, before any option rule.
    /// </summary>
    public static bool IsPowerShellColonScript(string word, string? runner)
    {
        ArgumentNullException.ThrowIfNull(word);
        return Runner(runner) is "powershell" or "pwsh" && word.Length > 1 && IsDash(word[0]) && word.Contains(':', StringComparison.Ordinal);
    }

    public static bool IsOptionWord(string word, string? runner)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (Runner(runner) is "powershell" or "pwsh")
        {
            return word.Length > 0 && (IsDash(word[0]) || (word[0] == '/' && PowerShellSwitchName(word) is not null));
        }

        return word.StartsWith('-') || (word.StartsWith('/') && word.Length == 2);
    }

    /// <summary>What a pwsh or powershell.exe switch does with the words after it.</summary>
    private enum PwshKind
    {
        Flag,
        Value,     // takes the next word (-ExecutionPolicy Bypass)
        Inline,    // runs the words after it as code (-Command)
        File,      // runs the next word as the script (-File)
    }

    /// <summary>
    /// pwsh's switches in the order its <c>CommandLineParameterParser</c> tries them (2026-12-13, review #1, read from PowerShell's source): a word
    /// names the first one it starts that is at least <c>Shortest</c> long, any case. The version and help switches are tried first, as pwsh's early
    /// parse does. Two only Windows PowerShell 5.1 has join them (<c>-PSConsoleFile</c>, and <c>-Version 2</c> as a value: pwsh's <c>-v</c> only
    /// prints its version, so a word stepped over after it costs nothing, and reading one word too few is the unsafe side). Pinned through
    /// <see cref="PowerShellSwitchName"/>.
    /// </summary>
    private static readonly (string Name, string Shortest, PwshKind Kind)[] PwshSwitches =
    [
        ("version", "v", PwshKind.Value), ("help", "h", PwshKind.Flag), ("?", "?", PwshKind.Flag), ("login", "l", PwshKind.Flag),
        ("noexit", "noe", PwshKind.Flag), ("psconsolefile", "psconsolefile", PwshKind.Value),
        ("noprofile", "nop", PwshKind.Flag), ("nologo", "nol", PwshKind.Flag), ("noninteractive", "noni", PwshKind.Flag),
        ("socketservermode", "so", PwshKind.Flag), ("servermode", "s", PwshKind.Flag), ("namedpipeservermode", "nam", PwshKind.Flag),
        ("sshservermode", "sshs", PwshKind.Flag), ("noprofileloadtime", "noprofileloadtime", PwshKind.Flag), ("interactive", "i", PwshKind.Flag),
        ("configurationfile", "configurationfile", PwshKind.Value), ("configurationname", "config", PwshKind.Value),
        ("custompipename", "cus", PwshKind.Value), ("commandwithargs", "commandwithargs", PwshKind.Inline), ("cwa", "cwa", PwshKind.Inline),
        ("command", "c", PwshKind.Inline), ("windowstyle", "w", PwshKind.Value), ("file", "f", PwshKind.File), ("isswait", "isswait", PwshKind.Flag),
        ("outputformat", "o", PwshKind.Value), ("of", "o", PwshKind.Value), ("inputformat", "inp", PwshKind.Value), ("if", "if", PwshKind.Value),
        ("executionpolicy", "ex", PwshKind.Value), ("ep", "ep", PwshKind.Value), ("encodedcommand", "e", PwshKind.Inline), ("ec", "e", PwshKind.Inline),
        ("encodedarguments", "encodeda", PwshKind.Value), ("ea", "ea", PwshKind.Value), ("settingsfile", "settings", PwshKind.Value),
        ("sta", "sta", PwshKind.Flag), ("mta", "mta", PwshKind.Flag), ("workingdirectory", "wo", PwshKind.Value), ("wd", "wd", PwshKind.Value),
        ("removeworkingdirectorytrailingcharacter", "removeworkingdirectorytrailingcharacter", PwshKind.Flag), ("token", "to", PwshKind.Value),
        ("utctimestamp", "utc", PwshKind.Value),
    ];

    // The aliases that name another switch (-ep is -ExecutionPolicy), for PowerShellSwitchName's answer.
    private static readonly IReadOnlyDictionary<string, string> PwshAliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cwa"] = "commandwithargs", ["of"] = "outputformat", ["if"] = "inputformat", ["ep"] = "executionpolicy", ["ec"] = "encodedcommand",
        ["ea"] = "encodedarguments", ["wd"] = "workingdirectory",
    };

    /// <summary>
    /// The pwsh switch <paramref name="word"/> names, as pwsh matches it (2026-12-13, review #1): a leading <c>-</c>, <c>/</c> or Unicode dash and one
    /// more dash taken off (<c>--wd</c>, <c>–wd</c>), the name before any colon (pwsh runs a colon word as its script instead, 2026-12-14, review #3:
    /// <see cref="IsPowerShellColonScript"/>), the first switch in <see cref="PwshSwitches"/> it starts at least that
    /// switch's shortest form, an alias as the switch it names. Null for a word that names none (<c>/tmp/x.ps1</c>, <c>-Bogus</c>).
    /// </summary>
    public static string? PowerShellSwitchName(string word) => PowerShellSwitchEntry(word) is { } entry
        ? PwshAliases.GetValueOrDefault(entry.Name, entry.Name)
        : null;

    private static (string Name, string Shortest, PwshKind Kind)? PowerShellSwitchEntry(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (word.Length < 2 || (!IsDash(word[0]) && word[0] != '/'))
        {
            return null;
        }

        string key = word[1..];
        if (key.Length > 0 && IsDash(key[0]))
        {
            key = key[1..];
        }

        int colon = key.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            key = key[..colon];
        }

        if (key.Length == 0)
        {
            return null;
        }

        foreach (var entry in PwshSwitches)
        {
            if (key.Length >= entry.Shortest.Length && entry.Name.StartsWith(key, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }

    private static PwshKind? PowerShellSwitchKind(string word) => PowerShellSwitchEntry(word)?.Kind;

    // pwsh's dashes: '-' and the en, em and horizontal-bar dashes (its CharExtensions.IsDash). Internal since 2026-12-14 (review #23): the
    // approval's nested-shell reader (CommandPrefix) reads a switch by the same dashes.
    internal static bool IsDash(char c) => c is '-' or '–' or '—' or '―';

    // A PowerShell switch that runs the words after it as code: by its name before any colon (-Command:… too), a start or an alias.
    private static bool PowerShellInline(string option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return PowerShellSwitchKind(option) == PwshKind.Inline;
    }

    // A runner's name as the switch rules know it: its folder and .exe off, lower case.
    private static string? Runner(string? runner)
    {
        if (runner is null)
        {
            return null;
        }

        string program = CommandPrefix.Program(runner);
        return program[(program.LastIndexOf('/') + 1)..];
    }

    private static bool Holds(IReadOnlySet<string> options, string option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return options.Contains(option) && (option.Length != 2 || option[0] != '-' || options.Any(o => string.Equals(o, option, StringComparison.Ordinal)));
    }

    /// <summary>The programs that run the line they're given (2026-11-05, review P22-5): <c>cmd /c rd /s /q C:\Users\me</c> passed where <c>rm -rf C:\Users\me</c> didn't.</summary>
    public static readonly IReadOnlySet<string> ShellPrograms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "pwsh", "powershell", "bash", "sh", "zsh",
    };

    /// <summary>
    /// Whether <paramref name="program"/> (as <see cref="CommandPrefix.Program"/> writes it, its folder kept) is a shell by its file name
    /// (2026-11-24): <c>/bin/bash</c> and <c>c:/windows/system32/cmd</c> are, as <c>bash</c> and <c>cmd</c> are.
    /// </summary>
    public static bool IsShell(string program)
    {
        ArgumentNullException.ThrowIfNull(program);
        string name = CommandPrefix.Program(program);
        return ShellPrograms.Contains(name[(name.LastIndexOf('/') + 1)..]);
    }
}
