using System.Globalization;
using System.Net;
using System.Text;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Web;

namespace NeonSidekick.HuggingFace;

/// <summary>Why a Hugging Face call has no answer.</summary>
public enum HfFailure
{
    None,
    Timeout,

    /// <summary>The network mode or LAN policy refused the connection; the detail is the refusal's own sentence.</summary>
    Refused,
    Failed,

    /// <summary>The API's 401: no such repo, or a private one (an anonymous caller can't tell them apart).</summary>
    NotFound,

    /// <summary>A 401 or 403 from the repo's own files (README, a ranged read): a gated repo without its terms accepted or a key.</summary>
    Gated,

    /// <summary>429; <see cref="HfOutcome{T}.RetrySeconds"/> from the <c>RateLimit</c> header's <c>t=</c>.</summary>
    RateLimited,

    /// <summary>The id failed <see cref="HfHub.IsRepoId"/>; nothing was sent.</summary>
    BadId,

    /// <summary>
    /// A 401 to a request that carried the <c>HuggingFace › Access token</c> (2026-12-06, review #17): the key is stale or revoked, which read as "no
    /// such repo" or "gated" before.
    /// </summary>
    KeyRefused,
}

/// <summary>
/// A Hugging Face call's answer, or why there is none. <paramref name="Cut"/>: the body stopped at its cap with more to come (2026-12-06,
/// review #8: a README cut at <see cref="HfCard.MaxReadBytes"/> said nothing of it).
/// </summary>
public sealed record HfOutcome<T>(T? Value, HfFailure Failure = HfFailure.None, string Detail = "", int? RetrySeconds = null, bool Cut = false)
{
    public bool Ok => Failure == HfFailure.None;

    public static HfOutcome<T> Fail(HfFailure failure, string detail = "", int? retry = null) => new(default, failure, detail, retry);

    /// <summary>The same failure carried over to another answer's type.</summary>
    public HfOutcome<TOther> As<TOther>() => new(default, Failure, Detail, RetrySeconds, Cut);
}

/// <summary>
/// The calls <c>/hf</c> and the <c>hf_*</c> tools make (2026-12-05): over the app's gated client (the one <c>/youtube</c> uses), so the network
/// mode and the LAN policy apply with no check of their own; redirects followed by <see cref="HopClientHandler"/> to huggingface.co,
/// <c>*.huggingface.co</c> and <c>*.hf.co</c> only; every request out of the cookie jar; an answer capped at 8 MB. The <c>HuggingFace › Access token</c> goes only to a request
/// whose host is exactly <c>huggingface.co</c> (the CDN hop's URL is already signed, and the handler drops the header there). One per screen,
/// shared by the pane and the tools. Never downloads a model: the one file read is a GGUF's header and tensor table (a 64 KB range until 2026-12-11).
/// </summary>
public sealed class HfHub : IDisposable
{
    /// <summary>
    /// The Hub's <c>X-Error-Message</c> for a key it refuses (2026-12-07, review #8, as huggingface_hub's <c>hf_raise_for_status</c> reads it):
    /// the one 401 that means the key, not the repo.
    /// </summary>
    public const string InvalidCredentials = "Invalid credentials in Authorization header";

    /// <summary>
    /// What the Hub's <c>X-Error-Message</c> for a gated file says to a request it doesn't take for signed in (2026-12-31, checked live: a made-up
    /// token gets the anonymous answer, 401 with <c>GatedRepo</c> and these words, never <see cref="InvalidCredentials"/>; a good token without
    /// access gets a 403). So a keyed request answered with it carried a key the Hub doesn't know.
    /// </summary>
    public const string NotSignedIn = "be authenticated to access it";

    /// <summary>
    /// Why a 401 or 403 was given, or null for any other status (2026-12-31, shared with the embedded models' downloads, <see cref="HfTokenHandler"/>).
    /// A 401 to a request that carried the key, with the Hub's invalid-credentials message, or with a gated file's <see cref="NotSignedIn"/>, is the
    /// key refused (review #17). The Hub answers 401 for private, gated and missing repos alike, keyed or not (2026-12-07, review #8:
    /// huggingface_hub's own <c>hf_raise_for_status</c> reads it so), so else its error code names the case.
    /// A file's refusal is the terms' only when the Hub says so, or answers its bare 401 (2027-01-01, the last-10 review's second series, its #31): a 403 with
    /// no such code, a proxy's or a disabled repo's, is null, and the caller shows the status.
    /// </summary>
    internal static HfFailure? RefusalOf(HttpResponseMessage response, bool keyed, bool api)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
        {
            return null;
        }

        string? message = HeaderOf(response, "X-Error-Message");
        if (keyed && response.StatusCode == HttpStatusCode.Unauthorized
            && (message == InvalidCredentials || message?.Contains(NotSignedIn, StringComparison.OrdinalIgnoreCase) == true))
        {
            return HfFailure.KeyRefused;
        }

        return HeaderOf(response, "X-Error-Code") switch
        {
            "GatedRepo" => HfFailure.Gated,
            "RepoNotFound" => HfFailure.NotFound,
            _ when api => HfFailure.NotFound,
            null when response.StatusCode == HttpStatusCode.Unauthorized => HfFailure.Gated,
            _ => null,
        };
    }

    /// <summary>A response header's first value, or null.</summary>
    internal static string? HeaderOf(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    public const string Category = "HuggingFace";

    /// <summary>The host the key goes to, and the one every URL is built on.</summary>
    public const string Host = "huggingface.co";

    public const string Root = "https://huggingface.co/";

    /// <summary>The cap on one answer: 100 repos with templates measured 1.7 MB.</summary>
    public const long MaxResponseBytes = 8L * 1024 * 1024;

    /// <summary>The per-call ceiling.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _client;
    private readonly Func<string?> _key;
    private readonly TimeSpan _timeout;
    private readonly TimeProvider _time;

    /// <summary>
    /// How long the catalog's repos read for <c>catalog</c>/<c>installed</c> are kept (2026-12-08, review #29: the pane, <c>/hf</c> without it and
    /// <c>hf_search</c> each kept their own, two of them per call, so every search read every catalog repo again).
    /// </summary>
    public static readonly TimeSpan CatalogCacheAge = TimeSpan.FromMinutes(10);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, HfRepo> _catalogRepos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _catalogGate = new();
    private long _catalogSince;

    /// <param name="http">The app's gated client.</param>
    /// <param name="key">The key in force at each request (<see cref="Key"/> over the effective settings), so a key set in <c>/tools</c> applies at the next one.</param>
    public HfHub(HttpClient http, Func<string?> key, TimeSpan? timeout = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(key);
        _client = new HttpClient(new HopClientHandler(http, AllowedHop), disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = MaxResponseBytes,
        };
        _key = key;
        _timeout = timeout ?? DefaultTimeout;
        _time = time ?? TimeProvider.System;
        _catalogSince = _time.GetTimestamp();
    }

    /// <summary>
    /// The catalog repos' cache every <see cref="CatalogFillAsync"/> caller shares (review #29), emptied first when it was started more than
    /// <see cref="CatalogCacheAge"/> ago: one age for the whole cache, never one per entry.
    /// </summary>
    public IDictionary<string, HfRepo> CatalogCache()
    {
        lock (_catalogGate)
        {
            if (_time.GetElapsedTime(_catalogSince) > CatalogCacheAge)
            {
                _catalogRepos.Clear();
                _catalogSince = _time.GetTimestamp();
            }
        }

        return _catalogRepos;
    }

    /// <summary>The catalog repos' cache emptied (the pane's ⟳, Alt+R): the next fill reads them again.</summary>
    public void ClearCatalogCache()
    {
        lock (_catalogGate)
        {
            _catalogRepos.Clear();
            _catalogSince = _time.GetTimestamp();
        }
    }

    /// <summary>The <c>HuggingFace › Access token</c> under <paramref name="effective"/>, decrypted at use (<c>BuiltInMetaSearch.BraveKey</c>'s shape); null with none.</summary>
    public static string? Key(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return SettingsSecrets.Reveal(effective.HuggingFaceApiKey) is { Length: > 0 } key && !string.IsNullOrWhiteSpace(key) ? key.Trim() : null;
    }

    /// <summary>Whether a key is set now.</summary>
    public bool KeySet => _key() is not null;

    /// <summary>
    /// A redirect may go to huggingface.co, a <c>*.huggingface.co</c> host (the LFS CDN, <c>cdn-lfs…</c>: 2026-12-06, review #47) or a
    /// <c>*.hf.co</c> host (the Xet CDN); any other target ends the chain. The key stays on the exact host: the handler drops it on any other.
    /// </summary>
    public static bool AllowedHop(Uri target) =>
        target.Scheme == Uri.UriSchemeHttps
        && (string.Equals(target.Host, Host, StringComparison.OrdinalIgnoreCase)
            || target.Host.EndsWith("." + Host, StringComparison.OrdinalIgnoreCase)
            || target.Host.EndsWith(".hf.co", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// One part of a repo id (owner or name): letters, digits, <c>.</c>, <c>_</c> and <c>-</c>, starting with a letter or digit, no <c>..</c>
    /// (<c>ServerSamplingProbe</c>'s rule until 2026-12-11, when its Hugging Face read was retired); every id is checked before a URL is built.
    /// </summary>
    public static bool IsRepoPart(string part) =>
        part.Length > 0 && char.IsAsciiLetterOrDigit(part[0]) && !part.Contains("..", StringComparison.Ordinal)
        && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    /// <summary>A whole repo id: two parts.</summary>
    public static bool IsRepoId(string? id) => (id ?? "").Split('/') is { Length: 2 } parts && parts.All(IsRepoPart);

    /// <summary>The repo's page on huggingface.co, for an id that passed <see cref="IsRepoId"/>.</summary>
    public static Uri PageUrl(string id) => new(Root + id);

    /// <summary>
    /// A search. One by a drafter kind alone (<see cref="HfSearch.SearchesByKind"/>) asks twice at once, with the kind and without it, and merges
    /// the two by id, the kind's answer first (2026-12-13, review #6: unsloth's Qwen4 35B A3B keeps its DFlash drafter under <c>MTP/</c>, no kind
    /// in its id, so <c>/hf dflash</c> never fetched it); one failing, the other's answer stands; both failing, the first's failure.
    /// </summary>
    public async Task<HfOutcome<IReadOnlyList<HfRepo>>> SearchAsync(HfQuery query, string sortWire, bool ggufOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!HfSearch.SearchesByKind(query))
        {
            return await OneSearchAsync(HfSearch.ServerQuery(query, sortWire, ggufOnly), cancellationToken).ConfigureAwait(false);
        }

        var byKind = OneSearchAsync(HfSearch.ServerQuery(query, sortWire, ggufOnly), cancellationToken);
        var unnarrowed = OneSearchAsync(HfSearch.ServerQuery(query, sortWire, ggufOnly, byKind: false), cancellationToken);
        await Task.WhenAll(byKind, unnarrowed).ConfigureAwait(false);
        var first = await byKind.ConfigureAwait(false);
        var second = await unnarrowed.ConfigureAwait(false);
        if (!first.Ok || !second.Ok)
        {
            return first.Ok ? first : second.Ok ? second : first;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<HfRepo> merged = [.. first.Value!.Concat(second.Value!).Where(r => seen.Add(r.Id))];
        return new HfOutcome<IReadOnlyList<HfRepo>>(merged, Cut: first.Cut || second.Cut);
    }

    private async Task<HfOutcome<IReadOnlyList<HfRepo>>> OneSearchAsync(Uri url, CancellationToken cancellationToken)
    {
        var got = await GetTextAsync(url, api: true, cancellationToken).ConfigureAwait(false);
        return got.Ok ? new HfOutcome<IReadOnlyList<HfRepo>>(HfParse.Search(got.Value)) : got.As<IReadOnlyList<HfRepo>>();
    }

    /// <summary>One repo with its exact sizes (<c>?blobs=true</c>).</summary>
    public async Task<HfOutcome<HfRepo>> RepoAsync(string id, CancellationToken cancellationToken)
    {
        if (!IsRepoId(id))
        {
            return HfOutcome<HfRepo>.Fail(HfFailure.BadId);
        }

        var got = await GetTextAsync(new Uri(HfSearch.ApiRoot + "/" + id + "?blobs=true"), api: true, cancellationToken).ConfigureAwait(false);
        if (!got.Ok)
        {
            return got.As<HfRepo>();
        }

        return HfParse.Repo(got.Value) is { } repo ? new HfOutcome<HfRepo>(repo) : HfOutcome<HfRepo>.Fail(HfFailure.Failed, HfText.Unreadable);
    }

    /// <summary>
    /// The repository at one commit (2026-12-11, the model page's Vision and Drafter: <c>/api/models/{id}/revision/{revision}?blobs=true</c>), so every
    /// file it lists is one the build's pinned URL serves (<see cref="EmbeddedLlm.EmbeddedModelCatalog.Url"/>). A revision that isn't 40 hex is a bad id.
    /// </summary>
    public async Task<HfOutcome<HfRepo>> RepoAtAsync(string id, string revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revision);
        if (!IsRepoId(id) || revision.Length != 40 || !revision.All(char.IsAsciiHexDigit))
        {
            return HfOutcome<HfRepo>.Fail(HfFailure.BadId);
        }

        var got = await GetTextAsync(new Uri(HfSearch.ApiRoot + "/" + id + "/revision/" + revision.ToLowerInvariant() + "?blobs=true"), api: true, cancellationToken).ConfigureAwait(false);
        if (!got.Ok)
        {
            return got.As<HfRepo>();
        }

        return HfParse.Repo(got.Value) is { } repo ? new HfOutcome<HfRepo>(repo) : HfOutcome<HfRepo>.Fail(HfFailure.Failed, HfText.Unreadable);
    }

    /// <summary>The most single-repo reads <see cref="CatalogFillAsync"/> runs at once.</summary>
    public const int CatalogFillParallel = 4;

    /// <summary>
    /// <c>catalog</c> and <c>installed</c> list every catalog repo, not just the loaded page's (2026-12-08, P8 Item #1, the user's find: the
    /// filter ran over the top 100 by downloads alone, so Muse Glimmer 30B and others never showed). With either word on, the catalog's repos
    /// (only the installed ones' with <c>installed</c>) that pass the search's id-only parts (<see cref="HfSearch.IdMatches"/>) and are neither in
    /// <paramref name="loaded"/> nor in <paramref name="cache"/> are read one by one (<see cref="RepoAsync"/>, at most
    /// <see cref="CatalogFillParallel"/> at once), each read kept in <paramref name="cache"/>. A failed read is skipped and logged; a 429 or a
    /// refusal (which every other read would hear too) starts no more reads, and what was read still lands. A cancel propagates. Returns
    /// <paramref name="loaded"/> then the added chat repos in catalog order; <see cref="HfSearch.Matches"/> applies the rest of the search.
    /// </summary>
    public async Task<IReadOnlyList<HfRepo>> CatalogFillAsync(
        IReadOnlyList<HfRepo> loaded, HfQuery query, HfLocal local, IDictionary<string, HfRepo> cache, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(cache);
        if (!query.Catalog && !query.Installed)
        {
            return loaded;
        }

        var have = new HashSet<string>(loaded.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);
        var ids = (query.Installed ? local.Catalog.Where(local.Installed) : local.Catalog)
            .Select(m => m.Repository)
            .Where(id => IsRepoId(id) && !have.Contains(id) && HfSearch.IdMatches(query, id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (ids.Count == 0)
        {
            return loaded;
        }

        // Read into a map of this call's own (the caller's cache may be a plain dictionary), then written to the cache on this thread.
        var read = new System.Collections.Concurrent.ConcurrentDictionary<string, HfRepo>(StringComparer.OrdinalIgnoreCase);
        int stopped = 0;
        using (var gate = new SemaphoreSlim(CatalogFillParallel))
        {
            await Task.WhenAll(ids.Where(id => !cache.ContainsKey(id)).Select(async id =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (Volatile.Read(ref stopped) != 0)
                    {
                        return;
                    }

                    var got = await RepoAsync(id, cancellationToken).ConfigureAwait(false);
                    if (got.Ok)
                    {
                        read[id] = got.Value!;
                        return;
                    }

                    if (got.Failure is HfFailure.RateLimited or HfFailure.Refused)
                    {
                        Volatile.Write(ref stopped, 1);
                    }

                    DiagnosticLog.Info(Category, $"catalog fill: {id} not read ({got.Failure})");
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);
        }

        foreach (var (id, repo) in read)
        {
            cache[id] = repo;
        }

        var merged = loaded.ToList();
        foreach (string id in ids)
        {
            if (cache.TryGetValue(id, out var repo) && repo.IsChat && have.Add(repo.Id))
            {
                merged.Add(repo);
            }
        }

        return merged;
    }

    /// <summary>
    /// The README, cut at <see cref="HfCard.MaxReadBytes"/> (<see cref="HfOutcome{T}.Cut"/> then, the cut backed up to a whole character, never a
    /// U+FFFD; a leading byte-order mark dropped, so the front matter's <c>---</c> is seen: 2026-12-06, review #8); <see cref="HfFailure.NotFound"/>
    /// for a repo with none, <see cref="HfFailure.Gated"/> for a gated one.
    /// </summary>
    public async Task<HfOutcome<string>> CardAsync(string id, CancellationToken cancellationToken)
    {
        if (!IsRepoId(id))
        {
            return HfOutcome<string>.Fail(HfFailure.BadId);
        }

        var got = await GetBytesAsync(new Uri(Root + id + "/raw/main/README.md"), range: null, HfCard.MaxReadBytes, cancellationToken).ConfigureAwait(false);
        return got.Ok ? new HfOutcome<string>(Decode(got.Value!, got.Cut), Cut: got.Cut) : got.As<string>();
    }

    /// <summary>UTF-8 decoded without its byte-order mark; a cut body's last partial character left out (a decoder not flushed, as <c>DockerLogStream</c> reads).</summary>
    public static string Decode(byte[] bytes, bool cut)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetDecoder();
        var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length - start)];
        int count = decoder.GetChars(bytes, start, bytes.Length - start, chars, 0, flush: !cut);
        return new string(chars, 0, count);
    }

    /// <summary>
    /// The most a GGUF layout read takes of a file (2026-12-11, plan Item #6): 32 MB, past any tokenizer seen (Qwen4's tables end at 11 MB). Pinned.
    /// </summary>
    public const long LayoutCapBytes = 32L << 20;

    /// <summary>
    /// A weight file's header (2026-12-05; every key since 2026-12-11, plan Item #8): <see cref="GgufLayoutAsync"/>'s keys, whole, or partial when the
    /// read stopped at its cap or its time (a file whose model keys come first still gives its shape). A path is refused only for a <c>.</c> or
    /// <c>..</c> segment, with its own sentence (2026-12-08, review fix #106: any <c>..</c> substring was refused, so a valid file named
    /// <c>Model..Q4_K_M.gguf</c> read "Not a Hugging Face repo id").
    /// </summary>
    public async Task<HfOutcome<GgufHeader>> HeaderAsync(string id, string path, CancellationToken cancellationToken)
    {
        var layout = await GgufLayoutAsync(id, path, LayoutCapBytes, cancellationToken).ConfigureAwait(false);
        return layout.Ok ? new HfOutcome<GgufHeader>(GgufHeader.From(layout.Value!)) : layout.As<GgufHeader>();
    }

    /// <summary>
    /// A weight file's metadata and tensor table (2026-12-11, plan Item #6, the user's pick: one read per repo): one ranged GET of <c>bytes=0-(cap−1)</c>,
    /// parsed from the response stream as it arrives (<see cref="Gguf.GgufReader"/>) and closed as soon as the table ends, so Qwen4's first part costs
    /// its 11 MB, never the cap, and a split model's later part a few hundred bytes. Under the hub's per-call time; a read cut by it or by the cap gives
    /// what arrived (<see cref="Gguf.GgufData.TensorsComplete"/> false). Not GGUF: <see cref="HfText.NoGgufHeader"/>.
    /// </summary>
    public async Task<HfOutcome<Gguf.GgufData>> GgufLayoutAsync(string id, string path, long cap, CancellationToken cancellationToken)
    {
        if (!IsRepoId(id))
        {
            return HfOutcome<Gguf.GgufData>.Fail(HfFailure.BadId);
        }

        if (!IsRepoPath(path))
        {
            return HfOutcome<Gguf.GgufData>.Fail(HfFailure.BadId, HfText.BadPath);
        }

        string escaped = string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        return await SendCoreAsync(new Uri(Root + id + "/resolve/main/" + escaped), cap, api: false, async (stream, token) =>
        {
            // The reader is synchronous over a buffered stream; the time budget ends it by closing the stream, and it gives what it read.
            using var buffered = new BufferedStream(stream, 64 * 1024);
            using var stop = token.Register(stream.Dispose);
            var data = await Task.Run(() => Gguf.GgufReader.Read(buffered, cap), CancellationToken.None).ConfigureAwait(false);
            // Only the time budget gives a partial: the caller's cancel closed the stream too, and is a cancel (2026-12-12 review #17).
            cancellationToken.ThrowIfCancellationRequested();
            return data is null ? HfOutcome<Gguf.GgufData>.Fail(HfFailure.Failed, HfText.NoGgufHeader) : new HfOutcome<Gguf.GgufData>(data);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a file can be downloaded now (2026-12-31, the gated install): its first byte asked for with the key in force, at
    /// <paramref name="revision"/>, as the download asks for it. Asked each time, since the terms may have just been accepted in the browser.
    /// </summary>
    public async Task<HfOutcome<bool>> CanReadAsync(string id, string revision, string path, CancellationToken cancellationToken)
    {
        if (!IsRepoId(id) || !IsRepoPath(path))
        {
            return HfOutcome<bool>.Fail(HfFailure.BadId, IsRepoId(id) ? HfText.BadPath : "");
        }

        string escaped = string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        var got = await GetBytesAsync(new Uri(Root + id + "/resolve/" + Uri.EscapeDataString(revision) + "/" + escaped), range: 1, cap: 1, cancellationToken).ConfigureAwait(false);
        return got.Ok ? new HfOutcome<bool>(true) : got.As<bool>();
    }

    /// <summary>A file's path in a repo: not blank, and no segment is <c>.</c> or <c>..</c> (review fix #106).</summary>
    public static bool IsRepoPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Split('/').All(segment => segment is not ("." or ".."));

    /// <summary>The sentence a failure shows, in the pane's placeholder row and the tools' answers.</summary>
    public string Sentence<T>(HfOutcome<T> outcome, string? id = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Failure switch
        {
            HfFailure.Timeout => HfText.TimedOut,
            HfFailure.Refused => outcome.Detail,
            HfFailure.NotFound => id is { Length: > 0 } ? HfText.RepoNotFound(id, KeySet) : HfText.SearchNotFound,
            HfFailure.KeyRefused => HfText.KeyRefused,
            HfFailure.Gated => HfText.GatedCard(KeySet),
            HfFailure.RateLimited => HfText.RateLimited(outcome.RetrySeconds, KeySet),
            HfFailure.BadId => outcome.Detail is { Length: > 0 } detail ? detail : HfText.BadId,   // a path's own sentence (review fix #106)
            _ => HfText.Failed(outcome.Detail),
        };
    }

    /// <summary>
    /// One file's text (2026-12-08, review #26, for <c>/sampling</c>'s card read until 2026-12-11; <c>/hf</c>'s install reads a repository's
    /// <c>generation_config.json</c> through it): over the gated client and its hops, out of the cookie jar, under <see cref="MaxResponseBytes"/>. <paramref name="withKey"/> sends the
    /// key in force, to huggingface.co alone. The text (null on any failure, a capped body included), the status and the Hub's
    /// <c>X-Error-Message</c>, so the caller can tell a refused key (<see cref="InvalidCredentials"/>) and ask again without it. Never throws.
    /// </summary>
    public async Task<(string? Text, int? Status, string? ErrorMessage)> FileTextAsync(Uri url, bool withKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(_timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Options.Set(WebHttp.NoCookiesKey, true);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");
            request.Headers.TryAddWithoutValidation("User-Agent", App.SidekickApp.UserAgent());
            if (withKey && string.Equals(url.Host, Host, StringComparison.OrdinalIgnoreCase) && _key() is { } key)
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
            int status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                return (null, status, HeaderOf(response, "X-Error-Message"));
            }

            using var stream = await response.Content.ReadAsStreamAsync(budget.Token).ConfigureAwait(false);
            var (data, capped) = await Files.StreamCap.ReadAsync(stream, (int)MaxResponseBytes, budget.Token).ConfigureAwait(false);
            if (capped)
            {
                DiagnosticLog.Info(Category, $"{url.AbsolutePath}: over {MaxResponseBytes / (1024 * 1024)} MB, not read");
                return (null, status, null);
            }

            return (Decode(data, cut: false), status, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            DiagnosticLog.Info(Category, $"{url.AbsolutePath}: timed out");
            return (null, null, null);
        }
        catch (HttpRequestException ex)
        {
            DiagnosticLog.Info(Category, $"{url.AbsolutePath}: {ex.Message}");
            return (null, null, null);
        }
        catch (IOException ex)
        {
            // A body cut off as it was read (2026-12-11, review #11): no answer, as SendAsync's, never a throw out of a read that promised none.
            DiagnosticLog.Info(Category, $"{url.AbsolutePath}: {ex.Message}");
            return (null, null, null);
        }
    }

    private async Task<HfOutcome<string>> GetTextAsync(Uri url, bool api, CancellationToken cancellationToken)
    {
        var got = await SendAsync(url, range: null, cap: MaxResponseBytes, api, cancellationToken).ConfigureAwait(false);
        return got.Ok ? new HfOutcome<string>(Encoding.UTF8.GetString(got.Value!)) : got.As<string>();
    }

    private Task<HfOutcome<byte[]>> GetBytesAsync(Uri url, int? range, long cap, CancellationToken cancellationToken) =>
        SendAsync(url, range, cap, api: false, cancellationToken);

    /// <summary>
    /// One GET: the body up to <paramref name="cap"/>, or why there is none. YouTube's catch pattern: a linked timeout, then refused, failed,
    /// 401/403 (<see cref="HfFailure.NotFound"/> from the API, <see cref="HfFailure.Gated"/> from a repo's files) and 429.
    /// </summary>
    private Task<HfOutcome<byte[]>> SendAsync(Uri url, int? range, long cap, bool api, CancellationToken cancellationToken) =>
        SendCoreAsync(url, range, api, async (stream, token) =>
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];
            while (buffer.Length < cap)
            {
                int read = await stream.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, cap - buffer.Length)), token).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }

                buffer.Write(chunk, 0, read);
            }

            bool cut = buffer.Length >= cap && await stream.ReadAsync(chunk.AsMemory(0, 1), token).ConfigureAwait(false) > 0;
            if (api && cut)
            {
                return HfOutcome<byte[]>.Fail(HfFailure.Failed, HfText.TooLarge);
            }

            return new HfOutcome<byte[]>(buffer.ToArray(), Cut: cut && range is null);
        }, cancellationToken);

    /// <summary>
    /// <see cref="SendAsync"/>'s request and its failures, the body handed to <paramref name="read"/> as it arrives (2026-12-11, plan Item #6: the GGUF
    /// layout read parses the stream and closes it at the tensor table's end). <paramref name="range"/> asks for bytes <c>0..range−1</c>.
    /// </summary>
    private async Task<HfOutcome<T>> SendCoreAsync<T>(Uri url, long? range, bool api, Func<Stream, CancellationToken, Task<HfOutcome<T>>> read, CancellationToken cancellationToken)
    {
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(_timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Options.Set(WebHttp.NoCookiesKey, true);
            request.Headers.TryAddWithoutValidation("Accept", api ? "application/json" : "*/*");
            request.Headers.TryAddWithoutValidation("User-Agent", App.SidekickApp.UserAgent());
            if (range is { } length)
            {
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, length - 1);
                request.Options.Set(WebHttp.RawBodyKey, true);
            }

            bool keyed = false;
            if (string.Equals(url.Host, Host, StringComparison.OrdinalIgnoreCase) && _key() is { } key)
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                keyed = true;
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return HfOutcome<T>.Fail(HfFailure.RateLimited, retry: RetrySeconds(response));
            }

            if (RefusalOf(response, keyed, api) is { } refusal)
            {
                if (refusal == HfFailure.KeyRefused)
                {
                    DiagnosticLog.Info(Category, $"{url.AbsolutePath}: the API key was refused (401)");
                }

                return HfOutcome<T>.Fail(refusal);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return HfOutcome<T>.Fail(HfFailure.NotFound);
            }

            if (!response.IsSuccessStatusCode)
            {
                return HfOutcome<T>.Fail(HfFailure.Failed, HfText.HttpStatus((int)response.StatusCode));
            }

            using var stream = await response.Content.ReadAsStreamAsync(budget.Token).ConfigureAwait(false);
            return await read(stream, budget.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HfOutcome<T>.Fail(HfFailure.Timeout);
        }
        catch (HttpRequestException ex) when (ex is NetworkRefusedException || ex.InnerException is NetworkRefusedException)
        {
            var refused = ex as NetworkRefusedException ?? (NetworkRefusedException)ex.InnerException!;
            return HfOutcome<T>.Fail(HfFailure.Refused, refused.Message);
        }
        catch (HttpRequestException ex)
        {
            DiagnosticLog.Info(Category, $"{url.AbsolutePath}: {ex.Message}");
            return HfOutcome<T>.Fail(HfFailure.Failed, ex.Message);
        }
        catch (IOException ex)
        {
            DiagnosticLog.Info(Category, $"{url.AbsolutePath}: {ex.Message}");
            return HfOutcome<T>.Fail(HfFailure.Failed, ex.Message);
        }
    }

    /// <summary>
    /// The seconds a 429 says to wait: the <c>RateLimit</c> header's <c>t=</c> (<c>"api";r=0;t=42</c>), else <c>Retry-After</c>. Digits only
    /// (<see cref="NumberStyles.None"/>, 2026-12-08, review fix #122: <c>t=-5</c> read "try again in -5 s").
    /// </summary>
    public static int? RetrySeconds(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.Headers.TryGetValues("RateLimit", out var values))
        {
            foreach (string part in values.SelectMany(v => v.Split(';')))
            {
                string p = part.Trim();
                if (p.StartsWith("t=", StringComparison.Ordinal) && int.TryParse(p[2..], NumberStyles.None, CultureInfo.InvariantCulture, out int t))
                {
                    return t;
                }
            }
        }

        return response.Headers.RetryAfter?.Delta is { } delta ? (int)Math.Ceiling(delta.TotalSeconds) : null;
    }

    public void Dispose() => _client.Dispose();
}
