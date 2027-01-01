using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Downloads;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Web;

// ── A page that starts a download (2026-12-31, the browser downloads plan) ──────────────────────────────────────────────────────────────────
// Measured on Edge 159: every kind of headless run, a print to PDF too, saved such a file into the user's own Downloads folder with nobody told.
// Now no run may (RefuseDownloads, a preference written into the run's profile before it starts, so there is no gap before DevTools answers),
// and a page read given a PageSave lifts that over DevTools (Browser.setDownloadBehavior wins over the preference) into a staging folder.
public sealed partial class HeadlessBrowser
{
    /// <summary>The most files one page read saves; a page that starts more has the rest canceled.</summary>
    public const int MaxDownloadsPerRead = 10;

    /// <summary>The most one read keeps word of, for its answer.</summary>
    internal const int MaxDownloadsListed = 100;

    /// <summary>How long past a download's stall limit the browser may go without answering before the run is given up.</summary>
    private static readonly TimeSpan HangGrace = TimeSpan.FromSeconds(15);

    /// <summary>The least a page gets once its last download is over, when the page limit has passed.</summary>
    private static readonly TimeSpan AfterDownloads = TimeSpan.FromSeconds(5);

    /// <summary>Chromium's <c>DownloadRestriction::ALL_FILES</c> in the profile's preferences.</summary>
    private const string RestrictionPreference = "download_restrictions";
    private const int RestrictAllFiles = 3;

    /// <summary>
    /// The profile's <c>Preferences</c> with every download refused, its other values as they were; null when they say so already. A file that
    /// is no JSON object is started again, as Chromium does. Pure.
    /// </summary>
    public static byte[]? WithDownloadsRefused(byte[]? preferences)
    {
        JsonDocument? read = null;
        try
        {
            read = preferences is { Length: > 0 } ? JsonDocument.Parse(preferences) : null;
        }
        catch (JsonException)
        {
        }

        using (read)
        {
            var root = read?.RootElement is { ValueKind: JsonValueKind.Object } found ? found : default;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(RestrictionPreference, out var now)
                && now.ValueKind == JsonValueKind.Number && now.TryGetInt32(out int level) && level == RestrictAllFiles)
            {
                return null;
            }

            using var made = new MemoryStream();
            using (var writer = new Utf8JsonWriter(made))
            {
                writer.WriteStartObject();
                if (root.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in root.EnumerateObject())
                    {
                        if (!property.NameEquals(RestrictionPreference))
                        {
                            property.WriteTo(writer);
                        }
                    }
                }

                writer.WriteNumber(RestrictionPreference, RestrictAllFiles);
                writer.WriteEndObject();
            }

            return made.ToArray();
        }
    }

    /// <summary>Writes <see cref="WithDownloadsRefused"/> into <paramref name="userData"/>'s profile, before the browser starts on it; throws a file failure, which stops the run.</summary>
    private static void RefuseDownloads(string userData)
    {
        string profile = Path.Combine(userData, "Default");
        string file = Path.Combine(profile, "Preferences");
        Directory.CreateDirectory(profile);
        if (WithDownloadsRefused(File.Exists(file) ? File.ReadAllBytes(file) : null) is { } made)
        {
            string next = file + ".neon";
            File.WriteAllBytes(next, made);
            File.Move(next, file, overwrite: true);
        }
    }

    /// <summary>
    /// The downloads one page read starts: heard from the browser's events, each address judged, held to the size and stall limits, a row each on
    /// <c>/downloads</c>, and each file, once whole, moved out of the staging folder under its own name. With no <see cref="PageSave"/> the
    /// browser refuses them all and only their names are kept, for the answer. One read's task drives it; only a row's ✕ comes from elsewhere.
    /// </summary>
    private sealed class DownloadWatch : IDisposable
    {
        private readonly PageSave? _save;
        private readonly BrowserDownloads.Stage? _stage;
        private readonly Dictionary<string, Item> _byGuid = new(StringComparer.Ordinal);
        private readonly List<Item> _all = [];
        private readonly Queue<string> _unlisted = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _over;

        public DownloadWatch(PageSave? save)
        {
            _save = save;
            if (save is not null)
            {
                _stage = save.Downloads.OpenStage(out string error);
                StageError = error;
            }
        }

        private string StageError { get; } = "";

        private sealed class Item(string guid, string url, string suggested)
        {
            private int _cancelAsked;

            public string Guid { get; } = guid;
            public string Url { get; } = url;
            public string Suggested { get; } = suggested;
            public string Name { get; } = BrowserDownloads.NameFor(suggested, url);
            public PageDownloadState State { get; set; } = PageDownloadState.Running;
            public string Why { get; set; } = "";
            public string Path { get; set; } = "";
            public long Received { get; set; }
            public long? Total { get; set; }
            public bool Judged { get; set; }
            public bool Completed { get; set; }
            public TimeSpan LastByte { get; set; }
            public DownloadHandle? Row { get; set; }
            public IProgress<(long Received, long? Total)>? Progress { get; set; }
            public IDisposable? Hold { get; set; }

            public bool CancelAsked => Volatile.Read(ref _cancelAsked) != 0;

            public void AskCancel() => Volatile.Write(ref _cancelAsked, 1);
        }

        /// <summary>Whether a download is still under way.</summary>
        public bool Active => _all.Exists(i => i.State == PageDownloadState.Running);

        public bool Any => _all.Count > 0;

        /// <summary>The stall limit while files may come; the budget each look renews.</summary>
        public TimeSpan Renewal => (_save?.Stall ?? TimeSpan.Zero) + HangGrace;

        /// <summary>The browser told what to do with a download: into the staging folder, or none at all; its events on either way.</summary>
        public async Task StartAsync(DevToolsClient client, CancellationToken cancellationToken)
        {
            client.Event = OnEvent;
            await client.SendAsync("Browser.setDownloadBehavior", w =>
            {
                w.WriteString("behavior", _stage is null ? "deny" : "allowAndName");
                if (_stage is not null)
                {
                    w.WriteString("downloadPath", _stage.Folder);
                }

                w.WriteBoolean("eventsEnabled", true);
            }, null, cancellationToken).ConfigureAwait(false);
        }

        private void OnEvent(string method, JsonElement parameters)
        {
            switch (method)
            {
                case "Browser.downloadWillBegin":
                    if (Text(parameters, "guid") is { Length: > 0 } began && !_byGuid.ContainsKey(began))
                    {
                        if (_all.Count >= MaxDownloadsListed)
                        {
                            _unlisted.Enqueue(began);   // canceled at the next look (2027-01-01, the last-10 review's second series, its #7: it was left to write, unjudged and unlimited)
                            break;
                        }

                        var item = new Item(began, Text(parameters, "url"), Text(parameters, "suggestedFilename")) { LastByte = _clock.Elapsed };
                        _byGuid.Add(began, item);
                        _all.Add(item);
                        if (_stage is null)
                        {
                            item.State = PageDownloadState.Refused;
                            item.Why = _save is null ? "" : WebText.SavesNoFolder(StageError);
                        }
                    }

                    break;
                case "Browser.downloadProgress":
                    if (_byGuid.TryGetValue(Text(parameters, "guid"), out var known) && known.State == PageDownloadState.Running)
                    {
                        long received = Bytes(parameters, "receivedBytes");
                        if (received > known.Received)
                        {
                            known.Received = received;
                            known.LastByte = _clock.Elapsed;
                        }

                        known.Total = Bytes(parameters, "totalBytes") is > 0 and var total ? total : known.Total;
                        switch (Text(parameters, "state"))
                        {
                            case "completed":
                                known.Completed = true;
                                break;
                            case "canceled":
                                End(known, known.CancelAsked ? PageDownloadState.Canceled : PageDownloadState.Failed, known.CancelAsked ? WebText.SaveCanceled : WebText.SaveCutOff);
                                break;
                        }
                    }

                    break;
            }
        }

        private static string Text(JsonElement from, string name) =>
            from.ValueKind == JsonValueKind.Object && from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

        private static long Bytes(JsonElement from, string name) =>
            from.ValueKind == JsonValueKind.Object && from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double bytes) && bytes is >= 0 and < long.MaxValue ? (long)bytes : 0;

        /// <summary>Each download moved on: a new one's address judged, one over a limit or stopped by the user canceled, one whole given its name.</summary>
        public async Task TendAsync(DevToolsClient client, CancellationToken cancellationToken)
        {
            if (_save is null)
            {
                return;
            }

            while (_unlisted.TryDequeue(out string? extra))
            {
                await CancelAsync(client, extra, "a download past the list", cancellationToken).ConfigureAwait(false);
            }

            for (int i = 0; i < _all.Count; i++)
            {
                var item = _all[i];
                if (item.State != PageDownloadState.Running)
                {
                    continue;
                }

                if (!item.Judged)
                {
                    item.Judged = true;
                    string? refused = i >= MaxDownloadsPerRead ? WebText.SaveTooMany(MaxDownloadsPerRead) : await _save.Refuse(item.Url, cancellationToken).ConfigureAwait(false);
                    if (refused is not null)
                    {
                        await StopAsync(client, item, PageDownloadState.Refused, refused, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    string host = Uri.TryCreate(item.Url, UriKind.Absolute, out var from) ? from.Host : "";
                    item.Hold = _save.Downloads.RunningStaged();
                    item.Row = DownloadRegistry.Current.Begin(item.Name, DownloadKind.File, System.IO.Path.Combine(_save.Downloads.Folder, item.Name), item.Total, resumable: false, host, owner: item.AskCancel);
                    item.Progress = item.Row.Wrap((IProgress<(long, long?)>?)null);
                }

                item.Progress?.Report((item.Received, item.Total));
                if (item.CancelAsked)
                {
                    await StopAsync(client, item, PageDownloadState.Canceled, WebText.SaveCanceled, cancellationToken).ConfigureAwait(false);
                }
                else if (Math.Max(item.Received, item.Total ?? 0) > _save.MaxBytes)
                {
                    await StopAsync(client, item, PageDownloadState.Failed, WebText.SaveTooBig(Math.Max(item.Received, item.Total ?? 0), _save.MaxBytes), cancellationToken).ConfigureAwait(false);
                }
                else if (item.Completed)
                {
                    Keep(item);
                }
                else if (_clock.Elapsed - item.LastByte > _save.Stall)
                {
                    await StopAsync(client, item, PageDownloadState.Failed, WebText.SaveStalled(_save.Stall), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private void Keep(Item item)
        {
            string staged = System.IO.Path.Combine(_stage!.Folder, item.Guid);
            try
            {
                item.Received = Math.Max(item.Received, new FileInfo(staged).Length);
            }
            catch (Exception ex) when (WorkingDirectory.IsFileFailure(ex))
            {
                End(item, PageDownloadState.Failed, WebText.SaveFailed(ex.Message));
                return;
            }

            if (_save!.Downloads.Take(staged, item.Suggested, item.Url, out string error) is { } path)
            {
                item.Path = path;
                End(item, PageDownloadState.Saved, "");
                DiagnosticLog.Info(Category, $"{ToolRedaction.LogAddress(item.Url)}: saved {path}, {item.Received.ToString(CultureInfo.InvariantCulture)} bytes.");
            }
            else
            {
                End(item, PageDownloadState.Failed, WebText.SaveFailed(error));
            }
        }

        private static async Task StopAsync(DevToolsClient client, Item item, PageDownloadState state, string why, CancellationToken cancellationToken)
        {
            End(item, state, why);
            await CancelAsync(client, item.Guid, ToolRedaction.LogAddress(item.Url), cancellationToken).ConfigureAwait(false);
        }

        private static async Task CancelAsync(DevToolsClient client, string guid, string what, CancellationToken cancellationToken)
        {
            try
            {
                await client.SendAsync("Browser.cancelDownload", w => w.WriteString("guid", guid), null, cancellationToken).ConfigureAwait(false);
            }
            catch (DevToolsException ex)
            {
                DiagnosticLog.Debug(Category, $"{what}: {ex.Message}");   // over already: its file goes with the staging folder
            }
        }

        private static void End(Item item, PageDownloadState state, string why)
        {
            item.State = state;
            item.Why = why;
            item.Hold?.Dispose();
            item.Row?.End(state switch
            {
                PageDownloadState.Saved => DownloadState.Done,
                PageDownloadState.Canceled => DownloadState.Cancelled,
                _ => DownloadState.Failed,
            }, why);
            if (state is not (PageDownloadState.Saved or PageDownloadState.Refused))
            {
                DiagnosticLog.Info(Category, $"{ToolRedaction.LogAddress(item.Url)}: the page's download was not saved: {why}.");
            }
        }

        /// <summary>The run is over: whatever still ran is cut off.</summary>
        public void Finish(bool canceled)
        {
            foreach (var item in _all.Where(i => i.State == PageDownloadState.Running))
            {
                End(item, canceled ? PageDownloadState.Canceled : PageDownloadState.Failed, canceled ? WebText.SaveCanceled : WebText.SaveCutOff);
            }

            _over = true;
        }

        public IReadOnlyList<PageDownload> Results() => [.. _all.Select(i => new PageDownload(i.State == PageDownloadState.Saved ? System.IO.Path.GetFileName(i.Path) : i.Name, i.Url, i.State, i.Received, i.Path, i.Why))];

        public void Dispose()
        {
            if (!_over)
            {
                Finish(canceled: true);
            }

            _stage?.Dispose();
        }
    }
}
