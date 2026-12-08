namespace NeonSidekick.Files;

/// <summary>
/// An archive's entry paths and capped copies (2026-12-06, from the skill installer's <c>SkillArchive</c> when <c>/skills add</c> was retired, the
/// user's call): the settings import (<see cref="Settings.SettingsArchive"/>) is their one user now. Pure but for the streams.
/// </summary>
internal static class ArchivePaths
{
    // 2026-12-08, review fix #123: the console's CONIN$ and CONOUT$, COM0 and LPT0, and the superscript ports (COM¹-³, LPT¹-³) Windows
    // reserves too.
    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    ];

    /// <summary>A relative path every segment of which a Windows folder may hold: no <c>.</c> / <c>..</c>, no drive or colon, no invalid character, no reserved device name, no trailing dot or space. Pure.</summary>
    public static bool IsSafePath(string relative)
    {
        ArgumentNullException.ThrowIfNull(relative);
        if (relative.Length == 0 || relative[0] == '/')
        {
            return false;
        }

        char[] invalid = Path.GetInvalidFileNameChars();
        foreach (string segment in relative.Split('/'))
        {
            if (segment.Length == 0 || segment is "." or ".." || segment.IndexOfAny(invalid) >= 0 || segment.Contains(':', StringComparison.Ordinal)
                || segment[^1] is '.' or ' ')
            {
                return false;
            }

            int dot = segment.IndexOf('.', StringComparison.Ordinal);
            string stem = dot < 0 ? segment : segment[..dot];
            if (ReservedNames.Contains(stem.TrimEnd(), StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Copies at most <paramref name="limit"/> bytes; false (the output partial) when the input holds more.</summary>
    internal static bool CopyCapped(Stream input, Stream output, long limit)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        byte[] buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > limit)
            {
                return false;
            }

            output.Write(buffer, 0, read);
        }

        return true;
    }
}
