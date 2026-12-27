using Content.Shared.Interaction;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// A worn Protean is inside its host's harness, where the usual rules put everything outside it out of reach. A window it
/// has open stays in reach while its host stands by it: a console, or the suit on the host's own back.
/// </summary>
public sealed partial class WGProteanReachSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWornComponent, AccessibleOverrideEvent>(OnAccessible);
        SubscribeLocalEvent<WGProteanWornComponent, InRangeOverrideEvent>(OnInRange);
    }

    /// <summary>Whether the host stands within <see cref="WGProteanAbilitiesComponent.ConsoleReach"/> of something they can reach themselves.</summary>
    public bool AtHost(Entity<WGProteanWornComponent> protean, EntityUid target)
    {
        var host = protean.Comp.Host;
        return TryComp(protean, out WGProteanAbilitiesComponent? abilities)
               && !TerminatingOrDeleted(host)
               && _transform.GetMapCoordinates(host).InRange(_transform.GetMapCoordinates(target), abilities.ConsoleReach)
               && _interaction.InRangeAndAccessible(host, target);
    }

    private void OnAccessible(Entity<WGProteanWornComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Handled || !HasOpen(ent, args.Target) || !AtHost(ent, args.Target))
            return;

        args.Handled = true;
        args.Accessible = true;
    }

    private void OnInRange(Entity<WGProteanWornComponent> ent, ref InRangeOverrideEvent args)
    {
        if (args.Handled || !HasOpen(ent, args.Target) || !AtHost(ent, args.Target))
            return;

        args.Handled = true;
        args.InRange = true;
    }

    /// <summary>Only what it already has open, so it can't work everything around its host by hand.</summary>
    private bool HasOpen(EntityUid protean, EntityUid target)
    {
        foreach (var (open, _) in _ui.GetActorUis(protean))
        {
            if (open == target)
                return true;
        }

        return false;
    }
}
