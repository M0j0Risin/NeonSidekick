using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › System › Prompt and Project are rendered as Markdown with no toggle to the exact text (2026-12-13, the user's ask: the
/// <c>source</c> toggle of 2026-11-29 went): no <c>source</c> on the strip, no <c>Alt + s</c> in the hint, Alt+S doing nothing there.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task WithGeometry_UsagePromptAndProject_HaveNoSourceToggle_AltSDoesNothing()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 140;
        _geometry = new ScreenGeometry(() => null);
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, "persona.md"), "# Neon Heading\n\n- short answers\n");
        PushLine("/usage prompt");
        _console.Input.PushKey(Keys.Alt('s'));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/usage project");
        _console.Input.PushKey(Keys.Alt('s'));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("Neon Heading", output);
        Assert.DoesNotContain("# Neon Heading", output);   // Alt+S never shows the source
        Assert.DoesNotContain(InfoPane.ToggleSeparator + " source ", output);
        Assert.DoesNotContain("Alt + s source", output);
        Assert.Contains(InfoPane.PlainHint(true, UsageText.PromptEditResetKeys), output);   // a persona.md here: the reset too (2026-12-19)
        Assert.Contains(InfoPane.PlainHint(true, UsageText.ProjectHint), output);
    }
}
