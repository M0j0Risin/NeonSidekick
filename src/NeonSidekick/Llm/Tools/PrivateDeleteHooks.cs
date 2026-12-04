using NeonSidekick.Sessions;

namespace NeonSidekick.Llm.Tools;

/// <summary>The answer to a private conversation's delete card (2026-12-03, <c>Private deletes</c> <c>ask</c>).</summary>
public enum PrivateDeleteChoice
{
    /// <summary>Delete for good: nothing goes to the Recycle bin or the vault's <c>.trash</c>.</summary>
    ForGood,

    /// <summary>Delete as usual: to the Recycle bin, or where the vault sends deleted files.</summary>
    Keep,

    /// <summary>Don't delete (Esc too): the file stays and the model reads that the user declined.</summary>
    Decline,
}

/// <summary>Where a delete would keep the file, which the card's second row names (2026-12-03).</summary>
public enum PrivateDeleteKeeper
{
    /// <summary>The system's Recycle bin (the Trash on a Mac).</summary>
    Bin,

    /// <summary>The vault's own <c>.trash</c> folder.</summary>
    VaultTrash,
}

/// <summary>
/// What <c>delete</c> and <c>vault_delete</c> need from a private conversation (2026-12-03, the user's hand run: a private conversation's scratch
/// file went to the Recycle bin and outlived it; the user's picks: a setting, the model's deletes only, headless uses the bin).
/// <see cref="Mode"/> is null while the conversation isn't private. <see cref="Ask"/> puts the card up for the named item and says where it
/// would be kept; null when no one could be asked (headless, no pane, an unattended pass), which deletes as usual.
/// </summary>
public sealed record PrivateDeleteHooks(
    Func<PrivateDeletesMode?> Mode,
    Func<string, PrivateDeleteKeeper, CancellationToken, Task<PrivateDeleteChoice?>> Ask)
{
    /// <summary>Hooks that never ask (headless: <c>ask</c> uses the bin, the user's pick).</summary>
    public static PrivateDeleteHooks NeverAsking(Func<PrivateDeletesMode?> mode) => new(mode, (_, _, _) => Task.FromResult<PrivateDeleteChoice?>(null));
}
