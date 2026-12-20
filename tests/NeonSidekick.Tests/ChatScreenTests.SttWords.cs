using NeonSidekick.App;
using NeonSidekick.Speech;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/stt destination</c> and <c>/stt pttkey</c> (2026-12-19, the user's ask): a value saved, or with nothing after the word its settings page alone.</summary>
public partial class ChatScreenTests
{
    private string DestinationSaved => SettingsMenu.SavedNotice(SettingsField.SttDestination, _settings.Current, _settings.ProfileDirectory);

    private string PttKeySaved => SettingsMenu.SavedNotice(SettingsField.SttPushToTalkKey, _settings.Current, _settings.ProfileDirectory);

    [Fact]
    public async Task SttDestination_AValue_IsSavedInAnyCase_AndABadOneIsRefused()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/stt destination DRAFT");
        PushLine("/stt destination inbox");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("draft", _settings.Current.SttDestination);
        Assert.Contains("  · " + ChatScreen.SttDestinationNotice("draft"), output);
        Assert.Contains("  ✗ " + ChatScreen.SttDestinationUsageError, output);
        Assert.Equal("🎤 STT destination draft: a spoken request is added to the end of the draft, sent with Enter.", ChatScreen.SttDestinationNotice("draft"));
        Assert.Equal("/stt destination takes chat or draft, or nothing to pick.", ChatScreen.SttDestinationUsageError);
    }

    [Fact]
    public async Task SttPttKey_WithVoiceOff_IsSaved_AndABadKeyIsRefused()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/stt pttkey pageup");
        PushLine("/stt pttkey A");      // a console key, not one offered
        PushLine("/stt pttkey 117");    // F6 as a number: names only
        PushLine("/stt pttkey F9");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("PageUp", _settings.Current.SttPushToTalkKey);
        Assert.Contains("  · " + ChatScreen.SttPttKeyNeedsVoiceNotice(ConsoleKey.PageUp), output);
        Assert.Equal(3, Count(output, "  ✗ /stt pttkey takes one of "));
        Assert.Equal("/stt pttkey takes one of F1, F2, F3, F4, F5, F6, F7, F8, Insert, Home, End, PageUp, PageDown, or nothing to pick.", ChatScreen.SttPttKeyUsageError);
        Assert.Equal("🎤 Push-to-talk key PageUp; it works once voice input is on (/stt).", ChatScreen.SttPttKeyNeedsVoiceNotice(ConsoleKey.PageUp));
        Assert.Equal(0, _recognizersBuilt);
    }

    [Fact]
    public async Task SttPttKey_WithVoiceOn_ReconnectsOnTheNewKey()
    {
        VoiceOn();
        PushLine("/stt pttkey f6");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("F6", _settings.Current.SttPushToTalkKey);
        Assert.Contains("  · " + VoiceSession.ReadyLine("F6"), output);
        Assert.Equal(ConsoleKey.F6, _voice.PushToTalk);
    }

    /// <summary>The bare words open their setting's page alone, its hint saying Esc keeps it; one Esc closes it, nothing said or saved.</summary>
    [Theory]
    [InlineData("/stt destination", SettingsField.SttDestination)]
    [InlineData("/stt PTTKEY", SettingsField.SttPushToTalkKey)]
    public async Task SttBareWord_OpensItsPageAlone_AndOneEscClosesIt(string line, SettingsField field)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        StepsWhenIdle(Line(line), Key(Keys.Escape), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.QualifiedName(field), output);
        Assert.Contains(SettingsMenu.KeepKeys, output);
        Assert.DoesNotContain(SettingsMenu.PickKeys, output);
        Assert.DoesNotContain("  · " + DestinationSaved, output);
        Assert.DoesNotContain("  · " + PttKeySaved, output);
        Assert.Equal(("chat", "F4"), (_settings.Current.SttDestination, _settings.Current.SttPushToTalkKey));
    }

    [Fact]
    public async Task SttBareDestination_APick_IsSaved_AndSaidInTheChat()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        StepsWhenIdle(Line("/stt destination"), input => input.Push(Keys.Down, Keys.Enter), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("draft", _settings.Current.SttDestination);
        Assert.Contains("  · " + DestinationSaved, output);
    }

    [Fact]
    public async Task SttBarePttKey_APick_ReconnectsVoice_AndIsSaidInTheChat()
    {
        VoiceOn();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        StepsWhenIdle(Line("/stt pttkey"), input => input.Push(Keys.Down, Keys.Enter), Line("/exit"));   // F5, under the saved F4

        string output = await RunAsync();

        Assert.Equal("F5", _settings.Current.SttPushToTalkKey);
        Assert.Contains("  · " + PttKeySaved, output);
        Assert.Equal(ConsoleKey.F5, _voice.PushToTalk);   // the reconnect is quiet, as after /settings
    }

    /// <summary>Under a reply a value is saved at once: the destination in force with it, the key once the reply ends, when voice connects again.</summary>
    [Fact]
    public async Task MidTurn_SttValues_AreSavedAtOnce_TheKeyWorksAfterTheReply()
    {
        VoiceOn();
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/stt destination draft");
                PushLine("/stt pttkey f6");
            }
        });

        string output = await RunAsync();

        Assert.Equal(("draft", "F6"), (_settings.Current.SttDestination, _settings.Current.SttPushToTalkKey));
        Assert.Contains("  · " + ChatScreen.SttDestinationNotice("draft"), output);
        Assert.Contains("  · (🎤 push-to-talk key F6 — works when this reply ends)", output);
        Assert.Equal(ConsoleKey.F6, _voice.PushToTalk);
        Assert.Equal("(🎤 push-to-talk key F6 — works when the load ends)", ChatScreen.SttPttKeyDeferredNotice(ConsoleKey.F6, load: true));
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
    }

    /// <summary>The bare destination's page over the reply, a pick saved and said there.</summary>
    [Fact]
    public async Task MidTurn_SttBareDestination_OpensOverTheReply()
    {
        MidTurnHeldFixture(async ct =>
        {
            PushLine("/stt destination");
            await UntilAsync(() => Output.Contains(SettingsMenu.KeepKeys, StringComparison.Ordinal), ct);
            Scripted().Push(Keys.Down, Keys.Enter);
            await UntilAsync(() => _settings.Current.SttDestination == "draft", ct);
        });

        string output = await RunAsync();

        Assert.Contains("  · " + DestinationSaved, output);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/stt"), output);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
    }

    /// <summary>The bare pttkey waits for the reply (a new key reconnects voice), then its page opens alone.</summary>
    [Fact]
    public async Task MidTurn_SttBarePttKey_OpensWhenTheReplyEnds()
    {
        MidTurnHeldFixture(async ct =>
        {
            PushLine("/stt pttkey");
            await UntilAsync(() => Output.Contains(ChatScreen.MidTurnDeferredNotice("/stt"), StringComparison.Ordinal), ct);
            Assert.DoesNotContain(SettingsMenu.KeepKeys, Output);
            StepsWhenIdle(Key(Keys.Escape), Line("/exit"));   // the page's, once the reply ended
        });

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.QualifiedName(SettingsField.SttPushToTalkKey), output);
        Assert.Contains(SettingsMenu.KeepKeys, output);
        Assert.Equal("F4", _settings.Current.SttPushToTalkKey);
    }

    /// <summary>Under a reply only the prompt files' words of <c>/profile</c> run at once (2026-12-19); a switch still waits.</summary>
    [Fact]
    public async Task MidTurn_ProfilePersonaRunsAtOnce_AndASwitchWaits()
    {
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                PushLine("/profile persona reset");
                PushLine("/profile ghost");
            }
        });

        string output = await RunAsync();

        Assert.Equal(1, Count(output, ChatScreen.MidTurnDeferredNotice("/profile")));
        Assert.Contains("  ✗ " + ChatScreen.ProfileMissingError("ghost"), output);
    }
}
