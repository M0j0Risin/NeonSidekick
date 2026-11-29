using NeonSidekick.Bench;
using NeonSidekick.UI;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── Deleting saved bench runs (2026-11-28, Item #8 of the /usage cleanup, the user's ask) ─────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    // The Bench tab's last build (its stops and what each stands for), and where its cursor comes back to after a delete's question: the
    // stop's own target (a No keeps it), else its index (the row that took a deleted one's place, clamped to the last).
    private UsageText.BenchLayoutResult? _benchLayout;
    private UsageText.BenchStop? _usageReturnKey;
    private int _usageReturnIndex = -1;

    /// <summary>
    /// Whether <c>/bench</c> is running a test now (2026-11-28, pass 6 of the gap review): the run appends to the same <c>tests.json</c>, and
    /// each caller makes its own <see cref="BenchHistory"/>, so its lock doesn't serialize a run against a delete; the Bench tab's Del, Backspace
    /// and <see cref="UsageText.BenchDeleteAllButton"/> refuse while it's set. The typed <c>/bench forget</c> needs no check: under a run it is
    /// deferred to the run's end, as every <c>/bench</c> form is.
    /// </summary>
    private volatile bool _benchRunning;

    /// <summary>The Bench tab's content, its stops kept for the keys (the pane reads <see cref="InfoTab.Stops"/> after this build).</summary>
    private IRenderable UsageBenchTab()
    {
        int width = Math.Max(1, _pane.Profile.Width);
        var layout = UsageText.BenchLayout(_sessions.ModelStats(), BenchRuns(), BenchCurrent(), _effective().SessionLogging, UsageBodyWidth(),
            r => ScreenPane.RenderLines(r, _pane, width).Count, _private.IsPrivate);
        _benchLayout = layout;
        return layout.Content;
    }

    /// <summary>The Bench stop the cursor starts on: the stop a question left from (its target, else its index, clamped), else the first grid row.</summary>
    private int UsageBenchInitialStop()
    {
        var targets = _benchLayout?.Targets ?? [];
        if (targets.Count == 0)
        {
            return 0;
        }

        if (_usageReturnKey is { } key && targets.ToList().IndexOf(key) is int at and >= 0)
        {
            return at;
        }

        return _usageReturnIndex >= 0 ? Math.Clamp(_usageReturnIndex, 0, targets.Count - 1) : 0;
    }

    /// <summary>A Bench stop's key: Del (or Backspace with no find typed) closes the pane for the delete's question, refused while a run goes.</summary>
    private Task<InfoStopResult> UsageBenchStopKeyAsync(int stop, InfoStopKey key, ReplyRun reply)
    {
        if (key != InfoStopKey.Delete)
        {
            return Task.FromResult(InfoStopResult.Stay);
        }

        if (_benchRunning)
        {
            new UsageStatusSink(UsageSink(reply), _info).Notice(BenchText.NotWhileRunning);
            return Task.FromResult(InfoStopResult.Stay);
        }

        return Task.FromResult(InfoStopResult.Close);
    }

    /// <summary>
    /// The Bench tab's <see cref="UsageText.BenchDeleteAllButton"/> (2026-11-28): drawn while runs are saved, Shift+Del or a click closes the pane for
    /// the delete-all question; refused while a run goes. The cursor's stop is kept to come back to.
    /// </summary>
    private InfoButton UsageBenchDeleteAllButton(ReplyRun reply) => new(
        UsageText.BenchDeleteAllButton,
        new InfoKey(null, ConsoleKey.Delete, ConsoleModifiers.Shift),
        () => _benchLayout is { } layout ? layout.Targets.Count > 0 : BenchRuns().Count > 0,
        stop =>
        {
            if (_benchRunning)
            {
                new UsageStatusSink(UsageSink(reply), _info).Notice(BenchText.NotWhileRunning);
                return InfoStopResult.Stay;
            }

            _usageReturnKey = null;
            _usageReturnIndex = stop;
            return InfoStopResult.Close;
        });

    /// <summary>
    /// The delete a Bench stop (or the delete-all button, <paramref name="stop"/> -1) closed the pane for (2026-11-28): the app's yes/no, cursor on
    /// No, then the runs deleted on a yes and one line through the visit's sink (posted under a reply, never written into it); a failed write
    /// to the status line too, the file as it was. A grid row deletes every run of that model and level, older ones too.
    /// </summary>
    private async Task UsageBenchDeleteAsync(int stop, ReplyRun reply, CancellationToken cancellationToken)
    {
        var lines = UsageSink(reply);
        var targets = _benchLayout?.Targets ?? [];
        var target = stop >= 0 && stop < targets.Count ? targets[stop] : null;
        if (target is not null)
        {
            _usageReturnKey = target;
            _usageReturnIndex = stop;
        }

        var history = new BenchHistory(_settings.ProfileDirectory);
        var runs = history.Runs();
        string question;
        Func<BenchRun, bool> match;
        if (target is null)
        {
            if (runs.Count == 0)
            {
                return;
            }

            question = BenchText.DeleteAllQuestion(runs.Count);
            match = _ => true;
        }
        else if (target.At is not null)
        {
            if (runs.FirstOrDefault(target.Matches) is not { } run)
            {
                return;
            }

            question = BenchText.DeleteRunQuestion(run);
            match = target.Matches;
        }
        else
        {
            int count = runs.Count(target.Matches);
            if (count == 0)
            {
                return;
            }

            question = BenchText.DeleteRowQuestion(count, target.Model, target.Level);
            match = target.Matches;
        }

        if (!await ConfirmAsync(question, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (_benchRunning)
        {
            // A run began while the question was up.
            new UsageStatusSink(lines, _info).Notice(BenchText.NotWhileRunning);
            return;
        }

        int? removed = history.Remove(match, out string? error);
        if (removed is not { } n)
        {
            new UsageStatusSink(lines, _info).Error(BenchText.DeleteFailed(error));
            return;
        }

        if (n > 0)
        {
            lines.Notice(BenchText.Deleted(n, all: target is null));
        }
    }

    /// <summary>
    /// <c>/bench forget all|last|&lt;model&gt; [&lt;level&gt;]</c> at the screen (2026-11-28, Item #8): the runs it picks (<see cref="BenchText.ForgetMatches"/>)
    /// deleted after the app's yes/no (on the page too for a command from it), then one line; a miss or nothing saved is an error and changes
    /// nothing. Bare, the forms.
    /// </summary>
    private async Task BenchForgetAsync(string words, CancellationToken cancellationToken)
    {
        if (words.Length == 0)
        {
            _transcript.Notice(BenchText.ForgetHelp);
            return;
        }

        var history = new BenchHistory(_settings.ProfileDirectory);
        var runs = history.Runs();
        if (runs.Count == 0)
        {
            _transcript.Error(BenchText.NoneSaved);
            return;
        }

        var picked = BenchText.ForgetMatches(words, runs);
        if (picked.Count == 0)
        {
            _transcript.Error(BenchText.NoneMatch(words));
            return;
        }

        if (!await ConfirmAsync(BenchText.ForgetQuestion(words, picked), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        int? removed = history.Remove(BenchText.Picks(picked), out string? error);
        if (removed is not { } n)
        {
            _transcript.Error(BenchText.DeleteFailed(error));
            return;
        }

        _transcript.Notice(BenchText.Deleted(n, all: BenchText.IsForgetAll(words)));
    }

    /// <summary>
    /// <c>/bench</c>'s argument list after <c>forget </c> (2026-11-28, Item #8): <c>all</c>, <c>last</c> and the saved runs' models (distinct,
    /// ignoring case); after a model, the levels its runs were saved at (<c>-</c> for none). Nothing past that.
    /// </summary>
    internal static IReadOnlyList<CompletionItem> BenchForgetChoices(string argText, IReadOnlyList<BenchRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        int first = argText.IndexOf(' ', StringComparison.Ordinal);
        if (first < 0)
        {
            return [];
        }

        string prefix = argText[..(first + 1)];
        string rest = argText[prefix.Length..];
        int space = rest.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            var items = new List<CompletionItem>
            {
                new(prefix + BenchText.ForgetAllWord, BenchText.ForgetAllNote),
                new(prefix + BenchText.ForgetLastWord, BenchText.ForgetLastNote),
            };
            items.AddRange(runs.GroupBy(r => r.Model, StringComparer.OrdinalIgnoreCase)
                .Select(g => new CompletionItem(prefix + g.Key, BenchText.SavedRunsNote(g.Count()))));
            return MentionCompleter.Matches(items, argText);
        }

        string model = rest[..space];
        if (rest[(space + 1)..].Contains(' ', StringComparison.Ordinal))
        {
            return [];
        }

        string head = prefix + model + " ";
        var levels = runs.Where(r => r.Model.Equals(model, StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.Reasoning ?? BenchText.NoLevelWord, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CompletionItem(head + g.Key, g.Key == BenchText.NoLevelWord ? BenchText.NoLevelNote : BenchText.SavedRunsNote(g.Count())))
            .ToList();
        return MentionCompleter.Matches(levels, argText);
    }
}
