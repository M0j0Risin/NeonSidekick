using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using NeonSidekick.Llm;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What the About tab is built from: the version, the runtime the process runs on, the machine,
/// and the folders the app writes to. Read once per show by <see cref="Runtime"/>; tests build one by hand.
/// </summary>
/// <param name="Version">The app version, <c>major.minor.patch</c>.</param>
/// <param name="Framework">The runtime's own description (<c>.NET 10.0.0</c>).</param>
/// <param name="NativeAot">True in the published binary, false under the JIT (<c>dotnet run</c>).</param>
/// <param name="Architecture">The process architecture, lowercased (<c>x64</c>).</param>
/// <param name="Os">The OS description (<c>Microsoft Windows 10.0.26200</c>).</param>
/// <param name="ExecutablePath">The running executable, null when the runtime cannot tell.</param>
/// <param name="HomeDirectory">The settings home: the models and the profiles.</param>
/// <param name="ProfileDirectory">The loaded profile's directory.</param>
/// <param name="ModelsDirectory">Where the Whisper, Silero, Vosk and Kokoro models live.</param>
/// <param name="Commit">The commit the build came from, eight characters (<see cref="BuildInfo.Commit"/>, 2026-12-15); empty when unknown.</param>
/// <param name="CrashLogPath">The crash log when there is one (2026-12-15), else null: the row shows only then.</param>
public sealed record AboutFacts(
    string Version,
    string Framework,
    bool NativeAot,
    string Architecture,
    string Os,
    string? ExecutablePath,
    string HomeDirectory,
    string ProfileDirectory,
    string ModelsDirectory,
    string Commit = "",
    string? CrashLogPath = null)
{
    /// <summary>
    /// The facts of this process. <see cref="RuntimeFeature.IsDynamicCodeSupported"/> is false only
    /// under NativeAOT, so it names the build without a define; nothing here is reflective.
    /// </summary>
    public static AboutFacts Runtime(string version, string homeDirectory, string profileDirectory, string modelsDirectory) =>
        new(
            version,
            RuntimeInformation.FrameworkDescription,
            !RuntimeFeature.IsDynamicCodeSupported,
            RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
            RuntimeInformation.OSDescription,
            Environment.ProcessPath,
            homeDirectory,
            profileDirectory,
            modelsDirectory,
            BuildInfo.Commit,
            CrashLogIn(homeDirectory));

    /// <summary>The home's crash log (<see cref="Diagnostics.CrashReport.FileName"/>) when it exists, else null; a check that fails is none.</summary>
    public static string? CrashLogIn(string homeDirectory)
    {
        try
        {
            string path = Path.Combine(homeDirectory, Diagnostics.CrashReport.FileName);
            return File.Exists(path) ? path : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>One third-party part the app ships with or talks to: what it is, which version, under which licence, and what it does here.</summary>
public sealed record Component(string Name, string Version, string License, string Role);

/// <summary>
/// The words for <c>/about</c>: an info pane with an About tab (the app, the runtime, the folders,
/// the servers it talks to), a Components tab (every third-party package and model with its
/// version and licence — a pinned list a test checks against the project file) and a Licence tab
/// (the repository's <c>LICENSE</c> — GPL-3.0 since 2026-09-20, MIT before — embedded in the exe), the same as
/// plain lines for a console without the pane. Pure statics, every string pinned. The Models tab (2026-10-09, each embedded catalog repository
/// and its page) went 2026-12-09 (Item #20, the user's ask): every model page links its repository now. <c>Text</c> cells, never <c>Markup</c>: a path may hold brackets.
/// </summary>
public static class AboutText
{
    /// <summary>
    /// The info pane's strip label. ℹ️ since 2026-10-07 (the user's ask): a text-default letter carrying U+FE0F, two cells to
    /// <see cref="UI.TextCells"/> as Windows Terminal draws it, so the space after it stays a real cell.
    /// </summary>
    public const string Label = "ℹ️ About";

    /// <summary>The tab titles.</summary>
    public const string AboutTabTitle = "General";
    public const string ComponentsTabTitle = "Components";
    public const string LicenseTabTitle = "License";

    /// <summary>The tab for the metasearch's license (2026-11-06), titled so it can't be taken for the app's own. Pinned.</summary>
    public const string AgplLicenseTabTitle = "License (AGPL)";

    /// <summary>The second line of the About tab.</summary>
    public const string Copyright = "© 2026 Christopher Nelson";
    public const string LicenseName = "GNU GPL v3";
    public const string LicenseNote = "(the License tab)";

    /// <summary>
    /// The third line of the About tab (2026-10-04, the user's ask: the repository's name and link on the General tab): plain
    /// text, no click of ours — Windows Terminal finds the address itself. Pinned.
    /// </summary>
    public const string RepositoryName = "NeonSidekick on GitHub";
    public const string RepositoryUrl = "https://github.com/M0j0Risin/NeonSidekick";

    /// <summary>The source of one version: its tag.</summary>
    public static string SourceUrl(string version) => RepositoryUrl + "/tree/v" + version;

    /// <summary>The folder a file of one version is linked under (2026-11-08, the Web UI's About page links both licenses): its tag's blob.</summary>
    public static string SourceFileUrl(string version) => RepositoryUrl + "/blob/v" + version + "/";

    /// <summary>The About tab's row labels, in order.</summary>
    public const string RuntimeLabel = "Runtime";
    public const string OsLabel = "OS";
    public const string ExecutableLabel = "Executable";
    public const string HomeLabel = "Home";
    public const string ProfileLabel = "Profile";
    public const string ModelsLabel = "Models";
    /// <summary>The embedded runtime's row, "Embedded" until 2026-12-15 (the user's ask: the row's block holds it alone now).</summary>
    public const string LlamaCppLabel = "llama.cpp";

    /// <summary>The crash log's row (2026-12-15, the user's ask), in the folders' block, only while the file is there.</summary>
    public const string CrashLogLabel = "Crash log";

    /// <summary>The Executable row when the runtime cannot name the process.</summary>
    public const string UnknownExecutable = "(unknown)";

    /// <summary>The build, on the Runtime row.</summary>
    public const string NativeAotBuild = "native AOT";
    public const string JitBuild = "JIT";


    /// <summary>The Components tab's column headings.</summary>
    public const string ComponentHeading = "Component";
    public const string VersionHeading = "Version";
    public const string LicenseHeading = "License";

    /// <summary>The version cell of a part that is not versioned here: the Whisper and Vosk models (one file per size or name).</summary>
    public const string Unversioned = "—";

    private const string Sep = " · ";

    /// <summary>
    /// The note a Windows-only component's name ends with on macOS (2026-10-06: a Mac reads that it does nothing there); nothing elsewhere.
    /// On the name since 2026-12-15, when the Components tab lost its Role column (the note's home until then).
    /// </summary>
    private static string WindowsOnlyNote => OperatingSystem.IsMacOS() ? " (Windows only)" : "";

    /// <summary>
    /// Every third-party part, A to Z by name, case ignored, ordinal (2026-12-09, Item #21, the user's ask: the order they were added in, the
    /// user's of 2026-09-20, was hard to scan), sorted once over the list as written so a new row lands in place: the packages and the
    /// models (a model beside its package only where the alphabet puts it) — the versions the project file
    /// names (<c>AboutTextTests</c> reads it and fails when a bump leaves this list behind), the
    /// models voice input, the wake word and the in-process TTS download. The TTS server the user
    /// runs and the generated timezone table are not listed (the user's call). The scripts embedded for the headless browser (pdf.js,
    /// pdf-lib, mermaid) since 2026-12-15, their versions the ones each <c>assets/&lt;name&gt;/README.md</c> records (a test reads them). A
    /// license cell names a bundled part's stronger license beside the package's own (libgit2, espeak-ng), the Role column that said
    /// so gone from the tab. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<Component> Components = SortedByName(
    [
        new("Spectre.Console", "0.57.2", "MIT", "the terminal UI: the transcript, the panes, the thumbnails"),
        new("Microsoft.Extensions.AI (+ .OpenAI)", "10.8.3", "MIT", "the chat client and the tool loop over the OpenAI SDK"),
        new("OpenAI (.NET SDK)", "2.12.0", "MIT", "the OpenAI-compatible wire format"),
        new("Microsoft.ML.OnnxRuntime", "1.22.0", "MIT", "the CPU inference runtime KokoroSharp runs on"),
        new("Microsoft.Data.Sqlite", "10.0.12", "MIT", "the session store; bundles SQLite (public domain) with FTS5 through SQLitePCLRaw (Apache-2.0)"),
        new("ModelContextProtocol.Core", "2.2.0", "Apache-2.0", "MCP client"),
        new("LibGit2Sharp", "0.32.0", "MIT", "sandboxed git tools"),   // the user's wording, 2026-10-03
        new("LibGit2Sharp.NativeBinaries", "2.0.324", "MIT + GPL-2.0 (libgit2)", "libgit2 prebuilt for win-x64 (GPL-2.0 with the linking exception)"),
        new("Microsoft.Data.SqlClient", "7.1.0", "MIT", "the SQL tools' SQL Server client, with its native SNI network layer"),
        new("Microsoft.SqlServer.TransactSql.ScriptDom", "180.107.0", "MIT", "the T-SQL parser behind the SQL tools' read-only gate"),
        new("Oracle.ManagedDataAccess.Core", "23.26.301", "Oracle Free Use Terms", "the Oracle tools' fully managed Oracle client (ODP.NET Core)"),
        new("MySqlConnector", "2.6.2", "MIT", "the MySQL tools' fully managed MySQL and MariaDB client"),
        new("Npgsql", "10.0.3", "PostgreSQL", "the PostgreSQL tools' fully managed client, built slim for NativeAOT"),
        new("DuckDB.NET.Data.Full", "1.5.6.1", "MIT", "the DuckDB tools' client, with DuckDB's native engine (MIT)"),   // 2026-10-25
        new("KokoroSharp", "0.8.0", "MIT + GPL-3.0 (espeak-ng)", "Kokoro in-process; bundles espeak-ng (GPL-3.0) for the non-English voices"),
        new("Kokoro-82M model", "1.0", "Apache-2.0", "the TTS model in-process, downloaded on first use"),
        new("Whisper.net", "1.9.1", "MIT", "whisper.cpp bindings: speech-to-text and the Silero VAD in-process"),
        new("Whisper ggml models", Unversioned, "MIT", "OpenAI's Whisper weights, downloaded on first use"),
        new("Vosk", "0.3.38", "Apache-2.0", "the wake-word recognizer in-process"),
        new("Vosk models", Unversioned, "Apache-2.0", "wake-word models, downloaded on first use"),
        new("Silero VAD", "6.2.0", "MIT", "the voice-activity model, downloaded on first use"),
        new("PhotoSauce.MagicScaler", "0.15.0", "MIT", OperatingSystem.IsMacOS() ? "image decode, edit and downscale through Apple's ImageIO codecs" : "image decode and downscale through Windows' WIC codecs" + WindowsOnlyNote),
        new("mermaid", "12.2.0", "MIT", "draws render_picture's diagrams in the headless browser, embedded"),   // 2026-12-15, assets/mermaid
        new("pdf.js (pdfjs-dist)", "4.10.38", "Apache-2.0", "reads PDFs in the headless browser, embedded"),   // 2026-12-15, assets/pdfjs
        new("pdf-lib (@cantoo/pdf-lib)", "2.11.1", "MIT", "edits PDFs in the headless browser, embedded"),   // 2026-12-15, assets/pdflib
        new("Markdig", "1.3.2", "BSD-2-Clause", "the Markdown reader behind the styled transcript"),
        new("Microsoft.Web.WebView2" + WindowsOnlyNote, "1.0.4258.31", "BSD-3-Clause", "the video window's WebView2 loader; the browser is Windows' WebView2 Runtime"),   // 2026-10-05
        new("llama.cpp (llama-server)", EmbeddedLlm.LlamaRelease.Tag, "MIT", "embedded LLM server, downloaded on first use"),   // 2026-09-29; the user's wording 2026-10-03
        new("ASP.NET Core (Kestrel)", Environment.Version.ToString(3), "MIT", "the Web UI's HTTP server, part of .NET"),   // 2026-10-14
        new("System.Security.Cryptography.Pkcs", "10.0.13", "MIT", "the SQL Server and Oracle clients' signing, pinned past an audited version"),   // 2026-10-14
        new("SearXNG.Net", "SearXNG 3e95f6c", "AGPL-3.0-or-later", "the built-in metasearch, a .Net port of SearXNG"),   // 2026-11-06
        new("HtmlAgilityPack", "1.13.1", "MIT", "the metasearch's HTML parser"),   // 2026-11-06
    ]);   // the Gemma 4 (GGUF) row gone 2026-10-03, the user's call

    /// <summary><paramref name="components"/> A to Z by name, case ignored, ordinal (2026-12-09, Item #21).</summary>
    private static Component[] SortedByName(Component[] components) => [.. components.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The manifest resource the project file embeds the repository's <c>LICENSE</c> as.</summary>
    public const string LicenseResourceName = "LICENSE";

    /// <summary>The manifest resource the project file embeds the metasearch's <c>LICENSE-AGPL</c> as (2026-11-06).</summary>
    public const string AgplLicenseResourceName = "LICENSE-AGPL";

    /// <summary>
    /// The repository's <c>LICENSE</c>, verbatim (the GPL-3.0 text since 2026-09-20, MIT before): embedded
    /// by the project file and read once from the manifest, LF-normalised with one trailing line break;
    /// a test compares it with the file. Empty when the resource is missing (a build without it), never a throw.
    /// </summary>
    public static string LicenseText => _licenseText ??= ReadLicense(LicenseResourceName);

    /// <summary>The metasearch's license, verbatim, read and normalized as <see cref="LicenseText"/> is (2026-11-06).</summary>
    public static string AgplLicenseText => _agplLicenseText ??= ReadLicense(AgplLicenseResourceName);

    private static string? _licenseText;
    private static string? _agplLicenseText;

    private static string ReadLicense(string resource)
    {
        using var stream = typeof(AboutText).Assembly.GetManifestResourceStream(resource);
        if (stream is null)
        {
            return "";
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n') + "\n";
    }

    // ── The lines ───────────────────────────────────────────────────────────

    /// <summary><c>NeonSidekick v0.2.0</c>, the <c>v</c> as the header has it (2026-12-19, the user's ask).</summary>
    public static string TitleLine(AboutFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        // The commit beside the version since 2026-12-15 (the user's ask): builds between releases all say the same version.
        return SidekickApp.Name + " v" + facts.Version + (facts.Commit.Length > 0 ? " (" + facts.Commit + ")" : "");
    }

    /// <summary><c>© 2026 Christopher Nelson · GNU GPL v3 (the Licence tab)</c>.</summary>
    public static string CopyrightLine => Copyright + Sep + LicenseName + " " + LicenseNote;

    /// <summary><c>NeonSidekick on GitHub · https://github.com/M0j0Risin/NeonSidekick</c> (2026-10-04).</summary>
    public static string RepositoryLine => RepositoryName + Sep + RepositoryUrl;

    /// <summary><c>.NET 10.0.0 · native AOT · x64</c>, or <c>· JIT ·</c> under <c>dotnet run</c>.</summary>
    public static string RuntimeLine(AboutFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.Framework + Sep + (facts.NativeAot ? NativeAotBuild : JitBuild) + Sep + facts.Architecture;
    }

    /// <summary>
    /// The Llama.cpp row's parts (the Embedded row, 2026-09-29): the pinned llama.cpp build and where its runtimes live, each a line of its
    /// own on the tab since 2026-12-15 (the user's ask: a path wrapped mid-phrase). The models folder left it that day (the Models row's plus
    /// <c>llm</c>), and the label names the project since, so the build stands alone; the folder's "runtimes in" lead went the same day (the user's ask).
    /// </summary>
    public static IReadOnlyList<string> LlamaCppParts(AboutFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return [EmbeddedLlm.LlamaRelease.Tag, Path.Combine(facts.HomeDirectory, "llama")];
    }

    /// <summary>The Llama.cpp row as one line, for the plain lines: <c>b13146 · &lt;home&gt;\llama</c>.</summary>
    public static string LlamaCppLine(AboutFacts facts) => string.Join(Sep, LlamaCppParts(facts));

    /// <summary>
    /// The About tab's labelled rows, in order: the label and its value. 2026-12-15, the user's asks: the LLM servers row (the ports
    /// <c>/server</c> looked on, a scan retired 2026-12-11) and the Speech row (how the engines are built, the Components tab's) went;
    /// the crash log joined the folders, only while there is one.
    /// </summary>
    public static IReadOnlyList<(string Label, string Value)> AboutRows(AboutFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var rows = new List<(string Label, string Value)>
        {
            (RuntimeLabel, RuntimeLine(facts)),
            (OsLabel, facts.Os),
            (ExecutableLabel, facts.ExecutablePath ?? UnknownExecutable),
            (HomeLabel, facts.HomeDirectory),
            (ProfileLabel, facts.ProfileDirectory),
            (ModelsLabel, facts.ModelsDirectory),
        };
        if (facts.CrashLogPath is { Length: > 0 } crashLog)
        {
            rows.Add((CrashLogLabel, crashLog));
        }

        rows.Add((LlamaCppLabel, LlamaCppLine(facts)));
        return rows;
    }

    // ── The tabs ────────────────────────────────────────────────────────────

    /// <summary>The About tab: the title, the copyright line and the repository's (2026-10-04), then the rows as two columns, the folders and the engines set apart by a blank row.</summary>
    public static IRenderable AboutTab(AboutFacts facts)
    {
        var rows = AboutRows(facts);
        var grid = ChatScreen.TwoColumns();
        for (int i = 0; i < rows.Count; i++)
        {
            // Three blocks: the runtime and the machine, the folders (the crash log last, when there is one), the embedded runtime (2026-12-15).
            if (rows[i].Label is HomeLabel or LlamaCppLabel)
            {
                grid.AddRow(new Text(" "), new Text(""));
            }

            // Llama.cpp a part to a line (2026-12-15), so a long one wraps in its own line, never into the next part's.
            string value = rows[i].Label == LlamaCppLabel ? string.Join("\n", LlamaCppParts(facts)) : rows[i].Value;
            grid.AddRow(new Text(rows[i].Label, Theme.AccentSecondary), new Text(value, Theme.Body));
        }

        return new Indented(new Rows(
            new Text(TitleLine(facts), Theme.Label),
            new Text(CopyrightLine, Theme.DimText),
            new Text(RepositoryLine, Theme.DimText),
            new Text(" "),
            grid), SystemPromptSummary.BodyIndent);
    }

    /// <summary>
    /// The Components tab: a heading row, then one line per part — name, version, licence. The Role column went 2026-12-15 (the user's
    /// ask): it wrapped most rows onto two lines, so the list ran past a screen; the roles stay in <see cref="Component.Role"/> and the
    /// plain lines (<see cref="Lines"/>), where each part is one line anyway.
    /// </summary>
    public static IRenderable ComponentsTab()
    {
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadRight(2))
            .AddColumn(new GridColumn().NoWrap().PadRight(2))
            .AddColumn(new GridColumn().NoWrap().PadRight(0));
        grid.AddRow(
            new Text(ComponentHeading, Theme.Label),
            new Text(VersionHeading, Theme.Label),
            new Text(LicenseHeading, Theme.Label));
        foreach (var part in Components)
        {
            grid.AddRow(
                new Text(part.Name, Theme.AccentSecondary),
                new Text(part.Version, Theme.Body),
                new Text(part.License, Theme.Body));
        }

        return new Indented(grid, SystemPromptSummary.BodyIndent);
    }

    /// <summary>The Licence tab: the text, verbatim.</summary>
    public static IRenderable LicenseTab() => new Indented(new Text(LicenseText.TrimEnd('\n'), Theme.Body), SystemPromptSummary.BodyIndent);

    /// <summary>The metasearch's license tab: the text, verbatim.</summary>
    public static IRenderable AgplLicenseTab() => new Indented(new Text(AgplLicenseText.TrimEnd('\n'), Theme.Body), SystemPromptSummary.BodyIndent);

    // ── Plain lines ─────────────────────────────────────────────────────────

    /// <summary>The tabs as plain lines, for a console without the pane: each tab's title as a heading, its content indented (Models 2026-10-09 to 2026-12-09).</summary>
    public static IEnumerable<string> Lines(AboutFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        yield return AboutTabTitle;
        yield return "  " + TitleLine(facts);
        yield return "  " + CopyrightLine;
        yield return "  " + RepositoryLine;
        foreach (var (label, value) in AboutRows(facts))
        {
            yield return "  " + label.PadRight(13) + value;
        }

        yield return ComponentsTabTitle;
        foreach (var part in Components)
        {
            yield return "  " + part.Name + " " + part.Version + Sep + part.License + Sep + part.Role;
        }

        yield return LicenseTabTitle;
        foreach (var line in LicenseText.TrimEnd('\n').Split('\n'))
        {
            yield return "  " + line;
        }

        yield return AgplLicenseTabTitle;
        foreach (var line in AgplLicenseText.TrimEnd('\n').Split('\n'))
        {
            yield return "  " + line;
        }
    }
}
