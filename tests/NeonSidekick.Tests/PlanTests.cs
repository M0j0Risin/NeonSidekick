using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Memory;
using NeonSidekick.Plans;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>Plan mode's pure parts and its tool (2026-09-26): the file name, the file, the allow-list, the state and <c>present_plan</c>.</summary>
public class PlanTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly WorkingDirectory _files;
    private readonly PlanSession _session = new();
    private readonly List<PlanPresentation> _presented = new();
    private PlanVerdict _verdict = new(PlanChoice.Refine);
    private readonly PresentPlanTool _tool;

    public PlanTests()
    {
        _files = new WorkingDirectory(() => _dir, _time);
        _tool = new PresentPlanTool(_session, _files, _time, (plan, _) =>
        {
            _presented.Add(plan);
            return Task.FromResult(_verdict);
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static AIFunctionArguments Args(string? title, string? markdown, string? name = null)
    {
        var args = new Dictionary<string, object?>();
        if (title is not null)
        {
            args[PresentPlanTool.TitleArgument] = title;
        }

        if (markdown is not null)
        {
            args[PresentPlanTool.MarkdownArgument] = markdown;
        }

        if (name is not null)
        {
            args[PresentPlanTool.NameArgument] = name;
        }

        return new AIFunctionArguments(args);
    }

    private string Read(string relative) => File.ReadAllText(Path.Combine(_dir, relative.Replace('/', Path.DirectorySeparatorChar)));

    private const string Plan = "# Contributing guide\n\n## Goal\nA guide.\n\n## Steps\n- [ ] Write it\n";

    // ── PlanSlug ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Add a CONTRIBUTING guide", "add-a-contributing-guide")]
    [InlineData("  add--contributing__guide!! ", "add-contributing-guide")]
    [InlineData("Café résumé naïve", "cafe-resume-naive")]
    [InlineData("v2.0 → v3.0 migration", "v2-0-v3-0-migration")]
    [InlineData("日本語", "plan")]
    [InlineData("", "plan")]
    [InlineData(null, "plan")]
    [InlineData("CON", "con-plan")]
    [InlineData("lpt1", "lpt1-plan")]
    public void Slug_IsKebabCase(string? text, string expected) => Assert.Equal(expected, PlanSlug.From(text));

    [Fact]
    public void Slug_IsCutBackToAWord_WithinTheCap()
    {
        string slug = PlanSlug.From(string.Join(' ', Enumerable.Repeat("migrate", 20)));

        Assert.True(slug.Length <= PlanSlug.MaxLength);
        Assert.False(slug.EndsWith('-'));
        Assert.EndsWith("migrate", slug);
    }

    [Fact]
    public void Slug_OneLongWord_IsCutAtTheCap()
    {
        Assert.Equal(new string('a', PlanSlug.MaxLength), PlanSlug.From(new string('a', 100)));
    }

    [Fact]
    public void Choose_NumbersPastTakenNames()
    {
        var taken = new HashSet<string> { ".neon/plans/x.md", ".neon/plans/x-2.md" };

        Assert.Equal(".neon/plans/x-3.md", PlanSlug.Choose("x", taken.Contains, "stamp"));
        Assert.Equal(".neon/plans/y.md", PlanSlug.Choose("y", taken.Contains, "stamp"));
        Assert.Equal(".neon/plans/z-stamp.md", PlanSlug.Choose("z", _ => true, "stamp"));
    }

    // ── PlanDocument ────────────────────────────────────────────────────────

    private static readonly DateTimeOffset T0 = new(2026, 9, 26, 10, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Render_HeaderThenBody_AndParsesBack()
    {
        var header = new PlanHeader(PlanStatus.Draft, 2, T0, T0.AddMinutes(5), "Add a \"guide\"\nplease");

        string text = PlanDocument.Render(header, "Guide", Plan);

        Assert.StartsWith("---\nstatus: draft\nrevision: 2\ncreated: 2026-09-26T10:00:00+01:00\nupdated: 2026-09-26T10:05:00+01:00\nrequirement: \"Add a \\\"guide\\\" please\"\n---\n\n# Contributing guide\n", text);
        Assert.EndsWith("- [ ] Write it\n", text);
        var back = PlanDocument.TryParse(text);
        Assert.Equal(header with { Requirement = "Add a \"guide\" please" }, back);
    }

    [Fact]
    public void Render_StripsTheModelsOwnFrontMatter_AndAddsATitleWhenTheBodyHasNone()
    {
        string text = PlanDocument.Render(new PlanHeader(PlanStatus.Draft, 1, T0, T0, "r"), "My plan", "---\nfoo: bar\n---\r\nJust steps.\r\n");

        Assert.Contains("---\n\n# My plan\n\nJust steps.\n", text);
        Assert.DoesNotContain("foo: bar", text);
        Assert.Equal("# My plan\n\nJust steps.", PlanDocument.Body(text));
    }

    [Fact]
    public void WithStatus_RewritesTheHeaderAlone()
    {
        string text = PlanDocument.Render(new PlanHeader(PlanStatus.Draft, 3, T0, T0, "r"), "T", Plan);

        string approved = PlanDocument.WithStatus(text, PlanStatus.Approved, T0.AddHours(1), "ignored");

        Assert.Equal(PlanDocument.Body(text), PlanDocument.Body(approved));
        Assert.Equal(new PlanHeader(PlanStatus.Approved, 3, T0, T0.AddHours(1), "r"), PlanDocument.TryParse(approved));
    }

    [Fact]
    public void WithStatus_OnAHandEditedFileWithoutAHeader_AddsOne()
    {
        string approved = PlanDocument.WithStatus("# Mine\n", PlanStatus.Cancelled, T0, "req");

        Assert.Equal(PlanStatus.Cancelled, PlanDocument.TryParse(approved)!.Status);
        Assert.Contains("\nstatus: canceled\n", approved);
        // Written "cancelled" until 2026-10-14: an older file still reads.
        Assert.Equal(PlanStatus.Cancelled, PlanDocument.TryParse(approved.Replace("status: canceled", "status: cancelled", StringComparison.Ordinal))!.Status);
        Assert.EndsWith("\n# Mine\n", approved);
        Assert.Null(PlanDocument.TryParse("# no header"));
        Assert.Null(PlanDocument.TryParse("---\nstatus: sideways\n---\n"));
    }

    // ── PlanTools ───────────────────────────────────────────────────────────

    /// <summary>Every tool class the app ships, by its <c>ToolName</c>: the MCP wrapper aside (its names are the servers'), present_plan (plan mode's own), present_audit (the code audit's own, 2026-10-18) and finish_step (a Ralph pass's own, never offered in plan mode, later on 2026-10-18) and present_project_notes (/code init's own, refused in plan mode, 2026-11-23).</summary>
    private static IReadOnlyList<string> EveryToolName() =>
        typeof(SaveMemoryTool).Assembly.GetTypes()
            .Where(t => typeof(AIFunction).IsAssignableFrom(t) && !t.IsAbstract)
            .Select(t => t.GetField("ToolName", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue() as string)
            .OfType<string>()
            .Where(name => name != PresentPlanTool.ToolName && name != PresentAuditTool.ToolName && name != FinishStepTool.ToolName && name != PresentProjectNotesTool.ToolName)
            .ToList();

    [Fact]
    public void EveryTool_IsClassifiedExactlyOnce()
    {
        var names = EveryToolName();

        Assert.True(names.Count > 50, string.Join(", ", names));
        int Lists(string name) => (PlanTools.ReadOnly.Contains(name) ? 1 : 0) + (PlanTools.Mutating.Contains(name) ? 1 : 0) + (PlanTools.ReadForms.Contains(name) ? 1 : 0);
        Assert.All(names, name => Assert.True(Lists(name) == 1, $"{name}: add it to one of PlanTools.ReadOnly, PlanTools.ReadForms or PlanTools.Mutating"));
        Assert.Empty(PlanTools.ReadOnly.Concat(PlanTools.Mutating).Concat(PlanTools.ReadForms).Except(names));
    }

    private static FunctionCallContent Call(string name, params (string Key, object? Value)[] arguments) =>
        new("c1", name, arguments.ToDictionary(a => a.Key, a => a.Value));

    [Fact]
    public void TheReadForms_AreClassedByTheCall_TheirListFormAReadAndTheRestAChange()
    {
        Assert.Equal([GitBranchTool.ToolName, GitStashTool.ToolName, GitTagTool.ToolName, MonitorSetupTool.ToolName], PlanTools.ReadForms.Order(StringComparer.Ordinal));

        Assert.True(PlanTools.Allowed(Call(GitTagTool.ToolName)));
        Assert.True(PlanTools.Allowed(Call(GitTagTool.ToolName, ("name", "  "), ("path", "sub"))));
        Assert.False(PlanTools.Allowed(Call(GitTagTool.ToolName, ("name", "v1"))));
        Assert.True(PlanTools.Allowed(Call(GitBranchTool.ToolName, ("action", " LIST "))));
        Assert.True(PlanTools.Allowed(Call(GitStashTool.ToolName, ("action", JsonDocument.Parse("\"list\"").RootElement.Clone()))));
        Assert.False(PlanTools.Allowed(Call(GitBranchTool.ToolName, ("action", "create"), ("name", "x"))));
        Assert.False(PlanTools.Allowed(Call(GitStashTool.ToolName, ("action", "pop"))));
        Assert.False(PlanTools.Allowed(Call(GitStashTool.ToolName)));   // no action: not the list form
        Assert.True(PlanTools.Allowed(Call("read_file", ("path", "a"))));
        Assert.False(PlanTools.Allowed(Call("write_file", ("path", "a"))));

        // By name alone they are not read-only (the advisors' list), but plan mode offers them.
        Assert.All(PlanTools.ReadForms, name => Assert.False(PlanTools.Allowed(name)));
        Assert.All(PlanTools.ReadForms, name => Assert.True(PlanTools.Offered(name)));

        // /rewind's list: a list isn't a change, a tag is.
        Assert.False(ConversationRewind.Changes(Call(GitTagTool.ToolName), null));
        Assert.True(ConversationRewind.Changes(Call(GitTagTool.ToolName, ("name", "v1")), null));
    }

    [Fact]
    public async Task AListOnlyTwin_RefusesItsOtherForms_AndRunsItsListForm_WhileTheFullToolRefusesNothing()
    {
        var git = new NeonSidekick.Git.GitAccess(_files, _time);
        var full = new GitBranchTool(git, () => new NeonSidekick.Settings.AppSettingsData());
        var twin = full.AsListOnly();

        Assert.Equal(full.Name, twin.Name);
        Assert.Equal(full.JsonSchema.GetRawText(), twin.JsonSchema.GetRawText());
        Assert.Same(twin, ((IListOnlyTwin)twin).AsListOnly());
        Assert.EndsWith(" " + PlanText.ListOnlyNote, twin.Description, StringComparison.Ordinal);
        Assert.DoesNotContain(PlanText.ListOnlyNote, full.Description, StringComparison.Ordinal);

        var create = new AIFunctionArguments(new Dictionary<string, object?> { ["action"] = "create", ["name"] = "x" });
        string refusal = PlanText.ListOnlyRefusal(GitBranchTool.ToolName, PlanText.ActionListForm);
        Assert.Equal(refusal, ((IListOnlyTwin)twin).Refusal(create));
        Assert.Equal(refusal, await twin.InvokeAsync(create));
        Assert.Null(full.Refusal(create));
        var list = new AIFunctionArguments(new Dictionary<string, object?> { ["action"] = "list" });
        Assert.Null(((IListOnlyTwin)twin).Refusal(list));
        Assert.NotEqual(refusal, await twin.InvokeAsync(list));   // it ran (no repository here: git's own answer)

        var tag = new GitTagTool(git, () => new NeonSidekick.Settings.AppSettingsData()).AsListOnly();
        Assert.Equal(PlanText.ListOnlyRefusal(GitTagTool.ToolName, PlanText.TagListForm), ((IListOnlyTwin)tag).Refusal(new Dictionary<string, object?> { ["name"] = "v1" }));
        var stash = new GitStashTool(git, () => new NeonSidekick.Settings.AppSettingsData()).AsListOnly();
        Assert.Equal(PlanText.ListOnlyRefusal(GitStashTool.ToolName, PlanText.ActionListForm), ((IListOnlyTwin)stash).Refusal(new Dictionary<string, object?> { ["action"] = "push" }));
    }

    [Fact]
    public void Widen_AddsWhatPlanModeDrops_ToTheToolsList()
    {
        var read = new StubTool("read_file");
        var write = new StubTool("write_file");
        var mcp = new StubTool("srv__read_file");

        var widened = PlanTools.Widen(new HashSet<string> { "zip" }, [read, write, new StubTool(GitTagTool.ToolName), new StubTool(GitCommitTool.ToolName)], null, [mcp]);

        Assert.Equal([GitCommitTool.ToolName, "srv__read_file", "write_file", "zip"], widened.Order(StringComparer.Ordinal));   // gitlib_tag stays, as its twin
    }

    [Fact]
    public void PrepareTurn_InPlanMode_OffersTheReadOnlyToolsAndPresentPlan_WithTheDirective()
    {
        var assistant = new Assistant(new FakeChatClient(), new ConversationHistory(""), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)));
        var memory = new MemoryStore(_dir);
        string home = Path.Combine(_dir, "profile");
        var fileTools = ChatScreen.FileTools(_files, () => true, _ => { }, () => new());
        _session.Enter("Add a guide");

        ChatScreen.PrepareTurn(assistant, memory, ChatScreen.MemoryTools(memory), ChatScreen.ClockTools(_time), new PersonaFile(home), new OperataFile(home), new VocaliaFile(home), memoryEnabled: true, speechOutput: false, fileTools: fileTools, filesEnabled: true, plan: _session.Turn(_tool));

        var names = assistant.Tools.Select(t => t.Name).ToList();
        Assert.Equal(PresentPlanTool.ToolName, names[^1]);
        Assert.Contains("read_file", names);
        Assert.Contains("recall_memory", names);
        Assert.DoesNotContain("write_file", names);
        Assert.DoesNotContain("delete", names);
        Assert.DoesNotContain("save_memory", names);
        Assert.All(names.Where(n => n != PresentPlanTool.ToolName), n => Assert.Contains(n, PlanTools.ReadOnly));
        Assert.Contains(PlanText.Directive("Add a guide", null, 0), assistant.History.SystemPrompt);

        // Plan mode off: the same call offers everything again, no directive.
        _session.Exit();
        ChatScreen.PrepareTurn(assistant, memory, ChatScreen.MemoryTools(memory), ChatScreen.ClockTools(_time), new PersonaFile(home), new OperataFile(home), new VocaliaFile(home), memoryEnabled: true, speechOutput: false, fileTools: fileTools, filesEnabled: true, plan: _session.Turn(_tool));
        Assert.Contains("write_file", assistant.Tools.Select(t => t.Name));
        Assert.DoesNotContain(PresentPlanTool.ToolName, assistant.Tools.Select(t => t.Name));
        Assert.DoesNotContain("PLAN MODE", assistant.History.SystemPrompt);
    }

    [Fact]
    public void Directive_RidesUnderACustomOperata_AheadOfTheVoice()
    {
        string prompt = Assistant.SystemPrompt(true, null, operatingRules: "My rules.", voiceDirective: "Speak.", plan: "PLAN MODE is on.");

        Assert.EndsWith("My rules.\n\nPLAN MODE is on.\n\nSpeak.", prompt);
    }

    // ── PlanSession and the stored copy ─────────────────────────────────────

    [Fact]
    public void Session_RoundTripsThroughTheStoredHistory_ApprovalNever()
    {
        _session.Enter("  Add a guide ");
        _session.Presented(".neon/plans/g.md", "Guide", 2, T0);
        _session.Approve(fresh: true);

        string json = SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hi")], _session.ToStored());
        var messages = SessionHistory.FromJson(json, out var stored);
        var back = new PlanSession();
        back.Restore(stored);

        Assert.Single(messages);
        Assert.True(back.Active);
        Assert.Equal("Add a guide", back.Requirement);
        Assert.Equal(".neon/plans/g.md", back.Path);
        Assert.Equal(2, back.Revision);
        Assert.Equal(T0, back.Created);
        Assert.Null(back.Approved);
    }

    [Fact]
    public void Session_Off_StoresNothing_AndARowWithoutPlanReadsAsOff()
    {
        string json = SessionHistory.ToJson([new ChatMessage(ChatRole.User, "hi")], _session.ToStored());

        Assert.DoesNotContain("Plan", json);
        SessionHistory.FromJson(json, out var stored);
        Assert.Null(stored);
        _session.Enter("x");
        _session.Restore(stored);
        Assert.False(_session.Active);
    }

    [Theory]
    [InlineData("", false, "Usage")]
    [InlineData("", true, "Show")]
    [InlineData("show", true, "Show")]
    [InlineData("Approve", true, "Approve")]
    [InlineData("approve  --fresh", true, "ApproveFresh")]
    [InlineData("--fresh approve", true, "ApproveFresh")]
    [InlineData("cancel", true, "Cancel")]
    [InlineData("cancel the old one", true, "Detail")]
    [InlineData("approve", false, "NotPlanning")]
    [InlineData("cancel", false, "NotPlanning")]
    [InlineData("add a guide", false, "Enter")]
    [InlineData("show me the code", false, "Enter")]
    // /plan gaps (2026-10-13): alone or with one word, the open rule; several words stay detail or a requirement.
    [InlineData("gaps", true, "CloseGaps")]
    [InlineData("GAPS Advisor", true, "CloseGaps")]
    [InlineData("gaps any", true, "CloseGaps")]
    [InlineData("gaps model", true, "CloseGaps")]
    [InlineData("gaps advsior", true, "UnknownReviewer")]
    [InlineData("gaps in the error handling need covering", true, "Detail")]
    [InlineData("gaps", false, "NotPlanning")]
    [InlineData("gaps model", false, "NotPlanning")]
    [InlineData("gaps in the error handling", false, "Enter")]
    // A pass count (2026-10-17, the user's ask): alone or beside a reviewer, either order; out of range is its own error.
    [InlineData("gaps 3", true, "CloseGaps")]
    [InlineData("gaps advisor 3", true, "CloseGaps")]
    [InlineData("gaps 3 advisor", true, "CloseGaps")]
    [InlineData("gaps 0", true, "CloseGaps")]
    [InlineData("gaps 101", true, "BadGapPasses")]
    [InlineData("gaps -1", true, "BadGapPasses")]
    [InlineData("gaps advisor 101", true, "BadGapPasses")]
    [InlineData("gaps advisor any", true, "Detail")]
    [InlineData("gaps 3 4", true, "Detail")]
    [InlineData("gaps advisor 3", false, "NotPlanning")]
    [InlineData("gaps 3 4", false, "Enter")]
    // The confirm reviewer, /plan chat and /plan ready (2026-10-17).
    [InlineData("gaps confirm", true, "CloseGaps")]
    [InlineData("gaps confirm 3", true, "CloseGaps")]
    [InlineData("chat", false, "Chat")]
    [InlineData(" CHAT ", true, "Chat")]
    [InlineData("chat with the vendor about it", false, "Enter")]
    [InlineData("chat with the vendor about it", true, "Detail")]
    [InlineData("ready", true, "Ready")]
    [InlineData("ready", false, "NotPlanning")]
    [InlineData("ready now please", true, "Detail")]
    // /plan edit and /plan template (2026-10-20): in or out of plan mode; edit's name is resolved (and fallen back) by the handler.
    [InlineData("edit", false, "ListEdit")]
    [InlineData(" EDIT ", true, "ListEdit")]
    [InlineData("edit my-plan", false, "Edit")]
    [InlineData("edit my-plan", true, "Edit")]
    [InlineData("edit the steps to add tests", true, "Edit")]
    [InlineData("template", false, "Template")]
    [InlineData("Template", true, "Template")]
    [InlineData("template for the release notes", false, "Enter")]
    [InlineData("template for the release notes", true, "Detail")]
    [InlineData("gaps resume", true, "ResumeGaps")]   // 2026-11-17
    [InlineData("gaps resume", false, "NotPlanning")]
    public void ParsePlanArgs_SubcommandsOnlyWhole(string args, bool planning, string expected) =>
        Assert.Equal(expected, ChatScreen.ParsePlanArgs(args, planning).ToString());

    // ── /plan template, the reserved name, /plan's completion (2026-10-20) ──

    [Fact]
    public void Template_IsWritten_Overwritten_AndFitsTheLoopsRules()
    {
        Assert.Null(PlanFiles.WriteTemplate(_files));
        File.WriteAllText(Path.Combine(_dir, ".neon", "plans", "plan-template.md"), "scribbled over");

        Assert.Null(PlanFiles.WriteTemplate(_files));   // an existing copy replaced (the user's ask)

        string text = Read(PlanFiles.TemplatePath);
        Assert.Equal(PlanFiles.TemplateText(), text);
        var header = PlanDocument.TryParse(text);
        Assert.NotNull(header);
        Assert.Equal(PlanStatus.Draft, header.Status);
        Assert.False(string.IsNullOrWhiteSpace(header.Verify));
        Assert.False(string.IsNullOrWhiteSpace(header.Final));
        string body = PlanDocument.Body(text);
        var steps = PlanSteps.Parse(body);
        Assert.True(steps.Count >= 3);
        Assert.All(steps, step => Assert.False(string.IsNullOrWhiteSpace(step.DoneWhen)));
        Assert.Contains(steps, step => step.Children.Count > 0);
        // The by-hand example (2026-10-21): a leaf, counted, never a problem.
        Assert.Contains(steps, step => step.ByHand && step.IsLeaf);
        Assert.Equal(1, PlanFit.ByHandSteps(body));
        Assert.Empty(PlanFit.Problems(body, new PlanChecks(header.Verify, header.Final), reviewed: false, RalphText.InlineLimit(128_000 * 4)));
        Assert.True(text.Length < 20_000);   // PlanSizeLine's ceiling
    }

    [Fact]
    public void Template_IsLeftOutOfTheList_AndResolve_UnlessAsked_AndNoNewPlanTakesItsName()
    {
        Assert.Null(PlanFiles.WriteTemplate(_files));
        File.WriteAllText(Path.Combine(_dir, ".neon", "plans", "other.md"), Plan);

        Assert.Equal(["other"], PlanFiles.List(_files).Select(p => p.Name));
        Assert.Equal(["other", PlanFiles.TemplateName], PlanFiles.List(_files, includeTemplate: true).Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Null(PlanFiles.Resolve(_files, PlanFiles.TemplateName));
        Assert.Null(PlanFiles.Resolve(_files, "Plan-Template.md"));   // case aside
        Assert.Equal(PlanFiles.TemplatePath, PlanFiles.Resolve(_files, PlanFiles.TemplateName, includeTemplate: true));
        Assert.True(PlanFiles.IsTemplate(".neon/plans/PLAN-TEMPLATE.md"));
        Assert.False(PlanFiles.IsTemplate(".neon/plans/plan-template-2.md"));

        var (saved, error) = PlanFiles.Save(new PlanSession(), _files, _time, "Plan template", Plan, null);
        Assert.Null(error);
        Assert.Equal(PlanSlug.Folder + "/plan-template-2.md", saved!.Path);
    }

    [Fact]
    public void PlanVerbs_ListOnlyWhatRunsNow()
    {
        static IEnumerable<string> Words(ChatScreen.PlanCompletionState state) =>
            ChatScreen.PlanVerbsFor(ChatScreen.PlanVerbs, state).Select(v => v.Text);

        var nothing = new ChatScreen.PlanCompletionState(Presented: false, DraftReply: false, HasRequirement: true, Web: false);
        Assert.Equal(["cancel", "open", "edit", "template", "chat", "ready", "show"], Words(nothing));

        var presented = nothing with { Presented = true };
        Assert.Equal(["approve", "approve --fresh", "approve --ralph", "cancel", "open", "edit", "template", "gaps", "chat", "ready", "show"], Words(presented));

        Assert.Contains("save", Words(nothing with { DraftReply = true }));
        Assert.DoesNotContain("ready", Words(nothing with { HasRequirement = false }));   // a /plan chat before its first message
        Assert.DoesNotContain("edit", Words(presented with { Web = true }));                // the page refuses it
        Assert.Equal(ChatScreen.PlanVerbs.Select(v => v.Text), Words(ChatScreen.PlanCompletionState.Unknown));
        Assert.Equal(["open", "edit", "template", "chat", "ralph"], ChatScreen.PlanVerbsFor(ChatScreen.PlanVerbsIdle, nothing).Select(v => v.Text));
    }

    [Fact]
    public void PlanCompletion_GapsReviewersWaitForAPresentation_AndEditListsTheTemplate_NotOnThePage()
    {
        IReadOnlyList<CompletionItem> Items(string argText, bool planning, ChatScreen.PlanCompletionState state) =>
            ChatScreen.ArgumentItems("/plan", argText, new ChatScreen.ArgumentSources(
                () => [], "default", [], _ => [], _ => new MentionResult(FileOutcome.Ok, [], false), _ => new MentionResult(FileOutcome.Ok, [], false),
                Planning: planning,
                Plans: () => [new CompletionItem("other", "")],
                PlanState: state,
                EditPlans: () => [new CompletionItem("other", ""), new CompletionItem(PlanFiles.TemplateName, "")]));

        var nothing = new ChatScreen.PlanCompletionState(false, false, true, false);
        var presented = nothing with { Presented = true };
        Assert.Empty(Items("gaps ", planning: true, nothing));
        Assert.Equal(ChatScreen.PlanGapsReviewers.Select(r => r.Text), Items("gaps ", planning: true, presented).Select(i => i.Text));
        // gaps resume only while a review is paused (2026-11-17).
        Assert.Equal([.. ChatScreen.PlanGapsReviewers.Select(r => r.Text), "gaps resume"], Items("gaps ", planning: true, presented with { Paused = true }).Select(i => i.Text));
        Assert.Equal(["gaps resume"], Items("gaps r", planning: true, presented with { Paused = true }).Select(i => i.Text));
        Assert.DoesNotContain(Items("g", planning: true, nothing), i => i.Text.StartsWith("gaps", StringComparison.Ordinal));
        Assert.Equal(["edit other", "edit " + PlanFiles.TemplateName], Items("edit ", planning: false, nothing).Select(i => i.Text));
        Assert.Equal(["open --chat", "open other"], Items("open ", planning: false, nothing).Select(i => i.Text));   // the switch among the plans (2026-10-27)
        Assert.Equal(["open other --chat"], Items("open other ", planning: false, nothing).Select(i => i.Text));   // and after a plan's name
        Assert.Equal(["open --chat other"], Items("open --chat ", planning: false, nothing).Select(i => i.Text));
        Assert.Empty(Items("open other --chat", planning: false, nothing));
        // A longer name goes on completing past a shorter one it starts with (2026-12-23, the review series' #4), the switch first.
        IEnumerable<string> Open(string argText) => ChatScreen.ArgumentItems("/plan", argText, new ChatScreen.ArgumentSources(
            () => [], "default", [], _ => [], _ => new MentionResult(FileOutcome.Ok, [], false), _ => new MentionResult(FileOutcome.Ok, [], false),
            Plans: () => [new CompletionItem("my plan", ""), new CompletionItem("my plan two", "")])).Select(i => i.Text);
        Assert.Equal(["open my plan --chat", "open my plan two"], Open("open my plan "));
        Assert.Equal(["open my plan two"], Open("open my plan t"));
        Assert.Empty(Items("edit ", planning: false, nothing with { Web = true }));
    }

    [Theory]
    [InlineData("", "Ok", null, null, "")]
    [InlineData("advisor", "Ok", "Advisor", null, "")]
    [InlineData("ADVISOR 3", "Ok", "Advisor", 3, "")]
    [InlineData("3 any", "Ok", "Any", 3, "")]
    [InlineData(" 3 ", "Ok", null, 3, "")]
    [InlineData("0", "Ok", null, 0, "")]
    [InlineData("50", "Ok", null, 50, "")]
    [InlineData("100", "Ok", null, 100, "")]   // the most since 2026-10-21 (50 before)
    [InlineData("101", "OutOfRange", null, null, "101")]
    [InlineData("-1", "OutOfRange", null, null, "-1")]
    [InlineData("model 99999999999", "OutOfRange", null, null, "99999999999")]
    [InlineData("advsior", "Unknown", null, null, "advsior")]
    [InlineData("model any", "NotGaps", null, null, "")]
    [InlineData("3 4", "NotGaps", null, null, "")]
    [InlineData("model three", "NotGaps", null, null, "")]
    [InlineData("in the auth flow", "NotGaps", null, null, "")]
    [InlineData("confirm 3", "Ok", "Confirm", 3, "")]
    [InlineData("resume", "Resume", null, null, "")]   // 2026-11-17: only alone
    [InlineData(" RESUME ", "Resume", null, null, "")]
    [InlineData("resume 3", "NotGaps", null, null, "")]   // with a word beside it, plan detail as today
    public void ParseGapsArgs_ReadsAReviewerAndACount(string after, string expected, string? reviewer, int? passes, string word)
    {
        var outcome = PlanText.ParseGapsArgs(after, out var named, out int? count, out string fault);

        Assert.Equal(expected, outcome.ToString());
        Assert.Equal(reviewer, named?.ToString());
        Assert.Equal(passes, count);
        Assert.Equal(word, fault);
    }

    [Fact]
    public void TheDirective_AsksForDoneWhenLines_TheChecks_AndThePictures()
    {
        // 2026-10-18, the Ralph loop's groundwork: each step's check, verify/final only from the project, plain bullets outside Steps.
        Assert.Equal("a # title, then ## Goal, ## Context, ## Steps (as - [ ] checkbox list lines, never headings, which a Ralph loop runs one per pass; in order, each one change that a fresh conversation reading only this plan can make and check in one sitting: "
            + "split a big job into several steps, never one step with a plain list of its parts under it (indented - [ ] sub-steps, one level, are fine); "
            + "each with an indented Done when: line saying how to tell it is done, a command to run where one can tell, one the step itself makes or one the project already has, never a guessed tool; "
            // 2026-10-21: a check only a person can make is marked, on a leaf.
            + "where only a person can tell (something seen or felt in a real window, terminal or device), its words start with By hand: and say what to look for, on a step with no sub-steps), "
            + "## Files and areas, ## Risks, ## Verification. Use plain bullets outside ## Steps, never checkboxes.", PlanText.PlanShape);
        Assert.Equal("- If you have seen how this project checks itself (its README, CI file or scripts), pass present_plan a quick command as verify (it builds, or its tests pass) and, when there is one, a slower whole check as final, such as dotnet build, npm test, cargo test or pytest -q; leave both out rather than guess. The commands in a plan run under the app's path police: name no path outside the working folder (no temp, home or app-data folder); keep test output inside the project.", PlanText.VerifyLine);
        // Later on 2026-10-18 (the user's 170,000-character sample): the plan kept short, after the checks' bullet.
        Assert.Equal("- Keep the plan short, under 20,000 characters: the decisions and how to carry them out, never how they were reached. No pass-by-pass notes, and a revision rewrites a passage rather than adding a correction beside it. A trim to fit is a minor fix, not a gap.", PlanText.PlanSizeLine());
        string directive = PlanText.Directive("Add a guide", null, 0);
        Assert.Contains("- When no open question is left, call present_plan with the whole plan as Markdown: " + PlanText.PlanShape + "\n" + PlanText.VerifyLine + "\n" + PlanText.PlanSizeLine() + "\n- Never write", directive);
        Assert.DoesNotContain("## References", directive);
        Assert.EndsWith(PlanText.PlanShape, PlanText.TalkingLine);
        Assert.Contains(PlanText.PlanSizeLine(), PlanText.Directive("", null, 0, null, null, null, new PlanTalk(Talking: true, Opening: false)));

        string pictures = PlanText.Directive("Add a guide", null, 0, null, null, null, default, ["ref-1", "ref-2"]);
        Assert.Contains(PlanText.VerifyLine + "\n" + PlanText.PlanSizeLine() + "\n" + PlanText.ReferencesLine(["ref-1", "ref-2"]) + "\n", pictures);
        Assert.Equal("- The pictures in this conversation are saved beside the plan as ref-1, ref-2: list each under ## References as - ref-N: what it shows, and name the ref-N a step relies on in that step, so whoever carries it out is shown the picture.", PlanText.ReferencesLine(["ref-1", "ref-2"]));

        var gap = new PlanGapState(1, 5, PlanReviewer.Model);
        Assert.Contains(", a step with no Done when: line, a risk with no answer, no way to verify (a Done when: only a person can judge where a command could tell, or one only a person can judge that does not start with By hand:), "
            + "a step too big for one fresh session to do and check, or a plan carrying its review's history. The commands in a plan run under the app's path police: name no path outside the working folder (no temp, home or app-data folder); keep test output inside the project. A command that does is a gap. "
            + "Trimming a plan past 20,000 characters to fit is a minor fix, not a gap. Wording and style are not gaps.", PlanText.GapReviewLines(gap, advisorsOffered: false));
    }

    [Fact]
    public void OpenChat_TheNotice_AndTheTalkingDirective_ArePinned()
    {
        // 2026-10-18: /plan open <name> --chat, a settled requirement while talking, and a plan on disk to read first.
        Assert.Equal(PlanText.Glyph + " Talking it through: nothing was sent. Say what should change; /plan ready asks for the plan, /plan approve starts it as it stands.", PlanText.OpenChatNotice);
        string directive = PlanText.Directive("Add a guide", ".neon/plans/g.md", 2, null, null, null, new PlanTalk(Talking: true, Opening: false));
        Assert.StartsWith("PLAN MODE is on. The user wants to talk the plan through before anything is done. Their requirement: \"Add a guide\"\n", directive);
        Assert.Contains(PlanText.TalkingLine, directive);
        Assert.EndsWith("The plan so far is in .neon/plans/g.md (revision 2); present_plan overwrites it with the next revision. Read it before you discuss it if its text isn't in this conversation.", directive);
        // Not talking: the directive as before, no read-first sentence.
        Assert.EndsWith("present_plan overwrites it with the next revision.", PlanText.Directive("Add a guide", ".neon/plans/g.md", 2));
        Assert.StartsWith("PLAN MODE is on. The user asked for a plan before anything is done. Their requirement:", PlanText.Directive("Add a guide", ".neon/plans/g.md", 2));
        Assert.Equal("--chat", PlanText.ChatSwitch);
    }

    [Fact]
    public void GapsWords_ThePinnedSentences()
    {
        Assert.Equal("'101' passes: /plan gaps takes 0 to 100, 0 for no cap", PlanText.GapPassesRangeError("101"));
        Assert.Equal("No reviewer named 'x': /plan gaps takes model, advisor, any or confirm, and a pass count (0–100), or resume", PlanText.UnknownReviewerError("x"));
        Assert.Equal(PlanText.Glyph + " /plan gaps 0 means no limit, but headless has no Esc: at most 100 passes.", PlanText.GapsHeadlessCapNotice(Settings.AppSettingsData.MaxPlanGapPasses, fromCommand: true));
        Assert.Equal(PlanText.Glyph + " Plans › Gap review › Max passes is 0 (no limit), but headless has no Esc: at most 100 passes.", PlanText.GapsHeadlessCapNotice(Settings.AppSettingsData.MaxPlanGapPasses));
    }

    [Fact]
    public void Plan_IsRefusedMidTurn_WithOrWithoutAnArgument()
    {
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Plan, hasArgs: true));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Plan, hasArgs: false));
        Assert.Equal((SlashCommand.Plan, "approve --fresh"), SlashCommands.Parse("/PLAN  approve --fresh "));
    }

    [Fact]
    public void PlanStrip_PutsTheGlyphFirst_WhilePlanning()
    {
        Assert.Equal("🔊", ChatScreen.PlanStrip(false, "🔊"));
        Assert.Equal(PlanText.Glyph, ChatScreen.PlanStrip(true, ""));
        Assert.Equal(PlanText.Glyph + ChatScreen.GlyphSeparator + "🔊", ChatScreen.PlanStrip(true, "🔊"));
    }

    // ── present_plan ────────────────────────────────────────────────────────

    [Fact]
    public void Tool_Schema_DeclaresTheKeysRead()
    {
        var properties = _tool.JsonSchema.GetProperty("properties");

        Assert.Equal(PresentPlanTool.ToolName, _tool.Name);
        Assert.Equal([PresentPlanTool.TitleArgument, PresentPlanTool.NameArgument, PresentPlanTool.MarkdownArgument, PresentPlanTool.GapsArgument, PresentPlanTool.CheckedArgument, PresentPlanTool.MinorArgument, PresentPlanTool.VerifyArgument, PresentPlanTool.FinalArgument], properties.EnumerateObject().Select(p => p.Name));   // verify and final 2026-10-18
        Assert.Equal([PresentPlanTool.TitleArgument, PresentPlanTool.MarkdownArgument], _tool.JsonSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Tool_OutsidePlanMode_Refuses()
    {
        Assert.Equal(PlanText.NotPlanningResult, await _tool.InvokeAsync(Args("T", Plan)));
        Assert.False(Directory.Exists(Path.Combine(_dir, PlanSlug.Folder)));
    }

    [Fact]
    public async Task Tool_MissingArguments_AreErrors()
    {
        _session.Enter("x");

        Assert.Equal(PlanText.MarkdownRequired, await _tool.InvokeAsync(Args("T", "  ")));
        Assert.Equal(PlanText.TitleRequired, await _tool.InvokeAsync(Args(null, Plan)));
        Assert.Empty(_presented);
    }

    /// <summary>A superseded presentation's stub copied back (2026-10-18) is refused before any save: the plan on disk and its revision stay.</summary>
    [Fact]
    public async Task Tool_APrunedStubAsMarkdown_IsRefused_NothingSaved()
    {
        _session.Enter("Add a guide");
        await _tool.InvokeAsync(Args("Contributing guide", Plan));
        string path = _session.Path!;
        string saved = Read(path);
        int revision = _session.Revision;

        var answer = await _tool.InvokeAsync(Args("Contributing guide", ConversationCompactor.PrunedArgumentStub(27_610)));

        Assert.Equal("Error: markdown is a pruned stub, not the plan; read the plan file again and send the whole plan", answer);
        Assert.Equal(PlanText.MarkdownStubSent, answer);
        Assert.Equal(saved, Read(path));
        Assert.Equal(revision, _session.Revision);
        Assert.Single(_presented);
    }

    /// <summary>The plan's floor (2026-10-18): the file's size over four while planning; 0 with no plan, no file, an approved plan or a file gone.</summary>
    [Fact]
    public async Task PlanFloor_IsThePlanFilesSizeOverFour_WhilePlanning()
    {
        Assert.Equal(0, ChatScreen.PlanReplyFloor(_session, _files));                   // no plan

        _session.Enter("Add a guide");
        Assert.Equal(0, ChatScreen.PlanReplyFloor(_session, _files));                   // nothing presented yet

        await _tool.InvokeAsync(Args("Contributing guide", Plan + new string('x', 40_000)));
        long length = new FileInfo(Path.Combine(_dir, _session.Path!.Replace('/', Path.DirectorySeparatorChar))).Length;
        Assert.True(length > 40_000);
        Assert.Equal(length / ConversationCompactor.CharsPerToken, ChatScreen.PlanReplyFloor(_session, _files));

        File.Delete(Path.Combine(_dir, _session.Path!.Replace('/', Path.DirectorySeparatorChar)));
        Assert.Equal(0, ChatScreen.PlanReplyFloor(_session, _files));                   // a missing file
    }

    [Fact]
    public async Task PlanFloor_IsZero_OnceApproved()
    {
        _session.Enter("Add a guide");
        await _tool.InvokeAsync(Args("Contributing guide", Plan + new string('x', 40_000)));
        Assert.True(ChatScreen.PlanReplyFloor(_session, _files) > 10_000);

        _session.Approve(fresh: false);

        Assert.Equal(0, ChatScreen.PlanReplyFloor(_session, _files));
    }

    [Fact]
    public async Task Tool_SavesUnderPlans_AsksTheUser_AndARevisionKeepsThePath()
    {
        _session.Enter("Add a guide");
        _verdict = new PlanVerdict(PlanChoice.Refine, "Mention tests");

        object? first = await _tool.InvokeAsync(Args("Contributing guide", Plan, name: "Add Contributing Guide"));

        Assert.Equal(PlanText.RefineResult(".neon/plans/add-contributing-guide.md", "Mention tests"), first);
        var presented = Assert.Single(_presented);
        Assert.Equal(new PlanPresentation("Contributing guide", ".neon/plans/add-contributing-guide.md", 1, Plan.TrimEnd()), presented);
        var header = PlanDocument.TryParse(Read(".neon/plans/add-contributing-guide.md"))!;
        Assert.Equal((PlanStatus.Draft, 1, "Add a guide"), (header.Status, header.Revision, header.Requirement));

        // The second revision: another name is ignored, the file is the same.
        _time.Advance(TimeSpan.FromMinutes(3));
        _verdict = new PlanVerdict(PlanChoice.Refine);
        object? second = await _tool.InvokeAsync(Args("Contributing guide", Plan + "- [ ] Test it\n", name: "other"));

        Assert.Equal(PlanText.RefineResult(".neon/plans/add-contributing-guide.md", null), second);
        Assert.False(File.Exists(Path.Combine(_dir, ".neon", "plans", "other.md")));
        var revised = PlanDocument.TryParse(Read(".neon/plans/add-contributing-guide.md"))!;
        Assert.Equal(2, revised.Revision);
        Assert.Equal(header.Created, revised.Created);
        Assert.True(revised.Updated > revised.Created);
        Assert.Contains("- [ ] Test it", Read(".neon/plans/add-contributing-guide.md"));
        Assert.Equal(2, _session.Revision);
    }

    [Fact]
    public async Task Tool_VerifyAndFinal_GoIntoTheHeader_ARevisionKeepsThem_AndEmptyClearsOne()
    {
        // 2026-10-18, the Ralph loop's check commands: quoted header lines, kept by a revision that leaves them out and by a status rewrite.
        _session.Enter("Add a guide");
        _verdict = new PlanVerdict(PlanChoice.Refine);
        var args = Args("Contributing guide", Plan, name: "guide");
        args[PresentPlanTool.VerifyArgument] = "dotnet build";
        args[PresentPlanTool.FinalArgument] = "dotnet test \"x y\"";

        await _tool.InvokeAsync(args);

        string path = ".neon/plans/guide.md";
        var header = PlanDocument.TryParse(Read(path))!;
        Assert.Equal(("dotnet build", "dotnet test \"x y\""), (header.Verify, header.Final));
        Assert.Contains("verify: \"dotnet build\"\nfinal: \"dotnet test \\\"x y\\\"\"\n", Read(path));
        Assert.Equal(new PlanChecks("dotnet build", "dotnet test \"x y\""), Assert.Single(_presented).Checks);

        // A revision that names neither keeps both; a status rewrite keeps them too.
        await _tool.InvokeAsync(Args("Contributing guide", Plan + "- [ ] Test it\n"));
        Assert.Equal(("dotnet build", "dotnet test \"x y\""), (PlanDocument.TryParse(Read(path))!.Verify, PlanDocument.TryParse(Read(path))!.Final));
        Assert.Null(PlanFiles.MarkFile(_files, path, PlanStatus.Approved, _time.GetLocalNow(), "Add a guide", (0, 2)));
        var marked = PlanDocument.TryParse(Read(path))!;
        Assert.Equal((PlanStatus.Approved, "dotnet build", "dotnet test \"x y\""), (marked.Status, marked.Verify, marked.Final));
        Assert.Null(PlanFiles.MarkReview(_files, path, "1 pass", _time.GetLocalNow(), "Add a guide"));
        Assert.Equal("dotnet build", PlanDocument.TryParse(Read(path))!.Verify);

        // Empty clears one; a header without them reads as none and writes none.
        _session.Open(path, "Contributing guide", "Add a guide", 3, null);
        var cleared = Args("Contributing guide", Plan);
        cleared[PresentPlanTool.FinalArgument] = "";
        await _tool.InvokeAsync(cleared);
        var after = PlanDocument.TryParse(Read(path))!;
        Assert.Equal(("dotnet build", (string?)null), (after.Verify, after.Final));
        Assert.DoesNotContain("final:", Read(path));
        Assert.DoesNotContain("verify:", PlanDocument.HeaderText(new PlanHeader(PlanStatus.Draft, 1, T0, T0, "r")));
    }

    [Fact]
    public async Task Tool_AVerifyOrFinalOnSeveralLines_IsRefused_AndNothingIsSaved()
    {
        // 2026-10-19, the fifth review: the pane showed two commands while the header joined them into one, which the loop ran (a Remove-Item
        // taking the next line's words as more paths).
        _session.Enter("Add a guide");
        _verdict = new PlanVerdict(PlanChoice.Refine);
        var args = Args("Contributing guide", Plan, name: "guide");
        args[PresentPlanTool.VerifyArgument] = "Remove-Item -Recurse build\ndotnet test";
        var final = Args("Contributing guide", Plan, name: "guide");
        final[PresentPlanTool.FinalArgument] = "dotnet build\r\ndotnet test";

        Assert.Equal(PlanText.CheckOneLineResult(PresentPlanTool.VerifyArgument), await _tool.InvokeAsync(args));
        Assert.Equal(PlanText.CheckOneLineResult(PresentPlanTool.FinalArgument), await _tool.InvokeAsync(final));
        Assert.Empty(_presented);
        Assert.False(File.Exists(Path.Combine(_dir, ".neon", "plans", "guide.md")));
    }

    [Fact]
    public void Save_WritesEachCheckOnOneLine_AndPresentsItSo()
    {
        // /plan save and any caller past present_plan's refusal: the presentation is what the header keeps, the command the loop runs.
        _session.Enter("Add a guide");

        var (saved, error) = PlanFiles.Save(_session, _files, _time, "Guide", Plan, "guide", new PlanChecks("dotnet build\n  && dotnet test", null));

        Assert.Null(error);
        Assert.Equal("dotnet build && dotnet test", saved!.Checks!.Verify);
        Assert.Equal("dotnet build && dotnet test", PlanDocument.TryParse(Read(".neon/plans/guide.md"))!.Verify);
    }

    [Fact]
    public async Task Tool_ANewPlan_DoesNotOverwriteAnOldOneOfTheSameName()
    {
        Directory.CreateDirectory(Path.Combine(_dir, ".neon", "plans"));
        File.WriteAllText(Path.Combine(_dir, ".neon", "plans", "guide.md"), "old");
        _session.Enter("x");

        await _tool.InvokeAsync(Args("Guide", Plan));

        Assert.Equal("old", Read(".neon/plans/guide.md"));
        Assert.Equal(".neon/plans/guide-2.md", _session.Path);
    }

    [Theory]
    [InlineData(PlanChoice.Approve)]
    [InlineData(PlanChoice.ApproveFresh)]
    public async Task Tool_Approved_IsNotedForTheTurnsEnd_AndASecondCallIsTurnedAway(PlanChoice choice)
    {
        _session.Enter("x");
        _verdict = new PlanVerdict(choice);

        Assert.Equal(PlanText.ApprovedResult(".neon/plans/guide.md"), await _tool.InvokeAsync(Args("Guide", Plan)));
        Assert.Equal(choice, _session.Approved);
        Assert.True(_session.Active);
        Assert.Equal(PlanText.AlreadyApprovedResult, await _tool.InvokeAsync(Args("Guide", Plan)));
        Assert.Single(_presented);
    }

    [Fact]
    public async Task Tool_Cancelled_MarksTheFile_AndEndsPlanMode()
    {
        _session.Enter("x");
        _verdict = new PlanVerdict(PlanChoice.Cancel);

        Assert.Equal(PlanText.CancelledResult(".neon/plans/guide.md"), await _tool.InvokeAsync(Args("Guide", Plan)));
        Assert.False(_session.Active);
        Assert.Equal(PlanStatus.Cancelled, PlanDocument.TryParse(Read(".neon/plans/guide.md"))!.Status);
    }

    [Fact]
    public async Task Tool_Saved_TellsTheModelToStop()
    {
        _session.Enter("x");
        _verdict = new PlanVerdict(PlanChoice.Saved);

        Assert.Equal(PlanText.SavedResult(".neon/plans/guide.md"), await _tool.InvokeAsync(Args("Guide", Plan)));
        Assert.Null(_session.Approved);
        Assert.True(_session.Active);
    }

    [Fact]
    public async Task Tool_AFolderInTheWay_IsNotWrittenOver()
    {
        Directory.CreateDirectory(Path.Combine(_dir, ".neon", "plans", "guide.md"));
        _session.Enter("x");

        await _tool.InvokeAsync(Args("Guide", Plan));

        Assert.Equal(".neon/plans/guide-2.md", _session.Path);
    }

    [Fact]
    public void MarkFile_AMissingFile_IsAnError()
    {
        Assert.Equal(FileText.Missing(".neon/plans/none.md"), PlanFiles.MarkFile(_files, ".neon/plans/none.md", PlanStatus.Approved, T0, "r"));
    }

    /// <summary>A named tool that does nothing, for the allow-list's pure parts.</summary>
    private sealed class StubTool(string name) : AIFunction
    {
        public override string Name => name;

        public override JsonElement JsonSchema => NeonSidekick.Llm.Tools.ToolSchema.Parse("""{"type":"object","properties":{}}""");

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new((object?)null);
    }
}
