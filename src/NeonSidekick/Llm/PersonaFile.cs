using NeonSidekick.Diagnostics;

namespace NeonSidekick.Llm;

/// <summary>
/// The editable persona: <c>persona.md</c> in the profile directory. When the file exists and has
/// text, that text replaces <see cref="Assistant.DefaultPersona"/> (the repo's <c>assets/prompts/persona.md</c>
/// since 2026-10-03, what <c>/profile persona</c> seeds the file with) — only the persona;
/// the operating rules follow it (<see cref="Assistant.OperatingRules"/>, or <c>operata.md</c>
/// through <see cref="OperataFile"/>), so nothing the persona says can switch the clock tools off.
/// Absent or blank, the default applies. The mechanics are <see cref="PromptFile"/>'s.
/// </summary>
public sealed class PersonaFile : PromptFile
{
    public const string FileName = "persona.md";

    /// <summary>Characters kept. A persona is a paragraph or three; the prompt goes out on every request.</summary>
    public const int MaxLength = 4000;

    public const string Category = "Persona";

    /// <param name="directory">The profile directory; the file is <see cref="FileName"/> under it.</param>
    /// <param name="profileName">The profile whose name the built-in text goes by (<see cref="Assistant.DefaultPersonaFor"/>, 2026-12-18); null is Neon,
    /// for a caller that only reads the file.</param>
    public PersonaFile(string directory, string? profileName = null)
        : base(directory, FileName, Assistant.DefaultPersonaFor(profileName), Category, "Persona", MaxLength)
    {
    }

    /// <summary>
    /// A persona's text moved from one profile to another (2026-12-19: a renamed or copied profile went on introducing itself by the old name): when its
    /// first line is exactly the built-in identity of <paramref name="from"/>, that of <paramref name="to"/> in its place, the rest as it is; null when
    /// there is nothing to change. A line the user wrote, a name they chose included, never matches. Pure.
    /// </summary>
    public static string? Renamed(string text, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(text);
        string old = Assistant.IdentityFor(from);
        string now = Assistant.IdentityFor(to);
        int end = text.IndexOfAny(['\r', '\n']);
        return old != now && string.Equals(end < 0 ? text : text[..end], old, StringComparison.Ordinal) ? now + text[old.Length..] : null;
    }

    /// <summary>
    /// <see cref="Renamed"/> over the <c>persona.md</c> in <paramref name="directory"/>, its encoding and line ends kept. Never throws: the move or the copy
    /// it follows has been done, so a failure is a log line.
    /// </summary>
    public static void Rename(string directory, string from, string to)
    {
        string path = Path.Combine(directory, FileName);
        try
        {
            if (!File.Exists(path) || Renamed(Files.TextFile.Decode(File.ReadAllBytes(path), out var codec), from, to) is not { } text)
            {
                return;
            }

            if (codec.Encode(text) is not { } bytes)
            {
                DiagnosticLog.Info(Category, $"{FileName} still goes by its old name: its encoding can't hold the new one.");
                return;
            }

            Files.WorkingDirectory.WriteAtomically(path, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Info(Category, $"{FileName} still goes by its old name: {ex.Message}");
        }
    }

    /// <summary>
    /// The variable that tells an Electron editor (VS Code, Obsidian, Typora, …) not to attach to
    /// its parent's console. A GUI process started by the shell has no stdout of its own, so
    /// Electron calls <c>AttachConsole(ATTACH_PARENT_PROCESS)</c> at startup and logs into ours for
    /// as long as it runs (<c>[main …] StorageMainService</c>, <c>Unknown channel: …</c> in the
    /// transcript). VS Code's own <c>code</c> launcher sets this before spawning <c>Code.exe</c>.
    /// Pinned.
    /// </summary>
    public const string NoAttachConsoleVariable = "ELECTRON_NO_ATTACH_CONSOLE";

    /// <summary>
    /// Opens <paramref name="path"/> in whatever Windows associates with it (a shell execute, which
    /// also shows the "how do you want to open this" dialog when nothing is; Explorer for a folder);
    /// falls back to Notepad when the shell refuses. Does not wait: the operator edits, saves and
    /// asks the next question. Tells an Electron editor not to attach to this console, which would
    /// otherwise fill the transcript with its logging. Throws when neither launch worked; the
    /// screen prints the detail. <c>/profile persona</c>, <c>/profile operata</c>, <c>/profile vocalia</c>, <c>/explore</c>
    /// and the <c>open</c> tool all come here; a URL goes to <see cref="OpenInBrowser"/>, which
    /// shares <see cref="ShellOpen"/> and never the Notepad fallback.
    /// </summary>
    public static void OpenInEditor(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            ShellOpen(path);
            return;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DiagnosticLog.Info(Category, $"Shell open of {Path.GetFileName(path)} failed ({ex.Message}); trying {(OperatingSystem.IsWindows() ? "Notepad" : "the default text editor")}.");
        }

        // macOS (2026-10-06): open -t, the default text editor (TextEdit unless the user chose another), Notepad's place; through
        // StartOpen since 2026-10-07, so it never has the terminal.
        if (OperatingSystem.IsMacOS())
        {
            StartOpen(["-t", path]);
            return;
        }

        var notepadStart = OperatingSystem.IsWindows()
            ? new System.Diagnostics.ProcessStartInfo("notepad.exe") { UseShellExecute = false }
            : new System.Diagnostics.ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, ArgumentList = { "-t" } };
        notepadStart.ArgumentList.Add(path);   // quoted for us: a settings path with a space in it
        using var notepad = System.Diagnostics.Process.Start(notepadStart);
    }

    /// <summary>
    /// Opens <paramref name="url"/> in the user's default browser: the same shell execute as the
    /// editor, with no fallback — Notepad handed <c>https://…</c> would make a file of it. Throws
    /// (<see cref="System.ComponentModel.Win32Exception"/>) when the shell refuses; the
    /// <c>open_url</c> tool turns that into a sentence. Does not wait.
    /// </summary>
    public static void OpenInBrowser(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ShellOpen(url);
    }

    /// <summary>
    /// Opens a new Windows Terminal window in <paramref name="folder"/> (<c>/terminal</c> and Ctrl+., 2026-10-03, the user's ask:
    /// "similar to /explore", a new window rather than a tab in this one): <c>wt.exe -w new -d &lt;folder&gt;</c> through a shell
    /// execute, which finds the app-execution alias, so the window runs Windows Terminal's default profile. Where there is no
    /// Windows Terminal the shell refuses, and <c>cmd.exe</c> is shell-executed in the folder instead: a console window of its own
    /// (Windows Terminal itself where it is the default terminal). Not waited for. Throws when neither launch worked; the screen
    /// prints the detail. A deliberate launch at this process-start site, beside the editor and the shell open. On a Mac
    /// (2026-10-07) <c>/usr/bin/open</c> starts Terminal or iTerm2 in the folder instead (<see cref="Viewer.TerminalPick.OpenTerminalArguments"/>).
    /// </summary>
    public static void OpenTerminal(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (OperatingSystem.IsMacOS())
        {
            // A Mac (2026-10-07, the user's ask): /usr/bin/open by its path, as the text editor's fallback above, with the terminal
            // app and the folder as arguments (Viewer.TerminalPick.OpenTerminalArguments): Terminal or iTerm2, a window or a tab
            // in the folder. No new process-start site. All three streams redirected (the user's find, the same day: with them
            // inherited .NET hands the child the terminal, putting echo and line mode back until it exits, and the terminal's answer
            // to the app's cursor query was echoed into the transcript as ^[[8;1R) — pbcopy's and pbpaste's rule while the clipboard used them; StartOpen.
            StartOpen(Viewer.MacTerminal.OpenArguments(folder));
            return;
        }

        try
        {
            using var terminal = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("wt.exe", TerminalArguments(folder)) { UseShellExecute = true });
            return;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DiagnosticLog.Info(Category, $"Windows Terminal did not start ({ex.Message}); opening a console window instead.");
        }

        using var console = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = true, WorkingDirectory = folder });
    }

    /// <summary>
    /// Opens <paramref name="path"/>, a folder or a file, in the code editor (<c>/code</c> and Ctrl+., 2026-12-13, the user's ask), not waited
    /// for. A <paramref name="editorCommand"/> runs as <see cref="OpenImage"/>'s does (<see cref="App.DraftFile.EditorStart"/>: <c>code</c>,
    /// <c>cursor</c>, a quoted path); empty finds VS Code (<see cref="Files.CodeEditorFinder"/>) and starts it with the path as its one
    /// argument, as Explorer's "Open with Code" does; on a Mac <c>open -a</c> the app. Sets <see cref="NoAttachConsoleVariable"/> first (VS Code
    /// is Electron). Throws when VS Code isn't there or the launch fails; the screen prints the detail. No new process-start site.
    /// </summary>
    public static void OpenCode(string path, string editorCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(editorCommand);
        Environment.SetEnvironmentVariable(NoAttachConsoleVariable, "1");
        if (!string.IsNullOrWhiteSpace(editorCommand))
        {
            StartEditor(editorCommand.Trim(), path);
            return;
        }

        string found = Files.CodeEditorFinder.Here() ?? throw new InvalidOperationException(App.ChatScreen.CodeNotFoundError);
        if (OperatingSystem.IsMacOS())
        {
            StartOpen(CodeOpenArguments(found, path));
            return;
        }

        using var code = System.Diagnostics.Process.Start(CodeStart(found, path));
    }

    /// <summary>VS Code's start on Windows: the program with <paramref name="path"/> as its one argument, quoted for us. Pure; pinned.</summary>
    public static System.Diagnostics.ProcessStartInfo CodeStart(string program, string path)
    {
        var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add(path);
        return start;
    }

    /// <summary>The Mac's <c>open</c> arguments for VS Code: <c>-a &lt;app&gt; &lt;path&gt;</c>. Pure; pinned.</summary>
    public static IReadOnlyList<string> CodeOpenArguments(string app, string path) => ["-a", app, path];

    /// <summary>
    /// <c>wt.exe</c>'s command line for <see cref="OpenTerminal"/>: a new window (<c>-w new</c>) starting in <paramref name="folder"/>
    /// (<c>-d</c>), the folder quoted by the argv rules (a backslash run before the closing quote doubled, so <c>D:\</c> stays
    /// <c>D:\</c>) and each <c>;</c> escaped as <c>\;</c>, since <c>wt</c> splits its commands at a bare one. Pure; pinned.
    /// </summary>
    public static string TerminalArguments(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        // A quote cannot be in a Windows path; a backslash run before anything else stays as it is, the closing one doubled (App.DraftFile.ArgvTail,
        // shared with the editor's cmd line since 2026-12-14, review #17).
        string escaped = folder.Replace(";", "\\;", StringComparison.Ordinal);
        return "-w new -d \"" + escaped + App.DraftFile.ArgvTail(escaped) + "\"";
    }

    /// <summary>
    /// The shell-execute call behind the editor, Explorer and the browser: whatever Windows
    /// associates with <paramref name="target"/> (<c>open</c> / <c>xdg-open</c> elsewhere), not waited
    /// for (<see cref="EditAndWaitAsync"/> is the one launch that waits). Sets <see cref="NoAttachConsoleVariable"/> first — the ONE environment write in the
    /// app, child-directed: a shell-execute child inherits our environment block and nothing in
    /// NeonSidekick reads it (<c>EnvironmentOverrides</c> stays the only reader).
    /// </summary>
    public static void ShellOpen(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        Environment.SetEnvironmentVariable(NoAttachConsoleVariable, "1");
        if (OperatingSystem.IsMacOS())
        {
            StartOpen([target]);   // what .NET's shell execute runs on a Mac, with the streams redirected (2026-10-07, StartOpen)
            return;
        }

        using var shell = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
    }

    /// <summary>
    /// <c>/usr/bin/open</c> with <paramref name="arguments"/> on a Mac (2026-10-07), not waited for: what .NET's shell execute runs
    /// there, but with all three streams redirected. With them inherited .NET hands the child the terminal, putting echo and line
    /// mode back until it exits, and whatever the terminal sent meanwhile was echoed onto the screen (the user's find: the answer to
    /// the app's cursor query as <c>^[[8;1R</c> after <c>/terminal</c>) — the rule pbcopy and pbpaste kept while the clipboard used them. open says nothing on success;
    /// its refusal (no app for the file, an app that is gone) is read off the thread and logged. Throws when open does not start.
    /// </summary>
    private static void StartOpen(IEnumerable<string> arguments)
    {
        var opened = System.Diagnostics.Process.Start(OpenStart(arguments)) ?? throw new InvalidOperationException("open did not start.");
        opened.StandardInput.Close();
        _ = Task.Run(async () =>
        {
            using (opened)
            {
                var output = opened.StandardOutput.ReadToEndAsync();
                string error = await opened.StandardError.ReadToEndAsync().ConfigureAwait(false);
                await output.ConfigureAwait(false);
                await opened.WaitForExitAsync().ConfigureAwait(false);
                if (opened.ExitCode != 0)
                {
                    DiagnosticLog.Warn(Category, $"open refused (exit {opened.ExitCode}): {error.Trim()}");
                }
            }
        });
    }

    /// <summary><see cref="StartOpen"/>'s start, all three streams redirected; <c>/draft</c> waits for one of its own (2026-12-16). Pure; pinned.</summary>
    public static System.Diagnostics.ProcessStartInfo OpenStart(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var start = new System.Diagnostics.ProcessStartInfo("/usr/bin/open")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    /// <summary>
    /// A configured editor command started and not waited for (<see cref="OpenCode"/>, <see cref="OpenImage"/>): <see cref="App.DraftFile.EditorStart"/>.
    /// Off Windows its exit is watched off the thread and a failure logged (2026-12-16): its own words go to <c>/dev/null</c> since then, where a
    /// command that isn't there used to print over the screen. Throws when it can't start.
    /// </summary>
    private static void StartEditor(string editorCommand, string path)
    {
        var editor = System.Diagnostics.Process.Start(App.DraftFile.EditorStart(editorCommand, path));
        if (editor is null || OperatingSystem.IsWindows())
        {
            editor?.Dispose();
            return;
        }

        _ = Task.Run(async () =>
        {
            using (editor)
            {
                await editor.WaitForExitAsync().ConfigureAwait(false);
                if (editor.ExitCode != 0)
                {
                    DiagnosticLog.Warn(Category, $"The editor command \"{editorCommand}\" ended with exit code {editor.ExitCode}.");
                }
            }
        });
    }

    /// <summary>
    /// Opens <paramref name="path"/> for editing and waits for the editor to exit (<c>/draft</c>,
    /// 2026-09-19). A blank <paramref name="editorCommand"/> is <see cref="ShellOpen"/>'s launch —
    /// whatever Windows associates with the file — waited for; a shell execute that hands the file
    /// to a running instance returns no process (Windows 11's Notepad, VS Code) and the wait ends at
    /// once, which is what the <c>Draft editor</c> setting is for: a command line
    /// (<c>code --wait</c>) run through <c>cmd.exe /s /c "&lt;command&gt; "&lt;path&gt;""</c>
    /// (<see cref="App.DraftFile.CommandLine"/>) with no window of its own, so <c>cmd</c> resolves
    /// the word through <c>PATH</c> and <c>PATHEXT</c> and nothing here reads the environment
    /// (<c>EnvironmentOverrides</c> stays its one reader). Sets <see cref="NoAttachConsoleVariable"/>
    /// first, as <see cref="ShellOpen"/> does. Throws <see cref="System.ComponentModel.Win32Exception"/>
    /// or <see cref="InvalidOperationException"/> when the launch fails; the token ends the wait
    /// (<see cref="OperationCanceledException"/>) and leaves the editor running.
    /// </summary>
    public static async Task EditAndWaitAsync(string path, string editorCommand, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(editorCommand);
        Environment.SetEnvironmentVariable(NoAttachConsoleVariable, "1");
        System.Diagnostics.ProcessStartInfo start = string.IsNullOrWhiteSpace(editorCommand)
            ? OperatingSystem.IsMacOS() ? OpenStart([path])   // what the shell execute runs there, the streams redirected (2026-12-16)
                : new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }
            : App.DraftFile.EditorStart(editorCommand.Trim(), path);
        using var editor = System.Diagnostics.Process.Start(start);
        if (editor is null)
        {
            // The shell handed the file to a process already running: nothing to wait for.
            return;
        }

        await editor.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens a picture for editing, not waited for (later on 2026-09-24, the user's ask: a double-clicked thumbnail "in the
    /// default image editing application for the OS … overridden with a path to an editor similar to /draft"). A blank
    /// <paramref name="editorCommand"/> is a shell execute with the <c>edit</c> verb — the editor Windows registers for
    /// the type (Paint for png, jpg, bmp) — and, for a type with no edit verb, the plain open, its viewer. A command line
    /// (<c>mspaint</c>, a quoted GIMP path) runs through <c>cmd.exe /s /c "&lt;command&gt; "&lt;path&gt;""</c> with no window of
    /// its own, <see cref="EditAndWaitAsync"/>'s launch (<see cref="App.DraftFile.CommandLine"/>). Sets
    /// <see cref="NoAttachConsoleVariable"/> first. Throws <see cref="System.ComponentModel.Win32Exception"/> or
    /// <see cref="InvalidOperationException"/> when the launch fails; the screen prints the detail.
    /// </summary>
    public static void OpenImage(string path, string editorCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(editorCommand);
        Environment.SetEnvironmentVariable(NoAttachConsoleVariable, "1");
        if (!string.IsNullOrWhiteSpace(editorCommand))
        {
            StartEditor(editorCommand.Trim(), path);
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            // No edit verb off Windows: the picture's default app.
            ShellOpen(path);
            return;
        }

        try
        {
            using var edit = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "edit" });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DiagnosticLog.Info(Category, $"No edit verb for {Path.GetFileName(path)} ({ex.Message}); opening it instead.");
            ShellOpen(path);
        }
    }

    /// <summary>The persona text as the prompt carries it: CRLF folded to LF, trimmed, cut at <see cref="MaxLength"/> with an ellipsis. Pure; pinned.</summary>
    public static string Normalize(string raw) => Normalize(raw, out _);

    public static string Normalize(string raw, out bool truncated) => Normalize(raw, MaxLength, out truncated);

    public static string TruncatedWarning(int length) => TruncatedWarning(FileName, MaxLength, length);

    public static string UnreadableWarning(string detail) => UnreadableWarning(FileName, "persona", detail);
}
