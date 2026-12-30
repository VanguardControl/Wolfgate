using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Nothing of a body is drawn outside its canvas. A picture of it can't be, but layers of its own that a frame only carries
// along could: looping parts, and with them the wounds, markings and visor on them. Where that would put anything over the
// edge, they are shown as drawn anew in that frame, which cuts them. Of a loop's step that takes a picture, made a few at a
// time; until it is there, and past the most that are kept, the part shows at rest there.
public sealed partial class BodyRigSystem
{
    /// <summary>The most cut pictures kept for a body.</summary>
    private const int MaxCuts = 128;

    /// <summary>The most of them that are made each time the screen is drawn, for all bodies together.</summary>
    private const int MaxMadeCuts = 2;

    private int _madeCuts;

    private int _cutCount;

    /// <summary>The bodies that some are still to be made for, the one that waits longest first.</summary>
    private readonly List<EntityUid> _uncut = new();

    /// <summary>Whether the step a looping part shows sticks out of the canvas where the frame shown has it.</summary>
    private static bool SticksOut(Worn worn, int looped)
    {
        if (worn.Posed is not { } posed || posed.Changes[looped])
            return false;

        var variant = worn.Variant;
        var move = posed.Moves[variant.Baked.Looped[looped].Root][worn.Facing];
        return !BodyRigLoops.Fits(variant.Baked.Reach[looped][worn.Steps[looped]][worn.Facing], move, variant.Canvas);
    }

    /// <summary>Makes the cut pictures of the steps shown that stick out.</summary>
    private void CutSteps(EntityUid uid, Worn worn)
    {
        for (var i = 0; i < worn.Steps.Length; i++)
        {
            // At rest it is in the frame's own picture, cut already.
            if (worn.Steps[i] == 0 || !SticksOut(worn, i))
                continue;

            var cuts = worn.Variant.Cuts;
            var key = (worn.Posed!, i, worn.Steps[i]);
            if (cuts.ContainsKey(key) || cuts.Count >= MaxCuts || !MayMake(uid, ref _madeCuts, MaxMadeCuts, _uncut))
                continue;

            cuts[key] = null;
            try
            {
                cuts[key] = Cut(worn.Variant, worn.Posed!, i, worn.Steps[i]);
            }
            catch (Exception e)
            {
                Fail(worn.Variant.Key, "Cutting a looping part", e);
            }
        }
    }

    /// <summary>A step of a looping part in a frame of an animation, as a frame of its own that draws it anew.</summary>
    private BodyRigPosed? Cut(BodyRigVariant variant, BodyRigPosed posed, int looped, int step)
    {
        var loop = variant.Baked.Looped[looped];
        var rig = BodyRigPose.Apply(BodyRigPose.Apply(variant.Rig, loop.Frames[step - 1]), posed.Frame);
        var states = new List<(string, byte[])>();
        foreach (var slice in variant.Baked.Slices)
        {
            if (Array.IndexOf(slice.Owner, looped) < 0)
                continue;

            var sheet = new byte[BodyRigRules.SheetBytes(variant.Canvas)];
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                if (slice.Owner[f] == looped)
                    BodyRigBaker.Composite(rig, slice.Parts[f], f, sheet);
            }

            states.Add((BodyRigVariant.SliceState(slice, 0), sheet));
        }

        var frame = new BodyRigFrame();
        var moves = new Vector2i[posed.Moves.Length][];
        for (var part = 0; part < moves.Length; part++)
        {
            moves[part] = (Vector2i[]) posed.Moves[part].Clone();
            if (!loop.Parts[part])
                continue;

            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                moves[part][f] += loop.Moves[step - 1][part][f];
            }

            frame.Parts.Add(new BodyRigFramePart { Part = part, Pixels = rig.Parts[part].Pixels });
        }

        var name = $"cut{++_cutCount}";
        _resources.Store(name, variant.Canvas, states, true);
        if (LoadRsi(name, $"A cut part of custom body {variant.Key}") is not { } art)
            return null;

        CountCloth(variant, null, (states.Count + frame.Parts.Count) * (long) BodyRigRules.SheetBytes(variant.Canvas));
        return new BodyRigPosed
        {
            Variant = variant,
            Name = name,
            Trigger = posed.Trigger,
            Number = posed.Number,
            // Apart from every frame of the animation, for what others keep of it.
            Index = FirstCut + _cutCount,
            Frame = frame,
            Moves = moves,
            Changes = variant.Baked.Looped.ConvertAll(_ => true),
            Body = art,
        };
    }

    /// <summary>Past the index of any frame.</summary>
    private const int FirstCut = 1000;

    /// <summary>Shows a body anew whose cut pictures had to wait.</summary>
    private void ShowCuts(Entity<SpriteComponent?> sprite, Worn worn)
    {
        ShowSlices(sprite, worn);
        PlaceAll(sprite, worn);
    }
}
