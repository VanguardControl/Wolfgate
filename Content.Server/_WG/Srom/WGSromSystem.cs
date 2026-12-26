using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Server._WG.Synthetics;
using Content.Shared._WG.Srom;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Srom;

/// <summary>Voluntary sleep and temporary visits. The original mind always owns the body.</summary>
public sealed partial class WGSromSystem : EntitySystem
{
    [Dependency] private WGLowPowerSystem _synthetics = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SleepingSystem _sleep = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private sealed record Invitation(EntityUid Guest, EntityUid HostMind, EntityUid GuestMind, TimeSpan Until);
    private sealed record Sleeper(EntityUid Body, EntityUid Mind)
    {
        public EntityUid? Avatar;
        public WGSromForm Form;
    }

    private readonly Dictionary<EntityUid, Invitation> _offers = new();
    private readonly List<Pool> _pools = new();
    private TimeSpan _nextCheck;
    private bool Enabled => _cfg.GetCVar(WGSromCVars.Enabled);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(Identify);
        SubscribeLocalEvent<WGSromKeepsakeComponent, GetVerbsEvent<Verb>>(GiftVerbs);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(Verbs);
        InitializeLeaving();
        SubscribeLocalEvent<WGSromAvatarComponent, WGSromWakeEvent>(Wake);
        SubscribeLocalEvent<WGSromAvatarComponent, WGSromChangeEvent>(Change);
        SubscribeLocalEvent<WGSromAvatarComponent, WGSromShapeEvent>(Shape);
        SubscribeLocalEvent<WGSromAvatarComponent, WGSromTideEvent>(Tide);
        SubscribeLocalEvent<WGSromAvatarComponent, GetVerbsEvent<Verb>>(ReturnVerb);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _offers.Clear();
            _pools.Clear();
            _nextCheck = TimeSpan.Zero;
        });
    }

    private bool IsSpecies(EntityUid body, string species) =>
        TryComp<HumanoidAppearanceComponent>(body, out var appearance) && appearance.Species == species;

    private bool Present(EntityUid uid) =>
        !TerminatingOrDeleted(uid) && TryComp<ActorComponent>(uid, out var actor) &&
        actor.PlayerSession.Status == SessionStatus.InGame && actor.PlayerSession.AttachedEntity == uid;

    private bool Ready(EntityUid body) =>
        Enabled && Present(body) && HasComp<HumanoidAppearanceComponent>(body) &&
        !_synthetics.IsSynthetic(body) && _mobs.IsAlive(body) && !HasComp<SleepingComponent>(body) && !HasComp<ForcedSleepingComponent>(body) &&
        _blocker.CanInteract(body, null) && _minds.TryGetMind(body, out _, out var mind) &&
        mind.OwnedEntity == body && mind.VisitingEntity == null && FindBody(body) == null;

    private bool Together(EntityUid host, EntityUid guest) =>
        host != guest && _interaction.InRangeUnobstructed(host, guest, 1.65f);

    private void Verbs(GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        var other = args.Target;
        if (!Enabled || !HasComp<HumanoidAppearanceComponent>(other) || !args.CanInteract || !args.CanAccess || !Ready(user))
            return;
        if (user == other)
        {
            if (IsSpecies(user, "Skrell"))
                args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-alone"), Act = () => Begin(user) });
            if (_offers.ContainsKey(user))
                args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-cancel"), Act = () => _offers.Remove(user) });
            return;
        }

        if (!Ready(other) || !Together(user, other))
            return;
        if (_offers.TryGetValue(other, out var invite) && invite.Guest == user && invite.Until > _time.CurTime)
        {
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-accept"), Act = () => Accept(other, user) });
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-decline"), Act = () => Decline(other, invite) });
        }
        if (IsSpecies(user, "Skrell") && !_offers.ContainsKey(user))
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-offer"), Act = () => Invite(user, other) });
    }

    private void Decline(EntityUid host, Invitation invite)
    {
        if (_offers.GetValueOrDefault(host) == invite)
            _offers.Remove(host);
    }

    /// <summary>Only a nearby Skrell can offer one private visit at a time.</summary>
    public bool Invite(EntityUid host, EntityUid guest)
    {
        if (!Ready(host) || !IsSpecies(host, "Skrell") || !Ready(guest) || !Together(host, guest) ||
            _offers.ContainsKey(host) || !_minds.TryGetMind(host, out var a, out _) ||
            !_minds.TryGetMind(guest, out var b, out _))
            return false;
        _offers[host] = new(guest, a, b, _time.CurTime + TimeSpan.FromSeconds(30));
        _popup.PopupEntity(Loc.GetString("wg-srom-invited", ("host", host)), host, guest, PopupType.Large);
        _popup.PopupEntity(Loc.GetString("wg-srom-wait"), host, host);
        return true;
    }

    /// <summary>The invited player accepts while both are conscious and within reach.</summary>
    public bool Accept(EntityUid host, EntityUid guest)
    {
        if (!_offers.TryGetValue(host, out var offer) || offer.Guest != guest || offer.Until <= _time.CurTime ||
            !_minds.TryGetMind(host, out var a, out _) || a != offer.HostMind ||
            !_minds.TryGetMind(guest, out var b, out _) || b != offer.GuestMind)
            return false;
        _offers.Remove(host);
        return Start(host, guest);
    }

    /// <summary>Start a private dream without a guest.</summary>
    public bool Begin(EntityUid host) => Start(host, null);

    private bool Start(EntityUid host, EntityUid? guest)
    {
        if (!Ready(host) || !IsSpecies(host, "Skrell") ||
            !_minds.TryGetMind(host, out var mind, out _) || _pools.Count >= 12)
            return false;

        if (_depth.IsInCoda(host))
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-dream-coda"), host, host);
            return false;
        }

        var pool = new Pool(new Sleeper(host, mind), _time.CurTime + TimeSpan.FromSeconds(4));
        if (guest is { } other)
        {
            if (!Ready(other) || !Together(host, other) || !_minds.TryGetMind(other, out var second, out _))
                return false;
            pool.Guest = new(other, second) { Form = IsSpecies(other, "WGMoyo") ? WGSromForm.Bell : WGSromForm.Moth };
        }

        if (!OpenSanctuary(pool) || !_sleep.TrySleeping(host))
            return false;
        if (guest is { } partner && !_sleep.TrySleeping(partner))
        {
            _sleep.TryWaking(host);
            return false;
        }
        _pools.Add(pool);
        _offers.Remove(host);
        EnsureComp<WGSromSleeperComponent>(host);
        if (guest is { } visitor)
        {
            _offers.Remove(visitor);
            EnsureComp<WGSromSleeperComponent>(visitor);
        }
        return true;
    }

    private Pool? FindBody(EntityUid body) => _pools.Find(p => p.Host.Body == body || p.Guest?.Body == body);

    private Pool? FindAvatar(EntityUid avatar) =>
        _pools.Find(p => p.Host.Avatar == avatar || p.Guest?.Avatar == avatar);

    private bool Valid(Sleeper sleeper) =>
        !TerminatingOrDeleted(sleeper.Body) && HasComp<SleepingComponent>(sleeper.Body) &&
        !HasComp<ForcedSleepingComponent>(sleeper.Body) && _mobs.IsAlive(sleeper.Body) &&
        !_synthetics.IsSynthetic(sleeper.Body) &&
        Present(sleeper.Avatar ?? sleeper.Body) && TryComp<MindComponent>(sleeper.Mind, out var mind) &&
        mind.OwnedEntity == sleeper.Body && mind.VisitingEntity == sleeper.Avatar;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if ((_pools.Count == 0 && _offers.Count == 0) || _time.CurTime < _nextCheck)
            return;
        _nextCheck = _time.CurTime + TimeSpan.FromSeconds(.15);
        foreach (var (host, offer) in _offers.ToArray())
        {
            if (!Enabled || offer.Until <= _time.CurTime || !Present(host) || !Present(offer.Guest))
                _offers.Remove(host);
        }

        for (var i = _pools.Count - 1; i >= 0; i--)
        {
            var pool = _pools[i];
            if (!Enabled || pool.Interrupted || !Valid(pool.Host) || _depth.IsInCoda(pool.Host.Body) || !IsSpecies(pool.Host.Body, "Skrell") ||
                pool.Guest is { } guest && (!Valid(guest) || !Together(pool.Host.Body, guest.Body)))
            {
                Close(pool);
                continue;
            }
            if (_time.CurTime < pool.EnterAt)
                continue;
            if (pool.Host.Avatar == null)
            {
                CreatePool(pool);
                Visit(pool, pool.Host, 0);
                if (pool.Guest is { } companion)
                    Visit(pool, companion, 1);
            }
            if (TerminatingOrDeleted(pool.Grid) || !Confine(pool, pool.Host) ||
                pool.Guest is { } peer && !Confine(pool, peer))
                Close(pool);
            else if (pool.Guest == null)
                StillWater(pool);
        }
    }

    private void Visit(Pool pool, Sleeper sleeper, int offset)
    {
        var avatar = SpawnAttachedTo("WGSromAvatar", At(pool, offset, 0));
        sleeper.Avatar = avatar;
        _meta.SetEntityName(avatar, Name(sleeper.Body));
        _appearance.SetData(avatar, WGSromVisual.Form, sleeper.Form);
        _actions.AddAction(avatar, "WGActionSromChange");
        if (sleeper == pool.Host)
        {
            foreach (var action in Brushes)
                _actions.AddAction(avatar, action);
        }
        _actions.AddAction(avatar, "WGActionSromWake");
        _minds.Visit(sleeper.Mind, avatar);
        SetAway(sleeper.Body, false);
        var still = pool.Guest != null && IsSpecies(pool.Guest.Body, "WGMoyo");
        _popup.PopupEntity(Loc.GetString(still ? "wg-srom-still" : "wg-srom-arrive"), avatar, avatar, PopupType.Large);
    }

    private void ReturnVerb(Entity<WGSromAvatarComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || FindAvatar(ent.Owner) is not { } pool)
            return;
        args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-end"), Act = () => Close(pool) });
        if (CanOffer(pool, ent.Owner))
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-offer-memory"), Act = () => OfferMemory(pool, ent.Owner) });
        if (pool.Host.Avatar == ent.Owner && pool.Offering is { } gift)
            DecisionVerbs(pool, gift, args);
    }

    private void Wake(Entity<WGSromAvatarComponent> ent, ref WGSromWakeEvent args)
    {
        if (!args.Handled && FindAvatar(ent.Owner) is { } pool)
        {
            args.Handled = true;
            pool.Interrupted = true;
        }
    }

    private void Change(Entity<WGSromAvatarComponent> ent, ref WGSromChangeEvent args)
    {
        if (args.Handled || FindAvatar(ent.Owner) is not { } pool)
            return;
        var who = pool.Host.Avatar == ent.Owner ? pool.Host : pool.Guest!;
        who.Form = (WGSromForm) (((int) who.Form + 1) % 3);
        _appearance.SetData(ent.Owner, WGSromVisual.Form, who.Form);
        if (who == pool.Host)
            Remember(pool);
        args.Handled = true;
    }

    private void Close(Pool pool)
    {
        if (!_pools.Remove(pool))
            return;
        if (pool.Guest != null)
            Return(pool.Guest);
        Return(pool.Host);
        if (pool.Map is { } map && !TerminatingOrDeleted(map))
            QueueDel(map);
    }

    private void Return(Sleeper sleeper)
    {
        if (sleeper.Avatar is { } avatar)
        {
            if (TryComp<MindComponent>(sleeper.Mind, out var mind) && mind.VisitingEntity == avatar)
                _minds.UnVisit(sleeper.Mind, mind);
            if (!TerminatingOrDeleted(avatar))
                QueueDel(avatar);
        }
        if (!TerminatingOrDeleted(sleeper.Body))
        {
            RemComp<WGSromSleeperComponent>(sleeper.Body);
            SetAway(sleeper.Body, !HasComp<ActorComponent>(sleeper.Body));
        }
        if (!TerminatingOrDeleted(sleeper.Body) && HasComp<SleepingComponent>(sleeper.Body) &&
            _mobs.IsAlive(sleeper.Body) && _minds.TryGetMind(sleeper.Body, out var owner, out _) && owner == sleeper.Mind)
            _sleep.TryWaking(sleeper.Body);
    }
}
