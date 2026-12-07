using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.App;

/// <summary>
/// The words of the jobs that run behind the input line (2026-09-29, <see cref="BackgroundJobs"/>): their strip glyphs and the
/// notices around them. Pure statics, every string pinned.
/// </summary>
public static class BackgroundJobText
{
    /// <summary>An embedded model downloading.</summary>
    public const string DownloadGlyph = Web.WebSources.DownloadGlyph;

    /// <summary>The MCP servers connecting (the glyph <c>/mcp</c> and the toolbar already wear).</summary>
    public const string McpGlyph = Mcp.McpText.Glyph;

    /// <summary>
    /// Voice input setting up: the studio microphone, not the <c>/stt</c> switch's hand-held one (whose click turns it off),
    /// as <see cref="SpeechGlyph"/> is to the <c>/tts</c> switch's speaker. A headset until 2026-10-03 (the user's call:
    /// headphones read as output). U+1F399 with the variation selector, the <c>🏷️</c> shape: the strip's walk keeps the
    /// selector with its glyph, so the double-click's hit is this whole string.
    /// </summary>
    public const string VoiceGlyph = "🎙️";

    /// <summary>Speech output setting up: the quiet speaker, not the <c>/tts</c> switch's loud one.</summary>
    public const string SpeechGlyph = "🔈";

    /// <summary>
    /// The embedded model's first-prompt warm-up (2026-12-02): a teapot warming. A plain two-cell emoji with no variation selector, which
    /// Windows Terminal draws evenly, used nowhere else in the app.
    /// </summary>
    public const string WarmupGlyph = "🫖";

    /// <summary>A job's strip glyph. Pinned.</summary>
    public static string Glyph(BackgroundJobKind kind) => kind switch
    {
        BackgroundJobKind.EmbeddedDownload => DownloadGlyph,
        BackgroundJobKind.Mcp => McpGlyph,
        BackgroundJobKind.Voice => VoiceGlyph,
        BackgroundJobKind.Warmup => WarmupGlyph,
        _ => SpeechGlyph,
    };

    /// <summary>The kind's word in the log: <c>voice</c>, <c>speech</c>, <c>MCP</c>, <c>download</c>, <c>warm-up</c>. Pinned.</summary>
    public static string LogName(BackgroundJobKind kind) => kind switch
    {
        BackgroundJobKind.EmbeddedDownload => "download",
        BackgroundJobKind.Mcp => "MCP",
        BackgroundJobKind.Voice => "voice",
        BackgroundJobKind.Warmup => "warm-up",
        _ => "speech",
    };

    /// <summary>
    /// A job's end in the log with its time (2026-12-02, so a slow start can be read from the log): <c>voice ended ok after 1.9 s</c>,
    /// <c>… was cancelled after …</c>, <c>… failed after …</c>, <c>… was dropped after …</c> (superseded, stopped, or the exit). Pinned.
    /// </summary>
    public static string EndLogLine(BackgroundJobKind kind, JobEnd end, bool dropped, TimeSpan elapsed)
    {
        string how = dropped ? "was dropped" : end switch
        {
            JobEnd.Ok => "ended ok",
            JobEnd.Cancelled => "was cancelled",
            _ => "failed",
        };
        return LogName(kind) + " " + how + " after " + elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>The spinner's words while a turn waits for the warm-up to finish (2026-12-02): its half-read prompt isn't thrown away.</summary>
    public const string WaitingForWarmup = "warming up the model…";

    /// <summary>Esc on the warm-up's wait (2026-12-03, the review's #20): the line goes back and the warm-up runs on. Pinned.</summary>
    public const string WarmupWaitStopped = WarmupGlyph + " stopped waiting for the warm-up; it runs on, so try again when it's done";

    /// <summary>The cancelled notice when the warm-up's 🫖 is double-clicked (2026-12-02).</summary>
    public const string WarmupCancelled = WarmupGlyph + " warm-up cancelled; the first message reads the whole prompt";

    /// <summary>The notice as an embedded download starts behind the line; /downloads named since 2026-12-07 (a double-click on 📥 opens it, no pause).</summary>
    public static string DownloadStarted(EmbeddedModel model) =>
        $"{DownloadGlyph} downloading {model.Display} in the background; /downloads pauses or cancels it";

    /// <summary>The same model picked again while it downloads.</summary>
    public static string AlreadyDownloading(EmbeddedModel model) => $"{model.Display} is already downloading or queued (/downloads)";

    /// <summary>A download that finished after another server was picked: installed, not switched to.</summary>
    public static string InstalledNotSwitched(EmbeddedModel model) => $"{model.Display} installed; pick it in /server to use it";

    /// <summary>Push-to-talk while voice input still sets up, with the strip's progress when there is one.</summary>
    public static string VoiceSettingUp(string? progress) =>
        "voice input is still setting up (" + VoiceGlyph + (string.IsNullOrEmpty(progress) ? "" : " " + progress) + ")";

    /// <summary>A <c>/mcp</c> action that would wait for the wave to finish.</summary>
    public const string McpStillConnecting = "the MCP servers are still connecting; try again once " + McpGlyph + " leaves the lower rule";
}
