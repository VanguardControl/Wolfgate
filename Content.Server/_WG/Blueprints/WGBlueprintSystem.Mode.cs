using Content.Server._WG.PlanetPois;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Content.Shared.Research.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.Blueprints;

/// <summary>Whether hunts are in force, or points research as it was before them.</summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>How often servers are looked over for technology they should have started with, such as those of a saved ship.</summary>
    private static readonly TimeSpan BasicsInterval = TimeSpan.FromMinutes(1);
    private TimeSpan _nextBasics;

    private void InitializeMode()
    {
        Subs.CVar(_cfg, WGBlueprintCVars.Enabled, _ => UpdateMode());
        Subs.CVar(_cfg, WGBlueprintCVars.SpaceSites, _ => UpdateMode());
        Subs.CVar(_cfg, WGBlueprintCVars.SpaceOnly, _ => UpdateMode());
        Subs.CVar(_cfg, PlanetCVars.PlanetNetworks, _ => UpdateMode());
        Subs.CVar(_cfg, WGBlueprintCVars.WaitMinutes, _ => UpdateOpenConsoles());
        SubscribeLocalEvent<WGHuntingModeChangedEvent>(OnModeChanged);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    /// <summary>Whoever joins is told once they can be; before that their client has no use for it.</summary>
    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            RaiseNetworkEvent(new WGHuntingModeEvent(_research.WGHunting), args.Session);
    }

    /// <summary>Whether the round has worlds, formed or still forming.</summary>
    private bool HasWorlds()
    {
        return _cfg.GetCVar(PlanetCVars.PlanetNetworks) || AllEntityQuery<WGPlanetPoiComponent>().MoveNext(out _, out _);
    }

    /// <summary>
    /// Puts hunts in force if they are switched on and the round has worlds to hunt on. Without them the whole sector would
    /// share a few derelicts, so points research takes over unless the server wants just that.
    /// </summary>
    public void UpdateMode()
    {
        var active = _cfg.GetCVar(WGBlueprintCVars.Enabled)
            && (HasWorlds() || _cfg.GetCVar(WGBlueprintCVars.SpaceOnly) && _cfg.GetCVar(WGBlueprintCVars.SpaceSites) > 0);
        _research.WGSetHunting(active);
    }

    private void OnModeChanged(ref WGHuntingModeChangedEvent args)
    {
        _prices.Clear();
        Log.Info(args.Hunting ? "Pattern hunts are on." : "Pattern hunts are off; points research is on.");
        RaiseNetworkEvent(new WGHuntingModeEvent(args.Hunting), Filter.Empty().AddWhere(session => session.Status == SessionStatus.InGame));
        if (args.Hunting)
        {
            GrantBasics();
            return;
        }

        var servers = AllEntityQuery<WGBlueprintServerComponent>();
        while (servers.MoveNext(out var uid, out var state))
        {
            EndHunt((uid, state), WGBlueprintHuntEnd.SwitchedOff);
            state.WaitFrom = null;
        }
    }

    private void GrantBasics()
    {
        var servers = AllEntityQuery<ResearchServerComponent, TechnologyDatabaseComponent>();
        while (servers.MoveNext(out var uid, out _, out var db))
        {
            // One on a map that is being edited would be saved with them; it gets them at map init.
            if (LifeStage(uid) < EntityLifeStage.MapInitialized)
                continue;

            _research.WGGrantBasicTechnologies(uid, db);
            _tally.SeeServer(uid);
        }
    }
}
