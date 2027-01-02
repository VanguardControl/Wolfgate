using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>A psion looking a body over with Sounding.</summary>
[RegisterComponent]
public sealed partial class WGPsionicSoundingComponent : Component
{
    [DataField]
    public EntityUid Patient;
}

/// <summary>A body with bleeds psions are holding shut.</summary>
[RegisterComponent]
public sealed partial class WGPsionicStaunchedComponent : Component
{
    /// <summary>Each part held, and who holds it.</summary>
    [DataField]
    public Dictionary<EntityUid, EntityUid> Held = new();
}

/// <summary>A body mending all over, whatever it could do by itself, and paying for it in food and water.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicQuickenedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Next;

    [DataField]
    public WGPsionicQuickenRates Rates = new();
}

/// <summary>A body inside a Harbour. It can't die there.</summary>
[RegisterComponent]
public sealed partial class WGPsionicHarbouredComponent : Component
{
    /// <summary>Whose Harbours it is in.</summary>
    [DataField]
    public HashSet<EntityUid> Psions = new();

    /// <summary>It had a brain when it came in, so losing it there still kills it afterwards.</summary>
    [DataField]
    public bool HadBrain;
}
