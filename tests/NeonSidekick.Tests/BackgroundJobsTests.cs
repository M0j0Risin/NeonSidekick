using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using Xunit;

namespace NeonSidekick.Tests;

/// <summary>The jobs behind the input line (2026-09-29): the grace, the slot, the drain, the supersede, the strip.</summary>
public sealed class BackgroundJobsTests
{
    private readonly ManualTimeProvider _time = new();
    private int _signals;

    private BackgroundJobs Jobs() => new(() => Interlocked.Increment(ref _signals), _time);

    /// <summary>A task that ends when the test says, and whose phase it can drive.</summary>
    private sealed class Held
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<string>? Phase { get; private set; }

        public Task Work(Action<string> phase, CancellationToken token)
        {
            Phase = phase;
            return Done.Task.WaitAsync(token);
        }
    }

    /// <summary>Starts <paramref name="work"/> and moves the clock past the grace, so it goes behind the line.</summary>
    private async Task<bool> StartBehindAsync(BackgroundJobs jobs, BackgroundJobKind kind, Func<Action<string>, CancellationToken, Task> work, Func<JobOutcome, Task> onDone)
    {
        var start = jobs.StartAsync(kind, work, onDone, CancellationToken.None);
        Assert.True(SpinWait.SpinUntil(() => { _time.Advance(TimeSpan.FromMilliseconds(100)); return start.IsCompleted; }, TimeSpan.FromSeconds(5)));
        return await start;
    }

    /// <summary>
    /// Review #64 (2026-12-08): one kind's ends drained alone, in order, the other kinds' left for the loop's top; the plain drain takes the rest.
    /// </summary>
    [Fact]
    public async Task DrainOfAKind_RunsOnlyItsEnds_TheRestWait()
    {
        var jobs = Jobs();
        var ends = new List<string>();
        var download = new Held();
        var voice = new Held();
        await StartBehindAsync(jobs, BackgroundJobKind.EmbeddedDownload, download.Work, _ => { ends.Add("download"); return Task.CompletedTask; });
        await StartBehindAsync(jobs, BackgroundJobKind.Voice, voice.Work, _ => { ends.Add("voice"); return Task.CompletedTask; });
        voice.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => !jobs.Running(BackgroundJobKind.Voice), TimeSpan.FromSeconds(5)));
        download.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => !jobs.Running(BackgroundJobKind.EmbeddedDownload), TimeSpan.FromSeconds(5)));

        await jobs.DrainAsync(BackgroundJobKind.EmbeddedDownload);
        Assert.Equal(["download"], ends);
        Assert.True(jobs.HasCompletions);

        await jobs.DrainAsync();
        Assert.Equal(["download", "voice"], ends);
        Assert.False(jobs.HasCompletions);
    }

    [Fact]
    public async Task AJobDoneWithinTheGrace_EndsInLine()
    {
        var jobs = Jobs();
        JobOutcome? seen = null;

        bool behind = await jobs.StartAsync(BackgroundJobKind.Speech, (_, _) => Task.CompletedTask, o => { seen = o; return Task.CompletedTask; }, CancellationToken.None);

        Assert.False(behind);
        Assert.Equal(new JobOutcome(JobEnd.Ok), seen);
        Assert.False(jobs.Running(BackgroundJobKind.Speech));
        Assert.False(jobs.HasCompletions);
        Assert.Equal(0, _signals);
    }

    [Fact]
    public async Task AJobPastTheGrace_RunsBehind_ItsEndWaitsForTheDrain_AndNudgesTheRead()
    {
        var jobs = Jobs();
        var held = new Held();
        JobOutcome? seen = null;

        Assert.True(await StartBehindAsync(jobs, BackgroundJobKind.EmbeddedDownload, held.Work, o => { seen = o; return Task.CompletedTask; }));
        Assert.True(jobs.Running(BackgroundJobKind.EmbeddedDownload));
        held.Phase!("downloading Gemma 4 E2B (4.2 GB)… 42%");
        Assert.Matches("^[⠋⠙⠸⠴⠧⠇⠏] 📥 42%$", jobs.Strip());   // the spinner left of the glyph since 2026-11-30

        held.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => jobs.HasCompletions, TimeSpan.FromSeconds(5)));
        Assert.Null(seen);   // not before the drain
        SpinWait.SpinUntil(() => Volatile.Read(ref _signals) > 0, TimeSpan.FromSeconds(5));   // the nudge is the job's last act, after its end is there (2026-12-19, a gate flake)
        Assert.Equal(1, _signals);
        Assert.False(jobs.Running(BackgroundJobKind.EmbeddedDownload));

        await jobs.DrainAsync();

        Assert.Equal(new JobOutcome(JobEnd.Ok), seen);
        Assert.Equal("", jobs.Strip());
    }

    [Fact]
    public async Task Cancel_DeliversCancelled_AFailure_DeliversTheException()
    {
        var jobs = Jobs();
        var held = new Held();
        var ends = new List<JobOutcome>();
        await StartBehindAsync(jobs, BackgroundJobKind.Mcp, held.Work, o => { ends.Add(o); return Task.CompletedTask; });
        var failing = new Held();
        await StartBehindAsync(jobs, BackgroundJobKind.Voice, failing.Work, o => { ends.Add(o); return Task.CompletedTask; });

        Assert.True(jobs.Cancel(BackgroundJobKind.Mcp));
        failing.Done.SetException(new InvalidOperationException("no model"));
        Assert.True(SpinWait.SpinUntil(() => !jobs.Running(BackgroundJobKind.Mcp) && !jobs.Running(BackgroundJobKind.Voice), TimeSpan.FromSeconds(5)));
        await jobs.DrainAsync();

        Assert.Contains(new JobOutcome(JobEnd.Cancelled), ends);
        var failed = Assert.Single(ends, e => e.End == JobEnd.Failed);
        Assert.Equal("no model", failed.Error!.Message);
        Assert.False(jobs.Cancel(BackgroundJobKind.Mcp));   // nothing left to cancel
    }

    [Fact]
    public async Task ASecondStart_SupersedesTheFirst_WhoseEndIsDropped()
    {
        var jobs = Jobs();
        var first = new Held();
        var second = new Held();
        var ends = new List<string>();
        await StartBehindAsync(jobs, BackgroundJobKind.Voice, first.Work, _ => { ends.Add("first"); return Task.CompletedTask; });

        await StartBehindAsync(jobs, BackgroundJobKind.Voice, second.Work, _ => { ends.Add("second"); return Task.CompletedTask; });

        Assert.True(first.Done.Task.IsCompleted is false);   // cancelled through its token, not finished
        second.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => jobs.HasCompletions, TimeSpan.FromSeconds(5)));
        await jobs.DrainAsync();
        Assert.Equal(["second"], ends);
    }

    [Fact]
    public async Task CancelAll_AwaitsEveryJob_AndDropsTheirEnds()
    {
        var jobs = Jobs();
        var a = new Held();
        var b = new Held();
        var ends = 0;
        await StartBehindAsync(jobs, BackgroundJobKind.Mcp, a.Work, _ => { ends++; return Task.CompletedTask; });
        await StartBehindAsync(jobs, BackgroundJobKind.Speech, b.Work, _ => { ends++; return Task.CompletedTask; });

        await jobs.CancelAllAsync();

        Assert.False(jobs.Running(BackgroundJobKind.Mcp));
        Assert.False(jobs.Running(BackgroundJobKind.Speech));
        await Task.Delay(50);
        await jobs.DrainAsync();
        Assert.Equal(0, ends);
    }

    /// <summary>
    /// The embedded download's spinner (2026-10-01): between the 📥 and its number, turning one frame per pane tick, there
    /// with no number too; the other jobs carry none.
    /// </summary>
    [Fact]
    public async Task EveryJob_SpinsLeftOfItsGlyph_AllInStep()
    {
        // Since 2026-11-30 (the user's picks): every job's spinner left of its glyph, one frame for the whole rule (the starts below are a
        // varying number of steps apart, so frames taken from each start would differ).
        var jobs = Jobs();
        var download = new Held();
        var mcp = new Held();
        await StartBehindAsync(jobs, BackgroundJobKind.EmbeddedDownload, download.Work, _ => Task.CompletedTask);
        await StartBehindAsync(jobs, BackgroundJobKind.Mcp, mcp.Work, _ => Task.CompletedTask);
        mcp.Phase!("connecting MCP servers (1 of 3)");

        download.Phase!("verifying Gemma 4 E2B…");
        string before = jobs.Strip();
        Assert.Matches("^([⠋⠙⠸⠴⠧⠇⠏]) 📥 \\1 🔌 1/3$", before);
        Assert.StartsWith(BackgroundJobs.SpinnerNow(_time) + " ", before, StringComparison.Ordinal);

        download.Phase!("downloading Gemma 4 E2B (4.2 GB)… 42%");
        string frame = before.Split(' ')[0];
        Assert.Equal(frame + " 📥 42% " + frame + " 🔌 1/3", jobs.Strip());
        _time.Advance(UI.ScreenPane.Tick);
        Assert.NotEqual(frame + " 📥 42% " + frame + " 🔌 1/3", jobs.Strip());

        await jobs.CancelAllAsync();
    }

    [Fact]
    public async Task AVoiceJob_AndASpeechJob_SpinLeftOfTheirGlyphs()
    {
        var jobs = Jobs();
        var voice = new Held();
        await StartBehindAsync(jobs, BackgroundJobKind.Voice, voice.Work, _ => Task.CompletedTask);
        voice.Phase!("downloading the Whisper model… 42%");
        Assert.Matches("^[⠋⠙⠸⠴⠧⠇⠏] 🎙️ 42%$", jobs.Strip());
        await jobs.CancelAllAsync();

        var speech = new Held();
        await StartBehindAsync(jobs, BackgroundJobKind.Speech, speech.Work, _ => Task.CompletedTask);
        speech.Phase!("loading Kokoro…");
        Assert.Matches("^[⠋⠙⠸⠴⠧⠇⠏] 🔈$", jobs.Strip());
        await jobs.CancelAllAsync();
    }

    [Fact]
    public void SpinnerNow_IsTheFrameFromTimestampZero()
    {
        Assert.Equal(BackgroundJobs.SpinnerFrame(_time.GetElapsedTime(0)), BackgroundJobs.SpinnerNow(_time));
        _time.Advance(UI.ScreenPane.Tick);
        Assert.Equal(BackgroundJobs.SpinnerFrame(_time.GetElapsedTime(0)), BackgroundJobs.SpinnerNow(_time));
    }

    [Fact]
    public void SpinnerFrame_TurnsOncePerTick_AndWraps()
    {
        var tick = UI.ScreenPane.Tick;
        int count = UI.Theme.SpinnerFrames.Length;
        Assert.Equal(UI.Theme.SpinnerFrames[0], BackgroundJobs.SpinnerFrame(TimeSpan.Zero));
        Assert.Equal(UI.Theme.SpinnerFrames[0], BackgroundJobs.SpinnerFrame(tick - TimeSpan.FromMilliseconds(1)));
        Assert.Equal(UI.Theme.SpinnerFrames[1], BackgroundJobs.SpinnerFrame(tick));
        Assert.Equal(UI.Theme.SpinnerFrames[0], BackgroundJobs.SpinnerFrame(tick * count));
        Assert.Equal(UI.Theme.SpinnerFrames[0], BackgroundJobs.SpinnerFrame(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Progress_AndGlyphs_ArePinned()
    {
        Assert.Equal("42%", BackgroundJobs.Progress("downloading Gemma 4 E2B (4.2 GB)… 42%"));
        Assert.Equal("1/3", BackgroundJobs.Progress("connecting MCP servers (1 of 3)"));
        Assert.Null(BackgroundJobs.Progress("verifying Gemma 4 E2B…"));
        Assert.Null(BackgroundJobs.Progress(null));
        Assert.Equal(("📥", "🔌", "🎙️", "🔈"), (BackgroundJobText.Glyph(BackgroundJobKind.EmbeddedDownload), BackgroundJobText.Glyph(BackgroundJobKind.Mcp), BackgroundJobText.Glyph(BackgroundJobKind.Voice), BackgroundJobText.Glyph(BackgroundJobKind.Speech)));
        Assert.NotEqual(ChatScreen.TtsGlyph, BackgroundJobText.Glyph(BackgroundJobKind.Speech));   // the switch's loud speaker is not the job's
        Assert.NotEqual(ChatScreen.SttGlyph, BackgroundJobText.Glyph(BackgroundJobKind.Voice));    // nor the switch's hand-held microphone
        Assert.Equal("voice input is still setting up (🎙️ 42%)", BackgroundJobText.VoiceSettingUp("42%"));
        Assert.Equal("voice input is still setting up (🎙️)", BackgroundJobText.VoiceSettingUp(null));
        Assert.Equal("🏷️ 🔊", ChatScreen.StripGlyphs(true, true, false, false, false));   // the brain and the jobs are the lower rule's (2026-11-25)
    }

    /// <summary>
    /// The warm-up's glyph (2026-12-02): its own (the default arm would have drawn the speech's 🔈), a plain two-cell emoji with no variation
    /// selector, and last in the strip's order; its lower-rule item drops with speech's.
    /// </summary>
    [Fact]
    public void TheWarmup_HasItsOwnTwoCellGlyph_LastInTheStrip()
    {
        Assert.Equal("🫖", BackgroundJobText.Glyph(BackgroundJobKind.Warmup));
        Assert.Equal(2, UI.TextCells.Width(BackgroundJobText.WarmupGlyph));
        Assert.DoesNotContain('\uFE0F', BackgroundJobText.WarmupGlyph);
        Assert.Equal(BackgroundJobKind.Warmup, Enum.GetValues<BackgroundJobKind>()[^1]);
        Assert.Equal(UI.ScreenPane.LowerRuleDropRank(UI.LowerRuleKind.Speech), UI.ScreenPane.LowerRuleDropRank(UI.LowerRuleKind.Warmup));
        Assert.All(Enum.GetValues<BackgroundJobKind>().Where(kind => kind != BackgroundJobKind.Warmup),
            kind => Assert.NotEqual(BackgroundJobText.WarmupGlyph, BackgroundJobText.Glyph(kind)));
    }

    /// <summary>A zero grace (2026-12-02, the startup's setups): the start returns at once with the job running, its end delivered at a later drain.</summary>
    [Fact]
    public async Task AZeroGrace_ReturnsAtOnce_TheEndComingLater()
    {
        var jobs = Jobs();
        var held = new Held();
        JobOutcome? seen = null;

        bool behind = await jobs.StartAsync(BackgroundJobKind.Speech, held.Work, outcome => { seen = outcome; return Task.CompletedTask; }, CancellationToken.None, grace: TimeSpan.Zero);

        Assert.True(behind);
        Assert.True(jobs.Running(BackgroundJobKind.Speech));
        held.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => jobs.HasCompletions, TimeSpan.FromSeconds(5)));
        await jobs.DrainAsync();
        Assert.Equal(JobEnd.Ok, seen?.End);
    }

    /// <summary>A zero grace still runs a job that ends in its synchronous start in line, as the grace always did.</summary>
    [Fact]
    public async Task AZeroGrace_AJobDoneAtOnce_StillEndsInLine()
    {
        var jobs = Jobs();
        JobOutcome? seen = null;

        bool behind = await jobs.StartAsync(BackgroundJobKind.Voice, (_, _) => Task.CompletedTask, outcome => { seen = outcome; return Task.CompletedTask; }, CancellationToken.None, grace: TimeSpan.Zero);

        Assert.False(behind);
        Assert.Equal(JobEnd.Ok, seen?.End);
    }

    /// <summary>
    /// <see cref="BackgroundJobs.WhenEndedAsync"/> (2026-12-02, a turn waiting out the warm-up): done at once with no job, ends with the job
    /// whatever its end (a failure never thrown), and the caller's token cuts the wait alone, the job running on.
    /// </summary>
    [Fact]
    public async Task WhenEnded_FollowsTheJob_NeverThrowsItsError_AndACancelEndsTheWaitAlone()
    {
        var jobs = Jobs();
        Assert.True(jobs.WhenEndedAsync(BackgroundJobKind.Warmup, CancellationToken.None).IsCompleted);

        var failing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await jobs.StartAsync(BackgroundJobKind.Warmup, (_, token) => failing.Task.WaitAsync(token), _ => Task.CompletedTask, CancellationToken.None, grace: TimeSpan.Zero);
        var wait = jobs.WhenEndedAsync(BackgroundJobKind.Warmup, CancellationToken.None);
        Assert.False(wait.IsCompleted);
        failing.SetException(new InvalidOperationException("boom"));
        await wait.WaitAsync(TimeSpan.FromSeconds(5));   // completes, never throws the job's error

        var held = new Held();
        await jobs.StartAsync(BackgroundJobKind.Warmup, held.Work, _ => Task.CompletedTask, CancellationToken.None, grace: TimeSpan.Zero);
        using var esc = new CancellationTokenSource();
        var cut = jobs.WhenEndedAsync(BackgroundJobKind.Warmup, esc.Token);
        esc.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cut);
        Assert.True(jobs.Running(BackgroundJobKind.Warmup));   // the job runs on
        held.Done.SetResult();
    }

    /// <summary>Every end in the log with the job's time (2026-12-02): the words pinned, and a superseded job's end said as dropped.</summary>
    [Fact]
    public async Task EachEnd_IsLogged_WithItsTime()
    {
        Assert.Equal("voice ended ok after 1.9 s", BackgroundJobText.EndLogLine(BackgroundJobKind.Voice, JobEnd.Ok, dropped: false, TimeSpan.FromMilliseconds(1940)));
        Assert.Equal("speech was cancelled after 0.3 s", BackgroundJobText.EndLogLine(BackgroundJobKind.Speech, JobEnd.Cancelled, dropped: false, TimeSpan.FromMilliseconds(300)));
        Assert.Equal("MCP failed after 12.0 s", BackgroundJobText.EndLogLine(BackgroundJobKind.Mcp, JobEnd.Failed, dropped: false, TimeSpan.FromSeconds(12)));
        Assert.Equal("warm-up was dropped after 0.0 s", BackgroundJobText.EndLogLine(BackgroundJobKind.Warmup, JobEnd.Cancelled, dropped: true, TimeSpan.Zero));
        Assert.Equal("download ended ok after 60.0 s", BackgroundJobText.EndLogLine(BackgroundJobKind.EmbeddedDownload, JobEnd.Ok, dropped: false, TimeSpan.FromMinutes(1)));

        var lines = new List<string>();
        Action<Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == "Jobs") { lock (lines) { lines.Add(e.Message); } } };
        Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            var jobs = Jobs();
            var held = new Held();
            await jobs.StartAsync(BackgroundJobKind.Voice, held.Work, _ => Task.CompletedTask, CancellationToken.None, grace: TimeSpan.Zero);
            _time.Advance(TimeSpan.FromMilliseconds(1900));
            held.Done.SetResult();
            Assert.True(SpinWait.SpinUntil(() => jobs.HasCompletions, TimeSpan.FromSeconds(5)));

            var superseded = new Held();
            await jobs.StartAsync(BackgroundJobKind.Speech, superseded.Work, _ => Task.CompletedTask, CancellationToken.None, grace: TimeSpan.Zero);
            await jobs.StopAsync(BackgroundJobKind.Speech);
            Assert.True(SpinWait.SpinUntil(() => { lock (lines) { return lines.Count >= 2; } }, TimeSpan.FromSeconds(5)));
        }
        finally
        {
            Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        lock (lines)
        {
            Assert.Contains("voice ended ok after 1.9 s", lines);
            Assert.Contains("speech was dropped after 0.0 s", lines);
        }
    }

    /// <summary>
    /// An end queued and its slot already free, then a stop of its kind (2026-12-03, the review's #52): the end is dropped, never delivered at the
    /// next drain, and a cancel of a job already ended says none ran.
    /// </summary>
    [Fact]
    public async Task AStop_AfterTheEndWasQueued_DropsIt()
    {
        var jobs = Jobs();
        var held = new Held();
        JobOutcome? seen = null;
        await jobs.StartAsync(BackgroundJobKind.Warmup, held.Work, outcome => { seen = outcome; return Task.CompletedTask; }, CancellationToken.None, grace: TimeSpan.Zero);
        held.Done.SetResult();
        Assert.True(SpinWait.SpinUntil(() => jobs.HasCompletions && !jobs.Running(BackgroundJobKind.Warmup), TimeSpan.FromSeconds(5)));
        Assert.False(jobs.Cancel(BackgroundJobKind.Warmup));

        await jobs.StopAsync(BackgroundJobKind.Warmup);
        await jobs.DrainAsync();

        Assert.Null(seen);
    }

    /// <summary>
    /// <see cref="BackgroundJobs.WithPercent"/> puts another percentage in place of a strip's (2026-12-17: the lower rule's 📥 gives the whole
    /// install's); a strip with none is left as it is.
    /// </summary>
    [Fact]
    public void WithPercent_ReplacesTheStripsPercent_AndLeavesOneWithoutAlone()
    {
        Assert.Equal("⠋ 📥 25%", BackgroundJobs.WithPercent("⠋ 📥 80%", "25%"));
        Assert.Equal("⠋ 📥 7%", BackgroundJobs.WithPercent("⠋ 📥 100%", "7%"));
        Assert.Equal("⠋ 📥", BackgroundJobs.WithPercent("⠋ 📥", "25%"));
    }
}
