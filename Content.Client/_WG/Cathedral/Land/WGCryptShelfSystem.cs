using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>The shelves in the crypts: which boxes stand on each follows from its place, and their little lights are out while the bell is struck.</summary>
public sealed partial class WGCryptShelfSystem : EntitySystem
{
    private const int Kinds = 4;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private bool _held;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCryptShelfComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<WGCryptShelfComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var at = Transform(ent).LocalPosition.Floored();
        var kind = ((at.X * 7 + at.Y * 13) % Kinds + Kinds) % Kinds;
        _sprites.LayerSetRsiState((ent, sprite), "boxes", $"boxes{kind}");
        _sprites.LayerSetRsiState((ent, sprite), "lights", $"lights{kind}");
        _sprites.LayerSetVisible((ent, sprite), "lights", !_held);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var held = _player.LocalEntity is { } me && TryComp<WGCathedralLayerComponent>(Transform(me).MapUid, out var layer) && layer.Held(_timing.CurTime);
        if (held == _held)
            return;

        _held = held;
        var shelves = EntityQueryEnumerator<WGCryptShelfComponent, SpriteComponent>();
        while (shelves.MoveNext(out var uid, out _, out var sprite))
        {
            _sprites.LayerSetVisible((uid, sprite), "lights", !held);
        }
    }
}
