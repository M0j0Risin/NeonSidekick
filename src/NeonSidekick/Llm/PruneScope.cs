namespace NeonSidekick.Llm;

/// <summary>What a scoped prune stubs (2026-11-30, the user's ask: each <c>/usage</c> › Context row's Space prunes what the row counts).</summary>
public enum PruneTarget
{
    /// <summary>Tool results over <see cref="ConversationCompactor.PruneThreshold"/>.</summary>
    Results,

    /// <summary>Call arguments over <see cref="ConversationCompactor.ArgumentPruneThreshold"/>.</summary>
    Arguments,

    /// <summary>
    /// Pictures (2026-12-01, the user's ask: Space on <c>/usage</c>' Pictures row): a tool's pictures become its stub, your own each its line
    /// naming the file; an attached PDF stays. <see cref="PruneScope.Tool"/> is null.
    /// </summary>
    Pictures,
}

/// <summary>
/// One row's prune (2026-11-30): its <see cref="Target"/>, of one <see cref="Tool"/> or, null, of every tool; <c>""</c> for results whose
/// call isn't in the history (the <c>other</c> row). The older turns only, as every prune (<see cref="ConversationCompactor.PruneScoped"/>).
/// </summary>
public sealed record PruneScope(PruneTarget Target, string? Tool)
{
    /// <summary>
    /// One skill's <c>load_skill</c> results only (2026-12-02, the user's ask: Space on <c>/usage</c>' History › Tool results › load_skill ›
    /// a skill): its instructions and the files read from it, <see cref="Tool"/> being <c>load_skill</c>; null for every result of the tool.
    /// </summary>
    public string? Skill { get; init; }
}
