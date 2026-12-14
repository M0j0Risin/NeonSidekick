using NeonSidekick.App;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Tests;

/// <summary>An aside at the idle line (<see cref="Asides"/>, 2026-12-14, the user's ask), through the tests' own word.</summary>
public partial class ChatScreenTests
{
    /// <summary>
    /// A word with an aside is drawn as one reply in place of the unknown-command error: the first beat, then, once the clock has moved
    /// the pause on, the empty line and the last beat. Nothing reaches the model; the log notes the word <c>(egg)</c>. Any case.
    /// </summary>
    [Fact]
    public async Task Aside_AtTheIdleLine_IsAReply_WithItsPause_AndTheLogSaysEgg()
    {
        _settings.Update(d => d.TtsOutput = false);
        using var aside = Asides.With(AsidesTests.TestAside(
            new AsideBeat(TimeSpan.Zero, "Aside one\nAside two"),
            new AsideBeat(TimeSpan.FromSeconds(1), "\n\nAside last")));
        var logged = new List<string>();
        void Seen(DiagnosticEvent entry)
        {
            if (entry.Message.StartsWith("Command /", StringComparison.Ordinal))
            {
                lock (logged)
                {
                    logged.Add(entry.Message);
                }
            }
        }

        PushLine("/testaside");
        PushLine("/TestAside");
        PushLine("/exit");
        bool lastBeforeThePause = true;
        using var done = new CancellationTokenSource();
        var clock = Task.Run(async () =>
        {
            while (!done.IsCancellationRequested && !Output.Contains("Aside one", StringComparison.Ordinal))
            {
                await Task.Delay(10, CancellationToken.None);
            }

            lastBeforeThePause = Output.Contains("Aside last", StringComparison.Ordinal);
            // Advanced until both have ended: the first beat is drawn just before the pause's timer is made.
            while (!done.IsCancellationRequested && CountOf(Output, "Aside last") < 2)
            {
                _time.Advance(TimeSpan.FromSeconds(1));
                await Task.Delay(20, CancellationToken.None);
            }
        });

        DiagnosticLog.Emitted += Seen;
        string output;
        try
        {
            output = await RunAsync();
        }
        finally
        {
            DiagnosticLog.Emitted -= Seen;
            await done.CancelAsync();
            await clock;
        }

        Assert.False(lastBeforeThePause);
        Assert.Equal(2, CountOf(output, "Aside last"));
        Assert.Contains("Aside one\n", output);
        Assert.Contains("Aside two\n", output);
        Assert.Matches(@"Aside two\n\s*\n[^\n]*Aside last", output);
        Assert.DoesNotContain("Unknown command", output);
        Assert.Empty(_chat.Requests);
        Assert.Contains("Command /testaside (egg)", logged);
        Assert.Contains("Command /TestAside (egg)", logged);
    }
}
