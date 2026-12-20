using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/commands</c>' pages driven through the pane (2026-12-08, the user's asks): view on a command's, a Shadowed file's and a Skipped file's page
/// (Rendered and Source in the info pane, the page again after it with the cursor on view), and each act's description beside its word.
/// </summary>
public sealed class CustomCommandsMenuPageTests : IDisposable
{
    private readonly TestConsole _console = new();
    private readonly ManualTimeProvider _time = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly AppSettings _settings;
    private readonly SpeechSession _speech;
    private readonly List<(string Label, IReadOnlyList<InfoTab> Tabs)> _viewed = [];

    public CustomCommandsMenuPageTests()
    {
        _console.Interactive();
        _console.Profile.Width = 100;
        _console.Profile.Height = 40;
        _settings = new AppSettings(_dir);
        _speech = new SpeechSession(_ => new FakeSynthesizer { Exists = false }, _ => new FakeAudioPlayback(), new ModelStore(Path.Combine(_dir, "models"), new HttpClient(new StubHttpMessageHandler())));
    }

    public void Dispose()
    {
        _speech.Dispose();
        _settings.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private CustomCommandRoots Roots => new(Path.Combine(_dir, "profile", "commands"), Path.Combine(_dir, "commands"));

    private string Put(CustomCommandScope scope, string fileName, string text)
    {
        string folder = scope == CustomCommandScope.Profile ? Roots.Profile : Roots.Global;
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, fileName);
        File.WriteAllText(path, text);
        return path;
    }

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    private (CustomCommandsMenu Menu, ScreenPane Pane) Menu()
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), _time) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var menuPane = new MenuPane(pane, keys);
        var settings = new SettingsMenu(new ConsoleWithInput(pane, keys), _settings, _ => null, new InputLine(pane, keys), new TranscriptRenderer(pane), _speech, menuPane, _ => null);
        var catalog = new CustomCommandCatalog(() => Roots, _time);
        var menu = new CustomCommandsMenu(catalog.Scan, () => Roots, _settings, new TranscriptRenderer(pane), menuPane, new InputLine(pane, keys), _ => { }, () => null, settings,
            view: (label, tabs, _) => { _viewed.Add((label, tabs)); return Task.CompletedTask; });
        pane.Show();
        return (menu, pane);
    }

    private static string Draw(IRenderable renderable)
    {
        var console = new TestConsole();
        console.Profile.Width = 100;
        console.Write(renderable);
        return console.Output;
    }

    private const string Review = "---\ndescription: Review a pull request\nargument-hint: [pr-number]\n---\n## Steps\n\nRead the **diff** first.\n";

    [Fact]
    public async Task ACommandsPage_ListsViewFirstAfterUse_AndShowsRenderedAndSource_ThenThePageAgainOnView()
    {
        Put(CustomCommandScope.Profile, "review.md", Review);
        var (menu, pane) = Menu();
        Push(Keys.Down, Keys.Enter,     // /review, past the gap and the Commands heading
            Keys.Down, Keys.Enter,      // view, past the rule under use
            Keys.Enter,                 // the page again, its cursor still on view: a second view
            Keys.Escape, Keys.Escape);

        Assert.Null(await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(2, _viewed.Count);
        var (label, tabs) = _viewed[0];
        Assert.Equal(CustomCommandText.ViewTitle("/review"), label);
        Assert.Equal("🪄 Commands › /review › view", label);
        Assert.Equal([SkillsText.RenderedTab, SkillsText.SourceTab], tabs.Select(t => t.Title));
        string rendered = Draw(tabs[0].Content());
        Assert.Contains("/review", rendered);
        Assert.Contains("Review a pull request", rendered);
        Assert.Contains("argument-hint: [pr-number]", rendered);
        Assert.Contains("Steps", rendered);
        Assert.DoesNotContain("**diff**", rendered);   // markdown drawn
        string source = Draw(tabs[1].Content());
        Assert.Contains("description: Review a pull request", source);
        Assert.Contains("Read the **diff** first.", source);   // the exact text
        Assert.Contains("view".PadRight(CustomCommandText.WordColumn) + "read it rendered or as source", MenuLayout.Rows(_console.Output));
        Assert.True(MenuLayout.Rows(_console.Output).IndexOf("use".PadRight(CustomCommandText.WordColumn) + "put it on the input line to send", StringComparison.Ordinal)
            < MenuLayout.Rows(_console.Output).IndexOf("view".PadRight(CustomCommandText.WordColumn) + "read it rendered or as source", StringComparison.Ordinal));
        Assert.True(MenuLayout.Rows(_console.Output).IndexOf("view".PadRight(CustomCommandText.WordColumn) + "read", StringComparison.Ordinal) < MenuLayout.Rows(_console.Output).IndexOf("move".PadRight(CustomCommandText.WordColumn) + "send it", StringComparison.Ordinal));
        pane.Dispose();
    }

    [Fact]
    public async Task AShadowedFilesPage_ListsViewFirst()
    {
        Put(CustomCommandScope.Profile, "review.md", "Mine.");
        Put(CustomCommandScope.Global, "review.md", "The home's review.");
        var (menu, pane) = Menu();
        Push(Keys.Down, Keys.Down, Keys.Enter,   // the Shadowed row, past /review, the gap and the heading
            Keys.Enter,                          // view, first
            Keys.Enter,                          // again: the page came back on view
            Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(2, _viewed.Count);
        Assert.Contains("The home's review.", Draw(_viewed[0].Tabs[^1].Content()));
        Assert.Contains("▸ " + "view".PadRight(CustomCommandText.WordColumn) + "read it rendered or as source", MenuLayout.Rows(_console.Output));
        Assert.Contains("move".PadRight(CustomCommandText.WordColumn) + CustomCommandText.MoveToProfileDoes, MenuLayout.Rows(_console.Output));   // to another profile only
        pane.Dispose();
    }

    [Fact]
    public async Task ASkippedFilesPage_ListsViewFirst_AndAFileOver64KB_GetsTheNote()
    {
        Put(CustomCommandScope.Profile, "huge.md", new string('x', CustomCommandFile.MaxBytes + 1));
        var (menu, pane) = Menu();
        Push(Keys.Down, Keys.Enter,   // the Skipped row: no Commands heading, so the gap and the Skipped heading are skipped
            Keys.Enter,               // view, first
            Keys.Enter,
            Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(2, _viewed.Count);
        var tab = Assert.Single(_viewed[0].Tabs);
        Assert.Contains(CustomCommandText.ViewUnreadableText, Draw(tab.Content()));
        Assert.Contains("▸ " + "view".PadRight(CustomCommandText.WordColumn) + "read it rendered or as source", MenuLayout.Rows(_console.Output));
        Assert.Contains("edit".PadRight(CustomCommandText.WordColumn) + "open its .md file in your editor", MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public void AnUnclosedFrontMatter_IsRenderedWithItsWarningOnTop_AndItsSource()
    {
        string text = "---\ndescription: never closed\nSay hello.\n";
        var tabs = CustomCommandsMenu.ViewTabs("label", "/open", text);

        Assert.Equal([SkillsText.RenderedTab, SkillsText.SourceTab], tabs.Select(t => t.Title));
        string rendered = Draw(tabs[0].Content());
        Assert.StartsWith(CustomCommandText.UnclosedFrontmatterWarning, rendered.TrimStart());
        Assert.Contains("Say hello.", rendered);
        Assert.Contains("---\ndescription: never closed\nSay hello.", Draw(tabs[1].Content()).Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadForView_ReadsTheFile_AndRefusesOneOver64KB_OrGone()
    {
        string small = Put(CustomCommandScope.Profile, "small.md", "Hello.");
        string big = Put(CustomCommandScope.Profile, "big.md", new string('x', CustomCommandFile.MaxBytes + 1));

        Assert.Equal("Hello.", CustomCommandsMenu.ReadForView(small));
        Assert.Null(CustomCommandsMenu.ReadForView(big));
        Assert.Null(CustomCommandsMenu.ReadForView(Path.Combine(_dir, "gone.md")));
        Assert.Equal(["label"], CustomCommandsMenu.ViewTabs("label", "/gone", null).Select(t => t.Title));
    }

    /// <summary>Each act's row: the word padded to eighteen, what it does dim (2026-12-08, the user's ask). Pinned.</summary>
    [Fact]
    public void TheCommandPagesRows_SayWhatEachActDoes()
    {
        var groups = CustomCommandsMenu.CommandActs(Roots, bin: true, view: true, skills: true, prompts: true, hint: "<\"subject\"> [\"style\"]");
        Assert.Equal(
            [["use"], ["view", "move", "copy", "rename", "edit", "arguments"], ["convert to skill", "clone as skill", "clone as prompt"], ["delete"]],
            groups.Select(g => g.Select(a => a.Word).ToList()).ToList());
        var does = groups.SelectMany(g => g).ToDictionary(a => a.Word, a => a.Does);
        Assert.Equal("put it on the input line to send", does["use"]);
        Assert.Equal("read it rendered or as source", does["view"]);
        Assert.Equal("send it to the global commands or another profile's", does["move"]);
        Assert.Equal("copy it into another profile's commands", does["copy"]);
        Assert.Equal("give it a new name (a-z, 0-9, _ and -)", does["rename"]);
        Assert.Equal("open its .md file in your editor", does["edit"]);
        Assert.Equal("<\"subject\"> [\"style\"]: set them and their order", does["arguments"]);   // 2026-12-12: the command's usage
        Assert.Equal("make it a skill; the command goes to the " + FileText.RecycleBinName, does["convert to skill"]);
        Assert.Equal("clone it as a skill; the command stays", does["clone as skill"]);
        Assert.Equal("add its text to /prompts; the command stays", does["clone as prompt"]);
        Assert.Equal("send its file to the " + FileText.RecycleBinName, does["delete"]);
        Assert.Equal("use".PadRight(CustomCommandText.WordColumn) + "[#9A8BB8]put it on the input line to send[/]", CustomCommandsMenu.PageRow("use", does["use"]));
        Assert.Equal("convert to skill".PadRight(CustomCommandText.WordColumn) + "[#9A8BB8]make it a skill; the command goes to the " + FileText.RecycleBinName + "[/]", CustomCommandsMenu.PageRow("convert to skill", does["convert to skill"]));
        Assert.Equal(CustomCommandText.WordColumn, "convert to skill".Length + 2);   // the longest word plus two

        var noBin = CustomCommandsMenu.CommandActs(Roots, bin: false, view: false, skills: true, prompts: false, hint: null).SelectMany(g => g).ToDictionary(a => a.Word, a => a.Does);
        Assert.Equal("none yet: name what it takes", noBin["arguments"]);
        Assert.Equal("make it a skill; the command is deleted", noBin["convert to skill"]);
        Assert.Equal("delete its file for good", noBin["delete"]);
        Assert.False(noBin.ContainsKey("view"));   // no row without the seam
        Assert.False(noBin.ContainsKey("clone as prompt"));
    }

    // ── The argument editor (2026-12-12, the user's ask) ───────────────────

    private void Type(string text)
    {
        foreach (char c in text)
        {
            Push(Keys.Char(c));
        }

        Push(Keys.Enter);
    }

    // From the list: /review's page, then its arguments row (view, move, copy, rename, edit, arguments).
    private void OpenArguments() => Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);

    /// <summary>
    /// Add, mark, move, remove and save: both keys written to match, the body untouched, the file still there (the arguments word never reaches
    /// the page's delete arm), and the page again with the new usage on its row.
    /// </summary>
    [Fact]
    public async Task TheArgumentEditor_Adds_Marks_Moves_Removes_AndSavesBothKeys()
    {
        string path = Put(CustomCommandScope.Profile, "review.md", "---\ndescription: Review a pull request\n---\nReview $subject in $style.\n");
        var (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Char('a'));
        Type("style");
        Push(Keys.Char('t'));                          // style numeric: t steps open → numeric (2026-12-13)
        Push(Keys.Char('a'));
        Type("subject");                               // after style
        Push(Keys.Char(' '), Keys.Char('q'), Keys.Char('q'));   // subject required (Space), then numeric and quoted on q, t's second key
        Push(Keys.Shift(ConsoleKey.UpArrow));          // subject first
        Push(Keys.Char('a'));
        Type("extra");
        Push(Keys.Char('t'), Keys.Char('t'), Keys.Char('t'));   // round to open
        Push(Keys.Char('d'));                          // and gone again
        Push(Keys.Char('s'));                          // saved: the page again, on arguments
        Push(Keys.Escape, Keys.Escape);

        Assert.Null(await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("---\ndescription: Review a pull request\nargument-hint: <\"subject\"> [#style]\narguments: [subject, style]\n---\nReview $subject in $style.\n", File.ReadAllText(path));
        Assert.Contains(CustomCommandText.ArgumentsSavedNotice("/review", "<\"subject\"> [#style]"), MenuLayout.Rows(_console.Output));
        Assert.Contains("arguments".PadRight(CustomCommandText.WordColumn) + "<\"subject\"> [#style]: set them and their order", MenuLayout.Rows(_console.Output));
        Assert.Contains(CustomCommandText.NumericBand("/review"), MenuLayout.Rows(_console.Output));
        Assert.Contains(TabStrips.Row("", CustomCommandText.RequiredButton, CustomCommandText.TypeButton) + "│ ", MenuLayout.Rows(_console.Output));   // ✱ required · ◈ type
        Assert.Contains("$subject gets the 1st word typed · used 1× in the body", MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    /// <summary>
    /// Removing every argument, then s, saves none (2026-12-13, review #22: the no-arguments guard ate the save); an <c>arguments: []</c> file
    /// opens on the no-arguments row, never a ⚠ row (review #13).
    /// </summary>
    [Fact]
    public async Task TheArgumentEditor_RemovingEveryArgument_ThenS_SavesNone()
    {
        string path = Put(CustomCommandScope.Profile, "review.md", "---\ndescription: R\nargument-hint: [style]\narguments: [style]\n---\nUse it.\n");
        var (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Char('d'));
        Push(Keys.Char('s'));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string text = File.ReadAllText(path);
        Assert.DoesNotContain("arguments:", text);
        Assert.DoesNotContain("argument-hint:", text);
        Assert.EndsWith("Use it.\n", text);
        Assert.Contains(CustomCommandText.ArgumentsSavedNotice("/review", null), MenuLayout.Rows(_console.Output));
        pane.Dispose();

        string empty = Put(CustomCommandScope.Profile, "review.md", "---\ndescription: R\narguments: []\n---\nUse it.\n");
        (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Escape, Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Contains(CustomCommandText.NoArgumentsRow("/review")[..20], MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(CustomCommandText.NotANameRow, MenuLayout.Rows(_console.Output));
        Assert.Equal("---\ndescription: R\narguments: []\n---\nUse it.\n", File.ReadAllText(empty));
        pane.Dispose();
    }

    /// <summary>Esc with changes asks the app's question: Esc there keeps editing, Discard leaves the file as it was.</summary>
    [Fact]
    public async Task TheArgumentEditor_EscWithChanges_Asks_KeepEditingThenDiscard()
    {
        const string Text = "---\ndescription: Review\n---\nBody\n";
        string path = Put(CustomCommandScope.Profile, "review.md", Text);
        var (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Char('a'));
        Type("x");
        Push(Keys.Escape, Keys.Escape);                        // the question, then Keep editing
        Push(Keys.Escape, Keys.Down, Keys.Down, Keys.Enter);   // the question again: Discard
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(Text, File.ReadAllText(path));
        Assert.Contains(SettingsMenu.LeaveQuestion("/review arguments"), MenuLayout.Rows(_console.Output));
        Assert.Contains(CustomCommandText.ArgumentsTitle("/review", unsaved: true), MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    /// <summary>
    /// A name the app can't use blocks a save until it is renamed or removed; a hint that didn't match shows as the one Save replaces.
    /// </summary>
    [Fact]
    public async Task TheArgumentEditor_ABadName_BlocksTheSave_AndAMismatchedHint_IsReplaced()
    {
        string path = Put(CustomCommandScope.Profile, "review.md", "---\ndescription: R\nargument-hint: free words\narguments: [file-name, style]\n---\nUse $style.\n");
        var (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Char('s'));                          // refused: file-name first
        Push(Keys.Char('d'));                          // file-name removed
        Push(Keys.Char('s'));
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(CustomCommandText.ArgumentsSaveBlocked("file-name"), MenuLayout.Rows(_console.Output));
        Assert.Contains(CustomCommandText.NotANameRow, MenuLayout.Rows(_console.Output));
        Assert.Contains(CustomCommandText.ArgumentsHintMismatch("free words"), MenuLayout.Rows(_console.Output));
        Assert.Equal("---\ndescription: R\nargument-hint: [style]\narguments: [style]\n---\nUse $style.\n", File.ReadAllText(path));
        pane.Dispose();
    }

    /// <summary>Under a reply the editor works as the page's other acts do: no turn reads the file.</summary>
    [Fact]
    public async Task TheArgumentEditor_WorksUnderAReply()
    {
        string path = Put(CustomCommandScope.Profile, "review.md", "Review it.\n");
        var (menu, pane) = Menu();
        OpenArguments();
        Push(Keys.Char('a'));
        Type("pr");
        Push(Keys.Char('s'), Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None, ReplyRun.Of(true));

        Assert.Equal("---\nargument-hint: [pr]\narguments: [pr]\n---\nReview it.\n", File.ReadAllText(path));
        pane.Dispose();
    }

    /// <summary>A Shadowed file's page has the arguments row after edit, and a save there returns to the list.</summary>
    [Fact]
    public async Task AShadowedFilesPage_OffersArguments_ASaveReturnsToTheList()
    {
        Put(CustomCommandScope.Profile, "review.md", "Mine.");
        string shadowed = Put(CustomCommandScope.Global, "review.md", "The home's review.\n");
        var (menu, pane) = Menu();
        Push(Keys.Down, Keys.Down, Keys.Enter,   // the Shadowed row
            Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // view, move, rename, edit, arguments
        Push(Keys.Char('a'));
        Type("pr");
        Push(Keys.Char('s'), Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("---\nargument-hint: [pr]\narguments: [pr]\n---\nThe home's review.\n", File.ReadAllText(shadowed));
        pane.Dispose();
    }

    [Fact]
    public void TheMoveRow_SaysAnotherProfiles_WhenNoOtherScopeIsOffered()
    {
        Assert.Equal(CustomCommandText.MoveDoes, CustomCommandsMenu.MoveDoes(Roots, otherScope: true));
        Assert.Equal("send it to another profile's commands", CustomCommandsMenu.MoveDoes(Roots with { GlobalOn = false }, otherScope: true));   // Global commands off
        Assert.Equal(CustomCommandText.MoveToProfileDoes, CustomCommandsMenu.MoveDoes(new CustomCommandRoots(Roots.Profile, Roots.Profile), otherScope: true));   // one folder for both
        Assert.Equal(CustomCommandText.MoveToProfileDoes, CustomCommandsMenu.MoveDoes(Roots, otherScope: false));   // a Shadowed page's move
    }
}
