using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>Video's own (2026-12-28, the last-10 review's #40 and #49): Fill window leaves no chapters under the picture, and a refusal is seen over a long list.</summary>
public sealed partial class WebUiYouTubePageTests
{
    [WindowsFact]
    public async Task WhatThePageSays_StaysInSight_AndFillWindowHidesTheChapters()
    {
        if (await LoadedPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("(() => { const c = document.getElementById('chapters'); c.classList.remove('hidden'); c.style.minHeight = '40px'; Neon.say('Not now.'); })()");
        const string InSight = "(r => r.height > 0 && r.top >= 0 && r.bottom <= innerHeight + 0.5)(document.getElementById('message').getBoundingClientRect())";
        foreach (int at in (int[])[0, 1500, 9000])
        {
            await page.EvalAsync("window.scrollTo({ top: " + at.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", behavior: 'instant' })");
            await page.WaitAsync(InSight, "the message in sight, scrolled to " + at);
        }

        await page.EvalAsync("Neon.say('')");
        await EnterAsync(page);
        Assert.Equal("none", await page.TextAsync("getComputedStyle(document.getElementById('chapters')).display"));
    }
}
