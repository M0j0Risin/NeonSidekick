using System.Net;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/hf</c> on the screen (2026-12-05, the Hugging Face plan): the list from a stubbed API, the repo page and its keys (copy the quant,
/// copy the id, open, ask), the tab's <c>filter=gguf</c>, F5, the no-pane notices and the cut search.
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
    public async Task HuggingFace_ThePane_ListsTheRepos_EnterOpens_QCopiesTheQuant_CCopiesTheId_OOpens()
    {
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Enter)),
            ("Qwen3-8B-Q4_K_M.gguf", Key(Keys.Char('q'))),
            (HfText.CopiedQuant(HfRepoId + ":Q4_K_M"), Key(Keys.Char('c'))),
            (HfText.CopiedId(HfRepoId), Key(Keys.Char('o'))),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Key(Keys.Escape)),
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.Title, output);
        Assert.Contains("bartowski/gemma-3-12b-GGUF", output);
        Assert.Contains(HfText.Opening(HfRepoId), output);
        Assert.Contains("Qwen3-8B-Q8_0.gguf", output);
        Assert.Equal([HfRepoId + ":Q4_K_M", HfRepoId], _copied);
        Assert.Equal([HfHub.PageUrl(HfRepoId).AbsoluteUri], _openedUrls);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?search=qwen&filter=gguf", StringComparison.Ordinal));
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri == HfApi + "/" + HfRepoId + "?blobs=true");
        Assert.Empty(_chat.Requests);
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
