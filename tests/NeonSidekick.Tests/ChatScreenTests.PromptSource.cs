using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Automata › Prompt rendered as Markdown with an <c>s</c> toggle to the exact text sent (2026-11-29, Item #25, the
/// user's pick): rendered first, the source on <c>s</c>, the hint naming the key.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task WithGeometry_UsagePrompt_RendersThePersona_AndSShowsItsSource()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 140;
        _geometry = new ScreenGeometry(() => null);
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, "persona.md"), "# Neon Heading\n\n- short answers\n");
        PushLine("/usage prompt");
        _console.Input.PushKey(Keys.Alt(UsageText.SourceToggleKey));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int rendered = output.IndexOf("Neon Heading", StringComparison.Ordinal);
        int source = output.IndexOf("# Neon Heading", StringComparison.Ordinal);
        Assert.True(rendered >= 0 && source > rendered, "the rendered persona first, then its source after s");
        Assert.Contains("Alt + " + UsageText.SourceToggleKey + " " + UsageText.SourceToggleWord, output, StringComparison.Ordinal);   // Alt since 2026-12-09 (Item #11)
    }
}
