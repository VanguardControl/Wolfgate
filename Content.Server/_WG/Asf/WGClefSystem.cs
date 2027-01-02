using System.Numerics;
using Content.Shared._WG.Asf;
using Content.Shared.Anomaly.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Asf;

/// <summary>Strikes a Clef: it hums and leans to the nearest anomaly or artifact for a few seconds.</summary>
public sealed partial class WGClefSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>How far off the answer is played, in tiles: near enough to hear, far enough to tell the side.</summary>
    private const float AnswerOffset = 4f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClefComponent, UseInHandEvent>(OnUse);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGClefComponent>();
        while (query.MoveNext(out var uid, out var clef))
        {
            if (clef.Fades is not { } fades || _timing.CurTime < fades)
                continue;

            clef.Fades = null;
            Lean(uid, null);
        }
    }

    private void OnUse(Entity<WGClefComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Fades != null)
            return;

        ent.Comp.Fades = _timing.CurTime + ent.Comp.Hum;
        _audio.PlayPvs(ent.Comp.Strike, ent);

        var here = _transform.GetMapCoordinates(args.User);
        var find = Nearest(here, ent.Comp.Range, args.User);
        Lean(ent, find);
        if (find is not { } target)
        {
            _popup.PopupEntity(Loc.GetString("wg-asf-clef-silent"), ent, args.User);
            return;
        }

        var offset = target.Position - here.Position;
        var side = offset.LengthSquared() < 0.01f ? Vector2.Zero : offset.Normalized() * MathF.Min(offset.Length(), AnswerOffset);
        _audio.PlayStatic(ent.Comp.Answer, Filter.Entities(args.User), _transform.ToCoordinates(here.Offset(side)), false);
        var strength = offset.Length() / ent.Comp.Range;
        var message = strength < 0.25f ? "wg-asf-clef-strong" : strength < 0.6f ? "wg-asf-clef-clear" : "wg-asf-clef-faint";
        _popup.PopupEntity(Loc.GetString(message), ent, args.User);
    }

    /// <summary>The nearest anomaly or artifact its user isn't carrying.</summary>
    private MapCoordinates? Nearest(MapCoordinates here, float range, EntityUid user)
    {
        MapCoordinates? nearest = null;
        var best = range * range;

        foreach (var found in _lookup.GetEntitiesInRange<AnomalyComponent>(here, range))
            Weigh(found);
        foreach (var found in _lookup.GetEntitiesInRange<XenoArtifactComponent>(here, range))
            Weigh(found);
        return nearest;

        void Weigh(EntityUid found)
        {
            if (found == user || _container.TryGetOuterContainer(found, Transform(found), out var outer) && outer.Owner == user)
                return;

            var place = _transform.GetMapCoordinates(found);
            var distance = (place.Position - here.Position).LengthSquared();
            if (place.MapId != here.MapId || distance > best)
                return;
            best = distance;
            nearest = place;
        }
    }

    private void Lean(EntityUid uid, MapCoordinates? target)
    {
        if (!TryComp<WGBearingComponent>(uid, out var bearing))
            return;

        bearing.Target = target;
        bearing.Label = target == null ? null : "wg-asf-clef-leans";
        Dirty(uid, bearing);
    }
}
