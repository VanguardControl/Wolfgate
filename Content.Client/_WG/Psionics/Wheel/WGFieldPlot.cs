using System.Linq;
using System.Numerics;
using Content.Client._WG.CombatConsole;
using Content.Client._WG.Psionics.Undertow;
using Content.Client.Resources;
using Content.Shared._WG.Psionics.Perception;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Localization;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>Six-tile plot, aligned to the playing eye even in a separate UI window.</summary>
internal sealed partial class WGFieldPlot : Control
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IResourceCache _cache = default!;
    private readonly Font _font;
    private readonly WGLoadGlyph _loadGlyph = new();
    private readonly WGPsionicLookSystem _look;
    private readonly List<WGFieldContact> _valid = new();
    private readonly List<WGFieldContact> _shown = new();
    private readonly List<(Vector2 Point, WGFieldContact Contact)> _hits = new(WGPerception.ContactLimit);
    public bool NorthUp;
    public string NameText = string.Empty;
    public string BearingText = string.Empty;
    public string CountText = string.Empty;
    public Color Ink = Color.White;
    private static readonly Color Glass = Color.FromHex("#191629");
    private static readonly Color Grid = Color.FromHex("#9283AD");
    private static readonly Color Paper = Color.FromHex("#F1E5D1");

    public WGFieldPlot(WGPsionicLookSystem look)
    {
        IoCManager.InjectDependencies(this);
        _look = look;
        _font = _cache.GetFont("/Fonts/NotoSans/NotoSans-Bold.ttf",11);
        MouseFilter = MouseFilterMode.Stop;
    }

    public int Count(WGFieldBand band) => _valid.Count(mark => (mark.Bands & band) != 0);
    private static float Bearing(Vector2 delta) => (MathF.Atan2(delta.X,delta.Y)*180/MathF.PI+360)%360;
    private WGFieldBand Bands(WGFieldContact mark) => mark.Bands & (_look.Band | WGFieldBand.Critical);

    public void Refresh()
    {
        _valid.Clear();
        _shown.Clear();
        if (_look.Sample is { } sample)
        {
            foreach (var mark in sample.Contacts)
            {
                if (!_look.Locate(mark,out _,out _,false))
                    continue;
                _valid.Add(mark);
                if ((mark.Bands & _look.Band)!=0)
                    _shown.Add(mark);
            }
        }
        CountText = Loc.GetString("wg-plot-count",("seen",_shown.Count),("total",_valid.Count));
        if (_shown.Count == 0)
        {
            _look.Trace = null;
            NameText = _look.Looking ? Loc.GetString("wg-plot-empty") : string.Empty;
            BearingText = string.Empty;
            Ink = WGInstrumentTheme.Muted;
            return;
        }
        var i = _shown.FindIndex(contact => contact.Target == _look.Trace);
        var selected = _shown[Math.Max(0,i)];
        _look.Trace=selected.Target;
        Ink = WGPsionicLookSystem.Tint(Bands(selected));
        NameText = _look.ContactName(selected);
        _look.Locate(selected,out _,out var delta);
        BearingText = Loc.GetString("wg-plot-selected",("range",delta.Length().ToString("0.0")),("angle",Bearing(delta).ToString("000.0")));
        if (selected.Strength > 0)
            BearingText = Loc.GetString("wg-plot-load", ("step", selected.Strength), ("max", WGFieldSignature.Steps), ("bearing", BearingText));
    }

    public void Step(int delta)
    {
        if (_shown.Count == 0)
            return;
        var i = _shown.FindIndex(mark=>mark.Target==_look.Trace);
        _look.Trace = _shown[(i+delta+_shown.Count)%_shown.Count].Target;
        Refresh();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || _look.Sample==null)
            return;
        var best = 18*UIScale;
        foreach (var hit in _hits)
        {
            var d=Vector2.Distance(args.RelativePosition*UIScale,hit.Point);
            if (d>=best)
                continue;
            best=d;
            _look.Trace=hit.Contact.Target;
            args.Handle();
        }
        Refresh();
    }

    private Vector2 Project(Vector2 delta)
    {
        if (NorthUp)
            return new Vector2(delta.X,-delta.Y);
        var screen = _eye.WorldToScreen(delta) - _eye.WorldToScreen(Vector2.Zero);
        return screen.LengthSquared() < .000001f ? Vector2.Zero : Vector2.Normalize(screen)*delta.Length();
    }

    private void Caption(DrawingHandleScreen h, Vector2 p, string text, Color c)
    {
        var size=h.GetDimensions(_font,text,UIScale);
        h.DrawString(_font,p-size*.5f,text,UIScale,c);
    }

    protected override void Draw(DrawingHandleScreen h)
    {
        _hits.Clear();
        var centre=PixelSize/2f;
        var s=UIScale;
        var radius=MathF.Min(centre.X,centre.Y)-23*s;
        if (radius<45*s) return;
        var amber=WGInstrumentTheme.Accent;
        var sig=_look.Signature;
        var motion=_look.Reduced?0:_look.Clock;
        h.DrawRect(UIBox2.FromDimensions(Vector2.Zero,PixelSize),Glass);
        for(var i=6;i>=1;i--)
        {
            var r=radius*i/6;
            h.DrawCircle(centre,r,Grid.WithAlpha(.018f));
            var prev=centre+Vector2.UnitX*r;
            for(var j=1;j<=180;j++)
            {
                var a=j*MathF.Tau/180;
                var point=centre+new Vector2(MathF.Cos(a),MathF.Sin(a))*r;
                if(i%2==0 || j%2==0)
                    h.DrawLine(prev,point,Grid.WithAlpha(i%2==0?.55f:.24f));
                prev=point;
            }
        }
        var compass=Loc.GetString("wg-plot-compass");
        var north=Project(Vector2.UnitY);
        var east=new Vector2(-north.Y,north.X);
        for(var i=0;i<360;i+=3)
        {
            var a=i*MathF.PI/180;
            var ray=north*MathF.Cos(a)+east*MathF.Sin(a);
            var len=i%30==0?9:i%15==0?5:2;
            h.DrawLine(centre+ray*(radius-len*s),centre+ray*radius,i%30==0?amber:Paper.WithAlpha(.6f));
            if(i%30==0)
                h.DrawLine(centre+ray*11*s,centre+ray*radius,i==0?amber.WithAlpha(.5f):Grid.WithAlpha(.53f));
            if(i%90==0)
                Caption(h,centre+ray*(radius+13*s),compass[i/90].ToString(),i==0?amber:Paper);
        }
        var heading=ProjectEyeUp();
        Caption(h,new Vector2(39*s,18*s),Loc.GetString("wg-plot-bearing",("angle",heading.ToString("000.0"))),amber);
        Caption(h,new Vector2(PixelSize.X-36*s,18*s),Loc.GetString("wg-plot-range",("tiles",WGPerception.Radius)),Paper);
        if (_look.Sample is not { } sample)
        {
            Caption(h,centre,Loc.GetString(_look.Looking?"wg-field-wait":"wg-plot-off"),Paper);
            return;
        }
        // Project each contact once, including when both range labels have to hunt for a free spot.
        foreach (var mark in sample.Contacts)
        {
            if (_look.Locate(mark, out _, out var relative))
                _hits.Add((centre + Project(relative) * (radius / WGPerception.Radius), mark));
        }
        for (var i=1;i<3;i++)
        {
            for(var j=0;j<8;j++)
            {
                var q=.42f+j*MathF.PI/4;
                var at=centre+new Vector2(MathF.Sin(q),-MathF.Cos(q))*(radius*i/3-6*s);
                var occupied=false;
                foreach (var hit in _hits)
                {
                    if (Vector2.Distance(at, hit.Point) < 29 * s)
                    {
                        occupied=true;
                        break;
                    }
                }
                if (occupied)continue;
                Caption(h,at,Loc.GetString("wg-plot-tile",("range",2*i)),Paper.WithAlpha(.72f));
                break;
            }
        }
        for(var j=0;j<3;j++)
        {
            var rot=j*MathF.PI/3+motion*.12f;
            var axis=new Vector2(MathF.Cos(rot),MathF.Sin(rot));
            var prior=centre+axis*(.4f*radius);
            for(var i=1;i<=78;i++)
            {
                var a=MathF.Tau*i/78;
                var p=centre+radius*(axis*(.4f*MathF.Cos(a))+new Vector2(-axis.Y,axis.X)*(.145f*MathF.Sin(a)));
                h.DrawLine(prior,p,sig.WithAlpha(.17f));
                prior=p;
            }
        }
        if(_look.Age<1.8f)
        {
            var q=_look.Age/1.8f;
            h.DrawCircle(centre,radius*(_look.Reduced?1:1-(1-q)*(1-q)),sig.WithAlpha(1-q),false);
        }
        if(_look.Band==WGFieldBand.All && _look.Glint is >=0 and <2.7f)
        {
            var q=_look.Glint/2.7f;
            var p=centre+radius*(-.83f*Vector2.UnitY+(_look.Reduced?.2f:.06f+.28f*q)*Vector2.UnitX);
            var ghost=Color.FromHex("#CBF5FF").WithAlpha(.7f*MathF.Sin(q*MathF.PI));
            h.DrawCircle(p,2*s,ghost);
            h.DrawCircle(p+new Vector2(-6,2)*s,1.3f*s,ghost);
            h.DrawLine(p,p-new Vector2(17,1)*s,ghost.WithAlpha(.25f));
        }
        h.DrawCircle(centre,10*s,sig.WithAlpha(.18f));
        h.DrawCircle(centre,10*s,sig,false);
        var up=NorthUp?new Vector2(MathF.Sin(heading*MathF.PI/180),-MathF.Cos(heading*MathF.PI/180)):-Vector2.UnitY;
        for(var i=-4;i<=4;i++)
            h.DrawLine(centre+up*6*s,centre-up*4*s+new Vector2(up.Y,-up.X)*(s*i),sig);
        foreach (var (p, mark) in _hits)
        {
            var band=Bands(mark);
            var col=WGPsionicLookSystem.Tint(band);
            var phase=_look.Reduced?.3f:motion*.4f%1f;
            var selected=mark.Target==_look.Trace;
            if(selected)
                h.DrawLine(centre,p,col.WithAlpha(.55f));
            h.DrawCircle(p,(17+phase*7)*s,col.WithAlpha(.4f*(1-phase)),false);
            h.DrawCircle(p,18*s,col.WithAlpha(.082f));
            h.DrawCircle(p,14*s,col.WithAlpha(.16f));
            h.DrawCircle(p,11.5f*s,col);
            h.DrawCircle(p,10*s,Glass);
            WGFieldGlyph.Draw(h,p,new Vector2(6.8f*s),band,col);
            WGFieldGlyph.Draw(h,p+new Vector2(.8f,0),new Vector2(6.8f*s),band,col);
            if ((band & WGFieldBand.Power) != 0)
            {
                var blue = WGPsionicLookSystem.Tint(WGFieldBand.Power);
                _loadGlyph.Draw(h, p, Vector2.UnitX * (15 * s), -Vector2.UnitY * (15 * s), mark.Strength, blue);
            }
            if((band&WGFieldBand.Critical)!=0)
                h.DrawCircle(p,12*s,col,false);
            if(selected)
            {
                for(var sign=-1;sign<=1;sign+=2)
                for(var side=-1;side<=1;side+=2)
                {
                    var corner=p+new Vector2(sign,side)*17*s;
                    h.DrawLine(corner,corner-Vector2.UnitX*sign*7*s,Paper);
                    h.DrawLine(corner,corner-Vector2.UnitY*side*7*s,Paper);
                }
            }
        }
    }

    private float ProjectEyeUp()
    {
        var north = _eye.WorldToScreen(Vector2.UnitY)-_eye.WorldToScreen(Vector2.Zero);
        return Bearing(new Vector2(-north.X,-north.Y));
    }
}
