using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/sessions export</c> (2026-10-30, plan i-want-to-plan-effervescent-adleman): a stored session written into the working folder.</summary>
public partial class ChatScreenTests
{
    private string ExportsFolder => Path.Combine(_settings.ProfileDirectory, "files");

    private string ExportStem(long id)
    {
        using var store = OpenSessions();
        return SessionExport.Stem(store.Summary(id)!, _time.LocalTimeZone);
    }

    [Fact]
    public async Task Session_Export_WritesTheNoteAndItsPictures_AndASecondExportTakesDash2()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id = SeedPictureSession();
        StepsWhenIdle(Line("/sessions export " + id), Line("/sessions export #" + id + " md"), Line("/exit"));

        string output = await RunAsync();

        string stem = ExportStem(id);
        Assert.Contains(SessionText.ExportedNotice(id, stem + ".md"), output);
        Assert.Contains(SessionText.ExportedNotice(id, stem + "-2.md"), output);
        Assert.True(File.Exists(Path.Combine(ExportsFolder, stem + "-pictures", "turn-1-1.png")));
        Assert.True(File.Exists(Path.Combine(ExportsFolder, stem + "-2-pictures", "turn-2-1.png")));
        Assert.Contains("title: look", File.ReadAllText(Path.Combine(ExportsFolder, stem + ".md")));
    }

    [Fact]
    public async Task Session_ExportHtml_OfThisConversation_IsOnePage()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"), Line("/sessions export html"), Line("/exit"));

        string output = await RunAsync();

        string stem = ExportStem(1);
        Assert.Contains(SessionText.ExportedNotice(1, stem + ".html"), output);
        Assert.Contains("<p>Hello.</p>", File.ReadAllText(Path.Combine(ExportsFolder, stem + ".html")));
        Assert.Single(Directory.EnumerateFileSystemEntries(ExportsFolder));
    }

    [Fact]
    public async Task Session_Export_OfAMissingId_OrABadWord_WritesNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        StepsWhenIdle(Line("/sessions export 99"), Line("/sessions export 99 txt"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ChatScreen.SessionMissingError(99), output);
        Assert.Contains(ChatScreen.SessionUsageError, output);
        Assert.False(Directory.Exists(ExportsFolder) && Directory.EnumerateFileSystemEntries(ExportsFolder).Any());
    }

    [Fact]
    public async Task Session_Export_BeforeTheFirstTurn_SaysNoSessionYet()
    {
        _settings.Update(d => d.TtsOutput = false);
        StepsWhenIdle(Line("/sessions export"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ChatScreen.SessionNoneYetNotice, output);
    }

    /// <summary><c>/export</c> (2026-12-23) is <c>/sessions export</c> of the conversation on screen: Markdown alone, a format by its word, no id.</summary>
    [Fact]
    public async Task Export_WritesTheConversationOnScreen_AndTakesNoId()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("/export"), Line("hi"), Line("/export"), Line("/export HTML"), Line("/export docx"), Line("/export 1"), Line("/export md now"), Line("/exit"));

        string output = await RunAsync();

        string stem = ExportStem(1);
        Assert.Contains(ChatScreen.SessionNoneYetNotice, output);
        Assert.Contains(SessionText.ExportedNotice(1, stem + ".md"), output);
        Assert.Contains(SessionText.ExportedNotice(1, stem + ".html"), output);
        Assert.Contains(SessionText.ExportedNotice(1, stem + ".docx"), output);
        Assert.Equal(2, CountOf(output, ChatScreen.ExportUsageError));
        Assert.Equal([stem + ".docx", stem + ".html", stem + ".md"], Directory.EnumerateFileSystemEntries(ExportsFolder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    /// <summary>A PDF (2026-12-23) with no browser says which formats need none; with one it is the browser's print, from a page that is gone after.</summary>
    [Fact]
    public async Task Export_Pdf_NeedsABrowser()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"), Line("/export pdf"),
            input => { _browser.Executable = OperatingSystem.IsWindows() ? @"C:\Edge\msedge.exe" : "/Applications/Edge"; PushLine(input, "/export pdf"); },
            Line("/exit"));

        string output = await RunAsync();

        string stem = ExportStem(1);
        Assert.Contains("Exporting a PDF needs Edge, Chrome", output);
        Assert.Contains(SessionText.ExportedNotice(1, stem + ".pdf"), output);
        Assert.Equal(_browser.PdfBytes, File.ReadAllBytes(Path.Combine(ExportsFolder, stem + ".pdf")));
        Assert.Contains("<p>Hello.</p>", Assert.Single(_browser.PdfPages));
        Assert.False(File.Exists(_browser.PdfRuns[0].Page.LocalPath));
    }

    /// <summary>Esc while an export runs stops it (2026-12-24, the review's #6: nothing listened, so a long PDF held the screen), said, with no file left.</summary>
    [Fact]
    public async Task Export_StoppedByEsc_SaysSo_AndLeavesNoFile()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        bool cancelled = false;
        StepsWhenIdle(Line("hi"),
            input =>
            {
                _browser.Executable = OperatingSystem.IsWindows() ? @"C:\Edge\msedge.exe" : "/Applications/Edge";
                _browser.PdfHold = async token =>
                {
                    input.Push(Keys.Escape);
                    cancelled = await Task.Run(() => token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
                    token.ThrowIfCancellationRequested();
                };
                PushLine(input, "/export pdf");
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(cancelled);
        Assert.Contains(SessionText.ExportStoppedNotice(1), output);
        Assert.DoesNotContain("exported session", output);
        Assert.False(Directory.Exists(ExportsFolder) && Directory.EnumerateFileSystemEntries(ExportsFolder).Any());
    }

    /// <summary>An Esc after a note was written changes nothing about it (2026-12-24): the file is there, so it is named, never called stopped.</summary>
    [Fact]
    public async Task Export_EscAfterTheFileLanded_StillNamesIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"),
            input =>
            {
                Diagnostics.DiagnosticLog.Emitted += Landed;
                PushLine(input, "/export");

                void Landed(Diagnostics.DiagnosticEvent e)
                {
                    if (e.Message.Contains(" → ", StringComparison.Ordinal) && e.Message.StartsWith("session export:", StringComparison.Ordinal))
                    {
                        Diagnostics.DiagnosticLog.Emitted -= Landed;
                        input.Push(Keys.Escape);
                        Thread.Sleep(700);   // the watch reads the key while the work is still out
                    }
                }
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SessionText.ExportedNotice(1, ExportStem(1) + ".md"), output);
        Assert.DoesNotContain(SessionText.ExportStoppedNotice(1), output);
    }

    /// <summary>With <c>Session logging</c> off nothing on screen is saved, so a bare export says so; a stored one by its id still exports.</summary>
    [Fact]
    public async Task Session_Export_WithLoggingOff_SaysThisOneIsntSaved_AndAnIdStillWorks()
    {
        _settings.Update(d => { d.TtsOutput = false; d.SessionLogging = false; });
        long id = SeedSession();
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(Line("hi"), Line("/sessions export"), Line("/sessions export " + id), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SessionText.NotSavedNotice, output);
        Assert.Contains(SessionText.ExportedNotice(id, ExportStem(id) + ".md"), output);
    }

    /// <summary>
    /// The working folder moved after the export began (2026-10-30, review F8): the note, its pictures and the notice's path all stay in the
    /// folder the export started in.
    /// </summary>
    [Fact]
    public async Task Session_Export_TheFolderMovedMidExport_KeepsTheNoteAndItsPicturesTogether()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id = SeedPictureSession();
        string stem = ExportStem(id);
        string elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        _sessionLoad = loaded =>
        {
            _settings.Update(d => d.WorkingDirectory = elsewhere);
            using var store = OpenSessions();
            return store.Load(loaded);
        };
        StepsWhenIdle(Line("/sessions export " + id), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SessionText.ExportedNotice(id, stem + ".md"), output);
        Assert.True(File.Exists(Path.Combine(ExportsFolder, stem + ".md")));
        Assert.True(File.Exists(Path.Combine(ExportsFolder, stem + "-pictures", "turn-1-1.png")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
    }

    /// <summary>
    /// An export that throws is an error line on the slash form and on the Sessions pane alike (2026-10-30, review F10/F11: the pane awaited
    /// the export bare), logged, and the pane stays open. Since 2026-12-04 the row page is the /usage Sessions tab's: its error is said after
    /// the page, where the reopened tab shows it (its status line redrawn, so it is counted as there, not as twice).
    /// </summary>
    [Fact]
    public async Task Session_Export_ALoadThatThrows_IsAnError_OnTheSlashFormAndThePane()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        long id = SeedSession();
        _sessionLoad = _ => throw new InvalidOperationException("the disk went away");
        StepsWhenIdle(
            Line("/sessions export " + id),
            Line("/sessions"), Key(Keys.Enter), Key(Keys.Down), Key(Keys.Down), Key(Keys.Enter), Key(Keys.Enter),   // the row page's export, Markdown
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        string error = "  ✗ " + SessionText.ExportFailedError(id);
        int slash = output.IndexOf(error, StringComparison.Ordinal);
        int page = output.IndexOf(" › " + SessionsMenu.ExportWord, StringComparison.Ordinal);   // the format page's title
        Assert.InRange(slash, 0, page);   // the slash form's, before the page opened
        Assert.True(output.IndexOf(error, page, StringComparison.Ordinal) > page);   // and the pane's, after
        Assert.False(Directory.Exists(ExportsFolder) && Directory.EnumerateFileSystemEntries(ExportsFolder).Any());
    }
}
