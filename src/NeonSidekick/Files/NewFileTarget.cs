namespace NeonSidekick.Files;

/// <summary>
/// Where a command's export goes (2026-12-29, lifted out of <c>/usage sysprompt</c> for <c>/bench export</c>): a made-up name in the working folder, or
/// what <c>to=</c> names, a file or a folder. Planned first and written after, since the Bench tab's question names the file before the yes. Every path
/// goes through the sandbox's <see cref="WorkingDirectory.Resolve(string, bool, out string)"/> for a write, so its guards hold, and nothing is written
/// over a file.
/// </summary>
internal sealed class NewFileTarget
{
    private readonly WorkingDirectory _files;
    private readonly Func<int, string> _target;
    private readonly int _tries;   // 1 for a file the user named
    private int _n;

    private NewFileTarget(WorkingDirectory files, Func<int, string> target, int tries, int n, string full)
    {
        _files = files;
        _target = target;
        _tries = tries;
        _n = n;
        Full = full;
    }

    /// <summary>The file's full path: what the plan found free, then what was written.</summary>
    public string Full { get; private set; }

    /// <summary>
    /// The target for <paramref name="to"/> (null or blank: the working folder), or why there is none.
    /// </summary>
    /// <param name="extension">The file's extension, added to a <paramref name="to"/> without one; another document's is refused.</param>
    /// <param name="name">The made-up name for try <c>n</c>, from 1.</param>
    /// <param name="tries">The most made-up names tried: a taken one moves on to the next.</param>
    public static (NewFileTarget? Target, string? Error) Plan(WorkingDirectory files, string? to, string extension, Func<int, string> name, int tries)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(name);
        if ((OutputNames.MentionRefusal(files, to, extension) ?? OutputNames.Refusal(to, extension, files.IsExistingDirectory)) is { } refusal)
        {
            return (null, refusal);
        }

        bool intoFolder = OutputNames.IntoFolder(to, files.IsExistingDirectory);
        string folder = intoFolder ? (to ?? "").Trim().TrimEnd('/', '\\') : "";
        if (intoFolder && to is not null && folder.Length == 0 && to.Trim().Length > 0)
        {
            // Only separators (2026-11-24, review #55): to=/ named the root, and trimmed to "here". The root itself is judged for a write, "/" and
            // never the text as typed (on a Mac a backslash is a name's character).
            var rooted = files.Resolve("/", forWrite: true, out string root);
            if (rooted != FileOutcome.Ok)
            {
                return (null, FileText.Error(rooted, to.Trim(), "write"));
            }

            folder = root;
        }

        string Target(int n) => !intoFolder ? OutputNames.WithExtension(to!.Trim(), extension)
            : folder.Length == 0 || folder == "." ? name(n)
            : Path.EndsInDirectorySeparator(folder) ? folder + name(n)
            : folder + "/" + name(n);
        if (!intoFolder)
        {
            tries = 1;
        }

        for (int n = 1; ; n++)
        {
            var outcome = files.Resolve(Target(n), forWrite: true, out string full);
            if (outcome != FileOutcome.Ok)
            {
                return (null, FileText.Error(outcome, files.Named(outcome, Target(n)), "write"));
            }

            if (n >= tries || !Path.Exists(full))
            {
                return (new NewFileTarget(files, Target, tries, n, full), null);
            }
        }
    }

    /// <summary>
    /// <paramref name="bytes"/> written there: the path as shown, or the error. A made-up name taken since the plan moves on to the next; a temp sibling is
    /// moved in, never over anything (2026-11-24, review #49), so no partial file is left and a name taken by a file or a folder is only that.
    /// </summary>
    /// <param name="exists">The error for a name already taken, told the path.</param>
    /// <param name="failed">The error for a write that failed, told the path and the reason.</param>
    public (string? Shown, string? Error) Write(byte[] bytes, Func<string, string> exists, Func<string, string, string> failed)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(failed);
        while (true)
        {
            string shown = _files.Relative(Full);
            try
            {
                if (WorkingDirectory.WriteNew(Full, bytes))
                {
                    return (shown, null);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, failed(shown, ex.Message));
            }

            if (_n >= _tries)
            {
                return (null, exists(shown));
            }

            string target = _target(++_n);
            var outcome = _files.Resolve(target, forWrite: true, out string full);
            if (outcome != FileOutcome.Ok)
            {
                return (null, FileText.Error(outcome, _files.Named(outcome, target), "write"));
            }

            Full = full;
        }
    }
}
