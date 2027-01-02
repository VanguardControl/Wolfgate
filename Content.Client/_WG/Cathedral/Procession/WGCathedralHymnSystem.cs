using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Hope;
using Robust.Client.Player;
using Robust.Shared.Map;

namespace Content.Client._WG.Cathedral.Procession;

/// <summary>How far out of the Shard's song the player is: in the Sultan's hymn, or where it doesn't carry. The world is an ordinary one there.</summary>
public sealed partial class WGCathedralHymnSystem : EntitySystem
{
    private const string Sultan = "Sultan";

    /// <summary>Seconds it takes to come over them, and tiles over which it stops at its edge.</summary>
    private const float Comes = 1.5f, Edge = 2f;

    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<(MapId Map, Vector2 At, float Range)> _sung = new();

    /// <summary>How much there is of her hymn, 0 to 1.</summary>
    public float Hers { get; private set; }

    /// <summary>How far they are out of the song for that or any other reason, 0 to 1.</summary>
    public float Amount { get; private set; }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _sung.Clear();
        if (_player.LocalEntity is not { } me || !HasComp<WGCathedralLayerComponent>(Transform(me).MapUid))
        {
            Hers = Amount = 0f;
            return;
        }

        var hears = TryComp<WGHymnListenerComponent>(me, out var listener) && listener.Source == Sultan;
        var quiet = hears || CompOrNull<WGShutEyesComponent>(me)?.Quiet == true;
        Hers = Math.Clamp(Hers + (hears ? frameTime : -frameTime) / Comes, 0f, 1f);
        Amount = Math.Clamp(Amount + (quiet ? frameTime : -frameTime) / Comes, 0f, 1f);
        var sources = EntityQueryEnumerator<WGHymnSourceComponent, TransformComponent>();
        while (sources.MoveNext(out _, out var hymn, out var xform))
        {
            if (!hymn.Silent && hymn.Source == Sultan)
                _sung.Add((xform.MapID, _transform.GetWorldPosition(xform), hymn.Range));
        }
    }

    /// <summary>How much of her hymn there is at a place, 0 to 1.</summary>
    public float At(MapId map, Vector2 at)
    {
        var most = 0f;
        foreach (var (on, where, range) in _sung)
        {
            if (on == map)
                most = Math.Max(most, Math.Clamp((range - (where - at).Length()) / Edge, 0f, 1f));
        }

        return most;
    }
}
