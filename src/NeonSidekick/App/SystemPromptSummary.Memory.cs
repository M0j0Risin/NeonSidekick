using System.Globalization;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Memory;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What the Memory tab reads (2026-11-28, Item #9 of the /usage cleanup): every stored entry (<see cref="MemoryStore.EntriesSnapshot"/>, the
/// disabled and other folders' too), the working folder the scope tags compare with, the prompt's facts (mode, tools, recall, the sent list),
/// whether saving is held back in a private conversation (<see cref="SystemPromptFacts"/> has no such fact, and <c>MemoryHere</c> is false for
/// other reasons too, review 4, pass 9), and whether a <c>/project-init</c> pass is under way (memory isn't sent then).
/// </summary>
/// <remarks>
/// <see cref="Opener"/> (2026-11-29, the review of 48472034's #42): the conversation's history holds the opening <c>recall_memory</c> call, or
/// the next turn seeds it (none yet). False when memory or the tool came on after the first message: the list then rides no call.
/// </remarks>
public sealed record MemoryTabFacts(IReadOnlyList<MemoryEntry> Entries, string? Folder, SystemPromptFacts Prompt, bool SavingHeld = false, bool InitPass = false,
    bool Opener = true);

// ── The Memory tab (2026-11-28, Item #9 of the /usage cleanup, the user's call: read-only; managing stays in /memory) ──────────────────

public static partial class SystemPromptSummary
{
    /// <summary>The tab's title. Pinned.</summary>
    public const string MemoryTabTitle = "Memory";

    /// <summary>Where the list goes, with tools and <c>recall_memory</c> on. Pinned.</summary>
    public const string MemoryRidesRecall = "The list rides the opening " + RecallMemoryTool.ToolName + " call; the prompt carries the directive.";

    /// <summary>With <c>recall_memory</c> on but no opening call in this conversation (#42): the model reaches the list only by calling it. Pinned.</summary>
    public const string MemoryRecallOnly = "This conversation has no opening " + RecallMemoryTool.ToolName + " call; the list is reached only by calling it.";

    /// <summary>Where the list goes with <c>recall_memory</c> off or <c>Model › Offer tools</c> off. Pinned.</summary>
    public const string MemoryInPrompt = "The list is in the system prompt.";

    /// <summary>Where the list goes under <c>Memory mode</c> off. Pinned.</summary>
    public const string MemoryOffLine = "Memory mode is off: nothing is sent.";

    /// <summary>During a <c>/project-init</c> pass (its turns send no memory). Pinned.</summary>
    public const string MemoryInitPassLine = "Not sent during a /project-init pass.";

    /// <summary>With nothing stored. Pinned.</summary>
    public const string NoMemoriesLine = "Nothing remembered. /memory remember <text> adds one.";

    /// <summary>The heading's mode while a private conversation holds saving back (pass 8 of the gap review: the list is still sent). Pinned.</summary>
    public const string MemoryNotSavingNote = " (not saving in this private conversation)";

    /// <summary>A memory's scope tag for this working folder. Pinned.</summary>
    public const string MemoryThisFolderTag = "this folder";

    /// <summary>A disabled memory's tag. Pinned.</summary>
    public const string MemoryDisabledTag = "disabled";

    /// <summary>The gap between a memory line's date, text, tag and figure.</summary>
    private const int MemoryGap = 2;

    /// <summary>The widest an other folder's path tag may be before it is cut in the middle.</summary>
    private const int MemoryFolderCap = 32;

    private enum MemoryRowKind { Sent, Disabled, OtherFolder }

    private sealed record MemoryRow(MemoryEntry Entry, MemoryRowKind Kind, string Tag, long Tokens);

    /// <summary>Whether the next turn sends memory at all: <c>Memory mode</c> on and no <c>/project-init</c> pass.</summary>
    private static bool MemorySent(MemoryTabFacts facts) => facts.Prompt.Memory && !facts.InitPass;

    /// <summary>Whether the list rides the opening <c>recall_memory</c> call (the section the directive alone): tools on and the tool offered.</summary>
    private static bool MemoryRecalled(SystemPromptFacts prompt) => prompt.Memory && prompt.ToolsEnabled && prompt.Recall;

    /// <summary>
    /// The rows in the order the tab lists them: the memories sent, in <see cref="MemoryStore.Snapshot"/>'s order (oldest first); then the held
    /// back, dimmed: disabled, then other folders', each oldest first. A memory's figure is its line as <see cref="MemoryPrompt.Recalled"/> writes
    /// it (<c>\n- </c>, its text, <see cref="MemoryPrompt.FolderOnlyMark"/> for a folder-only one) over <see cref="ConversationCompactor.CharsPerToken"/>.
    /// </summary>
    private static List<MemoryRow> MemoryRows(MemoryTabFacts facts)
    {
        var sent = new List<MemoryRow>();
        var disabled = new List<MemoryRow>();
        var other = new List<MemoryRow>();
        foreach (var entry in facts.Entries)
        {
            bool here = entry.Folder is not null && Files.FolderMatch.Same(entry.Folder, facts.Folder);
            long tokens = ("\n- " + entry.Text + (entry.Folder is null ? "" : MemoryPrompt.FolderOnlyMark)).Length / ConversationCompactor.CharsPerToken;
            if (entry.Disabled)
            {
                disabled.Add(new(entry, MemoryRowKind.Disabled, MemoryDisabledTag, tokens));
            }
            else if (entry.Folder is null || here)
            {
                sent.Add(new(entry, MemoryRowKind.Sent, here ? MemoryThisFolderTag : "", tokens));
            }
            else
            {
                other.Add(new(entry, MemoryRowKind.OtherFolder, UsageText.CutMiddle(entry.Folder, MemoryFolderCap), tokens));
            }
        }

        return [.. sent, .. disabled, .. other];
    }

    /// <summary>The prompt's memory section as <see cref="PromptSections"/> builds it: what Context's System prompt › Memory row counts.</summary>
    private static string MemorySectionBody(SystemPromptFacts prompt) =>
        PromptSections(prompt).FirstOrDefault(s => s.Label == MemoryLabel)?.Body ?? "";

    private static string Tokens(long tokens) => "~" + tokens.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>
    /// The heading's note: the mode (with <see cref="MemoryNotSavingNote"/> while a private conversation holds saving back), the counts (zeros
    /// left out) and what is sent's figure (pass 16 of the gap review): with the list riding <c>recall_memory</c>, the directive and the list
    /// (<see cref="MemoryPrompt.Recalled"/>, which Context counts under History) apart; else the section's. Nothing sent, no figure.
    /// </summary>
    internal static string MemoryHeadingNote(MemoryTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = MemoryRows(facts);
        var parts = new List<string> { facts.Prompt.MemoryModeName + (facts.SavingHeld ? MemoryNotSavingNote : "") };
        int Count(MemoryRowKind kind) => rows.Count(r => r.Kind == kind);
        if (MemorySent(facts) && Count(MemoryRowKind.Sent) > 0)
        {
            parts.Add(Count(MemoryRowKind.Sent).ToString(CultureInfo.InvariantCulture) + " offered");
        }

        if (Count(MemoryRowKind.Disabled) > 0)
        {
            parts.Add(Count(MemoryRowKind.Disabled).ToString(CultureInfo.InvariantCulture) + " disabled");
        }

        if (Count(MemoryRowKind.OtherFolder) is int others and > 0)
        {
            parts.Add(others.ToString(CultureInfo.InvariantCulture) + (others == 1 ? " for another folder" : " for other folders"));
        }

        if (MemorySent(facts))
        {
            long section = MemorySectionBody(facts.Prompt).Length / ConversationCompactor.CharsPerToken;
            if (MemoryRecalled(facts.Prompt) && facts.Opener)
            {
                long list = MemoryPrompt.Recalled(facts.Prompt.Memories).Length / ConversationCompactor.CharsPerToken;
                parts.Add(Tokens(section + list) + " tokens (directive " + Tokens(section) + " · list " + Tokens(list) + ", in History)");
            }
            else
            {
                parts.Add(Tokens(section) + " tokens");
            }
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The one dim line on where the list goes: off, a /project-init pass, riding recall_memory, or in the prompt.</summary>
    internal static string MemoryWhereLine(MemoryTabFacts facts) =>
        !facts.Prompt.Memory ? MemoryOffLine
        : facts.InitPass ? MemoryInitPassLine
        : MemoryRecalled(facts.Prompt) ? facts.Opener ? MemoryRidesRecall : MemoryRecallOnly
        : MemoryInPrompt;

    /// <summary>The directive as the prompt carries it, while memory is sent: the recall case's section, else the tool-free first sentence.</summary>
    private static string? MemoryDirective(MemoryTabFacts facts) =>
        !MemorySent(facts) ? null
        : MemoryRecalled(facts.Prompt) ? MemorySectionBody(facts.Prompt)
        : MemoryPrompt.DirectiveWithoutTool;

    /// <summary>
    /// One memory's line at <paramref name="width"/>: its date as <c>/memory</c> shows it (<see cref="MemoryMenu.DateLabel"/>), its text cut to
    /// what's left, its scope tag, and its figure at the right. Plain; the caller dims it.
    /// </summary>
    private static (string Date, string Text, string Tag, string Figure) MemoryCells(MemoryRow row, int width)
    {
        string date = MemoryMenu.DateLabel(row.Entry);
        string figure = Tokens(row.Tokens);
        int fixedCells = TextCells.Width(date) + MemoryGap + (row.Tag.Length > 0 ? MemoryGap + TextCells.Width(row.Tag) : 0) + MemoryGap + TextCells.Width(figure);
        string text = TextCells.Cut(row.Entry.Text.ReplaceLineEndings(" "), Math.Max(1, width - fixedCells));
        return (date, text, row.Tag, figure);
    }

    /// <summary>
    /// The Memory tab at <paramref name="width"/> (the body's cells): the heading (<see cref="MemoryHeadingNote"/>), where the list goes, the
    /// directive while sent, then a line per memory (<see cref="MemoryRows"/>' order), the held back dimmed, every line dim while nothing is
    /// sent. Read-only: <c>/memory</c> manages them.
    /// </summary>
    public static IRenderable MemoryTab(MemoryTabFacts facts, int width)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = new List<IRenderable>
        {
            new SectionRule(SectionRule.Markup(MemoryLabel, note: MemoryHeadingNote(facts))),
            new Indented(new Text(MemoryWhereLine(facts), Theme.DimText), BodyIndent),
        };
        if (MemoryDirective(facts) is { } directive)
        {
            rows.Add(new Indented(new Text(directive, Theme.Body), BodyIndent));
        }

        rows.Add(new Text(" "));
        var memories = MemoryRows(facts);
        if (memories.Count == 0)
        {
            rows.Add(new Indented(new Text(NoMemoriesLine, Theme.DimText), BodyIndent));
        }

        bool sent = MemorySent(facts);
        foreach (var row in memories)
        {
            var (date, text, tag, figure) = MemoryCells(row, width);
            bool dim = !sent || row.Kind != MemoryRowKind.Sent;
            int used = TextCells.Width(date) + MemoryGap + TextCells.Width(text) + (tag.Length > 0 ? MemoryGap + TextCells.Width(tag) : 0);
            string pad = new(' ', Math.Max(MemoryGap, width - used - TextCells.Width(figure)));
            string line = Theme.DimMarkup(date) + new string(' ', MemoryGap)
                + (dim ? Theme.DimMarkup(text) : Markup.Escape(text))
                + (tag.Length > 0 ? new string(' ', MemoryGap) + Theme.DimMarkup(tag) : "")
                + pad + (dim ? Theme.DimMarkup(figure) : Markup.Escape(figure));
            rows.Add(new Indented(new Markup(line), BodyIndent));
        }

        return new Rows(rows);
    }

    /// <summary>The Memory tab as plain lines, for a console without the pane: the heading, where the list goes, the directive, a line per memory.</summary>
    public static IEnumerable<string> MemoryLines(MemoryTabFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        yield return new SystemPromptSection(MemoryLabel, MemoryHeadingNote(facts), "").Heading;
        yield return "  " + MemoryWhereLine(facts);
        if (MemoryDirective(facts) is { } directive)
        {
            foreach (var line in directive.Split('\n'))
            {
                yield return "  " + line;
            }
        }

        var memories = MemoryRows(facts);
        if (memories.Count == 0)
        {
            yield return "  " + NoMemoriesLine;
        }

        foreach (var row in memories)
        {
            string tag = row.Tag.Length > 0 ? " (" + row.Tag + ")" : "";
            yield return "  " + MemoryMenu.DateLabel(row.Entry) + "  " + row.Entry.Text.ReplaceLineEndings(" ") + tag + "  " + Tokens(row.Tokens);
        }
    }
}
