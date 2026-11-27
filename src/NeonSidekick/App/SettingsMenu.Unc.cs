using System.Globalization;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.Unc;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The UNC tab of <c>/tools</c> (2026-09-30, the user's ask: SQL's integrated auth and run-as, for file shares), the database
/// tabs' rows over <c>unc.json</c>: the two switches (the tools, and the writes they may make), the offered checklist, the default
/// pick, the masked password prompt for a runas share and the two edit rows; the wizard is <c>SettingsMenu.UncWizard.cs</c>. The
/// SQL tab's labels serve where the words are the same.
/// </summary>
internal sealed partial class SettingsMenu
{


    /// <summary>The value of <c>UNC shares</c>: how many of the loaded shares the profile offers, <c>none of N</c> before any is ticked (2026-10-01: null offers none). Pinned.</summary>
    public static string UncOfferedValue(IReadOnlyList<string>? offered, UncCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Shares.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Shares.Count.ToString(CultureInfo.InvariantCulture);
    }

}
