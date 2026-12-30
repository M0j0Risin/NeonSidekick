using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.WebUi;

/// <summary>
/// One network adapter as <see cref="WebUiController.ChooseAddresses"/> weighs it: its kind, its IPv4 addresses, whether it has an IPv4 gateway,
/// its speed, and <paramref name="Names"/>, its name and description together (later on 2026-10-14: Windows' "Tailscale" / "Tailscale Tunnel",
/// so a renamed adapter still reads as Tailscale's; <see cref="WebUiController.IsTailscaleAdapter(WebUiAdapter)"/>).
/// </summary>
public sealed record WebUiAdapter(NetworkInterfaceType Type, IReadOnlyList<IPAddress> Addresses, bool HasGateway, long Speed, string Names = "");

/// <summary>A sign-in address <see cref="WebUiController.ChooseAddresses"/> chose, and whether it is Tailscale's (later on 2026-10-14: its tab says so).</summary>
public sealed record WebUiAddress(string Host, bool Tailscale);

/// <summary>
/// A sign-in link (the token in it, never logged) and its kind: the home network's, Tailscale's (later on 2026-10-14), or the HTTPS address's
/// (2026-10-31: Tailscale Serve's, or the one <i>WebUI › HTTPS address</i> names; one kind, not two flags, since 2026-11-01, the review's P2-12).
/// </summary>
public sealed record WebUiLink(string Url, WebUiLinkKind Kind = WebUiLinkKind.Home);

/// <summary>
/// What an address tab is (2026-10-31): the home network's, Tailscale's plain-http one, or the HTTPS one; <c>localhost</c>'s since 2026-11-08
/// (review P1-1), marked where the running server's links are made, so its tab (no QR code) and its copy never guess it from the settings.
/// </summary>
public enum WebUiLinkKind
{
    Home,
    Tailscale,
    Https,
    Localhost,
}

/// <summary>What the Web UI should be doing: serving or not, on which port, to whom, with which token (plain, never logged).</summary>
public sealed record WebUiWanted(bool On, int Port, WebUiAudience Audience, string Token)
{
    /// <summary>Not serving.</summary>
    public static WebUiWanted Off { get; } = new(false, 0, WebUiAudience.LocalAreaNetwork, "");

    /// <summary>The token left out (a record's own <c>ToString</c> would print it).</summary>
    public override string ToString() => On ? "on " + WebUiReach.Name(Audience) + ":" + Port : "off";
}

/// <summary>
/// Starts, stops and restarts the Web UI's server as the settings say (2026-10-14): <see cref="ReconcileAsync"/> moves to the wanted
/// state — one call at a time, behind a gate, so two restarts never fight over the port — and does nothing when the server already
/// runs as wanted, or a start failed for exactly this wanted state (the idle line's backstop asks again at every loop). A port that
/// cannot be bound is one notice for the cause found (<see cref="WebUiPortProblem"/>, 2026-12-18) and the server stays off. The notices go
/// through the session's queue (<see cref="WebUiSession.Notice"/>), so the screen prints them on its own task.
/// </summary>
public sealed class WebUiController : IAsyncDisposable
{
    private const string Category = "WebUi";

    private readonly Func<IWebUiBackend, IWebUiHost>? _factory;
    private readonly WebUiSession _session;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IWebUiHost? _host;
    private readonly Func<int, Task<bool>> _anotherCopy;
    private WebUiWanted _settled = WebUiWanted.Off;
    private volatile WebUiPortProblem _problem;
    private bool _disposed;

    /// <param name="factory">Makes a server over the session (<see cref="WebUiHost"/> in the app); null = no Web UI in this build.</param>
    /// <param name="anotherCopy">Whether a taken port is another copy of the app's (<see cref="WebUiPortCheck.AnotherCopyAsync"/>; the tests' own).</param>
    public WebUiController(Func<IWebUiBackend, IWebUiHost>? factory, WebUiSession session, Func<int, Task<bool>>? anotherCopy = null)
    {
        _factory = factory;
        _anotherCopy = anotherCopy ?? WebUiPortCheck.AnotherCopyAsync;
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Whether this build has a server at all.</summary>
    public bool Available => _factory is not null;

    /// <summary>Whether it serves now.</summary>
    public bool Serving => Volatile.Read(ref _host) is not null;

    /// <summary>The port it serves on, or 0.</summary>
    public int Port => Volatile.Read(ref _host)?.Port ?? 0;

    /// <summary>The id of the server it runs now (<see cref="IWebUiHost.RunId"/>), or empty.</summary>
    public string RunId => Volatile.Read(ref _host)?.RunId ?? "";

    /// <summary>Why it isn't serving, when the last start failed (2026-12-18): what <c>/webui</c>'s pane and <c>/webui browser</c> say.</summary>
    public WebUiPortProblem Problem => _problem;

    /// <summary>To whom it serves now.</summary>
    public WebUiAudience Audience => _settled.Audience;

    /// <summary>Moves to <paramref name="wanted"/>: a stop, a start, a restart, or nothing.</summary>
    /// <param name="retry">Start again when the last start failed for this same state (2026-12-19, <c>/webui</c>: the port may be free now); off for the idle
    /// line's backstop, which asks at every loop.</param>
    /// <param name="quiet">A start that fails queues no notice: the caller shows why itself.</param>
    public async Task ReconcileAsync(WebUiWanted wanted, bool retry = false, bool quiet = false)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        if (_factory is null)
        {
            return;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed || (wanted == _settled && !(retry && wanted.On && _host is null && _problem != WebUiPortProblem.None)))
            {
                return;
            }

            if (_host is { } running)
            {
                Volatile.Write(ref _host, null);
                await StopQuietlyAsync(running).ConfigureAwait(false);
                if (!wanted.On)
                {
                    _session.Notice(WebUiText.StoppedNotice);
                }
            }

            _settled = wanted;
            _problem = WebUiPortProblem.None;
            if (!wanted.On)
            {
                return;
            }

            var host = _factory(_session);
            bool? anotherCopy = null;
            if (host.PortHasListener(wanted.Port))
            {
                // Asked first (2026-12-19): beside a copy that serves localhost alone, every address still binds, and the other way round.
                anotherCopy = await _anotherCopy(wanted.Port).ConfigureAwait(false);
                if (anotherCopy == true)
                {
                    await FailedAsync(WebUiPortProblem.AnotherCopy, "another copy answers on it").ConfigureAwait(false);
                    return;
                }
            }

            try
            {
                await host.StartAsync(new WebUiBinding(wanted.Audience, wanted.Port, wanted.Token), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidOperationException)
            {
                var problem = WebUiPortCheck.KindOf(e);
                if (problem == WebUiPortProblem.InUse && (anotherCopy ?? await _anotherCopy(wanted.Port).ConfigureAwait(false)))
                {
                    problem = WebUiPortProblem.AnotherCopy;
                }

                await FailedAsync(problem, e.Message).ConfigureAwait(false);
                return;
            }

            Volatile.Write(ref _host, host);
            // A start writes nothing in the transcript (2026-10-17, the user's ask: the address and the firewall's warning were noise at
            // every start); the log keeps the address, and /webui shows it with the sign-in link.
            string address = wanted.Audience == WebUiAudience.Local ? "localhost" : PrivateAddresses().FirstOrDefault()?.Host ?? "localhost";
            DiagnosticLog.Info(Category, "Web UI serving " + wanted + " at " + WebUiAuth.Address(address, host.Port) + ".");

            async Task FailedAsync(WebUiPortProblem problem, string reason)
            {
                // Info, not a warning (2026-12-18): the screen prints warnings, and the notice says it already; the log keeps the whole reason.
                DiagnosticLog.Info(Category, "Web UI: port " + wanted.Port + " could not be opened (" + problem + "): " + reason);
                _problem = problem;
                if (!quiet)
                {
                    _session.Notice(WebUiText.PortFailed(wanted.Port, problem, reason, OperatingSystem.IsWindows()), error: problem != WebUiPortProblem.AnotherCopy);
                }

                await StopQuietlyAsync(host).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// A one-time sign-in link at <paramref name="baseAddress"/> from the running server (later on 2026-10-15; at any base since 2026-10-31, the
    /// HTTPS tab's double-click; the one API since 2026-11-01, the review's P1-12), or null while it serves none.
    /// </summary>
    public string? OneTimeLinkAt(string baseAddress) => Volatile.Read(ref _host)?.OneTimeLinkAt(baseAddress);

    /// <summary>Whether <paramref name="link"/>, from <see cref="OneTimeLinkAt"/>, is still unused and good (2026-11-02, review P12-5); false while serving none.</summary>
    public bool OneTimeLinkGood(string link) => Volatile.Read(ref _host)?.OneTimeLinkGood(link) ?? false;

    /// <summary>
    /// The sign-in links for <paramref name="token"/>: <c>localhost</c> under <c>local</c> (never Tailscale's), each chosen private IPv4 address under
    /// <c>lan</c>, Tailscale's marked (later on 2026-10-14). With <paramref name="https"/> (2026-10-31), its link first, marked, the others after it unchanged.
    /// <paramref name="httpsLink"/> (2026-11-02, review P12-5) is the HTTPS entry's link in place of the token's: a one-time link for a public
    /// (Funnel) address under <c>local</c>, where the long-lived token would sign in anyone it reached. The one builder of every caller's HTTPS entry.
    /// </summary>
    public IReadOnlyList<WebUiLink> Links(string token, WebUiHttps? https = null, string? httpsLink = null)
    {
        if (!Serving)
        {
            return [];
        }

        IReadOnlyList<WebUiAddress> hosts = Audience == WebUiAudience.Local ? [new WebUiAddress("localhost", false)] : PrivateAddresses();
        var plain = hosts.Select(h => new WebUiLink(WebUiAuth.SignInLink(h.Host, Port, token),
            Audience == WebUiAudience.Local ? WebUiLinkKind.Localhost : h.Tailscale ? WebUiLinkKind.Tailscale : WebUiLinkKind.Home));
        return https is null ? [.. plain] : [new WebUiLink(httpsLink ?? WebUiAuth.SignInLinkAt(https.Address, token), WebUiLinkKind.Https), .. plain];
    }

    /// <summary>
    /// The addresses a phone on the home network reaches this machine at, best first (2026-10-14, the user's ask: <c>/webui</c> listed a VPN's
    /// tunnel and WSL's virtual switch beside the home network's): read from the interfaces that are up and chosen by <see cref="ChooseAddresses"/>.
    /// </summary>
    public static IReadOnlyList<WebUiAddress> PrivateAddresses() => ChooseAddresses(UpAdapters());

    /// <summary>
    /// The adapters that are up, as <see cref="ChooseAddresses"/> and <see cref="TailscaleServe.TailscaleUp"/> weigh them (2026-10-31: the
    /// Serve detector's gate reads them too); none when the interfaces can't be read. IPv4 and IPv6 addresses both (2026-11-01, the review's
    /// P7-2: a tailnet holding only Tailscale's IPv6 range still opens the gate); <see cref="ChooseAddresses"/> keeps the IPv4 ones.
    /// </summary>
    public static IReadOnlyList<WebUiAdapter> UpAdapters()
    {
        var adapters = new List<WebUiAdapter>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }

                var properties = nic.GetIPProperties();
                adapters.Add(new WebUiAdapter(
                    nic.NetworkInterfaceType,
                    [.. properties.UnicastAddresses.Select(u => u.Address).Where(a => a.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)],
                    properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)),
                    nic.Speed,
                    nic.Name + " " + nic.Description));
            }
        }
        catch (NetworkInformationException e)
        {
            DiagnosticLog.Debug(Category, "Web UI: the network interfaces could not be read: " + e.Message);
        }

        return adapters;
    }

    /// <summary>
    /// The sign-in addresses among <paramref name="adapters"/>: the private IPv4 addresses (no loopback, no link-local) of the physical ones —
    /// Ethernet or Wi-Fi — that have an IPv4 gateway, the fastest first. A VPN's tunnel (NordLynx, Tailscale: a virtual type) and Hyper-V's
    /// switch for WSL (Ethernet, but no gateway) are left out; a browser through them still connects when its address is typed. When no
    /// adapter passes, every private address is offered, as before, so the pane is never without a link. Tailscale's address, for a phone away
    /// from home, comes first (2026-10-17, the user's ask: its link works at home and away, so its tab is the one to open on; it followed the
    /// home network's until then): in the tailnet range (100.64/10) and on Tailscale's own adapter (later on 2026-10-14, the user's
    /// pick: a provider's carrier-grade NAT address or another VPN can hold the range too, <see cref="IsTailscaleAdapter(WebUiAdapter)"/>). An
    /// address is marked Tailscale's by the same test, in the fallback too (first there as well), where a 100.x on another tunnel is listed
    /// unmarked. IPv4 only (2026-11-01, the review's P7-2): each adapter's IPv6 addresses are dropped first, in this one place, since
    /// <see cref="Web.LanPolicy.IsPrivate"/> would pass a ULA or Tailscale's fd7a::/48 as a tab. Pure.
    /// </summary>
    public static IReadOnlyList<WebUiAddress> ChooseAddresses(IReadOnlyList<WebUiAdapter> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        adapters = [.. adapters.Select(a => a with { Addresses = [.. a.Addresses.Where(x => x.AddressFamily == AddressFamily.InterNetwork)] })];
        static bool Usable(IPAddress address)
        {
            byte[] bytes = address.GetAddressBytes();
            return !IPAddress.IsLoopback(address) && !(bytes[0] == 169 && bytes[1] == 254) && Web.LanPolicy.IsPrivate(address);
        }

        static IEnumerable<WebUiAddress> Addresses(IEnumerable<WebUiAdapter> from) =>
            from.SelectMany(a => a.Addresses.Where(Usable).Select(address => new WebUiAddress(address.ToString(), IsTailscaleAdapter(a) && IsTailnet(address))))
                .DistinctBy(a => a.Host, StringComparer.Ordinal);

        var home = Addresses(adapters.Where(a => a.HasGateway && IsPhysical(a.Type)).OrderByDescending(a => a.Speed)).ToList();
        if (home.Count == 0)
        {
            // Tailscale's first here too (2026-10-17); a stable sort keeps the rest in the adapters' order.
            return [.. Addresses(adapters.Where(a => a.Type != NetworkInterfaceType.Loopback)).OrderByDescending(a => a.Tailscale)];
        }

        // Tailscale's own address (later on 2026-10-14, the user's ask): its tailnet range, 100.64.0.0/10, on Tailscale's adapter (later that
        // day), so a phone away from home has a code to scan too — while NordLynx's 10.x, WSL's 172.x and any other 100.x stay off the pane.
        // First since 2026-10-17 (the user's ask), the home network's after it.
        var tailnet = TailnetAddresses(adapters).Select(a => new WebUiAddress(a.ToString(), true));
        return [.. tailnet.Concat(home).DistinctBy(a => a.Host, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The tailnet addresses Tailscale's own adapters hold (2026-11-01, the review's P3-8: one test for the Serve detector's gate and the tabs):
    /// <see cref="IsTailscaleAdapter(WebUiAdapter)"/> and <see cref="IsTailnet"/>. Pure.
    /// </summary>
    public static IEnumerable<IPAddress> TailnetAddresses(IEnumerable<WebUiAdapter> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        return adapters.Where(IsTailscaleAdapter).SelectMany(a => a.Addresses).Where(IsTailnet);
    }

    /// <summary>
    /// Whether <paramref name="adapter"/> is Tailscale's own (later on 2026-10-14, the user's pick): its name or description says Tailscale
    /// (Windows: "Tailscale" / "Tailscale Tunnel"). Off Windows a <c>utun</c> interface counts too, as macOS names Tailscale's tunnel
    /// <c>utunN</c> with nothing naming Tailscale; its type is not read there (.NET's type for a utun on macOS is unproven), so another
    /// VPN's utun holding a tailnet-range address would pass. Pure.
    /// </summary>
    public static bool IsTailscaleAdapter(WebUiAdapter adapter, bool windows)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return adapter.Names.Contains("tailscale", StringComparison.OrdinalIgnoreCase)
            || (!windows && adapter.Names.StartsWith("utun", StringComparison.Ordinal));
    }

    /// <summary><see cref="IsTailscaleAdapter(WebUiAdapter, bool)"/> on this machine.</summary>
    public static bool IsTailscaleAdapter(WebUiAdapter adapter) => IsTailscaleAdapter(adapter, OperatingSystem.IsWindows());

    /// <summary>
    /// Whether <paramref name="address"/> is in Tailscale's tailnet range: the carrier-grade NAT block 100.64.0.0/10, or (2026-11-01, the review's
    /// P7-2) Tailscale's IPv6 block fd7a:115c:a1e0::/48. A mapped IPv4 address is read as IPv4.
    /// </summary>
    public static bool IsTailnet(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        byte[] bytes = address.GetAddressBytes();
        return address.AddressFamily == AddressFamily.InterNetwork
            ? bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127
            : bytes is [0xfd, 0x7a, 0x11, 0x5c, 0xa1, 0xe0, ..];
    }

    /// <summary>Whether <paramref name="type"/> is a wired or wireless card rather than a tunnel, a dial-up link or the loopback.</summary>
    public static bool IsPhysical(NetworkInterfaceType type) => type is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
        or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit;

    private static async Task StopQuietlyAsync(IWebUiHost host)
    {
        try
        {
            await host.StopAsync().ConfigureAwait(false);
            await host.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the server's stop failed: " + e.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            if (_host is { } host)
            {
                Volatile.Write(ref _host, null);
                await StopQuietlyAsync(host).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
