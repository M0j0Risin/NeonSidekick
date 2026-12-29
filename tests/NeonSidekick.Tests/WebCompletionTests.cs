using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The completion lists' router shared by the PC's line and the Web UI's dropdown (later on 2026-10-14), and the dropdown's snapshot: what the page
/// may run alone offered, the connections' notes as the setting says, the inserts, the caps.
/// </summary>
public sealed class WebCompletionTests
{
    private static readonly CompletionLists All = new(true, true, true, true, true, true, true, true);

    private static readonly WebCommandSettings On = new(Commands: true, FileTools: true, ObsidianTools: false);

    private static CompletionSources Sources(Func<string, string, ArgumentList>? arguments = null, Func<string, MentionResult>? mentions = null) => new(
        () => SlashCommands.Completions,
        arguments ?? ((_, _) => ArgumentList.None),
        () => [new("summarize", "sums things up")],
        () => [new("web_search", "searches")],
        () => [new("prod", "sql · server=db01")],
        () => [new("pony", "text to image")],
        () => [new("nas", "\\\\nas\\share")],
        mentions ?? (_ => new MentionResult(FileOutcome.Ok, ["docs/", "notes.md"], false)));

    [Theory]
    [InlineData("/tr", 3, CompletionKind.Command, 0, 3, "/tr", '\0')]
    [InlineData("/tree sr", 8, CompletionKind.Argument, 6, 8, "sr", '\0')]
    [InlineData("see @no", 7, CompletionKind.Mention, 4, 7, "no", '@')]
    [InlineData("use #sum", 8, CompletionKind.Mention, 4, 8, "sum", '#')]
    [InlineData("ask %pr", 7, CompletionKind.Mention, 4, 7, "pr", '%')]
    [InlineData("/loop 5m append to @no", 22, CompletionKind.Mention, 19, 22, "no", '@')]
    public void Route_FindsWhatTheWordUnderTheCursorIs(string text, int cursor, CompletionKind kind, int start, int end, string query, char trigger)
    {
        var route = CompletionQuery.Route(text, cursor, All, typed => typed.Split(' ')[0] == "/tree");   // the line up to the cursor (2026-12-14)

        Assert.NotNull(route);
        Assert.Equal((kind, start, end, query, trigger), (route.Kind, route.Start, route.End, route.Query, route.Trigger));
    }

    [Fact]
    public void Route_IsNothing_ForAPlainWord_OrAListSwitchedOff()
    {
        Assert.Null(CompletionQuery.Route("hello there", 5, All, null));
        Assert.Null(CompletionQuery.Route("see @no", 7, All with { At = false }, null));
        Assert.Null(CompletionQuery.Route("/tr", 3, All with { Commands = false }, null));
    }

    [Fact]
    public void Fetch_NarrowsTheWords_AndAnswersPaths()
    {
        var commands = CompletionQuery.Fetch(new CompletionRoute(CompletionKind.Command, 0, 3, "/tr"), Sources())!;
        var paths = CompletionQuery.Fetch(new CompletionRoute(CompletionKind.Mention, 4, 7, "no", Trigger: '@'), Sources())!;

        Assert.Contains("/tree", commands.Matches);
        Assert.True(commands.IsWordList);
        Assert.False(paths.IsWordList);
        Assert.Equal("@", paths.Prefix);
        Assert.Null(CompletionQuery.Fetch(new CompletionRoute(CompletionKind.Mention, 4, 7, "zz", Trigger: '#'), Sources()));
    }

    private static WebCompletionSnapshot Snapshot(WebCommandSettings? settings = null, bool details = true, Func<string, string, ArgumentList>? arguments = null, bool remains = false) =>
        new(Sources(arguments), All, typed => typed.Split(' ')[0] == "/tree", remains, settings ?? On, details);

    [Fact]
    public void TheDropdown_OffersOnlyTheCommandsThePageMayRun()
    {
        var answer = Snapshot().Complete("/", 1, 7);

        var texts = answer.Items.Select(i => i.Text).ToList();
        Assert.Equal(7, answer.Seq);
        Assert.Contains("/tree", texts);
        Assert.Contains("/model", texts);
        Assert.DoesNotContain("/settings", texts);
        Assert.DoesNotContain("/exit", texts);
        Assert.DoesNotContain("/webui", texts);
        Assert.Equal("/tree ", answer.Items.First(i => i.Text == "/tree").Insert);
        Assert.Equal((0, 1), (answer.Start, answer.End));
    }

    [Fact]
    public void WithCommandsOff_TheDropdownOffersTheMentionsAlone()
    {
        var off = Snapshot(On with { Commands = false });

        Assert.Empty(off.Complete("/", 1, 1).Items);
        Assert.Empty(off.Complete("/browser s", 10, 1).Items);
        Assert.Equal(["#summarize "], off.Complete("use #su", 7, 1).Items.Select(i => i.Insert));
    }

    [Fact]
    public void AnArgument_IsOffered_WhenItsFormRunsFromThePage_OrDoesWithMoreWords()
    {
        var snapshot = Snapshot(arguments: (command, _) => command switch
        {
            "/browser" => new ArgumentList([new("save", "save"), new("list", "the list"), new("unsave", "take one off"), new("clear", "clear")]),
            "/shopping" => new ArgumentList([new("add", "add items"), new("clear", "remove the ticked")]),
            "/memory" => new ArgumentList([new("read-write", "rw"), new("read-only", "ro"), new("off", "off"), new(ChatScreen.MemoryRememberWord, ChatScreen.MemoryRememberNote), new("forget", "f"), new("edit", "e")]),
            _ => ArgumentList.None,
        });

        Assert.Equal(["save", "unsave"], snapshot.Complete("/browser ", 9, 1).Items.Select(i => i.Text));
        Assert.Equal(["add", "clear"], snapshot.Complete("/shopping ", 10, 1).Items.Select(i => i.Text));
        Assert.Empty(snapshot.Complete("/settings ", 10, 1).Items);   // a command the page may not run lists no words
        // /memory (2026-11-20): the modes and remember (/remember folded in), never forget or edit (a pane at the PC).
        Assert.Equal(["read-write", "read-only", "off", "remember"], snapshot.Complete("/memory ", 8, 1).Items.Select(i => i.Text));
        Assert.DoesNotContain("/remember", snapshot.Complete("/rem", 4, 1).Items.Select(i => i.Text));
    }

    /// <summary>
    /// The commands under another's word (2026-12-14, the user's asks): an argument is judged on the whole line, so <c>/code</c> is offered for its
    /// audit and init though the bare word and a path are the PC's, <c>/comfy</c> offers imagine, and <c>/clear</c> offers history but not pictures.
    /// </summary>
    [Fact]
    public void TheCommandsUnderAnotherWord_AreJudgedAsThemselves()
    {
        var snapshot = Snapshot(arguments: (command, _) => command switch
        {
            "/code" => new ArgumentList([new("audit", "audit"), new("init", "init"), new("docs/", "a folder")]),
            "/comfy" => new ArgumentList([new("imagine", "make a picture"), new("doctor", "check"), new("edit", "an editor")]),
            "/clear" => new ArgumentList([new("history", "the Up list"), new("pictures", "the folders")]),
            _ => ArgumentList.None,
        });

        var commands = snapshot.Complete("/co", 3, 1).Items.Select(i => i.Text).ToList();
        Assert.Contains("/code", commands);
        Assert.Contains("/comfy", commands);
        Assert.DoesNotContain("/code-audit", commands);
        Assert.Equal(["audit", "init"], snapshot.Complete("/code ", 6, 1).Items.Select(i => i.Text));
        Assert.Equal(["imagine", "doctor"], snapshot.Complete("/comfy ", 7, 1).Items.Select(i => i.Text));
        Assert.Equal(["history"], snapshot.Complete("/clear ", 7, 1).Items.Select(i => i.Text));
    }

    /// <summary>
    /// A mention in <c>/code audit …</c> or <c>/code init …</c> completes (2026-12-14, review #3 of the series over 906496a9^..ce6dae73): the
    /// path-argument check judged <c>/code</c>'s word alone, which takes a path, so the <c>@</c> and <c>#</c> went to its argument list.
    /// <c>/code</c>'s own path stays its argument.
    /// </summary>
    [Theory]
    [InlineData("/code audit -- check @src/Pa", CompletionKind.Mention, '@')]
    [InlineData("/code init #sk", CompletionKind.Mention, '#')]
    [InlineData("/code @x", CompletionKind.Argument, '\0')]
    public void Route_InACodeSubCommand_CompletesTheMention(string text, CompletionKind kind, char trigger)
    {
        var route = CompletionQuery.Route(text, text.Length, All, ChatScreen.TakesPathArgument);

        Assert.NotNull(route);
        Assert.Equal((kind, trigger), (route.Kind, route.Trigger));
    }

    /// <summary>The page's dropdown follows: <c>/code audit … @do</c> offers the paths, <c>/code @do</c> only <c>/code</c>'s own list (2026-12-14, review #3).</summary>
    [Fact]
    public void TheDropdown_InACodeSubCommand_OffersTheMention()
    {
        var snapshot = new WebCompletionSnapshot(Sources(), All, ChatScreen.TakesPathArgument, false, On, true);

        Assert.Equal(["docs/", "notes.md"], snapshot.Complete("/code audit -- check @do", 24, 1).Items.Select(i => i.Text));
        Assert.Empty(snapshot.Complete("/code @do", 9, 1).Items);
    }

    /// <summary><c>/botchat</c> from the page (2026-11-12): offered, its profiles and switches too; <c>/midi</c>, the PC's device, is not.</summary>
    [Fact]
    public void BotChat_IsOffered_WithItsProfiles_AndMidiIsNot()
    {
        var snapshot = Snapshot(arguments: (command, _) => command == "/botchat"
            ? new ArgumentList([new("ada", "a profile"), new("--resume", "carry on"), new("--kill", "stop the extra servers")])
            : ArgumentList.None);

        var commands = snapshot.Complete("/", 1, 1).Items.Select(i => i.Text).ToList();
        Assert.Contains("/botchat", commands);
        Assert.DoesNotContain("/midi", commands);
        Assert.Equal(["ada", "--resume", "--kill"], snapshot.Complete("/botchat ", 9, 1).Items.Select(i => i.Text));   // every form runs from the page
    }

    [Fact]
    public void TheConnectionsNotes_FollowTheSetting()
    {
        Assert.Equal("sql · server=db01", Snapshot().Complete("ask %p", 6, 1).Items.Single().Note);
        Assert.Null(Snapshot(details: false).Complete("ask %p", 6, 1).Items.Single().Note);
        Assert.Null(Snapshot(details: false).Complete("on ^n", 5, 1).Items.Single().Note);   // a share's path; * until 2026-12-29
        Assert.Equal("\\\\nas\\share", Snapshot().Complete("on ^n", 5, 1).Items.Single().Note);
        Assert.Equal("text to image", Snapshot(details: false).Complete("with *p", 7, 1).Items.Single().Note);   // a workflow's note is no connection detail
        Assert.Equal("sums things up", Snapshot(details: false).Complete("use #s", 6, 1).Items.Single().Note);
    }

    [Theory]
    [InlineData(false, "@docs/ ")]
    [InlineData(true, "@docs/")]
    public void AFolderPick_StaysOpen_UnderTheRemainMode(bool remains, string insert)
    {
        var items = Snapshot(remains: remains).Complete("see @do", 7, 1).Items;

        Assert.Equal(insert, items.First(i => i.Text == "docs/").Insert);
        Assert.Equal("@notes.md ", items.First(i => i.Text == "notes.md").Insert);
    }

    /// <summary>A path with a blank goes back in quotes (2026-12-29), and a folder picked under remain lists again from inside them.</summary>
    [Fact]
    public void APathWithABlank_IsInsertedInQuotes()
    {
        var asked = new List<string>();
        var snapshot = new WebCompletionSnapshot(Sources(mentions: q => { asked.Add(q); return new MentionResult(FileOutcome.Ok, ["my docs/", "my notes.txt"], false); }), All, null, true, On, true);

        var items = snapshot.Complete("see @my", 7, 1).Items;
        var again = snapshot.Complete("see @\"my docs/\"", 15, 1);

        Assert.Equal(["@\"my docs/\"", "@\"my notes.txt\" "], items.Select(i => i.Insert));
        Assert.Equal((4, 15), (again.Start, again.End));
        Assert.Equal(["my", "my docs/"], asked);
    }

    [Fact]
    public void TheCaps_CutTheText_AndTheRows()
    {
        Assert.True(Snapshot().Complete(new string('a', WebCompletionSnapshot.MaxText + 1), 5, 1).Truncated);
        var many = new WebCompletionSnapshot(Sources(mentions: _ => new MentionResult(FileOutcome.Ok, [.. Enumerable.Range(0, 500).Select(i => "f" + i)], false)), All, null, false, On, true);

        var answer = many.Complete("@f", 2, 1);

        Assert.Equal(WebCompletionSnapshot.MaxItems, answer.Items.Count);
        Assert.True(answer.Truncated);
    }

    [Fact]
    public void TheSession_AnswersFromItsSnapshot_AndQuietlyWhenAListFails()
    {
        using var session = new WebUiSession(() => new WebState("p", "", "", "m", false, false, false, "", [], null, "1"), _ => WebReply.Ok, () => null, () => { });

        Assert.Empty(session.Complete(new WebCompleteRequest { Text = "/", Cursor = 1, Seq = 3 }).Items);   // no snapshot yet
        session.Completions = Snapshot();
        Assert.NotEmpty(session.Complete(new WebCompleteRequest { Text = "/", Cursor = 1, Seq = 4 }).Items);
        session.Completions = new WebCompletionSnapshot(Sources(mentions: _ => throw new IOException("gone")), All, null, false, On, true);
        var failed = session.Complete(new WebCompleteRequest { Text = "@x", Cursor = 2, Seq = 5 });
        Assert.Equal((5L, 0), (failed.Seq, failed.Items.Count));
    }
}
