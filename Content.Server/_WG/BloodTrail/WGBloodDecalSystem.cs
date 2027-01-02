using System.Numerics;
using Content.Server._WG.GroundCover;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Shared.Timing;

namespace Content.Server._WG.BloodTrail;

/// <summary>Ages recent blood in place and takes old marks away. Never scan a grid or schedule a timer for each decal.</summary>
public sealed partial class WGBloodDecalSystem : EntitySystem
{
    /// <summary>The most marks there are at once. One more, and the oldest is taken away.</summary>
    public const int Most = 4096;

    /// <summary>How many of them are looked at in a second.</summary>
    private const int Budget = 256;

    /// <summary>Steps in which an old mark fades. Each is sent to everybody near.</summary>
    private const int FadeSteps = 3;

    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private WGGroundCoverSystem _weather = default!;

    private record struct Mark(EntityUid Grid, uint Id, Vector2i Tile, Color Tint, bool Blood, TimeSpan Born, TimeSpan Checked,
        float Rain = 0, int Stage = 0, int Wash = 0, int Fade = 0);

    /// <summary>A ring of marks in the order they were made. One that is gone leaves its place empty, with no grid.</summary>
    private readonly Mark[] _marks = new Mark[Most];
    private readonly Dictionary<EntityUid, float> _rain = new();
    private long _oldest, _newest, _cursor;
    private TimeSpan _next;

    /// <summary>How old a mark is when it starts to fade, and when it is taken away.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan Fades = TimeSpan.FromMinutes(12), Gone = TimeSpan.FromMinutes(15);

    /// <summary>Registers a mark by the ID of its decal. Blood darkens as it dries, and rain washes it off; anything else only goes with age.</summary>
    public void Track(EntityUid grid, uint id, Vector2 centre, Color tint, bool blood = true)
    {
        if (_newest - _oldest >= Most)
        {
            var old = _marks[_oldest++ % Most];
            if (TryComp<DecalGridComponent>(old.Grid, out var decals))
                _decals.RemoveDecal(old.Grid, old.Id, decals);
        }

        _marks[_newest++ % Most] = new Mark(grid, id, centre.Floored(), tint, blood, _time.CurTime, _time.CurTime);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        if (_newest == _oldest || now < _next)
            return;
        _next = now + TimeSpan.FromSeconds(1);
        _rain.Clear();
        for (var budget = Math.Min(Budget, _newest - _oldest); budget > 0; budget--)
        {
            if (_cursor < _oldest || _cursor >= _newest)
                _cursor = _oldest;
            ref var mark = ref _marks[_cursor++ % Most];
            if (mark.Grid.IsValid() && !Age(ref mark, now))
                mark = default;
        }

        while (_oldest < _newest && !_marks[_oldest % Most].Grid.IsValid())
            _oldest++;
    }

    /// <summary>Gives a mark the look of its age. False once there is nothing left of it.</summary>
    private bool Age(ref Mark mark, TimeSpan now)
    {
        if (!TryComp<DecalGridComponent>(mark.Grid, out var grid) || !TryComp(mark.Grid, out TransformComponent? xf))
            return false;

        var elapsed = now - mark.Born;
        if (mark.Blood && xf.MapUid is { } map)
        {
            if (!_rain.TryGetValue(map, out var rain))
                _rain[map] = rain = _weather.GetPrecipitation(map).Rain;
            if (rain > 0 && _weather.IsOpen(mark.Grid, mark.Tile))
                mark.Rain += rain * (float) (now - mark.Checked).TotalSeconds;
        }

        mark.Checked = now;
        if (elapsed >= Gone || mark.Rain >= 30)
        {
            _decals.RemoveDecal(mark.Grid, mark.Id, grid);
            return false;
        }

        // Only dirty a decal chunk at visible changes. Preserve original alpha and alien blood hues.
        var stage = !mark.Blood ? 0 : elapsed >= FootPrintsSystem.WGStainLifetime ? 2 : elapsed.TotalSeconds >= 10 ? 1 : 0;
        var wash = (int) (mark.Rain / 10);
        var fade = elapsed < Fades ? 0 : 1 + (int) ((elapsed - Fades) / (Gone - Fades) * FadeSteps);
        if (stage == mark.Stage && wash == mark.Wash && fade == mark.Fade)
            return true;

        (mark.Stage, mark.Wash, mark.Fade) = (stage, wash, fade);
        var shade = stage == 2 ? new Color(0.64f, 0.50f, 0.42f) :
            stage == 1 ? new Color(0.85f, 0.78f, 0.73f) : Color.White;
        var alpha = mark.Tint.A * (1f - wash / 3f) * (1f - fade / (FadeSteps + 1f));
        return _decals.SetDecalColor(mark.Grid, mark.Id, (mark.Tint * shade).WithAlpha(alpha), grid);
    }
}
