using Content.Shared._WG.Proteans;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>A Protean's accent colour; null is the default one.</summary>
    [DataField]
    public Color? ProteanAccent { get; set; }

    /// <summary>What a Protean looks like as a puddle.</summary>
    [DataField]
    public WGProteanPuddle ProteanPuddle { get; set; }

    /// <summary>What a Protean's body looks like.</summary>
    [DataField]
    public WGProteanBody ProteanBody { get; set; }

    /// <summary>Copy of this profile with the given Protean accent colour.</summary>
    public HumanoidCharacterProfile WithProteanAccent(Color? accent)
    {
        return new(this) { ProteanAccent = accent?.WithAlpha(1f) };
    }

    /// <summary>Copy of this profile with the given puddle look.</summary>
    public HumanoidCharacterProfile WithProteanPuddle(WGProteanPuddle puddle)
    {
        return new(this) { ProteanPuddle = ValidProteanPuddle(puddle) };
    }

    /// <summary>Copy of this profile with the given body look.</summary>
    public HumanoidCharacterProfile WithProteanBody(WGProteanBody body)
    {
        return new(this) { ProteanBody = ValidProteanBody(body) };
    }

    /// <summary>The look itself, or the default for a value no version of the game has used.</summary>
    private static WGProteanPuddle ValidProteanPuddle(WGProteanPuddle puddle)
    {
        return puddle is WGProteanPuddle.Slime or WGProteanPuddle.Spill ? puddle : WGProteanPuddle.Slime;
    }

    /// <summary>The look itself, or the default for a value no version of the game has used.</summary>
    private static WGProteanBody ValidProteanBody(WGProteanBody body)
    {
        return body is WGProteanBody.Pot or WGProteanBody.Quicksilver or WGProteanBody.Swarm ? body : WGProteanBody.Pot;
    }
}
