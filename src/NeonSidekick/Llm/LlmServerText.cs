using System.Globalization;

namespace NeonSidekick.Llm;

/// <summary>The saved LLM servers' words (2026-12-09, the twinkling-stream plan's Item #6): the list, its rows and pages, the picker's rows. Pinned by tests.</summary>
public static class LlmServerText
{
    /// <summary>The display word for a server that isn't a sentinel or a hosted API (reserved as a name): "endpoint" since 2026-12-18, with the tab's name.</summary>
    public const string SelfHostedWord = "endpoint";

    /// <summary>The display word until 2026-12-18, still reserved as a name.</summary>
    public const string OldSelfHostedWord = "self-hosted";

    /// <summary>
    /// Model ID's picker after a Server change it can't ask (2026-12-13, review #9: an embedded model, a Docker container or the Claude CLI): its
    /// models list once the pane closes and the app connects. Pinned.
    /// </summary>
    public const string ModelListAfterClose = "Model › Server changed: its models list once the pane closes.";

    /// <summary>The setting's and the manager pane's name (2026-12-18, the user's pick; "LLM servers" until then).</summary>
    public const string ListName = "Saved servers";

    /// <summary>The picker's action row that opens the manager pane (the Endpoints section's one since 2026-12-10: <c>+ Type a URL…</c> went, the user's ask).</summary>
    public const string ManageRow = "⚙️ Manage servers…";

    /// <summary>The manager pane's first row.</summary>
    public const string AddRow = "+ Add a server…";

    /// <summary>The Docker containers' key-only entries' heading in the manager pane.</summary>
    public const string DockerHeading = "Docker";

    /// <summary>The mark of an entry with a key.</summary>
    public const string KeyGlyph = "🔑";

    /// <summary>The dim word of an entry without one.</summary>
    public const string NoKey = "no key";

    /// <summary>The footer's word for an entry with a key.</summary>
    public const string KeySet = "key set";

    /// <summary>The footer's word for a saved server.</summary>
    public const string Saved = "saved";

    /// <summary>
    /// The footer's word for a server not on the list: the one in use, named by <c>--url</c>, a variable or a typed <c>/server &lt;url&gt;</c>
    /// not yet joined (2026-12-11: "found by the scan" until no connect scanned any more).
    /// </summary>
    public const string NotSaved = "not saved";

    /// <summary>A server that answered 401 or 403, in the picker's detail column.</summary>
    public const string NeedsKeyDetail = "needs a key · Enter adds it";

    /// <summary>The manager pane's hint (no typed filter there, so plain keys); scan rows since 2026-12-11.</summary>
    public const string ListHint = "Enter = add, scan, or change the server · u = use · Del = remove · Esc = back";

    /// <summary>
    /// The manager pane's scan rows under <see cref="AddRow"/> (2026-12-11, the user's ask: scanning is something you do here, never on its own;
    /// what answers is added to the list). Pinned.
    /// </summary>
    public const string ScanLocalRow = "🔍 Scan localhost";

    /// <summary>See <see cref="ScanLocalRow"/>. Pinned.</summary>
    public const string ScanNetworkRow = "🔍 Scan local network";

    /// <summary>See <see cref="ScanLocalRow"/>. Pinned.</summary>
    public const string ScanBothRow = "🔍 Scan both";

    /// <summary>Where a scan looks, as its spinner and notice say it: <c>localhost</c>, <c>the local network</c>, or both.</summary>
    public static string ScanPlace(ScanScope scope) => scope switch
    {
        ScanScope.Remote => "the local network",
        ScanScope.Both => "localhost and the local network",
        _ => "localhost",
    };

    /// <summary>The spinner over a scan row's scan: <c>Scanning localhost for LLM servers…</c>. Pinned.</summary>
    public static string Scanning(ScanScope scope) => $"Scanning {ScanPlace(scope)} for LLM servers…";

    /// <summary>
    /// The notice after a scan that added servers: <c>Saved servers: 2 added from localhost (LM Studio, vLLM); 1 already saved</c>. Pinned.
    /// </summary>
    public static string ScanAdded(ScanScope scope, IReadOnlyList<string> added, int alreadySaved)
    {
        ArgumentNullException.ThrowIfNull(added);
        return $"{ListName}: {added.Count.ToString(CultureInfo.InvariantCulture)} added from {ScanPlace(scope)} ({string.Join(", ", added)})"
            + (alreadySaved > 0 ? $"; {alreadySaved.ToString(CultureInfo.InvariantCulture)} already saved" : "");
    }

    /// <summary>The notice after a scan that added nothing: <c>Saved servers: nothing new on localhost (ports 1234, 8000, …)</c>. Pinned.</summary>
    public static string ScanNothingNew(ScanScope scope) => $"{ListName}: nothing new on {ScanPlace(scope)} (ports {LlmEndpointProbe.CandidatePortList})";

    /// <summary>A server's page's hint.</summary>
    public const string PageHint = "Enter = change · Esc = back";

    /// <summary>A server's page's rows.</summary>
    public const string UrlRow = "URL";

    /// <summary>The page's name row.</summary>
    public const string NameRow = "Name";

    /// <summary>The page's key row.</summary>
    public const string KeyRow = "API key";

    /// <summary>The key row's value with a key.</summary>
    public const string KeyStored = "(set, encrypted)";

    /// <summary>The key row's or the name row's value with none.</summary>
    public const string NoneValue = "(none)";

    /// <summary>The page's action that makes it the server in use.</summary>
    public const string UseRow = "Use this server";

    /// <summary>The page's action that removes it.</summary>
    public const string RemoveRow = "Remove";

    /// <summary>The key slot's hint.</summary>
    public const string KeyHint = "Enter = try it · Esc = back";

    /// <summary>The URL slot's band in the manager pane's page.</summary>
    public const string UrlBand = "host:port, with or without http:// and /v1; with no port, the usual ports are tried.";

    /// <summary>The name slot's band.</summary>
    public const string NameBand = "Shown in place of the server's own name; empty for none. Up to 32 characters.";

    /// <summary>The key slot's band.</summary>
    public const string KeyBand = "Sent only to this server, kept encrypted. Empty for none.";

    /// <summary>
    /// The 401 question's band (2026-12-11): there an empty line only asks again (Esc goes back), so it says nothing of "Empty for none",
    /// which <see cref="KeyBand"/> says on a server's page, where an empty line clears the key.
    /// </summary>
    public const string KeyQuestionBand = "Sent only to this server, kept encrypted.";

    /// <summary>The key slot's crumb: whose key it asks for.</summary>
    public static string KeyPrompt(string name, string url) => $"API key for {name} ({url})";

    /// <summary>The URL picker's question when several ports answered.</summary>
    public static string WhichServer(string host) => $"Which server on {host}?";

    /// <summary>The spinner's line while the ports are tried.</summary>
    public static string Searching(string host) => $"Looking for the server on {host}…";

    /// <summary>One port answered: that one is used.</summary>
    public static string PortFound(string name, int port) => string.Create(CultureInfo.InvariantCulture, $"found {name} on port {port}");

    /// <summary>In the editor, nothing answered: saved with the scheme's port.</summary>
    public static string NothingAnsweredSaved(string url) => $"nothing answered on the usual ports; saved as {url}";

    /// <summary>From <c>/server &lt;url&gt;</c>, nothing answered: nothing to connect to.</summary>
    public static string NothingAnswered(string host) => $"Nothing answered on {host}'s usual ports. Add the port (host:port).";

    /// <summary>A sentinel typed as a self-hosted server.</summary>
    public const string NotSelfHosted = "That's not an endpoint you add: pick it in /server.";

    /// <summary>A URL the list already holds.</summary>
    public static string AlreadySaved(string url) => $"{url} is already in {ListName}.";

    /// <summary>A name over <see cref="SelfHostedServers.NameMax"/>.</summary>
    public static string NameTooLong(int max) => string.Create(CultureInfo.InvariantCulture, $"A name is at most {max} characters.");

    /// <summary>A name with a control or invisible character.</summary>
    public const string NameHasControl = "A name can't hold tabs, line breaks or invisible characters.";

    /// <summary>A built-in server's name.</summary>
    public static string NameReserved(string name) => $"'{name}' is a built-in server's name; pick another.";

    /// <summary>Another saved server's name.</summary>
    public static string NameTaken(string name) => $"Another saved server is named '{name}'.";

    /// <summary>The transcript's notice when a server joins.</summary>
    public static string AddedNotice(string name) => $"{ListName}: {name} added";

    /// <summary>The notice when a server's entry changed.</summary>
    public static string ChangedNotice(string name) => $"{ListName}: {name} changed";

    /// <summary>A server's page saved or removed after another writer removed its entry (2026-12-11, review #24).</summary>
    public static string EntryGone(string name) => $"{ListName}: {name} was removed meanwhile, so nothing was changed.";

    /// <summary>The URL row moved the entry to another host, and its key stays behind (2026-12-11, review #23).</summary>
    public const string KeyDroppedForNewHost = "Another host: the saved key isn't sent there. Type its key if it needs one.";

    /// <summary>The notice when one is removed.</summary>
    public static string RemovedNotice(string name) => $"{ListName}: {name} removed";

    /// <summary>The removal's question.</summary>
    public static string RemoveQuestion(string name) => $"Remove {name} from {ListName}? Its key goes too.";

    /// <summary>The removal's second line for the server in use.</summary>
    public const string RemoveInUseLine = "It's the server in use: Model › Server and Model › Model ID are cleared, and the next connect looks for a server.";

    /// <summary>The second line for a container's key-only entry in use (2026-12-10, review #24): only its key goes.</summary>
    public const string RemoveInUseDockerLine = "It's the container in use; it stays in use without the key.";

    /// <summary>
    /// The 401 question skipped while <c>NEONSIDEKICK_LLM_API_KEY</c> is set (2026-12-10, review #32, the user's call): the variable goes to the
    /// server in use and wins over a saved key, so a key typed here would never be sent.
    /// </summary>
    public const string VariableInForce = "NEONSIDEKICK_LLM_API_KEY is set, so it is the key the server in use gets; no key was asked for.";

    /// <summary>The one line when an older profile's key reaches the first server that joins.</summary>
    public static string PendingKeyAttached(string name) => $"The LLM API key from before went to {name} ({ListName}).";

    /// <summary>A saved key this user can't decrypt (another user's or machine's profile).</summary>
    public static string KeyNotDecrypted(string whose) =>
        $"The saved key for {whose} could not be decrypted (another user's or machine's profile?); sending none. Type it again in {ListName}.";

    /// <summary><c>Model › Server</c>'s value for a self-hosted server.</summary>
    public static string SelfHostedValue(string url) => $"{SelfHostedWord} ({url})";

    /// <summary><c>Model › Server</c>'s value for a self-hosted server with a saved name.</summary>
    public static string SelfHostedNamedValue(string name, string url) => $"{SelfHostedWord}: {name} ({url})";

    /// <summary>A refused key at the 401 question: the server's reason, and another try.</summary>
    public static string KeyRefused(string detail) => $"Not accepted: {detail}";

    /// <summary>The configured server wants a key and none is saved for it (the log's warning; headless's startup line). Pinned.</summary>
    public static string NeedsKeyWarning(string url) =>
        $"{url} wants a key: add it in /settings › Local › Endpoints › {ListName}, or set NEONSIDEKICK_LLM_API_KEY.";
}
