using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceProtogen.Halves;
using Content.Shared.Damage;

namespace Content.Server._WG.RaceProtogen.Halves;

/// <summary>Makes a breaking machine limb hurt as a breaking bone does, and lets the pain go when the damage does.</summary>
public sealed partial class WGProtogenLimbSystem : EntitySystem
{
    [Dependency] private PainSystem _pain = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProtogenLimbComponent, FractureGradeChangedEvent>(OnBroken);
        SubscribeLocalEvent<WGProtogenLimbComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnBroken(Entity<WGProtogenLimbComponent> ent, ref FractureGradeChangedEvent args)
    {
        if (args.Grade > args.OldGrade && ent.Comp.BreakPain.TryGetValue(args.Grade, out var pain))
            _pain.ChangePain(ent.Owner, pain);
    }

    /// <summary>
    /// The lasting pain goes by the damage in the limb, and damage can drop without a wound that changes. Pain never
    /// changes damage, so this can't loop.
    /// </summary>
    private void OnDamageChanged(Entity<WGProtogenLimbComponent> ent, ref DamageChangedEvent args)
    {
        _pain.RefreshWoundPain(ent.Owner);
    }
}
