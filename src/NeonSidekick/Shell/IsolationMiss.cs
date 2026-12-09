using System.Text.RegularExpressions;

namespace NeonSidekick.Shell;

/// <summary>
/// Why an isolated command couldn't find a program (2026-12-01, the user's ask after a hand run: an isolated <c>run_command</c> of
/// <c>python hello_world.py</c> answered "not recognized" three times, as <c>python</c>, <c>py</c> and <c>python3</c>, while only
/// <c>execute_code</c>, whose interpreter is the program the app starts, said the folder was out of reach). The shell itself is allowed, so the
/// start's program check passes; inside the container its PATH search can't read a folder under your user folder, so the program reads as
/// missing. After a failed isolated command on Windows the shell's own "not recognized" lines name the programs; each is looked up on the
/// app's PATH, outside the container, and judged as <c>/shell doctor</c> judges a tool (<see cref="ShellDoctor.JudgeProgram"/>); one that is
/// there but out of reach gets a sentence with its fix, for the model and the user. Only on a failure, at most <see cref="MaxNames"/> names,
/// and nothing for a program that isn't installed or that isolation can reach (the failure is something else then). A Mac's Seatbelt leaves
/// reads open, so a program it can't find really isn't there. Since 2026-12-09 (measured isolated) also the Work: drive's refusal of
/// Remove-Item, Move-Item and Rename-Item: Windows PowerShell 5.1's bare "Remove-Item : Access is denied", and pwsh 7's "Remove-Item:" with
/// "Access to the path 'D:\' is denied." (the drive's root) a few lines later; the hint says to give them the real path
/// (<see cref="ShellText.IsolationWorkDriveHint"/>). Pure over the lookups.
/// </summary>
public static partial class IsolationMiss
{
    /// <summary>The most programs one result explains.</summary>
    public const int MaxNames = 3;

    // PowerShell 5.1 and 7: "The term 'python' is not recognized as the name of a cmdlet…" / "…as a name of a cmdlet…".
    [GeneratedRegex(@"The term '([^'\r\n]+)' is not recognized", RegexOptions.CultureInvariant)]
    private static partial Regex PowerShellMiss();

    // cmd: "'python' is not recognized as an internal or external command,".
    [GeneratedRegex(@"^'([^'\r\n]+)' is not recognized as an internal or external command", RegexOptions.CultureInvariant)]
    private static partial Regex CmdMiss();

    // Windows PowerShell 5.1's line for the three cmdlets that can't work through the Work: drive (2026-12-09, measured isolated): the bare
    // form, naming no path. A real permission failure names it ("Access to the path '…' is denied"), so it doesn't match.
    [GeneratedRegex(@"^(?:Remove|Move|Rename)-Item : Access is denied\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex WorkDriveRefusal();

    // pwsh 7's form of the same refusal (2026-12-09, measured isolated with pwsh 7.7.1 from its zip; ConciseView, as the wrapper prints an
    // error): the cmdlet's name alone on a line ("Remove-Item: "), then "Line |", the command, and "     | Access to the path 'D:\' is
    // denied.", naming the drive's root, the folder the location's walk can't read. A file's own refusal names the file, so it doesn't match.
    [GeneratedRegex(@"^([A-Za-z]+-[A-Za-z]+):$", RegexOptions.CultureInvariant)]
    private static partial Regex Pwsh7ErrorHead();

    [GeneratedRegex(@"^\|\s*Access to the path '[A-Za-z]:\\' is denied\.$", RegexOptions.CultureInvariant)]
    private static partial Regex Pwsh7DriveRootRefusal();

    /// <summary>Whether <paramref name="lines"/> hold the Work: drive's refusal of Remove-Item, Move-Item or Rename-Item, in 5.1's or pwsh 7's form.</summary>
    private static bool WorkDriveRefused(IEnumerable<string> lines)
    {
        string? head = null;   // pwsh 7: the cmdlet whose error block this line is in
        foreach (string line in lines)
        {
            string text = line.Trim();
            if (WorkDriveRefusal().IsMatch(text))
            {
                return true;
            }

            if (Pwsh7ErrorHead().Match(text) is { Success: true } start)
            {
                head = start.Groups[1].Value;
            }
            else if (head is "Remove-Item" or "Move-Item" or "Rename-Item" && Pwsh7DriveRootRefusal().IsMatch(text))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The program names the shell said it couldn't find, in order, each once (ignoring case), at most <see cref="MaxNames"/>; a name holding a
    /// path or a space is left out (a full path that fails isn't a PATH search).
    /// </summary>
    public static IReadOnlyList<string> NotFound(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var names = new List<string>();
        foreach (string line in lines)
        {
            var match = PowerShellMiss().Match(line);
            if (!match.Success)
            {
                match = CmdMiss().Match(line.TrimStart());
            }

            if (!match.Success)
            {
                continue;
            }

            string name = match.Groups[1].Value.Trim();
            if (name.Length == 0 || name.IndexOfAny(['\\', '/', ':', ' ']) >= 0 || names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            names.Add(name);
            if (names.Count == MaxNames)
            {
                break;
            }
        }

        return names;
    }

    /// <summary>
    /// The hint for <paramref name="lines"/> (a failed isolated command's output): a sentence per program the shell couldn't find that
    /// <paramref name="find"/> places on the app's PATH and <paramref name="judge"/> says isolation can't run, then
    /// <see cref="ShellText.IsolationWorkDriveHint"/> once when a line is the Work: drive's refusal; joined by new lines; null when none.
    /// </summary>
    public static string? Hint(IEnumerable<string> lines, Func<string, string?> find, Func<string, ShellProgramVerdict> judge)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(judge);
        var all = lines as IReadOnlyCollection<string> ?? lines.ToList();
        var sentences = new List<string>();
        foreach (string name in NotFound(all))
        {
            if (find(name) is not { } path)
            {
                continue;   // not installed: the shell was right
            }

            var verdict = judge(path);
            if (verdict.Mark == ShellMark.Bad)
            {
                sentences.Add(ShellText.IsolationMissHint(name, path, verdict.Note, verdict.Under));
            }
        }

        if (WorkDriveRefused(all))
        {
            sentences.Add(ShellText.IsolationWorkDriveHint);
        }

        return sentences.Count == 0 ? null : string.Join("\n", sentences);
    }

    /// <summary>
    /// The hint for a finished session, or null: only an isolated run on Windows (the AppContainer, whose PATH search is what goes blind) that
    /// exited nonzero. Programs are found on the app's PATH, skipping the Store's aliases (an alias isn't the program), and judged against the
    /// launch's own isolation (its read folders and working folder). Used by <c>run_command</c> and <c>/cmd</c>'s foreground and background reports.
    /// </summary>
    public static string? For(ProcessSession session, IEnumerable<OutputLine> lines, Interpreters interpreters, ShellHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(interpreters);
        ArgumentNullException.ThrowIfNull(host);
        if (!host.Windows || session.Launch.Containment is not { Backend: ShellBackend.AppContainer, Isolation: { } want } || session.ExitCode is null or 0)
        {
            return null;
        }

        return Hint(lines.Select(line => line.Text), name => interpreters.Find(name, InterpreterProbe.IsStoreStub),
            path => ShellDoctor.JudgeProgram(path, want, ShellContainment.SystemFolders(), ShellContainment.ProgramFilesFolders(), host.FileExists, host.Access,
                ShellContainment.WindowsPowerShellPath()));
    }
}
