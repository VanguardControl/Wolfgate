using Content.Server._WG.SideServer;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.Psionics;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Optional latency offers and temporary boosts followed by Stilling.</summary>
public sealed partial class WGFieldResponseSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>Delay automatic offers at round start.</summary>
    private static readonly TimeSpan OfferAfter = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan OfferCheck = TimeSpan.FromMinutes(1);

    /// <summary>Stilling duration multiplier after the boost.</summary>
    private const float BoostPrice = 2f;

    private TimeSpan _nextOffer;
    private int _offersMade;
    private readonly List<EntityUid> _fits = new();

    private void InitializeGifts()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _offersMade = 0);
        SubscribeLocalEvent<WGFieldBoostComponent, ComponentShutdown>(OnBoostShutdown);
    }

    private void UpdateGifts(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGFieldBoostComponent>();
        while (query.MoveNext(out var uid, out var boost))
        {
            if (now < boost.Until)
                continue;

            RemCompDeferred<WGFieldBoostComponent>(uid);
            if (TryComp<WGPsionComponent>(uid, out var psion))
                Still((uid, psion), TimeSpan.FromMinutes(_cfg.GetCVar(WGPsionicsCVars.StillingMinutes) * BoostPrice));
        }

        if (now < _nextOffer)
            return;

        _nextOffer = now + OfferCheck;
        OfferToSomeone();
    }

    /// <summary>Check eligibility for an automatic latency offer. Nobody is offered what would cost them their augments.</summary>
    public bool Fits(EntityUid uid)
    {
        return !HasComp<WGPsionComponent>(uid)
               && HasComp<ActorComponent>(uid)
               && TryComp<WGFieldExposureComponent>(uid, out var exposure)
               && !exposure.Offered
               && exposure.Company >= _cfg.GetCVar(WGPsionicsCVars.OfferCompany)
               && _bodies.IsLivingMind(uid)
               && !_bodies.HasChrome(uid)
               && !_bodies.IsMachine(uid);
    }

    /// <summary>Check for one automatic offer per minute.</summary>
    private void OfferToSomeone()
    {
        if (_side.IsSide
            || !_cfg.GetCVar(WGPsionicsCVars.Enabled)
            || !_cfg.GetCVar(WGPsionicsCVars.AutomaticResponses)
            || !_cfg.GetCVar(WGPsionicsCVars.AutomaticOffers)
            || _offersMade >= _cfg.GetCVar(WGPsionicsCVars.OfferLimit)
            || _ticker.RoundDuration() < OfferAfter)
            return;

        _fits.Clear();
        var chance = _cfg.GetCVar(WGPsionicsCVars.OfferChance);
        var query = EntityQueryEnumerator<WGFieldExposureComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (Fits(uid) && _random.Prob(Math.Clamp(chance, 0f, 1f)))
                _fits.Add(uid);
        }

        if (_fits.Count == 0)
            return;

        if (Offer(_random.Pick(_fits), "Automatic response"))
            _offersMade++;
    }

    /// <summary>Offer latency to one player if eligible.</summary>
    public bool Offer(EntityUid uid, string by)
    {
        if (HasComp<WGPsionComponent>(uid) || _bodies.IsMachine(uid) || !TryComp<ActorComponent>(uid, out var actor))
            return false;

        EnsureComp<WGFieldExposureComponent>(uid).Offered = true;
        _eui.OpenEui(new WGFieldResponseOfferEui(this, uid), actor.PlayerSession);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} offered latency to {ToPrettyString(uid):player}");
        return true;
    }

    /// <summary>What they said. Yes makes them a latent.</summary>
    public void OfferAnswered(EntityUid uid, bool accepted)
    {
        if (!Exists(uid) || HasComp<WGPsionComponent>(uid))
            return;

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} {(accepted ? "accepted" : "turned away")} the offer of latency");
        if (!accepted)
        {
            _popup.PopupEntity(Loc.GetString("wg-response-offer-declined"), uid, uid, PopupType.Small);
            return;
        }

        if (_psionics.MakePsion(uid) != null)
            Whisper(uid, Loc.GetString("wg-response-offer-accepted"));
    }

    /// <summary>
    /// The boost refills Focus and darkens the eyes. When it ends
    /// they are stilled for twice as long as usual.
    /// </summary>
    public void Boost(Entity<WGPsionComponent> ent)
    {
        var now = _timing.CurTime;
        var boost = EnsureComp<WGFieldBoostComponent>(ent);
        boost.Until = now + TimeSpan.FromSeconds(Math.Max(5f, _cfg.GetCVar(WGPsionicsCVars.BoostSeconds)));
        if (boost.Eyes == null && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
        {
            boost.Eyes = humanoid.EyeColor;
            humanoid.EyeColor = Color.Black;
            Dirty(ent.Owner, humanoid);
        }

        ent.Comp.StilledUntil = TimeSpan.Zero;
        _psionics.SetHolds(ent, _psionics.Capacity(ent.Comp), 0);
        Eyes(ent, Loc.GetString("wg-response-boost"), EyesSeconds * 1.5f);
        _popup.PopupEntity(Loc.GetString("wg-response-boost-others", ("target", ent.Owner)), ent, Filter.PvsExcept(ent), true, PopupType.Medium);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"Applied the field boost to {ToPrettyString(ent):player}");
    }

    private void OnBoostShutdown(Entity<WGFieldBoostComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Eyes is not { } eyes || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        humanoid.EyeColor = eyes;
        Dirty(ent.Owner, humanoid);
    }
}
