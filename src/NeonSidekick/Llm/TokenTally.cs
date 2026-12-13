namespace NeonSidekick.Llm;

/// <summary>
/// One reply of the conversation for <c>/usage</c>'s trend and records (2026-11-27, the user's call): the model that answered, its speed,
/// the wait for a first token a request, the context at its last request, its output and reasoning, and whether a compaction or a
/// <c>/rewind</c> came before it (<see cref="Marked"/>, drawn <c>┆</c>). A reply the server reported nothing for has every figure null:
/// a blank cell, never a 0 bar. <see cref="Number"/> is its place in the conversation, from 1, kept when the list's oldest drop off.
/// <see cref="Seeded"/> (2026-11-27, the last-3 review's #36): restored from the store, so a record it holds is never "new";
/// <see cref="Unsaved"/> (#10): its output isn't in the store (Session logging off, private, a bot outside a session), so the model's
/// written total adds it. Both last with false defaults, so a positional point and record equality keep their meaning.
/// </summary>
public readonly record struct ReplyPoint(string? Model, double? TokensPerSecond, TimeSpan? FirstToken, long? Context, long? Output, long? Reasoning, bool Marked, int Number = 0,
    bool Seeded = false, bool Unsaved = false)
{
    /// <summary>A point from one reply's usage; all null when the reply reported nothing.</summary>
    public static ReplyPoint Of(string? model, TokenUsage usage, long? context, bool marked = false, bool unsaved = false) => usage.IsEmpty
        ? new ReplyPoint(model, null, null, null, null, null, marked, Unsaved: unsaved)
        : new ReplyPoint(model, usage.TokensPerSecond, usage.AverageToFirstToken, context, usage.Output, usage.Reasoning, marked, Unsaved: unsaved);
}

/// <summary>
/// The session's running token counts, three scopes wide: the last reply, the conversation and
/// the process. Owned by the LLM session next to the history, so it outlives a reconnect
/// (<c>/server</c>, <c>/model</c>) the way the conversation does — the hint row alone stops
/// showing the figures until the new model reports (<see cref="HideFromHint"/>); nothing is persisted. Pure:
/// the screen calls <see cref="BeginTurn"/>, feeds every <see cref="TurnEvent.Usage"/> to
/// <see cref="Add"/> and calls <see cref="EndTurn"/> when the reply completed, and resets the
/// conversation scope exactly where it clears the history.
///
/// <para>One lock around every write and every read: the <c>/usage</c> pane can be opened while
/// a turn runs (its tabs are rebuilt on every show, on the key-reading task), and a
/// <see cref="TokenUsage"/> is several words wide.</para>
/// </summary>
public sealed class TokenTally
{
    private readonly object _gate = new();
    private TokenUsage _lastReply;

    // The last reply is the model's before a connect (HideFromHint), until the next report: never promoted to the turn before.
    private bool _lastReplyStale;
    private TokenUsage _previousReply;
    private TimeSpan? _lastKnownWait;
    private TokenUsage _conversation;
    private TokenUsage _session;
    private TokenUsage _lastRequest;
    private TokenUsage _learning;
    private int _learningRequests;
    private TokenUsage _claude;
    private int _claudeRuns;
    private decimal _claudeCost;
    private TokenUsage _bots;
    private int _botRequests;
    private TokenUsage _advisors;
    private int _advisorRequests;
    private readonly List<OtherRun> _advisorRuns = [];
    private TokenUsage _learningApart;
    private int _learningApartRequests;
    private readonly List<OtherRun> _learningApartRuns = [];
    private readonly List<OtherRun> _botRuns = [];
    private TokenUsage _compaction;
    private int _compactionRequests;
    private readonly Dictionary<SideRequest, (TokenUsage Usage, int Requests)> _reviews = [];

    // This run's copies of the in-the-totals counters (2026-11-30, Item #10: with Since launch gone, the totals left are This run and This
    // session, so Side runs' in-the-totals rows count this run's requests and start over with the conversation). The since-launch ones stay:
    // the plan pass meter subtracts Learning from Session across a pass.
    private TokenUsage _conversationLearning;
    private int _conversationLearningRequests;
    private TokenUsage _conversationCompaction;
    private int _conversationCompactionRequests;
    private readonly Dictionary<SideRequest, (TokenUsage Usage, int Requests)> _conversationReviews = [];

    /// <summary>A restored session's saved turns from earlier launches (2026-11-30, Item #10), zero with none; <see cref="ResetConversation"/> clears it.</summary>
    private TokenUsage _earlier;
    private int _unreportedReplies;
    private bool _hintHidden;

    // The conversation's replies for /usage's trend (2026-11-27): capped, a compaction or a /rewind marking the next one, cleared with the conversation.
    private readonly List<ReplyPoint> _replies = [];
    private bool _nextMarked;
    private int _replyNumber;

    /// <summary>The most replies <see cref="Replies"/> keeps, the oldest dropped first.</summary>
    public const int ReplyCap = 200;

    /// <summary>The conversation's replies, oldest first (a snapshot).</summary>
    public IReadOnlyList<ReplyPoint> Replies { get { lock (_gate) { return [.. _replies]; } } }

    /// <summary>
    /// The main turn's reply ended (2026-11-27): a point from <see cref="LastReply"/>, its context the last request's when the reply reported
    /// something (<see cref="BeginTurn"/> keeps the request before, which would read as this reply's). Called whether or not the session is
    /// saved: nothing in the list is written. <paramref name="unsaved"/> (2026-11-27, the last-3 review's #10): the store won't hold this
    /// reply's turn, so the model's written record counts it from here.
    /// </summary>
    public void RecordReply(string? model, bool unsaved = false)
    {
        lock (_gate)
        {
            Push(ReplyPoint.Of(model, _lastReply, _lastReply.IsEmpty ? null : _lastRequest.Total, unsaved: unsaved));
        }
    }

    /// <summary>
    /// A reply counted elsewhere (2026-11-27, a <c>/botchat</c> bot's): its own model and usage, its context when known; <paramref name="unsaved"/>
    /// as <see cref="RecordReply(string?, bool)"/>'s.
    /// </summary>
    public void RecordReply(string? model, TokenUsage usage, long? context, bool unsaved = false)
    {
        lock (_gate)
        {
            Push(ReplyPoint.Of(model, usage, context, unsaved: unsaved));
        }
    }

    /// <summary>
    /// A restored session's earlier launches (2026-11-30, Item #10, the user's pick: Last reply · This run · This session), after its
    /// <see cref="ResetConversation"/>: summed into <see cref="WholeSession"/> only, never into <see cref="Conversation"/> or <see cref="Session"/>.
    /// Kept until the next reset (<c>/clear</c>, <c>/new</c>, another restore, a profile switch); a <c>/rewind</c> doesn't take it back, those
    /// tokens were spent.
    /// </summary>
    public void SeedEarlier(TokenUsage earlier)
    {
        lock (_gate)
        {
            _earlier = earlier;
        }
    }

    /// <summary>This session (2026-11-30): this run's <see cref="Conversation"/> plus the restored session's earlier launches.</summary>
    public TokenUsage WholeSession { get { lock (_gate) { return _earlier + _conversation; } } }

    /// <summary>Whether a restored session's earlier launches are in <see cref="WholeSession"/> (2026-11-30).</summary>
    public bool HasEarlier { get { lock (_gate) { return !_earlier.IsEmpty; } } }

    /// <summary>
    /// A restored conversation's replies (2026-11-27), after its <see cref="ResetConversation"/>: unmarked, numbered in order, and
    /// <see cref="ReplyPoint.Seeded"/> (the last-3 review's #36), the store's already.
    /// </summary>
    public void SeedReplies(IEnumerable<ReplyPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        lock (_gate)
        {
            foreach (var point in points)
            {
                Push(point with { Marked = false, Seeded = true, Unsaved = false });
            }

            _nextMarked = false;
        }
    }

    private void Push(ReplyPoint point)
    {
        _replies.Add(point with { Marked = point.Marked || _nextMarked, Number = ++_replyNumber });
        _nextMarked = false;
        if (_replies.Count > ReplyCap)
        {
            _replies.RemoveAt(0);
        }
    }

    /// <summary>The turn in progress, or the last one that ran. Zero until the first reply.</summary>
    public TokenUsage LastReply { get { lock (_gate) { return _lastReply; } } }

    /// <summary>
    /// The speed the busy row shows as last known (2026-09-25): this turn's once a request of it reported, else the
    /// turn's before it — <see cref="BeginTurn"/> zeroes <see cref="LastReply"/>, and the row would lose its speed
    /// for the whole first request of every turn. Null until a reply streamed with a count. Since 2026-10-26 the idle row
    /// reads it too, and the turn before is the latest that had a speed: a reply of untimed requests alone (a tool call sent
    /// whole, <see cref="TokenUsage.Judged"/>) leaves the one before showing. Forgotten at <see cref="HideFromHint"/>.
    /// </summary>
    public double? LastKnownSpeed { get { lock (_gate) { return _lastReply.TokensPerSecond ?? _previousReply.TokensPerSecond; } } }

    /// <summary>
    /// The latest model request's wait for its first token (2026-12-06, the user's ask: the performance bar's TTFT): set by <see cref="Add"/>
    /// from a request whose wait is known, so a burst or a reply sent whole leaves the one before showing, as <see cref="LastKnownSpeed"/>
    /// does. Kept across <see cref="BeginTurn"/> and <see cref="ResetConversation"/> (still that model's), forgotten at <see cref="HideFromHint"/>.
    /// Null until a request with a known wait.
    /// </summary>
    public TimeSpan? LastKnownWait { get { lock (_gate) { return _lastKnownWait; } } }

    /// <summary>Since launch or the last <see cref="ResetConversation"/>.</summary>
    public TokenUsage Conversation { get { lock (_gate) { return _conversation; } } }

    /// <summary>Since launch; nothing resets it.</summary>
    public TokenUsage Session { get { lock (_gate) { return _session; } } }

    /// <summary>
    /// The most recent model request alone: its prompt plus completion is what the history holds
    /// now, and so the context in use. Not a sum — every request re-sends the whole conversation,
    /// so <see cref="Conversation"/>'s total overstates the context several times over after a few
    /// turns. Kept across <see cref="BeginTurn"/> until the new turn's first report; zero after
    /// <see cref="ResetConversation"/>, the history having gone with it.
    /// </summary>
    public TokenUsage LastRequest { get { lock (_gate) { return _lastRequest; } } }

    /// <summary>Replies of this conversation that completed without a usage report from the server.</summary>
    public int UnreportedReplies { get { lock (_gate) { return _unreportedReplies; } } }

    /// <summary>A turn starts: the last reply's figures make way for it; the last known speed stays the latest reply that had one.</summary>
    public void BeginTurn()
    {
        lock (_gate)
        {
            // Not the old model's reply after a connect (2026-10-26, the review's R2): HideFromHint forgot the turn before, and this would bring it back.
            if (_lastReply.TokensPerSecond is not null && !_lastReplyStale)
            {
                _previousReply = _lastReply;
            }

            _lastReply = TokenUsage.Zero;
            _lastReplyStale = false;
        }
    }

    /// <summary>
    /// Whether the hint row leaves the figures out (2026-10-03, the user's ask): set by <see cref="HideFromHint"/> at an
    /// LLM connect, cleared by the next <see cref="Add"/> or <see cref="ResetConversation"/>.
    /// </summary>
    public bool HintHidden { get { lock (_gate) { return _hintHidden; } } }

    /// <summary>
    /// An LLM connect began (2026-10-03, the user's ask: after a <c>/server</c> switch the row kept reading
    /// <c>27.1k tokens · 82 tok/s</c> through the new model's load and after it — the old model's speed over the old
    /// window). Display only: the counts, <c>/usage</c> and the auto-compact keep <see cref="LastRequest"/>, since the
    /// history crosses the switch and a smaller window must still compact before the next message. The new model's first
    /// report brings the row back. The turn before's speed is forgotten (2026-10-26): <see cref="LastKnownSpeed"/> would bring the
    /// old model's back with a new reply that had none.
    /// </summary>
    public void HideFromHint()
    {
        lock (_gate)
        {
            _hintHidden = true;
            _previousReply = TokenUsage.Zero;
            _lastReplyStale = true;
            _lastKnownWait = null;   // the old model's wait never reads as the new one's (2026-12-06)
        }
    }

    /// <summary>One model request's usage, into every scope.</summary>
    public void Add(TokenUsage usage)
    {
        lock (_gate)
        {
            _hintHidden = false;
            _lastReplyStale = false;
            _lastRequest = usage;
            if (usage.AverageToFirstToken is { } wait)
            {
                _lastKnownWait = wait;
            }

            _lastReply += usage;
            _conversation += usage;
            _session += usage;
        }
    }

    /// <summary>A turn completed (not cancelled, not failed): one with nothing counted is an unreported reply.</summary>
    public void EndTurn()
    {
        lock (_gate)
        {
            if (_lastReply.IsEmpty)
            {
                _unreportedReplies++;
            }
        }
    }

    /// <summary>
    /// The history was compacted (<see cref="ConversationCompactor"/>): the summariser's request,
    /// when there was one and the server reported it, is billed to the conversation and the
    /// session like any other; the last reply's figures stay; the context in use is zeroed — what
    /// the new history costs is only known at the next reply, and a stale figure would fire the
    /// auto-compact again on the very next message.
    /// </summary>
    public void AddCompaction(TokenUsage? usage)
    {
        lock (_gate)
        {
            if (usage is { } reported)
            {
                _conversation += reported;
                _session += reported;
                _compaction += reported;   // Side runs' Compaction row (2026-11-29): a reported summary only, a prune makes no request
                _compactionRequests++;
                _conversationCompaction += reported;
                _conversationCompactionRequests++;
            }

            _lastRequest = TokenUsage.Zero;
            _nextMarked = true;   // the trend's ┆ before the next reply (2026-11-27)
        }
    }

    /// <summary>
    /// The history was cut back (2026-09-30, <c>/rewind</c>): only the context in use is zeroed, as after a compact. What the
    /// shorter history costs is known at the next reply, and the stale figure would fire the auto-compact on the next message.
    /// The billing scopes stay: those requests were really made.
    /// </summary>
    public void ForgetContext()
    {
        lock (_gate)
        {
            _lastRequest = TokenUsage.Zero;
            _nextMarked = true;
        }
    }

    /// <summary>
    /// The trend's <c>┆</c> before the next reply (2026-11-27, the last-3 review's #33), with nothing else touched: a mid-turn prune of the
    /// history (the turn guard's, built without the compactor) changed what the model sees, but the turn's context in use is the next
    /// request's to report.
    /// </summary>
    public void MarkNextReply()
    {
        lock (_gate)
        {
            _nextMarked = true;
        }
    }

    /// <summary>
    /// A skill-learning reflection ran (<c>Skills.SkillLearner</c>): its requests are billed to the
    /// conversation and the session like any other and counted under <see cref="Learning"/> for
    /// <c>/usage</c>; the context in use is <b>not</b> touched — the reflection ran beside the
    /// conversation, and the turn's own figure is what the hint row and the auto-compact read.
    /// Safe from the pool while a turn runs: nothing of the turn's scopes is changed.
    /// </summary>
    public void AddLearning(TokenUsage usage, int requests)
    {
        lock (_gate)
        {
            _conversation += usage;
            _session += usage;
            _learning += usage;
            _learningRequests += requests;
            _conversationLearning += usage;
            _conversationLearningRequests += requests;
        }
    }

    /// <summary>
    /// A side request beside the conversation (2026-11-29, the review of 48472034's #23: the Ralph loop's reviewer): billed to the
    /// conversation and the session like any other, but the last request and the last reply are <b>not</b> touched, so the status bar,
    /// the auto-compact, the Context tab's scale, the last reply's speed and the records keep reading the conversation's own request.
    /// Since 2026-11-29 (the user's ask: every side request named on <c>/usage</c>' Side runs) summed per <paramref name="kind"/> too.
    /// </summary>
    public void AddReview(TokenUsage usage, SideRequest kind)
    {
        lock (_gate)
        {
            _conversation += usage;
            _session += usage;
            var (sum, requests) = _reviews.TryGetValue(kind, out var seen) ? seen : (TokenUsage.Zero, 0);
            _reviews[kind] = (sum + usage, requests + 1);
            var (here, hereRequests) = _conversationReviews.TryGetValue(kind, out var ours) ? ours : (TokenUsage.Zero, 0);
            _conversationReviews[kind] = (here + usage, hereRequests + 1);
        }
    }

    /// <summary>What the compaction summaries that reported cost since launch (2026-11-29).</summary>
    public TokenUsage Compaction { get { lock (_gate) { return _compaction; } } }

    /// <summary>The compaction summaries since launch that reported usage (2026-11-29).</summary>
    public int CompactionRequests { get { lock (_gate) { return _compactionRequests; } } }

    /// <summary>What one kind of side request cost since launch (2026-11-29).</summary>
    public TokenUsage Reviews(SideRequest kind) { lock (_gate) { return _reviews.TryGetValue(kind, out var seen) ? seen.Usage : TokenUsage.Zero; } }

    /// <summary>One kind of side request's count since launch (2026-11-29).</summary>
    public int ReviewRequests(SideRequest kind) { lock (_gate) { return _reviews.TryGetValue(kind, out var seen) ? seen.Requests : 0; } }

    /// <summary>This run's compaction summaries (2026-11-30, Item #10): as <see cref="Compaction"/>, zeroed by <see cref="ResetConversation"/>.</summary>
    public TokenUsage ConversationCompaction { get { lock (_gate) { return _conversationCompaction; } } }

    public int ConversationCompactionRequests { get { lock (_gate) { return _conversationCompactionRequests; } } }

    /// <summary>This run's side requests of one kind (2026-11-30).</summary>
    public TokenUsage ConversationReviews(SideRequest kind) { lock (_gate) { return _conversationReviews.TryGetValue(kind, out var seen) ? seen.Usage : TokenUsage.Zero; } }

    public int ConversationReviewRequests(SideRequest kind) { lock (_gate) { return _conversationReviews.TryGetValue(kind, out var seen) ? seen.Requests : 0; } }

    /// <summary>This run's skill-learning reflections (2026-11-30).</summary>
    public TokenUsage ConversationLearning { get { lock (_gate) { return _conversationLearning; } } }

    public int ConversationLearningRequests { get { lock (_gate) { return _conversationLearningRequests; } } }

    /// <summary>What the skill-learning reflections cost since launch; zero until one ran.</summary>
    public TokenUsage Learning { get { lock (_gate) { return _learning; } } }

    /// <summary>The model requests the reflections made since launch.</summary>
    public int LearningRequests { get { lock (_gate) { return _learningRequests; } } }

    /// <summary>
    /// A <c>/claude</c> run ended (2026-09-27): its tokens and its dollars into their own bucket, since launch, and nowhere
    /// else — they are another model's, on another bill: summed into the conversation they would mislead the context
    /// figures and the auto-compact, which are the local model's.
    /// </summary>
    public void AddClaude(TokenUsage usage, decimal costUsd)
    {
        lock (_gate)
        {
            _claude += usage;
            _claudeRuns++;
            _claudeCost += costUsd;
        }
    }

    /// <summary>What the <c>/claude</c> runs used since launch; zero until one ran.</summary>
    public TokenUsage Claude { get { lock (_gate) { return _claude; } } }

    /// <summary>The <c>/claude</c> runs since launch that reported a result.</summary>
    public int ClaudeRuns { get { lock (_gate) { return _claudeRuns; } } }

    /// <summary>What the <c>/claude</c> runs cost since launch, in US dollars, as the CLI reported it.</summary>
    public decimal ClaudeCostUsd { get { lock (_gate) { return _claudeCost; } } }

    /// <summary>
    /// A <c>/botchat</c> reply ran (2026-10-10, found comparing botchat with the advisors: neither was counted anywhere): its requests
    /// into their own bucket, since launch, and nowhere else, as <see cref="AddClaude"/>'s — a bot may talk through another
    /// profile's server and model, and its view is not this conversation, so summed in they would mislead the context figures and
    /// the auto-compact. Safe from any thread.
    /// </summary>
    /// <remarks>Since 2026-11-29 (the user's ask: Side runs names each bot) a <paramref name="name"/> also sums the bot's run, one per
    /// (name, model, reasoning) in first-use order; without one the total alone.</remarks>
    public void AddBots(TokenUsage usage, int requests, string? name = null, string? model = null, string? reasoning = null)
    {
        lock (_gate)
        {
            _bots += usage;
            _botRequests += requests;
            AddRun(_botRuns, usage, requests, name, model, reasoning);
        }
    }

    /// <summary>Each bot's runs since launch (2026-11-29), first-use order.</summary>
    public IReadOnlyList<OtherRun> BotRuns { get { lock (_gate) { return [.. _botRuns]; } } }

    /// <summary>Each advisor's runs since launch (2026-11-29), first-use order.</summary>
    public IReadOnlyList<OtherRun> AdvisorRuns { get { lock (_gate) { return [.. _advisorRuns]; } } }

    private static void AddRun(List<OtherRun> runs, TokenUsage usage, int requests, string? name, string? model, string? reasoning)
    {
        if (name is null)
        {
            return;
        }

        model ??= "";
        int at = runs.FindIndex(r => string.Equals(r.Name, name, StringComparison.Ordinal) && string.Equals(r.Model, model, StringComparison.Ordinal)
            && string.Equals(r.Reasoning, reasoning, StringComparison.Ordinal));
        if (at < 0)
        {
            runs.Add(new OtherRun(name, model, reasoning, usage, requests));
        }
        else
        {
            runs[at] = runs[at] with { Usage = runs[at].Usage + usage, Requests = runs[at].Requests + requests };
        }
    }

    /// <summary>What the <c>/botchat</c> bots used since launch; zero until a bot's request reported.</summary>
    public TokenUsage Bots { get { lock (_gate) { return _bots; } } }

    /// <summary>The <c>/botchat</c> requests since launch that reported usage.</summary>
    public int BotRequests { get { lock (_gate) { return _botRequests; } } }

    /// <summary>
    /// An advisor answered (2026-10-10, <c>neon_advisor</c> and <c>/advisor</c>): <see cref="AddBots"/>'s shape, for the same reasons —
    /// each advisor talks through its own profile's server and model. Safe from any thread: an advisor runs under a turn's tool call.
    /// </summary>
    public void AddAdvisors(TokenUsage usage, int requests, string? name = null, string? model = null, string? reasoning = null)
    {
        lock (_gate)
        {
            _advisors += usage;
            _advisorRequests += requests;
            AddRun(_advisorRuns, usage, requests, name, model, reasoning);
        }
    }

    /// <summary>
    /// A reflection ran on its <c>Reflection › Profile</c>'s other server or model (2026-12-11, the user's ask): <see cref="AddAdvisors"/>'s shape,
    /// for the same reasons — another profile's server and model, so summed into the conversation it would mislead the context figures. A
    /// reflection on the chat's own server and model goes to <see cref="AddLearning"/> as ever. Safe from any thread.
    /// </summary>
    public void AddLearningApart(TokenUsage usage, int requests, string name, string model, string? reasoning)
    {
        lock (_gate)
        {
            _learningApart += usage;
            _learningApartRequests += requests;
            AddRun(_learningApartRuns, usage, requests, name, model, reasoning);
        }
    }

    /// <summary>What the reflections on another profile's server or model used since launch (2026-12-11).</summary>
    public TokenUsage LearningApart { get { lock (_gate) { return _learningApart; } } }

    /// <summary>Their requests since launch (2026-12-11).</summary>
    public int LearningApartRequests { get { lock (_gate) { return _learningApartRequests; } } }

    /// <summary>Their runs since launch, one per profile, model and reasoning (2026-12-11).</summary>
    public IReadOnlyList<OtherRun> LearningApartRuns { get { lock (_gate) { return [.. _learningApartRuns]; } } }

    /// <summary>What the advisors used since launch; zero until an advisor's request reported.</summary>
    public TokenUsage Advisors { get { lock (_gate) { return _advisors; } } }

    /// <summary>The advisors' requests since launch that reported usage.</summary>
    public int AdvisorRequests { get { lock (_gate) { return _advisorRequests; } } }

    /// <summary>
    /// The conversation was cleared: its scope and the context in use start over; the session's and the last reply's stay. Since 2026-11-30
    /// (Item #10) a restored session's earlier part and this run's side counters go too; the since-launch ones and the apart ones stay.
    /// </summary>
    public void ResetConversation()
    {
        lock (_gate)
        {
            _conversation = TokenUsage.Zero;
            _earlier = TokenUsage.Zero;
            _conversationLearning = TokenUsage.Zero;
            _conversationLearningRequests = 0;
            _conversationCompaction = TokenUsage.Zero;
            _conversationCompactionRequests = 0;
            _conversationReviews.Clear();
            _lastRequest = TokenUsage.Zero;
            _unreportedReplies = 0;
            _hintHidden = false;
            _replies.Clear();
            _nextMarked = false;
            _replyNumber = 0;
        }
    }
}

/// <summary>
/// One advisor's or bot's run since launch (2026-11-29, the user's ask: <c>/usage</c>' Side runs names each advisor and bot): its name (the
/// advisor's profile or the bot's), the model as the request went, the reasoning (null when not known) and what its requests used.
/// </summary>
public sealed record OtherRun(string Name, string Model, string? Reasoning, TokenUsage Usage, int Requests);

/// <summary>The side requests counted in the totals with a row of their own on Side runs (2026-11-29).</summary>
public enum SideRequest
{
    /// <summary>The Ralph loop's reviewer.</summary>
    RalphReviewer,

    /// <summary><c>/favorites suggest</c>'s category suggestions.</summary>
    CategorySuggestions,

    /// <summary>The Skills pane's draft with the model (Item #27).</summary>
    SkillDraft,
}
