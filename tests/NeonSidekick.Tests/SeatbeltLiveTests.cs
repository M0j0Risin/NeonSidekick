using System.Net;
using System.Net.Sockets;
using NeonSidekick.Shell;
using Xunit.Abstractions;

namespace NeonSidekick.Tests;

/// <summary>
/// The Mac's isolation proven on a Mac (2026-12-01, the shell sandboxing plan's §5 Proof; written after the branch's first CI run, which ran only
/// the pure profile tests): <c>/bin/sh</c> under the real <c>sandbox-exec</c> through the runner. Everything lives in a folder under your user
/// folder, outside the temp folders the profile lets a command write: a working folder, a stand-in for the app's home, and a stand-in user
/// folder with a <c>.ssh</c> and a <c>.gitconfig</c> (never the runner's real ones). Deleted after.
/// </summary>
public sealed class SeatbeltLiveTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _base;
    private readonly string _work;
    private readonly string _home;
    private readonly string _user;
    private readonly string _outside;

    public SeatbeltLiveTests(ITestOutputHelper output)
    {
        _output = output;
        _base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "neonsidekick-seatbelt-" + Guid.NewGuid().ToString("N"));
        _work = Directory.CreateDirectory(Path.Combine(_base, "work")).FullName;
        _home = Directory.CreateDirectory(Path.Combine(_base, "home")).FullName;
        _user = Directory.CreateDirectory(Path.Combine(_base, "user")).FullName;
        _outside = Directory.CreateDirectory(Path.Combine(_base, "outside")).FullName;
        File.WriteAllText(Path.Combine(_home, "secret.txt"), "secret");
        Directory.CreateDirectory(Path.Combine(_user, ".ssh"));
        File.WriteAllText(Path.Combine(_user, ".ssh", "config"), "Host x");
        File.WriteAllText(Path.Combine(_user, ".gitconfig"), "[user]");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_base, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a leftover under the user folder is harmless; the next run uses a new name
        }
    }

    private ShellIsolationWant Want(string working, IsolationNetwork network = IsolationNetwork.Internet, IReadOnlyList<string>? sockets = null) =>
        new(network, working, [], null, _home, _user, null, DockerSockets: sockets ?? []);

    private async Task<int?> RunAsync(ShellIsolationWant want, string script)
    {
        var containment = new ShellContainment { Isolation = want, Backend = ShellBackend.Seatbelt };
        var launch = new ProcessLaunch("/bin/sh", ["-c", script], null, want.WorkingFolder, script, ShellKinds.Category, Containment: containment);
        using var session = new ShellRunner(TimeProvider.System).Start(launch, "seatbelt-test");
        bool ended = await session.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None);
        await Task.Delay(100);
        var lines = new List<OutputLine>();
        session.Output.CopyFrom(0, lines);
        _output.WriteLine($"{script} → {(ended ? "exit " + session.ExitCode : "still running")}: {string.Join(" | ", lines.Select(l => l.Text))}");
        if (!ended)
        {
            session.Kill();
        }

        return ended ? session.ExitCode : null;
    }

    private static string Q(string path) => "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    [MacFact]
    public async Task Writes_OnlyInTheWorkingFolder()
    {
        string inside = Path.Combine(_work, "inside.txt");
        string outside = Path.Combine(_outside, "outside.txt");
        Assert.Equal(0, await RunAsync(Want(_work), "echo ok > " + Q(inside)));
        Assert.True(File.Exists(inside));
        Assert.NotEqual(0, await RunAsync(Want(_work), "echo x > " + Q(outside)));
        Assert.False(File.Exists(outside));
    }

    [MacFact]
    public async Task TheAppsHome_AndTheCredentialFolders_AreUnreadable_TheGitConfigReads()
    {
        Assert.NotEqual(0, await RunAsync(Want(_work), "cat " + Q(Path.Combine(_home, "secret.txt"))));
        Assert.NotEqual(0, await RunAsync(Want(_work), "cat " + Q(Path.Combine(_user, ".ssh", "config"))));
        Assert.Equal(0, await RunAsync(Want(_work), "cat " + Q(Path.Combine(_user, ".gitconfig"))));
    }

    /// <summary>The default working folder sits inside the app's home (<c>profiles/&lt;name&gt;/files</c>): allowed again after the home's deny.</summary>
    [MacFact]
    public async Task AWorkingFolderInsideTheAppsHome_IsWritable_TheRestOfTheHomeIsNot()
    {
        string files = Directory.CreateDirectory(Path.Combine(_home, "profiles", "p", "files")).FullName;
        Assert.Equal(0, await RunAsync(Want(files), "echo ok > " + Q(Path.Combine(files, "a.txt"))));
        Assert.NotEqual(0, await RunAsync(Want(files), "cat " + Q(Path.Combine(_home, "secret.txt"))));
    }

    /// <summary>A folder name that would end an SBPL string early: every path is a <c>-D</c> parameter, never spliced into the profile.</summary>
    [MacFact]
    public async Task AnOddFolderName_StillSandboxes()
    {
        string odd = Directory.CreateDirectory(Path.Combine(_base, "a \"b\" (c)\\d")).FullName;
        Assert.Equal(0, await RunAsync(Want(odd), "echo ok > " + Q(Path.Combine(odd, "a.txt"))));
        Assert.NotEqual(0, await RunAsync(Want(odd), "echo x > " + Q(Path.Combine(_outside, "b.txt"))));
        Assert.False(File.Exists(Path.Combine(_outside, "b.txt")));
    }

    /// <summary>Loopback is closed under <c>internet</c>, and the Docker socket by its path (one write-up says Unix sockets stay open once any network is).</summary>
    [MacFact]
    public async Task Loopback_AndADockerSocket_AreRefused_UnderInternet()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Assert.NotEqual(0, await RunAsync(Want(_work), "/usr/bin/nc -z -w 3 127.0.0.1 " + port.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        string socketPath = Path.Combine(_base, "docker.sock");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(socketPath));
        socket.Listen(1);
        Assert.NotEqual(0, await RunAsync(Want(_work, sockets: [socketPath]), "/usr/bin/nc -z -U " + Q(socketPath)));
    }

    /// <summary><c>open</c> and AppleScript hand a program to LaunchServices and Apple Events, outside the sandbox: both refused.</summary>
    [MacFact]
    public async Task Open_AndOsascript_Fail()
    {
        Assert.NotEqual(0, await RunAsync(Want(_work), "open -g -a TextEdit"));
        Assert.NotEqual(0, await RunAsync(Want(_work), "osascript -e 'tell application \"Finder\" to get name'"));   // null (killed at 20 s) counts too
    }
}
