using Content.Shared.Examine;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared._WG.Blueprints;

/// <summary>Marks what is printed from a relic pattern, with everything in it, and says so on examine.</summary>
public sealed partial class WGRelicPrintSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRelicPrintComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGRelicPrintComponent, TakeAmmoEvent>(OnTakeAmmo, after: new[] { typeof(SharedGunSystem) });
    }

    private void OnExamined(Entity<WGRelicPrintComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-relic-print-examine"));
    }

    /// <summary>Rounds in a printed box only exist once taken out, so they are marked then.</summary>
    private void OnTakeAmmo(Entity<WGRelicPrintComponent> ent, ref TakeAmmoEvent args)
    {
        if (_net.IsClient)
            return;

        foreach (var (round, _) in args.Ammo)
        {
            if (round is { } uid)
                EnsureComp<WGRelicPrintComponent>(uid);
        }
    }

    /// <summary>Marks an item and all it holds.</summary>
    public void Mark(EntityUid item)
    {
        EnsureComp<WGRelicPrintComponent>(item);
        foreach (var held in Contents(item))
        {
            EnsureComp<WGRelicPrintComponent>(held);
        }
    }

    /// <summary>Everything in an item, however deep.</summary>
    public List<EntityUid> Contents(EntityUid item)
    {
        var found = new List<EntityUid>();
        var open = new Queue<EntityUid>();
        open.Enqueue(item);
        while (open.TryDequeue(out var next))
        {
            if (!TryComp<ContainerManagerComponent>(next, out var manager))
                continue;

            foreach (var container in _container.GetAllContainers(next, manager))
            {
                foreach (var held in container.ContainedEntities)
                {
                    found.Add(held);
                    open.Enqueue(held);
                }
            }
        }

        return found;
    }
}
