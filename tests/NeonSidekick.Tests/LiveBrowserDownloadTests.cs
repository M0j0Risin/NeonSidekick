using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The real Browser window's downloads (2026-12-31): the user's own and a driven page's into the profile's folder, never the user's Downloads. The proof of
/// WebView2's download calls, whose places in its tables no other test can check. It starts with a folder that can't be used as the window opens and can
/// a moment later (2027-01-01, the last-10 review's second series, its #19): the download that meets it is canceled, the next one saved.
/// </summary>
public sealed class LiveBrowserDownloadTests
{
    [BrowserWindowFact]
    public async Task TheWindowsDownloads_GoToTheProfile_TheUsersAndTheModels()
    {
        await using var site = new DownloadSite { SlowFor = TimeSpan.FromSeconds(4) };
        string profile = Path.Combine(Path.GetTempPath(), "NeonSidekick-download-test-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(profile, AppSettings.DownloadsFolderName);
        string id = Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(profile);
        File.WriteAllText(folder, "in the way");
        System.Collections.Concurrent.ConcurrentQueue<string> lines = [];
        void Seen(NeonSidekick.Diagnostics.DiagnosticEvent entry) => lines.Enqueue(entry.Message);
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Seen;
        var window = LiveBrowserWindow.Window;
        var driver = window.Driver!;
        bool planning = false;
        var gate = new BrowserDriveGate(url => url.AbsolutePath.Contains("refused", StringComparison.Ordinal) ? NavigationVerdict.Refuse : NavigationVerdict.Go,
            (_, _, _) => Task.FromResult(true), Saves: () => planning ? PageSaves.Refused(WebText.SavesNotWhilePlanning) : new PageSaves(LiveBrowserWindow.DownloadsOf(profile), 50_000_000));
        try
        {
            using (LiveBrowserWindow.UseProfile(profile))
            {
                try
                {
                    _ = window.BrowseAsync(site.Url("/file/none" + id + ".bin"), activate: false);
                    await Until(() => lines.Contains(BrowserText.DownloadNoFolder), "the refusal with no folder");
                    File.Delete(folder);

                    // The user's own: the folder tried again, into it under its own name; the one after goes there by itself. Nothing asked, the page goes on, the file in the profile.
                    _ = window.BrowseAsync(site.Url("/page/file/user" + id + ".bin"), activate: false);
                    await Until(() => File.Exists(Path.Combine(folder, "user" + id + ".bin")), "the user's download");
                    _ = window.BrowseAsync(site.Url("/file/next" + id + ".bin"), activate: false);
                    await Until(() => File.Exists(Path.Combine(folder, "next" + id + ".bin")), "the user's next download");

                    async Task<PageDownload> ClickAsync(string kind, string name, bool wait = true)
                    {
                        Assert.True(await driver.BeginAsync(gate, site.Url("/link/" + kind + "/" + name)));
                        _ = window.BrowseAsync(site.Url("/link/" + kind + "/" + name), activate: false);
                        await UntilAsync(async () => (await driver.StateAsync(CancellationToken.None)) is { Loading: false } s && s.Url.EndsWith("/" + name, StringComparison.Ordinal), "the page of " + name);
                        driver.EndAct();
                        var list = BrowserElements.ParseList(await driver.EvaluateAsync(BrowserScripts.List(all: true), CancellationToken.None))!;
                        var link = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(1, list.Items[0].Key), CancellationToken.None))!;
                        var state = (await driver.StateAsync(CancellationToken.None))!;
                        Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, link.X, link.Y), BrowserControl.SiteKey(site.Url("/")), state.Navigations, CancellationToken.None));
                        PageDownload? told = null;
                        await UntilAsync(async () =>
                        {
                            foreach (var download in (await driver.TakeEventsAsync(CancellationToken.None)).Downloads)
                            {
                                told = download;
                            }

                            return told is not null && (!wait || told.State != PageDownloadState.Running);
                        }, "the download of " + name);
                        return told!;
                    }

                    var saved = await ClickAsync("file", "model" + id + ".bin");
                    Assert.Equal((PageDownloadState.Saved, Path.Combine(folder, "model" + id + ".bin"), ""), (saved.State, saved.Path, saved.Why));
                    Assert.Equal(DownloadSite.BodyOf("model" + id + ".bin"), File.ReadAllText(saved.Path));
                    Assert.Equal("model" + id + "-2.bin", (await ClickAsync("file", "model" + id + ".bin")).Name);
                    Assert.Equal((PageDownloadState.Refused, WebText.SaveTooBig(90_000_000, 50_000_000)), await ClickAsync("big", "big" + id + ".bin") is var big ? (big.State, big.Why) : default);

                    planning = true;
                    Assert.Equal((PageDownloadState.Refused, WebText.SavesNotWhilePlanning), await ClickAsync("file", "plan" + id + ".bin") is var plan ? (plan.State, plan.Why) : default);
                    planning = false;

                    // Still coming when the reply ends: it goes on, and is whole.
                    var slow = await ClickAsync("slow", "slow" + id + ".bin", wait: false);
                    Assert.Equal(PageDownloadState.Running, slow.State);
                    Assert.True((await driver.StateAsync(CancellationToken.None))!.Downloading);
                    driver.End();
                    await Until(() => new FileInfo(Path.Combine(folder, "slow" + id + ".bin")) is { Exists: true, Length: 13_000 }, "the slow download after the drive");

                    Assert.Equal(["model" + id + "-2.bin", "model" + id + ".bin", "next" + id + ".bin", "slow" + id + ".bin", "user" + id + ".bin"],
                        Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
                    Assert.DoesNotContain(Directory.GetFiles(DownloadsFolder.Resolve()), f => f.Contains(id, StringComparison.Ordinal));
                }
                finally
                {
                    window.Close();
                }
            }
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Seen;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    Directory.Delete(profile, recursive: true);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(250);   // the browser still lets go of it
                }
            }
        }
    }

    private static Task Until(Func<bool> done, string what) => UntilAsync(() => Task.FromResult(done()), what);

    private static async Task UntilAsync(Func<Task<bool>> done, string what)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "waited for " + what);
            await Task.Delay(100);
        }
    }
}
