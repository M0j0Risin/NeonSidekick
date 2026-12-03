using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>
/// The app's guard where it writes into a folder an isolated command can write too (2026-12-03, the review's #51/#95/#100): the container's own
/// folder (its <c>Temp</c>, <c>git</c> and run folders) and, on a Mac, the private temp. A junction or symlink planted there would carry the app's
/// unconfined write to wherever it points (your <c>.ssh</c>, the app's home), so a link is taken out before the write and the folder made again.
/// </summary>
internal static class ContainerLinks
{
    /// <summary>Whether <paramref name="path"/> is a junction or symlink (a dangling one too).</summary>
    public static bool IsLink(string path) => WorkingDirectory.RealLinkTarget(path) is not null;

    /// <summary>Takes the link at <paramref name="path"/> out, never what it points at; a plain folder or file, or nothing, is left. Logged.</summary>
    public static void Unlink(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!IsLink(path))
        {
            return;
        }

        try
        {
            if ((new FileInfo(path).Attributes & FileAttributes.Directory) != 0)
            {
                Directory.Delete(path, recursive: false);   // a directory link's own entry
            }
            else
            {
                File.Delete(path);
            }

            DiagnosticLog.Warn(ShellKinds.Category, "isolation: took out a link at " + path + " (the app doesn't write through one)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: couldn't take out the link at " + path + ": " + ex.Message);
            throw new IOException("a link stands where the app writes: " + path, ex);
        }
    }
}
