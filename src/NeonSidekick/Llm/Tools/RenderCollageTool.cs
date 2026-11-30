using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Render;
using NeonSidekick.Web;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>render_collage(paths | folder, …)</c> (2026-11-16, plan sharded-hugging-puppy #9): pictures laid out in a grid on one picture
/// (<see cref="CollageHtml"/>), read where the picture tools read them — the working directory, or full paths in the profile's images folder,
/// so camera stills and screen captures can go in. Each is fitted to its tile first (<see cref="ImageFile.TryLoad(byte[], string, out ImageAttachment?, out ImageLoadFailure, bool, int)"/>)
/// so the page stays small; a file that is no picture, too large or unreadable is skipped and named with its reason (2026-11-17, the
/// admin-themes-render review's #13, #77). A folder gives its first <see cref="CollageHtml.MaxPictures"/> pictures in natural name order
/// (#102, #137), never this tool's own earlier unnamed collages (#125). Saved as a JPEG (<c>collage-20261128-143012.jpg</c>) in the images folder's render folder,
/// or a PNG with <c>format: png</c> (2026-11-27: <c>to</c> ending in <c>.png</c> until then).
/// </summary>
public sealed class RenderCollageTool(WorkingDirectory files, PictureRendering rendering, WorkingDirectory? images = null, Func<Settings.AppSettingsData>? effective = null, TimeProvider? time = null)
    : RenderTool(files, images, rendering, effective, time)
{
    public const string ToolName = "render_collage";

    public const string FolderArgument = "folder";
    public const string PatternArgument = "pattern";
    public const string ColumnsArgument = "columns";
    public const string CaptionsArgument = "captions";
    public const string TitleArgument = "title";
    public const string FormatArgument = "format";

    /// <summary>The <c>captions</c> word that captions each picture with its file name.</summary>
    public const string NamesWord = "names";

    public const int DefaultWidth = 2400;

    public const int MaxColumns = 12;

    /// <summary>The kind an unnamed collage is saved under (<c>collage-20261128-143012.jpg</c>; <c>collage.jpg</c>, <c>collage-2.jpg</c>… before 2026-11-28).</summary>
    public const string Stem = "collage";

    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png"];

    /// <summary>The <c>format</c> choices (2026-11-27): <c>jpg</c> the default; <c>jpeg</c> is read as <c>jpg</c> (2026-11-28, #42).</summary>
    private static readonly string[] Formats = ["jpg", "png"];

    private static readonly JsonElement Schema = ToolSchema.Parse(
        $$"""
        {
          "type": "object",
          "properties": {
            "paths": { "type": "array", "items": { "type": "string" }, "description": "The pictures in order: relative to the working directory, or full paths of saved pictures. At most {{CollageHtml.MaxPictures}}." },
            "folder": { "type": "string", "description": "Instead of paths: a folder whose pictures go in, by name." },
            "pattern": { "type": "string", "description": "With folder: the file names to take, such as *.jpg or IMG_*. Default every picture." },
            "columns": { "type": "integer", "minimum": 1, "maximum": {{MaxColumns}}, "description": "Pictures per row. Default about square." },
            "captions": { "type": "array", "items": { "type": "string" }, "description": "A caption per picture in order, or [\"names\"] for the file names (so one picture can't be captioned \"names\" itself). Default none." },
            "title": { "type": "string", "description": "A title over the grid." },
            "style": { "type": "string", "enum": ["light", "dark"], "description": "light (default) or dark ground." },
            "format": { "type": "string", "enum": ["jpg", "png"], "description": "jpg (default) or png." },
            "width": { "type": "integer", "minimum": {{MinWidth}}, "maximum": {{MaxWidth}}, "description": "The collage's width in CSS pixels. Default 2400." },
            "scale": { "type": "number", "minimum": 1, "maximum": 3, "description": "Pixels per CSS pixel. Default 2 (held to {{BrowserPictureRenderer.MaxPixels}} pixels a side)." }
          }
        }
        """);

    public override string Name => ToolName;

    public override string Description => RenderText.CollageDescription;

    public override JsonElement JsonSchema => Schema;

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!ToolArguments.TryReadStringList(arguments, PathsArgument, out var paths, out string raw))
        {
            return RenderText.BadList(PathsArgument, raw);
        }

        string folder = ToolArguments.ReadString(arguments, FolderArgument).Trim();
        string pattern = ToolArguments.ReadString(arguments, PatternArgument).Trim();
        paths = [.. paths.Select(p => p.Trim()).Where(p => p.Length > 0)];
        if (paths.Count > 0 && folder.Length > 0)
        {
            return RenderText.OnePictureSource;
        }

        if (pattern.Length > 0 && folder.Length == 0)
        {
            return RenderText.PatternNeedsFolder;
        }

        if (!ToolArguments.TryReadStringList(arguments, CaptionsArgument, out var captions, out raw))
        {
            return RenderText.BadList(CaptionsArgument, raw);
        }

        if (!ToolArguments.TryReadInt32(arguments, ColumnsArgument, out int? columns, out raw) || columns is < 1 or > MaxColumns)
        {
            return ArgumentText.OutOfRange(ColumnsArgument, raw.Length > 0 ? raw : Shown(columns), 1, MaxColumns);
        }

        if (!ReadStyle(arguments, out bool dark, out string? error))
        {
            return error;
        }

        string formatWord = ToolArguments.ReadString(arguments, FormatArgument).Trim().ToLowerInvariant();
        formatWord = formatWord == "jpeg" ? "jpg" : formatWord;
        if (formatWord.Length > 0 && Array.IndexOf(Formats, formatWord) < 0)
        {
            return RenderText.BadChoice(FormatArgument, formatWord, Formats);
        }

        bool png = formatWord == "png";

        if (ReadWidth(arguments, DefaultWidth, out error) is not { } width || ReadScale(arguments, out error) is not { } scale)
        {
            return error;
        }

        var skipped = new List<(string Name, string Reason)>();
        string tail = "";
        if (folder.Length > 0)
        {
            if (Folder(folder, pattern, cancellationToken, out error) is not { } listed)
            {
                return error;
            }

            paths = listed.Paths;
            skipped.AddRange(listed.EarlierCollages.Select(name => (name, RenderText.SkipEarlierCollage)));
            tail = (listed.Found > listed.Paths.Count ? RenderText.FirstPictures(listed.Paths.Count, listed.Found) : "")
                + (listed.ListCut ? RenderText.FolderListCut(WorkingDirectory.MaxResultLimit) : "");
        }

        if (paths.Count == 0)
        {
            return RenderText.NoPictures + RenderText.Skipped(skipped);
        }

        if (paths.Count > CollageHtml.MaxPictures)
        {
            return RenderText.TooManyPictures(CollageHtml.MaxPictures);
        }

        bool names = captions.Count == 1 && captions[0].Trim().Equals(NamesWord, StringComparison.OrdinalIgnoreCase);
        if (!names && captions.Count > 0 && captions.Count != paths.Count)
        {
            return RenderText.CaptionsCount(captions.Count, paths.Count);
        }

        var pictures = new List<(byte[] Bytes, string Name, string? Caption)>(paths.Count);
        for (int i = 0; i < paths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = paths[i];
            string name = Path.GetFileName(path);
            var read = FilesFor(path).ReadBytes(path, ImageFile.MaxFileBytes);
            if (read.Outcome is FileOutcome.TooBig or FileOutcome.ImageTooBig)
            {
                skipped.Add((name, RenderText.SkipTooLarge));
                continue;
            }

            if (read.Outcome == FileOutcome.Failed)
            {
                skipped.Add((name, RenderText.SkipUnreadable(read.Detail)));
                continue;
            }

            // A wrong path (outside, missing, a folder) is the model's to fix, not one to leave out quietly.
            if (read.Outcome != FileOutcome.Ok || read.Bytes is not { } bytes)
            {
                return FileText.Error(read.Outcome, path, "read", read.Detail);
            }

            string? caption = names ? Path.GetFileNameWithoutExtension(path) : captions.Count > 0 ? captions[i] : null;
            pictures.Add((bytes, name, caption));
        }

        return await DrawCollageAsync(pictures, paths.Count, columns, ToolArguments.ReadString(arguments, TitleArgument), dark, png, width, scale, skipped, tail, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/favorites collage</c>'s draw (2026-11-29, the picture favorites plan, gap review G17): the pictures' bytes as the user's own act reads
    /// them (a favorite anywhere), each with its caption, under <paramref name="title"/>, light, as a JPEG at the default width, saved in the
    /// render folder as the tool's are. The tool's answer: a refusal's text, or the picture.
    /// </summary>
    /// <param name="skipped">The skips so far (the caller's reads), filled with the draw's; the answer's text names them all (review #34).</param>
    public Task<object?> CollageAsync(IReadOnlyList<(byte[] Bytes, string Name, string? Caption)> pictures, string? title, CancellationToken cancellationToken, List<(string Name, string Reason)>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (pictures.Count == 0)
        {
            return Task.FromResult<object?>(RenderText.NoPictures);
        }

        if (pictures.Count > CollageHtml.MaxPictures)
        {
            return Task.FromResult<object?>(RenderText.TooManyPictures(CollageHtml.MaxPictures));
        }

        return DrawCollageAsync(pictures, pictures.Count, null, title ?? "", dark: false, png: false, DefaultWidth, DefaultScale, skipped ?? [], "", cancellationToken);
    }

    // The part after the reads, the tool's and the command's (G17): each picture fitted to its tile, the page drawn and saved.
    private async Task<object?> DrawCollageAsync(IReadOnlyList<(byte[] Bytes, string Name, string? Caption)> read, int candidates, int? columns, string title, bool dark, bool png, int width, double scale,
        List<(string Name, string Reason)> skipped, string tail, CancellationToken cancellationToken)
    {
        // Each picture fitted to its tile (#78): the columns first guessed from the candidates, the settled ones after the skips.
        int guess = Math.Min(columns ?? CollageHtml.ColumnsFor(candidates), candidates);
        int Tile(int count) => (int)Math.Clamp(width / (double)count * scale, 64, 4096);
        var kept = new List<(byte[] Bytes, string Name, string? Caption, ImageAttachment Image)>(read.Count);
        foreach (var (bytes, name, caption) in read)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ImageFile.TryLoad(bytes, name, out var image, out var failure, photo: true, maxSide: Tile(guess)) || image is null)
            {
                skipped.Add((name, failure == ImageLoadFailure.TooLarge ? RenderText.SkipTooLarge : RenderText.SkipNotPicture));
                continue;
            }

            kept.Add((bytes, name, caption, image));
        }

        if (kept.Count == 0)
        {
            return RenderText.NoPictures + RenderText.Skipped(skipped);
        }

        int settled = Math.Min(columns ?? CollageHtml.ColumnsFor(kept.Count), kept.Count);   // #181: never more columns than pictures
        var items = new List<CollageItem>(kept.Count);
        foreach (var (bytes, name, caption, image) in kept)
        {
            // Fitted again only when the skips changed the tile, so no picture is drawn larger than it was fitted.
            var fitted = settled != guess && ImageFile.TryLoad(bytes, name, out var again, out _, photo: true, maxSide: Tile(settled)) && again is not null ? again : image;
            items.Add(new CollageItem(fitted.MediaType, fitted.Bytes, caption));
        }

        var format = png ? PictureFormat.Png : PictureFormat.Jpeg;
        string page = CollageHtml.Page(items, settled, title, dark);
        var job = new RenderJob(null, page, format, width, scale, PictureColors.For(dark).GroundColor, Svg: false);
        return await DrawAndSaveAsync(job, Stem, png ? ".png" : ".jpg", RenderText.Skipped(skipped) + tail, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What a folder gives a collage: its first pictures in order, how many it holds, whether its listing stopped, and the earlier collages left out.</summary>
    private sealed record FolderPictures(IReadOnlyList<string> Paths, int Found, bool ListCut, IReadOnlyList<string> EarlierCollages);

    /// <summary>
    /// A folder's pictures (2026-11-17, #102, #125, #133, #137): listed up to <see cref="WorkingDirectory.MaxResultLimit"/>, those
    /// <paramref name="pattern"/> matches (every picture without one) in natural name order, the first <see cref="CollageHtml.MaxPictures"/>
    /// taken. In the render folder (where collages are saved since 2026-11-27) and at the working directory's top (where they were before), the
    /// names a collage is saved under are left out and named, so a collage of either never takes in the last one. Null with the refusal when
    /// the folder can't be listed.
    /// </summary>
    private FolderPictures? Folder(string folder, string pattern, CancellationToken cancellationToken, out string? error)
    {
        error = null;
        var root = FilesFor(folder);
        var listed = root.List(folder, cancellationToken, WorkingDirectory.MaxResultLimit);
        if (listed.Outcome != FileOutcome.Ok)
        {
            error = FileText.Error(listed.Outcome, folder, "list", listed.Detail);
            return null;
        }

        bool top = false;
        if (root.Resolve(folder, forWrite: false, out string full) == FileOutcome.Ok)
        {
            string here = Path.TrimEndingDirectorySeparator(full);
            var rule = CaseRule.Comparison(root.Root);
            // The render folder whichever root listed it (2026-11-28, #30): a full path into the images folder lists through it too.
            top = (ReferenceEquals(root, Files) && string.Equals(here, Path.TrimEndingDirectorySeparator(root.Root), rule))
                || (SaveRoot.Resolve(RenderFolder, forWrite: false, out string render) == FileOutcome.Ok
                    && string.Equals(here, Path.TrimEndingDirectorySeparator(render), rule));
        }

        var earlier = new List<string>();
        var pictures = new List<string>();
        foreach (var entry in listed.Entries)
        {
            if (entry.IsDirectory || !ImageFile.IsImagePath(entry.Name) || (pattern.Length > 0 && !PathGlob.MatchSegment(pattern, entry.Name)))
            {
                continue;
            }

            if (top && IsEarlierCollage(entry.Name))
            {
                earlier.Add(entry.Name);
                continue;
            }

            pictures.Add(entry.Name);
        }

        var ordered = pictures.OrderBy(n => n, NaturalComparer.Instance).ThenBy(n => n, StringComparer.Ordinal).ToList();
        return new FolderPictures(
            [.. ordered.Take(CollageHtml.MaxPictures).Select(name => Path.Join(folder, name))],
            ordered.Count,
            listed.Truncated,
            earlier);
    }

    /// <summary>
    /// Whether <paramref name="name"/> is one an unnamed collage is saved under, as .jpg, .jpeg or .png: <c>collage</c>, or <c>collage-</c>
    /// followed by digits and dashes (<c>collage-20261128-143012</c>, <c>collage-20261128-143012-2</c>, and the older <c>collage-2</c>).
    /// </summary>
    public static bool IsEarlierCollage(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string extension = Path.GetExtension(name);
        if (!Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        string stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Equals(Stem, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return stem.Length > Stem.Length + 1 && stem.StartsWith(Stem + "-", StringComparison.OrdinalIgnoreCase)
            && stem[(Stem.Length + 1)..] is var rest && rest.All(c => char.IsAsciiDigit(c) || c == '-') && char.IsAsciiDigit(rest[0]) && char.IsAsciiDigit(rest[^1]);
    }
}
