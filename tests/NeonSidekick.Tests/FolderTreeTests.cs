using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

public class FolderTreeTests
{
    private static readonly string C = FakeFolders.RootPath;
    private static readonly string D = FakeFolders.SecondRootPath;

    private static string P(params string[] parts) => Path.Combine(parts);

    /// <summary>C:\ with Users (alice, bob) and Windows (System32), D:\ with Repo; alice holds .neonsidekick, which only a source that shows hidden folders lists.</summary>
    private static FakeFolders Disks(bool hidden = false)
    {
        var folders = new FakeFolders()
            .Root(C).Root(D)
            .Add(C, "Users", "Windows")
            .Add(P(C, "Users"), "alice", "bob")
            .Add(P(C, "Windows"), "System32")
            .Add(D, "Repo");
        if (hidden)
        {
            folders.Add(P(C, "Users", "alice"), ".neonsidekick");
        }
        else
        {
            // Exists, but never listed: the profile's home under the default mode.
            folders.Add(P(C, "Users", "alice", ".neonsidekick"));
        }

        return folders;
    }

    private static string[] Names(FolderTree tree) => tree.Visible.Select(n => n.Name).ToArray();

    /// <summary>The bare roots: two drives on Windows, the one <c>/</c> elsewhere.</summary>
    private static string[] Roots => OperatingSystem.IsWindows() ? [C, D] : [C];

    /// <summary>A tree made <c>withFiles</c> (2026-10-09, <c>/browse</c>): each folder's files after its subfolders, at its depth, leaves that never expand; a picker's tree over the same source lists none.</summary>
    [Fact]
    public void WithFiles_ListsTheFilesAfterTheFolders_AsLeaves_AndAPickerListsNone()
    {
        var folders = new FakeFolders().Root(C).Add(C, "docs", "src").AddFiles(C, "a.txt", "b.md").AddFiles(P(C, "docs"), "c.md");
        var tree = new FolderTree(folders, withFiles: true);

        Assert.True(tree.Expand(0));
        Assert.Equal([C, "docs", "src", "a.txt", "b.md"], Names(tree));
        Assert.Equal([false, false, false, true, true], tree.Visible.Select(n => n.IsFile).ToArray());
        Assert.All(tree.Visible.Skip(1), n => Assert.Equal(1, n.Depth));
        Assert.Equal(P(C, "a.txt"), tree.Visible[3].Path);

        // A file is a leaf: no read, no expand, its own glyph.
        int reads = folders.Reads;
        Assert.True(tree.Visible[3].IsLeaf);
        Assert.False(tree.Expand(3));
        Assert.False(tree.Toggle(3));
        Assert.Equal(reads, folders.Reads);
        Assert.Equal(FolderText.FileGlyph, FolderText.Glyph(tree.Visible[3]));

        // A folder holding only files opens on them.
        Assert.True(tree.Expand(1));
        Assert.Equal([C, "docs", "c.md", "src", "a.txt", "b.md"], Names(tree));
        Assert.Equal(2, tree.Visible[2].Depth);

        // ExpandTo stops at the folder above a file named on the way.
        var again = new FolderTree(folders, withFiles: true);
        Assert.Equal(0, again.ExpandTo(P(C, "a.txt", "x")));

        var picker = new FolderTree(folders);
        picker.Expand(0);
        Assert.Equal([C, "docs", "src"], Names(picker));
    }

    [Fact]
    public void Opens_OnTheRootsAlone_EachAtDepthZero_NothingRead()
    {
        var folders = Disks();
        var tree = new FolderTree(folders);

        Assert.Equal(Roots, Names(tree));
        Assert.All(tree.Visible, n => Assert.Equal(0, n.Depth));
        Assert.All(tree.Visible, n => Assert.False(n.Expanded));
        Assert.All(tree.Visible, n => Assert.Null(n.Children));
        Assert.Equal(0, folders.Reads);
        Assert.Equal(C, tree.Visible[0].Path);
    }

    [Fact]
    public void Expand_ReadsTheChildrenOnce_ListsThemUnderTheNode_AndCollapseKeepsThem()
    {
        var folders = Disks();
        var tree = new FolderTree(folders);

        Assert.True(tree.Expand(0));
        Assert.True(tree.Visible[0].Expanded);
        Assert.Equal(["Users", "Windows"], tree.Visible.Skip(1).Take(2).Select(n => n.Name));
        Assert.Equal(1, tree.Visible[1].Depth);
        Assert.Equal(P(C, "Users"), tree.Visible[1].Path);
        Assert.Equal(1, folders.Reads);

        Assert.True(tree.Expand(1));                  // Users
        Assert.Equal(["alice", "bob"], tree.Visible.Skip(2).Take(2).Select(n => n.Name));
        Assert.Equal(2, tree.Visible[2].Depth);
        Assert.Equal("Windows", tree.Visible[4].Name);

        tree.Collapse(1);
        Assert.Equal(["Users", "Windows"], tree.Visible.Skip(1).Take(2).Select(n => n.Name));
        Assert.False(tree.Visible[1].Expanded);
        Assert.NotNull(tree.Visible[1].Children);     // kept
        Assert.True(tree.Expand(1));
        Assert.Equal(2, folders.Reads);               // not read again
        Assert.True(tree.Expand(1));                  // already open: nothing changes
        Assert.Equal(2, folders.Reads);
    }

    [Fact]
    public void Expand_AnEmptyFolder_IsALeaf_NeverOpen()
    {
        var tree = new FolderTree(Disks());
        tree.Expand(0);
        tree.Expand(1);                               // Users
        int bob = 3;
        Assert.Equal("bob", tree.Visible[bob].Name);

        Assert.False(tree.Expand(bob));
        Assert.False(tree.Visible[bob].Expanded);
        Assert.True(tree.Visible[bob].IsLeaf);
        Assert.Equal(FolderText.LeafGlyph, FolderText.Glyph(tree.Visible[bob]));
        Assert.False(tree.Toggle(bob));
    }

    [Fact]
    public void Expand_ADeniedFolder_MarksIt_AndStaysClosed()
    {
        var folders = Disks().Deny(P(C, "Windows"));
        var tree = new FolderTree(folders);
        tree.Expand(0);
        int windows = 2;
        Assert.Equal("Windows", tree.Visible[windows].Name);
        Assert.False(tree.Visible[windows].Denied);

        Assert.False(tree.Expand(windows));
        Assert.True(tree.Visible[windows].Denied);
        Assert.True(tree.Visible[windows].IsLeaf);
        Assert.False(tree.Visible[windows].Expanded);
        Assert.Null(tree.Visible[windows].Children);
        int reads = folders.Reads;
        Assert.False(tree.Expand(windows));           // not tried again
        Assert.Equal(reads, folders.Reads);
    }

    [Fact]
    public void Toggle_OpensThenCloses()
    {
        var tree = new FolderTree(Disks());

        Assert.True(tree.Toggle(0));
        Assert.True(tree.Visible[0].Expanded);
        Assert.Equal(FolderText.ExpandedGlyph, FolderText.Glyph(tree.Visible[0]));
        Assert.False(tree.Toggle(0));
        Assert.False(tree.Visible[0].Expanded);
        Assert.Equal(FolderText.CollapsedGlyph, FolderText.Glyph(tree.Visible[0]));
        Assert.False(tree.Toggle(99));
    }

    [Fact]
    public void ExpandTo_OpensEveryFolderAbove_AndAnswersTheRow()
    {
        var folders = Disks();
        var tree = new FolderTree(folders);

        int row = tree.ExpandTo(P(C, "Users", "bob"));

        Assert.Equal(3, row);
        Assert.Equal(P(C, "Users", "bob"), tree.Visible[row].Path);
        Assert.True(tree.Visible[0].Expanded);
        Assert.True(tree.Visible[1].Expanded);
        Assert.False(tree.Visible[row].Expanded);     // the target itself stays closed
        Assert.Equal(["Users", "alice", "bob", "Windows"], Names(tree).Skip(1).Take(4));
        Assert.Equal(2, folders.Reads);
        Assert.Equal(-1, tree.ParentOf(0));
        Assert.Equal(1, tree.ParentOf(row));
        Assert.Equal(0, tree.ParentOf(1));
    }

    [Fact]
    public void ExpandTo_AFolderTheSourceHides_AddsItToItsParentsList_WhenItExists()
    {
        var tree = new FolderTree(Disks());

        int row = tree.ExpandTo(P(C, "Users", "alice", ".neonsidekick"));

        Assert.Equal(P(C, "Users", "alice", ".neonsidekick"), tree.Visible[row].Path);
        Assert.Equal(".neonsidekick", tree.Visible[row].Name);
        Assert.Equal(3, tree.Visible[row].Depth);
        Assert.Equal("alice", tree.Visible[tree.ParentOf(row)].Name);
        Assert.True(tree.Visible[tree.ParentOf(row)].Expanded);
    }

    [Fact]
    public void ExpandTo_StopsAtTheDeepestFolderFound_OrTheFirstRootForAnUnknownDrive()
    {
        var tree = new FolderTree(Disks());

        int row = tree.ExpandTo(P(C, "Users", "carol", "docs"));
        Assert.Equal(P(C, "Users"), tree.Visible[row].Path);
        Assert.False(tree.Visible[row].Expanded);     // the deepest found, closed like a target
        Assert.True(tree.Visible[0].Expanded);

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(0, tree.ExpandTo(@"Z:\nowhere"));
        }

        Assert.Equal(0, new FolderTree(new FakeFolders()).ExpandTo(C));
    }

    [Fact]
    public void CollapseAll_ClosesEverything_AndAnswersTheRootTheCursorWasUnder()
    {
        var tree = new FolderTree(Disks());
        tree.ExpandTo(P(C, "Users", "bob"));
        int last = tree.Visible.Count - 1;
        if (OperatingSystem.IsWindows())
        {
            tree.Expand(last);                        // D:\ open too
            Assert.Equal("Repo", tree.Visible[^1].Name);
        }

        int root = tree.CollapseAll(3);               // bob's row

        Assert.Equal(0, root);
        Assert.Equal(Roots, Names(tree));
        Assert.All(tree.Visible, n => Assert.False(n.Expanded));
        Assert.NotNull(tree.Visible[0].Children);     // kept: the next expand is free
        if (OperatingSystem.IsWindows())
        {
            tree.Expand(1);
            Assert.Equal(1, tree.CollapseAll(2));      // Repo's row: D:\
        }

        Assert.Equal(0, tree.CollapseAll(-1));
    }

    [Fact]
    public void JumpFrom_FindsTheNextNameStartingWithTheLetter_Wrapping_CaseFolded()
    {
        var tree = new FolderTree(Disks());
        tree.ExpandTo(P(C, "Users", "bob"));         // C:\, Users, alice, bob, Windows[, D:\]

        Assert.Equal(4, tree.JumpFrom(0, 'w'));
        Assert.Equal(2, tree.JumpFrom(4, 'A'));       // wraps
        Assert.Equal(3, tree.JumpFrom(2, 'b'));
        Assert.Equal(-1, tree.JumpFrom(1, 'u'));      // the only match is the row itself: never
        Assert.Equal(-1, tree.JumpFrom(0, 'z'));
        Assert.Equal(-1, new FolderTree(new FakeFolders()).JumpFrom(0, 'c'));
    }

    [Fact]
    public void RowMarkup_IndentsByDepth_WithTheGlyph_DimForADenied()
    {
        var tree = new FolderTree(Disks().Deny(P(C, "Windows")));
        tree.ExpandTo(P(C, "Users", "bob"));
        tree.Expand(4);                               // Windows: refused

        Assert.Equal(FolderText.ExpandedGlyph + " " + Markup.Escape(C), FolderText.RowMarkup(tree.Visible[0]));
        Assert.Equal("  " + FolderText.ExpandedGlyph + " Users", FolderText.RowMarkup(tree.Visible[1]));
        Assert.Equal("    " + FolderText.CollapsedGlyph + " alice", FolderText.RowMarkup(tree.Visible[2]));
        Assert.Equal(Theme.DimMarkup("  " + FolderText.LeafGlyph + " Windows"), FolderText.RowMarkup(tree.Visible[4]));
        Assert.Equal(4, FolderText.NameColumn(0));
        Assert.Equal(8, FolderText.NameColumn(2));
    }

    /// <summary>A shortcut (later on 2026-09-21): a named root ahead of the drives, its folder read like any other; the path under it opens there, not under the drive, and only at a separator (files2 is not under files).</summary>
    [WindowsFact]
    public void AShortcut_HeadsTheTree_AndThePathUnderIt_OpensThere()
    {
        string files = P(C, "Users", "alice", ".neonsidekick", "profiles", "default", "files");
        var folders = Disks(hidden: true)
            .Add(P(C, "Users", "alice", ".neonsidekick"), "profiles")
            .Add(P(C, "Users", "alice", ".neonsidekick", "profiles"), "default")
            .Add(P(C, "Users", "alice", ".neonsidekick", "profiles", "default"), "files", "files2")
            .Add(files, "docs")
            .Add(files + "2", "other");
        var tree = new FolderTree(folders, [new FolderShortcut("profile", files, FolderText.ShortcutGlyph)]);

        Assert.Equal(["profile", .. Roots], Names(tree));
        Assert.True(tree.Visible[0].IsShortcut);
        Assert.False(tree.Visible[1].IsShortcut);
        Assert.Equal(files, tree.Visible[0].Path);
        Assert.Equal(FolderText.CollapsedGlyph + " " + FolderText.ShortcutGlyph + " profile", FolderText.RowMarkup(tree.Visible[0]));

        Assert.Equal(0, tree.ExpandTo(files));
        Assert.False(tree.Visible[0].Expanded);
        Assert.Equal(1, tree.ExpandTo(P(files, "docs")));
        Assert.Equal(["profile", "docs", .. Roots], Names(tree));
        Assert.Equal(1, tree.Visible[1].Depth);
        Assert.Equal(0, tree.ParentOf(1));
        Assert.Equal(0, tree.RootOf(1));

        // files2 lives beside the shortcut's folder: it opens under the drive, the shortcut left as it was.
        int other = tree.ExpandTo(P(files + "2", "other"));
        Assert.Equal("other", tree.Visible[other].Name);
        Assert.Equal(7, tree.Visible[other].Depth);   // C:\, Users, alice, .neonsidekick, profiles, default, files2, other
        Assert.Equal(C, tree.Visible[tree.RootOf(other)].Path);
        Assert.Equal(["profile", "docs"], Names(tree).Take(2));

        Assert.Equal(1, tree.CollapseAll(other));   // the drive's row is 1 with the shortcut ahead of it
        Assert.Equal(["profile", .. Roots], Names(tree));
        Assert.Equal(0, tree.JumpFrom(2, 'p'));
    }

    /// <summary>The Unix twin of <see cref="AShortcut_HeadsTheTree_AndThePathUnderIt_OpensThere"/> (2026-10-06, the macOS build): one root off Windows.</summary>
    [UnixFact]
    public void AShortcut_HeadsTheTree_AndThePathUnderIt_OpensThere_Unix()
    {
        string files = P(C, "Users", "alice", ".neonsidekick", "profiles", "default", "files");
        var folders = Disks(hidden: true)
            .Add(P(C, "Users", "alice", ".neonsidekick"), "profiles")
            .Add(P(C, "Users", "alice", ".neonsidekick", "profiles"), "default")
            .Add(P(C, "Users", "alice", ".neonsidekick", "profiles", "default"), "files", "files2")
            .Add(files, "docs")
            .Add(files + "2", "other");
        var tree = new FolderTree(folders, [new FolderShortcut("profile", files, FolderText.ShortcutGlyph)]);

        Assert.Equal(["profile", .. Roots], Names(tree));
        Assert.True(tree.Visible[0].IsShortcut);
        Assert.False(tree.Visible[1].IsShortcut);
        Assert.Equal(files, tree.Visible[0].Path);
        Assert.Equal(FolderText.CollapsedGlyph + " " + FolderText.ShortcutGlyph + " profile", FolderText.RowMarkup(tree.Visible[0]));

        Assert.Equal(0, tree.ExpandTo(files));
        Assert.False(tree.Visible[0].Expanded);
        Assert.Equal(1, tree.ExpandTo(P(files, "docs")));
        Assert.Equal(["profile", "docs", .. Roots], Names(tree));
        Assert.Equal(1, tree.Visible[1].Depth);
        Assert.Equal(0, tree.ParentOf(1));
        Assert.Equal(0, tree.RootOf(1));

        // files2 lives beside the shortcut's folder: it opens under the drive, the shortcut left as it was.
        int other = tree.ExpandTo(P(files + "2", "other"));
        Assert.Equal("other", tree.Visible[other].Name);
        Assert.Equal(7, tree.Visible[other].Depth);   // C:\, Users, alice, .neonsidekick, profiles, default, files2, other
        Assert.Equal(C, tree.Visible[tree.RootOf(other)].Path);
        Assert.Equal(["profile", "docs"], Names(tree).Take(2));

        Assert.Equal(1, tree.CollapseAll(other));   // the drive's row is 1 with the shortcut ahead of it
        Assert.Equal(["profile", .. Roots], Names(tree));
        Assert.Equal(0, tree.JumpFrom(1, 'p'));   // one root off Windows: it is row 1
    }

    /// <summary>
    /// Two shortcuts (2026-09-24): profile then images (splash until 2026-10-10, when the splash folder moved under images as
    /// splash), each behind its own glyph; a path in images opens under the images row, not under the drive.
    /// </summary>
    [Fact]
    public void TwoShortcuts_EachDrawItsOwnGlyph_AndThePathUnderTheSecond_OpensThere()
    {
        string profileDir = P(C, "Users", "alice", ".neonsidekick", "profiles", "default");
        string files = P(profileDir, "files");
        string images = P(profileDir, "images");
        var folders = Disks(hidden: true)
            .Add(P(C, "Users", "alice", ".neonsidekick"), "profiles")
            .Add(P(C, "Users", "alice", ".neonsidekick", "profiles"), "default")
            .Add(profileDir, "files", "images")
            .Add(images, "splash");
        var tree = new FolderTree(folders,
            [new FolderShortcut(FolderText.ProfileLabel, files, FolderText.ShortcutGlyph), new FolderShortcut(FolderText.ImagesLabel, images, FolderText.ImagesGlyph)]);

        Assert.Equal(["profile", "images", .. Roots], Names(tree));
        Assert.Equal(FolderText.CollapsedGlyph + " ⌂ profile", FolderText.RowMarkup(tree.Visible[0]));
        Assert.Equal(FolderText.CollapsedGlyph + " ▣ images", FolderText.RowMarkup(tree.Visible[1]));
        Assert.Null(tree.Visible[2].ShortcutGlyph);

        Assert.Equal(2, tree.ExpandTo(P(images, "splash")));
        Assert.Equal(["profile", "images", "splash", .. Roots], Names(tree));
        Assert.Equal(1, tree.RootOf(2));
    }

    [Fact]
    public void Words_ArePinned()
    {
        Assert.Equal('-', FolderText.CollapseAllKey);
        Assert.Equal("📂 Working directory kept.", FolderText.KeptNotice);
        Assert.Equal("Cannot read X.", FolderText.DeniedNotice("X"));
        Assert.Equal(Theme.DimMarkup(@"C:\x [y]"), FolderText.PathMarkup(@"C:\x [y]"));
    }

    /// <summary>
    /// <c>/browse &lt;file&gt;</c> (2026-11-01): <c>selectFile</c> answers a listed file's row, its folder expanded, in a folder loaded
    /// on the way too; a file the folder doesn't list (hidden) answers the folder's row. Without it, the folder's row as before.
    /// </summary>
    [Fact]
    public void ExpandTo_SelectFile_AnswersTheFilesRow_OrItsFoldersForAHiddenOne()
    {
        var folders = new FakeFolders().Root(C).Add(C, "docs", "src").AddFiles(C, "a.txt").AddFiles(P(C, "src"), "Foo.cs");

        var tree = new FolderTree(folders, withFiles: true);
        int row = tree.ExpandTo(P(C, "src", "Foo.cs"), selectFile: true);
        Assert.Equal(P(C, "src", "Foo.cs"), tree.Visible[row].Path);
        Assert.True(tree.Visible[row].IsFile);
        Assert.True(tree.Visible[tree.ParentOf(row)].Expanded);

        var top = new FolderTree(folders, withFiles: true);
        Assert.Equal(P(C, "a.txt"), top.Visible[top.ExpandTo(P(C, "a.txt"), selectFile: true)].Path);

        var hidden = new FolderTree(folders, withFiles: true);
        Assert.Equal(P(C, "src"), hidden.Visible[hidden.ExpandTo(P(C, "src", ".env"), selectFile: true)].Path);

        var folderOnly = new FolderTree(folders, withFiles: true);
        Assert.Equal(P(C, "src"), folderOnly.Visible[folderOnly.ExpandTo(P(C, "src", "Foo.cs"))].Path);
    }

    /// <summary>⊞ expand all (2026-12-05, <c>/tree</c>): every folder opened under a cap it doesn't reach, the cursor's node kept, nothing stopped.</summary>
    [Fact]
    public void ExpandAll_OpensEveryFolder_KeepsTheCursorsNode()
    {
        var folders = new FakeFolders().Root(C).Add(C, "docs", "src").Add(P(C, "src"), "App").AddFiles(P(C, "src", "App"), "a.cs").AddFiles(C, "r.md");
        var tree = new FolderTree(folders, withFiles: true);
        tree.Expand(0);
        int src = tree.Visible.ToList().FindIndex(n => n.Name == "src");

        var (row, stopped) = tree.ExpandAll(src, 500);

        Assert.False(stopped);
        Assert.Equal([C, "docs", "src", "App", "a.cs", "r.md"], Names(tree));
        Assert.Equal("src", tree.Visible[row].Name);
    }

    /// <summary>⊞ at the cap: the walk stops between folders, says so, and leaves the rest closed.</summary>
    [Fact]
    public void ExpandAll_StopsAtTheCap_AndSaysSo()
    {
        var folders = new FakeFolders().Root(C).Add(C, "a", "b", "c").Add(P(C, "a"), "a1", "a2").Add(P(C, "b"), "b1").Add(P(C, "c"), "c1");
        var tree = new FolderTree(folders, withFiles: true);

        var (row, stopped) = tree.ExpandAll(0, 5);

        Assert.True(stopped);
        Assert.Equal(0, row);
        // a's two rows would make 6: it stays closed (2026-12-06, review #16: it ran a folder's worth past), and the walk goes on (2026-12-07,
        // review #12): b opens to 5 rows, then the cap stops it at b1, c left closed.
        Assert.Equal([C, "a", "b", "b1", "c"], Names(tree));
    }

    /// <summary>
    /// Reaching the cap with only empty folders left closes nothing (2026-12-08, review fix #71): the walk goes on opening nothing more, and the note
    /// shows only for a closed folder with entries.
    /// </summary>
    [Fact]
    public void ExpandAll_AtTheCap_EmptyFoldersLeftAreNoStop()
    {
        var folders = new FakeFolders().Root(C).Add(C, "a", "e1", "e2").Add(P(C, "a"), "a1");
        var tree = new FolderTree(folders, withFiles: true);

        var (_, stopped) = tree.ExpandAll(0, 5);

        Assert.False(stopped);
        Assert.Equal([C, "a", "a1", "e1", "e2"], Names(tree));

        var more = new FakeFolders().Root(C).Add(C, "a", "e1", "full").Add(P(C, "a"), "a1").AddFiles(P(C, "full"), "x.md");
        var second = new FolderTree(more, withFiles: true);
        Assert.True(second.ExpandAll(0, 5).Stopped);   // full's file never fits: left closed, said
        Assert.Equal([C, "a", "a1", "e1", "full"], Names(second));
    }

    /// <summary>A big folder first stays closed, and the folders after it still open (2026-12-07, review #12); the note still shows.</summary>
    [Fact]
    public void ExpandAll_ABigFolderFirst_StillOpensTheOnesAfterIt()
    {
        var big = Enumerable.Range(0, 2_000).Select(i => "f" + i + ".txt").ToArray();
        var folders = new FakeFolders().Root(C).Add(C, ".cache", "src").AddFiles(P(C, ".cache"), big).AddFiles(P(C, "src"), "a.cs");
        var tree = new FolderTree(folders, withFiles: true);

        var (_, stopped) = tree.ExpandAll(0, 500);

        Assert.True(stopped);
        Assert.Equal([C, ".cache", "src", "a.cs"], Names(tree));
    }

    /// <summary>One big folder never runs the walk past the cap (2026-12-06, review #16), and a collapse's kept flags are counted.</summary>
    [Fact]
    public void ExpandAll_ABigFolder_StaysClosed_AndTheCountMatchesAfterACollapse()
    {
        var big = Enumerable.Range(0, 2_000).Select(i => "f" + i + ".txt").ToArray();
        var folders = new FakeFolders().Root(C).Add(C, "small", "big").AddFiles(P(C, "small"), "x.md").AddFiles(P(C, "big"), big);
        var tree = new FolderTree(folders, withFiles: true);

        var (_, stopped) = tree.ExpandAll(0, 500);

        Assert.True(stopped);
        Assert.True(tree.Visible.Count <= 500, tree.Visible.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(tree.Visible, n => n.Name == "f0.txt");

        // small opened, then its parent closed and opened again by the walk: its kept rows counted, never past the cap.
        tree.Collapse(0);
        var (_, again) = tree.ExpandAll(0, 4);
        Assert.True(again);
        Assert.Equal([C, "small", "x.md", "big"], Names(tree));
        Assert.False(tree.Visible[3].Expanded);   // big stays closed
    }

    /// <summary>
    /// A row taken out (2026-12-05, Del in the tree pane): a file stays gone after its folder closes and opens (nothing read again), an opened
    /// folder's rows go with it, a folder left empty draws as a leaf, and a root is left alone.
    /// </summary>
    [Fact]
    public void Remove_TakesTheRowOut_ItsSubtreeWithIt_AndAnEmptiedFolderIsALeaf()
    {
        var folders = new FakeFolders().Root(C).Add(C, "docs", "src").Add(P(C, "src"), "App").AddFiles(P(C, "docs"), "only.md").AddFiles(C, "a.txt", "b.txt");
        var tree = new FolderTree(folders, withFiles: true);
        tree.ExpandAll(0, 500);
        Assert.Equal([C, "docs", "only.md", "src", "App", "a.txt", "b.txt"], Names(tree));
        int reads = folders.Reads;

        int after = tree.Remove(5);                     // a.txt: the cursor onto b.txt, now row 5
        Assert.Equal(5, after);
        Assert.Equal("b.txt", tree.Visible[after].Name);
        tree.Collapse(0);
        tree.Expand(0);
        Assert.DoesNotContain("a.txt", Names(tree));
        Assert.Equal(reads, folders.Reads);

        tree.ExpandAll(0, 500);
        int src = tree.Visible.ToList().FindIndex(n => n.Name == "src");
        tree.Remove(src);                                // src and its App go together
        Assert.DoesNotContain("App", Names(tree));

        int only = tree.Visible.ToList().FindIndex(n => n.Name == "only.md");
        tree.Remove(only);                               // docs' last child: docs a leaf, closed
        var docs = tree.Visible.Single(n => n.Name == "docs");
        Assert.True(docs.IsLeaf);
        Assert.False(docs.Expanded);

        Assert.Equal(0, tree.Remove(0));                 // the root stays
        Assert.Equal(C, tree.Visible[0].Name);
    }

    /// <summary>A file's size rides on its node from the source's listing (2026-12-05); a folder has none.</summary>
    [Fact]
    public void Sizes_ComeFromTheSource_OnFilesOnly()
    {
        var folders = new FakeFolders().Root(C).Add(C, "docs").AddFiles(C, "a.txt", "b.txt").Size(P(C, "a.txt"), 4200);
        var tree = new FolderTree(folders, withFiles: true);
        tree.Expand(0);

        Assert.Null(tree.Visible.Single(n => n.Name == "docs").Size);
        Assert.Equal(4200, tree.Visible.Single(n => n.Name == "a.txt").Size);
        Assert.Null(tree.Visible.Single(n => n.Name == "b.txt").Size);
    }
}
