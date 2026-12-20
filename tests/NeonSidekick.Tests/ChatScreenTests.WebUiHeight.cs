using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/webui</c>'s reset question at the pane's height (2026-12-20, the user's ask: reset dropped the tall pane to a short yes/no at the window's
/// bottom, and the answer threw it back up): the pane, the question and the pane again drawn at one height, for a no and a yes; from
/// <c>/settings</c>' Alt+W too, where <c>/settings</c> gets its own height back; a chord closes everything and runs once.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>
    /// A script that records the pane's drawn rows at every read it waits on, then plays the next step: the waits are the line, the panes and the
    /// question, one each.
    /// </summary>
    private ScriptedInput HeightSteps(List<int> heights, params Action<ScriptedInput>[] steps)
    {
        var input = new ScriptedInput();
        int next = 0;
        input.OnWait = () =>
        {
            heights.Add(_running?.PaneForTests.DrawnRows ?? -1);
            if (next < steps.Length)
            {
                steps[next++](input);
            }
        };
        return input;
    }

    private void WebUiHeightFixture()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; });
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        _webUiHost = _ => new RecordingHost();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebUiReset_TheQuestion_OpensAtThePanesHeight_AndThePaneComesBackThere(bool yes)
    {
        WebUiHeightFixture();
        var heights = new List<int>();
        var input = HeightSteps(heights,
            i => PushLine(i, "/webui"),
            i => i.Push(Keys.Alt(WebUiText.ResetKey)),                                  // the pane: reset
            i => i.Push(yes ? [Keys.Char('y'), Keys.Enter] : [Keys.Escape]),            // the question
            i => i.Push(Keys.Escape),                                                   // the pane again: closed
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains(WebUiText.ResetQuestion, output);
        Assert.Contains(yes ? WebUiText.ResetNotice : ChatScreen.KeptNotice, output);
        Assert.True(heights.Count >= 5, string.Join(",", heights));
        Assert.True(heights[1] > ScreenPane.PaneRows + 4, string.Join(",", heights));   // the tall pane
        Assert.Equal(heights[1], heights[2]);   // the question where the pane was
        Assert.Equal(heights[1], heights[3]);   // the pane back in place
        Assert.True(heights[4] < heights[1], string.Join(",", heights));   // closed: the input line
        Assert.False(_running!.PaneForTests.OverlayOpen);
    }

    /// <summary>From <c>/settings</c> › Client › Web UI with Alt+W: the question at <c>/webui</c>'s height, and <c>/settings</c> back at its own.</summary>
    [Fact]
    public async Task WebUiReset_OverSettings_KeepsWebUisHeight_AndSettingsGetsItsOwnBack()
    {
        WebUiHeightFixture();
        var heights = new List<int>();
        var input = HeightSteps(heights,
            i => PushLine(i, "/settings"),
            i => i.Push(Keys.Right, Keys.Right, Keys.Right),   // Chat, Model, Sessions, Web UI: read without a wait between
            i => i.Push(Keys.Alt(SettingsMenu.WebUiPaneKey)),
            i => i.Push(Keys.Alt(WebUiText.ResetKey)),
            i => i.Push(Keys.Escape),   // no: kept
            i => i.Push(Keys.Escape),   // /webui closed: /settings again
            i => i.Push(Keys.Escape),   // /settings closed
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains(WebUiText.ResetQuestion, output);
        string trace = string.Join(",", heights);
        Assert.True(heights.Count >= 7, trace);
        int settings = heights[2];   // the Web UI tab, before Alt+W
        int webUi = heights[3];
        Assert.True(webUi >= settings, trace);
        Assert.Equal(webUi, heights[4]);   // the question at /webui's height
        Assert.Equal(webUi, heights[5]);   // /webui again
        Assert.Equal(settings, heights[6]);   // /settings at its own height
    }

    /// <summary>
    /// A chord pressed in the question (Ctrl+H, <c>/help</c>, which closes panes) closes the question and <c>/webui</c> (and <c>/settings</c> under it)
    /// and runs once, /webui not opened again first.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebUiReset_AChordInTheQuestion_ClosesEverything_AndRunsOnce(bool overSettings)
    {
        WebUiHeightFixture();
        var heights = new List<int>();
        var steps = new List<Action<ScriptedInput>>();
        if (overSettings)
        {
            steps.AddRange([i => PushLine(i, "/settings"), i => i.Push(Keys.Right, Keys.Right, Keys.Right), i => i.Push(Keys.Alt(SettingsMenu.WebUiPaneKey))]);
        }
        else
        {
            steps.Add(i => PushLine(i, "/webui"));
        }

        steps.Add(i => i.Push(Keys.Alt(WebUiText.ResetKey)));
        steps.Add(i => i.Push(Keys.CtrlH));   // /help's chord, in the question
        steps.Add(i => i.Push(Keys.Escape));   // /help's pane closed
        steps.Add(i => PushLine(i, "/exit"));
        var input = HeightSteps(heights, [.. steps]);

        string output = await RunAsync(input);

        // The question is drawn again under the kept notice (the hold keeps a closed pane drawn), but /webui never opens again after it.
        int asked = output.IndexOf(WebUiText.ResetQuestion, StringComparison.Ordinal);
        Assert.True(asked >= 0, output);
        Assert.True(output.LastIndexOf(" │ ↺ reset ", StringComparison.Ordinal) < asked, output);
        Assert.True(output.LastIndexOf(SlashCommands.AdvancedTabTitle, StringComparison.Ordinal) > asked, output);   // the chord ran: /help's pane
        Assert.False(_running!.PaneForTests.OverlayOpen);
        Assert.False(_running.PaneForTests.Dismissed);
    }
}
