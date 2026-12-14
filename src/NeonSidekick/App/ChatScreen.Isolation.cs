using System.Collections.Concurrent;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// The screen's side of the shell's containment (2026-11-30, the shell sandboxing plan): the container that prepares isolated starts (Windows
/// only, null elsewhere and in most tests), the lower rule's isolation item while a start sets up, and the one-off lines the runner and the
/// container raise on other threads (the admin drop, the grants notice, a grant that skipped part of a tree), queued for the transcript's one
/// writer: the idle loop's top and a reply's act drain.
/// </summary>
internal sealed partial class ChatScreen
{
    private readonly ShellContainer? _shellContainer;
    private readonly ShellPreparing _shellPreparing = new();
    private readonly ConcurrentQueue<string> _shellNotices = new();
    private int _isolationNoticeShown;

    /// <summary>
    /// The shell tools' <c>preparing</c> callback (§4): the grants notice queued once a run, ahead of the first grant (isolation can come on
    /// without the toggle: an import, a profile switch, a hand edit), unless the toggle already showed it, or isolation was already in force
    /// when the run started (2026-12-13, the user's ask: <see cref="RunAsync"/> marks it shown then, since every start re-grants what the last
    /// exit took off, and the notice said it each time); then the lower rule's item for as long as the handle lives. Any thread: it only queues
    /// and wakes.
    /// </summary>
    private IDisposable ShellPreparingFor(string label)
    {
        if (Interlocked.Exchange(ref _isolationNoticeShown, 1) == 0)
        {
            QueueIsolationNotice(ShellText.IsolationGrantsNotice);
        }

        var held = _shellPreparing.Begin(label);
        _pane.Flash(label);
        return held;
    }

    /// <summary>
    /// The <c>preparing</c> callback where no rule item fits (2026-12-03, the review's #72: <c>/cmd</c>'s own spinner, a Ralph check, <c>/shell
    /// doctor</c>): the grants notice queued once a run, as <see cref="ShellPreparingFor"/>, and nothing held.
    /// </summary>
    private IDisposable ShellNoticeOnlyFor(string label)
    {
        if (Interlocked.Exchange(ref _isolationNoticeShown, 1) == 0)
        {
            QueueIsolationNotice(ShellText.IsolationGrantsNotice);
        }

        return NoHold.Instance;
    }

    private sealed class NoHold : IDisposable
    {
        public static readonly NoHold Instance = new();

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// The settings' question when Shell isolation is turned on (2026-12-03, the review's #49/#79): whether grants happen here (Windows' containers;
    /// a Mac's Seatbelt grants nothing), marking the grants notice shown only then, so the first grant doesn't say it again.
    /// </summary>
    private bool NoteIsolationNoticeShown()
    {
        if (!IsolationGrants)
        {
            return false;
        }

        Interlocked.Exchange(ref _isolationNoticeShown, 1);
        return true;
    }

    /// <summary>Whether isolation here is Windows' containers, which grant their entries on the user's files.</summary>
    private bool IsolationGrants => IsolationHost.Windows && IsolationHost.Backends.HasFlag(ShellBackends.Isolation);

    /// <summary>
    /// At the screen's exit (2026-12-03, the review's #74, as headless does): the reconciles already queued (a settings change's, and the one a
    /// closed job's last entry raises as the processes go) waited out under a spinner up to 10 s, so the entries come off now rather than at the
    /// next start. The record stays the fallback. Nothing here may cut the rest of the teardown short.
    /// </summary>
    private async Task WaitIsolationAtExitAsync()
    {
        if (_shellContainer is not { } container || container.Idle().IsCompleted)
        {
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _transcript.WithSpinnerAsync(ShellText.IsolationExitWait, async () =>
            {
                await container.Idle().WaitAsync(cts.Token).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.DiagnosticLog.Warn(ShellKinds.Category, "isolation: the exit's wait on the reconcile ended: " + Llm.Assistant.Explain(ex));
        }
    }

    /// <summary>A line for the transcript from another thread: queued, and the idle read or a reply's drain woken to print it.</summary>
    internal void QueueShellNotice(string text)
    {
        _shellNotices.Enqueue(text);
        WebNudge();
    }

    /// <summary>Isolation's line for the transcript (2026-12-11, the user's ask): <see cref="QueueShellNotice"/> under the shield,
    /// <see cref="NoticeGlyphs.Isolation"/>. The container's own notices come here too; the admin drop's stays bare.</summary>
    internal void QueueIsolationNotice(string text) => QueueShellNotice(NoticeGlyphs.Isolation + text);

    /// <summary>The queued shell lines, by the transcript's one writer.</summary>
    private void PrintShellNotices()
    {
        while (_shellNotices.TryDequeue(out string? text))
        {
            _transcript.Notice(text);
        }
    }

    private string? _isolationProfile;

    /// <summary>
    /// Tells the container the loaded profile and what isolation wants there now (§4's reconcile, never an event): at start, on every settings
    /// change (the handler only queues: the worker does the ACL walks) and after a profile switch, when the profile left is reconciled too for
    /// this copy's leaving. Compared against the effective settings, so an env switch counts. Any thread.
    /// </summary>
    private void ReconcileIsolation()
    {
        var effective = _effective();
        NoteIsolationFolder(effective);
        if (_shellContainer is null)
        {
            return;
        }

        string profile = _settings.ProfileDirectory;
        var containment = ShellContainment.From(effective, null, _files);
        var want = containment.Backend == ShellBackend.AppContainer ? containment.Isolation : null;
        string? previous = Interlocked.Exchange(ref _isolationProfile, profile);
        _ = _shellContainer.Loaded(profile, want, previous, hold: ShellContainment.Holds(effective));   // the policy off holds (2026-12-01)
    }

    private string? _isolationFolderJudged;

    /// <summary>The host the <c>/cwd</c> notice judges a folder on (<see cref="ShellHost.Here"/>; a fake in tests).</summary>
    internal ShellHost IsolationHost { get; init; } = ShellHost.Here;

    /// <summary>
    /// Told at the move, not at the first command (2026-11-30, the shell sandboxing plan's "Moving the working folder"): when isolation is in force
    /// and the working folder (moved by <c>/cwd</c>, the settings row or a resume's offer, or found so at start or when isolation comes on) would be
    /// refused, <see cref="ShellText.IsolationFolderRefusedNotice"/> is queued once for that folder. The folder still works for every other tool.
    /// </summary>
    private void NoteIsolationFolder(AppSettingsData effective)
    {
        string? key = effective.ShellIsolation && ShellContainment.Available(effective) ? _files.Root : null;
        string? before = Interlocked.Exchange(ref _isolationFolderJudged, key);
        if (key is null || string.Equals(before, key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string? reason;
        try
        {
            reason = ShellContainment.FolderReason(key, IsolationHost);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return;   // a folder this can't judge is judged again at the first isolated start, which refuses with the reason
        }

        if (reason is not null)
        {
            QueueIsolationNotice(ShellText.IsolationFolderRefusedNotice(reason));
        }
    }

    /// <summary>The lower rule's isolation item while a start sets up its container: a spinner and the shield, the count past one.</summary>
    private string ShellPreparingRuleText()
    {
        int count = _shellPreparing.Count;
        return count == 0
            ? ""
            : BackgroundJobs.SpinnerNow(_time) + " " + ShellText.IsolationRuleGlyph + (count > 1 ? " " + count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");
    }
}
