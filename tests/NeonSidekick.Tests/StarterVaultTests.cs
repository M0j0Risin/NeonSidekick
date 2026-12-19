using System.Text.Json;
using System.Text.RegularExpressions;
using NeonSidekick.Obsidian;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The starter vault (2026-12-18): what is embedded, what <c>/vault init</c> finds missing, and that its write changes nothing that is there.</summary>
public sealed class StarterVaultTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "neon-starter-" + Guid.NewGuid().ToString("N"));

    public StarterVaultTests() => Directory.CreateDirectory(Path.Combine(_root, ".obsidian"));

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private ObsidianVault Vault => new(() => _root, new ManualTimeProvider());

    private StarterPlan Plan() => StarterVault.Plan(_root, Vault.DailySettings(_root));

    private string At(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));

    private void Put(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
    }

    private static readonly string[] All =
        ["README.md", "_Templates/Daily Note.md", "_Templates/Recipe.md", ".obsidian/daily-notes.json", ".obsidian/templates.json", "Daily Notes/", "Recipes/"];

    [Fact]
    public void TheAsset_IsTheFiveFiles_LfEnded_NoPersonalPath_AndItsPartsAgree()
    {
        Assert.Equal(All, StarterVault.Items.Select(i => i.Label));
        var files = StarterVault.Items.Where(i => !i.IsFolder).ToList();
        Assert.All(files, f =>
        {
            Assert.DoesNotContain('\r', f.Text!);
            Assert.EndsWith("\n", f.Text!, StringComparison.Ordinal);
            Assert.DoesNotMatch(new Regex(@"[A-Za-z]:\\|/Users/|/home/|\.vault", RegexOptions.IgnoreCase), f.Text!);
        });

        // Every top folder the README's layout draws is made, by a file in it or empty.
        string readme = files[0].Text!;
        Assert.Contains(StarterVault.DateLine, readme, StringComparison.Ordinal);
        var drawn = Regex.Matches(readme, @"^    ├── (.+?)/", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(["_Templates", "Daily Notes", "Recipes"], drawn);
        Assert.All(drawn, d => Assert.Contains(StarterVault.Items, i => i.Label.StartsWith(d + "/", StringComparison.Ordinal)));

        using var daily = JsonDocument.Parse(files.Single(f => f.Path == StarterVault.DailyConfig).Text!);
        Assert.Equal(StarterVault.DailyFolder, daily.RootElement.GetProperty("folder").GetString());
        Assert.Equal("YYYY-MM-DD", daily.RootElement.GetProperty("format").GetString());
        Assert.Equal(StarterVault.DailyTemplate, daily.RootElement.GetProperty("template").GetString());
        using var templates = JsonDocument.Parse(files.Single(f => f.Path == ".obsidian/templates.json").Text!);
        Assert.Equal("_Templates", templates.RootElement.GetProperty("folder").GetString());
    }

    [Fact]
    public void ABareVault_GetsAllSeven_TheReadmesDateFilled_TheTemplatesCodesLeft()
    {
        var plan = Plan();
        Assert.Equal(All, plan.Missing.Select(i => i.Label));
        Assert.Empty(plan.Kept);
        Assert.Empty(plan.Notes);

        var wrote = StarterVault.Write(plan, Today);

        Assert.Null(wrote.Error);
        Assert.Equal(All, wrote.Created);
        Assert.True(Directory.Exists(At("Daily Notes")) && Directory.Exists(At("Recipes")));
        Assert.StartsWith("---\ndate: 2026-12-18\n", File.ReadAllText(At("README.md")), StringComparison.Ordinal);
        Assert.Contains("`{{...}}`", File.ReadAllText(At("README.md")), StringComparison.Ordinal);
        Assert.Contains("date: {{date:YYYY-MM-DD}}", File.ReadAllText(At("_Templates/Daily Note.md")), StringComparison.Ordinal);
        Assert.NotEqual((byte)0xEF, File.ReadAllBytes(At("README.md"))[0]);   // no byte-order mark
        Assert.True(ObsidianVault.HasReadme(_root));

        var again = Plan();
        Assert.Empty(again.Missing);
        Assert.Empty(again.Notes);
    }

    [Fact]
    public void TheResult_MakesTheDailyNoteFromItsTemplate_AndAppendsUnderNotes()
    {
        StarterVault.Write(Plan(), Today);

        string answer = Vault.Daily("2026-12-18", "Called the plumber.");

        Assert.Contains("_Templates/Daily Note.md", answer, StringComparison.Ordinal);
        Assert.Equal("---\ndate: 2026-12-18\nday: Friday\ntags:\n  - daily\n---\n\n# Friday, Dec 18, 2026\n\n## Notes\nCalled the plumber.\n", File.ReadAllText(At("Daily Notes/2026-12-18.md")).ReplaceLineEndings("\n"));
    }

    /// <summary>Each thing already there, as anything, is kept byte for byte and the other six made.</summary>
    [Fact]
    public void EachItemThatIsThere_IsKept()
    {
        foreach (string label in All)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(_root))
            {
                if (Directory.Exists(entry))
                {
                    Directory.Delete(entry, recursive: true);
                }
                else
                {
                    File.Delete(entry);
                }
            }

            Directory.CreateDirectory(At(".obsidian"));
            string path = label.TrimEnd('/');
            // A file where a folder belongs counts as there too.
            string mine = path == StarterVault.DailyConfig ? """{"folder":"Daily Notes","template":"Mine"}""" : "mine\r\n";
            Put(path, mine);

            var plan = Plan();
            var wrote = StarterVault.Write(plan, Today);

            Assert.Equal([label], plan.Kept.Select(i => i.Label));
            Assert.Null(wrote.Error);
            Assert.Equal(All.Except([label]), wrote.Created);
            Assert.Equal(mine, File.ReadAllText(At(path)));
        }
    }

    [Fact]
    public void AFileThatCameSinceThePlan_IsKept_AndNamed()
    {
        var plan = Plan();
        Put("_Templates/Recipe.md", "mine");

        var wrote = StarterVault.Write(plan, Today);

        Assert.Null(wrote.Error);
        Assert.Equal(["_Templates/Recipe.md"], wrote.Kept);
        Assert.Equal("mine", File.ReadAllText(At("_Templates/Recipe.md")));
        Assert.Contains("; kept _Templates/Recipe.md, there since the question)", ObsidianText.StarterWrote(wrote), StringComparison.Ordinal);
    }

    /// <summary>A write that fails part way takes back what it made and nothing else: <c>Recipes</c>' place under a file fails last.</summary>
    [Fact]
    public void AFailedWrite_RemovesOnlyWhatItMade()
    {
        Put("_Templates/Mine.md", "mine");
        var plan = Plan();
        Put("blocked", "a file");
        plan = plan with { Missing = [.. plan.Missing, new StarterItem("blocked/inside", null)] };

        var wrote = StarterVault.Write(plan, Today);

        Assert.Empty(wrote.Created);
        Assert.StartsWith("/vault init could not write blocked/inside/ (", wrote.Error, StringComparison.Ordinal);
        Assert.EndsWith("what it had created is removed again.", wrote.Error, StringComparison.Ordinal);
        Assert.Equal([".obsidian", "_Templates", "blocked"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.EnumerateFileSystemEntries(At(".obsidian")));
        Assert.Equal(["Mine.md"], Directory.EnumerateFiles(At("_Templates")).Select(Path.GetFileName));
    }

    /// <summary>The notes: the vault's own README, daily notes kept elsewhere (the folder isn't made), settings that name no template.</summary>
    [Fact]
    public void TheNotes_SayWhatTheUserShouldKnow()
    {
        Put("README.md", "# Mine");
        Assert.Equal([ObsidianText.StarterReadmeKept], Plan().Notes);

        File.Delete(At("README.md"));
        Put(StarterVault.DailyConfig, """{"folder":"Journal","format":"YYYY-MM-DD"}""");
        var plan = Plan();
        Assert.DoesNotContain(plan.Missing, i => i.Label == "Daily Notes/");
        Assert.Equal(
        [
            "Daily Notes/ isn't made: Obsidian's Daily notes settings use Journal/. The new README.md says Daily Notes, so change one of the two.",
            "Obsidian's Daily notes settings name no template: the new _Templates/Daily Note.md isn't used until they point to it.",
        ], plan.Notes);

        // Periodic Notes makes the daily notes: its folder counts, whatever the new core file will say.
        File.Delete(At(StarterVault.DailyConfig));
        Put(".obsidian/community-plugins.json", """["periodic-notes"]""");
        Put(".obsidian/plugins/periodic-notes/data.json", """{"daily":{"enabled":true,"folder":"","template":"T"}}""");
        plan = Plan();
        Assert.DoesNotContain(plan.Missing, i => i.Label == "Daily Notes/");
        Assert.Equal(["Daily Notes/ isn't made: Obsidian's Periodic Notes settings use the vault's top folder. The new README.md says Daily Notes, so change one of the two.", ObsidianText.StarterOtherTemplate("Periodic Notes", "T")], plan.Notes);
    }

    /// <summary>Daily notes already at the vault's top, and no settings file (2026-12-19): the file that would send the next one to Daily Notes isn't made.</summary>
    [Fact]
    public void DailyNotesAtTheTop_KeepTheirPlace()
    {
        Put("2026-12-17.md", "Yesterday.");

        var plan = Plan();

        Assert.Equal(All.Except([StarterVault.DailyConfig, "Daily Notes/"]), plan.Missing.Select(i => i.Label));
        Assert.Equal([ObsidianText.StarterDailyAtTop(newReadme: true), ObsidianText.StarterTemplateUnused(DailyNotes.CoreSource)], plan.Notes);
        StarterVault.Write(plan, Today);
        Vault.Daily("2026-12-18", "Called the plumber.");
        Assert.True(File.Exists(At("2026-12-18.md")));
        Assert.DoesNotContain(Plan().Missing, i => i.Path is StarterVault.DailyConfig or StarterVault.DailyFolder);   // asked again, still not made
    }

    [Fact]
    public void ANoteThatOnlyLooksLikeADay_IsNoDailyNote()
    {
        Put("2026-99-99.md", "A part number.");
        Put("Notes/2026-12-17.md", "Not at the top.");

        Assert.Equal(All, Plan().Missing.Select(i => i.Label));
    }

    /// <summary>The vault's own format and template against what the new README and template say (2026-12-19), each only when that file is new.</summary>
    [Fact]
    public void OtherDailySettings_AreNamed_OnlyBesideTheFileTheyContradict()
    {
        Put(StarterVault.DailyConfig, """{"folder":"Daily Notes","format":"DD.MM.YYYY","template":"_Templates/Daily Note"}""");
        Assert.Equal([ObsidianText.StarterOtherFormat(DailyNotes.CoreSource, "DD.MM.YYYY")], Plan().Notes);   // the template is the same note without its .md

        Put(StarterVault.DailyConfig, """{"folder":"Daily Notes","template":"Mine/Day.md"}""");
        Assert.Equal([ObsidianText.StarterOtherTemplate(DailyNotes.CoreSource, "Mine/Day.md")], Plan().Notes);

        Put(StarterVault.DailyConfig, """{"folder":"Daily Notes","format":"DD.MM.YYYY","template":"Mine/Day.md"}""");
        Put("README.md", "# Mine");
        Put(StarterVault.DailyTemplate, "mine");
        Assert.Equal([ObsidianText.StarterReadmeKept], Plan().Notes);
    }

    /// <summary>A README the notes leave out is no README (2026-12-19): the model was sent to a note it can't read.</summary>
    [Fact]
    public void AReadmeTheNotesSkip_IsNone()
    {
        Put("README.md", "# Mine");
        Assert.True(ObsidianVault.HasReadme(_root));
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(At("README.md"), FileAttributes.Hidden);
            Assert.False(ObsidianVault.HasReadme(_root));
        }
    }

    private static void LinkFolder(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Junction.Make(link, target);   // no privilege needed, as a symlink has
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
    }

    /// <summary>A folder a junction leads out of the vault through is refused, as the vault tools refuse it; what else is missing is still offered.</summary>
    [Fact]
    public void AFolderLinkedOutOfTheVault_IsRefused()
    {
        string outside = _root + "-outside";
        Directory.CreateDirectory(outside);
        try
        {
            LinkFolder(At("_Templates"), outside);
            var plan = Plan();

            Assert.DoesNotContain(plan.Missing, i => i.Path.StartsWith("_Templates", StringComparison.Ordinal));
            Assert.Equal([ObsidianText.StarterOutside("_Templates/Daily Note.md"), ObsidianText.StarterOutside("_Templates/Recipe.md")], plan.Notes);
            StarterVault.Write(plan, Today);
            Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
        }
        finally
        {
            Directory.Delete(At("_Templates"));
            Directory.Delete(outside, recursive: true);
        }
    }
}
