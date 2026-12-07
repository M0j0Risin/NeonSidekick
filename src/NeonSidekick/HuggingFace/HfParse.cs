using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// The Hugging Face API's answers read with <see cref="JsonDocument"/> (no serializer context: nothing is persisted), as
/// <c>YouTubeSearch.ParseSearch</c> reads YouTube's. Every parser is null or empty on anything unexpected. Pure.
/// </summary>
public static partial class HfParse
{
    /// <summary>The header architectures that mean the API read a side file's header, not the weights': a projector or a drafter.</summary>
    public static readonly IReadOnlySet<string> SideArchitectures = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "clip", "dflash", "mtp", "eagle", "eagle3", "dspark" };   // dspark since 2026-12-07 (the user's find)

    /// <summary>A search's or a quants-of list's repos.</summary>
    public static IReadOnlyList<HfRepo> Search(string? json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? "");
            return doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().Select(Repo).OfType<HfRepo>().ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>One repo's answer (<c>/api/models/&lt;id&gt;?blobs=true</c>).</summary>
    public static HfRepo? Repo(string? json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? "");
            return Repo(doc.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static HfRepo? Repo(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Text(e, "id") is not { } id || !HfHub.IsRepoId(id))
        {
            return null;
        }

        var tags = e.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
            ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
            : new List<string>();
        var files = e.TryGetProperty("siblings", out var s) && s.ValueKind == JsonValueKind.Array
            ? s.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object && Text(x, "rfilename") is not null)
                .Select(x => new HfFile(Text(x, "rfilename")!, Long(x, "size") is { } size ? size : x.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object ? Long(lfs, "size") : null))
                .ToList()
            : new List<HfFile>();

        var card = e.TryGetProperty("cardData", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;
        string? license = card.ValueKind == JsonValueKind.Object ? Text(card, "license") : null;
        if (license is null && card.ValueKind == JsonValueKind.Object && card.TryGetProperty("license", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            license = list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).FirstOrDefault();
        }

        license ??= tags.Where(x => x.StartsWith("license:", StringComparison.Ordinal)).Select(x => x["license:".Length..]).FirstOrDefault();
        string? baseModel = BaseModel(card, tags);

        // The header the API read: ignored when it is a side file's (a projector, a drafter) or missing.
        var gguf = e.TryGetProperty("gguf", out var g) && g.ValueKind == JsonValueKind.Object ? g : default;
        string? arch = gguf.ValueKind == JsonValueKind.Object ? Text(gguf, "architecture") : null;
        bool header = arch is not null && !SideArchitectures.Contains(arch);
        long? total = header ? Long(gguf, "total") : null;
        long? context = header ? Long(gguf, "context_length") : null;
        string? template = header ? Text(gguf, "chat_template") : null;
        bool imatrixFile = gguf.ValueKind == JsonValueKind.Object && Text(gguf, "quantize_imatrix_file") is { Length: > 0 };

        string name = id[(id.IndexOf('/', StringComparison.Ordinal) + 1)..];
        long? fromName = ParamsFromName(name);
        bool useName = total is not > 0;
        bool gated = e.TryGetProperty("gated", out var gate) && (gate.ValueKind == JsonValueKind.String || gate.ValueKind == JsonValueKind.True);

        return new HfRepo(
            id,
            Long(e, "downloads") ?? 0,
            Long(e, "likes") ?? 0,
            Date(e, "lastModified"),
            Date(e, "createdAt"),
            Text(e, "pipeline_tag"),
            tags,
            license?.ToLowerInvariant(),
            card.ValueKind == JsonValueKind.Object ? Text(card, "license_name") : null,
            card.ValueKind == JsonValueKind.Object ? Text(card, "license_link") : null,
            gated,
            files,
            useName ? fromName : total,
            ActiveFromName(name),
            context,
            template is null ? null : template.Contains("tools", StringComparison.Ordinal),
            baseModel,
            imatrixFile || id.Contains("-i1-", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-i1-GGUF", StringComparison.OrdinalIgnoreCase)
                || tags.Any(x => x.Equals("imatrix", StringComparison.OrdinalIgnoreCase)),
            useName && fromName is not null,
            header ? arch : null);
    }

    /// <summary>
    /// The base model: <c>cardData.base_model</c> (a string or a list's first), else a <c>base_model:quantized:X</c> tag, else a plain
    /// <c>base_model:X</c> tag. Only a valid repo id.
    /// </summary>
    private static string? BaseModel(JsonElement card, IReadOnlyList<string> tags)
    {
        if (card.ValueKind == JsonValueKind.Object && card.TryGetProperty("base_model", out var b))
        {
            string? named = b.ValueKind switch
            {
                JsonValueKind.String => b.GetString(),
                JsonValueKind.Array => b.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).FirstOrDefault(),
                _ => null,
            };
            if (named is not null && HfHub.IsRepoId(named.Trim()))
            {
                return named.Trim();
            }
        }

        const string Quantized = "base_model:quantized:";
        const string Plain = "base_model:";
        return tags.Where(x => x.StartsWith(Quantized, StringComparison.Ordinal)).Select(x => x[Quantized.Length..]).FirstOrDefault(HfHub.IsRepoId)
            ?? tags.Where(x => x.StartsWith(Plain, StringComparison.Ordinal) && x.IndexOf(':', Plain.Length) < 0).Select(x => x[Plain.Length..]).FirstOrDefault(HfHub.IsRepoId);
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(\d+(?:\.\d+)?)([BbMm])(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex SizeInName();

    [GeneratedRegex(@"(?<![A-Za-z0-9])A(\d+(?:\.\d+)?)B(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex ActiveInName();

    /// <summary>A mixture of experts' <c>8x7B</c> (2026-12-06, review #60): the experts and each one's size.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9.])(\d+)[xX](\d+(?:\.\d+)?)([BbMm])(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex ExpertsInName();

    /// <summary>
    /// The most parameters a count is taken as (2026-12-06, review #1): a typed or owner-written number past it (<c>99999999999999999999b</c>,
    /// whose <c>double</c> is too large for a <c>long</c>) reads as this huge size, never a negative or garbage one.
    /// </summary>
    public const long MaxCount = 1_000_000_000_000_000;

    /// <summary><paramref name="number"/> (a size word's digits) times <paramref name="unit"/>, held to <see cref="MaxCount"/>.</summary>
    public static long Count(double number, double unit)
    {
        double value = number * unit;
        return double.IsNaN(value) || value >= MaxCount ? MaxCount : value <= 0 ? 0 : (long)value;
    }

    /// <summary>
    /// The parameters a name gives (<c>Qwen3.8-27B</c>, <c>35B-A3B</c>, <c>0.6B</c>, <c>500M</c>, <c>Mixtral-8x7B</c>): the largest size word,
    /// never the active one. A mixture's <c>N</c>x<c>M</c> reads as N×M, an upper bound (the experts share their attention layers: Mixtral 8x7B
    /// is 46.7B, not 56B), and "(from the name)" already marks it as a guess.
    /// </summary>
    public static long? ParamsFromName(string name)
    {
        long? best = null;
        foreach (Match m in SizeInName().Matches(name ?? ""))
        {
            if (m.Index > 0 && name![m.Index - 1] is 'A' or 'a')
            {
                continue;
            }

            double n = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            long count = Count(n, m.Groups[2].Value is "B" or "b" ? 1e9 : 1e6);
            best = best is null ? count : Math.Max(best.Value, count);
        }

        foreach (Match m in ExpertsInName().Matches(name ?? ""))
        {
            double experts = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double each = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            long count = Count(experts * each, m.Groups[3].Value is "B" or "b" ? 1e9 : 1e6);
            best = best is null ? count : Math.Max(best.Value, count);
        }

        return best;
    }

    /// <summary>A mixture of experts' active parameters, from an <c>A3B</c> in the name.</summary>
    public static long? ActiveFromName(string name) =>
        ActiveInName().Match(name ?? "") is { Success: true } m ? Count(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), 1e9) : null;

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.TryGetInt64(out long n) ? n : (long)v.GetDouble()
            : null;

    private static DateTimeOffset? Date(JsonElement e, string name) =>
        Text(e, name) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}
