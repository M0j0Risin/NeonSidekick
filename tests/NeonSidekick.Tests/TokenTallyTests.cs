using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

public class TokenTallyTests
{
    private static TokenUsage One(long input, long output, double seconds = 1) =>
        new(input, output, input + output, 1, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(seconds));

    [Fact]
    public void Fresh_IsEmptyEverywhere()
    {
        var tally = new TokenTally();

        Assert.True(tally.LastReply.IsEmpty);
        Assert.True(tally.Conversation.IsEmpty);
        Assert.True(tally.Session.IsEmpty);
        Assert.Equal(0, tally.UnreportedReplies);
    }

    [Fact]
    public void HideFromHint_KeepsEveryCount_UntilTheNextReport_OrAReset()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(100, 10));
        tally.EndTurn();
        Assert.False(tally.HintHidden);

        tally.HideFromHint();   // an LLM connect
        Assert.True(tally.HintHidden);
        Assert.Equal(One(100, 10), tally.LastRequest);   // the auto-compact still reads it
        Assert.Equal(One(100, 10), tally.LastReply);
        Assert.Equal(One(100, 10), tally.Conversation);
        Assert.Equal(One(100, 10), tally.Session);

        tally.BeginTurn();
        Assert.True(tally.HintHidden);   // a turn's start is no report
        tally.Add(One(120, 20));
        Assert.False(tally.HintHidden);

        tally.HideFromHint();
        tally.ResetConversation();
        Assert.False(tally.HintHidden);
    }

    /// <summary>2026-10-26: the last known speed is the latest reply that had one, and a connect forgets it.</summary>
    [Fact]
    public void AnUntimedReply_LeavesTheLastKnownSpeed_AtTheReplyBefore_AndHideFromHintForgetsIt()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(100, 40, seconds: 2));   // 20 tok/s
        tally.EndTurn();

        // A reply of one tool call sent whole: untimed.
        tally.BeginTurn();
        tally.Add(new TokenUsage(140, 300, 440, 1, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(4)).Judged(shown: 1));
        tally.EndTurn();
        Assert.Null(tally.LastReply.TokensPerSecond);
        Assert.Equal(20, tally.LastKnownSpeed);

        // The next turn's start: the untimed reply does not take the timed one's place.
        tally.BeginTurn();
        Assert.Equal(20, tally.LastKnownSpeed);

        tally.HideFromHint();   // an LLM connect: the old model's speed never comes back
        Assert.Null(tally.LastKnownSpeed);
        tally.Add(One(200, 30));
        Assert.Equal(30, tally.LastKnownSpeed);
    }

    /// <summary>
    /// TTFT's figure (2026-12-06, the user's ask): the latest request's known wait; an unknown one leaves it, a turn and a /clear keep it, a
    /// connect forgets it.
    /// </summary>
    [Fact]
    public void LastKnownWait_IsTheLatestKnown_KeptByATurnAndAClear_ForgottenByAConnect()
    {
        var tally = new TokenTally();
        Assert.Null(tally.LastKnownWait);
        tally.BeginTurn();
        tally.Add(One(100, 40));   // a 500 ms wait
        Assert.Equal(TimeSpan.FromMilliseconds(500), tally.LastKnownWait);
        tally.Add(new TokenUsage(120, 10, 130, 1, TimeSpan.Zero, TimeSpan.FromSeconds(1), UnknownWaits: 1));   // a burst: wait unknown
        Assert.Equal(TimeSpan.FromMilliseconds(500), tally.LastKnownWait);
        tally.Add(new TokenUsage(150, 10, 160, 1, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromSeconds(2), tally.LastKnownWait);
        tally.EndTurn();

        tally.BeginTurn();
        Assert.Equal(TimeSpan.FromSeconds(2), tally.LastKnownWait);
        tally.ResetConversation();
        Assert.Equal(TimeSpan.FromSeconds(2), tally.LastKnownWait);
        tally.HideFromHint();
        Assert.Null(tally.LastKnownWait);
        tally.Add(One(10, 5));
        Assert.Equal(TimeSpan.FromMilliseconds(500), tally.LastKnownWait);
    }

    [Fact]
    public void AConnect_ThenATurn_NeverBringsTheOldModelsReplyBack()
    {
        // 2026-10-26 (the review's R2): HideFromHint forgot the turn before, but the next BeginTurn promoted the old model's last reply.
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(100, 40, seconds: 2));   // the old model: 20 tok/s
        tally.EndTurn();

        tally.HideFromHint();
        tally.BeginTurn();
        tally.Add(new TokenUsage(140, 300, 440, 1, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(4)).Judged(shown: 1));   // the new one: untimed
        Assert.Null(tally.LastKnownSpeed);
    }

    [Fact]
    public void Turns_SumIntoEveryScope_AndTheLastReplyStartsOver()
    {
        var tally = new TokenTally();

        tally.BeginTurn();
        tally.Add(One(100, 10));   // a tool-call request
        tally.Add(One(120, 30));   // the reply after it
        tally.EndTurn();

        Assert.Equal(One(100, 10) + One(120, 30), tally.LastReply);
        Assert.Equal(2, tally.LastReply.Requests);

        tally.BeginTurn();
        Assert.True(tally.LastReply.IsEmpty);          // the last reply's figures make way
        Assert.Equal(2, tally.Conversation.Requests);  // the conversation's stay
        tally.Add(One(150, 20));
        tally.EndTurn();

        Assert.Equal(One(150, 20), tally.LastReply);
        Assert.Equal(3, tally.Conversation.Requests);
        Assert.Equal(370, tally.Conversation.Input);
        Assert.Equal(tally.Conversation, tally.Session);
        Assert.Equal(0, tally.UnreportedReplies);
    }

    [Fact]
    public void AReasoningCount_ReachesEveryScope_AndTheDashOnlyBeforeOne()
    {
        var tally = new TokenTally();

        tally.BeginTurn();
        tally.Add(One(100, 10));   // a server that counts no thinking
        tally.EndTurn();
        Assert.Null(tally.LastReply.Reasoning);
        Assert.Null(tally.Conversation.Reasoning);

        tally.BeginTurn();
        tally.Add(One(120, 30) with { Reasoning = 25 });
        tally.EndTurn();

        Assert.Equal(25, tally.LastRequest.Reasoning);
        Assert.Equal(25, tally.LastReply.Reasoning);
        Assert.Equal(25, tally.Conversation.Reasoning);   // the one report, not a dash for the mixed sum
        Assert.Equal(25, tally.Session.Reasoning);

        tally.ResetConversation();
        Assert.Null(tally.Conversation.Reasoning);
        Assert.Equal(25, tally.Session.Reasoning);
    }

    [Fact]
    public void ATurnWithNoReport_CountsAsUnreported_OnlyWhenEnded()
    {
        var tally = new TokenTally();

        tally.BeginTurn();   // a cancelled turn: never ended
        tally.BeginTurn();
        tally.EndTurn();     // a completed reply the server said nothing about
        tally.BeginTurn();
        tally.EndTurn();

        Assert.Equal(2, tally.UnreportedReplies);
        Assert.True(tally.Session.IsEmpty);
    }

    [Fact]
    public void ResetConversation_KeepsTheSession_AndTheLastReply()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(100, 10));
        tally.EndTurn();
        tally.BeginTurn();
        tally.EndTurn();

        tally.ResetConversation();

        Assert.True(tally.Conversation.IsEmpty);
        Assert.Equal(0, tally.UnreportedReplies);
        Assert.Equal(One(100, 10), tally.Session);
        Assert.True(tally.LastReply.IsEmpty);   // the unreported one, as it was

        tally.BeginTurn();
        tally.Add(One(50, 5));
        tally.EndTurn();

        Assert.Equal(One(50, 5), tally.Conversation);
        Assert.Equal(One(100, 10) + One(50, 5), tally.Session);
    }

    /// <summary>
    /// The Ralph loop's reviewer (2026-11-29, the review of 48472034's #23): billed to the conversation and the session, but the last
    /// request and the last reply stay the conversation's own, so the status bar, the auto-compact and the Context tab's scale don't read it.
    /// </summary>
    [Fact]
    public void AddReview_Bills_ButLeavesTheLastRequestAndReply()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(100, 10));
        tally.EndTurn();

        tally.AddReview(One(5_000, 3), SideRequest.RalphReviewer);

        Assert.Equal(One(100, 10), tally.LastRequest);
        Assert.Equal(One(100, 10), tally.LastReply);
        Assert.Equal(One(100, 10) + One(5_000, 3), tally.Conversation);
        Assert.Equal(One(100, 10) + One(5_000, 3), tally.Session);
    }

    [Fact]
    public void LastRequest_IsTheLatestAdd_NotASum_AndGoesWithTheConversation()
    {
        var tally = new TokenTally();
        Assert.True(tally.LastRequest.IsEmpty);

        // A tool-calling turn: two requests; the last request is the second alone, the reply their sum.
        tally.BeginTurn();
        tally.Add(One(100, 10));
        tally.Add(One(130, 20));
        tally.EndTurn();
        Assert.Equal(One(130, 20), tally.LastRequest);
        Assert.Equal(One(100, 10) + One(130, 20), tally.LastReply);

        // The next turn starts: the last request stands until it reports (the hint row keeps its share).
        tally.BeginTurn();
        Assert.Equal(One(130, 20), tally.LastRequest);
        tally.EndTurn();
        Assert.Equal(One(130, 20), tally.LastRequest);

        // The history was cleared: nothing is in the context any more.
        tally.ResetConversation();
        Assert.True(tally.LastRequest.IsEmpty);
    }

    [Fact]
    public void AddCompaction_BillsTheConversationAndTheSession_ZeroesTheContext_KeepsTheLastReply()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(4000, 100));
        tally.EndTurn();

        tally.AddCompaction(One(3900, 50, seconds: 2));

        Assert.Equal(One(4000, 100) + One(3900, 50, seconds: 2), tally.Conversation);
        Assert.Equal(2, tally.Session.Requests);
        Assert.Equal(One(4000, 100), tally.LastReply);   // the reply shown is still the last reply
        Assert.True(tally.LastRequest.IsEmpty);          // measured again at the next reply
        Assert.Equal(0, tally.UnreportedReplies);

        // A prune, or a server that reported nothing: nothing billed, the context still zeroed.
        tally.Add(One(500, 20));
        tally.AddCompaction(null);
        Assert.Equal(3, tally.Conversation.Requests);
        Assert.True(tally.LastRequest.IsEmpty);
    }

    [Fact]
    public void AddLearning_BillsTheConversationAndTheSession_CountsItsOwn_LeavesTheContextAndTheLastReply()
    {
        var tally = new TokenTally();
        tally.BeginTurn();
        tally.Add(One(4000, 100));
        tally.EndTurn();
        Assert.Equal(0, tally.LearningRequests);
        Assert.True(tally.Learning.IsEmpty);

        tally.AddLearning(One(3900, 50, seconds: 2) + One(200, 300), requests: 2);

        Assert.Equal(One(4000, 100) + One(3900, 50, seconds: 2) + One(200, 300), tally.Conversation);
        Assert.Equal(tally.Conversation, tally.Session);
        Assert.Equal(One(4000, 100), tally.LastReply);      // the reply shown is still the last reply
        Assert.Equal(One(4000, 100), tally.LastRequest);    // the context in use is the turn's, never the reflection's
        Assert.Equal(2, tally.LearningRequests);
        Assert.Equal(4450, tally.Learning.Total);
        Assert.Equal(0, tally.UnreportedReplies);

        // A reflection the server reported nothing for still counts its request; /clear keeps the session's figure.
        tally.AddLearning(TokenUsage.Zero, requests: 1);
        Assert.Equal(3, tally.ConversationLearningRequests);
        tally.ResetConversation();
        Assert.True(tally.Conversation.IsEmpty);
        Assert.Equal(3, tally.LearningRequests);
        Assert.Equal(4450, tally.Learning.Total);
        Assert.Equal(0, tally.ConversationLearningRequests);   // this run's copy starts over (2026-11-30, Item #10)
        Assert.True(tally.ConversationLearning.IsEmpty);
    }

    /// <summary>
    /// A restored session's earlier launches (2026-11-30, Item #10): in This session only, never in the conversation or the launch; a reset
    /// clears it and this run's side counters, and keeps the since-launch ones and the apart ones.
    /// </summary>
    [Fact]
    public void SeedEarlier_AddsToWholeSessionOnly_AndResetClearsIt()
    {
        var tally = new TokenTally();
        tally.SeedEarlier(One(5000, 400));
        Assert.True(tally.HasEarlier);
        Assert.Equal(One(5000, 400), tally.WholeSession);
        Assert.True(tally.Conversation.IsEmpty);
        Assert.True(tally.Session.IsEmpty);

        tally.BeginTurn();
        tally.Add(One(100, 20));
        tally.EndTurn();
        tally.AddCompaction(One(30, 4));
        tally.AddReview(One(10, 2), SideRequest.RalphReviewer);
        tally.AddBots(One(500, 50), requests: 3);
        Assert.Equal(One(5000, 400) + tally.Conversation, tally.WholeSession);
        Assert.Equal(1, tally.ConversationCompactionRequests);
        Assert.Equal(1, tally.ConversationReviewRequests(SideRequest.RalphReviewer));

        tally.ResetConversation();
        Assert.False(tally.HasEarlier);
        Assert.True(tally.WholeSession.IsEmpty);
        Assert.Equal(0, tally.ConversationCompactionRequests);
        Assert.Equal(0, tally.ConversationReviewRequests(SideRequest.RalphReviewer));
        Assert.Equal(1, tally.CompactionRequests);
        Assert.Equal(1, tally.ReviewRequests(SideRequest.RalphReviewer));
        Assert.Equal(3, tally.BotRequests);
    }

    [Fact]
    public void LastKnownSpeed_IsThisTurnsOnceItReported_ElseTheTurnBefore()
    {
        var tally = new TokenTally();
        Assert.Null(tally.LastKnownSpeed);

        tally.BeginTurn();
        tally.Add(One(100, 40, seconds: 2));   // 20 tok/s
        tally.EndTurn();
        Assert.Equal(20, tally.LastKnownSpeed);

        // A new turn zeroes the last reply, not the speed the busy row shows.
        tally.BeginTurn();
        Assert.True(tally.LastReply.IsEmpty);
        Assert.Equal(20, tally.LastKnownSpeed);

        tally.Add(One(200, 30, seconds: 1));   // 30 tok/s
        Assert.Equal(30, tally.LastKnownSpeed);

        // A turn with nothing reported keeps the one before it.
        tally.EndTurn();
        tally.BeginTurn();
        tally.EndTurn();
        tally.BeginTurn();
        Assert.Equal(30, tally.LastKnownSpeed);
    }

    /// <summary>
    /// The bots and the advisors (2026-10-10): each its own bucket, since launch, and nowhere else — another profile's server and
    /// model, another view than this conversation — so the context figures, the hint row and the auto-compact stay this chat's.
    /// </summary>
    [Fact]
    public void BotsAndAdvisors_AreBucketsOfTheirOwn_NeverTheConversations()
    {
        var tally = new TokenTally();

        tally.AddBots(One(1000, 50), 1);
        tally.AddBots(One(2000, 25), 2);
        tally.AddAdvisors(One(300, 40), 2);

        Assert.Equal(3, tally.BotRequests);
        Assert.Equal(3000, tally.Bots.Input);
        Assert.Equal(75, tally.Bots.Output);
        Assert.Equal(2, tally.AdvisorRequests);
        Assert.Equal(340, tally.Advisors.Total);
        Assert.True(tally.Conversation.IsEmpty);
        Assert.True(tally.Session.IsEmpty);
        Assert.True(tally.LastRequest.IsEmpty);
    }

    // ── The reply list (2026-11-27, /usage's trend and records) ─────────────

    private static void Reply(TokenTally tally, TokenUsage? usage, string model = "m")
    {
        tally.BeginTurn();
        if (usage is { } u)
        {
            tally.Add(u);
        }

        tally.EndTurn();
        tally.RecordReply(model);
    }

    [Fact]
    public void RecordReply_TakesTheReplysFigures_AndAnUnreportedOneIsAllNull_NeverThePreviousContext()
    {
        var tally = new TokenTally();
        Reply(tally, One(100, 40, seconds: 2));
        Reply(tally, null);

        var replies = tally.Replies;
        Assert.Equal(2, replies.Count);
        Assert.Equal(("m", 20.0, 140L, 40L), (replies[0].Model, replies[0].TokensPerSecond, replies[0].Context, replies[0].Output));
        Assert.Equal(TimeSpan.FromMilliseconds(500), replies[0].FirstToken);
        Assert.Equal(new ReplyPoint("m", null, null, null, null, null, false, 2), replies[1]);   // not the first's 140
        Assert.Equal([1, 2], replies.Select(r => r.Number));
    }

    [Fact]
    public void ACompaction_OrAForget_MarksTheNextReply_AndAResetClearsTheList()
    {
        var tally = new TokenTally();
        Reply(tally, One(10, 5));
        tally.AddCompaction(null);
        Reply(tally, One(10, 5));
        Reply(tally, One(10, 5));
        tally.ForgetContext();
        Reply(tally, One(10, 5));

        Assert.Equal([false, true, false, true], tally.Replies.Select(r => r.Marked));

        tally.ResetConversation();
        Assert.Empty(tally.Replies);
    }

    [Fact]
    public void TheList_KeepsTheNewestUpToItsCap()
    {
        var tally = new TokenTally();
        for (int i = 0; i < TokenTally.ReplyCap + 5; i++)
        {
            Reply(tally, One(10, 5));
        }

        var replies = tally.Replies;
        Assert.Equal(TokenTally.ReplyCap, replies.Count);
        Assert.Equal(6, replies[0].Number);   // the five oldest dropped
    }

    [Fact]
    public void ASeed_IsUnmarked_AndTheNextLiveReplyFollowsItUnmarked()
    {
        var tally = new TokenTally();
        tally.AddCompaction(null);
        tally.ResetConversation();
        tally.SeedReplies([new ReplyPoint("a", 10, null, 100, 5, null, true), new ReplyPoint("b", 12, null, 120, 6, null, false)]);
        Reply(tally, One(10, 5), "b");

        var replies = tally.Replies;
        Assert.Equal(["a", "b", "b"], replies.Select(r => r.Model));
        Assert.All(replies, r => Assert.False(r.Marked));
        Assert.Equal([1, 2, 3], replies.Select(r => r.Number));
    }

    [Fact]
    public void ABotsReply_IsAPointWithItsOwnModel_AndNoContext()
    {
        var tally = new TokenTally();
        tally.RecordReply("bot-model", One(30, 12), null);

        var point = Assert.Single(tally.Replies);
        Assert.Equal(("bot-model", (long?)null, (long?)12), (point.Model, point.Context, point.Output));
        Assert.False(point.Unsaved);
        tally.RecordReply("bot-model", One(30, 12), null, unsaved: true);
        Assert.True(tally.Replies[^1].Unsaved);
    }

    /// <summary>
    /// A seed is the store's (2026-11-27, the last-3 review's #36): every point <see cref="ReplyPoint.Seeded"/> and none unsaved; a live reply
    /// after it is neither seeded nor, unless said, unsaved (#10).
    /// </summary>
    [Fact]
    public void ASeed_IsSeeded_AndALiveReplyCarriesItsUnsavedFlag()
    {
        var tally = new TokenTally();
        tally.SeedReplies([new ReplyPoint("a", 10, null, 100, 5, null, false, Unsaved: true)]);
        Reply(tally, One(10, 5), "a");
        tally.BeginTurn();
        tally.Add(One(10, 5));
        tally.EndTurn();
        tally.RecordReply("a", unsaved: true);

        var replies = tally.Replies;
        Assert.Equal([true, false, false], replies.Select(r => r.Seeded));
        Assert.Equal([false, false, true], replies.Select(r => r.Unsaved));
    }

    /// <summary>
    /// A mid-turn prune marks the next reply (2026-11-27, the last-3 review's #33) and leaves every figure alone: the context in use is the
    /// next request's to report.
    /// </summary>
    [Fact]
    public void MarkNextReply_MarksTheNextReplyOnly_AndKeepsTheContext()
    {
        var tally = new TokenTally();
        Reply(tally, One(100, 40));
        var before = tally.LastRequest;
        tally.MarkNextReply();
        Assert.Equal(before, tally.LastRequest);
        Reply(tally, One(10, 5));
        Reply(tally, One(10, 5));

        Assert.Equal([false, true, false], tally.Replies.Select(r => r.Marked));
    }
}
