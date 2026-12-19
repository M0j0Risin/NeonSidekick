using NeonSidekick.Settings;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// The settings whose defaults moved under scripts written before, put back as they were — for the fixtures whose scripts were
/// written against the old defaults. The eight that went off by default on 2026-09-29 (the user's call: the file, web, Obsidian,
/// SQL, ComfyUI and Home Assistant tools, <c>Shell policy</c> <c>off</c> and <c>LLM server scan mode</c> <c>disabled</c>;
/// the scripts offer every tool group, <c>ask</c>, the <c>local</c> scan finding the stub on port 1234 — since 2026-12-11, when the scan
/// setting was retired and a connect asks the saved servers alone, the stub's address saved in <c>Saved servers</c>), then two on 2026-10-21
/// (the user's calls): <c>Embedded servers enabled</c> off (the embedded scripts were written with it on) and <c>Plan gap max
/// passes</c> 50 (the gap scripts' messages say "of 5" and run to that limit), and later that day <c>Welcome splash</c> <c>off</c>
/// (the splash scripts were written with the picture at startup), and on 2026-11-07 (the user's call) <c>Timer tools</c> off (the scripts were
/// written with the timers among the standing tools), and on 2026-11-30 (the user's call) <c>Model › Mid-turn usage</c> <c>last-known</c> (the
/// scripts were written with the busy row's last-known figures), and on 2026-12-05 (the user's calls) <c>Sessions › Retention (days)</c> 0
/// (forever: the scripts' sessions were never purged), <c>Sessions › Show name</c> <c>all</c> (the scripts expect the first line on the rule)
/// and <c>Plans › Code audit › Max passes</c> 5 (the audit scripts' messages say "of 5"). The fresh-profile picture is pinned by
/// <c>AppSettingsTests.Defaults</c> and the tests that start from <c>new AppSettingsData()</c> on purpose.
/// </summary>
internal static class PreFlipDefaults
{
    /// <summary>Puts the sixteen back on <paramref name="data"/>.</summary>
    public static void Apply(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.FileTools = true;
        data.WebTools = true;
        data.ObsidianTools = true;
        data.SqlTools = true;
        data.ComfyTools = true;
        data.HomeAssistantTools = true;
        data.ShellCommandPolicy = "ask";
        data.LlmServers = LocalServers.At(1234);   // the local scan's find until 2026-12-11
        data.EmbeddedLlmServer = true;
        data.PlanGapPasses = 5;
        data.WelcomeSplashMode = "image";
        data.TimerTools = true;
        data.LlmMidTurnUsage = "last-known";
        data.SessionRetentionDays = 0;
        data.SessionShowName = "all";
        data.CodeAuditPasses = 5;
    }

    /// <summary>A fresh profile's settings with the sixteen put back.</summary>
    public static AppSettingsData Data()
    {
        var data = new AppSettingsData();
        Apply(data);
        return data;
    }
}
