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

    /// <summary>With a container the purge button is there, and its key purges.</summary>
    [Fact]
    public async Task TheIsolationPage_WithAContainer_OffersPurge()
    {
        _console.Profile.Width = 200;
        int purged = 0;
        var (menu, _) = PaneMenu();
        var status = new ShellIsolationStatus(ShellContainer.NamePrefix + "abc", @"C:\x\AC", [], []);
        menu.OpenIsolationView = () => Task.FromResult(new ShellIsolationView(purged == 0 ? status : ShellIsolationStatus.None, isolationOn: true, IsolationNetwork.Both));
        menu.PurgeIsolation = (_, _) => { purged++; return Task.CompletedTask; };
        Push(Keys.Char(SettingsMenu.IsolationPurgeKey), Keys.Escape);

        await menu.EditToggleAsync(SettingsField.ShellIsolation, CancellationToken.None);

        Assert.Equal(1, purged);
        Assert.Contains(SettingsMenu.IsolationPurgeButton, Output, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsMenu.SelectAllButton, Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Turning isolation on marks its notice shown before the save (2026-12-02, the user's hand run: the notice twice): the save starts the
    /// first grant at once, and that grant's own notice raced the command's. By /shell isolation on and by the row's flip alike.
    /// </summary>
    [Fact]
    public async Task TurningIsolationOn_MarksItsNoticeShown_BeforeTheSave()
    {
        var seen = new List<bool>();
        _menu.IsolationTurnedOn = () => seen.Add(_settings.Current.ShellIsolation);
        _settings.Update(d => d.ShellIsolation = false);

        await _menu.SetFromCommandAsync(SettingsField.ShellIsolation, "on", (_, _) => Task.FromResult(true), CancellationToken.None);
        Assert.True(_settings.Current.ShellIsolation);
        _settings.Update(d => d.ShellIsolation = false);
        Assert.True(await _menu.FlipAsync(SettingsField.ShellIsolation, CancellationToken.None));

        Assert.True(_settings.Current.ShellIsolation);
        Assert.Equal([false, false], seen);   // each time while it was still off
    }
}
