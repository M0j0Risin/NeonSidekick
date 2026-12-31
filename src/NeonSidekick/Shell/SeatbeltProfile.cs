using System.Text;

namespace NeonSidekick.Shell;

/// <summary>
/// A Mac's shell isolation profile (2026-11-30, the shell sandboxing plan's §5): SBPL text for <c>sandbox-exec -p</c>, fixed per network mode and
/// per how many credential folders and Docker sockets it names. No path is ever spliced into the text (a folder may hold <c>"</c>, <c>\</c> or
/// <c>)</c>, which would end an SBPL string early): every path goes in as a <c>-D NAME=value</c> parameter, read with <c>(param "NAME")</c> —
/// <c>ROOT</c> the working directory, <c>TMP</c> the temp folder, <c>APP_HOME</c> the app's home (never <c>HOME</c>, which SBPL readers take for
/// your user folder), <c>CRED_0</c>… the credential folders, <c>SOCKET_0</c>… the denied sockets (Docker's, the SSH agent's, gpg's), and
/// <c>TRUSTED_DIR_0</c>…/<c>TRUSTED_FILE_0</c>… the working folder's trusted files (2026-12-03, the review's #102), <c>GIT</c> its <c>.git</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>(allow default)</c> makes it a denylist, a lesser guard than Windows' AppContainer, which grants nothing it wasn't given (a published escape
/// of another agent's allow-default profile argues only deny-default holds; whether to move there is the Mac test run's open decision). What it
/// denies: writes outside ROOT, TMP, <c>/private/tmp</c> and the devices a shell writes; reads and writes of the app's home (ROOT is allowed again
/// after it, as the default working folder sits inside it; SBPL's later rule wins) and the credential folders; IP to localhost and every Docker
/// socket by its real path (never a blanket Unix-socket deny: DNS reaches mDNSResponder over one); all IP under <c>none</c> (SBPL can't tell the
/// internet from the local network, so <c>internet</c>, <c>lan</c> and <c>both</c> all mean off-loopback allowed); the Keychain's services; and
/// Apple Events, every LaunchServices service and the <c>open</c> and <c>osascript</c> programs, so neither can start a program outside the sandbox.
/// </para>
/// <para>Pure and pinned (<c>SeatbeltProfileTests</c>): the text holds no path.</para>
/// </remarks>
public static class SeatbeltProfile
{
    /// <summary>The parameter names, as the profile reads them and <see cref="SeatbeltLaunch.Wrap"/> passes them.</summary>
    public const string RootParam = "ROOT";
    public const string TmpParam = "TMP";
    public const string AppHomeParam = "APP_HOME";
    public const string CredentialParam = "CRED_";
    public const string SocketParam = "SOCKET_";
    public const string TrustedFolderParam = "TRUSTED_DIR_";
    public const string TrustedFileParam = "TRUSTED_FILE_";
    public const string GitParam = "GIT";

    /// <summary>The working folder's <c>.git</c>, itself never written (what is in it is, but for the trusted names): see <see cref="Text"/>.</summary>
    public const string GitFolder = ".git";

    /// <summary>
    /// The working folder's folders an isolated command may not write (2026-12-03, the review's #102): what a later <c>/claude</c>, the app or git
    /// would run or trust from it. Denied by name, so they can't be made either. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> TrustedFolders = [".claude", ".neon", ".git/hooks"];

    /// <summary>
    /// The working folder's files an isolated command may not write, as <see cref="TrustedFolders"/>. <c>.git/commondir</c> (2026-12-31) names another
    /// folder to take config and hooks from, and git writes it for its worktrees alone, under <c>.git/worktrees</c>. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> TrustedFiles = [".mcp.json", ".git/config", ".git/config.worktree", ".git/commondir", "NEON.md", "AGENTS.md", "CLAUDE.md"];

    /// <summary>launchd's per-login sockets (<c>SSH_AUTH_SOCK</c>'s agent), refused whatever the variable says (2026-12-03, the review's #97).</summary>
    public const string LaunchdListeners = "^/private/tmp/com\\.apple\\.launchd\\.[^/]+/Listeners$";

    /// <summary>
    /// The regex that finds a trusted name in any casing in a folder <paramref name="depth"/> levels down (2026-12-30, the last-15 review's #8: a Mac's
    /// disk takes <c>.MCP.json</c> for <c>.mcp.json</c>, and the names were compared as written). Tied to the depth, so a package's own
    /// <c>AGENTS.md</c> in a subfolder can still be written; the caller holds it to ROOT. The disk also folds a few letters that aren't ASCII (ſ is s,
    /// K is k, ﬁ is fi), so any such run counts for those; the text itself stays ASCII. Only what every SBPL regex has: classes, groups, <c>|</c>, <c>+</c>.
    /// Pure.
    /// </summary>
    public static string AnyCase(string name, int depth, bool folder)
    {
        ArgumentNullException.ThrowIfNull(name);
        var sb = new StringBuilder("^");
        for (int i = 0; i < depth; i++)
        {
            sb.Append("/[^/]+");
        }

        sb.Append('/');
        for (int i = 0; i < name.Length; i++)
        {
            char upper = char.ToUpperInvariant(name[i]), lower = char.ToLowerInvariant(name[i]);
            if (lower == 'f' && i + 1 < name.Length && char.ToLowerInvariant(name[i + 1]) == 'i')
            {
                sb.Append("([Ff][Ii]|[^ -~]+)");
                i++;
            }
            else if (lower is 's' or 'k')
            {
                sb.Append("([").Append(upper).Append(lower).Append("]|[^ -~]+)");
            }
            else if (char.IsAsciiLetter(lower))
            {
                sb.Append('[').Append(upper).Append(lower).Append(']');
            }
            else
            {
                sb.Append(lower == '.' ? "\\." : lower.ToString());
            }
        }

        return sb.Append(folder ? "(/|$)" : "$").ToString();
    }

    /// <summary>
    /// The profile for <paramref name="network"/> naming <paramref name="credentials"/> credential folders and <paramref name="sockets"/> denied sockets;
    /// <paramref name="depth"/> is how many levels down the working folder is (<c>/Users/a/repo</c> is 3), for <see cref="AnyCase"/>.
    /// </summary>
    public static string Text(IsolationNetwork network, int credentials, int sockets, int depth)
    {
        var sb = new StringBuilder();
        sb.Append("(version 1)\n");
        sb.Append("(allow default)\n");
        // Writes: only the working directory, the temp folders and the devices a shell writes to.
        sb.Append("(deny file-write*)\n");
        sb.Append("(allow file-write*\n");
        sb.Append("  (subpath (param \"").Append(RootParam).Append("\"))\n");
        sb.Append("  (subpath (param \"").Append(TmpParam).Append("\"))\n");
        sb.Append("  (subpath \"/private/tmp\")\n");
        sb.Append("  (literal \"/dev/null\")\n");
        sb.Append("  (literal \"/dev/zero\")\n");
        sb.Append("  (literal \"/dev/dtracehelper\")\n");
        sb.Append("  (regex #\"^/dev/tty\")\n");
        sb.Append("  (subpath \"/dev/fd\"))\n");
        // The app's home and the credential folders: neither read nor written.
        sb.Append("(deny file-read* file-write*\n");
        sb.Append("  (subpath (param \"").Append(AppHomeParam).Append("\"))");
        for (int i = 0; i < credentials; i++)
        {
            sb.Append("\n  (subpath (param \"").Append(CredentialParam).Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"))");
        }

        sb.Append(")\n");
        // The working directory again, after the app's home: the default one is <home>/profiles/<name>/files.
        sb.Append("(allow file-read* file-write* (subpath (param \"").Append(RootParam).Append("\")))\n");
        // The working folder's trusted files, after it (2026-12-03, the review's #102): never written, nor made.
        // The working folder itself and its .git too (2026-12-30, the last-15 review's #7): either could be renamed away, its hooks written, and renamed
        // back, or a made-up .git moved in. The rule is the folder's own path, so git still writes inside it. Of the working folder only its removal, which a
        // rename needs (2026-12-31): its time and mode are set by an ordinary tar, rsync or cp -p into it.
        sb.Append("(deny file-write-unlink (literal (param \"").Append(RootParam).Append("\")))\n");
        sb.Append("(deny file-write*\n  (literal (param \"").Append(GitParam).Append("\"))");
        for (int i = 0; i < TrustedFolders.Count; i++)
        {
            sb.Append("\n  (subpath (param \"").Append(TrustedFolderParam).Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"))");
        }

        for (int i = 0; i < TrustedFiles.Count; i++)
        {
            sb.Append("\n  (literal (param \"").Append(TrustedFileParam).Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"))");
        }

        sb.Append(")\n");
        // The same names in any casing, within ROOT (2026-12-30, the last-15 review's #8), .git with them.
        sb.Append("(deny file-write* (require-all (subpath (param \"").Append(RootParam).Append("\")) (require-any");
        sb.Append("\n  (regex #\"").Append(AnyCase(GitFolder, depth, folder: false)).Append("\")");
        foreach (string folder in TrustedFolders)
        {
            sb.Append("\n  (regex #\"").Append(AnyCase(folder, depth, folder: true)).Append("\")");
        }

        foreach (string file in TrustedFiles)
        {
            sb.Append("\n  (regex #\"").Append(AnyCase(file, depth, folder: false)).Append("\")");
        }

        sb.Append(")))\n");
        // Network: loopback never, all IP under none.
        if (network is IsolationNetwork.None or IsolationNetwork.Hosts)   // hosts never reaches a Mac; closed if it did (2026-12-24)
        {
            sb.Append("(deny network-outbound (remote ip))\n");
            sb.Append("(deny network-bind (local ip))\n");
            sb.Append("(deny network-inbound (local ip))\n");
        }
        else
        {
            // "localhost" covers this Mac's own network addresses too (2026-12-18, the Mac pass: a server bound to 0.0.0.0 was refused at the
            // Mac's LAN address isolated and reached unisolated), so the gap MAC.md once named isn't there.
            sb.Append("(deny network-outbound (remote ip \"localhost:*\"))\n");
        }

        for (int i = 0; i < sockets; i++)
        {
            sb.Append("(deny network-outbound (remote unix-socket (path-literal (param \"").Append(SocketParam).Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"))))\n");
        }

        sb.Append("(deny network-outbound (remote unix-socket (path-regex #\"").Append(LaunchdListeners).Append("\")))\n");

        // The Keychain's services, Apple Events and LaunchServices (open, osascript). The two services by name weren't enough (2026-12-01, the
        // branch's second CI run: open -g -a TextEdit exited 0 under them), so every coreservices and lsd service goes, and the two programs
        // themselves can't be started; SeatbeltLiveTests runs a copy of open past the exec rule and logs the lookups it makes. Kept though .NET and
        // pwsh check a server's certificate through com.apple.SecurityServer, so their HTTPS fails isolated (NuGet's NU1301, "bad certificate
        // format"): 2026-12-18, the user's call after the Mac pass; MAC.md says so.
        sb.Append("(deny mach-lookup\n");
        sb.Append("  (global-name \"com.apple.SecurityServer\")\n");
        sb.Append("  (global-name \"com.apple.securityd.xpc\")\n");
        sb.Append("  (global-name-regex #\"^com\\.apple\\.coreservices\\.\")\n");
        sb.Append("  (global-name-regex #\"^com\\.apple\\.lsd\\.\"))\n");
        sb.Append("(deny appleevent-send)\n");
        sb.Append("(deny process-exec (literal \"/usr/bin/open\") (literal \"/usr/bin/osascript\"))\n");
        return sb.ToString();
    }
}

/// <summary>The real paths a Seatbelt launch names (2026-11-30): SBPL matches real paths, so each is resolved (<c>/tmp</c> → <c>/private/tmp</c>).</summary>
public sealed record SeatbeltPaths(IsolationNetwork Network, string Root, string Tmp, string AppHome, IReadOnlyList<string> Credentials, IReadOnlyList<string> DeniedSockets)
{
    /// <summary>The paths for <paramref name="want"/>, each through <paramref name="realPath"/>; the credential folders under its user folder (<see cref="CredentialFolders"/>' Mac list). Pure over the seam.</summary>
    public static SeatbeltPaths Of(ShellIsolationWant want, string tmp, Func<string, string> realPath)
    {
        ArgumentNullException.ThrowIfNull(want);
        ArgumentNullException.ThrowIfNull(tmp);
        ArgumentNullException.ThrowIfNull(realPath);
        var credentials = want.UserFolder.Length == 0 ? [] : CredentialFolders.Under(want.UserFolder, windows: false).Select(realPath).ToList();
        var gpg = want.UserFolder.Length == 0 ? [] : GpgSockets.Select(name => Path.Combine(want.UserFolder, ".gnupg", name));
        var sockets = (want.DeniedSockets ?? []).Concat(gpg).Select(realPath).Distinct(StringComparer.Ordinal).ToList();
        return new SeatbeltPaths(want.Network, realPath(want.WorkingFolder), realPath(tmp), realPath(want.AppHome ?? ""), credentials, sockets);
    }

    /// <summary>gpg-agent's sockets in <c>~/.gnupg</c> (2026-12-03, the review's #97): refused, so an isolated command can't sign as you.</summary>
    public static readonly IReadOnlyList<string> GpgSockets = ["S.gpg-agent", "S.gpg-agent.ssh", "S.gpg-agent.extra", "S.gpg-agent.browser", "S.scdaemon", "S.keyboxd"];

    /// <summary>
    /// The private temp folder a profile's isolated commands get on a Mac (2026-12-03, the review's #101/#34): <c>&lt;tmp&gt;/NeonSidekick-isolated/&lt;profile&gt;</c>,
    /// their <c>TMPDIR</c> and <c>TMP</c>, and the home of their package caches, so nothing written there is read by your own programs' temp. Pure.
    /// </summary>
    public static string PrivateTemp(string tmp, string? profileFolder)
    {
        ArgumentNullException.ThrowIfNull(tmp);
        string name = string.IsNullOrEmpty(profileFolder) ? "default" : Path.GetFileName(Path.TrimEndingDirectorySeparator(profileFolder));
        return Path.Combine(tmp, "NeonSidekick-isolated", name.Length == 0 ? "default" : name);
    }

    /// <summary>
    /// <paramref name="path"/> with every link along it followed (the part that exists; the rest kept as written), trailing separators trimmed.
    /// <paramref name="linkTarget"/> gives a component's link target or null (the file system's by default).
    /// </summary>
    public static string RealPath(string path, Func<string, string?>? linkTarget = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length == 0 || !Path.IsPathRooted(path))
        {
            return path;
        }

        linkTarget ??= LinkTargetOf;
        string current = "/";
        var parts = new Queue<string>(path.Split('/', StringSplitOptions.RemoveEmptyEntries));
        int hops = 0;
        while (parts.Count > 0)
        {
            string part = parts.Dequeue();
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                int slash = current.LastIndexOf('/');
                current = slash > 0 ? current[..slash] : "/";   // never Path.GetDirectoryName: a Mac path, judged the same on Windows in the tests
                continue;
            }

            string next = current == "/" ? "/" + part : current + "/" + part;
            if (hops < 40 && linkTarget(next) is { Length: > 0 } target)
            {
                hops++;
                // The target's own parts go first, then what was left: /tmp → private/tmp, a relative target against the folder it sits in.
                var rest = parts.ToList();
                parts.Clear();
                if (target.StartsWith('/'))
                {
                    current = "/";
                }

                foreach (string t in target.Split('/', StringSplitOptions.RemoveEmptyEntries).Concat(rest))
                {
                    parts.Enqueue(t);
                }

                continue;
            }

            current = next;
        }

        return current;
    }

    private static string? LinkTargetOf(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// A launch run under <c>sandbox-exec</c> (2026-11-30, the shell sandboxing plan's §5): the pure rewrite <see cref="GroupChild.Start"/> applies
/// after it has taken the program's name for its errors, so a refusal says "could not start zsh", never "sandbox-exec". <c>sandbox-exec</c> execs
/// in place, so the pid, the session and the group kill stay as they are; the same counted start site (the user's call).
/// </summary>
public static class SeatbeltLaunch
{
    /// <summary><paramref name="launch"/> as <c>/usr/bin/sandbox-exec -p &lt;profile&gt; -D ROOT=… … &lt;program&gt; &lt;arguments&gt;</c>. Pure.</summary>
    public static ProcessLaunch Wrap(ProcessLaunch launch, SeatbeltPaths paths)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(paths);
        var arguments = new List<string>
        {
            "-p", SeatbeltProfile.Text(paths.Network, paths.Credentials.Count, paths.DeniedSockets.Count, paths.Root.Split('/', StringSplitOptions.RemoveEmptyEntries).Length),
            "-D", SeatbeltProfile.RootParam + "=" + paths.Root,
            "-D", SeatbeltProfile.TmpParam + "=" + paths.Tmp,
            "-D", SeatbeltProfile.AppHomeParam + "=" + paths.AppHome,
            "-D", SeatbeltProfile.GitParam + "=" + paths.Root + "/" + SeatbeltProfile.GitFolder,
        };
        for (int i = 0; i < paths.Credentials.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.CredentialParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.Credentials[i]);
        }

        for (int i = 0; i < paths.DeniedSockets.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.SocketParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.DeniedSockets[i]);
        }

        for (int i = 0; i < SeatbeltProfile.TrustedFolders.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.TrustedFolderParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.Root + "/" + SeatbeltProfile.TrustedFolders[i]);
        }

        for (int i = 0; i < SeatbeltProfile.TrustedFiles.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.TrustedFileParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.Root + "/" + SeatbeltProfile.TrustedFiles[i]);
        }

        // The program is a full path (it starts with '/'), so sandbox-exec's option parsing stops at it.
        arguments.Add(launch.Executable);
        arguments.AddRange(launch.ArgumentList ?? []);
        return launch with { Executable = ShellHost.SandboxExec, ArgumentList = arguments, Arguments = null };
    }
}
