using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Dataset;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>The great church's pews. Each person the Choir bring in gets a named seat, and full pews make the world stronger.</summary>
public sealed partial class WGCathedralPewSystem : EntitySystem
{
    /// <summary>What an empty church and a full one do to the number of beadles.</summary>
    private const float GarrisonEmpty = 0.75f, GarrisonFull = 1.25f;

    private const string BodySlot = "wg-pew-body";

    private static readonly EntProtoId Sitting = "WGCathedralCongregant", Candle = "WGCathedralPewCandle";
    private static readonly ProtoId<DatasetPrototype> FirstNames = "names_first", LastNames = "names_last";
    private static readonly TimeSpan LiftTime = TimeSpan.FromSeconds(5);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;
    [Dependency] private WGCathedralOrbitSystem _orbit = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;

    /// <summary>Players who answered the song before there was a nave to seat them in.</summary>
    private readonly List<(NetUserId User, string Name, EntityUid Mob)> _waiting = new();

    /// <summary>Who last put somebody into which seat; the event that follows doesn't say.</summary>
    private (EntityUid Seat, EntityUid Sits, EntityUid? By) _put;

    /// <summary>Bodies to be taken in once nothing is being buckled any more.</summary>
    private readonly List<(EntityUid Seat, EntityUid Body)> _take = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _waiting.Clear());
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGChoirJoinedEvent>(OnJoined);
        SubscribeLocalEvent<WGChoirLeftEvent>(OnLeft);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEnd);
        SubscribeLocalEvent<WGCathedralPewComponent, ExaminedEvent>(OnPewExamined);
        SubscribeLocalEvent<WGCathedralPewComponent, StrapAttemptEvent>(OnPewStrap);
        SubscribeLocalEvent<WGCathedralPewComponent, StrappedEvent>(OnPewStrapped);
        SubscribeLocalEvent<WGPewSlateComponent, ExaminedEvent>(OnSlateExamined);
        SubscribeLocalEvent<WGSeatedComponent, ExaminedEvent>(OnSitterExamined);
        SubscribeLocalEvent<WGSeatedComponent, InteractHandEvent>(OnSitterTouched);
        SubscribeLocalEvent<WGSeatedComponent, WGPewLiftDoAfterEvent>(OnLifted);
        SubscribeLocalEvent<WGSeatedComponent, WGPewShakeDoAfterEvent>(OnShaken);
        SubscribeLocalEvent<WGSeatedComponent, EntityTerminatingEvent>(OnSitterGone);
        InitializeKept();
        InitializeHum();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var (seat, body) in _take)
        {
            if (!TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter != null || TerminatingOrDeleted(body) || !TryGet(out var nave))
                continue;

            _buckle.Unbuckle(body, null);
            TakeIn(nave.Value, (seat, pew), body);
        }

        _take.Clear();
        UpdateKept(_timing.CurTime);
    }

    /// <summary>The nave, once it stands.</summary>
    public bool TryGet([NotNullWhen(true)] out Entity<WGCathedralNaveComponent>? nave)
    {
        nave = null;
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralNaveComponent>(ground, out var comp))
            return false;

        nave = (ground.Value.Owner, comp);
        return true;
    }

    /// <summary>How full the church is, 0 to 1.</summary>
    public float Filled => TryGet(out var nave) ? nave.Value.Comp.Count / (float) Math.Max(1, nave.Value.Comp.Seats.Count) : 0f;

    /// <summary>How many seats are filled as the world is made.</summary>
    private int First => _memory.Last?.Seats ?? WGCathedralNave.AtFirst;

    /// <summary>Whose name is in the Precentor's collar, or will be in the next one's.</summary>
    public string? PrecentorName(WGCathedralNaveComponent nave)
    {
        return CompOrNull<WGPrecentorComponent>(nave.Precentor)?.Name ?? nave.Successor;
    }

    /// <summary>What a church this full does to the number of beadles.</summary>
    public float Garrison => GarrisonEmpty + (GarrisonFull - GarrisonEmpty) * Filled;

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        var land = ground.Comp;
        var nave = EnsureComp<WGCathedralNaveComponent>(ground);
        foreach (var place in WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.KeptSeat))
        {
            if (place.Entity is not { } kept)
                continue;

            EnsureComp<WGKeptSeatComponent>(kept);
            nave.Kept.Add(kept);
        }

        foreach (var place in WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Seat))
        {
            if (place.Entity is not { } seat)
                continue;

            var pew = EnsureComp<WGCathedralPewComponent>(seat);
            pew.Left = place.Tile.X < land.Origin.X;
            pew.Body = _containers.EnsureContainer<ContainerSlot>(seat, BodySlot);
            var folk = EnsureComp<WGFolkComponent>(seat);
            (folk.As, folk.Number) = (WGFolkAs.Seat, nave.Seats.Count);
            Dirty(seat, folk);
            nave.Seats.Add(seat);
        }

        foreach (var place in WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Precentor))
        {
            nave.Post = _maps.GridTileToLocal(place.Grid, Comp<MapGridComponent>(place.Grid), place.Tile);
        }

        for (var i = 0; i < First; i++)
        {
            Seat((ground, nave), WGPewKind.Old, SomeName());
        }

        nave.Successor = _memory.Last?.Precentor;

        foreach (var (user, name, mob) in _waiting)
        {
            if (Seat((ground, nave), WGPewKind.Convert, name, user) is { } seat)
                seat.Comp.Sitter!.Mob = mob;
        }

        _waiting.Clear();
        NameThem((ground, nave));
        var ev = new WGNaveReadyEvent((ground, nave));
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Those the round begins with are people who have died here before, if there are any.</summary>
    private async void NameThem(Entity<WGCathedralNaveComponent> nave)
    {
        try
        {
            // Some of those on the Wall are there twice, or were of the Choir.
            var (rows, _) = await _db.GetCathedralNamesAsync(0, First * 2, string.Empty);
            if (TerminatingOrDeleted(nave))
                return;

            var names = rows.Where(row => row.Fate != WGFate.Choir).Select(row => row.Name).Distinct().ToList();
            var precentor = CompOrNull<WGPrecentorComponent>(nave.Comp.Precentor);
            var next = 0;
            foreach (var seat in nave.Comp.Seats)
            {
                if (next >= names.Count || CompOrNull<WGCathedralPewComponent>(seat)?.Sitter is not { Kind: WGPewKind.Old } sitter)
                    continue;

                // The Precentor may already have been named after them.
                if (precentor?.Name == sitter.Name)
                    precentor.Name = names[next];
                sitter.Name = names[next++];
            }
        }
        catch (Exception e)
        {
            Log.Error($"The Wall of Names could not be read for the pews: {e}");
        }
    }

    private string SomeName()
    {
        return $"{_random.Pick(_proto.Index(FirstNames).Values)} {_random.Pick(_proto.Index(LastNames).Values)}";
    }

    /// <summary>Gives somebody a seat, any that is free. In a full church the one who has sat longest gives theirs up.</summary>
    public Entity<WGCathedralPewComponent>? Seat(Entity<WGCathedralNaveComponent> nave, WGPewKind kind, string name, NetUserId? user = null, bool played = false)
    {
        var free = nave.Comp.Seats.Where(seat => CompOrNull<WGCathedralPewComponent>(seat) is { Sitter: null }).ToList();
        EntityUid? at = free.Count > 0 ? _random.Pick(free) : null;
        at ??= nave.Comp.Seats.Where(seat => CompOrNull<WGCathedralPewComponent>(seat)?.Sitter is { Kind: WGPewKind.Old, Standing: null })
            .OrderBy(seat => Comp<WGCathedralPewComponent>(seat).Sitter!.Since).Select(seat => (EntityUid?) seat).FirstOrDefault();
        if (at is not { } found || !TryComp<WGCathedralPewComponent>(found, out var pew))
            return null;

        Hide(pew);
        pew.Sitter = new WGPewSitter { Kind = kind, Name = name, User = user, Played = played || user != null, Since = _timing.CurTime };
        Show((found, pew));
        Count(nave);
        return (found, pew);
    }

    /// <summary>Puts a body into a seat, whole. Any that is free will do if none is given.</summary>
    public bool TakeIn(Entity<WGCathedralNaveComponent> nave, Entity<WGCathedralPewComponent>? seat, EntityUid body)
    {
        var user = _minds.TryGetMind(body, out _, out var mind) ? mind.OriginalOwnerUserId ?? mind.UserId : null;
        if (seat is not { } found)
        {
            if (Seat(nave, WGPewKind.Body, Name(body), user, WasPlayer(body)) is not { } given)
                return false;

            found = given;
        }
        else
        {
            found.Comp.Sitter = new WGPewSitter { Kind = WGPewKind.Body, Name = Name(body), User = user, Played = WasPlayer(body), Since = _timing.CurTime };
            Show(found);
            Count(nave);
        }

        if (_containers.Insert(body, found.Comp.Body, force: true))
            return true;

        Clear(nave, found);
        return false;
    }

    /// <summary>Sits a dead visitor in any seat that is free. False if they aren't one of those the pews are for.</summary>
    public bool TakeIn(EntityUid body)
    {
        return IsTheirs(body) && TryGet(out var nave) && TakeIn(nave.Value, null, body);
    }

    /// <summary>Empties a seat for good. A body that is in it comes out beside whoever took it, or falls out where it is.</summary>
    public void Clear(Entity<WGCathedralNaveComponent> nave, Entity<WGCathedralPewComponent> seat, EntityCoordinates? to = null)
    {
        if (seat.Comp.Body.ContainedEntity is { } body)
            _containers.Remove(body, seat.Comp.Body, force: true, destination: to ?? Transform(seat).Coordinates);

        Hide(seat);
        seat.Comp.Sitter = null;
        Count(nave);
    }

    /// <summary>Somebody who had got up is back in their seat, if nobody else has it.</summary>
    public void Return(EntityUid seat, WGPewSitter sitter)
    {
        if (!TryGet(out var nave) || !TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter != null)
            return;

        pew.Sitter = sitter;
        Show((seat, pew));
        Count(nave.Value);
    }

    /// <summary>Whoever gets up from a seat is who sat in it, and as it is sung the seat is empty until they are back.</summary>
    public void Up(EntityUid seat, EntityUid body, WGFolkAs drawn)
    {
        var folk = EnsureComp<WGFolkComponent>(body);
        folk.As = drawn;
        Number(seat, (body, folk));
        Away(seat, true);
    }

    /// <summary>Whether whoever belongs in a seat is missing from it as it is sung.</summary>
    public void Away(EntityUid seat, bool away)
    {
        if (!TryComp<WGFolkComponent>(seat, out var folk) || folk.Away == away)
            return;

        folk.Away = away;
        Dirty(seat, folk);
    }

    private void Number(EntityUid seat, Entity<WGFolkComponent> body)
    {
        body.Comp.Number = CompOrNull<WGFolkComponent>(seat)?.Number ?? -1;
        Dirty(body);
    }

    /// <summary>Has whoever has a seat be seen in it.</summary>
    public void Show(Entity<WGCathedralPewComponent> seat)
    {
        if (seat.Comp.Shown != null || seat.Comp.Sitter is not { Standing: null, Down: false } sitter)
            return;

        var xform = Transform(seat);
        var shown = SpawnAttachedTo(sitter.Kind == WGPewKind.Convert ? Candle : Sitting, xform.Coordinates, rotation: xform.LocalRotation);
        EnsureComp<WGSeatedComponent>(shown).Seat = seat;
        Away(seat, false);
        if (TryComp<WGFolkComponent>(shown, out var folk))
            Number(seat, (shown, folk));
        // The Precentor wakes those it may, and nobody else does.
        if (TryComp<WGCathedralCongregantComponent>(shown, out var congregant))
            congregant.Rises.Clear();
        seat.Comp.Shown = shown;
    }

    /// <summary>Has nobody be seen in a seat.</summary>
    public void Hide(WGCathedralPewComponent pew)
    {
        if (pew.Shown is not { } shown)
            return;

        pew.Shown = null;
        QueueDel(shown);
    }

    /// <summary>Counts the seats, and tells whatever goes by them.</summary>
    public void Count(Entity<WGCathedralNaveComponent> nave)
    {
        nave.Comp.Count = nave.Comp.Seats.Count(seat => CompOrNull<WGCathedralPewComponent>(seat)?.Sitter is { Down: false });
        _orbit.SetLamps(nave.Comp.Count / 2);
        var filled = Filled;
        var layers = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (layers.MoveNext(out var uid, out var layer))
        {
            if (layer.Filled.Equals(filled))
                continue;

            layer.Filled = filled;
            Dirty(uid, layer);
        }
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (!TryGet(out var nave))
            return;

        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling)
            return;

        // Whoever was killed in their seat is in it again, and whoever was left lying on the world is carried in.
        foreach (var seat in nave.Value.Comp.Seats)
        {
            if (!TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter is not { } sitter)
                continue;

            sitter.Down = false;
            Show((seat, pew));
        }

        var left = new List<EntityUid>();
        var bodies = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent>();
        while (bodies.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (_mobs.IsDead(uid, state) && HasComp<WGCathedralLayerComponent>(xform.MapUid) && _world.IsAshore(xform) && IsTheirs(uid)
                && !_containers.IsEntityInContainer(uid))
                left.Add(uid);
        }

        foreach (var body in left)
        {
            TakeIn(nave.Value, null, body);
        }

        Count(nave.Value);
    }

    /// <summary>Whether a player is or was in a body.</summary>
    public bool WasPlayer(EntityUid body)
    {
        return HasComp<ActorComponent>(body) || HasComp<PlayerJobComponent>(body) || HasComp<WGCathedralVisitorComponent>(body)
               || CompOrNull<MindContainerComponent>(body)?.HasMind == true;
    }

    /// <summary>Whether somebody is one of those the pews are for: not one of the Shard's own, and not one of the Choir, who get up again.</summary>
    private bool IsTheirs(EntityUid body)
    {
        return WasPlayer(body) && HasComp<HumanoidAppearanceComponent>(body) && !HasComp<WGPilgrimComponent>(body) && !HasComp<WGChoirMemberComponent>(body);
    }

    private void OnJoined(ref WGChoirJoinedEvent args)
    {
        if (!TryComp<ActorComponent>(args.Mob, out var actor))
            return;

        var user = actor.PlayerSession.UserId;
        if (!TryGet(out var nave))
        {
            if (!_waiting.Exists(one => one.User == user))
                _waiting.Add((user, WasCalled(args.Mob), args.Mob));
            return;
        }

        if ((SeatOf(nave.Value, user) ?? Seat(nave.Value, WGPewKind.Convert, WasCalled(args.Mob), user)) is { } seat)
            seat.Comp.Sitter!.Mob = args.Mob;
    }

    /// <summary>What goes on somebody's plate: the name they lived under, if they have another now.</summary>
    private string WasCalled(EntityUid mob) => CompOrNull<WGCathedralReturnedComponent>(mob)?.Was ?? Name(mob);

    private void OnLeft(ref WGChoirLeftEvent args)
    {
        // By the body: whoever lived in it may be a ghost by now.
        var mob = args.Mob;
        _waiting.RemoveAll(one => one.Mob == mob);
        if (!TryGet(out var nave))
            return;

        foreach (var seat in nave.Value.Comp.Seats)
        {
            if (!TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter is not { Kind: WGPewKind.Convert } sitter || sitter.Mob != mob)
                continue;

            Clear(nave.Value, (seat, pew));
            return;
        }
    }

    /// <summary>The seat of a player who has answered the song.</summary>
    private Entity<WGCathedralPewComponent>? SeatOf(Entity<WGCathedralNaveComponent> nave, NetUserId user)
    {
        foreach (var seat in nave.Comp.Seats)
        {
            if (TryComp<WGCathedralPewComponent>(seat, out var pew) && pew.Sitter is { Kind: WGPewKind.Convert } sitter && sitter.User == user)
                return (seat, pew);
        }

        return null;
    }

    private void OnRoundEnd(RoundEndTextAppendEvent args)
    {
        if (!TryGet(out var nave))
            return;

        var players = nave.Value.Comp.Seats.Select(seat => CompOrNull<WGCathedralPewComponent>(seat)?.Sitter)
            .Where(sitter => sitter is { User: not null }).Select(sitter => sitter!.Name).Distinct().ToList();
        // A round it never rose in doesn't hear of it, unless one of the players sits there.
        if (players.Count == 0 && (!_world.TryGetWorld(out var world) || world.Value.Comp.Rises == 0))
            return;

        args.AddLine(Loc.GetString("wg-cathedral-pews-round-end", ("count", nave.Value.Comp.Count), ("seats", nave.Value.Comp.Seats.Count)));
        if (players.Count > 0)
            args.AddLine(Loc.GetString("wg-cathedral-pews-round-end-names", ("names", string.Join(", ", players.Select(FormattedMessage.EscapeText)))));
    }

    private void OnPewExamined(Entity<WGCathedralPewComponent> ent, ref ExaminedEvent args)
    {
        Read(ent.Comp, args);
    }

    private void OnSlateExamined(Entity<WGPewSlateComponent> ent, ref ExaminedEvent args)
    {
        if (TryGet(out var nave))
            args.PushMarkup(Loc.GetString("wg-cathedral-pew-slate", ("count", nave.Value.Comp.Count), ("seats", nave.Value.Comp.Seats.Count)));
    }

    private void OnSitterExamined(Entity<WGSeatedComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<WGCathedralPewComponent>(ent.Comp.Seat, out var pew))
            return;

        Read(pew, args);
        if (pew.Sitter is { Kind: WGPewKind.Taken })
            args.PushText(Loc.GetString("wg-cathedral-pew-taken"));
    }

    private void Read(WGCathedralPewComponent pew, ExaminedEvent args)
    {
        args.PushMarkup(pew.Sitter is { } sitter
            ? Loc.GetString(sitter.Kind == WGPewKind.Convert ? "wg-cathedral-pew-plate-convert" : "wg-cathedral-pew-plate", ("name", FormattedMessage.EscapeText(sitter.Name)))
            : Loc.GetString("wg-cathedral-pew-plate-blank"));
    }

    private void OnPewStrap(Entity<WGCathedralPewComponent> ent, ref StrapAttemptEvent args)
    {
        if (ent.Comp.Sitter != null)
        {
            args.Cancelled = true;
            return;
        }

        _put = (ent, args.Buckle, args.User);
    }

    /// <summary>One of the Choir sets a body down in a pew, and there it stays.</summary>
    private void OnPewStrapped(Entity<WGCathedralPewComponent> ent, ref StrappedEvent args)
    {
        if (_put is { By: { } by } put && put.Seat == ent.Owner && put.Sits == args.Buckle.Owner && by != args.Buckle.Owner
            && _world.IsChoir(by) && _mobs.IsDead(args.Buckle) && IsTheirs(args.Buckle))
            _take.Add((ent, args.Buckle));
    }

    private void OnSitterTouched(Entity<WGSeatedComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !TryComp<WGCathedralPewComponent>(ent.Comp.Seat, out var pew) || pew.Sitter is not { } sitter)
            return;

        args.Handled = true;
        if (sitter.Kind == WGPewKind.Body)
        {
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, LiftTime, new WGPewLiftDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            });
            return;
        }

        // They don't wake for one of the Choir.
        if (sitter.Kind == WGPewKind.Taken && !_world.Belongs(args.User))
        {
            Shake(ent, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString(sitter.Kind == WGPewKind.Convert ? "wg-cathedral-pew-candle" : "wg-cathedral-pew-asleep"), ent, args.User);
    }

    private void OnLifted(Entity<WGSeatedComponent> ent, ref WGPewLiftDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryGet(out var nave) || !TryComp<WGCathedralPewComponent>(ent.Comp.Seat, out var pew)
            || pew.Sitter?.Kind != WGPewKind.Body)
            return;

        args.Handled = true;
        Clear(nave.Value, (ent.Comp.Seat, pew), Transform(args.User).Coordinates);
    }

    /// <summary>Somebody was killed where they sat. That empties the seat only until the world is under.</summary>
    private void OnSitterGone(Entity<WGSeatedComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp<WGCathedralPewComponent>(ent.Comp.Seat, out var pew) || pew.Shown != ent.Owner || pew.Sitter is not { } sitter
            || TerminatingOrDeleted(ent.Comp.Seat) || !TryGet(out var nave))
            return;

        pew.Shown = null;
        if (sitter.Kind == WGPewKind.Body)
        {
            Clear(nave.Value, (ent.Comp.Seat, pew));
            return;
        }

        sitter.Down = true;
        Count(nave.Value);
    }
}
