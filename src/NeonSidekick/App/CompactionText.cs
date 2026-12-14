using NeonSidekick.Llm;

namespace NeonSidekick.App;

/// <summary>
/// The words for <c>/compact</c>: one transcript notice per outcome. Pure statics, every string
/// pinned. The summary itself is not shown unless <c>Model › Compact show summary</c> is on (2026-09-21:
/// <see cref="DetailLines"/>, dim lines under the notice, closed by the two protected counts); the figures are the message counts either
/// side and, for a summary with a usage report, the summariser's own request — what it read → what
/// it wrote — not the new context in use, which is only measured at the next reply.
/// </summary>
public static class CompactionText
{
    /// <summary><c>/compact focus &lt;text&gt;</c>'s word (2026-12-09, Item #22, the user's call: a focus gets its own word). Pinned.</summary>
    public const string FocusWord = "focus";

    /// <summary><c>/compact auto [50–99|off]</c>'s word (2026-12-09, Item #22). Pinned.</summary>
    public const string AutoWord = "auto";

    /// <summary>A <c>/compact</c> form it doesn't take, plain words among them (2026-12-09, Item #22): nothing is compacted. Pinned.</summary>
    public const string CompactUsage = "/compact takes focus <text>, auto <50–99|off>, or nothing.";

    /// <summary>Headless, for <c>/compact auto &lt;n|off&gt;</c> (2026-12-09, Item #22): no variable sets it, the shell network's shape. Pinned.</summary>
    public const string HeadlessAutoError = "headless doesn't change Model › Auto compact (%): set it in /settings › Client › Model";

    /// <summary>Headless, for bare <c>/compact auto</c> (2026-12-09, Item #22): its row needs the screen. Pinned.</summary>
    public const string HeadlessAutoLandError = "/compact auto opens its row in /settings, which needs the interactive screen.";

    /// <summary>Completion's notes for <c>/compact</c>'s words (2026-12-09, Item #22). Pinned.</summary>
    public const string FocusNote = "tell the summary what to keep";
    public const string AutoNote = "Model › Auto compact (%)";
    public const string AutoOffNote = "turn the automatic compact off";

    /// <summary>
    /// A tool's answer to a pruned stub sent as <paramref name="argument"/> (2026-10-21; in <c>ConversationCompactor</c> until 2026-10-22, a review), any
    /// argument a tool does not refuse one in in its own words (<see cref="Llm.Tools.IRefusesPrunedStubs"/>): the call never runs. Pinned.
    /// </summary>
    public static string PrunedStubSentResult(string argument) =>
        $"Error: {argument} is a pruned stub (what /compact leaves of a long text), not the text itself; write the whole text again, reading it from its source if you need to, and call the tool again";

    /// <summary>
    /// The notice when the server named a smaller context window in a too-long error, or one where none was known (2026-11-09,
    /// <see cref="LlmSession.NoteServerLimit"/>): <c>(🖥️ the server's context window is 32,768 tokens; it is used for this server and model;
    /// Model › Context length sets it)</c> (D4's lifetime since 2026-11-10). The server's own line, so the LLM glyph.
    /// </summary>
    public static string ServerLimitNotice(int tokens) =>
        "(" + NoticeGlyphs.Llm + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the server's context window is {tokens:N0} tokens; it is used for this server and model; Model › Context length sets it)");

    /// <summary>
    /// A tool's answer to an argument holding a cut result's marker (2026-11-09, <c>ConversationCompactor.HoldsCutMark</c>): a model that read
    /// a result the mid-turn guard cut to fit and wrote it back whole would delete the middle. Every argument of a tool plan mode's read-only
    /// list doesn't allow (2026-11-10, D3); the call never runs. Since 2026-11-10 (review P12-2) it names the partial edits that work. Pinned.
    /// </summary>
    public static string CutResultSentResult(string argument) =>
        $"Error: {argument} holds a tool result that was cut to fit the context window, not the whole text; change just the part you need with a patch (patch_file, unc_patch, skill_editor's edit_file, command_editor's edit_body), or read the whole text again before writing it whole";

    /// <summary>
    /// What every line of <c>/compact</c> or the automatic compact opens with, inside its parentheses
    /// (2026-09-19, the user's pick; <c>ChatScreen.TrashGlyph</c>'s shape): the clamp U+1F5DC with
    /// its variation selector — bare it is text-presentation — and a space. A line where only tool
    /// results were pruned wears <see cref="Assistant.PruneGlyph"/> instead. <see cref="Assistant.CompactGlyph"/>
    /// since 2026-09-28, the mid-turn compact's lines being the tool loop's. Pinned.
    /// </summary>
    public const string CompactGlyph = Assistant.CompactGlyph;

    public const string NothingToCompact = "(" + CompactGlyph + "nothing to compact)";
    public const string Cancelled = "(" + CompactGlyph + "compact canceled)";

    /// <summary>The prefix of a failure's error line: <c>🗜️ Compact failed: </c> + <c>Assistant.Explain</c> (<see cref="Assistant.CompactFailedPrefix"/>, the mid-turn guard's too).</summary>
    public const string FailedPrefix = Assistant.CompactFailedPrefix;

    /// <summary>The spinner's label while the summariser runs (<c>compacting the conversation</c> until 2026-09-28, the user's call).</summary>
    public const string CompactingLabel = "compacting";

    /// <summary>
    /// <c>(🗜️ compacted · messages 38 → 7 · tokens 41.2k → 3.1k)</c> for a summary with a usage report,
    /// <c>(🗜️ compacted · messages 38 → 7)</c> without one, <c>(✂️ compacted · 12 tool results pruned)</c> for
    /// a prune (the scissors: nothing was summarised); <c>auto-compacted at 83%</c> in place of
    /// <c>compacted</c> when the threshold fired, and a summary that also stubbed the kept turns'
    /// results (the automatic compact) ends <c> · 12 tool results pruned</c> under the clamp still.
    /// Dot-separated with each label before its figures since 2026-11-27 (the user's ask; was
    /// <c>compacted: 38 messages → 7 · 41.2k → 3.1k tokens</c>).
    /// </summary>
    public static string Notice(ConversationCompactor.Result result, int? autoPercent)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Line(result, autoPercent is { } percent ? "auto-compacted at " + UsageText.PercentText(percent) : "compacted");
    }

    /// <summary>
    /// The mid-turn compact's second stage (2026-09-28): <c>(🗜️ compacted this turn at 91% · messages 24 → 5 · tokens 60.1k → 1.2k)</c>,
    /// this turn's earlier iterations having become a progress note. The first stage, the turns before this one, is
    /// <see cref="Notice"/>'s automatic line. Pinned.
    /// </summary>
    public static string TurnNotice(ConversationCompactor.Result result, int percent)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Line(result, "compacted this turn at " + UsageText.PercentText(percent));
    }

    private static string Line(ConversationCompactor.Result result, string head)
    {
        string glyph = result.Summarised ? CompactGlyph : Assistant.PruneGlyph;
        // Pictures alone (2026-12-01, /usage' Pictures row) say so; a prune of results counts a carrier's pictures as results, as it always has.
        bool picturesOnly = result.ArgumentsPruned == 0 && result.Entries.Count > 0 && result.Entries.All(e => e.Pictures > 0);
        string pruned = (picturesOnly ? UsageText.Plural(result.Pruned, "picture", "pictures")
            : result.ArgumentsPruned == 0 ? UsageText.Plural(result.Pruned, "tool result", "tool results") : TurnText.PrunedWords(result.Pruned, result.ArgumentsPruned)) + " pruned";
        string body;
        if (!result.Summarised)
        {
            body = pruned;
        }
        else
        {
            body = "messages " + result.MessagesBefore + " → " + result.MessagesAfter;
            if (result.Usage is { } usage)
            {
                body += " · tokens " + UsageText.CompactNumber(usage.Input) + " → " + UsageText.CompactNumber(usage.Output);
            }

            if (result.Pruned + result.ArgumentsPruned > 0)
            {
                body += " · " + pruned;
            }
        }

        return "(" + glyph + head + " · " + body + ")";
    }

    /// <summary>
    /// The summary's text as transcript lines (2026-09-21): split at line breaks, each trimmed, the
    /// blank ones dropped — the summariser writes plain paragraphs, and a notice row is one line.
    /// </summary>
    public static IReadOnlyList<string> SummaryLines(string summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var lines = new List<string>();
        foreach (string raw in summary.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length > 0)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>
    /// One pruned result's line (2026-09-21): <c>(✂️ read_file · 4,312 characters)</c>, or for a
    /// carrier's pictures <c>(✂️ 2 pictures from view_image)</c>.
    /// </summary>
    public static string PrunedLine(ConversationCompactor.PrunedEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string body = entry.Pictures > 0
            ? UsageText.Plural(entry.Pictures, "picture", "pictures") + " from " + entry.Tool
            : (entry.Argument is { } argument ? entry.Tool + " " + argument : entry.Tool) + " · " + UsageText.Plural(entry.Characters, "character", "characters");
        return "(" + Assistant.PruneGlyph + body + ")";
    }

    /// <summary>
    /// The detail's closing lines (later on 2026-09-21, the user's ask): <c>(🗜️ 2 messages protected at the start)</c>
    /// for the opening call pairs carried across, <c>(🗜️ 5 messages protected at the end)</c> for the
    /// recent turns kept in place. Zero is still said — the two lines always close the detail, so a
    /// reader learns that nothing was kept rather than wondering. Pinned.
    /// </summary>
    public static string OpeningKeptLine(int messages) => "(" + CompactGlyph + UsageText.Plural(messages, "message", "messages") + " protected at the start)";

    public static string RecentKeptLine(int messages) => "(" + CompactGlyph + UsageText.Plural(messages, "message", "messages") + " protected at the end)";

    /// <summary>
    /// What <c>Model › Compact show summary</c> adds under the notice (2026-09-21): the summary's lines
    /// (<see cref="SummaryLines"/>) when there is one, then one <see cref="PrunedLine"/> per stubbed
    /// result, in order, and last the two protected counts (<see cref="OpeningKeptLine"/>,
    /// <see cref="RecentKeptLine"/>), which every result has.
    /// </summary>
    public static IReadOnlyList<string> DetailLines(ConversationCompactor.Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var lines = new List<string>();
        if (result.Summary is { } summary)
        {
            // The user's copy drops the marks (2026-11-16, the web-tools review's #180), as every other user view of fenced text does.
            lines.AddRange(SummaryLines(Llm.Tools.UntrustedText.Unfenced(summary)));
        }

        foreach (var entry in result.Entries)
        {
            lines.Add(PrunedLine(entry));
        }

        lines.Add(OpeningKeptLine(result.OpeningKept));
        lines.Add(RecentKeptLine(result.RecentKept));
        return lines;
    }
}
