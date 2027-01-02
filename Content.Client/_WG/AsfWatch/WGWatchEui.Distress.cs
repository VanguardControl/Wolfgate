using System.Linq;
using Content.Shared._WG.AsfRescue;
using Content.Shared._WG.AsfWatch;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Shared._WG.AsfWatch.WGWatchOrder;

namespace Content.Client._WG.AsfWatch;

public sealed partial class WGWatchEui
{
    private static readonly WGShipTrouble[] Troubles =
        Enum.GetValues<WGShipTrouble>().Where(t => t is not (WGShipTrouble.None or WGShipTrouble.Fixable)).ToArray();

    /// <summary>The calling ship whose answer is being written down.</summary>
    private NetEntity _answering;
    private string _answer = "";

    /// <summary>Every standing distress call, who answers it, and the grants waiting for the viewer.</summary>
    private void Calls()
    {
        var pay = Row(10);
        pay.AddChild(Icon("gift", _s.Grants > 0 ? Gold : Mist, 13));
        pay.AddChild(Text(Loc.GetString("wg-watch-sos-grants", ("grants", _s.Grants)), _s.Grants > 0 ? Gold : Mist, 11, true));
        if (_s.Grants > 0)
            pay.AddChild(Button(L("sos-collect"), () => Send(Collect), true));
        _body.AddChild(Panel(pay, "#1C1C30", "#39374D"));

        var list = Col(6);
        if (_s.Calls.Count == 0)
            list.AddChild(Text(L("sos-none"), Mist));
        foreach (var call in _s.Calls)
            list.AddChild(CallCard(call));
        _body.AddChild(Panel(list, "#151827", "#39374D"));
        _body.AddChild(Text(L("sos-hint"), Mist, 10));
        _body.AddChild(Text(L("vow"), Gold, 10));
    }

    private PanelContainer CallCard(WGDistressCall call)
    {
        var card = Col(4);
        var row = Row(8);
        row.AddChild(Icon("life-ring", Coral, 14));
        var ship = Col(1);
        ship.AddChild(Text(call.Name, Pearl, 12, true));
        var place = WGWatchPlot.PositionText(call.Position);
        if (call.Distance is { } km)
            place += "   ·   " + Loc.GetString("wg-watch-sos-distance", ("km", km.ToString("0.0")));
        if (call.Since is { } since)
        {
            var minutes = (int) Math.Max(0, (IoCManager.Resolve<IGameTiming>().CurTime - since).TotalMinutes);
            place += "   ·   " + Loc.GetString("wg-watch-sos-since", ("minutes", minutes));
        }
        ship.AddChild(Text(place, Mist, 9, true, true));
        row.AddChild(ship);
        row.AddChild(Button(L("sos-chart"), () => Console?.ShowOnChart(call.Position)));
        if (_s.CanEdit && _answering != call.Ship)
        {
            row.AddChild(Button(L("sos-answer"), () =>
            {
                _answering = call.Ship;
                _answer = call.Answering;
                Draw();
            }));
        }
        card.AddChild(row);

        var wrong = Troubles.Where(t => (call.Trouble & t) != 0).Select(t => L("sos-trouble-" + t.ToString().ToLowerInvariant()));
        card.AddChild(Text(call.Automated ? L("sos-automated") : call.Trouble == WGShipTrouble.None ? L("sos-trouble-none") : string.Join("   ·   ", wrong),
            call.Automated || call.Trouble == WGShipTrouble.None ? Mist : Coral, 10, true));
        if (_s.CanEdit && _answering == call.Ship)
        {
            var form = Row();
            form.AddChild(Field("sos-ship", 28, _answer, text => _answer = text));
            void Finish(string by)
            {
                _answering = default;
                SendMessage(new WGWatchRequest { Order = Answer, Ship = call.Ship, Text = by });
            }
            form.AddChild(Button(L("sos-save"), () => Finish(_answer), true));
            if (call.Answering != "")
                form.AddChild(Button(L("sos-clear"), () => Finish("")));
            form.AddChild(Button(L("cancel"), () =>
            {
                _answering = default;
                Draw();
            }));
            card.AddChild(form);
        }
        else
        {
            card.AddChild(Text(call.Answering == "" ? L("sos-unanswered") : Loc.GetString("wg-watch-sos-answered", ("ship", call.Answering)),
                call.Answering == "" ? Gold : Sea, 10, true));
        }

        return Panel(card, "#2B2130", "#6B4654");
    }
}
