using Microsoft.Extensions.AI;
using NeonSidekick.CustomCommands;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

/// <summary>
/// <c>command_editor</c> on the screen (2026-12-13, the user's idea and picks): the tool built over the commands catalog and the skills, its ask
/// (Keep · View · Discard on the PC's pane and the Web UI's page at once, reflection's shape), and whether a turn would offer it now.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The tool, built once over the screen's catalogs; offered only while the pane can ask (<see cref="CommandToolsNow"/>).</summary>
    private IReadOnlyList<AIFunction> CommandTools() => _commandTools ??=
    [
        new CommandEditorTool(() => CustomCommandRoots.For(_settings), () => _customCommands.Scan(), ConfirmCommandAsync, () => _catalog,
            written: _customCommands.Invalidate),
    ];

    private IReadOnlyList<AIFunction>? _commandTools;

    /// <summary>The turn's command tools: none without a pane to ask on (the tool's every write asks).</summary>
    private IReadOnlyList<AIFunction>? CommandToolsNow() => _pane.Enabled ? CommandTools() : null;

    /// <summary>
    /// Whether a turn would offer <c>command_editor</c> now (2026-12-13, <c>/commands</c>' improve and New with the model): tools offered, a pane
    /// to ask on, Command editor on, and no private conversation. Since 2026-12-15 (review #3 of the series over 3135cec9^..cf93067a) also not
    /// withheld by the turn (<see cref="TurnDisabled"/>): plan mode, an audit or <c>/code init</c> pass, or an unattended Ralph pass, where the
    /// pane's buttons offered a tool the turn would not send.
    /// </summary>
    private bool CommandEditorOffered()
    {
        var effective = _effective();
        return effective.LlmOfferTools && _pane.Enabled && SettingsMenu.IsOn(SettingsField.CommandEditor, effective) && !_private.IsPrivate
            && !TurnDisabled(effective).Contains(CommandEditorTool.ToolName);
    }

    /// <summary>
    /// Whether a turn would offer <c>load_skill</c> and <c>skill_editor</c> now (2027-01-01, a skill page's improve in <c>/skills</c>):
    /// <see cref="CommandEditorOffered"/>'s rules, but for a private conversation, where <c>Private learning</c> keeps them (<see cref="LearnsNow"/>).
    /// </summary>
    private bool SkillEditorOffered()
    {
        var effective = _effective();
        if (!effective.LlmOfferTools || !effective.AgentSkills || !LearnsNow(effective))
        {
            return false;
        }

        var disabled = TurnDisabled(effective);
        return !disabled.Contains(LoadSkillTool.ToolName) && !disabled.Contains(SkillEditorTool.ToolName);
    }

    /// <summary>
    /// The ask before every write (2026-12-13): the PC's pane and the page at once (<see cref="AskBothAsync"/>), the title, the model's summary as
    /// the caption, View the file whole; Esc, a pane closed with no answer, or no pane at all is a discard.
    /// </summary>
    private async Task<bool> ConfirmCommandAsync(CommandProposal proposal, CancellationToken turnToken)
    {
        // An unattended Ralph pass asks nobody (2026-12-14, review #6): PlanTools.ConfirmingTools withholds the tool, and this is the backstop,
        // as AllowMcpAsync's, so no pane waits with nobody there.
        if (!_pane.Enabled || RalphAsksBarred())
        {
            return false;
        }

        string detail = CustomCommandText.AskDetail(proposal);
        var spec = new WebAskSpec("command", proposal.Title,
            [new WebChoice("keep", LearnAskRows[0]), new WebChoice("discard", LearnAskRows[2])],
            Body: proposal.Caption, Detail: detail, DetailLabel: LearnAskRows[1]);
        var outcome = await AskBothAsync(spec, async token => await KeepViewDiscardAsync(proposal.Title, proposal.Caption, detail, token).ConfigureAwait(false) == KeepAnswer.Keep, a => a.Choice == "keep",
            "The command editor's ask failed: ", turnToken).ConfigureAwait(false);
        return outcome.Value;
    }

    /// <summary>What <see cref="KeepViewDiscardAsync"/> came back with (2026-12-23: a bool until the reflection's Always row).</summary>
    private enum KeepAnswer
    {
        /// <summary>Discard, or Esc.</summary>
        Discard,

        /// <summary>Keep this one.</summary>
        Keep,

        /// <summary>Keep this one, and stop asking for its kind: only where the caller gave the row.</summary>
        Always,
    }

    /// <summary>
    /// The one Keep · View · Discard pane (2026-12-13, factored from reflection's <see cref="AnswerLearnAsksAsync"/>): the title, the caption,
    /// three rows; View opens <paramref name="detail"/> on the info pane and comes back; Esc is Discard. The pane is closed on the way out.
    /// <paramref name="always"/> (2026-12-23, the user's ask, the reflection's alone) is a fourth row's markup under Keep.
    /// </summary>
    private async Task<KeepAnswer> KeepViewDiscardAsync(string title, string? caption, string detail, CancellationToken cancellationToken, string? always = null)
    {
        using var pedal = _menuPane.SuppressPedal();   // View too
        try
        {
            IReadOnlyList<string> rows = always is null ? LearnAskRows : [LearnAskRows[0], always, LearnAskRows[1], LearnAskRows[2]];
            while (true)
            {
                var page = new MenuPage(title, rows, LearnAskKeys) { Caption = caption, Question = true };
                // One visit for the whole ask (2026-10-14, the user's ask): the pane stays open between the question and View, so the details
                // open over it and give it back at its own height on Esc (ScreenPane.RestoreOverlay).
                int? picked = (await _menuPane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false))?.Row;
                if (picked == rows.Count - 2)
                {
                    await _info.ShowAsync(title, [new InfoTab(LearnAskRows[1], () => new Spectre.Console.Text(detail))], 0, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                return picked == 0 ? KeepAnswer.Keep : picked == 1 && always is not null ? KeepAnswer.Always : KeepAnswer.Discard;
            }
        }
        finally
        {
            _menuPane.Close();
        }
    }
}
