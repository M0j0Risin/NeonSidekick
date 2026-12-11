using System.Text.Json;
using System.Text.Json.Serialization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Sessions;

namespace NeonSidekick.App;

/// <summary>
/// What a private conversation's record holds (2026-12-09, the twinkling-stream plan's Item #5): the running copy that wrote it, the stretch, <c>Private
/// pictures</c> as fixed at entry, and the five lists. Paths only, never anything of the conversation itself.
/// </summary>
public sealed class PrivateRecordFile
{
    /// <summary>The writer's process id (<see cref="LockOwner.ProcessId"/>).</summary>
    public int Pid { get; set; }

    /// <summary>When the writer started (<see cref="LockOwner.Started"/>).</summary>
    public DateTimeOffset Started { get; set; }

    /// <summary>The writer's host (<see cref="LockOwner.Host"/>).</summary>
    public string? Host { get; set; }

    /// <summary>The writer's machine id (<see cref="LockOwner.Machine"/>).</summary>
    public string? Machine { get; set; }

    /// <summary>The private stretch's id; <c>""</c> for a record that holds only owed files.</summary>
    public string Stretch { get; set; } = "";

    /// <summary><c>Private pictures</c> as fixed at entry (<see cref="PrivatePictures.Name"/>).</summary>
    public string Pictures { get; set; } = PrivatePictures.Name(PrivatePicturesMode.Keep);

    /// <summary>The pictures and PDFs the app wrote for the conversation.</summary>
    public List<string> PictureFiles { get; set; } = [];

    /// <summary>The temp copies.</summary>
    public List<string> TempCopies { get; set; } = [];

    /// <summary>The shell spill logs.</summary>
    public List<string> SpillLogs { get; set; } = [];

    /// <summary>The files an end owes a delete.</summary>
    public List<string> Owed { get; set; } = [];

    /// <summary>The file checkpoints made while private.</summary>
    public List<string> Checkpoints { get; set; } = [];

    /// <summary>The writer as a lock names it.</summary>
    [JsonIgnore]
    public LockOwner Owner => new(Pid, Started, Host, Machine);
}

/// <summary>The source-generated context for <see cref="PrivateRecordFile"/> (reflection serialization is off).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PrivateRecordFile))]
public sealed partial class PrivateJsonContext : JsonSerializerContext;

/// <summary>
/// A private conversation's crash record (2026-12-09, the twinkling-stream plan's Item #5, the user's call: a record, not a run folder; the
/// private-conversations branch deferred it on 2026-11-25). One JSON file per running copy, <c>&lt;profile&gt;/private/&lt;pid&gt;-&lt;start ticks&gt;.json</c>,
/// written while private (whole, from the conversation's snapshot) and settled at the end: removed, or left with only the owed files. A crash, a kill
/// or a power loss leaves it, and the next start's <see cref="PrivateRecordSweep"/> finishes it as an end would. Writes are atomic (a temp file
/// moved over it, as the app's other own stores are) and debounced to one a second (a burst of camera frames), flushed by <see cref="Changed"/>'s
/// <c>now</c>. Never logged beyond its failures (no paths).
/// </summary>
public sealed class PrivateRecord : IDisposable
{
    /// <summary>The profile's folder of records.</summary>
    public const string FolderName = "private";

    /// <summary>The least time between two writes.</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromSeconds(1);

    private readonly Lock _write = new();
    private readonly TimeProvider _time;
    private Func<PrivateRecordFile?>? _snapshot;
    private ITimer? _timer;
    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private bool _pending;
    private bool _disposed;

    /// <summary>A record in <paramref name="profileDirectory"/>'s <see cref="FolderName"/>, for this process.</summary>
    public PrivateRecord(string profileDirectory, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(profileDirectory);
        ArgumentNullException.ThrowIfNull(time);
        Folder = Path.Combine(profileDirectory, FolderName);
        _time = time;
        FilePath = Path.Combine(Folder, FileNameOf(OwnerLock.Me));
    }

    /// <summary>The profile's folder of records.</summary>
    public string Folder { get; }

    /// <summary>This process's record.</summary>
    public string FilePath { get; }

    /// <summary>A running copy's record's file name: its pid and its start, in ticks.</summary>
    public static string FileNameOf(LockOwner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{owner.ProcessId}-{owner.Started.UtcTicks}.json");
    }

    /// <summary>Where the record's content comes from: null removes the file (nothing private, nothing owed).</summary>
    internal void Attach(Func<PrivateRecordFile?> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_write)
        {
            _snapshot = snapshot;
        }
    }

    /// <summary>
    /// The conversation changed: written now when <paramref name="now"/> or a second has passed since the last write, else once the second is up.
    /// Never called under the conversation's own lock (the snapshot takes it).
    /// </summary>
    public void Changed(bool now = false)
    {
        lock (_write)
        {
            if (_disposed)
            {
                return;
            }

            var at = _time.GetUtcNow();
            if (now || at - _last >= Debounce)
            {
                WriteNow(at);
                return;
            }

            if (!_pending)
            {
                _pending = true;
                var due = Debounce - (at - _last);
                _timer ??= _time.CreateTimer(static state => ((PrivateRecord)state!).Flush(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _timer.Change(due, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>A write the debounce held back, done now.</summary>
    public void Flush()
    {
        lock (_write)
        {
            if (_pending && !_disposed)
            {
                WriteNow(_time.GetUtcNow());
            }
        }
    }

    private void WriteNow(DateTimeOffset at)
    {
        _pending = false;
        _last = at;
        PrivateRecordFile? data;
        try
        {
            data = _snapshot?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name));
            return;
        }

        try
        {
            if (data is null)
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }

                return;
            }

            Write(FilePath, data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name));
        }
    }

    /// <summary><paramref name="data"/> written to <paramref name="path"/> whole: a temp file beside it, moved over it.</summary>
    internal static void Write(string path, PrivateRecordFile data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(data, PrivateJsonContext.Default.PrivateRecordFile));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>A record read back; null when it doesn't parse.</summary>
    internal static PrivateRecordFile? Read(string path)
    {
        PrivateRecordFile? record;
        try
        {
            record = JsonSerializer.Deserialize(File.ReadAllText(path), PrivateJsonContext.Default.PrivateRecordFile);
        }
        catch (JsonException)
        {
            return null;
        }

        if (record is null)
        {
            return null;
        }

        // A list written as null, or holding nulls or blanks, read as what it holds (2026-12-11, review #20: the sweep's .Where threw on it, and
        // every later record went unswept).
        static List<string> Clean(List<string>? list) => list?.Where(item => !string.IsNullOrEmpty(item)).ToList() ?? [];
        record.PictureFiles = Clean(record.PictureFiles);
        record.TempCopies = Clean(record.TempCopies);
        record.SpillLogs = Clean(record.SpillLogs);
        record.Owed = Clean(record.Owed);
        record.Checkpoints = Clean(record.Checkpoints);
        record.Stretch ??= "";
        record.Pictures ??= PrivatePictures.Name(PrivatePicturesMode.Keep);
        return record;
    }

    public void Dispose()
    {
        lock (_write)
        {
            if (_disposed)
            {
                return;
            }

            if (_pending)
            {
                WriteNow(_time.GetUtcNow());
            }

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }
    }
}

/// <summary>
/// The next start's sweep (2026-12-09, Item #5): every record in a profile's <see cref="PrivateRecord.FolderName"/> whose writer is gone, finished as
/// the private end would have: its checkpoints removed first, then its files through <see cref="PrivateConversation.DeleteFiles"/> (spill logs, temp
/// copies and owed files always, pictures by the recorded <c>Private pictures</c>: <c>delete</c> deletes, <c>keep</c> keeps, <c>ask</c> asks once), and
/// the record removed or rewritten with only what is still owed. A live writer's record (another copy on this profile), another machine's (a synced
/// profile), one whose writer can't be checked and this process's own are left alone, as a held lock is.
/// </summary>
public static class PrivateRecordSweep
{
    /// <summary>
    /// Sweeps <paramref name="profileDirectory"/>'s records. <paramref name="ask"/> puts the pictures question (true deletes, false keeps, null when
    /// nobody could be asked: the pictures and the record wait for a start that can ask); null never asks (headless). Returns the lines to show.
    /// </summary>
    public static async Task<IReadOnlyList<string>> RunAsync(
        string profileDirectory,
        Func<int, int, Task<bool?>>? ask,
        ICheckpointStore? checkpoints,
        Func<string, Favorites.FavoriteGuard>? favorites,
        Func<string, bool>? isOpen)
    {
        ArgumentNullException.ThrowIfNull(profileDirectory);
        var lines = new List<string>();
        string folder = Path.Combine(profileDirectory, PrivateRecord.FolderName);
        string[] paths;
        try
        {
            paths = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name));
            return lines;
        }

        foreach (string path in paths.Order(StringComparer.Ordinal))
        {
            try
            {
                if (await SweepOneAsync(path, profileDirectory, ask, checkpoints, favorites, isOpen).ConfigureAwait(false) is { } line)
                {
                    lines.Add(line);
                }
            }
            catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
            {
                // One record that fails is that record's, never the rest's (2026-12-11, review #20).
                DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name));
            }
        }

        return lines;
    }

    /// <summary>Whether a record's writer may be swept: not this process, not another machine's, not live, and checkable.</summary>
    internal static bool Gone(LockOwner owner) =>
        owner != OwnerLock.Me && !owner.Foreign && !OwnerLock.LiveOwner(owner) && !OwnerLock.CannotCheck(owner);

    private static async Task<string?> SweepOneAsync(
        string path,
        string profileDirectory,
        Func<int, int, Task<bool?>>? ask,
        ICheckpointStore? checkpoints,
        Func<string, Favorites.FavoriteGuard>? favorites,
        Func<string, bool>? isOpen)
    {
        if (PrivateRecord.Read(path) is not { } record)
        {
            DiagnosticLog.Debug(PrivateText.Category, PrivateText.RecordUnreadableLogLine(Path.GetFileName(path)));
            return null;
        }

        if (!Gone(record.Owner))
        {
            return null;
        }

        // The checkpoints first, whatever Private pictures says, as an end's are; with no store, or one that couldn't remove them all
        // (2026-12-10, review #20), the ids stay on the record.
        var ids = record.Checkpoints.Where(id => id.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count > 0 && checkpoints is { } store && await store.RemoveNow(profileDirectory, ids).ConfigureAwait(false))
        {
            ids = [];
        }

        // The end's own code on the record's lists.
        var conversation = new PrivateConversation { FavoriteGuard = favorites };
        foreach (string picture in record.PictureFiles.Where(p => p.Length > 0))
        {
            conversation.TrackPicture(picture);
        }

        foreach (string temp in record.TempCopies.Where(p => p.Length > 0))
        {
            conversation.TrackTemp(temp);
        }

        foreach (string spill in record.SpillLogs.Where(p => p.Length > 0))
        {
            conversation.TrackSpill(spill);
        }

        foreach (string owed in record.Owed.Where(p => p.Length > 0))
        {
            conversation.Owe(owed);
        }

        var mode = PrivatePictures.TryParse(record.Pictures, out var parsed) ? parsed : PrivatePicturesMode.Keep;
        var (pictures, pdfs) = conversation.CountFiles();
        bool delete = mode == PrivatePicturesMode.Delete;
        string? line = null;
        if (mode == PrivatePicturesMode.Ask && pictures + pdfs > 0)
        {
            bool? answer = ask is null ? null : await ask(pictures, pdfs).ConfigureAwait(false);
            if (answer is null)
            {
                // Nobody to ask: the pictures and the record wait for a start that can (the checkpoints already went). The temp copies, spill logs
                // and owed files go now all the same, as the doc says they always do (2026-12-10, review #25); what fails stays owed.
                var left = conversation.DeleteFiles(deletePictures: false, isOpen);
                DiagnosticLog.Info(PrivateText.Category, PrivateText.SweepLeftLogLine(pictures, pdfs));
                record.TempCopies = [];
                record.SpillLogs = [];
                record.Owed = [.. left.Failed.Distinct(StringComparer.OrdinalIgnoreCase)];
                record.Checkpoints = ids;
                PrivateRecord.Write(path, record);
                return null;
            }

            delete = answer.Value;
            if (!delete)
            {
                line = PrivateText.SweptKeptLine(pictures, pdfs);
            }
        }

        var result = conversation.DeleteFiles(delete, isOpen);
        var owedNow = new List<string>(result.Failed);
        if (delete)
        {
            // The delete was decided: a picture held open now is owed, deleted at the next start without asking again.
            owedNow.AddRange(result.Open);
            if (result.Pictures + result.Pdfs > 0)
            {
                line = PrivateText.SweptDeletedLine(result.Pictures, result.Pdfs);
            }
        }

        if (owedNow.Count == 0 && ids.Count == 0)
        {
            File.Delete(path);
        }
        else
        {
            PrivateRecord.Write(path, new PrivateRecordFile
            {
                Pid = record.Pid,
                Started = record.Started,
                Host = record.Host,
                Machine = record.Machine,
                Owed = [.. owedNow.Distinct(StringComparer.OrdinalIgnoreCase)],
                Checkpoints = ids,
            });
        }

        return line;
    }
}
