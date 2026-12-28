using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The page's side of uploads and 🎤 (2026-12-28, the last-10 review's #44 and #50): a retry carries its upload's own id and drops its chip when the
/// app has let it go; the audio says which photos go along and whether one more is on its way, and the page says when that one has landed or was ✕'d.
/// </summary>
public sealed partial class WebUiPageTests
{
    /// <summary>A photo still going up, as <c>pickFiles</c> makes it, whose upload never ends by itself.</summary>
    private const string APendingChip =
        "(() => { const c = { id: null, kind: 'picture', size: '', thumb: null, state: 'uploading', progress: 0.5 }; "
        + "c.done = new Promise(resolve => { c.settle = resolve; }); chips.push(c); window.__pending = c; drawChips(); })()";

    [WindowsFact]
    public async Task ARetriedUpload_CarriesTheSameId_AndAnotherPhotoItsOwn()   // #44
    {
        if (await AttachPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync(
            "(() => { window.__urls = []; const p = Object.getPrototypeOf(new XMLHttpRequest()); const open = p.open; "
            + "p.open = function (method, path, ...rest) { if (path.startsWith('/api/attach?')) __urls.push(new URL(path, location.href).searchParams.get('upload')); return open.call(this, method, path, ...rest); }; "
            + "window.__fail0 = 1; })()");
        byte[] pdf = "%PDF-1.4\n"u8.ToArray();
        await page.EvalAsync(Pick((pdf, "1.pdf", "application/pdf"), (pdf, "2.pdf", "application/pdf")));
        await page.WaitAsync("chips.length === 2 && chips.every(c => c.id)", "both landed");

        Assert.Equal("true,false", await page.TextAsync("[__urls[0] !== null && __urls[0] === __urls[1], __urls[1] === __urls[2]].join()"));
        Assert.Equal(2, _backend.UploadIds.Count);
        Assert.All(_backend.UploadIds, id => Assert.True(WebVideoPlayer.IsId(id), id));
    }

    [WindowsFact]
    public async Task AnUploadTheAppHasLetGo_LeavesTheRow_WithNoWord()   // #44
    {
        _backend.AttachReply = (_, _) => new WebAttachReply(200, null, null);
        if (await AttachPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync(Pick(("%PDF-1.4\n"u8.ToArray(), "1.pdf", "application/pdf")));
        await UntilAsync(() => !_backend.Attached.IsEmpty, "it went up");
        await page.WaitAsync("chips.length === 0", "its chip went");
        Assert.Equal("", await page.TextAsync(Message));
    }

    [WindowsTheory]
    [InlineData(false)]   // it lands
    [InlineData(true)]    // its ✕
    public async Task AListenEndedDuringAnUpload_SaysSoAtOnce_AndAgainOnceItIsOver(bool removed)   // #50
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        string listen = await StartedListenAsync(page, voice);
        await page.EvalAsync(APendingChip);
        await page.EvalAsync("listen.frames.push(new ArrayBuffer(8)); pumpChunks(listen); 0");
        await UntilAsync(() => voice.Chunks.Any(c => c.Settling == true && c.Attachments is { Count: 0 }), "the audio says a photo is on its way");

        await page.EvalAsync("document.getElementById('mic').click()");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "finish"), "the finish, with the photo still going up");
        Assert.True(voice.Ends.Single(e => e.How == "finish").Settling);
        await Task.Delay(300);
        Assert.DoesNotContain(voice.Ends, e => e.How == "chips");

        voice.Once = new WebReply(WebOutcome.TooMany);   // said again until the app has it
        await page.EvalAsync(removed ? "removeChip(window.__pending)" : "adoptChip(window.__pending, { id: 'landed1', kind: 'picture', size: '1 KB' }); window.__pending.settle()");
        await UntilAsync(() => voice.Ends.Count(e => e.How == "chips") == 2, "told, and told again");
        var told = voice.Ends.Last();
        Assert.Equal((listen, removed ? "" : "landed1"), (told.Listen, string.Join(",", told.Attachments!)));
    }

    /// <summary>The review of the fixes: a word that the photo has landed, lost on its way, is said again, or the app waits for nothing.</summary>
    [WindowsFact]
    public async Task AWordThatThePhotoLanded_LostOnItsWay_IsSaidAgain()   // #50
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        await StartedListenAsync(page, voice);
        await page.EvalAsync(APendingChip);
        await page.EvalAsync("listen.frames.push(new ArrayBuffer(8)); pumpChunks(listen); 0");
        await UntilAsync(() => voice.Chunks.Any(c => c.Settling == true), "a photo is on its way");
        await page.WaitAsync("!listen.posting", "answered");

        await page.EvalAsync("adoptChip(window.__pending, { id: 'landed1', kind: 'picture', size: '1 KB' }); window.__pending.settle(); 0");
        voice.Once = new WebReply(WebOutcome.TooMany);   // the finish that would have said so
        await page.EvalAsync("document.getElementById('mic').click()");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "chips"), "said again");
        Assert.Equal("landed1", string.Join(",", voice.Ends.First(e => e.How == "chips").Attachments!));
    }

    [WindowsFact]
    public async Task SilenceEndingAListen_StillTellsWhenThePhotoLanded_AndWithNoPhotoSaysNothing()   // #50
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, id))
        {
            return;
        }

        string first = await StartedListenAsync(page, voice);
        await page.EvalAsync("listen.frames.push(new ArrayBuffer(8)); pumpChunks(listen); 0");
        await UntilAsync(() => voice.Chunks.Any(c => c.Settling == false), "no photo on its way");
        PublishVoicePhase(id, first, "transcribing");
        await page.WaitAsync("listen.phase === 'transcribing'", "transcribing");
        await Task.Delay(300);
        Assert.Empty(voice.Ends);
        PublishVoicePhase(id, first, "sent");
        await page.WaitAsync("listen === null", "sent");

        string second = await StartedListenAsyncAgain(page, voice);
        await page.EvalAsync(APendingChip);
        await page.EvalAsync("listen.frames.push(new ArrayBuffer(8)); pumpChunks(listen); 0");
        await UntilAsync(() => voice.Chunks.Any(c => c.Settling == true), "one on its way");
        PublishVoicePhase(id, second, "transcribing");
        await page.WaitAsync("listen.phase === 'transcribing'", "transcribing");
        await page.EvalAsync("adoptChip(window.__pending, { id: 'landed2', kind: 'picture', size: '1 KB' }); window.__pending.settle()");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "chips" && e.Listen == second && e.Attachments!.Single() == "landed2"), "told");
    }
}
