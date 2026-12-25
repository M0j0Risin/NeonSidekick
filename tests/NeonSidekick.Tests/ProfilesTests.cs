using System.Text.Json;
using NeonSidekick.Llm;
using NeonSidekick.Mcp;
using NeonSidekick.Memory;
using NeonSidekick.Prompts;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

public class ProfilesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Theory]
    [InlineData("default", true)]       // an ordinary name since the default became neon (2026-10-09)
    [InlineData("travel", true)]
    [InlineData("Work-2", true)]
    [InlineData("a_b", true)]
    [InlineData("neon2", true)]
    [InlineData("neon_debug", true)]
    [InlineData("neon-test", true)]
    [InlineData("neon", true)]         // the default's own name since 2026-10-09 (refused from 2026-09-21 until then)
    [InlineData("Neon", true)]
    [InlineData("NEON", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("add", false)]
    [InlineData("Delete", false)]
    [InlineData("RESET", false)]
    [InlineData("rename", false)]
    [InlineData("Rename", false)]
    [InlineData("with space", false)]
    [InlineData("dots.not", false)]
    [InlineData("..", false)]
    [InlineData("slash/name", false)]
    [InlineData("café", false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456", false)]   // 33 characters
    public void IsValidName_IsPinned(string? name, bool valid)
    {
        Assert.Equal(valid, Profiles.IsValidName(name));
    }

    [Theory]
    [InlineData("_test", true)]
    [InlineData("__", true)]
    [InlineData("_", true)]
    [InlineData("test_", false)]
    [InlineData("te_st", false)]
    [InlineData("default", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsTemporary_IsTheLeadingUnderscore(string? name, bool temporary)
    {
        Assert.Equal(temporary, Profiles.IsTemporary(name));
        Assert.Equal('_', Profiles.TemporaryPrefix);
    }

    [Fact]
    public void Strings_ArePinned()
    {
        Assert.Equal("profiles", Profiles.DirectoryName);
        Assert.Equal("neon", Profiles.DefaultName);
        Assert.Equal("profile.json", Profiles.FileName);
        Assert.False(Profiles.IsValidName("edit"));
        Assert.False(Profiles.IsValidName("Reload"));
        Assert.False(Profiles.IsValidName("push"));   // 2026-09-28
        Assert.All(new[] { "keys", "SERVERS", "allowed", "history", "memory", "prompts", "policestrings" }, word => Assert.False(Profiles.IsValidName(word)));   // push and pull's sections, 2026-10-09
        Assert.True(Profiles.IsValidName("keys2"));
        // 2026-10-25 (the user's call): the new sections' words, avatar and overwrite reserved; nothing starting with -, so no name reads as a flag.
        Assert.All(new[] { "mcp", "Links", "youtube", "monitors", "skills", "avatar", "overwrite" }, word => Assert.False(Profiles.IsValidName(word)));
        Assert.True(Profiles.IsValidName("videos"));   // the YouTube section's word until 2026-11-08 (the user's ask): free again
        Assert.All(new[] { "homeassistant", "Toolbar", "perfbar", "statusbar", "barorder" }, word => Assert.False(Profiles.IsValidName(word)));   // the home and the bars, 2026-10-26
        Assert.False(Profiles.IsValidName("Commands"));   // the custom commands' section, 2026-10-30
        Assert.All(new[] { "-x", "--all", "-" }, word => Assert.False(Profiles.IsValidName(word)));
        Assert.True(Profiles.IsValidName("x-y"));
        Assert.True(Profiles.IsValidName("x-"));
        Assert.Equal(Profiles.ReservedNames.Order(StringComparer.Ordinal), Profiles.ReservedNames);   // A to Z
        Assert.False(Profiles.IsValidName("PULL"));
        Assert.Equal("\"work\" is the current profile; switch to another (/profile <name>) before deleting it.", Profiles.CurrentUndeletable("work"));
        Assert.Equal("\"work\" is the current profile; switch to another (/profile <name>) before renaming it.", Profiles.CurrentUnrenamable("work"));
    }

    [Fact]
    public void Paths_AreUnderTheHome()
    {
        Assert.Equal(Path.Combine(Path.GetFullPath(_dir), "profiles", "work"), Profiles.Directory(_dir, "work"));
        Assert.Equal(Path.Combine(Path.GetFullPath(_dir), "profiles", "work", "profile.json"), Profiles.ProfileFile(_dir, "work"));
    }

    [Fact]
    public void List_WithNoProfilesDirectory_IsTheDefaultAlone()
    {
        Assert.Equal(new[] { "neon" }, Profiles.List(_dir));
        Assert.Equal("neon", Profiles.Resolve(_dir, "NEON"));
        Assert.True(Profiles.Exists(_dir, "neon"));
        Assert.Null(Profiles.Resolve(_dir, "default"));   // the old name is no alias (2026-10-09)
        Assert.Null(Profiles.Resolve(_dir, "work"));
    }

    [Fact]
    public void List_DefaultFirst_ThenSortedIgnoringCase_SkippingBadNames()
    {
        foreach (var name in new[] { "zeta", "Alpha", "neon", "default", "bad name", "mid" })
        {
            Directory.CreateDirectory(Path.Combine(_dir, "profiles", name));
        }

        File.WriteAllText(Path.Combine(_dir, "profiles", "not-a-dir"), "");   // a file, not a profile

        Assert.Equal(new[] { "neon", "Alpha", "default", "mid", "zeta" }, Profiles.List(_dir));   // default is an ordinary name now
    }

    [Fact]
    public void Resolve_ReturnsTheDirectorysSpelling()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "profiles", "WoRk"));

        Assert.Equal("WoRk", Profiles.Resolve(_dir, "work"));
        Assert.True(Profiles.Exists(_dir, "WORK"));
        Assert.Null(Profiles.Resolve(_dir, "add"));
        Assert.Null(Profiles.Resolve(_dir, null));
    }

    [Fact]
    public void ReadProfileFile_MissingIsTheDefaults_AndAWrittenFileRoundTrips()
    {
        // 2026-09-21: the reader /cmdcopy (/profile push|pull's sections since 2026-10-09) edits another profile's settings with.
        string path = Profiles.ProfileFile(_dir, "work");
        var missing = Profiles.ReadProfileFile(path);
        Assert.Equal(new AppSettingsData().LlmModel, missing.LlmModel);
        Assert.Empty(missing.ShellCommandAllowed);
        Assert.False(File.Exists(path));

        Profiles.WriteProfileFile(path, new AppSettingsData { LlmModel = "seeded", ShellCommandAllowed = ["echo", "git status"] });
        var read = Profiles.ReadProfileFile(path);
        Assert.Equal("seeded", read.LlmModel);
        Assert.Equal(new[] { "echo", "git status" }, read.ShellCommandAllowed);
    }

    [Fact]
    public void ReadProfileFile_CorruptThrows_RatherThanFallingBack()
    {
        // Unlike AppSettings.Load: a copy that fell back would overwrite the file with the defaults.
        string path = Profiles.ProfileFile(_dir, "work");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");
        Assert.Throws<System.Text.Json.JsonException>(() => Profiles.ReadProfileFile(path));
        File.WriteAllText(path, "null");
        Assert.Throws<System.Text.Json.JsonException>(() => Profiles.ReadProfileFile(path));
        Assert.Throws<ArgumentException>(() => Profiles.ReadProfileFile(" "));
    }

    [Fact]
    public void Create_WritesTheSeed_AndNothingElse()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "seeded", TtsVoice = "bm_george" });

        string dir = Profiles.Directory(_dir, "work");
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFiles(dir).Select(Path.GetFileName));
        string json = File.ReadAllText(Path.Combine(dir, Profiles.FileName));
        Assert.Contains("\"LlmModel\": \"seeded\"", json);
        Assert.Contains("\"TtsVoice\": \"bm_george\"", json);
        Assert.Equal(new[] { "neon", "work" }, Profiles.List(_dir));
    }

    /// <summary>
    /// The name claimed by its profile.json (2026-11-24, review #33): one already there is left byte for byte and Create says false, with no
    /// temp left; a bare folder is still claimed and seeded.
    /// </summary>
    [Fact]
    public void Create_AProfileJsonAlreadyThere_IsLeft_ABareFolderIsClaimed()
    {
        string dir = Profiles.Directory(_dir, "work");
        Directory.CreateDirectory(dir);
        byte[] theirs = "{ \"LlmModel\": \"theirs\" }"u8.ToArray();
        File.WriteAllBytes(Path.Combine(dir, Profiles.FileName), theirs);

        Assert.False(Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "mine" }));
        Assert.Equal(theirs, File.ReadAllBytes(Path.Combine(dir, Profiles.FileName)));
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFileSystemEntries(dir).Select(Path.GetFileName));

        string bare = Profiles.Directory(_dir, "bare");
        Directory.CreateDirectory(bare);
        Assert.True(Profiles.Create(_dir, "bare", new AppSettingsData { LlmModel = "seeded" }));
        Assert.Contains("\"LlmModel\": \"seeded\"", File.ReadAllText(Path.Combine(bare, Profiles.FileName)));
    }

    [Fact]
    public void Create_RefusesABadName()
    {
        Assert.Throws<ArgumentException>(() => Profiles.Create(_dir, "add", new AppSettingsData()));
        Assert.Throws<ArgumentException>(() => Profiles.Delete(_dir, "../x"));
        Assert.Throws<ArgumentException>(() => Profiles.CopySidekickFiles(_dir, _dir, "add"));
    }

    [Fact]
    public void SidekickFiles_AreTheOwnersFileNames_InOrder_EachWithAWord()
    {
        Assert.Equal(
            new[] { MemoryStore.FileName, PersonaFile.FileName, OperataFile.FileName, VocaliaFile.FileName, McpConfigFile.FileName, SavedPrompts.FileName },
            Profiles.SidekickFiles);
        Assert.Equal("memories", Profiles.Describe("memory.json"));
        Assert.Equal("persona", Profiles.Describe("persona.md"));
        Assert.Equal("operating rules", Profiles.Describe("operata.md"));
        Assert.Equal("voice directive", Profiles.Describe("vocalia.md"));
        Assert.Equal("MCP servers", Profiles.Describe("mcp.json"));
        Assert.Equal("prompts", Profiles.Describe("prompts.json"));
        Assert.Equal("", Profiles.Describe(Profiles.FileName));
    }

    [Fact]
    public void ConfigPaths_AreTheProfilesConfigsFolder_AndSidekickFilesSplitByKind()
    {
        string profile = Path.Combine(@"D:\home", Profiles.DirectoryName, "work");

        Assert.Equal(Path.Combine(profile, "configs"), Profiles.ConfigsDirectory(profile));
        Assert.Equal(Path.Combine(profile, "configs", "memory.json"), Profiles.ConfigPath(profile, "memory.json"));
        Assert.Equal(Path.Combine(profile, "configs", MemoryStore.FileName), Profiles.SidekickFilePath(profile, MemoryStore.FileName));
        Assert.Equal(Path.Combine(profile, "configs", McpConfigFile.FileName), Profiles.SidekickFilePath(profile, McpConfigFile.FileName));
        Assert.Equal(Path.Combine(profile, "configs", SavedPrompts.FileName), Profiles.SidekickFilePath(profile, SavedPrompts.FileName));
        Assert.Equal(Path.Combine(profile, PersonaFile.FileName), Profiles.SidekickFilePath(profile, PersonaFile.FileName));
        Assert.Equal(Path.Combine(profile, OperataFile.FileName), Profiles.SidekickFilePath(profile, OperataFile.FileName));
        Assert.Equal(Path.Combine(profile, VocaliaFile.FileName), Profiles.SidekickFilePath(profile, VocaliaFile.FileName));
    }

    /// <summary>
    /// Every profile settings file lives in <c>&lt;profile&gt;\configs</c> (2026-10-16, the user's call): each family's profile file, each
    /// profile store's file and the browser's history; the home's own files in <c>&lt;home&gt;\configs</c> (later the same day, no migration).
    /// </summary>
    [Fact]
    public void EveryProfileSettingsFile_IsInConfigs_AndEveryGlobalOneInTheHomesConfigs()
    {
        string home = Path.GetFullPath(_dir);
        string profile = Profiles.Directory(home, "work");
        string configs = Profiles.ConfigsDirectory(profile);

        var profileFiles = new[]
        {
            Sql.SqlConfigFile.ProfilePath(profile), Oracle.OracleConfigFile.ProfilePath(profile), MySql.MySqlConfigFile.ProfilePath(profile),
            Postgres.PostgresConfigFile.ProfilePath(profile), Sqlite.SqliteConfigFile.ProfilePath(profile), DuckDb.DuckDbConfigFile.ProfilePath(profile), Unc.UncConfigFile.ProfilePath(profile),
            EventLog.EventLogConfigFile.ProfilePath(profile), ActiveDirectory.DirectoryConfigFile.ProfilePath(profile),
            Services.ServiceConfigFile.Family.ProfilePath(profile), Tasks.TaskConfigFile.Family.ProfilePath(profile), McpConfigFile.ProfilePath(profile),
            new MemoryStore(profile).FilePath, new Bench.BenchHistory(profile).FilePath, new SavedPrompts(profile).FilePath,
            new YouTube.YouTubeLibrary(profile).FilePath, new Viewer.BrowserLinks(profile).FilePath, Viewer.BrowserHistory.PathFor(profile),
            Emojis.EmojiPrefs.PathFor(profile),   // a profile's since 2026-10-17 (the user's ask)
        };
        Assert.Equal(19, profileFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(profileFiles, path => Assert.Equal(configs, Path.GetDirectoryName(path)));

        var globalFiles = new[]
        {
            Sql.SqlConfigFile.GlobalPath(home), Oracle.OracleConfigFile.GlobalPath(home), MySql.MySqlConfigFile.GlobalPath(home),
            Postgres.PostgresConfigFile.GlobalPath(home), Sqlite.SqliteConfigFile.GlobalPath(home), DuckDb.DuckDbConfigFile.GlobalPath(home), Unc.UncConfigFile.GlobalPath(home),
            EventLog.EventLogConfigFile.GlobalPath(home), ActiveDirectory.DirectoryConfigFile.GlobalPath(home),
            Services.ServiceConfigFile.Family.GlobalPath(home), Tasks.TaskConfigFile.Family.GlobalPath(home), McpConfigFile.GlobalPath(home),
        };
        Assert.Equal(12, globalFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(globalFiles, path => Assert.Equal(Profiles.ConfigsDirectory(home), Path.GetDirectoryName(path)));
        Assert.Empty(globalFiles.Intersect(profileFiles, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void CopySidekickFiles_CopiesThePresentOnes_InOrder_AndNothingElse()
    {
        Profiles.Create(_dir, "neon", new AppSettingsData { LlmModel = "old" });
        string source = Profiles.Directory(_dir, "neon");
        new MemoryStore(source).Add("They like tea.");
        File.WriteAllText(Path.Combine(source, VocaliaFile.FileName), "Speak like a pirate.");
        File.WriteAllText(Path.Combine(source, PersonaFile.FileName), "You are Rex.");
        Directory.CreateDirectory(Path.Combine(source, "files"));
        File.WriteAllText(Path.Combine(source, "files", "notes.txt"), "not a sidekick file");
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "new" });

        var copied = Profiles.CopySidekickFiles(source, _dir, "work");

        Assert.Equal(new[] { MemoryStore.FileName, PersonaFile.FileName, VocaliaFile.FileName }, copied);
        string target = Profiles.Directory(_dir, "work");
        Assert.Equal(
            new[] { VocaliaFile.FileName, PersonaFile.FileName, Profiles.FileName }.Order(),
            Directory.GetFiles(target).Select(Path.GetFileName).Order());
        Assert.Equal(new[] { MemoryStore.FileName }, Directory.GetFiles(Profiles.ConfigsDirectory(target)).Select(Path.GetFileName));   // a .json in configs (2026-10-16)
        Assert.Equal(new[] { Profiles.ConfigsDirectoryName }, Directory.GetDirectories(target).Select(Path.GetFileName));
        Assert.Contains("\"LlmModel\": \"new\"", File.ReadAllText(Path.Combine(target, Profiles.FileName)));   // the seed, not the source's settings
        Assert.Equal("You are Rex.", File.ReadAllText(Path.Combine(target, PersonaFile.FileName)));
        Assert.Equal("Speak like a pirate.", File.ReadAllText(Path.Combine(target, VocaliaFile.FileName)));
        Assert.Equal(new[] { "They like tea." }, new MemoryStore(target).Snapshot());
        Assert.Equal("You are Rex.", File.ReadAllText(Path.Combine(source, PersonaFile.FileName)));   // a copy, not a move
    }

    [Fact]
    public void CopySidekickFiles_WithOnly_TakesJustTheNamedOnes()
    {
        Profiles.Create(_dir, "neon", new AppSettingsData());
        string source = Profiles.Directory(_dir, "neon");
        new MemoryStore(source).Add("They like tea.");
        new SavedPrompts(source).Add("Summarize this.", out _);
        File.WriteAllText(Path.Combine(source, PersonaFile.FileName), "You are Rex.");
        Profiles.Create(_dir, "work", new AppSettingsData());

        var copied = Profiles.CopySidekickFiles(source, _dir, "work", Profiles.BasicSidekickFiles);

        // The memories and, since 2026-10-13, the saved prompts: a new profile starts with both.
        Assert.Equal(new[] { MemoryStore.FileName, SavedPrompts.FileName }, copied);
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFiles(Profiles.Directory(_dir, "work")).Select(Path.GetFileName));
        Assert.Equal(
            new[] { MemoryStore.FileName, SavedPrompts.FileName }.Order(),
            Directory.GetFiles(Profiles.ConfigsDirectory(Profiles.Directory(_dir, "work"))).Select(Path.GetFileName).Order());
        Assert.Equal(["Summarize this."], new SavedPrompts(Profiles.Directory(_dir, "work")).List().Select(p => p.Text));
        Assert.Empty(Profiles.CopySidekickFiles(source, _dir, "work2", Array.Empty<string>()));   // nothing named, nothing copied — the directory is made
        Assert.True(Directory.Exists(Profiles.Directory(_dir, "work2")));
    }

    [Fact]
    public void CopySidekickFiles_WithNothingToCopy_IsEmpty()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());

        Assert.Empty(Profiles.CopySidekickFiles(Profiles.Directory(_dir, "neon"), _dir, "work"));   // the default's directory does not even exist
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFiles(Profiles.Directory(_dir, "work")).Select(Path.GetFileName));
    }

    [Fact]
    public void Delete_RemovesTheWholeTree_AndAMissingOneIsNotAnError()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        File.WriteAllText(Path.Combine(Profiles.Directory(_dir, "work"), "memory.json"), "{}");

        Profiles.Delete(_dir, "work");
        Profiles.Delete(_dir, "work");

        Assert.False(Directory.Exists(Profiles.Directory(_dir, "work")));
        Assert.Equal(new[] { "neon" }, Profiles.List(_dir));
    }

    /// <summary>
    /// The delete clears read-only only in the file checkpoints (2026-10-28, review P12-03): a read-only file of the user's own still stops it
    /// and stays read-only, while the checkpoints' read-only objects don't.
    /// </summary>
    [WindowsFact]
    public void Delete_ClearsReadOnly_OnlyInTheCheckpoints()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        string profile = Profiles.Directory(_dir, "work");
        string objects = Path.Combine(profile, NeonSidekick.Files.CheckpointStore.FolderName, "files-0.git", "objects");
        Directory.CreateDirectory(objects);
        string blob = Path.Combine(objects, "ab");
        File.WriteAllText(blob, "x");
        File.SetAttributes(blob, FileAttributes.ReadOnly);
        string keep = Path.Combine(profile, "files", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
        File.WriteAllText(keep, "mine");
        File.SetAttributes(keep, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() => Profiles.Delete(_dir, "work"));
            Assert.True(File.Exists(keep));
            Assert.True(File.GetAttributes(keep).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            File.SetAttributes(keep, FileAttributes.Normal);
        }

        Profiles.Delete(_dir, "work");
        Assert.False(Directory.Exists(profile));
    }

    [Fact]
    public void PresentSidekickFiles_ListsTheOnesThere_InOrder_AndNoneForAMissingDirectory()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        string dir = Profiles.Directory(_dir, "work");
        File.WriteAllText(Path.Combine(dir, VocaliaFile.FileName), "Speak like a pirate.");
        File.WriteAllText(Path.Combine(dir, PersonaFile.FileName), "You are Rex.");
        Directory.CreateDirectory(Path.Combine(dir, "files"));
        File.WriteAllText(Path.Combine(dir, "files", MemoryStore.FileName), "not the sidekick's");
        File.WriteAllText(Path.Combine(dir, McpConfigFile.FileName), McpConfigFile.EmptyText);   // the top, where it lived until 2026-10-16: not read

        Assert.Equal(new[] { PersonaFile.FileName, VocaliaFile.FileName }, Profiles.PresentSidekickFiles(dir));
        Directory.CreateDirectory(Profiles.ConfigsDirectory(dir));
        File.WriteAllText(Profiles.ConfigPath(dir, McpConfigFile.FileName), McpConfigFile.EmptyText);
        Assert.Equal(new[] { PersonaFile.FileName, VocaliaFile.FileName, McpConfigFile.FileName }, Profiles.PresentSidekickFiles(dir));
        Assert.Empty(Profiles.PresentSidekickFiles(Profiles.Directory(_dir, "neon")));
    }

    [Fact]
    public void Reset_WritesTheDefaults_KeepsEverySidekickFile_AndTheSandbox()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { WorkingDirectory = @"C:\elsewhere", TtsOutput = true });
        string dir = Profiles.Directory(_dir, "work");
        new MemoryStore(dir).Add("They like tea.");
        File.WriteAllText(Path.Combine(dir, PersonaFile.FileName), "You are Rex.");
        File.WriteAllText(Path.Combine(dir, OperataFile.FileName), "Answer in haiku.");
        File.WriteAllText(Path.Combine(dir, VocaliaFile.FileName), "Speak like a pirate.");
        File.WriteAllText(McpConfigFile.ProfilePath(dir), McpConfigFile.EmptyText);   // configs made by the memory's save
        new SavedPrompts(dir).Add("Summarize this.", out _);
        Directory.CreateDirectory(Path.Combine(dir, "files", ".trash"));
        File.WriteAllText(Path.Combine(dir, "files", "notes.txt"), "kept");
        File.WriteAllText(Path.Combine(dir, "files", ".trash", "old.txt"), "kept too");

        Profiles.Reset(_dir, "work");

        // The settings alone go back (2026-09-20, the user's call): the memories and the three prompt files stay, like the sandbox.
        Assert.Equal("You are Rex.", File.ReadAllText(Path.Combine(dir, PersonaFile.FileName)));
        Assert.Equal("Answer in haiku.", File.ReadAllText(Path.Combine(dir, OperataFile.FileName)));
        Assert.Equal("Speak like a pirate.", File.ReadAllText(Path.Combine(dir, VocaliaFile.FileName)));
        Assert.Equal(new[] { "They like tea." }, new MemoryStore(dir).Snapshot());
        Assert.Equal(McpConfigFile.EmptyText, File.ReadAllText(McpConfigFile.ProfilePath(dir)));
        Assert.Equal(Profiles.SidekickFiles, Profiles.PresentSidekickFiles(dir));
        string json = File.ReadAllText(Path.Combine(dir, Profiles.FileName));
        Assert.Contains("\"LlmModel\": \"\"", json);
        Assert.Contains("\"WorkingDirectory\": \"\"", json);
        Assert.Contains("\"TtsOutput\": false", json);
        Assert.Equal("kept", File.ReadAllText(Path.Combine(dir, "files", "notes.txt")));
        Assert.Equal("kept too", File.ReadAllText(Path.Combine(dir, "files", ".trash", "old.txt")));
    }

    [Fact]
    public void Reset_KeepsTheUrlsPathsAndKeys_UnlessAll()
    {
        // 2026-09-27, the user's call: the eleven (thirteen since 2026-09-28) settings that describe this machine survive a plain reset; --all takes them too.
        var mine = new AppSettingsData
        {
            LlmUrl = "http://llm:1234/v1",
            LlmModel = "work-model",
            TtsHttpUrl = "http://tts:8880/v1",
            AnthropicApiKey = "dpapi:abc",
            OpenAIApiKey = "dpapi:oa",
            WebBrowserPath = @"C:\Chrome\chrome.exe",
            WebSearchMethod = "searxng",
            WebSearxngUrl = "http://searx:8080",
            ClaudeCodeExecutable = @"C:\bin\claude.exe",
            ObsidianVault = @"D:\Vault",
            ComfyUrl = "http://comfy:8188",
            HomeAssistantUrl = "http://localhost:8123",
            HomeAssistantToken = "dpapi:ha",
            YouTubeApiKey = "dpapi:yt",
            WebMetasearchBraveApiKey = "dpapi:brave",
            HuggingFaceApiKey = "dpapi:hf",
            LlmServers = [new SelfHostedServer("http://192.168.1.101:1234/v1", "gaming PC", "dpapi:llm")],   // the saved servers and their keys (2026-12-09)
            LlmServersPendingKey = "dpapi:pending",
            ModelAvatar = "🦊",
            UserAvatar = "🦉",
            WebUiToken = "dpapi:web",
            ShortcutOffered = true,
            MonitorInputNames = new Dictionary<string, string> { ["ausaa34-uid4355/0f"] = "This PC" },   // this PC's cabling (2026-10-23)
            MonitorInputsHidden = ["ausaa34-uid4355/12"],
            MonitorPcInputs = ["ausaa34-uid4355/0f"],
            MonitorInputsSeen = ["ausaa34-uid4355/0f", "ausaa34-uid4355/11"],
            MonitorSetups = [new("desk", new("extend"), [new("ausaa34-uid4355", "XG27UQDMS", "0f")])],
            MonitorProfileSetup = "desk",
            ShellIsolationHosts = ["192.168.1.20:5432 NAS"],
            ShellIsolationHostsInternet = true,
            TtsOutput = !new AppSettingsData().TtsOutput,
            WorkingDirectory = @"C:\elsewhere",
            SessionRetentionDays = 0,   // keep forever (2026-12-06, review #2: the default 30 purged them after a reset)
        };
        Profiles.Create(_dir, "work", mine);
        string file = Profiles.ProfileFile(_dir, "work");

        Profiles.Reset(_dir, "work");

        var kept = Profiles.ReadProfileFile(file);
        var expected = new AppSettingsData();
        Profiles.KeepOnReset(mine, expected);
        Assert.Equal(JsonSerializer.Serialize(expected, SettingsJsonContext.Default.AppSettingsData), JsonSerializer.Serialize(kept, SettingsJsonContext.Default.AppSettingsData));
        Assert.Equal("http://comfy:8188", kept.ComfyUrl);
        Assert.Equal("dpapi:abc", kept.AnthropicApiKey);   // as stored
        Assert.Equal("dpapi:llm", Assert.Single(kept.LlmServers!).ApiKey);   // the single key joined the list later that day; each server's own since 2026-12-09
        Assert.Equal("dpapi:pending", kept.LlmServersPendingKey);
        Assert.Equal("", kept.WorkingDirectory);
        Assert.Equal("dpapi:ha", kept.HomeAssistantToken);   // the Home Assistant pair (2026-09-28)
        Assert.Equal("dpapi:oa", kept.OpenAIApiKey);   // the OpenAI API key (2026-10-03)
        Assert.Equal("dpapi:yt", kept.YouTubeApiKey);   // the YouTube API key (2026-10-05, the user's ask)
        Assert.Equal("dpapi:brave", kept.WebMetasearchBraveApiKey);   // the Brave API key (2026-11-07), as the other keys
        Assert.Equal("dpapi:hf", kept.HuggingFaceApiKey);   // the Hugging Face API key (2026-12-05), as the other keys
        Assert.Equal("🦊", kept.ModelAvatar);   // the profile's face (2026-10-10)
        Assert.Equal("🦉", kept.UserAvatar);    // the user's own (2026-10-12)
        Assert.Equal("dpapi:web", kept.WebUiToken);   // the Web UI's token (2026-10-14): a signed-in phone stays signed in
        Assert.True(kept.ShortcutOffered);   // the profile was asked for its shortcut (2026-10-16)
        Assert.Equal("This PC", kept.MonitorInputNames!["ausaa34-uid4355/0f"]);   // the monitors' input names and hidden inputs (2026-10-23)
        Assert.Equal(["ausaa34-uid4355/12"], kept.MonitorInputsHidden);
        Assert.Equal(["ausaa34-uid4355/0f"], kept.MonitorPcInputs);   // this PC's inputs, the same cabling (later on 2026-10-23)
        Assert.Equal(["ausaa34-uid4355/0f", "ausaa34-uid4355/11"], kept.MonitorInputsSeen);   // what the monitors last reported (2026-10-27)
        Assert.Equal("desk", Assert.Single(kept.MonitorSetups!).Name);   // this PC's saved monitor setups (2026-11-30); the profile's pick among them is a plain setting
        Assert.Null(kept.MonitorProfileSetup);
        Assert.Equal(0, kept.SessionRetentionDays);   // review #2
        Assert.Equal(33, Profiles.ResetKeptSettings.Length);   // the isolation hosts 2026-12-24, their internet switch 2026-12-25; the hosted providers' keys 2026-12-11; the LLM servers and the pending key 2026-12-09; the session retention 2026-12-06;   // the Hugging Face API key 2026-12-05, the monitors' input names and hidden inputs 2026-10-23, this PC's inputs later that day, the inputs seen 2026-10-27, the Brave API key 2026-11-07, the monitor setups 2026-11-30, the shell isolation read folders later that day
        Assert.True(kept.ShellIsolationHostsInternet);   // the hosts' switch, whose firewall rules were made with them (2026-12-25)
        Assert.Contains(nameof(AppSettingsData.ShellIsolationHostsInternet), Profiles.ResetKeptSettings);
        Assert.Contains(nameof(AppSettingsData.ShellIsolationHosts), Profiles.ResetKeptSettings);   // this network's machines, and the firewall rules made for them (2026-12-24)
        Assert.Contains(nameof(AppSettingsData.ShellIsolationReadFolders), Profiles.ResetKeptSettings);   // this PC's paths, kept on a plain reset (2026-11-30); isolation itself goes back to off
        Assert.DoesNotContain(nameof(AppSettingsData.WebMetasearchEngines), Profiles.ResetKeptSettings);   // nothing hard to re-enter: a reset turns all five back on (2026-11-06, the user's call)
        Assert.DoesNotContain(nameof(AppSettingsData.WebMetasearchSafeSearch), Profiles.ResetKeptSettings);   // and returns it to off

        Profiles.Create(_dir, "home", mine);
        Profiles.Reset(_dir, "home", all: true);
        Assert.Equal(JsonSerializer.Serialize(new AppSettingsData(), SettingsJsonContext.Default.AppSettingsData), File.ReadAllText(Profiles.ProfileFile(_dir, "home")));
    }

    [Fact]
    public void Reset_KeepsTheEmbeddedSwitch_WithAnEmbeddedUrl()
    {
        // 2026-10-22, a review: off by default since 2026-10-21, a reset kept the embedded URL and model and took the switch away.
        Profiles.Create(_dir, "work", new AppSettingsData { LlmUrl = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl.ToString(), LlmModel = "gemma", EmbeddedLlmServer = true });
        Profiles.Create(_dir, "home", new AppSettingsData { LlmUrl = "http://llm:1234/v1", EmbeddedLlmServer = true });

        Profiles.Reset(_dir, "work");
        Profiles.Reset(_dir, "home");

        Assert.True(Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work")).EmbeddedLlmServer);
        Assert.False(Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "home")).EmbeddedLlmServer);   // another URL: the default, as before
    }

    [Fact]
    public void Reset_KeepsDockerServers_WithAContainersUrl()
    {
        // 2026-11-21, the user's call: a reset kept the container's URL and took the switch and the list away, so the reconnect stopped
        // the container in use. Each clause of the rule fails once below, and --all keeps nothing.
        static AppSettingsData Seed(string url, bool on = true, string listed = "sglang_a") => new()
        {
            LlmUrl = url, DockerServers = on, DockerServerContainers = [listed, "vllm_b"], DockerEnginePipe = "other_engine",
        };
        string sentinel = NeonSidekick.Docker.DockerEndpoint.BaseUrl("sglang_a").ToString();
        var defaults = new AppSettingsData();
        foreach (var (name, seed) in new[] { ("sentinel", Seed(sentinel)), ("typed", Seed("docker:sglang_a")) })
        {
            Profiles.Create(_dir, name, seed);
            Profiles.Reset(_dir, name);
            var kept = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, name));
            Assert.True(kept.DockerServers, name);
            Assert.Equal(["sglang_a", "vllm_b"], kept.DockerServerContainers);
            Assert.Equal("other_engine", kept.DockerEnginePipe);
        }

        foreach (var (name, seed) in new[]
        {
            ("other", Seed("http://llm:1234/v1")),        // another URL
            ("unlisted", Seed(sentinel, listed: "sglang_c")),   // the container isn't on the list
            ("off", Seed(sentinel, on: false)),            // the switch off
        })
        {
            Profiles.Create(_dir, name, seed);
            Profiles.Reset(_dir, name);
            var kept = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, name));
            Assert.Equal(defaults.DockerServers, kept.DockerServers);
            Assert.Equal(defaults.DockerServerContainers, kept.DockerServerContainers);
            Assert.Equal(defaults.DockerEnginePipe, kept.DockerEnginePipe);
        }

        Profiles.Create(_dir, "all", Seed(sentinel));
        Profiles.Reset(_dir, "all", all: true);
        Assert.Equal(JsonSerializer.Serialize(defaults, SettingsJsonContext.Default.AppSettingsData), File.ReadAllText(Profiles.ProfileFile(_dir, "all")));
    }

    [Fact]
    public void Reset_ACorruptFile_GoesToTheDefaultsWhole()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, "work"));
        File.WriteAllText(Profiles.ProfileFile(_dir, "work"), "{ not json");

        Profiles.Reset(_dir, "work");

        Assert.Equal(JsonSerializer.Serialize(new AppSettingsData(), SettingsJsonContext.Default.AppSettingsData), File.ReadAllText(Profiles.ProfileFile(_dir, "work")));
    }

    [Fact]
    public void Reset_WithNoDirectory_CreatesItWithTheDefaults()
    {
        Profiles.Reset(_dir, "neon");

        string dir = Profiles.Directory(_dir, "neon");
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFiles(dir).Select(Path.GetFileName));
        Assert.Empty(Directory.GetDirectories(dir));
        Assert.Equal(new[] { "neon" }, Profiles.List(_dir));
    }

    [Fact]
    public void Reset_RefusesABadName()
    {
        Assert.Throws<ArgumentException>(() => Profiles.Reset(_dir, "reset"));
        Assert.False(Directory.Exists(Profiles.Root(_dir)));
    }

    // ── CopySettings (2026-09-28, /profile push and pull) ───────────────────

    [Fact]
    public void CopySettings_CopiesEverySetting_ButTheTargetsWorkingDirectory_AndNoSidekickFile()
    {
        Profiles.Create(_dir, "home", new AppSettingsData { LlmModel = "home-model", LlmServers = [new("http://10.0.0.5:8000/v1", ApiKey: "dpapi:AQA")], SessionNamingMode = "first-line", WorkingDirectory = @"C:\home-sandbox", ModelAvatar = "🦊", ShortcutOffered = true });
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", WorkingDirectory = @"C:\work-sandbox", ModelAvatar = "🐙" });
        File.WriteAllText(Path.Combine(Profiles.Directory(_dir, "home"), PersonaFile.FileName), "You are Rex.");

        Profiles.CopySettings(_dir, "home", "work");

        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal("home-model", work.LlmModel);
        Assert.Equal("dpapi:AQA", Assert.Single(work.LlmServers!).ApiKey);   // as stored (each server's own key since 2026-12-09)
        Assert.Equal("first-line", work.SessionNamingMode);
        Assert.Equal(@"C:\work-sandbox", work.WorkingDirectory);
        Assert.Equal("🐙", work.ModelAvatar);   // the target's own face (2026-10-10)
        Assert.Null(work.ShortcutOffered);       // the target's own flag (2026-10-16): still not asked
        Assert.Equal(new[] { Profiles.FileName }, Directory.GetFiles(Profiles.Directory(_dir, "work")).Select(Path.GetFileName));
        Assert.Equal("home-model", Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "home")).LlmModel);   // the source untouched
    }

    /// <summary>A profile with sessions but no profile.json reads as loading it would (2026-12-07, review #28): every session kept.</summary>
    [Fact]
    public void ReadProfileFile_AMissingFile_InAFolderWithSessions_KeepsEverySession()
    {
        string dir = Profiles.Directory(_dir, "work");
        Directory.CreateDirectory(Path.Combine(dir, Sessions.SessionStore.FolderName));
        File.WriteAllText(Path.Combine(dir, Sessions.SessionStore.FolderName, Sessions.SessionStore.FileName), "");

        Assert.Equal(0, Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work")).SessionRetentionDays);
        Assert.Equal(AppSettingsData.DefaultSessionRetentionDays, Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "neon")).SessionRetentionDays);
    }

    /// <summary>A copy keeps the target's session retention (2026-12-07, review #29): it must never shorten it and so delete its sessions.</summary>
    [Fact]
    public void CopySettings_KeepsTheTargetsSessionRetention()
    {
        Profiles.Create(_dir, "home", new AppSettingsData { LlmModel = "home-model", SessionRetentionDays = 30 });
        Profiles.Create(_dir, "work", new AppSettingsData { SessionRetentionDays = 0 });

        Profiles.CopySettings(_dir, "home", "work");

        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal("home-model", work.LlmModel);
        Assert.Equal(0, work.SessionRetentionDays);
    }

    [Fact]
    public void CopySettings_AMissingSource_IsTheDefaults()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", WorkingDirectory = @"C:\work-sandbox" });

        Profiles.CopySettings(_dir, "neon", "work");

        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal(new AppSettingsData().LlmModel, work.LlmModel);
        Assert.Equal(@"C:\work-sandbox", work.WorkingDirectory);
    }

    [Fact]
    public void CopySettings_ACorruptSource_Throws_AndTheTargetIsLeftAlone()
    {
        Profiles.Create(_dir, "home", new AppSettingsData());
        File.WriteAllText(Profiles.ProfileFile(_dir, "home"), "{ not json");
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        string before = File.ReadAllText(Profiles.ProfileFile(_dir, "work"));

        Assert.ThrowsAny<JsonException>(() => Profiles.CopySettings(_dir, "home", "work"));

        Assert.Equal(before, File.ReadAllText(Profiles.ProfileFile(_dir, "work")));
    }

    [Fact]
    public void CopySettings_ACorruptTarget_IsOverwritten_NothingKept()
    {
        Profiles.Create(_dir, "home", new AppSettingsData { LlmModel = "home-model", WorkingDirectory = @"C:\home-sandbox" });
        Directory.CreateDirectory(Profiles.Directory(_dir, "work"));
        File.WriteAllText(Profiles.ProfileFile(_dir, "work"), "{ not json");

        Profiles.CopySettings(_dir, "home", "work");

        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal("home-model", work.LlmModel);
        Assert.Equal("", work.WorkingDirectory);
    }

    [Fact]
    public void CopySettings_IntoALogicalDefault_CreatesItsFolderAndFile()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });

        Profiles.CopySettings(_dir, "work", "neon");

        Assert.Equal("work-model", Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "neon")).LlmModel);
    }

    [Fact]
    public void CopySettings_RefusesABadName()
    {
        Assert.Throws<ArgumentException>(() => Profiles.CopySettings(_dir, "push", "work"));
        Assert.Throws<ArgumentException>(() => Profiles.CopySettings(_dir, "work", "../x"));
        Assert.False(Directory.Exists(Profiles.Root(_dir)));
    }

    [Fact]
    public void DeleteRefusal_GuardsTheDefaultAndTheCurrent()
    {
        Assert.Equal(Profiles.DefaultUndeletable, Profiles.DeleteRefusal("Neon", "work"));
        Assert.Equal(Profiles.CurrentUndeletable("Work"), Profiles.DeleteRefusal("Work", "work"));
        Assert.Null(Profiles.DeleteRefusal("other", "work"));
        Assert.Null(Profiles.DeleteRefusal("default", "work"));   // an ordinary name since 2026-10-09
    }

    [Fact]
    public void Rename_MovesTheWholeTree()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        string old = Profiles.Directory(_dir, "work");
        File.WriteAllText(Path.Combine(old, "memory.json"), "{}");
        File.WriteAllText(Path.Combine(old, "persona.md"), "You are Rex.");
        Directory.CreateDirectory(Path.Combine(old, "files", ".trash"));
        File.WriteAllText(Path.Combine(old, "files", "doc.txt"), "kept");
        File.WriteAllText(Path.Combine(old, "files", ".trash", "old.txt"), "binned");

        Profiles.Rename(_dir, "work", "office");

        string moved = Profiles.Directory(_dir, "office");
        Assert.False(Directory.Exists(old));
        Assert.Contains("\"LlmModel\": \"work-model\"", File.ReadAllText(Profiles.ProfileFile(_dir, "office")));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(moved, "memory.json")));
        Assert.Equal("You are Rex.", File.ReadAllText(Path.Combine(moved, "persona.md")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(moved, "files", "doc.txt")));
        Assert.Equal("binned", File.ReadAllText(Path.Combine(moved, "files", ".trash", "old.txt")));
        Assert.Equal(new[] { "neon", "office" }, Profiles.List(_dir));
    }

    [Fact]
    public void Rename_RefusesABadName_EitherSide()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());

        Assert.Throws<ArgumentException>(() => Profiles.Rename(_dir, "../work", "office"));
        Assert.Throws<ArgumentException>(() => Profiles.Rename(_dir, "work", "rename"));
        Assert.Throws<ArgumentException>(() => Profiles.Rename(_dir, "work", "bad name"));
        Assert.True(Directory.Exists(Profiles.Directory(_dir, "work")));
    }

    [Fact]
    public void Rename_OntoAnExistingDirectory_ThrowsIO_AndMovesNothing()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        Profiles.Create(_dir, "office", new AppSettingsData());

        Assert.Throws<IOException>(() => Profiles.Rename(_dir, "work", "office"));
        Assert.Equal(new[] { "neon", "office", "work" }, Profiles.List(_dir));
    }

    [Fact]
    public void RenameRefusal_GuardsTheDefaultAndTheCurrent()
    {
        Assert.Equal(Profiles.DefaultUnrenamable, Profiles.RenameRefusal("Neon", "work"));
        Assert.Equal(Profiles.CurrentUnrenamable("Work"), Profiles.RenameRefusal("Work", "work"));
        Assert.Null(Profiles.RenameRefusal("other", "work"));
    }

    [Fact]
    public void ResetRefusal_GuardsTheDefaultFromAnotherProfile_Only()
    {
        Assert.Equal(Profiles.DefaultUnresettable, Profiles.ResetRefusal("Neon", "work"));
        Assert.Null(Profiles.ResetRefusal("NEON", "neon"));   // the default resets itself
        Assert.Null(Profiles.ResetRefusal("Work", "work"));         // the loaded one may reset
        Assert.Null(Profiles.ResetRefusal("work", "neon"));      // and any other from anywhere
    }
    [Fact]
    public void CreateDeleteRename_EachLogOneLine()
    {
        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == AppSettings.Category && e.Level == NeonSidekick.Diagnostics.DiagnosticLevel.Info && e.Message.EndsWith(".", StringComparison.Ordinal) && (e.Message.StartsWith("Created profile", StringComparison.Ordinal) || e.Message.StartsWith("Deleted profile", StringComparison.Ordinal) || e.Message.StartsWith("Renamed profile", StringComparison.Ordinal))) lines.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            Profiles.Create(_dir, "work", new AppSettingsData());
            Profiles.Rename(_dir, "work", "play");
            Profiles.Delete(_dir, "play");
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal(["Created profile \"work\".", "Renamed profile \"work\" to \"play\".", "Deleted profile \"play\"."], lines);
    }
}
