using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// A video file on the Video tab in Edge (2026-11-12, the video-files plan), offline: the clip plays in the frame's own <c>&lt;video&gt;</c>
/// (YouTube's player hidden, its missing script never a failure for a file), its reports carry the token, the PC's pause reaches it, a close
/// empties it; a file gone and one with sound alone say so on the page and at the PC; a reload offers Resume, whose tap plays the file again.
/// </summary>
public sealed partial class WebUiYouTubePageTests
{
    // A fixture clip copied under a fresh folder (the test deletes what it plays).
    private static string FixtureCopy(string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "video", name), path);
        return path;
    }

    private async Task<HeadlessPage?> OwnerPageAsync()
    {
        if (await SignedInAsync("/video") is not { } page)
        {
            return null;
        }

        await page.WaitAsync("document.getElementById('hint').textContent.length > 0", "the tab's words");
        Assert.True(SpinWait.SpinUntil(() => Player.Owner is not null, TimeSpan.FromSeconds(10)), "the page never became the player");
        return page;
    }

    [WindowsFact]
    public async Task AFile_PlaysInTheTabsOwnVideo_Offline_DrivenFromThePc_AndAClose_EmptiesIt()
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        string clip = FixtureCopy("clip.webm");
        var request = VideoRequest.File(clip);
        Player.Play(request);

        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Playing } s && s.FileToken == request.FileToken, TimeSpan.FromSeconds(20)),
            "the file never reported playing: " + Player.Snapshot);
        Assert.False(await HiddenAsync(page, "#file"));
        Assert.True(await HiddenAsync(page, "#player"));
        Assert.False(await HiddenAsync(page, "#file-head"));
        Assert.Equal("clip.webm", await page.TextAsync("document.getElementById('file-name').textContent"));
        Assert.Equal(WebUiText.VideoWords.Files!.Tag, await page.TextAsync("document.getElementById('file-tag').textContent"));
        Assert.Contains(request.FileToken!, await page.TextAsync("document.getElementById('file').src"), StringComparison.Ordinal);

        // YouTube's script never loads offline (1.5 s here): no failure for a file.
        await Task.Delay(2000);
        Assert.NotEqual(VideoState.Failed, Player.Snapshot?.State);
        Assert.NotEqual(WebUiText.VideoWords.Failed, await page.TextAsync("document.getElementById('hint').textContent"));

        Assert.True(Player.Send(new VideoCommand(VideoCommandKind.Pause)));
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot?.State == VideoState.Paused, TimeSpan.FromSeconds(10)), "the pause never reached the file");

        Assert.True(Player.Close());
        await page.WaitAsync("!document.getElementById('file').getAttribute('src') && document.getElementById('file').classList.contains('hidden')", "the file's video emptied");
        Assert.Null(Player.FileOf(request.FileToken!));
    }

    /// <summary>
    /// Offline, a YouTube load left waiting for the API, then a file: the file plays and nothing replaces it. Its keys act (K pauses), but not
    /// typed into the saved filter; ⛶ fills the window with the file's video; a seek past the end ends it; a second file over the first reports
    /// nothing under the new token but its own.
    /// </summary>
    [WindowsFact]
    public async Task AFile_OverAWaitingYouTubeLoad_ItsKeysFillAndEnd_AndASecondFileOverIt()
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        Player.Play(new VideoRequest("aqz-KE-bpKQ"));   // offline: held in the core's pending, never loaded
        await Task.Delay(300);
        var request = VideoRequest.File(FixtureCopy("clip.webm"));
        Player.Play(request);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Playing } s && s.FileToken == request.FileToken, TimeSpan.FromSeconds(20)),
            "the file never played: " + Player.Snapshot);
        await page.EvalAsync("window.onYouTubeIframeAPIReady && window.onYouTubeIframeAPIReady()");   // the API arriving late loads nothing
        Assert.True(await HiddenAsync(page, "#player"));

        // K pauses the file; typed into the saved filter, it doesn't.
        await page.EvalAsync("document.getElementById('file').play()");
        await page.EvalAsync("window.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', bubbles: true }))");
        await page.WaitAsync("document.getElementById('file').paused", "K paused the file");
        await page.EvalAsync("document.getElementById('file').play()");
        await page.WaitAsync("!document.getElementById('file').paused", "the file playing again");
        await page.EvalAsync("(() => { const f = document.getElementById('saved-filter'); f.classList.remove('hidden'); f.focus(); f.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', bubbles: true })); })()");
        Assert.False((await page.EvalAsync("document.getElementById('file').paused")).GetBoolean());

        // A focused button keeps its own keys (2026-11-13): Space on ⛶ Fill window is the button's, never the player's pause.
        await page.WaitAsync("!document.getElementById('fill').classList.contains('hidden')", "the fill button");
        await page.EvalAsync("(() => { const b = document.getElementById('fill'); b.focus(); b.dispatchEvent(new KeyboardEvent('keydown', { key: ' ', bubbles: true, cancelable: true })); })()");
        Assert.False((await page.EvalAsync("document.getElementById('file').paused")).GetBoolean());
        await page.EvalAsync("document.getElementById('fill').blur()");

        // ⛶ Fill window takes the file's video, offline too.
        await page.WaitAsync("!document.getElementById('fill').classList.contains('hidden')", "the fill button");
        await page.EvalAsync("document.getElementById('fill').click()");
        await page.WaitAsync("document.body.classList.contains('yt-windowed') && document.getElementById('file').getBoundingClientRect().height > 100", "the file filling the window");

        // A seek past the end ends it.
        Assert.True(Player.Send(new VideoCommand(VideoCommandKind.Seek, 600)));
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot?.State == VideoState.Ended, TimeSpan.FromSeconds(10)), "no end: " + Player.Snapshot);

        // A second file: only its own reports, never the first's pause or emptying under its token.
        var second = VideoRequest.File(FixtureCopy("clip.mp4"));
        var seen = new List<VideoSnapshot?>();
        Player.Changed += s => { lock (seen) { seen.Add(s); } };
        Player.Play(second);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Playing } s && s.FileToken == second.FileToken, TimeSpan.FromSeconds(20)),
            "the second file never played: " + Player.Snapshot);
        lock (seen)
        {
            Assert.All(seen.Where(s => s is not null), s => Assert.Equal(second.FileToken, s!.FileToken));
            Assert.DoesNotContain(seen, s => s is { State: VideoState.Ended or VideoState.Paused });
        }
    }

    /// <summary>
    /// The page script's own rules (2026-11-13, the review's fixes): a seek in a file of unknown length (its duration Infinity, stubbed so
    /// the fixture's own length never races it) goes at once; a slider's stream of volume changes is one report; autoplay off reports ready
    /// (state 5) for play_video's wait; a refused autoplay reports not started and shows the tap hint.
    /// </summary>
    [WindowsFact]
    public async Task TheFilePage_SeeksAnUnknownLength_CoalescesVolume_ReportsReady_AndABlockedAutoplay()
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        var request = VideoRequest.File(FixtureCopy("clip.webm"));
        Player.Play(request);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Playing } s && s.FileToken == request.FileToken, TimeSpan.FromSeconds(20)),
            "the file never played: " + Player.Snapshot);

        // An unknown length: the seek goes at once, never parked for a durationchange that may not come.
        await page.EvalAsync("(() => { const v = document.getElementById('file'); v.pause(); Object.defineProperty(v, 'duration', { get: () => Infinity, configurable: true }); })()");
        Assert.True(Player.Send(new VideoCommand(VideoCommandKind.Seek, 1.5)));
        await page.WaitAsync("Math.abs(document.getElementById('file').currentTime - 1.5) < 0.3", "the seek in a file of unknown length");
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { } s && Math.Abs(s.Position - 1.5) < 0.5 && s.Duration == 0, TimeSpan.FromSeconds(10)),
            "the seek's report: " + Player.Snapshot);

        // Three volume changes in a row: one report, at the end.
        var volumes = new List<int>();
        void Seen(VideoSnapshot? s)
        {
            if (s is not null)
            {
                lock (volumes)
                {
                    volumes.Add(s.Volume);
                }
            }
        }

        Player.Changed += Seen;
        await page.EvalAsync("(() => { const v = document.getElementById('file'); v.volume = 0.1; v.volume = 0.2; v.volume = 0.3; })()");
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot?.Volume == 30, TimeSpan.FromSeconds(10)), "the volume's report: " + Player.Snapshot);
        await Task.Delay(500);
        Player.Changed -= Seen;
        lock (volumes)
        {
            Assert.DoesNotContain(10, volumes);
            Assert.DoesNotContain(20, volumes);
        }

        // Autoplay off: ready, state 5, so play_video's wait ends at once.
        var paused = VideoRequest.File(FixtureCopy("clip.mp4"), autoplay: false);
        Player.Play(paused);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Cued } s && s.FileToken == paused.FileToken, TimeSpan.FromSeconds(10)),
            "no ready report: " + Player.Snapshot);

        // A refused autoplay (the page's play() rejected, as a phone's is): not started, and the tap hint.
        await page.EvalAsync("HTMLMediaElement.prototype.play = function () { return Promise.reject(new DOMException('no', 'NotAllowedError')); }");
        var blocked = VideoRequest.File(FixtureCopy("clip.webm"));
        Player.Play(blocked);
        await page.WaitAsync("document.getElementById('hint').textContent === " + JsonSerializer.Serialize(WebUiText.VideoWords.TapToStart), "the tap hint");
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Unstarted } s && s.FileToken == blocked.FileToken, TimeSpan.FromSeconds(10)),
            "no blocked report: " + Player.Snapshot);
    }

    /// <summary>
    /// A muted autoplay retry belongs to its own file (2026-11-14, the review's #57): the last file's retry aborted once another file is
    /// loaded (a new src aborts it) never reports the new one refused, so no tap hint shows for a file that was never refused.
    /// </summary>
    [WindowsFact]
    public async Task AnAbortedRetry_OfTheFileReplaced_NeverReportsTheNewOneRefused()
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        // The first play is refused, which asks the muted retry; every later play is held for the test to answer.
        await page.EvalAsync("""
            (() => {
              window.__plays = [];
              let n = 0;
              HTMLMediaElement.prototype.play = function () {
                n++;
                if (n === 1) return Promise.reject(new DOMException('no', 'NotAllowedError'));
                return new Promise((resolve, reject) => window.__plays.push({ resolve, reject }));
              };
            })()
            """);
        var first = VideoRequest.File(FixtureCopy("clip.webm"));
        Player.Play(first);
        await page.WaitAsync("window.__plays.length === 1", "the first file's muted retry asked");

        var second = VideoRequest.File(FixtureCopy("clip.mp4"));
        Player.Play(second);
        await page.WaitAsync("window.__plays.length === 2", "the second file's play asked");
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: not VideoState.Opening } s && s.FileToken == second.FileToken, TimeSpan.FromSeconds(20)),
            "the second file never reported: " + Player.Snapshot);

        await page.EvalAsync("window.__plays[0].reject(new DOMException('aborted', 'AbortError'))");
        await Task.Delay(500);

        Assert.NotEqual(WebUiText.VideoWords.TapToStart, await page.TextAsync("document.getElementById('hint').textContent"));
        Assert.False(Player.Snapshot is { NeedsTap: true });
        Assert.Equal(second.FileToken, Player.Snapshot?.FileToken);
    }

    [WindowsFact]
    public async Task AFileGone_AndOneWithSoundAlone_SaySo_OnThePageAndAtThePc()
    {
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        string gone = FixtureCopy("clip.mp4");
        File.Delete(gone);
        var request = VideoRequest.File(gone);
        Player.Play(request);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot?.Error == VideoFile.GoneCode, TimeSpan.FromSeconds(20)), "no gone error: " + Player.Snapshot);
        await page.WaitAsync("document.getElementById('message').textContent === " + JsonSerializer.Serialize(WebUiText.VideoWords.Files!.Gone), "the gone file's words");

        var sound = VideoRequest.File(FixtureCopy("sound.mp4"));
        Player.Play(sound);
        // No picture is a flag on the snapshot (2026-11-13), never an error: the file plays on, and status says so after its state line.
        // Past Opening too (2026-12-01, three CI failures): the flag can come while it still opens, when status says only "Opening …".
        VideoSnapshot? flagged = null;
        Assert.True(SpinWait.SpinUntil(() => (flagged = Player.Snapshot) is { NoPicture: true, Error: null, State: not VideoState.Opening } s && s.FileToken == sound.FileToken,
            TimeSpan.FromSeconds(20)), "no no-picture flag past Opening: " + Player.Snapshot);
        Assert.Contains(VideoText.NoPictureNote("sound.mp4"), VideoText.FileStatus(flagged), StringComparison.Ordinal);
        await page.WaitAsync("document.getElementById('message').textContent === " + JsonSerializer.Serialize(WebUiText.VideoWords.Files!.NoPicture), "the sound-only file's words");
    }

    [WindowsFact]
    public async Task AReload_OffersTheFile_AndResumePlaysItAgain()
    {
        // YouTube's script given a minute (as AReload_KeepsThePagesId_AndShowsResume_NotPlayHere): a file never waits on it anyway.
        Player.Dispose();
        _backend.VideoPlayer = new WebVideoPlayer(apiWaitMs: 60_000);
        if (await OwnerPageAsync() is not { } page)
        {
            return;
        }

        var request = VideoRequest.File(FixtureCopy("clip.mp4"));
        Player.Play(request);
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: VideoState.Playing or VideoState.Paused or VideoState.Ended } s && s.FileToken == request.FileToken,
            TimeSpan.FromSeconds(20)), "the MP4 never played: " + Player.Snapshot);
        Player.Send(new VideoCommand(VideoCommandKind.Pause));
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot?.State == VideoState.Paused, TimeSpan.FromSeconds(10)));

        // The fixture is 3 s, which the saved videos' rule counts as seen to its end: the page's report of a longer file's place, as it would send.
        // The page's own reports stopped first (2026-12-01, three CI failures): it reports every second, and on a slow runner its next tick
        // (the clip's real place, near its end) landed after this one, so the reload found nothing to resume. The reload brings the script back.
        await page.EvalAsync("report = async () => {}");
        await Task.Delay(1500);   // a report already posted lands first
        Player.Report(Player.Owner!,"{\"ev\":\"state\",\"file\":\"" + request.FileToken + "\",\"title\":\"clip.mp4\",\"state\":2,\"position\":200,\"duration\":600,\"volume\":100,\"muted\":false}", null);
        Assert.Equal(200, Player.Snapshot?.Position);

        await page.EvalAsync("source.close()");
        // Checked (it wasn't): a stream still attached makes the reload a duplicated tab, which is offered nothing.
        Assert.True(SpinWait.SpinUntil(() => Player.Streams == 0, TimeSpan.FromSeconds(20)), "the closed stream stayed attached: " + Player.Streams);
        Assert.Equal(200, Player.Snapshot?.Position);
        await page.GoAsync(Root + "video");
        await page.WaitAsync("!document.getElementById('resume').classList.contains('hidden')", "the Resume button", 20);
        Assert.Equal("Resume \"clip.mp4\" at 3:17", await page.TextAsync("document.getElementById('resume').textContent"));
        Assert.NotNull(Player.FileOf(request.FileToken!));

        await page.EvalAsync("document.getElementById('resume').click()");
        // Resumed at 3:17 of a 3 s clip: held to its end, so it reports ended or paused there; reported under its token either way.
        Assert.True(SpinWait.SpinUntil(() => Player.Snapshot is { State: not VideoState.Opening } s && s.FileToken == request.FileToken, TimeSpan.FromSeconds(20)),
            "the resumed file never reported: " + Player.Snapshot);
        Assert.False(await HiddenAsync(page, "#file"));
    }
}
