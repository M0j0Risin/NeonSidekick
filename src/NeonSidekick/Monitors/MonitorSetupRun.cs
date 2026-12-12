using NeonSidekick.Settings;

namespace NeonSidekick.Monitors;

/// <summary>
/// A setup edit's answer (<see cref="MonitorSetupRun"/>): the line, whether it failed, the settings change to save (null for none), and the question
/// to ask first (null for none; headless never asks).
/// </summary>
public sealed record MonitorSetupEdit(string Line, bool Failed, Action<AppSettingsData>? Apply = null, string? Question = null);

/// <summary>
/// The setup verbs as every front end runs them (2026-11-30, saved setups): the screen's <c>/monitors</c>, headless's, the pane and <c>monitor_setup</c>
/// share these, so a setup applies, saves and asks the same way everywhere. The edits are pure over the settings; <see cref="RunAsync"/> applies a plan.
/// </summary>
public static class MonitorSetupRun
{
    /// <summary>The Setups block's width headless and the tool draw it at.</summary>
    public const int PlainWidth = 120;

    /// <summary><c>/monitors save &lt;name&gt;</c>: the monitors as they are (<paramref name="state"/> read with its inputs) saved under a new name.</summary>
    public static MonitorSetupEdit Save(string name, AppSettingsData effective, MonitorState state, MonitorWords words)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (MonitorSetups.NameProblem(name, effective.MonitorSetups) is { } problem)
        {
            return new MonitorSetupEdit(problem, true);
        }

        var capture = MonitorSetups.Capture(state, words, name.Trim());
        var setup = capture.Setup;
        return new MonitorSetupEdit(MonitorText.SetupSaved(setup.Name, MonitorSetups.LayoutCell(setup, state.Topology), setup.Inputs.Count, capture.Skipped), false,
            d => d.MonitorSetups = MonitorSetups.Save(d.MonitorSetups, setup));
    }

    /// <summary><c>/monitors rename &lt;setup&gt; &lt;new-name&gt;</c>: the profile setup moves with it.</summary>
    public static MonitorSetupEdit Rename(string from, string to, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (MonitorSetups.Find(effective.MonitorSetups, from) is not { } setup)
        {
            return new MonitorSetupEdit(NoSuch(from, effective), true);
        }

        if (MonitorSetups.NameProblem(to, effective.MonitorSetups, except: setup.Name) is { } problem)
        {
            return new MonitorSetupEdit(problem, true);
        }

        string name = to.Trim();
        bool profile = string.Equals(effective.MonitorProfileSetup, setup.Name, StringComparison.OrdinalIgnoreCase);
        return new MonitorSetupEdit(MonitorText.SetupRenamed(setup.Name, name, profile), false, d =>
        {
            var (setups, kept) = MonitorSetups.Rename(d.MonitorSetups, d.MonitorProfileSetup, setup.Name, name);
            d.MonitorSetups = setups;
            d.MonitorProfileSetup = kept;
        });
    }

    /// <summary><c>/monitors delete &lt;setup&gt;</c>: asks first (naming it as this profile's setup when it is), and clears the profile setup with it.</summary>
    public static MonitorSetupEdit Delete(string name, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (MonitorSetups.Find(effective.MonitorSetups, name) is not { } setup)
        {
            return new MonitorSetupEdit(NoSuch(name, effective), true);
        }

        bool profile = string.Equals(effective.MonitorProfileSetup, setup.Name, StringComparison.OrdinalIgnoreCase);
        return new MonitorSetupEdit(MonitorText.SetupDeleted(setup.Name), false, d =>
        {
            var (setups, kept) = MonitorSetups.Delete(d.MonitorSetups, d.MonitorProfileSetup, setup.Name);
            d.MonitorSetups = setups;
            d.MonitorProfileSetup = kept;
        }, MonitorText.DeleteQuestion(setup.Name, profile));
    }

    /// <summary><c>/monitors profile [&lt;setup&gt;|none]</c>: bare, what is set; else it sets the setting and changes no monitor.</summary>
    public static MonitorSetupEdit Profile(string? name, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (name is null)
        {
            return new MonitorSetupEdit(MonitorText.ProfileSetupNow(effective.MonitorProfileSetup), false);
        }

        if (string.Equals(name, MonitorCommand.NoneWord, StringComparison.OrdinalIgnoreCase))
        {
            return new MonitorSetupEdit(MonitorText.ProfileSetupNow(null), false, d => d.MonitorProfileSetup = null);
        }

        if (string.Equals(name, MonitorCommand.BackWord, StringComparison.OrdinalIgnoreCase))
        {
            return new MonitorSetupEdit(MonitorText.ProfileBackRefused, true);
        }

        return MonitorSetups.Find(effective.MonitorSetups, name) is { } setup
            ? new MonitorSetupEdit(MonitorText.ProfileSetupNow(setup.Name), false, d => d.MonitorProfileSetup = setup.Name)
            : new MonitorSetupEdit(NoSuch(name, effective), true);
    }

    /// <summary>The refusal of a name no setup has, naming the saved ones.</summary>
    public static string NoSuch(string name, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return MonitorText.NoSuchSetup(name, (effective.MonitorSetups ?? []).Select(s => s.Name).ToList());
    }

    /// <summary>
    /// A plan run (<c>use</c>, <c>back</c>, <c>undo</c>, the profile setup at a load): nothing to do says so; a plan that leaves no screen asks
    /// <paramref name="confirm"/> first (null asks nothing: headless, <c>back</c>), and a no is <see cref="MonitorText.SetupNotApplied"/>; with
    /// <paramref name="recordUndo"/> the monitors as <paramref name="state"/> has them become the undo record. One line, an error line only when
    /// every step was refused. <paramref name="undoUsed"/> (<see cref="PlanFor"/>'s record for an <c>undo</c>) is taken just before the steps run
    /// (2026-12-03, the review's #3), so a no keeps it for another try.
    /// </summary>
    public static async Task<(string Line, bool Failed, bool Ran)> RunAsync(MonitorActions actions, string name, MonitorSetupPlan plan, MonitorState state, MonitorWords words,
        bool recordUndo, bool back, Func<string, CancellationToken, Task<bool>>? confirm, CancellationToken cancellationToken, MonitorSetup? undoUsed = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Steps.Count == 0)
        {
            return back
                ? (plan.Missing.Count == 0 ? MonitorText.AllShowThisPc : MonitorText.SetupApplied(name, [], [], plan.Missing), false, false)
                : (plan.Missing.Count == 0 ? MonitorText.AlreadyShowing(name) : MonitorText.SetupApplied(name, [], plan.Missing), false, false);
        }

        if (plan.LeavesNoScreen && confirm is not null && !await confirm(MonitorText.SetupLeavesNoScreen(name), cancellationToken).ConfigureAwait(false))
        {
            return (MonitorText.SetupNotApplied(name), false, false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (undoUsed is not null && !actions.TakeUndo(undoUsed))
        {
            return (MonitorText.NothingToUndo, true, false);   // another setup ran since the plan: its own record stands
        }

        var undo = recordUndo ? MonitorSetups.Capture(state, words, MonitorText.UndoName).Setup : null;
        var outcomes = await actions.ApplySetupAsync(plan, words, undo, cancellationToken).ConfigureAwait(false);
        var said = outcomes.Where(o => o.Kind != MonitorOutcomeKind.Unchanged).Select(o => o.Text).ToList();
        string line = back ? MonitorText.SetupApplied(name, said, [], plan.Missing) : MonitorText.SetupApplied(name, said, plan.Missing);
        return (line, outcomes.Count > 0 && outcomes.All(o => o.Failed), true);
    }

    /// <summary>
    /// The plan and its name for a <c>use</c>, <c>back</c> or <c>undo</c> line over <paramref name="state"/>, or the refusal; <c>undo</c> reads the
    /// record without taking it (2026-12-03, the review's #3) and returns it as <c>Undo</c>, for <see cref="RunAsync"/> to take as it applies.
    /// </summary>
    public static (string Name, MonitorSetupPlan? Plan, bool Back, string? Error, MonitorSetup? Undo) PlanFor(MonitorArgs line, AppSettingsData effective, MonitorActions actions, MonitorState state, MonitorWords words)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(actions);
        switch (line.Verb)
        {
            case MonitorVerb.Back:
                return (MonitorCommand.BackWord, MonitorSetups.Back(state, words), true, null, null);
            case MonitorVerb.Undo:
                return actions.UndoRecord is { } undo ? (MonitorText.UndoName, MonitorSetups.Steps(undo, state, words), false, null, undo) : ("", null, false, MonitorText.NothingToUndo, null);
            default:
                string typed = line.Setup ?? "";
                if (string.Equals(typed, MonitorCommand.NoneWord, StringComparison.OrdinalIgnoreCase))
                {
                    return ("", null, false, MonitorText.UseNoneRefused, null);
                }

                return MonitorSetups.Find(effective.MonitorSetups, typed) is { } setup
                    ? (setup.Name, MonitorSetups.Steps(setup, state, words), false, null, null)
                    : ("", null, false, NoSuch(typed, effective), null);
        }
    }
}
