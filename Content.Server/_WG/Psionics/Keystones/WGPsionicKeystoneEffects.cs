using Content.Shared._WG.Psionics;
using Content.Shared.Damage;

namespace Content.Server._WG.Psionics.Keystones;

/// <summary>The Lance: a held beam of cold light towards the chosen spot, burning what stands in it.</summary>
public sealed partial class WGPsionicLanceLine : WGPsionicEffect
{
    /// <summary>The longest it can be held.</summary>
    [DataField]
    public float Seconds = 6f;

    [DataField]
    public float Range = 12f;

    /// <summary>Seconds between burns.</summary>
    [DataField]
    public float Interval = 0.25f;

    /// <summary>What each burn does to everything in the line.</summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGPsionicLanceSystem>().Begin(args, Seconds, Range, Interval, Damage);
    }
}
