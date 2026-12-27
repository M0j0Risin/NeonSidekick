using System.Globalization;
using System.Text;
using System.Text.Json;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.WebUi;

/// <summary>
/// The PC's theme on the Web UI's pages (2026-10-15, the plan's E10, behind <i>Web UI › Theme</i>): <c>/theme.css</c>, the palette's colors as
/// the page's tokens over <c>app.css</c>'s own — the accents, the tones, the grounds and the inks — and the manifest an installed page takes its
/// colors from. The pages are dark: a theme whose ink does not read on its own ground (under <see cref="MinContrast"/>) lends its accents and
/// tones alone, the page keeping its own grounds and inks. Off, an empty sheet: <c>app.css</c> stands. Pure.
/// </summary>
/// <remarks>
/// The transcript's roles follow the terminal's (2026-10-21, the user's call: a consistent experience): <c>--user</c> is the theme's <c>user</c>
/// style, the one the terminal draws the user's line in (the palette's tertiary until then, which left the page's user lines another color than
/// the PC's), and <c>--accent-3</c> its <c>accentTertiary</c> style, a review's pass lines (<see cref="UI.NoticeTone.Progress"/>). Each style
/// travels whole (<see cref="StyleTokens"/>), so a theme's <c>"bold": false</c> on its <c>user</c> (miami, commodore) reaches the page too.
/// </remarks>
public static class WebTheme
{
    /// <summary>The least contrast (WCAG's ratio) between the theme's ink and its ground for the page to take its grounds.</summary>
    public const double MinContrast = 4.5;

    /// <summary>
    /// The page's own ground (<c>app.css</c>'s <c>--bg</c>), the manifest's colors while the theme is off: black since 2026-11-20 (the
    /// user's ask: the app's windows with <i>Themed external windows</i> off), <c>#120b1f</c> until then.
    /// </summary>
    public const string PageGround = "#000000";

    /// <summary>The page's own text (<c>app.css</c>'s <c>--text</c>).</summary>
    public const string PageText = "#efe6ff";

    /// <summary><see cref="PageGround"/> as a color (2026-11-17, the admin-themes-render review's #82): the home tiles' ground while the theme is off.</summary>
    public static readonly Color PageGroundColor = new(0x00, 0x00, 0x00);

    /// <summary><see cref="PageText"/> as a color.</summary>
    public static readonly Color PageTextColor = new(0xEF, 0xE6, 0xFF);

    /// <summary>The page's own accent (<c>app.css</c>'s <c>--accent</c>).</summary>
    public const string PageAccent = "#ff4fd8";

    private sealed record KeyCache(ThemePalette Palette, bool GradientRules, string Key);

    private static KeyCache? s_key;

    /// <summary>
    /// The pulse's theme value (2026-11-16, plan sharded-hugging-puppy): the name, <c>~</c>, and a short hash of the sheet <see cref="Css"/> writes,
    /// so a theme edited under the same name (<c>/theme edit</c>) re-links the page's sheet too. The pages only compare it and put it in
    /// <c>?v=</c>. Worked out once per palette (the pulse runs often; <see cref="Theme.Use"/> swaps the palette whole) and per
    /// <paramref name="gradientRules"/> (<i>Gradient rules</i>, 2026-12-26: a flip changes <c>--rule-image</c>, so it re-links the sheet too).
    /// </summary>
    public static string Key(ThemePalette palette, bool gradientRules)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (s_key is { } cached && ReferenceEquals(cached.Palette, palette) && cached.GradientRules == gradientRules)
        {
            return cached.Key;
        }

        uint hash = Platform.Fnv1a.Hash(Css(palette, on: true, gradientRules));   // stable across runs, unlike string.GetHashCode
        string key = palette.Name + "~" + hash.ToString("x8", CultureInfo.InvariantCulture);
        s_key = new KeyCache(palette, gradientRules, key);
        return key;
    }

    /// <summary>
    /// <c>/theme.css</c> for <paramref name="palette"/>; empty while <paramref name="on"/> is off. <paramref name="gradientRules"/> is <i>Gradient
    /// rules</i>, handed in so this stays pure (<see cref="RuleImage"/>).
    /// </summary>
    public static string Css(ThemePalette palette, bool on, bool gradientRules = true)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (!on)
        {
            return "";
        }

        var css = new StringBuilder("/* The profile's theme, ").Append(CommentSafe(palette.Name)).Append(" (2026-10-15, Web UI › Theme). */\n:root {\n");
        void Token(string name, Color color) => css.Append("  ").Append(name).Append(": ").Append(Hex(color)).Append(";\n");
        // Built here, never the pickers' cache (2026-10-22, a review: a request's thread and the PC's /theme preview rebuilt one shared slot in turn).
        var styles = Theme.StylesBuilt(palette);
        bool readable = Readable(palette);

        // The accents are lent to app.css's dark page unless the theme is an unreadable light one (2026-11-17, the admin-themes-render
        // review's #86: a daylight theme's deep accents on the dark page): a dark theme's were made for a dark page, read or not.
        if (readable || !ColorContrast.IsLight(palette.Bg))
        {
            Token("--accent", palette.Primary);
            Token("--accent-2", palette.Secondary);
            // A botchat's speakers (2026-11-12, plan what-would-it-take-tingly-ullman): the six hues the terminal names them in, in its order
            // (ChatScreen.SpeakerColor); slot 2 is the palette's Tertiary, not --accent-3.
            Token("--speaker-0", palette.Primary);
            Token("--speaker-1", palette.Secondary);
            Token("--speaker-2", palette.Tertiary);
            Token("--speaker-3", palette.Highlight);
            Token("--speaker-4", palette.Warm);
            Token("--speaker-5", palette.Tint);
            StyleTokens(css, "--accent-3", styles(ThemeStyleSlot.AccentTertiary), readable);
            StyleTokens(css, "--user", styles(ThemeStyleSlot.User), readable);
            Token("--ok", palette.Good);
            Token("--error", palette.Bad);
            Token("--warn", palette.Warn);
        }

        if (readable)
        {
            Token("--bg", palette.Bg);
            Token("--panel", palette.PanelBg);
            Token("--panel-2", Theme.Mix(palette.PanelBg, palette.Ink, 0.08));
            Token("--line", Theme.Mix(palette.PanelBg, palette.Dim, 0.35));
            Token("--text", palette.Ink);
            Token("--dim", palette.Dim);
            Token("--rule-text", styles(ThemeStyleSlot.PaneRule).Foreground);   // the session's name on the rule, flat as ScreenPane.WriteUpperRule's (2026-12-27)
            css.Append("  --rule-image: ").Append(RuleImage(palette, gradientRules, styles(ThemeStyleSlot.PaneRule).Foreground)).Append(";\n");

            // The diff slabs and the code block's ground as the terminal draws them, the text on the accent and on the error, and the code
            // colors through the export's map: for any readable theme (2026-11-17, #123, #39: app.css's own were tuned for its own ground, not
            // the theme's ground).
            Token("--diff-add", Theme.Mix(palette.Bg, palette.Good, Theme.DiffSlabShare));
            Token("--diff-del", Theme.Mix(palette.Bg, palette.Bad, Theme.DiffSlabShare));
            var block = styles(ThemeStyleSlot.MarkdownCodeBlock);
            Token("--code-bg", block.Background == Color.Default ? palette.PanelBg : block.Background);
            Token("--on-accent", OnColor(palette.Primary, palette));
            Token("--on-error", OnColor(palette.Bad, palette));
            foreach (var (kind, slot) in Theme.CodeSlots)
            {
                if (Pdf.PdfHtml.CodeClass(kind) is { } name && styles(slot).Foreground != Color.Default)
                {
                    Token("--" + name, styles(slot).Foreground);
                }
            }
        }

        if (readable && ColorContrast.IsLight(palette.Bg))
        {
            // The scheme and the gradient's far end only on a light page (2026-11-16, the daylight themes); the rest go to any readable theme (#123).
            css.Append("  color-scheme: light;\n");
            Token("--bg-mix", Color.Black);
        }

        return css.Append("}\n").ToString();
    }

    /// <summary>
    /// The page's rules as the terminal draws its own (2026-12-26, the user's pick, the draft pane like the terminal's): the theme's quiet
    /// gradient (<see cref="Theme.QuietStops"/>, tuned to the theme's ground, so only a <see cref="Readable"/> theme sends it), or the flat
    /// <c>paneRule</c> color for a solid theme, a theme with its own <c>paneRule</c>, and while <i>Gradient rules</i> is off.
    /// </summary>
    private static string RuleImage(ThemePalette palette, bool gradientRules, Color flat)
    {
        var stops = gradientRules ? Theme.QuietStops(palette) : null;
        var line = stops is { Length: > 1 } ? stops : [flat, flat];
        return "linear-gradient(90deg, " + string.Join(", ", line.Select(Hex)) + ")";
    }

    /// <summary>
    /// The ground the page shows (2026-11-17, the admin-themes-render review's #82): the theme's <see cref="ThemePalette.Bg"/> while
    /// <paramref name="on"/> (<i>Web UI › Theme</i>) and the theme <see cref="Readable"/>, else <c>app.css</c>'s own.
    /// </summary>
    public static Color GroundOf(ThemePalette palette, bool on)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return on && Readable(palette) ? palette.Bg : PageGroundColor;
    }

    /// <summary>The page's text beside <see cref="GroundOf"/>: the theme's ink when it sends its grounds, else <c>app.css</c>'s.</summary>
    public static Color InkOf(ThemePalette palette, bool on)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return on && Readable(palette) ? palette.Ink : PageTextColor;
    }

    /// <summary>The page's ground or its ink, whichever reads better on <paramref name="fill"/>: the text on a button or badge of that color.</summary>
    internal static Color OnColor(Color fill, ThemePalette palette) =>
        ColorContrast.Contrast(palette.Bg, fill) >= ColorContrast.Contrast(palette.Ink, fill) ? palette.Bg : palette.Ink;

    /// <summary>
    /// A theme style as the page's tokens (2026-10-21): <paramref name="name"/> its foreground, then <c>-weight</c>, <c>-font-style</c> and
    /// <c>-decoration</c> from its decoration, and <c>-bg</c> only when it has a background and <paramref name="grounds"/> (the theme <see cref="Readable"/>:
    /// 2026-10-22, a review, a light theme's ground reached the dark page under ink meant for the light one) — <c>app.css</c> holds each one's default.
    /// </summary>
    internal static void StyleTokens(StringBuilder css, string name, Style style, bool grounds = true)
    {
        ArgumentNullException.ThrowIfNull(css);
        void Line(string suffix, string value) => css.Append("  ").Append(name).Append(suffix).Append(": ").Append(value).Append(";\n");
        Line("", Hex(style.Foreground));
        Line("-weight", style.Decoration.HasFlag(Decoration.Bold) ? "700" : "400");
        Line("-font-style", style.Decoration.HasFlag(Decoration.Italic) ? "italic" : "normal");
        Line("-decoration", style.Decoration.HasFlag(Decoration.Underline) ? "underline" : "none");
        if (grounds && style.Background != Color.Default)
        {
            Line("-bg", Hex(style.Background));
        }
    }

    /// <summary>
    /// <paramref name="text"/> safe inside a CSS comment: every <c>*/</c> gone, however nested (2026-10-19, the review: one pass turned <c>**//</c>
    /// back into <c>*/</c>, and a user theme's name closed the comment in a sheet served before sign-in). Since 2026-10-30 (review F40) every
    /// <c>&lt;</c> and <c>&gt;</c> goes too: a session export's sheet sits in the page's own <c>&lt;style&gt;</c>, which a <c>&lt;/style&gt;</c> in
    /// a theme's name would close.
    /// </summary>
    internal static string CommentSafe(string text)
    {
        text = text.Replace("<", "", StringComparison.Ordinal).Replace(">", "", StringComparison.Ordinal);
        while (text.Contains("*/", StringComparison.Ordinal))
        {
            text = text.Replace("*/", "", StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>Whether the theme's ink reads on its ground (<see cref="MinContrast"/>), so the page may take its grounds and inks.</summary>
    public static bool Readable(ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return ColorContrast.Contrast(palette.Ink, palette.Bg) >= MinContrast && ColorContrast.Contrast(palette.Ink, palette.PanelBg) >= MinContrast;
    }

    /// <summary><c>#rrggbb</c>.</summary>
    public static string Hex(Color color) => "#" + color.ToHex().ToLowerInvariant();

    /// <summary>
    /// The manifest an installed page reads (E8): the app's name, the chat as its start, standalone, its two icons, and the theme's ground (the
    /// page's own while the theme is off or does not read), its status bar's color too since 2026-12-26: the header sits on the page's ground.
    /// </summary>
    public static string Manifest(ThemePalette palette, bool on)
    {
        ArgumentNullException.ThrowIfNull(palette);
        bool theme = on && Readable(palette);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("name", "NeonSidekick");
            json.WriteString("short_name", "NeonSidekick");
            json.WriteString("start_url", "/");
            json.WriteString("scope", "/");
            json.WriteString("display", "standalone");
            json.WriteString("background_color", theme ? Hex(palette.Bg) : PageGround);
            json.WriteString("theme_color", theme ? Hex(palette.Bg) : PageGround);
            json.WriteStartArray("icons");
            foreach (int size in new[] { 192, 512 })
            {
                string sizes = size.ToString(CultureInfo.InvariantCulture) + "x" + size.ToString(CultureInfo.InvariantCulture);
                json.WriteStartObject();
                json.WriteString("src", "/icon-" + size.ToString(CultureInfo.InvariantCulture) + ".png");
                json.WriteString("sizes", sizes);
                json.WriteString("type", "image/png");
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
