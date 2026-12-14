using System.Net;
using NeonSidekick.App;
using NeonSidekick.Comfy;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/comfy doctor</c>'s report (2026-12-13, the user's ask and the approved mockups): the facts, the checklist (offered rows, hidden ones
/// folded, stale names, skipped files, the try), each no-server shape, and the width; its parsers, its picture count and the client's reads.
/// </summary>
public sealed class ComfyDoctorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-comfy-doctor-" + Guid.NewGuid().ToString("N"));

    public ComfyDoctorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private const string Url = "http://192.168.1.229:8188";

    private const string Graph = "{\"3\":{\"class_type\":\"KSampler\",\"inputs\":{\"seed\":\"{{seed}}\"}},\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}}}";

    /// <summary>A workflow as the catalog makes one: <paramref name="name"/>, the graph's placeholders, 1216×832.</summary>
    internal static ComfyWorkflow Workflow(string name, string graph = Graph, IReadOnlyList<string>? words = null, IReadOnlyList<string>? lorasOff = null) =>
        new(name, Path.Combine("x", name + ".json"), graph, ComfyWorkflow.FindPlaceholders(graph), Family: ComfyFamily.Pony, Width: 1216, Height: 832, Steps: 30,
            TriggerWords: words, LorasOff: lorasOff);

    /// <summary>The facts of a server that answered, every workflow checked clean unless <paramref name="findings"/> says otherwise.</summary>
    internal static ComfyDoctorFacts Facts(IReadOnlyList<ComfyWorkflow> workflows, IReadOnlyList<string> offered, IReadOnlyDictionary<string, IReadOnlyList<string>>? findings = null,
        bool answered = true, string? url = Url, IReadOnlyList<ComfyWorkflowProblem>? problems = null, IReadOnlyList<string>? stale = null, bool toolsOn = true,
        int? pictures = 412, IReadOnlySet<string>? partial = null, ComfyDoctorTry? tried = null)
    {
        var all = workflows.ToDictionary(w => w.Name, w => findings?.GetValueOrDefault(w.Name) ?? (IReadOnlyList<string>)[], StringComparer.OrdinalIgnoreCase);
        return new ComfyDoctorFacts(url,
            url is not null && answered ? new ComfyServerStats("0.48.2", "3.13.12", [new ComfyDevice("cuda:0 NVIDIA GeForce RTX 5060 Ti : cudaMallocAsync", 8.1 * 1073741824, 15.9 * 1073741824)]) : null,
            url is not null && !answered ? "Error: ComfyUI at " + url + " did not answer: refused" : null,
            url is not null && answered ? new ComfyQueue(0, 0) : null, null, toolsOn, workflows, problems ?? [], offered, stale ?? [],
            [@"C:\home\profiles\neon\configs\comfy", @"C:\home\configs\comfy"], @"C:\home\profiles\neon\images\comfy", pictures, 1_288_490_189,
            url is not null && answered ? all : null, partial ?? new HashSet<string>(), tried);
    }

    private static IReadOnlyList<string> Plain(ShellReport report) => report.Lines.Select(l => l.Plain).ToList();

    [Fact]
    public void ANormalReport_TheFacts_ThenOfferedRows_HiddenFolded_AHiddenFindingBrokenOut()
    {
        var workflows = new[]
        {
            Workflow("in_pony_v20_txt2img", lorasOff: ["a", "b", "c", "d", "e"]),
            Workflow("hidden_one"),
            Workflow("hidden_two"),
            Workflow("juggernautxl_ragnarok_txt2img"),
        };
        string finding = "node 4 CheckpointLoaderSimple.ckpt_name: 'juggernautXL_ragnarokBy.safetensors' is not on the server's list";
        var report = ComfyDoctor.Build(Facts(workflows, ["in_pony_v20_txt2img"], new Dictionary<string, IReadOnlyList<string>> { ["juggernautxl_ragnarok_txt2img"] = [finding] }), copyGlyphs: true);
        var lines = Plain(report);

        Assert.Equal("🎨 ComfyUI doctor · " + Url, report.HeadingPlain);
        Assert.Contains(lines, l => l.StartsWith("  Server ", StringComparison.Ordinal) && l.EndsWith("ComfyUI 0.48.2 · Python 3.13.12", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  GPU ", StringComparison.Ordinal) && l.EndsWith("NVIDIA GeForce RTX 5060 Ti · 8.1 of 15.9 GB VRAM free", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  Queue ", StringComparison.Ordinal) && l.EndsWith("idle", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  Tools ", StringComparison.Ordinal) && l.EndsWith("on · 1 of 4 workflows offered", StringComparison.Ordinal));
        var output = report.Lines.Single(l => l.Plain.StartsWith("  Output ", StringComparison.Ordinal));
        Assert.EndsWith("412 pictures · " + NeonSidekick.Files.FileText.Size(1_288_490_189), output.Plain);
        Assert.Equal(@"C:\home\profiles\neon\images\comfy", output.Copy);
        Assert.Equal(@"C:\home\configs\comfy", report.Lines.Last(l => l.Copy is not null && l.Copy.EndsWith(@"configs\comfy", StringComparison.Ordinal)).Copy);

        Assert.Contains(lines, l => l.StartsWith("  ✓ in_pony_v20_txt2img ", StringComparison.Ordinal) && l.Contains("pony · text → image · 1216×832", StringComparison.Ordinal) && l.EndsWith("ok", StringComparison.Ordinal));
        Assert.Contains("    └ 5 LoRAs off", lines);
        Assert.Contains(lines, l => l.StartsWith("  ✓ 2 hidden workflows ", StringComparison.Ordinal) && l.Contains(ComfyText.DoctorCheckedAgainst, StringComparison.Ordinal));
        var broken = report.Lines.Single(l => l.Plain.StartsWith("  ✗ juggernautxl_ragnarok_txt2img ", StringComparison.Ordinal));
        Assert.True(broken.Warning);
        Assert.Contains(" · hidden ", broken.Plain);
        Assert.EndsWith("1 finding", broken.Plain);
        Assert.Contains("    └ " + finding, lines);
    }

    [Fact]
    public void ShapeRows_AStaleName_ASkippedOfferedFile_ANoSeedNote_TheTriggerWords()
    {
        var noSeed = Workflow("plain", "{\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}}}", words: ["xyz_style", "glowing eyes"]);
        var report = ComfyDoctor.Build(Facts([noSeed], ["plain", "old_flux_dev", "sdxl_inpaint"], stale: ["old_flux_dev"],
            problems: [new ComfyWorkflowProblem(Path.Combine("x", "sdxl_inpaint.json"), "has a gap in its image placeholders")]), copyGlyphs: true);
        var lines = Plain(report);

        Assert.Contains("    └ " + ComfyText.DoctorNoSeed, lines);
        Assert.Contains("    └ trigger words: xyz_style, glowing eyes", lines);
        var stale = report.Lines.Single(l => l.Plain.StartsWith("  – old_flux_dev ", StringComparison.Ordinal));
        Assert.EndsWith(ComfyText.DoctorStaleDetail, stale.Plain);
        Assert.False(stale.Warning);   // nothing is broken: the model never sees the name
        var note = report.Lines[report.Lines.ToList().IndexOf(stale) + 1];
        Assert.Equal("    └ " + ComfyText.DoctorStaleNote, note.Plain);
        Assert.Equal(ComfyText.DoctorOfferedAction, note.Action);
        var skipped = report.Lines.Single(l => l.Plain.StartsWith("  ✗ sdxl_inpaint.json ", StringComparison.Ordinal));
        Assert.Contains("skipped · offered", skipped.Plain);
        Assert.EndsWith(ComfyText.DoctorNo, skipped.Plain);
        Assert.Contains("    └ it has a gap in its image placeholders", lines);

        // Without the pane, nothing clicks.
        Assert.All(ComfyDoctor.Build(Facts([noSeed], ["plain", "old_flux_dev"], stale: ["old_flux_dev"]), copyGlyphs: false).Lines, l => Assert.Null(l.Action));
    }

    [Fact]
    public void NoUrl_TheHeading_AWarningServerRow_TheHint_NoGpuOrQueue_NothingChecked()
    {
        var report = ComfyDoctor.Build(Facts([Workflow("w")], ["w"], url: null, tried: new ComfyDoctorTry("w", 512, 352, 8, NotRun: ComfyText.DoctorNoUrl)), copyGlyphs: true);
        var lines = Plain(report);

        Assert.Equal("🎨 ComfyUI doctor · " + ComfyText.DoctorNoUrl, report.HeadingPlain);
        var server = report.Lines.Single(l => l.Plain.StartsWith("  Server ", StringComparison.Ordinal));
        Assert.True(server.Warning);
        var hint = report.Lines[report.Lines.ToList().IndexOf(server) + 1];
        Assert.EndsWith("└ " + ComfyText.DoctorNoUrlHint, hint.Plain);
        Assert.Equal("/tools comfy", hint.Action);
        Assert.Equal(ChatScreen.ComfyToolsLine, hint.Action);
        Assert.DoesNotContain(lines, l => l.StartsWith("  GPU", StringComparison.Ordinal) || l.StartsWith("  Queue", StringComparison.Ordinal));
        Assert.True(report.Lines.Single(l => l.Plain.StartsWith("  Tools ", StringComparison.Ordinal)).Warning);   // on and offered: the model gets no tool
        Assert.Contains(lines, l => l.StartsWith("  – w ", StringComparison.Ordinal) && l.EndsWith(ComfyText.DoctorNotChecked, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  – try ", StringComparison.Ordinal) && l.EndsWith("not run: no URL set", StringComparison.Ordinal));

        // Off, the Tools row is a plain fact, never a warning.
        var off = ComfyDoctor.Build(Facts([Workflow("w")], ["w"], url: null, toolsOn: false), copyGlyphs: true);
        var tools = off.Lines.Single(l => l.Plain.StartsWith("  Tools ", StringComparison.Ordinal));
        Assert.False(tools.Warning);
        Assert.EndsWith(ComfyText.DoctorToolsOff, tools.Plain);
    }

    [Fact]
    public void AFreshInstall_TheNoneYetRow_ItsNoteOpensTheManager_NoPicturesYet()
    {
        var report = ComfyDoctor.Build(Facts([], [], url: null, pictures: null), copyGlyphs: true);
        var lines = Plain(report);

        var none = report.Lines.Single(l => l.Plain.StartsWith("  – workflows ", StringComparison.Ordinal));
        Assert.EndsWith(ComfyText.DoctorNoneYet, none.Plain);
        var note = report.Lines[report.Lines.ToList().IndexOf(none) + 1];
        Assert.Equal("    └ " + ComfyText.DoctorAddWorkflowNote, note.Plain);
        Assert.Equal(ComfyText.DoctorOfferedAction, note.Action);
        Assert.Contains(lines, l => l.StartsWith("  Output ", StringComparison.Ordinal) && l.EndsWith(ComfyText.DoctorNoPicturesYet, StringComparison.Ordinal));
    }

    [Fact]
    public void NoAnswer_TheReason_WorkflowsNotChecked_ShapeRowsKept_APartialReadNotFullyChecked()
    {
        var report = ComfyDoctor.Build(Facts([Workflow("w")], ["w", "gone"], answered: false, stale: ["gone"]), copyGlyphs: true);
        var lines = Plain(report);

        var server = report.Lines.Single(l => l.Plain.StartsWith("  Server ", StringComparison.Ordinal));
        Assert.True(server.Warning);
        Assert.EndsWith("ComfyUI at " + Url + " did not answer: refused", server.Plain);   // the client's sentence without its "Error: "
        Assert.Contains(lines, l => l.StartsWith("  – w ", StringComparison.Ordinal) && l.EndsWith(ComfyText.DoctorNotCheckedNoAnswer, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  – gone ", StringComparison.Ordinal));

        var partial = ComfyDoctor.Build(Facts([Workflow("w")], ["w"], partial: new HashSet<string>(["w"])), copyGlyphs: true);
        Assert.Contains(Plain(partial), l => l.StartsWith("  – w ", StringComparison.Ordinal) && l.EndsWith(ComfyText.DoctorNotFullyChecked, StringComparison.Ordinal));
    }

    [Fact]
    public void TheTryRow_RanWithItsCopyingNote_Failed_NotRun()
    {
        string path = @"C:\Users\x\AppData\Local\Temp\NeonSidekick\pictures\comfy-test\w-1.png";
        var ran = ComfyDoctor.Build(Facts([Workflow("w")], ["w"], tried: new ComfyDoctorTry("w", 512, 352, 8, 6.44, Path: path)), copyGlyphs: true);
        var row = ran.Lines.Single(l => l.Plain.StartsWith("  ✓ try ", StringComparison.Ordinal));
        Assert.Contains("w · 512×352 · 8 steps", row.Plain);
        Assert.EndsWith("ran 6.4 s", row.Plain);
        var note = ran.Lines[^1];
        Assert.Equal("    └ " + path, note.Plain);
        Assert.Equal(path, note.Copy);

        var failed = ComfyDoctor.Build(Facts([Workflow("w")], ["w"], tried: new ComfyDoctorTry("w", 512, 352, 8, 1, Error: "Error: ComfyUI said no")), copyGlyphs: true);
        Assert.Contains(Plain(failed), l => l.StartsWith("  ✗ try ", StringComparison.Ordinal) && l.EndsWith(ComfyText.DoctorFailed, StringComparison.Ordinal));
        Assert.Equal("    └ ComfyUI said no", failed.Lines[^1].Plain);
        Assert.True(failed.Lines[^1].Warning);
    }

    [Fact]
    public void DoctorCopyNoteLine_KeepsTheTree_TheGlyphOnlyWithThePane_CutsInTheMiddle_CopiesWhole()
    {
        string path = @"C:\a\very\long\folder\name\that\goes\on\and\on\and\on\and\on\and\on\picture.png";
        var line = ShellText.DoctorCopyNoteLine(4, path, copyGlyphs: true);

        Assert.Equal("    └ " + path, line.Plain);
        Assert.Equal(path, line.Copy);
        string wide = line.MarkupAt(200);
        Assert.Contains(CodeFoldText.CopyGlyph, wide);
        Assert.Contains(Spectre.Console.Markup.Escape(path), wide);
        string narrow = Spectre.Console.Markup.Remove(line.MarkupAt(40));
        Assert.True(TextCells.Width(narrow) <= 39, narrow);
        Assert.EndsWith("picture.png", narrow);
        Assert.DoesNotContain(CodeFoldText.CopyGlyph, ShellText.DoctorCopyNoteLine(4, path, copyGlyphs: false).MarkupAt(200));
    }

    [Fact]
    public void EveryLine_FitsA120ColumnWindow_WithASixtyCharacterName()
    {
        string name = new('n', 60);
        string finding = "node 4 CheckpointLoaderSimple.ckpt_name: '" + new string('x', 120) + ".safetensors' is not on the server's list";
        var report = ComfyDoctor.Build(Facts([Workflow(name)], [name], new Dictionary<string, IReadOnlyList<string>> { [name] = [finding] },
            tried: new ComfyDoctorTry(name, 512, 352, 8, 2, Path: @"C:\" + new string('p', 200) + ".png")), copyGlyphs: true);

        Assert.All(report.Lines, l => Assert.True(TextCells.Width(Spectre.Console.Markup.Remove(l.MarkupAt(120))) <= 119, l.Plain));
    }

    [Theory]
    [InlineData("cuda:0 NVIDIA GeForce RTX 4090 : cudaMallocAsync", "NVIDIA GeForce RTX 4090")]
    [InlineData("NVIDIA GeForce RTX 4090", "NVIDIA GeForce RTX 4090")]
    [InlineData("mps:1 Apple M3", "Apple M3")]
    [InlineData("cuda:0 : native", "cuda:0")]
    public void GpuName_DropsTheDeviceAndTheAllocator(string raw, string shown) => Assert.Equal(shown, ComfyDoctor.GpuName(raw));

    [Fact]
    public void ServerStats_ReadsDevices_MissingFields_AndJunk_StatsKeepsItsLine()
    {
        var stats = ComfyText.ServerStats("{\"system\":{\"comfyui_version\":\"0.3.40\",\"python_version\":\"3.12.1 (main)\"},\"devices\":[{\"name\":\"cuda:0 A\",\"vram_total\":1073741824,\"vram_free\":536870912},{\"name\":\"cpu\"},7]}");
        Assert.Equal(("0.3.40", "3.12.1"), (stats.Version, stats.Python));
        Assert.Equal(2, stats.Devices.Count);
        Assert.Equal(("cuda:0 A", 536870912d, 1073741824d), (stats.Devices[0].Name, stats.Devices[0].Free, stats.Devices[0].Total));
        Assert.Equal(0, stats.Devices[1].Total);
        Assert.Equal(new ComfyServerStats(null, null, []).Devices.Count, ComfyText.ServerStats("not json").Devices.Count);
        Assert.Null(ComfyText.ServerStats("[]").Version);
        Assert.Equal("ComfyUI 0.3.40 · Python 3.12.1 · cuda:0 A (0.5 of 1.0 GB VRAM free) · cpu", ComfyText.Stats("{\"system\":{\"comfyui_version\":\"0.3.40\",\"python_version\":\"3.12.1 (main)\"},\"devices\":[{\"name\":\"cuda:0 A\",\"vram_total\":1073741824,\"vram_free\":536870912},{\"name\":\"cpu\"}]}"));
        Assert.Equal("ComfyUI answered", ComfyText.Stats("junk"));

        // A VRAM figure that isn't a number reads as none, never a throw (2026-12-14, review #4); the versions come out one clean line (review #19).
        var odd = ComfyText.ServerStats("{\"system\":{\"comfyui_version\":\"0.3\\n\\u001b[2Jx\",\"python_version\":\"3.12\\n(main)\"},"
            + "\"devices\":[{\"name\":\"cuda:0 A\",\"vram_total\":null,\"vram_free\":\"8G\"}]}");
        Assert.Equal((0d, 0d), (odd.Devices[0].Total, odd.Devices[0].Free));
        Assert.DoesNotContain('\n', odd.Version!);
        Assert.DoesNotContain('\u001b', odd.Version!);
        Assert.Equal("3.12", odd.Python);
        Assert.Null(ComfyText.ServerStats("{\"system\":{}}").Version);
    }

    [Fact]
    public void ParseQueue_CountsBothLists()
    {
        Assert.Equal(new ComfyQueue(1, 2), ComfyDoctor.ParseQueue("{\"queue_running\":[[1]],\"queue_pending\":[[2],[3]]}"));
        Assert.Equal(new ComfyQueue(0, 3), ComfyDoctor.ParseQueue("{\"queue_pending\":[1,2,3]}"));
        Assert.Null(ComfyDoctor.ParseQueue("{}"));
        Assert.Null(ComfyDoctor.ParseQueue("junk"));
        Assert.Equal("idle", ComfyText.DoctorQueue(0, 0));
        Assert.Equal("1 running · 2 waiting", ComfyText.DoctorQueue(1, 2));
    }

    [Fact]
    public void CountPictures_CountsPicturesInSubfolders_NotOtherFiles_MissingIsNone()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllBytes(Path.Combine(_dir, "a.png"), new byte[10]);
        File.WriteAllBytes(Path.Combine(_dir, "sub", "b.jpg"), new byte[5]);
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "x");
        File.WriteAllText(Path.Combine(_dir, "graph.json"), "{}");

        Assert.Equal((2, 15L), ComfyDoctor.CountPictures(_dir, CancellationToken.None));
        Assert.Null(ComfyDoctor.CountPictures(Path.Combine(_dir, "missing"), CancellationToken.None));

        // A walk that fails part-way (the folder gone mid-walk) is none, never a throw (2026-12-14, review #22).
        static IEnumerable<FileInfo> Failing(string folder)
        {
            yield return new FileInfo(Path.Combine(folder, "a.png"));
            throw new DirectoryNotFoundException("gone");
        }

        Assert.Null(ComfyDoctor.CountPictures(_dir, CancellationToken.None, Failing));
    }

    [Fact]
    public async Task TheClient_ReadsTheQueueAndTheStats_SaysWhyNot()
    {
        var stub = new StubHttpMessageHandler()
            .Map("http://comfy.lan:8188/queue", HttpStatusCode.OK, "{\"queue_running\":[],\"queue_pending\":[[1]]}")
            .Map("http://comfy.lan:8188/system_stats", HttpStatusCode.InternalServerError, "boom");
        var client = new ComfyClient(new Uri("http://comfy.lan:8188"), new HttpClient(stub));

        Assert.Equal((new ComfyQueue(0, 1), (string?)null), await client.QueueAsync(CancellationToken.None));
        var (body, error) = await client.SystemStatsAsync(CancellationToken.None);
        Assert.Null(body);
        Assert.StartsWith("Error: ", error);

        var junk = new ComfyClient(new Uri("http://comfy.lan:8188"), new HttpClient(new StubHttpMessageHandler().Map("http://comfy.lan:8188/queue", HttpStatusCode.OK, "[]")));
        Assert.Equal(ComfyText.BadAnswer("/queue"), (await junk.QueueAsync(CancellationToken.None)).Error);
    }

    [Fact]
    public async Task ReadClasses_KeepsWhatItRead_NamesTheFirstFailure()
    {
        var stub = new StubHttpMessageHandler()
            .Map("http://comfy.lan:8188/object_info/KSampler", HttpStatusCode.OK, "{\"KSampler\":{\"input\":{}}}")
            .Map("http://comfy.lan:8188/object_info/Broken", HttpStatusCode.InternalServerError, "no");
        var client = new ComfyClient(new Uri("http://comfy.lan:8188"), new HttpClient(stub));
        var info = new Dictionary<string, ComfyNodeInfo?>(StringComparer.Ordinal);

        var (unread, error) = await ComfyServerCheck.ReadClassesAsync(client, ["KSampler", "Broken", "KSampler"], info, CancellationToken.None);

        Assert.Equal(1, unread);
        Assert.StartsWith("Error: ", error);
        Assert.True(info.ContainsKey("KSampler"));
        Assert.Equal((0, (string?)null), await ComfyServerCheck.ReadClassesAsync(client, ["KSampler"], info, CancellationToken.None));   // read once a check
    }

    [Fact]
    public void TheTestRun_SmallSize_SeedOne_TheTriggerWordsFirst()
    {
        var workflow = Workflow("w", words: ["xyz"]);
        Assert.Equal((512, 352, 8), ComfyTestRun.Small(workflow));
        var values = ComfyTestRun.Values(workflow, ComfyTestRun.Prompt, small: true, null);
        Assert.Equal(1, values.Seed);
        Assert.Equal((512, 352), (values.Width, values.Height));
        Assert.StartsWith("xyz", values.Prompt);
        Assert.EndsWith(ComfyTestRun.Prompt, values.Prompt);
        Assert.Equal(".bmp", ComfyTestRun.BlankPicture().Extension);
        Assert.Equal(SettingsMenu.ComfyTestSize(1216, 832), ComfyTestRun.Size(1216, 832));
    }

    [Fact]
    public void Arguments_DoctorAndTry_AnythingElseIsNull()
    {
        Assert.False(ChatScreen.ComfyDoctorArgs("doctor"));
        Assert.True(ChatScreen.ComfyDoctorArgs("  Doctor   --TRY "));
        Assert.Null(ChatScreen.ComfyDoctorArgs("status"));
        Assert.Null(ChatScreen.ComfyDoctorArgs("doctor --tried"));
        Assert.Null(ChatScreen.ComfyDoctorArgs("doctor --try x"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Comfy, "doctor"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Comfy, "doctor --try"));
    }
}
