using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;

namespace NeonSidekick.WebUi;

/// <summary>Why the Web UI's port could not be opened (2026-12-18, the user's report: a second copy of the app guessed at everything but itself).</summary>
public enum WebUiPortProblem
{
    /// <summary>No failure: serving, off, or still starting.</summary>
    None,

    /// <summary>Another running copy of the app serves the Web UI there.</summary>
    AnotherCopy,

    /// <summary>Another program has the port.</summary>
    InUse,

    /// <summary>The system refused it: on Windows, a port in a reserved range.</summary>
    Denied,

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>What a failed start's exception says, and who has the port.</summary>
public static class WebUiPortCheck
{
    /// <summary>How long the port is asked who serves it: it is this machine's loopback, so a slow answer is no copy of the app.</summary>
    public static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The kind of <paramref name="e"/>, its whole chain of inner exceptions read: Kestrel wraps the socket's error twice (an <see cref="IOException"/>
    /// over <see cref="AddressInUseException"/>), and one level deep it read as "other", the raw English shown. Never <see cref="WebUiPortProblem.AnotherCopy"/>,
    /// which only <see cref="AnotherCopyAsync"/> can tell. Pure.
    /// </summary>
    public static WebUiPortProblem KindOf(Exception e)
    {
        ArgumentNullException.ThrowIfNull(e);
        for (Exception? inner = e; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case SocketException { SocketErrorCode: SocketError.AccessDenied }:
                    return WebUiPortProblem.Denied;
                case SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } or AddressInUseException:
                    return WebUiPortProblem.InUse;
            }
        }

        return WebUiPortProblem.Other;
    }

    /// <summary>
    /// Whether <paramref name="port"/> on this machine answers as the app does: <c>/health</c> with <see cref="WebUiHost.HealthHeader"/>. Both reaches
    /// listen on loopback. No proxy, no redirect, <see cref="ProbeLimit"/>; anything else, an error or silence is another program.
    /// </summary>
    public static Task<bool> AnotherCopyAsync(int port) =>
        HealthyAsync("http://" + WebUiText.LoopbackHost + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture), ProbeLimit);

    /// <summary>How long the Web UI's HTTPS address is given to answer (2026-12-28): through Tailscale or a proxy, so longer than loopback's.</summary>
    public static readonly TimeSpan AddressLimit = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Whether the Web UI answers at <paramref name="baseAddress"/> (2026-12-28, the user's ask: Ctrl+W opens the HTTPS address, so it is asked before a
    /// sign-in link goes there): the same request as <see cref="AnotherCopyAsync"/>'s, the certificate checked as any browser checks it. It carries no token.
    /// Only the server <paramref name="runId"/> names (<see cref="WebUiHost.RunHeader"/>, 2026-12-30, the review's #8): two copies can share one typed address,
    /// and the link would have carried this copy's token to the other. An older copy names none, so it is another's.
    /// </summary>
    public static Task<bool> AnswersAsync(string baseAddress, string runId) => HealthyAsync(baseAddress, AddressLimit, runId);

    private static async Task<bool> HealthyAsync(string baseAddress, TimeSpan limit, string? runId = null)
    {
        using var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { Timeout = limit };
        try
        {
            using var response = await client.GetAsync(new Uri(baseAddress.TrimEnd('/') + WebUiHost.HealthPath), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            return response.IsSuccessStatusCode && response.Headers.Contains(WebUiHost.HealthHeader)
                && (runId is null || (response.Headers.TryGetValues(WebUiHost.RunHeader, out var named) && named.Contains(runId, StringComparer.Ordinal) && runId.Length > 0));
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or UriFormatException)
        {
            return false;
        }
    }
}
