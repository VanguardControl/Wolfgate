using Content.Shared._WG.Proteans;
using Content.Shared.Bed.Sleep;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The voice of a Protean's hunger: below <see cref="WGProteanWorkComponent.HungryMass"/> it tells itself, and nobody else,
/// what it thinks of the things near it. It keeps quiet once the Protean runs thin, so the warnings aren't lost in it.
/// </summary>
public sealed partial class WGProteanHungerSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanChewSystem _chew = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanWorkSystem _work = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;
        var query = EntityQueryEnumerator<WGProteanWorkComponent, WGNanomassComponent>();
        while (query.MoveNext(out var uid, out var work, out var nanomass))
        {
            if (nanomass.Thin || HasComp<WGProteanDormantComponent>(uid) || _nanomass.GetMass(uid) >= work.HungryMass)
            {
                work.NextHunger = null;
                continue;
            }

            work.NextHunger ??= now + work.HungerOnset;
            if (now < work.NextHunger)
                continue;

            work.NextHunger = now + _random.Next(work.HungerMinInterval, work.HungerMaxInterval);
            Speak((uid, work));
        }
    }

    /// <summary>Tells the Protean one thing its hunger thinks of. False when nobody is there to hear it.</summary>
    public bool Speak(Entity<WGProteanWorkComponent> ent)
    {
        if (!HasComp<ActorComponent>(_seats.Seat(ent)) || HasComp<SleepingComponent>(ent)
            || _work.Body(ent) is not { } body || Thought(ent, body) is not { } thought)
            return false;

        _seats.Tell(ent, thought, PopupType.Medium);
        return true;
    }

    /// <summary>A thought about something the body can see, or an idle one with nothing worth it near. Never the same twice running.</summary>
    public string? Thought(Entity<WGProteanWorkComponent> ent, EntityUid body)
    {
        if (!_proto.TryIndex(ent.Comp.Appetite, out var appetite))
            return null;

        var thoughts = new List<(LocId Line, EntityUid? Thing)>();
        foreach (var thing in _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(body), ent.Comp.HungerRange, LookupFlags.Uncontained))
        {
            if (thing == body || thing == ent.Owner || MetaData(thing).EntityPrototype is not { } proto)
                continue;

            var family = _chew.Family(proto.ID);
            foreach (var craving in appetite.Cravings)
            {
                if (craving.Line == ent.Comp.LastHunger
                    || !craving.Families.Exists(id => family.Contains(id.Id)) && !_whitelist.IsWhitelistPass(craving.With, thing)
                    || !_examine.InRangeUnOccluded(body, thing, ent.Comp.HungerRange))
                    continue;

                thoughts.Add((craving.Line, thing));
            }
        }

        if (thoughts.Count == 0)
        {
            foreach (var line in appetite.Idle)
            {
                if (line != ent.Comp.LastHunger)
                    thoughts.Add((line, null));
            }
        }

        if (thoughts.Count == 0)
            return null;

        var (said, about) = _random.Pick(thoughts);
        ent.Comp.LastHunger = said;
        return about is { } seen ? Loc.GetString(said, ("thing", seen)) : Loc.GetString(said);
    }
}
