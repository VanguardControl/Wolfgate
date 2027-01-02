using Content.Shared._WG.AsfWatch;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client._WG.AsfWatch.WGWatchSurface;
using static Robust.Client.UserInterface.Controls.Label.AlignMode;

namespace Content.Client._WG.AsfWatch;

public sealed partial class WGWatchWindow
{
    /// <summary>The message over the wing: its plate and its text. It goes by itself, without drawing the wing again.</summary>
    private Control[] _notice = Array.Empty<Control>();
    private LineEdit? _query;
    private string _find = "";

    private void RefreshWing()
    {
        // Another officer's entry draws the wing again too, so a search being typed goes on where it was.
        var typing = _query?.HasKeyboardFocus() == true;
        var pen = _query?.CursorPosition ?? 0;
        _query = null;
        DrawWing();
        if (!typing || _query is not { } query)
            return;
        query.GrabKeyboardFocus();
        query.CursorPosition = pen;
    }

    private void DrawWing()
    {
        var p = _wing;
        p.RemoveAllChildren();
        if (IsVanguard)
        {
            CourseRoll(p);
            return;
        }
        var s = _state;
        void Tab(int n,string name,string icon)
        {
            var x = 10+n*106;
            var active = n == _tab;
            p.Key(x,50,106,47,()=>{ _tab=n; RefreshWing(); },L(name),active?"#373147":"#171823");
            p.Glyph(icon,x+9,51,19,45,active?Lilac:Grey,10);
            p.Type(L(name),x+33,50,73,47,active?White:Grey,10,"PlexBold");
            p.Fill(x,95,106,3,active?Lilac:"#393746");
        }
        if (IsChart)
        {
            Tab(0,"plot","map");
            Tab(1,"reports-tab","life-ring");
            Tab(2,"roster","users");
        }
        else
        {
            Tab(0,"roster","users");
            Tab(1,"reports-tab","life-ring");
            Tab(2,"ship-tab","shield");
        }
        var plan = _fixes.Visible = IsChart && _tab == 0;
        if (plan)
            Plan(p);
        else if (!s.CanEdit)
        {
            p.Glyph("anchor",24,174,290,62,Brass,27);
            p.Type(L("vow"),19,243,300,34,White,12,"PlexBold",Center);
            p.Type(L(s.Invited?"invited":"locked"),19,278,300,35,s.Invited?Brass:Grey,10,"Plex",Center);
            if (_access != null)
                p.Button(L("duty"),71,337,195,36,()=>Edit(true),Lilac,Dark);
        }
        else if (_tab == 1)
            Reports(p);
        else if (!IsChart && _tab == 2)
            Passage(p);
        else
            Register(p);
        // On the plan it lies above LOG FIX, so the key that wrote it can still be read.
        Notice(p,plan ? 495 : 539,"#302d40");
        p.Key(6,631,232,45,()=>Edit(true),L("duty"),s.Invited?"#493c34":null);
        p.Glyph("right-left",12,631,28,45,Brass);
        p.Type(L(s.OnWatch && !s.Envoy?"provisional":"on-duty"),46,632,163,18,Brass,8,"Mono");
        p.Type(s.Holder==""?L("vacant"):s.Holder,46,648,164,24,White,11,"PlexBold");
        p.Glyph("chevron-right",207,631,26,45,Brass,8);
        p.Key(249,631,83,45,OpenLog,L("book"));
        p.Glyph("book",256,631,27,45,White);
        p.Type(L("short-log"),285,631,42,45,White,11,"Barlow");
    }

    private void Notice(WGWatchSurface p, int y, string plate)
    {
        _notice = _toast.Length == 0 ? Array.Empty<Control>() : new Control[]
        {
            p.Put(new WGWatchPlate { Tint = C(plate) },17,y,304,53),
            p.Type(_toast,23,y+3,293,46,Brass,10,"PlexBold",Center),
        };
    }

    private void Register(WGWatchSurface p)
    {
        var s = _state;
        p.Type(L("title"),23,105,245,44,White,16,"PlexBold");
        p.Key(279,112,31,31,()=>Edit(file:true),L("file"),"#494059");
        p.Glyph("plus",279,112,31,31,Lilac,13);
        p.Fill(22,155,291,66,"#464457");
        void Total(int n,int count,string label,string ink)
        {
            var x = 23 + 97*n;
            p.Fill(x,156,96,64,n==0?"#2f2d40":"#161721");
            p.Type(count.ToString(),x,159,96,34,ink,17,"Mono",Center);
            p.Type(L(label),x,190,96,24,ink,9,"Plex",Center);
        }
        Total(0,s.PassageCount,"passage-count",White);
        Total(1,s.Outstanding,"away",White);
        Total(2,s.Missing,"missing-count",s.Missing>0?Brass:Grey);
        var query = _query = new LineEdit { Text = _find, PlaceHolder = L("find"), IsValid = str=>str.Length<=32 };
        query.OnTextChanged += ev => _find = ev.Text;
        query.OnTextEntered += _ => _access?.Search(query.Text);
        p.Put(query,23,234,251,34);
        p.Key(277,234,36,34,()=>_access?.Search(query.Text),L("search"),"#3b374e");
        p.Glyph("magnifying-glass",277,234,36,34,Lilac);
        var rows=new WGWatchSurface();
        var y=0;
        foreach (var ship in s.Ships)
        {
            var tint = ship.Missing>0 ? Brass : ship.Docked ? Lilac : Jade;
            rows.Key(0,y,280,59,()=>
            {
                _access?.ListShip(ship.Id);
                if (IsChart)
                    Edit();
                else
                {
                    _tab=2;
                    RefreshWing();
                }
            }, ship.Report=="" ? ship.Ship : ship.Report);
            rows.Fill(2,y+12,34,34,ship.Missing>0?"#48382a":ship.Docked?"#3d354e":"#24403c");
            rows.Glyph(ship.Docked?"anchor":"ship",2,y+12,34,34,tint);
            rows.Type(ship.Ship,46,y+4,147,26,White,11,"PlexBold");
            rows.Type(L(ship.Docked?"docked":"open"),175,y+6,85,23,tint,9,"Mono",Right);
            rows.Type(ship.Missing>0 ? L("missing") : ship.Report!="" ? ship.Report : L("passage"),
                46,y+28,143,25,ship.Missing>0?Brass:Grey,9);
            rows.Type(ship.Count+" "+L("away").ToLowerInvariant(),184,y+28,76,25,Grey,9,"Plex",Right);
            rows.Glyph("chevron-right",264,y+13,16,30,Grey,8);
            rows.Fill(2,y+58,278,1,"#393a49");
            y+=60;
        }
        rows.MinSize = new System.Numerics.Vector2(280,y);
        var view=p.Put(new ScrollContainer { HScrollEnabled = false },22,276,295,237);
        view.AddChild(rows);
        if (s.Pages>1)
        {
            if (s.Page>0)
                p.Button(L("prev"),24,515,88,26,()=>_access?.Search(s.Query,s.Page-1));
            p.Type($"{s.Page+1} / {s.Pages}",114,515,108,26,Grey,9,"Mono",Center);
            if (s.Page+1<s.Pages)
                p.Button(L("next"),225,515,86,26,()=>_access?.Search(s.Query,s.Page+1));
        }
        p.Button(L(s.AllHome?"all-home":"manage"),22,550,292,35,()=>Edit(),s.AllHome?"#213c3b":"#292937",s.AllHome?Jade:Lilac,9);
    }

    private void Passage(WGWatchSurface p)
    {
        if (_state.Current is not { } ship)
        {
            p.Button(L("file"),28,135,281,40,()=>Edit(file:true));
            return;
        }
        p.Type(ship.Ship,24,110,210,40,White,16,"PlexBold");
        p.Type(L(ship.Docked?"docked":"open"),220,112,90,34,Jade,9,"Mono",Right);
        p.Type(L("last-report"),24,158,288,24,Lilac,9,"Mono");
        WGWatchBookView.Lines(p,ship.Report,24,187,286,3,Grey);
        var y=257;
        foreach (var crew in _state.People)
        {
            p.Glyph("lightbulb",22,y,27,39,Brass,13);
            p.Type(crew.Name,53,y,151,crew.From==""?38:22,White,11,"PlexBold");
            if (crew.From!="")
                p.Type(Loc.GetString("wg-watch-from",("name",crew.From)),53,y+20,180,18,Grey,9);
            p.Type(L(crew.Missing?"missing":"out"),180,y,128,38,crew.Missing?Brass:Grey,9,"Mono",Right);
            p.Fill(24,y+39,286,1,"#38394b");
            y+=41;
        }
        p.Button(L("manage"),24,538,287,36,()=>Edit(),Lilac,Dark);
    }

    private void Reports(WGWatchSurface p)
    {
        p.Type(L("journal"),24,107,280,43,Lilac,11,"PlexBold");
        var log=_state.Journal;
        for (int i=log.Length-1,y=160; i>=0 && y<490; i--, y+=90)
        {
            var e=log[i];
            p.Type(e.Time+"    "+e.Author,24,y,290,22,Brass,9,"Mono");
            WGWatchBookView.Lines(p,e.Detail,24,y+22,283,3,White);
            p.Fill(24,y+84,284,1,"#393b4c");
        }
        p.Button(L("book"),24,538,287,36,OpenLog,Lilac,Dark);
    }

    private void Plan(WGWatchSurface p)
    {
        p.Type(L("plan"),25,105,278,48,White,16,"PlexBold");
        p.Type(L("origin"),25,150,274,24,Lilac,9,"Mono");
        p.Fill(24,180,289,98,"#171823");
        p.Type(WGWatchPlot.PositionText(_plot.Cursor),34,187,265,36,White,14,"Mono");
        p.Button(L("leg"),34,231,127,33,AddLeg,Lilac,Dark);
        p.Button(L("focus"),170,231,132,33,FocusPoint);
        _fixes.Refresh();
        p.Type(L("route"),24,459,195,38,White,15,"PlexBold");
        p.Type(_plot.Legs.Count+" / "+WGWatchPlot.MaxLegs,219,459,89,38,Lilac,10,"Mono",Right);
        WGWatchBookView.Lines(p,L("local-route"),24,502,280,2,Grey);
        p.Button(L("plot-fix"),24,551,289,33,LogFix);
    }
}
