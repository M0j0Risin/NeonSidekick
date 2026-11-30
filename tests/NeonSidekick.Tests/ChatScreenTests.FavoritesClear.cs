using System.Net;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/favorites clear all|&lt;category&gt;</c> at the screen (2026-11-29, the user's ask): asked with its counts, a Yes clears and says what it did, a
/// No keeps; the pane's buttons now drawn and pressed on its tabs (TabButtons), its Shift+Del clearing the tab's set; the page's Clear.
/// </summary>
public partial class ChatScreenTests
{
    private static readonly ConsoleKeyInfo ShiftDelete = new('\0', ConsoleKey.Delete, shift: true, alt: false, control: false);

    // TwoPets, b also in "best": a clear of pets unmarks a and keeps b in best.
    private (string A, string B) PetsAndBest()
    {
        var (a, b) = TwoPets();
        var store = new PictureFavorites(_settings.ProfileDirectory);
        Assert.Equal(FavoriteOutcome.Done, store.AddCategory("best"));
        Assert.Equal(FavoriteOutcome.Done, store.SetCategory(b, "best", on: true));
        return (a, b);
    }

    [Fact]
    public async Task Clear_ACategory_AsksWithItsCounts_AndAYesClearsIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var (a, b) = PetsAndBest();
        PushLine("/favorites clear pets");
        PickYes();
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.ClearQuestion("pets", 1, 1), output);
        Assert.Contains(FavoritesText.Cleared("pets", 1, 1), output);
        var snapshot = new PictureFavorites(_settings.ProfileDirectory).Snapshot();
        Assert.False(snapshot.IsFavorite(a));
        Assert.Equal(["best"], snapshot.CategoriesOf(b));
        Assert.NotNull(snapshot.Category("pets"));   // the category stays, empty
        Assert.True(File.Exists(a));
    }

    [Fact]
    public async Task Clear_ANo_KeepsEverything_AndABareClear_IsTheUsage()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        PushLine("/favorites clear");
        PushLine("/favorites clear all");
        _console.Input.PushKey(Keys.Enter);   // No is on the cursor
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.ClearNeedsTarget, output);
        Assert.Contains(FavoritesText.ClearQuestion(null, 2, 0), output);
        Assert.Contains(ChatScreen.KeptNotice, output);
        Assert.Equal(2, new PictureFavorites(_settings.ProfileDirectory).Snapshot().Count);
    }

    [Fact]
    public async Task Clear_NothingInTheSet_IsSaid_Unasked()
    {
        _settings.Update(d => d.TtsOutput = false);
        new PictureFavorites(_settings.ProfileDirectory).AddCategory("empty");
        PushLine("/favorites clear empty");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.NothingToClear("empty"), output);
    }

    [Fact]
    public async Task ThePane_ShiftDel_ClearsTheTabsSet_AfterAYes_AndItsLetteredButtonsPress()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        TwoPets();
        PushLine("/favorites");
        _console.Input.PushKey(new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false));   // ⊗ remove missing x: pressed on a tabbed page now
        _console.Input.PushKey(ShiftDelete);
        PickYes();
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FavoritesText.NoneMissing, output);
        Assert.Contains(FavoritesText.ClearQuestion(null, 2, 0), output);
        Assert.Contains(FavoritesText.Cleared(null, 2, 0), output);
        Assert.Equal(0, new PictureFavorites(_settings.ProfileDirectory).Snapshot().Count);
    }

    [Fact]
    public async Task ThePage_ReMarksAnUnmarkedPicture_ByTheKeyItsSheetServed()
    {
        // Review #68 and #46 (2026-11-29): the overlay keeps its own list, so an unmarked picture's Open original and a mark again still resolve
        // through the keys the sheet served; each row carries its full-size address.
        _settings.Update(d => d.TtsOutput = false);
        var (a, _) = TwoPets();
        WebFavoritesView? view = null;
        WebReply unmarked = default, marked = default;
        WebPictureSource? opened = null;
        var input = WebSteps(
            i => PushLine(i, "/help"),
            i =>
            {
                view = Web.Favorites();
                string key = view!.Items.First(x => x.Name == "a.png").Key;
                unmarked = Web.ToggleFavorite(new WebFavoriteToggle { Key = key }, IPAddress.Loopback);
                opened = Web.FavoritePicture(key);
                marked = Web.ToggleFavorite(new WebFavoriteToggle { Key = key }, IPAddress.Loopback);
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.EndsWith("/full", view!.Items[0].Full, StringComparison.Ordinal);
        Assert.Equal((WebOutcome.Ok, FavoritesText.Unmarked("a.png")), (unmarked.Outcome, unmarked.Message));
        Assert.NotNull(opened);
        Assert.Equal((WebOutcome.Ok, FavoritesText.Marked("a.png")), (marked.Outcome, marked.Message));
        Assert.True(new PictureFavorites(_settings.ProfileDirectory).Snapshot().IsFavorite(a));
    }

    [Fact]
    public async Task ThePage_Attach_SaysWhyNoneWent()
    {
        // Review #64 (2026-11-29): a key gone is "not here", an empty category says so, not "no favorites yet".
        _settings.Update(d => d.TtsOutput = false);
        TwoPets();
        Assert.Equal(FavoriteOutcome.Done, new PictureFavorites(_settings.ProfileDirectory).AddCategory("empty"));
        string page = WebVideoPlayer.NewId();
        WebReply gone = default, empty = default;
        var input = WebSteps(
            i => PushLine(i, "/help"),
            i =>
            {
                gone = Web.AttachFavorites(new WebFavoritesAttach { Page = page, Key = "0123456789abcdef" }, IPAddress.Loopback);
                empty = Web.AttachFavorites(new WebFavoritesAttach { Page = page, Category = "EMPTY" }, IPAddress.Loopback);
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.Equal((WebOutcome.NotFound, WebUiText.PictureNotHere), (gone.Outcome, gone.Message));
        Assert.Equal((WebOutcome.NotFound, FavoritesText.EmptyCategory("empty")), (empty.Outcome, empty.Message));
    }

    [Fact]
    public async Task ThePage_ClearsACategory_AtOnce_FlashingThePc()
    {
        _settings.Update(d => d.TtsOutput = false);
        var (a, _) = PetsAndBest();
        WebReply cleared = default;
        WebReply unknown = default;
        WebReply bad = default;
        var input = WebSteps(
            i => PushLine(i, "/help"),
            i =>
            {
                // One step: the clear writes nothing to the transcript, so no new read would run a next one.
                cleared = Web.ClearFavorites(new WebFavoritesClear { Category = "PETS" }, IPAddress.Loopback);
                unknown = Web.ClearFavorites(new WebFavoritesClear { Category = "dogs" }, IPAddress.Loopback);
                bad = Web.ClearFavorites(new WebFavoritesClear { Category = "  " }, IPAddress.Loopback);
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.Equal((WebOutcome.Ok, FavoritesText.Cleared("pets", 1, 1)), (cleared.Outcome, cleared.Message));
        Assert.Equal(WebOutcome.NotFound, unknown.Outcome);
        Assert.Equal(WebOutcome.NotFound, bad.Outcome);
        Assert.False(new PictureFavorites(_settings.ProfileDirectory).Snapshot().IsFavorite(a));
    }
}
