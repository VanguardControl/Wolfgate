using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Clothing;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>
/// One bonded harness out at a time. A buyer who spawns while the last one still exists gets a backpack in its place, with
/// everything that was packed in it. One that is gone, whose Protean was freed or whose purchase lapsed doesn't count, nor
/// does one about to go with the cryo body that wears it; one aboard a ship that is sold goes with the ship.
/// </summary>
public sealed partial class WGBondedSuitSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string BackSlot = WGProteanHarnessSystem.BackSlot;

    /// <summary>What a role whose back group has nothing to fall back on gets.</summary>
    private static readonly EntProtoId PlainBackpack = "ClothingBackpack";

    /// <summary>The harness of a buyer that is still about, on any map and paused or not.</summary>
    internal EntityUid? Outstanding(WGBondedSuitOwner owner)
    {
        var query = AllEntityQuery<WGBondedSuitOwnerComponent>();
        while (query.MoveNext(out var uid, out var mark))
        {
            if (mark.Buyer == owner && !Leaving(uid))
                return uid;
        }

        return null;
    }

    /// <summary>Whether an entity, or anything it is in, is being deleted this tick.</summary>
    private bool Leaving(EntityUid uid)
    {
        for (var at = uid; at.IsValid(); at = Transform(at).ParentUid)
        {
            if (TerminatingOrDeleted(at) || EntityManager.IsQueuedForDeletion(at))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Takes a harness a loadout put on a character's back off again for a backpack, moving what is in it over. What doesn't
    /// fit goes to their hands or feet.
    /// </summary>
    private void Withhold(EntityUid mob, EntityUid harness, WGBondedSuitOwner owner, HumanoidCharacterProfile profile, string? jobId)
    {
        _inventory.TryUnequip(mob, BackSlot, silent: true, force: true);
        var backpack = SpawnAtPosition(FallbackBack(owner, profile, jobId), Transform(mob).Coordinates);
        if (!_inventory.TryEquip(mob, backpack, BackSlot, silent: true, force: true))
            Log.Warning($"{ToPrettyString(mob)} couldn't put on {ToPrettyString(backpack)} in place of their bonded harness.");

        if (TryComp(harness, out StorageComponent? packed))
        {
            foreach (var item in packed.Container.ContainedEntities.ToArray())
            {
                if (_container.Remove(item, packed.Container, force: true)
                    && !_storage.Insert(backpack, item, out _, playSound: false, stackAutomatically: false))
                    _hands.PickupOrDrop(mob, item, checkActionBlocker: false);
            }
        }

        QueueDel(harness);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(mob):player} spawned with a backpack, as the bonded harness of user {owner.User} slot {owner.Slot} is still out");
        if (_players.TryGetSessionById(owner.User, out var session))
            _chat.DispatchServerMessage(session, Loc.GetString("wg-bonded-suit-still-out", ("name", profile.Name)));
    }

    /// <summary>
    /// What the group the harness was picked from would put on the character's back without it: its first free fallback
    /// that has anything for the back, else its first free loadout, else a plain backpack.
    /// </summary>
    internal EntProtoId FallbackBack(WGBondedSuitOwner owner, HumanoidCharacterProfile profile, string? jobId)
    {
        if (jobId == null
            || !profile.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(jobId), out var role)
            || PickedGroup(role) is not { } group)
            return PlainBackpack;

        _players.TryGetSessionById(owner.User, out var session);
        foreach (var id in group.Fallbacks.Concat(group.Loadouts))
        {
            if (_proto.TryIndex(id, out var loadout)
                && loadout.Price <= 0
                && !BringsHarness(loadout)
                && ((IEquipmentLoadout) loadout).GetGear(BackSlot) is { Length: > 0 } back
                && _proto.TryIndex<EntityPrototype>(back, out var proto)
                && !proto.HasComp<ModSuitComponent>(EntityManager.ComponentFactory)
                && role.IsValid(profile, session, id, _dependencies, out _))
                return back;
        }

        return PlainBackpack;
    }

    private LoadoutGroupPrototype? PickedGroup(RoleLoadout role)
    {
        foreach (var (groupId, picked) in role.SelectedLoadouts)
        {
            if (picked.Any(l => _proto.TryIndex(l.Prototype, out var loadout) && BringsHarness(loadout))
                && _proto.TryIndex(groupId, out var group))
                return group;
        }

        return null;
    }

    private static bool BringsHarness(LoadoutPrototype loadout)
    {
        return loadout.Effects.OfType<WGOwnsBondedSuitLoadoutEffect>().Any();
    }

    /// <summary>
    /// Takes the bonded harnesses aboard a ship that has been sold, which is deleted with everything on it, leaving what was
    /// packed in them where they lay. A copy of the ship sold on would otherwise bring back one that is nobody's.
    /// </summary>
    public void ClearFromSale(EntityUid grid)
    {
        var aboard = new List<EntityUid>();
        var query = AllEntityQuery<WGProteanBondedHarnessComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                aboard.Add(uid);
        }

        foreach (var harness in aboard)
        {
            if (TryComp(harness, out StorageComponent? packed))
            {
                foreach (var item in packed.Container.ContainedEntities.ToArray())
                {
                    _transform.DropNextTo(item, harness);
                }
            }

            _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"bonded harness {ToPrettyString(harness):harness} went with the sold ship {ToPrettyString(grid):grid}");
            Del(harness);
        }
    }
}
