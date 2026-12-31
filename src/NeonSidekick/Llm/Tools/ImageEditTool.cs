using System.Drawing;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Settings;
using PhotoSauce.MagicScaler;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>image_edit(path, …)</c> (2026-10-04, the user's ask: resize up and down and convert, then the geometry and effects): every
/// step in one pass through <see cref="ImageEditor"/> — crop, resize, rotate in quarter turns, flip, a colour filter and
/// adjustments, blur, sharpen, a border — then one encode into PNG, JPEG, GIF, BMP, TIFF, or JPEG XL/HEIF where Windows has
/// them. The arguments are flat (a small local model handles that better than nested objects). The picture lands beside the
/// source (or in <c>Image › Edit output</c>) as <c>photo-edited.png</c>, or <c>photo.png</c> for a bare conversion, a
/// <c>-2</c> on a clash; never over a file without <c>overwrite</c>. A file tool: <c>File tools</c> rules it, no confirm (a
/// sandbox write, as <c>write_file</c>'s), not in plan mode. <c>view: true</c> attaches the result as <c>view_image</c> would.
/// Under <c>Image › Edit mode</c> <c>overwrite-original</c> (later on 2026-10-04, the user's call: the setting rules the picture
/// windows' menu and this tool alike) a call with no <c>to</c> replaces the source instead, a format change writing
/// <c>photo.jpg</c> beside it and deleting <c>photo.png</c>; the description says so while the mode is on. A call that asks for
/// nothing but <c>metadata: none</c> on a JPEG, PNG, WebP or GIF (2026-10-05, the user's ask) is a lossless strip through
/// <see cref="MetadataStripper"/>: the container edited, the pixels copied, the source's format and extension kept.
/// </summary>
public sealed class ImageEditTool : FileTool
{
    public const string ToolName = "image_edit";

    public const string ToArgument = "to";
    public const string FormatArgument = "format";
    public const string QualityArgument = "quality";
    public const string MaxKbArgument = "max_kb";
    public const string WidthArgument = "width";
    public const string HeightArgument = "height";
    public const string ScaleArgument = "scale";
    public const string FitArgument = "fit";
    public const string AnchorArgument = "anchor";
    public const string InterpolationArgument = "interpolation";
    public const string CropXArgument = "crop_x";
    public const string CropYArgument = "crop_y";
    public const string CropWidthArgument = "crop_width";
    public const string CropHeightArgument = "crop_height";
    public const string RotateArgument = "rotate";
    public const string FlipArgument = "flip";
    public const string FilterArgument = "filter";
    public const string BrightnessArgument = "brightness";
    public const string ContrastArgument = "contrast";
    public const string SaturationArgument = "saturation";
    public const string HueArgument = "hue";
    public const string TintArgument = "tint";
    public const string TintAmountArgument = "tint_amount";
    public const string BlurArgument = "blur";
    public const string SharpenArgument = "sharpen";
    public const string PadArgument = "pad";
    public const string BackgroundArgument = "background";
    public const string MetadataArgument = "metadata";
    public const string DpiArgument = "dpi";
    public const string ChromaArgument = "chroma";
    public const string ColorsArgument = "colors";
    public const string DitherArgument = "dither";
    public const string InterlaceArgument = "interlace";
    public const string ViewArgument = "view";

    /// <summary>The widest border <c>pad</c> adds.</summary>
    public const int MaxPad = 4096;

    /// <summary>The biggest <c>max_kb</c> (a gigabyte: past it the cap means nothing).</summary>
    public const int MaxMaxKb = 1_000_000;

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "path": { "type": "string", "description": "The picture to edit, relative to the working directory or the full path a saved picture was given (png, jpg, gif, bmp, tiff, webp, heic, jxl…)." },
            "to": { "type": "string", "description": "Where to write: a file path, or a folder for the default name. Default: beside the source (or the user's image output folder) as name-edited.ext, or name.ext for a format change alone." },
            "overwrite": { "type": "boolean", "description": "Replace a file already at the output path, the source included. Default false." },
            "format": { "type": "string", "enum": ["png", "jpeg", "gif", "bmp", "tiff", "jxl", "heif"], "description": "The output format. Default: to's extension, else the source's format when it can be written, else png. webp and avif cannot be written." },
            "quality": { "type": "integer", "minimum": 1, "maximum": 100, "description": "jpeg, jxl or heif quality. Default: the user's setting (90)." },
            "max_kb": { "type": "integer", "minimum": 1, "description": "Make the file at most this many KB: lowers the quality (lossy formats), then the size, until it fits." },
            "width": { "type": "integer", "minimum": 1, "maximum": 32768, "description": "The result's width in pixels. Alone, the height follows the aspect." },
            "height": { "type": "integer", "minimum": 1, "maximum": 32768, "description": "The result's height in pixels. Alone, the width follows the aspect." },
            "scale": { "type": "number", "minimum": 0.01, "maximum": 16, "description": "Resize by a factor instead of width/height: 0.5 halves, 2 doubles." },
            "fit": { "type": "string", "enum": ["contain", "cover", "pad", "stretch", "shrink"], "description": "With both width and height: contain fits inside (default, may enlarge), cover fills and cuts the overflow at anchor, pad fits inside and fills the rest with background, stretch ignores the aspect, shrink is contain that never enlarges." },
            "anchor": { "type": "string", "enum": ["center", "top", "bottom", "left", "right", "top-left", "top-right", "bottom-left", "bottom-right"], "description": "What cover keeps, or where pad puts the picture. Default center." },
            "interpolation": { "type": "string", "enum": ["lanczos", "spline36", "cubic", "linear", "nearest"], "description": "The resize filter. nearest keeps pixel art sharp. Default: a high-quality one." },
            "crop_x": { "type": "integer", "minimum": 0, "description": "Crop first: the left edge, in the source's pixels as it displays." },
            "crop_y": { "type": "integer", "minimum": 0, "description": "Crop: the top edge." },
            "crop_width": { "type": "integer", "minimum": 1, "description": "Crop: the width." },
            "crop_height": { "type": "integer", "minimum": 1, "description": "Crop: the height." },
            "rotate": { "type": "integer", "description": "Turn clockwise by quarter turns: 90, 180 or 270 (-90 is 270, 360 is none); no other angles." },
            "flip": { "type": "string", "enum": ["none", "horizontal", "vertical"], "description": "Mirror, after the turn." },
            "filter": { "type": "string", "enum": ["none", "gray", "sepia", "negative", "polaroid"], "description": "A color preset." },
            "brightness": { "type": "integer", "minimum": -100, "maximum": 100, "description": "Brighter (+) or darker (-)." },
            "contrast": { "type": "integer", "minimum": -100, "maximum": 100, "description": "More (+) or less (-) contrast." },
            "saturation": { "type": "integer", "minimum": -100, "maximum": 100, "description": "More vivid (+) or grayer (-); -100 is grayscale." },
            "hue": { "type": "integer", "minimum": -360, "maximum": 360, "description": "Rotate every color's hue by these degrees: 120 turns red to green." },
            "tint": { "type": "string", "description": "Color the picture toward this color (#rrggbb or a name), keeping light and dark." },
            "tint_amount": { "type": "integer", "minimum": 0, "maximum": 100, "description": "How strong the tint is, in percent. Default 50." },
            "blur": { "type": "number", "minimum": 0, "maximum": 100, "description": "Gaussian blur radius in pixels." },
            "sharpen": { "type": "boolean", "description": "true: sharpen firmly; false: no sharpening at all. Default: a light sharpen after a resize." },
            "pad": { "type": "integer", "minimum": 0, "maximum": 4096, "description": "A border of this many pixels on every side, in background." },
            "background": { "type": "string", "description": "The color for pad, fit pad, and transparency in jpeg/bmp: #rrggbb, #aarrggbb, or a name (white, black, transparent…). Default white." },
            "metadata": { "type": "string", "enum": ["none", "basic", "all"], "description": "What metadata the result keeps: none (default unless the user set otherwise), basic (author, copyright, date taken, camera), all (basic and the GPS location: where it was taken). none with nothing else strips jpeg, png, webp and gif losslessly." },
            "dpi": { "type": "integer", "minimum": 1, "maximum": 10000, "description": "The DPI written into the file, for printing. Default: the source's." },
            "chroma": { "type": "string", "enum": ["auto", "420", "422", "444"], "description": "jpeg only: chroma subsampling. 444 keeps text and sharp color edges crisp." },
            "colors": { "type": "integer", "minimum": 2, "maximum": 256, "description": "png or gif: a palette of at most this many colors, for a much smaller file." },
            "dither": { "type": "string", "enum": ["auto", "none", "diffuse"], "description": "With a palette (gif, or png with colors): dithering." },
            "interlace": { "type": "boolean", "description": "png only: interlaced, so it shows coarse first while loading." },
            "view": { "type": "boolean", "description": "Also attach the written picture to the next message so you can check it." }
          },
          "required": ["path"]
        }
        """);

    private readonly Func<AppSettingsData> _effective;

    /// <param name="images">
    /// The profile's images folder (2026-10-09): a picture there is read by its full path, and its edit written beside it (or wherever
    /// <c>to</c> says, or into <c>Image › Edit output</c>, a folder under this one since 2026-10-10); null = the working directory alone,
    /// the output folder then under it as before.
    /// </param>
    /// <param name="favorites">The loaded profile's picture favorites (2026-11-29): a conversion that replaces its source moves the source's mark
    /// to the new file; null leaves them alone.</param>
    public ImageEditTool(WorkingDirectory files, Func<AppSettingsData> effective, WorkingDirectory? images = null, Func<Favorites.PictureFavorites>? favorites = null) : base(files, images)
    {
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _favorites = favorites;
    }

    private readonly Func<Favorites.PictureFavorites>? _favorites;

    public override string Name => ToolName;

    public override string Description => DescriptionFor(_effective());

    /// <summary><see cref="DescriptionText"/>, and <see cref="ImageText.OverwriteModeSentence"/> after it while <c>Image › Edit mode</c> is <c>overwrite-original</c> (later on 2026-10-04). Pure.</summary>
    public static string DescriptionFor(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return ImageWords.EditModeOf(effective.ImageEditMode) == ImageEditMode.OverwriteOriginal ? DescriptionText + " " + ImageText.OverwriteModeSentence : DescriptionText;
    }

    /// <summary>The description. Pinned.</summary>
    public const string DescriptionText =
        "Edits a picture in the working directory and writes the result as a new file: resize (up or down), crop, rotate by quarter turns, flip, " +
        "color (filter, brightness, contrast, saturation, hue, tint), blur, sharpen, a border, and conversion between png, jpeg, gif, bmp and tiff (jxl and heif where Windows has them; webp and avif read only). " +
        "Every step runs in one pass, in this order: crop, resize, rotate, flip, color, blur, border; then one encode. " +
        "Metadata is dropped unless asked for, the EXIF orientation is baked in, and enlarging is interpolation, not AI. " +
        "metadata: none on its own strips the metadata losslessly from jpeg, png, webp and gif (the pixels are copied, not re-encoded; the orientation is kept; " +
        "data after the picture, such as a motion photo's video, goes too). " +
        "This is the way to resize, convert or touch up pictures: never write a script for it.";

    public override JsonElement JsonSchema => Schema;

    /// <summary>
    /// Where an edit with no <c>to</c> goes when <c>Image › Edit output</c> names a folder (2026-10-10, the user's ask): under the profile's
    /// images folder, <paramref name="imagesRoot"/>, as a full path the tools reach there (the camera's, the screen's and the pasted pictures'
    /// shape); under the working directory, relative, without one (the folder until then). Null for an empty setting: beside the source. Pure.
    /// </summary>
    public static string? OutputFolderFor(string? setting, string? imagesRoot)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return null;
        }

        string folder = setting.Trim();
        return imagesRoot is null ? folder : Path.Combine(imagesRoot, folder.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// The refusal for an edit <c>Image › Edit output</c> would send into one of the app's picture folders or inside one (2026-12-14, review #5 of
    /// the series over 906496a9^..ce6dae73: the settings row refuses such a value, but one saved before the rule was written into, and that
    /// folder's purge emptied it unasked); null otherwise. Only with no <c>to</c>, not in place, and under the profile's images folder (the
    /// purges' only reach).
    /// </summary>
    public static string? OutputFolderRefusal(string to, bool inPlace, string? setting, string? imagesRoot) =>
        to.Length == 0 && !inPlace && imagesRoot is not null && PictureFolders.Problem(setting) is { } clash
            ? ImageText.EditOutputInPictureFolder(PictureFolders.Key(setting), clash.Owner, clash.Inside)
            : null;

    /// <summary>The quality <paramref name="effective"/> holds (<c>Image › Edit quality</c>), clamped. Pure.</summary>
    public static int QualityOf(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return Math.Clamp(effective.ImageEditQuality, AppSettingsData.MinImageEditQuality, AppSettingsData.MaxImageEditQuality);
    }

    /// <summary>
    /// The call's arguments as a request, or the sentence for the first that does not read. <paramref name="metadataDefault"/> is
    /// <c>Image › Keep metadata</c>, used when the call gives none. <paramref name="reencodes"/> says whether an output-only argument
    /// (quality, max_kb, a palette, dpi, chroma, interlace, metadata) was given, so a call with nothing else is still something to do. Pure.
    /// </summary>
    public static (ImageEditRequest? Request, bool Reencodes, string? Error) Read(AIFunctionArguments arguments, ImageMetadataPolicy metadataDefault = ImageMetadataPolicy.None)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string? error = null;
        int? Int(string name, int min, int max)
        {
            if (error is not null)
            {
                return null;
            }

            if (!ToolArguments.TryReadInt32(arguments, name, out int? value, out string raw))
            {
                error = ClockText.BadInteger(name, raw);
                return null;
            }

            if (value is { } n && (n < min || n > max))
            {
                error = ImageText.OutOfRange(name, n.ToString(CultureInfo.InvariantCulture), min, max);
                return null;
            }

            return value;
        }

        double? Number(string name, double min, double max)
        {
            if (error is not null)
            {
                return null;
            }

            if (!ToolArguments.TryReadDouble(arguments, name, out double? value, out string raw))
            {
                error = GenerateImageTool.BadNumber(name, raw);
                return null;
            }

            if (value is { } n && (double.IsNaN(n) || n < min || n > max))
            {
                error = ImageText.OutOfRange(name, n.ToString(CultureInfo.InvariantCulture), min, max);
                return null;
            }

            return value;
        }

        bool? Flag(string name)
        {
            if (error is not null)
            {
                return null;
            }

            if (!ToolArguments.TryReadBoolean(arguments, name, out bool? value, out string raw))
            {
                error = FileText.BadBoolean(name, raw);
            }

            return value;
        }

        T? Word<T>(string name, TryParser<T> parse, string choices) where T : struct
        {
            string text = ToolArguments.ReadString(arguments, name).Trim();
            if (error is not null || text.Length == 0)
            {
                return null;
            }

            if (parse(text, out T value))
            {
                return value;
            }

            error = FileText.BadChoice(name, text, choices);
            return null;
        }

        Color? Colour(string name)
        {
            string text = ToolArguments.ReadString(arguments, name).Trim();
            if (error is not null || text.Length == 0)
            {
                return null;
            }

            if (ImageColor.TryParseColor(text, out var colour))
            {
                return colour;
            }

            error = ImageText.BadColour(name, text);
            return null;
        }

        ImageFormat? format = null;
        string formatText = ToolArguments.ReadString(arguments, FormatArgument).Trim();
        if (formatText.Length > 0 && (format = ImageFormats.ByName(formatText)) is null)
        {
            return (null, false, FileText.BadChoice(FormatArgument, formatText, ImageFormats.Choices));
        }

        int? quality = Int(QualityArgument, 1, 100);
        int? maxKb = Int(MaxKbArgument, 1, MaxMaxKb);
        int? width = Int(WidthArgument, 1, ImageEditor.MaxSide);
        int? height = Int(HeightArgument, 1, ImageEditor.MaxSide);
        double? scale = Number(ScaleArgument, 0.01, 16);
        var fit = Word<ImageFit>(FitArgument, ImageWords.TryParseFit, ImageWords.FitChoices);
        var anchor = Word<ImageAnchor>(AnchorArgument, ImageWords.TryParseAnchor, ImageWords.AnchorChoices);
        string? interpolation = null;
        string interpolationText = ToolArguments.ReadString(arguments, InterpolationArgument).Trim();
        if (error is null && interpolationText.Length > 0 && !ImageWords.TryParseInterpolation(interpolationText, out interpolation))
        {
            error = FileText.BadChoice(InterpolationArgument, interpolationText, ImageWords.InterpolationChoices);
        }

        int? cropX = Int(CropXArgument, 0, int.MaxValue / 2);
        int? cropY = Int(CropYArgument, 0, int.MaxValue / 2);
        int? cropWidth = Int(CropWidthArgument, 1, int.MaxValue / 2);
        int? cropHeight = Int(CropHeightArgument, 1, int.MaxValue / 2);
        int rotate = 0;
        if (error is null)
        {
            if (!ToolArguments.TryReadInt32(arguments, RotateArgument, out int? turn, out string rawTurn))
            {
                error = ImageText.Rotation(rawTurn);
            }
            else if (turn is { } degrees)
            {
                // -90 is 270, 360 is 0; anything not a quarter turn is refused, never rounded.
                if (degrees % 90 != 0)
                {
                    error = ImageText.Rotation(degrees.ToString(CultureInfo.InvariantCulture));
                }

                rotate = ((degrees % 360) + 360) % 360;
            }
        }

        var flip = Word<ImageFlip>(FlipArgument, ImageWords.TryParseFlip, ImageWords.FlipChoices);
        var filter = Word<ImageFilter>(FilterArgument, ImageColor.TryParseFilter, ImageColor.FilterChoices);
        int? brightness = Int(BrightnessArgument, -100, 100);
        int? contrast = Int(ContrastArgument, -100, 100);
        int? saturation = Int(SaturationArgument, -100, 100);
        int? hue = Int(HueArgument, -360, 360);
        var tint = Colour(TintArgument);
        int? tintAmount = Int(TintAmountArgument, 0, 100);
        double? blur = Number(BlurArgument, 0, 100);
        bool? sharpen = Flag(SharpenArgument);
        int? pad = Int(PadArgument, 0, MaxPad);
        var background = Colour(BackgroundArgument);
        var metadata = Word<ImageMetadataPolicy>(MetadataArgument, ImageWords.TryParseMetadata, ImageWords.MetadataChoices);
        int? dpi = Int(DpiArgument, 1, 10_000);
        var chroma = Word<ImageChroma>(ChromaArgument, ImageWords.TryParseChroma, ImageWords.ChromaChoices);
        int? colors = Int(ColorsArgument, 2, 256);
        var dither = Word<DitherMode>(DitherArgument, ImageWords.TryParseDither, ImageWords.DitherChoices);
        bool? interlace = Flag(InterlaceArgument);
        if (error is not null)
        {
            return (null, false, error);
        }

        if (scale is not null && (width is not null || height is not null))
        {
            return (null, false, ImageText.ScaleAndSize);
        }

        Rectangle? crop = null;
        int cropParts = (cropX is null ? 0 : 1) + (cropY is null ? 0 : 1) + (cropWidth is null ? 0 : 1) + (cropHeight is null ? 0 : 1);
        if (cropParts is > 0 and < 4)
        {
            return (null, false, ImageText.CropIncomplete);
        }

        if (cropParts == 4)
        {
            crop = new Rectangle(cropX!.Value, cropY!.Value, cropWidth!.Value, cropHeight!.Value);
        }

        var request = new ImageEditRequest
        {
            Width = width,
            Height = height,
            Scale = scale,
            Fit = fit ?? ImageFit.Contain,
            Anchor = anchor ?? ImageAnchor.Center,
            Interpolation = interpolation,
            Crop = crop,
            Rotate = rotate,
            Flip = flip ?? ImageFlip.None,
            Filter = filter ?? ImageFilter.None,
            Brightness = brightness ?? 0,
            Contrast = contrast ?? 0,
            Saturation = saturation ?? 0,
            Hue = hue ?? 0,
            Tint = tint,
            TintAmount = tintAmount ?? ImageEditor.DefaultTintAmount,
            Blur = blur ?? 0,
            Sharpen = sharpen,
            Pad = pad ?? 0,
            Background = background,
            Format = format,
            Quality = quality,
            MaxKb = maxKb,
            Metadata = metadata ?? metadataDefault,
            Dpi = dpi,
            Chroma = chroma ?? ImageChroma.Auto,
            Colors = colors,
            Dither = dither ?? DitherMode.Auto,
            Interlace = interlace ?? false,
        };
        bool reencodes = quality is not null || maxKb is not null || colors is not null || dpi is not null || chroma is not null || interlace == true || metadata is not null;
        bool stripOnly = metadata == ImageMetadataPolicy.None && !request.ChangesPixels && format is null && quality is null && maxKb is null
            && dpi is null && chroma is null && colors is null && dither is null && interlace != true;
        return (request with { StripOnly = stripOnly }, reencodes, null);
    }

    private delegate bool TryParser<T>(string text, out T value);

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var effective = _effective();
        var (request, reencodes, error) = Read(arguments, ImageWords.MetadataOf(effective.ImageEditMetadata));
        if (request is null)
        {
            return error;
        }

        if (!RequirePath(arguments, PathArgument, out string path, out string pathError))
        {
            return pathError;
        }

        if (ReadOverwrite(arguments, out string raw) is not { } overwrite)
        {
            return FileText.BadBoolean(OverwriteArgument, raw);
        }

        if (ReadFlag(arguments, ViewArgument, out raw) is not { } view)
        {
            return FileText.BadBoolean(ViewArgument, raw);
        }

        string to = ToolArguments.ReadString(arguments, ToArgument).Trim();
        if (FilesFor(to).MentionRefusal(to, ToArgument) is { } mentioned)
        {
            return mentioned;
        }

        // Esc returns the turn (2026-10-22, review I7: the run was awaited bare, so Esc waited out every max_kb try).
        return await Task.Run(() => Edit(path, to, overwrite, view, request, reencodes, effective, cancellationToken), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    // The work, off the turn's thread: read, plan the output, edit, write, and the picture back when asked.
    private object? Edit(string path, string to, bool overwrite, bool view, ImageEditRequest request, bool reencodes, AppSettingsData effective, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var read = FilesFor(path).ReadBytes(path, ImageEditor.MaxSourceBytes);
        if (read.Outcome != FileOutcome.Ok || read.Bytes is null)
        {
            return read.Outcome == FileOutcome.TooBig ? ImageText.SourceTooBig : FileText.Error(read.Outcome, read.Relative, "read", read.Detail);
        }

        var info = ImageEditor.Info(read.Bytes);
        if (info is null)
        {
            return FileText.NotAnImage(read.Relative);
        }

        bool toIsFolder = to.Length > 0 && FilesFor(to).IsExistingDirectory(to);
        if (request.StripOnly && MetadataStripper.ContainerOf(read.Bytes) is { } container
            && (ImageOutput.IntoFolder(to, toIsFolder) || Path.GetExtension(to).Length == 0 || MetadataStripper.Extensions(container).Contains(Path.GetExtension(to), StringComparer.OrdinalIgnoreCase)))
        {
            return Strip(read.Bytes, read.Relative, info, container, to, toIsFolder, overwrite, view, effective, cancellationToken);
        }

        var format = ImageOutput.FormatFor(request.Format, to, toIsFolder, info.MimeType, ImageFormats.CanWrite);
        bool sameFormat = ImageFormats.ByMimeType(info.MimeType) == format;
        if (!request.ChangesPixels && sameFormat && !reencodes && to.Length == 0)
        {
            return ImageText.NothingToDo;
        }

        // Image › Edit mode overwrite-original (later on 2026-10-04): no to, so the result takes the source's place — the same name, or
        // a format change's name beside it with the source deleted after. Image › Edit output is not asked then.
        bool replace = to.Length == 0 && ImageWords.EditModeOf(effective.ImageEditMode) == ImageEditMode.OverwriteOriginal;
        if (OutputFolderRefusal(to, replace, effective.ImageEditOutputFolder, Images?.Root) is { } clash)
        {
            return clash;
        }

        var (target, nameError) = replace && sameFormat
            ? (read.Relative, null)
            : ImageOutput.OutputFor(to, toIsFolder, read.Relative, format, onlyFormatChanged: replace || (!request.ChangesPixels && !sameFormat), replace ? null : OutputFolderFor(effective.ImageEditOutputFolder, Images?.Root));
        if (target is null)
        {
            return nameError;
        }

        bool named = to.Length > 0 && !toIsFolder;
        if (named && FilesFor(target).MentionRefusal(target, ToArgument) is { } mentioned)
        {
            return mentioned;   // with the extension it was given
        }

        if (!overwrite && !replace && ImageOutput.SamePath(target, read.Relative))
        {
            return ImageText.OverwriteSource;
        }

        var (result, editError) = ImageEditor.Apply(read.Bytes, request, format, QualityOf(effective), cancellationToken);
        if (result is null)
        {
            return editError;
        }

        cancellationToken.ThrowIfCancellationRequested();
        // Overwrite-original with a format change whose new name is the source's own (pic.png holding WebP, written as PNG) writes in place and
        // deletes nothing (2026-10-22, review G9: the new file went over the source, which was then deleted: both gone).
        bool samePlace = replace && ImageOutput.SamePath(target, read.Relative);
        var written = Write(target, result.Bytes, replace && (sameFormat || samePlace), named, overwrite);
        if (written.Outcome != FileOutcome.Ok)
        {
            return FileText.Error(written.Outcome, written.Relative, "write", written.Detail);
        }

        string text;
        if (replace && (sameFormat || samePlace))
        {
            text = ImageText.Written(written.Relative, result, request.MaxKb, ImageText.ReplacedVerb);
        }
        else if (replace)
        {
            // The converted picture is written: the source goes now. A refusal leaves both, and says so.
            bool sourceKnown = FilesFor(read.Relative).Resolve(read.Relative, forWrite: false, out string sourceFull) == FileOutcome.Ok;
            var deleted = FilesFor(read.Relative).Delete(read.Relative);
            if (deleted.Outcome == FileOutcome.Ok && sourceKnown && _favorites is not null && FilesFor(written.Relative).Resolve(written.Relative, forWrite: false, out string writtenFull) == FileOutcome.Ok)
            {
                var store = _favorites();
                if (store.Repoint(sourceFull, writtenFull) == Favorites.FavoriteOutcome.Done)   // a favorite follows its converted picture (2026-11-29)
                {
                    _ = store.FillLater();   // its new bytes fingerprinted (review #86)
                }
            }

            text = ImageText.Written(written.Relative, result, request.MaxKb) + (deleted.Outcome == FileOutcome.Ok
                ? ImageText.SourceDeleted(deleted.Relative)
                : ImageText.SourceKept(read.Relative, FileText.Error(deleted.Outcome, deleted.Relative, "delete", deleted.Detail)));
        }
        else
        {
            text = ImageText.Written(written.Relative, result, request.MaxKb);
        }

        return Shown(text, view, written.Relative);
    }

    // The lossless strip (2026-10-05): the container walked, the pixels copied, written where an edit would go — in place under
    // overwrite-original with no to, else photo-edited.jpg (the source's own extension) — with nothing written when there was nothing to take.
    private object? Strip(byte[] source, string relative, ImageInfo info, StripContainer container, string to, bool toIsFolder, bool overwrite, bool view, AppSettingsData effective, CancellationToken cancellationToken)
    {
        var (stripped, error) = MetadataStripper.Strip(source, (int)info.Orientation);
        if (stripped is null)
        {
            return error;
        }

        if (stripped.Removed == MetadataKinds.None)
        {
            return ImageText.NoMetadata(relative);
        }

        bool inPlace = to.Length == 0 && ImageWords.EditModeOf(effective.ImageEditMode) == ImageEditMode.OverwriteOriginal;
        if (OutputFolderRefusal(to, inPlace, effective.ImageEditOutputFolder, Images?.Root) is { } clash)
        {
            return clash;
        }

        string target = inPlace
            ? relative
            : ImageOutput.LosslessOutputFor(to, toIsFolder, relative, MetadataStripper.ExtensionFor(container, relative), OutputFolderFor(effective.ImageEditOutputFolder, Images?.Root));
        if (to.Length > 0 && !toIsFolder && FilesFor(target).MentionRefusal(target, ToArgument) is { } mentioned)
        {
            return mentioned;
        }

        if (!overwrite && !inPlace && ImageOutput.SamePath(target, relative))
        {
            return ImageText.OverwriteSource;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var written = Write(target, stripped.Bytes, inPlace, named: to.Length > 0 && !ImageOutput.IntoFolder(to, toIsFolder), overwrite);
        if (written.Outcome != FileOutcome.Ok)
        {
            return FileText.Error(written.Outcome, written.Relative, "write", written.Detail);
        }

        return Shown(ImageText.Stripped(written.Relative, stripped, source.LongLength, inPlace ? ImageText.ReplacedVerb : "wrote"), view, written.Relative);
    }

    // The bytes written: over the source in place, at a named path (over a file only with overwrite), or under the first free
    // made-up name, -2, -3… (the camera's loop), which never replaces anything — overwrite or not since 2026-10-22 (review G9, the fix
    // plan's mechanism 4: overwrite with no to replaced an unrelated photo.jpg or an earlier photo-edited.png; PdfEditing.Write's rule).
    private WriteResult Write(string target, byte[] bytes, bool inPlace, bool named, bool overwrite)
    {
        var written = WriteUnforgotten(target, bytes, inPlace, named, overwrite);
        if (written.Outcome == FileOutcome.Ok)
        {
            ForgetFingerprint(written.Relative);
        }

        return written;
    }

    private WriteResult WriteUnforgotten(string target, byte[] bytes, bool inPlace, bool named, bool overwrite)
    {
        var files = FilesFor(target);
        if (inPlace)
        {
            return files.WriteBytes(target, bytes, overwrite: true);
        }

        if (named)
        {
            return files.WriteBytes(target, bytes, overwrite);
        }

        WriteResult written;
        int n = 1;
        do
        {
            written = files.WriteBytes(ImageOutput.Numbered(target, n), bytes, overwrite: false);
        }
        while (written.Outcome == FileOutcome.Exists && ++n < 100);
        return written;
    }

    // A favorite whose file was just written (in place, or overwrite onto another favorite's file) loses its old fingerprint, which would find
    // the wrong file, and a fill is queued (2026-11-29, review #13). A no-op for a file that is no favorite.
    private void ForgetFingerprint(string relative)
    {
        if (_favorites is null || FilesFor(relative).Resolve(relative, forWrite: false, out string full) != FileOutcome.Ok)
        {
            return;
        }

        try
        {
            var store = _favorites();
            if (store.ForgetFingerprint(full) == Favorites.FavoriteOutcome.Done)
            {
                _ = store.FillLater();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Diagnostics.DiagnosticLog.Debug("Images", "A favorite's fingerprint could not be dropped: " + ex.Message);
        }
    }

    // The result line, and the written picture attached after it when view asked.
    private object? Shown(string text, bool view, string relative)
    {
        if (!view)
        {
            return text;
        }

        var shown = FilesFor(relative).ReadImage(relative);
        return shown.Outcome == FileOutcome.Ok && shown.Image is { } image
            ? new ToolImageResult(text + "\n" + FileText.Image(shown), [image])
            : text + "\n" + FileText.Image(shown);
    }
}
