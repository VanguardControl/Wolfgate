using Content.Shared.Interaction.Events;

namespace Content.Shared._WG.RaceOni.Ring;

/// <summary>What the client has to know of a bout to guess right.</summary>
public sealed partial class WGOniRingRulesSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniBoutComponent, AttackAttemptEvent>(OnAttack);
    }

    /// <summary>Whether someone fights with one hand behind their back: no heavy blows, no shoves and nothing else a school teaches.</summary>
    public bool IsHandicapped(EntityUid uid)
    {
        return TryComp<WGOniBoutComponent>(uid, out var bout) && bout.Handicapped;
    }

    /// <summary>Whether these two are in a bout with each other, the moment after it included.</summary>
    public bool AreOpponents(EntityUid one, EntityUid other)
    {
        return TryComp<WGOniBoutComponent>(one, out var bout) && bout.Opponent == other
               && TryComp<WGOniBoutComponent>(other, out var back) && back.Opponent == one;
    }

    private void OnAttack(Entity<WGOniBoutComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Disarm && ent.Comp.Handicapped)
            args.Cancel();
    }
}
