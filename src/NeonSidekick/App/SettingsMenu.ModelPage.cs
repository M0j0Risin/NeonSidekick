using NeonSidekick.EmbeddedLlm;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>Which view opened <see cref="SettingsMenu.ModelPageAsync"/>: its link row and <c>/hf</c>'s copy follow from it.</summary>
internal enum ModelPageView
{
    /// <summary>Settings › Local › Embedded models (also opened from <c>/server</c>'s <c>📦 Manage catalog…</c> row and Alt+C).</summary>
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
    public async Task<ModelPageEnd> ModelPageAsync(IEmbeddedLlm embedded, EmbeddedModel model, ModelPageView view, string crumb, CancellationToken cancellationToken, Func<bool>? copy = null,
        (Func<EmbeddedModel, FitMark?>? Mark, Func<EmbeddedModel, string?>? Context)? fit = null, ReplyRun? reply = null)
    {
        ArgumentNullException.ThrowIfNull(embedded);
        ArgumentNullException.ThrowIfNull(model);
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
            var effective = EffectiveNow();
            var state = embedded.State(model);
            bool downloading = DownloadingNow?.Invoke(model) == true;
            bool installed = !downloading && state.IsInstalled;
            bool running = string.Equals(embedded.Running?.ModelId, model.Id, StringComparison.OrdinalIgnoreCase);
            string words = downloading ? DownloadWordsOf(embedded.ModelsDirectory, model) ?? EmbeddedLlmText.StateDownloading
                : installed ? EmbeddedLlmText.StateInstalled
                : state.Kind == EmbeddedModelStateKind.Partial ? EmbeddedLlmText.StatePartial(state.Percent)
                : state.IsOutdated ? EmbeddedLlmText.StateUpdate(embedded.BytesToDownload(model, effective.EmbeddedDrafter))   // 2026-12-11, Item #5
                : EmbeddedLlmText.StateDownload(embedded.BytesToDownload(model, effective.EmbeddedDrafter));
            string status = EmbeddedLlmText.ModelStatusLine(fit.Value.Mark?.Invoke(model), fit.Value.Context?.Invoke(model), words, EmbeddedModelCatalog.TotalBytes(model));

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

                if (state.Kind == EmbeddedModelStateKind.Partial)
                {
                    acts.Add((ModelAct.RemovePartial, RemovePartialRow));
                }

                if (state.IsOutdated)
                {
                    acts.Add((ModelAct.Remove, EmbeddedLlmText.RemoveFreesRow(embedded.FreedBytes(model), SharedStays(embedded, model))));   // the old copy (2026-12-11, Item #5)
                }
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
            // The status line and a blank over the rows (notes, never stops); without the pane the prompt's title carries it.
            bool paned = _pane.Enabled;
            List<string> head = paned ? [Theme.DimMarkup(status), ""] : [];
            var page = new MenuPage(paned ? crumb : crumb + " · " + status, [.. head, .. acts.Select(a => Markup.Escape(a.Label))], PickKeys)
            {
                Notes = paned ? new HashSet<int> { 0, 1 } : null,
            };
            if (await PickAsync(page, head.Count + Math.Clamp(cursor, 0, acts.Count - 1), cancellationToken).ConfigureAwait(false) is not int row || row < head.Count)
            {
                return ModelPageEnd.Back;
            }

            cursor = row - head.Count;
            switch (acts[cursor].Act)
            {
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
                        if (!await InstallOnly!(model, cancellationToken).ConfigureAwait(false))
                        {
                            Sink.Notice(Downloads.DownloadText.AfterTheReply(Downloads.DownloadText.ModelName(model.Display, model.Quant)));   // review #25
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
    /// The shared files Remove leaves (Item #19): each vision or drafter file of <paramref name="model"/> another installed build uses, with that
    /// build's name (the first one), as <see cref="EmbeddedModels"/>' Remove keeps them.
    /// </summary>
    internal static IReadOnlyList<(string Kind, string User)> SharedStays(IEmbeddedLlm embedded, EmbeddedModel model)
    {
        var stays = new List<(string Kind, string User)>();
        foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
        {
            var other = embedded.Catalog.FirstOrDefault(o => !string.Equals(o.Id, model.Id, StringComparison.OrdinalIgnoreCase)
                && EmbeddedModelCatalog.Uses(o, file) && embedded.State(o).IsInstalled);
            if (other is not null)
            {
                string kind = string.Equals(file.Sha256, model.Mmproj?.Sha256, StringComparison.OrdinalIgnoreCase) ? EmbeddedLlmText.VisionKind : EmbeddedLlmText.DrafterKind;
                stays.Add((kind, other.Display + " " + other.Quant));
            }
        }

        return stays;
    }
}
