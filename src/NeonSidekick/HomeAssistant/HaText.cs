using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NeonSidekick.Files;

namespace NeonSidekick.HomeAssistant;

/// <summary>
/// The Home Assistant words (2026-09-28): the tools' results and failures, the overview and state lines, the history,
/// the confirm question, the transcript's note and the <c>/ha</c> lines. Every failure starts <c>Error:</c>; a result's
/// first line is its header, which is the transcript's note (<see cref="Note"/>). Pure; pinned by tests.
/// </summary>
public static partial class HaText
{
    /// <summary>A change from the Web UI's page the user said no to (later on 2026-10-14).</summary>
    public const string Kept = "(kept)";

    /// <summary>The question before a change from the Web UI's page (later on 2026-10-14): the service and what it acts on.</summary>
    public static string ConfirmCall(string domain, string service, string what) =>
        "Call " + domain + "." + service + (what.Length > 0 ? " on " + what : "") + "?";

    /// <summary>The log category.</summary>
    public const string Category = "HomeAssistant";

    // ─── failures ───────────────────────────────────────────────────────────────

    /// <summary>No URL or no readable token. Pinned.</summary>
    public const string NotConfigured = "Error: Home Assistant is not set up; set HomeAssistant › URL and HomeAssistant › API key on the Home Assistant tab of /tools";

    /// <summary>A 401: the token was refused. Pinned.</summary>
    public const string Unauthorized = "Error: Home Assistant refused the access token (401); make a new long-lived access token in your Home Assistant profile (Security) and set it on the Home Assistant tab of /tools";

    /// <summary>A target that is empty once the filler is gone. Pinned.</summary>
    public const string NoTarget = "Error: say which device, room or scene (a name from ha_states, or an entity id)";

    /// <summary><c>data</c> that is not a JSON object. Pinned.</summary>
    public const string BadData = "Error: \"data\" must be a JSON object, such as {\"brightness_pct\": 40}";

    /// <summary>The policy is <c>off</c>. Pinned.</summary>
    public const string PolicyOff = "Error: HomeAssistant › Action policy is off, so the model may only read states; the user can switch things with /ha";

    /// <summary>The user said no on the pane. Pinned.</summary>
    public const string Declined = "Error: the user declined this Home Assistant action; do not retry it unless they ask";

    /// <summary>The call needed the user's yes and nothing could ask (headless, no pane). Pinned.</summary>
    public const string NotAsked = "Error: this Home Assistant action needs the user's yes and nobody could be asked; the user can run it with /ha, or allow it with HomeAssistant › Action policy";

    /// <summary>No answer in time.</summary>
    public static string NoAnswer(string timeout) => $"Error: Home Assistant did not answer within {timeout}";

    /// <summary>The server could not be reached.</summary>
    public static string Unreachable(string baseUrl, string detail) => $"Error: cannot reach Home Assistant at {baseUrl}: {detail.Trim()}";

    // ─── /ha's argument list and /ha stills (moved here 2026-10-27, the review: they were inline in HaCommand and HaStillsCommand) ──

    /// <summary><c>/ha on|off|toggle</c>'s two words for every one of them (2026-12-23, the completion review's #25), as the resolve reads them.</summary>
    public const string AllWord = "all";
    public const string EverythingWord = "everything";

    /// <summary>Their note on the argument list. Pinned.</summary>
    public const string AllTargetsNote = "every one it can switch that is on hand";

    /// <summary>A <c>/ha</c> verb's note in the argument list; empty for one with none.</summary>
    public static string VerbNote(string verb) => verb switch
    {
        "on" => "turn a room or a light on, optionally at a brightness",
        "off" => "turn a room or a light off",
        "toggle" => "toggle a room or a light",
        "scene" => "activate a scene",
        "tv" => "the TV: on, off, mute, volume, source",
        "states" => "list entities, by domain or name",
        "say" => "hand a sentence to Assist",
        HaCameraCommand.Word => "show a camera's still",
        HaStillsCommand.Word => "open or empty the camera stills' folder",
        _ => "",
    };

    /// <summary>A domain's note after <c>/ha states </c>.</summary>
    public const string DomainNote = "domain";

    /// <summary><c>/ha stills</c>' word notes.</summary>
    public const string StillsBrowseNote = "the camera stills in a pane: a list with a preview";
    public const string StillsViewNote = "open the picture viewer on the camera stills' folder";
    public const string StillsThumbsNote = "open the camera stills' folder as thumbnails";
    public const string StillsPurgeNote = "delete every camera still saved there";

    /// <summary>The camera stills' fixed folder, as a picture-folder setting's refusal names it (2026-11-28, #60).</summary>
    public const string StillsFolderOwner = "the Home Assistant camera stills (" + HaCamera.FolderName + ")";

    /// <summary>Bare <c>/ha stills</c>, or a word it does not know. Pinned.</summary>
    public const string StillsUsage = "Usage: /ha stills browse|view|thumbs|purge";

    /// <summary><c>/ha stills</c>' refusal headless. Pinned.</summary>
    public const string StillsNeedsScreen = "/ha stills needs the screen: its windows and the purge's question are the interactive app's.";

    /// <summary><see cref="Unreachable"/>'s detail for a request whose client was replaced under it (2026-10-27, the review).</summary>
    public const string ClientReplaced = "the connection was replaced: the URL or token changed";

    /// <summary>A non-2xx answer other than a 401: the status, the endpoint and the server's own words, cut short.</summary>
    public static string HttpError(int status, string endpoint, string body)
    {
        string said = Clip(Single(ServerMessage(body)), 300);
        return $"Error: Home Assistant answered {status.ToString(CultureInfo.InvariantCulture)} to {endpoint}" + (said.Length > 0 ? ": " + said : "");
    }

    /// <summary>An answer that could not be read.</summary>
    public static string BadAnswer(string endpoint) => $"Error: Home Assistant's answer to {endpoint} could not be read";

    /// <summary>A target that matched nothing, with what is near.</summary>
    public static string NotFound(string target, IReadOnlyList<string> domains, IReadOnlyList<HaEntity> near)
    {
        ArgumentNullException.ThrowIfNull(target);
        string among = domains.Count == 0 ? "" : " among " + string.Join(", ", domains);
        string tail = near.Count == 0 ? "" : "; some that exist: " + string.Join(", ", near.Select(Label));
        return $"Error: nothing named '{target.Trim()}'{among}" + tail;
    }

    /// <summary>A target that matched several with nothing to choose between them.</summary>
    /// <remarks>
    /// The target is the model's own word, echoed (<see cref="Llm.Tools.ArgumentText.Echo"/>); with <paramref name="fenced"/> (2026-11-16, the
    /// web-tools review's #184) each candidate's name and id are fenced, the note last, so the user's view drops the marks. <c>/ha</c> passes
    /// false.
    /// </remarks>
    public static string Ambiguous(string target, IReadOnlyList<HaEntity> shown, int total, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(shown);
        string more = total > shown.Count ? $" (and {(total - shown.Count).ToString(CultureInfo.InvariantCulture)} more)" : "";
        string answer = $"Error: '{Llm.Tools.ArgumentText.Echo(target.Trim())}' could be {total.ToString(CultureInfo.InvariantCulture)} things; name one: "
            + string.Join(", ", shown.Select(e => fenced ? $"{Outside(e.Name, true)} ({Outside(e.Id, true)})" : Label(e))) + more;
        return fenced ? Llm.Tools.UntrustedText.WithNote(answer) : answer;
    }

    /// <summary>
    /// An argument outside what the tool takes: <paramref name="choices"/> names what it does, fenced with <paramref name="fenced"/> (2026-11-16,
    /// the web-tools review's #184: a player's sources are its own words), the note last. The given value is the model's, echoed.
    /// </summary>
    public static string BadChoice(string argument, string given, IEnumerable<string> choices, bool fenced = false)
    {
        string answer = $"Error: '{Llm.Tools.ArgumentText.Echo(given.Trim())}' is not a valid {argument}; use one of: "
            + string.Join(", ", fenced ? choices.Select(c => Outside(c, true)) : choices);
        return fenced ? Llm.Tools.UntrustedText.WithNote(answer) : answer;
    }

    /// <summary>A number argument out of its range.</summary>
    public static string OutOfRange(string argument, string given, int min, int max) =>
        $"Error: '{given.Trim()}' is not a whole number from {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)} for '{argument}'";

    /// <summary>A required argument left out.</summary>
    public static string Missing(string argument) => $"Error: give \"{argument}\"";

    /// <summary>No entity of a domain the tool needs (no media player, no to-do list).</summary>
    public static string NoneOf(string what) => $"Error: Home Assistant has no {what}";

    // ─── camera stills (2026-10-27, HaClient.CameraAsync and HaCamera) ──────────

    /// <summary>A still's 503: the camera is switched off in Home Assistant.</summary>
    public const string CameraOff = "Error: the camera is off in Home Assistant (503); switch it on there first";

    /// <summary>
    /// A still's 500: the integration made no picture. Step 0 on the user's Ring cameras (2026-10-27): a camera with a recent
    /// recording gave one with no Ring Protect plan, the one whose last recording was a month old gave this.
    /// </summary>
    public const string CameraNoPicture = "Error: Home Assistant could not make a picture from this camera (500); some cameras, Ring's among them, make one only from a recent recording";

    /// <summary>A still's 404: no such camera entity.</summary>
    public const string NoSuchCamera = "Error: Home Assistant has no such camera (404)";

    /// <summary>A still's answer that is no <c>image/*</c>: a proxy's sign-in page, say.</summary>
    public static string NotAPicture(string mediaType) =>
        $"Error: Home Assistant answered with {(string.IsNullOrWhiteSpace(mediaType) ? "no type" : Clip(Single(mediaType), 60))}, not a picture";

    /// <summary>A still over <see cref="HaCamera.MaxBytes"/>.</summary>
    public static readonly string PictureTooLarge =
        $"Error: the camera's picture is over {(HaCamera.MaxBytes / 1_000_000).ToString(CultureInfo.InvariantCulture)} MB";

    /// <summary>A still that came but could not be decoded, or no codecs to decode it with.</summary>
    public static string PictureUnreadable(Files.ImageLoadFailure failure) => failure switch
    {
        Files.ImageLoadFailure.TooLarge => $"Error: the camera's picture is over {(Files.ImageFile.MaxPixels / 1_000_000).ToString(CultureInfo.InvariantCulture)} megapixels",
        Files.ImageLoadFailure.Unsupported => "Error: pictures can't be read on this computer",
        _ => "Error: the camera's picture could not be read",
    };

    /// <summary>A still the images folder refused (the <c>Error:</c> sentence after it): the still is used anyway, with no file.</summary>
    public static string CameraNotSaved(string error) => "The picture could not be saved: " + error;

    /// <summary><c>ha_camera</c>'s target an entity id of another domain (a light, a sensor).</summary>
    public static string NotACamera(HaEntity entity) => $"Error: {Label(entity)} is not a camera; ha_camera takes a camera entity";

    /// <summary>A camera's note after <c>/ha camera </c> (2026-11-13): its room, and "unavailable" where Home Assistant says so.</summary>
    public static string CameraItemNote(HaEntity camera) => (camera.Area ?? "camera") + (camera.Unavailable ? " · unavailable" : "");

    /// <summary>A chip alias's note after <c>/ha camera </c> (2026-11-13, the review): the camera it opens, and "unavailable" where Home Assistant says so.</summary>
    public static string CameraAliasNote(HaEntity camera) => camera.Name + (camera.Unavailable ? " · unavailable" : "");

    /// <summary><c>/ha camera</c>'s name an entity id of another domain (2026-11-13): <see cref="NotACamera"/> in the command's words.</summary>
    public static string NotACameraCommand(HaEntity entity) => $"Error: {Label(entity)} is not a camera; /ha camera takes a camera's name, entity id, room or chip name";

    /// <summary>A camera Home Assistant reports <c>unavailable</c> or <c>unknown</c>, refused before any fetch: the state as Home Assistant gives it.</summary>
    public static string CameraUnavailable(string name, string state) =>
        $"Error: {name} is {HomeBarText.StateWord(state)} in Home Assistant, so it has no picture";

    /// <summary>
    /// The caveat every <c>ha_camera</c> result carries (2026-10-27, step 0: the user's Ring stills were frames of the latest recording, not
    /// live), so the model never takes a still for what is there now. Pinned.
    /// </summary>
    public const string SnapshotNote = "Some cameras send their latest recording's picture rather than a live frame.";

    /// <summary>Why <c>ha_camera</c> isn't offered where no picture can be decoded (any OS's words, never "needs Windows"). Pinned.</summary>
    public const string NoPictureSupportReason = "pictures can't be read on this computer";

    /// <summary>The recording a still came from, in <paramref name="zone"/>'s time with its date, since a recording can be weeks old.</summary>
    public static string CameraRecorded(DateTimeOffset when, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return "From the latest recording, at " + TimeZoneInfo.ConvertTime(when, zone).ToString("ddd yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ".";
    }

    /// <summary>
    /// <c>ha_camera</c>'s result (<see cref="Camera.CameraText.Taken"/>'s shape): the camera, the size sent and the saved file on the first
    /// line, which is the transcript's note — or, for a save refused, why, the picture going anyway — then the recording's time when one
    /// was found (<paramref name="recorded"/>, <see cref="CameraRecorded"/>), <see cref="SnapshotNote"/>, and where the picture is.
    /// </summary>
    public static string CameraTaken(HaEntity camera, HaCameraSave save, string? recorded)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(save);
        string head = $"{Label(camera)}: a still ({save.Image.Width.ToString(CultureInfo.InvariantCulture)}x{save.Image.Height.ToString(CultureInfo.InvariantCulture)})";
        var sb = new StringBuilder(save.Saved is { } saved ? head + ", saved as " + saved : head + ". " + save.Error);
        if (recorded is not null)
        {
            sb.Append('\n').Append(recorded);
        }

        return sb.Append('\n').Append(SnapshotNote).Append("\nThe picture is in the next message.").ToString();
    }

    // ─── the confirm pane ───────────────────────────────────────────────────────

    /// <summary>
    /// The question on the pane before an asked call: the service, then on its second line (the pane's caption, which grows with the room)
    /// every entity it acts on and its data, as <see cref="HaJson.Shown"/> writes it (2026-10-20, the code review: the data was cut at 120
    /// characters with its lines joined, and the names after six were a count, so a yes could pass a call the user never saw; E3's flaw in
    /// <c>ha_call_service</c>). <paramref name="target"/> is <see cref="AllNames"/>; <see cref="DataUnshowable"/> refuses data that can't be
    /// shown whole first. Pinned.
    /// </summary>
    public static string ConfirmQuestion(string domain, string service, string target, string? data)
    {
        ArgumentNullException.ThrowIfNull(target);
        string on = target.Length > 0 ? "on " + target : "";
        string with = string.IsNullOrWhiteSpace(data) ? "" : "with " + data;
        string detail = string.Join(' ', new[] { on, with }.Where(part => part.Length > 0));
        string question = $"Let the model run {domain}.{service} in Home Assistant?";
        return detail.Length == 0 ? question : question + "\n" + detail;
    }

    /// <summary>The longest data an asked service call shows (2026-10-20): past it the call is refused before the question, never cut.</summary>
    public const int ConfirmDataMaxChars = 400;

    /// <summary>
    /// Why an asked call's data (<see cref="HaJson.Shown"/>'s text) can't be shown whole, or null (2026-10-20, the code review): past
    /// <see cref="ConfirmDataMaxChars"/>, or holding a character that can hide or reorder words on the pane (<see cref="HidesText"/>). Pinned.
    /// </summary>
    public static string? DataUnshowable(string shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (shown.Length > ConfirmDataMaxChars)
        {
            return $"Error: that call's data is {shown.Length.ToString(CultureInfo.InvariantCulture)} characters; the user is asked about data of at most {ConfirmDataMaxChars.ToString(CultureInfo.InvariantCulture)}, shown whole. Send less data, or split the call.";
        }

        return HidesText(shown)
            ? "Error: that call's data holds a line break, a tab or an invisible character, which the user's question can't show as it is. Send plain data."
            : null;
    }

    /// <summary>Every entity's name, joined, for the confirm question (2026-10-20): <see cref="Names"/> cuts a long list to a count, which a yes must never pass.</summary>
    public static string AllNames(IReadOnlyList<HaEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        return string.Join(", ", entities.Select(e => e.Name));
    }

    /// <summary>
    /// The question on the pane before an asked <c>ha_assist</c>: the sentence Assist would act on, exactly as it is sent (2026-10-20, the code
    /// review: it was cut at 200 characters and its lines joined, so a yes could pass words the user never saw). The sentence is the
    /// question's second line, the pane's caption, which grows with the room (the title row is cut at its width); <see cref="AssistUnshowable"/>
    /// refuses one that can't be shown whole first. Pinned.
    /// </summary>
    public static string AssistQuestion(string text) =>
        $"Let the model tell Home Assistant's Assist this?\n\"{text}\"";

    /// <summary>The longest sentence <c>ha_assist</c> asks the user about (2026-10-20): a pane's caption shows it whole.</summary>
    public const int AssistMaxChars = 200;

    /// <summary>
    /// Why an asked <c>ha_assist</c> sentence can't be shown whole, or null (2026-10-20, the code review): past <see cref="AssistMaxChars"/>,
    /// or with a line break, a tab or another control character, or a format character (a bidirectional override, a zero-width space), any of
    /// which can hide or reorder words on the pane. Refused before the question, so the yes is always to the whole sentence. Pinned.
    /// </summary>
    public static string? AssistUnshowable(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > AssistMaxChars)
        {
            return $"Error: that sentence is {text.Length.ToString(CultureInfo.InvariantCulture)} characters; the user is asked about one of at most {AssistMaxChars.ToString(CultureInfo.InvariantCulture)}, shown whole. Send one short plain sentence.";
        }

        return HidesText(text)
            ? "Error: that sentence holds a line break, a tab or an invisible character, which the user's question can't show as it is. Send one short plain sentence on one line."
            : null;
    }

    /// <summary>
    /// Whether <paramref name="text"/> holds a character that can hide or reorder words on a question's pane (2026-10-20, shared by
    /// <see cref="AssistUnshowable"/> and <see cref="DataUnshowable"/>): a line break, a tab or another control, a format character (a
    /// bidirectional override, a zero-width space), a line or paragraph separator, or a lone surrogate.
    /// </summary>
    private static bool HidesText(string text)
    {
        // By rune, not by char: a tag character (U+E0020–E007F, invisible, spelling ASCII to a model) is a surrogate pair, each half of
        // which reads as Surrogate; an unpaired half comes back as U+FFFD and is refused too. U+2028/U+2029 break the line as \n does.
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || rune == Rune.ReplacementChar)
            {
                return true;
            }
        }

        return false;
    }

    // ─── results ────────────────────────────────────────────────────────────────

    /// <summary>The transcript's one-line note for a result: its first line.</summary>
    public static string Note(string result)
    {
        ArgumentNullException.ThrowIfNull(result);
        int newline = result.IndexOf('\n', StringComparison.Ordinal);
        return newline < 0 ? result : result[..newline];
    }

    /// <summary>A service call done: <c>light.turn_off → Den, Kitchen</c>, with what was set.</summary>
    public static string Done(string domain, string service, IReadOnlyList<HaEntity> targets, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        string on = targets.Count == 0 ? "" : " → " + Names(targets);
        string with = string.IsNullOrWhiteSpace(detail) ? "" : " · " + detail.Trim();
        return $"{domain}.{service}{on}{with}";
    }

    /// <summary>A light call's settings in words: <c>40% · 2700 K · red · over 2 s</c>; empty for none.</summary>
    public static string LightDetail(int? brightness, string? color, int? kelvin, double? transition)
    {
        var parts = new List<string>(4);
        if (brightness is { } b)
        {
            parts.Add(b.ToString(CultureInfo.InvariantCulture) + "%");
        }

        if (kelvin is { } k)
        {
            parts.Add(k.ToString(CultureInfo.InvariantCulture) + " K");
        }

        if (!string.IsNullOrWhiteSpace(color))
        {
            parts.Add(color.Trim());
        }

        if (transition is { } t)
        {
            parts.Add("over " + t.ToString("0.#", CultureInfo.InvariantCulture) + " s");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The names of entities, joined; a long list cut with a count.</summary>
    public static string Names(IReadOnlyList<HaEntity> entities, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(entities);
        const int shown = 6;
        string head = string.Join(", ", entities.Take(shown).Select(e => Outside(e.Name, fenced)));
        return entities.Count > shown ? head + $" and {(entities.Count - shown).ToString(CultureInfo.InvariantCulture)} more" : head;
    }

    /// <summary>An entity as a candidate: <c>Den (light.den_den)</c>.</summary>
    public static string Label(HaEntity entity) => $"{entity.Name} ({entity.Id})";

    /// <summary>
    /// A value Home Assistant gave — a name, an id, a state, an attribute — fenced in place for the model (2026-11-16, the web-tools review's
    /// #166: the body was one fence, so <c>⟪- milk⟫</c> came back as an item's name); bare for <c>/ha</c>. Blank stays blank.
    /// </summary>
    public static string Outside(string? text, bool fenced) => fenced ? Llm.Tools.UntrustedText.QuoteOr(text, text ?? "") : text ?? "";

    /// <summary>
    /// Assist's answer: its kind and what it said. For the model (<paramref name="fenced"/>, (2026-11-15, the web-tools plan's §3)) Home Assistant's words are
    /// fenced in place in both forms, the quote note on the next line; the app's <c>(no words)</c> stays bare, with no note.
    /// </summary>
    public static string AssistAnswer(string body, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            // Each object checked before it is read (2026-11-16, the web-tools review's #137: a list or a string threw past the catch).
            var response = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("response", out var r) ? r : default;
            string kind = HaJson.String(response, "response_type") ?? "";
            string speech = response.ValueKind == JsonValueKind.Object && response.TryGetProperty("speech", out var s) && s.ValueKind == JsonValueKind.Object
                && s.TryGetProperty("plain", out var plain) ? HaJson.String(plain, "speech") ?? "" : "";
            string said = speech.Trim().Length > 0 ? (fenced ? Llm.Tools.UntrustedText.Fenced(speech.Trim()) : speech.Trim()) : "(no words)";
            string answer = kind == "error" ? "Error: Assist could not do it: " + said : "Assist (" + AssistKind(kind) + "): " + said;
            return fenced ? Llm.Tools.UntrustedText.WithNote(answer) : answer;
        }
        catch (JsonException)
        {
            return BadAnswer("/api/conversation/process");
        }
    }

    /// <summary>
    /// Assist's <c>response_type</c> in the app's words (2026-11-16, the web-tools review's #71): the kinds Home Assistant documents, and
    /// "answer" for any other, so a server's own word never sits in the app's prefix unfenced.
    /// </summary>
    private static string AssistKind(string kind) => kind switch
    {
        "action_done" => "action done",
        "query_answer" => "query answer",
        _ => "answer",
    };

    /// <summary>The log line of a service call: the service and the ids.</summary>
    public static string CallLog(string domain, string service, IReadOnlyList<string> ids) =>
        $"{domain}.{service} on {(ids.Count == 0 ? "(no entity)" : string.Join(", ", ids))}";

    // ─── states ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// One entity on one line: <c>light.den_den · Den · on · 80% · 2700 K · group · Den</c> — the id, the name, the state and
    /// what matters for its domain, then the area.
    /// </summary>
    public static string StateLine(HaEntity entity, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var parts = new List<string> { Outside(entity.Id, fenced), Outside(entity.Name, fenced), Outside(StateOf(entity), fenced) };
        parts.AddRange(Details(entity, fenced));
        if (entity.Area is { } area)
        {
            parts.Add("in " + Outside(area, fenced));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The state with its unit, when it has one: <c>75.0 °F</c>.</summary>
    public static string StateOf(HaEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        string unit = HaJson.String(entity.Attributes, "unit_of_measurement") ?? "";
        return unit.Length > 0 && !entity.Unavailable ? entity.State + (unit == "%" ? "%" : " " + unit) : entity.State;
    }

    /// <summary>The attributes worth a word, by domain.</summary>
    public static IEnumerable<string> Details(HaEntity entity, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var a = entity.Attributes;
        switch (entity.Domain)
        {
            case "light":
                if (Percent(HaJson.Number(a, "brightness")) is { } brightness && entity.State == "on")
                {
                    yield return brightness;
                }

                if (HaJson.Number(a, "color_temp_kelvin") is { } kelvin && entity.State == "on" && HaJson.String(a, "color_mode") == "color_temp")
                {
                    yield return ((int)kelvin).ToString(CultureInfo.InvariantCulture) + " K";
                }

                if (entity.IsGroup)
                {
                    yield return "group";
                }

                break;
            case "media_player":
                if (HaJson.String(a, "source") is { Length: > 0 } source)
                {
                    yield return "source " + Outside(source, fenced);
                }

                if (HaJson.Number(a, "volume_level") is { } volume)
                {
                    yield return "volume " + Math.Round(volume * 100).ToString(CultureInfo.InvariantCulture) + "%";
                }

                if (HaJson.Boolean(a, "is_volume_muted") == true)
                {
                    yield return "muted";
                }

                if (HaJson.String(a, "media_title") is { Length: > 0 } title)
                {
                    yield return "playing " + Outside(title, fenced);
                }

                break;
            case "binary_sensor":
            case "sensor":
                if (HaJson.String(a, "device_class") is { Length: > 0 } kind)
                {
                    yield return Outside(kind, fenced);
                }

                break;
            case "todo":
                yield return "items";
                break;
        }
    }

    /// <summary>
    /// Every attribute of one entity, a line each, lists cut short — what <c>ha_states</c> gives for a single id. The
    /// source list and the effects come whole enough to choose from. Since 2026-10-27 (the ring-integration plan's step 2: step 0
    /// found a Ring camera's <c>access_token</c>, its <c>entity_picture</c>'s <c>?token=</c> and its signed <c>video_url</c> printed
    /// whole) no secret is: <c>access_token</c> is left out, and each line goes through <see cref="Redacted"/> before the cut, so a
    /// cut never leaves half a token showing. Every domain alike.
    /// </summary>
    public static string Full(HaEntity entity, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var sb = new StringBuilder();
        sb.Append(StateLine(entity, fenced));
        if (entity.LastChanged is { } changed)
        {
            sb.Append("\nlast changed: ").Append(changed.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture));
        }

        if (entity.Attributes.ValueKind == JsonValueKind.Object)
        {
            foreach (var attribute in entity.Attributes.EnumerateObject())
            {
                if (string.Equals(attribute.Name, AccessToken, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string value = attribute.Value.ValueKind == JsonValueKind.String ? attribute.Value.GetString() ?? "" : attribute.Value.GetRawText();
                sb.Append('\n').Append(attribute.Name).Append(": ").Append(Outside(Clip(Single(Redacted(value)), 400), fenced));
            }
        }

        return sb.ToString();
    }

    /// <summary>The attribute <see cref="Full"/> leaves out: a camera's token, which opens its picture and stream to anyone holding it.</summary>
    public const string AccessToken = "access_token";

    /// <summary>
    /// An attribute's text, whatever its kind (a string as itself, an object or a list as its raw JSON, where a URL or a token can
    /// sit nested), with its secrets hidden: every <c>http(s)://</c> link's and root-relative <c>/api/</c> path's query replaced by
    /// <c>?&lt;redacted&gt;</c> — a query is a link's secret part whatever its names (<c>token=</c>, <c>X-Amz-Signature=</c>,
    /// <c>Key-Pair-Id=</c>, <c>Policy=</c>) — then <see cref="Llm.Tools.ToolRedaction.Text"/>'s free-text rules (a nested
    /// <c>"access_token": "…"</c> or <c>"password": "…"</c>, a JWT, a URL's password). Pure.
    /// </summary>
    public static string Redacted(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string queries = LinkQuery().Replace(value, m => m.Groups["link"].Value + "?" + Llm.Tools.ToolRedaction.Placeholder);
        return Llm.Tools.ToolRedaction.Text(queries);
    }

    // A link (http(s):// or a root-relative /api/ path) and its query, up to a space, a quote or an angle bracket: JSON's quotes end it.
    [GeneratedRegex(@"(?<link>(?:\bhttps?://|(?<![\w/.])/api/)[^\s""'<>?]*)\?[^\s""'<>]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkQuery();

    /// <summary>The <c>ha_states</c> list: a header with the count and the filter, then a line per entity.</summary>
    public static string States(IReadOnlyList<HaEntity> entities, int total, string filter, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(entities);
        string what = filter.Length > 0 ? " matching " + filter : "";
        string shown = total > entities.Count ? $" (first {entities.Count.ToString(CultureInfo.InvariantCulture)}; narrow with query, domain or area)" : "";
        var sb = new StringBuilder(Count(total, "entity", "entities") + what + shown);
        foreach (var entity in entities)
        {
            sb.Append('\n').Append(StateLine(entity, fenced));
        }

        return sb.ToString();
    }

    /// <summary>
    /// The overview (<c>ha_overview</c> and <c>/ha</c>): the lights on by area with each room's group, the media players,
    /// the temperatures, the motion, the low batteries, the to-do lists, how many scenes and what is unavailable.
    /// </summary>
    public static IReadOnlyList<string> Overview(HaSnapshot snapshot, bool fenced = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var lines = new List<string>();
        string item = fenced ? "- " : "";   // the model's list keeps its dash; /ha's lines read without (2026-12-20)
        var lights = snapshot.Of("light").Where(e => !e.IsGroup).ToList();
        var on = lights.Where(e => e.State == "on").ToList();
        lines.Add($"Home Assistant: {on.Count.ToString(CultureInfo.InvariantCulture)} of {Count(lights.Count(e => !e.Unavailable), "light")} on");

        var groups = snapshot.Of("light").Where(e => e.IsGroup).ToList();
        foreach (var area in snapshot.Areas)
        {
            var inside = lights.Where(e => area.EntityIds.Contains(e.Id, StringComparer.Ordinal) && !e.Unavailable).ToList();
            if (inside.Count == 0)
            {
                continue;
            }

            int lit = inside.Count(e => e.State == "on");
            var group = groups.FirstOrDefault(g => area.EntityIds.Contains(g.Id, StringComparer.Ordinal));
            string state = lit == 0 ? "off" : $"{lit.ToString(CultureInfo.InvariantCulture)} of {inside.Count.ToString(CultureInfo.InvariantCulture)} on";
            string brightest = lit == 0 ? "" : inside.Where(e => e.State == "on").Select(e => HaJson.Number(e.Attributes, "brightness")).Max() is { } top ? " up to " + Percent(top) : "";
            lines.Add($"{item}{Outside(area.Name, fenced)}: {state}{brightest}" + (group is null ? "" : $" · group {Outside(group.Id, fenced)}"));
        }

        var loose = on.Where(e => e.Area is null).ToList();
        if (loose.Count > 0)
        {
            lines.Add(item + (fenced ? "no area: " : "No area: ") + Names(loose, fenced) + " on");
        }

        var wide = groups.Where(g => g.Area is null).ToList();
        if (wide.Count > 0)
        {
            lines.Add("Light groups: " + string.Join(", ", wide.Select(g => $"{Outside(g.Name, fenced)} ({Outside(g.Id, fenced)}, {Outside(g.State, fenced)})")));
        }

        foreach (var player in snapshot.Of("media_player"))
        {
            lines.Add("Media: " + StateLine(player, fenced));
        }

        var temperatures = snapshot.Of("sensor").Where(e => HaJson.String(e.Attributes, "device_class") == "temperature" && !e.Unavailable).ToList();
        if (temperatures.Count > 0)
        {
            lines.Add("Temperature: " + string.Join("; ", temperatures.Select(e => $"{Outside(e.Name, fenced)} {Outside(StateOf(e), fenced)}")));
        }

        var motion = snapshot.Of("binary_sensor").Where(e => HaJson.String(e.Attributes, "device_class") is "motion" or "occupancy" && !e.Unavailable).ToList();
        if (motion.Count > 0)
        {
            lines.Add("Motion: " + string.Join("; ", motion.Select(e => $"{Outside(e.Name, fenced)} {(e.State == "on" ? "detected" : "clear")}")));
        }

        var low = snapshot.Of("sensor").Where(e => HaJson.String(e.Attributes, "device_class") == "battery"
            && double.TryParse(e.State, NumberStyles.Float, CultureInfo.InvariantCulture, out double level) && level < 20).ToList();
        if (low.Count > 0)
        {
            lines.Add("Low batteries: " + string.Join("; ", low.Select(e => $"{Outside(e.Name, fenced)} {Outside(StateOf(e), fenced)}")));
        }

        foreach (var list in snapshot.Of("todo"))
        {
            lines.Add($"To-do: {Outside(list.Name, fenced)} ({Outside(list.Id, fenced)}) {Outside(list.State, fenced)} open");
        }

        int scenes = snapshot.Of("scene").Count;
        if (scenes > 0)
        {
            lines.Add($"Scenes: {scenes.ToString(CultureInfo.InvariantCulture)} ({(fenced ? "ha_states with domain scene" : "/ha states scene")} lists them)");
        }

        var gone = lights.Where(e => e.Unavailable).ToList();
        if (gone.Count > 0)
        {
            lines.Add("Unavailable lights: " + Names(gone, fenced));
        }

        return lines;
    }

    /// <summary><c>/ha</c>'s status head: the server, its version and place, from <c>/api/config</c>.</summary>
    public static string Server(string baseUrl, string configJson)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        try
        {
            using var document = JsonDocument.Parse(configJson);
            var root = document.RootElement;
            string version = HaJson.String(root, "version") ?? "?";
            string place = HaJson.String(root, "location_name") ?? "";
            string zone = HaJson.String(root, "time_zone") ?? "";
            return $"Home Assistant {version} at {baseUrl}" + (place.Length > 0 ? " · " + place : "") + (zone.Length > 0 ? " · " + zone : "");
        }
        catch (JsonException)
        {
            return $"Home Assistant at {baseUrl}";
        }
    }

    /// <summary>A to-do list's items from <c>todo.get_items</c>' answer: open ones first, a completed one marked.</summary>
    public static string TodoItems(HaEntity list, string body)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var answer = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("service_response", out var sr) ? sr : root;
            if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty(list.Id, out var entry) || !entry.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return BadAnswer("todo.get_items");
            }

            var all = items.EnumerateArray().Select(i => (Summary: HaJson.String(i, "summary") ?? "", Done: HaJson.String(i, "status") == "completed")).ToList();
            // Fenced in place (2026-11-16, the web-tools review's #166): the list's name and each item, so a copied item names it.
            var sb = new StringBuilder($"{Outside(list.Name, true)}: {Count(all.Count(i => !i.Done), "open item")}" + (all.Any(i => i.Done) ? $", {all.Count(i => i.Done).ToString(CultureInfo.InvariantCulture)} completed" : ""));
            foreach (var (summary, done) in all.OrderBy(i => i.Done))
            {
                sb.Append("\n- ").Append(Outside(summary, true)).Append(done ? " (completed)" : "");
            }

            return sb.ToString();
        }
        catch (JsonException)
        {
            return BadAnswer("todo.get_items");
        }
    }

    /// <summary>
    /// An entity's history: the header with the span and the count, then <c>time state</c> a line each, oldest first, in
    /// <paramref name="zone"/>'s time; a long run keeps its newest <paramref name="max"/>.
    /// </summary>
    public static string History(HaEntity entity, string body, int hours, TimeZoneInfo zone, int max = 60)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(zone);
        try
        {
            using var document = JsonDocument.Parse(body);
            var changes = new List<(DateTimeOffset When, string State)>();
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var series in document.RootElement.EnumerateArray())
                {
                    if (series.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (var point in series.EnumerateArray())
                    {
                        if ((HaJson.Time(point, "last_changed") ?? HaJson.Time(point, "last_updated")) is { } when && HaJson.String(point, "state") is { } state)
                        {
                            changes.Add((when, state));
                        }
                    }
                }
            }

            string unit = HaJson.String(entity.Attributes, "unit_of_measurement") is { Length: > 0 } u ? (u == "%" ? "%" : " " + u) : "";
            var sb = new StringBuilder($"{Outside(entity.Name, true)} ({Outside(entity.Id, true)}): {Count(changes.Count, "state")} in the last {Count(hours, "hour")}");
            var kept = changes.OrderBy(c => c.When).ToList();
            if (kept.Count > max)
            {
                sb.Append($" (the newest {max.ToString(CultureInfo.InvariantCulture)} shown)");
                kept = kept.Skip(kept.Count - max).ToList();
            }

            foreach (var (when, state) in kept)
            {
                var local = TimeZoneInfo.ConvertTime(when, zone);
                sb.Append('\n').Append(local.ToString("ddd HH:mm", CultureInfo.InvariantCulture)).Append(' ').Append(Outside(state + (state is "unavailable" or "unknown" ? "" : unit), true));
            }

            return sb.ToString();
        }
        catch (JsonException)
        {
            return BadAnswer("/api/history/period");
        }
    }

    // ─── /ha ────────────────────────────────────────────────────────────────────

    /// <summary>The spinner's label while <c>/ha</c> waits on the server. Pinned.</summary>
    public const string Working = "Asking Home Assistant";

    /// <summary><c>/ha</c>'s usage line. Pinned.</summary>
    public const string Usage =
        "Usage: /ha · /ha on|off|toggle <name> [brightness%] · /ha scene <name> · /ha tv on|off|mute|unmute|up|down|vol <0-100>|source <name> · /ha states [filter] · /ha say <sentence> · /ha camera [<name>] · /ha stills browse|view|thumbs|purge";

    /// <summary>
    /// <c>/ha</c>'s usage line on the Web UI's page (2026-11-13, the review): <see cref="Usage"/> without <c>/ha camera</c> and
    /// <c>/ha stills</c>, which the page refuses, as its argument list leaves them out.
    /// </summary>
    public const string PageUsage =
        "Usage: /ha · /ha on|off|toggle <name> [brightness%] · /ha scene <name> · /ha tv on|off|mute|unmute|up|down|vol <0-100>|source <name> · /ha states [filter] · /ha say <sentence>";

    /// <summary>The <c>/ha</c> verbs, in the completion's order.</summary>
    public static readonly string[] Verbs = ["on", "off", "toggle", "scene", "tv", "states", "say", HaCameraCommand.Word, HaStillsCommand.Word];

    /// <summary>The <c>/ha tv</c> actions, in the completion's order.</summary>
    public static readonly string[] TvActions = ["on", "off", "mute", "unmute", "up", "down", "vol", "volume", "source"];

    // ─── shared ─────────────────────────────────────────────────────────────────

    /// <summary><paramref name="n"/> and the noun, plural past one.</summary>
    public static string Count(int n, string singular, string? plural = null) =>
        n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? singular : plural ?? singular + "s");

    /// <summary>A 0–255 brightness as a percentage, or null.</summary>
    public static string? Percent(double? brightness) =>
        brightness is { } b ? Math.Round(b / 255 * 100).ToString(CultureInfo.InvariantCulture) + "%" : null;

    /// <summary>The <c>message</c> of a JSON error body, else the body.</summary>
    private static string ServerMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return HaJson.String(document.RootElement, "message") ?? body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    private static string Single(string text) => string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string Clip(string text, int max) => text.Length <= max ? text : TextCut.Safe(text, max) + "…";
}
