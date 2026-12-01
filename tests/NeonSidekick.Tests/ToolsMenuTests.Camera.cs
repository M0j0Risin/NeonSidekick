using NeonSidekick.App;
using NeonSidekick.Camera;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The Camera tab of <c>/tools</c> (2026-10-02): after Ask, its rows, the pickers and the typed watch values.</summary>
public partial class ToolsMenuTests
{
    /// <summary>The Camera tab (<see cref="ToTab"/>), then the row and Enter.</summary>
    private void OpenCameraRow(int row) => Push([.. ToTab(ToolsText.CameraTabTitle), .. Enumerable.Repeat(Keys.Down, row), Keys.Enter]);

    [Fact]
    public void TheCameraTab_SitsAfterPrint_WithItsElevenRows()
    {
        int tab = ToolsText.MenuIndex(ToolsText.CameraTabTitle) + 1;   // a menu on Media since 2026-10-09, its rows ToolsTabFields' as before

        Assert.Equal(ToolsText.MenuIndex(ToolsText.PrintTabTitle) + 2, tab);   // the user's order since 2026-10-03 (after Ask from 2026-10-02); after Print on Media since 2026-10-09
        Assert.Equal(ToolsText.DevicesTabTitle, ToolsText.TabTitles[TabIndex(ToolsText.CameraTabTitle)]);
        Assert.Equal(
            ["Camera tool", "Camera shutter", "Camera preview", "Camera device", "Camera resolution", "Camera output folder", "Camera keep in sessions", "Camera watch interval (s)", "Camera watch change (%)", "Camera watch unprompted", "Camera watch min gap (s)"],
            SettingsMenu.ToolsTabFields[tab - 1].Select(SettingsMenu.FieldName));
        Assert.Equal([SettingsField.CameraTools, SettingsField.CameraKeepInSessions, SettingsField.CameraWatchUnprompted], SettingsMenu.ToolsTabFields[tab - 1].Where(SettingsMenu.IsToggle));
        Assert.DoesNotContain(SettingsMenu.ToolsTabFields[tab - 1], SettingsMenu.RefusedMidTurn);
        var data = new AppSettingsData();
        Assert.Equal(SettingsMenu.FirstCameraLabel, SettingsMenu.FieldValue(SettingsField.CameraDevice, data, _settings.ProfileDirectory));
        Assert.Equal("8%", SettingsMenu.FieldValue(SettingsField.CameraWatchThreshold, data, _settings.ProfileDirectory));
        Assert.Equal("camera", SettingsMenu.FieldValue(SettingsField.CameraOutputFolder, data, _settings.ProfileDirectory));
        Assert.Equal(SettingsMenu.CameraOutputHereLabel, SettingsMenu.FieldValue(SettingsField.CameraOutputFolder, new AppSettingsData { CameraOutputFolder = "" }, _settings.ProfileDirectory));
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.BotChatCamera, data, _settings.ProfileDirectory));
        Assert.Equal("Botchat camera", SettingsMenu.FieldName(SettingsField.BotChatCamera));
    }

    [Fact]
    public async Task OnThePane_TheCameraSwitch_Saves_AndTheShutterAndPreviewArePickers()
    {
        var (menu, pane, _) = PaneMenu();
        OpenCameraRow(0);                          // Camera tool: the on/off page, off under the cursor
        Push(Keys.Up, Keys.Enter);                 // on
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);   // Camera shutter: user → model
        Push(Keys.Down, Keys.Enter, Keys.Down, Keys.Enter);   // Camera preview: live → post
        Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Up, Keys.Enter);   // Camera resolution: 1280x720 → 640x480
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.True(_settings.Current.CameraTools);
        Assert.Equal("model", _settings.Current.CameraShutter);
        Assert.Equal("post", _settings.Current.CameraPreview);
        Assert.Equal("640x480", _settings.Current.CameraResolution);
        Assert.Contains("model    " + CameraShutterMode.Describe("model"), Output);
        Assert.Contains("off      " + CameraPreviewMode.Describe("off"), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheDevicePicker_ListsTheCameras_UnderTheFirstCameraRow()
    {
        var (menu, pane, settings) = PaneMenu();
        settings.Cameras = () => [new CameraDevice("MX Brio", "a"), new CameraDevice("Laptop Camera", "b")];
        OpenCameraRow(3);
        Push(Keys.Down, Keys.Down, Keys.Enter);    // (first camera) → MX Brio → Laptop Camera
        OpenAgain();
        Push(Keys.Up, Keys.Up, Keys.Enter);        // back to (first camera)
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("", _settings.Current.CameraDevice);
        Assert.Contains("  MX Brio", Output);
        Assert.Contains("▸ Laptop Camera", Output);   // the second visit opens on the saved one
        pane.Dispose();

        void OpenAgain() => Push(Keys.Enter);
    }

    /// <summary>Two cameras with one name are offered by their place in the list and saved with their id (2026-10-27, the review).</summary>
    [Fact]
    public async Task OnThePane_TheDevicePicker_OffersTwinsByNumber_AndSavesTheOneChosen()
    {
        var (menu, pane, settings) = PaneMenu();
        settings.Cameras = () => [new CameraDevice("MX Brio", "a"), new CameraDevice("Cam Link", "b"), new CameraDevice("Cam Link", "c")];
        OpenCameraRow(3);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // (first camera) → MX Brio → Cam Link (2) → Cam Link (3)
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("Cam Link" + CameraChoice.IdMark + "c", _settings.Current.CameraDevice);
        Assert.Contains("Cam Link (2)", Output);
        Assert.Contains(CameraText.TwinLabel("Cam Link"), Output);   // the row's value
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheDevicePicker_SaysWhyTheCamerasCouldNotBeListed()
    {
        var (menu, pane, settings) = PaneMenu();
        settings.Cameras = () => throw new CameraException(CameraFailure.NoMediaFoundation, null);
        OpenCameraRow(3);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("Media Foundation", Output);
        Assert.Contains(SettingsMenu.FirstCameraLabel, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheOutputFolder_IsTyped_AFolderOutsideRefused_EmptyAllowed()
    {
        var (menu, pane, _) = PaneMenu();
        OpenCameraRow(5);
        Push([.. Enumerable.Repeat(Keys.Backspace, 20)]);
        Type("../elsewhere");                      // refused: it climbs out
        Push([Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 20)]);
        Type("comfy");                             // the ComfyUI folder: refused, each folder has its own purge (2026-11-28, #60)
        Push([Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 20)]);
        Type("photos");                            // a folder of its own is fine
        Push([Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 20)]);
        Push(Keys.Enter);                          // empty: the working directory
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("", _settings.Current.CameraOutputFolder);
        Assert.Contains("Camera output folder " + SettingsMenu.CameraOutputFolderError + "; keeping camera.", Output);
        Assert.Contains("Camera output folder " + SettingsMenu.PictureFolderShared("ComfyUI output folder") + "; keeping ", Output);
        Assert.Contains("  · Camera output folder: photos", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheWatchValues_AreTyped_OutOfRangeRefused()
    {
        var (menu, pane, _) = PaneMenu();
        OpenCameraRow(7);
        Push([.. Enumerable.Repeat(Keys.Backspace, 3)]);
        Type("1");                                 // refused: under 2
        Push([Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 3)]);
        Type("30");
        Push([Keys.Down, Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 3)]);
        Type("25%");
        Push([Keys.Down, Keys.Down, Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 4)]);
        Type("10");                                // refused: under 30
        Push([Keys.Enter, .. Enumerable.Repeat(Keys.Backspace, 4)]);
        Type("600");
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(30, _settings.Current.CameraWatchSeconds);
        Assert.Equal(25, _settings.Current.CameraWatchThreshold);
        Assert.Equal(600, _settings.Current.CameraWatchMinGapSeconds);
        Assert.Contains("Camera watch interval (s) " + SettingsMenu.CameraWatchSecondsRangeError + "; keeping 10.", Output);
        Assert.Contains("Camera watch min gap (s) " + SettingsMenu.CameraWatchMinGapRangeError + "; keeping 120.", Output);
        pane.Dispose();
    }

    /// <summary>
    /// The Camera tool page's watch button (2026-10-04, the user's ask): W starts watch with its line on the status line, the page
    /// comes back, W again stops it, ESC leaves with no "unchanged" over them and the switch untouched; a failure is an error line.
    /// </summary>
    [Fact]
    public async Task SwitchPage_Camera_TheWatchButton_StartsAndStopsWatch()
    {
        var (_, pane, settings) = PaneMenu();
        bool watching = false;
        var asked = new List<bool>();
        settings.CameraWatching = () => watching;
        settings.SetCameraWatch = on =>
        {
            asked.Add(on);
            if (asked.Count == 3)
            {
                return (false, "No camera answered.");
            }

            watching = on;
            return (true, on ? "Watching now." : "Stopped now.");
        };
        bool was = _settings.Current.CameraTools;
        Push(Keys.Char('w'), Keys.Char('w'), Keys.Char('w'), Keys.Escape);

        await SwitchPageAsync(settings, SettingsField.CameraTools, CancellationToken.None);

        Assert.Equal([true, false, true], asked);
        Assert.False(watching);
        Assert.Equal(was, _settings.Current.CameraTools);
        Assert.Contains("\n" + Titled(ToolsText.Label + " › " + SettingsMenu.FieldName(SettingsField.CameraTools) + " │ " + SettingsMenu.CameraWatchButtonTitle + " ") + "\n", Output);
        Assert.Contains(SettingsMenu.CameraToggleKeys, Output);
        Assert.Contains("  · Watching now.\n", Output);
        Assert.Contains("  · Stopped now.\n", Output);
        Assert.Contains("No camera answered.", Output);
        Assert.DoesNotContain("  · " + SettingsMenu.UnchangedNotice + "\n", Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>Without a camera layer (no callbacks) the page is the plain on/off page: no button, the plain keys (2026-10-04).</summary>
    [Fact]
    public async Task SwitchPage_Camera_WithoutACameraLayer_HasNoButton()
    {
        var (_, pane, settings) = PaneMenu();
        Push(Keys.Char('w'), Keys.Escape);

        await SwitchPageAsync(settings, SettingsField.CameraTools, CancellationToken.None);

        Assert.DoesNotContain(SettingsMenu.CameraWatchButtonTitle, Output);
        Assert.DoesNotContain(SettingsMenu.CameraToggleKeys, Output);
        pane.Dispose();
    }

    [Fact]
    public void CameraWatchButtons_LightWhileWatching()
    {
        // 2026-10-04: one button, key W, lit while /camera watch runs; a monochrome glyph of one cell before the word.
        var off = Assert.Single(SettingsMenu.CameraWatchButtons(false));
        Assert.Equal("◉ watch", off.Title);
        Assert.Equal('w', off.Key);
        Assert.False(off.On);
        Assert.True(Assert.Single(SettingsMenu.CameraWatchButtons(true)).On);
        Assert.Equal(1, TextCells.Width(off.Title[..1]));
        Assert.Equal("Enter = choose · w = watch · Esc = back", SettingsMenu.CameraToggleKeys);
    }

    /// <summary>
    /// The Camera tool page's live, snap and screen buttons (2026-10-05, the user's ask): L runs <c>/camera live</c> through the
    /// chord hook with the page kept (the button lit when it comes back), S runs <c>/camera snap</c> and leaves at once when the
    /// hook closed the pane; no "unchanged" over them.
    /// </summary>
    [Fact]
    public async Task SwitchPage_Camera_LiveTogglesInPlace_SnapClosesThePage()
    {
        var (_, pane, settings) = PaneMenu();
        bool live = false;
        var ran = new List<string>();
        settings.CameraWatching = () => false;
        settings.SetCameraWatch = _ => (true, "");
        settings.CameraLive = () => live;
        settings.ScreenOffered = true;
        settings.CameraChord = line =>
        {
            ran.Add(line);
            if (line == SettingsMenu.CameraLiveLine)
            {
                live = !live;
                return true;    // in place
            }

            return false;       // the pane closed for the screen to run it
        };
        Push(Keys.Char('l'), Keys.Char('s'));

        await SwitchPageAsync(settings, SettingsField.CameraTools, CancellationToken.None);

        Assert.Equal(["/camera live", "/camera snap"], ran);
        Assert.True(live);
        string strip = " │ " + SettingsMenu.CameraWatchButtonTitle + " · " + SettingsMenu.CameraLiveButtonTitle + " · " + SettingsMenu.CameraSnapButtonTitle + " · " + SettingsMenu.CameraScreenButtonTitle + " ";
        Assert.Contains("\n" + Titled(ToolsText.Label + " › " + SettingsMenu.FieldName(SettingsField.CameraTools) + strip) + "\n", Output);
        Assert.Contains("Enter = choose · w = watch · l = live · s = snap · c = screen · Esc = back", Output);
        Assert.DoesNotContain("  · " + SettingsMenu.UnchangedNotice + "\n", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task SwitchPage_Camera_TheScreenButton_RunsScreen()
    {
        var (_, pane, settings) = PaneMenu();
        var ran = new List<string>();
        settings.CameraWatching = () => false;
        settings.SetCameraWatch = _ => (true, "");
        settings.ScreenOffered = true;
        settings.CameraChord = line => { ran.Add(line); return false; };
        Push(Keys.Char('c'));

        await SwitchPageAsync(settings, SettingsField.CameraTools, CancellationToken.None);

        Assert.Equal(["/screen"], ran);
        Assert.DoesNotContain(SettingsMenu.CameraLiveButtonTitle, Output);   // no live viewer: no live button
        pane.Dispose();
    }

    [Fact]
    public void CameraButtons_LiveAndScreenOnlyWhereThereIsALayer_LiveLitWhileOpen()
    {
        Assert.Equal(
            [new MenuButton("◉ watch", 'w', false), new MenuButton("▶ live", 'l', true), new MenuButton("◎ snap", 's'), new MenuButton("▣ screen", 'c')],
            SettingsMenu.CameraButtons(false, live: true, snap: true, screen: true));
        Assert.Equal(
            [new MenuButton("◉ watch", 'w', true), new MenuButton("◎ snap", 's')],
            SettingsMenu.CameraButtons(true, live: null, snap: true, screen: false));
        Assert.Equal(SettingsMenu.CameraToggleKeys, SettingsMenu.CameraButtonKeys(SettingsMenu.CameraWatchButtons(false)));
        foreach (var button in SettingsMenu.CameraButtons(false, live: false, snap: true, screen: true))
        {
            Assert.Equal(1, TextCells.Width(button.Title[..1]));   // one cell, then a real space
            Assert.Equal(' ', button.Title[1]);
        }
    }
}
