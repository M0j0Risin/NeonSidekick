using NeonSidekick.Emojis;

namespace NeonSidekick.Tests;

/// <summary><c>/avatar</c> headless (2026-10-10): no picker, so words set the best match; it needs no LLM server.</summary>
public partial class SidekickAppTests
{
    [Fact]
    public async Task Headless_Avatar_SaysIt_SetsTheBestMatch_AndClearsIt_WithNoServer()
    {
        string output = await Headless("/avatar model\n/avatar model octopus\n/avatar model\n/avatar model zzqqxx\n/avatar model clear\n/avatar model clear\n", exitCode: 4);

        var catalog = EmojiCatalog.Shipped;
        Assert.Contains(EmojiText.Current("", catalog), output);
        Assert.Contains(EmojiText.Current("🐙", catalog), output);
        Assert.Contains("[error] " + EmojiText.NoEmojiFor("zzqqxx"), output);
        Assert.Contains(EmojiText.Cleared, output);
        Assert.Contains(EmojiText.AlreadyNone, output);
        Assert.Equal("", _settings.Current.ModelAvatar);
        Assert.Equal(["🐙"], EmojiPrefs.Load(_settings.ProfileDirectory).Recent);
    }

    /// <summary>Without <c>user</c> or <c>model</c> headless says the usage too, an error for the exit code, and changes nothing (2026-12-28, the user's ask).</summary>
    [Theory]
    [InlineData("/avatar")]
    [InlineData("/avatar clear")]
    [InlineData("/avatar octopus")]
    public async Task Headless_Avatar_WithoutUserOrModel_IsTheUsage(string line)
    {
        _settings.Update(d => d.ModelAvatar = "🦊");
        string output = await Headless(line + "\n", exitCode: 4);

        Assert.Contains("[error] " + AvatarCommand.UsageError, output);
        Assert.Equal("🦊", _settings.Current.ModelAvatar);
    }

    /// <summary><c>/avatar user</c> headless (2026-10-12, the user's ask): the user avatar said, set and cleared in its own words; the model's untouched.</summary>
    [Fact]
    public async Task Headless_AvatarUser_SaysSetsAndClearsTheUserAvatar_LeavingTheModels()
    {
        _settings.Update(d => d.UserAvatar = null);   // the default, 🙊 (the fixture opts out of it since 2026-10-13)
        string output = await Headless("/avatar user\n/avatar user owl\n/avatar user\n/avatar user clear\n/avatar user clear\n/avatar model octopus\n");

        var catalog = EmojiCatalog.Shipped;
        Assert.Contains(EmojiText.UserCurrent(AvatarRules.DefaultUserAvatar, catalog), output);   // 🙊 until set (🧿 from 2026-10-18 until 2026-11-01)
        Assert.Contains(EmojiText.UserCurrent("🦉", catalog), output);
        Assert.Contains(EmojiText.UserCleared, output);
        Assert.Contains(EmojiText.UserAlreadyNone, output);
        Assert.Contains(EmojiText.Current("🐙", catalog), output);
        Assert.Equal("", _settings.Current.UserAvatar);
        Assert.Equal("🐙", _settings.Current.ModelAvatar);
    }
}
