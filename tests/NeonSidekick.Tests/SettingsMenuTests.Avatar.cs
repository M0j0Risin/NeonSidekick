using NeonSidekick.App;
using NeonSidekick.Emojis;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// General's Avatar row and its picker (2026-10-10, the user's ask): the row under Profile (under Memory mode since 2026-10-11, the user's order), the grid's search, a skin tone, the
/// actions, the other profiles' marks, ESC, and the row with no pane.
/// </summary>
public partial class SettingsMenuTests
{
    [Fact]
    public void TheAvatarRow_IsUnderMemoryMode_OnChat_ItsValueTheEmojiAndItsName_TheRobotByDefault()
    {
        Assert.Equal(SettingsField.ModelAvatar, SettingsMenu.TabFields[(int)SettingsTab.Interface][8]);   // Avatars under Profile and Theme since 2026-12-04 (the user's asks); Profile, Working directory, Memory mode, Avatar from 2026-10-11
        Assert.Equal("Model avatar", SettingsMenu.FieldName(SettingsField.ModelAvatar));   // "Avatar" until 2026-10-12
        Assert.False(SettingsMenu.IsToggle(SettingsField.ModelAvatar));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.ModelAvatar));
        Assert.Equal("🤖", Emojis.AvatarRules.DefaultAvatar);   // the user's call, later on 2026-10-10 (none until then)
        Assert.Equal("🤖 robot", SettingsMenu.FieldValue(SettingsField.ModelAvatar, new AppSettingsData(), "C:\\p"));
        Assert.Equal(SettingsMenu.NoAvatarLabel, SettingsMenu.FieldValue(SettingsField.ModelAvatar, new AppSettingsData { ModelAvatar = "" }, "C:\\p"));   // cleared: none
        Assert.Equal("🦊 fox", SettingsMenu.FieldValue(SettingsField.ModelAvatar, new AppSettingsData { ModelAvatar = "🦊" }, "C:\\p"));
        Assert.Equal("👍🏽 thumbs up: medium skin tone", SettingsMenu.FieldValue(SettingsField.ModelAvatar, new AppSettingsData { ModelAvatar = "👍🏽" }, "C:\\p"));
        Assert.Equal(SettingsMenu.NoAvatarLabel, SettingsMenu.FieldValue(SettingsField.ModelAvatar, new AppSettingsData { ModelAvatar = "fox" }, "C:\\p"));   // not an emoji: none
    }

    [Fact]
    public void TheUserAvatarRow_IsUnderModelAvatar_SpeakNoEvilByDefault()
    {
        Assert.Equal(SettingsField.UserAvatar, SettingsMenu.TabFields[(int)SettingsTab.Interface][9]);   // right under Model avatar (2026-10-12, the user's ask)
        Assert.Equal("User avatar", SettingsMenu.FieldName(SettingsField.UserAvatar));
        Assert.False(SettingsMenu.IsToggle(SettingsField.UserAvatar));
        Assert.Equal("🙊", new AppSettingsData().UserAvatar);   // 🙊 again since 2026-11-01 (🙊 from 2026-10-13, 🧿 from 2026-10-18; none until then)
        Assert.Equal("🙊", new AppSettingsData { UserAvatar = null }.UserAvatar);   // a null is the default: the profiles saved before then
        Assert.Equal("🙊 speak-no-evil monkey", SettingsMenu.FieldValue(SettingsField.UserAvatar, new AppSettingsData(), "C:\\p"));
        Assert.Equal(SettingsMenu.NoAvatarLabel, SettingsMenu.FieldValue(SettingsField.UserAvatar, new AppSettingsData { UserAvatar = "" }, "C:\\p"));
        Assert.Equal("🦊 fox", SettingsMenu.FieldValue(SettingsField.UserAvatar, new AppSettingsData { UserAvatar = "🦊" }, "C:\\p"));
    }

    [Fact]
    public async Task OnThePane_TheUserAvatarPicker_SavesTheUsersOwn_AndTheNoneActionClearsIt()
    {
        _console.Profile.Width = 120;
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // User avatar, under Model avatar (Avatars, under Profile and Theme since 2026-12-04): the picker
        _console.Input.PushText("fox");
        Push(Keys.Enter);                                                // 🦊
        Push(Keys.Enter);                                                // the picker again, the cursor on 🦊
        Push(Keys.Home, Keys.Right, Keys.Enter, Keys.Escape);           // 🎲, then 🚫

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("", _settings.Current.UserAvatar);   // none: empty (null is the default since 2026-10-13, 🙊 again since 2026-11-01)
        Assert.Equal(Emojis.AvatarRules.DefaultAvatar, _settings.Current.ModelAvatar);   // the model's untouched
        PaneMessage.AssertOnRule(Output, "User avatar: 🦊 fox", whole: false);
        PaneMessage.AssertOnRule(Output, "User avatar: " + SettingsMenu.NoAvatarLabel, whole: false);
        Assert.Contains(EmojiText.UserPreviewLine("🦊"), Output);
        Assert.DoesNotContain(EmojiText.ForYouTab, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheAvatarPicker_TypingSearches_AndEnterSaves()
    {
        _console.Profile.Width = 120;
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Model avatar, Avatars' first under Profile and Theme (2026-12-04; under Memory mode from 2026-10-11): the picker
        _console.Input.PushText("fox");       // a search: the results, 🦊 first, under the cursor
        Push(Keys.Enter, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("🦊", _settings.Current.ModelAvatar);
        PaneMessage.AssertOnRule(Output, "Model avatar: 🦊 fox", whole: false);
        Assert.Contains(EmojiText.Caption("fox", EmojiSearch.Rank("fox", EmojiCatalog.Shipped.Entries).Count, EmojiCatalog.Shipped.Entries.Count), Output);
        Assert.Contains(EmojiText.PreviewLine("🦊", "neon"), Output);
        Assert.Equal(["🦊"], EmojiPrefs.Load(_settings.ProfileDirectory).Recent);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AnEmojiThatTakesATone_OpensItsTones_AndTheToneIsKept()
    {
        _console.Profile.Width = 120;
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Model avatar (Avatars, since 2026-12-04)
        _console.Input.PushText("thumbs up");
        Push(Keys.Enter);                     // 👍: its six tones, the cursor on none
        Push(Keys.Right, Keys.Right, Keys.Right, Keys.Enter, Keys.Escape);   // medium

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("👍🏽", _settings.Current.ModelAvatar);
        Assert.Contains(EmojiText.ToneTitle, Output);
        Assert.Equal(3, EmojiPrefs.Load(_settings.ProfileDirectory).Tone);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheNoneAction_ClearsTheAvatar()
    {
        _console.Profile.Width = 120;
        _settings.Update(d => d.ModelAvatar = "🦊");
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // the picker opens on Animals, the cursor on 🦊
        Push(Keys.Home, Keys.Right, Keys.Enter, Keys.Escape);   // 🎲, then 🚫

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("", _settings.Current.ModelAvatar);
        PaneMessage.AssertOnRule(Output, "Model avatar: " + SettingsMenu.NoAvatarLabel, whole: false);
        Assert.Contains(EmojiText.GroupTab("Animals & Nature"), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheRandomAction_LandsOnAResult_AndEnterTakesIt()
    {
        _console.Profile.Width = 120;
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Model avatar (Avatars, since 2026-12-04)
        _console.Input.PushText("animal");     // no animal takes a skin tone, so Enter takes the one landed on
        Push(Keys.Home, Keys.Enter);          // 🎲: the cursor onto a result
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        var found = EmojiCatalog.Shipped.Find(_settings.Current.ModelAvatar);
        Assert.NotNull(found);
        Assert.Contains(found.Value.Entry, EmojiSearch.Rank("animal", EmojiCatalog.Shipped.Entries));
        Assert.All(EmojiSearch.Rank("animal", EmojiCatalog.Shipped.Entries), e => Assert.False(e.HasTones, e.Emoji));
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AnotherProfilesAvatar_IsMarked_AndSaidUnderTheGrid()
    {
        _console.Profile.Width = 160;
        Profiles.Create(_dir, "ada", new AppSettingsData { ModelAvatar = "🐙" });
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Model avatar (Avatars, since 2026-12-04)
        _console.Input.PushText("octopus");
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // the search cleared, the picker closed, the menu closed

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(Emojis.AvatarRules.DefaultAvatar, _settings.Current.ModelAvatar);   // unchanged: the default 🤖
        Assert.Contains("used by ada", Output);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheRecentTab_HoldsTheAvatarsInUse_AndThePicks()
    {
        _console.Profile.Width = 160;
        Profiles.Create(_dir, "ada", new AppSettingsData { ModelAvatar = "🐙" });
        EmojiPrefs.Load(_settings.ProfileDirectory).Picked("🦊");
        var (menu, pane) = PaneMenu();
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Model avatar (Avatars, since 2026-12-04)
        Push(Keys.ShiftTab);                  // no For you for "neon" (a word every profile has): Smileys first, Recent before it
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(EmojiText.RecentTab, Output);
        Assert.Contains(EmojiText.InUseHeading, Output);
        pane.Dispose();
    }

    [Fact]
    public void AvatarCommand_ReadsItsArgument()
    {
        Assert.Equal((AvatarVerb.Show, ""), AvatarCommand.Parse(""));
        Assert.Equal((AvatarVerb.Clear, ""), AvatarCommand.Parse(" Clear "));
        Assert.Equal((AvatarVerb.Search, "none"), AvatarCommand.Parse("none"));   // they cleared until 2026-12-28
        Assert.Equal((AvatarVerb.Search, "off"), AvatarCommand.Parse("off"));
        Assert.Equal((AvatarVerb.Set, "🦊"), AvatarCommand.Parse(" 🦊"));
        Assert.Equal((AvatarVerb.Search, "red heart"), AvatarCommand.Parse("red heart"));
        Assert.Equal((AvatarVerb.Search, "🦊🐙"), AvatarCommand.Parse("🦊🐙"));
    }

    /// <summary><c>/avatar user|model</c> (2026-10-12, the user's ask): a leading word names whose avatar; since 2026-12-28 (the user's ask) one must.</summary>
    [Fact]
    public void AvatarCommand_ReadsTheTargetWord()
    {
        Assert.Equal((AvatarTarget.Model, AvatarVerb.Show, ""), AvatarCommand.ParseLine("model"));
        Assert.Equal((AvatarTarget.User, AvatarVerb.Show, ""), AvatarCommand.ParseLine(" User "));
        Assert.Equal((AvatarTarget.User, AvatarVerb.Clear, ""), AvatarCommand.ParseLine("user clear"));
        Assert.Equal((AvatarTarget.Model, AvatarVerb.Clear, ""), AvatarCommand.ParseLine("MODEL clear"));
        Assert.Equal((AvatarTarget.User, AvatarVerb.Set, "🦉"), AvatarCommand.ParseLine("user 🦉"));
        Assert.Equal((AvatarTarget.User, AvatarVerb.Search, "red heart"), AvatarCommand.ParseLine("user red heart"));
        Assert.Equal((AvatarTarget.Model, AvatarVerb.Set, "🦊"), AvatarCommand.ParseLine("model 🦊"));
        Assert.All(["", " ", "clear", "🦊", "fox", "users guide", "clear user"], line => Assert.Null(AvatarCommand.ParseLine(line)));   // "users" only starts like one
        Assert.Null(AvatarCommand.ParseLine(null));
    }
}
