using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceProtogen.Halves;

namespace Content.Server._WG.RaceProtogen.Halves;

/// <summary>Makes a breaking machine limb hurt its Protogen as a breaking bone does.</summary>
public sealed partial class WGProtogenLimbSystem : EntitySystem
{
    [Dependency] private PainSystem _pain = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProtogenLimbComponent, FractureGradeChangedEvent>(OnBroken);
    }

    private void OnBroken(Entity<WGProtogenLimbComponent> ent, ref FractureGradeChangedEvent args)
    {
        if (args.Grade > args.OldGrade && ent.Comp.BreakPain.TryGetValue(args.Grade, out var pain))
            _pain.ChangePain(ent.Owner, pain);
    }
}
