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
            "query": { "type": "string", "description": "Words in the repo id, plus any of: catalog (in this app's embedded catalog), installed (installed here), a quant (Q4_K_M, Q5, IQ3, BF16), a size (27b, <32b, >7b, 20-40b), vision, tools, uncensored, aligned (not uncensored), drafter, a drafter kind (mtp, dflash, eagle3, dspark), a context (128k+), open (an open license), gated, @owner, sort:likes for the order (sort's names; sort wins), -word to leave out, \"quoted\" for a plain word. Empty for the most downloaded repos." },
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

        // A missing sort takes the query's own (sort:likes, 2026-12-30), else the default, Sorts[0]: downloads since 2026-12-07 (the user's call;
        // trending until then).
        var query = HfSearch.Parse(text);
        if ((sortWord.Length > 0 ? HfText.SortNamed(sortWord) : query.BadSort is null ? query.SortInForce : null) is not { } sort)
        {
            return HfText.BadSort;
        }

        var fit = _fit();
        bool gguf = all != true;
        var outcome = await _hub.SearchAsync(query, sort.Wire, gguf, cancellationToken).ConfigureAwait(false);
        if (!outcome.Ok)
        {
            return _hub.Sentence(outcome);
        }

        // catalog/installed list every catalog repo, as the pane does (2026-12-08, P8 Item #1), with the hub's catalog cache (review #29); then the
        // sort's local order over the merged list (P8 Items #1, #4 and #5: repo and model ask by downloads and sort here).
        var rows = fit.Service
            ? await _hub.CatalogFillAsync(outcome.Value!, query, fit.Local, _hub.CatalogCache(), cancellationToken).ConfigureAwait(false)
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
        var (shape, context, failure, inputs) = await ReadShapeAsync(_hub, repo, cancellationToken).ConfigureAwait(false);
        return UntrustedText.WithNote(HfReport.RepoAnswer(repo, _fit().WithInputs(inputs), shape, context, failure, _hub.KeySet));
    }

    /// <summary>
    /// The KV shape from the smallest weight quant's header (its first part), the header's context, and why the read failed (2026-12-07,
    /// review #33: gated, or the key refused; null when it worked or there was nothing to read). A header whose architecture is a side file's
    /// (<see cref="HfParse.SideArchitectures"/>: a drafter named like a quant) is passed by for the next quant's, at most two reads (2026-12-07,
    /// the user's find: a dspark drafter's header gave the page <c>context 4,096</c>).
    /// <para>Since 2026-12-11 (plan Items #6 and #8, the user's pick: one read per repo) the read goes on to the end of the tensor table in one streamed
    /// GET (<see cref="HfHub.GgufLayoutAsync"/>): every key, past the tokenizer, and the input layer llama.cpp keeps in system memory. Each quant's later
    /// split parts are read too (a few hundred bytes each: gguf-split puts the metadata in part 1), so a quant whose input layer sits there gets its own
    /// bytes (<see cref="HfInputs"/>). A read that fails or hits its cap gives no input bytes, and every row keeps the file-size rule.</para>
    /// </summary>
    public static async Task<(HfKvShape? Shape, long? Context, HfFailure? Failure, HfInputs? Inputs)> ReadShapeAsync(HfHub hub, HfRepo repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(repo);
        foreach (var quant in repo.Quants.Quants.OrderBy(q => q.Bytes ?? long.MaxValue).Take(2))
        {
            var layout = await hub.GgufLayoutAsync(repo.Id, quant.Paths[0], HfHub.LayoutCapBytes, cancellationToken).ConfigureAwait(false);
            if (!layout.Ok)
            {
                return (null, null, layout.Failure, null);
            }

            var header = GgufHeader.From(layout.Value!);
            if (header.Architecture is { } arch && HfParse.SideArchitectures.Contains(arch))
            {
                continue;
            }

            var (shape, context) = HfKv.FromHeader(header);
            var inputs = layout.Value!.TensorsComplete ? await InputsAsync(hub, repo, quant, layout.Value!, cancellationToken).ConfigureAwait(false) : null;
            return (shape, context, null, inputs);
        }

        return (null, null, null, null);
    }

    /// <summary>How many later parts' tables are read at once.</summary>
    private const int PartReads = 4;

    /// <summary>
    /// The repo's input bytes (2026-12-11, plan Item #6): the smallest quant's from its first part's table and its later parts'; every other quant's
    /// later parts read for their own input tensors, laid over the smallest's first part (the tied-embedding rule read across them). A part that
    /// doesn't read leaves that quant on the smallest's bytes; the smallest's own failing gives none at all.
    /// </summary>
    private static async Task<HfInputs?> InputsAsync(HfHub hub, HfRepo repo, HfQuant smallest, Gguf.GgufData first, CancellationToken cancellationToken)
    {
        var laterPaths = repo.Quants.Quants.Where(q => q.Paths.Count > 1).SelectMany(q => q.Paths.Skip(1)).Distinct(StringComparer.Ordinal).ToList();
        var tables = new System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<Gguf.GgufTensorInfo>>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(laterPaths, new ParallelOptions { MaxDegreeOfParallelism = PartReads, CancellationToken = cancellationToken }, async (path, token) =>
        {
            var part = await hub.GgufLayoutAsync(repo.Id, path, HfHub.LayoutCapBytes, token).ConfigureAwait(false);
            if (part is { Ok: true, Value: { TensorsComplete: true } table })
            {
                tables[path] = table.Tensors;
            }
        }).ConfigureAwait(false);

        long? Of(HfQuant quant, bool own)
        {
            // The first part's tensors: the smallest's own, or, for another quant, its input layer as the smallest has it (a lower bound).
            var byName = new Dictionary<string, Gguf.GgufTensorInfo>(StringComparer.Ordinal);
            foreach (var tensor in first.Tensors.Where(t => own || t.Name == "output.weight" || !t.Name.StartsWith("blk.", StringComparison.Ordinal)))
            {
                byName[tensor.Name] = tensor;
            }

            foreach (string path in quant.Paths.Skip(1))
            {
                if (!tables.TryGetValue(path, out var table))
                {
                    return null;
                }

                foreach (var tensor in table)
                {
                    byName[tensor.Name] = tensor;   // the quant's own wins
                }
            }

            return Gguf.GgufReader.InputBytes(byName.Values);
        }

        if (Of(smallest, own: true) is not { } smallestBytes)
        {
            return null;
        }

        var exact = new Dictionary<string, long>(StringComparer.Ordinal) { [smallest.Paths[0]] = smallestBytes };
        foreach (var quant in repo.Quants.Quants.Where(q => q.Paths.Count > 1 && !ReferenceEquals(q, smallest)))
        {
            if (Of(quant, own: false) is { } bytes)
            {
                exact[quant.Paths[0]] = Math.Max(bytes, smallestBytes);
            }
        }

        return new HfInputs(smallestBytes, exact);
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
