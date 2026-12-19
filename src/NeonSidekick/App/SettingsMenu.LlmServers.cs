using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// <c>Saved servers</c> (2026-12-09, the twinkling-stream plan's Item #6, the user's ask and mockups): the saved self-hosted servers, each with an
/// optional name and key, managed as the Advisor list is. <see cref="LlmServerText.AddRow"/> over a rule and a row per server (name or derived
/// name, URL, 🔑 or a dim <c>no key</c>, the server in use in the accent); the Docker containers' key-only entries under their own heading.
/// Enter opens a server's page, Del removes (after a yes), <c>u</c> makes it the server in use. The list types no filter, so these are plain
/// keys (2fd6cd38's Item #11 rule).
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>
    /// Asks one URL for its model list with a key (the editor's port search): set by <c>ChatScreen</c> to the endpoint probe. Null, no search: a URL
    /// typed without a port is saved on the scheme's port.
    /// </summary>
    public Func<Uri, string?, CancellationToken, Task<ProbeResult>>? LlmServerProbe { get; set; }

    /// <summary>
    /// <c>Model › Server</c>'s Enter (2026-12-09, the user's call): <c>/server</c>'s picker, the pane coming back to the row after. Set by <c>ChatScreen</c>;
    /// with none (tests, a console without menus) Enter keeps the free-text edit.
    /// </summary>
    public Func<CancellationToken, Task<bool>>? ServerPickerRun { get; set; }

    /// <summary>
    /// <c>Model › Model ID</c>'s Enter (2026-12-12, the user's ask): <c>/model</c>'s picker with a (first listed) row first. Set by <c>ChatScreen</c>; with none
    /// (tests, a console without menus) Enter keeps the free-text edit.
    /// </summary>
    public Func<CancellationToken, Task<bool>>? ModelPickerRun { get; set; }

    /// <summary>
    /// The list's scan rows (2026-12-11, the user's ask: scanning is something you do here, never on its own): the usual ports under a scope, every
    /// server that answered in scan order. Set by <c>ChatScreen</c> to the session's scan; null (tests, headless), the rows aren't shown.
    /// </summary>
    public Func<ScanScope, CancellationToken, Task<IReadOnlyList<LlmServer>>>? LlmServerScan { get; set; }

    /// <summary>The scan rows in the list's order, each with its scope: localhost, the local network, both.</summary>
    private static readonly IReadOnlyList<(string Row, ScanScope Scope)> ScanRows =
        [(LlmServerText.ScanLocalRow, ScanScope.Local), (LlmServerText.ScanNetworkRow, ScanScope.Remote), (LlmServerText.ScanBothRow, ScanScope.Both)];

    /// <summary>The noun a new server's Cancel names (<see cref="NewDiscardQuestion"/>).</summary>
    private const string LlmServerNoun = "server";

    /// <summary>The use key's hidden button (no filter on this list, so a plain key).</summary>
    private static readonly IReadOnlyList<MenuButton> LlmServerButtons = [new MenuButton("use", 'u') { Hidden = true }];

    /// <summary>The value of <c>Saved servers</c>: <c>none</c>, or how many and their names (or <c>host:port</c>), cut short. Pinned.</summary>
    public static string LlmServersValue(IReadOnlyList<SelfHostedServer>? list)
    {
        var names = (list ?? []).Select(EntryLabel).ToList();
        return names.Count == 0 ? "none" : Docker.DockerText.Clip(names.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + string.Join(", ", names), 70);
    }

    /// <summary>An entry's short label: its name, else <c>host:port</c>, a container's <c>docker:&lt;name&gt;</c>.</summary>
    private static string EntryLabel(SelfHostedServer entry) =>
        entry.Name is { Length: > 0 } name ? name
        : SelfHostedServers.IsDockerEntry(entry) ? entry.Url
        : SelfHostedServers.TryNormalize(entry.Url) is { } url ? url.Authority : entry.Url;

    /// <summary>An entry's display name: its saved name, else the derived one (the port's server, else <c>host:port</c>).</summary>
    private static string EntryName(SelfHostedServer entry) =>
        SelfHostedServers.IsDockerEntry(entry) ? Docker.DockerEndpoint.ContainerOf(entry.Url) ?? entry.Url
        : SelfHostedServers.DisplayName(entry, SelfHostedServers.TryNormalize(entry.Url) is { } url ? LlmServer.NameFor(url, null) : entry.Url);

    /// <summary>
    /// <c>Model › Server</c>'s value for a self-hosted server (2026-12-09, the user's ask): <c>endpoint (http://…/v1)</c>, with a saved name
    /// <c>endpoint: gaming PC (http://…/v1)</c>; the URL in the list's form (a URL typed before may lack <c>/v1</c>). Null for any other URL.
    /// </summary>
    public static string? SelfHostedUrlValue(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!SelfHostedServers.IsSelfHosted(data.LlmUrl) || SelfHostedServers.TryNormalize(data.LlmUrl) is not { } url)
        {
            return null;
        }

        string shown = SelfHostedServers.Spelled(url);
        return SelfHostedServers.Find(data.LlmServers, url)?.Name is { Length: > 0 } name
            ? LlmServerText.SelfHostedNamedValue(name, shown)
            : LlmServerText.SelfHostedValue(shown);
    }

    /// <summary>
    /// The server in use as a connect reads it: Model › Server and the key it gets (2026-12-10, review #18). Read before and after the list, a difference
    /// means a reconnect; adding or naming another server changes neither, so nothing reconnects (an embedded model in use least of all).
    /// </summary>
    internal (string Url, string Key) ServerInUse()
    {
        var effective = Effective?.Invoke() ?? _settings.Current;
        string url = effective.LlmUrl ?? "";
        string key = Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) ? ApiKeys.For(effective, parsed) : "";
        return (url, key);
    }

    /// <summary>Whether <paramref name="entry"/> is the server <c>Model › Server</c> names.</summary>
    private static bool InUse(AppSettingsData data, SelfHostedServer entry) =>
        SelfHostedServers.Find([entry], data.LlmUrl) is not null;

    /// <summary>One list row: the name padded, the URL, the key's mark; the server in use in the accent (no extra word, so no column moves).</summary>
    internal static string LlmServerRow(SelfHostedServer entry, int width, bool inUse)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string name = EntryName(entry);
        string pad = new(' ', Math.Max(1, width - TextCells.Width(name)));
        string url = SelfHostedServers.IsDockerEntry(entry) ? "" : (SelfHostedServers.TryNormalize(entry.Url)?.AbsoluteUri ?? entry.Url) + "  ";
        string head = inUse ? Theme.MarkedMarkup(name) : Markup.Escape(name);
        string key = string.IsNullOrWhiteSpace(entry.ApiKey) ? Theme.DimMarkup(LlmServerText.NoKey) : LlmServerText.KeyGlyph;
        return head + pad + Markup.Escape(url) + key;
    }

    /// <summary>
    /// The list (<c>Saved servers</c>, and <c>/server</c>'s <see cref="LlmServerText.ManageRow"/>): until Esc. True when anything changed (a reconnect:
    /// the key of the server in use may have).
    /// </summary>
    internal async Task<bool> EditLlmServersAsync(CancellationToken cancellationToken, string? crumb = null)
    {
        bool changed = false;
        int cursor = 0;
        string title = crumb ?? Crumb(QualifiedName(SettingsField.LlmServers));
        while (true)
        {
            var data = _settings.Current;
            var entries = data.LlmServers ?? [];
            var hosted = entries.Where(e => !SelfHostedServers.IsDockerEntry(e)).ToList();
            var docker = entries.Where(SelfHostedServers.IsDockerEntry).ToList();
            var ordered = hosted.Concat(docker).ToList();
            int width = ordered.Count == 0 ? 0 : Math.Min(SelfHostedServers.NameMax, ordered.Max(e => TextCells.Width(EntryName(e)))) + 2;
            IReadOnlyList<(string Row, ScanScope Scope)> scans = LlmServerScan is null ? [] : ScanRows;
            var ruled = RuledRows.Of(
                [[Markup.Escape(LlmServerText.AddRow), .. scans.Select(r => Markup.Escape(r.Row))], hosted.Select(e => LlmServerRow(e, width, InUse(data, e))).ToList(), docker.Select(e => LlmServerRow(e, width, InUse(data, e))).ToList()],
                [null, null, LlmServerText.DockerHeading]);
            var page = new MenuPage(title, ruled.Rows, LlmServerText.ListHint) { Headings = ruled.Headings };
            if (await PickListAsync(page, ruled.RowOf(cursor), cancellationToken, LlmServerButtons).ConfigureAwait(false) is not { } pick)
            {
                if (!changed)
                {
                    Sink.Notice(UnchangedNotice);
                }

                return changed;
            }

            int index = ruled.ItemOf(pick.Row);
            if (index < 0)
            {
                continue;
            }

            cursor = index;
            if (index == 0)
            {
                if (!pick.Remove && pick.Button < 0)
                {
                    changed |= await AddLlmServerAsync(title, cancellationToken).ConfigureAwait(false);
                }

                continue;
            }

            if (index <= scans.Count)
            {
                // A scan row (2026-12-11): Enter scans and adds what answered; Del and u do nothing, as on the add row.
                if (!pick.Remove && pick.Button < 0 && await ScanLlmServersAsync(scans[index - 1].Scope, cancellationToken).ConfigureAwait(false) is { } first)
                {
                    changed = true;
                    cursor = 1 + scans.Count + first;
                }

                continue;
            }

            var entry = ordered[index - 1 - scans.Count];
            if (pick.Remove)
            {
                changed |= await RemoveLlmServerAsync(entry, cancellationToken).ConfigureAwait(false);
                cursor = Math.Min(cursor, Math.Max(0, scans.Count + (_settings.Current.LlmServers?.Count ?? 0)));
            }
            else if (pick.Button == 0)
            {
                changed |= UseLlmServer(entry);
            }
            else
            {
                changed |= await EditLlmServerAsync(entry, title, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// A scan row's scan (2026-12-11, the user's ask): under the spinner, then every server that answered (a 401 or 403 one too, keyless: the 401
    /// question asks at use) joins the list unnamed, in scan order, in one save, through <see cref="SelfHostedServers.Added"/>. One already saved is
    /// skipped (<see cref="SelfHostedServers.Find(IReadOnlyList{SelfHostedServer}?, Uri?)"/>), and so is a loopback find on a saved loopback entry's
    /// port and path (<see cref="SelfHostedServers.LoopbackTwin"/>); a running Docker container's port never comes back from the scan. One notice
    /// either way. The first added's place among the self-hosted rows, or null when nothing was added. The server in use never changes, so nothing
    /// reconnects.
    /// </summary>
    private async Task<int?> ScanLlmServersAsync(ScanScope scope, CancellationToken cancellationToken)
    {
        if (LlmServerScan is not { } scan)
        {
            return null;
        }

        var found = await _transcript.WithSpinnerAsync(LlmServerText.Scanning(scope), () => scan(scope, cancellationToken)).ConfigureAwait(false);
        var added = new List<string>();
        int alreadySaved = 0;
        int? first = null;
        _settings.Update(d =>
        {
            added.Clear();
            alreadySaved = 0;
            first = (d.LlmServers ?? []).Count(e => !SelfHostedServers.IsDockerEntry(e));
            var list = d.LlmServers;
            foreach (var server in found)
            {
                if (SelfHostedServers.Find(list, server.BaseUrl) is not null || SelfHostedServers.LoopbackTwin(list, server.BaseUrl))
                {
                    alreadySaved++;
                    continue;
                }

                if (SelfHostedServers.Added(list, server.BaseUrl) is { } next)
                {
                    list = next;
                    added.Add(server.Name);
                }
            }

            d.LlmServers = list;
        });

        Sink.Notice(added.Count > 0 ? LlmServerText.ScanAdded(scope, added, alreadySaved) : LlmServerText.ScanNothingNew(scope));
        return added.Count > 0 ? first : null;
    }

    /// <summary>
    /// <c>u</c> and <c>Use this server</c>: <c>Model › Server</c> saved as <c>/server</c>'s pick saves it (a Docker entry is chosen in <c>/server</c>, never
    /// here). False for the server already in use (2026-12-10, review #51): nothing changed, so nothing reconnects.
    /// </summary>
    private bool UseLlmServer(SelfHostedServer entry)
    {
        if (SelfHostedServers.IsDockerEntry(entry) || SelfHostedServers.TryNormalize(entry.Url) is not { } url || InUse(_settings.Current, entry))
        {
            return false;
        }

        SaveServer(url);
        return true;
    }

    /// <summary>
    /// The entry the list holds now for <paramref name="original"/>'s URL (2026-12-11, review #24): another copy of the app or a headless save may
    /// have changed it (a key, a name) since the page opened, so the record the page read is never matched whole. Null when it's gone.
    /// </summary>
    private SelfHostedServer? CurrentEntry(SelfHostedServer original) => SelfHostedServers.Find(_settings.Current.LlmServers, original.Url);

    /// <summary>Whether two entries are one server: by URL, as <see cref="SelfHostedServers.Find(IReadOnlyList{SelfHostedServer}?, string?)"/> reads it.</summary>
    private static bool SameEntry(SelfHostedServer a, SelfHostedServer b) =>
        string.Equals(a.Url, b.Url, StringComparison.Ordinal) || SelfHostedServers.Find([a], b.Url) is not null;

    /// <summary>Whether two URLs share scheme, host and port (2026-12-11, review #23): a path's change keeps the key, another host doesn't.</summary>
    private static bool SameOrigin(string a, string b) =>
        SelfHostedServers.TryNormalize(a) is { } x && SelfHostedServers.TryNormalize(b) is { } y
        && string.Equals(x.Scheme, y.Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(x.IdnHost, y.IdnHost, StringComparison.OrdinalIgnoreCase) && x.Port == y.Port;

    /// <summary>The removal, after a yes (a second line for the server in use); true when it went.</summary>
    private async Task<bool> RemoveLlmServerAsync(SelfHostedServer entry, CancellationToken cancellationToken)
    {
        string name = EntryName(entry);
        bool docker = SelfHostedServers.IsDockerEntry(entry);
        bool inUse = InUse(_settings.Current, entry);
        string question = LlmServerText.RemoveQuestion(name) + (inUse ? "\n" + (docker ? LlmServerText.RemoveInUseDockerLine : LlmServerText.RemoveInUseLine) : "");
        var asking = new MenuPage(question, ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
        if (await PickAsync(asking, 0, cancellationToken).ConfigureAwait(false) != 1)
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return false;
        }

        if (CurrentEntry(entry) is null)
        {
            Sink.Notice(LlmServerText.EntryGone(name));   // removed elsewhere meanwhile: nothing to remove, never a false "removed" (review #24)
            return true;
        }

        // The server in use goes with Model › Server and Model › Model ID, the model being that server's (2026-12-10, review #24, the user's call): the next connect
        // scans, so it can't come back keyless by the join rule. A container's key-only entry drops only its key.
        bool clear = inUse && !docker;
        _settings.Update(d =>
        {
            d.LlmServers = d.LlmServers?.Where(e => !SameEntry(e, entry)).ToList();
            if (clear)
            {
                d.LlmUrl = "";
                d.LlmModel = "";
            }
        });
        Sink.Notice(LlmServerText.RemovedNotice(name));
        return true;
    }

    /// <summary>
    /// <c>+ Add a server…</c>: the URL slot first (rules 1–6, the port search when it names no port); Esc with something typed asks
    /// <see cref="NewDiscardQuestion"/>. A good URL is added at once, then its page opens as an entry's. True when one was added.
    /// </summary>
    private async Task<bool> AddLlmServerAsync(string title, CancellationToken cancellationToken)
    {
        string typed = "";
        while (true)
        {
            var page = new MenuPage(title + " › " + LlmServerText.UrlRow, [LlmServerText.UrlBand], EditKeys);
            var result = await EditLineAsync(page, typed, mask: false, cancellationToken).ConfigureAwait(false);
            if (result is not InputResult.Submitted submitted)
            {
                if (typed.Length == 0 || await ConfirmAsync(NewDiscardQuestion(LlmServerNoun), cancellationToken, close: false).ConfigureAwait(false))
                {
                    return false;
                }

                continue;
            }

            typed = submitted.Text.Trim();
            if (typed.Length == 0)
            {
                return false;
            }

            if (await ResolveTypedUrlAsync(typed, key: null, cancellationToken).ConfigureAwait(false) is not { } url)
            {
                continue;
            }

            if (SelfHostedServers.Find(_settings.Current.LlmServers, url) is not null)
            {
                Sink.Notice(LlmServerText.AlreadySaved(url.AbsoluteUri));
                continue;
            }

            var entry = new SelfHostedServer(SelfHostedServers.Spelled(url));
            _settings.Update(d => d.LlmServers = [.. d.LlmServers ?? [], entry]);
            Sink.Notice(LlmServerText.AddedNotice(EntryName(entry)));
            await EditLlmServerAsync(entry, title, cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>
    /// A typed URL in the list's form (rules 1–5), with the port search when it names none (rule 3): one answering port used with a notice,
    /// several a small picker, none the scheme's port with a notice. Null, with the reason said, for a URL that can't be a self-hosted server's or
    /// an Esc in the search's picker.
    /// </summary>
    private async Task<Uri?> ResolveTypedUrlAsync(string typed, string? key, CancellationToken cancellationToken, bool saveOnMiss = true)
    {
        Uri url;
        try
        {
            url = SelfHostedServers.Normalize(typed, addScheme: true);
        }
        catch (ArgumentException ex)
        {
            Sink.Error(ex.Message);
            return null;
        }

        if (Llm.Hosted.HostedProviders.For(url) is { } hosted)
        {
            Sink.Error(Llm.Hosted.HostedText.UseItsTab(hosted));   // 2026-12-11: a Frontier server, never saved as self-hosted
            return null;
        }

        if (!SelfHostedServers.IsSelfHosted(url))
        {
            Sink.Error(LlmServerText.NotSelfHosted);
            return null;
        }

        if (SelfHostedServers.HasPort(typed) || LlmServerProbe is not { } probe)
        {
            return url;
        }

        var found = await _transcript.WithSpinnerAsync(LlmServerText.Searching(url.Host),
            () => SelfHostedServers.FindPortsAsync(url, (u, ct) => probe(u, key, ct), cancellationToken)).ConfigureAwait(false);
        if (found.Count == 0)
        {
            if (!saveOnMiss)
            {
                Sink.Error(LlmServerText.NothingAnswered(url.Host));   // nothing to connect to: nothing saved
                return null;
            }

            Sink.Notice(LlmServerText.NothingAnsweredSaved(url.AbsoluteUri));
            return url;
        }

        if (found.Count == 1)
        {
            Sink.Notice(LlmServerText.PortFound(LlmServer.NameFor(found[0].Url, found[0].Result.OwnedBy), found[0].Url.Port));
            return found[0].Url;
        }

        var rows = found.Select(f => Markup.Escape(LlmServer.NameFor(f.Url, f.Result.OwnedBy) + "  :" + f.Url.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "  " + f.Result.Detail)).ToList();
        var which = new MenuPage(LlmServerText.WhichServer(url.Host), rows, PickKeys);
        return await PickAsync(which, 0, cancellationToken).ConfigureAwait(false) is { } picked ? found[picked].Url : null;
    }

    /// <summary>
    /// <c>/server &lt;url&gt;</c> without a port (2026-12-09, Item #6, rule 3): the port search; null with the reason said when nothing answers.
    /// A URL with a port, or no probe hook, comes back as it is.
    /// </summary>
    public Task<Uri?> SearchServerPortAsync(string typed, CancellationToken cancellationToken) =>
        ResolveTypedUrlAsync(typed, key: null, cancellationToken, saveOnMiss: false);

    /// <summary>
    /// The 401 question (2026-12-09, Item #6, the user's call): a masked slot (<see cref="LlmServerText.KeyPrompt"/>), the key tried through
    /// <paramref name="tryKey"/>; a refused one says why and asks again, an accepted one comes back encrypted for saving on the server's entry. Null on
    /// Esc (nothing saved, nothing connects).
    /// </summary>
    public async Task<string?> AskServerKeyAsync(string name, string url, Func<string, CancellationToken, Task<ProbeResult>> tryKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tryKey);
        while (true)
        {
            var page = new MenuPage(LlmServerText.KeyPrompt(name, url), [LlmServerText.KeyQuestionBand], LlmServerText.KeyHint);
            if (await EditLineAsync(page, "", mask: true, cancellationToken, LlmServerText.KeyHint).ConfigureAwait(false) is not InputResult.Submitted submitted)
            {
                return null;
            }

            string plain = submitted.Text.Trim();
            if (plain.Length == 0)
            {
                continue;
            }

            var result = await _transcript.WithSpinnerAsync(LlmServerText.Searching(name), () => tryKey(plain, cancellationToken)).ConfigureAwait(false);
            if (result.Exists && !result.NeedsKey)
            {
                string stored = SettingsSecrets.Protect(plain, out string? error);
                if (error is not null)
                {
                    Sink.Warning(LlmApiKeyPlainWarning(error));
                }

                return stored;
            }

            Sink.Error(LlmServerText.KeyRefused(result.Detail));
        }
    }

    /// <summary>A line typed on the pane (masked for a key) or at the prompt without it.</summary>
    private async Task<InputResult> EditLineAsync(MenuPage page, string initial, bool mask, CancellationToken cancellationToken, string? hint = null)
    {
        if (_pane.Enabled)
        {
            return await _pane.EditAsync(page with { Hint = hint ?? EditKeys }, 0, _input, initial, allowEmpty: true, cancellationToken, mask: mask).ConfigureAwait(false);
        }

        Flow.Notice(PromptTitle(page.Title, hint ?? EditKeys));
        return await _input.ReadAsync(initial, remember: false, allowEmpty: true, cancellationToken: cancellationToken, escapeCancels: true, mask: mask).ConfigureAwait(false);
    }

    /// <summary>
    /// A server's page (<c>… › Saved servers › &lt;name&gt;</c>): <c>URL</c>, <c>Name</c>, <c>API key</c>, then a rule and <c>Use this server</c>,
    /// <c>Remove</c> (a Docker entry: its key and Remove only). A change is held until leaving, which asks Keep editing / Save / Discard. True
    /// when anything was saved or the entry removed or used.
    /// </summary>
    private async Task<bool> EditLlmServerAsync(SelfHostedServer original, string title, CancellationToken cancellationToken)
    {
        bool docker = SelfHostedServers.IsDockerEntry(original);
        var draft = original;
        int cursor = 0;
        bool keyTouched = false;   // typed or removed in this edit (review #23)
        bool keyDropped = false;   // dropped by a move to another host
        while (true)
        {
            string name = EntryName(draft);
            string keyValue = string.IsNullOrWhiteSpace(draft.ApiKey) ? LlmServerText.NoneValue : LlmServerText.KeyStored;
            var fields = docker
                ? new List<string> { Markup.Escape(LlmServerText.KeyRow + "  " + keyValue) }
                : [Markup.Escape(LlmServerText.UrlRow + "  " + draft.Url), Markup.Escape(LlmServerText.NameRow + "  " + (draft.Name ?? LlmServerText.NoneValue)), Markup.Escape(LlmServerText.KeyRow + "  " + keyValue)];
            var actions = docker ? new List<string> { Markup.Escape(LlmServerText.RemoveRow) } : [Markup.Escape(LlmServerText.UseRow), Markup.Escape(LlmServerText.RemoveRow)];
            var ruled = RuledRows.Of([fields, actions]);
            var page = new MenuPage(title + " › " + name, ruled.Rows, LlmServerText.PageHint) { Headings = ruled.Headings };
            var pick = await PickListAsync(page, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false);
            if (pick is null)
            {
                if (draft == original)
                {
                    return false;
                }

                switch (await AskLeaveAsync(EntryName(original), cancellationToken).ConfigureAwait(false))
                {
                    case LeaveChoice.Save:
                        return SaveLlmServer(original, draft);
                    case LeaveChoice.Discard:
                        return false;
                    default:
                        continue;
                }
            }

            int item = ruled.ItemOf(pick.Value.Row);
            if (item < 0)
            {
                continue;
            }

            cursor = item;
            int keyItem = docker ? 0 : 2;
            int useItem = docker ? -1 : 3;
            int removeItem = docker ? 1 : 4;
            if (item == keyItem)
            {
                if (pick.Value.Remove)
                {
                    draft = draft with { ApiKey = null };
                    keyTouched = true;
                    continue;
                }

                var typed = await EditLineAsync(new MenuPage(title + " › " + name + " › " + LlmServerText.KeyRow, [LlmServerText.KeyBand], EditKeys), "", mask: true, cancellationToken).ConfigureAwait(false);
                // An empty line clears the key (2026-12-11, the user's report: the band says "Empty for none", as every other key slot does),
                // the same as Del on the row; Esc leaves it as it was.
                if (typed is InputResult.Submitted { Text: var blank } && blank.Trim().Length == 0)
                {
                    draft = draft with { ApiKey = null };
                    keyTouched = true;
                }
                else if (typed is InputResult.Submitted { Text: var text })
                {
                    string stored = SettingsSecrets.Protect(text.Trim(), out string? error);
                    if (error is not null)
                    {
                        Sink.Warning(LlmApiKeyPlainWarning(error));
                    }

                    draft = draft with { ApiKey = stored };
                    keyTouched = true;
                }

                continue;
            }

            if (item == removeItem)
            {
                if (await RemoveLlmServerAsync(original, cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }

                continue;
            }

            if (item == useItem)
            {
                // A draft whose save was refused (a name taken) is never used (2026-12-10, review #8): the page stays, the problem said.
                bool saved = false;
                if (draft != original)
                {
                    if (!SaveLlmServer(original, draft))
                    {
                        continue;
                    }

                    saved = true;
                    original = draft;
                }

                return UseLlmServer(draft) || saved;
            }

            if (item == 0)
            {
                var typed = await EditLineAsync(new MenuPage(title + " › " + name + " › " + LlmServerText.UrlRow, [LlmServerText.UrlBand], EditKeys), draft.Url, mask: false, cancellationToken).ConfigureAwait(false);
                if (typed is InputResult.Submitted { Text: var text } && text.Trim().Length > 0
                    && await ResolveTypedUrlAsync(text.Trim(), key: null, cancellationToken).ConfigureAwait(false) is { } url)   // no key to a new address's ports (review #11)
                {
                    if (SelfHostedServers.Find((_settings.Current.LlmServers ?? []).Where(e => !SameEntry(e, original)).ToList(), url) is not null)
                    {
                        Sink.Notice(LlmServerText.AlreadySaved(url.AbsoluteUri));
                        continue;
                    }

                    draft = draft with { Url = SelfHostedServers.Spelled(url) };

                    // Another host never inherits the old one's key (2026-12-11, review #23); back on the first host, the key comes back.
                    bool newHost = !SameOrigin(original.Url, draft.Url);
                    if (newHost && !keyTouched && !string.IsNullOrWhiteSpace(draft.ApiKey))
                    {
                        draft = draft with { ApiKey = null };
                        keyDropped = true;
                        Sink.Notice(LlmServerText.KeyDroppedForNewHost);
                    }
                    else if (!newHost && keyDropped)
                    {
                        draft = draft with { ApiKey = original.ApiKey };
                        keyDropped = false;
                    }
                }

                continue;
            }

            if (item == 1)
            {
                var typed = await EditLineAsync(new MenuPage(title + " › " + name + " › " + LlmServerText.NameRow, [LlmServerText.NameBand], EditKeys), draft.Name ?? "", mask: false, cancellationToken).ConfigureAwait(false);
                if (typed is InputResult.Submitted { Text: var text })
                {
                    string? trimmed = SelfHostedServers.TrimName(text);
                    if (SelfHostedServers.NameProblem(trimmed, _settings.Current.LlmServers, CurrentEntry(original) ?? original) is { } problem)
                    {
                        Sink.Error(problem);
                        continue;
                    }

                    draft = draft with { Name = trimmed };
                }
            }
        }
    }

    /// <summary>
    /// The draft saved over <paramref name="original"/> (its place kept), the name checked again; true when it was. The server in use whose URL
    /// changed moves Model › Server with it, the model kept (2026-12-10, review #16).
    /// </summary>
    /// <para>
    /// Since 2026-12-11 (review #24) the entry is found by <paramref name="original"/>'s URL, not matched whole: a key another writer saved meanwhile
    /// is kept when this edit didn't touch the key and the host stayed (on a move to another host the key goes, review #23), and an entry removed
    /// meanwhile is said, never added back.
    /// </para>
    private bool SaveLlmServer(SelfHostedServer original, SelfHostedServer draft)
    {
        if (CurrentEntry(original) is not { } current)
        {
            Sink.Notice(LlmServerText.EntryGone(EntryName(original)));
            return false;
        }

        if (SelfHostedServers.NameProblem(draft.Name, _settings.Current.LlmServers, current) is { } problem)
        {
            Sink.Error(problem);
            return false;
        }

        if (draft.ApiKey == original.ApiKey && SameOrigin(original.Url, draft.Url))
        {
            draft = draft with { ApiKey = current.ApiKey };
        }

        bool moves = !SelfHostedServers.IsDockerEntry(original) && InUse(_settings.Current, original)
            && !string.Equals(original.Url, draft.Url, StringComparison.Ordinal) && SelfHostedServers.TryNormalize(draft.Url) is not null;
        _settings.Update(d =>
        {
            if (moves && SelfHostedServers.TryNormalize(draft.Url) is { } moved)
            {
                d.LlmUrl = moved.ToString();
            }

            var list = d.LlmServers is null ? new List<SelfHostedServer>() : [.. d.LlmServers];
            int at = list.FindIndex(e => SameEntry(e, original));
            if (at >= 0)
            {
                list[at] = draft;
            }

            d.LlmServers = list;
        });
        Sink.Notice(LlmServerText.ChangedNotice(EntryName(draft)));
        return true;
    }
}
