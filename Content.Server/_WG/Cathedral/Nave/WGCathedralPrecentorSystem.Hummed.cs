using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Lattice;
using Content.Shared.Popups;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>The other way to end it. Whoever hums on their turn has one hand of it give without a blow, and then the other, and then the rest.</summary>
public sealed partial class WGCathedralPrecentorSystem
{
    /// <summary>What it costs to come in at the very end.</summary>
    private const float HummedDrift = 25f;

    /// <summary>Somebody comes in on their turn. It is all that was ever asked of them.</summary>
    private void OnHummed(ref WGHummedEvent args)
    {
        if (!TryGet(out var nave, out var precentor) || !Waits(precentor) || !HasComp<WGNaveVisitorComponent>(args.Mob))
            return;

        if (precentor.Comp.Verse == WGVerse.Last)
            Finish(nave, precentor, args.Mob);
        else
            Soothe(precentor, args.Mob);
    }

    /// <summary>Whether it fights, and a hum would do something about that.</summary>
    private static bool Waits(WGPrecentorComponent comp)
    {
        return comp.Verse switch
        {
            WGVerse.Conducting => false,
            WGVerse.Last => !comp.Ending,
            _ => !comp.Done(true) || !comp.Done(false),
        };
    }

    /// <summary>The hand it has for somebody stays held out to them until the next stroke. Those it led stop at once, and go back to their seats.</summary>
    private void Soothe(Entity<WGPrecentorComponent> precentor, EntityUid by)
    {
        var comp = precentor.Comp;
        var side = _transform.GetWorldPosition(by).X < _transform.GetWorldPosition(precentor).X ? WGLook.Left : WGLook.Right;
        var left = WGCathedralNave.Offers(side, comp.Done(true), comp.Done(false)) == WGLook.Left;
        if (left)
            comp.LeftSoothed = true;
        else
            comp.RightSoothed = true;

        Dirty(precentor);
        SendBack(left);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-precentor-heard"), precentor, by, PopupType.Large);
        Log.Info($"{ToPrettyString(by)} has hummed to the Precentor's {(left ? "left" : "right")} hand.");
    }

    /// <summary>As a stroke begins a hand that was hummed to gives, whether anybody looks or not.</summary>
    private void Answer(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor)
    {
        var comp = precentor.Comp;
        var left = comp.LeftSoothed && !comp.LeftGone;
        comp.Calm = comp.Verse is WGVerse.First or WGVerse.Second && (left || comp.RightSoothed && !comp.RightGone);
        if (!comp.Calm)
            return;

        comp.Gave = true;
        Give(nave, precentor, left);
    }

    /// <summary>With both hands gone they all let their arms fall and sing the close, and the robe falls at the world's next stroke.</summary>
    private void Finish(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, EntityUid by)
    {
        precentor.Comp.Ending = true;
        nave.Comp.Successor = Name(by);
        _drift.Add(by, HummedDrift, WGDriftFlavour.Unmooring);
        SendBack(null);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-precentor-heard-last"), precentor, by, PopupType.Large);
        var now = _timing.CurTime;
        var layers = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (layers.MoveNext(out var uid, out var layer))
        {
            layer.Close = now;
            Dirty(uid, layer);
        }
    }

    /// <summary>Tells somebody in the fight that it is their turn, once each time it is.</summary>
    private void Cue(WGPrecentorComponent precentor, Entity<WGNaveVisitorComponent> visitor, TimeSpan now)
    {
        var breath = WGCathedralBreath.Count(now);
        if (visitor.Comp.Cued == breath || visitor.Comp.Hummed == breath || WGCathedralBreath.Turn(now) != visitor.Comp.Part
            || !Waits(precentor) || !_mobs.IsAlive(visitor))
            return;

        visitor.Comp.Cued = breath;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-precentor-your-turn"), visitor, visitor, PopupType.Large);
    }
}
