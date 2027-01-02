#if DEBUG
using System.IO;
using System.Linq;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Screens;
using Content.Shared._WG.AsfWatch;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;

namespace Content.Client._WG.AsfWatch;

/// <summary>Optional two-client rehearsal. Every order uses the ordinary private desk messages.</summary>
public sealed partial class WGWatchCapture : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IResourceManager _files = default!;
    private WGWatchEui? _desk;
    private WGWatchWindow? _plotter;
    private float _delay;
    private int _last = -1;
    private bool _selected;
    private bool _finished;
    private int _step;

    internal void Observe(WGWatchEui desk)
    {
        if (!_cfg.GetCVar(WGWatchCVars.Capture))
            return;
        _desk = desk;
        _delay = 10f;
    }

    internal void ObservePlotter(WGWatchWindow window)
    {
        if (!_cfg.GetCVar(WGWatchCVars.Capture) || _desk != null || _finished)
            return;
        _plotter = window;
        _delay = 8f;
        _step = 0;
    }

    private void CapturePlotter(WGWatchWindow window)
    {
        switch (_step++)
        {
            case 0: window.Visible = false; break;
            case 1: Shoot("PdvBridge"); break;
            case 2: window.Visible = true; break;
            case 3: Shoot("PdvRadar"); break;
            case 4: window.ExerciseChart(); break;
            case 5:
                Shoot("PdvChart");
                _finished = true;
                _plotter = null;
                break;
        }
        _delay = 1.2f;
    }

    private void Shoot(string name)
    {
        _clyde.Screenshot(ScreenshotType.Final, image =>
        {
            using var shot = image;
            using var file = _files.UserData.Open(new ResPath($"/{name}.png"), FileMode.Create, FileAccess.Write, FileShare.None);
            shot.SaveAsPng(file);
            Log.Info($"Watch frame {name} saved.");
        });
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_finished || (_desk == null && _plotter == null))
            return;
        _ui.GetUIController<WGLoreBookUIController>().Window?.Close();
        if (_ui.ActiveScreen is InGameScreen screen)
            screen.ChatBox.Visible = false;
        if ((_delay -= frameTime) > 0)
            return;
        if (_plotter != null)
        {
            CapturePlotter(_plotter);
            return;
        }
        if (_desk == null)
            return;
        var view = _desk.ExerciseView;
        if (!view.Exercise || view.Revision == _last || view.Revision < 3)
            return;
        if (!view.CanEdit)
        {
            _finished = true;
            Log.Info("Outgoing watch lost access.");
            return;
        }
        if (view.Ships.Length != 2 || view.Current == null)
            return;
        var porter = view.Ships.First(p => p.Ship == "Porter");
        var iri = view.People.FirstOrDefault(p => p.Name == "Iri");
        void Order(WGWatchOrder order, int id = 0, int to = 0, string text = "")
        {
            if (order != WGWatchOrder.Browse)
                _last = view.Revision;
            _delay = 1.2f;
            _desk.Rehearse(new WGWatchRequest { Revision = view.Revision, Order = order, Id = id, To = to, Text = text });
        }
        if (_desk.Console is not { } window)
            return;
        if (!view.Envoy && _step < 7)
        {
            switch (_step++)
            {
                case 0: window.Visible = false; break;
                case 1: Shoot("AsfBridge"); break;
                case 2: window.Visible = true; break;
                case 3: Shoot("Radar"); break;
                case 4: window.ExerciseChart(); break;
                case 5: Shoot("Chart"); break;
                case 6: window.Select(false); break;
            }
            _delay = 1.1f;
            return;
        }
        if (view.Envoy)
        {
            if (!porter.Docked || porter.Missing == 0 && view.Outstanding > 0)
                return;
            if (view.Current.Id != porter.Id && !_selected)
            {
                _selected = true;
                Order(WGWatchOrder.Browse, porter.Id);
            }
            else if (!view.OnWatch && iri != null)
                Order(WGWatchOrder.TakeWatch);
            else if (view.OnWatch && iri != null)
            {
                _delay = 1f;
                switch (_step++)
                {
                    case 0: window.ExerciseShip(); break;
                    case 1: Shoot("Relief"); break;
                    case 2: window.OpenLog(); break;
                    case 3: Shoot("Folio"); break;
                    case 4: Order(WGWatchOrder.Sign, text: Loc.GetString("wg-watch-drill-note")); break;
                    case 5: Shoot("Note"); break;
                    case 6: window.ReturnToDesk(); window.Select(false); break;
                    case 7: Order(WGWatchOrder.Home, iri.Id); break;
                }
            }
            else if (view.OnWatch && view.Outstanding == 0)
            {
                Shoot("Home");
                _finished = true;
            }
            return;
        }
        if (view.Current.Id != porter.Id)
        {
            if (iri != null && iri.LiftId == 0)
            {
                Shoot("Departure");
                Order(WGWatchOrder.Arrange, iri.Id, porter.Id);
            }
            else if (iri != null)
                Order(WGWatchOrder.Board, iri.Id, porter.Id);
            else if (view.People.Length != 0)
                Order(WGWatchOrder.Home, view.People[0].Id);
            else if (!view.Current.Docked)
                Order(WGWatchOrder.Dock, view.Current.Id);
            else if (!_selected)
            {
                _selected = true;
                Order(WGWatchOrder.Browse, porter.Id);
            }
        }
        else if (iri != null && !iri.Missing)
            Order(WGWatchOrder.Missing, iri.Id);
        else if (porter.Report == "")
            Order(WGWatchOrder.Report, porter.Id, text: Loc.GetString("wg-watch-drill-report"));
        else if (!porter.Docked)
            Order(WGWatchOrder.Dock, porter.Id);
    }
}
#endif
