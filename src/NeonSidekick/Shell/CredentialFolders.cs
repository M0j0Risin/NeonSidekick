namespace NeonSidekick.Shell;

/// <summary>
/// The usual credential folders under the user folder (2026-11-30, the shell sandboxing plan's §4 and §5): never granted to an isolated
/// command on Windows (the read-folders editor and the working folder refuse them, or a folder holding one), and denied by name to reads on
/// a Mac, where the Seatbelt profile otherwise leaves reads open. <c>~/.ssh</c> above all: a grant would hand its keys to every isolated
/// command, and the extra permission entry may make OpenSSH refuse the keys as too open, breaking <c>ssh</c> outside the app too.
/// </summary>
public static class CredentialFolders
{
    /// <summary>The entries both systems share, relative to the user folder.</summary>
    public static readonly IReadOnlyList<string> Shared = [".ssh", ".aws", ".azure", ".kube", ".gnupg", ".docker"];

    /// <summary>The relative entries for one system: <see cref="Shared"/>, then gcloud's (and on a Mac the Keychains). Pure.</summary>
    public static IReadOnlyList<string> For(bool windows) => windows
        ? [.. Shared, Path.Combine("AppData", "Roaming", "gcloud")]
        : [.. Shared, ".config/gcloud", "Library/Keychains"];

    /// <summary>The entries under <paramref name="userFolder"/>, full paths, for one system. Pure.</summary>
    public static IReadOnlyList<string> Under(string userFolder, bool windows)
    {
        ArgumentNullException.ThrowIfNull(userFolder);
        return [.. For(windows).Select(relative => Path.Combine(userFolder, relative.Replace('/', Path.DirectorySeparatorChar)))];
    }
}
