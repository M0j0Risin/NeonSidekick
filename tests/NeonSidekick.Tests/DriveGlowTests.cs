using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// The glow round the Browser window's page while the model drives, and the marks on what it acts on (2026-12-23, <see cref="DriveGlow"/>): when it
/// is on, how bright over time, where a fraction of the page falls, and the pixels. The windows that draw it are the live tests' and the eye's.
/// </summary>
public sealed class DriveGlowTests
{
    private const uint Red = 0x000000FF;   // a COLORREF

    private readonly ManualTimeProvider _time = new();

    private static readonly BrowserBox Middle = new(0.25, 0.25, 0.75, 0.5);

    [Fact]
    public void Shown_WhileDriven_NeverDuringABotCheck_AsTheTitleSays()
    {
        foreach (var (driven, checking) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            Assert.Equal(BrowserText.Title("Page", checking, driven).StartsWith(BrowserText.DrivenLead, StringComparison.Ordinal), DriveGlow.Shown(driven, checking));
        }
    }

    [Fact]
    public void Accent_IsTheThemes_AndAVisibleOneWithTheThemeOff()
    {
        var themed = ViewerStyle.For(Theme.Current);
        Assert.Equal(themed.Border, DriveGlow.Accent(themed));
        Assert.Equal(DriveGlow.PlainAccent, DriveGlow.Accent(ViewerStyle.For(Theme.Current, themed: false)));
    }

    [Fact]
    public void TheGlow_FadesIn_StaysSteady_FlashesAtAnAct_AndFadesOut()
    {
        var glow = new DriveGlow(_time);
        Assert.Equal(0, glow.EdgeLevel);
        Assert.False(glow.Moving);

        glow.Switch(true);
        Assert.True(glow.Moving);
        _time.Advance(DriveGlow.Fade / 2);
        Assert.Equal(DriveGlow.Steady / 2, glow.EdgeLevel, 3);
        _time.Advance(DriveGlow.Fade);
        Assert.Equal(DriveGlow.Steady, glow.EdgeLevel, 3);
        Assert.False(glow.Moving);   // no pulse: nothing is redrawn while it only stands there

        glow.Take(new BrowserMark(BrowserMarkKind.Act));
        Assert.Equal(1, glow.EdgeLevel, 3);
        _time.Advance(DriveGlow.FlashTime);
        Assert.Equal(DriveGlow.Steady, glow.EdgeLevel, 3);

        glow.Switch(false);
        _time.Advance(DriveGlow.Fade / 2);
        Assert.Equal(DriveGlow.Steady / 2, glow.EdgeLevel, 3);
        glow.Switch(true);   // on again halfway: from where it is, no jump
        Assert.Equal(DriveGlow.Steady / 2, glow.EdgeLevel, 3);
        glow.Switch(false);
        _time.Advance(DriveGlow.Fade);
        Assert.Equal(0, glow.EdgeLevel);
        Assert.False(glow.Moving);
    }

    [Fact]
    public void TheRing_IsHeldThroughAQuestion_FadesAfterTheAct_WithARippleWhereItClicked()
    {
        var glow = new DriveGlow(_time);
        glow.Take(new BrowserMark(BrowserMarkKind.Hold, Middle));
        Assert.Null(glow.Ring);   // nothing while the glow is off

        glow.Switch(true);
        glow.Take(new BrowserMark(BrowserMarkKind.Hold, Middle));
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal((Middle, 1.0, false), (glow.Ring, glow.RingLevel, glow.Moving));

        glow.Take(new BrowserMark(BrowserMarkKind.Act, Middle, 0.5, 0.4));
        Assert.Equal((0.5, 0.4, 0.0), glow.Ripple);
        _time.Advance(DriveGlow.RingOut / 2);
        Assert.Equal(0.5, glow.RingLevel, 3);
        _time.Advance(DriveGlow.RingOut);
        Assert.Equal((0, null, false), (glow.RingLevel, glow.Ripple, glow.Moving));

        glow.Take(new BrowserMark(BrowserMarkKind.ScrollUp));
        Assert.Equal((true, 1.0), glow.Chevron);
        glow.Take(new BrowserMark(BrowserMarkKind.Hold, Middle));
        glow.Clear();   // a page load, a refusal
        Assert.Null(glow.Ring);
        Assert.Null(glow.Chevron);
        glow.Take(new BrowserMark(BrowserMarkKind.Hold, new BrowserBox(0.1, 1.2, 0.3, 1.4)));
        Assert.Null(glow.Ring);   // scrolled out of view: the page is left untouched until the answer
        glow.Take(new BrowserMark(BrowserMarkKind.Hold, Middle));
        glow.Switch(false);
        Assert.Null(glow.Ring);
    }

    /// <summary>A fraction of the page's visible part in pixels: the zoom and the DPI both in, a scrollbar left out, a side past the edge kept past it.</summary>
    /// <summary>A mark with nothing to ring lights no ring that already went (2026-12-24, the review's #26); one still held is let go.</summary>
    [Fact]
    public void AMarkWithNoPlace_LeavesAFadedRingAsItWas()
    {
        var glow = new DriveGlow(_time);
        glow.Switch(true);
        glow.Take(new BrowserMark(BrowserMarkKind.Act, Middle));
        _time.Advance(DriveGlow.RingOut * 2);
        glow.Take(new BrowserMark(BrowserMarkKind.Act));
        Assert.Equal(0, glow.RingLevel);

        glow.Take(new BrowserMark(BrowserMarkKind.Hold, Middle));
        _time.Advance(TimeSpan.FromMinutes(1));
        glow.Take(new BrowserMark(BrowserMarkKind.Act));
        Assert.Equal(1, glow.RingLevel, 3);
        _time.Advance(DriveGlow.RingOut);
        Assert.Equal(0, glow.RingLevel);
    }

    [Fact]
    public void Map_TakesTheZoomTheDpiAndTheScrollbar()
    {
        Assert.Equal(new BarRect(200, 150, 600, 300), DriveGlow.Map(Middle, 800, 600, null, 96));
        // 800 wide with a 16 px scrollbar: the page's 784 CSS pixels; at 150 % the same pixels are 522.67 CSS.
        Assert.Equal(new BarRect(196, 150, 588, 300), DriveGlow.Map(Middle, 800, 600, new BrowserViewport(0, 0, 784, 600, 1), 96));
        Assert.Equal(new BarRect(196, 150, 588, 300), DriveGlow.Map(Middle, 800, 600, new BrowserViewport(0, 0, 784 / 1.5, 400, 1.5), 96));
        // At 144 DPI the area is 1200 pixels, the scrollbar 24.
        Assert.Equal(new BarRect(294, 225, 882, 450), DriveGlow.Map(Middle, 1200, 900, new BrowserViewport(0, 0, 784, 600, 1), 144));
        // A pinch zoom's smaller viewport can't be the page's width: the whole area then.
        Assert.Equal(new BarRect(200, 150, 600, 300), DriveGlow.Map(Middle, 800, 600, new BrowserViewport(0, 0, 400, 300, 1), 96));

        var partly = DriveGlow.Map(new BrowserBox(-0.25, 0.5, 0.25, 1.5), 800, 600, null, 96)!.Value;
        Assert.Equal(new BarRect(-200, 300, 200, 900), partly);
        Assert.Equal(new BarRect(0, 300, 200, 600), DriveGlow.Clipped(partly, 800, 600));
        Assert.Null(DriveGlow.Map(new BrowserBox(1.1, 0, 1.2, 0.1), 800, 600, null, 96));
        Assert.Null(DriveGlow.Map(new BrowserBox(0.5, 0.5, 0.5, 0.6), 800, 600, null, 96));   // no size: a frame, nothing to ring
        Assert.Null(DriveGlow.Map(new BrowserBox(double.NaN, 0, 1, 1), 800, 600, null, 96));
    }

    [Fact]
    public void TheEdge_IsStrongestAtThePagesEdge_AndNothingInside()
    {
        const int W = 60, H = 50, Depth = 14;
        var pixels = new uint[W * H];
        DriveGlow.PaintEdge(pixels, W, H, Depth, Red);
        byte Alpha(int x, int y) => (byte)(pixels[y * W + x] >> 24);

        Assert.Equal(DriveGlow.EdgeAlpha, Alpha(0, 25));
        Assert.Equal(DriveGlow.EdgeAlpha, Alpha(W - 1, H - 1));
        Assert.True(Alpha(1, 25) < Alpha(0, 25) && Alpha(7, 25) < Alpha(1, 25) && Alpha(7, 25) > 0);
        Assert.Equal(Alpha(3, 25), Alpha(W - 4, 25));
        Assert.Equal(Alpha(30, 3), Alpha(30, H - 4));
        for (int y = Depth; y < H - Depth; y++)
        {
            for (int x = Depth; x < W - Depth; x++)
            {
                Assert.Equal(0u, pixels[y * W + x]);
            }
        }

        Assert.Equal(0xDCDC0000u, pixels[0]);   // premultiplied BGRA: the COLORREF's red in the red byte
        DriveGlow.PaintEdge(new uint[9], 3, 3, Depth, Red);   // smaller than the ramp: painted whole, no fault
    }

    [Fact]
    public void TheRing_IsALineRoundTheElement_ClearInside_CutAtThePagesEdge()
    {
        var ring = new BarRect(10, 10, 110, 60);
        var clip = new BarRect(0, 0, 120, 70);
        var pixels = new uint[clip.Width * clip.Height];
        DriveGlow.PaintRing(pixels, clip, ring, 3, 6, 5, Red);
        uint At(int x, int y) => pixels[y * clip.Width + x] >> 24;
        Assert.Equal(255u, At(60, 10));
        Assert.Equal(255u, At(10, 35));
        Assert.Equal(255u, At(109, 35));
        Assert.Equal(0u, At(60, 35));
        Assert.Equal(0u, At(20, 20));
        Assert.True(At(60, 6) is > 0 and < 255);   // the soft edge outside
        Assert.True(At(10, 10) < 255);             // a round corner

        var cut = new BarRect(60, 0, 120, 70);
        var right = new uint[cut.Width * cut.Height];
        DriveGlow.PaintRing(right, cut, ring, 3, 6, 5, Red);
        for (int y = 0; y < cut.Height; y++)
        {
            Assert.Equal(pixels.AsSpan(y * clip.Width + 60, cut.Width).ToArray(), right.AsSpan(y * cut.Width, cut.Width).ToArray());
        }
    }

    [Fact]
    public void TheChevron_PointsTheWayItScrolls()
    {
        const int W = 44, H = 22;
        var up = new uint[W * H];
        var down = new uint[W * H];
        DriveGlow.PaintChevron(up, W, H, 5, up: true, Red);
        DriveGlow.PaintChevron(down, W, H, 5, up: false, Red);
        Assert.True(up[4 * W + 22] >> 24 > 200 && down[4 * W + 22] >> 24 == 0);
        Assert.True(down[(H - 5) * W + 22] >> 24 > 200 && up[(H - 5) * W + 22] >> 24 == 0);
        Assert.True(up[(H - 5) * W + 4] >> 24 > 200);
    }
}
