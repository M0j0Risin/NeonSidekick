using System.Globalization;
using System.Text.RegularExpressions;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// One weight quant of a repo: its label (<c>Q4_K_M</c>, <c>UD-Q5_K_XL</c>, <c>BF16</c>), its files (the parts of a split one, joined), and
/// the size when every part's is known.
/// </summary>
/// <param name="Shown">What the Files tab shows for it: the file name, <c>BF16/ (2 parts)</c> for a split folder, <c>X (3 parts)</c> for a split file.</param>
public sealed record HfQuant(string Label, IReadOnlyList<string> Paths, long? Bytes, string Shown)
{
    /// <summary>The label with <c>UD-</c> looked past, as the search's quant words match it.</summary>
    public string Bare => HfQuants.Bare(Label);

    /// <summary>
    /// What tells this quant from others of the same label in its repo (2026-12-06, the user's ask: nine files read <c>NVFP4</c>): <c>VERY-LOW</c>,
    /// <c>ORIG</c>, <c>Instruct</c>; null when its label is alone in the repo or nothing tells them apart (<see cref="HfQuants.Group"/>).
    /// </summary>
    public string? Tier { get; init; }

    /// <summary>
    /// The author's own name for the quant, not one the label pattern knows (2026-12-12, the user's find: nerkyor's <c>Q2LynnStyle-MTP</c>):
    /// <see cref="Label"/> is <see cref="HfQuants.CustomLabel"/>'s, the row shows size and fit as any quant's, and Tab completion leaves it out
    /// (<see cref="HfQuants.Labels"/>), since the search can't type it.
    /// </summary>
    public bool Custom { get; init; }

    /// <summary>The Quant column's text: the label, then the tier when there is one (<c>NVFP4 VERY-LOW</c>).</summary>
    public string Title => Tier is null ? Label : Label + " " + Tier;
}

/// <summary>A repo's files sorted out: the weight quants (smallest first), the projectors, the drafters, and everything else.</summary>
public sealed record HfQuantSet(IReadOnlyList<HfQuant> Quants, IReadOnlyList<HfFile> Mmproj, IReadOnlyList<HfFile> Drafters, IReadOnlyList<HfFile> Other)
{
    /// <summary>The smallest projector's size, the one a start would take (0 with none or no size).</summary>
    public long MmprojBytes => Mmproj.Where(f => f.Bytes is not null).Select(f => f.Bytes!.Value).DefaultIfEmpty(0).Min();

    /// <summary>
    /// The drafters the app can launch (2026-12-13, review #17): those with a <see cref="HfQuants.LaunchKind"/>, MTP or DFlash. EAGLE3 and
    /// DSpark files stay in <see cref="Drafters"/> (shown, searched) but are never offered, counted or started as an MTP drafter.
    /// </summary>
    public IReadOnlyList<HfFile> Loadable => _loadable ??= [.. Drafters.Where(f => HfQuants.LaunchKind(f.Path) is not null)];

    private IReadOnlyList<HfFile>? _loadable;

    /// <summary>The smallest loadable drafter's size (0 with none or no size).</summary>
    public long DrafterBytes => Loadable.Where(f => f.Bytes is not null).Select(f => f.Bytes!.Value).DefaultIfEmpty(0).Min();

    /// <summary>
    /// The kind of the smallest loadable drafter, the one <see cref="DrafterBytes"/> counts (2026-12-11, plan Item #6; by
    /// <see cref="HfQuants.LaunchKind"/> since 2026-12-13); its draft context follows it (<see cref="EmbeddedLlm.LlamaArguments.DraftContextMiB(EmbeddedLlm.DraftKind)"/>).
    /// </summary>
    public EmbeddedLlm.DraftKind DrafterKind => Loadable.Where(f => f.Bytes is not null).MinBy(f => f.Bytes!.Value) is { } smallest
        ? HfQuants.LaunchKind(smallest.Path) ?? EmbeddedLlm.DraftKind.Mtp
        : EmbeddedLlm.DraftKind.Mtp;
}

/// <summary>
/// GGUF quants read from file names (2026-12-05, <c>/hf</c>): the label, split parts joined, side files kept apart, and the size estimate
/// a list row shows before the repo page's exact sizes. Pure.
/// </summary>
public static partial class HfQuants
{
    /// <summary>
    /// Bits per weight, llama.cpp's whole list (checked against <c>unsloth/Qwen3.8-27B-GGUF</c>'s exact sizes: within ±2 % for the common ones).
    /// <c>MXFP4_MOE</c> is Unsloth's name for a mixture of experts' MXFP4. Pinned.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> BitsPerWeight = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["IQ1_S"] = 1.56, ["IQ1_M"] = 1.75, ["IQ2_XXS"] = 2.06, ["IQ2_XS"] = 2.31, ["IQ2_S"] = 2.5, ["IQ2_M"] = 2.7,
        ["IQ3_XXS"] = 3.06, ["IQ3_XS"] = 3.3, ["IQ3_S"] = 3.44, ["IQ3_M"] = 3.66, ["IQ4_XS"] = 4.25, ["IQ4_NL"] = 4.5,
        ["Q2_K"] = 2.96, ["Q3_K_S"] = 3.5, ["Q3_K_M"] = 3.91, ["Q3_K_L"] = 4.27, ["Q4_0"] = 4.5, ["Q4_1"] = 5.0, ["Q4_K_S"] = 4.58, ["Q4_K_M"] = 4.85,
        ["Q5_0"] = 5.5, ["Q5_1"] = 6.0, ["Q5_K_S"] = 5.54, ["Q5_K_M"] = 5.69, ["Q6_K"] = 6.56, ["Q8_0"] = 8.5,
        ["MXFP4"] = 4.25, ["MXFP4_MOE"] = 4.25, ["NVFP4"] = 4.5, ["BF16"] = 16, ["F16"] = 16, ["F32"] = 32,
        // The 2-bit packs of ternary models (2026-12-07, the user's find: prism-ml/Ternary-Bonsai-27B-gguf): Q2_0 and PQ2_0 7.17 GB of 27B
        // (group-128), Q2_G64 7.59 GB (group-64).
        ["Q2_0"] = 2.125, ["PQ2_0"] = 2.125, ["Q2_G64"] = 2.25,
    };

    /// <summary>
    /// Labels the embedded (upstream) llama.cpp can't load (2026-12-07, the user's pick: "list all, mark fork-only"): the Files tab and <c>hf_repo</c>
    /// show <see cref="HfText.ForkOnlyNote"/> in place of a mark and a context, and none is ever a best fit. By name, because the name is what
    /// says it: <c>prism-ml</c>'s card says upstream's Q2_0 packing is group-64 and ships that as <c>Q2_g64</c>, while its <c>Q2_0</c> and
    /// <c>PQ2_0</c> are the PrismML fork's group-128 packs. <c>Q2_G64</c> is a normal quant. Pinned.
    /// </summary>
    public static readonly IReadOnlySet<string> ForkOnly = new HashSet<string>(StringComparer.Ordinal) { "PQ2_0", "Q2_0" };

    /// <summary>Whether <paramref name="label"/> is <see cref="ForkOnly"/> (<c>UD-</c> looked past, any case).</summary>
    public static bool IsForkOnly(string label) => ForkOnly.Contains(Bare(label.ToUpperInvariant()));

    /// <summary>
    /// llama.cpp's own sidecar names (2026-12-07, the user's find: a <c>-dspark-</c> drafter read as the model): one list for
    /// <see cref="IsDrafter"/> and <see cref="HfReport.TagCandidates"/>, so the two can't drift apart again. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> Sidecars = ["mtp-", "dflash-", "eagle3-", "dspark-"];

    /// <summary>A label the table lacks (Unsloth's <c>Q4_K_XL</c>, <c>Q6_K_L</c>…) takes its family's figure times this: within −7 % to +9 % of nine live labels. Pinned.</summary>
    public const double UnlistedFactor = 1.05;

    /// <summary>The quants the completion offers before any are loaded, and the order a <c>Q</c> word lists them in.</summary>
    public static readonly IReadOnlyList<string> Fixed =
        ["Q2_K", "Q3_K_M", "Q4_K_M", "Q4_K_S", "Q5_K_M", "Q5_K_S", "Q6_K", "Q8_0", "IQ1_S", "IQ2_XXS", "IQ3_XXS", "IQ4_XS", "BF16", "F16", "MXFP4"];

    [GeneratedRegex(@"(?<![A-Za-z0-9])(UD-)?(PQ2_0|Q2_G64|Q2_0|IQ[1-4]_(?:XXS|XS|NL|S|M)|Q[2-8]_K(?:_(?:XXL|XL|L|M|S))?|Q[4-8]_[01]|MXFP4_MOE|MXFP4|NVFP4|BF16|F16|F32)(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    [GeneratedRegex(@"-(\d{5})-of-(\d{5})(?=\.gguf$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SplitPattern();

    [GeneratedRegex(@"^Q(\d)_K", RegexOptions.CultureInvariant)]
    private static partial Regex KFamily();

    [GeneratedRegex(@"[^-_.]+", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    /// <summary>The quant label in a file name, upper-cased (<c>UD-</c> kept), or null for none. The last match wins: <c>X-Q4_K_M.gguf</c>.</summary>
    public static string? Label(string path)
    {
        string name = FileName(path);
        if (!name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var matches = LabelPattern().Matches(name);
        return matches.Count == 0 ? null : (matches[^1].Groups[1].Value + matches[^1].Groups[2].Value).ToUpperInvariant();
    }

    /// <summary>A label with <c>UD-</c> looked past.</summary>
    public static string Bare(string label) => label.StartsWith("UD-", StringComparison.OrdinalIgnoreCase) ? label[3..] : label;

    /// <summary>A vision projector: the name contains <c>mmproj</c> anywhere (mradermacher's <c>X.mmproj-Q8_0.gguf</c> must never read as a Q8_0 quant).</summary>
    public static bool IsMmproj(string path) => FileName(path).Contains("mmproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A drafter: an <c>mtp-*</c> file, a file whose name holds one of llama.cpp's <see cref="Sidecars"/> anywhere, case-sensitive as llama.cpp's
    /// own check (2026-12-07, the user's find: <c>X-dspark-Q4_1.gguf</c> read as a Q4_1 quant), so a quant's <c>NVFP4-MTP-HIGH</c> tier stays a
    /// quant; or a file under a folder named for a kind (<see cref="FolderKind"/>: <c>MTP/</c>, and since 2026-12-13, review #4, <c>dflash/</c>,
    /// <c>eagle3/</c>…).
    /// </summary>
    public static bool IsDrafter(string path) => DraftKind(path) is not null;

    /// <summary>
    /// The drafter kinds, one per <see cref="Sidecars"/> entry in its order (2026-12-12, the user's ask: search for DFlash as opposed to MTP):
    /// the search words <c>mtp</c>, <c>dflash</c>, <c>eagle3</c> and <c>dspark</c>, and the names a repo's kinds are shown by. Pinned.
    /// </summary>
    public static IReadOnlyList<string> DraftKinds => [.. Sidecars.Select(s => s.TrimEnd('-'))];

    /// <summary>
    /// The kind of drafter <paramref name="path"/> is (2026-12-12): the file name's own first, <c>mtp</c> for an <c>mtp-*</c> file, else the first of
    /// <see cref="Sidecars"/> the name holds (case-sensitive, as llama.cpp's check), without its dash; only a name with none takes its folder's
    /// (<see cref="FolderKind"/>). Name before folder since 2026-12-13: Qwen4 35B A3B's drafter is <c>MTP/dflash-Qwen4-35B-A3B-Q8_0.gguf</c>, a
    /// DFlash drafter under an <c>MTP/</c> folder. Null for no drafter.
    /// <para>Since 2026-12-14 (review #5) a name that <i>starts</i> with a kind's word is that kind whatever its case (<c>MTP/DFlash-Model-Q8_0.gguf</c>
    /// is a DFlash drafter, as the old <c>dflash-</c> check read it, not its folder's MTP); inside a name the word still counts only in llama.cpp's case,
    /// so a quant's <c>NVFP4-MTP-HIGH</c> tier stays a quant.</para>
    /// </summary>
    public static string? DraftKind(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
        {
            return null;   // a drafter is a GGUF: dflash/config.json or eagle3/README.md is none (2026-12-13, review #12)
        }

        string name = FileName(path);
        if (Sidecars.FirstOrDefault(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase)) is { } lead)
        {
            return lead.TrimEnd('-');
        }

        return Sidecars.FirstOrDefault(s => name.Contains(s, StringComparison.Ordinal)) is { } sidecar ? sidecar.TrimEnd('-') : FolderKind(path);
    }

    /// <summary>
    /// The kind a file's folder names (2026-12-13, review #4): a folder of the path that is a kind word alone, case ignored, a version's digits
    /// allowed (<c>MTP/</c>, <c>dflash/</c>, <c>EAGLE3/</c>, <c>DFlash2/</c>); a folder named after a quant never counts. Null for none.
    /// </summary>
    public static string? FolderKind(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string[] parts = path.Split('/');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string folder = parts[i];
            if (LabelPattern().IsMatch(folder))
            {
                continue;
            }

            string bare = folder.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            if (DraftKinds.FirstOrDefault(k => string.Equals(folder, k, StringComparison.OrdinalIgnoreCase)
                || string.Equals(bare, k, StringComparison.OrdinalIgnoreCase)) is { } kind)
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>
    /// The kind the app can launch <paramref name="path"/> as (2026-12-13, review #3/#17): <see cref="DraftKind"/>'s <c>mtp</c> or <c>dflash</c>;
    /// null for EAGLE3, DSpark or no drafter, which llama.cpp's MTP path can't run.
    /// </summary>
    public static EmbeddedLlm.DraftKind? LaunchKind(string path) => DraftKind(path) switch
    {
        "mtp" => EmbeddedLlm.DraftKind.Mtp,
        "dflash" => EmbeddedLlm.DraftKind.DFlash,
        _ => null,
    };

    /// <summary>
    /// <paramref name="kind"/> as a word of <paramref name="name"/>: case ignored, digits allowed after it (a version: <c>DFlash2</c>). Moved from
    /// <see cref="HfRepo"/> on 2026-12-13.
    /// </summary>
    public static bool KindWord(string name, string kind)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(kind);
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

    /// <summary>Importance-matrix data (<c>imatrix_unsloth.gguf</c>, <c>X.imatrix</c>), never a quant.</summary>
    public static bool IsImatrixData(string path) => FileName(path).Contains("imatrix", StringComparison.OrdinalIgnoreCase);

    /// <summary>The bits per weight for <paramref name="label"/>: the table, else the family's (<see cref="UnlistedFactor"/>), else null.</summary>
    public static double? Bits(string label)
    {
        string bare = Bare(label.ToUpperInvariant());
        if (BitsPerWeight.TryGetValue(bare, out double bits))
        {
            return bits;
        }

        if (KFamily().Match(bare) is { Success: true } k)
        {
            string n = k.Groups[1].Value;
            foreach (string family in new[] { "Q" + n + "_K_M", "Q" + n + "_K", "Q" + n + "_0" })
            {
                if (BitsPerWeight.TryGetValue(family, out double near))
                {
                    return near * UnlistedFactor;
                }
            }
        }

        return null;
    }

    /// <summary>The estimated bytes of <paramref name="label"/> for a model of <paramref name="parameters"/>: parameters × bits ÷ 8; null when the label is unknown.</summary>
    public static long? Estimate(long parameters, string label) =>
        Bits(label) is { } bits ? (long)Math.Round(parameters * bits / 8) : null;

    /// <summary>
    /// Sorts a repo's files out: weight quants (split parts joined under one, smallest first), projectors, drafters, and the rest (non-GGUF
    /// files, importance-matrix data, and GGUFs under a folder named after another quant). Since 2026-12-12 (the user's find: nerkyor's
    /// <c>…-MTP-DFlash2</c> keeps its GGUFs under <c>GGUF/</c>, some named <c>Q2LynnStyle</c>), a folder with no quant label in its name holds
    /// quants as the top level does, and a GGUF with no known label is a <see cref="HfQuant.Custom"/> quant labeled by <see cref="CustomLabel"/>.
    /// Narrowed 2026-12-13 (review #4/#20): a plain folder holds quants only when the top level has no weights of its own (nerkyor's all-under-
    /// <c>GGUF/</c> layout), so <c>dflash/Model-Q8_0.gguf</c> or <c>original/</c> beside the real quants is the rest; and a label-less GGUF is a
    /// custom quant only when a word of its stem starts like one (<c>Q2LynnStyle</c>), so <c>Model-DFlash.gguf</c> or a vocabulary is the rest.
    /// Since 2026-12-13 (review #11) a plain folder beside top-level weights is the rest only file by file, when the file repeats a label the top
    /// level has (<c>original/</c>'s second Q8_0) or has none, so <c>quants/Model-Q4_K_M.gguf</c> beside <c>Model-BF16.gguf</c> is a quant; and
    /// (review #2) a repo whose GGUFs give no quant at all (<c>model.gguf</c> alone) offers each plain one as a custom quant, never imatrix data, a
    /// vocabulary or a file in another quant's folder.
    /// </summary>
    public static HfQuantSet Group(IReadOnlyList<HfFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        bool topWeights = files.Any(f => Folder(f.Path) is null && IsWeights(f.Path));
        var topLabels = files.Where(f => Folder(f.Path) is null && IsWeights(f.Path)).Select(f => Label(f.Path)).OfType<string>().Select(Bare)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mmproj = new List<HfFile>();
        var drafters = new List<HfFile>();
        var other = new List<HfFile>();
        var plain = new List<HfFile>();   // label-less GGUFs set aside only for having no quant word: the quants when there are none (review #2)
        var quants = new Dictionary<string, (string Label, List<HfFile> Parts, string? Folder, bool Custom)>(StringComparer.OrdinalIgnoreCase);
        void Add(HfFile file, string? label, string? folder)
        {
            string key = SplitPattern().Replace(file.Path, "");
            if (!quants.TryGetValue(key, out var entry))
            {
                entry = (label ?? CustomLabel(file.Path), [], folder, label is null);
                quants[key] = entry;
            }

            entry.Parts.Add(file);
        }

        foreach (var file in files)
        {
            if (!file.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            {
                other.Add(file);
                continue;
            }

            if (IsMmproj(file.Path))
            {
                mmproj.Add(file);
                continue;
            }

            if (IsDrafter(file.Path))
            {
                drafters.Add(file);
                continue;
            }

            string? label = Label(file.Path);
            string? folder = Folder(file.Path);
            // A folder counts against the file only when its own name carries a quant label, another one (Q4_K_M/X-Q8_0.gguf); GGUF/ holds quants.
            bool quantFolder = folder is not null && LabelPattern().IsMatch(FileName(folder));
            bool imatrix = IsImatrixData(file.Path);
            bool otherQuantFolder = quantFolder && (label is null || (!string.Equals(Bare(FileName(folder!)), Bare(label), StringComparison.OrdinalIgnoreCase)
                && !folder!.Contains(Bare(label), StringComparison.OrdinalIgnoreCase)));
            bool besideTop = folder is not null && !quantFolder && topWeights && (label is null || topLabels.Contains(Bare(label)));
            bool noQuantWord = label is null && !QuantLikeWord().IsMatch(Stem(file.Path));
            if (imatrix || otherQuantFolder || besideTop || noQuantWord)
            {
                other.Add(file);
                if (!imatrix && !otherQuantFolder && !besideTop && !FileName(file.Path).Contains("vocab", StringComparison.OrdinalIgnoreCase))
                {
                    plain.Add(file);
                }

                continue;
            }

            Add(file, label, quantFolder ? folder : null);
        }

        if (quants.Count == 0)
        {
            foreach (var file in plain)
            {
                other.Remove(file);
                Add(file, null, null);   // model.gguf alone: a custom quant, so the repo offers an install (review #2)
            }
        }

        var list = quants.Select(pair =>
        {
            var parts = pair.Value.Parts.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
            long? bytes = parts.All(p => p.Bytes is not null) ? parts.Sum(p => p.Bytes!.Value) : null;
            string shown = parts.Count == 1
                ? FileName(parts[0].Path)
                : pair.Value.Folder is { } folder ? folder + "/ (" + Parts(parts.Count) + ")" : FileName(pair.Key) + " (" + Parts(parts.Count) + ")";
            return new HfQuant(pair.Value.Label, parts.Select(p => p.Path).ToList(), bytes, shown) { Custom = pair.Value.Custom };
        })
            .OrderBy(q => q.Bytes ?? (long)((Bits(q.Label) ?? 99) * 1e9))
            .ThenBy(q => q.Label, StringComparer.Ordinal)
            .ToList();

        // A label two or more quants share gets each a tier (2026-12-06, the user's ask), worked on each one's file name.
        var tiers = new Dictionary<HfQuant, string?>(ReferenceEqualityComparer.Instance);
        foreach (var shared in list.GroupBy(q => q.Label, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            var members = shared.ToList();
            var found = Tiers(members.Select(m => Stem(m.Paths[0])).ToList());
            for (int i = 0; i < members.Count; i++)
            {
                tiers[members[i]] = found[i];
            }
        }

        list = list.Select(q => tiers.TryGetValue(q, out string? tier) && tier is not null ? q with { Tier = tier } : q).ToList();
        return new HfQuantSet(list, mmproj, drafters, other);

        static string Parts(int n) => n.ToString(CultureInfo.InvariantCulture) + " parts";
    }

    /// <summary>
    /// A file's stem: the file name alone (its folder off, so a split quant's <c>Q4_K_M/</c> never reads as a tier), a shard's
    /// <c>-00001-of-00003</c> and <c>.gguf</c> cut.
    /// </summary>
    public static string Stem(string path)
    {
        string name = SplitPattern().Replace(FileName(path), "");
        return name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) ? name[..^5] : name;
    }

    /// <summary>
    /// The tiers of quants that share a label, from their <see cref="Stem"/>s (2026-12-06): (1) the text after the label's last match, its leading
    /// separator and a leading <c>MTP</c> token dropped (<c>VERY-LOW</c>), when no two share it, one member allowed none (it keeps no tier:
    /// <c>NVFP4</c> beside <c>NVFP4-ORIG</c>, 2026-12-07, review #24); else (2) the text before
    /// the label with the group's common whole-token prefix trimmed (<c>Instruct</c> beside none), when no two share it; else (3) none. Never a
    /// character-level trim: <c>LOW</c> beside <c>VERY-LOW</c> would cut to nothing and <c>VERY</c>.
    /// </summary>
    private static string?[] Tiers(IReadOnlyList<string> stems)
    {
        var cut = stems.Select(s => LabelPattern().Matches(s) is { Count: > 0 } m ? (Before: s[..m[^1].Index], After: s[(m[^1].Index + m[^1].Length)..]) : (Before: s, After: "")).ToList();
        var after = cut.Select(c => DropMtp(c.After.TrimStart('-', '_', '.'))).ToList();
        if (after.Count(a => a.Length == 0) <= 1 && after.Distinct(StringComparer.OrdinalIgnoreCase).Count() == after.Count)
        {
            return [.. after.Select(a => a.Length == 0 ? null : a)];
        }

        var tokens = cut.Select(c => TokenPattern().Matches(c.Before)).ToList();
        int common = 0;
        while (tokens.All(t => t.Count > common) && tokens.All(t => string.Equals(t[common].Value, tokens[0][common].Value, StringComparison.OrdinalIgnoreCase)))
        {
            common++;
        }

        var before = cut.Select((c, i) => tokens[i].Count > common ? c.Before[tokens[i][common].Index..].TrimEnd('-', '_', '.') : "").ToList();
        return before.Distinct(StringComparer.OrdinalIgnoreCase).Count() == before.Count
            ? [.. before.Select(b => b.Length == 0 ? null : b)]
            : new string?[stems.Count];

        static string DropMtp(string text) =>
            text.StartsWith("MTP", StringComparison.OrdinalIgnoreCase) && (text.Length == 3 || text[3] is '-' or '_' or '.') ? text[3..].TrimStart('-', '_', '.') : text;
    }

    /// <summary>
    /// The labels a repo's files carry, as the completion counts them (bare, <c>UD-</c> kept apart); never a <see cref="HfQuant.Custom"/> one
    /// (2026-12-12), which the search can't type.
    /// </summary>
    public static IEnumerable<string> Labels(HfRepo repo) => repo.Quants.Quants.Where(q => !q.Custom).Select(q => q.Label).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// A custom quant's label (2026-12-12, the user's find): the file's <see cref="Stem"/> from its first word that starts like a quant
    /// (<c>Q</c> or <c>IQ</c> and a digit, <c>BF16</c>, <c>F16</c>) to the end, <c>X-EfficientThink-Q2LynnStyle-MTP.gguf</c> giving
    /// <c>Q2LynnStyle-MTP</c>; the whole stem when no word does. Pure.
    /// </summary>
    public static string CustomLabel(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string stem = Stem(path);
        return QuantLikeWord().Match(stem) is { Success: true } m ? stem[m.Index..] : stem;
    }

    // FP8/FP16/FP32 and INT4/INT8 since 2026-12-13 (review #2: Model-fp16.gguf was the rest).
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:I?Q\d|BF16|F16|FP(?:8|16|32)|INT[48])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantLikeWord();

    /// <summary>
    /// The range a footer shows: <c>Q2_K–Q8_0 · BF16</c> (the low and high weight quants, then the full-precision ones). The low labels are taken
    /// distinct (2026-12-06), so a repo of one shared label reads <c>NVFP4</c>, not <c>NVFP4–NVFP4</c>. The endpoints go by <see cref="Bits"/>
    /// (2026-12-08, review fix #52: the list's order mixed exact bytes with a bits estimate, and a label with no bits sorted last as if 99 bits,
    /// so it read as the high end); a label with no bits is never an endpoint, unless no label has bits.
    /// </summary>
    public static string Range(HfQuantSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var labels = set.Quants.Where(q => !IsFull(q.Label)).Select(q => q.Label).Distinct(StringComparer.Ordinal).ToList();
        var known = labels.Where(l => Bits(l) is not null).OrderBy(l => Bits(l)!.Value).ToList();
        var low = known.Count > 0 ? known : labels;
        var full = set.Quants.Where(q => IsFull(q.Label)).Select(q => q.Label).Distinct(StringComparer.Ordinal).ToList();
        var parts = new List<string>();
        if (low.Count == 1)
        {
            parts.Add(low[0]);
        }
        else if (low.Count > 1)
        {
            parts.Add(low[0] + "–" + low[^1]);
        }

        parts.AddRange(full);
        return string.Join(" · ", parts);
    }

    /// <summary>Full precision: BF16, F16, F32. They never take the imatrix note.</summary>
    public static bool IsFull(string label) => Bare(label) is "BF16" or "F16" or "F32";

    /// <summary>The imatrix note goes on every weight quant below Q8_0.</summary>
    public static bool TakesImatrix(string label) => !IsFull(label) && Bare(label) != "Q8_0" && !Bare(label).StartsWith("Q8_", StringComparison.Ordinal);

    /// <summary>The quant families' legend keys a page shows (<see cref="HfText.QuantFamilies"/>), in the legend's order.</summary>
    public static IEnumerable<string> Families(HfQuantSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var labels = set.Quants.Where(q => !q.Custom).Select(q => Bare(q.Label)).ToList();   // a custom label names no family (2026-12-12)
        if (labels.Any(l => l.StartsWith('Q') && l.Contains("_K", StringComparison.Ordinal)))
        {
            yield return "K";
        }

        if (labels.Any(l => l.StartsWith("IQ", StringComparison.Ordinal)))
        {
            yield return "I";
        }

        // The 2-bit packs a family of their own (2026-12-07): "_0/_1: older and simpler" is wrong for them.
        if (labels.Any(TwoBitPack))
        {
            yield return "2";
        }

        if (labels.Any(l => !TwoBitPack(l) && l.StartsWith('Q') && (l.EndsWith("_0", StringComparison.Ordinal) || l.EndsWith("_1", StringComparison.Ordinal))))
        {
            yield return "0";
        }

        if (labels.Any(IsFull))
        {
            yield return "F";
        }

        if (labels.Any(l => l.Contains("FP4", StringComparison.Ordinal)))
        {
            yield return "FP4";
        }
    }

    private static bool TwoBitPack(string bare) => bare is "Q2_0" or "PQ2_0" or "Q2_G64";

    /// <summary>A weights GGUF by its name (2026-12-13): not a projector, drafter or imatrix, with a quant label or a word that starts like one.</summary>
    private static bool IsWeights(string path) =>
        path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && !IsMmproj(path) && !IsDrafter(path) && !IsImatrixData(path)
        && (Label(path) is not null || QuantLikeWord().IsMatch(Stem(path)));

    internal static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string? Folder(string path) => path.LastIndexOf('/') is var slash and > 0 ? path[..slash] : null;
}
