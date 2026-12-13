using System.Globalization;
using System.Text.RegularExpressions;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// One file of a repo: its path in the repo and, when the answer gave it (<c>?blobs=true</c>), its exact size and, for an LFS file, its SHA-256
/// (2026-12-09, Item #18: an install pins what the pane showed; a file without one can't be installed).
/// </summary>
public sealed record HfFile(string Path, long? Bytes, string? Sha256 = null);

/// <summary>
/// One Hugging Face model repo as <c>/hf</c> and the <c>hf_*</c> tools see it (2026-12-05): what the API said, with the capability
/// flags worked out once on parse (<see cref="HfParse"/>). Nothing here is persisted.
/// </summary>
/// <param name="Params">Total parameters: the GGUF header's <c>total</c>, or the name's <c>27B</c> when the header is a side file's or missing (<see cref="ParamsFromName"/>).</param>
/// <param name="ActiveParams">A mixture of experts' active parameters, from an <c>A3B</c> in the name.</param>
/// <param name="Context">The header's <c>context_length</c>; null with no usable header.</param>
/// <param name="Tools">The chat template handles <c>tools</c>: true, false, or null when there is no template to read.</param>
/// <param name="Imatrix">The API's <c>gguf.quantize_imatrix_file</c> is set, the id has <c>-i1-</c>, or a tag says <c>imatrix</c>.</param>
public sealed partial record HfRepo(
    string Id,
    long Downloads,
    long Likes,
    DateTimeOffset? Updated,
    DateTimeOffset? Created,
    string? Pipeline,
    IReadOnlyList<string> Tags,
    string? License,
    string? LicenseName,
    string? LicenseLink,
    bool Gated,
    IReadOnlyList<HfFile> Files,
    long? Params,
    long? ActiveParams,
    long? Context,
    bool? Tools,
    string? BaseModel,
    bool Imatrix,
    bool ParamsFromName,
    string? Architecture)
{
    /// <summary>The commit the answer described (its <c>sha</c>, 40 hex; Item #18: an install pins it), or null.</summary>
    public string? Revision { get; init; }

    /// <summary>
    /// The Hub's trending score (2026-12-11, the user's pick: the band under the list and the repo page, never a column): the search answer's
    /// <c>trendingScore</c>, which may be fractional; null when not given (the single-repo read carries none).
    /// </summary>
    public double? Trending { get; init; }

    /// <summary>The owner, before the slash.</summary>
    public string Owner => Id[..Math.Max(0, Id.IndexOf('/', StringComparison.Ordinal))];

    /// <summary>The name, after the slash.</summary>
    public string Name => Id[(Id.IndexOf('/', StringComparison.Ordinal) + 1)..];

    /// <summary>Any <c>.gguf</c> file at all: the pane's and hf_search's rows all have one; hf_search with all may list others.</summary>
    public bool IsGguf => Files.Any(f => f.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A chat repo, not speech, pictures, video or embeddings (2026-12-05, the user's OK): a closed deny-list of <c>pipeline_tag</c>s, so a new
    /// or missing tag stays shown. The pane and hf_search without all leave the others out.
    /// </summary>
    public bool IsChat => Pipeline is null || !HfText.NonChatPipelines.Contains(Pipeline);

    /// <summary>👁️: any file whose name contains <c>mmproj</c>, both naming styles (<c>mmproj-X-f16.gguf</c>, <c>X.mmproj-Q8_0.gguf</c>).</summary>
    public bool Vision => Files.Any(f => HfQuants.IsMmproj(f.Path));

    /// <summary>
    /// ⚡: an <c>MTP/</c> folder or an <c>mtp-*</c> file, or <c>MTP</c> as a whole word in the id (heads built into every weight file); any
    /// <see cref="DraftKinds"/> too (2026-12-12), so <c>drafter dflash</c> reads as <c>dflash</c>.
    /// </summary>
    public bool Drafter => Files.Any(f => HfQuants.IsDrafter(f.Path)) || BuiltInHeads || DraftKinds.Count > 0;

    /// <summary>
    /// The drafter kinds the repo has, in <see cref="HfQuants.DraftKinds"/>' order (2026-12-12, the user's ask: search for DFlash as opposed
    /// to MTP): a file of that kind (<see cref="HfQuants.DraftKind"/>), or the kind as a word of the name, case ignored, a version's digits
    /// allowed after it (<c>-DFlash-</c>, <c>-MTP-DFlash2</c>); <c>mtp</c> also for heads built into the weights (<see cref="BuiltInHeads"/>).
    /// </summary>
    public IReadOnlyList<string> DraftKinds => _draftKinds ??= [.. HfQuants.DraftKinds.Where(kind =>
        Files.Any(f => HfQuants.DraftKind(f.Path) == kind) || KindInName(Name, kind) || (kind == "mtp" && BuiltInHeads))];

    private IReadOnlyList<string>? _draftKinds;

    /// <summary><paramref name="kind"/> as a word of <paramref name="name"/>: case ignored, digits allowed after it (a version: <c>DFlash2</c>).</summary>
    private static bool KindInName(string name, string kind)
    {
        for (int at = name.IndexOf(kind, StringComparison.OrdinalIgnoreCase); at >= 0; at = name.IndexOf(kind, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = at + kind.Length;
            while (end < name.Length && char.IsAsciiDigit(name[end]))
            {
                end++;
            }

            if ((at == 0 || !char.IsAsciiLetterOrDigit(name[at - 1])) && (end == name.Length || !char.IsAsciiLetterOrDigit(name[end])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>MTP heads inside the weights: <c>MTP</c> as a whole word of the id (<c>-MTP-</c>, <c>_MTP_</c>, <c>MTP-GGUF</c>), no separate file.</summary>
    public bool BuiltInHeads => MtpWord().IsMatch(Name) && !Files.Any(f => HfQuants.IsDrafter(f.Path));

    /// <summary>⛓️‍💥: <c>abliterat</c>, <c>uncensor</c> or <c>heretic</c> in the id or the tags (Hugging Face adds the tags itself).</summary>
    public bool Uncensored => HfText.UncensoredStems.Any(stem => Id.Contains(stem, StringComparison.OrdinalIgnoreCase)
        || Tags.Any(t => t.Contains(stem, StringComparison.OrdinalIgnoreCase)));

    /// <summary>An open license: one of <see cref="HfText.OpenLicenses"/>. Anything else, <c>other</c> and none included, takes ⚖️.</summary>
    public bool OpenLicense => License is { } id && HfText.OpenLicenses.Contains(id);

    /// <summary>Unsloth's <c>UD-</c> quants: the <c>dynamic</c> note.</summary>
    public bool Dynamic => Files.Any(f => HfQuants.Label(f.Path) is { } label && label.StartsWith("UD-", StringComparison.Ordinal));

    /// <summary>
    /// How far a header's count may run past the name's size before <see cref="NamedParams"/> says so (2026-12-12, the user's ask: OpenUncensored's
    /// Qwen4-35B-A3B reads 55.5B in its header, an n-gram embedding table Qwen's "35B" leaves out).
    /// </summary>
    public const double NameGapRatio = 1.25;

    /// <summary>
    /// The name's size when the header's count runs more than <see cref="NameGapRatio"/> past it (2026-12-12, the user's pick: the column keeps
    /// the file's count, which decides the fit, and the details line, the repo's page and <c>hf_repo</c> add "(the name says 35B)"); null when
    /// the name gives no size, the count is the name's already (<see cref="ParamsFromName"/>) or the header reads at or under the name's (a
    /// drafter's header, a distill named after its source). Pure.
    /// </summary>
    public long? NamedParams =>
        !ParamsFromName && Params is { } read && HfParse.ParamsFromName(Name) is { } named and > 0 && read > named * NameGapRatio ? named : null;

    /// <summary>The quants, side files and the rest (<see cref="HfQuants.Group"/>), worked out once.</summary>
    public HfQuantSet Quants => _quants ??= HfQuants.Group(Files);

    private HfQuantSet? _quants;

    [GeneratedRegex(@"(?<![A-Za-z0-9])MTP(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex MtpWord();

    /// <summary>
    /// Parameters as a row shows them: <c>35B</c> at 10B and over, <c>9.6B</c> under, <c>500M</c> under 1B; the unit picked after the rounding
    /// (2026-12-07, review #72: 999.6M read <c>1000M</c>).
    /// </summary>
    public static string ParamsLabel(long count)
    {
        double b = count / 1e9;
        string millions = Math.Round(count / 1e6).ToString("0", CultureInfo.InvariantCulture);
        if (b < 1 && millions.Length < 4)
        {
            return millions + "M";
        }

        return (b >= 10 ? Math.Round(b).ToString("0", CultureInfo.InvariantCulture) : Math.Round(b, 1).ToString("0.#", CultureInfo.InvariantCulture)) + "B";
    }

    /// <summary>
    /// A context as a row shows it: <c>1M</c>, <c>256k</c>, <c>40k</c>, <c>1.5M</c>; the unit picked after the rounding (2026-12-08, review #63:
    /// 1,048,000 tokens read <c>1023k</c>, a token more <c>1024k</c>), as <see cref="CountLabel"/> does.
    /// </summary>
    public static string ContextLabel(long tokens)
    {
        double k = Math.Round(tokens / 1024.0);
        if (k < 1024)
        {
            return k.ToString("0", CultureInfo.InvariantCulture) + "k";
        }

        return Math.Round(tokens / (double)(1 << 20), 1).ToString("0.#", CultureInfo.InvariantCulture) + "M";
    }

    /// <summary>
    /// A count as the rows show downloads and likes: <c>870</c>, <c>1.1k</c>, <c>980.1k</c>, <c>7.42M</c>; the unit picked after the rounding
    /// (2026-12-07, review #72: 999,950 read <c>1000.0k</c>).
    /// </summary>
    public static string CountLabel(long count)
    {
        string thousands = (count / 1e3).ToString("0.0", CultureInfo.InvariantCulture);
        return count >= 1_000_000 || (count >= 1_000 && thousands.Length > "999.9".Length) ? (count / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M"
            : count >= 1_000 ? thousands + "k"
            : count.ToString(CultureInfo.InvariantCulture);
    }
}
