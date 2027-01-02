namespace Content.Server._WG.Noise;

/// <summary>Something that is loud for as long as it runs, such as a noise grenade or a white-noise generator.</summary>
[RegisterComponent]
public sealed partial class WGNoiseSourceComponent : Component
{
    /// <summary>How loud it is beside it. One gunshot is about a third; a hard firefight is about 1.</summary>
    [DataField]
    public float Strength = 1f;

    /// <summary>How far it carries, in tiles. It fades to nothing at this distance.</summary>
    [DataField]
    public float Range = 6f;

    /// <summary>Whether it is making noise now.</summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>Stays silent without power.</summary>
    [DataField]
    public bool NeedsPower;

    /// <summary>The whole grid it stands on is as loud as beside it, as a hull carries a machine's hum.</summary>
    [DataField]
    public bool WholeGrid;
}
