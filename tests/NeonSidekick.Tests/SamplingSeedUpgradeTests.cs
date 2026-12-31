using System.Text.Json;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>A <c>seed</c> saved in <c>/sampling</c>'s extra body moves to its own field wherever a profile file is read (2026-12-30).</summary>
public sealed class SamplingSeedUpgradeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static Dictionary<string, JsonElement> Extra(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

    private static AppSettingsData With(LlmSamplingEntry entry) => new() { LlmSampling = new() { ["m"] = entry } };

    [Fact]
    public void ASeed_MovesFromBoth_AndFromAModesSet_TheOtherKeysKept()
    {
        var data = With(new()
        {
            Extra = Extra("""{"seed":42,"mirostat":1}"""),
            Thinking = new() { Extra = Extra("""{"Seed":7}""") },   // the refusal ignores case, so the move does
        });

        Assert.True(SamplingSeedUpgrade.Apply(data));

        var entry = data.LlmSampling!["m"];
        Assert.Equal((42L, 7L), (entry.Seed, entry.Thinking!.Seed));
        Assert.Equal("mirostat", Assert.Single(entry.Extra!).Key);
        Assert.Null(entry.Thinking.Extra);
        Assert.False(SamplingSeedUpgrade.Apply(data));   // idempotent
        Assert.False(SamplingSeedUpgrade.Apply(new AppSettingsData()));
    }

    [Theory]
    [InlineData("""{"seed":42}""", 5L, 5L)]      // the field's own wins
    [InlineData("""{"seed":-1}""", null, null)]  // llama.cpp's "random": the server's own
    [InlineData("""{"seed":"42"}""", null, null)]
    public void ANamedSeedWins_AndAnUnusableOneIsDropped(string extra, long? named, long? expected)
    {
        var data = With(new() { Seed = named, Extra = Extra(extra) });
        Assert.True(SamplingSeedUpgrade.Apply(data));
        Assert.Equal(expected, data.LlmSampling!["m"].Seed);
        Assert.Null(data.LlmSampling["m"].Extra);
    }

    /// <summary>Read by another profile's file, by the app's own, and by the load, which writes the file back.</summary>
    [Fact]
    public void EveryRead_MovesIt_AndTheLoadWritesItBack()
    {
        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "LlmSampling": { "m": { "Extra": { "seed": 42 } } } }""");

        Assert.Equal(42, Profiles.ReadProfileFile(file).LlmSampling!["m"].Seed);
        Assert.Contains("\"Extra\"", File.ReadAllText(file), StringComparison.Ordinal);   // a read alone writes nothing
        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(42, settings.Current.LlmSampling!["m"].Seed);
        }

        string saved = File.ReadAllText(file);
        Assert.Contains("\"Seed\": 42", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("\"seed\"", saved, StringComparison.Ordinal);
        using var again = new AppSettings(_dir);
        Assert.Equal(42, again.Current.LlmSampling!["m"].Seed);
    }

    /// <summary>The third read: a file an older copy wrote while this one runs, merged into this one's next save.</summary>
    [Fact]
    public async Task AFileAnotherCopyWrote_IsMovedAsItIsTakenIn()
    {
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.TtsSpeed = 1.1);
        await settings.FlushAsync();
        var data = Profiles.ReadProfileFile(settings.FilePath);
        data.LlmSampling = new() { ["m"] = new() { Extra = Extra("""{"seed":42}""") } };
        Profiles.WriteProfileFile(settings.FilePath, data);
        Assert.Contains("\"seed\"", File.ReadAllText(settings.FilePath), StringComparison.Ordinal);

        settings.Update(d => d.TtsSpeed = 1.3);
        await settings.FlushAsync();

        Assert.Equal(42, settings.Current.LlmSampling!["m"].Seed);
        Assert.Null(settings.Current.LlmSampling["m"].Extra);
        Assert.DoesNotContain("\"seed\"", File.ReadAllText(settings.FilePath), StringComparison.Ordinal);
    }
}
