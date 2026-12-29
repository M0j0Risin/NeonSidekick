using Microsoft.Extensions.AI;
using NeonSidekick.Advisors;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── The profile advisors: neon_advisor (2026-10-10) ──────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The advisors' name color over their answers: a steady teal, deeper on a light page (2026-11-17, the admin-themes-render review's #153:
    /// the bright one read at 2:1 on the daylight themes), picked as it is drawn or replayed.
    /// </summary>
    internal static Spectre.Console.Color AdvisorColor => Theme.PageIsLight ? AdvisorLightColor : AdvisorDarkColor;

    internal static readonly Spectre.Console.Color AdvisorDarkColor = new(0x4F, 0xB8, 0xA8);

    internal static readonly Spectre.Console.Color AdvisorLightColor = new(0x18, 0x70, 0x64);

    /// <summary>Each advisor's thread in this session (2026-10-10): stored with the session, read back by a restore, dropped by <see cref="ForgetSession"/>.</summary>
    private readonly AdvisorThreads _advisorThreads = new();

    /// <summary>The advisors' profiles and links (2026-10-10), the links dropped by <see cref="ForgetSession"/> and with the screen.</summary>
    private readonly AdvisorHost _advisorHost;

    /// <summary><c>neon_advisor</c> (2026-10-10), built once; <c>/advisor</c> asks through it too.</summary>
    private readonly NeonAdvisorTool _neonAdvisor;

    /// <summary>The advisors' group (one tool), offered while <c>Advisors enabled</c> is on and an advisor is listed.</summary>
    private readonly IReadOnlyList<AIFunction> _neonAdvisorTools;

    /// <summary>
    /// The advisors' group (2026-10-10): <see cref="NeonAdvisorTool"/> over the host, the settings, the loaded profile's name, the threads,
    /// the tools a turn would offer now with their rules, the conversation, the confirm seam, the view and the tally's advisors bucket
    /// (<see cref="TokenTally.AddAdvisors"/>, later on 2026-10-10). Shared with headless. <paramref name="inPass"/> (2026-11-17): whether a gap
    /// review's or a code audit's pass runs, when a call goes without the advisor's thread.
    /// </summary>
    public static NeonAdvisorTool AdvisorTool(IAdvisorHost host, Func<AppSettingsData> effective, Func<string> master, AdvisorThreads threads, Func<(IReadOnlyList<AIFunction> Tools, string Rules)> offered, Func<IReadOnlyList<ChatMessage>> history, Func<AdvisorEntry, string, CancellationToken, Task<bool?>>? confirm, IAdvisorView? view, Action<TokenUsage, int, string, string, string?>? spent, Func<bool>? inPass = null, string notAskedTail = "") =>
        new(host, effective, master, threads, offered, history, confirm, view, spent, inPass) { NotAskedTail = notAskedTail };

    /// <summary>Whether a turn offers <c>neon_advisor</c>: <c>Advisors enabled</c> on and an advisor listed (2026-10-10). Pure.</summary>
    public static bool AdvisorsOffered(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.Advisors && AdvisorsListed(effective);
    }

    /// <summary>
    /// Whether <c>Advisor list</c> holds an advisor (2026-10-10): the Advisors group shows on <c>/tools</c>, <c>/usage</c> and the Botchat
    /// checklist only then — with none there is nothing it could ask, and its switch lives on <c>/settings › Agents › Advisors</c> beside the list. Pure.
    /// </summary>
    public static bool AdvisorsListed(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return AdvisorRoster.Active(effective.AdvisorList).Count > 0;   // one in service (2026-11-27)
    }

    /// <summary>
    /// The tools an advisor may call (2026-10-10): this chat's turn tools as plan mode narrows them, less the question pane, the
    /// camera, the screen and the advisors themselves, and their rules' text. The tool narrows again (<see cref="Llm.Tools.NeonAdvisorTool.ReadOnlyOf"/>).
    /// No database tool since 2026-10-24 (the database review's J1, decision DB4: an advisor on a hosted API queried the chat's connections
    /// and sent the rows to its provider; redacting arbitrary rows is not possible), and so no database rule in its prompt either: it is
    /// never told of tools it does not have.
    /// </summary>
    public static (IReadOnlyList<AIFunction> Tools, string Rules) AdvisorTurnTools(TurnToolInputs inputs, bool markdown)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var set = ComposeTurnTools(inputs with
        {
            Mentions = MentionSigns.None,   // the question comes from the assistant, not from a line with a list (2026-12-29)
            PlanReadOnly = true, Plan = null, Ask = null, Camera = null, Screen = null, NeonAdvisor = null,
            Sql = null, SqlEnabled = false, Oracle = null, OracleEnabled = false, MySql = null, MySqlEnabled = false,
            Postgres = null, PostgresEnabled = false, Sqlite = null, SqliteEnabled = false, DuckDb = null, DuckDbEnabled = false,
        });
        return set.Tools.Count == 0 ? ([], "") : (set.Tools, set.Rules.DefaultRules(markdown));
    }

    private (IReadOnlyList<AIFunction> Tools, string Rules) AdvisorOffered()
    {
        var effective = _effective();
        return AdvisorTurnTools(TurnInputs(effective), effective.TranscriptMarkdown);
    }

    /// <summary>
    /// <c>Advisors › Confirm</c>'s question, on the turn task: the yes/no pane through the watcher (<see cref="ApproveCommandAsync"/>'s shape; the Claude Code advisor tool's confirm, retired later that day, had it too).
    /// Null (never asked) without the pane or a watcher to run it.
    /// </summary>
    private async Task<bool?> ConfirmNeonAdvisorAsync(AdvisorEntry advisor, string question, CancellationToken turnToken)
    {
        // On the PC's pane and the Web UI's page at once (2026-10-14, ConfirmBothAsync), the first answer winning.
        return await ConfirmBothAsync(AdvisorText.ConfirmQuestion(advisor, question), "The advisor's confirm pane failed: ", turnToken).ConfigureAwait(false);
    }

    /// <summary>The note beside <c>/advisor templates</c> in completion (2026-11-22). Pinned.</summary>
    public const string AdvisorTemplatesNote = "list the advisor templates";

    /// <summary>The note beside <c>/advisor new</c> in completion (2026-11-22). Pinned.</summary>
    public const string AdvisorNewNote = "make an advisor from a template";

    /// <summary>The note beside <c>/advisor list</c> in completion (2026-11-23). Pinned.</summary>
    public const string AdvisorListNote = "open the Advisor list in /settings";

    /// <summary>The template ids <c>/advisor new</c> takes, read without reporting a broken file.</summary>
    private IReadOnlySet<string> AdvisorTemplateIds() =>
        AdvisorTemplates.All(_settings.StorageDirectory).Ids.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <c>/advisor templates</c> and <c>/advisor new &lt;template&gt; [&lt;name&gt;]</c> on the screen (2026-11-22): the list (the home's
    /// problems said first), or the shared <see cref="AdvisorFromTemplate.Create"/>. Nothing joins the model's history or the store.
    /// </summary>
    private void RunAdvisorSetup(AdvisorSetup setup, Settings.AppSettingsData effective, AdvisorTemplateScan scan)
    {
        if (setup.Kind == AdvisorSetupKind.NewUsage)
        {
            _transcript.Error(AdvisorText.NewUsageError(setup.Template));
            return;
        }

        if (setup.Kind == AdvisorSetupKind.Templates)
        {
            AdvisorTemplates.Report(scan);
            DrainDiagnostics();
            foreach (string line in AdvisorText.TemplateListLines(scan))
            {
                _transcript.Notice(line);
            }

            return;
        }

        // The scan the line was read by (2026-11-23, review #18: a second scan could miss the template, and the ! threw).
        if (scan.Find(setup.Template) is not { } template)
        {
            _transcript.Error(AdvisorText.TemplateGoneError(setup.Template));
            return;
        }

        var made = AdvisorFromTemplate.Create(_settings, template, setup.Name, advisorsOn: effective.Advisors);
        if (made.Error is { } error)
        {
            _transcript.Error(error);
        }

        if (made.Notice is { } notice)
        {
            _transcript.Notice(notice);
        }
    }

    /// <summary><c>/advisor</c>'s names (2026-10-10): the advisor list as <c>/advisor</c> reads it, each profile with its role as the note.</summary>
    private IReadOnlyList<CompletionItem> AdvisorChoices() =>
        AdvisorRoster.Active(_effective().AdvisorList).Select(entry => new CompletionItem(entry.Profile, entry.Role)).ToList();

    /// <summary>
    /// <c>/advisor</c> (2026-10-10, the user's own hand on the profile advisors): bare, the advisors listed; <c>/advisor &lt;name&gt;
    /// &lt;question&gt;</c>, the question put to that one through <c>neon_advisor</c>'s own path — its thread, its link, this chat's
    /// read-only tools, the conversation's last messages always (<c>Advisors › Context</c> is the model's calls'; the user's call, later on 2026-10-10) — on or off whatever <c>Advisors enabled</c> says, never capped or confirmed (it is the
    /// user's own ask). ESC cancels. The pair joins the model's history tagged (<see cref="AdvisorText.HistoryUser"/>), as
    /// <c>/claude</c>'s does, and the store as a turn.
    /// </summary>
    private async Task HandleAdvisorAsync(string args, CancellationToken cancellationToken)
    {
        var effective = _effective();
        // Every advisor, the ones in service first and the off ones after them, marked (2026-11-27).
        var advisors = AdvisorRoster.Shown(effective.AdvisorList);
        if (args.Trim().Length == 0)
        {
            if (advisors.Count == 0)
            {
                _transcript.Notice(AdvisorText.NoAdvisorsNotice);
                return;
            }

            _transcript.Notice(AdvisorText.ListHeading);
            // In columns, with the model each answers on where the session knows it (2026-11-22, the user's asks from the screenshot).
            string home = _settings.StorageDirectory;
            var lines = advisors.Select(entry => (entry, AdvisorServer.Read(home, entry.Profile, _session.LinkedModelOf, s => _session.ReasoningChoicesFor(s, linked: true)), Profiles.Exists(home, entry.Profile))).ToList();
            foreach (string listed in AdvisorText.ListLines(lines, printed: true))
            {
                _transcript.Notice(listed);
            }

            return;
        }

        // templates and new <template> [<name>] (2026-11-22) ahead of the question's usage line and the no-advisors error: new is how the
        // first one is made.
        var scan = AdvisorTemplates.All(_settings.StorageDirectory);
        if (AdvisorText.ParseSetup(args, scan.Ids.ToHashSet(StringComparer.OrdinalIgnoreCase)) is { } setup)
        {
            if (setup.Kind == AdvisorSetupKind.List)
            {
                // /advisor list (2026-11-23, the user's ask): the Advisor list alone, one Esc closing the pane, its changes carried out as
                // after /settings. It opens with none listed too: its add rows are how the first one is made.
                await OpenSettingsAsync(cancellationToken, SettingsField.AdvisorList, only: true).ConfigureAwait(false);
                return;
            }

            RunAdvisorSetup(setup, effective, scan);
            return;
        }

        var (words, question) = AdvisorText.Split(args);
        if (question.Length == 0)
        {
            _transcript.Error(AdvisorText.UsageError);
            return;
        }

        if (advisors.Count == 0)
        {
            _transcript.Error(AdvisorText.ForUser(AdvisorText.NoAdvisorsError));
            return;
        }

        var pick = AdvisorRoster.Pick(advisors, words);
        if (pick.Found is not { } advisor)
        {
            _transcript.Error(pick.OffOne is { } off ? AdvisorText.OffRefusal(off.Profile)
                : AdvisorText.ForUser(pick.AllOff ? AdvisorText.AllOffError : AdvisorText.UnknownAdvisorError(words, pick.Candidates)));
            return;
        }

        // Always the recent messages (2026-10-10, the user's call): no model writes a brief for /advisor, so under Advisors › Context
        // brief the advisor knew nothing of the conversation; that setting is the model's calls' alone.
        var recent = AdvisorRecent.Lines(_session.History.Messages);
        using var askCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var stop = new CancellationTokenSource();
        using var killScope = BeginKillScope(askCts);
        // The reply's watch (2026-10-10, the user's report: the chords and the mouse were dead while an advisor answered; the /bench and
        // /cmd shape, as /comfy imagine's and the embedded load's fixes): a line typed, a chord or a glyph's word goes through the mid-turn
        // policy — a pane opens at once, a quick act runs while the advisor thinks, a message is queued — never pended for the idle line.
        var watcher = StartReplyWatch(askCts, stop.Token, cancellationToken);
        string? answer = null;
        try
        {
            using (_transcript.BeginBusy(AdvisorText.AskingLabel))
            {
                var asking = _neonAdvisor.AskAsync(advisor, question, "", recent, effective, askCts.Token);
                await RunActsUntilAsync(asking).ConfigureAwait(false);
                answer = await asking.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (askCts.IsCancellationRequested)
        {
            _transcript.Notice(CancelledNotice);
        }
        finally
        {
            stop.Cancel();
            await watcher.ConfigureAwait(false);
            await EndTurnAsync(closePane: askCts.IsCancellationRequested, cancellationToken, run: true).ConfigureAwait(false);
        }

        DrainDiagnostics();
        if (answer is null)
        {
            return;
        }

        if (AdvisorText.IsError(answer))
        {
            _transcript.Error(AdvisorText.ForUser(answer));
            return;
        }

        _session.History.AddUser(AdvisorText.HistoryUser(advisor.Profile, question));
        _session.History.AddAssistant(AdvisorText.HistoryReply(advisor.Profile, answer));
        string line = AdvisorText.Word + " " + args.Trim();
        _log.Add(line, answer);
        _lastReply = answer;
        LogSideTurn(line, answer, default, cancelled: false, effective, Sessions.SessionText.SideTurnModel(Sessions.SessionText.AdvisorSideTurn, advisor.Profile));
    }

    /// <summary>
    /// An advisor on the transcript as it answers (2026-10-10, the shape of the Claude Code advisor tool's view, retired later that day): the question as a tool note, each tool
    /// it calls as a dim line, then its answer in <see cref="AdvisorColor"/> and the footer naming its model and tokens. The result's own
    /// line is left to <see cref="Render"/>, which prints only a refusal or a failure. The question and the footer wear the advisor's avatar
    /// (later on 2026-10-10, the user's ask; <see cref="TranscriptRenderer.AdvisorGlyph"/>, 🛠️ without one); its tool lines keep 🛠️.
    /// </summary>
    private sealed class NeonAdvisorView(ChatScreen screen) : IAdvisorView
    {
        public void Began(AdvisorEntry advisor, string question, string avatar) => screen._transcript.AdvisorNote(AdvisorText.QuestionNote(advisor, question), avatar);

        public void Tool(AdvisorEntry advisor, string name, string detail) => screen._transcript.ToolNote(AdvisorText.ToolNote(advisor.Profile, name, detail));

        public void Answered(AdvisorEntry advisor, string answer, string model, TokenUsage usage, string? warning, string avatar)
        {
            screen._transcript.ToolAnswer(answer, AdvisorColor);
            screen._transcript.AdvisorNote(AdvisorText.Footer(advisor.Profile, model, usage, warning), avatar);
        }
    }
}
