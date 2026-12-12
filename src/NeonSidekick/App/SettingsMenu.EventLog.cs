using System.Globalization;
using NeonSidekick.EventLog;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The EventLog menu of <c>/tools</c> › Apps (2026-10-15, the event-log plan), the UNC menu's rows over <c>eventlog.json</c>: the switch, the
/// computers offered (a checklist, <c>local</c> first), the masked password prompt for a runas computer, the wizard
/// (<c>SettingsMenu.EventLogWizard.cs</c>), the two numbers and the two edit rows. Windows only, as the tools are (a Mac's own logs too since
/// 2026-10-18, mac-pass2).
/// </summary>
internal sealed partial class SettingsMenu
{

    /// <summary>
    /// The app's test of a wizard's draft (2026-10-15): the newest System event read under the draft's account, nothing written. Set by the
    /// screen (its reader); null where there is none, and the wizard's test then says so.
    /// </summary>
    public Func<EventLogComputer, CancellationToken, Task<(bool Ok, string Text)>>? TestEventLogComputer { get; set; }

    /// <summary>The value of <c>EventLog › Computers</c>: how many of the loaded computers are ticked, <c>local</c> counted, <c>none of N</c> for none. Pinned.</summary>
    public static string EventLogOfferedValue(IReadOnlyList<string>? offered, EventLogCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Computers.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Computers.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A computer's note: where, as whom, the detail, and the logs it allows when it narrows them. Pinned.</summary>
    public static string EventLogComputerNote(EventLogComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        var c = computer.Config;
        var parts = new List<string> { computer.Where };
        parts.Add(computer.IsLocal ? "as " + computer.Account : c.IsRunAs ? "runas " + c.User?.Trim() : "as you");
        parts.Add(c.DetailWord);
        if (c.Logs is { } logs)
        {
            parts.Add(logs.Count == 0 ? "no logs" : string.Join(", ", logs));
        }

        return string.Join(" · ", parts);
    }

}
