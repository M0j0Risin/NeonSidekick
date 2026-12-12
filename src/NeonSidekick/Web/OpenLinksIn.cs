using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Web;

/// <summary>Where a link the model opens goes (<see cref="OpenLinksIn"/>).</summary>
public enum OpenLinksInKind
{
    /// <summary>The user's default browser, through the shell.</summary>
    DefaultBrowser,

    /// <summary>The app's own Browser window, one page at a time.</summary>
    BrowserWindow,

    /// <summary>
    /// The Browser window, and the model may read and use the page there with the <c>browser_*</c> tools (2026-12-09, the twinkling-stream
    /// plan's Item #3: one picker, not a second switch).
    /// </summary>
    BrowserControl,
}

/// <summary>
/// The setting <c>Web › Browser open</c> since 2026-11-06, the user's wording; <c>Web open links in</c> before that (2026-10-13, the user's ask and name): <c>default-browser</c>, <c>browser-window</c> or (2026-12-09, Item #3) <c>browser-control</c>, the
/// <see cref="Viewer.BrowserPrivacy"/> shape. It moves <c>open_url</c> and <c>/webui browser</c> (Ctrl+W): the file tool <c>open</c>, the video
/// window's links, <c>/docker</c>'s port links and the Browser window's own open-in-default button keep the default browser. Under
/// <c>browser-window</c> a link goes to the Browser window when one can be had now, else to the default browser with the reason
/// (headless, macOS, no WebView2 runtime, a bot check waiting in it). Under <c>browser-control</c> the link goes to the window too and the model
/// drives the page there; a link the network mode or the user refused opens nowhere. <see cref="Resolve"/> is the one place the saved string becomes the
/// enum: a hand-edited value that is neither reads as <see cref="Default"/>, with a warning once. Pure; pinned.
/// </summary>
public static class OpenLinksIn
{
    public const string DefaultBrowser = "default-browser";
    public const string BrowserWindow = "browser-window";
    public const string BrowserControl = "browser-control";

    /// <summary>
    /// The Browser window, the compiled default since 2026-12-10 (the user's call; <c>default-browser</c> before): where no window can be had
    /// (headless, macOS before 14, no WebView2, a bot check waiting) the link still goes to the default browser with the reason. Pinned.
    /// </summary>
    public const string Default = BrowserWindow;

    /// <summary>The choices in menu order.</summary>
    public static readonly string[] Names = { DefaultBrowser, BrowserWindow, BrowserControl };

    private const string Category = "Web";

    /// <summary>The unknown value last warned of, so <see cref="Resolve"/> warns once per value (it is read at every call).</summary>
    private static string? s_warned;

    /// <summary>Trims and ignores case; false (and <see cref="OpenLinksInKind.DefaultBrowser"/>) for anything that is not one of <see cref="Names"/>.</summary>
    public static bool TryParse(string? text, out OpenLinksInKind kind)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case DefaultBrowser: kind = OpenLinksInKind.DefaultBrowser; return true;
            case BrowserWindow: kind = OpenLinksInKind.BrowserWindow; return true;
            case BrowserControl: kind = OpenLinksInKind.BrowserControl; return true;
            default: kind = OpenLinksInKind.DefaultBrowser; return false;
        }
    }

    /// <summary>The saved word for <paramref name="kind"/>.</summary>
    public static string Name(OpenLinksInKind kind) => kind switch
    {
        OpenLinksInKind.BrowserWindow => BrowserWindow,
        OpenLinksInKind.BrowserControl => BrowserControl,
        _ => DefaultBrowser,
    };

    /// <summary>Whether links go to the Browser window under <paramref name="kind"/>: <c>browser-window</c> or <c>browser-control</c>.</summary>
    public static bool UsesWindow(OpenLinksInKind kind) => kind is OpenLinksInKind.BrowserWindow or OpenLinksInKind.BrowserControl;

    /// <summary>The menu hint next to a choice.</summary>
    public static string Describe(string name) => name switch
    {
        DefaultBrowser => "links the model opens (open_url) go to your default browser",
        BrowserWindow => "links the model opens go to the app's Browser window, one page at a time",
        BrowserControl => "links the model opens go to the app's Browser window, and the model can read and use the page (asks per site)",
        _ => "",
    };

    /// <summary>The choice in force for <paramref name="effective"/>; an unknown saved value warns once and uses <see cref="Default"/>.</summary>
    public static OpenLinksInKind Resolve(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (TryParse(effective.WebOpenLinksIn, out var kind))
        {
            return kind;
        }

        if (!string.Equals(Interlocked.Exchange(ref s_warned, effective.WebOpenLinksIn), effective.WebOpenLinksIn, StringComparison.Ordinal))
        {
            DiagnosticLog.Warn(Category, $"{nameof(AppSettingsData.WebOpenLinksIn)}='{effective.WebOpenLinksIn}' is not one of {string.Join(", ", Names)}. Using {Default}.");
        }

        TryParse(Default, out var fallback);
        return fallback;
    }
}
