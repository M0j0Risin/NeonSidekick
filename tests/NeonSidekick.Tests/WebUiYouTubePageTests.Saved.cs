using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The Video tab in headless Edge, later on 2026-10-16: the page saying whether it is in view (and again on a reconnect), <c>taken</c>
/// stopping the player, a held video surviving the page's first report, a fresh claim id per Play here tap; and the saved list under the
/// player (the filter, the moves, a two-tap remove, a row's play reaching the player, ☆ to ★).
/// </summary>
public sealed partial class WebUiYouTubePageTests
{
    private async Task<string> PageIdAsync(HeadlessPage page) => await page.TextAsync("sessionStorage.getItem('neon.youtube.page')");

    // ── In view ─────────────────────────────────────────────────────────────

    [WindowsFact]
    public async Task ThePage_SaysWhenItHides_AndSaysAgainOnAReconnectsOpen()
    {
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        SpinWait.SpinUntil(() => Player.Owner is not null, TimeSpan.FromSeconds(10));
        string id = await PageIdAsync(page);
        Assert.True(Player.VisibleOf(id));

        await page.EvalAsync("Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'hidden' }); document.dispatchEvent(new Event('visibilitychange'))");
        SpinWait.SpinUntil(() => Player.VisibleOf(id) == false, TimeSpan.FromSeconds(10));
        Assert.False(Player.VisibleOf(id));

        Player.Seen(id, true, null);   // as a stale visible=1 on the browser's own reconnect would leave it
        await page.EvalAsync("source.onopen()");
        SpinWait.SpinUntil(() => Player.VisibleOf(id) == false, TimeSpan.FromSeconds(10));
        Assert.False(Player.VisibleOf(id));
    }

    [WindowsFact]
    public async Task Taken_StopsThePlayer()
    {
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        SpinWait.SpinUntil(() => Player.Owner is not null, TimeSpan.FromSeconds(10));
        await page.EvalAsync("window.__msgs = []; (() => { const o = core.onMessage; core.onMessage = m => { window.__msgs.push(m); o(m); }; })()");
        using var other = Player.Attach(new string('z', 22), new string('9', 22), true, null, () => { });   // another page's Play here

        await page.WaitAsync("window.__msgs.some(m => m.cmd === 'stop')", "the stop");
        await page.WaitAsync("!document.getElementById('play-here').classList.contains('hidden')", "Play here again");
        Assert.DoesNotContain("pause", await page.TextAsync("JSON.stringify(window.__msgs.map(m => m.cmd))"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task AHeldVideo_PlaysOnThePageThatOpens_AndItsFirstReportNeverClosesIt()
    {
        Player.Play(new VideoRequest("aqz-KE-bpKQ"));   // no page attached: held
        Assert.NotNull(Player.Snapshot?.Held);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        // The page's first report (page, with its load) comes at its hello; offline, YouTube's script never loads, so its failure after 1.5 s
        // is the next report. A video the page report closed would refuse that one: the snapshot would stay null.
        SpinWait.SpinUntil(() => Player.Snapshot?.State == VideoState.Failed, TimeSpan.FromSeconds(15));
        Assert.Equal("aqz-KE-bpKQ", Player.Snapshot?.VideoId);
        Assert.Equal(VideoState.Failed, Player.Snapshot?.State);
        Assert.Equal(await PageIdAsync(page), Player.Owner);
    }

    [WindowsFact]
    public async Task PlayHere_SendsAFreshClaimIdEachTap()
    {
        string otherPage = new('z', 22);
        using var other = Player.Attach(otherPage, new string('9', 22), false, null, () => { });
        Player.Play(new VideoRequest("aqz-KE-bpKQ"));
        Player.Report(otherPage, "{\"ev\":\"state\",\"id\":\"aqz-KE-bpKQ\",\"state\":1,\"position\":3,\"duration\":635}", null);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('play-here').classList.contains('hidden')", "Play here");
        await page.EvalAsync("window.__urls = []; (() => { const E = window.EventSource; window.EventSource = function (u) { window.__urls.push(u); return new E(u); }; window.EventSource.CLOSED = 2; })()");
        await page.EvalAsync("document.getElementById('play-here').click()");
        await page.WaitAsync("document.getElementById('play-here').classList.contains('hidden')", "the first claim");

        using var back = Player.Attach(otherPage, new string('8', 22), true, null, () => { });   // the other page claims back (its first script's claim=1)
        await page.WaitAsync("!document.getElementById('play-here').classList.contains('hidden')", "Play here again");
        await page.EvalAsync("document.getElementById('play-here').click()");
        await page.WaitAsync("window.__urls.length === 2", "the second claim's stream");

        using var doc = JsonDocument.Parse(await page.TextAsync("JSON.stringify(window.__urls.map(u => new URL(u, location.href).searchParams.get('claim')))"));
        string[] claims = [.. doc.RootElement.EnumerateArray().Select(e => e.GetString() ?? "")];
        Assert.Equal(2, claims.Length);
        Assert.All(claims, c => Assert.True(WebVideoPlayer.IsId(c)));
        Assert.NotEqual(claims[0], claims[1]);
    }

    // ── The saved list ──────────────────────────────────────────────────────

    private void Saved(params WebSavedVideo[] videos)
    {
        lock (_backend.ListsGate)
        {
            _backend.SavedList.Clear();
            _backend.SavedList.AddRange(videos);
        }
    }

    private static readonly WebSavedVideo Bunny = FakeWebUiBackend.SavedVideo("aqz-KE-bpKQ", "Big Buck Bunny", "Blender");
    private static readonly WebSavedVideo Zoo = FakeWebUiBackend.SavedVideo("jNQXAC9IVRw", "Me at the zoo", "jawed");
    private static readonly WebSavedVideo Song = FakeWebUiBackend.SavedVideo("dQw4w9WgXcQ", "A song", "someone", watched: true);

    [WindowsFact]
    public async Task TheSavedList_DrawsUnderThePlayer_AndTheFilterHidesRowsAndTheMoves()
    {
        Saved(Bunny, Zoo, Song);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 3", "the three rows");
        Assert.True((await page.EvalAsync("!!(document.querySelector('.yt-frame').compareDocumentPosition(document.getElementById('saved')) & Node.DOCUMENT_POSITION_FOLLOWING)")).GetBoolean());
        Assert.Equal("Me at the zoo", await page.TextAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-title').textContent"));
        Assert.True((await page.EvalAsync("document.querySelectorAll('.yt-row')[2].classList.contains('yt-watched')")).GetBoolean());
        Assert.Equal("https://i.ytimg.com/vi/jNQXAC9IVRw/mqdefault.jpg", await page.TextAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-thumb').getAttribute('src')"));
        Assert.Equal("", await page.TextAsync("document.querySelector('.yt-thumb').alt"));
        Assert.Equal(WebUiText.VideoWords.Saved!.Details, await page.TextAsync("document.querySelector('.yt-more').getAttribute('aria-label')"));

        // ⋯ opens a row's details and its four moves and remove, aria-expanded with it.
        await page.EvalAsync("document.querySelector('.yt-more').click()");
        Assert.Equal("true", await page.TextAsync("document.querySelector('.yt-more').getAttribute('aria-expanded')"));
        Assert.Equal(4, (await page.EvalAsync("document.querySelectorAll('.yt-details:not(.hidden) .yt-move').length")).GetInt32());

        // A filter: one row, no moves (the order is the whole list's).
        await page.EvalAsync("(() => { const f = document.getElementById('saved-filter'); f.value = 'zoo'; f.dispatchEvent(new Event('input')); })()");
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the filtered row");
        await page.EvalAsync("document.querySelector('.yt-more').click()");
        Assert.Equal(0, (await page.EvalAsync("document.querySelectorAll('.yt-move').length")).GetInt32());

        // By the channel and id too, and the no-match line.
        await page.EvalAsync("(() => { const f = document.getElementById('saved-filter'); f.value = 'nothing like it'; f.dispatchEvent(new Event('input')); })()");
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 0", "no rows");
        Assert.Equal(WebUiText.VideoWords.Saved!.NoMatch.Replace("{0}", "nothing like it", StringComparison.Ordinal), await page.TextAsync("document.getElementById('saved-note').textContent"));

        // A $ pattern in the filter is text (2026-11-07, the code review: replace() read $& as the matched placeholder).
        await page.EvalAsync("(() => { const f = document.getElementById('saved-filter'); f.value = 'a $& b $1'; f.dispatchEvent(new Event('input')); })()");
        await page.WaitAsync("document.getElementById('saved-note').textContent.includes('a $& b $1')", "the filter as typed");
        Assert.Equal(WebUiText.VideoWords.Saved!.NoMatch.Replace("{0}", "a $& b $1", StringComparison.Ordinal), await page.TextAsync("document.getElementById('saved-note').textContent"));
    }

    [WindowsFact]
    public async Task ATwoTapRemove_PostsOnce_AndAMovePosts()
    {
        Saved(Bunny, Zoo);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 2", "the rows");
        await page.EvalAsync("document.querySelectorAll('.yt-more')[1].click()");
        await page.EvalAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-move').click()");   // ▲
        SpinWait.SpinUntil(() => _backend.SavedChanges.Contains("move jNQXAC9IVRw up"), TimeSpan.FromSeconds(10));
        Assert.Contains("move jNQXAC9IVRw up", _backend.SavedChanges);
        await page.WaitAsync("document.querySelector('.yt-row').dataset.id === 'jNQXAC9IVRw'", "the moved row first, its details kept open");
        Assert.False(await HiddenAsync(page, ".yt-row .yt-details"));

        await page.EvalAsync("document.querySelector('.yt-row .yt-delete').click()");
        Assert.True((await page.EvalAsync("document.querySelector('.yt-row .yt-delete').classList.contains('armed')")).GetBoolean());
        await Task.Delay(300);
        Assert.DoesNotContain(_backend.SavedChanges, c => c.StartsWith("remove", StringComparison.Ordinal));
        await page.EvalAsync("document.querySelector('.yt-row .yt-delete').click()");
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the row gone");
        Assert.Single(_backend.SavedChanges, c => c.StartsWith("remove", StringComparison.Ordinal));
    }

    /// <summary>Watched and Rewind under ⋯ (2027-01-01), there with a filter typed too; the row is dim once done, and its button then marks it not watched.</summary>
    [WindowsFact]
    public async Task AMarkPosts_TheRowFollows_AndAFilterKeepsTheButtons()
    {
        Saved(Bunny, Zoo);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 2", "the rows");
        await page.EvalAsync("(() => { const f = document.getElementById('saved-filter'); f.value = 'zoo'; f.dispatchEvent(new Event('input')); })()");
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the filtered row");
        await page.EvalAsync("document.querySelector('.yt-more').click()");
        Assert.Equal(WebUiText.VideoWords.Saved!.Watched + "|" + WebUiText.VideoWords.Saved!.Rewind, await page.TextAsync("[...document.querySelectorAll('.yt-details:not(.hidden) .yt-mark')].map(b => b.textContent).join('|')"));

        await page.EvalAsync("document.querySelector('.yt-mark').click()");
        await page.WaitAsync("document.querySelector('.yt-row').classList.contains('yt-watched')", "the row dim");
        Assert.Equal(WebUiText.VideoWords.Saved!.NotWatched, await page.TextAsync("document.querySelector('.yt-mark').textContent"));
        await page.EvalAsync("document.querySelector('.yt-mark').click()");
        await page.WaitAsync("!document.querySelector('.yt-row').classList.contains('yt-watched')", "the row lit again");
        await page.EvalAsync("document.querySelectorAll('.yt-mark')[1].click()");
        SpinWait.SpinUntil(() => _backend.SavedChanges.Contains("mark jNQXAC9IVRw start"), TimeSpan.FromSeconds(10));
        Assert.Equal(["mark jNQXAC9IVRw watched", "mark jNQXAC9IVRw unwatched", "mark jNQXAC9IVRw start"], _backend.SavedChanges);
    }

    [WindowsFact]
    public async Task ARowsTap_PostsAPlay_AndTheLoadThatFollowsReachesThePlayer_WithItsStart()
    {
        Saved(Bunny);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the row");
        SpinWait.SpinUntil(() => Player.Owner is not null, TimeSpan.FromSeconds(10));
        await page.EvalAsync("window.__msgs = []; (() => { const o = core.onMessage; core.onMessage = m => { window.__msgs.push(m); o(m); }; })()");
        await page.EvalAsync("document.querySelector('.yt-play').click()");

        await page.WaitAsync("window.__msgs.some(m => m.cmd === 'load' && m.id === 'aqz-KE-bpKQ' && m.start === 57)", "the load with its start");
        Assert.Contains("play " + await PageIdAsync(page) + " aqz-KE-bpKQ", _backend.SavedChanges);
        Assert.Contains("0:57", await page.TextAsync("document.getElementById('message').textContent"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task ASavedPlaysMessage_FadesOnceItPlays_AndALaterMessageStays()
    {
        // 2026-10-20, the user's ask: "Resumed the saved video at …" goes shortly after the video starts. The player's state reports are
        // fed to the page's own send (offline, YouTube's script never loads); the wait is shortened.
        Saved(Bunny);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the row");
        SpinWait.SpinUntil(() => Player.Owner is not null, TimeSpan.FromSeconds(10));
        await page.EvalAsync("playNoteMs = 200");
        await page.EvalAsync("document.querySelector('.yt-play').click()");
        await page.WaitAsync("document.getElementById('message').textContent.includes('0:57')", "the play's sentence");
        await page.EvalAsync("send({ ev: 'state', id: 'aqz-KE-bpKQ', state: 1, position: 57, duration: 635 })");
        await page.WaitAsync("document.getElementById('message').textContent === ''", "the sentence gone once it plays");

        // Paused, played again, and something else said before it starts: that stays.
        await page.EvalAsync("send({ ev: 'state', id: 'aqz-KE-bpKQ', state: 2, position: 60, duration: 635 })");
        await page.EvalAsync("document.querySelector('.yt-play').click()");
        await page.WaitAsync("document.getElementById('message').textContent.includes('0:57')", "the second play's sentence");
        await page.EvalAsync("Neon.say('something else')");
        await page.EvalAsync("send({ ev: 'state', id: 'aqz-KE-bpKQ', state: 1, position: 57, duration: 635 })");
        await Task.Delay(800);
        Assert.Equal("something else", await page.TextAsync("document.getElementById('message').textContent"));
    }

    private const string SavedFilterBox = "document.getElementById('saved-filter')";

    private const string ClearAll = "document.getElementById('saved-clear')";

    private static readonly WebSavedVideo Movies = FakeWebUiBackend.SavedVideo("PLabcdefghijklmnopq", "Open Movies", "Blender") with { Playlist = true };

    /// <summary>
    /// No row between the player and the filter (2026-12-27, the user's ask): the count is the filter's own words, and Clear all is under the last row,
    /// gone while the filter hides some of what it would take; armed it stays under the same point, where the second click clears.
    /// </summary>
    [WindowsTheory]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheFilter_SaysHowManyThereAre_AndClearAllIsUnderTheRows(int width)
    {
        Saved(Bunny, Zoo, Movies);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.ViewportAsync(width);
        await page.WaitAsync("innerWidth === " + width.ToString(System.Globalization.CultureInfo.InvariantCulture) + " && document.querySelectorAll('.yt-row').length === 3", "the rows");
        Assert.Equal(WebUiText.SavedFilter(3, 1), await page.TextAsync(SavedFilterBox + ".placeholder"));
        Assert.Equal(WebUiText.SavedFilter(3, 1), await page.TextAsync(SavedFilterBox + ".getAttribute('aria-label')"));
        Assert.True((await page.EvalAsync(ClearAll + ".getBoundingClientRect().top >= [...document.querySelectorAll('.yt-row')].pop().getBoundingClientRect().bottom")).GetBoolean());

        await page.EvalAsync(ClearAll + ".click()");
        Assert.True((await page.EvalAsync(ClearAll + ".classList.contains('armed')")).GetBoolean());
        await page.EvalAsync("(f => { f.value = 'zoo'; f.dispatchEvent(new Event('input')); })(" + SavedFilterBox + ")");
        Assert.True((await page.EvalAsync(ClearAll + ".classList.contains('hidden') && !" + ClearAll + ".classList.contains('armed')")).GetBoolean());
        await page.EvalAsync("(f => { f.value = ''; f.dispatchEvent(new Event('input')); })(" + SavedFilterBox + ")");
        Assert.Equal(WebUiText.VideoWords.Saved!.ClearAll, await page.TextAsync(ClearAll + ".textContent"));

        await page.EvalAsync(ClearAll + ".scrollIntoView({ block: 'center' })");
        double x = (await page.EvalAsync(ClearAll + ".getBoundingClientRect().left + 4")).GetDouble();
        double y = (await page.EvalAsync("(r => r.top + r.height / 2)(" + ClearAll + ".getBoundingClientRect())")).GetDouble();
        await page.ClickAsync(x, y);
        Assert.Equal(WebUiText.VideoWords.Saved!.ClearAgain, await page.TextAsync(ClearAll + ".textContent"));
        Assert.Equal(WebUiText.VideoWords.Saved!.ClearArmed, await page.TextAsync(ClearAll + ".getAttribute('aria-label')"));
        Assert.DoesNotContain("clear", _backend.SavedChanges);
        await page.ClickAsync(x, y);
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 0", "the list cleared");
        Assert.Contains("clear", _backend.SavedChanges);
    }

    /// <summary>The filter's look and its ✕, as every page's (<see cref="WebUiPageTests"/>).</summary>
    [WindowsTheory]
    [InlineData(320)]
    [InlineData(900)]
    public async Task TheFilter_IsALine_WithItsOwnClear(int width)
    {
        Saved([.. Enumerable.Range(10, 12).Select(i => FakeWebUiBackend.SavedVideo("aqz-KE-bp" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), i == 21 ? "zebra" : "A film"))]);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        const string Shown = "document.querySelectorAll('.yt-row').length";
        await page.ViewportAsync(width);
        await page.WaitAsync("innerWidth === " + width.ToString(System.Globalization.CultureInfo.InvariantCulture) + " && " + Shown + " === 12", "the rows");
        await WebUiPageTests.FilterIsALineAsync(page, SavedFilterBox, Shown, "zeb", 12, 1);
    }

    [Theory]
    [InlineData(1, 0, "Filter 1 video")]
    [InlineData(12, 0, "Filter 12 videos")]
    [InlineData(2, 2, "Filter 2 playlists")]
    [InlineData(2, 1, "Filter 1 video and 1 playlist")]
    [InlineData(13, 1, "Filter 12 videos and 1 playlist")]
    public void TheFiltersWords_CountVideosAndPlaylistsApart(int saved, int playlists, string words) =>
        Assert.Equal(words, WebUiText.SavedFilter(saved, playlists));

    /// <summary>☆ is over the player (2026-12-27): a video that starts moves nothing under it in a wide window, and filling the window hides it.</summary>
    [WindowsFact]
    public async Task TheStar_IsOverThePlayer_ComesWithNothingMoving_AndHidesWhileTheVideoFillsTheWindow()
    {
        Saved(Zoo);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.ViewportAsync(900);
        await page.WaitAsync("innerWidth === 900 && document.querySelectorAll('.yt-row').length === 1", "the row");
        const string Top = "Math.round(document.querySelector('.yt-row').getBoundingClientRect().top + scrollY)";
        int before = (await page.EvalAsync(Top)).GetInt32();
        lock (_backend.ListsGate)
        {
            _backend.SavedPlaying = new WebSavedPlaying("aqz-KE-bpKQ", "Big Buck Bunny", false);
        }

        await page.EvalAsync("send({ ev: 'state', id: 'aqz-KE-bpKQ', state: 1, position: 3, duration: 635 }); savedPoller.now()");
        await page.WaitAsync("!document.getElementById('saved-save').classList.contains('hidden')", "the ☆");
        Assert.True((await page.EvalAsync("document.getElementById('saved-save').getBoundingClientRect().bottom <= document.querySelector('.yt-frame').getBoundingClientRect().top")).GetBoolean());
        Assert.Equal(before, (await page.EvalAsync(Top)).GetInt32());

        await page.EvalAsync("document.body.classList.add('yt-windowed')");
        Assert.Equal("none", await page.TextAsync("getComputedStyle(document.getElementById('saved-save')).display"));
    }

    [WindowsFact]
    public async Task TheSaveButton_TurnsFromStarToSaved()
    {
        _backend.SavedPlaying = new WebSavedPlaying("aqz-KE-bpKQ", "Big Buck Bunny", false);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('saved-save').classList.contains('hidden')", "the ☆");
        Assert.Equal(WebUiText.VideoWords.Saved!.SavePlaying, await page.TextAsync("document.getElementById('saved-save').textContent"));

        await page.EvalAsync("document.getElementById('saved-save').click()");
        await page.WaitAsync("document.getElementById('saved-save').textContent === " + JsonSerializer.Serialize(WebUiText.VideoWords.Saved!.Saved), "the ★");
        Assert.True((await page.EvalAsync("document.getElementById('saved-save').disabled")).GetBoolean());
        Assert.Contains("save", _backend.SavedChanges);
        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 1", "the saved row");
    }

    /// <summary>
    /// A saved playlist's row (2026-11-08): ▤ before its title, its first entry's thumbnail when known, else a ▤ tile (never a
    /// request for <c>vi/undefined</c>), and a tap plays it as a video's does.
    /// </summary>
    [WindowsFact]
    public async Task ASavedPlaylistsRow_IsMarked_WithItsEntrysThumbnail_OrATile()
    {
        Saved(FakeWebUiBackend.SavedVideo("PLabcdefghijklmnopq", "Open Movies", "Blender") with { Playlist = true, Thumb = "jNQXAC9IVRw" },
            FakeWebUiBackend.SavedVideo("PLzyxwvutsrqponmlkj", "Untitled list") with { Playlist = true },
            Zoo);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.yt-row').length === 3", "the three rows");
        Assert.Equal("▤ Open Movies", await page.TextAsync("document.querySelectorAll('.yt-row')[0].querySelector('.yt-title').textContent"));
        Assert.Equal("https://i.ytimg.com/vi/jNQXAC9IVRw/mqdefault.jpg", await page.TextAsync("document.querySelectorAll('.yt-row')[0].querySelector('.yt-thumb').getAttribute('src')"));
        Assert.Equal("SPAN", await page.TextAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-thumb').tagName"));
        Assert.True((await page.EvalAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-thumb').classList.contains('yt-list-tile')")).GetBoolean());
        // The mark comes with the words (2026-11-08, the review): the PC's own, one home for it.
        Assert.Equal(NeonSidekick.YouTube.YouTubeText.PlaylistMark, WebUiText.VideoWords.Saved!.PlaylistMark);
        Assert.Equal(WebUiText.VideoWords.Saved!.PlaylistMark, await page.TextAsync("document.querySelectorAll('.yt-row')[1].querySelector('.yt-thumb').textContent"));
        Assert.False((await page.EvalAsync("[...document.querySelectorAll('img.yt-thumb')].some(i => i.src.includes('undefined'))")).GetBoolean());
        Assert.Equal("Me at the zoo", await page.TextAsync("document.querySelectorAll('.yt-row')[2].querySelector('.yt-title').textContent"));
    }

    /// <summary>The ☆ for the playlist (2026-11-08): hidden while a lone video plays, shown while a list plays, ★ once it is saved.</summary>
    [WindowsFact]
    public async Task TheListsSaveButton_ShowsOnlyWhileAListPlays_AndTurnsToSaved()
    {
        _backend.SavedPlaying = new WebSavedPlaying("aqz-KE-bpKQ", "Big Buck Bunny", false);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('saved-save').classList.contains('hidden')", "the video's ☆");
        Assert.True((await page.EvalAsync("document.getElementById('saved-save-list').classList.contains('hidden')")).GetBoolean());

        lock (_backend.ListsGate)
        {
            _backend.SavedPlaying = new WebSavedPlaying("aqz-KE-bpKQ", "Big Buck Bunny", false, "PLabcdefghijklmnopq");
        }

        await page.EvalAsync("document.getElementById('saved-save').click()");   // a change reads the list again, the list's ☆ with it
        await page.WaitAsync("!document.getElementById('saved-save-list').classList.contains('hidden')", "the list's ☆");
        Assert.Equal(WebUiText.VideoWords.Saved!.SaveList, await page.TextAsync("document.getElementById('saved-save-list').textContent"));

        await page.EvalAsync("document.getElementById('saved-save-list').click()");
        await page.WaitAsync("document.getElementById('saved-save-list').textContent === " + JsonSerializer.Serialize(WebUiText.VideoWords.Saved!.ListSaved), "the list's ★");
        Assert.True((await page.EvalAsync("document.getElementById('saved-save-list').disabled")).GetBoolean());
        Assert.Contains("save-list", _backend.SavedChanges);
        await page.WaitAsync("[...document.querySelectorAll('.yt-row .yt-title')].some(t => t.textContent.startsWith('▤ '))", "the saved list's row");
    }
}
