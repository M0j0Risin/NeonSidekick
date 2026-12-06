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

    /// <summary>A row's size column: <c>35B · A3B · 1M</c>, <c>9B · 256k</c>, <c>27B</c>; empty when nothing is known.</summary>
    public static string Sizes(HfRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var parts = new List<string>();
        if (repo.Params is { } p)
        {
            parts.Add(HfRepo.ParamsLabel(p));
        }

        if (repo.ActiveParams is { } a)
        {
            parts.Add("A" + HfRepo.ParamsLabel(a));
        }

        if (repo.Context is { } c)
        {
            parts.Add(HfRepo.ContextLabel(c));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>A row's best-fit column: <c>✅ Q4_K_M ~21 GB</c> (the mark left out without marks; <c>~</c> for an estimate).</summary>
    public static string BestFit(HfQuantFit? best)
    {
        if (best is null)
        {
            return "";
        }

        string size = (best.Exact ? "" : "~") + Rounded(best.Bytes);
        return (best.Mark is { } mark ? EmbeddedLlmText.FitGlyph(mark) + " " : "") + best.Quant.Label + " " + size;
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

    /// <summary>The license and gate marks: <c>⚖️</c>, <c>🔒</c>, both, or blanks of the same width.</summary>
    public static string Marks(HfRepo repo) =>
        Slot(!repo.OpenLicense, HfText.LicenseGlyph) + Slot(repo.Gated, HfText.GatedGlyph);

    /// <summary>The already-here marks: 📦, ✔, ●.</summary>
    public static string Here(HfRepo repo, HfLocal local) =>
        Slot(local.InCatalog(repo), HfText.CatalogGlyph) + Slot(local.IsInstalled(repo), HfText.InstalledGlyph) + Slot(local.IsRunning(repo), HfText.RunningGlyph);

    private static string Slot(bool on, string glyph) => " " + (on ? glyph + new string(' ', Math.Max(0, 2 - UI.TextCells.Width(glyph))) : "  ");

    /// <summary>The capabilities as words for a tool's line: <c>drafter, vision, tools</c> (<c>tools?</c> when unknown).</summary>
    public static string CapabilityWords(HfRepo repo)
    {
        var words = new List<string>();
        if (repo.Drafter)
        {
            words.Add("drafter");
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
            first.Add("updated " + updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (repo.Pipeline is { } pipeline)
        {
            first.Add(UntrustedText.OneLine(pipeline));
        }

        first.Add(HfText.LicenseWords(repo, UntrustedText.OneLine));
        var second = new List<string>();
        if (HfQuants.Range(repo.Quants) is { Length: > 0 } range)
        {
            second.Add("quants " + range);
        }

        if (local.InCatalog(repo))
        {
            second.Add(local.IsInstalled(repo) ? "in the embedded catalog · installed" : "in the embedded catalog");
        }

        if (repo.Gated)
        {
            second.Add(HfText.GatedGlyph + " gated");
        }

        return string.Join(" · ", first) + (second.Count > 0 ? "\n" + string.Join(" · ", second) : "");
    }

    /// <summary>
    /// <c>hf_search</c>'s answer: a lead line, up to <see cref="MaxToolRows"/> repos (id · sizes · best fit · capabilities · license · downloads),
    /// then the fit legend (or why there are no marks).
    /// </summary>
    public static string SearchAnswer(string query, IReadOnlyList<HfRepo> shown, int loaded, string sort, HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(fit);
        var text = new StringBuilder();
        text.Append("Hugging Face, ").Append(shown.Count.ToString(CultureInfo.InvariantCulture)).Append(" of ").Append(loaded.ToString(CultureInfo.InvariantCulture))
            .Append(" repos for ").Append(UntrustedText.Fenced(UntrustedText.OneLine(query))).Append(", sorted by ").Append(sort).Append(':').Append('\n');
        if (shown.Count == 0)
        {
            text.Append("(none)\n");
        }

        foreach (var repo in shown.Take(MaxToolRows))
        {
            var parts = new List<string> { repo.Id };
            if (Sizes(repo) is { Length: > 0 } sizes)
            {
                parts.Add(sizes);
            }

            if (BestFit(fit.Best(repo)) is { Length: > 0 } best)
            {
                parts.Add(best);
            }

            if (CapabilityWords(repo) is { Length: > 0 } words)
            {
                parts.Add(words);
            }

            parts.Add(repo.OpenLicense ? "open license" : HfText.LicenseGlyph + " " + (repo.License is null ? "no license given" : "license terms"));
            if (repo.Gated)
            {
                parts.Add(HfText.GatedGlyph + " gated");
            }

            if (fit.Local.InCatalog(repo))
            {
                parts.Add(fit.Local.IsInstalled(repo) ? "installed here" : "in the embedded catalog");
            }

            parts.Add("⬇ " + HfRepo.CountLabel(repo.Downloads));
            text.Append("- ").Append(string.Join(" · ", parts)).Append('\n');
        }

        text.Append(Legend(fit));
        return text.ToString();
    }

    /// <summary>The fit legend, or why there are no marks.</summary>
    public static string Legend(HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (!fit.Service)
        {
            return "No fit marks: there is no embedded model support here.";
        }

        return fit.WhyNone is { } why ? EmbeddedLlmText.FitNoneCaption(why) : EmbeddedLlmText.FitMarksLegend + " · GPU " + HfText.Gib(fit.GpuBytes ?? 0) + "; " + HfText.EstimateNote;
    }

    /// <summary>
    /// The Files tab's legend row (2026-12-06): <see cref="Legend"/>'s three cases, the marks with the GPU but without the estimate's sentence,
    /// which is a row of its own under the table (<see cref="HfText.EstimateNote"/>) when some size is an estimate.
    /// </summary>
    public static string LegendRow(HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (!fit.Service || fit.WhyNone is not null)
        {
            return Legend(fit);
        }

        return EmbeddedLlmText.FitMarksLegend + " · GPU " + HfText.Gib(fit.GpuBytes ?? 0);
    }

    /// <summary>
    /// <c>hf_repo</c>'s answer: the header (architecture, parameters, context, license, base model, gated), the running line, then every quant
    /// with its size, mark, context (with <paramref name="shape"/>), notes and file, then the side files and the rest.
    /// </summary>
    public static string RepoAnswer(HfRepo repo, HfFit fit, HfKvShape? shape, long? headerContext, bool contextGated)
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
            head.Add(HfRepo.ParamsLabel(p) + " parameters" + (repo.ParamsFromName ? " (from the name)" : ""));
        }

        if (repo.ActiveParams is { } a)
        {
            head.Add(HfRepo.ParamsLabel(a) + " active");
        }

        if ((headerContext ?? repo.Context) is { } c)
        {
            head.Add("context " + c.ToString("N0", CultureInfo.InvariantCulture));
        }

        head.Add(HfText.LicenseWords(repo, name => UntrustedText.Fenced(UntrustedText.OneLine(name))));
        if (repo.BaseModel is { } baseModel)
        {
            head.Add("base " + baseModel);
        }

        head.Add("⬇ " + HfRepo.CountLabel(repo.Downloads) + " · ♥ " + HfRepo.CountLabel(repo.Likes));
        if (repo.Gated)
        {
            head.Add(HfText.GatedGlyph + " gated" + (contextGated ? " (" + HfText.GatedContext + ")" : ""));
        }

        var catalog = fit.Local.CatalogFor(repo);
        if (catalog.Count > 0)
        {
            head.Add(HfText.InCatalog(catalog.Count, fit.Local.IsInstalled(repo)));
        }

        text.Append(string.Join(" · ", head)).Append('\n');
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
        var parts = new List<string>
        {
            (q.Mark is { } mark ? EmbeddedLlmText.FitGlyph(mark) + " " : "") + q.Quant.Label + " " + (q.Exact ? HfText.Gb(q.Bytes) : "~" + HfText.Gb(q.Bytes)),
        };
        if (shape is not null && fit.Context(repo, q.Bytes, shape, modelContext) is { } pick)
        {
            parts.Add(ContextWords(pick, fit));
        }

        if (fit.Local.Running is { } running && fit.Local.EntryFor(repo, q.Quant) is { } entry && entry.Id == running.Id)
        {
            parts.Add(HfText.RunningRow);
        }
        else if (fit.Local.Running is { } other)
        {
            long diff = q.Bytes - other.Model.Bytes;
            parts.Add((diff >= 0 ? "+" : "−") + HfText.Gb(Math.Abs(diff)) + " vs running");
        }

        if (fit.Local.EntryFor(repo, q.Quant) is { } here)
        {
            parts.Add(HfText.CatalogGlyph + (fit.Local.Installed(here) ? " " + HfText.InstalledGlyph + " installed" : " in the catalog"));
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

    /// <summary>A pick's words: <c>~110k ctx</c>, with the precision under <c>fit</c> (<c>~110k ctx 8-bit</c>), <c>—</c> when none fits.</summary>
    public static string ContextWords(HfContextPick pick, HfFit fit)
    {
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(fit);
        if (pick.Context is not { } context)
        {
            return "—";
        }

        bool fitWalk = EmbeddedKvCache.Fixed(fit.Effective.EmbeddedKvCache) is null;
        return "~" + HfRepo.ContextLabel(context) + " ctx" + (fitWalk ? " " + EmbeddedKvCache.Word(pick.Precision) : "");
    }

    /// <summary>The <c>q</c> copy's reference: <c>owner/repo:QUANT</c>, the plain name llama.cpp's <c>-hf</c> takes.</summary>
    public static string QuantReference(string id, string label) => id + ":" + label;
}
