using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// One draw of a run's output into its <see cref="IShellRunView"/> (2026-12-08, review #5, #13): <c>run_command</c>, <c>execute_code</c> and
/// <c>process wait</c> share it, so lines dropped from the buffer before a draw could show them are said everywhere (<see cref="IShellRunView.Gap"/>),
/// not only in the wait's, and the last draw's unfinished lines are counted for the fold (<see cref="IShellRunView.Ended"/>).
/// </summary>
public static class ShellRunDraw
{
    /// <summary>
    /// The lines printed since <paramref name="cursor"/> (moved past them) into <paramref name="view"/>, a gap said first; the
    /// <paramref name="last"/> draw takes the streams' unfinished lines too (review fix #69: a prompt with no newline the result shows). How many
    /// unfinished lines it showed: 0 but for the last draw, and with no view.
    /// </summary>
    public static int Draw(IShellRunView? view, OutputBuffer output, ref long cursor, bool last)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (view is null)
        {
            return 0;
        }

        var lines = output.Since(cursor, out cursor, out long skipped);
        if (skipped > 0)
        {
            view.Gap(skipped);
        }

        if (!last)
        {
            view.Lines(lines);
            return 0;
        }

        var unfinished = output.Unfinished();
        view.Lines([.. lines, .. unfinished]);
        return unfinished.Count;
    }
}
