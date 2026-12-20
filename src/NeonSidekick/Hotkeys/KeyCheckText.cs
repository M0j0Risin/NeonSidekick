using System.Globalization;

namespace NeonSidekick.Hotkeys;

/// <summary>
/// <c>/keycheck</c>'s wording (2026-10-04): the pane's label, its header and caveat, the status words, the lines without a pane. The
/// <c>*Text.cs</c> shape. Pinned. A Mac's (2026-10-11) has a header, caveat and status words of its own, and the sentences on the
/// terminal's Option key; Windows' are byte for byte as they were.
/// </summary>
public static class KeyCheckText
{
    /// <summary>
    /// The headings of <c>/help</c>'s Keys tab (2026-11-24, the user's ask and pick: six labeled groups, the rows in their old order), indexed by
    /// <see cref="KeyGroup"/>. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> GroupNames = ["Menus and the line", "Editing", "Transcript", "Talk and capture", "Ctrl shortcuts", "Ctrl+Alt shortcuts"];

    public const string Category = "Keys";

    /// <summary>The info pane's label, its icon with the two spaces <see cref="ToggleTitle"/> needs (2026-12-20), and its one tab's title.</summary>
    public const string Label = "⌨  Key check";
    public const string TabTitle = "Chords";

    /// <summary>
    /// A key as the panes' footers write it (2026-12-20): <c>↑/↓</c> for <c>Up / Down</c>, <c>Ctrl+←/→</c>, <c>Del</c> for <c>Delete</c>. As drawn alone:
    /// <see cref="App.KeyRow.Key"/> keeps the words, which <see cref="KeyCheck.Chords"/> splits into the chords it asks about. Pure.
    /// </summary>
    public static string Shown(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        string shown = key.Replace("Up / Down", "↑/↓", StringComparison.Ordinal).Replace("Left / Right", "←/→", StringComparison.Ordinal).Replace("Delete", "Del", StringComparison.Ordinal);
        foreach (var (word, arrow) in ((string, string)[])[("+Left", "+←"), ("+Right", "+→"), ("+Up", "+↑"), ("+Down", "+↓")])
        {
            shown = shown.EndsWith(word, StringComparison.Ordinal) ? shown[..^word.Length] + arrow : shown;
        }

        return shown;
    }

    /// <summary>
    /// The toggle on <c>/help</c>'s Keys tab (2026-10-12, the user's ask: a "key check" action at the top of the tab, pressed again
    /// back to the keys): its title on the strip, its key and the hint's word for it. Two spaces after ⌨: Windows Terminal gives it
    /// one cell, as <see cref="UI.TextCells"/> counts it, but draws it two wide over the space after it (seen on the screen that day),
    /// as the yolo button's ⚠ was until 2026-11-23, so the second space is the one that shows. Pinned.
    /// </summary>
    public const string ToggleTitle = "⌨  key check";
    public const char ToggleKey = 'k';
    public const string ToggleWord = "key check";

    public const string FreeWord = "free";
    public const string HeldWord = "held";

    /// <summary>
    /// Added to a held row's word when the chord reached the app this session (2026-12-08, the user's word and pick): <c>held · passed</c>, a Mac's
    /// <c>macOS shortcut · passed</c>. Pinned.
    /// </summary>
    public const string PassedWord = "passed";

    /// <summary>A Mac's words for a held chord, by who holds it, and for a key a Mac keyboard has no code for. Pinned.</summary>
    public const string SystemWord = "macOS shortcut";
    public const string OtherAppWord = "held by an app";
    public const string TerminalWord = "held by the terminal";
    public const string NotCheckedWord = "not checked";

    /// <summary>A Mac's chord the app could not check: its main thread did not answer (2026-10-11, code review). Pinned.</summary>
    public const string BusyWord = "not checked (the app was busy)";

    public static string UnknownWord(int error) => "unknown (error " + error.ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>A row's status as the pane and the lines write it; a held one that <paramref name="reached"/> the app ends on <c> · </c><see cref="PassedWord"/>.</summary>
    public static string Status(HotkeyProbeResult result, bool reached = false) =>
        reached && result.Status == HotkeyStatus.Held ? Word(result) + " · " + PassedWord : Word(result);

    private static string Word(HotkeyProbeResult result) => result.Status switch
    {
        HotkeyStatus.Free => FreeWord,
        HotkeyStatus.Held => result.Cause switch
        {
            HotkeyCause.System => SystemWord,
            HotkeyCause.OtherApp => OtherAppWord,
            HotkeyCause.Terminal => TerminalWord,
            _ => HeldWord,
        },
        _ => result.Cause == HotkeyCause.NoKeyCode ? NotCheckedWord : result.Error == MacHotkeyRules.MainThreadBusy ? BusyWord : UnknownWord(result.Error),
    };

    /// <summary>
    /// The first line: how many of the chords another program registered. "May" since 2026-12-08 (the user's report: Ctrl+Alt+S showed held,
    /// yet has always opened <c>/skills</c>; a registered chord proves only the registration, and some programs pass the key on). With none
    /// held that the app has not seen, the line says how many <paramref name="reached"/> it all the same. <paramref name="checkedCount"/> is how many
    /// got an answer (null: all): under <paramref name="total"/>, "all" names the checked ones only (2026-12-08, review #40: a chord the probe
    /// couldn't ask read as free).
    /// </summary>
    public static string Header(int held, int total, int reached = 0, int? checkedCount = null) => held > 0
        ? $"{N(held)} of {N(total)} chords registered by another program, which may take those keys before the app sees them."
        : reached > 0
            ? $"{All(total, checkedCount)} reach the app; {N(reached)} registered by another program {IsAre(reached)} passed on."
            : $"{All(total, checkedCount)} are free: no other program holds them.";

    /// <summary>
    /// A Mac's first line (2026-10-11): "may", since a macOS shortcut the list calls on is not always one that eats the key in a
    /// terminal (the probe called Ctrl+Enter's free while the list had it on). The same reached-only line as <see cref="Header"/> (2026-12-08).
    /// </summary>
    public static string MacHeader(int held, int total, int reached = 0, int? checkedCount = null) => held > 0
        ? $"{N(held)} of {N(total)} chords taken: macOS, another app or the terminal may keep those keys from the app."
        : reached > 0
            ? $"{All(total, checkedCount)} reach the app; {N(reached)} taken by macOS, another app or the terminal {IsAre(reached)} passed on."
            : $"{All(total, checkedCount)} are free: no macOS shortcut, exclusive app hotkey or terminal setting takes them.";

    // "All 12 chords", or "All 10 checked chords" when some went unanswered (review #40).
    private static string All(int total, int? checkedCount) => checkedCount is { } c && c < total
        ? $"All {N(c)} checked chords"
        : $"All {N(total)} chords";

    /// <summary>The header for <paramref name="report"/>: a Mac's or Windows', counting the rows that got an answer (not Unknown).</summary>
    public static string HeaderFor(KeyCheckReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        int answered = report.Rows.Count(r => r.Result.Status != HotkeyStatus.Unknown);
        return report.Mac ? MacHeader(report.Held, report.Rows.Count, report.Reached, answered) : Header(report.Held, report.Rows.Count, report.Reached, answered);
    }

    private static string IsAre(int count) => count == 1 ? "is" : "are";

    /// <summary>What the check cannot see (the user's call: global hotkeys only). Pinned.</summary>
    public const string Caveat =
        "Only hotkeys registered with Windows show here; a keyboard hook (AutoHotkey, PowerToys Keyboard Manager) or a Windows Terminal key binding can still take a key.";

    /// <summary>
    /// What a Mac's check cannot see (2026-10-11, measured: another app's hotkey registered the shared way answers free; macOS lists
    /// no other app's hotkeys; an Apple keyboard's F-keys are media keys by default). Pinned.
    /// </summary>
    public const string MacCaveat =
        "Only macOS's own shortcuts, hotkeys an app holds exclusively and the terminal's Option key show here; most apps hold their hotkeys the shared way, which no check can see, and keyboard tools (Karabiner, BetterTouchTool) can still take a key. On an Apple keyboard F9 and F10 are media keys unless fn is held.";

    /// <summary>The caveat for <paramref name="report"/>: a Mac's or Windows'.</summary>
    public static string CaveatFor(KeyCheckReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Mac ? MacCaveat : Caveat;
    }

    /// <summary>The error where there is no probe (neither Windows nor a Mac since 2026-10-11). Pinned.</summary>
    public const string Unsupported = "The key check needs Windows or macOS: it asks the system which keys other programs hold.";

    // ── The terminal's Option key on a Mac (2026-10-11) ──────────────────────

    /// <summary>Terminal.app, by its default profile (it does not say which profile this window has). Pinned.</summary>
    public static string TerminalAppOption(string profile, bool meta) => meta
        ? $"Terminal's default profile, {profile}: Use Option as Meta key is on, so the Option chords arrive."
        : $"Terminal's default profile, {profile}: Use Option as Meta key is off, so Option types characters and the Option chords never arrive (Terminal › Settings › Profiles › Keyboard).";

    /// <summary>iTerm2, by the profile this session has: which Option key sends Esc+, the one setting the app reads as Alt. Pinned.</summary>
    public static string ItermOption(string profile, bool left, bool right) => (left, right) switch
    {
        (true, true) => $"iTerm2, profile {profile}: both Option keys send Esc+, so the Option chords arrive.",
        (true, false) => $"iTerm2, profile {profile}: the left Option key sends Esc+, so the Option chords arrive with it (not with the right one).",
        (false, true) => $"iTerm2, profile {profile}: the right Option key sends Esc+, so the Option chords arrive with it (not with the left one).",
        _ => $"iTerm2, profile {profile}: neither Option key sends Esc+, so the Option chords never arrive (iTerm2 › Settings › Profiles › Keys).",
    };

    /// <summary>A terminal whose setting the app cannot read (another terminal, or Terminal's or iTerm2's preferences unreadable). Pinned.</summary>
    public static string UnknownOption(string? terminal) =>
        $"The Option key's setting in {terminal ?? "this terminal"} is not known here: if Option types characters, the Option chords never arrive.";

    /// <summary>macOS would not list its shortcuts (<c>CopySymbolicHotKeys</c>' OSStatus), so none of them shows. Pinned.</summary>
    public static string NoSystemList(int status) =>
        "macOS did not list its own shortcuts (status " + status.ToString(CultureInfo.InvariantCulture) + "), so none of them shows here.";

    /// <summary>The report as lines, for a console without the pane: the header, the caveat, the notes, then one line per chord, the columns padded.</summary>
    public static IReadOnlyList<string> Lines(KeyCheckReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var lines = new List<string> { HeaderFor(report), CaveatFor(report) };
        lines.AddRange(report.Notes ?? []);
        int label = report.Rows.Select(r => r.Label.Length).DefaultIfEmpty(0).Max();
        int status = report.Rows.Select(r => Status(r.Result, r.Reached).Length).DefaultIfEmpty(0).Max();
        foreach (var row in report.Rows)
        {
            lines.Add("  " + Status(row.Result, row.Reached).PadRight(status) + "  " + row.Label.PadRight(label) + "  " + row.Meaning);
        }

        return lines;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A group of <c>/help</c>'s Keys tab (2026-11-24), in the tab's order; indexes <see cref="KeyCheckText.GroupNames"/>.</summary>
public enum KeyGroup
{
    MenusAndLine,
    Editing,
    Transcript,
    TalkAndCapture,
    Ctrl,
    CtrlAlt,
}
