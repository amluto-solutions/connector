using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AmlutoConnector.UI;

/// <summary>What the logo shows. Waiting: the app needs the user to type something.</summary>
public enum Look { Off, Working, Waiting, On, Bad }

/// <summary>
/// The Amluto monogram, which shows the state of the VPN. A light runs around the band while the app connects.
/// Then green spreads from the light and the logo pops into place, or it becomes red and shakes. After that it is still.
/// </summary>
public sealed class ConnectorMark : FrameworkElement
{
    // The three pieces of the monogram, and the middle line of each: the leg, the small A, the large A.
    static readonly Geometry[] Pieces = Shapes(new MatrixTransform(.1, 0, 0, -.1, 0, 560),
        "M4902 2923 c-14 -125 -58 -297 -103 -404 -17 -41 -33 -84 -36 -96 -6 -24 74 -184 504 -1005 140 -269 262 -509 270 -535 55 -179 -20 -365 -175 -436 -76 -35 -226 -32 -310 7 -124 57 -163 124 -677 1156 -59 118 -108 216 -110 218 -1 2 -42 -24 -91 -56 -49 -33 -133 -83 -186 -111 l-98 -53 21 -41 c183 -361 600 -1164 624 -1202 147 -230 392 -358 680 -358 423 1 740 292 771 708 14 182 -24 307 -181 605 -210 398 -471 903 -669 1291 -108 213 -202 394 -209 403 -11 15 -15 0 -25 -91z",
        "M2901 3894 c-81 -22 -149 -62 -218 -131 -59 -59 -72 -82 -324 -585 -144 -288 -326 -655 -405 -816 l-143 -293 152 6 c84 3 193 8 243 11 l91 6 343 694 c189 382 347 694 351 694 5 0 130 -242 278 -538 149 -296 279 -549 289 -562 l19 -24 49 29 c91 53 189 124 238 174 l49 50 -28 63 c-58 131 -475 956 -513 1013 -109 169 -302 254 -471 209z",
        "M2890 5420 c-333 -33 -638 -212 -820 -480 -68 -99 -537 -1002 -1505 -2893 l-147 -288 63 32 c89 45 262 109 403 150 110 31 121 37 141 69 13 19 224 429 470 910 935 1827 914 1787 1002 1876 321 320 868 254 1094 -132 60 -103 588 -1132 617 -1204 85 -206 96 -478 28 -678 -99 -289 -332 -498 -744 -667 -347 -142 -645 -190 -1422 -230 -684 -35 -947 -70 -1240 -164 -526 -169 -852 -565 -827 -1006 40 -696 931 -968 1400 -427 49 57 93 137 283 515 124 247 224 451 221 453 -4 5 -429 -24 -462 -31 -26 -5 -21 3 -190 -326 -187 -363 -216 -403 -324 -453 -75 -33 -217 -30 -298 8 -133 61 -188 155 -188 322 0 107 1 112 37 185 106 214 348 359 708 423 209 38 415 56 910 81 338 17 525 30 645 45 1034 131 1690 532 1899 1160 49 149 61 232 61 425 0 222 -25 357 -98 535 -54 130 -600 1191 -660 1281 -233 349 -649 550 -1057 509z");
    static readonly string[] Lines = [
        "M480,262L578,476C600,560 508,566 486,508L420,384",
        "M396,322L337,214C320,178 278,178 262,224L196,362",
        "M184,436L142,516C120,566 22,570 22,492C22,446 60,416 130,405C240,392 330,392 396,352C446,320 462,258 436,205L377,92C350,20 250,20 222,92L58,398"];
    // The large A crosses itself. These areas divide it, so that a slice cannot colour the part next to it.
    static readonly string[] Areas = [
        "M83,620V475L105,431L220,420H620V620Z",
        "M-20,416L42,392L70,381L103,373L200,362L300,350L370,325L410,285L420,249H620V421H220L105,432L86,476V620H-20Z",
        "M-20,416L42,392L70,381L103,373L200,362L300,350L370,325L410,285L420,252H620V-20H-20Z"];

    sealed record Slice(double At, double Tone, Geometry Shape);
    static readonly Task<Slice[]> Slices = Task.Run(Cut);
    const double Lap = 2.2, Tail = .62, Spread = .62, SpreadBad = .26, Drain = .55;

    static Geometry[] Shapes(Transform? t, params string[] data) => data.Select(d => { var g = PathGeometry.CreateFromGeometry(Geometry.Parse("F1 " + d)); g.Transform = t; g.Freeze(); return (Geometry)g; }).ToArray();

    /// <summary>Cuts the band into thin slices, in the order in which the light passes them. This runs one time, not on the UI thread.</summary>
    static Slice[] Cut()
    {
        const double step = 24, half = 42; var all = new List<Slice>(); var areas = Shapes(null, Areas);
        var lines = Lines.Select(d => PathGeometry.CreateFromGeometry(Geometry.Parse(d))).ToArray();
        double[] length = lines.Select(Length).ToArray(); double before = 0, total = length.Sum();
        for (int k = 0; k < 3; k++)
        {
            int n = (int)Math.Round(length[k] / step), area = 2; var mine = new List<(int Area, double At, double Tone, Geometry Shape)>();
            for (int i = 0; i < n; i++)
            {
                lines[k].GetPointAtFractionLength((i + .5) / n, out Point m, out _);
                if (k == 2) { if (area == 2 && m.X < 85) area = 3; else if (area == 3 && m.X > 400 && m.Y < 250) area = 4; }
                var (a1, a2) = Edge(i == 0 ? -.09 : (double)i / n); var (b1, b2) = Edge(i == n - 1 ? 1.09 : (i + 1.1) / n);
                var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(a1, true, true); o.PolyLineTo([b1, b2, a2], false, false); }
                mine.Add((area, (before + (i + .5) / n * length[k]) / total, Math.Clamp(m.X / 599 * .55 + (560 - m.Y) / 543 * .45, 0, 1), g));
            }
            for (int i = 0; i < n; i++)
            {
                if (k < 2) { Add(mine[i], null); continue; }
                // Near a border both sides draw the slice, so that no gap shows.
                foreach (int z in mine.Skip(i - 3).Take(i < 3 ? i + 4 : 7).Select(x => x.Area).Distinct()) Add(mine[i], areas[z - 2]);
            }
            before += length[k];

            void Add((int, double At, double Tone, Geometry Shape) x, Geometry? within)
            {
                var g = Geometry.Combine(Pieces[k], x.Shape, GeometryCombineMode.Intersect, null, .3, ToleranceType.Absolute);
                if (within is not null) g = Geometry.Combine(g, within, GeometryCombineMode.Intersect, null, .3, ToleranceType.Absolute);
                if (g.IsEmpty()) return;
                var flat = new StreamGeometry(); using (var o = flat.Open()) g.GetFlattenedPathGeometry(.8, ToleranceType.Absolute).Figures.ToList().ForEach(f => { o.BeginFigure(f.StartPoint, true, true); foreach (var q in f.Segments) o.PolyLineTo(q is PolyLineSegment m ? m.Points : [((LineSegment)q).Point], false, false); });
                flat.Freeze(); all.Add(new(x.At, x.Tone, flat));   // straight lines are much faster to draw than curves
            }
            (Point, Point) Edge(double u)
            {
                double at = Math.Clamp(u, 0, 1), more = (u - at) * length[k]; lines[k].GetPointAtFractionLength(at, out Point p, out Point dir);
                var t = (Vector)dir; t.Normalize(); p += t * more; var side = new Vector(-t.Y, t.X) * half; return (p + side, p - side);
            }
        }
        return all.OrderBy(s => s.At).ToArray();

        static double Length(PathGeometry g)
        {
            double sum = 0; var f = g.GetFlattenedPathGeometry(.1, ToleranceType.Absolute).Figures[0]; Point from = f.StartPoint;
            foreach (var s in f.Segments) foreach (Point p in s is PolyLineSegment m ? m.Points : [((LineSegment)s).Point]) { sum += (p - from).Length; from = p; }
            return sum;
        }
    }

    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(Look), typeof(ConnectorMark), new(Look.Off, (d, e) => ((ConnectorMark)d).Turn((Look)e.OldValue)));
    public Look Look { get => (Look)GetValue(LookProperty); set => SetValue(LookProperty, value); }
    /// <summary>The colour of the logo at rest. A change of the theme changes it, and the logo is then drawn again.</summary>
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(ConnectorMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    static readonly DependencyProperty BeatProperty = DependencyProperty.Register("Beat", typeof(double), typeof(ConnectorMark), new(0.0, (d, _) => ((ConnectorMark)d).Beat()));

    /// <summary>True while the logo moves. A logo that is still uses no processor time.</summary>
    public bool IsMoving { get; private set; }
    public double Zoom { get; private set; } = 1;
    public double Shift { get; private set; }

    readonly Stopwatch _clock = new();
    double _time, _run, _glow, _from, _to, _from0, _to0, _mix = 1; bool _fresh;
    Look _paint = Look.On, _paintBefore = Look.On;

    public ConnectorMark()
    {
        IsVisibleChanged += (_, _) => Rest();
        // Another profile is not a change of state, so its state shows immediately.
        DataContextChanged += (_, _) => { _fresh = true; Rest(); Dispatcher.BeginInvoke(() => _fresh = false, System.Windows.Threading.DispatcherPriority.Loaded); };
    }

    static bool Fills(Look l) => l is Look.On or Look.Bad or Look.Waiting;

    /// <summary>Shows the present state without the movement that leads to it.</summary>
    void Rest()
    {
        _time = 9; _glow = 0; _mix = 1; Zoom = 1; Shift = 0; bool full = Fills(Look); if (full) _paint = Look;
        _from = _from0 = full ? -.05 : 0; _to = _to0 = full ? 1.05 : 0;
        if (Look == Look.Working && IsVisible && SystemParameters.ClientAreaAnimation) { _run = 0; Run(); } else Stop();
        InvalidateVisual();
    }

    void Turn(Look was)
    {
        if (_fresh || !IsVisible || !SystemParameters.ClientAreaAnimation) { Rest(); return; }
        _time = 0; bool empty = _to - _from < .01; _from0 = _from; _to0 = _to;
        if (Fills(Look))
        {
            if (empty) _from0 = _to0 = was == Look.Working ? Light : .5;
            if (Look != _paint) { _paintBefore = _paint; _paint = Look; _mix = empty ? 1 : 0; }
        }
        if (Look == Look.Working && _glow == 0) _run = 0;
        Run();
    }

    void Run()
    {
        if (IsMoving) return; IsMoving = true; _clock.Restart();
        var a = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever }; Timeline.SetDesiredFrameRate(a, 60); BeginAnimation(BeatProperty, a);
    }
    void Stop() { if (!IsMoving) return; IsMoving = false; BeginAnimation(BeatProperty, null); }

    void Beat()
    {
        if (!IsMoving) return;
        double dt = Math.Min(.1, _clock.Elapsed.TotalSeconds); if (dt < .001) return; _clock.Restart(); _time += dt;
        if (Look == Look.Working) { _run += dt; _glow = Math.Min(1, _glow + dt * 5); } else if (_glow > 0) { _run += dt; _glow = Math.Max(0, _glow - dt * 3.5); }
        _mix = Math.Min(1, _mix + dt * 4);
        if (Fills(Look)) { double z = Ease(_time / (Look == Look.Bad ? SpreadBad : Spread)); _from = Between(_from0, -.05, z); _to = Between(_to0, 1.05, z); }
        else if (_to0 > _from0) { double z = Ease(_time / Drain); _from = Between(_from0, _to0 + .05, z); if (z >= 1) _from = _to = _from0 = _to0 = 0; }

        Zoom = 1; Shift = 0; double end = Drain;
        if (Look == Look.On)
        {
            double q = _time - Spread + .2; end = Spread + .7;
            if (q < 0) Zoom = 1 - .07 * Smooth(_time / (Spread - .2)); else if (q < .9) Zoom = 1 - Math.Exp(-8.5 * q) * (.07 * Math.Cos(q * 17) - .26 * Math.Sin(q * 17));
        }
        else if (Look == Look.Bad) { double q = _time - .17; end = .8; if (q is > 0 and < .6) Shift = 30 * Math.Sin(q * 2 * Math.PI * 6.5) * Math.Pow(1 - q / .6, 1.4); }
        else if (Look == Look.Waiting) end = Spread + .1;
        if (Look != Look.Working && _time > end && _glow == 0 && _mix >= 1) Rest(); else Draw();
    }

    // The band is an open line. So the light swings from one end to the other and back, slowly at the ends, and never jumps.
    double Light => (1 - Math.Cos(Math.PI * _run / Lap)) / 2;
    /// <summary>The seconds since the light was at this place of the band. Its tail is brighter where the light was a moment ago.</summary>
    double Since(double at)
    {
        double now = Math.PI * _run / Lap, there = Math.Acos(1 - 2 * Math.Clamp(at, 0, 1)), round = 2 * Math.PI, m = now % round;
        double ago = Math.Min((m - there + round) % round, (m + there) % round);
        return ago > now ? double.MaxValue : ago * Lap / Math.PI;
    }

    static double Between(double a, double b, double t) => a + (b - a) * t;
    static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2; }
    static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)Math.Round(Between(a.R, b.R, t)), (byte)Math.Round(Between(a.G, b.G, t)), (byte)Math.Round(Between(a.B, b.B, t)));
    static (Color Low, Color High) Green => Theme.Dark ? (Color.FromRgb(0x2F, 0xB8, 0x73), Color.FromRgb(0x8D, 0xF0, 0xB4)) : (Color.FromRgb(0x0F, 0x6A, 0x3B), Color.FromRgb(0x35, 0xB0, 0x6F));

    // Each picture of a movement goes into this layer. InvalidateVisual would start a layout pass of the window each time.
    readonly DrawingGroup _layer = new();
    protected override void OnRender(DrawingContext c) { Draw(); c.DrawDrawing(_layer); }

    void Draw()
    {
        using DrawingContext c = _layer.Open();
        double s = Math.Min(ActualWidth / 600, ActualHeight / 556);
        c.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight));   // the pointer finds the logo between the pieces too
        if (s <= 0) return;
        double z = s * Zoom; c.PushTransform(new MatrixTransform(z, 0, 0, z, ActualWidth / 2 + (Shift - 299.5 * Zoom) * s, ActualHeight / 2 - 289 * z));
        Color off = Colour("Off"), wait = Colour("Wait"), bad = Colour("Bad"); var (low, high) = Green;
        bool full = _to - _from > 1.09 && _mix >= 1 && _glow == 0, any = _to - _from > .005;
        Brush whole = !full ? Ink ?? new SolidColorBrush(off) : _paint == Look.On ? new LinearGradientBrush(low, high, new Point(0, 560), new Point(599, 17)) { MappingMode = BrushMappingMode.Absolute } : new SolidColorBrush(_paint == Look.Bad ? bad : wait);
        foreach (var p in Pieces) c.DrawGeometry(whole, null, p);
        if (!full && (any || _glow > 0) && Slices.IsCompletedSuccessfully)
            foreach (var x in Slices.Result)
            {
                double on = 0; Color v = off;
                if (_glow > 0)
                {
                    double ago = Since(x.At);
                    if (ago < Tail) { on = Math.Pow(1 - ago / Tail, 1.5) * Smooth(ago / .035) * _glow; v = Blend(v, wait, on); }
                }
                if (any) { double f = Smooth((x.At - _from) / .03 + .5) * Smooth((_to - x.At) / .03 + .5); on = Math.Max(on, f); v = Blend(v, Blend(Paint(_paintBefore, x.Tone), Paint(_paint, x.Tone), _mix), f); }
                if (on > .02) c.DrawGeometry(new SolidColorBrush(v), null, x.Shape);
            }
        c.Pop();

        Color Paint(Look l, double tone) => l == Look.On ? Blend(low, high, tone) : l == Look.Bad ? bad : wait;
        Color Colour(string name) => (TryFindResource(name) as SolidColorBrush)?.Color ?? Colors.Gray;
    }
}
