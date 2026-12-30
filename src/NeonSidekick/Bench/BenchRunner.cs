using NeonSidekick.Llm;

namespace NeonSidekick.Bench;

/// <summary>
/// Runs <c>/bench</c>'s tests one after the other over the connected <see cref="Assistant"/> (2026-09-28). Each is one
/// <see cref="Assistant.RequestAsync"/>: the test's own messages (not the conversation, not the system prompt), no tools,
/// the profile's reasoning and sampling as the chat's (the user's call), the test's <c>response_format</c>. The history is
/// never touched, and the reply is never shown or spoken — only the verdict. A transport failure (a context-length 400, a
/// timeout) is the test's <see cref="BenchVerdict.Error"/> with the assistant's explanation, as LLMTester's run makes it;
/// cancellation propagates, the results so far having gone through <c>onDone</c>.
/// </summary>
public static class BenchRunner
{
    /// <summary>
    /// A run about to start over <paramref name="assistant"/> at <paramref name="endpoint"/>: its time, the model and server,
    /// the window the long-context tests are sized to, and the reasoning and sampling every request of it carries (2026-09-28, the user's
    /// ask). The reasoning level is what <c>/usage bench</c>'s grid compares by; the sampling shows in the run's own facts at its end
    /// (<see cref="BenchText.RunFacts"/>), not in the grid (2026-11-28, the a9235f1e review's #37). Results are added as tests finish.
    /// </summary>
    public static BenchRun NewRun(Assistant assistant, LlmEndpoint endpoint, BenchContext context, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(time);
        return new BenchRun
        {
            At = time.GetUtcNow(),
            Model = endpoint.ModelId,
            Server = endpoint.BaseUrl.ToString(),
            ContextWindow = context.ContextWindowTokens,
            Reasoning = BenchText.ReasoningWord(assistant.Reasoning),
            Sampling = BenchText.SamplingWords(assistant.Sampling),
            Levels = assistant.ReasoningChoices?.ByLevel.ToList(),
        };
    }

    /// <summary>Whether <see cref="MeasureAsync"/> has the server to ask (2026-12-25): a run with the saturation test and a known window, not over Claude Code.</summary>
    public static bool Measures(LlmEndpoint endpoint, IReadOnlyList<BenchTest> tests, BenchContext context)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(context);
        return context.ContextWindowTokens is not null && tests.Any(t => t.Category == BenchCategory.WindowCapacity) && !Claude.ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl);
    }

    /// <summary>
    /// Asks the server's own tokenizer what a filler paragraph costs (2026-12-24, the user's call: size the saturation prompt before it is sent, not
    /// after a refusal), before the heading says the size. Only for a run with the saturation test and a known window; nothing is generated. With no
    /// tokenizer to ask, <see cref="BenchContext.After"/> or a short request finds it later. Claude Code can't be measured either way.
    /// </summary>
    public static async Task MeasureAsync(Assistant assistant, LlmEndpoint endpoint, IReadOnlyList<BenchTest> tests, BenchContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(context);
        if (context.ContextWindowTokens is null || !tests.Any(t => t.Category == BenchCategory.WindowCapacity))
        {
            return;
        }

        if (Claude.ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            context.NotMeasurable();
            return;
        }

        string filler = string.Concat(Enumerable.Repeat(Haystack.FillerParagraph + "\n", ContextBudget.MeasuredUnits));
        if (await assistant.CountTokensAsync(filler, cancellationToken).ConfigureAwait(false) is { } counted)
        {
            context.Measured(counted / (double)ContextBudget.MeasuredUnits, "the server's tokenizer");
        }
    }

    /// <summary>
    /// Runs <paramref name="tests"/> in order: <paramref name="onStart"/> before each (1-based index, count, test),
    /// <paramref name="onDone"/> after. <paramref name="noResponseFormat"/>, the server that takes no JSON schema
    /// (<see cref="BenchText.NoResponseFormat"/>), skips the tests that need <c>response_format</c>; null runs them.
    /// <paramref name="answers"/> (2026-12-28, <c>/bench missing</c>) is asked after an error, which a lost connection reads as too: false means the server
    /// is gone, so the run ends there and that error is no result. <paramref name="lost"/> (2026-12-30) is told the test's place in the list and that error;
    /// <paramref name="from"/> is where in the list a caller that connected again goes on, the numbers still the whole list's.
    /// </summary>
    public static async Task<IReadOnlyList<BenchResult>> RunAsync(
        Assistant assistant,
        IReadOnlyList<BenchTest> tests,
        BenchContext context,
        string? noResponseFormat,
        TimeProvider time,
        Action<int, int, BenchTest>? onStart,
        Action<BenchResult>? onDone,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<bool>>? answers = null,
        int from = 0,
        Action<int, BenchResult>? lost = null)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(time);
        var results = new List<BenchResult>(tests.Count);
        for (int i = from; i < tests.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onStart?.Invoke(i + 1, tests.Count, tests[i]);
            var result = await RunOneAsync(assistant, tests[i], context, noResponseFormat, time, cancellationToken).ConfigureAwait(false);
            if (result.Verdict == BenchVerdict.Error && answers is not null && !await answers(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                lost?.Invoke(i, result);
                break;
            }

            context.After(result);
            results.Add(result);
            onDone?.Invoke(result);
        }

        return results;
    }

    /// <summary>
    /// The short request that measures a paragraph's cost (2026-12-24), for a saturation test run alone on a server with no tokenizer to ask: its own
    /// prompt at <see cref="ContextBudget.MinUnits"/> paragraphs, whose prompt count gives the cost. Not a result. Skipped where a count says nothing
    /// (<see cref="BenchContext.Measurable"/>) and where it would take over half the window. A failure leaves the guess.
    /// </summary>
    private static async Task MeasureByReplyAsync(Assistant assistant, BenchContext context, int window, CancellationToken cancellationToken)
    {
        if (!context.Measurable || context.TokensPerUnit is not null || ContextBudget.SaturationPromptEstimate(ContextBudget.MinUnits) > window / 2)
        {
            return;
        }

        var request = SaturationTest.Request(ContextBudget.MinUnits, context.Opening("measure"));
        try
        {
            var response = await assistant.RequestAsync(request.Messages, [], assistant.Reasoning, cancellationToken).ConfigureAwait(false);
            if (response.Usage?.Input is > 0 and { } counted)
            {
                context.Measured(ContextBudget.CostFrom(request, ContextBudget.MinUnits, counted), "a short request's prompt count");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Diagnostics.DiagnosticLog.Debug(BenchText.LogCategory, "The short request that measures the filler failed: " + assistant.ExplainFailure(ex));
        }
    }

    /// <summary>
    /// Whether a refused saturation prompt is to be sized again from the count the refusal named (2026-12-24): the server counted more than the window
    /// it is known to have, so the guess was wrong and not the window. Never when the count fits the window or the named limit is under it, which is what
    /// the test looks for, nor when the new size wouldn't be smaller.
    /// </summary>
    private static bool Resized(Exception failure, BenchRequest request, BenchContext context, int window)
    {
        if (ContextOverflowMatch.From(failure) is not { Sent: { } sent } over || sent <= window || over.Limit < window)
        {
            return false;
        }

        int units = context.SaturationUnits;
        double? before = context.TokensPerUnit;
        double cost = ContextBudget.CostFrom(request, units, sent);
        if (ContextBudget.SaturationUnits(window, cost) >= units || cost <= (before ?? 0))
        {
            return false;
        }

        context.Measured(cost, "the refused prompt's count");
        return true;
    }

    /// <summary>
    /// One test: skipped, asked and judged, or the request's failure as an error. The saturation test finds what a paragraph costs first when nothing has
    /// (<see cref="MeasureByReplyAsync"/>) and is asked once more when the refusal's own count says it was oversized (<see cref="Resized"/>), both since
    /// 2026-12-24; the seconds are the accepted request's alone.
    /// </summary>
    public static async Task<BenchResult> RunOneAsync(Assistant assistant, BenchTest test, BenchContext context, string? noResponseFormat, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(time);
        if (noResponseFormat is not null && test.NeedsResponseFormat)
        {
            return new BenchResult { Test = test.Id, Verdict = BenchVerdict.Skipped, Reason = BenchText.Skipped(noResponseFormat) };
        }

        // No window, no window to fill (2026-11-27): the fallback-sized prompt passed, claiming a full window it never tried.
        if (test.Category == BenchCategory.WindowCapacity && context.ContextWindowTokens is null)
        {
            return new BenchResult { Test = test.Id, Verdict = BenchVerdict.Skipped, Reason = BenchText.SaturationNoWindow };
        }

        int? saturated = test.Category == BenchCategory.WindowCapacity ? context.ContextWindowTokens : null;
        if (saturated is { } known)
        {
            await MeasureByReplyAsync(assistant, context, known, cancellationToken).ConfigureAwait(false);
        }

        bool resized = false;
        long started;
        Assistant.SideResponse response;
        while (true)
        {
            var request = test.BuildRequest(context);
            started = time.GetTimestamp();
            try
            {
                response = await assistant.RequestAsync(request.Messages, [], assistant.Reasoning, cancellationToken, request.Format).ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (!resized && saturated is { } window && Resized(ex, request, context, window))
            {
                resized = true;
            }
            catch (Exception ex)
            {
                return new BenchResult
                {
                    Test = test.Id,
                    Verdict = BenchVerdict.Error,
                    Reason = assistant.ExplainFailure(ex),
                    Seconds = time.GetElapsedTime(started).TotalSeconds,
                };
            }
        }

        double seconds = time.GetElapsedTime(started).TotalSeconds;
        var judgement = test.Judge(response.Text, context);
        if (judgement.Verdict == BenchVerdict.Fail && BenchRefusal.Reads(response.Text))
        {
            judgement = BenchJudgement.Fail(BenchText.Refused);
        }

        var usage = response.Usage;
        return new BenchResult
        {
            Test = test.Id,
            Verdict = judgement.Verdict,
            Reason = test.Reason(judgement, usage?.Input, context),
            Answer = response.Text,
            Seconds = seconds,
            PromptTokens = usage?.Input,
            CompletionTokens = usage?.Output,
            ReasoningTokens = usage?.Reasoning,
            ReasoningEstimated = usage?.ReasoningEstimated ?? false,
            TokensPerSecond = usage?.TokensPerSecond,
        };
    }
}
