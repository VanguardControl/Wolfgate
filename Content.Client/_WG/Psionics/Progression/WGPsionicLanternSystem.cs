using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>One lantern adrift.</summary>
public sealed class WGDriftLantern
{
    public required ShaderInstance Water;

    /// <summary>Where it is from the Esper, in tiles across the world.</summary>
    public Vector2 From;

    /// <summary>How long it has burned, and how long it will.</summary>
    public float Age;
    public float Life;

    /// <summary>Tells it from the others: where it is in its bobbing, and when its rings go out.</summary>
    public float Seed;

    /// <summary>How far it has come into view, 0 to 1.</summary>
    public float Shown => Math.Clamp(Math.Min(Age / WGPsionicLanternSystem.KindleSeconds, (Life - Age) / WGPsionicLanternSystem.FadeSeconds), 0f, 1f);
}

/// <summary>
/// The way to the nearest shrine, for the local Esper alone. With Sense on, small lanterns drift away from them towards it
/// as they would down a river, closer together the nearer it is. They burn brightly while something waits there, and then
/// show while the Esper is Still too.
/// </summary>
public sealed partial class WGPsionicLanternSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicLookSystem _look = default!;
    [Dependency] private WGPsionicMindSystem _mind = default!;

    private static readonly ProtoId<ShaderPrototype> Water = "WGPsionicLanternWater";

    public const float KindleSeconds = 0.9f;
    public const float FadeSeconds = 1.6f;

    /// <summary>How many are on the way at once, the ones going out not counted.</summary>
    private const int Most = 6;
    private const int Fewest = 3;
    private const int Spare = 4;

    /// <summary>The soonest one is lit after another.</summary>
    private const float LightSeconds = 0.18f;

    /// <summary>How far from the Esper the nearest and the furthest of them are, in tiles.</summary>
    private const float Start = 2.7f;
    private const float End = 9.5f;

    /// <summary>One this near is underfoot, or behind.</summary>
    private const float Underfoot = 1.8f;

    /// <summary>How far to either side of the straight way there they are lit.</summary>
    private const float Spread = 0.8f;

    /// <summary>In tiles a second.</summary>
    private const float Speed = 0.6f;

    /// <summary>How much of the Esper's own walking they fall behind by, along the way there and across it.</summary>
    private const float Lag = 0.35f;
    private const float LagAside = 0.12f;

    /// <summary>From here, in tiles, the shrine shows itself, and they are gone by the time it does.</summary>
    private const float Going = 15f;
    private const float Gone = 9f;

    /// <summary>There are the most of them from this near the shrine, and the fewest from this far, in tiles.</summary>
    private const float Near = 60f;
    private const float Far = 2500f;

    private readonly WGDriftLantern[] _lanterns = new WGDriftLantern[Most + Spare];
    private readonly List<float> _alongs = new();
    private WGPsionicLanternOverlay _overlay = default!;
    private EntityUid _parent;
    private Vector2 _stood;
    private float _shown;
    private float _next;
    private float _uneven = 1f;

    /// <summary>True with reduced motion: they come and go where they are.</summary>
    private bool _still;

    public IReadOnlyList<WGDriftLantern> Lanterns => _lanterns;

    /// <summary>How far all of them have come into view, 0 to 1.</summary>
    public float Shown { get; private set; }

    /// <summary>The straight way to the shrine across the world, one tile long.</summary>
    public Vector2 Way { get; private set; }

    /// <summary>Whether a trial or a choice waits for them there.</summary>
    public bool Waiting { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        for (var i = 0; i < _lanterns.Length; i++)
        {
            _lanterns[i] = new WGDriftLantern { Water = _proto.Index(Water).InstanceUnique() };
        }

        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
        _overlay = new WGPsionicLanternOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        foreach (var lantern in _lanterns)
        {
            lantern.Water.Dispose();
        }
    }

    /// <summary>Where the nearest shrine is and the colour to show it in, for an Esper on that map with Sense on.</summary>
    public bool TryGetLight(EntityUid map, out Vector2 at, out Color colour)
    {
        at = default;
        colour = default;
        if (!_look.Looking || _player.LocalEntity is not { } local || !TryComp(local, out WGPsionComponent? psion)
            || psion.ShrineAt is not { } shrine || Transform(local).MapUid != map)
            return false;

        at = shrine;
        colour = psion.Colour;
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        frameTime = Math.Min(frameTime, 0.1f);
        var away = 0f;
        var guided = false;
        if (_player.LocalEntity is { } local && TryComp(local, out WGPsionComponent? psion) && psion.ShrineAt is { } shrine
            && (_look.Looking || psion is { Pulled: true, Still: true }))
        {
            var to = shrine - _transform.GetWorldPosition(local);
            away = to.Length();
            guided = away > Gone;
            if (guided)
                Way = to / away;
            Waiting = psion.Pulled;
        }

        var hidden = _shown <= 0f;
        _shown = Math.Clamp(_shown + (guided ? frameTime : -frameTime) / KindleSeconds, 0f, 1f);
        if (guided)
            Shown = _shown * Math.Clamp((away - Gone) / (Going - Gone), 0f, 1f);
        else
            Shown = Math.Min(Shown, _shown);

        var moved = Moved();
        if (_shown <= 0f)
            return;

        var nearness = 1f - Math.Clamp(MathF.Log(Math.Max(away, Near) / Near) / MathF.Log(Far / Near), 0f, 1f);
        var apart = (End - Start) / (Fewest + MathF.Round((Most - Fewest) * nearness));
        var behind = Way * Vector2.Dot(moved, Way) * Lag + Side * Vector2.Dot(moved, Side) * LagAside;
        for (var i = 0; i < _lanterns.Length; i++)
        {
            var lantern = _lanterns[i];
            if (hidden)
                lantern.Life = 0f;
            if (lantern.Age >= lantern.Life)
                continue;

            var waits = i == _mind.Lantern;
            if (!waits || lantern.Age < KindleSeconds)
                lantern.Age += frameTime;
            lantern.From -= behind;
            if (!waits && !_still)
                lantern.From += (Way * Speed + Side * 0.12f * MathF.Cos(lantern.Age * 0.8f + lantern.Seed)) * frameTime;

            var along = Vector2.Dot(lantern.From, Way);
            var strayed = Math.Abs(Vector2.Dot(lantern.From, Side)) > Spread * 2f + along * 0.1f;
            if (strayed || along < Underfoot || along > End)
                lantern.Life = Math.Min(lantern.Life, lantern.Age + FadeSeconds);
        }

        _next -= frameTime;
        if (_next > 0f || !guided || Missing(apart) is not { } at)
            return;

        foreach (var lantern in _lanterns)
        {
            if (lantern.Age < lantern.Life)
                continue;

            lantern.From = Way * at + Side * _random.NextFloat(-Spread, Spread);
            lantern.Age = 0f;
            lantern.Life = (End - Start) / Speed + FadeSeconds;
            lantern.Seed = _random.NextFloat(0f, 64f);
            _next = LightSeconds;
            _uneven = _random.NextFloat(0.85f, 1.15f);
            return;
        }
    }

    private Vector2 Side => new(-Way.Y, Way.X);

    /// <summary>
    /// How far along the way there is room for another, nearest the Esper first. Room comes behind them as they drift off, and
    /// ahead of them while the Esper overtakes them.
    /// </summary>
    private float? Missing(float apart)
    {
        _alongs.Clear();
        foreach (var lantern in _lanterns)
        {
            if (lantern.Life - lantern.Age > FadeSeconds)
                _alongs.Add(Vector2.Dot(lantern.From, Way));
        }

        _alongs.Sort();
        var last = Start - apart;
        foreach (var along in _alongs)
        {
            if (along - last > apart * (1f + _uneven))
                break;

            last = Math.Max(last, along);
        }

        return End - last > apart * 1.35f ? last + apart : null;
    }

    /// <summary>How far the Esper has moved over whatever they stand on since the last frame, across the world. A ship under way takes the lanterns with it.</summary>
    private Vector2 Moved()
    {
        if (_player.LocalEntity is not { } local || !TryComp(local, out TransformComponent? xform))
            return Vector2.Zero;

        var moved = xform.ParentUid == _parent ? xform.LocalPosition - _stood : Vector2.Zero;
        _parent = xform.ParentUid;
        _stood = xform.LocalPosition;
        return _parent.IsValid() && moved.LengthSquared() is > 0f and < 1f ? _transform.GetWorldRotation(_parent).RotateVec(moved) : Vector2.Zero;
    }

    /// <summary>Draws them again for an Esper with their eyes shut, over the dark that covers the room.</summary>
    public void DrawInMind(DrawingHandleWorld handle, Angle eye, float strength)
    {
        _overlay.DrawAll(handle, eye, strength);
    }
}
