using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.Psionics;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Null;

/// <summary>
/// What Null gives. Her offer: latency, to someone with no powered implants who has spent the round in company, which
/// they may turn away. And, rarely, the fleet looking through a psion: a full hex and black eyes for a minute, paid for
/// with a long Stilling.
/// </summary>
public sealed partial class WGNullSystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>Null makes no offer of her own this early in a round.</summary>
    private static readonly TimeSpan OfferAfter = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan OfferCheck = TimeSpan.FromMinutes(1);

    /// <summary>The Stilling after the fleet has looked through someone is this many times the usual one.</summary>
    private const float LookThroughPrice = 2f;

    private TimeSpan _nextOffer;
    private int _offersMade;
    private readonly List<EntityUid> _fits = new();

    private void InitializeGifts()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _offersMade = 0);
        SubscribeLocalEvent<WGNullLookedThroughComponent, ComponentShutdown>(OnLookedThroughShutdown);
    }

    private void UpdateGifts(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGNullLookedThroughComponent>();
        while (query.MoveNext(out var uid, out var looked))
        {
            if (now < looked.Until)
                continue;

            RemCompDeferred<WGNullLookedThroughComponent>(uid);
            if (TryComp<WGPsionComponent>(uid, out var psion))
                Still((uid, psion), TimeSpan.FromMinutes(_cfg.GetCVar(WGPsionicsCVars.StillingMinutes) * LookThroughPrice));
        }

        if (now < _nextOffer)
            return;

        _nextOffer = now + OfferCheck;
        OfferToSomeone();
    }

    /// <summary>Whether someone is the kind Null would offer latency to: alive, no machine in them, and a round spent with others.</summary>
    public bool Fits(EntityUid uid)
    {
        return !HasComp<WGPsionComponent>(uid)
               && HasComp<ActorComponent>(uid)
               && TryComp<WGNullRegardComponent>(uid, out var regard)
               && !regard.Offered
               && regard.Company >= _cfg.GetCVar(WGPsionicsCVars.OfferCompany)
               && _bodies.IsLivingMind(uid)
               && !_bodies.HasChrome(uid)
               && !_bodies.IsMachine(uid);
    }

    /// <summary>Null's own choice, once a minute: rarely, one person who fits is asked.</summary>
    private void OfferToSomeone()
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled)
            || !_cfg.GetCVar(WGPsionicsCVars.NullAutonomy)
            || !_cfg.GetCVar(WGPsionicsCVars.NullOffers)
            || _offersMade >= _cfg.GetCVar(WGPsionicsCVars.OfferLimit)
            || _ticker.RoundDuration() < OfferAfter)
            return;

        _fits.Clear();
        var chance = _cfg.GetCVar(WGPsionicsCVars.OfferChance);
        var query = EntityQueryEnumerator<WGNullRegardComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (Fits(uid) && _random.Prob(Math.Clamp(chance, 0f, 1f)))
                _fits.Add(uid);
        }

        if (_fits.Count == 0)
            return;

        if (Offer(_random.Pick(_fits), "Null"))
            _offersMade++;
    }

    /// <summary>Asks someone whether they want what Null has to give. False if they could not be asked.</summary>
    public bool Offer(EntityUid uid, string by)
    {
        if (HasComp<WGPsionComponent>(uid) || _bodies.IsMachine(uid) || !TryComp<ActorComponent>(uid, out var actor))
            return false;

        EnsureComp<WGNullRegardComponent>(uid).Offered = true;
        _eui.OpenEui(new WGNullOfferEui(this, uid), actor.PlayerSession);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} offered latency to {ToPrettyString(uid):player}");
        return true;
    }

    /// <summary>What they said. Yes makes them a latent.</summary>
    public void OfferAnswered(EntityUid uid, bool accepted)
    {
        if (!Exists(uid) || HasComp<WGPsionComponent>(uid))
            return;

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} {(accepted ? "accepted" : "turned away")} Null's offer");
        if (!accepted)
        {
            _popup.PopupEntity(Loc.GetString("wg-null-offer-declined"), uid, uid, PopupType.Small);
            return;
        }

        if (_psionics.MakePsion(uid) != null)
            Whisper(uid, Loc.GetString("wg-null-offer-accepted"));
    }

    /// <summary>
    /// The fleet looks through a psion: every edge lit at once and their eyes gone black, for a minute. When it ends
    /// they are stilled for twice as long as usual.
    /// </summary>
    public void LookThrough(Entity<WGPsionComponent> ent)
    {
        var now = _timing.CurTime;
        var looked = EnsureComp<WGNullLookedThroughComponent>(ent);
        looked.Until = now + TimeSpan.FromSeconds(Math.Max(5f, _cfg.GetCVar(WGPsionicsCVars.LookThroughSeconds)));
        if (looked.Eyes == null && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
        {
            looked.Eyes = humanoid.EyeColor;
            humanoid.EyeColor = Color.Black;
            Dirty(ent.Owner, humanoid);
        }

        ent.Comp.StilledUntil = TimeSpan.Zero;
        _psionics.SetHolds(ent, _psionics.Capacity(ent.Comp), 0);
        Eyes(ent, Loc.GetString("wg-null-look-through"), EyesSeconds * 1.5f);
        _popup.PopupEntity(Loc.GetString("wg-null-look-through-others", ("target", ent.Owner)), ent, Filter.PvsExcept(ent), true, PopupType.Medium);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"The fleet looks through {ToPrettyString(ent):player}");
    }

    private void OnLookedThroughShutdown(Entity<WGNullLookedThroughComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Eyes is not { } eyes || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        humanoid.EyeColor = eyes;
        Dirty(ent.Owner, humanoid);
    }
}
