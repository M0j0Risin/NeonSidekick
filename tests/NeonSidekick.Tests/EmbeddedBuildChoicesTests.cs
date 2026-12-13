using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The per-build choice file (2026-12-11, the user's asks: an alias, and a vision projector and drafter switched per build, built-ins too):
/// <c>builds.json</c> round-trips, applies over a catalog, skips what breaks a rule, leaves your catalog's loader alone, and drives
/// <see cref="EmbeddedModels"/>' sort, state, old-file drop and leftovers.
/// </summary>
public sealed class EmbeddedBuildChoicesTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    private static readonly EmbeddedFile Bf16 = new("mmproj-BF16.gguf", 900, new string('a', 64));
    private static readonly EmbeddedFile Q4Drafter = new("sub/mtp-Q4_0.gguf", 400, new string('c', 64));

    public void Dispose()
    {
        try { Directory.Delete(_home, recursive: true); } catch { /* best effort */ }
    }

    private string ModelsDir => Path.Combine(_home, "models", "llm");

    private static EmbeddedModel Built(string id, string display, long bytes = 1000, EmbeddedFile? mmproj = null, EmbeddedFile? drafter = null, bool head = false) =>
        new(id, display, "Q4_K_M", "acme/" + id, new string('0', 40), new EmbeddedFile(id + ".gguf", bytes, new string('9', 63) + bytes % 10),
            mmproj ?? new EmbeddedFile("mmproj-F16.gguf", 800, new string('b', 64)), new EmbeddedSampling(1, 0.95, 64), drafter, head);

    [Fact]
    public void EachField_RoundTrips_ThroughTheFile_AndApplies()
    {
        var model = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        EmbeddedBuildChoices.SetAlias(ModelsDir, model.Id, "  Tiny Gemma  ");
        EmbeddedBuildChoices.SetVision(ModelsDir, model.Id, Bf16);
        EmbeddedBuildChoices.SetDrafter(ModelsDir, model.Id, Q4Drafter, DraftKind.DFlash);

        var set = EmbeddedBuildChoices.Read(ModelsDir);
        var choice = set.For("GEMMA-4-E2B")!;   // ids in any case
        Assert.Equal("Tiny Gemma", choice.Alias);
        Assert.Equal(Bf16, choice.Vision);
        Assert.Equal((Q4Drafter, DraftKind.DFlash), (choice.Drafter, choice.Draft));
        Assert.Equal(set.Builds.Count, EmbeddedBuildChoices.Parse(EmbeddedBuildChoices.Write(set)).Builds.Count);

        var applied = EmbeddedBuildChoices.Apply(model, set);
        Assert.Equal("Tiny Gemma", applied.Display);
        Assert.Equal(model.Display, applied.CatalogDisplay);
        Assert.True(applied.HasAlias);
        Assert.Same(model, applied.Catalogued);
        Assert.Equal(Bf16, applied.Mmproj);
        Assert.Equal(Q4Drafter, applied.Drafter);
        Assert.Equal(DraftKind.DFlash, applied.Draft);
        Assert.Equal(applied, EmbeddedBuildChoices.Apply(applied, set));   // laid over twice is laid over once
        Assert.Same(model, EmbeddedBuildChoices.Apply(EmbeddedModelCatalog.Find("gemma-4-e4b")!, set).Catalogued ?? model);   // another build: none
    }

    [Fact]
    public void Clearing_GoesBackToTheCatalogsPick_AndAnEmptiedBuildLeavesTheFile()
    {
        EmbeddedBuildChoices.SetVision(ModelsDir, "x", null);
        EmbeddedBuildChoices.SetDrafter(ModelsDir, "x", Q4Drafter, DraftKind.Mtp);
        EmbeddedBuildChoices.SetAlias(ModelsDir, "x", "Ex");
        Assert.True(EmbeddedBuildChoices.Read(ModelsDir).For("x")!.SetsVision);
        Assert.Null(EmbeddedBuildChoices.Read(ModelsDir).For("x")!.Vision);   // set to none, not the catalog's

        EmbeddedBuildChoices.ClearVision(ModelsDir, "x");
        EmbeddedBuildChoices.ClearDrafter(ModelsDir, "x");
        EmbeddedBuildChoices.SetAlias(ModelsDir, "x", "   ");   // blank clears
        Assert.Null(EmbeddedBuildChoices.Read(ModelsDir).For("x"));
        Assert.False(File.Exists(EmbeddedBuildChoices.PathFor(ModelsDir)));
    }

    [Fact]
    public void ABadAlias_IsRefused_OrSkippedWhenRead()
    {
        Assert.Equal(EmbeddedLlmText.AliasBlank, EmbeddedBuildChoices.AliasProblem(" "));
        Assert.Equal(EmbeddedLlmText.AliasControl, EmbeddedBuildChoices.AliasProblem("a\tb"));
        Assert.Equal(EmbeddedLlmText.AliasTooLong(46), EmbeddedBuildChoices.AliasProblem(new string('x', 47)));
        Assert.Null(EmbeddedBuildChoices.AliasProblem(new string('x', 46)));
        Assert.Throws<ArgumentException>(() => EmbeddedBuildChoices.SetAlias(ModelsDir, "x", new string('x', 47)));

        var read = EmbeddedBuildChoices.Parse("""{ "builds": { "x": { "alias": "a\nb", "vision": { "name": "../up.gguf", "bytes": 1, "sha256": "zz" } },""" +
            """ "y": { "drafter": { "name": "d.gguf", "bytes": 5, "sha256": "%%", "kind": "mtp" } }, "z": { "drafter": { "name": "d.gguf", "bytes": 5, "sha256": "%%", "kind": "eagle" } } } }""".Replace("%%", new string('d', 64), StringComparison.Ordinal));
        Assert.Null(read.For("x"));   // both fields skipped: nothing left
        Assert.NotNull(read.For("y")!.Drafter);
        Assert.Null(read.For("z"));   // an unknown kind
        Assert.False(read.Broken);
    }

    [Theory]
    [InlineData("\"5\"")]
    [InlineData("null")]
    [InlineData("true")]
    public void AFileEntrysBytes_ThatArentANumber_SkipTheField_WithAWarning(string bytes)
    {
        // 2026-12-12 review #1: TryGetInt64 throws on a non-number, which failed the whole catalog read.
        var warned = new List<string>();
        void Seen(DiagnosticEvent entry)
        {
            if (entry.Level >= DiagnosticLevel.Warning && entry.Message.Contains(EmbeddedBuildChoices.FileName, StringComparison.Ordinal))
            {
                warned.Add(entry.Message);
            }
        }

        DiagnosticLog.Emitted += Seen;
        try
        {
            var read = EmbeddedBuildChoices.Parse("""{ "builds": { "x": { "vision": { "name": "v.gguf", "bytes": %b%, "sha256": "%h%" } }, "y": { "alias": "Why" } } }"""
                .Replace("%b%", bytes, StringComparison.Ordinal).Replace("%h%", new string('d', 64), StringComparison.Ordinal), warn: true);
            Assert.Null(read.For("x"));
            Assert.Equal("Why", read.For("y")!.Alias);
            Assert.False(read.Broken);
            Assert.Single(warned);
        }
        finally
        {
            DiagnosticLog.Emitted -= Seen;
        }
    }

    [Fact]
    public void AFileThatWontParse_ReadsEmpty_AndIsNeverWrittenOver()
    {
        Directory.CreateDirectory(EmbeddedCatalogFile.YoursFolder(ModelsDir));
        File.WriteAllText(EmbeddedBuildChoices.PathFor(ModelsDir), "{ not json");

        Assert.True(EmbeddedBuildChoices.Read(ModelsDir).Broken);
        Assert.Throws<IOException>(() => EmbeddedBuildChoices.SetAlias(ModelsDir, "x", "Ex"));
        Assert.Equal("{ not json", File.ReadAllText(EmbeddedBuildChoices.PathFor(ModelsDir)));
    }

    [Fact]
    public void YourCatalogsLoader_LeavesBuildsJsonAlone()
    {
        EmbeddedBuildChoices.SetAlias(ModelsDir, "x", "Ex");
        var warnings = new List<string>();
        void Heard(NeonSidekick.Diagnostics.DiagnosticEvent entry) => warnings.Add(entry.Message);
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Heard;
        try
        {
            Assert.Empty(EmbeddedCatalogFile.LoadYours(ModelsDir, EmbeddedModelCatalog.Models));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Heard;
        }

        Assert.DoesNotContain(warnings, w => w.Contains(EmbeddedBuildChoices.FileName, StringComparison.Ordinal));
    }

    [Fact]
    public void AnAlias_KeepsTheUncensoredMark_ReadFromTheCatalogName()
    {
        var model = Built("x", "Acme 7B Uncensored");
        var applied = EmbeddedBuildChoices.Apply(model, new EmbeddedBuildChoiceSet(
            new Dictionary<string, EmbeddedBuildChoice>(StringComparer.OrdinalIgnoreCase) { ["x"] = new() { Alias = "Acme" } }, []));
        Assert.Equal("Acme", applied.Display);
        Assert.True(applied.Uncensored);
    }

    [Fact]
    public void VisionNone_IsTextOnly_AndDrafterNone_KeepsAHeadsDrafting()
    {
        var headed = Built("h", "Headed", head: true);
        var set = new EmbeddedBuildChoiceSet(new Dictionary<string, EmbeddedBuildChoice>(StringComparer.OrdinalIgnoreCase)
        {
            ["h"] = new() { SetsVision = true, Vision = null, SetsDrafter = true, Drafter = null },
        }, []);

        var applied = EmbeddedBuildChoices.Apply(headed, set);
        Assert.False(applied.Vision);
        Assert.True(applied.HasMtp);   // its own head still drafts
    }

    [Fact]
    public void TheReloadedCatalog_SortsByTheAlias_EvenWithNothingOfYours()
    {
        var a = Built("a", "Alpha");
        var z = Built("z", "Zeta");
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [a, z]);
        EmbeddedBuildChoices.SetAlias(ModelsDir, "z", "Aardvark");

        files.ReloadCatalog(force: true);

        Assert.Equal(["z", "a"], files.Catalog.Select(m => m.Id));
        Assert.Equal("Aardvark", files.Catalog[0].Display);
    }

    [Fact]
    public void AProjectorSwitch_ToOneNotOnDisk_ReadsPartialWithWholeWeights_ThenInstalled()
    {
        var model = Built("m", "Model");
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [model]);
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, model));
        File.WriteAllBytes(files.WeightsPath(model), new byte[model.Model.Bytes]);
        Directory.CreateDirectory(EmbeddedModelCatalog.SharedFolder(ModelsDir));
        File.WriteAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, model.Mmproj!), new byte[model.Mmproj!.Bytes]);
        Assert.True(files.State(model).IsInstalled);

        EmbeddedBuildChoices.SetVision(ModelsDir, "m", Bf16);
        files.ReloadCatalog(force: true);
        var switched = files.Catalog[0];
        var state = files.State(switched);
        Assert.Equal(EmbeddedModelStateKind.Partial, state.Kind);
        Assert.True(state.WeightsWhole);
        Assert.Equal(EmbeddedLlmText.StateVisionMissing + " · 900 B", EmbeddedLlmText.RowDetail(state, 900));

        File.WriteAllBytes(EmbeddedModelCatalog.SharedPath(ModelsDir, Bf16), new byte[Bf16.Bytes]);
        Assert.True(files.State(switched).IsInstalled);

        // Vision none: text-only and installed at once.
        EmbeddedBuildChoices.SetVision(ModelsDir, "m", null);
        files.ReloadCatalog(force: true);
        Assert.True(files.State(files.Catalog[0]).IsInstalled);
    }

    [Fact]
    public void TheOldFile_IsDeleted_WhenNoModelOnDiskUsesIt_AndKeptWhenAnotherDoes()
    {
        var mine = Built("m", "Mine");
        var other = Built("o", "Other");   // the same projector (one repository's builds share it)
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [mine, other]);
        string old = EmbeddedModelCatalog.SharedPath(ModelsDir, mine.Mmproj!);
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllBytes(old, new byte[mine.Mmproj!.Bytes]);
        Directory.CreateDirectory(EmbeddedModelCatalog.Folder(ModelsDir, other));
        string partial = NeonSidekick.Speech.ModelStore.PartialPath(files.WeightsPath(other));
        File.WriteAllBytes(partial, new byte[10]);   // the other's weights, part-way: it holds the file

        Assert.Equal(SharedDrop.Stays, files.DropUnusedShared(mine.Mmproj));
        Assert.True(File.Exists(old));

        File.Delete(partial);
        Assert.Equal(SharedDrop.Freed, files.DropUnusedShared(mine.Mmproj));
        Assert.False(File.Exists(old));
        Assert.Equal(SharedDrop.Absent, files.DropUnusedShared(mine.Mmproj));
    }

    [WindowsFact]
    public void AHeldFile_BecomesALeftover_DeletedAtTheNextCatalogRead()
    {
        var mine = Built("m", "Mine");
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [mine]);
        string old = EmbeddedModelCatalog.SharedPath(ModelsDir, mine.Mmproj!);
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllBytes(old, new byte[mine.Mmproj!.Bytes]);

        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read))   // a running server's hold (Windows refuses the delete)
        {
            Assert.Equal(SharedDrop.Later, files.DropUnusedShared(mine.Mmproj));
        }

        Assert.Single(EmbeddedBuildChoices.Read(ModelsDir).Leftovers);
        files.ReloadCatalog(force: true);
        Assert.False(File.Exists(old));
        Assert.Empty(EmbeddedBuildChoices.Read(ModelsDir).Leftovers);
    }

    [WindowsFact]
    public void AReadOnlyChoiceFile_KeepsItsLeftovers_AndTheCatalogReadGoesOn()
    {
        // 2026-12-12 review #19: taking the leftovers rewrites builds.json; a refusal there never fails the catalog read (the constructor's at start).
        var mine = Built("m", "Mine");
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [mine]);
        string old = EmbeddedModelCatalog.SharedPath(ModelsDir, mine.Mmproj!);
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllBytes(old, new byte[mine.Mmproj!.Bytes]);
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SharedDrop.Later, files.DropUnusedShared(mine.Mmproj));
        }

        string choices = EmbeddedBuildChoices.PathFor(ModelsDir);
        File.SetAttributes(choices, FileAttributes.ReadOnly);
        try
        {
            files.ReloadCatalog(force: true);
            Assert.Single(EmbeddedBuildChoices.Read(ModelsDir).Leftovers);
            Assert.Single(files.Catalog);
        }
        finally
        {
            File.SetAttributes(choices, FileAttributes.Normal);
        }
    }

    [WindowsFact]
    public void AHeldFile_WithAReadOnlyChoiceFile_StillDropsLater_WithoutThrowing()
    {
        // 2026-12-12 review #19: recording the leftover can meet a read-only builds.json (UnauthorizedAccessException), not only an IOException.
        var mine = Built("m", "Mine");
        var files = new EmbeddedModels(ModelsDir, Path.Combine(_home, "llama"), new HttpClient(new StubHttpMessageHandler()), [mine]);
        string old = EmbeddedModelCatalog.SharedPath(ModelsDir, mine.Mmproj!);
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllBytes(old, new byte[mine.Mmproj!.Bytes]);
        EmbeddedBuildChoices.SetAlias(ModelsDir, "m", "Mine too");
        string choices = EmbeddedBuildChoices.PathFor(ModelsDir);
        File.SetAttributes(choices, FileAttributes.ReadOnly);
        try
        {
            using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Equal(SharedDrop.Later, files.DropUnusedShared(mine.Mmproj));
            }

            Assert.Empty(EmbeddedBuildChoices.Read(ModelsDir).Leftovers);
        }
        finally
        {
            File.SetAttributes(choices, FileAttributes.Normal);
        }
    }

    [Fact]
    public void TheFitKey_NamesTheFiles_SoAnotherProjectorOrDrafterMeasuresAgain()
    {
        var model = Built("m", "Model", drafter: Q4Drafter);
        var settings = new AppSettingsData { EmbeddedVision = true, EmbeddedDrafter = true };
        var setup = EmbeddedFitSetup.Of(model, settings, LlamaBackend.Cuda, 32L << 30);
        Assert.Equal(new string('b', 16), setup.Vision);
        Assert.Equal(new string('c', 16), setup.Drafter);
        Assert.NotEqual(setup.Key, EmbeddedFitSetup.Of(model with { Mmproj = Bf16 }, settings, LlamaBackend.Cuda, 32L << 30).Key);
        // Other weights under the same id (2026-12-13, review #23: an Outdated model reinstalled) are a fresh measure too.
        var repinned = model with { Model = model.Model with { Sha256 = new string('e', 64) } };
        Assert.NotEqual(setup.Key, EmbeddedFitSetup.Of(repinned, settings, LlamaBackend.Cuda, 32L << 30).Key);
        Assert.StartsWith("m|w ", setup.Key, StringComparison.Ordinal);
        Assert.Equal(EmbeddedFitSetup.Head, EmbeddedFitSetup.Of(Built("h", "H", head: true), settings, LlamaBackend.Cuda, 32L << 30).Drafter);
        Assert.Equal(EmbeddedFitSetup.Off, EmbeddedFitSetup.Of(model, new AppSettingsData { EmbeddedVision = false, EmbeddedDrafter = false }, LlamaBackend.Cuda, 32L << 30).Vision);
    }

    [Fact]
    public void BothTypedFilters_FindAnAliasedModel_ByEitherName_AndTheNameColumnMeasuresTheAlias()
    {
        var model = Built("x", "OpenUncensored Qwen4 35B A3B Uncensored Long Name");
        var aliased = EmbeddedBuildChoices.Apply(model, new EmbeddedBuildChoiceSet(
            new Dictionary<string, EmbeddedBuildChoice>(StringComparer.OrdinalIgnoreCase) { ["x"] = new() { Alias = "Qwen4 Open" } }, []));

        Assert.True(SettingsMenu.EmbeddedModelMatches("qwen4 open", aliased, EmbeddedModelState.Installed));
        Assert.True(SettingsMenu.EmbeddedModelMatches("openunc", aliased, EmbeddedModelState.Installed));
        Assert.Equal(SettingsMenu.EmbeddedModelNameFloor, SettingsMenu.EmbeddedNameColumn([aliased]));
        Assert.True(SettingsMenu.EmbeddedNameColumn([model]) > SettingsMenu.EmbeddedModelNameFloor);
    }

    [Fact]
    public void Find_WithNoList_SeesTheChoice_AndForgetDropsTheEntry()
    {
        var before = EmbeddedModelCatalog.BuildChoices;
        try
        {
            EmbeddedBuildChoices.SetAlias(ModelsDir, "gemma-4-e2b", "Tiny");
            EmbeddedModelCatalog.SetBuildChoices(EmbeddedBuildChoices.Read(ModelsDir));
            Assert.Equal("Tiny", EmbeddedModelCatalog.Find("gemma-4-e2b")!.Display);

            EmbeddedBuildChoices.Forget(ModelsDir, "gemma-4-e2b");
            Assert.Null(EmbeddedBuildChoices.Read(ModelsDir).For("gemma-4-e2b"));
        }
        finally
        {
            EmbeddedModelCatalog.SetBuildChoices(before);
        }
    }

    [Fact]
    public void APausedRow_FindsItsModel_ByItsFolder_AfterARename()
    {
        var model = Built("x", "Long Name");
        var aliased = model with { Display = "Short", Catalogued = model };
        var embedded = new FakeEmbeddedLlm { Catalog = [aliased], ModelsDirectory = ModelsDir };
        var entry = new NeonSidekick.Downloads.DownloadEntry(1, NeonSidekick.Downloads.DownloadText.ModelName(model.Display, model.Quant),
            NeonSidekick.Downloads.DownloadKind.Model, NeonSidekick.Downloads.DownloadState.Paused) { Target = EmbeddedModelCatalog.Folder(ModelsDir, model) };

        Assert.Same(aliased, ChatScreen.ModelNamed(embedded, entry));
    }
}
