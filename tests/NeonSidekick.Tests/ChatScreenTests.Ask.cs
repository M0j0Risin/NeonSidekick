using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/ask [on|off]</c> on the screen (2026-11-29, the user's ask): <c>Ask user</c> flipped or set and saved, at the idle line and under a
/// reply, each notice saying when it takes hold; on names what still keeps <c>ask_user</c> out.
/// </summary>
public partial class ChatScreenTests
{
    private string[] OfferedTools(int request) => _chat.Options[request]?.Tools?.Cast<AIFunction>().Select(t => t.Name).ToArray() ?? [];

    [Fact]
    public async Task Ask_TogglesOrSetsAskUser_ABadWordIsTheUsage()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/ask");
        PushLine("/ask sideways");
        PushLine("/ask ON");
        PushLine("/ask off");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.False(_settings.Current.AskUser);
        Assert.Contains(AskToggle.Notice(false, midTurn: false), output);
        Assert.Contains(AskToggle.UsageError, output);
        Assert.Equal("(questions off)", AskToggle.Notice(false, midTurn: false));
        Assert.Equal("(questions on)", AskToggle.Notice(true, midTurn: false));
        Assert.Equal("(questions on: offered from the next message)", AskToggle.Notice(true, midTurn: true));
        Assert.Equal("(questions off: the reply asks no more)", AskToggle.Notice(false, midTurn: true));
        Assert.Equal(true, AskToggle.Toggle("", false));
        Assert.Equal(false, AskToggle.Toggle("Off", true));
        Assert.Null(AskToggle.Toggle("maybe", true));
        Assert.Equal(SlashCommand.Ask, SlashCommands.Parse("/ask off").Command);
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Ask, "off"));
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task AskOff_AtTheIdleLine_TheNextTurnOffersNoAskUser()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);   // the pane: ask_user needs it
        _chat.EnqueueText("One.").EnqueueText("Two.");
        PushLine("hi");
        PushLine("/ask off");
        PushLine("again");
        PushLine("/exit");

        await RunAsync();

        Assert.Contains(AskUserTool.ToolName, OfferedTools(0));
        Assert.DoesNotContain(AskUserTool.ToolName, OfferedTools(1));
    }

    [Fact]
    public async Task AskOn_NamesWhatStillKeepsItOut()
    {
        _settings.Update(d => { d.TtsOutput = false; d.AskUser = false; d.LlmOfferTools = false; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/ask on");
        PushLine("/exit");

        string output = await RunAsync();
        Assert.Contains(AskToggle.Notice(true, midTurn: false, AskToggle.OfferToolsOff), output);
    }

    [Fact]
    public async Task AskOn_WithTheToolSwitchedOff_SaysSo()
    {
        _settings.Update(d => { d.TtsOutput = false; d.AskUser = false; d.ToolsDisabled.Add(AskUserTool.ToolName); });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/ask on");
        PushLine("/exit");

        string output = await RunAsync();
        Assert.Contains(AskToggle.Notice(true, midTurn: false, AskToggle.ToolOff), output);
    }

    [Fact]
    public async Task AskOff_UnderAReply_RunsAtOnce_SayingTheReplyAsksNoMore()
    {
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/ask off");
            }
        });

        string output = await RunAsync();

        Assert.Contains(AskToggle.Notice(false, midTurn: true), output);
        Assert.False(_settings.Current.AskUser);
        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task AskOn_UnderAReply_SaysItStartsAtTheNextMessage()
    {
        _settings.Update(d => d.AskUser = false);
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/ask on");
            }
        });

        string output = await RunAsync();

        Assert.Contains("(questions on: offered from the next message", output);
        Assert.True(_settings.Current.AskUser);
    }
}
