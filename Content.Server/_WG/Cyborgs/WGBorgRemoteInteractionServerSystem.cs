using Content.Server.Atmos.EntitySystems;
using Content.Server.Construction;
using Content.Server.Electrocution;
using Content.Server.Power.EntitySystems;
using Content.Server.Wires;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Prying.Systems;
using Content.Shared.Repairable;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Tools.EntitySystems;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Blocks held tools from using the wireless range override on machinery. The machine itself is activated instead,
/// so a selected tool in the tray does not stop the cyborg working a machine within view.
/// </summary>
public sealed partial class WGBorgRemoteInteractionServerSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGBorgRemoteInteractionSystem _remote = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiWhitelistComponent, InteractUsingEvent>(OnMachineInteractUsing,
            before: new[]
            {
                typeof(PryingSystem),
                typeof(WeldableSystem),
                typeof(ToolOpenableSystem),
                typeof(ToolRefinablSystem),
                typeof(SharedWiresSystem),
                typeof(WiresSystem),
                typeof(AnchorableSystem),
                typeof(ItemSlotsSystem),
                typeof(ElectrocutionSystem),
                typeof(FlammableSystem),
                typeof(RepairableSystem),
                typeof(ConstructionSystem),
                typeof(MachineFrameSystem),
                typeof(SharedAtmosPipeLayersSystem),
                typeof(CableSystem),
            });
        SubscribeLocalEvent<BorgChassisComponent, WgHandPlaceholderRangedInteractEvent>(OnBorgPlaceholderRangedInteract);
    }

    private void OnBorgPlaceholderRangedInteract(Entity<BorgChassisComponent> ent, ref WgHandPlaceholderRangedInteractEvent args)
    {
        if (!WGBorgMode.IsSs13(EntityManager, ent.Owner) ||
            args.Handled ||
            args.Args.Handled ||
            args.Args.Target is not { } target ||
            !_remote.IsRemoteMachine(target))
            return;

        if (!_remote.InPhysicalRange(ent.Owner, target) &&
            !_remote.CanRemoteUse(ent.Owner, target))
            return;

        args.Handled = true;
        _interaction.InteractionActivate(
            ent.Owner,
            target,
            checkCanInteract: false,
            checkAccess: false,
            complexInteractions: true,
            checkDeletion: false);
    }

    private void OnMachineInteractUsing(Entity<StationAiWhitelistComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled ||
            !HasComp<BorgChassisComponent>(args.User) ||
            !WGBorgMode.IsSs13(EntityManager, args.User) ||
            !_remote.IsRemoteMachine(ent.Owner))
            return;

        if (_remote.InPhysicalRange(args.User, ent.Owner))
            return;

        args.Handled = true;
        if (!_remote.CanRemoteUse(args.User, ent.Owner))
            return;

        _interaction.InteractionActivate(
            args.User,
            ent.Owner,
            checkCanInteract: false,
            checkAccess: false,
            complexInteractions: true,
            checkDeletion: false);
    }
}
