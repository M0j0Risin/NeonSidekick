using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// A private conversation's crash record and the next start's sweep (2026-12-09, the twinkling-stream plan's Item #5): written while private, settled
/// at the end, and a dead copy's record finished as its end would have, by the recorded <c>Private pictures</c>.
/// </summary>
public sealed class PrivateRecordTests : IDisposable
{
    private const int DeadPid = 987_654;

    private readonly string _profile = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly Func<LockOwner, bool> _live = OwnerLock.LiveOwner;
    private readonly Func<LockOwner, bool> _cannot = OwnerLock.CannotCheck;

    public PrivateRecordTests()
    {
        Directory.CreateDirectory(_profile);
        OwnerLock.LiveOwner = owner => owner == OwnerLock.Me;
        OwnerLock.CannotCheck = _ => false;
    }

    public void Dispose()
    {
        OwnerLock.LiveOwner = _live;
        OwnerLock.CannotCheck = _cannot;
        PrivateMode.HideLog = false;
        PrivateMode.Active = false;
        try { Directory.Delete(_profile, recursive: true); } catch { /* best effort */ }
    }

    private string Folder => Path.Combine(_profile, PrivateRecord.FolderName);

    private string MakeFile(string name)
    {
        string path = Path.Combine(_profile, "files", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, name);
        return path;
    }

    private static AppSettingsData Settings(string pictures) => new() { PrivatePictures = pictures };

    private (PrivateConversation Conversation, PrivateRecord Record) Private(string pictures = "keep")
    {
        var conversation = new PrivateConversation();
        var record = new PrivateRecord(_profile, _time);
        conversation.Record = record;
        conversation.Enter(PrivateReason.Command, Settings(pictures));
        return (conversation, record);
    }

    private string WriteDeadRecord(string pictures, IEnumerable<string>? pictureFiles = null, IEnumerable<string>? temps = null,
        IEnumerable<string>? checkpoints = null, string? machine = null, int pid = DeadPid)
    {
        var data = new PrivateRecordFile
        {
            Pid = pid,
            Started = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            Host = Environment.MachineName,
            Machine = machine,
            Stretch = "abc",
            Pictures = pictures,
            PictureFiles = [.. pictureFiles ?? []],
            TempCopies = [.. temps ?? []],
            Checkpoints = [.. checkpoints ?? []],
        };
        string path = Path.Combine(Folder, PrivateRecord.FileNameOf(data.Owner));
        PrivateRecord.Write(path, data);
        return path;
    }

    [Fact]
    public void Enter_WritesTheListsSoFar_AndTracking_AddsToThem()
    {
        var conversation = new PrivateConversation();
        conversation.TrackPicture(MakeFile("before.png"));   // made before the switch: the conversation's too
        using var record = new PrivateRecord(_profile, _time);
        conversation.Record = record;
        Assert.False(File.Exists(record.FilePath));   // not private: nothing written

        conversation.Enter(PrivateReason.Command, Settings("ask"));
        var written = PrivateRecord.Read(record.FilePath)!;
        Assert.Equal("ask", written.Pictures);
        Assert.Equal(conversation.StretchId, written.Stretch);
        Assert.Equal(OwnerLock.Me, written.Owner);
        Assert.Single(written.PictureFiles);

        _time.Advance(TimeSpan.FromSeconds(2));
        conversation.TrackTemp(MakeFile("temp.png"));
        conversation.TrackSpill(MakeFile("spill.log"));
        conversation.TrackCheckpoint("cp1");
        _time.Advance(PrivateRecord.Debounce);
        written = PrivateRecord.Read(record.FilePath)!;
        Assert.Single(written.TempCopies);
        Assert.Single(written.SpillLogs);
        Assert.Equal(["cp1"], written.Checkpoints);
        conversation.Leave();
    }

    [Fact]
    public void ABurst_IsDebounced_ToOneWriteASecond_AndFlushedWhole()
    {
        var (conversation, record) = Private();
        _time.Advance(TimeSpan.FromMilliseconds(100));
        conversation.TrackPicture(MakeFile("a.png"));   // inside the second: held back
        conversation.TrackPicture(MakeFile("b.png"));
        Assert.Empty(PrivateRecord.Read(record.FilePath)!.PictureFiles);

        _time.Advance(PrivateRecord.Debounce);
        Assert.Equal(2, PrivateRecord.Read(record.FilePath)!.PictureFiles.Count);
        conversation.Leave();
        record.Dispose();
    }

    [Fact]
    public void ANormalEnd_RemovesTheRecord_AndAHeldOpenPicture_IsLeftOff()
    {
        var (conversation, record) = Private("delete");
        string held = MakeFile("held.png");
        conversation.TrackPicture(held);
        conversation.TrackPicture(MakeFile("gone.png"));

        var result = conversation.DeleteFiles(deletePictures: true, isOpen: path => path == held);

        Assert.Equal([held], result.Open);
        Assert.False(File.Exists(record.FilePath));   // the open picture is the user's from here, as today
        conversation.Leave();
        record.Dispose();
    }

    [Fact]
    public void AKeepEnd_RemovesTheRecord_SoItsPicturesAreNeverSweptLater()
    {
        var (conversation, record) = Private("keep");
        string kept = MakeFile("kept.png");
        conversation.TrackPicture(kept);

        conversation.DeleteFiles(deletePictures: false);
        conversation.Leave();

        Assert.False(File.Exists(record.FilePath));
        Assert.True(File.Exists(kept));
        record.Dispose();
    }

    [Fact]
    public void AnOwedFile_IsRecordedOutsidePrivateToo_AndGoesOnceDeleted()
    {
        var conversation = new PrivateConversation();
        using var record = new PrivateRecord(_profile, _time);
        conversation.Record = record;
        string owed = MakeFile("owed.log");

        conversation.Owe(owed);
        var written = PrivateRecord.Read(record.FilePath)!;
        Assert.Equal([owed], written.Owed);
        Assert.Empty(written.PictureFiles);
        Assert.Equal("", written.Stretch);

        conversation.DeleteOwed();
        Assert.False(File.Exists(owed));
        Assert.False(File.Exists(record.FilePath));
    }

    [Fact]
    public async Task Sweep_UnderDelete_DeletesEverything_ButAFavorite_AndRemovesTheRecord()
    {
        string picture = MakeFile("p.png");
        string favorite = MakeFile("fav.png");
        string temp = MakeFile("t.png");
        string path = WriteDeadRecord("delete", [picture, favorite], [temp]);

        var lines = await PrivateRecordSweep.RunAsync(_profile, (_, _) => throw new InvalidOperationException("never asked"), null,
            p => p == favorite ? Favorites.FavoriteGuard.Favorite : Favorites.FavoriteGuard.None, null);

        Assert.False(File.Exists(picture));
        Assert.False(File.Exists(temp));
        Assert.True(File.Exists(favorite));
        Assert.False(File.Exists(path));
        Assert.Equal([PrivateText.SweptDeletedLine(1, 0)], lines);
    }

    /// <summary>A record whose lists hold nulls is read as what it holds, and one that fails never stops the rest (2026-12-11, review #20).</summary>
    [Fact]
    public async Task Sweep_ARecordWithNullLists_IsSwept_AndTheNextOneToo()
    {
        string firstTemp = MakeFile("a.png");
        string first = WriteDeadRecord("keep", temps: [firstTemp], pid: 111);
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(first))!;
        node["pictureFiles"] = null;
        node["spillLogs"] = null;
        node["owed"] = null;
        node["checkpoints"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonNode?[] { null, System.Text.Json.Nodes.JsonValue.Create("") });
        node["tempCopies"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonNode?[] { null, System.Text.Json.Nodes.JsonValue.Create(firstTemp) });
        File.WriteAllText(first, node.ToJsonString());
        string secondTemp = MakeFile("b.png");
        string second = WriteDeadRecord("keep", temps: [secondTemp]);

        await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.False(File.Exists(firstTemp));
        Assert.False(File.Exists(first));
        Assert.False(File.Exists(secondTemp));
        Assert.False(File.Exists(second));
    }

    [Fact]
    public async Task Sweep_UnderKeep_KeepsThePictures_DeletesTheTemps()
    {
        string picture = MakeFile("p.png");
        string temp = MakeFile("t.png");
        string path = WriteDeadRecord("keep", [picture], [temp]);

        var lines = await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.True(File.Exists(picture));
        Assert.False(File.Exists(temp));
        Assert.False(File.Exists(path));
        Assert.Empty(lines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sweep_UnderAsk_AsksOnce_AndFollowsTheAnswer(bool delete)
    {
        string picture = MakeFile("p.png");
        string path = WriteDeadRecord("ask", [picture]);
        int asked = 0;

        var lines = await PrivateRecordSweep.RunAsync(_profile, (pictures, pdfs) =>
        {
            asked++;
            Assert.Equal((1, 0), (pictures, pdfs));
            return Task.FromResult<bool?>(delete);
        }, null, null, null);

        Assert.Equal(1, asked);
        Assert.Equal(!delete, File.Exists(picture));
        Assert.False(File.Exists(path));
        Assert.Equal([delete ? PrivateText.SweptDeletedLine(1, 0) : PrivateText.SweptKeptLine(1, 0)], lines);
    }

    [Fact]
    public async Task Sweep_UnderAsk_WithNobodyToAsk_LeavesThePicturesAndTheRecord_ButRemovesTheCheckpoints()
    {
        string picture = MakeFile("p.png");
        string path = WriteDeadRecord("ask", [picture], checkpoints: ["cp1"]);
        var store = new FakeCheckpointStore();

        var lines = await PrivateRecordSweep.RunAsync(_profile, null, store, null, null);

        Assert.Empty(lines);
        Assert.True(File.Exists(picture));
        var left = PrivateRecord.Read(path)!;
        Assert.Equal([picture], left.PictureFiles);
        Assert.Empty(left.Checkpoints);
        Assert.Equal(["cp1"], store.RemovedNow);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("keep")]
    [InlineData("ask")]
    public async Task Sweep_RemovesTheCheckpoints_UnderEveryPicturesValue(string pictures)
    {
        WriteDeadRecord(pictures, checkpoints: ["cp1", "cp2"]);
        var store = new FakeCheckpointStore();

        await PrivateRecordSweep.RunAsync(_profile, (_, _) => Task.FromResult<bool?>(false), store, null, null);

        Assert.Equal(["cp1", "cp2"], store.RemovedNow);
        Assert.Empty(Directory.GetFiles(Folder));
    }

    /// <summary>
    /// With nobody to ask the temp copies, spill logs and owed files still go; only the pictures wait on the record (2026-12-10, review #25).
    /// </summary>
    [Fact]
    public async Task Sweep_UnderAsk_WithNobodyToAsk_StillDeletesTheTempsAndSpills()
    {
        string picture = MakeFile("p.png");
        string temp = MakeFile("t.tmp");
        string spill = MakeFile("spill.log");
        string path = WriteDeadRecord("ask", [picture], [temp]);
        var data = PrivateRecord.Read(path)!;
        data.SpillLogs = [spill];
        PrivateRecord.Write(path, data);

        await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.True(File.Exists(picture));
        Assert.False(File.Exists(temp));
        Assert.False(File.Exists(spill));
        var left = PrivateRecord.Read(path)!;
        Assert.Equal([picture], left.PictureFiles);
        Assert.Empty(left.TempCopies);
        Assert.Empty(left.SpillLogs);
        Assert.Empty(left.Owed);
    }

    /// <summary>A store that couldn't remove them all leaves the ids on the record for the next start (2026-12-10, review #20).</summary>
    [Fact]
    public async Task Sweep_KeepsTheCheckpointIds_WhenTheStoreCouldntRemoveThem()
    {
        string path = WriteDeadRecord("keep", checkpoints: ["cp1"]);
        var store = new FakeCheckpointStore { RemoveNowResult = false };

        await PrivateRecordSweep.RunAsync(_profile, null, store, null, null);

        Assert.Equal(["cp1"], store.RemovedNow);
        Assert.Equal(["cp1"], PrivateRecord.Read(path)!.Checkpoints);
    }

    /// <summary>
    /// An end's checkpoints stay on the record from the moment it begins until the store says they went (2026-12-10, review #20): the end's
    /// deletes no longer drop them, and a removal that failed keeps them.
    /// </summary>
    [Fact]
    public async Task AnEnd_KeepsItsCheckpointsOnTheRecord_UntilTheStoreRemovesThem()
    {
        var (conversation, record) = Private();
        conversation.TrackCheckpoint("cp1");
        record.Flush();

        conversation.DeleteFiles(deletePictures: true);
        record.Flush();
        string file = Assert.Single(Directory.GetFiles(Folder));
        Assert.Equal(["cp1"], PrivateRecord.Read(file)!.Checkpoints);

        var failing = new FakeCheckpointStore { RemoveNowResult = false };
        await conversation.RemoveCheckpointsAsync(failing, _profile);
        record.Flush();
        Assert.Equal(["cp1"], PrivateRecord.Read(file)!.Checkpoints);
        Assert.Empty(conversation.TakeCheckpoints());   // taken once: the record keeps them, the conversation doesn't hand them out again

        conversation.CheckpointsRemoved(["cp1"], removed: true);
        record.Flush();
        Assert.Empty(Directory.GetFiles(Folder));
        record.Dispose();
    }

    [Fact]
    public async Task Sweep_WithNoStore_KeepsTheCheckpointIds_OnTheRecord()
    {
        string path = WriteDeadRecord("keep", checkpoints: ["cp1"]);

        await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.Equal(["cp1"], PrivateRecord.Read(path)!.Checkpoints);
    }

    [Fact]
    public async Task Sweep_UnderDelete_OwesAPictureHeldOpen_AndTheNextStartDeletesItWithoutAsking()
    {
        string held = MakeFile("held.png");
        string path = WriteDeadRecord("ask", [held]);
        bool open = true;

        await PrivateRecordSweep.RunAsync(_profile, (_, _) => Task.FromResult<bool?>(true), null, null, p => open && p == held);
        Assert.True(File.Exists(held));
        Assert.Equal([held], PrivateRecord.Read(path)!.Owed);

        open = false;
        await PrivateRecordSweep.RunAsync(_profile, (_, _) => throw new InvalidOperationException("never asked again"), null, null, _ => false);
        Assert.False(File.Exists(held));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Sweep_LeavesALiveCopysRecord_AnotherMachinesAndItsOwn()
    {
        string picture = MakeFile("p.png");
        var liveOwner = new LockOwner(DeadPid + 1, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), Environment.MachineName);
        OwnerLock.LiveOwner = owner => owner == OwnerLock.Me || owner == liveOwner;
        string live = WriteDeadRecord("delete", [picture], pid: DeadPid + 1);
        using var machine = OwnerLock.MachineIdForTests("this-machine");
        OwnerLock.LiveOwner = owner => owner == OwnerLock.Me || owner == liveOwner;
        string foreign = WriteDeadRecord("delete", [picture], machine: "other-machine", pid: DeadPid + 2);
        var (conversation, record) = Private("delete");
        conversation.TrackPicture(picture);

        await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.True(File.Exists(picture));
        Assert.True(File.Exists(live));
        Assert.True(File.Exists(foreign));
        Assert.True(File.Exists(record.FilePath));
        conversation.Leave();
        record.Dispose();
    }

    [Fact]
    public async Task Sweep_LeavesAnUnreadableRecord()
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, "1-2.json");
        File.WriteAllText(path, "{ not json");

        var lines = await PrivateRecordSweep.RunAsync(_profile, null, null, null, null);

        Assert.Empty(lines);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void SweepLines_ArePinned()
    {
        Assert.Equal("🕶️ A private conversation that didn't end cleanly left 2 pictures. Keep them?", PrivateText.SweepQuestion(2, 0));
        Assert.Equal("🕶️ A private conversation that didn't end cleanly left 1 picture. Keep it?", PrivateText.SweepQuestion(1, 0));
        Assert.Equal("(🕶️ a private conversation that didn't end cleanly left the picture: deleted)", PrivateText.SweptDeletedLine(1, 0));
        Assert.Equal("(🕶️ kept 2 pictures and 1 PDF a private conversation that didn't end cleanly left)", PrivateText.SweptKeptLine(2, 1));
    }
}
