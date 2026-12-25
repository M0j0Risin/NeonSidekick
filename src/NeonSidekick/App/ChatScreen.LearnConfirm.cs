using System.Collections.Concurrent;
using NeonSidekick.Diagnostics;
using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>Reflection › Confirm mode</c> on the screen (2026-10-12, the user's ask: whether a reflection asks before it adds or changes a skill).
/// A reflection runs on the pool, so its <c>skill_editor</c> cannot take the keys: its ask (<see cref="LearnConfirm"/>) goes into
/// <see cref="_learnAsks"/> with an alert, the idle read is cut short as for a learn notice (the draft kept), and the loop top shows each
/// ask on the pane (<see cref="AnswerLearnAsksAsync"/>) — Keep, View, Discard — while the reflection waits. Under a reply or a botchat the
/// ask waits for the idle line. A reflection cancelled while it waits (Ctrl+L, the 🧠's double-click, a pause for a turn, the exit) takes
/// its ask with it; one paused and run again asks again. Without the pane there is no one to ask: the write is declined at once.
/// Since 2026-12-23 (the user's ask) a row under Keep, <i>Always allow new skills</i> or <i>Always allow edits</i>, keeps the write and takes
/// its kind out of the setting (<see cref="AllowAlways"/>), on the pane and on the page.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>One reflection write waiting for the user: what it would write, the profile's skills folder it was decided under, and the answer the reflection awaits.</summary>
    private sealed record LearnAsk(SkillProposal Proposal, string Profile, TaskCompletionSource<bool> Answer)
    {
        private int _taken;

        /// <summary>The same ask on the Web UI's page (2026-10-14): whichever side claims it first answers.</summary>
        public WebUi.WebAskHandle? Web { get; init; }

        /// <summary>
        /// The one end this ask gets, true for the first to take it: the page's answer, the PC's, or the reflection's cancel (2026-12-25, the review's
        /// #20: a cancel while an Always was being saved left the mode changed and the write dropped). Taken before anything is done on it.
        /// </summary>
        public bool TryTake() => Interlocked.Exchange(ref _taken, 1) == 0;
    }

    private readonly ConcurrentQueue<LearnAsk> _learnAsks = new();

    // The asks queued or on the pane and not yet answered (2026-11-30): the lower rule's 🧠 stands still while one waits. A counter, not
    // _learnAsks.IsEmpty: the loop top dequeues an ask while its pane is up.
    private int _learnAsksOpen;

    /// <summary>Whether a reflection waits for your Keep / View / Discard (2026-11-30): the lower rule's 🧠 without its spinner then.</summary>
    private bool LearnWaitsForAnswer => Volatile.Read(ref _learnAsksOpen) > 0;

    /// <summary>The ask's three rows, Keep first; the reflection's own fourth (<see cref="LearnAlwaysLabel"/>) stands under Keep. Pinned.</summary>
    public static readonly IReadOnlyList<string> LearnAskRows = ["Keep", "View", "Discard"];

    /// <summary>The Always row and the page's button (2026-12-23, the user's ask), by the kind the ask is about. Pinned.</summary>
    public static string LearnAlwaysLabel(SkillChangeKind kind) => kind == SkillChangeKind.New ? "Always allow new skills" : "Always allow edits";

    /// <summary>The setting's change, dim after the Always row's label: <c>Confirm mode: all → edit</c>. Pinned.</summary>
    public static string LearnAlwaysNote(ReflectionConfirmScope from, SkillChangeKind kind) =>
        "Confirm mode: " + ReflectionConfirmMode.Name(from) + " → " + ReflectionConfirmMode.Name(ReflectionConfirmMode.Without(from, kind));

    /// <summary>The notice once Always changed the setting, by the mode it leaves. Pinned.</summary>
    public static string LearnAlwaysNotice(ReflectionConfirmScope left) => "(" + LearnGlyph + left switch
    {
        ReflectionConfirmScope.Edit => "new skills are now kept without asking; edits still ask: Confirm mode is edit)",
        ReflectionConfirmScope.New => "edits are now kept without asking; new skills still ask: Confirm mode is new)",
        _ => "reflections no longer ask: Confirm mode is " + ReflectionConfirmMode.Name(left) + ")",
    };

    /// <summary>The notice when the profile changed while an Always waited: the write is kept, another profile's setting is not touched. Pinned.</summary>
    public const string LearnAlwaysOtherProfileNotice = "(" + LearnGlyph + "kept this one; Confirm mode is unchanged: the profile changed while it waited)";

    /// <summary>The ask's keys. Pinned.</summary>
    public const string LearnAskKeys = "Enter = choose · Esc = discard";

    /// <summary>The ask's title: <c>🧠 A reflection wants to create skill “haiku”</c>, <c>… update skill “haiku”</c>, <c>… change notes.md in skill “haiku”</c>. Pinned.</summary>
    public static string LearnAskTitle(SkillProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        string what = proposal.Kind == SkillChangeKind.New ? "create skill"
            : proposal.Path is { Length: > 0 } path ? "change " + path + " in skill"
            : "update skill";
        return LearnGlyph + "A reflection wants to " + what + " “" + proposal.Name + "”";
    }

    /// <summary>The ask's caption: the model's own summary, else the description it would write; null for neither.</summary>
    public static string? LearnAskCaption(SkillProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        return proposal.Summary.Length > 0 ? proposal.Summary : string.IsNullOrWhiteSpace(proposal.Description) ? null : proposal.Description.Trim();
    }

    /// <summary>
    /// The proposal whole, for View: a new skill's description and instructions; an update's new description and instructions (or
    /// <c>(unchanged)</c>) with the SKILL.md as it stands under them; a file written whole; an edit's old and new text. Pinned.
    /// </summary>
    public static string LearnAskDetail(SkillProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        const string Unchanged = "(unchanged)";
        var lines = new List<string>();
        if (proposal.Path is { Length: > 0 } path)
        {
            lines.Add("File: " + path);
            if (proposal.Content is { } content)
            {
                lines.Add("");
                lines.Add(content);
            }
            else
            {
                lines.Add("");
                lines.Add("Replace:");
                lines.Add(proposal.OldText ?? "");
                lines.Add("");
                lines.Add("With:");
                lines.Add(proposal.NewText ?? "");
            }
        }
        else
        {
            lines.Add("Description: " + (proposal.Description?.Trim() ?? Unchanged));
            lines.Add("");
            lines.Add("Instructions:");
            lines.Add(proposal.Instructions?.TrimEnd() ?? Unchanged);
            if (proposal.Before is { } before)
            {
                lines.Add("");
                lines.Add("The SKILL.md as it stands:");
                lines.Add(before.TrimEnd());
            }
        }

        return string.Join('\n', lines);
    }

    /// <summary>The notice for a reflection whose write the user discarded: <c>(🧠 discarded: the new skill 'haiku')</c>. Pinned.</summary>
    public static string LearnDeclinedNotice(SkillEditResult declined)
    {
        ArgumentNullException.ThrowIfNull(declined);
        bool created = string.Equals(declined.Detail, Llm.Tools.SkillEditorTool.CreateAction, StringComparison.Ordinal);
        return "(" + LearnGlyph + "discarded: " + (created ? "the new skill '" : "the change to skill '") + declined.Name + "')";
    }

    /// <summary>The log line when a reflection's write had no one to confirm it (no pane). Pinned.</summary>
    public static string LearnNoOneToAskLogLine(SkillProposal proposal) =>
        "Reflection › Confirm mode: no pane to ask on, so the " + (proposal.Kind == SkillChangeKind.New ? "new skill '" : "change to skill '") + proposal.Name + "' is declined.";

    /// <summary>
    /// The editor's ask for a reflection decided under <paramref name="scope"/>: null for <see cref="ReflectionConfirmScope.None"/> (no ask
    /// at all), else yes at once for a kind the scope leaves be, no at once without the pane, and otherwise the user's answer at the idle
    /// line, awaited under the reflection's token (its cancel withdraws the ask). Since 2026-12-23 the setting as it stands counts too, while
    /// <paramref name="profile"/> (the decision's skills folder) is still the loaded profile's: a kind allowed since (an Always, <c>/skills</c>)
    /// is written unasked by a reflection that waited in the slot. It only narrows, so a mode made stricter meanwhile adds no ask.
    /// </summary>
    private Func<SkillProposal, CancellationToken, Task<bool>>? LearnConfirm(ReflectionConfirmScope scope, string profile) =>
        scope == ReflectionConfirmScope.None ? null : async (proposal, cancellationToken) =>
        {
            if (!ReflectionConfirmMode.Asks(scope, proposal.Kind)
                || (IsLoadedProfile(profile) && !ReflectionConfirmMode.Asks(ReflectionConfirmMode.Resolve(_settings.Current), proposal.Kind)))
            {
                return true;
            }

            if (!_pane.Enabled)
            {
                DiagnosticLog.Info(SkillCatalog.Category, LearnNoOneToAskLogLine(proposal));
                return false;
            }

            // The Web UI's page asks at once (2026-10-14), even before the idle line reaches it: Keep or Discard. Since 2026-10-17 (the user's
            // question: on a phone the whole proposal, an update's SKILL.md and all, pushed the buttons far down) the summary is the body, as
            // the PC's caption, and the proposal sits folded under the buttons behind View, the PC's own word.
            var choices = new List<WebUi.WebChoice> { new("keep", LearnAskRows[0]), new("discard", LearnAskRows[2]) };
            if (LearnAlwaysFrom(proposal, profile) is not null)
            {
                choices.Insert(1, new WebUi.WebChoice(LearnAlwaysChoice, LearnAlwaysLabel(proposal.Kind)));
            }

            var web = _webUi.Asks.Open(new WebUi.WebAskSpec("learn", LearnAskTitle(proposal), choices,
                Body: LearnAskCaption(proposal), Detail: LearnAskDetail(proposal), DetailLabel: LearnAskRows[1]));
            var ask = new LearnAsk(proposal, profile, new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)) { Web = web };
            _ = web.Answered.ContinueWith(answered =>
            {
                if (!answered.IsCompletedSuccessfully || !ask.TryTake())
                {
                    return;
                }

                bool always = answered.Result.Choice == LearnAlwaysChoice;
                try
                {
                    if (always)
                    {
                        // Off the screen's task: into the learned line's own queue, ahead of it, never straight to the transcript.
                        _learnNotices.Enqueue(AllowAlways(proposal, profile));
                        SignalAlert();
                    }
                }
                finally
                {
                    ask.Answer.TrySetResult(always || answered.Result.Choice == "keep");   // a save that threw must not leave the reflection waiting
                }

                string said = web.Describe(answered.Result);
                DiagnosticLog.Info(WebUiCategory, WebUi.WebUiText.AnsweredLogLine(web.Spec.Title, said, web.Remote));
                _webUi.Notice(WebUi.WebUiText.AnsweredNotice(said));
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            // Answered either way, or withdrawn: the page's ask goes.
            _ = ask.Answer.Task.ContinueWith(_ => _webUi.Asks.Close(web), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            using var withdraw = cancellationToken.Register(() =>
            {
                if (ask.TryTake())
                {
                    ask.Answer.TrySetCanceled(cancellationToken);
                }
            });
            Interlocked.Increment(ref _learnAsksOpen);
            try
            {
                _learnAsks.Enqueue(ask);
                SignalAlert();
                return await ask.Answer.Task.ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref _learnAsksOpen);
            }
        };

    /// <summary>The page's id for the Always button.</summary>
    private const string LearnAlwaysChoice = "always";

    /// <summary>Whether <paramref name="profile"/>, a reflection's skills folder, is the loaded profile's: a profile switch leaves a waiting reflection its own.</summary>
    private bool IsLoadedProfile(string profile) => string.Equals(_settings.SkillsView.ProfileSkills, profile, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The mode an Always on <paramref name="proposal"/> would change, or null where it has nothing to change and is not offered: another
    /// profile's reflection, or a mode that no longer asks for the kind.
    /// </summary>
    private ReflectionConfirmScope? LearnAlwaysFrom(SkillProposal proposal, string profile) =>
        IsLoadedProfile(profile) && ReflectionConfirmMode.Resolve(_settings.Current) is var now && ReflectionConfirmMode.Asks(now, proposal.Kind) ? now : null;

    /// <summary>
    /// Always, from either side (2026-12-23, the user's ask): <paramref name="proposal"/>'s kind out of <c>Reflection › Confirm mode</c>, saved,
    /// and the notice to show. Called before the ask is answered, so the notice stands above <c>learned</c>. Thread-safe.
    /// </summary>
    private string AllowAlways(SkillProposal proposal, string profile)
    {
        var left = ReflectionConfirmMode.Without(ReflectionConfirmMode.Resolve(_settings.Current), proposal.Kind);
        bool saved = false;
        if (IsLoadedProfile(profile))
        {
            _settings.Update(d =>
            {
                // Asked again under the settings' own lock: a profile switch in between must not get this profile's answer.
                if (IsLoadedProfile(profile))
                {
                    d.ReflectionConfirmMode = ReflectionConfirmMode.Name(left);
                    saved = true;
                }
            });
        }

        return saved ? LearnAlwaysNotice(left) : LearnAlwaysOtherProfileNotice;
    }

    /// <summary>The ask's pane closed under the user because the reflection was cancelled meanwhile (2026-10-13, the code review). Pinned.</summary>
    public const string LearnAskWithdrawnNotice = "(" + LearnGlyph + "the reflection was canceled: nothing was written)";

    /// <summary>
    /// The loop top's turn for the asks (2026-10-12): each waiting one on the pane — its title, the summary as caption, Keep / Always allow …
    /// (2026-12-23, <see cref="LearnAlwaysFrom"/>) / View / Discard; View shows the proposal whole on the info pane and comes back; ESC is
    /// Discard. One the reflection withdrew meanwhile is skipped.
    /// </summary>
    private async Task AnswerLearnAsksAsync(CancellationToken cancellationToken)
    {
        while (_learnAsks.TryDequeue(out var ask))
        {
            if (ask.Answer.Task.IsCompleted)
            {
                continue;   // withdrawn: the reflection was cancelled while it waited
            }

            var answer = KeepAnswer.Discard;
            // The pane goes with the ask (2026-10-13, the code review): a reflection cancelled while it waits (a reconnect, Ctrl+L) closes it
            // and says nothing was written, rather than leave a Keep that would be dropped.
            using var withdrawn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = ask.Answer.Task.ContinueWith(static (_, state) =>
            {
                try
                {
                    ((CancellationTokenSource)state!).Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // answered here: the source is gone with the pane
                }
            }, withdrawn, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            try
            {
                // The one Keep · View · Discard pane (2026-12-13: shared with command_editor's ask), which closes itself on the way out.
                string? always = LearnAlwaysFrom(ask.Proposal, ask.Profile) is { } from
                    ? LearnAlwaysLabel(ask.Proposal.Kind) + "  " + Theme.DimMarkup(LearnAlwaysNote(from, ask.Proposal.Kind))
                    : null;
                answer = await KeepViewDiscardAsync(LearnAskTitle(ask.Proposal), LearnAskCaption(ask.Proposal), LearnAskDetail(ask.Proposal), withdrawn.Token, always).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Withdrawn while it was shown.
            }
            finally
            {
                // The pane's answer counts only when its claim wins (2026-10-14): the page may have answered first, its answer then set
                // by its own continuation.
                if (ask.Web is not { } web || web.TryClaim(WebUi.AskSource.Pc) || web.Winner == WebUi.AskSource.Pc)
                {
                    if (ask.TryTake())
                    {
                        try
                        {
                            if (answer == KeepAnswer.Always)
                            {
                                _transcript.Notice(AllowAlways(ask.Proposal, ask.Profile));
                            }
                        }
                        finally
                        {
                            ask.Answer.TrySetResult(answer != KeepAnswer.Discard);
                        }
                    }
                    else if (!cancellationToken.IsCancellationRequested)
                    {
                        _transcript.Notice(LearnAskWithdrawnNotice);   // the reflection's cancel had it first
                    }
                }
            }
        }
    }
}
