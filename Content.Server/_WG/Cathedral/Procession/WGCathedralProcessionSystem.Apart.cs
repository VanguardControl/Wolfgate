using System.Numerics;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Holds;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>The Remade on the Shard: they go for nobody in the hymn's truce, armed or not, and don't come into it.</summary>
public sealed partial class WGCathedralProcessionSystem
{
    /// <summary>Tiles from the hymn at which one turns round, and to which it goes.</summary>
    private const float Shies = Truce + 1f, ShiesTo = Truce + 4f;

    /// <summary>Whose command it is that sends them off.</summary>
    private const string Shied = "hymn";

    private static readonly TimeSpan ShiesFor = TimeSpan.FromSeconds(3);

    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private WGSquadSystem _squads = default!;

    private void KeepOff(TimeSpan now)
    {
        if (_hymns.Count == 0)
            return;

        // Those that the Shard itself wakes answer to no Monolith, and aren't marked as the others are.
        var remade = EntityQueryEnumerator<WGRemadeFeederComponent, TransformComponent>();
        while (remade.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !_world.OnWorld(map) || !_mobs.IsAlive(uid)
                || At(_transform.GetMapCoordinates(uid, xform)) is not { } hymn || now < hymn.Source.Comp.Broken)
                continue;

            // Only those with rules ask whom they may go for.
            EnsureComp<MobRulesComponent>(uid);
            var way = _transform.GetWorldPosition(xform) - hymn.At.Position;
            if (way.Length() >= Shies)
                continue;

            var to = hymn.At.Position + (way.LengthSquared() < 0.01f ? Vector2.UnitY : Vector2.Normalize(way)) * ShiesTo;
            _commands.Command(uid, MobCommand.Retreat(_squads.Footing(xform.GridUid ?? map, to, _transform.GetWorldPosition(xform)), 1f, ShiesFor, Shied, MobCommand.Encounter));
        }
    }

    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        if (HasComp<WGRemadeFeederComponent>(args.Mob) && _world.OnWorld(Transform(args.Mob).MapUid) && Spares(args.Target))
            args.Rule(MobVerdict.Hold);
    }
}
