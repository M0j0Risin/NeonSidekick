using System.Net;
using NeonSidekick.App;
using NeonSidekick.Comfy;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/comfy doctor [--try]</c> at the screen (2026-12-13, the user's ask): the report in the transcript, the try's picture above it in the tests'
/// folder, Esc's cancel writing nothing, and Tools › Apps › ComfyUI's <c>d</c>.
/// </summary>
public partial class ChatScreenTests
{
    private const string ComfyDoctorGraph =
        "{\"3\":{\"class_type\":\"KSampler\",\"inputs\":{\"seed\":\"{{seed}}\"}},\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}},\"7\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{negative}}\"}}}";

    /// <summary>A stub ComfyUI for the doctor: the stats, an idle queue, both node classes known, and a run that serves a real PNG.</summary>
    private StubHttpMessageHandler ComfyDoctorServer(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? stats = null)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ComfyUrl = "http://comfy.lan:8188"; d.ComfyWorkflowsOffered = ["pony"]; });
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "pony.json"), ComfyDoctorGraph);
        var stub = new StubHttpMessageHandler()
            .Map("http://comfy.lan:8188/system_stats", stats ?? ((_, _) => Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK,
                "{\"system\":{\"comfyui_version\":\"0.3.40\",\"python_version\":\"3.12.1\"},\"devices\":[{\"name\":\"cuda:0 NVIDIA X : cudaMallocAsync\",\"vram_total\":2147483648,\"vram_free\":1073741824}]}"))))
            .Map("http://comfy.lan:8188/queue", HttpStatusCode.OK, "{\"queue_running\":[],\"queue_pending\":[]}")
            .Map("http://comfy.lan:8188/object_info/", HttpStatusCode.OK, "{\"KSampler\":{\"input\":{}},\"CLIPTextEncode\":{\"input\":{}}}")
            .Map("http://comfy.lan:8188/prompt", HttpStatusCode.OK, "{\"prompt_id\":\"p-1\"}")
            .Map("http://comfy.lan:8188/history/", HttpStatusCode.OK, "{\"p-1\":{\"outputs\":{\"9\":{\"images\":[{\"filename\":\"x.png\",\"subfolder\":\"\",\"type\":\"output\"}]}}}}")
            .Map("http://comfy.lan:8188/view", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, ImageFileTests.BlackPng(64, 48), "image/png")));
        _comfyClient = url => new ComfyClient(url, new HttpClient(stub), TimeSpan.FromMilliseconds(1));
        return stub;
    }

    [Fact]
    public async Task ComfyDoctor_WritesTheReport_TheServer_TheChecks_NothingSent()
    {
        var stub = ComfyDoctorServer();
        _console.Profile.Width = 160;
        PushLine("/comfy doctor");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ComfyText.DoctorTitle, output, StringComparison.Ordinal);
        Assert.Contains("ComfyUI 0.3.40 · Python 3.12.1", output);
        Assert.Contains("NVIDIA X · 1.0 of 2.0 GB VRAM free", output);
        Assert.Contains("on · 1 of 1 workflow offered", output);
        Assert.Matches(@"✓ pony\s+pony · text → image · 1024×1024\s+ok", output);
        Assert.Contains(stub.Requests, r => r.Uri.ToString().Contains("/object_info/KSampler", StringComparison.Ordinal));
        Assert.DoesNotContain(stub.Requests, r => r.Uri.ToString().Contains("/prompt", StringComparison.Ordinal));   // no --try: nothing run
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task ComfyDoctorTry_RunsOneSmall_KeepsAndShowsThePicture_TheTryRow()
    {
        var stub = ComfyDoctorServer();
        _console.Profile.Width = 160;
        PushLine("/comfy doctor --try");
        PushLine("/exit");

        string output = await RunAsync();

        string folder = Path.Combine(_dir, "comfy-test");
        string kept = Assert.Single(Directory.GetFiles(folder, "pony-*.png"));
        Assert.Matches(@"✓ try\s+pony · 512×512 · 8 steps\s+ran \d+\.\d s", output);
        Assert.Contains(ComfyText.DoctorChecking, output);
        Assert.Contains(stub.Requests, r => r.Uri.AbsolutePath.EndsWith("/prompt", StringComparison.Ordinal));
        Assert.Contains("└", output);
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public async Task ComfyDoctor_Esc_CancelsTheWait_WritesNothing()
    {
        var input = Scripted();
        ComfyDoctorServer(async (_, token) =>
        {
            // Asked: Esc while the doctor waits, then /exit at the idle line it comes back to.
            input.Push(Keys.Escape);
            PushLine("/exit");
            await Task.Delay(Timeout.Infinite, token);
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}");
        });
        PushLine("/comfy doctor");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.CancelledNotice, output);
        Assert.DoesNotContain(ComfyText.DoctorTitle, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheComfyTab_DRunsTheDoctor_ItsHintNamesIt()
    {
        ComfyDoctorServer();
        _console.Profile.Height = 60;
        _console.Profile.Width = 200;
        _geometry = new ScreenGeometry(() => null, () => 100);
        StepsWhenIdle(Line("/tools comfy"), Key(Keys.Char(ToolsText.ComfyDoctorKey)), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ToolsText.ComfyTabKeys, output, StringComparison.Ordinal);
        Assert.Contains(ComfyText.DoctorTitle, output, StringComparison.Ordinal);
    }
}
