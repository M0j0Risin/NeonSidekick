using System.Globalization;

namespace NeonSidekick.App;

/// <summary>The two words about the loop under way (2026-12-18): <c>/loop end</c> and <c>/loop kill</c>.</summary>
public enum LoopWord
{
    End,
    Kill,
}

/// <summary>
/// A running <c>/loop</c>'s item on the lower rule and its "end after this pass" (2026-11-23, the user's ask): <c>⟳ 3/10</c> while pass 3
/// of 10 runs or waits before the next, <c>⟳ 3/∞</c> for <c>/loop infinite</c> (<c>⟳ 3</c> until 2026-11-29, the user's pick); a double-click on it ends the loop after the pass in progress
/// (<see cref="EndingTail"/> until then), where Esc ends it at once. The loop's other notices stay beside <c>ChatScreen.LoopTurnNotice</c>.
/// </summary>
public static class LoopText
{
    /// <summary>The loop's glyph (U+27F3, one cell). Pinned.</summary>
    public const string Glyph = "⟳";

    /// <summary>What a loop's item on the lower rule gains once a double-click asked it to end after this pass (🔁, 🔎 and ⟳ alike). Pinned.</summary>
    public const string EndingTail = " · ending";

    /// <summary>
    /// The total of a loop with no end (2026-11-29, the user's pick): U+221E, a text character one cell wide in <c>TextCells</c> and the
    /// terminals, never the ♾️ emoji (drawn two cells where it counts one). Pinned.
    /// </summary>
    public const string InfiniteTotal = "∞";

    /// <summary>The item: <c>⟳ 3/10</c>, or <c>⟳ 3/∞</c> with no count (the same shape since 2026-11-29; <c>⟳ 3</c> until then). Pinned.</summary>
    public static string RuleTitle(int pass, int? count) =>
        Glyph + " " + pass.ToString(CultureInfo.InvariantCulture) + "/" + (count is int total ? total.ToString(CultureInfo.InvariantCulture) : InfiniteTotal);

    /// <summary>A message loop ended by the double-click, worded as <c>ChatScreen.LoopStoppedNotice</c>; <paramref name="ran"/> counts the passes sent.</summary>
    public static string EndedNotice(int ran) => $"(loop ended after {UsageText.Plural(ran, "message", "messages")}, as asked)";

    /// <summary>The log category of the loop's end lines (2026-11-29).</summary>
    public const string Category = "Loop";

    /// <summary><c>Loop end asked after this pass</c> / <c>Loop end taken back</c>: a double-click's flip (2026-11-29). Pinned.</summary>
    public static string EndToggledLogLine(bool asked) => asked ? "Loop end asked after this pass" : "Loop end taken back";

    // /loop end and /loop kill (2026-12-18, the user's ask). Pinned.
    /// <summary><c>/loop end</c>: the double-click's end after this pass, and its take-back.</summary>
    public const string EndWord = "end";
    /// <summary><c>/loop kill</c>: the loop stopped at once, as Esc does.</summary>
    public const string KillWord = "kill";
    /// <summary>The completion list's words for <c>end</c> (the user's, 2026-12-19); the take-back is said by <see cref="EndAskedNotice"/>.</summary>
    public const string EndNote = "end a running loop after the current pass";
    public const string KillNote = "stop the running loop now, as Esc does";
    /// <summary>The line <c>/loop end</c> says, a narrow window dropping the item that shows it (the click says nothing).</summary>
    public const string EndAskedNotice = "(loop ends after this pass; /loop end again keeps it going)";
    public const string EndTakenBackNotice = "(loop goes on)";
    public const string NoLoopNotice = "(no loop is running)";
    /// <summary><c>/loop end</c> while a loop is still starting (2026-12-19: its model loads, its checks run, its question waits), and its take-back.</summary>
    public const string StartEndAskedNotice = "(the loop won't begin; /loop end again lets it)";
    public const string StartEndTakenBackNotice = "(the loop will begin)";
    /// <summary>A start given up for <c>/loop end</c> or <c>/loop kill</c>.</summary>
    public const string NotStartedNotice = "(loop not started, as asked)";
    /// <summary><c>/loop end</c> during a <c>/plan gaps</c> review, which has no item on the lower rule and no end after its pass.</summary>
    public const string GapEndNotice = "(a gap review has no end after this pass; /loop kill or Esc stops it)";
    /// <summary>The kill's Debug line.</summary>
    public const string KillLogLine = "Loop kill asked";

    /// <summary>The word <c>/loop</c>'s argument is alone, any case, else null: neither was a loop line before (a count or <c>infinite</c> comes first). Pure.</summary>
    public static LoopWord? WordOf(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string word = args.Trim();
        return string.Equals(word, EndWord, StringComparison.OrdinalIgnoreCase) ? LoopWord.End
            : string.Equals(word, KillWord, StringComparison.OrdinalIgnoreCase) ? LoopWord.Kill
            : null;
    }

    /// <summary>A command loop ended by the double-click, worded as <c>ChatScreen.LoopCommandStoppedNotice</c>.</summary>
    public static string CommandEndedNotice(int ran) => $"(loop ended after {UsageText.Plural(ran, "run", "runs")}, as asked)";
}
