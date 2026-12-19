using System.Net;
using NeonSidekick.App;
using NeonSidekick.Obsidian;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary><c>/vault init</c> at the screen (2026-12-18, the user's design): the checks, the question, the write, and never a model turn.</summary>
public partial class ChatScreenTests
{
    private string StarterFixture()
    {
        string vault = Path.Combine(_dir, "Vault");
        Directory.CreateDirectory(Path.Combine(vault, ".obsidian"));
        _settings.Update(d => { d.TtsOutput = false; d.ObsidianTools = true; d.ObsidianVault = vault; });
        _console.Profile.Height = 40;
        _console.Profile.Width = 240;
        _geometry = new ScreenGeometry(() => null);
        return vault;
    }

    /// <summary>The cursor starts on View, so Enter shows the files and comes back; w writes them; a second time nothing is missing and nothing asked.</summary>
    [Fact]
    public async Task VaultInit_ViewThenWrite_AddsTheStarterFiles_AndAgainAsksNothing()
    {
        string vault = StarterFixture();
        bool written = true;
        StepsWhenIdle(
            Line("/vault init"),
            Key(Keys.Enter),                                                  // View
            input => { written = File.Exists(Path.Combine(vault, "README.md")); input.Push(Keys.Escape); },
            input => input.Push(Keys.Char('w'), Keys.Enter),
            Line("/vault init"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.False(written);   // the View wrote nothing
        Assert.Contains("▸ " + ObsidianText.StarterViewRow, output);
        Assert.Contains("Vault: " + vault, output);
        Assert.Contains("── README.md ──", output);
        Assert.True(File.Exists(Path.Combine(vault, "_Templates", "Recipe.md")));
        Assert.Contains("(💎 created README.md, _Templates/Daily Note.md, _Templates/Recipe.md, .obsidian/daily-notes.json, .obsidian/templates.json, Daily Notes/, Recipes/)", output);
        Assert.Contains(ObsidianText.StarterNothingMissing(vault), output);
        Assert.Empty(_chat.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VaultInit_CancelOrEsc_WritesNothing(bool escape)
    {
        string vault = StarterFixture();
        StepsWhenIdle(Line("/vault init"), input => input.Push(escape ? [Keys.Escape] : [Keys.Char('c'), Keys.Enter]), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ObsidianText.StarterCanceled, output);
        Assert.Equal([Path.Combine(vault, ".obsidian")], Directory.EnumerateFileSystemEntries(vault));
    }

    /// <summary><c>/vault</c>'s own checks, in their order and words, and no folder made.</summary>
    [Fact]
    public async Task VaultInit_WithNoVaultToUse_SaysWhatToDo()
    {
        string vault = StarterFixture();
        Directory.Delete(Path.Combine(vault, ".obsidian"));
        StepsWhenIdle(
            Line("/vault init"),
            input => { _settings.Update(d => d.ObsidianVault = ""); PushLine(input, "/vault init"); },
            input => { _settings.Update(d => d.ObsidianTools = false); PushLine(input, "/vault init"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("✗ " + ChatScreen.VaultNotAVaultError(vault), output);
        Assert.Contains("✗ " + ChatScreen.VaultNotSetError, output);
        Assert.Contains("✗ " + ChatScreen.VaultToolsOffError, output);
        Assert.Empty(Directory.EnumerateFileSystemEntries(vault));
    }

    /// <summary>From the page: the card has Write and Cancel, the files' text folded under View; its Write writes.</summary>
    [Fact]
    public async Task VaultInit_FromThePage_AsksThere_AndWrites()
    {
        string vault = StarterFixture();
        _settings.Update(d => d.WebUiCommands = true);
        WebAskSpec? card = null;
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            if (step == 0)
            {
                step++;
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "/vault init" }, IPAddress.Loopback).Outcome);
            }
            else if (step == 1 && Web.Asks.OpenAsks() is [var ask, ..])
            {
                step++;
                card = ask.Spec;
                _ = Task.Run(() => Web.Answer(new WebAnswerRequest { AskId = ask.Id, Choice = "write" }, IPAddress.Loopback));
            }
            else if (step == 2 && File.Exists(Path.Combine(vault, "README.md")))
            {
                step++;
                PushLine(input, "/exit");
            }
        };

        await RunAsync();

        Assert.NotNull(card);
        Assert.Equal(["write", "cancel"], card!.Choices.Select(c => c.Id));
        Assert.Equal(ObsidianText.StarterViewRow, card.DetailLabel);
        Assert.Contains("── _Templates/Recipe.md ──", card.Detail);
        Assert.True(Directory.Exists(Path.Combine(vault, "Recipes")));
    }

    /// <summary>A chord in the View closes the question under it too (2026-12-19): it ran only once the question had been answered.</summary>
    [Fact]
    public async Task VaultInit_AChordInTheView_RunsAtOnce_AndNothingIsWritten()
    {
        string vault = StarterFixture();
        StepsWhenIdle(
            Line("/vault init"),
            Key(Keys.Enter),                              // View
            Key(Keys.CtrlAlt(ConsoleKey.S)),              // /skills, from the View
            Key(Keys.Escape),                             // closes Skills, no question left under it
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ObsidianText.StarterCanceled, output);
        Assert.True(output.IndexOf("Skills", output.IndexOf("── README.md ──", StringComparison.Ordinal), StringComparison.Ordinal) > 0);
        Assert.Equal([Path.Combine(vault, ".obsidian")], Directory.EnumerateFileSystemEntries(vault));
    }
}
