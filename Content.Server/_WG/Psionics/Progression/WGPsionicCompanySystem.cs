using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Response;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Psionics;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// Time spent talking or emoting nearby counts towards progression and eligibility for an offer.
/// </summary>
public sealed partial class WGPsionicCompanySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicProgressionSystem _progression = default!;

    /// <summary>Someone has to be this close for talk to count as company.</summary>
    private const float Range = 6f;

    /// <summary>Talk counts once in this long, however much is said.</summary>
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(20);

    private readonly HashSet<Entity<ActorComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGPsionicEmotedEvent>(OnEmoted);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        Credit(args.Source);
    }

    private void OnEmoted(ref WGPsionicEmotedEvent args)
    {
        Credit(args.Source);
    }

    /// <summary>Counts a moment of talk, if it was a player's, in company, and not too soon after the last.</summary>
    private void Credit(EntityUid uid)
    {
        if (!HasComp<ActorComponent>(uid) || !_bodies.IsLivingMind(uid))
            return;

        var now = _timing.CurTime;
        var exposure = EnsureComp<WGFieldExposureComponent>(uid);
        if (now < exposure.NextCredit || !InCompany(uid))
            return;

        exposure.NextCredit = now + Period;
        exposure.Company += 1f;
        if (TryComp<WGPsionComponent>(uid, out var psion))
            _progression.Company((uid, psion), 1f);
    }

    /// <summary>Whether another living player is close by.</summary>
    private bool InCompany(EntityUid uid)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), Range, _near);
        foreach (var other in _near)
        {
            if (other.Owner != uid && _bodies.IsLivingMind(other))
                return true;
        }

        return false;
    }
}

/// <summary>Raised broadcast when someone emotes in words of their own, which the chat system has no event for.</summary>
[ByRefEvent]
public readonly record struct WGPsionicEmotedEvent(EntityUid Source);
