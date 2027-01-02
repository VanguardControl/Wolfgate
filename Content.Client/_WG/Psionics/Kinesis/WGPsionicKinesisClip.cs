using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Hands.Components;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>One animation of the Kinesis set. Each is two sheets, one in the psion's colour with a white core on top.</summary>
/// <param name="Still">The frame held with reduced motion, or -1 to show nothing then.</param>
/// <param name="Next">What it runs on into.</param>
/// <param name="Linger">Seconds the last frame is held for.</param>
public sealed record WGPsionicKinesisClip(
    string Sheet,
    string State,
    int Still,
    bool Loops = false,
    WGPsionicKinesisClip? Next = null,
    float Linger = 0f)
{
    public const float FrameRate = 20f;
    public static readonly ResPath Folder = new("/Textures/_WG/Psionics/Kinesis");

    /// <summary>A beat of the Crush can come this late without a gap.</summary>
    private const float Late = 0.5f;

    public static readonly WGPsionicKinesisClip Gripped = new("grip", "grip", 3, true);
    public static readonly WGPsionicKinesisClip Lifted = new("lift", "lift", 7, true);
    private static readonly WGPsionicKinesisClip Grip = new("grip", "grip-in", 3, Next: Gripped);
    private static readonly WGPsionicKinesisClip GripEnd = new("grip", "grip-out", -1);
    private static readonly WGPsionicKinesisClip Lift = new("lift", "lift-in", 4, Next: Lifted);
    private static readonly WGPsionicKinesisClip LiftEnd = new("lift", "lift-out", -1);
    private static readonly WGPsionicKinesisClip Manifest = new("manifest", "manifest", 10);
    private static readonly WGPsionicKinesisClip Pull = new("pull", "pull", 5);
    private static readonly WGPsionicKinesisClip Wrest = new("wrest", "wrest", 6);
    private static readonly WGPsionicKinesisClip Slam = new("slam", "slam", 4);
    private static readonly WGPsionicKinesisClip Throw = new("throw", "throw", 5);
    private static readonly WGPsionicKinesisClip CrushEnd = new("crush", "release", -1);

    /// <summary>The four weights of the Crush, two seconds each.</summary>
    private static readonly WGPsionicKinesisClip[] Crush =
    {
        new("crush", "crush-1", 16, Linger: Late),
        new("crush", "crush-2", 16, Linger: Late),
        new("crush", "crush-3", 16, Linger: Late),
        new("crush", "crush-4", 16, Linger: Late),
    };

    /// <summary>What a moment looks like, or null if it is only heard.</summary>
    public static WGPsionicKinesisClip? For(WGPsionicKinesisMoment moment, int step = 0)
    {
        return moment switch
        {
            WGPsionicKinesisMoment.Grip => Grip,
            WGPsionicKinesisMoment.GripEnd => GripEnd,
            WGPsionicKinesisMoment.Manifest or WGPsionicKinesisMoment.Reshape => Manifest,
            WGPsionicKinesisMoment.Pull => Pull,
            WGPsionicKinesisMoment.Wrest => Wrest,
            WGPsionicKinesisMoment.Lift => Lift,
            WGPsionicKinesisMoment.LiftEnd => LiftEnd,
            WGPsionicKinesisMoment.Slam => Slam,
            WGPsionicKinesisMoment.Throw => Throw,
            WGPsionicKinesisMoment.Crush => Crush[Math.Clamp(step / 2, 0, Crush.Length - 1)],
            WGPsionicKinesisMoment.CrushEnd => CrushEnd,
            _ => null,
        };
    }
}

/// <summary>A Kinesis animation running on somebody or something.</summary>
public sealed class WGPsionicKinesisPlaying
{
    public required WGPsionicKinesisMoment Moment;
    public required WGPsionicKinesisClip Clip;
    public required Color Colour;
    public Angle Way;
    public HandLocation Hand = HandLocation.Middle;

    /// <summary>Seconds into the clip.</summary>
    public float Time;

    /// <summary>Seconds since what holds a loop open was last seen.</summary>
    public float Unheld;
}
