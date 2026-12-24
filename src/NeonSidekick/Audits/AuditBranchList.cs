using NeonSidekick.Git;
using NeonSidekick.Llm.Tools;
using NeonSidekick.UI;

namespace NeonSidekick.Audits;

/// <summary>
/// The local branches <c>/code audit branch </c> offers as its base (2026-12-23, the completion review's #29), <see cref="AuditCommitList"/>'s
/// sibling: each branch's name with its tip's subject as the note, the checked-out one left out (a branch is audited against another), read through
/// <paramref name="refs"/> and kept until the working folder or the branches' <paramref name="mark"/> changes (<see cref="GitAccess.BranchesMark"/>;
/// HEAD's tip alone until the review series' #3: a branch made, deleted or switched to at the same commit, or moved on elsewhere, went unseen).
/// Called only on the screen's task, so it holds no lock. No repository, an unborn HEAD or a git error: an empty list.
/// </summary>
public sealed class AuditBranchList(Func<string?> mark, Func<GitRefsReport> refs)
{
    private (string Folder, string Mark)? _key;
    private IReadOnlyList<CompletionItem> _items = [];

    /// <summary>The list for the working folder <paramref name="folder"/>: read again only when it or the branches changed.</summary>
    public IReadOnlyList<CompletionItem> For(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (mark() is not { } now)
        {
            _key = null;
            _items = [];
            return _items;
        }

        if (_key is { } kept && kept.Folder == folder && kept.Mark == now)
        {
            return _items;
        }

        var report = refs();
        _items = report.Outcome == GitOutcome.Ok
            ? [.. report.Local.Where(b => !b.Current).Select(b => new CompletionItem(b.Name, TextCells.Cut(UntrustedText.OneLine(b.Subject), AuditCommitList.NoteCells)))]
            : [];
        _key = (folder, now);
        return _items;
    }
}
