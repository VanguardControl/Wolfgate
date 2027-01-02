using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Content.Server._Impstation.Thaven;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._DV.CCVars;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceThaven.OathStone;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceThaven.OathStone;

/// <summary>
/// A promise a Thaven carves into a rock. Once someone else has set their mark beside it, it is one of the carver's Moods
/// until either of the two declares it kept or broken. The stone names both as they looked at the time.
/// </summary>
public sealed partial class WGOathStoneSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private ThavenMoodsSystem _moods = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGThavenBodySystem _body = default!;

    private static readonly ProtoId<TagPrototype> RockTag = "RockMaterial";

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/file-signature.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOathCarverComponent, GetVerbsEvent<InnateVerb>>(OnGetCarveVerb);
        SubscribeLocalEvent<WGOathCarverComponent, WGCarveOathDoAfterEvent>(OnCarved);
        SubscribeLocalEvent<WGOathCarverComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGOathStoneComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGOathStoneComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOathStoneComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGOathStoneComponent, GetVerbsEvent<UtilityVerb>>(OnGetOfferVerb);
        SubscribeLocalEvent<WGOathStoneComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOathStoneComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<ThavenMoodsBoundComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<MobStateComponent, CryosleepEnterEvent>(OnCryosleep);
        SubscribeLocalEvent<WGOathLiftedEvent>(OnLifted);
    }

    #region Carving

    private void OnGetCarveVerb(Entity<WGOathCarverComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_tags.HasTag(args.Target, RockTag))
            return;

        var rock = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-thaven-oath-verb-carve"),
            Message = Loc.GetString("wg-thaven-oath-verb-carve-message"),
            Icon = Icon,
            Act = () => AskWords(ent, rock),
        });
    }

    /// <summary>Asks the carver's player what they promise.</summary>
    private void AskWords(Entity<WGOathCarverComponent> ent, EntityUid rock)
    {
        if (!TryComp<ActorComponent>(ent, out var actor) || !CanCarve(ent, rock))
            return;

        var uid = ent.Owner;
        var session = actor.PlayerSession;
        _dialog.OpenDialog(session, Loc.GetString("wg-thaven-oath-dialog-title"),
            Loc.GetString("wg-thaven-oath-dialog-prompt", ("max", ent.Comp.MaxLength)),
            (LongString words) =>
            {
                if (session.AttachedEntity == uid && TryComp<WGOathCarverComponent>(uid, out var carver))
                    TryCarve((uid, carver), rock, words);
            });
    }

    /// <summary>Begins to carve a promise into the rock in hand, or says why not.</summary>
    public bool TryCarve(Entity<WGOathCarverComponent> ent, EntityUid rock, string promise)
    {
        if (!CanCarve(ent, rock) || Clean(ent, promise) is not { Length: > 0 } words)
            return false;

        if (words.Length > ent.Comp.MaxLength)
        {
            _body.Tell(ent, "wg-thaven-oath-too-long", ("max", ent.Comp.MaxLength));
            return false;
        }

        // What stops someone writing on paper stops them here too.
        var attempt = new PaperWriteAttemptEvent(rock);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.FailReason != null)
                _body.Tell(ent, attempt.FailReason);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.CarveTime, new WGCarveOathDoAfterEvent(), ent, used: rock)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                BreakOnHandChange = false,
            }))
            return false;

        ent.Comp.Words = words;
        return true;
    }

    private void OnCarved(Entity<WGOathCarverComponent> ent, ref WGCarveOathDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Words is not { } words || args.Used is not { } rock)
            return;

        args.Handled = true;
        ent.Comp.Words = null;
        if (!CanCarve(ent, rock))
            return;

        Del(rock);
        var stone = SpawnNextToOrDrop(ent.Comp.Stone, ent);
        var comp = EnsureComp<WGOathStoneComponent>(stone);
        comp.Words = words;
        comp.Carver = Identity.Name(ent, EntityManager);
        comp.CarverPerson = _body.PersonOf(ent);
        _hands.PickupOrDrop(ent, stone);
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(ent):player} has carved on {ToPrettyString(stone):entity} the following text: {words}");
        _body.Tell(ent, "wg-thaven-oath-carved");
    }

    private bool CanCarve(Entity<WGOathCarverComponent> ent, EntityUid rock)
    {
        if (!_body.CanAct(ent) || !HasRoom(ent))
            return false;

        if (!TerminatingOrDeleted(rock) && _tags.HasTag(rock, RockTag) && _hands.IsHolding(ent.Owner, rock))
            return true;

        _body.Tell(ent, "wg-thaven-oath-no-rock");
        return false;
    }

    /// <summary>Whether the carver may take on another oath. Tells them if not.</summary>
    private bool HasRoom(Entity<WGOathCarverComponent> ent)
    {
        if (_moods.GetMoods(ent.Owner, ThavenMoodSource.Oath).Count < ent.Comp.MaxOaths)
            return true;

        _body.Tell(ent, "wg-thaven-oath-too-many");
        return false;
    }

    /// <summary>One plain line, after what changes any writing had its say.</summary>
    private string Clean(EntityUid writer, string promise)
    {
        var words = FormattedMessage.RemoveMarkupPermissive(promise).ReplaceLineEndings(" ").Trim();
        return WGWrittenTextEvent.Apply(EntityManager, writer, words).Trim();
    }

    #endregion

    #region The other mark

    private void OnAfterInteract(Entity<WGOathStoneComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target)
            || ent.Comp.State != WGOathState.Carved || !TryComp<WGOathCarverComponent>(args.User, out var carver))
            return;

        args.Handled = true;
        TryOffer(ent, (args.User, carver), target);
    }

    private void OnGetOfferVerb(Entity<WGOathStoneComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !HasComp<MobStateComponent>(args.Target) || args.Target == args.User
            || ent.Comp.State != WGOathState.Carved || !TryComp<WGOathCarverComponent>(args.User, out var carver))
            return;

        var (user, target) = (args.User, args.Target);
        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("wg-thaven-oath-verb-offer"),
            Message = Loc.GetString("wg-thaven-oath-verb-offer-message"),
            Icon = Icon,
            Act = () => TryOffer(ent, (user, carver), target),
        });
    }

    /// <summary>Holds the stone out to someone and asks for their mark. They are told what it says first.</summary>
    public bool TryOffer(Entity<WGOathStoneComponent> stone, Entity<WGOathCarverComponent> carver, EntityUid target)
    {
        if (target == carver.Owner || !_body.CanAct(carver))
            return false;

        if (!CanMark(stone, carver, target, out var refusal))
        {
            _body.Tell(carver, refusal, ("person", Identity.Entity(target, EntityManager)));
            return false;
        }

        if (!_ask.TryAsk(carver, target, carver.Comp.Alert, carver.Comp.AskTime))
        {
            _body.Tell(carver, "wg-thaven-oath-asked", ("person", Identity.Entity(target, EntityManager)));
            return false;
        }

        carver.Comp.Offers[target] = stone;
        _body.Tell(carver, "wg-thaven-oath-offered", ("person", Identity.Entity(target, EntityManager)));
        _popup.PopupEntity(Loc.GetString("wg-thaven-oath-offer", ("carver", Identity.Entity(carver, EntityManager))), carver, target, PopupType.Medium);
        if (TryComp<ActorComponent>(target, out var actor))
        {
            var message = Loc.GetString("wg-thaven-oath-offer-words", ("carver", Identity.Name(carver, EntityManager)), ("words", stone.Comp.Words));
            var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", FormattedMessage.EscapeText(message)));
            _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, EntityUid.Invalid, false, actor.PlayerSession.Channel);
        }

        return true;
    }

    private void OnAccepted(Entity<WGOathCarverComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert || !ent.Comp.Offers.Remove(args.Asked, out var uid))
            return;

        if (!TryComp<WGOathStoneComponent>(uid, out var comp) || !CanMark((uid, comp), ent, args.Asked, out _))
        {
            _body.Tell(args.Asked, "wg-thaven-oath-missed");
            _body.Tell(ent, "wg-thaven-oath-missed");
            return;
        }

        Swear((uid, comp), ent, args.Asked);
    }

    private bool CanMark(Entity<WGOathStoneComponent> stone, Entity<WGOathCarverComponent> carver, EntityUid target,
        [NotNullWhen(false)] out string? refusal)
    {
        refusal = null;
        if (TerminatingOrDeleted(stone.Owner) || stone.Comp.State != WGOathState.Carved || stone.Comp.CarverPerson != _body.PersonOf(carver))
            refusal = "wg-thaven-oath-not-yours";
        else if (!_hands.IsHolding(carver.Owner, stone.Owner))
            refusal = "wg-thaven-oath-not-held";
        else if (!_mobState.IsAlive(carver) || !_mobState.IsAlive(target)
                 || !_interaction.InRangeUnobstructed(carver.Owner, target, carver.Comp.Range))
            refusal = "wg-thaven-oath-far";
        else if (_moods.GetMoods(carver.Owner, ThavenMoodSource.Oath).Count >= carver.Comp.MaxOaths)
            refusal = "wg-thaven-oath-too-many";

        return refusal == null;
    }

    private void Swear(Entity<WGOathStoneComponent> stone, Entity<WGOathCarverComponent> carver, EntityUid marker)
    {
        stone.Comp.State = WGOathState.Sworn;
        stone.Comp.Marker = Identity.Name(marker, EntityManager);
        stone.Comp.MarkerPerson = _body.PersonOf(marker);
        UpdateLook(stone);

        if (TryComp<ThavenMoodsBoundComponent>(carver, out var moods))
        {
            var oath = MakeMood(stone);
            _moods.AddMood(carver, oath, moods);
            stone.Comp.MoodId = oath.Id;
        }

        _popup.PopupEntity(Loc.GetString("wg-thaven-oath-sworn", ("carver", Identity.Entity(carver, EntityManager)),
            ("marker", Identity.Entity(marker, EntityManager))), carver, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(marker):actor} set their mark on {ToPrettyString(stone):entity} of {ToPrettyString(carver):target}: {stone.Comp.Words}");
    }

    /// <summary>The Mood an oath is. It has the number the stone knows it by, or none yet.</summary>
    private static ThavenMood MakeMood(WGOathStoneComponent stone)
    {
        return new ThavenMood
        {
            Id = stone.MoodId,
            Source = ThavenMoodSource.Oath,
            MoodName = "wg-thaven-mood-oath-name",
            MoodDesc = "wg-thaven-mood-oath-desc",
            MoodVars = new Dictionary<string, string>
            {
                ["person"] = FormattedMessage.EscapeText(stone.Marker),
                ["words"] = FormattedMessage.EscapeText(stone.Words),
            },
        };
    }

    #endregion

    #region Reading and settling

    private void OnStartup(Entity<WGOathStoneComponent> ent, ref ComponentStartup args)
    {
        UpdateLook(ent);
    }

    private void UpdateLook(Entity<WGOathStoneComponent> ent)
    {
        _appearance.SetData(ent, WGOathStoneVisuals.State, ent.Comp.State);
    }

    private void OnExamined(Entity<WGOathStoneComponent> ent, ref ExaminedEvent args)
    {
        var comp = ent.Comp;
        if (!args.IsInDetailsRange || comp.Words.Length == 0)
            return;

        using (args.PushGroup(nameof(WGOathStoneComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-thaven-oath-examine-words", ("carver", FormattedMessage.EscapeText(comp.Carver)),
                ("words", FormattedMessage.EscapeText(comp.Words))), 3);
            args.PushMarkup(comp.State == WGOathState.Carved
                ? Loc.GetString("wg-thaven-oath-examine-unmarked")
                : Loc.GetString("wg-thaven-oath-examine-marked", ("marker", FormattedMessage.EscapeText(comp.Marker))), 2);
            if (comp.State is WGOathState.Kept or WGOathState.Broken)
            {
                args.PushMarkup(Loc.GetString(comp.State == WGOathState.Kept ? "wg-thaven-oath-examine-kept" : "wg-thaven-oath-examine-broken",
                    ("person", FormattedMessage.EscapeText(comp.SettledByCarver ? comp.Carver : comp.Marker)), ("when", comp.Settled)), 1);
            }
        }
    }

    private void OnGetVerbs(Entity<WGOathStoneComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.State != WGOathState.Sworn || !IsParty(ent, args.User))
            return;

        var user = args.User;
        foreach (var kept in new[] { true, false })
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(kept ? "wg-thaven-oath-verb-kept" : "wg-thaven-oath-verb-broken"),
                Message = Loc.GetString("wg-thaven-oath-verb-settle-message"),
                Icon = Icon,
                ConfirmationPopup = true,
                Act = () => TrySettle(ent, user, kept),
            });
        }
    }

    private bool IsParty(Entity<WGOathStoneComponent> ent, EntityUid user)
    {
        var person = _body.PersonOf(user);
        return person == ent.Comp.CarverPerson || person == ent.Comp.MarkerPerson;
    }

    /// <summary>Either of the two declares the oath kept or broken. It stops being a Mood, and the stone says which and when.</summary>
    public bool TrySettle(Entity<WGOathStoneComponent> ent, EntityUid user, bool kept)
    {
        if (TerminatingOrDeleted(ent.Owner) || ent.Comp.State != WGOathState.Sworn || !IsParty(ent, user) || !_body.CanAct(user)
            || !_interaction.InRangeUnobstructed(user, ent.Owner))
            return false;

        ent.Comp.State = kept ? WGOathState.Kept : WGOathState.Broken;
        ent.Comp.SettledByCarver = _body.PersonOf(user) == ent.Comp.CarverPerson;
        ent.Comp.Settled = Loc.GetString("wg-thaven-oath-when", ("time", _ticker.RoundDuration().ToString(@"hh\:mm")),
            ("day", DateTime.Today.AddYears(_cfg.GetCVar(DCCVars.YearOffset)).ToString("d MMMM yyyy", CultureInfo.InvariantCulture)));
        UpdateLook(ent);
        EndMood(ent);

        _popup.PopupEntity(Loc.GetString(kept ? "wg-thaven-oath-kept" : "wg-thaven-oath-broken", ("user", Identity.Entity(user, EntityManager))),
            user, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user):actor} declared {ToPrettyString(ent):entity} {(kept ? "kept" : "broken")}: {ent.Comp.Words}");
        return true;
    }

    /// <summary>A smashed or lost stone takes the oath with it, or nobody could ever settle it.</summary>
    private void OnTerminating(Entity<WGOathStoneComponent> ent, ref EntityTerminatingEvent args)
    {
        EndMood(ent);
    }

    /// <summary>Takes the oath off whoever has it as a Mood. A clone has the same one as the body it came from.</summary>
    private void EndMood(Entity<WGOathStoneComponent> ent)
    {
        var id = ent.Comp.MoodId;
        ent.Comp.MoodId = 0;
        if (id == 0)
            return;

        var query = AllEntityQuery<ThavenMoodsBoundComponent>();
        while (query.MoveNext(out var uid, out var moods))
        {
            if (!TerminatingOrDeleted(uid))
                _moods.RemoveMood((uid, moods), id);
        }
    }

    /// <summary>
    /// A clone is made from an old scan, so it can wake with an oath that was settled since, or without one sworn since. It gets
    /// exactly those whose stones still hold.
    /// </summary>
    private void OnMindAdded(Entity<ThavenMoodsBoundComponent> ent, ref MindAddedMessage args)
    {
        var held = _moods.GetMoods(ent.AsNullable(), ThavenMoodSource.Oath).Select(oath => oath.Id).ToHashSet();
        var sworn = new HashSet<int>();
        var query = AllEntityQuery<WGOathStoneComponent>();
        while (query.MoveNext(out _, out var stone))
        {
            if (stone.State != WGOathState.Sworn || stone.MoodId == 0 || stone.CarverPerson != args.Mind.Owner)
                continue;

            sworn.Add(stone.MoodId);
            if (!held.Contains(stone.MoodId))
                _moods.AddMood(ent, MakeMood(stone), ent.Comp, false);
        }

        foreach (var id in held.Where(id => !sworn.Contains(id)))
        {
            _moods.RemoveMood(ent.AsNullable(), id, false);
        }
    }

    /// <summary>
    /// A stone that goes into cryosleep with someone is out of the other's reach for good, so the oath ends as if the stone
    /// had been stored away.
    /// </summary>
    private void OnCryosleep(Entity<MobStateComponent> ent, ref CryosleepEnterEvent args)
    {
        var query = AllEntityQuery<WGOathStoneComponent>();
        while (query.MoveNext(out var uid, out var stone))
        {
            if (stone.State != WGOathState.Sworn || !_transform.ContainsEntity(ent, uid))
                continue;

            EndMood((uid, stone));
            stone.CarverPerson = null;
            stone.MarkerPerson = null;
        }
    }

    /// <summary>Staff took the oath off the carver. The stone can still be settled, and no new body gets the Mood back.</summary>
    private void OnLifted(ref WGOathLiftedEvent args)
    {
        var query = AllEntityQuery<WGOathStoneComponent>();
        while (query.MoveNext(out _, out var stone))
        {
            if (stone.MoodId == args.MoodId)
                stone.MoodId = 0;
        }
    }

    #endregion
}
