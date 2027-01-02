using Content.Server._CD.Engraving;
using Content.Server._Mono.Cleanup;
using Content.Server._Mono.GridClaimer;
using Content.Server._WG.Contracts;
using Content.Server._WG.Shards;
using Content.Server._WG.TidyMagnet;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Light.Components;
using Content.Server.Salvage.Expeditions;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Labels.Components;
using Content.Shared.Light.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Station.Components;
using Content.Shared.Throwing;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cleanup;

/// <summary>Where litter cleanup takes nothing, and what it leaves lying.</summary>
public sealed partial class WGLitterCleanupSystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGHullSweepSystem _hulls = default!;
    [Dependency] private WGTidyMagnetSystem _tidy = default!;

    /// <summary>What counts as rubbish and as a cheap thing.</summary>
    public static readonly ProtoId<WGTidyMagnetRulesPrototype> Rules = "WGFloorLitterRules";

    private enum Litter : byte
    {
        /// <summary>It stays.</summary>
        None,
        /// <summary>It goes once nobody has been near for the whole wait.</summary>
        Cheap,
        /// <summary>It goes once it has lain for the whole wait and nobody is near.</summary>
        Rubbish,
    }

    /// <summary>
    /// Whether a floor is nobody's: no owned, claimed or protected hull, none a player or staff built on, and no place of
    /// its own such as a home or an expedition. Everybody builds on stations and planets, so there that doesn't count.
    /// </summary>
    private bool IsPublic(EntityUid floor)
    {
        if (_hulls.IsOwned(floor)
            || HasComp<CleanupImmuneComponent>(floor)
            || TryComp<ClaimableGridComponent>(floor, out var claim) && claim.Claimed)
            return false;

        if (TryComp<WGHullTouchedComponent>(floor, out var mark)
            && mark.Lasting
            && !HasComp<StationMemberComponent>(floor)
            && !HasComp<MapComponent>(floor))
            return false;

        return Transform(floor).MapUid is { } map && !HasComp<WGShardComponent>(map) && !HasComp<SalvageExpeditionComponent>(map);
    }

    /// <summary>Whether a thing just lies on a floor: not bolted down, thrown, dragged, tied to something or held by a magnet.</summary>
    private bool LiesLoose(EntityUid uid, EntityUid floor)
    {
        var xform = Transform(uid);
        return xform.ParentUid == floor
               && !xform.Anchored
               && TryComp<PhysicsComponent>(uid, out var physics)
               && physics.BodyStatus == BodyStatus.OnGround
               && physics.BodyType != BodyType.Static
               && !(TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
               && !HasComp<ThrownItemComponent>(uid)
               && !HasComp<JointComponent>(uid)
               && !HasComp<WGOreMagnetPulledComponent>(uid);
    }

    /// <summary>What a thing counts as. One that was made where it lies, such as a drop or a reward, only goes as rubbish.</summary>
    private Litter Sort(EntityUid uid, in Lying item)
    {
        if (!TryComp<MapGridComponent>(item.Floor, out var grid) || LooksKept(uid) || _contracts.IsWanted(uid))
            return Litter.None;

        // On a table, a rack, a belt or a sales pallet, or in a camp somebody built on a planet.
        var tile = _map.LocalToTile(item.Floor, grid, Transform(uid).Coordinates);
        if (!_tidy.FindBareFloor((item.Floor, grid), tile)
            || _atmos.WgHasBuiltTile(item.Floor, tile - Vector2i.One, tile + Vector2i.One))
            return Litter.None;

        var verdict = _tidy.JudgeBy(Rules, uid);
        return verdict.Action switch
        {
            WGTidyAction.Laser => Litter.Rubbish,
            WGTidyAction.Dispose when item.Origin == Origin.Dropped && verdict.Price <= _value => Litter.Cheap,
            _ => Litter.None,
        };
    }

    /// <summary>Whether somebody put a label or an engraving on a thing, or left it switched on.</summary>
    private bool LooksKept(EntityUid uid)
    {
        return TryComp<LabelComponent>(uid, out var label) && !string.IsNullOrEmpty(label.CurrentLabel)
               || TryComp<EngraveableComponent>(uid, out var engraved) && engraved.EngravedMessage.Length > 0
               || TryComp<ItemToggleComponent>(uid, out var toggle) && toggle.Activated
               || TryComp<HandheldLightComponent>(uid, out var lamp) && lamp.Activated
               || TryComp<ExpendableLightComponent>(uid, out var flare) && flare.Activated;
    }
}
