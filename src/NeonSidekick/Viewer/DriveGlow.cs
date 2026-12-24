namespace NeonSidekick.Viewer;

/// <summary>An element's rectangle as fractions of the page's visible part (0 to 1 across and down; outside that when it is partly scrolled away).</summary>
public readonly record struct BrowserBox(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Whether it is a rectangle with something of it in view.</summary>
    public bool Shows => double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Right) && double.IsFinite(Bottom)
        && Right > Left && Bottom > Top && Right > 0 && Bottom > 0 && Left < 1 && Top < 1;
}

/// <summary>What <see cref="BrowserMark"/> shows.</summary>
public enum BrowserMarkKind
{
    /// <summary>Nothing: a refused act's ring goes at once.</summary>
    Clear,

    /// <summary>The ring, held while the user is asked or just before the act.</summary>
    Hold,

    /// <summary>The act itself: the glow brightens, a ring fades out, a ripple where it clicked.</summary>
    Act,

    /// <summary>A scroll up: a chevron at the page's top edge.</summary>
    ScrollUp,

    /// <summary>A scroll down: a chevron at its bottom edge.</summary>
    ScrollDown,
}

/// <summary>
/// What the model acts on, shown on the Browser window's page (2026-12-23, the drive plan's Item #3): an element's rectangle, the point clicked,
/// or neither. Places alone: never the page's words or what is typed.
/// </summary>
public sealed record BrowserMark(BrowserMarkKind Kind, BrowserBox? Box = null, double? X = null, double? Y = null)
{
    public static BrowserMark None { get; } = new(BrowserMarkKind.Clear);
}

/// <summary>
/// The glow round the Browser window's page while the model drives it, and the marks on what it acts on (2026-12-23, the user's asks: the title's
/// <c>model</c> was the only sign of a drive, easy to miss and gone in a page's full screen). This is the pure half both windows share: when it is on
/// (<see cref="Shown"/>, the title's own rule), how bright each part is now over a <see cref="TimeProvider"/>, where a fraction of the page falls in
/// pixels (<see cref="Map"/>), and the pixels themselves. The windows draw them in layers above the page, so nothing is put into the page: no
/// reflow, nothing its scripts can see, nothing in a <c>browser_screenshot</c>.
/// </summary>
/// <remarks>
/// The user's calls (2026-12-23): the theme's accent, steady with a flash at each act, no pulse, no setting. The spike of the same day proved the
/// Windows half: a layered, click-through window owned by the Browser window lets clicks reach the page, stays under its menus and dropdowns, and
/// takes no focus.
/// </remarks>
public sealed class DriveGlow(TimeProvider time)
{
    /// <summary>How far in the glow reaches, at 96 DPI.</summary>
    public const int Depth = 14;

    /// <summary>The glow's strongest alpha, at the edge of the page.</summary>
    public const int EdgeAlpha = 220;

    /// <summary>The ring round an element at 96 DPI: how far off it sits, its line, its corners, and the soft edge round it.</summary>
    public const int RingGap = 3;
    public const int RingLine = 3;
    public const int RingCorner = 6;
    public const int RingHalo = 5;

    /// <summary>The ripple's radius at its start and end, and its line, at 96 DPI.</summary>
    public const int RippleFrom = 5;
    public const int RippleTo = 26;
    public const int RippleLine = 3;

    /// <summary>The chevron's box at 96 DPI, and how far it sits from the page's edge.</summary>
    public const int ChevronWidth = 44;
    public const int ChevronHeight = 22;
    public const int ChevronInset = 18;
    public const int ChevronLine = 5;

    /// <summary>The accent when the theme's isn't used (<i>Themed external windows</i> off, whose edge is black): one that shows on light and dark pages.</summary>
    public const uint PlainAccent = 0x00FF9020;   // #2090FF as a COLORREF

    /// <summary>The steady glow's share of its brightest, which a flash reaches.</summary>
    public const double Steady = 0.7;

    public static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan FlashTime = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan RingIn = TimeSpan.FromMilliseconds(80);
    public static readonly TimeSpan RingOut = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan RippleTime = TimeSpan.FromMilliseconds(450);
    public static readonly TimeSpan ChevronTime = TimeSpan.FromMilliseconds(600);

    /// <summary>How often a window redraws while something moves.</summary>
    public static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private long? _switched;
    private double _switchedFrom;
    private long? _flashed;
    private long _ringSince;
    private long? _ringLet;
    private long _rippleSince;
    private (double X, double Y)? _ripple;
    private long _chevronSince;
    private bool? _chevronUp;

    /// <summary>Whether the page glows: driven, and no bot check, whose title and turn are the user's. The title's <c>model</c> by the same rule.</summary>
    public static bool Shown(bool driven, bool checking) => driven && !checking;

    /// <summary>The glow's color for a window drawn in <paramref name="style"/>: the theme's accent, or <see cref="PlainAccent"/> with the theme off.</summary>
    public static uint Accent(ViewerStyle style) => style == ViewerStyle.Black ? PlainAccent : style.Border;

    public bool On { get; private set; }

    /// <summary>The ring's element; null with none.</summary>
    public BrowserBox? Ring { get; private set; }

    /// <summary>The glow switched: it fades from where it is, and its marks go with it.</summary>
    public void Switch(bool on)
    {
        if (on == On)
        {
            return;
        }

        _switchedFrom = Switched();
        _switched = _time.GetTimestamp();
        On = on;
        if (!on)
        {
            _flashed = null;
            Clear();
        }
    }

    /// <summary>A mark from the drive; ignored while the glow is off.</summary>
    public void Take(BrowserMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (!On || mark.Kind == BrowserMarkKind.Clear)
        {
            Clear();
            return;
        }

        long now = _time.GetTimestamp();
        var box = mark.Box is { Shows: true } shows ? shows : (BrowserBox?)null;
        if (mark.Kind == BrowserMarkKind.Hold)
        {
            if (Ring is null || _ringLet is not null)
            {
                _ringSince = now;
            }

            (Ring, _ringLet) = (box, null);
            return;
        }

        _flashed = now;
        if (box is not null)
        {
            _ringSince = Ring is null ? now - _time.TimestampFrequency : _ringSince;   // a ring nobody held shows whole at once
            Ring = box;
        }

        // A mark with nothing to ring leaves one already fading as it was (2026-12-24, the review's #26: a read long after a click lit its ring again).
        _ringLet = Ring is null ? null : box is null ? _ringLet ?? now : now;
        if (mark is { X: { } x, Y: { } y })
        {
            (_ripple, _rippleSince) = ((x, y), now);
        }

        if (mark.Kind is BrowserMarkKind.ScrollUp or BrowserMarkKind.ScrollDown)
        {
            (_chevronUp, _chevronSince) = (mark.Kind == BrowserMarkKind.ScrollUp, now);
        }
    }

    /// <summary>The ring, the ripple and the chevron gone at once: a refusal, a page load, the window's size.</summary>
    public void Clear()
    {
        Ring = null;
        _ringLet = null;
        _ripple = null;
        _chevronUp = null;
    }

    /// <summary>The page's glow now, 0 to 1.</summary>
    public double EdgeLevel
    {
        get
        {
            double flash = _flashed is { } at ? 1 - Part(at, FlashTime) : 0;
            return Switched() * (Steady + (1 - Steady) * flash);
        }
    }

    /// <summary>The ring now, 0 to 1.</summary>
    public double RingLevel => Ring is null ? 0 : Part(_ringSince, RingIn) * (_ringLet is { } let ? 1 - Part(let, RingOut) : 1);

    /// <summary>The ripple's place and how far it has run (0 to 1); null with none.</summary>
    public (double X, double Y, double Run)? Ripple => _ripple is { } p && Part(_rippleSince, RippleTime) is < 1 and var run ? (p.X, p.Y, run) : null;

    /// <summary>The chevron's way and level; null with none.</summary>
    public (bool Up, double Level)? Chevron => _chevronUp is { } up && Part(_chevronSince, ChevronTime) is < 1 and var run ? (up, 1 - run) : null;

    /// <summary>Whether something is still changing: the window goes on redrawing.</summary>
    public bool Moving =>
        (_switched is { } s && Part(s, Fade) < 1) || (_flashed is { } f && Part(f, FlashTime) < 1)
        || (Ring is not null && (Part(_ringSince, RingIn) < 1 || (_ringLet is { } r && Part(r, RingOut) < 1)))
        || Ripple is not null || Chevron is not null;

    private double Switched()
    {
        double to = On ? 1 : 0;
        return _switched is { } at ? _switchedFrom + (to - _switchedFrom) * Part(at, Fade) : to;
    }

    private double Part(long since, TimeSpan of) => Math.Clamp(_time.GetElapsedTime(since) / of, 0, 1);

    // ── Places ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The pixels the page's content takes of an area <paramref name="area"/> wide or high: the CSS size at the page's zoom and the window's DPI,
    /// which leaves a scrollbar out; the whole area when that can't be the page (a pinch zoom, no answer).
    /// </summary>
    public static double Content(int area, double css, double zoom, uint dpi)
    {
        double pixels = css * zoom * Math.Max(dpi, 96u) / 96;
        return double.IsFinite(pixels) && pixels <= area + 1.5 && pixels >= area * 0.8 ? pixels : area;
    }

    /// <summary>
    /// Where <paramref name="box"/> falls in the page's area (pixels from its top-left, not clipped: a side past the edge stays past it); null when
    /// nothing of it shows. <paramref name="viewport"/> null: the fractions are of the whole area.
    /// </summary>
    public static BarRect? Map(BrowserBox box, int width, int height, BrowserViewport? viewport, uint dpi)
    {
        if (!box.Shows || width <= 0 || height <= 0)
        {
            return null;
        }

        double w = viewport is null ? width : Content(width, viewport.Width, viewport.Zoom, dpi);
        double h = viewport is null ? height : Content(height, viewport.Height, viewport.Zoom, dpi);
        int Pixel(double part, double of) => (int)Math.Round(Math.Clamp(part, -2, 3) * of, MidpointRounding.AwayFromZero);
        return new BarRect(Pixel(box.Left, w), Pixel(box.Top, h), Pixel(box.Right, w), Pixel(box.Bottom, h));
    }

    /// <summary>A rectangle grown by <paramref name="by"/> on every side.</summary>
    public static BarRect Grown(BarRect r, int by) => new(r.Left - by, r.Top - by, r.Right + by, r.Bottom + by);

    /// <summary>What of <paramref name="r"/> lies in an area <paramref name="width"/> by <paramref name="height"/>; null for nothing.</summary>
    public static BarRect? Clipped(BarRect r, int width, int height)
    {
        var c = new BarRect(Math.Max(0, r.Left), Math.Max(0, r.Top), Math.Min(width, r.Right), Math.Min(height, r.Bottom));
        return c.Width > 0 && c.Height > 0 ? c : null;
    }

    // ── Pixels (premultiplied BGRA, top row first) ──────────────────────────

    /// <summary>The glow's alpha <paramref name="distance"/> pixels in from the page's edge: strongest there, falling off as a square to nothing at <paramref name="depth"/>.</summary>
    public static byte EdgeAlphaAt(double distance, int depth)
    {
        double t = Math.Clamp(1 - distance / Math.Max(1, depth), 0, 1);
        return (byte)Math.Round(EdgeAlpha * t * t);
    }

    /// <summary>The glow round the inside of a <paramref name="width"/> by <paramref name="height"/> bitmap (cleared before): its edges alone are touched.</summary>
    public static void PaintEdge(Span<uint> pixels, int width, int height, int depth, uint color)
    {
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
        {
            return;
        }

        var ramp = new uint[depth + 1];
        for (int d = 0; d <= depth; d++)
        {
            ramp[d] = Premultiplied(color, EdgeAlphaAt(d, depth));
        }

        for (int y = 0; y < height; y++)
        {
            int fromTop = Math.Min(y, height - 1 - y);
            var row = pixels.Slice(y * width, width);
            for (int x = 0; x < width; x++)
            {
                int near = Math.Min(x, width - 1 - x);
                if (near >= depth && fromTop >= depth)
                {
                    x = Math.Max(x, width - 1 - depth);   // the middle of a row has nothing
                    continue;
                }

                row[x] = ramp[Math.Min(depth, Math.Min(near, fromTop))];
            }
        }
    }

    /// <summary>
    /// A rounded ring on <paramref name="ring"/> (its line's middle; places in the area) with a soft edge outside, into the bitmap of
    /// <paramref name="clip"/> (cleared before).
    /// </summary>
    public static void PaintRing(Span<uint> pixels, BarRect clip, BarRect ring, double line, double corner, double halo, uint color)
    {
        int width = clip.Width, height = clip.Height;
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
        {
            return;
        }

        double cx = (ring.Left + ring.Right) / 2.0, cy = (ring.Top + ring.Bottom) / 2.0, hw = ring.Width / 2.0, hh = ring.Height / 2.0;
        double r = Math.Min(corner, Math.Min(hw, hh)), reach = line / 2 + halo + 1;
        for (int y = 0; y < height; y++)
        {
            double py = clip.Top + y + 0.5 - cy, qy = Math.Abs(py) - hh + r;
            bool middle = Math.Abs(py) < hh - r - reach;
            for (int x = 0; x < width; x++)
            {
                double px = clip.Left + x + 0.5 - cx;
                if (middle && Math.Abs(px) < hw - reach)
                {
                    int to = (int)Math.Floor(cx + hw - reach - clip.Left);   // nothing inside the ring
                    x = Math.Max(x, Math.Min(width, to) - 1);
                    continue;
                }

                double qx = Math.Abs(px) - hw + r;
                double d = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r;
                double solid = Math.Clamp(line / 2 + 0.5 - Math.Abs(d), 0, 1);
                double soft = halo > 0 && d > 0 ? Math.Clamp(1 - (d - line / 2) / halo, 0, 1) : 0;
                double alpha = Math.Max(solid, 0.4 * soft * soft);
                if (alpha > 0)
                {
                    pixels[y * width + x] = Premultiplied(color, (byte)Math.Round(255 * alpha));
                }
            }
        }
    }

    /// <summary>A chevron pointing up or down across the bitmap (cleared before).</summary>
    public static void PaintChevron(Span<uint> pixels, int width, int height, double line, bool up, uint color)
    {
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
        {
            return;
        }

        double inset = line / 2 + 1, tip = up ? inset : height - inset, foot = up ? height - inset : inset, mid = width / 2.0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                double d = Math.Min(ToSegment(px, py, inset, foot, mid, tip), ToSegment(px, py, width - inset, foot, mid, tip));
                double alpha = Math.Clamp(line / 2 + 0.5 - d, 0, 1);
                if (alpha > 0)
                {
                    pixels[y * width + x] = Premultiplied(color, (byte)Math.Round(255 * alpha));
                }
            }
        }
    }

    private static double ToSegment(double x, double y, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
        double t = length > 0 ? Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0, 1) : 0;
        double ex = x - ax - t * dx, ey = y - ay - t * dy;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    /// <summary>A COLORREF at <paramref name="alpha"/> as one premultiplied BGRA pixel.</summary>
    public static uint Premultiplied(uint colorRef, byte alpha)
    {
        uint Part(int shift) => ((colorRef >> shift) & 0xFF) * alpha / 255;
        return ((uint)alpha << 24) | (Part(0) << 16) | (Part(8) << 8) | Part(16);
    }
}
