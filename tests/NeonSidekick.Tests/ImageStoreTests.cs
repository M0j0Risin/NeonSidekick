using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The profile's images folder (2026-10-09, the user's ask: the camera's, the screen's, ComfyUI's and the pasted pictures kept out of the
/// working directory): a <see cref="WorkingDirectory"/> naming its paths in full, the picture tools reaching it by those paths and
/// nothing else outside the sandbox, and the saved paste's label.
/// </summary>
public sealed class ImageStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _imagesRoot;
    private readonly WorkingDirectory _files;
    private readonly WorkingDirectory _images;
    private readonly AppSettingsData _settings = new();

    public ImageStoreTests()
    {
        _root = Path.Combine(_dir, "files");
        _imagesRoot = Path.Combine(_dir, "images");
        _files = new WorkingDirectory(() => _root, new ManualTimeProvider());
        _images = new WorkingDirectory(() => _imagesRoot, new ManualTimeProvider(), WorkingDirectoryOptions.Images);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static AIFunctionArguments Args(params (string Name, object? Value)[] values) => new(values.ToDictionary(v => v.Name, v => v.Value));

    private string Picture(string root, string relative)
    {
        string full = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, SmokeChecks.SolidBmp(8, 6));
        return full;
    }

    [Fact]
    public void TheImagesFolder_NamesItsPathsInFull_AndAFullPathInsideResolves()
    {
        var written = _images.WriteBytes(Path.Combine("camera", "a.jpg"), [1, 2, 3], overwrite: false);

        string full = Path.Combine(_imagesRoot, "camera", "a.jpg");
        Assert.Equal(FileOutcome.Ok, written.Outcome);
        Assert.Equal(full, written.Relative);   // what the model is given, and passes back
        Assert.Equal(FileOutcome.Ok, _images.Resolve(full, forWrite: false, out string resolved));
        Assert.Equal(full, resolved);
        Assert.Equal(Path.Combine(_imagesRoot, "camera") + Path.DirectorySeparatorChar, _images.Relative(Path.Combine(_imagesRoot, "camera"), isDirectory: true));
        Assert.Equal(_imagesRoot, _images.Relative(_imagesRoot));
        Assert.Equal(FileOutcome.OutsideRoot, _images.Resolve(Path.Combine(_imagesRoot, "..", "files", "x.png"), forWrite: false, out _));
        Assert.Equal("a.txt", _files.Relative(Path.Combine(_root, "a.txt")));   // the sandbox keeps its relative names
    }

    [Fact]
    public void Contains_IsAFullPathAtOrUnderTheRoot_BySpelling()
    {
        Assert.True(_images.Contains(Path.Combine(_imagesRoot, "comfy", "x.png")));
        Assert.True(_images.Contains(_imagesRoot));
        Assert.True(_images.Contains(" " + Path.Combine(_imagesRoot, "x.png") + " "));
        Assert.False(_images.Contains(Path.Combine("comfy", "x.png")));   // relative: never
        Assert.False(_images.Contains(_imagesRoot + "2"));                       // a sibling that starts the same
        Assert.False(_images.Contains(Path.Combine(_imagesRoot, "..", "files", "x.png")));
        Assert.False(_images.Contains(""));
    }

    [Fact]
    public void FileToolFor_PicksTheImagesFolder_OnlyForAFullPathInIt_TheWorkingDirectoryFirst()
    {
        Assert.Same(_images, FileTool.For(_files, _images, Path.Combine(_imagesRoot, "a.png")));
        Assert.Same(_files, FileTool.For(_files, _images, "a.png"));
        Assert.Same(_files, FileTool.For(_files, _images, Path.Combine(_dir, "elsewhere", "a.png")));   // refused by the sandbox, as before
        Assert.Same(_files, FileTool.For(_files, null, Path.Combine(_imagesRoot, "a.png")));

        // A working directory inside the images folder is asked first.
        var nested = new WorkingDirectory(() => Path.Combine(_imagesRoot, "work"), new ManualTimeProvider());
        Assert.Same(nested, FileTool.For(nested, _images, Path.Combine(_imagesRoot, "work", "a.png")));
        Assert.Same(_images, FileTool.For(nested, _images, Path.Combine(_imagesRoot, "a.png")));
    }

    [Fact]
    public async Task ViewImage_ReadsAFullPathInTheImagesFolder_ARelativeOneInTheSandbox_AndNothingElseOutside()
    {
        if (!ImageCodecs.Available)
        {
            return;
        }

        string saved = Picture(_imagesRoot, Path.Combine("camera", "shot.bmp"));
        Picture(_root, "local.bmp");
        string outside = Picture(Path.Combine(_dir, "elsewhere"), "x.bmp");
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];
        var view = tools.Single(t => t.Name == ViewImageTool.ToolName);

        var shown = Assert.IsType<ToolImageResult>(await view.InvokeAsync(Args(("paths", new[] { saved, "local.bmp", outside }))));

        Assert.Equal(2, shown.Images.Count);
        Assert.Contains(saved, shown.Text, StringComparison.Ordinal);
        Assert.Contains(FileText.OutsideRoot(outside), shown.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImageEdit_OnASavedPicture_WritesBesideIt_OrIntoTheOutputFolder_UnderTheImagesFolder()
    {
        if (!ImageCodecs.Available)
        {
            return;
        }

        string saved = Picture(_imagesRoot, Path.Combine("comfy", "pony-5.bmp"));
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];
        var edit = tools.Single(t => t.Name == ImageEditTool.ToolName);
        var info = tools.Single(t => t.Name == ImageInfoTool.ToolName);

        string described = ToolAnswers.Text(await info.InvokeAsync(Args(("path", saved))));
        Assert.StartsWith(saved, described, StringComparison.Ordinal);

        string beside = ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 90))));
        Assert.True(File.Exists(Path.Combine(_imagesRoot, "comfy", "pony-5-edited.bmp")), beside);
        Assert.Contains(Path.Combine(_imagesRoot, "comfy", "pony-5-edited.bmp"), beside, StringComparison.Ordinal);

        // The setting names a folder under the images folder since 2026-10-10 (the user's ask; a working-directory one until then),
        // the answer its full path; a picture in the working directory goes there too.
        _settings.ImageEditOutputFolder = "edited";
        string into = ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 180))));
        Assert.True(File.Exists(Path.Combine(_imagesRoot, "edited", "pony-5-edited.bmp")), into);
        Assert.Contains(Path.Combine(_imagesRoot, "edited", "pony-5-edited.bmp"), into, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, "edited")), into);
        Picture(_root, "cat.bmp");
        string fromSandbox = ToolAnswers.Text(await edit.InvokeAsync(Args(("path", "cat.bmp"), ("rotate", 90))));
        Assert.True(File.Exists(Path.Combine(_imagesRoot, "edited", "cat-edited.bmp")), fromSandbox);
        Assert.Contains("output into " + Path.Combine(_imagesRoot, "edited"), ToolAnswers.Text(await info.InvokeAsync(Args(("path", saved)))), StringComparison.Ordinal);
    }

    /// <summary>
    /// An <c>Image › Edit output</c> saved inside one of the app's picture folders before the row refused it is refused by the tool too (2026-12-14,
    /// review #5 of the series over 906496a9^..ce6dae73): the camera's purge emptied it unasked. Both write paths, a re-encode and a lossless
    /// strip; a <c>to</c> still writes, and <c>edited</c> still takes the edits.
    /// </summary>
    [Fact]
    public async Task ImageEdit_AnOutputFolderInsideAPictureFolder_IsRefused_AndNothingIsWritten()
    {
        if (!ImageCodecs.Available)
        {
            return;
        }

        string saved = Picture(_imagesRoot, Path.Combine("comfy", "pony-5.bmp"));
        string geo = Path.Combine(_imagesRoot, "comfy", "geo.jpg");
        File.WriteAllBytes(geo, ImageFixtures.ExifJpeg());
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];
        var edit = tools.Single(t => t.Name == ImageEditTool.ToolName);

        _settings.ImageEditOutputFolder = "camera/edits";
        string refusal = NeonSidekick.Images.ImageText.EditOutputInPictureFolder("camera/edits", NeonSidekick.Images.PictureFolders.Fixed[0].Owner, inside: true);
        Assert.Equal(refusal, ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 90)))));
        Assert.Equal(refusal, ToolAnswers.Text(await edit.InvokeAsync(Args(("path", geo), ("metadata", "none")))));
        Assert.False(Directory.Exists(Path.Combine(_imagesRoot, "camera")));
        Assert.Equal("Error: Image › Edit output (camera/edits) is inside the folder of the camera's photos (camera), which its purge empties; change it in /settings, or give \"to\"", refusal);

        _settings.ImageEditOutputFolder = "Camera";
        Assert.StartsWith("Error: Image › Edit output (Camera) is the folder of the camera's photos", ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 90)))), StringComparison.Ordinal);

        string named = ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 90), ("to", Path.Combine(_imagesRoot, "comfy", "turned.bmp")))));
        Assert.True(File.Exists(Path.Combine(_imagesRoot, "comfy", "turned.bmp")), named);

        _settings.ImageEditOutputFolder = "edited";
        string into = ToolAnswers.Text(await edit.InvokeAsync(Args(("path", saved), ("rotate", 90))));
        Assert.True(File.Exists(Path.Combine(_imagesRoot, "edited", "pony-5-edited.bmp")), into);
    }

    [Fact]
    public async Task SearchFiles_ListsTheImagesFolder_ByItsFullPath_NewestFirst_InFullPaths()
    {
        // The model's own call (2026-10-09): the newest pictures by order modified, the folder named in full.
        var time = new ManualTimeProvider();
        string older = Picture(_imagesRoot, Path.Combine("comfy", "old.bmp"));
        string newer = Picture(_imagesRoot, Path.Combine("camera", "new.bmp"));
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 10, 9, 0, 0, 0, DateTimeKind.Utc));
        Picture(_root, "local.bmp");
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];
        var search = tools.Single(t => t.Name == SearchFilesTool.ToolName);

        string recent = ToolAnswers.Text(await search.InvokeAsync(Args(("path", _imagesRoot), ("order", "modified"), ("limit", 5))));
        int at = recent.IndexOf(newer, StringComparison.Ordinal);
        Assert.True(at >= 0, recent);
        Assert.True(at < recent.IndexOf(older, StringComparison.Ordinal), recent);
        Assert.DoesNotContain("local.bmp", recent, StringComparison.Ordinal);

        string found = ToolAnswers.Text(await search.InvokeAsync(Args(("path", Path.Combine(_imagesRoot, "camera")), ("files", "*.bmp"))));
        Assert.Contains(newer, found, StringComparison.Ordinal);
        Assert.DoesNotContain(older, found, StringComparison.Ordinal);

        // A relative path is still the working directory's, and a full path elsewhere is still refused.
        Assert.Contains("local.bmp", ToolAnswers.Text(await search.InvokeAsync(Args(("files", "*.bmp")))), StringComparison.Ordinal);
        Assert.Equal(FileText.Missing("images\\"), ToolAnswers.Text(await search.InvokeAsync(Args(("path", "images")))).Replace('/', '\\'));
        string elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        Assert.StartsWith("Error: ", ToolAnswers.Text(await search.InvokeAsync(Args(("path", elsewhere)))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FileInfo_ReadsAFullPathInTheImagesFolder()
    {
        string saved = Picture(_imagesRoot, Path.Combine("pasted", "p.bmp"));
        var info = new FileInfoTool(_files, _images);

        string answer = ToolAnswers.Text(await info.InvokeAsync(Args(("path", saved))));

        Assert.DoesNotContain("Error", answer, StringComparison.Ordinal);
        Assert.Contains(saved, answer, StringComparison.Ordinal);
        Assert.StartsWith("Error: ", new FileInfoTool(_files).Describe(saved), StringComparison.Ordinal);   // without the folder, as before
    }

    /// <summary>
    /// <c>open</c> on a full path in the images folder (2026-10-11, code review: its description sends the model there to show a
    /// picture, and the app's own pictures live in that folder): the picture opener gets it, and the description names the folder.
    /// </summary>
    [Fact]
    public async Task Open_OpensAFullPathInTheImagesFolder()
    {
        string saved = Picture(_imagesRoot, Path.Combine("comfy", "c.bmp"));
        _files.ImagesFolder = () => _imagesRoot;
        var pictures = new List<string>();
        var opened = new List<string>();
        var tools = ChatScreen.FileTools(_files, () => true, opened.Add, () => _settings, images: _images, openPicture: path => { pictures.Add(path); return FileText.InPictureViewer; });
        var open = tools.Single(t => t.Name == OpenTool.ToolName);

        string answer = ToolAnswers.Text(await open.InvokeAsync(Args(("path", saved))));

        Assert.DoesNotContain("Error", answer, StringComparison.Ordinal);
        Assert.Equal(new[] { saved }, pictures);
        Assert.Empty(opened);
        Assert.Contains(FileText.ImagesFolderInfoSentence(_images.Root), open.Description, StringComparison.Ordinal);
        Assert.Contains("or a full path in the user's images folder", open.JsonSchema.GetRawText(), StringComparison.Ordinal);

        // Code review, later that day: there only pictures and folders open, never a file the shell would run.
        string script = Path.Combine(_imagesRoot, "comfy", "run.bat");
        File.WriteAllText(script, "echo hi");
        Assert.Equal(FileText.OpenImagesFolderNotPicture(script), ToolAnswers.Text(await open.InvokeAsync(Args(("path", script)))));
        Assert.Empty(opened);
        Assert.DoesNotContain("Error", ToolAnswers.Text(await open.InvokeAsync(Args(("path", Path.Combine(_imagesRoot, "comfy"))))), StringComparison.Ordinal);
        Assert.Equal(new[] { Path.Combine(_imagesRoot, "comfy") }, opened);

        // Code review, later still: a picture image_edit writes and the viewer cannot read (TIFF, JXL, HEIF) is a picture too.
        opened.Clear();
        pictures.Clear();
        string tiff = Path.Combine(_imagesRoot, "comfy", "photo-edited.tiff");
        File.WriteAllBytes(tiff, [0x49, 0x49, 0x2A, 0x00]);
        Assert.DoesNotContain("Error", ToolAnswers.Text(await open.InvokeAsync(Args(("path", tiff)))), StringComparison.Ordinal);
        Assert.Equal(new[] { tiff }, opened.Concat(pictures));   // the registered app on Windows, the viewer on macOS (it reads TIFF there)
        opened.Clear();
        pictures.Clear();

        // Without the folder, the refusal sends the model to the tools that say they reach it, not to open itself.
        var bare = new OpenTool(_files, opened.Add);
        Assert.Equal(FileText.InImagesFolder(saved), bare.Describe(saved));
        Assert.DoesNotContain("images folder", bare.JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDescriptions_NameTheImagesFolder_OnlyWhileItIsOffered()
    {
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];
        string root = _images.Root;

        Assert.Equal(SearchFilesTool.DescriptionText + " " + FileText.ImagesFolderSearchSentence(root), tools.Single(t => t.Name == SearchFilesTool.ToolName).Description);
        Assert.Equal(FileInfoTool.DescriptionText + " " + FileText.ImagesFolderInfoSentence(root), tools.Single(t => t.Name == FileInfoTool.ToolName).Description);
        Assert.Contains("full path in the user's images folder", tools.Single(t => t.Name == SearchFilesTool.ToolName).JsonSchema.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("full path in the user's images folder", tools.Single(t => t.Name == FileInfoTool.ToolName).JsonSchema.GetRawText(), StringComparison.Ordinal);
        if (ImageCodecs.Available)
        {
            var view = tools.Single(t => t.Name == ViewImageTool.ToolName);
            Assert.Equal(ViewImageTool.Describe(_settings.FileViewImageMaxPerCall, root), view.Description);
            Assert.Contains("(in the user's images folder, " + root + "; search_files lists it by that full path)", view.Description, StringComparison.Ordinal);
        }

        // Without the folder: the old words, no path in them.
        Assert.Equal(SearchFilesTool.DescriptionText, new SearchFilesTool(_files, () => _settings).Description);
        Assert.Equal(FileInfoTool.DescriptionText, new FileInfoTool(_files).Description);
        Assert.DoesNotContain("images folder", new FileInfoTool(_files).JsonSchema.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("images folder", ViewImageTool.Describe(4), StringComparison.Ordinal);
        Assert.Equal(
            "The user's images folder, C:\\p\\images, where camera, screen, generate_image and pasted pictures are saved, is outside the working directory: " +
            "give its full path (or a subfolder's) as path to list or search it, with order modified for the newest; its results are full paths, which the picture tools (view_image, image_info, image_edit, while Image tools is on) take.",
            FileText.ImagesFolderSearchSentence("C:\\p\\images"));
        Assert.Equal("A full path in the user's images folder (C:\\p\\images) works too.", FileText.ImagesFolderInfoSentence("C:\\p\\images"));
    }

    [Fact]
    public async Task TheOtherFileTools_RefuseTheImagesFolder_NamingTheToolsThatReachIt()
    {
        string saved = Picture(_imagesRoot, Path.Combine("comfy", "a.bmp"));
        string elsewhere = Path.Combine(_dir, "elsewhere", "x.txt");
        _files.ImagesFolder = () => _imagesRoot;
        var tools = (IReadOnlyList<AIFunction>)[.. ChatScreen.FileTools(_files, () => true, _ => { }, () => _settings, images: _images), .. ChatScreen.ImageTools(_files, () => _settings, _images)];

        Assert.Equal(FileOutcome.InImagesFolder, _files.Resolve(saved, forWrite: false, out _));
        Assert.Equal(FileOutcome.InImagesFolder, _files.Resolve(_imagesRoot, forWrite: false, out _));
        Assert.Equal(FileOutcome.OutsideRoot, _files.Resolve(elsewhere, forWrite: false, out _));
        Assert.Equal(FileOutcome.OutsideRoot, _files.Resolve(_imagesRoot + "2", forWrite: false, out _));   // a sibling that starts the same

        Assert.Equal(FileText.InImagesFolder(saved), ToolAnswers.Text(await tools.Single(t => t.Name == ReadFileTool.ToolName).InvokeAsync(Args(("path", saved)))));
        Assert.Equal(FileText.InImagesFolder(saved), ToolAnswers.Text(await tools.Single(t => t.Name == DeleteTool.ToolName).InvokeAsync(Args(("path", saved)))));
        Assert.True(File.Exists(saved));   // the listing is read-only: nothing else reaches the folder
        Assert.Equal(FileText.OutsideRoot(elsewhere), ToolAnswers.Text(await tools.Single(t => t.Name == ReadFileTool.ToolName).InvokeAsync(Args(("path", elsewhere)))));

        // Without the hook, every refusal is the old one.
        _files.ImagesFolder = null;
        Assert.Equal(FileOutcome.OutsideRoot, _files.Resolve(saved, forWrite: false, out _));
        Assert.Equal(
            "Error: 'C:\\p\\images\\a.png' is in the user's images folder, outside the working directory, and this tool cannot reach it; the tools that can say so in their descriptions (a full path in the user's images folder, or a saved picture's full path)",
            FileText.InImagesFolder("C:\\p\\images\\a.png"));
    }

    [Fact]
    public void SavedLabel_AndBackAgain_ArePinned()
    {
        string path = Path.Combine(_imagesRoot, "pasted", "pasted-20261009-142233.png");
        Assert.Equal("[Image #2, saved as " + path + "]", PasteBlocks.SavedLabel(2, path));
        Assert.Equal("see [Image #2] and [Image #3]", PasteBlocks.WithoutSavedPaths("see " + PasteBlocks.SavedLabel(2, path) + " and " + PasteBlocks.SavedLabel(3, "x.png")));
        Assert.Equal("[Image #2] stays", PasteBlocks.WithoutSavedPaths("[Image #2] stays"));
        // A picture from a file (2026-11-23): named in the sent text, put back the same way.
        Assert.Equal(@"[Image #4, from C:\pics\cat.png]", PasteBlocks.FileLabel(4, @"C:\pics\cat.png"));
        Assert.Equal("see [Image #4] and [Image #2]", PasteBlocks.WithoutSavedPaths("see " + PasteBlocks.FileLabel(4, @"C:\pics\cat.png") + " and " + PasteBlocks.SavedLabel(2, path)));
    }

    /// <summary>
    /// The last-7 review's #1: a label's path may hold a ']' of its own, and is read up to its image extension, as an attached PDF's label
    /// is; every extension a picture can be saved or attached with, on every system (a Web UI attachment's .jxl, a Mac's .heic read here).
    /// </summary>
    [Fact]
    public void ASavedLabel_WithABracketInItsPath_ReadsBackWhole_ForEveryImageExtension()
    {
        Assert.Equal("see [Image #1] then", PasteBlocks.WithoutSavedPaths("see " + PasteBlocks.FileLabel(1, @"C:\shots\[old]\cat [v2].png") + " then"));
        Assert.Equal("[Image #2] and [Image #3]", PasteBlocks.WithoutSavedPaths(PasteBlocks.SavedLabel(2, "/Users/me/web-1.jxl") + " and " + PasteBlocks.SavedLabel(3, "/Users/me/IMG_1.HEIC")));
        foreach (string extension in Images.ImageIOFormats.All.SelectMany(f => f.Extensions))
        {
            Assert.Equal("[Image #7]", PasteBlocks.WithoutSavedPaths(PasteBlocks.SavedLabel(7, @"C:\a]b\pic" + extension)));
        }

        // Not a picture's path: left as it is.
        Assert.Equal("[Image #8, from C:\\notes.txt]", PasteBlocks.WithoutSavedPaths("[Image #8, from C:\\notes.txt]"));
    }

    [Fact]
    public void PasteBlocks_KnowAClipboardPicture_FromADroppedFile_AndRememberWhereItWasSaved()
    {
        var pastes = new PasteBlocks();
        var clip = new ImageAttachment("clipboard-1.png", [1], ImageFile.Png, 1, 1);
        var dropped = new ImageAttachment("photo.png", [2], ImageFile.Png, 1, 1);
        pastes.AddImage(clip, original: [9, 9]);
        pastes.AddImage(dropped, sourcePath: Path.Combine(_dir, "photo.png"));

        Assert.Equal(1, pastes.NumberOf(clip));
        Assert.Equal(2, pastes.NumberOf(dropped));
        Assert.Null(pastes.NumberOf(clip with { Path = "x" }));   // the very attachment, not an equal one
        Assert.True(pastes.IsClipboard(1));
        Assert.False(pastes.IsClipboard(2));
        Assert.Null(pastes.SavedPath(1));
        Assert.Null(pastes.Original(1)!.Path);

        pastes.MarkSaved(1, Path.Combine(_imagesRoot, "pasted", "p.png"));

        Assert.Equal(Path.Combine(_imagesRoot, "pasted", "p.png"), pastes.SavedPath(1));
        Assert.Equal(Path.Combine(_imagesRoot, "pasted", "p.png"), pastes.Original(1)!.Path);
        Assert.Equal([9, 9], pastes.Original(1)!.Bytes);
    }

    [Fact]
    public void TheImagesFolder_IsUnderTheProfile()
    {
        Assert.Equal("images", AppSettings.ImagesFolderName);
        Assert.Equal("pasted", AppSettingsData.PastedFolderName);
        Assert.True(WorkingDirectoryOptions.Images.FullPaths);
        Assert.False(WorkingDirectoryOptions.Sandbox.FullPaths);
    }
}
