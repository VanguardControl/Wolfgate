using System.Numerics;
using Content.Client.Shuttles.UI;
using Content.Client._WG.SectorControl;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared._WG.AsfWatch;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using static Content.Client._WG.AsfWatch.WGWatchSurface;
using static Robust.Client.UserInterface.Controls.Label.AlignMode;

namespace Content.Client._WG.AsfWatch;

/// <summary>The two instruments share the same case and a separate access-controlled watch desk.</summary>
public sealed partial class WGWatchWindow : BaseWindow
{
    internal event Action? Detached;
    protected override void ExitedTree()
    {
        Detached?.Invoke();
        Detached = null;
        base.ExitedTree();
    }

    private readonly WGWatchSurface _face = new();
    private readonly WGWatchSurface _deck = new();
    private readonly WGWatchSurface _wing = new();
    private readonly WGWatchSurface _bar = new();
    private readonly WGWatchSurface _modal = new();
    private readonly WGWatchSurface _paper = new();
    private readonly WGWatchPlot _plot = new();
    private readonly Control _scanner = new();
    private readonly WGWatchBookView _book = new();
    private readonly IGameTiming _time = IoCManager.Resolve<IGameTiming>();
    private WGWatchEui? _access;
    private WGWatchState _state = new();
    private EntityUid _desk;
    private Label? _timeLabel;
    private int _tab;
    private bool _table;
    private bool _notes;
    private string _toast = "";
    private TimeSpan _until;

    /// <summary>Whether the public plot is selected.</summary>
    public bool IsChart => _plot.Chart;
    /// <summary>Only a physical scanner can supply a radar control.</summary>
    public ShuttleNavControl? Scanner => _plot.Radar;
    /// <summary>Whether this officer is looking at the journal.</summary>
    public bool ShowingBook => _notes;

    public WGWatchWindow()
    {
        Resizable = false;
        MouseFilter = MouseFilterMode.Stop;
        var available = IoCManager.Resolve<IUserInterfaceManager>().WindowRoot.Size;
        var design = new Vector2(1116,790);
        SetSize = available.X > 0 ? Vector2.Min(design, Vector2.Max(new Vector2(500,380),available-new Vector2(12))) : design;
        var scroll = new ScrollContainer { HScrollEnabled = true };
        AddChild(scroll);
        _face.SetSize = _face.MinSize = design;
        scroll.AddChild(_face);
        _face.Fill(0,0,1116,790,"#1c1d26");
        _face.Print("housing",8,68,1100,714);
        _face.Put(_bar,0,0,1116,65);
        _face.Put(_deck,8,68,1100,714);
        _face.Put(_scanner,36,118,690,500);
        _face.Put(_plot,36,118,690,500);
        _face.Put(_wing,752,68,338,690);
        _modal.Visible = _paper.Visible = false;
        _face.Put(_modal,0,66,1116,724);
        _face.Put(_paper,0,0,1116,790);
        _plot.Changed = RefreshWing;
    }

    protected override DragMode GetDragModeFor(Vector2 pos) => pos.Y < 65 ? DragMode.Move : DragMode.None;

    internal void Start(EntityUid desk, bool table)
    {
        _desk = desk;
        _table = table;
        if (!table)
        {
            var radar = new ShuttleNavControl { WgFitInstrument = true, WatchFace = _plot.Scope };
            _plot.Radar = radar;
            var mount = new LayoutContainer { RectClipContent = true };
            _scanner.AddChild(mount);
            mount.AddChild(radar);
            radar.SetSize = new Vector2(690,500);
            radar.WgEnableWaypoints(RadarConsoleUiKey.Key, false);
            radar.SetConsole(desk);
            radar.OnKeyBindDown += e =>
            {
                if (e.Function == EngineKeyFunctions.UIClick)
                    _plot.Pick(e.RelativePosition);
            };
        }
        _plot.ReadMap(_desk);
        _plot.Cursor = _plot.Home;
        Select(table);
    }

    internal void UpdateRadar(NavInterfaceState state)
    {
        Scanner?.UpdateState(state);
        Scanner?.WatchTools(_plot.Tools);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_desk.IsValid())
            _plot.ReadMap(_desk);
        if (_timeLabel != null)
            _timeLabel.Text = _time.CurTime.ToString(@"hh\:mm\:ss");
        if (_toast.Length > 0 && _time.RealTime > _until)
        {
            _toast = "";
            RefreshWing();
        }
    }

    internal void RefreshDesk(WGWatchEui? access)
    {
        _access = access;
        _state = access?.Snapshot ?? new WGWatchState();
        if (access == null || !_state.CanEdit)
        {
            _book.Forget();
            _toast = "";
            ReturnToDesk();
        }
        if (_notes)
            DrawBook();
        RefreshWing();
    }

    internal void ShowRoster()
    {
        if (_access == null)
            return;
        _modal.RemoveAllChildren();
        _modal.MouseFilter = MouseFilterMode.Stop;
        _modal.Fill(0,0,1116,724,"#090a14cf");
        _modal.Fill(95,52,926,604,"#b8b6ba");
        _modal.Fill(99,56,918,596,"#181925");
        _modal.Put(_access.Detail,103,60,910,588);
        _modal.Visible = true;
    }

    internal void ReturnToDesk()
    {
        _notes = _modal.Visible = _paper.Visible = false;
        _modal.RemoveAllChildren();
        _paper.RemoveAllChildren();
        RefreshWing();
    }

    /// <summary>Switch instruments, keeping the plotting table chart-only.</summary>
    public void Select(bool chart)
    {
        ReturnToDesk();
        _plot.Chart = chart || _table;
        _tab = 0;
        _scanner.Visible = !_plot.Chart;
        _plot.MouseFilter = _plot.Chart ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        Header();
        Keys();
        RefreshWing();
    }

    private void Header()
    {
        var a = _bar;
        a.RemoveAllChildren();
        a.Fill(0,0,1116,65,"#252631");
        a.Fill(0,64,1116,1,"#74697e");
        a.Print("crest",23,11,42,42);
        a.Type(L("post"),76,5,195,32,White,16,"Barlow");
        a.Type(L("brand"),76,34,198,19,Lilac,8,"Mono");
        void Tab(int x, int w, string caption, string glyph, Action act, bool on = false)
        {
            a.Key(x,0,w,64,act,L(caption),on?"#333044":null);
            a.Glyph(glyph,x+15,1,21,62,on?Lilac:Grey);
            a.Type(L(caption),x+44,0,w-45,64,on?White:Grey,11,"PlexBold");
            if (on)
                a.Fill(x,62,w,3,Lilac);
        }
        if (!_table)
            Tab(264,110,"radar","satellite-dish",()=>Select(false),!IsChart);
        Tab(374,139,"chart","map",()=>Select(true),IsChart);
        Tab(513,126,"book","book",OpenLog);
        Tab(639,135,"roster","users",()=>Edit());
        Tab(774,137,"public","globe",()=>{
            var map = new WGSectorMapWindow();
            map.OpenCentered();
            if (map.Parent != null)
                map.FitTo(map.Parent.Size);
        });
        _timeLabel = a.Type("",923,0,125,64,White,13,"Mono",Center);
        a.Key(1058,14,38,36, Close,L("close"),"#3a3748");
        a.Glyph("xmark",1058,14,38,36,White,13);
    }

    private void Edit(bool duty = false, bool file = false)
    {
        if (_access != null)
            _access.Edit(duty, file);
        else
            Toast(L("locked"));
    }

    private void Toast(string text)
    {
        _toast = text;
        _until = _time.RealTime + TimeSpan.FromSeconds(6);
        RefreshWing();
    }

    private void Keys()
    {
        var d = _deck;
        d.RemoveAllChildren();
        d.Type(L(IsChart ? "plate-chart" : "plate-radar"),82,1,377,38,"#44454c",12,"Barlow");
        d.Type(L("desk"),806,1,145,38,"#44454c",12,"Barlow");
        d.Type(L("pan"),24,660,95,24,Ink,9,"Barlow",Center);
        d.Type(L("pick"),623,660,105,24,Ink,9,"Barlow",Center);
        d.Put(new WGWatchHandle(v=>_plot.Drag(v,false),()=>_plot.Centre()) { MouseFilter=MouseFilterMode.Stop },28,581,84,80);
        d.Put(new WGWatchHandle(v=>_plot.Drag(v,true),Pick) { MouseFilter=MouseFilterMode.Stop },634,581,84,80);
        void K(int n,string name,Action press,bool? lit=null)
        {
            var x=136+94*(n%5);
            var y=585+44*(n/5);
            var hue=lit==true ? White:Ink;
            d.Key(x,y,93,42,()=>{press(); Keys(); RefreshWing();},L(name+"-tip"),null,n==9?2:lit==true?1:0);
            if (lit != null)
                d.Glyph("circle",x+8,y,14,42,lit==true?Jade:"#585961",5);
            d.Type(L(name),x+(lit==null?0:6),y,91,41,hue,10,"Barlow",Center);
        }
        K(0,"minus",()=>_plot.Zoom(.75f));
        K(1,"plus",()=>_plot.Zoom(1/.75f));
        if (IsChart)
        {
            K(2,"fan",()=>_plot.Fan=!_plot.Fan,_plot.Fan);
            K(3,"grid",()=>_plot.Grid=!_plot.Grid,_plot.Grid);
            K(4,"names-key",()=>_plot.Names=!_plot.Names,_plot.Names);
            K(5,"fit",()=>_plot.Centre());
            K(6,"focus",()=>FocusPoint());
            K(7,"plot-fix",Pick);
            K(8,"undo",()=>{ if (_plot.Legs.Count>0) _plot.Legs.RemoveAt(_plot.Legs.Count-1); });
            K(9,"leg",AddLeg);
        }
        else if (Scanner is { } radar)
        {
            K(2,"iff",()=>radar.ShowIFF=!radar.ShowIFF,radar.ShowIFF);
            K(3,"tools",()=>radar.WatchTools(_plot.Tools=!_plot.Tools),_plot.Tools);
            K(4,"sweep",()=>_plot.Sweep=!_plot.Sweep,_plot.Sweep);
            K(5,"centre",()=>_plot.Centre());
            K(6,"rings",()=>_plot.Rings=!_plot.Rings,_plot.Rings);
            K(7,"ebl",()=>_plot.BearingLine=!_plot.BearingLine,_plot.BearingLine);
            K(8,"vrm",()=>_plot.VariableRing=!_plot.VariableRing,_plot.VariableRing);
            K(9,"plot-fix",Pick);
        }
    }

    private void FocusPoint() => _plot.Centre(true);

    private void AddLeg()
    {
        if (_plot.Legs.Count < 16 && (_plot.Legs.Count == 0 || _plot.Cursor != _plot.Legs[^1]))
            _plot.Legs.Add(_plot.Cursor);
        RefreshWing();
    }

    private void Pick()
    {
        if (_plot.Marks.Count >= 32)
            _plot.Marks.RemoveAt(0);
        _plot.Marks.Add(_plot.Cursor);
        var position = WGWatchPlot.PositionText(_plot.Cursor);
        if (_state.CanEdit)
            _access?.Write(L("origin")+"  "+position,true);
        Toast(L(_state.CanEdit?"fix":"local-fix")+"   "+position);
    }

#if DEBUG
    internal void ExerciseChart()
    {
        Select(true);
        _plot.Pick(new Vector2(195,350));
        _plot.Marks.Add(_plot.Cursor);
        AddLeg();
        _plot.Pick(new Vector2(514,114));
        _plot.Marks.Add(_plot.Cursor);
        _plot.Fan=true;
        Keys();
        RefreshWing();
    }

    internal void ExerciseShip()
    {
        _tab=2;
        RefreshWing();
    }
#endif

    /// <summary>Show the most recent spread of an authorized journal.</summary>
    public void OpenLog()
    {
        if (!_state.CanEdit)
        {
            Toast(L("locked"));
            return;
        }
        _book.Latest();
        _notes = true;
        DrawBook();
    }

    private void DrawBook()
    {
        _book.KeepPen();
        _paper.Visible = true;
        _paper.MouseFilter = MouseFilterMode.Stop;
        _paper.RemoveAllChildren();
        _paper.Fill(0,0,1116,790,"#0e0c18fe");
        _book.Render(_paper,28,44,_state.Journal,_state.Holder,_state.Writer,_state.Notice,
            text=>_access?.Write(text,false), ReturnToDesk,DrawBook);
    }
}

/// <summary>Dragging steers the stick or trackball. Tapping resets the view or records a fix.</summary>
internal sealed class WGWatchHandle(Action<Vector2> drag, Action tap) : Control
{
    private Vector2? _last;
    private float _travel;
    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick)
            return;
        _last = args.RelativePosition;
        _travel = 0;
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        if (_last is not { } p)
            return;
        var delta = args.RelativePosition-p;
        _travel += delta.Length();
        drag(delta);
        _last = args.RelativePosition;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        // One mouse button releases several bindings, and only this one began the drag.
        if (args.Function != EngineKeyFunctions.UIClick)
            return;
        var tapped = _last != null && _travel < 4;
        _last = null;
        if (tapped)
            tap();
    }
}
