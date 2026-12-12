using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Timers;

/// <summary>How a timer's prompt is sent when it ends (<see cref="TimerCommandPriority"/>).</summary>
public enum TimerCommand
{
    /// <summary>Left for the idle line whatever <c>Queue mode</c> says; under a reply it goes when the reply ends.</summary>
    QueueBypass,

    /// <summary>As a typed line: under <c>Queue mode</c> <c>manual</c> it waits for <c>/queue send</c>, and it follows <c>Queue cancel mode</c>.</summary>
    QueueHonor,
}

/// <summary>What a timer's prompt does when it ends during a run (<see cref="TimerLoopPriority"/>).</summary>
public enum TimerLoop
{
    /// <summary>Held until the run (a Ralph loop, a gap review, a code audit, a <c>/loop</c>) ends.</summary>
    LoopWait,

    /// <summary>Delivered at once: it pauses Ralph, the review and the audit as a typed line would, and ends a <c>/loop</c> after its pass.</summary>
    LoopPause,
}

/// <summary>
/// The setting <c>Timers › Command priority</c> (2026-11-29, the user's ask and pick: a timer's prompt may bypass the queue or join it), the
/// <see cref="App.QueueCancelMode"/> shape: the words, their enum, and <see cref="Resolve"/>, the one place the saved string becomes the enum.
/// </summary>
public static class TimerCommandPriority
{
    public const string QueueBypass = "queue-bypass";
    public const string QueueHonor = "queue-honor";

    /// <summary><c>queue-bypass</c>: the user's pick, 2026-11-29. Pinned.</summary>
    public const string Default = QueueBypass;

    /// <summary>The words in menu order.</summary>
    public static readonly string[] Names = [QueueBypass, QueueHonor];

    private const string Category = "Timers";

    /// <summary>Trims and ignores case; false (and the default) for anything that is not one of <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out TimerCommand mode)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case QueueBypass: mode = TimerCommand.QueueBypass; return true;
            case QueueHonor: mode = TimerCommand.QueueHonor; return true;
            default: mode = TimerCommand.QueueBypass; return false;
        }
    }

    /// <summary>The saved word for <paramref name="mode"/>.</summary>
    public static string Name(TimerCommand mode) => mode == TimerCommand.QueueHonor ? QueueHonor : QueueBypass;

    /// <summary>The picker's hint next to a word. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        QueueBypass => "a timer's prompt goes at the idle line, never held by the queue",
        QueueHonor => "a timer's prompt joins the queue as a typed message would",
        _ => "",
    };

    /// <summary>The word as shown: a saved word that is none of <see cref="Names"/> reads as the default.</summary>
    public static string Normalize(string? text) => TryParse(text, out var mode) ? Name(mode) : Default;

    /// <summary>The mode in force for <paramref name="effective"/>; an unknown saved value warns and uses <see cref="Default"/>.</summary>
    public static TimerCommand Resolve(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.TimerCommandPriority, out var mode))
        {
            return mode;
        }

        DiagnosticLog.Warn(Category,
            $"{nameof(AppSettingsData.TimerCommandPriority)}='{effective.TimerCommandPriority}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        return TimerCommand.QueueBypass;
    }
}

/// <summary>
/// The setting <c>Timers › Loop priority</c> (2026-11-29, the user's pick: a timer's prompt during a run waits for the run or pauses it, a
/// <c>/loop</c> included), shaped as <see cref="TimerCommandPriority"/>.
/// </summary>
public static class TimerLoopPriority
{
    public const string LoopWait = "loop-wait";
    public const string LoopPause = "loop-pause";

    /// <summary><c>loop-wait</c>: the user's pick, 2026-11-29. Pinned.</summary>
    public const string Default = LoopWait;

    /// <summary>The words in menu order.</summary>
    public static readonly string[] Names = [LoopWait, LoopPause];

    private const string Category = "Timers";

    /// <summary>Trims and ignores case; false (and the default) for anything that is not one of <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out TimerLoop mode)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case LoopWait: mode = TimerLoop.LoopWait; return true;
            case LoopPause: mode = TimerLoop.LoopPause; return true;
            default: mode = TimerLoop.LoopWait; return false;
        }
    }

    /// <summary>The saved word for <paramref name="mode"/>.</summary>
    public static string Name(TimerLoop mode) => mode == TimerLoop.LoopPause ? LoopPause : LoopWait;

    /// <summary>The picker's hint next to a word. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        LoopWait => "a timer's prompt during a loop or review waits for it to end",
        LoopPause => "a timer's prompt pauses a loop or review (a /loop ends after its pass)",
        _ => "",
    };

    /// <summary>The word as shown: a saved word that is none of <see cref="Names"/> reads as the default.</summary>
    public static string Normalize(string? text) => TryParse(text, out var mode) ? Name(mode) : Default;

    /// <summary>The mode in force for <paramref name="effective"/>; an unknown saved value warns and uses <see cref="Default"/>.</summary>
    public static TimerLoop Resolve(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.TimerLoopPriority, out var mode))
        {
            return mode;
        }

        DiagnosticLog.Warn(Category,
            $"{nameof(AppSettingsData.TimerLoopPriority)}='{effective.TimerLoopPriority}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        return TimerLoop.LoopWait;
    }
}
