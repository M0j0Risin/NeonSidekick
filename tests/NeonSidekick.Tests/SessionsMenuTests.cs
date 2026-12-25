using NeonSidekick.App;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public partial class SessionsMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly ManualTimeProvider _time = new();
    private readonly SessionStore _store;
    private readonly List<long> _purged = new();
    private readonly List<(long Id, SessionExportFormat Format)> _exported = new();
    private string? _exportError;
    private long? _current;

    /// <summary>An export still running until this ends (2026-12-23), and whether its token ended it.</summary>
    private TaskCompletionSource? _exportRuns;
    private bool _exportCanceled;

    /// <summary>The screen's exporter, faked: the call kept, its notice (or <see cref="_exportError"/>) handed back.</summary>
    private async Task<(string? Notice, string? Error)> Export(long id, SessionExportFormat format, CancellationToken cancellationToken)
    {
        _exported.Add((id, format));
        if (_exportRuns is { } runs)
        {
            try
            {
                await runs.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _exportCanceled = true;
                return (null, null);
            }
        }

        return _exportError is { } error ? (null, error) : (SessionText.ExportedNotice(id, "x.html"), null);
    }

    public SessionsMenuTests()
    {
        _console.Interactive();
        _console.Profile.Width = 100;
        _store = new SessionStore(_dir, _time);
    }

    public void Dispose()
    {
        _store.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    private long Seed(string title, int turns = 1)
    {
        long id = _store.Begin(title, "llama")!.Value;
        for (int i = 0; i < turns; i++)
        {
            _store.AppendTurn(id, "q" + i, "r" + i, 0, [], [], 0, 1, 1, false);
        }

        _time.Advance(TimeSpan.FromMinutes(1));
        return id;
    }

    /// <summary>The row page's lines (2026-12-04: the Sessions tab passes its own sink), kept by kind.</summary>
    private sealed class Lines : INoticeSink
    {
        public List<string> Notices { get; } = [];

        public List<string> Errors { get; } = [];

        public void Notice(string text) => Notices.Add(text);

        public void Warning(string text) => Notices.Add(text);

        public void Error(string text) => Errors.Add(text);
    }

    /// <summary>The menu over a pane with geometry: the row page a level of the pane.</summary>
    private (SessionsMenu Menu, ScreenPane Pane) PaneMenu(Spectre.Console.IAnsiConsoleInput? input = null)
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), _time) { Hint = () => "idle" };
        var keys = new KeySource(input ?? _console.Input, TimeSpan.FromMilliseconds(1));
        var menu = new SessionsMenu(_store, new TranscriptRenderer(pane), new MenuPane(pane, keys), new InputLine(pane, keys), _purged.Add, Export);
        pane.Show();
        return (menu, pane);
    }

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    private static string Titled(string row, int width = 100) => row + new string(' ', width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    /// <summary>The row page (2026-12-04, the Sessions tab's Enter): its four rows under the session's title; restore hands the id back, the pane closed.</summary>
    [Fact]
    public async Task RowPage_ShowsItsRows_AndRestoreHandsTheIdBack_ThePaneClosed()
    {
        long a = Seed("first");
        long b = Seed("second");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Enter);   // restore

        Assert.Equal(SessionsMenu.RowOutcome.Restore, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        HeldRows.AssertContains("\n" + Titled(SessionsMenu.RowTitle(_store.Load(a)!.Summary)) + "\n \n▸ restore  load it into the transcript and go on from there\n  rename   give it a new title\n  export   write it to a file in the working folder: Markdown, HTML, PDF or Word\n  purge    remove it and its turns for good\n", Rule(100) + "\n" + SessionsMenu.RowKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        Assert.Equal(b, _store.List(0)[0].Id);   // nothing changed in the store
        Assert.Empty(lines.Notices);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_RestoreOfTheCurrent_IsANotice_AndEscIsNothing()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Enter);

        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: true, lines, CancellationToken.None));
        Assert.Equal([SessionsMenu.CurrentNotice], lines.Notices);

        Push(Keys.Escape);
        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: true, lines, CancellationToken.None));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_RenameReadsTheTitleInTheSlot_AndSaysSo()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Down, Keys.Enter);   // rename
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("Vosk notes");
        Push(Keys.Enter);

        Assert.Equal(SessionsMenu.RowOutcome.Changed, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        // The slot under the row page with the edit keys (the pre-filled title is typed into it in place, not part of the draw).
        HeldRows.AssertContains("\n▸ rename   give it a new title\n  export   write it to a file in the working folder: Markdown, HTML, PDF or Word\n  purge    remove it and its turns for good\n", "› \n" + Rule(100) + "\n" + SettingsMenu.EditKeys, MenuLayout.Rows(_console.Output));
        Assert.Equal([SessionsMenu.RenamedNotice("Vosk notes")], lines.Notices);
        var summary = _store.Load(a)!.Summary;
        Assert.Equal(("Vosk notes", TitleSource.User), (summary.Title, summary.TitleSource));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_RenameEscKeepsTheTitle()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Down, Keys.Enter, Keys.Escape);

        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        Assert.Equal("first", _store.Load(a)!.Summary.Title);
        Assert.Empty(lines.Notices);
        pane.Dispose();
    }

    /// <summary>
    /// The rename box alone (2026-09-28, the upper rule's session name double-clicked): the row page's rename row on its own,
    /// the title in the slot; a new one is stored as the user's, the pane closes and the notice lands in the transcript.
    /// </summary>
    [Fact]
    public async Task Rename_Alone_ReadsTheTitleInTheSlot_AndClosesThePane()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Backspace);
        _console.Input.PushText("Vosk notes");
        Push(Keys.Enter);

        Assert.True(await menu.RenameAsync(a, CancellationToken.None));

        Assert.Contains("\n" + Titled(SessionsMenu.RowTitle(new SessionSummary(a, default, default, "first", TitleSource.FirstLine, "llama", 1))) + "\n \n▸ rename   give it a new title\n \n› \n" + Rule(100) + "\n" + SettingsMenu.EditKeys, MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain("restore  load it", MenuLayout.Rows(_console.Output));
        Assert.Contains("  · " + SessionsMenu.RenamedNotice("Vosk notes"), MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        var summary = _store.Load(a)!.Summary;
        Assert.Equal(("Vosk notes", TitleSource.User), (summary.Title, summary.TitleSource));
        pane.Dispose();
    }

    [Fact]
    public async Task Rename_Alone_EscKeepsTheTitle_AndClosesThePane()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        Push(Keys.Escape);

        Assert.False(await menu.RenameAsync(a, CancellationToken.None));

        Assert.Equal(("first", TitleSource.FirstLine), (_store.Load(a)!.Summary.Title, _store.Load(a)!.Summary.TitleSource));
        Assert.DoesNotContain("(renamed:", MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task Rename_Alone_OfASessionGone_IsTheError_AndOpensNothing()
    {
        long a = Seed("first");
        Assert.True(_store.Purge(a));
        var (menu, pane) = PaneMenu();

        Assert.False(await menu.RenameAsync(a, CancellationToken.None));

        Assert.Contains("  ✗ " + SessionsMenu.RenameFailedError(a), MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_PurgeAsksUnderIt_YesRemoves_TheScreenIsTold()
    {
        Seed("first");
        long b = Seed("second");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.End, Keys.Enter);   // purge
        Push(Keys.Down, Keys.Enter);  // Yes

        Assert.Equal(SessionsMenu.RowOutcome.Changed, await menu.RowPageAsync(_store.Summary(b)!, current: false, lines, CancellationToken.None));

        HeldRows.AssertContains("\n" + Titled(SessionsMenu.PurgePrompt(new SessionSummary(b, _time.GetUtcNow(), _time.GetUtcNow(), "second", TitleSource.FirstLine, "llama", 1))) + "\n \n▸ No\n  Yes\n", Rule(100) + "\n" + SettingsMenu.ConfirmKeys, MenuLayout.Rows(_console.Output));
        Assert.Equal([SessionsMenu.PurgedNotice(b)], lines.Notices);
        Assert.Equal([b], _purged);
        Assert.Null(_store.Load(b));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_PurgeNo_Keeps()
    {
        long a = Seed("only");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.End, Keys.Enter, Keys.Enter);   // purge → No

        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        Assert.Equal([SessionsMenu.KeptNotice], lines.Notices);
        Assert.Equal(1, _store.Count);
        Assert.Empty(_purged);
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_ExportAsksTheFormat_UnderTheRowPage_AndSaysTheNotice()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Down, Keys.Down, Keys.Enter);   // export
        Push(Keys.Down, Keys.Enter);              // HTML

        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        var summary = _store.Summary(a)!;
        Assert.Contains("\n" + Titled(SessionsMenu.RowTitle(summary) + " › " + SessionsMenu.ExportWord) + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains("HTML     " + SessionText.ExportHtmlNote, MenuLayout.Rows(_console.Output));
        Assert.Equal([(a, SessionExportFormat.Html)], _exported);
        Assert.Equal([SessionText.ExportedNotice(a, "x.html")], lines.Notices);
        Assert.Equal(1, _store.Count);
        pane.Dispose();
    }

    /// <summary>
    /// A PDF takes seconds (2026-12-23): the pane says it is exporting until it is done, with no key pressed, and an Esc there cancels it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RowPage_ASlowExport_ShowsItsPage_AndEscCancelsIt(bool escape)
    {
        long a = Seed("first");
        var input = new Fakes.ScriptedInput();   // waits for a key, where the test console's ends the read as an Esc does
        var (menu, pane) = PaneMenu(input);
        var lines = new Lines();
        _exportRuns = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        input.Push(Keys.Down, Keys.Down, Keys.Enter);   // export
        input.Push(Keys.Down, Keys.Down, Keys.Enter);   // PDF
        var page = menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None);
        for (int i = 0; i < 1000 && !_console.Output.Contains(SessionText.ExportingRow, StringComparison.Ordinal); i++)
        {
            await Task.Delay(5);
        }

        Assert.Contains(SessionText.ExportingRow, _console.Output);
        Assert.False(page.IsCompleted);
        if (escape)
        {
            input.Push(Keys.Escape);
        }
        else
        {
            _exportRuns.SetResult();
        }

        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await page.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal([(a, SessionExportFormat.Pdf)], _exported);
        Assert.Equal(escape, _exportCanceled);
        Assert.Equal([escape ? SessionText.ExportStoppedNotice(a) : SessionText.ExportedNotice(a, "x.html")], lines.Notices);   // Esc says so too (2026-12-25, the review's #5)
        pane.Dispose();
    }

    [Fact]
    public async Task RowPage_ExportEsc_WritesNothing_AndAnErrorIsSaid()
    {
        long a = Seed("first");
        var (menu, pane) = PaneMenu();
        var lines = new Lines();
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Escape);   // export, then Esc on the format page
        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));
        Assert.Empty(_exported);

        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Enter);    // export again, Markdown
        _exportError = "Could not write x.md: no";
        Assert.Equal(SessionsMenu.RowOutcome.Nothing, await menu.RowPageAsync(_store.Summary(a)!, current: false, lines, CancellationToken.None));

        Assert.Equal([(a, SessionExportFormat.Markdown)], _exported);
        Assert.Equal([_exportError], lines.Errors);
        pane.Dispose();
    }

    [Fact]
    public void Labels_ArePinned()
    {
        var summary = new SessionSummary(12, ManualTimeProvider.DefaultUtcNow, ManualTimeProvider.DefaultUtcNow, "x [y]", TitleSource.FirstLine, "llama", 12);

        Assert.Equal("💬 Sessions", SessionsMenu.Title);
        Assert.Equal(SettingsMenu.PickKeys, SessionsMenu.RowKeys);
        Assert.Equal("(💬 no sessions)", SessionsMenu.EmptyNotice);
        Assert.Equal("(💬 that is this conversation)", SessionsMenu.CurrentNotice);
        Assert.Equal(new[] { "restore", "rename", "export", "purge" }, SessionsMenu.RowWords);
        Assert.Equal(new[] { "Markdown", "HTML", "PDF", "DOCX" }, SessionsMenu.FormatWords);
        Assert.Equal(SessionsMenu.Title + " › #12 x [y]", SessionsMenu.RowTitle(summary));
        Assert.Equal("[#9A8BB8]#12  2026-09-11 14:05  12 turns[/]  x [[y]]", SessionsMenu.RowMarkup(summary, false, ManualTimeProvider.DefaultZone));
        Assert.Equal("[#9A8BB8]#12  2026-09-11 14:05  12 turns[/]  x [[y]]  [#9A8BB8]this conversation[/]", SessionsMenu.RowMarkup(summary, true, ManualTimeProvider.DefaultZone));
        // The widths pad the id and the count (the widest of the list), so a one-digit id and `1 turn` line up.
        var one = new SessionSummary(3, ManualTimeProvider.DefaultUtcNow, ManualTimeProvider.DefaultUtcNow, "one", TitleSource.FirstLine, "llama", 1);
        Assert.Equal((3, 8), SessionsMenu.Widths([summary, one]));
        Assert.Equal((0, 0), SessionsMenu.Widths([]));
        Assert.Equal("[#9A8BB8]#3   2026-09-11 14:05  1 turn  [/]  one", SessionsMenu.RowMarkup(one, false, ManualTimeProvider.DefaultZone, 3, 8));
        Assert.Equal("[#9A8BB8]#12  2026-09-11 14:05  12 turns[/]  x [[y]]", SessionsMenu.RowMarkup(summary, false, ManualTimeProvider.DefaultZone, 3, 8));
        Assert.Equal("restore  [#9A8BB8]load it into the transcript and go on from there[/]", SessionsMenu.RowPageRow("restore"));
        Assert.Equal("rename   [#9A8BB8]give it a new title[/]", SessionsMenu.RowPageRow("rename"));
        Assert.Equal("export   [#9A8BB8]write it to a file in the working folder: Markdown, HTML, PDF or Word[/]", SessionsMenu.RowPageRow("export"));
        Assert.Equal("Markdown [#9A8BB8]" + SessionText.ExportMarkdownNote + "[/]", SessionsMenu.FormatRow("Markdown"));
        Assert.Equal("HTML     [#9A8BB8]" + SessionText.ExportHtmlNote + "[/]", SessionsMenu.FormatRow("HTML"));
        Assert.Equal("DOCX     [#9A8BB8]" + SessionText.ExportDocxNote + "[/]", SessionsMenu.FormatRow("DOCX"));
        Assert.Equal("purge    [#9A8BB8]remove it and its turns for good[/]", SessionsMenu.RowPageRow("purge"));
        Assert.Equal("💬 Purge session #12 \"x [y]\" (12 turns)?", SessionsMenu.PurgePrompt(summary));
        Assert.Equal("(🗑️ purged session #12)", SessionsMenu.PurgedNotice(12));
        Assert.Equal("Could not purge session #12; it may be gone already", SessionsMenu.PurgeFailedError(12));
        Assert.Equal("(💬 renamed: New)", SessionsMenu.RenamedNotice("New"));
        Assert.Equal("Could not rename session #12; it may be gone already", SessionsMenu.RenameFailedError(12));
        Assert.Equal(ChatScreen.KeptNotice, SessionsMenu.KeptNotice);
        Assert.Equal(new[] { "1. #12 · 2026-09-11 14:05 · 12 turns · x [y] (this conversation)" }, SessionsMenu.ListLines([summary], 12, ManualTimeProvider.DefaultZone));
    }
}
