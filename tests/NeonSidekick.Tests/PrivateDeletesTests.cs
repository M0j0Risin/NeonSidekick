using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Obsidian;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Private deletes</c> (2026-12-03, the user's hand run: a private conversation's scratch file went to the Recycle bin and outlived it): the
/// setting's words, the value fixed at <see cref="PrivateConversation.Enter"/>, <c>delete</c> and <c>vault_delete</c> under each mode with a fake card,
/// their descriptions, and the card's words.
/// </summary>
public sealed class PrivateDeletesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly FakeRecycleBin _bin = new();
    private readonly AppSettingsData _settings = new() { ObsidianTools = true, ObsidianAllowDelete = true };
    private readonly List<(string Name, PrivateDeleteKeeper Keeper)> _asked = [];
    private readonly Queue<PrivateDeleteChoice?> _answers = new();
    private PrivateDeletesMode? _mode;

    public PrivateDeletesTests()
    {
        _root = Path.Combine(_dir, "files");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private PrivateDeleteHooks Hooks() => new(() => _mode, (name, keeper, _) =>
    {
        _asked.Add((name, keeper));
        return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : null);
    });

    private DeleteTool NewDeleteTool(PrivateDeleteHooks? hooks = null)
    {
        var files = new WorkingDirectory(() => _root, TimeProvider.System) { RecycleDeletes = () => _settings.FileDeletesToRecycleBin ? _bin : null };
        return ChatScreen.FileTools(files, () => true, _ => { }, () => _settings, privateDeletes: hooks ?? Hooks()).OfType<DeleteTool>().Single();
    }

    private string Put(string name)
    {
        string full = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "x");
        return full;
    }

    private static async Task<string> Run(AIFunction tool, string name, string value) =>
        (string)(await tool.InvokeAsync(new AIFunctionArguments { [name] = value }))!;

    [Fact]
    public void TheWords_ParseNameDescribe_AndAnUnknownOneIsAsk()
    {
        Assert.Equal(["ask", "bin", "delete"], PrivateDeletes.Names);
        Assert.Equal("ask", PrivateDeletes.Default);
        Assert.Equal("ask", new AppSettingsData().PrivateDeletes);
        foreach (string name in PrivateDeletes.Names)
        {
            Assert.True(PrivateDeletes.TryParse(" " + name.ToUpperInvariant() + " ", out var mode));
            Assert.Equal(name, PrivateDeletes.Name(mode));
            Assert.NotEmpty(PrivateDeletes.Describe(name));
        }

        Assert.Contains(FileText.RecycleBinName, PrivateDeletes.Describe("bin"), StringComparison.Ordinal);
        Assert.False(PrivateDeletes.TryParse("trash", out _));
        Assert.Equal(PrivateDeletesMode.Ask, PrivateDeletes.Resolve(new AppSettingsData { PrivateDeletes = "trash" }));
        Assert.Equal(PrivateDeletesMode.Delete, PrivateDeletes.Resolve(new AppSettingsData { PrivateDeletes = "delete" }));
        Assert.Equal("ask     " + Theme.DimMarkup(PrivateDeletes.Describe("ask")), SettingsMenu.PrivateDeletesLabel("ask"));
    }

    [Fact]
    public void Enter_FixesTheValue_ALaterChangeWaitsForTheNextPrivateConversation()
    {
        var conversation = new PrivateConversation();
        var effective = new AppSettingsData { PrivateDeletes = "delete" };
        try
        {
            Assert.Equal(PrivateDeletesMode.Ask, conversation.Deletes);
            conversation.Enter(PrivateReason.Command, effective);
            effective.PrivateDeletes = "bin";
            Assert.Equal(PrivateDeletesMode.Delete, conversation.Deletes);
            conversation.Leave();
            Assert.Equal(PrivateDeletesMode.Ask, conversation.Deletes);
            conversation.Enter(PrivateReason.Command, effective);
            Assert.Equal(PrivateDeletesMode.Bin, conversation.Deletes);
        }
        finally
        {
            conversation.Leave();
            conversation.ReleaseLog();
            PrivateMode.HideLog = false;
        }
    }

    [Fact]
    public async Task NotPrivate_OrBin_GoesToTheBin_NeverAsking()
    {
        var tool = NewDeleteTool();
        Put("a.txt");
        Assert.Equal("moved a.txt to the " + FileText.RecycleBinName, await Run(tool, "path", "a.txt"));
        Assert.Equal(DeleteTool.RecycleDescriptionText, tool.Description);

        _mode = PrivateDeletesMode.Bin;
        Put("b.txt");
        Assert.Equal("moved b.txt to the " + FileText.RecycleBinName, await Run(tool, "path", "b.txt"));
        Assert.Equal(DeleteTool.RecycleDescriptionText, tool.Description);
        Assert.Equal(2, _bin.Moved.Count);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Delete_GoesForGood_NeverAsking_AndTheDescriptionSaysSo()
    {
        _mode = PrivateDeletesMode.Delete;
        var tool = NewDeleteTool();
        string a = Put("a.txt");
        Assert.Equal(DeleteTool.DescriptionText, tool.Description);
        Assert.Equal("deleted a.txt", await Run(tool, "path", "a.txt"));
        Assert.False(File.Exists(a));
        Assert.Empty(_bin.Moved);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Ask_TheCardsAnswers_ForGood_Keep_Decline_AndNoAnswerIsTheBin()
    {
        _mode = PrivateDeletesMode.Ask;
        var tool = NewDeleteTool();
        Assert.Equal(DeleteTool.RecycleDescriptionText + DeleteTool.PrivateAskSentence, tool.Description);

        string a = Put("a.txt");
        _answers.Enqueue(PrivateDeleteChoice.ForGood);
        Assert.Equal("deleted a.txt", await Run(tool, "path", "a.txt"));
        Assert.False(File.Exists(a));
        Assert.Empty(_bin.Moved);

        Put("b.txt");
        _answers.Enqueue(PrivateDeleteChoice.Keep);
        Assert.Equal("moved b.txt to the " + FileText.RecycleBinName, await Run(tool, "path", "b.txt"));
        Assert.Single(_bin.Moved);

        string c = Put("c.txt");
        _answers.Enqueue(PrivateDeleteChoice.Decline);
        Assert.Equal(PrivateText.DeleteDeclined("c.txt"), await Run(tool, "path", "c.txt"));
        Assert.True(File.Exists(c));

        Put("d.txt");
        _answers.Enqueue(null);   // no one could be asked: as usual
        Assert.Equal("moved d.txt to the " + FileText.RecycleBinName, await Run(tool, "path", "d.txt"));
        Assert.Equal(2, _bin.Moved.Count);

        Assert.Equal([("a.txt", PrivateDeleteKeeper.Bin), ("b.txt", PrivateDeleteKeeper.Bin), ("c.txt", PrivateDeleteKeeper.Bin), ("d.txt", PrivateDeleteKeeper.Bin)], _asked);
    }

    [Fact]
    public async Task Ask_NothingWouldKeepIt_OrARefusal_NeverAsks()
    {
        _mode = PrivateDeletesMode.Ask;
        var tool = NewDeleteTool();

        _settings.FileDeletesToRecycleBin = false;   // already for good
        Put("a.txt");
        Assert.Equal(DeleteTool.DescriptionText, tool.Description);
        Assert.Equal("deleted a.txt", await Run(tool, "path", "a.txt"));

        _settings.FileDeletesToRecycleBin = true;
        _bin.ProbeAnswer = new RecycleResult(RecycleOutcome.NoBin);   // a drive with no bin: the probe and the move both say so
        _bin.Answer = new RecycleResult(RecycleOutcome.NoBin);
        Put("b.txt");
        Assert.Equal("deleted b.txt (no " + FileText.RecycleBinName + " on that drive)", await Run(tool, "path", "b.txt"));
        _bin.ProbeAnswer = null;
        _bin.Answer = new RecycleResult(RecycleOutcome.Recycled);

        Assert.StartsWith("Error", await Run(tool, "path", "missing.txt"), StringComparison.Ordinal);   // refused: no card for it
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
        Assert.True(Directory.Exists(Path.Combine(_root, ".git")));
        await Run(tool, "path", ".git");
        Assert.True(Directory.Exists(Path.Combine(_root, ".git")));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Headless_NeverAsks_AskUsesTheBin_DeleteGoesForGood()
    {
        var mode = PrivateDeletesMode.Ask;
        var tool = NewDeleteTool(PrivateDeleteHooks.NeverAsking(() => mode));
        Put("a.txt");
        Assert.Equal("moved a.txt to the " + FileText.RecycleBinName, await Run(tool, "path", "a.txt"));
        mode = PrivateDeletesMode.Delete;
        string b = Put("b.txt");
        Assert.Equal("deleted b.txt", await Run(tool, "path", "b.txt"));
        Assert.False(File.Exists(b));
        Assert.Single(_bin.Moved);
    }

    [Fact]
    public async Task TheVault_ForGood_Keep_Decline_AndWhereItWouldBeKept()
    {
        string vaultRoot = Path.Combine(_dir, "vault");
        Directory.CreateDirectory(Path.Combine(vaultRoot, ".obsidian"));
        _settings.ObsidianVault = vaultRoot;
        var vault = new ObsidianVault(() => _settings.ObsidianVault, new ManualTimeProvider());
        var tool = ChatScreen.ObsidianTools(vault, () => _settings, Hooks()).OfType<VaultDeleteTool>().Single();
        void Note(string name) => File.WriteAllText(Path.Combine(vaultRoot, name), "# " + name);

        Assert.Equal(VaultDeleteTool.DescriptionText, tool.Description);   // not private
        _mode = PrivateDeletesMode.Ask;
        Assert.Equal(VaultDeleteTool.DescriptionText + DeleteTool.PrivateAskSentence, tool.Description);

        Note("A.md");
        _answers.Enqueue(PrivateDeleteChoice.ForGood);
        Assert.Equal("deleted A.md for good; nothing links to it", await Run(tool, "note", "A.md"));
        Assert.False(File.Exists(Path.Combine(vaultRoot, "A.md")));
        Assert.False(Directory.Exists(Path.Combine(vaultRoot, ObsidianVault.TrashFolderName)));

        Note("B.md");
        _answers.Enqueue(PrivateDeleteChoice.Keep);
        Assert.Equal("deleted B.md (moved to .trash/B.md); nothing links to it", await Run(tool, "note", "B.md"));

        Note("C.md");
        _answers.Enqueue(PrivateDeleteChoice.Decline);
        Assert.Equal(PrivateText.DeleteDeclined("C.md"), await Run(tool, "note", "C.md"));
        Assert.True(File.Exists(Path.Combine(vaultRoot, "C.md")));
        Assert.All(_asked, a => Assert.Equal(PrivateDeleteKeeper.VaultTrash, a.Keeper));   // no system bin here: the vault's .trash keeps it

        // The system's bin under trashOption system: the card names it.
        vault.SystemTrash = () => _bin;
        _answers.Enqueue(PrivateDeleteChoice.Keep);
        Assert.Equal("deleted C.md (moved to the " + FileText.RecycleBinName + "); nothing links to it", await Run(tool, "note", "C.md"));
        Assert.Equal(PrivateDeleteKeeper.Bin, _asked[^1].Keeper);

        // Delete: for good, no card; refused as ever when the setting is off.
        _mode = PrivateDeletesMode.Delete;
        Assert.Equal(VaultDeleteTool.DescriptionText + VaultDeleteTool.PrivateForGoodSentence, tool.Description);
        Note("D.md");
        int asked = _asked.Count;
        Assert.Equal("deleted D.md for good; nothing links to it", await Run(tool, "note", "D.md"));
        Assert.Equal(asked, _asked.Count);
        _settings.ObsidianAllowDelete = false;
        Assert.Equal(ObsidianText.DeleteOff, await Run(tool, "note", "C.md"));
    }

    [Fact]
    public void TheCard_ItsRowsKeysAndCaption()
    {
        Assert.Equal("Delete scratch.md?", PrivateText.DeleteQuestion("scratch.md"));
        Assert.Equal(FileText.RecycleBinName, PrivateText.DeleteKeepRow(PrivateDeleteKeeper.Bin));
        Assert.Equal(OperatingSystem.IsMacOS() ? 't' : 'r', PrivateText.DeleteKeepKey(PrivateDeleteKeeper.Bin));
        Assert.Equal('v', PrivateText.DeleteKeepKey(PrivateDeleteKeeper.VaultTrash));
        Assert.Equal("This conversation is private; the " + FileText.RecycleBinName + " would keep it after it ends.", PrivateText.DeleteCaption(PrivateDeleteKeeper.Bin));
        Assert.Contains("the vault's .trash would keep it", PrivateText.DeleteCaption(PrivateDeleteKeeper.VaultTrash), StringComparison.Ordinal);
        Assert.StartsWith("d / v / n = pick", PrivateText.DeleteHint(PrivateDeleteKeeper.VaultTrash), StringComparison.Ordinal);
        Assert.Contains(FileText.RecycleBinName, PrivateText.DeletesForGoodNote, StringComparison.Ordinal);
    }

    /// <summary>
    /// The warning (2026-12-20, the user's wording): the bin and the way to the setting on one line of a 120-column window. When a change counts is said
    /// in the setting's own help, no longer here.
    /// </summary>
    [Fact]
    public void TheWarning_IsOneLine_WithTheWayToTheSetting()
    {
        Assert.Equal("⚠️ Deletes skip the " + FileText.RecycleBinName + ": /settings › Client › Sessions › Private deletes.", PrivateText.DeletesForGoodNote);
        Assert.True(TextCells.Width(PrivateText.DeletesForGoodNote) <= 119);
    }
}
