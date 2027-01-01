using System.Globalization;
using System.Text;
using NeonSidekick.Llm;
using NeonSidekick.Skills;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// The words for the token tally: the <c>/usage</c> info pane, the same as plain lines for a console without the pane, and the hint-row part.
/// Pure statics, every string pinned; invariant culture throughout. 2026-09-28, the user's call: the Notes tab (how the figures are measured)
/// is gone and the Tokens tab is named Statistics, the pane's one tab. Since 2026-11-27 (the user's calls) the Statistics and Context tabs are
/// one, titled Context (<see cref="StatisticsLayout"/>): the meter, the breakdown, the trend, the token table and the records.
/// </summary>
public static partial class UsageText
{
    /// <summary>The info pane's strip label (the glyph since later on 2026-09-21; the toolbar wears it for the pane too since 2026-09-29).</summary>
    public const string Label = ChatScreen.UsageToolGlyph + " Usage";

    /// <summary>The Tokens section before any reply reports usage; <c>(no tokens counted yet)</c> until 2026-12-07 (the user's call, in step with <see cref="NothingSentYet"/>). Pinned.</summary>
    public const string NothingCounted = "(no tokens counted)";
    public const string LastReplyUnreported = "(last reply: no usage reported)";

    /// <summary>The four section headings, in pane order.</summary>
    public const string ContextHeading = "Context";
    public const string LastReplyHeading = "Last reply";

    /// <summary>The card's summed sections (2026-11-30, Item #10: <c>This conversation</c> and <c>Since launch</c> until then), as the pane's columns.</summary>
    public const string ConversationHeading = "This run";
    public const string SessionHeading = "This session";

    /// <summary>The Context section's rows.</summary>
    public const string WindowLabel = "Window";
    public const string InUseLabel = "In use";
    public const string UsedLabel = "Used";

    /// <summary>Beside the Context heading, and the Window row's value, when no server tier and no setting named the window.</summary>
    public const string WindowUnknown = "unknown";

    internal const string Sep = " · ";

    // ── The token scopes (the Context tab's table, the Web UI's card) ──────────────────────────────────────────────────

    /// <summary>
    /// The share of the window in use, rounded to a whole percent; null without a window or with
    /// nothing in use. Over 100 is possible after a server-side trim and shown as is.
    /// </summary>
    public static int? Percent(long inUse, ContextLength? window) =>
        window is { Tokens: > 0 } w && inUse > 0 ? (int)Math.Round(inUse * 100d / w.Tokens) : null;

    /// <summary><c>38%</c>.</summary>
    public static string PercentText(int percent) => percent.ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>The Context section's rows: the window (or <see cref="WindowUnknown"/>), the tokens in use when any, the share when both are known. Pinned.</summary>
    public static IReadOnlyList<(string Label, string Value)> ContextRows(TokenTally tally, ContextLength? window)
    {
        ArgumentNullException.ThrowIfNull(tally);
        var rows = new List<(string, string)>(3)
        {
            (WindowLabel, window is { } w ? N0(w.Tokens) : WindowUnknown),
        };
        long inUse = tally.LastRequest.Total;
        if (inUse > 0)
        {
            rows.Add((InUseLabel, N0(inUse)));
        }

        if (Percent(inUse, window) is { } percent)
        {
            rows.Add((UsedLabel, PercentText(percent)));
        }

        return rows;
    }

    /// <summary>
    /// The reasoning count as shown: <c>1,234</c> when the server or <c>/tokenize</c> counted it, <c>~1,234</c> when the app guessed it by the
    /// characters or a part of the sum (2026-09-29, the busy row's <see cref="EstimateMark"/>; only the guess since
    /// 2026-12-07, the user's pick), null when neither.
    /// </summary>
    public static string? ReasoningValue(TokenUsage usage) =>
        usage.Reasoning is { } count ? (usage.ReasoningEstimated ? EstimateMark : "") + N0(count) : null;

    /// <summary>
    /// The token table's row of the reasoning tokens (2026-11-28, Item #2 of the /usage cleanup, the user's call: "Reasoning" here and
    /// "Thinking" on the breakdown read as two things; one word for both). Pinned.
    /// </summary>
    public const string ThinkingRowLabel = "Thinking";

    /// <summary>The Thinking row's value when no request in the scope reported a count — the row is always there (the user's call 2026-09-14).</summary>
    public const string NoReasoningReport = "—";

    /// <summary>
    /// One scope's rows for the Context tab's token table and the Web UI's card: label and value. The last reply's wait is the sum over its
    /// requests; an aggregate (<paramref name="averaged"/>) shows the wait per request, the way its
    /// speed is over every request's streaming (2026-09-17). Pinned.
    /// </summary>
    /// <remarks>
    /// Since 2026-11-30 (Item #12, the user's ask) the cache is two rows, <see cref="CacheReadLabel"/> and <see cref="CacheWriteLabel"/>: with
    /// a null flag a row shows when its own figure is above 0; with a value the caller decides for every column (a reported 0 shows <c>0</c>,
    /// no report <see cref="NoFigureCell"/>).
    /// </remarks>
    public static IReadOnlyList<(string Label, string Value)> Rows(TokenUsage usage, bool averaged, bool? cacheRead = null, bool? cacheWrite = null)
    {
        var rows = new List<(string, string)>(7)
        {
            ("Total", N0(usage.Total)),
            ("Prompt", N0(usage.Input)),
            ("Completion", N0(usage.Output)),
            (ThinkingRowLabel, ReasoningValue(usage) ?? NoReasoningReport),
            ("Requests", N0(usage.Requests)),
        };
        if (cacheRead ?? (usage.CacheRead ?? 0) > 0)
        {
            rows.Add((CacheReadLabel, CacheReadValue(usage) ?? NoFigureCell));
        }

        if (cacheWrite ?? (usage.CacheWrite ?? 0) > 0)
        {
            rows.Add((CacheWriteLabel, CacheWriteValue(usage) ?? NoFigureCell));
        }

        if (usage.CostUsd is { } cost)
        {
            rows.Add((CostLabel, global::NeonSidekick.Claude.ClaudeText.Dollars(cost)));
        }

        if (Wait(usage, averaged) is { } wait)
        {
            rows.Add(("Time to first token", Seconds(wait)));
        }

        if (usage.TokensPerSecond is { } speed)
        {
            rows.Add(("Speed", Speed(speed, 1)));
        }

        return rows;
    }

    /// <summary>
    /// What the old Statistics tab showed, the Web UI's usage card still does, before it is drawn (2026-10-16, so the Web UI's usage card shows the same and its words can't drift): the
    /// Context section first (its note the window's source), then, once anything was counted, the last reply, this conversation and the launch
    /// with the extras (skill learning, <c>/claude</c>, the bots, the advisors) under it. While nothing was counted (<see cref="UsageSections.NothingYet"/>)
    /// the extras stand apart (<see cref="UsageSections.Apart"/>); with no window and no extras either, <see cref="UsageSections.Nothing"/>. Pure.
    /// </summary>
    public static UsageSections Sections(TokenTally tally, ContextLength? window, IReadOnlyList<(string Label, string Value)>? planLimits = null)
    {
        ArgumentNullException.ThrowIfNull(tally);
        var apart = ApartRows(tally);
        var extra = InTotalsRows(tally);   // every side request named (2026-11-29): skill learning, compaction, the reviewer, suggestions, drafts
        extra.AddRange(apart);
        // The Context section first: the window is known before anything was counted, and its note is the source — where the figure came from.
        var sections = new List<UsageSection> { new(ContextHeading, window?.Source ?? WindowUnknown, ContextRows(tally, window)) };
        // Since 2026-11-30 (Items #10 and #12): This run and This session as the pane's columns, the cache's two rows by flags over the three,
        // and the extras in a Side runs section of their own, as the pane has them (they're not this session's).
        var whole = tally.WholeSession;
        bool cacheRead = new[] { tally.LastReply, tally.Conversation, whole }.Any(u => (u.CacheRead ?? 0) > 0);
        bool cacheWrite = new[] { tally.LastReply, tally.Conversation, whole }.Any(u => (u.CacheWrite ?? 0) > 0);
        IReadOnlyList<(string, string)> RowsOf(TokenUsage usage, bool averaged) => usage.IsEmpty ? [] : Rows(usage, averaged, cacheRead, cacheWrite);
        if (!whole.IsEmpty)
        {
            sections.Add(new(LastReplyHeading, tally.LastReply.IsEmpty && !tally.Conversation.IsEmpty ? NoReportNote : "", RowsOf(tally.LastReply, averaged: false)));
            // No SummedNote on the pane's two summed headings since 2026-10-12 (the user's call); the plain lines keep it.
            sections.Add(new(ConversationHeading, tally.UnreportedReplies > 0 ? Unreported(tally.UnreportedReplies) : "", RowsOf(tally.Conversation, averaged: true)));
            var wholeRows = RowsOf(whole, averaged: true);
            if (tally.HasEarlier)
            {
                wholeRows = [.. wholeRows.Select(r => NotStoredRows.Contains(r.Item1) ? (r.Item1, NoFigureCell) : r)];
            }

            sections.Add(new(SessionHeading, "", wholeRows));
        }

        // The Claude Code plan's limits (2026-12-11, the user's ask): after the token sections, before Side runs, once any process reported them.
        bool plan = planLimits is { Count: > 0 };
        if (plan)
        {
            sections.Add(new(global::NeonSidekick.Claude.ClaudeCliText.PlanLimitsHeading, "", planLimits!));
        }

        if (!whole.IsEmpty && extra.Count > 0)
        {
            sections.Add(new(SideRunsHeading, "", extra));
        }

        bool nothingYet = whole.IsEmpty;
        return new UsageSections(sections, nothingYet ? extra : [], nothingYet, nothingYet && window is null && apart.Count == 0 && !plan);
    }

    /// <summary>The label column's width on the token sections: the widest label any section shows (2026-10-10). Pure.</summary>
    public static int LabelWidth(IEnumerable<(string Label, string Value)> rows) => rows.Select(r => r.Label.Length).DefaultIfEmpty(0).Max();

    /// <summary>A section's rows as two columns, the labels <paramref name="width"/> wide, indented under its rule.</summary>
    private static IRenderable Body(IReadOnlyList<(string Label, string Value)> rows, int width)
    {
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().Width(width).PadRight(SlashCommands.HelpColumnGap))
            .AddColumn(new GridColumn().PadRight(0));
        foreach (var (label, value) in rows)
        {
            grid.AddRow(new Text(label, Theme.AccentSecondary), new Text(value, Theme.Body));
        }

        return new Indented(grid, SystemPromptSummary.BodyIndent);
    }

    /// <summary>
    /// The rows of the prompt tokens the cache served and took (2026-09-27, the Anthropic API; one <c>Cache</c> row reading
    /// <c>12,000 read · 1,500 written</c> until 2026-11-30, the user's ask: a local server never writes, so <c>· 0 written</c> was noise). Pinned.
    /// </summary>
    public const string CacheReadLabel = "Cache read";

    public const string CacheWriteLabel = "Cache write";

    /// <summary>The row of what the scope cost (2026-09-27, the Anthropic API at its list price), shown once a request was priced. Pinned.</summary>
    public const string CostLabel = "Cost";

    /// <summary>The cache's read figure (2026-11-30, Item #12): <c>12,000</c>, a reported 0 too; null with no report. Pinned.</summary>
    public static string? CacheReadValue(TokenUsage usage) => usage.CacheRead is { } read ? N0(read) : null;

    /// <summary>The cache's write figure (2026-11-30, Item #12): as <see cref="CacheReadValue"/>.</summary>
    public static string? CacheWriteValue(TokenUsage usage) => usage.CacheWrite is { } written ? N0(written) : null;

    /// <summary>The row that says what the <c>/claude</c> runs used since launch. Pinned.</summary>
    public const string ClaudeLabel = "Claude";

    /// <summary><c>2 runs · 12,506 in · 250 out · $0.0512</c>: the runs, their tokens and their cost as the CLI reported it. Pinned.</summary>
    public static string ClaudeValue(TokenTally tally)
    {
        ArgumentNullException.ThrowIfNull(tally);
        var usage = tally.Claude;
        return Plural(tally.ClaudeRuns, "run", "runs") + Sep + N0(usage.Input) + " in" + Sep + N0(usage.Output) + " out" + Sep + global::NeonSidekick.Claude.ClaudeText.Dollars(tally.ClaudeCostUsd);
    }

    /// <summary>
    /// The rows of what ran apart from this chat's figures, each shown once it counted something: the <c>/claude</c> runs, the
    /// <c>/botchat</c> bots and the advisors (the last two 2026-10-10). Pure.
    /// </summary>
    /// <remarks>Since 2026-11-29 (the user's ask and picks) the bots' and the advisors' totals each have a row a run under them, indented
    /// (<see cref="SubRowIndent"/>): the name, model, reasoning, the requests, in, out and tok/s (<see cref="OtherRunValue"/>).</remarks>
    private static List<(string Label, string Value)> ApartRows(TokenTally tally)
    {
        var rows = new List<(string, string)>(3);
        if (tally.ClaudeRuns > 0)
        {
            rows.Add((ClaudeLabel, ClaudeValue(tally)));
        }

        if (tally.BotRequests > 0)
        {
            rows.Add((BotsLabel, ApartValue(tally.BotRequests, tally.Bots)));
            rows.AddRange(tally.BotRuns.Select(run => (SubRowIndent + run.Name, OtherRunValue(run))));
        }

        if (tally.AdvisorRequests > 0)
        {
            rows.Add((AdvisorsLabel, ApartValue(tally.AdvisorRequests, tally.Advisors)));
            rows.AddRange(tally.AdvisorRuns.Select(run => (SubRowIndent + run.Name, OtherRunValue(run))));
        }

        // Reflections on another profile's server or model (2026-12-11, Reflection › Profile): apart, the profile a row under them.
        if (tally.LearningApartRequests > 0)
        {
            rows.Add((LearningApartLabel, ApartValue(tally.LearningApartRequests, tally.LearningApart)));
            rows.AddRange(tally.LearningApartRuns.Select(run => (SubRowIndent + run.Name, OtherRunValue(run))));
        }

        return rows;
    }

    /// <summary>The indent of an advisor's or bot's row under its total (2026-11-29).</summary>
    public const string SubRowIndent = "  ";

    /// <summary>The widest model name an advisor's or bot's row keeps; longer ones are cut in the middle (2026-11-29).</summary>
    private const int OtherRunModelCells = 32;

    /// <summary>
    /// An advisor's or bot's row (2026-11-29, the user's ask): <c>qwen3.8-27b · high · 2 requests · 24,846 in · 1,325 out · 118 tok/s</c>; the
    /// reasoning left out when not known, the speed when no request reported one. Pinned.
    /// </summary>
    public static string OtherRunValue(OtherRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var parts = new List<string>(4);
        if (run.Model.Length > 0)
        {
            parts.Add(CutMiddle(run.Model, OtherRunModelCells));
        }

        if (!string.IsNullOrEmpty(run.Reasoning))
        {
            parts.Add(run.Reasoning);
        }

        parts.Add(ApartValue(run.Requests, run.Usage));
        if (run.Usage.TokensPerSecond is { } speed)
        {
            parts.Add(Speed(speed, 0));
        }

        return string.Join(Sep, parts);
    }

    /// <summary>The note after an in-the-totals row's tokens (2026-11-29): its requests are summed into the conversation's figures.</summary>
    public const string InTotalsNote = "(in the totals)";

    /// <summary>The in-the-totals rows' labels (2026-11-29, the user's picks: every side request named). Pinned.</summary>
    public const string CompactionLabel = "Compaction";

    public const string RalphReviewerLabel = "Ralph reviewer";

    public const string CategorySuggestionsLabel = "Category suggestions";

    public const string SkillDraftsLabel = "Skill drafts";

    /// <summary><c>3 requests · 9,860 tokens (in the totals)</c> (2026-11-29). Pinned.</summary>
    public static string InTotalsValue(int requests, TokenUsage usage) =>
        Plural(requests, "request", "requests") + Sep + N0(usage.Total) + " tokens " + InTotalsNote;

    /// <summary>
    /// The side requests counted in the totals, each once it counted something (2026-11-29, the user's picks): skill learning, compaction,
    /// the Ralph reviewer, the category suggestions and the skill drafts, in that order. Since 2026-11-30 (Item #10) this run's requests:
    /// with Since launch gone the totals left are This run and This session, so the rows start over with the conversation. Pure.
    /// </summary>
    private static List<(string Label, string Value)> InTotalsRows(TokenTally tally)
    {
        var rows = new List<(string, string)>(5);
        if (tally.Conversation.IsEmpty)
        {
            return rows;
        }

        if (tally.ConversationLearningRequests > 0)
        {
            rows.Add((LearningLabel, LearningValue(tally)));
        }

        if (tally.ConversationCompactionRequests > 0)
        {
            rows.Add((CompactionLabel, InTotalsValue(tally.ConversationCompactionRequests, tally.ConversationCompaction)));
        }

        foreach (var (kind, label) in new[] { (SideRequest.RalphReviewer, RalphReviewerLabel), (SideRequest.CategorySuggestions, CategorySuggestionsLabel), (SideRequest.SkillDraft, SkillDraftsLabel) })
        {
            int requests = tally.ConversationReviewRequests(kind);
            if (requests > 0)
            {
                rows.Add((label, InTotalsValue(requests, tally.ConversationReviews(kind))));
            }
        }

        return rows;
    }

    /// <summary>The row that says what the <c>/botchat</c> bots used since launch (2026-10-10). Pinned.</summary>
    public const string BotsLabel = "Botchat";

    /// <summary>The row that says what the advisors used since launch (2026-10-10). Pinned.</summary>
    public const string AdvisorsLabel = "Advisors";

    /// <summary><c>3 requests · 12,506 in · 250 out</c>: requests on servers of their own, so in and out apart and no cost (2026-10-10). Pinned.</summary>
    public static string ApartValue(int requests, TokenUsage usage) =>
        Plural(requests, "request", "requests") + Sep + N0(usage.Input) + " in" + Sep + N0(usage.Output) + " out";

    /// <summary>The Side runs row that says what the skill-learning reflections cost, shown only once one ran. Pinned.</summary>
    public const string LearningLabel = "Skill learning";

    /// <summary>The apart row of the reflections run on another profile's server or model (2026-12-11, Reflection › Profile). Pinned.</summary>
    public const string LearningApartLabel = "Reflection profile";

    /// <summary>
    /// <c>2 requests · 4,120 tokens</c>: the reflections' requests and their total, part of the totals (since 2026-11-30, Item #10, this run's:
    /// part of This run and This session; the launch section's until then). Pinned.
    /// </summary>
    public static string LearningValue(TokenTally tally)
    {
        ArgumentNullException.ThrowIfNull(tally);
        return InTotalsValue(tally.ConversationLearningRequests, tally.ConversationLearning);   // the note since 2026-11-29 (Side runs)
    }

    /// <summary>Beside the last reply's heading when the server said nothing about it.</summary>
    public const string NoReportNote = "no usage reported";

    /// <summary>
    /// In the plain lines' conversation and launch totals: they add every request up, the re-sent history counted each time — a
    /// cost figure, not the context (that is the Context section). Beside the pane's two headings too until 2026-10-12, when the
    /// user had it taken off there.
    /// </summary>
    public const string SummedNote = "every request summed";

    // ── The Context tab (2026-11-01) ────────────────────────────────────────

    /// <summary>
    /// The first tab's title (2026-11-01, feature idea #1, the second tab then): what fills the context window. Since 2026-11-27 the merged tab's
    /// (the user's call, over "Statistics" and "Stats"); <c>/usage</c> and <c>/usage context</c> open the pane on it.
    /// </summary>
    public const string ContextTabTitle = "Context";

    /// <summary>The Context tab's index among <c>/usage</c>'s tabs: the first since the merge (2026-11-27).</summary>
    public const int ContextTabIndex = 0;

    /// <summary>Whether <c>/usage</c>'s words are <see cref="ContextWord"/> alone (trimmed, any case): without the pane it prints the breakdown alone.</summary>
    public static bool IsContextWord(string args) => string.Equals((args ?? "").Trim(), ContextWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The word <c>/usage context</c> takes. Pinned.</summary>
    public const string ContextWord = "context";

    /// <summary>The argument list's note beside <see cref="ContextWord"/>.</summary>
    public const string ContextWordNote = "what fills the context window";

    // ── The tabs from /sys (2026-11-07, the user's ask: one pane for what the model is sent) ──

    /// <summary>
    /// The Prompt tab's index among <c>/usage</c>'s tabs (2026-11-07): the system message, <c>/sys</c>' first tab until then. The third from
    /// 2026-11-28 (Item #6 of the /usage cleanup, the user's ask: the two usage tabs together, Bench second), 1 until then; the fourth since
    /// 2026-12-04 (the Sessions tab after Context), as every System leaf moved one on; the fifth since 2026-12-06, the Database tab before it.
    /// </summary>
    public const int PromptTabIndex = 4;

    /// <summary>The Tools tab's index (2026-11-07): the tools the next turn offers, <c>/sys</c>' second tab until then; the sixth since 2026-12-06 (the Database tab).</summary>
    public const int ToolsTabIndex = 5;

    /// <summary>The Skills tab's index (2026-11-07): the skills catalog, a section of <c>/sys</c>' Prompt tab until then; the seventh since 2026-12-06 (the Database tab).</summary>
    public const int SkillsTabIndex = 6;

    /// <summary>
    /// The Memory tab's index (2026-11-28, Item #9 of the /usage cleanup, the user's call): what memory sends and costs, read-only; a section of
    /// the Prompt tab until then. System's fourth sub-tab; one on since 2026-12-06 (the Database tab).
    /// </summary>
    public const int MemoryTabIndex = 7;

    /// <summary>
    /// The Project tab's index (2026-11-28, Item #18 of the /usage cleanup, the user's ask): the working folder's notes file, read-only; a
    /// section of the Prompt tab until then. System's fifth sub-tab; one on since 2026-12-06 (the Database tab).
    /// </summary>
    public const int ProjectTabIndex = 8;

    /// <summary>
    /// The root tab that holds Prompt, Tools, Skills, Memory and Project as sub-tabs (2026-11-28, Item #19 of the /usage cleanup, the user's
    /// call): the root strip reads <c>Context · Bench · Automata</c>, what this conversation uses, what each model scored, and what makes up the
    /// request the model gets (<c>Context · Sessions · Bench · Automata</c> since 2026-12-04, <c>Context · Sessions · Database · Bench · Automata</c>
    /// since 2026-12-06). <c>System</c> since 2026-12-13 (the user's ask), <c>Automata</c> until then, no alias. Pinned.
    /// </summary>
    public const string SystemTabTitle = "System";

    /// <summary>A part's heading on the System tab without the pane (2026-11-29, the review of 48472034's #34): <c>System › Memory</c>.</summary>
    public static string SystemPartTitle(string title) => SystemTabTitle + " › " + title;

    /// <summary>The word <c>/usage system</c> takes (2026-11-28; <c>automata</c> until 2026-12-13, no alias): the System tab on its first sub-tab. Pinned.</summary>
    public const string SystemWord = "system";

    /// <summary>The argument list's note beside <see cref="SystemWord"/>.</summary>
    public const string SystemWordNote = "what makes up the request: prompt, tools, skills, memory, project";

    /// <summary>Whether <c>/usage</c>'s words are <see cref="SystemWord"/> alone: without the pane it prints every sub-tab's lines.</summary>
    public static bool IsSystemWord(string args) => string.Equals((args ?? "").Trim(), SystemWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The word <c>/usage prompt</c> takes (2026-11-07). Pinned.</summary>
    public const string PromptWord = "prompt";

    /// <summary>The argument list's note beside <see cref="PromptWord"/>.</summary>
    public const string PromptWordNote = "the system prompt the next turn sends";

    /// <summary>The word <c>/usage tools</c> takes (2026-11-07). Pinned.</summary>
    public const string ToolsWord = "tools";

    /// <summary>The argument list's note beside <see cref="ToolsWord"/>.</summary>
    public const string ToolsWordNote = "the tools the next turn offers";

    /// <summary>The word <c>/usage skills</c> takes (2026-11-07). Pinned.</summary>
    public const string SkillsWord = "skills";

    /// <summary>The argument list's note beside <see cref="SkillsWord"/>.</summary>
    public const string SkillsWordNote = "the skills the next turn offers";

    /// <summary>The word <c>/usage memory</c> takes (2026-11-28, Item #9). Pinned.</summary>
    public const string MemoryWord = "memory";

    /// <summary>The argument list's note beside <see cref="MemoryWord"/>.</summary>
    public const string MemoryWordNote = "what memory the next turn sends";

    /// <summary>The Memory tab's part of the plain hint (2026-11-28, Item #9): it is read-only. Pinned by the hint's fit test.</summary>
    public const string MemoryManageHint = "/memory to manage";

    /// <summary>The word <c>/usage project</c> takes (2026-11-28, Item #18). Pinned.</summary>
    public const string ProjectWord = "project";

    /// <summary>The argument list's note beside <see cref="ProjectWord"/>.</summary>
    public const string ProjectWordNote = "the project notes the next turn sends";


    /// <summary>The Project tab's part of the plain hint (2026-11-28, Item #18): it is read-only. Pinned by the hint's fit test.</summary>
    public const string ProjectHint = "/code init to draft";

    /// <summary>The refusal of any other argument (the three words from <c>/sys</c> since 2026-11-07; its three files' words from 2026-12-12 until 2026-12-19, <c>/profile</c>'s since). Pinned.</summary>
    public const string UsageError = "/usage takes context, sessions, database, bench, system (or its prompt, tools, skills, memory or project) or sysprompt, or nothing for the pane.";   // in tab order since 2026-11-28; Automata's sub-tabs in parentheses since Item #19; sessions since 2026-12-04, database since 2026-12-06

    // ── /usage sysprompt (2026-11-23, the user's ask: the word theirs, over "export") ─────────────

    /// <summary>The word that writes the next request to a Markdown file. Pinned.</summary>
    public const string SyspromptWord = "sysprompt";

    /// <summary>The argument list's note beside <see cref="SyspromptWord"/>.</summary>
    public const string SyspromptWordNote = "the system prompt and tools to a Markdown file";

    /// <summary>The argument list's note beside <c>sysprompt to=</c>, worded as <c>/pdf</c>'s.</summary>
    public const string SyspromptToNote = "to=notes/context.md, or a folder";

    /// <summary>
    /// Anything but the bare word and one <c>to=</c> after it (the <c>conversation</c> word gone since 2026-12-15, the user's ask: the export
    /// is the system message and the tools alone).
    /// </summary>
    public const string SyspromptUsage = "/usage sysprompt takes to=<file or folder> or nothing.";

    /// <summary>Under the Claude Code server, worded as <see cref="ClaudeCodeContext"/>.</summary>
    public const string ExportClaudeCode = "The Claude Code server builds its own context, so there is no request here to write out.";

    /// <summary>The file's extension.</summary>
    public const string ExportExtension = ".md";

    /// <summary>Whether <c>/usage</c>'s first word is <see cref="SyspromptWord"/> (any case, the whole word): the mid-turn class and the dispatch.</summary>
    public static bool IsSysprompt(string args) =>
        Printing.PrintCommand.Words(args ?? "").FirstOrDefault() is { } first && string.Equals(first, SyspromptWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <c>/usage sysprompt [to=&lt;path&gt;]</c>'s words (2026-11-23), split as <c>/pdf</c> splits them (a quoted path whole): not the word at
    /// all, or the word with an optional non-empty <c>to=</c>; a second word, an empty <c>to=</c> or any other word is <see cref="SyspromptUsage"/>
    /// (<c>conversation</c> too since 2026-12-15, the user's ask). Pure.
    /// </summary>
    public static (bool Is, string? To, string? Error) ParseSysprompt(string args)
    {
        var words = Printing.PrintCommand.Words(args ?? "").ToList();
        if (words.Count == 0 || !string.Equals(words[0], SyspromptWord, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, null);
        }

        if (words.Count == 1)
        {
            return (true, null, null);
        }

        string word = words[1];
        return words.Count > 2 || !word.StartsWith(Pdf.PdfText.ToWord, StringComparison.OrdinalIgnoreCase) || word.Length == Pdf.PdfText.ToWord.Length
            ? (true, null, SyspromptUsage)
            : (true, word[Pdf.PdfText.ToWord.Length..], null);
    }

    /// <summary>
    /// The file's name (2026-11-23, the user's): <c>neon-sysprompt-20261123-194207-318.md</c>, to the millisecond, then <c>-2</c>, <c>-3</c>… before
    /// the extension for <paramref name="n"/> past 1. Pinned.
    /// </summary>
    public static string ExportFileName(DateTimeOffset at, int n) =>
        "neon-sysprompt-" + at.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + (n > 1 ? "-" + n.ToString(CultureInfo.InvariantCulture) : "") + ExportExtension;

    /// <summary>The notice after the write.</summary>
    public static string Exported(string shownPath, int tools) =>
        $"(wrote the system prompt to {shownPath}: the system message and {Plural(tools, "tool", "tools")}.)";

    /// <summary>A <c>to=</c> naming a file already there: never written over.</summary>
    public static string ExportExists(string shownPath) => $"{shownPath} is already there; /usage sysprompt never writes over a file.";

    /// <summary>A write that failed (locked, no access).</summary>
    public static string ExportFailed(string shownPath, string reason) => $"Could not write {shownPath}: {reason}";

    /// <summary>
    /// The note under the breakdown on the Claude Code server (2026-12-11, the user's ask: the tab said "nothing here to break down" though the
    /// app writes the prompt and offers the tools). Pinned.
    /// </summary>
    public const string ClaudeCodeContext = "Claude Code keeps the conversation and compacts it itself: History is its last request less the prompt and tools.";

    /// <summary>The History row's note on the Claude Code server (2026-12-11). Pinned.</summary>
    public const string ClaudeCodeHistory = "Claude Code's own";

    /// <summary>The Context tab's rows, in order (each in its piece's color, so the rows are the bar's legend).</summary>
    public const string PromptLabel = "Prompt";   // "System prompt" until 2026-12-07 (the user's ask: the bar's legend says "prompt")
    public const string ToolsLabel = "Tools";
    public const string HistoryLabel = "History";
    public const string PicturesLabel = "Pictures";
    public const string ThinkingLabel = "Thinking";
    public const string FreeLabel = "Free";
    public const string OverLabel = "Over";

    /// <summary>
    /// The History row's note mid-reply with nothing of the turn's sent yet: the row is the last count less the prompt and tools. Pinned.
    /// </summary>
    public const string HistoryFromCount = "from the server's count";

    /// <summary>The History row's note mid-reply (2026-11-02, the review): the history as the turn's last request carried it. Pinned.</summary>
    public const string HistoryAsSent = "as last sent";

    /// <summary>What a mid-reply note adds while the wait is a reply's (not a model load's or a <c>/print</c>'s). Pinned.</summary>
    public const string ReplyRunningNote = "a reply is running";

    /// <summary>
    /// The Thinking row's note with <c>Model › Preserve thinking</c> off: the next request sends none of it back. Shortened on 2026-11-27 (the user's
    /// call), and again on 2026-11-28 (Item #2 of the /usage cleanup, the user's ask: the setting's name read long; Space and Enter on the row
    /// reach it). Pinned.
    /// </summary>
    public const string ThinkingNotSent = "not sent back";

    /// <summary>The Thinking row's note with it on (2026-11-28). Pinned.</summary>
    public const string ThinkingSent = "sent back";

    /// <summary>
    /// The Thinking row's note with it on where the server takes back only the turn in flight's (2026-11-02, the review: the Anthropic
    /// and OpenAI APIs; shortened on 2026-11-28). Pinned.
    /// </summary>
    public const string ThinkingInFlightOnly = "this turn's only";

    /// <summary>The note under the headline before anything was sent. Pinned.</summary>
    public const string NothingSentYet = "nothing sent yet";   // shortened 2026-11-27, and to these words alone 2026-12-07 (the user's calls)

    /// <summary>The note under the headline once a compaction or a <c>/rewind</c> forgot the count (2026-11-02, the review). Pinned.</summary>
    public const string CountedAgain = "recounted at the next request";

    /// <summary>The headline's reference line: the server's own count of the last request, which a <c>/tools</c> change since has made stale. Pinned.</summary>
    public static string ServerCounted(long tokens) => "last request: " + N0(tokens);   // 2026-11-27, the user's wording

    /// <summary>The reference line after a connect, before the new model's first count (2026-11-02, the review): the count is the previous model's. Pinned.</summary>
    public static string PreviousModelCounted(long tokens) => "previous model's last request: " + N0(tokens);

    /// <summary>The Tools row's note: <c>41 tools in 9 groups</c>.</summary>
    public static string ToolsNote(int tools, int groups) => Plural(tools, "tool", "tools") + " in " + Plural(groups, "group", "groups");

    /// <summary>
    /// The headline at the meter's right: <c>~21,400 of 32,768 · 65%</c> (2026-11-27), or <c>~21,400 tokens; window unknown</c>. Since
    /// 2026-11-28 (Item #2 of the /usage cleanup, the user's call: it read <c>~32,267</c> beside the status bar's <c>34.8k</c>) the server's
    /// own count when nothing changed since its request (<see cref="ContextFacts.CountMatches"/>), with no <c>~</c>; else the scaled estimate,
    /// and once a count scales it, <see cref="NextRequest"/> after it. Pinned.
    /// </summary>
    public static string ContextHeadline(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        // The KV precision led it from 2026-12-04 (8-bit · ~38,286 of 213,760 · 18%); since 2026-12-05 (the user's pick) it is on the model line.
        return CountHeadline(facts);
    }

    // ── the model line (2026-12-05, the user's picks: the Model section gives way to one line above the meter) ──

    public const string ServerEmbedded = "embedded";
    public const string ServerSelfHosted = "endpoint";
    public const string ServerDocker = "Docker";
    public const string ServerAnthropic = "Anthropic";
    public const string ServerOpenAI = "OpenAI";
    public const string ServerClaudeCode = "Claude Code";

    /// <summary>
    /// The model line's server word for an <see cref="Advisors.AdvisorServer.Kind"/> (2026-12-05): <see cref="ServerEmbedded"/>,
    /// <see cref="ServerSelfHosted"/> for any other server by URL, …; null for a scan (no server yet). Pinned.
    /// </summary>
    public static string? ServerWord(string kind) => kind switch
    {
        Advisors.AdvisorServer.Embedded => ServerEmbedded,
        Advisors.AdvisorServer.Docker => ServerDocker,
        Advisors.AdvisorServer.Anthropic => ServerAnthropic,
        Advisors.AdvisorServer.OpenAI => ServerOpenAI,
        Advisors.AdvisorServer.ClaudeCode => ServerClaudeCode,
        Advisors.AdvisorServer.Http => ServerSelfHosted,
        _ => Llm.Hosted.HostedProviders.ById(kind)?.Title,   // Gemini, OpenRouter (2026-12-11, the hosted-providers plan): never null for a table kind
    };

    /// <summary>
    /// The model line's server word for the live <paramref name="url"/> (2026-12-06, review #35, the user's pick, option C): <see cref="ServerWord"/>'s,
    /// but a server by URL reads <see cref="ServerSelfHosted"/> only when it is this machine, the LAN (<see cref="Web.LanPolicy.SpelledLan"/>) or a
    /// tailnet (<c>.ts.net</c>), and its host name otherwise (<c>openrouter.ai</c>); a Docker server adds its <paramref name="engine"/>
    /// (<c>Docker · sglang</c>, the user's ask) when one is known. Null for no server. Pure.
    /// </summary>
    public static string? ServerWordFor(Uri? url, string? engine)
    {
        string kind = Advisors.AdvisorServer.Kind(url?.ToString());
        if (kind == Advisors.AdvisorServer.Http && url is not null && !IsLocalHost(url.Host))
        {
            return Llm.Tools.UntrustedText.OneLine(url.Host.ToLowerInvariant());
        }

        string? word = ServerWord(kind);
        return kind == Advisors.AdvisorServer.Docker && word is not null && engine is { Length: > 0 }
            ? word + Sep + Llm.Tools.UntrustedText.OneLine(engine)
            : word;
    }

    private static bool IsLocalHost(string host) =>
        Web.LanPolicy.SpelledLan(host) || host.TrimEnd('.').EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase);

    /// <summary>The model line's last part while the embedded model sleeps (2027-01-01, the user's ask), whether its window is known or not. Pinned.</summary>
    public const string AsleepNote = UI.ScreenPane.UnloadedGlyph + " asleep until your next message";

    /// <summary>
    /// The model line's dim tail (2026-12-05): <c> · embedded · 8-bit</c>, each part only when known; empty with neither. <see cref="AsleepNote"/> last
    /// while the model sleeps (2027-01-01).
    /// </summary>
    public static string ModelLineTail(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return (facts.Server is { Length: > 0 } server ? Sep + server : "") + (facts.KvCache is { Length: > 0 } kv ? Sep + kv : "") + (facts.Asleep ? Sep + AsleepNote : "");
    }

    /// <summary>
    /// The model line (2026-12-05, the user's picks): the model in use, its server and an embedded model's KV precision,
    /// <c>qwen3-coder-30b · embedded · 8-bit</c>; null with no model. Plain, whole: the pane's cuts the id to its width. Pure.
    /// </summary>
    public static string? ModelLine(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.ModelId is { Length: > 0 } id ? id + ModelLineTail(facts) : null;
    }

    // ── the cache meter (2026-12-05, the user's pick: Tokens opens with what This run's prompts read from the cache) ──

    public const string LegendCacheRead = "cache read";
    public const string LegendNewPrompt = "new prompt";
    public const string LegendCompletion = "completion";

    /// <summary>The cache meter's headline after its scope: <c>73% cached</c>, the prompt's share read from the cache. Pinned.</summary>
    public static string CachedShare(int percent) => PercentText(percent) + " cached";

    /// <summary>
    /// The cache meter's pieces over <paramref name="run"/> (2026-12-05): the prompt read from the cache (never past the prompt: <c>Input</c>
    /// already holds the cache reads on every client), the rest of the prompt, the completion less its thinking, and the thinking; empty
    /// without a cache read. Their sum is the meter's window, so nothing reads free. Pure.
    /// </summary>
    public static IReadOnlyList<(ContextPiece Piece, long Tokens)> CachePieces(TokenUsage run)
    {
        long read = Math.Min(Math.Max(0, run.CacheRead ?? 0), Math.Max(0, run.Input));
        if (read <= 0)
        {
            return [];
        }

        long thinking = Math.Max(0, run.Reasoning ?? 0);
        return
        [
            (ContextPiece.CacheRead, read),
            (ContextPiece.NewPrompt, Math.Max(0, run.Input) - read),
            (ContextPiece.Completion, Math.Max(0, run.Output - thinking)),
            (ContextPiece.Thinking, thinking),
        ];
    }

    /// <summary>The cache meter's headline: <c>This session · 73% cached</c>, or <c>This run</c> once a session was restored (<paramref name="scope"/>, since
    /// 2026-12-24), the share rounded as the Context headline's. Pure.</summary>
    public static string CacheHeadline(TokenUsage run, string scope)
    {
        long read = Math.Min(Math.Max(0, run.CacheRead ?? 0), Math.Max(0, run.Input));
        int percent = run.Input > 0 ? (int)Math.Round(read * 100.0 / run.Input) : 0;
        return scope + Sep + CachedShare(percent);
    }

    /// <summary>The cache meter's legend: each piece's word and figure, a zero completion or thinking left out.</summary>
    public static IReadOnlyList<(ContextPiece Piece, string Word, string Value)> CacheLegend(IReadOnlyList<(ContextPiece Piece, long Tokens)> pieces) =>
        [.. pieces.Where(p => p.Tokens > 0 || p.Piece is ContextPiece.CacheRead or ContextPiece.NewPrompt)
            .Select(p => (p.Piece, p.Piece switch
            {
                ContextPiece.CacheRead => LegendCacheRead,
                ContextPiece.NewPrompt => LegendNewPrompt,
                ContextPiece.Completion => LegendCompletion,
                _ => LegendThinking,
            }, CompactNumber(p.Tokens)))];

    private static string CountHeadline(ContextFacts facts)
    {
        if (facts.CountMatches)
        {
            long count = facts.LastCounted;
            return facts.Window is { } window
                ? N0(count) + " of " + N0(window.Tokens) + Sep + PercentText(Percent(count, window) ?? 0)
                : N0(count) + " tokens; window " + WindowUnknown;
        }

        long estimate = facts.ShownEstimate;
        string head = facts.Window is { } w
            ? EstimateMark + N0(estimate) + " of " + N0(w.Tokens) + Sep + PercentText(Percent(estimate, w) ?? 0)
            : EstimateMark + N0(estimate) + " tokens; window " + WindowUnknown;
        return facts is { Calibrated: true, Ahead: false } ? head + Sep + NextRequest(facts.LastCounted) : head;
    }

    /// <summary>What the headline adds when the estimate differs from the last count (2026-11-28): something changed since. Pinned.</summary>
    public static string NextRequest(long last) => "next request (last " + N0(last) + ")";

    /// <summary>
    /// The dim line under the headline: the previous model's count after a connect (2026-11-02), else <see cref="CountedAgain"/> once something
    /// was sent (a compaction or a <c>/rewind</c> forgot the count), else <see cref="NothingSentYet"/>. The plain <see cref="ServerCounted"/>
    /// line went on 2026-11-28 (Item #2 of the /usage cleanup): the headline carries the count, so null then, unless no frame scaled it.
    /// </summary>
    public static string? ContextReference(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.Ahead ? null   // counted before it is sent (2026-12-25): no request behind it to speak of
            : facts.LastCounted > 0 ? facts.PreviousModel ? PreviousModelCounted(facts.LastCounted) : facts.Calibrated ? null : ServerCounted(facts.LastCounted)
            : facts.Sent ? CountedAgain
            : NothingSentYet;
    }

    /// <summary>The scale's bounds (2026-11-28): a stray count never multiplies the tab by more than two, or less than a half.</summary>
    public const double MinScale = 0.5;

    public const double MaxScale = 2;

    /// <summary>How near the scaled estimate must be to the last count to show the count itself (2026-11-28): within 2%.</summary>
    public const double MatchShare = 0.02;

    /// <summary>
    /// <paramref name="facts"/> scaled to the server's count (2026-11-28, Item #2 of the /usage cleanup), pure. The scale is the last request's
    /// input count over <paramref name="basis"/>, what the app estimated that request at (its frame plus its history,
    /// <see cref="Assistant.LastSentFrame"/>, <see cref="Assistant.LastSentEstimate"/>), clamped to <see cref="MinScale"/>–<see cref="MaxScale"/>.
    /// When the scaled estimate now is within <see cref="MatchShare"/> of the count (the reply's own output counted on both sides), nothing
    /// changed since: the pieces are scaled to add up to the count exactly. Unchanged with no count, the previous model's, or no basis.
    /// <paramref name="thinkingGap"/> (2026-11-29, the review's #3) is the last turn's thinking the count holds but the estimate leaves
    /// out, the next request not sending it back: added to the scaled estimate for the match alone, so a thinking model's headline still
    /// shows the server's count when only that differs.
    /// </summary>
    public static ContextFacts Calibrated(ContextFacts facts, long input, long? basis, long thinkingGap = 0)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.LastCounted <= 0 || facts.PreviousModel || input <= 0 || basis is not > 0 || facts.Estimate <= 0)
        {
            return facts;
        }

        double scale = Math.Clamp((double)input / basis.Value, MinScale, MaxScale);
        long shown = (long)Math.Round(facts.Estimate * scale);
        long gap = (long)Math.Round(Math.Max(0, thinkingGap) * scale);
        bool matches = Math.Abs(shown + gap - facts.LastCounted) <= facts.LastCounted * MatchShare;
        return facts with { Scale = matches ? (double)facts.LastCounted / facts.Estimate : scale, Calibrated = true, CountMatches = matches };
    }

    /// <summary>
    /// <paramref name="facts"/> scaled to the server's own count of the next request, asked before it is sent (2026-12-25): <paramref name="count"/> over
    /// <paramref name="basis"/>, what the app estimates the same request at, with no bounds, since both are of one request. Within
    /// <see cref="MatchShare"/> the headline shows the count itself; not <paramref name="exact"/> (a picture's part guessed), or with something
    /// switched off since, the scaled estimate and its <c>~</c>. Whatever was counted before (the previous model's, say) no longer shows.
    /// </summary>
    public static ContextFacts CountedAhead(ContextFacts facts, long count, long basis, bool exact)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (count <= 0 || basis <= 0 || facts.Estimate <= 0)
        {
            return facts;
        }

        double scale = (double)count / basis;
        bool matches = Math.Abs(facts.Estimate * scale - count) <= count * MatchShare;
        return facts with
        {
            LastCounted = count,
            PreviousModel = false,
            Ahead = true,
            Scale = matches ? (double)count / facts.Estimate : scale,
            Calibrated = true,
            CountMatches = matches && exact,
        };
    }

    private static string Approx(long tokens) => tokens > 0 ? EstimateMark + CompactNumber(tokens) : "0";

    /// <summary>A mid-reply note: <paramref name="note"/>, then <see cref="ReplyRunningNote"/> while the wait is a reply's.</summary>
    private static string MidReply(string note, bool replyRunning) => replyRunning ? note + "; " + ReplyRunningNote : note;

    /// <summary>
    /// The Context tab's rows (2026-11-01), pure: the system prompt (its parts largest first), the tools with a row per offered group
    /// (largest first, ties by name; each its share of the window while it is known, its own tokens only since 2026-11-28; a group switched
    /// off from the tab during the visit dimmed in its place with <see cref="GroupOff"/>), the
    /// history (its turns), the pictures and the thinking as the next request carries them, then what is free (or over). Mid-reply they are
    /// the turn's last request's, marked <see cref="HistoryAsSent"/>; before it, the history is one row from the server's count, with no
    /// picture or thinking rows. The rows add up to <see cref="ContextHeadline"/>'s estimate.
    /// <para>Since 2026-11-28 (Items #1 and #2 of the /usage cleanup, the user's calls): an open group (<see cref="ContextFacts.Expanded"/>) has
    /// a row per tool under it, offered ones largest first and the ones switched off in /tools after them, dimmed <c>off</c>; the System
    /// prompt opens into its sections; the groups whose own switch is off at the visit's start sit under one <see cref="OffLabel"/> row,
    /// each its would-be figure; the visit's first order holds (<see cref="ContextFacts.Order"/>), a row not in it after, by size. Every
    /// row's note starts with its share of the window (none without a window or at 0 tokens), then its detail.</para>
    /// </summary>
    public static IReadOnlyList<ContextRow> ContextRows(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = new List<ContextRow>(16);
        var order = facts.Order;
        string? Share(long tokens) => facts.Window is { } w && tokens > 0 ? GroupShare(Percent(tokens, w) ?? 0) : null;
        string Note(long tokens, string detail) => string.Join(Sep, new[] { Share(tokens), detail.Length > 0 ? detail : null }.OfType<string>());
        long S(long tokens) => facts.Scaled(tokens);

        var parts = Ordered(facts.PromptParts.Where(p => p.Tokens > 0), p => p.Label, p => p.Tokens, order?.Sections).ToList();
        bool promptOpen = parts.Count > 0 && facts.Expanded.Contains(PromptLabel);
        long prompt = S(facts.PromptTokens);
        rows.Add(new(PromptLabel, Approx(prompt), Note(prompt, promptOpen ? "" : string.Join(Sep, parts.Select(p => p.Label + " " + CompactNumber(S(p.Tokens))))), ContextPiece.Prompt, Tokens: prompt)
        {
            Kind = ContextRowKind.Prompt,
            Expandable = parts.Count > 0,
            Expanded = promptOpen,
        });
        if (promptOpen)
        {
            foreach (var (label, tokens) in parts)
            {
                // Skills opens into its skills (2026-11-29, the user's ask), keyed apart from the Skills tool group's label.
                bool skills = label == SystemPromptSummary.SkillsLabel && facts.SkillParts.Count > 0;
                bool skillsOpen = skills && facts.Expanded.Contains(SkillsSectionKey);
                rows.Add(new(label, Approx(S(tokens)), Note(S(tokens), ""), ContextPiece.Prompt, Sub: true, Tokens: S(tokens))
                {
                    // The pinned favorites' row (2026-12-01, the user's ask): Space unpins; it isn't a section the Prompt tab shows.
                    Kind = label == facts.PinnedRow ? ContextRowKind.Pinned : ContextRowKind.Section,
                    Depth = 1,
                    Parent = PromptLabel,
                    Expandable = skills,
                    Expanded = skillsOpen,
                });
                if (skillsOpen)
                {
                    SkillRows(S(tokens));
                }
            }
        }

        // The Skills section's rows (2026-11-29, the user's ask and picks): the directive first, its figure the section less the skills on, so
        // the rows add up to the section; then a row a skill in the visit's first order (largest first, ties by name), one turned off from
        // here dimmed with no figure. Since 2026-12-02 (the user's ask: only what's actually loaded) a skill the history holds says so and
        // opens into its SKILL.md and the files read, dimmed (they count in History), each its size there; one only listed doesn't open.
        void SkillRows(long section)
        {
            var listed = Ordered(facts.SkillParts, s => s.Name, s => s.Tokens, order?.Skills).ToList();
            long directive = Math.Max(0, section - listed.Where(s => !s.Off).Sum(s => S(s.Tokens)));
            rows.Add(new(SkillDirectiveLabel, Approx(directive), Note(directive, ""), ContextPiece.Prompt, Sub: true, Tokens: directive)
            {
                Kind = ContextRowKind.Skill,
                Depth = 2,
                Parent = SystemPromptSummary.SkillsLabel,
            });
            foreach (var skill in listed)
            {
                bool canOpen = !skill.Off && skill.Loads.Count > 0;
                bool open = canOpen && facts.Expanded.Contains(SkillKey(skill.Name));
                long own = skill.Off ? 0 : S(skill.Tokens);
                rows.Add(new(skill.Name, skill.Off ? "" : Approx(own), skill.Off ? SkillOffNote : Note(own, SkillLoadedDetail(skill.Loads)), ContextPiece.Prompt, Sub: true, Tokens: own, Off: skill.Off)
                {
                    Kind = ContextRowKind.Skill,
                    Depth = 2,
                    Parent = SystemPromptSummary.SkillsLabel,
                    Skill = skill,
                    Expandable = canOpen,
                    Expanded = open,
                });
                if (!open)
                {
                    continue;
                }

                foreach (var load in skill.Loads)
                {
                    string label = CutMiddle(load.Path ?? SkillCatalog.FileName, Math.Max(8, LabelCap - 3 * SubIndent));
                    long tokens = S(load.Tokens);
                    rows.Add(new(label, Approx(tokens), InHistoryNote(load.Count), ContextPiece.Prompt, Sub: true, Tokens: tokens, Off: true)
                    {
                        Kind = ContextRowKind.SkillFile,
                        Depth = 3,
                        Parent = skill.Name,
                        Skill = skill,
                        File = load,
                    });
                }
            }
        }

        long tools = S(facts.ToolTokens);
        rows.Add(new(ToolsLabel, Approx(tools), Note(tools, facts.Groups.Count > 0 ? ToolsNote(facts.Groups.Sum(g => g.Tools), facts.Groups.Count) : facts.NoToolsNote ?? ""), ContextPiece.Tools, Tokens: tools) { Kind = ContextRowKind.Tools });

        // A group's rows: the group (off: dimmed, its would-be figure, no share) and, open, its tools.
        void GroupRows(ContextToolGroup group, bool off, int depth, bool underOff)
        {
            bool canOpen = group.ToolList.Count > 0 && (!off || group.Emptied || underOff);
            bool open = canOpen && facts.Expanded.Contains(group.Label);
            long tokens = S(group.Tokens);
            string note = off ? (group.AllToolsOff ? AllToolsOffNote : GroupOff) : Share(tokens) ?? "";
            rows.Add(new(group.Label, Approx(tokens), note, ContextPiece.Tools, Sub: true, Tokens: tokens, Off: off, Group: group)
            {
                Kind = ContextRowKind.Group,
                Depth = depth,
                Expandable = canOpen,
                Expanded = open,
                UnderOff = underOff,
            });
            if (!open)
            {
                return;
            }

            var listed = order is not null && order.Tools.TryGetValue(group.Label, out var kept) ? kept : null;
            foreach (var tool in Ordered(group.ToolList, t => t.Name, t => t.Tokens, listed, offLast: t => t.Off))
            {
                bool toolOff = tool.Off || off;
                long own = S(tool.Tokens);
                // Its note by its own state (2026-11-29, the review's #30): a tool on under an off group reads on, dimmed with the group,
                // never a share of a context it isn't sent in.
                string toolNote = tool.Off ? GroupOff : off ? ToolsText.State(true) : Share(own) ?? "";
                rows.Add(new(ToolLabel(group, tool.Name), Approx(own), toolNote, ContextPiece.Tools, Sub: true, Tokens: own, Off: toolOff, Group: group)
                {
                    Kind = ContextRowKind.Tool,
                    Depth = depth + 1,
                    Tool = tool,
                    Parent = group.Label,
                    UnderOff = underOff,
                });
            }
        }

        var offLabels = new HashSet<string>(facts.OffGroups.Select(o => o.Label), StringComparer.Ordinal);
        var groups = facts.Groups.Where(g => !offLabels.Contains(g.Label)).Select(g => (Group: g, Off: false))
            .Concat(facts.SwitchedOff.Where(o => !offLabels.Contains(o.Label) && facts.Groups.All(g => g.Label != o.Label)).Select(o => (Group: o, Off: true)));
        foreach (var (group, off) in Ordered(groups, g => g.Group.Label, g => g.Group.Tokens, order?.Groups))
        {
            GroupRows(group, off, 1, underOff: false);
        }

        if (facts.OffGroups.Count > 0)
        {
            bool offOpen = facts.Expanded.Contains(OffLabel);
            int stillOff = facts.OffGroups.Count(o => facts.Groups.All(g => g.Label != o.Label));
            rows.Add(new(OffLabel, "", stillOff == 0 ? OffAllOn : Plural(stillOff, "group", "groups"), ContextPiece.Tools, Sub: true, Off: true)
            {
                Kind = ContextRowKind.OffGroups,
                Depth = 1,
                Expandable = true,
                Expanded = offOpen,
            });
            if (offOpen)
            {
                foreach (var entry in Ordered(facts.OffGroups, o => o.Label, o => o.Tokens, order?.Off))
                {
                    // Turned on during the visit: undimmed in place, its live figure, share and tools, with the entry's flags (2026-11-29, the
                    // review's #2), so a second Space turns off what the first turned on.
                    var live = facts.Groups.FirstOrDefault(g => g.Label == entry.Label);
                    GroupRows(live is { } l ? l with { AllToolsOff = entry.AllToolsOff, SwitchOff = entry.SwitchOff } : entry, off: live is null, 2, underOff: true);
                }
            }
        }

        if (facts.History is { } history)
        {
            string note = Plural(facts.Turns, "turn", "turns") + (history.ToolResultTokens > 0 ? Sep + "tool results " + CompactNumber(S(history.ToolResultTokens)) : "")
                + (facts.AsLastSent ? Sep + MidReply(HistoryAsSent, facts.ReplyRunning) : "");
            long historyTokens = S(history.HistoryTokens);
            bool historyOpen = facts.Expanded.Contains(HistoryKey);
            rows.Add(new(HistoryLabel, Approx(historyTokens), Note(historyTokens, note), ContextPiece.History, Tokens: historyTokens)
            {
                Kind = ContextRowKind.History,
                Expandable = true,
                Expanded = historyOpen,
            });
            if (historyOpen)
            {
                HistoryRows(history, historyTokens);
            }

            if (history.Pictures > 0)
            {
                long pictures = S(history.PictureTokenCount);
                // Pictures opens into each picture (2026-12-01, the user's ask), as History does into its parts; read at idle only.
                bool canOpen = facts.HistoryPictures is { Count: > 0 };
                bool picturesOpen = canOpen && facts.Expanded.Contains(PicturesKey);
                rows.Add(new(PicturesLabel, Approx(pictures), Note(pictures, Plural(history.Pictures, "picture", "pictures")), ContextPiece.Pictures, Tokens: pictures)
                {
                    Kind = ContextRowKind.Pictures,
                    Expandable = canOpen,
                    Expanded = picturesOpen,
                });
                if (picturesOpen)
                {
                    PictureRows(facts.HistoryPictures!, pictures);
                }
            }

            string thinking = !facts.PreserveThinking ? ThinkingNotSent : facts.InFlightOnly ? ThinkingInFlightOnly : ThinkingSent;
            long thought = S(history.ThinkingTokens);
            rows.Add(new(ThinkingLabel, Approx(thought), Note(thought, thinking), ContextPiece.Thinking, Tokens: thought) { Kind = ContextRowKind.Thinking });
        }
        else if (facts.HistoryTokens is { } counted)
        {
            long historyTokens = S(counted);
            rows.Add(new(HistoryLabel, Approx(historyTokens), Note(historyTokens, facts.ClaudeCode ? ClaudeCodeHistory : MidReply(HistoryFromCount, facts.ReplyRunning)), ContextPiece.History, Tokens: historyTokens) { Kind = ContextRowKind.History });
        }

        // Each picture under Pictures (2026-12-01, the user's ask), oldest first: its name, its share, its turn and where it came from, and
        // "recent" on the ones in the turns a prune keeps (Space on Pictures leaves those). The last row takes what rounding leaves.
        void PictureRows(IReadOnlyList<ContextPicture> list, long total)
        {
            var each = list.Select(p => S(p.Tokens)).ToList();
            each[^1] = Math.Max(0, total - each.Take(each.Count - 1).Sum());
            for (int i = 0; i < list.Count; i++)
            {
                var picture = list[i];
                string detail = PictureDetail(picture);
                rows.Add(new(CutMiddle(picture.Label, Math.Max(8, LabelCap - 2 * SubIndent)), Approx(each[i]), Note(each[i], detail), ContextPiece.Pictures, Sub: true, Tokens: each[i])
                {
                    Kind = ContextRowKind.Picture,
                    Depth = 1,
                    Parent = PicturesLabel,
                    Picture = picture,
                });
            }
        }

        // History's parts (2026-11-29, the user's ask and picks): messages, tool calls, tool results (by tool) and documents
        // summing to History, then the turns, each its own figure, summing to it too. Each remainder row is taken after the scale.
        void HistoryRows(ConversationCompactor.TokenEstimate history, long total)
        {
            ContextRow Part(string label, long tokens, string detail, HistoryPartKind part, int depth = 1, string parent = HistoryLabel) =>
                new(label, Approx(tokens), Note(tokens, detail), ContextPiece.History, Sub: true, Tokens: tokens) { Kind = ContextRowKind.HistoryPart, Part = part, Depth = depth, Parent = parent };

            long calls = S(history.ToolCallChars / ConversationCompactor.CharsPerToken);
            long results = S(history.ToolResultChars / ConversationCompactor.CharsPerToken);
            long documents = S(history.DocumentChars / ConversationCompactor.CharsPerToken);
            long messages = Math.Max(0, total - calls - results - documents);
            rows.Add(Part(MessagesLabel, messages, "", HistoryPartKind.Messages));
            // Tool calls and Tool results each open by tool on Enter (2026-11-30, the user's ask: Enter expands as every other row does, Space
            // alone prunes; their pick: Tool calls gets per-tool rows too). Both start closed; the per-tool rows are built only while open.
            string callsNote = facts.HistoryCallTools is null ? ByToolAfterReplyNote : facts.HistoryCalls > 0 ? Plural(facts.HistoryCalls, "call", "calls") : "";
            bool callsOpen = facts.HistoryCallTools is { Count: > 0 } && facts.Expanded.Contains(HistoryCallsKey);
            rows.Add(Part(ToolCallsLabel, calls, callsNote, HistoryPartKind.ToolCalls) with { Expandable = facts.HistoryCallTools is { Count: > 0 }, Expanded = callsOpen });
            if (callsOpen)
            {
                ToolRows(facts.HistoryCallTools!, order?.HistoryCallTools, calls, ToolCallsLabel, "call", "calls");
            }

            string resultsNote = facts.HistoryTools is null ? ByToolAfterReplyNote : facts.HistoryResults > 0 ? Plural(facts.HistoryResults, "result", "results") : "";
            bool resultsOpen = facts.HistoryTools is { Count: > 0 } && facts.Expanded.Contains(HistoryResultsKey);
            rows.Add(Part(ToolResultsLabel, results, resultsNote, HistoryPartKind.ToolResults) with { Expandable = facts.HistoryTools is { Count: > 0 }, Expanded = resultsOpen });
            if (resultsOpen)
            {
                ToolRows(facts.HistoryTools!, order?.HistoryTools, results, ToolResultsLabel, "result", "results");
            }

            if (documents > 0)
            {
                rows.Add(Part(DocumentsLabel, documents, "", HistoryPartKind.Documents));
            }

            void ToolRows(IReadOnlyList<ContextHistoryTool> byTool, IReadOnlyList<string>? first, long part, string parent, string one, string many)
            {
                var listed = Ordered(byTool, t => t.Tool, t => t.Tokens, first).ToList();
                var scaled = listed.Select(t => S(t.Tokens)).ToList();
                // The last row takes what rounding leaves, so the tools add up to their part.
                scaled[^1] = Math.Max(0, part - scaled.Take(scaled.Count - 1).Sum());
                for (int i = 0; i < listed.Count; i++)
                {
                    string name = listed[i].Tool.Length == 0 ? OtherToolLabel : listed[i].Tool;
                    // load_skill's results open by skill (2026-12-02, the user's ask).
                    bool skills = parent == ToolResultsLabel && listed[i].Tool == Llm.Tools.LoadSkillTool.ToolName && facts.HistorySkillLoads is { Count: > 0 };
                    bool skillsOpen = skills && facts.Expanded.Contains(HistorySkillsKey);
                    rows.Add(new(name, Approx(scaled[i]), Note(scaled[i], Plural(listed[i].Count, one, many)), ContextPiece.History, Sub: true, Tokens: scaled[i])
                    {
                        Kind = ContextRowKind.HistoryTool,
                        Depth = 2,
                        Parent = parent,
                        HistoryToolName = listed[i].Tool,
                        Expandable = skills,
                        Expanded = skillsOpen,
                    });
                    if (skillsOpen)
                    {
                        SkillLoadRows(facts.HistorySkillLoads!);
                    }
                }
            }

            // A skill's row under load_skill (2026-12-02): its instructions and files together, largest first; Space prunes that skill's.
            void SkillLoadRows(IReadOnlyList<ContextSkillLoad> loads)
            {
                var bySkill = loads.GroupBy(l => l.Skill, StringComparer.Ordinal)
                    .Select(g => (Skill: g.Key, Count: g.Sum(l => l.Count), Tokens: g.Sum(l => l.Tokens)))
                    .OrderByDescending(s => s.Tokens).ThenBy(s => s.Skill, StringComparer.Ordinal);
                foreach (var (skill, count, tokens) in bySkill)
                {
                    long scaled = S(tokens);
                    rows.Add(new(skill, Approx(scaled), Note(scaled, Plural(count, "result", "results")), ContextPiece.History, Sub: true, Tokens: scaled)
                    {
                        Kind = ContextRowKind.HistorySkill,
                        Depth = 3,
                        Parent = Llm.Tools.LoadSkillTool.ToolName,
                        HistoryToolName = Llm.Tools.LoadSkillTool.ToolName,
                    });
                }
            }

            if (facts.HistoryTurns is not { Count: > 0 } turns)
            {
                return;
            }

            bool turnsOpen = facts.Expanded.Contains(HistoryTurnsKey);
            rows.Add(new(TurnsLabel, "", TurnsNote, ContextPiece.History, Sub: true)
            {
                Kind = ContextRowKind.HistoryPart,
                Part = HistoryPartKind.Turns,
                Depth = 1,
                Parent = HistoryLabel,
                Expandable = true,
                Expanded = turnsOpen,
            });
            if (!turnsOpen)
            {
                return;
            }

            var each = turns.Select(t => S(t.Tokens)).ToList();
            long opening = total - each.Sum();
            if (each.Count > 0)
            {
                // The opening pair (the clock, the working folder, the memories seeded before the first message) is the first turn's own, so it joins
                // that row (2026-12-02, the user's call: its "before the first turn" row went); with none, the last turn takes the rounding.
                int into = facts.HistoryOpening ? 0 : each.Count - 1;
                each[into] = Math.Max(0, each[into] + opening);
                opening = 0;
            }

            int offered = turns.Count(t => t.Turn is not null);
            long largest = 0;
            for (int i = 0; i < turns.Count; i++)
            {
                if (turns[i].Turn is not null)
                {
                    largest = Math.Max(largest, each[i]);
                }
            }

            bool marked = false;
            for (int i = 0; i < turns.Count; i++)
            {
                if (turns[i].Turn is not { } turn)
                {
                    rows.Add(new(SummaryTurnLabel, Approx(each[i]), "", ContextPiece.History, Sub: true, Tokens: each[i], Off: true)
                    {
                        Kind = ContextRowKind.HistoryTurn,
                        Depth = 2,
                        Parent = TurnsLabel,
                    });
                    continue;
                }

                bool isLargest = !marked && offered > 1 && each[i] == largest;
                marked |= isLargest;
                string detail = Plural(turn.ToolCalls, "tool call", "tool calls") + (isLargest ? Sep + LargestNote : "");
                string label = "#" + turn.Number.ToString(CultureInfo.InvariantCulture) + " " + CutMiddle(turn.Text.ReplaceLineEndings(" "), Math.Max(4, LabelCap - 2 * SubIndent - 4));
                rows.Add(new(label, Approx(each[i]), Note(each[i], detail), ContextPiece.History, Sub: true, Tokens: each[i])
                {
                    Kind = ContextRowKind.HistoryTurn,
                    Depth = 2,
                    Parent = TurnsLabel,
                    RewindBack = offered - turn.Number + 1,
                });
            }
        }

        if (facts.Window is { } window)
        {
            long free = window.Tokens - facts.ShownEstimate;
            // Free is the window less an estimate, so an estimate too (2026-11-02, review P1-3), marked as Over is.
            rows.Add(free >= 0
                ? new(FreeLabel, EstimateMark + CompactNumber(free), Share(free) ?? "", ContextPiece.Free, Tokens: free) { Kind = ContextRowKind.Free }
                : new(OverLabel, EstimateMark + CompactNumber(-free), Share(-free) ?? "", ContextPiece.Over, Tokens: -free) { Kind = ContextRowKind.Over });
        }

        // The share split out of the note for its own column (2026-11-29, the user's pick): every note that starts with its share.
        return [.. rows.Select(r => !r.Off && Share(r.Tokens) is { } share && (r.Note == share || r.Note.StartsWith(share + Sep, StringComparison.Ordinal))
            ? r with { Share = share }
            : r)];
    }

    /// <summary>
    /// The expansion key of the prompt's Skills section (2026-11-29): not its label, since the Skills tool group is labeled "Skills" too and
    /// the open set is keyed by label.
    /// </summary>
    internal const string SkillsSectionKey = "\u0001skills";

    /// <summary>The hint's word on a turn row (2026-11-29). Pinned.</summary>
    public const string KeyRewind = "Enter = rewind";

    /// <summary>The hint's word on Tool calls, Tool results and their tool rows (2026-11-29; Space alone since 2026-11-30, the user's ask). Pinned.</summary>
    public const string KeyPrune = "Space = prune";

    /// <summary>The hint's word on the pinned favorites' row (2026-12-01, the user's ask). Pinned.</summary>
    public const string KeyUnpin = "Space = unpin";

    /// <summary>A skill row's expansion key (2026-11-29, Item #17): under the section's, so a skill named like a group or section can't clash.</summary>
    internal static string SkillKey(string name) => SkillsSectionKey + "/" + name;

    /// <summary>History's expansion key (2026-11-29, Item #31), and its Turns row's: not labels, as the open set is keyed by label.</summary>
    internal const string HistoryKey = "\u0001history";

    internal const string HistoryTurnsKey = "\u0001history/turns";

    /// <summary>Tool calls' and Tool results' expansion keys (2026-11-30, the user's ask: each opens by tool on Enter).</summary>
    internal const string HistoryCallsKey = "\u0001history/calls";

    internal const string HistoryResultsKey = "\u0001history/results";

    /// <summary>Tool results' load_skill row's expansion key (2026-12-02, the user's ask: it opens by skill).</summary>
    internal const string HistorySkillsKey = "\u0001history/results/load_skill";

    /// <summary>Pictures' expansion key (2026-12-01, the user's ask: Pictures opens into each picture).</summary>
    internal const string PicturesKey = "\u0001pictures";

    /// <summary>A picture row's details (2026-12-01): its turn, where it came from (you or the tool), and <c>recent</c> where a prune keeps it. Pinned.</summary>
    public static string PictureDetail(ContextPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var parts = new List<string>(3);
        if (picture.Turn > 0)
        {
            parts.Add("turn " + picture.Turn.ToString(CultureInfo.InvariantCulture));
        }

        parts.Add("from " + (picture.Source ?? ConversationCompactor.UserPictureEntry));
        if (picture.Recent)
        {
            parts.Add(PictureRecentNote);
        }

        return string.Join(Sep, parts);
    }

    /// <summary>The note on a picture in the turns a prune keeps (2026-12-01): Space on Pictures leaves it; its own row's Space doesn't. Pinned.</summary>
    public const string PictureRecentNote = "recent";

    /// <summary>
    /// A picture row's name (2026-12-01): a PDF page's file and page, else its file's name, else a camera photo's or a screenshot's file,
    /// else an MCP picture's label, else <see cref="PictureLabel"/>. Pure.
    /// </summary>
    public static string PictureName(Microsoft.Extensions.AI.DataContent part)
    {
        ArgumentNullException.ThrowIfNull(part);
        static string FileOr(string path, string fallback) => System.IO.Path.GetFileName(path) is { Length: > 0 } name ? name : path.Length > 0 ? path : fallback;
        return ConversationHistory.PdfPage(part) is { } page ? PdfPagePictureLabel(page.File, page.Page)
            : ConversationHistory.PicturePath(part) is { } path ? FileOr(path, PictureLabel)
            : ConversationHistory.CameraPath(part) is { } camera ? FileOr(camera, CameraPictureLabel)
            : ConversationHistory.ScreenPath(part) is { } screen ? FileOr(screen, ScreenPictureLabel)
            : ConversationHistory.McpLabel(part) ?? PictureLabel;
    }

    /// <summary>Where an MCP tool's picture came from, on its row (2026-12-01). Pinned.</summary>
    public const string McpPictureSource = "an MCP tool";

    /// <summary>A picture row's name (2026-12-01): its file's name, else what it is. Pinned.</summary>
    public const string CameraPictureLabel = "camera photo";

    public const string ScreenPictureLabel = "screenshot";

    public const string PictureLabel = "picture";

    /// <summary>A PDF page's picture: <c>report.pdf p. 3</c>. Pinned.</summary>
    public static string PdfPagePictureLabel(string file, int page) =>
        System.IO.Path.GetFileName(file) + (page > 0 ? " p. " + page.ToString(CultureInfo.InvariantCulture) : "");

    /// <summary>The question Space on one picture's row asks (2026-12-01): its name and its tokens. Pinned.</summary>
    public static string TakeOutPictureQuestion(string label, long tokens) =>
        "Take " + label + " out of the conversation? About " + EstimateMark + CompactNumber(tokens) + " freed.";

    public const string TakeOutPictureCaption = "It becomes one line naming the file, which view_image can open again; nothing else changes.";

    /// <summary>After it (2026-12-01). Pinned.</summary>
    public static string PictureTakenOutNotice(string label) => "(" + label + " taken out of the conversation)";

    /// <summary>When the picture is gone already (a compact or rewind since the tab was read). Pinned.</summary>
    public const string PictureGoneNotice = "(that picture isn't in the conversation any more)";

    /// <summary>History's rows (2026-11-29, the user's ask and picks; the compact row went on 2026-12-01 for Space on History). Pinned.</summary>
    public const string MessagesLabel = "Messages";

    public const string ToolCallsLabel = "Tool calls";

    public const string ToolResultsLabel = "Tool results";

    public const string DocumentsLabel = "Documents";

    public const string TurnsLabel = "Turns";

    public const string TurnsNote = "by turn, oldest first";

    public const string OtherToolLabel = "other";

    public const string LargestNote = "largest";

    public const string SummaryTurnLabel = "summary of earlier turns";

    public const string ByToolAfterReplyNote = "by tool after the reply";

    /// <summary>
    /// The compact question's caption (2026-12-01, the user's ask: Space on History compacts, the compact row gone): what <c>/compact</c>
    /// does now, by *Model › Compact end-turn*, which that row's note said. Pinned.
    /// </summary>
    public static string CompactModeCaption(CompactMode mode) => "It runs as Model › Compact end-turn says: " + CompactType.Name(mode) + ".";

    /// <summary>
    /// The prune's question (2026-11-29, the user's pick: Enter or Space on Tool calls, Tool results or a tool's row; one whole prune until
    /// 2026-11-30, when the user asked that each row prune what it counts, <see cref="PruneScopeWords"/>). Pinned.
    /// </summary>
    public static string PruneQuestion(PruneScope scope, long freed, int keep) =>
        "Prune " + PruneScopeWords(scope) + " in the older turns? About " + EstimateMark + CompactNumber(freed) + " freed; the last "
        + Plural(keep, "turn stays", "turns stay") + " as " + (keep == 1 ? "it is." : "they are.");

    public const string PruneCaption = "Only these become one-line stubs; nothing else is pruned or summarized.";

    /// <summary>A scoped prune's words (2026-11-30): <c>run_command's results</c>, <c>every tool's long arguments</c>…. Pinned.</summary>
    public static string PruneScopeWords(PruneScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope.Target == PruneTarget.Pictures)
        {
            return "the pictures";   // 2026-12-01, the Pictures row
        }

        if (scope.Skill is { } skill)
        {
            return skill + "'s skill loads";   // 2026-12-02, a skill's row under load_skill
        }

        string what = scope.Target == PruneTarget.Results ? "results" : "long arguments";
        return scope.Tool switch
        {
            null => "every tool's " + what,
            "" => what + " with no call",
            { } tool => tool + "'s " + what,
        };
    }

    /// <summary>Nothing the scoped prune would stub (2026-11-29; scoped 2026-11-30). Pinned.</summary>
    public static string NothingToPruneNotice(PruneScope scope, int keep)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string what = scope.Target switch { PruneTarget.Results => "a bulky result", PruneTarget.Pictures => "a picture", _ => "a long argument" };
        string whose = scope.Skill is { } skill ? " from skill " + skill : scope.Tool switch
        {
            null => "",
            "" => " with no call",
            { } tool => " from " + tool,
        };
        return "(nothing to prune: no older turn holds " + what + whose + "; the last " + Plural(keep, "turn stays", "turns stay") + " whole)";
    }

    /// <summary>A scope whose only candidates are loaded skills kept by *Skill compact mode* (2026-11-30). Pinned.</summary>
    public const string PruneSkillsKeptNotice = "(nothing to prune: loaded skills are kept while Skill compact mode is protected)";

    /// <summary>The Skills section's first row (2026-11-29): the block's directive, the section less its skills. Pinned.</summary>
    public const string SkillDirectiveLabel = "directive";

    /// <summary>A skill turned off from the tab this visit (2026-11-29): dimmed, no figure. Pinned.</summary>
    public const string SkillOffNote = "off";

    /// <summary>Space on a skill read from <c>.claude</c> (2026-11-29): it has no off switch. Pinned.</summary>
    public static string SkillNoSwitchNotice(string name) => "(" + name + " is read from .claude and has no off switch here)";

    /// <summary>
    /// A skill row's detail (2026-12-02, the user's ask: loaded versus only described): what the history holds of it, <c>loaded</c>,
    /// <c>loaded ×2</c> (its instructions twice), else <c>file read</c> or <c>2 files read</c>, else nothing. Pinned.
    /// </summary>
    public static string SkillLoadedDetail(IReadOnlyList<ContextSkillLoad> loads)
    {
        ArgumentNullException.ThrowIfNull(loads);
        int body = loads.Where(l => l.Path is null).Sum(l => l.Count);
        if (body > 0)
        {
            return body == 1 ? "loaded" : "loaded ×" + body.ToString(CultureInfo.InvariantCulture);
        }

        int files = loads.Count(l => l.Path is not null);
        return files switch
        {
            0 => "",
            1 => "file read",
            _ => files.ToString(CultureInfo.InvariantCulture) + " files read",
        };
    }

    /// <summary>A loaded SKILL.md's or file's row note (2026-12-02): <c>in history</c>, <c>in history ×2</c> when held twice. Pinned.</summary>
    public static string InHistoryNote(int count) => count > 1 ? "in history ×" + count.ToString(CultureInfo.InvariantCulture) : "in history";

    /// <summary>
    /// <paramref name="items"/> in the visit's first <paramref name="order"/> (2026-11-28: a flip never moves a row under the cursor), the ones
    /// not in it after; with no order, the <paramref name="offLast"/> ones last, each part largest first, ties by label (ordinal).
    /// </summary>
    private static IEnumerable<T> Ordered<T>(IEnumerable<T> items, Func<T, string> label, Func<T, long> tokens, IReadOnlyList<string>? order, Func<T, bool>? offLast = null)
    {
        var list = items.ToList();
        var sized = list.OrderBy(i => offLast?.Invoke(i) == true).ThenByDescending(tokens).ThenBy(label, StringComparer.Ordinal);
        if (order is null)
        {
            return sized;
        }

        var place = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < order.Count; i++)
        {
            place.TryAdd(order[i], i);
        }

        return sized.OrderBy(i => place.TryGetValue(label(i), out int at) ? at : int.MaxValue);
    }

    /// <summary>
    /// The visit's order (2026-11-28, Item #1 of the /usage cleanup), from its first facts: the groups, each group's tools (the ones switched
    /// off by name last), the prompt's sections and the groups under Off, as <see cref="ContextRows"/> sorts them with no order. Pure.
    /// </summary>
    public static ContextOrder OrderOf(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var groups = facts.Groups.Concat(facts.SwitchedOff).Concat(facts.OffGroups).GroupBy(g => g.Label, StringComparer.Ordinal).Select(g => g.First()).ToList();
        var tools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            tools[group.Label] = [.. Ordered(group.ToolList, t => t.Name, t => t.Tokens, null, t => t.Off).Select(t => t.Name)];
        }

        return new ContextOrder(
            [.. Ordered(facts.Groups, g => g.Label, g => g.Tokens, null).Select(g => g.Label)],
            tools,
            [.. Ordered(facts.PromptParts.Where(p => p.Tokens > 0), p => p.Label, p => p.Tokens, null).Select(p => p.Label)],
            [.. Ordered(facts.OffGroups, g => g.Label, g => g.Tokens, null).Select(g => g.Label)])
        {
            Skills = [.. Ordered(facts.SkillParts, s => s.Name, s => s.Tokens, null).Select(s => s.Name)],
            HistoryTools = [.. Ordered(facts.HistoryTools ?? [], t => t.Tool, t => t.Tokens, null).Select(t => t.Tool)],
            HistoryCallTools = [.. Ordered(facts.HistoryCallTools ?? [], t => t.Tool, t => t.Tokens, null).Select(t => t.Tool)],
        };
    }

    /// <summary>
    /// A tool row's label (2026-11-28, the user's ask): its name, but under an MCP server's group without the server's own prefix
    /// (<c>browser_navigate_back</c>, not <c>MCP_DOCKER__browser_navigate_back</c>), only when the name starts with that server's sanitized name
    /// and <see cref="Mcp.McpToolName.Separator"/> (a name cut whole into the server part at 64 characters keeps it). Pure.
    /// </summary>
    public static string ToolLabel(ContextToolGroup group, string name)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(name);
        if (group.McpServer is not { } server)
        {
            return name;
        }

        string prefix = Mcp.McpToolName.Sanitize(server) + Mcp.McpToolName.Separator;
        return name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;
    }

    /// <summary>The marks before (or, for a top row, after) an open row's label and a closed one's (2026-11-28).</summary>
    public const char ExpandedMark = '▾';

    public const char CollapsedMark = '▸';

    /// <summary>The row under Tools that holds the groups off at the visit's start (2026-11-28, the user's call). Pinned.</summary>
    public const string OffLabel = "Off";

    /// <summary>An Off group's note when its switch is on but every tool is switched off in /tools (2026-11-28). Pinned.</summary>
    public const string AllToolsOffNote = "all tools off";

    /// <summary>The Off row's note once every group under it is back on (2026-11-29, the review's #33), not "0 groups". Pinned.</summary>
    public const string OffAllOn = "all on";

    /// <summary>
    /// A row's label as the pane draws it (2026-11-28): a top row's label (an openable one's mark after it, <c>Prompt ▸</c>); a row under
    /// one indented <see cref="SubIndent"/> a level, an openable one's mark in its last indent's cells (<c>▸ Files</c>). Pure.
    /// </summary>
    public static string RowLabel(ContextRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string mark = (row.Expanded ? ExpandedMark : CollapsedMark).ToString();
        return row.Depth <= 0 ? row.Label + (row.Expandable ? " " + mark : "")
            : row.Expandable ? new string(' ', (row.Depth - 1) * SubIndent) + mark + " " + row.Label
            : new string(' ', row.Depth * SubIndent) + row.Label;
    }

    /// <summary>The cells a group's row sits in under the Tools row.</summary>
    public const int SubIndent = 2;

    /// <summary>The label column's widest (2026-11-02, the review), its indent included; a longer label ends in an ellipsis. The plain lines keep it whole.</summary>
    public const int LabelCap = 24;

    /// <summary>
    /// <paramref name="text"/> in at most <paramref name="cells"/> cells, a cut one ending in <c>…</c> (2026-11-02, the review): by cells, so a
    /// wide glyph in an MCP server's name counts two. Spectre's own ellipsis drops a word too long for its column rather than cutting it.
    /// </summary>
    public static string CutToCells(string text, int cells) => TextCells.Cut(text, cells);   // the one cut (2026-11-02, review P2-9)

    /// <summary>The bar's pieces in order with their tokens: prompt, tools, history, pictures, thinking (the free part is what the window has left).</summary>
    public static IReadOnlyList<(ContextPiece Piece, long Tokens)> BarPieces(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        long S(long tokens) => facts.Scaled(tokens);   // scaled to the count (2026-11-28)
        var pieces = new List<(ContextPiece, long)>(5) { (ContextPiece.Prompt, S(facts.PromptTokens)), (ContextPiece.Tools, S(facts.ToolTokens)) };
        if (facts.History is { } history)
        {
            pieces.Add((ContextPiece.History, S(history.HistoryTokens)));
            pieces.Add((ContextPiece.Pictures, S(history.PictureTokenCount)));
            pieces.Add((ContextPiece.Thinking, S(history.ThinkingTokens)));
        }
        else
        {
            pieces.Add((ContextPiece.History, S(facts.HistoryTokens ?? 0)));
        }

        return pieces;
    }

    /// <summary>
    /// The bar's cells per piece over <paramref name="width"/> cells (2026-11-01), pure: each piece its share of the window (of the
    /// estimate once that is past the window, so the bar is full), at least one cell for a piece over zero, the boundaries rounded
    /// cumulatively so the last piece takes the rounding; the free cells are what is left. Since 2026-11-02 (the review) a piece never takes
    /// the cells the later pieces over zero need, nor the last free cell while some of the window is free; past the window the pieces share
    /// <c>width − 1</c> cells, the last one the warning's. A bar too narrow for every piece drops the latest.
    /// </summary>
    public static IReadOnlyList<int> BarCells(IReadOnlyList<(ContextPiece Piece, long Tokens)> pieces, long window, int width)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var cells = new int[pieces.Count];
        long total = pieces.Sum(p => p.Tokens);
        long whole = Math.Max(window, total);
        if (whole <= 0 || width <= 0)
        {
            return cells;
        }

        // Past the window, the warning cell; short of it, one free cell.
        int room = total != window && width > 1 ? width - 1 : width;
        long sum = 0;
        int used = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            if (pieces[i].Tokens <= 0 || used >= room)
            {
                continue;
            }

            int later = 0;
            for (int j = i + 1; j < pieces.Count; j++)
            {
                later += pieces[j].Tokens > 0 ? 1 : 0;
            }

            sum += pieces[i].Tokens;
            int cap = Math.Max(used + 1, room - later);
            int end = Math.Min(cap, Math.Max(used + 1, (int)Math.Round(sum * (double)room / whole)));
            cells[i] = end - used;
            used = end;
        }

        return cells;
    }

    /// <summary>
    /// The bar's glyph for a piece (2026-11-02, the review): <c>█</c> in its color; with no color (<c>NO_COLOR</c>, a legacy console) each piece
    /// its own shade so the pieces still tell apart: prompt <c>█</c>, tools <c>▓</c>, history <c>▒</c>, pictures and thinking <c>▚</c>.
    /// </summary>
    public static char PieceGlyph(ContextPiece piece, bool noColor) => !noColor ? '█' : piece switch
    {
        ContextPiece.Prompt or ContextPiece.CacheRead => '█',
        ContextPiece.Tools or ContextPiece.NewPrompt => '▓',
        ContextPiece.History or ContextPiece.Completion => '▒',
        _ => '▚',
    };

    /// <summary>
    /// A piece's color: the prompt Primary, tools Secondary, history Tertiary, pictures Warm, thinking Highlight, free Dimmer, over Warn; the
    /// cache meter's (2026-12-05) cache read Good, new prompt Tint, completion Tertiary (2026-12-07, the user's pick: Dim, chosen because Deep
    /// fails the 2.5 contrast on most built-in themes, read as gray, "off"; Tertiary is at least 5.43 on every built-in theme's background, and
    /// the two meters never share a row).
    /// </summary>
    public static Color PieceColor(ContextPiece piece) => piece switch
    {
        ContextPiece.CacheRead => Theme.Good,
        ContextPiece.NewPrompt => Theme.Tint,
        ContextPiece.Completion => Theme.Tertiary,
        ContextPiece.Prompt => Theme.Primary,
        ContextPiece.Tools => Theme.Secondary,
        ContextPiece.History => Theme.Tertiary,
        ContextPiece.Pictures => Theme.Warm,
        ContextPiece.Thinking => Theme.Highlight,
        ContextPiece.Over => Theme.Warn,
        _ => Theme.Dimmer,
    };

    private static Style PieceStyle(ContextPiece piece) => new(PieceColor(piece));

    /// <summary>
    /// The Context tab as plain lines (2026-11-01), for a console with no pane: <c>Context: ~21,400 of 32,768 tokens (65%, n_ctx on /props)</c>,
    /// the legend (2026-11-27, <see cref="PlainLegend"/>), the reference line, then a line per row (<c>prompt: ~3.1k (Rules 1.4k · Project
    /// 0.9k)</c>, a group's two spaces in); a note already in parentheses gets no second pair.
    /// </summary>
    public static IReadOnlyList<string> ContextLines(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        // The model line first (2026-12-05, the pane's order; the Model section's copy after the breakdown until then), whole: no width here.
        string[] model = ModelLine(facts) is { } modelLine ? [modelLine] : [];
        // The count itself when nothing changed since (2026-11-28), else the scaled estimate and the next-request note.
        long figure = facts.CountMatches ? facts.LastCounted : facts.ShownEstimate;
        string mark = facts.CountMatches ? "" : EstimateMark.ToString();
        string next = facts is { CountMatches: false, Calibrated: true, Ahead: false } ? "; " + NextRequest(facts.LastCounted) : "";
        var lines = new List<string>(13);
        lines.AddRange(model);
        lines.AddRange(
        [
            facts.Window is { } w
                ? $"Context: {mark}{N0(figure)} of {N0(w.Tokens)} tokens ({PercentText(Percent(figure, w) ?? 0)}, {w.Source}){next}"
                : $"Context: {mark}{N0(figure)} tokens; window {WindowUnknown}{next}",
            PlainLegend(facts),
        ]);
        if (ContextReference(facts) is { } reference)
        {
            lines.Add("(" + reference + ")");
        }

        foreach (var row in ContextRows(facts))
        {
            string label = row.Depth > 0 ? new string(' ', SubIndent * row.Depth) + row.Label : row.Label.ToLowerInvariant();
            string note = row.Note.Length == 0 ? "" : row.Note.StartsWith('(') ? " " + row.Note : " (" + row.Note + ")";
            lines.Add(label + ": " + row.Value + note);
        }

        if (facts.ClaudeCode)
        {
            lines.Add("(" + ClaudeCodeContext + ")");   // the breakdown since 2026-12-11, the note under it
        }

        return lines;
    }

    /// <summary>The plain lines of the Claude Code plan's limits (2026-12-11): <c>Plan limits — 5-hour: 14% · resets 3:00 PM</c>, one a row; none with no rows. Pure.</summary>
    public static IReadOnlyList<string> PlanLimitLines(IReadOnlyList<(string Label, string Value)> rows) =>
        [.. rows.Select(r => global::NeonSidekick.Claude.ClaudeCliText.PlanLimitsHeading + " — " + r.Label + ": " + r.Value)];

    // ── Plain lines and the hint row ────────────────────────────────────────

    /// <summary>A short count for the hint row: <c>980</c>, <c>12.5k</c>, <c>1.2M</c>.</summary>
    public static string CompactNumber(long tokens) => tokens switch
    {
        >= 1_000_000 => (tokens / 1_000_000d).ToString("0.0", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (tokens / 1_000d).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        _ => tokens.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary><see cref="CompactNumber"/> with its unit: <c>980 tokens</c>, <c>12.5k tokens</c> — the hint row while no window frames the count.</summary>
    public static string Compact(long tokens) => CompactNumber(tokens) + " tokens";

    /// <summary><c>42.3 tok/s</c> with one decimal, <c>42 tok/s</c> with none.</summary>
    public static string Speed(double tokensPerSecond, int decimals) =>
        tokensPerSecond.ToString(decimals > 0 ? "F" + decimals.ToString(CultureInfo.InvariantCulture) : "F0", CultureInfo.InvariantCulture) + " tok/s";

    // ── The reply footer (2026-11-01, feature idea #4) ──────────────────────

    /// <summary>What stands between a footer's parts, and before a slow tool's time. Pinned.</summary>
    public const string FooterSeparator = " · ";

    /// <summary>A tool that took this long or more shows its time on its result line, with <see cref="Settings.AppSettingsData.ReplyFooter"/> on. Pinned.</summary>
    public static readonly TimeSpan SlowTool = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The dim line under a reply (<see cref="Settings.AppSettingsData.ReplyFooter"/>): <c>12.4s · 812 tok · 48 tok/s · 3 tool calls · qwen3-32b</c>, a
    /// part with no data left out (no usage report: the time, the tool calls and the model; "tool calls" since 2026-11-02, the review, as the
    /// run's summary counts them). The time as the thinking fold writes it
    /// (<see cref="UI.ThinkingFoldText.Duration"/>), the speed whole, the model its id's last path segment. Pinned.
    /// </summary>
    public static string Footer(FooterFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var parts = new List<string>(5) { UI.ThinkingFoldText.Duration(facts.Elapsed) };
        if (facts.OutputTokens > 0)
        {
            parts.Add(CompactNumber(facts.OutputTokens) + " tok");
        }

        if (facts.TokensPerSecond is double speed && speed > 0)
        {
            parts.Add(Speed(speed, 0));
        }

        if (facts.ToolCalls > 0)
        {
            parts.Add(Plural(facts.ToolCalls, "tool call", "tool calls"));
        }

        if (ChatScreen.ModelLabel(facts.Model) is { Length: > 0 } model)
        {
            parts.Add(model);
        }

        return string.Join(FooterSeparator, parts);
    }

    /// <summary>A slow tool's suffix on its result line, <c> · 2.1s</c>; null under <see cref="SlowTool"/>. Pinned.</summary>
    public static string? ToolTime(TimeSpan took) => took < SlowTool ? null : FooterSeparator + UI.ThinkingFoldText.Duration(took);

    /// <summary><c>0.8 s</c>.</summary>
    public static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";

    /// <summary>
    /// The hint row's part, on one base: the context in use over the window, its share, and the last
    /// known speed (<c>4.6k / 151.4k · 3% · 42 tok/s</c>; <see cref="TokenTally.LastKnownSpeed"/> since 2026-10-26, the user's
    /// choice: a reply of untimed requests alone keeps the one before's); <c>4.6k tokens · 42 tok/s</c> while the
    /// window is unknown; null while nothing is in the context (before the first reply, after
    /// <c>/clear</c>) and while <see cref="TokenTally.HintHidden"/> (an LLM connect, 2026-10-03, until the new
    /// model reports), so the row reads as before. Never the conversation's summed total: that
    /// counts the re-sent history once per request and sits several times past the real context.
    /// </summary>
    public static string? HintPart(TokenTally tally, ContextLength? window) => HintParts(tally, window)?.Joined;

    /// <summary>
    /// <see cref="HintPart"/> in its three figures (2026-10-15, the Web UI's status row, which drops them one by one on a narrow phone): the
    /// context in use (over the window when known), its share, and the speed. Null as <see cref="HintPart"/> is.
    /// </summary>
    public static UsageParts? HintParts(TokenTally tally, ContextLength? window)
    {
        ArgumentNullException.ThrowIfNull(tally);
        long inUse = tally.LastRequest.Total;
        if (inUse == 0 || tally.HintHidden)
        {
            return null;
        }

        return ContextParts(inUse, window, "", tally.LastKnownSpeed is { } speed ? Speed(speed, 0) : null);
    }

    /// <summary>What marks an estimated figure in <c>/usage</c> (the busy row's too until 2026-12-05, the user's ask: its figures update live, unmarked). Pinned.</summary>
    public const string EstimateMark = "~";

    /// <summary>
    /// The busy row's part (2026-09-25, <c>Model › Mid-turn usage</c>): the <see cref="HintPart"/> shape while a turn runs.
    /// <see cref="MidTurnUsage.LastKnown"/> is the server's figures as of the last completed request, the speed
    /// <see cref="TokenTally.LastKnownSpeed"/> (the turn before's until this one reports). <see cref="MidTurnUsage.Estimate"/>
    /// is the same until the request streaming now (<paramref name="live"/>) has a chunk, then every figure estimated: the last request's
    /// total plus the chunks streamed, and the chunks' rate (<c>5.1k / 151.4k · 3% · 41 tok/s</c>; marked <see cref="EstimateMark"/> until
    /// 2026-12-05, the user's ask: the figures still move, unmarked). The base leaves out what the request added before it streamed (the new
    /// message, the tool results) — the server's report puts it right when the request ends. Null while nothing is known,
    /// and the last-known figures null while <see cref="TokenTally.HintHidden"/> (2026-10-03: another model's, through a
    /// load's spinner); the live estimate still shows then, being the new model's own count. Before the live rate is given
    /// (<see cref="StreamMeter.MinRateSpan"/>, 2026-10-26) the speed is the last known one, and none while hidden.
    /// </summary>
    public static string? BusyHintPart(TokenTally tally, ContextLength? window, MidTurnUsage mode, StreamMeter.Reading live) =>
        BusyHintParts(tally, window, mode, live)?.Joined;

    /// <summary><see cref="BusyHintPart"/> in its three figures (2026-10-15), unmarked since 2026-12-05; the speed <see cref="TokensPerSecond"/>'s.</summary>
    public static UsageParts? BusyHintParts(TokenTally tally, ContextLength? window, MidTurnUsage mode, StreamMeter.Reading live)
    {
        ArgumentNullException.ThrowIfNull(tally);
        var (inUse, estimated) = InUse(tally, mode, live);
        if (estimated)
        {
            return ContextParts(inUse, window, "", TokensPerSecond(tally, mode, live) is { } rate ? Speed(rate, 0) : null);
        }

        if (inUse == 0 || tally.HintHidden)
        {
            return null;
        }

        return ContextParts(inUse, window, "", tally.LastKnownSpeed is { } speed ? Speed(speed, 0) : null);
    }

    /// <summary>
    /// The performance bar's TOKS figure (2026-12-05, the user's ask): the busy row's speed, from one place so the two never disagree. While a
    /// request streams under <see cref="MidTurnUsage.Estimate"/> with a rate given, that rate (even while <see cref="TokenTally.HintHidden"/>: it
    /// is the new model's own); else null while hidden (another model's speed); else <see cref="TokenTally.LastKnownSpeed"/>. Idle after
    /// <c>/clear</c> the Status bar shows no usage, but this keeps the model's last speed: it is still that model's. Pure.
    /// </summary>
    public static double? TokensPerSecond(TokenTally tally, MidTurnUsage mode, StreamMeter.Reading live)
    {
        ArgumentNullException.ThrowIfNull(tally);
        if (mode == MidTurnUsage.Estimate && live is { Streaming: true, Chunks: > 0, ChunksPerSecond: { } rate })
        {
            return rate;
        }

        return tally.HintHidden ? null : tally.LastKnownSpeed;
    }

    /// <summary>
    /// The performance bar's TTFT figure (2026-12-06, the user's ask): the latest request's wait for its first token, <see cref="TokenTally.LastKnownWait"/>;
    /// null while <see cref="TokenTally.HintHidden"/> (after a connect, until the new model's first report), as <see cref="TokensPerSecond"/> is. It
    /// changes when the request's usage report lands, at its end (2026-12-07, review #27), never as the first token arrives nor counting up
    /// while a request waits. Pure.
    /// </summary>
    public static TimeSpan? FirstTokenWait(TokenTally tally)
    {
        ArgumentNullException.ThrowIfNull(tally);
        return tally.HintHidden ? null : tally.LastKnownWait;
    }

    /// <summary>
    /// The performance bar's CTX share (2026-11-21, the user's ask): counted as the Status bar's usage counts it, from the same figure (shown
    /// where the Status bar hides its usage, as after a connect; a review). Idle and under <see cref="MidTurnUsage.LastKnown"/> the last request's; under <see cref="MidTurnUsage.Estimate"/>,
    /// while a request streams, that plus the chunks streamed. Null while the window is unknown (the meter shows –); 0 with nothing in use
    /// (before the first reply, after <c>/clear</c>). Not hidden by <see cref="TokenTally.HintHidden"/>: after a connect the history and its
    /// size cross over, the auto-compact judges by the same figure, and the meter shows no speed to mislead. Pure.
    /// </summary>
    public static int? ContextPercent(TokenTally tally, ContextLength? window, MidTurnUsage mode, StreamMeter.Reading live)
    {
        ArgumentNullException.ThrowIfNull(tally);
        if (window is not { Tokens: > 0 })
        {
            return null;
        }

        return Percent(InUse(tally, mode, live).Tokens, window) ?? 0;
    }

    /// <summary>
    /// The context in use as the busy row counts it: the request streaming now added to the last one's total under
    /// <see cref="MidTurnUsage.Estimate"/> once it has a chunk (never so while idle: the meter is not streaming), else the last request's.
    /// </summary>
    private static (long Tokens, bool Estimated) InUse(TokenTally tally, MidTurnUsage mode, StreamMeter.Reading live)
    {
        long known = tally.LastRequest.Total;
        return mode == MidTurnUsage.Estimate && live is { Streaming: true, Chunks: > 0 } ? (known + live.Chunks, true) : (known, false);
    }

    /// <summary>
    /// The context in use over the window (<c>4.6k / 151.4k</c>) and its share (<c>3%</c>), or <c>4.6k tokens</c> and no share while the window
    /// is unknown; <paramref name="mark"/> ahead of each figure, then <paramref name="speed"/> as given.
    /// </summary>
    private static UsageParts ContextParts(long inUse, ContextLength? window, string mark, string? speed) =>
        Percent(inUse, window) is { } percent
            ? new UsageParts(mark + CompactNumber(inUse) + " / " + CompactNumber(window!.Value.Tokens), mark + PercentText(percent), speed)
            : new UsageParts(mark + Compact(inUse), null, speed);

    /// <summary>
    /// The <c>/usage</c> scope lines: the last reply, this conversation, since launch, then the side lines; with nothing counted
    /// <see cref="NothingCounted"/> and the side lines. The context line left them on 2026-11-27: <see cref="ContextLines"/>' headline covers it.
    /// </summary>
    /// <remarks>Since 2026-11-30 (Item #10) the scopes are the last reply, this run and this session; an empty this run is left out, as an
    /// empty last reply is, and the last reply's note only once this run counted something.</remarks>
    public static IReadOnlyList<string> Lines(TokenTally tally)
    {
        ArgumentNullException.ThrowIfNull(tally);
        if (tally.WholeSession.IsEmpty)
        {
            var nothing = new List<string> { NothingCounted };
            nothing.AddRange(ApartLines(tally));
            return nothing;
        }

        // A scope whose figures equal the next one's joins it under one heading (2026-11-28, Item #2 of the /usage cleanup, the user's call):
        // after one reply the three lines said the same thing three times.
        var scopes = new List<(string Scope, bool Summed, string Figures)>(3);
        if (!tally.LastReply.IsEmpty)
        {
            scopes.Add(("last reply", false, Figures(tally.LastReply, averaged: false)));
        }

        if (!tally.Conversation.IsEmpty)
        {
            scopes.Add(("this run", true, Figures(tally.Conversation, averaged: true)));
        }

        scopes.Add(("this session", true, Figures(tally.WholeSession, averaged: true)));
        var lines = new List<string>(5);
        if (tally.LastReply.IsEmpty && !tally.Conversation.IsEmpty)
        {
            lines.Add(LastReplyUnreported);
        }

        foreach (var group in MergedScopes(scopes, s => s.Figures))
        {
            string scope = string.Join(Sep, group.Select(s => s.Scope)) + (group.All(s => s.Summed) ? " (" + SummedNote + ")" : "");
            lines.Add("Tokens — " + scope + ": " + group[0].Figures);
        }

        if (tally.UnreportedReplies > 0)
        {
            lines.Add("(" + Unreported(tally.UnreportedReplies) + ")");
        }

        lines.AddRange(InTotalsRows(tally).Select(row => row.Label.ToLowerInvariant() + ": " + row.Value));   // every side request (2026-11-29)
        lines.AddRange(ApartLines(tally));
        return lines;
    }

    /// <summary>The plain lines of <see cref="ApartRows"/>: <c>claude: …</c>, <c>botchat: …</c>, <c>advisors: …</c>.</summary>
    /// <remarks>An advisor's or bot's row under its total keeps its name's case (<c>  Amanda: …</c>, 2026-11-29: the name is the profile's
    /// or bot's own).</remarks>
    private static IEnumerable<string> ApartLines(TokenTally tally) => ApartRows(tally).Select(row =>
        (row.Label.StartsWith(SubRowIndent, StringComparison.Ordinal) ? row.Label : row.Label.ToLowerInvariant()) + ": " + row.Value);

    private static string Unreported(int count) => Plural(count, "reply", "replies") + " reported no usage";

    /// <summary>
    /// <c>Tokens — last reply: 1,240 (1,102 in, 138 out, 120 reasoning, 2 requests) · 0.8 s to first token · 46.0 tok/s</c>.
    /// The reasoning count only when one was reported: a sentence has no column to hold the dash the tab's row shows.
    /// </summary>
    private static string Figures(TokenUsage usage, bool averaged)
    {
        string reasoning = ReasoningValue(usage) is { } count ? count + " thinking, " : "";
        string cached = usage.CacheRead is { } read and > 0 ? N0(read) + " cached, " : "";
        string line = $"{N0(usage.Total)} ({N0(usage.Input)} in, {cached}{N0(usage.Output)} out, {reasoning}{Plural(usage.Requests, "request", "requests")})";
        if (usage.CostUsd is { } cost)
        {
            line += Sep + global::NeonSidekick.Claude.ClaudeText.Dollars(cost);
        }
        if (Wait(usage, averaged) is { } wait)
        {
            line += Sep + Seconds(wait) + " to first token";
        }

        if (usage.TokensPerSecond is { } speed)
        {
            line += Sep + Speed(speed, 1);
        }

        return line;
    }

    /// <summary>
    /// Runs of neighbouring scopes whose <paramref name="figures"/> are equal (2026-11-28, Item #2 of the /usage cleanup), in order: the token
    /// table and the plain lines join each run under one heading. Pure.
    /// </summary>
    internal static List<List<T>> MergedScopes<T>(IReadOnlyList<T> scopes, Func<T, string> figures)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        var runs = new List<List<T>>(scopes.Count);
        foreach (var scope in scopes)
        {
            // A scope with nothing in it never joins or takes a neighbor (2026-11-29, the review of 48472034's #26): two empty columns after
            // /clear are two columns, each under its own heading.
            if (runs.Count > 0 && figures(scope) is { Length: > 0 } key && figures(runs[^1][0]) == key)
            {
                runs[^1].Add(scope);
            }
            else
            {
                runs.Add([scope]);
            }
        }

        return runs;
    }

    /// <summary>The wait a row shows: the scope's whole wait, or per request for an aggregate — null for an aggregate with nothing counted (the conversation after <c>/clear</c>).</summary>
    private static TimeSpan? Wait(TokenUsage usage, bool averaged) =>
        averaged ? usage.AverageToFirstToken : usage.WaitUnknown ? null : usage.ToFirstToken;   // a burst's wait is unknown, never 0 s (2026-10-26)

    private static string N0(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary><c>1 reply</c>, <c>2 replies</c>.</summary>
    public static string Plural(long count, string one, string many) =>
        count == 1 ? "1 " + one : N0(count) + " " + many;
}

/// <summary>
/// The usage figures the hint row joins (2026-10-15): the tokens in use (over the window when known), the share, the speed — each with its own
/// estimate mark. <see cref="Joined"/> is the hint row's text; the Web UI shows them apart so a narrow phone can drop one.
/// </summary>
public sealed record UsageParts(string Tokens, string? Percent, string? Speed)
{
    /// <summary>The figures as the hint row reads them: <c>4.6k / 151.4k · 3% · 42 tok/s</c>.</summary>
    public string Joined => Tokens + (Percent is null ? "" : UsageText.Sep + Percent) + (Speed is null ? "" : UsageText.Sep + Speed);

    /// <summary>
    /// The figures less what the performance bar shows (2026-12-05, the user's ask): the share while its CTX meter is drawn, the speed while TOKS
    /// is. The token count always stays (no meter shows it), so the Status bar's item never empties. Pure.
    /// </summary>
    public UsageParts Without(bool percent, bool speed) => this with { Percent = percent ? null : Percent, Speed = speed ? null : Speed };
}

/// <summary>One section of the <c>/usage</c> pane (2026-10-16): its heading, its note on the rule, its label and value rows.</summary>
public sealed record UsageSection(string Heading, string Note, IReadOnlyList<(string Label, string Value)> Rows);

/// <summary>
/// The <c>/usage</c> pane's sections as <see cref="UsageText.Sections"/> gives them (2026-10-16): in order, the Context one first; the extras
/// standing apart while nothing was counted (<see cref="NothingYet"/>); and <see cref="Nothing"/> when there is nothing to show at all.
/// </summary>
public sealed record UsageSections(IReadOnlyList<UsageSection> Sections, IReadOnlyList<(string Label, string Value)> Apart, bool NothingYet, bool Nothing);

/// <summary>
/// What the reply footer says (2026-11-01, feature idea #4, <see cref="UsageText.Footer"/>): the turn's time less the app's asks inside its tools,
/// the reply's output tokens (0: none reported), its decode speed (null: untimed), the model's own tool calls and the model's id.
/// </summary>
public sealed record FooterFacts(TimeSpan Elapsed, long OutputTokens, double? TokensPerSecond, int ToolCalls, string? Model);

/// <summary>
/// One offered tool group on the <c>/usage</c> Context tab (2026-11-01): its label, its tools, their estimated weight, the setting that switches
/// it (2026-11-27, for Space and Enter on its row; it was a bool), and (2026-11-27) the MCP server whose row it is. The prompt's tokens its
/// switch also took out went on 2026-11-28 (Item #2 of the /usage cleanup: a group's share is its own tokens).
/// </summary>
public sealed record ContextToolGroup(string Label, int Tools, long Tokens, SettingsField? Switch, string? McpServer = null)
{
    /// <summary>Whether a setting switches it.</summary>
    public bool Switchable => Switch is not null;

    /// <summary>Its tools for an open row (2026-11-28): the offered ones, then the ones switched off in /tools.</summary>
    public IReadOnlyList<ContextTool> ToolList { get; init; } = [];

    /// <summary>Listed under Off because its switch is on but every tool is switched off by name (2026-11-28); Space turns them all on.</summary>
    public bool AllToolsOff { get; init; }

    /// <summary>Listed when the visit began, every tool switched off since (2026-11-28): kept in place at 0, dimmed, its tools still open.</summary>
    public bool Emptied { get; init; }

    /// <summary>
    /// Listed under Off with <see cref="AllToolsOff"/> because its own switch is off too (2026-11-29, the review of 48472034's #61, the
    /// user's call D3): one Space turns on the switch and its tools together, and Space again switches both back off.
    /// </summary>
    public bool SwitchOff { get; init; }

    /// <summary>
    /// Offered only by a mode (2026-11-29, the review's #13): the Ralph, audit, project-notes and plan groups, which /tools doesn't list and
    /// no switch turns off; Space says so (<see cref="UsageText.NoSwitchHereNotice"/>).
    /// </summary>
    public bool ModeOnly { get; init; }
}

/// <summary>
/// One tool under an open group (2026-11-28): its full name (the flip's), its tokens as the wire would send it, whether it is switched off in
/// /tools, whether it has a switch of its own (/tools or /mcp lists it), and whether a private conversation withholds it.
/// </summary>
public sealed record ContextTool(string Name, long Tokens, bool Off, bool Switchable, bool Withheld = false);

/// <summary>What a Context row is (2026-11-28), for its keys and its hint.</summary>
public enum ContextRowKind
{
    Prompt,
    Section,
    Tools,
    Group,
    Tool,
    OffGroups,
    History,
    Pictures,
    Thinking,
    Free,
    Over,

    /// <summary>A row under the open Skills section (2026-11-29): the directive (<see cref="ContextRow.Skill"/> null) or a skill.</summary>
    Skill,

    /// <summary>A row under an open skill (2026-11-29, Item #17): its SKILL.md (<see cref="ContextSkillLoad.Path"/> null) or a file, as the history holds them since 2026-12-02.</summary>
    SkillFile,

    /// <summary>One of History's parts (<see cref="ContextRow.Part"/>).</summary>
    HistoryPart,

    /// <summary>A tool's row under Tool results, or under Tool calls since 2026-11-30 (told apart by <see cref="ContextRow.Parent"/>).</summary>
    HistoryTool,

    /// <summary>A skill's row under Tool results › load_skill (2026-12-02, the user's ask): its label the skill's name.</summary>
    HistorySkill,

    /// <summary>A turn under Turns (<see cref="ContextRow.RewindBack"/> null on the summary and opening rows).</summary>
    HistoryTurn,

    /// <summary>One picture under Pictures (2026-12-01, the user's ask; <see cref="ContextRow.Picture"/>).</summary>
    Picture,

    /// <summary>The pinned favorites' row under the System prompt (2026-12-01, the user's ask: Space unpins; <see cref="ContextFacts.PinnedRow"/>).</summary>
    Pinned,
}

/// <summary>History's parts (2026-11-29, Item #31).</summary>
public enum HistoryPartKind
{
    Messages,
    ToolCalls,
    ToolResults,
    Documents,
    Turns,
}

/// <summary>
/// A tool's results in the history (2026-11-29): the tool (empty when its call is gone), how many and their tokens; since 2026-11-30 also a
/// tool's calls (<see cref="Count"/> was <c>Results</c>, shared by both lists).
/// </summary>
public sealed record ContextHistoryTool(string Tool, int Count, long Tokens);

/// <summary>
/// A picture in the history (2026-12-01, the user's ask: Pictures opens into each one): its name, the turn it came in (<c>/rewind</c>'s
/// number, 0 before the first), the tool it came from (null: you), its tokens, whether it is in the turns a prune keeps, and the part itself,
/// which its row's Space takes out (<see cref="Llm.ConversationHistory.TakePictureOut"/>).
/// </summary>
public sealed record ContextPicture(string Label, int Turn, string? Source, long Tokens, bool Recent, Microsoft.Extensions.AI.DataContent Part);

/// <summary>A turn of the history (2026-11-29): the turn <c>/rewind</c> offers (null for a compact's summary) and its tokens.</summary>
public sealed record ContextTurn(RewindTurn? Turn, long Tokens);

/// <summary>
/// The visit's first order (2026-11-28, Item #1 of the /usage cleanup): the groups' labels, each group's tools, the prompt's sections and the
/// groups under Off, so a flip that shrinks a row never moves it from under the cursor.
/// </summary>
public sealed record ContextOrder(IReadOnlyList<string> Groups, IReadOnlyDictionary<string, IReadOnlyList<string>> Tools, IReadOnlyList<string> Sections, IReadOnlyList<string> Off)
{
    /// <summary>The Skills section's skills (2026-11-29), so a skill turned off stays in its place.</summary>
    public IReadOnlyList<string> Skills { get; init; } = [];

    /// <summary>Tool results' tools (2026-11-29), so a prune that shrinks one never moves the cursor's row.</summary>
    public IReadOnlyList<string> HistoryTools { get; init; } = [];

    /// <summary>Tool calls' tools (2026-11-30), likewise.</summary>
    public IReadOnlyList<string> HistoryCallTools { get; init; } = [];
}

/// <summary>
/// A skill in the Context tab's Skills section (2026-11-29, the user's ask): the skill, its catalog entry's tokens and whether it was turned
/// off from the tab this visit; since 2026-12-02 what the history holds of it (the files on disk, read for an open skill, until then).
/// </summary>
public sealed record ContextSkill(Skill Skill, long Tokens, bool Off = false)
{
    public string Name => Skill.Name;

    /// <summary>Its SKILL.md first, then the files read from it, as the history holds them (2026-12-02); empty for none.</summary>
    public IReadOnlyList<ContextSkillLoad> Loads { get; init; } = [];
}

/// <summary>
/// What the history holds of a skill (2026-12-02, the user's ask: only what's loaded): its SKILL.md (<see cref="Path"/> null, the
/// instructions <c>load_skill</c> returned) or a file read from it, how many times, and their tokens there together.
/// </summary>
public sealed record ContextSkillLoad(string Skill, string? Path, int Count, long Tokens);

/// <summary>The pieces of the Context tab, each with its color on the bar and its row.</summary>
public enum ContextPiece
{
    Prompt,
    Tools,
    History,
    Pictures,
    Thinking,
    Free,
    Over,

    // The Tokens section's cache meter (2026-12-05): never a Context row, so never a stop.
    CacheRead,
    NewPrompt,
    Completion,
}

/// <summary>
/// A row of the Context tab: its label, figure, dim note, piece (its color) and whether it is a row under another (a group under Tools, since
/// 2026-11-28 a tool or a prompt section too); since 2026-11-27 its tokens (the row bar's), whether it is dimmed off, and the group it is or
/// sits under (null for the rest). Since 2026-11-28 its kind, its depth, the tool it is, whether it opens and is open, and the open row it sits under.
/// </summary>
public sealed record ContextRow(string Label, string Value, string Note, ContextPiece Piece, bool Sub = false, long Tokens = 0, bool Off = false, ContextToolGroup? Group = null)
{
    public ContextRowKind Kind { get; init; }

    /// <summary>0 for a top row, 1 under it (a group, a section, the Off row), 2 a group's tool or a group under Off, 3 a tool under that.</summary>
    public int Depth { get; init; }

    public ContextTool? Tool { get; init; }

    public bool Expandable { get; init; }

    public bool Expanded { get; init; }

    /// <summary>The open row's key a tool or section row sits under (its group's label, <see cref="UsageText.PromptLabel"/>).</summary>
    public string? Parent { get; init; }

    /// <summary>A group under the Off row, or one of its tools.</summary>
    public bool UnderOff { get; init; }

    /// <summary>The skill a Skills section row is or sits under (2026-11-29); null on the directive.</summary>
    public ContextSkill? Skill { get; init; }

    /// <summary>A skill's file row's load (2026-11-29, Item #17; what the history holds since 2026-12-02).</summary>
    public ContextSkillLoad? File { get; init; }

    /// <summary>Which of History's parts a <see cref="ContextRowKind.HistoryPart"/> row is (2026-11-29, Item #31).</summary>
    public HistoryPartKind? Part { get; init; }

    /// <summary>A turn row's <c>/rewind</c> argument (2026-11-29): how many turns back; null on the summary and opening rows.</summary>
    public int? RewindBack { get; init; }

    /// <summary>
    /// A History tool row's raw tool name (2026-11-30, Item #9: Space prunes that tool only): <c>""</c> on the <c>other</c> row (results whose
    /// call is gone), so a tool really named <c>other</c> isn't confused with it.
    /// </summary>
    public string? HistoryToolName { get; init; }

    /// <summary>A picture row's picture (2026-12-01).</summary>
    public ContextPicture? Picture { get; init; }

    /// <summary>
    /// The row's share of the window (<c>21%</c>, <c>&lt;1%</c>), the start of <see cref="Note"/>, drawn in a column of its own since
    /// 2026-11-29 (the user's ask and pick: column headers on the tree); null without a window, at 0 tokens or on an off row.
    /// </summary>
    public string? Share { get; init; }

    /// <summary>The rest of <see cref="Note"/> after <see cref="Share"/> (2026-11-29): the Details column.</summary>
    public string Detail => Share is { } share && Note.StartsWith(share, StringComparison.Ordinal)
        ? Note[share.Length..].TrimStart(' ', '·').TrimStart()
        : Note;
}

/// <summary>
/// What the <c>/usage</c> Context tab is built from (2026-11-01), gathered by the screen without side effects: the window, the server's last
/// count (0 for none), the system prompt's sections and the offered tool groups as estimated tokens, the history's breakdown (mid-reply the
/// turn's last request's, <see cref="AsLastSent"/>; null before it), its turns, the preserve-thinking switch and whether the server is Claude Code.
/// </summary>
public sealed record ContextFacts(
    ContextLength? Window,
    long LastCounted,
    IReadOnlyList<(string Label, long Tokens)> PromptParts,
    IReadOnlyList<ContextToolGroup> Groups,
    string? NoToolsNote,
    ConversationCompactor.TokenEstimate? History,
    int Turns,
    bool PreserveThinking,
    bool ClaudeCode = false,
    string? ModelId = null,
    string? Server = null)
{
    /// <summary>Whether the server takes back only the turn in flight's thinking whatever <see cref="PreserveThinking"/> says (2026-11-02, the review).</summary>
    public bool InFlightOnly { get; init; }

    /// <summary>Whether <see cref="History"/> is the turn's last request's, read mid-reply (2026-11-02, the review).</summary>
    public bool AsLastSent { get; init; }

    /// <summary>Whether the wait is a reply's, not a model load's or a <c>/print</c>'s (2026-11-02, the review).</summary>
    public bool ReplyRunning { get; init; }

    /// <summary>Whether this conversation sent anything, so a zero <see cref="LastCounted"/> is a forgotten count (2026-11-02, the review).</summary>
    public bool Sent { get; init; }

    /// <summary>Whether <see cref="LastCounted"/> is the previous model's: a connect since, and no count of the new one (2026-11-02, the review).</summary>
    public bool PreviousModel { get; init; }

    /// <summary>
    /// The running embedded server's KV cache precision, <c>16-bit</c>, <c>8-bit</c> or <c>4-bit</c> (2026-12-04, the user's ask: what the window
    /// costs, whether set or <c>fit</c>'s pick), before the headline's count until 2026-12-05, at the model line's end since (<see cref="UsageText.ModelLine"/>);
    /// null when the conversation isn't on the embedded server.
    /// </summary>
    public string? KvCache { get; init; }

    /// <summary>Whether the embedded model sleeps (2027-01-01): the window, the KV cache and the count are its last load's, and the model line says so.</summary>
    public bool Asleep { get; init; }

    /// <summary>
    /// The Claude Code plan's limits as rows (2026-12-11, the user's ask, <see cref="Claude.ClaudeCliText.PlanRows"/>): a section after Tokens once
    /// any Claude Code process reported them this run; empty before.
    /// </summary>
    public IReadOnlyList<(string Label, string Value)> PlanLimits { get; init; } = [];

    /// <summary>The groups switched off from the tab during this visit (2026-11-27), as they were: dimmed rows in their place, Space turning them on.</summary>
    public IReadOnlyList<ContextToolGroup> SwitchedOff { get; init; } = [];

    /// <summary>The rows open this visit (2026-11-28): group labels, <see cref="UsageText.PromptLabel"/> and <see cref="UsageText.OffLabel"/>.</summary>
    public IReadOnlySet<string> Expanded { get; init; } = NoneOpen;

    /// <summary>The skills the prompt's Skills section sends (2026-11-29), each its catalog entry's tokens; empty while the block isn't sent.</summary>
    public IReadOnlyList<ContextSkill> SkillParts { get; init; } = [];

    /// <summary>History's tool results by tool (2026-11-29, Item #31); null mid-reply, when the list isn't read.</summary>
    public IReadOnlyList<ContextHistoryTool>? HistoryTools { get; init; }

    /// <summary>History's tool calls by tool (2026-11-30, the user's pick); null mid-reply, as <see cref="HistoryTools"/> is.</summary>
    public IReadOnlyList<ContextHistoryTool>? HistoryCallTools { get; init; }

    /// <summary>What the history holds of each skill (2026-12-02, the user's ask), by skill and file; null mid-reply, as <see cref="HistoryTools"/> is.</summary>
    public IReadOnlyList<ContextSkillLoad>? HistorySkillLoads { get; init; }

    /// <summary>History's turns, oldest first (2026-11-29); null mid-reply.</summary>
    public IReadOnlyList<ContextTurn>? HistoryTurns { get; init; }

    /// <summary>The history's pictures, oldest first (2026-12-01); null mid-reply.</summary>
    public IReadOnlyList<ContextPicture>? HistoryPictures { get; init; }

    /// <summary>The pinned favorites' label among <see cref="PromptParts"/> (2026-12-01), null with no pin: its row is <see cref="ContextRowKind.Pinned"/>.</summary>
    public string? PinnedRow { get; init; }

    /// <summary>Whether messages sit before the first turn (an opening pair, 2026-11-29): its row takes the rounding.</summary>
    public bool HistoryOpening { get; init; }

    /// <summary>The history's tool calls and results (2026-11-29), counted at idle.</summary>
    public int HistoryCalls { get; init; }

    public int HistoryResults { get; init; }

    /// <summary>What a prune would free now and the turns it keeps (2026-11-29).</summary>
    public long PruneFrees { get; init; }

    public int KeepRecent { get; init; }

    /// <summary>*Model › Compact end-turn* (2026-11-29), for the compact row's note.</summary>
    public CompactMode CompactMode { get; init; }

    /// <summary>The visit's first order (2026-11-28); null sorts by size, as a visit's first build does.</summary>
    public ContextOrder? Order { get; init; }

    /// <summary>The groups off at the visit's start (2026-11-28): under the Off row, each with its would-be figure.</summary>
    public IReadOnlyList<ContextToolGroup> OffGroups { get; init; } = [];

    /// <summary>
    /// What every piece is multiplied by so the pieces add up to the server's count (2026-11-28, Item #2 of the /usage cleanup); 1 while
    /// either side is missing.
    /// </summary>
    public double Scale { get; init; } = 1;

    private static readonly IReadOnlySet<string> NoneOpen = new HashSet<string>(0, StringComparer.Ordinal);

    /// <summary><paramref name="tokens"/> times <see cref="Scale"/>, rounded.</summary>
    public long Scaled(long tokens) => Scale == 1 ? tokens : (long)Math.Round(tokens * Scale);

    /// <summary>The system prompt's estimate: its parts summed.</summary>
    public long PromptTokens => PromptParts.Sum(p => p.Tokens);

    /// <summary>The tools' estimate: the groups summed.</summary>
    public long ToolTokens => Groups.Sum(g => g.Tokens);

    /// <summary>The history's figure: the breakdown's, or mid-reply the last count less the prompt and tools (none before a count).</summary>
    public long? HistoryTokens => History is { } h ? h.HistoryTokens : LastCounted > 0 ? Math.Max(0, LastCounted - PromptTokens - ToolTokens) : null;

    /// <summary>The headline: every piece summed, as the next request would carry them.</summary>
    public long Estimate => PromptTokens + ToolTokens + (History is { } h ? h.Total : HistoryTokens ?? 0);

    /// <summary>The estimate as the tab shows it (2026-11-28): <see cref="Estimate"/> times <see cref="Scale"/>.</summary>
    public long ShownEstimate => Scaled(Estimate);

    /// <summary>Whether a count scaled <see cref="Scale"/> (2026-11-28, <see cref="UsageText.Calibrated"/>).</summary>
    public bool Calibrated { get; init; }

    /// <summary>Whether the count is of the next request, asked before it is sent (2026-12-25, <see cref="UsageText.CountedAhead"/>): no "last" to name.</summary>
    public bool Ahead { get; init; }

    /// <summary>Whether the estimate now is the last count's (2026-11-28): nothing changed since, so the headline shows the count itself.</summary>
    public bool CountMatches { get; init; }
}
