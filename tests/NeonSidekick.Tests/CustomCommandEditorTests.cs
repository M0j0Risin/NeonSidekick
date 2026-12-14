using System.Text;
using NeonSidekick.CustomCommands;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The command files written, moved and deleted (2026-10-30, the custom commands plan): UTF-8 without a BOM and <c>\n</c> for a new file, a
/// user's bytes kept on a rename or move, refusals for built-ins, taken names, links and missing files, and a save that reads back as sent.
/// </summary>
public sealed class CustomCommandEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-cmded-" + Guid.NewGuid().ToString("N"));
    private readonly CustomCommandRoots _roots;

    public CustomCommandEditorTests()
    {
        _roots = new CustomCommandRoots(Path.Combine(_dir, "profile", "commands"), Path.Combine(_dir, "home", "commands"));
        Directory.CreateDirectory(_roots.Profile);
        Directory.CreateDirectory(_roots.Global);
    }

    public void Dispose() => Junction.DeleteTree(_dir);

    private CustomCommandScan Scan() => new CustomCommandCatalog(() => _roots).Scan();

    [Fact]
    public void Create_WritesTheTemplate_Utf8WithoutABom_AndLineFeedsOnly()
    {
        var result = CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "triage");

        Assert.Equal(CustomCommandEditOutcome.Created, result.Outcome);
        byte[] bytes = File.ReadAllBytes(result.Path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal(CustomCommandText.Template("triage"), Encoding.UTF8.GetString(bytes));
        Assert.Equal(CustomCommandText.StillTemplateWarning, Scan().Find("triage")!.Warning);
    }

    [Fact]
    public void Create_MakesAGoneRoot_AndASubfolderForAColonName()
    {
        Directory.Delete(_roots.Profile);
        var result = CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "frontend:component");

        Assert.Equal(CustomCommandEditOutcome.Created, result.Outcome);
        Assert.Equal(Path.Combine(_roots.Profile, "frontend", "component.md"), result.Path);
        Assert.Equal("frontend:component", Assert.Single(Scan().Commands).Name);
    }

    [Fact]
    public void Refusals_ABuiltIn_ATakenName_ABadOne()
    {
        Assert.Equal(CustomCommandEditOutcome.BuiltIn, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "clear").Outcome);
        Assert.Equal(CustomCommandEditOutcome.BadName, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "Bad Name").Outcome);
        Assert.Equal(CustomCommandEditOutcome.BadName, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "con").Outcome);
        File.WriteAllText(Path.Combine(_roots.Profile, "Review.md"), "theirs");
        Assert.Equal(CustomCommandEditOutcome.Exists, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "review").Outcome);   // any case
        Assert.Equal("theirs", File.ReadAllText(Path.Combine(_roots.Profile, "Review.md")));   // never overwritten
        // A profile command over a global one of the same name is allowed.
        File.WriteAllText(Path.Combine(_roots.Global, "triage.md"), "global");
        Assert.Equal(CustomCommandEditOutcome.Created, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "triage").Outcome);
    }

    [Fact]
    public void ALinkedSubfolder_IsNeverWrittenThrough()
    {
        string elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        MakeLink(Path.Combine(_roots.Profile, "a"), elsewhere);

        Assert.Equal(CustomCommandEditOutcome.Linked, CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "a:b").Outcome);
        Assert.Empty(Directory.GetFiles(elsewhere));
    }

    [Fact]
    public void Save_ReadsBackAsTheTextItWas()
    {
        string text = "Costs $5, every $ARGUMENTS word.\r\n---\r\nPR #42: done";
        var result = CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "again", text);

        Assert.Equal(CustomCommandEditOutcome.Saved, result.Outcome);
        Assert.False(result.MayReadDifferently);
        Assert.DoesNotContain((byte)'\r', File.ReadAllBytes(result.Path));
        var command = Scan().Find("again")!;
        Assert.Equal("Costs $5, every $ARGUMENTS word.", command.Description);
        Assert.Equal("Costs $5, every $ARGUMENTS word.\n---\nPR #42: done", CustomCommandTemplate.Expand(command.Body, "", command.Arguments));
    }

    /// <summary>
    /// A write that fails after the file was made leaves no file and says it failed (2026-11-02, review P13-4: a cut command stayed, read as
    /// "exists", and every retry said so); a retry then saves.
    /// </summary>
    [Fact]
    public void ASaveWhoseWriteFails_LeavesNoFile_AndIsAFailure_NotExists()
    {
        var open = CustomCommandEditor.OpenNew;
        try
        {
            CustomCommandEditor.OpenNew = path => new FailingStream(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None));
            var failed = CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "cut", "some text");
            Assert.Equal(CustomCommandEditOutcome.Failed, failed.Outcome);
            Assert.False(File.Exists(Path.Combine(_roots.Profile, "cut.md")));
        }
        finally
        {
            CustomCommandEditor.OpenNew = open;
        }

        Assert.Equal(CustomCommandEditOutcome.Saved, CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "cut", "some text").Outcome);
    }

    /// <summary>A stream whose writes fail as a full disk's do, its file left made.</summary>
    private sealed class FailingStream(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("There is not enough space on the disk.");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("There is not enough space on the disk.");

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Fact]
    public void Save_SaysWhenABackslashedPlaceholderMayReadDifferently()
    {
        Assert.True(CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "odd", "keep \\$1 here").MayReadDifferently);
    }

    [Fact]
    public void Save_RefusesBlankAndOversizeText()
    {
        Assert.Equal(CustomCommandEditOutcome.Blank, CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "x", " \n ").Outcome);
        Assert.Equal(CustomCommandEditOutcome.TooLarge, CustomCommandEditor.Save(_roots, CustomCommandScope.Profile, "x", new string('y', CustomCommandFile.MaxBytes)).Outcome);
    }

    [Fact]
    public void RenameAndMove_KeepTheFilesBytes_AndAnEmptiedFolderGoes()
    {
        string folder = Path.Combine(_roots.Profile, "tools");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "wide.md");
        File.WriteAllText(file, "UTF-16 text", Encoding.Unicode);
        byte[] bytes = File.ReadAllBytes(file);

        var renamed = CustomCommandEditor.Rename(_roots, CustomCommandScope.Profile, file, "wide2");
        Assert.Equal(CustomCommandEditOutcome.Renamed, renamed.Outcome);
        Assert.Equal(bytes, File.ReadAllBytes(renamed.Path));
        Assert.False(Directory.Exists(folder));   // emptied by the rename: removed

        var moved = CustomCommandEditor.Move(_roots, CustomCommandScope.Profile, renamed.Path, CustomCommandScope.Global);
        Assert.Equal(CustomCommandEditOutcome.Moved, moved.Outcome);
        Assert.Equal(Path.Combine(_roots.Global, "wide2.md"), moved.Path);
        Assert.Equal(bytes, File.ReadAllBytes(moved.Path));
    }

    [Fact]
    public void AFolderHoldingADotFile_IsKeptWhenEmptiedOfCommands()
    {
        string folder = Path.Combine(_roots.Profile, "kept");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ".keep"), "");
        string file = Path.Combine(folder, "one.md");
        File.WriteAllText(file, "One.");

        Assert.Equal(CustomCommandEditOutcome.Renamed, CustomCommandEditor.Rename(_roots, CustomCommandScope.Profile, file, "two").Outcome);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void Delete_GoesThroughTheBin()
    {
        string file = Path.Combine(_roots.Profile, "gone.md");
        File.WriteAllText(file, "Gone.");
        var bin = new FakeRecycleBin();

        var result = CustomCommandEditor.Delete(_roots, CustomCommandScope.Profile, file, bin);

        Assert.Equal(CustomCommandEditOutcome.Deleted, result.Outcome);
        Assert.Equal(Path.GetFullPath(file), Assert.Single(bin.Moved));
        Assert.Equal(CustomCommandEditOutcome.Missing, CustomCommandEditor.Delete(_roots, CustomCommandScope.Profile, Path.Combine(_roots.Profile, "never.md"), bin).Outcome);
    }

    [Fact]
    public void CopyInto_SkipsATakenFile_UnlessOverwrite()
    {
        string source = Path.Combine(_roots.Profile, "sub", "x.md");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "Mine.");
        string target = Path.Combine(_dir, "other", "commands");

        Assert.Equal(CustomCommandEditOutcome.Copied, CustomCommandEditor.CopyInto(_roots.Profile, source, target, "sub/x.md", overwrite: false).Outcome);
        File.WriteAllText(Path.Combine(target, "sub", "x.md"), "Theirs.");
        Assert.Equal(CustomCommandEditOutcome.Exists, CustomCommandEditor.CopyInto(_roots.Profile, source, target, "sub/x.md", overwrite: false).Outcome);
        Assert.Equal("Theirs.", File.ReadAllText(Path.Combine(target, "sub", "x.md")));
        Assert.Equal(CustomCommandEditOutcome.Copied, CustomCommandEditor.CopyInto(_roots.Profile, source, target, "sub/x.md", overwrite: true).Outcome);
        Assert.Equal("Mine.", File.ReadAllText(Path.Combine(target, "sub", "x.md")));
    }

    /// <summary>A file there in another case is the one command (2026-10-31, review P5-5, P7-1): found segment by segment, as it is on disk.</summary>
    [Fact]
    public void Existing_FindsAPath_InAnyCase()
    {
        string file = Path.Combine(_roots.Profile, "Front", "Card.md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");

        Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(CustomCommandEditor.Existing(_roots.Profile, "front/card.md")!));
        Assert.True(CustomCommandEditor.Taken(_roots.Profile, "front:card"));
        Assert.Null(CustomCommandEditor.Existing(_roots.Profile, "front/other.md"));
        Assert.Null(CustomCommandEditor.Existing(_roots.Profile, "card.md/front.md"));
    }

    /// <summary>The copy replaces the one there in its own case, and never takes a source that is no plain file under its root (review P6-8).</summary>
    [Fact]
    public void CopyInto_Overwrite_ReplacesTheOneThere_InItsCase_AndRefusesASourceOutsideItsRoot()
    {
        string source = Path.Combine(_roots.Profile, "x.md");
        File.WriteAllText(source, "Mine.");
        string target = Path.Combine(_dir, "other", "commands");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "X.md"), "Theirs.");

        var result = CustomCommandEditor.CopyInto(_roots.Profile, source, target, "x.md", overwrite: true);

        Assert.Equal(CustomCommandEditOutcome.Copied, result.Outcome);
        Assert.Equal("Mine.", File.ReadAllText(Directory.GetFiles(target).Single()));
        Assert.Equal(CustomCommandEditOutcome.Missing, CustomCommandEditor.CopyInto(_roots.Global, source, target, "x.md", overwrite: true).Outcome);
    }

    /// <summary>
    /// Two folders that are one are a SharedFolder (2026-10-31, review P7-2), an info notice, from all three acts; a rename to the same name
    /// stays NothingToChange.
    /// </summary>
    [Fact]
    public void AMoveOrCopy_IntoTheSameFolder_IsSharedFolder()
    {
        string file = Path.Combine(_roots.Profile, "x.md");
        File.WriteAllText(file, "x");
        var same = new CustomCommandRoots(_roots.Profile, _roots.Profile);

        Assert.Equal(CustomCommandEditOutcome.SharedFolder, CustomCommandEditor.Move(same, CustomCommandScope.Profile, file, CustomCommandScope.Global).Outcome);
        Assert.Equal(CustomCommandEditOutcome.SharedFolder, CustomCommandEditor.MoveToProfile(_roots, CustomCommandScope.Profile, file, _roots.Profile).Outcome);
        Assert.Equal(CustomCommandEditOutcome.SharedFolder, CustomCommandEditor.CopyToProfile(_roots, CustomCommandScope.Profile, file, _roots.Profile).Outcome);
        Assert.Equal(CustomCommandEditOutcome.NothingToChange, CustomCommandEditor.Rename(_roots, CustomCommandScope.Profile, file, "x").Outcome);
        Assert.Equal(CustomCommandEditOutcome.NothingToChange, CustomCommandEditor.Move(_roots, CustomCommandScope.Profile, file, CustomCommandScope.Profile).Outcome);
    }

    /// <summary>A file that is itself a link is named as one (2026-10-31, review P4-3), not by its folder.</summary>
    [Fact]
    public void DeletingALinkFile_IsLinked_TheFileNamed()
    {
        string real = Path.Combine(_dir, "real.md");
        File.WriteAllText(real, "x");
        string link = Path.Combine(_roots.Profile, "x.md");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;   // no symlink right on this machine
        }

        var result = CustomCommandEditor.Delete(_roots, CustomCommandScope.Profile, link, null);

        Assert.Equal(CustomCommandEditOutcome.Linked, result.Outcome);
        Assert.True(result.LinkIsFile);
        Assert.Contains("is a link", NeonSidekick.App.CustomCommandsMenu.Refusal(result), StringComparison.Ordinal);
        Assert.True(File.Exists(real));
    }

    /// <summary>A description cut never splits an emoji (review P3-5), and one that needs quotes reads back as written (review P4-9).</summary>
    [Theory]
    [InlineData("Use when: the user asks \"why\" and \\ more")]
    [InlineData("- a list line")]
    public void SavedFile_TheDescription_ReadsBack(string line)
    {
        string content = CustomCommandEditor.SavedFile(line + "\nmore", out _);
        var text = CustomCommandFile.Read(content);

        Assert.Equal(line, text.Description);
    }

    [Fact]
    public void SavedFile_ACutDescription_KeepsAWholeEmoji()
    {
        string line = new string('a', CustomCommandEditor.SavedDescriptionLength - 1) + "😀 tail";
        var text = CustomCommandFile.Read(CustomCommandEditor.SavedFile(line, out _));

        Assert.DoesNotContain(System.Text.Rune.ReplacementChar, text.Description!.EnumerateRunes());
        Assert.EndsWith("…", text.Description, StringComparison.Ordinal);
    }

    private static void MakeLink(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Junction.Make(link, target);
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
    }

    /// <summary>A given description (2026-11-28, Item #14: a skill made a command) is written whole, not cut to the first line's 60.</summary>
    [Fact]
    public void SavedFile_AGivenDescription_IsWrittenWhole()
    {
        string description = new string('d', 90);
        string file = CustomCommandEditor.SavedFile("Body line.", out _, description);
        Assert.Contains("description: " + description + "\n", file);
        Assert.Contains("description: Body line.\n", CustomCommandEditor.SavedFile("Body line.", out _));
    }

    // ── command_editor's body splice (2026-12-13) ──────────

    [Fact]
    public void BodySpliced_ReplacesTheBodyAndDescription_KeepingTheOtherLines()
    {
        Assert.Equal("---\ndescription: New\nmodel: opus\n---\nNew body.\n", CustomCommandEditor.BodySpliced("---\ndescription: Old\nmodel: opus\n---\nOld body.\n", "New", "New body."));
        Assert.Equal("---\ndescription: D\nmodel: opus\n---\nOld body.\n", CustomCommandEditor.BodySpliced("---\nmodel: opus\n---\nOld body.\n", "D", null));   // a missing description goes in first
        Assert.Equal("---\ndescription: D\n---\nBody.\n", CustomCommandEditor.BodySpliced("Body.\n", "D", null));   // no frontmatter: a block on top
        Assert.Equal("Fresh.\r\n", CustomCommandEditor.BodySpliced("Old.\r\n", null, "Fresh."));   // the file's line ending
        Assert.Null(CustomCommandEditor.BodySpliced("---\ndescription: D\nBody with no fence\n", null, "x"));
        Assert.Equal("---\ndescription: D\n---\nOne two two.\n", CustomCommandEditor.EditedFile("---\ndescription: D\n---\nOne two.\n", "two", "two two", all: false, out _));
        Assert.Null(CustomCommandEditor.EditedFile("---\n---\nab ab\n", "ab", "x", all: false, out string? why));
        Assert.Equal(CustomCommandText.EditFoundTimes(2), why);
    }

    [Fact]
    public void BodySpliced_ABodyOpeningWithAFence_GetsAnEmptyBlockFirst_AndABlockDescriptionKeepsItsClosingBlank()   // review #12, #2 (2026-12-14)
    {
        string spliced = CustomCommandEditor.BodySpliced("Old.\n", null, "---\nReview the diff.\n---\nmore")!;
        Assert.Equal("---\n---\n---\nReview the diff.\n---\nmore\n", spliced);
        var read = CustomCommandFile.Read(spliced);
        Assert.Null(read.FrontmatterWarning);
        Assert.StartsWith("---\nReview the diff.", read.Body, StringComparison.Ordinal);
        Assert.Equal("Body.\n", CustomCommandEditor.BodySpliced("Old.\n", null, "Body."));   // no fence: still bare

        Assert.Equal("---\ndescription: New\n\nmodel: opus\n---\nB\n",
            CustomCommandEditor.BodySpliced("---\ndescription: |\n  long\n  text\n\nmodel: opus\n---\nB\n", "New", null));
    }

    // ── The argument editor's splice (2026-12-12, the user's ask) ──────────

    private static readonly IReadOnlyList<CommandArgument> SubjectStyle = [new("subject", Required: true, Kind: ArgumentKind.Quoted), new("style", Kind: ArgumentKind.Quoted)];

    [Theory]
    // Both keys there: each replaced in place.
    [InlineData("---\ndescription: Review\nargument-hint: [pr]\narguments: [pr]\n---\nBody $pr\n",
        "---\ndescription: Review\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\n---\nBody $pr\n")]
    // A "- item" list: its items go, the blank line and the indented comment it took stay.
    [InlineData("---\ndescription: D\narguments:\n  - a\n  - b\n\n  # the names\nargument-hint: <a> <b>\n---\nB\n",
        "---\ndescription: D\narguments: [subject, style]\n\n  # the names\nargument-hint: <\"subject\"> [\"style\"]\n---\nB\n")]
    // The hint alone: arguments right after it.
    [InlineData("---\ndescription: D\nargument-hint: whatever words\n# a comment\n---\nB\n",
        "---\ndescription: D\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\n# a comment\n---\nB\n")]
    // The arguments alone: the hint before them.
    [InlineData("---\narguments: [a]\ndescription: D\n---\nB\n",
        "---\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\ndescription: D\n---\nB\n")]
    // Neither: after the description.
    [InlineData("---\ndescription: D\nmodel: x\n---\nB\n",
        "---\ndescription: D\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\nmodel: x\n---\nB\n")]
    // Neither and no description: before the closing fence.
    [InlineData("---\nmodel: x\n---\nB\n",
        "---\nmodel: x\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\n---\nB\n")]
    // No frontmatter: a new block on top.
    [InlineData("Just a body.\n", "---\nargument-hint: <\"subject\"> [\"style\"]\narguments: [subject, style]\n---\nJust a body.\n")]
    public void SplicedFile_RewritesOnlyTheTwoKeys(string text, string expected)
    {
        Assert.Equal(expected, CustomCommandEditor.SplicedFile(text, SubjectStyle));
        var read = CustomCommandFile.Read(expected);
        Assert.Equal(["subject", "style"], read.RawArguments);   // the round trip: what was written reads back exactly
        Assert.Equal("<\"subject\"> [\"style\"]", read.ArgumentHint);
    }

    [Fact]
    public void SplicedFile_AnEmptyList_RemovesBothKeys_AndRefusesAFrontmatterThatDoesntRead()
    {
        Assert.Equal("---\ndescription: D\n---\nB\n", CustomCommandEditor.SplicedFile("---\ndescription: D\nargument-hint: [a]\narguments: [a]\n---\nB\n", []));
        Assert.Equal("Body.\n", CustomCommandEditor.SplicedFile("Body.\n", []));
        Assert.Null(CustomCommandEditor.SplicedFile("---\nnot a pair\n---\nB\n", SubjectStyle));
        Assert.Null(CustomCommandEditor.SplicedFile("---\ndescription: never closed\nB\n", SubjectStyle));
    }

    /// <summary>SetArguments keeps a file's mark and line endings, its other lines byte for byte.</summary>
    [Fact]
    public void SetArguments_KeepsTheBom_AndCrlf()
    {
        string file = Path.Combine(_roots.Profile, "review.md");
        File.WriteAllBytes(file, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("---\r\ndescription: D\r\n---\r\nReview $subject.\r\n")]);

        var result = CustomCommandEditor.SetArguments(_roots, CustomCommandScope.Profile, file, [new("subject", Required: true)]);

        Assert.Equal(CustomCommandEditOutcome.Saved, result.Outcome);
        byte[] bytes = File.ReadAllBytes(file);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("---\r\ndescription: D\r\nargument-hint: <subject>\r\narguments: [subject]\r\n---\r\nReview $subject.\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    /// <summary>
    /// The new command's template: its free-text hint replaced, <c>arguments</c> after it, the how-to lines in place; with its body and
    /// description edited too, the scan's still-the-template warning goes (it fires on any of the three).
    /// </summary>
    [Fact]
    public void SetArguments_OnTheTemplate_ReplacesItsHint_AndLeavesNoTemplateWarning()
    {
        string file = CustomCommandEditor.Create(_roots, CustomCommandScope.Profile, "poem").Path;
        string before = File.ReadAllText(file);

        Assert.Equal(CustomCommandEditOutcome.Saved, CustomCommandEditor.SetArguments(_roots, CustomCommandScope.Profile, file, [new("subject")]).Outcome);

        string after = File.ReadAllText(file);
        Assert.Contains("argument-hint: [subject]\narguments: [subject]\n", after);
        Assert.DoesNotContain(CustomCommandText.TemplateHint, after);
        foreach (string howTo in before.Split('\n').Where(l => l.StartsWith('#')))
        {
            Assert.Contains(howTo + "\n", after);
        }

        File.WriteAllText(file, after.Replace(CustomCommandText.TemplateBody("poem"), "Write a poem about $subject.", StringComparison.Ordinal)
            .Replace(CustomCommandText.TemplateDescription("poem"), "A poem", StringComparison.Ordinal));
        var command = Assert.Single(Scan().Commands);
        Assert.Null(command.Warning);
        Assert.Equal(["subject"], command.Arguments);
    }

    [Fact]
    public void SetArguments_RefusesAMissingFile_ALink_AndAnUnreadFrontmatter()
    {
        Assert.Equal(CustomCommandEditOutcome.Missing, CustomCommandEditor.SetArguments(_roots, CustomCommandScope.Profile, Path.Combine(_roots.Profile, "gone.md"), SubjectStyle).Outcome);

        string broken = Path.Combine(_roots.Profile, "broken.md");
        File.WriteAllText(broken, "---\nnot a pair\n---\nB\n");
        var refused = CustomCommandEditor.SetArguments(_roots, CustomCommandScope.Profile, broken, SubjectStyle);
        Assert.Equal(CustomCommandEditOutcome.Failed, refused.Outcome);
        Assert.Equal(CustomCommandText.FixFrontmatterFirst, refused.Detail);
        Assert.Equal("---\nnot a pair\n---\nB\n", File.ReadAllText(broken));

        string real = Path.Combine(_dir, "real.md");
        File.WriteAllText(real, "x");
        string link = Path.Combine(_roots.Profile, "linked.md");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;   // no symlink right on this machine
        }

        Assert.Equal(CustomCommandEditOutcome.Linked, CustomCommandEditor.SetArguments(_roots, CustomCommandScope.Profile, link, SubjectStyle).Outcome);
        Assert.Equal("x", File.ReadAllText(real));
    }
}
