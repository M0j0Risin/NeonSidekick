using System.Globalization;
using NeonSidekick.Files;

namespace NeonSidekick.Plans;

/// <summary>
/// Plan mode's words (2026-09-26, the user's ask: <c>/plan &lt;requirement&gt;</c>, a plan agreed
/// before anything is changed): the notices and errors of <c>/plan</c>, the directive the system
/// prompt carries while planning, what <c>present_plan</c> answers for each verdict, the approval
/// pane's rows and the message that starts the approved plan. Pinned by tests where they are a
/// contract (the directive, the tool results, the execute message).
/// </summary>
public static class PlanText
{
    /// <summary>The <c>/plan</c> word, what a double-click on the strip's glyph sends.</summary>
    public const string Word = "/plan";

    /// <summary>The log category of a plan's file work (2026-12-25).</summary>
    public const string LogCategory = "Plan";

    /// <summary>The log line for a <c>/tangent</c>'s plan copy whose picture paths couldn't be rewritten (2026-12-25).</summary>
    public static string TangentPathsKeptLogLine(string path) => $"{path} still names the original plan's pictures: its text couldn't be rewritten.";

    /// <summary>The status strip's glyph while planning.</summary>
    public const string Glyph = "📝";

    /// <summary>The subcommands, recognised only while planning and only as the whole argument (<c>approve</c> may take <see cref="FreshSwitch"/>).</summary>
    public const string ShowWord = "show";
    public const string ApproveWord = "approve";
    public const string CancelWord = "cancel";

    /// <summary><c>/plan open [name]</c> and <c>/plan save [name]</c> (2026-09-26, round two): a word and what follows it.</summary>
    public const string OpenWord = "open";
    public const string SaveWord = "save";

    /// <summary>
    /// <c>/plan edit [name]</c> and <c>/plan template</c> (2026-10-20, the user's ask): a plan file opened in its default app with plan mode
    /// untouched (alone, the plans picker whose pick is opened so), and the example plan written to <see cref="PlanFiles.TemplatePath"/>
    /// (alone only; with words after it, a requirement or detail as before). Both in or out of plan mode.
    /// </summary>
    public const string EditWord = "edit";
    public const string TemplateWord = "template";

    /// <summary><c>/plan template</c>'s notice (2026-10-20): where it went and the way on, since the template itself is never opened or run.</summary>
    public static string TemplateWrittenNotice(string path) =>
        $"{Glyph} Wrote {path}: copy it to a new name, fill it in, then /plan open or /plan ralph it; /plan edit {PlanFiles.TemplateName} opens it.";

    /// <summary><c>/plan edit</c> headless or from the Web UI's page (2026-10-20): an editor opens on the PC's screen only.</summary>
    public const string EditNeedsScreenError = "/plan edit opens the file in an editor on the PC's screen; it needs the screen";

    /// <summary><c>/plan approve --fresh</c>: the conversation cleared before the plan is carried out, the plan's text sent with the message.</summary>
    public const string FreshSwitch = "--fresh";

    /// <summary>
    /// <c>/plan chat</c> and <c>/plan ready</c> (2026-10-17, the user's ask): plan mode opened to talk a plan through before it is written,
    /// and the way to ask for it. Each only as the whole argument; with words after it, a requirement or detail as before.
    /// </summary>
    public const string ChatWord = "chat";
    public const string ReadyWord = "ready";

    /// <summary>
    /// <c>/plan open &lt;name&gt; --chat</c> (2026-10-18, the user's ask): the plan opened to talk it through, nothing sent; a whole word at
    /// either end of what follows <c>open</c>, case aside. <c>/plan open --chat</c> alone opens the picker to talk.
    /// </summary>
    public const string ChatSwitch = "--chat";

    /// <summary>
    /// <c>/plan open &lt;name&gt; --chat</c>'s line after <see cref="OpenedNotice"/> (2026-10-18): nothing was sent; the first message talks it
    /// through. Pinned.
    /// </summary>
    public const string OpenChatNotice = Glyph + " Talking it through: nothing was sent. Say what should change; /plan ready asks for the plan, /plan approve starts it as it stands.";

    /// <summary>The input row's placeholder while planning, less its commands: the Web UI's ghost fits those to its box (2026-12-26).</summary>
    public const string PlaceholderLead = "Planning — add detail";

    /// <summary>The input row's placeholder while planning.</summary>
    public const string Placeholder = PlaceholderLead + ", or /plan approve · /plan cancel";

    /// <summary><see cref="PlaceholderLead"/> while talking a plan through.</summary>
    public const string TalkingPlaceholderLead = "Planning — talk it through";

    /// <summary>The placeholder while talking a plan through (2026-10-17, <c>/plan chat</c>).</summary>
    public const string TalkingPlaceholder = TalkingPlaceholderLead + "; /plan ready for the plan · /plan cancel";

    public const string UsageError = "Usage: /plan <what you want done>, or /plan chat to talk it through first — the model plans it with you and nothing is changed until you approve";

    /// <summary><c>/plan chat</c> outside plan mode (2026-10-17): nothing sent, the first message opens it.</summary>
    public const string ChatEnteredNotice = Glyph + " Plan mode, talking it through: the model reads and researches but changes nothing, and writes the plan when you ask for it (or /plan ready). /plan cancel leaves.";

    /// <summary><c>/plan chat</c> while planning (2026-10-17): talking again.</summary>
    public const string ChatResumedNotice = Glyph + " Talking it through again: the model won't present until you ask.";

    /// <summary>The turn <c>/plan ready</c> sends (2026-10-17). Pinned.</summary>
    public const string ReadyMessage = "I'm ready: present the plan now with present_plan.";

    /// <summary><c>/plan ready</c> before the first message of a <c>/plan chat</c> (2026-10-17): nothing sent. Pinned.</summary>
    public const string ReadyTooSoonError = "Say what the plan is for first: your first message becomes its requirement";

    /// <summary>The line after <see cref="DoneNotice"/> when a plan is complete (2026-10-17, the user's ask and words). Pinned.</summary>
    public const string ComesTogetherNotice = Glyph + " I ❤️ it when a plan comes together.";
    public const string NeedsToolsError = "Plan mode needs the model's tools: switch Model › Offer tools on (/settings) and try again";
    public const string NothingPresentedError = "No plan has been presented yet: ask for it (\"present the plan\") and approve it on the pane, or /plan cancel";
    public static string PlanUnreadableError(string path) => $"The plan file {path} could not be read; plan mode stays on — present it again, or /plan cancel";
    public static string NoSuchPlanError(string name, string verb = OpenWord) => $"No plan named '{name}' under {PlanSlug.Folder}/ — /plan {verb} lists them";
    public const string NoPlansNotice = Glyph + " No plans yet under " + PlanSlug.Folder + "/.";
    public const string NothingToSaveError = "No reply to save as the plan: ask the model for the plan first";
    public const string NotPlanningError ="Plan mode is not on: /plan <what you want done> starts it";

    /// <summary>
    /// A list-only twin's refusal (2026-11-15, the tool-arguments review's #7, #106): plan mode offers <c>gitlib_tag</c>, <c>gitlib_branch</c> and
    /// <c>gitlib_stash</c> for their list form alone. <paramref name="listForm"/> is <see cref="TagListForm"/> or <see cref="ActionListForm"/>.
    /// </summary>
    public static string ListOnlyRefusal(string tool, string listForm) =>
        $"Error: plan mode offers {tool} for listing only ({listForm}); nothing was changed, and the rest waits until the plan is approved";

    /// <summary>How <c>gitlib_tag</c> lists.</summary>
    public const string TagListForm = "leave name out";

    /// <summary>How <c>gitlib_branch</c> and <c>gitlib_stash</c> list.</summary>
    public const string ActionListForm = "action list";

    /// <summary>The twin's description's last sentence.</summary>
    public const string ListOnlyNote = "While planning it only lists; anything else waits until the plan is approved.";

    /// <summary>
    /// <c>/plan gaps [model|advisor|any] [passes]</c> (2026-10-13): the gap-closing loop started by typing, the reviewer its one word; a pass
    /// count (2026-10-17, the user's ask) caps this run instead of <see cref="Settings.AppSettingsData.PlanGapPasses"/>.
    /// </summary>
    public const string GapsWord = "gaps";

    /// <summary>
    /// <c>/plan gaps resume</c> (2026-11-17, the gap-audit-reliability plan): a review paused for the user's message goes on at its next
    /// pass, its streak kept. Only as the one word after <c>gaps</c>.
    /// </summary>
    public const string ResumeWord = "resume";

    /// <summary>The reviewer words <c>/plan gaps</c> takes, in <see cref="PlanReviewer"/>'s order.</summary>
    public static readonly IReadOnlyList<string> ReviewerWords = ["model", "advisor", "any", "confirm"];

    /// <summary>The word for <paramref name="reviewer"/>, as <c>/plan gaps</c> takes it.</summary>
    public static string ReviewerWord(PlanReviewer reviewer) => ReviewerWords[(int)reviewer];

    /// <summary>The reviewer <paramref name="word"/> names, case aside; null for any other word.</summary>
    public static PlanReviewer? ParseReviewer(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        for (int i = 0; i < ReviewerWords.Count; i++)
        {
            if (string.Equals(ReviewerWords[i], word.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return (PlanReviewer)i;
            }
        }

        return null;
    }

    /// <summary>
    /// The words after <c>/plan gaps</c> (2026-10-17): none, a reviewer, a pass count, or one of each in either order is
    /// <see cref="GapsArgs.Ok"/>; <see cref="ResumeWord"/> alone <see cref="GapsArgs.Resume"/> (2026-11-17); one other word <see cref="GapsArgs.Unknown"/>; a count outside 0–100 (a sign, an overflow)
    /// <see cref="GapsArgs.OutOfRange"/>; anything else <see cref="GapsArgs.NotGaps"/>, plan detail. <paramref name="word"/> is the
    /// word at fault, else empty. Pure.
    /// </summary>
    public static GapsArgs ParseGapsArgs(string after, out PlanReviewer? reviewer, out int? passes, out string word)
    {
        ArgumentNullException.ThrowIfNull(after);
        reviewer = null;
        passes = null;
        word = "";
        string[] words = after.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 2)
        {
            return GapsArgs.NotGaps;
        }

        if (words.Length == 1 && string.Equals(words[0], ResumeWord, StringComparison.OrdinalIgnoreCase))
        {
            return GapsArgs.Resume;
        }

        string? numberWord = null;
        foreach (string w in words)
        {
            if (ParseReviewer(w) is { } named && reviewer is null)
            {
                reviewer = named;
            }
            else if (IsNumber(w) && numberWord is null)
            {
                numberWord = w;
            }
            else
            {
                reviewer = null;
                word = words.Length == 1 ? w : "";
                return words.Length == 1 ? GapsArgs.Unknown : GapsArgs.NotGaps;
            }
        }

        if (numberWord is not null)
        {
            if (!int.TryParse(numberWord, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)
                || count < Settings.AppSettingsData.MinPlanGapPasses || count > Settings.AppSettingsData.MaxPlanGapPasses)
            {
                reviewer = null;
                word = numberWord;
                return GapsArgs.OutOfRange;
            }

            passes = count;
        }

        return GapsArgs.Ok;
    }

    /// <summary>A whole number as typed, a sign allowed, so <c>-1</c> and an overflow read as a count out of range rather than a reviewer.</summary>
    private static bool IsNumber(string word)
    {
        string digits = word.Length > 1 && word[0] is '-' or '+' ? word[1..] : word;
        return digits.Length > 0 && digits.All(char.IsAsciiDigit);
    }

    public static string UnknownReviewerError(string word) =>
        $"No reviewer named '{word}': /plan gaps takes model, advisor, any or confirm, and a pass count ({N(Settings.AppSettingsData.MinPlanGapPasses)}–{N(Settings.AppSettingsData.MaxPlanGapPasses)}), or resume";

    /// <summary><c>/plan gaps 25</c> (2026-10-17): a pass count out of range, nothing started. Pinned.</summary>
    public static string GapPassesRangeError(string word) =>
        $"'{word}' passes: /plan gaps takes {N(Settings.AppSettingsData.MinPlanGapPasses)} to {N(Settings.AppSettingsData.MaxPlanGapPasses)}, 0 for no cap";

    public static string EnteredNotice => $"{Glyph} Plan mode: the model can read and research but not change anything until you approve the plan. Add details as messages; /plan cancel leaves.";

    public static string CancelledNotice(string? path) => path is null
        ? $"{Glyph} Plan mode off; nothing was saved."
        : $"{Glyph} Plan mode off; {path} is kept, marked canceled.";

    public static string LeftOnResetNotice(string? path) => path is null
        ? $"{Glyph} Plan mode off with the conversation."
        : $"{Glyph} Plan mode off with the conversation; {path} is kept as a draft.";

    public static string SavedNotice(string path, int revision) =>
        revision <= 1 ? $"{Glyph} Plan saved to {path}" : $"{Glyph} Plan revision {N(revision)} saved to {path}";

    public static string ApprovedNotice(string path, bool fresh) =>
        fresh ? $"{Glyph} Plan approved: {path}. Starting it in a new conversation." : $"{Glyph} Plan approved: {path}. Starting it.";

    /// <summary>The plan in progress left as it stands when <c>/plan open</c> picks up another.</summary>
    public static string SwitchedNotice(string? path) => path is null
        ? $"{Glyph} The plan in progress was never presented, so there is no draft to keep."
        : $"{Glyph} {path} is left as a draft.";

    /// <summary>What <c>/plan open</c> says before its turn (2026-09-26): the file, what it was, and how far it got.</summary>
    public static string OpenedNotice(string path, PlanStatus? was, int done, int total) =>
        $"{Glyph} Plan mode on {path}" + (was is { } status ? $" (was {PlanDocument.Word(status)}" + (total > 0 ? $", {N(done)} of {N(total)} steps done)" : ")") : total > 0 ? $" ({N(done)} of {N(total)} steps done)" : "") + ".";

    /// <summary>One row of the <c>/plan open</c> list: the name, the status, the steps ticked and the last update.</summary>
    public static string ListLine(PlanListing plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string status = StatusWord(plan) + ReviewMarkPart(plan.Review);
        string steps = plan.Total > 0 ? $" · {N(plan.Done)}/{N(plan.Total)}" : "";
        string when = plan.Updated is { } u && u != DateTimeOffset.MinValue ? " · " + u.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";
        return $"  {plan.Name} — {plan.Title} ({status}{steps}{when})";
    }

    // ── The plans picker (2026-10-18, bare /plan open, /plan open --chat, bare /plan ralph) ──

    /// <summary>The picker's title.</summary>
    public const string PickerTitle = Glyph + " Plans";

    /// <summary>The picker's buttons and their keys: open, talk it through, and outside plan mode run it as a Ralph loop.</summary>
    public const string OpenButton = "↗ open";
    public const char OpenKey = 'o';
    public const string TalkButton = "💬 talk";
    public const char TalkKey = 'c';
    public const string RalphButton = "🔁 Ralph loop";
    public const char RalphKey = 'l';

    /// <summary>
    /// The picker's hint row (2026-10-18): what Enter does in <paramref name="mode"/>, then the buttons that do something else, <c>l</c> only with
    /// <paramref name="ralphButton"/>. Each within 119 cells (<c>ConsistencyPassTests</c>). Pinned.
    /// </summary>
    public static string PickerKeys(PlanPickMode mode, bool ralphButton)
    {
        string ralph = ralphButton ? " · l Ralph loop" : "";
        return mode switch
        {
            PlanPickMode.Talk => "Enter = talk · Alt + o open" + ralph + " · " + UI.MenuFilter.TypeAndCloseKeys,
            PlanPickMode.Ralph => "Enter = Ralph loop · Alt + o open · c talk · " + UI.MenuFilter.TypeAndCloseKeys,
            // Bare /plan edit (2026-10-20): Enter alone, no buttons, so the template it lists is never opened or run as a plan.
            PlanPickMode.Edit => "Enter = edit in its app · " + UI.MenuFilter.TypeAndCloseKeys,
            _ => "Enter = open · Alt + c talk" + ralph + " · " + UI.MenuFilter.TypeAndCloseKeys,
        };
    }

    /// <summary>
    /// The picker's footer for <paramref name="plan"/>: its requirement (else its title), the line <paramref name="ralph"/> when it has run as a
    /// Ralph loop, and its path last.
    /// </summary>
    public static UI.MenuFooter PickerFooter(PlanListing plan, string? ralph = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string requirement = plan.Requirement.Length > 0 ? "Requirement: " + Flatten(plan.Requirement) : plan.Title;
        return ralph is { Length: > 0 }
            ? new UI.MenuFooter(requirement + "\n" + ralph, plan.Path) { KeepLines = true }
            : new UI.MenuFooter(requirement, plan.Path);
    }

    /// <summary>A plan picked that cannot be read whole (2026-10-18): said on the picker's status line, which stays open. Pinned.</summary>
    public static string PickerUnreadableError(string path) => $"{path} could not be read whole: open it in an editor to see why";

    /// <summary>The note beside a plan on the <c>/plan open</c> completion list.</summary>
    public static string CompletionNote(PlanListing plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string status = StatusWord(plan) + ReviewMarkPart(plan.Review);
        return plan.Total > 0 ? $"{status} · {N(plan.Done)}/{N(plan.Total)} · {plan.Title}" : $"{status} · {plan.Title}";
    }

    /// <summary>The words <c>/plan open</c> puts after the status for a plan's last review (2026-10-17): <c>confirmed</c>, <c>reviewed</c>, <c>edited since review</c>. Pinned.</summary>
    public static string ReviewMarkWord(PlanReviewMark mark) => mark switch
    {
        PlanReviewMark.Confirmed => "confirmed",
        PlanReviewMark.Reviewed => "reviewed",
        PlanReviewMark.EditedSince => "edited since review",
        _ => "",
    };

    private static string ReviewMarkPart(PlanReviewMark mark) => mark == PlanReviewMark.None ? "" : " · " + ReviewMarkWord(mark);

    /// <summary>A listed plan's status word: its header's, <see cref="UnreadableWord"/> for a file not read whole (2026-10-17), else <c>no header</c>.</summary>
    private static string StatusWord(PlanListing plan) =>
        plan.Unreadable ? UnreadableWord : plan.Status is { } s ? PlanDocument.Word(s) : "no header";

    /// <summary>The status word of a plan file that cannot be read whole (2026-10-17).</summary>
    public const string UnreadableWord = "unreadable";

    /// <summary><c>MarkFile</c> on a plan file that is there but cannot be read whole (2026-10-17): the status was left as it was. Pinned.</summary>
    public static string StatusUnwrittenWarning(string path) => $"The plan file {path} could not be read whole; its status was not updated";

    /// <summary>A plan complete; <see cref="ComesTogetherNotice"/> follows it on the next line (2026-10-17).</summary>
    public static string DoneNotice(string path) => $"{Glyph} Every step of {path} is ticked: marked done.";

    public static string IncompleteNotice(string path, int done, int total) =>
        $"{Glyph} {path}: {N(done)} of {N(total)} steps done, marked incomplete — /plan open {System.IO.Path.GetFileNameWithoutExtension(path)} picks it up.";

    /// <summary>The hint after a planning reply that reads as a plan the model never presented (2026-09-26).</summary>
    public const string UnpresentedHint = Glyph + " That reply looks like a plan but was not presented: /plan save [name] keeps it as the plan, or ask for it to be presented.";

    public const string ApprovalInterruptedNotice = Glyph + " The plan was approved but the reply was stopped: /plan approve starts it.";

    // ── The gap-closing loop (2026-10-13) ───────────────────────────────────

    /// <summary>
    /// The message each pass sends: one line, since the rules ride in the directive (<see cref="GapReviewLines"/>). Pinned. A pass after a clean
    /// one (2026-10-17, <paramref name="cleanSoFar"/> above 0) asks for another look, not a "confirm", so the model isn't steered toward agreeing.
    /// Since 2026-11-18 (phase 3 item 2, known problems up front) the structural problems of the plan on disk follow (<paramref name="measured"/>,
    /// <see cref="PlanFit.Structural"/>; null or empty: as before), so a pass closes them in its one revision instead of hearing of them after it.
    /// Since 2026-11-24 (the session log review) a plan on disk over <see cref="PlanSizeLimit"/> adds <see cref="OverCapOnDiskSentence"/> (<paramref name="overCapChars"/>,
    /// its <see cref="PlanDocument.CapChars"/>; null: under), a sentence of its own since <see cref="MeasuredOnDiskSentence"/> calls each a gap.
    /// <paramref name="sizeLimit"/> (2026-12-08, the user's ask: <c>Plan size limit</c>) is the setting's, <see cref="SizeLimitOf"/>.
    /// </summary>
    public static string GapPassMessage(string path, int pass, int limit, PlanReviewer reviewer, int cleanSoFar = 0, IReadOnlyList<string>? measured = null, int? overCapChars = null, int sizeLimit = PlanSizeLimit) => (cleanSoFar > 0
        ? $"Gap review pass {PassOf(pass, limit)} for the plan in {path} (reviewer: {ReviewerWord(reviewer)}): the last pass found no gaps; review it again, close any you find, then call present_plan."
        : $"Gap review pass {PassOf(pass, limit)} for the plan in {path} (reviewer: {ReviewerWord(reviewer)}): find and close its gaps, then call present_plan.")
        + (measured is { Count: > 0 } m ? " " + MeasuredOnDiskSentence(m) : "")
        + (overCapChars is { } over && over > sizeLimit ? " " + OverCapOnDiskSentence(over, sizeLimit) : "");

    /// <summary>
    /// What a pass's message says of a plan on disk over <see cref="PlanSizeLimit"/> (2026-11-24, the session log review: a third of a 21-pass review
    /// was spent trimming, each trim counted a gap): trimmed in this pass, a minor fix. Pinned.
    /// </summary>
    public static string OverCapOnDiskSentence(int chars, int limit = PlanSizeLimit) =>
        $"The app counted the plan on disk at {RalphText.Count(chars)} characters, over the {RalphText.Count(limit)} limit: trim it to fit in this pass, as a minor fix.";

    /// <summary>
    /// A pass's revision over <see cref="PlanSizeLimit"/>, sent back before it is saved (2026-11-24, the session log review), once a pass
    /// (<see cref="PlanGapLoop.TakeCapRefusal"/>), gap and clean reports alike; the pass's next call is saved as it is. Pinned.
    /// </summary>
    public static string OverCapResult(int chars, int limit = PlanSizeLimit) =>
        $"Error: nothing was saved: the body is {RalphText.Count(chars)} characters, over the {RalphText.Count(limit)} limit; cut restatement and send the whole plan again in this pass.";

    /// <summary>
    /// What a pass's message says of the plan on disk when the app measured a structural problem in it (2026-11-18, known problems up front): each is a
    /// gap for this pass, since no pass is clean while one stands (<see cref="ShapeCleanResult"/>). Pinned.
    /// </summary>
    public static string MeasuredOnDiskSentence(IReadOnlyList<string> measured)
    {
        ArgumentNullException.ThrowIfNull(measured);
        return "The app measured the plan on disk: " + string.Join("; ", measured) + ". Each is a gap to close in this pass.";
    }

    /// <summary>
    /// A pass that saved a revision with gaps closed: the count (and since 2026-10-17 its minor fixes), then each gap and each minor fix
    /// (at most <see cref="PassNoticeGaps"/> lines, then how many more).
    /// </summary>
    public static IReadOnlyList<string> PassNoticeLines(int pass, int limit, int revision, IReadOnlyList<string> gaps, IReadOnlyList<string>? minor = null)
    {
        ArgumentNullException.ThrowIfNull(gaps);
        minor ??= [];
        var lines = new List<string>(PassNoticeGaps + 2)
        {
            $"{Glyph} Gap review pass {PassOf(pass, limit)}: revision {N(revision)} saved, {Gaps(gaps.Count)} closed{MinorPart(minor.Count)}.",
        };
        lines.AddRange(ItemLines(gaps.Select(Flatten).Concat(minor.Select(m => MinorLabel + Flatten(m))).ToList()));
        return lines;
    }

    /// <summary>The most gaps a pass's notice lists; the --log line has them all.</summary>
    public const int PassNoticeGaps = 10;

    /// <summary>
    /// A clean pass that did not end the review (2026-10-17): the streak, its minor fixes, then what it checked and each minor fix (at most
    /// <see cref="PassNoticeGaps"/> lines). Said only when another pass follows. Pinned.
    /// </summary>
    public static IReadOnlyList<string> CleanPassNoticeLines(int pass, int limit, int clean, int needed, IReadOnlyList<string> @checked, IReadOnlyList<string>? minor = null, bool held = false)
    {
        ArgumentNullException.ThrowIfNull(@checked);
        minor ??= [];
        var lines = new List<string>(PassNoticeGaps + 2) { held ? CleanHeldNotice(pass, limit) : CleanPassNotice(pass, limit, clean, needed, minor.Count) };
        lines.AddRange(ReportLines(@checked, minor));
        return lines;
    }

    /// <summary>The head of <see cref="CleanPassNoticeLines"/>: <c>📝 Gap review pass 2 of 5: no gaps found (1 of 2 clean passes); checking again.</c> Pinned.</summary>
    public static string CleanPassNotice(int pass, int limit, int clean, int needed, int minor = 0) =>
        $"{Glyph} Gap review pass {PassOf(pass, limit)}: no gaps found ({N(Capped(clean, needed))} of {CleanPassesWord(needed)}){MinorPart(minor)}; checking again.";

    /// <summary>
    /// The head of a held clean pass's notice (2026-11-24, the session log review, <see cref="PlanGapLoop.PassHeld"/>): in place of
    /// <see cref="CleanPassNoticeLines"/>' head, whose "(2 of 2 clean passes); checking again" reads as done. Pinned.
    /// </summary>
    public static string CleanHeldNotice(int pass, int limit) =>
        $"{Glyph} Gap review pass {PassOf(pass, limit)}: no gaps found, but the steps changed; one more pass checks the change.";

    /// <summary>The --log line after a held clean pass's <see cref="CleanPassLogLine"/> (2026-11-24), a line of its own so GapBench's clean count still finds the pass.</summary>
    public static string CleanHeldLogLine(int pass) => $"plan gaps: pass {N(pass)} held: no gaps, but it changed the steps; one more pass checks the change";

    /// <summary>
    /// A streak shown against its target (2026-11-24): held passes (<see cref="PlanGapLoop.PassHeld"/>) take the count past the target, and
    /// "3 of 2" reads wrong, so every place that shows one shows at most the target.
    /// </summary>
    internal static int Capped(int count, int needed) => Math.Min(count, needed);

    /// <summary>A pass limit below the clean count (2026-10-17, the user's call): said once as pass 1 begins. Pinned.</summary>
    public static string CleanLoweredNotice(int limit, int asked) =>
        $"{Glyph} The pass limit ({N(limit)}) is below Plans › Gap review › Clean streak ({N(asked)}): this review finishes on {CleanRun(limit)}.";

    /// <summary>The approval pane's note once enough passes found no gaps; with <paramref name="clean"/> above 1 (2026-10-17), the confirmation said.</summary>
    public static string ConvergedNote(int passes, int closed, int clean = 1) =>
        $"no gaps left after {Passes(passes)}, {Gaps(closed)} closed" + Confirmed(clean);

    public static string ConvergedNotice(string path, int passes, int closed, int clean = 1) =>
        $"{Glyph} Gap review done: no gaps left in {path} after {Passes(passes)}, {Gaps(closed)} closed" + Confirmed(clean) + ".";

    /// <summary>The lines under a convergence's notice (2026-10-17): what its last pass checked, and its minor fixes.</summary>
    public static IReadOnlyList<string> ReportLines(IReadOnlyList<string> @checked, IReadOnlyList<string>? minor = null)
    {
        ArgumentNullException.ThrowIfNull(@checked);
        return ItemLines(@checked.Select(c => CheckedLabel + Flatten(c)).Concat((minor ?? []).Select(m => MinorLabel + Flatten(m))).ToList());
    }

    private const string CheckedLabel = "checked: ";
    private const string MinorLabel = "minor: ";

    /// <summary><c>  · item</c> lines, at most <see cref="PassNoticeGaps"/>, then <c>  … and N more</c>.</summary>
    private static List<string> ItemLines(IReadOnlyList<string> items)
    {
        var lines = items.Take(PassNoticeGaps).Select(item => "  · " + item).ToList();
        if (items.Count > PassNoticeGaps)
        {
            lines.Add($"  … and {N(items.Count - PassNoticeGaps)} more");
        }

        return lines;
    }

    /// <summary>
    /// The approval pane's note when the loop stopped short at its limit or on a stall, the last pass's gaps counted; at the limit with the
    /// last pass clean (2026-10-17, <see cref="PlanGapStop.Unconfirmed"/>) the streak it got to.
    /// </summary>
    public static string StoppedNote(PlanGapStop reason, int passes, int left, int clean = 0, int needed = 1) => reason switch
    {
        PlanGapStop.Limit => $"gap review stopped at its limit after {Passes(passes)}; the last pass still closed {Gaps(left)}",
        PlanGapStop.Unconfirmed => $"no gaps in the last pass, but the limit came after {N(Capped(clean, needed))} of {CleanPassesWord(needed)}",
        _ => $"gap review stalled after {Passes(passes)}: the plan stopped changing or the same gaps came back",
    };

    /// <summary>Why the loop stopped, said once it has (a convergence has <see cref="ConvergedNotice"/>).</summary>
    public static string GapStopNotice(PlanGapStop reason, int passes, int closed) => reason switch
    {
        PlanGapStop.Limit => $"{Glyph} Gap review stopped at its limit after {Passes(passes)}, {Gaps(closed)} closed; the last pass still found some.",
        PlanGapStop.Unconfirmed => $"{Glyph} Gap review stopped at its limit after {Passes(passes)}, {Gaps(closed)} closed: the last pass found no gaps, but there was no pass left to check it again.",
        PlanGapStop.Stalled => $"{Glyph} Gap review stopped after {Passes(passes)}, {Gaps(closed)} closed: the plan stopped changing, went back to an earlier pass's version, or the same gaps came back.",
        PlanGapStop.NoRevision => $"{Glyph} Gap review stopped: pass {N(passes)} saved no revision. /plan gaps starts a new review; /plan approve [--ralph] starts the plan.",
        _ => $"{Glyph} Gap review stopped at pass {N(passes)}, {Gaps(closed)} closed. /plan gaps starts a new review; /plan approve [--ralph] starts the plan.",
    };

    public const string GapsDroppedNotice = Glyph + " The gap review was chosen but the reply was stopped: /plan gaps starts it.";

    /// <summary>
    /// A gap review paused for the user's message (2026-11-17, the gap-audit-reliability plan: it stopped, and a new review started over):
    /// the passes so far and the way on. Pinned.
    /// </summary>
    public static string GapsPausedNotice(int passes) =>
        $"{Glyph} Gap review paused after {Passes(passes)} for your message. /plan gaps resume goes on.";

    /// <summary><c>/plan</c>'s line for a paused review (2026-11-17, as the Ralph loop's show lines carry its pause). Pinned.</summary>
    public static string PausedShowLine(int passes) =>
        $"  Gap review paused after {Passes(passes)}: /plan gaps resume goes on";

    /// <summary>
    /// A pass that failed on the server's side, sent once more after <paramref name="wait"/> (2026-11-17, the gap-audit-reliability plan:
    /// a server blip ended the review). Pinned.
    /// </summary>
    public static string GapRetryNotice(int pass, TimeSpan wait) =>
        $"{Glyph} Gap review pass {N(pass)} failed (the server); trying it once more in {Seconds(wait)}.";

    /// <summary>
    /// What a pass that ended without <c>present_plan</c> is sent once (2026-11-17, the gap-audit-reliability plan: it ended the review
    /// at once, NoRevision). Pinned.
    /// </summary>
    public static string GapFollowUpMessage(string path, int pass) =>
        $"Gap review pass {N(pass)} ended without present_plan: call it now for {path} with the plan revised and gaps, or as it stands with gaps empty and checked.";

    /// <summary>The <c>--log</c> line of a pass sent once more (2026-11-17), for phase 2's bench to count.</summary>
    public static string RetryLogLine(int pass, string? failure) =>
        $"plan gaps: pass {N(pass)} failed on the server's side; sent once more" + (string.IsNullOrEmpty(failure) ? "" : ": " + failure);

    /// <summary>The <c>--log</c> line of a pass asked once for its report (2026-11-17).</summary>
    public static string FollowUpLogLine(int pass, bool toolCap) =>
        $"plan gaps: pass {N(pass)} ended without present_plan" + (toolCap ? " (the tool cap)" : "") + "; asked once";

    /// <summary><c>/plan gaps resume</c> with no review paused (2026-11-17). Pinned.</summary>
    public const string NothingPausedError = "No gap review is paused: /plan gaps starts one.";

    /// <summary><c>/plan gaps resume</c> after the plan changed since the pause (2026-11-17): its passes judged another plan. Pinned.</summary>
    public const string PausedPlanChangedError = "The plan changed since the gap review paused: /plan gaps starts a new review.";

    /// <summary>A wait in whole seconds, invariant: <c>15 s</c>.</summary>
    private static string Seconds(TimeSpan wait) => N((int)Math.Round(wait.TotalSeconds)) + " s";

    /// <summary>
    /// A gap pass's message that never reached a turn (2026-10-22, a review: no assistant, or a picture the model cannot see, and the review stayed
    /// mid-pass): the review stops. Pinned.
    /// </summary>
    public const string GapPassNotSentNotice = Glyph + " The gap review's pass could not be sent, so the review stops; /plan gaps starts a new one.";

    /// <summary>Close gaps… chosen inside a reply while a message of the user's was queued (2026-10-14): the message goes first.</summary>
    public const string GapsYieldedNotice = Glyph + " The gap review was chosen but your message goes first: /plan gaps starts it.";

    /// <summary>Headless (2026-10-13) without <c>--allow advisor</c> (2026-11-20, the mcp-ask review's #12): every advisor call would be refused.</summary>
    public const string GapsConfirmFallbackNotice = Glyph + " Advisors › Confirm is on and headless cannot ask, so the model reviews the plan alone; --allow advisor lets the advisors review.";

    /// <summary>Headless (2026-10-13): no Esc to stop a loop with no limit; <paramref name="fromCommand"/> (2026-10-17) when the 0 was typed as <c>/plan gaps 0</c>.</summary>
    public static string GapsHeadlessCapNotice(int cap, bool fromCommand = false) => fromCommand
        ? $"{Glyph} /plan gaps 0 means no limit, but headless has no Esc: at most {N(cap)} passes."
        : $"{Glyph} Plans › Gap review › Max passes is 0 (no limit), but headless has no Esc: at most {N(cap)} passes.";

    /// <summary>The --log line of a pass: its gaps whole, whether it asked an advisor, and since 2026-10-17 its minor fixes and its cost.</summary>
    public static string PassLogLine(int pass, int revision, IReadOnlyList<string> gaps, bool advisorAsked, IReadOnlyList<string>? minor = null, PlanPassRecord? cost = null)
    {
        ArgumentNullException.ThrowIfNull(gaps);
        minor ??= [];
        return $"plan gaps: pass {N(pass)}, revision {N(revision)}, {Gaps(gaps.Count)} closed{MinorPart(minor.Count)}" + (advisorAsked ? ", an advisor asked" : "") + CostPart(cost)
            + (gaps.Count > 0 ? ": " + string.Join(" | ", gaps.Select(Flatten)) : "")
            + (minor.Count > 0 ? (gaps.Count > 0 ? "; " : ": ") + MinorLabel + string.Join(" | ", minor.Select(Flatten)) : "");
    }

    /// <summary>The --log line of a clean pass (2026-10-17): <c>plan gaps: pass N clean (k of n)</c>, its cost, what it checked and its minor fixes, every item.</summary>
    public static string CleanPassLogLine(int pass, int clean, int needed, IReadOnlyList<string> @checked, IReadOnlyList<string>? minor = null, bool advisorAsked = false, PlanPassRecord? cost = null)
    {
        ArgumentNullException.ThrowIfNull(@checked);
        minor ??= [];
        return $"plan gaps: pass {N(pass)} clean ({N(Capped(clean, needed))} of {N(needed)})" + (advisorAsked ? ", an advisor asked" : "") + CostPart(cost)
            + (@checked.Count > 0 ? ": " + CheckedLabel + string.Join(" | ", @checked.Select(Flatten)) : "")
            + (minor.Count > 0 ? (@checked.Count > 0 ? "; " : ": ") + MinorLabel + string.Join(" | ", minor.Select(Flatten)) : "");
    }

    /// <summary>
    /// The plan shadow's <c>--log</c> line, once a pass right after it is decided (2026-11-17, phase 3 of the gap and audit improvements, logged
    /// only), in the audit's shape (<see cref="Audits.AuditText.ShadowLogLine"/>): the gaps the pass closed by tag (<see cref="PlanGapSeverity"/>'s
    /// order), whether it was serious, the shadow streak against <paramref name="needed"/>, and the real verdict beside it.
    /// </summary>
    public static string ShadowLogLine(int pass, GapShadowPass shadow, int needed, PlanGapStop? stop, bool passClean, int cleanCount)
    {
        ArgumentNullException.ThrowIfNull(shadow);
        string[] names = ["high", "medium", "low", "untagged"];
        var counts = shadow.Severities.Select((n, i) => (n, i)).Where(c => c.n > 0).Select(c => $"{N(c.n)} {names[c.i]}").ToList();
        string did = !shadow.Called ? "no present_plan" : (counts.Count > 0 ? string.Join(", ", counts) : "no gaps") + (shadow.Serious ? " (serious)" : "");
        string real = stop is { } reason ? StopWord(reason) : passClean ? $"clean {N(Capped(cleanCount, needed))} of {N(needed)}" : "found something";
        // The shadow streak shown at most at its target (2026-11-24, the session log review: "3 of 2"); GapShadow keeps the raw count.
        return $"{ShadowLogPrefix} pass {N(pass)}: {did}; shadow streak {N(Capped(shadow.Streak, needed))} of {N(needed)}"
            + (shadow.Streak >= needed ? ", would converge" : "") + "; real: " + real;
    }

    /// <summary>The plan shadow line's prefix, for a log search.</summary>
    public const string ShadowLogPrefix = "plan gaps shadow:";

    /// <summary>
    /// The confirming focus's <c>--log</c> line, once a confirming pass begins (2026-11-18, Phase 3 item 3, focus selection): the pass, the focus's
    /// label (<see cref="ConfirmFocusLabels"/>) and how it was picked (<see cref="FocusHow"/>). GapBench reads which focuses ran from it.
    /// </summary>
    public static string FocusLogLine(int pass, string focus, string how) => $"{FocusLogPrefix} pass {N(pass)}: {focus}, {how}";

    /// <summary>The confirming focus line's prefix, for a log search.</summary>
    public const string FocusLogPrefix = "plan gaps focus:";

    /// <summary>
    /// How <paramref name="loop"/> picked this pass's focus, for the focus log lines (2026-11-18, the plan's and the audit's): <c>in turn</c> under the
    /// rotation; <c>by change (assumptions 12, order 3)</c>, the areas the last change touched heaviest first, named by <paramref name="labels"/>; or
    /// <c>least used</c> when it touched none a focus can name.
    /// </summary>
    public static string FocusHow(PlanGapLoop loop, IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentNullException.ThrowIfNull(labels);
        if (!loop.PicksByChange)
        {
            return "in turn";
        }

        var touched = loop.FocusWeights.Select((weight, i) => (weight, i)).Where(w => w.weight > 0 && w.i < labels.Count)
            .OrderByDescending(w => w.weight).ThenBy(w => w.i).Select(w => $"{labels[w.i]} {N(w.weight)}").ToList();
        return touched.Count > 0 ? $"by change ({string.Join(", ", touched)})" : "least used";
    }

    /// <summary>
    /// A stop's reason as a log or header word (2026-11-17, from <see cref="Audits.AuditText.StopWord"/>, which now reads it here): limit, stalled,
    /// unconfirmed, no report, interrupted (Esc, a failure), you spoke, converged. Not the summary's ending word.
    /// </summary>
    public static string StopWord(PlanGapStop reason) => reason switch
    {
        PlanGapStop.Limit => "limit",
        PlanGapStop.Stalled => "stalled",
        PlanGapStop.Unconfirmed => "unconfirmed",
        PlanGapStop.NoRevision => "no report",
        PlanGapStop.UserSpoke => "you spoke",
        PlanGapStop.Converged => "converged",
        _ => "interrupted (Esc, a failure)",
    };

    /// <summary>
    /// What each confirming pass looks hardest at (2026-10-17, the user's pick of idea #1), in turn: the loop's <see cref="PlanGapLoop.Confirmations"/>
    /// counts across streaks, the sixth wrapping to the first. Pinned. The fifth (later on 2026-10-18): each step's size and the plan's length,
    /// what a Ralph loop needs (<see cref="PlanFit"/>). Since 2026-11-18 (Phase 3 item 3, the user's call), with
    /// <see cref="Settings.AppSettingsData.ConfirmFocusByChange"/> on, the one the last change touched most and not yet looked at
    /// (<see cref="PlanFocusAreas"/>, <see cref="ConfirmFocusPick"/>): in turn, most reviews confirmed once and only ever got the first.
    /// </summary>
    public static readonly IReadOnlyList<string> ConfirmFocuses =
    [
        "the steps' order and dependencies: what each step needs done before it",
        "how each step is verified (a command where one can tell, By hand: leading a check only a person can make), and what proves the whole plan worked",
        "the risks: what could go wrong, how it would show, and how it is undone",
        "every file, API, specification, version or setting the plan assumes, and whether it was read or looked up",
        "each step's size: whether a fresh session reading only this plan could do it and check it in one sitting, and whether the plan reads short, with no history of its review",
    ];

    /// <summary><see cref="ConfirmFocuses"/>' short labels for the review summary (2026-10-17; <c>size</c> later on 2026-10-18). Pinned.</summary>
    public static readonly IReadOnlyList<string> ConfirmFocusLabels = ["order", "verification", "risks", "assumptions", "size"];

    /// <summary>
    /// The review summary said at every stop with a pass recorded (2026-10-17, the user's approval of later idea #2): a heading with the
    /// totals, one line per pass (its gaps or <c>clean</c>, its minor fixes, a confirming pass's focus, an advisor's under <c>confirm</c>, its
    /// time and tokens when metered), the last line ending with how it stopped. Pinned.
    /// </summary>
    public static IReadOnlyList<string> ReviewSummaryLines(IReadOnlyList<PlanPassRecord> history, PlanGapStop reason, int cleanPasses = 1)
    {
        ArgumentNullException.ThrowIfNull(history);
        return SummaryLines(history, $"{Glyph} Gap review", p =>
        {
            string outcome = p.Gaps > 0 ? Gaps(p.Gaps) : p.Clean ? "clean" : "nothing presented";
            string marks = string.Join(", ", new[] { p.Focus >= 0 ? ConfirmFocusLabels[p.Focus % ConfirmFocusLabels.Count] : null, p.Advisor ? "advisor" : null }.OfType<string>());
            return outcome + MinorPart(p.Minor) + (marks.Length > 0 ? $" ({marks})" : "");
        }, EndingWord(reason, cleanPasses));
    }

    /// <summary>
    /// A review's summary, the gap review's and the code audit's one shape (2026-10-20, a review: the audit's was a copy with the nouns changed):
    /// <paramref name="heading"/> with the passes and their totals (the advisors' tokens too, as each pass's line counts them), one line a pass
    /// (<paramref name="pass"/> says what it found), the last ending with <paramref name="ending"/>, how it stopped. Pure.
    /// </summary>
    internal static IReadOnlyList<string> SummaryLines(IReadOnlyList<PlanPassRecord> history, string heading, Func<PlanPassRecord, string> pass, string ending)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(pass);
        if (history.Count == 0)
        {
            return [];
        }

        var timed = history.Where(p => p.Elapsed is not null).ToList();
        string totals = timed.Count == 0 ? ""
            : ", " + NeonSidekick.UI.ThinkingFoldText.Duration(timed.Aggregate(TimeSpan.Zero, (sum, p) => sum + p.Elapsed!.Value))
              + TokensPart(timed.Sum(p => p.Tokens ?? 0), timed.Sum(p => p.AdvisorTokens ?? 0));
        var lines = new List<string>(history.Count + 1) { $"{heading}, {Passes(history.Count)}{totals}:" };
        for (int i = 0; i < history.Count; i++)
        {
            var p = history[i];
            string line = $"  pass {N(p.Pass)}: {pass(p)}" + (i == history.Count - 1 ? ", " + ending : "");
            if (p.Elapsed is { } elapsed)
            {
                line += " · " + NeonSidekick.UI.ThinkingFoldText.Duration(elapsed) + TokensPart(p.Tokens ?? 0, p.AdvisorTokens ?? 0, " · ");
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <summary>How a review ended, as the summary's last line says it (2026-10-17).</summary>
    private static string EndingWord(PlanGapStop reason, int cleanPasses) => reason switch
    {
        PlanGapStop.Converged => cleanPasses >= 2 ? "confirmed" : "no gaps left",
        PlanGapStop.Unconfirmed => "cut short",
        PlanGapStop.Stopped => "stopped",
        PlanGapStop.Limit => "limit",
        PlanGapStop.Stalled => "stalled",
        PlanGapStop.NoRevision => "no revision",
        _ => "your message",
    };

    /// <summary>
    /// The plan file's <c>review:</c> line (2026-10-17, the user's approval of later idea #3) for a review that ended on its own, with the body's
    /// fingerprint (<see cref="PlanDocument.Fingerprint"/>); read back by <see cref="PlanReview.TryParse"/>. Pinned.
    /// </summary>
    public static string ReviewLine(int passes, int closed, PlanGapStop outcome, int cleanPasses, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(fingerprint);
        string how = outcome switch
        {
            PlanGapStop.Converged => cleanPasses >= 2 ? $"confirmed by {N(cleanPasses)} clean passes" : ReviewOneCleanPass,
            PlanGapStop.Unconfirmed => "cut short at the limit",
            PlanGapStop.Limit => "stopped at the limit with gaps left",
            _ => "stalled",
        };
        return $"{Passes(passes)}, {Gaps(closed)} closed, {how} (body {fingerprint})";
    }

    /// <summary>A review that converged on one clean pass, as its <c>review:</c> line says it (2026-10-17): "reviewed", not "confirmed".</summary>
    public const string ReviewOneCleanPass = "no gaps left after 1 clean pass";

    /// <summary><c>2 of 5</c>, or <c>2</c> with no limit; shared with the code audit's words since 2026-10-18 (<see cref="Audits.AuditText"/>).</summary>
    internal static string PassOf(int pass, int limit) => limit > 0 ? $"{N(pass)} of {N(limit)}" : N(pass);

    private static string Passes(int passes) => passes == 1 ? "1 pass" : $"{N(passes)} passes";

    private static string Gaps(int gaps) => gaps == 1 ? "1 gap" : $"{N(gaps)} gaps";

    /// <summary><c>, 2 minor fixes</c> / <c>, 1 minor fix</c>, nothing at 0 (2026-10-17).</summary>
    private static string MinorPart(int minor) => minor <= 0 ? "" : minor == 1 ? ", 1 minor fix" : $", {N(minor)} minor fixes";

    /// <summary><c>2 clean passes</c> / <c>1 clean pass</c>.</summary>
    private static string CleanPassesWord(int count) => count == 1 ? "1 clean pass" : $"{N(count)} clean passes";

    /// <summary><c>1 clean pass</c> / <c>2 clean passes in a row</c>.</summary>
    private static string CleanRun(int count) => count == 1 ? "1 clean pass" : $"{N(count)} clean passes in a row";

    private static string Confirmed(int clean) => clean > 1 ? $", confirmed by {N(clean)} clean passes" : "";

    /// <summary><c>, 41.2k tokens (12.0k advisor)</c>; nothing when no tokens were reported (a server that sends no usage).</summary>
    private static string TokensPart(long tokens, long advisor, string lead = ", ") =>
        tokens <= 0 && advisor <= 0 ? "" : lead + NeonSidekick.App.UsageText.Compact(tokens) + (advisor > 0 ? " (" + NeonSidekick.App.UsageText.CompactNumber(advisor) + " advisor)" : "");

    /// <summary>A pass's time and tokens for its --log line, nothing when it was not metered.</summary>
    private static string CostPart(PlanPassRecord? cost) => cost is { Elapsed: { } elapsed }
        ? ", " + NeonSidekick.UI.ThinkingFoldText.Duration(elapsed) + TokensPart(cost.Tokens ?? 0, cost.AdvisorTokens ?? 0)
        : "";

    public static IReadOnlyList<string> ShowLines(PlanSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string requirement = session.RequirementIsOpening ? "(the conversation began with) " + session.Requirement : session.Requirement;
        var lines = new List<string>(4) { $"{Glyph} Planning: {requirement}" };
        if (session.Talking)
        {
            lines.Add("  Talking it through: the model writes the plan when you ask (or /plan ready)");
        }

        lines.Add(session.Path is { } path
            ? $"  Plan: {path} (revision {N(session.Revision)}) — /plan approve [--fresh | --ralph] starts it"
            : "  Plan: not presented yet");
        if (session.Closing is { Pending: false } loop)
        {
            lines.Add($"  Closing gaps: pass {PassOf(loop.Pass, loop.Limit)} ({ReviewerWord(loop.Reviewer)}), {Gaps(loop.Closed)} closed so far"
                + (loop.CleanStreak > 0 ? $", {N(Capped(loop.CleanStreak, loop.CleanPasses))} of {CleanPassesWord(loop.CleanPasses)}" : ""));
        }
        else if (session.Paused is { } paused)
        {
            lines.Add(PausedShowLine(paused.Pass));
        }

        return lines;
    }

    // ── The approval pane ───────────────────────────────────────────────────

    public const string ApprovalTitle = "Approve the plan?";
    public const string ApproveRow = "Approve & run";
    public const string ApproveFreshRow = "Approve, clear context & run";
    public const string RefineRow = "Keep refining…";
    public const string CancelRow = "Cancel plan";

    /// <summary>The gap-closing loop's row (2026-10-13), after Keep refining.</summary>
    public const string CloseGapsRow = "Close gaps…";
    public const string ApprovalKeys = "a / f / l / r / g / c = pick · Enter = choose · Esc = keep refining";

    /// <summary>The words ahead of the Ralph loop's check line on the approval pane's caption (2026-10-18).</summary>
    public const string RalphCaptionLead = "Ralph loop: ";

    /// <summary>The second page Close gaps… opens while advisors are offered: who reviews.</summary>
    public const string ReviewerTitle = "Close gaps: who reviews?";
    public static readonly IReadOnlyList<string> ReviewerRows = ["Close gaps (model)", "Close gaps (advisor)", "Close gaps (any)", "Close gaps (model, advisor confirms)"];
    public const string ReviewerKeys = "m / a / y / c = pick · Enter = choose · Esc = back";
    public const string FeedbackKeys = "Enter = send · Esc = back";
    public const string FeedbackPrompt = "What should change? Type it below (empty for nothing in particular).";

    public static string FeedbackNotice(string feedback) => $"{Glyph} Sent back with: {feedback}";

    public static string Caption(PlanPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return $"{presentation.Title} — {presentation.Path} (revision {N(presentation.Revision)})" + (presentation.Note is { Length: > 0 } note ? " · " + note : "");
    }

    // ── The model's side ────────────────────────────────────────────────────

    /// <summary>
    /// The directive the system prompt carries while planning, after the skills and before the voice
    /// directive, under a custom <c>operata.md</c> too: the requirement itself (so a compaction cannot
    /// lose it), what planning allows, the shape of the plan and how it is presented. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision) => Directive(requirement, path, revision, null);

    /// <summary>
    /// <see cref="Directive(string, string?, int)"/> with <paramref name="advisors"/> (2026-10-10, the user's ask): while the turn offers
    /// <c>neon_advisor</c>, <see cref="AdvisorsLine"/> follows the <c>present_plan</c> bullets, before the state line; null or none, the
    /// directive as ever. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors) =>
        Directive(requirement, path, revision, advisors, null);

    /// <summary>
    /// <see cref="Directive(string, string?, int, IReadOnlyList{Settings.AdvisorEntry}?)"/> with a gap-closing pass under way (2026-10-13):
    /// <see cref="GapReviewLines"/> before the state line, and no advisors bullet when the model reviews alone. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors, PlanGapState? gap) =>
        Directive(requirement, path, revision, advisors, gap, null);

    /// <summary>
    /// <see cref="Directive(string, string?, int, IReadOnlyList{Settings.AdvisorEntry}?, PlanGapState?)"/> with <paramref name="research"/>
    /// (2026-10-17, the user's ask: a plan that rests on an API or a spec should look it up, not guess): the web tools the turn offers of
    /// <see cref="ResearchTools"/>, named by <see cref="WebResearchLine"/> after the first rule and, in a gap pass, by its research line;
    /// null or none, the directive as before. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors, PlanGapState? gap, IReadOnlyList<string>? research) =>
        Directive(requirement, path, revision, advisors, gap, research, default);

    /// <summary>
    /// <see cref="Directive(string, string?, int, IReadOnlyList{Settings.AdvisorEntry}?, PlanGapState?, IReadOnlyList{string}?)"/> with
    /// <paramref name="talk"/> (2026-10-17, <c>/plan chat</c>): while talking, the opening says the user wants to talk it through (and what the
    /// conversation began with, or that nothing is said yet) and <see cref="TalkingLine"/> replaces the present bullet; the default, the
    /// directive as before. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors, PlanGapState? gap, IReadOnlyList<string>? research, PlanTalk talk) =>
        Directive(requirement, path, revision, advisors, gap, research, talk, null);

    /// <summary>
    /// <see cref="Directive(string, string?, int, IReadOnlyList{Settings.AdvisorEntry}?, PlanGapState?, IReadOnlyList{string}?, PlanTalk)"/> with
    /// <paramref name="references"/> (2026-10-18, plan reference pictures): the <c>ref-N</c> names the conversation's pictures are saved as beside the
    /// plan, named by <see cref="ReferencesLine"/>; null or none, no such bullet. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors, PlanGapState? gap, IReadOnlyList<string>? research, PlanTalk talk, IReadOnlyList<string>? references) =>
        Directive(requirement, path, revision, advisors, gap, research, talk, references, PlanSizeLimit);

    /// <summary>
    /// <see cref="Directive(string, string?, int, IReadOnlyList{Settings.AdvisorEntry}?, PlanGapState?, IReadOnlyList{string}?, PlanTalk, IReadOnlyList{string}?)"/>
    /// with <paramref name="sizeLimit"/> (2026-12-08, the user's ask: <c>Plan size limit</c>, <see cref="SizeLimitOf"/>), which
    /// <see cref="PlanSizeLine(int)"/> and the gap review's lines name. Pinned.
    /// </summary>
    public static string Directive(string requirement, string? path, int revision, IReadOnlyList<Settings.AdvisorEntry>? advisors, PlanGapState? gap, IReadOnlyList<string>? research, PlanTalk talk, IReadOnlyList<string>? references, int sizeLimit)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        bool offered = advisors is { Count: > 0 };
        bool web = research is { Count: > 0 };
        string state = path is null
            ? "No plan has been presented yet."
            : $"The plan so far is in {path} (revision {N(revision)}); present_plan overwrites it with the next revision."
              // Talking over a plan already written (2026-10-18, /plan open <name> --chat): it may be a file the conversation never saw.
              + (talk.Talking ? " Read it before you discuss it if its text isn't in this conversation." : "");
        string opening = talk.Talking && requirement.Trim().Length == 0
            ? "PLAN MODE is on. The user wants to talk a plan through before anything is done; they haven't said what it is for yet.\n"
            : talk.Opening
                ? (talk.Talking ? "PLAN MODE is on. The user wants to talk a plan through before anything is done." : "PLAN MODE is on. The user asked for a plan before anything is done.")
                  + " The conversation began with: \"" + Flatten(requirement) + "\"\n"
                : talk.Talking
                    // A settled requirement while talking (2026-10-18): a reopened plan's, or one presented before /plan chat.
                    ? "PLAN MODE is on. The user wants to talk the plan through before anything is done. Their requirement: \"" + Flatten(requirement) + "\"\n"
                    : "PLAN MODE is on. The user asked for a plan before anything is done. Their requirement: \"" + Flatten(requirement) + "\"\n";
        return
            opening +
            "- Do not change anything: write no file, change no repository, run no command that changes state, send no message and change no setting. Only read-only tools are offered; use them to research what the plan needs.\n" +
            (web ? WebResearchLine(research!) + "\n" : "") +
            (gap is { AskUser: false } ? GapNoAskLine + "\n" : "- Ask what you need to know, a few questions at a time (with ask_user when it is offered), and fold the user's answers and later messages into the plan.\n") +
            "- Never claim anything was done: nothing is carried out until the user approves.\n" +
            (talk.Talking
                ? TalkingLine + "\n"
                : "- When no open question is left, call present_plan with the whole plan as Markdown: " + PlanShape + "\n") +
            VerifyLine + "\n" +
            PlanSizeLine(sizeLimit) + "\n" +
            (references is { Count: > 0 } pictures ? ReferencesLine(pictures) + "\n" : "") +
            "- Never write the plan only in your reply: call present_plan with it.\n" +
            "- present_plan shows the plan to the user for approval; follow its result.\n" +
            (offered && gap?.Who is not PlanReviewer.Model ? AdvisorsLine(advisors!) + (gap is null ? "" : " " + PassAdvisorSentence) + "\n" : "") +
            (gap is { } review ? GapReviewLines(review, offered, web, sizeLimit) + "\n" : "") +
            state;
    }

    /// <summary>
    /// The ask bullet's place in a gap pass that may not wait on the user (2026-10-18, the user's ask: <see cref="Settings.AppSettingsData.PlanGapAskUser"/>
    /// off, so a review can run unattended), or cannot (no <c>ask_user</c> offered). Pinned. It names no photo or screen capture since 2026-10-22 (the
    /// user's call after a review): the setting off withholds those tools, and with only <c>ask_user</c> missing they stay.
    /// </summary>
    public const string GapNoAskLine =
        "- Do not ask the user anything during this review: settle what research can, and fold the user's later messages into the plan.";

    /// <summary>
    /// The research bullet's second sentence in a gap pass that may not ask (2026-10-18): the user's call written into <c>## Risks</c> as an open
    /// question. A plain bullet, never a checkbox: <see cref="PlanDocument"/>'s progress counts every task box in the body, so an unticked one
    /// would hold back the plan's done state. Listed in <c>minor</c>, it shows in the pass's notice without breaking the clean streak. Pinned.
    /// </summary>
    public const string GapOpenQuestionSentence =
        "A decision only the user can make, write into ## Risks as a plain bullet starting \"Open question (your call):\", never a checkbox; it is not a gap, so leave it out of gaps and list it in minor as \"open question: …\".";

    /// <summary>
    /// What the gap definition's "a choice left open" gains in a gap pass that may not ask (2026-10-18): without it a later pass would report the
    /// open question as a gap and the review could never converge. Pinned.
    /// </summary>
    public const string GapOpenQuestionException = " (except an open question written into ## Risks as the user's call)";

    /// <summary>
    /// The research bullet's second sentence in a gap pass that may and can ask (2026-10-21, the user's report that gap passes never asked: the
    /// half sentence "ask them (with ask_user when it is offered)" lost to the gap definition's "a choice left open" a pass must close, and the
    /// easiest close was to pick an answer). The user's call is theirs to make through <c>ask_user</c>, an earlier pass's open questions in
    /// <c>## Risks</c> asked too; a question declined (Esc or the decline row, <c>AskUserTool</c>'s "do not ask again"; since 2026-11-24, the last-7
    /// review's #51, named for what the result says, and a decline's note acted on as the tool's description asks) becomes such an open question, a plain
    /// bullet listed in <c>minor</c> as <see cref="GapOpenQuestionSentence"/>'s is, so the next pass has no gap it cannot close. A question the user
    /// skipped (2026-11-24, the ask_user plan, the user's call) is the pass's to settle: its pick goes into <c>## Risks</c> as an
    /// <c>Assumed (left to me):</c> bullet, so the user still sees it, and it is not asked again. Only sent where
    /// <c>ask_user</c> is offered (<c>ChatScreen.GapMayAsk</c>), so it names the tool outright. Pinned.
    /// </summary>
    public const string GapAskSentence =
        "A choice only the user can make (a preference, a trade-off, the scope, anything no file or page can tell you) is theirs: ask them with ask_user, a few questions in one call, rather than picking for them, and close the gap with their answer; settle yourself what research can. " +
        "Ask too about any \"Open question (your call):\" bullet in ## Risks you have not asked about yet. " +
        "A question the user declines (the result says the questions were not answered) goes into ## Risks as such a bullet, never a checkbox, unless their note settles it, which you act on; it is not a gap, so leave it out of gaps, list it in minor as \"open question: …\", and do not ask it again. " +
        "A question they skip (answered \"(skipped)\") is yours to settle: close the gap with your own pick, write it into ## Risks as an \"Assumed (left to me): …\" bullet so they can still change it, and do not ask it again.";

    /// <summary>
    /// What the gap definition's "a choice left open" gains in a gap pass that may ask (2026-10-21), the twin of <see cref="GapOpenQuestionException"/>:
    /// the user's call is closed by asking, and one left unanswered is no gap, so the review can still converge. Pinned.
    /// </summary>
    public const string GapAskException =
        " (one only the user can make is closed by asking them, or by your own pick, noted in ## Risks, when they skip it; one they declined, written into ## Risks as an open question unless their note settles it, is not a gap)";

    /// <summary>
    /// The plan's shape as the directive asks for it (2026-10-18, the Ralph loop: each step carries its own check, and the only checkboxes are the
    /// steps', so a loop and the progress line count the same things). Pinned. The step size (later on 2026-10-18, the user's sample plan: 46 gap
    /// passes left one checkbox with the whole build as a numbered list under it, which a loop's three passes a step never finished; always on, the
    /// user's pick, since small steps help a plain execute too): each step one change a fresh conversation can make and check, a big job split into
    /// steps rather than listed under one (<see cref="PlanSteps.Parse"/> reads only the checkbox line as a step's text, so a plain list under it is
    /// invisible to a pass), and a <c>Done when:</c> that names a command where one can tell, never a guessed tool (<see cref="VerifyLine"/>'s rule).
    /// "list lines, never headings" and the loop by name since 2026-10-21 (a model wrote <c>### [ ] Step 1</c> headings, which
    /// <see cref="PlanSteps.Parse"/> passes over, and a later turn searched the files for what "Ralph" meant).
    /// </summary>
    public const string PlanShape =
        "a # title, then ## Goal, ## Context, ## Steps (as - [ ] checkbox list lines, never headings, which a Ralph loop runs one per pass; in order, each one change that a fresh conversation reading only this plan can make and check in one sitting: " +
        "split a big job into several steps, never one step with a plain list of its parts under it (indented - [ ] sub-steps, one level, are fine); " +
        "each with an indented Done when: line saying how to tell it is done, a command to run where one can tell, one the step itself makes or one the project already has, never a guessed tool; " +
        "where only a person can tell (something seen or felt in a real window, terminal or device), its words start with By hand: and say what to look for, on a step with no sub-steps), " +
        "## Files and areas, ## Risks, ## Verification. Use plain bullets outside ## Steps, never checkboxes.";

    /// <summary>
    /// The plan's length bullet, after <see cref="VerifyLine"/> (later on 2026-10-18, the user's sample plan: ~170,000 characters, its pass-by-pass
    /// history in ## Context and "correction:" notes beside the passages they corrected). The plan size limit (20,000 by default) sits under a Ralph
    /// pass's inline limit (1.2× it, <see cref="RalphText.InlineLimit(int, int)"/>) with room for a pass's own text; a smaller window's lower limit is
    /// caught by <see cref="PlanFit"/>, not said here. A function of <paramref name="limit"/> since 2026-12-08 (<c>Plan size limit</c>). Pinned.
    /// </summary>
    public static string PlanSizeLine(int limit = PlanSizeLimit) =>
        "- Keep the plan short, under " + RalphText.Count(limit) + " characters: the decisions and how to carry them out, never how they were reached. " +
        "No pass-by-pass notes, and a revision rewrites a passage rather than adding a correction beside it. A trim to fit is a minor fix, not a gap.";

    /// <summary>
    /// The check commands' bullet (2026-10-18, the Ralph loop: the app runs them after each step and at the end): only commands seen in the project,
    /// the examples generic, never a guess. Pinned.
    /// </summary>
    public const string VerifyLine =
        "- If you have seen how this project checks itself (its README, CI file or scripts), pass present_plan a quick command as verify (it builds, or its tests pass) " +
        "and, when there is one, a slower whole check as final, such as dotnet build, npm test, cargo test or pytest -q; leave both out rather than guess. " +
        "The commands in a plan run under the app's path police: name no path outside the working folder (no temp, home or app-data folder); keep test output inside the project.";

    /// <summary>
    /// The pictures' bullet (2026-10-18, plan reference pictures): the conversation's pictures are saved beside the plan as <paramref name="names"/>;
    /// the plan lists each under <c>## References</c> with what it shows, and a step that relies on one names it. Pinned.
    /// </summary>
    public static string ReferencesLine(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return "- The pictures in this conversation are saved beside the plan as " + string.Join(", ", names) + ": list each under ## References as - ref-N: what it shows, " +
            "and name the ref-N a step relies on in that step, so whoever carries it out is shown the picture.";
    }

    /// <summary>A reference picture as a stored session keeps it (2026-10-18): the file beside the plan, not its bytes. Pinned.</summary>
    public static string ReferenceNotKept(string path) => $"(reference picture {path}, kept beside the plan)";

    /// <summary>
    /// A saved reference picture's line the app adds to the plan's references section (2026-10-20, a review: written inline in
    /// <see cref="PlanReferences"/>). Pinned.
    /// </summary>
    public static string ReferenceLine(string name, string path) => $"- {name} (`{path}`): a picture from the conversation";

    /// <summary>The dim line under a run's message for the reference pictures it carries (2026-10-18): they are not drawn again. Pinned.</summary>
    public static string ReferencesAttachedNotice(int count) =>
        count == 1 ? Glyph + " 1 reference picture attached." : $"{Glyph} {N(count)} reference pictures attached.";

    /// <summary>A run whose server cannot see pictures (2026-10-18): the plan's references left out. Pinned.</summary>
    public static string ReferencesUnseenNotice(int count) =>
        $"{Glyph} The plan lists {(count == 1 ? "a reference picture" : N(count) + " reference pictures")}, but the model in use cannot see pictures: sent without.";

    /// <summary>The present bullet's place while talking a plan through (2026-10-17, <c>/plan chat</c>). Pinned.</summary>
    public const string TalkingLine =
        "- The user wants to talk this through first: discuss, ask and research, but do not call present_plan and do not write the whole plan out until they ask for it, in their own words or with /plan ready. " +
        "When they do, call present_plan with the whole plan as Markdown: " + PlanShape;

    /// <summary>
    /// The gap-closing pass's rules (2026-10-13, the user's ask): what a gap is and is not, how to research and ask, and how to
    /// report the pass through <c>present_plan</c>'s <c>gaps</c>; then the reviewer's sentence, which falls back to the model
    /// alone when no advisor is offered (Any adds none: the advisors bullet above already says to consult only where a role fits). Pinned.
    /// </summary>
    public static string GapReviewLines(PlanGapState gap, bool advisorsOffered) => GapReviewLines(gap, advisorsOffered, web: false);

    /// <summary>
    /// The advisor bullets' tail (2026-11-24, the session log review: advisor passes grew the plan past the limit, and a third of the passes
    /// trimmed it back). No count: the pass message says it when the plan on disk is over (<see cref="OverCapOnDiskSentence"/>). Pinned.
    /// </summary>
    public static string AdvisorFitLine(int limit = PlanSizeLimit) => "Fold what they name in within the " + RalphText.Count(limit) + " limit: trim restatement to make room.";

    /// <summary>
    /// <see cref="GapReviewLines(PlanGapState, bool)"/> with the web offered (2026-10-17): an API, specification or version the plan
    /// assumes without checking is a gap, and the research line sends the model to the web for it. Pinned. The clean passes (later that
    /// day): the first bullet names the count a review ends on when it is above 1, a confirming pass gets its own bullet with its focus
    /// (<see cref="ConfirmFocuses"/>), the last bullet asks for <c>minor</c> and <c>checked</c>, and the reviewer's sentence follows the
    /// pass's reviewer (<see cref="PlanGapState.Who"/>), an advisor's on a confirming pass naming the focus.
    /// </summary>
    public static string GapReviewLines(PlanGapState gap, bool advisorsOffered, bool web, int sizeLimit = PlanSizeLimit)
    {
        ArgumentNullException.ThrowIfNull(gap);
        bool confirming = gap.CleanSoFar > 0;
        // A pass that may not ask (2026-10-18): the user's call becomes an open question in ## Risks, never a question on a pane;
        // one that may (2026-10-21) is asked to put it to the user rather than pick.
        string decision = gap.AskUser ? GapAskSentence : GapOpenQuestionSentence;
        string focus = ConfirmFocuses[(gap.Focus >= 0 ? gap.Focus : Math.Max(1, gap.Confirmation) - 1) % ConfirmFocuses.Count];
        string reviewer = gap.Who switch
        {
            PlanReviewer.Model => "- Review it yourself; do not consult advisors on this pass.",
            _ when !advisorsOffered => "- No advisors are offered: review it yourself.",
            PlanReviewer.Advisor when confirming => "- Ask at least one advisor with " + NeonSidekick.Llm.Tools.NeonAdvisorTool.ToolName + ", the one whose role fits best, to find the gaps: put the plan's text and this pass's focus in the question, then close what they name. " + AdvisorFitLine(sizeLimit),
            PlanReviewer.Advisor => "- Ask at least one advisor with " + NeonSidekick.Llm.Tools.NeonAdvisorTool.ToolName + ", the one whose role fits best, to find the gaps: put the plan's text in the question, then close what they name. " + AdvisorFitLine(sizeLimit),
            _ => "",
        };
        return
            "- A gap review is running (pass " + PassOf(gap.Pass, gap.Limit) + "): present_plan's gaps lists what each revision closed; " +
            (gap.CleanPasses > 1 ? $"only {N(gap.CleanPasses)} passes in a row with no gaps return the plan to the user.\n" : "only a pass with no gaps returns the plan to the user.\n") +
            (confirming
                ? $"- The last pass found no gaps; this pass checks again (clean pass {N(Capped(gap.CleanSoFar + 1, gap.CleanPasses))} of {N(gap.CleanPasses)}). Review the plan as if seeing it for the first time, and look hardest at {focus}, which an earlier pass may have skimmed; then the rest as usual. Report every gap you find; an empty gaps list is right only when you find none.\n"
                : "") +
            "- Read the plan again from its file. A gap is anything that would make whoever carries the plan out guess, fail or stop to ask: a missing or out-of-order step, a choice left open" + (gap.AskUser ? GapAskException : GapOpenQuestionException) + ", " +
            (web ? "a file, API, specification, version or setting assumed but not read or looked up" : "a file, API or setting assumed but not read") +
            // The fit (later on 2026-10-18): a step one fresh pass cannot finish, a plan too long to send whole, and a Done when: only a person can judge.
            ", a step with no Done when: line, a risk with no answer, no way to verify (a Done when: only a person can judge where a command could tell, or one only a person can judge that does not start with By hand:), " +
            "a step too big for one fresh session to do and check, or a plan carrying its review's history. The commands in a plan run under the app's path police: name no path outside the working folder (no temp, home or app-data folder); keep test output inside the project. A command that does is a gap. " +
            "Trimming a plan past " + RalphText.Count(sizeLimit) + " characters to fit is a minor fix, not a gap. Wording and style are not gaps.\n" +
            (web
                ? "- Research what you need with the read-only tools, and on the web for whatever the plan rests on from outside the working directory. " + decision + "\n"
                : "- Research what you need with the read-only tools. " + decision + "\n") +
            "- Then call present_plan with the whole revised plan and gaps, one short line for each gap this pass closed, each starting with [high] (the plan would fail or build the wrong thing), [medium] (someone would have to guess a choice that matters, or stop to ask) or [low] (a short stop or a little rework, quickly sorted out: a step missing its Done when:, say); put a small fix that is not a gap (wording, formatting, a clarification nobody would stop over) in minor instead. " +
            "If you find no gaps, call present_plan with the plan as it stands (or with only minor fixes), gaps empty, and checked: one short line for each part you checked. " +
            "Call present_plan once a pass, with every gap the pass closed: a second call is refused, and the next pass reviews what you saved." +
            (reviewer.Length > 0 ? "\n" + reviewer : "");
    }

    /// <summary>The web tools plan mode's research rule names when the turn offers them (2026-10-17), in this order.</summary>
    public static readonly IReadOnlyList<string> ResearchTools = [NeonSidekick.Llm.Tools.WebSearchTool.ToolName, NeonSidekick.Llm.Tools.WebFetchTool.ToolName];

    /// <summary>
    /// Plan mode's web bullet (2026-10-17, the user's ask): the research tools offered by name, what to look up with them rather than
    /// guess, and the sources named in the plan's Context. Pinned.
    /// </summary>
    public static string WebResearchLine(IReadOnlyList<string> research)
    {
        ArgumentNullException.ThrowIfNull(research);
        return "- You can research on the web with " + string.Join(" and ", research) + ": where the plan depends on something outside the working directory " +
            "(a library's API or version, a specification or standard, a service's limits, a setting's meaning), look it up and read the source rather than guess. " +
            "In ## Context, name the pages the plan relies on.";
    }

    /// <summary>
    /// What a gap review's or a code audit's pass is told of its advisors (2026-11-17, the gap-audit-reliability plan): in a pass a call goes
    /// without the advisor's thread and the recent messages, so the call must carry what it needs; it overrides, for the pass, the tool's
    /// own "it remembers your earlier questions". After the advisors bullet, in the bullet's line. Pinned.
    /// </summary>
    public const string PassAdvisorSentence = "During a review pass an advisor sees only your question and context: nothing of this conversation, and none of your earlier questions to it; put in what it needs.";

    /// <summary>
    /// Plan mode's advisors bullet (2026-10-10, the user's ask: consult the advisors whose role matches the subject; their call, the
    /// plan's Context says whose advice it took): the advisors by name and role, consulted before the plan is presented, only where
    /// a role fits. Pinned.
    /// </summary>
    public static string AdvisorsLine(IReadOnlyList<Settings.AdvisorEntry> advisors)
    {
        ArgumentNullException.ThrowIfNull(advisors);
        return "- You have advisors with " + NeonSidekick.Llm.Tools.NeonAdvisorTool.ToolName + ": " + string.Join("; ", advisors.Select(Advisors.AdvisorRoster.Label)) + ". " +
            "Before presenting the plan, consult each one whose role covers part of it, with one self-contained question about that part, and weigh the answer. " +
            "Consult only those whose role fits; skip the rest. In ## Context, say which advisors you consulted and what advice you followed or set aside.";
    }

    public const string ToolDescription =
        "Saves the plan as a Markdown file under .neon/plans/ in the working directory and asks the user to approve it. " +
        "Call it only in plan mode, with the whole plan each time (it replaces the previous revision). " +
        "The result says whether the user approved, wants changes (with their feedback), or canceled.";

    public const string NotPlanningResult = "Error: plan mode is not on; there is no plan to present";
    public const string MarkdownRequired = "Error: markdown is required: the whole plan as Markdown";

    /// <summary>
    /// <c>present_plan</c>'s answer to a pruned stub sent as <c>markdown</c> (2026-10-18): a compaction stubs the earlier presentations
    /// (<c>ConversationCompactor.StubSupersededPlans</c>), and one copied back would pass the blank check and be saved as the plan. Pinned.
    /// </summary>
    public const string MarkdownStubSent = "Error: markdown is a pruned stub, not the plan; read the plan file again and send the whole plan";
    public const string TitleRequired = "Error: title is required: a short title for the plan";

    /// <summary>
    /// <c>present_plan</c>'s answer to a <c>verify</c> or <c>final</c> on more than one line (2026-10-19, the fifth review of the Ralph loop): the header
    /// keeps a command on one line, so the pane showed two commands while the loop ran them joined into one (a <c>Remove-Item</c> taking the next
    /// line's words as more paths). Pinned.
    /// </summary>
    public static string CheckOneLineResult(string argument) =>
        $"Error: {argument} must be one command on one line; join several with the shell's own separator (&& or ;) and call present_plan again";

    public const string AlreadyApprovedResult = "The plan is already approved; it starts when this reply ends. Reply with one short line and call no more tools.";

    public static string ApprovedResult(string path) =>
        $"The user approved the plan in {path}. Plan mode ends with this reply and the plan is carried out in the next turn, with every tool. Reply with one short line and call no more tools.";

    public static string RefineResult(string path, string? feedback) => string.IsNullOrWhiteSpace(feedback)
        ? $"The plan is saved to {path} but the user did not approve it yet. Ask what they would like changed, or wait for their next message."
        : $"The plan is saved to {path} but the user wants changes: \"{Flatten(feedback)}\". Revise the plan and call present_plan again.";

    public static string SavedResult(string path) =>
        $"The plan is saved to {path}. The user reads it and approves it with /plan approve, or sends changes. Summarize the plan in two or three lines and stop.";

    public static string CancelledResult(string path) =>
        $"The user canceled the plan ({path} is kept, marked canceled). Plan mode is off. Acknowledge in one short line and do nothing else.";

    public static string CouldNotSaveResult(string detail) => $"Error: the plan could not be saved: {detail}";

    /// <summary>
    /// The plan length the gap definition and <see cref="PlanSizeLine"/> name (2026-10-21): since 2026-11-24 a pass's revision past it is sent back
    /// once (<see cref="OverCapResult"/>) and a trim to fit is a minor fix, not a gap; every gap pass's result says the body's count against it
    /// (<see cref="SizeSentence"/>, measured by <see cref="PlanDocument.CapChars"/>). Since 2026-12-08 (the user's ask) the default of the
    /// <c>Plan size limit</c> setting (<see cref="Settings.AppSettingsData.PlanSizeLimit"/>, read through <see cref="SizeLimitOf"/>); every string
    /// spells the limit it is given, and a test holds them to it at this default and another.
    /// </summary>
    public const int PlanSizeLimit = 20_000;

    /// <summary>
    /// <c>Plan size limit</c>'s band line when the loaded model's window cuts a Ralph pass's inline limit under 1.2× the setting (2026-12-08, the user's
    /// mockup, said as what the app does: the pass sends the headings and the plan's path instead, <see cref="RalphText.PassMessage"/>). Null when it
    /// doesn't: the window unknown (0) or its quarter at least 1.2× <paramref name="limit"/>. Pinned.
    /// </summary>
    public static string? SizeLimitWindowLine(string? model, int windowTokens, int limit)
    {
        int windowChars = windowTokens * Llm.ConversationCompactor.CharsPerToken;
        int inline = RalphText.InlineLimit(windowChars, limit);
        if (windowTokens <= 0 || inline >= limit * 6 / 5)
        {
            return null;
        }

        // In the units the rows use (2026-12-08, review #36: 131,072 read "131k" here and "128k" everywhere else); a window under 1k in tokens.
        string k = windowTokens < 1024 ? RalphText.Count(windowTokens) + "-token" : HuggingFace.HfRepo.ContextLabel(windowTokens);
        string whose = model is { Length: > 0 } name ? name + "'s " + k + " context" : "a " + k + " context";
        return $"On {whose}, a Ralph pass sends a plan whole only up to {RalphText.Count(inline)} characters; a longer one is read from its file.";
    }

    /// <summary>
    /// The plan size limit in force (2026-12-08): <see cref="Settings.AppSettingsData.PlanSizeLimit"/> clamped to its range, as <see cref="PlanGapLoop"/>
    /// clamps the clean passes, so a hand-edited 0 in profile.json can't refuse every plan. Pure.
    /// </summary>
    public static int SizeLimitOf(Settings.AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Math.Clamp(data.PlanSizeLimit, Settings.AppSettingsData.MinPlanSizeLimit, Settings.AppSettingsData.MaxPlanSizeLimit);
    }

    /// <summary>
    /// A gap-closing pass's revision saved (2026-10-13): the pane is not shown, the next pass starts by itself; its minor fixes since 2026-10-17. Pinned.
    /// <paramref name="tooLong"/> (2026-10-22, <see cref="PlanFit.TooLong"/>) is said after the gaps measured, as no gap (<see cref="LengthSentence"/>).
    /// </summary>
    public static string GapPassResult(string path, int revision, int gaps, int minor = 0, IReadOnlyList<string>? measured = null, int? bodyChars = null, string? tooLong = null, int sizeLimit = PlanSizeLimit) =>
        $"Revision {N(revision)} of {path} is saved with {Gaps(gaps)} closed{MinorAnd(minor)}. Reply with one short line and call no more tools; the next review pass starts by itself." + Size(bodyChars, sizeLimit) + Measured(measured) + Length(tooLong);

    /// <summary>
    /// A clean report that would have ended the review but changed the steps (2026-11-24, the session log review, <see cref="PlanGapLoop.PassHeld"/>):
    /// it counts clean, and one more pass reviews the change. Pinned.
    /// </summary>
    public static string CleanHeldResult(string path, int revision, int minor = 0, int? bodyChars = null, string? tooLong = null, int sizeLimit = PlanSizeLimit) =>
        $"No gaps found in this pass of {path} (revision {N(revision)}){MinorWith(minor)}, but it changed the steps; one more pass reviews the change. Reply with one short line and call no more tools; the next review pass starts by itself." + Size(bodyChars, sizeLimit) + Length(tooLong);

    /// <summary>
    /// A clean pass that does not end the review (2026-10-17): no pane, the streak said, the next pass starts by itself. Pinned. Since later on
    /// 2026-10-18 both results end with what <see cref="PlanFit.Shape"/> measured, when anything (<paramref name="measured"/> null or empty: as before);
    /// since 2026-10-21 with the body's count first (<paramref name="bodyChars"/>, <see cref="SizeSentence"/>; null: none). Since 2026-10-22 a clean pass
    /// has no structural problem (<see cref="ShapeCleanResult"/> refuses one), so only <paramref name="tooLong"/> follows.
    /// </summary>
    public static string CleanPassResult(string path, int revision, int clean, int needed, int minor = 0, int? bodyChars = null, string? tooLong = null, int sizeLimit = PlanSizeLimit) =>
        $"No gaps found in this pass of {path} (revision {N(revision)}){MinorWith(minor)}, {N(clean)} of {CleanPassesWord(needed)} in a row. Reply with one short line and call no more tools; the next review pass starts by itself." + Size(bodyChars, sizeLimit) + Length(tooLong);

    /// <summary>
    /// The body's length as the app counts it, said after every gap pass (2026-10-21, the user's log of a 70-pass review on a hello-world plan:
    /// the app said nothing between the plan size limit (20,000 by default) and <see cref="RalphText.InlinePlanChars"/>, so the model measured the file's bytes, header and
    /// multi-byte punctuation in, and spent about 20 presentations trimming a body that was already under the limit). Characters of the body the
    /// file holds, the header left out: what <see cref="PlanFit"/> and a Ralph pass measure. Pinned.
    /// </summary>
    public static string SizeSentence(int bodyChars, int limit = PlanSizeLimit) =>
        $"The app counted the plan's body at {RalphText.Count(bodyChars)} characters (its header left out), {(bodyChars > limit ? "over" : "under")} the {RalphText.Count(limit)} limit; go by this count, not the file's size in bytes.";

    private static string Size(int? bodyChars, int limit) => bodyChars is { } chars ? " " + SizeSentence(chars, limit) : "";

    /// <summary>
    /// The facts a gap pass's result carries (later on 2026-10-18): a reviewing model gets the plan's measured fit, not only the rules. Since 2026-10-22
    /// (the user's call after a review: "Each is a gap" while the review converged on them anyway) only the structural problems
    /// (<see cref="PlanFitReading.Structural"/>), which refuse a clean pass until closed; the length is <see cref="LengthSentence"/>'s. Pinned.
    /// </summary>
    public static string MeasuredSentence(IReadOnlyList<string> measured)
    {
        ArgumentNullException.ThrowIfNull(measured);
        return "The app measured: " + string.Join("; ", measured) + ". Each is a gap; close it in the next pass: no pass is clean while one stands.";
    }

    private static string Measured(IReadOnlyList<string>? measured) => measured is { Count: > 0 } m ? " " + MeasuredSentence(m) : "";

    /// <summary>
    /// A plan longer than a Ralph pass sends whole (2026-10-22, the user's call after a review: <see cref="RalphText.InlineLimit"/> follows the model's window,
    /// so it can sit under the plan size limit the same result names (20,000 by default), and calling it a gap kept a review from converging on a plan under that limit): said, never a
    /// gap. Pinned.
    /// </summary>
    public static string LengthSentence(string tooLong)
    {
        ArgumentNullException.ThrowIfNull(tooLong);
        return $"Also, {tooLong}: a shorter plan suits a Ralph loop better, but this alone is not a gap.";
    }

    private static string Length(string? tooLong) => tooLong is null ? "" : " " + LengthSentence(tooLong);

    /// <summary><c> and 2 minor fixes</c> after a gap count, nothing at 0.</summary>
    private static string MinorAnd(int minor) => minor <= 0 ? "" : minor == 1 ? " and 1 minor fix" : $" and {N(minor)} minor fixes";

    /// <summary><c> with 2 minor fixes</c>, nothing at 0.</summary>
    private static string MinorWith(int minor) => minor <= 0 ? "" : minor == 1 ? " with 1 minor fix" : $" with {N(minor)} minor fixes";

    /// <summary>
    /// A clean pass on a plan with a structural problem (2026-10-21 for no step a loop can read; every structural problem since 2026-10-22, the user's
    /// call after a review: the review converged with them standing, <see cref="PlanFitReading.Structural"/>'s <paramref name="problems"/>): nothing
    /// saved, no pass counted, as <see cref="CheckedRequiredResult"/>. A pass that never presents again ends NoRevision, after one follow-up (2026-11-17). Pinned.
    /// </summary>
    public static string ShapeCleanResult(IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        return $"Error: this pass found no gaps, but the app measured: {string.Join("; ", problems)}. Each is a gap: fix it in the plan, list it in gaps, and call present_plan again. " +
            StepShapeSentence;
    }

    /// <summary>
    /// A gap revision with a structural problem, sent back before it is saved (2026-11-18, phase 3 item 2, known problems up front; the
    /// one-revision bench: in 6 of 12 runs a gap revision was saved with steps lacking their Done when line, and each cost the next pass): nothing
    /// saved or counted, once a pass (<see cref="PlanGapLoop.TakeShapeRefusal"/>), so the pass fixes it in its one revision. The pass's next call is
    /// taken as it is. "The same gaps" keeps a fixed revision from being reported clean with the gaps it closed dropped. Pinned.
    /// </summary>
    public static string ShapeGapResult(IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        return $"Error: nothing was saved: the app measured: {string.Join("; ", problems)}. Fix each in the plan and call present_plan again in this pass with the same gaps and these added; the app takes the next call as it is. " +
            StepShapeSentence;
    }

    /// <summary>What a step is, said after a structural refusal (<see cref="ShapeCleanResult"/>, <see cref="ShapeGapResult"/>).</summary>
    private const string StepShapeSentence =
        "A step is a - [ ] line under ## Steps with an indented Done when: line, small enough for one fresh session; a step with sub-steps leaves a By hand: check to one of them.";

    /// <summary>
    /// A clean report whose revision lost content (2026-11-17, the gap-audit-reliability plan, <see cref="PlanLoss"/>): refused as
    /// <see cref="ShapeCleanResult"/> is, nothing saved, no pass counted. Pinned.
    /// </summary>
    public static string LossCleanResult(PlanLossReport loss)
    {
        ArgumentNullException.ThrowIfNull(loss);
        return $"Error: this pass found no gaps but removed {LossWords(loss)}. List each in gaps if it was meant, or put it back, and call present_plan again.";
    }

    /// <summary>The <c>--log</c> line of a revision that lost content (2026-11-17), the lines named, for phase 2 to count.</summary>
    public static string LossLogLine(int pass, PlanLossReport loss, bool refused)
    {
        ArgumentNullException.ThrowIfNull(loss);
        return $"plan gaps: pass {N(pass)} " + (refused ? "clean report refused" : "revision saved") + ": removed " + LossWords(loss);
    }

    /// <summary>
    /// The <c>--log</c> line of a clean report whose revision changed steps (2026-11-18, phase 3 item 2: the mechanical minor check, measured
    /// before it is trusted): the steps added, removed and moved, the Done when lines changed, and whether <c>verify</c> or <c>final</c> changed.
    /// Logged only; GapBench reads the same from stdout. Pinned.
    /// </summary>
    public static string StepChangesLogLine(int pass, PlanStepChangeReport report, bool verifyChanged, bool finalChanged)
    {
        ArgumentNullException.ThrowIfNull(report);
        return $"{StepChangesLogPrefix} pass {N(pass)}'s clean report changed {N(report.Added.Count)} added, {N(report.Removed.Count)} removed, {N(report.Moved.Count)} moved, "
            + $"{N(report.DoneWhenChanged.Count)} Done when lines" + (verifyChanged ? ", verify" : "") + (finalChanged ? ", final" : "");
    }

    /// <summary>The start of <see cref="StepChangesLogLine"/>: its own, as <see cref="ShadowLogPrefix"/> is, so no pass line's pattern reads it.</summary>
    public const string StepChangesLogPrefix = "plan gaps steps:";

    /// <summary>What a loss names: the unfinished steps, the boxes unticked, the sections, the share cut; each list at most five.</summary>
    private static string LossWords(PlanLossReport loss)
    {
        var parts = new List<string>();
        if (loss.Steps.Count > 0)
        {
            parts.Add((loss.Steps.Count == 1 ? "the unfinished step " : "the unfinished steps ") + Listed(loss.Steps));
        }

        if (loss.Unticked.Count > 0)
        {
            parts.Add((loss.Unticked.Count == 1 ? "the tick of " : "the ticks of ") + Listed(loss.Unticked));
        }

        if (loss.Sections.Count > 0)
        {
            parts.Add((loss.Sections.Count == 1 ? "the section " : "the sections ") + Listed(loss.Sections.Select(s => "## " + s).ToList()));
        }

        if (loss.ShrinkPercent is { } cut)
        {
            parts.Add($"{N(cut)}% of its length");
        }

        return string.Join("; ", parts);

        static string Listed(IReadOnlyList<string> items) =>
            string.Join(", ", items.Take(5).Select(i => "\"" + Clip(i.Trim(), 60) + "\"")) + (items.Count > 5 ? $" and {N(items.Count - 5)} more" : "");

        static string Clip(string text, int max) => text.Length <= max ? text : TextCut.Safe(text, max - 1) + "…";
    }

    /// <summary>
    /// A second <c>present_plan</c> in a gap pass that already saved (2026-11-17, one revision a pass): nothing saved or counted, the revision the
    /// pass saved named. Pinned.
    /// </summary>
    public static string PassAlreadySavedResult(string path, int revision) =>
        $"Error: this pass already saved revision {N(revision)} of {path}; nothing was saved or counted. Reply with one short line and call no more tools; the next review pass reviews that revision and closes what is left.";

    /// <summary>An empty gaps list during a review with no checked list (2026-10-17): nothing saved, no pass counted. Pinned.</summary>
    public const string CheckedRequiredResult = "Error: with gaps empty, checked is required: one short line for each part of the plan you checked this pass. Call present_plan again with it.";

    public static string CheckedInvalidResult(string raw) => $"Error: checked must be a list of strings, one short line for each part of the plan you checked; got {raw}";

    public static string MinorInvalidResult(string raw) => $"Error: minor must be a list of strings, one short line for each small fix that is not a gap; got {raw}";

    /// <summary>The user chose Close gaps… on the pane (2026-10-13). Pinned.</summary>
    public static string CloseGapsResult(string path) =>
        $"The user wants the plan's gaps closed before approving it ({path} is kept). Reply with one short line and call no more tools; the first review pass starts by itself.";

    public static string GapsInvalidResult(string raw) => $"Error: gaps must be a list of strings, one short line for each gap closed; got {raw}";

    /// <summary>
    /// The message that starts an approved plan in the same conversation. Pinned. Its last sentence (2026-10-21, the plan at
    /// <c>~/.claude/plans/i-put-you-in-snoopy-perlis.md</c>): a step only a person can check is left unticked for the user, never ticked unchecked — only
    /// when the plan has one (<paramref name="byHand"/>, <see cref="PlanFit.ByHandSteps"/>; 2026-10-22, a review: every approval carried it).
    /// </summary>
    public static string ExecuteMessage(string path, bool byHand = false) =>
        $"The plan in {path} is approved. Carry out its steps that are not ticked yet, in order, ticking each checkbox in {path} as you finish the step, and tell me when it is done or if something blocks you." +
        (byHand ? " " + ByHandExecuteSentence : "");

    /// <summary><see cref="ExecuteMessage"/>'s sentence for a step only a person can check (2026-10-21). Pinned.</summary>
    public const string ByHandExecuteSentence =
        "A step whose Done when starts with By hand: is mine to check: do its work, leave its box unticked, and tell me at the end what to check.";

    /// <summary>The turn <c>/plan open</c> sends (2026-09-26, the user's call: the model reads the plan and asks). Pinned.</summary>
    public static string OpenMessage(string path, int done, int total) =>
        $"I've reopened the plan in {path}" + (total > 0 ? $" ({N(done)} of {N(total)} steps done)" : "") + ". Read it, then ask me what should change, or tell me it is ready to approve.";

    /// <summary>The turn <c>/plan save</c> sends when the pane asked for changes (2026-09-26). Pinned.</summary>
    public static string SavedFeedbackMessage(string path, string feedback) =>
        $"I saved your plan to {path}. Please change: \"{Flatten(feedback)}\" — then call present_plan with the revised plan.";

    /// <summary>The turn a gap review that stopped short sends when its pane asked for changes (2026-10-13). Pinned.</summary>
    public static string RevisionFeedbackMessage(string path, string feedback) =>
        $"Please change the plan in {path}: \"{Flatten(feedback)}\" — then call present_plan with the revised plan.";

    /// <summary>The message that starts an approved plan in a fresh conversation: the plan's text inline, since nothing of the planning is left. Pinned.</summary>
    public static string ExecuteFreshMessage(string path, string plan) =>
        ExecuteMessage(path, PlanFit.ByHandSteps(plan) > 0) + "\n\n" + plan.Trim();

    private static string Flatten(string text) => PlanDocument.OneLine(text).Replace('"', '\'');

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
