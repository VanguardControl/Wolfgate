using System.Numerics;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.GroundCover;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>Footprints in the ash, and the second line of them beside anyone who has been there a while.</summary>
public sealed partial class WGCathedralCompanySystem : EntitySystem
{
    /// <summary>Tiles to their left at which somebody walks beside a visitor, and seconds by which they are behind.</summary>
    private const float Beside = 0.8f, Behind = 0.35f;

    private static readonly TimeSpan Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length), Kept = TimeSpan.FromHours(6);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;
    [Dependency] private WGSnowPrintsSystem _prints = default!;

    private readonly Queue<(TimeSpan At, WGSnowPrint Theirs, bool Shod, bool Right)> _steps = new();
    private bool _right;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _prints.Laid += OnLaid;
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _prints.Laid -= OnLaid;
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_player.LocalEntity is { } me && Transform(me).MapUid is { } map && TryComp<WGCathedralLayerComponent>(map, out var layer) && layer.Ground)
            EnsureComp<WGTakesPrintsComponent>(map).Lasts = _feasts.On?.AshStays == true ? Kept : Breath;

        while (_steps.TryPeek(out var step) && _timing.CurTime >= step.At)
        {
            _steps.Dequeue();
            Step(step.Theirs, step.Shod, step.Right);
        }
    }

    private void OnLaid(EntityUid uid, WGSnowPrint print)
    {
        // Nobody walks beside them where the Sultan's hymn is heard.
        if (_hymn.Amount > 0.5f || !TryComp<WGCathedralCompanyComponent>(uid, out var with) || !HasComp<WGCathedralLayerComponent>(print.Grid))
            return;

        _right = !_right;
        _steps.Enqueue((_timing.CurTime + TimeSpan.FromSeconds(Behind), print, with.Own, _right));
    }

    /// <summary>One step of whoever walks beside somebody, next to the one that they took.</summary>
    private void Step(WGSnowPrint theirs, bool shod, bool right)
    {
        if (!TryComp<MapGridComponent>(theirs.Grid, out var grid))
            return;

        var at = theirs.Position + theirs.Rotation.RotateVec(new Vector2(Beside + (right ? 0.1f : -0.1f), 0f));
        var tile = _maps.LocalToTile(theirs.Grid, grid, new(theirs.Grid, at));
        if (!_prints.Takes(theirs.Grid, grid, tile, out var lasts))
            return;

        _prints.Lay(theirs.Grid, tile, at, theirs.Rotation, shod ? WGSnowPrintKind.Shoes : right ? WGSnowPrintKind.BareRight : WGSnowPrintKind.BareLeft, 0, lasts: lasts);
    }
}
