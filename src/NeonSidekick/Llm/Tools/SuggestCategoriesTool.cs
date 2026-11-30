using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// The favorites' suggestion request's way to answer (2026-11-29, the picture favorites plan's vision-suggested categories, gap review #6 Y1):
/// <c>suggest_categories(pictures: [{ number, categories[] }])</c>, offered on that one-off request only and never run; its call is read from
/// the response (<see cref="Read"/>), as the Ralph reviewer's <see cref="StepVerdictTool"/> is. Never offered to the conversation's model.
/// </summary>
public sealed class SuggestCategoriesTool : AIFunction
{
    /// <summary>
    /// The answer's name (not <c>ToolName</c>: like <see cref="StepVerdictTool"/>'s, it is no tool of the app's lists, never offered to the
    /// conversation, so plan mode, the catalog and <c>/tools</c> don't know it). Pinned.
    /// </summary>
    public const string AnswerName = "suggest_categories";

    /// <summary>The most categories kept for one picture.</summary>
    public const int MaxPerPicture = 3;

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "pictures": {
              "type": "array",
              "description": "One entry per picture you were shown.",
              "items": {
                "type": "object",
                "properties": {
                  "number": { "type": "integer", "description": "The picture's number, as given before it." },
                  "categories": { "type": "array", "items": { "type": "string" }, "description": "One to three category names: existing ones where they fit, else a short new name." }
                },
                "required": ["number", "categories"]
              }
            }
          },
          "required": ["pictures"]
        }
        """);

    public override string Name => AnswerName;

    public override string Description => FavoritesText.SuggestToolDescription;

    public override JsonElement JsonSchema => Schema;

    /// <summary>Never run: the request reads the call.</summary>
    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) =>
        ValueTask.FromResult<object?>("Recorded.");

    /// <summary>
    /// The answer as numbers (1 to <paramref name="count"/>) and their categories: each name trimmed, a name no category may have dropped, an
    /// existing one in its own spelling, repeats dropped, at most <see cref="MaxPerPicture"/>. Pure.
    /// </summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> Read(IDictionary<string, object?>? arguments, int count, IReadOnlyList<string> existing)
    {
        var answer = new Dictionary<int, IReadOnlyList<string>>();
        if (arguments is null || !ToolArguments.TryReadObjectList(new AIFunctionArguments(arguments), "pictures", out var objects, out _))
        {
            return answer;
        }

        foreach (var entry in objects)
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("number", out var number) || NumberOf(number) is not int n || n < 1 || n > count
                || !entry.TryGetProperty("categories", out var names) || names.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var kept = new List<string>();
            foreach (var name in names.EnumerateArray())
            {
                if (name.ValueKind != JsonValueKind.String || name.GetString()?.Trim() is not { } typed || PictureFavorites.NameRefusal(typed) is not null)
                {
                    continue;
                }

                string spelled = existing.FirstOrDefault(e => string.Equals(e, typed, StringComparison.OrdinalIgnoreCase)) ?? typed;
                if (!kept.Contains(spelled, StringComparer.OrdinalIgnoreCase) && kept.Count < MaxPerPicture)
                {
                    kept.Add(spelled);
                }
            }

            if (kept.Count > 0)
            {
                answer[n] = kept;
            }
        }

        return answer;
    }

    // A picture's number: a JSON number, or a string holding one (review #23, 2026-11-29: TryGetInt32 throws on any other kind, which failed the
    // whole run); null for anything else, so that entry alone is skipped.
    private static int? NumberOf(JsonElement number) => number.ValueKind switch
    {
        JsonValueKind.Number when number.TryGetInt32(out int n) => n,
        JsonValueKind.String when int.TryParse(number.GetString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int s) => s,
        _ => null,
    };
}
