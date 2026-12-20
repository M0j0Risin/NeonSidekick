namespace NeonSidekick.Settings;

/// <summary>
/// The app's own windows' remembered places (2026-12-20, the user's ask: <c>/window reset</c> puts every window back where the system puts a new one):
/// the one list of the <c>…Left</c>/<c>…Top</c> pairs each window writes as it closes (<c>Program.cs</c>' <c>Placed</c> hooks), so the reset and a pair
/// added later can't drift apart (<c>AppSettingsTests</c> reads every such property and holds <see cref="Forget"/> to it).
/// </summary>
public static class WindowPlaces
{
    /// <summary>
    /// Every window's place cleared, so each opens where the system puts it next time; <paramref name="keepBrowser"/> leaves the Browser window's, for a
    /// window that stayed open holding a bot check (it writes its own place as it closes later).
    /// </summary>
    public static void Forget(AppSettingsData data, bool keepBrowser = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.ViewerLeft = null;
        data.ViewerTop = null;
        data.CameraWindowLeft = null;
        data.CameraWindowTop = null;
        data.LogWindowLeft = null;
        data.LogWindowTop = null;
        data.ProcessWindowLeft = null;
        data.ProcessWindowTop = null;
        data.DockerLogWindowLeft = null;
        data.DockerLogWindowTop = null;
        data.VideoWindowLeft = null;
        data.VideoWindowTop = null;
        data.ThumbsWindowLeft = null;
        data.ThumbsWindowTop = null;
        if (!keepBrowser)
        {
            data.BrowserWindowLeft = null;
            data.BrowserWindowTop = null;
        }
    }
}
