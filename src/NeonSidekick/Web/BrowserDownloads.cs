using System.Diagnostics.CodeAnalysis;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Viewer;

namespace NeonSidekick.Web;

/// <summary>How a download a page started ended, or that it still runs.</summary>
public enum PageDownloadState
{
    Running,
    Saved,

    /// <summary>Never let through: the network mode, plan mode, <c>File tools</c> off, a run that saves nothing.</summary>
    Refused,

    /// <summary>Canceled by the user on <c>/downloads</c> or in the window.</summary>
    Canceled,

    /// <summary>Cut off: over the size limit, stalled, the browser gone, the server's fault.</summary>
    Failed,
}

/// <summary>One download a page started (2026-12-31, the browser downloads plan): its name as saved or suggested, its address, how it ended and why.</summary>
/// <param name="Path">Where it was saved, a full path; empty unless <see cref="PageDownloadState.Saved"/>.</param>
/// <param name="Why">Why it wasn't, a clause for the answer.</param>
public sealed record PageDownload(string Name, string Url, PageDownloadState State, long Bytes = 0, string Path = "", string Why = "");

/// <summary>
/// What a page read may save (2026-12-31): the folder it goes to, or with <see cref="Downloads"/> null why it may save nothing
/// (<see cref="Refusal"/>); the largest file (<c>Web › Download max (MB)</c>). <c>web_fetch</c> alone gives one, judged at each call.
/// </summary>
public sealed record PageSaves(BrowserDownloads? Downloads, long MaxBytes, string Refusal = "")
{
    public static PageSaves Refused(string why) => new(null, 0, why);

    /// <summary>
    /// The rule the screen's <c>web_fetch</c> and a page the model drives share: nothing with <c>File tools</c> off, as <c>download_file</c> isn't
    /// offered then, and nothing in plan mode, <c>/plan gaps</c> or <c>/code audit</c>, whose tools change nothing.
    /// </summary>
    public static PageSaves For(BrowserDownloads downloads, bool fileTools, bool planMode, AppSettingsData effective) =>
        !fileTools ? Refused(WebText.SavesNeedFileTools)
        : planMode ? Refused(WebText.SavesNotWhilePlanning)
        : new PageSaves(downloads, DownloadFileTool.MaxBytesOf(effective));
}

/// <summary><see cref="PageSaves"/> as one headless read runs it: the stall limit and the judge of a download's address added (<see cref="WebFetcher"/>).</summary>
/// <param name="Refuse">Why a download's address may not be reached, null when it may: the rule of the page's own (<see cref="WebFetcher.PreflightAsync"/>).</param>
public sealed record PageSave(BrowserDownloads Downloads, long MaxBytes, TimeSpan Stall, Func<string, CancellationToken, Task<string?>> Refuse);

/// <summary>
/// Where a browser session's files go (2026-12-31, the user's ask: every browser session in the app keeps its downloads in the profile, with no
/// setting): <c>&lt;profile&gt;/downloads</c> (<see cref="AppSettings.ProfileDownloadsDirectory"/>), the Browser window's and the headless
/// browser's alike. One per app over the profile in force, so a switch or a rename is followed at the next session. It names a file
/// safely and freely, marks it as from the internet, and knows what is still running, so a purge leaves that alone.
/// </summary>
public sealed class BrowserDownloads
{
    internal const string Category = "Web";

    /// <summary>The headless browser's half-made files, beside the folder and out of every list, count and purge of it, on its disk so a finished one is moved by a rename.</summary>
    public const string StagingFolderName = ".downloads";

    private const string LockFileName = "run.lock";

    private readonly Func<string> _folder;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _running = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private int _staged;

    public BrowserDownloads(Func<string> folder, TimeProvider time)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>The folder now, a full path; not made here.</summary>
    public string Folder => _folder();

    /// <summary>The folder made and named, or null with why: a window or a run without one cancels its downloads, never the user's own Downloads.</summary>
    public string? TryMakeFolder(out string error)
    {
        string folder = Folder;
        try
        {
            Directory.CreateDirectory(folder);
            error = "";
            return folder;
        }
        catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
        {
            DiagnosticLog.Warn(Category, $"The downloads folder {folder} could not be made: {ex.Message}");
            error = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// A download's file name (as <c>download_file</c> names one): the one suggested, made safe — no path, no character a file name can't hold,
    /// no hidden one, no name Windows keeps for a device — else the address's last part, else <c>download</c>. Pure.
    /// </summary>
    public static string NameFor(string? suggested, string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string name = FileNames.ServerName(DownloadFileTool.Sanitise(suggested ?? ""));
        if (name.Length == 0 && Uri.TryCreate(url, UriKind.Absolute, out var from) && WebFetcher.IsHttp(from))
        {
            name = DownloadFileTool.FileNameFor(null, "", from, _ => false) ?? "";
        }

        return name.Length == 0 ? "download" : !ArchivePaths.IsSafePath(name) ? "_" + name : name;
    }

    /// <summary>Where a download named <paramref name="name"/> goes in the folder: never over a file, nor one still coming (<see cref="MacBrowserRules.DownloadPath"/>).</summary>
    public string FreePath(string name) =>
        MacBrowserRules.DownloadPath(Folder, name, path => File.Exists(path) || Directory.Exists(path) || IsRunning(path));

    /// <summary>
    /// <paramref name="staged"/>, whole, given its name in the folder and the internet's mark (<see cref="MarkOfTheWeb"/>); null with why it couldn't be.
    /// The mark goes on first, so the file is never there without it. A name taken meanwhile takes the next.
    /// </summary>
    public string? Take(string staged, string suggested, string url, out string error)
    {
        ArgumentNullException.ThrowIfNull(staged);
        if (TryMakeFolder(out error) is null)
        {
            return null;
        }

        string name = NameFor(suggested, url);
        MarkOfTheWeb.Carry(MarkOfTheWeb.ForDownload(url, _time.GetUtcNow()), [staged]);
        for (int attempt = 0; ; attempt++)
        {
            string target = FreePath(name);
            try
            {
                File.Move(staged, target, overwrite: false);
                return target;
            }
            catch (IOException) when (attempt < 5 && File.Exists(target))
            {
                // Taken since it was looked at: the next free name.
            }
            catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
            {
                error = ex.Message;
                return null;
            }
        }
    }

    // ── What is running ─────────────────────────────────────────────────────

    /// <summary>The window's download into <paramref name="path"/> runs until the handle is disposed: a purge skips it.</summary>
    public IDisposable Running(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_gate)
        {
            _running[path] = _running.GetValueOrDefault(path) + 1;
        }

        return new Undo(() =>
        {
            lock (_gate)
            {
                if (_running.GetValueOrDefault(path) is > 1 and var more)
                {
                    _running[path] = more - 1;
                }
                else
                {
                    _running.Remove(path);
                }
            }
        });
    }

    /// <summary>A headless read's download runs, in the staging folder, until the handle is disposed.</summary>
    internal IDisposable RunningStaged()
    {
        Interlocked.Increment(ref _staged);
        return new Undo(() => Interlocked.Decrement(ref _staged));
    }

    /// <summary>The headless downloads under way: none has a file in the folder yet.</summary>
    public int StagedRunning => Volatile.Read(ref _staged);

    /// <summary>The downloads still coming to <see cref="Folder"/>, the window's and the headless browser's: a purge leaves them and says how many.</summary>
    public int RunningCount
    {
        get
        {
            string folder = Path.TrimEndingDirectorySeparator(Folder) + Path.DirectorySeparatorChar;
            lock (_gate)
            {
                return _running.Keys.Count(p => p.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) + StagedRunning;
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="path"/> is a file a download still writes, its part file (<c>name.crdownload</c>) too. Chromium holds one it finds
    /// suspicious under a number of its own (<c>Unconfirmed 123.crdownload</c>), so any of those counts while anything runs.
    /// </summary>
    public bool IsRunning(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_gate)
        {
            return _running.ContainsKey(path)
                || (_running.Count > 0 && path.EndsWith(PartExtension, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path).StartsWith("Unconfirmed ", StringComparison.OrdinalIgnoreCase))
                || (path.EndsWith(PartExtension, StringComparison.OrdinalIgnoreCase) && _running.ContainsKey(path[..^PartExtension.Length]));
        }
    }

    /// <summary>What Chromium adds to a file still coming.</summary>
    public const string PartExtension = ".crdownload";

    private sealed class Undo(Action undo) : IDisposable
    {
        private Action? _undo = undo;

        public void Dispose() => Interlocked.Exchange(ref _undo, null)?.Invoke();
    }

    // ── The headless browser's staging folder ───────────────────────────────

    /// <summary>
    /// A folder of one run's own under <see cref="StagingFolderName"/>, held by a lock file for its life; null with why it couldn't be made. What a
    /// crash left there (a folder whose lock nobody holds) goes first, so another copy of the app's run is never touched.
    /// </summary>
    internal Stage? OpenStage(out string error)
    {
        string root = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Folder)) ?? Folder, StagingFolderName);
        try
        {
            if (Directory.Exists(root))
            {
                foreach (string left in Directory.GetDirectories(root))
                {
                    Sweep(left);
                }
            }

            string mine = Path.Combine(root, Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(mine);
            error = "";
            return new Stage(root, mine, new FileStream(Path.Combine(mine, LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
        }
        catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
        {
            DiagnosticLog.Warn(Category, $"The browser's staging folder {root} could not be made: {ex.Message}");
            error = ex.Message;
            return null;
        }
    }

    private static void Sweep(string left)
    {
        try
        {
            string held = Path.Combine(left, LockFileName);
            if (File.Exists(held))
            {
                using var mine = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // held: another run's, left alone
            }

            Directory.Delete(left, recursive: true);
            DiagnosticLog.Info(Category, $"Removed a browser run's leftover folder: {left}");
        }
        catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
        {
            DiagnosticLog.Debug(Category, $"{left} left alone: {ex.Message}");
        }
    }

    /// <summary>One run's staging folder; disposed, it goes with whatever is left in it.</summary>
    internal sealed class Stage(string root, string folder, FileStream held) : IDisposable
    {
        public string Folder { get; } = folder;

        [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Best effort: the next run sweeps what is left.")]
        public void Dispose()
        {
            held.Dispose();
            try
            {
                Directory.Delete(Folder, recursive: true);
                Directory.Delete(root);   // empty now, or another run's is in it and it stays
            }
            catch (Exception ex)
            {
                DiagnosticLog.Debug(Category, $"{Folder}: {ex.Message}");
            }
        }
    }
}
