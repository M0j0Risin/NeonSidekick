using System.Security.Cryptography;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>Why the conversation is private (2026-11-25).</summary>
public enum PrivateReason
{
    /// <summary>Not private.</summary>
    None,

    /// <summary><c>/private</c> or <c>/private on</c> (and a fresh stretch after <c>/clear</c> in one, 2026-11-30).</summary>
    Command,

    /// <summary><c>--private</c>: every conversation of the run, <c>/private off</c> refused.</summary>
    Flag,

    /// <summary><c>NEONSIDEKICK_PRIVATE</c>: as the flag.</summary>
    Variable,

    /// <summary><c>Private at start</c> alone: <c>/private off</c> starts a normal conversation.</summary>
    Setting,
}

/// <summary>What a private conversation's end did with its files (2026-11-25): counted for the line afterwards.</summary>
/// <param name="Pictures">Pictures deleted (or kept).</param>
/// <param name="Pdfs">The page's PDFs deleted (or kept).</param>
/// <param name="Open">Files held open, left where they are.</param>
/// <param name="Failed">Files a delete failed on, other than an open one.</param>
/// <param name="Favorites">Favorites kept (2026-11-29, G6).</param>
/// <param name="Unsure">Pictures kept because the favorites couldn't be read for certain (2026-11-29, review #32): said apart from the favorites.</param>
public sealed record PrivateFilesResult(int Pictures, int Pdfs, IReadOnlyList<string> Open, IReadOnlyList<string> Failed, int Favorites = 0, int Unsure = 0);

/// <summary>
/// A private conversation (2026-11-25, the private-conversations plan; the screen and headless alike): whether the conversation is private and why, the
/// stretch's random id (what a page, a queued line or a late job compares against, so one that has ended is never mistaken for the next), the two
/// values fixed at entry (<c>Private pictures</c>, <c>Private log text</c>), and the conversation's lists — the input lines it stored before a switch
/// (deleted by the switch), the pictures and PDFs the app itself wrote, the shell spill logs and temp copies — with the end's file deletes as one method.
/// The lists are kept for every conversation, private or not, and reset with it, so a switch mid-conversation knows what came before; the files an
/// end couldn't delete are owed apart (<see cref="Owe"/>), kept past a reset and tried again at the next end and the exit.
/// Thread-safe: a Kestrel thread, a tool's and the screen's read it.
/// </summary>
public sealed class PrivateConversation
{
    private readonly Lock _gate = new();
    private readonly List<CommandRow> _storedLines = new();
    private readonly List<string> _pictures = new();
    private readonly List<string> _spillLogs = new();
    private readonly List<string> _tempCopies = new();
    private readonly List<string> _owed = new();
    private readonly List<string> _checkpoints = new();

    /// <summary>
    /// The checkpoints an end took for removal, kept on the record until the store says they went (2026-12-10, review #20: the record dropped them
    /// once the end began, while the removal waited behind the commits, so a crash in between left them for good). Kept past a reset, as
    /// <see cref="_owed"/> is.
    /// </summary>
    private readonly List<string> _owedCheckpoints = new();
    private PrivateRecord? _record;
    private volatile bool _recording;

    /// <summary>
    /// The crash record (2026-12-09, the twinkling-stream plan's Item #5): written whole at <see cref="Enter"/> and on every list change while private,
    /// and settled at the end (<see cref="DeleteFiles"/>, <see cref="DeleteOwed"/>, <see cref="Leave"/>): removed, or left with only the owed files so
    /// the next start retries them. Set per profile; the one it replaces is flushed and let go. Null, none is kept (the sweep's own conversations).
    /// </summary>
    public PrivateRecord? Record
    {
        get => _record;
        set
        {
            var old = Interlocked.Exchange(ref _record, value);
            if (ReferenceEquals(old, value))
            {
                return;
            }

            old?.Dispose();
            value?.Attach(Snapshot);
            value?.Changed(now: true);
        }
    }

    /// <summary>The record's content now: the whole lists while private, else only the owed files, else null (no record).</summary>
    private PrivateRecordFile? Snapshot()
    {
        var state = _state;
        var me = NeonSidekick.Files.OwnerLock.Me;
        lock (_gate)
        {
            bool live = _recording && state.Id.Length > 0;
            if (!live && _owed.Count == 0 && _checkpoints.Count == 0 && _owedCheckpoints.Count == 0)
            {
                return null;
            }

            return new PrivateRecordFile
            {
                Pid = me.ProcessId,
                Started = me.Started,
                Host = me.Host,
                Machine = me.Machine,
                Stretch = live ? state.Id : "",
                Pictures = PrivatePictures.Name(live ? state.Pictures : PrivatePicturesMode.Keep),
                PictureFiles = live ? [.. _pictures] : [],
                TempCopies = live ? [.. _tempCopies] : [],
                SpillLogs = live ? [.. _spillLogs] : [],
                Owed = [.. _owed],
                Checkpoints = [.. _checkpoints, .. _owedCheckpoints.Where(id => !_checkpoints.Contains(id, StringComparer.Ordinal))],   // whatever the end says (review #20)
            };
        }
    }

    /// <summary>The record told of a change: while private, or for an owed file at any time.</summary>
    private void Recorded(bool owed = false)
    {
        if (_recording)
        {
            _record?.Changed();
        }
        else if (owed)
        {
            _record?.Changed(now: true);   // rare outside private (a late picture after an end): written at once
        }
    }

    /// <summary>
    /// One stretch's state, swapped whole by <see cref="Enter"/> and <see cref="Leave"/> (2026-11-26, the review's #86): a Kestrel read, or
    /// <see cref="ReleaseLog"/> on a reflection's continuation, sees one stretch's id, reason, pictures value and hide together, never a mix.
    /// </summary>
    private sealed record StretchState(string Id, PrivateReason Reason, PrivatePicturesMode Pictures, bool HideLog, PrivateDeletesMode Deletes)
    {
        public static readonly StretchState None = new("", PrivateReason.None, PrivatePicturesMode.Ask, false, PrivateDeletesMode.Ask);
    }

    private volatile StretchState _state = StretchState.None;

    /// <summary>Whether the conversation on screen is private.</summary>
    public bool IsPrivate => _state.Id.Length > 0;

    /// <summary>The private stretch's id, <c>""</c> when not private. A new one each time a conversation goes private.</summary>
    public string StretchId => _state.Id;

    /// <summary>Why it is private.</summary>
    public PrivateReason Reason => _state.Reason;

    /// <summary>Whether the run itself is private (the flag or the variable): <c>/private off</c> is refused, <c>/new</c> starts a fresh private one.</summary>
    public bool Forced => Reason is PrivateReason.Flag or PrivateReason.Variable;

    /// <summary><c>Private pictures</c> as it was when the conversation went private.</summary>
    public PrivatePicturesMode Pictures => _state.Pictures;

    /// <summary><c>Private deletes</c> as it was when the conversation went private (2026-12-03): what the model's deletes do.</summary>
    public PrivateDeletesMode Deletes => _state.Deletes;

    /// <summary><c>Private log text</c> as it was when the conversation went private: whether the log hides it.</summary>
    public bool HideLog => _state.HideLog;

    /// <summary>
    /// The conversation goes private: a new stretch id, the three values fixed, the process-wide switches on (<see cref="PrivateMode"/>). The lists stay:
    /// what the conversation wrote before is still its own to delete. Returns the new id.
    /// </summary>
    public string Enter(PrivateReason reason, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (reason == PrivateReason.None)
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var state = new StretchState(id, reason, PrivatePictures.Resolve(effective), PrivateLogText.Resolve(effective), PrivateDeletes.Resolve(effective));
        _state = state;
        PrivateMode.BeginStretch();   // a hosted provider's session_id is new for each stretch (2026-12-13, review #12)
        PrivateMode.Active = true;
        if (state.HideLog)
        {
            PrivateMode.HideLog = true;
        }

        // What came before the switch is the conversation's too: the whole lists, written now.
        _recording = true;
        _record?.Changed(now: true);
        return id;
    }

    /// <summary>
    /// The private stretch ends: no id, no reason, the clipboard's switch off. The log's hide switch is <see cref="ReleaseLog"/>'s, once the ended
    /// conversation's jobs have stopped. The lists are <see cref="Reset"/>'s.
    /// </summary>
    public void Leave()
    {
        _state = StretchState.None;
        PrivateMode.Active = false;
        if (_recording)
        {
            _recording = false;
            _record?.Changed(now: true);
        }
    }

    /// <summary>The log's hide switch off: the ended conversation's jobs have stopped. Never while another stretch is on and hides.</summary>
    public void ReleaseLog()
    {
        var state = _state;
        if (state.Id.Length == 0 || !state.HideLog)
        {
            PrivateMode.HideLog = false;
        }
    }

    /// <summary>The conversation's lists emptied: a new conversation (not a private one carrying on). The owed files stay.</summary>
    /// <summary>
    /// Which conversation this is (2026-11-28, the a9235f1e review's #34): bumped by every <see cref="Reset"/>, so a job started in one (the
    /// 📹 chip's still) can tell, when it lands, that the conversation it was started in has ended.
    /// </summary>
    public int Serial => Volatile.Read(ref _serial);

    private int _serial;

    public void Reset()
    {
        Interlocked.Increment(ref _serial);
        lock (_gate)
        {
            _storedLines.Clear();
            _pictures.Clear();
            _spillLogs.Clear();
            _tempCopies.Clear();
            _checkpoints.Clear();
        }
    }

    /// <summary>
    /// A file checkpoint made while private (2026-11-26, the review's #31, the user's call: dropped at the end): its id, recorded on the caller's thread
    /// before the store queues the commit, so the end's removal is queued behind it.
    /// </summary>
    public void TrackCheckpoint(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        lock (_gate)
        {
            _checkpoints.Add(id);
        }

        Recorded();
    }

    /// <summary>
    /// The checkpoints made while private, taken for the end's removal (the list emptied); they stay on the record (<see cref="_owedCheckpoints"/>)
    /// until <see cref="CheckpointsRemoved"/> says they went.
    /// </summary>
    public IReadOnlyList<string> TakeCheckpoints()
    {
        lock (_gate)
        {
            var taken = _checkpoints.ToList();
            _checkpoints.Clear();
            _owedCheckpoints.AddRange(taken.Where(id => !_owedCheckpoints.Contains(id, StringComparer.Ordinal)));
            return taken;
        }
    }

    /// <summary>The store's answer for checkpoints <see cref="TakeCheckpoints"/> gave: when they went, they leave the record; otherwise they stay for the next start's sweep.</summary>
    public void CheckpointsRemoved(IReadOnlyCollection<string> ids, bool removed)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (!removed)
        {
            return;
        }

        lock (_gate)
        {
            _owedCheckpoints.RemoveAll(ids.Contains);
        }

        _record?.Changed(now: true);
    }

    /// <summary>
    /// The end's checkpoint removal (2026-12-10, review #20, one for the screen's two ends and headless's): the checkpoints made while private
    /// taken and queued in <paramref name="store"/>, each left on the record until the store answers that it went. With no store there is nothing to
    /// remove them with, and they leave the record as before. The task ends with the store's answer; never throws.
    /// </summary>
    public Task RemoveCheckpointsAsync(Files.ICheckpointStore? store, string profileDirectory)
    {
        ArgumentNullException.ThrowIfNull(profileDirectory);
        var ids = TakeCheckpoints();
        if (ids.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (store is null)
        {
            CheckpointsRemoved(ids, removed: true);
            return Task.CompletedTask;
        }

        return store.RemoveNow(profileDirectory, ids).ContinueWith(
            task => CheckpointsRemoved(ids, task.IsCompletedSuccessfully && task.Result),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>
    /// A file a private end owes a delete (2026-11-26): one it couldn't delete, or a picture a job still running past the end saved afterwards. Kept
    /// past <see cref="Reset"/>, tried again at the next end and the exit (<see cref="DeleteOwed"/>).
    /// </summary>
    public void Owe(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_gate)
        {
            if (!_owed.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _owed.Add(path);
            }
        }

        Recorded(owed: true);
    }

    /// <summary>The owed files deleted (the exit's try, private or not): the ones still failing, kept owed.</summary>
    public IReadOnlyList<string> DeleteOwed()
    {
        List<string> owed;
        lock (_gate)
        {
            owed = [.. _owed];
            _owed.Clear();
        }

        var failed = owed.Where(path => (File.Exists(path) || Directory.Exists(path)) && !TryDelete(path)).ToList();
        foreach (string path in failed)
        {
            Owe(path);
        }

        _record?.Changed(now: true);   // none left owed: the record goes
        return failed;
    }

    /// <summary>An input line this conversation stored (before it went private).</summary>
    public void TrackStoredLine(CommandRow row)
    {
        lock (_gate)
        {
            _storedLines.Add(row);
        }
    }

    /// <summary>The input lines this conversation stored, for the switch's delete.</summary>
    public IReadOnlyList<CommandRow> StoredLines
    {
        get
        {
            lock (_gate)
            {
                return [.. _storedLines];
            }
        }
    }

    /// <summary>The stored lines forgotten once the switch has deleted them.</summary>
    public void ForgetStoredLines()
    {
        lock (_gate)
        {
            _storedLines.Clear();
        }
    }

    /// <summary>
    /// A picture (or a page's PDF) the app itself wrote for this conversation: a regular file it created, never one it overwrote, never an attached file
    /// of the user's. Kept for every conversation; deleted at a private end under <c>delete</c>, or <c>ask</c>'s Delete.
    /// </summary>
    public void TrackPicture(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_gate)
        {
            if (!_pictures.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _pictures.Add(path);
            }
        }

        Recorded();
    }

    /// <summary>Whether <paramref name="path"/> is one of the conversation's pictures (a picture-menu edit of it becomes one too).</summary>
    public bool Tracks(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_gate)
        {
            return _pictures.Contains(path, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// A shell spill log written for this conversation (deleted when private ends), by its full path (2026-11-26: joined with the root it was written
    /// under, which a later <c>/cd</c> moves). One the shell's own tidy already removed is no failure.
    /// </summary>
    public void TrackSpill(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_gate)
        {
            _spillLogs.Add(path);
        }

        Recorded();
    }

    /// <summary>A temp copy made for this conversation (deleted when private ends, whatever <c>Private pictures</c> says).</summary>
    public void TrackTemp(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_gate)
        {
            _tempCopies.Add(path);
        }

        Recorded();
    }

    /// <summary>
    /// Whether a tracked picture is a favorite (2026-11-29, the picture favorites; gap review G6): never deleted at the end, nor counted in its
    /// question, and named as kept in its line. <see cref="Favorites.FavoriteGuard.Unsure"/> (the favorites couldn't be read, review #32) keeps it too,
    /// said apart. Null, none is.
    /// </summary>
    public Func<string, Favorites.FavoriteGuard>? FavoriteGuard { get; set; }

    private Favorites.FavoriteGuard Favorite(string path)
    {
        try
        {
            return FavoriteGuard?.Invoke(path) ?? Favorites.FavoriteGuard.None;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(PrivateText.Category, $"The favorites could not be read: {ex.GetType().Name}");
            return Favorites.FavoriteGuard.Unsure;   // unsure: kept, never deleted
        }
    }

    /// <summary>The tracked pictures and PDFs still on disk, as (pictures, PDFs); favorites left out.</summary>
    public (int Pictures, int Pdfs) CountFiles()
    {
        lock (_gate)
        {
            var there = _pictures.Where(p => File.Exists(p) && Favorite(p) == Favorites.FavoriteGuard.None).ToList();
            int pdfs = there.Count(IsPdf);
            return (there.Count - pdfs, pdfs);
        }
    }

    /// <summary>The tracked pictures and PDFs still on disk.</summary>
    public IReadOnlyList<string> Files
    {
        get
        {
            lock (_gate)
            {
                return _pictures.Where(p => File.Exists(p) && Favorite(p) == Favorites.FavoriteGuard.None).ToList();
            }
        }
    }

    private static bool IsPdf(string path) => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The end's deletes (each guarded on its own, so one that fails never stops the rest): the spill logs and temp copies always, and the pictures and
    /// PDFs when <paramref name="deletePictures"/> — for good, never to the Recycle Bin; one <paramref name="isOpen"/> names (the viewer holds it) is left and
    /// counted. The lists are emptied as each file goes, so running it twice does nothing more.
    /// </summary>
    public PrivateFilesResult DeleteFiles(bool deletePictures, Func<string, bool>? isOpen = null)
    {
        List<string> pictures, others;
        lock (_gate)
        {
            pictures = deletePictures ? [.. _pictures] : [];
            others = [.. _spillLogs, .. _tempCopies, .. _owed];
            _spillLogs.Clear();
            _tempCopies.Clear();
            _owed.Clear();
            if (deletePictures)
            {
                _pictures.Clear();
            }
        }

        var open = new List<string>();
        var failed = new List<string>();
        int deletedPictures = 0, deletedPdfs = 0, favorites = 0, unsure = 0;
        foreach (string path in pictures)
        {
            if (!File.Exists(path))
            {
                continue;
            }

            switch (Favorite(path))
            {
                case Favorites.FavoriteGuard.Favorite:
                    favorites++;   // a favorite stays (2026-11-29): off the list for good, as a deleted one is
                    continue;
                case Favorites.FavoriteGuard.Unsure:
                    unsure++;   // the favorites couldn't be read (review #32): kept, said apart
                    continue;
            }

            if (isOpen?.Invoke(path) == true)
            {
                open.Add(path);
                continue;
            }

            if (TryDelete(path))
            {
                if (IsPdf(path))
                {
                    deletedPdfs++;
                }
                else
                {
                    deletedPictures++;
                }
            }
            else
            {
                open.Add(path);   // held by another program: kept and named as open
            }
        }

        foreach (string path in others)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && !TryDelete(path))
            {
                failed.Add(path);
            }
        }

        if (open.Count > 0 || failed.Count > 0)
        {
            lock (_gate)
            {
                // What couldn't go is kept for the next try: an open picture on the list (the exit's ask), a failed file owed past a reset.
                _pictures.AddRange(open.Where(p => !_pictures.Contains(p, StringComparer.OrdinalIgnoreCase)));
                _owed.AddRange(failed.Where(p => !_owed.Contains(p, StringComparer.OrdinalIgnoreCase)));
            }
        }

        // The end is done with the files: the record keeps only what is still owed (a picture held open stays the user's, as today), or goes.
        _recording = false;
        _record?.Changed(now: true);
        return new PrivateFilesResult(deletedPictures, deletedPdfs, open, failed, favorites, unsure);
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(PrivateText.Category, PrivateText.DeleteFailedLogLine(ex.GetType().Name));
            return false;
        }
    }
}
