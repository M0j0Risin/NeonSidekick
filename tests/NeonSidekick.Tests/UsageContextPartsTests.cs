using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/usage</c> Context tree's newer rows (2026-11-29): the Skills section opening into its skills and a skill into its files (Items #14
/// and #17), the column headings with the share in its own column (Item #18), and History opening into its parts, tools and turns with the
/// prune and rewind rows (Item #31). Pure, on <see cref="UsageText.ContextRows"/> and the drawn tab.
/// </summary>
public class UsageContextPartsTests
{
    private static readonly ContextLength Window = UsageContextTests.Window;

    private static Skill SkillNamed(string name, SkillScope scope = SkillScope.Profile) => new(name, "Does " + name + ".", scope, @"C:\skills\" + name);

    private static ContextFacts SkillFacts(params ContextSkill[] skills) =>
        new ContextFacts(Window, 0, [(SystemPromptSummary.SkillsLabel, 1_000), ("Rules", 400)], [], null, UsageContextTests.History(), 2, false)
        {
            SkillParts = skills,
            Expanded = new HashSet<string> { UsageText.PromptLabel, UsageText.SkillsSectionKey },
        };

    [Fact]
    public void Skills_OpenIntoTheDirectiveThenEachSkill_LargestFirst_SummingToTheSection()
    {
        var rows = UsageText.ContextRows(SkillFacts(new ContextSkill(SkillNamed("small"), 100), new ContextSkill(SkillNamed("big"), 300))).ToList();
        int section = rows.FindIndex(r => r.Kind == ContextRowKind.Section && r.Label == SystemPromptSummary.SkillsLabel);
        Assert.True(rows[section].Expandable && rows[section].Expanded);

        var under = rows.Skip(section + 1).TakeWhile(r => r.Kind == ContextRowKind.Skill).ToList();
        Assert.Equal([UsageText.SkillDirectiveLabel, "big", "small"], under.Select(r => r.Label));
        Assert.All(under, r => Assert.Equal(2, r.Depth));
        Assert.Equal(1_000, under.Sum(r => r.Tokens));
        Assert.Equal(600, under[0].Tokens);
    }

    [Fact]
    public void Skills_WithNoSkills_IsNotExpandable_AndTheGroupLabelDoesNotOpenIt()
    {
        var none = SkillFacts();
        var section = UsageText.ContextRows(none).Single(r => r.Kind == ContextRowKind.Section && r.Label == SystemPromptSummary.SkillsLabel);
        Assert.False(section.Expandable);

        // Opened by the label "Skills" (a tool group's key), the section stays shut: it has its own key.
        var byLabel = SkillFacts(new ContextSkill(SkillNamed("big"), 300)) with { Expanded = new HashSet<string> { UsageText.PromptLabel, SystemPromptSummary.SkillsLabel } };
        Assert.DoesNotContain(UsageText.ContextRows(byLabel), r => r.Kind == ContextRowKind.Skill);
    }

    [Fact]
    public void Skills_TheVisitsOrderHolds_AndAnOffSkillIsDimWithNoFigure()
    {
        var facts = SkillFacts(new ContextSkill(SkillNamed("small"), 100), new ContextSkill(SkillNamed("big"), 300));
        var order = UsageText.OrderOf(facts);
        var later = SkillFacts(new ContextSkill(SkillNamed("small"), 900), new ContextSkill(SkillNamed("big"), 300, Off: true)) with { Order = order };
        var rows = UsageText.ContextRows(later).Where(r => r.Kind == ContextRowKind.Skill).ToList();
        Assert.Equal([UsageText.SkillDirectiveLabel, "big", "small"], rows.Select(r => r.Label));
        var off = rows[1];
        Assert.True(off.Off);
        Assert.Equal("", off.Value);
        Assert.Equal(UsageText.SkillOffNote, off.Note);
        Assert.Equal(0, off.Tokens);
    }

    /// <summary>
    /// A skill the history holds says so and opens into what it holds, dimmed with "in history" (2026-12-02, the user's ask: only what's
    /// actually loaded); one only listed says nothing and doesn't open. SKILL.md's Enter reads, a file's closes; neither has a Space.
    /// </summary>
    [Fact]
    public void ALoadedSkill_SaysSo_AndOpensIntoWhatTheHistoryHolds()
    {
        var skill = new ContextSkill(SkillNamed("code-review"), 300)
        {
            Loads = [new ContextSkillLoad("code-review", null, 2, 600), new ContextSkillLoad("code-review", "references/a.md", 1, 250)],
        };
        var facts = SkillFacts(skill, new ContextSkill(SkillNamed("plain"), 50)) with
        {
            Expanded = new HashSet<string> { UsageText.PromptLabel, UsageText.SkillsSectionKey, UsageText.SkillKey("code-review") },
        };
        var rows = UsageText.ContextRows(facts);
        var loaded = rows.Single(r => r.Kind == ContextRowKind.Skill && r.Label == "code-review");
        Assert.True(loaded.Expandable && loaded.Expanded);
        Assert.Equal("loaded ×2", loaded.Detail);
        Assert.Equal(300, loaded.Tokens);   // the catalog line's, so the section still adds up

        var files = rows.Where(r => r.Kind == ContextRowKind.SkillFile).ToList();
        Assert.Equal([SkillCatalog.FileName, "references/a.md"], files.Select(r => r.Label));
        Assert.All(files, r => Assert.True(r.Off && r.Depth == 3));
        Assert.Equal([UsageText.InHistoryNote(2), UsageText.InHistoryNote(1)], files.Select(r => r.Note));
        Assert.Equal([600L, 250L], files.Select(r => r.Tokens));
        Assert.Equal(UsageText.KeyRead, UsageText.StopKeysFor(files[0], false, anyOpen: false));
        Assert.Equal(UsageText.KeyCollapse, UsageText.StopKeysFor(files[1], false, anyOpen: false));
        Assert.All(files, f => Assert.Equal(UsageText.ContextSpace.None, UsageText.SpaceFor(f, replyRunning: false)));

        var plain = rows.Single(r => r.Label == "plain");
        Assert.False(plain.Expandable);
        Assert.Equal("", plain.Detail);

        // Closed, it shows nothing under it.
        Assert.DoesNotContain(UsageText.ContextRows(SkillFacts(skill)), r => r.Kind == ContextRowKind.SkillFile);
    }

    [Fact]
    public void SkillLoadedDetail_AndInHistoryNote_AreTheirWords()
    {
        Assert.Equal("", UsageText.SkillLoadedDetail([]));
        Assert.Equal("loaded", UsageText.SkillLoadedDetail([new ContextSkillLoad("s", null, 1, 10)]));
        Assert.Equal("loaded ×2", UsageText.SkillLoadedDetail([new ContextSkillLoad("s", null, 2, 10), new ContextSkillLoad("s", "a.md", 1, 5)]));
        Assert.Equal("file read", UsageText.SkillLoadedDetail([new ContextSkillLoad("s", "a.md", 3, 10)]));
        Assert.Equal("2 files read", UsageText.SkillLoadedDetail([new ContextSkillLoad("s", "a.md", 1, 10), new ContextSkillLoad("s", "b.md", 1, 10)]));
        Assert.Equal("in history", UsageText.InHistoryNote(1));
        Assert.Equal("in history ×3", UsageText.InHistoryNote(3));
    }

    /// <summary>Tool results' load_skill row opens by skill, largest first (2026-12-02, the user's ask); a skill's Space prunes it alone.</summary>
    [Fact]
    public void LoadSkillsResults_OpenBySkill_AndASkillsSpacePrunesThatSkill()
    {
        var facts = HistoryFacts(resultsOpen: true, tools: [new ContextHistoryTool(Llm.Tools.LoadSkillTool.ToolName, 3, 800), new ContextHistoryTool("read_file", 4, 200)]) with
        {
            HistorySkillLoads = [new ContextSkillLoad("a", null, 1, 200), new ContextSkillLoad("b", null, 1, 500), new ContextSkillLoad("b", "x.md", 1, 100)],
        };
        var rows = UsageText.ContextRows(facts);
        var load = rows.Single(r => r.Kind == ContextRowKind.HistoryTool && r.HistoryToolName == Llm.Tools.LoadSkillTool.ToolName);
        Assert.True(load.Expandable);
        Assert.False(load.Expanded);
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyExpand, UsageText.StopKeysFor(load, false, anyOpen: false));
        Assert.False(rows.Single(r => r.Kind == ContextRowKind.HistoryTool && r.HistoryToolName == "read_file").Expandable);
        Assert.DoesNotContain(rows, r => r.Kind == ContextRowKind.HistorySkill);

        var open = facts with { Expanded = new HashSet<string>(facts.Expanded) { UsageText.HistorySkillsKey } };
        var skills = UsageText.ContextRows(open).Where(r => r.Kind == ContextRowKind.HistorySkill).ToList();
        Assert.Equal(["b", "a"], skills.Select(r => r.Label));
        Assert.Equal(["2 results", "1 result"], skills.Select(r => r.Detail));
        Assert.All(skills, r => Assert.Equal(3, r.Depth));
        Assert.Equal(UsageText.ContextSpace.Prune, UsageText.SpaceFor(skills[0], replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.NotNow, UsageText.SpaceFor(skills[0], replyRunning: true));
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyCollapse, UsageText.StopKeysFor(skills[0], false, anyOpen: false));

        var scope = ChatScreen.UsagePruneScope(skills[0]);
        Assert.Equal(new PruneScope(PruneTarget.Results, Llm.Tools.LoadSkillTool.ToolName) { Skill = "b" }, scope);
        Assert.Equal("b's skill loads", UsageText.PruneScopeWords(scope));
        Assert.Contains("from skill b;", UsageText.NothingToPruneNotice(scope, 2), StringComparison.Ordinal);

        // Mid-reply (no loads read), the row doesn't open.
        Assert.False(UsageText.ContextRows(facts with { HistorySkillLoads = null }).Single(r => r.HistoryToolName == Llm.Tools.LoadSkillTool.ToolName).Expandable);
    }

    [Fact]
    public void SkillRows_Space_AndTheirHints()
    {
        var rows = UsageText.ContextRows(SkillFacts(new ContextSkill(SkillNamed("mine"), 100), new ContextSkill(SkillNamed("theirs", SkillScope.External), 50)));
        var mine = rows.Single(r => r.Label == "mine");
        var theirs = rows.Single(r => r.Label == "theirs");
        var directive = rows.Single(r => r.Label == UsageText.SkillDirectiveLabel);
        Assert.Equal(UsageText.ContextSpace.SkillFlip, UsageText.SpaceFor(mine, replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.NotNow, UsageText.SpaceFor(mine, replyRunning: true));
        Assert.Equal(UsageText.ContextSpace.SkillNoSwitch, UsageText.SpaceFor(theirs, replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.None, UsageText.SpaceFor(directive, replyRunning: false));
        Assert.Equal(UsageText.KeySwitch + " · " + UsageText.KeyRead, UsageText.StopKeysFor(mine, false, anyOpen: false));
        Assert.Equal(UsageText.KeyRead, UsageText.StopKeysFor(theirs, false, anyOpen: false));
        Assert.Equal(UsageText.KeyRead, UsageText.StopKeysFor(directive, false, anyOpen: false));
    }

    [Fact]
    public void TheTree_HasColumnHeadings_AndTheShareInItsOwnColumn()
    {
        var facts = UsageContextTests.Facts(Window);
        var lines = Drawn(UsageText.ContextTab(facts, 120), 120);
        int header = lines.FindIndex(l => l.Contains(UsageText.ContextTokensHeading, StringComparison.Ordinal) && l.Contains(UsageText.ContextDetailsHeading, StringComparison.Ordinal));
        Assert.True(header >= 0);
        string head = lines[header];
        Assert.Equal("", head[..head.IndexOf(UsageText.ContextTokensHeading, StringComparison.Ordinal)].Trim());   // no label heading (2026-11-30, Item #8)
        Assert.True(head.IndexOf(UsageText.ContextTokensHeading, StringComparison.Ordinal) < head.IndexOf(UsageText.ContextShareHeading, StringComparison.Ordinal));
        Assert.True(head.IndexOf(UsageText.ContextShareHeading, StringComparison.Ordinal) < head.IndexOf(UsageText.ContextDetailsHeading, StringComparison.Ordinal));
        Assert.DoesNotContain(ScreenPane.RuleGlyph.ToString(), lines[header + 1], StringComparison.Ordinal);   // the first row, no rule
        Assert.Contains(UsageText.PromptLabel, lines[header + 1], StringComparison.Ordinal);

        // Every share ends in the Share heading's last cell.
        int shareEnd = head.IndexOf(UsageText.ContextShareHeading, StringComparison.Ordinal) + UsageText.ContextShareHeading.Length;
        var rows = UsageText.ContextRows(facts).Where(r => r.Share is not null).ToList();
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            string line = lines.First(l => l.Contains(UsageText.RowLabel(row), StringComparison.Ordinal) && l.Contains(row.Share!, StringComparison.Ordinal));
            Assert.Equal(shareEnd, line.IndexOf(row.Share!, StringComparison.Ordinal) + row.Share!.Length);
        }
    }

    [Fact]
    public void WithoutAWindow_ThereIsNoShareColumn()
    {
        var lines = Drawn(UsageText.ContextTab(UsageContextTests.Facts(null), 120), 120);
        string head = lines.First(l => l.Contains(UsageText.ContextTokensHeading, StringComparison.Ordinal) && l.Contains(UsageText.ContextDetailsHeading, StringComparison.Ordinal));
        Assert.DoesNotContain(UsageText.ContextShareHeading, head, StringComparison.Ordinal);
        Assert.Contains(UsageText.ContextDetailsHeading, head, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStops_StillLandOnTheRows_UnderTheHeadings()
    {
        var facts = UsageContextTests.Facts(Window);
        var layout = UsageText.StatisticsLayout(new TokenTally(), facts, [], Sessions.ModelBests.None, null, 120);
        var lines = Drawn(layout.Content, 120);
        int header = lines.FindIndex(l => l.Contains(UsageText.ContextTokensHeading, StringComparison.Ordinal) && l.Contains(UsageText.ContextDetailsHeading, StringComparison.Ordinal));
        Assert.True(header >= 0);
        Assert.Equal(header + 1, layout.Stops[0]);   // right under the headings, no rule (2026-11-30, Item #8)
        Assert.Contains(layout.StopRows[0].Label, lines[layout.Stops[0]], StringComparison.Ordinal);
    }

    // ---- History's parts (Item #31) ----

    private static readonly RewindTurn First = new(1, 2, "fix the parser please", 5);
    private static readonly RewindTurn Second = new(2, 9, "now run the tests", 2);

    /// <summary>A history of 400 call, 4,000 result and 8,000 text characters (3,100 tokens), its tools and turns as given.</summary>
    private static ContextFacts HistoryFacts(bool open = true, bool turnsOpen = false, IReadOnlyList<ContextHistoryTool>? tools = null,
        IReadOnlyList<ContextTurn>? turns = null, bool opening = false, long documents = 0, bool callsOpen = false, bool resultsOpen = false,
        IReadOnlyList<ContextHistoryTool>? callTools = null)
    {
        var expanded = new HashSet<string>();
        if (open)
        {
            expanded.Add(UsageText.HistoryKey);
        }

        if (callsOpen)
        {
            expanded.Add(UsageText.HistoryCallsKey);
        }

        if (resultsOpen)
        {
            expanded.Add(UsageText.HistoryResultsKey);
        }

        if (turnsOpen)
        {
            expanded.Add(UsageText.HistoryTurnsKey);
        }

        return new ContextFacts(Window, 0, [("Rules", 400)], [], null, new ConversationCompactor.TokenEstimate(8_000, 400, 4_000, documents, 0, 0), 2, false)
        {
            Expanded = expanded,
            HistoryTools = tools ?? [new ContextHistoryTool("read_file", 4, 333), new ContextHistoryTool("web_fetch", 3, 667)],
            HistoryCallTools = callTools ?? [new ContextHistoryTool("web_fetch", 3, 70), new ContextHistoryTool("read_file", 4, 30)],
            HistoryTurns = turns ?? [new ContextTurn(First, 1_800), new ContextTurn(Second, 1_300)],
            HistoryOpening = opening,
            HistoryCalls = 7,
            HistoryResults = 7,
            KeepRecent = 2,
            CompactMode = CompactMode.Summary,
        };
    }

    // ---- The pinned favorites' row (2026-12-01, the user's ask: Space unpins) ----

    [Fact]
    public void ThePinnedRow_SpaceUnpins_AndIsNoSection()
    {
        const string pinned = "📌 pets · 2 pictures";
        var facts = HistoryFacts(open: false) with { PromptParts = [("Rules", 400), (pinned, 900)], Expanded = new HashSet<string> { UsageText.PromptLabel }, PinnedRow = pinned };
        var rows = UsageText.ContextRows(facts);
        var row = rows.Single(r => r.Label == pinned);
        Assert.Equal((ContextRowKind.Pinned, UsageText.PromptLabel), (row.Kind, row.Parent));
        Assert.Equal(ContextRowKind.Section, rows.Single(r => r.Label == "Rules").Kind);
        Assert.Equal(UsageText.ContextSpace.Unpin, UsageText.SpaceFor(row, replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.Unpin, UsageText.SpaceFor(row, replyRunning: true));   // at the reply's end
        Assert.Equal(UsageText.KeyUnpin, UsageText.StopKeysFor(row, false, anyOpen: false));

        // No pin, no such row: a section of the same name stays one.
        Assert.Equal(ContextRowKind.Section, UsageText.ContextRows(facts with { PinnedRow = null }).Single(r => r.Label == pinned).Kind);
    }

    // ---- Pictures' rows (2026-12-01, the user's ask: Pictures opens into each one, Space prunes) ----

    private static Microsoft.Extensions.AI.DataContent Png(string? path = null)
    {
        var part = new Microsoft.Extensions.AI.DataContent(new byte[] { 1 }, "image/png");
        if (path is not null)
        {
            part.AdditionalProperties = new() { [ConversationHistory.PathKey] = path };
        }

        return part;
    }

    private static readonly ContextPicture Cat = new("cat.png", 1, null, ConversationCompactor.PictureTokens, false, Png("cat.png"));
    private static readonly ContextPicture Shot = new("picture", 1, "screenshot", ConversationCompactor.PictureTokens, false, Png());
    private static readonly ContextPicture Dog = new("dog.png", 2, null, ConversationCompactor.PictureTokens, true, Png("dog.png"));

    private static ContextFacts PictureFacts(bool open, bool idle = true)
    {
        var facts = HistoryFacts(open: false);
        return facts with
        {
            History = facts.History!.Value with { Pictures = 3 },
            Expanded = open ? new HashSet<string> { UsageText.PicturesKey } : new HashSet<string>(),
            HistoryPictures = idle ? [Cat, Shot, Dog] : null,
        };
    }

    [Fact]
    public void Pictures_Closed_OpensIntoEachPicture_AtIdle()
    {
        var closed = UsageText.ContextRows(PictureFacts(open: false));
        var row = closed.Single(r => r.Kind == ContextRowKind.Pictures);
        Assert.True(row.Expandable);
        Assert.False(row.Expanded);
        Assert.DoesNotContain(closed, r => r.Kind == ContextRowKind.Picture);
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyExpand, UsageText.StopKeysFor(row, false, anyOpen: false));

        var rows = UsageText.ContextRows(PictureFacts(open: true));
        var pictures = rows.Single(r => r.Kind == ContextRowKind.Pictures);
        var each = rows.Where(r => r.Kind == ContextRowKind.Picture).ToList();
        Assert.True(pictures.Expanded);
        Assert.Equal(["cat.png", "picture", "dog.png"], each.Select(r => r.Label));
        Assert.All(each, r => Assert.Equal((1, UsageText.PicturesLabel), (r.Depth, r.Parent)));
        Assert.Equal(pictures.Tokens, each.Sum(r => r.Tokens));
        Assert.Same(Dog, each[2].Picture);
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyCollapse, UsageText.StopKeysFor(pictures, false, anyOpen: false));
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyCollapse, UsageText.StopKeysFor(each[0], false, anyOpen: false));
        Assert.Equal(UsageText.KeyCollapse, UsageText.StopKeysFor(each[0], true, anyOpen: false));
        foreach (var r in (ContextRow[])[pictures, each[0]])
        {
            Assert.Equal(UsageText.ContextSpace.Prune, UsageText.SpaceFor(r, replyRunning: false));
            Assert.Equal(UsageText.ContextSpace.NotNow, UsageText.SpaceFor(r, replyRunning: true));
        }

        // Mid-reply the list isn't read, so the row doesn't open, open key or not.
        var busy = UsageText.ContextRows(PictureFacts(open: true, idle: false));
        Assert.False(busy.Single(r => r.Kind == ContextRowKind.Pictures).Expandable);
        Assert.DoesNotContain(busy, r => r.Kind == ContextRowKind.Picture);
        Assert.Equal("", UsageText.StopKeysFor(busy.Single(r => r.Kind == ContextRowKind.Pictures), true, anyOpen: false));
    }

    [Fact]
    public void ThePicturesWords_ArePinned()
    {
        var scope = new PruneScope(PruneTarget.Pictures, null);
        Assert.Equal("Prune the pictures in the older turns? About ~3.0k freed; the last 2 turns stay as they are.", UsageText.PruneQuestion(scope, 3_000, 2));
        Assert.Equal("(nothing to prune: no older turn holds a picture; the last 1 turn stays whole)", UsageText.NothingToPruneNotice(scope, 1));
        Assert.Equal("turn 1 · from you", UsageText.PictureDetail(Cat));
        Assert.Equal("turn 1 · from screenshot", UsageText.PictureDetail(Shot));
        Assert.Equal("turn 2 · from you · recent", UsageText.PictureDetail(Dog));
        Assert.Equal("from an MCP tool", UsageText.PictureDetail(Cat with { Turn = 0, Source = UsageText.McpPictureSource }));
        Assert.Equal("Take cat.png out of the conversation? About ~1.0k freed.", UsageText.TakeOutPictureQuestion("cat.png", 1_000));
        Assert.Equal("It becomes one line naming the file, which view_image can open again; nothing else changes.", UsageText.TakeOutPictureCaption);
        Assert.Equal("(cat.png taken out of the conversation)", UsageText.PictureTakenOutNotice("cat.png"));
        Assert.Equal("(that picture isn't in the conversation any more)", UsageText.PictureGoneNotice);
    }

    [Fact]
    public void PictureName_IsThePageOrTheFile_ElseWhatItIs()
    {
        static Microsoft.Extensions.AI.DataContent With(string key, string value) =>
            new(new byte[] { 1 }, "image/png") { AdditionalProperties = new() { [key] = value } };

        Assert.Equal("report.pdf p. 3", UsageText.PictureName(With(ConversationHistory.PdfPageKey, Path.Combine("docs", "report.pdf") + "#3")));
        Assert.Equal("cat.png", UsageText.PictureName(Png(Path.Combine("pics", "cat.png"))));
        Assert.Equal("photo1.jpg", UsageText.PictureName(With(ConversationHistory.CameraKey, Path.Combine("cam", "photo1.jpg"))));
        Assert.Equal("camera photo", UsageText.PictureName(With(ConversationHistory.CameraKey, "")));
        Assert.Equal("screenshot", UsageText.PictureName(With(ConversationHistory.ScreenKey, "")));
        Assert.Equal("files: chart", UsageText.PictureName(With(ConversationHistory.McpKey, "files: chart")));
        Assert.Equal("picture", UsageText.PictureName(Png()));
    }

    [Fact]
    public void UsagePictures_ReadsEachPictureWithItsTurnAndSource()
    {
        var carrier = new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, [new Microsoft.Extensions.AI.TextContent("pictures"), Png(), Png()])
        {
            AdditionalProperties = new() { [ConversationHistory.CarrierKey] = true, [ConversationHistory.SourceKey] = "screenshot" },
        };
        var pdf = new Microsoft.Extensions.AI.DataContent(new byte[] { 2 }, NeonSidekick.Files.PdfFile.MediaType) { AdditionalProperties = new() { [ConversationHistory.DocumentTextKey] = "text" } };
        var mcp = new Microsoft.Extensions.AI.DataContent(new byte[] { 3 }, "image/png") { AdditionalProperties = new() { [ConversationHistory.McpKey] = "files: chart" } };
        List<Microsoft.Extensions.AI.ChatMessage> list =
        [
            new(Microsoft.Extensions.AI.ChatRole.User, [new Microsoft.Extensions.AI.TextContent("one"), Png("cat.png"), pdf]),
            carrier,
            new(Microsoft.Extensions.AI.ChatRole.Assistant, "reply"),
            new(Microsoft.Extensions.AI.ChatRole.User, [new Microsoft.Extensions.AI.TextContent("two"), Png("dog.png")]),
            new(Microsoft.Extensions.AI.ChatRole.Tool, [mcp]),
        ];

        var pictures = ChatScreen.UsagePictures(list, [(0, 3, First), (3, 5, Second)], keepRecent: 1);

        Assert.Equal(
            [("cat.png", 1, (string?)null, false), ("picture", 1, "screenshot", false), ("picture", 1, "screenshot", false), ("dog.png", 2, null, true), ("files: chart", 2, UsageText.McpPictureSource, true)],
            pictures.Select(p => (p.Label, p.Turn, p.Source, p.Recent)));
        Assert.All(pictures, p => Assert.Equal(ConversationCompactor.PictureTokens, p.Tokens));
        Assert.Same(mcp, pictures[^1].Part);
    }

    private static List<ContextRow> UnderHistory(ContextFacts facts) =>
        UsageText.ContextRows(facts).SkipWhile(r => r.Kind != ContextRowKind.History).Skip(1)
            .TakeWhile(r => r.Kind is ContextRowKind.HistoryPart or ContextRowKind.HistoryTool or ContextRowKind.HistoryTurn).ToList();

    [Fact]
    public void History_Closed_ShowsNoParts_ButOpens()
    {
        var rows = UsageText.ContextRows(HistoryFacts(open: false));
        var history = rows.Single(r => r.Kind == ContextRowKind.History);
        Assert.True(history.Expandable);
        Assert.False(history.Expanded);
        Assert.Empty(UnderHistory(HistoryFacts(open: false)));
        Assert.Equal(UsageText.KeyCompact + " · " + UsageText.KeyExpand, UsageText.StopKeysFor(history, false, anyOpen: false));
        Assert.Equal(UsageText.ContextSpace.Compact, UsageText.SpaceFor(history, replyRunning: false));
        Assert.Equal(UsageText.ContextSpace.Compact, UsageText.SpaceFor(history, replyRunning: true));   // a yes waits for the reply's end
    }

    [Fact]
    public void History_Open_ToolCallsAndResultsClosedAndExpandable_NoToolRows()
    {
        var under = UnderHistory(HistoryFacts());
        Assert.Equal([UsageText.MessagesLabel, UsageText.ToolCallsLabel, UsageText.ToolResultsLabel, UsageText.TurnsLabel],
            under.Select(r => r.Label));
        foreach (var part in under.Where(r => r.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults))
        {
            Assert.True(part.Expandable);
            Assert.False(part.Expanded);
        }
    }

    [Fact]
    public void ToolCalls_Open_ListsTheCallTools_SummingToToolCalls()
    {
        var facts = HistoryFacts(callsOpen: true);
        var under = UnderHistory(facts);
        Assert.Equal([UsageText.MessagesLabel, UsageText.ToolCallsLabel, "web_fetch", "read_file", UsageText.ToolResultsLabel, UsageText.TurnsLabel],
            under.Select(r => r.Label));
        var calls = under.Single(r => r.Part == HistoryPartKind.ToolCalls);
        Assert.True(calls.Expanded);
        var tools = under.Where(r => r.Kind == ContextRowKind.HistoryTool).ToList();
        Assert.All(tools, r => Assert.Equal(UsageText.ToolCallsLabel, r.Parent));
        Assert.Equal(calls.Tokens, tools.Sum(r => r.Tokens));
        Assert.Contains("3 calls", tools[0].Note, StringComparison.Ordinal);
        Assert.Equal("web_fetch", tools[0].HistoryToolName);
    }

    [Fact]
    public void History_Open_ListsTheParts_TheToolsLargestFirst_SummingExactly()
    {
        var facts = HistoryFacts(resultsOpen: true);
        var history = UsageText.ContextRows(facts).Single(r => r.Kind == ContextRowKind.History);
        var under = UnderHistory(facts);
        Assert.Equal([UsageText.MessagesLabel, UsageText.ToolCallsLabel, UsageText.ToolResultsLabel, "web_fetch", "read_file", UsageText.TurnsLabel],
            under.Select(r => r.Label));

        var parts = under.Where(r => r.Kind == ContextRowKind.HistoryPart && r.Part is not HistoryPartKind.Turns).ToList();
        Assert.Equal(history.Tokens, parts.Sum(r => r.Tokens));
        var results = parts.Single(r => r.Part == HistoryPartKind.ToolResults);
        Assert.Equal(results.Tokens, under.Where(r => r.Kind == ContextRowKind.HistoryTool).Sum(r => r.Tokens));
        Assert.All(under.Where(r => r.Kind == ContextRowKind.HistoryTool), r => Assert.Equal(UsageText.ToolResultsLabel, r.Parent));
        Assert.DoesNotContain(under, r => r.Part == HistoryPartKind.Documents);
    }

    [Fact]
    public void History_OddCounts_StillSumExactly_AndDocumentsShowWhenThere()
    {
        var facts = HistoryFacts(documents: 1_003) with { History = new ConversationCompactor.TokenEstimate(8_001, 403, 4_002, 1_003, 0, 0) };
        var history = UsageText.ContextRows(facts).Single(r => r.Kind == ContextRowKind.History);
        var parts = UnderHistory(facts).Where(r => r.Kind == ContextRowKind.HistoryPart && r.Part is not HistoryPartKind.Turns).ToList();
        Assert.Contains(parts, r => r.Part == HistoryPartKind.Documents);
        Assert.Equal(history.Tokens, parts.Sum(r => r.Tokens));
    }

    /// <summary>
    /// The turns add up to History, the largest marked, the summary's row dim; the opening pair joins the first row (2026-12-02, the user's call:
    /// its "before the first turn" row went).
    /// </summary>
    [Fact]
    public void Turns_SumToHistory_TheLargestMarked_TheSummaryRowDim_TheOpeningInTheFirst()
    {
        var summary = new ContextTurn(null, 200);
        var facts = HistoryFacts(turnsOpen: true, turns: [summary, new ContextTurn(First, 1_800), new ContextTurn(Second, 900)], opening: true);
        var history = UsageText.ContextRows(facts).Single(r => r.Kind == ContextRowKind.History);
        var turns = UnderHistory(facts).Where(r => r.Kind == ContextRowKind.HistoryTurn).ToList();
        Assert.Equal(3, turns.Count);
        Assert.Equal(UsageText.SummaryTurnLabel, turns[0].Label);
        Assert.True(turns[0].Off);
        Assert.Null(turns[0].RewindBack);
        Assert.True(turns[0].Tokens > 200);   // the opening joined it
        Assert.StartsWith("#1 ", turns[1].Label, StringComparison.Ordinal);
        Assert.Equal(2, turns[1].RewindBack);   // turn 1 of 2: two back
        Assert.Equal(1, turns[2].RewindBack);
        Assert.EndsWith(UsageText.LargestNote, turns[1].Note, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.LargestNote, turns[2].Note, StringComparison.Ordinal);
        Assert.Equal(history.Tokens, turns.Sum(r => r.Tokens));
        Assert.Equal(UsageText.KeyRewind, UsageText.StopKeysFor(turns[1], false, anyOpen: false));
        Assert.Equal("", UsageText.StopKeysFor(turns[0], false, anyOpen: false));
    }

    [Fact]
    public void Turns_WithNoOpening_TheLastTurnTakesTheRounding()
    {
        var facts = HistoryFacts(turnsOpen: true, turns: [new ContextTurn(First, 1_000), new ContextTurn(Second, 1_000)]);
        var history = UsageText.ContextRows(facts).Single(r => r.Kind == ContextRowKind.History);
        var turns = UnderHistory(facts).Where(r => r.Kind == ContextRowKind.HistoryTurn).ToList();
        Assert.Equal(2, turns.Count);
        Assert.Equal(history.Tokens, turns.Sum(r => r.Tokens));
    }

    [Fact]
    public void MidReply_NoToolsOrTurns_AndResultsSayByToolAfterTheReply()
    {
        var facts = HistoryFacts(callsOpen: true, resultsOpen: true) with { HistoryTools = null, HistoryCallTools = null, HistoryTurns = null };
        var under = UnderHistory(facts);
        Assert.DoesNotContain(under, r => r.Kind == ContextRowKind.HistoryTool || r.Part == HistoryPartKind.Turns);
        foreach (var part in under.Where(r => r.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults))
        {
            Assert.Contains(UsageText.ByToolAfterReplyNote, part.Note, StringComparison.Ordinal);
            Assert.False(part.Expandable);
            Assert.Equal("", UsageText.StopKeysFor(part, true, anyOpen: false));
            Assert.Equal(UsageText.KeyPrune, UsageText.StopKeysFor(part, false, anyOpen: false));
        }
    }

    [Fact]
    public void EmptyToolLists_AreNotExpandable()
    {
        var under = UnderHistory(HistoryFacts(callsOpen: true, resultsOpen: true, tools: [], callTools: []));
        Assert.DoesNotContain(under, r => r.Kind == ContextRowKind.HistoryTool);
        Assert.All(under.Where(r => r.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults), r => Assert.False(r.Expandable));
    }

    [Fact]
    public void HistoryFromTheCountAlone_IsNotExpandable_AndSpaceCompacts()
    {
        var history = UsageText.ContextRows(UsageContextTests.Facts(Window, running: true)).Single(r => r.Kind == ContextRowKind.History);
        Assert.False(history.Expandable);
        Assert.Equal(UsageText.KeyCompact, UsageText.StopKeysFor(history, true, anyOpen: false));
    }

    [Fact]
    public void ThePruneRows_SpaceAndTheirHints()
    {
        var under = UnderHistory(HistoryFacts(callsOpen: true));
        foreach (var row in under.Where(r => r.Part is HistoryPartKind.ToolCalls or HistoryPartKind.ToolResults || r.Kind == ContextRowKind.HistoryTool))
        {
            Assert.Equal(UsageText.ContextSpace.Prune, UsageText.SpaceFor(row, replyRunning: false));
            Assert.Equal(UsageText.ContextSpace.NotNow, UsageText.SpaceFor(row, replyRunning: true));
        }

        string Keys(ContextRow row, bool running) => UsageText.StopKeysFor(row, running, anyOpen: false);
        var calls = under.Single(r => r.Part == HistoryPartKind.ToolCalls);
        var results = under.Single(r => r.Part == HistoryPartKind.ToolResults);
        var tool = under.First(r => r.Kind == ContextRowKind.HistoryTool);
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyCollapse, Keys(calls, false));
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyExpand, Keys(results, false));
        Assert.Equal(UsageText.KeyPrune + " · " + UsageText.KeyCollapse, Keys(tool, false));
        Assert.Equal(UsageText.KeyCollapse, Keys(calls, true));
        Assert.Equal(UsageText.KeyExpand, Keys(results, true));
        Assert.Equal(UsageText.KeyCollapse, Keys(tool, true));

        var messages = under.Single(r => r.Part == HistoryPartKind.Messages);
        Assert.Equal(UsageText.ContextSpace.None, UsageText.SpaceFor(messages, replyRunning: false));
        Assert.Equal("", UsageText.StopKeysFor(messages, false, anyOpen: false));
    }

    [Fact]
    public void ThePrunesWords_ArePinned()
    {
        // Each row's scope (2026-11-30, Item #9).
        var runResults = new PruneScope(PruneTarget.Results, "run_command");
        var allResults = new PruneScope(PruneTarget.Results, null);
        var fetchArguments = new PruneScope(PruneTarget.Arguments, "web_fetch");
        var allArguments = new PruneScope(PruneTarget.Arguments, null);
        var noCall = new PruneScope(PruneTarget.Results, "");
        Assert.Equal("Prune run_command's results in the older turns? About ~1.2k freed; the last 2 turns stay as they are.", UsageText.PruneQuestion(runResults, 1_200, 2));
        Assert.Equal("Prune every tool's results in the older turns? About ~500 freed; the last 1 turn stays as it is.", UsageText.PruneQuestion(allResults, 500, 1));
        Assert.Equal("Prune web_fetch's long arguments in the older turns? About ~1.9k freed; the last 2 turns stay as they are.", UsageText.PruneQuestion(fetchArguments, 1_900, 2));
        Assert.Equal("Prune every tool's long arguments in the older turns? About ~1.9k freed; the last 2 turns stay as they are.", UsageText.PruneQuestion(allArguments, 1_900, 2));
        Assert.Equal("results with no call", UsageText.PruneScopeWords(noCall));
        Assert.Equal("Only these become one-line stubs; nothing else is pruned or summarized.", UsageText.PruneCaption);
        Assert.Equal("(nothing to prune: no older turn holds a bulky result from run_command; the last 2 turns stay whole)", UsageText.NothingToPruneNotice(runResults, 2));
        Assert.Equal("(nothing to prune: no older turn holds a bulky result; the last 2 turns stay whole)", UsageText.NothingToPruneNotice(allResults, 2));
        Assert.Equal("(nothing to prune: no older turn holds a long argument from web_fetch; the last 1 turn stays whole)", UsageText.NothingToPruneNotice(fetchArguments, 1));
        Assert.Equal("(nothing to prune: no older turn holds a long argument; the last 2 turns stay whole)", UsageText.NothingToPruneNotice(allArguments, 2));
        Assert.Equal("(nothing to prune: no older turn holds a bulky result with no call; the last 2 turns stay whole)", UsageText.NothingToPruneNotice(noCall, 2));
        Assert.Equal("(nothing to prune: loaded skills are kept while Skill compact mode is protected)", UsageText.PruneSkillsKeptNotice);
        Assert.Equal("It runs as LLM compact mode says: summary.", UsageText.CompactModeCaption(CompactMode.Summary));
        Assert.Equal("Space = compact", UsageText.KeyCompact);
        Assert.Equal("Space = unpin", UsageText.KeyUnpin);
    }

    private static List<string> Drawn(Spectre.Console.Rendering.IRenderable content, int width)
    {
        using var console = new TestConsole();
        console.Profile.Width = width;
        console.Write(content);
        return [.. console.Output.Split('\n')];
    }
}
