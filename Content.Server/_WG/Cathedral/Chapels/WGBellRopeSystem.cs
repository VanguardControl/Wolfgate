using System.Linq;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>On each length of the chain that the bell is rung by.</summary>
[RegisterComponent, Access(typeof(WGBellRopeSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGBellRopeComponent : Component
{
    /// <summary>It is the end that somebody can take hold of.</summary>
    [DataField]
    public bool End;

    /// <summary>What is heard as it goes up through the roof.</summary>
    [DataField]
    public SoundSpecifier? Goes;

    /// <summary>Whoever has hold of it in the ringer's place.</summary>
    [ViewVariables]
    public EntityUid? Held;

    /// <summary>The breath it was last pulled in.</summary>
    [ViewVariables]
    public long Pulled = -1;
}

/// <summary>
/// The bell's chain. While there is no ringer anybody can take hold of it, and once in a breath, when they pull it, the
/// whole world stands still. It isn't tied to the bell, and when the bell falls it goes up through the roof.
/// </summary>
public sealed partial class WGBellRopeSystem : EntitySystem
{
    /// <summary>Tiles from the chain within which somebody still has hold of it, and within which it is heard to go.</summary>
    private const float Reach = 1.6f, Heard = 15f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5), Lasts = TimeSpan.FromSeconds(WGCathedralBreath.Lasts);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>What has gone up through the roof, and where the masons hang it again.</summary>
    private readonly List<(EntProtoId Proto, EntityCoordinates At, Angle Turn)> _gone = new();

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBellRopeComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt, before: new[] { typeof(WGCathedralChapelSystem) });
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        _gone.Clear();
    }

    /// <summary>Whoever is at the ringer's post, if anybody is.</summary>
    private EntityUid? Ringer()
    {
        return _chapels.TryGet(WGCathedralChapelKind.Belfry, out _, out var belfry) ? belfry.Posts.FirstOrDefault(post => post.Keeper != null)?.Keeper : null;
    }

    private void OnHand(Entity<WGBellRopeComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.End || !_chapels.TryGet(WGCathedralChapelKind.Belfry, out var ground, out _))
            return;

        args.Handled = true;
        if (Ringer() is { } ringer)
        {
            // One of those who came back can have the post, and counts like the one before them.
            var says = ringer != args.User ? "ringer" : _stroke.Held ? "now" : "not-yet";
            _popup.PopupEntity(Loc.GetString($"wg-cathedral-rope-{says}"), ent, args.User);
            return;
        }

        if (ent.Comp.Held != args.User)
        {
            ent.Comp.Held = args.User;
            _popup.PopupEntity(Loc.GetString("wg-cathedral-rope-pulls"), ent, args.User, PopupType.Medium);
            return;
        }

        var breath = WGCathedralBreath.Count(_timing.CurTime);
        if (_stroke.Held || ent.Comp.Pulled == breath)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-rope-not-yet"), ent, args.User);
            return;
        }

        ent.Comp.Pulled = breath;
        _stroke.Ring();
        if (_table.TryGetTable(out var table) && table.Value.Owner == ground.Owner)
            _table.Stop(table.Value, Lasts);
        Log.Info($"{ToPrettyString(args.User)} rang the bell of the Shard.");
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var ropes = EntityQueryEnumerator<WGBellRopeComponent>();
        while (ropes.MoveNext(out var uid, out var rope))
        {
            if (rope.Held is not { } mob)
                continue;

            var there = !TerminatingOrDeleted(mob) && _mobs.IsAlive(mob) && _transform.InRange(Transform(mob).Coordinates, Transform(uid).Coordinates, Reach);
            if (there && Ringer() == null)
                continue;

            rope.Held = null;
            if (there)
                _popup.PopupEntity(Loc.GetString("wg-cathedral-rope-taken"), uid, mob, PopupType.Medium);
        }
    }

    /// <summary>With the bell on the floor it runs up through the roof. When that is mended there is another.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Chapel.Kind != WGCathedralChapelKind.Belfry || args.From == args.Chapel.State)
            return;

        if (args.Chapel.State != WGChapelState.Broken)
        {
            foreach (var (proto, at, turn) in _gone)
            {
                SpawnAttachedTo(proto, at, rotation: turn);
            }

            _gone.Clear();
            return;
        }

        var ropes = EntityQueryEnumerator<WGBellRopeComponent, TransformComponent, MetaDataComponent>();
        while (ropes.MoveNext(out var uid, out var rope, out var xform, out var meta))
        {
            if (meta.EntityPrototype?.ID is not { } proto)
                continue;

            _gone.Add((proto, xform.Coordinates, xform.LocalRotation));
            _popup.PopupCoordinates(Loc.GetString("wg-cathedral-rope-gone"), xform.Coordinates, PopupType.Medium);
            // It is stereo, and can't come from a place.
            _audio.PlayGlobal(rope.Goes, Filter.Empty().AddInRange(_transform.GetMapCoordinates(uid, xform), Heard, entMan: EntityManager), true);
            QueueDel(uid);
        }
    }
}
