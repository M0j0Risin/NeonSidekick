using System.Globalization;
using NeonSidekick.Oracle;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The Oracle tab of <c>/tools</c> (2026-09-30, the user's ask: "an Oracle tab in tools with all the settings we'd need"),
/// the SQL tab's rows over <c>oracle.json</c>: the default pick, the offered checklist, the masked password prompt and the
/// two edit rows; the wizard is <c>SettingsMenu.OracleWizard.cs</c>. The SQL tab's labels and range wording serve where the
/// words are the same.
/// </summary>
internal sealed partial class SettingsMenu
{

    /// <summary>The value of <c>Oracle connections</c>: how many of the loaded connections the profile offers, <c>none of N</c> before any is ticked (2026-10-01: null offers none). Pinned.</summary>
    public static string OracleOfferedValue(IReadOnlyList<string>? offered, OracleCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Connections.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Connections.Count.ToString(CultureInfo.InvariantCulture);
    }

}
