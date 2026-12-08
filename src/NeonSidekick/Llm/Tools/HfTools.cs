using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.HuggingFace;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>hf_search(query, sort?, all?)</c> (2026-12-05, the Hugging Face plan): searches Hugging Face with <c>/hf</c>'s search language and lists up
/// to 20 repos with their sizes, capabilities and downloads (their best-fitting quant until 2026-12-07, the user's call: fit is <c>hf_repo</c>'s,
/// from the real sizes). Read-only; offered while Hugging Face tools is on; headless too.
/// </summary>
public sealed class HfSearchTool(HfHub hub, Func<HfFit> fit) : AIFunction
{
    public const string ToolName = "hf_search";
    public const string QueryArgument = "query";
    public const string SortArgument = "sort";
    public const string AllArgument = "all";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "Words in the repo id, plus any of: catalog (in this app's embedded catalog), installed (installed here), a quant (Q4_K_M, Q5, IQ3, BF16), a size (27b, <32b, >7b, 20-40b), vision, tools, uncensored, drafter, a context (128k+), open (an open license), gated, @owner, -word to leave out, \"quoted\" for a plain word. Empty for the most downloaded repos." },
            "sort": { "type": "string", "enum": ["downloads", "trending", "likes", "new", "updated", "repo", "model"], "description": "The order (repo is A→Z by owner/name, model A→Z by the name after the slash); downloads when left out." },
            "all": { "type": "boolean", "description": "true lists every model, not only GGUF chat models." }
          }
        }
        """);

    private readonly HfHub _hub = hub ?? throw new ArgumentNullException(nameof(hub));
    private readonly Func<HfFit> _fit = fit ?? throw new ArgumentNullException(nameof(fit));

    public override string Name => ToolName;

    /// <summary>Pinned.</summary>
    public override string Description =>
        "Searches Hugging Face for models and lists them with their sizes, quants, capabilities, license and downloads. " +
        "Then use " + HfRepoTool.ToolName + " for one repo's quants, real sizes, whether each fits this PC's GPU, and context. Read-only; nothing is downloaded.";

    public override JsonElement JsonSchema => Schema;

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string text = ToolArguments.ReadString(arguments, QueryArgument).Trim();
        string sortWord = ToolArguments.ReadString(arguments, SortArgument).Trim().ToLowerInvariant();
        if (!ToolArguments.TryReadBoolean(arguments, AllArgument, out bool? all, out var raw))
        {
            return FileText.BadBoolean(AllArgument, raw);
        }

        // A missing sort takes the default, Sorts[0]: downloads since 2026-12-07 (the user's call; trending until then).
        var sort = HfText.Sorts.FirstOrDefault(s => s.Title == (sortWord.Length == 0 ? HfText.Sorts[0].Title : sortWord));
        if (sort.Title is null)
        {
            return HfText.BadSort;
        }

        var query = HfSearch.Parse(text);
        var fit = _fit();
        bool gguf = all != true;
        var outcome = await _hub.SearchAsync(query, sort.Wire, gguf, cancellationToken).ConfigureAwait(false);
        if (!outcome.Ok)
        {
            return _hub.Sentence(outcome);
        }

        // catalog/installed list every catalog repo, as the pane does (2026-12-08, P8 Item #1), with a cache of this call's own; then the sort's
        // local order over the merged list (P8 Items #1, #4 and #5: repo and model ask by downloads and sort here).
        var rows = fit.Service
            ? await _hub.CatalogFillAsync(outcome.Value!, query, fit.Local, new Dictionary<string, HfRepo>(StringComparer.OrdinalIgnoreCase), cancellationToken).ConfigureAwait(false)
            : outcome.Value!;
        var loaded = HfSearch.SortLocally(rows.Where(r => !gguf || r.IsChat).ToList(), sort.Title);
        var shown = loaded.Where(r => HfSearch.Matches(query, r, fit.Service ? fit.Local : null)).ToList();
        return UntrustedText.WithNote(HfReport.SearchAnswer(text, shown, loaded.Count, sort.Title, fit));
    }
}

/// <summary>
/// <c>hf_repo(id)</c> (2026-12-05): one repo's quants with exact sizes, fit marks, the context each would get (from a 64 KB read of the GGUF
/// header), quant notes, license and the comparison with what is running. Read-only.
/// </summary>
public sealed class HfRepoTool(HfHub hub, Func<HfFit> fit) : AIFunction
{
    public const string ToolName = "hf_repo";
    public const string IdArgument = "id";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The repo id, owner/name (unsloth/Qwen3-8B-GGUF)." }
          },
          "required": ["id"]
        }
        """);

    private readonly HfHub _hub = hub ?? throw new ArgumentNullException(nameof(hub));
    private readonly Func<HfFit> _fit = fit ?? throw new ArgumentNullException(nameof(fit));

    public override string Name => ToolName;

    /// <summary>Pinned.</summary>
    public override string Description =>
        "Lists one Hugging Face repo's quants: exact sizes, whether each fits this PC's GPU, the context each would get, quant notes, license, and how each compares with the model running now. Read-only.";

    public override JsonElement JsonSchema => Schema;

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string id = ToolArguments.ReadString(arguments, IdArgument).Trim();
        if (!HfHub.IsRepoId(id))
        {
            return HfText.BadId;
        }

        var outcome = await _hub.RepoAsync(id, cancellationToken).ConfigureAwait(false);
        if (!outcome.Ok)
        {
            return _hub.Sentence(outcome, id);
        }

        var repo = outcome.Value!;
        var (shape, context, failure) = await ReadShapeAsync(_hub, repo, cancellationToken).ConfigureAwait(false);
        return UntrustedText.WithNote(HfReport.RepoAnswer(repo, _fit(), shape, context, failure));
    }

    /// <summary>
    /// The KV shape from the smallest weight quant's header (its first part), the header's context, and why the read failed (2026-12-07,
    /// review #33: gated, or the key refused; null when it worked or there was nothing to read). A header whose architecture is a side file's
    /// (<see cref="HfParse.SideArchitectures"/>: a drafter named like a quant) is passed by for the next quant's, at most two reads (2026-12-07,
    /// the user's find: a dspark drafter's header gave the page <c>context 4,096</c>).
    /// </summary>
    public static async Task<(HfKvShape? Shape, long? Context, HfFailure? Failure)> ReadShapeAsync(HfHub hub, HfRepo repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(repo);
        foreach (var quant in repo.Quants.Quants.OrderBy(q => q.Bytes ?? long.MaxValue).Take(2))
        {
            var header = await hub.HeaderAsync(repo.Id, quant.Paths[0], cancellationToken).ConfigureAwait(false);
            if (!header.Ok)
            {
                return (null, null, header.Failure);
            }

            if (header.Value!.Architecture is { } arch && HfParse.SideArchitectures.Contains(arch))
            {
                continue;
            }

            var (shape, context) = HfKv.FromHeader(header.Value!);
            return (shape, context, null);
        }

        return (null, null, null);
    }
}

/// <summary>
/// <c>hf_card(id, base?)</c> (2026-12-05): a repo's model card, cleaned of HTML (<see cref="HfCard.Clean"/>), as untrusted text capped at about
/// 24k characters; <c>base: true</c> reads the base model's card instead. Read-only.
/// </summary>
public sealed class HfCardTool(HfHub hub) : AIFunction
{
    public const string ToolName = "hf_card";
    public const string IdArgument = "id";
    public const string BaseArgument = "base";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The repo id, owner/name." },
            "base": { "type": "boolean", "description": "true reads the base model's card (a quant repo's card is often short)." }
          },
          "required": ["id"]
        }
        """);

    private readonly HfHub _hub = hub ?? throw new ArgumentNullException(nameof(hub));

    public override string Name => ToolName;

    /// <summary>Pinned.</summary>
    public override string Description =>
        "Reads a Hugging Face repo's model card (README), or with base its base model's. Read-only.";

    public override JsonElement JsonSchema => Schema;

    /// <summary>The cut's note. Pinned.</summary>
    public const string CutNote = "(the card is cut here)";

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string id = ToolArguments.ReadString(arguments, IdArgument).Trim();
        if (!ToolArguments.TryReadBoolean(arguments, BaseArgument, out bool? wantBase, out var raw))
        {
            return FileText.BadBoolean(BaseArgument, raw);
        }

        if (!HfHub.IsRepoId(id))
        {
            return HfText.BadId;
        }

        string target = id;
        if (wantBase == true)
        {
            var repo = await _hub.RepoAsync(id, cancellationToken).ConfigureAwait(false);
            if (!repo.Ok)
            {
                return _hub.Sentence(repo, id);
            }

            if (repo.Value!.BaseModel is not { } baseId)
            {
                return HfText.NoBaseModel(id);
            }

            target = baseId;
        }

        var card = await _hub.CardAsync(target, cancellationToken).ConfigureAwait(false);
        if (!card.Ok)
        {
            return card.Failure == HfFailure.NotFound ? HfText.NoCard : _hub.Sentence(card, target);
        }

        // A read cut at its cap says so even when the cleaned card fits (review #8: a card of mostly markup can be cut and still fit).
        string cleaned = HfCard.Clean(card.Value!);
        string body = UntrustedText.Capped(UntrustedText.Fenced(cleaned), "", HfCard.ToolChars, CutNote);
        if (card.Cut && !body.EndsWith(CutNote, StringComparison.Ordinal))
        {
            body += CutNote;
        }

        return UntrustedText.WithNote(HfText.CardOf(target) + "\n" + body);
    }
}
