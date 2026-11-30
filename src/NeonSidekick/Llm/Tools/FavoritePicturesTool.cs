using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>favorite_pictures(action, category?, numbers?)</c> (2026-11-29, the picture favorites plan's phase 6, gap review G10/G25): the user's
/// favorite pictures. <c>list</c> numbers a set (a category, or every favorite) with names, categories, notes and whether each is there
/// (ok, missing, out of reach), at most <see cref="FavoritesCommand.MaxListed"/> rows, numbered by place in the whole set (M2). <c>view</c>
/// shows favorites by those numbers, or the set's first ones, through the picture tools' read (the sandbox or the images folder only:
/// the model never passes a path); one out of reach says to ask the user to <c>/favorites attach</c> it. Capped by <c>File view image max
/// (per call)</c>. Read-only in plan mode.
/// </summary>
public sealed class FavoritePicturesTool : FileTool
{
    public const string ToolName = "favorite_pictures";

    /// <summary>The list's first number (review #71).</summary>
    public const string FromArgument = "from";

    /// <summary>The file names beside <c>numbers</c> (review #102), in favorite_edit and favorite_copy.</summary>
    public const string NamesArgument = "names";
    public const string ActionArgument = "action";
    public const string CategoryArgument = "category";
    public const string NumbersArgument = "numbers";

    private readonly Func<PictureFavorites> _store;
    private readonly Func<AppSettingsData> _effective;

    /// <param name="files">The turn's working folder.</param>
    /// <param name="store">The loaded profile's favorites, read at each call.</param>
    /// <param name="effective">The settings the view cap is read from.</param>
    /// <param name="images">The profile's images folder; null = the working folder alone.</param>
    public FavoritePicturesTool(WorkingDirectory files, Func<PictureFavorites> store, Func<AppSettingsData> effective, WorkingDirectory? images = null) : base(files, images)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
    }

    public override string Name => ToolName;

    public override string Description => FavoritesText.PicturesToolDescription;

    public override JsonElement JsonSchema { get; } = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": { " +
        "\"action\": { \"type\": \"string\", \"enum\": [\"list\", \"view\"], \"description\": \"list: the favorites, numbered; view: look at some of them.\" }, " +
        "\"category\": { \"type\": \"string\", \"description\": \"One of the user's categories; leave out for every favorite.\" }, " +
        "\"numbers\": { \"type\": \"array\", \"items\": { \"type\": \"integer\" }, \"description\": \"view: the favorites by their list numbers (in the same category); leave out for the set's first ones.\" }, " +
        "\"from\": { \"type\": \"integer\", \"description\": \"list: the number to start at, for a long list (default 1).\" } " +
        "}, \"required\": [\"action\"] }");

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string action = ToolArguments.ReadString(arguments, ActionArgument).Trim().ToLowerInvariant();
        string? category = FavoriteToolArguments.Category(arguments);
        var snapshot = _store().Snapshot();
        if (FavoriteToolArguments.SetOf(snapshot, category, out string? refusal) is not { } set)
        {
            return refusal;
        }

        switch (action)
        {
            case "list":
                if (!ToolArguments.TryReadInt32(arguments, FromArgument, out int? from, out string rawFrom) || from is < 1)
                {
                    return FavoritesText.ToolBadNumbers(rawFrom.Length > 0 ? rawFrom : "from");
                }

                if (from > set.Count)
                {
                    return FavoritesText.ToolFromPastEnd(from.Value, set.Count);
                }

                return await Task.Run(() => List(snapshot, category, set, from ?? 1), cancellationToken).ConfigureAwait(false);
            case "view":
                if (!FavoriteToolArguments.TryNumbers(arguments, NumbersArgument, set.Count, out var numbers, out string? bad))
                {
                    return bad;
                }

                int limit = ViewImageTool.LimitOf(_effective());
                var picked = numbers.Count > 0 ? numbers : Enumerable.Range(1, Math.Min(set.Count, limit)).ToList();
                return await Task.Run(() => View(set, picked, limit, cancellationToken), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            default:
                return FavoritesText.BadAction(action, "list, view");
        }
    }

    // One row per favorite from `from` (1-based, review #71): its number in the whole set (view, favorite_edit and favorite_copy take those),
    // name, categories, note, state.
    private string List(FavoritesSnapshot snapshot, string? category, IReadOnlyList<FavoriteItem> set, int from)
    {
        var lines = new List<string>(Math.Min(set.Count, FavoritesCommand.MaxListed) + 2)
        {
            FavoritesText.ToolListHeading(category is null ? null : snapshot.Category(category)?.Name, set.Count, category is null ? null : snapshot.Category(category)?.Note),
        };
        int end = Math.Min(set.Count, from - 1 + FavoritesCommand.MaxListed);
        for (int i = from - 1; i < end; i++)
        {
            var item = set[i];
            lines.Add(FavoritesText.ToolListRow(i + 1, item.Name, item.Favorite.Categories, item.Favorite.Note, StateOf(item.FullPath)));
        }

        if (end < set.Count)
        {
            lines.Add(FavoritesText.ToolMoreListed(set.Count - end, end + 1));
        }

        return string.Join("\n", lines);
    }

    // ok, missing, or out of reach (neither the working folder nor the images folder).
    private string StateOf(string full)
    {
        if (!File.Exists(full))
        {
            return FavoritesText.ToolMissing;
        }

        return FilesFor(full).Resolve(full, forWrite: false, out _) == FileOutcome.Ok ? FavoritesText.ToolOk : FavoritesText.ToolOutOfReach;
    }

    private object View(IReadOnlyList<FavoriteItem> set, IReadOnlyList<int> numbers, int limit, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        var images = new List<ImageAttachment>();
        var distinct = numbers.Distinct().ToList();
        for (int at = 0; at < distinct.Count; at++)
        {
            int number = distinct[at];
            cancellationToken.ThrowIfCancellationRequested();
            if (images.Count >= limit)
            {
                lines.Add(FavoritesText.ToolViewCappedRest(limit, distinct.Skip(at).ToList()));   // review #72: the numbers left, named
                break;
            }

            var item = set[number - 1];
            if (!File.Exists(item.FullPath))
            {
                lines.Add(FavoritesText.ToolViewMissing(number, item.Name));
                continue;
            }

            var files = FilesFor(item.FullPath);
            if (files.Resolve(item.FullPath, forWrite: false, out _) != FileOutcome.Ok)
            {
                lines.Add(FavoritesText.ToolViewOutOfReach(number, item.Name));
                continue;
            }

            var result = files.ReadImage(item.FullPath);
            string line = FileText.Image(result);
            lines.Add(FavoritesText.ToolViewLine(number, line, item.Favorite.Note));
            if (result.Outcome == FileOutcome.Ok && result.Image is { } image)
            {
                images.Add(image);
            }
        }

        string text = string.Join("\n", lines);
        return images.Count > 0 ? new ToolImageResult(text, images) : text;
    }
}

/// <summary>The favorites tools' shared argument reads (2026-11-29).</summary>
internal static class FavoriteToolArguments
{
    /// <summary>The <c>category</c> argument, trimmed; null when blank or <c>all</c>.</summary>
    public static string? Category(AIFunctionArguments arguments)
    {
        string text = ToolArguments.ReadString(arguments, FavoritePicturesTool.CategoryArgument).Trim();
        return text.Length == 0 || string.Equals(text, FavoritesCommand.AllWord, StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    /// <summary>The set a category names (every favorite for null), or null with <paramref name="refusal"/> saying why.</summary>
    public static IReadOnlyList<FavoriteItem>? SetOf(FavoritesSnapshot snapshot, string? category, out string? refusal)
    {
        refusal = null;
        if (snapshot.Items.Count == 0)
        {
            refusal = FavoritesText.ToolNoneYet;
            return null;
        }

        if (category is not null && snapshot.Category(category) is null)
        {
            refusal = FavoritesText.ToolNoSuchCategory(category, snapshot.Categories.Select(c => c.Name).ToList());
            return null;
        }

        var set = snapshot.Set(category) ?? [];
        if (set.Count == 0)
        {
            refusal = FavoritesText.ToolEmptyCategory(snapshot.Category(category)?.Name ?? category ?? "");
            return null;
        }

        return set;
    }

    /// <summary>The <c>numbers</c> argument, each 1..<paramref name="count"/>; empty when not given.</summary>
    public static bool TryNumbers(AIFunctionArguments arguments, string name, int count, out IReadOnlyList<int> numbers, out string? error)
    {
        numbers = [];
        error = null;
        if (!arguments.TryGetValue(name, out object? raw) || !ToolArguments.IsGiven(raw))   // review #14: a JSON null is not given
        {
            return true;
        }

        var list = new List<int>();
        if (raw is JsonElement { ValueKind: JsonValueKind.Array } array)
        {
            foreach (var element in array.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int n))
                {
                    list.Add(n);
                }
                else if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int s))
                {
                    list.Add(s);
                }
                else
                {
                    error = FavoritesText.ToolBadNumbers(element.ToString());
                    return false;
                }
            }
        }
        else if (raw is JsonElement { ValueKind: JsonValueKind.Number } one && one.TryGetInt32(out int single))
        {
            list.Add(single);
        }
        else if (raw is IEnumerable<int> ints)
        {
            list.AddRange(ints);
        }
        else
        {
            error = FavoritesText.ToolBadNumbers(raw?.ToString() ?? "");
            return false;
        }

        if (list.Any(n => n < 1 || n > count))
        {
            error = FavoritesText.ToolNumberOutOfRange(list.First(n => n < 1 || n > count), count);
            return false;
        }

        numbers = list;
        return true;
    }

    /// <summary>
    /// The optional <c>names</c> beside <paramref name="numbers"/> (review #102, 2026-11-29): when given, one file name per number, in order, each
    /// the name at that number in <paramref name="set"/> now (the folder's case rule aside: case-blind), else <see cref="FavoritesText.ToolListChanged"/>.
    /// True when not given.
    /// </summary>
    public static bool NamesMatch(AIFunctionArguments arguments, IReadOnlyList<int> numbers, IReadOnlyList<FavoriteItem> set, out string? error)
    {
        error = null;
        if (!arguments.TryGetValue(FavoritePicturesTool.NamesArgument, out object? raw) || !ToolArguments.IsGiven(raw))
        {
            return true;
        }

        List<string>? names = raw switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array when array.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String) =>
                array.EnumerateArray().Select(e => e.GetString() ?? "").ToList(),
            IEnumerable<string> strings => strings.ToList(),
            _ => null,
        };
        if (names is null || names.Count != numbers.Count
            || names.Where((n, i) => !string.Equals(n.Trim(), set[numbers[i] - 1].Name, StringComparison.OrdinalIgnoreCase)).Any())
        {
            error = FavoritesText.ToolListChanged;
            return false;
        }

        return true;
    }
}
