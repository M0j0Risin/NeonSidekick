using System.Globalization;

namespace NeonSidekick.App;

/// <summary>
/// The words of <c>/profile push|pull homeassistant, toolbar, perfbar, statusbar and barorder</c> (2026-10-26, the user's ask; moved here from
/// <c>ChatScreen</c> by the review's R27, the older sections' lines staying where they are): the questions, the replaced clauses and the done
/// lines. One place, so the tests can pin them.
/// </summary>
public static class ProfileText
{
    /// <summary>The notice after <c>/profile add &lt;name&gt; --default</c> (2026-11-23, the user's ask; <c>--fresh</c> until 2026-12-06): the compiled defaults, nothing copied. Pinned.</summary>
    public static string ProfileCreatedDefaultNotice(string name) => $"({NoticeGlyphs.Profile}created profile \"{name}\" with the default settings)";

    /// <summary>The notice after <c>/profile add &lt;name&gt; --root</c> (2026-12-06, the user's ask): everything off, nothing copied. Pinned.</summary>
    public static string ProfileCreatedRootNotice(string name) => $"({NoticeGlyphs.Profile}created profile \"{name}\" with new settings, everything disabled)";

    /// <summary>
    /// <c>/profile add &lt;name&gt; --default</c> (2026-11-23, the user's ask; renamed from <c>--fresh</c> on 2026-12-06, no alias): the flag, and its
    /// note on the argument list. Pinned.
    /// </summary>
    public const string DefaultFlag = "--default";
    public const string DefaultNote = "start from the default settings, copying nothing";

    /// <summary><c>/profile add &lt;name&gt; --root</c> (2026-12-06, the user's ask): the flag, and its note on the argument list. Pinned.</summary>
    public const string RootFlag = "--root";
    public const string RootNote = "start from new settings, everything disabled";

    /// <summary>
    /// A new profile the disk refused (2026-11-24, the last-7 review's #36): the picker's add row and <c>/profile add</c>, the half-made one taken
    /// back. Worded as <c>AdvisorText.CreateFailedError</c>. Pinned.
    /// </summary>
    public static string CreateFailedError(string name, string detail) =>
        $"Could not make profile {name}: {(detail ?? "").ReplaceLineEndings(" ").Trim()}";

    /// <summary>
    /// What a bar section's copy replaces, its verb included: <c>toolbar items, order and sides are replaced</c>, or the performance bar's, the
    /// Status bar's or the bar order's. Pinned through <see cref="BarPrompt"/>.
    /// </summary>
    private static string BarReplaced(ProfileSection section) => section switch
    {
        ProfileSection.Toolbar => "toolbar items, order and sides are replaced",
        ProfileSection.PerfBar => "performance bar meters, order, sides and look are replaced",
        ProfileSection.StatusBar => "Status bar sections, order, sides and Hints bar are replaced",
        ProfileSection.BarOrder => "bar order is replaced",
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, "Not a bar section."),
    };

    /// <summary>
    /// The question before a bar section's copy: <c>Copy this profile's toolbar setup into "work"? Its toolbar items, order and sides are
    /// replaced.</c>, pulled <c>Copy "work"'s toolbar setup into this profile? This profile's toolbar items, order and sides are replaced.</c>
    /// </summary>
    public static string BarPrompt(ProfileSection section, string profile, bool pull)
    {
        string subject = ChatScreen.ProfileSectionSubject(section);
        return pull
            ? $"Copy \"{profile}\"'s {subject} into this profile? This profile's {BarReplaced(section)}."
            : $"Copy this profile's {subject} into \"{profile}\"? Its {BarReplaced(section)}.";
    }

    /// <summary>A bar section's copy done: <c>(copied the toolbar setup into "work")</c>, a pull <c>from "work"</c>.</summary>
    public static string BarCopiedNotice(ProfileSection section, string profile, bool pull) =>
        $"(copied the {ChatScreen.ProfileSectionSubject(section)} {(pull ? "from" : "into")} \"{profile}\")";

    /// <summary>
    /// The question before a <c>homeassistant</c> copy, in the rows' own words: <c>Copy this profile's Home Assistant settings and home bar
    /// into "work"? Its Home Assistant tools switch, URL, API key, … are replaced.</c>; pulled, the mirror. When the source has no URL or no
    /// key, what the mirror does, as <c>ChatScreen.ProfileKeysPrompt</c> says it: <c> "work"'s HomeAssistant › URL and API key are cleared: none
    /// here.</c>, pulled <c> This profile's … cleared: none in "work".</c>, so a mirror that wipes is never a surprise.
    /// </summary>
    public static string HomeAssistantPrompt(string profile, bool urlSet, bool keySet, bool pull)
    {
        const string Replaced = "Home Assistant tools switch, URL, API key, action policy, safe services, Assist agent and timeout, and its home bar's items, sides, names and emoji are replaced.";
        string question = pull
            ? $"Copy \"{profile}\"'s Home Assistant settings and home bar into this profile? This profile's {Replaced}"
            : $"Copy this profile's Home Assistant settings and home bar into \"{profile}\"? Its {Replaced}";
        string? cleared = (urlSet, keySet) switch
        {
            (false, false) => "HomeAssistant › URL and API key are",
            (false, true) => "HomeAssistant › URL is",
            (true, false) => ChatScreen.HomeAssistantKeyName + " is",
            _ => null,
        };
        if (cleared is null)
        {
            return question;
        }

        return pull
            ? $"{question} This profile's {cleared} cleared: none in \"{profile}\"."
            : $"{question} \"{profile}\"'s {cleared} cleared: none here.";
    }

    /// <summary>
    /// A <c>homeassistant</c> copy done: <c>(copied the Home Assistant settings into "work": HomeAssistant › URL http://…, 6 home bar items)</c>,
    /// the URL as the settings pane shows it (<c>(not set)</c> when empty) and without a user name or password (<see cref="WithoutUserInfo"/>,
    /// the review's R22), the chips counted without their dividers; never the key. A pull says from.
    /// </summary>
    public static string HomeAssistantCopiedNotice(string profile, string url, int items, bool pull) =>
        $"(copied the Home Assistant settings {(pull ? "from" : "into")} \"{profile}\": HomeAssistant › URL {WithoutUserInfo(url)}, {Counted(items, "home bar item", "home bar items")})";

    /// <summary>
    /// <paramref name="url"/> with any user name and password taken out (<c>http://me:secret@ha:8123/</c> reads <c>http://ha:8123/</c>), as
    /// <c>MarkOfTheWeb</c> writes a download's address (2026-10-26, the review's R22: a done line is a transcript line, kept in the session).
    /// Anything that isn't an absolute address with user info, a label among them, comes back as it is. Pure.
    /// </summary>
    public static string WithoutUserInfo(string url) => Files.SafeText.WithoutUserInfo(url);

    /// <summary>
    /// The settings another writer changed in the loaded profile's file, taken (2026-10-26, the review's R24: a push from another copy of the
    /// app, a reset or a copy made there, a hand edit): <c>(🪪 profile "work" changed outside this window; 2 settings taken)</c>.
    /// </summary>
    public static string ChangedElsewhereNotice(string profile, int changed) =>
        $"({NoticeGlyphs.Profile}profile \"{profile}\" changed outside this window; {Counted(changed, "setting", "settings")} taken)";

    /// <summary>The profile picker's top row (2026-11-24, the user's ask): a new profile, named, then copied, from the defaults, or with everything off. Pinned.</summary>
    public const string AddProfileRow = "+ Add a profile…";

    /// <summary>The name prompt's title on the add row; since 2026-12-18 it says what follows (the user took Enter there for the create), the persona too since 2026-12-19. Pinned.</summary>
    public const string AddProfileNameTitle = "Name the new profile; next, choose what it starts from and its persona";

    /// <summary>The name step's keys: Enter goes on to the choices (2026-12-18; <c>Enter = save</c> until then). Pinned.</summary>
    public const string AddProfileNameKeys = "Enter = next · Esc = back";

    /// <summary>The choices page's caption (2026-12-18, the user's pick). Pinned.</summary>
    public const string AddProfileSeedTitle = "What should it start from?";

    /// <summary>The seed page's first row: the loaded profile's saved settings, as <c>/profile add</c> copies them. Pinned.</summary>
    public static string CopySettingsRow(string loaded) => "Copy " + loaded;

    /// <summary>What <see cref="CopySettingsRow"/> brings along, dim after it (2026-12-18). Pinned.</summary>
    public const string CopySettingsNote = "its settings, memories and prompts";

    /// <summary>The seed page's second row: the compiled defaults, as <c>/profile add --default</c> (2026-12-06; its short name 2026-12-18). Pinned.</summary>
    public const string StartDefaultRow = "Default";

    public const string StartDefaultNote = "default settings, nothing copied";

    /// <summary>The seed page's third row (2026-12-06, the user's ask): everything off, as <c>/profile add --root</c>. Pinned.</summary>
    public const string StartRootRow = "Root";

    public const string StartRootNote = "everything off, nothing copied";

    /// <summary>
    /// The seed page's rows in <c>ProfileSeed</c>'s order (2026-12-18, the user's pick): the label, then dim what comes along and the
    /// <c>/profile add</c> switch that does the same, in columns. Where <paramref name="cells"/> can't hold all three the notes go first, then the
    /// switches; a label is never cut for them. Pure.
    /// </summary>
    public static IReadOnlyList<(string Label, string Dim)> SeedRows(string loaded, int cells)
    {
        (string Label, string Note, string Switch)[] rows =
        [
            (CopySettingsRow(loaded), CopySettingsNote, ""),
            (StartDefaultRow, StartDefaultNote, DefaultFlag),
            (StartRootRow, StartRootNote, RootFlag),
        ];
        int labels = rows.Max(r => UI.TextCells.Width(r.Label)) + 2;
        int notes = rows.Max(r => UI.TextCells.Width(r.Note)) + 2;
        int switches = rows.Max(r => UI.TextCells.Width(r.Switch));
        bool withNotes = labels + notes + switches <= cells;
        bool withSwitches = withNotes || labels + switches <= cells;
        return [.. rows.Select(r =>
        {
            string dim = ((withNotes ? UI.TextCells.Cell(r.Note, notes) : "") + (withSwitches ? r.Switch : "")).TrimEnd();
            return (dim.Length == 0 ? r.Label : UI.TextCells.Cell(r.Label, labels), dim);
        })];
    }

    // The add row's third step (2026-12-19, the user's ask): the new profile's persona. Pinned.
    /// <summary>Its caption.</summary>
    public const string AddProfilePersonaTitle = "Which persona should it have?";

    /// <summary>The loaded profile's own persona, led by its avatar; there only while it has one (the user's ask).</summary>
    public static string LoadedPersonaRow(string loaded) => loaded + "'s persona";

    /// <summary>The default persona's row in the user's words, lowercase as the templates' ids are; led by <see cref="UsageText.PersonaGlyph"/>.</summary>
    public const string DefaultPersonaRow = "default persona — friendly, concise, versatile";

    /// <summary>Their bands; a template's row has the template's own.</summary>
    public static string LoadedPersonaBand(string loaded) => "A copy of " + loaded + "'s persona.md, its own from then on.";

    public const string DefaultPersonaBand = "The built-in persona, under the new profile's name.";

    /// <summary>
    /// A created notice with the persona it was given (2026-12-19), inside its brackets: <c>…, with neon's persona)</c>, <c>…, with the dba template's
    /// persona)</c>; the default one adds nothing. Pure.
    /// </summary>
    internal static string WithPersona(string notice, string loaded, NewProfilePersona? persona)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return persona is null ? notice
            : notice[..^1] + ", with " + (persona.Template is { } template ? "the " + template.Id + " template's persona" : LoadedPersonaRow(loaded)) + ")";
    }

    private static string Counted(int count, string one, string many) =>
        count == 1 ? "1 " + one : $"{count.ToString(CultureInfo.InvariantCulture)} {many}";
}
