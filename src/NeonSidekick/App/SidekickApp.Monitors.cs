using NeonSidekick.Monitors;

namespace NeonSidekick.App;

// ── Headless /monitors (2026-10-23, the monitors plan) ─────────────────────

public sealed partial class SidekickApp
{
    /// <summary>
    /// Headless's <c>/monitors</c>: <c>list</c> and every change (the user's own line), run over the bare system through <see cref="MonitorActions"/>
    /// (no board, no clock) and unasked — headless has no yes/no of its own, and its user is on a pipe or SSH, not looking at that screen. Bare
    /// <c>/monitors</c> and <c>/monitors &lt;n&gt;</c> answer <see cref="MonitorText.NeedsScreen"/>; no monitor system, <see cref="MonitorText.NoneHere"/>.
    /// <c>&lt;n&gt; pc …</c> (later on 2026-10-23) saves this PC's input through <paramref name="update"/>, the settings' own <c>Update</c>.
    /// </summary>
    internal static async Task<(IReadOnlyList<string> Lines, bool Failed)> MonitorLinesAsync(MonitorActions? actions, Settings.AppSettingsData effective, string args,
        Action<Action<Settings.AppSettingsData>> update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (actions is null)
        {
            return ([MonitorText.NoneHere], true);
        }

        if (MonitorCommand.Parse(args) is not { } line)
        {
            return ([MonitorText.Usage], true);
        }

        if (line.Verb is MonitorVerb.Pane or MonitorVerb.Show)
        {
            return ([MonitorText.NeedsScreen], true);
        }

        try
        {
            if (line.Verb == MonitorVerb.List)
            {
                var all = await actions.ReadAllAsync(cancellationToken).ConfigureAwait(false);
                var listWords = MonitorsMenu.WordsFor(effective, all.Topology);
                return ([.. MonitorText.ListLines(all, listWords), .. MonitorSetups.Table(effective.MonitorSetups, all, listWords, effective.MonitorProfileSetup, MonitorSetupRun.PlainWidth)], false);
            }

            // The saved setups (2026-11-30): as the screen runs them, asking nothing (headless never does); undo uses this run's one actions' record.
            if (line.Verb is MonitorVerb.Rename or MonitorVerb.Delete or MonitorVerb.Profile)
            {
                var edit = line.Verb switch
                {
                    MonitorVerb.Rename => MonitorSetupRun.Rename(line.Setup!, line.NewName!, effective),
                    MonitorVerb.Delete => MonitorSetupRun.Delete(line.Setup!, effective),
                    _ => MonitorSetupRun.Profile(line.Setup, effective),
                };
                if (edit.Apply is { } apply)
                {
                    update(apply);
                }

                return ([edit.Line], edit.Failed);
            }

            if (line.Verb is MonitorVerb.Use or MonitorVerb.Back or MonitorVerb.Save or MonitorVerb.Undo)
            {
                var read = await actions.ReadAllAsync(cancellationToken).ConfigureAwait(false);
                var setupWords = MonitorsMenu.WordsFor(effective, read.Topology);
                if (line.Verb == MonitorVerb.Save)
                {
                    var saved = MonitorSetupRun.Save(line.Setup!, effective, read, setupWords);
                    if (saved.Apply is { } apply)
                    {
                        update(apply);
                    }

                    return ([saved.Line], saved.Failed);
                }

                if (line.Verb == MonitorVerb.Use && line.Setup is null)
                {
                    return (MonitorSetups.Table(effective.MonitorSetups, read, setupWords, effective.MonitorProfileSetup, MonitorSetupRun.PlainWidth), false);
                }

                var (name, plan, back, refusal, undo) = MonitorSetupRun.PlanFor(line, effective, actions, read, setupWords);
                if (plan is null)
                {
                    return ([refusal!], true);
                }

                var (said, failed, _) = await MonitorSetupRun.RunAsync(actions, name, plan, read, setupWords, recordUndo: line.Verb != MonitorVerb.Undo, back, null, cancellationToken, undo).ConfigureAwait(false);
                return ([said], failed);
            }

            var snapshot = await actions.QueryAsync(cancellationToken).ConfigureAwait(false);
            var words = MonitorsMenu.WordsFor(effective, snapshot);
            MonitorInfo? monitor = null;
            if (line.Monitor is { } typed && (monitor = MonitorCommand.Find(snapshot, typed, out string? error)) is null)
            {
                return ([error!], true);
            }

            // Only what the verb needs is read (2026-10-27, the review): input and pc the typed monitor's inputs, a layout the topology alone
            // (headless never asks the warning that reads the rest).
            bool reads = line.Verb is MonitorVerb.Input or MonitorVerb.Pc;
            var state = await actions.ReadAllAsync(snapshot, m => reads && m.Target == monitor?.Target, cancellationToken).ConfigureAwait(false);

            if (line.Verb == MonitorVerb.Pc)
            {
                var pc = await MonitorPc.RunAsync(actions, state, monitor!, words, line.Input, cancellationToken).ConfigureAwait(false);
                if (pc.Save is { } save)
                {
                    update(d => d.MonitorPcInputs = save(d.MonitorPcInputs));
                }

                return (pc.Lines, pc.Failed);
            }

            MonitorChange change;
            if (line.Verb == MonitorVerb.Input)
            {
                var inputs = state.InputsOf(monitor!);
                var rows = words.Rows(monitor!, inputs.Offered, inputs.Current, null, all: true);
                var shown = rows.Where(r => !r.Hidden).Select(r => r.Words).ToList();
                if (line.Input is not { } input)
                {
                    return ([MonitorText.InputUsage(MonitorCommand.Spelled(monitor!), shown)], true);
                }

                if (MonitorWords.Resolve(rows, input) is not { } code)
                {
                    return ([MonitorText.UnknownInput(monitor!.Label, input, shown)], true);
                }

                change = state.SwitchTo(monitor!, code, words);
            }
            else
            {
                change = MonitorChange.Arrange(line.Verb switch
                {
                    MonitorVerb.Only => MonitorLayout.Only,
                    MonitorVerb.Primary => MonitorLayout.Primary,
                    MonitorVerb.Duplicate => MonitorLayout.Duplicate,
                    _ => MonitorLayout.Extend,
                }, monitor);
            }

            var outcome = await actions.ApplyAsync(change, words, cancellationToken).ConfigureAwait(false);
            return ([outcome.Text], outcome.Failed);
        }
        catch (MonitorException e)
        {
            return ([e.Message], true);
        }
    }
}
