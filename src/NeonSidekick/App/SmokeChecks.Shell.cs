using System.Globalization;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Shell;

namespace NeonSidekick.App;

/// <summary>
/// The shell sandboxing probes (2026-11-30, the shell sandboxing plan's Verification): the new native layers are system libraries (kernel32,
/// advapi32, userenv, ntdll) and a system binary on a Mac (<c>/usr/bin/sandbox-exec</c>), so none joins the shipped libraries' list; these four
/// are their proof on the published build. Each cleans up after itself: a throwaway container is deleted, a temp folder removed.
/// </summary>
public static partial class SmokeChecks
{
    /// <summary><c>shell:job-limits</c>: a shell job made with this machine's caps reads them back, and never a breakaway flag.</summary>
    public static SmokeCheck ProbeShellJobLimits()
    {
        const string name = "shell:job-limits";
        if (!OperatingSystem.IsWindows())
        {
            return new SmokeCheck(name, true, "skipped: not Windows");
        }

        try
        {
            var limits = ShellJobLimits.Here;
            var (job, error, missing) = ChildJob.CreateShell(killOnClose: true, limits);
            if (job == 0)
            {
                return new SmokeCheck(name, false, error);
            }

            try
            {
                var (ok, flags, processes, memory, _, queryError) = ChildJob.QueryLimits(job);
                if (!ok)
                {
                    return new SmokeCheck(name, false, queryError);
                }

                if ((flags & (ShellJobLimits.LimitBreakawayOk | ShellJobLimits.LimitSilentBreakawayOk)) != 0)
                {
                    return new SmokeCheck(name, false, string.Create(CultureInfo.InvariantCulture, $"limit flags 0x{flags:X4} let a process break away"));
                }

                bool held = (flags & limits.LimitFlags) == limits.LimitFlags && processes == limits.ActiveProcessLimit
                    && (limits.JobMemoryBytes is not { } cap || memory == cap);
                string detail = string.Create(CultureInfo.InvariantCulture, $"limit flags 0x{flags:X4}, {processes} processes, memory {(limits.JobMemoryBytes is null ? "uncapped" : (memory >> 20) + " MiB")}{(missing.Length > 0 ? "; missing: " + missing : "")}");
                return new SmokeCheck(name, held && missing.Length == 0, detail);
            }
            finally
            {
                ChildJob.Close(job);
            }
        }
        catch (Exception ex)
        {
            return new SmokeCheck(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// <c>shell:watch</c>: a grandchild whose line holds a harmless canary (the probe's own forbidden list, never a real harmful line) stops the
    /// command through the job's completion port, <c>cmd /c cmd /c echo &lt;canary&gt;</c> (the outer cmd is the judged line, skipped).
    /// </summary>
    public static SmokeCheck ProbeShellWatch()
    {
        const string name = "shell:watch";
        if (!OperatingSystem.IsWindows())
        {
            return new SmokeCheck(name, true, "skipped: not Windows");
        }

        try
        {
            string canary = "neon-smoke-canary-" + Guid.NewGuid().ToString("N");
            var containment = new ShellContainment
            {
                Limits = ShellJobLimits.Here,
                Watch = new ShellWatchPolice([canary], null, null, null, null),
            };
            string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var launch = new ProcessLaunch(cmd, null, "/c cmd /c echo " + canary, Path.GetTempPath(), "smoke watch", ShellKinds.Category, Containment: containment);
            using var session = new ShellRunner(TimeProvider.System).Start(launch, "smoke-watch");
            bool ended = session.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None).GetAwaiter().GetResult();
            return ended && session.StoppedBy == ShellStop.Watch
                ? new SmokeCheck(name, true, "a grandchild's canary line stopped the command (" + session.WatchHit?.Program + ")")
                : new SmokeCheck(name, false, ended ? "the command ended without the watch: exit " + (session.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "?") : "the command did not end in 20 s");
        }
        catch (Exception ex)
        {
            return new SmokeCheck(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// <c>shell:firewall</c> (2026-12-24): the two reads <i>Isolation network</i>'s <c>custom</c> makes before every command, the rules in the registry
    /// and who is in charge over COM, which the tests can't prove under AOT. Nothing is changed. A firewall that is off or taken over still passes:
    /// it was read.
    /// </summary>
    public static SmokeCheck ProbeShellFirewall()
    {
        const string name = "shell:firewall";
        if (!OperatingSystem.IsWindows())
        {
            return new SmokeCheck(name, true, "skipped: not Windows");
        }

        try
        {
            var system = new WindowsFirewallSystem(new Services.WindowsServiceSystem());
            int? rules = system.Rules()?.Count;
            var state = system.InCharge();
            return new SmokeCheck(name, rules is not null && state != FirewallState.Unreadable,
                (rules is { } count ? ShellText.Count(count) + " rules read" : "the rules couldn't be read") + "; "
                + (state == FirewallState.Match ? "Windows Firewall is in charge" : ShellText.FirewallReason(state)));
        }
        catch (Exception ex)
        {
            return new SmokeCheck(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// <c>shell:appcontainer</c>: a throwaway container granted a temp folder starts <c>cmd</c> in it; a write inside works and one to your user
    /// folder is refused. The grant is taken out and the container deleted after.
    /// </summary>
    public static SmokeCheck ProbeShellAppContainer()
    {
        const string name = "shell:appcontainer";
        if (!OperatingSystem.IsWindows())
        {
            return new SmokeCheck(name, true, "skipped: not Windows");
        }

        var system = new WindowsShellContainerSystem();
        string id = "smoke-" + Guid.NewGuid().ToString("N");
        string container = ShellContainer.NamePrefix + id;
        string folder = Path.Combine(Path.GetTempPath(), "neonsidekick-smoke-container-" + Guid.NewGuid().ToString("N"));
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string outside = Path.Combine(user, "neonsidekick-smoke-" + Guid.NewGuid().ToString("N") + ".txt");
        string? sid = null;
        try
        {
            Directory.CreateDirectory(folder);
            (sid, string createError) = system.CreateOrFind(container);
            if (sid is null)
            {
                return new SmokeCheck(name, false, "the container: " + createError);
            }

            if (system.Grant(folder, sid, modify: true) is { Ok: false } grant)
            {
                return new SmokeCheck(name, false, "the grant: " + grant.RootError);
            }

            var (containerFolder, folderError) = system.FolderOf(sid);
            if (containerFolder is null)
            {
                return new SmokeCheck(name, false, "the container's folder: " + folderError);
            }

            var want = new ShellIsolationWant(IsolationNetwork.None, folder, [], folder, folder, user, null);
            string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            int? Run(string line)
            {
                var containment = new ShellContainment
                {
                    Limits = ShellHost.Here.Limits(true),
                    Isolation = want,
                    Backend = ShellBackend.AppContainer,
                    Prepared = new ShellPrepared(id, sid, containerFolder, IsolationNetwork.None),
                };
                var launch = new ProcessLaunch(cmd, null, "/c " + line, folder, "smoke container", ShellKinds.Category, Containment: containment);
                using var session = new ShellRunner(TimeProvider.System).Start(launch, "smoke-container");
                return session.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None).GetAwaiter().GetResult() ? session.ExitCode : null;
            }

            string inside = Path.Combine(folder, "inside.txt");
            int? wrote = Run("echo ok> \"" + inside + "\"");
            if (wrote != 0 || !File.Exists(inside))
            {
                return new SmokeCheck(name, false, "a write inside the granted folder failed: exit " + (wrote?.ToString(CultureInfo.InvariantCulture) ?? "none"));
            }

            int? refused = Run("echo x> \"" + outside + "\"");
            bool held = refused is not 0 && !File.Exists(outside);
            string ui = ChildJob.AppInJob ? "without the UI limits (the app runs in a job)" : "with the UI limits";
            return new SmokeCheck(name, held, held ? "cmd ran contained, " + ui + ": a write inside worked, one to the user folder was refused" : "a write to the user folder got through");
        }
        catch (Exception ex)
        {
            return new SmokeCheck(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (sid is not null)
            {
                _ = system.Revoke(folder, sid);
            }

            _ = system.Delete(container);
            Files.WorkingDirectory.DeleteDirectoryQuietly(folder);
            try
            {
                File.Delete(outside);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // nothing more to do: the check already failed if it was written
            }
        }
    }

    /// <summary>
    /// <c>shell:seatbelt</c>: <c>sandbox-exec</c> is there, and a sandboxed <c>/bin/sh</c> writes inside its folder, can't read a file in a stand-in
    /// for the app's home, and can't write to your user folder.
    /// </summary>
    public static SmokeCheck ProbeShellSeatbelt()
    {
        const string name = "shell:seatbelt";
        if (!OperatingSystem.IsMacOS())
        {
            return new SmokeCheck(name, true, "skipped: not macOS");
        }

        if (!File.Exists(ShellHost.SandboxExec))
        {
            return new SmokeCheck(name, false, "sandbox-exec not found");
        }

        string folder = Path.Combine(Path.GetTempPath(), "neonsidekick-smoke-seatbelt-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(folder, "root");
        string home = Path.Combine(folder, "home");
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string outside = Path.Combine(user, "neonsidekick-smoke-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(home);
            string secret = Path.Combine(home, "secret.txt");
            File.WriteAllText(secret, "x");
            var want = new ShellIsolationWant(IsolationNetwork.None, root, [], null, home, user, null, DeniedSockets: ["/var/run/docker.sock"]);
            var containment = new ShellContainment { Isolation = want, Backend = ShellBackend.Seatbelt };
            string script = "echo ok > inside.txt && ! cat '" + secret + "' 2>/dev/null && ! (echo x > '" + outside + "') 2>/dev/null";
            var launch = new ProcessLaunch("/bin/sh", ["-c", script], null, root, "smoke seatbelt", ShellKinds.Category, Containment: containment);
            using var session = new ShellRunner(TimeProvider.System).Start(launch, "smoke-seatbelt");
            bool ended = session.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None).GetAwaiter().GetResult();
            bool held = ended && session.ExitCode == 0 && File.Exists(Path.Combine(root, "inside.txt")) && !File.Exists(outside);
            return new SmokeCheck(name, held, held ? "a write inside worked; the app's home stand-in and the user folder were refused" : "exit " + (session.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "none"));
        }
        catch (Exception ex)
        {
            return new SmokeCheck(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Files.WorkingDirectory.DeleteDirectoryQuietly(folder);
            try
            {
                File.Delete(outside);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // nothing more to do
            }
        }
    }
}
