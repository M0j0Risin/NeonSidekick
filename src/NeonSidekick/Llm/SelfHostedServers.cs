using System.Globalization;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// The saved LLM servers' rules (2026-12-09, the twinkling-stream plan's Item #6), pure: the URL's form (<see cref="Normalize"/>, over
/// <see cref="LlmEndpoint.NormalizeBaseUrl(string)"/>, so the list, <c>Model › Server</c> and the probe can't disagree), finding an entry, adding one
/// (never a sentinel: the embedded model, Claude Code, a Docker container's URL or a hosted API), and a name's checks (<see cref="NameProblem"/>).
/// Keys and connections go by URL; the name is display only.
/// </summary>
public static class SelfHostedServers
{
    /// <summary>The longest name (the manager pane and the <c>Model › Server</c> row show it whole; the picker's column cuts it).</summary>
    public const int NameMax = 32;

    /// <summary>Whether <paramref name="url"/> is a self-hosted server's: http(s), and none of the sentinels or hosted APIs.</summary>
    public static bool IsSelfHosted(Uri? url) =>
        url is not null && url.IsAbsoluteUri && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
        && !EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(url) && !Claude.ClaudeCliEndpoint.IsClaudeCli(url)
        && !Docker.DockerEndpoint.IsDocker(url) && !ApiKeys.IsHostedApi(url);

    /// <summary>Whether a saved or typed <paramref name="url"/> is a self-hosted server's (false for blank or malformed text).</summary>
    public static bool IsSelfHosted(string? url) => TryNormalize(url) is { } parsed && IsSelfHosted(parsed);

    /// <summary>
    /// A typed or saved URL in the list's form: one <c>/v1</c> at the end (rule 1), the host lowercased (rule 4); with <paramref name="addScheme"/>
    /// (the list's Add and <c>/server &lt;url&gt;</c>) a URL typed without a scheme gets <c>http://</c> (rule 2). Throws <see cref="ArgumentException"/> as
    /// <see cref="LlmEndpoint.NormalizeBaseUrl(string)"/> does.
    /// </summary>
    public static Uri Normalize(string raw, bool addScheme = false)
    {
        ArgumentNullException.ThrowIfNull(raw);
        string text = raw.Trim();
        if (addScheme && text.Length > 0 && !text.Contains("://", StringComparison.Ordinal) && !IsAlias(text))
        {
            text = "http://" + text;
        }

        var parsed = LlmEndpoint.NormalizeBaseUrl(text);
        var builder = new UriBuilder(parsed) { Host = parsed.Host.ToLowerInvariant() };
        return builder.Uri;
    }

    /// <summary><see cref="Normalize"/>, or null for blank or malformed text.</summary>
    public static Uri? TryNormalize(string? raw, bool addScheme = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return Normalize(raw, addScheme);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The URL as the list keeps it: <see cref="Normalize"/>'s absolute form.</summary>
    public static string Spelled(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.AbsoluteUri;
    }

    /// <summary>
    /// Whether the typed text names a port (rule 3, told before parsing: <c>http://box</c> has none, <c>http://box:80</c> has one). An IPv6 literal's
    /// colons inside its brackets don't count.
    /// </summary>
    public static bool HasPort(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        string text = raw.Trim();
        int scheme = text.IndexOf("://", StringComparison.Ordinal);
        string rest = scheme >= 0 ? text[(scheme + 3)..] : text;
        int end = rest.IndexOfAny(['/', '?', '#']);
        string authority = end >= 0 ? rest[..end] : rest;
        int at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            authority = authority[(at + 1)..];
        }

        if (authority.StartsWith('['))
        {
            int close = authority.IndexOf(']', StringComparison.Ordinal);
            return close >= 0 && close + 1 < authority.Length && authority[close + 1] == ':';
        }

        return authority.Contains(':', StringComparison.Ordinal);
    }

    /// <summary>The URL typed with another port: rule 3's search tries each.</summary>
    public static Uri WithPort(Uri url, int port)
    {
        ArgumentNullException.ThrowIfNull(url);
        return new UriBuilder(url) { Port = port }.Uri;
    }

    /// <summary>The ports rule 3's search tries for a URL typed without one: the usual servers' ports, then the scheme's own (80, or 443 for https).</summary>
    public static IReadOnlyList<int> SearchPorts(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        int own = url.Scheme == Uri.UriSchemeHttps ? 443 : 80;
        return [.. LlmEndpointProbe.CandidatePorts.Where(p => p != own), own];
    }

    /// <summary>
    /// Rule 3's search (2026-12-09, the user's ask: a server is rarely on 80): <paramref name="url"/> asked on each of <see cref="SearchPorts"/> at
    /// once through <paramref name="probe"/> (a 401 or 403 counts), the ones that answered in the ports' order.
    /// </summary>
    public static async Task<IReadOnlyList<(Uri Url, ProbeResult Result)>> FindPortsAsync(Uri url, Func<Uri, CancellationToken, Task<ProbeResult>> probe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(probe);
        var urls = SearchPorts(url).Select(port => WithPort(url, port)).ToList();
        var results = await Task.WhenAll(urls.Select(u => probe(u, cancellationToken))).ConfigureAwait(false);
        return urls.Zip(results).Where(pair => pair.Second.Exists).Select(pair => (pair.First, pair.Second)).ToList();
    }

    private static bool IsAlias(string text) =>
        string.Equals(text, EmbeddedLlm.EmbeddedEndpoint.Alias, StringComparison.OrdinalIgnoreCase)
        || string.Equals(text, Claude.ClaudeCliEndpoint.Alias, StringComparison.OrdinalIgnoreCase)
        || text.StartsWith(Docker.DockerEndpoint.AliasPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The entry for <paramref name="url"/>: a Docker container's by its name (<c>docker:&lt;name&gt;</c>, or the sentinel's container), any other by
    /// its normalized URL. Null for none.
    /// </summary>
    public static SelfHostedServer? Find(IReadOnlyList<SelfHostedServer>? list, Uri? url)
    {
        if (list is null || list.Count == 0 || url is null)
        {
            return null;
        }

        if (Docker.DockerEndpoint.ContainerOf(url) is { } container)
        {
            return list.FirstOrDefault(entry => string.Equals(Docker.DockerEndpoint.ContainerOf(entry.Url), container, StringComparison.Ordinal));
        }

        // The URL in the list's form first (2026-12-09): http://box:1234 and http://box:1234/v1 are one server.
        string key = KeyOf(TryNormalize(url.AbsoluteUri) ?? url);
        return list.FirstOrDefault(entry => !Docker.DockerEndpoint.IsDocker(entry.Url) && TryNormalize(entry.Url) is { } saved && KeyOf(saved) == key);
    }

    /// <summary><see cref="Find"/> on a saved or typed URL's text.</summary>
    public static SelfHostedServer? Find(IReadOnlyList<SelfHostedServer>? list, string? url)
    {
        if (Docker.DockerEndpoint.ContainerOf(url) is { } container)
        {
            return Find(list, Docker.DockerEndpoint.BaseUrl(container));
        }

        return Find(list, TryNormalize(url));
    }

    private static string KeyOf(Uri url) => url.AbsoluteUri.TrimEnd('/');

    /// <summary>
    /// The list with <paramref name="url"/> joined (a server used): a new entry at the end, with <paramref name="key"/> when one was typed at the 401
    /// question; an entry already there keeps its place and name and takes the key only when one is given. Null when nothing changes or the URL isn't
    /// a self-hosted server's (a sentinel never joins; a container's key-only entry is <see cref="KeyedDocker"/>'s).
    /// </summary>
    public static List<SelfHostedServer>? Added(IReadOnlyList<SelfHostedServer>? list, Uri url, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!IsSelfHosted(url))
        {
            return null;
        }

        var normalized = LlmEndpoint.NormalizeBaseUrl(url);
        normalized = new UriBuilder(normalized) { Host = normalized.Host.ToLowerInvariant() }.Uri;
        var copy = list is null ? new List<SelfHostedServer>() : [.. list];
        if (Find(copy, normalized) is { } there)
        {
            if (key is not { Length: > 0 } || there.ApiKey == key)
            {
                return null;
            }

            copy[copy.IndexOf(there)] = there with { ApiKey = key };
            return copy;
        }

        copy.Add(new SelfHostedServer(Spelled(normalized), ApiKey: key is { Length: > 0 } ? key : null));
        return copy;
    }

    /// <summary>The list with a Docker container's key-only entry set to <paramref name="key"/> (its 401 key, once accepted).</summary>
    public static List<SelfHostedServer> KeyedDocker(IReadOnlyList<SelfHostedServer>? list, string container, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        string url = Docker.DockerEndpoint.AliasPrefix + container;
        if (!Docker.DockerEndpoint.IsName(container))
        {
            throw new ArgumentException($"'{container}' is not a Docker container name.", nameof(container));
        }

        var copy = list is null ? new List<SelfHostedServer>() : [.. list];
        if (Find(copy, Docker.DockerEndpoint.BaseUrl(container)) is { } there)
        {
            copy[copy.IndexOf(there)] = there with { ApiKey = key };
        }
        else
        {
            copy.Add(new SelfHostedServer(url, ApiKey: key));
        }

        return copy;
    }

    /// <summary>
    /// Whether <paramref name="url"/>, a loopback server a scan found, is a saved loopback entry under another loopback name (<c>localhost</c> saved,
    /// the scan's <c>127.0.0.1</c> found): the same port and path (2026-12-11, one rule for the probe's merge and <c>Saved servers</c>' scan rows,
    /// <see cref="Find(IReadOnlyList{SelfHostedServer}?, Uri?)"/> matching only the same host). False for any other.
    /// </summary>
    public static bool LoopbackTwin(IReadOnlyList<SelfHostedServer>? list, Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (list is null || !url.IsLoopback)
        {
            return false;
        }

        return list.Any(entry => !IsDockerEntry(entry) && TryNormalize(entry.Url) is { IsLoopback: true } saved && saved.Port == url.Port
            && string.Equals(saved.AbsolutePath.TrimEnd('/'), url.AbsolutePath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether an entry is a Docker container's key-only one.</summary>
    public static bool IsDockerEntry(SelfHostedServer entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Docker.DockerEndpoint.IsDocker(entry.Url);
    }

    /// <summary>The name shown for a server: its saved name when set, else <paramref name="derived"/>.</summary>
    public static string DisplayName(SelfHostedServer? entry, string derived) =>
        entry?.Name is { Length: > 0 } name ? name : derived;

    /// <summary>A typed name trimmed (rule 1, silent); null for empty or spaces only (no name: the derived one shows).</summary>
    public static string? TrimName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    /// <summary>The names a self-hosted server can't take (rule 5): the built-in servers' own, and the display words "endpoint" and "self-hosted".</summary>
    public static readonly IReadOnlyList<string> ReservedNames =
    [
        Anthropic.ClaudeApi.ServerName,
        OpenAIPlatform.OpenAIApi.ServerName,
        .. Hosted.HostedProviders.All.Select(row => row.ServerName),   // 2026-12-11
        Claude.ClaudeCliEndpoint.ServerName,
        Docker.DockerEndpoint.ServerName,
        EmbeddedLlm.EmbeddedEndpoint.ServerName,
        LlmServerText.SelfHostedWord,
        LlmServerText.OldSelfHostedWord,   // 2026-12-18: a name saved by an older build never reads as the kind
    ];

    /// <summary>
    /// Why <paramref name="name"/> (already trimmed) can't be saved, or null when it can: too long (rule 2), a control or invisible format character
    /// (rule 3; a zero-width joiner inside an emoji sequence is allowed), another saved server's name in any case (rule 4, <paramref name="except"/>
    /// the entry being edited), or a built-in server's (rule 5).
    /// </summary>
    public static string? NameProblem(string? name, IReadOnlyList<SelfHostedServer>? list, SelfHostedServer? except)
    {
        if (TrimName(name) is not { } trimmed)
        {
            return null;
        }

        if (trimmed.Length > NameMax)
        {
            return LlmServerText.NameTooLong(NameMax);
        }

        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (char.IsControl(c))
            {
                return LlmServerText.NameHasControl;
            }

            if (category == UnicodeCategory.Format && !(c == '‍' && i > 0 && i < trimmed.Length - 1 && IsEmojiSide(trimmed, i)))
            {
                return LlmServerText.NameHasControl;
            }
        }

        if (ReservedNames.Any(reserved => string.Equals(reserved, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return LlmServerText.NameReserved(trimmed);
        }

        if (list?.Any(entry => !ReferenceEquals(entry, except) && entry != except && string.Equals(entry.Name, trimmed, StringComparison.OrdinalIgnoreCase)) == true)
        {
            return LlmServerText.NameTaken(trimmed);
        }

        return null;
    }

    /// <summary>Whether a zero-width joiner at <paramref name="at"/> sits between two emoji (a surrogate pair or a variation selector on each side).</summary>
    private static bool IsEmojiSide(string text, int at)
    {
        char before = text[at - 1];
        char after = text[at + 1];
        return (char.IsLowSurrogate(before) || before == '️') && char.IsHighSurrogate(after);
    }
}
