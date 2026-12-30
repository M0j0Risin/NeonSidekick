using NeonSidekick.Bench;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Anthropic;

namespace NeonSidekick.App;

// ── /bench (2026-09-28) ────────────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// <c>/bench</c> (2026-09-28, the user's ask: LLMTester's tests run from here): a bare <c>/bench</c> lists the tests with
    /// each one's latest verdict against the connected model; anything else names the tests to run (<c>/bench history</c> went on
    /// 2026-11-27, the user's ask: <c>/usage bench</c> opens the same tab) (<see cref="BenchCatalog.Resolve"/>). A run goes test by test under a spinner whose label counts them,
    /// ESC stopping it the way it stops a compact; with the pane each test's line lands as it finishes, without it (the
    /// spinner owning the screen) they are written after. Then the table, and the run is saved in the profile's
    /// <c>tests.json</c> — a stopped one too, with what finished. Nothing enters the conversation.
    /// <para>A run starts from a clean slate (2026-09-30, the user's ask): <c>/clear</c>'s act first (<see cref="ClearAndRefresh"/>), so
    /// the screen is the banner, the conversation and its session are forgotten, and the hint row's usage figures go. Under the run
    /// the row and the glyphs are what they are under a reply (2026-09-30, the user's ask; a line waited for the run's end until then,
    /// and a glyph's word was dropped): a line goes through the mid-turn policy (<see cref="OnMidTurnLineAsync"/>). A pane
    /// (<c>/settings</c>, <c>/usage</c>, a toolbar glyph) opens over the run, a quick act runs at its end
    /// (<see cref="EndTurnAsync"/>), <c>/clear</c>, <c>/new</c> or <c>/exit</c> stops it as ESC does, and a message is queued.</para>
    /// <para>Since 2026-11-29 (the user's asks and picks) the screen reads as three blocks: a heading under the banner (the banner's twin: the
    /// model, level, test count and window, a line per group with the sized groups' prompt sizes), the results in aligned columns with their
    /// marks in the Bench grid's colors, then the table (tests hanging under their group, the Verdict marks colored), the run facts with the
    /// whole-run figures, and, once saved, the newest runs with this one in the accent and <see cref="BenchText.SeeResults"/>.</para>
    /// </summary>
    private async Task HandleBenchAsync(string args, CancellationToken cancellationToken)
    {
        var history = new BenchHistory(_settings.ProfileDirectory);
        if (args.Length == 0)
        {
            // At the level the next run would use (2026-11-27); with no assistant (an idle-unloaded model still shown) every level, as before.
            string? model = _session.ShownModelId;
            string? level = _session.Assistant is { } shown ? BenchText.ReasoningWord(shown.Reasoning) : null;
            var latest = model is null ? new Dictionary<string, (BenchResult, DateTimeOffset)>()
                : level is null ? history.Latest(model) : history.Latest(model, level);
            WriteMarkdownReply(BenchText.Listing(latest, model, level));
            return;
        }

        if (BenchText.IsHistoryWord(args))
        {
            _transcript.Error(BenchText.HistoryGone);
            return;
        }

        if (BenchText.IsForgetWord(args))
        {
            await BenchForgetAsync(BenchText.ForgetRest(args), cancellationToken).ConfigureAwait(false);   // 2026-11-28, Item #8
            return;
        }

        if (BenchText.IsExportWord(args))
        {
            // 2026-12-29: read and written here, at the idle line; the Bench tab's button works under a run or a reply too.
            var (line, failed) = BenchExport.Run(args, history, _files, _time);
            if (failed)
            {
                _transcript.Error(line);
            }
            else
            {
                _transcript.Notice(line);
            }

            return;
        }

        if (BenchText.IsMissingWord(args))
        {
            await HandleBenchMissingAsync(cancellationToken).ConfigureAwait(false);   // 2026-12-28
            return;
        }

        var tests = BenchCatalog.Resolve(args);
        if (tests.Count == 0)
        {
            _transcript.Error(BenchText.UnknownTest(args));
            return;
        }

        if (!await EnsureLlmAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (_session.Assistant is not { } assistant || _session.Endpoint is not { } endpoint)
        {
            _transcript.Error(NoAssistantError);
            return;
        }

        // The clean slate (2026-09-30): the screen, the conversation, the session and the hint row's figures, as /clear leaves them; a private
        // conversation is cleaned up and stays private, and its Cancel stops the run (2026-11-30). EnsureLlmAsync may already have connected by then,
        // which is harmless.
        if (!await EndPrivateForResetAsync(cancellationToken, ClearAndRefresh).ConfigureAwait(false))
        {
            return;
        }

        var context = new BenchContext(_session.ContextLength?.Tokens) { Unique = BenchContext.NewUnique() };
        string? noResponseFormat = BenchText.NoResponseFormat(endpoint);
        var run = BenchRunner.NewRun(assistant, endpoint, context, _time);
        int idCells = BenchText.IdCells(tests);
        bool live = _pane.Enabled;
        // One blank line between the heading's group lines and the first result (2026-11-29, the user's ask); none when no result lands.
        bool gapped = false;
        void Result(BenchResult result)
        {
            if (!gapped)
            {
                gapped = true;
                _transcript.Blank();
            }

            WriteTestResult(result, idCells);
        }

        // The Bench tab's deletes wait until the run is saved (2026-11-28; 2026-11-29, the review of 48472034's #4 and #48: through the
        // turn's end, whose hand-over may run a pane, and the append, not only the tests): a count, so nothing nested clears the guard.
        Interlocked.Increment(ref _benchRuns);
        try
        {
            using var testCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            using var stop = new CancellationTokenSource();
            using var killScope = BeginKillScope(testCts);
            // The reply's watch (2026-09-30, UnderWatchAsync's shape; StartReplyWatch's since 2026-10-01): a line typed or a glyph's word goes through the mid-turn policy.
            var watcher = StartReplyWatch(testCts, stop.Token, cancellationToken);
            try
            {
                // Before the heading, which says the size it comes to (2026-12-24), and under the watch (2026-12-25, the review's #1: a server that
                // didn't answer held the screen, no key heard). A stopped count answers nothing rather than throw.
                if (BenchRunner.Measures(endpoint, tests, context))
                {
                    await _transcript.WithSpinnerAsync(BenchText.MeasuringLabel, async () =>
                    {
                        await BenchRunner.MeasureAsync(assistant, endpoint, tests, context, testCts.Token).ConfigureAwait(false);
                        return true;
                    }).ConfigureAwait(false);
                }
                else
                {
                    await BenchRunner.MeasureAsync(assistant, endpoint, tests, context, testCts.Token).ConfigureAwait(false);   // notes that nothing can be asked
                }

                testCts.Token.ThrowIfCancellationRequested();
                WriteBenchHeading(run, tests, context);   // the window line's facts are on it since 2026-11-29 (headless keeps the line)
                await _transcript.WithSpinnerAsync(BenchText.Label(1, tests.Count, tests[0]), setLabel => BenchRunner.RunAsync(
                    assistant, tests, context, noResponseFormat, _time,
                    (index, count, test) => setLabel(BenchText.Label(index, count, test)),
                    result =>
                    {
                        run.Results.Add(result);
                        if (live)
                        {
                            Result(result);
                        }
                    },
                    testCts.Token)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (testCts.IsCancellationRequested)
            {
                run.Cancelled = true;
            }
            finally
            {
                stop.Cancel();
                await watcher.ConfigureAwait(false);
                await EndTurnAsync(closePane: testCts.IsCancellationRequested, cancellationToken, run: true).ConfigureAwait(false);
            }

            if (!live)
            {
                foreach (var result in run.Results)
                {
                    Result(result);
                }
            }

            if (run.Cancelled)
            {
                _transcript.Notice(BenchText.Cancelled(run.Results.Count, tests.Count));
            }

            if (run.Results.Count > 0)
            {
                _transcript.Blank();   // the results, then the table (2026-11-29)
                WriteMarkdownReply(BenchText.Summary(run, history.Previous(run)), BenchText.CellMark);   // read before the append, so never this run
                if (!history.Append(run))
                {
                    _transcript.Warning(BenchText.NotSaved);
                }
                else
                {
                    WriteRecentRuns(history.Runs(), run.At);
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref _benchRuns);
        }

        DiagnosticLog.Info(BenchText.LogCategory, $"/bench {args}: {run.Passed}/{run.Counted} passed on {run.Model}{(run.Cancelled ? ", canceled" : "")}.");
        DrainDiagnostics();
    }

    /// <summary>The profile's saved runs, for the Bench tab: parsed again only once the file changed (2026-12-28, with <see cref="BenchHistory.MaxRuns"/> at 1000).</summary>
    private IReadOnlyList<BenchRun> BenchRuns() => BenchCompletionRuns();

    /// <summary>Your setup for the Bench grid's mark: the connected model at the assistant's level; null with no assistant, so no row is guessed.</summary>
    private (string? Model, string Reasoning)? BenchCurrent() =>
        _session.Assistant is { } assistant ? (_session.ShownModelId, BenchText.ReasoningWord(assistant.Reasoning)) : null;

    /// <summary><c>/bench</c>'s argument list: each test by id (its name the note), the three group words, <c>all</c>, <c>missing</c>, <c>export</c> and <c>forget</c>.</summary>
    internal static IReadOnlyList<UI.CompletionItem> BenchChoices() =>
        BenchCatalog.All.Select(t => new UI.CompletionItem(t.Id, t.Name))
            .Concat(BenchCatalog.CategoryWords.Select(g => new UI.CompletionItem(g.Word, BenchText.GroupNote(g.Category))))
            .Append(new UI.CompletionItem(BenchCatalog.AllWord, BenchText.AllNote))
            .Append(new UI.CompletionItem(BenchText.MissingWord, BenchText.MissingNote))   // 2026-12-28
            .Append(new UI.CompletionItem(BenchText.ExportWord, BenchText.ExportNote))   // 2026-12-29
            .Append(new UI.CompletionItem(BenchText.ForgetWord, BenchText.ForgetNote))   // 2026-11-28, Item #8
            .ToList();

    /// <summary>
    /// One finished test (2026-11-29, the user's pick: aligned columns): the mark in the grid's colors, the id padded to <paramref name="idCells"/>,
    /// the reason in one column and, under a fail, what the model answered under it; no notice glyph. The page keeps its kinds (a notice for a
    /// pass or a skip, a warning for a fail, an error for an error) and <see cref="BenchText.ResultLine"/>'s text.
    /// </summary>
    private void WriteTestResult(BenchResult result, int idCells)
    {
        var kind = result.Verdict switch
        {
            BenchVerdict.Fail => WebUi.FeedKind.Warning,
            BenchVerdict.Error => WebUi.FeedKind.Error,
            _ => WebUi.FeedKind.Notice,
        };
        _transcript.MarkupLine(BenchText.ResultMarkupAt(result, idCells), kind, BenchText.ResultLine(result));
        if (BenchText.AnswerMarkupAt(result, idCells) is { } answer)
        {
            _transcript.MarkupLine(answer, WebUi.FeedKind.Notice, BenchText.AnswerLine(result)!);
        }
    }

    /// <summary>
    /// The run's heading (2026-11-29, the user's pick of three mocks: the banner's twin): the title line and the rule, then a line per group
    /// in the run. The model and level are the run's, as its facts and saved record show them.
    /// </summary>
    private void WriteBenchHeading(BenchRun run, IReadOnlyList<BenchTest> tests, BenchContext context)
    {
        using (_pane.Batch())
        {
            string? kv = EmbeddedKvWord();   // the embedded server's cache precision before the window (2026-12-04, the user's ask)
            _transcript.Heading(BenchText.HeadingAt(run.Model, run.Reasoning, tests.Count, run.ContextWindow, kv),
                BenchText.HeadingPlain(run.Model, run.Reasoning, tests.Count, run.ContextWindow, kv));
            var groups = BenchText.GroupLines(context, tests);
            for (int i = 0; i < groups.Count; i++)
            {
                _transcript.MarkupLine(BenchText.GroupLineAt(groups, i), WebUi.FeedKind.Notice, BenchText.GroupLinePlain(groups[i]));
            }
        }
    }

    /// <summary>
    /// Under a saved run's facts (2026-11-29, the user's ask and compromise): <see cref="BenchText.RecentRunsHeading"/>, the dim heading row
    /// over the four figures (2026-12-06, the user's pick; none at a width that leaves them out), the newest runs in the Bench tab's columns
    /// with this one in the accent, a blank line, then <see cref="BenchText.SeeResults"/>. The reply's own blank line sets it off. The heading
    /// row is drawn with the first run's row (2026-12-07, review #13): a line of its own drew an empty row where the width leaves it out.
    /// </summary>
    private void WriteRecentRuns(IReadOnlyList<BenchRun> runs, DateTimeOffset at)
    {
        string margin = BenchText.Margin;
        int marginCells = UI.TextCells.Width(margin);
        var bold = new Spectre.Console.Style(UI.Theme.Body.Foreground, decoration: Spectre.Console.Decoration.Bold);
        _transcript.MarkupLine(_ => margin + UI.Theme.StyleMarkup(bold, BenchText.RecentRunsHeading), WebUi.FeedKind.Notice, BenchText.RecentRunsHeading);
        var dim = UI.Theme.DimText;
        string? wide = UsageText.RecentHeading(runs, int.MaxValue / 2);
        var plain = UsageText.RecentLines(runs, int.MaxValue / 2, at);
        for (int i = 0; i < plain.Count; i++)
        {
            int row = i;
            string Line(int width)
            {
                int room = Math.Max(1, width - marginCells);
                string line = margin + UsageText.RecentLines(runs, room, at)[row].Markup;
                return row == 0 && UsageText.RecentHeading(runs, room) is { } head ? margin + UI.Theme.StyleMarkup(dim, head) + "\n" + line : line;
            }

            _transcript.MarkupLine(Line, WebUi.FeedKind.Notice, row == 0 && wide is not null ? wide + "\n" + plain[row].Plain : plain[row].Plain);
        }

        _transcript.Blank();
        _transcript.MarkupLine(_ => margin + UI.Theme.StyleMarkup(dim, BenchText.SeeResults), WebUi.FeedKind.Notice, BenchText.SeeResults);
    }

    /// <summary>
    /// Markdown written as a reply is, styled per <c>Interface › Show markdown</c> (the <c>/echo</c> path): <c>/bench</c>'s tables. Never spoken, never
    /// in the history. <paramref name="cellMark"/> (2026-11-29) colors a table cell's first glyph, the run table's Verdict marks.
    /// </summary>
    private void WriteMarkdownReply(string markdown, Func<string, Spectre.Console.Style?>? cellMark = null)
    {
        var effective = _effective();
        _transcript.BeginAssistant(StyledReply(effective.TranscriptMarkdown, _pane.Enabled), UI.TranscriptRenderer.GlyphFor(effective.ModelAvatar, effective.UserAvatar), cellMark);
        _transcript.AppendDelta(markdown);
        _transcript.EndAssistant();
    }
}
