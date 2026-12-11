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
        Assert.Contains("bartowski/gemma-3-12b-GGUF", output);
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
    public async Task HuggingFace_ArrowsMoveTheCaret_F6StepsTheSort_SevenTimesBackToDownloads()
    {
        // 2026-12-06, the user's asks: ←/→ move in the search (no longer the sort), F6 steps the sort and wraps; repo and model after updated
        // since 2026-12-08 (P8 Items #4 and #5).
        HfFixture();
        HfSteps(
            (null, Line("/hf qwen")),
            (HfRepoId + " ", Key(Keys.Left)),
            (null, Key(Keys.Left)),
            ("Search: qw▏en", Key(Keys.Char('x'))),
            ("Search: qwx▏en", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by trending", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by likes", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by new", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by updated", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by repo", Key(Keys.Key(ConsoleKey.F6))),
            ("sorted by model", Key(Keys.Key(ConsoleKey.F6))),   // back to downloads
            (null, Key(Keys.Escape)),   // the search
            (null, Key(Keys.Escape)),   // the list
            (null, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfText.HintTyped, output);
        Assert.Contains("sorted by model", output);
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

    /// <summary><c>catalog</c> lists a catalog repo the loaded page lacks (P8 Item #1, the user's find), read once; F5 reads it again.</summary>
    [Fact]
    public async Task HuggingFace_Catalog_ListsACatalogRepoOffThePage_AndF5ReadsItAgain()
    {
        HfCatalogFixture();
        var f5 = new ConsoleKeyInfo('\0', ConsoleKey.F5, shift: false, alt: false, control: false);
        HfStepsWhen(
            (() => true, Line("/hf catalog")),
            (() => _console.Output.Contains(HfMuseId + " ", StringComparison.Ordinal), Key(f5)),
            (() => HfReads(HfMuseId) == 2 && HfSearches == 2, Key(Keys.Escape)),   // the search
            (() => true, Key(Keys.Escape)),   // the list
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(HfMuseId, output);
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
            (() => _console.Output.Contains(HfMuseId + " ", StringComparison.Ordinal), Key(Keys.Escape)),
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
            (() => _console.Output.Contains(HfRepoId + " ", StringComparison.Ordinal), Key(Keys.Key(ConsoleKey.F6))),
            (() => HfSearches == 2, Key(Keys.Key(ConsoleKey.F6))),
            (() => HfSearches == 3, Key(Keys.Key(ConsoleKey.F6))),
            (() => HfSearches == 4, Key(Keys.Key(ConsoleKey.F6))),
            (() => HfSearches == 5, Key(Keys.Key(ConsoleKey.F6))),   // updated → repo
            (() => RepoOrdered(_console.Output), Key(Keys.Escape)),
            (() => true, Line("/exit")));

        string output = await RunAsync();

        Assert.True(RepoOrdered(output));
        Assert.Contains("sort=downloads", _http.Requests.Last(r => r.Uri.AbsoluteUri.StartsWith(HfApi + "?", StringComparison.Ordinal)).Uri.AbsoluteUri);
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
        int bartowski = after.IndexOf("bartowski/gemma-3-12b-GGUF", StringComparison.Ordinal);
        int unsloth = after.IndexOf(HfRepoId, StringComparison.Ordinal);
        return bartowski >= 0 && unsloth > bartowski;
    }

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
}
