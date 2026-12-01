using System.Globalization;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// The caps a shell command's job carries on Windows (2026-11-30, the shell sandboxing plan's §1, the user's call): an active-process cap
/// against a fork bomb and a job memory cap at three quarters of the memory the app may use, each a backstop against a runaway, never
/// policy, so constants rather than settings (a saved setting's default never reaches an existing profile; a constant is retuned in a
/// release). A limit never stops the command: past the memory cap allocations fail, past the process cap new processes fail to start,
/// and the command goes on to exit by itself; the hit is reported after its exit header (<see cref="ShellText.LimitNote"/>).
/// <para>
/// <see cref="UiLimits"/> (desktop, display settings, exiting Windows, system parameters, the clipboard) go with isolation only, and only
/// when the app itself isn't in a job: jobs nest only when neither sets UI limits (Microsoft's Nested Jobs page), so a UI-limited shell
/// job would break every program that makes a job of its own (Edge, Electron apps), and couldn't nest under a host's job at all.
/// </para>
/// <para>Pure data; <see cref="EmbeddedLlm.ChildJob"/> sets them as a second <c>SetInformationJobObject</c> after the kill-on-close one.</para>
/// </summary>
/// <param name="ActiveProcessLimit">The most processes the job may hold at once.</param>
/// <param name="JobMemoryBytes">The job's committed-memory cap, or null for none (the memory figure was unreadable or tiny).</param>
/// <param name="MemoryNoticeBytes">Where the guaranteed notification fires, just under the cap; null with no cap, or when the cap leaves no room for the margin.</param>
/// <param name="UiLimits">Whether the job also carries the UI limits (isolation, outside another job).</param>
public sealed record ShellJobLimits(uint ActiveProcessLimit, ulong? JobMemoryBytes, ulong? MemoryNoticeBytes, bool UiLimits = false)
{
    /// <summary>The active-process cap: far above any build's fan-out, far below what a fork bomb reaches.</summary>
    public const uint ProcessCap = 1024;

    /// <summary>Below this much memory the figure is taken as unreadable and no memory cap is set (a cap of 0 or a tiny one would fail every allocation).</summary>
    public const ulong MemoryFloorBytes = 1UL << 30;

    /// <summary>How far under the cap the notification limit sits: the hard cap stops committed memory ever passing it, so a notice at the same value may never fire.</summary>
    public const ulong NoticeMarginBytes = 64UL << 20;

    /// <summary>The memory cap's unit: a whole number of 64 KiB, a multiple of every Windows page size.</summary>
    public const ulong PageBytes = 64UL << 10;

    /// <summary>
    /// The limits for a machine where the app may use <paramref name="availableBytes"/> (the GC's view: the machine's memory, or a limit
    /// the app itself runs under). No memory cap when the figure is zero or under <see cref="MemoryFloorBytes"/>; the notice only when
    /// the cap leaves room for <see cref="NoticeMarginBytes"/>. Pure.
    /// </summary>
    public static ShellJobLimits For(long availableBytes, bool uiLimits = false)
    {
        if (availableBytes <= 0 || (ulong)availableBytes < MemoryFloorBytes)
        {
            return new ShellJobLimits(ProcessCap, null, null, uiLimits);
        }

        ulong cap = (ulong)availableBytes / 4 * 3 / PageBytes * PageBytes;   // whole pages: Windows rounds a job's memory cap to one, so it reads back as set (2026-12-01, the smoke probe)
        ulong? notice = cap > NoticeMarginBytes ? cap - NoticeMarginBytes : null;
        return new ShellJobLimits(ProcessCap, cap, notice, uiLimits);
    }

    private static readonly Lazy<ShellJobLimits> s_here = new(() =>
    {
        long available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var limits = For(available);
        if (limits.JobMemoryBytes is null)
        {
            DiagnosticLog.Info(ShellKinds.Category, "Shell commands run without a memory cap: the memory figure (" + available.ToString(CultureInfo.InvariantCulture) + " bytes) is under the floor.");
        }

        return limits;
    });

    /// <summary>This machine's limits, read once (<see cref="For"/> over the GC's memory figure); the lack of a memory cap logged once.</summary>
    public static ShellJobLimits Here => s_here.Value;

    /// <summary>The flags the extended limit struct carries: kill-on-close, the process cap, and the memory cap when there is one; never a breakaway flag.</summary>
    public uint LimitFlags => KillOnJobClose | LimitActiveProcess | (JobMemoryBytes is null ? 0u : LimitJobMemory);

    /// <summary><c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>.</summary>
    public const uint KillOnJobClose = 0x2000;

    /// <summary><c>JOB_OBJECT_LIMIT_ACTIVE_PROCESS</c>.</summary>
    public const uint LimitActiveProcess = 0x8;

    /// <summary><c>JOB_OBJECT_LIMIT_JOB_MEMORY</c>.</summary>
    public const uint LimitJobMemory = 0x200;

    /// <summary><c>JOB_OBJECT_LIMIT_BREAKAWAY_OK</c>: never set (a grandchild could leave the job, its limits, the watch and the kill).</summary>
    public const uint LimitBreakawayOk = 0x800;

    /// <summary><c>JOB_OBJECT_LIMIT_SILENT_BREAKAWAY_OK</c>: never set either.</summary>
    public const uint LimitSilentBreakawayOk = 0x1000;

    /// <summary>The UI restriction flags isolation's job carries: desktop, display settings, exiting Windows, system parameters, reading and writing the clipboard.</summary>
    public const uint UiRestrictions = UiDesktop | UiDisplaySettings | UiExitWindows | UiSystemParameters | UiReadClipboard | UiWriteClipboard;

    /// <summary><c>JOB_OBJECT_UILIMIT_DESKTOP</c>.</summary>
    public const uint UiDesktop = 0x40;

    /// <summary><c>JOB_OBJECT_UILIMIT_DISPLAYSETTINGS</c>.</summary>
    public const uint UiDisplaySettings = 0x10;

    /// <summary><c>JOB_OBJECT_UILIMIT_EXITWINDOWS</c>.</summary>
    public const uint UiExitWindows = 0x80;

    /// <summary><c>JOB_OBJECT_UILIMIT_SYSTEMPARAMETERS</c>.</summary>
    public const uint UiSystemParameters = 0x8;

    /// <summary><c>JOB_OBJECT_UILIMIT_READCLIPBOARD</c>.</summary>
    public const uint UiReadClipboard = 0x2;

    /// <summary><c>JOB_OBJECT_UILIMIT_WRITECLIPBOARD</c>.</summary>
    public const uint UiWriteClipboard = 0x4;
}

/// <summary>Which of a job's limits a command reached (2026-11-30, the shell sandboxing plan's §1): shown as a note after its exit header.</summary>
public enum ShellLimitHit
{
    /// <summary>Came within <see cref="ShellJobLimits.NoticeMarginBytes"/> of the memory cap (the guaranteed notification).</summary>
    MemoryNear,

    /// <summary>Reached the memory cap (best effort).</summary>
    Memory,

    /// <summary>Reached the active-process cap (best effort).</summary>
    Processes,
}
