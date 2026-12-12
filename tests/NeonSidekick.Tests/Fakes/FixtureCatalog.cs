using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// The uncensored catalog files that left the built-in catalog on 2026-12-12 (the user's ask: HauhauCS's eight and TrevorJS's Muse Glimmer), kept as
/// test fixtures only (<c>Fixtures/catalog/&lt;owner&gt;/&lt;repo&gt;.json</c>, copied to the test output; the HauhauCS files' card Gemma 4, their own
/// card gone with them). Loaded as your catalog's models (<see cref="EmbeddedModel.Yours"/>), as an <c>/hf</c> install would be, so the tests of the
/// uncensored mark, filter and sampling keep their models.
/// </summary>
internal static class FixtureCatalog
{
    private static readonly Lazy<Dictionary<string, string>> s_files = new(() =>
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "catalog");
        return Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);
    });

    private static readonly Lazy<IReadOnlyList<EmbeddedModel>> s_models = new(() => Loaded(s_files.Value));

    // The built-ins and the fixtures read as one catalog: the catalog's own order (alphabetical by name, one name's builds by size), as before they left.
    private static readonly Lazy<IReadOnlyList<EmbeddedModel>> s_withBuiltIns = new(() =>
    {
        var files = new Dictionary<string, string>(EmbeddedCatalogFile.BuiltInResources(), StringComparer.Ordinal);
        foreach (var (path, text) in s_files.Value)
        {
            files[path] = text;
        }

        // The order from the joint read; the instances the built-in catalog and Models hold, so a test's Same still holds.
        var byId = EmbeddedModelCatalog.Models.Concat(Models).ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        return Loaded(files).Select(m => byId[m.Id]).ToList();
    });

    private static IReadOnlyList<EmbeddedModel> Loaded(IReadOnlyDictionary<string, string> files)
    {
        var (models, problems) = EmbeddedCatalogFile.Load(files);
        Assert.Empty(problems);
        return models.Select(m => m with { Yours = true }).ToList();
    }

    /// <summary>Every fixture model, in the catalog's order.</summary>
    public static IReadOnlyList<EmbeddedModel> Models => s_models.Value;

    /// <summary>The fixture model <paramref name="id"/>; throws when there is none.</summary>
    public static EmbeddedModel Model(string id) =>
        Models.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("no fixture model " + id, nameof(id));

    /// <summary>The built-in catalog with the fixtures after it: the list a test hands where the catalog is injected.</summary>
    public static IReadOnlyList<EmbeddedModel> WithBuiltIns => s_withBuiltIns.Value;

    /// <summary>
    /// The fixtures as your catalog as last read (<see cref="EmbeddedModelCatalog.Yours"/>, what a lookup that names no list sees) until disposed,
    /// for code that finds a model by id alone (the server picker's embedded rows). The suite runs serially, so the swap is the test's own.
    /// </summary>
    public static IDisposable AsYours()
    {
        var before = EmbeddedModelCatalog.Yours;
        EmbeddedModelCatalog.SetYours(Models);
        return new Restore(() => EmbeddedModelCatalog.SetYours(before));
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
