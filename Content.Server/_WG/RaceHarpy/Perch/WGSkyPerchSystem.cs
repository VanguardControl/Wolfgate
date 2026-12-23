using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.Perch;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceHarpy.Perch;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHarpy.Perch;

/// <summary>
/// A Harpy's way onto a perch: out of the air, under open sky. The sitting itself is the Perch module's. It hops down where
/// it came from and takes off from there too, so a perch leads nowhere it couldn't fly.
/// </summary>
public sealed partial class WGSkyPerchSystem : EntitySystem
{
    [Dependency] private CEZFlightSystem _flight = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;
    [Dependency] private WGOpenSkySystem _sky = default!;
    [Dependency] private WGPerchSystem _perch = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-down.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkyPercherComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSkyPercherComponent, WGPerchTakeOffEvent>(OnTakeOff);
    }

    private void OnGetVerbs(Entity<WGSkyPercherComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_perch.IsFurniture(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-harpy-perch-verb"),
            Message = Loc.GetString("wg-harpy-perch-verb-message"),
            Icon = Icon,
            Act = () => TryLand(ent, target),
        });
    }

    /// <summary>Lands a flying Harpy on something tall, or says why not.</summary>
    public bool TryLand(Entity<WGSkyPercherComponent> ent, EntityUid spot)
    {
        if (!_perch.IsFurniture(spot) || !_body.CanAct(ent))
            return false;

        if (Refusal(ent, spot) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        if (!_perch.TrySit(ent, spot, SafeGround(ent)))
            return false;

        _flight.DeactivateFlight(ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-harpy-perch-land", ("user", Identity.Entity(ent, EntityManager)), ("spot", spot)), ent);
        return true;
    }

    private LocId? Refusal(Entity<WGSkyPercherComponent> ent, EntityUid spot)
    {
        if (_perch.WhyNot(ent, spot) is { } refusal)
            return refusal;

        if (!TryComp<CEZFlyerComponent>(ent, out var flyer) || !flyer.Active)
            return "wg-harpy-perch-grounded";

        if (!_interaction.InRangeUnobstructed(ent.Owner, spot, ent.Comp.Reach))
            return "wg-harpy-refuse-far";

        if (!_sky.IsOpen(spot))
            return "wg-harpy-perch-roof";

        return null;
    }

    /// <summary>Where it hops down to later: here, unless what is under its wings now is no floor to stand on.</summary>
    private EntityCoordinates? SafeGround(EntityUid uid)
    {
        var here = _transform.GetMoverCoordinates(uid);
        return _turf.TryGetTileRef(here, out var tile) && _perch.IsSafeFloor(tile.Value) ? here : null;
    }

    private void OnTakeOff(Entity<WGSkyPercherComponent> ent, ref WGPerchTakeOffEvent args)
    {
        TryTakeOff(ent);
    }

    /// <summary>Leaves the perch and flies at once.</summary>
    public bool TryTakeOff(EntityUid uid)
    {
        return _body.CanAct(uid) && _perch.Leave(uid) && _flight.TryActivateFlight(uid);
    }
}