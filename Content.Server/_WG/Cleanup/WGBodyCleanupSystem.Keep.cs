using Content.Server._Mono.Cleanup;
using Content.Server._NF.Medical.Components;
using Content.Server._WG.Augments;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Planets;
using Content.Server._WG.PlanetWarrants;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Elites;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.Shards;
using Content.Server._WG.VgContracts;
using Content.Server.Bible.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Bank.Components;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Traders;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Projectiles;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cleanup;

/// <summary>Which bodies are left as they are, and why.</summary>
public sealed partial class WGBodyCleanupSystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    /// <summary>Ticks after a body was spawned in which what it came with was spawned too.</summary>
    private const uint BornWithTicks = 1;

    /// <summary>The meat that tells a person who has no looks of their own, such as a mercenary on a wreck.</summary>
    private static readonly EntProtoId PersonMeat = "FoodMeatHuman";

    /// <summary>Hulls and ground with a Monolith on them, as of this pass.</summary>
    private readonly HashSet<EntityUid> _monoliths = new();

    /// <summary>Whether a mob is an NPC of flesh, other than a wild animal, whose corpse the planet takes care of.</summary>
    private bool IsNpc(EntityUid uid)
    {
        return (HasComp<HTNComponent>(uid) || HasComp<WGCrewComponent>(uid))
               && (HasComp<PerishableComponent>(uid) || HasComp<ButcherableComponent>(uid))
               && !HasComp<WGPlanetWildlifeComponent>(uid)
               && !HasComp<TraderComponent>(uid)
               && !IsPlayed(uid);
    }

    private bool IsPerson(EntityUid uid)
    {
        if (HasComp<HumanoidAppearanceComponent>(uid))
            return true;

        if (!TryComp<ButcherableComponent>(uid, out var meat))
            return false;

        foreach (var cut in meat.SpawnedEntities)
        {
            if (cut.PrototypeId == PersonMeat)
                return true;
        }

        return false;
    }

    private void FindMonoliths()
    {
        _monoliths.Clear();
        var stones = AllEntityQuery<WGMonolithComponent, TransformComponent>();
        while (stones.MoveNext(out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                _monoliths.Add(grid);
        }
    }

    /// <summary>Why a body must stay, or null when nobody has a use for it. Each reason is a line in the log.</summary>
    private string? KeepReason(EntityUid body, List<EntityUid> gear)
    {
        var xform = Transform(body);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid)
            return "in space, or stored";

        if (HasComp<WGShardComponent>(xform.MapUid))
            return "on a colony's map";

        if (HasComp<CleanupImmuneComponent>(grid))
            return "at a site cleanup is told to leave alone";

        // Its dead get up again or are fed to it.
        if (_monoliths.Contains(grid))
            return "where a Monolith stands";

        if (IsPlayed(body))
            return "a player's";

        if (IsWanted(body))
            return "wanted for a bounty or contract";

        if (MayRise(body))
            return "that may get up again or be played";

        if (TryComp<PullableComponent>(body, out var pullable) && pullable.BeingPulled)
            return "being dragged";

        if (HasCyberware(body))
            return "with cyberware in them";

        if (HoldsForeign(body, gear, MetaData(body).CreationTick.Value))
            return "with something in them they weren't made with";

        return _cleanup.WGIsAnyoneNear(xform.Coordinates, _range) ? "with somebody near" : null;
    }

    /// <summary>Whether a player is or has been in a body or bought it, or it has an account.</summary>
    private bool IsPlayed(EntityUid uid)
    {
        return HasComp<WGPlayedBodyComponent>(uid)
               || HasComp<ActorComponent>(uid)
               || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind
               || HasComp<BankAccountComponent>(uid)
               || HasComp<VendingMachinePurchaseComponent>(uid);
    }

    private bool IsWanted(EntityUid uid)
    {
        return HasComp<MedicalBountyComponent>(uid)
               || HasComp<WGEncounterBountyTargetComponent>(uid)
               || HasComp<WGPlanetWarrantTargetComponent>(uid)
               || HasComp<WGVgContractQuarryComponent>(uid)
               || HasComp<WGContractItemComponent>(uid)
               || _contracts.IsWanted(uid);
    }

    private bool MayRise(EntityUid uid)
    {
        return HasComp<WGRisesComponent>(uid)
               || HasComp<WGRemadeIncubatingComponent>(uid)
               || HasComp<WGRemadeConvertingComponent>(uid)
               || HasComp<ZombieComponent>(uid)
               || HasComp<PendingZombieComponent>(uid)
               || HasComp<FamiliarComponent>(uid)
               || HasComp<GhostRoleComponent>(uid)
               || HasComp<GhostTakeoverAvailableComponent>(uid);
    }

    private bool HasCyberware(EntityUid uid)
    {
        if (!TryComp<BodyComponent>(uid, out var body))
            return false;

        foreach (var (part, _) in _body.GetBodyChildren(uid, body))
        {
            if (IsCyberware(part))
                return true;
        }

        foreach (var (organ, _) in _body.GetBodyOrgans(uid, body))
        {
            if (IsCyberware(organ))
                return true;
        }

        return false;
    }

    private bool IsCyberware(EntityUid uid)
    {
        return HasComp<CyberneticsComponent>(uid) || HasComp<WGAugmentPaidComponent>(uid);
    }

    /// <summary>
    /// Whether an item it wasn't spawned with is inside a body, besides its gear: swallowed, sewn in or a limb that was put
    /// back. What is only stuck in it falls off.
    /// </summary>
    private bool HoldsForeign(EntityUid uid, List<EntityUid> gear, uint born)
    {
        var stuck = CompOrNull<EmbeddedContainerComponent>(uid)?.EmbeddedObjects;
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (gear.Contains(child)
                || HasComp<VirtualItemComponent>(child)
                || HasComp<UnremoveableComponent>(child)
                || stuck?.Contains(child) == true)
                continue;

            var made = MetaData(child).CreationTick.Value;
            if (HasComp<ItemComponent>(child) && (made < born || made > born + BornWithTicks))
                return true;

            if (HoldsForeign(child, gear, born))
                return true;
        }

        return false;
    }
}
