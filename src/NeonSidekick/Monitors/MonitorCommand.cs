namespace NeonSidekick.Monitors;

/// <summary>What a <c>/monitors</c> line asks for.</summary>
public enum MonitorVerb
{
    /// <summary>Bare: the pane on its Layout tab.</summary>
    Pane,

    /// <summary><c>/monitors list</c>: the lines.</summary>
    List,

    /// <summary><c>/monitors &lt;n|name&gt;</c>: the pane on that monitor's tab.</summary>
    Show,

    /// <summary><c>/monitors &lt;n|name&gt; input &lt;input&gt;</c>.</summary>
    Input,

    /// <summary><c>/monitors &lt;n|name&gt; only</c>.</summary>
    Only,

    /// <summary><c>/monitors &lt;n|name&gt; primary</c>.</summary>
    Primary,

    /// <summary><c>/monitors extend</c>.</summary>
    Extend,

    /// <summary><c>/monitors duplicate</c>.</summary>
    Duplicate,

    /// <summary><c>/monitors &lt;n|name&gt; pc [&lt;input&gt;|now|auto]</c> (later on 2026-10-23): which input is this PC's; bare, what is set.</summary>
    Pc,

    /// <summary><c>/monitors use [&lt;setup&gt;]</c> (2026-11-30, saved setups): apply a saved setup; bare, the Setups block.</summary>
    Use,

    /// <summary><c>/monitors back</c> (and <c>use back</c>): every monitor on another input switched to this PC's.</summary>
    Back,

    /// <summary><c>/monitors save &lt;name&gt;</c>: the monitors as they are, saved as a setup.</summary>
    Save,

    /// <summary><c>/monitors rename &lt;setup&gt; &lt;new-name&gt;</c>.</summary>
    Rename,

    /// <summary><c>/monitors delete &lt;setup&gt;</c>.</summary>
    Delete,

    /// <summary><c>/monitors undo</c>: the monitors put back as they were before the last setup or <c>back</c>.</summary>
    Undo,

    /// <summary><c>/monitors profile [&lt;setup&gt;|none]</c>: the setup applied when this profile loads; bare, what is set.</summary>
    Profile,
}

/// <summary>
/// A parsed <c>/monitors</c> line: the verb, the monitor as typed (a number or a name), the input as typed (the rest of the line after <c>input</c>),
/// and, for the setup verbs (2026-11-30), the setup as typed and a rename's new name.
/// </summary>
public sealed record MonitorArgs(MonitorVerb Verb, string? Monitor = null, string? Input = null, string? Setup = null, string? NewName = null)
{
    /// <summary>Whether it changes something (an input or a layout), so a page's line is refused and the screen's asks where it must.</summary>
    public bool Changes => Verb is MonitorVerb.Input or MonitorVerb.Only or MonitorVerb.Primary or MonitorVerb.Extend or MonitorVerb.Duplicate
        or MonitorVerb.Back or MonitorVerb.Undo || (Verb == MonitorVerb.Use && Setup is not null);

    /// <summary>Whether it only reads (2026-11-30): <c>list</c>, bare <c>use</c> and bare <c>profile</c>, which run while a reply streams and print as a card on a page.</summary>
    public bool ReadsOnly => Verb == MonitorVerb.List || (Verb is MonitorVerb.Use or MonitorVerb.Profile && Setup is null);
}

/// <summary>
/// <c>/monitors</c> (2026-10-23, the monitors plan): bare the pane, <c>list</c> the lines, <c>&lt;n|name&gt;</c> the pane on that monitor's tab,
/// <c>&lt;n|name&gt; input &lt;input&gt;</c>, <c>&lt;n|name&gt; pc [&lt;input&gt;|now|auto]</c> (later that day: which input is this PC's; <c>now</c> the
/// one it shows now, <c>auto</c> no pick — the words win over an input given that name, which its standard name or code still reaches),
/// <c>&lt;n|name&gt; only|primary</c>, <c>extend</c>, <c>duplicate</c>, and since 2026-11-30 the saved setups' <c>use [&lt;setup&gt;]</c>, <c>back</c>,
/// <c>save &lt;name&gt;</c>, <c>rename &lt;setup&gt; &lt;new-name&gt;</c>, <c>delete &lt;setup&gt;</c>, <c>undo</c> and <c>profile [&lt;setup&gt;|none]</c>
/// (<c>use back</c> is <c>back</c>). The verbs win over a monitor of
/// that name, which is reached by its number or quoted (<c>/monitors "list"</c>); after <c>input</c> or <c>pc</c> the rest of the line is the input, so a given
/// name with spaces needs no quotes (<c>/monitors 2 input Work laptop</c>); a monitor name with spaces is quoted (<c>/monitors "LG ULTRAWIDE" only</c>)
/// or given by number. A name matches whole or by prefix, any case (<see cref="Find"/>). Pure.
/// </summary>
public static class MonitorCommand
{
    public const string Word = "/monitors";
    public const string ListWord = "list";
    public const string ExtendWord = "extend";
    public const string DuplicateWord = "duplicate";
    public const string InputWord = "input";
    public const string OnlyWord = "only";
    public const string PrimaryWord = "primary";
    public const string PcWord = "pc";
    public const string NowWord = "now";
    public const string AutoWord = "auto";
    public const string UseWord = "use";
    public const string BackWord = "back";
    public const string SaveWord = "save";
    public const string RenameWord = "rename";
    public const string DeleteWord = "delete";
    public const string UndoWord = "undo";
    public const string ProfileWord = "profile";
    public const string NoneWord = "none";

    /// <summary>The verbs completion offers first.</summary>
    public static readonly IReadOnlyList<string> Verbs = [ListWord, ExtendWord, DuplicateWord, UseWord, BackWord, SaveWord, RenameWord, DeleteWord, UndoWord, ProfileWord];

    /// <summary>The verbs followed by a setup's name, as completion offers them.</summary>
    public static readonly IReadOnlyList<string> SetupVerbs = [UseWord, RenameWord, DeleteWord, ProfileWord];

    /// <summary>The words after a monitor.</summary>
    public static readonly IReadOnlyList<string> MonitorVerbs = [InputWord, PcWord, OnlyWord, PrimaryWord];

    /// <summary>The line parsed, or null for a form <c>/monitors</c> doesn't take (<see cref="MonitorText.Usage"/>).</summary>
    public static MonitorArgs? Parse(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string text = args.Trim();
        if (text.Length == 0)
        {
            return new MonitorArgs(MonitorVerb.Pane);
        }

        // A quoted first word is always a monitor (never a verb).
        string monitor;
        string rest;
        bool quoted = text[0] == '"';
        if (quoted)
        {
            int close = text.IndexOf('"', 1);
            if (close < 0)
            {
                return null;
            }

            monitor = text[1..close].Trim();
            rest = text[(close + 1)..].Trim();
            if (monitor.Length == 0)
            {
                return null;
            }
        }
        else
        {
            int space = text.IndexOf(' ', StringComparison.Ordinal);
            monitor = space < 0 ? text : text[..space];
            rest = space < 0 ? "" : text[(space + 1)..].Trim();
            if (SetupLine(monitor, rest) is { } setupLine)
            {
                return setupLine.Verb == MonitorVerb.Pane ? null : setupLine;
            }

            if (rest.Length == 0)
            {
                if (Is(monitor, ListWord))
                {
                    return new MonitorArgs(MonitorVerb.List);
                }

                if (Is(monitor, ExtendWord))
                {
                    return new MonitorArgs(MonitorVerb.Extend);
                }

                if (Is(monitor, DuplicateWord))
                {
                    return new MonitorArgs(MonitorVerb.Duplicate);
                }
            }
            else if (Is(monitor, ListWord) || Is(monitor, ExtendWord) || Is(monitor, DuplicateWord))
            {
                return null;
            }
        }

        if (rest.Length == 0)
        {
            return new MonitorArgs(MonitorVerb.Show, monitor);
        }

        int gap = rest.IndexOf(' ', StringComparison.Ordinal);
        string verb = gap < 0 ? rest : rest[..gap];
        string after = gap < 0 ? "" : rest[(gap + 1)..].Trim();
        if (Is(verb, InputWord))
        {
            return new MonitorArgs(MonitorVerb.Input, monitor, after.Length > 0 ? after : null);
        }

        if (Is(verb, PcWord))
        {
            return new MonitorArgs(MonitorVerb.Pc, monitor, after.Length > 0 ? after : null);
        }

        if (after.Length > 0)
        {
            return null;
        }

        return Is(verb, OnlyWord) ? new MonitorArgs(MonitorVerb.Only, monitor)
            : Is(verb, PrimaryWord) ? new MonitorArgs(MonitorVerb.Primary, monitor)
            : null;
    }

    // A setup verb's line (2026-11-30): the parsed line, Pane for one of those verbs in a form it doesn't take (the usage), or null for no setup verb.
    private static MonitorArgs? SetupLine(string verb, string rest)
    {
        string[] words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var bad = new MonitorArgs(MonitorVerb.Pane);
        if (Is(verb, BackWord) || Is(verb, UndoWord))
        {
            return words.Length > 0 ? bad : new MonitorArgs(Is(verb, BackWord) ? MonitorVerb.Back : MonitorVerb.Undo);
        }

        if (Is(verb, UseWord))
        {
            return words.Length switch
            {
                0 => new MonitorArgs(MonitorVerb.Use),
                1 when Is(words[0], BackWord) => new MonitorArgs(MonitorVerb.Back),
                1 => new MonitorArgs(MonitorVerb.Use, Setup: words[0]),
                _ => bad,
            };
        }

        if (Is(verb, ProfileWord))
        {
            return words.Length switch
            {
                0 => new MonitorArgs(MonitorVerb.Profile),
                1 => new MonitorArgs(MonitorVerb.Profile, Setup: words[0]),
                _ => bad,
            };
        }

        if (Is(verb, SaveWord) || Is(verb, DeleteWord))
        {
            return words.Length == 1 ? new MonitorArgs(Is(verb, SaveWord) ? MonitorVerb.Save : MonitorVerb.Delete, Setup: words[0]) : bad;
        }

        if (Is(verb, RenameWord))
        {
            return words.Length == 2 ? new MonitorArgs(MonitorVerb.Rename, Setup: words[0], NewName: words[1]) : bad;
        }

        return null;
    }

    /// <summary>
    /// The monitor <paramref name="text"/> names in <paramref name="snapshot"/>: a number, else a name (with its <c> #2</c>) whole, else by
    /// prefix, any case; null with the refusal's sentence in <paramref name="error"/> (no such number, no such name, two matches).
    /// </summary>
    public static MonitorInfo? Find(MonitorSnapshot snapshot, string text, out string? error)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(text);
        error = null;
        string t = text.Trim();
        var all = snapshot.Monitors;
        if (int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number))
        {
            if (snapshot.ByNumber(number) is { } byNumber)
            {
                return byNumber;
            }

            error = MonitorText.NoSuchMonitor(t, all.Select(m => m.Number).ToList());
            return null;
        }

        var whole = all.Where(m => string.Equals(m.Name, t, StringComparison.OrdinalIgnoreCase)).ToList();
        var matches = whole.Count > 0 ? whole : all.Where(m => m.Name.StartsWith(t, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 1)
        {
            return matches[0];
        }

        error = matches.Count > 1 ? MonitorText.Ambiguous(t, matches.Select(m => m.Label).ToList()) : MonitorText.NoSuchMonitorName(t, all.Select(m => m.Label).ToList());
        return null;
    }

    /// <summary>A monitor as completion inserts it: its name quoted when it holds a space.</summary>
    public static string Spelled(MonitorInfo monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        return monitor.Name.Contains(' ', StringComparison.Ordinal) ? "\"" + monitor.Name + "\"" : monitor.Name;
    }

    /// <summary>
    /// <c>/monitors</c>'s completion (2026-10-23): whole lines, one word further than <paramref name="argText"/> — the verbs, each monitor's
    /// number and name (quoted when it holds a space), then a monitor's <c>input</c>, <c>pc</c>, <c>only</c> and <c>primary</c>, then its inputs as the
    /// tab shows them (and, after <c>pc</c>, <c>now</c> and <c>auto</c>) — all from <paramref name="state"/>, the board's snapshot, never a DDC/CI read while typing.
    /// Since 2026-11-30 the setup verbs too, and after <c>use</c>, <c>rename</c>, <c>delete</c> and <c>profile</c> the names in <paramref name="setups"/>,
    /// each with its layout as the hint (<c>profile</c> offers <c>none</c> first, <c>use</c> <c>back</c> last). Pure.
    /// </summary>
    public static IReadOnlyList<UI.CompletionItem> Complete(string argText, MonitorState state, MonitorWords words, IReadOnlyList<MonitorSetup>? setups = null)
    {
        ArgumentNullException.ThrowIfNull(argText);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(words);
        var all = new List<UI.CompletionItem>();
        all.AddRange(Verbs.Select(v => new UI.CompletionItem(v, MonitorText.VerbHint(v))));
        foreach (string verb in SetupVerbs)
        {
            if (verb == ProfileWord)
            {
                all.Add(new UI.CompletionItem(verb + " " + NoneWord, MonitorText.VerbHint(NoneWord)));
            }

            all.AddRange((setups ?? []).Select(s => new UI.CompletionItem(verb + " " + s.Name, MonitorSetups.LayoutCell(s, state.Topology))));
            if (verb == UseWord)
            {
                all.Add(new UI.CompletionItem(verb + " " + BackWord, MonitorText.VerbHint(BackWord)));
            }
        }

        foreach (var m in state.Topology.Monitors)
        {
            var inputs = state.InputsOf(m);
            // Off the desktop once NVIDIA's driver read it (2026-10-27), its inputs as on the desktop.
            bool readable = !m.Shared && (m.Active || inputs is { Problem: null, Current: not null });
            var rows = readable ? words.Rows(m, inputs.Offered, inputs.Current, state.AwayOf(m)) : [];
            foreach (string spelled in new[] { m.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), Spelled(m) }.Distinct(StringComparer.Ordinal))
            {
                all.Add(new UI.CompletionItem(spelled, m.Label));
                all.AddRange(MonitorVerbs.Select(v => new UI.CompletionItem(spelled + " " + v, MonitorText.VerbHint(v))));
                all.AddRange(rows.Select(r => new UI.CompletionItem(spelled + " " + InputWord + " " + (r.Given ?? r.Standard ?? Mccs.Hex(r.Code)), Described(r))));
                all.AddRange(rows.Select(r => new UI.CompletionItem(spelled + " " + PcWord + " " + (r.Given ?? r.Standard ?? Mccs.Hex(r.Code)), Described(r))));
                all.Add(new UI.CompletionItem(spelled + " " + PcWord + " " + NowWord, MonitorText.VerbHint(NowWord)));
                all.Add(new UI.CompletionItem(spelled + " " + PcWord + " " + AutoWord, MonitorText.VerbHint(AutoWord)));
            }
        }

        var next = all.Where(item => item.Text.StartsWith(argText, StringComparison.OrdinalIgnoreCase) && OneWordOn(item.Text, argText)).ToList();
        return UI.MentionCompleter.Matches(next, argText);
    }

    // An input's completion note: its words, and "· this PC" on the picked one.
    private static string Described(MonitorInputRow row) => row.Words + (row.ThisPc ? " · " + MonitorText.ThisPcTag : "");

    // Whether the candidate is at most one word past what is typed (a space inside quotes, or in an input's given name, not counted).
    private static bool OneWordOn(string candidate, string typed)
    {
        // After "input " or "pc " the rest of the line is the input, spaces and all.
        if (typed.Contains(" " + InputWord + " ", StringComparison.OrdinalIgnoreCase) || typed.Contains(" " + PcWord + " ", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        bool quoted = typed.Count(c => c == '"') % 2 == 1;
        string rest = candidate[typed.Length..];
        if (!quoted && rest.StartsWith(' '))
        {
            rest = rest[1..];
        }

        foreach (char c in rest)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ' ' && !quoted)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Is(string word, string verb) => string.Equals(word, verb, StringComparison.OrdinalIgnoreCase);
}
