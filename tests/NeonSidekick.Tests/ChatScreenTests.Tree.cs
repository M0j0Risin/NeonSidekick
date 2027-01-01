using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/tree</c>'s pane and <c>/delete</c> (2026-12-05, the user's asks: <c>/browse</c> merged into <c>/tree</c> as 🌳 Tree, Alt+M mentions a
/// row, Del deletes one after a yes, and <c>/delete</c> asks before it deletes anything).
/// </summary>
public partial class ChatScreenTests
{
    private static ConsoleKeyInfo AltM => new('m', ConsoleKey.M, false, true, false);

    private string SandboxFiles(params string[] names)
    {
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        foreach (string name in names)
        {
            string path = Path.Combine(files, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "1");
        }

        return files;
    }

    private void TreeScreen()
    {
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);
    }

    /// <summary>Alt+M on a file row closes the pane with <c>@notes.txt </c> on the input line, which Enter sends.</summary>
    [Fact]
    public async Task Tree_AltM_PutsTheRowOnTheLine_AsAMention()
    {
        _settings.Update(d => d.TtsOutput = false);
        TreeScreen();
        SandboxFiles("notes.txt");
        StepsWhenIdle(
            Line("/tree notes.txt"),
            input => input.Push(AltM, Keys.Enter),
            Line("/exit"));

        await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains("notes.txt", UserText(_chat.Requests[0]));
    }

    /// <summary>A name with a blank is mentioned in quotes (2026-12-29), as a pick from the @ list writes it.</summary>
    [Fact]
    public async Task Tree_AltM_ANameWithABlank_IsInQuotes()
    {
        _settings.Update(d => d.TtsOutput = false);
        TreeScreen();
        SandboxFiles("my notes.txt");
        StepsWhenIdle(
            Line("/tree"),
            input => input.Push(Keys.Down, AltM, Keys.Enter),
            Line("/exit"));

        await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains("@\"my notes.txt\"", UserText(_chat.Requests[0]));
    }

    /// <summary>A working directory that holds the profile's downloads folder (2027-01-01, the last-10 review's second series, its #12): the tree leaves it out, and it by name is refused.</summary>
    [Fact]
    public async Task Tree_LeavesTheDownloadsFolderOut()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WorkingDirectory = _settings.ProfileDirectory; });
        TreeScreen();
        Directory.CreateDirectory(_settings.ProfileDownloadsDirectory);
        Directory.CreateDirectory(Path.Combine(_settings.ProfileDirectory, "kept-folder"));
        StepsWhenIdle(Line("/tree"), input => input.Push(Keys.Escape), Line("/tree downloads"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("kept-folder", output);
        Assert.Contains(FileText.InDownloadsFolder(_settings.ProfileDownloadsDirectory)[..40], output);
        Assert.DoesNotContain("📁 downloads", output);
    }

    /// <summary>Del on a row in 🌳 asks; Yes sends it to the bin and takes the row out, the pane staying; No keeps it.</summary>
    [Fact]
    public async Task Tree_Del_AsksFirst_YesDeletes_NoKeeps()
    {
        _settings.Update(d => { d.TtsOutput = false; d.FileDeletesToRecycleBin = true; });
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        TreeScreen();
        string files = SandboxFiles("a.txt", "b.txt");
        StepsWhenIdle(
            Line("/tree a.txt"),
            input => input.Push(Keys.Delete, Keys.Enter),               // the question's first row: No
            input => input.Push(Keys.Delete, Keys.Down, Keys.Enter, Keys.Escape),   // Yes
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([Path.Combine(files, "a.txt")], bin.Moved);
        Assert.True(File.Exists(Path.Combine(files, "b.txt")));
        Assert.Contains("Delete a.txt? It goes to the " + FileText.RecycleBinName + ".", output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary><c>/delete</c>: no path is the usage, a missing one the file error; a file asks and goes after Yes, stays after No.</summary>
    [Fact]
    public async Task Delete_AsksFirst_YesDeletes_NoKeeps_AndTheUsage()
    {
        _settings.Update(d => { d.TtsOutput = false; d.FileDeletesToRecycleBin = true; });
        var bin = new FakeRecycleBin();
        _recycleBin = bin;
        string files = SandboxFiles("a.txt", "b.txt");
        PushLine("/delete");
        PushLine("/delete nope.txt");
        PushLine("/delete a.txt");
        PickYes();
        PushLine("/delete b.txt");
        _console.Input.PushKey(Keys.Enter);   // No
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ " + TreeText.DeleteUsageError, output);
        Assert.Contains("  ✗ ", output);
        Assert.Equal([Path.Combine(files, "a.txt")], bin.Moved);
        Assert.True(File.Exists(Path.Combine(files, "b.txt")));
        Assert.Contains("Delete b.txt? It goes to the " + FileText.RecycleBinName + ".", output);
        Assert.Contains(TreeText.DeleteNothingNotice, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A folder under deletes-for-good: the question names everything in it and says for good; Yes removes it whole.</summary>
    [Fact]
    public async Task Delete_AFolder_ForGood_SaysSo_AndRemovesItWhole()
    {
        _settings.Update(d => { d.TtsOutput = false; d.FileDeletesToRecycleBin = false; });
        string files = SandboxFiles(Path.Combine("old", "x.txt"));
        PushLine("/delete old");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("and everything in it? It is deleted for good.", output);
        Assert.False(Directory.Exists(Path.Combine(files, "old")));
    }

    /// <summary>The root is refused before any question.</summary>
    [Fact]
    public async Task Delete_TheRoot_IsRefused_NoQuestion()
    {
        _settings.Update(d => d.TtsOutput = false);
        string files = SandboxFiles("a.txt");
        PushLine("/delete .");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ ", output);
        Assert.DoesNotContain("Delete ", output.Replace("/delete", "", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(files, "a.txt")));
    }

    /// <summary>
    /// 💎 Vault's Del (2026-12-05): a note goes where the vault sends deleted files (its <c>.trash</c> under <c>trashOption</c> <c>local</c>) after
    /// a yes, the row taken out; Del on a folder says it stays and asks nothing.
    /// </summary>
    [Fact]
    public async Task Vault_Del_MovesANote_ToTheVaultsTrash_AFolderStays()
    {
        string vault = Path.Combine(_dir, "Vault");
        Directory.CreateDirectory(Path.Combine(vault, ".obsidian"));
        File.WriteAllText(Path.Combine(vault, ".obsidian", "app.json"), "{\"trashOption\":\"local\"}");
        Directory.CreateDirectory(Path.Combine(vault, "Projects"));
        File.WriteAllText(Path.Combine(vault, "Home.md"), "hi");
        _settings.Update(d => { d.TtsOutput = false; d.ObsidianVault = vault; d.ObsidianTools = true; });
        TreeScreen();
        StepsWhenIdle(
            Line("/vault"),
            input => input.Push(Keys.Down, Keys.Delete, Keys.Down, Keys.Delete, Keys.Down, Keys.Enter, Keys.Escape),   // Projects: stays; Home.md: Yes
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(NeonSidekick.Obsidian.ObsidianText.PaneFolderNotDeleted, output);
        Assert.False(File.Exists(Path.Combine(vault, "Home.md")));
        Assert.True(File.Exists(Path.Combine(vault, ".trash", "Home.md")));
        Assert.True(Directory.Exists(Path.Combine(vault, "Projects")));
        Assert.Empty(_chat.Requests);
    }
}
