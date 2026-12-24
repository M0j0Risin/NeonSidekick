using NeonSidekick.Git;
using NeonSidekick.Llm.Tools;
using NeonSidekick.UI;

namespace NeonSidekick.Audits;

/// <summary>
/// The local branches <c>/code audit branch </c> offers as its base (2026-12-23, the completion review's #29), <see cref="AuditCommitList"/>'s
/// sibling: each branch's name with its tip's subject as the note, the checked-out one left out (a branch is audited against another), read through
/// <paramref name="refs"/> and kept until the working folder or HEAD's tip (<paramref name="tip"/>) changes. Called only on the screen's task, so it
/// holds no lock. No repository, an unborn HEAD or a git error: an empty list.
/// </summary>
public sealed class AuditBranchList(Func<string?> tip, Func<GitRefsReport> refs)
{
    private (string Folder, string Tip)? _key;
    private IReadOnlyList<CompletionItem> _items = [];

    /// <summary>The list for the working folder <paramref name="folder"/>: read again only when it or HEAD's tip changed.</summary>
    public IReadOnlyList<CompletionItem> For(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (tip() is not { } head)
        {
            _key = null;
            _items = [];
            return _items;
        }

        if (_key is { } kept && kept.Folder == folder && kept.Tip == head)
        {
            return _items;
        }

        var report = refs();
        _items = report.Outcome == GitOutcome.Ok
            ? [.. report.Local.Where(b => !b.Current).Select(b => new CompletionItem(b.Name, TextCells.Cut(UntrustedText.OneLine(b.Subject), AuditCommitList.NoteCells)))]
            : [];
        _key = (folder, head);
        return _items;
    }
}
