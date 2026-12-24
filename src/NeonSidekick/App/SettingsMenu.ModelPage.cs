using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>Which view opened <see cref="SettingsMenu.ModelPageAsync"/>: its link row and <c>/hf</c>'s copy follow from it.</summary>
internal enum ModelPageView
{
    /// <summary>Settings › Local › Catalog (also opened with <c>/catalog</c>, and from <c>/server</c>'s <c>📦 Manage catalog…</c> row and Alt+C).</summary>
    Catalog,

    /// <summary><c>/hf</c>'s Files tab, a quant row.</summary>
    HuggingFace,
}

/// <summary>How the model page ended.</summary>
internal enum ModelPageEnd
{
    /// <summary>Back or Esc: the view it came from again.</summary>
    Back,

    /// <summary>A model handed to the screen (<see cref="SettingsMenu.TakePendingEmbeddedModel"/>) or a jump to the other view (<see cref="SettingsMenu.TakeModelJump"/>): every pane closes.</summary>
    Closed,
}

/// <summary>A jump from the model page to the other view (2026-12-09, Item #19): <c>/hf</c> on the model's repo and quant, or the catalog on the model.</summary>
internal sealed record ModelJump(EmbeddedModel Model, bool ToHuggingFace);

/// <summary>
/// The model page (2026-12-09, Item #19, the user's ask: install, use and remove from either view, on-disk management cleaned up from all angles).
/// Enter on a model in the catalog or on a catalogued quant in <c>/hf</c>'s Files tab opens this one page: a status line (fit mark, context, state,
/// size, parts), then the rows for the model's state, identical in both views:
/// <list type="bullet">
/// <item>downloading or queued: <i>Stop the download</i> (a pause; the partial stays);</item>
/// <item>not on disk: <i>Install and use</i> (the pane closes and the screen installs and switches), <i>Install only</i> (a download, nothing switches;
/// offered when the screen set <see cref="InstallOnly"/>), and for a partial <i>Remove the partial download</i>;</item>
/// <item>installed: <i>Use now</i> (<i>already in use</i> does nothing) and <i>Remove</i>, which names a shared file another installed build keeps;</item>
/// </list>
/// then the link to the other view, <c>/hf</c>'s <i>Copy file name</i>, and Back.
/// <para>Since 2026-12-11 (the user's asks) <i>Alias</i> in every state, and <i>Vision</i> and <i>Drafter</i> while the model isn't downloading: each set
/// for this build alone, built-ins too (<see cref="EmbeddedBuildChoices"/>), the pickers listing the repository's files at the build's commit
/// (<see cref="RepoAt"/>).</para>
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The screen's install-only pick (2026-12-09, Item #19): the <c>/downloads</c> resume path's, behind the queue, with the screen's "already
    /// downloading" guard. Null (headless, a test without a screen): <i>Install only</i> isn't offered.
    /// </summary>
    /// <remarks>True when it started now; false when it waits for a reply's end (2026-12-11, review #25), which the caller says in its own pane.</remarks>
    public Func<EmbeddedModel, CancellationToken, Task<bool>>? InstallOnly { get; set; }

    /// <summary>Whether the model downloads now or waits in the queue (the screen's line); null: never.</summary>
    public Func<EmbeddedModel, bool>? DownloadingNow { get; set; }

    /// <summary>
    /// Stops the model's download and keeps its partial: a queued pick leaves the line, a running one pauses as <c>/downloads</c>' ⏸ does. Never the
    /// removal's stop, which drops the run's end because the files are about to go.
    /// </summary>
    public Func<EmbeddedModel, Task>? StopDownload { get; set; }

    /// <summary>
    /// The model's repository at its pinned commit (2026-12-11, <see cref="HfHub.RepoAtAsync"/>), for the Vision and Drafter pickers: the repo, or why
    /// not in a sentence. Null (headless, a test without it): both rows are hidden. <c>/hf</c> passes its own read to the page instead.
    /// </summary>
    public Func<EmbeddedModel, CancellationToken, Task<(HfRepo? Repo, string? Error)>>? RepoAt { get; set; }

    // A jump to the other view, taken by the screen once the panes close (Item #19).
    private ModelJump? _modelJump;

    /// <summary>Whether a jump waits (the screen takes it after the panes close).</summary>
    public bool HasModelJump => _modelJump is not null;

    /// <summary>The model page's jump, once (null: none).</summary>
    public ModelJump? TakeModelJump()
    {
        var jump = _modelJump;
        _modelJump = null;
        return jump;
    }

    // The catalog's cursor on its next open (the jump from /hf): that model, the typed filter cleared.
    private EmbeddedModel? _catalogOpensOn;

    /// <summary>The next catalog opens with its cursor on <paramref name="model"/> (<see cref="ModelJump"/> from <c>/hf</c>).</summary>
    public void OpenCatalogOn(EmbeddedModel model) => _catalogOpensOn = model;

    private enum ModelAct
    {
        UseNow,
        InUse,
        Remove,
        InstallAndUse,
        InstallOnly,
        RemovePartial,
        Alias,
        Vision,
        Drafter,
        Forget,
        StopDownload,
        ShowOther,
        Copy,
        Back,
    }

    /// <summary>
    /// The model page over the menu pane (or the prompt without one), headed <paramref name="crumb"/>; <paramref name="copy"/> is <c>/hf</c>'s
    /// <i>Copy file name</i> (its notice the caller's), offered when given. Runs until Back, Esc, a model handed over or a jump. <paramref name="fit"/>
    /// is the caller's fit read (the catalog's, so no header is read twice); without it the page reads its own once.
    /// </summary>
    /// <param name="reply">The reply under the pane when the page opens outside <c>/settings</c> (<c>/hf</c>); null keeps the settings visit's own.</param>
    /// <param name="crumbOf">The crumb of the model as re-read each pass (2026-12-11: the catalog's, so an alias renames it at once); <paramref name="crumb"/> when null.</param>
    /// <param name="repoAt">The page's own read of the repository (<c>/hf</c>'s); <see cref="RepoAt"/> when null.</param>
    public async Task<ModelPageEnd> ModelPageAsync(IEmbeddedLlm embedded, EmbeddedModel model, ModelPageView view, string crumb, CancellationToken cancellationToken, Func<bool>? copy = null,
        (Func<EmbeddedModel, FitMark?>? Mark, Func<EmbeddedModel, string?>? Context)? fit = null, ReplyRun? reply = null, Func<EmbeddedModel, string>? crumbOf = null,
        Func<EmbeddedModel, CancellationToken, Task<(HfRepo? Repo, string? Error)>>? repoAt = null)
    {
        ArgumentNullException.ThrowIfNull(embedded);
        ArgumentNullException.ThrowIfNull(model);
        repoAt ??= RepoAt;
        string id = model.Id;
        HfRepo? repo = null;   // one read serves both pickers for the visit
        ModelAct? lastAct = null;
        if (reply is { } under)
        {
            _reply = under;   // the removal's and the link's rules read it
        }

        if (fit is null)
        {
            var read = FitMarks();
            fit = (read.Fit, read.Context is { } cell ? m => cell(EmbeddedCatalogRow(m)) : null);
        }

        int cursor = 0;
        while (true)
        {
            // Re-read by id (2026-12-11): an alias, a projector or a drafter switch reloads the catalog, whose models are new instances.
            model = embedded.Catalog.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) ?? model;
            string title = crumbOf?.Invoke(model) ?? crumb;
            var effective = EffectiveNow();
            var state = embedded.State(model);
            bool sideMissing = state.Kind == EmbeddedModelStateKind.Partial && state.WeightsWhole;   // only the projector to fetch (2026-12-11)
            bool downloading = DownloadingNow?.Invoke(model) == true;
            bool installed = !downloading && state.IsInstalled;
            bool running = string.Equals(embedded.Running?.ModelId, model.Id, StringComparison.OrdinalIgnoreCase);
            string words = downloading ? DownloadWordsOf(embedded.ModelsDirectory, model) ?? EmbeddedLlmText.StateDownloading
                : installed ? EmbeddedLlmText.StateInstalled
                : sideMissing ? EmbeddedLlmText.StateVisionToDownload(model.Mmproj?.Bytes ?? 0)
                : state.Kind == EmbeddedModelStateKind.Partial ? EmbeddedLlmText.StatePartial(state.Percent)
                : state.IsOutdated ? EmbeddedLlmText.StateUpdate(embedded.BytesToDownload(model, effective.EmbeddedDrafter))   // 2026-12-11, Item #5
                : EmbeddedLlmText.StateDownload(embedded.BytesToDownload(model, effective.EmbeddedDrafter));
            string status = EmbeddedLlmText.ModelStatusLine(fit.Value.Mark?.Invoke(model), fit.Value.Context?.Invoke(model), words, EmbeddedModelCatalog.TotalBytes(model),
                origin: model.HasAlias ? model.CatalogDisplay : null);   // the catalog's own name after an alias (2026-12-11)

            var acts = new List<(ModelAct Act, string Label)>();
            if (downloading)
            {
                if (StopDownload is not null)
                {
                    acts.Add((ModelAct.StopDownload, EmbeddedLlmText.StopDownloadRow));
                }

                // Its bytes on disk can go in one step too (the removal stops the download first, BeforeEmbeddedRemove), as before the page.
                if (state.Kind == EmbeddedModelStateKind.Partial)
                {
                    acts.Add((ModelAct.RemovePartial, RemovePartialRow));
                }
            }
            else if (installed)
            {
                acts.Add(running ? (ModelAct.InUse, EmbeddedLlmText.UseNowInUseRow) : (ModelAct.UseNow, UseNowRow));
                acts.Add((ModelAct.Remove, EmbeddedLlmText.RemoveFreesRow(embedded.FreedBytes(model), SharedStays(embedded, model))));
            }
            else
            {
                acts.Add((ModelAct.InstallAndUse, InstallRow(model, embedded.RuntimeBytesToDownload(effective), embedded.BytesToDownload(model, effective.EmbeddedDrafter))));
                if (InstallOnly is not null)
                {
                    acts.Add((ModelAct.InstallOnly, EmbeddedLlmText.InstallOnlyRow));
                }

                if (sideMissing)
                {
                    acts.Add((ModelAct.Remove, EmbeddedLlmText.RemoveFreesRow(embedded.FreedBytes(model), SharedStays(embedded, model))));   // never the whole weights as "partial"
                }
                else if (state.Kind == EmbeddedModelStateKind.Partial)
                {
                    acts.Add((ModelAct.RemovePartial, RemovePartialRow));
                }

                if (state.IsOutdated)
                {
                    acts.Add((ModelAct.Remove, EmbeddedLlmText.RemoveFreesRow(embedded.FreedBytes(model), SharedStays(embedded, model))));   // the old copy (2026-12-11, Item #5)
                }
            }

            // The build's own choices (2026-12-11, the user's asks): the alias in any state, vision and drafter while it isn't downloading.
            acts.Add((ModelAct.Alias, EmbeddedLlmText.AliasRow(model.HasAlias ? model.Display : null)));
            if (!downloading && repoAt is not null)
            {
                acts.Add((ModelAct.Vision, EmbeddedLlmText.VisionRow(model.Mmproj)));
                acts.Add((ModelAct.Drafter, EmbeddedLlmText.DrafterRow(model)));
            }

            if (model.Yours && !downloading)
            {
                acts.Add((ModelAct.Forget, EmbeddedLlmText.ForgetRow));   // your catalog's alone (Item #18)
            }

            if (!_reply.Running)
            {
                // The jump opens the other view once the panes close: never under a reply, whose pane phase would leave it waiting.
                acts.Add((ModelAct.ShowOther, view == ModelPageView.Catalog ? EmbeddedLlmText.ShowOnHfRow : EmbeddedLlmText.ShowInCatalogRow));
            }

            if (copy is not null)
            {
                acts.Add((ModelAct.Copy, EmbeddedLlmText.CopyFileNameRow));
            }

            acts.Add((ModelAct.Back, BackRow));
            if (lastAct is { } was && acts.FindIndex(a => a.Act == was) is >= 0 and var again)
            {
                cursor = again;   // the same row after the rows changed under it (a switch, an alias)
            }

            // The status line and a blank over the rows (notes, never stops); without the pane the prompt's title carries it.
            bool paned = _pane.Enabled;
            List<string> head = paned ? [Theme.DimMarkup(status), ""] : [];
            var page = new MenuPage(paned ? title : title + " · " + status, [.. head, .. acts.Select(a => Markup.Escape(a.Label))], PickKeys)
            {
                Notes = paned ? new HashSet<int> { 0, 1 } : null,
            };
            if (await PickAsync(page, head.Count + Math.Clamp(cursor, 0, acts.Count - 1), cancellationToken).ConfigureAwait(false) is not int row || row < head.Count)
            {
                return ModelPageEnd.Back;
            }

            cursor = row - head.Count;
            lastAct = acts[cursor].Act;
            switch (acts[cursor].Act)
            {
                case ModelAct.Alias:
                    await EditAliasAsync(embedded, model, title, cancellationToken).ConfigureAwait(false);
                    continue;
                case ModelAct.Vision:
                case ModelAct.Drafter:
                    if (repo is null)
                    {
                        Sink.Notice(EmbeddedLlmText.ReadingHf);
                        var (read, error) = await repoAt!(model, cancellationToken).ConfigureAwait(false);
                        if (read is null)
                        {
                            Sink.Error(error ?? HfText.Unreadable);
                            continue;
                        }

                        repo = read;
                    }

                    await SwitchFileAsync(embedded, model, repo, acts[cursor].Act == ModelAct.Vision, title, cancellationToken).ConfigureAwait(false);
                    continue;
                case ModelAct.InstallAndUse when !await InstallAnywayAsync(embedded, model, fit.Value.Mark?.Invoke(model), effective, cancellationToken).ConfigureAwait(false):
                    continue;
                case ModelAct.UseNow:
                case ModelAct.InstallAndUse:
                    _pendingEmbeddedModel = model;
                    return ModelPageEnd.Closed;
                case ModelAct.InUse:
                    continue;   // already in use: nothing, so the rows never move
                case ModelAct.Remove:
                case ModelAct.RemovePartial:
                    // A removal that happened goes back to the list, its row there telling the new state; a No stays.
                    await RemoveEmbeddedModelAsync(embedded, model, acts[cursor].Act == ModelAct.Remove
                        ? EmbeddedLlmText.RemoveQuestion(model, embedded.FreedBytes(model)) : EmbeddedLlmText.RemovePartialQuestion(model), cancellationToken).ConfigureAwait(false);
                    if (embedded.State(model).Kind == EmbeddedModelStateKind.Absent)
                    {
                        return ModelPageEnd.Back;
                    }

                    continue;
                case ModelAct.Forget:
                    if (await ForgetAsync(embedded, model, state.Kind != EmbeddedModelStateKind.Absent, cancellationToken).ConfigureAwait(false))
                    {
                        return ModelPageEnd.Back;   // the row is gone
                    }

                    continue;
                case ModelAct.InstallOnly:
                    if (await InstallAnywayAsync(embedded, model, fit.Value.Mark?.Invoke(model), effective, cancellationToken).ConfigureAwait(false))
                    {
                        try
                        {
                            if (!await InstallOnly!(model, cancellationToken).ConfigureAwait(false))
                            {
                                Sink.Notice(Downloads.DownloadText.AfterTheReply(Downloads.DownloadText.ModelName(model.Display, model.Quant)));   // review #25
                            }
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)   // any fault (review #5/#9)
                        {
                            Diagnostics.DiagnosticLog.Warn("Settings", "install only of " + model.Id + " didn't start: " + ex.Message);
                            Sink.Error(EmbeddedLlmText.InstallOnlyFailed(ex.Message));   // never "started" (2026-12-13, review #19)
                        }
                    }

                    continue;
                case ModelAct.StopDownload:
                    await StopDownload!(model).ConfigureAwait(false);
                    cursor = 0;
                    continue;
                case ModelAct.ShowOther:
                    _modelJump = new ModelJump(model, ToHuggingFace: view == ModelPageView.Catalog);
                    return ModelPageEnd.Closed;
                case ModelAct.Copy:
                    copy!();
                    continue;
                default:
                    return ModelPageEnd.Back;
            }
        }
    }

    /// <summary>
    /// Whether an install goes ahead (2026-12-09, Item #19, the user's pick: warn, never forbid): ✅, ⚠️, 🐢 and no mark go at once; a 🚫 model asks
    /// once more, No under the cursor, naming the settings in force.
    /// </summary>
    private async Task<bool> InstallAnywayAsync(IEmbeddedLlm embedded, EmbeddedModel model, FitMark? mark, Settings.AppSettingsData settings, CancellationToken cancellationToken) =>
        mark != FitMark.WontFit || embedded.GpuBytes() is not { } gpu
        || await AskWontFitAsync(EmbeddedLlmText.WontFitQuestion(gpu, settings, EmbeddedModelCatalog.TotalBytes(model)),
            embedded.BytesToDownload(model, settings.EmbeddedDrafter), cancellationToken).ConfigureAwait(false);

    /// <summary>The won't-fit question over the pane (or the prompt): No first; true for Yes alone (Esc is a No). Shared with <c>/hf</c>'s install.</summary>
    public async Task<bool> AskWontFitAsync(string question, long download, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, [EmbeddedLlmText.WontFitNo, Markup.Escape(EmbeddedLlmText.WontFitYes(download))], PickKeys);
        return await PickAsync(page, 0, cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <summary>
    /// Forget (2026-12-09, Item #18): after a yes, the model's files go as Remove takes them (its rules: refused while a reply runs on it, a
    /// download stopped first), then its entry leaves your catalog and the catalog is read again. True when it went.
    /// </summary>
    private async Task<bool> ForgetAsync(IEmbeddedLlm embedded, EmbeddedModel model, bool onDisk, CancellationToken cancellationToken)
    {
        if (onDisk)
        {
            await RemoveEmbeddedModelAsync(embedded, model, EmbeddedLlmText.ForgetQuestion(model, onDisk: true), cancellationToken).ConfigureAwait(false);
            if (embedded.State(model).Kind != EmbeddedModelStateKind.Absent)
            {
                return false;   // a no, a refusal or a failed delete: the entry stays with its files
            }
        }
        else if (!await ConfirmAsync(EmbeddedLlmText.ForgetQuestion(model, onDisk: false), cancellationToken, close: false).ConfigureAwait(false))
        {
            return false;
        }

        string folder = embedded.ModelsDirectory;
        try
        {
            if (!EmbeddedCatalogFile.ForgetYours(folder, model))
            {
                return false;
            }

            EmbeddedBuildChoices.Forget(folder, model.Id);   // its alias, vision and drafter go with it (2026-12-11); Remove keeps them
            embedded.ReloadCatalog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Sink.Error(ex.Message);   // the file unreadable or held (2026-12-10, review #30, #31): left as it was, and said
            return false;
        }

        Sink.Notice(EmbeddedLlmText.Forgotten(model));
        return true;
    }

    /// <summary>
    /// The kinds of shared file Remove leaves (Item #19; kinds only since 2026-12-11, the user's ask): each of <paramref name="model"/>'s vision and
    /// drafter files another installed build uses, vision first, each kind once, as <see cref="EmbeddedModels"/>' Remove keeps them. It reads the
    /// model's current files, so it follows a switch.
    /// </summary>
    internal static IReadOnlyList<string> SharedStays(IEmbeddedLlm embedded, EmbeddedModel model)
    {
        var stays = new List<string>();
        foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
        {
            bool kept = embedded.Catalog.Any(o => !string.Equals(o.Id, model.Id, StringComparison.OrdinalIgnoreCase)
                && EmbeddedModelCatalog.Uses(o, file) && embedded.State(o).IsInstalled);
            string kind = string.Equals(file.Sha256, model.Mmproj?.Sha256, StringComparison.OrdinalIgnoreCase) ? EmbeddedLlmText.VisionKind : EmbeddedLlmText.DrafterKind;
            if (kept && !stays.Contains(kind))
            {
                stays.Add(kind);
            }
        }

        return stays;
    }

    /// <summary>
    /// The alias edit (2026-12-11, the user's ask): a line prefilled with the name shown (the alias, else the catalog name), on the pane or, without it,
    /// the plain prompt (<see cref="EditTextAsync"/>'s two paths, field-free). A blank or the catalog name clears it, a bad one is the pane's error, Esc
    /// changes nothing; a save reloads the catalog so every view takes the name.
    /// </summary>
    private async Task EditAliasAsync(IEmbeddedLlm embedded, EmbeddedModel model, string crumb, CancellationToken cancellationToken)
    {
        string title = crumb + " › " + EmbeddedLlmText.AliasCrumb;
        InputResult result;
        if (_pane.Enabled)
        {
            result = await _pane.EditAsync(new MenuPage(title, [], EmbeddedLlmText.AliasKeys), 0, _input, model.Display, allowEmpty: true, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            Flow.Notice(PromptTitle(title, EmbeddedLlmText.AliasKeys));
            result = await _input.ReadAsync(model.Display, remember: false, allowEmpty: true, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
        }

        if (result is not InputResult.Submitted submitted)
        {
            return;
        }

        string typed = submitted.Text.Trim();
        string? alias = typed.Length == 0 || string.Equals(typed, model.CatalogDisplay, StringComparison.Ordinal) ? null : typed;
        if (alias == (model.HasAlias ? model.Display : null))
        {
            return;
        }

        if (alias is not null && EmbeddedBuildChoices.AliasProblem(alias) is { } problem)
        {
            Sink.Error(problem);
            return;
        }

        try
        {
            EmbeddedBuildChoices.SetAlias(embedded.ModelsDirectory, model.Id, alias);
            embedded.ReloadCatalog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Sink.Error(ex.Message);
            return;
        }

        Sink.Notice(alias is null ? EmbeddedLlmText.AliasCleared(model) : EmbeddedLlmText.AliasSet(alias, model));
    }

    /// <summary>One picker row's choice: the file (null for None), its drafting kind, and whether it is the catalog's own pick.</summary>
    private readonly record struct FileChoice(EmbeddedFile? File, DraftKind Kind, bool CatalogPick);

    /// <summary>
    /// The Vision or Drafter picker (2026-12-11, the user's asks, <c>HfMenu.PickFileAsync</c>'s shape): the catalog's pick first, then the repository's
    /// other files at the build's commit, then None (first, as the catalog's pick, when that is none). A new pick is written for this build alone
    /// (<see cref="EmbeddedBuildChoices"/>), the catalog read again, the old file dropped when nothing uses it, a new projector (and a new drafter with
    /// Embedded drafter on) downloaded through the queue, and the switch said.
    /// </summary>
    private async Task SwitchFileAsync(IEmbeddedLlm embedded, EmbeddedModel model, HfRepo repo, bool vision, string crumb, CancellationToken cancellationToken)
    {
        var catalogued = model.Catalogued ?? model;
        EmbeddedFile? catalogPick = vision ? catalogued.Mmproj : catalogued.Drafter;
        EmbeddedFile? current = vision ? model.Mmproj : model.Drafter;
        var listed = (vision ? repo.Quants.Mmproj : repo.Quants.Loadable).Where(HfInstall.Checkable)
            .Select(f => new FileChoice(new EmbeddedFile(f.Path, f.Bytes!.Value, f.Sha256!.ToLowerInvariant()), HfQuants.LaunchKind(f.Path) ?? DraftKind.Mtp, false))
            .Where(c => catalogPick is null || !SameFile(c.File, catalogPick))
            .ToList();
        var none = new FileChoice(null, DraftKind.Mtp, catalogPick is null);
        List<FileChoice> choices = catalogPick is { } pick
            ? [new FileChoice(pick, catalogued.Draft, true), .. listed, none]
            : [none, .. listed];
        string NoneWords() => vision ? EmbeddedLlmText.NoVisionWords : catalogued.MtpHead ? EmbeddedLlmText.HeadWords : EmbeddedLlmText.NoDrafterWords;
        string Tag(FileChoice c) => c.File is null ? EmbeddedLlmText.NoneTag
            : vision ? HfInstall.Precision(c.File.Name) ?? "" : EmbeddedLlmText.DraftName(c.Kind);
        var rows = choices.Select(c => Markup.Escape(EmbeddedLlmText.PickerRow(Tag(c), c.File is null ? NoneWords() : EmbeddedLlmText.FileWords(c.File),
            c.File is not null && File.Exists(EmbeddedModelCatalog.SharedPath(embedded.ModelsDirectory, c.File)), SameFile(c.File, current), c.CatalogPick))).ToList();
        int at = Math.Max(0, choices.FindIndex(c => SameFile(c.File, current)));
        var page = new MenuPage(crumb + " › " + (vision ? EmbeddedLlmText.VisionCrumb : EmbeddedLlmText.DrafterCrumb), rows, PickKeys);
        if (await PickAsync(page, at, cancellationToken).ConfigureAwait(false) is not int picked || picked < 0 || picked >= choices.Count
            || SameFile(choices[picked].File, current))
        {
            return;   // Esc, or the one in use: nothing changes
        }

        if (vision && ReplyRunsOn(embedded, model))
        {
            Sink.Notice(NotWhileReplyRunsNotice);   // the state changes under the reply (Remove's rule)
            return;
        }

        var chosen = choices[picked];
        // Read before the switch (2026-12-13, review #29): only a model whose weights are whole fetches the side file now; one absent, part-way or
        // outdated just saves the choice, which its own install brings, never an unasked multi-GB download past the won't-fit and update questions.
        var before = embedded.State(model);
        bool weightsWhole = before.IsInstalled || (before.Kind == EmbeddedModelStateKind.Partial && before.WeightsWhole);
        try
        {
            if (chosen.CatalogPick)
            {
                if (vision)
                {
                    EmbeddedBuildChoices.ClearVision(embedded.ModelsDirectory, model.Id);
                }
                else
                {
                    EmbeddedBuildChoices.ClearDrafter(embedded.ModelsDirectory, model.Id);
                }
            }
            else if (vision)
            {
                EmbeddedBuildChoices.SetVision(embedded.ModelsDirectory, model.Id, chosen.File);
            }
            else
            {
                EmbeddedBuildChoices.SetDrafter(embedded.ModelsDirectory, model.Id, chosen.File, chosen.Kind);
            }

            embedded.ReloadCatalog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Sink.Error(ex.Message);
            return;
        }

        var switched = embedded.Catalog.FirstOrDefault(m => string.Equals(m.Id, model.Id, StringComparison.OrdinalIgnoreCase)) ?? model;
        string? fate = current is null ? null : embedded.DropUnusedShared(current) switch
        {
            SharedDrop.Freed => EmbeddedLlmText.FateFreed(current.Bytes),
            SharedDrop.Stays => EmbeddedLlmText.FateStays,
            SharedDrop.Later => EmbeddedLlmText.FateLater,
            _ => null,
        };

        bool missing = chosen.File is { } file && !File.Exists(EmbeddedModelCatalog.SharedPath(embedded.ModelsDirectory, file));
        bool drafterOn = EffectiveNow().EmbeddedDrafter;
        bool queued = true;
        string? failed = null;
        if (missing && weightsWhole && (vision || drafterOn) && InstallOnly is { } install)
        {
            try
            {
                queued = await install(switched, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                // The choice is saved already: say so, then why its file didn't start (2026-12-13, review #5/#9: the fault left the pane).
                Diagnostics.DiagnosticLog.Warn("Settings", "install only of " + model.Id + " didn't start: " + ex.Message);
                failed = ex.Message;
            }
        }

        bool running = string.Equals(embedded.Running?.ModelId, model.Id, StringComparison.OrdinalIgnoreCase)
            || embedded.Extras.Any(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase));
        Sink.Notice(EmbeddedLlmText.Switched(vision ? EmbeddedLlmText.VisionCrumb : EmbeddedLlmText.DrafterCrumb, switched, chosen.File, fate, running, drafterOff: !vision && missing && !drafterOn, withModel: missing && !weightsWhole));
        if (failed is not null)
        {
            Sink.Error(EmbeddedLlmText.InstallOnlyFailed(failed));
        }
        else if (!queued)
        {
            Sink.Notice(Downloads.DownloadText.AfterTheReply(Downloads.DownloadText.ModelName(switched.Display, switched.Quant)));
        }
    }

    private static bool SameFile(EmbeddedFile? a, EmbeddedFile? b) =>
        a is null ? b is null : b is not null && string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a reply runs on <paramref name="model"/>: the saved LLM names it, or its server, main or extra, is the one answering (Remove's rule).</summary>
    private bool ReplyRunsOn(IEmbeddedLlm embedded, EmbeddedModel model)
    {
        var saved = _settings.Current;
        bool named = EmbeddedEndpoint.IsEmbedded(saved.LlmUrl) && string.Equals(saved.LlmModel.Trim(), model.Id, StringComparison.OrdinalIgnoreCase);
        return _reply.Running && (named || string.Equals(embedded.Running?.ModelId, model.Id, StringComparison.Ordinal)
            || embedded.Extras.Any(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase)));
    }
}
