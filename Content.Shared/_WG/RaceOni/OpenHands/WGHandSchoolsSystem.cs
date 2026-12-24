using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Actions.Events;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>Teaches a school when its trait is picked.</summary>
public sealed partial class WGLearnSchoolEffect : BaseTraitEffect
{
    [DataField(required: true)]
    public ProtoId<WGMeleeModePrototype> School;

    public override void Apply(TraitEffectContext ctx)
    {
        ctx.EntMan.System<WGHandSchoolsSystem>().Learn(ctx.Player, School);
    }
}

/// <summary>Who knows which school, and what standing in Mountain does.</summary>
public sealed partial class WGHandSchoolsSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHandSchoolsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHandSchoolsComponent, DisarmAttemptEvent>(OnShoved);
    }

    private void OnMapInit(Entity<WGHandSchoolsComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    /// <summary>Teaches a body a school, if it can still take one in. It takes the place of one it has only by default.</summary>
    public void Learn(EntityUid uid, ProtoId<WGMeleeModePrototype> school)
    {
        if (!TryComp<WGHandSchoolsComponent>(uid, out var schools) || schools.Picked.Count >= schools.Max || schools.Picked.Contains(school))
            return;

        schools.Picked.Add(school);
        Refresh((uid, schools));
    }

    /// <summary>Those picked first, and the usual ones for whatever is left open.</summary>
    private void Refresh(Entity<WGHandSchoolsComponent> ent)
    {
        var modes = new List<ProtoId<WGMeleeModePrototype>> { ent.Comp.Plain };
        modes.AddRange(ent.Comp.Picked);
        foreach (var school in ent.Comp.Usual)
        {
            if (modes.Count <= ent.Comp.Max && !modes.Contains(school))
                modes.Add(school);
        }

        ent.Comp.Modes = modes;
        Dirty(ent);
    }

    private void OnShoved(Entity<WGHandSchoolsComponent> ent, ref DisarmAttemptEvent args)
    {
        if (args.Cancelled || _melee.Stance(ent)?.Rooted != true)
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-oni-mountain-holds", ("target", ent.Owner)), ent);
    }
}
