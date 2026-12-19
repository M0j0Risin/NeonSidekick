using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

public class PersonaFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string FilePath => Path.Combine(_dir, PersonaFile.FileName);

    private void WriteFile(string text)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, text);
    }

    /// <summary><c>WriteText</c> (2026-11-22, the advisor templates): replaces the file whole, the platform's line endings and a final newline, read at once.</summary>
    [Fact]
    public void WriteText_ReplacesTheFile_InThePlatformsLineEndings_AndTheNextReadSeesIt()
    {
        var persona = new PersonaFile(_dir);
        WriteFile("You are Rex.");
        Assert.Equal("You are Rex.", persona.Read());

        persona.WriteText("  You are Ada.\nShe counts.\r\n  ");
        Assert.Equal("You are Ada." + Environment.NewLine + "She counts." + Environment.NewLine, File.ReadAllText(FilePath));
        Assert.Equal("You are Ada.\nShe counts.", persona.Read());

        var fresh = new PersonaFile(Path.Combine(_dir, "new"));
        fresh.WriteText("Made.");
        Assert.Equal("Made.", fresh.Read());
    }

    [Fact]
    public void TerminalArguments_ANewWindowInTheFolder_QuotedByTheArgvRules_TheSemicolonsEscaped()
    {
        // /terminal (2026-10-03): wt.exe's own command line, pinned.
        Assert.Equal(@"-w new -d ""D:\Repo\Neon""", PersonaFile.TerminalArguments(@"D:\Repo\Neon"));
        Assert.Equal(@"-w new -d ""C:\My Files\docs""", PersonaFile.TerminalArguments(@"C:\My Files\docs"));
        Assert.Equal(@"-w new -d ""D:\\""", PersonaFile.TerminalArguments(@"D:\"));   // the root's backslash doubled before the quote
        Assert.Equal(@"-w new -d ""D:\a\\b\\""", PersonaFile.TerminalArguments(@"D:\a\\b\"));
        Assert.Equal(@"-w new -d ""D:\one\;two""", PersonaFile.TerminalArguments(@"D:\one;two"));   // wt splits its commands at a bare ;
        Assert.Throws<ArgumentException>(() => PersonaFile.TerminalArguments(" "));
    }

    [Fact]
    public void FilePath_IsPersonaMdUnderTheDirectory()
    {
        var persona = new PersonaFile(_dir);
        Assert.Equal(FilePath, persona.FilePath);
        Assert.Equal("persona.md", PersonaFile.FileName);
        Assert.Equal(4000, PersonaFile.MaxLength);
    }

    [Fact]
    public void MissingFile_IsNull_AndNotActive()
    {
        var persona = new PersonaFile(_dir);
        Assert.Null(persona.Read());
        Assert.False(persona.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n\t\n")]
    public void BlankFile_IsNull(string content)
    {
        WriteFile(content);
        var persona = new PersonaFile(_dir);
        Assert.Null(persona.Read());
        Assert.False(persona.IsActive);
    }

    [Fact]
    public void Text_IsTrimmedAndNewlinesFolded_AndActive()
    {
        WriteFile("\r\n  You are Rex, a gruff pirate.\r\n\r\nYou answer in one sentence.  \r\n");
        var persona = new PersonaFile(_dir);
        Assert.Equal("You are Rex, a gruff pirate.\n\nYou answer in one sentence.", persona.Read());
        Assert.True(persona.IsActive);
    }

    [Fact]
    public void Utf8Bom_IsNotPartOfTheText()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "You are Rex.", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal("You are Rex.", new PersonaFile(_dir).Read());
    }

    [Fact]
    public void CopyTo_CreatesTheDirectory_AndReplacesWhatIsThere()
    {
        // 2026-09-21: /persona copy <profile> [force] (/profile push persona <name> [overwrite] since 2026-10-10) — byte for byte, the directory made, a file there replaced (the force rule is the caller's).
        WriteFile("You are Rex.");
        var persona = new PersonaFile(_dir);
        string other = Path.Combine(_dir, "other");
        Assert.False(Directory.Exists(other));

        persona.CopyTo(other);
        string copy = Path.Combine(other, PersonaFile.FileName);
        Assert.Equal("You are Rex.", File.ReadAllText(copy));
        Assert.Equal("You are Rex.", persona.Read());   // the source stays

        WriteFile("You are Morgan, a calm librarian.");
        persona.CopyTo(other);
        Assert.Equal("You are Morgan, a calm librarian.", File.ReadAllText(copy));

        File.Delete(FilePath);
        Assert.Throws<FileNotFoundException>(() => persona.CopyTo(other));   // an IOException: the command reports it
        Assert.Throws<ArgumentException>(() => persona.CopyTo(""));
    }

    [Fact]
    public void CopyFrom_ReplacesThisFile_AndTheNextReadSeesIt()
    {
        // 2026-10-10: /profile pull persona <name> [overwrite] — the other folder's file byte for byte over this one, read again at once.
        string other = Path.Combine(_dir, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, PersonaFile.FileName), "You are Morgan, a calm librarian.");
        var persona = new PersonaFile(Path.Combine(_dir, "mine"));   // no folder yet: made by the copy

        persona.CopyFrom(other);
        Assert.Equal("You are Morgan, a calm librarian.", persona.Read());

        WriteFile("You are Rex.");
        persona = new PersonaFile(_dir);
        Assert.Equal("You are Rex.", persona.Read());
        persona.CopyFrom(other);
        Assert.Equal("You are Morgan, a calm librarian.", persona.Read());   // a cached read does not hide it
        Assert.Equal("You are Morgan, a calm librarian.", File.ReadAllText(Path.Combine(other, PersonaFile.FileName)));   // the source stays

        File.Delete(Path.Combine(other, PersonaFile.FileName));
        Assert.Throws<FileNotFoundException>(() => persona.CopyFrom(other));   // an IOException: the command reports it
        Assert.Throws<ArgumentException>(() => persona.CopyFrom(""));
    }

    [Fact]
    public void Rewrite_IsPickedUpOnTheNextRead_AndDeletionFallsBackToNull()
    {
        WriteFile("You are Rex.");
        var persona = new PersonaFile(_dir);
        Assert.Equal("You are Rex.", persona.Read());

        // A different length so the change is seen even within the file system's timestamp granularity.
        WriteFile("You are Morgan, a calm librarian.");
        Assert.Equal("You are Morgan, a calm librarian.", persona.Read());

        File.Delete(FilePath);
        Assert.Null(persona.Read());
        Assert.False(persona.IsActive);

        WriteFile("You are Rex.");
        Assert.Equal("You are Rex.", persona.Read());
    }

    [Fact]
    public void UnchangedFile_IsNotReReadButStillReturnsTheText()
    {
        WriteFile("You are Rex.");
        var persona = new PersonaFile(_dir);
        Assert.Equal("You are Rex.", persona.Read());
        Assert.Equal("You are Rex.", persona.Read());
        Assert.True(persona.IsActive);
    }

    [Fact]
    public void OverLength_IsCutWithAnEllipsis_WithOneWarning()
    {
        WriteFile(new string('a', PersonaFile.MaxLength + 500));
        var warnings = CaptureWarnings(out var stop);
        try
        {
            var persona = new PersonaFile(_dir);
            string? text = persona.Read();
            Assert.NotNull(text);
            Assert.Equal(PersonaFile.MaxLength, text.Length);
            Assert.EndsWith("…", text, StringComparison.Ordinal);
            Assert.Equal(text, persona.Read());
        }
        finally
        {
            stop();
        }

        Assert.Equal(PersonaFile.TruncatedWarning(PersonaFile.MaxLength + 500), Assert.Single(warnings));
        Assert.Contains("persona.md is 4500 characters; using the first 4000.", warnings[0]);
    }

    [Fact]
    public void ADirectoryNamedPersonaMd_CountsAsAbsent()
    {
        Directory.CreateDirectory(FilePath);
        var warnings = CaptureWarnings(out var stop);
        try
        {
            var persona = new PersonaFile(_dir);
            Assert.Null(persona.Read());
            Assert.False(persona.IsActive);
        }
        finally
        {
            stop();
        }

        Assert.Empty(warnings);
    }

    [Fact]
    public void ALockedFile_WarnsOnce_IsNull_AndIsReadOnceReleased()
    {
        WriteFile("You are Rex.");
        var warnings = CaptureWarnings(out var stop);
        try
        {
            var persona = new PersonaFile(_dir);
            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Null(persona.Read());
                Assert.Null(persona.Read());
                Assert.False(persona.IsActive);
            }

            Assert.Equal("You are Rex.", persona.Read());
            Assert.True(persona.IsActive);
        }
        finally
        {
            stop();
        }

        string warning = Assert.Single(warnings);
        Assert.StartsWith("Could not read persona.md; using the default persona: ", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureExists_ForAProfile_SeedsTheTextUnderItsName()
    {
        var persona = new PersonaFile(_dir, "zack");
        Assert.StartsWith("You are Zack, ", persona.DefaultText, StringComparison.Ordinal);
        Assert.True(persona.EnsureExists());
        Assert.Equal(persona.DefaultText, persona.Read());
    }

    [Fact]
    public void EnsureExists_CreatesTheFileWithTheDefaultPersona_Once()
    {
        var persona = new PersonaFile(_dir);
        Assert.True(persona.EnsureExists());
        Assert.Equal(Assistant.DefaultPersona.ReplaceLineEndings() + Environment.NewLine, File.ReadAllText(FilePath));   // the platform's breaks throughout (2026-10-03)
        // The seeded file is the default persona, so the prompt now carries it as a custom persona of the same words.
        Assert.Equal(Assistant.DefaultPersona, persona.Read());

        File.WriteAllText(FilePath, "You are Rex.");
        Assert.False(persona.EnsureExists());
        Assert.Equal("You are Rex.", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Normalize_IsPinned()
    {
        Assert.Equal("a\nb\n\nc", PersonaFile.Normalize("  a\r\nb\r\r\nc \n"));
        Assert.Equal("", PersonaFile.Normalize("\r\n \t"));

        string cut = PersonaFile.Normalize(new string('x', PersonaFile.MaxLength + 1), out bool truncated);
        Assert.True(truncated);
        Assert.Equal(PersonaFile.MaxLength, cut.Length);
        Assert.EndsWith("…", cut, StringComparison.Ordinal);

        string exact = PersonaFile.Normalize(new string('x', PersonaFile.MaxLength), out truncated);
        Assert.False(truncated);
        Assert.Equal(PersonaFile.MaxLength, exact.Length);
    }

    [WindowsFact]
    public async Task EditAndWaitAsync_RunsAConfiguredCommandThroughCmd_AndWaitsForIt()
    {
        // /draft's configured-editor leg (2026-09-19) without an editor: a command that writes the
        // file and exits — the wait ends after it did, so the text is there when the screen reads it.
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "draft.txt");
        File.WriteAllText(path, "");

        await PersonaFile.EditAndWaitAsync(path, "cmd /c echo drafted>", CancellationToken.None);

        Assert.Equal("drafted\r\n", File.ReadAllText(path));
    }

    [WindowsFact]
    public async Task EditAndWaitAsync_TheToken_EndsTheWait_AndLeavesTheProcess()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "draft.txt");
        File.WriteAllText(path, "");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        // ping as a sleep (a couple of seconds); the token fires first and the wait throws, the process runs on.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PersonaFile.EditAndWaitAsync(path, "cmd /c ping -n 3 127.0.0.1 >nul & rem", cts.Token));
    }

    /// <summary>
    /// The Unix twins of the <c>cmd</c> editor tests above (2026-10-06, the macOS build): the configured command runs through
    /// <c>/bin/sh</c> with the path as <c>$1</c> (<c>DraftFile.UnixStart</c>); the wait ends with it, and the token ends the wait.
    /// </summary>
    [UnixFact]
    public async Task EditAndWaitAsync_RunsAConfiguredCommandThroughSh_AndWaitsForIt()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "draft it.txt");
        File.WriteAllText(path, "");

        await PersonaFile.EditAndWaitAsync(path, "echo drafted >", CancellationToken.None);

        Assert.Equal("drafted\n", File.ReadAllText(path));

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PersonaFile.EditAndWaitAsync(path, "sleep 3; :", cts.Token));
    }

    /// <summary>The editor never has the terminal, and what it prints, however much, is nobody's to read (2026-12-16, the user's <c>^[[7;1R</c> after <c>/code</c>).</summary>
    [UnixFact]
    public async Task EditAndWaitAsync_GivesTheEditorNoTerminal_AndAMuchPrintedLineHoldsNothing()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "draft.txt");
        string script = Path.Combine(_dir, "editor.sh");
        File.WriteAllText(path, "");
        File.WriteAllText(script, "for f in 0 1 2; do [ -t $f ] && echo tty >> \"$1\"; done\nhead -c 300000 /dev/zero\nhead -c 300000 /dev/zero >&2\necho done >> \"$1\"\n");

        await PersonaFile.EditAndWaitAsync(path, $"/bin/sh '{script}'", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal("done\n", File.ReadAllText(path));
    }

    /// <summary><c>/usr/bin/open</c>'s start, what <c>/draft</c> waits for with no editor set on a Mac: every stream redirected.</summary>
    [Fact]
    public void OpenStart_RedirectsEveryStream()
    {
        var start = PersonaFile.OpenStart(["/a b.txt"]);

        Assert.Equal("/usr/bin/open", start.FileName);
        Assert.Equal(["/a b.txt"], start.ArgumentList);
        Assert.True(start.RedirectStandardInput && start.RedirectStandardOutput && start.RedirectStandardError && !start.UseShellExecute);
    }

    [Fact]
    public async Task EditAndWaitAsync_ChecksItsArguments()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => PersonaFile.EditAndWaitAsync(" ", "", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => PersonaFile.EditAndWaitAsync(@"C:\x.txt", null!, CancellationToken.None));
    }

    private static List<string> CaptureWarnings(out Action stop)
    {
        var warnings = new List<string>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == PersonaFile.Category && e.Level == DiagnosticLevel.Warning) warnings.Add(e.Message); };
        DiagnosticLog.Emitted += capture;
        stop = () => DiagnosticLog.Emitted -= capture;
        return warnings;
    }

    /// <summary>The built-in first line follows the file to another profile's name (2026-12-19); every other byte, and every other line, stays.</summary>
    [Fact]
    public void Renamed_SwapsTheBuiltInIdentityAlone()
    {
        string zack = Assistant.IdentityFor("zack");
        Assert.Equal("You are Zack" + Assistant.IdentityTail, zack);

        Assert.Equal(Assistant.IdentityFor("bob") + "\r\n\r\nTalk.\n", PersonaFile.Renamed(zack + "\r\n\r\nTalk.\n", "zack", "bob"));
        Assert.Equal(Assistant.DefaultIdentity, PersonaFile.Renamed(zack, "Zack", "neon"));
        Assert.Null(PersonaFile.Renamed(zack, "ada", "bob"));                                    // another profile's
        Assert.Null(PersonaFile.Renamed("You are Jarvis" + Assistant.IdentityTail, "zack", "bob"));   // the user's name for it
        Assert.Null(PersonaFile.Renamed(zack + " Also a poet.", "zack", "bob"));
        Assert.Null(PersonaFile.Renamed("\n" + zack, "zack", "bob"));
        Assert.Null(PersonaFile.Renamed(zack, "zack", "Zack"));                                  // the same name
    }

    [Fact]
    public void Rename_KeepsTheEncoding_AndLeavesAMissingFileAlone()
    {
        PersonaFile.Rename(_dir, "zack", "bob");
        Assert.False(File.Exists(FilePath));

        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, Assistant.DefaultPersonaFor("zack").ReplaceLineEndings("\r\n"), System.Text.Encoding.Unicode);
        PersonaFile.Rename(_dir, "zack", "bob");

        Assert.Equal([0xFF, 0xFE], File.ReadAllBytes(FilePath)[..2]);
        Assert.Equal(Assistant.DefaultPersonaFor("bob").ReplaceLineEndings("\r\n"), File.ReadAllText(FilePath));
    }
}
