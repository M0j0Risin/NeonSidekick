namespace NeonSidekick.Files;

/// <summary>
/// A small state file read while another copy of the app may be saving it (2026-12-25 for the shell's isolation records, shared with the embedded
/// models' <c>reasoning.json</c> since 2026-12-26): a save's atomic replace keeps the file from every reader for a moment, or shows none at all, and a
/// plain read's sharing refused the replace. Each caller brings the lock its own reads and saves take turns under.
/// </summary>
internal static class ContendedFile
{
    /// <summary>How often a refused read is tried: a replace takes a few milliseconds, so a file still refused after these is really kept.</summary>
    internal const int ReadTries = 6;

    private static readonly TimeSpan ReadPause = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// The file's text, null when there is none. Against another copy's save a refused read is tried again, <see cref="ReadTries"/> times in all, and a
    /// missing file is looked for twice; one still refused throws (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>), so it never
    /// passes for a file that isn't there. <paramref name="gate"/> is held for each read, not between them. <paramref name="pause"/> is the wait in
    /// between, a test's own otherwise.
    /// </summary>
    internal static string? ReadText(string path, Lock gate, Action? pause = null)
    {
        pause ??= () => Thread.Sleep(ReadPause);
        bool missing = false;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                lock (gate)
                {
                    using var reader = new StreamReader(Open(path));
                    return reader.ReadToEnd();
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                if (missing)
                {
                    return null;
                }

                missing = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < ReadTries)
            {
                // tried again below; the last one throws
            }

            pause();
        }
    }

    /// <summary>The file opened so that another copy's save can replace it meanwhile.</summary>
    internal static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
