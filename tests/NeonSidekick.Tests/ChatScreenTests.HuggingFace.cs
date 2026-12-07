using System.Net;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/hf</c> on the screen (2026-12-05, the Hugging Face plan): the list from a stubbed API, the repo page and its keys (Enter copies the quant,
/// open, ask; the id's copy went 2026-12-06), the tab's <c>filter=gguf</c>, F5, the no-pane notices and the cut search.
/// </summary>
public partial class ChatScreenTests
{
    private const string HfApi = "https://huggingface.co/api/models";
    private const string HfRepoId = "unsloth/Qwen3-8B-GGUF";

    private void HfFixture(bool pane = true)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _console.Profile.Width = 160;
        if (pane)
        {
            _geometry = new ScreenGeometry(() => null);
        }

        string list = "[" + string.Join(',',
            HfTestData.RepoJson(HfRepoId, ["Qwen3-8B-Q4_K_M.gguf", "Qwen3-8B-Q8_0.gguf", "mmproj-F16.gguf"]),
            HfTestData.RepoJson("bartowski/gemma-3-12b-GGUF", ["gemma-3-12b-Q4_K_M.gguf"], total: 12_000_000_000, arch: "gemma3")) + "]";
        string repo = "{\"id\":\"" + HfRepoId + "\",\"downloads\":1200,\"likes\":30,\"cardData\":{\"license\":\"apache-2.0\"},\"siblings\":["
            + "{\"rfilename\":\"Qwen3-8B-Q4_K_M.gguf\",\"size\":5000000000},{\"rfilename\":\"Qwen3-8B-Q8_0.gguf\",\"size\":8700000000},"
            + "{\"rfilename\":\"mmproj-F16.gguf\",\"size\":900000000},{\"rfilename\":\"README.md\",\"size\":2000}]}";
        _http.Map(HfApi + "/" + HfRepoId, HttpStatusCode.OK, repo);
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

    [Fact]
    public async Task HuggingFace_ThePane_ListsTheRepos_EnterOpens_EnterCopiesTheQuant_OOpens()
    {
        // 2026-12-06, the user's ask: Enter is the copy, q and c retired (typed, they start a find; Enter then steps it, copying nothing).
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Enter)),
            (HfText.CopiedQuant(HfRepoId + ":Q4_K_M", ollama: true), Key(Keys.Char('o'))),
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
        Assert.Contains("bartowski/gemma-3-12b-GGUF", output);
        Assert.Contains(HfText.Opening(HfRepoId), output);
        Assert.Contains("Qwen3-8B-Q8_0.gguf", output);
        Assert.Equal([HfRepoId + ":Q4_K_M"], _copied);
        Assert.Equal([HfHub.PageUrl(HfRepoId).AbsoluteUri], _openedUrls);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?search=qwen&filter=gguf", StringComparison.Ordinal));
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri == HfApi + "/" + HfRepoId + "?blobs=true");
        Assert.Empty(_chat.Requests);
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
    public async Task HuggingFace_ArrowsMoveTheCaret_F6StepsTheSort_FiveTimesBackToTrending()
    {
        // 2026-12-06, the user's asks: ←/→ move in the search (no longer the sort), F6 steps the sort and wraps.
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Left)),
            (null, Key(Keys.Left)),
            ("Search: qw▏en", Key(Keys.Char('x'))),
            ("Search: qwx▏en", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by downloads", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by likes", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by new", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by updated", Key(Keys.Key(ConsoleKey.F6))),
            (null, Key(Keys.Escape)),   // the search
            (null, Key(Keys.Escape)),   // the list
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.HintTyped, output);
        var sorts = _http.Requests.Select(r => r.Uri.AbsoluteUri).Where(u => u.StartsWith(HfApi + "?", StringComparison.Ordinal)).ToList();
        Assert.Contains(sorts, u => u.Contains("sort=downloads", StringComparison.Ordinal) && u.Contains("qwxen", StringComparison.Ordinal));
        Assert.Contains(sorts, u => u.Contains("sort=createdAt", StringComparison.Ordinal));
        Assert.Contains(sorts, u => u.Contains("sort=lastModified", StringComparison.Ordinal));
        Assert.Contains("sort=trendingScore", sorts.Last(u => u.Contains("qwxen", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task HuggingFace_WithFitMarks_OpensOnFits_AndNofitOpensOnWontFit()
    {
        // 2026-12-06, the user's ask: every /hf opens on fits (the server asked under the ceiling); /hf nofit on won't fit, its word out of the box.
        HfFixture();
        UseEmbedded(new FakeEmbeddedLlm { Gpu = 32L << 30 });
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Escape)),
            (null, Line("/hf nofit")),
            (HfText.NothingMatches(HfText.FitCycleTitle(HfFitChoice.NoFit)), Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        var searches = _http.Requests.Where(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).ToList();
        Assert.Contains("num_parameters=max%3A", searches[0].Uri.AbsoluteUri);
        Assert.DoesNotContain("num_parameters", searches[^1].Uri.AbsoluteUri);
        Assert.Contains("✅ fits (", output);
        Assert.DoesNotContain("Search: nofit", output);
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
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Char('a'))),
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
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Char('a'))),
            (HfText.AskOffNotice, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.AskOffNotice, output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task HuggingFace_Tab_DoesNothing_AndF5SearchesAgain()
    {
        HfFixture();
        var f5 = new ConsoleKeyInfo('\0', ConsoleKey.F5, shift: false, alt: false, control: false);
        HfSteps(
            (null, Line("/hf")),
            (HfRepoId + " ", Key(Keys.Tab)),
            (null, Key(f5)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        await RunAsync();

        var searches = _http.Requests.Where(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).Select(r => r.Uri.AbsoluteUri).ToList();
        // One tab since 2026-12-06 (the user's call: GGUF chat models only): Tab with no ghost asks nothing, F5 searches again.
        Assert.Equal(2, searches.Count);
        Assert.All(searches, s => Assert.Contains("filter=gguf", s));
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
}
