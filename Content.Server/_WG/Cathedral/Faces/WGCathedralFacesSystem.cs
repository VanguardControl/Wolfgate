using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server.Chat.Systems;
using Content.Server.DoAfter;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Cathedral.Faces;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.RoundSetup;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Faces;

/// <summary>Counts what each visitor does to the Shard, and hangs the worst three's portraits in every chapel as it tolls.</summary>
public sealed partial class WGCathedralFacesSystem : EntitySystem
{
    /// <summary>Tiles from a portrait within which whoever is on it is known, and from a chapel that is broken in which it is somebody's doing.</summary>
    private const float Knows = 60f, Doing = 24f;

    private static readonly EntProtoId Hung = "WGCathedralPortrait";
    private static readonly ProtoId<TagPrototype> Wall = "Wall";
    private static readonly TimeSpan TakesDown = TimeSpan.FromSeconds(3);

    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGRelicSystem _relics = default!;
    [Dependency] private WGWrongStationSystem _station = default!;

    private readonly List<WGFace> _faces = new();

    /// <summary>Those whose portraits hang now, the worst first.</summary>
    private readonly List<WGFace> _known = new();

    /// <summary>Names that one of the Shard's people has heard this round.</summary>
    private readonly HashSet<string> _heard = new();

    private readonly HashSet<Entity<WGPilgrimComponent>> _near = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGPrisonersFreedEvent>(OnFreed);
        SubscribeLocalEvent<WGPrecentorFellEvent>(OnPrecentorFell);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGPortraitComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPortraitComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGPortraitComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGPortraitComponent, WGTakePortraitDoAfterEvent>(OnTaken);
        SubscribeLocalEvent<WGPortraitComponent, AfterInteractEvent>(OnHang);
        SubscribeLocalEvent<WGPortraitComponent, EntityTerminatingEvent>(OnGone);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _faces.Clear();
        _known.Clear();
        _heard.Clear();
    }

    /// <summary>Forgets everybody, and takes their portraits down.</summary>
    public void Forget()
    {
        _faces.Clear();
        _known.Clear();
        _heard.Clear();
        Hang();
    }

    /// <summary>The names of those the Shard would know at its next rise, the worst first.</summary>
    public List<string> Worst()
    {
        var worst = WGFaceTally.Worst(_faces.Select(face => (face.Name, face.Points)));
        worst.AddRange(_known.Select(face => face.Name).Where(name => !worst.Contains(name)));
        return worst.GetRange(0, Math.Min(WGFaceTally.Most, worst.Count));
    }

    /// <summary>The least suspicion a visitor starts with near a portrait of them.</summary>
    public float Least(EntityUid mob, Vector2 at)
    {
        if (_known.Count == 0)
            return 0f;

        if (Known(mob) is not { Masked: false } face)
            return 0f;

        var portraits = EntityQueryEnumerator<WGPortraitComponent, TransformComponent>();
        while (portraits.MoveNext(out _, out var portrait, out var xform))
        {
            if (portrait.Hangs && portrait.Face == face && HasComp<WGCathedralLandComponent>(xform.MapUid) && (_transform.GetWorldPosition(xform) - at).Length() <= Knows)
                return WGSuspicion.Face;
        }

        return 0f;
    }

    /// <summary>Whether somebody's portrait hangs on the Shard now.</summary>
    public bool IsKnown(EntityUid mob) => Known(mob) != null;

    /// <summary>What the Shard's people call somebody whose face they know. Null if they never heard it.</summary>
    public string? Called(EntityUid mob)
    {
        return Known(mob) is { Masked: false } face && IsHeard(face) ? face.Name : null;
    }

    private bool IsHeard(WGFace face) => face.Named || _heard.Contains(face.Name);

    /// <summary>A player speaks near one of the Shard's people, who hears what they are called, and whom else they call by name.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        var speaker = args.Source;
        if (!HasComp<ActorComponent>(speaker) || !args.IsVoiced() || !_world.OnWorld(Transform(speaker).MapUid))
            return;

        var quiet = args.IsWhisper || args.Channel != null;
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(speaker).Coordinates, quiet ? ChatSystem.WhisperClearRange : ChatSystem.VoiceRange, _near);
        if (!_near.Any(one => one.Owner != speaker && _mobs.IsAlive(one)))
            return;

        var said = _words.Meant(args);
        foreach (var (_, mob) in _world.Visitors())
        {
            var name = Name(mob);
            if (mob == speaker || WGCathedralNewsSystem.Names(said, name))
                _heard.Add(name);
        }
    }

    private WGFace? Known(EntityUid mob)
    {
        if (!TryComp<ActorComponent>(mob, out var actor) || _station.IsNameless(mob))
            return null;

        var name = Name(mob);
        return _known.Find(face => face.Name == name && (face.User == null || face.User == actor.PlayerSession.UserId));
    }

    /// <summary>Something has been done to the Shard, and by whom. One of the Choir is never held to it.</summary>
    public void Count(EntityUid? who, float points)
    {
        if (who is not { } mob || TerminatingOrDeleted(mob) || !TryComp<ActorComponent>(mob, out var actor) || _world.Belongs(mob) || _station.IsNameless(mob))
            return;

        var user = actor.PlayerSession.UserId;
        var name = Name(mob);
        var face = _faces.Find(one => one.Name == name && (one.User == null || one.User == user));
        if (face == null)
        {
            face = new WGFace { Name = name };
            _faces.Add(face);
        }

        face.User = user;
        face.Look ??= Look(actor.PlayerSession, name);
        face.Masked = IsMasked(mob);
        face.Points += points;
    }

    /// <summary>How somebody looks, as their player made them. Null for one without a player or a character.</summary>
    public WGCrewPortrait? LookOf(EntityUid mob)
    {
        return TryComp<ActorComponent>(mob, out var actor) ? Look(actor.PlayerSession, Name(mob)) : null;
    }

    /// <summary>How the character somebody plays looks, as they made them.</summary>
    private WGCrewPortrait? Look(ICommonSession session, string name)
    {
        var profile = _preferences.GetPreferencesOrNull(session.UserId)?.Characters.Values.OfType<HumanoidCharacterProfile>().FirstOrDefault(one => one.Name == name);
        // The picture says no name of itself: whoever looks at it is told that, if it is known.
        return profile == null ? null : new WGCrewPortrait(string.Empty, profile.Species.Id, profile.Sex, profile.Appearance.Clone(), profile.BodyRig);
    }

    /// <summary>Whether nobody could tell who somebody is by looking at their face.</summary>
    private bool IsMasked(EntityUid mob)
    {
        var worn = _inventory.GetSlotEnumerator(mob, SlotFlags.HEAD | SlotFlags.MASK | SlotFlags.EYES);
        var covered = IdentityBlockerCoverage.NONE;
        while (worn.NextItem(out var item))
        {
            if (TryComp<IdentityBlockerComponent>(item, out var blocker) && blocker.Enabled)
                covered |= blocker.Coverage;
        }

        return (covered & IdentityBlockerCoverage.FULL) == IdentityBlockerCoverage.FULL;
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || !HasComp<WGPilgrimComponent>(args.Target) && !HasComp<WGHoundComponent>(args.Target))
            return;

        var fighter = CompOrNull<WGWatcherComponent>(args.Target)?.Beadle == true || HasComp<WGRisenComponent>(args.Target);
        foreach (var one in _blows.Answers(args))
        {
            Count(one, fighter ? WGFaceTally.Fighter : WGFaceTally.Pilgrim);
        }
    }

    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.From != WGChapelState.Broken && args.Chapel.State == WGChapelState.Broken)
            CountAt(args.Chapel, WGFaceTally.Chapel, null);
    }

    private void OnFreed(ref WGPrisonersFreedEvent args)
    {
        CountAt(args.Chapel, WGFaceTally.Freed * args.Freed.Count, args.Freed);
    }

    /// <summary>Holds something against everybody who is at a chapel, but for some.</summary>
    private void CountAt(WGCathedralChapel chapel, float points, List<EntityUid>? but)
    {
        var centre = _transform.ToMapCoordinates(chapel.Centre);
        foreach (var (_, mob, outside) in _world.Present().ToList())
        {
            var at = _transform.GetMapCoordinates(outside);
            if (but?.Contains(mob) != true && at.MapId == centre.MapId && (at.Position - centre.Position).Length() <= Doing)
                Count(mob, points);
        }
    }

    private void OnPrecentorFell(ref WGPrecentorFellEvent args)
    {
        // Whoever hummed it to its end did what they were asked to.
        if (args.Hummed || !TryComp<WGCathedralLayerComponent>(args.Ground, out var layer))
            return;

        foreach (var (_, mob, outside) in _world.Present().ToList())
        {
            if (Transform(outside).MapUid == args.Ground && WGCathedralNave.Contains(_transform.GetWorldPosition(outside) - layer.Centre))
                Count(mob, WGFaceTally.Precentor);
        }
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Tolling)
            Settle(args.World.Comp.Feast is { } feast && _proto.TryIndex(feast, out var kept) && kept.AllFaces);
    }

    /// <summary>Chooses whose portraits hang this time, and hangs them.</summary>
    public void Settle(bool everyone = false)
    {
        _known.Clear();
        var most = everyone ? WGFaceTally.Walls : WGFaceTally.Most;

        // Whoever's name is on the page that was torn out: a world that can't put it on its Wall wants to know whose it is.
        foreach (var name in _relics.Pages())
        {
            var face = _faces.Find(one => string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Meet(name, false);
            if (face != null)
                face.Named = true;
            Add(face);
        }

        // Before anybody has done anything, those of the last round, if they are about.
        if (_memory.Last is { } last && _faces.Count == 0)
        {
            foreach (var name in last.Faces)
            {
                Add(Meet(name, true));
            }
        }

        foreach (var face in WGFaceTally.Worst(_faces.Select(face => (face, face.Points)), most, everyone ? 0.1f : WGFaceTally.Known))
        {
            Add(face);
        }

        // On the evening of names everyone is called by their own.
        foreach (var face in _known)
        {
            face.Named |= everyone;
        }

        foreach (var face in _faces)
        {
            face.Points *= WGFaceTally.Keeps;
        }

        Hang();
        if (_known.Count > 0)
            Log.Info($"The Shard knows {string.Join(", ", _known.Select(face => face.Name))} by sight.");

        void Add(WGFace? face)
        {
            if (face != null && _known.Count < most && !_known.Contains(face) && !IsChoir(face))
                _known.Add(face);
        }
    }

    /// <summary>Somebody the Shard has only heard the name of; null if there is nobody of that name and they have to be there.</summary>
    private WGFace? Meet(string name, bool anyway)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && string.Equals(Name(mob), name, StringComparison.OrdinalIgnoreCase))
                return new WGFace { Name = Name(mob), User = session.UserId, Look = Look(session, Name(mob)), Named = true };
        }

        return anyway ? new WGFace { Name = name, Named = true } : null;
    }

    private bool IsChoir(WGFace face)
    {
        return face.User is { } user && _players.TryGetSessionById(user, out var session) && session.AttachedEntity is { } mob && Name(mob) == face.Name && _world.Belongs(mob);
    }

    /// <summary>Takes down whatever hangs on the Shard, and hangs those it knows now: two to a chapel, one in the porch.</summary>
    private void Hang()
    {
        var old = EntityQueryEnumerator<WGPortraitComponent, TransformComponent>();
        while (old.MoveNext(out var uid, out var portrait, out var xform))
        {
            if (portrait.Hangs && HasComp<WGCathedralLandComponent>(xform.MapUid))
                QueueDel(uid);
        }

        if (_known.Count == 0 || !_world.TryGetGround(out var ground))
            return;

        var next = 0;
        foreach (var at in Places(ground.Value))
        {
            Hang(at, _known[next++ % _known.Count]);
        }
    }

    /// <summary>The walls they hang on: to either side of each chapel's door, and in the porch of the church.</summary>
    private IEnumerable<EntityCoordinates> Places(Entity<WGCathedralLandComponent> ground)
    {
        return ground.Comp.Posts.Where(post => post.Kind == WGCathedralPostKind.Portrait)
            .Select(post => _maps.GridTileToLocal(post.Grid, Comp<MapGridComponent>(post.Grid), post.Tile));
    }

    private EntityUid Hang(EntityCoordinates at, WGFace face, EntProtoId? proto = null)
    {
        var uid = SpawnAtPosition(proto ?? Hung, at);
        var portrait = Comp<WGPortraitComponent>(uid);
        portrait.Face = face;
        _appearance.SetData(uid, WGPortraitVisuals.Face, (face.Name.Sum(letter => letter) + face.Name.Length) % portrait.Heads);
        return uid;
    }

    private void OnExamined(Entity<WGPortraitComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Face is not { } face)
            return;

        if (face.Masked)
            args.PushText(Loc.GetString("wg-cathedral-portrait-masked"));
        else if (IsHeard(face))
            args.PushMarkup(Loc.GetString("wg-cathedral-portrait-name", ("name", FormattedMessage.EscapeText(face.Name))));
        else
            args.PushText(Loc.GetString("wg-cathedral-portrait-nameless"));
    }

    private void OnOpened(Entity<WGPortraitComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (ent.Comp.Face is { } face)
            _ui.SetUiState(ent.Owner, WGPortraitUiKey.Key, new WGPortraitState(face.Masked ? null : face.Look, face.Masked || !IsHeard(face) ? string.Empty : face.Name, face.Masked));
    }

    private void OnVerbs(Entity<WGPortraitComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!ent.Comp.Hangs || !args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-cathedral-portrait-take"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TakesDown, new WGTakePortraitDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }),
        });
    }

    private void OnTaken(Entity<WGPortraitComponent> ent, ref WGTakePortraitDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Face is not { } face)
            return;

        args.Handled = true;
        var loose = Hang(Transform(args.User).Coordinates, face, ent.Comp.Becomes);
        _hands.PickupOrDrop(args.User, loose);
        QueueDel(ent);
    }

    /// <summary>One that was taken down goes up on any wall.</summary>
    private void OnHang(Entity<WGPortraitComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || ent.Comp.Hangs || ent.Comp.Face is not { } face || args.Target is not { } wall || !_tags.HasTag(wall, Wall))
            return;

        args.Handled = true;
        Hang(Transform(wall).Coordinates, face, ent.Comp.Becomes);
        QueueDel(ent);
    }

    /// <summary>With the last picture of somebody gone from the Shard nobody there knows their face.</summary>
    private void OnGone(Entity<WGPortraitComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!ent.Comp.Hangs || ent.Comp.Face is not { } face || !_known.Contains(face) || !HasComp<WGCathedralLandComponent>(Transform(ent).MapUid))
            return;

        var others = EntityQueryEnumerator<WGPortraitComponent, TransformComponent>();
        while (others.MoveNext(out var uid, out var portrait, out var xform))
        {
            if (uid != ent.Owner && portrait.Hangs && portrait.Face == face && HasComp<WGCathedralLandComponent>(xform.MapUid) && !TerminatingOrDeleted(uid))
                return;
        }

        _known.Remove(face);
        face.Points = 0f;
        if (!TerminatingOrDeleted(Transform(ent).MapUid))
            _popup.PopupCoordinates(Loc.GetString("wg-cathedral-portrait-forgotten"), Transform(ent).Coordinates, PopupType.Medium);
    }
}
