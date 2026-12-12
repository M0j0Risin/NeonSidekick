using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>Shell › Isolation read folders</c>' list (2026-12-02, the user's ask: a path pasted, as the allowed commands' add row takes a line): Enter on the
/// add row opens a typed slot, a quoted path is unquoted, and with the pane <c>b</c> (≡ browse) opens the folder picker. Windows' alone, as the row.
/// </summary>
public partial class SettingsMenuTests
{
    [WindowsFact]
    public async Task ReadFolders_TheAddRow_TakesAPastedPath_AndBBrowses()
    {
        _console.Profile.Width = 200;
        var pasted = Directory.CreateTempSubdirectory("neon-read-pasted-");
        var browsed = Directory.CreateTempSubdirectory("neon-read-browsed-");
        try
        {
            int opened = 0;
            var (menu, _) = PaneMenu(_ =>
            {
                opened++;
                return Task.FromResult<string?>(browsed.FullName);
            });
            Push(Keys.Enter);                            // the add row: the typed slot
            PushText("\"" + pasted.FullName + "\"");     // pasted with its quotes, as Explorer's "Copy as path" gives it
            Push(Keys.Enter);
            Push(Keys.Char(SettingsMenu.ReadFolderBrowseKey));   // ≡ browse: the folder picker
            Push(Keys.Escape);

            await menu.EditReadFoldersAsync(CancellationToken.None);

            Assert.Equal([pasted.FullName, browsed.FullName], _settings.Current.ShellIsolationReadFolders);
            Assert.Equal(1, opened);   // only b opened the picker; Enter on the add row typed
            Assert.Contains(SettingsMenu.ReadFolderAddedNotice(pasted.FullName), Output);
            Assert.Contains(SettingsMenu.ReadFolderBrowseButton, Output);
            Assert.Contains(SettingsMenu.ReadFoldersBrowseKeys, Output);
            Assert.Contains(SettingsMenu.AddReadFolderNote, Output);
        }
        finally
        {
            pasted.Delete();
            browsed.Delete();
        }
    }

    /// <summary>Without a folder picker there is no browse button: the plain hint, and Enter on the add row still types.</summary>
    [WindowsFact]
    public async Task ReadFolders_WithoutAPicker_NoBrowseButton_AndTheSlotStillTakesAPath()
    {
        _console.Profile.Width = 200;
        var pasted = Directory.CreateTempSubdirectory("neon-read-pasted-");
        try
        {
            var (menu, _) = PaneMenu();
            Push(Keys.Enter);
            PushText(pasted.FullName);
            Push(Keys.Enter, Keys.Escape);

            await menu.EditReadFoldersAsync(CancellationToken.None);

            Assert.Equal([pasted.FullName], _settings.Current.ShellIsolationReadFolders);
            Assert.DoesNotContain(SettingsMenu.ReadFolderBrowseButton, Output);
            Assert.Contains(SettingsMenu.ReadFoldersKeys, Output);
            Assert.Contains(SettingsMenu.AddReadFolderNoteTyped, Output);
        }
        finally
        {
            pasted.Delete();
        }
    }
}
