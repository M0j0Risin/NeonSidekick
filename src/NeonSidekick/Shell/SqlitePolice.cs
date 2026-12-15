using System.Text.RegularExpressions;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>
/// The shell police's SQLite rule (2026-10-05, the user's call after a model, under Shell policy yolo, wrote a script
/// that inserted into a database SQLite mode kept read-only): while the SQLite tools are on and <c>Shell › Police</c> is, a
/// <c>run_command</c> line, an <c>execute_code</c> script or a <c>process</c> write that reaches SQLite is refused before the gate is
/// asked, whatever the policy, so a database is reached only through the sqlite_ tools, whose layers, mode, kinds and allow pane
/// then hold. Reaching SQLite is, case ignored: the word <c>sqlite</c> anywhere (the sqlite3 CLI, Python's sqlite3,
/// System.Data.SQLite, Microsoft.Data.Sqlite, better-sqlite3, node:sqlite, PSSQLite); a file <c>sqlite.json</c> names, by its full
/// path or its file name; and a database file name (<see cref="DatabaseGuard.HasDatabaseName"/>) — in a line any token, in a
/// script only quoted or after a slash, so <c>self.db</c> is no file. A line's own script files (<see cref="ScriptFiles"/>) are read
/// as scripts: <c>write_file insert.py</c> then <c>python insert.py</c> is caught at the second call. A tripwire like
/// <see cref="ForbiddenStrings"/>, not a sandbox: text built in pieces gets past it; only the <c>ask</c> policy shows the user every
/// command. A package-manager command that only installs, removes, restores or lists packages is not judged (2026-10-10, the
/// user's call, <see cref="PackageCommands"/>): <c>dotnet add package Microsoft.Data.Sqlite</c> declares a dependency, reaches no
/// database. Pure but for <see cref="ScriptFiles"/>' reads. Since 2026-10-25 (the DuckDB tools) the words and file names follow the guard's
/// families (<see cref="DatabaseGuard.Families"/>): DuckDB's word <c>duckdb</c> anywhere (the CLI, <c>import duckdb</c>, DuckDB.NET) and its
/// <c>.duckdb</c>/<c>.ddb</c> names while the DuckDB tools are on. A data file on a line (<c>sales.parquet</c>) is never refused.
/// </summary>
public static partial class SqlitePolice
{
    /// <summary>The word every SQLite driver's, module's and CLI's name holds.</summary>
    public const string Word = "sqlite";

    /// <summary>
    /// The other words that reach SQLite (2026-10-24, the database review's G15): Python's <c>apsw</c>, a SQLite wrapper whose name holds no
    /// <c>sqlite</c>.
    /// </summary>
    public static readonly IReadOnlyList<string> OtherWords = ["apsw"];

    /// <summary>The word every DuckDB client's, module's and CLI's name holds (2026-10-25).</summary>
    public const string DuckDbWord = "duckdb";

    /// <summary>The words that reach the families <paramref name="guard"/> guards.</summary>
    private static IEnumerable<string> WordsFor(DatabaseGuard guard)
    {
        if (guard.Has(DatabaseFamilies.Sqlite))
        {
            yield return Word;
            foreach (string other in OtherWords)
            {
                yield return other;
            }
        }

        if (guard.Has(DatabaseFamilies.DuckDb))
        {
            yield return DuckDbWord;
        }
    }

    /// <summary>
    /// The script files a line may run that <see cref="ScriptFiles"/> reads: the interpreters' and shells' own. Since 2026-10-24 (the database
    /// review's Q2) the Windows Script Host's, more shells', and the languages a launcher runs from source too.
    /// </summary>
    public static readonly IReadOnlySet<string> ScriptExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".py", ".pyw", ".ps1", ".psm1", ".js", ".mjs", ".cjs", ".ts", ".sql", ".bat", ".cmd", ".sh", ".rb", ".pl", ".php", ".lua", ".cs", ".csx", ".r",
        ".vbs", ".vbe", ".wsf", ".jse", ".psd1", ".bash", ".zsh", ".ksh", ".fish", ".tcl", ".awk", ".java", ".go", ".swift", ".jl", ".kts", ".groovy",
        ".exs", ".mts", ".cts", ".tsx", ".jsx",
    };

    /// <summary>The extensions cmd tries for a command named without one, in its lookup's order (Q2: <c>run</c> ran <c>run.bat</c> unread).</summary>
    public static readonly IReadOnlyList<string> CommandExtensions = [".bat", ".cmd"];

    /// <summary>How many script files <see cref="ScriptFiles"/> reads for one line, the ones they name among them (Q2).</summary>
    public const int MaxScripts = 32;

    /// <summary>The largest script file <see cref="ScriptFiles"/> reads; a bigger one is passed over by it and refused by <see cref="ShellPoliceChecks"/> (<see cref="OversizedScript"/>).</summary>
    public const long MaxScriptBytes = 1_000_000;

    /// <summary>
    /// What in <paramref name="text"/> reaches SQLite — the word as written with the name around it (<c>sqlite3</c>,
    /// <c>Microsoft.Data.Sqlite</c>), a named database's file name, or a database file name — else null.
    /// <paramref name="script"/> reads it as a script (database file names only quoted or after a slash).
    /// </summary>
    public static string? Find(string text, bool script, DatabaseGuard guard)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(guard);
        int at = -1;
        foreach (string word in WordsFor(guard))
        {
            int found = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (found >= 0 && (at < 0 || found < at))
            {
                at = found;
            }
        }

        if (at >= 0)
        {
            int start = at, end = at + 1;
            while (start > 0 && IsNameChar(text[start - 1]))
            {
                start--;
            }

            while (end < text.Length && IsNameChar(text[end]))
            {
                end++;
            }

            return text[start..end];
        }

        foreach (string named in guard.NamedFiles)
        {
            if (Contains(text, named) || Contains(text, named.Replace('\\', '/')))
            {
                return Path.GetFileName(named);
            }
        }

        foreach (string name in guard.NamedFileNames)
        {
            if (ContainsName(text, name))
            {
                return name;
            }
        }

        var patterns = PatternsFor(guard.Families);
        var match = (script ? patterns.Script : patterns.Line).Match(text);
        return match.Success ? match.Groups["name"].Value : null;
    }

    /// <summary>
    /// A line as the database police judge it (2026-10-24, the database review's Q5): without its package-manager segments, its lookups
    /// (<see cref="AdminPolice.WithoutLookups"/>: a <c>grep sqlite</c> reaches nothing) and a <c>git commit</c>'s message, the rest as written.
    /// </summary>
    public static string Judged(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CommitMessage().Replace(AdminPolice.WithoutLookups(PackageCommands.Strip(command)), "");
    }

    /// <summary>
    /// The script files <paramref name="command"/> names — a token ending one of <see cref="ScriptExtensions"/> that is a file,
    /// read from <paramref name="workdir"/>, inside <paramref name="root"/>, no bigger than <see cref="MaxScriptBytes"/> — with
    /// their text, each once; one that cannot be read is passed over.
    /// </summary>
    public static IReadOnlyList<(string Name, string Text)> ScriptFiles(string command, string workdir, string root)
    {
        var found = new List<(string Name, string Text)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Full, long Length)>(ScriptPaths(command, workdir, root));
        while (queue.Count > 0 && found.Count < MaxScripts)
        {
            var (full, length) = queue.Dequeue();
            if (length > MaxScriptBytes || !seen.Add(full))
            {
                continue;
            }

            string text;
            try
            {
                text = File.ReadAllText(full);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;   // a file that cannot be read: nothing to judge
            }

            found.Add((Path.GetFileName(full), text));

            // The scripts a script names, read too (2026-10-24, the database review's Q2: subprocess.run(["python", "inner.py"]) ran a file no
            // police read), from its own folder or the line's, inside the root, up to MaxScripts in all.
            foreach (Match named in NamedScript().Matches(text))
            {
                foreach (string from in new[] { Path.GetDirectoryName(full) ?? workdir, workdir })
                {
                    if (ScriptPath(named.Groups["name"].Value, from, root) is { } inner)
                    {
                        queue.Enqueue(inner);
                        break;
                    }
                }
            }
        }

        return found;
    }

    /// <summary>The file <paramref name="word"/> names from <paramref name="from"/> when it is one inside <paramref name="root"/>, with its size; else null.</summary>
    private static (string Full, long Length)? ScriptPath(string word, string from, string root)
    {
        try
        {
            string full = Path.GetFullPath(Path.Combine(from, word));
            string rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            return full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full)
                ? (full, new FileInfo(full).Length)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;   // a token that is no path
        }
    }

    /// <summary>
    /// The name of the first script file <paramref name="command"/> names (as <see cref="ScriptFiles"/> finds them) that is over
    /// <see cref="MaxScriptBytes"/>, else null (later on 2026-10-19, the third shell review: <see cref="ScriptFiles"/> passed one over unread,
    /// and every police read that as clean, so a script padded past the limit reached a database or changed a service).
    /// </summary>
    public static string? OversizedScript(string command, string workdir, string root) =>
        ScriptPaths(command, workdir, root).Where(file => file.Length > MaxScriptBytes).Select(file => Path.GetFileName(file.Full)).FirstOrDefault();

    /// <summary>
    /// A word with a leading <c>$(</c> or <c>@(</c> taken off (2026-12-13, review #28): an unspaced <c>$(./db.sh)</c> kept its opener through the
    /// trim, so its path never existed and the word held a <c>$</c>, and neither police read the script it ran. The opener is still read from the
    /// raw word. A substitution anywhere else in a word (<c>out=$(./db.sh)</c>, <c>"$(./db.sh arg)"</c>) is read by <see cref="Substitutions"/>.
    /// </summary>
    private static string Unwrapped(string raw) =>
        raw.StartsWith("$(", StringComparison.Ordinal) || raw.StartsWith("@(", StringComparison.Ordinal) ? raw[2..] : raw;

    /// <summary>
    /// The inner text of each <c>$( )</c>, <c>@( )</c> and backtick substitution in <paramref name="command"/>, wherever it stands in a word
    /// (2026-12-13, review #7: <c>out=$(./db.sh)</c>, <c>"$(./db.sh)"</c> and <c>echo $(./dbtool)</c> ran a script neither police read). Only the
    /// outermost spans; a span left open runs to the line's end. Each is read as a statement of its own, its own substitutions in turn.
    /// </summary>
    internal static List<string> Substitutions(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var spans = new List<string>();
        int i = 0;
        while (i < command.Length)
        {
            char c = command[i];
            if (c is '$' or '@' && i + 1 < command.Length && command[i + 1] == '(')
            {
                int start = i + 2;
                int depth = 1;
                int j = start;
                for (; j < command.Length; j++)
                {
                    if (command[j] == '(')
                    {
                        depth++;
                    }
                    else if (command[j] == ')' && --depth == 0)
                    {
                        break;
                    }
                }

                spans.Add(command[start..j]);
                i = j + 1;
            }
            else if (c == '`')
            {
                int close = command.IndexOf('`', i + 1);
                int stop = close < 0 ? command.Length : close;
                spans.Add(command[(i + 1)..stop]);
                i = stop + 1;
            }
            else
            {
                i++;
            }
        }

        return spans;
    }

    // The line, then each substitution's inner text as a statement of its own, nested ones too (review #7), to the prefix reader's depth as
    // RunSubstitutions reads (2026-12-14, review #6 of the series over 906496a9^..ce6dae73): an unclosed $( runs to the line's end, so 50,000 of
    // them nested 50,000 iterators, rescanned the line at each level and ended in a stack overflow no catch can stop.
    private static IEnumerable<string> WithSubstitutions(string command, int depth = 0)
    {
        yield return command;
        if (depth >= CommandPrefix.MaxDepth)
        {
            yield break;
        }

        foreach (string inner in Substitutions(command))
        {
            foreach (string text in WithSubstitutions(inner, depth + 1))
            {
                yield return text;
            }
        }
    }

    /// <summary>
    /// The words of <paramref name="command"/> that name a script: by extension; the first word after an interpreter and its options (a value
    /// option's value stepped over, an inline-code option ending the search); and since 2026-10-24 (review Q2) a command named without an
    /// extension at a statement's start, which cmd looks up as a <c>.bat</c> or <c>.cmd</c> beside it. Since 2026-12-13 (review #7) each
    /// substitution's inner text is read as a statement too.
    /// </summary>
    private static IEnumerable<string> ScriptWords(string command) => WithSubstitutions(command).SelectMany(ScriptWordsOf);

    private static IEnumerable<string> ScriptWordsOf(string command)
    {
        bool afterInterpreter = false;
        bool skipValue = false;
        bool atStart = true;
        string? runner = null;   // the interpreter whose options are read (2026-12-11, review #26)
        foreach (Match token in Token().Matches(command))
        {
            string raw = token.Value;
            string word = Unwrapped(raw).Trim('"', '\'', '`', '(', ')', ';', ',', '&', '|', '[', ']', '{', '}');
            bool breaks = raw is "&&" or "||" or ";" or "|" or "&" || raw.EndsWith(';') || raw.EndsWith('|') || raw.EndsWith('&');
            if (word.Length == 0)
            {
                atStart |= breaks;
                afterInterpreter &= !breaks;
                continue;
            }

            if (skipValue)
            {
                skipValue = false;
                if (ScriptExtensions.Contains(Path.GetExtension(word)))
                {
                    yield return word;   // a value that is itself a script (node --require ./x.js): read it (2026-10-24, the review of these fixes)
                }

                continue;
            }

            if (afterInterpreter && ShellLaunchers.IsPowerShellColonScript(word, runner))
            {
                // pwsh's colon word is its script file (2026-12-14, review #3): read it, as pwsh would run it.
                afterInterpreter = false;
                atStart = breaks;
                yield return word;
                continue;
            }

            if (afterInterpreter && ShellLaunchers.IsOptionWord(word, runner))
            {
                // An interpreter option: an inline command or a module ends the search (2026-10-22, the shell-review fixes: `bash -c echo hi`
                // read `echo` as a script); a value option's value is stepped over; any other flag leaves the script still to come.
                if (ShellLaunchers.IsInlineOption(word, runner))
                {
                    afterInterpreter = false;
                }
                else if (ShellLaunchers.IsValueOption(word, runner))
                {
                    skipValue = true;
                }

                continue;
            }

            if (afterInterpreter)
            {
                afterInterpreter = false;
                atStart = breaks;
                yield return word;
                continue;
            }

            string program = Path.GetFileNameWithoutExtension(word.Replace('\\', '/').Split('/')[^1]);
            if (ShellLaunchers.Runners.Contains(program) || ShellLaunchers.Runners.Contains(word) || program.Equals("cmd", StringComparison.OrdinalIgnoreCase))
            {
                afterInterpreter = !program.Equals("cmd", StringComparison.OrdinalIgnoreCase);
                atStart = program.Equals("cmd", StringComparison.OrdinalIgnoreCase);   // cmd /c run: what follows is a command
                runner = word;
                continue;
            }

            if (word.StartsWith('-') || (word.StartsWith('/') && word.Length == 2))
            {
                continue;   // a program's flag (cmd /c): what follows keeps its place
            }

            if (ScriptExtensions.Contains(Path.GetExtension(word)))
            {
                yield return word;
            }
            else if (atStart && Path.GetExtension(word).Length == 0 && !word.StartsWith('-') && !word.StartsWith('/'))
            {
                foreach (string extension in CommandExtensions)
                {
                    yield return word + extension;
                }

                if (word.StartsWith("./", StringComparison.Ordinal) || word.StartsWith(".\\", StringComparison.Ordinal))
                {
                    yield return word;   // an extensionless script run by its path (a shebang's)
                }
            }

            atStart = breaks;
            if (breaks)
            {
                afterInterpreter = false;
            }
        }
    }

    /// <summary>
    /// The scripts <paramref name="command"/> runs (after an interpreter, or as <c>./x</c>, <c>.\x</c>) that are not there to read (review L4:
    /// a script the same line writes, <c>echo … &gt; a.sh &amp;&amp; bash a.sh</c>, was judged before it existed). Inside the root only.
    /// <para>
    /// Since 2026-12-09 (an isolated hand run: <c>Move-Item -LiteralPath (Convert-Path w2.txt) -Destination (Join-Path (Convert-Path .) w6.txt)</c>
    /// was refused as running <c>w6.txt</c>, the <c>.</c> of <c>Convert-Path .</c> read as dot-sourcing) it reads a statement's start: the
    /// line's start, after a break (<c>;</c>, <c>|</c>, <c>&amp;</c>), after <c>=</c>, at an opener (<c>(</c>, <c>{</c>, <c>$(</c>, <c>@(</c>)
    /// and after <c>cmd</c> and its flags. <see cref="ShellLaunchers.StatementRunners"/> (<c>.</c>, <c>source</c>, <c>call</c>) run the next
    /// word only there, and a <c>./x</c> word runs only there or after a runner (<c>Set-Content ./notes.txt hi</c> makes the file, it
    /// doesn't run it). <see cref="ScriptWords"/> is left as it is: it only picks files that exist to read, and reading one more is the safe side.
    /// </para>
    /// <para>
    /// Since 2026-12-10 (review #15, #39) a statement also starts on a new line, after a shell keyword (<c>then</c>, <c>do</c>, <c>else</c>…)
    /// and after a prefix program's words (<see cref="CommandPrefix.PrefixWords"/>: <c>nohup</c>, <c>env X=1</c>, <c>timeout 5</c>, <c>sudo</c>),
    /// and an interpreter's flags leave its script still to come (<c>bash -x a.sh</c>, <c>powershell -File .\a.ps1</c>).
    /// </para>
    /// <para>
    /// Since 2026-12-13 (review #7) each substitution's inner text is read as a statement of its own (<c>out=$(./db.sh)</c>), and (review #1) a
    /// PowerShell runner's options as pwsh reads them (<see cref="ShellLaunchers.IsOptionWord"/>: <c>/wd</c>, <c>–wd</c>).
    /// </para>
    /// </summary>
    /// <para>
    /// Since 2026-12-14 (review #8) the substitutions are the ones <paramref name="shell"/> would run, read with its quotes and escapes
    /// (<see cref="CommandPrefix.SubstitutionBodies"/>): <c>git commit -m 'run $(./setup.sh) first'</c> names a script it never runs, so it is not
    /// refused for a missing one. Only this refusal reads them so; the police's reading of scripts (<see cref="ScriptFiles"/>) still takes every
    /// span, reading more being the safe side there.
    /// </para>
    public static IReadOnlyList<string> MissingScripts(string command, string workdir, string root, ShellKind shell)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(workdir);
        ArgumentNullException.ThrowIfNull(root);
        var missing = new List<string>();
        foreach (string text in RunSubstitutions(command, shell, 0))
        {
            MissingScriptsOf(text, workdir, root, missing);
        }

        return missing.Distinct(StringComparer.Ordinal).ToList();
    }

    // The line, then the body of each substitution the shell runs, nested ones too, to the prefix reader's depth (review #8).
    private static IEnumerable<string> RunSubstitutions(string command, ShellKind shell, int depth)
    {
        yield return command;
        if (depth >= CommandPrefix.MaxDepth)
        {
            yield break;
        }

        foreach (string inner in CommandPrefix.SubstitutionBodies(command, shell))
        {
            foreach (string text in RunSubstitutions(inner, shell, depth + 1))
            {
                yield return text;
            }
        }
    }

    private static void MissingScriptsOf(string command, string workdir, string root, List<string> missing)
    {
        MatchCollection tokens = Token().Matches(command);
        var words = new List<string>(tokens.Count);
        foreach (Match token in tokens)
        {
            words.Add(Unwrapped(token.Value).Trim('"', '\'', '`', '(', ')', ';', ',', '&', '|', '{', '}'));
        }

        bool afterInterpreter = false;
        bool skipValue = false;
        bool atStart = true;
        bool runsRest = false;   // the statement's command runs what follows it, wherever it stands (sudo, xargs, exec, Start-Process, find -exec)
        string? runner = null;   // the interpreter whose options are read (review #26)
        string? statement = null;   // the statement's command word, as CommandPrefix.Program writes it
        int stepTo = -1;   // the end of a prefix program's own words (nohup, env X=1, timeout 5, sudo)
        int end = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            string raw = tokens[i].Value;
            string word = words[i];
            if (command.AsSpan(end, tokens[i].Index - end).ContainsAny('\n', '\r'))
            {
                atStart = true;   // a new line is a new statement (2026-12-10, review #39)
                afterInterpreter = skipValue = runsRest = false;
                statement = null;
                stepTo = -1;
            }

            end = tokens[i].Index + tokens[i].Length;
            bool breaks = raw is "&&" or "||" or ";" or "|" or "&" || raw.EndsWith(';') || raw.EndsWith('|') || raw.EndsWith('&');
            bool opensOnly = raw is "(" or "{" or "$(" or "@(" or "`";
            if (word.Length == 0 || opensOnly)
            {
                if (breaks || opensOnly)
                {
                    atStart = true;   // a bare break or opener: a statement starts next
                    afterInterpreter = skipValue = runsRest = false;
                    statement = null;
                    stepTo = -1;
                }

                continue;
            }

            if (i < stepTo || skipValue)
            {
                // A prefix program's own words, or an interpreter option's value: the command or script after them keeps its place.
                skipValue = false;
                if (breaks)
                {
                    atStart = true;
                    afterInterpreter = runsRest = false;
                    statement = null;
                    stepTo = -1;
                }

                continue;
            }

            // A backtick opens a command as $( does (2026-12-11, review #2: `./a.sh` ran unread).
            bool opener = raw.StartsWith('(') || raw.StartsWith('{') || raw.StartsWith('`')
                || raw.StartsWith("$(", StringComparison.Ordinal) || raw.StartsWith("@(", StringComparison.Ordinal);
            if (opener)
            {
                runsRest = false;
                statement = null;
            }

            bool starts = atStart || opener;
            bool flag = word.StartsWith('-') || (word.StartsWith('/') && word.Length == 2);
            // The runner's own options (review #1); pwsh's colon word is its script, not one (2026-12-14, review #3).
            bool option = afterInterpreter ? !ShellLaunchers.IsPowerShellColonScript(word, runner) && ShellLaunchers.IsOptionWord(word, runner) : flag;
            if (afterInterpreter && option)
            {
                // An interpreter's option (2026-12-10, review #15: bash -x ./a.sh ran unread): inline code or a module ends the search, a
                // value option's value is stepped over, any other flag leaves the script still to come, as ScriptWords reads them, each runner's
                // options by its own rules (2026-12-11, review #26).
                afterInterpreter = !breaks && !ShellLaunchers.IsInlineOption(word, runner);
                skipValue = afterInterpreter && ShellLaunchers.IsValueOption(word, runner);
                atStart = breaks;
                if (breaks)
                {
                    runsRest = false;
                    statement = null;
                }

                continue;
            }

            if (starts && !afterInterpreter && raw is "then" or "do" or "else" or "elif" or "if" or "while" or "until" or "!")
            {
                atStart = true;   // a shell keyword: the command after it starts a statement (review #39)
                continue;
            }

            if (starts && !afterInterpreter && !word.StartsWith('.') && Assignment().IsMatch(word) && !breaks)
            {
                atStart = true;   // X=1 ./a.sh: the command after a statement's assignments starts it (2026-12-11, review #2)
                continue;
            }

            if (starts && !afterInterpreter && CommandPrefix.PrefixWords(words, i) is > 0 and var prefix)
            {
                stepTo = i + prefix;   // nohup ./a.sh, sudo ./a.sh: the command after the prefix program starts the statement
                atStart = true;
                runsRest |= CommandPrefix.IsUnreadableRunner(word);   // sudo -u user ./a.sh, xargs -n 1 ./a.sh: what it runs stands anywhere (review #2)
                continue;
            }

            bool dotPath = word.StartsWith("./", StringComparison.Ordinal) || word.StartsWith(".\\", StringComparison.Ordinal);
            bool runs = (afterInterpreter && !option) || (dotPath && (starts || runsRest));
            string program = Path.GetFileNameWithoutExtension(word.Replace('\\', '/').Split('/')[^1]);
            if (starts && !afterInterpreter && !runs)
            {
                // The statement's command: one that runs what follows it, wherever it stands (review #2), or find whose -exec does.
                statement = CommandPrefix.Program(word);
                statement = statement[(statement.LastIndexOf('/') + 1)..];
                runsRest |= RunsRest.Contains(statement) || CommandPrefix.PowerShellRunners.Contains(statement);
            }
            else if (statement is "find" or "fd" && word is "-exec" or "-execdir" or "-ok" or "-okdir" or "-x" or "-X" or "--exec" or "--exec-batch")
            {
                runsRest = true;
            }

            bool cmd = !runs && program.Equals("cmd", StringComparison.OrdinalIgnoreCase);
            afterInterpreter = !runs && (ShellLaunchers.Runners.Contains(program) || ShellLaunchers.Runners.Contains(word))
                && (starts || !ShellLaunchers.StatementRunners.Contains(word));
            if (afterInterpreter)
            {
                runner = word;
            }

            atStart = breaks || cmd || (flag && starts) || raw.EndsWith('=');   // cmd /c call x.bat: what follows cmd and its flags is a command
            if (breaks)
            {
                runsRest = false;
                statement = null;
            }

            if (!runs || word.Contains('$') || word.Contains('%'))
            {
                continue;
            }

            try
            {
                string full = Path.GetFullPath(Path.Combine(workdir, word));
                if (WorkingDirectory.IsInside(Path.GetFullPath(root), full) && !File.Exists(full) && !Directory.Exists(full))
                {
                    missing.Add(Path.GetFileName(full));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // No path: nothing to say.
            }
        }
    }

    /// <summary>The script files <paramref name="command"/> names that exist inside <paramref name="root"/>, each once, with their sizes.</summary>
    private static IEnumerable<(string Full, long Length)> ScriptPaths(string command, string workdir, string root)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(workdir);
        ArgumentNullException.ThrowIfNull(root);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string word in ScriptWords(command))
        {

            (string Full, long Length)? file = null;
            try
            {
                string full = Path.GetFullPath(Path.Combine(workdir, word));
                string rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
                bool inside = full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                if (inside && seen.Add(full) && File.Exists(full))
                {
                    file = (full, new FileInfo(full).Length);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // A token that is no path: nothing to judge.
            }

            if (file is { } found)
            {
                yield return found;
            }
        }
    }

    /// <summary>
    /// The verdict on a <c>run_command</c> line: what in the line reaches SQLite, else what in one of its script files does
    /// (<c>File</c> naming it); null when neither does.
    /// </summary>
    public static (string Token, string? File)? Judge(string command, string workdir, string root, DatabaseGuard guard) =>
        Judge(command, new Lazy<IReadOnlyList<(string Name, string Text)>>(() => ScriptFiles(command, workdir, root)), guard);

    /// <summary>
    /// <see cref="Judge(string, string, string, DatabaseGuard)"/> over script files read at most once and only when the line itself
    /// passes (2026-10-12, the shell review: this police and <see cref="ServerDatabasePolice"/> each read them from disk, up to
    /// <see cref="MaxScriptBytes"/> a file, for one command; <see cref="ShellPoliceChecks"/> now hands both the same <paramref name="scripts"/>).
    /// </summary>
    public static (string Token, string? File)? Judge(string command, Lazy<IReadOnlyList<(string Name, string Text)>> scripts, DatabaseGuard guard)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(guard);
        // The line less its package-manager segments (2026-10-10), lookups and commit message (2026-10-24, Q5); its scripts are read whole, as before.
        if (Find(Judged(command), script: false, guard) is { } token)
        {
            return (token, null);
        }

        foreach (var (name, text) in scripts.Value)
        {
            if (Find(text, script: true, guard) is { } inScript)
            {
                return (inScript, name);
            }
        }

        return null;
    }

    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or ':';

    private static bool Contains(string text, string needle) =>
        needle.Length > 0 && text.Contains(needle, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="name"/> stands in <paramref name="text"/> as a file name: not inside a longer name.</summary>
    private static bool ContainsName(string text, string name)
    {
        int from = 0;
        while (name.Length > 0 && (from = text.IndexOf(name, from, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = from + name.Length;
            bool before = from == 0 || !IsFileChar(text[from - 1]);
            bool after = end == text.Length || !IsFileChar(text[end]);
            if (before && after)
            {
                return true;
            }

            from = end;
        }

        return false;
    }

    private static bool IsFileChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '-';

    /// <summary>
    /// <see cref="DatabaseGuard.Extensions"/> as a regex alternation (2026-10-24, the database review's A9: the police's own list lacked
    /// <c>.s3db</c>, <c>.sl3</c>, <c>.sl2</c> and <c>.sqlitedb</c>); a family's own since 2026-10-25 (<see cref="PatternsFor"/>).
    /// </summary>
    private static string Alternation(IEnumerable<string> extensions) => string.Join("|", extensions.Select(e => Regex.Escape(e[1..])));

    /// <summary>The siblings' suffixes of <paramref name="families"/> as an optional regex group: SQLite's journals, DuckDB's <c>.wal</c>.</summary>
    private static string SiblingGroup(DatabaseFamilies families) =>
        "(?:" + string.Join("|", (families.HasFlag(DatabaseFamilies.Sqlite) ? DatabaseGuard.Siblings : []).Concat(families.HasFlag(DatabaseFamilies.DuckDb) ? DatabaseGuard.DuckDbSiblings : []).Select(Regex.Escape)) + ")?";

    /// <summary>The line and script file-name patterns for each set of families, made once each (2026-10-25).</summary>
    private static (Regex Line, Regex Script) PatternsFor(DatabaseFamilies families) => families switch
    {
        DatabaseFamilies.Sqlite => s_sqlitePatterns,
        DatabaseFamilies.DuckDb => s_duckDbPatterns,
        _ => s_bothPatterns,
    };

    private static readonly (Regex Line, Regex Script) s_sqlitePatterns = Patterns(DatabaseFamilies.Sqlite);
    private static readonly (Regex Line, Regex Script) s_duckDbPatterns = Patterns(DatabaseFamilies.DuckDb);
    private static readonly (Regex Line, Regex Script) s_bothPatterns = Patterns(DatabaseFamilies.Sqlite | DatabaseFamilies.DuckDb);

    private static (Regex Line, Regex Script) Patterns(DatabaseFamilies families)
    {
        var guard = new DatabaseGuard([], families);
        string extensions = Alternation(guard.GuardedExtensions);
        string siblings = SiblingGroup(families);
        return (LineFileName(extensions, siblings), ScriptFileName(extensions, siblings));
    }

    /// <summary>
    /// The characters a file name may hold before its extension in a line: since 2026-10-24 the punctuation Windows allows (<c>a+b.db</c>,
    /// <c>x(1).db</c>, review Q1) and the wildcards a shell expands (<c>*.db</c>, <c>?</c>, G15).
    /// </summary>
    private const string LineNameChars = @"[\w.\-~+!@#$%,()\[\]{}*?]";

    /// <summary>What may not stand just before or after a line's file name: a name's own characters, not the brackets around a call (<c>open(x.db)</c>).</summary>
    private const string LineBoundary = @"[\w.\-~+!@#$%*?]";

    /// <summary>
    /// In a line: any token ending a database extension, a journal's suffix allowed — and after it the trailing dots and spaces Windows drops
    /// and an alternate data stream's <c>:name</c> (Q1: <c>app.db.</c> and <c>app.db::$DATA</c> open <c>app.db</c>).
    /// </summary>
    private static Regex LineFileName(string extensions, string siblings) => new(
        @"(?<!" + LineBoundary + @")(?<name>" + LineNameChars + @"+\.(?:" + extensions + @")" + siblings + @")\.*(?::[^\s""'`]*)?(?!" + LineBoundary + ")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>In a script: a database file name only where a file name stands — just inside a quote, or just after a slash.</summary>
    private static Regex ScriptFileName(string extensions, string siblings) => new(
        @"(?<=[""'`/\\])(?<name>[\w.\-~ +!@#$%,()\[\]{}*?]*?\.(?:" + extensions + @")" + siblings + @")[. ]*(?::[^""'`\s]*)?(?=[""'`]|$|\s)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>A script file a script names (Q2): a word ending one of the script extensions, quoted or standing alone.</summary>
    [GeneratedRegex(@"(?<![\w.\-/\\])(?<name>[\w.\-/\\]+\.(?:py|pyw|ps1|psm1|js|mjs|cjs|ts|sql|bat|cmd|sh|rb|pl|php|lua|vbs|wsf|bash|zsh|r))(?![\w.\-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedScript();

    /// <summary>
    /// A <c>git commit</c>'s message (Q5): a quoted <c>-m</c>/<c>--message</c> value, which the police leaves out — only one that can run nothing
    /// (2026-10-24, the review of these fixes: a double-quoted <c>"$(mysql …)"</c> is a command substitution, and cmd reads <c>&amp;</c> inside
    /// single quotes): no <c>$</c>, backtick, <c>%</c>, <c>^</c>, <c>&amp;</c>, <c>|</c>, <c>;</c>, <c>&lt;</c> or <c>&gt;</c> in it.
    /// </summary>
    [GeneratedRegex(@"(?<=\bgit\s+commit\b[^\r\n;&|]*?\s(?:-m|--message)(?:\s+|=))(?:""[^""$`%^&|;<>\r\n]*""|'[^'$`%^&|;<>\r\n]*')(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommitMessage();

    /// <summary>
    /// The commands that run a word after them wherever it stands (2026-12-11, review #2): the shell's own (<c>exec ./a.sh</c>, <c>eval</c>,
    /// <c>command</c>, <c>builtin</c>) and cmd's <c>start</c>; PowerShell's are <see cref="CommandPrefix.PowerShellRunners"/>.
    /// </summary>
    private static readonly IReadOnlySet<string> RunsRest = new HashSet<string>(StringComparer.Ordinal) { "exec", "eval", "command", "builtin", "start" };

    /// <summary>A statement's leading assignment (<c>X=1 ./a.sh</c>), stepped over to its command (2026-12-11, review #2).</summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*=", RegexOptions.CultureInvariant)]
    private static partial Regex Assignment();

    /// <summary>A line's tokens: quoted runs whole, else runs without blanks.</summary>
    [GeneratedRegex(@"""[^""]*""|'[^']*'|\S+", RegexOptions.CultureInvariant)]
    private static partial Regex Token();
}
