using Content.Server._WG.Defcon;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.Roles;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Roles;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Random;
using Content.Shared._WG.Lattice;
using Content.Shared.Actions;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared._WG.Cathedral.Rooms;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Lattice;

/// <summary>
/// The Choir, as players. Someone whose Drift runs very high hears the song once a round and gets an action to answer
/// it; nobody joins without using it. A Choir player takes the Choir's faction, stops hallucinating, is briefed on
/// what the Choir wants, counts towards DEFCON, and gets up again after dying. Admins are told of each offer and each join. Population and member
/// caps keep it out of quiet rounds.
/// </summary>
public sealed partial class WGChoirSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private WGDeepRisingSystem _rising = default!;
    [Dependency] private WGRemadeConversionSystem _conversion = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private Content.Server._WG.Ghost.GhostNoticeSystem _ghostNotice = default!;
    [Dependency] private WGSeatSystem _seats = default!;

    public const string Faction = "WGChoir";
    private const string ActionPrototype = "WGChoirActionAnswer";
    private const string MindRole = "WGMindRoleChoir";

    /// <summary>Chance that answering the song turns the player Remade instead.</summary>
    private const float AbominationChance = 0.5f;

    /// <summary>One Choir player is allowed for this many with a body.</summary>
    private const int PlayersPerMember = 10;

    /// <summary>How many Choir players even a small round allows.</summary>
    private const int FewestMembers = 3;

    /// <summary>How long the offer stays open.</summary>
    private static readonly TimeSpan OfferTime = TimeSpan.FromMinutes(5);

    private readonly HashSet<NetUserId> _offered = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _offered.Clear());
        SubscribeLocalEvent<WGChoirOfferComponent, WGChoirAnswerEvent>(OnAnswer);
        SubscribeLocalEvent<WGChoirOfferComponent, ComponentShutdown>(OnOfferShutdown);
        SubscribeLocalEvent<WGChoirMemberComponent, ComponentShutdown>(OnMemberShutdown);
        SubscribeLocalEvent<WGDefconGatherEvent>(OnDefconGather);
        SubscribeLocalEvent<WGChoirMarkComponent, ExaminedEvent>(OnMarkExamined);
    }

    /// <summary>Offers the song to a player deep enough in Drift, if the round allows it and they haven't had it.</summary>
    public void Consider(ICommonSession session, EntityUid mob, float drift)
    {
        if (drift < _config.GetCVar(WGChoirCVars.MinDrift)
            || !Open
            || _mobState.IsDead(mob)
            || HasComp<WGChoirMemberComponent>(mob)
            || HasComp<WGChoirOfferComponent>(mob)
            || _offered.Contains(session.UserId)
            || Full())
            return;

        Offer(session, mob);
    }

    /// <summary>Gives a player the offer and its action, whatever the caps say.</summary>
    public void Offer(ICommonSession session, EntityUid mob)
    {
        // The song has no name to call them by.
        if (HasComp<WGNamelessComponent>(mob))
            return;

        _offered.Add(session.UserId);
        var offer = EnsureComp<WGChoirOfferComponent>(mob);
        offer.Expires = _timing.CurTime + OfferTime;
        offer.Action = _actions.AddAction(mob, ActionPrototype);
        var home = AtHome(mob);
        if (home && offer.Action is { } action)
            _meta.SetEntityDescription(action, Loc.GetString("wg-choir-action-home"));

        _popup.PopupEntity(Loc.GetString("wg-choir-offer-popup"), mob, session, PopupType.LargeCaution);
        Tell(session, Loc.GetString(home ? "wg-choir-offer-home" : "wg-choir-offer"));
        _chat.SendAdminAlert(mob, Loc.GetString("wg-choir-admin-offered"));
        _ghostNotice.Notify(mob, Content.Server._WG.Ghost.GhostNoticeKind.Choir, Loc.GetString("wg-ghost-notice-choir-offered", ("player", mob)));
    }

    /// <summary>Makes someone Choir.</summary>
    public void Join(EntityUid mob)
    {
        RemComp<WGChoirOfferComponent>(mob);
        if (HasComp<WGChoirMemberComponent>(mob))
            return;

        // Heal before Unrevivable goes on, in case a rejuvenate clears it.
        var member = EnsureComp<WGChoirMemberComponent>(mob);
        if (_mobState.IsCritical(mob) || HasComp<WolfmedDownedComponent>(mob))
            Mend((mob, member));

        _factions.AddFaction((mob, null), Faction);
        MarkUnrevivable(mob);
        if (_mind.TryGetMind(mob, out var mindId, out var mind) && !_roles.MindHasRole<WGChoirRoleComponent>(mindId))
            _roles.MindAddRole(mindId, MindRole, mind, true);

        MarkPda(mob);
        var joined = new WGChoirJoinedEvent(mob);
        RaiseLocalEvent(ref joined);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(mob):player} joined the Choir");
        _chat.SendAdminAlert(mob, Loc.GetString("wg-choir-admin-joined"));
        _ghostNotice.Notify(mob, Content.Server._WG.Ghost.GhostNoticeKind.Choir, Loc.GetString("wg-ghost-notice-choir-joined", ("player", mob)));
        if (_player.TryGetSessionByEntity(mob, out var session))
        {
            _popup.PopupEntity(Loc.GetString("wg-choir-joined-popup"), mob, session, PopupType.LargeCaution);
            Tell(session, Loc.GetString("wg-choir-briefing"));
        }
    }

    /// <summary>How many members players still control, counting the fallen who will get up.</summary>
    public int Members()
    {
        var count = 0;
        var query = EntityQueryEnumerator<WGChoirMemberComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_player.TryGetSessionByEntity(uid, out _) ? !_mobState.IsDead(uid) || !StaysDead(uid) : MayRise(uid))
                count++;
        }

        return count;
    }

    /// <summary>How many Choir players a round with this many in bodies allows, up to a most.</summary>
    public static int Cap(int players, int most)
    {
        return Math.Min(most, Math.Max(FewestMembers, players / PlayersPerMember));
    }

    /// <summary>Whether the Choir has all the players this round allows.</summary>
    private bool Full()
    {
        return Room() <= 0;
    }

    /// <summary>Whether the song looks for people by itself: it is on, and enough players have a body.</summary>
    public bool Open => _config.GetCVar(WGChoirCVars.Enabled) && _seats.InPlay >= _config.GetCVar(WGChoirCVars.MinPlayers);

    /// <summary>How many more players this round allows the Choir.</summary>
    public int Room()
    {
        return Math.Max(0, Cap(_seats.InPlay, _config.GetCVar(WGChoirCVars.MaxMembers)) - Members());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGChoirOfferComponent>();
        while (query.MoveNext(out var uid, out var offer))
        {
            if (now >= offer.Expires)
                RemCompDeferred<WGChoirOfferComponent>(uid);
        }

        UpdateFallen(now);
    }

    /// <summary>Scrawls glyphs on the PDA a new member carries, so it reads as Choir to anyone who looks.</summary>
    private void MarkPda(EntityUid mob)
    {
        if (_inventory.TryGetSlotEntity(mob, "id", out var pda))
            EnsureComp<WGChoirMarkComponent>(pda.Value);
    }

    private void OnAnswer(Entity<WGChoirOfferComponent> ent, ref WGChoirAnswerEvent args)
    {
        args.Handled = true;
        // Critical can still answer; the dead can't.
        if (_mobState.IsDead(ent.Owner))
            return;

        // Several offers can be open at once, so the cap is checked again on answering.
        if (Full())
        {
            if (_player.TryGetSessionByEntity(ent.Owner, out var session))
                _popup.PopupEntity(Loc.GetString("wg-choir-full"), ent.Owner, session, PopupType.Medium);

            RemComp<WGChoirOfferComponent>(ent.Owner);
            return;
        }

        if (!_player.TryGetSessionByEntity(ent.Owner, out var answering))
            return;

        // Two asks, both plain about the cost. Where the first was read decides it, so nobody walks into the toss.
        var mob = ent.Owner;
        var home = AtHome(mob);
        _eui.OpenEui(new WolfmedChoiceEui(new WolfmedChoiceEuiState(
            Loc.GetString("wg-choir-confirm-title"),
            Loc.GetString(home ? "wg-choir-confirm-text-home" : "wg-choir-confirm-text"),
            Loc.GetString("wg-choir-confirm-accept"),
            Loc.GetString("wg-choir-confirm-deny")), first =>
        {
            if (!first || !HasComp<WGChoirOfferComponent>(mob))
                return;

            _eui.OpenEui(new WolfmedChoiceEui(new WolfmedChoiceEuiState(
                Loc.GetString("wg-choir-confirm-final-title"),
                Loc.GetString(home ? "wg-choir-confirm-final-text-home" : "wg-choir-confirm-final-text"),
                Loc.GetString("wg-choir-confirm-final-accept"),
                Loc.GetString("wg-choir-confirm-deny")), second =>
            {
                if (!second || !HasComp<WGChoirOfferComponent>(mob) || _mobState.IsDead(mob))
                    return;

                // Others may have joined while the dialogs were open.
                if (Full())
                {
                    _popup.PopupEntity(Loc.GetString("wg-choir-full"), mob, mob, PopupType.Medium);
                    RemComp<WGChoirOfferComponent>(mob);
                    return;
                }

                Answer(mob, !home && _random.Prob(AbominationChance));
            }), answering);
        }), answering);
    }

    /// <summary>
    /// Answers with a known outcome: half join the Choir and half die where they stand and rise as Remade, but on the
    /// Choir's own world everyone joins. A body that can never turn Remade, such as a cyborg's, always joins; one only
    /// necrotoxin keeps from turning loses the offer instead.
    /// </summary>
    public void Answer(EntityUid mob, bool abomination)
    {
        if (!abomination || !_conversion.CanConvert(mob, once: true, ignoreNecrotoxin: true))
        {
            Join(mob);
            return;
        }

        if (!_conversion.CanConvert(mob, once: true))
        {
            Withdraw(mob);
            return;
        }

        RemComp<WGChoirOfferComponent>(mob);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(mob):player} answered the Choir and is turning Remade");
        _chat.SendAdminAlert(mob, Loc.GetString("wg-choir-admin-abomination"));
        if (_player.TryGetSessionByEntity(mob, out var session))
            _popup.PopupEntity(Loc.GetString("wg-choir-abomination-popup"), mob, session, PopupType.LargeCaution);

        _mobState.ChangeMobState(mob, MobState.Dead);
        if (_rising.Raise(mob, false))
            _ghostNotice.Notify(mob, Content.Server._WG.Ghost.GhostNoticeKind.Choir, Loc.GetString("wg-ghost-notice-choir-turning", ("player", mob)));
    }

    /// <summary>Takes the offer back from a body the toss would have turned Remade, had necrotoxin not protected it.</summary>
    private void Withdraw(EntityUid mob)
    {
        RemComp<WGChoirOfferComponent>(mob);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(mob):player} answered the Choir, but necrotoxin kept them from turning Remade");
        _chat.SendAdminAlert(mob, Loc.GetString("wg-choir-admin-withdrawn"));
        if (!_player.TryGetSessionByEntity(mob, out var session))
            return;

        _popup.PopupEntity(Loc.GetString("wg-choir-withdrawn-popup"), mob, session, PopupType.LargeCaution);
        Tell(session, Loc.GetString("wg-choir-withdrawn"));
    }

    private void OnOfferShutdown(Entity<WGChoirOfferComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Action is { } action)
            _actions.RemoveAction(ent.Owner, action);
    }

    private void OnMemberShutdown(Entity<WGChoirMemberComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (TryComp<NpcFactionMemberComponent>(ent.Owner, out var member))
            _factions.RemoveFaction((ent.Owner, member), Faction);

        // Taken out of the Choir, they can be revived again.
        if (TryComp<UnrevivableComponent>(ent.Owner, out var unrevivable) && unrevivable.ReasonMessage == UnrevivableReason)
            RemComp<UnrevivableComponent>(ent.Owner);

        if (ent.Comp.AllowRevivesBefore is { } allowRevives)
            _thresholds.SetAllowRevives(ent.Owner, allowRevives);

        var left = new WGChoirLeftEvent(ent.Owner);
        RaiseLocalEvent(ref left);
    }

    private void OnMarkExamined(Entity<WGChoirMarkComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-choir-pda-mark"), -5);
    }

    private void OnDefconGather(WGDefconGatherEvent ev)
    {
        var members = Members();
        if (members > 0)
            ev.Add(members * 2f, Loc.GetString("wg-choir-defcon-reason", ("count", members)));
    }

    /// <summary>Puts a line in one member's chat, as the Choir's own.</summary>
    public void Tell(ICommonSession session, string message)
    {
        var wrapped = Loc.GetString("wg-choir-wrap", ("message", FormattedMessage.EscapeText(message)));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, EntityUid.Invalid, false, session.Channel);
    }
}

/// <summary>Raised broadcast once somebody has joined the Choir.</summary>
[ByRefEvent]
public readonly record struct WGChoirJoinedEvent(EntityUid Mob);

/// <summary>Raised broadcast once somebody has been taken out of the Choir and is still there.</summary>
[ByRefEvent]
public readonly record struct WGChoirLeftEvent(EntityUid Mob);
