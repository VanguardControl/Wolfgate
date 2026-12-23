using Content.Server._WG.HeldBreath;
using Content.Server._WG.Speech;
using Content.Shared.Damage;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVox.ShutThroat;

/// <summary>What a shut throat adds to a held breath: only a whisper gets out, and fighting uses it up twice as fast.</summary>
public sealed partial class WGShutThroatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGHeldBreathSystem _breath = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShutThroatComponent, WGQuietVoiceEvent>(OnQuietVoice);
        SubscribeLocalEvent<WGShutThroatComponent, MeleeAttackEvent>(OnMeleeAttack);
        SubscribeLocalEvent<WGShutThroatComponent, SelfBeforeGunShotEvent>(OnShoot);
        SubscribeLocalEvent<WGShutThroatComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnQuietVoice(Entity<WGShutThroatComponent> ent, ref WGQuietVoiceEvent args)
    {
        args.Quiet |= _breath.IsHolding(ent);
    }

    private void OnMeleeAttack(Entity<WGShutThroatComponent> ent, ref MeleeAttackEvent args)
    {
        Strain(ent);
    }

    private void OnShoot(Entity<WGShutThroatComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        Strain(ent);
    }

    // Only what someone or something did: bleeding, fire and bad air name no origin.
    private void OnDamaged(Entity<WGShutThroatComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin && origin != ent.Owner)
            Strain(ent);
    }

    /// <summary>Uses up as much breath again as a few seconds of fighting take. Running already does the same, and the two don't add up.</summary>
    private void Strain(Entity<WGShutThroatComponent> ent)
    {
        if (!_breath.IsHolding(ent) || !TryComp<WGHeldBreathComponent>(ent, out var breath) || IsRunning(ent))
            return;

        var now = _timing.CurTime;
        var from = ent.Comp.FightingUntil > now ? ent.Comp.FightingUntil : now;
        ent.Comp.FightingUntil = now + ent.Comp.FightTime;
        _breath.Spend((ent, breath), ent.Comp.FightingUntil - from);
    }

    private bool IsRunning(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting
               && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;
    }
}
