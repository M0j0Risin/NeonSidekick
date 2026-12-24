using LibGit2Sharp;
using NeonSidekick.Audits;
using NeonSidekick.Git;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/code audit branch </c>'s list (2026-12-23, the review series' #3): the local branches but the checked-out one, read once and again whenever
/// a branch is made, deleted, moved or switched to, HEAD's commit the same or not; empty without a repository or on an unborn HEAD.
/// </summary>
public sealed class AuditBranchListTests : IDisposable
{
    private readonly AuditSandbox _box = new();
    private int _reads;

    public void Dispose() => _box.Dispose();

    private AuditBranchList List() => new(() => _box.Git.BranchesMark(""), () =>
    {
        _reads++;
        return _box.Git.Refs("");
    });

    private IEnumerable<string> Names(AuditBranchList list) => list.For(_box.Root).Select(i => i.Text);

    private void InRepo(Action<Repository> act)
    {
        using var repo = new Repository(_box.Root);
        act(repo);
    }

    [Fact]
    public void TheList_SeesABranchMade_SwitchedTo_Advanced_AndDeleted_AtTheSameHead()
    {
        GitAccessTests.Init(_box.Root);
        GitAccessTests.CommitFile(_box.Root, "a.cs", "a", "first");
        string second = GitAccessTests.CommitFile(_box.Root, "b.cs", "b", "second");
        var list = List();
        Assert.Empty(Names(list));   // main alone, checked out

        InRepo(r => r.CreateBranch("feature/x", "HEAD~1"));
        Assert.Equal(["feature/x"], Names(list));
        Assert.Equal("first", list.For(_box.Root)[0].Note);

        InRepo(r => r.Refs.UpdateTarget(r.Refs["refs/heads/feature/x"], r.Head.Tip.Id));   // moved on while main is checked out
        Assert.Equal("second", list.For(_box.Root)[0].Note);

        InRepo(r => r.Refs.UpdateTarget("HEAD", "refs/heads/feature/x"));   // switched to, at main's own commit
        Assert.Equal(["main"], Names(list));

        InRepo(r => r.Refs.UpdateTarget("HEAD", second));   // detached there: neither is checked out
        Assert.Equal(["feature/x", "main"], Names(list));

        InRepo(r => r.Branches.Remove("feature/x"));
        Assert.Equal(["main"], Names(list));
    }

    [Fact]
    public void AnUnchangedRepository_IsReadOnce_AndATagIsNoChange()
    {
        GitAccessTests.Init(_box.Root);
        GitAccessTests.CommitFile(_box.Root, "a.cs", "a", "first");
        InRepo(r => r.CreateBranch("feature"));
        var list = List();
        Assert.Equal(["feature"], Names(list));
        InRepo(r => r.ApplyTag("v1"));
        Assert.Equal(["feature"], Names(list));
        Assert.Equal(1, _reads);
        list.For(_box.Root + "-elsewhere");
        Assert.Equal(2, _reads);
    }

    [Fact]
    public void NoRepository_OrAnUnbornHead_IsAnEmptyList_NeverRead()
    {
        Assert.Empty(Names(List()));
        GitAccessTests.Init(_box.Root);
        GitAccessTests.CommitFile(_box.Root, "a.cs", "a", "first");
        GitAccessTests.StartOrphan(_box.Root, "fresh");
        Assert.Empty(Names(List()));
        Assert.Equal(0, _reads);
    }
}
