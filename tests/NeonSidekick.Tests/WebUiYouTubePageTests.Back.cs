using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The Video tab back after a gap, and its rows (2026-12-26, the last-10 review's #73, #77, #92 and #93), in headless Edge and offline: a video the
/// app no longer follows is handed back or stopped, a duplicated tab reconnects under its own id, YouTube's script coming late takes its failure
/// away, and a saved row keeps its element while another's place moves.
/// </summary>
public sealed partial class WebUiYouTubePageTests
{
    private const string Video = "aqz-KE-bpKQ";

    /// <summary>The page with <see cref="Video"/> loaded and playing, as its player's reports would say; YouTube's script given a minute.</summary>
    private async Task<HeadlessPage?> PlayingPageAsync(int state = 1)
    {
        Player.Dispose();
        _backend.VideoPlayer = new WebVideoPlayer(apiWaitMs: 60_000);
        if (await OwnerPageAsync() is not { } page)
        {
            return null;
        }

        Player.Play(new VideoRequest(Video));
        await page.WaitAsync("loaded && playingId === '" + Video + "'", "the load");
        await page.EvalAsync("window.__reports = []; (() => { const real = Neon.post; Neon.post = (p, b, o) => { if (p === '/api/youtube/report') window.__reports.push(JSON.parse(b.message).ev); return real(p, b, o); }; })()");
        await page.EvalAsync("send({ ev: 'state', id: '" + Video + "', state: " + state.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", position: 60, duration: 635, volume: 100, muted: false })");
        await page.WaitAsync("window.__reports.length === 1", "its report");
        return page;
    }

    /// <summary>A hello as a reconnect brings it.</summary>
    private static Task HelloAsync(HeadlessPage page, bool owner, bool open, string? offered = null) => page.EvalAsync(
        "source.dispatchEvent(new MessageEvent('hello', { data: JSON.stringify({ page, words, owner: " + (owner ? "true" : "false") + ", open: " + (open ? "true" : "false") + ", apiWaitMs: 60000, resume: "
        + (offered is null ? "null" : "{ videoId: '" + offered + "', start: 57, label: 'Resume it' }") + " }) }))");

    private const string Now = "[loaded, playing, playHereBtn.classList.contains('hidden'), resumeBtn.classList.contains('hidden'), window.__reports.filter(e => e === 'resumed').length].join(' ')";

    [WindowsTheory]   // #77
    [InlineData(1, true, true, null, "true true true true 0")]            // the app follows it still
    [InlineData(1, true, false, Video, "true true true true 1")]         // it let go of it: it plays on, handed back
    [InlineData(1, true, false, "dQw4w9WgXcQ", "false false true false 0")]   // another's offer: stopped, Resume
    [InlineData(1, true, false, null, "false false true true 0")]         // closed at the PC meanwhile
    [InlineData(2, true, false, Video, "false false true false 0")]      // paused here: Resume
    [InlineData(1, false, true, null, "false false false true 0")]        // another page plays: Play here
    public async Task BackAfterAGap_TheVideoStillPlaying_IsFollowed_HandedBack_OrStopped(int state, bool owner, bool open, string? offered, string expected)
    {
        if (await PlayingPageAsync(state) is not { } page)
        {
            return;
        }

        await HelloAsync(page, owner, open, offered);
        Assert.Equal(expected, await page.TextAsync(Now));
    }

    /// <summary>A playlist that went on to its next video over the gap is the same play still (2026-12-27, the last-10 review's #7).</summary>
    [WindowsTheory]
    [InlineData("PLlist0000000000000", "true true true true 1")]
    [InlineData("PLother000000000000", "false false true false 0")]
    public async Task BackAfterAGap_APlaylistOnItsNextVideo_IsToldByItsList(string offered, string expected)
    {
        if (await PlayingPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("dispatchLoad({ cmd: 'load', id: '" + Video + "', list: 'PLlist0000000000000', index: 2, start: 0, autoplay: true }); send({ ev: 'state', id: 'dQw4w9WgXcQ', state: 1, position: 3, duration: 212, volume: 100, muted: false })");
        await page.WaitAsync("playingId === 'dQw4w9WgXcQ' && playing", "the next video");
        await page.EvalAsync("source.dispatchEvent(new MessageEvent('hello', { data: JSON.stringify({ page, words, owner: true, open: false, apiWaitMs: 60000, resume: { videoId: '" + Video + "', playlistId: '" + offered + "', entry: 2, start: 57, label: 'Resume it' } }) }))");
        Assert.Equal(expected, await page.TextAsync(Now));
    }

    [WindowsFact]
    public async Task ADuplicatedTab_ReconnectsUnderItsOwnId()   // #92
    {
        const string First = "aaaaaaaaaaaaaaaaaaaaaa";
        using var original = Player.Attach(First, new string('1', 22), false, null, () => { });
        if (await SignedInAsync("/about") is not { } page)
        {
            return;
        }

        await page.EvalAsync("sessionStorage.setItem('neon.youtube.page', '" + First + "')");
        await page.GoAsync(Root + "video");
        await page.WaitAsync("hello && page !== '" + First + "'", "an id of its own");
        await page.EvalAsync("window.__urls = []; (() => { const E = window.EventSource; window.EventSource = function (u) { window.__urls.push(u); return new E(u); }; window.EventSource.CLOSED = 2; })()");
        await page.EvalAsync("source.onerror()");
        Assert.Equal("true", await page.TextAsync("String(window.__urls.length === 1 && new URL(window.__urls[0], location.href).searchParams.get('page') === page)"));
        await page.EvalAsync("source.onerror()");   // under its own id now: the browser's own reconnect does
        Assert.Equal(1, (await page.EvalAsync("window.__urls.length")).GetInt32());
    }

    [WindowsFact]
    public async Task YouTubesScript_ComingLate_TakesItsFailureAway()   // #93
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        Player.Play(new VideoRequest(Video));
        await page.WaitAsync("hintEl.textContent === words.failed", "the failure");
        await page.EvalAsync("core.apiReady = () => true; send({ ev: 'state', id: '" + Video + "', state: 1, position: 1, duration: 635, volume: 100, muted: false })");
        Assert.Equal("", await page.TextAsync("hintEl.textContent"));
    }

    [WindowsFact]
    public async Task ASavedRow_KeepsItsElement_AndItsArmedDelete_WhileAnothersPlaceMoves()   // #73
    {
        Saved(Bunny, Zoo, Song);
        if (await SignedInAsync("/video") is not { } page)
        {
            return;
        }

        const string AllRows = "[...document.querySelectorAll('.yt-row')]";
        await page.WaitAsync(AllRows + ".length === 3", "the three rows");
        await page.EvalAsync("window.__row = " + AllRows + "[1]; window.__row.querySelector('.yt-more').click(); window.__row.querySelector('.yt-delete').click(); " + AllRows + "[0].querySelector('.yt-more').focus()");
        Saved(Bunny with { Place = "at 1:15" }, Zoo, Song);
        await page.EvalAsync("savedPoller.now()");
        await page.WaitAsync(AllRows + "[0].querySelector('.yt-place').textContent === 'at 1:15'", "the place moved");
        Assert.True((await page.EvalAsync(AllRows + "[1] === window.__row && window.__row.querySelector('.yt-delete').classList.contains('armed')")).GetBoolean());
        Assert.True((await page.EvalAsync("document.activeElement === " + AllRows + "[0].querySelector('.yt-more')")).GetBoolean());

        // A move keeps the keyboard on the button that made it.
        await page.EvalAsync("window.__row.querySelectorAll('.yt-move')[1].focus(); window.__row.querySelectorAll('.yt-move')[1].click()");
        await page.WaitAsync(AllRows + ".map(r => r.dataset.id).join() === '" + Bunny.Id + "," + Song.Id + "," + Zoo.Id + "'", "moved down");
        Assert.True((await page.EvalAsync("document.activeElement === window.__row.querySelectorAll('.yt-move')[1]")).GetBoolean());
    }
}
