using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// A double-click on the lower rule's 📌 unpins (2026-11-30, Item #34, the user's ask; it opened <c>/favorites</c> until then): at the idle
/// line at once, under a reply when it ends, <c>· unpinning</c> on the rule meanwhile.
/// </summary>
public sealed partial class ChatScreenTests
{
    // 📌 alone at the right of the lower rule (row 101 under a 100-row transcript): the space after it, at the right edge.
    private const int PinClickColumn = 238;
    private const int PinClickRow = 101;

    private static int PicturesIn(IEnumerable<ChatMessage> request) => request.SelectMany(m => m.Contents).OfType<DataContent>().Count();

    [Fact]
    public void UnpinLine_IsTheCommandsUnpin()
    {
        Assert.Equal("/favorites unpin", FavoritesCommand.UnpinLine);
        Assert.Equal(" · unpinning", FavoritesText.UnpinningTail);
        Assert.Equal("(/favorites unpin runs when the reply ends)", ChatScreen.MidTurnDeferredNotice(FavoritesCommand.UnpinLine));
    }

    /// <summary>
    /// Space on <c>/usage</c>' 📌 row under the System prompt unpins (2026-12-01, the user's ask), the pane staying open; the next request
    /// carries no picture.
    /// </summary>
    [Fact]
    public async Task UsagePane_SpaceOnThePinnedRow_Unpins()
    {
        UsagePane();
        TwoPets();
        _chat.EnqueueText("Plain.");
        PushLine("/favorites pin pets");
        PushLine("/usage");
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);     // Tools, then System prompt
        _console.Input.PushKey(Keys.Enter);   // open it
        for (int i = 0; i < PinnedRowDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("hi");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOnPlain(FavoritesText.UsagePinned("pets", 2)), output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopsHint(UsageText.KeyUnpin + " · " + UsageText.KeyCollapseAll), output, StringComparison.Ordinal);
        Assert.Contains(FavoritesText.Unpinned("pets"), output);
        Assert.Equal(0, PicturesIn(_chat.Requests[0]));
    }

    /// <summary>From the open System prompt to its 📌 row in this rig (the parts largest first).</summary>
    private const int PinnedRowDowns = 1;

    [Fact]
    public async Task ADoubleClickOnThePin_AtTheIdleLine_Unpins()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);
        TwoPets();
        _chat.EnqueueText("Plain.");
        StepsWhenIdle(
            Line("/favorites pin pets"),
            input =>
            {
                _time.Advance(ScreenPane.Tick);   // the rule drawn with 📌
                input.PushClick(PinClickColumn, PinClickRow);
                input.PushClick(PinClickColumn, PinClickRow);
            },
            Line("hi"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(FavoritesText.Unpinned("pets"), output);
        Assert.Equal(0, PicturesIn(_chat.Requests[0]));
        Assert.DoesNotContain(FavoritesText.NothingPinned, output);
    }

    [Fact]
    public async Task ADoubleClickOnThePin_UnderAReply_WaitsForItsEnd_SaysSo_AndOnceOnly()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null, () => 100);
        TwoPets();
        _chat.EnqueueText("One ", "two ", "three.");
        _chat.EnqueueText("Again.");
        string? ruleWhileWaiting = null;
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count != 1 || i != 1)
            {
                return;
            }

            _time.Advance(ScreenPane.Tick);   // the rule drawn with 📌
            for (int click = 0; click < 4; click++)   // two double-clicks: the second does nothing
            {
                _scripted!.PushClick(PinClickColumn, PinClickRow);
            }

            Assert.True(SpinWait.SpinUntil(() => !_scripted!.IsAvailable, TimeSpan.FromSeconds(5)), "the clicks were never read");
            _time.Advance(ScreenPane.Tick);   // the rule again, with the tail
            await Task.Delay(40, CancellationToken.None);
            ruleWhileWaiting = Output;
        };
        StepsWhenIdle(Line("/favorites pin pets"), Line("hi"), Line("again"), Line("/exit"));

        string output = await RunAsync();

        string notice = ChatScreen.MidTurnDeferredNotice(FavoritesCommand.UnpinLine);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(output, System.Text.RegularExpressions.Regex.Escape(notice)));
        Assert.Contains(FavoritesText.PinRule("pets", 2, unseen: false, once: false) + FavoritesText.UnpinningTail, ruleWhileWaiting);
        Assert.Equal(2, PicturesIn(_chat.Requests[0]));   // the pin rode the reply it was clicked under
        Assert.Equal(0, PicturesIn(_chat.Requests[1]));
        Assert.Contains(FavoritesText.Unpinned("pets"), output);
        Assert.DoesNotContain(FavoritesText.NothingPinned, output);
    }
}
