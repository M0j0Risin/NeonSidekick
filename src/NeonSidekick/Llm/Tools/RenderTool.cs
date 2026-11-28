using System.Globalization;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Pdf;
using NeonSidekick.Render;
using NeonSidekick.Web;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// What <c>render_picture</c>, <c>render_chart</c> and <c>render_collage</c> share (2026-11-16, plan sharded-hugging-puppy #9): the picture's
/// width, scale, ground and style read and held to their ranges, the draw through <see cref="PictureRendering"/>, and the save — the kind and
/// the local time it was drawn (<c>diagram-20261128-143012.png</c>, then <c>-2</c> within the same second; 2026-11-28, the a9235f1e review's
/// #13: <c>diagram.png</c>, <c>diagram-2.png</c>… until then) in the profile's images folder under <c>Render output folder</c> (<c>render</c>), never over
/// anything, off the Files tab and told to a private conversation by the images folder's own hook, as the camera's photos are (2026-11-27, the
/// user's ask: no <c>to</c> or <c>overwrite</c> since; the working directory's top until then, and still its <c>render</c> folder where a
/// tool has no images folder). The answer names the file's full path, which the picture tools take. The answer is always the picture fitted for the model beside the line
/// (<see cref="ToolImageResult"/>), made from the bytes drawn: what reaches the model is the turn's picture budget's call, and the
/// transcript's thumbnail reads it. <c>Image tools</c> rules them, offered while a browser is found (the turn's <c>Drawable</c>); not in plan
/// mode. The model's text is held to <see cref="MaxChars"/> as it streams (<see cref="IArgumentCeiling"/>).
/// </summary>
public abstract class RenderTool : FileTool, IArgumentCeiling
{
    public const string WidthArgument = "width";
    public const string ScaleArgument = "scale";
    public const string BackgroundArgument = "background";
    public const string StyleArgument = "style";

    public const int MinWidth = 200;
    public const int MaxWidth = BrowserPictureRenderer.MaxPixels;
    public const double MinScale = 1;
    public const double MaxScale = 3;
    public const double DefaultScale = 2;

    /// <summary>The most characters of arguments a call sends: a runaway stream of SVG or HTML is stopped there.</summary>
    public const int MaxChars = 512 * 1024;

    private static readonly string[] Styles = ["light", "dark"];

    private readonly Func<Settings.AppSettingsData>? _effective;

    private readonly TimeProvider _time;

    /// <param name="effective">The settings, read at each save for <c>Render output folder</c>; null reads its default.</param>
    /// <param name="time">The clock a saved picture's name is stamped from (2026-11-28, #13); null is the system's.</param>
    protected RenderTool(WorkingDirectory files, WorkingDirectory? images, PictureRendering rendering, Func<Settings.AppSettingsData>? effective = null, TimeProvider? time = null) : base(files, images)
    {
        Rendering = rendering ?? throw new ArgumentNullException(nameof(rendering));
        _effective = effective;
        _time = time ?? TimeProvider.System;
    }

    protected PictureRendering Rendering { get; }

    /// <summary>Where the pictures are saved: the images folder, else the working directory.</summary>
    protected WorkingDirectory SaveRoot => Images ?? Files;

    /// <summary>The <c>Render output folder</c> setting as a folder under <see cref="SaveRoot"/> (<c>.</c> for its top), read now.</summary>
    protected string RenderFolder => Camera.CameraCapture.OutputFolder(_effective?.Invoke().RenderOutputFolder ?? Settings.AppSettingsData.DefaultRenderOutputFolder);

    public int MaxArgumentChars => MaxChars;

    /// <summary>The width in CSS pixels: <paramref name="fallback"/> when not given; null with the refusal outside its range.</summary>
    protected static int? ReadWidth(AIFunctionArguments arguments, int fallback, out string? error)
    {
        error = null;
        if (!ToolArguments.TryReadInt32(arguments, WidthArgument, out int? value, out string raw) || value is < MinWidth or > MaxWidth)
        {
            error = ArgumentText.OutOfRange(WidthArgument, raw.Length > 0 ? raw : Shown(value), MinWidth, MaxWidth);
            return null;
        }

        return value ?? fallback;
    }

    /// <summary>The pixels per CSS pixel: <see cref="DefaultScale"/> when not given; null with the refusal outside its range.</summary>
    protected static double? ReadScale(AIFunctionArguments arguments, out string? error)
    {
        error = null;
        if (!ToolArguments.TryReadDouble(arguments, ScaleArgument, out double? value, out string raw) || value is < MinScale or > MaxScale || (value is { } v && !double.IsFinite(v)))
        {
            error = RenderText.BadNumber(ScaleArgument, raw.Length > 0 ? raw : Shown(value), Range(MinScale, MaxScale));
            return null;
        }

        return value ?? DefaultScale;
    }

    /// <summary>
    /// The ground: white when not given, null for <c>transparent</c> (or <c>none</c>, or any color of alpha 0), else the color as the one
    /// parser reads it (2026-11-17, the admin-themes-render review's #55, #210: <c>#rgb</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c> or a name); false
    /// with the refusal for anything else.
    /// </summary>
    protected static bool ReadBackground(AIFunctionArguments arguments, out System.Drawing.Color? background, out string? error)
    {
        error = null;
        string text = ToolArguments.ReadString(arguments, BackgroundArgument).Trim();
        background = System.Drawing.Color.FromArgb(255, 255, 255, 255);
        if (text.Length == 0 || text.Equals("white", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (text.Equals("transparent", StringComparison.OrdinalIgnoreCase) || text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            background = null;
            return true;
        }

        if (text.Equals("black", StringComparison.OrdinalIgnoreCase))
        {
            background = System.Drawing.Color.FromArgb(255, 0, 0, 0);
            return true;
        }

        if (ImageColor.TryParseColor(text, out var color))
        {
            background = color.A == 0 ? null : color;
            return true;
        }

        error = RenderText.BadBackground(text);
        return false;
    }

    /// <summary>The <c>style</c>: true for <c>dark</c>, false for <c>light</c> or none; false with the refusal for anything else (2026-11-17, #58: one reader).</summary>
    protected static bool ReadStyle(AIFunctionArguments arguments, out bool dark, out string? error)
    {
        error = null;
        string text = ToolArguments.ReadString(arguments, StyleArgument).Trim().ToLowerInvariant();
        dark = text == "dark";
        if (text.Length > 0 && Array.IndexOf(Styles, text) < 0)
        {
            error = RenderText.BadChoice(StyleArgument, text, Styles);
            return false;
        }

        return true;
    }

    /// <summary>
    /// The pictures a page names, read as the PDF tools read them (2026-11-17, #42, #46, #52, #165, #184): the working directory, or a full path
    /// in the profile's images folder; <see cref="ImageFile.MaxFileBytes"/> a picture and <see cref="PdfConverter.MaxInlineBytes"/> in all;
    /// what was left out is in <see cref="SandboxPictures.Missed"/> for the answer.
    /// </summary>
    protected SandboxPictures Pictures() => new(Files, Files.Root, PdfConverter.MaxInlineBytes, Images);

    /// <summary>
    /// The picture drawn and saved; the answer line (with <paramref name="notes"/> after it) and the picture, or the refusal. Saved as
    /// <paramref name="kind"/>, a dash and the local time (<see cref="Camera.CameraCapture.Stem"/>) plus <paramref name="extension"/> in
    /// <see cref="RenderFolder"/>, numbered as the camera's and the screenshots' are (#128), off the Files tab (2026-11-27, as
    /// <c>camera_capture</c>'s); the answer and the picture carry its full path. A folder the sandbox refuses is said before anything is
    /// drawn (2026-11-28, #99).
    /// </summary>
    protected async Task<object?> DrawAndSaveAsync(RenderJob job, string kind, string extension, string notes, CancellationToken cancellationToken)
    {
        var root = SaveRoot;
        string stem = kind + "-" + Camera.CameraCapture.Stem(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone));
        string under = Camera.CameraCapture.Under(RenderFolder, stem);
        var where = root.Resolve(under + extension, forWrite: true, out _);
        if (where != FileOutcome.Ok)
        {
            return FileText.Error(where, under + extension, "write", "");
        }

        var drawn = await Rendering.RenderAsync(job, cancellationToken).ConfigureAwait(false);
        if (drawn.MermaidError is { } complaint)
        {
            return RenderText.MermaidError(complaint);
        }

        if (drawn.TooLarge)
        {
            return RenderText.TooLarge;
        }

        if (!drawn.Ok || drawn.Bytes is not { } bytes)
        {
            return drawn.NoBrowser ? drawn.Detail : RenderText.Failed(drawn.Detail);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (written, failed) = MadeFiles.Unlisted(() => ImageOutput.WriteNumbered(root, under, extension, bytes));
        if (failed is not null)
        {
            return failed;
        }

        // A full path even when the read-back resolve is refused (2026-11-28, #111): the answer and the picture tools take full paths.
        string full = root.Resolve(written.Relative, forWrite: false, out string resolved) == FileOutcome.Ok ? resolved : Path.GetFullPath(Path.Join(root.Root, written.Relative));

        // The model's copy from the bytes drawn (#199), not the file read back: a file changed meanwhile can't stand in for it.
        string text = RenderText.Written(full, drawn.Width, drawn.Height, bytes.LongLength, drawn.Cut, drawn.Wide) + notes;
        return ImageFile.TryLoad(bytes, Path.GetFileName(full), out var image, out _) && image is not null
            ? new ToolImageResult(text, [image with { Path = full }])
            : text;
    }

    /// <summary>A number the model sent in range of its type but not of the tool's, as it reads back.</summary>
    protected static string Shown(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static string Range(double min, double max) =>
        min.ToString(CultureInfo.InvariantCulture) + "–" + max.ToString(CultureInfo.InvariantCulture);
}
