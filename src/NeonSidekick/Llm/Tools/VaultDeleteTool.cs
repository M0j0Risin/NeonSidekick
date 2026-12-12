using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Obsidian;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>vault_delete(note)</c>: one note or attachment moved into the vault's <c>.trash</c>, Obsidian's "Move to Obsidian
/// trash" (2026-09-22, the user's ask). Offered only while the setting <c>Obsidian › Allow delete (.trash)</c> is on — off by
/// default, a bool rather than a <c>ToolsDisabled</c> default so a profile saved before it keeps it off too
/// (<see cref="App.ChatScreen.ObsidianToolsFor"/>) — and refused here as well when the setting is off at the call.
/// </summary>
public sealed class VaultDeleteTool : VaultTool
{
    public const string ToolName = "vault_delete";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "note": { "type": "string", "description": "The note: its name (Plan), a [[wikilink]], or its path in the vault (Projects/Plan.md); or an attachment by its path in the vault (assets/diagram.png)." }
          },
          "required": ["note"]
        }
        """);

    private readonly PrivateDeleteHooks? _private;
    private readonly Favorites.FavoriteFileHooks? _favorites;

    /// <param name="privateDeletes">A private conversation's <c>Private deletes</c> (2026-12-03): for good, or a card first; null, never private.</param>
    /// <param name="favorites">
    /// The favorites' guard (2026-12-08, review fix #109): a favorite in the vault is refused, as <c>delete</c>, <c>/delete</c> and the panes' Del
    /// refuse it; null (a bot, a test) leaves the tool as it was.
    /// </param>
    public VaultDeleteTool(ObsidianVault vault, Func<AppSettingsData> effective, PrivateDeleteHooks? privateDeletes = null, Favorites.FavoriteFileHooks? favorites = null) : base(vault, effective)
    {
        _private = privateDeletes;
        _favorites = favorites;
    }

    public override string Name => ToolName;

    /// <summary>What the model reads; it follows a private conversation's <c>Private deletes</c> (2026-12-03), as <c>delete</c>'s does.</summary>
    public override string Description => (_private?.Mode()) switch
    {
        PrivateDeletesMode.Delete => DescriptionText + PrivateForGoodSentence,
        PrivateDeletesMode.Ask => DescriptionText + DeleteTool.PrivateAskSentence,
        _ => DescriptionText,
    };

    /// <summary>The description outside a private conversation. Pinned.</summary>
    public static string DescriptionText =>
        "Deletes one note or attachment from " + ObsidianText.VaultWords + " by moving it where the vault's own setting sends deleted files (the system's bin, or the vault's .trash folder), where it can be restored; " +
        "links that pointed at it are left as they are and listed in the result. Use it only when the user asks for a deletion; never for a folder.";

    /// <summary>What the description adds under <c>Private deletes</c> <c>delete</c> (2026-12-03). Pinned.</summary>
    public const string PrivateForGoodSentence = " In this private conversation it is deleted for good instead.";

    public override JsonElement JsonSchema => Schema;

    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!Effective.ObsidianAllowDelete)
        {
            return ValueTask.FromResult<object?>(ObsidianText.DeleteOff);
        }

        string note = ReadNote(arguments);
        var mode = _private?.Mode();
        if (mode is null or PrivateDeletesMode.Bin)
        {
            // The favorites' guard inside the vault's lock with the check and the delete (2026-12-08, review #34); no card to wait for here.
            return _favorites is null
                ? OffThread(() => Vault.Delete(note, cancellationToken), cancellationToken)
                : OffThread(() => Vault.Delete(note, full => _favorites.DeleteRefusal(full) is { } favorite ? Favorites.FavoritesText.ToolError + favorite : null, cancellationToken), cancellationToken);
        }

        return CheckedDeleteAsync(note, mode ?? PrivateDeletesMode.Bin, cancellationToken);
    }

    // A private conversation (2026-12-03, Private deletes) or the favorites' guard (2026-12-08, review fix #109): the checks under the vault's lock,
    // off the turn's thread; a favorite refused; the card (always under ask: the bin or the vault's .trash keeps every delete, D15) outside the lock;
    // then the delete, off the thread again.
    private async ValueTask<object?> CheckedDeleteAsync(string note, PrivateDeletesMode mode, CancellationToken cancellationToken)
    {
        VaultDeletePlan? plan = null;
        string? refused = await Task.Run(() => Vault.DeleteCheck(note, out plan, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (refused is not null || plan is null)
        {
            return refused;
        }

        if (_favorites?.DeleteRefusal(plan.Full) is { } favorite)
        {
            return Favorites.FavoritesText.ToolError + favorite;
        }

        bool forGood = mode == PrivateDeletesMode.Delete;
        if (mode == PrivateDeletesMode.Ask)
        {
            string name = Path.GetFileName(plan.Full);
            switch (await _private!.Ask(name, plan.ToBin ? PrivateDeleteKeeper.Bin : PrivateDeleteKeeper.VaultTrash, cancellationToken).ConfigureAwait(false))
            {
                case PrivateDeleteChoice.ForGood:
                    forGood = true;
                    break;
                case PrivateDeleteChoice.Decline:
                    return App.PrivateText.DeleteDeclined(plan.Relative);
            }
        }

        var passed = plan;
        return await Task.Run(() => Vault.Delete(passed, forGood), cancellationToken).ConfigureAwait(false);
    }
}
