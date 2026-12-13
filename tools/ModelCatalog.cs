#:project ../src/NeonSidekick/NeonSidekick.csproj
#:property PublishAot=false

// ModelCatalog: keeps assets/models/llm's catalog files (2026-12-09, Item #16, the user's pick: a tools/ generator that fills sizes and hashes from
// Hugging Face). It writes through the app's own records (EmbeddedCatalogFile) and checks with its loader, never a second copy of the format.
// Hugging Face's public API, no token: a gated repository is refused (the app downloads without one).
//
//     dotnet run tools/ModelCatalog.cs -- add <owner/repo> --quant <q> [--quant …] [--display "…"] [--card "…"] [--id <prefix>] [--revision <sha>] [--drafter <path in repo>]
//         reads the repository at its latest commit (or --revision), prints the GGUF architecture (check the pinned llama.cpp knows it), picks
//         the projector (F16, else BF16, else Q8_0) and a root mtp-*.gguf or dflash*.gguf drafter (--drafter names one anywhere in the repository,
//         such as MTP/dflash-….gguf, its kind read from its file name; 2026-12-13, Qwen4 35B A3B keeps its drafters under MTP/; without it a file
//         already written keeps its drafter), and writes or merges
//         assets/models/llm/<owner>/<repo>.json (ids <prefix>, <prefix>-q5, …). A new family adds its card to assets/models/sampling-cards.json first.
//     dotnet run tools/ModelCatalog.cs -- update <owner/repo> [--dry-run]
//         moves the file to the repository's latest commit and reads every listed file again, printing what changed.
//     dotnet run tools/ModelCatalog.cs -- check
//         every file of every catalog file against Hugging Face at its pinned commit (size and SHA-256, and a weights file's cpuBytes); exit 1 on a
//         mismatch. No writes.
//     dotnet run tools/ModelCatalog.cs -- measure <owner/repo> | --all
//         reads each weights file's tensor table at its pinned commit (one ranged, streamed GET, closed at the table's end) and writes its
//         "cpuBytes": the input layer llama.cpp keeps in system memory (2026-12-11, plan Item #6). Never moves a revision. add and update fill it too.
//     dotnet run tools/ModelCatalog.cs -- --self-test
//         the projector, drafter and quant picks, the merge and the input-layer split over a canned listing; no network.
//
// Outputs: the JSON files only (committed). After a change: build and run the tests (EmbeddedCatalogFileTests holds every file to loading clean).

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Gguf;
using NeonSidekick.Llm;

const string Api = "https://huggingface.co/api/models/";

try
{
    return args.Length == 0 ? Usage()
        : args[0] switch
        {
            "add" => await AddAsync(args[1..]),
            "update" => await UpdateAsync(args[1..]),
            "check" => await CheckAsync(),
            "measure" => await MeasureCommandAsync(args[1..]),
            "--self-test" => SelfTest(),
            _ => Usage(),
        };
}
catch (CatalogToolException ex)
{
    Console.Error.WriteLine("error: " + ex.Message);
    return 1;
}

static int Usage()
{
    Console.Error.WriteLine("usage: dotnet run tools/ModelCatalog.cs -- add <owner/repo> --quant <q> [--quant …] [--display \"…\"] [--card \"…\"] [--id <prefix>] [--revision <sha>] [--drafter <path in repo>]");
    Console.Error.WriteLine("       dotnet run tools/ModelCatalog.cs -- update <owner/repo> [--dry-run] | measure <owner/repo>|--all | check | --self-test");
    return 2;
}

static string CatalogRoot()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeonSidekick.slnx")))
    {
        dir = dir.Parent;
    }

    return dir is null ? throw new CatalogToolException("run it inside the repository") : Path.Combine(dir.FullName, "assets", "models", "llm");
}

static string FileFor(string repository) => Path.Combine(CatalogRoot(), repository.Replace('/', Path.DirectorySeparatorChar) + ".json");

static async Task<int> AddAsync(string[] rest)
{
    if (rest.Length == 0)
    {
        return Usage();
    }

    string repository = rest[0];
    var quants = new List<string>();
    string? display = null, card = null, prefix = null, revision = null, drafter = null;
    for (int i = 1; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new CatalogToolException(rest[i] + " needs a value");
        switch (rest[i])
        {
            case "--quant": quants.Add(Next()); break;
            case "--display": display = Next(); break;
            case "--card": card = Next(); break;
            case "--id": prefix = Next(); break;
            case "--revision": revision = Next(); break;
            case "--drafter": drafter = Next(); break;
            default: throw new CatalogToolException("unknown option " + rest[i]);
        }
    }

    if (quants.Count == 0)
    {
        throw new CatalogToolException("name at least one --quant");
    }

    using var http = Client();
    var listing = await ReadAsync(http, repository, revision);
    Console.WriteLine($"{repository} at {listing.Revision}; architecture {listing.Architecture ?? "(not read)"}");
    string path = FileFor(repository);
    var existing = File.Exists(path) ? Read(path) : null;
    if (existing is not null && existing.Revision != listing.Revision)
    {
        throw new CatalogToolException($"the file is pinned to {existing.Revision}; run update first, or --revision {existing.Revision}");
    }

    var file = Build(listing, quants, display ?? existing?.Display, card ?? existing?.Card, prefix, existing, drafter);
    await MeasureAsync(http, file, onlyMissing: true);
    Save(path, file);
    Console.WriteLine($"wrote {path}: {file.Builds.Count} builds, card {file.Card}, projector {file.Mmproj!.Name}, drafter {file.Drafter?.Name ?? "none"}");
    return 0;
}

static async Task<int> UpdateAsync(string[] rest)
{
    if (rest.Length == 0)
    {
        return Usage();
    }

    string repository = rest[0];
    bool dry = rest.Contains("--dry-run");
    string path = FileFor(repository);
    var file = File.Exists(path) ? Read(path) : throw new CatalogToolException("no catalog file for " + repository);
    using var http = Client();
    var listing = await ReadAsync(http, repository, null);
    Console.WriteLine($"{repository}: {file.Revision} → {listing.Revision}");
    int changes = 0;
    CatalogFileEntry Again(string name, CatalogFileEntry old)
    {
        var now = listing.Files.FirstOrDefault(f => f.Name == name) ?? throw new CatalogToolException(name + " is gone at " + listing.Revision);
        if (now.Bytes != old.Bytes || now.Sha256 != old.Sha256)
        {
            Console.WriteLine($"  {name}: {old.Bytes} {old.Sha256[..12]} → {now.Bytes} {now.Sha256[..12]}");
            changes++;
        }

        // An unchanged file keeps its measure (2026-12-11); a changed one is measured again.
        return new CatalogFileEntry { Name = name, Bytes = now.Bytes, Sha256 = now.Sha256, CpuBytes = now.Sha256 == old.Sha256 ? old.CpuBytes : null };
    }

    file.Revision = listing.Revision;
    file.Mmproj = Again(file.Mmproj!.Name, file.Mmproj);
    if (file.Drafter is { } drafter)
    {
        var again = Again(drafter.Name, new CatalogFileEntry { Name = drafter.Name, Bytes = drafter.Bytes, Sha256 = drafter.Sha256 });
        file.Drafter = new CatalogDrafterEntry { Name = again.Name, Bytes = again.Bytes, Sha256 = again.Sha256, Kind = drafter.Kind };
    }

    foreach (var build in file.Builds)
    {
        build.Revision = null;   // a build pinned at its own commit (an install from /hf, 2026-12-10) moves to the file's with the rest
        if (build.Parts is { Count: > 0 } parts)
        {
            build.Parts = [.. parts.Select(p => Again(p.Name, p))];   // split weights (2026-12-09, Item #18)
        }
        else
        {
            build.File = Again(build.File!.Name, build.File);
        }
    }

    Console.WriteLine(changes == 0 ? "  every file unchanged" : $"  {changes} files changed");
    if (!dry)
    {
        await MeasureAsync(http, file, onlyMissing: true);
        Save(path, file);
    }

    return 0;
}

static async Task<int> CheckAsync()
{
    using var http = Client();
    int bad = 0, files = 0;
    foreach (string path in Directory.EnumerateFiles(CatalogRoot(), "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var file = Read(path);
        // Each build's weights at its own pin when it has one (2026-12-10, review #9: a build's revision), the rest at the file's.
        var listings = new Dictionary<string, Listing>(StringComparer.Ordinal);
        async Task<Listing> At(string revision) => listings.TryGetValue(revision, out var known) ? known : listings[revision] = await ReadAsync(http, file.Repository, revision);
        IEnumerable<(string Name, long Bytes, string Sha, string Revision)> listed =
        [
            .. file.Mmproj is { } m ? [(m.Name, m.Bytes, m.Sha256, file.Revision)] : Array.Empty<(string, long, string, string)>(),
            .. file.Drafter is { } d ? [(d.Name, d.Bytes, d.Sha256, file.Revision)] : Array.Empty<(string, long, string, string)>(),
            .. file.Builds.SelectMany(b => (b.Parts is { Count: > 0 } parts ? parts : [b.File!]).Select(f => (f.Name, f.Bytes, f.Sha256, b.Revision ?? file.Revision))),
        ];
        foreach (var (name, bytes, sha, revision) in listed)
        {
            files++;
            var listing = await At(revision);
            var found = listing.Files.FirstOrDefault(f => f.Name == name);
            string verdict = found is null ? "MISSING" : found.Bytes != bytes ? "SIZE " + found.Bytes : found.Sha256 != sha ? "SHA-256 " + found.Sha256 : "OK";
            if (verdict != "OK")
            {
                bad++;
            }

            Console.WriteLine($"{verdict,-8} {file.Repository}/{name}");
        }

        // The measured input bytes (2026-12-11): each build's weights read again at their pin.
        foreach (var build in file.Builds)
        {
            var entries = build.Parts is { Count: > 0 } parts ? parts : [build.File!];
            if (entries.All(e => e.CpuBytes is null))
            {
                continue;
            }

            var tables = new List<IReadOnlyList<GgufTensorInfo>>();
            foreach (var entry in entries)
            {
                tables.Add(await TableAsync(http, file.Repository, build.Revision ?? file.Revision, entry.Name));
            }

            var measured = SplitInputBytes(tables);
            for (int i = 0; i < entries.Count; i++)
            {
                bool same = entries[i].CpuBytes == measured[i];
                bad += same ? 0 : 1;
                Console.WriteLine($"{(same ? "OK" : "CPU " + measured[i]),-8} {file.Repository}/{entries[i].Name} cpuBytes");
            }
        }
    }

    Console.WriteLine($"{files} files, {bad} mismatched");
    return bad == 0 ? 0 : 1;
}

// ── cpuBytes (2026-12-11, plan Item #6): the weights' input layer, which llama.cpp keeps in system memory ─────────────────────────────

static async Task<int> MeasureCommandAsync(string[] rest)
{
    if (rest.Length == 0)
    {
        return Usage();
    }

    var paths = rest[0] == "--all"
        ? Directory.EnumerateFiles(CatalogRoot(), "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
        : [FileFor(rest[0])];
    using var http = Client();
    foreach (string path in paths)
    {
        var file = File.Exists(path) ? Read(path) : throw new CatalogToolException("no catalog file at " + path);
        string revision = file.Revision;
        await MeasureAsync(http, file, onlyMissing: false);
        if (file.Revision != revision)
        {
            throw new CatalogToolException("a revision moved");   // never: the measure reads at the pins
        }

        Save(path, file);
    }

    return 0;
}

/// <summary>Every build's weights files measured at their pins (each build's own revision, else the file's); <paramref name="onlyMissing"/> skips measured ones.</summary>
static async Task MeasureAsync(HttpClient http, CatalogRepoFile file, bool onlyMissing)
{
    foreach (var build in file.Builds)
    {
        var entries = build.Parts is { Count: > 0 } parts ? parts : [build.File!];
        if (onlyMissing && entries.All(e => e.CpuBytes is not null))
        {
            continue;
        }

        string revision = build.Revision ?? file.Revision;
        var tables = new List<IReadOnlyList<GgufTensorInfo>>();
        foreach (var entry in entries)
        {
            tables.Add(await TableAsync(http, file.Repository, revision, entry.Name));
        }

        var bytes = SplitInputBytes(tables);
        for (int i = 0; i < entries.Count; i++)
        {
            entries[i].CpuBytes = bytes[i];
            Console.WriteLine($"  {file.Repository}/{entries[i].Name}: cpuBytes {bytes[i]} ({bytes[i] / 1_048_576.0:0.##} MiB)");
        }
    }
}

/// <summary>One file's tensor table at <paramref name="revision"/>: a ranged GET read as it streams and closed at the table's end.</summary>
static async Task<IReadOnlyList<GgufTensorInfo>> TableAsync(HttpClient http, string repository, string revision, string name)
{
    const long cap = 64L << 20;
    string url = "https://huggingface.co/" + repository + "/resolve/" + revision + "/" + string.Join('/', name.Split('/').Select(Uri.EscapeDataString));
    using var request = new HttpRequestMessage(HttpMethod.Get, url);
    request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, cap - 1);
    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    if (!response.IsSuccessStatusCode)
    {
        throw new CatalogToolException($"{repository}/{name}: Hugging Face answered {(int)response.StatusCode}");
    }

    using var stream = new BufferedStream(await response.Content.ReadAsStreamAsync(), 64 * 1024);
    var data = GgufReader.Read(stream, cap);
    return data is { TensorsComplete: true } ? data.Tensors : throw new CatalogToolException($"{repository}/{name}: the tensor table didn't read whole");
}

/// <summary>
/// Each part's input bytes (the app's <see cref="GgufReader.InputBytes"/>), the tied-embedding rule read across every part: with an output.weight in
/// any part, token_embd stays in system memory wherever it sits. An unknown tensor type is an error, never a guess.
/// </summary>
static long[] SplitInputBytes(IReadOnlyList<IReadOnlyList<GgufTensorInfo>> parts)
{
    bool ownOutput = parts.Any(p => p.Any(t => t.Name == "output.weight"));
    var marker = new GgufTensorInfo("output.weight", 0, [1]);
    return [.. parts.Select(p => GgufReader.InputBytes(ownOutput && !p.Any(t => t.Name == "output.weight") ? [.. p, marker] : p)
        ?? throw new CatalogToolException("a tensor type the reader doesn't know"))];
}

static HttpClient Client()
{
    var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("NeonSidekick-ModelCatalog/1.0");
    return http;
}

static async Task<Listing> ReadAsync(HttpClient http, string repository, string? revision)
{
    string url = Api + repository + (revision is null ? "" : "/revision/" + revision) + "?blobs=true&expand[]=gguf&expand[]=gated&expand[]=sha&expand[]=siblings";
    using var response = await http.GetAsync(url);
    if (!response.IsSuccessStatusCode)
    {
        throw new CatalogToolException($"{repository}: Hugging Face answered {(int)response.StatusCode}");
    }

    return Parse(await response.Content.ReadAsStringAsync()) with { Repository = repository };
}

static Listing Parse(string json)
{
    using var doc = JsonDocument.Parse(json);
    var root = doc.RootElement;
    if (root.TryGetProperty("gated", out var gated) && gated.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
    {
        throw new CatalogToolException("the repository is gated: the app downloads without a token");
    }

    string sha = root.GetProperty("sha").GetString() ?? throw new CatalogToolException("no commit in the answer");
    string? architecture = root.TryGetProperty("gguf", out var gguf) && gguf.TryGetProperty("architecture", out var arch) ? arch.GetString() : null;
    var files = new List<CatalogFileEntry>();
    foreach (var sibling in root.GetProperty("siblings").EnumerateArray())
    {
        string name = sibling.GetProperty("rfilename").GetString()!;
        if (sibling.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object && lfs.TryGetProperty("sha256", out var hash))
        {
            files.Add(new CatalogFileEntry { Name = name, Bytes = lfs.GetProperty("size").GetInt64(), Sha256 = hash.GetString()!.ToLowerInvariant() });
        }
    }

    return new Listing(sha, architecture, files);
}

static CatalogRepoFile Build(Listing listing, IReadOnlyList<string> quants, string? display, string? cardName, string? prefix, CatalogRepoFile? existing,
    string? drafterPath = null)
{
    string repository = existing?.Repository ?? listing.Repository ?? throw new CatalogToolException("no repository");
    var root = listing.Files.Where(f => !f.Name.Contains('/') && f.Name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)).ToList();
    var mmproj = PickProjector(root) ?? throw new CatalogToolException("the repository has no projector (mmproj-*.gguf); a built-in model needs one");
    // --drafter names one anywhere in the listing (2026-12-13); without it an existing file keeps its own, as display and card do, so a later
    // add of another quant never drops a drafter the root pick can't see.
    var drafter = drafterPath is null ? existing?.Drafter ?? PickDrafter(root) : NamedDrafter(listing.Files, drafterPath);
    string name = display ?? DisplayOf(repository);
    var card = (cardName is null ? SamplingCards.For(repository.Split('/')[1]) : SamplingCards.ByName(cardName))
        ?? throw new CatalogToolException(cardName is null ? "no card's rule matches the repository: name one with --card" : "no sampling card named " + cardName);
    Console.WriteLine("card: " + card.Name + (cardName is null ? " (by the rules)" : ""));
    var file = existing ?? new CatalogRepoFile { Repository = repository, Revision = listing.Revision, Display = name, Card = card.Name };
    file.Display = name;
    file.Card = card.Name;
    file.Mmproj = mmproj;
    file.Drafter = drafter;
    string idPrefix = prefix ?? (file.Builds.Count > 0 ? file.Builds[0].Id : name.ToLowerInvariant().Replace(' ', '-'));
    foreach (string quant in quants)
    {
        var (weights, parts) = PickQuant(root, listing.Files, quant);
        string first = weights?.Name ?? parts![0].Name;
        if (file.Builds.Any(b => (b.File?.Name ?? b.Parts?[0].Name) == first))
        {
            Console.WriteLine($"  {quant}: already listed");
            continue;
        }

        string id = file.Builds.Count == 0 ? idPrefix : idPrefix + "-" + ShortQuant(quant);
        file.Builds.Add(new CatalogBuild { Id = id, Quant = quant, File = weights, Parts = parts });
        Console.WriteLine($"  {id}: {first} {weights?.Bytes ?? parts!.Sum(p => p.Bytes)}" + (parts is null ? "" : $" ({parts.Count} parts)"));
    }

    return file;
}

static CatalogFileEntry? PickProjector(IReadOnlyList<CatalogFileEntry> root)
{
    var projectors = root.Where(f => f.Name.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase)).ToList();
    return projectors.FirstOrDefault(f => Regex.IsMatch(f.Name, @"(?<!b)f16", RegexOptions.IgnoreCase))
        ?? projectors.FirstOrDefault(f => f.Name.Contains("bf16", StringComparison.OrdinalIgnoreCase))
        ?? projectors.FirstOrDefault(f => f.Name.Contains("q8_0", StringComparison.OrdinalIgnoreCase));
}

// The kind from the file's own name, never its folder (2026-12-13: MTP/dflash-Qwen4-….gguf is a DFlash drafter): dflash…, else mtp.
static CatalogDrafterEntry NamedDrafter(IReadOnlyList<CatalogFileEntry> all, string path)
{
    var found = all.FirstOrDefault(f => f.Name == path) ?? throw new CatalogToolException("--drafter " + path + " is not in the repository's listing");
    string name = found.Name[(found.Name.LastIndexOf('/') + 1)..];
    return new CatalogDrafterEntry
    {
        Name = found.Name, Bytes = found.Bytes, Sha256 = found.Sha256,
        Kind = name.StartsWith("dflash", StringComparison.OrdinalIgnoreCase) ? "dflash" : null,
    };
}

static CatalogDrafterEntry? PickDrafter(IReadOnlyList<CatalogFileEntry> root)
{
    if (root.FirstOrDefault(f => f.Name.StartsWith("mtp-", StringComparison.OrdinalIgnoreCase)) is { } mtp)
    {
        return new CatalogDrafterEntry { Name = mtp.Name, Bytes = mtp.Bytes, Sha256 = mtp.Sha256 };
    }

    return root.FirstOrDefault(f => f.Name.StartsWith("dflash", StringComparison.OrdinalIgnoreCase)) is { } dflash
        ? new CatalogDrafterEntry { Name = dflash.Name, Bytes = dflash.Bytes, Sha256 = dflash.Sha256, Kind = "dflash" }
        : null;
}

// One file at the repository's root, or a split's parts anywhere in it (2026-12-09, Item #18: split GGUFs supported, kept with their folder).
static (CatalogFileEntry? File, List<CatalogFileEntry>? Parts) PickQuant(IReadOnlyList<CatalogFileEntry> root, IReadOnlyList<CatalogFileEntry> all, string quant)
{
    var parts = all.Where(f => Regex.IsMatch(f.Name[(f.Name.LastIndexOf('/') + 1)..], "-" + Regex.Escape(quant) + @"-\d{5}-of-\d{5}\.gguf$", RegexOptions.IgnoreCase))
        .OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
    if (parts.Count > 0)
    {
        return parts.Count >= 2 ? (null, parts) : throw new CatalogToolException(quant + ": one part of a split; the rest are missing");
    }

    var matches = root.Where(f => !f.Name.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase) && !f.Name.StartsWith("mtp-", StringComparison.OrdinalIgnoreCase)
        && f.Name.EndsWith("-" + quant + ".gguf", StringComparison.OrdinalIgnoreCase)).ToList();
    return matches.Count == 1 ? (matches[0], null) : throw new CatalogToolException($"{quant}: {matches.Count} files end -{quant}.gguf at the repository's root");
}

static string ShortQuant(string quant)
{
    string q = quant.ToLowerInvariant();
    if (q.StartsWith("ud-", StringComparison.Ordinal))
    {
        q = q[3..];
    }

    var match = Regex.Match(q, @"^(q\d|bf16|f16|iq\d)");
    return match.Success ? match.Value : Regex.Replace(q, "[^a-z0-9.-]", "-");
}

static string DisplayOf(string repository)
{
    string name = repository.Split('/')[1];
    name = Regex.Replace(name, "-GGUF$", "", RegexOptions.IgnoreCase);
    return name.Replace('-', ' ');
}

static CatalogRepoFile Read(string path) =>
    JsonSerializer.Deserialize(File.ReadAllText(path), EmbeddedCatalogJsonContext.Default.CatalogRepoFile) ?? throw new CatalogToolException(path + " is empty");

static void Save(string path, CatalogRepoFile file)
{
    // Checked with the app's own loader before it is written: a file the app would refuse is never saved.
    string text = EmbeddedCatalogFile.Write(file);
    var (_, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { [file.Repository + ".json"] = text });
    if (problems.Count > 0)
    {
        throw new CatalogToolException("the app would refuse it: " + string.Join("; ", problems));
    }

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}

static int SelfTest()
{
    string Hash(char c) => new(c, 64);
    string json = "{ \"sha\": \"" + new string('1', 40) + "\", \"gated\": false, \"gguf\": { \"architecture\": \"gemma4\" }, \"siblings\": ["
        + string.Join(", ", new[]
        {
            ("x-Q4_K_M.gguf", 100L, 'a'), ("x-UD-Q5_K_XL.gguf", 120L, 'b'), ("mmproj-BF16.gguf", 10L, 'c'), ("mmproj-F16.gguf", 10L, 'd'),
            ("mmproj-F32.gguf", 20L, 'e'), ("mtp-x.gguf", 5L, 'f'), ("README.md", 1L, '0'),
            ("Q8_0/x-Q8_0-00001-of-00002.gguf", 150L, '1'), ("Q8_0/x-Q8_0-00002-of-00002.gguf", 50L, '2'), ("MTP/dflash-x-Q8_0.gguf", 7L, '3'),
        }.Select(f => "{ \"rfilename\": \"" + f.Item1 + "\"" + (f.Item1.EndsWith(".md", StringComparison.Ordinal) ? "" : ", \"lfs\": { \"size\": " + f.Item2.ToString(CultureInfo.InvariantCulture) + ", \"sha256\": \"" + Hash(f.Item3) + "\" }") + " }"))
        + "] }";
    var listing = Parse(json) with { Repository = "owner/Gemma-4-X-GGUF" };
    int failures = 0;
    void Expect(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        failures += ok ? 0 : 1;
    }

    Expect(listing.Architecture == "gemma4", "the architecture is read");
    Expect(listing.Files.Count == 9, "the README (no lfs) is left out");
    var file = Build(listing, ["Q4_K_M"], null, "Gemma 4", null, null);
    Expect(file.Mmproj!.Name == "mmproj-F16.gguf", "F16 is the projector, over BF16 and F32");
    Expect(file.Drafter?.Name == "mtp-x.gguf" && file.Drafter.Kind is null, "the root mtp file is the drafter");
    Expect(file.Display == "Gemma 4 X" && file.Builds[0].Id == "gemma-4-x", "the name and id from the repository");
    var merged = Build(listing, ["UD-Q5_K_XL", "Q4_K_M"], null, null, null, file);
    Expect(merged.Builds.Count == 2 && merged.Builds[1].Id == "gemma-4-x-q5", "a merge adds the new quant once, named <prefix>-q5");
    Expect(merged.Card == "Gemma 4", "the card kept");
    var split = Build(listing, ["Q8_0"], null, null, null, merged);
    Expect(split.Builds.Count == 3 && split.Builds[2].File is null && split.Builds[2].Parts!.Select(p => p.Name).SequenceEqual(["Q8_0/x-Q8_0-00001-of-00002.gguf", "Q8_0/x-Q8_0-00002-of-00002.gguf"]),
        "a split quant's parts, in order, with their folder");
    var named = Build(listing, ["Q4_K_M"], null, "Gemma 4", null, null, "MTP/dflash-x-Q8_0.gguf");
    Expect(named.Drafter?.Name == "MTP/dflash-x-Q8_0.gguf" && named.Drafter.Kind == "dflash" && named.Drafter.Bytes == 7, "--drafter in a folder, its kind from its name");
    var kept = Build(listing, ["UD-Q5_K_XL"], null, null, null, named);
    Expect(kept.Drafter?.Name == "MTP/dflash-x-Q8_0.gguf" && kept.Drafter.Kind == "dflash", "a later add without --drafter keeps the file's drafter");
    bool refused = false;
    try { Build(listing, ["Q4_K_M"], null, "Gemma 4", null, null, "MTP/none.gguf"); } catch (CatalogToolException) { refused = true; }
    Expect(refused, "--drafter a path not listed is an error");
    var (models, problems) = EmbeddedCatalogFile.Load(new Dictionary<string, string> { [split.Repository + ".json"] = EmbeddedCatalogFile.Write(split) });
    Expect(problems.Count == 0 && models.Count == 3 && models.Any(m => m.Parts.Count == 2 && m.Model.Bytes == 200), "the app's loader takes it, the split whole");
    // The input layer split across parts (2026-12-11): token_embd in part 1 counted because part 1 has output.weight; per_layer_token_embd in part 2.
    GgufTensorInfo T(string n, uint type, params long[] dims) => new(n, type, dims);
    var bytes = SplitInputBytes([
        [T("token_embd.weight", 20, 2048, 1024), T("output.weight", 14, 2048, 1024), T("blk.0.attn_q.weight", 12, 2048, 2048)],
        [T("per_layer_token_embd.weight", 20, 8192, 4096)]]);
    Expect(bytes.SequenceEqual([2048L * 1024 / 32 * 18, 8192L * 4096 / 32 * 18]), "each part's input layer, the tied rule across the parts");
    var tied = SplitInputBytes([[T("token_embd.weight", 20, 2048, 1024)], [T("per_layer_token_embd.weight", 20, 8192, 4096)]]);
    Expect(tied.SequenceEqual([0L, 8192L * 4096 / 32 * 18]), "no output.weight anywhere: token_embd is the GPU's too");
    var entry = new CatalogFileEntry { Name = "x.gguf", Bytes = 10, Sha256 = Hash('a'), CpuBytes = 4 };
    var round = EmbeddedCatalogFile.Write(new CatalogRepoFile { Repository = "o/r", Revision = new string('1', 40), Display = "X", Card = "Gemma 4", Mmproj = file.Mmproj, Builds = [new CatalogBuild { Id = "x", Quant = "Q4", File = entry }] });
    Expect(round.Contains("\"cpuBytes\": 4", StringComparison.Ordinal), "cpuBytes is written");
    Console.WriteLine(failures == 0 ? "self-test passed" : failures + " failed");
    return failures == 0 ? 0 : 1;
}

internal sealed record Listing(string Revision, string? Architecture, IReadOnlyList<CatalogFileEntry> Files)
{
    public string? Repository { get; init; }
}

internal sealed class CatalogToolException(string message) : Exception(message);
