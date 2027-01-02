using System.Numerics;
using Content.Client.Shuttles.UI;
using Content.Client._WG.SectorControl;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using static Content.Client._WG.AsfWatch.WGWatchSurface;

namespace Content.Client._WG.AsfWatch;

/// <summary>A mark on one window's chart. It keeps its number, so deleting a fix never renames the others.</summary>
internal readonly record struct WGWatchFix(int Number, Vector2 Position)
{
    internal string Name => Loc.GetString("wg-watch-fix", ("n", Number));
}

/// <summary>North-up radar graticule and public sector plot. The radar itself still draws every contact.</summary>
internal sealed class WGWatchPlot : Control
{
    internal const int MaxLegs = 16, MaxFixes = 32;
    private readonly WGSectorMapControl _publicMap = new();
    private readonly List<WGSectorLandmarkView> _landmarks = new();
    private readonly Font _font = Face("Mono", 9);
    private readonly Font _large = Face("Mono", 18);
    private readonly Texture _phosphor = Art("phosphor");
    private readonly IGameTiming _time = IoCManager.Resolve<IGameTiming>();
    private Vector2 _centre;
    private Vector2? _drag;
    private MapId _map;
    private float _range = 16000;
    private TimeSpan _next;
    private float _angle = .62f;
    private readonly Vector2[] _wedge = new Vector2[3];
    private static readonly Vector2 Mid = new(345, 250);
    internal ShuttleNavControl? Radar;
    internal bool Chart, Grid = true, Names = true, Fan, Rings = true, Sweep = true, BearingLine, VariableRing;
    internal Vector2 Cursor, Home;
    internal readonly List<Vector2> Legs = new();
    internal readonly List<WGWatchFix> Fixes = new();
    internal Action? Changed;
    internal bool Tools;
    /// <summary>The Vanguard plotter draws the public chart on paper and the radar in amber.</summary>
    internal bool Vanguard;
    private Vector2 _pen = Mid;
    private TimeSpan _lastStroke;
    /// <summary>Metres from the middle of the screen to its edge.</summary>
    internal float Range => Chart ? _range : Radar?.WorldRange ?? 256f;
    /// <summary>The position in the middle of the screen.</summary>
    internal Vector2 Origin => Chart ? _centre : Home + (Radar?.Offset ?? Vector2.Zero);
    private float Scale => (Chart ? Mid.X : 246f) / Range;

    public WGWatchPlot()
    {
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Ignore;
    }

    private static Vector2 Flip(Vector2 p) => new(p.X, -p.Y);
    private Vector2 Pixel(Vector2 p) => Mid + Flip(p - Origin) * Scale;
    private Vector2 World(Vector2 p) => Origin + Flip(p - Mid) / Scale;
    internal void Zoom(float amount)
    {
        if (Chart)
            _range = Math.Clamp(_range * amount, 500, 60000);
        else
            Radar?.WatchZoom(amount);
    }

    internal void Centre(bool focus = false)
    {
        if (Chart)
        {
            _centre = focus ? Cursor : Vector2.Zero;
            _range = focus ? MathF.Min(_range, 5000) : Math.Clamp(MathF.Max(16000, Home.Length() * 1.7f), 500, 60000);
        }
        else
            Radar?.WatchCentre();
    }

    internal void Drag(Vector2 delta, bool ball)
    {
        if (ball)
        {
            Cursor += Flip(delta) / Scale;
            if (Chart || Vanguard)
                Changed?.Invoke();
        }
        else if (Chart)
            _centre += Flip(delta) / Scale;
        else if (Radar != null)
            Radar.TargetOffset = Radar.Offset += Flip(delta) / Scale;
    }

    internal void Pick(Vector2 p)
    {
        Cursor = World(p);
        Changed?.Invoke();
    }

    /// <summary>Marks the cursor, or finds the fix that is already there. A full chart loses its oldest fix.</summary>
    internal WGWatchFix AddFix()
    {
        foreach (var known in Fixes)
            if (known.Position == Cursor)
                return known;
        if (Fixes.Count >= MaxFixes)
            Fixes.RemoveAt(0);
        var fix = new WGWatchFix(Fixes.Count == 0 ? 1 : Fixes[^1].Number + 1, Cursor);
        Fixes.Add(fix);
        return fix;
    }

    internal static string PositionText(Vector2 position)
    {
        var brg = (int)MathF.Round(MathF.Atan2(position.X, position.Y) * 180 / MathF.PI + 360) % 360;
        return Loc.GetString("wg-watch-position", ("bearing", brg.ToString("000")),
            ("km", (position.Length() / 1000).ToString("0.00")));
    }

    /// <summary>A grid figure in kilometres; adding zero turns a rounded "-0" into "0".</summary>
    private static string Axis(float metres) => (MathF.Round(metres / 1000, 2) + 0f).ToString("0.##");

    internal void ReadMap(EntityUid desk)
    {
        var em = IoCManager.Resolve<IEntityManager>();
        if (!em.TryGetComponent(desk, out TransformComponent? transform))
            return;
        if (_map != transform.MapID)
        {
            _map = transform.MapID;
            Legs.Clear();
            Fixes.Clear();
            Cursor = Home = em.System<SharedTransformSystem>().GetWorldPosition(desk);
            Centre();
        }
        Home = em.System<SharedTransformSystem>().GetWorldPosition(desk);
        if (_time.RealTime >= _next)
        {
            _publicMap.CollectLandmarks(_map, _landmarks);
            _next = _time.RealTime + TimeSpan.FromSeconds(1);
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            Pick(args.RelativePosition);
        else if (args.Function == EngineKeyFunctions.UIRightClick)
            _drag = args.RelativePosition;
        else
            return;
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_drag is not { } previous)
            return;
        Drag(previous - args.RelativePosition, false);
        _drag = args.RelativePosition;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        _drag = null;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        Zoom(MathF.Pow(.79f, args.Delta.Y));
        args.Handle();
    }

    private void Line(DrawingHandleScreen h, Vector2 from, Vector2 to, Color ink) =>
        h.DrawLine(from * UIScale, to * UIScale, ink);

    private void Text(DrawingHandleScreen h, string text, float x, float y, Color ink, bool big = false) =>
        h.DrawString(big ? _large : _font, new Vector2(x,y - (big ? 22 : 12)) * UIScale, text, UIScale, ink);

    private void Cross(DrawingHandleScreen h, Vector2 pos, Color ink, int size = 8)
    {
        if (!Inside(pos))
            return;
        h.DrawCircle(pos * UIScale, size * UIScale, ink, false);
        Line(h, pos - new Vector2(size + 4,0), pos + new Vector2(size + 4,0), ink);
        Line(h, pos - new Vector2(0,size + 4), pos + new Vector2(0,size + 4), ink);
    }

    private static bool Inside(Vector2 p) => p.X >= -10 && p.X <= 700 && p.Y >= -10 && p.Y <= 510;
    private static Vector2 Unit(float a) => new(MathF.Cos(a),MathF.Sin(a));

    internal void Scope(DrawingHandleScreen h)
    {
        const float r = 216;
        if (Vanguard)
            h.DrawRect(PixelSizeBox, C("#21150e"));
        else
            h.DrawTextureRect(_phosphor, new UIBox2(Vector2.Zero, Mid * (2 * UIScale)));
        var mint = C(Vanguard ? "#ffa743" : "#79d4ac");
        var faint = mint.WithAlpha(.035f);
        for (var i = -6; i <= 6; i++)
        {
            var d = 54 * i;
            Line(h,new(Mid.X+d,0),new(Mid.X+d,500),faint);
            Line(h,new(0,Mid.Y+d),new(690,Mid.Y+d),faint);
        }
        if (Rings)
            for (var i=1; i<4; i++)
                h.DrawCircle(Mid * UIScale, i * 54 * UIScale, mint.WithAlpha(.40f),false);
        for (var i=0; i<360; i++)
        {
            var dir = Unit((i-90)*MathF.PI/180);
            var tip = Mid + dir*r;
            Line(h,tip,tip-dir*(i%10==0 ? 8 : i%5==0 ? 5 : 2),mint.WithAlpha(i%5==0 ? .88f : .5f));
            if (i%30!=0)
                continue;
            var p = Mid + dir * 231;
            if (i%90 == 0)
            {
                Line(h,Mid,tip,mint.WithAlpha(.48f));
                Text(h,L("cardinal-"+i),p.X-4,p.Y+4,C(Vanguard ? "#ffebbc" : "#d9f6df"));
            }
            else
            {
                for (var j=0; j<r; j+=7)
                    Line(h,Mid+dir*j,Mid+dir*(j+3),mint.WithAlpha(.21f));
                Text(h,i.ToString("000"),p.X-10,p.Y+4,mint);
            }
        }
        h.DrawCircle(Mid*UIScale,r*UIScale,mint.WithAlpha(.83f),false);
        if (Sweep)
        {
            var beam = Vanguard ? C("#ff982b") : C("#36ff91");
            _angle = (float)(_time.RealTime.TotalSeconds * .62 % Math.Tau);
            _wedge[0] = Mid * UIScale;
            _wedge[1] = (Mid + Unit(_angle) * r) * UIScale;
            for (var i = 1; i <= 48; i++)
            {
                _wedge[2] = (Mid + Unit(_angle - i * .012f) * r) * UIScale;
                h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _wedge,
                    beam.WithAlpha(.216f * MathF.Pow(1 - i / 49f, 2)));
                _wedge[1] = _wedge[2];
            }
            Line(h,Mid,Mid+Unit(_angle)*r,C(Vanguard ? "#ffdb88" : "#99ffb9"));
        }
    }

    private void ChartFace(DrawingHandleScreen h)
    {
        h.DrawRect(PixelSizeBox, C(Vanguard ? "#e3cda4" : "#0c1e30"));
        var blue = C(Vanguard ? "#443125" : "#99d2f3");
        var gold = C(Vanguard ? "#a52b20" : Brass);
        var home = C(Vanguard ? "#264d45" : Jade);
        var centre = Pixel(Vector2.Zero);
        var step = 100f;
        while (step*Scale < 78)
            step *= step is 200 or 2000 or 20000 ? 2.5f : 2f;
        if (Grid)
        {
            var dx = step*Scale;
            for (var x = centre.X % dx; x<690; x+=dx)
            {
                Line(h,new(x,0),new(x,500),blue.WithAlpha(Vanguard ? .21f : .09f));
                if (x<635) Text(h,Axis(World(new(x,0)).X),x+4,456,blue.WithAlpha(.68f));
            }
            for (var y = centre.Y % dx; y<500; y+=dx)
            {
                Line(h,new(0,y),new(690,y),blue.WithAlpha(Vanguard ? .21f : .09f));
                if (y<455) Text(h,Axis(World(new(0,y)).Y),649,y-4,blue.WithAlpha(.68f));
            }
        }
        if (Inside(centre))
        {
            Cross(h,centre,blue,4);
            Text(h,L("origin"),centre.X+8,centre.Y-10,blue);
        }
        if (Fan)
        {
            var delta = Pixel(Cursor)-centre;
            var a = MathF.Atan2(delta.Y,delta.X);
            _wedge[0] = centre * UIScale;
            _wedge[1] = (centre + Unit(a-.022f)*1600) * UIScale;
            _wedge[2] = (centre + Unit(a+.022f)*1600) * UIScale;
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _wedge, gold.WithAlpha(.065f));
            Line(h,centre,Pixel(Cursor),gold);
            for (var d=delta.Length()+4;d<1200;d+=12)
                Line(h,centre+Unit(a)*d,centre+Unit(a)*(d+6),gold.WithAlpha(.64f));
        }
        foreach (var blip in _landmarks)
        {
            // A chart is a record of reported positions. Current ship locations belong on the scanner.
            if (blip.Kind != WGSectorBlipKind.Station)
                continue;
            var pos = Pixel(blip.Position);
            if (!Inside(pos))
                continue;
            Cross(h,pos,blue,4);
            if (Names && Vector2.DistanceSquared(pos, Pixel(Home)) > 28*28)
                Text(h,blip.Name,pos.X+8,pos.Y-6,blue);
        }
        var start = Pixel(Home);
        Cross(h,start,home,6);
        if (Names && Inside(start))
            Text(h,L(Vanguard ? "pdv-home" : "lantern"),start.X+11,start.Y+18,home);
        for (var i=0;i<Legs.Count;i++)
        {
            var end = Pixel(Legs[i]);
            Line(h,start,end,gold);
            Cross(h,end,gold,5);
            if (Inside(end))
                Text(h,(i+1).ToString("00"),end.X+9,end.Y+15,gold);
            start = end;
        }
        foreach (var fix in Fixes)
        {
            var mark = Pixel(fix.Position);
            Cross(h,mark,gold);
            if (Names && Inside(mark))
                Text(h,fix.Name,mark.X-17,mark.Y-18,gold);
        }
        if (Vanguard)
            PlotterHead(h);
        Text(h,L("overview"),18,27,blue);
        Text(h,L("reports"),18,46,blue);
        Line(h,new(14,480),new(14+step*Scale,480),blue);
        Text(h,Loc.GetString("wg-watch-km", ("n",(step/1000).ToString("0.##"))),21+step*Scale,484,blue);
    }

    // The carriage chases the selected point, never a contact from the private roster.
    private void PlotterHead(DrawingHandleScreen h)
    {
        var target = Vector2.Clamp(Pixel(Cursor), new Vector2(10, 45), new Vector2(680, 458));
        var now = _time.RealTime;
        var elapsed = Math.Clamp((float)(now - _lastStroke).TotalSeconds, 0f, .08f);
        _lastStroke = now;
        var delta = target - _pen;
        var travel = 490f * elapsed;
        _pen = delta.LengthSquared() <= travel * travel ? target : _pen + Vector2.Normalize(delta) * travel;

        var x = _pen.X;
        var rail = C("#503b2c");
        Line(h, new(0, 4), new(690, 4), rail);
        Line(h, new(0, 7), new(690, 7), rail);
        Line(h, new(x, 9), _pen - new Vector2(0, 9), rail.WithAlpha(.56f));
        h.DrawRect(new UIBox2(new Vector2(x - 14, 1) * UIScale, new Vector2(x + 14, 12) * UIScale), rail);
        h.DrawCircle(new Vector2(x, 6) * UIScale, 3 * UIScale, C(Brass));
        h.DrawCircle(_pen * UIScale, 5 * UIScale, C("#ab3626"), false);
    }

    protected override void Draw(DrawingHandleScreen h)
    {
        if (Chart)
            ChartFace(h);
        else if (Radar is { } radar)
        {
            var mint = C(Vanguard ? Brass : Jade);
            Text(h,L("north"),18,26,mint);
            Text(h,Loc.GetString("wg-watch-km", ("n",(216/Scale/1000).ToString("0.00"))),18,55,C(Vanguard ? "#ffe1a0" : "#dcf8e5"),true);
            Text(h,Loc.GetString("wg-watch-ring", ("n",(54/Scale).ToString("0.#"))),18,78,mint);
            if (!Tools)
                Text(h,L(radar.ShowIFF ? "iff-on" : "iff-off"),590,24,mint);
            var p = Pixel(Cursor);
            if (BearingLine)
                Line(h,Pixel(Home),p,C(Brass));
            var radius = (p - Pixel(Home)).Length();
            if (VariableRing && radius < 1100)
                h.DrawCircle(Pixel(Home)*UIScale,radius*UIScale,C(Brass),false);
            if (!Tools)
            {
                Text(h,L("cursor"),18,464,C(Brass));
                Text(h,L("manual-pick"),18,482,mint);
            }
        }
        if (Cursor != Home || Chart)
            Cross(h,Pixel(Cursor),C(Vanguard && Chart ? "#962519" : Brass));
        if (Chart || !Tools)
            Text(h,PositionText(Chart ? Cursor : Cursor-Home),548,480,C(Vanguard ? (Chart ? "#362515" : "#ffe1a0") : "#daeee6"));
        if (Vanguard && Chart)
            return;
        var stripe = new Color(0,0,0,14);
        for (var y=1;y<500;y+=4)
            Line(h,new(0,y),new(690,y),stripe);
    }
}
