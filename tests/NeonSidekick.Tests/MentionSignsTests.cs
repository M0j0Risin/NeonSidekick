using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Comfy;
using NeonSidekick.DuckDb;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.MySql;
using NeonSidekick.Oracle;
using NeonSidekick.Postgres;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Sql;
using NeonSidekick.Sqlite;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Unc;

namespace NeonSidekick.Tests;

/// <summary>
/// The mention signs as the model reads them (2026-12-29, the user's ask): the rules' sentence with the turn's own signs, and the lookups that
/// find a name passed with its sign still on.
/// </summary>
public sealed class MentionSignsTests : IDisposable
{
    private const MentionSigns Every = MentionSigns.File | MentionSigns.Skill | MentionSigns.Tool | MentionSigns.Database | MentionSigns.Share | MentionSigns.Workflow;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly WorkingDirectory _files;

    public MentionSignsTests()
    {
        Directory.CreateDirectory(_dir);
        _files = new WorkingDirectory(() => _dir, new ManualTimeProvider());
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private sealed class NamedTool(string name) : AIFunction
    {
        public override string Name => name;

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new("ok");
    }

    // ── The sentence ────────────────────────────────────────────────────────

    [Fact]
    public void TheRule_NamesTheSignsGiven_AndNoOther()
    {
        Assert.Equal("", Assistant.MentionRule(MentionSigns.None));
        Assert.Equal("In the user's message, #name is a skill to load; pass the name without the sign.", Assistant.MentionRule(MentionSigns.Skill));
        Assert.Equal("In the user's message, @path is a file or folder (in quotes when it has spaces) and $name a tool to use; pass the name without the sign.",
            Assistant.MentionRule(MentionSigns.File | MentionSigns.Tool));
        Assert.Equal(
            "In the user's message, @path is a file or folder (in quotes when it has spaces), #name a skill to load, $name a tool to use, %name a database connection, ^name a UNC share and *name a ComfyUI workflow; pass the name without the sign.",
            Assistant.MentionRule(Every));
        Assert.EndsWith(" " + Assistant.MentionRule(Every), Assistant.DefaultRules(false, tools: true, mcp: true, mentions: Every), StringComparison.Ordinal);
        Assert.Equal(Assistant.PlainTextRule, Assistant.DefaultRules(false, tools: false, mentions: Every));
    }

    private static TurnToolInputs Inputs() => new()
    {
        Standing = [new NamedTool("get_current_time")],
        Files = [new NamedTool("read_file")], FilesEnabled = true,
        Skills = [new NamedTool(LoadSkillTool.ToolName)],
        Sql = [new NamedTool("sql_query")], SqlEnabled = true,
        DuckDb = [new NamedTool("duckdb_query")], DuckDbEnabled = true,
        Unc = [new NamedTool("unc_read")], UncEnabled = true,
        Comfy = [new NamedTool(GenerateImageTool.ToolName)], ComfyEnabled = true,
        Mentions = Every,
    };

    private static MentionSigns Signs(TurnToolInputs inputs) => ChatScreen.ComposeTurnTools(inputs).Rules.Mentions;

    /// <summary>A sign with nothing of its kind to pass the name to isn't explained, nor one whose switch is off.</summary>
    [Fact]
    public void ATurn_KeepsTheSignsWhoseToolsItOffers()
    {
        Assert.Equal(Every, Signs(Inputs()));
        Assert.Equal(Every & ~MentionSigns.File, Signs(Inputs() with { FilesEnabled = false }));
        Assert.Equal(Every & ~MentionSigns.Skill, Signs(Inputs() with { Skills = [new NamedTool(SkillEditorTool.ToolName)] }));   // no skill installed: the editor alone
        Assert.Equal(Every, Signs(Inputs() with { SqlEnabled = false }));
        Assert.Equal(Every & ~MentionSigns.Database, Signs(Inputs() with { SqlEnabled = false, DuckDbEnabled = false }));
        Assert.Equal(Every & ~MentionSigns.Share, Signs(Inputs() with { UncEnabled = false }));
        Assert.Equal(Every & ~MentionSigns.Workflow, Signs(Inputs() with { ComfyEnabled = false }));
        Assert.Equal(Every & ~MentionSigns.Share, Signs(Inputs() with { Mentions = Every & ~MentionSigns.Share }));
        Assert.Equal(MentionSigns.None, Signs(new TurnToolInputs { Standing = [], Mentions = Every }));
        Assert.Equal(MentionSigns.None, Signs(Inputs() with { Mentions = MentionSigns.None }));
    }

    [Fact]
    public void TheSigns_AreTheSwitches()
    {
        Assert.Equal(Every, ChatScreen.MentionSignsOf(new AppSettingsData()));
        Assert.Equal(MentionSigns.None, ChatScreen.MentionSignsOf(new AppSettingsData
        {
            FileAtMention = false, SkillHashMention = false, ToolsDollarMention = false, DatabasePercentMention = false, UncCaretMention = false, ComfyStarMention = false,
        }));
        Assert.Equal(MentionSigns.Share, ChatScreen.MentionSignsOf(new AppSettingsData
        {
            FileAtMention = false, SkillHashMention = false, ToolsDollarMention = false, DatabasePercentMention = false, ComfyStarMention = false,
        }));
    }

    /// <summary>An advisor's question comes from the assistant, not from a line with a list.</summary>
    [Fact]
    public void AnAdvisorsPrompt_HasNoSentence()
    {
        var (tools, rules) = ChatScreen.AdvisorTurnTools(Inputs(), markdown: false);

        Assert.NotEmpty(tools);
        Assert.DoesNotContain("In the user's message", rules, StringComparison.Ordinal);
    }

    // ── A name with its sign still on ───────────────────────────────────────

    [Fact]
    public void ANameWithItsSign_LosesOneSign_AndNothingElseDoes()
    {
        Assert.Equal("shop", MentionName.Without(" %shop ", '%'));
        Assert.Equal("%shop", MentionName.Without("%%shop", '%'));
        Assert.Null(MentionName.Without("shop", '%'));
        Assert.Null(MentionName.Without("%", '%'));
        Assert.Null(MentionName.Without("#shop", '%'));
        Assert.Null(MentionName.Without(null, '%'));
    }

    [Fact]
    public void AConnection_IsFoundWithItsPercent_InEveryFamily_AndANameThatStartsWithOneWins()
    {
        Assert.Equal("aw", new SqlCatalog([new SqlNamedConnection("aw", new(), "t"), new SqlNamedConnection("b", new(), "t")], []).Find("%AW")!.Name);
        Assert.Equal("aw", new OracleCatalog([new OracleNamedConnection("aw", new(), "t"), new OracleNamedConnection("b", new(), "t")], []).Find("%aw")!.Name);
        Assert.Equal("aw", new MySqlCatalog([new MySqlNamedConnection("aw", new(), "t"), new MySqlNamedConnection("b", new(), "t")], []).Find("%aw")!.Name);
        Assert.Equal("aw", new PostgresCatalog([new PostgresNamedConnection("aw", new(), "t"), new PostgresNamedConnection("b", new(), "t")], []).Find("%aw")!.Name);
        var both = new SqlCatalog([new SqlNamedConnection("aw", new(), "t"), new SqlNamedConnection("%aw", new(), "t")], []);
        Assert.Equal("%aw", both.Find("%aw")!.Name);
        Assert.Null(both.Find("%gone"));
        Assert.Null(both.Find("^aw"));   // another sign is not this one's
    }

    [Fact]
    public void AShare_IsFoundWithItsCaret()
    {
        var catalog = new UncCatalog([new UncNamedShare("eng", new(), "t"), new UncNamedShare("data", new(), "t")], []);

        Assert.Equal("eng", catalog.Find("^eng")!.Name);
        Assert.Null(catalog.Find("*eng"));
        Assert.Null(catalog.Find("^gone"));
        Assert.Null(catalog.Offered(["data"]).Find("^eng"));   // not offered stays out of reach
    }

    [Fact]
    public void ASqliteAndADuckDbDatabase_AreFoundWithTheirPercent_AFileOfThatNameFirst()
    {
        string shop = Path.Combine(_dir, "elsewhere", "shop.db");
        var lite = new SqliteAccess(() => new SqliteCatalog([new SqliteNamedDatabase("shop", new() { Path = shop }, _dir), new SqliteNamedDatabase("b", new() { Path = shop }, _dir)], []), () => _files);
        var duck = new DuckDbAccess(() => new DuckDbCatalog([new DuckDbNamedDatabase("shop", new() { Path = shop }, _dir), new DuckDbNamedDatabase("b", new() { Path = shop }, _dir)], []), () => _files);

        Assert.Equal("shop", lite.Resolve("%shop", out _)!.Name);
        Assert.Null(lite.Resolve("%gone", out var refused));
        Assert.Contains("%gone", SqliteText.Error(refused!), StringComparison.Ordinal);
        Assert.Equal("shop", duck.Resolve("%shop", out _)!.Name);
        Assert.Null(duck.Resolve("%gone", out _));

        File.WriteAllText(Path.Combine(_dir, "%shop"), "x");
        Assert.Equal(Path.Combine(_dir, "%shop"), lite.Resolve("%shop", out _)!.FullPath);
    }

    [Fact]
    public void ASkill_IsLoadedWithItsHash_AndAnUnknownOneIsNamedWithoutIt()
    {
        string skill = Path.Combine(_dir, "profile", "skills", "haiku");
        Directory.CreateDirectory(skill);
        File.WriteAllText(Path.Combine(skill, SkillCatalog.FileName), "---\nname: haiku\ndescription: Writes haiku.\n---\nFive, seven, five.\n");
        var catalog = new SkillCatalog(() => new SkillRoots(Path.Combine(_dir, "profile", "skills"), Path.Combine(_dir, "skills"), Path.Combine(_dir, ".agents", "skills")));
        catalog.Scan(new SkillScan(false, null));
        var tool = new LoadSkillTool(catalog);

        Assert.Equal(tool.Describe("haiku", null), tool.Describe("#haiku", null));
        Assert.Contains("Five, seven, five.", tool.Describe("#haiku", null), StringComparison.Ordinal);
        Assert.Equal(SkillText.Unknown("gone", ["haiku"]), tool.Describe("#gone", null));
    }

    [Fact]
    public void AWorkflow_IsPickedWithItsStar()
    {
        ComfyWorkflow[] offered = [new("portrait", "p.json", "{}", new HashSet<string>()), new("landscape", "l.json", "{}", new HashSet<string>())];

        Assert.Equal("portrait", ComfyStudio.Pick(offered, "*portrait", 0).Workflow!.Name);
        Assert.Null(ComfyStudio.Pick(offered, "*gone", 0).Workflow);
    }

    // ── A path with its @ still on ──────────────────────────────────────────

    private string Put(string relative, string text = "here")
    {
        string full = Path.Combine(_dir, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    [Fact]
    public void ARead_FindsAMentionedPathWithoutItsSign_AndWhatIsReallyCalledThatFirst()
    {
        string plain = Put("notes.txt"), spaced = Put("my notes.txt"), typed = Put("@types/x.txt"), untyped = Put("types/x.txt");

        Assert.Equal((FileOutcome.Ok, plain), (_files.Resolve("@notes.txt", forWrite: false, out string full), full));
        Assert.Equal((FileOutcome.Ok, spaced), (_files.Resolve("@my notes.txt", forWrite: false, out full), full));
        Assert.Equal((FileOutcome.Ok, spaced), (_files.Resolve("@\"my notes.txt\"", forWrite: false, out full), full));
        Assert.Equal((FileOutcome.Ok, Path.GetDirectoryName(untyped)!), (_files.Resolve("types", forWrite: false, out full), full));
        Assert.Equal((FileOutcome.Ok, typed), (_files.Resolve("@types/x.txt", forWrite: false, out full), full));
        Assert.Equal("here", _files.ReadText("@notes.txt", null, null).Text);
        // Missing either way: the path as written, for the message to name.
        Assert.Equal(FileOutcome.Ok, _files.Resolve("@gone.txt", forWrite: false, out full));
        Assert.Equal(Path.Combine(_dir, "@gone.txt"), full);
    }

    [Fact]
    public void AMentionedPath_NeverLeadsOutside()
    {
        string outside = Path.Combine(Path.GetDirectoryName(_dir)!, "outside-" + Path.GetFileName(_dir) + ".txt");
        File.WriteAllText(outside, "secret");
        try
        {
            foreach (string path in new[] { "@../" + Path.GetFileName(outside), "@" + outside })
            {
                Assert.False(_files.Resolve(path, forWrite: false, out string full) == FileOutcome.Ok && File.Exists(full), path);
            }
        }
        finally
        {
            File.Delete(outside);
        }
    }

    /// <summary>A write keeps the path as written, and so does what is asked on its behalf: never the user's own file, never their folder.</summary>
    [Fact]
    public void AWrite_KeepsTheSign_AndSoDoWhatSettlesWhereItGoes()
    {
        string plain = Put("a.txt"), inDocs = Put("docs/b.txt");

        Assert.Equal((FileOutcome.Ok, Path.Combine(_dir, "@a.txt")), (_files.Resolve("@a.txt", forWrite: true, out string full), full));
        Assert.False(_files.IsExistingDirectory("@docs"));
        Assert.True(_files.IsExistingDirectory("docs"));
        Assert.Equal("@docs", DownloadFileTool.FileNameFor("@docs", "pic.png", new Uri("http://e.example/pic.png"), _files.IsExistingDirectory));
        Assert.Equal((FileOutcome.Ok, Path.Combine(_dir, "@docs")), (_files.ResolveAsWritten("@docs", out full), full));

        _files.MarkSeen("a.txt");
        Assert.True(_files.WasSeen("a.txt"));
        Assert.False(_files.WasSeen("@a.txt"));   // seeing a.txt is no leave to replace @a.txt
        Assert.Equal("here", File.ReadAllText(plain));
        Assert.Equal("here", File.ReadAllText(inDocs));
    }
}
