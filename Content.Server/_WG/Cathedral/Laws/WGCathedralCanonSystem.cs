using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Explosion;
using Content.Shared.Database;
using Content.Shared.Destructible;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Repeats a shot, a blast or words a breath later, straight across the world. Repeats aren't repeated.</summary>
public sealed partial class WGCathedralCanonSystem : EntitySystem
{
    /// <summary>The most that waits to be done again.</summary>
    private const int Most = 64;

    /// <summary>One sound a second for each square of so many tiles, and how far off it is heard.</summary>
    private const float Square = 8f, Carries = 40f;

    /// <summary>Tiles from the place across the world to whoever says it there, and the longest line that is said.</summary>
    private const float SaidWithin = 20f;
    private const int Letters = 90;

    /// <summary>Tiles from which somebody hears their own words come back.</summary>
    private const float Hears = 9f;

    /// <summary>What a blast is worth to the garrison, and a window that breaks.</summary>
    private const float Blast = 15f, Pane = 3f;

    private static readonly TimeSpan After = TimeSpan.FromSeconds(WGCathedralBreath.Length), LineEvery = TimeSpan.FromSeconds(10), SoundEvery = TimeSpan.FromSeconds(1);
    private static readonly SoundSpecifier Blasts = new SoundCollectionSpecifier("Explosion"), Panes = new SoundCollectionSpecifier("WindowShatter");

    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralUncannySystem _uncanny = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Something that will be done again: a sound, or somebody's words.</summary>
    private readonly record struct Again(TimeSpan When, Vector2 At, SoundSpecifier? Sound, string Words, EntityUid? By, string Name);

    private readonly List<Again> _again = new();
    private readonly Dictionary<Vector2i, TimeSpan> _sounded = new();
    private readonly Dictionary<EntityUid, TimeSpan> _spoke = new();

    /// <summary>How much waits to be done again.</summary>
    public int Waiting => _again.Count;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobGunHeardEvent>(OnShot);
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnBlast);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGFeastLightComponent, DestructionEventArgs>(OnBroken);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
    }

    private void Forget()
    {
        _again.Clear();
        _sounded.Clear();
        _spoke.Clear();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_again.Count == 0)
            return;

        var now = _timing.CurTime;
        for (var i = _again.Count - 1; i >= 0; i--)
        {
            var again = _again[i];
            if (now < again.When)
                continue;

            _again.RemoveAt(i);
            Do(again);
        }

        if (_again.Count == 0)
        {
            _sounded.Clear();
            _spoke.Clear();
        }
    }

    private void OnShot(ref MobGunHeardEvent args)
    {
        var user = _world.Outside(args.User);
        if (args.Quiet || !HasComp<WGCathedralVisitorComponent>(user) || !TryComp<GunComponent>(args.Gun, out var gun) || gun.SoundGunshotModified is not { } sound)
            return;

        Sound(_transform.GetMapCoordinates(user), sound);
    }

    private void OnBlast(ref ExplosionShockwaveEvent args) => Bang(args.Epicenter);

    /// <summary>Something goes off. The garrison hears it whether or not anything is there to do it again.</summary>
    public void Bang(MapCoordinates at, SoundSpecifier? sound = null)
    {
        if (_world.TryGetGround(out var ground) && Comp<MapComponent>(ground.Value).MapId == at.MapId)
        {
            _garrison.Noise(at.Position, Blast);
            var made = new WGCathedralNoiseEvent(ground.Value, at.Position, Blast);
            RaiseLocalEvent(ref made);
        }

        Repeat(at, sound ?? Blasts, Blast);
    }

    private void OnBroken(Entity<WGFeastLightComponent> ent, ref DestructionEventArgs args)
    {
        var at = _transform.GetMapCoordinates(ent);
        if (!ent.Comp.Window || !_world.TryGetGround(out var ground) || Comp<MapComponent>(ground.Value).MapId != at.MapId)
            return;

        _garrison.Noise(at.Position, Pane);
        Repeat(at, Panes, Pane);
    }

    /// <summary>Has something that fell or broke be heard again a breath later, straight across from there, for half as much.</summary>
    public void Repeat(MapCoordinates at, SoundSpecifier sound, float noise)
    {
        if (!TryAcross(at, out var across))
            return;

        _garrison.Repeats(across, noise);
        Sound(at, sound);
    }

    private void Sound(MapCoordinates at, SoundSpecifier sound)
    {
        if (!TryAcross(at, out var across))
            return;

        var now = _timing.CurTime;
        var square = (across / Square).Floored();
        if (_sounded.TryGetValue(square, out var last) && now < last + SoundEvery)
            return;

        _sounded[square] = now;
        Add(new Again(now + After, across, sound, string.Empty, null, string.Empty));
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        var now = _timing.CurTime;
        // Nobody would say it on the stroke, or on the evening when nobody says anything.
        if (args.IsWhisper || args.Channel != null || !args.InCommon() || !HasComp<WGCathedralVisitorComponent>(args.Source) || _stroke.Held || _feasts.On?.Mute == true
            || _spoke.TryGetValue(args.Source, out var last) && now < last + LineEvery || _quiet.IsQuiet(args.Source)
            || !TryAcross(_transform.GetMapCoordinates(args.Source), out var across))
            return;

        _spoke[args.Source] = now;
        Add(new Again(now + After, across, null, Cut(args.Message), args.Source, ToPrettyString(args.Source).ToString() ?? string.Empty));
    }

    /// <summary>As much of what a visitor says as the Shard's people ever say after them.</summary>
    public static string Cut(string words) => words.Length > Letters ? words[..Letters] : words;

    private void Add(Again again)
    {
        if (_again.Count < Most)
            _again.Add(again);
    }

    /// <summary>The place straight across the Shard from one on its ground. False anywhere else, where the song doesn't carry, or once nobody blows the bellows.</summary>
    public bool TryAcross(MapCoordinates at, out Vector2 across)
    {
        across = default;
        if (!_world.TryGetGround(out var ground) || Comp<MapComponent>(ground.Value).MapId != at.MapId || !_chapels.Kept(WGCathedralChapelKind.OrganLoft)
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return false;

        across = layer.Centre * 2f - at.Position;
        return !_quiet.IsQuiet(ground.Value, at.Position) && !_quiet.IsQuiet(ground.Value, across);
    }

    private void Do(Again again)
    {
        if (!_world.TryGetGround(out var ground) || !_chapels.Kept(WGCathedralChapelKind.OrganLoft))
            return;

        var at = new EntityCoordinates(ground.Value, again.At);
        if (again.Sound is { } sound)
        {
            _audio.PlayStatic(sound, Filter.Empty().AddInRange(new MapCoordinates(again.At, Comp<MapComponent>(ground.Value).MapId), Carries), at, true,
                sound.Params.WithMaxDistance(Carries));
            _ash.Jump(at, WGAshJump.Knock, Carries);
            return;
        }

        if (_stroke.Held || Nearest(ground.Value, again.At) is not { } speaker)
            return;

        _log.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(speaker):entity} said again what {again.Name} said a breath before: {again.Words}");
        _table.Say(speaker, again.Words);
        if (again.By is not { } by || TerminatingOrDeleted(by) || !_transform.InRange(Transform(by).Coordinates, Transform(speaker).Coordinates, Hears))
            return;

        // It is always said. But for whoever hears it was theirs, it was the one thing in this breath.
        _uncanny.Spend(by);
        _hints.Tell(by, WGCathedralHint.Again);
    }

    /// <summary>The nearest pilgrim to a place who is about their own business.</summary>
    private EntityUid? Nearest(EntityUid ground, Vector2 at)
    {
        EntityUid? nearest = null;
        var best = SaidWithin * SaidWithin;
        var walkers = EntityQueryEnumerator<WGTimetableWalkerComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out var walker, out var xform))
        {
            if (xform.MapUid != ground || walker.Lost || walker.Squad >= 0 || !_mobs.IsAlive(uid) || _quiet.IsQuiet(uid))
                continue;

            var off = (_transform.GetWorldPosition(xform) - at).LengthSquared();
            if (off >= best)
                continue;

            best = off;
            nearest = uid;
        }

        return nearest;
    }
}
