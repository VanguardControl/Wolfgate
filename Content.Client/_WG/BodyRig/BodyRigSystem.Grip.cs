using System.Linq;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.BodyRig;

// Weapons held on a custom body, whose art has gaps where a human's hands would be: they are shown whole. A picture of each
// with its gaps closed is made when it is first held, for all wearers. Where the body's own paw or hand shows, what was
// added is left out, so that a hand in the right place is still around the handle.
public sealed partial class BodyRigSystem
{
    private const string WholeState = "whole";

    /// <summary>The art of weapons with their gaps closed, by RSI and state; null for those without any.</summary>
    private readonly Dictionary<(RSI, RSI.StateId), Whole?> _whole = new();

    private int _wholeCount;

    /// <summary>A weapon's art with its gaps closed, and which pixels of each facing were added.</summary>
    private sealed record Whole(RSI Rsi, bool[]?[] Added);

    /// <summary>Has a layer of a weapon just drawn show it whole. One that glows or has another shader stays as it is.</summary>
    private void MakeWhole(Entity<SpriteComponent?> sprite, Item item, string key)
    {
        if (!item.IsWeapon
            || item.Layers.Find(known => known.Key == key) is not { Rsi: { } rsi } own
            || !_sprite.LayerMapTryGet(sprite, key, out var index, false)
            || sprite.Comp![index] is not SpriteComponent.Layer { ShaderPrototype: null, Shader: null } layer
            || WholeOf(rsi, own.State) is not { } whole)
        {
            return;
        }

        SetArt(sprite, index, layer, whole.Rsi, WholeState);
        own.Whole = whole;
    }

    private Whole? WholeOf(RSI rsi, RSI.StateId id)
    {
        if (_whole.TryGetValue((rsi, id), out var known))
            return known;

        return _whole[(rsi, id)] = CloseGaps(rsi, id);
    }

    private Whole? CloseGaps(RSI rsi, RSI.StateId id)
    {
        var size = rsi.Size.X;
        if (GetHuman() is not { } human
            || size != rsi.Size.Y
            || size < BodyRigRules.FrameSize
            || !rsi.TryGetState(id, out var state)
            || state.RsiDirections == RsiDirectionType.Dir1
            || id.Name is not { } name
            || !ReadStates(rsi.Path, new[] { name }).TryGetValue(name, out var art))
        {
            return null;
        }

        var added = new bool[]?[BodyRigRules.Facings];
        var sheets = art.Delays.Select(_ => new byte[BodyRigRules.SheetBytes(size)]).ToList();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < sheets.Count; i++)
            {
                var drawn = art.Of(f)[Math.Min(i, art.Of(f).Length - 1)];
                if (BodyRigGrip.Close(human, f, drawn, size) is { } closed)
                {
                    drawn = closed.Art;
                    added[f] ??= new bool[size * size];
                    for (var pixel = 0; pixel < closed.Added.Length; pixel++)
                    {
                        added[f]![pixel] |= closed.Added[pixel];
                    }
                }

                for (var y = 0; y < size; y++)
                {
                    Array.Copy(drawn, y * size * 4, sheets[i], BodyRigRules.PixelIndex(size, f, 0, y), size * 4);
                }
            }

            // What another frame has itself is never left out.
            for (var pixel = 0; added[f] != null && pixel < added[f]!.Length; pixel++)
            {
                added[f]![pixel] &= art.Of(f).All(drawn => drawn[pixel * 4 + 3] == 0);
            }
        }

        if (Array.TrueForAll(added, facing => facing == null))
            return null;

        var stored = $"whole{++_wholeCount}";
        _resources.Store(stored, WholeState, size, sheets, art.Delays);
        return LoadRsi(stored, $"{name} of {rsi.Path} made whole") is { } made ? new Whole(made, added) : null;
    }

    /// <summary>Where what holds things shows on the body in the facing, the frame and the steps shown.</summary>
    private bool[] HoldersOf(Worn worn)
    {
        var variant = worn.Variant;
        var key = (worn.Facing, BodyRigOrder.None, -1, worn.Posed, StepsOf(worn));
        if (variant.Covers.TryGetValue(key, out var known))
            return known!;

        MakeRoomForCover(variant);
        var holders = BodyRigFit.Holders(variant.Rig, BodyRigRules.Showing(variant.Rig, variant.Present),
            worn.Facing, worn.Posed?.Frame, worn.Posed?.Moves, LoopsOf(worn));
        variant.Covers[key] = holders;
        return holders;
    }
}
