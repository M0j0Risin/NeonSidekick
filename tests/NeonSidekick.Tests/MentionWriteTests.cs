using Microsoft.Extensions.AI;
using NeonSidekick.ActiveDirectory;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Office;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// A mention given as the name to write (2026-12-30, the last-15 review's #14, #17 and #19): <c>@report.txt</c> beside <c>report.txt</c>, and
/// <c>@docs/new.txt</c> beside <c>docs</c>, are refused by every tool that writes, each naming its own argument, and nothing is made. A name that is really
/// so called, or that stands for nothing here, is written as given.
/// </summary>
public sealed class MentionWriteTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "mentionwrite-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly ManualTimeProvider _time = new();
    private readonly WorkingDirectory _files;
    private readonly IReadOnlyList<AIFunction> _tools;

    public MentionWriteTests()
    {
        _root = Path.Combine(_dir, "files");
        Directory.CreateDirectory(_root);
        _files = new WorkingDirectory(() => _root, _time);
        var settings = new AppSettingsData();
        _tools = [.. ChatScreen.FileTools(_files, () => true, _ => { }, () => settings), .. ChatScreen.ImageTools(_files, () => settings)];
    }

    public void Dispose()
    {
        PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Put(string relative, string text = "x") => PutBytes(relative, System.Text.Encoding.UTF8.GetBytes(text));

    private void PutBytes(string relative, byte[] bytes)
    {
        string full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    private void Folder(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative));

    private static System.Text.Json.JsonElement Json(string raw)
    {
        using var document = System.Text.Json.JsonDocument.Parse(raw);
        return document.RootElement.Clone();
    }

    private string[] Everything() => [.. Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(_root, p).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    private async Task<string> Invoke(string tool, params (string Name, object? Value)[] pairs) =>
        ToolAnswers.Text(await _tools.Single(t => t.Name == tool).InvokeAsync(new AIFunctionArguments(pairs.ToDictionary(p => p.Name, p => p.Value)), CancellationToken.None));

    /// <summary>The call is refused with <paramref name="expected"/>, and nothing in the folder came or went.</summary>
    private async Task RefusedAsync(string expected, Func<Task<string>> call)
    {
        var before = Everything();
        Assert.Equal(expected, await call());
        Assert.Equal(before, Everything());
    }

    // ── The check itself ──

    /// <summary>The first folder: <c>docs</c> alone, <c>@docs</c> alone, both and neither, with and without the way to make a file all the same.</summary>
    [Theory]
    [InlineData("docs", false, true)]
    [InlineData("docs", true, true)]
    [InlineData("@docs", false, false)]
    [InlineData("@docs", true, false)]
    [InlineData("docs|@docs", false, false)]
    [InlineData("docs|@docs", true, false)]
    [InlineData("", false, false)]
    [InlineData("", true, false)]
    public void ANewFileUnderAMentionedFolder_IsRefused_OnlyWithThePlainFolderAlone(string folders, bool create, bool refused)
    {
        foreach (string folder in folders.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            Folder(folder);
        }

        Assert.Equal(refused ? FileText.MentionedFolderForWrite("@docs", "docs", "docs/new.txt") : null, _files.MentionRefusal("@docs/new.txt", create: create));
        Assert.Null(_files.MentionRefusal("docs/new.txt", create: create));
    }

    [Fact]
    public void TheCheck_ReadsTheQuotedForm_AndLeavesTheOtherNames()
    {
        Folder("my docs");
        Put("report.txt");

        Assert.Equal(FileText.MentionedFolderForWrite("@\"my docs", "my docs", "my docs/new.txt", "to"), _files.MentionRefusal("@\"my docs/new.txt\"", "to"));
        Assert.Equal(FileText.MentionedForWrite("@report.txt", "report.txt", null, "to"), _files.MentionRefusal(" @report.txt ", "to"));
        Assert.Null(_files.MentionRefusal("@report.txt", create: true));   // the way to a file really called so
        Assert.Null(_files.MentionRefusal("@my docs", create: true));      // and to such a folder
        Assert.Null(_files.MentionRefusal("@my docs/", create: true));
        Assert.Null(_files.MentionRefusal("@other/new.txt"));
        Assert.Null(_files.MentionRefusal("@new.txt"));
        Assert.Null(_files.MentionRefusal("report.txt"));
        Assert.Null(_files.MentionRefusal(""));
        Assert.Null(_files.MentionRefusal(null));

        Put("@report.txt");
        Assert.Null(_files.MentionRefusal("@report.txt"));   // its own file wins
    }

    // ── The file tools ──

    [Fact]
    public async Task WriteFile_AndPatchFile_LeaveAMentionedFolderAlone()
    {
        Folder("docs");
        string refused = FileText.MentionedFolderForWrite("@docs", "docs", "docs/new.txt");

        await RefusedAsync(refused, () => Invoke("write_file", ("path", "@docs/new.txt"), ("content", "x")));
        await RefusedAsync(refused, () => Invoke("write_file", ("path", "@docs/new.txt"), ("content", "x"), ("mode", "create")));   // models send it for any new file
        await RefusedAsync(refused, () => Invoke("patch_file", ("path", "@docs/new.txt"), ("old_text", "a"), ("new_text", "b")));

        // The way to mean it: the folder first.
        Assert.StartsWith("Created", await Invoke("create_directory", ("path", "@docs")), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Error", await Invoke("write_file", ("path", "@docs/new.txt"), ("content", "x")));
        Assert.True(File.Exists(Path.Combine(_root, "@docs", "new.txt")));
    }

    [Fact]
    public async Task CreateDirectory_RefusesOneUnderAMentionedFolder()
    {
        Folder("docs");

        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/sub"), () => Invoke("create_directory", ("path", "@docs/sub")));
        Assert.DoesNotContain("Error", await Invoke("create_directory", ("path", "@other/sub")));   // no such folder either way: made as today
    }

    [Theory]
    [InlineData("move")]
    [InlineData("copy")]
    public async Task MoveAndCopy_RefuseAMentionedDestination_ButTakeTheirOwnSourceUnderTheSign(string tool)
    {
        Put("a.txt");
        Put("b.txt", "other");
        Folder("docs");

        await RefusedAsync(FileText.MentionedForWrite("@b.txt", "b.txt", null, "to"), () => Invoke(tool, ("from", "a.txt"), ("to", "@b.txt"), ("overwrite", true)));
        await RefusedAsync(FileText.MentionedForWrite("@docs", "docs", null, "to"), () => Invoke(tool, ("from", "a.txt"), ("to", "@docs")));
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/a.txt", "to"), () => Invoke(tool, ("from", "a.txt"), ("to", "@docs/a.txt")));

        Put(Path.Combine("docs", "Notes.txt"));
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/notes.txt", "to"), () => Invoke(tool, ("from", "docs/Notes.txt"), ("to", "@docs/notes.txt")));

        Assert.DoesNotContain("Error", await Invoke(tool, ("from", "a.txt"), ("to", "@a.txt")));   // a real wish
        Assert.True(File.Exists(Path.Combine(_root, "@a.txt")));
        Assert.Equal("other", File.ReadAllText(Path.Combine(_root, "b.txt")));
    }

    /// <summary>A copy only reads its source, so a mention of it is the file it means (2026-12-31, the user's ask); one really so called wins, and a move keeps the name.</summary>
    [Fact]
    public async Task Copy_TakesAMentionedSource_AMoveDoesNot()
    {
        Put("a.txt", "a");
        Put("my notes.txt", "notes");
        Put(Path.Combine("docs", "in.txt"), "in");
        Put("@real.txt", "signed");
        Put("real.txt", "plain");

        Assert.StartsWith("copied a.txt to a2.txt", await Invoke("copy", ("from", "@a.txt"), ("to", "a2.txt")), StringComparison.Ordinal);
        Assert.DoesNotContain("Error", await Invoke("copy", ("from", "@\"my notes.txt\""), ("to", "n2.txt")));
        Assert.DoesNotContain("Error", await Invoke("copy", ("from", "@docs"), ("to", "docs2")));
        Assert.DoesNotContain("Error", await Invoke("copy", ("from", "@real.txt"), ("to", "r2.txt")));
        Assert.Equal("a", File.ReadAllText(Path.Combine(_root, "a2.txt")));
        Assert.Equal("notes", File.ReadAllText(Path.Combine(_root, "n2.txt")));
        Assert.Equal("in", File.ReadAllText(Path.Combine(_root, "docs2", "in.txt")));
        Assert.Equal("signed", File.ReadAllText(Path.Combine(_root, "r2.txt")));

        await RefusedAsync(FileText.MentionedForWrite("@a.txt", "a.txt", null, "to"), () => Invoke("copy", ("from", "@a.txt"), ("to", "@a.txt")));   // the same file, not a new name for it
        var before = Everything();
        Assert.StartsWith("Error", await Invoke("move", ("from", "@a.txt"), ("to", "moved.txt")), StringComparison.Ordinal);
        Assert.StartsWith("Error", await Invoke("copy", ("from", "@nothing.txt"), ("to", "x.txt")), StringComparison.Ordinal);
        Assert.Equal(before, Everything());
    }

    [Fact]
    public async Task Copy_OfAMentionedShoppingList_IntoAFolder_IsStillRefused()
    {
        Put("shopping list.txt");
        Folder("docs");
        _files.ShoppingListGuard = () => true;
        await RefusedAsync(NeonSidekick.Shopping.ShoppingText.NotAFile("docs/shopping list.txt"), () => Invoke("copy", ("from", "@\"shopping list.txt\""), ("to", "docs/")));
    }

    [Fact]
    public async Task ZipAndUnzip_RefuseAMentionedDestination()
    {
        Put("a.txt");
        Folder("docs");
        Assert.DoesNotContain("Error", await Invoke("zip", ("path", "a.txt"), ("to", "old.zip")));

        await RefusedAsync(FileText.MentionedForWrite("@old.zip", "old.zip", null, "to"), () => Invoke("zip", ("path", "a.txt"), ("to", "@old.zip"), ("overwrite", true)));
        await RefusedAsync(FileText.MentionedForWrite("@docs", "docs", null, "to"), () => Invoke("unzip", ("path", "old.zip"), ("to", "@docs")));
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/in", "to"), () => Invoke("unzip", ("path", "old.zip"), ("to", "@docs/in")));
    }

    [Fact]
    public async Task ImageEdit_RefusesAMentionedName_WithAndWithoutItsExtension()
    {
        PutBytes("cat.bmp", SmokeChecks.SolidBmp(8, 4));
        PutBytes("dog.bmp", SmokeChecks.SolidBmp(8, 4));
        Folder("docs");

        await RefusedAsync(FileText.MentionedForWrite("@dog.bmp", "dog.bmp", null, "to"), () => Invoke("image_edit", ("path", "cat.bmp"), ("width", 4), ("to", "@dog.bmp"), ("overwrite", true)));
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/cat.png", "to"), () => Invoke("image_edit", ("path", "cat.bmp"), ("width", 4), ("to", "@docs/cat.png")));
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/cat.bmp", "to"), () => Invoke("image_edit", ("path", "cat.bmp"), ("metadata", "none"), ("to", "@docs/cat.bmp")));
    }

    [Fact]
    public async Task FavoriteCopy_RefusesAMentionedFolder_InQuotesToo()
    {
        PutBytes("cat.png", [0x89, 0x50, 0x4E, 0x47, 1]);
        Folder("my docs");
        string profile = Path.Combine(_dir, "profile");
        Directory.CreateDirectory(profile);
        var store = new PictureFavorites(profile);
        store.Add(Path.Combine(_root, "cat.png"), null, out _);
        bool asked = false;
        var tool = new FavoriteCopyTool(_files, () => store, (_, _) =>
        {
            asked = true;
            return Task.FromResult<bool?>(true);
        });

        await RefusedAsync(FileText.MentionedForWrite("@\"my docs\"", "my docs", null, "folder"),
            async () => ToolAnswers.Text(await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["folder"] = "@\"my docs\"" }))));
        Assert.False(asked);

        await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["folder"] = "\"my docs\"" }));   // plain quotes are no mention
        Assert.True(asked);
    }

    // ── The converters and the exports ──

    [Fact]
    public async Task TheConverters_RefuseAMentionedName_AsGiven_AndWithItsExtension()
    {
        Put("notes.md", "# Hi\n");
        Put("report.docx");
        Put("report.xlsx");
        Put("report.pdf");
        Folder("docs");
        var browser = new FakeHeadlessBrowser();
        var docx = new DocxConverter(_files, _time);
        var editing = new PdfEditing(browser, _files, () => browser.Executable);
        string Docx(string to) => docx.Convert(new DocxRequest(Path: "notes.md", To: to, Overwrite: true), CancellationToken.None);
        Task<string> Edit(string to) => editing.EditAsync(new PdfEditRequest(PdfEditOp.Rotate, ["report.pdf"], Angle: 90, To: to, Overwrite: true), CancellationToken.None);
        static string Mentioned(string name) => FileText.MentionedForWrite("@" + name, name, null, "to");

        await RefusedAsync(Mentioned("report.docx"), () => Task.FromResult(Docx("@report.docx")));
        await RefusedAsync(Mentioned("report.docx"), () => Task.FromResult(Docx("@report")));
        await RefusedAsync(Mentioned("docs"), () => Task.FromResult(Docx("@docs")));   // a folder, not a file named @docs.docx
        await RefusedAsync(FileText.MentionedFolderForWrite("@docs", "docs", "docs/x.docx", "to"), () => Task.FromResult(Docx("@docs/x.docx")));

        await RefusedAsync(Mentioned("report.pdf"), () => Edit("@report.pdf"));
        await RefusedAsync(Mentioned("report.pdf"), () => Edit("@report"));

        foreach (string to in new[] { "@report.xlsx", "@report" })
        {
            await RefusedAsync(Mentioned("report.xlsx"), () => Invoke("convert_to_xlsx", ("columns", Json("[\"a\"]")), ("rows", Json("[[1]]")), ("to", to), ("overwrite", true)));
        }

        var (target, error) = NewFileTarget.Plan(_files, "@report", ".pdf", _ => "x.pdf", 1);
        Assert.Null(target);
        Assert.Equal(Mentioned("report.pdf"), error);
    }

    [Fact]
    public void TheDirectorysExport_RefusesAMentionedName()
    {
        Put("staff.csv");

        Assert.Equal(FileText.MentionedForWrite("@staff.csv", "staff.csv", null, "to"), DirectoryCsv.Check(_files, "@staff.csv", "x").Error);
        Assert.Null(DirectoryCsv.Check(_files, "@others.csv", "x").Error);
    }
}
