using System.Globalization;
using NeonSidekick.Postgres;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The PostgreSQL tab of <c>/tools</c> (2026-10-04, the user's ask: PostgreSQL "very similar to Oracle"), the Oracle tab's rows over
/// <c>postgres.json</c>: the default pick, the offered checklist, the masked password prompt and the
/// two edit rows; the wizard is <c>SettingsMenu.PostgresWizard.cs</c>. The SQL tab's labels and range wording serve where the
/// words are the same.
/// </summary>
internal sealed partial class SettingsMenu
{

    /// <summary>The value of <c>PostgreSQL connections</c>: how many of the loaded connections the profile offers, <c>none of N</c> before any is ticked (2026-10-01: null offers none). Pinned.</summary>
    public static string PostgresOfferedValue(IReadOnlyList<string>? offered, PostgresCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Connections.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Connections.Count.ToString(CultureInfo.InvariantCulture);
    }

}
