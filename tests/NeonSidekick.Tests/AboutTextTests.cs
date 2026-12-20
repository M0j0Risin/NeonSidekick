using System.Text.RegularExpressions;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Speech;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public class AboutTextTests
{
    private static readonly AboutFacts Facts = new(
        "0.2.0",
        ".NET 10.0.0",
        NativeAot: true,
        "x64",
        "Microsoft Windows 10.0.26200",
        @"D:\Apps\NeonSidekick\NeonSidekick.exe",
        @"C:\Users\chris\.neonsidekick",
        @"C:\Users\chris\.neonsidekick\profiles\default",
        @"C:\Users\chris\.neonsidekick\models");

    [Fact]
    public void Label_LeadsWithTheInfoGlyph_ASpaceAfterIt()
    {
        // 2026-10-07 (the user's ask): ℹ️ is U+2139 + U+FE0F, two cells as Windows Terminal draws it, then a real space.
        Assert.Equal("ℹ️ About", AboutText.Label);
        Assert.Equal(2 + 1 + "About".Length, NeonSidekick.UI.TextCells.Width(AboutText.Label));
    }

    /// <summary>The repository root: the folder above the test binaries that holds the solution file.</summary>
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeonSidekick.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }

    // ── The pinned lists against the repository ─────────────────────────────

    /// <summary>Every package the project file names has a row carrying that version, so a bump fails here until the tab follows.</summary>
    [Fact]
    public void Components_CarryTheProjectFilesPackageVersions()
    {
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "NeonSidekick", "NeonSidekick.csproj"));
        var references = Regex.Matches(csproj, "<PackageReference Include=\"([^\"]+)\" Version=\"([^\"]+)\"");
        Assert.NotEmpty(references);

        // Which row a package id folds into: the runtimes sit on their binding's row, the OpenAI adapter on the abstraction's.
        var rows = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Spectre.Console"] = "Spectre.Console",
            ["Microsoft.Extensions.AI"] = "Microsoft.Extensions.AI (+ .OpenAI)",
            ["Microsoft.Extensions.AI.OpenAI"] = "Microsoft.Extensions.AI (+ .OpenAI)",
            ["Whisper.net"] = "Whisper.net",
            ["Whisper.net.Runtime"] = "Whisper.net",
            ["Whisper.net.Runtime.NoAvx"] = "Whisper.net",
            ["Vosk"] = "Vosk",
            ["PhotoSauce.MagicScaler"] = "PhotoSauce.MagicScaler",
            ["KokoroSharp"] = "KokoroSharp",
            ["Microsoft.ML.OnnxRuntime"] = "Microsoft.ML.OnnxRuntime",
            ["Markdig"] = "Markdig",
            ["Microsoft.Data.Sqlite"] = "Microsoft.Data.Sqlite",
            ["ModelContextProtocol.Core"] = "ModelContextProtocol.Core",
            ["LibGit2Sharp"] = "LibGit2Sharp",
            ["LibGit2Sharp.NativeBinaries"] = "LibGit2Sharp.NativeBinaries",
            ["Microsoft.Data.SqlClient"] = "Microsoft.Data.SqlClient",
            ["Microsoft.SqlServer.TransactSql.ScriptDom"] = "Microsoft.SqlServer.TransactSql.ScriptDom",   // its full id since 2026-12-15 (no Role column to make room for)
            ["Oracle.ManagedDataAccess.Core"] = "Oracle.ManagedDataAccess.Core",
            ["MySqlConnector"] = "MySqlConnector",
            ["Npgsql"] = "Npgsql",
            ["DuckDB.NET.Data.Full"] = "DuckDB.NET.Data.Full",
            ["HtmlAgilityPack"] = "HtmlAgilityPack",
            ["Microsoft.Web.WebView2"] = "Microsoft.Web.WebView2",
            ["System.Security.Cryptography.Pkcs"] = "System.Security.Cryptography.Pkcs",   // pinned past the drivers' audited 9.0.18 (2026-10-14)
        };
        foreach (Match reference in references)
        {
            string id = reference.Groups[1].Value;
            Assert.True(rows.TryGetValue(id, out var row), $"{id} is referenced by the project but has no row in AboutText.Components (add one, and map it here)");
            var component = Assert.Single(AboutText.Components, c => Bare(c.Name) == row);
            Assert.True(component.Version == reference.Groups[2].Value, $"{row}: AboutText.Components says {component.Version}, the project file {reference.Groups[2].Value}");
        }

        // Every mapped row exists even when the project drops a package: then the row is stale and this points at it.
        foreach (string row in rows.Values.Distinct())
        {
            Assert.Contains(references.Cast<Match>(), r => rows[r.Groups[1].Value] == row);
        }
    }

    /// <summary>The transitive OpenAI SDK's row matches what the restore resolved, when the restore's file is there to read.</summary>
    [Fact]
    public void Components_OpenAiSdkRow_MatchesTheResolvedPackage()
    {
        string assets = Path.Combine(RepoRoot(), "src", "NeonSidekick", "obj", "project.assets.json");
        var row = Assert.Single(AboutText.Components, c => c.Name == "OpenAI (.NET SDK)");
        if (!File.Exists(assets))
        {
            return;
        }

        var resolved = Regex.Match(File.ReadAllText(assets), "\"OpenAI/([0-9][^\"]*)\"");
        Assert.True(resolved.Success, "the restore names no OpenAI package");
        Assert.Equal(resolved.Groups[1].Value, row.Version);
    }

    [Fact]
    public void Components_ModelRows_NameTheStoresFiles()
    {
        var silero = Assert.Single(AboutText.Components, c => c.Name == "Silero VAD");   // the file name left the row 2026-09-17; the version still tracks the store's file
        Assert.Contains("v" + silero.Version, ModelStore.SileroFileName);
        // The Whisper and Vosk rows name the component alone (2026-09-17): the file lists made the
        // NoWrap name column 107 cells wide and pushed the Role column off a normal window.
        var whisper = Assert.Single(AboutText.Components, c => c.Name == "Whisper ggml models");
        Assert.Equal(AboutText.Unversioned, whisper.Version);
        var vosk = Assert.Single(AboutText.Components, c => c.Name == "Vosk models");
        Assert.Equal(AboutText.Unversioned, vosk.Version);
        Assert.All(AboutText.Components, c => Assert.DoesNotContain(ModelStore.WhisperModelNames.Concat(ModelStore.VoskModelNames), name => c.Name.Contains(name, StringComparison.Ordinal)));
        Assert.Equal("wake-word models, downloaded on first use", vosk.Role);
        var kokoro = Assert.Single(AboutText.Components, c => c.Name == "Kokoro-82M model");
        Assert.Contains("downloaded on first use", kokoro.Role);
        // The TTS server row and the timezone-table row went 2026-09-20 (the user's call).
        Assert.DoesNotContain(AboutText.Components, c => c.Name.StartsWith("CLDR", StringComparison.Ordinal) || c.Name.Contains("Kokoro-FastAPI", StringComparison.Ordinal));
        Assert.Equal("MCP client", Assert.Single(AboutText.Components, c => c.Name == "ModelContextProtocol.Core").Role);
        Assert.Equal(
            ["ASP.NET Core (Kestrel)", "DuckDB.NET.Data.Full", "HtmlAgilityPack", "Kokoro-82M model", "KokoroSharp", "LibGit2Sharp", "LibGit2Sharp.NativeBinaries", "llama.cpp (llama-server)", "Markdig", "mermaid", "Microsoft.Data.SqlClient", "Microsoft.Data.Sqlite", "Microsoft.Extensions.AI (+ .OpenAI)", "Microsoft.ML.OnnxRuntime", "Microsoft.SqlServer.TransactSql.ScriptDom", "Microsoft.Web.WebView2", "ModelContextProtocol.Core", "MySqlConnector", "Npgsql", "OpenAI (.NET SDK)", "Oracle.ManagedDataAccess.Core", "pdf-lib (@cantoo/pdf-lib)", "pdf.js (pdfjs-dist)", "PhotoSauce.MagicScaler", "SearXNG.Net", "Silero VAD", "Spectre.Console", "System.Security.Cryptography.Pkcs", "Vosk", "Vosk models", "Whisper ggml models", "Whisper.net"],
            AboutText.Components.Select(c => Bare(c.Name)));   // A to Z, case ignored (2026-12-09, Item #21)
        Assert.Equal(AboutText.Components.Select(c => c.Name).Order(StringComparer.OrdinalIgnoreCase), AboutText.Components.Select(c => c.Name));
        Assert.Equal(32, AboutText.Components.Count);   // mermaid, pdf.js and pdf-lib since 2026-12-15; SearXNG.Net and HtmlAgilityPack since 2026-11-06; DuckDB.NET since 2026-10-25; ASP.NET Core and the Pkcs pin since 2026-10-14; WebView2 since 2026-10-05; Npgsql since 2026-10-04; the Gemma 4 row gone 2026-10-03; ODP.NET Core and MySqlConnector since 2026-09-30; llama.cpp and the Gemma 4 models since 2026-09-29; SqlClient and ScriptDom since 2026-09-23
        Assert.Equal(LlamaRelease.Tag, Assert.Single(AboutText.Components, c => c.Name == "llama.cpp (llama-server)").Version);
        Assert.All(AboutText.Components, c => Assert.False(string.IsNullOrWhiteSpace(c.License)));
    }

    /// <summary>A row's name without the note a Mac adds to a Windows-only part (on the name since 2026-12-15).</summary>
    private static string Bare(string name) => name.EndsWith(" (Windows only)", StringComparison.Ordinal) ? name[..^" (Windows only)".Length] : name;

    /// <summary>
    /// The scripts embedded for the headless browser carry the version their folder's README records (2026-12-15): the README is where an
    /// update records it ("Package: `name` version"), so a new build fails here until the row follows, as the project file holds the packages.
    /// </summary>
    [Theory]
    [InlineData("mermaid", "mermaid", "mermaid")]
    [InlineData("pdfjs", "pdfjs-dist", "pdf.js (pdfjs-dist)")]
    [InlineData("pdflib", "@cantoo/pdf-lib", "pdf-lib (@cantoo/pdf-lib)")]
    public void Components_EmbeddedScripts_CarryTheirReadmesVersion(string folder, string package, string row)
    {
        string readme = File.ReadAllText(Path.Combine(RepoRoot(), "assets", folder, "README.md"));
        var recorded = Regex.Match(readme, "Package: `" + Regex.Escape(package) + "` ([0-9][^ ]*)");
        Assert.True(recorded.Success, $"assets/{folder}/README.md records no version of {package}");
        Assert.Equal(recorded.Groups[1].Value, Assert.Single(AboutText.Components, c => c.Name == row).Version);
    }

    /// <summary>A bundled part's stronger license shows in its cell (2026-12-15): the Role column that said so left the tab.</summary>
    [Fact]
    public void Components_BundledLicenses_ShowInTheLicenseCell()
    {
        Assert.Equal("MIT + GPL-2.0 (libgit2)", Assert.Single(AboutText.Components, c => c.Name == "LibGit2Sharp.NativeBinaries").License);
        Assert.Equal("MIT + GPL-3.0 (espeak-ng)", Assert.Single(AboutText.Components, c => c.Name == "KokoroSharp").License);
    }

    [Fact]
    public void AgplLicenseText_IsTheMetasearchsLicense()
    {
        // The one copy of the AGPL text, LF-normalized with one trailing line break, as LicenseText is.
        string license = File.ReadAllText(Path.Combine(RepoRoot(), "LICENSE-AGPL")).Replace("\r\n", "\n").TrimEnd('\n') + "\n";
        Assert.Equal(license, AboutText.AgplLicenseText);
        Assert.Contains("GNU AFFERO GENERAL PUBLIC LICENSE\n", AboutText.AgplLicenseText);
        Assert.Equal("LICENSE-AGPL", AboutText.AgplLicenseResourceName);
        Assert.Equal("License (AGPL)", AboutText.AgplLicenseTabTitle);
    }

    [Fact]
    public void LicenseText_IsTheRepositoryLicense()
    {
        // The file embedded by the project file (GPL-3.0 since 2026-09-20), LF-normalised with one trailing line break.
        string license = File.ReadAllText(Path.Combine(RepoRoot(), "LICENSE")).Replace("\r\n", "\n").TrimEnd('\n') + "\n";
        Assert.Equal(license, AboutText.LicenseText);
        Assert.StartsWith("                    GNU GENERAL PUBLIC LICENSE\n                       Version 3, 29 June 2007\n", AboutText.LicenseText);
        Assert.Equal("GNU GPL v3", AboutText.LicenseName);
        Assert.Equal("LICENSE", AboutText.LicenseResourceName);
    }

    // ── The lines ───────────────────────────────────────────────────────────

    [Fact]
    public void TitleAndCopyright()
    {
        Assert.Equal("NeonSidekick v0.2.0", AboutText.TitleLine(Facts));
        Assert.Equal("© 2026 Christopher Nelson · GNU GPL v3 (the License tab)", AboutText.CopyrightLine);
        Assert.Equal("NeonSidekick on GitHub · https://github.com/M0j0Risin/NeonSidekick", AboutText.RepositoryLine);   // 2026-10-04
        // The Web UI's About page (2026-11-08): a version's tag, and a file at that tag for the two licenses.
        Assert.Equal("https://github.com/M0j0Risin/NeonSidekick/tree/v1.2.3", AboutText.SourceUrl("1.2.3"));
        Assert.Equal("https://github.com/M0j0Risin/NeonSidekick/blob/v1.2.3/", AboutText.SourceFileUrl("1.2.3"));
    }

    [Fact]
    public void RuntimeLine_NamesTheBuild()
    {
        Assert.Equal(".NET 10.0.0 · native AOT · x64", AboutText.RuntimeLine(Facts));
        Assert.Equal(".NET 10.0.0 · JIT · x64", AboutText.RuntimeLine(Facts with { NativeAot = false }));
    }

    [Fact]
    public void AboutRows_InOrder_UnknownExecutableNamed()
    {
        var rows = AboutText.AboutRows(Facts);
        Assert.Equal(["Runtime", "OS", "Executable", "Home", "Profile", "Models", "llama.cpp"], rows.Select(r => r.Label));   // LLM servers and Speech gone 2026-12-15
        Assert.Equal(@"D:\Apps\NeonSidekick\NeonSidekick.exe", rows[2].Value);
        Assert.Equal(@"C:\Users\chris\.neonsidekick\profiles\default", rows[4].Value);
        Assert.Equal(LlamaRelease.Tag + " · " + Path.Combine(Facts.HomeDirectory, "llama"), rows[6].Value);   // 2026-09-29; the models folder gone 2026-12-15
        Assert.Equal("(unknown)", AboutText.AboutRows(Facts with { ExecutablePath = null })[2].Value);
    }

    /// <summary>The crash log joins the folders, after Models, only while there is one (2026-12-15, the user's ask).</summary>
    [Fact]
    public void AboutRows_TheCrashLog_OnlyWhenThereIsOne()
    {
        string log = Path.Combine(Facts.HomeDirectory, "crash.log");
        var rows = AboutText.AboutRows(Facts with { CrashLogPath = log });
        Assert.Equal(["Runtime", "OS", "Executable", "Home", "Profile", "Models", "Crash log", "llama.cpp"], rows.Select(r => r.Label));
        Assert.Equal(log, rows[6].Value);

        string home = Path.Combine(Path.GetTempPath(), "about-crash-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        try
        {
            Assert.Null(AboutFacts.CrashLogIn(home));
            File.WriteAllText(Path.Combine(home, "crash.log"), "x");
            Assert.Equal(Path.Combine(home, "crash.log"), AboutFacts.CrashLogIn(home));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    /// <summary>The commit beside the version, when the build knew it (2026-12-15, the user's ask); the build's own is eight characters or none.</summary>
    [Fact]
    public void TitleLine_NamesTheCommit_WhenThereIsOne()
    {
        Assert.Equal("NeonSidekick v0.2.0 (95e590c8)", AboutText.TitleLine(Facts with { Commit = "95e590c8" }));
        Assert.Equal("NeonSidekick v0.2.0", AboutText.TitleLine(Facts));
        Assert.Matches("^([0-9a-f]{8})?$", BuildInfo.Commit);
    }

    [Fact]
    public void Lines_AreTheFourTabs_Headed()
    {
        string[] lines = AboutText.Lines(Facts).ToArray();
        Assert.Equal("General", lines[0]);
        Assert.Equal("  NeonSidekick v0.2.0", lines[1]);
        Assert.Equal("  " + AboutText.CopyrightLine, lines[2]);
        Assert.Equal("  " + AboutText.RepositoryLine, lines[3]);
        Assert.Equal("  Runtime      .NET 10.0.0 · native AOT · x64", lines[4]);
        Assert.Equal(@"  Executable   D:\Apps\NeonSidekick\NeonSidekick.exe", lines[6]);
        Assert.Equal("  llama.cpp    " + AboutText.LlamaCppLine(Facts), lines[10]);
        Assert.Equal("Components", lines[11]);
        Assert.StartsWith("  ASP.NET Core (Kestrel) ", lines[12]);   // sorted A to Z since 2026-12-09 (Item #21)
        Assert.Contains("  Spectre.Console 0.57.2 · MIT · the terminal UI: the transcript, the panes, the thumbnails", lines);
        Assert.DoesNotContain("Models", lines);   // the Models section went 2026-12-09 (Item #20): the License after the Components
        int license = Array.IndexOf(lines, "License");
        Assert.Equal(12 + AboutText.Components.Count, license);
        Assert.Equal("                      GNU GENERAL PUBLIC LICENSE", lines[license + 1]);   // the FSF's own centring, verbatim
        int agpl = Array.IndexOf(lines, AboutText.AgplLicenseTabTitle);   // 2026-11-06, the metasearch's, after the app's own
        Assert.Equal("  <https://www.gnu.org/licenses/why-not-lgpl.html>.", lines[agpl - 1]);
        Assert.Contains("GNU AFFERO GENERAL PUBLIC LICENSE", lines[agpl + 1]);
        Assert.Equal("  <http://www.gnu.org/licenses/>.", lines[^1]);
    }

    // ── The tabs through a console ──────────────────────────────────────────

    [Fact]
    public void AboutTab_RendersTheRowsInThreeBlocks()
    {
        var console = new TestConsole { Profile = { Width = 240 } };
        console.Write(AboutText.AboutTab(Facts));

        string output = Unmargined(console.Output);
        // The label column follows its widest label, Executable, since the LLM servers row went (2026-12-15).
        Assert.StartsWith("NeonSidekick v0.2.0\n© 2026 Christopher Nelson · GNU GPL v3 (the License tab)\nNeonSidekick on GitHub · https://github.com/M0j0Risin/NeonSidekick\n\nRuntime     .NET 10.0.0 · native AOT · x64\nOS          Microsoft Windows 10.0.26200\nExecutable  D:\\Apps\\NeonSidekick\\NeonSidekick.exe\n\nHome        C:\\Users\\chris\\.neonsidekick\nProfile     C:\\Users\\chris\\.neonsidekick\\profiles\\default\nModels      C:\\Users\\chris\\.neonsidekick\\models\n\nllama.cpp   " + LlamaRelease.Tag, output);
        // Embedded a part to a line, the runtimes under the build, and the tab's last row (2026-12-15, the user's asks).
        Assert.EndsWith("\n\nllama.cpp   " + LlamaRelease.Tag + "\n            " + Path.Combine(Facts.HomeDirectory, "llama"), output.TrimEnd('\n'));
        Assert.DoesNotContain("LLM servers", output);
        Assert.DoesNotContain("Speech", output);
    }

    /// <summary>A tab's lines without the panes' two-cell margin (2026-12-20), which every line with text has, and without their trailing blanks.</summary>
    private static string Unmargined(string output)
    {
        var lines = output.TrimEnd('\n').Split('\n').Select(l => l.TrimEnd()).ToList();
        Assert.All(lines.Where(l => l.Length > 0), l => Assert.StartsWith(NeonSidekick.UI.MenuPane.NoPointer, l, StringComparison.Ordinal));
        return string.Join("\n", lines.Select(l => l.Length > 0 ? l[NeonSidekick.UI.MenuPane.NoPointer.Length..] : l));
    }

    [Fact]
    public void ComponentsTab_IsAHeadedTable()
    {
        var console = new TestConsole { Profile = { Width = 240 } };
        console.Write(AboutText.ComponentsTab());

        string[] lines = Unmargined(console.Output).Split('\n');
        Assert.Equal(AboutText.Components.Count + 1, lines.Length);
        Assert.StartsWith("Component", lines[0]);
        Assert.Contains("Version", lines[0]);
        Assert.Contains("License", lines[0]);
        Assert.EndsWith("License", lines[0]);   // the Role column went 2026-12-15 (the user's ask)
        Assert.Matches(@"^ASP\.NET Core \(Kestrel\)\s+\S+\s+MIT$", lines[1]);   // sorted A to Z since 2026-12-09 (Item #21)
        Assert.Matches(@"^Spectre\.Console\s+0\.57\.2\s+MIT$", lines.Single(l => l.StartsWith("Spectre.Console ", StringComparison.Ordinal)));
        Assert.Matches(@"^Vosk\s+0\.3\.38\s+Apache-2\.0$", lines.First(l => l.StartsWith("Vosk ", StringComparison.Ordinal)));   // DuckDB.NET since 2026-10-25; the two LibGit2Sharp rows since 2026-09-20, the two SQL rows since 2026-09-23, the Oracle and MySQL rows since 2026-09-30, Npgsql since 2026-10-04
        Assert.All(AboutText.Components, c => Assert.DoesNotContain(lines, l => l.Contains(c.Role, StringComparison.Ordinal)));
    }

    [Fact]
    public void ComponentsTab_FitsANormalWindow_OneLinePerPart()
    {
        // 100 columns, a normal window: no column wraps, so the tab is the heading and one line per part (2026-12-15, the Role column gone
        // so the list fits a screen).
        var console = new TestConsole { Profile = { Width = 100 } };
        console.Write(AboutText.ComponentsTab());

        string[] lines = Unmargined(console.Output).Split('\n');
        Assert.Equal(AboutText.Components.Count + 1, lines.Length);
        Assert.All(lines, l => Assert.True(l.Length <= 100, l));
        Assert.All(AboutText.Components, c => Assert.Contains(lines, l => l.StartsWith(c.Name + " ", StringComparison.Ordinal)));
    }

    [Fact]
    public void LicenseTab_IsTheTextVerbatim()
    {
        var console = new TestConsole { Profile = { Width = 240 } };
        console.Write(AboutText.LicenseTab());

        Assert.Equal(string.Join("\n", AboutText.LicenseText.TrimEnd().Split('\n').Select(l => l.TrimEnd())), Unmargined(console.Output));
    }

    [Fact]
    public void TheMetasearchRow_SaysWhoseVersionItIs_AndKeepsTheUsersWords()
    {
        var row = AboutText.Components.Single(c => c.Name == "SearXNG.Net");

        Assert.Equal("SearXNG 3e95f6c", row.Version);
        Assert.Equal("the built-in metasearch, a .Net port of SearXNG", row.Role);
    }
}
