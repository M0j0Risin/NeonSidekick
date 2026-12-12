using Microsoft.Win32.SafeHandles;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>
/// The one write of a file the container can reach (2026-12-10, review #17): <see cref="IsolatedPythonStartup"/> and
/// <see cref="IsolatedGitConfig"/> took the container's links out (<see cref="ContainerLinks"/>) and then wrote by path, so a link planted in
/// between carried the write out of the container's folder. This opens the file once, asks the open handle where it really is, and writes
/// only when that lies under the container folder's own real path; otherwise nothing is written and an <see cref="IOException"/> says why,
/// which each caller already logs. A target the open made empty can't be undone safely, so it stays; a file already there is left as it was.
/// The handle's path is a Windows question (<see cref="AppContainerNative"/>); elsewhere the write goes by its open handle alone.
/// <para>
/// Since 2026-12-11 (review #8) the file itself opens without following a link at its name (<see cref="AppContainerNative.OpenFileNoFollow"/>),
/// so no empty file is made through one; its folders are still checked by the final path (a held-parent open isn't worth it for an empty file).
/// </para>
/// </summary>
internal static class ContainerFileWrite
{
    /// <summary>
    /// Writes <paramref name="bytes"/> to <paramref name="path"/> when its contents differ (and, given, sets its time on the same handle).
    /// Whether it wrote. Throws an <see cref="IOException"/> when the handle lies outside <paramref name="containerFolder"/>.
    /// </summary>
    public static bool Write(string containerFolder, string path, ReadOnlySpan<byte> bytes, DateTime? lastWriteUtc = null)
    {
        ArgumentNullException.ThrowIfNull(containerFolder);
        ArgumentNullException.ThrowIfNull(path);
        using SafeFileHandle handle = OperatingSystem.IsWindows()
            ? AppContainerNative.OpenFileNoFollow(path)
            : File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);   // shared as on Windows (review #11)
        if (!Inside(containerFolder, handle))
        {
            throw new IOException("the file led out of the container's folder: " + Path.GetFileName(path));
        }

        long length = RandomAccess.GetLength(handle);
        bool same = length == bytes.Length && Same(handle, bytes);
        if (!same)
        {
            RandomAccess.SetLength(handle, 0);
            RandomAccess.Write(handle, bytes, 0);
            RandomAccess.FlushToDisk(handle);
        }

        if (lastWriteUtc is { } stamp && File.GetLastWriteTimeUtc(handle) != stamp)
        {
            File.SetLastWriteTimeUtc(handle, stamp);
        }

        return !same;
    }

    /// <summary>Whether the open handle lies under the container folder's real path (always, off Windows).</summary>
    private static bool Inside(string containerFolder, SafeFileHandle handle)
    {
        if (!OperatingSystem.IsWindows())
        {
            return true;   // no caller off Windows: the container is a Windows AppContainer (2026-12-11, review #8)
        }

        string? file = AppContainerNative.FinalPath(handle);
        string? root = AppContainerNative.FinalFolderPath(containerFolder);
        return file is not null && root is not null && WorkingDirectory.IsInside(root, file);
    }

    private static bool Same(SafeFileHandle handle, ReadOnlySpan<byte> bytes)
    {
        byte[] current = new byte[bytes.Length];
        int read = 0;
        while (read < current.Length)
        {
            int n = RandomAccess.Read(handle, current.AsSpan(read), read);
            if (n == 0)
            {
                return false;
            }

            read += n;
        }

        return bytes.SequenceEqual(current);
    }
}
