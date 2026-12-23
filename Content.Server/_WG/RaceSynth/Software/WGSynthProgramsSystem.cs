using System.Linq;
using Content.Server._WG.Synthetics;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>The two programs that only change numbers: Brownout on the draw, and heat routing on where overclock heat goes.</summary>
public sealed partial class WGSynthProgramsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGSynthSoftwareSystem _software = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly ProtoId<WoundPrototype> ServoWound = "WGWolfmedServoDamageWound";
    private static readonly TimeSpan StillCheck = TimeSpan.FromSeconds(1);

    /// <summary>How far a body can shift in a second and still count as still, in tiles.</summary>
    private const float StillShift = 0.05f;

    private TimeSpan _nextStillCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeatRoutingComponent, WGChassisHeatEvent>(OnHeat);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextStillCheck)
            return;

        _nextStillCheck = _timing.CurTime + StillCheck;
        var query = EntityQueryEnumerator<WGBrownoutComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var brownout, out var xform))
        {
            var still = brownout.Last.EntityId.IsValid() && _transform.InRange(xform.Coordinates, brownout.Last, StillShift);
            brownout.Last = xform.Coordinates;
            if (still == brownout.Still)
                continue;

            brownout.Still = still;
            _software.RefreshDraw(uid);
        }
    }

    /// <summary>Gives a program that was just loaded a sensible start.</summary>
    public void Started(EntityUid body)
    {
        if (TryComp(body, out WGHeatRoutingComponent? routing) && routing.Limb == null)
            NextLimb((body, routing));
    }

    #region Heat routing

    /// <summary>The limb the heat goes into, or null when none is picked or it has come off.</summary>
    public EntityUid? GetLimb(Entity<WGHeatRoutingComponent> body)
    {
        return CompOrNull<BodyPartComponent>(body.Comp.Limb)?.Body == body.Owner ? body.Comp.Limb : null;
    }

    /// <summary>Picks the next arm or leg round.</summary>
    public void NextLimb(Entity<WGHeatRoutingComponent> body)
    {
        var limbs = _body.GetBodyChildren(body)
            .Where(part => part.Component.PartType is BodyPartType.Arm or BodyPartType.Leg)
            .Select(part => part.Id)
            .ToList();
        body.Comp.Limb = limbs.Count == 0 ? null : limbs[(limbs.IndexOf(GetLimb(body) ?? EntityUid.Invalid) + 1) % limbs.Count];
    }

    private void OnHeat(Entity<WGHeatRoutingComponent> ent, ref WGChassisHeatEvent args)
    {
        if (GetLimb(ent) is not { } limb || Severity(limb, ServoWound) > FixedPoint2.Zero)
            return;

        // The tick that brings the limb to its limit still goes into it, and burns it out.
        args.Part = limb;
        if (Severity(limb, WGChassisPanelSystem.OverheatingWound) + args.Heat < FixedPoint2.New(ent.Comp.Limit))
            return;

        _wounds.CreateOrMergeWound(limb, ServoWound, FixedPoint2.New(ent.Comp.Ruin));
        _popup.PopupEntity(Loc.GetString("wg-software-heat-ruined", ("part", limb)), ent, ent, PopupType.LargeCaution);
    }

    private FixedPoint2 Severity(EntityUid part, ProtoId<WoundPrototype> wound)
    {
        foreach (var found in _wounds.GetWounds(part))
        {
            if (found.Comp.Prototype == wound && found.Comp.State is not WoundState.Healed and not WoundState.Scarred)
                return found.Comp.Severity;
        }

        return FixedPoint2.Zero;
    }

    #endregion
}
