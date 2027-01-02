using System.Numerics;
using Robust.Shared.Map;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>The ash that is up now, and where it has been loud lately. A fight raises it once, and doesn't pile it higher.</summary>
public sealed class WGAshPuffs
{
    /// <summary>The most puffs that are up at once.</summary>
    public const int Most = 8;

    /// <summary>Tiles on the screen between two puffs, and between two knocks that come from the same place.</summary>
    public const float Apart = 4f, Place = 12f;

    /// <summary>Seconds without a knock after which the next one from a place is news again.</summary>
    public const float News = 8f;

    public readonly List<Puff> Up = new();
    private readonly List<(MapCoordinates At, TimeSpan Last)> _loud = new();

    /// <summary>A place where ash rises. Size is 1 for a tap and 2 for a knock; Low is one seen at the screen's edge only; Start is in real time.</summary>
    public readonly record struct Puff(MapCoordinates At, float Size, bool Low, TimeSpan Start)
    {
        /// <summary>Seconds it takes to settle.</summary>
        public float Life => Low ? 0.7f : 0.5f * Size;
    }

    /// <summary>
    /// Has the ash come up somewhere, unless it is up there already. The first knock from a place raises all of it, and those that follow
    /// a low haze. <paramref name="shows"/> says where on the screen a place is seen.
    /// </summary>
    public void Jump(MapCoordinates at, float size, bool low, TimeSpan now, Func<MapCoordinates, Vector2> shows)
    {
        Up.RemoveAll(puff => (now - puff.Start).TotalSeconds > puff.Life);
        _loud.RemoveAll(loud => (now - loud.Last).TotalSeconds > News);
        if (size > 1f)
        {
            var known = _loud.FindIndex(loud => Near(loud.At.Position, at.Position, Place) && loud.At.MapId == at.MapId);
            if (known >= 0)
            {
                (size, low) = (1f, true);
                _loud[known] = (at, now);
            }
            else
                _loud.Add((at, now));
        }

        var where = shows(at);
        if (Up.Count < Most && !Up.Exists(puff => puff.At.MapId == at.MapId && Near(shows(puff.At), where, Apart)))
            Up.Add(new Puff(at, size, low, now));
    }

    /// <summary>Takes it all along with somebody who is put down elsewhere.</summary>
    public void Carry(Vector2 by)
    {
        for (var i = 0; i < Up.Count; i++)
        {
            Up[i] = Up[i] with { At = Up[i].At.Offset(by) };
        }

        for (var i = 0; i < _loud.Count; i++)
        {
            _loud[i] = (_loud[i].At.Offset(by), _loud[i].Last);
        }
    }

    /// <summary>Where on the screen a place is seen, from its middle: what is past the edge, at the edge.</summary>
    public static Vector2 Show(Vector2 off, Vector2 half, out bool past)
    {
        var far = Math.Max(Math.Abs(off.X) / half.X, Math.Abs(off.Y) / half.Y);
        past = far > 1f;
        return past ? off / far : off;
    }

    private static bool Near(Vector2 a, Vector2 b, float tiles) => (a - b).LengthSquared() < tiles * tiles;
}
