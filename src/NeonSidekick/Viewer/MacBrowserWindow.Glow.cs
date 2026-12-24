using static NeonSidekick.Viewer.AppKitNative;

namespace NeonSidekick.Viewer;

// ── The glow while the model drives, on a Mac (2026-12-23, the drive plan's Items #2 and #3; unproven: .aot/mac_todo.md) ──

/// <summary>
/// <see cref="DriveGlow"/> on a Mac: four Core Animation layers in the window's root layer, raised over the page's and never in the page. A layer takes
/// no clicks, so the mouse goes on reaching the page. The edge's is one small picture whose middle stretches (<c>contentsCenter</c>), so a new size
/// draws nothing again; the ring and the ripple are borders with round corners; the chevron a picture. The status bubble stays above them. Main thread.
/// </summary>
internal sealed partial class MacBrowserWindow : IBrowserGlowProbe
{
    private readonly DriveGlow _glow = new(TimeProvider.System);
    private readonly MainTimer _glowFrame;
    private uint _glowColor = DriveGlow.PlainAccent;
    private nint _edgeLayer;
    private nint _ringLayer;
    private nint _rippleLayer;
    private nint _chevronLayer;
    private (uint Color, double Scale) _edgeKey;
    private (uint Color, double Scale, bool Up) _chevronKey;

    /// <summary>What the drive acts on, shown (<see cref="IBrowserDriver.Mark"/>).</summary>
    public void DriveMark(BrowserMark mark) => Post(() =>
    {
        _glow.Take(_drive is null ? BrowserMark.None : mark);
        StepGlow();
    });

    /// <summary>See <see cref="IBrowserGlowProbe"/>.</summary>
    public Task<(bool Edge, bool Ring)> GlowShownAsync()
    {
        var done = new TaskCompletionSource<(bool, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        return Post(() => done.TrySetResult((_glow.EdgeLevel > 0, _glow.RingLevel > 0))) ? done.Task : Task.FromResult((false, false));
    }

    public void TakeOverForTests() => Post(TakeOver);

    private void ClearMarks()
    {
        _glow.Clear();
        StepGlow();
    }

    // The glow, and the bar's Take over with it, on exactly when the title says "model" (ShowTitle's own rule).
    private void SyncGlow()
    {
        bool driven = DriveGlow.Shown(_drive is not null, _jobs.Check is not null);
        if (driven != _barState.Driven)
        {
            _barState = _barState with { Driven = driven };
            RefreshBar();
            LayOut();
        }

        _glow.Switch(driven);
        StepGlow();
    }

    private void MakeGlow()
    {
        nint New()
        {
            nint layer = Send(Send(Class("CALayer"), Sel("alloc")), Sel("init"));
            SendVoidDouble(layer, Sel("setZPosition:"), 1);   // over the page's view, whose layer is a sibling at 0
            SendVoidFloat(layer, Sel("setOpacity:"), 0);
            SendVoid(RootLayer, Sel("addSublayer:"), layer);
            return layer;
        }

        (_edgeLayer, _ringLayer, _rippleLayer, _chevronLayer) = (New(), New(), New(), New());
        SendVoidBool(_status, Sel("setWantsLayer:"), 1);
        SendVoidDouble(Send(_status, Sel("layer")), Sel("setZPosition:"), 2);
    }

    private void FreeGlow()
    {
        _glowFrame.Stop();
        foreach (nint layer in (nint[])[_edgeLayer, _ringLayer, _rippleLayer, _chevronLayer])
        {
            if (layer != 0)
            {
                SendVoid(layer, Sel("removeFromSuperlayer"));
                SendVoid(layer, Sel("release"));
            }
        }

        _edgeLayer = _ringLayer = _rippleLayer = _chevronLayer = 0;
    }

    // Everything drawn as it is now, and again a frame later while something moves.
    private void StepGlow()
    {
        if (_edgeLayer == 0 || !Alive)
        {
            return;
        }

        WithoutAnimation(DrawGlow);
        if (_glow.Moving)
        {
            _glowFrame.Start(DriveGlow.Frame);
        }
    }

    private void DrawGlow()
    {
        var page = SendRect(_web, Sel("frame"));
        double scale = Scale;
        uint color = _glowColor;
        SendVoidFloat(_edgeLayer, Sel("setOpacity:"), (float)_glow.EdgeLevel);
        if (_glow.EdgeLevel > 0)
        {
            SendVoidRect(_edgeLayer, Sel("setFrame:"), page);
            if (_edgeKey != (color, scale))
            {
                _edgeKey = (color, scale);
                int depth = (int)Math.Round(DriveGlow.Depth * scale), side = 2 * depth + 2;
                var pixels = new uint[side * side];
                DriveGlow.PaintEdge(pixels, side, side, depth, color);
                SetPicture(_edgeLayer, pixels, side, side, scale);
                SendVoidRect(_edgeLayer, Sel("setContentsCenter:"), new CGRect((double)depth / side, (double)depth / side, 2.0 / side, 2.0 / side));
            }
        }

        int width = (int)page.Width, height = (int)page.Height;
        CGRect At(BarRect r) => new(page.X + r.Left, page.Y + r.Top, r.Width, r.Height);
        double ring = _glow.RingLevel;
        var found = ring > 0 && _glow.Ring is { } box ? DriveGlow.Map(box, width, height, null, 96) : null;
        SendVoidFloat(_ringLayer, Sel("setOpacity:"), found is null ? 0 : (float)ring);
        if (found is { } element && DriveGlow.Clipped(DriveGlow.Grown(element, DriveGlow.RingGap + DriveGlow.RingLine), width, height) is { } line)
        {
            Border(_ringLayer, At(line), DriveGlow.RingLine, DriveGlow.RingCorner, color);
        }

        var ripple = _glow.Ripple;
        SendVoidFloat(_rippleLayer, Sel("setOpacity:"), ripple is { } fading ? (float)(1 - fading.Run) : 0);
        if (ripple is { } spot)
        {
            double radius = DriveGlow.RippleFrom + (DriveGlow.RippleTo - DriveGlow.RippleFrom) * spot.Run;
            Border(_rippleLayer, new CGRect(page.X + spot.X * page.Width - radius, page.Y + spot.Y * page.Height - radius, 2 * radius, 2 * radius), DriveGlow.RippleLine, radius, color);
        }

        var chevron = _glow.Chevron;
        SendVoidFloat(_chevronLayer, Sel("setOpacity:"), chevron is { } shown ? (float)shown.Level : 0);
        if (chevron is { } way)
        {
            const int W = DriveGlow.ChevronWidth, H = DriveGlow.ChevronHeight;
            SendVoidRect(_chevronLayer, Sel("setFrame:"), new CGRect(page.X + (page.Width - W) / 2, way.Up ? page.Y + DriveGlow.ChevronInset : page.Y + page.Height - DriveGlow.ChevronInset - H, W, H));
            if (_chevronKey != (color, scale, way.Up))
            {
                _chevronKey = (color, scale, way.Up);
                int w = (int)Math.Round(W * scale), h = (int)Math.Round(H * scale);
                var pixels = new uint[w * h];
                DriveGlow.PaintChevron(pixels, w, h, DriveGlow.ChevronLine * scale, way.Up, color);
                SetPicture(_chevronLayer, pixels, w, h, scale);
            }
        }
    }

    private static void Border(nint layer, CGRect frame, double line, double corner, uint color)
    {
        nint accent = CGColor(color);
        SendVoidRect(layer, Sel("setFrame:"), frame);
        SendVoidDouble(layer, Sel("setBorderWidth:"), line);
        SendVoidDouble(layer, Sel("setCornerRadius:"), corner);
        SendVoid(layer, Sel("setBorderColor:"), accent);
        CGColorRelease(accent);
    }

    private static void SetPicture(nint layer, uint[] pixels, int width, int height, double scale)
    {
        byte[] bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        nint image = CGImage(bytes, width, height, BitmapPremultipliedBgra);
        SendVoidDouble(layer, Sel("setContentsScale:"), scale);
        SendVoid(layer, Sel("setContents:"), image);
        if (image != 0)
        {
            CGImageRelease(image);
        }
    }
}
