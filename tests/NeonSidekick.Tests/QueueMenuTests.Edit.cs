using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>The <c>/queue</c> pane's edit and moves (2027-01-01, the user's asks).</summary>
public partial class QueueMenuTests
{
    private static readonly ConsoleKeyInfo MoveDown = new('\0', ConsoleKey.DownArrow, shift: true, alt: false, control: false);
    private static readonly ConsoleKeyInfo MoveUp = new('\0', ConsoleKey.UpArrow, shift: true, alt: false, control: false);
    private static readonly ConsoleKeyInfo MoveFirst = new('\0', ConsoleKey.Home, shift: true, alt: false, control: false);
    private static readonly ConsoleKeyInfo MoveLast = new('\0', ConsoleKey.End, shift: true, alt: false, control: false);
    private static readonly ConsoleKeyInfo NewLine = new('\n', ConsoleKey.Enter, shift: false, alt: false, control: true);

    /// <summary>The menu with an input row, a line that starts with a slash reading as a command.</summary>
    private (QueueMenu Menu, ScreenPane Pane, ScriptedInput Input, InputLine Line) EditMenu(Func<byte[]?>? clipboardImage = null)
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var line = new InputLine(pane, keys, clipboardImage: clipboardImage);
        var menu = new QueueMenu(_queue, new TranscriptRenderer(pane), new MenuPane(pane, keys), input: line, isCommand: l => l.CommandText?.StartsWith('/') == true);
        pane.Show();
        return (menu, pane, input, line);
    }

    private static ConsoleKeyInfo[] Typed(string text) => [.. text.Select(Keys.Char)];

    private SubmittedLine Queued(int at) => _queue.Snapshot()[at].Line;

    private void Enqueue(SubmittedLine line) => _queue.Enqueue(new QueuedMessage(line.Label.Trim(), line));

    [Fact]
    public async Task Edit_SavesTheMessageInItsPlace_UnderItsNumber()
    {
        Seed("one", "two", "three");
        long id = _queue.Snapshot()[1].Id;
        var (menu, pane, input, _) = EditMenu();
        input.Push(Keys.Down, Keys.Char('e')).Push(Typed(" more")).Push(Keys.Enter, Keys.Escape);

        Assert.Null(await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(["one", "two more", "three"], Labels());
        Assert.Equal("two more", Queued(1).Text);
        Assert.Equal("two more", Queued(1).Draft);
        Assert.False(Queued(1).AsText);
        Assert.Equal(id, _queue.Snapshot()[1].Id);
        string rows = MenuLayout.Rows(_console.Output);
        Assert.Contains(QueueMenu.EditKeys, rows);
        Assert.Contains("\n▸ " + Row(1, "two more") + "\n", rows);   // the cursor still on it
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task Edit_LeftWithEsc_OrEmptied_ChangesNothing()
    {
        Seed("one");
        var (menu, pane, input, _) = EditMenu();
        input.Push(Keys.Char('e')).Push(Typed(" more")).Push(Keys.Escape);
        input.Push(Keys.Char('e'), Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Enter, Keys.Escape, Keys.Escape);   // Enter on the empty row does nothing

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["one"], Labels());
        Assert.Equal("one", Queued(0).Text);
        pane.Dispose();
    }

    [Fact]
    public async Task Edit_TakesSeveralLines()
    {
        Seed("one");
        var (menu, pane, input, _) = EditMenu();
        input.Push(Keys.Char('e'), NewLine).Push(Typed("two")).Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("one\ntwo", Queued(0).Text);
        Assert.Equal(["one two"], Labels());
        pane.Dispose();
    }

    [Fact]
    public async Task Edit_KeepsAPasteAndAPicture_AndADeletedLabelTakesItsOwnOut()
    {
        var (menu, pane, input, line) = EditMenu();
        var picture = new ImageAttachment("a.png", [1, 2, 3], ImageFile.Png, 1, 1);
        string paste = line.Pastes.Add("row 1\nrow 2\nrow 3\nrow 4\nrow 5").ToString();
        string image = line.Pastes.AddImage(picture).ToString();
        Enqueue(line.Line("see " + paste + " " + image));
        Enqueue(line.Line(paste + " " + image));
        // The first gets a word behind both; the second loses the picture, one Backspace for its label.
        input.Push(Keys.Char('e')).Push(Typed(" ok")).Push(Keys.Enter, Keys.Down, Keys.Char('e'), Keys.Backspace, Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("see row 1\nrow 2\nrow 3\nrow 4\nrow 5 [Image #1] ok", Queued(0).Text);
        Assert.Same(picture, Assert.Single(Queued(0).Images));
        Assert.Equal("see [📋 #1 +5 lines] [🖼️ #1] ok", Labels().First());
        Assert.Equal("row 1\nrow 2\nrow 3\nrow 4\nrow 5", Queued(1).Text);
        Assert.Empty(Queued(1).Images);
        pane.Dispose();
    }

    [Fact]
    public async Task Edit_TakesAPicturePastedIn_ButNotIntoAPhoneMessage()
    {
        Seed("look");
        Enqueue(new SubmittedLine("and this", "and this", [], "and this") { FromWeb = true });
        var (menu, pane, input, _) = EditMenu(clipboardImage: () => SmokeChecks.SolidBmp(4, 4));
        var paste = Keys.Ctrl(ConsoleKey.V);
        input.Push(Keys.Char('e'), paste, Keys.Enter, Keys.Down, Keys.Char('e'), paste).Push(Typed("!")).Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Single(Queued(0).Images);
        Assert.Equal("look[Image #1]", Queued(0).Text);
        Assert.Empty(Queued(1).Images);
        Assert.Equal("and this!", Queued(1).Text);
        Assert.Contains(QueueMenu.NoAttachments, MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    /// <summary>A phone message keeps its page and its attachments, and the labels ahead of its words, a saved path among them.</summary>
    [Fact]
    public async Task Edit_APhoneMessage_KeepsItsPageAndItsAttachments()
    {
        var picture = new ImageAttachment("a.png", [1, 2, 3], ImageFile.Png, 1, 1);
        var held = new WebHeldAttachment[1];
        Enqueue(new SubmittedLine("what is this", "[Image #1, saved as C:\\p\\a.png] what is this", [picture], "[🖼️ #1] what is this")
        {
            FromWeb = true,
            WebPage = "page",
            Shown = "[🖼️ #1] what is this",
            WebAttachments = held,
            WebEpoch = 3,
        });
        var (menu, pane, input, _) = EditMenu();
        input.Push(Keys.Char('e')).Push(Typed(" bird")).Push(NewLine).Push(Typed("?")).Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        var line = Queued(0);
        Assert.Equal("what is this bird\n?", line.Draft);
        Assert.Equal("[Image #1, saved as C:\\p\\a.png] what is this bird\n?", line.Text);
        Assert.Equal("[🖼️ #1] what is this bird\n?", line.Shown);
        Assert.Equal("[🖼️ #1] what is this bird ?", line.Label);
        Assert.Same(picture, Assert.Single(line.Images));
        Assert.Same(held, line.WebAttachments);
        Assert.Equal(("page", 3L, true), (line.WebPage, line.WebEpoch, line.FromWeb));
        pane.Dispose();
    }

    [Theory]
    [InlineData("[Image #1]", "[🖼️ #1]")]   // pictures sent without a word
    [InlineData("", null)]
    public void WithTyped_PutsTheWordsBehindTheLabels(string labels, string? shown)
    {
        var line = new SubmittedLine("", labels, [], shown ?? "") { FromWeb = true, Shown = shown };

        var typed = line.WithTyped("hi ");

        Assert.Equal(labels.Length == 0 ? "hi" : labels + " hi", typed.Text);
        Assert.Equal(shown is null ? null : shown + " hi", typed.Shown);
        Assert.Equal("hi ", typed.Draft);
    }

    /// <summary>A message edited to read as a command is sent as text; a command that waits stays one, and is a message once its words are.</summary>
    [Fact]
    public async Task Edit_AMessageStaysAMessage_AndACommandStaysACommand()
    {
        Seed("x", "/model a");
        var (menu, pane, input, _) = EditMenu();
        input.Push(Keys.Char('e'), Keys.Backspace).Push(Typed("/clear")).Push(Keys.Enter, Keys.Down, Keys.Char('e')).Push(Typed("b")).Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(("/clear", true), (Queued(0).Text, Queued(0).AsText));
        Assert.Equal(("/model ab", false), (Queued(1).Text, Queued(1).AsText));
        pane.Dispose();
    }

    /// <summary>One taken while it was edited: said, the typed text kept for ↑; the last one's pane closes and says it on the transcript.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Edit_OfAMessageTakenMeanwhile_SaysSo_AndKeepsTheText(bool last)
    {
        Seed(last ? ["one"] : ["one", "two"]);
        var (menu, pane, input, line) = EditMenu();
        bool taken = false;
        input.OnWait = () =>
        {
            if (!taken)
            {
                taken = true;   // the script is dry while the row is edited
                Assert.True(_queue.TryDequeue(out _));
                input.Push(Keys.Enter);
                input.Push(Keys.Escape);
            }
        };
        input.Push(Keys.Char('e')).Push(Typed(" more"));

        await menu.ShowAsync(CancellationToken.None);

        Assert.True(taken);
        Assert.Equal(last ? [] : ["two"], Labels());
        Assert.Contains(QueueMenu.AlreadySent, MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        input.OnWait = null;
        while (input.Queued > 0)
        {
            input.Read();
        }

        input.Push(Keys.Up, Keys.Enter);
        Assert.Equal("one more", Assert.IsType<InputResult.Submitted>(await line.ReadAsync()).Text);
        pane.Dispose();
    }

    [Fact]
    public async Task Edit_WithoutAnInputRow_SaysItNeedsOne()
    {
        Seed("one");
        var (menu, pane) = PaneMenu();
        Push(Keys.Char('e'), Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(QueueMenu.NeedsInput, MenuLayout.Rows(_console.Output));
        Assert.Equal(["one"], Labels());
        pane.Dispose();
    }

    [Fact]
    public async Task Moves_TakeTheMessageAlong_HeldAtTheEnds_TheCursorWithIt()
    {
        Seed("one", "two", "three");
        var (menu, pane, input, _) = EditMenu();
        List<string> orders = [];
        // Each step's order is read as the next key is waited for.
        var steps = new Queue<ConsoleKeyInfo>([MoveUp, MoveDown, MoveLast, MoveDown, MoveFirst, Keys.Escape]);
        input.OnWait = () =>
        {
            orders.Add(string.Join(' ', Labels()));
            input.Push(steps.Dequeue());
        };

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["one two three", "one two three", "two one three", "two three one", "two three one", "one two three"], orders);
        Assert.Contains("\n▸ " + Row(2, "one") + "\n", MenuLayout.Rows(_console.Output));
        pane.Dispose();
    }

    [Fact]
    public async Task AMove_OfAMessageSentMeanwhile_MovesNothing()
    {
        Seed("one", "two", "three");
        var (menu, pane, input, _) = EditMenu();
        bool taken = false;
        input.OnWait = () =>
        {
            if (!taken)
            {
                taken = true;
                Assert.True(_queue.TryDequeue(out _));
                input.Push(MoveDown, Keys.Escape);
            }
        };

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["two", "three"], Labels());
        pane.Dispose();
    }
}
