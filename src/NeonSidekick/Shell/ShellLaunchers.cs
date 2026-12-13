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
    /// (<c>-Comm</c>, <c>-ec</c>), and perl's <c>-E</c>. Since 2026-12-13 (review #2) PowerShell's switch is judged by its name before any colon, and
    /// only <c>-Command</c>, <c>-EncodedCommand</c> and pwsh's <c>-CommandWithArgs</c> (<c>-cwa</c>) are inline: an unknown switch (<c>-Login</c>,
    /// <c>-NoProfileLoadTime</c>) is a plain flag, so the search goes on to the script after it (<c>pwsh -Login ./w.ps1</c> ran a file no police read).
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
    /// 2026-12-13 (review #2) the ones only pwsh or powershell.exe knows (<see cref="PowerShellValueSwitches"/>); a word with a colon never is.
    /// </summary>
    public static bool IsValueOption(string option, string? runner = null) => Runner(runner) switch
    {
        "powershell" or "pwsh" => !option.Contains(':', StringComparison.Ordinal)
            && ((CommandPrefix.PowerShellSwitch(option) is { } known && CommandPrefix.IsPowerShellValueSwitch(known))
                || (option.Length > 1 && option[0] == '-' && PowerShellValueSwitches.Contains(option[1..]))),
        _ => Holds(ValueOptions, option),
    };

    /// <summary>
    /// pwsh's and powershell.exe's switches that take a value before the script, beyond <see cref="CommandPrefix"/>'s (2026-12-13, review #2): by their
    /// whole name or alias, any case. Pinned.
    /// </summary>
    public static readonly IReadOnlySet<string> PowerShellValueSwitches = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "configurationname", "config", "workingdirectory", "wd", "settingsfile", "settings", "custompipename", "configurationfile", "version", "v",
        "psconsolefile",
    };

    // A PowerShell switch that runs the words after it as code: by its name before any colon (-Command:… too), a start or an alias.
    private static bool PowerShellInline(string option)
    {
        ArgumentNullException.ThrowIfNull(option);
        int colon = option.IndexOf(':', StringComparison.Ordinal);
        string word = colon > 0 ? option[..colon] : option;
        if (word.Length < 2 || word[0] != '-')
        {
            return false;
        }

        string name = word[1..].ToLowerInvariant();
        return CommandPrefix.PowerShellSwitch(word) is "command" or "encodedcommand"
            || name == "cwa" || (name.Length > "command".Length && "commandwithargs".StartsWith(name, StringComparison.Ordinal));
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
