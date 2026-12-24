using NeonSidekick.Diagnostics;
using static NeonSidekick.Viewer.ViewerNative;

namespace NeonSidekick.Viewer;

// ── The glow while the model drives (2026-12-23, the drive plan's Items #2 and #3) ─────────────

/// <summary>
/// <see cref="DriveGlow"/> drawn over the page on Windows: small layered windows owned by this one, click-through and never activated, so the page
/// isn't touched and the mouse goes on reaching it. One holds the glow round the edge, drawn once per size and faded by its constant alpha alone;
/// the ring, the ripple and the chevron have one each, no larger than they need. They follow the window's moves and sizes, hide with it, and are
/// destroyed with it. Everything on the window's thread.
/// </summary>
internal sealed unsafe partial class BrowserWindowThread : IBrowserGlowProbe
{
    private static readonly IntPtr GlowTimer = 8;

    private readonly DriveGlow _glow = new(TimeProvider.System);
    private readonly GlowLayer _edgeLayer = new();
    private readonly GlowLayer _ringLayer = new();
    private readonly GlowLayer _rippleLayer = new();
    private readonly GlowLayer _chevronLayer = new();
    private uint _glowColor = DriveGlow.PlainAccent;
    private bool _windowShown;
    private bool _glowTicking;

    // The page's viewport when the ring's or the ripple's mark was made: what its fractions are of.
    private BrowserViewport? _markViewport;
    private long _marks;

    /// <summary>What the drive acts on, shown (<see cref="IBrowserDriver.Mark"/>).</summary>
    public void DriveMark(BrowserMark mark) => Post(() =>
    {
        long mine = ++_marks;
        if (_drive is null || !_glow.On || mark is { Box: null, X: null } || _host is not { IsCreated: true } host)
        {
            _glow.Take(mark);
            StepGlow();
            return;
        }

        ReadDriveViewport(host, viewport =>
        {
            if (mine != _marks)
            {
                return;   // a newer mark, or a page load since
            }

            _markViewport = viewport;
            _glow.Take(mark);
            StepGlow();
        });
    });

    /// <summary>Whether the glow and the ring show now, read on the window's thread (the live test).</summary>
    public Task<(bool Edge, bool Ring)> GlowShownAsync()
    {
        var done = new TaskCompletionSource<(bool, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        return Post(() => done.TrySetResult((_edgeLayer.Shown, _ringLayer.Shown))) ? done.Task : Task.FromResult((false, false));
    }

    /// <summary>The bar's <i>Take over</i> as a click runs it (the live test).</summary>
    public void TakeOverForTests() => Post(() => Click(BrowserToolItem.TakeOver));

    /// <summary>The marks gone at once: a page load, a new size.</summary>
    private void ClearMarks()
    {
        _marks++;
        _glow.Clear();
        StepGlow();
    }

    // The glow, and the bar's Take over with it, on exactly when the title says "model" (ShowTitle's own rule).
    private void SyncGlow()
    {
        bool driven = DriveGlow.Shown(_drive is not null, _job is not null);
        if (driven != _barState.Driven)
        {
            SetBarState(_barState with { Driven = driven });
            LayOutBar();
        }

        _glow.Switch(driven);
        StepGlow();
    }

    // Everything drawn as it is now, and again a frame later while something moves.
    private void StepGlow()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        bool shown = _windowShown && !IsIconic(_hwnd);
        if (!shown || !DrawGlow())
        {
            HideGlow();
        }

        bool tick = shown && _glow.Moving;
        if (tick && !_glowTicking)
        {
            SetTimer(_hwnd, GlowTimer, (uint)DriveGlow.Frame.TotalMilliseconds, IntPtr.Zero);
        }
        else if (!tick && _glowTicking)
        {
            KillTimer(_hwnd, GlowTimer);
        }

        _glowTicking = tick;
    }

    private void HideGlow()
    {
        foreach (var layer in new[] { _edgeLayer, _ringLayer, _rippleLayer, _chevronLayer })
        {
            layer.Hide();
        }
    }

    // False when there is nothing to draw.
    private bool DrawGlow()
    {
        double edge = _glow.EdgeLevel;
        if (edge <= 0 && !_glow.On)
        {
            return false;
        }

        Rect client;
        GetClientRect(_hwnd, &client);
        int top = BarHeight, width = client.Right, height = client.Bottom - top;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        var corner = new Point { X = 0, Y = top };
        ClientToScreen(_hwnd, &corner);
        var (left, over) = (corner.X, corner.Y);
        uint color = _glowColor, dpi = _dpi;
        int S(int pixels) => BrowserToolbar.Scale(pixels, dpi);
        BarRect At(BarRect r) => new(left + r.Left, over + r.Top, left + r.Right, over + r.Bottom);

        _edgeLayer.Show(_hwnd, At(new BarRect(0, 0, width, height)), edge, (color, dpi), (pixels, w, h) => DriveGlow.PaintEdge(pixels, w, h, S(DriveGlow.Depth), color));

        double ring = _glow.RingLevel;
        if (ring > 0 && _glow.Ring is { } box && DriveGlow.Map(box, width, height, _markViewport, dpi) is { } found)
        {
            var line = DriveGlow.Grown(found, S(DriveGlow.RingGap));
            if (DriveGlow.Clipped(DriveGlow.Grown(line, S(DriveGlow.RingLine + DriveGlow.RingHalo)), width, height) is { } clip)
            {
                _ringLayer.Show(_hwnd, At(clip), ring, (color, dpi, line, clip),
                    (pixels, _, _) => DriveGlow.PaintRing(pixels, clip, line, S(DriveGlow.RingLine), S(DriveGlow.RingCorner), S(DriveGlow.RingHalo), color));
            }
            else
            {
                _ringLayer.Hide();
            }
        }
        else
        {
            _ringLayer.Hide();
        }

        if (_glow.Ripple is { } ripple && DriveGlow.Map(new BrowserBox(ripple.X, ripple.Y, ripple.X + 0.001, ripple.Y + 0.001), width, height, _markViewport, dpi) is { } point)
        {
            int radius = S(DriveGlow.RippleFrom) + (int)Math.Round((S(DriveGlow.RippleTo) - S(DriveGlow.RippleFrom)) * ripple.Run);
            var circle = new BarRect(point.Left - radius, point.Top - radius, point.Left + radius, point.Top + radius);
            if (DriveGlow.Clipped(DriveGlow.Grown(circle, S(DriveGlow.RippleLine)), width, height) is { } clip)
            {
                _rippleLayer.Show(_hwnd, At(clip), 1 - ripple.Run, (color, dpi, circle, clip),
                    (pixels, _, _) => DriveGlow.PaintRing(pixels, clip, circle, S(DriveGlow.RippleLine), radius, 0, color));
            }
        }
        else
        {
            _rippleLayer.Hide();
        }

        if (_glow.Chevron is { } chevron)
        {
            int w = S(DriveGlow.ChevronWidth), h = S(DriveGlow.ChevronHeight), x = (width - w) / 2;
            int y = chevron.Up ? S(DriveGlow.ChevronInset) : height - S(DriveGlow.ChevronInset) - h;
            _chevronLayer.Show(_hwnd, At(new BarRect(x, y, x + w, y + h)), chevron.Level, (color, dpi, chevron.Up),
                (pixels, cw, ch) => DriveGlow.PaintChevron(pixels, cw, ch, S(DriveGlow.ChevronLine), chevron.Up, color));
        }
        else
        {
            _chevronLayer.Hide();
        }

        return true;
    }

    private void FreeGlow()
    {
        foreach (var layer in new[] { _edgeLayer, _ringLayer, _rippleLayer, _chevronLayer })
        {
            layer.Free();
        }
    }

    private delegate void GlowPainter(Span<uint> pixels, int width, int height);

    /// <summary>
    /// One layered window: its picture drawn again when its size or what it was drawn from (<c>key</c>) changed, else moved or faded alone. A failure
    /// leaves it off, said once in the log: the glow is a sign, never something the drive waits on.
    /// </summary>
    private sealed class GlowLayer
    {
        private static bool s_warned;
        private IntPtr _window;
        private BarRect _place;
        private object? _key;
        private byte _alpha;
        private bool _shown;

        /// <summary>Whether it shows (the live test).</summary>
        public bool Shown => _shown;

        public void Show(IntPtr owner, BarRect screen, double level, object key, GlowPainter paint)
        {
            byte alpha = (byte)Math.Round(255 * Math.Clamp(level, 0, 1));
            if (alpha == 0)
            {
                Hide();
                return;
            }

            if (_window == IntPtr.Zero)
            {
                _window = BrowserBarNative.CreateWindowExW(WsExLayered | WsExTransparent | WsExNoActivate | WsExToolWindow, "Static", null, WsPopup,
                    screen.Left, screen.Top, screen.Width, screen.Height, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                _key = null;
                if (_window == IntPtr.Zero)
                {
                    Warn("window");
                    return;
                }
            }

            if (_key is null || !_key.Equals(key) || _place.Width != screen.Width || _place.Height != screen.Height)
            {
                if (!Paint(screen, alpha, paint))
                {
                    Warn("picture");
                    Hide();
                    return;
                }

                (_key, _place, _alpha) = (key, screen, alpha);
            }
            else
            {
                if (screen != _place)
                {
                    SetWindowPos(_window, IntPtr.Zero, screen.Left, screen.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
                    _place = screen;
                }

                if (alpha != _alpha)
                {
                    uint blend = SourceOverAlpha(alpha);
                    UpdateLayeredWindow(_window, IntPtr.Zero, null, null, IntPtr.Zero, null, 0, &blend, UlwAlpha);
                    _alpha = alpha;
                }
            }

            if (!_shown)
            {
                ShowWindow(_window, SwShowNa);
                _shown = true;
            }
        }

        public void Hide()
        {
            if (_shown)
            {
                ShowWindow(_window, SwHide);
                _shown = false;
            }
        }

        public void Free()
        {
            if (_window != IntPtr.Zero)
            {
                DestroyWindow(_window);
                _window = IntPtr.Zero;
            }

            _shown = false;
            _key = null;
        }

        private bool Paint(BarRect screen, byte alpha, GlowPainter paint)
        {
            var header = new BitmapInfoHeader { biSize = (uint)sizeof(BitmapInfoHeader), biWidth = screen.Width, biHeight = -screen.Height, biPlanes = 1, biBitCount = 32 };
            void* bits = null;
            IntPtr dib = CreateDIBSection(IntPtr.Zero, &header, DibRgbColors, &bits, IntPtr.Zero, 0);
            IntPtr dc = dib == IntPtr.Zero ? IntPtr.Zero : CreateCompatibleDC(IntPtr.Zero);
            try
            {
                if (dib == IntPtr.Zero || bits == null || dc == IntPtr.Zero)
                {
                    return false;
                }

                paint(new Span<uint>(bits, screen.Width * screen.Height), screen.Width, screen.Height);   // a new section is all zeroes: clear
                IntPtr before = SelectObject(dc, dib);
                var place = new Point { X = screen.Left, Y = screen.Top };
                var size = new Point { X = screen.Width, Y = screen.Height };
                var from = new Point();
                uint blend = SourceOverAlpha(alpha);
                bool done = UpdateLayeredWindow(_window, IntPtr.Zero, &place, &size, dc, &from, 0, &blend, UlwAlpha);
                SelectObject(dc, before);
                return done;
            }
            finally
            {
                if (dc != IntPtr.Zero)
                {
                    DeleteDC(dc);
                }

                if (dib != IntPtr.Zero)
                {
                    DeleteObject(dib);
                }
            }
        }

        private static void Warn(string what)
        {
            if (!s_warned)
            {
                s_warned = true;
                DiagnosticLog.Warn("Browser", $"The Browser window's glow {what} was not made; the title still says the model drives.");
            }
        }
    }
}
