using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// A view of a foreground run's output as it prints (2026-12-06, Item #9, the user's ask: a model's <c>run_command</c> and <c>execute_code</c>
/// stream into the transcript, folded when they end): the screen's transcript block. Called on the tool's own flow, never a pump thread.
/// </summary>
public interface IShellRunView
{
    /// <summary>The lines printed since the last call; none on a tick, so a header's time is drawn again.</summary>
    void Lines(IReadOnlyList<OutputLine> lines);

    /// <summary>The run ended (an exit, a timeout, a cancel, a move to the background): the view folds, before the tool's result returns.</summary>
    void Ended();
}
