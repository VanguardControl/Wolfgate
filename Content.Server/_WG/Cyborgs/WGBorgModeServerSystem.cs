using Content.Server.Silicons.Borgs;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Reads the player's SS13 cyborg option when they first take a cyborg chassis and fixes the mode for that spawn.
/// Changing the option later does not affect the current chassis; a new spawn reads it again.
/// </summary>
public sealed partial class WGBorgModeServerSystem : EntitySystem
{
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private BorgSystem _borg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!HasComp<BorgChassisComponent>(args.Entity) || HasComp<WGBorgSs13ModeComponent>(args.Entity))
            return;

        bool enabled;
        try
        {
            enabled = _netCfg.GetClientCVar(args.Player.Channel, WolfgateCVars.BorgSs13Mode);
        }
        catch (InvalidCastException)
        {
            enabled = false;
        }

        var mode = EnsureComp<WGBorgSs13ModeComponent>(args.Entity);
        mode.Enabled = enabled;
        Dirty(args.Entity, mode);

        if (enabled)
            _borg.WgInitializeSs13Mode(args.Entity);
    }
}
