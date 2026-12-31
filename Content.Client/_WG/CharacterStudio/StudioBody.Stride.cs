using System.Linq;
using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.CharacterStudio;

// How far a body has to go in a round of its walk for its feet not to slide.
public static partial class StudioBody
{
    /// <summary>The rows of a foot, from its lowest pixel up, that say where it is.</summary>
    private const int SoleRows = 2;

    /// <summary>How far above its lowest place a foot may be and still stand, in pixels.</summary>
    private const int Lifted = 1;

    /// <summary>The facings a walk is seen from the side in, and which way is forward there.</summary>
    private static readonly (int Facing, int Forward)[] Sides = { (2, 1), (3, -1) };

    /// <summary>The stride of a walk by how far the feet that stand on the ground go back in it, from the sides; null when none does.</summary>
    public static int? SuggestStride(BodyRigData body, BodyRigAnimation walk)
    {
        var posed = walk.Frames.ConvertAll(frame => BodyRigPose.Apply(body, frame));
        var feet = Enumerable.Range(0, body.Parts.Count).Where(part => IsLeg(body.Parts[part]) && !body.Parts.Exists(other => other.Parent == part && IsLeg(other))).ToList();
        var back = 0f;
        var time = 0;
        foreach (var (facing, forward) in Sides)
        {
            var soles = feet.ConvertAll(foot => posed.ConvertAll(frame => Sole(frame, foot, facing)));
            for (var i = 0; i < posed.Count; i++)
            {
                var next = (i + 1) % posed.Count;
                var steps = new List<float>();
                foreach (var foot in soles)
                {
                    var ground = foot.Max(sole => sole?.Bottom ?? 0) - Lifted;
                    // One that goes forward is on its way through the air, however low.
                    if (foot[i] is { } here && foot[next] is { } there && here.Bottom >= ground && there.Bottom >= ground && (here.X - there.X) * forward > 0)
                        steps.Add((here.X - there.X) * forward);
                }

                if (steps.Count == 0)
                    continue;

                back += steps.Average();
                time += walk.Frames[i].Time;
            }
        }

        // The body goes on while no foot stands, too.
        return time > 0 ? Math.Clamp((int) MathF.Round(back * walk.Length / time), 1, BodyRigRules.MaxStride) : null;
    }

    private static bool IsLeg(BodyRigPart part)
    {
        return part.Kind is BodyRigKind.Leg or BodyRigKind.Foot || (part.Abilities & BodyRigAbility.Moves) != 0;
    }

    /// <summary>Where the lowest pixels of a part are in a facing; null when nothing of it shows.</summary>
    private static (float X, int Bottom)? Sole(BodyRigData body, int part, int facing)
    {
        var pixels = body.Parts[part].Pixels;
        var bottom = -1;
        var found = new List<int>();
        for (var y = body.Canvas - 1; y >= 0 && (bottom < 0 || y > bottom - SoleRows); y--)
        {
            for (var x = 0; x < body.Canvas; x++)
            {
                if (pixels[BodyRigRules.PixelIndex(body.Canvas, facing, x, y) + 3] < BodyRigRules.SolidAlpha)
                    continue;

                bottom = Math.Max(bottom, y);
                found.Add(x);
            }
        }

        return bottom < 0 ? null : ((float) found.Average(), bottom);
    }
}
