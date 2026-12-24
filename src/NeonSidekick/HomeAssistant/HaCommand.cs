using System.Globalization;
using NeonSidekick.Llm.Tools;
using NeonSidekick.UI;

namespace NeonSidekick.HomeAssistant;

/// <summary>
/// What one <c>/ha</c> line came to: the lines to print, whether it failed (an error's line), and whether the screen shows them on
/// the info pane (<paramref name="Paned"/>: <c>states</c>, 2026-10-04); headless prints them either way.
/// </summary>
public sealed record HaCommandResult(IReadOnlyList<string> Lines, bool Failed, bool Paned = false)
{
    public static HaCommandResult Error(string line) => new([line], true);

    public static HaCommandResult Of(params string[] lines) => new(lines, false);
}

/// <summary>
/// <c>/ha</c> (2026-09-28, the user's call: a direct command beside the model's tools): the house driven without the model —
/// instant, and working with a weak model or none. The user's own hand, so <see cref="HaPolicy"/> never judges it. One engine
/// for the screen and headless; its argument list (<see cref="Complete"/>) reads the last snapshot and never the network.
/// <list type="bullet">
/// <item><c>/ha</c> — the server and the overview;</item>
/// <item><c>/ha on|off|toggle &lt;name&gt; [brightness%]</c> — lights by room or name, or any switchable entity;</item>
/// <item><c>/ha scene &lt;name&gt;</c>;</item>
/// <item><c>/ha tv on|off|mute|unmute|up|down|vol &lt;0-100&gt;|source &lt;name&gt;</c> — the only media player;</item>
/// <item><c>/ha states [filter]</c> — a domain (<c>scene</c>) or words of the name, or an id for its attributes;</item>
/// <item><c>/ha say &lt;sentence&gt;</c> — Assist;</item>
/// <item><c>/ha camera [&lt;name&gt;]</c> (2026-11-13, the user's ask: a still from any camera, not only the bar's chips) — the screen takes
/// it before <see cref="RunAsync"/> (<see cref="HaCameraCommand"/>); only headless reaches the <c>camera</c> case, which saves the still.</item>
/// </list>
/// </summary>
/// <summary>
/// How <c>/ha</c> asks before a change from the Web UI's page (later on 2026-10-14): <paramref name="Confirm"/> asks the question (true a yes;
/// false or null keeps it), and <paramref name="Safe"/> is <i>Home Assistant safe services</i> (null its defaults).
/// </summary>
public sealed record HaAsk(Func<string, CancellationToken, Task<bool?>> Confirm, IReadOnlyList<string>? Safe)
{
    /// <summary>Whether <paramref name="domain"/>.<paramref name="service"/> on <paramref name="what"/> may run: a read or a safe service at once, else the yes.</summary>
    public async Task<bool> AllowsAsync(string domain, string service, string what, CancellationToken cancellationToken)
    {
        if (HaPolicy.ReadServices.Contains(domain + "." + service) || HaPolicy.IsSafe(domain, service, Safe))
        {
            return true;
        }

        return await Confirm(HaText.ConfirmCall(domain, service, what), cancellationToken).ConfigureAwait(false) == true;
    }
}

public static class HaCommand
{
    /// <summary>The domains <c>/ha on|off|toggle</c> reaches; a light gets the light service, any other <c>homeassistant.*</c>.</summary>
    public static readonly IReadOnlyList<string> SwitchableDomains = ["light", "switch", "fan", "input_boolean", "media_player"];

    /// <summary>Runs one <c>/ha</c> line (<paramref name="args"/>, the text after the word).</summary>
    /// <param name="ask">
    /// A change from the Web UI's page asks first (later on 2026-10-14, the user's call: from the PC <c>/ha</c> acts unasked, the user's own
    /// hand at the keyboard): a service call that only reads (<see cref="HaPolicy.ReadServices"/>) or that <see cref="HaAsk.Safe"/> names runs,
    /// anything else waits for a yes. Null, nothing is asked.
    /// </param>
    /// <param name="camera">Headless's <c>/ha camera</c> (2026-11-13): where the still is kept and the chips' aliases; null, the verb is the usage error.</param>
    public static async Task<HaCommandResult> RunAsync(HaSession ha, string args, CancellationToken cancellationToken, HaAsk? ask = null, HaCameraOptions? camera = null)
    {
        ArgumentNullException.ThrowIfNull(ha);
        ArgumentNullException.ThrowIfNull(args);
        if (ha.Client() is not { } client)
        {
            return HaCommandResult.Error(HaText.NotConfigured);
        }

        var (verb, rest) = SplitVerb(args);
        switch (verb)
        {
            case "":
            {
                var config = await client.ConfigAsync(ha.Timeout, cancellationToken).ConfigureAwait(false);
                if (!config.Ok)
                {
                    return HaCommandResult.Error(config.Error!);
                }

                var (snapshot, error) = await ha.SnapshotAsync(cancellationToken, fresh: true).ConfigureAwait(false);
                if (snapshot is null)
                {
                    return HaCommandResult.Error(error!);
                }

                return new HaCommandResult([HaText.Server(client.BaseUrl, config.Body), .. HaText.Overview(snapshot)], false);
            }

            case "on":
            case "off":
            case "toggle":
                return await SwitchAsync(ha, ask, verb, rest, cancellationToken).ConfigureAwait(false);

            // Headless passes its options; the screen takes /ha camera first and passes none, so null is the usage (2026-11-14, the review's #26).
            case HaCameraCommand.Word:
                return camera is null ? HaCommandResult.Error(HaText.Usage) : await CameraAsync(ha, rest.Length == 0 ? null : rest, camera, cancellationToken).ConfigureAwait(false);

            case "scene":
            {
                if (rest.Length == 0)
                {
                    return HaCommandResult.Error(HaText.Usage);
                }

                var (snapshot, error) = await ha.SnapshotAsync(cancellationToken).ConfigureAwait(false);
                if (snapshot is null)
                {
                    return HaCommandResult.Error(error!);
                }

                var match = snapshot.Resolve(rest, ["scene"]);
                if (match.Error is not null)
                {
                    return HaCommandResult.Error(match.Error);
                }

                if (match.Entities.Count != 1)
                {
                    return HaCommandResult.Error(HaText.Ambiguous(rest, match.Entities.Take(HaSnapshot.MaxCandidates).ToList(), match.Entities.Count));
                }

                return await CallAsync(ha, ask, "scene", "turn_on", match.Entities, null, null, cancellationToken).ConfigureAwait(false);
            }

            case "tv":
                return await TvAsync(ha, ask, rest, cancellationToken).ConfigureAwait(false);

            case "states":
            {
                var (snapshot, error) = await ha.SnapshotAsync(cancellationToken, fresh: true).ConfigureAwait(false);
                if (snapshot is null)
                {
                    return HaCommandResult.Error(error!);
                }

                bool isDomain = rest.Length > 0 && !rest.Contains(' ', StringComparison.Ordinal) && snapshot.Of(rest.ToLowerInvariant()).Count > 0;
                string listing = HaStatesTool.List(snapshot, rest.Length == 0 || isDomain ? null : rest, isDomain ? rest : null, null);
                return new HaCommandResult(listing.Split('\n'), false, Paned: true);
            }

            case "say":
                if (rest.Length == 0)
                {
                    return HaCommandResult.Error(HaText.Usage);
                }

                if (ask is not null && !await ask.AllowsAsync("conversation", "process", rest, cancellationToken).ConfigureAwait(false))
                {
                    return HaCommandResult.Of(HaText.Kept);
                }

                string answer = await HaAssistTool.AskAsync(ha, rest, cancellationToken).ConfigureAwait(false);
                return answer.StartsWith("Error:", StringComparison.Ordinal) ? HaCommandResult.Error(answer) : HaCommandResult.Of(answer);

            default:
                return HaCommandResult.Error(HaText.Usage);
        }
    }

    /// <summary>
    /// Headless's <c>/ha camera [&lt;name&gt;]</c> (2026-11-13, the user's pick: save it and print the path): the camera resolved as the
    /// screen resolves it (a chip's alias first, <see cref="HaCameraOptions.AliasedId"/>), its still fetched, stripped and kept in
    /// <c>home-cameras</c> as <c>ha_camera</c> keeps it (<see cref="HaCamera.FetchAndSaveAsync"/>), and the screen's notice printed with the
    /// picture's full path, so a script opens it from anywhere. A still that didn't come, or one the folder refused (said as a failure, the
    /// review of 2026-11-13: headless shows no picture), is the error.
    /// </summary>
    private static async Task<HaCommandResult> CameraAsync(HaSession ha, string? target, HaCameraOptions options, CancellationToken cancellationToken)
    {
        var (camera, refused) = await HaCameraTool.ResolveAsync(ha, target, HaText.NotACameraCommand, cancellationToken, options.AliasedId?.Invoke(target)).ConfigureAwait(false);
        if (camera is null)
        {
            return HaCommandResult.Error(refused ?? HaText.Usage);
        }

        var (save, failed) = await HaCamera.FetchAndSaveAsync(ha, options.Images, camera.Id, ha.Time.LocalTimeZone, cancellationToken).ConfigureAwait(false);
        if (save is null)
        {
            return HaCommandResult.Error(failed ?? HaText.Usage);
        }

        return save.Saved is not null
            ? HaCommandResult.Of(HomeBarText.CameraShown(camera.Name, save.Image.Path, null))
            : HaCommandResult.Error(HomeBarText.Failed(camera.Name, save.Error ?? ""));
    }

    /// <summary>
    /// <c>/ha</c>'s text split into its verb, lowercased, and the trimmed words after it (2026-11-13, the review: <see cref="RunAsync"/>,
    /// <see cref="HaStillsCommand.TryParse"/> and <see cref="HaCameraCommand.TryParse"/> each split it their own way). The words part at the
    /// first space, as they always have. Pure.
    /// </summary>
    public static (string Verb, string Words) SplitVerb(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string text = args.Trim();
        int space = text.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? (text.ToLowerInvariant(), "") : (text[..space].ToLowerInvariant(), text[(space + 1)..].Trim());
    }

    /// <summary>
    /// <c>on|off|toggle &lt;name&gt; [n%]</c>: a trailing number (with or without %) is the brightness, on only — unless the whole
    /// text names something (2026-10-02, the user's report: <c>/ha toggle Den Piano 1</c> read the 1 as a brightness and asked
    /// which of Den Piano 1 and 2; the quoted name worked only because <c>1"</c> is no number). The whole text is tried first
    /// and the split only when it names nothing, so <c>on den 40</c> is still the den at 40% and a miss reports the split's target.
    /// </summary>
    private static async Task<HaCommandResult> SwitchAsync(HaSession ha, HaAsk? ask, string verb, string rest, CancellationToken cancellationToken)
    {
        var (target, brightness) = SplitBrightness(rest);
        if (target.Length == 0)
        {
            return HaCommandResult.Error(HaText.Usage);
        }

        var (snapshot, error) = await ha.SnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return HaCommandResult.Error(error!);
        }

        HaMatch? whole = brightness is null ? null : ResolveSwitchable(snapshot, rest.Trim());
        if (whole is { Error: null })
        {
            brightness = null;
        }

        var match = whole is { Error: null } ? whole : ResolveSwitchable(snapshot, target);
        if (match.Error is not null)
        {
            return HaCommandResult.Error(match.Error);
        }

        string service = verb switch { "on" => "turn_on", "off" => "turn_off", _ => "toggle" };
        bool lights = match.Entities.All(e => e.Domain == "light");
        int? level = verb == "on" && lights ? brightness : null;
        string? data = level is { } b ? HaLightsTool.Data(b, null, null, null) : null;
        return await CallAsync(ha, ask, lights ? "light" : "homeassistant", service, match.Entities, data, level is { } l ? l.ToString(CultureInfo.InvariantCulture) + "%" : null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A light by <paramref name="target"/>, else any switchable entity (a switch, a fan, the TV); a miss is the light's error.</summary>
    private static HaMatch ResolveSwitchable(HaSnapshot snapshot, string target)
    {
        var match = snapshot.Resolve(target, ["light"]);
        if (match.Error is null)
        {
            return match;
        }

        var other = snapshot.Resolve(target, SwitchableDomains);
        return other.Error is null ? other : match;
    }

    /// <summary>
    /// A target and its trailing brightness — <c>den 40%</c>, <c>den 40</c> — the number 0 to 100. Pure: a name that ends in a
    /// number (<c>Den Piano 1</c>) splits too, and <see cref="SwitchAsync"/> tries the whole text first (2026-10-02).
    /// </summary>
    public static (string Target, int? Brightness) SplitBrightness(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = text.Trim();
        int space = trimmed.LastIndexOf(' ');
        if (space > 0 && int.TryParse(trimmed[(space + 1)..].TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out int level) && level is >= 0 and <= 100)
        {
            return (trimmed[..space].Trim(), level);
        }

        return (trimmed, null);
    }

    /// <summary><c>tv …</c>: the only media player (or the ambiguity), one action.</summary>
    private static async Task<HaCommandResult> TvAsync(HaSession ha, HaAsk? ask, string rest, CancellationToken cancellationToken)
    {
        string action = rest.Split(' ', 2)[0].ToLowerInvariant();
        string value = rest.Length > action.Length ? rest[action.Length..].Trim() : "";
        var (snapshot, error) = await ha.SnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return HaCommandResult.Error(error!);
        }

        var (player, refused) = HaMediaTool.Player(snapshot, null);
        if (player is null)
        {
            return HaCommandResult.Error(refused!);
        }

        switch (action)
        {
            case "on":
            case "off":
                return await CallAsync(ha, ask, "media_player", action == "on" ? "turn_on" : "turn_off", [player], null, null, cancellationToken).ConfigureAwait(false);
            case "mute":
            case "unmute":
                bool mute = action == "mute";
                return await CallAsync(ha, ask, "media_player", "volume_mute", [player], HaJson.Object(w => w.WriteBoolean("is_volume_muted", mute)), mute ? "muted" : "unmuted", cancellationToken).ConfigureAwait(false);
            case "up":
            case "down":
                return await CallAsync(ha, ask, "media_player", action == "up" ? "volume_up" : "volume_down", [player], null, null, cancellationToken).ConfigureAwait(false);
            case "vol":
            case "volume":
                if (!int.TryParse(value.TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out int level) || level > 100)
                {
                    return HaCommandResult.Error(HaText.Usage);
                }

                return await CallAsync(ha, ask, "media_player", "volume_set", [player], HaJson.Object(w => w.WriteNumber("volume_level", Math.Round(level / 100.0, 2))), "volume " + level.ToString(CultureInfo.InvariantCulture) + "%", cancellationToken).ConfigureAwait(false);
            case "source":
                var sources = HaJson.Strings(player.Attributes, "source_list");
                if (value.Length == 0 || HaMediaTool.MatchSource(sources, value) is not { } source)
                {
                    return HaCommandResult.Error(HaText.BadChoice("source", value, sources.Count == 0 ? ["(the player lists none)"] : sources));
                }

                return await CallAsync(ha, ask, "media_player", "select_source", [player], HaJson.Object(w => w.WriteString("source", source)), "source " + source, cancellationToken).ConfigureAwait(false);
            default:
                return HaCommandResult.Error(HaText.Usage);
        }
    }

    private static async Task<HaCommandResult> CallAsync(HaSession ha, HaAsk? ask, string domain, string service, IReadOnlyList<HaEntity> targets, string? data, string? detail, CancellationToken cancellationToken)
    {
        if (ask is not null && !await ask.AllowsAsync(domain, service, string.Join(", ", targets.Select(t => t.Name)), cancellationToken).ConfigureAwait(false))
        {
            return HaCommandResult.Of(HaText.Kept);
        }

        var reply = await ha.CallAsync(domain, service, targets.Select(t => t.Id).ToList(), data, cancellationToken).ConfigureAwait(false);
        return reply.Ok ? HaCommandResult.Of(HaText.Done(domain, service, targets, detail)) : HaCommandResult.Error(reply.Error!);
    }

    /// <summary>
    /// <c>/ha</c>'s argument list over <paramref name="snapshot"/> (the last one read; null = the verbs alone): the verbs; after
    /// <c>on</c>/<c>off</c>/<c>toggle</c> the rooms and the switchable names; after <c>scene</c> the scenes; after <c>tv</c> its
    /// actions and after <c>tv source</c> the player's sources. Each item is the whole argument, as <c>/comfy edit</c>'s are. Pure.
    /// Since 2026-10-27: <c>stills</c> and, after it, its three words with or without a snapshot; after <c>states</c> the snapshot's domains,
    /// then its entity ids. Since 2026-11-13: <c>camera</c> and, after it, the camera chips' aliases (<paramref name="cameraAliases"/>, those
    /// whose camera the snapshot has, first: Enter resolves an alias first, and <c>DistinctBy</c> keeps the first of equal texts), then the
    /// cameras, then their rooms. <paramref name="pcOnly"/> false (the Web UI's page, which refuses <c>/ha stills</c> and <c>/ha camera</c>)
    /// offers neither.
    /// </summary>
    public static IReadOnlyList<CompletionItem> Complete(HaSnapshot? snapshot, string argText, bool pcOnly = true, IReadOnlyList<(string Alias, string EntityId)>? cameraAliases = null)
    {
        ArgumentNullException.ThrowIfNull(argText);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            var verbs = pcOnly ? HaText.Verbs : HaText.Verbs.Where(v => v is not (HaStillsCommand.Word or HaCameraCommand.Word));
            return MentionCompleter.Matches(verbs.Select(v => new CompletionItem(v, HaText.VerbNote(v))).ToList(), argText);
        }

        string verb = argText[..space].ToLowerInvariant();
        string head = argText[..(space + 1)];
        if (verb == HaStillsCommand.Word)
        {
            return pcOnly && argText.IndexOf(' ', space + 1) < 0
                ? MentionCompleter.Matches(HaStillsCommand.Words.Select(w => new CompletionItem(head + w.Text, w.Note)).ToList(), argText)
                : [];
        }

        if (verb == HaCameraCommand.Word && !pcOnly)
        {
            return [];
        }

        if (snapshot is null)
        {
            return verb == "tv" ? MentionCompleter.Matches(HaText.TvActions.Select(a => new CompletionItem(head + a, "")).ToList(), argText) : [];
        }

        IEnumerable<CompletionItem> items = verb switch
        {
            "on" or "off" or "toggle" => TargetItems(snapshot, argText, head),
            "scene" => snapshot.Of("scene").Select(e => new CompletionItem(head + e.Name, e.Area ?? "scene")),
            "tv" => TvItems(snapshot, argText, head),
            "states" => StatesItems(snapshot).Select(i => i with { Text = head + i.Text }),
            HaCameraCommand.Word => CameraItems(snapshot, head, cameraAliases),
            _ => [],
        };
        return MentionCompleter.Matches(items.DistinctBy(i => i.Text, StringComparer.OrdinalIgnoreCase).ToList(), argText);
    }

    /// <summary>
    /// <c>/ha on|off|toggle</c>'s targets (2026-12-23, the completion review): the target being typed, the last after a comma or " and "
    /// (<see cref="HaSnapshot.SplitTargets"/>'s rule, #40), less those already named; <c>all</c> and <c>everything</c> as the first (#25); the rooms
    /// and the switchable names. A name that would split as two (a comma, " and ") or that another switchable shares is written as its entity id,
    /// the name in the note (#11, the user's call), and a room so named as its area id, which the resolve reads with <c>_</c> as a blank. A room
    /// that shares an entity's name isn't offered: that name reaches the entity first.
    /// </summary>
    private static IEnumerable<CompletionItem> TargetItems(HaSnapshot snapshot, string argText, string head)
    {
        string rest = argText[head.Length..];
        int comma = rest.LastIndexOf(',');
        int and = rest.LastIndexOf(" and ", StringComparison.OrdinalIgnoreCase);
        int start = Math.Max(comma < 0 ? 0 : comma + 1, and < 0 ? 0 : and + " and ".Length);
        int cut = comma > and ? comma : and;   // where the last separator starts: the targets named are before it
        while (start < rest.Length && rest[start] == ' ')
        {
            start++;
        }

        string lead = head + rest[..start];
        // No separator, nothing named (the review series' #1): the blanks alone moved start past 0, and a slice to -1 threw on the line's own key.
        var named = cut < 0 ? [] : HaSnapshot.SplitTargets(rest[..cut]).Select(HaSnapshot.Normalize).ToHashSet(StringComparer.Ordinal);
        var switchable = snapshot.Entities.Where(e => SwitchableDomains.Contains(e.Domain, StringComparer.Ordinal)).ToList();
        var shared = switchable.GroupBy(e => HaSnapshot.Normalize(e.Name), StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var entityNames = switchable.Select(e => HaSnapshot.Normalize(e.Name)).ToHashSet(StringComparer.Ordinal);
        bool Splits(string name) => !(HaSnapshot.SplitTargets(name) is [var whole] && string.Equals(whole, name.Trim(), StringComparison.Ordinal));
        bool Named(string target) => named.Contains(HaSnapshot.Normalize(target));

        var items = new List<CompletionItem>();
        if (cut < 0)
        {
            items.Add(new(lead + HaText.AllWord, HaText.AllTargetsNote));
            items.Add(new(lead + HaText.EverythingWord, HaText.AllTargetsNote));
        }

        foreach (var area in snapshot.Areas.Where(a => !entityNames.Contains(HaSnapshot.Normalize(a.Name))))
        {
            bool byId = Splits(area.Name);
            string target = byId ? area.Id : area.Name;
            if (!Named(target) && !Named(area.Name))
            {
                items.Add(new(lead + target, byId ? area.Name + " · room" : "room"));
            }
        }

        foreach (var entity in switchable.Where(e => !e.Unavailable))
        {
            bool byId = Splits(entity.Name) || shared.Contains(HaSnapshot.Normalize(entity.Name));
            string target = byId ? entity.Id : entity.Name;
            if (!Named(target))
            {
                items.Add(new(lead + target, (byId ? entity.Name + " · " : "") + entity.Domain + " · " + entity.State));
            }
        }

        return items;
    }

    /// <summary>
    /// <c>/ha states</c>' items, the domains then the entity ids, built once per snapshot (2026-10-27, the review: a home of thousands of
    /// entities sorted its domains again on every key). The snapshot is immutable, so the list stays right for as long as it lives.
    /// </summary>
    private static IReadOnlyList<CompletionItem> StatesItems(HaSnapshot snapshot) =>
        StatesCache.GetValue(snapshot, s => s.Entities.Select(e => e.Domain).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(d => new CompletionItem(d, HaText.DomainNote))
            .Concat(s.Entities.Select(e => new CompletionItem(e.Id, e.Name))).ToList());

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HaSnapshot, IReadOnlyList<CompletionItem>> StatesCache = new();

    /// <summary>
    /// <c>/ha camera</c>'s items (2026-11-13): each chip alias whose camera the snapshot has, noted with the camera's name; then the cameras,
    /// noted with their room and "unavailable" where they are; then the rooms that hold a camera. Since the review of 2026-11-13: an alias
    /// shared by several cameras isn't offered (<c>HomeBarItems.AliasedCamera</c> takes none of them), an alias's note says "unavailable"
    /// too, and a camera whose name the resolve would split as two (a comma, " and ", <see cref="HaSnapshot.SplitTargets"/>) is offered by
    /// its entity id.
    /// </summary>
    private static IEnumerable<CompletionItem> CameraItems(HaSnapshot snapshot, string head, IReadOnlyList<(string Alias, string EntityId)>? aliases)
    {
        var cameras = snapshot.Of(HaCameraTool.Domain);
        var byId = cameras.DistinctBy(c => c.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var aliased = (aliases ?? []).GroupBy(a => a.Alias, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(a => a.EntityId).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            .Select(g => (Alias: g.Key, Camera: byId.GetValueOrDefault(g.First().EntityId)))
            .Where(a => a.Camera is not null)
            .Select(a => new CompletionItem(head + a.Alias, HaText.CameraAliasNote(a.Camera!)));
        var named = cameras.Select(c => HaSnapshot.SplitTargets(c.Name) is [var whole] && string.Equals(whole, c.Name.Trim(), StringComparison.Ordinal)
            ? new CompletionItem(head + c.Name, HaText.CameraItemNote(c))
            : new CompletionItem(head + c.Id, c.Name + " · " + HaText.CameraItemNote(c)));
        var rooms = cameras.Select(c => c.Area).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Select(a => new CompletionItem(head + a, "room"));
        return aliased.Concat(named).Concat(rooms);
    }

    private static IEnumerable<CompletionItem> TvItems(HaSnapshot snapshot, string argText, string head)
    {
        string sourceHead = head + "source ";
        if (argText.StartsWith(sourceHead, StringComparison.OrdinalIgnoreCase) && snapshot.Of("media_player") is [var player])
        {
            return HaJson.Strings(player.Attributes, "source_list").Select(s => new CompletionItem(sourceHead + s, "source"));
        }

        return HaText.TvActions.Select(a => new CompletionItem(head + a, ""));
    }

}
