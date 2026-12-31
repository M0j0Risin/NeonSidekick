using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Office;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Unc;

namespace NeonSidekick.Tests;

/// <summary>
/// The UNC side of the 2026-10-22 path fixes: a whole drive judged by the folded path (review V8), the most specific share deciding a target's
/// access (J13), a network share's relative path in Windows' spelling on a Mac (H17). And the last-10 review's of 2026-12-31: a mention under a nested
/// share (#2), and no change to a read-only share through the one around it, by any name (#23).
/// </summary>
public sealed class UncGuardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public UncGuardTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Junction.DeleteTree(_dir); } catch { /* best effort */ }   // a recursive delete is refused on a junction
    }

    [WindowsTheory]
    [InlineData(@"C:\Temp\..")]
    [InlineData(@"C:\.")]
    [InlineData(@"C:\x\..\.")]
    public void AWholeDrive_IsJudgedFolded(string path) =>
        Assert.Equal(UncText.WholeDrive("C:"), new UncShareConfig { Path = path }.Problem);

    /// <summary>A read-only share nested in a read-write one is reached as itself, whichever name the call gave (review J13).</summary>
    [WindowsFact]
    public void TheMostSpecificShare_DecidesTheAccess()
    {
        string parent = Path.Combine(_dir, "data");
        string nested = Path.Combine(parent, "finance");
        Directory.CreateDirectory(nested);
        var catalog = new UncCatalog(
            [
                new UncNamedShare("data", new UncShareConfig { Path = parent, Access = "readwrite" }, "test"),
                new UncNamedShare("finance", new UncShareConfig { Path = nested }, "test"),
            ],
            []);
        var access = new UncAccess(() => catalog, new ManualTimeProvider());

        var found = access.Resolve("data", @"finance\q3.xlsx", out string relative, out string? error);
        Assert.Null(error);
        Assert.Equal("finance", found!.Name);
        Assert.Equal(Path.Combine(nested, "q3.xlsx"), relative);   // a full path under the nested share, which its sandbox takes
        Assert.NotNull(UncAccess.WriteRefusal(found, writesOn: true));

        // A sibling reached by ".." is no nested share: the named share keeps it (and its own sandbox refuses the climb).
        Assert.Equal("data", access.Resolve("data", @"..\other\x.txt", out _, out _)!.Name);
        Assert.Equal("data", access.Resolve("data", "plain.txt", out _, out _)!.Name);
    }

    [UnixFact]
    public void ANetworkSharesBackslashes_AreSeparators_Unix()
    {
        var share = new UncNamedShare("eng", new UncShareConfig { Path = "smb://fs01/eng" }, "test");
        Assert.Equal("reports/q3.md", UncAccess.ForFiles(share, @"reports\q3.md"));
        var local = new UncNamedShare("data", new UncShareConfig { Path = "/Users/me/data" }, "test");
        Assert.Equal(@"a\b.txt", UncAccess.ForFiles(local, @"a\b.txt"));   // a local folder's names may hold one
    }

    // ── A share nested in another (2026-12-31, the last-10 review's #2 and #23) ──

    private string Data => Path.Combine(_dir, "data");

    private string Finance => Path.Combine(Data, "finance");

    private string Work => Path.Combine(_dir, "work");

    private static UncNamedShare Share(string name, string path, string? access = null) => new(name, new UncShareConfig { Path = path, Access = access }, "test");

    private static void Put(string full, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    /// <summary>A folder link as this system makes one without a privilege: a junction, or a symlink on a Mac.</summary>
    private static void Link(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Junction.Make(link, target);
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
    }

    /// <summary><c>data</c>, readwrite, with a file and a folder of its own, and <c>finance</c>, read-only, in it.</summary>
    private void Nested()
    {
        Put(Path.Combine(Finance, "q3.txt"), "q3");
        Put(Path.Combine(Finance, "sub", "old.txt"), "old");
        Put(Path.Combine(Data, "notes.txt"), "own");
        Put(Path.Combine(Data, "sub", "one.txt"), "one");
        Put(Path.Combine(Work, "w.txt"), "w");
    }

    private Func<string, (string Name, object? Value)[], Task<string>> Tools(params UncNamedShare[] shares)
    {
        var catalog = new UncCatalog(shares, []);
        var time = new ManualTimeProvider();
        var settings = new AppSettingsData { UncTools = true, UncWrites = true };
        var tools = ChatScreen.UncTools(new UncAccess(() => catalog, time), new WorkingDirectory(() => Work, time), () => settings);
        return async (name, pairs) => ToolAnswers.Text(await tools.Single(tool => tool.Name == name).InvokeAsync(new AIFunctionArguments(pairs.ToDictionary(p => p.Name, p => p.Value))));
    }

    private static string[] Everything(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(folder, p) + (File.Exists(p) ? "=" + File.ReadAllText(p) : "")).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Every tool that changes a share, on the read-only share under <paramref name="at"/>, one of its names inside <c>data</c>: refused, nothing in it changed, and
    /// nothing taken from <c>data</c> either.
    /// </summary>
    private async Task NoToolChangesFinanceAsync(string at, params UncNamedShare[] shares)
    {
        var call = Tools(shares);
        var before = Everything(Finance);
        var own = File.ReadAllText(Path.Combine(Data, "notes.txt"));
        async Task Refused(string tool, params (string Name, object? Value)[] pairs)
        {
            string answer = await call(tool, [("share", "data"), .. pairs]);
            Assert.True(answer.StartsWith("Error", StringComparison.Ordinal), $"{tool} under {at}: {answer}");
            Assert.Equal(before, Everything(Finance));
            Assert.Equal(own, File.ReadAllText(Path.Combine(Data, "notes.txt")));
        }

        await Refused("unc_write", ("path", Path.Combine(at, "new.txt")), ("content", "x"));
        await Refused("unc_write", ("path", Path.Combine(at, "q3.txt")), ("content", "x"), ("mode", "overwrite"));
        await Refused("unc_patch", ("path", Path.Combine(at, "q3.txt")), ("old_text", "q3"), ("new_text", "q4"));
        await Refused("unc_create_directory", ("path", Path.Combine(at, "made")));
        await Refused("unc_delete", ("path", Path.Combine(at, "q3.txt")));
        await Refused("unc_delete", ("path", Path.Combine(at, "sub")));
        await Refused("unc_copy", ("from", "notes.txt"), ("to", Path.Combine(at, "new.txt")));
        await Refused("unc_copy", ("from", "sub"), ("to", Path.Combine(at, "sub")), ("overwrite", true));
        await Refused("unc_move", ("from", "notes.txt"), ("to", Path.Combine(at, "new.txt")));
        await Refused("unc_move", ("from", Path.Combine(at, "q3.txt")), ("to", "taken.txt"));
        await Refused("unc_put", ("from", "w.txt"), ("to", Path.Combine(at, "w.txt")));
        await Refused("unc_put", ("from", "w.txt"), ("to", Path.Combine(at, "q3.txt")), ("overwrite", true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANestedReadOnlyShare_TakesNoChange_ThroughTheOneAroundIt(bool full)
    {
        Nested();
        await NoToolChangesFinanceAsync(full ? Finance : "finance", Share("data", Data, "readwrite"), Share("finance", Finance));
    }

    [Fact]
    public async Task ANestedReadOnlyShare_TakesNoChange_ThroughALinkToIt_WhichCanStillGo()
    {
        Nested();
        Link(Path.Combine(Data, "way"), Finance);
        UncNamedShare[] shares = [Share("data", Data, "readwrite"), Share("finance", Finance)];
        await NoToolChangesFinanceAsync("way", shares);

        var before = Everything(Finance);
        string answer = await Tools(shares)("unc_delete", [("share", "data"), ("path", "way")]);
        Assert.False(answer.StartsWith("Error", StringComparison.Ordinal), answer);
        Assert.False(Path.Exists(Path.Combine(Data, "way")));
        Assert.Equal(before, Everything(Finance));
    }

    [WindowsFact]
    public async Task ANestedReadOnlyShare_TakesNoChange_ByItsShortName()
    {
        string nested = Path.Combine(Data, "finance department");
        Put(Path.Combine(nested, "q3.txt"), "q3");
        string shortName = "FINANC~1";
        if (!Directory.Exists(Path.Combine(Data, shortName)))
        {
            return;   // this volume makes no short names
        }

        var call = Tools(Share("data", Data, "readwrite"), Share("finance", nested));
        Assert.Equal(UncText.ReadOnlyShare("finance"), await call("unc_write", [("share", "data"), ("path", shortName + @"\new.txt"), ("content", "x")]));
        Assert.Equal(UncText.ReadOnlyShare("finance"), await call("unc_delete", [("share", "data"), ("path", shortName)]));
        Assert.Equal(["q3.txt=q3"], Everything(nested));
    }

    /// <summary>The read-only share's own root is a link: what it leads to is the share, by either name, and the link itself stays.</summary>
    [Fact]
    public async Task ANestedShareWhoseRootIsALink_TakesNoChange()
    {
        Nested();
        string root = Path.Combine(Data, "books");
        Link(root, Finance);
        UncNamedShare[] shares = [Share("data", Data, "readwrite"), Share("books", root)];
        await NoToolChangesFinanceAsync("finance", shares);
        await NoToolChangesFinanceAsync("books", shares);
        Assert.StartsWith("Error", await Tools(shares)("unc_delete", [("share", "data"), ("path", "books")]), StringComparison.Ordinal);
        Assert.True(Directory.Exists(root));
    }

    [Fact]
    public async Task AFolderThatHoldsAReadOnlyShare_IsNotDeletedMovedOrWrittenOver()
    {
        Nested();
        string deep = Path.Combine(Data, "sub", "deep");
        Put(Path.Combine(deep, "kept.txt"));
        Link(Path.Combine(Data, "way"), Path.Combine(Data, "sub"));
        var call = Tools(Share("data", Data, "readwrite"), Share("deep", deep));
        string held = UncText.HoldsReadOnlyShare("sub", "deep");
        Assert.Equal(held, await call("unc_delete", [("share", "data"), ("path", "sub")]));
        Assert.Equal(held, await call("unc_move", [("share", "data"), ("from", "sub"), ("to", "away")]));
        Assert.Equal(held, await call("unc_copy", [("share", "data"), ("from", "finance"), ("to", "sub"), ("overwrite", true)]));
        Assert.Equal(UncText.HoldsReadOnlyShare("way", "deep"), await call("unc_copy", [("share", "data"), ("from", "finance"), ("to", "way"), ("overwrite", true)]));
        Assert.Equal(["deep", Path.Combine("deep", "kept.txt") + "=x", "one.txt=one"], Everything(Path.Combine(Data, "sub")));

        // What lies beside the share is the parent's, and the folder may still be copied from.
        Assert.False((await call("unc_write", [("share", "data"), ("path", Path.Combine("sub", "two.txt")), ("content", "x")])).StartsWith("Error", StringComparison.Ordinal));
        Assert.False((await call("unc_copy", [("share", "data"), ("from", "sub"), ("to", "copied")])).StartsWith("Error", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(Data, "copied", "deep", "kept.txt")));
    }

    /// <summary>Two entries for one folder, one of them read-only: the one named decides, as ever.</summary>
    [Fact]
    public async Task TwoSharesForOneFolder_TheOneNamedDecides()
    {
        Nested();
        var call = Tools(Share("data", Data, "readwrite"), Share("look", Data));
        Assert.Equal(UncText.ReadOnlyShare("look"), await call("unc_write", [("share", "look"), ("path", "new.txt"), ("content", "x")]));
        string answer = await call("unc_write", [("share", "data"), ("path", "new.txt"), ("content", "x")]);
        Assert.False(answer.StartsWith("Error", StringComparison.Ordinal), answer);
        Assert.True(File.Exists(Path.Combine(Data, "new.txt")));
    }

    [Fact]
    public async Task ACopyInsideANestedReadWriteShare_IsDone_NamedThroughTheParent()
    {
        Nested();
        var call = Tools(Share("data", Data, "readwrite"), Share("finance", Finance, "readwrite"));
        string answer = await call("unc_copy", [("share", "data"), ("from", "finance/q3.txt"), ("to", "finance/q4.txt")]);
        Assert.False(answer.StartsWith("Error", StringComparison.Ordinal), answer);
        Assert.Equal("q3", File.ReadAllText(Path.Combine(Finance, "q4.txt")));
        Assert.Equal(UncText.CrossShare("q4.txt"), await call("unc_copy", [("share", "data"), ("from", "finance/q3.txt"), ("to", "q4.txt")]));
    }

    [WindowsFact]
    public async Task ACopyToAStream_SaysSo_NotThatItIsOnAnotherShare()
    {
        Nested();
        Assert.Equal(UncText.StreamPath("a.txt:x"), await Tools(Share("data", Data, "readwrite"))("unc_copy", [("share", "data"), ("from", "notes.txt"), ("to", "a.txt:x")]));
    }

    [Fact]
    public void AMentionUnderANestedShare_IsThatShares_ForAReadAlone()
    {
        Nested();
        var catalog = new UncCatalog([Share("data", Data, "readwrite"), Share("finance", Finance)], []);
        var access = new UncAccess(() => catalog, new ManualTimeProvider());
        foreach (string path in new[] { "@finance/q3.txt", "@finance", "\"finance/q3.txt\"", "@\"finance/q3.txt\"", "@" + Path.Combine(Finance, "q3.txt") })
        {
            Assert.Equal("finance", access.Resolve("data", path, out string relative, out string? error, mention: true)!.Name);
            Assert.Null(error);
            Assert.False(relative.StartsWith('@'), relative);
        }

        Assert.Equal("finance", access.Resolve(null, "@" + Path.Combine(Finance, "q3.txt"), out _, out _, mention: true)!.Name);
        Assert.Equal("data", access.Resolve("data", "@notes.txt", out string own, out _, mention: true)!.Name);
        Assert.Equal("@notes.txt", own);   // its sandbox finds the file, or one really so called
        Assert.Equal("data", access.Resolve("data", "@finance/q3.txt", out string written, out _)!.Name);
        Assert.Equal("@finance/q3.txt", written);   // a change keeps the name as written
    }

    [Fact]
    public async Task ALiteralAtName_IsReadAsItIs()
    {
        Nested();
        Put(Path.Combine(Data, "@notes.txt"), "literal");
        var call = Tools(Share("data", Data, "readwrite"), Share("finance", Finance));
        Assert.Contains("literal", await call("unc_read", [("share", "data"), ("path", "@notes.txt")]), StringComparison.Ordinal);
        Assert.StartsWith("q3.txt", await call("unc_read", [("share", "data"), ("path", "@finance/q3.txt")]), StringComparison.Ordinal);
    }

    /// <summary><c>open</c>, <c>read_office</c> and <c>read_pdf</c> with the full path of a file on a share behind the sign, and no share named.</summary>
    [Fact]
    public async Task TheOtherReaders_TakeAMentionedFullPath()
    {
        Nested();
        Put(Path.Combine(Finance, "plan.docx"), "no document");
        Put(Path.Combine(Finance, "plan.pdf"), "no pdf");
        var catalog = new UncCatalog([Share("data", Data, "readwrite"), Share("finance", Finance)], []);
        var time = new ManualTimeProvider();
        var access = new UncAccess(() => catalog, time);
        var files = new WorkingDirectory(() => Work, time);
        var settings = new AppSettingsData { UncTools = true };
        async Task<string> Ask(AIFunction tool, string path) => ToolAnswers.Text(await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["path"] = path })));

        var opened = new List<string>();
        await Ask(new OpenTool(files, opened.Add, access, () => settings), "@" + Path.Combine(Finance, "q3.txt"));
        Assert.Equal(Path.Combine(Finance, "q3.txt"), Assert.Single(opened));

        // Neither is a document, so the answer to the bare path is the one to match: the same file was reached.
        var office = new ReadOfficeTool(files, () => settings, access);
        string plan = Path.Combine(Finance, "plan.docx");
        Assert.Equal(await Ask(office, plan), await Ask(office, "@" + plan));
        Assert.DoesNotContain("nothing is at", await Ask(office, "@" + plan), StringComparison.Ordinal);
        var browser = new FakeHeadlessBrowser();
        var pdf = new ReadPdfTool(files, new PdfReading(browser, () => browser.Executable), () => settings, access);
        string paper = Path.Combine(Finance, "plan.pdf");
        Assert.Equal(await Ask(pdf, paper), await Ask(pdf, "@" + paper));
        Assert.DoesNotContain("nothing is at", await Ask(pdf, "@" + paper), StringComparison.Ordinal);
    }
}
