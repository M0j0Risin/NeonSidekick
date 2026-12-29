using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary><c>Mentions › @ files</c> (2026-12-28, the user's ask: the one mention with no off switch): the input line's list and the page's.</summary>
public partial class ChatScreenTests
{
    /// <summary><c>@</c> lists the working directory's files while the switch is on; off, it is ordinary text and nothing is listed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithGeometry_AtMention_ListsTheFiles_OnlyWhileItsSwitchIsOn(bool on)
    {
        SandboxFiles("zebra-notes.txt");
        _settings.Update(d => { d.TtsOutput = false; d.FileAtMention = on; });
        TreeScreen();
        foreach (char c in "@zeb")
        {
            _console.Input.PushKey(Keys.Char(c));
        }

        _console.Input.PushKey(Keys.Escape);   // on: the list closed, then the draft cleared; off: the draft cleared
        if (on)
        {
            _console.Input.PushKey(Keys.Escape);
        }

        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("@zeb", output);
        Assert.Equal(on, output.Contains("zebra-notes.txt", StringComparison.Ordinal));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>With <c>@ files</c> off a command's paths still complete, and <c>@ folder pick</c> still says what picking a folder there does.</summary>
    [Theory]
    [InlineData("remain", true)]
    [InlineData("apply", false)]
    public async Task WithGeometry_AtMentionOff_ACommandsPathsStillList_FollowingTheFolderPick(string pick, bool inside)
    {
        SandboxFiles("zoo/aardvark.txt", "zoo/okapi.txt");
        _settings.Update(d => { d.TtsOutput = false; d.FileAtMention = false; d.FileMentionFolderMode = pick; });
        TreeScreen();
        foreach (char c in "/read zo")
        {
            _console.Input.PushKey(Keys.Char(c));
        }

        _console.Input.PushKey(Keys.Tab);      // zoo/, the first row
        _console.Input.PushKey(Keys.Escape);
        if (inside)
        {
            _console.Input.PushKey(Keys.Escape);
        }

        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("/read zoo/", output);
        int picked = output.IndexOf("/read zoo/", StringComparison.Ordinal);
        Assert.Equal(inside, output[picked..].Contains("zoo/okapi.txt", StringComparison.Ordinal));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>The page's <c>@</c> list follows the switch as it follows <c>File tools</c>; a command's paths there don't.</summary>
    [Fact]
    public async Task ThePagesAtList_FollowsItsSwitch_ACommandsPathsDoNot()
    {
        SandboxFiles("zebra-notes.txt");
        _settings.Update(d => { d.TtsOutput = false; d.WebUiCommands = true; d.FileTools = true; });
        WebEventHub.Subscription? page = null;
        string[] Listed(string text) => [.. Web.Complete(new WebCompleteRequest { Text = text, Cursor = text.Length, Seq = 1 }).Items.Select(x => x.Text)];
        string[]? on = null, off = null, path = null;
        var input = WebSteps(
            i =>
            {
                page = Web.Events.Subscribe();
                PushLine(i, "/new");
            },
            i =>
            {
                on = Listed("@zeb");
                _settings.Update(d => d.FileAtMention = false);
                PushLine(i, "/new");
            },
            i =>
            {
                off = Listed("@zeb");
                path = Listed("/print zeb");
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.Contains(on!, t => t.Contains("zebra-notes.txt", StringComparison.Ordinal));
        Assert.Empty(off!);
        Assert.Contains(path!, t => t.Contains("zebra-notes.txt", StringComparison.Ordinal));
        page!.Dispose();
    }
}
