using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.CustomCommands;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>command_editor</c> (2026-12-13, the user's idea and picks): the model writes custom commands, every write asking first; the mapping report;
/// <c>from_skill</c>; and <c>skill_editor</c>'s <c>from_command</c>, the other direction.
/// </summary>
public sealed class CommandEditorToolTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "cmdtool-" + Guid.NewGuid().ToString("N"));
    private readonly SkillRoots _skillRoots;
    private CustomCommandRoots _roots;
    private readonly List<CommandProposal> _asked = [];
    private bool _keep = true;
    private int _written;

    public CommandEditorToolTests()
    {
        _roots = new CustomCommandRoots(Path.Combine(_dir, "profile", "commands"), Path.Combine(_dir, "home", "commands"));
        _skillRoots = new SkillRoots(Path.Combine(_dir, "profile", "skills"), Path.Combine(_dir, "skills"), Path.Combine(_dir, "ext"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private CustomCommandScan Scan() => new CustomCommandCatalog(() => _roots).Scan();

    private CommandEditorTool Tool(SkillCatalog? skills = null) => new(() => _roots, Scan, (proposal, _) =>
    {
        _asked.Add(proposal);
        return Task.FromResult(_keep);
    }, skills is null ? null : () => skills, () => _written++);

    private static AIFunctionArguments Args(params (string Name, object? Value)[] values)
    {
        var arguments = new AIFunctionArguments();
        foreach (var (name, value) in values)
        {
            arguments[name] = value;
        }

        return arguments;
    }

    private static async Task<string> Call(AIFunction tool, params (string Name, object? Value)[] values) =>
        (await tool.InvokeAsync(Args(values)))?.ToString() ?? "";

    private string Put(CustomCommandScope scope, string name, string text)
    {
        string path = Path.Combine(_roots.Of(scope), name + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement.Clone();

    [Fact]
    public async Task Create_Asks_ThenWritesTheProfilesCommand_WithItsArguments_AndReportsTheMapping()
    {
        var tool = Tool();
        string answer = await Call(tool, ("action", "create"), ("name", "standup"), ("description", "A daily stand-up note"),
            ("body", "Write a stand-up for the last $days days about $focus."),
            ("arguments", Json("""[{"name":"days","required":true,"type":"numeric"},{"name":"focus","type":"quoted"}]""")), ("summary", "A stand-up command."));

        var asked = Assert.Single(_asked);
        Assert.Equal(CustomCommandText.AskCreate("/standup"), asked.Title);
        Assert.Equal("A stand-up command.", asked.Caption);
        Assert.Null(asked.Before);
        Assert.Contains("argument-hint: <#days> [\"focus\"]", asked.After);
        Assert.StartsWith(CustomCommandText.CreatedLine("/standup", CustomCommandScope.Profile) + "\n", answer, StringComparison.Ordinal);
        Assert.Contains(CustomCommandText.MappingAllUsed(2, 2), answer);
        string file = File.ReadAllText(Path.Combine(_roots.Profile, "standup.md"));
        Assert.Contains("description: A daily stand-up note\n", file);
        Assert.Contains("argument-hint: <#days> [\"focus\"]\narguments: [days, focus]\n", file);
        Assert.Contains("Write a stand-up for the last $days days about $focus.\n", file);   // never escaped: the placeholders live
        Assert.Equal(1, _written);
        Assert.Equal(CustomCommandText.CreatedLine("/standup", CustomCommandScope.Profile), CommandEditorTool.Note(answer));
    }

    [Fact]
    public async Task Create_InGlobal_WritesTheHomesFolder_AndWithGlobalOff_IsRefusedUnasked()
    {
        await Call(Tool(), ("action", "create"), ("name", "g"), ("scope", "global"), ("body", "Hello."));
        Assert.True(File.Exists(Path.Combine(_roots.Global, "g.md")));

        _roots = _roots with { GlobalOn = false };
        _asked.Clear();
        Assert.Equal(CustomCommandText.GlobalCommandsOff, await Call(Tool(), ("action", "create"), ("name", "h"), ("scope", "global"), ("body", "Hi.")));
        Assert.Empty(_asked);
        Assert.DoesNotContain("\"global\"", Tool().JsonSchema.GetRawText(), StringComparison.Ordinal);   // the profile-only schema
    }

    [Fact]
    public async Task Create_RefusesABuiltInWord_ATakenName_ABadName_AndNoBody_BeforeAnyAsk()
    {
        Put(CustomCommandScope.Profile, "taken", "Body.");
        var tool = Tool();
        Assert.Equal(CustomCommandText.BuiltInError("help"), await Call(tool, ("action", "create"), ("name", "help"), ("body", "x")));
        Assert.Equal(CustomCommandText.ExistsError("taken", CustomCommandScope.Profile), await Call(tool, ("action", "create"), ("name", "taken"), ("body", "x")));
        Assert.Equal(CustomCommandText.BadNameError("Bad Name", ""), await Call(tool, ("action", "create"), ("name", "Bad Name"), ("body", "x")));
        Assert.Equal(CustomCommandText.ToolMissingArgument("create", "body"), await Call(tool, ("action", "create"), ("name", "fresh")));
        Assert.Equal(CustomCommandText.ToolBadArguments("'what' is not a type"), await Call(tool, ("action", "create"), ("name", "fresh"), ("body", "x"),
            ("arguments", Json("""[{"name":"a","type":"what"}]"""))));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task ADiscard_WritesNothing_AndSaysSo()
    {
        _keep = false;
        string answer = await Call(Tool(), ("action", "create"), ("name", "nope"), ("body", "Body."));

        Assert.Equal(CustomCommandText.DiscardedLine("/nope") + "\n" + CustomCommandText.Discarded, answer);
        Assert.False(File.Exists(Path.Combine(_roots.Profile, "nope.md")));
        Assert.Equal(0, _written);
    }

    [Fact]
    public async Task Update_AndEditBody_KeepEveryOtherFrontmatterLine_TheBomAndCrlf()
    {
        string path = Put(CustomCommandScope.Profile, "poem", "\uFEFF---\r\ndescription: Old\r\nmodel: opus\r\n# a comment\r\narguments: [subject]\r\n---\r\nWrite about $subject.\r\n");
        var tool = Tool();

        string updated = await Call(tool, ("action", "update"), ("name", "/poem"), ("description", "A poem"));
        Assert.StartsWith(CustomCommandText.UpdatedLine("/poem"), updated, StringComparison.Ordinal);
        Assert.Equal("---\r\ndescription: A poem\r\nmodel: opus\r\n# a comment\r\narguments: [subject]\r\n---\r\nWrite about $subject.\r\n", File.ReadAllText(path));   // the body kept
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path)[..3]);   // the mark kept (ReadAllText drops it)

        await Call(tool, ("action", "edit_body"), ("name", "poem"), ("old_text", "about $subject"), ("new_text", "a $style poem about $subject"));
        Assert.Equal("---\r\ndescription: A poem\r\nmodel: opus\r\n# a comment\r\narguments: [subject]\r\n---\r\nWrite a $style poem about $subject.\r\n", File.ReadAllText(path));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path)[..3]);
        Assert.NotNull(_asked[^1].Before);
        Assert.Equal(CustomCommandText.AskUpdate("/poem"), _asked[^1].Title);

        Assert.Equal(CustomCommandText.ToolUpdateNeedsText, await Call(tool, ("action", "update"), ("name", "poem")));
        Assert.Equal(CustomCommandText.ToolMissingArgument("edit_body", "new_text"), await Call(tool, ("action", "edit_body"), ("name", "poem"), ("old_text", "x")));
        Assert.Equal(CustomCommandText.FailedError(CustomCommandText.EditNotFound), await Call(tool, ("action", "edit_body"), ("name", "poem"), ("old_text", "zzz"), ("new_text", "y")));
        Assert.Equal(CustomCommandText.ToolNoCommand("ghost"), await Call(tool, ("action", "update"), ("name", "ghost"), ("body", "x")));
    }

    [Fact]
    public async Task SetArguments_WritesBothKeys_AndTheMappingReport_SaysWhatsMissing()
    {
        string path = Put(CustomCommandScope.Profile, "poem", "---\ndescription: D\n---\nWrite about $subject in $tone.\n");
        string answer = await Call(Tool(), ("action", "set_arguments"), ("name", "poem"),
            ("arguments", Json("""[{"name":"subject","required":true,"type":"quoted"},{"name":"words","type":"numeric"}]""")));

        Assert.Equal(CustomCommandText.AskArguments("/poem"), _asked[^1].Title);
        Assert.Equal("2 arguments", _asked[^1].Caption);   // no summary: the change in a line
        Assert.Contains("argument-hint: <\"subject\"> [#words]\narguments: [subject, words]\n", File.ReadAllText(path));
        Assert.Contains(CustomCommandText.MappingUnused(["words"]), answer);
        Assert.Contains(CustomCommandText.MappingMissing(["tone"]), answer);
    }

    [Fact]
    public async Task ReadAndList_ShowTheCommands_WithNoAsk()
    {
        Put(CustomCommandScope.Profile, "poem", "---\ndescription: D\nargument-hint: <subject>\narguments: [subject]\n---\nWrite about $subject.\n");
        var tool = Tool();

        string list = await Call(tool, ("action", "list"));
        Assert.Equal(CustomCommandText.ListLine + "\n/poem <subject> (profile): D", list);
        string read = await Call(tool, ("action", "read"), ("name", "poem"));
        Assert.StartsWith(CustomCommandText.ReadLine("/poem") + "\n", read, StringComparison.Ordinal);
        Assert.EndsWith("body:\nWrite about $subject.", read.TrimEnd(), StringComparison.Ordinal);
        Assert.Empty(_asked);
        Assert.Equal(CustomCommandText.ToolBadAction("delete"), await Call(tool, ("action", "delete")));
    }

    [Fact]
    public void APrunedStubBody_IsRefused_NeverWritten()
    {
        var tool = Tool();
        Assert.Contains(CommandEditorTool.BodyArgument, ((IRefusesPrunedStubs)tool).StubArguments);
        Assert.Contains(CommandEditorTool.NewTextArgument, ((IRefusesPrunedStubs)tool).StubArguments);
    }

    [Fact]
    public async Task FromSkill_ClonesTheSkill_ItsBodyLive_TheSkillKept()
    {
        string skillDir = Path.Combine(_skillRoots.Profile, "haiku");
        Directory.CreateDirectory(skillDir);
        File.WriteAllText(Path.Combine(skillDir, "SKILL.md"), "---\nname: haiku\ndescription: Writes a haiku\n---\nWrite a haiku about $ARGUMENTS.\n");
        var catalog = new SkillCatalog(() => _skillRoots);
        catalog.Scan(new SkillScan(false));

        string answer = await Call(Tool(catalog), ("action", "from_skill"), ("skill", "haiku"));

        Assert.Equal(CustomCommandText.AskFromSkill("/haiku", "haiku"), Assert.Single(_asked).Title);
        Assert.Contains("Write a haiku about $ARGUMENTS.", File.ReadAllText(Path.Combine(_roots.Profile, "haiku.md")));
        Assert.True(File.Exists(Path.Combine(skillDir, "SKILL.md")));
        Assert.Contains(CustomCommandText.MappingAllUsed(0, 0), answer);
        Assert.Equal(CustomCommandText.ToolNoSkill("nothere"), await Call(Tool(catalog), ("action", "from_skill"), ("skill", "nothere")));
    }

    [Fact]
    public void TheMappingReport_ReadsTheBodyAgainstTheArguments()
    {
        Assert.Equal(CustomCommandText.MappingAllUsed(1, 1), CommandEditorTool.MappingReportOf("---\narguments: [a]\n---\nUse $a, not \\$b.\n"));
        Assert.Equal(CustomCommandText.MappingMissing(["b"]), CommandEditorTool.MappingReportOf("---\narguments: [a]\n---\n$a and $b, $ARGUMENTS\n"));
    }

    // ── skill_editor's from_command (2026-12-13, the user's pick: both directions) ──────────

    [Fact]
    public void FromCommand_ClonesTheCommandIntoASkill_TheCommandKept_AndOnlyTheMainChatOffersIt()
    {
        string path = Put(CustomCommandScope.Profile, "standup", "---\ndescription: Stand-up\narguments: [days]\nmodel: opus\n---\nA stand-up for $days days.\n");
        var edited = new List<SkillEditResult>();
        var main = new SkillEditorTool(() => _skillRoots, () => false, new SkillFileAccess(TimeProvider.System), (_, r) => edited.Add(r), commands: Scan);
        var reflection = new SkillEditorTool(() => _skillRoots, () => false, new SkillFileAccess(TimeProvider.System));

        string answer = main.FromCommand("/standup", "", "");

        Assert.StartsWith("created skill 'standup' (profile", answer, StringComparison.Ordinal);
        Assert.Contains("A stand-up for", File.ReadAllText(Path.Combine(_skillRoots.Profile, "standup", "SKILL.md")));
        Assert.True(File.Exists(path));
        Assert.Equal(SkillEditOutcome.Created, Assert.Single(edited).Outcome);
        Assert.Contains("from_command", main.JsonSchema.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("from_command", reflection.JsonSchema.GetRawText(), StringComparison.Ordinal);
        Assert.Contains(SkillEditorTool.FromCommandAction, SkillText.BadAction("x", files: true, create: true, commands: true), StringComparison.Ordinal);
        Assert.DoesNotContain(SkillEditorTool.FromCommandAction, SkillText.BadAction("x", files: true, create: true), StringComparison.Ordinal);
        Assert.Equal(SkillText.NoSuchCommand("ghost"), main.FromCommand("ghost", "", ""));
        Assert.StartsWith("Error:", main.FromCommand("standup", "", ""), StringComparison.Ordinal);   // the name is a skill now
    }
}
