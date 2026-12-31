using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>move(from, to, overwrite?)</c>: renames or moves a file or a folder. Named <c>move</c>, not
/// <c>move_file</c>, because it takes either; there is no separate rename tool — the description
/// leads with the word, and the result says <c>renamed</c> when only the last segment changed.
/// </summary>
public sealed class MoveTool : FileTool
{
    public const string ToolName = "move";

    public const string FromArgument = "from";
    public const string ToArgument = "to";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "from": { "type": "string", "description": "The file or folder to rename or move, relative to the working directory." },
            "to": { "type": "string", "description": "Its new path, relative to the working directory: a new name in the same place is a rename; another folder is a move." },
            "overwrite": { "type": "boolean", "description": "true to replace whatever is already at the new path. Without it the move is refused." }
          },
          "required": ["from", "to"]
        }
        """);

    private readonly Favorites.FavoriteFileHooks? _favorites;

    /// <param name="favorites">The favorites (2026-11-29, review #38 and #56): a move won't replace one, and a moved one follows its file; null, none.</param>
    public MoveTool(WorkingDirectory files, Favorites.FavoriteFileHooks? favorites = null) : base(files)
    {
        _favorites = favorites;
    }

    public override string Name => ToolName;

    public override string Description => DescriptionBase + FileText.GuardedPathsNow;   // the clause follows the Project file row (2026-12-05)

    /// <summary>The description; what a <c>.trash</c> kept went with File safe edits (2026-10-01, the user's call). Pinned.</summary>
    public const string DescriptionBase =
        "Renames or moves a file or a folder under the working directory (the user's cwd / current directory): to is the new path " +
        "(a new name in the same place is a rename; a folder moves with everything in it). Refuses to replace something already at the new path unless overwrite is true; " +
        "a file is replaced in place and a folder in the way is refused.";

    public override JsonElement JsonSchema => Schema;

    public string Describe(string from, string to, bool overwrite)
    {
        if (_favorites is null)
        {
            return FileText.Moved(Files.Move(from, to, overwrite));
        }

        // A move never replaces a favorite (2026-11-29, review #38): the file in the way would be gone. Unsure keeps it too.
        if (overwrite && Files.Resolve(to, forWrite: true, out string toFull) == FileOutcome.Ok && File.Exists(toFull)
            && _favorites.Guard(toFull, isDirectory: false) is var guard && guard != Favorites.FavoriteGuard.None)
        {
            return Favorites.FavoritesText.ToolError + Favorites.FavoritesText.MoveOverRefusedLine(guard, Path.GetFileName(toFull));
        }

        bool fromKnown = Files.Resolve(from, forWrite: true, out string fromFull) == FileOutcome.Ok;
        var moved = Files.Move(from, to, overwrite);
        if (moved.Outcome == FileOutcome.Ok && fromKnown && Files.Resolve(moved.To, forWrite: false, out string movedFull) == FileOutcome.Ok)
        {
            _favorites.Moved(fromFull, movedFull, moved.IsDirectory);   // a moved favorite keeps its mark (review #56)
        }

        return FileText.Moved(moved);
    }

    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        bool? overwrite = ReadOverwrite(arguments, out var raw);
        if (overwrite is null)
        {
            return new ValueTask<object?>(FileText.BadBoolean(OverwriteArgument, raw));
        }

        if (!RequirePath(arguments, FromArgument, out string from, out string error) || !RequirePath(arguments, ToArgument, out string to, out error))
        {
            return new ValueTask<object?>(error);
        }

        if (ShoppingListRefusal(from, to) is { } refused)
        {
            return new ValueTask<object?>(refused);
        }

        if (Files.MentionRefusal(to, ToArgument, source: from) is { } mentioned)
        {
            return new ValueTask<object?>(mentioned);
        }

        return new ValueTask<object?>(Describe(from, to, overwrite.Value));
    }
}
