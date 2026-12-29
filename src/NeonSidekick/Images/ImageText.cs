using System.Drawing;
using System.Globalization;
using NeonSidekick.Files;
using PhotoSauce.MagicScaler;

namespace NeonSidekick.Images;

/// <summary>
/// The sentences <c>image_info</c> and <c>image_edit</c> answer with (2026-10-04): pure statics, pinned. Every error starts with
/// <c>Error:</c>, as the file tools' do. Invariant culture throughout.
/// </summary>
public static class ImageText
{
    // ── The retired picture-folder settings (2026-12-14, review #11 of 5a6f1b2d^..2b13ccb0) ──

    public const string RetiredCameraWhat = "the camera's photos";

    public const string RetiredScreenWhat = "the screenshots";

    public const string RetiredPastedWhat = "the pasted pictures";

    public const string RetiredRenderWhat = "the rendered pictures";

    public const string RetiredComfyWhat = "the ComfyUI pictures";

    /// <summary>
    /// A start notice: a profile whose retired folder setting named another folder (empty: the images folder itself). Its old pictures stay
    /// there, outside <i>Keep in sessions</i> and the purges. Pinned.
    /// </summary>
    public static string RetiredPictureFolder(string profile, string what, string old, string folder) =>
        "Profile " + profile + ": " + what + " now go to images/" + folder + "; "
        + (old.Length == 0 ? "the images folder itself" : "images/" + old)
        + ", set before, is no longer covered by Keep in sessions or the purges: move its pictures or delete them.";

    // ── /pasted (2026-11-28, the a9235f1e review's #20/#86: out of PastedCommand) ──

    public const string PastedBrowseNote = "the pasted pictures in a pane: a list with a preview";

    public const string PastedViewNote = "open the picture viewer on the pasted pictures' folder";

    public const string PastedThumbsNote = "open the pasted pictures' folder as thumbnails";

    /// <summary>Everything in the folder goes, the Web UI's PDFs too (#86).</summary>
    public const string PastedPurgeNote = "delete everything in the pasted pictures' folder";

    /// <summary>Bare <c>/pasted</c>, or a word it does not know.</summary>
    public const string PastedUsage = "Usage: /pasted browse|view|thumbs|purge";

    /// <summary>Headless's refusal.</summary>
    public const string PastedNeedsScreen = "/pasted needs the screen: its windows and the purge's question are the interactive app's.";

    public const string SourceTooBig = "Error: the picture is over 200 MB or 100 megapixels; too large to edit";
    public const string NotAnImage = "Error: the file could not be read as a picture";
    public const string ScaleAndSize = "Error: give \"scale\" or \"width\"/\"height\", not both";
    public const string NothingToDo = "Error: nothing to do: give a size, crop, rotate, flip, a color step, pad, or a format to convert to";
    public const string NoPathError = "Error: give \"path\" (one picture) or \"paths\" (several)";
    public const string CropIncomplete = "Error: a crop needs all four of crop_x, crop_y, crop_width and crop_height";
    public const string OverwriteSource = "Error: that would write over the source picture; pass \"overwrite\": true to replace it, or give another \"to\"";

    /// <summary>
    /// An edit <c>Image › Edit output</c> would send into one of the app's picture folders, or inside one (2026-12-14, review #5 of the series over
    /// 906496a9^..ce6dae73): a value saved before the settings row refused it, whose folder the owner's purge and <c>/clear pictures</c> empty. Pinned.
    /// </summary>
    public static string EditOutputInPictureFolder(string folder, string owner, bool inside) =>
        "Error: Image › Edit output (" + folder + ") is " + (inside ? "inside the folder of " : "the folder of ") + owner
        + ", which its purge empties; change it in /settings, or give \"to\"";

    /// <summary>
    /// <c>image_edit</c>'s description's last sentence while <c>Image › Edit mode</c> is <c>overwrite-original</c> (later on 2026-10-04,
    /// the user's call). Pinned.
    /// </summary>
    public const string OverwriteModeSentence =
        "The user's Image edit mode is overwrite-original: without to, the result replaces the source picture, and a format change writes name.newext and deletes the source.";

    /// <summary>
    /// A new picture's save that found every name taken, <paramref name="first"/> through its <c>-<paramref name="last"/></c> (2026-10-27,
    /// the review): its own words, not the file tools' "call again with overwrite true", which no picture save offers. Pinned.
    /// </summary>
    public static string NoFreeName(string first, int last) =>
        "Error: " + first + " and its numbered names to -" + last.ToString(CultureInfo.InvariantCulture) + " are all taken; move or delete some of them";

    /// <summary>A menu edit on a picture that is no longer there (2026-10-04, the picture windows' menu). Pinned.</summary>
    public static string Gone(string name) => "Error: " + name + " is no longer there";

    /// <summary>A Fit preset on a picture already within it: nothing written. Pinned.</summary>
    public static string AlreadyFits(int side, int width, int height) =>
        "Error: the picture is " + Size(width, height) + ", already within " + N(side) + " px; nothing was written";

    /// <summary>A conversion to the format the picture already has: nothing written. Pinned.</summary>
    public static string AlreadyFormat(ImageFormat format) => "Error: the picture is already " + format.Label + "; nothing was written";

    /// <summary>A size cap the file is already under: nothing written. Pinned.</summary>
    public static string AlreadyUnder(int kb, long bytes) =>
        "Error: the file is " + FileText.Size(bytes) + ", already under " + N(kb) + " KB; nothing was written";

    /// <summary><see cref="Written"/>'s verb for a picture that replaced its source (Image › Edit mode overwrite-original). Pinned.</summary>
    public const string ReplacedVerb = "replaced";

    /// <summary>What a converted picture's line adds once its source is deleted (overwrite-original). Pinned.</summary>
    public static string SourceDeleted(string relative) => "; deleted " + relative + " (Image › Edit mode: overwrite-original)";

    /// <summary>What a converted picture's line adds when its source could not be deleted: both are left. Pinned.</summary>
    public static string SourceKept(string relative, string error) => "; " + relative + " was kept: " + error;

    /// <summary>What a written picture's line adds when the source had more frames than the one written. Pinned.</summary>
    public static string FirstOf(int frames) => "first of " + N(frames) + " frames";

    public static string CropOutside(Rectangle crop, int width, int height) =>
        "Error: the crop " + N(crop.X) + "," + N(crop.Y) + " " + N(crop.Width) + "×" + N(crop.Height) + " is not inside the picture, which is " + N(width) + "×" + N(height);

    public static string OutputTooBig(int width, int height) =>
        "Error: the result would be " + N(width) + "×" + N(height) + "; at most " + N(ImageEditor.MaxSide) + " a side and " + N(ImageEditor.MaxPixels / 1_000_000) + " megapixels";

    public static string NoEncoder(ImageFormat format, IReadOnlyList<ImageFormat> writable) =>
        "Error: this " + (OperatingSystem.IsMacOS() ? "Mac" : "Windows") + " has no " + format.Label + " encoder; it can write " + Names(writable);

    public static string OptionNotFor(string option, ImageFormat format, string formats) =>
        "Error: " + option + " does not apply to " + format.Label + "; it is for " + formats;

    /// <summary>An encoder option ImageIO has no setting for (2026-10-07, macOS: chroma, colors, dither). Pinned.</summary>
    public static string OptionNotOnMac(string option) =>
        "Error: " + option + " is not available on macOS; its ImageIO encoders have no such setting";

    public static string CannotFit(long maxKb, long smallest, ImageFormat format) =>
        "Error: could not get under " + N(maxKb) + " KB, so nothing was written; the smallest tried was " + FileText.Size(smallest)
        // "colors" only where it is taken (2026-10-22, review R10: it was offered for BMP and TIFF, which refuse it).
        + (format.Lossy ? "" : !OperatingSystem.IsMacOS() && (format == ImageFormats.Png || format == ImageFormats.Gif) ? ". Try \"colors\" (fewer colors) or a lossy format such as jpeg" : ". Try a smaller size, or a lossy format such as jpeg");

    public static string Failed(string detail) => "Error: the picture could not be edited: " + detail;

    public static string FormatExtensionClash(string to, ImageFormat format) =>
        "Error: \"to\" '" + to + "' has another extension than " + format.Label + " (" + format.Extension + "); give a matching name or leave \"format\" out";

    public static string UnknownFormat(string to) =>
        "Error: \"to\" '" + to + "' has an extension no picture format here writes; give \"format\" or use one of " + string.Join(", ", ImageFormats.All.Select(f => f.Extension));

    public static string OutOfRange(string argument, string given, double min, double max) =>
        "Error: '" + given.Trim() + "' is not between " + N(min) + " and " + N(max) + " for '" + argument + "'";

    public static string BadColour(string argument, string given) =>
        "Error: '" + given.Trim() + "' is not a color for '" + argument + "'; give #rrggbb, #aarrggbb or a name such as white, black or transparent";

    public static string Rotation(string given) => "Error: '" + given.Trim() + "' is not 0, 90, 180 or 270 for 'rotate'; only quarter turns";

    /// <summary>
    /// A written picture: <c>wrote photos/cat-edited.png (PNG, 1024×768 from 4032×3024, 812 KB)</c>, then what <c>max_kb</c> took and the
    /// frame note when they apply.
    /// </summary>
    public static string Written(string relative, ImageEditResult result, int? maxKb = null, string verb = "wrote")
    {
        ArgumentNullException.ThrowIfNull(result);
        var sb = new System.Text.StringBuilder(verb).Append(' ');
        sb.Append(relative).Append(" (").Append(result.Format.Label).Append(", ").Append(Size(result.Width, result.Height));
        if (result.Width != result.SourceWidth || result.Height != result.SourceHeight)
        {
            sb.Append(" from ").Append(Size(result.SourceWidth, result.SourceHeight));
        }

        sb.Append(", ").Append(FileText.Size(result.Bytes.LongLength)).Append(')');
        if (result.FitTried && maxKb is { } kb)
        {
            sb.Append("; under ").Append(N(kb)).Append(" KB");
            if (result.Quality is { } q)
            {
                sb.Append(" at quality ").Append(N(q));
            }

            if (result.Shrunk)
            {
                sb.Append(", made smaller to fit");
            }
        }

        if (result.Frames > 1)
        {
            sb.Append("; ").Append(FirstOf(result.Frames));
        }

        return sb.ToString();
    }

    /// <summary>
    /// A lossless strip written (2026-10-05): <c>wrote geo-edited.jpg (JPEG, lossless: removed EXIF with GPS, XMP, 1.4 MB after the
    /// picture; 4.1 MB → 2.7 MB)</c>, and <c>; the orientation kept</c> when a bare one was written back.
    /// </summary>
    public static string Stripped(string relative, StripResult result, long sourceBytes, string verb = "wrote")
    {
        ArgumentNullException.ThrowIfNull(result);
        return verb + " " + relative + " (" + MetadataStripper.Label(result.Container) + ", lossless: removed " + Kinds(result.Removed, result.TrailerBytes)
            + "; " + FileText.Size(sourceBytes) + " → " + FileText.Size(result.Bytes.LongLength) + ")" + (result.OrientationKept ? "; the orientation kept" : "");
    }

    /// <summary>A lossless strip of a picture with nothing to take out: nothing written.</summary>
    public static string NoMetadata(string relative) => "Error: " + relative + " carries no metadata to strip; nothing was written";

    /// <summary>A lossless strip of a format it cannot walk (TIFF, HEIF, BMP…): nothing written.</summary>
    public static string CannotStripLosslessly(string label) =>
        "Error: a lossless strip reads JPEG, PNG, WebP and GIF, not " + label + "; give image_edit a format too, and it re-encodes without metadata";

    /// <summary>A lossless strip refused because the file's structure is damaged: nothing written.</summary>
    public static string StripBroken(string label, string detail) => "Error: the " + label + " file is damaged (" + detail + "); nothing was written";

    /// <summary>
    /// The metadata kinds as a phrase, <c>EXIF with GPS and a thumbnail, XMP, comments, 1.4 MB after the picture</c>: shared by
    /// <see cref="Stripped"/> and <see cref="Info"/>. Empty for none.
    /// </summary>
    public static string Kinds(MetadataKinds kinds, long trailerBytes)
    {
        var parts = new List<string>();
        if (kinds.HasFlag(MetadataKinds.Exif))
        {
            var with = new List<string>();
            if (kinds.HasFlag(MetadataKinds.Gps))
            {
                with.Add("GPS");
            }

            if (kinds.HasFlag(MetadataKinds.Thumbnail))
            {
                with.Add("a thumbnail");
            }

            parts.Add("EXIF" + (with.Count == 0 ? "" : " with " + string.Join(" and ", with)));
        }
        else if (kinds.HasFlag(MetadataKinds.Thumbnail))
        {
            parts.Add("a thumbnail");
        }

        if (kinds.HasFlag(MetadataKinds.Xmp))
        {
            parts.Add("XMP");
        }

        if (kinds.HasFlag(MetadataKinds.Iptc))
        {
            parts.Add("IPTC");
        }

        if (kinds.HasFlag(MetadataKinds.Comment))
        {
            parts.Add("comments");
        }

        if (kinds.HasFlag(MetadataKinds.Time))
        {
            parts.Add("a timestamp");
        }

        if (kinds.HasFlag(MetadataKinds.Vendor))
        {
            parts.Add("app data");
        }

        if (kinds.HasFlag(MetadataKinds.Trailer))
        {
            parts.Add(FileText.Size(trailerBytes) + " after the picture");
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// One <c>image_info</c> line: <c>cat.jpg: JPEG, 4032×3024, 3.2 MB, EXIF rotate 90 (applied when edited)</c>, then
    /// <c>, metadata: EXIF with GPS, XMP</c> when <paramref name="survey"/> found any (2026-10-05).
    /// </summary>
    public static string Info(string relative, ImageInfo info, MetadataSurvey? survey = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        var parts = new List<string> { info.Label, Size(info.Width, info.Height), FileText.Size(info.Bytes) };
        if (info.Frames > 1)
        {
            parts.Add(N(info.Frames) + " frames");
        }

        if (info.HasAlpha)
        {
            parts.Add("transparency");
        }

        if (info.Orientation != Orientation.Normal)
        {
            parts.Add("EXIF orientation " + OrientationName(info.Orientation) + " (the size shown is upright; an edit bakes it in)");
        }

        if (survey is { Found: not MetadataKinds.None })
        {
            parts.Add("metadata: " + Kinds(survey.Found, survey.TrailerBytes));
        }

        return relative + ": " + string.Join(", ", parts);
    }

    /// <summary>The line after the pictures: what this Windows writes, and the defaults in force.</summary>
    public static string Formats(IReadOnlyList<ImageFormat> writable, int quality, string metadata, string folder) =>
        "image_edit can write " + Names(writable) + " (WebP and AVIF read but never write). Defaults: quality " + N(quality) + ", metadata " + metadata
        + ", output " + (string.IsNullOrWhiteSpace(folder) ? "beside the source" : "into " + folder.Trim());

    private static string OrientationName(Orientation orientation) => orientation switch
    {
        Orientation.Rotate90 => "rotate 90",
        Orientation.Rotate180 => "rotate 180",
        Orientation.Rotate270 => "rotate 270",
        Orientation.FlipHorizontal => "mirrored",
        Orientation.FlipVertical => "flipped",
        Orientation.Transpose => "transposed",
        Orientation.Transverse => "transversed",
        _ => "normal",
    };

    private static string Names(IReadOnlyList<ImageFormat> formats) => formats.Count == 0 ? "nothing" : string.Join(", ", formats.Select(f => f.Name));

    private static string Size(int width, int height) => N(width) + "×" + N(height);

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    // set_splash_image's sentences (2026-10-12, the user's call: the tool left the ComfyUI group for the picture tools', so its
    // words left ComfyText with it, unchanged).

    /// <summary>The line after <c>set_splash_image</c> copied a picture. Pinned.</summary>
    public static string SplashSet(string relative, string target, bool onlyOne) =>
        $"copied {relative} to {target}; the splash shows it from the next /splash or start"
        + (onlyOne ? " — it is the only picture in the profile's splash folder, so it stands in for the bundled set until more are added" : "");

    /// <summary>
    /// Added to <see cref="SplashSet"/> while <c>Welcome splash</c> is <c>robot</c> (2026-10-20): the pictures show at neither the start nor
    /// <c>/splash</c> then. Pinned.
    /// </summary>
    public const string SplashRobotNote = "; Welcome splash is robot, so the pictures show only when it is image (/settings › Client › Interface)";

    /// <summary>A splash source that is no picture. Pinned.</summary>
    public static string SplashNotAnImage(string relative) => $"Error: '{relative}' is not a picture the splash can show (png, jpg, gif, webp or bmp)";

    /// <summary>A splash source already in the splash folder (2026-10-10, once a full path in the images folder could name one): copied, it would land beside itself. Pinned.</summary>
    public static string SplashAlready(string relative) => $"Error: '{relative}' is already in the splash folder";

    /// <summary>
    /// Every name a splash copy tried was taken (2026-11-24, review #39): the detail of a failed add, for the picture menu and the model alike.
    /// </summary>
    public static string SplashNamesTaken(string stem) => $"{stem} and the numbered names after it are all taken";

    /// <summary>A splash copy that failed on disk. Pinned.</summary>
    public static string SplashFailed(string target, string detail) => $"Error: could not copy into {target}: {Diagnostics.LogText.Excerpt(detail)}";
}
