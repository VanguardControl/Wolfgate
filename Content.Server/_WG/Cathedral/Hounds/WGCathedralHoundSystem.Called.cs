using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>A pack on the road is called now and then, by nobody who is there. It is all that is ever heard of one.</summary>
public sealed partial class WGCathedralHoundSystem
{
    /// <summary>Tiles from which that is heard, the seconds from one time to the next, and how many ways there are of calling a dog.</summary>
    private const float CalledFrom = 20f, Soonest = 12f, Latest = 25f;
    private const int Calls = 3;

    [Dependency] private WGPastTheEdgeSystem _edge = default!;

    /// <summary>Calls one of a pack by its name, unless they are after somebody: nobody calls them off.</summary>
    private void Call(EntityUid ground, WGHoundPack pack, TimeSpan now)
    {
        if (now < pack.NextCall || !Mastered || _chapels.Turned(WGCathedralChapelKind.Kennel) || _stroke.Held || _feasts.On?.Mute == true)
            return;

        pack.NextCall = now + TimeSpan.FromSeconds(_random.NextFloat(Soonest, Latest));
        var middle = Vector2.Zero;
        var names = new List<string>();
        var all = EntityQueryEnumerator<WGHoundComponent, WGTimetableWalkerComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var hound, out var walker, out var xform))
        {
            if (hound.Pack != pack.Number || hound.Mood != WGHoundMood.Line || hound.Name.Length == 0 || xform.MapUid != ground || !_mobs.IsAlive(uid))
                continue;

            if (walker.Lost)
                return;

            middle += At(uid);
            names.Add(hound.Name);
        }

        if (names.Count > 0)
            _edge.Say(new EntityCoordinates(ground, middle / names.Count), Loc.GetString($"wg-cathedral-hound-called-{_random.Next(1, Calls + 1)}", ("name", _random.Pick(names))), CalledFrom);
    }
}
