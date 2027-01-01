using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The install from <c>/hf</c> (2026-12-09, Item #18, the user's asks: "surely we can do better" than a yes/no; the approved mockups): <c>⬇ install</c>
/// (Alt+I) on a quant in no catalog opens a page over the pane that shows what the install will make, each part changeable in place: the name
/// (typed), the weights, the vision projector, the drafter and the sampling (pickers), the fit and the download worked out again after each
/// change. Install writes the entry into your catalog (<see cref="EmbeddedCatalogFile.SaveYours"/>), reads the catalog again and starts the download
/// through the screen's Install only; Esc writes nothing. A quant already in a catalog installs at once (Item #19's Install only).
/// </summary>
internal sealed partial class HfMenu
{
    private enum InstallRow
    {
        Name,
        Weights,
        Vision,
        Drafter,
        Sampling,
        Install,
        Cancel,
    }

    // A quant's ⬇ install (Item #18): the pane closes, the loop opens the review page (or Install only) over the menu pane.
    private int? _installPick;

    /// <summary>
    /// What an install came to (2026-12-31): the line for the page the user comes back to, never written on the pane that closes, which took it
    /// along (the user's report: <i>Install…</i> on a gated model did nothing). <see cref="Refused"/>: nothing was installed;
    /// <see cref="Gated"/>: the repository's terms or the token are what is missing.
    /// </summary>
    private readonly record struct InstallWord(MenuPane.NoticeKind Kind, string Text, bool Refused = false, bool Gated = false)
    {
        public static InstallWord Refusal(string text, bool gated = false) => new(MenuPane.NoticeKind.Error, text, Refused: true, Gated: gated);
    }

    /// <summary>An install's line on the Files tab, which shows next; nothing for an Esc.</summary>
    private void SayOnFiles(InstallWord? word)
    {
        if (word is { } said)
        {
            _info.Status(said.Kind, said.Text);
        }
    }

    /// <summary>
    /// The Files tab's ⬇ install: hidden with no quant under the cursor or the quant installed; Alt+I under Item #11's rule. A quant that can't be
    /// installed says why at once, the tab kept (2026-12-31).
    /// </summary>
    private InfoButton InstallButton(RepoPage state) =>
        new(HfText.InstallButton, new InfoKey(HfText.InstallKey), () => Models is not null && Embedded is not null && state.FileStops.Count > 0, stop =>
        {
            if (stop < 0 || stop >= state.FileQuants.Count)
            {
                return InfoStopResult.Ignored;
            }

            if (CatalogModel(state, stop) is { } model && Embedded is { } embedded && embedded.State(model).IsInstalled)
            {
                _info.Status(MenuPane.NoticeKind.Notice, HfText.InstallAlready);
                return InfoStopResult.Stay;
            }

            if (CatalogModel(state, stop) is null && HfInstall.Problem(state.Repo, state.FileQuants[stop], _fit().Local) is { } problem)
            {
                _info.Status(MenuPane.NoticeKind.Error, problem);
                return InfoStopResult.Stay;
            }

            _installPick = stop;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The install of the quant at <paramref name="stop"/>: Install only for a catalogued quant (no review page), else the review page. What came of
    /// it is said on the Files tab, which shows next (2026-12-31).
    /// </summary>
    private async Task InstallAsync(RepoPage state, int stop, CancellationToken cancellationToken)
    {
        if (Models is not { } models || Embedded is not { } embedded)
        {
            return;
        }

        try
        {
            SayOnFiles(CatalogModel(state, stop) is { } catalogued
                ? await InstallCataloguedAsync(models, embedded, state, stop, catalogued, cancellationToken).ConfigureAwait(false)
                : await ReviewAsync(models, embedded, state, state.FileQuants[stop], cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>A catalogued quant's install (Item #19): Install only, the 🚫 question first; null when that was answered No.</summary>
    private async Task<InstallWord?> InstallCataloguedAsync(SettingsMenu models, IEmbeddedLlm embedded, RepoPage state, int stop, EmbeddedModel catalogued, CancellationToken cancellationToken)
    {
        // The runtime's download counted too (2026-12-11, review #35). The input layer left in system memory subtracted, as the quant's row does
        // (2026-12-12 review #18).
        var fit = Fit().WithInputs(state.Inputs);
        var effective = fit.Effective;
        return await AnywayAsync(models, embedded, fit.Mark(state.Repo, catalogued.Model.Bytes, fit.InputBytes(state.Repo, state.FileQuants[stop])), EmbeddedModelCatalog.TotalBytes(catalogued),
            embedded.BytesToDownload(catalogued, effective.EmbeddedDrafter) + embedded.RuntimeBytesToDownload(effective), cancellationToken).ConfigureAwait(false) && models.InstallOnly is { } only
            ? await InstallOnlyAsync(only, catalogued, cancellationToken).ConfigureAwait(false)   // under a reply it waits for the idle line (2026-12-11, review #25)
            : null;
    }

    private async Task<bool> AnywayAsync(SettingsMenu models, IEmbeddedLlm embedded, FitMark? mark, long needs, long download, CancellationToken cancellationToken) =>
        mark != FitMark.WontFit || embedded.GpuBytes() is not { } gpu
        || await models.AskWontFitAsync(EmbeddedLlmText.WontFitQuestion(gpu, Fit().Effective, needs), download, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// The review page's loop: the rows, each change, Install or Esc. The install's line, a refusal before the page opens, or null for Esc. A gated
    /// repository is asked for afresh first (2026-12-31, <see cref="HfInstall.AccessProblemAsync"/>).
    /// </summary>
    private async Task<InstallWord?> ReviewAsync(SettingsMenu models, IEmbeddedLlm embedded, RepoPage state, HfQuant quant, CancellationToken cancellationToken)
    {
        var repo = state.Repo;
        if (HfInstall.Problem(repo, quant, _fit().Local) is { } problem)
        {
            return InstallWord.Refusal(problem);
        }

        if (await HfInstall.AccessProblemAsync(_hub, repo, quant, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return InstallWord.Refusal(refused, gated: true);
        }

        var sampling = await HfInstall.FindSamplingAsync(_hub, repo, quant, cancellationToken).ConfigureAwait(false);
        var found = sampling;
        string name = HfInstall.DefaultName(repo.Id);
        // Only side files a download can be checked against are offered (2026-12-10, review #10), as the Weights picker leaves out fork-only quants.
        var projectors = repo.Quants.Mmproj.Where(HfInstall.Checkable).ToList();
        var drafters = repo.Quants.Loadable.Where(HfInstall.Checkable).ToList();   // the launchable ones only (2026-12-13, review #17)
        var plan = new HfInstallPlan(repo, quant, name, HfInstall.UniqueId(HfInstall.IdOf(name, quant.Label), embedded.Catalog),
            HfInstall.SuggestedVision(projectors), HfInstall.SuggestedDrafter(drafters, quant), sampling);

        // A repository your catalog holds already (2026-12-11, review #5): its builds share one projector, drafter and card, so a second quant shows
        // them locked, and starts from the name they show under.
        var shared = EmbeddedCatalogFile.YoursFor(embedded.ModelsDirectory, repo.Id);
        if (shared is not null)
        {
            plan = plan with
            {
                Name = shared.Display,
                Id = HfInstall.UniqueId(HfInstall.IdOf(shared.Display, quant.Label), embedded.Catalog),
                Vision = shared.Mmproj is { } m ? new HfFile(m.Name, m.Bytes, m.Sha256) : null,
                Drafter = shared.Drafter is { } d ? new HfFile(d.Name, d.Bytes, d.Sha256) : null,
                // The catalog's own kind (2026-12-12 review #15): the fit and the written entry count a plainly named DFlash drafter as DFlash.
                KnownDraft = string.Equals(shared.Drafter?.Kind, "dflash", StringComparison.OrdinalIgnoreCase) ? DraftKind.DFlash : null,
            };
        }

        int cursor = 0;
        string title = HfText.Title + " › " + repo.Id + " › " + HfText.InstallTitle;
        while (true)
        {
            var (rows, acts, notes, fitLine, download, mark, needs) = ReviewRows(plan, embedded, shared, state.Inputs);
            var page = new MenuPage(title, rows, HfText.InstallKeys)
            {
                Notes = notes,
                Footer = (_, _) => new MenuFooter(HfText.InstallBand(plan.Id)),
                Buttons = [new MenuButton(HfText.InstallButton, HfText.InstallPageKey) { Hidden = true, OnAnyPage = true }],
            };
            int at = acts.FindIndex(a => a.Row == (InstallRow)cursor);
            if (await _pane.PickAsync(page, acts[Math.Max(0, at)].Index, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;   // Esc: nothing written
            }

            var act = pick.Button == 0 ? InstallRow.Install : acts.FirstOrDefault(a => a.Index == pick.Row).Row;
            if (pick.Button < 0 && acts.All(a => a.Index != pick.Row))
            {
                continue;   // a note
            }

            cursor = (int)act;
            switch (act)
            {
                case InstallRow.Cancel:
                    return null;
                case InstallRow.Name:
                    if (Input is { } input && await _pane.EditAsync(new MenuPage(title + " › " + HfText.NameRow, [Markup.Escape(plan.Name)], SettingsMenu.EditKeys), 0, input, plan.Name,
                        allowEmpty: false, cancellationToken).ConfigureAwait(false) is InputResult.Submitted { Text: var typed } && typed.Trim().Length > 0)
                    {
                        string id = HfInstall.UniqueId(HfInstall.IdOf(typed.Trim(), plan.Quant.Label), embedded.Catalog);
                        plan = plan with { Name = typed.Trim(), Id = id };
                    }

                    break;
                case InstallRow.Weights:
                    if (await PickQuantAsync(title, plan, cancellationToken).ConfigureAwait(false) is { } picked)
                    {
                        plan = plan with
                        {
                            Quant = picked,
                            Id = HfInstall.UniqueId(HfInstall.IdOf(plan.Name, picked.Label), embedded.Catalog),
                            Drafter = shared is null ? HfInstall.SuggestedDrafter(drafters, picked) : plan.Drafter,
                        };
                    }

                    break;
                case InstallRow.Vision or InstallRow.Drafter or InstallRow.Sampling when shared is not null:
                    break;   // shared with the repository's builds: not this build's to change
                case InstallRow.Vision:
                    plan = plan with { Vision = await PickFileAsync(title + " › " + HfText.VisionRow, HfText.VisionNone, projectors, plan.Vision, f => HfInstall.Precision(f.Path) ?? "", cancellationToken).ConfigureAwait(false) ?? plan.Vision };
                    if (_noneChosen)
                    {
                        plan = plan with { Vision = null };
                    }

                    break;
                case InstallRow.Drafter:
                    plan = plan with { Drafter = await PickFileAsync(title + " › " + HfText.DrafterRow, HfText.DrafterNone, drafters, plan.Drafter, f => EmbeddedLlmText.DraftName(HfQuants.LaunchKind(f.Path) ?? DraftKind.Mtp), cancellationToken).ConfigureAwait(false) ?? plan.Drafter };
                    if (_noneChosen)
                    {
                        plan = plan with { Drafter = null };
                    }

                    break;
                case InstallRow.Sampling:
                    if (await PickSamplingAsync(title, found, plan.Sampling, cancellationToken).ConfigureAwait(false) is { } chosen)
                    {
                        plan = plan with { Sampling = chosen };
                    }

                    break;
                case InstallRow.Install:
                    if (await InstallPlanAsync(models, embedded, plan, download, mark, needs, cancellationToken).ConfigureAwait(false) is { } done)
                    {
                        return done;
                    }

                    break;
            }
        }
    }

    // A file picker's "none" row picked (the pickers return null for both Esc and none; this tells them apart).
    private bool _noneChosen;

    /// <summary>
    /// The page's rows: the fit line and a blank (notes), the five choices, a blank, the download line (a note), a blank, Install and Cancel. With
    /// each choice's row index, the note rows, and the figures Install needs.
    /// </summary>
    private (List<string> Rows, List<(InstallRow Row, int Index)> Acts, HashSet<int> Notes, string FitLine, long Download, FitMark? Mark, long Needs) ReviewRows(HfInstallPlan plan, IEmbeddedLlm embedded,
        CatalogRepoFile? shared, HfInputs? inputs = null)
    {
        var fit = Fit().WithInputs(inputs);
        var effective = fit.Effective;
        long weights = HfInstall.PartsOf(plan.Repo, plan.Quant).Sum(f => f.Bytes ?? 0);
        long vision = plan.Vision?.Bytes ?? 0;
        long? drafter = plan.Drafter is { } d ? d.Bytes ?? 0 : null;
        // The GPU's share (2026-12-11, plan Item #6): the weights less the input layer the repo page read for this quant; the picked drafter's own
        // kind for its draft context.
        long gpuWeights = weights - Math.Clamp(fit.InputBytes(plan.Repo, plan.Quant), 0, weights);
        long needs = EmbeddedFit.LoadBytes(gpuWeights, vision, drafter, effective, plan.DraftKind);
        var mark = fit.HasMarks ? EmbeddedFit.Mark(needs, effective, fit.GpuBytes, fit.Backend) : null;
        bool OnDisk(HfFile f) => f.Sha256 is { } sha && File.Exists(Path.Combine(EmbeddedModelCatalog.SharedFolder(embedded.ModelsDirectory), SharedName(sha, f)));
        // The runtime's download too (2026-12-11, review #35): the first install of a backend fetches llama.cpp with the model.
        long download = HfInstall.DownloadBytes(plan, OnDisk, effective.EmbeddedDrafter) + embedded.RuntimeBytesToDownload(effective);
        string fitLine = HfText.InstallFitLine(mark, needs, fit.GpuBytes);
        long? free = FreeBytes(embedded.ModelsDirectory);

        var rows = new List<string> { Theme.DimMarkup(fitLine), "" };
        var acts = new List<(InstallRow, int)>();
        void Row(InstallRow row, string label, string value, string note)
        {
            acts.Add((row, rows.Count));
            rows.Add(Markup.Escape(label.PadRight(HfText.InstallLabelWidth) + value) + (note.Length > 0 ? "  " + Theme.DimMarkup(note) : ""));
        }

        int parts = HfInstall.PartsOf(plan.Repo, plan.Quant).Count;
        Row(InstallRow.Name, HfText.NameRow, plan.Name, HfText.NameNote);
        Row(InstallRow.Weights, HfText.WeightsRow, plan.Quant.Label + (parts > 1 ? $" · {parts} parts" : "") + " · " + Speech.ModelStore.SizeLabel(weights), "");
        string sharedNote = shared is null ? "" : HfText.SharedNote;
        Row(InstallRow.Vision, HfText.VisionRow, plan.Vision is { } v ? HfQuants.FileName(v.Path) + " · " + Speech.ModelStore.SizeLabel(v.Bytes ?? 0) + (OnDisk(v) ? " · " + HfText.OnDisk : "") : HfText.VisionNone, sharedNote);
        Row(InstallRow.Drafter, HfText.DrafterRow, plan.Drafter is { } dr ? (plan.DraftKind == DraftKind.DFlash ? "DFlash" : "MTP") + " · " + HfQuants.FileName(dr.Path) + " · " + Speech.ModelStore.SizeLabel(dr.Bytes ?? 0) + (OnDisk(dr) ? " · " + HfText.OnDisk : "") : HfText.DrafterNone, sharedNote);
        Row(InstallRow.Sampling, HfText.SamplingRow, shared is null ? plan.Sampling.Name + " · " + plan.Sampling.Values : shared.Sampling?.Name ?? shared.Card,
            shared is null ? HfText.SamplingFromWords(plan.Sampling) : sharedNote);
        rows.Add("");
        bool room = HasRoom(embedded, download, effective);
        string downloadLine = HfText.InstallDownloadLine(download, embedded.ModelsDirectory, free);
        rows.Add(room ? Theme.DimMarkup(downloadLine) : Theme.ColorMarkup(Theme.Bad, downloadLine));
        rows.Add("");
        acts.Add((InstallRow.Install, rows.Count));
        rows.Add(Markup.Escape(HfText.InstallButton));
        acts.Add((InstallRow.Cancel, rows.Count));
        rows.Add(Markup.Escape(HfText.CancelRow));
        var notes = Enumerable.Range(0, rows.Count).Where(i => acts.All(a => a.Item2 != i)).ToHashSet();
        return (rows, acts, notes, fitLine, download, mark, needs);
    }

    // A shared file's name in _shared (EmbeddedModelCatalog.SharedPath's rule) for the on-disk check.
    private static string SharedName(string sha, HfFile file) =>
        Path.GetFileName(EmbeddedModelCatalog.SharedPath("x", new EmbeddedFile(HfQuants.FileName(file.Path), file.Bytes ?? 0, sha)));

    /// <summary>
    /// The free space the install may use on the models folder's volume, or null when it can't be read: the folder's own volume (a Mac's external
    /// disk, not <c>/</c>) less what the downloads running there still have to write, as the download's own check reads it (2026-12-10, review #37).
    /// Room means the download plus <see cref="Speech.ModelStore.DiskHeadroomBytes"/>.
    /// </summary>
    private static long? FreeBytes(string folder) =>
        Speech.ModelStore.FreeBytesOn(folder) is { } free ? Math.Max(0, free - Downloads.DownloadRegistry.Current.PendingBytesOn(folder)) : null;

    /// <summary>
    /// Room for <paramref name="download"/> (the model's files and the runtime's): on one volume together; with the runtime's folder on another, each
    /// against its own volume's free space (2026-12-11, review #35). An unreadable volume is no refusal.
    /// </summary>
    private static bool HasRoom(IEmbeddedLlm embedded, long download, Settings.AppSettingsData effective)
    {
        long runtime = embedded.RuntimeBytesToDownload(effective);
        bool together = runtime == 0 || SameVolume(embedded.ModelsDirectory, embedded.LlamaDirectory);
        long onModels = together ? download : download - runtime;
        return (FreeBytes(embedded.ModelsDirectory) is not { } free || free >= onModels + Speech.ModelStore.DiskHeadroomBytes)
            && (together || FreeBytes(embedded.LlamaDirectory) is not { } own || own >= runtime + Speech.ModelStore.DiskHeadroomBytes);
    }

    private static bool SameVolume(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }
    }

    /// <summary>
    /// Install (Item #18): refused with too little room (nothing written), the 🚫 question for a model that won't fit, then the entry written into
    /// your catalog, the catalog read again and the download started through the screen's Install only. Its line, or null while the review page
    /// stays, the reason on it.
    /// </summary>
    private async Task<InstallWord?> InstallPlanAsync(SettingsMenu models, IEmbeddedLlm embedded, HfInstallPlan plan, long download, FitMark? mark, long needs, CancellationToken cancellationToken)
    {
        // The plan as it stands now (2026-12-10, review #10: the page's first check saw the first quant only; a re-picked one went unchecked).
        if (HfInstall.PlanProblem(plan, _fit().Local) is { } problem)
        {
            _pane.Error(problem);
            return null;
        }

        // Weights a built-in has would be left out of your catalog at load (review #31): refused before anything is written.
        var weights = HfInstall.PartsOf(plan.Repo, plan.Quant);
        if (EmbeddedModelCatalog.Models.Any(b => b.WeightFiles.Any(w => weights.Any(f => string.Equals(f.Sha256, w.Sha256, StringComparison.OrdinalIgnoreCase)))))
        {
            _pane.Error(HfText.InstallBuiltInWeights);
            return null;
        }

        if (!HasRoom(embedded, download, Fit().Effective))
        {
            _pane.Error(HfText.InstallNoRoom(download, FreeBytes(embedded.ModelsDirectory) ?? 0));
            return null;
        }

        if (!await AnywayAsync(models, embedded, mark, needs, download, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var entry = HfInstall.Entry(plan);
        try
        {
            EmbeddedCatalogFile.SaveYours(embedded.ModelsDirectory, entry);
            // A choice kept for this id by a build whose catalog file went by hand would attach to the new one (2026-12-11): it goes first.
            EmbeddedBuildChoices.Forget(embedded.ModelsDirectory, plan.Id);
            embedded.ReloadCatalog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _pane.Error(ex.Message);   // the file left as it was, or the write refused (review #30, #31)
            return null;
        }

        if (EmbeddedModelCatalog.Find(plan.Id, embedded.Catalog) is not { } model)
        {
            // Written but not loaded back (a rule it broke is in the log): taken back out, so your catalog holds no build nothing shows.
            try
            {
                EmbeddedCatalogFile.ForgetYours(embedded.ModelsDirectory, entry.Repository, plan.Id);
                embedded.ReloadCatalog();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(KvFitPicker.Category, "your catalog: " + plan.Id + " wasn't taken back out: " + ex.Message);
            }

            _pane.Error(HfText.InstallNotRead);
            return null;
        }

        return models.InstallOnly is { } only
            ? await InstallOnlyAsync(only, model, cancellationToken).ConfigureAwait(false)
            : new InstallWord(MenuPane.NoticeKind.Notice, HfText.InstallStarted(model.Display + " " + model.Quant));
    }

    /// <summary>
    /// Install only through the screen's seam, and what to say of it: started, or waiting for the idle line under a reply (2026-12-11, review #25); a
    /// fault at its start an error, never "started" (2026-12-13, review #19), any fault since the screen's seam stopped swallowing them (review
    /// #5/#9); a cancel still ends the pane.
    /// </summary>
    private async Task<InstallWord> InstallOnlyAsync(Func<EmbeddedModel, CancellationToken, Task<bool>> only, EmbeddedModel model, CancellationToken cancellationToken)
    {
        bool now;
        try
        {
            now = await only(model, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, "install only of " + model.Id + " didn't start: " + ex.Message);
            return new InstallWord(MenuPane.NoticeKind.Error, EmbeddedLlmText.InstallOnlyFailed(ex.Message));
        }

        return new InstallWord(MenuPane.NoticeKind.Notice, now ? HfText.InstallStarted(model.Display + " " + model.Quant)
            : Downloads.DownloadText.AfterTheReply(Downloads.DownloadText.ModelName(model.Display, model.Quant)));
    }

    /// <summary>The Weights picker: the repo's quants in no catalog, their sizes; null for Esc.</summary>
    private async Task<HfQuant?> PickQuantAsync(string title, HfInstallPlan plan, CancellationToken cancellationToken)
    {
        var local = _fit().Local;
        var quants = plan.Repo.Quants.Quants.Where(q => local.EntryFor(plan.Repo, q) is null && !HfQuants.IsForkOnly(q.Label)).ToList();
        var rows = quants.Select(q => Markup.Escape(q.Title.PadRight(16) + Speech.ModelStore.SizeLabel(q.Bytes ?? 0))).ToList();
        var page = new MenuPage(title + " › " + HfText.WeightsRow, rows, SettingsMenu.PickKeys);
        return await _pane.PickAsync(page, Math.Max(0, quants.IndexOf(plan.Quant)), cancellationToken).ConfigureAwait(false) is { Button: < 0, Row: var row } && row >= 0 && row < quants.Count
            ? quants[row] : null;
    }

    /// <summary>A side-file picker (Vision, Drafter): <paramref name="none"/> first, then each file with its kind and size; null for Esc or none (<see cref="_noneChosen"/> tells which).</summary>
    private async Task<HfFile?> PickFileAsync(string title, string none, IReadOnlyList<HfFile> files, HfFile? now, Func<HfFile, string> kind, CancellationToken cancellationToken)
    {
        _noneChosen = false;
        var rows = new List<string> { Markup.Escape(none) };
        rows.AddRange(files.Select(f => Markup.Escape(kind(f).PadRight(8) + HfQuants.FileName(f.Path) + " · " + Speech.ModelStore.SizeLabel(f.Bytes ?? 0))));
        var page = new MenuPage(title, rows, SettingsMenu.PickKeys);
        int at = now is null ? 0 : 1 + files.ToList().IndexOf(now);
        if (await _pane.PickAsync(page, Math.Max(0, at), cancellationToken).ConfigureAwait(false) is not { Button: < 0, Row: var row })
        {
            return null;
        }

        _noneChosen = row == 0;
        return row >= 1 && row <= files.Count ? files[row - 1] : null;
    }

    /// <summary>The Sampling picker: what the chain found first, then every built-in card, then llama.cpp's defaults; null for Esc.</summary>
    private async Task<HfSampling?> PickSamplingAsync(string title, HfSampling found, HfSampling now, CancellationToken cancellationToken)
    {
        var choices = new List<HfSampling> { found };
        choices.AddRange(SamplingCards.All.Where(c => c.Name != found.BuiltInCard).Select(c => HfInstall.FromCard(c, HfSamplingFrom.Picked, null)));
        if (found.From != HfSamplingFrom.LlamaDefaults)
        {
            choices.Add(HfInstall.Defaults() with { From = HfSamplingFrom.Picked });
        }

        var rows = choices.Select((c, i) => Markup.Escape(c.Name.PadRight(28) + c.Values) + (i == 0 ? "  " + Theme.DimMarkup(HfText.FoundWord) : "")).ToList();
        var page = new MenuPage(title + " › " + HfText.SamplingRow, rows, SettingsMenu.PickKeys);
        int at = Math.Max(0, choices.FindIndex(c => c.Name == now.Name));
        return await _pane.PickAsync(page, at, cancellationToken).ConfigureAwait(false) is { Button: < 0, Row: var row } && row >= 0 && row < choices.Count ? choices[row] : null;
    }
}
