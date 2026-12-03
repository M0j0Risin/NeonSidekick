using System.Globalization;

namespace NeonSidekick.Skills;

/// <summary>
/// The words of <c>/skills</c>' <c>new skill…</c> › <c>draft with the model</c> (2026-11-30, Item #27, the user's ask): the one-off request's
/// system prompt and message, the spinner's label and the failures. The request holds the name and description alone, nothing of the
/// conversation, so a private one leaks nothing. All pinned.
/// </summary>
public static class SkillDraftText
{
    /// <summary>What the model is asked to write: a <c>SKILL.md</c> body, answered through <c>draft_skill</c>.</summary>
    public const string System =
        "You write the instructions of an Agent Skill: the Markdown body of its SKILL.md, below the frontmatter, which another model reads " +
        "when it loads the skill. Write for that model, not for a person: say when to use the skill, the steps to follow, what to check, " +
        "and one short example. Keep it under 500 lines; plain Markdown, no frontmatter, no code fence around the whole. " +
        "Answer by calling draft_skill once with the instructions.";

    /// <summary>The request's message: the skill's name and description.</summary>
    public static string Request(string name, string description) =>
        $"Write the instructions for the skill \"{name}\".\nIts description (what it does and when to use it): {description}";

    /// <summary>The <c>draft_skill</c> answer's description.</summary>
    public const string ToolDescription = "Give the skill's instructions: the Markdown body of its SKILL.md, with no frontmatter.";

    /// <summary>
    /// The spinner's label: under the idle line's watch Esc stops it, so the label says so (the busy row's own words show only during a
    /// turn); in a turn's pane phase it runs under the plain spinner and Esc doesn't.
    /// </summary>
    public static string Drafting(string name, bool stoppable) => $"🎓 Drafting skill {name}" + (stoppable ? " (Esc stops)" : "");

    /// <summary>The model answered with no <c>draft_skill</c> call, or an empty one.</summary>
    public const string NoDraft = "The model wrote no instructions; try again, or save an empty draft";

    /// <summary>The draft is longer than a skill's instructions may be.</summary>
    public static string TooLong(int length) =>
        $"The draft is {length.ToString("N0", CultureInfo.InvariantCulture)} characters, over a skill's {SkillEditor.MaxInstructionChars.ToString("N0", CultureInfo.InvariantCulture)}; try again, or save an empty draft";

    /// <summary>The request failed.</summary>
    public static string Failed(string detail) => $"The draft failed: {detail}; try again, or save an empty draft";

    /// <summary>Esc stopped the draft.</summary>
    public const string Stopped = "The draft was stopped; try again, or save an empty draft";

    /// <summary>No server to ask (a reload that didn't make it said why first).</summary>
    public const string NotConnected = "No server is connected for a draft; try again, or save an empty draft";

    /// <summary>The draft when Esc stopped the wait on the warm-up (2026-12-03, the review's #20). Pinned.</summary>
    public const string WarmupWaitStopped = "The draft waited on the warm-up and was stopped; try again when it's done, or save an empty draft";
}

/// <summary>A draft's outcome: the instructions, or why there are none.</summary>
public sealed record SkillDraft(string? Instructions, string? Error);
