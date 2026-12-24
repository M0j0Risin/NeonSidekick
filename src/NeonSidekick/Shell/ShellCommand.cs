namespace NeonSidekick.Shell;

/// <summary>What a <c>/shell</c> line asks for (2026-12-01, the user's picks).</summary>
public enum ShellVerb
{
    /// <summary>Bare <c>/shell</c>: the Tools pane on its Shell tab.</summary>
    Tab,

    /// <summary><c>/shell doctor</c>.</summary>
    Doctor,

    /// <summary><c>/shell check [--shell &lt;s&gt;] &lt;line&gt;</c>; the line in <see cref="ShellCommandArgs.Value"/>.</summary>
    Check,

    /// <summary><c>/shell env</c>.</summary>
    Env,

    /// <summary>Bare <c>/shell isolation</c>: lands on <i>Shell › Isolation</i>'s row.</summary>
    IsolationLand,

    /// <summary><c>/shell isolation on|off</c>.</summary>
    IsolationSet,

    /// <summary><c>/shell isolation purge</c>.</summary>
    Purge,

    /// <summary>Bare <c>/shell isolation network</c>: lands on <i>Shell › Isolation network</i>'s row (2026-12-09, Item #1, the user's ask).</summary>
    IsolationNetworkLand,

    /// <summary><c>/shell isolation hosts</c>: lands on <i>Shell › Isolation hosts</i>' row (2026-12-24). Windows only.</summary>
    IsolationHostsLand,

    /// <summary><c>/shell isolation network none|internet|lan|both|custom</c> (2026-12-09, Item #1): the word, lower case, in <see cref="ShellCommandArgs.Value"/>.</summary>
    IsolationNetworkSet,

    /// <summary>Bare <c>/shell policy</c>: lands on <i>Shell policy</i>'s row.</summary>
    PolicyLand,

    /// <summary><c>/shell policy off|ask|yolo</c>.</summary>
    PolicySet,

    /// <summary>Bare <c>/shell police</c>: lands on <i>Shell › Police</i>'s row.</summary>
    PoliceLand,

    /// <summary><c>/shell police off|patrol|detective</c> (since 2026-12-02; <c>on</c> still taken as patrol).</summary>
    PoliceSet,

    /// <summary>
    /// <c>/shell police project|strings|databases|admin on|off</c> (2026-12-04, the user's pick): one jurisdiction on or off, no question asked;
    /// <see cref="ShellCommandArgs.Jurisdiction"/> the one, <see cref="ShellCommandArgs.Value"/> <c>on</c> or <c>off</c>.
    /// </summary>
    PoliceJurisdictionSet,

    /// <summary>
    /// Bare <c>/shell isolation readfolders</c>: lands on <i>Shell › Isolation read folders</i>' row (2026-12-03, plan reactive-taco item #2; under
    /// <c>isolation</c> since 2026-12-20, the user's ask: it is isolation's setting).
    /// </summary>
    ReadFoldersLand,

    /// <summary>
    /// <c>/shell isolation readfolders &lt;folder&gt;</c>: asks, adds the folder to <i>Shell › Isolation read folders</i> and runs the doctor again (2026-12-03,
    /// plan reactive-taco item #2: what the doctor's <c>+</c> note runs); the folder as typed, case kept, in <see cref="ShellCommandArgs.Value"/>.
    /// </summary>
    ReadFolderAdd,

    /// <summary>A word <c>/shell</c> doesn't know: <see cref="ShellCommandArgs.Value"/> is the usage line to print.</summary>
    Usage,
}

/// <summary>
/// A parsed <c>/shell</c> line: the verb and its value (the setting's word, the line to check, or the usage line). Since 2026-12-04
/// <paramref name="Try"/> (<c>doctor --try</c>) and <paramref name="Jurisdiction"/> (<c>police &lt;name&gt; on|off</c>), last so the older
/// shapes still read the same.
/// </summary>
public sealed record ShellCommandArgs(ShellVerb Verb, string Value = "", bool Try = false, PoliceJurisdiction? Jurisdiction = null)
{
    /// <summary>The setting a set or landing form is about; null for the others.</summary>
    public App.SettingsField? Field => Verb switch
    {
        ShellVerb.Tab or ShellVerb.PolicyLand or ShellVerb.PolicySet => App.SettingsField.ShellCommandPolicy,
        ShellVerb.PoliceLand or ShellVerb.PoliceSet => App.SettingsField.ShellPolice,
        ShellVerb.PoliceJurisdictionSet => App.SettingsField.ShellPoliceJurisdiction,
        ShellVerb.IsolationLand or ShellVerb.IsolationSet or ShellVerb.Purge => App.SettingsField.ShellIsolation,
        ShellVerb.IsolationNetworkLand or ShellVerb.IsolationNetworkSet => App.SettingsField.ShellIsolationNetwork,
        ShellVerb.IsolationHostsLand => App.SettingsField.ShellIsolationHosts,
        ShellVerb.ReadFoldersLand or ShellVerb.ReadFolderAdd => App.SettingsField.ShellIsolationReadFolders,
        _ => null,
    };

    /// <summary>
    /// Whether the form only reads (the transcript reports): the Web UI runs these, headless prints them. A <c>doctor --try</c> runs a shell line
    /// first (2026-12-04), so it doesn't.
    /// </summary>
    public bool Reads => (Verb is ShellVerb.Doctor && !Try) || Verb is ShellVerb.Check or ShellVerb.Env;

    /// <summary>
    /// Whether the form is about <c>custom</c>, its word or its hosts (2026-12-24): only Windows has it, so elsewhere the callers say
    /// <see cref="ShellText.IsolationCustomNotHere"/> and nothing is saved.
    /// </summary>
    public bool NeedsCustom => Verb == ShellVerb.IsolationHostsLand || (Verb == ShellVerb.IsolationNetworkSet && Value == IsolationNetworks.CustomWord);

    /// <summary>Whether the form asks a yes/no first (yolo, police off, purge, a read folder's add), so it needs a pane or a typed answer.</summary>
    public bool Asks => (Verb == ShellVerb.PolicySet && Value == "yolo") || (Verb == ShellVerb.PoliceSet && Value == "off") || Verb is ShellVerb.Purge or ShellVerb.ReadFolderAdd;
}

/// <summary>
/// <c>/shell</c>'s parser (2026-12-01, the user's picks): bare, the Shell tab; <c>doctor</c>, <c>check &lt;line&gt;</c>, <c>env</c>; <c>isolation</c>,
/// <c>policy</c> and <c>police</c>, bare to land on their rows or with a value to set; anything else the usage line that names the forms. Words
/// ignore case. Pure.
/// </summary>
public static class ShellCommand
{
    /// <summary>The policy's words, in the picker's order.</summary>
    public static readonly string[] PolicyWords = ["off", "ask", "yolo"];

    /// <summary>Parses <paramref name="args"/> (the text after <c>/shell</c>).</summary>
    public static ShellCommandArgs Parse(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string text = args.Trim();
        if (text.Length == 0)
        {
            return new ShellCommandArgs(ShellVerb.Tab);
        }

        int space = text.IndexOfAny([' ', '\t']);
        string word = (space < 0 ? text : text[..space]).ToLowerInvariant();
        string rest = space < 0 ? "" : text[(space + 1)..].Trim();
        string value = rest.ToLowerInvariant();
        switch (word)
        {
            case ShellText.DoctorWord:
                return rest.Length == 0 ? new ShellCommandArgs(ShellVerb.Doctor)
                    : value == ShellText.TryFlag ? new ShellCommandArgs(ShellVerb.Doctor, Try: true)   // 2026-12-04: the try hint's click
                    : Usage(ShellText.Usage);
            case ShellText.EnvWord:
                return rest.Length == 0 ? new ShellCommandArgs(ShellVerb.Env) : Usage(ShellText.Usage);
            case ShellText.CheckWord:
                return rest.Length == 0 ? Usage(ShellText.CheckUsage) : new ShellCommandArgs(ShellVerb.Check, rest);
            case ShellText.IsolationWord:
                return ReadFoldersForm(rest) ?? value switch
                {
                    "" => new ShellCommandArgs(ShellVerb.IsolationLand),
                    "on" or "off" => new ShellCommandArgs(ShellVerb.IsolationSet, value),
                    ShellText.PurgeWord => new ShellCommandArgs(ShellVerb.Purge),
                    ShellText.HostsWord => new ShellCommandArgs(ShellVerb.IsolationHostsLand),
                    _ => IsolationNetworkForm(value),
                };
            case ShellText.PolicyWord:
                return value.Length == 0 ? new ShellCommandArgs(ShellVerb.PolicyLand)
                    : PolicyWords.Contains(value, StringComparer.Ordinal) ? new ShellCommandArgs(ShellVerb.PolicySet, value)
                    : Usage(ShellText.PolicyUsage);
            case ShellText.PoliceWord:
                return value switch
                {
                    "" => new ShellCommandArgs(ShellVerb.PoliceLand),
                    ShellText.PoliceOff or ShellText.PolicePatrol or ShellText.PoliceDetective => new ShellCommandArgs(ShellVerb.PoliceSet, value),
                    ShellText.PoliceOnAlias => new ShellCommandArgs(ShellVerb.PoliceSet, ShellText.PolicePatrol),   // the old word (2026-12-02)   // strict: 2026-12-02
                    _ => PoliceJurisdictionForm(value),
                };
            default:
                return Usage(ShellText.Usage);
        }
    }

    private static ShellCommandArgs Usage(string line) => new(ShellVerb.Usage, line);

    /// <summary>
    /// <c>isolation readfolders [&lt;folder&gt;]</c> (2026-12-20, the user's ask: the setting is isolation's, so its command is too; a bare
    /// <c>readfolders</c> after <c>/shell</c> is now the usage line, as earlier renames went): bare, the row's landing; with a folder, the add, the
    /// folder as typed (its case kept, so <paramref name="rest"/> is the original text). Null when the first word isn't <c>readfolders</c>.
    /// </summary>
    private static ShellCommandArgs? ReadFoldersForm(string rest)
    {
        int blank = rest.IndexOfAny([' ', '\t']);
        string word = blank < 0 ? rest : rest[..blank];
        if (!string.Equals(word, ShellText.ReadFoldersWord, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string folder = blank < 0 ? "" : rest[(blank + 1)..].Trim();
        return folder.Length == 0 ? new ShellCommandArgs(ShellVerb.ReadFoldersLand) : new ShellCommandArgs(ShellVerb.ReadFolderAdd, folder);
    }

    /// <summary>
    /// <c>isolation network [none|internet|lan|both|custom]</c> (2026-12-09, Item #1, the user's ask): bare, the row's landing; a word
    /// <see cref="IsolationNetworks.TryParse"/> knows on Windows, the set (<see cref="ShellCommandArgs.NeedsCustom"/> tells a Mac's); anything else its usage line. A value that isn't <c>network …</c> is the isolation
    /// usage. <paramref name="value"/> is lower case.
    /// </summary>
    private static ShellCommandArgs IsolationNetworkForm(string value)
    {
        int blank = value.IndexOfAny([' ', '\t']);
        string word = blank < 0 ? value : value[..blank];
        string rest = blank < 0 ? "" : value[(blank + 1)..].Trim();
        if (word != ShellText.NetworkWord)
        {
            return Usage(ShellText.IsolationUsage);
        }

        return rest.Length == 0 ? new ShellCommandArgs(ShellVerb.IsolationNetworkLand)
            : IsolationNetworks.TryParse(rest, out var mode, windows: true) ? new ShellCommandArgs(ShellVerb.IsolationNetworkSet, IsolationNetworks.Name(mode))
            : Usage(ShellText.IsolationNetworkUsage);
    }

    /// <summary>
    /// <c>police &lt;name&gt; on|off</c> (2026-12-04, the user's pick): a switchable jurisdiction and on or off; <c>paths</c> and <c>trusted</c>
    /// refused with <see cref="ShellText.PoliceAlwaysOn"/>; anything else the police's usage line. <paramref name="value"/> is lower case.
    /// </summary>
    private static ShellCommandArgs PoliceJurisdictionForm(string value)
    {
        int blank = value.IndexOfAny([' ', '\t']);
        string name = blank < 0 ? value : value[..blank];
        string state = blank < 0 ? "" : value[(blank + 1)..].Trim();
        if (ShellText.AlwaysJurisdictionWords.Contains(name, StringComparer.Ordinal))
        {
            return Usage(ShellText.PoliceAlwaysOn);
        }

        return ShellText.JurisdictionOf(name) is { } jurisdiction && state is "on" or "off"
            ? new ShellCommandArgs(ShellVerb.PoliceJurisdictionSet, state, Jurisdiction: jurisdiction)
            : Usage(ShellText.PoliceUsage);
    }
}
