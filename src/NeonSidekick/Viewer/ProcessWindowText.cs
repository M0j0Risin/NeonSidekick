using System.Globalization;
using NeonSidekick.Shell;

namespace NeonSidekick.Viewer;

/// <summary>
/// The process window's words and <c>/process</c>'s (2026-10-05, the user's pick from the external windows brainstorm: a live
/// output window for a background process, <see cref="ProcessWindow"/>): the window's title in each state, the line it shows
/// before any output, the kill key's prompt, the command's list, notices and errors. Pinned.
/// </summary>
public static class ProcessWindowText
{
    /// <summary>The command's word. Pinned.</summary>
    public const string Word = "/process";

    /// <summary>The glyph of the count on the lower rule (2026-10-12; ⚡, the toolbar's process glyph, since 2026-11-24, the user's ask: ▶ until then). Pinned.</summary>
    public const string RuleGlyph = "⚡";

    /// <summary>
    /// The title at the right of the rule under the input line (2026-10-12, the user's ask and their mockup: <c>▶ 3</c>; <c>⚡3</c> from 2026-11-24,
    /// glued as the user wrote it; <c>⚡ 3</c> since 2026-11-27, the user's call with the pictures' gap: four cells, ⚡ two, the space, the digit), where the
    /// session's name sits on the rule above): the processes still running, the model's and <c>/cmd --bg</c>'s, and since 2026-12-05 the foreground runs past two seconds (<see cref="ProcessRegistry.Running"/>), the count PROC shows; empty — the
    /// bare rule — while none run. A double-click on it opens <c>/process</c>. Pinned.
    /// </summary>
    public static string RuleTitle(int running) =>
        running > 0 ? RuleGlyph + " " + running.ToString(CultureInfo.InvariantCulture) : "";

    /// <summary>The longest label a title or a list row carries before it is cut with an ellipsis.</summary>
    public const int LabelCells = 80;

    /// <summary>The line the window shows before the process has written anything. Pinned.</summary>
    public const string Empty = "No output yet.";

    /// <summary>The title's tail while the user has scrolled away from the newest line, as the log window's. Pinned.</summary>
    public const string PausedTail = " (paused: Ctrl+E follows)";

    /// <summary>
    /// A process's state in a few words: <c>running</c>, <c>exited 0</c>, <c>stopped by you</c>, <c>stopped by the police</c> (2026-11-30, the
    /// descendant watch, read before the exit code: it ends the job, never the session's kill) or <c>killed</c>; a limit's tail
    /// (<c>exited 0, hit the memory limit</c>) and the isolated tag when they apply. Pinned.
    /// </summary>
    public static string State(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string state = !session.HasExited
            ? "running"
            : session.StoppedByUser
                ? "stopped by you"
                : session.StoppedBy == ShellStop.Watch
                    ? ShellText.StoppedByPoliceWords
                    : session.Killed ? "killed" : "exited " + (session.ExitCode ?? -1).ToString(CultureInfo.InvariantCulture);
        return ShellText.Tagged(state + ShellText.LimitTail(session.LimitHit), session.Isolated);
    }

    /// <summary>
    /// The window's title: <c>proc_3f2a1b · npm run dev — running</c>, the paused tail while it does not follow, and while the
    /// kill key is armed <see cref="KillPrompt"/> instead, and while B is (2026-12-05) <see cref="BackgroundPrompt"/>. Pinned.
    /// </summary>
    public static string Title(ProcessSession session, bool following, bool armed, bool backgroundArmed = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (armed)
        {
            return KillPrompt(session.Id);
        }

        if (backgroundArmed)
        {
            return BackgroundPrompt(session.Id);
        }

        return $"{session.Id} · {Label(session.Label)} — {State(session)}{(following ? "" : PausedTail)}";
    }

    /// <summary>The title after the first Ctrl+K: a second within <see cref="ProcessKillArm.Window"/> stops it. Pinned.</summary>
    public static string KillPrompt(string id) => $"Press Ctrl+K again to stop {id}";

    /// <summary>The command on one line (its breaks as spaces), cut to <see cref="LabelCells"/> with an ellipsis.</summary>
    public static string Label(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        string flat = string.Join(' ', label.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return flat.Length <= LabelCells ? flat : flat[..(LabelCells - 1)] + "…";
    }

    /// <summary>The list pane's label. Pinned.</summary>
    public const string PaneLabel = Word;

    /// <summary>
    /// <c>/process</c> with nothing running or kept (reworded 2026-12-05, when foreground runs joined the list: "No background processes yet …"
    /// until then). Pinned.
    /// </summary>
    public const string NoneYet = "No processes running or kept yet: the model's run_command and your /cmd start them.";

    /// <summary>The heading over the foreground runs, shown only when both lists have rows (2026-12-05). Pinned.</summary>
    public const string ForegroundHeading = "Foreground";

    /// <summary>The heading over the background runs (2026-12-05). Pinned.</summary>
    public const string BackgroundHeading = "Background";

    /// <summary>
    /// One row of <c>/process</c>'s list: <see cref="ShellText.SessionRow"/> with <see cref="State"/>, the elapsed in whole seconds (2026-12-05,
    /// the user's ask: the time runs live, so it ticks evenly) and the cut <see cref="Label"/>; <paramref name="idCells"/> pads the id to the
    /// widest on the page, so the columns line up when ids differ in length (<c>run_</c> 10, <c>proc_</c> 11, <c>verify_</c> 13). Pinned.
    /// </summary>
    public static string Row(ProcessSession session, int idCells = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        return ShellText.SessionRow(session, State(session), 14, Label(session.Label), ShellText.ElapsedWhole(session.Elapsed), idCells);
    }

    /// <summary>
    /// The footer under <c>/process</c>'s list for <paramref name="session"/> (2026-10-07, the user's ask: the row cuts the command to
    /// <see cref="LabelCells"/>): the whole command on one line, then <c>proc_3f2a1b · exited 0 · ran 1 m 4 s · pid 4120</c>, and since
    /// 2026-12-05 who waits on a foreground run, or that it was moved or started by you (<see cref="Clause"/>). While it runs (2026-12-05,
    /// the user's ask) the band is its output instead, live: <see cref="LogTail"/> with its pid at line <paramref name="pidAt"/>'s answer
    /// for the band's rows (the menu's pin; 0 without one). Pinned.
    /// </summary>
    public static NeonSidekick.UI.MenuFooter Footer(ProcessSession session, Func<int, long>? pidAt = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.HasExited)
        {
            return new NeonSidekick.UI.MenuFooter("") { KeepLines = true, Layout = rows => LogTail(session, rows, pidAt?.Invoke(rows) ?? 0) };
        }

        string command = string.Join(' ', session.Label.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        string facts = $"{session.Id} · {State(session)} · ran {ShellText.ElapsedWhole(session.Elapsed)} · pid {session.Pid.ToString(CultureInfo.InvariantCulture)}{Clause(session)}";
        return new NeonSidekick.UI.MenuFooter(command, facts);
    }

    /// <summary>
    /// The tail of a footer's facts (2026-12-05): who waits on a running foreground run (<c> · the model's run_command waits on it</c>), that it was
    /// moved to the background, or that you started it; empty for none. The model's <c>process wait</c> on a running background run comes
    /// first (2026-12-07, the user's ask: <c> · the model's process wait waits on it</c>). A moved run that has ended says what the model knows of
    /// it (2026-12-08, review fix #135): it read the ending (<see cref="ProcessSession.ExitSeen"/>), or hears of it at its next turn. Pinned.
    /// </summary>
    public static string Clause(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.ModelWaiting && !session.HasExited)
        {
            return " · the model's process wait waits on it";
        }

        if (session.Moved)
        {
            return session.Mine ? " · moved to the background by you"
                : !session.HasExited ? " · moved to the background; the model hears when it ends"
                : session.ExitSeen ? " · moved to the background; the model read its end"
                : " · moved to the background; the model hears of it next turn";
        }

        if (session.Mine)
        {
            return " · started by you";
        }

        return session.HasExited ? "" : session.Owner switch
        {
            ForegroundOwner.RunCommand => " · the model's run_command waits on it",
            ForegroundOwner.ExecuteCode => " · the model's execute_code waits on it",
            ForegroundOwner.Cmd => " · your /cmd waits on it",
            ForegroundOwner.Verify => " · the Ralph check waits on it",
            _ => "",
        };
    }

    /// <summary>The band's pid line (2026-12-05): <c>pid 50120</c> and <see cref="Clause"/>'s tail. Pinned.</summary>
    public static string PidLine(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return "pid " + session.Pid.ToString(CultureInfo.InvariantCulture) + Clause(session);
    }

    /// <summary>
    /// The line in the output stream where the pid line is pinned when the band starts showing a run (2026-12-05, the user's ask: the pid
    /// leads when you arrive, then scrolls off with the run's next line): the top row, the newest <paramref name="rows"/> − 1 lines under it.
    /// <paramref name="unfinished"/> counts the streams' unfinished lines (0 to 2). Pure.
    /// </summary>
    public static long PinPid(long totalLines, int unfinished, int rows) => Math.Max(0, totalLines + unfinished - (rows - 1));

    /// <summary>
    /// A running process's band (2026-12-05, the user's ask): the stream of <see cref="PidLine"/> pinned at line <paramref name="pidAt"/>,
    /// every line written and the streams' unfinished lines, its last <paramref name="rows"/> joined with <c>\n</c> (never more, so no
    /// "+n more"). Each line made safe for the terminal (<see cref="BandLine"/>). No output yet: the pid, then <see cref="Empty"/>. Pure over the buffer.
    /// </summary>
    public static string LogTail(ProcessSession session, int rows, long pidAt = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (rows <= 0)
        {
            return "";
        }

        var output = session.Output;
        var unfinished = output.Unfinished();
        // The newest written lines with their numbers (1-based), read once so the count and the lines agree.
        var written = output.Tail(rows, out long firstNumber, out long lastNumber);
        long total = written.Count == 0 ? 0 : lastNumber;
        long writtenFirst = written.Count == 0 ? 0 : firstNumber - 1;
        if (total == 0 && unfinished.Count == 0)
        {
            return rows == 1 ? PidLine(session) : PidLine(session) + "\n" + Empty;
        }

        // The stream: lines 0..total-1 written, then the unfinished ones; the pid inserted before line pidAt.
        long streamCount = total + unfinished.Count + 1;
        long first = Math.Max(0, streamCount - rows);
        long pid = Math.Clamp(pidAt, 0, total + unfinished.Count);
        var shown = new List<string>();
        for (long at = first; at < streamCount; at++)
        {
            // Stream index at: before pid → written/unfinished line at; pid → the pid line; after → line at - 1.
            if (at == pid)
            {
                shown.Add(PidLine(session));
                continue;
            }

            long line = at < pid ? at : at - 1;
            if (line < total)
            {
                if (line >= writtenFirst)
                {
                    shown.Add(BandLine(written[(int)(line - writtenFirst)].Text));
                }
            }
            else
            {
                shown.Add(BandLine(unfinished[(int)(line - total)].Text));
            }
        }

        return string.Join("\n", shown);
    }

    /// <summary>
    /// One output line made safe for the band (2026-12-05): output is stored raw, colors included, and the pane writes to the terminal, where a
    /// stray escape would garble the screen. CSI sequences, OSC strings and any other <c>ESC</c> pair dropped, tabs to the next multiple of 4,
    /// every other control character (<c>\r</c> and <c>\n</c> too) and DEL dropped. Pure.
    /// </summary>
    public static string BandLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var line = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\u001b')
            {
                if (i + 1 >= text.Length)
                {
                    break;
                }

                char kind = text[i + 1];
                if (kind == '[')
                {
                    // CSI: parameters and intermediates, then one final byte @ to ~.
                    int j = i + 2;
                    while (j < text.Length && (text[j] < '@' || text[j] > '~'))
                    {
                        j++;
                    }

                    i = j;
                    continue;
                }

                if (kind == ']')
                {
                    // OSC: to BEL or ESC \.
                    int j = i + 2;
                    while (j < text.Length && text[j] != '\u0007' && !(text[j] == '\u001b' && j + 1 < text.Length && text[j + 1] == '\\'))
                    {
                        j++;
                    }

                    i = j < text.Length && text[j] == '\u001b' ? j + 1 : j;
                    continue;
                }

                i++;   // any other ESC pair
                continue;
            }

            if (c == '\t')
            {
                line.Append(' ', 4 - (line.Length % 4));
                continue;
            }

            if (char.IsControl(c))
            {
                continue;
            }

            line.Append(c);
        }

        return line.ToString();
    }

    /// <summary>
    /// <c>/cmd</c>'s live draw stopped because the line was moved to the background from <c>/process</c> (2026-12-05): the input comes back,
    /// and its end is reported as a <c>/cmd --bg</c> run's. Pinned.
    /// </summary>
    public static string CmdMovedNotice(string id) => $"({App.ChatScreen.ProcessToolGlyph} {id} moved to the background; /process shows it)";

    /// <summary>The window's title after the first B (2026-12-05): a second within <see cref="ProcessKillArm.Window"/> moves the run. Pinned.</summary>
    public static string BackgroundPrompt(string id) => $"Press B again to move {id} to the background";

    /// <summary>The list's last line: how to open one. Pinned.</summary>
    public const string ListHint = "/process <id> opens one in the process window; Ctrl+K twice there stops it.";

    /// <summary>The note beside an id on <c>/process</c>'s argument list: its state and command.</summary>
    public static string CompletionNote(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return $"{State(session)} · {Label(session.Label)}";
    }

    /// <summary><c>/process &lt;id&gt;</c>'s notice once the window shows it. Pinned.</summary>
    public static string OpenedNotice(string id) => $"({App.ChatScreen.ProcessToolGlyph} {id} in the process window; Ctrl+K twice there stops it)";

    /// <summary><c>/process &lt;id&gt;</c> where no window can be made (neither Windows nor a Mac, or headless). Pinned.</summary>
    public const string Unavailable = "The process window needs Windows or a Mac; the model's process tool can still read a process's output.";

    /// <summary>The same error on a Mac (2026-10-07): the window works there, but only with a window server. Pinned.</summary>
    public const string UnavailableMac = "The process window needs the Mac's desktop (there is no window server here, over SSH, say); the model's process tool can still read a process's output.";

    /// <summary>The error for this system: <see cref="UnavailableMac"/> on a Mac, <see cref="Unavailable"/> elsewhere.</summary>
    public static string UnavailableHere => OperatingSystem.IsMacOS() ? UnavailableMac : Unavailable;

    /// <summary><c>/process &lt;id&gt;</c> when the window could not be made. Pinned.</summary>
    public static string WindowFailedError(string detail) => $"Could not open the process window: {detail}";

    /// <summary><c>/process &lt;id&gt;</c> naming no session. Pinned.</summary>
    public static string NoMatchError(string id) => $"No process matches '{id}'; /process lists them.";

    /// <summary><c>/process &lt;id&gt;</c> matching several sessions. Pinned.</summary>
    public static string AmbiguousError(string id, IReadOnlyList<string> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        return $"'{id}' matches {string.Join(", ", matches)}; type more of the id.";
    }

    /// <summary><c>/process</c> given more than one word. Pinned.</summary>
    public static string UsageError(string args) => $"/process takes nothing or a process id, not '{args}'.";

    // ── /process's questions and notices (2026-12-06, review #45: moved here from ProcessMenu) ──

    /// <summary>The question before the kill: <c>⚡ Stop proc_3f2a1b (npm run dev)?</c></summary>
    public static string KillPrompt(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return App.ChatScreen.ProcessToolGlyph + " Stop " + session.Id + " (" + Label(session.Label) + ")?";
    }

    /// <summary>
    /// The line under a foreground run's kill question (2026-12-05): what its waiter gets; null for a background run. Pinned.
    /// </summary>
    public static string? KillCaption(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Moved || session.Mine && session.Owner is null ? null : session.Owner switch
        {
            ForegroundOwner.RunCommand or ForegroundOwner.ExecuteCode => "The model gets what it printed so far.",
            ForegroundOwner.Cmd => "Your /cmd keeps what it printed so far.",
            ForegroundOwner.Verify => "The Ralph loop stops.",
            _ => null,
        };
    }

    /// <summary>The question before a move to the background (2026-12-05): <c>⚡ Move run_7c1e09 (dotnet test …) to the background?</c> Pinned.</summary>
    public static string BackgroundPrompt(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return App.ChatScreen.ProcessToolGlyph + " Move " + session.Id + " (" + Label(session.Label) + ") to the background?";
    }

    /// <summary>The line under it: who stops waiting. Pinned.</summary>
    public static string BackgroundCaption(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Owner == ForegroundOwner.Cmd ? "Your /cmd stops waiting; it keeps running." : "The model stops waiting; it keeps running.";
    }

    /// <summary>A declined move: the run stays where it was. Pinned.</summary>
    public static string KeptForegroundNotice(string id) => "(" + App.ChatScreen.ProcessToolGlyph + " " + id + " kept in the foreground)";

    /// <summary>
    /// What a move to the background said (2026-12-05), the pane's and the window's alike: moved, or why not — already in the background, a
    /// Ralph check, an <c>execute_code</c> run, ended, at the cap, the app closing. Pinned.
    /// </summary>
    public static string BackgroundNotice(BackgroundOutcome outcome, ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string glyph = App.ChatScreen.ProcessToolGlyph;
        return outcome switch
        {
            BackgroundOutcome.Moved => "(" + glyph + " " + session.Id + " moved to the background)",
            BackgroundOutcome.AlreadyBackground => "(" + glyph + " " + session.Id + " runs in the background already)",
            BackgroundOutcome.RalphCheck => "(" + glyph + " " + session.Id + " can't move: the Ralph check waits for its result)",
            BackgroundOutcome.Script => "(" + glyph + " " + session.Id + " can't move: execute_code's script folder goes when it ends)",
            BackgroundOutcome.AtCap => ShellText.TooManyProcesses(ProcessRegistry.MaxRunning),
            BackgroundOutcome.ShuttingDown => "(" + glyph + " " + session.Id + " can't move: the app is closing)",
            _ => EndedNotice(session),
        };
    }

    /// <summary>The kill sent: the exit's own line follows in the chat.</summary>
    public static string StoppingNotice(string id) => "(" + App.ChatScreen.ProcessToolGlyph + " stopping " + id + ")";

    /// <summary>The kill on a process that has ended already (or ended while the question stood): its state, nothing done.</summary>
    public static string EndedNotice(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return "(" + App.ChatScreen.ProcessToolGlyph + " " + session.Id + " has ended: " + State(session) + ")";
    }
}
