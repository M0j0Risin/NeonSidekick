using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Sessions;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>delete(path)</c>: removes a file or folder for good, a folder with everything in it (in place with
/// <c>File safe edits</c> off since 2026-09-20, the user's call, and always since 2026-10-01, when that setting,
/// its <c>.trash</c> and <c>restore</c> went, the user's call again).
/// </summary>
public sealed class DeleteTool : FileTool
{
    public const string ToolName = "delete";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The file or folder to delete, relative to the working directory." }
          },
          "required": ["path"]
        }
        """);

    private readonly Func<bool>? _recycles;
    private readonly Favorites.FavoriteFileHooks? _favorites;
    private readonly PrivateDeleteHooks? _private;

    /// <param name="recycles">Whether a delete goes to the Recycle bin now (<c>File deletes to Recycle bin</c>, later on 2026-10-15): the description follows it.</param>
    /// <param name="favorites">The favorites a delete keeps (2026-11-29, review #38): a favorite, a folder holding one, all while unsure; null, none.</param>
    /// <param name="privateDeletes">A private conversation's <c>Private deletes</c> (2026-12-03): for good, or a card first; null, never private.</param>
    public DeleteTool(WorkingDirectory files, Func<bool>? recycles = null, Favorites.FavoriteFileHooks? favorites = null, PrivateDeleteHooks? privateDeletes = null) : base(files)
    {
        _recycles = recycles;
        _favorites = favorites;
        _private = privateDeletes;
    }

    public override string Name => ToolName;

    /// <summary>
    /// What the model reads. It names neither the setting that once kept a copy nor that nothing brings a file back
    /// (2026-09-21, the user's ask: told so, the model answered about a restore it could not reach). It ends on
    /// <see cref="GitNote"/> (2026-09-23, the user's call). Pinned.
    /// </summary>
    public override string Description => (_private?.Mode(), _recycles?.Invoke() == true) switch
    {
        (PrivateDeletesMode.Delete, _) => DescriptionText,   // 2026-12-03: a private conversation's deletes for good (Assistant.FileRule: the description says so)
        (PrivateDeletesMode.Ask, true) => RecycleDescriptionText + PrivateAskSentence,
        (_, true) => RecycleDescriptionText,
        _ => DescriptionText,
    };

    /// <summary>What <see cref="Description"/> adds under <c>Private deletes</c> <c>ask</c> with the bin on (2026-12-03). Pinned.</summary>
    public static string PrivateAskSentence =>
        " In this private conversation the user is asked first, and may delete it for good, send it to the " + FileText.RecycleBinName + ", or keep it.";

    /// <summary>The description with <c>File deletes to Recycle bin</c> off (<see cref="Description"/>). Pinned.</summary>
    public const string DescriptionText =
        "Deletes a file or folder under the working directory (the user's cwd / current directory) for good; a folder goes with everything in it." + GitNote;

    /// <summary>
    /// The description with <c>File deletes to Recycle bin</c> on (later on 2026-10-15): the bin, where the user can restore it; a drive with none
    /// (a network share, a removable drive) deletes for good, which the result says. Pinned.
    /// </summary>
    public static string RecycleDescriptionText =>
        "Moves a file or folder under the working directory (the user's cwd / current directory) to the " + FileText.RecycleBinName + ", where the user can restore it; a folder goes with everything in it. " +
        "On a drive with no " + FileText.RecycleBinName + " it is deleted for good, and the result says so; an item the " + FileText.RecycleBinName + " can't take is not deleted at all." + GitNote;

    /// <summary>The sentence the description ends on: <c>.git</c> is refused, whatever the path (2026-09-23). Pinned.</summary>
    public const string GitNote = " A .git folder, anything in it, or a folder holding one is never deleted.";

    public override JsonElement JsonSchema => Schema;

    /// <summary>The delete as outside a private conversation, never asking (it can't wait on a card): the tests' plain path.</summary>
    public string Describe(string path) => FavoriteRefusal(path) ?? FileText.Deleted(Files.Delete(path));

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string path = ReadPath(arguments);
        var mode = _private?.Mode();
        if (mode is null or PrivateDeletesMode.Bin)
        {
            // Off the turn's thread, the folder's walk under Esc (2026-10-22, review P9).
            return await Task.Run(() => FavoriteRefusal(path) ?? FileText.Deleted(Files.Delete(path, cancellationToken)), cancellationToken).ConfigureAwait(false);
        }

        // A private conversation (2026-12-03, Private deletes): the refusals first, off the turn's thread, so the card never asks about a delete that
        // would be refused; then the card on the turn, then the delete itself off it again.
        string? refusal = null;
        DeleteResult? passed = null;
        await Task.Run(() =>
        {
            refusal = FavoriteRefusal(path);
            if (refusal is null)
            {
                passed = Files.DeleteCheck(path, cancellationToken);
            }
        }, cancellationToken).ConfigureAwait(false);
        if (refusal is not null || passed is null)
        {
            return refusal;
        }

        var bin = Files.RecycleDeletes?.Invoke();
        if (mode == PrivateDeletesMode.Delete)
        {
            bin = null;
        }
        else if (passed.Outcome == FileOutcome.Ok && bin is not null && !passed.IsLink && bin.Probe(Path.GetDirectoryName(passed.Full!) ?? passed.Full!) is null)
        {
            // Something would keep it: ask. No answer possible (headless, no pane, an unattended pass) deletes as usual.
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(passed.Full!));
            switch (await _private!.Ask(name, PrivateDeleteKeeper.Bin, cancellationToken).ConfigureAwait(false))
            {
                case PrivateDeleteChoice.ForGood:
                    bin = null;
                    break;
                case PrivateDeleteChoice.Decline:
                    return App.PrivateText.DeleteDeclined(passed.Relative);
            }
        }

        return await Task.Run(() => FileText.Deleted(Files.Delete(passed, bin)), cancellationToken).ConfigureAwait(false);
    }

    // A favorite, a folder holding one, or anything while the favorites can't be read, is refused (2026-11-29, review #38), as the windows,
    // the purges and the page refuse it. Null: go ahead (a path that doesn't resolve is left to Delete's own answer).
    private string? FavoriteRefusal(string path)
    {
        if (_favorites is null || Files.Resolve(path, forWrite: true, out string full) != FileOutcome.Ok)
        {
            return null;
        }

        bool folder = Directory.Exists(full);
        if (!folder && !File.Exists(full))
        {
            return null;
        }

        var guard = _favorites.Guard(full, folder);
        if (guard == Favorites.FavoriteGuard.None)
        {
            return null;
        }

        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        return Favorites.FavoritesText.ToolError + (folder && guard == Favorites.FavoriteGuard.Favorite
            ? Favorites.FavoritesText.DeleteFolderRefusedLine(name)
            : Favorites.FavoritesText.DeleteGuardLine(guard, name));
    }
}
