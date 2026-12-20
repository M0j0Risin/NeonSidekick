using NeonSidekick.Advisors;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The profile picker's add row, its third step (2026-12-19, the user's ask): the new profile's persona.</summary>
public partial class SettingsMenuTests
{
    private string LoadedPersona => Path.Combine(_settings.ProfileDirectory, PersonaFile.FileName);

    private string AddedPersona(string profile) => Path.Combine(Profiles.Directory(_dir, profile), PersonaFile.FileName);

    private void GiveLoadedPersona(string text)
    {
        Directory.CreateDirectory(_settings.ProfileDirectory);
        File.WriteAllText(LoadedPersona, text);
    }

    /// <summary>The add row, <paramref name="name"/> typed, then the start <paramref name="seed"/> rows down.</summary>
    private void PushAdd(string name, int seed)
    {
        Push(Keys.Char('+'), Keys.Enter);
        PushText(name);
        Push(Keys.Enter);
        Push([.. Enumerable.Repeat(Keys.Down, seed), Keys.Enter]);
    }

    private string CreatedNotice(string name, int seed) => seed switch
    {
        0 => ChatScreen.ProfileCreatedNotice(name),
        1 => ProfileText.ProfileCreatedDefaultNotice(name),
        _ => ProfileText.ProfileCreatedRootNotice(name),
    };

    /// <summary>A template's persona after each start: its text in the new profile, the template named in the notice; nothing else of it taken.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AddProfile_ATemplatesPersona_AfterEachStart(int seed)
    {
        _settings.Update(d => d.ModelAvatar = "🥸");
        var (menu, pane) = PaneMenu();
        PushAdd("lab", seed);
        Push(Keys.Char('d'), Keys.Enter);   // a letter jumps to dba

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        var dba = AdvisorTemplates.BuiltIn.Find("dba")!;
        Assert.Equal(PersonaFile.Normalize(dba.Persona), PersonaFile.Normalize(File.ReadAllText(AddedPersona("lab"))));
        Assert.Equal([CreatedNotice("lab", seed)[..^1] + ", with the dba template's persona)"], menu.TakeProfileCreatedNotices());
        Assert.NotEqual(dba.Avatar, _settings.Current.ModelAvatar);
        pane.Dispose();
    }

    /// <summary>The loaded profile's own persona after each start, its row led by its avatar, a built-in first line going by the new name.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AddProfile_TheLoadedPersona_AfterEachStart_GoesByTheNewName(int seed)
    {
        _settings.Update(d => d.ModelAvatar = "🥸");
        GiveLoadedPersona(Assistant.IdentityFor("neon") + "\nYou like cats.\n");
        var (menu, pane) = PaneMenu();
        PushAdd("lab", seed);
        Push(Keys.Up, Keys.Enter);

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal(Assistant.IdentityFor("lab") + "\nYou like cats.\n", File.ReadAllText(AddedPersona("lab")));
        Assert.Equal([CreatedNotice("lab", seed)[..^1] + ", with neon's persona)"], menu.TakeProfileCreatedNotices());
        Assert.Contains("Which persona should it have?", Output);
        Assert.Contains("\n  🥸 neon's persona\n▸ 🎭 default persona — friendly, concise, versatile\n", Output);   // the cursor on the default
        pane.Dispose();
    }

    /// <summary>The default persona writes no file, the loaded profile's own left out of it; a profile with no avatar leads its row with blanks.</summary>
    [Fact]
    public async Task AddProfile_TheDefaultPersona_WritesNoFile()
    {
        _settings.Update(d => d.ModelAvatar = "");
        GiveLoadedPersona("You are a pirate.");
        var (menu, pane) = PaneMenu();
        PushAdd("lab", 0);
        Push(Keys.Enter);

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.False(File.Exists(AddedPersona("lab")));
        Assert.Equal([ChatScreen.ProfileCreatedNotice("lab")], menu.TakeProfileCreatedNotices());
        Assert.Contains("\n     neon's persona\n", Output);
        pane.Dispose();
    }

    /// <summary>No row for the loaded profile without a persona of its own: no file, a blank one, or the built-in text under its name.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("  \n")]
    [InlineData("built-in")]
    public async Task AddProfile_TheLoadedPersonasRow_IsHiddenWithoutOne(string? text)
    {
        if (text is not null)
        {
            GiveLoadedPersona(text == "built-in" ? Assistant.DefaultPersonaFor("neon") + "\r\n" : text);
        }

        var (menu, pane) = PaneMenu();
        PushAdd("lab", 0);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Contains("▸ 🎭 default persona", Output);
        Assert.DoesNotContain("neon's persona", Output);
        pane.Dispose();
    }

    /// <summary>The copy is the file itself: a first line the user wrote kept, and a persona past the length limit whole.</summary>
    [Fact]
    public async Task AddProfile_TheLoadedPersona_IsCopiedWhole()
    {
        string text = "  You are Neon, my pirate.\r\n" + new string('x', PersonaFile.MaxLength * 2) + "\r\n";
        GiveLoadedPersona(text);
        var (menu, pane) = PaneMenu();
        PushAdd("lab", 0);
        Push(Keys.Up, Keys.Enter);

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Equal(text, File.ReadAllText(AddedPersona("lab")));
        pane.Dispose();
    }

    /// <summary>Your own template is offered, marked yours; Del on it does nothing here, and Esc goes back a step at a time, making nothing.</summary>
    [Fact]
    public async Task AddProfile_YourTemplate_IsOffered_DelKeepsIt_AndEscGoesBackAStep()
    {
        AdvisorTemplates.SaveYours(_dir, "critic", "You are a critic.\n", "art critic", null, "");
        var (menu, pane) = PaneMenu();
        PushAdd("lab", 1);
        Push(Keys.Char('c'), Keys.Delete, Keys.Escape);          // back on the starts, the cursor still on Default
        Push(Keys.Enter, Keys.Char('c'), Keys.Enter);

        Assert.True(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Contains("critic — art critic " + AdvisorText.YoursMark, Output);
        Assert.DoesNotContain(SettingsMenu.DeleteTemplateQuestion("critic"), Output);
        Assert.DoesNotContain(SettingsMenu.AdvisorTemplateKeys, Output);
        Assert.NotNull(AdvisorTemplates.All(_dir).Find("critic"));
        Assert.Equal("You are a critic.", File.ReadAllText(AddedPersona("lab")).Trim());
        Assert.Equal([ProfileText.ProfileCreatedDefaultNotice("lab")[..^1] + ", with the critic template's persona)"], menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>Esc at each step in turn: the persona, the start, the list; no profile made.</summary>
    [Fact]
    public async Task AddProfile_EscAllTheWayBack_MakesNothing()
    {
        var (menu, pane) = PaneMenu();
        PushAdd("lab", 2);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Null(Profiles.Resolve(_dir, "lab"));
        Assert.Empty(menu.TakeProfileCreatedNotices());
        pane.Dispose();
    }

    /// <summary>A persona that can't be written takes the whole profile back, whatever the start.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task AddProfile_AFailedPersonaWrite_TakesTheProfileBack(int seed)
    {
        var (menu, pane) = PaneMenu();
        menu.AdvisorPersonaWriter = (_, _) => throw new IOException("no room");
        PushAdd("lab", seed);
        Push(Keys.Char('d'), Keys.Enter, Keys.Escape);

        Assert.False(await menu.PickProfileAsync(CancellationToken.None));

        Assert.Contains(ProfileText.CreateFailedError("lab", "no room"), Output);
        Assert.Null(Profiles.Resolve(_dir, "lab"));
        Assert.False(Directory.Exists(Profiles.Directory(_dir, "lab")));
        pane.Dispose();
    }

    /// <summary>A persona.md in a folder that was there first is never written over, nor deleted when the add is taken back.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CreateProfile_APersonaAlreadyThere_IsKept_AndTheAddFails(bool template)
    {
        GiveLoadedPersona("You are a pirate.");
        Directory.CreateDirectory(Profiles.Directory(_dir, "lab"));
        File.WriteAllText(AddedPersona("lab"), "mine");

        var (error, notice) = _menu.CreateProfile("lab", ProfileSeed.Copy, new NewProfilePersona(template ? AdvisorTemplates.BuiltIn.Find("dba") : null));

        Assert.NotNull(error);
        Assert.Null(notice);
        Assert.Equal("mine", File.ReadAllText(AddedPersona("lab")));
        Assert.False(File.Exists(Profiles.ProfileFile(_dir, "lab")));
    }
}
