using Microsoft.Extensions.AI;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

// ── Hugging Face (2026-12-05, the user's idea: /hf and the hf_* tools) ─────

internal sealed partial class ChatScreen
{
    /// <summary>The hub the pane and the tools share, one per screen (<see cref="HfHub"/>): the key is read at each request.</summary>
    private readonly HfHub _hfHub;

    /// <summary>The Hugging Face tools, built once; offered while <see cref="HuggingFaceOffered"/> says so.</summary>
    private readonly IReadOnlyList<AIFunction> _huggingFaceTools;

    /// <summary>
    /// The Hugging Face tools (2026-12-05): <c>hf_search</c>, <c>hf_repo</c> and <c>hf_card</c> over <paramref name="hub"/>, the fit marks
    /// read through <paramref name="fit"/> at each call. Shared with headless.
    /// </summary>
    public static IReadOnlyList<AIFunction> HuggingFaceTools(HfHub hub, Func<HfFit> fit) =>
        [new HfSearchTool(hub, fit), new HfRepoTool(hub, fit), new HfCardTool(hub)];

    /// <summary>The Hugging Face tools a turn may offer: all three, every one working without a key.</summary>
    public static IReadOnlyList<AIFunction> HuggingFaceToolsFor(IReadOnlyList<AIFunction> tools, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(effective);
        return tools;
    }

    /// <summary>Whether the Hugging Face group is offered: <c>Hugging Face tools</c> on (off by default, the user's call).</summary>
    public static bool HuggingFaceOffered(AppSettingsData effective, IReadOnlyList<AIFunction> tools)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(tools);
        return effective.HuggingFaceTools && tools.Count > 0;
    }

    /// <summary>The Hugging Face tools' names (the plan-mode and <c>/tools</c> lists check them against <see cref="Plans.PlanTools"/>).</summary>
    public static readonly IReadOnlySet<string> HuggingFaceToolNames = new HashSet<string>(StringComparer.Ordinal)
    {
        HfSearchTool.ToolName,
        HfRepoTool.ToolName,
        HfCardTool.ToolName,
    };

    /// <summary>
    /// The fit marks and what is here, under <paramref name="effective"/>: the embedded service's GPU, backend, catalog and running model
    /// (the pickers' reads, <c>SettingsMenu.FitMarks</c>), or the self-hosted model's id. No service, no marks. Shared with headless.
    /// </summary>
    public static HfFit HfFitFor(AppSettingsData effective, LlmSession session)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(session);
        var endpoint = session.Endpoint;
        string? other = endpoint is { } e && !ApiKeys.IsHostedApi(e.BaseUrl) && !Claude.ClaudeCliEndpoint.IsClaudeCli(e.BaseUrl) && !EmbeddedEndpoint.IsEmbedded(e.BaseUrl)
            ? e.ModelId : null;
        if (session.Embedded is not { } embedded)
        {
            return new HfFit(effective, null, LlamaBackend.Cpu, service: false, new HfLocal([], _ => false, OtherModel: other, OtherServer: endpoint?.BaseUrl.Host));
        }

        var running = RunningEmbeddedModel(session);
        var local = new HfLocal(
            embedded.Catalog,
            m => embedded.State(m).IsInstalled,
            running,
            running is null ? null : session.DetectedContextLength?.Tokens,   // the server's own, never a configured figure (review #65)
            running is null ? other : null,
            endpoint?.BaseUrl.Host,
            embedded.CpuBytes);   // an installed file's own input bytes (2026-12-11, Item #6)
        return new HfFit(effective, embedded.GpuBytes(), embedded.Backend(effective).Backend, service: true, local);
    }

    /// <summary>
    /// The embedded model the session is running, or null (2026-12-06, one rule for <c>/hf</c>'s running row and <c>/server</c>'s): it counts as
    /// running only while the session is on it (review #63: one kept loaded under a self-hosted session showed as running, with that server's
    /// window), and its window is the session's (an embedded endpoint publishes none).
    /// </summary>
    private static EmbeddedModel? RunningEmbeddedModel(LlmSession session)
    {
        bool onEmbedded = session.Endpoint is { } current && EmbeddedEndpoint.IsEmbedded(current.BaseUrl);
        return onEmbedded && session.Embedded is { } embedded && embedded.Running is { } info
            ? embedded.Catalog.FirstOrDefault(m => string.Equals(m.Id, info.ModelId, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>
    /// The running embedded model's id and the context it started with (2026-12-06, <c>/server</c>'s row for it, <see cref="SettingsMenu.RunningContext"/>),
    /// by <see cref="RunningEmbeddedModel"/>'s rule; null off an embedded model or before the context is known. The server's own figure
    /// (<see cref="LlmSession.DetectedContextLength"/>, 2026-12-07, review #65), so the row falls back to the estimate without one.
    /// </summary>
    public static (string ModelId, long Tokens)? RunningEmbeddedContext(LlmSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return RunningEmbeddedModel(session) is { } model && session.DetectedContextLength?.Tokens is int tokens ? (model.Id, tokens) : null;
    }

    /// <summary>
    /// The model page's jump, once its panes closed (2026-12-09, Item #19): <c>/hf</c> on the model's repo and quant, or Settings › Local › Embedded
    /// models on the model. Esc there ends at the chat.
    /// </summary>
    private async Task FollowModelJumpAsync(UI.INoticeSink sink, CancellationToken cancellationToken)
    {
        if (_menu.TakeModelJump() is not { } jump)
        {
            return;
        }

        if (jump.ToHuggingFace)
        {
            await HandleHuggingFaceAsync(jump.Model.Repository, sink, cancellationToken, open: jump.Model).ConfigureAwait(false);
            return;
        }

        _menu.OpenCatalogOn(jump.Model);
        await OpenSettingsAsync(cancellationToken, open: SettingsField.EmbeddedModels, only: true).ConfigureAwait(false);
    }

    /// <summary>The screen's fit now.</summary>
    private HfFit HfFitNow() => HfFitFor(_effective(), _session);

    // A repo page's ask made under a reply (2026-12-05): kept until the pane phase ends, then put on the draft (TakeHfDraft).
    private string? _hfDraft;

    /// <summary>How many hits print as notices where there is no pane.</summary>
    public const int HfPrintedRows = 10;

    /// <summary>
    /// <c>/hf [search]</c> (2026-12-05): on the pane, <see cref="HfMenu"/> (an ask drafted at once at the idle line, kept for after the pane phase under
    /// a reply, <paramref name="onWatcher"/>); without the pane, the top hits as notice lines. Works with the Hugging Face tools off.
    /// </summary>
    private async Task HandleHuggingFaceAsync(string args, UI.INoticeSink sink, CancellationToken cancellationToken, bool onWatcher = false, EmbeddedLlm.EmbeddedModel? open = null)
    {
        string search = args.Trim();
        if (search.Length > HfMenu.FilterMaxLength)
        {
            search = Files.TextCut.Safe(search, HfMenu.FilterMaxLength);   // never half a surrogate pair (2026-12-08, review fix #36)
            sink.Notice(HfText.SearchCut(HfMenu.FilterMaxLength));
        }

        if (_pane.Enabled && !FromWebNow)
        {
            // The model page's home and the service (2026-12-09, Item #19): Enter on a catalogued quant opens the catalog's page.
            var menu = new HfMenu(_hfHub, _effective, HfFitNow, _menuPane, _info, _copy, OpenInDefaultBrowser, () => _pane.Profile.Width, _time)
            {
                Input = _input,
                Models = _menu,
                Embedded = EmbeddedOffered ? _session.Embedded : null,
                Reply = onWatcher ? Reply : ReplyRun.Idle,
            };
            // One held visit (2026-12-10, the user's ask, as /usage's): a quant's model page, the install review and the KV and budget pickers open
            // over the menu pane at /hf's height, and the repo page comes back at it, never shrunk to their few rows.
            string? draftOrNull;
            using (_pane.HoldVisit())
            {
                draftOrNull = await menu.ShowAsync(search, cancellationToken, open).ConfigureAwait(false);
            }

            if (onWatcher)
            {
                // Under a reply (Item #19): a model handed over or a jump is dropped, never left to fire at a later close.
                bool dropped = _menu.TakePendingEmbeddedModel() is not null | _menu.TakeModelJump() is not null;
                if (dropped)
                {
                    sink.Notice(SettingsMenu.NotWhileReplyRunsNotice);
                }
            }
            else
            {
                // A model the page handed over (Use now, Install and use) loads as from /settings; a jump opens the other view.
                if (_menu.TakePendingEmbeddedModel() is { } picked)
                {
                    await ApplyMenuChangesAsync(SettingsChanges.None, picked, cancellationToken).ConfigureAwait(false);
                }

                await FollowModelJumpAsync(sink, cancellationToken).ConfigureAwait(false);
            }

            if (draftOrNull is { } draft)
            {
                if (onWatcher)
                {
                    _hfDraft = draft;
                }
                else
                {
                    FillDraft(draft, keepOld: true);
                }
            }

            return;
        }

        // No pane: the top hits as notices, hf_search's lines.
        var query = HfSearch.Parse(search);
        if (query.BadSort is not null)
        {
            sink.Error(HfText.BadSort);   // 2026-12-30: no counts row here to say it on
            return;
        }

        var fit = HfFitNow();
        var outcome = await _hfHub.SearchAsync(query, query.SortInForce.Wire, ggufOnly: true, cancellationToken).ConfigureAwait(false);
        if (!outcome.Ok)
        {
            sink.Error(_hfHub.Sentence(outcome));
            return;
        }

        // Every catalog repo under catalog/installed, not just the loaded page's (2026-12-08, P8 Item #1), with the hub's catalog cache (review
        // #29); then the sort's local order over the merged list, as hf_search and the pane do (review #15: the catalog's repos came after the page's).
        var rows = fit.Service
            ? await _hfHub.CatalogFillAsync(outcome.Value!, query, fit.Local, _hfHub.CatalogCache(), cancellationToken).ConfigureAwait(false)
            : outcome.Value!;
        var listed = HfSearch.SortLocally([.. rows.Where(r => r.IsChat)], query.SortInForce.Title);
        var shown = listed
            .Where(r => HfSearch.Matches(query, r, fit.Service ? fit.Local : null)).Take(HfPrintedRows).ToList();
        if (shown.Count == 0)
        {
            sink.Notice(HfText.EmptyAnswer(listed.Count, search));
            return;
        }

        foreach (var repo in shown)
        {
            sink.Notice(HfPrintedLine(repo));
        }
    }

    /// <summary>
    /// One printed hit: <c>unsloth/Qwen3-8B-GGUF · 8B · 32k · vision, tools · ⬇ 1.2M</c> (no best quant and fit mark since 2026-12-07, the user's
    /// call: fit is a repo's Files tab's). Pure.
    /// </summary>
    public static string HfPrintedLine(HfRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var parts = new List<string> { repo.Id };
        if (HfReport.Sizes(repo) is { Length: > 0 } sizes)
        {
            parts.Add(sizes);
        }

        if (HfReport.CapabilityWords(repo) is { Length: > 0 } words)
        {
            parts.Add(words);
        }

        parts.Add(HfText.DownloadsPart(repo.Downloads));   // HfText's (2026-12-08, review fix #37)
        return string.Join(" · ", parts);
    }

    /// <summary>After a pane phase under a reply: a repo page's ask (2026-12-05) goes on the draft now, as <see cref="TakeEventLogDraft"/>'s.</summary>
    private bool TakeHfDraft(bool typed)
    {
        if (_hfDraft is not { } draft)
        {
            return true;
        }

        _hfDraft = null;
        FillDraft(draft, keepOld: !typed);
        return !typed;
    }

    /// <summary>
    /// <c>/hf</c>'s argument completion (2026-12-05): the last word finished from the fixed lists (<see cref="HfComplete.Fixed"/>), each item the
    /// whole argument with that word done, so the input's prefix match keeps it. Pure.
    /// </summary>
    public static IReadOnlyList<UI.CompletionItem> HfArgumentItems(string argText)
    {
        ArgumentNullException.ThrowIfNull(argText);
        if (HfComplete.Fixed(argText) is not { } offer)
        {
            return [];
        }

        string before = argText[..^offer.Typed.Length];
        return offer.Matches.Select(m => new UI.CompletionItem(before + m.Word, m.Note)).ToList();
    }
}
