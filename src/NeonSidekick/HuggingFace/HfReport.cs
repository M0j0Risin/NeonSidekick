using System.Globalization;
using System.Text;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// The row pieces the pane and the tools share, and the tools' plain-text answers (2026-12-05). Every field a repo's owner writes (file and
/// folder names, <c>license_name</c>, the base model's name, tags) is fenced as untrusted text in a tool's answer; ids that passed
/// <see cref="HfHub.IsRepoId"/> and the app's own words (quant labels it parsed, marks, sizes) stay bare. Pure.
/// </summary>
public static class HfReport
{
    /// <summary>The most rows <c>hf_search</c> lists.</summary>
    public const int MaxToolRows = 20;

    /// <summary>
    /// The sizes' three parts (2026-12-06, the user's ask: the pane draws each right-aligned in its own column): the parameters (<c>35B</c>), the
    /// active ones (<c>A3B</c>, empty for a dense model) and the context (<c>256k</c>), each empty when unknown. <see cref="Sizes"/> joins them for
    /// the text lines (<c>hf_search</c>, <c>/hf</c> without the pane). Pure.
    /// </summary>
    public static (string Params, string Active, string Context) SizeParts(HfRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return (repo.Params is { } p ? HfRepo.ParamsLabel(p) : "",
            repo.ActiveParams is { } a ? "A" + HfRepo.ParamsLabel(a) : "",
            repo.Context is { } c ? HfRepo.ContextLabel(c) : "");
    }

    /// <summary>A row's size line: <c>35B · A3B · 1M</c>, <c>9B · 256k</c>, <c>27B</c>; empty when nothing is known. The text lines' form.</summary>
    public static string Sizes(HfRepo repo)
    {
        var (p, a, c) = SizeParts(repo);
        return string.Join(" · ", new[] { p, a, c }.Where(s => s.Length > 0));
    }

    /// <summary>A list size: whole GB from 10 up (<c>~21 GB</c>), one decimal under (<c>~9.6 GB</c>).</summary>
    public static string Rounded(long bytes)
    {
        double gb = bytes / 1e9;
        return (gb >= 10 ? Math.Round(gb).ToString("0", CultureInfo.InvariantCulture) : gb.ToString("0.0", CultureInfo.InvariantCulture)) + " GB";
    }

    /// <summary>The capability slots for a repo (<see cref="EmbeddedLlmText.CapabilitySlots"/>): ⚡ 👁️ 🛠️ ⛓️‍💥, tools <c>?</c> when unknown.</summary>
    public static string Capabilities(HfRepo repo) =>
        EmbeddedLlmText.CapabilitySlots(repo.Drafter, repo.Vision, repo.Tools, repo.Uncensored);

    /// <summary>The gate mark: <c>🔒</c> or blanks of its width (⚖️'s slot went 2026-12-06, the user's ask).</summary>
    public static string Marks(HfRepo repo) => Slot(repo.Gated, HfText.GatedGlyph);

    /// <summary>The already-here marks: 📦, ✓ (● went on 2026-12-06, the user's ask: the running model needs no column).</summary>
    public static string Here(HfRepo repo, HfLocal local) =>
        Slot(local.InCatalog(repo), HfText.CatalogGlyph) + Slot(local.IsInstalled(repo), HfText.InstalledGlyph);

    private static string Slot(bool on, string glyph) => " " + (on ? glyph + new string(' ', Math.Max(0, 2 - UI.TextCells.Width(glyph))) : "  ");

    /// <summary>The capabilities as words for a tool's line: <c>drafter, vision, tools</c> (<c>tools?</c> when unknown).</summary>
    public static string CapabilityWords(HfRepo repo)
    {
        var words = new List<string>();
        if (repo.Drafter)
        {
            // The kinds beside it (2026-12-12, the user's ask): drafter (mtp, dflash).
            words.Add(repo.DraftKinds.Count > 0 ? "drafter (" + string.Join(", ", repo.DraftKinds) + ")" : "drafter");
        }

        if (repo.Vision)
        {
            words.Add("vision");
        }

        if (repo.Tools is null)
        {
            words.Add("tools?");
        }
        else if (repo.Tools.Value)
        {
            words.Add("tools");
        }

        if (repo.Uncensored)
        {
            words.Add("uncensored");
        }

        return string.Join(", ", words);
    }

    /// <summary>The footer under a row: the full id, updated date, pipeline tag, license, the quant range, and the catalog note.</summary>
    public static string Footer(HfRepo repo, HfLocal local)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(local);
        var first = new List<string> { repo.Id };
        if (repo.Updated is { } updated)
        {
            first.Add(HfText.UpdatedPart(updated));
        }

        if (repo.Trending is { } trending)
        {
            first.Add(HfText.TrendingWords(trending));   // 2026-12-11, the user's pick: the band, never a column
        }

        if (repo.Pipeline is { } pipeline)
        {
            first.Add(UntrustedText.OneLine(pipeline));
        }

        first.Add(HfText.LicenseWords(repo, UntrustedText.OneLine));
        var second = new List<string>();
        if (repo.NamedParams is { } named && repo.Params is { } read)
        {
            second.Add(HfText.ParamsPart(read, fromName: false, named));   // 2026-12-12, the user's ask: the column keeps the file's count
        }

        if (HfQuants.Range(repo.Quants) is { Length: > 0 } range)
        {
            second.Add(HfText.QuantsPart(range));
        }

        if (repo.DraftKinds.Count > 0)
        {
            second.Add(HfText.DraftKindsPart(repo.DraftKinds));   // 2026-12-12, the user's ask: which drafters, not only ⚡
        }

        if (local.InCatalog(repo))
        {
            var held = local.CatalogFor(repo);
            second.Add(HfText.FooterHere(local.IsInstalled(repo), held.Any(m => !m.Yours), held.Any(m => m.Yours)));
        }

        if (repo.Gated)
        {
            second.Add(HfText.GatedPart(contextGated: false));
        }

        return string.Join(" · ", first) + (second.Count > 0 ? "\n" + string.Join(" · ", second) : "");
    }

    /// <summary>
    /// <c>hf_search</c>'s answer: a lead line, then up to <see cref="MaxToolRows"/> repos (id · sizes · quant range · capabilities · license ·
    /// downloads). No best fit or fit legend since 2026-12-07 (the user's call, as the pane's list: the list's fit was an estimate); <c>hf_repo</c>
    /// gives a repo's quants, real sizes and fit. Past <see cref="MaxToolRows"/> matches the lead says "first 20 of N matching (M loaded)"
    /// (2026-12-08, review fix #87: it said "N of M repos" over 20 lines), N counting the catalog fill's merged list; every word is
    /// <see cref="HfText"/>'s (review fixes #37, #78 and #136).
    /// </summary>
    public static string SearchAnswer(string query, IReadOnlyList<HfRepo> shown, int loaded, string sort, HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(fit);
        var text = new StringBuilder();
        text.Append(HfText.SearchLead(Math.Min(shown.Count, MaxToolRows), shown.Count, loaded, UntrustedText.Fenced(UntrustedText.OneLine(query)), sort)).Append('\n');
        if (shown.Count == 0)
        {
            text.Append(HfText.NoneListed).Append('\n');
        }

        foreach (var repo in shown.Take(MaxToolRows))
        {
            var parts = new List<string> { repo.Id };
            if (Sizes(repo) is { Length: > 0 } sizes)
            {
                parts.Add(sizes);
            }

            if (HfQuants.Range(repo.Quants) is { Length: > 0 } range)
            {
                parts.Add(HfText.QuantsPart(range));
            }

            if (CapabilityWords(repo) is { Length: > 0 } words)
            {
                parts.Add(words);
            }

            parts.Add(repo.OpenLicense ? HfText.OpenLicenseWords : repo.License is null ? HfText.NoLicense : HfText.LicenseTerms);
            if (repo.Gated)
            {
                parts.Add(HfText.GatedPart(contextGated: false));
            }

            if (fit.Local.InCatalog(repo))
            {
                var held = fit.Local.CatalogFor(repo);
                parts.Add(fit.Local.IsInstalled(repo) ? HfText.InstalledHere : HfText.CatalogWords(held.Any(m => !m.Yours), held.Any(m => m.Yours)));
            }

            parts.Add(HfText.DownloadsPart(repo.Downloads));
            text.Append("- ").Append(string.Join(" · ", parts)).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The fit legend, or why there are no marks.</summary>
    public static string Legend(HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (!fit.Service)
        {
            return HfText.NoFitMarks;
        }

        return fit.WhyNone is { } why ? EmbeddedLlmText.FitNoneCaption(why) : HfText.FitLegend(fit.MarksLegend, fit.GpuBytes ?? 0, estimateNote: true);
    }

    /// <summary>
    /// The Files tab's legend row (2026-12-06): <see cref="Legend"/>'s three cases, the marks with the GPU but without the estimate's sentence,
    /// which is a row of its own under the table (<see cref="HfText.EstimateNote"/>) when some size is an estimate.
    /// </summary>
    /// <remarks><paramref name="shown"/> (2026-12-09, Item #7, the user's pick): only those marks, the rows' own, in the fixed order, then the GPU part,
    /// <c> · </c> only between parts there are (no mark on any row: the GPU part alone). Null: every mark the settings allow, as before.</remarks>
    public static string LegendRow(HfFit fit, IReadOnlySet<FitMark>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (!fit.Service || fit.WhyNone is not null)
        {
            return Legend(fit);
        }

        if (shown is not null)
        {
            return EmbeddedLlmText.JoinParts(EmbeddedLlmText.FitMarksLegendOf(shown), fit.GpuBytes is { } gpu ? HfText.GpuPart(gpu) : null) ?? "";
        }

        return HfText.FitLegend(fit.MarksLegend, fit.GpuBytes ?? 0, estimateNote: false);   // no 🐢 under VRAM only (2026-12-07)
    }

    /// <summary>
    /// <c>hf_repo</c>'s answer: the header (architecture, parameters, context, license, base model, gated), the running line, then every quant
    /// with its size, mark, context (with <paramref name="shape"/>), notes and file, then the side files and the rest. <paramref name="contextFailure"/>
    /// is why the header read failed (2026-12-07, review #33): gated says so beside the gated mark; a refused key is its own line after the head,
    /// so the model can say why the context is missing.
    /// </summary>
    public static string RepoAnswer(HfRepo repo, HfFit fit, HfKvShape? shape, long? headerContext, HfFailure? contextFailure, bool keySet = false)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(fit);
        var text = new StringBuilder();
        text.Append(repo.Id).Append('\n');
        var head = new List<string>();
        if (repo.Architecture is { } arch)
        {
            head.Add(UntrustedText.Fenced(UntrustedText.OneLine(arch)));
        }

        if (repo.Params is { } p)
        {
            head.Add(HfText.ParamsPart(p, repo.ParamsFromName, repo.NamedParams));
        }

        if (repo.ActiveParams is { } a)
        {
            head.Add(HfText.ActivePart(a));
        }

        if ((headerContext ?? repo.Context) is { } c)
        {
            head.Add(HfText.ContextPart(c));
        }

        head.Add(HfText.LicenseWords(repo, name => UntrustedText.Fenced(UntrustedText.OneLine(name))));
        if (repo.BaseModel is { } baseModel)
        {
            head.Add(HfText.BasePart(baseModel));
        }

        head.Add(HfText.DownloadsPart(repo.Downloads));
        head.Add(HfText.LikesPart(repo.Likes));
        if (repo.Gated)
        {
            head.Add(HfText.GatedPart(contextFailure == HfFailure.Gated, keySet));
        }

        var catalog = fit.Local.CatalogFor(repo);
        if (catalog.Count > 0)
        {
            head.Add(HfText.InCatalog(catalog.Count, fit.Local.IsInstalled(repo)));
        }

        text.Append(string.Join(" · ", head)).Append('\n');
        if (contextFailure == HfFailure.KeyRefused)
        {
            text.Append(HfText.KeyRefused).Append('\n');
        }

        if (fit.Local.RunningLine(m => UntrustedText.Fenced(UntrustedText.OneLine(m))) is { } running)
        {
            text.Append(running).Append('\n');
        }

        text.Append(Legend(fit));
        if (shape is not null && fit.HasMarks)
        {
            text.Append(" · ").Append(fit.ContextHeader());
        }

        text.Append('\n');
        var families = HfQuants.Families(repo.Quants).Select(f => HfText.QuantFamilies[f]).ToList();
        if (families.Count > 0)
        {
            text.Append(string.Join(" · ", families)).Append('\n');
        }

        foreach (var q in fit.Quants(repo))
        {
            text.Append("- ").Append(QuantLine(repo, q, fit, shape, headerContext ?? repo.Context, name => UntrustedText.Fenced(UntrustedText.OneLine(name)))).Append('\n');
        }

        foreach (var m in repo.Quants.Mmproj)
        {
            text.Append("- mmproj ").Append(m.Bytes is { } b ? HfText.Gb(b) + " " : "").Append(UntrustedText.Fenced(UntrustedText.OneLine(m.Path))).Append('\n');
        }

        foreach (var d in repo.Quants.Drafters)
        {
            text.Append("- drafter ").Append(d.Bytes is { } b ? HfText.Gb(b) + " " : "").Append(UntrustedText.Fenced(UntrustedText.OneLine(d.Path))).Append('\n');
        }

        if (repo.Quants.Other.Count > 0)
        {
            text.Append("- other: ").Append(HfText.OtherFiles(repo.Quants.Other.Count, repo.Quants.Other.Sum(f => f.Bytes ?? 0))).Append('\n');
        }

        return text.ToString().TrimEnd('\n');
    }

    /// <summary>One quant's line: <c>✅ Q4_K_M 21.2 GB ~240k ctx 8-bit · −0.5 GB · imatrix · dynamic · X-Q4_K_M.gguf</c>.</summary>
    public static string QuantLine(HfRepo repo, HfQuantFit q, HfFit fit, HfKvShape? shape, long? modelContext, Func<string, string> owned)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(owned);
        var (rowMark, pick) = fit.RowFor(repo, q, shape, modelContext);   // one reckoning for both (2026-12-07, review #23)
        var parts = new List<string>
        {
            (rowMark is { } mark ? EmbeddedLlmText.FitGlyph(mark) + " " : "") + q.Quant.Title + " " + (q.Exact ? HfText.Gb(q.Bytes) : "~" + HfText.Gb(q.Bytes)),
        };
        if (q.ForkOnly)
        {
            parts.Add(HfText.ForkOnlyNote);   // in place of a mark and a context (2026-12-07)
        }
        else if (pick is not null)
        {
            parts.Add(ContextWords(pick, fit));
        }

        if (fit.Local.Running is { } running && fit.Local.EntryFor(repo, q.Quant) is { } entry && entry.Id == running.Id)
        {
            parts.Add(HfText.RunningCell);
        }
        else if (fit.Local.Running is { } other)
        {
            long diff = q.Bytes - other.Model.Bytes;
            parts.Add(HfText.VsRunning(diff) + HfText.VsRunningWord);
        }

        if (fit.Local.EntryFor(repo, q.Quant) is { } here)
        {
            parts.Add(HfText.HereNote(fit.Local.Installed(here)));
        }

        if (repo.Imatrix && HfQuants.TakesImatrix(q.Quant.Label))
        {
            parts.Add(HfText.ImatrixNote);
        }

        if (q.Quant.Label.StartsWith("UD-", StringComparison.Ordinal))
        {
            parts.Add(HfText.DynamicNote);
        }

        parts.Add(owned(q.Quant.Shown));
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// A pick's words: <c>~110k ctx</c>, with the precision under <c>fit</c> (<c>~110k ctx 8-bit</c>), <c>—</c> when none fits. With
    /// <paramref name="ctxWord"/> false, no <see cref="HfText.CtxSuffix"/> (<c>~110k 8-bit</c>): a cell under a Context heading, the Files tab's
    /// and <c>/server</c>'s (2026-12-08, P8 Item #8, the user's ask: the heading already says Context); <c>hf_repo</c>'s line keeps it.
    /// </summary>
    public static string ContextWords(HfContextPick pick, HfFit fit, bool ctxWord = true)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return ContextWords(pick, fit.Effective, ctxWord);
    }

    /// <summary>The context words of a model that won't fit: a dash. Pinned.</summary>
    public const string NoContext = "—";

    /// <summary><see cref="ContextWords(HfContextPick, HfFit, bool)"/> under <paramref name="effective"/> alone (2026-12-06, <c>/server</c>'s rows, which have no <see cref="HfFit"/>).</summary>
    public static string ContextWords(HfContextPick pick, Settings.AppSettingsData effective, bool ctxWord = true)
    {
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(effective);
        if (pick.Context is not { } context)
        {
            return NoContext;
        }

        bool fitWalk = EmbeddedKvCache.Fixed(effective.EmbeddedKvCache) is null;
        return "~" + HfRepo.ContextLabel(context) + (ctxWord ? HfText.CtxSuffix : "") + (fitWalk ? " " + EmbeddedKvCache.Word(pick.Precision) : "");
    }

    /// <summary>
    /// A context cell (2026-12-11, plan Item #7): a measured context as llama.cpp gave it, no <c>~</c> (<c>381k</c>, with its precision under KV <c>fit</c>:
    /// <c>381k 16-bit</c>), else the estimate's words (<see cref="ContextWords(HfContextPick, Settings.AppSettingsData, bool)"/>: <c>~354k 16-bit</c>), else null. Pure.
    /// </summary>
    public static string? ContextCell(long? measured, string? measuredKv, HfContextPick? estimate, Settings.AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (measured is > 0 and var tokens)
        {
            bool fitWalk = EmbeddedKvCache.Fixed(effective.EmbeddedKvCache) is null;
            return HfRepo.ContextLabel(tokens) + (fitWalk && measuredKv is { Length: > 0 } kv ? " " + kv : "");
        }

        return estimate is null ? null : ContextWords(estimate, effective, ctxWord: false);
    }

    /// <summary>
    /// The Files tab's copy (Enter, <c>⧉  copy</c>): <c>owner/repo:TAG</c>, <see cref="QuantTag"/>'s tag for <paramref name="quant"/>; null when no
    /// tag names its file alone (2026-12-07, review #22).
    /// </summary>
    public static string? QuantReference(string id, HfQuant quant, IReadOnlyList<string> repoPaths) => QuantTag(quant, repoPaths) is { } tag ? id + ":" + tag : null;

    /// <summary>
    /// The tag llama.cpp's <c>-hf owner/repo:TAG</c> resolves to exactly <paramref name="quant"/>'s file (2026-12-06, the user's pick: nine
    /// <c>NVFP4</c> files, and <c>:NVFP4</c> took whichever the listing gave first). llama.cpp's <c>find_best_model</c> (common/download.cpp)
    /// lists the repo's files and takes the first model file the tag matches (<see cref="TagMatches"/>), with no fallback; so the tag is the
    /// first of these that matches this quant's file alone among <see cref="TagCandidates"/>: the label (<c>Q4_K_M</c>, as always, Ollama's
    /// form too); the label to the end of the stem (<c>NVFP4-MTP-HIGH</c>); the whole stem. None that names it alone (<c>Model-NVFP4</c> beside
    /// <c>Model-NVFP4-ORIG</c>), or a file <c>-hf</c> never weighs (<c>X-mtp-Q4_K_M.gguf</c>): null (2026-12-07, reviews #22 and #57: the stem
    /// went, since llama.cpp would load another file).
    /// </summary>
    public static string? QuantTag(HfQuant quant, IReadOnlyList<string> repoPaths)
    {
        ArgumentNullException.ThrowIfNull(quant);
        ArgumentNullException.ThrowIfNull(repoPaths);
        string first = quant.Paths[0];
        string stem = HfQuants.Stem(first);
        int at = stem.LastIndexOf(quant.Label, StringComparison.OrdinalIgnoreCase);
        var candidates = TagCandidates(repoPaths).ToList();
        foreach (string tag in new[] { quant.Label, at >= 0 ? stem[at..] : stem, stem }.Distinct(StringComparer.Ordinal))
        {
            var matched = candidates.Where(p => TagMatches(tag, p)).ToList();
            if (matched.Count == 1 && string.Equals(matched[0], first, StringComparison.Ordinal))
            {
                return tag;
            }
        }

        return null;
    }

    /// <summary>
    /// The files llama.cpp's <c>-hf</c> weighs a tag against: <c>.gguf</c>, no <c>imatrix</c>, none of its sidecar names (<c>mmproj</c> and
    /// <see cref="HfQuants.Sidecars"/>, one list with the drafter rule since 2026-12-07; case-sensitive as its own check), and of a split file its
    /// first part alone.
    /// </summary>
    public static IEnumerable<string> TagCandidates(IEnumerable<string> paths) =>
        paths.Where(p => p.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)
            && !p.Contains("imatrix", StringComparison.OrdinalIgnoreCase)
            && !p.Contains("mmproj", StringComparison.Ordinal)
            && !HfQuants.Sidecars.Any(s => p.Contains(s, StringComparison.Ordinal))
            && (!System.Text.RegularExpressions.Regex.IsMatch(p, @"-\d{5}-of-\d{5}\.gguf$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                || System.Text.RegularExpressions.Regex.IsMatch(p, @"-0*1-of-\d{5}\.gguf$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)));

    /// <summary>Whether llama.cpp's <c>-hf</c> reads <paramref name="tag"/> as naming <paramref name="path"/>: <c>(^|[-./])TAG[.-]</c>, case-insensitive.</summary>
    public static bool TagMatches(string tag, string path) =>
        System.Text.RegularExpressions.Regex.IsMatch(path, "(^|[-./])" + System.Text.RegularExpressions.Regex.Escape(tag) + "[.-]",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}
