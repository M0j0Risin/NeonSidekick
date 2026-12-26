using NeonSidekick.Files;

namespace NeonSidekick.Tests;

/// <summary><see cref="ContendedFile"/>: a small file read while another copy of the app saves it (2026-12-25, the isolation records'; its own since 2026-12-26).</summary>
public sealed class ContendedFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-contended-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly Lock _gate = new();

    public ContendedFileTests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "state.json");
        File.WriteAllText(_path, "{\"a\": 1}");
    }

    public void Dispose() => WorkingDirectory.DeleteDirectoryQuietly(_dir);

    [Fact]
    public void Read_WaitsOutAnotherCopysSave()
    {
        string path = _path;
        string text = File.ReadAllText(path);

        var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(text, ContendedFile.ReadText(path, _gate, held.Dispose));   // refused once, then there

        File.Delete(path);
        Assert.Equal(text, ContendedFile.ReadText(path, _gate, () => File.WriteAllText(path, text)));   // gone for a moment

        held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        int pauses = 0;
        Assert.Equal(text, ContendedFile.ReadText(path, _gate, () =>
        {
            if (++pauses == 1)
            {
                held.Dispose();
                File.Delete(path);
            }
            else
            {
                File.WriteAllText(path, text);
            }
        }));   // refused, then gone for a moment
    }

    [Fact]
    public void Read_OfAFileReallyKept_StillThrows_AndOneNotThereIsNone()
    {
        string path = _path;
        int pauses = 0;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => ContendedFile.ReadText(path, _gate, () => pauses++));
        }

        Assert.Equal(ContendedFile.ReadTries - 1, pauses);
        File.Delete(path);
        pauses = 0;
        Assert.Null(ContendedFile.ReadText(path, _gate, () => pauses++));
        Assert.Equal(1, pauses);
    }

    [Fact]
    public void AFileBeingRead_CanBeSaved()
    {
        string path = _path;
        using (ContendedFile.Open(path))
        {
            WorkingDirectory.WriteAtomically(path, "{}"u8.ToArray());
        }

        Assert.Equal("{}", File.ReadAllText(path));
    }
}
