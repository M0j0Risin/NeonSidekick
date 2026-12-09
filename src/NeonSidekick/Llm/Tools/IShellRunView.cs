using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// A view of a foreground run's output as it prints (2026-12-06, Item #9, the user's ask: a model's <c>run_command</c> and <c>execute_code</c>
/// stream into the transcript, folded when they end): the screen's transcript block. A background run streams too while the model's
/// <c>process wait</c> holds the turn on it (2026-12-07, the user's ask; <see cref="ProcessTool.Watching"/>), from the lines it hasn't polled,
/// and folds when the wait ends. Called on the tool's own flow, never a pump thread.
/// </summary>
public interface IShellRunView
{
    /// <summary>The lines printed since the last call; none on a tick, so a header's time is drawn again.</summary>
    void Lines(IReadOnlyList<OutputLine> lines);

    /// <summary>
    /// The run ended (an exit, a timeout, a cancel, a move to the background), or the wait on it did: the view folds, before the tool's result
    /// returns. <paramref name="unfinished"/> is how many unfinished lines the last draw showed (2026-12-08, review #13): the fold counts them.
    /// </summary>
    void Ended(int unfinished);

    /// <summary>
    /// <paramref name="lines"/> more lines were dropped from the run's buffer before the view could be shown them (2026-12-08, review fix #32:
    /// a waited run's backlog past the buffer's keep); the view says so. Nothing by default.
    /// </summary>
    void Gap(long lines)
    {
    }
}
