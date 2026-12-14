namespace NeonSidekick.CustomCommands;

/// <summary>
/// What <c>command_editor</c> is about to write (2026-12-13, the user's idea and picks: every write asks Keep · View · Discard), for the pane that
/// asks first, shaped like <see cref="Skills.SkillProposal"/>: the action, the command's word and scope, the model's summary (or the change in a
/// line), and the whole file before (null for a new one) and after, which the title, caption and View read. Nothing is written until Keep.
/// </summary>
public sealed record CommandProposal(string Action, string Word, CustomCommandScope Scope, string Title, string Caption, string? Before, string After);
