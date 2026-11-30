namespace NeonSidekick.App;

/// <summary>
/// <c>/ask [on|off]</c> (2026-11-29, the user's ask): <c>Ask user</c> (<see cref="Settings.AppSettingsData.AskUser"/>), the model's
/// questions, flipped or set and saved, even while a reply runs. <see cref="HeaderToggle"/>'s shape: its words, its notices, its usage
/// error, its pure toggle. Under a reply off refuses the reply's next question at the call (<c>AskUserTool</c> reads the setting there),
/// and on starts at the next message, since a request already sent can't gain a tool. The toolbar's 🙋 and <c>/tools ask</c> still open
/// the page with its other rows.
/// </summary>
public static class AskToggle
{
    /// <summary><c>/ask</c>'s words: <c>on</c> and <c>off</c>, the completion's list. Pinned.</summary>
    public const string OnWord = "on";

    public const string OffWord = "off";

    public static readonly string[] Words = [OnWord, OffWord];

    /// <summary><c>/ask</c>'s completion hint beside a word. Pinned.</summary>
    public static string DescribeWord(string word) => word switch
    {
        OnWord => "let the model ask you questions",
        OffWord => "the model asks no questions",
        _ => "",
    };

    /// <summary><c>/ask</c>'s row on <c>/help</c>: lowercase, no full stop, no command word, ≤40 cells. Pinned.</summary>
    public const string HelpSummary = "switch the model's questions on or off";

    /// <summary><c>/ask</c> given something that is not on or off. Pinned.</summary>
    public const string UsageError = "/ask takes on or off, or nothing to toggle.";

    /// <summary>What still keeps <c>ask_user</c> out after an on: the first in the order the turn checks. Pinned.</summary>
    public const string OfferToolsOff = "; Offer tools is off";   // plain words (review #54, 2026-11-29): the notice isn't markdown

    public const string PaneOff = "; the bottom pane is off, so none can be shown";

    public const string ToolOff = "; ask_user is off on /tools › Offered";

    /// <summary>
    /// What <c>/ask</c> says it did: at the idle line "(questions on)" or "(questions off)"; under a reply, when each takes hold. On adds
    /// <paramref name="blocked"/>, the first thing that still keeps the tool out (<see cref="OfferToolsOff"/>, <see cref="PaneOff"/>,
    /// <see cref="ToolOff"/>), or nothing. Pinned.
    /// </summary>
    public static string Notice(bool on, bool midTurn, string blocked = "") =>
        on ? (midTurn ? "(questions on: offered from the next message" : "(questions on") + blocked + ")"
        : midTurn ? "(questions off: the reply asks no more)" : "(questions off)";

    /// <summary>What <c>/ask</c> with <paramref name="args"/> saves over <paramref name="current"/>: bare flips it, <c>on</c> / <c>off</c> set it, any other word is null (the usage error). Pure.</summary>
    public static bool? Toggle(string args, bool current) => HeaderToggle.Toggle(args, current);
}
