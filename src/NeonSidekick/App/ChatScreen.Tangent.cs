using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Plans;
using NeonSidekick.Sessions;

namespace NeonSidekick.App;

/// <summary>
/// <c>/tangent [&lt;name&gt;]</c> (2026-12-20, the user's ask and picks; feature idea #1 as <c>/fork</c>): the session on screen stays stored as it is and a
/// copy becomes the current one, so two directions can be tried from one point (<c>/rewind</c> after it for an earlier one). Nothing is sent to the
/// model and nothing on screen is redrawn: the context, pictures, pinned set, mark, plan mode, queue and a running <c>/cmd --bg</c> carry on.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// The copy made and gone on in, in this order: the original's history saved as it stands (its checkpoint stamps and Claude ids in it); the stamps
    /// taken off the messages in memory, so <c>/undo</c> and <c>/rewind files</c> in the copy never reach the original's turns (a rewind or a purge of
    /// either can't damage the other's); the copy's row written with no Claude ids; then the switch. A copy that fails puts the stamps back and changes
    /// nothing.
    /// </summary>
    private void StartTangent(string args)
    {
        if (TangentRefusal() is { } refusal)
        {
            _transcript.Error(refusal);
            return;
        }

        long original = _sessionId!.Value;
        string title = TangentTitle(args, _sessionTitle?.Title ?? SessionText.Untitled, _sessions.List(0).Select(s => s.Title));
        SaveSessionHistory();
        var stamps = TakeCheckpointStamps(_session.History.Messages);
        var plans = MovePlansForTangent();
        long? copy = _sessions.CopySession(original, title, SessionHistoryJson(_session.History.Messages, claudeSessionId: null, claudeServerSessionId: null, advisorSessions: null));
        if (copy is not { } id)
        {
            PutCheckpointStampsBack(stamps);
            PutPlansBack(plans);
            _transcript.Error(TangentText.FailedError);
            return;
        }

        // Both conversations would write to one Claude thread otherwise: the next turn starts its own, the advisors' threads kept with new ids.
        _sessionId = id;
        RefreshSessionTitle();
        _claudeSessionId = null;
        _claudeServerSessionId = null;
        _advisorThreads.RestoreSessions(null);
        _advisorHost.Reset();
        ForgetAllows();   // an allow given in the original is not the copy's, as a restore has it
        _mcp.ResetPictures(_session.History.Messages);   // which ForgetAllows zeroes, as a restore does
        _private.Reset();   // the original's typed lines and pictures are not the copy's to delete if it goes private
        _transcript.Notice(TangentText.StartedNotice(id, _sessionTitle?.Title ?? title, original));
        if (plans.Lost)
        {
            _transcript.Warning(TangentText.PlanNotCopiedWarning);
        }

        DiagnosticLog.Info(SessionsCategory, $"Went on a tangent: session {original} copied to {id}.");
    }

    /// <summary>What <see cref="MovePlansForTangent"/> changed, to put back when the copy fails: the plan's path and revision, the plan being carried out and its path, the files made.</summary>
    private sealed record TangentPlans(string? PlanPath, int PlanRevision, StoredPlan? Executing, string? ExecutingPath, List<string> Copies, bool Lost);

    /// <summary>
    /// The plan files the copy goes on in (2026-12-20, the review series' #2: both sessions saved over one file, and a Ralph log or a done mark in one
    /// reached the other): the plan mode's file and the plan being carried out each copied (<see cref="PlanFiles.CopyForTangent"/>, one copy when they
    /// are the same file) and pointed at, before the copy's row is written, so the row stores the new paths; the original's row was saved first and keeps
    /// the old. A file that can't be copied is let go in the copy (plan mode stays on and saves a new file next time; the plan being carried out ends).
    /// </summary>
    private TangentPlans MovePlansForTangent()
    {
        var plans = new TangentPlans(_plan.Path, _plan.Revision, _executingPlan, _executingPlan?.Path, [], false);
        bool lost = false;
        string? CopyOf(string from)
        {
            if (PlanFiles.CopyForTangent(_files, from, _time) is { } to)
            {
                plans.Copies.Add(to);
                return to;
            }

            DiagnosticLog.Warn(SessionsCategory, $"The plan file {from} couldn't be copied for the tangent.");
            lost = true;
            return null;
        }

        string? plan = null;
        if (plans.PlanPath is { } planPath)
        {
            plan = CopyOf(planPath);
            _plan.MoveTo(plan);
        }

        if (plans.ExecutingPath is { } executingPath)
        {
            string? moved = string.Equals(executingPath, plans.PlanPath, StringComparison.Ordinal) ? plan : CopyOf(executingPath);
            if (moved is null)
            {
                _executingPlan = null;
            }
            else
            {
                plans.Executing!.Path = moved;
            }
        }

        return plans with { Lost = lost };
    }

    /// <summary>The copy failed: the plan paths as they were, the copied files taken away again.</summary>
    private void PutPlansBack(TangentPlans plans)
    {
        if (plans.PlanPath is not null)
        {
            _plan.MoveTo(plans.PlanPath, plans.PlanRevision);
        }

        if (plans.Executing is { } executing)
        {
            executing.Path = plans.ExecutingPath;
            _executingPlan = executing;
        }

        foreach (string copy in plans.Copies)
        {
            PlanFiles.DeleteCopy(_files, copy);
        }
    }

    /// <summary>Why <c>/tangent</c> can't run now, or null: no stored session, a private one, logging off, a loop holding the session.</summary>
    private string? TangentRefusal() =>
        _private.IsPrivate ? TangentText.PrivateError
        : !SavesSession(_effective()) ? TangentText.LoggingOffError
        : _sessionId is null ? TangentText.NothingYetError
        : WebLoopRunning ? TangentText.BusyError
        : null;

    /// <summary>
    /// The copy's name: a typed one as <c>/rename</c> takes it; else <paramref name="current"/> with <see cref="TangentText.Ending"/>, the first number no
    /// session has, the title cut first so the ending always shows in <see cref="SessionText.MaxTitleChars"/>. A tangent of a tangent counts on rather
    /// than nesting. Pure.
    /// </summary>
    internal static string TangentTitle(string args, string current, IEnumerable<string> taken)
    {
        if (args.Trim().Length > 0)
        {
            return SessionText.FirstLineTitle(args);
        }

        string stem = current;
        if (stem.EndsWith(')') && stem.LastIndexOf(" (tangent", StringComparison.Ordinal) is int at and >= 0
            && (stem[at..] == TangentText.Ending(1) || int.TryParse(stem[(at + TangentText.Ending(1).Length - 1)..^1].Trim(), out _)))
        {
            stem = stem[..at];
        }

        var used = new HashSet<string>(taken, StringComparer.Ordinal);
        for (int n = 1; ; n++)
        {
            string ending = TangentText.Ending(n);
            string name = SessionText.Cut(stem, SessionText.MaxTitleChars - ending.Length) + ending;
            if (!used.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>Every checkpoint stamp taken off <paramref name="messages"/> (a turn's, and a compact's list), each kept to be put back.</summary>
    private static List<(ChatMessage Message, string? Turn, IReadOnlyList<string> List)> TakeCheckpointStamps(IReadOnlyList<ChatMessage> messages)
    {
        var taken = new List<(ChatMessage, string?, IReadOnlyList<string>)>();
        foreach (var message in messages)
        {
            string? turn = ConversationHistory.TurnCheckpoint(message);
            var list = ConversationHistory.CheckpointList(message);
            if (turn is null && list.Count == 0)
            {
                continue;
            }

            taken.Add((message, turn, [.. list]));
            ConversationHistory.SetTurnCheckpoint(message, null);
            ConversationHistory.SetCheckpointList(message, null);
        }

        return taken;
    }

    private static void PutCheckpointStampsBack(List<(ChatMessage Message, string? Turn, IReadOnlyList<string> List)> stamps)
    {
        foreach (var (message, turn, list) in stamps)
        {
            ConversationHistory.SetTurnCheckpoint(message, turn);
            ConversationHistory.SetCheckpointList(message, list);
        }
    }
}
