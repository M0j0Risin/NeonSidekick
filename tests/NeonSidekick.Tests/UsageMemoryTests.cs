using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Memory;
using NeonSidekick.Settings;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c>'s Memory tab (2026-11-28, Item #9 of the /usage cleanup, the user's call: read-only, managing stays in <c>/memory</c>): the
/// heading's mode, counts and figure, where the list goes, the order and scope tags, the dim rows, the plain lines.
/// </summary>
public class UsageMemoryTests
{
    private static readonly string Here = Path.Combine(Path.GetTempPath(), "neon-memory-here");
    private static readonly string Elsewhere = Path.Combine(Path.GetTempPath(), "neon-memory-elsewhere");
    private static readonly DateTimeOffset Day = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static MemoryEntry Entry(string text, int day, bool disabled = false, string? folder = null) =>
        new() { Text = text, SavedAt = day < 0 ? default : Day.AddDays(day), Disabled = disabled, Folder = folder };

    /// <summary>The facts as the screen builds them: the prompt's <c>Memories</c> the store's snapshot for <see cref="Here"/>.</summary>
    private static MemoryTabFacts Facts(IReadOnlyList<MemoryEntry> entries, bool memory = true, bool tools = true, bool recall = true,
        bool save = true, bool savingHeld = false, bool initPass = false, bool opener = true)
    {
        var sent = entries.Where(e => !e.Disabled && (e.Folder is null || NeonSidekick.Files.FolderMatch.Same(e.Folder, Here)))
            .Select(e => e.Folder is null ? e.Text : e.Text + MemoryPrompt.FolderOnlyMark).ToList();
        var prompt = new SystemPromptFacts(null, null, null, memory, memory ? sent : [], false, false, tools,
            DisabledTools: recall ? null : ToolsText.DisabledSet([RecallMemoryTool.ToolName]), MemorySave: save);
        return new MemoryTabFacts(entries, Here, prompt, savingHeld, initPass, opener);
    }

    private static List<string> Lines(MemoryTabFacts facts) => SystemPromptSummary.MemoryLines(facts).ToList();

    private static long Figure(string text) => ("\n- " + text).Length / NeonSidekick.Llm.ConversationCompactor.CharsPerToken;

    private static readonly MemoryEntry[] Mixed =
    [
        Entry("Their name is Chris.", 0),
        Entry("Tests here run with build.ps1.", 1, folder: Here),
        Entry("An old fact, switched off.", 2, disabled: true),
        Entry("Another repo's convention.", 3, folder: Elsewhere),
        Entry("They like tea.", 4),
    ];

    [Fact]
    public void TheOrder_SentFirst_ThenDisabled_ThenOtherFolders_EachTagged()
    {
        var lines = Lines(Facts(Mixed));
        var memories = lines.Where(l => l.StartsWith("  2026-", StringComparison.Ordinal)).ToList();

        Assert.Equal(5, memories.Count);
        Assert.Contains("Their name is Chris.", memories[0]);
        Assert.Contains("Tests here run with build.ps1. (" + SystemPromptSummary.MemoryThisFolderTag + ")", memories[1]);
        Assert.Contains("They like tea.", memories[2]);
        Assert.Contains("(" + SystemPromptSummary.MemoryDisabledTag + ")", memories[3]);
        Assert.Contains("Another repo's convention.", memories[4]);
        Assert.Contains("elsewhere)", memories[4]);   // the other folder's path as its tag, cut in the middle
        Assert.StartsWith("  2026-11-20  Their name is Chris.  ~", memories[0], StringComparison.Ordinal);   // the date as /memory shows it
    }

    [Fact]
    public void TheHeading_TheModeCountsAndFigure_TheRecallCaseSplit()
    {
        var facts = Facts(Mixed);
        string note = SystemPromptSummary.MemoryHeadingNote(facts);
        long directive = MemoryPrompt.Section(facts.Prompt.Memories, tools: true, save: true).Length / NeonSidekick.Llm.ConversationCompactor.CharsPerToken;
        long list = MemoryPrompt.Recalled(facts.Prompt.Memories).Length / NeonSidekick.Llm.ConversationCompactor.CharsPerToken;

        Assert.StartsWith(MemoryMode.ReadWrite + " · 3 offered · 1 disabled · 1 for another folder · ~", note, StringComparison.Ordinal);
        Assert.EndsWith("~" + (directive + list) + " tokens (directive ~" + directive + " · list ~" + list + ", in History)", note, StringComparison.Ordinal);
        Assert.Contains("  " + SystemPromptSummary.MemoryRidesRecall, Lines(facts));
        Assert.Contains("  " + MemoryPrompt.Directive, Lines(facts));
    }

    /// <summary>
    /// Recall on but no opening call (2026-11-29, the review of 48472034's #42: memory came on after the first message): the list is reached
    /// only by calling recall_memory, and the heading has no "list … in History" figure.
    /// </summary>
    [Fact]
    public void RecallOn_NoOpener_TheListIsReachedByTheToolAlone()
    {
        var facts = Facts(Mixed, opener: false);
        long directive = MemoryPrompt.Section(facts.Prompt.Memories, tools: true, save: true).Length / NeonSidekick.Llm.ConversationCompactor.CharsPerToken;
        string note = SystemPromptSummary.MemoryHeadingNote(facts);

        Assert.EndsWith(" · ~" + directive + " tokens", note, StringComparison.Ordinal);
        Assert.DoesNotContain("in History", note, StringComparison.Ordinal);
        Assert.Contains("  " + SystemPromptSummary.MemoryRecallOnly, Lines(facts));
        Assert.DoesNotContain("  " + SystemPromptSummary.MemoryRidesRecall, Lines(facts));
    }

    /// <summary>With recall_memory off the list is in the prompt: one figure, the section's, and the tool-free directive.</summary>
    [Fact]
    public void RecallOff_TheListIsInThePrompt_OneFigure()
    {
        var facts = Facts([Entry("Their name is Chris.", 0)], recall: false);
        string section = MemoryPrompt.Section(facts.Prompt.Memories, tools: false);

        Assert.EndsWith(" · ~" + section.Length / NeonSidekick.Llm.ConversationCompactor.CharsPerToken + " tokens", SystemPromptSummary.MemoryHeadingNote(facts), StringComparison.Ordinal);
        Assert.Contains("  " + SystemPromptSummary.MemoryInPrompt, Lines(facts));
        Assert.Contains("  " + MemoryPrompt.DirectiveWithoutTool, Lines(facts));
        Assert.Contains(SystemPromptSummary.MemoryInPrompt, Lines(Facts([], tools: false)).Select(l => l.Trim()));
    }

    [Fact]
    public void ModeOff_NothingSent_NoFigure_EveryLineDim()
    {
        var facts = Facts(Mixed, memory: false);
        Assert.Equal(MemoryMode.Off + " · 1 disabled · 1 for another folder", SystemPromptSummary.MemoryHeadingNote(facts));
        Assert.Contains("  " + SystemPromptSummary.MemoryOffLine, Lines(facts));
        Assert.DoesNotContain(Lines(facts), l => l.Contains(MemoryPrompt.DirectiveWithoutTool, StringComparison.Ordinal));

        // Drawn: the same memory's style differs from the one sent (dim), the pane's markup the only style it carries.
        Assert.NotEqual(Styled(Ansi(Facts(Mixed)), "Their name is Chris."), Styled(Ansi(facts), "Their name is Chris."));
    }

    private static string Ansi(MemoryTabFacts facts)
    {
        var console = new TestConsole();
        console.Profile.Width = 120;
        console.EmitAnsiSequences = true;
        console.Write(SystemPromptSummary.MemoryTab(facts, 110));
        return console.Output;
    }

    /// <summary>The escape sequence right before <paramref name="text"/> in <paramref name="output"/>: its style.</summary>
    private static string Styled(string output, string text)
    {
        int at = output.IndexOf(text, StringComparison.Ordinal);
        int esc = output.LastIndexOf('\u001b', at);
        return output[esc..at];
    }

    [Fact]
    public void AProjectInitPass_SendsNothing()
    {
        var facts = Facts(Mixed, initPass: true);
        Assert.Contains("  " + SystemPromptSummary.MemoryInitPassLine, Lines(facts));
        Assert.DoesNotContain("offered", SystemPromptSummary.MemoryHeadingNote(facts), StringComparison.Ordinal);
        Assert.DoesNotContain("tokens", SystemPromptSummary.MemoryHeadingNote(facts), StringComparison.Ordinal);
    }

    /// <summary>A private conversation still sends the list (pass 8 of the gap review); the heading says saving is held back.</summary>
    [Fact]
    public void Private_TheListIsStillSent_TheHeadingSaysNotSaving()
    {
        var facts = Facts(Mixed, savingHeld: true);
        Assert.StartsWith(MemoryMode.ReadWrite + SystemPromptSummary.MemoryNotSavingNote + " · 3 offered", SystemPromptSummary.MemoryHeadingNote(facts), StringComparison.Ordinal);
        Assert.Contains(SystemPromptSummary.MemoryRidesRecall, Lines(facts).Select(l => l.Trim()));
    }

    [Fact]
    public void Empty_SaysHowToAddOne()
    {
        Assert.Contains("  " + SystemPromptSummary.NoMemoriesLine, Lines(Facts([])));
    }

    /// <summary>A memory's figure is its listed line: <c>\n- </c>, its text, and for a folder-only one the mark the model reads.</summary>
    [Fact]
    public void AMemorysFigure_IsItsListedLine_TheMarkIncluded()
    {
        var lines = Lines(Facts(Mixed));
        Assert.EndsWith("  ~" + Figure("Their name is Chris."), lines.Single(l => l.Contains("Their name is Chris.", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.EndsWith("  ~" + Figure("Tests here run with build.ps1." + MemoryPrompt.FolderOnlyMark),
            lines.Single(l => l.Contains("Tests here run", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryWithNoDate_ShowsNoDate_AsMemoryDoes()
    {
        var lines = Lines(Facts([Entry("Undated.", -1)]));
        Assert.Contains("  " + MemoryMenu.NoDate + "  Undated.  ~" + Figure("Undated."), lines);
    }

    /// <summary>The pane's lines fit the body's width: a long memory is cut, its figure kept at the right.</summary>
    [Fact]
    public void TheTab_ALongMemoryIsCut_TheFigureKept()
    {
        var facts = Facts([Entry(string.Concat(Enumerable.Repeat("word ", 60)).Trim(), 0)]);
        using var console = new TestConsole();
        console.Profile.Width = 80;
        console.Write(SystemPromptSummary.MemoryTab(facts, 78 - SystemPromptSummary.BodyIndent));
        string line = console.Output.Split('\n').Single(l => l.Contains("2026-11-20", StringComparison.Ordinal)).TrimEnd();

        Assert.Contains("…", line);
        Assert.EndsWith("~" + Figure(facts.Entries[0].Text), line, StringComparison.Ordinal);
        Assert.True(NeonSidekick.UI.TextCells.Width(line) <= 78, line);
    }

    [Fact]
    public void UsageMemory_IsTheMemoryTab()
    {
        Assert.Equal(UsageText.MemoryTabIndex, ChatScreen.UsageTab("memory"));
        Assert.Equal(UsageText.ProjectTabIndex, ChatScreen.UsageTab("project"));   // Item #18, the sixth leaf
        Assert.Equal(UsageText.MemoryTabIndex, ChatScreen.UsageTab(" MEMORY "));
    }
}
