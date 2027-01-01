using NeonSidekick.App;
using NeonSidekick.Camera;
using NeonSidekick.HomeAssistant;
using NeonSidekick.Images;
using NeonSidekick.Screen;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The picture folders' words (2026-10-18, the user's ask): <c>/camera purge</c>, <c>/screen purge</c>, <c>/splash view|thumbs|purge</c> and the new
/// <c>/pasted view|thumbs|purge</c> — their parses, their argument lists, their classes under a reply. Pure.
/// </summary>
public sealed class PictureFolderCommandTests
{
    private static readonly ChatScreen.ArgumentSources Sources = new(() => [], "default", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false));

    [Theory]
    [InlineData("", PictureFolderVerb.Bare)]
    [InlineData("view", PictureFolderVerb.View)]
    [InlineData("Browse", PictureFolderVerb.Browse)]
    [InlineData("browse now", PictureFolderVerb.Unknown)]
    [InlineData(" THUMBS ", PictureFolderVerb.Thumbs)]
    [InlineData("Purge", PictureFolderVerb.Purge)]
    [InlineData("bogus", PictureFolderVerb.Unknown)]
    [InlineData("view now", PictureFolderVerb.Unknown)]
    public void TheThreeWords_Parse_AnythingElseIsUnknown(string args, PictureFolderVerb verb)
    {
        Assert.Equal(verb, SplashCommand.Parse(args));
        Assert.Equal(verb, PastedCommand.Parse(args));
    }

    [Fact]
    public void SlashSplash_TakesWords_AndSlashPasted_IsACommand()
    {
        Assert.Equal((SlashCommand.Splash, "view"), SlashCommands.Parse("/splash view"));   // Overloaded until 2026-10-18
        Assert.Equal((SlashCommand.Pasted, "purge"), SlashCommands.Parse("/PASTED purge"));
        Assert.Equal((SlashCommand.Pasted, ""), SlashCommands.Parse("/pasted"));
        Assert.Contains(PastedCommand.Word, SlashCommands.Words);
        Assert.Contains(SlashCommands.Completions, c => c.Text == PastedCommand.Word);
        Assert.False(SlashCommands.IsBasic(SlashCommands.HelpEntries.Single(e => e.Command == PastedCommand.Word)));   // the Advanced tab
    }

    [Fact]
    public void TheArgumentLists_OfferTheThreeWords_NoneAfterASpace()
    {
        Assert.Equal(["browse", "view", "thumbs", "purge"], SplashCommand.Complete("").Select(c => c.Text));
        Assert.Equal(["purge"], PastedCommand.Complete("pu").Select(c => c.Text));
        Assert.Empty(PastedCommand.Complete("view x"));
        Assert.Equal(["browse", "view", "thumbs", "purge"], ChatScreen.ArgumentItems("/splash", "", Sources).Select(c => c.Text));
        Assert.Equal(["browse", "view", "thumbs", "purge"], ChatScreen.ArgumentItems("/pasted", "", Sources).Select(c => c.Text));
    }

    [Fact]
    public void CameraPurge_IsAWord_AndAWordAfterItIsTheUsage()
    {
        Assert.Equal(CameraVerb.Purge, CameraCommand.Parse("purge").Verb);
        Assert.Equal(CameraVerb.Purge, CameraCommand.Parse(" PURGE ").Verb);
        var after = CameraCommand.Parse("purge all");
        Assert.Equal((CameraVerb.Unknown, CameraText.Usage), (after.Verb, after.Error));
        Assert.Contains(CameraCommand.Words, w => w.Word == "purge");
        Assert.EndsWith("| thumbs | purge]", CameraText.Usage, StringComparison.Ordinal);
    }

    [Fact]
    public void ScreenPurge_IsItsOwnWord_NeverAFolderWord()
    {
        Assert.True(ScreenText.IsPurgeWord(" purge "));
        Assert.False(ScreenText.IsFolderWord("purge"));   // the folder words are the quick ones under a reply
        Assert.False(ScreenText.IsPurgeWord("window:purge"));
        Assert.Contains(ScreenText.CompletionWords, w => w.Word == ScreenText.PurgeWord);
        Assert.EndsWith("| browse | view | thumbs | purge]", ScreenText.Usage, StringComparison.Ordinal);
    }

    /// <summary>The purges wait for the reply; the windows open over it; a bad word's error is at once; the bare /splash still stops the reply.</summary>
    [Theory]
    [InlineData(SlashCommand.Camera, "purge", MidTurnClass.Deferred)]   // every other /camera word but snap is quick
    [InlineData(SlashCommand.Screen, "purge", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Comfy, "purge", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Splash, "", MidTurnClass.Cancel)]
    [InlineData(SlashCommand.Splash, "view", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Splash, "thumbs", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Splash, "purge", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Splash, "bogus", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Pasted, "view", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Pasted, "thumbs", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Pasted, "purge", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Pasted, "", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Downloads, "", MidTurnClass.Pane)]   // 2026-12-31: the pictures browser sessions saved, beside the downloads' pane
    [InlineData(SlashCommand.Downloads, "clear", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Downloads, "view", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Downloads, "thumbs", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Downloads, "purge", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Downloads, "bogus", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Browser, "downloads", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Browser, "clear history", MidTurnClass.Quick)]
    [InlineData(SlashCommand.Browser, "clear downloads", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.Browser, "clear all", MidTurnClass.Deferred)]   // its question over the reply until it took the downloads too
    [InlineData(SlashCommand.Comfy, "", MidTurnClass.Pane)]   // 2026-10-18: the bare word is /tools comfy's page
    [InlineData(SlashCommand.Comfy, "status", MidTurnClass.Deferred)]
    [InlineData(SlashCommand.HomeAssistant, "stills purge", MidTurnClass.Deferred)]   // 2026-10-27: /ha stills is classed as /pasted is
    [InlineData(SlashCommand.HomeAssistant, "stills view", MidTurnClass.Quick)]
    [InlineData(SlashCommand.HomeAssistant, "stills thumbs", MidTurnClass.Quick)]
    [InlineData(SlashCommand.HomeAssistant, "stills", MidTurnClass.Quick)]   // the usage error at once
    [InlineData(SlashCommand.HomeAssistant, "states", MidTurnClass.Pane)]   // every other /ha as before
    public void UnderAReply_EachFormHasItsClass(SlashCommand command, string args, MidTurnClass expected) =>
        Assert.Equal(expected, ChatScreen.MidTurnPolicy(command, args));

    /// <summary>Every picture command's <c>browse</c> (2026-12-19): its own folder, the pane over a reply, any case, and no other word with it.</summary>
    [Theory]
    [InlineData(SlashCommand.Comfy, "browse", "comfy")]
    [InlineData(SlashCommand.Comfy, " BROWSE ", "comfy")]
    [InlineData(SlashCommand.Render, "browse", "render")]
    [InlineData(SlashCommand.Screen, "browse", "screen")]
    [InlineData(SlashCommand.Camera, "browse", "camera")]
    [InlineData(SlashCommand.Pasted, "browse", "pasted")]
    [InlineData(SlashCommand.Splash, "browse", "splash")]
    [InlineData(SlashCommand.HomeAssistant, "stills browse", "home-cameras")]
    [InlineData(SlashCommand.Downloads, "Browse", ".")]   // the profile's downloads folder itself
    [InlineData(SlashCommand.Downloads, "clear", null)]
    [InlineData(SlashCommand.Comfy, "browse x", null)]
    [InlineData(SlashCommand.Camera, "browse x", null)]
    [InlineData(SlashCommand.Screen, "window:browse", null)]
    [InlineData(SlashCommand.HomeAssistant, "browse", null)]
    [InlineData(SlashCommand.Comfy, "view", null)]
    [InlineData(SlashCommand.View, "browse", null)]
    public void Browse_NamesItsFolder_AndIsAPaneUnderAReply(SlashCommand command, string args, string? folder)
    {
        Assert.Equal(folder, ChatScreen.BrowseFolderOf(command, args));
        if (folder is not null)
        {
            Assert.Equal(MidTurnClass.Pane, ChatScreen.MidTurnPolicy(command, args));
        }
    }

    [Fact]
    public void Browse_IsOfferedByEveryPictureCommand()
    {
        foreach (string command in new[] { "/comfy", "/render", "/screen", "/camera", "/pasted", "/splash" })
        {
            Assert.Equal(["browse"], ChatScreen.ArgumentItems(command, "br", Sources).Select(c => c.Text));
        }

        Assert.Contains("browse", CameraText.Usage, StringComparison.Ordinal);
        Assert.Contains("browse", ChatScreen.ComfyUsageError, StringComparison.Ordinal);
        Assert.Contains("browse", NeonSidekick.Render.RenderText.CommandUsage, StringComparison.Ordinal);
        Assert.Contains("browse", SplashCommand.NeedsScreen, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("stills", PictureFolderVerb.Bare)]
    [InlineData("STILLS view", PictureFolderVerb.View)]
    [InlineData(" stills thumbs ", PictureFolderVerb.Thumbs)]
    [InlineData("stills purge", PictureFolderVerb.Purge)]
    [InlineData("stills x", PictureFolderVerb.Unknown)]
    [InlineData("Stills purge now", PictureFolderVerb.Unknown)]
    public void HaStills_Parses_ThePictureFolderWords(string args, PictureFolderVerb verb)
    {
        Assert.True(HaStillsCommand.TryParse(args, out var parsed));
        Assert.Equal(verb, parsed);
    }

    [Theory]
    [InlineData("states")]
    [InlineData("")]
    [InlineData("on stills")]
    [InlineData("stillsy view")]
    public void HaStills_LeavesEveryOtherHaForm(string args) => Assert.False(HaStillsCommand.TryParse(args, out _));

    [Fact]
    public void HaStills_IsOffered_ThenItsThreeWords_WithOrWithoutASnapshot()
    {
        var snapshot = new HaSnapshot([], [], DateTimeOffset.UnixEpoch);
        Assert.Contains("stills", HaCommand.Complete(null, "").Select(i => i.Text));
        Assert.Equal(["states", "stills"], HaCommand.Complete(snapshot, "st").Select(i => i.Text));
        Assert.Equal(["stills browse", "stills view", "stills thumbs", "stills purge"], HaCommand.Complete(null, "stills ").Select(i => i.Text));
        Assert.Equal(["stills browse", "stills view", "stills thumbs", "stills purge"], HaCommand.Complete(snapshot, "stills ").Select(i => i.Text));
        Assert.Equal(["STILLS purge"], HaCommand.Complete(null, "STILLS p").Select(i => i.Text));
        Assert.Empty(HaCommand.Complete(snapshot, "stills view x"));

        // The Web UI's page refuses /ha stills and /ha camera (2026-11-13), so its list leaves both out.
        Assert.DoesNotContain("stills", HaCommand.Complete(snapshot, "", pcOnly: false).Select(i => i.Text));
        Assert.DoesNotContain("camera", HaCommand.Complete(snapshot, "", pcOnly: false).Select(i => i.Text));
        Assert.Empty(HaCommand.Complete(snapshot, "stills ", pcOnly: false));
        Assert.Empty(HaCommand.Complete(snapshot, "camera ", pcOnly: false));
    }

    [Fact]
    public void TheWords_ArePinned()
    {
        Assert.Equal("Usage: /splash, or /splash browse|view|thumbs|purge", SplashCommand.Usage);
        Assert.Equal("Usage: /pasted browse|view|thumbs|purge", ImageText.PastedUsage);
        Assert.Equal("Usage: /ha stills browse|view|thumbs|purge", HaText.StillsUsage);
        Assert.EndsWith(" · /ha stills browse|view|thumbs|purge", HaText.Usage, StringComparison.Ordinal);
        Assert.Equal("(the built-in splash pictures show until this folder has some; drop pictures here, use a picture's right-click Add to the splash images, or ask the model to set_splash_image)", SplashCommand.BuiltInNotice);   // the menu row since 2026-11-23
        Assert.Contains(NeonSidekick.Llm.Tools.SetSplashImageTool.ToolName, SplashCommand.BuiltInNotice, StringComparison.Ordinal);
        Assert.Equal("/tools comfy", ChatScreen.ComfyToolsLine);
    }
}
