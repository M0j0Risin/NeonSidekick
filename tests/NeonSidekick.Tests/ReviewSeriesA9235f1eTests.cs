using System.Text;
using System.Text.Json;
using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Sql;

namespace NeonSidekick.Tests;

/// <summary>
/// The fixes of the a9235f1e review series (2026-11-28) that need no screen: the connection files' walks and splices (trailing comments, a value
/// changed meanwhile, invalid UTF-8, a repeated or null section), the move's relative path, the picture folders' one rule, the collage's
/// stamped names, the bench's old word and the private conversation's serial.
/// </summary>
public sealed class ReviewSeriesA9235f1eTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "a9235f1e-" + Guid.NewGuid().ToString("N"));

    public ReviewSeriesA9235f1eTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string Write(string text, string name = "sql.json")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private string WriteBytes(byte[] bytes, string name = "sql.json")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static List<string> Names(string path) => SqlConfigFile.Load(path).Connections.Select(c => c.Name).ToList();

    // ── the scan (#4/#62/#71/#113) ──

    [Fact]
    public void CredentialTargets_ASectionGivenTwice_IsUnreadable_WithWhy()
    {
        string path = Write("""{ "connections": { "a": {} }, "connections": { "b": {} } }""");
        var scan = ConnectionsFileEdit.CredentialTargets(path, "connections", "NeonSidekick/sql/");
        Assert.Equal(path, scan.Unreadable);
        Assert.Equal(SqlText.SectionTwice("connections"), scan.Reason);
        Assert.Empty(scan.Entries);
    }

    [Fact]
    public void CredentialTargets_ANullSection_HoldsNothing_AndIsNoError()
    {
        var scan = ConnectionsFileEdit.CredentialTargets(Write("""{ "connections": null }"""), "connections", "NeonSidekick/sql/");
        Assert.Null(scan.Unreadable);
        Assert.Empty(scan.Entries);
    }

    /// <summary>A blank copy of a repeated <c>credential</c> leaves the default target read too (#62), beside the named one.</summary>
    [Fact]
    public void CredentialTargets_ABlankLastCredential_AddsTheDefaultRow()
    {
        string path = Write("""{ "connections": { "a": { "passwordStore": "credman", "credential": "NeonSidekick/sql/x", "credential": " " } } }""");
        var entries = ConnectionsFileEdit.CredentialTargets(path, "connections", "NeonSidekick/sql/").Entries;
        Assert.Contains(("a", "NeonSidekick/sql/x", true), entries);
        Assert.Contains(("a", (string?)"NeonSidekick/sql/a", false), entries);
    }

    [Fact]
    public void EntryNames_AreEveryEntry_InFileOrder_TwiceWhereGivenTwice_NullWhenUnreadable()
    {
        Assert.Equal(["b", "a", "b"], ConnectionsFileEdit.EntryNames(Write("""{ "connections": { "b": {}, "a": 3, "b": {} } }"""), "connections"));
        Assert.Empty(ConnectionsFileEdit.EntryNames(Path.Combine(_dir, "none.json"), "connections")!);
        Assert.Null(ConnectionsFileEdit.EntryNames(Write("""{ "connections": { "a": """), "connections"));
    }

    // ── trailing comments (#88/#118/#119), the value's start and indent (#11/#103), a change meanwhile (#65) ──

    [Fact]
    public void EntryValueText_GivesTheLinesComment_AndAMoveOrCopyCarriesIt_PastTheLastEntrysOwn()
    {
        string from = Write("""
            {
              "connections": {
                "a": { "server": "s", "database": "d", "auth": "windows" }, // the reports server
                "b": { "server": "t", "database": "d", "auth": "windows" }
              }
            }
            """);
        var value = ConnectionsFileEdit.EntryValueText(from, "a");
        Assert.Null(value.Error);
        Assert.Equal("""{ "server": "s", "database": "d", "auth": "windows" }""", value.Text);   // inline: no indent added
        Assert.Equal("// the reports server", value.Trailing);

        string to = Write("""
            {
              "connections": {
                "z": { "server": "u", "database": "d", "auth": "windows" } // z's own
              }
            }
            """, "other.json");
        Assert.Null(ConnectionsFileEdit.AddConnection(to, "a", value.Text!, "{}", trailingComment: value.Trailing));
        string written = File.ReadAllText(to).ReplaceLineEndings("\n");
        Assert.Contains("""{ "server": "u", "database": "d", "auth": "windows" }, // z's own""", written);   // the comma before z's comment, not in it
        Assert.Contains("""{ "server": "s", "database": "d", "auth": "windows" } // the reports server""", written);
        Assert.Equal(["z", "a"], Names(to));
        Assert.Empty(SqlConfigFile.Load(to).Problems);
    }

    [Fact]
    public void RemoveConnection_WithAnExpectedValue_RefusesAnEntryChangedMeanwhile()
    {
        string path = Write("""{ "connections": { "a": { "server": "s", "database": "d", "auth": "windows" } } }""");
        string before = File.ReadAllText(path);
        Assert.Equal(SqlText.ConnectionChangedMeanwhile("a", "connection"), ConnectionsFileEdit.RemoveConnection(path, "a", expectedValue: """{ "server": "old" }"""));
        Assert.Equal(before, File.ReadAllText(path));
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a", expectedValue: """{ "server": "s", "database": "d", "auth": "windows" }"""));
        Assert.Empty(Names(path));
    }

    /// <summary>A comment between the colon and the value, with colons in it, is not read as the value's start (#11).</summary>
    [Fact]
    public void EntryValueText_StartsAtTheValue_NotAtAColonInAComment()
    {
        string path = Write("""{ "connections": { "a": /* note: here: */ { "server": "s", "database": "d", "auth": "windows" } } }""");
        var value = ConnectionsFileEdit.EntryValueText(path, "a");
        Assert.Null(value.Error);
        Assert.Equal("""{ "server": "s", "database": "d", "auth": "windows" }""", value.Text);
    }

    // ── invalid UTF-8 (#92/#130) ──

    private static byte[] Utf8WithByte(string before, byte bad, string after) => [.. Encoding.UTF8.GetBytes(before), bad, .. Encoding.UTF8.GetBytes(after)];

    [Fact]
    public void ABadByteInAName_IsAWholeFileProblem_AndASplice_RefusesIt_SayingUtf8()
    {
        string path = WriteBytes(Utf8WithByte("{ \"connections\": { \"a", 0xFF, "\": { \"server\": \"s\", \"database\": \"d\", \"auth\": \"windows\" } } }"));
        var whole = Assert.Single(SqlConfigFile.Load(path).Problems);
        Assert.True(whole.WholeFile);
        Assert.Contains(SqlText.NotUtf8, whole.Reason, StringComparison.Ordinal);
        Assert.Contains(SqlText.NotUtf8, ConnectionsFileEdit.RemoveConnection(path, "a") ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void ABadByteInAComment_StillLoads_AndADeleteSplicesAroundIt()
    {
        byte[] bytes = Utf8WithByte("{\n  // caf", 0xFF, "\n  \"connections\": { \"a\": { \"server\": \"s\", \"database\": \"d\", \"auth\": \"windows\" }, \"b\": { \"server\": \"t\", \"database\": \"d\", \"auth\": \"windows\" } }\n}\n");
        string path = WriteBytes(bytes);
        Assert.Empty(SqlConfigFile.Load(path).Problems);
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a"));
        Assert.Equal(["b"], Names(path));
        Assert.Contains((byte)0xFF, File.ReadAllBytes(path));
    }

    [Fact]
    public void ReadProblem_SaysUtf8_ForEitherShape_AndTheMessageOtherwise()
    {
        Assert.Equal(SqlText.NotUtf8, ConnectionsFileEdit.ReadProblem(new InvalidOperationException("x", new DecoderFallbackException("y"))));
        Assert.Equal(SqlText.NotUtf8, ConnectionsFileEdit.ReadProblem(new JsonException("x", new InvalidOperationException("t", new DecoderFallbackException("y")))));
        Assert.Equal("boom", ConnectionsFileEdit.ReadProblem(new InvalidOperationException("boom")));
    }

    // ── a move's relative path (#44) ──

    [Fact]
    public void RewriteRelativePath_WritesARelativePathInFull_LeavesARootedOrHomeOne()
    {
        string from = Path.Combine(_dir, "cfg", "sqlite.json");
        var (text, full, error) = SettingsMenu.RewriteRelativePath("""{ /* the file */ "Path": "data/x.db", "access": "read" }""", from);
        Assert.Null(error);
        Assert.Equal(Path.GetFullPath(Path.Combine(_dir, "cfg", "data", "x.db")), full);
        using var doc = JsonDocument.Parse(text!, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        Assert.Equal(full, doc.RootElement.GetProperty("Path").GetString());
        Assert.Equal("read", doc.RootElement.GetProperty("access").GetString());

        string rooted = Path.Combine(_dir, "x.db");
        Assert.Equal((null, null, null), SettingsMenu.RewriteRelativePath("{ \"path\": \"" + JsonEncodedText.Encode(rooted) + "\" }", from));
        Assert.Equal((null, null, null), SettingsMenu.RewriteRelativePath("""{ "path": "~/x.db" }""", from));
        Assert.Equal((null, null, null), SettingsMenu.RewriteRelativePath("""{ "access": "read" }""", from));
    }

    // ── the picture folders (#60/#95) ──

    [Fact]
    public void PictureFolderProblem_RefusesClimbingOut_AndEveryFixedPictureFolder()
    {
        // Edit output is the one picture-folder row left since 2026-12-13 (Item #2): the app's six fixed folders are refused by their owner.
        var data = new AppSettingsData();
        const string own = "own";
        var field = SettingsField.ImageEditOutputFolder;
        Assert.Equal(own, SettingsMenu.PictureFolderProblem(field, "x/ ..", data, own));
        Assert.Equal(own, SettingsMenu.PictureFolderProblem(field, Path.Combine(_dir, "abs"), data, own));
        Assert.Equal("is the same folder as the ComfyUI pictures (comfy): each picture folder needs its own, since each has a purge",
            SettingsMenu.PictureFolderProblem(field, " Comfy/ ", data, own));
        Assert.Equal(SettingsMenu.PictureFolderShared("the camera's photos (camera)"), SettingsMenu.PictureFolderProblem(field, "Camera", data, own));
        Assert.Equal(SettingsMenu.PictureFolderShared("the rendered pictures (render)"), SettingsMenu.PictureFolderProblem(field, " render/ ", data, own));
        Assert.Equal(SettingsMenu.PictureFolderShared(HomeAssistant.HaText.StillsFolderOwner), SettingsMenu.PictureFolderProblem(field, "Home-Cameras", data, own));
        Assert.Equal(6, NeonSidekick.Images.PictureFolders.Fixed.Count);
        Assert.DoesNotContain(NeonSidekick.Images.PictureFolders.Fixed, f => f.Name == "splash");
        Assert.Null(SettingsMenu.PictureFolderProblem(field, "", data, own));
        Assert.Null(SettingsMenu.PictureFolderProblem(field, ".", data, own));
        Assert.Null(SettingsMenu.PictureFolderProblem(field, "edits", data, own));

        // A folder inside one is refused too (2026-12-14, review #14): the fixed folder's purge emptied it, whole.
        Assert.Equal(SettingsMenu.PictureFolderInside("the camera's photos (camera)"), SettingsMenu.PictureFolderProblem(field, "camera/edits", data, own));
        Assert.Equal(SettingsMenu.PictureFolderInside("the screenshots (screen)"), SettingsMenu.PictureFolderProblem(field, "Screen\\x", data, own));
        Assert.Null(SettingsMenu.PictureFolderProblem(field, "cameras/edits", data, own));   // a name that only starts the same
    }

    // ── reading the images folder (#29/#74) ──

    private (WorkingDirectory Files, WorkingDirectory Images, string FilesRoot, string ImagesRoot) Roots()
    {
        string files = Path.Combine(_dir, "files"), images = Path.Combine(_dir, "images");
        Directory.CreateDirectory(files);
        Directory.CreateDirectory(Path.Combine(images, "render"));
        return (new WorkingDirectory(() => files, TimeProvider.System), new WorkingDirectory(() => images, TimeProvider.System, WorkingDirectoryOptions.Images), files, images);
    }

    private static async Task<string> CopyAsync(CopyTool tool, string from, string to) =>
        (await tool.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments { [CopyTool.FromArgument] = from, [CopyTool.ToArgument] = to }))?.ToString() ?? "";

    [Fact]
    public async Task CopyFile_TakesASavedPicture_ByItsFullPath_IntoTheWorkingDirectory_NotAFolder_NotWhilePrivate()
    {
        var (files, images, filesRoot, imagesRoot) = Roots();
        string picture = Path.Combine(imagesRoot, "render", "chart.png");
        File.WriteAllBytes(picture, [1, 2, 3]);
        bool isPrivate = false;
        var tool = new CopyTool(files, images, () => isPrivate);

        Assert.DoesNotContain("Error", await CopyAsync(tool, picture, "out/chart.png"), StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(filesRoot, "out", "chart.png")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(picture));   // a copy: the picture stays

        Assert.Equal(FileText.CopyPictureFolder, await CopyAsync(tool, Path.Combine(imagesRoot, "render"), "pics"));
        Assert.False(Directory.Exists(Path.Combine(filesRoot, "pics")));

        isPrivate = true;
        Assert.Equal(FileText.CopyPrivatePicture, await CopyAsync(tool, picture, "again.png"));
        Assert.False(File.Exists(Path.Combine(filesRoot, "again.png")));
    }

    [Fact]
    public async Task PrintFile_ReadsAFileInTheImagesFolder_ByItsFullPath()
    {
        var (files, images, _, imagesRoot) = Roots();
        string notes = Path.Combine(imagesRoot, "render", "notes.txt");
        File.WriteAllText(notes, "hello");
        var spooler = new FakePrintSpooler();
        var data = new AppSettingsData();
        var print = new Printing.PrintService(spooler, files, () => data, TimeProvider.System, images: images);

        await print.RunAsync(new Printing.PrintRequest(notes), CancellationToken.None);

        Assert.Single(spooler.Jobs);
        var without = new Printing.PrintService(new FakePrintSpooler(), files, () => data, TimeProvider.System);
        Assert.StartsWith("Error", await without.RunAsync(new Printing.PrintRequest(notes), CancellationToken.None), StringComparison.Ordinal);
    }

    // ── render names (#13), bench (#36/#84), the chip (#34) ──

    [Theory]
    [InlineData("collage.jpg", true)]
    [InlineData("collage-2.jpeg", true)]
    [InlineData("collage-20261128-143012.jpg", true)]
    [InlineData("Collage-20261128-143012-2.PNG", true)]
    [InlineData("collage-.jpg", false)]
    [InlineData("collage--.jpg", false)]
    [InlineData("collage-x1.jpg", false)]
    [InlineData("my-collage-20261128.jpg", false)]
    public void IsEarlierCollage_TakesTheStampedNames_AndTheOldOnes(string name, bool earlier) =>
        Assert.Equal(earlier, RenderCollageTool.IsEarlierCollage(name));

    [Fact]
    public void BenchHistory_IsTheOldWordAlone_InAnyCase()
    {
        Assert.True(BenchText.IsHistoryWord(" History "));
        Assert.False(BenchText.IsHistoryWord("history mind"));
        Assert.False(BenchText.IsHistoryWord("mind"));
    }

    [Fact]
    public void PrivateConversation_Serial_IsBumpedByEveryReset()
    {
        var conversation = new PrivateConversation();
        int first = conversation.Serial;
        conversation.Reset();
        Assert.Equal(first + 1, conversation.Serial);
        conversation.Reset();
        Assert.Equal(first + 2, conversation.Serial);
    }
}
