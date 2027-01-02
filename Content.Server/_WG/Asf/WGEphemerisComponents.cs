using Robust.Shared.Audio;

namespace Content.Server._WG.Asf;

/// <summary>A pocket orrery: points to Lantern Post, or to the nearest lit <see cref="WGVesperComponent"/>.</summary>
[RegisterComponent, Access(typeof(WGEphemerisSystem))]
public sealed partial class WGEphemerisComponent : Component
{
    /// <summary>Whether its holder set it to the nearest Vesper while Lantern Post is in reach.</summary>
    [ViewVariables]
    public bool PrefersVesper;
}

/// <summary>A lantern that guides every Ephemeris on its map while it stands lit on the floor.</summary>
[RegisterComponent]
public sealed partial class WGVesperComponent : Component;

/// <summary>A tuning fork that, once struck, leans to the nearest anomaly or artifact.</summary>
[RegisterComponent, Access(typeof(WGClefSystem))]
public sealed partial class WGClefComponent : Component
{
    /// <summary>How far it hears, in tiles.</summary>
    [DataField]
    public float Range = 20f;

    /// <summary>How long the hum lasts, and how long until it can be struck again.</summary>
    [DataField]
    public TimeSpan Hum = TimeSpan.FromSeconds(6);

    /// <summary>The note of the strike.</summary>
    [DataField]
    public SoundSpecifier Strike = new SoundPathSpecifier("/Audio/Effects/RingtoneNotes/a.ogg");

    /// <summary>The answer, heard from the side the find lies on.</summary>
    [DataField]
    public SoundSpecifier Answer = new SoundPathSpecifier("/Audio/Effects/RingtoneNotes/e.ogg");

    [ViewVariables]
    public TimeSpan? Fades;
}
