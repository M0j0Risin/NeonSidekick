using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>
/// The profile's measured budgets and contexts (2026-12-11, plan Items #3 and #7): <c>configs/embedded-fit.json</c> round-trips, a changed setup
/// misses, a bad file reads as empty, picking fit forgets everything and a removal the model's entries.
/// </summary>
public sealed class EmbeddedFitMemoryTests : IDisposable
{
    private readonly string _profile = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    private static readonly EmbeddedFitSetup Setup = new("qwen4-35b-a3b-ud-q2-k-xl", 32_187, LlamaBackend.Cuda, "fit", 0, 131_072, "3f9a1c0d2e4b5a69", "81c2aa07d3e5f610");

    public void Dispose()
    {
        if (Directory.Exists(_profile))
        {
            Directory.Delete(_profile, recursive: true);
        }
    }

    [Fact]
    public void ABudgetAndAContext_RoundTrip_ThroughTheFile()
    {
        var memory = EmbeddedFitMemory.Load(_profile);
        Assert.Null(memory.Budget(Setup));
        memory.SaveBudget(Setup, 94);
        memory.SaveContext(Setup, EmbeddedVramBudget.Fit, 94, 381_440, KvPrecision.Sixteen);

        var read = EmbeddedFitMemory.Load(_profile);
        Assert.Equal(94, read.Budget(Setup));
        Assert.Equal(381_440, read.Context(Setup, EmbeddedVramBudget.Fit, 94)?.Context);
        Assert.Equal("16-bit", read.Context(Setup, EmbeddedVramBudget.Fit, 94)?.Kv);
        Assert.Null(read.Context(Setup, 94, 94));   // the budget as set is part of the key
        Assert.Equal(Path.Combine(_profile, "configs", "embedded-fit.json"), EmbeddedFitMemory.PathFor(_profile));
    }

    [Fact]
    public void EveryFieldOfTheSetup_ChangesTheKey()
    {
        EmbeddedFitSetup[] changed =
        [
            Setup with { ModelId = "other" },
            Setup with { GpuMiB = 24_576 },
            Setup with { Backend = LlamaBackend.Vulkan },
            Setup with { KvCache = "8-bit" },
            Setup with { ContextSize = 16_384 },
            Setup with { FitContext = 65_536 },
            Setup with { Vision = EmbeddedFitSetup.Off },
            Setup with { Drafter = EmbeddedFitSetup.Off },
            Setup with { Vision = "0f1e2d3c4b5a6978" },   // another projector of the same model (2026-12-11, the per-build choice)
            Setup with { Drafter = EmbeddedFitSetup.Head },
        ];
        Assert.Equal(changed.Length, changed.Select(s => s.Key).Append(Setup.Key).Distinct().Count() - 1);
        Assert.Equal(Setup.Key, (Setup with { ModelId = Setup.ModelId.ToUpperInvariant() }).Key);   // ids match in any case

        var memory = EmbeddedFitMemory.Load(_profile);
        memory.SaveBudget(Setup, 93);
        Assert.All(changed, s => Assert.Null(memory.Budget(s)));
        Assert.NotEqual(Setup.ContextKey(EmbeddedVramBudget.Fit, 95), Setup.ContextKey(EmbeddedVramBudget.Fit, 94));
        Assert.NotEqual(Setup.ContextKey(EmbeddedVramBudget.Fit, 95), Setup.ContextKey(95, 95));
    }

    [Fact]
    public void ABudgetUnderThisGpusFloor_ReadsAsNone()
    {
        var memory = EmbeddedFitMemory.Load(_profile);
        memory.SaveBudget(Setup, 80);   // under the 5090's floor of 92 (a hand edit, or a smaller card's)
        Assert.Null(memory.Budget(Setup));
        var small = Setup with { GpuMiB = 8_192 };   // an 8 GiB card's floor is 83
        memory.SaveBudget(small, 84);
        Assert.Equal(84, memory.Budget(small));
    }

    [Fact]
    public void ABadFile_ReadsAsEmpty_AndIsReplacedByTheNextSave()
    {
        Directory.CreateDirectory(Path.Combine(_profile, "configs"));
        File.WriteAllText(EmbeddedFitMemory.PathFor(_profile), "{ not json");
        var memory = EmbeddedFitMemory.Load(_profile);
        Assert.Null(memory.Budget(Setup));
        memory.SaveBudget(Setup, 94);
        Assert.Equal(94, EmbeddedFitMemory.Load(_profile).Budget(Setup));
    }

    [Fact]
    public void PickingFit_ForgetsAll_AndARemoval_TheModels()
    {
        var memory = EmbeddedFitMemory.Load(_profile);
        var other = Setup with { ModelId = "gemma-4-12b" };
        memory.SaveBudget(Setup, 94);
        memory.SaveBudget(other, 93);
        memory.SaveContext(other, 91, 91, 256_000, null);

        memory.Forget("QWEN4-35B-A3B-UD-Q2-K-XL");
        Assert.Null(memory.Budget(Setup));
        Assert.Equal(93, memory.Budget(other));

        memory.ForgetAll();
        var read = EmbeddedFitMemory.Load(_profile);
        Assert.Null(read.Budget(other));
        Assert.Null(read.Context(other, 91, 91));
    }
}
