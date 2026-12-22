namespace Content.Shared._WG.Proteans;

/// <summary>
/// On a trace status effect entity (<c>nanomass.yml</c>): how it bends the Protean's nanomass and damage while it
/// lasts. Absorbing a material in the diet adds its trace for <see cref="WGProteanDietPrototype.TraceDuration"/>.
/// Multipliers from several traces at once multiply together.
/// </summary>
[RegisterComponent]
public sealed partial class WGProteanTraceComponent : Component
{
    /// <summary>What the traces alert calls it. One without a name isn't listed there.</summary>
    [DataField]
    public LocId? Name;

    [DataField]
    public LocId? Description;

    /// <summary>Multiplies upkeep.</summary>
    [DataField]
    public float Upkeep = 1f;

    /// <summary>Multiplies the healing rate.</summary>
    [DataField]
    public float Heal = 1f;

    /// <summary>Multiplies all damage taken, easing the species' fragility.</summary>
    [DataField]
    public float Damage = 1f;

    /// <summary>Multiplies Heat damage taken.</summary>
    [DataField]
    public float Heat = 1f;

    /// <summary>Multiplies walking and sprinting speed.</summary>
    [DataField]
    public float Speed = 1f;

    /// <summary>Multiplies what the harness draws.</summary>
    [DataField]
    public float Modules = 1f;

    /// <summary>Multiplies how long changing shape or plates takes.</summary>
    [DataField]
    public float Shift = 1f;

    /// <summary>Gives the Protean a faint light of this colour while it lasts, if it has none of its own.</summary>
    [DataField]
    public Color? Glow;

    /// <summary>Radius of the <see cref="Glow"/> light, in tiles.</summary>
    [DataField]
    public float GlowRadius = 1.5f;
}
