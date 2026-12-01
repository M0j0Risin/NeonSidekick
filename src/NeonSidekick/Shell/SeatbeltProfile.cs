using System.Text;

namespace NeonSidekick.Shell;

/// <summary>
/// A Mac's shell isolation profile (2026-11-30, the shell sandboxing plan's §5): SBPL text for <c>sandbox-exec -p</c>, fixed per network mode and
/// per how many credential folders and Docker sockets it names. No path is ever spliced into the text (a folder may hold <c>"</c>, <c>\</c> or
/// <c>)</c>, which would end an SBPL string early): every path goes in as a <c>-D NAME=value</c> parameter, read with <c>(param "NAME")</c> —
/// <c>ROOT</c> the working directory, <c>TMP</c> the temp folder, <c>APP_HOME</c> the app's home (never <c>HOME</c>, which SBPL readers take for
/// your user folder), <c>CRED_0</c>… the credential folders and <c>DOCKER_0</c>… the Docker sockets.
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
    public const string DockerParam = "DOCKER_";

    /// <summary>The profile for <paramref name="network"/> naming <paramref name="credentials"/> credential folders and <paramref name="dockerSockets"/> sockets.</summary>
    public static string Text(IsolationNetwork network, int credentials, int dockerSockets)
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
        // Network: loopback never, all IP under none.
        if (network == IsolationNetwork.None)
        {
            sb.Append("(deny network-outbound (remote ip))\n");
            sb.Append("(deny network-bind (local ip))\n");
            sb.Append("(deny network-inbound (local ip))\n");
        }
        else
        {
            sb.Append("(deny network-outbound (remote ip \"localhost:*\"))\n");
        }

        for (int i = 0; i < dockerSockets; i++)
        {
            sb.Append("(deny network-outbound (remote unix-socket (path-literal (param \"").Append(DockerParam).Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\"))))\n");
        }

        // The Keychain's services, Apple Events and LaunchServices (open, osascript). The two services by name weren't enough (2026-12-01, the
        // branch's second CI run: open -g -a TextEdit exited 0 under them), so every coreservices and lsd service goes, and the two programs
        // themselves can't be started; SeatbeltLiveTests runs a copy of open past the exec rule and logs the lookups it makes.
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
public sealed record SeatbeltPaths(IsolationNetwork Network, string Root, string Tmp, string AppHome, IReadOnlyList<string> Credentials, IReadOnlyList<string> DockerSockets)
{
    /// <summary>The paths for <paramref name="want"/>, each through <paramref name="realPath"/>; the credential folders under its user folder (<see cref="CredentialFolders"/>' Mac list). Pure over the seam.</summary>
    public static SeatbeltPaths Of(ShellIsolationWant want, string tmp, Func<string, string> realPath)
    {
        ArgumentNullException.ThrowIfNull(want);
        ArgumentNullException.ThrowIfNull(tmp);
        ArgumentNullException.ThrowIfNull(realPath);
        var credentials = want.UserFolder.Length == 0 ? [] : CredentialFolders.Under(want.UserFolder, windows: false).Select(realPath).ToList();
        var sockets = (want.DockerSockets ?? []).Select(realPath).Distinct(StringComparer.Ordinal).ToList();
        return new SeatbeltPaths(want.Network, realPath(want.WorkingFolder), realPath(tmp), realPath(want.AppHome ?? ""), credentials, sockets);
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
            "-p", SeatbeltProfile.Text(paths.Network, paths.Credentials.Count, paths.DockerSockets.Count),
            "-D", SeatbeltProfile.RootParam + "=" + paths.Root,
            "-D", SeatbeltProfile.TmpParam + "=" + paths.Tmp,
            "-D", SeatbeltProfile.AppHomeParam + "=" + paths.AppHome,
        };
        for (int i = 0; i < paths.Credentials.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.CredentialParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.Credentials[i]);
        }

        for (int i = 0; i < paths.DockerSockets.Count; i++)
        {
            arguments.Add("-D");
            arguments.Add(SeatbeltProfile.DockerParam + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + paths.DockerSockets[i]);
        }

        // The program is a full path (it starts with '/'), so sandbox-exec's option parsing stops at it.
        arguments.Add(launch.Executable);
        arguments.AddRange(launch.ArgumentList ?? []);
        return launch with { Executable = ShellHost.SandboxExec, ArgumentList = arguments, Arguments = null };
    }
}
