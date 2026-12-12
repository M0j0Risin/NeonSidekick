using NeonSidekick.Advisors;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The app's <see cref="IAdvisorHost"/> (2026-10-10, the profile advisors): an advisor's profile read off disk without loading it
/// (<see cref="Profiles.ReadProfileFile"/>, its <c>persona.md</c>), and its link made by the session the way a <c>/botchat</c> bot's is
/// (<see cref="LlmSession.LinkAsync(AppSettingsData, BotEmbeddedMode, ExtraOwner, CancellationToken)"/>) under <c>Advisors › Embedded mode</c>,
/// an extra embedded server held as <see cref="ExtraOwner.Advisor"/>'s (2026-10-16: a botchat's end no longer stops it; since 2026-12-05 the
/// idle unload does, by <c>Embedded idle unload (min)</c>, and a kept link on it is made again).
/// A link is kept for the advisor's later calls while the session's server, the advisor's <c>profile.json</c> and the mode are
/// as they were; otherwise, or after <see cref="Forget"/>, it is disposed and made again. Disposed with the screen (or headless).
/// An advisor on the Claude Code server runs its turns with the tools under its thread's conversation, on a <c>claude</c> process
/// of its own beside the chat's (2026-10-13, the user's ask; until then one advisor held the chat's process, and only while the
/// chat was elsewhere): disposing its link stops that process, so the drops dispose outside the lock and side by side.
/// </summary>
internal sealed class AdvisorHost : IAdvisorHost, IDisposable
{
    private readonly LlmSession _session;
    private readonly Func<string> _home;
    private readonly Func<AppSettingsData> _effective;
    private readonly object _gate = new();
    private readonly Dictionary<string, Kept> _links = new(StringComparer.OrdinalIgnoreCase);

    // Running: the embedded server as the link was made (2026-11-16, the review's #75): a parked model's idle unload or kill stops it with the
    // endpoint unchanged, and a link kept over it would point at the dead port. Compared by reference: each start is a new record. Extra: the
    // extra server the link was made on (2026-12-05, feature idea #27: an extra's idle unload changes neither of the others), null on any other.
    private sealed record Kept(BotLink Link, LlmEndpoint? Main, EmbeddedLlm.EmbeddedServerInfo? Running, DateTime Written, BotEmbeddedMode Mode, EmbeddedLlm.EmbeddedServerInfo? Extra = null);

    /// <param name="session">The session the links are made by (and whose server a blank URL borrows).</param>
    /// <param name="home">The home the profiles live under.</param>
    /// <param name="effective">The loaded profile's settings, for <c>Advisors › Embedded mode</c>.</param>
    public AdvisorHost(LlmSession session, Func<string> home, Func<AppSettingsData> effective)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _home = home ?? throw new ArgumentNullException(nameof(home));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
    }

    public AdvisorProfile? Read(string name)
    {
        string home = _home();
        if (Profiles.Resolve(home, name) is not { } onDisk)
        {
            return null;
        }

        var settings = Profiles.ReadProfileFile(Profiles.ProfileFile(home, onDisk));
        return new AdvisorProfile(onDisk, settings, new PersonaFile(Profiles.Directory(home, onDisk)).Read());
    }

    public async Task<(AdvisorLink? Link, string? Problem)> LinkAsync(AdvisorProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        BotChatMultiEmbedded.TryParse(_effective().AdvisorEmbedded, out var mode);
        DateTime written = WrittenAt(profile.Name);
        var main = _session.Endpoint;
        var running = _session.Embedded?.Running;
        Kept? stale = null;
        lock (_gate)
        {
            if (_links.TryGetValue(profile.Name, out var kept))
            {
                if (ReferenceEquals(kept.Main, main) && ReferenceEquals(kept.Running, running) && kept.Written == written && kept.Mode == mode
                    && (kept.Extra is null || _session.Embedded?.Extras.Any(e => ReferenceEquals(e, kept.Extra)) == true))
                {
                    return (Wrap(kept.Link), null);
                }

                _links.Remove(profile.Name);
                stale = kept;
            }
        }

        DisposeQuietly(stale?.Link);   // a throwing dispose never ends the link (2026-12-03, the review's #32)
        // The links a Reset let go stop first (2026-12-02): a link resuming the same session never meets the old process.
        await Stopping.WaitAsync(cancellationToken).ConfigureAwait(false);
        var (link, problem) = await _session.LinkAsync(profile.Settings, mode, ExtraOwner.Advisor, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return (null, problem);
        }

        Kept? raced;
        lock (_gate)
        {
            _links.Remove(profile.Name, out raced);
            // The extra a multi-server link runs on, found after the link (it starts during LinkAsync) by its URL, as the session finds the main one.
            var extra = link.Endpoint.LiveUrl is { } live ? _session.Embedded?.Extras.FirstOrDefault(e => e.BaseUrl == live) : null;
            _links[profile.Name] = new Kept(link, main, running, written, mode, extra);
        }

        DisposeQuietly(raced?.Link);
        return (Wrap(link), null);
    }

    public void Forget(string profile)
    {
        Kept? kept;
        lock (_gate)
        {
            _links.Remove(profile, out kept);
        }

        DisposeQuietly(kept?.Link);
    }

    /// <summary>A link's dispose, its failure logged (2026-12-03, the review's #32, as <c>LlmSession.StopBehind</c>): the caller goes on.</summary>
    private static void DisposeQuietly(BotLink? link)
    {
        if (link is null)
        {
            return;
        }

        try
        {
            link.Dispose();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.DiagnosticLog.Warn("Advisors", "an advisor's link didn't stop cleanly: " + ex.Message);
        }
    }

    /// <summary>Every link dropped and stopped: the end. Synchronous: each link's process has stopped when it returns.</summary>
    public void Dispose()
    {
        Reset();
        try
        {
            Stopping.Wait();
        }
        catch (AggregateException)
        {
            // A link that failed to stop said so where it failed.
        }
    }

    /// <summary>The links a <see cref="Reset"/> let go, stopping (2026-12-02); a completed task when none are.</summary>
    internal Task Stopping
    {
        get
        {
            lock (_gate)
            {
                return _stopping;
            }
        }
    }

    private Task _stopping = Task.CompletedTask;

    /// <summary>
    /// Every link dropped (2026-10-10): the session forgotten — <c>/new</c>, <c>/clear</c>, a profile switch. Disposed outside the
    /// lock and side by side (2026-10-13): a Claude Code advisor's link stops its process, which may take up to
    /// <see cref="Claude.ClaudeServerHost.StopGrace"/>, so the wait is the slowest one's, not the sum. Since 2026-12-02 (the startup-hangs plan's
    /// #9: <c>/new</c> waited on the loop for them) it returns at once: the stops run on the pool, kept as <see cref="Stopping"/>, and the promise
    /// that a later link resuming the same session never meets the old process moved to <see cref="LinkAsync"/>, which waits for them first.
    /// <see cref="Dispose"/> (the exit) still waits.
    /// </summary>
    public void Reset()
    {
        List<Kept> dropped;
        lock (_gate)
        {
            dropped = [.. _links.Values];
            _links.Clear();
            if (dropped.Count == 0)
            {
                return;
            }

            // Each dispose guarded and the earlier stops chained through a continuation that never faults (2026-12-03, the review's #32):
            // one failure never hides the rest, nor fails every later Stopping wait.
            var before = _stopping.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _stopping = Task.WhenAll(dropped.Select(kept => Task.Run(() => DisposeQuietly(kept.Link))).Append(before));
        }
    }

    /// <summary>
    /// <paramref name="link"/> as an advisor's: on the Claude Code server (2026-10-10; every advisor there since 2026-10-13, the user's
    /// ask) its turns run with the tools under its thread's conversation, on its link's own process (<see cref="SidekickApp.ClaudeHostFor"/>).
    /// </summary>
    private AdvisorLink Wrap(BotLink link)
    {
        string? warning = link.SharedEmbedded is var (wanted, running) ? AdvisorText.SharedEmbeddedWarning(wanted, running) : null;
        return new AdvisorLink(history => _session.CreateAssistant(history, link), ModelOf(link.Endpoint), warning,
            Session: Claude.ClaudeCliEndpoint.IsClaudeCli(link.Endpoint.BaseUrl));
    }

    /// <summary>The model a link answers on as the footer names it: the embedded catalog's name, else the id.</summary>
    private string ModelOf(LlmEndpoint endpoint) =>
        EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && _session.Embedded is { } embedded && EmbeddedModelCatalog.Find(endpoint.ModelId, embedded.Catalog) is { } model
            ? model.Display
            : endpoint.ModelId;

    private DateTime WrittenAt(string profile)
    {
        try
        {
            return File.GetLastWriteTimeUtc(Profiles.ProfileFile(_home(), profile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return DateTime.MinValue;
        }
    }
}
