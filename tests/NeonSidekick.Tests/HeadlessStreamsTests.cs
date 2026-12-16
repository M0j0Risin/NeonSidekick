using System.Text;
using NeonSidekick.App;

namespace NeonSidekick.Tests;

/// <summary>Headless's stdin and stderr picked by what each is (2026-11-22, the review's #4 and #121).</summary>
public class HeadlessStreamsTests
{
    [Fact]
    public void ARedirectedStdin_IsReadAsUtf8_AConsoleOne_IsTheConsolesAfterTheWideSwitch()
    {
        using var piped = HeadlessStreams.Input(redirected: true, () => new MemoryStream(Encoding.UTF8.GetBytes("é ü 漢字")), () => throw new InvalidOperationException("not the console"));
        Assert.Equal("é ü 漢字", piped.ReadToEnd());

        var console = new StringReader("typed");
        bool widened = false;
        Assert.Same(console, HeadlessStreams.Input(redirected: false, () => throw new InvalidOperationException("not the pipe"), () => console, () => widened = true));
        Assert.True(widened);

        // A console that refuses the switch keeps its own code page: still the console's reader, never a crash.
        Assert.Same(console, HeadlessStreams.Input(redirected: false, () => Stream.Null, () => console, () => throw new IOException("refused")));
    }

    [Fact]
    public void Stderr_IsUtf8_WhenRedirectedOrPinned_ElseTheConsoles()
    {
        var bytes = new MemoryStream();
        var console = new StringWriter();

        var utf8 = HeadlessStreams.Error(redirected: false, outputPinned: true, () => bytes, () => console);
        utf8.Write("漢字");
        Assert.Equal("漢字", Encoding.UTF8.GetString(bytes.ToArray()));

        var plain = HeadlessStreams.Error(redirected: false, outputPinned: false, () => throw new InvalidOperationException("not the raw stream"), () => console);
        plain.Write("x");
        Assert.Equal("x", console.ToString());
    }

    /// <summary>
    /// A one-shot run's stdout is its answer alone (2026-12-16, the Mac pass): the app itself is started, since the stray lines came from <c>Program</c>,
    /// before the run takes the log over (<c>[Settings] Loading profile…</c>, and a Mac's <c>[Viewer] Ancestors…</c>). A warning from there, a corrupt
    /// profile's, is still said, on stderr.
    /// </summary>
    [Theory]
    [InlineData(false, "--prompt", "/prompts")]
    [InlineData(true, "--prompt", "/prompts")]
    [InlineData(true, "--headless", "--quiet")]
    public async Task AHeadlessRunsStdout_IsItsAnswerAlone(bool corrupt, params string[] arguments)
    {
        string home = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "stdout-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = NeonSidekick.Settings.Profiles.ProfileFile(home, NeonSidekick.Settings.Profiles.DefaultName);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (corrupt)
            {
                File.WriteAllText(file, "{ not json");
            }

            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "NeonSidekick.exe" : "NeonSidekick"))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string argument in (string[])[.. arguments, "--url", "http://127.0.0.1:9", "--model", "none"])
            {
                start.ArgumentList.Add(argument);
            }

            foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("NEONSIDEKICK_", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                start.Environment.Remove(name);   // this machine's own settings
            }

            start.Environment["NEONSIDEKICK_HOME"] = home;
            using var app = System.Diagnostics.Process.Start(start)!;
            var stdout = app.StandardOutput.ReadToEndAsync();
            var stderr = app.StandardError.ReadToEndAsync();
            if (arguments[0] == "--headless")
            {
                await app.StandardInput.WriteLineAsync("/prompts");
            }

            app.StandardInput.Close();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await app.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                app.Kill(entireProcessTree: true);
                throw;
            }

            string said = await stderr;
            Assert.Equal(NeonSidekick.Prompts.SavedPromptText.NoneSaved, (await stdout).Trim());
            Assert.Equal(0, app.ExitCode);
            Assert.Equal(corrupt, said.Contains("[Settings] Settings file is corrupt", StringComparison.Ordinal));
            Assert.DoesNotContain("Loading profile", said, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(home, recursive: true); } catch { /* best effort */ }
        }
    }
}
