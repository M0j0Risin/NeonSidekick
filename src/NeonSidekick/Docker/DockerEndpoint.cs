using NeonSidekick.Settings;

namespace NeonSidekick.Docker;

/// <summary>
/// A chosen Docker container as a <c>/server</c> choice (2026-10-02, the user's ask, after their tray app DockerLlmPicker: the
/// vLLM and SGLang containers they keep, ticked on <c>/settings</c>' Docker tab, offered as servers, one of them running at a time
/// so the GPU is never asked to hold two — unless <c>Docker containers one at a time</c> is off, 2026-11-10, when they run side by side,
/// each on its own host port and share of the GPU's memory). As with the embedded model (<see cref="EmbeddedLlm.EmbeddedEndpoint"/>), the
/// provider is told by the URL alone: <see cref="AppSettingsData.LlmUrl"/> saved as <c>http://docker.localhost/&lt;container&gt;/v1</c>
/// names the container, so <c>Model › Server</c> stays the one place the choice lives — a profile switch, <c>/server</c>,
/// <c>--url docker:&lt;name&gt;</c> and <c>NEONSIDEKICK_LLM_URL</c> all route it the same way. The URL is a sentinel, never a place:
/// the container's published port is found at each start (<see cref="DockerServerHost"/>) and carried as
/// <see cref="Llm.LlmEndpoint.LiveUrl"/>; <c>.localhost</c> keeps a request posted to it by mistake on this machine.
/// <para>Only the containers <c>Docker server containers</c> names take part: a container unticked since its URL was saved stands
/// for nothing (<see cref="SwitchedOff"/>), and no switch or clear ever touches a container that is not chosen.</para>
/// </summary>
public static class DockerEndpoint
{
    /// <summary>The sentinel's host; a base URL on it is a Docker container. Pinned.</summary>
    public const string Host = "docker.localhost";

    /// <summary><c>/server docker</c>: the chosen containers' rows alone (not a URL alias: there is no one container it means).</summary>
    public const string Alias = "docker";

    /// <summary>The typed form of one container's URL, wherever a URL is typed: <c>docker:&lt;name&gt;</c>.</summary>
    public const string AliasPrefix = "docker:";

    /// <summary>The server picker's name for the rows (fits <c>SettingsMenu.ServerNameWidth</c>). Pinned.</summary>
    public const string ServerName = "Docker";

    /// <summary>Whether <paramref name="name"/> is a Docker container name (<c>[a-zA-Z0-9][a-zA-Z0-9_.-]*</c>): one that fits the URL's path as it is.</summary>
    public static bool IsName(string? name) =>
        !string.IsNullOrEmpty(name) && char.IsAsciiLetterOrDigit(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-');

    /// <summary>The sentinel for container <paramref name="container"/>: <c>http://docker.localhost/&lt;container&gt;/v1</c>.</summary>
    public static Uri BaseUrl(string container)
    {
        if (!IsName(container))
        {
            throw new ArgumentException($"'{container}' is not a Docker container name.", nameof(container));
        }

        return new Uri("http://" + Host + "/" + container + "/v1");
    }

    /// <summary>
    /// Whether a server at <paramref name="baseUrl"/> leaves this machine's GPU alone (2026-10-10, the user's call): the Claude Code
    /// server, the Anthropic and OpenAI APIs, and any host but this machine. Connecting to one then keeps a chosen container running
    /// (bots and advisors may still share it); the embedded model, another container and a server on this machine (loopback, a
    /// <c>.localhost</c> name, or <paramref name="machine"/>, the computer's own name) would compete for the GPU, so the container
    /// stops first, as every connect did until now. A LAN address that happens to be this machine's own is not recognised. Pure.
    /// </summary>
    public static bool LeavesTheGpuAlone(Uri baseUrl, string? machine = null)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        if (IsDocker(baseUrl) || EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(baseUrl))
        {
            return false;
        }

        if (Claude.ClaudeCliEndpoint.IsClaudeCli(baseUrl) || Llm.ApiKeys.IsHostedApi(baseUrl))
        {
            return true;
        }

        // 0.0.0.0 and :: (2026-10-26, the review's R35): a server's own every-address bind, typed as its URL, reaches this machine.
        string host = baseUrl.Host;
        bool thisMachine = baseUrl.IsLoopback
            || host is "0.0.0.0" or "[::]"
            || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, machine ?? Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        return !thisMachine;
    }

    /// <summary>Whether <paramref name="baseUrl"/> is a Docker container's sentinel.</summary>
    public static bool IsDocker(Uri? baseUrl) =>
        baseUrl is not null && string.Equals(baseUrl.Host, Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="url"/> (a saved setting, possibly blank, the typed <c>docker:&lt;name&gt;</c> or malformed) names a Docker container.</summary>
    public static bool IsDocker(string? url) => ContainerOf(url) is not null;

    /// <summary>The container a sentinel names (its first path segment), or null.</summary>
    public static string? ContainerOf(Uri? baseUrl)
    {
        if (!IsDocker(baseUrl))
        {
            return null;
        }

        string name = baseUrl!.AbsolutePath.Trim('/').Split('/')[0];
        return IsName(name) ? name : null;
    }

    /// <summary>The container <paramref name="url"/> names: <c>docker:&lt;name&gt;</c> or the sentinel; null for anything else. The typed form is read first, since <c>docker:x</c> also parses as a URL of scheme <c>docker</c>.</summary>
    public static string? ContainerOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        string trimmed = url.Trim();
        if (trimmed.StartsWith(AliasPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string name = trimmed[AliasPrefix.Length..].Trim();
            return IsName(name) ? name : null;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed) ? ContainerOf(parsed) : null;
    }

    /// <summary>The containers <c>Docker server containers</c> names, trimmed, distinct (ordinal: Docker's names are case-sensitive), in the list's order.</summary>
    public static IReadOnlyList<string> ChosenNames(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return (effective.DockerServerContainers ?? []).Select(n => (n ?? "").Trim()).Where(IsName).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Whether this machine can run Docker servers at all: Windows only (2026-10-14, one place for the check <see cref="Offered"/> and
    /// the Connect a model page share): Docker Desktop on a Mac passes no GPU to containers, so vLLM and SGLang cannot serve there.
    /// </summary>
    public static bool Here => OperatingSystem.IsWindows();

    /// <summary>Whether Docker servers are offered at all: the switch on, on Windows (<see cref="Here"/>), and at least one container chosen.</summary>
    public static bool Offered(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.DockerServers && Here && ChosenNames(effective).Count > 0;
    }

    /// <summary>
    /// Whether <paramref name="effective"/> offers container <paramref name="name"/> (2026-11-11, the review of the one-local-model change: one
    /// check for the URL's container and the ones a session runs): Docker servers offered, and the name ticked.
    /// </summary>
    public static bool Offers(AppSettingsData effective, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Offered(effective) && ChosenNames(effective).Contains(name, StringComparer.Ordinal);
    }

    /// <summary>Whether <paramref name="effective"/>'s URL names a chosen container while Docker servers are offered.</summary>
    public static bool Chosen(AppSettingsData effective) =>
        ContainerOf(effective.LlmUrl) is { } name && Offers(effective, name);

    /// <summary>
    /// Whether <paramref name="effective"/>'s URL names a container that is no longer offered (the switch off, the container
    /// unticked): the saved sentinel then stands for nothing, and a connect finds a server as a blank URL would — the Claude
    /// CLI's rule.
    /// </summary>
    public static bool SwitchedOff(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return IsDocker(effective.LlmUrl) && !Chosen(effective);
    }
}
