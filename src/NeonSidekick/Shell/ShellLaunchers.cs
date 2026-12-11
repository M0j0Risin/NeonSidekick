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
    /// (<c>-Comm</c>, <c>-ec</c>; an unknown one or one with a colon ends the search too, as it makes the line unreadable), and perl's <c>-E</c>.
    /// </para>
    public static bool IsInlineOption(string option, string? runner = null) => Runner(runner) switch
    {
        "powershell" or "pwsh" => CommandPrefix.PowerShellSwitch(option) is null or "command" or "encodedcommand",
        "perl" when option == "-E" => true,
        _ => Holds(InlineOptions, option),
    };

    /// <summary>
    /// Whether <paramref name="option"/> is one of <see cref="ValueOptions"/>, one-letter ones by exact case (python's <c>-X utf8</c>, bash's <c>-x</c>
    /// flag); by <paramref name="runner"/> since 2026-12-11 (review #26): PowerShell's value switches by any start (<c>-ex Bypass</c>).
    /// </summary>
    public static bool IsValueOption(string option, string? runner = null) => Runner(runner) switch
    {
        "powershell" or "pwsh" => CommandPrefix.PowerShellSwitch(option) is { } known && CommandPrefix.IsPowerShellValueSwitch(known),
        _ => Holds(ValueOptions, option),
    };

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
