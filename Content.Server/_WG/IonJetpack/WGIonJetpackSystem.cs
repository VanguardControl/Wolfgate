using Content.Server.Movement.Systems;
using Content.Server.PowerCell;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.IonJetpack;
using Content.Shared.Movement.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.IonJetpack;

/// <summary>Draws an active ion jetpack's power from its cell; cuts it when the cell is spent or pulled, or in atmosphere.</summary>
public sealed partial class WGIonJetpackSystem : EntitySystem
{
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private JetpackSystem _jetpack = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private readonly List<(EntityUid Pack, JetpackComponent Jetpack)> _cut = new();
    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<ActiveJetpackComponent, JetpackComponent, WGIonJetpackComponent>();
        while (query.MoveNext(out var uid, out _, out var jetpack, out var ion))
        {
            // As for gas packs, a wearer carried below orbit on a hull never changes parent, so the pack is cut here.
            if (_jetpack.WgWearerInAtmosphere((uid, jetpack))
                || !_powerCell.TryUseCharge(uid, Draw((uid, ion), jetpack.JetpackUser), user: jetpack.JetpackUser))
                _cut.Add((uid, jetpack));
        }

        foreach (var (uid, jetpack) in _cut)
        {
            _jetpack.SetEnabled(uid, jetpack, false, jetpack.JetpackUser);
        }

        _cut.Clear();
    }

    /// <summary>Whether its cell holds at least a second of thrust for the wearer; they are told why not.</summary>
    public bool HasPower(Entity<WGIonJetpackComponent> pack, EntityUid user)
    {
        // The jetpack asks this when switching off too, which needs no excuse.
        return _powerCell.HasCharge(pack, Draw(pack, user), user: HasComp<ActiveJetpackComponent>(pack) ? null : user);
    }

    /// <summary>Charge for one second; a large body takes more to move.</summary>
    private float Draw(Entity<WGIonJetpackComponent> pack, EntityUid? user)
    {
        return pack.Comp.Draw * (float) Interval.TotalSeconds * _shape.Needs(user);
    }
}
