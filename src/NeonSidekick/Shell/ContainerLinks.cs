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

    /// <summary>
    /// Deletes the tree at <paramref name="root"/>, one the container could write (2026-12-09, the purge's leftover package folder): walked by hand,
    /// never through a recursive delete, so a reparse point anywhere (a junction planted to your <c>.ssh</c>, a mount, a placeholder) loses only its
    /// own entry and is never followed. A read-only file is cleared first. Goes on past each failure; returns how many entries are left (0 when the
    /// tree is gone) and logs the first error.
    /// </summary>
    public static int DeleteTree(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        string? firstError = null;
        int left = Remove(root, ref firstError);
        if (firstError is not null)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: {left} entries left under {root}: {firstError}");
        }

        return left;
    }

    private static int Remove(string path, ref string? firstError)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            firstError ??= ex.Message;
            return 1;
        }

        int left = 0;
        bool folder = (attributes & FileAttributes.Directory) != 0;
        if (folder && (attributes & FileAttributes.ReparsePoint) == 0)
        {
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(path, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false }).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                firstError ??= ex.Message;
                entries = [];
                left++;
            }

            foreach (string entry in entries)
            {
                left += Remove(entry, ref firstError);
            }
        }

        try
        {
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);   // the entry's own attribute, never a link's target
            }

            if (folder)
            {
                Directory.Delete(path, recursive: false);   // an empty folder, or a link's own entry
            }
            else
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            firstError ??= ex.Message;
            left++;
        }

        return left;
    }
}
