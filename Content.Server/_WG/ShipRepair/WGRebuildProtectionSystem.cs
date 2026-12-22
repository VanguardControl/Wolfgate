using Content.Server.Damage.Systems;
using Content.Shared._Mono;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Doors.Components;
using Content.Shared.VendingMachines;

namespace Content.Server._WG.ShipRepair;

/// <summary>
/// Protects a part rebuilt from a station's own blueprint the way GridGodMode and GridRaider protected the original at
/// map init. Anything else built there stays unprotected.
/// </summary>
public sealed partial class WGRebuildProtectionSystem : EntitySystem
{
    [Dependency] private GodmodeSystem _godmode = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipPartRebuiltEvent>(OnRebuilt);
    }

    private void OnRebuilt(ref WGShipPartRebuiltEvent args)
    {
        var part = args.Part;
        if (Transform(part).GridUid is not { } grid)
            return;

        if (TryComp<GridGodModeComponent>(grid, out var god) && god.ProtectedEntities.Add(part))
            _godmode.EnableGodmode(part);

        if (!TryComp<GridRaiderComponent>(grid, out var raider))
            return;

        // As GridRaider does it: doors can't be hacked or taken apart, vendors can't be taken apart.
        var door = raider.ProtectDoors && HasComp<DoorComponent>(part);
        if (!door && !(raider.ProtectVendingMachines && HasComp<VendingMachineComponent>(part)))
            return;

        if (door)
            EnsureComp<NoHackComponent>(part);
        EnsureComp<NoDeconstructComponent>(part);
        raider.ProtectedEntities.Add(part);
    }
}
