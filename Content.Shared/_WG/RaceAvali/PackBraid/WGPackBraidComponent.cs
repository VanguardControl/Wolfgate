using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceAvali.PackBraid;

/// <summary>Feathers of a pack woven together, to wear. It does nothing but show who belongs.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPackBraidComponent : Component
{
    /// <summary>Everyone in the braid. Known to the server only: it holds their DNA.</summary>
    [DataField]
    public List<WGBraidStrand> Strands = new();

    [DataField]
    public int MaxStrands = 4;

    [DataField]
    public ProtoId<AlertPrototype> PlaceAlert = "WGPackBraidPlace";

    /// <summary>How long someone has to accept a place.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How close to the braid they stay while they decide.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How long adding a feather or cutting the braid apart takes.</summary>
    [DataField]
    public TimeSpan WorkTime = TimeSpan.FromSeconds(3);
}

/// <summary>One person's part of a braid.</summary>
[DataDefinition]
public sealed partial class WGBraidStrand
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Dna = string.Empty;

    [DataField]
    public Color Color = Color.White;

    /// <summary>It is a feather. Friends without feathers have a dyed strand instead.</summary>
    [DataField]
    public bool Feather = true;
}

/// <summary>A feather its owner preened out themselves, which makes it theirs to give.</summary>
[RegisterComponent]
public sealed partial class WGGivenFeatherComponent : Component
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Dna = string.Empty;
}

/// <summary>A braid's sprite layers, and the appearance data that colors each.</summary>
[Serializable, NetSerializable]
public enum WGPackBraidLayers : byte
{
    First,
    Second,
    Third,
    Fourth,
}

/// <summary>Raised on a feather when a braid has been woven from the ones around it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWeaveBraidDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a braid when another feather has been woven in.</summary>
[Serializable, NetSerializable]
public sealed partial class WGAddFeatherDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a braid when it has been cut apart.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCutBraidDoAfterEvent : SimpleDoAfterEvent;
