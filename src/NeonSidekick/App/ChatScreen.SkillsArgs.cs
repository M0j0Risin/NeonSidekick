using NeonSidekick.Skills;

namespace NeonSidekick.App;

/// <summary>
/// <c>/skills</c> with an argument on the screen: <c>new &lt;name&gt; [--global]</c> (2026-11-30) and <c>purge list|commit &lt;age&gt;</c>
/// (2026-09-30), and the revert helpers the Skills pane calls. <c>/skills add</c> (2026-09-26, its install from skills.sh, GitHub or a zip)
/// was retired on 2026-12-06 (the user's call): <c>add</c> now gets the usage error like any other word. Refused mid-turn
/// (<see cref="MidTurnPolicy"/>): <c>new</c> and purge write the roots <c>load_skill</c> reads.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>What followed <c>/skills</c>: <c>new &lt;name&gt; [--global]</c> (2026-11-30), <c>purge list|commit &lt;age&gt;</c> (2026-09-30), or the usage error (<c>add</c> too since 2026-12-06).</summary>
    private async Task HandleSkillsArgumentAsync(string args, CancellationToken cancellationToken)
    {
        if (SkillsNewArgs(args) is { } newArgs)
        {
            await SkillsNewAsync(newArgs, cancellationToken).ConfigureAwait(false);
            return;
        }

        var (purge, age) = SkillRecordText.ParsePurge(args);
        if (purge != SkillRecordText.PurgeKind.None)
        {
            if (purge == SkillRecordText.PurgeKind.Invalid)
            {
                _transcript.Error(SkillRecordText.SkillsUsageError);
                return;
            }

            await PurgeSkillsAsync(purge == SkillRecordText.PurgeKind.Commit, age, AgeWords(args), cancellationToken).ConfigureAwait(false);
            return;
        }

        _transcript.Error(SkillRecordText.SkillsUsageError);
    }

    /// <summary>
    /// <c>/skills new</c>'s words (2026-11-30, Item #27, the user's picks): null when the first word isn't <c>new</c>; else the name and whether
    /// <c>--global</c> follows, or the name null for the usage error (no name, a second word, anything but <c>--global</c> after it). The name is
    /// taken as typed, never kebab-cased: a space isn't allowed. Pure.
    /// </summary>
    internal static (string? Name, bool Global)? SkillsNewArgs(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string[] words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words[0].Equals(SkillsText.NewWord, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return words.Length switch
        {
            2 => (words[1], false),
            3 when words[2].Equals(SkillsText.GlobalSwitch, StringComparison.OrdinalIgnoreCase) => (words[1], true),
            _ => (null, false),
        };
    }

    /// <summary>
    /// <c>/skills new &lt;name&gt; [--global]</c> (2026-11-30, Item #27): the name checked as typed, the scope's root on, then the Skills pane at the
    /// new skill's description step. Deferred under a reply (<c>/skills &lt;args&gt;</c>), so this runs at the idle line.
    /// </summary>
    private async Task SkillsNewAsync((string? Name, bool Global) parsed, CancellationToken cancellationToken)
    {
        // Refused while Agent skills is off (2026-12-03, the review's #77), as /learn: a new skill would sit where nothing loads it.
        if (!_effective().AgentSkills)
        {
            _transcript.Error(SkillsOffError);
            return;
        }

        if (parsed.Name is not { } name)
        {
            _transcript.Error(SkillRecordText.SkillsUsageError);
            return;
        }

        if (!_menuPane.Enabled)
        {
            _transcript.Error(SkillsText.NewNeedsPane);
            return;
        }

        if (!SkillFrontmatter.IsValidName(name))
        {
            _transcript.Error(SkillsText.NewBadNameError(name));
            return;
        }

        var roots = WithProjectNames(_skillRoots(), _catalog);
        var scope = parsed.Global ? SkillScope.Global : SkillScope.Profile;
        if (roots.Hides(scope))
        {
            _transcript.Error(SkillsText.NewGlobalOffError);
            return;
        }

        if (SkillsMenu.NameRefusal(name, roots, scope, _effective().ExternalSkills) is { } refusal)
        {
            _transcript.Error(refusal);
            return;
        }

        PaneDraft(await _skillsMenu.ShowAsync(cancellationToken, ReplyRun.Of(false), new SkillsNewStart(name, scope)).ConfigureAwait(false), onWatcher: false);
    }

    /// <summary>
    /// The Skills pane's revert list (2026-10-04, the user's call: the pane's row, <c>/skills revert &lt;name&gt;</c> gone): a reconcile
    /// first, so a hand edit since is known and its copy is on the list, then every kept version, newest first.
    /// </summary>
    private IReadOnlyList<SkillRevision> SkillVersions(Skill skill)
    {
        ReconcileSkills();
        return _skillRecords.Revisions(skill);
    }

    /// <summary>The version picked on the Skills pane put back (<see cref="SkillRecords.Restore"/>), after a reconcile as the list had.</summary>
    private SkillRevert RestoreSkill(Skill skill, SkillRevision revision)
    {
        ReconcileSkills();
        return _skillRecords.Restore(skill, revision);
    }

    /// <summary>Kept versions forgotten from the Skills pane's revert list (2026-10-07, <see cref="SkillRecords.ForgetVersions"/>): one, or every one for null.</summary>
    private int ForgetSkillVersions(Skill skill, SkillRevision? revision) => _skillRecords.ForgetVersions(skill, revision);
}
