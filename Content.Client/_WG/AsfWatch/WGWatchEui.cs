using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.PdaUi;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Eui;
using Content.Shared._WG.AsfWatch;
using Content.Shared.Eui;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Shared._WG.AsfWatch.WGWatchOrder;

namespace Content.Client._WG.AsfWatch;

/// <summary>Private bridge desk with a passage index, individual accountings and the recent watch log.</summary>
public sealed partial class WGWatchEui : BaseEui
{
    private static readonly Color Gold = Color.FromHex("#FFD180");
    private static readonly Color Pearl = Color.FromHex("#F1EFFB");
    private static readonly Color Mist = Color.FromHex("#BDBACF");
    private static readonly Color Violet = Color.FromHex("#CCAFF6");
    private static readonly Color Coral = Color.FromHex("#FF9994");
    private static readonly Color Sea = Color.FromHex("#83E1CD");
    internal WGWatchWindow? Console;
    internal WGWatchState Snapshot => _s;
    internal readonly ScrollContainer Detail = new();
    private readonly BoxContainer _body = Col(8);
    private WGWatchState _s = new();
    private enum Mode { Roster, File, Add, Report, Arrange, Duty, Distress }
    private Mode _mode;
    private int _person;
    private string _ship = "";
    private string _names = "";
    private string _report = "";
    private int _formShip;
    private string _personName = "";
    private string _find = "";
    private readonly Dictionary<string, LineEdit> _fields = new();
    private bool _waiting;
    /// <summary>Why the last order was refused, for the state that answers it only.</summary>
    internal string Refusal = "";

    public WGWatchEui()
    {
        _body.Margin = new Thickness(10);
        _body.MinWidth = 850;
        Detail.AddChild(_body);
    }

    internal void ListShip(int id) => View(id, _s.Page, 0, _s.Query);
    internal void Search(string text, int page = 0) => View(0, page, 0, text);
    internal void Write(string text, bool fix) => Send(fix ? Fix : Sign, text: text);
    internal void Edit(bool duty = false, bool file = false)
    {
        Show(duty ? Mode.Duty : file ? Mode.File : Mode.Roster);
        Console?.ShowRoster();
    }

    /// <summary>Opens the distress calls, which every ASF member at the desk may read.</summary>
    internal void Distress()
    {
        _answering = default;
        Show(Mode.Distress);
        Console?.ShowRoster();
    }

    public override void Opened()
    {
#if DEBUG
        IoCManager.Resolve<IEntityManager>().System<WGWatchCapture>().Observe(this);
#endif
    }

#if DEBUG
    internal WGWatchState ExerciseView => _s;
    internal void Rehearse(WGWatchRequest command) => SendMessage(command);
#endif
    public override void Closed()
    {
        // A lost connection has taken the systems down before this is called.
        if (IoCManager.Resolve<IEntityManager>().TrySystem(out WGWatchLink? link))
            link.Forget(this);
        _s = new();
        if (!_body.Disposed)
            _body.RemoveAllChildren();
    }

    private static string L(string key) => Loc.GetString("wg-watch-" + key);
    private static string L(string key, string name) => Loc.GetString("wg-watch-" + key, ("name", name));
    private static BoxContainer Col(int gap = 5) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = gap,
    };
    private static BoxContainer Row(int gap = 6) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = gap,
    };

    private static PanelContainer Panel(Control content, string fill, string border, int pad = 8)
    {
        var panel = new PanelContainer
        {
            PanelOverride = PdaPalette.Box(Color.FromHex(fill), Color.FromHex(border), new Thickness(1), new Thickness(pad)),
            HorizontalExpand = true,
        };
        panel.AddChild(content);
        return panel;
    }

    private static Label Text(string text, Color ink, int size = 11, bool stretch = false, bool mono = false)
    {
        var fonts = IoCManager.Resolve<IResourceCache>();
        return new Label
        {
            Text = text, ToolTip = text, FontColorOverride = ink, HorizontalExpand = stretch, ClipText = stretch,
            FontOverride = mono ? PdaPalette.Mono(fonts, size) : WGWatchSurface.Face("Plex", size),
            VerticalAlignment = Control.VAlignment.Center,
        };
    }

    private static Label Icon(string name, Color ink, int size = 12)
    {
        var icon = WGFontAwesome.Label(name, size);
        icon.FontColorOverride = ink;
        icon.VerticalAlignment = Control.VAlignment.Center;
        return icon;
    }

    private static Button Button(string title, Action act, bool lit = false)
    {
        var button = new Button { Text = title, MinHeight = 30 };
        button.Label.FontOverride = WGWatchSurface.Face("PlexBold", 10);
        button.Label.FontColorOverride = lit ? Gold : Pearl;
        button.OnPressed += _ => act();
        return button;
    }

    private static WGWarnButton Confirm(string title, string warning, Action act)
    {
        var button = new WGWarnButton { Text = title, Warning = warning, MinHeight = 28 };
        button.Label.FontOverride = WGWatchSurface.Face("PlexBold", 10);
        button.OnConfirmed += _ => act();
        return button;
    }

    private LineEdit Field(string hint, int length, string value, Action<string> setter)
    {
        var field = new LineEdit
        {
            HorizontalExpand = true, PlaceHolder = L(hint), Text = value,
            IsValid = text => text.Length <= length, MinHeight = 30,
        };
        field.OnTextChanged += e => setter(e.Text);
        _fields[hint] = field;
        return field;
    }

    private void Send(WGWatchOrder order, int id = 0, int to = 0, string text = "", string names = "")
    {
        _waiting = true;
        SendMessage(new WGWatchRequest { Order = order, Id = id, To = to, Revision = _s.Revision, Text = text, Names = names });
    }

    private void View(int id, int page, int crewPage, string query)
    {
        SendMessage(new WGWatchRequest { Order = Browse, Id = id, Text = query, Page = page, CrewPage = crewPage });
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGWatchState next)
            return;
        if (_mode != Mode.Distress && !next.CanEdit || _waiting && next.Notice == "" && _s.Revision != next.Revision)
        {
            _mode = Mode.Roster;
            _names = _report = _ship = "";
        }
        Refusal = _waiting ? next.Notice : "";
        _waiting = false;
        if (_s.Query != next.Query)
            _find = next.Query;
        _s = next;
        Draw();
        IoCManager.Resolve<IEntityManager>().System<WGWatchLink>().UpdateDesk(this);
    }

    private void Show(Mode mode)
    {
        _mode = mode;
        _formShip = _s.Current?.Id ?? 0;
        _s.Notice = "";
        Draw();
    }

    /// <summary>Another officer's entry draws the page again as well, so whoever is typing keeps their place.</summary>
    private void Draw()
    {
        // The desk was closed with this page on it, and the server hasn't heard of it yet.
        if (_body.Disposed)
            return;
        var (typing, field) = _fields.FirstOrDefault(entry => entry.Value.HasKeyboardFocus());
        var pen = field?.CursorPosition ?? 0;
        _fields.Clear();
        Page();
        if (typing == null || !_fields.TryGetValue(typing, out field))
            return;
        field.GrabKeyboardFocus();
        field.CursorPosition = pen;
    }

    private void Page()
    {
        _body.RemoveAllChildren();
        var header = Row(12);
        header.AddChild(Button(L("return-desk"), () => Console?.ReturnToDesk()));
        header.AddChild(Icon("anchor", Gold, 20));
        var station = Col(0);
        station.AddChild(Text(L("station"), Violet, 10, false, true));
        station.AddChild(Text(L(_mode == Mode.Distress ? "sos-title" : "title"), Pearl, 17));
        header.AddChild(station);
        var watch = Col(0);
        watch.AddChild(Text(L("on-duty"), Mist, 10, false, true));
        watch.AddChild(Text(_s.Holder == "" ? L("vacant") : _s.Holder, Gold, 13, true));
        header.AddChild(watch);
        if (_s.CanEdit)
        {
            header.AddChild(Text(Loc.GetString("wg-watch-totals", ("out", _s.Outstanding), ("missing", _s.Missing)),
                _s.Missing > 0 ? Coral : Gold, 11, false, true));
            header.AddChild(Button(L("duty"), () => Show(Mode.Duty)));
        }
        _body.AddChild(Panel(header, "#222039", "#564671", 11));
        if (_s.Notice != "")
            _body.AddChild(Text(_s.Notice, Coral));
        if (_mode == Mode.Distress)
        {
            Calls();
            return;
        }
        if (!_s.CanEdit || _mode == Mode.Duty)
        {
            Duty();
            return;
        }
        var bar = Row();
        var query = Field("find", 32, _find, s => _find = s);
        void Search() => View(0, 0, 0, query.Text);
        query.OnTextEntered += _ => Search();
        bar.AddChild(query);
        bar.AddChild(Button(L("search"), Search));
        if (_s.Query.Length > 0)
            bar.AddChild(Button(L("clear"), () => View(0, 0, 0, "")));
        bar.AddChild(Button(L("file"), () => Show(Mode.File), true));
        _body.AddChild(bar);
        if (_mode is Mode.File or Mode.Add or Mode.Report)
        {
            Form();
            return;
        }
        var centre = Row(8);
        var list = Panel(Ships(), "#1C1C30", "#39374D");
        list.HorizontalExpand = false;
        list.SetWidth = 245;
        centre.AddChild(list);
        centre.AddChild(Panel(Roster(), "#151827", "#39374D"));
        _body.AddChild(centre);
        if (_s.Journal.Length > 0)
        {
            var last = _s.Journal[^1];
            _body.AddChild(Text($"{last.Time}   {last.Author}    {last.Detail}", Mist, 10, true));
        }
        _body.AddChild(Text(L("vow"), Gold, 10));
    }

    private void Duty()
    {
        var duty = Col(9);
        duty.AddChild(Text(L("duty"), Violet, 15));
        duty.AddChild(Text(L("vow"), Gold));
        if (_s.CanClaim)
            duty.AddChild(Button(L("take"), () => Send(TakeWatch), true));
        if (_s.OnWatch)
            duty.AddChild(Button(L("stand"), () => Send(StandDown)));
        if (_s.Envoy)
        {
            if (!_s.OnWatch && _s.Holder != "")
                duty.AddChild(Button(L("relieve", _s.Holder), () => Send(Relieve)));
            duty.AddChild(Text(L("offer-hint"), Mist));
            foreach (var (id, name) in _s.Candidates)
                duty.AddChild(Button(L("offer", name), () => Send(Offer, id)));
            if (_s.Offer != "")
                duty.AddChild(Button(L("withdraw", _s.Offer), () => Send(Withdraw)));
        }
        if (_s.Invited)
        {
            duty.AddChild(Button(L("accept"), () => Send(Accept), true));
            duty.AddChild(Button(L("decline"), () => Send(Withdraw)));
        }
        else if (!_s.CanEdit && !_s.CanClaim)
            duty.AddChild(Text(L("wait"), Mist));
        if (_s.CanEdit)
            duty.AddChild(Button(L("back"), () => Show(Mode.Roster)));
        _body.AddChild(Panel(duty, "#1C1C30", "#39374D", 14));
    }

    private void Form()
    {
        var form = Col(9);
        var file = _mode == Mode.File;
        var report = _mode == Mode.Report;
        form.AddChild(Text(L(file ? "file" : report ? "report" : "add"), Gold, 14));
        if (file)
            form.AddChild(Field("ship", 28, _ship, s => _ship = s));
        else if (_formShip != _s.Current?.Id)
        {
            Show(Mode.Roster);
            return;
        }
        else
            form.AddChild(Text(_s.Current.Ship, Pearl, 13));
        if (report)
            form.AddChild(Field("report-hint", 80, _report, s => _report = s));
        else
        {
            form.AddChild(Text(L("manual"), Mist));
            form.AddChild(Field("names", 640, _names, s => _names = s));
        }
        var row = Row();
        row.AddChild(Button(L("save"), () => Send(file ? WGWatchOrder.File : report ? Report : Add, _formShip,
            text: report ? _report : _ship, names: _names), true));
        row.AddChild(Button(L("cancel"), () => Show(Mode.Roster)));
        form.AddChild(row);
        _body.AddChild(Panel(form, "#1C1C30", "#39374D", 14));
    }

    private BoxContainer Pager(int page, int count, Action<int> turn)
    {
        var row = Row();
        if (page > 0)
            row.AddChild(Button(L("prev"), () => turn(page - 1)));
        row.AddChild(Text($"{page + 1} / {count}", Mist, 10, true, true));
        if (page + 1 < count)
            row.AddChild(Button(L("next"), () => turn(page + 1)));
        return row;
    }

    private BoxContainer Ships()
    {
        var list = Col(6);
        var arranging = _mode == Mode.Arrange;
        list.AddChild(Text(L(arranging ? "destination" : "passages"), Violet, 10, false, true));
        foreach (var ship in _s.Ships)
        {
            var current = _s.Current?.Id == ship.Id;
            var item = new ContainerButton { HorizontalExpand = true, MinHeight = 34 };
            var row = Row();
            row.AddChild(Icon(ship.Docked ? "anchor" : "ship", current ? Gold : Mist, 11));
            row.AddChild(Text(ship.Ship, current ? Gold : Pearl, 11, true));
            row.AddChild(Text(ship.Count.ToString(), ship.Missing > 0 ? Coral : Gold, 12, false, true));
            var card = Panel(row, current ? "#383044" : "#272940", current ? "#B99460" : "#413F5A", 7);
            item.AddChild(card);
            item.OnPressed += _ =>
            {
                if (arranging)
                    Send(Arrange, _person, ship.Id);
                else
                    View(ship.Id, _s.Page, 0, _s.Query);
            };
            item.Disabled = arranging && (ship.Id == _formShip || ship.Docked);
            list.AddChild(item);
        }
        if (_s.Pages > 1)
            list.AddChild(Pager(_s.Page, _s.Pages, page => View(_s.Current?.Id ?? 0, page, _s.CrewPage, _s.Query)));
        return list;
    }

    private BoxContainer Roster()
    {
        var list = Col(6);
        if (_s.Current is not { } ship)
        {
            list.AddChild(Text(L(_s.AllHome && _s.Query == "" ? "all-home" : "empty"), Mist));
            return list;
        }
        if (_mode == Mode.Arrange)
        {
            list.AddChild(Text(L("arranging", _personName), Gold, 14));
            list.AddChild(Text(L("arrange-hint"), Pearl));
            list.AddChild(Button(L("cancel"), () => Show(Mode.Roster)));
            return list;
        }
        var row = Row();
        row.AddChild(Text(ship.Ship, Pearl, 15, true));
        row.AddChild(Text(L(ship.Docked ? "docked" : "open"), Sea, 10, false, true));
        if (!ship.Docked)
            row.AddChild(Button(L("add"), () => Show(Mode.Add)));
        row.AddChild(Button(L("report"), () => Show(Mode.Report)));
        if (!ship.Docked)
            row.AddChild(Confirm(L("dock"), L("dock-warn"), () => Send(Dock, ship.Id)));
        if (ship.Count == 0)
            row.AddChild(Confirm(L("close"), L("close-warn"), () => Send(Close, ship.Id)));
        list.AddChild(row);
        if (ship.Report != "" && !_s.AllHome)
            list.AddChild(Text(ship.Report, Mist, 10, true));
        if (ship.Count == 0)
        {
            if (_s.AllHome)
            {
                var home = Row(10);
                home.AddChild(Icon("house", Sea, 14));
                home.AddChild(Text(L("all-home"), Sea, 12, true));
                list.AddChild(Panel(home, "#162F32", "#325457", 10));
            }
            else
                list.AddChild(Text(L("clear-passage"), Mist));
        }
        foreach (var p in _s.People)
        {
            var crew = Row(7);
            var ink = p.Missing ? Coral : Gold;
            crew.AddChild(Icon("lightbulb", Gold, 14));
            var identity = Col(1);
            identity.AddChild(Text($"{p.Name}   #{p.Id}", Pearl, 11, true));
            var label = p.Missing ? L("missing") : p.LiftId != 0 ? L("pending", p.Lift) : L("out");
            if (p.From != "")
                label += "   ·   " + L("from", p.From);
            if (p.Last != "")
                label += "   ·   " + p.Last;
            identity.AddChild(Text(label, ink, 9, true));
            crew.AddChild(identity);
            if (p.LiftId != 0)
            {
                crew.AddChild(Confirm(L("board"), L("board-warn", p.Lift), () => Send(Board, p.Id, p.LiftId)));
                crew.AddChild(Button(L("cancel"), () => Send(Cancel, p.Id)));
            }
            else if (!p.Missing)
                crew.AddChild(Button(L("lift"), () =>
                {
                    _person = p.Id;
                    _personName = p.Name;
                    Show(Mode.Arrange);
                    if (_s.Query.Length > 0)
                        View(ship.Id, 0, 0, "");
                }));
            crew.AddChild(Button(L(p.Missing ? "sighted" : "mark"), () => Send(p.Missing ? Sighted : Missing, p.Id)));
            crew.AddChild(Confirm(L("home"), L("home-warn", p.Name), () => Send(Home, p.Id)));
            list.AddChild(Panel(crew, p.Missing ? "#36212D" : "#202437", p.Missing ? "#965364" : "#33384C", 6));
        }
        if (_s.CrewPages > 1)
            list.AddChild(Pager(_s.CrewPage, _s.CrewPages, n => View(ship.Id, _s.Page, n, _s.Query)));
        return list;
    }
}
