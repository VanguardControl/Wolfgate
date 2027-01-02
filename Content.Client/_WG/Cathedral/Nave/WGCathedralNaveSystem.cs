using Content.Client._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Nave;

/// <summary>What the Precentor is drawn from.</summary>
public enum WGPrecentorLayer : byte
{
    Left,
    Right,
    Robe,
}

/// <summary>Which way those in the nave look, and what the Precentor does with its arms. Each client works it out from the clock.</summary>
public sealed partial class WGCathedralNaveSystem : EntitySystem
{
    private const string Close = "/Audio/_WG/Cathedral/Office/close.ogg";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGFolkSystem _folk = default!;

    private readonly List<WGNaveVisitor> _visitors = new();
    private EntityUid? _close;
    private TimeSpan? _closed;

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _close = _audio.Stop(_close);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        if (_player.LocalEntity is not { } me || !TryComp(me, out TransformComponent? mine) || !TryComp<WGCathedralLayerComponent>(mine.MapUid, out var layer))
        {
            _close = _audio.Stop(_close);
            return;
        }

        Sing(me, layer, now);
        _visitors.Clear();
        var visitors = EntityQueryEnumerator<WGNaveVisitorComponent, TransformComponent>();
        while (visitors.MoveNext(out _, out var visitor, out var xform))
        {
            if (xform.MapUid == mine.MapUid)
                _visitors.Add(new WGNaveVisitor(_transform.GetWorldPosition(xform), visitor.Part, visitor.Whole, visitor.Hummed, visitor.Loud, visitor.Until));
        }

        Heads(now);
        Conduct(now);
    }

    /// <summary>Turns the heads in the pews, and opens the eyes of those who have heard something.</summary>
    private void Heads(TimeSpan now)
    {
        foreach (var (uid, number, at) in _folk.Sitting)
        {
            var late = WGFolk.Late(number);
            var woken = WGCathedralNave.Woken(at, _visitors, now, late, out var look);
            _folk.Look(uid, woken ? look : WGCathedralNave.Look(at, _visitors, now, late), woken);
        }
    }

    /// <summary>
    /// Both arms are up until one is held out behind it, to whoever has the next part, or lowered at a noise. One that was hummed to stays out,
    /// and an empty sleeve hangs.
    /// </summary>
    private void Conduct(TimeSpan now)
    {
        var all = EntityQueryEnumerator<WGPrecentorComponent, SpriteComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var precentor, out var sprite, out var xform))
        {
            var at = _transform.GetWorldPosition(xform);
            var offers = WGCathedralNave.Offers(WGCathedralNave.Look(at, _visitors, now, 0f), precentor.Done(true), precentor.Done(false));
            var lowers = precentor.Verse == WGVerse.Conducting ? WGCathedralNave.Lowers(at, _visitors, now) : WGLook.Ahead;
            var body = (uid, sprite);
            _sprites.LayerSetRsiState(body, WGPrecentorLayer.Left, precentor.LeftGone || lowers == WGLook.Left ? "left_hang" : precentor.LeftSoothed || offers == WGLook.Left ? "left_out" : "left_up");
            _sprites.LayerSetRsiState(body, WGPrecentorLayer.Right, precentor.RightGone || lowers == WGLook.Right ? "right_hang" : precentor.RightSoothed || offers == WGLook.Right ? "right_out" : "right_up");
            _sprites.LayerSetRsiState(body, WGPrecentorLayer.Robe, precentor.Verse == WGVerse.Last ? "turned" : "robe");
        }
    }

    /// <summary>The close, for whoever is near enough to hear it: once, from wherever in it they are.</summary>
    private void Sing(EntityUid me, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (!layer.Closes(now) || _closed == layer.Close)
            return;

        _closed = layer.Close;
        var far = (_transform.GetWorldPosition(me) - layer.Centre).Length();
        var into = (float) (now - layer.Close!.Value).TotalSeconds;
        _close = _audio.PlayGlobal(new SoundPathSpecifier(Close), Filter.Local(), false,
            AudioParams.Default.WithVolume(layer.Ground && far < 50f ? -1f : -14f).WithPlayOffset(into))?.Entity;
    }
}
