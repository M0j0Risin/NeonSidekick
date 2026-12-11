using NeonSidekick.App;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The Shell isolation page's buttons: purge only while a container exists, and never another page's (2026-12-02, the user's hand run).</summary>
public partial class SettingsMenuTests
{
    /// <summary>
    /// With no container (after a purge, or before the first isolated command) the page has no buttons at all: it took the checklists' select all
    /// and select none until 2026-12-02, and their keys were read as purge.
    /// </summary>
    [Fact]
    public async Task TheIsolationPage_WithNoContainer_HasNoButtons_AndAPurgesNothing()
    {
        _console.Profile.Width = 200;
        int purged = 0;
        var (menu, _) = PaneMenu();
        menu.OpenIsolationView = () => Task.FromResult(new ShellIsolationView(ShellIsolationStatus.None, isolationOn: true, IsolationNetwork.Both));
        menu.PurgeIsolation = (_, _) => { purged++; return Task.CompletedTask; };
        Push(Keys.Char(SettingsMenu.SelectAllKey), Keys.Escape);

        await menu.EditToggleAsync(SettingsField.ShellIsolation, CancellationToken.None);

        Assert.Equal(0, purged);
        Assert.DoesNotContain(SettingsMenu.SelectAllButton, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.SelectNoneButton, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.IsolationPurgeButton, Output, StringComparison.Ordinal);
        Assert.Contains(ShellText.NoContainerYet, Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// With a container and isolation off the <c>🗑️ purge</c> button is there (2026-12-03, the user's ask: the glyph, one space, the word), and
    /// its key purges; the footer leaves out the doctor's 🗑️ line, so the one drawn is the button's.
    /// </summary>
    [Theory]
    [InlineData(200)]
    [InlineData(120)]
    public async Task TheIsolationPage_WithAContainer_OffersPurge(int width)
    {
        _console.Profile.Width = width;
        int purged = 0;
        var (menu, _) = PaneMenu();
        var status = new ShellIsolationStatus(ShellContainer.NamePrefix + "abc", @"C:\x\AC", [], []);
        menu.OpenIsolationView = () => Task.FromResult(new ShellIsolationView(purged == 0 ? status : ShellIsolationStatus.None, isolationOn: false, IsolationNetwork.Both));
        menu.PurgeIsolation = (_, _) => { purged++; return Task.CompletedTask; };
        Push(Keys.Char(SettingsMenu.IsolationPurgeKey), Keys.Escape);

        await menu.EditToggleAsync(SettingsField.ShellIsolation, CancellationToken.None);

        Assert.Equal(1, purged);
        Assert.Equal("🗑️ purge", SettingsMenu.IsolationPurgeButton);
        Assert.Contains(SettingsMenu.IsolationPurgeButton, Output, StringComparison.Ordinal);
        Assert.Contains(SettingsMenu.IsolationToggleKeys, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(ShellText.PurgeLabel, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.SelectAllButton, Output, StringComparison.Ordinal);
    }

    /// <summary>With a container but isolation on (2026-12-03, the user's pick): no purge button, no <c>p</c>, the plain hint.</summary>
    [Fact]
    public async Task TheIsolationPage_IsolationOn_HasNoPurge()
    {
        _console.Profile.Width = 200;
        int purged = 0;
        var (menu, _) = PaneMenu();
        var status = new ShellIsolationStatus(ShellContainer.NamePrefix + "abc", @"C:\x\AC", [], []);
        menu.OpenIsolationView = () => Task.FromResult(new ShellIsolationView(status, isolationOn: true, IsolationNetwork.Both));
        menu.PurgeIsolation = (_, _) => { purged++; return Task.CompletedTask; };
        Push(Keys.Char(SettingsMenu.IsolationPurgeKey), Keys.Escape);

        await menu.EditToggleAsync(SettingsField.ShellIsolation, CancellationToken.None);

        Assert.Equal(0, purged);
        Assert.DoesNotContain(SettingsMenu.IsolationPurgeButton, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.IsolationToggleKeys, Output, StringComparison.Ordinal);
        Assert.Contains(ShellContainer.NamePrefix + "abc", Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Isolation off but another copy holds the container (2026-12-04, the user's pick): the purge would refuse, so no button and no <c>p</c>;
    /// the holder's pid under the folder in the footer.
    /// </summary>
    [Fact]
    public async Task TheIsolationPage_AnotherCopyHoldsIt_HasNoPurge()
    {
        _console.Profile.Width = 200;
        int purged = 0;
        var (menu, _) = PaneMenu();
        var status = new ShellIsolationStatus(ShellContainer.NamePrefix + "abc", @"C:\x\AC", [], [new ShellStatusHolder(42, Self: true), new ShellStatusHolder(7, Self: false)]);
        menu.OpenIsolationView = () => Task.FromResult(new ShellIsolationView(status, isolationOn: false, IsolationNetwork.Both));
        menu.PurgeIsolation = (_, _) => { purged++; return Task.CompletedTask; };
        Push(Keys.Char(SettingsMenu.IsolationPurgeKey), Keys.Escape);

        await menu.EditToggleAsync(SettingsField.ShellIsolation, CancellationToken.None);

        Assert.Equal(0, purged);
        Assert.DoesNotContain(SettingsMenu.IsolationPurgeButton, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.IsolationToggleKeys, Output, StringComparison.Ordinal);
        Assert.Contains(ShellText.HolderPid(7), Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Turning isolation on marks its notice shown before the save (2026-12-02, the user's hand run: the notice twice): the save starts the
    /// first grant at once, and that grant's own notice raced the command's. By /shell isolation on and by the row's flip alike.
    /// </summary>
    [Fact]
    public async Task TurningIsolationOn_MarksItsNoticeShown_BeforeTheSave()
    {
        var seen = new List<bool>();
        _menu.IsolationTurnedOn = () => { seen.Add(_settings.Current.ShellIsolation); return true; };
        _settings.Update(d => d.ShellIsolation = false);

        await _menu.SetFromCommandAsync(SettingsField.ShellIsolation, "on", (_, _) => Task.FromResult(true), CancellationToken.None);
        Assert.True(_settings.Current.ShellIsolation);
        _settings.Update(d => d.ShellIsolation = false);
        Assert.True(await _menu.FlipAsync(SettingsField.ShellIsolation, CancellationToken.None));

        Assert.True(_settings.Current.ShellIsolation);
        Assert.Equal([false, false], seen);   // each time while it was still off
        Assert.Contains(NoticeGlyphs.Isolation + "Isolation adds", Output, StringComparison.Ordinal);   // under isolation's shield (2026-12-11)
    }

    /// <summary>
    /// Where grants don't happen (2026-12-03, the review's #49/#79: a Mac's Seatbelt, or no backend), turning isolation on says no grants notice;
    /// nor while a flag or variable decides it.
    /// </summary>
    [Fact]
    public async Task TurningIsolationOn_WhereNothingIsGranted_SaysNoGrantsNotice()
    {
        _menu.IsolationTurnedOn = () => false;
        _settings.Update(d => d.ShellIsolation = false);

        await _menu.SetFromCommandAsync(SettingsField.ShellIsolation, "on", (_, _) => Task.FromResult(true), CancellationToken.None);

        Assert.True(_settings.Current.ShellIsolation);
        Assert.DoesNotContain(NeonSidekick.Shell.ShellText.IsolationGrantsNotice, Output, StringComparison.Ordinal);
    }
}
