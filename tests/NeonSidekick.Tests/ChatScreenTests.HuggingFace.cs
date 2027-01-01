using System.Net;
using NeonSidekick.Downloads;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/hf</c> on the screen (2026-12-05, the Hugging Face plan): the list from a stubbed API, the repo page and its keys (Enter copies the quant,
/// open, ask; the id's copy went 2026-12-06), the tab's <c>filter=gguf</c>, Alt+R, the no-pane notices and the cut search.
/// </summary>
public partial class ChatScreenTests
{
    private const string HfApi = "https://huggingface.co/api/models";
    private const string HfRepoId = "unsloth/Qwen3-8B-GGUF";

    private void HfFixture(bool pane = true, string? repoJson = null, string? listExtra = null)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        if (pane)
        {
            _geometry = new ScreenGeometry(() => null);
        }

        string list = "[" + string.Join(',',
            HfTestData.RepoJson(HfRepoId, ["Qwen3-8B-Q4_K_M.gguf", "Qwen3-8B-Q8_0.gguf", "mmproj-F16.gguf"], extra: listExtra),
            HfTestData.RepoJson("bartowski/gemma-3-12b-GGUF", ["gemma-3-12b-Q4_K_M.gguf"], total: 12_000_000_000, arch: "gemma3")) + "]";
        string repo = "{\"id\":\"" + HfRepoId + "\",\"downloads\":1200,\"likes\":30,\"cardData\":{\"license\":\"apache-2.0\"},\"siblings\":["
            + "{\"rfilename\":\"Qwen3-8B-Q4_K_M.gguf\",\"size\":5000000000},{\"rfilename\":\"Qwen3-8B-Q8_0.gguf\",\"size\":8700000000},"
            + "{\"rfilename\":\"mmproj-F16.gguf\",\"size\":900000000},{\"rfilename\":\"README.md\",\"size\":2000}]}";
        _http.Map(HfApi + "/" + HfRepoId, HttpStatusCode.OK, repoJson ?? repo);
        _http.Map(HfApi + "?", HttpStatusCode.OK, list);
        _http.Map("https://huggingface.co/" + HfRepoId + "/resolve/", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, HfTestData.Qwen35().Bytes())));
        _http.Map("https://huggingface.co/" + HfRepoId + "/raw/main/README.md", HttpStatusCode.OK, "# Qwen3 8B\nA small model.", "text/plain");
    }

    /// <summary>
    /// Steps for the pane, each waiting for its text to be drawn: the searches land in the background, so a key pushed while
    /// "Searching…" shows would be lost on the placeholder. A search's landing ends the wait, and the next wait checks again.
    /// </summary>
    private void HfSteps(params (string? Until, Action<ScriptedInput> Step)[] steps)
    {
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && _keys is not { PendingLine.IsCompleted: false }
                && (steps[next].Until is not { } until || _console.Output.Contains(until, StringComparison.Ordinal)))
            {
                steps[next++].Step(input);
            }
        };
    }

    private int HfSearches => _http.Requests.Count(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal));

    private const string HfCommit = "fc034cfff751157913579611efad8462ac1be606";

    // The fixture's repo with a commit and hashes, gated when asked.
    private static string HfInstallableJson(bool gated = false, string? sha = null) =>
        "{\"id\":\"" + HfRepoId + "\",\"sha\":\"" + HfCommit + "\",\"downloads\":1200,\"likes\":30," + (gated ? "\"gated\":\"auto\"," : "") + "\"siblings\":["
        + "{\"rfilename\":\"Qwen3-8B-Q4_K_M.gguf\",\"size\":5000000000" + (sha is null ? "" : ",\"lfs\":{\"sha256\":\"" + sha + "\",\"size\":5000000000}") + "}]}";

    /// <summary>
    /// A refused install says why, and stays (2026-12-31, the user's report: <i>Install…</i> on a gated model did nothing, its reason written on a
    /// pane that closed at once): on the quant's own page, and by Alt+I on the Files tab.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HuggingFace_ARefusedInstall_SaysWhy_AndStays(bool fromThePage)
    {
        HfFixture(repoJson: HfInstallableJson());   // no SHA-256
        UseEmbedded(new FakeEmbeddedLlm());
        bool Shown(string text) => _console.Output.Contains(text, StringComparison.Ordinal);
        (Func<bool>, Action<ScriptedInput>)[] install = fromThePage
            ? [(() => Shown("Qwen3-8B-Q4_K_M.gguf"), Key(Keys.Enter)), (() => Shown(HfText.InstallReviewRow), Key(Keys.Enter)), (() => Shown(HfText.InstallNoHash), Key(Keys.Escape))]
            : [(() => Shown("Qwen3-8B-Q4_K_M.gguf"), Key(Keys.Alt(HfText.InstallKey)))];
        HfStepsWhen(
        [
            (() => true, Line("/hf qwen")),
            (() => Shown(HfRepoId + " "), Key(Keys.Enter)),
            .. install,
            (() => Shown(HfText.InstallNoHash), Key(Keys.Escape)),   // the page
            (() => true, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")),
        ]);

        string output = await RunAsync();

        Assert.Contains(HfText.InstallNoHash, output);
        Assert.DoesNotContain(HfText.OpenTermsRow, output);   // the terms have nothing to do with it
    }

    /// <summary>
    /// A gated model (2026-12-31, the user's pick): refused, the page says what is missing and offers the repository's page; the terms accepted
    /// meanwhile, <i>Install…</i> asks again and the review page opens.
    /// </summary>
    [Fact]
    public async Task HuggingFace_AGatedInstall_NamesWhatIsMissing_ThenOpensOnceAccessIsGiven()
    {
        _settings.Update(d => d.HuggingFaceApiKey = "hf_test");
        bool open = false;
        static HttpResponseMessage NoAccess()
        {
            var refused = new HttpResponseMessage(HttpStatusCode.Forbidden);
            refused.Headers.TryAddWithoutValidation("X-Error-Code", "GatedRepo");
            return refused;
        }

        _http.Map("https://huggingface.co/" + HfRepoId + "/resolve/" + HfCommit + "/", (_, _) => Task.FromResult(
            open ? StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, [1]) : NoAccess()));
        HfFixture(repoJson: HfInstallableJson(gated: true, sha: new string('a', 64)));
        UseEmbedded(new FakeEmbeddedLlm());
        bool Shown(string text) => _console.Output.Contains(text, StringComparison.Ordinal);
        HfStepsWhen(
            (() => true, Line("/hf qwen")),
            (() => Shown(HfRepoId + " "), Key(Keys.Enter)),
            (() => Shown("Qwen3-8B-Q4_K_M.gguf"), Key(Keys.Enter)),
            (() => Shown(HfText.InstallReviewRow), Key(Keys.Enter)),
            (() => Shown(HfText.OpenTermsRow), input => input.Push(Keys.Down, Keys.Enter)),   // its page in the browser
            (() => _openedUrls.Count > 0, input =>
            {
                open = true;   // the terms accepted there
                input.Push(Keys.Enter);
            }),
            (() => Shown(HfText.NameRow.PadRight(HfText.InstallLabelWidth)), Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),   // the page
            (() => true, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.GatedNoAccess, output);
        Assert.Equal([HfHub.PageUrl(HfRepoId).AbsoluteUri], _openedUrls);
        Assert.Contains(HfText.NameRow.PadRight(HfText.InstallLabelWidth), output);
    }

    /// <summary>
    /// ⬇ install on a second quant of a repository your catalog holds (2026-12-11, review #5): the page starts from its name and shows Vision, Drafter
    /// and Sampling as the repository's, locked; the download line counts the runtime too (review #35). Esc writes nothing.
    /// </summary>
    [Fact]
    public async Task HuggingFace_InstallingASecondQuant_ShowsTheSharedRowsLocked_AndCountsTheRuntime()
    {
        string sha = new('a', 64), mmSha = new('c', 64);
        string repo = "{\"id\":\"" + HfRepoId + "\",\"sha\":\"fc034cfff751157913579611efad8462ac1be606\",\"downloads\":1200,\"likes\":30,\"siblings\":["
            + "{\"rfilename\":\"Qwen3-8B-Q4_K_M.gguf\",\"size\":5000000000,\"lfs\":{\"sha256\":\"" + sha + "\",\"size\":5000000000}},"
            + "{\"rfilename\":\"Qwen3-8B-Q8_0.gguf\",\"size\":8700000000,\"lfs\":{\"sha256\":\"" + new string('b', 64) + "\",\"size\":8700000000}},"
            + "{\"rfilename\":\"mmproj-F16.gguf\",\"size\":900000000,\"lfs\":{\"sha256\":\"" + mmSha + "\",\"size\":900000000}}]}";
        HfFixture(repoJson: repo);
        string models = Path.Combine(Path.GetTempPath(), "neon-hf-shared-" + Guid.NewGuid().ToString("N"));
        try
        {
            var embedded = UseEmbedded(new FakeEmbeddedLlm { ModelsDirectory = models, RuntimeBytes = 1_000_000_000 });
            EmbeddedLlm.EmbeddedCatalogFile.SaveYours(models, new EmbeddedLlm.CatalogRepoFile
            {
                Repository = HfRepoId,
                Revision = "fc034cfff751157913579611efad8462ac1be606",
                Display = "My Qwen",
                Card = "Qwen3",
                Mmproj = new EmbeddedLlm.CatalogFileEntry { Name = "mmproj-F16.gguf", Bytes = 900_000_000, Sha256 = mmSha },
                Builds = [new EmbeddedLlm.CatalogBuild { Id = "my-qwen-q8", Quant = "Q8_0", File = new EmbeddedLlm.CatalogFileEntry { Name = "Qwen3-8B-Q8_0.gguf", Bytes = 8_700_000_000, Sha256 = new string('b', 64) } }],
            });
            string before = File.ReadAllText(EmbeddedLlm.EmbeddedCatalogFile.YoursPath(models, HfRepoId));
            HfSteps(
                (null, Line("/hf qwen")),
                (HfRepoId + " ", Key(Keys.Enter)),
                ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Alt(HfText.InstallKey))),
                (HfText.SharedNote, Key(Keys.Escape)),   // the review page: nothing written
                (null, Key(Keys.Escape)),   // the page
                (null, Key(Keys.Escape)),   // the search
                (null, Key(Keys.Escape)),   // the list
                (null, Line("/exit")));

            string output = await RunAsync();

            Assert.Contains(HfText.NameRow.PadRight(HfText.InstallLabelWidth) + "My Qwen", output);
            Assert.Contains(HfText.VisionRow.PadRight(HfText.InstallLabelWidth) + "mmproj-F16.gguf", output);
            Assert.Contains(HfText.SamplingRow.PadRight(HfText.InstallLabelWidth) + "Qwen3", output);
            Assert.Contains("Download " + Speech.ModelStore.SizeLabel(5_000_000_000 + 900_000_000 + 1_000_000_000) + " to ", output);
            Assert.Equal(before, File.ReadAllText(EmbeddedLlm.EmbeddedCatalogFile.YoursPath(models, HfRepoId)));
            Assert.Empty(embedded.Installs);
        }
        finally
        {
            if (Directory.Exists(models))
            {
                Directory.Delete(models, recursive: true);
            }
        }
    }

    /// <summary>
    /// A second quant whose catalog names its plainly named drafter DFlash (2026-12-12 review #15): the review page's fit counts DFlash's draft
    /// context, as the Drafter row says, not MTP's from the file name.
    /// </summary>
    [Fact]
    public async Task HuggingFace_ASharedDFlashDrafter_IsCountedAsDFlash_OnTheReviewPage()
    {
        string sha = new('a', 64), mmSha = new('c', 64), drSha = new('e', 64);
        string repo = "{\"id\":\"" + HfRepoId + "\",\"sha\":\"fc034cfff751157913579611efad8462ac1be606\",\"downloads\":1200,\"likes\":30,\"siblings\":["
            + "{\"rfilename\":\"Qwen3-8B-Q4_K_M.gguf\",\"size\":5000000000,\"lfs\":{\"sha256\":\"" + sha + "\",\"size\":5000000000}},"
            + "{\"rfilename\":\"Qwen3-8B-Q8_0.gguf\",\"size\":8700000000,\"lfs\":{\"sha256\":\"" + new string('b', 64) + "\",\"size\":8700000000}},"
            + "{\"rfilename\":\"mmproj-F16.gguf\",\"size\":900000000,\"lfs\":{\"sha256\":\"" + mmSha + "\",\"size\":900000000}}]}";
        HfFixture(repoJson: repo);
        string models = Path.Combine(Path.GetTempPath(), "neon-hf-dflash-" + Guid.NewGuid().ToString("N"));
        try
        {
            UseEmbedded(new FakeEmbeddedLlm { ModelsDirectory = models });
            EmbeddedLlm.EmbeddedCatalogFile.SaveYours(models, new EmbeddedLlm.CatalogRepoFile
            {
                Repository = HfRepoId,
                Revision = "fc034cfff751157913579611efad8462ac1be606",
                Display = "My Qwen",
                Card = "Qwen3",
                Mmproj = new EmbeddedLlm.CatalogFileEntry { Name = "mmproj-F16.gguf", Bytes = 900_000_000, Sha256 = mmSha },
                Drafter = new EmbeddedLlm.CatalogDrafterEntry { Name = "drafter-Q8_0.gguf", Bytes = 300_000_000, Sha256 = drSha, Kind = "dflash" },
                Builds = [new EmbeddedLlm.CatalogBuild { Id = "my-qwen-q8", Quant = "Q8_0", File = new EmbeddedLlm.CatalogFileEntry { Name = "Qwen3-8B-Q8_0.gguf", Bytes = 8_700_000_000, Sha256 = new string('b', 64) } }],
            });
            HfSteps(
                (null, Line("/hf qwen")),
                (HfRepoId + " ", Key(Keys.Enter)),
                ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Alt(HfText.InstallKey))),
                (HfText.SharedNote, Key(Keys.Escape)),   // the review page: nothing written
                (null, Key(Keys.Escape)),   // the page
                (null, Key(Keys.Escape)),   // the search
                (null, Key(Keys.Escape)),   // the list
                (null, Line("/exit")));

            string output = await RunAsync();

            var effective = _settings.Current;
            string dflash = Speech.ModelStore.SizeLabel(EmbeddedFit.LoadBytes(5_000_000_000, 900_000_000, 300_000_000, effective, DraftKind.DFlash));
            string mtp = Speech.ModelStore.SizeLabel(EmbeddedFit.LoadBytes(5_000_000_000, 900_000_000, 300_000_000, effective, DraftKind.Mtp));
            Assert.NotEqual(dflash, mtp);
            Assert.Contains(HfText.DrafterRow.PadRight(HfText.InstallLabelWidth) + "DFlash · drafter-Q8_0.gguf", output);
            Assert.Contains(dflash + " ", output);
            // A whole size only (2026-12-18, the Mac pass: an MTP estimate of 7.6 GB was "found" in the free-space line's "37.6 GB free").
            Assert.DoesNotMatch(@"(?<![\d.])" + System.Text.RegularExpressions.Regex.Escape(mtp) + " ", output);
        }
        finally
        {
            if (Directory.Exists(models))
            {
                Directory.Delete(models, recursive: true);
            }
        }
    }

    /// <summary>
    /// ⬇ install on a catalogued quant (2026-12-12 review #18) marks it as its row does, the input layer llama.cpp keeps in system memory left out:
    /// a quant that fits only without its catalog cpuBytes installs with no 🚫 question.
    /// </summary>
    [Fact]
    public async Task HuggingFace_InstallingACataloguedQuant_LeavesOutItsInputLayer_LikeItsRow()
    {
        var model = EmbeddedModelCatalog.Models.First(m => m.Parts.Count <= 1 && m.CatalogCpuBytes is > 0);
        string repoId = model.Repository, file = EmbeddedModelCatalog.DiskName(model.Model);
        _settings.Update(d =>
        {
            d.TtsOutput = false;
            d.EmbeddedVramOnly = true;   // too big is 🚫, never 🐢
        });
        var effective = _settings.Current;
        long bytes = model.Model.Bytes, gpuOnly = bytes - model.CatalogCpuBytes!.Value;
        long gpu = Enumerable.Range(1, 16 * 256).Select(i => (long)i << 24)
            .First(g => EmbeddedFit.Mark(gpuOnly, effective, g, LlamaBackend.Cuda) != FitMark.WontFit && EmbeddedFit.Mark(bytes, effective, g, LlamaBackend.Cuda) == FitMark.WontFit);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        _http.Map(HfApi + "/" + repoId, HttpStatusCode.OK, HfTestData.RepoJson(repoId, [file]));   // first registered wins: no HfFixture
        _http.Map(HfApi + "?", HttpStatusCode.OK, "[" + HfTestData.RepoJson(repoId, [file]) + "]");
        var embedded = UseEmbedded(new FakeEmbeddedLlm { Gpu = gpu });
        string started = HfText.InstallStarted(model.Display + " " + model.Quant);
        HfStepsWhen(
            (() => true, Line("/hf " + repoId[(repoId.IndexOf('/', StringComparison.Ordinal) + 1)..])),
            (() => _console.Output.Contains(repoId + " ", StringComparison.Ordinal), Key(Keys.Enter)),
            (() => _console.Output.Contains(file, StringComparison.Ordinal), Key(Keys.Alt(HfText.InstallKey))),
            (() => embedded.Installs.Count > 0, Key(Keys.Escape)),   // the page, after Install only ran
            (() => true, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(started, output);
        Assert.DoesNotContain("Won't fit on this GPU", output);
        Assert.Equal([model.Id], embedded.Installs);
    }

    /// <summary>
    /// Install only whose start fails never says it started (2026-12-13, review #19: a continuation turned the fault into true).
    /// </summary>
    [Fact]
    public async Task HuggingFace_InstallOnlyThatFails_NeverSaysItStarted()
    {
        var model = EmbeddedModelCatalog.Models.First(m => m.Parts.Count <= 1);
        string repoId = model.Repository, file = EmbeddedModelCatalog.DiskName(model.Model);
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        _http.Map(HfApi + "/" + repoId, HttpStatusCode.OK, HfTestData.RepoJson(repoId, [file]));
        _http.Map(HfApi + "?", HttpStatusCode.OK, "[" + HfTestData.RepoJson(repoId, [file]) + "]");
        var embedded = UseEmbedded(new FakeEmbeddedLlm { ThrowOnDownloadAsk = 2 });   // the page's own ask passes, Install only's throws
        string started = HfText.InstallStarted(model.Display + " " + model.Quant);
        HfStepsWhen(
            (() => true, Line("/hf " + repoId[(repoId.IndexOf('/', StringComparison.Ordinal) + 1)..])),
            (() => _console.Output.Contains(repoId + " ", StringComparison.Ordinal), Key(Keys.Enter)),
            (() => _console.Output.Contains(file, StringComparison.Ordinal), Key(Keys.Alt(HfText.InstallKey))),
            (() => embedded.DrafterAsks.Count >= 2, Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.DoesNotContain(started, output);
        Assert.Contains(EmbeddedLlmText.InstallOnlyFailed("the disk went away"), output);
        Assert.Empty(embedded.Installs);
    }

    /// <summary>Any fault at Install only's start is said the same way, the pane kept (2026-12-13, review #5/#9: only a file fault was caught).</summary>
    [Fact]
    public async Task HuggingFace_InstallOnlyThatFaultsOtherwise_NeverSaysItStarted()
    {
        var model = EmbeddedModelCatalog.Models.First(m => m.Parts.Count <= 1);
        string repoId = model.Repository, file = EmbeddedModelCatalog.DiskName(model.Model);
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        _http.Map(HfApi + "/" + repoId, HttpStatusCode.OK, HfTestData.RepoJson(repoId, [file]));
        _http.Map(HfApi + "?", HttpStatusCode.OK, "[" + HfTestData.RepoJson(repoId, [file]) + "]");
        var embedded = UseEmbedded(new FakeEmbeddedLlm { ThrowOnDownloadAsk = 2, DownloadAskThrows = () => new InvalidOperationException("the queue broke") });
        string started = HfText.InstallStarted(model.Display + " " + model.Quant);
        HfStepsWhen(
            (() => true, Line("/hf " + repoId[(repoId.IndexOf('/', StringComparison.Ordinal) + 1)..])),
            (() => _console.Output.Contains(repoId + " ", StringComparison.Ordinal), Key(Keys.Enter)),
            (() => _console.Output.Contains(file, StringComparison.Ordinal), Key(Keys.Alt(HfText.InstallKey))),
            (() => embedded.DrafterAsks.Count >= 2, Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.DoesNotContain(started, output);
        Assert.Contains(EmbeddedLlmText.InstallOnlyFailed("the queue broke"), output);
        Assert.Empty(embedded.Installs);
    }

    /// <summary>
    /// Install only on a catalogued quant's page under a reply waits for the idle line (2026-12-11, review #25), as ▶ does: said in the pane,
    /// nothing installs under the reply, and it runs once the reply ends.
    /// </summary>
    [Fact]
    public async Task HuggingFace_InstallOnlyUnderAReply_WaitsForTheIdleLine()
    {
        var model = EmbeddedModelCatalog.Models.First(m => m.Parts.Count <= 1);
        string repoId = model.Repository, file = EmbeddedModelCatalog.DiskName(model.Model);
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        _http.Map(HfApi + "/" + repoId, HttpStatusCode.OK, HfTestData.RepoJson(repoId, [file]));   // first registered wins: no HfFixture
        _http.Map(HfApi + "?", HttpStatusCode.OK, "[" + HfTestData.RepoJson(repoId, [file]) + "]");
        var embedded = UseEmbedded(new FakeEmbeddedLlm());
        var input = Scripted();
        int installsUnderTheReply = -1;
        _chat.EnqueueText("One ", "two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 0 && installsUnderTheReply < 0)
            {
                PushLine(input, "/hf " + repoId[(repoId.IndexOf('/', StringComparison.Ordinal) + 1)..]);   // the repo's name: the rows keep ids holding it
                await UntilAsync(() => Output.Contains(repoId + " ", StringComparison.Ordinal), ct);
                input.Push(Keys.Enter);   // the repo's page
                await UntilAsync(() => input.Queued == 0 && Output.Contains(file, StringComparison.Ordinal), ct);
                input.Push(Keys.Enter);   // the quant's model page: Install, Install only
                input.Push(Keys.Down, Keys.Enter);   // Install only
                await UntilAsync(() => Output.Contains(DownloadText.AfterTheReply(DownloadText.ModelName(model.Display, model.Quant)), StringComparison.Ordinal), ct);
                installsUnderTheReply = embedded.Installs.Count;
                input.Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);   // the model page, the repo page, the search, the list
                await UntilAsync(() => input.Queued == 0, ct);
            }
        };
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0:
                    step++;
                    PushLine(input, "hello");
                    break;
                case 1:
                    if (embedded.Installs.Count > 0)
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        await RunAsync();

        Assert.Equal(0, installsUnderTheReply);
        Assert.Equal([model.Id], embedded.Installs);
    }

    [Fact]
    public async Task HuggingFace_ThePane_ListsTheRepos_EnterOpens_EnterCopiesTheQuant_OOpens()
    {
        // 2026-12-06, the user's ask: Enter is the copy, q and c retired (typed, they start a find; Enter then steps it, copying nothing).
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Enter)),
            (HfText.CopiedQuant(HfRepoId + ":Q4_K_M", ollama: true), Key(Keys.Alt('o'))),
            (null, Key(Keys.Char('q'))),
            (null, Key(Keys.Char('c'))),
            (null, Key(Keys.Enter)),
            (null, Key(Keys.Escape)),   // the find
            (null, Key(Keys.Escape)),   // the page
            (null, Key(Keys.Escape)),   // the search
            (null, Key(Keys.Escape)),   // the list
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.Title, output);
        Assert.Contains("bartowski", output);   // the owner in its own column since 2026-12-11
        Assert.Contains("gemma-3-12b-GGUF", output);
        Assert.Contains(HfText.Title + " · " + HfRepoId, output);   // the repo page itself; no "Opening …" line since 2026-12-07 (the user's ask)
        Assert.DoesNotContain("Opening " + HfRepoId, output);
        Assert.Contains("Qwen3-8B-Q8_0.gguf", output);
        Assert.Equal([HfRepoId + ":Q4_K_M"], _copied);
        Assert.Equal([HfHub.PageUrl(HfRepoId).AbsoluteUri], _openedUrls);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?search=qwen&filter=gguf", StringComparison.Ordinal));
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri == HfApi + "/" + HfRepoId + "?blobs=true");
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// The Files tab's order (2026-12-10, the user's ask, as /server's and the catalog's): the header, the settings row (KV and VRAM budget, no VRAM only),
    /// the table, the side files, then the legend at the bottom after a blank row.
    /// </summary>
    [Fact]
    public async Task HuggingFace_TheFilesTab_TheLegendAtTheBottom_TheSettingsRowWithoutVramOnly()
    {
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("mmproj-F16.gguf", Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        string frame = output[output.LastIndexOf(EmbeddedLlm.EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal)..];
        string settingsRow = frame[..frame.IndexOf('\n', StringComparison.Ordinal)];
        Assert.Contains(EmbeddedLlm.EmbeddedLlmText.VramBudgetButtonGlyph + " VRAM budget: ", settingsRow);
        Assert.DoesNotContain("VRAM only", settingsRow);
        // 🎚️ in the marks' column, as the legend's first glyph and /server's (2026-12-10, the user's ask): two cells in, one less than the gutter and a space.
        Assert.Contains("\n  " + EmbeddedLlm.EmbeddedLlmText.KvButtonGlyph + " KV: ", output);
        Assert.DoesNotContain("\n   " + EmbeddedLlm.EmbeddedLlmText.KvButtonGlyph, output);
        int heading = frame.IndexOf("Quant ", StringComparison.Ordinal);
        int side = frame.IndexOf("mmproj-F16.gguf", StringComparison.Ordinal);
        int other = frame.IndexOf(HfText.OtherName + " ", side, StringComparison.Ordinal);
        int legend = frame.IndexOf("No fit marks", StringComparison.Ordinal);   // the fixture's legend: no embedded support here
        Assert.True(heading > 0 && heading < side && side < other && other < legend, frame);
        string between = frame[frame.IndexOf('\n', other)..legend];
        Assert.Equal(2, between.Count(c => c == '\n'));   // one blank row before the legend
    }

    /// <summary>
    /// The Files tab's 🎯 slot (Alt+B) takes <c>fit</c> (2026-12-11, plan Items #3 and #4): typed over a saved 91 it compares at fit (the button lit, reading
    /// <c>fit</c>) and saves nothing; <c>9</c>, under the new minimum of 10, says the range and keeps the value.
    /// </summary>
    [Fact]
    public async Task HuggingFace_TheBudgetSlot_TakesFit_AndRefusesNine_SavingNothing()
    {
        HfFixture();
        _settings.Update(d => d.EmbeddedVramBudget = 91);
        static Action<ScriptedInput> Typed(string text) => input =>
        {
            input.Push(Keys.Alt('b'));
            for (int i = 0; i < 6; i++)
            {
                input.Push(Keys.Backspace);
            }

            foreach (char c in text)
            {
                input.Push(Keys.Char(c));
            }

            input.Push(Keys.Enter);
        };
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("mmproj-F16.gguf", Typed("9")),
            (EmbeddedLlm.EmbeddedVramBudget.Error, Typed("fit")),
            (EmbeddedLlm.EmbeddedLlmText.VramBudgetButton(EmbeddedLlm.EmbeddedVramBudget.Fit), Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(NeonSidekick.App.SettingsMenu.FieldName(NeonSidekick.App.SettingsField.EmbeddedVramBudget) + " " + EmbeddedLlm.EmbeddedVramBudget.Error + "; keeping 91.", output);
        Assert.Contains(EmbeddedLlm.EmbeddedLlmText.VramBudgetButton(EmbeddedLlm.EmbeddedVramBudget.Fit), output);
        Assert.Equal(91, _settings.Current.EmbeddedVramBudget);   // a comparison, never saved
    }

    /// <summary>Enter on a quant no tag names alone (NVFP4 beside NVFP4-ORIG) says so and copies nothing (2026-12-07, review #22).</summary>
    [Fact]
    public async Task HuggingFace_AQuantNoTagNamesAlone_EnterSaysSo_AndCopiesNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        const string id = "esatapedico/M-NVFP4-GGUF";
        _http.Map(HfApi + "/" + id, HttpStatusCode.OK, "{\"id\":\"" + id + "\",\"downloads\":10,\"likes\":1,\"siblings\":["
            + "{\"rfilename\":\"M-NVFP4.gguf\",\"size\":8000000000},{\"rfilename\":\"M-NVFP4-ORIG.gguf\",\"size\":9000000000}]}");
        _http.Map("https://huggingface.co/" + id + "/resolve/", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, HfTestData.Qwen35().Bytes())));
        _http.Map(HfApi + "?search=nvfp", HttpStatusCode.OK, "[" + HfTestData.RepoJson(id, ["M-NVFP4.gguf", "M-NVFP4-ORIG.gguf"]) + "]");
        HfSteps(
            (null, Line("/hf nvfp")),
            (id + " ", Key(Keys.Enter)),
            ("NVFP4 ORIG", Key(Keys.Enter)),   // the cursor on the first row, M-NVFP4.gguf
            (HfText.NoUniqueTag, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.NoUniqueTag, output);
        Assert.Empty(_copied);
    }

    [Fact]
    public async Task HuggingFace_ATieredQuant_EnterCopiesItsOwnTag()
    {
        // 2026-12-06, the user's pick: two NVFP4 files; the copy names HIGH's alone, with no Ollama hint.
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        const string id = "esatapedico/X-NVFP4-GGUF";
        _http.Map(HfApi + "/" + id, HttpStatusCode.OK, "{\"id\":\"" + id + "\",\"downloads\":10,\"likes\":1,\"siblings\":["
            + "{\"rfilename\":\"X-NVFP4-MTP-HIGH.gguf\",\"size\":8000000000},{\"rfilename\":\"X-NVFP4-MTP-VERY-HIGH.gguf\",\"size\":9000000000}]}");
        _http.Map("https://huggingface.co/" + id + "/resolve/", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, HfTestData.Qwen35().Bytes())));
        _http.Map(HfApi + "?search=nvfp", HttpStatusCode.OK, "[" + HfTestData.RepoJson(id, ["X-NVFP4-MTP-HIGH.gguf", "X-NVFP4-MTP-VERY-HIGH.gguf"]) + "]");
        string reference = id + ":NVFP4-MTP-HIGH";
        HfSteps(
            (null, Line("/hf nvfp")),
            (id + " ", Key(Keys.Enter)),
            ("NVFP4 VERY-HIGH", Key(Keys.Enter)),
            (HfText.CopiedQuant(reference, ollama: false), Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Equal([reference], _copied);
        Assert.Contains("NVFP4 HIGH ", output);
        Assert.DoesNotContain(reference + " (Ollama", output);
    }

    [Fact]
    public async Task HuggingFace_ArrowsMoveTheCaret_AltOStepsTheSort_SevenTimesBackToDownloads()
    {
        // 2026-12-06, the user's asks: ←/→ move in the search (no longer the sort), Alt+O steps the sort (F6 until 2026-12-13) and wraps; repo and model after updated
        // since 2026-12-08 (P8 Items #4 and #5).
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Left)),
            (null, Key(Keys.Left)),
            ("Search: qw▏en", Key(Keys.Char('x'))),
            ("Search: qwx▏en", Key(Keys.Alt('o'))),
            ("sorted by trending", Key(Keys.Alt('o'))),
            ("sorted by likes", Key(Keys.Alt('o'))),
            ("sorted by new", Key(Keys.Alt('o'))),
            ("sorted by updated", Key(Keys.Alt('o'))),
            ("sorted by repo", Key(Keys.Alt('o'))),
            ("sorted by model", Key(Keys.Alt('o'))),   // back to downloads
            (null, Key(Keys.Escape)),   // the search
            (null, Key(Keys.Escape)),   // the list
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.HintTyped, output);
        Assert.Contains("sorted by model", output);
        // Written into the search (2026-12-30, the user's ask), the word swapped where it stands, the caret after it.
        Assert.Contains("Search: qwxen sort:trending▏", output);
        Assert.Contains("Search: qwxen sort:downloads▏", output);
        var sorts = _http.Requests.Select(r => r.Uri.AbsoluteUri).Where(u => u.StartsWith(HfApi + "?", StringComparison.Ordinal)).ToList();
        Assert.Contains(sorts, u => u.Contains("sort=trendingScore", StringComparison.Ordinal) && u.Contains("qwxen", StringComparison.Ordinal));
        Assert.Contains(sorts, u => u.Contains("sort=createdAt", StringComparison.Ordinal));
        Assert.Contains(sorts, u => u.Contains("sort=lastModified", StringComparison.Ordinal));
        Assert.Contains("sort=downloads", sorts.Last(u => u.Contains("qwxen", StringComparison.Ordinal)));   // downloads first since 2026-12-07
    }

    [Fact]
    public async Task HuggingFace_Ask_DraftsTheQuestion_WhichSends()
    {
        HfFixture();
        _settings.Update(d => d.HuggingFaceTools = true);
        _chat.EnqueueText("Q4_K_M, with room for a long context.");
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Alt('a'))),
            (null, Key(Keys.Enter)),
            (null, Line("/exit")));

        await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Equal(HfText.AskQuant(HfRepoId), UserText(_chat.Requests[0]));
    }

    [Fact]
    public async Task HuggingFace_Ask_WithTheToolsOff_SaysSo_AndDraftsNothing()
    {
        HfFixture();
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Alt('a'))),
            (HfText.AskOffNotice, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.AskOffNotice, output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task HuggingFace_Tab_DoesNothing_AndAltRSearchesAgain()
    {
        HfFixture();
        var f5 = Keys.Alt('r');
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Tab)),
            (null, Key(f5)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        await RunAsync();

        var searches = _http.Requests.Where(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).Select(r => r.Uri.AbsoluteUri).ToList();
        // One tab since 2026-12-06 (the user's call: GGUF chat models only): Tab with no ghost asks nothing, Alt+R searches again (F5 until 2026-12-13).
        Assert.Equal(2, searches.Count);
        Assert.All(searches, s => Assert.Contains("filter=gguf", s));
    }

    /// <summary>A bare r or o types into the search (2026-12-13): the buttons are Alt+R and Alt+O, as on every pane that filters.</summary>
    [Fact]
    public async Task HuggingFace_ABareROrO_TypesIntoTheSearch()
    {
        HfFixture();
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Char('r'))),
            (null, Key(Keys.Char('o'))),
            ("Search: ro", Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("Search: ro", output);
        Assert.DoesNotContain("sorted by trending", output);
    }

    [Fact]
    public async Task HuggingFace_WithoutThePane_PrintsTheTopRows()
    {
        HfFixture(pane: false);
        PushLine("/hf qwen");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + HfRepoId, output);
        Assert.DoesNotContain("bartowski/gemma-3-12b-GGUF", output);   // the words filter the answer here too
        Assert.Equal(1, HfSearches);
        // No quant or fit mark on the printed line, and the search asks by downloads with no parameter ceiling (2026-12-07, the user's calls).
        string printed = output.Split('\n').First(l => l.Contains("  · " + HfRepoId, StringComparison.Ordinal));
        Assert.DoesNotContain("Q8_0", printed);
        Assert.DoesNotContain("Q4_K_M", printed);
        Assert.DoesNotContain("✅", printed);
        Assert.DoesNotContain("🚫", printed);
        var search = _http.Requests.Single(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).Uri.AbsoluteUri;
        Assert.Contains("sort=downloads", search);
        Assert.DoesNotContain("num_parameters", search);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A ghost's Tab near the length cap leaves the search whole and says it is full (2026-12-07, review #75).</summary>
    [Fact]
    public async Task HuggingFace_ATabNearTheCap_LeavesTheSearchWhole_WithANotice()
    {
        HfFixture();
        _console.Profile.Width = 240;   // room for the whole search row and its ghost
        string text = new string('q', App.HfMenu.FilterMaxLength - 5) + " @hau";
        HfSteps(
            (null, Line("/hf " + text)),
            ("Tab = @HauhauCS", Key(Keys.Tab)),   // the ghost drawn: the pane is up (the typed line holds @hau too)
            (HfText.SearchFull(App.HfMenu.FilterMaxLength), Key(Keys.Escape)),   // the search cleared
            (null, Key(Keys.Escape)),   // the list closed
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.SearchFull(App.HfMenu.FilterMaxLength), output);
        Assert.DoesNotContain(_http.Requests, r => r.Uri.AbsoluteUri.Contains("HauhauCS", StringComparison.Ordinal));
    }

    /// <summary>A sort step with no room for its word changes nothing and says the search is full, on the pane's top rule (2026-12-30).</summary>
    [Fact]
    public async Task HuggingFace_ASortStepNearTheCap_ChangesNothing_WithANotice()
    {
        HfFixture();
        _console.Profile.Width = 240;
        string text = new('q', App.HfMenu.FilterMaxLength - 5);
        HfSteps(
            (null, Line("/hf " + text)),
            ("Search: " + text, Key(Keys.Alt('o'))),
            (HfText.SearchFull(App.HfMenu.FilterMaxLength), Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        PaneMessage.AssertOnRule(Output, HfText.SearchFull(App.HfMenu.FilterMaxLength), "\nSearch: " + text + "▏");
        Assert.DoesNotContain("sort:", output);
        Assert.DoesNotContain(HfSearchUrls(), u => u.Contains("sort=trendingScore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HuggingFace_ALongSearch_IsCut_WithANotice()
    {
        HfFixture(pane: false);
        PushLine("/hf " + new string('q', App.HfMenu.FilterMaxLength + 30));
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(HfText.SearchCut(App.HfMenu.FilterMaxLength), output);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.Contains("search=" + new string('q', App.HfMenu.FilterMaxLength) + "&", StringComparison.Ordinal));
    }

    // ── The catalog fill, the local sorts and the opening sign (2026-12-08, P8 Items #1, #4 and #5; review fix #112) ──

    private const string HfMuseId = "unsloth/Muse-Glimmer-30B-GGUF";

    /// <summary>Steps each run once its condition holds (a count of requests, not only drawn text).</summary>
    private void HfStepsWhen(params (Func<bool> Ready, Action<ScriptedInput> Step)[] steps)
    {
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && _keys is not { PendingLine.IsCompleted: false } && steps[next].Ready())
            {
                steps[next++].Step(input);
            }
        };
    }

    private int HfReads(string id) => _http.Requests.Count(r => r.Uri.AbsoluteUri == HfApi + "/" + id + "?blobs=true");

    /// <summary>A catalog of two repos, Muse off the search's page and Qwen on it, with Muse's single-repo answer.</summary>
    private void HfCatalogFixture(params string[] installed)
    {
        HfFixture();
        var model = NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Models[0];
        UseEmbedded(new FakeEmbeddedLlm
        {
            Catalog = [model with { Id = "muse", Repository = HfMuseId }, model with { Id = "qwen", Repository = HfRepoId }],
        }.Installed(installed));
        _http.Map(HfApi + "/" + HfMuseId, HttpStatusCode.OK, HfTestData.RepoJson(HfMuseId, ["Muse-Glimmer-30B-Q4_K_M.gguf"], total: 30_000_000_000));
    }

    /// <summary><c>catalog</c> lists a catalog repo the loaded page lacks (P8 Item #1, the user's find), read once; Alt+R reads it again.</summary>
    [Fact]
    public async Task HuggingFace_Catalog_ListsACatalogRepoOffThePage_AndAltRReadsItAgain()
    {
        HfCatalogFixture();
        var f5 = Keys.Alt('r');
        HfStepsWhen(
            (() => true, Line("/hf catalog")),
            (() => _console.Output.Contains(HfName(HfMuseId) + " ", StringComparison.Ordinal), Key(f5)),
            (() => HfReads(HfMuseId) == 2 && HfSearches == 2, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfName(HfMuseId), output);
        Assert.Contains("2 of 3", output);   // the merged list counted: Qwen and gemma loaded, Muse added
        Assert.Equal(2, HfReads(HfMuseId));
        Assert.Equal(0, HfReads(HfRepoId));   // on the page already: never read alone
    }

    /// <summary><c>installed</c> lists an installed catalog repo that's off the page, and no catalog repo that isn't installed (P8 Item #1).</summary>
    [Fact]
    public async Task HuggingFace_Installed_ListsAnInstalledRepoOffThePage()
    {
        HfCatalogFixture("muse");
        HfStepsWhen(
            (() => true, Line("/hf installed")),
            (() => _console.Output.Contains(HfName(HfMuseId) + " ", StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("1 of 3", output);
        Assert.Equal(1, HfReads(HfMuseId));
    }

    /// <summary>Without the pane, <c>/hf catalog</c> prints the off-page catalog repo too (P8 Item #1).</summary>
    [Fact]
    public async Task HuggingFace_WithoutThePane_CatalogPrintsTheOffPageRepo()
    {
        HfCatalogFixture();
        _geometry = null;
        PushLine("/hf catalog");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · " + HfMuseId, output);
        Assert.Contains("  · " + HfRepoId, output);
        Assert.Equal(1, HfReads(HfMuseId));
    }

    /// <summary>The <c>repo</c> sort lists A→Z by id (P8 Item #4), asking the server by downloads.</summary>
    [Fact]
    public async Task HuggingFace_TheRepoSort_ListsAToZ()
    {
        HfFixture();
        HfStepsWhen(
            (() => true, Line("/hf")),
            (() => _console.Output.Contains(HfName(HfRepoId) + " ", StringComparison.Ordinal), Key(Keys.Alt('o'))),
            (() => HfSearches == 2, Key(Keys.Alt('o'))),
            (() => HfSearches == 3, Key(Keys.Alt('o'))),
            (() => HfSearches == 4, Key(Keys.Alt('o'))),
            (() => HfSearches == 5, Key(Keys.Alt('o'))),   // updated → repo
            (() => RepoOrdered(_console.Output), Key(Keys.Escape)),   // the search, its sort with it (2026-12-30)
            (() => HfSearches == 7, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.True(RepoOrdered(output));
        Assert.Contains("sort=downloads", _http.Requests.Last(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).Uri.AbsoluteUri);
    }

    private List<string> HfSearchUrls() =>
        [.. _http.Requests.Select(r => r.Uri.AbsoluteUri).Where(u => u.StartsWith(HfApi + "?", StringComparison.Ordinal))];

    /// <summary><c>/hf sort:likes</c> (2026-12-30, the user's ask) opens in that order on its first request; Tab completes a sort, which is asked for.</summary>
    [Fact]
    public async Task HuggingFace_ATypedSort_OpensSorted_AndTabCompletesOne()
    {
        HfFixture();
        HfStepsWhen(
            (() => true, Line("/hf qwen sort:likes")),
            (() => _console.Output.Contains("sorted by likes", StringComparison.Ordinal) && _console.Output.Contains(HfName(HfRepoId) + " ", StringComparison.Ordinal), Key(Keys.Escape)),
            (() => HfSearches == 2, input => { foreach (char c in "sort:m") { input.Push(Keys.Char(c)); } }),
            (() => _console.Output.Contains("sort:m▏", StringComparison.Ordinal), Key(Keys.Tab)),
            (() => _console.Output.Contains("sorted by model", StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("sort=likes", HfSearchUrls()[0]);
        Assert.Contains("Search: sort:model ▏", output);
        Assert.DoesNotContain(HfSearchUrls(), u => u.Contains("search=sort", StringComparison.Ordinal));
    }

    /// <summary>Without the pane the printed rows follow the sort too, and an unknown one lists nothing (2026-12-30).</summary>
    [Fact]
    public async Task HuggingFace_WithoutThePane_FollowsTheSort_AndRefusesAnUnknownOne()
    {
        HfFixture(pane: false);
        PushLine("/hf sort:repo");
        PushLine("/hf sort:foo");
        PushLine("/hf 900b");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.True(output.IndexOf("bartowski/gemma-3-12b-GGUF", StringComparison.Ordinal) is int first and >= 0 && first < output.IndexOf("  · " + HfRepoId, StringComparison.Ordinal));
        Assert.Contains(HfText.BadSort, output);
        Assert.Contains(HfText.NoneOfListed(2, "900b"), output);
        Assert.Equal(2, HfSearches);
    }

    // Where a caption legend's button is on the pane drawn last: a step clicking its middle, once.
    private Action<ScriptedInput> HfLegendClick(string title) => input =>
    {
        var lines = _console.Output.Split('\n');
        int top = Array.FindLastIndex(lines, l => l.EndsWith(ScreenPane.CloseGlyph, StringComparison.Ordinal));
        int row = Array.FindIndex(lines, top, l => l.Contains(title, StringComparison.Ordinal) && l.Contains(" · ", StringComparison.Ordinal));
        Assert.True(top >= 0 && row > top);
        _time.Advance(ScreenPane.ClickGrace + TimeSpan.FromMilliseconds(1));   // a click just after the rows changed is dropped
        input.PushClick(TextCells.Width(lines[row][..lines[row].IndexOf(title, StringComparison.Ordinal)]) + 1, 100 + row - top);
    };

    /// <summary>A click on 🔒 gated asks Hugging Face for the gated repos (2026-12-30: it said none matched, having looked at one page alone).</summary>
    [Fact]
    public async Task HuggingFace_AClickOnGated_AsksForThem_AndListsOneThatWasntLoaded()
    {
        Task? past = null;
        _settings.Update(d => d.HuggingFaceApiKey = "hf_test");   // the button shows only with a token (2026-12-31)
        // Ahead of the fixture's list, which answers for every other search.
        _http.Map(HfApi + "?filter=gguf&gated=true", HttpStatusCode.OK, "[" + HfTestData.RepoJson("google/gemma-gated-GGUF", ["gemma-Q4_K_M.gguf"], gated: "\"manual\"") + "]");
        HfFixture();
        _geometry = new ScreenGeometry(() => null, () => 100);
        HfStepsWhen(
            (() => true, Line("/hf")),
            (() => _console.Output.Contains(HfName(HfRepoId) + " ", StringComparison.Ordinal), input =>
            {
                HfLegendClick("🔒 gated")(input);
                // Past the typing pause, which the word waits out as a typed one does; the read sleeps meanwhile, so from beside it.
                past = Task.Run(async () =>
                {
                    for (int i = 0; i < 4000 && !Output.Contains("gemma-gated-GGUF ", StringComparison.Ordinal); i++)
                    {
                        await Task.Delay(5);
                        _time.Advance(TimeSpan.FromMilliseconds(100));
                    }
                });
            }),
            (() => _console.Output.Contains("gemma-gated-GGUF ", StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        await past!;
        Assert.Contains("Search: gated▏", output);
        Assert.Contains(HfSearchUrls(), u => u.Contains("gated=true", StringComparison.Ordinal));
        Assert.DoesNotContain("Nothing on Hugging Face matches", output);
    }

    /// <summary>Three clicks on the same button (2026-12-30, the user's pick): 🌗 all → ⛓️‍💥 uncensored → ⛓️ aligned → 🌗 all, the search following.</summary>
    [Fact]
    public async Task HuggingFace_TheUncensoredButton_StepsRoundItsThree()
    {
        HfFixture();
        _geometry = new ScreenGeometry(() => null, () => 100);
        int mark = 0;
        HfStepsWhen(
            (() => true, Line("/hf qwen")),
            (() => _console.Output.Contains(HfName(HfRepoId) + " ", StringComparison.Ordinal), HfLegendClick(HfText.AllTitle)),
            (() => _console.Output.Contains("Search: qwen uncensored▏", StringComparison.Ordinal), HfLegendClick(HfText.UncensoredTitle)),
            (() => _console.Output.Contains("Search: qwen aligned▏", StringComparison.Ordinal), i => { mark = _console.Output.Length; HfLegendClick(HfText.AlignedTitle)(i); }),
            (() => _console.Output[mark..].Contains("Search: qwen▏", StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.AllTitle, output[mark..]);
    }

    // After the last "sorted by repo" drawn, bartowski's row comes before unsloth's (the answer lists unsloth first).
    private static bool RepoOrdered(string output)
    {
        int at = output.LastIndexOf("sorted by repo", StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        string after = output[at..];
        int bartowski = after.IndexOf("gemma-3-12b-GGUF", StringComparison.Ordinal);
        int unsloth = after.IndexOf(HfName(HfRepoId), StringComparison.Ordinal);
        return bartowski >= 0 && unsloth > bartowski;
    }

    // A repo's name, as the list's own column shows it after the owner's (2026-12-11).
    private static string HfName(string id) => id[(id.IndexOf('/', StringComparison.Ordinal) + 1)..];

    /// <summary>While a repo's page is read, the list's title says so (2026-12-08, review fix #112); Esc there goes back to the list.</summary>
    [Fact]
    public async Task HuggingFace_WhileARepoOpens_TheTitleSaysSo_EscGoesBack()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        _geometry = new ScreenGeometry(() => null);
        var release = new TaskCompletionSource();
        const string slow = "unsloth/Slow-8B-GGUF";
        _http.Map(HfApi + "/" + slow, async (_, token) =>
        {
            await release.Task.WaitAsync(token);
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, HfTestData.RepoJson(slow, ["Slow-8B-Q4_K_M.gguf"]));
        });
        _http.Map(HfApi + "?search=slow", HttpStatusCode.OK, "[" + HfTestData.RepoJson(slow, ["Slow-8B-Q4_K_M.gguf"]) + "]");
        HfStepsWhen(
            (() => true, Line("/hf slow")),
            (() => _console.Output.Contains(slow + " ", StringComparison.Ordinal), Key(Keys.Enter)),
            (() => _console.Output.Contains(HfText.OpeningTitle, StringComparison.Ordinal), Key(Keys.Escape)),   // stops the read
            (() => true, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.OpeningTitle, output);
        Assert.DoesNotContain(HfText.Title + " · " + slow, output);   // the page never opened
    }

    /// <summary>A search cut at the cap never leaves half an emoji (2026-12-08, review fix #36: cut by UTF-16 index, a lone surrogate was sent).</summary>
    [Fact]
    public async Task HuggingFace_ASearchCutAtAnEmoji_DropsItWhole()
    {
        HfFixture(pane: false);
        string q = new('q', App.HfMenu.FilterMaxLength - 1);
        // Typed key by key: TestConsoleInput's PushText takes no character past 255 as a key.
        foreach (char c in "/hf " + q + "😀 tail")
        {
            _console.Input.PushKey(new ConsoleKeyInfo(c, char.IsAscii(c) ? (ConsoleKey)char.ToUpperInvariant(c) : 0, shift: false, alt: false, control: false));
        }

        _console.Input.PushKey(Keys.Enter);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(HfText.SearchCut(App.HfMenu.FilterMaxLength), output);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.Contains("search=" + q + "&", StringComparison.Ordinal));
    }

    /// <summary>
    /// The trending score (2026-12-11, the user's pick): the band under the list says <c>trending 1,210</c>, and the repo page's second line <c>🔥 1,210</c>
    /// after ♥, taken from the loaded list's row (the page's own read carries none).
    /// </summary>
    [Fact]
    public async Task HuggingFace_TheTrendingScore_IsInTheBand_AndOnTheRepoPage()
    {
        HfFixture(listExtra: "\"trendingScore\":1210.3");
        HfSteps(
            (null, Line("/hf qwen")),
            (HfText.TrendingWords(1210.3), Key(Keys.Enter)),
            (HfText.TrendingPart(1210.3), Key(Keys.Escape)),   // the page
            (null, Key(Keys.Escape)),   // the search
            (null, Key(Keys.Escape)),   // the list
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.LikesPart(30) + " · " + HfText.TrendingPart(1210.3), output);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.Contains("expand%5B%5D=trendingScore", StringComparison.Ordinal));
    }

    /// <summary>
    /// The repo page's header names the name's size beside the file's count when the header runs well past it (2026-12-12, the user's ask): the
    /// page's own read gives a 20B header for the 8B-named repo.
    /// </summary>
    [Fact]
    public async Task HuggingFace_TheRepoPage_SaysTheNamesSize_WhenTheFilesCountRunsPastIt()
    {
        HfFixture(repoJson: HfTestData.RepoJson(HfRepoId, ["Qwen3-8B-Q4_K_M.gguf"], total: 20_000_000_000));
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("20B parameters (the name says 8B)", output);
    }

    /// <summary>
    /// GGUFs under a plain <c>GGUF/</c> folder, one with the author's own quant name, show as quant rows with their sizes, never "No GGUF files
    /// here" (2026-12-12, the user's find: nerkyor's <c>…-MTP-DFlash2</c>).
    /// </summary>
    [Fact]
    public async Task HuggingFace_APlainFolder_AndACustomQuant_ShowAsQuants()
    {
        string repo = "{\"id\":\"" + HfRepoId + "\",\"downloads\":1200,\"likes\":30,\"cardData\":{\"license\":\"apache-2.0\"},\"siblings\":["
            + "{\"rfilename\":\"GGUF/Qwen3-8B-Q2LynnStyle-MTP.gguf\",\"size\":3000000000},{\"rfilename\":\"GGUF/Qwen3-8B-Q6_K.gguf\",\"size\":6600000000},"
            + "{\"rfilename\":\"README.md\",\"size\":2000}]}";
        HfFixture(repoJson: repo);
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q6_K.gguf", Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("Q2LynnStyle-MTP", output);
        Assert.Contains("Qwen3-8B-Q2LynnStyle-MTP.gguf", output);
        Assert.Contains("3.0 GB", output);
        Assert.DoesNotContain(HfText.NoGguf, output);
    }

    /// <summary>A repo the loaded list gives no score: the band and the page leave the part out, never 0.</summary>
    [Fact]
    public async Task HuggingFace_NoScore_NoTrendingPart()
    {
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.DoesNotContain("trending ", output);
        Assert.DoesNotContain("🔥", output);
    }
}
