namespace NeonSidekick.Monitors;

/// <summary>The saved setups' words (2026-11-30, feature idea #55): the Setups block, <c>/monitors use|back|save|rename|delete|undo|profile</c>, the pane's tab and the tool.</summary>
public static partial class MonitorText
{
    // ----- Names -----

    public const string SetupNameNeeded = "A setup needs a name: one word of letters, digits, - or _.";

    public static string SetupNameBad(int max) => "A setup's name is one word of letters, digits, - or _, at most " + max.ToString(System.Globalization.CultureInfo.InvariantCulture) + " characters.";

    public static string SetupNameReserved(string name) => "'" + name + "' is a word of /monitors use and /monitors profile; pick another name.";

    public static string SetupNameTaken(string name) => "A setup named '" + name + "' is saved already: /monitors rename or /monitors delete it first.";

    // ----- The Setups block -----

    public const string SetupColumn = "setup";

    public const string LayoutColumn = "layout";

    public const string ExtendedCell = "extended";

    public const string DuplicatedCell = "duplicated";

    public static string ExtendedPrimaryCell(string monitor) => "extended, " + monitor + " primary";

    public static string OnlyCell(string monitor) => monitor + " only";

    public static string NotConnectedHeader(string monitor) => monitor + " (not connected)";

    /// <summary>The block's heading: the setup showing now and this profile's, each only when there is one.</summary>
    public static string SetupsHeading(string? now, string? profile)
    {
        var parts = new List<string>();
        if (now is not null)
        {
            parts.Add(now + " now");
        }

        if (profile is not null)
        {
            parts.Add(profile + " for this profile");
        }

        return parts.Count == 0 ? "Setups:" : "Setups: " + string.Join(" · ", parts);
    }

    public const string NoSetupsYet = "No setups saved yet: /monitors save <name>";

    // ----- /monitors use, back, undo -----

    public static string NoSuchSetup(string name, IReadOnlyList<string> saved) =>
        "No setup is named '" + name + "'" + (saved.Count == 0 ? "; " + NoSetupsYet + "." : "; there are " + string.Join(", ", saved) + ".");

    public static string AlreadyShowing(string name) => "(" + Glyph + " " + name + " is already showing.)";

    public const string AllShowThisPc = "(" + Glyph + " Every monitor already shows this PC.)";

    public const string NothingToUndo = "Nothing to undo.";

    /// <summary>The name a setup's result line gives <c>/monitors undo</c>.</summary>
    public const string UndoName = "undo";

    public static string SetupLeavesNoScreen(string name) => "Applying " + name + " leaves no screen showing this PC. Apply it?";

    public static string SetupNotApplied(string name) => "(" + Glyph + " " + name + " not applied)";

    /// <summary>
    /// One line for a setup's run: <c>🖥️ couch: DELL switched to HDMI-2. LG switched to DisplayPort-1.</c>, then what it couldn't do (a monitor not
    /// connected, one whose PC input isn't known); <c>🖥️ couch: nothing changed.</c> when every step changed nothing.
    /// </summary>
    public static string SetupApplied(string name, IReadOnlyList<string> said, IReadOnlyList<string> missing, IReadOnlyList<string>? unknown = null)
    {
        string text = Glyph + " " + name + ": " + (said.Count == 0 ? "nothing changed." : string.Join(" ", said));
        if (missing.Count > 0)
        {
            text += " " + string.Join(" and ", missing) + (missing.Count == 1 ? " isn't" : " aren't") + " connected.";
        }

        if (unknown is { Count: > 0 })
        {
            text += " This PC's input isn't known on " + string.Join(" and ", unknown) + ": /monitors <n> pc sets it.";
        }

        return text;
    }

    /// <summary>A setup's step refused, in its result line: <c>1 LG ULTRAWIDE: No DDC/CI.</c></summary>
    public static string StepRefused(string monitor, string why) => monitor + ": " + why;

    // ----- /monitors save, rename, delete, profile -----

    public static string SetupSaved(string name, string layout, int inputs, IReadOnlyList<string> skipped) =>
        "(" + Glyph + " Saved " + name + ": " + layout + ", " + inputs.ToString(System.Globalization.CultureInfo.InvariantCulture) + (inputs == 1 ? " input" : " inputs")
        + (skipped.Count == 0 ? "" : "; " + string.Join(" and ", skipped) + " left out, its input not read") + ".)";

    public static string SetupRenamed(string from, string to, bool profile) =>
        "(" + Glyph + " " + from + " is now " + to + (profile ? ", this profile's setup too" : "") + ". A MIDI binding that names " + from + " still does.)";

    public static string DeleteQuestion(string name, bool profile) =>
        "Delete the monitor setup " + name + "?" + (profile ? " It is this profile's setup, which then is none." : "");

    public static string SetupDeleted(string name) => "(" + Glyph + " Deleted " + name + ".)";

    public static string ProfileSetupNow(string? name) =>
        name is null ? "(Profile monitor setup: none; the monitors are left as they are.)" : "(Profile monitor setup: " + name + ", applied when this profile loads.)";

    public static string ProfileSetupMissing(string name) => "(Profile monitor setup " + name + " isn't saved; nothing changed.)";

    public const string UseNoneRefused = "/monitors use takes a saved setup or back; none is /monitors profile's.";

    public const string ProfileBackRefused = "/monitors profile takes a saved setup or none; back is /monitors use's.";

    // ----- /tools › Devices › Monitors › Profile monitor setup -----

    public const string ProfileNoneNote = "leave the monitors as they are (/monitors profile none)";

    public const string NotSavedNote = "not saved any more";

    public const string NoSetupsForProfile = "No setups saved yet: /monitors opens the 🖥️ pane, and \"+ Save the current setup…\" makes one.";

    public const string SaveOneNote = "— save one on the 🖥️ pane";

    // ----- The pane -----

    public const string SetupsTab = "Setups";

    public const string SaveSetupRow = "+ Save the current setup…";

    public const string SaveSetupPrompt = "Name the setup (letters, digits, - or _):";

    public const string RenameSetupPrompt = "Rename the setup:";

    public const string ThisProfileTag = "this profile's";

    public const string SetupsKeys = "Enter = apply · e = edit · p = profile's · r = rename · Del = delete · Shift+↑/↓ = move · ←/→ = tabs · Esc = close";

    public const string SetupEditKeys = "Enter = choose · Space = keep/leave out · f = from now · Del = remove · Esc = back";

    public const string LayoutPart = "Layout";

    public const string LeftOutPart = "left out";

    public static string EditTitle(string name) => Glyph + " " + name;

    public const string PickLayoutTitle = "Layout";

    public const string NoPrimary = "Windows keeps the primary";

    public const string PickPrimaryTitle = "Primary";

    public const string FromNowWord = "from now";

    public const string SaveSetupFooter = "Saves the layout and each monitor's input as they are now, under a name.";

    public const string BackFooter = "Switches every monitor on another input back to this PC.";

    public static string SetupFooter(string name) => "Applies " + name + ": its layout and the inputs it holds; the rest stay as they are.";

    public static string NoInputRead(string monitor) => monitor + "'s input isn't read, so there is nothing to take from now.";

    public static string PickInputTitle(string monitor) => monitor + "'s input";

    // ----- The Web UI -----

    /// <summary>The forms a page runs (2026-11-30): its refusal of the rest names them.</summary>
    public const string PageForms = "/monitors list|use [<setup>]|back|undo|save <name>|rename <setup> <new-name>|delete <setup>|profile [<setup>|none]";

    /// <summary>Whether a completion of <c>/monitors</c> is a form the page runs (its first word one of <see cref="PageForms"/>' verbs).</summary>
    public static bool PageRuns(string completion)
    {
        ArgumentNullException.ThrowIfNull(completion);
        string first = completion.TrimStart().Split(' ', 2)[0];
        return new[] { MonitorCommand.ListWord, MonitorCommand.UseWord, MonitorCommand.BackWord, MonitorCommand.UndoWord, MonitorCommand.SaveWord,
            MonitorCommand.RenameWord, MonitorCommand.DeleteWord, MonitorCommand.ProfileWord }.Contains(first, StringComparer.OrdinalIgnoreCase);
    }

    // ----- The tool -----

    public const string SetupToolDescription =
        "Saved monitor setups: list them (a table of each setup's layout and inputs, and which is showing now), or use one, which switches the layout "
        + "and the monitors' inputs it holds after the user says yes. setup: back switches every monitor to this PC.";

    public static string SetupToolQuestion(string name, bool leavesNoScreen) =>
        "Apply the monitor setup " + name + "?" + (leavesNoScreen ? " It leaves no screen showing this PC." : "");

    public const string SetupToolNeedsName = "monitor_setup use takes setup: a saved setup's name, or back.";

    public const string SetupToolListOnly = "In plan mode monitor_setup only lists; use runs once the plan is done.";
}
