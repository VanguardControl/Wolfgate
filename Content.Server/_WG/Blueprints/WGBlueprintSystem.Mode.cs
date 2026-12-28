using Content.Server._WG.PlanetPois;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Content.Shared.Research.Components;
using Robust.Shared.Configuration;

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
        Subs.CVar(_cfg, WGBlueprintCVars.Active, OnActiveChanged);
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
        if (_cfg.GetCVar(WGBlueprintCVars.Active) != active)
            _cfg.SetCVar(WGBlueprintCVars.Active, active);
    }

    private void OnActiveChanged(bool active)
    {
        Log.Info(active ? "Pattern hunts are on." : "Pattern hunts are off; points research is on.");
        if (active)
        {
            GrantBasics();
            return;
        }

        var servers = AllEntityQuery<WGBlueprintServerComponent>();
        while (servers.MoveNext(out var uid, out var state))
        {
            EndHunt((uid, state), WGBlueprintHuntEnd.SwitchedOff);
            state.NextHunt = TimeSpan.Zero;
        }
    }

    private void GrantBasics()
    {
        var servers = AllEntityQuery<ResearchServerComponent, TechnologyDatabaseComponent>();
        while (servers.MoveNext(out var uid, out _, out var db))
        {
            _research.WGGrantBasicTechnologies(uid, db);
        }
    }
}
