using System.Globalization;
using NeonSidekick.Images;

namespace NeonSidekick.Comfy;

/// <summary>
/// A workflow's small test run (2026-12-13, moved out of the workflow manager's Test for <c>/comfy doctor --try</c>, the user's ask): the test
/// prompt after the workflow's trigger words, its own negative, seed 1, the longer side at most <see cref="Side"/> and at most
/// <see cref="Steps"/> steps; a picture input uploaded as <c>neon-test-N</c>. The manager's Test and the doctor run it the same way and keep
/// its picture in the same folder (<see cref="Keep"/>).
/// </summary>
public static class ComfyTestRun
{
    /// <summary>The prompt a test runs by default.</summary>
    public const string Prompt = "a test picture";

    /// <summary>The longest side of a small test.</summary>
    public const int Side = 512;

    /// <summary>The most steps a small test runs.</summary>
    public const int Steps = 8;

    /// <summary>
    /// The small test's size (2026-11-26, the review's #82): both sides scaled by the same factor so the longer is at most <see cref="Side"/>,
    /// the shape kept, each rounded to 8 and at least <see cref="ComfyStudio.MinSide"/>. Pure.
    /// </summary>
    public static (int Width, int Height) Size(int width, int height)
    {
        double scale = Math.Min(1.0, (double)Side / Math.Max(1, Math.Max(width, height)));
        int Scaled(int side) => Math.Max(ComfyStudio.MinSide, (int)Math.Round(side * scale / 8.0, MidpointRounding.AwayFromZero) * 8);
        return (Scaled(width), Scaled(height));
    }

    /// <summary>A small test's size and steps for <paramref name="workflow"/>, as the doctor's try row names them. Pure.</summary>
    public static (int Width, int Height, int Steps) Small(ComfyWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        var d = workflow.Defaults;
        var (width, height) = Size(d.Width, d.Height);
        return (width, height, Math.Min(d.Steps, Steps));
    }

    /// <summary>
    /// The values a test sends (seed 1): small (<see cref="Small"/>) or at the workflow's own size and steps, the prompt after the workflow's
    /// trigger words, as every run (2026-11-26). Pure.
    /// </summary>
    public static ComfyValues Values(ComfyWorkflow workflow, string prompt, bool small, IReadOnlyList<string>? images)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        var d = workflow.Defaults;
        var (width, height, steps) = Small(workflow);
        return new ComfyValues(ComfyStudio.JoinPositive(workflow.TriggerWords, prompt), d.Negative, 1,
            small ? width : d.Width, small ? height : d.Height, small ? steps : d.Steps, null, null, images);
    }

    /// <summary>A blank gray picture for a test's input slot (a <see cref="Side"/> square BMP), and its extension.</summary>
    public static (byte[] Bytes, string Extension) BlankPicture() => (App.SmokeChecks.SolidBmp(Side, Side), ".bmp");

    /// <summary>
    /// One test run: each input slot's picture uploaded under its own name (<c>neon-test-N</c>: the upload overwrites, and two slots may share
    /// a name), then the filled graph run. <paramref name="picture"/> gives a slot's bytes and extension, or the error that stops the run.
    /// </summary>
    public static async Task<ComfyRunResult> RunAsync(ComfyClient client, ComfyWorkflow workflow, string prompt, bool small,
        Func<int, (byte[]? Bytes, string Extension, string? Error)> picture, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(picture);
        List<string>? images = null;
        if (workflow.TakesImage)
        {
            images = [];
            for (int i = 0; i < workflow.ImageCount; i++)
            {
                var (bytes, extension, error) = picture(i);
                if (bytes is null)
                {
                    return ComfyRunResult.Failed(error!);
                }

                var (name, refused) = await client.UploadAsync(bytes, "neon-test-" + (i + 1).ToString(CultureInfo.InvariantCulture) + extension, timeout, cancellationToken).ConfigureAwait(false);
                if (name is null)
                {
                    return ComfyRunResult.Failed(refused!);
                }

                images.Add(name);
            }
        }

        return await client.RunAsync(workflow.Fill(Values(workflow, prompt, small, images)), timeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The extension of a picture ComfyUI made (PNG, JPEG, WebP or GIF), or null for an output that is no picture. Pure.</summary>
    public static string? PictureExtension(byte[] bytes) => MetadataStripper.ContainerOf(bytes) switch
    {
        StripContainer.Png => ".png",
        StripContainer.Jpeg => ".jpg",
        StripContainer.WebP => ".webp",
        StripContainer.Gif => ".gif",
        _ => null,
    };

    /// <summary>
    /// A test picture written into <paramref name="folder"/> under a new name (the folder may hold the last one), test pictures over a day old
    /// cleared first, and <paramref name="pictureMade"/> told of it (a private conversation asks about it). The path; an I/O fault throws.
    /// </summary>
    public static string Keep(string folder, string name, byte[] bytes, string extension, Action<string>? pictureMade)
    {
        ArgumentNullException.ThrowIfNull(folder);
        Directory.CreateDirectory(folder);
        var stale = DateTime.UtcNow - TimeSpan.FromDays(1);
        foreach (string old in Directory.EnumerateFiles(folder))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(old) < stale)
                {
                    File.Delete(old);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use or locked: the next test tries again.
            }
        }

        string path = Path.Combine(folder, name + "-" + Guid.NewGuid().ToString("N")[..8] + extension);
        File.WriteAllBytes(path, bytes);
        pictureMade?.Invoke(path);
        return path;
    }
}
