using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's idle unload in the session (2026-11-16, plan lucid-roaming-lantern #44) over <see cref="FakeEmbeddedLlm"/> and a
/// <see cref="ManualTimeProvider"/>: the due after the minutes and the unload that keeps the model for the reload; never with a request in flight
/// (two links on one count), a load running, the screen busy, or the setting off (off mid-countdown disposes the timer); a parked model stopped
/// alone; a crash marked for the main model only; a disconnect retiring the count so a request it cut off arms nothing.
/// </summary>
public class LlmSessionIdleUnloadTests
{
    private static readonly TimeSpan Twenty = TimeSpan.FromMinutes(20);

    private readonly StubHttpMessageHandler _http = new();
    private readonly FakeEmbeddedLlm _embedded = new();
    private readonly ManualTimeProvider _time = new();
    private readonly List<FakeChatClient> _clients = new();
    private TimeSpan _minutes = Twenty;
    private bool _busy;
    private int _dues;

    public LlmSessionIdleUnloadTests()
    {
        _embedded.Installed("gemma-4-e2b", "gemma-4-12b");
        _http.Map("http://127.0.0.1:59999/props", HttpStatusCode.OK, "{\"default_generation_settings\":{\"n_ctx\":32768}}");
        _http.Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("qwen"));
    }

    private LlmSession Session()
    {
        var session = new LlmSession(
            new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            (_, _) =>
            {
                var client = new FakeChatClient();
                _clients.Add(client);
                return client;
            },
            time: _time,
            embedded: _embedded);
        session.UseIdleUnload(() => _minutes, () => _busy, () => Interlocked.Increment(ref _dues));
        return session;
    }

    private static AppSettingsData Embedded(string model = "gemma-4-e2b", bool oneLocal = true) =>
        new() { LlmUrl = "embedded", LlmModel = model, EmbeddedLlmServer = true, LlmOneLocalModel = oneLocal };

    /// <summary>A borrowed bot link to the main server, its request held open after its first update.</summary>
    private async Task<IAsyncEnumerator<ChatResponseUpdate>> HeldRequestAsync(LlmSession session)
    {
        var (link, problem) = await session.LinkAsync(new AppSettingsData(), CancellationToken.None);
        Assert.Null(problem);
        _clients[^1].EnqueueText("one", "two");
        var stream = link!.Client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]).GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        return stream;
    }

    [Fact]
    public async Task AfterTheMinutes_TheDueComes_AndTheUnloadKeepsTheModelForTheReload()
    {
        using var session = Session();
        Assert.True(await session.ConnectAsync(Embedded(), CancellationToken.None));

        _time.Advance(Twenty - TimeSpan.FromSeconds(1));
        Assert.Equal(0, _dues);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _dues);
        Assert.True(session.UnloadPending);

        Assert.Equal(LlmSession.UnloadDue.Idle, session.TakeUnloadDue());
        var done = session.UnloadIfIdle()!;
        Assert.Equal(("gemma-4-e2b", Twenty, (string?)null, true), (done.Model.Id, done.Idle, done.ParkedBehind, done.Reloads));
        Assert.Null(_embedded.Running);
        Assert.Null(session.Assistant);
        Assert.Null(session.Endpoint);
        Assert.Equal("gemma-4-e2b", session.IdleUnloaded!.Model.Id);
        Assert.Equal(("gemma-4-e2b", EmbeddedEndpoint.BaseUrl, true), (session.ShownModelId, session.ShownBaseUrl, session.ShownUnloaded));
        Assert.Equal(0, _time.TimerCount);
        Assert.Equal("🦙 Gemma 4 E2B is asleep after 20 min idle; the next message loads it again", EmbeddedLlmText.IdleUnloadedNotice(done.Model, done.Idle, null, done.Reloads));
        Assert.Equal("🦙 Gemma 4 E2B is asleep after 20 min idle", EmbeddedLlmText.IdleUnloadedNotice(done.Model, done.Idle, null, reloads: false));

        // The reload's connect clears the mark; a failed one puts it back.
        var kept = session.IdleUnloaded;
        long epoch = session.IdleEpoch;
        Assert.True(await session.ConnectAsync(Embedded(), CancellationToken.None));
        Assert.Null(session.IdleUnloaded);
        Assert.False(session.ShownUnloaded);
        Assert.Equal(epoch, session.IdleEpoch);   // a connect's own clearing never bumps it: a failed reload still keeps the model
        session.RestoreIdleUnload(kept, epoch);
        Assert.Null(session.IdleUnloaded);   // a model is connected: nothing put back
    }

    /// <summary>
    /// The time left, for the lower rule's last minute (2026-12-30): the timer's own due, so a fire while busy shows the new full minutes; null with nothing to
    /// count or anything busy; a parked model's goes on.
    /// </summary>
    [Fact]
    public async Task TheTimeLeft_CountsDown_HidesWhileBusy_AndGoesOnForAParkedModel()
    {
        using var session = Session();
        Assert.Null(session.IdleLeft);
        await session.ConnectAsync(Embedded(oneLocal: false), CancellationToken.None);
        Assert.Equal(Twenty, session.IdleLeft);
        _time.Advance(TimeSpan.FromMinutes(19) + TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(57), session.IdleLeft);

        session.IdleFromNow();   // the double-click
        Assert.Equal(Twenty, session.IdleLeft);

        // Busy: hidden, and a fire meanwhile starts the full minutes from then.
        _time.Advance(TimeSpan.FromMinutes(19));
        _busy = true;
        Assert.Null(session.IdleLeft);
        _time.Advance(TimeSpan.FromMinutes(1));
        _busy = false;
        Assert.Equal((0, (TimeSpan?)Twenty), (_dues, session.IdleLeft));

        // A request hides it; its end starts the full minutes.
        _time.Advance(TimeSpan.FromMinutes(5));
        var held = await HeldRequestAsync(session);
        Assert.Null(session.IdleLeft);
        await held.DisposeAsync();
        Assert.Equal(Twenty, session.IdleLeft);

        // Parked behind another server it goes on, then ends with the unload.
        await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false }, CancellationToken.None);
        Assert.True(session.EmbeddedParked);
        var from = session.IdleLeft!.Value;
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(from - TimeSpan.FromSeconds(10), session.IdleLeft);
        _time.Advance(Twenty);
        session.TakeUnloadDue();
        Assert.NotNull(session.UnloadIfIdle());
        await session.IdleStopping;
        Assert.Null(session.IdleLeft);
    }

    [Fact]
    public async Task TheTimeLeft_IsNull_WithTheSettingOff()
    {
        _minutes = TimeSpan.Zero;
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        Assert.Null(session.IdleLeft);
        _minutes = Twenty;
        session.RearmIdle();
        Assert.Equal(Twenty, session.IdleLeft);
        _minutes = TimeSpan.Zero;
        session.RearmIdle();
        Assert.Null(session.IdleLeft);
    }

    [Fact]
    public async Task ARequestInFlight_HoldsIt_TwoLinksOnOneCount()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        var first = await HeldRequestAsync(session);
        var second = await HeldRequestAsync(session);

        await first.DisposeAsync();            // the first ends; the second is still in flight
        _time.Advance(Twenty * 3);
        Assert.Equal(0, _dues);

        await second.DisposeAsync();           // the last out arms the full minutes from now
        _time.Advance(Twenty - TimeSpan.FromSeconds(1));
        Assert.Equal(0, _dues);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _dues);

        // A request's start drops an idle due: the turn is use.
        var third = await HeldRequestAsync(session);
        Assert.False(session.UnloadPending);
        await third.DisposeAsync();
    }

    [Fact]
    public async Task ALoadRunning_OrTheScreenBusy_ReArmsTheFullMinutes()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        var gate = new TaskCompletionSource();
        _embedded.StartGate = _ => gate.Task;
        var load = _embedded.StartAsync(EmbeddedModelCatalog.Find("gemma-4-12b")!, Embedded("gemma-4-12b"), null, CancellationToken.None);
        Assert.True(_embedded.Starting);

        _time.Advance(Twenty);
        Assert.Equal((0, 1), (_dues, _time.TimerCount));   // re-armed, not fired
        gate.SetResult();
        await load;

        _busy = true;
        _time.Advance(Twenty);
        Assert.Equal((0, 1), (_dues, _time.TimerCount));
        _busy = false;
        _time.Advance(Twenty);
        Assert.Equal(1, _dues);

        // The drain checks again: busy by then, it re-arms and unloads nothing.
        _busy = true;
        Assert.Equal(LlmSession.UnloadDue.Idle, session.TakeUnloadDue());
        Assert.Null(session.UnloadIfIdle());
        Assert.NotNull(_embedded.Running);
        Assert.Equal(1, _time.TimerCount);
    }

    [Fact]
    public async Task Off_NeverArms_AndTurnedOffMidCountdown_DisposesTheTimer()
    {
        _minutes = TimeSpan.Zero;
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        Assert.Equal(0, _time.TimerCount);
        _time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, _dues);

        // On at 20, the last use a while ago: re-armed for what is left of the minutes, not from now.
        _minutes = Twenty;
        _time.Advance(TimeSpan.FromMinutes(5));
        session.IdleFromNow();
        _time.Advance(TimeSpan.FromMinutes(15));
        _minutes = TimeSpan.FromMinutes(25);
        session.RearmIdle();
        _time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Equal(0, _dues);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _dues);

        // Off with a due waiting: the due dropped, no timer, still loaded.
        _minutes = TimeSpan.Zero;
        session.RearmIdle();
        Assert.False(session.UnloadPending);
        Assert.Equal(0, _time.TimerCount);
        Assert.NotNull(_embedded.Running);
    }

    /// <summary>
    /// The extras' stop names the server by its address (2026-12-06, review #4): a newer server of the same model is never the one stopped.
    /// </summary>
    [Fact]
    public async Task AnExtrasStop_ByItsOldAddress_LeavesANewerServerAlone()
    {
        var info = await _embedded.StartExtraAsync(EmbeddedModelCatalog.Find("gemma-4-12b", _embedded.Catalog)!, new AppSettingsData(), ExtraOwner.Advisor, null, CancellationToken.None);
        Assert.Equal((null, false), _embedded.StopExtra("gemma-4-12b", new Uri("http://127.0.0.1:1/v1")));
        Assert.Single(_embedded.Extras);
        Assert.NotNull(_embedded.StopExtra("gemma-4-12b", info.BaseUrl).Stopped);
        Assert.Equal(["gemma-4-12b", "gemma-4-12b"], _embedded.StopExtraCalls);
    }

    /// <summary>
    /// /hf's "Running:" line (2026-12-06, review #63): the embedded model counts as running only while the session is on it, with the
    /// session's window; one kept loaded under a self-hosted session leaves that server's model on the line.
    /// </summary>
    [Fact]
    public async Task HfFit_TheRunningModel_IsTheOneTheSessionIsOn()
    {
        using var session = Session();
        var embedded = Embedded(oneLocal: false);
        Assert.True(await session.ConnectAsync(embedded, CancellationToken.None));
        var on = ChatScreen.HfFitFor(embedded, session).Local;
        Assert.Equal("gemma-4-e2b", on.Running?.Id);
        Assert.Equal(session.ContextLength?.Tokens, on.RunningContext);
        Assert.NotNull(on.RunningContext);
        Assert.Null(on.OtherModel);

        var lm = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false };
        Assert.True(await session.ConnectAsync(lm, CancellationToken.None));
        Assert.True(session.EmbeddedParked);
        var off = ChatScreen.HfFitFor(lm, session).Local;
        Assert.Null(off.Running);
        Assert.Null(off.RunningContext);
        Assert.Equal("qwen", off.OtherModel);
    }

    /// <summary>
    /// A configured Model › Context length never reads as the embedded server's real one (2026-12-07, review #65): /hf and /server take the probed
    /// n_ctx, while the session's own window (/usage, compaction) keeps the setting.
    /// </summary>
    [Fact]
    public async Task HfFit_TheRunningContext_IsTheServersOwn_NotAConfiguredOne()
    {
        using var session = Session();
        var embedded = Embedded();
        embedded.LlmContextLength = 16384;
        Assert.True(await session.ConnectAsync(embedded, CancellationToken.None));
        Assert.Equal(16384, session.ContextLength?.Tokens);
        Assert.Equal(32768, session.DetectedContextLength?.Tokens);
        Assert.Equal(32768L, ChatScreen.HfFitFor(embedded, session).Local.RunningContext);
        Assert.Equal(("gemma-4-e2b", 32768L), ChatScreen.RunningEmbeddedContext(session));
    }

    [Fact]
    public async Task AParkedModel_IsStoppedAlone_ItsServerInUseKept()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(oneLocal: false), CancellationToken.None);
        var lm = new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false };
        Assert.True(await session.ConnectAsync(lm, CancellationToken.None));
        Assert.True(session.EmbeddedParked);

        _time.Advance(Twenty);
        Assert.Equal(LlmSession.UnloadDue.Idle, session.TakeUnloadDue());
        var done = session.UnloadIfIdle()!;
        Assert.Equal("LM Studio", done.ParkedBehind);
        await session.IdleStopping;   // the stop runs behind the line since 2026-12-02
        Assert.Null(_embedded.Running);
        Assert.NotNull(session.Assistant);
        Assert.Equal(new Uri("http://127.0.0.1:1234/v1"), session.Endpoint!.BaseUrl);
        Assert.Null(session.IdleUnloaded);
        Assert.False(done.Reloads);
        Assert.Equal("🦙 Gemma 4 E2B, parked behind LM Studio, is asleep after 20 min idle", EmbeddedLlmText.IdleUnloadedNotice(done.Model, done.Idle, done.ParkedBehind, done.Reloads));
    }

    [Fact]
    public async Task ACrash_MarksTheMainModel_NeverAParkedOne()
    {
        _minutes = TimeSpan.Zero;   // taken whatever the setting says
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        Assert.True(_embedded.RestartsAfterCrash);

        _embedded.Crash();
        Assert.Equal(1, _dues);
        Assert.Equal(LlmSession.UnloadDue.Crashed, session.TakeUnloadDue());
        Assert.True(session.MarkCrashed());
        Assert.Equal("gemma-4-e2b", session.IdleUnloaded!.Model.Id);
        Assert.Null(session.Assistant);

        await session.ConnectAsync(Embedded(oneLocal: false), CancellationToken.None);
        await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1", EmbeddedLlmServer = true, LlmOneLocalModel = false }, CancellationToken.None);
        Assert.True(session.EmbeddedParked);
        _embedded.Crash();
        Assert.Equal(1, _dues);
        Assert.False(session.UnloadPending);
    }

    [Fact]
    public async Task ADisconnect_RetiresTheCount_SoARequestItCutOffArmsNothing()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        var held = await HeldRequestAsync(session);

        // The kill switch mid-stream, then the stream's end.
        session.KillEmbedded();
        session.EmbeddedUnloaded();
        session.ForgetIdleUnload();
        await held.DisposeAsync();
        Assert.Equal(0, _time.TimerCount);
        _time.Advance(Twenty * 2);
        Assert.Equal(0, _dues);
        Assert.Null(session.IdleUnloaded);
    }

    [Fact]
    public async Task AForget_DuringAReload_KeepsItForgotten()
    {
        // 2026-11-16, the review's #2: the reload reads the epoch, the kill switch forgets the model meanwhile, the reload fails; the
        // restore sees the epoch moved and puts nothing back, so the kill stays a kill.
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        _time.Advance(Twenty);
        session.TakeUnloadDue();
        session.UnloadIfIdle();
        var kept = session.IdleUnloaded!;
        long epoch = session.IdleEpoch;

        session.ForgetIdleUnload();
        session.RestoreIdleUnload(kept, epoch);
        Assert.Null(session.IdleUnloaded);

        // With no forget between, a failed reload's restore keeps it for the next try.
        session.RestoreIdleUnload(kept, session.IdleEpoch);
        Assert.Same(kept, session.IdleUnloaded);
    }

    [Fact]
    public async Task ACrashDue_IsTakenAlone_AnIdleOneLeft()
    {
        // 2026-11-16, the review's #45: the reload before a request takes a crash's due without draining an idle one.
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        _time.Advance(Twenty);
        Assert.False(session.TakeCrashDue());
        Assert.Equal(LlmSession.UnloadDue.Idle, session.TakeUnloadDue());

        _embedded.Crash();
        Assert.True(session.TakeCrashDue());
        Assert.False(session.UnloadPending);
        Assert.True(session.MarkCrashed());
        Assert.Equal("gemma-4-e2b", session.IdleUnloaded!.Model.Id);
        Assert.Equal("embedded", session.IdleUnloaded.LlmUrl);
    }

    [Fact]
    public async Task AReconnect_ArmsTheNewConnectionsOwnTimer()
    {
        // The old count's timer goes with its connection and the new one's fires on time. (A fire already running for the old count is
        // checked against the count under the lock, the review's #130; the manual clock never fires a disposed timer, so that race is not
        // reached here.)
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        await session.ConnectAsync(Embedded("gemma-4-12b"), CancellationToken.None);
        Assert.Equal(1, _time.TimerCount);
        _time.Advance(Twenty - TimeSpan.FromSeconds(1));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _dues);   // the new connection's own timer fired
    }

    [Fact]
    public async Task AConnect_ClearsADueWaiting_ForTheNewModel()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        _time.Advance(Twenty);
        Assert.True(session.UnloadPending);

        await session.ConnectAsync(Embedded("gemma-4-12b"), CancellationToken.None);
        Assert.False(session.UnloadPending);
        Assert.Equal(LlmSession.UnloadDue.None, session.TakeUnloadDue());
        Assert.Equal("gemma-4-12b", _embedded.Running!.ModelId);
    }

    // ── What /usage and the bars show while the model sleeps (2027-01-01): the last load's facts ──

    private static readonly KvChoice EightBit = new(KvPrecision.Eight, null);

    /// <summary>The kept facts as the screen reads them: the window's tokens and where it came from, and the KV precision.</summary>
    private static (int? Tokens, string? Source, KvPrecision? Kv) Shown(LlmSession session) =>
        (session.ShownContextLength?.Tokens, session.ShownContextLength?.Source, session.ShownKv?.Precision);

    private async Task<LlmSession> LoadedAsync(AppSettingsData? settings = null)
    {
        _embedded.Kv = EightBit;
        var session = Session();
        Assert.True(await session.ConnectAsync(settings ?? Embedded(), CancellationToken.None));
        return session;
    }

    private void SleepByIdle(LlmSession session)
    {
        _time.Advance(Twenty);
        session.TakeUnloadDue();
        Assert.NotNull(session.UnloadIfIdle());
    }

    private static void SleepByKey(LlmSession session, AppSettingsData settings)
    {
        session.KillEmbedded();
        Assert.NotNull(session.EmbeddedAsleep(settings));
    }

    [Theory]
    [InlineData("idle")]
    [InlineData("crash")]
    [InlineData("key")]
    public async Task Asleep_TheLastLoadsFactsAreShown_UntilAConnect(string how)
    {
        using var session = await LoadedAsync();
        var awake = Shown(session);
        Assert.Equal((32768, ContextLengthProbe.LlamaPropsSource, KvPrecision.Eight), awake);

        switch (how)
        {
            case "idle":
                SleepByIdle(session);
                break;
            case "crash":
                _embedded.Crash();
                session.TakeUnloadDue();
                Assert.True(session.MarkCrashed());
                break;
            default:
                SleepByKey(session, Embedded());
                break;
        }

        Assert.True(session.ShownUnloaded);
        Assert.Null(session.ContextLength);   // what decides still knows no window
        Assert.Equal(awake, Shown(session));
        if (how == "key")
        {
            Assert.NotNull(session.EmbeddedAsleep(Embedded()));   // let go twice: the first sleep's facts stay
            Assert.Equal(awake, Shown(session));
        }

        await session.IdleStopping;
        _embedded.Kv = null;
        Assert.True(await session.ConnectAsync(new AppSettingsData { LlmUrl = "http://127.0.0.1:1234/v1" }, CancellationToken.None));
        Assert.Null(session.IdleUnloaded);
        Assert.NotEqual(32768, session.ShownContextLength?.Tokens);
        Assert.Null(session.ShownKv);
    }

    /// <summary>A typed Model › Context length is the window; changed or cleared since the load, the old one is never shown.</summary>
    [Theory]
    [InlineData(16384, 16384, 16384, true)]
    [InlineData(16384, 8192, 8192, false)]
    [InlineData(16384, 0, null, false)]
    [InlineData(0, 8192, 8192, false)]
    public async Task Asleep_TheTypedLength_IsTheSettingsNow(int loaded, int now, int? shown, bool kv)
    {
        var settings = Embedded();
        settings.LlmContextLength = loaded;
        using var session = await LoadedAsync(settings);
        var later = Embedded();
        later.LlmContextLength = now;
        SleepByKey(session, later);

        Assert.Equal(shown, session.ShownContextLength?.Tokens);
        Assert.Equal(kv, session.ShownKv is not null);
    }

    /// <summary>A setting that shapes the next load drops the window and the KV cache; one that doesn't (the reasoning) keeps them.</summary>
    [Fact]
    public async Task Asleep_ASettingThatShapesTheLoad_DropsItsFacts_AndReasoningDoesNot()
    {
        var model = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var same = LlmSession.LoadShape.Of(model, Embedded());
        Assert.Equal(same, LlmSession.LoadShape.Of(model, With(d => d.LlmReasoning = "high")));
        Assert.Equal(same, LlmSession.LoadShape.Of(model, With(d => d.LlmUrl = "http://embedded.localhost/v1")));
        Action<AppSettingsData>[] shaping =
        [
            d => d.EmbeddedKvCache = "4-bit",
            d => d.EmbeddedContextSize = 65536,
            d => d.EmbeddedVision = !d.EmbeddedVision,
            d => d.EmbeddedDrafter = !d.EmbeddedDrafter,
            d => d.EmbeddedBackend = "cpu",
            d => d.EmbeddedGpuLayers = "12",
            d => d.EmbeddedVramBudget = 50,
            d => d.EmbeddedVramOnly = !d.EmbeddedVramOnly,
            d => d.LlmContextLength = 8192,
        ];
        foreach (var change in shaping)
        {
            Assert.NotEqual(same, LlmSession.LoadShape.Of(model, With(change)));
        }

        using var session = await LoadedAsync();
        SleepByKey(session, With(d => d.LlmReasoning = "high"));
        Assert.Equal((32768, KvPrecision.Eight), (session.ShownContextLength?.Tokens, session.ShownKv?.Precision));
        Assert.NotNull(session.EmbeddedAsleep(With(d => d.EmbeddedContextSize = 65536)));
        Assert.Equal((null, null, null), Shown(session));

        // The count is the conversation's: kept whatever the load's settings are.
        var counted = new Assistant.CountedRequest(default!, 10, new TokenUsage(100, 5, 105, 1, TimeSpan.Zero, TimeSpan.Zero));
        var facts = new LlmSession.SleepFacts(new ContextLength(32768, "x"), EightBit, counted, same);
        Assert.Same(facts, facts.Under(LlmSession.LoadShape.Of(model, Embedded())));
        var other = LlmSession.LoadShape.Of(model, With(d => d.LlmContextLength = 8192));
        Assert.Equal(new LlmSession.SleepFacts(ContextLength.Configured(8192), null, counted, other), facts.Under(other));

        static AppSettingsData With(Action<AppSettingsData> change)
        {
            var settings = Embedded();
            change(settings);
            return settings;
        }
    }

    /// <summary>A failed reload keeps the facts under the settings it tried: the same record with none changed, no stale window with one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedReload_KeepsTheFacts_UnlessItsSettingsShapeAnotherLoad(bool changed)
    {
        using var session = await LoadedAsync();
        SleepByIdle(session);
        var kept = session.IdleUnloaded!;
        long epoch = session.IdleEpoch;
        _embedded.StartFailure = "out of memory";
        var settings = Embedded();
        settings.EmbeddedContextSize = changed ? 65536 : settings.EmbeddedContextSize;

        Assert.False(await session.ConnectAsync(settings, CancellationToken.None));
        session.RestoreIdleUnload(kept, epoch);

        Assert.True(session.ShownUnloaded);
        if (changed)
        {
            Assert.Equal(kept.Model, session.IdleUnloaded!.Model);
            Assert.Equal((null, null, null), Shown(session));
        }
        else
        {
            Assert.Same(kept, session.IdleUnloaded);
            Assert.Equal((32768, KvPrecision.Eight), (session.ShownContextLength?.Tokens, session.ShownKv?.Precision));
        }
    }

    /// <summary>The key during a reload: the cut-off load has nothing to keep, so the sleep before it fills in, for the same model alone.</summary>
    [Theory]
    [InlineData("gemma-4-e2b", true)]
    [InlineData("gemma-4-12b", false)]
    public async Task TheKeyDuringAReload_TakesTheEarlierSleepsFacts(string now, bool filled)
    {
        using var session = await LoadedAsync();
        SleepByIdle(session);
        var kept = session.IdleUnloaded!;
        long epoch = session.IdleEpoch;
        _embedded.StartFailure = "killed";
        Assert.False(await session.ConnectAsync(Embedded(), CancellationToken.None));
        Assert.Null(session.IdleUnloaded);

        Assert.NotNull(session.EmbeddedAsleep(Embedded(now)));
        Assert.Equal((null, null, null), Shown(session));
        session.RestoreIdleUnload(kept, epoch);

        Assert.True(session.IdleUnloaded!.ByKey);
        Assert.Equal(now, session.IdleUnloaded.Model.Id);
        Assert.Equal(filled ? 32768 : null, session.ShownContextLength?.Tokens);
        Assert.Equal(filled, session.ShownKv is not null);
    }

    /// <summary>The settings name another model than the one loaded (a pick saved before its load): the typed length alone, or nothing.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(8192)]
    public async Task Asleep_AnotherModelInTheSettings_TakesNothingOfTheLoadedOnes(int typed)
    {
        using var session = await LoadedAsync();
        var settings = Embedded("gemma-4-12b");
        settings.LlmContextLength = typed;
        SleepByKey(session, settings);

        Assert.Equal("gemma-4-12b", session.ShownModelId);
        Assert.Equal(typed > 0 ? typed : null, session.ShownContextLength?.Tokens);
        Assert.Null(session.ShownKv);
        Assert.Null(session.ShownCounted);
    }

    // ── The extras' idle unload (2026-12-05, feature idea #27): each extra on a clock of its own, by the same setting ──

    /// <summary>An advisor's link on an extra server for gemma-4-12b beside the main gemma-4-e2b.</summary>
    private async Task<BotLink> ExtraLinkAsync(LlmSession session, ExtraOwner owner = ExtraOwner.Advisor)
    {
        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-12b"), BotEmbeddedMode.MultiServer, owner, CancellationToken.None);
        Assert.Null(problem);
        Assert.Equal(FakeEmbeddedLlm.ExtraUrl(1), link!.Endpoint.LiveUrl);
        return link;
    }

    /// <summary>One whole request on <paramref name="link"/>.</summary>
    private async Task AskAsync(BotLink link)
    {
        _clients[^1].EnqueueText("ok");
        await foreach (var _ in link.Client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]))
        {
        }
    }

    [Fact]
    public async Task AnExtra_UnloadsAfterTheMinutes_OnAClockOfItsOwn()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        using var link = await ExtraLinkAsync(session);

        _time.Advance(TimeSpan.FromMinutes(10));
        await AskAsync(link);                                   // the extra's use: its clock from now, the main's untouched
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(1, _dues);                                 // the main model's due alone
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Empty(_embedded.StopExtraCalls);

        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(2, _dues);
        Assert.True(session.UnloadPending);
        var done = Assert.Single(session.UnloadIdleExtras());
        Assert.Equal(("gemma-4-12b", EmbeddedModelCatalog.Find("gemma-4-12b", _embedded.Catalog)!.Display, Twenty), (done.ModelId, done.Display, done.Idle));
        Assert.Equal(["gemma-4-12b"], _embedded.StopExtraCalls);
        Assert.Empty(_embedded.Extras);
        Assert.Equal("gemma-4-e2b", _embedded.Running!.ModelId);   // the main model stays: its own due is the screen's other branch
        Assert.Equal(LlmSession.UnloadDue.Idle, session.TakeUnloadDue());
        Assert.False(session.UnloadPending);
    }

    [Fact]
    public void TheExtrasTexts_ArePinned()
    {
        Assert.Equal("🦙 Qwen3 8B, an extra server, is asleep after 20 min idle; the next call that needs it loads it again", EmbeddedLlmText.IdleUnloadedExtraNotice("Qwen3 8B", Twenty));
        Assert.Equal("Put the extra qwen3-8b to sleep after 20 min idle.", EmbeddedLlmText.IdleUnloadedExtraLogLine("qwen3-8b", Twenty));
    }

    [Fact]
    public async Task AnExtra_IsHeld_ByARequestInFlight_ARequestBeforeTheDrain_AndTheScreensWork()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        using var link = await ExtraLinkAsync(session);

        _clients[^1].EnqueueText("one", "two");
        var held = link.Client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]).GetAsyncEnumerator();
        Assert.True(await held.MoveNextAsync());
        _time.Advance(Twenty * 3);
        Assert.Empty(session.UnloadIdleExtras());
        await held.DisposeAsync();                              // its end arms the full minutes from now
        _time.Advance(Twenty);

        // The due fired; a request beginning before the drain withdraws it.
        _clients[^1].EnqueueText("again");
        var again = link.Client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]).GetAsyncEnumerator();
        Assert.True(await again.MoveNextAsync());
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Empty(_embedded.StopExtraCalls);
        await again.DisposeAsync();

        // The screen busy (a turn, a botchat, a Ralph loop between passes): the fire re-arms the full minutes.
        _busy = true;
        _time.Advance(Twenty * 2);
        Assert.Empty(session.UnloadIdleExtras());
        _busy = false;
        _time.Advance(Twenty);
        Assert.Single(session.UnloadIdleExtras());
        Assert.Empty(_embedded.Extras);
    }

    [Fact]
    public async Task AnExtra_TheSetting_LoweredFiresAtOnce_OffArmsNothing_AndABusyGateTriesAgainInAMinute()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        using var link = await ExtraLinkAsync(session);

        _time.Advance(TimeSpan.FromMinutes(6));
        _minutes = TimeSpan.FromMinutes(5);
        session.RearmIdle();                                    // from the last use, never from now: 6 > 5, so at once
        _time.Advance(TimeSpan.FromTicks(1));
        _embedded.StopExtraBusy = true;                         // another extra loading holds the gate
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Equal(["gemma-4-12b"], _embedded.StopExtraCalls);
        _embedded.StopExtraBusy = false;
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(session.UnloadIdleExtras());

        // Off: a new extra's link arms nothing.
        _minutes = TimeSpan.Zero;
        session.RearmIdle();
        int timers = _time.TimerCount;
        using var second = await ExtraLinkAsync2(session);
        Assert.Equal(timers, _time.TimerCount);
        _time.Advance(Twenty * 3);
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Single(_embedded.Extras);
    }

    private async Task<BotLink> ExtraLinkAsync2(LlmSession session)
    {
        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-12b"), BotEmbeddedMode.MultiServer, ExtraOwner.Advisor, CancellationToken.None);
        Assert.Null(problem);
        return link!;
    }

    [Fact]
    public async Task AnExtrasEntry_EndsWithItsServer_KillBotStopAndAStopBehindItsBack()
    {
        using var session = Session();
        await session.ConnectAsync(Embedded(), CancellationToken.None);

        // The kill switch with a request in flight; a new extra of the model starts; the old request's end arms nothing for it.
        using var link = await ExtraLinkAsync(session);
        _clients[^1].EnqueueText("one", "two");
        var held = link.Client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]).GetAsyncEnumerator();
        Assert.True(await held.MoveNextAsync());
        session.KillEmbedded();
        await session.ConnectAsync(Embedded(), CancellationToken.None);
        using var fresh = await ExtraLinkAsync2(session);
        _time.Advance(TimeSpan.FromMinutes(15));
        int timers = _time.TimerCount;
        await held.DisposeAsync();
        Assert.Equal(timers, _time.TimerCount);
        _time.Advance(TimeSpan.FromMinutes(5));                 // the fresh extra's own 20 minutes, from its link
        Assert.Single(session.UnloadIdleExtras());

        // A botchat's end lets go of the bots' extra: its entry and timer go with it.
        using var bot = await ExtraLinkAsync2Bot(session);
        timers = _time.TimerCount;
        Assert.Single(session.StopExtras(ExtraOwner.BotChat));
        Assert.Equal(timers - 1, _time.TimerCount);

        // Stopped behind the session's back (a model removed in /settings): the due drains to nothing, and the entry is gone.
        using var advisor = await ExtraLinkAsync2(session);
        _embedded.StopExtras();
        _time.Advance(Twenty);
        _embedded.StopExtraCalls.Clear();
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Equal(["gemma-4-12b"], _embedded.StopExtraCalls);
        _time.Advance(Twenty * 2);
        Assert.Empty(session.UnloadIdleExtras());
        Assert.Equal(["gemma-4-12b"], _embedded.StopExtraCalls);   // never asked again
    }

    private async Task<BotLink> ExtraLinkAsync2Bot(LlmSession session)
    {
        var (link, problem) = await session.LinkAsync(Embedded("gemma-4-12b"), BotEmbeddedMode.MultiServer, ExtraOwner.BotChat, CancellationToken.None);
        Assert.Null(problem);
        return link!;
    }
}
