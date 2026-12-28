using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Shell;

/// <summary>What an isolated command may reach on the network (2026-11-30, the shell sandboxing plan); loopback is always closed.</summary>
public enum IsolationNetwork
{
    /// <summary>No network at all.</summary>
    None,

    /// <summary>
    /// The internet, not a network Windows marks Private (its <c>internetClient</c>). WSL's network and one marked Public count as the internet
    /// (2026-12-26, the review's #15, run in a real container: WSL's servers answered, the router on a Private network didn't).
    /// </summary>
    Internet,

    /// <summary>The local network, not the internet (Windows' <c>privateNetworkClientServer</c>: client and server).</summary>
    Lan,

    /// <summary>Both.</summary>
    Both,

    /// <summary>
    /// Only the local machines and ports of <i>Isolation hosts</i> (2026-12-24, the user's ask): the LAN capability in a container of its own that
    /// Windows Firewall holds to the list (<see cref="IsolationHosts"/>); nothing at all with an empty list. Windows only.
    /// </summary>
    Hosts,
}

/// <summary>
/// <see cref="AppSettingsData.ShellIsolationNetwork"/>'s words (2026-11-30, the shell sandboxing plan): parsed by a pure
/// <see cref="TryParse"/>, an unknown word warning and reading <c>none</c>, the closed choice, as an unknown <i>Shell policy</i> reads
/// <c>off</c> (<see cref="CommandPolicy.Resolve"/>).
/// </summary>
public static class IsolationNetworks
{
    /// <summary>The default: no network (2026-12-01, the user's call; was <c>internet</c>). A saved profile keeps its own word.</summary>
    public const string Default = "none";

    /// <summary><see cref="IsolationNetwork.Hosts"/>'s word, the name of the list it opens (2026-12-24, the user's call; <c>custom</c> earlier that day, never released).</summary>
    public const string HostsWord = "hosts";

    /// <summary>The words here, in the picker's order.</summary>
    public static readonly IReadOnlyList<string> Names = NamesFor(OperatingSystem.IsWindows());

    /// <summary>The words on Windows or off it, where there is no <c>hosts</c> (2026-12-24).</summary>
    public static IReadOnlyList<string> NamesFor(bool windows) => windows ? ["none", "internet", "lan", "both", HostsWord] : ["none", "internet", "lan", "both"];

    /// <summary>
    /// The mode <paramref name="name"/> names (any case, trimmed); false for anything else. <c>hosts</c> is one only on Windows
    /// (<paramref name="windows"/>, this system by default), so an import from a PC reads <c>none</c> on a Mac.
    /// </summary>
    public static bool TryParse(string? name, out IsolationNetwork mode, bool? windows = null)
    {
        switch (name?.Trim().ToLowerInvariant())
        {
            case "none": mode = IsolationNetwork.None; return true;
            case "internet": mode = IsolationNetwork.Internet; return true;
            case "lan": mode = IsolationNetwork.Lan; return true;
            case "both": mode = IsolationNetwork.Both; return true;
            case HostsWord when windows ?? OperatingSystem.IsWindows(): mode = IsolationNetwork.Hosts; return true;
            default: mode = IsolationNetwork.None; return false;
        }
    }

    /// <summary>The word for <paramref name="mode"/>.</summary>
    public static string Name(IsolationNetwork mode) => mode switch
    {
        IsolationNetwork.Internet => "internet",
        IsolationNetwork.Lan => "lan",
        IsolationNetwork.Both => "both",
        IsolationNetwork.Hosts => HostsWord,
        _ => "none",
    };

    /// <summary>The mode in force for <paramref name="effective"/>; an unknown saved word (<c>hosts</c> off Windows too) warns and reads <c>none</c>.</summary>
    public static IsolationNetwork Resolve(AppSettingsData effective, bool? windows = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.ShellIsolationNetwork, out var mode, windows))
        {
            return mode;
        }

        DiagnosticLog.Warn(ShellKinds.Category,
            $"{nameof(AppSettingsData.ShellIsolationNetwork)}='{effective.ShellIsolationNetwork}' is not one of {string.Join(", ", NamesFor(windows ?? OperatingSystem.IsWindows()))}. Using none.");
        return IsolationNetwork.None;
    }

    /// <summary>
    /// The glyph for <paramref name="name"/> (2026-12-04, the user's picks): 🧱 none (a wall, safe; 🚫 first, which already meant the policy off), 🌍 internet, 🏡 lan, 🌉 both (2026-12-09, Item #12, the user's pick of four: the bridge between home and the world, one glyph; 🌍🏡 side by side until then), 🛡️ hosts (2026-12-28, the user's pick, as the buttons on its page wear; 📇, a list of addresses, from 2026-12-24, and 🚦 before it, which drew thin on the toolbar).
    /// The picker, its settings row, the doctor's Isolation row and the Shell isolation page wear it. Null for any other word. Pinned.
    /// </summary>
    public static string? Glyph(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "none" => NoneGlyph,
        "internet" => InternetGlyph,
        "lan" => LanGlyph,
        "both" => BothGlyph,
        HostsWord => HostsGlyph,
        _ => null,
    };

    /// <summary>The glyphs as constants, for the toolbar's item (2026-12-09, Item #13), whose glyph switches match on them. Pinned.</summary>
    public const string NoneGlyph = "🧱";
    public const string InternetGlyph = "🌍";
    public const string LanGlyph = "🏡";
    public const string BothGlyph = "🌉";
    public const string HostsGlyph = "🛡️";

    /// <summary>The saved word's glyph, an unknown word read as <c>none</c> (as <see cref="Resolve"/> reads it, without its warning). Pure.</summary>
    public static string GlyphOfSaved(string? saved)
    {
        TryParse(saved, out var mode);
        return Glyph(Name(mode))!;
    }

    /// <summary>The widest <see cref="Glyph"/>, in cells: every one is two since 🌉 (2026-12-09; both's two pictures made it four). The picker pads every glyph to it.</summary>
    public const int GlyphCells = 2;

    /// <summary><paramref name="mode"/>'s glyph and word, <c>🌉 both</c>: how the doctor and the Shell isolation page name it.</summary>
    public static string Shown(IsolationNetwork mode) => Glyph(Name(mode)) + " " + Name(mode);

    /// <summary>The picker's line for <paramref name="name"/> on Windows or a Mac (a Mac can't split the internet from the local network).</summary>
    public static string Describe(string name, bool windows) => (name, windows) switch
    {
        ("none", _) => "no network at all",
        ("internet", true) => "the internet, not a network Windows marks Private",
        ("lan", true) => "a local network Windows marks Private, not the internet",
        ("both", true) => "the internet and your local network",
        (HostsWord, true) => "only what the Isolation hosts page opens, held by Windows Firewall",   // who holds it: 2026-12-24, the user's ask; the page, internet and all, 2026-12-25
        (_, false) => "the network, but not this computer's own servers",
        _ => "",
    };

    /// <summary>Whether the internet is reachable under <paramref name="mode"/>.</summary>
    public static bool Internet(IsolationNetwork mode) => mode is IsolationNetwork.Internet or IsolationNetwork.Both;

    /// <summary>
    /// Whether the local network is reachable under <paramref name="mode"/>. Windows also lets the container listen there, but Windows Firewall
    /// drops incoming connections to it without asking (2026-12-01, the hand run: a listener under <c>lan</c> timed out from another PC, where
    /// the same listener unisolated raised the firewall's prompt and, allowed, answered), so the picker no longer says it accepts them.
    /// <c>hosts</c> has the capability too (2026-12-24): the firewall's rules hold it to the list, read before every start (<see cref="ShellContainer.PrepareAsync"/>).
    /// </summary>
    public static bool Lan(IsolationNetwork mode) => mode is IsolationNetwork.Lan or IsolationNetwork.Both or IsolationNetwork.Hosts;
}
